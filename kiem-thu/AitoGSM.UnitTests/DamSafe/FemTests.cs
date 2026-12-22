using AitoGSM.Domain.DamSafe;
using AitoGSM.Domain.DamSafe.Fem;

namespace AitoGSM.UnitTests.DamSafe;

/// <summary>Kiểm chứng FEM theo R07.3 T01–T05, T13 và nghiệm giải tích (dầm công-xôn, ngăn giãn nở) – QĐ Q10.</summary>
public sealed class FemTests
{
    private static readonly (double X, double Y)[] Rect = [(0, 0), (4, 0), (4, 1), (0, 1)];

    [Fact]
    public void Mesh_CoversPolygonArea()
    {
        var m = Mesh2D.Build(Rect, 0.25);
        var area = Enumerable.Range(0, m.Tri.Length).Sum(m.Area);
        Assert.Equal(4.0, area, 6); Assert.All(Enumerable.Range(0, m.Tri.Length), e => Assert.True(m.Area(e) > 0));
    }

    [Fact] // T01: nhiệt độ đồng nhất, biên cùng nhiệt độ → không xuất hiện gradient
    public void T01_UniformTemperature_NoGradient()
    {
        var m = Mesh2D.Build(Rect, 0.25);
        var t0 = Enumerable.Repeat(20.0, m.Nodes).ToArray();
        var r = Section2D.Transient(m, new(2.5, 2.4e6), t0, 3600, 10, (_, _) => new ThermalBc(H: 10, TInf: 20));
        Assert.All(r[^1].T, t => Assert.Equal(20, t, 8));
    }

    [Fact] // T02: dẫn nhiệt 1D (trái 0 °C, phải 100 °C, trên/dưới cách nhiệt) → ổn định tuyến tính; T03 cân bằng năng lượng
    public void T02_T03_OneDimensionalConduction_EnergyBalance()
    {
        var m = Mesh2D.Build(Rect, 0.2);
        var t0 = new double[m.Nodes];
        ThermalBc? Bc(int edge, double _) => edge == 3 ? new(Fixed: 0) : edge == 1 ? new(Fixed: 100) : null;
        var r = Section2D.Transient(m, new(2.0, 2.0e6), t0, 3.6e5, 400, Bc, saveEvery: 400);
        for (var i = 0; i < m.Nodes; i++) Assert.Equal(25 * m.X[i], r[^1].T[i], 3);
        // cân bằng năng lượng với biên đối lưu: năng lượng tích trữ = nhiệt qua biên
        var rb = Section2D.Transient(m, new(2.0, 2.0e6), t0, 600, 50, (e, _) => e == 0 ? new ThermalBc(H: 15, TInf: 40) : null);
        Assert.True(Math.Abs(rb[^1].BoundaryHeatInJ - rb[^1].EnergyJ) <= 1e-8 * rb[^1].EnergyJ);
        Assert.True(rb[^1].EnergyJ > 0);
    }

    private static readonly Section2D.ElasticMaterial Concrete = new(25e9, 0.2, 1e-5, 24000);

    [Fact] // T04: giãn nở tự do (chỉ khóa chống chuyển động cứng) → ứng suất nhiệt = 0
    public void T04_FreeExpansion_ZeroStress()
    {
        var m = Mesh2D.Build(Rect, 0.25);
        var dT = Enumerable.Repeat(15.0, m.Nodes).ToArray();
        // khóa x trên cạnh x = 0, khóa y trên cạnh y = 0 (đối xứng – không cản giãn nở)
        var r = Section2D.ThermoElastic(m, Concrete, dT, null, null, false, fixedNode: i => (m.X[i] < 1e-9 ? 1 : 0) | (m.Y[i] < 1e-9 ? 2 : 0));
        Assert.Equal(ResultStatus.Valid, r.Status);
        Assert.All(r.Sx, s => Assert.True(Math.Abs(s) < 1e-3)); Assert.All(r.Sy, s => Assert.True(Math.Abs(s) < 1e-3));
        // biến dạng phẳng: εz = 0 bị ngăn → σz = −EαΔT·... (1 + ν)·... ; với εx = εy tự do: σz = −E·α·ΔT
        Assert.All(r.Sz, s => Assert.Equal(-25e9 * 1e-5 * 15, s, 0));
    }

    [Fact] // T05: ngăn hoàn toàn biến dạng (biến dạng phẳng) → σx = σy = −EαΔT/(1 − 2ν)
    public void T05_FullyRestrained_AnalyticStress()
    {
        var m = Mesh2D.Build(Rect, 0.25);
        var dT = Enumerable.Repeat(10.0, m.Nodes).ToArray();
        var onB = new HashSet<int>(m.Boundary.SelectMany(b => new[] { b.A, b.B }));
        var r = Section2D.ThermoElastic(m, Concrete, dT, null, null, false, fixedNode: i => onB.Contains(i) ? 3 : 0);
        var expect = -25e9 * 1e-5 * 10 / (1 - 2 * 0.2);
        Assert.All(r.Sx, s => Assert.Equal(expect, s, 0)); Assert.All(r.Sy, s => Assert.Equal(expect, s, 0));
    }

    [Fact] // khối trên nền chịu trọng lượng: tổng phản lực đứng = trọng lượng (cân bằng)
    public void Gravity_EquilibriumThroughBaseStress()
    {
        var m = Mesh2D.Build([(0, 0), (10, 0), (10, 20), (0, 20)], 1.0);
        var r = Section2D.ThermoElastic(m, Concrete, null, null, null, true);
        // ứng suất đứng trung bình gần đáy ≈ −γ·H (khối thẳng đứng, đáy ngàm – sai khác nhỏ do ngàm ngang)
        var near = Enumerable.Range(0, m.Tri.Length).Where(e => m.Tri[e].Average(i => m.Y[i]) is > 8 and < 12).ToList();
        var avg = near.Average(e => r.Sy[e]);
        Assert.InRange(avg, -24000 * 10 - 10000, -24000 * 10 + 10000); // ≈ −240 kPa tại giữa chiều cao (sai số < 10 kPa)
    }

    [Fact] // phần tử khối có mode không tương thích: dầm công-xôn δ = PL³/(3EI) + PL/(κGA)
    public void Hexa_Cantilever_MatchesBeamTheory()
    {
        const int nx = 10, ny = 2, nz = 2; const double L = 10, b = 1, h = 1, E = 1000, P = 1;
        int Id(int i, int j, int k) => (k * (ny + 1) + j) * (nx + 1) + i;
        var nodes = new double[(nx + 1) * (ny + 1) * (nz + 1)][];
        for (var k = 0; k <= nz; k++) for (var j = 0; j <= ny; j++) for (var i = 0; i <= nx; i++) nodes[Id(i, j, k)] = [L * i / nx, b * j / ny, h * k / nz];
        var el = new List<int[]>();
        for (var k = 0; k < nz; k++) for (var j = 0; j < ny; j++) for (var i = 0; i < nx; i++)
            el.Add([Id(i, j, k), Id(i + 1, j, k), Id(i + 1, j + 1, k), Id(i, j + 1, k), Id(i, j, k + 1), Id(i + 1, j, k + 1), Id(i + 1, j + 1, k + 1), Id(i, j + 1, k + 1)]);
        var hx = new Hexa3D { Nodes = nodes, Elems = [.. el], E = E, Nu = 0 };
        var f = new double[3 * nodes.Length]; var tip = new List<int>();
        for (var k = 0; k <= nz; k++) for (var j = 0; j <= ny; j++) tip.Add(Id(nx, j, k));
        // tải đầu mút phân bố theo diện tích nút (song tuyến tính)
        foreach (var n in tip) { var wy = nodes[n][1] is 0 or 1 ? 0.5 : 1; var wz = nodes[n][2] is 0 or 1 ? 0.5 : 1; f[3 * n + 2] -= P * wy * wz / (ny * nz); }
        var fix = new HashSet<int>();
        for (var k = 0; k <= nz; k++) for (var j = 0; j <= ny; j++) { var n = Id(0, j, k); fix.Add(3 * n); fix.Add(3 * n + 1); fix.Add(3 * n + 2); }
        var s = hx.Solve(null, f, fix);
        var d = -tip.Average(n => s.U[3 * n + 2]);
        var exact = P * L * L * L / (3 * E * (b * h * h * h / 12)) + P * L / (5.0 / 6 * (E / 2) * b * h);
        Assert.InRange(d / exact, 0.95, 1.03);
        // phản lực ngàm cân bằng tải
        Assert.Equal(P, fix.Where(q => q % 3 == 2).Sum(q => s.Reaction[q]), 6);
    }

    [Fact] // khối 3D ngăn hoàn toàn: σ = −EαΔT/(1 − 2ν)
    public void Hexa_FullyRestrainedThermal()
    {
        var nodes = new double[8][] { [0, 0, 0], [1, 0, 0], [1, 1, 0], [0, 1, 0], [0, 0, 1], [1, 0, 1], [1, 1, 1], [0, 1, 1] };
        var hx = new Hexa3D { Nodes = nodes, Elems = [[0, 1, 2, 3, 4, 5, 6, 7]], E = 30e9, Nu = 0.2, Alpha = 1e-5 };
        var s = hx.Solve([20], new double[24], new HashSet<int>(Enumerable.Range(0, 24)));
        var expect = -30e9 * 1e-5 * 20 / (1 - 0.4);
        Assert.Equal(expect, s.ElementStress[0][0], 0); Assert.Equal(expect, s.ElementStress[0][2], 0);
    }

    [Fact] // đập vòm: nước đẩy vòm về hạ lưu, ứng suất vòng nén, lực đẩy vai đối xứng; lưới mịn hơn hội tụ
    public void Arch_HydrostaticResponse_Converges()
    {
        var g = new ArchDam.Geometry(120, 50, 80, 12, 5);
        var mat = new ArchDam.Material(25e9, 0.2, 24000, 1e-5);
        var a = ArchDam.Solve(g, mat, new(12, 2, 6), 78, 0, false);
        var b = ArchDam.Solve(g, mat, new(20, 3, 10), 78, 0, false);
        Assert.Equal(ResultStatus.Valid, a.Status); Assert.Equal(ResultStatus.Valid, b.Status);
        Assert.True(b.CrownRadialDisplacementM < 0); // dịch về tâm cong (hạ lưu)
        Assert.True(b.MaxHoopCompressionPa < 0);
        Assert.InRange(a.CrownRadialDisplacementM / b.CrownRadialDisplacementM, 0.85, 1.15);
        Assert.Equal(-b.LeftAbutmentThrustN.X, b.RightAbutmentThrustN.X, 0);
    }

    // TL-01 (22/12/2026): ứng suất CST tính THEO PHẦN TỬ – báo cáo phải dùng trọng tâm phần tử / giá trị làm trơn về nút, không đọc mảng phần tử bằng chỉ số nút.
    private static readonly (double X, double Y)[] Dam = [(0, 0), (40, 0), (0, 50)];

    [Fact]
    public void TL01_NodalAverage_ConstantField_And_Length()
    {
        var m = Mesh2D.Build(Dam, 4);
        var v = Section2D.NodalAverage(m, [.. Enumerable.Repeat(-2.5, m.Tri.Length)]);
        Assert.Equal(m.Nodes, v.Length);
        Assert.All(v, x => Assert.Equal(-2.5, x, 9));
        Assert.Throws<ArgumentException>(() => Section2D.NodalAverage(m, new double[m.Nodes]));
    }

    [Fact]
    public void TL01_GravityDam_BaseStressIsCompression_AndPeakTensionAtHeel()
    {
        var m = Mesh2D.Build(Dam, 2);
        var r = Section2D.ThermoElastic(m, Concrete, null, 45, null, true);
        Assert.Equal(ResultStatus.Valid, r.Status);
        Assert.Equal(m.Tri.Length, r.Sy.Length); // ứng suất theo phần tử
        var sy = Section2D.NodalAverage(m, r.Sy);
        // nút đáy gần x = 4 m (giữa vùng nén dưới thân đập): σy phải là NÉN (bản lỗi báo +0,08 MPa kéo)
        var near4 = Enumerable.Range(0, m.Nodes).Where(i => Math.Abs(m.Y[i]) < 1e-9).OrderBy(i => Math.Abs(m.X[i] - 4)).First();
        Assert.True(sy[near4] < 0, $"σy({m.X[near4]:0.##}; 0) = {sy[near4] / 1e6:0.###} MPa");
        // mỗi giá trị nút nằm giữa min/max các phần tử quanh nút
        for (var i = 0; i < m.Nodes; i++)
        {
            var adj = Enumerable.Range(0, m.Tri.Length).Where(e => m.Tri[e].Contains(i)).Select(e => r.Sy[e]).ToList();
            Assert.InRange(sy[i], adj.Min() - 1e-6, adj.Max() + 1e-6);
        }
        // kéo chính lớn nhất ở gót thượng lưu: trọng tâm phần tử cực đại sát (0; 0)
        var e1 = Array.IndexOf(r.S1, r.S1.Max());
        var (cx, cy) = Section2D.Centroid(m, e1);
        Assert.True(cx < 3 && cy < 3, $"trọng tâm ({cx:0.##}; {cy:0.##})");
    }

    // TL-10: vòm mẫu của công cụ (R 100, nửa góc 50°, cao 60, dày 10/4, nước 55 m, có trọng lượng bản thân)
    private static readonly ArchDam.Geometry SampleArch = new(100, 50, 60, 10, 4);
    private static readonly ArchDam.Material SampleConcrete = new(25e9, 0.2, 24000, 1e-5);

    [Fact] // TL-10: ứng suất vòng / kéo đứng "lớn nhất" dùng để đánh giá không được phụ thuộc lưới (góc ngàm kỳ dị bị loại)
    public void TL10_Arch_StressExtrema_AreMeshIndependent()
    {
        var a = ArchDam.Solve(SampleArch, SampleConcrete, new(24, 3, 12), 55, 0, true);
        var b = ArchDam.Solve(SampleArch, SampleConcrete, new(32, 4, 16), 55, 0, true);
        Assert.Equal(ResultStatus.Valid, a.Status); Assert.Equal(ResultStatus.Valid, b.Status);
        Assert.InRange(a.MaxHoopCompressionPa / b.MaxHoopCompressionPa, 0.95, 1.05);
        Assert.InRange(a.MaxVerticalTensionPa / b.MaxVerticalTensionPa, 0.90, 1.10);
        // đỉnh tại góc ngàm (kỳ dị) vẫn tăng khi chia mịn – được tách riêng, lớn hơn giá trị đánh giá
        Assert.True(b.BoundaryPeak.VerticalTensionPa > a.BoundaryPeak.VerticalTensionPa);
        Assert.True(b.BoundaryPeak.VerticalTensionPa > b.MaxVerticalTensionPa);
    }

    [Fact] // TL-10: công cụ chạy HAI cấp lưới, báo chênh lệch; vòm mẫu hội tụ (≤ 10 %) → VALID
    public void TL10_Arch_SolveChecked_ReportsMeshDifference()
    {
        var c = ArchDam.SolveChecked(SampleArch, SampleConcrete, 55, 0, true);
        Assert.Equal(ResultStatus.Valid, c.Fine.Status);
        Assert.True(c.Converged);
        Assert.Equal(5, c.Diffs.Count);
        Assert.InRange(c.MaxRelative, 0, ArchDam.MeshTolerance);
        Assert.Equal(c.Diffs.Max(d => d.Relative), c.MaxRelative, 12);
        Assert.Equal(ArchDam.FineMesh, c.Fine.MeshUsed); Assert.Equal(ArchDam.CoarseMesh, c.Coarse.MeshUsed);
    }

    [Fact] // TL-10: lưới thô quá → chênh > 10 % → REVIEW_REQUIRED kèm lý do, không phát hành như VALID
    public void TL10_Arch_SolveChecked_FlagsUnconvergedMesh()
    {
        var c = ArchDam.SolveChecked(SampleArch, SampleConcrete, 55, 0, true, new(6, 1, 3), new(24, 3, 12));
        Assert.False(c.Converged);
        Assert.True(c.MaxRelative > ArchDam.MeshTolerance);
        Assert.Equal(ResultStatus.ReviewRequired, c.Fine.Status);
        Assert.Contains("lưới", c.Fine.Reason);
    }

    [Fact] // TL-10: quy ước dấu u_r: âm = về hạ lưu (tâm cong), dương = về thượng lưu – chữ mô tả không kèm dấu âm
    public void TL10_Arch_RadialSignConvention()
    {
        var r = ArchDam.Solve(SampleArch, SampleConcrete, new(16, 2, 8), 55, 0, false);
        Assert.True(r.CrownTopRadialM < 0);
        Assert.Equal("về hạ lưu", ArchDam.RadialDirection(r.CrownTopRadialM));
        Assert.Equal("về thượng lưu", ArchDam.RadialDirection(0.002));
    }
}
