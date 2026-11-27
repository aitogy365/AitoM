using System.Text.Json;
using AitoMonitoring.Api.ThietLap;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.Infrastructure.Setup;

namespace AitoMonitoring.IntegrationTests.Devices;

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
    private static readonly Func<Guid?, Guid?, (string, DateTimeOffset?)> NoGw = (_, _) => (null!, null);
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
}
