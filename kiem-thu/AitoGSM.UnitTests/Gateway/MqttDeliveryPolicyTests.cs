using System.Text;
using System.Text.Json;
using AitoGSM.Infrastructure.Gateway;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AitoGSM.UnitTests.Gateway;

/// <summary>
/// QM-01 (21/12/2026, quy tắc C1 «không mất số liệu đo gốc»): cầu nối MQTT quyết định ACK / cách ly / để môi giới giao lại cho TỪNG bản tin QoS 1.
///  - Kho tạm (PostgreSQL) lỗi / quá hạn → KHÔNG ACK + chủ động ngắt rồi nối lại có giãn cách (MQTTnet không tự nhận lại bản tin chưa ACK
///    cho tới khi nối lại; đủ 20 bản tin chưa ACK thì môi giới ngừng giao → luồng đứng, hàng đợi đầy thì Mosquitto bỏ bản tin).
///  - Bản tin hỏng vĩnh viễn (không phân tích được) → ghi khu cách ly rồi ACK để không chiếm chỗ «đang giao».
///  - Lỗi lạ không phải CSDL → thử lại tối đa 3 lần rồi mới cách ly (bản gốc vẫn giữ trong khu cách ly – không mất).
/// </summary>
public sealed class MqttDeliveryPolicyTests
{
    [Theory]
    [InlineData(GatewayResultKind.Accepted, MqttDelivery.Ack)]
    [InlineData(GatewayResultKind.Duplicate, MqttDelivery.Ack)]
    [InlineData(GatewayResultKind.Rejected, MqttDelivery.Ack)]   // bản gốc đã lưu (raw_artifact REJECTED) – giao lại cũng bị từ chối
    [InlineData(GatewayResultKind.Forbidden, MqttDelivery.Ack)]
    [InlineData(GatewayResultKind.Unavailable, MqttDelivery.Redeliver)]
    public void KetQuaXuLy(GatewayResultKind kind, MqttDelivery expected) => Assert.Equal(expected, MqttDeliveryPolicy.ForResult(kind));

    [Fact]
    public void KhongPhaiJson_CachLyNgay()
    {
        var ex = Assert.ThrowsAny<JsonException>(() => JsonDocument.Parse("{hỏng"u8.ToArray()));
        Assert.Equal(MqttDelivery.Quarantine, MqttDeliveryPolicy.ForError(ex, 1));
        Assert.Equal(MqttDelivery.Quarantine, MqttDeliveryPolicy.ForError(new DecoderFallbackException("utf8"), 1));
    }

    public static TheoryData<Exception> LoiCsdl => new()
    {
        new NpgsqlException("Failed to connect", new System.Net.Sockets.SocketException(111)),
        new NpgsqlException("Exception while reading from stream", new IOException("reset")),
        new PostgresException("the database system is starting up", "FATAL", "FATAL", "57P03"),
        new PostgresException("duplicate key", "ERROR", "ERROR", "23505"), // lỗi CSDL bất kỳ: thà đứng chờ còn hơn ACK mất bản tin
        new DbUpdateException("save", new NpgsqlException("broken", new IOException())),
        new InvalidOperationException("An exception has been raised that is likely due to a transient failure.", new NpgsqlException("x", new TimeoutException())),
        new TimeoutException("command timeout"),
        new OperationCanceledException("hết thời gian lệnh"),
    };

    [Theory, MemberData(nameof(LoiCsdl))]
    public void LoiKhoTam_LuonGiaoLai_KhongBaoGioAck(Exception ex)
    {
        Assert.True(MqttDeliveryPolicy.IsTransient(ex));
        Assert.Equal(MqttDelivery.Redeliver, MqttDeliveryPolicy.ForError(ex, 1));
        Assert.Equal(MqttDelivery.Redeliver, MqttDeliveryPolicy.ForError(ex, 1000));
    }

    [Fact]
    public void LoiLa_ThuLai3Lan_RoiCachLy()
    {
        var ex = new InvalidOperationException("Sequence contains no elements");
        Assert.False(MqttDeliveryPolicy.IsTransient(ex));
        Assert.Equal(MqttDelivery.Redeliver, MqttDeliveryPolicy.ForError(ex, 1));
        Assert.Equal(MqttDelivery.Redeliver, MqttDeliveryPolicy.ForError(ex, 2));
        Assert.Equal(MqttDelivery.Quarantine, MqttDeliveryPolicy.ForError(ex, MqttDeliveryPolicy.MaxPoisonAttempts));
        Assert.Equal(MqttDelivery.Quarantine, MqttDeliveryPolicy.ForError(ex, MqttDeliveryPolicy.MaxPoisonAttempts + 5));
    }

    [Theory]
    [InlineData(1, 5)]
    [InlineData(2, 10)]
    [InlineData(3, 20)]
    [InlineData(4, 40)]
    [InlineData(5, 80)]
    [InlineData(6, 120)]
    [InlineData(50, 120)]
    public void GianCachNoiLai_TangDan_CoTran(int lan, int giay) => Assert.Equal(TimeSpan.FromSeconds(giay), MqttDeliveryPolicy.Backoff(lan));

    [Fact]
    public void DemSoLanLoi_TheoTungBanTin()
    {
        var gate = new MqttRedeliveryGate();
        var a = "{\"messageId\":\"A\"}"u8.ToArray();
        var b = "{\"messageId\":\"B\"}"u8.ToArray();
        Assert.Equal(1, gate.CountFailure("t/x/telemetry", a));
        Assert.Equal(2, gate.CountFailure("t/x/telemetry", a));
        Assert.Equal(1, gate.CountFailure("t/x/telemetry", b));
        Assert.Equal(1, gate.CountFailure("t/y/telemetry", a)); // cùng nội dung, khác chủ đề = bản tin khác
        gate.Forget("t/x/telemetry", a);
        Assert.Equal(1, gate.CountFailure("t/x/telemetry", a));
    }

    [Fact]
    public async Task YeuCauNoiLai_DanhThucVongChinh_VaGianCachTangDan()
    {
        var gate = new MqttRedeliveryGate();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Assert.False(await gate.WaitAsync(TimeSpan.FromMilliseconds(50), CancellationToken.None)); // không có yêu cầu → hết giờ chờ
        gate.RequestReconnect();
        Assert.True(gate.ReconnectRequested);
        sw.Restart();
        Assert.True(await gate.WaitAsync(TimeSpan.FromSeconds(30), CancellationToken.None)); // có yêu cầu → trả về ngay
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5));

        Assert.Equal(TimeSpan.FromSeconds(5), gate.TakeBackoff());
        Assert.False(gate.ReconnectRequested); // đã nhận yêu cầu
        gate.RequestReconnect();
        Assert.Equal(TimeSpan.FromSeconds(10), gate.TakeBackoff()); // kho tạm vẫn lỗi sau khi nối lại → chờ lâu hơn
        gate.Succeeded(); // một bản tin đã ghi bền → kho tạm sống lại
        gate.RequestReconnect();
        Assert.Equal(TimeSpan.FromSeconds(5), gate.TakeBackoff());
    }

    [Fact]
    public void DongCachLy_GiuNguyenBanGoc()
    {
        var body = new byte[] { 0xFF, 0x00, 0x7B, 0x22 }; // không phải UTF-8 hợp lệ – vẫn giữ nguyên từng byte
        var line = MqttQuarantine.Line("aitomonitoring/v1/P/S/G/telemetry", body, "JsonException: hỏng", new DateTimeOffset(2026, 12, 21, 1, 2, 3, TimeSpan.Zero));
        Assert.DoesNotContain('\n', line);
        using var doc = JsonDocument.Parse(line);
        Assert.Equal("aitomonitoring/v1/P/S/G/telemetry", doc.RootElement.GetProperty("topic").GetString());
        Assert.Equal(body, Convert.FromBase64String(doc.RootElement.GetProperty("payloadBase64").GetString()!));
        Assert.Equal("JsonException: hỏng", doc.RootElement.GetProperty("reason").GetString());
        Assert.Equal(64, doc.RootElement.GetProperty("sha256").GetString()!.Length);
    }
}
