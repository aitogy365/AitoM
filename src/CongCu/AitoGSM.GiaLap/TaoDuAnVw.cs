using System.Globalization;
using System.Text.Json;

namespace AitoMonitoring.GiaLap;

/// <summary>
/// Tạo dự án giả lập Phase 2 (chủ dự án duyệt 27/11/2026) qua API thiết lập một cửa: 5 Geositer VW-RTU + 5 Huasi DCT20S tự gửi TCP tới máy thu thập
/// trên máy này (cổng nhận khai ở bước Truyền tin), 150 cảm biến dây rung theo hãng, chu kỳ 5 phút, ngưỡng cho PZ-07 và EP-03. Không truyền về cơ quan.
/// Máy thu thập = máy chưa gán dự án nào có tên máy Windows này (chạy máy thu thập RIÊNG với thư mục collector-vw để có máy mới).
/// </summary>
public static class TaoDuAnVw
{
    public const string ProjectCode = "GIALAP-VW";
    public const string ProjectName = "GIẢ LẬP – Dây rung (Phase 2)";
    public const string ProjectFile = "du-an-vw.json";
    private const double Lat0 = 21.0300, Lon0 = 105.8500;

    /// <summary>Bản thiết lập gửi lên POST /api/v1/project-plan (tách riêng để kiểm thử).</summary>
    public static object Plan(string machineId, int rtuPort, int dctPort) => new
    {
        project = new { projectId = (Guid?)null, customerId = (Guid?)null, newCustomerName = "AITOGY – giả lập", name = ProjectName, code = ProjectCode,
            timezone = "Asia/Ho_Chi_Minh", description = "Dự án giả lập 150 cảm biến dây rung (aito-gia-lap Phase 2). Không phải số liệu thật.", address = "Giả lập",
            latitude = Lat0, longitude = Lon0, measureIntervalSeconds = VwDevice.IntervalSeconds },
        transfer = (object?)null, gateways = Array.Empty<object>(),
        dataloggers = Enumerable.Range(1, VwModel.Loggers).Select(l => new
        {
            dataloggerId = (Guid?)null, profileCode = VwModel.ProfileCode(l), serial = VwModel.LoggerSerial(l),
            connection = new { kind = "COLLECTOR", gatewayKey = (string?)null, port = (string?)null, slaveId = (int?)null, baudRate = (int?)null, parity = (string?)null,
                stopBits = (int?)null, machineId, listenPort = VwModel.IsRtu(l) ? rtuPort : dctPort, clockTimezone = VwModel.IsRtu(l) ? VwModel.RtuZone : VwModel.DctZone },
            sensors = VwModel.Sensors.Where(s => s.Signals[0].Logger == l).Select((s, i) => new
            {
                pointId = (Guid?)null, name = s.Name, serial = "GL-" + s.Name, sensorType = s.SensorType, quantity = s.Quantity, unit = s.Unit, method = s.Method,
                rangeMin = (double?)null, rangeMax = (double?)null,
                lat = Lat0 + 0.002 * Math.Sin(Index(s)), lon = Lon0 + 0.003 * Math.Cos(Index(s)), elevation = (double?)null,
                signals = s.Signals.Select(g => new
                {
                    code = g.Code, channel = g.Channel.ToString(CultureInfo.InvariantCulture), coefficients = g.Coef, zeroR0 = g.R0, zeroT0 = g.R0 is null ? null : g.T0,
                    direction = g.Thresholds is null ? null : ">", yellow = g.Thresholds?.Y, orange = g.Thresholds?.O, red = g.Thresholds?.R,
                }).ToList(),
                transferParameter = (string?)null,
            }).ToList(),
        }).ToList(),
    };

    private static int Index(VwSensor s) => VwModel.Sensors.ToList().IndexOf(s) + 1;

    public static async Task<int> RunAsync(Options o, CancellationToken ct)
    {
        using var api = new PlatformApi(o.Server);
        await api.LoginAsync(ct);

        var projects = await api.GetAsync("/api/v1/projects", ct);
        if (projects.EnumerateArray().FirstOrDefault(p => p.GetProperty("code").GetString() == ProjectCode) is { ValueKind: JsonValueKind.Object } old)
        {
            Console.WriteLine($"Dự án {ProjectCode} đã có (projectId {old.GetProperty("projectId").GetString()}). Đưa dự án cũ vào Thùng rác trên website rồi chạy lại, hoặc dùng tiếp dự án đó.");
            return 2;
        }
        var host = Environment.MachineName;
        var machines = await api.GetAsync($"/api/v1/projects/{Guid.Empty}/collector-machines", ct);
        var mine = machines.EnumerateArray().Where(m => !m.GetProperty("assigned").GetBoolean()
            && string.Equals(m.GetProperty("hostname").GetString(), host, StringComparison.OrdinalIgnoreCase)).ToList(); // mới thấy gần nhất đứng đầu
        if (mine.Count == 0)
        {
            Console.WriteLine($"Chưa thấy máy thu thập \"{host}\" CHƯA GÁN dự án nào trên website. Chạy máy thu thập Phase 2 (thư mục collector-vw, xem HUONG-DAN.md) " +
                "cho nó tự đăng ký, rồi chạy lại lệnh này.");
            return 2;
        }
        var machineId = mine[0].GetProperty("machineId").GetString()!;
        var (rtuPort, dctPort) = o.VwPorts;
        var r = await api.PostAsync("/api/v1/project-plan", Plan(machineId, rtuPort, dctPort), ct);
        var pid = r.GetProperty("projectId").GetString();
        Directory.CreateDirectory(o.Dir);
        await File.WriteAllTextAsync(Path.Combine(o.Dir, ProjectFile),
            JsonSerializer.Serialize(new { projectId = pid, code = ProjectCode, server = o.Server.ToString(), machineId, rtuPort, dctPort }), ct);
        Console.WriteLine($"Đã tạo dự án {ProjectName} ({pid}): 5 VW-RTU (cổng {rtuPort}) + 5 DCT20S (cổng {dctPort}), {VwModel.Sensors.Count} cảm biến, " +
            $"{VwModel.Signals.Count} kênh, máy thu thập {host}.");
        Console.WriteLine("Máy thu thập tự mở cổng nhận trong vòng 5 phút (lần lấy cấu hình kế tiếp).");
        return 0;
    }
}
