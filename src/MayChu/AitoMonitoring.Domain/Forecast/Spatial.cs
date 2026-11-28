using AitoMonitoring.Domain.Tools;

namespace AitoMonitoring.Domain.Forecast;

/// <summary>Giá trị tại một điểm có tọa độ phẳng (m, cùng hệ tọa độ) – lún s (mm, + xuống) hoặc cao độ cột nước H (m).</summary>
public sealed record PointValue(string Point, double X, double Y, double Value, double? Sigma = null);

public sealed record DiffPair(string A, string B, double ValueA, double ValueB, double Delta, double AbsDelta, double L, double Slope);

public sealed record PlaneFit(int N, double A, double B, double C, double TiltRad, double TiltDeg, double TiltRatio, double DirectionDeg, double? Sigma,
    IReadOnlyList<(string Point, double Residual)> Residuals, double MaxValue, string MaxPoint, double MeanValue, IReadOnlyList<string> Notes);

public sealed record ProfilePoint(string Point, double Offset, double Value);

/// <summary>
/// Hàm không gian dùng chung (ST02, ST03, EX04, EX05, SP04 – G0-TONG/02 §2.2):
/// lún lệch Δs_ij = s_i − s_j, độ dốc dây cung (Δs/1000)/L (KHÔNG gọi là biến dạng góc kết cấu);
/// mặt phẳng lún s = a + b·x + c·y (x, y m; s mm), θ = atan(√(b²+c²)/1000), hướng dốc xuống;
/// gradient thủy lực i = (H1 − H2)/L chỉ cho hai điểm người dùng khẳng định cùng miền thủy lực.
/// </summary>
public static class Spatial
{
    public static double Distance(PointValue a, PointValue b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    /// <summary>Lún lệch theo mọi cặp (hoặc các cặp chỉ định). L = 0 → bỏ cặp (trùng vị trí).</summary>
    public static IReadOnlyList<DiffPair> Differential(IReadOnlyList<PointValue> pts, IEnumerable<(string A, string B)>? pairs = null)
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
            r.Add(new DiffPair(a, b, pa.Value, pb.Value, d, Math.Abs(d), l, d / 1000.0 / l));
        }
        return r;
    }

    /// <summary>
    /// Mặt phẳng lún có trọng số (1/σ² nếu có). Cần ≥ 3 điểm KHÔNG thẳng hàng (KT05); 3 điểm → không có độ dư (σ = null).
    /// Lún đều (b = c = 0) → θ = 0, hướng không xác định (KT06).
    /// </summary>
    public static PlaneFit Plane(IReadOnlyList<PointValue> pts)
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
        // hướng mặt phẳng LÚN NHIỀU HƠN (s tăng): phương vị tính từ trục +Y (Bắc) theo chiều kim đồng hồ
        var dir = grad > 1e-12 ? (Math.Atan2(b, c) * 180 / Math.PI + 360) % 360 : double.NaN;
        var res = pts.Select((p, i) => (p.Point, p.Value - (a0 + b * p.X + c * p.Y))).ToList();
        double? sigma = ls.Dof > 0 ? Math.Sqrt(ls.Omega / ls.Dof) : null;
        var notes = new List<string>();
        if (pts.Count == 3) notes.Add(Lx.T("Chỉ 3 mốc: mặt phẳng đi qua đúng 3 điểm, không có độ dư để kiểm tra phần dư.", "Only 3 marks: the plane passes exactly through them, no redundancy to check residuals."));
        if (grad < 1e-9) notes.Add(Lx.T("Lún đều – không có nghiêng (hướng không xác định).", "Uniform settlement – no tilt (direction undefined)."));
        var mx = pts.MaxBy(p => p.Value)!;
        return new PlaneFit(pts.Count, a0, b, c, tilt, tilt * 180 / Math.PI, grad / 1000.0, dir, sigma, res, mx.Value, mx.Point, pts.Average(p => p.Value), notes);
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
