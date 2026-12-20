using System.Globalization;
using System.Text.Json;

namespace AitoGSM.GiaLap;

/// <summary>
/// Vị trí một điểm đo của đập đất giả lập: khu vực, loại, mặt cắt (1–5; 0 = không thuộc mặt cắt ngang), lý trình (m), khoảng cách tới tim (m, + hạ lưu),
/// cao độ đặt (m – chuỗi nghiêng / extensometer: miệng lỗ), cao độ các đầu đo (chuỗi nhiều đầu đo), có hiện trên mặt cắt dọc hay không.
/// </summary>
public sealed record DdPlace(string Area, string Kind, string Term, int Section, double Ch, double Off, double Z, double[] Heads, bool OnMcd);

/// <summary>
/// BỘ SỐ LIỆU GIẢ LẬP ĐẬP ĐẤT 150 CẢM BIẾN DÂY RUNG (chủ dự án duyệt 20/12/2026 – tai-lieu/gia-lap-dap-dat/THIET-KE.md): đập đất lõi sét giả định dài 600 m,
/// cao 32 m, cống lấy nước K0+120, tràn xả lũ vai phải. 150 đầu đo (139 điểm đo, 153 kênh) trên 11 Huasi DCT20S có 4G, đo mỗi 5 phút; 20 / 28 thuật ngữ
/// «Dữ liệu đo». Giá trị kỹ thuật «thật» theo mô hình (mực nước hồ, nhiệt độ, cố kết) → tính NGƯỢC ra Hz bằng đúng công thức hãng như các dự án mẫu trước.
/// Tên công trình, tọa độ, địa chất là GIẢ ĐỊNH – số liệu do bộ giả lập tạo ra.
/// </summary>
/// <remarks>
/// Sự kiện cài sẵn: lũ 25–28/11/2026 (mực nước hồ đỉnh +44,0, nước tràn qua ngưỡng +42); MC4-DBH02 đứt dây 5–7/12; GN-05 kẹt số 10–12/12;
/// chạy thật: MC3-PZ05 vượt ngưỡng vàng mỗi thứ Ba 10–13 giờ; DL-07 mất 4G Chủ nhật đầu tháng 02–06 giờ rồi gửi bù; Q-03 tăng 1 %/ngày (mực nước hồ hạ dần nên lên vàng sau ~2–3 tuần).
/// </remarks>
public static class DapDatModel
{
    public const int Loggers = 11, ChannelsPerLogger = 16, IntervalSeconds = 300;
    public const string ProjectCode = "GIALAP-DAP-DAT";
    public const string ProjectName = "Hồ chứa GIẢ LẬP – Đập đất 150 VW";
    public const string ViewerEmail = "xem.dapdat@aitogy.vn";
    public const string CrsId = "EPSG:5899"; // VN-2000 / TM-3 kinh tuyến trục 107°45′
    public const string AlarmSensor = "MC3-PZ05", WireBreakSensor = "MC4-DBH02", StuckSensor = "GN-05", TrendSensor = "Q-03";
    public const int OutageLogger = 7;
    /// <summary>Điểm K0+000 của tim đập (VN-2000 / TM-3 107°45′, giả định); tim đập phương vị 60°, hạ lưu phương vị 150°.</summary>
    public const double E0 = 516_000, N0 = 1_714_000, Azimuth = 60;
    public const double Crest = 45, Mndbt = 42, Mnltk = 44.2, Mnc = 28, Sill = 42, CoreTop = 43.5;
    /// <summary>Lịch sử từ 20/11/2026 00:00 giờ Việt Nam (30 ngày trước khi dựng dự án).</summary>
    public static readonly DateTimeOffset DefaultStart = new(2026, 11, 20, 0, 0, 0, TimeSpan.FromHours(7));
    public static readonly int[] SectionChainage = [0, 120, 200, 300, 400, 480];

    public static string LoggerSerial(int logger) => $"MAUDDDCT2{logger:00000}";
    public static string LoggerName(int logger) => $"DL-{logger:00}";

    public static readonly IReadOnlyList<VwSensor> Sensors;
    public static readonly IReadOnlyDictionary<string, DdPlace> Places;
    public static readonly IReadOnlyList<VwSignal> Signals;
    /// <summary>Số đầu đo (tiltmeter 2 trục = 1 đầu đo 2 kênh; chuỗi nghiêng / extensometer = mỗi đoạn / điểm một đầu đo).</summary>
    public static int Transducers => Signals.Count - Sensors.Count(s => s.SensorType == "VW_TILTMETER_2");

    static DapDatModel()
    {
        var (s, p) = Build();
        Sensors = s; Places = p; Signals = [.. s.SelectMany(x => x.Signals)];
    }

    public static IEnumerable<VwSignal> OnLogger(int logger) => Signals.Where(s => s.Logger == logger).OrderBy(s => s.Channel);

    // ============================================================================ hình học đập (giả định)
    private static readonly (double Ch, double Z)[] GroundTable = [(0, 45), (80, 36), (160, 24), (240, 15), (300, 13), (360, 15), (440, 24), (520, 36), (600, 45), (650, 47)];

    /// <summary>Mặt đất tự nhiên dọc tim đập (m).</summary>
    public static double Ground(double ch)
    {
        if (ch <= GroundTable[0].Ch) return GroundTable[0].Z;
        for (var i = 1; i < GroundTable.Length; i++)
            if (ch <= GroundTable[i].Ch)
            {
                var (c0, z0) = GroundTable[i - 1]; var (c1, z1) = GroundTable[i];
                return z0 + (z1 - z0) * (ch - c0) / (c1 - c0);
            }
        return GroundTable[^1].Z;
    }

    /// <summary>Mặt đất địa hình (m) tại (lý trình, khoảng cách tới tim): thung lũng dốc nhẹ về hạ lưu.</summary>
    public static double Terrain(double ch, double off) => Ground(ch) - 0.01 * off;
    /// <summary>Bồi tích lòng sông dày tới 5 m quanh K0+300.</summary>
    public static double Overburden(double ch) => 5 * Math.Max(0, 1 - Math.Abs(ch - 300) / 120);
    public static double Rock(double ch) => Ground(ch) - Overburden(ch);
    /// <summary>Nửa bề rộng lõi sét tại cao độ z (đỉnh +43,5 rộng 4 m, mái 1:0,4).</summary>
    public static double CoreHalf(double z) => 2 + 0.4 * (CoreTop - z);

    /// <summary>Mặt đập (m) tại khoảng cách tới tim (chưa cắt theo mặt đất): mái thượng lưu 1:3 / cơ +32 / 1:3,5; hạ lưu 1:2,75 / cơ +32 / 1:3 / cơ +22 / 1:3,25 / lăng trụ +18.</summary>
    public static double Surface(double off)
    {
        if (off <= -4)
        {
            if (off >= -43) return Crest + (off + 4) / 3;
            if (off >= -47) return 32;
            return 32 + (off + 47) / 3.5;
        }
        if (off <= 4) return Crest;
        if (off <= 39.75) return Crest - (off - 4) / 2.75;
        if (off <= 43.75) return 32;
        if (off <= 73.75) return 32 - (off - 43.75) / 3;
        if (off <= 77.75) return 22;
        if (off <= 90.75) return 22 - (off - 77.75) / 3.25;
        if (off <= 95.75) return 18;
        return 18 - (off - 95.75) / 1.5;
    }

    /// <summary>Chân mái (khoảng cách tới tim) nơi mặt đập gặp mặt đất cao độ zg – thượng lưu (âm) và hạ lưu (dương).</summary>
    public static (double Up, double Down) Toes(double zg)
    {
        double Solve(double far) { double a = 0, b = far; for (var i = 0; i < 60; i++) { var m = (a + b) / 2; if (Surface(m) > zg) a = m; else b = m; } return (a + b) / 2; }
        return (Solve(-400), Solve(400));
    }

    /// <summary>Tọa độ VN-2000 (Đông, Bắc) của điểm (lý trình, khoảng cách tới tim).</summary>
    public static (double E, double N) PlanXY(double ch, double off)
    {
        var a = Azimuth * Math.PI / 180; var b = (Azimuth + 90) * Math.PI / 180;
        return (Math.Round(E0 + ch * Math.Sin(a) + off * Math.Sin(b), 3), Math.Round(N0 + ch * Math.Cos(a) + off * Math.Cos(b), 3));
    }

    /// <summary>Trục x của mặt cắt ngang: khoảng cách từ mép nước thượng lưu ở MNDBT (+42) = khoảng cách tới tim + 13 m (quy ước màn hình Đồ họa).</summary>
    public const double McnShift = 13;

    // ============================================================================ bố trí 150 đầu đo
    private static (List<VwSensor>, Dictionary<string, DdPlace>) Build()
    {
        var list = new List<VwSensor>(); var places = new Dictionary<string, DdPlace>();
        var logger = 0; var ch = 0;
        void NewLogger() { logger++; ch = 0; }
        int Ch() { if (++ch > ChannelsPerLogger) throw new InvalidOperationException($"DL-{logger:00} quá 16 kênh"); return ch; }
        static Dictionary<string, double> C(params (string K, double V)[] kv) => kv.ToDictionary(x => x.K, x => x.V);
        var seq = 0;
        void Add(VwSensor s, DdPlace p) { list.Add(s); places[s.Name] = p; }
        DdPlace P(string area, string kind, string term, int sec, double c, double off, double z, bool mcd = false, double[]? heads = null)
            => new(area, kind, term, sec, c, off, z, heads ?? [z], mcd);

        // ---- loại cảm biến (hệ số theo tờ hiệu chuẩn hãng – giá trị tiêu biểu)
        void Pz(string name, DdPlace p) { seq++; Add(new(name, "VW_PIEZOMETER", "PRESSURE", "kPa", "GEOKON_LINEAR", "Geokon 4500S",
            [new(name, "", logger, Ch(), VwFormula.GeokonLinear, C(("G", -0.155), ("K", 0.12)), 8800 + 7 * (seq % 40), 25, 0, 0, null)]), p); }
        void Xtp(string name, DdPlace p) { seq++; Add(new(name, "VW_PIEZOMETER", "PRESSURE", "kPa", "GINTEC_XTP", "GINTEC XTP",
            [new(name, "", logger, Ch(), VwFormula.GintecXtp, C(("k", 0.16), ("b", 0.08)), 8000 + 9 * (seq % 40), 25, 0, 0, null)]), p); }
        void Ace(string name, DdPlace p) { seq++; Add(new(name, "VW_PIEZOMETER", "PRESSURE", "kg/cm²", "ACE_LINEAR", "ACE 1510",
            [new(name, "", logger, Ch(), VwFormula.AceLinear, C(("GF", -0.0016), ("Tct", 0.0004)), 9000 + 6 * (seq % 40), 25, 0, 0, null)]), p); }
        void Head(string name, double tip, DdPlace p) { seq++; Add(new(name, "VW_PIEZOMETER", "HEAD", "m", "GEOKON_LINEAR", "Geokon 4500S",
            [new(name, "", logger, Ch(), VwFormula.GeokonLinear, C(("G", -0.155), ("K", 0.12), ("H", tip), ("PU_KPA", 1)), 9300 + 7 * (seq % 40), 25, 0, 0, null)]), p with { Z = tip, Heads = [tip] }); }
        void Ep(string name, DdPlace p) { seq++; Add(new(name, "VW_EARTH_PRESSURE", "PRESSURE", "kPa", "GEOKON_LINEAR", "Geokon 4800",
            [new(name, "", logger, Ch(), VwFormula.GeokonLinear, C(("G", -0.25), ("K", 0.15)), 7600 + 9 * (seq % 40), 25, 0, 0, null)]), p); }
        void Ls(string name, DdPlace p) { seq++; Add(new(name, "VW_SETTLEMENT", "SETTLEMENT", "mm", "VW_LINEAR", "Geokon 4650",
            [new(name, "", logger, Ch(), VwFormula.VwLinear, C(("G", 0.35), ("K", 0.2)), 6000 + 11 * (seq % 40), 25, 0, 0, null)]), p); }
        void Sg(string name, DdPlace p) { seq++; Add(new(name, "VW_STRAIN", "STRAIN", "µε", "GEOKON_4200", "Geokon 4200",
            [new(name, "", logger, Ch(), VwFormula.Geokon4200, C(("B", 0.96), ("G", 3.304), ("C1", 12.2)), 2600 + 5 * (seq % 40), 25, 0, 0, null)]), p); }
        void Ct(string name, DdPlace p) { seq++; Add(new(name, "VW_REBAR", "FORCE", "kN", "VW_LINEAR", "Geokon 4911",
            [new(name, "", logger, Ch(), VwFormula.VwLinear, C(("G", -0.35)), 7000 + 8 * (seq % 40), 25, 0, 0, null)]), p); }
        void Kn(string name, DdPlace p) { seq++; Add(new(name, "VW_CRACKMETER", "DISPLACEMENT", "mm", "GEOKON_JOINT", "Geokon 4400 (25 mm)",
            [new(name, "", logger, Ch(), VwFormula.GeokonJoint, C(("G", 0.0062), ("M", 0.000369), ("B", 0.572), ("L", 259)), 3000 + 10 * (seq % 40), 25, 0, 0, null)]), p); }
        void Nk(string name, bool ace, DdPlace p) { seq++; Add(ace
            ? new(name, "VW_TEMPERATURE_VW", "TEMPERATURE", "°C", "ACE_1010", "ACE 1010", [new(name, "", logger, Ch(), VwFormula.Ace1010, C(("GF", 0.011), ("ZR", 1200 + seq % 40)), null, null, 0, 0, null)])
            : new(name, "VW_TEMPERATURE_VW", "TEMPERATURE", "°C", "GEOKON_4700", "Geokon 4700", [new(name, "", logger, Ch(), VwFormula.Geokon4700, C(("G", 0.012), ("R0", 1000 + seq % 40)), null, null, 0, 0, null)]), p); }
        void Ng(string name, DdPlace p) { seq++; var a = Ch(); var b = Ch(); Add(new(name, "VW_TILTMETER_2", "TILT", "°", "GEOKON_LINEAR", "Geokon 6350",
            [new(name, "A", logger, a, VwFormula.GeokonLinear, C(("G", 0.00045), ("K", 0.0002)), 7000 + 5 * (seq % 40), 25, 0, 0, null),
             new(name, "B", logger, b, VwFormula.GeokonLinear, C(("G", 0.00045), ("K", 0.0002)), 7100 + 5 * (seq % 40), 25, 0, 0, null)]), p); }
        void Ipi(string name, DdPlace p)
        {
            var n = p.Heads.Length;
            Add(new(name, $"VW_IPI_STRING_{n}", "DEFLECTION", "mm", "VW_IPI_CUMULATIVE", $"Geokon 6300 – chuỗi {n} đoạn",
                [.. Enumerable.Range(1, n).Select(i => new VwSignal(name, $"S{i}", logger, Ch(), VwFormula.IpiSegment, C(("G", 0.00028), ("L", 6000)), 7000 + 40 * i, 25, 0, 0, null))]), p);
        }
        void Bd(string name, DdPlace p) => Add(new(name, "VW_EXTENSOMETER_3", "DISPLACEMENT", "mm", "GEOKON_LINEAR", "Geokon A-6 + 4450 (3 điểm)",
            [.. Enumerable.Range(1, 3).Select(i => new VwSignal(name, $"P{i}", logger, Ch(), VwFormula.GeokonLinear, C(("G", 0.0125)), 5200 + 60 * i, 25, 0, 0, null))]), p);
        void Weir(string name, DdPlace p) { seq++; Add(new(name, "VW_WEIR_V", "FLOW", "L/s", "VW_WEIR_VNOTCH", "Đập tràn chữ V 90° + Geokon 4675",
            [new(name, "", logger, Ch(), VwFormula.WeirVNotch, C(("G", 0.021), ("E", 0), ("CD", 0.578), ("THETA", 90), ("KH", 0.85)), 3000 + 20 * (seq % 10), 25, 0, 0, null)]), p); }

        const string PWP = "PORE_WATER_PRESSURE", PHR = "PHREATIC_LINE", FND = "FOUNDATION_SEEPAGE", ABT = "ABUTMENT_SEEPAGE", EPR = "EARTH_PRESSURE", SET = "SETTLEMENT",
            GWL = "GROUNDWATER_LEVEL";

        // DL-01 vai trái + thủy văn thượng lưu (12)
        NewLogger();
        Ace("VT-TV01", P("VT", "TV", ABT, 0, 20, 0, 35, true)); Ace("VT-TV02", P("VT", "TV", ABT, 0, 20, 0, 25, true));
        Ace("VT-TV03", P("VT", "TV", ABT, 0, 60, 0, 30, true)); Ace("VT-TV04", P("VT", "TV", ABT, 0, 60, 0, 20, true));
        { var g = Ground(40); Bd("VT-BD", P("VT", "BD", "ROCK_DEFORMATION", 0, 40, 0, g, true, [g - 10, g - 20, g - 30])); }
        Head("GN-01", Terrain(30, 120) - 12, P("HL", "GN", GWL, 0, 30, 120, 0));
        Head("GN-02", Terrain(70, 150) - 12, P("HL", "GN", GWL, 0, 70, 150, 0));
        Head("GN-03", Terrain(100, 200) - 12, P("HL", "GN", GWL, 0, 100, 200, 0));
        Head("MNH-01", 26.5, P("TV", "MNH", "RESERVOIR_WATER_LEVEL", 1, 120, -125, 0));
        Head("MNH-02", 26.6, P("TV", "MNH", "RESERVOIR_WATER_LEVEL", 1, 121, -125, 0));
        // DL-02 MC-1 thân đập + cống phần 1 (16)
        NewLogger();
        Xtp("MC1-DBH01", P("MC1", "DBH", PHR, 1, 120, 12, 31)); Xtp("MC1-DBH02", P("MC1", "DBH", PHR, 1, 120, 25, 31)); Xtp("MC1-DBH03", P("MC1", "DBH", PHR, 1, 120, 38, 31));
        Pz("MC1-PZ01", P("MC1", "PZ", PWP, 1, 120, -4, 36)); Pz("MC1-PZ02", P("MC1", "PZ", PWP, 1, 120, 4, 36));
        Xtp("MC1-TN01", P("MC1", "TN", FND, 1, 120, -10, 25));
        Ls("MC1-LS01", P("MC1", "LS", SET, 1, 120, 2, 38, true));
        foreach (var (i, o) in new[] { (1, -20.0), (2, 0), (3, 20) }) Ep($"CG-EP{i:00}", P("CG", "EPC", EPR, 1, 120, o, 29.8));
        foreach (var (i, o) in new[] { (1, -20.0), (2, 0), (3, 20) }) Sg($"CG-SG{i:00}", P("CG", "SGC", "CONCRETE_STRESS", 1, 120, o, 29.6));
        Kn("CG-KN01", P("CG", "KNC", "JOINT_DISPLACEMENT", 1, 120, -10, 28.4)); Kn("CG-KN02", P("CG", "KNC", "JOINT_DISPLACEMENT", 1, 120, 10, 28.4));
        Nk("CG-NK01", false, P("CG", "NKC", "CONCRETE_TEMPERATURE", 1, 120, -20, 28.4));
        // DL-03 cống phần 2 + hạ lưu (13)
        NewLogger();
        foreach (var (i, o) in new[] { (1, -20.0), (2, 0), (3, 20) }) Ct($"CG-CT{i:00}", P("CG", "CTC", "REINFORCEMENT_STRESS", 1, 120, o, 27.2));
        Nk("CG-NK02", false, P("CG", "NKC", "CONCRETE_TEMPERATURE", 1, 120, 0, 28.4)); Nk("CG-NK03", false, P("CG", "NKC", "CONCRETE_TEMPERATURE", 1, 120, 20, 28.4));
        Head("MHL-01", 11, P("HL", "MHL", "TAILWATER_LEVEL", 3, 300, 150, 0));
        Head("MHL-02", 25, P("HL", "MHL", "TAILWATER_LEVEL", 0, 120, 112, 0));
        foreach (var (i, c) in new[] { (1, 150.0), (2, 250), (3, 350), (4, 450) })
            Weir($"Q-{i:00}", P("HL", "Q", "WATER_FLOW", 0, c, Toes(Ground(c)).Down + 4, Ground(c) - 0.5));
        Head("GN-04", Terrain(250, 115) - 12, P("HL", "GN", GWL, 0, 250, 115, 0));
        Head("GN-05", Terrain(350, 115) - 12, P("HL", "GN", GWL, 0, 350, 115, 0));
        // DL-04 MC-2, DL-07 MC-4 (16 mỗi mặt cắt)
        void Mc24(int n)
        {
            var c = SectionChainage[n]; var a = $"MC{n}";
            Pz($"{a}-PZ01", P(a, "PZ", PWP, n, c, -6, 23)); Pz($"{a}-PZ02", P(a, "PZ", PWP, n, c, 6, 23));
            Pz($"{a}-PZ03", P(a, "PZ", PWP, n, c, -5, 33)); Pz($"{a}-PZ04", P(a, "PZ", PWP, n, c, 5, 33));
            Xtp($"{a}-DBH01", P(a, "DBH", PHR, n, c, 20, 21)); Xtp($"{a}-DBH02", P(a, "DBH", PHR, n, c, 40, 21)); Xtp($"{a}-DBH03", P(a, "DBH", PHR, n, c, 60, 21));
            Xtp($"{a}-TN01", P(a, "TN", FND, n, c, -15, 17)); Xtp($"{a}-TN02", P(a, "TN", FND, n, c, 15, 17));
            Ep($"{a}-EP01", P(a, "EP", EPR, n, c, 0, 25, true)); Ep($"{a}-EP02", P(a, "EP", EPR, n, c, 0, 35, true));
            Ls($"{a}-LS01", P(a, "LS", SET, n, c, 2, 24, true)); Ls($"{a}-LS02", P(a, "LS", SET, n, c, 2, 34, true));
            Ipi($"{a}-IN", P(a, "IN", "INCLINOMETER", n, c, 42, 32, false, [17, 23, 29]));
        }
        NewLogger(); Mc24(2);
        // DL-05 + DL-06 MC-3 (32)
        NewLogger();
        {
            const int n = 3; const double c = 300; const string a = "MC3";
            var k = 0;
            foreach (var z in new[] { 17.0, 25, 33 })
                foreach (var o in z == 33 ? new[] { -5.0, 0, 5 } : [-7.0, 0, 7])
                    Pz($"{a}-PZ{++k:00}", P(a, "PZ", PWP, n, c, o, z, o == 0));
            Pz($"{a}-PZ10", P(a, "PZTL", PWP, n, c, -45, 18)); Pz($"{a}-PZ11", P(a, "PZTL", PWP, n, c, -30, 28));
            foreach (var (i, o) in new[] { (1, 20.0), (2, 35), (3, 55), (4, 80) }) Xtp($"{a}-DBH{i:00}", P(a, "DBH", PHR, n, c, o, 15));
            Xtp($"{a}-TN01", P(a, "TN", FND, n, c, -20, 10));
            NewLogger();
            Xtp($"{a}-TN02", P(a, "TN", FND, n, c, 0, 6, true)); Xtp($"{a}-TN03", P(a, "TN", FND, n, c, 20, 10));
            Ep($"{a}-EP01", P(a, "EP", EPR, n, c, 0, 20, true)); Ep($"{a}-EP02", P(a, "EP", EPR, n, c, 0, 30, true)); Ep($"{a}-EP03", P(a, "EP", EPR, n, c, 8, 20));
            foreach (var (i, z) in new[] { (1, 15.0), (2, 27), (3, 37) }) Ls($"{a}-LS{i:00}", P(a, "LS", SET, n, c, 2, z, true));
            foreach (var (i, o) in new[] { (4, -40.0), (5, -15), (6, 15), (7, 40) }) Ls($"{a}-LS{i:00}", P(a, "LS", SET, n, c, o, 14));
            Ipi($"{a}-IN", P(a, "IN", "DAM_DISPLACEMENT", n, c, 42, 32, false, [11, 17, 23, 29]));
        }
        NewLogger(); Mc24(4);
        // DL-08 MC-5 + GN-06…07 (12)
        NewLogger();
        {
            const int n = 5; const double c = 480; const string a = "MC5";
            foreach (var (i, o) in new[] { (1, 12.0), (2, 25), (3, 38) }) Xtp($"{a}-DBH{i:00}", P(a, "DBH", PHR, n, c, o, 31));
            Pz($"{a}-PZ01", P(a, "PZ", PWP, n, c, -4, 35)); Pz($"{a}-PZ02", P(a, "PZ", PWP, n, c, 4, 35)); Pz($"{a}-PZ03", P(a, "PZ", PWP, n, c, 0, 41, true));
            Pz($"{a}-PZ04", P(a, "PZTL", PWP, n, c, -25, 34));
            Xtp($"{a}-TN01", P(a, "TN", FND, n, c, 0, 25, true));
            Ls($"{a}-LS01", P(a, "LS", SET, n, c, 2, 38, true));
            Ep($"{a}-EP01", P(a, "EP", EPR, n, c, 0, 33, true));
            Head("GN-06", Terrain(460, 90) - 12, P("HL", "GN", GWL, 0, 460, 90, 0));
            Head("GN-07", Terrain(500, 100) - 12, P("HL", "GN", GWL, 0, 500, 100, 0));
        }
        // DL-09 vai phải (11)
        NewLogger();
        foreach (var (i, c, z) in new[] { (1, 540.0, 30.0), (2, 540, 20), (3, 580, 35), (4, 580, 25), (5, 610, 38), (6, 610, 28) })
            Ace($"VP-TV{i:00}", P("VP", "TV", ABT, 0, c, 0, z, true));
        { var g = Ground(560); Bd("VP-BD", P("VP", "BD", "ROCK_DEFORMATION", 0, 560, 0, g, true, [g - 10, g - 20, g - 30])); }
        Head("GN-08", Terrain(520, 150) - 12, P("HL", "GN", GWL, 0, 520, 150, 0));
        Head("GN-09", Terrain(580, 130) - 12, P("HL", "GN", GWL, 0, 580, 130, 0));
        // DL-10 tràn: đẩy nổi, khe, nhiệt độ, mạch động (13)
        NewLogger();
        Pz("TR-AD01", P("TR", "AD", "UPLIFT_PRESSURE", 0, 625, 2, 38)); Pz("TR-AD02", P("TR", "AD", "UPLIFT_PRESSURE", 0, 635, 8, 38));
        Pz("TR-AD03", P("TR", "AD", "UPLIFT_PRESSURE", 0, 625, 60, ChuteTop(60) - 1)); Pz("TR-AD04", P("TR", "AD", "UPLIFT_PRESSURE", 0, 635, 100, ChuteTop(100) - 1));
        Kn("TR-KN01", P("TR", "KNT", "JOINT_DISPLACEMENT", 0, 625, 9, 39.5)); Kn("TR-KN02", P("TR", "KNT", "JOINT_DISPLACEMENT", 0, 635, 9, 39.5));
        Kn("TR-KN03", P("TR", "KNT", "JOINT_DISPLACEMENT", 0, 625, 70, ChuteTop(70) - 0.5)); Kn("TR-KN04", P("TR", "KNT", "JOINT_DISPLACEMENT", 0, 635, 70, ChuteTop(70) - 0.5));
        Nk("TR-NK01", true, P("TR", "NKT", "CONCRETE_TEMPERATURE", 0, 625, 3, 41)); Nk("TR-NK02", true, P("TR", "NKT", "CONCRETE_TEMPERATURE", 0, 630, 4, 40));
        Nk("TR-NK03", true, P("TR", "NKT", "CONCRETE_TEMPERATURE", 0, 645, 40, 34));
        Pz("TR-MD01", P("TR", "MD", "HYDRODYNAMIC_PRESSURE", 0, 630, 140, BasinFloor)); Pz("TR-MD02", P("TR", "MD", "HYDRODYNAMIC_PRESSURE", 0, 630, 160, BasinFloor));
        // DL-11 tràn: nghiêng 2 trục, ứng suất bê tông, cốt thép, áp lực đất sau tường (9 đầu đo, 12 kênh)
        NewLogger();
        Ng("TR-NG01", P("TR", "NG", "TILT", 0, 615, 40, 36)); Ng("TR-NG02", P("TR", "NG", "TILT", 0, 645, 40, 36)); Ng("TR-NG03", P("TR", "NG", "TILT", 0, 635, 3, 43));
        Sg("TR-SG01", P("TR", "SGT", "CONCRETE_STRESS", 0, 625, 2, 38.5)); Sg("TR-SG02", P("TR", "SGT", "CONCRETE_STRESS", 0, 635, 2, 38.5));
        Ct("TR-CT01", P("TR", "CTT", "REINFORCEMENT_STRESS", 0, 615, 30, 35)); Ct("TR-CT02", P("TR", "CTT", "REINFORCEMENT_STRESS", 0, 645, 30, 35));
        Ep("TR-EP01", P("TR", "EPT", EPR, 0, 612, 30, 36)); Ep("TR-EP02", P("TR", "EPT", EPR, 0, 648, 30, 36));
        if (logger != Loggers) throw new InvalidOperationException($"Bố trí ra {logger} datalogger, cần {Loggers}.");

        // ngưỡng vàng / cam / đỏ theo mô hình (mục 7 thiết kế) – gắn vào tín hiệu
        var withThr = list.Select(s => s with { Signals = [.. s.Signals.Select(g => g with { Thresholds = ThresholdFor(s, places[s.Name], g) })] }).ToList();
        return (withThr, places);
    }

    /// <summary>Mặt dốc nước tràn: +40 ở cuối ngưỡng (cách tim 10 m) xuống +20 ở đầu bể tiêu năng (130 m).</summary>
    public static double ChuteTop(double off) => off <= 10 ? Sill : 40 - (off - 10) / 6;
    public const double BasinFloor = 17;

    // ============================================================================ môi trường
    private const double Gamma = 9.80665;
    public static readonly TimeZoneInfo Tz = DemoModel.Tz;
    public static DateTime Local(DateTimeOffset utc) => TimeZoneInfo.ConvertTime(utc, Tz).DateTime;
    private static double Doy(DateTimeOffset t) { var l = Local(t); return l.DayOfYear - 1 + l.TimeOfDay.TotalDays; }

    /// <summary>Lũ 25–28/11/2026 (ngày tính từ <see cref="DefaultStart"/>), đỉnh +44,0 chiều 27/11; sau ngày 14 theo chu kỳ năm.</summary>
    private static readonly (double D, double H)[] History =
        [(0, 41.20), (4.5, 41.35), (5, 41.45), (6, 42.40), (7, 43.60), (7.6, 44.00), (8.2, 43.70), (9, 43.00), (10, 42.50), (12, 42.15), (14, 42.00)];
    /// <summary>Chu kỳ năm (ngày trong năm 0…365): hạ dần mùa khô ~3 cm/ngày từ 12/2026, thấp nhất tháng 7–8, lên lại mùa mưa.</summary>
    private static readonly (double Doy, double H)[] Yearly =
        [(-27, 42.00), (0, 41.20), (60, 39.40), (120, 36.60), (180, 34.50), (215, 34.20), (250, 36.50), (280, 39.50), (305, 41.30), (325, 41.40), (338, 42.00), (365, 41.20)];

    private static double Smooth((double X, double Y)[] t, double x)
    {
        if (x <= t[0].X) return t[0].Y;
        for (var i = 1; i < t.Length; i++)
            if (x <= t[i].X) { var (x0, y0) = t[i - 1]; var (x1, y1) = t[i]; var f = (x - x0) / (x1 - x0); return y0 + (y1 - y0) * (0.5 - 0.5 * Math.Cos(Math.PI * f)); }
        return t[^1].Y;
    }

    /// <summary>Mực nước hồ (m) theo thời gian (không phụ thuộc kịch bản – dùng chung cho ngưỡng).</summary>
    public static double Reservoir(DateTimeOffset t)
    {
        var d = (t - DefaultStart).TotalDays;
        if (d < 14) return Smooth(History, Math.Max(0, d));
        return Smooth(Yearly, Doy(t));
    }

    /// <summary>Mực nước hồ «trễ»: trung bình 3 mốc trong khoảng trễ (đáp ứng chậm của thân đập / nền).</summary>
    public static double Lagged(DateTimeOffset t, double lagDays)
        => lagDays <= 0 ? Reservoir(t) : (Reservoir(t - TimeSpan.FromDays(lagDays / 3)) + Reservoir(t - TimeSpan.FromDays(2 * lagDays / 3)) + Reservoir(t - TimeSpan.FromDays(lagDays))) / 3;

    /// <summary>Cột nước tràn qua ngưỡng (m) và lưu lượng xả (m³/s) – tràn 3 khoang × 10 m, ngưỡng tự do.</summary>
    public static double SpillHead(DateTimeOffset t) => Math.Max(0, Reservoir(t) - Sill);
    public static double SpillFlow(DateTimeOffset t) => 2.0 * 30 * Math.Pow(SpillHead(t), 1.5);
    /// <summary>Mực nước hạ lưu (m) tại sông K0+300: nền +13,5, lên theo lưu lượng xả (đỉnh ~ +16).</summary>
    public static double Tail(DateTimeOffset t) => 13.5 + 2.5 * Math.Pow(SpillFlow(t) / 170.0, 0.6) + 0.05 * Math.Sin(2 * Math.PI * Doy(t) / 365.25);

    private static readonly double[] AirMonthly = [21.5, 22.5, 24.5, 27.0, 29.0, 30.0, 29.8, 29.5, 28.0, 26.0, 24.5, 22.0];
    public static double Air(DateTimeOffset t)
    {
        var l = Local(t); var m = (l.DayOfYear - 15.0) / 30.44; var i0 = (int)Math.Floor(m); var f = m - i0;
        var a = AirMonthly[((i0 % 12) + 12) % 12]; var b = AirMonthly[(((i0 + 1) % 12) + 12) % 12];
        return a + (b - a) * f + 3.5 * Math.Cos(2 * Math.PI * (l.TimeOfDay.TotalHours - 14) / 24);
    }
    private static double AirAvg(DateTimeOffset t, double days) { var s = 0.0; for (var k = 0; k < 4; k++) s += Air(t - TimeSpan.FromDays(days * k / 4)); return s / 4; }
    /// <summary>Nhiệt độ bê tông cống (trong thân đập – ổn định, dao động ngày ± 0,5 °C).</summary>
    public static double CulvertConcrete(DateTimeOffset t) => 0.6 * AirAvg(t, 10) + 0.4 * 24 + 0.5 * Math.Cos(2 * Math.PI * (Local(t).TimeOfDay.TotalHours - 16) / 24);
    /// <summary>Nhiệt độ bê tông tràn (lộ thiên – theo không khí trễ ~3 giờ, biên độ ngày ± 3 °C).</summary>
    public static double SpillConcrete(DateTimeOffset t, double depth = 0.3) => 0.85 * Air(t - TimeSpan.FromHours(2 + 4 * depth)) + 0.15 * 26;
    /// <summary>Nhiệt độ đất / nước tại đầu đo chôn sâu z m dưới mặt.</summary>
    public static double GroundTemp(DateTimeOffset t, double depth) => 25 + 3.5 * Math.Exp(-depth / 3) * Math.Sin(2 * Math.PI * (Doy(t) - 105 - 10 * depth) / 365.25);

    // ============================================================================ kịch bản
    public sealed record Scenario(DateTimeOffset Start, DateTimeOffset LiveFrom, int Seed = 20261220)
    {
        public double Days(DateTimeOffset t) => (t - Start).TotalDays;
        public bool WireBroken(string sensor, DateTimeOffset t) => sensor == WireBreakSensor && Days(t) is >= 15 and < 17;
        public bool Stuck(string sensor, DateTimeOffset t) => sensor == StuckSensor && Days(t) is >= 20 and < 22;
        public double WeeklyAlarm(string sensor, DateTimeOffset t)
        {
            if (sensor != AlarmSensor || t < LiveFrom) return 0;
            var l = Local(t); if (l.DayOfWeek != DayOfWeek.Tuesday) return 0;
            var h = l.TimeOfDay.TotalHours;
            return h is >= 10 and < 13 ? 1 : h is > 9.5 and < 10 ? (h - 9.5) * 2 : h is >= 13 and < 13.5 ? (13.5 - h) * 2 : 0;
        }
        public bool InOutage(int logger, DateTimeOffset now)
        {
            if (logger != OutageLogger || now < LiveFrom) return false;
            var l = Local(now); return l.DayOfWeek == DayOfWeek.Sunday && l.Day <= 7 && l.Hour is >= 2 and < 6;
        }
        /// <summary>Q-03 tăng 1 %/ngày kể từ lúc chạy thật.</summary>
        public double Trend(string sensor, DateTimeOffset t) => sensor == TrendSensor && t > LiveFrom ? 1 + 0.01 * (t - LiveFrom).TotalDays : 1;
    }

    // ============================================================================ mô hình vật lý
    /// <summary>Mực nước tại chân hạ lưu của mặt cắt: rãnh tiêu (mặt đất + 0,3) hoặc mực nước sông nếu cao hơn.</summary>
    private static double ToeHead(double zg, DateTimeOffset t) => Math.Max(zg + 0.3, Tail(t));

    /// <summary>Cột nước thấm (m) trong thân đập tại (khoảng cách tới tim, cao độ) của mặt cắt đáy zg – mực nước hồ cho qua hàm trễ theo vùng.</summary>
    public static double BodyHead(double zg, double off, double z, Func<double, double> hl, DateTimeOffset t)
    {
        var hd = ToeHead(zg, t); var xu = -CoreHalf(z); var xd = CoreHalf(z);
        if (off <= xu) return hl(1.5);
        if (off <= xd)
        {
            var hu = hl(5 + 0.25 * (Crest - z)); var hc = hd + 0.22 * (hu - hd);
            return hu - (hu - hc) * (off - xu) / (xd - xu);
        }
        var h3 = hl(3); var hcd = hd + 0.22 * (h3 - hd);
        return hd + (hcd - hd) * Math.Exp(-(off - xd) / 30);
    }

    /// <summary>Cột nước thấm (m) trong nền tại khoảng cách tới tim: giảm dần từ chân thượng lưu tới chân hạ lưu, tụt 40 % qua chân khay.</summary>
    public static double FoundationHead(double zg, double off, Func<double, double> hl, DateTimeOffset t)
    {
        var (u, d) = Toes(zg); var hu = hl(4); var hd = ToeHead(zg, t);
        var s = Math.Clamp((off - u) / (d - u), 0, 1); var sc = (0 - u) / (d - u);
        var f = s <= sc ? 0.3 * s / sc : 0.7 + 0.3 * (s - sc) / (1 - sc);
        return hu - (hu - hd) * f;
    }

    /// <summary>Lún tổng (mm) ở cuối quá trình của một đầu đo: phụ thuộc chiều cao đập phía trên nền và vị trí theo chiều cao (lớn nhất giữa thân).</summary>
    public static double SettlementFinal(double zg, double off, double z)
    {
        var hd = Math.Max(1, Surface(off) - zg); var zeta = Math.Clamp((z - zg) / hd, 0, 1);
        return hd * (2.0 + 3.0 * 4 * zeta * (1 - zeta));
    }
    private static double Consol(double d) => 1 - Math.Exp(-(d + 300) / 250);

    private static double SectionGround(DdPlace p) => p.Section > 0 ? Ground(SectionChainage[p.Section]) : Ground(p.Ch);

    /// <summary>
    /// Giá trị kỹ thuật thật (đơn vị đầu ra) theo mô hình – <paramref name="hlOverride"/> thay mực nước hồ (để tính ngưỡng ở mực nước cố định).
    /// Chuỗi nghiêng: chuyển vị CỘNG DỒN từ đoạn dưới cùng tới đoạn của tín hiệu.
    /// </summary>
    public static double Engineering(Scenario sc, VwSignal s, DateTimeOffset t, double? hlOverride = null) => Engineering(Places[s.Sensor], sc, s, t, hlOverride);

    private static double Engineering(DdPlace p, Scenario sc, VwSignal s, DateTimeOffset t, double? hlOverride)
    {
        var d = sc.Days(t);
        double Hl(double lag) => hlOverride ?? Lagged(t, lag);
        var hs = hlOverride is { } ho ? Math.Max(0, ho - Sill) : SpillHead(t);
        var qs = 2.0 * 30 * Math.Pow(hs, 1.5);
        var zg = SectionGround(p);
        double Kpa(double head) => Gamma * Math.Max(0, head - p.Z);
        switch (p.Kind)
        {
            case "MNH": return hlOverride ?? Reservoir(t);
            case "MHL":
                return p.Section == 3 ? Tail(t) : 26.2 + 0.15 * Math.Max(0, Hl(0.5) - Mnc) / 14;
            case "GN":
            {
                var ground = Terrain(p.Ch, p.Off);
                var lvl = ground - 2.5 + 0.2 * (Hl(7) - 41.2) + 0.25 * Math.Sin(2 * Math.PI * (Doy(t) - 230) / 365.25);
                return Math.Max(lvl, p.Ch is > 200 and < 400 ? Tail(t) + 0.3 : lvl);
            }
            case "PZ" or "PZTL" or "DBH": return Kpa(BodyHead(zg, p.Off, p.Z, Hl, t));
            case "TN": return Kpa(FoundationHead(zg, p.Off, Hl, t));
            case "TV": return Kpa(Ground(p.Ch) - 4 + 0.5 * (Hl(5) - 41.2)) / DemoModel.KpaPerKgCm2;
            case "AD":
                return p.Off < 10 ? Kpa(38 + 0.45 * (Hl(0.5) - 38) + 1.1 * hs) : Kpa(p.Z + 0.4 + 0.25 * (Hl(1) - 41.2) + 0.9 * hs);
            case "MD":
            {
                var water = BasinFloor + 0.6 + 3.8 * Math.Pow(qs / 170.0, 0.6);
                return Gamma * (water - BasinFloor);
            }
            case "Q":
            {
                var i = int.Parse(s.Sensor[2..], CultureInfo.InvariantCulture);
                var q = new[] { 1.2, 1.6, 1.8, 1.3 }[i - 1] * Math.Pow(Math.Max(0.1, Hl(4) - Mnc) / 13.2, 1.5);
                return q;
            }
            case "EP":
            {
                var k = Math.Abs(p.Off) <= CoreHalf(p.Z) - 1 ? 0.85 : 0.9;
                return 20 * (Surface(p.Off) - p.Z) * k * (1 + 0.015 * Math.Log(1 + (d + 300) / 60)) + 0.8 * (Hl(8) - 41.2);
            }
            case "EPC": return 20 * (Surface(p.Off) - p.Z) * 1.25 * (1 + 0.01 * Math.Log(1 + (d + 300) / 60));
            case "EPT": return 0.5 * 20 * (Sill - p.Z) * (1 + 0.004 * (SpillConcrete(t) - 25)) + 0.6 * (Hl(2) - 41.2);
            case "LS":
                return SettlementFinal(zg, p.Off, p.Z) * Consol(d);
            case "SGC":
            {
                var roof = 20 * (Surface(p.Off) - 29.8) * 1.25;
                return -120 - 6 * (CulvertConcrete(t) - 25) - 0.12 * roof;
            }
            case "CTC": return -12 + 0.5 * (25 - CulvertConcrete(t)) - 0.02 * 20 * (Surface(p.Off) - 29.8) * 1.25;
            case "KNC": return 1.2 + 0.4 * (p.Off > 0 ? 1 : 0) + 0.015 * (25 - CulvertConcrete(t)) + 0.3 * (1 - Math.Exp(-(d + 300) / 400));
            case "NKC": return CulvertConcrete(t) + 0.15 * (p.Off / 20);
            case "KNT": return 2.0 + 0.3 * (p.Ch > 630 ? 1 : 0) + 0.2 * (p.Off > 50 ? 1 : 0) + 0.035 * (25 - SpillConcrete(t, 0.5));
            case "NKT": return SpillConcrete(t, p.Off > 10 ? 0.4 : 1.2);
            case "NG":
            {
                var tc = SpillConcrete(t, 0.5) - 25;
                return s.Code == "A" ? 0.02 * (p.Ch > 630 ? 1 : -1) + 0.004 * tc + 0.01 * hs : -0.015 + 0.0025 * tc - 0.006 * (Hl(1) - 41.2);
            }
            case "SGT": return -80 - 5 * (SpillConcrete(t, 1) - 25) - 15 * hs;
            case "CTT": return 8 + 0.8 * (SpillConcrete(t, 0.6) - 25) + 0.08 * (0.5 * 20 * (Sill - 36));
            case "IN":
            {
                var k = int.Parse(s.Code[1..], CultureInfo.InvariantCulture);
                var seg = SegmentDeflections(p, d, Hl(2));
                return seg.Take(k).Sum();
            }
            case "BD":
            {
                var k = int.Parse(s.Code[1..], CultureInfo.InvariantCulture); var depth = 10.0 * k;
                return 0.008 * depth * (1 + 0.05 * (Hl(10) - 41.2)) + 0.02 * depth / 30 * Math.Log(1 + (d + 200) / 100);
            }
            default: throw new ArgumentOutOfRangeException(nameof(s), $"{s.Sensor}: loại {p.Kind}");
        }
    }

    /// <summary>Chuyển vị ngang từng đoạn chuỗi nghiêng (mm, + về hạ lưu), đoạn 1 = dưới cùng (cắm vào nền): trôi chậm ~0,1 mm/tháng + nhích theo mực nước.</summary>
    public static double[] SegmentDeflections(DdPlace p, double days, double hl)
    {
        double[] w = p.Heads.Length == 4 ? [0.03, 0.17, 0.33, 0.47] : [0.10, 0.35, 0.55];
        var amp = (p.Heads.Length == 4 ? 6.0 : 4.0) + 0.0033 * Math.Max(0, days) + 0.12 * (hl - 41.2);
        return [.. w.Select(x => x * amp)];
    }

    /// <summary>Nhiệt độ tại nhiệt điện trở của đầu đo (°C).</summary>
    public static double SensorTemperature(Scenario sc, VwSignal s, DateTimeOffset t)
    {
        var p = Places[s.Sensor];
        var baseT = p.Kind switch
        {
            "SGC" or "CTC" or "KNC" or "NKC" or "EPC" => CulvertConcrete(t),
            "SGT" or "CTT" or "KNT" or "NKT" or "NG" => SpillConcrete(t, 0.6),
            "EPT" => SpillConcrete(t, 2.0),
            "Q" or "MD" => 24 + 0.3 * Math.Sin(2 * Math.PI * Local(t).TimeOfDay.TotalHours / 24),
            "MNH" or "MHL" => 23.5 + 2 * Math.Sin(2 * Math.PI * (Doy(t) - 110) / 365.25),
            _ => GroundTemp(t, Math.Max(0.5, Surface(p.Off) - p.Z)),
        };
        return baseT + (Hash01(sc.Seed, s.Output + "T", Slot(t)) - 0.5) * 0.04;
    }

    private static double Noise(VwSignal s, DdPlace p) => p.Kind switch
    {
        "MNH" or "MHL" or "GN" => 0.015, "Q" => 0.02, "MD" => 0.8, "EP" or "EPC" or "EPT" => 0.6, "LS" => 0.1, "SGC" or "SGT" => 1.0, "CTC" or "CTT" => 0.2,
        "KNC" or "KNT" => 0.004, "NKC" or "NKT" => 0.02, "NG" => 0.0004, "IN" => 0.02, "BD" => 0.004, "TV" => 0.005, _ => 0.5,
    };

    /// <summary>Giá trị kỹ thuật thật kèm kịch bản (vượt ngưỡng hằng tuần, xu thế, nhiễu tất định).</summary>
    public static double Target(Scenario sc, VwSignal s, DateTimeOffset t)
    {
        var p = Places[s.Sensor];
        var e = Engineering(sc, s, t);
        if (p.Kind == "MD") e += SpillFlow(t) / 170.0 * 4 * Math.Sin(t.ToUnixTimeSeconds() / 37.0); // dao động khi tràn xả
        if (sc.WeeklyAlarm(s.Sensor, t) is var w and > 0 && s.Thresholds is { } th)
        {
            var peak = th.Y + 0.4 * (th.O - th.Y);
            e += (Math.Max(e, peak) - e) * w;
        }
        e *= sc.Trend(s.Sensor, t);
        return e + (Hash01(sc.Seed, s.Output, Slot(t)) - 0.5) * Noise(s, p);
    }

    /// <summary>Một lần đo: Hz làm tròn 0,1; °C làm tròn 0,01. Đứt dây → không có kênh; kẹt số → lặp lại đúng số đọc đầu khoảng.</summary>
    public static VwModel.Reading Read(Scenario sc, VwSignal s, DateTimeOffset mark)
    {
        if (sc.Stuck(s.Sensor, mark)) mark = sc.Start.AddDays(20);
        var p = Places[s.Sensor];
        var e = Target(sc, s, mark);
        var t = SensorTemperature(sc, s, mark);
        if (sc.WireBroken(s.Sensor, mark)) return new(s, null, null, e);
        double own = e;
        if (p.Kind == "IN")
        {
            // tín hiệu đoạn k chỉ mang chuyển vị CỦA ĐOẠN đó; máy chủ cộng dồn từ các đoạn dưới (VW_IPI_CUMULATIVE)
            own = e - (s.Code == "S1" ? 0 : Target(sc, Prev(s), mark));
        }
        var inv = p.Kind is "MNH" or "MHL" or "GN" ? (own - s.Coef["H"]) * Gamma / s.Coef["PU_KPA"] : own;
        var hz = Math.Round(Math.Sqrt(VwModel.InvertDigit(s, inv, t) * 1000.0), 1, MidpointRounding.AwayFromZero);
        return new(s, hz, Math.Round(t, 2, MidpointRounding.AwayFromZero), e);
    }

    private static VwSignal Prev(VwSignal s) => Signals.Single(g => g.Sensor == s.Sensor && g.Code == $"S{int.Parse(s.Code[1..], CultureInfo.InvariantCulture) - 1}");

    /// <summary>Đáp án giá trị kỹ thuật từ Hz/°C đã gửi: công thức hãng tự cài; mực nước = cao độ đầu đo + P/γ; chuỗi nghiêng = cộng dồn các đoạn dưới.</summary>
    public static double? Expected(VwSignal s, IReadOnlyDictionary<string, (double? Hz, double? C)> sent)
    {
        var p = Places[s.Sensor];
        var (hz, c) = sent[s.Output];
        if (p.Kind == "IN")
        {
            var sum = 0.0;
            foreach (var g in Signals.Where(g => g.Sensor == s.Sensor).OrderBy(g => g.Code, StringComparer.Ordinal))
            {
                var (h2, c2) = sent[g.Output];
                if (VwModel.Forward(g, h2, c2) is not { } v) return null;
                sum += v;
                if (g.Code == s.Code) break;
            }
            return sum;
        }
        var v0 = VwModel.Forward(s, hz, c);
        return v0 is { } kpa && p.Kind is "MNH" or "MHL" or "GN" ? s.Coef["H"] + kpa * s.Coef["PU_KPA"] / Gamma : v0;
    }

    // ============================================================================ ngưỡng (thiết kế mục 7)
    private static (double Y, double O, double R)? ThresholdFor(VwSensor s, DdPlace p, VwSignal g)
    {
        var sc = new Scenario(DefaultStart, DefaultStart.AddDays(30));
        var at = DefaultStart.AddDays(30);
        double E(double? h) => Engineering(p, sc, g, at, h);
        static (double, double, double) R3(double y, double o, double r, int dec) => (Math.Round(y, dec), Math.Round(o, dec), Math.Round(r, dec));
        switch (p.Kind)
        {
            case "MNH": return (43.0, 43.8, 44.6);
            case "PZ" or "PZTL" or "DBH" or "TN" or "AD":
            {
                var now = E(null); var y = Math.Max(E(43.2), now) + 0.15 * Math.Abs(now) + 5;
                var o = y + 0.1 * Math.Abs(now) + 5; var r = o + 0.1 * Math.Abs(now) + 5;
                return R3(y, o, r, 0);
            }
            case "TV":
            {
                var now = E(null); var y = Math.Max(E(43.2), now) * 1.15 + 0.05;
                return R3(y, y + 0.1 * now + 0.05, y + 0.2 * now + 0.1, 2);
            }
            case "EP" or "EPC":
            {
                var v = E(null); return R3(1.15 * v, 1.3 * v, 1.45 * v, 0);
            }
            case "LS":
            {
                var f = SettlementFinal(SectionGround(p), p.Off, p.Z); return R3(f, 1.15 * f, 1.3 * f, 0);
            }
            case "KNC" or "KNT": { var v = E(null); return R3(v + 1.5, v + 2.0, v + 2.5, 1); }
            case "IN": return (15, 20, 25);
            case "BD": return (1, 1.5, 2);
            case "Q":
            {
                var v = E(null);
                return s.Name == TrendSensor ? R3(1.12 * v, 1.4 * v, 1.7 * v, 2) : R3(1.6 * v, 2.0 * v, 2.5 * v, 2);
            }
            default: return null;
        }
    }

    // ============================================================================ tiện ích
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
}
