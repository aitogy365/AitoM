using AitoGSM.Domain.Tools;

namespace AitoGSM.Domain.Forecast;

/// <summary>
/// Dữ liệu chuỗi đều cho mô hình học máy (M03–M07): lưới bước = khoảng đo trung vị (chuỗi dẫn xuất); chuẩn hóa CHỈ theo tập huấn luyện
/// (SP M03 "chuẩn hóa chỉ trên tập huấn luyện"); đặc trưng tại bước τ: y(τ−1..τ−p) và điều khiển d(τ..τ−q) – không rò rỉ tương lai
/// (điều khiển tại τ là kịch bản đã biết khi dự báo). Dự báo đệ quy.
/// </summary>
public sealed class LagData
{
    public required List<double?> Y { get; init; }
    public required Dictionary<string, List<double?>> X { get; init; }
    public required int Step { get; init; }
    public required DateTimeOffset Day0 { get; init; }
    public required int Off { get; init; }
    public required double YMean { get; init; }
    public required double YStd { get; init; }
    public required Dictionary<string, (double M, double S)> XNorm { get; init; }
    public required string[] Drivers { get; init; }

    public static LagData Build(SeriesSet data, DateTimeOffset origin, IReadOnlyList<string> drivers, int maxLag)
    {
        var y0 = Align.Clean(data.Y.Where(p => p.T <= origin));
        if (y0.Count < 20) throw new ForecastException("INSUFFICIENT_DATA", Lx.T("Mô hình học máy cần ≥ 20 lần đo.", "ML models need ≥ 20 readings."));
        var st = Align.MedianStepDays(y0); var from = y0[0].T; var to = y0[^1].T; var off = maxLag + 2;
        var yd = Align.Grid(y0, from, to, st);
        var xd = new Dictionary<string, List<double?>>(); var xn = new Dictionary<string, (double, double)>();
        foreach (var d in drivers)
        {
            if (!data.Drivers.TryGetValue(d, out var s)) throw new ForecastException("MISSING_DRIVER", Lx.T($"Thiếu chuỗi điều khiển {d}.", $"Missing driver series {d}."));
            var g = Align.Grid(Align.Clean(s), from.AddDays(-off * st), to, st).Select(p => p.V).ToList();
            var vals = g.Where(v => v is not null).Select(v => v!.Value).ToList();
            if (vals.Count < 5) throw new ForecastException("MISSING_DRIVER", Lx.T($"Chuỗi {d} quá ít số liệu.", $"Series {d} has too little data."));
            var m = vals.Average(); var sd = Math.Sqrt(vals.Sum(v => (v - m) * (v - m)) / vals.Count); xn[d] = (m, sd > 1e-12 ? sd : 1); xd[d] = g;
        }
        var yv = yd.Where(p => p.V is not null).Select(p => p.V!.Value).ToList();
        var ym = yv.Average(); var ys = Math.Sqrt(yv.Sum(v => (v - ym) * (v - ym)) / yv.Count);
        return new LagData { Y = [.. yd.Select(p => p.V)], X = xd, Step = st, Day0 = new DateTimeOffset(from.UtcDateTime.Date, TimeSpan.Zero), Off = off, YMean = ym, YStd = ys > 1e-12 ? ys : 1, XNorm = xn, Drivers = [.. drivers] };
    }

    public double Ny(double v) => (v - YMean) / YStd;
    public double Dy(double z) => z * YStd + YMean;
    public double? Nx(string d, int t) { var k = t + Off; var l = X[d]; return k >= 0 && k < l.Count && l[k] is { } v ? (v - XNorm[d].M) / XNorm[d].S : null; }
    public int Index(DateTimeOffset t) => (int)Math.Floor((t - Day0).TotalDays / Step);

    /// <summary>Đặc trưng phẳng tại τ (p trễ y, q+1 trễ điều khiển); null nếu thiếu.</summary>
    public double[]? Features(IReadOnlyList<double?> y, int tau, int p, int q, Func<string, int, double?> x)
    {
        var f = new List<double>(p + Drivers.Length * (q + 1));
        for (var i = 1; i <= p; i++) { if (tau - i < 0 || y[tau - i] is not { } v) return null; f.Add(Ny(v)); }
        foreach (var d in Drivers) for (var j = 0; j <= q; j++) { if (x(d, tau - j) is not { } v) return null; f.Add(v); }
        return [.. f];
    }
}

/// <summary>Mô hình học máy chung: đặc trưng trễ → y chuẩn hóa; dự báo đệ quy với điều khiển từ kịch bản.</summary>
public abstract class LagModel
{
    protected abstract string Code { get; }
    protected virtual int P => 3;
    protected virtual int Q => 3;
    protected abstract Func<double[], double> Train(List<double[]> xs, List<double> ys, List<string> notes, int seed);

    public ModelFitter Fitter(IReadOnlyList<string> drivers, int seed = 7) => (data, origin) => Fit(data, origin, drivers, seed);

    public IFittedModel Fit(SeriesSet data, DateTimeOffset origin, IReadOnlyList<string> drivers, int seed = 7)
    {
        var ld = LagData.Build(data, origin, drivers, Math.Max(P, Q));
        var xs = new List<double[]>(); var ys = new List<double>();
        for (var t = 0; t < ld.Y.Count; t++)
        {
            if (ld.Y[t] is not { } yt) continue;
            var f = ld.Features(ld.Y, t, P, Q, ld.Nx);
            if (f is null) continue;
            xs.Add(f); ys.Add(ld.Ny(yt));
        }
        if (xs.Count < 15) throw new ForecastException("INSUFFICIENT_DATA", Lx.T("Không đủ bước liên tục để huấn luyện.", "Not enough consecutive steps to train."));
        var notes = new List<string> { Lx.T($"{Code}: {xs.Count} mẫu huấn luyện, bước {ld.Step} ngày (chuỗi dẫn xuất), {P} trễ y, {Q + 1} trễ điều khiển; chuẩn hóa theo tập huấn luyện.",
            $"{Code}: {xs.Count} training samples, step {ld.Step} days (derived series), {P} y lags, {Q + 1} driver lags; normalised on the training set.") };
        var f0 = Train(xs, ys, notes, seed);
        var pred = xs.Select(f0).ToList();
        var sse = ys.Select((v, i) => (v - pred[i]) * (v - pred[i])).Sum();
        var sigma = Math.Sqrt(sse / xs.Count) * ld.YStd;
        var r2 = LinAlg.R2(ys, pred);
        var yRaw = Align.Clean(data.Y.Where(p => p.T <= origin));
        var last = ld.Y.Count - 1;
        double[] F(IReadOnlyList<DateTimeOffset> times, Scenario sc)
        {
            var maxT = times.Count == 0 ? last : Math.Max(last, times.Max(ld.Index));
            var yy = new List<double?>(ld.Y); while (yy.Count <= maxT) yy.Add(null);
            double? X(string d, int t) => t <= last ? ld.Nx(d, t) : sc(d, ld.Day0.AddDays(t * ld.Step + ld.Step / 2.0)) is { } v ? (v - ld.XNorm[d].M) / ld.XNorm[d].S
                : throw new ForecastException("MISSING_DRIVER", Lx.T($"Kịch bản thiếu {d}.", $"The scenario lacks {d}."));
            // điền tiến một lần các bước thiếu trong quá khứ (chỉ để làm trễ cho dự báo đệ quy)
            double? lastV = null; for (var i = 0; i <= last; i++) { if (yy[i] is { } v) lastV = v; else yy[i] = lastV; }
            for (var t = last + 1; t <= maxT; t++)
            {
                var f = ld.Features(yy, t, P, Q, X) ?? throw new ForecastException("INSUFFICIENT_DATA", Lx.T("Thiếu lịch sử để dự báo đệ quy.", "Missing history for recursive forecasting."));
                yy[t] = ld.Dy(f0(f));
            }
            return [.. times.Select(t => { var i = ld.Index(t); return i <= last ? yRaw[^1].V!.Value : yy[i]!.Value; })];
        }
        return new Fitted(Code, yRaw[^1].T, yRaw[^1].V!.Value, [("n", xs.Count), ("bước (ngày)", ld.Step)], sigma, r2, xs.Count, notes, drivers, F);
    }
}

// ============================================================ M03 – Gaussian Process
/// <summary>GPR nhân RBF đẳng hướng trên đặc trưng chuẩn hóa; σf² = 1 (y chuẩn hóa), ℓ và σn² chọn theo log-likelihood biên (lưới). ≤ 400 mẫu gần nhất.</summary>
public sealed class Gpr : LagModel
{
    public const string Name = "GPR";
    protected override string Code => Name;
    protected override Func<double[], double> Train(List<double[]> xs, List<double> ys, List<string> notes, int seed)
    {
        if (xs.Count > 400) { xs = xs.Skip(xs.Count - 400).ToList(); ys = ys.Skip(ys.Count - 400).ToList(); notes.Add(Lx.T("GPR dùng 400 mẫu gần nhất.", "GPR uses the latest 400 samples.")); }
        var n = xs.Count; var best = (Ll: double.MinValue, L: 1.0, Sn: 0.1, Alpha: Array.Empty<double>());
        foreach (var l in new[] { 0.5, 1, 2, 4, 8 })
            foreach (var sn in new[] { 0.005, 0.02, 0.08, 0.3 })
            {
                AitoGSM.Domain.Tools.ToolBudget.Check(); // TR-07
                var k = new double[n, n];
                for (var i = 0; i < n; i++) for (var j = 0; j <= i; j++) { var v = Rbf(xs[i], xs[j], l) + (i == j ? sn : 0); k[i, j] = v; k[j, i] = v; }
                var ch = Chol(k, n); if (ch is null) continue;
                var alpha = Solve(ch, [.. ys], n);
                double ll = -0.5 * ys.Select((v, i) => v * alpha[i]).Sum();
                for (var i = 0; i < n; i++) ll -= Math.Log(ch[i, i]);
                if (ll > best.Ll) best = (ll, l, sn, alpha);
            }
        if (best.Alpha.Length == 0) throw new ForecastException("MODEL_NOT_APPLICABLE", "GPR");
        notes.Add(Lx.T($"Nhân RBF: ℓ = {best.L}, σn² = {best.Sn} (log-likelihood biên lớn nhất).", $"RBF kernel: ℓ = {best.L}, σn² = {best.Sn} (max marginal likelihood)."));
        var X = xs; var a = best.Alpha; var ll2 = best.L;
        return f => { double s = 0; for (var i = 0; i < X.Count; i++) s += a[i] * Rbf(f, X[i], ll2); return s; };
    }
    private static double Rbf(double[] a, double[] b, double l) { double d = 0; for (var i = 0; i < a.Length; i++) d += (a[i] - b[i]) * (a[i] - b[i]); return Math.Exp(-d / (2 * l * l)); }
    internal static double[,]? Chol(double[,] a, int n)
    {
        var l = new double[n, n];
        for (var i = 0; i < n; i++)
            for (var j = 0; j <= i; j++)
            {
                var s = a[i, j]; for (var k = 0; k < j; k++) s -= l[i, k] * l[j, k];
                if (i == j) { if (s <= 1e-12) return null; l[i, i] = Math.Sqrt(s); } else l[i, j] = s / l[j, j];
            }
        return l;
    }
    internal static double[] Solve(double[,] l, double[] b, int n)
    {
        var y = new double[n];
        for (var i = 0; i < n; i++) { var s = b[i]; for (var k = 0; k < i; k++) s -= l[i, k] * y[k]; y[i] = s / l[i, i]; }
        var x = new double[n];
        for (var i = n - 1; i >= 0; i--) { var s = y[i]; for (var k = i + 1; k < n; k++) s -= l[k, i] * x[k]; x[i] = s / l[i, i]; }
        return x;
    }
}

// ============================================================ M04/M05 – Gradient Boosting (kiểu XGBoost / LightGBM)
/// <summary>Tăng cường gradient cây hồi quy (bình phương): 200 cây sâu 3, tốc độ 0,05, lá ≥ 5 mẫu, điểm cắt theo phân vị (20) – thuật toán kiểu XGBoost/LightGBM, viết thuần C#.</summary>
public sealed class Gbt : LagModel
{
    public const string Name = "XGBOOST";
    protected override string Code => Name;
    private sealed record Node(int F, double Th, Node? L, Node? R, double V);
    protected override Func<double[], double> Train(List<double[]> xs, List<double> ys, List<string> notes, int seed)
    {
        const int trees = 200, depth = 3, minLeaf = 5; const double lr = 0.05;
        var n = xs.Count; var m = xs[0].Length; var f0 = ys.Average(); var pred = Enumerable.Repeat(f0, n).ToArray();
        var cuts = Enumerable.Range(0, m).Select(j => { var v = xs.Select(x => x[j]).Order().ToList(); return Enumerable.Range(1, 19).Select(k => v[k * (v.Count - 1) / 20]).Distinct().ToArray(); }).ToArray();
        var forest = new List<Node>();
        Node Grow(int[] idx, double[] r, int d)
        {
            var mean = idx.Average(i => r[i]);
            if (d == 0 || idx.Length < 2 * minLeaf) return new Node(-1, 0, null, null, mean);
            double bestGain = 0; int bf = -1; double bt = 0;
            var tot = idx.Sum(i => r[i]);
            for (var j = 0; j < m; j++)
                foreach (var th in cuts[j])
                {
                    double sl = 0; int nl = 0;
                    foreach (var i in idx) if (xs[i][j] <= th) { sl += r[i]; nl++; }
                    var nr = idx.Length - nl; if (nl < minLeaf || nr < minLeaf) continue;
                    var gain = sl * sl / nl + (tot - sl) * (tot - sl) / nr - tot * tot / idx.Length;
                    if (gain > bestGain) { bestGain = gain; bf = j; bt = th; }
                }
            if (bf < 0) return new Node(-1, 0, null, null, mean);
            return new Node(bf, bt, Grow([.. idx.Where(i => xs[i][bf] <= bt)], r, d - 1), Grow([.. idx.Where(i => xs[i][bf] > bt)], r, d - 1), mean);
        }
        static double Eval(Node nd, double[] x) { while (nd.F >= 0) nd = x[nd.F] <= nd.Th ? nd.L! : nd.R!; return nd.V; }
        var all = Enumerable.Range(0, n).ToArray();
        for (var t = 0; t < trees; t++)
        {
            AitoGSM.Domain.Tools.ToolBudget.Check(); // TR-07
            var r = ys.Select((v, i) => v - pred[i]).ToArray();
            var tree = Grow(all, r, depth); forest.Add(tree);
            for (var i = 0; i < n; i++) pred[i] += lr * Eval(tree, xs[i]);
        }
        notes.Add(Lx.T($"{trees} cây, sâu {depth}, tốc độ học {lr}, lá ≥ {minLeaf} mẫu.", $"{trees} trees, depth {depth}, learning rate {lr}, leaves ≥ {minLeaf} samples."));
        return x => f0 + lr * forest.Sum(tr => Eval(tr, x));
    }
}

// ============================================================ Đạo hàm tự động (tape) cho mạng nơ-ron thu nhỏ
public sealed class Tape
{
    private readonly List<double> _v = new(1 << 16), _g = new(1 << 16);
    private readonly List<(byte Op, int A, int B)> _ops = new(1 << 16);
    public int Count => _v.Count;
    public double V(int i) => _v[i];
    public double G(int i) => _g[i];
    public void Reset() { _v.Clear(); _g.Clear(); _ops.Clear(); }
    private int Push(double v, byte op, int a, int b) { _v.Add(v); _g.Add(0); _ops.Add((op, a, b)); return _v.Count - 1; }
    public int Leaf(double v) => Push(v, 0, -1, -1);
    public int Add(int a, int b) => Push(_v[a] + _v[b], 1, a, b);
    public int Sub(int a, int b) => Push(_v[a] - _v[b], 2, a, b);
    public int Mul(int a, int b) => Push(_v[a] * _v[b], 3, a, b);
    public int Tanh(int a) => Push(Math.Tanh(_v[a]), 4, a, -1);
    public int Sig(int a) => Push(1 / (1 + Math.Exp(-_v[a])), 5, a, -1);
    public int Exp(int a) => Push(Math.Exp(Math.Min(50, _v[a])), 6, a, -1);
    public int Div(int a, int b) => Push(_v[a] / _v[b], 7, a, b);
    public int Scale(int a, double c) => Mul(a, Leaf(c));
    public int Sum(IEnumerable<int> xs) { int? s = null; foreach (var x in xs) s = s is null ? x : Add(s.Value, x); return s ?? Leaf(0); }
    public int Dot(int[] a, int[] b) { var s = Mul(a[0], b[0]); for (var i = 1; i < a.Length; i++) s = Add(s, Mul(a[i], b[i])); return s; }
    public void Backward(int o)
    {
        _g[o] = 1;
        for (var i = o; i >= 0; i--)
        {
            var (op, a, b) = _ops[i]; var g = _g[i]; if (g == 0) continue;
            switch (op)
            {
                case 1: _g[a] += g; _g[b] += g; break;
                case 2: _g[a] += g; _g[b] -= g; break;
                case 3: _g[a] += g * _v[b]; _g[b] += g * _v[a]; break;
                case 4: _g[a] += g * (1 - _v[i] * _v[i]); break;
                case 5: _g[a] += g * _v[i] * (1 - _v[i]); break;
                case 6: _g[a] += g * _v[i]; break;
                case 7: _g[a] += g / _v[b]; _g[b] -= g * _v[a] / (_v[b] * _v[b]); break;
            }
        }
    }
}

/// <summary>Mạng nơ-ron chuỗi thu nhỏ (M05 LSTM/GRU, M06/M07 Transformer) huấn luyện Adam, hạt giống cố định (tái lập), dừng sớm theo 20 % mẫu cuối.</summary>
public sealed class SeqNet : LagModel
{
    public const string Lstm = "LSTM", GruCode = "GRU", TransformerCode = "TRANSFORMER";
    private readonly string _kind;
    public SeqNet(string kind) => _kind = kind;
    protected override string Code => _kind;
    protected override int P => 8;
    protected override int Q => 7;
    private const int H = 8;

    protected override Func<double[], double> Train(List<double[]> xs, List<double> ys, List<string> notes, int seed)
    {
        // TR-03: huấn luyện mạng nơ-ron trên 300 mẫu gần nhất (chi phí huấn luyện) – nay GHI CHÚ cho người dùng (trước cắt không báo)
        if (xs.Count > 300) { xs = xs.Skip(xs.Count - 300).ToList(); ys = ys.Skip(ys.Count - 300).ToList(); notes.Add(Lx.T($"{_kind} huấn luyện trên 300 mẫu gần nhất.", $"{_kind} trains on the latest 300 samples.")); }
        var nd = (xs[0].Length - P) / (Q + 1); var inDim = 1 + nd; const int w = 8;
        // tham số
        var rnd = new Random(seed);
        var sizes = new List<int>();
        int gates = _kind == Lstm ? 4 : _kind == GruCode ? 3 : 0;
        int pW = 0;
        if (gates > 0) pW = gates * H * (inDim + H + 1);
        else pW = inDim * H + H + 3 * H * H + H * H + H; // nhúng, QKV, FFN
        var nPar = pW + H + 1;
        var theta = Enumerable.Range(0, nPar).Select(_ => (rnd.NextDouble() - 0.5) * 2 * Math.Sqrt(1.0 / (inDim + H))).ToArray();
        var m1 = new double[nPar]; var m2 = new double[nPar];
        var tape = new Tape();
        int nTrain = (int)(xs.Count * 0.8);
        double[]? bestTheta = null; var bestVal = double.MaxValue; var bad = 0;
        // dữ liệu chuỗi: bước k = 0..w-1 (cũ → mới): [y(τ−w+k), d(τ−w+k+1)]
        double[][] Seq(double[] f)
        {
            var seq = new double[w][];
            for (var k = 0; k < w; k++)
            {
                var row = new double[inDim]; row[0] = f[w - 1 - k]; // f[0] = y(τ−1)
                for (var di = 0; di < nd; di++) row[1 + di] = f[P + di * (Q + 1) + (w - 1 - k)]; // d(τ−(w−1−k))
                seq[k] = row;
            }
            return seq;
        }
        int Forward(int[] th, double[][] seq)
        {
            var o = 0;
            int Take() => th[o++];
            if (gates > 0)
            {
                var Wg = new int[gates][][]; for (var g = 0; g < gates; g++) { Wg[g] = new int[H][]; for (var h = 0; h < H; h++) Wg[g][h] = [.. Enumerable.Range(0, inDim + H + 1).Select(_ => Take())]; }
                var hs = Enumerable.Range(0, H).Select(_ => tape.Leaf(0)).ToArray(); var cs = Enumerable.Range(0, H).Select(_ => tape.Leaf(0)).ToArray();
                foreach (var xt in seq)
                {
                    var inp = xt.Select(tape.Leaf).Concat(hs).Append(tape.Leaf(1)).ToArray();
                    int[] G(int g, bool sig) => [.. Enumerable.Range(0, H).Select(h => { var z = tape.Dot(Wg[g][h], inp); return sig ? tape.Sig(z) : tape.Tanh(z); })];
                    if (_kind == Lstm)
                    {
                        var i = G(0, true); var f = G(1, true); var og = G(2, true); var c = G(3, false);
                        cs = [.. Enumerable.Range(0, H).Select(h => tape.Add(tape.Mul(f[h], cs[h]), tape.Mul(i[h], c[h])))];
                        hs = [.. Enumerable.Range(0, H).Select(h => tape.Mul(og[h], tape.Tanh(cs[h])))];
                    }
                    else
                    {
                        var z = G(0, true); var r = G(1, true);
                        var inp2 = xt.Select(tape.Leaf).Concat(Enumerable.Range(0, H).Select(h => tape.Mul(r[h], hs[h]))).Append(tape.Leaf(1)).ToArray();
                        var cand = Enumerable.Range(0, H).Select(h => tape.Tanh(tape.Dot(Wg[2][h], inp2))).ToArray();
                        hs = [.. Enumerable.Range(0, H).Select(h => tape.Add(hs[h], tape.Mul(z[h], tape.Sub(cand[h], hs[h]))))];
                    }
                }
                var wo = Enumerable.Range(0, H).Select(_ => Take()).ToArray(); var bo = Take();
                return tape.Add(tape.Dot(wo, hs), bo);
            }
            else
            {
                // Transformer 1 lớp: nhúng tuyến tính + vị trí sin, tự chú ý 1 đầu (Q,K,V), FFN tanh, lấy token cuối
                var We = Enumerable.Range(0, H).Select(_ => Enumerable.Range(0, inDim).Select(_ => Take()).ToArray()).ToArray(); var be = Enumerable.Range(0, H).Select(_ => Take()).ToArray();
                int[][] M() => [.. Enumerable.Range(0, H).Select(_ => Enumerable.Range(0, H).Select(_ => Take()).ToArray())];
                var Wq = M(); var Wk = M(); var Wv = M(); var Wf = M(); var bf = Enumerable.Range(0, H).Select(_ => Take()).ToArray();
                var tok = seq.Select((xt, k) => Enumerable.Range(0, H).Select(h => tape.Add(tape.Add(tape.Dot(We[h], [.. xt.Select(tape.Leaf)]), be[h]),
                    tape.Leaf(h % 2 == 0 ? Math.Sin(k / Math.Pow(100, h / (double)H)) : Math.Cos(k / Math.Pow(100, (h - 1) / (double)H))))).ToArray()).ToArray();
                int[] Mv(int[][] w2, int[] v) => [.. w2.Select(r => tape.Dot(r, v))];
                var last = tok[^1]; var q = Mv(Wq, last);
                var scores = tok.Select(t => tape.Scale(tape.Dot(q, Mv(Wk, t)), 1 / Math.Sqrt(H))).Select(tape.Exp).ToArray();
                var den = tape.Sum(scores);
                var att = Enumerable.Range(0, H).Select(h => tape.Div(tape.Sum(tok.Select((t, k) => tape.Mul(scores[k], Mv(Wv, t)[h]))), den)).ToArray();
                var res = Enumerable.Range(0, H).Select(h => tape.Add(last[h], att[h])).ToArray();
                var ff = Enumerable.Range(0, H).Select(h => tape.Add(res[h], tape.Tanh(tape.Add(tape.Dot(Wf[h], res), bf[h])))).ToArray();
                var wo = Enumerable.Range(0, H).Select(_ => Take()).ToArray(); var bo = Take();
                return tape.Add(tape.Dot(wo, ff), bo);
            }
        }
        double Predict(double[] th, double[] f)
        {
            tape.Reset(); var ids = th.Select(tape.Leaf).ToArray();
            return tape.V(Forward(ids, Seq(f)));
        }
        const double lr = 0.01, b1 = 0.9, b2 = 0.999; var step = 0;
        var order = Enumerable.Range(0, nTrain).ToArray();
        for (var epoch = 0; epoch < 60 && bad < 8; epoch++)
        {
            AitoGSM.Domain.Tools.ToolBudget.Check(); // TR-07
            for (var i = order.Length - 1; i > 0; i--) { var j = rnd.Next(i + 1); (order[i], order[j]) = (order[j], order[i]); }
            for (var bs = 0; bs < nTrain; bs += 16)
            {
                var grad = new double[nPar];
                var batch = order.Skip(bs).Take(16).ToArray();
                foreach (var s in batch)
                {
                    tape.Reset(); var ids = theta.Select(tape.Leaf).ToArray();
                    var outp = Forward(ids, Seq(xs[s]));
                    var e = tape.Sub(outp, tape.Leaf(ys[s])); var loss = tape.Mul(e, e);
                    tape.Backward(loss);
                    for (var k = 0; k < nPar; k++) grad[k] += tape.G(ids[k]) / batch.Length;
                }
                step++;
                for (var k = 0; k < nPar; k++)
                {
                    var g = Math.Clamp(grad[k], -5, 5);
                    m1[k] = b1 * m1[k] + (1 - b1) * g; m2[k] = b2 * m2[k] + (1 - b2) * g * g;
                    theta[k] -= lr * (m1[k] / (1 - Math.Pow(b1, step))) / (Math.Sqrt(m2[k] / (1 - Math.Pow(b2, step))) + 1e-8);
                }
            }
            var val = Enumerable.Range(nTrain, xs.Count - nTrain).Select(i => Math.Pow(Predict(theta, xs[i]) - ys[i], 2)).DefaultIfEmpty(0).Average();
            if (val < bestVal - 1e-6) { bestVal = val; bestTheta = (double[])theta.Clone(); bad = 0; } else bad++;
        }
        var final = bestTheta ?? theta;
        notes.Add(Lx.T($"{_kind}: {H} nút ẩn, cửa sổ {w} bước, Adam (lr {lr}), dừng sớm theo 20 % mẫu cuối, hạt giống {seed} (tái lập).",
            $"{_kind}: {H} hidden units, window {w} steps, Adam (lr {lr}), early stopping on the last 20 %, seed {seed} (reproducible)."));
        notes.Add(Lx.T("Chỉ nên chọn mô hình học sâu khi kiểm định ngoài mẫu tốt hơn có ý nghĩa so với đối chứng/ARX (SP §10).", "Prefer deep models only if out-of-sample validation is meaningfully better than the baseline/ARX (SP §10)."));
        return f => Predict(final, f);
    }
}
