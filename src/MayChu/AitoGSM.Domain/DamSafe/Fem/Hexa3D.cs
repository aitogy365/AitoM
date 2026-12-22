using AitoGSM.Domain.Tools;
namespace AitoGSM.Domain.DamSafe.Fem;

/// <summary>
/// FEM 3D đàn hồi tuyến tính – phần tử khối 8 nút có 3 mode không tương thích (Wilson; hiệu chỉnh Taylor–Beresford–Wilson 1976: đạo hàm mode bổ sung
/// dùng Jacobian tại tâm phần tử → qua phép thử miếng vá) – khử khóa cắt khi uốn (vỏ vòm). Ngưng tụ tĩnh 9 bậc tự do bổ sung ở mức phần tử.
/// Tích phân Gauss 2×2×2. Tải: lực nút, áp lực mặt (hướng vào khối), nhiệt ε₀ = α·ΔT·[1,1,1,0,0,0], trọng lượng bản thân.
/// </summary>
public sealed class Hexa3D
{
    public required double[][] Nodes { get; init; }     // [x, y, z]
    public required int[][] Elems { get; init; }        // 8 nút, thứ tự chuẩn (đáy ngược chiều kim đồng hồ, rồi mặt trên)
    public double E { get; init; } = 1;
    public double Nu { get; init; } = 0.2;
    public double Alpha { get; init; }
    public double UnitWeight { get; init; }

    private static readonly int[,] Sgn = { { -1, -1, -1 }, { 1, -1, -1 }, { 1, 1, -1 }, { -1, 1, -1 }, { -1, -1, 1 }, { 1, -1, 1 }, { 1, 1, 1 }, { -1, 1, 1 } };
    private static readonly double G = 1 / Math.Sqrt(3);

    private double[,] Dmat()
    {
        var f = E / ((1 + Nu) * (1 - 2 * Nu)); var d = new double[6, 6];
        for (var i = 0; i < 3; i++) for (var j = 0; j < 3; j++) d[i, j] = f * (i == j ? 1 - Nu : Nu);
        for (var i = 3; i < 6; i++) d[i, i] = f * (1 - 2 * Nu) / 2;
        return d;
    }

    /// <summary>Đạo hàm hàm dạng theo (ξ,η,ζ) tại điểm.</summary>
    private static double[,] DN(double xi, double et, double ze)
    {
        var d = new double[8, 3];
        for (var a = 0; a < 8; a++)
        {
            double sx = Sgn[a, 0], sy = Sgn[a, 1], sz = Sgn[a, 2];
            d[a, 0] = 0.125 * sx * (1 + sy * et) * (1 + sz * ze);
            d[a, 1] = 0.125 * sy * (1 + sx * xi) * (1 + sz * ze);
            d[a, 2] = 0.125 * sz * (1 + sx * xi) * (1 + sy * et);
        }
        return d;
    }

    private (double[,] Jinv, double Det) Jac(int[] el, double[,] dn)
    {
        var j = new double[3, 3];
        for (var a = 0; a < 8; a++) for (var r = 0; r < 3; r++) for (var c = 0; c < 3; c++) j[r, c] += dn[a, r] * Nodes[el[a]][c];
        var det = j[0, 0] * (j[1, 1] * j[2, 2] - j[1, 2] * j[2, 1]) - j[0, 1] * (j[1, 0] * j[2, 2] - j[1, 2] * j[2, 0]) + j[0, 2] * (j[1, 0] * j[2, 1] - j[1, 1] * j[2, 0]);
        var inv = new double[3, 3];
        inv[0, 0] = (j[1, 1] * j[2, 2] - j[1, 2] * j[2, 1]) / det; inv[0, 1] = (j[0, 2] * j[2, 1] - j[0, 1] * j[2, 2]) / det; inv[0, 2] = (j[0, 1] * j[1, 2] - j[0, 2] * j[1, 1]) / det;
        inv[1, 0] = (j[1, 2] * j[2, 0] - j[1, 0] * j[2, 2]) / det; inv[1, 1] = (j[0, 0] * j[2, 2] - j[0, 2] * j[2, 0]) / det; inv[1, 2] = (j[0, 2] * j[1, 0] - j[0, 0] * j[1, 2]) / det;
        inv[2, 0] = (j[1, 0] * j[2, 1] - j[1, 1] * j[2, 0]) / det; inv[2, 1] = (j[0, 1] * j[2, 0] - j[0, 0] * j[2, 1]) / det; inv[2, 2] = (j[0, 0] * j[1, 1] - j[0, 1] * j[1, 0]) / det;
        return (inv, det);
    }

    /// <summary>Ma trận B (6 × 33): 24 cột bậc tự do nút + 9 cột mode không tương thích.</summary>
    private double[,] Bmat(int[] el, double xi, double et, double ze, double[,] jinv0, double det0, out double det)
    {
        var dn = DN(xi, et, ze); var (jinv, d) = Jac(el, dn); det = d;
        var b = new double[6, 33];
        void Put(int col3, double dx, double dy, double dz)
        {
            b[0, col3] = dx; b[1, col3 + 1] = dy; b[2, col3 + 2] = dz;
            b[3, col3] = dy; b[3, col3 + 1] = dx; b[4, col3 + 1] = dz; b[4, col3 + 2] = dy; b[5, col3] = dz; b[5, col3 + 2] = dx;
        }
        for (var a = 0; a < 8; a++)
        {
            double gx = 0, gy = 0, gz = 0;
            for (var r = 0; r < 3; r++) { gx += jinv[0, r] * dn[a, r]; gy += jinv[1, r] * dn[a, r]; gz += jinv[2, r] * dn[a, r]; }
            Put(3 * a, gx, gy, gz);
        }
        // mode bổ sung P_k = 1 − ξ_k²: ∂P/∂ξ_k = −2ξ_k; đạo hàm vật lý dùng J0⁻¹ (tâm) × det0/det (Taylor)
        double[] nat = [xi, et, ze];
        for (var k = 0; k < 3; k++)
        {
            var dpk = -2 * nat[k]; var sc = det0 / det;
            double gx = jinv0[0, k] * dpk * sc, gy = jinv0[1, k] * dpk * sc, gz = jinv0[2, k] * dpk * sc;
            Put(24 + 3 * k, gx, gy, gz);
        }
        return b;
    }

    /// <summary>Ma trận cứng ngưng tụ (24 × 24) + véc tơ tải nhiệt/trọng lượng ngưng tụ (24) + dữ liệu khôi phục mode.</summary>
    public (double[,] K, double[] F, double[,] KaaInvKau, double[] KaaInvFa) Element(int e, double dT)
    {
        var el = Elems[e]; var D = Dmat();
        var (jinv0, det0) = Jac(el, DN(0, 0, 0));
        var K = new double[33, 33]; var F = new double[33];
        var eps0 = Alpha * dT; var s0 = new double[6];
        for (var r = 0; r < 6; r++) for (var c = 0; c < 3; c++) s0[r] += D[r, c] * eps0;
        foreach (var xi in new[] { -G, G }) foreach (var et in new[] { -G, G }) foreach (var ze in new[] { -G, G })
        {
            var b = Bmat(el, xi, et, ze, jinv0, det0, out var det);
            var db = new double[6, 33];
            for (var r = 0; r < 6; r++) for (var q = 0; q < 33; q++) { double s = 0; for (var t = 0; t < 6; t++) s += D[r, t] * b[t, q]; db[r, q] = s; }
            for (var p = 0; p < 33; p++)
            {
                for (var q = p; q < 33; q++) { double s = 0; for (var r = 0; r < 6; r++) s += b[r, p] * db[r, q]; K[p, q] += s * det; }
                double ft = 0; for (var r = 0; r < 6; r++) ft += b[r, p] * s0[r]; F[p] += ft * det;
            }
            if (UnitWeight != 0)
            {
                var dn = DN(xi, et, ze); // N_a = (1+sxξ)(1+syη)(1+szζ)/8
                for (var a = 0; a < 8; a++) { var na = 0.125 * (1 + Sgn[a, 0] * xi) * (1 + Sgn[a, 1] * et) * (1 + Sgn[a, 2] * ze); F[3 * a + 2] -= UnitWeight * na * det; }
            }
        }
        for (var p = 0; p < 33; p++) for (var q = 0; q < p; q++) K[p, q] = K[q, p];
        // ngưng tụ: K* = Kuu − Kua·Kaa⁻¹·Kau; F* = Fu − Kua·Kaa⁻¹·Fa
        var kaa = new double[9, 9]; for (var i = 0; i < 9; i++) for (var j = 0; j < 9; j++) kaa[i, j] = K[24 + i, 24 + j];
        var inv = Inverse(kaa);
        var x = new double[9, 24]; var xf = new double[9];
        for (var i = 0; i < 9; i++)
        {
            for (var j = 0; j < 24; j++) { double s = 0; for (var k = 0; k < 9; k++) s += inv[i, k] * K[24 + k, j]; x[i, j] = s; }
            double sf = 0; for (var k = 0; k < 9; k++) sf += inv[i, k] * F[24 + k]; xf[i] = sf;
        }
        var Ks = new double[24, 24]; var Fs = new double[24];
        for (var i = 0; i < 24; i++)
        {
            for (var j = 0; j < 24; j++) { double s = 0; for (var k = 0; k < 9; k++) s += K[i, 24 + k] * x[k, j]; Ks[i, j] = K[i, j] - s; }
            double sf = 0; for (var k = 0; k < 9; k++) sf += K[i, 24 + k] * xf[k]; Fs[i] = F[i] - sf;
        }
        return (Ks, Fs, x, xf);
    }

    private static double[,] Inverse(double[,] a)
    {
        var n = a.GetLength(0); var m = new double[n, 2 * n];
        for (var i = 0; i < n; i++) { for (var j = 0; j < n; j++) m[i, j] = a[i, j]; m[i, n + i] = 1; }
        for (var c = 0; c < n; c++)
        {
            var p = c; for (var r = c + 1; r < n; r++) if (Math.Abs(m[r, c]) > Math.Abs(m[p, c])) p = r;
            if (p != c) for (var j = 0; j < 2 * n; j++) (m[c, j], m[p, j]) = (m[p, j], m[c, j]);
            var d = m[c, c];
            for (var j = 0; j < 2 * n; j++) m[c, j] /= d;
            for (var r = 0; r < n; r++) if (r != c) { var f = m[r, c]; if (f != 0) for (var j = 0; j < 2 * n; j++) m[r, j] -= f * m[c, j]; }
        }
        var inv = new double[n, n]; for (var i = 0; i < n; i++) for (var j = 0; j < n; j++) inv[i, j] = m[i, n + j]; return inv;
    }

    public sealed record Solution(double[] U, double[][] ElementStress, double[] Reaction, SolveInfo Info)
    {
        /// <summary>Ứng suất tại các điểm mẫu (tọa độ tự nhiên) theo phần tử: [phần tử][điểm][σx σy σz τxy τyz τzx]; null khi không yêu cầu.</summary>
        public double[][][]? SampleStress { get; init; }
    }

    /// <summary>Giải: dT theo phần tử (°C, null = 0), tải nút ngoài (3·nút), các bậc tự do cố định (= 0).
    /// <paramref name="samples"/>: theo từng phần tử, các điểm (ξ, η, ζ) cần ứng suất thêm ngoài tâm phần tử (vd. η = ±1 – mặt phần tử) – TL-10.</summary>
    public Solution Solve(double[]? elemDt, double[] nodalLoads, ISet<int> fixedDofs, double tol = 1e-10, Func<int, IReadOnlyList<(double Xi, double Et, double Ze)>>? samples = null)
    {
        var ndof = 3 * Nodes.Length; var k = new SparseBuilder(ndof); var f = (double[])nodalLoads.Clone();
        var cache = new (double[,] K, double[] F, double[,] X, double[] Xf)[Elems.Length];
        for (var e = 0; e < Elems.Length; e++)
        {
            var r = Element(e, elemDt?[e] ?? 0); cache[e] = r;
            var el = Elems[e];
            for (var p = 0; p < 24; p++)
            {
                var gp = 3 * el[p / 3] + p % 3; f[gp] += r.F[p];
                for (var q = 0; q < 24; q++) k.Add(gp, 3 * el[q / 3] + q % 3, r.K[p, q]);
            }
        }
        k.ApplyDirichlet(f, fixedDofs.ToDictionary(d => d, _ => 0.0));
        var (u, info) = Solver.Cg(k.Build(), f, tol);
        // phản lực = nội lực phần tử tại bậc tự do cố định − tải ngoài
        var reac = new double[ndof];
        var stress = new double[Elems.Length][]; var D = Dmat();
        var sampled = samples is null ? null : new double[Elems.Length][][];
        for (var e = 0; e < Elems.Length; e++)
        {
            var el = Elems[e]; var (Ke, Fe, X, Xf) = cache[e];
            var ue = new double[24]; for (var p = 0; p < 24; p++) ue[p] = u[3 * el[p / 3] + p % 3];
            for (var p = 0; p < 24; p++)
            {
                var gp = 3 * el[p / 3] + p % 3; if (!fixedDofs.Contains(gp)) continue;
                double s = 0; for (var q = 0; q < 24; q++) s += Ke[p, q] * ue[q]; reac[gp] += s - Fe[p];
            }
            // khôi phục mode: α = Kaa⁻¹(Fa − Kau·u) = Xf − X·u
            var full = new double[33]; Array.Copy(ue, full, 24);
            for (var i = 0; i < 9; i++) { double s = 0; for (var j = 0; j < 24; j++) s += X[i, j] * ue[j]; full[24 + i] = Xf[i] - s; }
            var (jinv0, det0) = Jac(el, DN(0, 0, 0));
            var e0 = Alpha * (elemDt?[e] ?? 0);
            double[] StressAt(double xi, double et, double ze)
            {
                var b = Bmat(el, xi, et, ze, jinv0, det0, out _);
                var eps = new double[6]; for (var r = 0; r < 6; r++) for (var q = 0; q < 33; q++) eps[r] += b[r, q] * full[q];
                for (var r = 0; r < 3; r++) eps[r] -= e0;
                var sg = new double[6]; for (var r = 0; r < 6; r++) for (var c = 0; c < 6; c++) sg[r] += D[r, c] * eps[c];
                return sg;
            }
            stress[e] = StressAt(0, 0, 0); // σx σy σz τxy τyz τzx
            if (sampled is not null) sampled[e] = [.. samples!(e).Select(p => StressAt(p.Xi, p.Et, p.Ze))];
        }
        for (var i = 0; i < ndof; i++) if (fixedDofs.Contains(i)) reac[i] -= nodalLoads[i];
        return new(u, stress, reac, info) { SampleStress = sampled };
    }

    /// <summary>Tải nút tương thích của áp lực p (dương = ép VÀO khối) trên mặt tứ giác 4 nút (thứ tự quanh mặt, pháp tuyến theo quy tắc bàn tay phải hướng RA khối).</summary>
    public void AddFacePressure(double[] loads, int[] face, Func<double, double, double, double> pressureAt)
    {
        double[] sx = [-1, 1, 1, -1], sy = [-1, -1, 1, 1];
        foreach (var a in new[] { -G, G }) foreach (var b in new[] { -G, G })
        {
            var N = new double[4]; var dNa = new double[4]; var dNb = new double[4];
            for (var i = 0; i < 4; i++) { N[i] = 0.25 * (1 + sx[i] * a) * (1 + sy[i] * b); dNa[i] = 0.25 * sx[i] * (1 + sy[i] * b); dNb[i] = 0.25 * sy[i] * (1 + sx[i] * a); }
            double[] p = new double[3], ta = new double[3], tb = new double[3];
            for (var i = 0; i < 4; i++) for (var c = 0; c < 3; c++) { p[c] += N[i] * Nodes[face[i]][c]; ta[c] += dNa[i] * Nodes[face[i]][c]; tb[c] += dNb[i] * Nodes[face[i]][c]; }
            double nx = ta[1] * tb[2] - ta[2] * tb[1], ny = ta[2] * tb[0] - ta[0] * tb[2], nz = ta[0] * tb[1] - ta[1] * tb[0]; // = n̂·dA/(dα dβ)
            var pr = pressureAt(p[0], p[1], p[2]);
            for (var i = 0; i < 4; i++) { loads[3 * face[i]] -= pr * N[i] * nx; loads[3 * face[i] + 1] -= pr * N[i] * ny; loads[3 * face[i] + 2] -= pr * N[i] * nz; }
        }
    }
}

/// <summary>
/// ĐẬP VÒM – mô hình 3D (R07.4 DS-02/DS-03 cho vòm; R07.3 §4 ứng xử nhiệt–cơ 3D; R08 P1-07). Vòm trụ bán kính mặt thượng lưu Re (hằng), góc tâm ±θ,
/// chiều dày thay đổi tuyến tính từ đáy t_b tới đỉnh t_c, chiều cao Hd. Hệ: z lên, y hướng THƯỢNG LƯU tại đỉnh vòm (tâm cong ở hạ lưu), x ngang thung lũng.
/// Biên: ngàm tại hai vai (φ = ±θ) và đáy (z = 0) – giả thiết nền cứng (hạn chế – ghi trong kết quả). Tải: áp lực thượng lưu γw·(Hw − z) lên mặt r = Re,
/// trọng lượng bản thân, thay đổi nhiệt đều ΔT. Kết quả: chuyển vị hướng tâm tại đỉnh vòm, ứng suất vòng (vòm) và đứng (công-xôn) mặt thượng/hạ lưu,
/// phản lực vai (lực đẩy vòm) để kiểm tra khối nêm vai (DS-03).
/// </summary>
public static class ArchDam
{
    public sealed record Geometry(double ExtradosRadius, double HalfAngleDeg, double Height, double ThicknessBase, double ThicknessCrest);
    public sealed record Mesh(int Arc = 16, int Through = 2, int Up = 8);
    public sealed record Material(double EPa, double Poisson, double UnitWeight, double AlphaPerC);
    /// <summary>
    /// Kết quả. Quy ước dấu (TL-10): chuyển vị hướng tâm u_r dương = RA XA tâm cong = về THƯỢNG LƯU; âm = về HẠ LƯU. Ứng suất dương = kéo.
    /// Ứng suất vòng / đứng lớn nhất lấy trên MẶT thượng lưu và hạ lưu (η = ±1 của phần tử), BỎ dải sát biên ngàm (vai θ/8, đáy H/8):
    /// tại góc ngàm cứng ứng suất kỳ dị – giá trị "lớn nhất" ở đó tăng mãi khi chia lưới mịn, không dùng để đánh giá.
    /// Giá trị đỉnh trong dải ngàm vẫn trả về (<see cref="BoundaryPeak"/>) để tham khảo.
    /// </summary>
    public sealed record Result(double CrownRadialDisplacementM, double CrownTopRadialM, double MaxHoopCompressionPa, double MaxHoopTensionPa,
        double MaxVerticalTensionPa, (double X, double Y, double Z) LeftAbutmentThrustN, (double X, double Y, double Z) RightAbutmentThrustN,
        double BaseReactionZ, SolveInfo Info, string Status, string? Reason, double[][] Points, double[] RadialDisp)
    {
        /// <summary>Ứng suất đỉnh trong dải sát biên ngàm (phụ thuộc lưới – chỉ tham khảo): nén vòng, kéo vòng, kéo đứng (Pa).</summary>
        public (double HoopCompressionPa, double HoopTensionPa, double VerticalTensionPa) BoundaryPeak { get; init; }
        public Mesh? MeshUsed { get; init; }
    }

    /// <summary>Phần dải sát biên ngàm bị loại khi lấy cực trị ứng suất: góc θ·f tính từ mỗi vai, chiều cao H·f từ đáy (TL-10).</summary>
    public const double FixedBandFraction = 0.125;
    /// <summary>Ngưỡng chênh lệch giữa hai cấp lưới để cảnh báo chưa hội tụ (TL-10).</summary>
    public const double MeshTolerance = 0.10;
    /// <summary>Hai cấp lưới mặc định của công cụ công khai (lưới mịn = lưới thô × 4/3 theo cung và chiều cao; ~1–2 s bản Release).</summary>
    public static readonly Mesh CoarseMesh = new(24, 3, 12), FineMesh = new(32, 3, 16);

    /// <summary>Hướng của chuyển vị hướng tâm u_r (quy ước: âm = về hạ lưu / tâm cong, dương = về thượng lưu) – dùng kèm độ lớn |u_r| (TL-10).</summary>
    public static string RadialDirection(double urM) => urM < 0 ? Lx.T("về hạ lưu", "downstream") : urM > 0 ? Lx.T("về thượng lưu", "upstream") : Lx.T("không dịch chuyển", "no movement");

    public sealed record MeshDiff(string Key, double Coarse, double Fine, double Relative);
    /// <summary>Kết quả có kiểm tra hội tụ lưới: kết quả chính = lưới mịn; <see cref="Converged"/> = mọi chênh lệch ≤ <see cref="MeshTolerance"/>.</summary>
    public sealed record Checked(Result Fine, Result Coarse, IReadOnlyList<MeshDiff> Diffs, double MaxRelative, bool Converged);

    /// <summary>Giải ở hai cấp lưới và so sánh chuyển vị đỉnh vòm, ứng suất vòng/đứng (ngoài dải ngàm). Chênh &gt; 10 % → REVIEW_REQUIRED.</summary>
    public static Checked SolveChecked(Geometry g, Material mat, double waterLevel, double deltaT, bool selfWeight, Mesh? coarse = null, Mesh? fine = null, double gammaW = HangSo.GammaWNm3)
    {
        var c = Solve(g, mat, coarse ?? CoarseMesh, waterLevel, deltaT, selfWeight, gammaW);
        if (c.Status != ResultStatus.Valid) return new(c, c, [], double.NaN, false);
        var f = Solve(g, mat, fine ?? FineMesh, waterLevel, deltaT, selfWeight, gammaW);
        if (f.Status != ResultStatus.Valid) return new(f, c, [], double.NaN, false);
        // mẫu số có sàn để giá trị gần 0 không làm chênh lệch tương đối bùng nổ: chuyển vị ≥ 10 % chuyển vị đỉnh vòm lớn nhất (≥ 0,1 mm);
        // ứng suất ≥ ½ ứng suất lớn nhất, kẹp trong [0,05; 1] MPa (sai khác < 0,1 MPa ở vùng kéo nhỏ không có ý nghĩa so với cường độ kéo bê tông)
        var dScale = Math.Max(1e-4, Math.Max(Math.Abs(f.CrownTopRadialM), Math.Abs(f.CrownRadialDisplacementM)) * 0.1);
        var sMax = Math.Max(Math.Abs(f.MaxHoopCompressionPa), Math.Max(f.MaxHoopTensionPa, f.MaxVerticalTensionPa));
        var sScale = Math.Clamp(0.5 * sMax, 5e4, 1e6);
        static MeshDiff D(string k, double a, double b, double floor) => new(k, a, b, Math.Abs(b - a) / Math.Max(Math.Abs(b), floor));
        List<MeshDiff> diffs =
        [
            D("crownTop", c.CrownTopRadialM, f.CrownTopRadialM, dScale),
            D("crownMid", c.CrownRadialDisplacementM, f.CrownRadialDisplacementM, dScale),
            D("hoopCompression", c.MaxHoopCompressionPa, f.MaxHoopCompressionPa, sScale),
            D("hoopTension", c.MaxHoopTensionPa, f.MaxHoopTensionPa, sScale),
            D("verticalTension", c.MaxVerticalTensionPa, f.MaxVerticalTensionPa, sScale),
        ];
        var max = diffs.Max(d => d.Relative); var ok = max <= MeshTolerance;
        var fr = ok ? f : f with
        {
            Status = ResultStatus.ReviewRequired,
            Reason = Lx.T($"Kết quả thay đổi {max * 100:0} % giữa hai cấp lưới (> {MeshTolerance * 100:0} %) – chưa hội tụ lưới, cần kỹ sư xem xét / chia lưới mịn hơn. ",
                $"Results change by {max * 100:0} % between the two mesh levels (> {MeshTolerance * 100:0} %) – not mesh-converged; engineering review / finer mesh needed. ") + f.Reason,
        };
        return new(fr, c, diffs, max, ok);
    }

    public static Result Solve(Geometry g, Material mat, Mesh mesh, double waterLevel, double deltaT, bool selfWeight, double gammaW = HangSo.GammaWNm3)
    {
        if (!(g.ExtradosRadius > 0 && g.HalfAngleDeg > 0 && g.HalfAngleDeg < 90 && g.Height > 0 && g.ThicknessBase > 0 && g.ThicknessCrest > 0))
            return Fail(Lx.T("Hình học vòm chưa đủ / không hợp lệ (R, góc, chiều cao, chiều dày)", "Arch geometry incomplete / invalid (R, angle, height, thickness)"));
        int na = mesh.Arc, nt = mesh.Through, nz = mesh.Up;
        var th = g.HalfAngleDeg * Math.PI / 180;
        int Id(int i, int j, int k) => (k * (nt + 1) + j) * (na + 1) + i;
        var nodes = new double[(na + 1) * (nt + 1) * (nz + 1)][];
        for (var k = 0; k <= nz; k++)
        {
            var z = g.Height * k / nz; var t = g.ThicknessBase + (g.ThicknessCrest - g.ThicknessBase) * z / g.Height;
            for (var j = 0; j <= nt; j++)
            {
                var r = g.ExtradosRadius - t * (1 - (double)j / nt); // j = nt → mặt thượng lưu r = Re
                for (var i = 0; i <= na; i++) { var ph = -th + 2 * th * i / na; nodes[Id(i, j, k)] = [r * Math.Sin(ph), r * Math.Cos(ph), z]; }
            }
        }
        var elems = new List<int[]>();
        for (var k = 0; k < nz; k++) for (var j = 0; j < nt; j++) for (var i = 0; i < na; i++)
            elems.Add([Id(i, j, k), Id(i + 1, j, k), Id(i + 1, j + 1, k), Id(i, j + 1, k), Id(i, j, k + 1), Id(i + 1, j, k + 1), Id(i + 1, j + 1, k + 1), Id(i, j + 1, k + 1)]);
        var hx = new Hexa3D { Nodes = nodes, Elems = [.. elems], E = mat.EPa, Nu = mat.Poisson, Alpha = mat.AlphaPerC, UnitWeight = selfWeight ? mat.UnitWeight : 0 };
        var loads = new double[3 * nodes.Length];
        if (waterLevel > 0)
            for (var k = 0; k < nz; k++) for (var i = 0; i < na; i++)
            {
                // mặt thượng lưu j = nt: thứ tự sao cho pháp tuyến hướng ra (+r)
                int[] face = [Id(i, nt, k), Id(i, nt, k + 1), Id(i + 1, nt, k + 1), Id(i + 1, nt, k)]; // ẑ × x̂ = +ŷ (ra phía thượng lưu)
                hx.AddFacePressure(loads, face, (_, _, z) => gammaW * Math.Max(0, waterLevel - z));
            }
        var fixedD = new HashSet<int>(); var left = new List<int>(); var right = new List<int>(); var bottom = new List<int>();
        for (var k = 0; k <= nz; k++) for (var j = 0; j <= nt; j++) { left.Add(Id(0, j, k)); right.Add(Id(na, j, k)); }
        for (var j = 0; j <= nt; j++) for (var i = 0; i <= na; i++) bottom.Add(Id(i, j, 0));
        foreach (var n in left.Concat(right).Concat(bottom)) { fixedD.Add(3 * n); fixedD.Add(3 * n + 1); fixedD.Add(3 * n + 2); }
        double[]? dts = deltaT != 0 ? [.. Enumerable.Repeat(deltaT, elems.Count)] : null;
        // Ứng suất trên MẶT thượng lưu (η = +1 ở j = nt − 1) và hạ lưu (η = −1 ở j = 0) tại tâm mặt mỗi phần tử (TL-10)
        int ElemOf(int i, int j, int k) => (k * nt + j) * na + i;
        var sol = hx.Solve(dts, loads, fixedD, samples: e => (e / na % nt) switch
        {
            0 when nt == 1 => [(0, -1, 0), (0, 1, 0)],
            0 => [(0, -1, 0)],
            var jj when jj == nt - 1 => [(0, 1, 0)],
            _ => [],
        });
        if (!sol.Info.Converged) return Fail(Lx.T("Bộ giải 3D không hội tụ – không phát hành kết quả (R07.3 T13)", "The 3D solver did not converge – no result issued (R07.3 T13)"), sol.Info);
        double Ur(int n) { var p = nodes[n]; var r = Math.Sqrt(p[0] * p[0] + p[1] * p[1]); return (sol.U[3 * n] * p[0] + sol.U[3 * n + 1] * p[1]) / r; }
        var mid = na / 2; var kc = nz / 2;
        // hoop[f][k, i], vert[f][k, i]: f = 0 hạ lưu, 1 thượng lưu; φ, z tại tâm mặt phần tử
        var hoopF = new[] { new double[nz, na], new double[nz, na] }; var vertF = new[] { new double[nz, na], new double[nz, na] };
        for (var k = 0; k < nz; k++) for (var i = 0; i < na; i++)
        {
            var ph = -th + 2 * th * (i + 0.5) / na; double s = Math.Sin(ph), co = Math.Cos(ph);
            for (var f = 0; f < 2; f++)
            {
                var e = ElemOf(i, f == 0 ? 0 : nt - 1, k);
                var sg = sol.SampleStress![e][nt == 1 ? f : 0]; // σx σy σz τxy
                hoopF[f][k, i] = sg[0] * co * co + sg[1] * s * s - 2 * sg[3] * s * co; // phương vòng t̂ = (cos φ, −sin φ, 0)
                vertF[f][k, i] = sg[2];
            }
        }
        // Cực trị đánh giá (TL-10): nội suy song tuyến tính giá trị tâm mặt tại LƯỚI ĐIỂM CHUẨN theo vị trí vật lý (φ, z) – cùng vị trí ở mọi cấp lưới
        // nên so sánh được – phủ vùng NGOÀI dải ngàm (vai θ·f, đáy H·f). Đỉnh trong dải ngàm (kỳ dị) chỉ để tham khảo.
        var bandPhi = th * FixedBandFraction; var bandZ = g.Height * FixedBandFraction;
        double Interp(double[,] v, double phi, double z)
        {
            var u = Math.Clamp((phi + th) / (2 * th) * na - 0.5, 0, na - 1); var w = Math.Clamp(z / g.Height * nz - 0.5, 0, nz - 1);
            int i0 = Math.Min((int)u, na - 2 < 0 ? 0 : na - 2), k0 = Math.Min((int)w, nz - 2 < 0 ? 0 : nz - 2);
            int i1 = Math.Min(i0 + 1, na - 1), k1 = Math.Min(k0 + 1, nz - 1); double a = u - i0, b = w - k0;
            return (1 - a) * (1 - b) * v[k0, i0] + a * (1 - b) * v[k0, i1] + (1 - a) * b * v[k1, i0] + a * b * v[k1, i1];
        }
        double hoopMinC = 0, hoopMaxT = 0, vertMaxT = 0, bHoopC = 0, bHoopT = 0, bVertT = 0;
        const int PhiPts = 32, ZPts = 16;
        for (var a = 0; a <= PhiPts; a++) for (var b = 0; b <= ZPts; b++)
        {
            var phi = -(th - bandPhi) + 2 * (th - bandPhi) * a / PhiPts; var z = bandZ + (g.Height - bandZ) * b / ZPts;
            for (var f = 0; f < 2; f++)
            {
                var hp = Interp(hoopF[f], phi, z); var vt = Interp(vertF[f], phi, z);
                hoopMinC = Math.Min(hoopMinC, hp); hoopMaxT = Math.Max(hoopMaxT, hp); vertMaxT = Math.Max(vertMaxT, vt);
            }
        }
        for (var k = 0; k < nz; k++) for (var i = 0; i < na; i++)
        {
            var phc = -th + 2 * th * (i + 0.5) / na; var zc = g.Height * (k + 0.5) / nz;
            if (!(th - Math.Abs(phc) < bandPhi || zc < bandZ)) continue;
            for (var f = 0; f < 2; f++) { bHoopC = Math.Min(bHoopC, hoopF[f][k, i]); bHoopT = Math.Max(bHoopT, hoopF[f][k, i]); bVertT = Math.Max(bVertT, vertF[f][k, i]); }
        }
        (double, double, double) Sum(IEnumerable<int> ns) { double x = 0, y = 0, z = 0; foreach (var n in ns) { x += sol.Reaction[3 * n]; y += sol.Reaction[3 * n + 1]; z += sol.Reaction[3 * n + 2]; } return (x, y, z); }
        var lt = Sum(left.Where(n => !bottom.Contains(n))); var rt = Sum(right.Where(n => !bottom.Contains(n)));
        var bz = bottom.Sum(n => sol.Reaction[3 * n + 2]);
        var pts = new List<double[]>(); var rd = new List<double>();
        for (var k = 0; k <= nz; k++) for (var i = 0; i <= na; i++) { var n = Id(i, nt, k); pts.Add(nodes[n]); rd.Add(Ur(n)); }
        return new(Ur(Id(mid, nt, kc)), Ur(Id(mid, nt, nz)), hoopMinC, hoopMaxT, vertMaxT, lt, rt, bz, sol.Info, ResultStatus.Valid,
            Lx.T("Giả thiết nền và vai cứng (ngàm) – chuyển vị thực tế lớn hơn khi nền biến dạng; dùng để so sánh xu thế và lực đẩy vai, không thay thẩm định thiết kế.", "Rigid (fixed) foundation and abutments assumed – real displacements are larger with a deformable foundation; use for trends and abutment thrust, not as a design review."),
            [.. pts], [.. rd]) { BoundaryPeak = (bHoopC, bHoopT, bVertT), MeshUsed = mesh };
    }

    private static Result Fail(string why, SolveInfo? info = null) =>
        new(double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, (0, 0, 0), (0, 0, 0), double.NaN, info ?? new(0, double.NaN, false),
            info is null ? ResultStatus.InsufficientData : ResultStatus.CalculationFailed, why, [], []);
}
