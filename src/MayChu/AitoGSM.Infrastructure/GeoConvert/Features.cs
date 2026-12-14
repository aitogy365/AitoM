using System.Text;
using ACadSharp;
using ACadSharp.Entities;
using ACadSharp.Tables;
using ACadSharp.Types.Units;
using AitoMonitoring.Domain.GeoConvert;
using CSMath;

namespace AitoMonitoring.Infrastructure.GeoConvert;

/// <summary>Đối tượng địa lý trung gian giữa DWG – KML – bảng. Tọa độ (X, Y, Z?) theo hệ đang xét (phẳng: E, N; địa lý: lon, lat).</summary>
public sealed class GcFeature
{
    public string Kind { get; init; } = "Point";          // Point | Line | Polygon
    public string Layer { get; set; } = "0";
    public string? Name { get; set; }
    public string? Description { get; set; }
    public List<(double X, double Y, double? Z)> Coords { get; set; } = [];
    public List<List<(double X, double Y, double? Z)>> Holes { get; set; } = [];
    public Dictionary<string, string> Attributes { get; } = new(StringComparer.Ordinal);
    public string? SourceId { get; set; }
    public int? AciColor { get; set; }
    public string? Rgb { get; set; }
}

public sealed class FeatureStats
{
    public Dictionary<string, int> Converted { get; } = new();
    public Dictionary<string, int> NotRepresentable { get; } = new();
    public List<GcIssue> Issues { get; } = [];
    public int GeneratedSegments { get; set; }
    public double MaxDeviation { get; set; }
    public void Ok(string k) => Converted[k] = Converted.GetValueOrDefault(k) + 1;
    public void Lost(string k, string why, string? id = null, string? layer = null)
    {
        NotRepresentable[k] = NotRepresentable.GetValueOrDefault(k) + 1;
        if (NotRepresentable[k] <= 20) Issues.Add(new("NOT_REPRESENTABLE", "warning", $"{k}: {why}", id, k, layer));
    }
}

/// <summary>Trích DWG → đối tượng địa lý (để xuất KML/KMZ, bảng điểm). Cung/tròn/bulge rời rạc theo dung sai (đơn vị bản vẽ).</summary>
public static class CadToFeatures
{
    public sealed record Options(bool Texts = true, bool Blocks = true, bool Vertices = false, bool KeepZ = false);

    public static List<GcFeature> Extract(CadDocument doc, double tol, Options o, FeatureStats st)
    {
        var list = new List<GcFeature>();
        foreach (var e in doc.ModelSpace.Entities)
        {
            var layer = e.Layer?.Name ?? "0";
            var aci = e.Color.IsByLayer ? e.Layer?.Color.Index : e.Color.Index;
            GcFeature F(string kind) => new() { Kind = kind, Layer = layer, SourceId = e.Handle.ToString("X"), AciColor = aci is >= 1 and <= 255 ? aci : null };
            double? Z(double z) => o.KeepZ ? z : null;
            var down = CadIO.NormalOf(e) is { Z: < 0 };
            if (CadIO.NormalOf(e) is { } nn && (Math.Abs(nn.X) > 1e-9 || Math.Abs(nn.Y) > 1e-9)) { st.Lost(e.ObjectName, "pháp tuyến xiên", e.Handle.ToString("X"), layer); continue; }
            (double, double) W(double x, double y) => down ? (-x, y) : (x, y);
            switch (e)
            {
                case Point p: { var f = F("Point"); f.Coords.Add((p.Location.X, p.Location.Y, Z(p.Location.Z))); list.Add(f); st.Ok("POINT"); break; }
                case Line l:
                    { var f = F("Line"); f.Coords.Add((l.StartPoint.X, l.StartPoint.Y, Z(l.StartPoint.Z))); f.Coords.Add((l.EndPoint.X, l.EndPoint.Y, Z(l.EndPoint.Z))); list.Add(f); st.Ok("LINE"); break; }
                case LwPolyline lw when lw.Vertices.Count > 0:
                    {
                        var pts = new List<(double, double, double?)>();
                        int n = lw.Vertices.Count;
                        for (int i = 0; i < n; i++)
                        {
                            var v = lw.Vertices[i]; var (x, y) = W(v.Location.X, v.Location.Y);
                            pts.Add((x, y, Z(lw.Elevation)));
                            if (i == n - 1 && !lw.IsClosed) break;
                            if (v.Bulge != 0)
                            {
                                var nx = lw.Vertices[(i + 1) % n];
                                foreach (var q in ArcPoints(v.Location, nx.Location, down ? -v.Bulge : v.Bulge, tol, down)) pts.Add((q.X, q.Y, Z(lw.Elevation)));
                                st.GeneratedSegments++;
                            }
                        }
                        var f = F(lw.IsClosed && n >= 3 ? "Polygon" : "Line");
                        if (lw.IsClosed && n >= 3) pts.Add(pts[0]);
                        f.Coords = pts; list.Add(f); st.Ok("LWPOLYLINE"); break;
                    }
                case Polyline2D p2:
                    {
                        var pts = p2.Vertices.Select(v => { var (x, y) = W(v.Location.X, v.Location.Y); return (x, y, Z(p2.Elevation)); }).ToList();
                        if (pts.Count == 0) break;
                        if (p2.Vertices.Any(v => v.Bulge != 0)) st.Issues.Add(new("APPROXIMATED", "info", "POLYLINE 2D có cung: lấy theo đỉnh", e.Handle.ToString("X"), "POLYLINE", layer));
                        var closed = p2.IsClosed && pts.Count >= 3; if (closed) pts.Add(pts[0]);
                        var f = F(closed ? "Polygon" : "Line"); f.Coords = pts; list.Add(f); st.Ok("POLYLINE"); break;
                    }
                case Polyline3D p3:
                    {
                        var pts = p3.Vertices.Select(v => (v.Location.X, v.Location.Y, Z(v.Location.Z))).ToList();
                        if (pts.Count == 0) break;
                        var closed = p3.IsClosed && pts.Count >= 3; if (closed) pts.Add(pts[0]);
                        var f = F(closed ? "Polygon" : "Line"); f.Coords = pts; list.Add(f); st.Ok("POLYLINE"); break;
                    }
                case Arc a:
                    {
                        double a0 = a.StartAngle, a1 = a.EndAngle; if (a1 < a0) a1 += 2 * Math.PI;
                        var f = F("Line"); f.Coords = Circ(a.Center, a.Radius, a0, a1, tol).Select(q => { var (x, y) = W(q.X, q.Y); return (x, y, Z(a.Center.Z)); }).ToList();
                        list.Add(f); st.Ok("ARC"); st.GeneratedSegments += f.Coords.Count - 1; break;
                    }
                case Circle c:
                    {
                        var f = F("Polygon"); f.Coords = Circ(c.Center, c.Radius, 0, 2 * Math.PI, tol).Select(q => { var (x, y) = W(q.X, q.Y); return (x, y, Z(c.Center.Z)); }).ToList();
                        list.Add(f); st.Ok("CIRCLE"); st.GeneratedSegments += f.Coords.Count - 1; break;
                    }
                case Ellipse el:
                    {
                        var pts = new List<(double, double, double?)>();
                        double t0 = el.StartParameter, t1 = el.EndParameter; if (t1 <= t0) t1 += 2 * Math.PI;
                        var maj = el.MajorAxisEndPoint; var r = el.RadiusRatio;
                        int nseg = Math.Max(16, (int)Math.Ceiling((t1 - t0) / Math.Acos(Math.Max(-1, 1 - tol / Math.Max(1e-9, Math.Sqrt(maj.X * maj.X + maj.Y * maj.Y))))));
                        nseg = Math.Min(nseg, 2000);
                        for (int i = 0; i <= nseg; i++)
                        {
                            var t = t0 + (t1 - t0) * i / nseg; double ct = Math.Cos(t), s = Math.Sin(t);
                            pts.Add((el.Center.X + maj.X * ct - maj.Y * r * s, el.Center.Y + maj.Y * ct + maj.X * r * s, Z(el.Center.Z)));
                        }
                        var f = F(el.IsFullEllipse ? "Polygon" : "Line"); f.Coords = pts; list.Add(f); st.Ok("ELLIPSE"); st.GeneratedSegments += nseg; break;
                    }
                case Spline sp:
                    {
                        var src = sp.FitPoints.Count >= 2 ? sp.FitPoints : sp.ControlPoints;
                        if (src.Count < 2) { st.Lost("SPLINE", "không đủ điểm", e.Handle.ToString("X"), layer); break; }
                        var f = F("Line"); f.Coords = src.Select(q => (q.X, q.Y, Z(q.Z))).ToList(); list.Add(f); st.Ok("SPLINE");
                        st.Issues.Add(new("APPROXIMATED", "info", $"SPLINE xấp xỉ theo {(sp.FitPoints.Count >= 2 ? "điểm khớp" : "đa giác điều khiển")}", e.Handle.ToString("X"), "SPLINE", layer));
                        break;
                    }
                case Insert ins when o.Blocks:
                    {
                        var (x, y) = W(ins.InsertPoint.X, ins.InsertPoint.Y);
                        var f = F("Point"); f.Coords.Add((x, y, Z(ins.InsertPoint.Z)));
                        f.Attributes["KHOI"] = ins.Block?.Name ?? "";
                        foreach (var at in ins.Attributes) if (!string.IsNullOrEmpty(at.Tag)) f.Attributes[at.Tag] = at.Value ?? "";
                        f.Name = ins.Attributes.FirstOrDefault(a => !string.IsNullOrWhiteSpace(a.Value))?.Value ?? ins.Block?.Name;
                        list.Add(f); st.Ok("INSERT"); break;
                    }
                case TextEntity t when o.Texts && t is not AttributeBase:
                    { var (x, y) = W(t.InsertPoint.X, t.InsertPoint.Y); var f = F("Point"); f.Coords.Add((x, y, Z(t.InsertPoint.Z))); f.Name = t.Value; f.Attributes["CHU"] = t.Value ?? ""; list.Add(f); st.Ok("TEXT"); break; }
                case MText m when o.Texts:
                    { var f = F("Point"); f.Coords.Add((m.InsertPoint.X, m.InsertPoint.Y, Z(m.InsertPoint.Z))); f.Name = m.PlainText; f.Attributes["CHU"] = m.PlainText ?? ""; list.Add(f); st.Ok("MTEXT"); break; }
                case Hatch h:
                    {
                        var rings = new List<List<(double, double, double?)>>();
                        foreach (var path in h.Paths)
                        {
                            var ring = new List<(double, double, double?)>();
                            foreach (var edge in path.Edges)
                                switch (edge)
                                {
                                    case Hatch.BoundaryPath.Polyline pl:
                                        for (int i = 0; i < pl.Vertices.Count; i++)
                                        {
                                            var v = pl.Vertices[i]; var (x, y) = W(v.X, v.Y); ring.Add((x, y, null));
                                            if (v.Z != 0 && (i + 1 < pl.Vertices.Count || pl.IsClosed))
                                            {
                                                var nx = pl.Vertices[(i + 1) % pl.Vertices.Count];
                                                foreach (var q in ArcPoints(new XY(v.X, v.Y), new XY(nx.X, nx.Y), down ? -v.Z : v.Z, tol, down)) ring.Add((q.X, q.Y, null));
                                            }
                                        }
                                        break;
                                    case Hatch.BoundaryPath.Line ln: { var (x, y) = W(ln.Start.X, ln.Start.Y); ring.Add((x, y, null)); break; }
                                    case Hatch.BoundaryPath.Arc ar:
                                        {
                                            // DXF: cạnh cung chiều kim đồng hồ lưu góc đổi dấu → cung thực từ −start giảm dần tới −end
                                            double a0 = ar.CounterClockWise ? ar.StartAngle : -ar.EndAngle, a1 = ar.CounterClockWise ? ar.EndAngle : -ar.StartAngle;
                                            if (a1 < a0) a1 += 2 * Math.PI;
                                            var pts = Circ(new XYZ(ar.Center.X, ar.Center.Y, 0), ar.Radius, a0, a1, tol);
                                            if (!ar.CounterClockWise) pts.Reverse();
                                            foreach (var q in pts) { var (x, y) = W(q.X, q.Y); ring.Add((x, y, null)); }
                                            break;
                                        }
                                    default: st.Lost("HATCH", $"cạnh biên {edge.GetType().Name} chưa chuyển sang vùng", e.Handle.ToString("X"), layer); break;
                                }
                            if (ring.Count >= 3) { ring.Add(ring[0]); rings.Add(ring); }
                        }
                        if (rings.Count == 0) { st.Lost("HATCH", "không có biên khép kín", e.Handle.ToString("X"), layer); break; }
                        // vòng có diện tích lớn nhất là biên ngoài, còn lại là lỗ (GIS-001 holes)
                        var outer = rings.OrderByDescending(r => Math.Abs(Area(r))).First();
                        var f = F("Polygon"); f.Coords = outer; f.Holes = rings.Where(r => !ReferenceEquals(r, outer)).ToList(); list.Add(f); st.Ok("HATCH"); break;
                    }
                case AttributeEntity or AttributeDefinition: break;
                default: st.Lost(e.ObjectName, "không có biểu diễn tương đương trong KML/bảng điểm", e.Handle.ToString("X"), layer); break;
            }
            if (o.Vertices && list.Count > 0 && list[^1].SourceId == e.Handle.ToString("X") && list[^1].Kind != "Point") { /* đỉnh xuất ở TableIO */ }
        }
        return list;
    }

    private static double Area(List<(double X, double Y, double? Z)> r) { double a = 0; for (int i = 0; i + 1 < r.Count; i++) a += r[i].X * r[i + 1].Y - r[i + 1].X * r[i].Y; return a / 2; }

    private static List<XY> Circ(XYZ c, double r, double a0, double a1, double tol)
    {
        var step = r > tol ? 2 * Math.Acos(1 - tol / r) : Math.PI / 8;
        int n = Math.Clamp((int)Math.Ceiling((a1 - a0) / step), 8, 4000);
        return Enumerable.Range(0, n + 1).Select(i => { var a = a0 + (a1 - a0) * i / n; return new XY(c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a)); }).ToList();
    }

    /// <summary>Các điểm trong (không gồm đầu/cuối) của cung bulge giữa a và b.</summary>
    private static IEnumerable<XY> ArcPoints(XY a, XY b, double bulge, double tol, bool flipX)
    {
        if (flipX) { a = new XY(-a.X, a.Y); b = new XY(-b.X, b.Y); }
        double th = 4 * Math.Atan(bulge), dx = b.X - a.X, dy = b.Y - a.Y, c = Math.Sqrt(dx * dx + dy * dy);
        if (c < 1e-12) yield break;
        double off = c / 2 / Math.Tan(th / 2), r = c / (2 * Math.Abs(Math.Sin(th / 2)));
        double cx = (a.X + b.X) / 2 - dy / c * off, cy = (a.Y + b.Y) / 2 + dx / c * off, a0 = Math.Atan2(a.Y - cy, a.X - cx);
        var step = r > tol ? 2 * Math.Acos(1 - tol / r) : Math.PI / 8;
        int n = Math.Clamp((int)Math.Ceiling(Math.Abs(th) / step), 2, 2000);
        for (int i = 1; i < n; i++) yield return new XY(cx + r * Math.Cos(a0 + th * i / n), cy + r * Math.Sin(a0 + th * i / n));
    }
}

/// <summary>Đối tượng địa lý → DWG (KML/KMZ → DWG, bảng → DWG) – GIS-003. Tọa độ đã ở hệ đích (đơn vị bản vẽ).</summary>
public static class FeaturesToCad
{
    public sealed record Options(bool Labels = true, double LabelHeight = 2.0, bool KeepZ = false, UnitsType Units = UnitsType.Meters);

    public static CadDocument Build(IEnumerable<GcFeature> features, Options o, FeatureStats st)
    {
        var doc = new CadDocument(ACadVersion.AC1032);
        doc.Header.InsUnits = o.Units;
        var layers = new Dictionary<string, Layer>(StringComparer.OrdinalIgnoreCase);
        Layer L(string name, int? aci)
        {
            var n = SafeLayer(name);
            if (!layers.TryGetValue(n, out var l)) { l = new Layer(n); if (aci is >= 1 and <= 255) l.Color = new Color((short)aci.Value); doc.Layers.Add(l); layers[n] = l; }
            return l;
        }
        foreach (var f in features)
        {
            var lay = L(f.Layer, f.AciColor);
            switch (f.Kind)
            {
                case "Point":
                    {
                        var (x, y, z) = f.Coords[0];
                        doc.Entities.Add(new Point(new XYZ(x, y, o.KeepZ ? z ?? 0 : 0)) { Layer = lay });
                        if (o.Labels && !string.IsNullOrWhiteSpace(f.Name))
                            doc.Entities.Add(new TextEntity { Value = f.Name!, InsertPoint = new XYZ(x + o.LabelHeight * 0.5, y + o.LabelHeight * 0.5, o.KeepZ ? z ?? 0 : 0), Height = o.LabelHeight, Layer = lay });
                        st.Ok("Point"); break;
                    }
                case "Line":
                case "Polygon":
                    {
                        foreach (var ring in new[] { f.Coords }.Concat(f.Holes))
                        {
                            if (ring.Count < 2) continue;
                            var closed = f.Kind == "Polygon";
                            var pts = closed && ring.Count > 2 && ring[0].X == ring[^1].X && ring[0].Y == ring[^1].Y ? ring.Take(ring.Count - 1).ToList() : ring;
                            if (o.KeepZ && pts.Any(p => p.Z is not null && p.Z != pts[0].Z))
                            {
                                var p3 = new Polyline3D { Layer = lay }; foreach (var p in pts) p3.Vertices.Add(new Vertex3D(new XYZ(p.X, p.Y, p.Z ?? 0)));
                                if (closed) p3.IsClosed = true;
                                doc.Entities.Add(p3);
                            }
                            else
                            {
                                var lw = new LwPolyline { IsClosed = closed, Layer = lay, Elevation = o.KeepZ ? pts[0].Z ?? 0 : 0 };
                                foreach (var p in pts) lw.Vertices.Add(new LwPolyline.Vertex(new XY(p.X, p.Y)));
                                doc.Entities.Add(lw);
                            }
                        }
                        if (o.Labels && !string.IsNullOrWhiteSpace(f.Name) && f.Coords.Count > 0)
                        {
                            var c = f.Coords[0];
                            doc.Entities.Add(new TextEntity { Value = f.Name!, InsertPoint = new XYZ(c.X, c.Y, 0), Height = o.LabelHeight, Layer = lay });
                        }
                        if (f.Holes.Count > 0) st.Issues.Add(new("POLYGON_HOLES", "info", $"Vùng '{f.Name}' có {f.Holes.Count} lỗ: vẽ thành polyline khép kín cùng lớp (DWG không có kiểu vùng có lỗ tương đương).", f.SourceId, "Polygon", f.Layer));
                        st.Ok(f.Kind); break;
                    }
            }
        }
        return doc;
    }

    /// <summary>Tên lớp hợp lệ AutoCAD: bỏ ký tự cấm &lt;&gt;/\":;?*|=` và cắt 255 ký tự.</summary>
    public static string SafeLayer(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "0";
        var sb = new StringBuilder();
        foreach (var ch in s.Trim()) sb.Append("<>/\\\":;?*|=`,".Contains(ch) || char.IsControl(ch) ? '_' : ch);
        var r = sb.ToString();
        return r.Length > 255 ? r[..255] : r;
    }
}
