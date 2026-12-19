using AitoGSM.Domain.Gateway;

namespace AitoGSM.UnitTests.Gateway;

/// <summary>
/// N2 (R04 – «Máy chủ không biết USR-M100 đang kết nối khi chưa có dữ liệu»). Firmware M100 (V2.0.31, sổ tay 1.0.1 mục 7.2–7.3) chỉ có gói
/// đăng ký / nhịp tim cho chế độ TCP/UDP, KHÔNG có cho MQTT → máy chủ lấy sự kiện kết nối từ chính Mosquitto (log_dest topic → $SYS/broker/log/N).
/// Dòng mẫu lấy đúng dạng nhật ký Mosquitto 2.0.23 trên VPS ngày 19/12/2026 (địa chỉ IP đã đổi).
/// </summary>
public sealed class MosquittoLogTests
{
    [Fact]
    public void KetNoiMoi_CoTaiKhoanGateway()
    {
        var e = MosquittoLog.Parse("1797678666: New client connected from 203.0.113.7:49245 as M100-DFCA9D8C (p2, c1, k60, u'gw-01a278aef79b7990acf5b5d299fb81f7').");
        Assert.NotNull(e);
        Assert.Equal(MosquittoLog.Connected, e!.Kind);
        Assert.Equal("M100-DFCA9D8C", e.ClientId);
        Assert.Equal("gw-01a278aef79b7990acf5b5d299fb81f7", e.Username);
        Assert.Equal(Guid.Parse("01a278ae-f79b-7990-acf5-b5d299fb81f7"), e.GatewayId);
        Assert.Equal(new DateTimeOffset(2026, 12, 19, 11, 11, 6, TimeSpan.Zero), e.At);
    }

    [Fact]
    public void KetNoiMoi_KhongCoDauThoiGian_VanDoc()
    {
        var e = MosquittoLog.Parse("New client connected from 172.18.0.5:33580 as aito-api-14b341a915b4 (p2, c0, k30, u'aito-api').");
        Assert.NotNull(e);
        Assert.Equal(MosquittoLog.Connected, e!.Kind);
        Assert.Null(e.GatewayId); // tài khoản không phải gw-… (máy chủ ứng dụng)
        Assert.Null(e.At);
    }

    [Theory]
    [InlineData("1797678700: Client M100-DFCA9D8C disconnected.")]
    [InlineData("1797678700: Client M100-DFCA9D8C [203.0.113.7:49245] disconnected.")]
    [InlineData("1797678700: Client M100-DFCA9D8C closed its connection.")]
    [InlineData("1797678700: Client M100-DFCA9D8C has exceeded timeout, disconnecting.")]
    [InlineData("1797678700: Socket error on client M100-DFCA9D8C, disconnecting.")]
    [InlineData("1797678700: Client M100-DFCA9D8C disconnected due to protocol error.")]
    [InlineData("1797678700: Client M100-DFCA9D8C disconnected, not authorised.")]
    public void NgatKetNoi_MoiDang(string line)
    {
        var e = MosquittoLog.Parse(line);
        Assert.NotNull(e);
        Assert.Equal(MosquittoLog.Disconnected, e!.Kind);
        Assert.Equal("M100-DFCA9D8C", e.ClientId);
    }

    [Theory]
    [InlineData("1797678700: Client M100-DFCA9D8C already connected, closing old connection.")] // phiên mới ngay sau đó – không coi là mất kết nối
    [InlineData("1797678700: Saving in-memory database to /mosquitto/data//mosquitto.db.")]
    [InlineData("1797678700: Opening ipv4 listen socket on port 8883.")]
    [InlineData("")]
    [InlineData("rác không phải nhật ký")]
    public void DongKhac_BoQua(string line) => Assert.Null(MosquittoLog.Parse(line));

    [Fact]
    public void TrangThai_TrucTuyen_TheoMocMoiNhat()
    {
        var t0 = new DateTimeOffset(2026, 12, 19, 11, 0, 0, TimeSpan.Zero);
        Assert.False(GatewayPresence.Online(null, null));
        Assert.True(GatewayPresence.Online(t0, null));
        Assert.True(GatewayPresence.Online(t0.AddMinutes(5), t0));    // nối lại sau lần ngắt
        Assert.False(GatewayPresence.Online(t0, t0.AddMinutes(5)));   // ngắt sau lần nối
        Assert.False(GatewayPresence.Online(null, t0));
    }
}
