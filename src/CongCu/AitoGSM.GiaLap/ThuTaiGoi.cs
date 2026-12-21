using System.Globalization;
using System.Text.Json;

namespace AitoGSM.GiaLap;

/// <summary>
/// QM-15 – gói nhập dự án thử tải cho lệnh máy chủ «AitoGSM.Api nhap-du-an -» (cùng đường lưu với trình thiết lập): dự án GIALAP-THU-TAI, G gateway DCT20S ảo
/// (serial GLTT…, kết nối qua máy thu thập ảo THU-TAI-GIALAP), N cảm biến dây rung Geokon 4500S (Hz + °C thô, máy chủ tính áp lực kPa) đặt theo lưới trên
/// Bản đồ; chỉ cảm biến cảnh báo (TT-0050, TT-0150 …) có ngưỡng 30/40/50 kPa. Hiệu lực từ --bat-dau (mặc định 400 ngày trước) để nạp được 1 năm lịch sử.
/// </summary>
public static class ThuTaiGoi
{
    public const double Lat0 = 16.05, Lon0 = 108.05, Buoc = 0.0006;

    public static object Bundle(ThuTaiCauHinh c, DateTimeOffset effectiveFrom)
    {
        var cot = (int)Math.Ceiling(Math.Sqrt(c.CamBien));
        return new
        {
            plan = new
            {
                project = new
                {
                    projectId = (Guid?)null, customerId = (Guid?)null, newCustomerName = TaoDuAnMau.CustomerName, name = ThuTaiModel.ProjectName, code = ThuTaiModel.ProjectCode,
                    timezone = DemoModel.Zone,
                    description = $"DỰ ÁN GIẢ LẬP THỬ TẢI (QM-15): {c.CamBien} cảm biến dây rung trên {c.Gateway} DCT20S ảo, đo mỗi {c.ChuKyPhut} phút. "
                        + "Số liệu do bộ thử tải tạo ra – không phải số liệu thật. Ngưỡng ở TT-xx50 là ngưỡng MẪU, không phải ngưỡng thiết kế.",
                    address = "Công trình giả định", latitude = (double?)Lat0, longitude = (double?)Lon0,
                    measureIntervalSeconds = c.ChuKyPhut * 60, effectiveFrom,
                },
                transfer = (object?)null, gateways = Array.Empty<object>(),
                dataloggers = Enumerable.Range(1, c.Gateway).Select(g => new
                {
                    dataloggerId = (Guid?)null, profileCode = DemoModel.ProfileCode, serial = ThuTaiModel.SerialGateway(g),
                    connection = new { kind = "COLLECTOR", gatewayKey = (string?)null, port = (string?)null, slaveId = (int?)null, baudRate = (int?)null, parity = (string?)null,
                        stopBits = (int?)null, machineId = (Guid?)null, listenPort = TaoDuAnMau.ListenPort, clockTimezone = DemoModel.Zone },
                    sensors = Enumerable.Range(1, c.CamBien).Where(i => ThuTaiModel.GatewayCua(i, c) == g).Select((i, k) =>
                    {
                        var canhBao = ThuTaiModel.LaCamBienCanhBao(i);
                        return new
                        {
                            pointId = (Guid?)null, name = ThuTaiModel.TenCamBien(i), serial = "TT-" + i.ToString("00000", CultureInfo.InvariantCulture),
                            sensorType = "VW_PIEZOMETER", quantity = "PRESSURE", unit = "kPa", method = "GEOKON_LINEAR",
                            rangeMin = (double?)null, rangeMax = (double?)null,
                            lat = (double?)Math.Round(Lat0 + (i - 1) / cot * Buoc, 6), lon = (double?)Math.Round(Lon0 + (i - 1) % cot * Buoc, 6), elevation = (double?)null,
                            signals = new[]
                            {
                                new
                                {
                                    code = "", channel = (k + 1).ToString(CultureInfo.InvariantCulture),
                                    coefficients = new Dictionary<string, double> { ["G"] = ThuTaiModel.HeSoG, ["K"] = ThuTaiModel.HeSoK },
                                    zeroR0 = (double?)ThuTaiModel.SoDocZero(i), zeroT0 = (double?)ThuTaiModel.T0,
                                    direction = canhBao ? ">" : null,
                                    yellow = canhBao ? (double?)ThuTaiModel.NguongVang : null, orange = canhBao ? (double?)ThuTaiModel.NguongCam : null,
                                    red = canhBao ? (double?)ThuTaiModel.NguongDo : null,
                                },
                            },
                            transferParameter = (string?)null,
                            quantityTerm = "PORE_WATER_PRESSURE",
                        };
                    }).ToList(),
                }).ToList(),
            },
            machineHostname = ThuTaiModel.MachineHost,
        };
    }

    /// <summary>xuat-du-an-thu-tai: in gói nhập (UTF-8) ra màn hình.</summary>
    public static int Export(ThuTaiOptions o)
    {
        var from = o.BatDau ?? new DateTimeOffset(DateTime.UtcNow.Date.AddDays(-400), TimeSpan.Zero).ToOffset(TimeSpan.FromHours(7));
        Console.Out.Write(JsonSerializer.Serialize(Bundle(o.CauHinh, from)));
        return 0;
    }
}
