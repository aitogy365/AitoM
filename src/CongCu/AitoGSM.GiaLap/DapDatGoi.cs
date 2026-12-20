using System.Globalization;
using System.Text.Json;

namespace AitoGSM.GiaLap;

/// <summary>
/// Gói nhập dự án đập đất giả lập (lệnh máy chủ «AitoGSM.Api nhap-du-an -», chủ dự án duyệt 20/12/2026): bản thiết lập 11 DCT20S / 139 điểm đo (máy thu thập
/// GIA-LAP-DEMO dùng chung, cổng 5021), tọa độ VN-2000 của từng điểm (máy chủ tự đổi sang WGS-84 bằng thư viện chuyển hệ của mình → Bản đồ và Đồ họa trùng nhau),
/// tuyến quan trắc T1, 7 bản vẽ DXF + vị trí cảm biến trên mặt cắt, vai trò mực nước hồ / hạ lưu (đường MNTL / MNHL trên mặt cắt), tài khoản xem cho khách.
/// </summary>
public static class DapDatGoi
{
    public static object Plan(DateTimeOffset effectiveFrom) => new
    {
        project = new
        {
            projectId = (Guid?)null, customerId = (Guid?)null, newCustomerName = TaoDuAnMau.CustomerName, name = DapDatModel.ProjectName, code = DapDatModel.ProjectCode,
            timezone = DemoModel.Zone,
            description = "DỰ ÁN GIẢ LẬP: đập đất lõi sét (công trình giả định) dài 600 m, cao 32 m, cống lấy nước K0+120, tràn xả lũ vai phải; 150 đầu đo dây rung "
                + "(139 điểm đo, 153 kênh) trên 11 Huasi DCT20S có 4G, đo mỗi 5 phút; 20 đại lượng đo. Số liệu do bộ giả lập tạo ra – không phải số liệu thật.",
            address = "Công trình giả định", latitude = (double?)null, longitude = (double?)null,
            measureIntervalSeconds = DapDatModel.IntervalSeconds, effectiveFrom,
        },
        transfer = (object?)null, gateways = Array.Empty<object>(),
        dataloggers = Enumerable.Range(1, DapDatModel.Loggers).Select(l => new
        {
            dataloggerId = (Guid?)null, profileCode = DemoModel.ProfileCode, serial = DapDatModel.LoggerSerial(l),
            connection = new { kind = "COLLECTOR", gatewayKey = (string?)null, port = (string?)null, slaveId = (int?)null, baudRate = (int?)null, parity = (string?)null,
                stopBits = (int?)null, machineId = (Guid?)null, listenPort = TaoDuAnMau.ListenPort, clockTimezone = DemoModel.Zone },
            sensors = DapDatModel.Sensors.Where(s => s.Signals[0].Logger == l).Select(s =>
            {
                var p = DapDatModel.Places[s.Name];
                return new
                {
                    pointId = (Guid?)null, name = s.Name, serial = "MAU-" + s.Name, sensorType = s.SensorType, quantity = s.Quantity, unit = s.Unit, method = s.Method,
                    rangeMin = (double?)null, rangeMax = (double?)null, lat = (double?)null, lon = (double?)null, elevation = (double?)Math.Round(p.Z, 3),
                    signals = s.Signals.Select(g => new
                    {
                        code = g.Code, channel = g.Channel.ToString(CultureInfo.InvariantCulture), coefficients = g.Coef, zeroR0 = g.R0, zeroT0 = g.R0 is null ? null : g.T0,
                        direction = g.Thresholds is null ? null : ">", yellow = g.Thresholds?.Y, orange = g.Thresholds?.O, red = g.Thresholds?.R,
                    }).ToList(),
                    transferParameter = (string?)null,
                    quantityTerm = p.Term,
                };
            }).ToList(),
        }).ToList(),
    };

    public static object Bundle(DateTimeOffset start, string? viewerEmail)
    {
        var (e0, n0) = DapDatModel.PlanXY(0, 0); var (e1, n1) = DapDatModel.PlanXY(DdBanVe.LineEnd, 0);
        return new
        {
            plan = Plan(start),
            machineHostname = TaoDuAnMau.MachineHost,
            coordinates = new
            {
                crsId = DapDatModel.CrsId,
                points = DapDatModel.Places.ToDictionary(kv => kv.Key, kv => { var (e, n) = DapDatModel.PlanXY(kv.Value.Ch, kv.Value.Off); return new[] { e, n }; }),
            },
            lines = new[]
            {
                new { code = DdBanVe.LineCode, name = "Tim đập", description = "Tuyến quan trắc theo tim đập K0+000 (vai trái) → K0+650 (qua ngưỡng tràn) – giả định",
                    geometry = new[] { new[] { e0, n0 }, new[] { e1, n1 } }, chainageOrigin = 0.0, sectionHalfWidth = DdBanVe.SectionHalfWidth, planDrawing = "TMB-01" },
            },
            drawings = DdBanVe.All().Select(d => new
            {
                code = d.Code, name = d.Name, group = d.Group, fileName = d.FileName, dxf = d.Dxf, crsId = d.CrsId, line = d.Group == "TMB" ? null : DdBanVe.LineCode,
                chainage = d.Chainage, viewDir = d.ViewDir, scaleH = (double?)d.ScaleH, scaleV = d.ScaleV, xOriginM = d.XOriginM, sortOrder = (int?)d.SortOrder,
                placements = d.Placements,
            }).ToList(),
            roles = new[] { new { sensor = "MNH-01", role = "RESERVOIR_UP" }, new { sensor = "MHL-01", role = "RESERVOIR_DOWN" } },
            viewer = string.IsNullOrWhiteSpace(viewerEmail) ? null : new { email = viewerEmail, displayName = "Khách xem dự án giả lập đập đất" },
        };
    }

    /// <summary>xuat-du-an-dap-dat: in gói nhập ra màn hình (UTF-8) cho «AitoGSM.Api nhap-du-an -».</summary>
    public static int Export(Options o)
    {
        Console.Out.Write(JsonSerializer.Serialize(Bundle(o.DemoStart ?? DapDatModel.DefaultStart, o.ViewerEmail)));
        return 0;
    }
}
