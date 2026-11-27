using System.Globalization;

namespace AitoMonitoring.GiaLap;

/// <summary>Vị trí và đặc tính của một cảm biến trên đập mẫu (để tính giá trị "thật" theo mùa / mực nước hồ).</summary>
/// <param name="Zone">Thuong = mái thượng lưu, Loi = lõi, Ha = hạ lưu, Tran = bê tông tràn, Than = thân đập.</param>
/// <param name="K">Hệ số truyền áp (PZ), tỉ lệ ảnh hưởng mực nước (EP) …</param>
/// <param name="LagDays">Độ trễ phản ứng theo mực nước hồ (ngày).</param>
/// <param name="P0">Giá trị nền (đơn vị đầu ra của cảm biến; PZ ACE vẫn tính bằng kPa rồi đổi).</param>
public sealed record DemoPlace(string Zone, double K, double LagDays, double P0, double Lat, double Lon, double Elevation);

/// <summary>
/// Dự án MẪU để quảng cáo (chủ dự án duyệt 27/11/2026): đập đất hồ chứa giả định, 100 cảm biến dây rung trên 7 Huasi DCT20S (16 kênh/bộ, dùng 105 kênh),
/// đo mỗi giờ tròn. 10 tháng lịch sử nạp một lần rồi chạy mãi. Giá trị kỹ thuật "thật" chọn trước theo mùa / mực nước hồ → tính NGƯỢC ra Hz như Phase 2
/// (cùng loại cảm biến, hãng, công thức, hệ số đã kiểm thử khớp lõi tính máy chủ). Tên công trình là GIẢ ĐỊNH.
/// </summary>
/// <remarks>
/// Sự kiện: lũ 15–25/9 (mực nước hồ lên 36,6 m – PZ thượng lưu vượt vàng/cam, lõi vượt vàng); PZ-17 đứt dây 12–14/5; bảo trì datalogger #3 sáng 8/7 (3 giờ không đo).
/// Chỉ khi chạy THẬT (từ LiveFrom): PZ-05 vượt ngưỡng vàng mỗi thứ Ba 10–13 giờ; DCT20S #4 mất kết nối Chủ nhật đầu tháng 02–08 giờ rồi gửi bù.
/// </remarks>
public static class DemoModel
{
    public const int Loggers = 7, ChannelsPerLogger = 16, IntervalSeconds = 3600;
    public const string Zone = "Asia/Ho_Chi_Minh", ProfileCode = "HUASI_DCT20S_R02";
    public static readonly TimeZoneInfo Tz = TimeZoneInfo.FindSystemTimeZoneById(Zone);
    public const string AlarmSensor = "PZ-05", WireBreakSensor = "PZ-17";
    public const int MaintenanceLogger = 3, OutageLogger = 4;
    /// <summary>Tim đập (giả định) – trục đập chạy Tây–Đông, thượng lưu phía Bắc.</summary>
    public const double Lat0 = 21.1540, Lon0 = 105.4120;

    public static string LoggerSerial(int logger) => $"MAUDCT20S{logger:00000}";
    public static string LoggerName(int logger) => $"DCT20S #{logger}";

    public static readonly IReadOnlyList<VwSensor> Sensors;
    public static readonly IReadOnlyDictionary<string, DemoPlace> Places;
    public static readonly IReadOnlyList<VwSignal> Signals;

    static DemoModel()
    {
        var (s, p) = Build();
        Sensors = s; Places = p;
        Signals = [.. s.SelectMany(x => x.Signals)];
    }

    public static IEnumerable<VwSignal> OnLogger(int logger) => Signals.Where(s => s.Logger == logger).OrderBy(s => s.Channel);

    // ============================================================================ bố trí
    private static (List<VwSensor>, Dictionary<string, DemoPlace>) Build()
    {
        var list = new List<VwSensor>();
        var places = new Dictionary<string, DemoPlace>();
        var slot = 0;
        (int Logger, int Channel) Next() { var x = slot++; return (x / ChannelsPerLogger + 1, x % ChannelsPerLogger + 1); }
        static Dictionary<string, double> C(params (string K, double V)[] kv) => kv.ToDictionary(x => x.K, x => x.V);
        // mặt cắt K0+100 … K0+400 dọc trục đập (~ 100 m/mặt cắt); thượng lưu lệch Bắc, hạ lưu lệch Nam
        (double Lat, double Lon) At(int section, double offsetNorthM, double alongM = 0) =>
            (Lat0 + offsetNorthM / 111320.0, Lon0 + (section * 100 - 250 + alongM) / (111320.0 * Math.Cos(Lat0 * Math.PI / 180)));
        void Add(VwSensor s, DemoPlace pl) { list.Add(s); places[s.Name] = pl; }

        // ---- 40 áp lực nước lỗ rỗng: thượng lưu 1–10, lõi 11–25, hạ lưu 26–40; hãng GINTEC XTP 1–12, Geokon 4500 13–28, ACE 29–40
        for (var i = 1; i <= 40; i++)
        {
            var (l, ch) = Next();
            var name = $"PZ-{i:00}";
            var sec = (i - 1) % 4 + 1;
            var (zone, k, lag, p0, north, elev) = i <= 10 ? ("Thuong", 0.86 + 0.01 * (i % 5), 0.5 + 0.3 * (i % 4), 40 + 4 * (i % 5), 18.0, 12.0)
                : i <= 25 ? ("Loi", 0.55 + 0.02 * (i % 6), 3 + 0.8 * (i % 5), 30 + 3 * (i % 6), 0.0, 10.0)
                : ("Ha", 0.22 + 0.02 * (i % 5), 8 + 1.2 * (i % 6), 20 + 2 * (i % 5), -22.0, 8.0);
            var (la, lo) = At(sec, north, 6 * (i % 3));
            var pl = new DemoPlace(zone, k, lag, p0, la, lo, elev);
            var thr = PzThresholds(pl);
            VwSensor s = i <= 12
                ? new(name, "VW_PIEZOMETER", "PRESSURE", "kPa", "GINTEC_XTP", "GINTEC XTP",
                    [new(name, "", l, ch, VwFormula.GintecXtp, C(("k", 0.16), ("b", 0.08)), 8600 + 40 * i, 25, 150, 5, thr)])
                : i <= 28
                ? new(name, "VW_PIEZOMETER", "PRESSURE", "kPa", "GEOKON_LINEAR", "Geokon 4500",
                    [new(name, "", l, ch, VwFormula.GeokonLinear, C(("G", -0.155), ("K", 0.12)), 8800 + 30 * i, 25, 120, 4, thr)])
                : new(name, "VW_PIEZOMETER", "PRESSURE", "kg/cm²", "ACE_LINEAR", "ACE 1510",
                    [new(name, "", l, ch, VwFormula.AceLinear, C(("GF", -0.0016), ("Tct", 0.0004)), 9000 + 20 * i, 25, 1.0, 0.04,
                        thr is { } t ? (t.Y / KpaPerKgCm2, t.O / KpaPerKgCm2, t.R / KpaPerKgCm2) : null)]);
            Add(s, pl);
        }
        // ---- 15 áp lực đất (Geokon 4800) trong lõi và nền
        for (var i = 1; i <= 15; i++)
        {
            var (l, ch) = Next();
            var (la, lo) = At((i - 1) % 4 + 1, i % 2 == 0 ? 4 : -4, 3 * (i % 3));
            Add(new($"EP-{i:00}", "VW_EARTH_PRESSURE", "PRESSURE", "kPa", "GEOKON_LINEAR", "Geokon 4800",
                [new($"EP-{i:00}", "", l, ch, VwFormula.GeokonLinear, C(("G", -0.25), ("K", 0.15)), 7500 + 40 * i, 25, 200, 3, null)]),
                new DemoPlace("Than", 0.3 + 0.05 * (i % 5), 5, 140 + 9 * i, la, lo, 6 + i % 4));
        }
        // ---- 15 biến dạng bê tông tràn xả lũ (Geokon 4200) – tràn ở vai phải đập
        for (var i = 1; i <= 15; i++)
        {
            var (l, ch) = Next();
            var (la, lo) = At(5, -30 - 3 * (i % 5), 10 + 4 * i);
            Add(new($"SG-{i:00}", "VW_STRAIN", "STRAIN", "µε", "GEOKON_4200", "Geokon 4200",
                [new($"SG-{i:00}", "", l, ch, VwFormula.Geokon4200, C(("B", 0.96), ("G", 3.304), ("C1", 12.2)), 2500 + 20 * i, 25, -40, 20, null)]),
                new DemoPlace("Tran", 1, 0, -110 + 12 * i, la, lo, 30));
        }
        // ---- 10 đo khe nối tràn (Geokon 4400)
        for (var i = 1; i <= 10; i++)
        {
            var (l, ch) = Next();
            var (la, lo) = At(5, -32, 8 + 7 * i);
            Add(new($"KN-{i:00}", "VW_CRACKMETER", "DISPLACEMENT", "mm", "GEOKON_JOINT", "Geokon 4400 (50 mm)",
                [new($"KN-{i:00}", "", l, ch, VwFormula.GeokonJoint, C(("G", 0.0125), ("M", 0.000376), ("B", 0.328), ("L", 162)), 3000 + 25 * i, 25, 2, 0.3, null)]),
                new DemoPlace("Tran", 1, 0, 0.8 + 0.25 * i, la, lo, 30));
        }
        // ---- 5 nghiêng 2 trục (Geokon 6350) trên tường tràn – 2 kênh liền nhau, cùng datalogger
        for (var i = 1; i <= 5; i++)
        {
            var (la1, ch1) = Next(); var (lb, chb) = Next();
            var name = $"NG-{i:00}";
            var (la, lo) = At(5, -26, 12 * i);
            Add(new(name, "VW_TILTMETER_2", "TILT", "°", "GEOKON_LINEAR", "Geokon 6350",
            [
                new(name, "A", la1, ch1, VwFormula.GeokonLinear, C(("G", 0.00045), ("K", 0.0002)), 7000 + 40 * i, 25, 0.1, 0.05, null),
                new(name, "B", lb, chb, VwFormula.GeokonLinear, C(("G", 0.00045), ("K", 0.0002)), 7100 + 40 * i, 25, 0.1, 0.05, null),
            ]), new DemoPlace("Tran", 1, 0, 0.05 * i - 0.12, la, lo, 32));
        }
        // ---- 5 lực neo tường tràn
        for (var i = 1; i <= 5; i++)
        {
            var (l, ch) = Next();
            var (la, lo) = At(5, -28, 6 + 12 * i);
            Add(new($"LN-{i:00}", "VW_LOAD_CELL", "FORCE", "kN", "VW_LINEAR", "Load cell – công thức chung",
                [new($"LN-{i:00}", "", l, ch, VwFormula.VwLinear, C(("G", -0.4), ("K", 0.3)), 7600 + 60 * i, 25, 500, 10, null)]),
                new DemoPlace("Tran", 1, 0, 460 + 35 * i, la, lo, 31));
        }
        // ---- 10 nhiệt kế dây rung: 1–5 thân đập (Geokon 4700), 6–10 bê tông tràn (ACE 1010)
        for (var i = 1; i <= 10; i++)
        {
            var (l, ch) = Next();
            var name = $"NK-{i:00}";
            var (la, lo) = i <= 5 ? At(i % 4 + 1, 2, 5) : At(5, -31, 10 * (i - 5));
            Add(i <= 5
                ? new(name, "VW_TEMPERATURE_VW", "TEMPERATURE", "°C", "GEOKON_4700", "Geokon 4700",
                    [new(name, "", l, ch, VwFormula.Geokon4700, C(("G", 0.012), ("R0", 1000 + 10 * i)), null, null, 0, 0, null)])
                : new(name, "VW_TEMPERATURE_VW", "TEMPERATURE", "°C", "ACE_1010", "ACE 1010",
                    [new(name, "", l, ch, VwFormula.Ace1010, C(("GF", 0.011), ("ZR", 1200 + 10 * i)), null, null, 0, 0, null)]),
                new DemoPlace(i <= 5 ? "Than" : "Tran", 1, 0, 0, la, lo, i <= 5 ? 10 : 30));
        }
        return (list, places);
    }

    public const double KpaPerKgCm2 = 98.0665;
    private const double Gamma = 9.81, H0 = 20;

    /// <summary>Ngưỡng PZ theo mực nước hồ tương ứng: vàng 34,5 / 35,3 / 36,2 m (thượng lưu / lõi / hạ lưu), cam +1,2 m, đỏ +3 m.</summary>
    private static (double Y, double O, double R) PzThresholds(DemoPlace p)
    {
        var hy = p.Zone switch { "Thuong" => 34.5, "Loi" => 35.3, _ => 36.2 };
        double P(double h) => Math.Round(p.P0 + p.K * Gamma * (h - H0), 1);
        return (P(hy), P(hy + 1.2), P(hy + 3));
    }

    // ============================================================================ môi trường
    private static readonly double[] AirMonthly = [16.4, 17.0, 20.2, 23.7, 27.3, 28.8, 28.9, 28.2, 27.2, 24.6, 21.4, 18.2];
    /// <summary>Mực nước hồ (m) theo ngày trong năm: mùa khô hạ dần, mùa mưa lên, lũ 15–25/9 đỉnh 36,6 m ngày 19/9.</summary>
    private static readonly (double Doy, double H)[] Reservoir =
        [(1, 32.0), (60, 29.0), (120, 25.5), (165, 24.0), (190, 25.0), (213, 28.0), (243, 31.5), (255, 32.5), (258, 34.0), (262, 36.6), (266, 35.8),
         (273, 34.6), (290, 34.0), (320, 33.6), (367, 32.0)];

    public static DateTime Local(DateTimeOffset utc) => TimeZoneInfo.ConvertTime(utc, Tz).DateTime;
    private static double Doy(DateTime local) => local.DayOfYear + local.TimeOfDay.TotalDays;

    /// <summary>Nhiệt độ không khí (°C): trung bình tháng (nội suy) + biên độ ngày ±3 °C, cao nhất 14 giờ.</summary>
    public static double AirTemperature(DateTimeOffset t)
    {
        var l = Local(t);
        var m = (Doy(l) - 15.0) / 30.44;
        var i0 = (int)Math.Floor(m);
        var f = m - i0;
        var a = AirMonthly[((i0 % 12) + 12) % 12]; var b = AirMonthly[(((i0 + 1) % 12) + 12) % 12];
        return a + (b - a) * f + 3 * Math.Cos(2 * Math.PI * (l.TimeOfDay.TotalHours - 14) / 24);
    }

    public static double ReservoirLevel(DateTimeOffset t)
    {
        var d = Doy(Local(t));
        for (var i = 1; i < Reservoir.Length; i++)
            if (d <= Reservoir[i].Doy)
            {
                var (d0, h0) = Reservoir[i - 1]; var (d1, h1) = Reservoir[i];
                var x = (d - d0) / (d1 - d0);
                return h0 + (h1 - h0) * (0.5 - 0.5 * Math.Cos(Math.PI * x)); // nối mềm giữa các mốc
            }
        return Reservoir[^1].H;
    }

    /// <summary>Nhiệt độ bê tông tràn: theo nhiệt độ không khí trễ 7 ngày (trung bình ngày) + biên độ ngày 1,2 °C (cao nhất 16 giờ).</summary>
    public static double ConcreteTemperature(DateTimeOffset t)
    {
        var lagged = 0.0;
        for (var k = 0; k < 4; k++) lagged += AirTemperature(t - TimeSpan.FromDays(7 + k * 0.25)) / 4;
        return lagged + 1.2 * Math.Cos(2 * Math.PI * (Local(t).TimeOfDay.TotalHours - 16) / 24);
    }

    /// <summary>Nhiệt độ trong thân đập đất: dao động mùa nhỏ, trễ 2 tháng.</summary>
    public static double BodyTemperature(DateTimeOffset t) => 23.5 + 1.6 * Math.Sin(2 * Math.PI * (Doy(Local(t)) - 140) / 365.25);

    // ============================================================================ kịch bản
    /// <summary>Kịch bản: lịch sử từ <paramref name="Start"/>; từ <paramref name="LiveFrom"/> là chạy thật (cảnh báo hằng tuần, mất kết nối hằng tháng).</summary>
    public sealed record Scenario(DateTimeOffset Start, DateTimeOffset LiveFrom, int Seed = 20261127)
    {
        /// <summary>PZ-05 vượt vàng mỗi thứ Ba: 0 lúc 9 giờ và 14 giờ, 1 từ 10 tới 13 giờ (giờ Việt Nam) – chỉ khi chạy thật.</summary>
        public double WeeklyAlarm(string sensor, DateTimeOffset t)
        {
            if (sensor != AlarmSensor || t < LiveFrom) return 0;
            var l = Local(t);
            if (l.DayOfWeek != DayOfWeek.Tuesday) return 0;
            var h = l.TimeOfDay.TotalHours;
            return h is >= 10 and <= 13 ? 1 : h is > 9 and < 10 ? h - 9 : h is > 13 and < 14 ? 14 - h : 0;
        }

        /// <summary>Đứt dây PZ-17: 12/5 08:00 → 14/5 08:00 (mọi năm trong khoảng chạy).</summary>
        public static bool WireBroken(string sensor, DateTimeOffset t)
        {
            if (sensor != WireBreakSensor) return false;
            var l = Local(t);
            var a = new DateTime(l.Year, 5, 12, 8, 0, 0); var b = a.AddDays(2);
            return l >= a && l < b;
        }

        /// <summary>Bảo trì datalogger #3: 8/7 08:00 → 11:00 không đo (mốc 08, 09, 10 giờ).</summary>
        public static bool InMaintenance(int logger, DateTimeOffset mark)
        {
            if (logger != MaintenanceLogger) return false;
            var l = Local(mark);
            return l.Month == 7 && l.Day == 8 && l.Hour is >= 8 and < 11;
        }

        public static (DateTime From, DateTime To) Maintenance(int year) => (new DateTime(year, 7, 8, 8, 0, 0), new DateTime(year, 7, 8, 11, 0, 0));

        /// <summary>DCT20S #4 mất kết nối Chủ nhật đầu tháng 02:00–08:00 rồi gửi bù – chỉ khi chạy thật.</summary>
        public bool InOutage(int logger, DateTimeOffset now)
        {
            if (logger != OutageLogger || now < LiveFrom) return false;
            var l = Local(now);
            return l.DayOfWeek == DayOfWeek.Sunday && l.Day <= 7 && l.Hour is >= 2 and < 8;
        }

        public double Days(DateTimeOffset t) => Math.Max(0, (t - Start).TotalDays);
    }

    /// <summary>Nhiệt độ tại cảm biến (nhiệt điện trở kênh), °C.</summary>
    public static double SensorTemperature(Scenario sc, VwSignal s, DateTimeOffset t)
    {
        var p = Places[s.Sensor];
        var baseT = p.Zone == "Tran" ? ConcreteTemperature(t) : BodyTemperature(t);
        return baseT + 0.15 * ((s.Channel + s.Logger) % 5 - 2) + (Hash01(sc.Seed, s.Output + "T", Slot(t)) - 0.5) * 0.04;
    }

    /// <summary>Giá trị kỹ thuật thật (đơn vị đầu ra của cảm biến).</summary>
    public static double Engineering(Scenario sc, VwSignal s, DateTimeOffset t)
    {
        var p = Places[s.Sensor];
        var d = sc.Days(t);
        var n = Hash01(sc.Seed, s.Output, Slot(t)) - 0.5;
        switch (s.Sensor[..2])
        {
            case "PZ":
            {
                double Hs(double lag) => (ReservoirLevel(t - TimeSpan.FromDays(lag)) + ReservoirLevel(t - TimeSpan.FromDays(lag * 1.5))
                    + ReservoirLevel(t - TimeSpan.FromDays(lag * 2))) / 3; // trễ + làm mềm theo vị trí
                var h = Hs(p.LagDays);
                if (sc.WeeklyAlarm(s.Sensor, t) is var w and > 0)
                {
                    var target = 34.5 + 0.5; // giữa vàng (34,5 m) và cam (35,7 m) của PZ thượng lưu
                    h += (Math.Max(h, target) - h) * w;
                }
                var kpa = p.P0 + p.K * Gamma * (h - H0) + n * 0.6;
                return s.Formula == VwFormula.AceLinear ? kpa / KpaPerKgCm2 : kpa;
            }
            case "EP":
                return p.P0 * (0.85 + 0.15 * (1 - Math.Exp(-d / 45))) + p.K * Gamma * (ReservoirLevel(t - TimeSpan.FromDays(p.LagDays)) - 28) + n * 1.0;
            case "SG":
                return p.P0 - 8.5 * (ConcreteTemperature(t) - 24) - 45 * Math.Log(1 + d / 20) / Math.Log(16) + n * 1.6;
            case "KN":
                return p.P0 + 0.018 * (24 - ConcreteTemperature(t)) + 0.06 * d / 300 + n * 0.01;
            case "NG":
                return s.Code == "A"
                    ? p.P0 + 0.0009 * (ReservoirLevel(t) - 28) + 0.0004 * d / 30 + n * 0.0004
                    : p.P0 / 2 + 0.00035 * (ConcreteTemperature(t) - 24) + n * 0.0004;
            case "LN":
                return p.P0 * (1 - 0.02 * Math.Log(1 + d / 5)) + 0.6 * (ConcreteTemperature(t) - 24) + n * 1.0;
            case "NK":
                return (p.Zone == "Tran" ? ConcreteTemperature(t) : BodyTemperature(t)) + n * 0.04;
            default:
                throw new ArgumentOutOfRangeException(nameof(s), s.Sensor);
        }
    }

    /// <summary>Một lần đo: Hz làm tròn 0,1; °C làm tròn 0,01 (DCT20S). Đứt dây → không có kênh trong bản tin (Hz, °C = null).</summary>
    public static VwModel.Reading Read(Scenario sc, VwSignal s, DateTimeOffset mark)
    {
        var e = Engineering(sc, s, mark);
        var t = SensorTemperature(sc, s, mark);
        if (Scenario.WireBroken(s.Sensor, mark)) return new(s, null, null, e);
        var hz = Math.Round(Math.Sqrt(VwModel.InvertDigit(s, e, t) * 1000.0), 1, MidpointRounding.AwayFromZero);
        return new(s, hz, Math.Round(t, 2, MidpointRounding.AwayFromZero), e);
    }

    /// <summary>Các mốc giờ tròn trong [from, to] (UTC).</summary>
    public static IEnumerable<DateTimeOffset> Marks(DateTimeOffset from, DateTimeOffset to)
    {
        var p = TimeSpan.FromSeconds(IntervalSeconds).Ticks;
        for (var x = new DateTimeOffset((from.UtcTicks + p - 1) / p * p, TimeSpan.Zero); x <= to; x = x.AddTicks(p)) yield return x;
    }

    private static long Slot(DateTimeOffset t) => t.ToUnixTimeSeconds() / 60;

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

    public static string F(double v) => v.ToString("0.######", CultureInfo.InvariantCulture);
}
