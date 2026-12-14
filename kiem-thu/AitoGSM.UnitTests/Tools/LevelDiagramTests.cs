using System.Diagnostics;
using AitoMonitoring.Domain.Tools;
using AitoMonitoring.Infrastructure.BaoCao;
using Xunit.Abstractions;

namespace AitoMonitoring.UnitTests.Tools;

/// <summary>Nghiệm thu sơ đồ lưới độ cao (SRS sdl.md R01, mục 6: T01–T15) – đối soát theo tập id mốc/cạnh, nhãn và chiều, không chỉ đếm.</summary>
public sealed class LevelDiagramTests(ITestOutputHelper log)
{
    private static readonly PdfTextMeasure Tm = new();
    private static LdEdge E(string id, string f, string t, double? st = null, double? l = null) => new(id, f, t, null, l, st);
    private static LdResult Build(List<LdPoint> p, List<LdEdge> e, LdOptions? o = null) => LevelDiagram.Build(p, e, o ?? new LdOptions(), Tm);

    /// <summary>Điều kiện cứng chung: đủ đối tượng theo id, đầu/cuối/chiều đúng, mỗi đoạn ≥ 1 mũi tên theo tiếp tuyến, trong vùng in, chữ không chồng nhau.</summary>
    private static void Hard(LdResult r, List<LdEdge> src)
    {
        Assert.True(r.Ok, string.Join(" / ", r.Errors) + " " + r.PaperReason);
        Assert.Equal(src.Select(x => x.Id).OrderBy(x => x), r.Edges.Select(x => x.Id).OrderBy(x => x));
        var pos = r.Nodes.ToDictionary(n => n.Id);
        foreach (var e in r.Edges)
        {
            var s = src.Single(x => x.Id == e.Id);
            Assert.Equal((s.From, s.To), (e.From, e.To));
            Assert.NotEmpty(e.Arrows);
            if (e.SelfLoop) continue;
            // P0 ở biên mốc đầu, P3 ở biên mốc cuối
            var a = pos[e.From]; var b = pos[e.To];
            Assert.InRange(Math.Sqrt((e.P[0] - a.X) * (e.P[0] - a.X) + (e.P[1] - a.Y) * (e.P[1] - a.Y)), a.R - 1e-6, a.R + 1e-6);
            Assert.InRange(Math.Sqrt((e.P[6] - b.X) * (e.P[6] - b.X) + (e.P[7] - b.Y) * (e.P[7] - b.Y)), b.R - 1e-6, b.R + 1e-6);
            // mũi tên cùng chiều from → to: tiến dọc cung
            foreach (var ar in e.Arrows)
            {
                var t = FindT(e.P, ar.X, ar.Y);
                var (dx, dy) = (LevelDiagram.Bez(e.P, Math.Min(1, t + 0.02)).X - LevelDiagram.Bez(e.P, Math.Max(0, t - 0.02)).X, LevelDiagram.Bez(e.P, Math.Min(1, t + 0.02)).Y - LevelDiagram.Bez(e.P, Math.Max(0, t - 0.02)).Y);
                var th = ar.AngleDeg * Math.PI / 180;
                Assert.True(dx * Math.Cos(th) + dy * Math.Sin(th) > 0, $"mũi tên {e.Id} ngược chiều");
            }
        }
        var texts = r.Nodes.Select(n => (T: n.Name, n.Id)).Concat(r.Edges.Select(e => (T: e.Label, e.Id))).ToList();
        foreach (var (t, _) in texts)
        {
            Assert.InRange(t.X, r.Area.X - 0.01, r.Area.X + r.Area.W);
            Assert.InRange(t.Y + t.H, r.Area.Y, r.Area.Y + r.Area.H + 0.01);
            Assert.True(t.Pt >= 8, "cỡ chữ dưới tối thiểu");
        }
        for (var i = 0; i < texts.Count; i++)
            for (var j = i + 1; j < texts.Count; j++)
            {
                var (p, q) = (texts[i].T, texts[j].T);
                var overlap = p.X < q.X + q.W && q.X < p.X + p.W && p.Y < q.Y + q.H && q.Y < p.Y + p.H;
                Assert.False(overlap, $"chồng chữ: {p.Text} / {q.Text}");
            }
    }

    private static double FindT(double[] P, double x, double y)
    {
        double best = 0, bd = double.MaxValue;
        for (var i = 0; i <= 400; i++) { var (bx, by) = LevelDiagram.Bez(P, i / 400.0); var d = (bx - x) * (bx - x) + (by - y) * (by - y); if (d < bd) { bd = d; best = i / 400.0; } }
        return best;
    }

    [Fact]
    public void T01_TuyenNoiGoc_DungChuoiHaiGocChieuNhan()
    {
        var es = new List<LdEdge> { E("1", "A", "M1", 2), E("2", "M1", "M2", 3), E("3", "M2", "B", 4) };
        var r = Build([new("A", "A", true, 5), new("B", "B", true, 6)], es);
        Hard(r, es);
        Assert.Equal("A4", r.Paper);
        Assert.Equal(2, r.Nodes.Count(n => n.Fixed));
        Assert.Equal(["(2)", "(3)", "(4)"], r.Edges.OrderBy(e => e.Id).Select(e => e.Label.Text));
        Assert.Contains(r.Analysis.ComponentKinds, k => k.StartsWith("tuyến nối gốc"));
        Assert.Contains("không theo tỷ lệ", r.Subtitle);
    }

    [Fact]
    public void T02_VongDon_DangOvan_KhongNhanDoiMoc()
    {
        var es = new List<LdEdge> { E("1", "A", "1", 2), E("2", "1", "2", 3), E("3", "2", "3", 4), E("4", "3", "A", 4) };
        var r = Build([new("A", "A", true, 5)], es);
        Hard(r, es);
        Assert.Equal(4, r.Nodes.Count);
        Assert.Equal("oval", r.Layout);
        Assert.Equal(1, r.Analysis.Cycles);
    }

    [Fact]
    public void T03_MauSoDo_4Moc5Doan2VongDocLap_KhongGiaoCat()
    {
        var es = new List<LdEdge> { E("h1", "A", "1", 2), E("h2", "1", "2", 15), E("h3", "1", "3", 3), E("h4", "A", "3", 4), E("h5", "3", "2", 5) };
        var r = Build([new("A", "A", true, 10.523)], es);
        Hard(r, es);
        Assert.Equal((4, 5, 2), (r.Analysis.Points, r.Analysis.Edges, r.Analysis.Cycles));
        Assert.True(r.Nodes.Single(n => n.Id == "A").Fixed);
        Assert.Equal(0, r.Analysis.Crossings);
    }

    [Fact]
    public void T04_LuoiNut_VaNhomRoi_MotTo_KhongTuNoi()
    {
        var es = new List<LdEdge> { E("1", "A", "C", 2), E("2", "B", "C", 2), E("3", "C", "D", 2), E("4", "D", "E", 2), E("5", "D", "F", 2), E("9", "P1", "P2", 3) };
        var r = Build([new("A", "A", true, 1), new("B", "B", true, 2), new("X", "X", false)], es);
        Hard(r, es);
        Assert.Equal(3, r.Analysis.Components);
        Assert.Contains(r.Warnings, w => w.Contains("nhóm rời"));
        Assert.Contains(r.Warnings, w => w.Contains("chưa có mốc gốc"));
        Assert.Equal(6, r.Edges.Count); // không thêm cạnh nối nhóm
    }

    private static (List<LdPoint>, List<LdEdge>) Grid(int rows, int cols)
    {
        var es = new List<LdEdge>(); var k = 0;
        string N(int i, int j) => $"N{i * cols + j}";
        for (var i = 0; i < rows; i++) for (var j = 0; j < cols; j++)
        {
            if (j < cols - 1) es.Add(E($"e{++k}", N(i, j), N(i, j + 1), 2 + k % 7));
            if (i < rows - 1 && j % 3 == 0) es.Add(E($"e{++k}", N(i, j), N(i + 1, j), 3));
        }
        return ([new("N0", "N0", true, 10)], es);
    }

    [Fact]
    public void T05_MatDoVuotA4_TangKho_GiuCoChu_MotTrangPdf()
    {
        var (p, es) = Grid(10, 10);
        var r = Build(p, es);
        Hard(r, es);
        Assert.NotEqual("A4", r.Paper);
        Assert.Contains("A4", r.PaperReason);
        Assert.All(r.Nodes, n => Assert.Equal(LevelDiagram.NamePt, n.Name.Pt));
        var pdf = LevelDiagramRenderer.Pdf(r, DateTimeOffset.UnixEpoch);
        var txt = System.Text.Encoding.Latin1.GetString(pdf);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(txt, @"/Type\s*/Page[^s]"));
    }

    [Fact]
    public void T06_KhoaA4QuaChat_BaoCanTangKho_KhongEpChu()
    {
        var (p, es) = Grid(10, 10);
        var r = Build(p, es, new LdOptions(Paper: "A4"));
        Assert.False(r.Ok);
        Assert.Equal("A4", r.Paper);
        Assert.Contains(r.Errors, x => x.Contains("tăng khổ"));
        Assert.All(r.Nodes, n => Assert.Equal(LevelDiagram.NamePt, n.Name.Pt));
    }

    [Fact]
    public void T07_NhanTheoTramMetKm()
    {
        Assert.Equal("(2)", LevelDiagram.EdgeLabel(E("1", "A", "B", 2), "stations", 3));
        Assert.Equal("(15)", LevelDiagram.EdgeLabel(E("1", "A", "B", 15), "stations", 3));
        Assert.Equal("(125,5)", LevelDiagram.EdgeLabel(E("1", "A", "B", null, 125.5), "m", 1));
        Assert.Equal("(0,850)", LevelDiagram.EdgeLabel(E("1", "A", "B", null, 850), "km", 3));
        var es = new List<LdEdge> { E("1", "A", "M", null, 850), E("2", "M", "B", null, 125.5) };
        var r = Build([new("A", "A", true, 1), new("B", "B", true, 2)], es, new LdOptions("km", 3));
        Hard(r, es);
        Assert.Contains("chiều dài đo, đơn vị km", r.Note);
    }

    [Fact]
    public void T08_NhanTrung_TenDai_ThieuDuLieu()
    {
        var es = new List<LdEdge> { E("1", "MỐC-ĐẦU-TUYẾN-SỐ-0001", "M2", 2), E("2", "M2", "M3", 2), E("3", "M3", "B", null), E("4", "B", "MỐC-ĐẦU-TUYẾN-SỐ-0001", -1) };
        var r = Build([new("B", "B", true, 1)], es);
        Hard(r, es);
        Assert.Equal("(—)", r.Edges.Single(e => e.Id == "3").Label.Text);
        Assert.Equal("(—)", r.Edges.Single(e => e.Id == "4").Label.Text);
        Assert.Equal(2, r.Edges.Count(e => e.Label.Text == "(2)"));
        Assert.Equal("MỐC-ĐẦU-TUYẾN-SỐ-0001", r.Nodes.Single(n => n.Id == "MỐC-ĐẦU-TUYẾN-SỐ-0001").Name.Text); // không cắt tên
    }

    [Fact]
    public void T09_CanhSongSongNguocChieu_CungRieng_MuiTenDung()
    {
        var es = new List<LdEdge> { E("1", "A", "B", 2), E("2", "B", "A", 2), E("3", "B", "C", 4), E("4", "C", "A", 3) };
        var r = Build([new("A", "A", true, 5)], es);
        Hard(r, es);
        var e1 = r.Edges.Single(e => e.Id == "1"); var e2 = r.Edges.Single(e => e.Id == "2");
        var m1 = LevelDiagram.Bez(e1.P, 0.5); var m2 = LevelDiagram.Bez(e2.P, 0.5);
        Assert.True(Math.Sqrt((m1.X - m2.X) * (m1.X - m2.X) + (m1.Y - m2.Y) * (m1.Y - m2.Y)) > 3, "hai cung song song phải tách làn");
    }

    [Fact]
    public void T10_LuoiKhongPhang_GiaoKhongThanhMoc()
    {
        // K5 (không phẳng): phải có giao cắt, không sinh mốc mới
        var names = new[] { "A", "B", "C", "D", "E" }; var es = new List<LdEdge>(); var k = 0;
        for (var i = 0; i < 5; i++) for (var j = i + 1; j < 5; j++) es.Add(E($"k{++k}", names[i], names[j], 2));
        var r = Build([new("A", "A", true, 1)], es);
        Hard(r, es);
        Assert.Equal(5, r.Nodes.Count);
        Assert.True(r.Analysis.Crossings >= 1);
    }

    [Fact]
    public void T11_KeoKhoa_DungLai_NguonBatBien()
    {
        var es = new List<LdEdge> { E("h1", "A", "1", 2), E("h2", "1", "2", 15), E("h3", "1", "3", 3), E("h4", "A", "3", 4), E("h5", "3", "2", 5) };
        var src = es.Select(x => x with { }).ToList();
        var r0 = Build([new("A", "A", true, 10.523)], es);
        var moved = r0.Nodes.Select(n => new LdPin(n.Id, n.X + (n.Id == "2" ? 12 : 0), n.Y)).ToList();
        var r1 = Build([new("A", "A", true, 10.523)], es, new LdOptions(Paper: r0.Paper, Pins: moved));
        Hard(r1, es);
        Assert.Equal(src, es);                                    // số liệu nguồn không đổi
        var n2 = r1.Nodes.Single(n => n.Id == "2");
        Assert.Equal(moved.Single(p => p.Id == "2").X, n2.X, 6);  // vị trí kéo được giữ
        Assert.True(n2.Pinned);
        Assert.Equal(r0.SourceHash, r1.SourceHash);
    }

    [Fact]
    public void T12_XuatPdfSvg_DungKho_MotTrang_TiengViet_VecTo()
    {
        var es = new List<LdEdge> { E("1", "Mốc Đầu", "Điểm Ấp", 2), E("2", "Điểm Ấp", "Bờ Đê", 3) };
        var r = Build([new("Mốc Đầu", "Mốc Đầu", true, 5)], es, new LdOptions(Title: "SƠ ĐỒ LƯỚI THỬ – ĐỘ CAO HẠNG III"));
        Hard(r, es);
        var pdf = LevelDiagramRenderer.Pdf(r, DateTimeOffset.UnixEpoch);
        var txt = System.Text.Encoding.Latin1.GetString(pdf);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(txt, @"/Type\s*/Page[^s]"));
        Assert.Contains("/FontFile2", txt);                       // phông nhúng
        Assert.DoesNotContain("/Subtype /Image", txt);            // không biến hình thành ảnh
        Assert.Matches(@"/MediaBox\s*\[\s*0\s+0\s+595\.27\d*\s+841\.8\d*", txt); // A4 dọc: 210 × 297 mm = 595,28 × 841,89 pt
        var svg = System.Text.Encoding.UTF8.GetString(LevelDiagramRenderer.Svg(r));
        Assert.Contains("Điểm Ấp", svg);
        Assert.Contains("width=\"210mm\"", svg);
    }

    [Fact]
    public void T13_GioiHanKhoTuyChinh_KhongTreo()
    {
        // tuyến 6 000 mốc với khổ tùy chỉnh tối đa 1 bước: phải trả kết quả (không đạt) có lý do + đề xuất, trong thời gian hữu hạn
        var es = new List<LdEdge>(); var prev = "G1";
        for (var i = 1; i <= 6000; i++) { es.Add(E($"e{i}", prev, $"P{i}", 2)); prev = $"P{i}"; }
        var sw = Stopwatch.StartNew();
        var r = Build([new("G1", "G1", true, 1)], es, new LdOptions(MaxSteps: 1));
        log.WriteLine($"{r.Paper} ok={r.Ok} {sw.ElapsedMilliseconds} ms – {r.PaperReason}");
        Assert.False(r.Ok);
        Assert.NotEmpty(r.Errors);
        Assert.True(sw.Elapsed.TotalSeconds < 60);
        using var cts = new CancellationTokenSource(); cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => LevelDiagram.Build([new("G1", "G1", true, 1)], es, new LdOptions(), Tm, cts.Token));
    }

    [Fact]
    public void T14_LapCungNguon_BoCucOnDinh()
    {
        var (p, es) = Grid(6, 6);
        var a = Build(p, es); var b = Build(p, es);
        Assert.Equal(a.Paper, b.Paper);
        Assert.Equal(a.Nodes.Select(n => (n.Id, n.X, n.Y, n.Name.X, n.Name.Y)), b.Nodes.Select(n => (n.Id, n.X, n.Y, n.Name.X, n.Name.Y)));
        Assert.Equal(a.Edges.Select(e => (e.Label.X, e.Label.Y)), b.Edges.Select(e => (e.Label.X, e.Label.Y)));
    }

    [Fact]
    public void T15_GiuToaDo_MotPhepDongDang()
    {
        var pts = new List<LdPoint> { new("A", "A", true, 1, 1000, 500), new("B", "B", false, null, 1000, 900), new("C", "C", false, null, 1300, 700), new("D", "D", false, null, 800, 700) };
        var es = new List<LdEdge> { E("1", "A", "B", 2), E("2", "B", "C", 2), E("3", "C", "A", 2), E("4", "A", "D", 2), E("5", "D", "B", 2) };
        var r = Build(pts, es, new LdOptions(UseCoordinates: true));
        Hard(r, es);
        Assert.Equal("xy", r.Layout);
        // tỷ số khoảng cách giữ nguyên (đồng dạng): |AB| / |AC| trang = thực
        var n = r.Nodes.ToDictionary(x => x.Id);
        double D(string a, string b) => Math.Sqrt((n[a].X - n[b].X) * (n[a].X - n[b].X) + (n[a].Y - n[b].Y) * (n[a].Y - n[b].Y));
        double Dr(LdPoint a, LdPoint b) => Math.Sqrt((a.X!.Value - b.X!.Value) * (a.X!.Value - b.X!.Value) + (a.Y!.Value - b.Y!.Value) * (a.Y!.Value - b.Y!.Value));
        Assert.Equal(Dr(pts[0], pts[1]) / Dr(pts[0], pts[2]), D("A", "B") / D("A", "C"), 6);
        Assert.Equal(Dr(pts[2], pts[3]) / Dr(pts[0], pts[1]), D("C", "D") / D("A", "B"), 6);
        Assert.True(n["C"].Y < n["A"].Y);                           // X bắc lớn hơn → nằm trên trang
    }

    [Fact]
    public void LoiQuanHe_TraTheoDong_DoanTuKhep_CanhBao()
    {
        var ex = Assert.Throws<ToolException>(() => Build([new("A", "A", true, 1), new("A", "A2", false)], [E("1", "A", "B", 2)]));
        Assert.Contains("trùng mã A", ex.Message);
        var r = Build([new("A", "A", true, 1)], [E("1", "A", "B", 2), E("2", "B", "B", 2), E("3", "B", "A", 2)]);
        Assert.Contains(r.Warnings, w => w.Contains("cùng là B"));
        Assert.Equal(3, r.Edges.Count);                             // không tự xóa
    }

    [Theory]
    [InlineData(10, 10)]   // 100 mốc ≈ 130 đoạn
    [InlineData(20, 25)]   // 500 mốc ≈ 640 đoạn
    public void HieuNang_LuoiOVuong_100va500Moc(int rows, int cols)
    {
        var (p, es) = Grid(rows, cols);
        var sw = Stopwatch.StartNew();
        var r = Build(p, es);
        log.WriteLine($"{rows * cols} mốc / {es.Count} đoạn: {sw.ElapsedMilliseconds} ms, {r.Paper}, ok={r.Ok}, giao {r.Analysis.Crossings}, bố trí {r.Layout}, {Environment.ProcessorCount} luồng, {System.Runtime.InteropServices.RuntimeInformation.OSDescription}");
        Assert.True(r.Ok, r.PaperReason);
        Assert.True(sw.Elapsed.TotalSeconds < 30);
    }

    [Theory]
    [InlineData(100, 150)]
    [InlineData(500, 750)]
    public void HieuNang_TuyenNoiTatNgauNhien_CoKetQuaHuuHan(int n, int m)
    {
        // đồ thị khó (nối tắt ngẫu nhiên, không phẳng): phải trả kết quả hoặc báo không đạt có lý do – không treo, không lỗi
        var es = new List<LdEdge>(); var rnd = new Random(1);
        for (var i = 1; i < n; i++) es.Add(E($"a{i}", $"P{i - 1}", $"P{i}", 1 + i % 9));
        for (var k = es.Count; k < m; k++) { var a = rnd.Next(n); var b = Math.Min(n - 1, a + 2 + rnd.Next(6)); if (b != a) es.Add(E($"b{k}", $"P{a}", $"P{b}", 2)); }
        var sw = Stopwatch.StartNew();
        var r = Build([new("P0", "P0", true, 1)], es);
        log.WriteLine($"{n} mốc / {es.Count} đoạn: {sw.ElapsedMilliseconds} ms, {r.Paper}, ok={r.Ok}, giao {r.Analysis.Crossings}, bố trí {r.Layout} – {r.PaperReason}");
        Assert.True(r.Ok || r.Errors.Count > 0);
        Assert.True(sw.Elapsed.TotalSeconds < 60);
    }
}
