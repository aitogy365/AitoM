using System.Globalization;
using System.Text;

namespace AitoGSM.GiaLap;

/// <summary>Ghi tệp DXF ASCII tối giản (AC1021 – chữ UTF-8): bảng lớp + đa tuyến (LWPOLYLINE) + chữ (TEXT). Đơn vị mét.</summary>
public sealed class DxfWriter
{
    private readonly List<(string Name, int Aci)> _layers = [];
    private readonly StringBuilder _e = new();
    private int _handle = 0x100;

    public DxfWriter Layer(string name, int aci) { if (!_layers.Any(l => l.Name == name)) _layers.Add((name, aci)); return this; }

    private string H() => (_handle++).ToString("X", CultureInfo.InvariantCulture);
    private static string N(double v) => Math.Round(v, 3).ToString("0.###", CultureInfo.InvariantCulture);
    private void G(int code, string v) => _e.Append(code).Append('\n').Append(v).Append('\n');

    public void Poly(string layer, IEnumerable<(double X, double Y)> pts, bool closed = false)
    {
        var p = pts.Where(q => double.IsFinite(q.X) && double.IsFinite(q.Y)).ToList();
        if (p.Count < 2) return;
        G(0, "LWPOLYLINE"); G(5, H()); G(100, "AcDbEntity"); G(8, layer); G(100, "AcDbPolyline");
        G(90, p.Count.ToString(CultureInfo.InvariantCulture)); G(70, closed ? "1" : "0");
        foreach (var (x, y) in p) { G(10, N(x)); G(20, N(y)); }
    }

    public void Text(string layer, double x, double y, double h, string text)
    {
        G(0, "TEXT"); G(5, H()); G(100, "AcDbEntity"); G(8, layer); G(100, "AcDbText");
        G(10, N(x)); G(20, N(y)); G(30, "0"); G(40, N(h)); G(1, text); G(100, "AcDbText");
    }

    public override string ToString()
    {
        var s = new StringBuilder();
        void W(int c, string v) => s.Append(c).Append('\n').Append(v).Append('\n');
        W(0, "SECTION"); W(2, "HEADER"); W(9, "$ACADVER"); W(1, "AC1021"); W(9, "$DWGCODEPAGE"); W(3, "ANSI_1252"); W(9, "$INSUNITS"); W(70, "6"); W(0, "ENDSEC");
        W(0, "SECTION"); W(2, "TABLES");
        W(0, "TABLE"); W(2, "LAYER"); W(5, "2"); W(100, "AcDbSymbolTable"); W(70, _layers.Count.ToString(CultureInfo.InvariantCulture));
        var h = 0x20;
        foreach (var (name, aci) in _layers)
        {
            W(0, "LAYER"); W(5, (h++).ToString("X", CultureInfo.InvariantCulture)); W(100, "AcDbSymbolTableRecord"); W(100, "AcDbLayerTableRecord");
            W(2, name); W(70, "0"); W(62, aci.ToString(CultureInfo.InvariantCulture)); W(6, "Continuous");
        }
        W(0, "ENDTAB"); W(0, "ENDSEC");
        W(0, "SECTION"); W(2, "ENTITIES");
        s.Append(_e);
        W(0, "ENDSEC"); W(0, "EOF");
        return s.ToString();
    }
}

/// <summary>Một bản vẽ trong bộ: mã, tên, nhóm (TMB / MCD / MCN), tệp DXF, thuộc tính bộ bản vẽ, vị trí cảm biến (tên điểm → x, y của bản vẽ).</summary>
public sealed record DdSheet(string Code, string Name, string Group, string FileName, string Dxf, string? CrsId, string? Chainage, string? ViewDir,
    double ScaleH, double? ScaleV, double? XOriginM, int SortOrder, IReadOnlyDictionary<string, double[]> Placements);

/// <summary>
/// Bộ bản vẽ đập đất giả lập (thiết kế mục 3): TMB-01 tổng mặt bằng (VN-2000 / TM-3 107°45′ – cảm biến tự đặt theo tọa độ), MCD-T1 mặt cắt dọc theo tim đập
/// (x = lý trình), MC-1…MC-5 mặt cắt ngang (x = khoảng cách từ mép nước thượng lưu ở MNDBT = khoảng cách tới tim + 13 m). Hình học = <see cref="DapDatModel"/>.
/// </summary>
public static class DdBanVe
{
    public const string LineCode = "T1";
    public const double LineEnd = 650, SectionHalfWidth = 135;
    private static readonly string[] Ten = ["", "MC-1", "MC-2", "MC-3", "MC-4", "MC-5"];

    public static IReadOnlyList<DdSheet> All() => [Tmb(), Mcd(), .. Enumerable.Range(1, 5).Select(Mcn)];

    private static DxfWriter New() => new DxfWriter()
        .Layer("LUOI", 8).Layer("DONG_MUC", 252).Layer("DONG_MUC_CHINH", 33).Layer("DIA_HINH", 33).Layer("NEN_DA", 30).Layer("DAP_DINH", 7).Layer("DAP_MAI", 3)
        .Layer("LOI_SET", 42).Layer("TANG_LOC", 51).Layer("LANG_TRU", 9).Layer("CONG", 1).Layer("TRAN", 6).Layer("MUC_NUOC", 5).Layer("SONG", 4).Layer("RANH_TIEU", 140)
        .Layer("MAT_CAT", 2).Layer("CHU", 7);

    private static string Lt(double ch) => $"K{(int)Math.Floor(ch / 1000)}+{ch % 1000:000}";
    private static string El(double z) => "+" + z.ToString("0.00", CultureInfo.GetCultureInfo("vi-VN"));

    /// <summary>Mặt đất mở rộng ra ngoài hai vai (dốc lên 12 %) để vẽ đường đồng mức.</summary>
    private static double G(double ch) => ch < 0 ? 45 - 0.12 * ch : ch > 650 ? 47 + 0.12 * (ch - 650) : DapDatModel.Ground(ch);
    private static double T(double ch, double off) => G(ch) - 0.01 * off;
    private static bool UnderDam(double ch, double off)
    {
        if (ch < 0 || ch > 600) return false;
        var (u, d) = DapDatModel.Toes(DapDatModel.Ground(ch)); return off > u && off < d;
    }

    // ============================================================================ TMB-01
    public static DdSheet Tmb()
    {
        var w = New();
        (double, double) P(double ch, double off) => DapDatModel.PlanXY(ch, off);
        // lưới tọa độ 100 m
        var corners = new[] { P(-120, -300), P(780, -300), P(-120, 380), P(780, 380) };
        double e0 = Math.Floor(corners.Min(c => c.Item1) / 100) * 100, e1 = Math.Ceiling(corners.Max(c => c.Item1) / 100) * 100;
        double n0 = Math.Floor(corners.Min(c => c.Item2) / 100) * 100, n1 = Math.Ceiling(corners.Max(c => c.Item2) / 100) * 100;
        for (var e = e0; e <= e1; e += 100) { w.Poly("LUOI", [(e, n0), (e, n1)]); w.Text("LUOI", e + 2, n0 + 4, 5, $"Y={e:0}"); }
        for (var n = n0; n <= n1; n += 100) { w.Poly("LUOI", [(e0, n), (e1, n)]); w.Text("LUOI", e0 + 4, n + 2, 5, $"X={n:0}"); }
        // đường đồng mức (ngoài chân đập)
        for (var lv = 14; lv <= 56; lv++)
        {
            var layer = lv % 5 == 0 ? "DONG_MUC_CHINH" : "DONG_MUC";
            foreach (var bank in new[] { -1, 1 })
            {
                var run = new List<(double, double)>();
                void Flush() { if (run.Count >= 2) w.Poly(layer, run); run = []; }
                for (var off = -280.0; off <= 360; off += 10)
                {
                    var target = lv + 0.01 * off;
                    double a = bank < 0 ? -250 : 300, b = bank < 0 ? 300 : 900;
                    var fa = G(a) - target; var fb = G(b) - target;
                    if (fa * fb > 0) { Flush(); continue; }
                    for (var i = 0; i < 50; i++) { var m = (a + b) / 2; var fm = G(m) - target; if (fa * fm <= 0) { b = m; } else { a = m; fa = fm; } }
                    var ch = (a + b) / 2;
                    if (UnderDam(ch, off) || (ch > 605 && ch < 655 && off > -10 && off < 175)) { Flush(); continue; }
                    run.Add(P(ch, off));
                }
                Flush();
                if (lv % 5 == 0)
                {
                    var off0 = bank < 0 ? -200.0 : 260; var tg = lv + 0.01 * off0; double a = bank < 0 ? -250 : 300, b = bank < 0 ? 300 : 900;
                    var fa = G(a) - tg;
                    if (fa * (G(b) - tg) <= 0)
                    {
                        for (var i = 0; i < 50; i++) { var m = (a + b) / 2; var fm = G(m) - tg; if (fa * fm <= 0) b = m; else { a = m; fa = fm; } }
                        var (x, y) = P((a + b) / 2, off0); w.Text("DONG_MUC_CHINH", x + 1, y + 1, 3, lv.ToString(CultureInfo.InvariantCulture));
                    }
                }
            }
        }
        // thân đập: mép đỉnh, cơ, chân mái, lõi
        List<(double, double)> Along(double off, double zf, double c0 = 0, double c1 = 600)
        {
            var r = new List<(double, double)>();
            for (var ch = c0; ch <= c1 + 1e-9; ch += 2.5) if (DapDatModel.Ground(ch) < zf) r.Add(P(ch, off));
            return r;
        }
        foreach (var off in new[] { -4.0, 4 }) w.Poly("DAP_DINH", Along(off, 45.01));
        foreach (var off in new[] { -43.0, -47, 39.75, 43.75, 73.75, 77.75, 90.75, 95.75 }) w.Poly("DAP_MAI", Along(off, DapDatModel.Surface(off)));
        var up = new List<(double, double)>(); var dn = new List<(double, double)>();
        for (var ch = 0.0; ch <= 600; ch += 2.5)
        {
            var zg = DapDatModel.Ground(ch); if (zg >= 45) continue;
            var (u, d) = DapDatModel.Toes(zg); up.Add(P(ch, u)); dn.Add(P(ch, d));
        }
        w.Poly("DAP_MAI", up); w.Poly("DAP_MAI", dn);
        var coreU = new List<(double, double)>(); var coreD = new List<(double, double)>();
        for (var ch = 0.0; ch <= 600; ch += 2.5) { var zg = DapDatModel.Ground(ch); if (zg >= 43.5) continue; coreU.Add(P(ch, -DapDatModel.CoreHalf(zg))); coreD.Add(P(ch, DapDatModel.CoreHalf(zg))); }
        w.Poly("LOI_SET", coreU); w.Poly("LOI_SET", coreD);
        // lăng trụ tiêu nước + rãnh tiêu chân đập
        w.Poly("RANH_TIEU", Enumerable.Range(0, 81).Select(i => 100 + 5.0 * i).Select(ch => P(ch, DapDatModel.Toes(DapDatModel.Ground(ch)).Down + 4)));
        // cống lấy nước K0+120 + tháp van + bể tiêu năng cửa ra
        w.Poly("CONG", [P(118.6, -122), P(118.6, 105)]); w.Poly("CONG", [P(121.4, -122), P(121.4, 105)]);
        w.Poly("CONG", [P(117, -128), P(123, -128), P(123, -122), P(117, -122)], true);
        w.Poly("CONG", [P(116, 105), P(124, 105), P(124, 118), P(116, 118)], true);
        // tràn xả lũ vai phải: ngưỡng, trụ pin, dốc nước, bể tiêu năng, kênh xả về sông
        w.Poly("TRAN", [P(615, -5), P(645, -5), P(645, 10), P(615, 10)], true);
        foreach (var c in new[] { 625.0, 635 }) w.Poly("TRAN", [P(c, -6), P(c, 10)]);
        w.Poly("TRAN", [P(615, 10), P(615, 130)]); w.Poly("TRAN", [P(645, 10), P(645, 130)]);
        w.Poly("TRAN", [P(612, 130), P(648, 130), P(648, 170), P(612, 170)], true);
        w.Poly("SONG", [P(624, 170), P(600, 205), P(520, 225), P(420, 230), P(330, 225)]);
        w.Poly("SONG", [P(636, 170), P(612, 210), P(525, 237), P(420, 242), P(335, 237)]);
        // sông hạ lưu + mặt nước hồ (đồng mức +42 phía thượng lưu)
        w.Poly("SONG", [P(288, DapDatModel.Toes(13).Down), P(286, 200), P(290, 320), P(300, 420)]);
        w.Poly("SONG", [P(312, DapDatModel.Toes(13).Down), P(314, 200), P(320, 320), P(330, 420)]);
        foreach (var bank in new[] { -1, 1 })
        {
            var r = new List<(double, double)>();
            for (var off = -280.0; off <= -40; off += 5)
            {
                var tg = DapDatModel.Mndbt + 0.01 * off; double a = bank < 0 ? 0 : 300, b = bank < 0 ? 300 : 600;
                var fa = DapDatModel.Ground(a) - tg; if (fa * (DapDatModel.Ground(b) - tg) > 0) continue;
                for (var i = 0; i < 50; i++) { var m = (a + b) / 2; var fm = DapDatModel.Ground(m) - tg; if (fa * fm <= 0) b = m; else { a = m; fa = fm; } }
                var ch = (a + b) / 2; if (!UnderDam(ch, off)) r.Add(P(ch, off));
            }
            w.Poly("MUC_NUOC", r);
        }
        // mốc lý trình trên tim đập + chữ
        for (var ch = 0.0; ch <= 600; ch += 100) { w.Poly("CHU", [P(ch, -6), P(ch, 6)]); var (x, y) = P(ch, -14); w.Text("CHU", x, y, 4, Lt(ch)); }
        void Say(double ch, double off, double h, string s) { var (x, y) = P(ch, off); w.Text("CHU", x, y, h, s); }
        Say(250, -180, 8, "HỒ CHỨA – MNDBT +42,00"); Say(230, 260, 8, "HẠ LƯU"); Say(330, -9, 4, "TIM ĐẬP T1 – ĐỈNH +45,00");
        Say(100, -140, 4, "THÁP VAN"); Say(126, 60, 4, "CỐNG LẤY NƯỚC 2,0×2,0 m"); Say(652, 20, 5, "TRÀN XẢ LŨ – NGƯỠNG +42,00 (3 × 10 m)");
        Say(-60, 300, 6, "TỔNG MẶT BẰNG BỐ TRÍ THIẾT BỊ QUAN TRẮC – HỒ CHỨA GIẢ LẬP (CÔNG TRÌNH GIẢ ĐỊNH)");
        Say(-60, 318, 4, "Hệ tọa độ VN-2000, kinh tuyến trục 107°45′, múi 3° · Hệ độ cao Hòn Dấu (giả định) · Tỷ lệ 1/1000");
        return new("TMB-01", "Tổng mặt bằng bố trí thiết bị quan trắc", "TMB", "TMB-01.dxf", w.ToString(), DapDatModel.CrsId, null, null, 1000, null, null, 1,
            new Dictionary<string, double[]>());
    }

    // ============================================================================ MCD-T1 – mặt cắt dọc theo tim đập
    public static DdSheet Mcd()
    {
        var w = New();
        for (var z = 5; z <= 50; z += 5) { w.Poly("LUOI", [(-20, z), (670, z)]); w.Text("LUOI", -45, z - 1, 2.5, El(z)); }
        for (var ch = 0; ch <= 650; ch += 50) { w.Poly("LUOI", [(ch, 3), (ch, 5)]); w.Text("LUOI", ch - 8, 0, 2.5, $"{ch / 1000}+{ch % 1000:000}"); }
        var xs = Enumerable.Range(0, 131).Select(i => i * 5.0).ToList();
        w.Poly("DIA_HINH", xs.Select(c => (c, DapDatModel.Ground(c))));
        w.Poly("NEN_DA", xs.Select(c => (c, DapDatModel.Rock(c) - 0.01)));
        w.Text("DIA_HINH", 150, DapDatModel.Ground(150) - 4, 2.5, "Mặt đất tự nhiên"); w.Text("NEN_DA", 280, DapDatModel.Rock(280) - 4, 2.5, "Mặt đá phong hóa");
        w.Poly("DAP_DINH", [(0, 45), (600, 45)]); w.Poly("DAP_DINH", [(0, 46), (600, 46)]);
        var core = xs.Where(c => c <= 600 && DapDatModel.Ground(c) < DapDatModel.CoreTop).ToList();
        w.Poly("LOI_SET", core.Select(c => (c, DapDatModel.CoreTop)));
        w.Poly("LOI_SET", core.Select(c => (c, DapDatModel.Rock(c) - 1)));
        w.Text("LOI_SET", 330, 40, 2.5, "Lõi sét – đỉnh +43,50; chân khay cắm vào đá");
        w.Poly("CONG", [(118.6, 27), (121.4, 27), (121.4, 29.8), (118.6, 29.8)], true); w.Text("CONG", 112, 24, 2.5, "Cống K0+120");
        w.Poly("TRAN", [(615, 38), (645, 38), (645, 42), (615, 42)], true);
        foreach (var c in new[] { 615.0, 625, 635, 645 }) w.Poly("TRAN", [(c, 42), (c, 46.5)]);
        w.Poly("TRAN", [(615, 46.5), (645, 46.5)]); w.Text("TRAN", 612, 48, 2.5, "Tràn – ngưỡng +42,00");
        var wet = xs.Where(c => c <= 615 && DapDatModel.Ground(c) < DapDatModel.Mndbt).ToList();
        w.Poly("MUC_NUOC", [(wet.First(), DapDatModel.Mndbt), (wet.Last(), DapDatModel.Mndbt)]); w.Text("MUC_NUOC", 60, 42.6, 2.5, "MNDBT +42,00 (phía sau)");
        var low = xs.Where(c => c <= 600 && DapDatModel.Ground(c) < DapDatModel.Mnc).ToList();
        w.Poly("MUC_NUOC", [(low.First(), DapDatModel.Mnc), (low.Last(), DapDatModel.Mnc)]); w.Text("MUC_NUOC", low.First() + 4, 28.6, 2.5, "MNC +28,00");
        for (var n = 1; n <= 5; n++)
        {
            var c = DapDatModel.SectionChainage[n];
            w.Poly("MAT_CAT", [(c, DapDatModel.Rock(c) - 2), (c, 49)]); w.Text("MAT_CAT", c + 1.5, 49.5, 3, Ten[n]);
        }
        w.Text("CHU", 0, -8, 4, "MẶT CẮT DỌC THEO TIM ĐẬP (TUYẾN T1) – TỶ LỆ NGANG 1/2000, ĐỨNG 1/500 – CÔNG TRÌNH GIẢ ĐỊNH");
        var pl = DapDatModel.Places.Where(kv => kv.Value.OnMcd).ToDictionary(kv => kv.Key, kv => new[] { kv.Value.Ch, kv.Value.Z });
        return new("MCD-T1", "Mặt cắt dọc theo tim đập", "MCD", "MCD-T1.dxf", w.ToString(), null, null, null, 2000, 500, 0, 2, pl);
    }

    // ============================================================================ MC-1…MC-5 – mặt cắt ngang
    /// <summary>Đa giác thân đập (khoảng cách tới tim, cao độ) trên mặt đất zg.</summary>
    public static List<(double X, double Z)> DamOutline(double zg)
    {
        var (u, d) = DapDatModel.Toes(zg);
        var r = new List<(double, double)> { (u, zg) };
        foreach (var o in new[] { -47.0, -43, -4, 4, 39.75, 43.75, 73.75, 77.75, 90.75, 95.75 })
            if (o > u && o < d && DapDatModel.Surface(o) > zg) r.Add((o, DapDatModel.Surface(o)));
        r.Add((d, zg));
        return r;
    }

    public static DdSheet Mcn(int n)
    {
        var w = New();
        var ch = DapDatModel.SectionChainage[n]; var zg = DapDatModel.Ground(ch); var rock = DapDatModel.Rock(ch);
        const double s = DapDatModel.McnShift;
        double X(double off) => off + s;
        double x0 = -140, x1 = n == 3 ? 190 : n == 1 ? 130 : 120;
        var zTop = 50.0; var zBot = Math.Floor((Math.Min(rock, zg) - 6) / 5) * 5;
        for (var z = zBot; z <= zTop; z += 5) { w.Poly("LUOI", [(X(x0), z), (X(x1), z)]); w.Text("LUOI", X(x0) - 12, z - 0.6, 1.5, El(z)); }
        for (var x = Math.Ceiling(X(x0) / 20) * 20; x <= X(x1); x += 20) { w.Poly("LUOI", [(x, zBot), (x, zBot + 1)]); w.Text("LUOI", x - 2, zBot - 2.5, 1.5, x.ToString("0", CultureInfo.InvariantCulture)); }
        // mặt đất + lòng sông (MC-3) + mặt đá
        var ground = new List<(double, double)> { (X(x0), zg) };
        if (n == 3) ground.AddRange([(X(135), zg), (X(142), zg - 2.5), (X(158), zg - 2.5), (X(165), zg)]);
        ground.Add((X(x1), zg));
        w.Poly("DIA_HINH", ground);
        if (rock < zg - 0.05) w.Poly("NEN_DA", [(X(x0), rock), (X(x1), rock)]);
        w.Text("DIA_HINH", X(x0) + 2, zg + 0.5, 1.5, $"Mặt đất {El(zg)}");
        if (rock < zg - 0.05) w.Text("NEN_DA", X(x0) + 2, rock - 2, 1.5, $"Mặt đá {El(rock)} (bồi tích dày {zg - rock:0.0} m)");
        // thân đập, lõi, chân khay, tầng lọc, lăng trụ, tường chắn sóng
        w.Poly("DAP_MAI", DamOutline(zg).Select(p => (X(p.X), p.Z)), true);
        w.Poly("LOI_SET", [(X(-DapDatModel.CoreHalf(zg)), zg), (X(-2), DapDatModel.CoreTop), (X(2), DapDatModel.CoreTop), (X(DapDatModel.CoreHalf(zg)), zg)]);
        if (rock < zg - 0.05)
        {
            var hw = DapDatModel.CoreHalf(zg) * 0.6;
            w.Poly("LOI_SET", [(X(-hw), zg), (X(-hw + (zg - rock + 1)), rock - 1), (X(hw - (zg - rock + 1)), rock - 1), (X(hw), zg)]);
        }
        w.Poly("TANG_LOC", [(X(DapDatModel.CoreHalf(zg) + 3), zg), (X(5), DapDatModel.CoreTop - 1)]);
        if (zg < 18) w.Poly("LANG_TRU", [(X(90.75), 18), (X(90.75 - (18 - zg)), zg)]);
        w.Poly("DAP_DINH", [(X(-4.5), 45), (X(-4.5), 46), (X(-3.8), 46), (X(-3.8), 45)], true);
        w.Text("DAP_DINH", X(-4), 47, 1.8, "Đỉnh đập +45,00");
        if (zg < 32) { w.Text("DAP_MAI", X(-47), 33, 1.5, "Cơ +32,00"); w.Text("DAP_MAI", X(40), 33, 1.5, "Cơ +32,00"); }
        if (zg < 22) w.Text("DAP_MAI", X(74), 23, 1.5, "Cơ +22,00");
        w.Text("LOI_SET", X(-3), 39, 1.5, "Lõi sét");
        w.Text("DAP_MAI", X(-30), 36, 1.5, "1:3,0"); w.Text("DAP_MAI", X(18), 38, 1.5, "1:2,75");
        // mực nước
        var xw = -4 - 3 * (DapDatModel.Crest - DapDatModel.Mndbt);
        w.Poly("MUC_NUOC", [(X(x0), DapDatModel.Mndbt), (X(xw), DapDatModel.Mndbt)]); w.Text("MUC_NUOC", X(x0) + 2, DapDatModel.Mndbt + 0.5, 1.5, "MNDBT +42,00");
        if (zg < DapDatModel.Mnc) w.Text("MUC_NUOC", X(x0) + 2, DapDatModel.Mnc + 0.5, 1.5, "MNC +28,00");
        if (n == 3) { w.Poly("SONG", [(X(140), 13.5), (X(160), 13.5)]); w.Text("SONG", X(140), 14.2, 1.5, "Sông hạ lưu"); }
        // cống lấy nước dọc theo mặt cắt MC-1
        if (n == 1)
        {
            w.Poly("CONG", [(X(-122), 27), (X(105), 27), (X(105), 29.8), (X(-122), 29.8)], true);
            w.Poly("CONG", [(X(-122), 27.4), (X(105), 27.4)]); w.Poly("CONG", [(X(-122), 29.4), (X(105), 29.4)]);
            foreach (var j in new[] { -10.0, 10, -30, 30, -50, 50 }) w.Poly("CONG", [(X(j), 27), (X(j), 29.8)]);
            w.Poly("CONG", [(X(-128), 27), (X(-122), 27), (X(-122), 46.5), (X(-128), 46.5)], true); w.Text("CONG", X(-138), 47.2, 1.5, "Tháp van");
            w.Poly("CONG", [(X(105), 25), (X(118), 25), (X(118), 28.5)]); w.Text("CONG", X(30), 26, 1.5, "Cống hộp BTCT 2,0×2,0 m – đáy +27,00");
        }
        w.Text("CHU", X(x0), zBot - 6, 2.5, $"MẶT CẮT NGANG {Ten[n]} – {Lt(ch)} · tỷ lệ ngang 1/500, đứng 1/250 · x = khoảng cách từ mép nước thượng lưu ở MNDBT (m) – CÔNG TRÌNH GIẢ ĐỊNH");
        var pl = DapDatModel.Places.Where(kv => kv.Value.Section == n).ToDictionary(kv => kv.Key, kv => new[] { Math.Round(X(kv.Value.Off), 3), kv.Value.Z });
        return new(Ten[n], $"Mặt cắt ngang {Ten[n]} {Lt(ch)}", "MCN", $"{Ten[n]}.dxf", w.ToString(), null, $"0+{ch:000}", "RIGHT", 500, 250, null, 2 + n, pl);
    }
}
