namespace AitoGSM.Domain.DamSafe.Fem;

/// <summary>Ma trận thưa ĐỐI XỨNG lắp ghép theo hàng (khóa cột → giá trị), đổi sang CSR để giải bằng Gradient liên hợp + tiền điều kiện Jacobi.</summary>
public sealed class SparseBuilder(int n)
{
    private readonly Dictionary<int, double>[] _rows = [.. Enumerable.Range(0, n).Select(_ => new Dictionary<int, double>())];
    public int N => n;
    public void Add(int i, int j, double v) { if (v == 0) return; var r = _rows[i]; r[j] = r.TryGetValue(j, out var o) ? o + v : v; }
    public double Get(int i, int j) => _rows[i].TryGetValue(j, out var v) ? v : 0;

    /// <summary>Điều kiện Dirichlet giữ đối xứng: f_i −= K_ij·u_j cho mọi i, rồi xóa hàng/cột j và đặt K_jj = 1, f_j = u_j.</summary>
    public void ApplyDirichlet(double[] f, IReadOnlyDictionary<int, double> fixedDofs)
    {
        foreach (var (j, uj) in fixedDofs)
        {
            foreach (var (i, kij) in _rows[j]) // đối xứng: cột j có cùng các phần tử với hàng j
            {
                if (i == j || fixedDofs.ContainsKey(i)) continue;
                f[i] -= kij * uj;
                _rows[i].Remove(j);
            }
        }
        foreach (var (j, uj) in fixedDofs) { _rows[j].Clear(); _rows[j][j] = 1; f[j] = uj; }
    }

    public Csr Build()
    {
        var ptr = new int[n + 1]; var nnz = 0;
        for (var i = 0; i < n; i++) { ptr[i] = nnz; nnz += _rows[i].Count; }
        ptr[n] = nnz;
        var col = new int[nnz]; var val = new double[nnz]; var diag = new double[n];
        for (var i = 0; i < n; i++)
        {
            var k = ptr[i];
            foreach (var (j, v) in _rows[i].OrderBy(e => e.Key)) { col[k] = j; val[k] = v; if (j == i) diag[i] = v; k++; }
        }
        return new Csr(n, ptr, col, val, diag);
    }
}

public sealed record Csr(int N, int[] Ptr, int[] Col, double[] Val, double[] Diag)
{
    public void Mul(double[] x, double[] y)
    {
        for (var i = 0; i < N; i++) { double s = 0; for (var k = Ptr[i]; k < Ptr[i + 1]; k++) s += Val[k] * x[Col[k]]; y[i] = s; }
    }
}

public sealed record SolveInfo(int Iterations, double RelativeResidual, bool Converged);

public static class Solver
{
    /// <summary>Gradient liên hợp có tiền điều kiện Jacobi (ma trận đối xứng xác định dương).</summary>
    public static (double[] X, SolveInfo Info) Cg(Csr a, double[] b, double tol = 1e-10, int maxIter = 0, double[]? x0 = null)
    {
        var n = a.N; maxIter = maxIter > 0 ? maxIter : Math.Max(2000, 10 * n);
        var x = x0 is null ? new double[n] : (double[])x0.Clone();
        var r = new double[n]; var z = new double[n]; var p = new double[n]; var ap = new double[n];
        a.Mul(x, ap); for (var i = 0; i < n; i++) r[i] = b[i] - ap[i];
        var bn = Math.Sqrt(Dot(b, b)); if (bn == 0) return (x, new(0, 0, true));
        for (var i = 0; i < n; i++) { z[i] = a.Diag[i] != 0 ? r[i] / a.Diag[i] : r[i]; p[i] = z[i]; }
        var rz = Dot(r, z);
        for (var it = 1; it <= maxIter; it++)
        {
            AitoGSM.Domain.Tools.ToolBudget.Check(); // TR-07
            a.Mul(p, ap); var alpha = rz / Dot(p, ap);
            for (var i = 0; i < n; i++) { x[i] += alpha * p[i]; r[i] -= alpha * ap[i]; }
            var rn = Math.Sqrt(Dot(r, r)) / bn;
            if (rn < tol) return (x, new(it, rn, true));
            for (var i = 0; i < n; i++) z[i] = a.Diag[i] != 0 ? r[i] / a.Diag[i] : r[i];
            var rz2 = Dot(r, z); var beta = rz2 / rz; rz = rz2;
            for (var i = 0; i < n; i++) p[i] = z[i] + beta * p[i];
        }
        return (x, new(maxIter, Math.Sqrt(Dot(r, r)) / bn, false));
    }

    public static double Dot(double[] a, double[] b) { double s = 0; for (var i = 0; i < a.Length; i++) s += a[i] * b[i]; return s; }
}
