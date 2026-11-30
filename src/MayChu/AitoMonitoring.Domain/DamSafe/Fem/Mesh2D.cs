using AitoMonitoring.Domain.Tools;
namespace AitoMonitoring.Domain.DamSafe.Fem;

/// <summary>
/// Lưới tam giác cho mặt cắt đập (đa giác ngược chiều kim đồng hồ): điểm biên rải đều theo bước h trên từng cạnh + điểm trong theo lưới lệch hàng,
/// tam giác hóa Delaunay (Bowyer–Watson), bỏ tam giác có trọng tâm ngoài đa giác. Cạnh biên của lưới mang mã cạnh đa giác (để đặt điều kiện biên).
/// </summary>
public sealed class Mesh2D
{
    public required double[] X { get; init; }
    public required double[] Y { get; init; }
    public required int[][] Tri { get; init; }
    /// <summary>Cạnh biên (n1, n2, chỉ số cạnh đa giác), n1→n2 cùng chiều đa giác (khối ở bên trái).</summary>
    public required List<(int A, int B, int Edge)> Boundary { get; init; }
    public int Nodes => X.Length;

    public double Area(int e) { var t = Tri[e]; return 0.5 * ((X[t[1]] - X[t[0]]) * (Y[t[2]] - Y[t[0]]) - (X[t[2]] - X[t[0]]) * (Y[t[1]] - Y[t[0]])); }

    public static Mesh2D Build(IReadOnlyList<(double X, double Y)> poly, double h)
    {
        if (poly.Count < 3) throw new ArgumentException(Lx.T("Đa giác cần ≥ 3 đỉnh", "The polygon needs ≥ 3 vertices"));
        if (!(h > 0)) throw new ArgumentException(Lx.T("Bước lưới phải > 0", "The mesh size must be > 0"));
        var pts = new List<(double X, double Y)>(); var onEdge = new List<int>();
        for (var e = 0; e < poly.Count; e++)
        {
            var a = poly[e]; var b = poly[(e + 1) % poly.Count];
            var len = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
            var n = Math.Max(1, (int)Math.Ceiling(len / h));
            for (var k = 0; k < n; k++) { var t = (double)k / n; pts.Add((a.X + t * (b.X - a.X), a.Y + t * (b.Y - a.Y))); onEdge.Add(e); }
        }
        var nb = pts.Count;
        double minX = poly.Min(p => p.X), maxX = poly.Max(p => p.X), minY = poly.Min(p => p.Y), maxY = poly.Max(p => p.Y);
        var dy = h * Math.Sqrt(3) / 2; var row = 0;
        for (var y = minY + dy; y < maxY; y += dy, row++)
            for (var x = minX + (row % 2 == 0 ? h / 2 : h); x < maxX; x += h)
                if (Inside(poly, x, y) && DistToBoundary(poly, x, y) > 0.45 * h) pts.Add((x, y));

        var tris = Delaunay(pts);
        var kept = tris.Where(t =>
        {
            var cx = (pts[t[0]].X + pts[t[1]].X + pts[t[2]].X) / 3; var cy = (pts[t[0]].Y + pts[t[1]].Y + pts[t[2]].Y) / 3;
            var ar = 0.5 * ((pts[t[1]].X - pts[t[0]].X) * (pts[t[2]].Y - pts[t[0]].Y) - (pts[t[2]].X - pts[t[0]].X) * (pts[t[1]].Y - pts[t[0]].Y));
            return Math.Abs(ar) > 1e-12 * h * h && Inside(poly, cx, cy);
        }).Select(t =>
        {
            var ar = (pts[t[1]].X - pts[t[0]].X) * (pts[t[2]].Y - pts[t[0]].Y) - (pts[t[2]].X - pts[t[0]].X) * (pts[t[1]].Y - pts[t[0]].Y);
            return ar > 0 ? t : new[] { t[0], t[2], t[1] };
        }).ToArray();

        // cạnh biên: cạnh chỉ thuộc một tam giác, giữ chiều của tam giác (ngược chiều kim đồng hồ → khối ở bên trái)
        var count = new Dictionary<(int, int), int>();
        foreach (var t in kept) for (var k = 0; k < 3; k++) { var (a, b) = (t[k], t[(k + 1) % 3]); var key = a < b ? (a, b) : (b, a); count[key] = count.GetValueOrDefault(key) + 1; }
        var bnd = new List<(int, int, int)>();
        foreach (var t in kept)
            for (var k = 0; k < 3; k++)
            {
                var (a, b) = (t[k], t[(k + 1) % 3]); var key = a < b ? (a, b) : (b, a);
                if (count[key] != 1) continue;
                var mx = (pts[a].X + pts[b].X) / 2; var my = (pts[a].Y + pts[b].Y) / 2;
                bnd.Add((a, b, NearestEdge(poly, mx, my)));
            }
        return new Mesh2D { X = [.. pts.Select(p => p.X)], Y = [.. pts.Select(p => p.Y)], Tri = kept, Boundary = bnd };
    }

    public static bool Inside(IReadOnlyList<(double X, double Y)> poly, double x, double y)
    {
        var c = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            if ((poly[i].Y > y) != (poly[j].Y > y) && x < (poly[j].X - poly[i].X) * (y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X) c = !c;
        return c;
    }

    private static double SegDist((double X, double Y) a, (double X, double Y) b, double x, double y)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, l2 = dx * dx + dy * dy;
        var t = l2 > 0 ? Math.Clamp(((x - a.X) * dx + (y - a.Y) * dy) / l2, 0, 1) : 0;
        double px = a.X + t * dx - x, py = a.Y + t * dy - y; return Math.Sqrt(px * px + py * py);
    }

    public static double DistToBoundary(IReadOnlyList<(double X, double Y)> poly, double x, double y)
    {
        var d = double.MaxValue;
        for (var i = 0; i < poly.Count; i++) d = Math.Min(d, SegDist(poly[i], poly[(i + 1) % poly.Count], x, y));
        return d;
    }

    public static int NearestEdge(IReadOnlyList<(double X, double Y)> poly, double x, double y)
    {
        var best = 0; var bd = double.MaxValue;
        for (var i = 0; i < poly.Count; i++) { var d = SegDist(poly[i], poly[(i + 1) % poly.Count], x, y); if (d < bd) { bd = d; best = i; } }
        return best;
    }

    /// <summary>Bowyer–Watson: tam giác hóa Delaunay tập điểm (O(n²) – đủ cho vài nghìn nút).</summary>
    public static List<int[]> Delaunay(IReadOnlyList<(double X, double Y)> p)
    {
        double minX = p.Min(q => q.X), maxX = p.Max(q => q.X), minY = p.Min(q => q.Y), maxY = p.Max(q => q.Y);
        var d = Math.Max(maxX - minX, maxY - minY) * 20; double mx = (minX + maxX) / 2, my = (minY + maxY) / 2;
        var all = p.ToList(); var n = all.Count;
        all.Add((mx - d, my - d)); all.Add((mx + d, my - d)); all.Add((mx, my + d));
        var tris = new List<(int A, int B, int C, double Cx, double Cy, double R2)> { Circ(all, n, n + 1, n + 2) };
        for (var i = 0; i < n; i++)
        {
            var (x, y) = all[i];
            var bad = new List<int>();
            for (var k = 0; k < tris.Count; k++) { var t = tris[k]; var dx = x - t.Cx; var dy = y - t.Cy; if (dx * dx + dy * dy <= t.R2 * (1 + 1e-12)) bad.Add(k); }
            var edges = new Dictionary<(int, int), int>();
            foreach (var k in bad)
            {
                var t = tris[k];
                foreach (var (a, b) in new[] { (t.A, t.B), (t.B, t.C), (t.C, t.A) }) { var key = a < b ? (a, b) : (b, a); edges[key] = edges.GetValueOrDefault(key) + 1; }
            }
            for (var k = bad.Count - 1; k >= 0; k--) tris.RemoveAt(bad[k]);
            foreach (var ((a, b), c) in edges) if (c == 1) tris.Add(Circ(all, a, b, i));
        }
        return [.. tris.Where(t => t.A < n && t.B < n && t.C < n).Select(t => new[] { t.A, t.B, t.C })];
    }

    private static (int, int, int, double, double, double) Circ(List<(double X, double Y)> p, int a, int b, int c)
    {
        var (ax, ay) = p[a]; var (bx, by) = p[b]; var (cx, cy) = p[c];
        var dd = 2 * (ax * (by - cy) + bx * (cy - ay) + cx * (ay - by));
        if (Math.Abs(dd) < 1e-30) dd = 1e-30;
        var ux = ((ax * ax + ay * ay) * (by - cy) + (bx * bx + by * by) * (cy - ay) + (cx * cx + cy * cy) * (ay - by)) / dd;
        var uy = ((ax * ax + ay * ay) * (cx - bx) + (bx * bx + by * by) * (ax - cx) + (cx * cx + cy * cy) * (bx - ax)) / dd;
        return (a, b, c, ux, uy, (ax - ux) * (ax - ux) + (ay - uy) * (ay - uy));
    }
}
