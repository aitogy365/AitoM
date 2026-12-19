using System.Text.Json;
using AitoGSM.Api.ThietLap;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.Setup;

namespace AitoGSM.IntegrationTests.Devices;

/// <summary>
/// Kiểm tra kết nối sau khai báo (chủ dự án 27/11/2026): ba tầng đường truyền → datalogger → cảm biến, kết luận chung và lý do dễ hiểu.
/// Hàm thuần (không cần cơ sở dữ liệu) – các tình huống hay gặp ở hiện trường.
/// </summary>
public sealed class ConnectionCheckTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Sid = Guid.NewGuid();

    private static SensorSetupService.DataloggerView Logger(string serial, string conn, params SensorSetupService.SensorView[] sensors) =>
        new(Guid.NewGuid(), "SENECA_Z8AI_R02", "Z-8AI", "Seneca", "Z-8AI", serial, "Trạm chính", true, [], sensors, "SERIAL", JsonDocument.Parse(conn).RootElement.Clone());

    private static SensorSetupService.SensorView Sensor(string name, double? value, DateTimeOffset? at, string? quality = "VALID", string? reason = null, double? raw = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), name, "WATER_LEVEL_MA", "Mực nước", "", "WATER_LEVEL", "LINEAR", null, null, "m", null, null, null,
            [new("MA", "4–20 mA", Guid.NewGuid(), "1", Guid.NewGuid(), name, value, "m", quality, reason, at, raw, raw is null ? null : "mA", null, [], null, null, null, null, null, null)]);

    private static CollectorHealth Health(DateTimeOffset received, string json) =>
        new() { SourceIdentityId = Sid, ProjectId = Guid.NewGuid(), ReportedAt = received, ReceivedAt = received, Snapshot = JsonDocument.Parse(json) };

    private static (string, DateTimeOffset) Machine(DateTimeOffset seen) => ("PC-HIEN-TRUONG", seen);
    private static readonly Func<Guid?, Guid?, (string?, string?, DateTimeOffset?)> NoGw = (_, _) => (null, null, null);
    private string Conn => $$"""{"via":"COLLECTOR","port":"COM4","unitId":1,"pollSeconds":300,"sourceIdentityId":"{{Sid}}"}""";

    [Fact]
    public void ChuaGanMayThuThap_BaoChonMayOBuoc3()
    {
        var r = ConnectionCheckEndpoints.Build(Now, [Logger("1000", """{"via":"COLLECTOR","port":"COM4","pollSeconds":300}""", Sensor("MNN01", null, null))], [], _ => (null!, default), NoGw);
        Assert.Equal("PROBLEM", r.State);
        Assert.Equal("NONE", r.Dataloggers[0].Link.State);
        Assert.Contains("bước 3", r.Summary);
    }

    [Fact]
    public void MayDaChay_ChuaCoLuotDoc_LaDangCho()
    {
        var r = ConnectionCheckEndpoints.Build(Now, [Logger("1000", Conn, Sensor("MNN01", null, null))], [], _ => Machine(Now.AddSeconds(-40)), NoGw);
        Assert.Equal("WAITING", r.State);
        Assert.Equal(("ONLINE", "WAITING"), (r.Dataloggers[0].Link.State, r.Dataloggers[0].State));
        Assert.Contains("5 phút", r.Dataloggers[0].Reason);
    }

    [Fact]
    public void MayTat_BaoMayKhongBaoVe()
    {
        var r = ConnectionCheckEndpoints.Build(Now, [Logger("1000", Conn, Sensor("MNN01", null, null))], [], _ => Machine(Now.AddMinutes(-30)), NoGw);
        Assert.Equal("PROBLEM", r.State);
        Assert.Contains("không báo về từ 30 phút trước", r.Summary);
    }

    [Theory]
    [InlineData("TIMEOUT", "dây A/B")]
    [InlineData("PORT_NOT_FOUND", "cáp USB-RS485")]
    public void Z8AiLoiTruyenThong_NeuViecCanLam(string code, string hint)
    {
        var h = Health(Now.AddSeconds(-20), $$$"""{"seneca-z8ai.1000.comm":{"code":"{{{code}}}","error":"x"}}""");
        var r = ConnectionCheckEndpoints.Build(Now, [Logger("1000", Conn, Sensor("MNN01", null, null))], [h], _ => Machine(Now.AddSeconds(-20)), NoGw);
        Assert.Equal("PROBLEM", r.State);
        Assert.Equal("ERROR", r.Dataloggers[0].State);
        Assert.Contains(hint, r.Dataloggers[0].Reason);
    }

    [Fact]
    public void DocDuoc_DuSoDo_LaDaKetNoi()
    {
        var h = Health(Now.AddSeconds(-20), """{"seneca-z8ai.1000.comm":{"code":null,"elapsedMs":120}}""");
        var r = ConnectionCheckEndpoints.Build(Now, [Logger("1000", Conn, Sensor("MNN01", 1.25, Now.AddMinutes(-2)), Sensor("MNN02", 2.5, Now.AddMinutes(-2)))], [h],
            _ => Machine(Now.AddSeconds(-20)), NoGw);
        Assert.Equal("OK", r.State);
        Assert.Equal("Đã kết nối: 1/1 datalogger, 2/2 cảm biến có số đo.", r.Summary);
    }

    [Fact]
    public void CamBienChiCoSoGoc_BaoThieuHeSo()
    {
        var h = Health(Now.AddSeconds(-20), """{"seneca-z8ai.1000.comm":{"code":null}}""");
        var r = ConnectionCheckEndpoints.Build(Now, [Logger("1000", Conn, Sensor("MNN01", null, Now.AddMinutes(-1), null, "Chờ hệ số", raw: 12.3))], [h], _ => Machine(Now), NoGw);
        Assert.Equal("RAW_ONLY", r.Dataloggers[0].Sensors[0].State);
        Assert.Contains("12.3 mA", r.Dataloggers[0].Sensors[0].Reason);
        Assert.Equal("PROBLEM", r.State);
    }

    [Fact]
    public void Dct20sTuGui_XetBanTinCuoi()
    {
        var conn = $$"""{"via":"COLLECTOR","listenPort":5021,"pollSeconds":3600,"sourceIdentityId":"{{Sid}}"}""";
        var h = Health(Now.AddSeconds(-30), $$"""{"huasi-dct20s:5021.MAUDCT20S00001.lastFrameAt":"{{Now.AddMinutes(-20):O}}"}""");
        var r = ConnectionCheckEndpoints.Build(Now, [Logger("MAUDCT20S00001", conn, Sensor("PZ-01", 1.1, Now.AddMinutes(-20)))], [h], _ => Machine(Now.AddSeconds(-30)), NoGw);
        Assert.Equal("OK", r.State);
        Assert.Contains("tự gửi", r.Dataloggers[0].Reason);
    }

    // BUG-1 (15/12/2026, dự án demo6): lý do theo loại gateway – USR-M100 truyền trong suốt, không Node-RED; tên không lặp model
    private static readonly Guid Gid = Guid.NewGuid();
    private string GwConn => $$"""{"via":"GATEWAY","gatewayId":"{{Gid}}","port":"COM1","slaveId":1,"pollSeconds":300}""";

    [Fact]
    public void UsrM100_ChuaGuiLanNao_KhongNhacNodeRed()
    {
        var r = ConnectionCheckEndpoints.Build(Now, [Logger("1000", GwConn, Sensor("PZ1", null, null))], [], _ => (null!, default), (_, _) => ("USR-M100 1", "USR-M100", null));
        var l = r.Dataloggers[0].Link;
        Assert.Equal(("NONE", "USR-M100 1", "USR-M100"), (l.State, l.Name, l.Model));
        Assert.Equal("USR-M100 1 chưa gửi về lần nào – nạp cấu hình MQTT TLS và truyền trong suốt theo «Thông số cài đặt», rồi khởi động lại M100.", l.Reason);
        Assert.DoesNotContain("Node-RED", r.Summary + l.Reason);
        Assert.DoesNotContain("USR-M100 USR-M100", r.Summary + l.Reason);
    }

    [Fact]
    public void UsrM100_MatKetNoi_GoiYSimVaKemTopic()
    {
        var r = ConnectionCheckEndpoints.Build(Now, [Logger("1000", GwConn, Sensor("PZ1", null, null))], [], _ => (null!, default), (_, _) => ("USR-M100 1", "USR-M100", Now.AddHours(-2)));
        var l = r.Dataloggers[0].Link;
        Assert.Equal("OFFLINE", l.State);
        Assert.Equal("USR-M100 1 không gửi về từ 2 giờ trước – kiểm tra nguồn, SIM/4G và cấu hình MQTT (Subscribe tắt «kèm Topic»).", l.Reason);
        Assert.DoesNotContain("Node-RED", r.Summary + l.Reason);
    }

    // N2 (R04): M100 vừa kết nối MQTT là gateway «Trực tuyến» ngay, chưa cần số đo; gateway và logger hiển thị tách riêng.
    [Fact]
    public void UsrM100_DaNoiMqtt_ChuaCoSo_GatewayTrucTuyenNgay()
    {
        var r = ConnectionCheckEndpoints.Build(Now, [Logger("1000", GwConn, Sensor("PZ1", null, null))], [], _ => (null!, default),
            (_, _) => ("USR-M100 1", "USR-M100", null), (_, _) => Now.AddMinutes(-1));
        var d = r.Dataloggers[0];
        Assert.Equal("ONLINE", d.Link.State);
        Assert.Equal("USR-M100 1 trực tuyến (đã kết nối MQTT lúc " + Now.AddMinutes(-1).ToString("yyyy-MM-dd HH:mm") + " UTC) – datalogger chưa trả lời lần nào.", d.Link.Reason);
        Assert.Equal("WAITING", d.State); // logger chưa trả lời: chờ lượt đọc, không phải lỗi gateway
    }

    [Fact]
    public void UsrM100_DaNoiMqtt_LoggerImLang_TachRieng()
    {
        var r = ConnectionCheckEndpoints.Build(Now, [Logger("1000", GwConn, Sensor("PZ1", null, null))], [], _ => (null!, default),
            (_, _) => ("USR-M100 1", "USR-M100", Now.AddHours(-2)), (_, _) => Now.AddMinutes(-30));
        var l = r.Dataloggers[0].Link;
        Assert.Equal("ONLINE", l.State);
        Assert.Equal("USR-M100 1 trực tuyến (đã kết nối MQTT lúc " + Now.AddMinutes(-30).ToString("yyyy-MM-dd HH:mm") + " UTC) – datalogger không trả lời từ 2 giờ trước.", l.Reason);
    }

    [Fact]
    public void UsrM100_MqttDaNgat_VanTheoCuCu()
    {
        var r = ConnectionCheckEndpoints.Build(Now, [Logger("1000", GwConn, Sensor("PZ1", null, null))], [], _ => (null!, default),
            (_, _) => ("USR-M100 1", "USR-M100", Now.AddHours(-2)), (_, _) => null);
        Assert.Equal("OFFLINE", r.Dataloggers[0].Link.State);
    }

    [Fact]
    public void UsrM300_GiuNguyenCauNodeRed()
    {
        var none = ConnectionCheckEndpoints.Build(Now, [Logger("1000", GwConn, Sensor("PZ1", null, null))], [], _ => (null!, default), (_, _) => ("GW-01", "USR-M300", null));
        Assert.Equal("GW-01 chưa gửi về lần nào – nạp chương trình Node-RED và cấu hình MQTT.", none.Dataloggers[0].Link.Reason);
        var off = ConnectionCheckEndpoints.Build(Now, [Logger("1000", GwConn, Sensor("PZ1", null, null))], [], _ => (null!, default), (_, _) => ("GW-01", "USR-M300", Now.AddHours(-2)));
        Assert.Equal("GW-01 không gửi về từ 2 giờ trước – kiểm tra nguồn, SIM/mạng và chương trình Node-RED.", off.Dataloggers[0].Link.Reason);
    }

    [Fact]
    public void ChuaGanGateway_CauTrungTinh()
    {
        var r = ConnectionCheckEndpoints.Build(Now, [Logger("1000", GwConn, Sensor("PZ1", null, null))], [], _ => (null!, default), NoGw);
        Assert.Equal("Chưa gán bộ truyền tin – chọn ở bước 3. Truyền tin rồi Lưu.", r.Dataloggers[0].Link.Reason);
    }
}
