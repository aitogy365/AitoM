namespace AitoGSM.Domain.Tools;

/// <summary>
/// Hệ phương trình chuẩn thưa đối xứng xác định dương lưu dạng bao (envelope / skyline) – dùng cho lưới lớn (chủ dự án 28/11/2026: lưới mặt bằng
/// 2 666 trị đo vượt trần 1 500 vì nghiệm đặc O(u³)). Ẩn được nhóm theo "nút" (mỗi điểm = 2 ẩn X, Y) và sắp xếp lại bằng Cuthill–McKee ngược để
/// bề rộng băng nhỏ; phân tích Cholesky trong bao và tính các phần tử của ma trận nghịch đảo NẰM TRONG BAO bằng truy hồi Takahashi
/// (đủ cho sai số điểm và sai số tương hỗ giữa các điểm có trị đo chung). Chi phí ≈ Σ bᵢ² thay vì u³.
/// </summary>
public sealed class EnvelopeSpd
{
    private readonly int _n;
    private readonly int[] _first;          // cột đầu tiên trong bao của hàng i (thứ tự mới)
    private readonly double[][] _a;         // hàng i: phần tử (i, first..i)
    private readonly int[] _perm;           // thứ tự mới → ẩn cũ
    private readonly int[] _inv;            // ẩn cũ → thứ tự mới
    private double[][]? _z;                 // phần tử nghịch đảo trong bao (sau SelectedInverse)
    private bool _factored;

    public int Size => _n;
    public long EnvelopeSize { get; }

    /// <param name="nodes">Số nút; nút k gồm các ẩn k·dim … k·dim + dim − 1.</param>
    /// <param name="dim">Số ẩn mỗi nút.</param>
    /// <param name="edges">Cặp nút có phần tử khác 0 trong ma trận (trị đo chung, ràng buộc).</param>
    public EnvelopeSpd(int nodes, int dim, IEnumerable<(int A, int B)> edges)
    {
        var adj = new List<int>[nodes];
        for (var i = 0; i < nodes; i++) adj[i] = [];
        foreach (var (a, b) in edges)
        {
            if (a == b) continue;
            adj[a].Add(b); adj[b].Add(a);
        }
        for (var i = 0; i < nodes; i++) adj[i] = adj[i].Distinct().ToList();
        var order = Rcm(adj);
        var pos = new int[nodes];
        for (var i = 0; i < nodes; i++) pos[order[i]] = i;
        _n = nodes * dim;
        _perm = new int[_n]; _inv = new int[_n]; _first = new int[_n]; _a = new double[_n][];
        long size = 0;
        for (var k = 0; k < nodes; k++)
        {
            var node = order[k];
            var fNode = adj[node].Count == 0 ? k : Math.Min(k, adj[node].Min(x => pos[x]));
            for (var d = 0; d < dim; d++)
            {
                var i = k * dim + d;
                _perm[i] = node * dim + d; _inv[node * dim + d] = i;
                _first[i] = fNode * dim;
                _a[i] = new double[i - _first[i] + 1];
                size += _a[i].Length;
            }
        }
        EnvelopeSize = size;
    }

    public void Clear() { foreach (var r in _a) Array.Clear(r); _z = null; _factored = false; }

    /// <summary>Cộng v vào phần tử (i, j) và (j, i) – chỉ số ẩn cũ; i ≠ j chỉ gọi một lần cho mỗi cặp không thứ tự (hoặc gọi cả hai chiều với v/2).</summary>
    public void Add(int i, int j, double v)
    {
        int a = _inv[i], b = _inv[j];
        if (a < b) (a, b) = (b, a);
        var off = b - _first[a];
        if (off < 0) throw new InvalidOperationException("Phần tử nằm ngoài bao – thiếu cạnh đồ thị.");
        _a[a][off] += v;
    }

    /// <summary>Phân tích Cholesky tại chỗ. Trả về chỉ số ẩn cũ đầu tiên có trụ quá nhỏ (suy biến), hoặc −1.</summary>
    public int Factor(double relTol = 1e-11)
    {
        for (var i = 0; i < _n; i++)
        {
            if ((i & 63) == 0) ToolBudget.Check(); // TR-07
            var ri = _a[i]; var fi = _first[i];
            for (var j = fi; j <= i; j++)
            {
                var rj = _a[j]; var fj = _first[j];
                var k0 = Math.Max(fi, fj);
                var s = ri[j - fi];
                int oi = k0 - fi, oj = k0 - fj, cnt = j - k0;
                for (var t = 0; t < cnt; t++) s -= ri[oi + t] * rj[oj + t];
                if (j < i) ri[j - fi] = s / rj[j - fj];
                else
                {
                    var diag = ri[i - fi];
                    if (!(s > relTol * Math.Abs(diag)) || !(s > 1e-300)) return _perm[i];
                    ri[i - fi] = Math.Sqrt(s);
                }
            }
        }
        _factored = true;
        return -1;
    }

    /// <summary>Giải N·x = b (b, x theo chỉ số ẩn cũ) sau Factor.</summary>
    public double[] Solve(double[] b)
    {
        if (!_factored) throw new InvalidOperationException("Chưa phân tích.");
        var y = new double[_n];
        for (var i = 0; i < _n; i++) y[i] = b[_perm[i]];
        for (var i = 0; i < _n; i++)
        {
            var ri = _a[i]; var fi = _first[i];
            var s = y[i];
            for (var k = fi; k < i; k++) s -= ri[k - fi] * y[k];
            y[i] = s / ri[i - fi];
        }
        for (var i = _n - 1; i >= 0; i--)
        {
            var ri = _a[i]; var fi = _first[i];
            var yi = y[i] / ri[i - fi];
            y[i] = yi;
            for (var k = fi; k < i; k++) y[k] -= ri[k - fi] * yi;
        }
        var x = new double[_n];
        for (var i = 0; i < _n; i++) x[_perm[i]] = y[i];
        return x;
    }

    /// <summary>Tính mọi phần tử của N⁻¹ nằm trong bao (truy hồi Takahashi): Z_ii = 1/L_ii² − (1/L_ii)·Σ L_ki·Z_ki; Z_ji = −(1/L_ii)·Σ L_ki·Z_kj.</summary>
    public void SelectedInverse()
    {
        if (!_factored) throw new InvalidOperationException("Chưa phân tích.");
        var z = new double[_n][];
        for (var i = 0; i < _n; i++) z[i] = new double[_a[i].Length];
        // cấu trúc cột: K_i = {k > i : first[k] ≤ i}
        var cols = new List<int>[_n];
        for (var i = 0; i < _n; i++) cols[i] = [];
        for (var k = 0; k < _n; k++) for (var i = _first[k]; i < k; i++) cols[i].Add(k);
        double Z(int r, int c) { if (r < c) (r, c) = (c, r); return z[r][c - _first[r]]; }
        for (var i = _n - 1; i >= 0; i--)
        {
            var lii = _a[i][i - _first[i]];
            var ki = cols[i];
            // Z_ji cho j ∈ K_i (j > i) – lấy từ hàng lớn hơn đã tính xong
            foreach (var j in ki)
            {
                double s = 0;
                foreach (var k in ki) s += _a[k][i - _first[k]] * Z(k, j);
                z[j][i - _first[j]] = -s / lii;
            }
            double sd = 0;
            foreach (var k in ki) sd += _a[k][i - _first[k]] * z[k][i - _first[k]];
            z[i][i - _first[i]] = 1 / (lii * lii) - sd / lii;
        }
        _z = z;
    }

    /// <summary>Phần tử (i, j) của N⁻¹ (chỉ số ẩn cũ); NaN nếu nằm ngoài bao.</summary>
    public double Inverse(int i, int j)
    {
        if (_z is null) throw new InvalidOperationException("Chưa tính nghịch đảo.");
        int a = _inv[i], b = _inv[j];
        if (a < b) (a, b) = (b, a);
        var off = b - _first[a];
        return off < 0 ? double.NaN : _z[a][off];
    }

    /// <summary>Cuthill–McKee ngược; mỗi thành phần liên thông bắt đầu từ nút gần ngoại biên (nút xa nhất của BFS, lặp 2 lần).</summary>
    private static int[] Rcm(List<int>[] adj)
    {
        var n = adj.Length;
        var seen = new bool[n];
        var order = new List<int>(n);
        var deg = adj.Select(a => a.Count).ToArray();
        for (var s0 = 0; s0 < n; s0++)
        {
            if (seen[s0]) continue;
            var comp = Bfs(adj, s0);
            var start = comp.MinBy(x => deg[x]);
            for (var t = 0; t < 2; t++) start = Bfs(adj, start)[^1];
            var q = new Queue<int>(); q.Enqueue(start); seen[start] = true;
            var part = new List<int>();
            while (q.Count > 0)
            {
                var v = q.Dequeue(); part.Add(v);
                foreach (var w in adj[v].Where(w => !seen[w]).OrderBy(w => deg[w])) { seen[w] = true; q.Enqueue(w); }
            }
            part.Reverse();
            order.AddRange(part);
        }
        return [.. order];
    }

    private static List<int> Bfs(List<int>[] adj, int s)
    {
        var seen = new HashSet<int> { s }; var q = new Queue<int>(); q.Enqueue(s); var outp = new List<int>();
        while (q.Count > 0)
        {
            var v = q.Dequeue(); outp.Add(v);
            foreach (var w in adj[v]) if (seen.Add(w)) q.Enqueue(w);
        }
        return outp;
    }
}
