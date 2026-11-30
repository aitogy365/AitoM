using System.Globalization;

namespace AitoMonitoring.GiaLap;

/// <summary>Vị trí cảm biến trên đập mẫu: mặt cắt, tọa độ trong mặt cắt (x từ gót thượng lưu, y từ đáy – m), cao độ đầu đo, vùng.</summary>
public sealed record DemoPlace(string Zone, double K, double LagDays, double P0, double Lat, double Lon, double Elevation, string? Section = null, double X = 0, double Y = 0);

/// <summary>
/// BỘ THỬ NGHIỆM DAM SAFE (chủ dự án 30/11/2026, QĐ Q7 – thay dự án mẫu "đập 100 VW"): đập BÊ TÔNG TRỌNG LỰC giả định "Thác Bạc", cao 60 m, đáy rộng 48 m,
/// 48 kênh dây rung trên 4 Huasi DCT20S, đo mỗi giờ tròn, 13 tháng lịch sử. Giá trị kỹ thuật "thật" theo mô hình vật lý (mực nước hồ, mùa, nhiệt độ) → tính NGƯỢC ra Hz
/// bằng đúng công thức hãng (như Phase 2). Tên công trình là GIẢ ĐỊNH – số liệu do bộ giả lập tạo ra.
/// </summary>
/// <remarks>
/// DỊ THƯỜNG CÀI SẴN (để kiểm thử từng cơ chế Dam Safe – R07.1…R07.6):
/// • THOÁT NƯỚC SUY GIẢM mặt cắt B từ ngày 220 (hiệu quả 0,6 → 0,2 trong 100 ngày): PZD-B và áp lực đáy B tăng ở cùng mực nước (SP-06, SP-03, DS-01);
/// • KHE MỞ DẦN JM-4 từ ngày 150 (+1,2 mm/năm sau khi tách nhiệt – TC-05);
/// • CHUYỂN VỊ TĂNG TỐC CL-B1 từ ngày 200 (+8 mm/năm không hồi phục – R07.1 phần dư);
/// • THẤM TĂNG Ở CÙNG CỘT NƯỚC đập tràn DT-2 từ ngày 200 (+60 %/năm – SP-01, SP-08);
/// • KẸT SỐ PZ-A4 ngày 100–110 (lỗi thiết bị – R07.5 TC-08); ĐỨT DÂY PZ-B6 12–14/5 hằng năm (mất dữ liệu – R07.6 T01);
/// • LŨ 15–25/9 (mực nước hồ lên 163,5 m); bảo trì datalogger #3 sáng 8/7; khi chạy thật: PZ-A1 vượt ngưỡng vàng mỗi thứ Ba 10–13 giờ (cảnh báo khẩn – AC-01),
///   DCT20S #4 mất kết nối Chủ nhật đầu tháng 02–08 giờ rồi gửi bù.
/// </remarks>
public static class DemoModel
{
    public const int Loggers = 4, ChannelsPerLogger = 16, IntervalSeconds = 3600;
    public const string Zone = "Asia/Ho_Chi_Minh", ProfileCode = "HUASI_DCT20S_R02";
    public static readonly TimeZoneInfo Tz = TimeZoneInfo.FindSystemTimeZoneById(Zone);
    public const string AlarmSensor = "PZ-A1", WireBreakSensor = "PZ-B6", StuckSensor = "PZ-A4";
    public const int MaintenanceLogger = 3, OutageLogger = 4;
    /// <summary>Tim đập (giả định) – trục đập Tây–Đông, thượng lưu phía Bắc.</summary>
    public const double Lat0 = 21.6620, Lon0 = 104.8810;
    /// <summary>Cao độ đáy đập, đỉnh đập (m).</summary>
    public const double BaseEl = 100, CrestEl = 165, BaseWidth = 48, DrainX = 6;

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
    /// <summary>Hai mặt cắt: A (khối tràn K0+080) và B (khối không tràn K0+160).</summary>
    public static readonly double[][] SectionPolygon = [[0, 0], [BaseWidth, 0], [8, 60], [0, 60]];
    private static (List<VwSensor>, Dictionary<string, DemoPlace>) Build()
    {
        var list = new List<VwSensor>(); var places = new Dictionary<string, DemoPlace>(); var slot = 0;
        (int Logger, int Channel) Next() { var x = slot++; return (x / ChannelsPerLogger + 1, x % ChannelsPerLogger + 1); }
        static Dictionary<string, double> C(params (string K, double V)[] kv) => kv.ToDictionary(x => x.K, x => x.V);
        (double Lat, double Lon) At(string sec, double x) =>
            (Lat0 + (24 - x) / 111320.0, Lon0 + ((sec == "A" ? 80 : 160) - 120) / (111320.0 * Math.Cos(Lat0 * Math.PI / 180)));
        void Add(VwSensor s, DemoPlace pl) { list.Add(s); places[s.Name] = pl; }
        VwSignal Pz(string name, double r0, (double, double, double)? thr) { var (l, ch) = Next(); return new(name, "", l, ch, VwFormula.GeokonLinear, C(("G", -0.155), ("K", 0.12)), r0, 25, 150, 4, thr); }

        // ---- mực nước thượng lưu / hạ lưu: piezometer đo cột nước (đại lượng Mực nước, H = P·0,10197 + cao độ đầu đo)
        { var (l, ch) = Next(); var (la, lo) = At("A", -5);
          Add(new("MN-TL", "VW_PIEZOMETER", "HEAD", "m", "GEOKON_LINEAR", "Geokon 4500", [new("MN-TL", "", l, ch, VwFormula.GeokonLinear, C(("G", -0.155), ("K", 0.12), ("H", 120), ("PU_KPA", 1)), 9600, 25, 300, 4, null)]),
              new("RES", 1, 0, 0, la, lo, 120, null)); }
        { var (l, ch) = Next(); var (la, lo) = At("A", 60);
          Add(new("MN-HL", "VW_PIEZOMETER", "HEAD", "m", "GEOKON_LINEAR", "Geokon 4500", [new("MN-HL", "", l, ch, VwFormula.GeokonLinear, C(("G", -0.155), ("K", 0.12), ("H", 100), ("PU_KPA", 1)), 9400, 25, 60, 2, null)]),
              new("TAIL", 1, 0, 0, la, lo, 100, null)); }
        // ---- con lắc thuận (đầu đọc chuyển vị Geokon 4450): A1/B1 đỉnh, A2/B2 giữa, A3/B3 gần đáy
        foreach (var sec in new[] { "A", "B" })
            for (var i = 1; i <= 3; i++)
            {
                var (l, ch) = Next(); var name = $"CL-{sec}{i}"; var (la, lo) = At(sec, 4); var y = i == 1 ? 58 : i == 2 ? 35 : 8;
                (double, double, double)? thr = i == 1 ? (sec == "A" ? (18, 22, 26) : (18, 22, 26)) : null;
                Add(new(name, "VW_CRACKMETER", "DISPLACEMENT", "mm", "GEOKON_LINEAR", "Geokon 4450", [new(name, "", l, ch, VwFormula.GeokonLinear, C(("G", 0.0125), ("K", 0.0)), 5200 + 30 * i, 25, 10, 0.5, thr)]),
                    new("DISP", (4 - i) / 3.0, 0, 0, la, lo, BaseEl + y, sec, 4, y));
            }
        // ---- áp lực đẩy nổi dưới đáy: 6 đầu đo mỗi mặt cắt (x = 2, 6 (hàng thoát nước), 12, 20, 32, 44)
        double[] xs = [2, 6, 12, 20, 32, 44];
        foreach (var sec in new[] { "A", "B" })
            for (var i = 1; i <= 6; i++)
            {
                var name = $"PZ-{sec}{i}"; var (la, lo) = At(sec, xs[i - 1]);
                (double, double, double)? thr = sec == "A" && i == 1 ? (520, 560, 600) : sec == "B" && i == 3 ? (260, 300, 340) : null;
                Add(new(name, "VW_PIEZOMETER", "PRESSURE", "kPa", "GEOKON_LINEAR", "Geokon 4500", [Pz(name, 8800 + 25 * i, thr)]), new("BASE", 1, 2 + i, 0, la, lo, BaseEl, sec, xs[i - 1], 0));
            }
        // ---- hàng thoát nước (giếng giảm áp) + nền sâu (vùng thủy lực khác)
        foreach (var sec in new[] { "A", "B" }) { var name = $"PZD-{sec}"; var (la, lo) = At(sec, DrainX); Add(new(name, "VW_PIEZOMETER", "PRESSURE", "kPa", "GEOKON_LINEAR", "Geokon 4500", [Pz(name, 8700, null)]), new("DRAIN", 1, 2, 0, la, lo, BaseEl, sec, DrainX, 0)); }
        for (var i = 1; i <= 4; i++) { var name = $"PZN-{i}"; var sec = i <= 2 ? "A" : "B"; var x = i % 2 == 1 ? 10 : 30; var (la, lo) = At(sec, x);
            Add(new(name, "VW_PIEZOMETER", "PRESSURE", "kPa", "GEOKON_LINEAR", "Geokon 4500", [Pz(name, 9100 + 20 * i, null)]), new("DEEP", 1, 15 + 3 * i, 0, la, lo, 85, sec, x, -15)); }
        // ---- đập tràn đo thấm chữ V 90° (hành lang A, B)
        foreach (var k in new[] { 1, 2 })
        {
            var (l, ch) = Next(); var name = $"DT-{k}"; var (la, lo) = At(k == 1 ? "A" : "B", 30);
            (double, double, double)? thr = k == 2 ? (22.0, 26.0, 30.0) : null;
            Add(new(name, "VW_WEIR_V", "FLOW", "L/s", "VW_WEIR_VNOTCH", "Đập tràn chữ V 90°",
                [new(name, "", l, ch, VwFormula.WeirVNotch, C(("G", 0.021), ("E", 0), ("CD", 0.578), ("THETA", 90), ("KH", 0.85)), 3000, 25, 3, 0.3, thr)]),
                new("WEIR", k, 0, 0, la, lo, BaseEl + 3, k == 1 ? "A" : "B", 30, 3));
        }
        // ---- nhiệt kế bê tông mặt cắt A: lưới 3 × 3 (Geokon 4700) + nhiệt độ không khí
        int nk = 0;
        foreach (var y in new[] { 5.0, 25, 45 })
            foreach (var x in new[] { 3.0, 12, 30 })
            {
                if (x > BaseWidth - (BaseWidth - 8) * y / 60 - 1) continue; // ngoài mặt cắt (mái hạ lưu)
                var (l, ch) = Next(); var name = $"NK-A{++nk}"; var (la, lo) = At("A", x);
                Add(new(name, "VW_TEMPERATURE_VW", "TEMPERATURE", "°C", "GEOKON_4700", "Geokon 4700", [new(name, "", l, ch, VwFormula.Geokon4700, C(("G", 0.012), ("R0", 1000 + 10 * nk)), null, null, 0, 0, null)]),
                    new("CONC", 1, 0, 0, la, lo, BaseEl + y, "A", x, y));
            }
        { var (l, ch) = Next(); var (la, lo) = At("A", 50);
          Add(new("NK-KK", "VW_TEMPERATURE_VW", "TEMPERATURE", "°C", "GEOKON_4700", "Geokon 4700", [new("NK-KK", "", l, ch, VwFormula.Geokon4700, C(("G", 0.012), ("R0", 1100)), null, null, 0, 0, null)]),
              new("AIR", 1, 0, 0, la, lo, CrestEl, null)); }
        // ---- biến dạng bê tông (Geokon 4200) + đầu đo không ứng suất
        for (var i = 1; i <= 5; i++)
        {
            var (l, ch) = Next(); var name = i <= 4 ? $"SG-{i}" : "NS-1"; var x = i <= 4 ? 4 + 8 * i : 20; var y = i <= 4 ? 10 : 12; var (la, lo) = At("A", x);
            Add(new(name, "VW_STRAIN", "STRAIN", "µε", "GEOKON_4200", "Geokon 4200", [new(name, "", l, ch, VwFormula.Geokon4200, C(("B", 0.96), ("G", 3.304), ("C1", 12.2)), 2500 + 20 * i, 25, -40, 20, null)]),
                new(i <= 4 ? "STRAIN" : "NOSTRESS", 1, 0, -60 - 15 * i, la, lo, BaseEl + y, "A", x, y));
        }
        // ---- khe nối giữa các khối (Geokon 4400, 25 mm)
        for (var i = 1; i <= 6; i++)
        {
            var (l, ch) = Next(); var name = $"JM-{i}"; var (la, lo) = At(i <= 3 ? "A" : "B", 20);
            (double, double, double)? thr = i == 4 ? (3.0, 3.6, 4.2) : null;
            Add(new(name, "VW_CRACKMETER", "DISPLACEMENT", "mm", "GEOKON_JOINT", "Geokon 4400 (25 mm)",
                [new(name, "", l, ch, VwFormula.GeokonJoint, C(("G", 0.0062), ("M", 0.000369), ("B", 0.572), ("L", 259)), 3000 + 25 * i, 25, 2, 0.3, thr)]),
                new("JOINT", 1, 0, 1.2 + 0.3 * i, la, lo, BaseEl + 15 * ((i - 1) % 3 + 1), i <= 3 ? "A" : "B", 20, 15 * ((i - 1) % 3 + 1)));
        }
        return (list, places);
    }

    public const double KpaPerKgCm2 = 98.0665;
    private const double Gamma = 9.80665;

    // ============================================================================ môi trường
    private static readonly double[] AirMonthly = [15.8, 17.1, 20.4, 24.0, 27.1, 28.6, 28.7, 28.2, 26.9, 24.3, 20.8, 17.2];
    /// <summary>Mực nước hồ (m) theo ngày trong năm: hạ dần mùa khô, lên mùa mưa, lũ 15–25/9 đỉnh 163,5 m ngày 19/9.</summary>
    private static readonly (double Doy, double H)[] Reservoir =
        [(1, 158.0), (60, 154.5), (120, 148.0), (165, 145.0), (190, 146.5), (213, 151.0), (243, 156.5), (255, 158.5), (258, 161.0), (262, 163.5), (266, 162.6),
         (273, 160.8), (290, 159.8), (320, 159.2), (367, 158.0)];

    public static DateTime Local(DateTimeOffset utc) => TimeZoneInfo.ConvertTime(utc, Tz).DateTime;
    private static double Doy(DateTime local) => local.DayOfYear + local.TimeOfDay.TotalDays;

    public static double AirTemperature(DateTimeOffset t)
    {
        var l = Local(t); var m = (Doy(l) - 15.0) / 30.44; var i0 = (int)Math.Floor(m); var f = m - i0;
        var a = AirMonthly[((i0 % 12) + 12) % 12]; var b = AirMonthly[(((i0 + 1) % 12) + 12) % 12];
        return a + (b - a) * f + 3 * Math.Cos(2 * Math.PI * (l.TimeOfDay.TotalHours - 14) / 24);
    }

    public static double ReservoirLevel(DateTimeOffset t)
    {
        var d = Doy(Local(t));
        for (var i = 1; i < Reservoir.Length; i++)
            if (d <= Reservoir[i].Doy)
            {
                var (d0, h0) = Reservoir[i - 1]; var (d1, h1) = Reservoir[i]; var x = (d - d0) / (d1 - d0);
                return h0 + (h1 - h0) * (0.5 - 0.5 * Math.Cos(Math.PI * x));
            }
        return Reservoir[^1].H;
    }

    public static double TailLevel(DateTimeOffset t) => 104.5 + 1.2 * Math.Max(0, (ReservoirLevel(t) - 158) / 5.5) + 0.3 * Math.Sin(2 * Math.PI * Doy(Local(t)) / 365.25);

    /// <summary>Nhiệt độ bê tông tại (x, y) mặt cắt: gần mặt hạ lưu / đỉnh theo không khí trễ 10 ngày; sâu trong thân ổn định 21 °C; mặt thượng lưu theo nước hồ.</summary>
    public static double ConcreteTemperature(DateTimeOffset t, double x = 12, double y = 30)
    {
        var face = BaseWidth - (BaseWidth - 8) * y / 60; var dDown = Math.Max(0.5, face - x); var dUp = Math.Max(0.5, x); var depth = Math.Min(dDown, dUp);
        var air = 0.0; for (var k = 0; k < 4; k++) air += AirTemperature(t - TimeSpan.FromDays(10 + 2 * k)) / 4;
        var water = 20 + 4 * Math.Sin(2 * Math.PI * (Doy(Local(t)) - 150) / 365.25);
        var surf = dUp < dDown ? water : air;
        var w = Math.Exp(-depth / 6.0);
        return 21 * (1 - w) + surf * w;
    }

    // ============================================================================ kịch bản
    public sealed record Scenario(DateTimeOffset Start, DateTimeOffset LiveFrom, int Seed = 20261130)
    {
        public double WeeklyAlarm(string sensor, DateTimeOffset t)
        {
            if (sensor != AlarmSensor || t < LiveFrom) return 0;
            var l = Local(t); if (l.DayOfWeek != DayOfWeek.Tuesday) return 0;
            var h = l.TimeOfDay.TotalHours;
            return h is >= 10 and <= 13 ? 1 : h is > 9 and < 10 ? h - 9 : h is > 13 and < 14 ? 14 - h : 0;
        }
        public static bool WireBroken(string sensor, DateTimeOffset t)
        {
            if (sensor != WireBreakSensor) return false;
            var l = Local(t); var a = new DateTime(l.Year, 5, 12, 8, 0, 0); return l >= a && l < a.AddDays(2);
        }
        public static bool InMaintenance(int logger, DateTimeOffset mark)
        {
            if (logger != MaintenanceLogger) return false;
            var l = Local(mark); return l.Month == 7 && l.Day == 8 && l.Hour is >= 8 and < 11;
        }
        public static (DateTime From, DateTime To) Maintenance(int year) => (new DateTime(year, 7, 8, 8, 0, 0), new DateTime(year, 7, 8, 11, 0, 0));
        public bool InOutage(int logger, DateTimeOffset now)
        {
            if (logger != OutageLogger || now < LiveFrom) return false;
            var l = Local(now); return l.DayOfWeek == DayOfWeek.Sunday && l.Day <= 7 && l.Hour is >= 2 and < 8;
        }
        public double Days(DateTimeOffset t) => Math.Max(0, (t - Start).TotalDays);
        /// <summary>Hiệu quả thoát nước mặt cắt B: 0,6 → 0,2 trong 100 ngày từ ngày 220.</summary>
        public double DrainEff(string sec, DateTimeOffset t) => sec == "B" ? 0.6 - 0.4 * Math.Clamp((Days(t) - 220) / 100, 0, 1) : 0.6;
    }

    public static double SensorTemperature(Scenario sc, VwSignal s, DateTimeOffset t)
    {
        var p = Places[s.Sensor];
        var baseT = p.Zone is "CONC" or "STRAIN" or "NOSTRESS" or "JOINT" or "DISP" ? ConcreteTemperature(t, p.X, p.Y) : p.Zone == "AIR" ? AirTemperature(t) : 20 + 2 * Math.Sin(2 * Math.PI * (Doy(Local(t)) - 150) / 365.25);
        return baseT + 0.1 * ((s.Channel + s.Logger) % 5 - 2) + (Hash01(sc.Seed, s.Output + "T", Slot(t)) - 0.5) * 0.04;
    }

    /// <summary>Cột nước đẩy nổi (m trên đáy) tại x theo phân bố có hàng thoát nước (hiệu quả E) – mực nước làm mềm theo độ trễ của đầu đo.</summary>
    private static double UpliftHead(Scenario sc, string sec, double x, DateTimeOffset t, double lag)
    {
        var hu = (ReservoirLevel(t - TimeSpan.FromDays(lag)) + ReservoirLevel(t - TimeSpan.FromDays(lag * 2))) / 2 - BaseEl;
        var hd = TailLevel(t) - BaseEl; var e = sc.DrainEff(sec, t);
        var hLinD = hu + (hd - hu) * DrainX / BaseWidth; var hDrain = hd + (1 - e) * (hLinD - hd);
        return x <= DrainX ? hu + (hDrain - hu) * x / DrainX : hDrain + (hd - hDrain) * (x - DrainX) / (BaseWidth - DrainX);
    }

    /// <summary>Giá trị kỹ thuật thật (đơn vị đầu ra của cảm biến).</summary>
    public static double Engineering(Scenario sc, VwSignal s, DateTimeOffset t)
    {
        var p = Places[s.Sensor]; var d = sc.Days(t); var n = Hash01(sc.Seed, s.Output, Slot(t)) - 0.5;
        switch (p.Zone)
        {
            case "RES": return ReservoirLevel(t) + n * 0.02;
            case "TAIL": return TailLevel(t) + n * 0.02;
            case "DISP":
            {
                var h = ReservoirLevel(t); var z = (h - 145) / 18.5; var tc = ConcreteTemperature(t, 4, p.Y) - 21;
                var v = p.K * (2.5 + 9 * z + 4 * z * z * z) - 0.35 * p.K * tc + 0.8 * p.K * Math.Log(1 + d / 60);
                if (s.Sensor == "CL-B1" && d > 200) v += 8 * (d - 200) / 365.25;
                return v + n * 0.08;
            }
            case "BASE" or "DRAIN":
            {
                var hb = UpliftHead(sc, p.Section!, p.X, t, p.LagDays);
                if (sc.WeeklyAlarm(s.Sensor, t) is var w and > 0) hb += (Math.Max(hb, 54.5) - hb) * w; // vượt ngưỡng vàng (520 kPa ≈ 53 m)
                return Gamma * Math.Max(0, hb) + n * 0.8;
            }
            case "DEEP": return Gamma * (0.45 * (ReservoirLevel(t - TimeSpan.FromDays(p.LagDays)) - 85) + 0.55 * (TailLevel(t) - 85)) + n * 0.8;
            case "WEIR":
            {
                var dh = ReservoirLevel(t - TimeSpan.FromDays(4)) - TailLevel(t);
                var q = (p.K == 1 ? 0.035 : 0.042) * Math.Pow(Math.Max(1, dh), 1.5) * (1 + 0.04 * Math.Sin(2 * Math.PI * Doy(Local(t)) / 365.25));
                if (s.Sensor == "DT-2" && d > 200) q *= 1 + 0.6 * (d - 200) / 365.25;
                return Math.Max(0.05, q * (1 + n * 0.02));
            }
            case "CONC": return ConcreteTemperature(t, p.X, p.Y) + n * 0.04;
            case "AIR": return AirTemperature(t) + n * 0.1;
            case "STRAIN" or "NOSTRESS":
            {
                // biến dạng toàn phần (đã bù nhiệt theo hãng): co ngót + từ biến dưới tải nước (chỉ gauge chịu tải)
                var shrink = -120 * (1 - Math.Exp(-d / 220)); var load = p.Zone == "STRAIN" ? -6 * (ReservoirLevel(t) - 150) - 40 * Math.Log(1 + d / 90) : 0;
                return p.P0 + shrink + load + n * 1.5;
            }
            case "JOINT":
            {
                var v = p.P0 + 0.022 * (21 - ConcreteTemperature(t, 20, p.Y)) + 0.05 * (ReservoirLevel(t) - 150) / 10;
                if (s.Sensor == "JM-4" && d > 150) v += 1.2 * (d - 150) / 365.25;
                return v + n * 0.01;
            }
            default: throw new ArgumentOutOfRangeException(nameof(s), s.Sensor);
        }
    }

    /// <summary>Một lần đo: Hz làm tròn 0,1; °C làm tròn 0,01. Đứt dây → không có kênh. Piezometer đo mực nước: đổi m → kPa trước khi tính ngược.</summary>
    public static VwModel.Reading Read(Scenario sc, VwSignal s, DateTimeOffset mark)
    {
        var d0 = sc.Days(mark);
        if (s.Sensor == StuckSensor && d0 is >= 100 and < 110) mark = sc.Start.AddDays(100); // kẹt số: thiết bị trả lại đúng một số đọc
        var e = Engineering(sc, s, mark);
        var t = SensorTemperature(sc, s, mark);
        if (Scenario.WireBroken(s.Sensor, mark)) return new(s, null, null, e);
        var inv = Places[s.Sensor].Zone is "RES" or "TAIL" ? (e - s.Coef["H"]) * Gamma / s.Coef["PU_KPA"] : e;
        var hz = Math.Round(Math.Sqrt(VwModel.InvertDigit(s, inv, t) * 1000.0), 1, MidpointRounding.AwayFromZero);
        return new(s, hz, Math.Round(t, 2, MidpointRounding.AwayFromZero), e);
    }

    /// <summary>Đáp án giá trị kỹ thuật từ Hz/°C đã gửi (công thức hãng tự cài); piezometer đo mực nước: H = cao độ đầu đo + P·PU/9,80665 (QĐ Q1a).</summary>
    public static double? Expected(VwSignal s, double? hz, double? t)
    {
        var v = VwModel.Forward(s, hz, t);
        return v is { } kpa && Places[s.Sensor].Zone is "RES" or "TAIL" ? s.Coef["H"] + kpa * s.Coef["PU_KPA"] / Gamma : v;
    }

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
