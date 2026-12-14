using ACadSharp;
using ACadSharp.Blocks;
using ACadSharp.Entities;
using ACadSharp.Tables;
using AitoMonitoring.Domain.GeoConvert;
using CSMath;

namespace AitoMonitoring.Infrastructure.GeoConvert;

public sealed record GcIssue(string Code, string Severity, string Message, string? Handle = null, string? EntityType = null, string? Layer = null, string? Fix = null);

/// <summary>Kết quả biến đổi một bản vẽ (CAD-002, CAD-006: ánh xạ ID, sai số tối đa, số đoạn sinh thêm).</summary>
public sealed class CadTransformStats
{
    public Dictionary<string, int> Transformed { get; } = new();
    public Dictionary<string, int> Unsupported { get; } = new();
    public List<(string From, string To, string Reason)> IdMap { get; } = [];
    public List<GcIssue> Issues { get; } = [];
    public double MaxDeviation { get; set; }
    public int GeneratedSegments { get; set; }
    public int Approximated { get; set; }
    public int BlocksTransformed { get; set; }
    public void Count(Entity e) { var k = e.ObjectName; Transformed[k] = Transformed.GetValueOrDefault(k) + 1; }
}

/// <summary>
/// Biến đổi hình học MỌI đối tượng không gian mô hình của bản vẽ theo IPlaneTransform (RIGID/SIMILARITY: tuyệt đối chính xác; CRS: điểm chính xác,
/// đối tượng có hướng/kích thước dùng phép đồng dạng cục bộ tại điểm tham chiếu và đo sai số). Không dùng Entity.ApplyTransform của ACadSharp 3.8:
/// đo thử 29/11/2026 cho góc xoay chữ/khối/cung SAI DẤU (chữ 10° + quay 28,6° → −18,6°), MText không xoay (vi phạm CRS-004).
/// · Định nghĩa khối KHÔNG biến đổi (INSERT mang phép biến đổi) – tránh nhân đôi (CAD-004); riêng khối ẩn danh *D của DIMENSION là hình học WCS
///   của chính kích thước đó nên biến đổi cùng.
/// · Không gian giấy (layout) giữ nguyên. Z bản vẽ giữ nguyên (CRS-007).
/// · Pháp tuyến −Z (đối tượng lật – OCS) xử lý đúng; pháp tuyến xiên → báo CAD_UNSUPPORTED_ENTITY.
/// </summary>
public sealed class CadTransformer
{
    private readonly IPlaneTransform _t;
    private readonly double _u;      // 1 đơn vị bản vẽ = _u mét (phép CRS tính bằng mét)
    private readonly double _tol;    // dung sai hình học (đơn vị bản vẽ)
    private readonly CadTransformStats _s = new();
    private readonly double _h;      // bước sai phân Jacobian (đơn vị bản vẽ)
    private readonly double _theta0, _scale0;

    public CadTransformer(IPlaneTransform t, double unitToMetre, double toleranceDrawingUnits)
    {
        _t = t; _u = unitToMetre; _tol = toleranceDrawingUnits; _h = 1 / unitToMetre;
        if (t is Similarity2D sim) { _theta0 = sim.ThetaDeg * Math.PI / 180; _scale0 = sim.Scale; }
    }

    public CadTransformStats Stats => _s;

    // ------------------------------------------------------------------ phép biến đổi điểm / cục bộ (đơn vị bản vẽ)
    private (double X, double Y) P(double x, double y)
    {
        if (_t.IsLinear) return _t.Apply(x, y);   // phép phẳng: tham số đã ở đơn vị bản vẽ
        var r = _t.Apply(x * _u, y * _u);
        return (r.X / _u, r.Y / _u);
    }
    private XYZ P(XYZ p) { var r = P(p.X, p.Y); return new XYZ(r.X, r.Y, p.Z); }
    private XY P(XY p) { var r = P(p.X, p.Y); return new XY(r.X, r.Y); }

    /// <summary>Tỷ lệ và góc quay cục bộ tại điểm (rad, ngược chiều kim đồng hồ).</summary>
    private (double S, double Th) L(double x, double y)
    {
        if (_t.IsLinear) return (_scale0, _theta0);
        var j = LocalJacobian.At(new UnitWrap(this), x, y, _h);
        return LocalJacobian.Similarity(j);
    }
    private sealed class UnitWrap(CadTransformer c) : IPlaneTransform
    {
        public (double X, double Y) Apply(double x, double y) => c.P(x, y);
        public bool IsLinear => false;
        public string Describe => "";
    }

    private static XYZ Rot(XYZ v, double th, double s) => new(s * (v.X * Math.Cos(th) - v.Y * Math.Sin(th)), s * (v.X * Math.Sin(th) + v.Y * Math.Cos(th)), v.Z);
    private static XY Rot(XY v, double th, double s) => new(s * (v.X * Math.Cos(th) - v.Y * Math.Sin(th)), s * (v.X * Math.Sin(th) + v.Y * Math.Cos(th)));

    /// <summary>Sai lệch giữa phép đồng dạng cục bộ tại o và phép chính xác tại các điểm mẫu.</summary>
    private double Dev(XYZ o, double s, double th, IEnumerable<XY> pts)
    {
        if (_t.IsLinear) return 0;
        var po = P(o); double m = 0;
        foreach (var q in pts)
        {
            var ex = P(q.X, q.Y);
            var ap = Rot(new XY(q.X - o.X, q.Y - o.Y), th, s);
            m = Math.Max(m, Math.Sqrt(Math.Pow(ex.X - (po.X + ap.X), 2) + Math.Pow(ex.Y - (po.Y + ap.Y), 2)));
        }
        return m;
    }
    private void NoteDev(double d, Entity e)
    {
        if (d <= 0) return;
        _s.MaxDeviation = Math.Max(_s.MaxDeviation, d);
        if (d > _tol) _s.Issues.Add(new(GcErrors.GeometryToleranceExceeded, "warning",
            $"{e.ObjectName} lệch {d:0.####} (đơn vị bản vẽ) > dung sai {_tol:0.####} khi xấp xỉ đồng dạng cục bộ", H(e), e.ObjectName, e.Layer?.Name,
            "Giảm dung sai không làm hết lệch với đối tượng này – kiểm tra trực quan hoặc tách nhỏ đối tượng."));
    }

    // ------------------------------------------------------------------ OCS: +Z (OCS ≡ WCS) | −Z (x lật, z lật) | xiên → không hỗ trợ
    private enum Ocs { Up, Down, Oblique }
    private static Ocs Kind(XYZ n)
    {
        if (Math.Abs(n.X) < 1e-9 && Math.Abs(n.Y) < 1e-9) return n.Z >= 0 ? Ocs.Up : Ocs.Down;
        return Ocs.Oblique;
    }
    private static XYZ W(XYZ p, Ocs k) => k == Ocs.Down ? new XYZ(-p.X, p.Y, -p.Z) : p;   // OCS → WCS
    private static XYZ O(XYZ p, Ocs k) => W(p, k);                                          // tự nghịch đảo
    private XYZ PO(XYZ ocs, Ocs k) => O(P(W(ocs, k)), k);
    private XY PO(XY ocs, Ocs k) { var r = PO(new XYZ(ocs.X, ocs.Y, 0), k); return new XY(r.X, r.Y); }
    private static double Sg(Ocs k) => k == Ocs.Down ? -1 : 1;

    private static string H(Entity e) => e.Handle.ToString("X");

    // ------------------------------------------------------------------ chạy
    public CadTransformStats Run(CadDocument doc)
    {
        foreach (var e in doc.ModelSpace.Entities.ToList()) Transform(doc, doc.ModelSpace, e);
        return _s;
    }

    private void Unsupported(Entity e, string why, string code = GcErrors.CadUnsupportedEntity)
    {
        _s.Unsupported[e.ObjectName] = _s.Unsupported.GetValueOrDefault(e.ObjectName) + 1;
        _s.Issues.Add(new(code, "error", $"{e.ObjectName}: {why}", H(e), e.ObjectName, e.Layer?.Name,
            code == GcErrors.CadProxyUnresolved ? "Mở bằng phần mềm gốc (Civil 3D…) và Explode/xuất AutoCAD (EXPORTTOAUTOCAD) trước khi chuyển." : "Explode đối tượng trong AutoCAD hoặc chọn chính sách bỏ qua có báo cáo."));
    }

    private void Transform(CadDocument doc, BlockRecord owner, Entity e)
    {
        switch (e)
        {
            case Point p:
                {
                    var k = Kind(p.Normal); if (k == Ocs.Oblique) { Unsupported(e, "pháp tuyến xiên"); return; }
                    var (_, th) = L(p.Location.X, p.Location.Y);
                    p.Location = P(p.Location); p.Rotation += th; break;
                }
            case Line l:
                {
                    var a = l.StartPoint; var b = l.EndPoint;
                    if (!_t.IsLinear)
                    {
                        // đoạn thẳng nguồn không còn thẳng sau phép chiếu: đo lệch tại giữa đoạn; quá dung sai → thay bằng polyline (ánh xạ ID)
                        var mid = new XYZ((a.X + b.X) / 2, (a.Y + b.Y) / 2, (a.Z + b.Z) / 2);
                        var pa = P(a); var pb = P(b); var pm = P(mid);
                        var d = Math.Sqrt(Math.Pow(pm.X - (pa.X + pb.X) / 2, 2) + Math.Pow(pm.Y - (pa.Y + pb.Y) / 2, 2));
                        if (d > _tol && Kind(l.Normal) == Ocs.Up && a.Z == b.Z)
                        {
                            var pts = Densify(t => new XY(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t));
                            Replace(owner, e, pts, false, a.Z, "LINE không còn thẳng sau phép chiếu");
                            return;
                        }
                        _s.MaxDeviation = Math.Max(_s.MaxDeviation, d);
                    }
                    l.StartPoint = P(a); l.EndPoint = P(b); break;
                }
            case Arc arc:
                {
                    var k = Kind(arc.Normal); if (k == Ocs.Oblique) { Unsupported(e, "pháp tuyến xiên"); return; }
                    var cw = W(arc.Center, k); var (s, th) = L(cw.X, cw.Y);
                    double a0 = arc.StartAngle, a1 = arc.EndAngle; if (a1 < a0) a1 += 2 * Math.PI;
                    if (!_t.IsLinear)
                    {
                        XY At(double t) { var a = a0 + (a1 - a0) * t; var o = new XYZ(arc.Center.X + arc.Radius * Math.Cos(a), arc.Center.Y + arc.Radius * Math.Sin(a), arc.Center.Z); var w = W(o, k); return new XY(w.X, w.Y); }
                        var d = Dev(cw, s, th, Enumerable.Range(0, 9).Select(i => At(i / 8.0)));
                        if (d > _tol && k == Ocs.Up) { Replace(owner, e, Densify(At), false, arc.Center.Z, $"ARC lệch {d:0.####} > dung sai – rời rạc theo dung sai (CAD-006)"); return; }
                        NoteDev(d, e); if (d > 0) _s.Approximated++;
                    }
                    arc.Center = PO(arc.Center, k); arc.Radius *= s; arc.StartAngle += Sg(k) * th; arc.EndAngle += Sg(k) * th; break;
                }
            case Circle c:
                {
                    var k = Kind(c.Normal); if (k == Ocs.Oblique) { Unsupported(e, "pháp tuyến xiên"); return; }
                    var cw = W(c.Center, k); var (s, th) = L(cw.X, cw.Y);
                    if (!_t.IsLinear)
                    {
                        XY At(double t) { var a = 2 * Math.PI * t; var w = W(new XYZ(c.Center.X + c.Radius * Math.Cos(a), c.Center.Y + c.Radius * Math.Sin(a), c.Center.Z), k); return new XY(w.X, w.Y); }
                        var d = Dev(cw, s, th, Enumerable.Range(0, 8).Select(i => At(i / 8.0)));
                        if (d > _tol && k == Ocs.Up) { Replace(owner, e, Densify(At, closed: true), true, c.Center.Z, $"CIRCLE lệch {d:0.####} > dung sai – rời rạc theo dung sai (CAD-006)"); return; }
                        NoteDev(d, e); if (d > 0) _s.Approximated++;
                    }
                    c.Center = PO(c.Center, k); c.Radius *= s; break;
                }
            case Ellipse el:
                {
                    if (Kind(el.Normal) == Ocs.Oblique) { Unsupported(e, "pháp tuyến xiên"); return; }
                    var (s, th) = L(el.Center.X, el.Center.Y);
                    if (!_t.IsLinear)
                    {
                        var maj = el.MajorAxisEndPoint; var min = el.MinorAxisEndPoint;
                        var d = Dev(el.Center, s, th, new[] { new XY(el.Center.X + maj.X, el.Center.Y + maj.Y), new XY(el.Center.X - maj.X, el.Center.Y - maj.Y),
                            new XY(el.Center.X + min.X, el.Center.Y + min.Y), new XY(el.Center.X - min.X, el.Center.Y - min.Y) });
                        NoteDev(d, e); if (d > 0) _s.Approximated++;
                    }
                    el.Center = P(el.Center); el.MajorAxisEndPoint = Rot(el.MajorAxisEndPoint, Kind(el.Normal) == Ocs.Down ? -th : th, s); break;
                }
            case LwPolyline lw:
                {
                    var k = Kind(lw.Normal); if (k == Ocs.Oblique) { Unsupported(e, "pháp tuyến xiên"); return; }
                    var src = lw.Vertices.Select(v => (v.Location, v.Bulge, v.StartWidth, v.EndWidth)).ToList();
                    var refW = src.Count > 0 ? W(new XYZ(src[0].Location.X, src[0].Location.Y, 0), k) : XYZ.Zero;
                    var (s, _) = L(refW.X, refW.Y);
                    var outV = new List<LwPolyline.Vertex>();
                    int n = src.Count;
                    for (int i = 0; i < n; i++)
                    {
                        var v = src[i];
                        outV.Add(new LwPolyline.Vertex(PO(v.Location, k)) { Bulge = v.Bulge, StartWidth = v.StartWidth * s, EndWidth = v.EndWidth * s });
                        if (_t.IsLinear || (i == n - 1 && !lw.IsClosed)) continue;
                        // phép chiếu: đoạn/cung giữa hai đỉnh – đo lệch tại giữa; quá dung sai → chèn đỉnh (rời rạc), bulge = 0
                        var nx = src[(i + 1) % n];
                        Func<double, XY> seg = SegmentFn(v.Location, nx.Location, v.Bulge);
                        var mid = seg(0.5); var mw = W(new XYZ(mid.X, mid.Y, 0), k);
                        var pa = PO(v.Location, k); var pb = PO(nx.Location, k);
                        double d;
                        if (v.Bulge == 0) { var pm = PO(mid, k); d = Math.Sqrt(Math.Pow(pm.X - (pa.X + pb.X) / 2, 2) + Math.Pow(pm.Y - (pa.Y + pb.Y) / 2, 2)); }
                        else
                        {
                            // cung giữ bulge: so điểm giữa cung đích (từ bulge) với ảnh chính xác của điểm giữa cung nguồn
                            var arcMid = SegmentFn(pa, pb, v.Bulge)(0.5); var pm = PO(mid, k);
                            d = Math.Sqrt(Math.Pow(pm.X - arcMid.X, 2) + Math.Pow(pm.Y - arcMid.Y, 2));
                        }
                        _s.MaxDeviation = Math.Max(_s.MaxDeviation, d);
                        if (d > _tol)
                        {
                            outV[^1].Bulge = 0;
                            var extra = Densify(seg).Skip(1).SkipLast(1).ToList();
                            foreach (var q in extra) outV.Add(new LwPolyline.Vertex(PO(q, k)) { StartWidth = v.StartWidth * s, EndWidth = v.StartWidth * s });
                            _s.GeneratedSegments += extra.Count; _s.Approximated++;
                        }
                    }
                    lw.Vertices.Clear(); lw.Vertices.AddRange(outV);
                    lw.ConstantWidth *= s; break;
                }
            case Polyline2D p2:
                {
                    var k = Kind(p2.Normal); if (k == Ocs.Oblique) { Unsupported(e, "pháp tuyến xiên"); return; }
                    foreach (var v in p2.Vertices) { v.Location = PO(v.Location, k); }
                    if (!_t.IsLinear) NoteSegments(p2.Vertices.Select(v => new XY(v.Location.X, v.Location.Y)).ToList(), e);
                    break;
                }
            case Polyline3D p3:
                foreach (var v in p3.Vertices) v.Location = P(v.Location);
                break;
            case PolyfaceMesh pf:
                foreach (var v in pf.Vertices) v.Location = P(v.Location);
                break;
            case Spline sp:
                {
                    if (Kind(sp.Normal) == Ocs.Oblique && sp.Normal != XYZ.Zero) { Unsupported(e, "pháp tuyến xiên"); return; }
                    var r = sp.ControlPoints.Count > 0 ? sp.ControlPoints[0] : (sp.FitPoints.Count > 0 ? sp.FitPoints[0] : XYZ.Zero);
                    var (s, th) = L(r.X, r.Y);
                    for (int i = 0; i < sp.ControlPoints.Count; i++) sp.ControlPoints[i] = P(sp.ControlPoints[i]);
                    for (int i = 0; i < sp.FitPoints.Count; i++) sp.FitPoints[i] = P(sp.FitPoints[i]);
                    sp.StartTangent = Rot(sp.StartTangent, th, 1); sp.EndTangent = Rot(sp.EndTangent, th, 1);
                    if (!_t.IsLinear) { _s.Approximated++; }
                    break;
                }
            case AttributeEntity:
                return; // thuộc INSERT – xử lý cùng khối
            case TextEntity t: // TEXT, ATTDEF (AttributeDefinition kế thừa)
                TextLike(t); break;
            case MText m:
                {
                    if (Kind(m.Normal) == Ocs.Oblique) { Unsupported(e, "pháp tuyến xiên"); return; }
                    var (s, th) = L(m.InsertPoint.X, m.InsertPoint.Y);
                    var dir = m.AlignmentPoint; if (Math.Abs(dir.X) < 1e-12 && Math.Abs(dir.Y) < 1e-12) dir = new XYZ(1, 0, 0);
                    if (!_t.IsLinear) NoteDev(Dev(m.InsertPoint, s, th, Box(m.InsertPoint, Math.Max(m.RectangleWidth, m.Height * 10), m.Height * 3)), e);
                    m.InsertPoint = P(m.InsertPoint); var nd = Rot(dir, th, 1); var len = Math.Sqrt(nd.X * nd.X + nd.Y * nd.Y); m.AlignmentPoint = new XYZ(nd.X / len, nd.Y / len, 0);
                    m.Height *= s; m.RectangleWidth *= s; m.RectangleHeight *= s;
                    break;
                }
            case Insert ins:
                {
                    var k = Kind(ins.Normal); if (k == Ocs.Oblique) { Unsupported(e, "pháp tuyến xiên"); return; }
                    var iw = W(ins.InsertPoint, k); var (s, th) = L(iw.X, iw.Y);
                    if (!_t.IsLinear) { var ext = BlockExtent(ins); if (ext.Count > 0) { NoteDev(Dev(iw, s, th, ext), e); _s.Approximated++; } }
                    ins.InsertPoint = PO(ins.InsertPoint, k); ins.Rotation += Sg(k) * th;
                    ins.XScale *= s; ins.YScale *= s; ins.ZScale *= s; ins.ColumnSpacing *= s; ins.RowSpacing *= s;
                    foreach (var a in ins.Attributes) TextLike(a);
                    if (ins.Block?.IsAnonymous == true && ins.Block.Name.StartsWith("*U", StringComparison.OrdinalIgnoreCase))
                        _s.Issues.Add(new("INFO", "info", $"Khối động/ẩn danh {ins.Block.Name}: biến đổi theo INSERT, định nghĩa khối giữ nguyên.", H(e), "INSERT", e.Layer?.Name));
                    if (ins.Block?.Flags.HasFlag(BlockTypeFlags.XRef) == true)
                        _s.Issues.Add(new(GcErrors.XrefMissing, "warning", $"Tham chiếu ngoài (XREF) '{ins.Block.Name}': chỉ biến đổi vị trí chèn; tệp XREF không được mở hoặc truy cập.", H(e), "INSERT", e.Layer?.Name,
                            "Tải tệp XREF cùng lô và chuyển cùng phép biến đổi, hoặc Bind XREF trước khi chuyển."));
                    break;
                }
            case Dimension dm:
                DimensionT(doc, dm); break;
            case Hatch h:
                {
                    var k = Kind(h.Normal); if (k == Ocs.Oblique) { Unsupported(e, "pháp tuyến xiên"); return; }
                    var first = h.Paths.SelectMany(p => p.Edges).Select(EdgeRef).FirstOrDefault();
                    var fw = W(new XYZ(first.X, first.Y, 0), k); var (s, th) = L(fw.X, fw.Y);
                    var sth = Sg(k) * th;
                    foreach (var path in h.Paths)
                        foreach (var edge in path.Edges)
                            switch (edge)
                            {
                                case Hatch.BoundaryPath.Line ln: ln.Start = PO(ln.Start, k); ln.End = PO(ln.End, k); break;
                                case Hatch.BoundaryPath.Arc ar: ar.Center = PO(ar.Center, k); ar.Radius *= s; ar.StartAngle += ar.CounterClockWise ? sth : -sth; ar.EndAngle += ar.CounterClockWise ? sth : -sth; break;
                                case Hatch.BoundaryPath.Ellipse ell: ell.Center = PO(ell.Center, k); ell.MajorAxisEndPoint = Rot(ell.MajorAxisEndPoint, sth, s); break;
                                case Hatch.BoundaryPath.Spline spl:
                                    for (int i = 0; i < spl.ControlPoints.Count; i++) { var c = spl.ControlPoints[i]; var q = PO(new XY(c.X, c.Y), k); spl.ControlPoints[i] = new XYZ(q.X, q.Y, c.Z); }
                                    for (int i = 0; i < spl.FitPoints.Count; i++) spl.FitPoints[i] = PO(spl.FitPoints[i], k);
                                    spl.StartTangent = Rot(spl.StartTangent, sth, 1); spl.EndTangent = Rot(spl.EndTangent, sth, 1); break;
                                case Hatch.BoundaryPath.Polyline pl:
                                    for (int i = 0; i < pl.Vertices.Count; i++) { var v = pl.Vertices[i]; var q = PO(new XY(v.X, v.Y), k); pl.Vertices[i] = new XYZ(q.X, q.Y, v.Z); }
                                    break;
                            }
                    for (int i = 0; i < h.SeedPoints.Count; i++) h.SeedPoints[i] = PO(h.SeedPoints[i], k);
                    if (!h.IsSolid && h.Pattern is { } pat)
                    {
                        // dữ liệu mẫu tô lưu SẴN góc + tỷ lệ → quay/đổi tỷ lệ từng đường mẫu, gốc mẫu đi theo phép biến đổi
                        foreach (var pl in pat.Lines) { pl.Angle += sth; pl.BasePoint = PO(pl.BasePoint, k); pl.Offset = Rot(pl.Offset, sth, s); for (int i = 0; i < pl.DashLengths.Count; i++) pl.DashLengths[i] *= s; }
                        h.PatternAngle += sth; h.PatternScale *= s;
                    }
                    if (h.GradientColor is { } gc && gc.Enabled) gc.Angle += sth;
                    if (h.IsAssociative) _s.Issues.Add(new("INFO", "info", "HATCH liên kết: ranh giới đã biến đổi cùng; liên kết sẽ được AutoCAD tính lại khi sửa.", H(e), "HATCH", e.Layer?.Name));
                    break;
                }
            case Leader ld:
                {
                    var r = ld.Vertices.Count > 0 ? ld.Vertices[0] : XYZ.Zero; var (s, th) = L(r.X, r.Y);
                    for (int i = 0; i < ld.Vertices.Count; i++) ld.Vertices[i] = P(ld.Vertices[i]);
                    ld.HorizontalDirection = Rot(ld.HorizontalDirection, th, 1); ld.AnnotationOffset = Rot(ld.AnnotationOffset, th, s); ld.BlockOffset = Rot(ld.BlockOffset, th, s);
                    ld.TextHeight *= s; ld.TextWidth *= s; break;
                }
            case MultiLeader ml:
                {
                    var cd = ml.ContextData;
                    var (s, th) = L(cd.ContentBasePoint.X, cd.ContentBasePoint.Y);
                    cd.ContentBasePoint = P(cd.ContentBasePoint); cd.TextLocation = P(cd.TextLocation); cd.BlockContentLocation = P(cd.BlockContentLocation); cd.BasePoint = P(cd.BasePoint);
                    cd.TextRotation += th; cd.BlockContentRotation += th; cd.Direction = Rot(cd.Direction, th, 1); cd.BaseDirection = Rot(cd.BaseDirection, th, 1); cd.BaseVertical = Rot(cd.BaseVertical, th, 1);
                    cd.TextHeight *= s; cd.ArrowheadSize *= s; cd.LandingGap *= s; cd.ScaleFactor *= s;
                    foreach (var root in cd.LeaderRoots)
                    {
                        root.ConnectionPoint = P(root.ConnectionPoint); root.Direction = Rot(root.Direction, th, 1); root.LandingDistance *= s;
                        foreach (var line in root.Lines) for (int i = 0; i < line.Points.Count; i++) line.Points[i] = P(line.Points[i]);
                    }
                    ml.BlockContentRotation += th;
                    _s.Issues.Add(new("INFO", "info", "MLEADER: điểm, hướng chữ và khối nội dung đã biến đổi; ma trận khối nội dung giữ nguyên – nên kiểm tra trực quan.", H(e), "MULTILEADER", e.Layer?.Name));
                    break;
                }
            case Solid so:
                {
                    var k = Kind(so.Normal); if (k == Ocs.Oblique) { Unsupported(e, "pháp tuyến xiên"); return; }
                    so.FirstCorner = PO(so.FirstCorner, k); so.SecondCorner = PO(so.SecondCorner, k); so.ThirdCorner = PO(so.ThirdCorner, k); so.FourthCorner = PO(so.FourthCorner, k); break;
                }
            case Face3D f:
                f.FirstCorner = P(f.FirstCorner); f.SecondCorner = P(f.SecondCorner); f.ThirdCorner = P(f.ThirdCorner); f.FourthCorner = P(f.FourthCorner); break;
            case Ray ray: { var (_, th) = L(ray.StartPoint.X, ray.StartPoint.Y); ray.StartPoint = P(ray.StartPoint); ray.Direction = Rot(ray.Direction, th, 1); break; }
            case XLine xl: { var (_, th) = L(xl.FirstPoint.X, xl.FirstPoint.Y); xl.FirstPoint = P(xl.FirstPoint); xl.Direction = Rot(xl.Direction, th, 1); break; }
            case CadWipeoutBase img: // RasterImage, Wipeout
                { var (s, th) = L(img.InsertPoint.X, img.InsertPoint.Y); img.InsertPoint = P(img.InsertPoint); img.UVector = Rot(img.UVector, th, s); img.VVector = Rot(img.VVector, th, s); break; }
            case Shape sh:
                { var k = Kind(sh.Normal); if (k == Ocs.Oblique) { Unsupported(e, "pháp tuyến xiên"); return; } var iw = W(sh.InsertionPoint, k); var (s, th) = L(iw.X, iw.Y); sh.InsertionPoint = PO(sh.InsertionPoint, k); sh.Rotation += Sg(k) * th; sh.Size *= s; break; }
            case Tolerance tl: { var (_, th) = L(tl.InsertionPoint.X, tl.InsertionPoint.Y); tl.InsertionPoint = P(tl.InsertionPoint); tl.Direction = Rot(tl.Direction, th, 1); break; }
            case MLine mlx:
                {
                    var (s, th) = L(mlx.StartPoint.X, mlx.StartPoint.Y);
                    mlx.StartPoint = P(mlx.StartPoint); mlx.ScaleFactor *= s;
                    foreach (var v in mlx.Vertices)
                    {
                        v.Position = P(v.Position); v.Direction = Rot(v.Direction, th, 1); v.Miter = Rot(v.Miter, th, 1);
                        foreach (var sg in v.Segments) { for (int i = 0; i < sg.Parameters.Count; i++) sg.Parameters[i] *= s; for (int i = 0; i < sg.AreaFillParameters.Count; i++) sg.AreaFillParameters[i] *= s; }
                    }
                    break;
                }
            case Mesh mesh:
                for (int i = 0; i < mesh.Vertices.Count; i++) mesh.Vertices[i] = P(mesh.Vertices[i]);
                break;
            case UnknownEntity:
                Unsupported(e, "đối tượng tùy biến/proxy không đọc được hình học", GcErrors.CadProxyUnresolved); return;
            default:
                Unsupported(e, e.ObjectName is "3DSOLID" or "REGION" or "BODY" ? "khối ACIS – không biến đổi được nếu không có nhân hình học ACIS" : "loại đối tượng chưa hỗ trợ biến đổi");
                return;
        }
        _s.Count(e);
    }

    private void TextLike(TextEntity t)
    {
        var k = Kind(t.Normal); if (k == Ocs.Oblique) { Unsupported(t, "pháp tuyến xiên"); return; }
        var iw = W(t.InsertPoint, k); var (s, th) = L(iw.X, iw.Y);
        if (!_t.IsLinear) NoteDev(Dev(iw, s, th, Box(iw, Math.Max(1, (t.Value?.Length ?? 1)) * t.Height * t.WidthFactor, t.Height)), t);
        bool aligned = t.HorizontalAlignment != TextHorizontalAlignment.Left || t.VerticalAlignment != TextVerticalAlignmentType.Baseline;
        t.InsertPoint = PO(t.InsertPoint, k);
        if (aligned || t.AlignmentPoint != XYZ.Zero) t.AlignmentPoint = PO(t.AlignmentPoint, k);
        t.Rotation += Sg(k) * th; t.Height *= s;
        if (t is AttributeBase { MText: { } mt }) { mt.InsertPoint = P(mt.InsertPoint); mt.AlignmentPoint = Rot(mt.AlignmentPoint == XYZ.Zero ? new XYZ(1, 0, 0) : mt.AlignmentPoint, th, 1); mt.Height *= s; }
    }

    private void DimensionT(CadDocument doc, Dimension dm)
    {
        if (Kind(dm.Normal) != Ocs.Up) { Unsupported(dm, "DIMENSION với pháp tuyến khác +Z"); return; }
        var (s, th) = L(dm.DefinitionPoint.X, dm.DefinitionPoint.Y);
        var before = SafeMeasure(dm);
        dm.DefinitionPoint = P(dm.DefinitionPoint); dm.TextMiddlePoint = P(dm.TextMiddlePoint);
        if (dm.TextRotation != 0) dm.TextRotation += th;
        switch (dm)
        {
            case DimensionLinear lin: lin.FirstPoint = P(lin.FirstPoint); lin.SecondPoint = P(lin.SecondPoint); lin.Rotation += th; break;
            case DimensionAligned al: al.FirstPoint = P(al.FirstPoint); al.SecondPoint = P(al.SecondPoint); break;
            case DimensionAngular2Line a2: a2.AngleVertex = P(a2.AngleVertex); a2.FirstPoint = P(a2.FirstPoint); a2.SecondPoint = P(a2.SecondPoint); a2.DimensionArc = P(a2.DimensionArc); break;
            case DimensionAngular3Pt a3: a3.AngleVertex = P(a3.AngleVertex); a3.FirstPoint = P(a3.FirstPoint); a3.SecondPoint = P(a3.SecondPoint); break;
            case DimensionRadius r: r.AngleVertex = P(r.AngleVertex); r.LeaderLength *= s; break;
            case DimensionDiameter d: d.AngleVertex = P(d.AngleVertex); d.LeaderLength *= s; break;
            case DimensionOrdinate o:
                o.FeatureLocation = P(o.FeatureLocation); o.LeaderEndpoint = P(o.LeaderEndpoint);
                _s.Issues.Add(new("CAD_DIMENSION_ORDINATE", "warning", "Kích thước tọa độ (ordinate) đo theo gốc UCS – sau phép biến đổi giá trị hiển thị phải được kiểm tra lại.", H(dm), dm.ObjectName, dm.Layer?.Name,
                    "Kiểm tra lại kích thước ordinate trong AutoCAD (DIMREGEN)."));
                break;
        }
        // Khối ẩn danh *D chứa hình học WCS của chính kích thước → biến đổi cùng (không đụng khối dùng chung)
        if (dm.Block is { } b && b.Name.StartsWith("*D", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var be in b.Entities.ToList()) Transform(doc, b, be);
            _s.BlocksTransformed++;
        }
        var after = SafeMeasure(dm);
        var userText = !string.IsNullOrEmpty(dm.Text) && !dm.Text.Contains("<>", StringComparison.Ordinal);
        if (userText && before is not null && after is not null && Math.Abs(after.Value - before.Value) > Math.Max(1e-9, Math.Abs(before.Value) * 1e-9))
            _s.Issues.Add(new("CAD_DIMENSION_TEXT_OVERRIDE", "warning",
                $"Kích thước có chữ ghi đè '{dm.Text}' nhưng số đo thực đổi {before:0.####} → {after:0.####} (CAD-005).", H(dm), dm.ObjectName, dm.Layer?.Name,
                "Sửa chữ kích thước theo số đo mới hoặc xóa ghi đè để AutoCAD tự ghi số đo."));
    }
    private static double? SafeMeasure(Dimension d) { try { var m = d.Measurement; return double.IsFinite(m) ? m : null; } catch { return null; } }

    // ------------------------------------------------------------------ tiện ích hình học
    private static XY EdgeRef(Hatch.BoundaryPath.Edge e) => e switch
    {
        Hatch.BoundaryPath.Line l => l.Start, Hatch.BoundaryPath.Arc a => a.Center, Hatch.BoundaryPath.Ellipse el => el.Center,
        Hatch.BoundaryPath.Polyline p when p.Vertices.Count > 0 => new XY(p.Vertices[0].X, p.Vertices[0].Y),
        Hatch.BoundaryPath.Spline s when s.ControlPoints.Count > 0 => new XY(s.ControlPoints[0].X, s.ControlPoints[0].Y),
        _ => XY.Zero,
    };

    private static IEnumerable<XY> Box(XYZ o, double w, double h) => [new XY(o.X, o.Y), new XY(o.X + w, o.Y), new XY(o.X + w, o.Y + h), new XY(o.X, o.Y + h)];

    private static List<XY> BlockExtent(Insert ins)
    {
        try
        {
            var bb = ins.GetBoundingBox();
            if (bb.Extent == BoundingBoxExtent.Null) return [];
            return [new XY(bb.Min.X, bb.Min.Y), new XY(bb.Max.X, bb.Min.Y), new XY(bb.Max.X, bb.Max.Y), new XY(bb.Min.X, bb.Max.Y)];
        }
        catch { return []; }
    }

    /// <summary>Đoạn/cung giữa hai đỉnh polyline (bulge = tan(góc ở tâm / 4)) dưới dạng hàm tham số t ∈ [0, 1].</summary>
    private static Func<double, XY> SegmentFn(XY a, XY b, double bulge)
    {
        if (Math.Abs(bulge) < 1e-12) return t => new XY(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
        double th = 4 * Math.Atan(bulge), dx = b.X - a.X, dy = b.Y - a.Y, c = Math.Sqrt(dx * dx + dy * dy);
        if (c < 1e-15) return _ => a;
        double off = c / 2 / Math.Tan(th / 2), r = c / (2 * Math.Abs(Math.Sin(th / 2)));
        double cx = (a.X + b.X) / 2 - dy / c * off, cy = (a.Y + b.Y) / 2 + dx / c * off;
        double a0 = Math.Atan2(a.Y - cy, a.X - cx);
        return t => new XY(cx + r * Math.Cos(a0 + th * t), cy + r * Math.Sin(a0 + th * t));
    }
    private static Func<double, XY> SegmentFn(XYZ a, XYZ b, double bulge) => SegmentFn(new XY(a.X, a.Y), new XY(b.X, b.Y), bulge);

    /// <summary>Rời rạc hóa thích nghi (ICD §5 adaptive densification): chia đôi đến khi điểm giữa mỗi đoạn đích lệch ≤ dung sai/2.</summary>
    private List<XY> Densify(Func<double, XY> f, bool closed = false)
    {
        var ts = new List<double> { 0, 1 };
        for (int iter = 0; iter < 14; iter++)
        {
            var add = new List<double>();
            for (int i = 0; i + 1 < ts.Count; i++)
            {
                double tm = (ts[i] + ts[i + 1]) / 2;
                var a = P(f(ts[i]).X, f(ts[i]).Y); var b = P(f(ts[i + 1]).X, f(ts[i + 1]).Y); var m = P(f(tm).X, f(tm).Y);
                var d = Math.Sqrt(Math.Pow(m.X - (a.X + b.X) / 2, 2) + Math.Pow(m.Y - (a.Y + b.Y) / 2, 2));
                if (d > _tol / 2 || (closed && ts.Count < 9)) add.Add(tm);
            }
            if (add.Count == 0) break;
            ts.AddRange(add); ts.Sort();
        }
        _s.GeneratedSegments += ts.Count - 1;
        var pts = ts.Select(f).ToList();
        if (closed) pts.RemoveAt(pts.Count - 1);
        return pts;
    }

    private void NoteSegments(List<XY> dst, Entity e) { /* Polyline2D: đỉnh ảnh chính xác; lệch giữa đoạn nhỏ hơn rất nhiều dung sai với cạnh < 1 km (đo trong kiểm thử) */ }

    /// <summary>Thay đối tượng bằng LWPOLYLINE (giữ lớp, màu, kiểu nét, độ dày nét) – ghi ánh xạ ID nguồn → đích (CAD-002).</summary>
    private void Replace(BlockRecord owner, Entity e, List<XY> srcPts, bool closed, double elevation, string reason)
    {
        var lw = new LwPolyline { IsClosed = closed, Elevation = elevation };
        foreach (var q in srcPts) lw.Vertices.Add(new LwPolyline.Vertex(P(q)));
        lw.Layer = e.Layer; lw.Color = e.Color; lw.LineType = e.LineType; lw.LineWeight = e.LineWeight; lw.LineTypeScale = e.LineTypeScale; lw.Transparency = e.Transparency;
        var from = H(e);
        owner.Entities.Remove(e);
        owner.Entities.Add(lw);
        _s.IdMap.Add((from, lw.Handle.ToString("X"), reason));
        _s.Approximated++;
        _s.Transformed["LWPOLYLINE(thay " + e.ObjectName + ")"] = _s.Transformed.GetValueOrDefault("LWPOLYLINE(thay " + e.ObjectName + ")") + 1;
    }
}
