using System.Text.Json;

namespace AitoMonitoring.GiaLap;

/// <summary>
/// Tạo dự án giả lập Phase 1 qua API thiết lập một cửa (POST /api/v1/project-plan): 4 Z-8AI qua Ethernet (Modbus TCP tới chương trình giả lập trên máy này),
/// máy thu thập = máy này (tìm theo tên máy trong danh sách máy thu thập chưa gán), 30 cảm biến mực nước 4–20 mA thang 0–10 m, chu kỳ 5 phút,
/// ngưỡng vàng/cam/đỏ 7/8/9 m cho MN-05 (kịch bản vượt ngưỡng). Không truyền về cơ quan.
/// </summary>
public static class TaoDuAn
{
    public const string ProjectCode = "GIALAP-Z8AI";
    public const string ProjectName = "GIẢ LẬP – Z-8AI (Phase 1)";
    private const double Lat0 = 21.0285, Lon0 = 105.8542; // vị trí minh họa (Hà Nội) – chỉ để hiện trên bản đồ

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
            && string.Equals(m.GetProperty("hostname").GetString(), host, StringComparison.OrdinalIgnoreCase)).ToList();
        if (mine.Count == 0)
        {
            Console.WriteLine($"Chưa thấy máy thu thập \"{host}\" (chưa gán) trên website. Chạy máy thu thập một lần cho nó tự đăng ký (xem HUONG-DAN.md), rồi chạy lại lệnh này.");
            return 2;
        }
        var machineId = mine[0].GetProperty("machineId").GetString();

        var loggers = Enumerable.Range(1, Z8AiModel.Units).Select(u => new
        {
            dataloggerId = (Guid?)null, profileCode = "SENECA_Z8AI_R02", serial = $"GL-Z8-{u:00}",
            connection = new { kind = "COLLECTOR", gatewayKey = (string?)null, port = (string?)null, slaveId = u, baudRate = (int?)null, parity = (string?)null,
                stopBits = (int?)null, machineId, host = o.ModbusHost, tcpPort = o.ModbusPort },
            sensors = Enumerable.Range(1, Z8AiModel.Sensors).Where(s => Z8AiModel.Place(s).Unit == u).Select(s => new
            {
                pointId = (Guid?)null, name = Z8AiModel.Name(s), serial = $"GL-MN-{s:00}", sensorType = "MA_WATER_LEVEL", quantity = "WATER_LEVEL", unit = "m",
                method = "ANALOG_CURRENT_4_20", rangeMin = 0.0, rangeMax = 10.0,
                lat = Lat0 + 0.0009 * Math.Sin(s), lon = Lon0 + 0.0012 * Math.Cos(s), elevation = (double?)null,
                signals = new[]
                {
                    new
                    {
                        code = "", channel = Z8AiModel.Place(s).Channel.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        // 4–20 mA: X_LOW/X_HIGH do máy chủ suy từ dải đo rangeMin/rangeMax – không gửi kèm làm hệ số (máy chủ từ chối)
                        coefficients = new Dictionary<string, double>(), zeroR0 = (double?)null, zeroT0 = (double?)null,
                        direction = s == 5 ? ">" : null, yellow = s == 5 ? 7.0 : (double?)null, orange = s == 5 ? 8.0 : (double?)null, red = s == 5 ? 9.0 : (double?)null,
                    },
                },
                transferParameter = (string?)null,
            }).ToList(),
        }).ToList();
        var plan = new
        {
            project = new { projectId = (Guid?)null, customerId = (Guid?)null, newCustomerName = "AITOGY – giả lập", name = ProjectName, code = ProjectCode,
                timezone = "Asia/Ho_Chi_Minh", description = "Dự án giả lập 30 cảm biến Z-8AI (aito-gia-lap). Không phải số liệu thật.", address = "Giả lập",
                latitude = Lat0, longitude = Lon0, measureIntervalSeconds = 300 },
            transfer = (object?)null, gateways = Array.Empty<object>(), dataloggers = loggers,
        };
        var r = await api.PostAsync("/api/v1/project-plan", plan, ct);
        var pid = r.GetProperty("projectId").GetString();
        Directory.CreateDirectory(o.Dir);
        await File.WriteAllTextAsync(Path.Combine(o.Dir, "du-an.json"), JsonSerializer.Serialize(new { projectId = pid, code = ProjectCode, server = o.Server.ToString() }), ct);
        Console.WriteLine($"Đã tạo dự án {ProjectName} ({pid}): 4 Z-8AI qua {o.ModbusHost}:{o.ModbusPort}, 30 cảm biến, máy thu thập {host}.");
        if (r.TryGetProperty("notes", out var notes) && notes.ValueKind == JsonValueKind.Array)
            foreach (var n in notes.EnumerateArray()) Console.WriteLine("  · " + n.GetString());
        return 0;
    }
}
