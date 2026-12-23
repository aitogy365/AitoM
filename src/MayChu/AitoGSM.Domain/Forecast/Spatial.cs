using AitoGSM.Domain.Tools;

namespace AitoGSM.Domain.Forecast;

/// <summary>Giá trị tại một điểm có tọa độ phẳng (m, cùng hệ tọa độ) – lún s (mm, + xuống) hoặc cao độ cột nước H (m).</summary>
public sealed record PointValue(string Point, double X, double Y, double Value, double? Sigma = null);

/// <summary>Lún lệch cặp mốc: Slope = (Δs/1000)/L (độ dốc dây cung); RigidTilt ω – nghiêng cứng của mặt phẳng lún dọc cặp = (b·Δx + c·Δy)/1000/L;
/// AngularDistortion β = Slope − ω (biến dạng góc kiểu Burland – đã trừ nghiêng cứng; null khi không có mặt phẳng) – TL-22.</summary>
public sealed record DiffPair(string A, string B, double ValueA, double ValueB, double Delta, double AbsDelta, double L, double Slope,
    double? RigidTilt = null, double? AngularDistortion = null);

/// <summary>Mặt phẳng lún s = A + B·x + C·y. XNorth: true – x là X Bắc, y là Y Đông (VN-2000); false – x Đông, y Bắc.
/// SigmaTiltRatio / SigmaDirectionDeg – sai số trung phương độ nghiêng (tỉ số) và hướng (độ) lan truyền từ μ²·Qxx (null khi không có độ dư);
/// TiltSignificant – kiểm định F (95 %) độ nghiêng khác 0 (TL-21).</summary>
public sealed record PlaneFit(int N, double A, double B, double C, double TiltRad, double TiltDeg, double TiltRatio, double DirectionDeg, double? Sigma,
    IReadOnlyList<(string Point, double Residual)> Residuals, double MaxValue, string MaxPoint, double MeanValue, IReadOnlyList<string> Notes,
    double? SigmaTiltRatio = null, double? SigmaDirectionDeg = null, bool? TiltSignificant = null, bool XNorth = false);

/// <summary>Kỳ đo chung cho mặt phẳng / lún lệch: At – ngày kỳ; Values – giá trị các mốc đo trong kỳ; Missing – mốc không đo trong kỳ (bị loại);
/// Mixed – lần đo cuối của các mốc rơi vào các ngày khác nhau; Chosen – kỳ do người dùng chọn.</summary>
public sealed record EpochPick(DateTimeOffset At, IReadOnlyList<(string Code, double Value)> Values, IReadOnlyList<string> Missing, bool Mixed, bool Chosen);

public sealed record ProfilePoint(string Point, double Offset, double Value);

/// <summary>
/// Hàm không gian dùng chung (ST02, ST03, EX04, EX05, SP04 – G0-TONG/02 §2.2):
/// lún lệch Δs_ij = s_i − s_j, độ dốc dây cung (Δs/1000)/L; biến dạng góc β = Δs/L − ω khi có mặt phẳng lún (ω – nghiêng cứng dọc cặp, TL-22);
/// mặt phẳng lún s = a + b·x + c·y (x, y m; s mm), θ = atan(√(b²+c²)/1000), hướng dốc xuống;
/// gradient thủy lực i = (H1 − H2)/L chỉ cho hai điểm người dùng khẳng định cùng miền thủy lực.
/// </summary>
public static class Spatial
{
    public static double Distance(PointValue a, PointValue b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    /// <summary>TR-03: số mốc tối đa còn xét MỌI cặp (400 mốc = 79 800 cặp). Nhiều hơn → cặp lân cận (số cặp tăng theo N², hàng triệu cặp không đọc được và làm tràn bộ nhớ).</summary>
    public const int AllPairsMaxPoints = 400;

    /// <summary>
    /// TR-03: chọn cặp mốc cho lún lệch. N ≤ <see cref="AllPairsMaxPoints"/> → mọi cặp (Neighbour = false). Nhiều hơn → mỗi mốc ghép với <paramref name="k"/> mốc
    /// gần nhất (lưới ô vuông, mở rộng dần), bỏ cặp trùng – lún lệch có ý nghĩa kết cấu giữa các mốc kề nhau (Neighbour = true, phải ghi chú cho người dùng).
    /// </summary>
    public static (List<(string A, string B)> Pairs, bool Neighbour) AutoPairs(IReadOnlyList<PointValue> pts, int k = 8)
    {
        var n = pts.Count;
        if (n <= AllPairsMaxPoints)
            return ([.. from i in Enumerable.Range(0, n) from j in Enumerable.Range(i + 1, n - i - 1) select (pts[i].Point, pts[j].Point)], false);
        double x0 = pts.Min(p => p.X), y0 = pts.Min(p => p.Y), w = Math.Max(pts.Max(p => p.X) - x0, 1e-9), h = Math.Max(pts.Max(p => p.Y) - y0, 1e-9);
        var cell = Math.Max(Math.Sqrt(w * h / n) * 1.5, 1e-9);
        int nx = (int)Math.Min(w / cell, 4096) + 1, ny = (int)Math.Min(h / cell, 4096) + 1;
        cell = Math.Max(w / nx, h / ny) + 1e-12;
        var grid = new Dictionary<long, List<int>>();
        long Key(int cx, int cy) => (long)cx * 1_000_003 + cy;
        (int, int) Cell(PointValue p) => ((int)Math.Min((p.X - x0) / cell, nx - 1), (int)Math.Min((p.Y - y0) / cell, ny - 1));
        for (var i = 0; i < n; i++) { var (cx, cy) = Cell(pts[i]); var key = Key(cx, cy); if (!grid.TryGetValue(key, out var l)) grid[key] = l = []; l.Add(i); }
        var seen = new HashSet<(int, int)>(); var res = new List<(string, string)>();
        var kk = Math.Min(k, n - 1);
        for (var i = 0; i < n; i++)
        {
            if ((i & 255) == 0) ToolBudget.Check(); // TR-07
            var (cx, cy) = Cell(pts[i]); var cand = new List<(double D, int J)>();
            for (var r = 1; ; r++)
            {
                cand.Clear();
                for (var gx = cx - r; gx <= cx + r; gx++)
                    for (var gy = cy - r; gy <= cy + r; gy++)
                        if (grid.TryGetValue(Key(gx, gy), out var l)) foreach (var j in l) if (j != i) cand.Add((Distance(pts[i], pts[j]), j));
                // đủ k ứng viên trong bán kính r·cell (mọi điểm gần hơn r·cell chắc chắn nằm trong vùng đã quét) hoặc đã quét hết lưới
                var within = cand.Count(c => c.D <= r * cell);
                if (within >= kk || (r > nx && r > ny)) break;
            }
            foreach (var (_, j) in cand.OrderBy(c => c.D).Take(kk))
                if (seen.Add(i < j ? (i, j) : (j, i))) res.Add((pts[i].Point, pts[j].Point));
        }
        return (res, true);
    }

    /// <summary>Lún lệch theo mọi cặp (hoặc các cặp chỉ định). L = 0 → bỏ cặp (trùng vị trí). Có <paramref name="plane"/> → thêm ω và β = Slope − ω.</summary>
    public static IReadOnlyList<DiffPair> Differential(IReadOnlyList<PointValue> pts, IEnumerable<(string A, string B)>? pairs = null, PlaneFit? plane = null)
    {
        var by = pts.ToDictionary(p => p.Point);
        var list = pairs?.ToList() ?? [.. from i in Enumerable.Range(0, pts.Count) from j in Enumerable.Range(i + 1, pts.Count - i - 1) select (pts[i].Point, pts[j].Point)];
        var r = new List<DiffPair>();
        foreach (var (a, b) in list)
        {
            if (!by.TryGetValue(a, out var pa) || !by.TryGetValue(b, out var pb)) continue;
            var l = Distance(pa, pb);
            if (!(l > 1e-9)) continue;
            var d = pa.Value - pb.Value;
            var slope = d / 1000.0 / l;
            double? omega = plane is null ? null : (plane.B * (pa.X - pb.X) + plane.C * (pa.Y - pb.Y)) / 1000.0 / l;
            r.Add(new DiffPair(a, b, pa.Value, pb.Value, d, Math.Abs(d), l, slope, omega, omega is { } w ? slope - w : null));
        }
        return r;
    }

    /// <summary>
    /// Mặt phẳng lún có trọng số (1/σ² nếu có). Cần ≥ 3 điểm KHÔNG thẳng hàng (KT05); 3 điểm → không có độ dư (σ = null).
    /// Lún đều (b = c = 0) → θ = 0, hướng không xác định (KT06).
    /// </summary>
    public static PlaneFit Plane(IReadOnlyList<PointValue> pts, bool xNorth = false)
    {
        if (pts.Count < 3) throw new ForecastException("INSUFFICIENT_POINTS", Lx.T("Cần ít nhất 3 mốc để xác định mặt phẳng lún.", "At least 3 marks are needed for a settlement plane."));
        double xm = pts.Average(p => p.X), ym = pts.Average(p => p.Y);
        double sxx = pts.Sum(p => (p.X - xm) * (p.X - xm)), syy = pts.Sum(p => (p.Y - ym) * (p.Y - ym)), sxy = pts.Sum(p => (p.X - xm) * (p.Y - ym));
        var det = sxx * syy - sxy * sxy; var scale = Math.Max(1e-12, (sxx + syy) * (sxx + syy));
        if (det / scale < 1e-8) throw new ForecastException("COLLINEAR", Lx.T("Các mốc gần thẳng hàng – không nhận dạng được mặt phẳng nghiêng.", "The marks are (nearly) collinear – the tilt plane is not identifiable."));
        var a = new double[pts.Count, 3]; var l = new double[pts.Count]; var w = new double[pts.Count];
        for (var i = 0; i < pts.Count; i++)
        {
            a[i, 0] = 1; a[i, 1] = pts[i].X - xm; a[i, 2] = pts[i].Y - ym; l[i] = pts[i].Value;
            w[i] = pts[i].Sigma is { } s && s > 0 ? 1 / (s * s) : 1;
        }
        var ls = LinAlg.LeastSquares(a, l, w);
        double b = ls.X[1], c = ls.X[2], a0 = ls.X[0] - b * xm - c * ym;
        var grad = Math.Sqrt(b * b + c * c); // mm/m
        var tilt = Math.Atan(grad / 1000.0);
        // hướng mặt phẳng LÚN NHIỀU HƠN (s tăng): phương vị tính từ Bắc theo chiều kim đồng hồ – x Đông: atan2(b, c); X Bắc (VN-2000): atan2(c, b) (TL-21)
        var dir = grad > 1e-12 ? ((xNorth ? Math.Atan2(c, b) : Math.Atan2(b, c)) * 180 / Math.PI + 360) % 360 : double.NaN;
        var res = pts.Select((p, i) => (p.Point, p.Value - (a0 + b * p.X + c * p.Y))).ToList();
        double? sigma = ls.Dof > 0 ? Math.Sqrt(ls.Omega / ls.Dof) : null;
        var notes = new List<string>();
        // TL-21: σ độ nghiêng / hướng từ Σ = μ²·Qxx của (b, c)
        double? sTilt = null, sDir = null; bool? sig = null;
        if (sigma is { } mu && ls.Dof > 0)
        {
            double m2 = mu * mu, vbb = m2 * ls.Qxx[1, 1], vcc = m2 * ls.Qxx[2, 2], vbc = m2 * ls.Qxx[1, 2];
            if (grad > 1e-12)
            {
                sTilt = Math.Sqrt(Math.Max(0, b * b * vbb + 2 * b * c * vbc + c * c * vcc)) / grad / 1000.0;
                sDir = Math.Sqrt(Math.Max(0, c * c * vbb - 2 * b * c * vbc + b * b * vcc)) / (grad * grad) * 180 / Math.PI;
            }
            else sTilt = Math.Sqrt(Math.Max(0, (vbb + vcc) / 2)) / 1000.0;
            var detQ = vbb * vcc - vbc * vbc;
            if (detQ > 0)
            {
                var f = (b * b * vcc - 2 * b * c * vbc + c * c * vbb) / detQ / 2;
                sig = 1 - Dist.FCdf(f, 2, ls.Dof) < 0.05;
            }
            else if (m2 < 1e-24) sig = grad > 1e-9;   // khớp tuyệt đối
            if (sig == false && grad > 1e-9)
                notes.Add(Lx.T($"Độ nghiêng {grad:0.###} mm/m không khác 0 có ý nghĩa thống kê (95 %) so với độ phân tán quanh mặt phẳng (σ = {mu:0.##} mm) – hướng lún chỉ để tham khảo.",
                    $"The tilt {grad:0.###} mm/m is not statistically different from 0 (95 %) given the scatter about the plane (σ = {mu:0.##} mm) – the direction is indicative only."));
        }
        if (pts.Count == 3) notes.Add(Lx.T("Chỉ 3 mốc: mặt phẳng đi qua đúng 3 điểm, không có độ dư để kiểm tra phần dư.", "Only 3 marks: the plane passes exactly through them, no redundancy to check residuals."));
        if (grad < 1e-9) notes.Add(Lx.T("Lún đều – không có nghiêng (hướng không xác định).", "Uniform settlement – no tilt (direction undefined)."));
        var mx = pts.MaxBy(p => p.Value)!;
        return new PlaneFit(pts.Count, a0, b, c, tilt, tilt * 180 / Math.PI, grad / 1000.0, dir, sigma, res, mx.Value, mx.Point, pts.Average(p => p.Value), notes,
            sTilt, sDir, sig, xNorth);
    }

    /// <summary>
    /// TL-21: chọn MỘT kỳ đo chung cho mặt phẳng / lún lệch thay vì lấy lần đo cuối của từng mốc (có thể ở các kỳ khác nhau).
    /// Kỳ = ngày đo (theo lịch). Người dùng chọn <paramref name="at"/> → kỳ gần nhất ≤ at; không chọn → kỳ muộn nhất có số mốc đo ≥ max(3, ⌈minShare·N_max⌉)
    /// (N_max – số mốc nhiều nhất cùng đo một kỳ). Mốc không đo trong kỳ bị loại (Missing). Không có số đo → null.
    /// </summary>
    public static EpochPick? CommonEpoch(IReadOnlyDictionary<string, IReadOnlyList<(DateTimeOffset T, double S)>> series, DateTimeOffset? at = null, double minShare = 0.8)
    {
        static DateTime Day(DateTimeOffset t) => t.Date;
        var all = series.Where(kv => kv.Value.Count > 0).ToDictionary(kv => kv.Key, kv => kv.Value.Where(x => at is null || Day(x.T) <= Day(at.Value)).ToList());
        var days = all.SelectMany(kv => kv.Value.Select(x => Day(x.T)).Distinct().Select(d => (d, kv.Key))).GroupBy(x => x.d).ToDictionary(g => g.Key, g => g.Count());
        if (days.Count == 0) return null;
        DateTime pick;
        if (at is not null) pick = days.Keys.Max();
        else
        {
            var maxC = days.Values.Max();
            var need = Math.Min(maxC, Math.Max(3, (int)Math.Ceiling(minShare * maxC - 1e-9)));
            pick = days.Where(kv => kv.Value >= need).Max(kv => kv.Key);
        }
        var vals = new List<(string, double)>(); var miss = new List<string>(); var lastDays = new HashSet<DateTime>();
        DateTimeOffset? when = null;
        foreach (var (code, list) in all.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            if (list.Count > 0) lastDays.Add(Day(list.MaxBy(x => x.T).T));
            var hit = list.Where(x => Day(x.T) == pick).OrderBy(x => x.T).ToList();
            if (hit.Count == 0) { miss.Add(code); continue; }
            vals.Add((code, hit[^1].S));
            if (when is null || hit[^1].T > when) when = hit[^1].T;
        }
        return new EpochPick(when!.Value, vals, miss, lastDays.Count > 1 || miss.Count > 0, at is not null);
    }

    /// <summary>Gradient thủy lực i = (H1 − H2)/L (H m, L m).</summary>
    public static double Gradient(double h1, double h2, double l)
    {
        if (!(l > 0)) throw new ForecastException("INVALID_DISTANCE", Lx.T("Khoảng cách L phải dương.", "The distance L must be positive."));
        return (h1 - h2) / l;
    }

    /// <summary>Mặt cắt theo khoảng cách tới mép / trục: sắp theo offset, KHÔNG nội suy (chỉ vẽ điểm đo); trả điểm lún lớn nhất.</summary>
    public static (IReadOnlyList<ProfilePoint> Points, ProfilePoint? Max) Profile(IEnumerable<ProfilePoint> pts)
    {
        var l = pts.OrderBy(p => p.Offset).ToList();
        return (l, l.Count > 0 ? l.MaxBy(p => p.Value) : null);
    }
}
