using System.Globalization;

namespace AitoGSM.GiaLap;

/// <summary>Loại công thức dây rung mà giả lập Phase 2 dùng – tự cài đặt lại theo tài liệu hãng (KHÔNG gọi mã máy chủ) để đáp án độc lập.</summary>
/// <summary>IpiSegment (20/12/2026, đập đất giả lập): một đoạn chuỗi nghiêng Geokon 6300 – D = L·sin(G·(R1 − R0)) (°), máy chủ cộng dồn các đoạn dưới.</summary>
public enum VwFormula { GintecXtp, GeokonLinear, AceLinear, Geokon4200, GeokonJoint, VwLinear, Geokon4700, Ace1010, WeirVNotch, IpiSegment }

/// <summary>Một tín hiệu dây rung (một kênh): cảm biến 2 trục có 2 tín hiệu A/B trên 2 kênh liền nhau.</summary>
public sealed record VwSignal(string Sensor, string Code, int Logger, int Channel, VwFormula Formula, IReadOnlyDictionary<string, double> Coef,
    double? R0, double? T0, double Base, double Drift, (double Y, double O, double R)? Thresholds)
{
    /// <summary>Mã chuỗi kết quả kỹ thuật trên máy chủ: tên cảm biến, hoặc tên-trục với cảm biến nhiều tín hiệu.</summary>
    public string Output => Code.Length == 0 ? Sensor : $"{Sensor}-{Code}";
    public bool UsesTemperature => Formula switch
    {
        VwFormula.GeokonJoint or VwFormula.Geokon4200 => true,
        VwFormula.Geokon4700 or VwFormula.Ace1010 or VwFormula.WeirVNotch => false,
        VwFormula.GintecXtp or VwFormula.AceLinear => Coef.ContainsKey(VwModel.TempCoef(Formula)),
        _ => Coef.ContainsKey(VwModel.TempCoef(Formula)),
    };
}

/// <summary>Cảm biến (để tạo dự án): loại, đại lượng, đơn vị, phương pháp theo hãng và các tín hiệu.</summary>
public sealed record VwSensor(string Name, string SensorType, string Quantity, string Unit, string Method, string Brand, IReadOnlyList<VwSignal> Signals);

/// <summary>
/// Kịch bản Phase 2 (chủ dự án duyệt 27/11/2026). Mốc tính từ lúc bắt đầu; với 8 giờ:
/// giờ 1 VW-RTU #2 đồng hồ nhảy +2 phút · giờ 2 PZ-07 vượt ngưỡng đỏ 30' · giờ 3 DCT20S #3 mất TCP 20' rồi gửi bù ·
/// giờ 4 VW-RTU #4 một bản tin hỏng CRC + DCT20S #1 một bản tin gửi lặp · giờ 5 CR-12 đứt dây ("M") 15' · giờ 6 SG-05 nhiệt điện trở lỗi 15' ·
/// giờ 7 EP-03 tăng dần qua ngưỡng vàng rồi cam (45': lên – giữ – xuống). Chạy ngắn hơn: giữ tỉ lệ, mỗi sự kiện ≥ 10' (EP-03 ≥ 30'), kết thúc trước giờ dừng ≥ 5'.
/// </summary>
public sealed record VwScenario(DateTimeOffset Start, TimeSpan Duration, int Seed = 20261127)
{
    public DateTimeOffset End => Start + Duration;
    public const int SkewLogger = 2, OutageLogger = 8, CrcLogger = 4, DupLogger = 6;   // logger 1–5 = VW-RTU #1–5, 6–10 = DCT20S #1–5
    public const string AlarmSensor = "PZ-07", LossSensor = "CR-12", TempFaultSensor = "SG-05", RampSensor = "EP-03";
    public static readonly TimeSpan SkewAmount = TimeSpan.FromMinutes(2);

    public (DateTimeOffset From, DateTimeOffset To) Event(double hourOf8, double minutesOf8, double minMinutes)
    {
        var at = TimeSpan.FromTicks((long)(Duration.Ticks * hourOf8 / 8.0));
        var len = TimeSpan.FromTicks(Math.Max((long)(Duration.Ticks * minutesOf8 / 60.0 / 8.0), TimeSpan.FromMinutes(minMinutes).Ticks));
        var latest = Duration - len - TimeSpan.FromMinutes(5);
        if (at > latest) at = latest < TimeSpan.Zero ? TimeSpan.Zero : latest;
        return (Start + at, Start + at + len);
    }
    public DateTimeOffset SkewAt => Event(1, 0, 0).From;
    public (DateTimeOffset From, DateTimeOffset To) Alarm => Event(2, 30, 10);
    public (DateTimeOffset From, DateTimeOffset To) Outage => Event(3, 20, 10);
    public DateTimeOffset FaultFramesAt => Event(4, 0, 0).From;                  // mốc đầu tiên từ đây: CRC hỏng + gửi lặp
    public (DateTimeOffset From, DateTimeOffset To) Loss => Event(5, 15, 10);
    public (DateTimeOffset From, DateTimeOffset To) TempFault => Event(6, 15, 10);
    public (DateTimeOffset From, DateTimeOffset To) Ramp => Event(7, 45, 30);

    static bool In((DateTimeOffset From, DateTimeOffset To) w, DateTimeOffset t) => t >= w.From && t < w.To;
    public bool InAlarm(string sensor, DateTimeOffset t) => sensor == AlarmSensor && In(Alarm, t);
    public bool InLoss(string sensor, DateTimeOffset t) => sensor == LossSensor && In(Loss, t);
    public bool InTempFault(string sensor, DateTimeOffset t) => sensor == TempFaultSensor && In(TempFault, t);
    public bool InOutage(int logger, DateTimeOffset t) => logger == OutageLogger && In(Outage, t);
}

/// <summary>
/// 150 cảm biến dây rung trên 5 Geositer VW-RTU + 5 Huasi DCT20S (16 kênh/bộ, dùng 155/160 kênh). Thứ tự xếp kênh liên tục:
/// SG (25) → CR (20) → PZ (60: GINTEC XTP 1–20, Geokon 21–40, ACE 41–60) → EP (15) → LU (10) → TL 2 trục (5 × 2 kênh) → LC (5) → NK (10).
/// Bộ 1–5 = VW-RTU (trạm 0000000201…205, đồng hồ giờ Bắc Kinh), 6–10 = DCT20S (SN GLDCT20S000001…05, giờ Việt Nam).
/// Giá trị kỹ thuật "thật" được chọn trước → tính NGƯỢC ra số đọc digit = Hz²/1000 → Hz (làm tròn 0,1 Hz như thiết bị).
/// </summary>
public static class VwModel
{
    public const int Loggers = 10, RtuCount = 5, ChannelsPerLogger = 16;
    public const double JointLc = 17.3e-6;
    public static readonly string RtuZone = "Asia/Shanghai", DctZone = "Asia/Ho_Chi_Minh";

    public static bool IsRtu(int logger) => logger <= RtuCount;
    public static string LoggerSerial(int logger) => IsRtu(logger) ? $"00000002{logger:00}" : $"GLDCT20S0000{logger - RtuCount:00}";
    public static string LoggerName(int logger) => IsRtu(logger) ? $"VW-RTU #{logger}" : $"DCT20S #{logger - RtuCount}";
    public static string ProfileCode(int logger) => IsRtu(logger) ? "GEOSITER_VWRTU_R03" : "HUASI_DCT20S_R02";

    public static string TempCoef(VwFormula f) => f switch
    {
        VwFormula.GintecXtp => "b", VwFormula.AceLinear => "Tct", VwFormula.Geokon4200 => "C1", _ => "K",
    };

    public static readonly IReadOnlyList<VwSensor> Sensors = Build();
    public static readonly IReadOnlyList<VwSignal> Signals = [.. Sensors.SelectMany(s => s.Signals)];

    private static List<VwSensor> Build()
    {
        var list = new List<VwSensor>();
        var slot = 0; // chỉ số kênh liên tục 0…154
        (int Logger, int Channel) Next() { var s = slot++; return (s / ChannelsPerLogger + 1, s % ChannelsPerLogger + 1); }
        static Dictionary<string, double> C(params (string K, double V)[] kv) => kv.ToDictionary(x => x.K, x => x.V);

        for (var i = 1; i <= 25; i++)
        {
            var (l, ch) = Next();
            list.Add(new($"SG-{i:00}", "VW_STRAIN", "STRAIN", "µε", "GEOKON_4200", "Geokon 4200",
                [new($"SG-{i:00}", "", l, ch, VwFormula.Geokon4200, C(("B", 0.96), ("G", 3.304), ("C1", 12.2)), 2500 + 20 * i, 25, -150 + 12 * i, 20, null)]));
        }
        for (var i = 1; i <= 20; i++)
        {
            var (l, ch) = Next();
            list.Add(new($"CR-{i:00}", "VW_CRACKMETER", "DISPLACEMENT", "mm", "GEOKON_JOINT", "Geokon 4400 (50 mm)",
                [new($"CR-{i:00}", "", l, ch, VwFormula.GeokonJoint, C(("G", 0.0125), ("M", 0.000376), ("B", 0.328), ("L", 162)), 3000 + 25 * i, 25, 2 + 0.4 * i, 0.3, null)]));
        }
        for (var i = 1; i <= 60; i++)
        {
            var (l, ch) = Next();
            var name = $"PZ-{i:00}";
            (double, double, double)? thr = name == VwScenario.AlarmSensor ? (250, 300, 350) : null;
            if (i <= 20)
                list.Add(new(name, "VW_PIEZOMETER", "PRESSURE", "kPa", "GINTEC_XTP", "GINTEC XTP",
                    [new(name, "", l, ch, VwFormula.GintecXtp, C(("k", 0.16), ("b", 0.08)), 8000 + 50 * i, 25, 60 + 8 * i, 5, thr)]));
            else if (i <= 40)
                list.Add(new(name, "VW_PIEZOMETER", "PRESSURE", "kPa", "GEOKON_LINEAR", "Geokon 4500",
                    [new(name, "", l, ch, VwFormula.GeokonLinear, C(("G", -0.155), ("K", 0.12)), 8800 + 30 * (i - 20), 25, 40 + 6 * (i - 20), 4, null)]));
            else
                list.Add(new(name, "VW_PIEZOMETER", "PRESSURE", "kg/cm²", "ACE_LINEAR", "ACE 1510",
                    [new(name, "", l, ch, VwFormula.AceLinear, C(("GF", -0.0016), ("Tct", 0.0004)), 9000 + 20 * (i - 40), 25, 0.5 + 0.05 * (i - 40), 0.04, null)]));
        }
        for (var i = 1; i <= 15; i++)
        {
            var (l, ch) = Next();
            var name = $"EP-{i:00}";
            (double, double, double)? thr = name == VwScenario.RampSensor ? (200, 250, 300) : null;
            list.Add(new(name, "VW_EARTH_PRESSURE", "PRESSURE", "kPa", "GEOKON_LINEAR", "Geokon 4800",
                [new(name, "", l, ch, VwFormula.GeokonLinear, C(("G", -0.25), ("K", 0.15)), 7500 + 40 * i, 25, 80 + 5 * i, 3, thr)]));
        }
        for (var i = 1; i <= 10; i++)
        {
            var (l, ch) = Next();
            list.Add(new($"LU-{i:00}", "VW_SETTLEMENT", "SETTLEMENT", "mm", "VW_LINEAR", "Công thức chung",
                [new($"LU-{i:00}", "", l, ch, VwFormula.VwLinear, C(("G", 0.35), ("K", 0.2)), 6000 + 50 * i, 25, 10 + 3 * i, 2, null)]));
        }
        for (var i = 1; i <= 5; i++)
        {
            var (la, cha) = Next(); var (lb, chb) = Next();
            var name = $"TL-{i:00}";
            list.Add(new(name, "VW_TILTMETER_2", "TILT", "°", "GEOKON_LINEAR", "Geokon 6350",
            [
                new(name, "A", la, cha, VwFormula.GeokonLinear, C(("G", 0.00045), ("K", 0.0002)), 7000 + 40 * i, 25, 0.1 * i - 0.3, 0.05, null),
                new(name, "B", lb, chb, VwFormula.GeokonLinear, C(("G", 0.00045), ("K", 0.0002)), 7100 + 40 * i, 25, 0.3 - 0.08 * i, 0.05, null),
            ]));
        }
        for (var i = 1; i <= 5; i++)
        {
            var (l, ch) = Next();
            list.Add(new($"LC-{i:00}", "VW_LOAD_CELL", "FORCE", "kN", "VW_LINEAR", "Công thức chung",
                [new($"LC-{i:00}", "", l, ch, VwFormula.VwLinear, C(("G", -0.4), ("K", 0.3)), 7200 + 60 * i, 25, 300 + 40 * i, 10, null)]));
        }
        for (var i = 1; i <= 10; i++)
        {
            var (l, ch) = Next();
            var name = $"NK-{i:00}";
            list.Add(i <= 5
                ? new(name, "VW_TEMPERATURE_VW", "TEMPERATURE", "°C", "GEOKON_4700", "Geokon 4700",
                    [new(name, "", l, ch, VwFormula.Geokon4700, C(("G", 0.012), ("R0", 1000 + 10 * i)), null, null, 0, 0, null)])
                : new(name, "VW_TEMPERATURE_VW", "TEMPERATURE", "°C", "ACE_1010", "ACE 1010",
                    [new(name, "", l, ch, VwFormula.Ace1010, C(("GF", 0.011), ("ZR", 1200 + 10 * i)), null, null, 0, 0, null)]));
        }
        return list;
    }

    // =========================================================================== giá trị "thật"
    /// <summary>Nhiệt độ thật tại kênh (°C): 24 ± 2 theo chu kỳ 8 giờ + nhiễu nhỏ tất định.</summary>
    public static double Temperature(VwScenario sc, VwSignal s, DateTimeOffset t)
    {
        var h = (t - sc.Start).TotalHours;
        return 24 + 2 * Math.Sin(2 * Math.PI * h / 8 + s.Channel + s.Logger) + (Hash01(sc.Seed, s.Output + "T", t.ToUnixTimeSeconds() / 60) - 0.5) * 0.1;
    }

    /// <summary>Giá trị kỹ thuật thật (đơn vị đầu ra): nền + trôi chu kỳ 6 giờ + nhiễu; nhiệt kế dây rung = nhiệt độ kênh; kịch bản vượt ngưỡng / tăng dần.</summary>
    public static double Engineering(VwScenario sc, VwSignal s, DateTimeOffset t)
    {
        if (s.Formula is VwFormula.Geokon4700 or VwFormula.Ace1010) return Temperature(sc, s, t);
        var h = (t - sc.Start).TotalHours;
        var noise = (Hash01(sc.Seed, s.Output, t.ToUnixTimeSeconds() / 60) - 0.5) * 0.04 * s.Drift;
        var v = s.Base + s.Drift * Math.Sin(2 * Math.PI * h / 6 + s.Channel) + noise;
        if (sc.InAlarm(s.Sensor, t)) return 380 + noise;
        if (s.Sensor == VwScenario.RampSensor)
        {
            var (a, b) = sc.Ramp;
            if (t >= a && t < b)
            {
                var x = (t - a) / (b - a);                               // 0…1: 1/3 lên → 1/3 giữ → 1/3 xuống
                var peak = 270.0;
                var k = x < 1.0 / 3 ? x * 3 : x < 2.0 / 3 ? 1 : (1 - x) * 3;
                return v + (peak - v) * k;
            }
        }
        return v;
    }

    /// <summary>Số đọc digit R1 làm ra đúng giá trị kỹ thuật E ở nhiệt độ T (đảo công thức hãng).</summary>
    public static double InvertDigit(VwSignal s, double e, double t)
    {
        var c = s.Coef;
        var dT = s.UsesTemperature ? t - s.T0!.Value : 0;
        var r0 = s.R0 ?? 0;
        return s.Formula switch
        {
            VwFormula.GintecXtp => r0 - (e - c.GetValueOrDefault("b") * dT) / c["k"],
            VwFormula.GeokonLinear or VwFormula.VwLinear => r0 + (e - c.GetValueOrDefault("K") * dT) / c["G"],
            VwFormula.AceLinear => r0 + (e + c.GetValueOrDefault("Tct") * dT) / c["GF"],
            VwFormula.Geokon4200 => r0 + (e - dT * (c.GetValueOrDefault("C1") - c.GetValueOrDefault("C2"))) / (c["B"] * c["G"]),
            VwFormula.GeokonJoint => (e + c["G"] * r0 - c["B"] * c["G"] * dT - JointLc * c.GetValueOrDefault("L") * dT) / (c["G"] * (1 + c["M"] * dT)),
            VwFormula.Geokon4700 => c["R0"] + e / c["G"],
            VwFormula.Ace1010 => c["ZR"] + e / c["GF"],
            // đập tràn chữ V (ISO 1438): Q (L/s) → cột nước h (mm) → digit; H = G·(R1 − R0) + E
            VwFormula.WeirVNotch => r0 + (WeirHeadMm(c, e) - c["E"]) / c["G"],
            VwFormula.IpiSegment => r0 + Math.Asin(e / c["L"]) * 180 / Math.PI / c["G"],
            _ => throw new ArgumentOutOfRangeException(nameof(s)),
        };
    }

    private static double WeirK(IReadOnlyDictionary<string, double> c) => c["CD"] * 8.0 / 15.0 * Math.Tan(c["THETA"] * Math.PI / 360.0) * Math.Sqrt(2 * 9.80665);
    /// <summary>Q (L/s) → cột nước h (mm): Q/1000 = k·((h + kh)/1000)^2,5.</summary>
    public static double WeirHeadMm(IReadOnlyDictionary<string, double> c, double qLs) => qLs <= 0 ? 0 : 1000.0 * Math.Pow(qLs / 1000.0 / WeirK(c), 0.4) - c["KH"];

    /// <summary>
    /// Công thức xuôi (tài liệu hãng) – đáp án giá trị kỹ thuật từ đúng Hz/°C mà thiết bị ảo đã gửi. null = không được công bố
    /// (thiếu tần số, hoặc công thức có bù nhiệt mà thiếu nhiệt độ – không tự gán nhiệt độ).
    /// </summary>
    public static double? Forward(VwSignal s, double? hz, double? t)
    {
        if (hz is not { } f || f <= 0) return null;
        if (s.UsesTemperature && t is null) return null;
        var c = s.Coef;
        var r1 = f * f / 1000.0;
        var r0 = s.R0 ?? 0;
        var dT = s.UsesTemperature ? t!.Value - s.T0!.Value : 0;
        return s.Formula switch
        {
            VwFormula.GintecXtp => c["k"] * (r0 - r1) + c.GetValueOrDefault("b") * dT,
            VwFormula.GeokonLinear or VwFormula.VwLinear => c["G"] * (r1 - r0) + c.GetValueOrDefault("K") * dT,
            VwFormula.AceLinear => c["GF"] * (r1 - r0) - c.GetValueOrDefault("Tct") * dT,
            VwFormula.Geokon4200 => (r1 - r0) * c["B"] * c["G"] + dT * (c.GetValueOrDefault("C1") - c.GetValueOrDefault("C2")),
            VwFormula.GeokonJoint => c["G"] * (r1 - r0) + (r1 * c["M"] + c["B"]) * c["G"] * dT + JointLc * c.GetValueOrDefault("L") * dT,
            VwFormula.Geokon4700 => c["G"] * (r1 - c["R0"]),
            VwFormula.Ace1010 => c["GF"] * (r1 - c["ZR"]),
            VwFormula.WeirVNotch => (c["G"] * (r1 - r0) + c["E"]) is var h && h > 0 ? 1000.0 * WeirK(c) * Math.Pow((h + c["KH"]) / 1000.0, 2.5) : 0,
            VwFormula.IpiSegment => c["L"] * Math.Sin(c["G"] * (r1 - r0) * Math.PI / 180),
            _ => throw new ArgumentOutOfRangeException(nameof(s)),
        };
    }

    /// <summary>Một lần đo của một kênh: Hz đã làm tròn 0,1 (null = "M"/đứt dây), °C đã làm tròn theo thiết bị (null = lỗi nhiệt điện trở).</summary>
    public sealed record Reading(VwSignal Signal, double? Hz, double? Celsius, double Target);

    public static Reading Read(VwScenario sc, VwSignal s, DateTimeOffset realTime)
    {
        var t = Temperature(sc, s, realTime);
        var e = Engineering(sc, s, realTime);
        var hz = Math.Round(Math.Sqrt(InvertDigit(s, e, t) * 1000.0), 1, MidpointRounding.AwayFromZero);
        var tc = Math.Round(t, IsRtu(s.Logger) ? 1 : 2, MidpointRounding.AwayFromZero);
        return new(s, sc.InLoss(s.Sensor, realTime) ? null : hz, sc.InTempFault(s.Sensor, realTime) ? null : tc, e);
    }

    public static IEnumerable<VwSignal> OnLogger(int logger) => Signals.Where(s => s.Logger == logger).OrderBy(s => s.Channel);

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

    public static string F(double v, string fmt = "0.######") => v.ToString(fmt, CultureInfo.InvariantCulture);
}
