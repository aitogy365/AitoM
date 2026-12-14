using System.Globalization;
using System.Text.Json;

namespace AitoMonitoring.GiaLap;

/// <summary>Vị trí một cảm biến trong lỗ khoan: lỗ 1–5, loại (PZ / LS / NK), độ sâu đặt (m dưới miệng lỗ), hệ số tải của lỗ.</summary>
public sealed record LkPlace(int Hole, string Kind, double Depth, double Lat, double Lon, double Elevation, double LoadFactor);

/// <summary>
/// DỰ ÁN MẪU 5 LỖ KHOAN (chủ dự án 04/12/2026): khu xử lý nền đất yếu GIẢ ĐỊNH dưới nền đắp – 5 lỗ khoan LK1…LK5 sâu 30 m, thẳng hàng hướng Đông,
/// cách nhau 5 m; mỗi lỗ 5 cảm biến dây rung (chủ dự án chọn «hỗn hợp»): 3 piezometer ở 8 / 16 / 24 m, 1 extensometer neo đáy 30 m (lún lớp 0–30 m),
/// 1 nhiệt kế ở 15 m. 25 kênh trên 2 Huasi DCT20S (LK1–LK3 bộ #1, LK4–LK5 bộ #2), đo mỗi giờ tròn, lịch sử từ 01/09/2026 rồi chạy mãi trên VPS.
/// Giá trị kỹ thuật "thật" theo mô hình cố kết (đắp 2 đợt) → tính NGƯỢC ra Hz bằng đúng công thức hãng như bộ Thác Bạc. Số liệu do bộ giả lập tạo ra.
/// </summary>
/// <remarks>
/// Mô hình: mực nước ngầm sâu 1,2 m ± 0,4 m theo mùa; nền đắp đợt 1 ngày 3–13 lên 2 m, đợt 2 ngày 33–43 lên 4 m (γ = 19 kN/m³ → 76 kPa);
/// lỗ giữa LK3 chịu đủ tải, LK2/LK4 0,9, LK1/LK5 (mép) 0,75; ứng suất giảm theo độ sâu 1 − 0,012·z; áp lực nước thặng dư (B = 0,95) tiêu tán
/// theo hằng số thời gian 20 + 2,2·z ngày (thoát nước mặt – càng sâu càng chậm); lún cố kết cuối 88 mm ở LK3 (T = 55 ngày) + từ biến nhỏ.
/// Sự cố cài sẵn: LK4-PZ16 đứt dây ngày 50–52 (không có số – mất dữ liệu đúng như thiết bị thật).
/// </remarks>
public static class LkModel
{
    public const int Holes = 5, PerHole = 5, Loggers = 2, ChannelsPerLogger = 16, IntervalSeconds = 3600;
    public const string ProjectCode = "MAU-LO-KHOAN";
    public const string ProjectName = "Quan trắc nền đất yếu – 5 lỗ khoan (dự án mẫu)";
    public const string WireBreakSensor = "LK4-PZ16";
    /// <summary>Lỗ LK1 (giả định) – các lỗ cách nhau 5 m về phía Đông.</summary>
    public const double Lat0 = 20.92100, Lon0 = 106.68300, CollarEl = 3.5, HoleDepth = 30, Spacing = 5;
    public const double FillUnitWeight = 19, PoreB = 0.95, FinalSettlementMm = 88;
    /// <summary>Lịch sử từ 01/09/2026 00:00 giờ Việt Nam (~3 tháng trước khi dựng dự án).</summary>
    public static readonly DateTimeOffset DefaultStart = new(2026, 9, 1, 0, 0, 0, TimeSpan.FromHours(7));
    /// <summary>Hai đợt đắp: (ngày bắt đầu, ngày xong, chiều cao tăng thêm m).</summary>
    public static readonly (double From, double To, double Height)[] Stages = [(3, 13, 2.0), (33, 43, 2.0)];
    private static readonly double[] HoleLoad = [0.75, 0.9, 1.0, 0.9, 0.75];

    public static string LoggerSerial(int logger) => $"MAULKDCT2{logger:00000}";
    public static string LoggerName(int logger) => $"DCT20S lỗ khoan #{logger}";
    public static int LoggerOf(int hole) => hole <= 3 ? 1 : 2;

    public static readonly IReadOnlyList<VwSensor> Sensors;
    public static readonly IReadOnlyDictionary<string, LkPlace> Places;
    public static readonly IReadOnlyList<VwSignal> Signals;

    static LkModel()
    {
        var list = new List<VwSensor>(); var places = new Dictionary<string, LkPlace>();
        static Dictionary<string, double> C(params (string K, double V)[] kv) => kv.ToDictionary(x => x.K, x => x.V);
        var lonPerM = 1 / (111320.0 * Math.Cos(Lat0 * Math.PI / 180));
        for (var h = 1; h <= Holes; h++)
        {
            var logger = LoggerOf(h); var ch = (h - (logger == 1 ? 1 : 4)) * PerHole;
            var lat = Math.Round(Lat0, 7); var lon = Math.Round(Lon0 + (h - 1) * Spacing * lonPerM, 7); var b = HoleLoad[h - 1];
            void Add(VwSensor s, string kind, double depth) { list.Add(s); places[s.Name] = new(h, kind, depth, lat, lon, Math.Round(CollarEl - depth, 2), b); }
            foreach (var (z, k) in new[] { (8.0, 0), (16.0, 1), (24.0, 2) })
            {
                var name = $"LK{h}-PZ{z:00}";
                // ngưỡng = thủy tĩnh khi mực nước ngầm cao nhất (0,8 m) + 45 / 65 / 85 % áp lực thặng dư lớn nhất có thể của lỗ
                double Th(double f) => Math.Round(U0(z, 0.8) + f * Excess(z, b), 0);
                (double, double, double) thr = (Th(0.45), Th(0.65), Th(0.85));
                Add(new(name, "VW_PIEZOMETER", "PRESSURE", "kPa", "GEOKON_LINEAR", "Geokon 4500S",
                    [new(name, "", logger, ++ch, VwFormula.GeokonLinear, C(("G", -0.155), ("K", 0.12)), 8800 + 40 * h + 15 * k, 25, 0, 1, thr)]), "PZ", z);
            }
            {
                var name = $"LK{h}-LS30";
                Add(new(name, "VW_EXTENSOMETER_1", "DISPLACEMENT", "mm", "GEOKON_LINEAR", "Geokon A-3 + 4450",
                    [new(name, "P1", logger, ++ch, VwFormula.GeokonLinear, C(("G", 0.025), ("K", 0.0)), 3000 + 50 * h, 25, 0, 1, (100, 120, 140))]), "LS", HoleDepth);
            }
            {
                var name = $"LK{h}-NK15";
                Add(new(name, "VW_TEMPERATURE_VW", "TEMPERATURE", "°C", "GEOKON_4700", "Geokon 4700",
                    [new(name, "", logger, ++ch, VwFormula.Geokon4700, C(("G", 0.012), ("R0", 1000 + 10 * h)), null, null, 0, 0, null)]), "NK", 15);
            }
        }
        Sensors = list; Places = places; Signals = [.. list.SelectMany(x => x.Signals)];
    }

    public static IEnumerable<VwSignal> OnLogger(int logger) => Signals.Where(s => s.Logger == logger).OrderBy(s => s.Channel);

    // ============================================================================ mô hình
    private const double Gamma = 9.80665;
    private static double Doy(DateTimeOffset t) { var l = DemoModel.Local(t); return l.DayOfYear + l.TimeOfDay.TotalDays; }

    /// <summary>Độ sâu mực nước ngầm (m): nông nhất cuối mùa mưa (~tháng 9), sâu nhất mùa khô.</summary>
    public static double WaterDepth(DateTimeOffset t) => 1.2 - 0.4 * Math.Sin(2 * Math.PI * (Doy(t) - 175) / 365.25);
    /// <summary>Áp lực thủy tĩnh tại độ sâu z với mực nước ngầm sâu dw.</summary>
    public static double U0(double z, double dw) => Gamma * (z - dw);
    /// <summary>Áp lực thặng dư lớn nhất có thể (đủ 4 m đắp, chưa tiêu tán) tại độ sâu z, lỗ có hệ số tải b.</summary>
    public static double Excess(double z, double b) => PoreB * b * (1 - 0.012 * z) * FillUnitWeight * Stages.Sum(s => s.Height);
    public static double FillHeight(double day) => Stages.Sum(s => s.Height * Math.Clamp((day - s.From) / (s.To - s.From), 0, 1));

    /// <summary>Đáp ứng của một đợt đắp tăng đều (a → b ngày) với phần còn lại exp(−Δt/T): ∫ (1/(b−a))·exp(−(t−τ)/T) dτ.</summary>
    private static double Remaining(double t, double a, double b, double tau)
    {
        if (t <= a) return 0;
        return t < b ? tau * (1 - Math.Exp(-(t - a) / tau)) / (b - a) : tau * (Math.Exp(-(t - b) / tau) - Math.Exp(-(t - a) / tau)) / (b - a);
    }
    /// <summary>Phần tải đã cố kết xong của một đợt (0…1 khi xét riêng đợt đó).</summary>
    private static double Consolidated(double t, double a, double b, double tau) => t <= a ? 0 : (Math.Min(t, b) - a) / (b - a) - Remaining(t, a, b, tau);

    public sealed record Scenario(DateTimeOffset Start, DateTimeOffset LiveFrom, int Seed = 20261204)
    {
        public double Days(DateTimeOffset t) => (t - Start).TotalDays;
        public bool WireBroken(string sensor, DateTimeOffset t) => sensor == WireBreakSensor && Days(t) is >= 50 and < 52;
    }

    /// <summary>Nhiệt độ đất (°C) ở độ sâu z: dao động năm tắt dần theo độ sâu, trễ pha; thêm gradien địa nhiệt.</summary>
    public static double GroundTemperature(DateTimeOffset t, double z)
    {
        var amp = 4.5 * Math.Exp(-z / 2.6);
        return 25.0 + 0.03 * z + amp * Math.Sin(2 * Math.PI * (Doy(t) - 115 - 11 * z) / 365.25);
    }

    /// <summary>Giá trị kỹ thuật thật: PZ kPa, LS mm (+ là lún), NK °C.</summary>
    public static double Engineering(Scenario sc, VwSignal s, DateTimeOffset t)
    {
        var p = Places[s.Sensor]; var d = sc.Days(t); var n = Hash01(sc.Seed, s.Output, t.ToUnixTimeSeconds() / 60) - 0.5;
        switch (p.Kind)
        {
            case "PZ":
            {
                var tau = 20 + 2.2 * p.Depth;
                var rate = Stages.Sum(st => FillUnitWeight * st.Height * Remaining(d, st.From, st.To, tau));
                return U0(p.Depth, WaterDepth(t)) + PoreB * p.LoadFactor * (1 - 0.012 * p.Depth) * rate + n * 0.6;
            }
            case "LS":
            {
                var total = Stages.Sum(st => st.Height); const double tau = 55;
                var c = Stages.Sum(st => st.Height / total * Consolidated(d, st.From, st.To, tau));
                var creep = d > Stages[^1].To ? 2.5 * Math.Log(1 + (d - Stages[^1].To) / 30) : 0;
                return p.LoadFactor * (FinalSettlementMm * c + creep) + n * 0.05;
            }
            case "NK": return GroundTemperature(t, p.Depth) + n * 0.02;
            default: throw new ArgumentOutOfRangeException(nameof(s), s.Sensor);
        }
    }

    /// <summary>Nhiệt độ tại cảm biến: PZ/NK theo độ sâu đặt; extensometer – đầu đo ở miệng lỗ (0,5 m) nên theo mùa rõ hơn.</summary>
    public static double SensorTemperature(Scenario sc, VwSignal s, DateTimeOffset t)
    {
        var p = Places[s.Sensor];
        return GroundTemperature(t, p.Kind == "LS" ? 0.5 : p.Depth) + (Hash01(sc.Seed, s.Output + "T", t.ToUnixTimeSeconds() / 60) - 0.5) * 0.04;
    }

    /// <summary>Một lần đo: Hz làm tròn 0,1; °C làm tròn 0,01. Đứt dây → không có kênh.</summary>
    public static VwModel.Reading Read(Scenario sc, VwSignal s, DateTimeOffset mark)
    {
        var e = Engineering(sc, s, mark);
        var t = SensorTemperature(sc, s, mark);
        if (sc.WireBroken(s.Sensor, mark)) return new(s, null, null, e);
        var hz = Math.Round(Math.Sqrt(VwModel.InvertDigit(s, e, t) * 1000.0), 1, MidpointRounding.AwayFromZero);
        return new(s, hz, Math.Round(t, 2, MidpointRounding.AwayFromZero), e);
    }

    private static double Hash01(int seed, string key, long slot)
    {
        unchecked
        {
            ulong h = 1469598103934665603UL ^ (ulong)seed;
            foreach (var ch in key) { h ^= ch; h *= 1099511628211UL; }
            h ^= (ulong)slot; h *= 1099511628211UL; h ^= h >> 29;
            return (h % 1_000_000UL) / 1_000_000.0;
        }
    }

    // ============================================================================ gói nhập dự án (lệnh máy chủ "nhap-du-an")
    public static object Plan(DateTimeOffset effectiveFrom) => new
    {
        project = new
        {
            projectId = (Guid?)null, customerId = (Guid?)null, newCustomerName = TaoDuAnMau.CustomerName, name = ProjectName, code = ProjectCode, timezone = DemoModel.Zone,
            description = "DỰ ÁN MẪU: khu xử lý nền đất yếu dưới nền đắp (giả định) – 5 lỗ khoan sâu 30 m cách nhau 5 m, mỗi lỗ 3 piezometer (8/16/24 m), "
                + "1 extensometer neo đáy 30 m, 1 nhiệt kế 15 m; đắp 2 đợt (2 m + 2 m), đo mỗi giờ. Số liệu do bộ giả lập tạo ra – không phải số liệu thật.",
            address = "Công trình giả định", latitude = Lat0, longitude = Math.Round(Lon0 + 2 * Spacing / (111320.0 * Math.Cos(Lat0 * Math.PI / 180)), 7),
            measureIntervalSeconds = IntervalSeconds, effectiveFrom,
        },
        transfer = (object?)null, gateways = Array.Empty<object>(),
        dataloggers = Enumerable.Range(1, Loggers).Select(l => new
        {
            dataloggerId = (Guid?)null, profileCode = DemoModel.ProfileCode, serial = LoggerSerial(l),
            connection = new { kind = "COLLECTOR", gatewayKey = (string?)null, port = (string?)null, slaveId = (int?)null, baudRate = (int?)null, parity = (string?)null,
                stopBits = (int?)null, machineId = (Guid?)null, listenPort = TaoDuAnMau.ListenPort, clockTimezone = DemoModel.Zone },
            sensors = Sensors.Where(s => s.Signals[0].Logger == l).Select(s =>
            {
                var p = Places[s.Name];
                return new
                {
                    pointId = (Guid?)null, name = s.Name, serial = "MAU-" + s.Name, sensorType = s.SensorType, quantity = s.Quantity, unit = s.Unit, method = s.Method,
                    rangeMin = (double?)null, rangeMax = (double?)null, lat = p.Lat, lon = p.Lon, elevation = (double?)p.Elevation,
                    signals = s.Signals.Select(g => new
                    {
                        code = g.Code, channel = g.Channel.ToString(CultureInfo.InvariantCulture), coefficients = g.Coef, zeroR0 = g.R0, zeroT0 = g.R0 is null ? null : g.T0,
                        direction = g.Thresholds is null ? null : ">", yellow = g.Thresholds?.Y, orange = g.Thresholds?.O, red = g.Thresholds?.R,
                    }).ToList(),
                    transferParameter = (string?)null,
                    // «Dữ liệu đo» (đầu mục menu Dữ liệu); nhiệt kế đất chưa có thuật ngữ đã duyệt → để trống, nhóm theo «Nhiệt độ»
                    quantityTerm = p.Kind switch { "PZ" => "PORE_WATER_PRESSURE", "LS" => "SETTLEMENT", _ => (string?)null },
                };
            }).ToList(),
        }).ToList(),
    };

    /// <summary>xuat-du-an-lo-khoan: gói nhập (bản thiết lập + máy thu thập GIA-LAP-DEMO dùng chung với Thác Bạc).</summary>
    public static int Export(Options o)
    {
        Console.Out.Write(JsonSerializer.Serialize(new { plan = Plan(o.DemoStart ?? DefaultStart), machineHostname = TaoDuAnMau.MachineHost }));
        return 0;
    }
}
