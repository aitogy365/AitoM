using AitoGSM.Domain.Gateway;
using AitoGSM.Infrastructure;
using AitoGSM.Infrastructure.Gateway;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AitoGSM.UnitTests.Gateway;

/// <summary>
/// AR2 (R04, S1) – tách thu nhận khỏi tiến trình API. Acquisition:Mode = InProcess (mặc định, như cũ) | Api (chỉ web) | Worker (tiến trình «thu-nhan»).
/// Tiêu chí: khởi động lại API không làm dừng hỏi USR-M100 / nhận MQTT; lượt đo bị bỏ lỡ được ghi MISSED_POLL (phân biệt với lỗi thiết bị).
/// </summary>
public sealed class AcquisitionSplitTests
{
    private static ServiceProvider Build(string? mode, bool mqtt = true)
    {
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Postgres"] = "Host=localhost;Database=x;Username=x;Password=x", // chỉ đăng ký, không kết nối
            ["Mqtt:Enabled"] = mqtt ? "true" : "false",
            ["ClickHouse:Url"] = "http://localhost:8123",
            ["Acquisition:Mode"] = mode,
        }).Build();
        var s = new ServiceCollection();
        s.AddLogging();
        s.AddSingleton<IConfiguration>(cfg);
        s.AddAitoInfrastructure(cfg);
        return s.BuildServiceProvider();
    }

    private static List<string> Hosted(ServiceProvider sp) => sp.GetServices<IHostedService>().Select(h => h.GetType().Name).ToList();

    [Fact]
    public void MacDinh_ChungTienTrinh_NhuCu()
    {
        using var sp = Build(null);
        var h = Hosted(sp);
        Assert.Contains(nameof(UsrM100Poller), h);
        Assert.Contains(nameof(MqttGatewayBridge), h);
        Assert.Contains("RawPersistenceWorker", h);
        Assert.Contains("AlarmWorker", h);
        Assert.IsType<UsrM100Poller>(sp.GetRequiredService<IM100Control>());
    }

    [Fact]
    public void CheDoApi_KhongThuNhan_LenhGuiSangTienTrinhThuNhan()
    {
        using var sp = Build(AcquisitionModes.Api);
        var h = Hosted(sp);
        Assert.DoesNotContain(nameof(UsrM100Poller), h);
        Assert.DoesNotContain("RawPersistenceWorker", h);
        Assert.DoesNotContain("AlarmWorker", h);
        Assert.DoesNotContain("EngineeringWorker", h);
        Assert.Null(sp.GetService<UsrM100Poller>());
        Assert.IsType<RemoteM100Control>(sp.GetRequiredService<IM100Control>());
        // API vẫn cần kết nối môi giới để cấp tài khoản gateway / gửi lệnh – nhưng ở chế độ chỉ lệnh (không nhận số liệu)
        var bridge = sp.GetRequiredService<MqttGatewayBridge>();
        Assert.False(bridge.ReceivesData);
    }

    [Fact]
    public void CheDoWorker_ThuNhanDayDu()
    {
        using var sp = Build(AcquisitionModes.Worker);
        var h = Hosted(sp);
        Assert.Contains(nameof(UsrM100Poller), h);
        Assert.Contains(nameof(MqttGatewayBridge), h);
        Assert.Contains("RawPersistenceWorker", h);
        Assert.Contains("AlarmWorker", h);
        Assert.True(sp.GetRequiredService<MqttGatewayBridge>().ReceivesData);
        Assert.IsType<UsrM100Poller>(sp.GetRequiredService<IM100Control>());
    }

    [Fact]
    public void KhongBatMqtt_LenhBaoKhongKhaDung()
    {
        using var sp = Build(null, mqtt: false);
        Assert.False(sp.GetRequiredService<IM100Control>().Available);
    }

    [Fact]
    public void CheDoSai_BaoLoi() => Assert.Throws<InvalidOperationException>(() => Build("abc"));

    [Fact]
    public void LenhNoiBo_KhuHoi()
    {
        var id = Guid.Parse("01a278ae-f79b-7990-acf5-b5d299fb81f7");
        var bytes = M100Command.Encode(M100Command.Measure, id);
        Assert.Equal((M100Command.Measure, id), M100Command.Decode(bytes));
        Assert.Equal((M100Command.Discover, id), M100Command.Decode(M100Command.Encode(M100Command.Discover, id)));
        Assert.Null(M100Command.Decode("{\"cmd\":\"xoa\",\"gatewayId\":\"01a278ae-f79b-7990-acf5-b5d299fb81f7\"}"u8.ToArray()));
        Assert.Null(M100Command.Decode("rác"u8.ToArray()));
        Assert.StartsWith("aitomonitoring/internal/", M100Command.Topic);
    }

    [Theory]
    // lần hỏi cuối 10:00, chu kỳ 5 phút, mốc kế tiếp sau khi khởi động lại 10:20 → bỏ lỡ 10:05, 10:10, 10:15
    [InlineData("10:00", "10:20", 300, 3, "10:05", "10:15")]
    [InlineData("10:00", "10:05", 300, 0, null, null)]           // không bỏ lỡ
    [InlineData("10:00", "10:00", 300, 0, null, null)]
    [InlineData("10:00", "13:00", 3600, 2, "11:00", "12:00")]
    public void MocBoLo(string last, string next, int poll, int count, string? from, string? to)
    {
        DateTime T(string s) => new(2026, 12, 19, int.Parse(s[..2]), int.Parse(s[3..]), 0, DateTimeKind.Utc);
        var m = UsrM100.MissedMarks(T(last), T(next), poll);
        Assert.Equal(count, m.Count);
        if (count > 0) Assert.Equal((T(from!), T(to!)), (m.From, m.To));
    }

    [Fact]
    public void MocBoLo_QuaXa_GioiHan() // mất 30 ngày ở chu kỳ 5 phút: đếm đúng, không liệt kê từng mốc
    {
        var last = new DateTime(2026, 11, 19, 0, 0, 0, DateTimeKind.Utc);
        var m = UsrM100.MissedMarks(last, last.AddDays(30), 300);
        Assert.Equal(30 * 288 - 1, m.Count);
    }
}
