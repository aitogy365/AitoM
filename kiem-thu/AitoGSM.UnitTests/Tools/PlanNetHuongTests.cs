using AitoGSM.Domain.Tools;

namespace AitoGSM.UnitTests.Tools;

/// <summary>
/// TL-19 – trị đo HƯỚNG với một ẩn định hướng cho mỗi vòng đo (trạm, vòng). Góc suy từ cùng một vòng hướng tương quan (ρ ≈ −0,5) nên không được
/// coi là độc lập; mô hình chuẩn Gauss–Markov: r_ij = α_ij − z_k. Mã C# khử ẩn định hướng (Schreiber) – số tham chiếu tính ĐỘC LẬP bằng numpy với
/// ẩn định hướng TƯỜNG MINH (kiem-thu/AitoGSM.UnitTests/Tools/ThamChieu/tl19_huong_do.py): lưới 5 mốc, A, B cố định, 6 vòng hướng (trạm E có 2 vòng),
/// σ hướng 1,5″, cạnh 2 mm + 2 ppm, nhiễu seed 19.
/// </summary>
public sealed class PlanNetHuongTests
{
    private static readonly PnPoint[] Fixed = [new("A", 1000, 1000), new("B", 1150, 1900)];
    private static readonly PnDirection[] Dirs = [new("A", "B", 289.201725529, Set: "1"), new("A", "E", 240.669190019, Set: "1"), new("A", "D", 178.918494672, Set: "1"), new("B", "A", 148.741428612, Set: "1"), new("B", "E", 179.242113318, Set: "1"), new("B", "C", 216.596618665, Set: "1"), new("C", "B", 36.193130292, Set: "1"), new("C", "E", 99.805513105, Set: "1"), new("C", "D", 151.460477991, Set: "1"), new("D", "C", 296.170202158, Set: "1"), new("D", "E", 327.286637512, Set: "1"), new("D", "A", 2.766115983, Set: "1"), new("E", "A", 56.138626451, Set: "1"), new("E", "B", 315.171297941, Set: "1"), new("E", "C", 236.139168129, Set: "1"), new("E", "D", 138.908492614, Set: "1"), new("E", "A", 179.733699347, Set: "2"), new("E", "C", 359.733299472, Set: "2")];
    private static readonly PnDist[] Dist = [new("A", "B", 912.41295), new("B", "C", 763.21625), new("C", "D", 905.53259), new("D", "A", 806.22277), new("A", "E", 471.69373), new("B", "E", 696.41842), new("C", "E", 471.70086), new("D", "E", 715.88664)];
    // numpy: thứ tự trị đo = 18 hướng rồi 8 cạnh
    private static readonly double[] V = [-0.957897, -0.326494, 1.284391, 1.958447, -1.886431, -0.072016, -0.361922, 1.214955, -0.853033, 1.436359, -1.579818, 0.143459, 1.350517, -1.150351, -1.294359, 1.094193, -0.372357, 0.372357, 1.429545, 2.322914, 1.794964, -1.275187, 2.540949, 2.053540, -0.577717, 0.441487];
    private static readonly double[] R = [0.541959, 0.566032, 0.487789, 0.585536, 0.609390, 0.560333, 0.510108, 0.565900, 0.507269, 0.577158, 0.613309, 0.574810, 0.564364, 0.547260, 0.532475, 0.490224, 0.344087, 0.344087, 1.000000, 0.433908, 0.484176, 0.439604, 0.461952, 0.697084, 0.403867, 0.557318];
    private static readonly double[] W = [-0.86745, -0.28931, 1.22600, 1.70625, -1.61102, -0.06414, -0.33783, 1.07671, -0.79846, 1.26045, -1.34486, 0.12615, 1.19848, -1.03667, -1.18253, 1.04185, -0.42319, 0.42319, 0.37375, 1.00000, 0.67687, -0.53240, 1.27014, 0.72493, -0.30885, 0.17232];

    private static PnOptions Opt => new(SigmaAngleSec: 1.5, SigmaDirSec: 1.5, DistAMm: 2, DistBPpm: 2);

    [Fact]
    public void HuongCoAnDinhHuong_TrungNumpyAnTuongMinh()
    {
        var r = PlanNet.Adjust(Fixed, [], Dist, [], Opt, Dirs);
        Assert.Equal(14, r.Dof);   // 26 trị đo − 6 ẩn tọa độ − 6 ẩn định hướng
        Assert.Equal(18, r.DirectionCount);
        Assert.Equal(6, r.SetCount);
        Assert.Equal(1.413699005, r.Mo, 6);
        (string P, double X, double Y, double Mx, double My)[] exp =
            [("C", 1800.0000912, 1499.9969107, 0.0023042690, 0.0031040637), ("D", 1699.9959424, 600.0015259, 0.0034074541, 0.0032173199), ("E", 1399.9979237, 1249.9980661, 0.0018087559, 0.0019260582)];
        foreach (var (p, x, y, mx, my) in exp)
        {
            var c = r.Points.Single(q => q.Point == p);
            Assert.Equal(x, c.X, 6); Assert.Equal(y, c.Y, 6);
            Assert.Equal(mx, c.Mx, 8); Assert.Equal(my, c.My, 8);
        }
        // định hướng từng vòng
        (string St, string Set, double Z)[] ori = [("A", "1", 151.336218346), ("B", "1", 111.795705167), ("C", "1", 112.199274069), ("D", "1", 147.488913960), ("E", "1", 155.866316077), ("E", "2", 32.271721757)];
        foreach (var (st, set, z) in ori)
            Assert.Equal(z, r.DirRes!.First(d => d.Station == st && d.Set == set).OrientDeg, 6);
        // số hiệu chỉnh hướng (″), cạnh (mm); số thừa và w Baarda
        for (var i = 0; i < 18; i++)
        {
            Assert.Equal(V[i], r.DirRes![i].VSec, 4);
            var t = r.Tests!.Single(x => x.Kind == "DIR" && x.Index == 8 + i);
            Assert.Equal(R[i], t.R, 4);
            Assert.Equal(W[i], t.W, 3);
        }
        for (var i = 0; i < 8; i++)
        {
            Assert.Equal(V[18 + i], r.DistRes[i].VM * 1000, 4);
            var t = r.Tests!.Single(x => x.Kind == "DIST" && x.Index == i);
            Assert.Equal(R[18 + i], t.R, 4);
            Assert.Equal(W[18 + i], t.W, 3);
        }
        Assert.Equal(14, r.Tests!.Sum(t => t.R), 6);   // Σr = bậc tự do
    }

    [Fact]
    public void LuoiTuDo_CoHuong_SoThuaBangBacTuDo()
    {
        PnPoint[] prev = [new("A", 1000, 1000), new("B", 1150, 1900), new("C", 1800, 1500), new("D", 1700, 600), new("E", 1400, 1250)];
        var r = PlanNet.Adjust(prev, [], Dist, [], Opt with { Free = true }, Dirs);
        Assert.Equal(26 - 10 - 6 + 3, r.Dof);
        Assert.Equal(r.Dof, r.Tests!.Sum(t => t.R), 6);
        // Mo không phụ thuộc cách định vị (ràng buộc tối thiểu): tự loại mốc hay không đều như nhau
        Assert.Equal(PlanNet.Adjust(prev, [], Dist, [], Opt with { Free = true, AutoDatum = false }, Dirs).Mo, r.Mo, 9);
        Assert.NotNull(r.Congruence);
    }

    [Fact]
    public void BaoCao_CoBangHuong_VaCotKiemDinhOnDinh()
    {
        PnPoint[] prev = [new("A", 1000, 1000), new("B", 1150, 1900), new("C", 1800, 1500), new("D", 1700, 600), new("E", 1400, 1250)];
        var r = PlanNet.Adjust(prev, [], Dist, [], Opt with { Free = true }, Dirs);
        var doc = AitoGSM.Infrastructure.BaoCao.ToolReportBuilder.PlanNet(r, new AitoGSM.Infrastructure.BaoCao.PlanNetFormat(), "Thử", null, DateTimeOffset.UtcNow, null);
        Assert.Contains(doc.Sections, s => s.Blocks.OfType<AitoGSM.Infrastructure.BaoCao.TableBlock>().Any(t => t.Rows.Count == 18 && t.Columns.Count == 9));
        Assert.Contains(doc.Sections, s => s.Blocks.OfType<AitoGSM.Infrastructure.BaoCao.TableBlock>().Any(t => t.Columns.Contains("σDs(m)")));
        Assert.True(AitoGSM.Infrastructure.BaoCao.PdfReportRenderer.Render(doc, false, false, true).Length > 1000);
    }

    [Fact]
    public void VongChiMotHuong_BiBoQua_CoCanhBao()
    {
        var r = PlanNet.Adjust(Fixed, [], Dist, [], Opt, [.. Dirs, new PnDirection("C", "A", 10, Set: "9")]);
        Assert.Equal(18, r.DirectionCount);
        Assert.Contains(r.Warnings, w => w.Contains("C") && w.Contains("9"));
    }

    [Fact]
    public void HuongVaGoc_DungChung_SaiSoMacDinhHuong_MbChiaCan2()
    {
        // σ hướng không khai → mβ/√2 (góc = hiệu hai hướng); thêm 1 góc đo độc lập vẫn bình sai được
        var r = PlanNet.Adjust(Fixed, [new PnAngle("A", "E", "C", 180.0)], Dist, [], new PnOptions(SigmaAngleSec: 2, DistAMm: 2, DistBPpm: 2), Dirs);
        Assert.Equal(2 / Math.Sqrt(2), r.DirRes![0].SigmaSec, 9);
        Assert.Equal(15, r.Dof);
    }
}
