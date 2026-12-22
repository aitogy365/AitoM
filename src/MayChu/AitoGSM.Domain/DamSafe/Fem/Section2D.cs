using AitoGSM.Domain.Tools;
namespace AitoGSM.Domain.DamSafe.Fem;

/// <summary>Điều kiện biên nhiệt trên một cạnh đa giác: đối lưu h(T − T∞) (h W/m²K, T∞ °C), nhiệt độ áp đặt, hoặc cách nhiệt (null).</summary>
public sealed record ThermalBc(double? H = null, double? TInf = null, double? Fixed = null);

/// <summary>
/// FEM MẶT CẮT 2D (R07.3 TC-01 trường nhiệt, TC-03 ứng suất – mô hình vật lý; QĐ chủ dự án Q10 30/11/2026):
/// • Truyền nhiệt không ổn định ρc·∂T/∂t = ∇·(k∇T) + Q, phần tử tam giác tuyến tính, ma trận nhiệt dung tập trung, Euler lùi (ổn định vô điều kiện),
///   đối lưu biên −k∂T/∂n = h(T − T∞).
/// • Nhiệt – đàn hồi BIẾN DẠNG PHẲNG: σ = D(ε − ε₀), ε₀ = (1 + ν)·α·ΔT·[1, 1, 0] (biến dạng phẳng), σz = ν(σx + σy) − E·α·ΔT;
///   tải trọng bản thân, áp lực nước lên mặt thượng/hạ lưu (tải nút tương thích với áp lực tuyến tính), đáy ngàm.
/// Kiểm chứng: R07.3 T01 (nhiệt đồng nhất → không gradient), T02 (1D có nghiệm), T03 (cân bằng năng lượng), T04 (giãn nở tự do → σ = 0),
/// T05 (ngăn biến dạng → σ = −EαΔT/(1 − 2ν)), T13 (không hội tụ → không phát hành).
/// </summary>
public static class Section2D
{
    public sealed record ThermalMaterial(double K, double RhoC, double Q = 0); // W/mK, J/m³K, W/m³

    private static (double[] B, double[] C, double A) Grad(Mesh2D m, int e)
    {
        var t = m.Tri[e]; double x1 = m.X[t[0]], y1 = m.Y[t[0]], x2 = m.X[t[1]], y2 = m.Y[t[1]], x3 = m.X[t[2]], y3 = m.Y[t[2]];
        var a = 0.5 * ((x2 - x1) * (y3 - y1) - (x3 - x1) * (y2 - y1));
        return ([(y2 - y3) / (2 * a), (y3 - y1) / (2 * a), (y1 - y2) / (2 * a)], [(x3 - x2) / (2 * a), (x1 - x3) / (2 * a), (x2 - x1) / (2 * a)], a);
    }

    public sealed record ThermalStep(double TimeS, double[] T, double EnergyJ, double BoundaryHeatInJ, SolveInfo Info);

    /// <summary>
    /// Mô phỏng nhiệt từ T₀ qua các bước dt (giây). bc(cạnh đa giác, thời điểm) → điều kiện biên. Trả trạng thái các bước được chọn (mỗi saveEvery bước)
    /// kèm năng lượng tích trữ và nhiệt đi qua biên tích lũy (kiểm tra cân bằng năng lượng T03).
    /// </summary>
    public static List<ThermalStep> Transient(Mesh2D m, ThermalMaterial mat, double[] t0, double dt, int steps, Func<int, double, ThermalBc?> bc, int saveEvery = 1)
    {
        var n = m.Nodes; var T = (double[])t0.Clone();
        var cap = new double[n];
        for (var e = 0; e < m.Tri.Length; e++) { var a = m.Area(e); foreach (var i in m.Tri[e]) cap[i] += mat.RhoC * a / 3; }
        var outp = new List<ThermalStep>(); double qIn = 0;
        double Energy(double[] x) { double s = 0; for (var i = 0; i < n; i++) s += cap[i] * x[i]; return s; }
        for (var step = 1; step <= steps; step++)
        {
            var time = step * dt;
            var k = new SparseBuilder(n); var f = new double[n];
            for (var e = 0; e < m.Tri.Length; e++)
            {
                var (b, c, a) = Grad(m, e); var t = m.Tri[e];
                for (var i = 0; i < 3; i++)
                {
                    f[t[i]] += mat.Q * a / 3;
                    for (var j = 0; j < 3; j++) k.Add(t[i], t[j], mat.K * a * (b[i] * b[j] + c[i] * c[j]));
                }
            }
            for (var i = 0; i < n; i++) { k.Add(i, i, cap[i] / dt); f[i] += cap[i] / dt * T[i]; }
            var fixedT = new Dictionary<int, double>();
            var robin = new List<(int A, int B, double H, double TInf, double L)>();
            foreach (var (na, nb, edge) in m.Boundary)
            {
                var b = bc(edge, time); if (b is null) continue;
                var L = Math.Sqrt((m.X[nb] - m.X[na]) * (m.X[nb] - m.X[na]) + (m.Y[nb] - m.Y[na]) * (m.Y[nb] - m.Y[na]));
                if (b.Fixed is { } tf) { fixedT[na] = tf; fixedT[nb] = tf; continue; }
                if (b.H is { } h && b.TInf is { } ti)
                {
                    k.Add(na, na, h * L / 3); k.Add(nb, nb, h * L / 3); k.Add(na, nb, h * L / 6); k.Add(nb, na, h * L / 6);
                    f[na] += h * ti * L / 2; f[nb] += h * ti * L / 2; robin.Add((na, nb, h, ti, L));
                }
            }
            var src = mat.Q * m.Tri.Select((_, e) => m.Area(e)).Sum() * dt;
            if (fixedT.Count > 0) k.ApplyDirichlet(f, fixedT);
            var (x, info) = Solver.Cg(k.Build(), f, 1e-12, 0, T);
            // nhiệt qua biên đối lưu trong bước (tích phân trên T mới – Euler lùi)
            foreach (var (a, b, h, ti, L) in robin) qIn += dt * h * L * (ti - (x[a] + x[b]) / 2);
            qIn += src;
            T = x;
            if (step % saveEvery == 0 || step == steps) outp.Add(new(time, (double[])T.Clone(), Energy(T) - Energy(t0), qIn, info));
        }
        return outp;
    }

    /// <summary>Trọng tâm phần tử tam giác e (m).</summary>
    public static (double X, double Y) Centroid(Mesh2D m, int e)
    {
        var t = m.Tri[e];
        return ((m.X[t[0]] + m.X[t[1]] + m.X[t[2]]) / 3, (m.Y[t[0]] + m.Y[t[1]] + m.Y[t[2]]) / 3);
    }

    /// <summary>
    /// TL-01 (22/12/2026): làm trơn đại lượng THEO PHẦN TỬ (ứng suất CST) về NÚT bằng trung bình có trọng số diện tích các phần tử quanh nút.
    /// Báo cáo trước đây đọc mảng theo phần tử bằng chỉ số nút → sai vị trí và sai dấu ứng suất đáy.
    /// </summary>
    public static double[] NodalAverage(Mesh2D m, double[] elementValues)
    {
        if (elementValues.Length != m.Tri.Length) throw new ArgumentException("Mảng giá trị phải có đúng một phần tử cho mỗi tam giác.", nameof(elementValues));
        var sum = new double[m.Nodes]; var w = new double[m.Nodes];
        for (var e = 0; e < m.Tri.Length; e++)
        {
            var a = Math.Abs(m.Area(e)); if (!double.IsFinite(elementValues[e])) continue;
            foreach (var i in m.Tri[e]) { sum[i] += a * elementValues[e]; w[i] += a; }
        }
        return [.. Enumerable.Range(0, m.Nodes).Select(i => w[i] > 0 ? sum[i] / w[i] : double.NaN)];
    }

    public sealed record ElasticMaterial(double EPa, double Poisson, double AlphaPerC, double UnitWeight); // Pa, –, 1/°C, N/m³

    public sealed record StressResult(double[] Ux, double[] Uy, double[] Sx, double[] Sy, double[] Txy, double[] Sz, double[] S1, double[] S3, SolveInfo Info,
        string Status, string? Reason);

    /// <summary>
    /// Nhiệt – đàn hồi biến dạng phẳng. dT[nút] = thay đổi nhiệt độ so với trạng thái không ứng suất (°C; null = 0). Áp lực nước: waterUp/waterDown = cao
    /// mực nước (m, cùng hệ y với mặt cắt) tác dụng lên cạnh có pháp tuyến ngoài hướng −x / +x. Mặc định nút có y ≤ yBase bị ngàm; fixedNode(i) trả mặt nạ 1 = khóa x, 2 = khóa y.
    /// gravity: kể trọng lượng bản thân. Ứng suất tính theo PHẦN TỬ (dương = kéo, Pa).
    /// </summary>
    public static StressResult ThermoElastic(Mesh2D m, ElasticMaterial mat, double[]? dT, double? waterUp, double? waterDown, bool gravity, double gammaW = HangSo.GammaWNm3,
        double yBase = 0, Func<int, int>? fixedNode = null)
    {
        var n = m.Nodes; var dof = 2 * n;
        double E = mat.EPa, nu = mat.Poisson, f0 = E / ((1 + nu) * (1 - 2 * nu));
        var D = new[,] { { f0 * (1 - nu), f0 * nu, 0 }, { f0 * nu, f0 * (1 - nu), 0 }, { 0, 0, f0 * (1 - 2 * nu) / 2 } };
        var k = new SparseBuilder(dof); var f = new double[dof];
        double ElemDt(int e) => dT is null ? 0 : (dT[m.Tri[e][0]] + dT[m.Tri[e][1]] + dT[m.Tri[e][2]]) / 3;
        for (var e = 0; e < m.Tri.Length; e++)
        {
            var (b, c, a) = Grad(m, e); var t = m.Tri[e];
            var Bm = new double[3, 6];
            for (var i = 0; i < 3; i++) { Bm[0, 2 * i] = b[i]; Bm[1, 2 * i + 1] = c[i]; Bm[2, 2 * i] = c[i]; Bm[2, 2 * i + 1] = b[i]; }
            var db = new double[3, 6];
            for (var r = 0; r < 3; r++) for (var q = 0; q < 6; q++) for (var s = 0; s < 3; s++) db[r, q] += D[r, s] * Bm[s, q];
            for (var p = 0; p < 6; p++)
                for (var q = 0; q < 6; q++)
                {
                    double v = 0; for (var r = 0; r < 3; r++) v += Bm[r, p] * db[r, q];
                    k.Add(2 * t[p / 2] + p % 2, 2 * t[q / 2] + q % 2, v * a);
                }
            var e0 = (1 + nu) * mat.AlphaPerC * ElemDt(e);
            if (e0 != 0)
                for (var p = 0; p < 6; p++) { var q0 = D[0, 0] * e0 + D[0, 1] * e0; var q1 = D[1, 0] * e0 + D[1, 1] * e0; f[2 * t[p / 2] + p % 2] += a * (Bm[0, p] * q0 + Bm[1, p] * q1); }
            if (gravity) foreach (var i in t) f[2 * i + 1] -= mat.UnitWeight * a / 3;
        }
        foreach (var (na, nb, _) in m.Boundary)
        {
            double xa = m.X[na], ya = m.Y[na], xb = m.X[nb], yb = m.Y[nb]; double dx = xb - xa, dy = yb - ya, L = Math.Sqrt(dx * dx + dy * dy); if (L == 0) continue;
            double nx = dy / L, ny = -dx / L; // pháp tuyến ngoài
            double? level = nx < -1e-9 ? waterUp : nx > 1e-9 ? waterDown : null; if (level is not { } wl) continue;
            double pa = gammaW * Math.Max(0, wl - ya), pb = gammaW * Math.Max(0, wl - yb);
            if (pa == 0 && pb == 0) continue;
            double fa = L / 6 * (2 * pa + pb), fb = L / 6 * (pa + 2 * pb);
            f[2 * na] -= fa * nx; f[2 * na + 1] -= fa * ny; f[2 * nb] -= fb * nx; f[2 * nb + 1] -= fb * ny;
        }
        var fix = new Dictionary<int, double>();
        for (var i = 0; i < n; i++)
        {
            var mask = fixedNode?.Invoke(i) ?? (m.Y[i] <= yBase + 1e-9 ? 3 : 0); // 1 = khóa x, 2 = khóa y
            if ((mask & 1) != 0) fix[2 * i] = 0;
            if ((mask & 2) != 0) fix[2 * i + 1] = 0;
        }
        if (fix.Count == 0) return new([], [], [], [], [], [], [], [], new(0, double.NaN, false), ResultStatus.ModelInvalid, Lx.T("Không có nút ngàm – hệ biến hình", "No fixed nodes – the system is a mechanism"));
        k.ApplyDirichlet(f, fix);
        var (u, info) = Solver.Cg(k.Build(), f, 1e-11);
        var ne = m.Tri.Length; double[] sx = new double[ne], sy = new double[ne], txy = new double[ne], sz = new double[ne], s1 = new double[ne], s3 = new double[ne];
        for (var e = 0; e < ne; e++)
        {
            var (b, c, _) = Grad(m, e); var t = m.Tri[e];
            double ex = 0, ey = 0, gxy = 0;
            for (var i = 0; i < 3; i++) { ex += b[i] * u[2 * t[i]]; ey += c[i] * u[2 * t[i] + 1]; gxy += c[i] * u[2 * t[i]] + b[i] * u[2 * t[i] + 1]; }
            var e0 = (1 + nu) * mat.AlphaPerC * ElemDt(e);
            ex -= e0; ey -= e0;
            sx[e] = D[0, 0] * ex + D[0, 1] * ey; sy[e] = D[1, 0] * ex + D[1, 1] * ey; txy[e] = D[2, 2] * gxy;
            sz[e] = nu * (sx[e] + sy[e]) - E * mat.AlphaPerC * ElemDt(e);
            var cc = (sx[e] + sy[e]) / 2; var rr = Math.Sqrt((sx[e] - sy[e]) * (sx[e] - sy[e]) / 4 + txy[e] * txy[e]);
            s1[e] = cc + rr; s3[e] = cc - rr;
        }
        return new([.. Enumerable.Range(0, n).Select(i => u[2 * i])], [.. Enumerable.Range(0, n).Select(i => u[2 * i + 1])], sx, sy, txy, sz, s1, s3, info,
            info.Converged ? ResultStatus.Valid : ResultStatus.CalculationFailed, info.Converged ? null : Lx.T("Bộ giải không hội tụ – không phát hành kết quả (R07.3 T13)", "The solver did not converge – no result issued (R07.3 T13)"));
    }
}
