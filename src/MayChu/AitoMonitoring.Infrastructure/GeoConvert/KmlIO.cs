using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace AitoMonitoring.Infrastructure.GeoConvert;

/// <summary>Giới hạn giải nén an toàn (NFR-004: chống zip bomb, path traversal).</summary>
public sealed record ZipLimits(int MaxEntries = 2000, long MaxTotalBytes = 512L * 1024 * 1024, double MaxRatio = 200);

public static class SafeZip
{
    /// <summary>Kiểm tra toàn bộ mục trong zip TRƯỚC khi đọc: số mục, tổng dung lượng giải nén, tỷ lệ nén, tên mục (không tuyệt đối, không "..").</summary>
    public static string? Check(ZipArchive z, ZipLimits lim)
    {
        if (z.Entries.Count > lim.MaxEntries) return $"Tệp nén có {z.Entries.Count} mục (> {lim.MaxEntries})";
        long total = 0;
        foreach (var e in z.Entries)
        {
            var n = e.FullName.Replace('\\', '/');
            if (n.StartsWith('/') || n.Contains("../", StringComparison.Ordinal) || n.Contains(':') || n == "..") return $"Tên mục không an toàn: {e.FullName}";
            total += e.Length;
            if (total > lim.MaxTotalBytes) return "Dung lượng giải nén vượt giới hạn";
            if (e.CompressedLength > 0 && (double)e.Length / e.CompressedLength > lim.MaxRatio && e.Length > 10_000_000) return $"Tỷ lệ nén bất thường ở {e.FullName} (nghi zip bomb)";
        }
        return null;
    }
}

/// <summary>
/// KML 2.2 / KMZ (GIS-001…GIS-003). Ghi: lon,lat[,alt] WGS84; thư mục theo lớp; style theo màu lớp; ExtendedData giữ thuộc tính; altitudeMode
/// clampToGround khi không giữ cao độ. Đọc: XML không DTD, không thực thể ngoài; Point/LineString/LinearRing/Polygon (lỗ)/MultiGeometry;
/// đối tượng khác (Model, GroundOverlay, gx:Track…) báo "không biểu diễn tương đương".
/// </summary>
public static class KmlIO
{
    private const string Ns = "http://www.opengis.net/kml/2.2";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static void Write(Stream s, string docName, IReadOnlyList<GcFeature> features, bool absoluteAltitude, string? description = null)
    {
        using var w = XmlWriter.Create(s, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true, CloseOutput = false });
        w.WriteStartDocument();
        w.WriteStartElement("kml", Ns);
        w.WriteStartElement("Document");
        w.WriteElementString("name", docName);
        if (description is not null) w.WriteElementString("description", description);
        var colors = features.Select(f => f.AciColor ?? 7).Distinct().ToList();
        foreach (var c in colors)
        {
            var (r, g, b) = Aci(c);
            var abgr = $"ff{b:x2}{g:x2}{r:x2}";
            w.WriteStartElement("Style"); w.WriteAttributeString("id", $"c{c}");
            w.WriteStartElement("LineStyle"); w.WriteElementString("color", abgr); w.WriteElementString("width", "2"); w.WriteEndElement();
            w.WriteStartElement("PolyStyle"); w.WriteElementString("color", $"55{b:x2}{g:x2}{r:x2}"); w.WriteEndElement();
            w.WriteStartElement("IconStyle"); w.WriteElementString("color", abgr); w.WriteElementString("scale", "0.8"); w.WriteEndElement();
            w.WriteEndElement();
        }
        foreach (var grp in features.GroupBy(f => f.Layer).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            w.WriteStartElement("Folder");
            w.WriteElementString("name", grp.Key);
            foreach (var f in grp)
            {
                w.WriteStartElement("Placemark");
                if (!string.IsNullOrEmpty(f.Name)) w.WriteElementString("name", Clean(f.Name));
                if (!string.IsNullOrEmpty(f.Description)) w.WriteElementString("description", Clean(f.Description));
                w.WriteElementString("styleUrl", $"#c{f.AciColor ?? 7}");
                if (f.Attributes.Count > 0 || f.SourceId is not null)
                {
                    w.WriteStartElement("ExtendedData");
                    if (f.SourceId is not null) Data(w, "HANDLE", f.SourceId);
                    foreach (var (k, v) in f.Attributes) Data(w, k, v);
                    w.WriteEndElement();
                }
                switch (f.Kind)
                {
                    case "Point": w.WriteStartElement("Point"); Alt(w, absoluteAltitude); w.WriteElementString("coordinates", C(f.Coords, absoluteAltitude)); w.WriteEndElement(); break;
                    case "Line": w.WriteStartElement("LineString"); Alt(w, absoluteAltitude); w.WriteElementString("coordinates", C(f.Coords, absoluteAltitude)); w.WriteEndElement(); break;
                    case "Polygon":
                        w.WriteStartElement("Polygon"); Alt(w, absoluteAltitude);
                        Ring(w, "outerBoundaryIs", f.Coords, absoluteAltitude);
                        foreach (var h in f.Holes) Ring(w, "innerBoundaryIs", h, absoluteAltitude);
                        w.WriteEndElement(); break;
                }
                w.WriteEndElement();
            }
            w.WriteEndElement();
        }
        w.WriteEndElement(); w.WriteEndElement(); w.WriteEndDocument();
    }

    private static string Clean(string s) => new(s.Where(ch => ch == '\t' || ch == '\n' || ch == '\r' || ch >= ' ').ToArray());
    private static void Data(XmlWriter w, string k, string v) { w.WriteStartElement("Data"); w.WriteAttributeString("name", Clean(k)); w.WriteElementString("value", Clean(v)); w.WriteEndElement(); }
    private static void Alt(XmlWriter w, bool abs) => w.WriteElementString("altitudeMode", abs ? "absolute" : "clampToGround");
    private static void Ring(XmlWriter w, string el, List<(double X, double Y, double? Z)> r, bool abs)
    {
        w.WriteStartElement(el); w.WriteStartElement("LinearRing"); w.WriteElementString("coordinates", C(Close(r), abs)); w.WriteEndElement(); w.WriteEndElement();
    }
    private static List<(double X, double Y, double? Z)> Close(List<(double X, double Y, double? Z)> r) =>
        r.Count > 0 && (r[0].X != r[^1].X || r[0].Y != r[^1].Y) ? [.. r, r[0]] : r;
    /// <summary>lon,lat[,alt] – 9 chữ số thập phân (≈ 0,1 mm), không làm tròn trước khi tính.</summary>
    private static string C(List<(double X, double Y, double? Z)> pts, bool alt) =>
        string.Join(" ", pts.Select(p => alt && p.Z is { } z ? string.Create(Inv, $"{p.X:0.#########},{p.Y:0.#########},{z:0.####}") : string.Create(Inv, $"{p.X:0.#########},{p.Y:0.#########}")));

    public static void WriteKmz(Stream s, string docName, IReadOnlyList<GcFeature> features, bool absoluteAltitude, string? description = null)
    {
        using var z = new ZipArchive(s, ZipArchiveMode.Create, leaveOpen: true);
        var e = z.CreateEntry("doc.kml", CompressionLevel.Optimal);
        using var es = e.Open();
        Write(es, docName, features, absoluteAltitude, description);
    }

    // ------------------------------------------------------------------ đọc
    public static List<GcFeature> ReadKmz(Stream s, FeatureStats st, ZipLimits lim)
    {
        using var z = new ZipArchive(s, ZipArchiveMode.Read, leaveOpen: true);
        if (SafeZip.Check(z, lim) is { } bad) throw new GcSecurityException(bad);
        var kml = z.Entries.FirstOrDefault(e => e.FullName.Equals("doc.kml", StringComparison.OrdinalIgnoreCase))
            ?? z.Entries.FirstOrDefault(e => e.FullName.EndsWith(".kml", StringComparison.OrdinalIgnoreCase))
            ?? throw new GcFileException("KMZ không có tệp .kml");
        var others = z.Entries.Count(e => e != kml && !e.FullName.EndsWith('/'));
        if (others > 0) st.Issues.Add(new("KMZ_RESOURCES", "info", $"KMZ có {others} tài nguyên kèm (biểu tượng/ảnh) – không chuyển sang DWG."));
        using var ks = kml.Open();
        return Read(ks, st);
    }

    public static List<GcFeature> Read(Stream s, FeatureStats st)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = true, IgnoreWhitespace = true, MaxCharactersFromEntities = 0, CloseInput = false };
        var doc = new XmlDocument { XmlResolver = null };
        try { using var r = XmlReader.Create(s, settings); doc.Load(r); }
        catch (XmlException ex) { throw new GcFileException("KML không hợp lệ: " + ex.Message); }
        if (doc.DocumentElement?.LocalName != "kml") throw new GcFileException("Không phải tệp KML (thiếu thẻ <kml>)");
        var list = new List<GcFeature>();
        Walk(doc.DocumentElement, [], list, st);
        return list;
    }

    private static void Walk(XmlElement el, List<string> path, List<GcFeature> list, FeatureStats st)
    {
        foreach (XmlNode n in el.ChildNodes)
        {
            if (n is not XmlElement c) continue;
            switch (c.LocalName)
            {
                case "Document":
                case "Folder":
                    {
                        var name = Child(c, "name");
                        var p = c.LocalName == "Folder" && !string.IsNullOrWhiteSpace(name) ? [.. path, name!] : path;
                        Walk(c, p, list, st); break;
                    }
                case "Placemark": Placemark(c, path, list, st); break;
                case "GroundOverlay": case "ScreenOverlay": case "PhotoOverlay": case "NetworkLink":
                    st.Lost(c.LocalName, c.LocalName == "NetworkLink" ? "liên kết mạng – không tải dữ liệu bên ngoài (NFR-004)" : "lớp ảnh – không có đối tượng DWG tương đương"); break;
            }
        }
    }

    private static string? Child(XmlElement e, string name) => e.ChildNodes.OfType<XmlElement>().FirstOrDefault(x => x.LocalName == name)?.InnerText?.Trim();

    private static void Placemark(XmlElement pm, List<string> path, List<GcFeature> list, FeatureStats st)
    {
        var name = Child(pm, "name"); var desc = Child(pm, "description");
        var attrs = new Dictionary<string, string>();
        foreach (var ed in pm.ChildNodes.OfType<XmlElement>().Where(x => x.LocalName == "ExtendedData"))
            foreach (var d in ed.GetElementsByTagName("*").OfType<XmlElement>())
            {
                if (d.LocalName == "Data" && d.GetAttribute("name") is { Length: > 0 } k) attrs[k] = d.ChildNodes.OfType<XmlElement>().FirstOrDefault(x => x.LocalName == "value")?.InnerText ?? "";
                else if (d.LocalName == "SimpleData" && d.GetAttribute("name") is { Length: > 0 } k2) attrs[k2] = d.InnerText;
            }
        var layer = path.Count > 0 ? string.Join(" - ", path) : "KML";
        foreach (var g in pm.ChildNodes.OfType<XmlElement>()) Geometry(g, name, desc, attrs, layer, list, st);
    }

    private static void Geometry(XmlElement g, string? name, string? desc, Dictionary<string, string> attrs, string layer, List<GcFeature> list, FeatureStats st)
    {
        GcFeature F(string kind) { var f = new GcFeature { Kind = kind, Layer = layer, Name = name, Description = desc }; foreach (var (k, v) in attrs) f.Attributes[k] = v; return f; }
        switch (g.LocalName)
        {
            case "Point": { var f = F("Point"); f.Coords = Coords(g); if (f.Coords.Count == 1) { list.Add(f); st.Ok("Point"); } else st.Lost("Point", "tọa độ không hợp lệ"); break; }
            case "LineString": { var f = F("Line"); f.Coords = Coords(g); if (f.Coords.Count >= 2) { list.Add(f); st.Ok("LineString"); } else st.Lost("LineString", "ít hơn 2 điểm"); break; }
            case "LinearRing": { var f = F("Polygon"); f.Coords = Coords(g); if (f.Coords.Count >= 3) { list.Add(f); st.Ok("LinearRing"); } break; }
            case "Polygon":
                {
                    var f = F("Polygon");
                    foreach (var b in g.ChildNodes.OfType<XmlElement>())
                    {
                        var ring = b.ChildNodes.OfType<XmlElement>().FirstOrDefault(x => x.LocalName == "LinearRing");
                        if (ring is null) continue;
                        if (b.LocalName == "outerBoundaryIs") f.Coords = Coords(ring); else if (b.LocalName == "innerBoundaryIs") f.Holes.Add(Coords(ring));
                    }
                    if (f.Coords.Count >= 3) { list.Add(f); st.Ok("Polygon"); } else st.Lost("Polygon", "thiếu biên ngoài");
                    break;
                }
            case "MultiGeometry": foreach (var c in g.ChildNodes.OfType<XmlElement>()) Geometry(c, name, desc, attrs, layer, list, st); break;
            case "Model": case "Track": case "MultiTrack": st.Lost(g.LocalName, "không có đối tượng DWG tương đương"); break;
        }
    }

    private static List<(double X, double Y, double? Z)> Coords(XmlElement g)
    {
        var txt = g.GetElementsByTagName("*").OfType<XmlElement>().FirstOrDefault(x => x.LocalName == "coordinates")?.InnerText ?? "";
        var list = new List<(double, double, double?)>();
        foreach (var tok in txt.Split((char[])[' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries))
        {
            var p = tok.Split(',');
            if (p.Length < 2 || !double.TryParse(p[0], NumberStyles.Float, Inv, out var lon) || !double.TryParse(p[1], NumberStyles.Float, Inv, out var lat)) continue;
            if (Math.Abs(lon) > 180 || Math.Abs(lat) > 90) continue;
            double? z = p.Length > 2 && double.TryParse(p[2], NumberStyles.Float, Inv, out var zz) ? zz : null;
            list.Add((lon, lat, z));
        }
        return list;
    }

    /// <summary>Kiểm tra KML đầu ra hợp lệ (ACC-003): đọc lại, đếm Placemark, tọa độ trong miền kinh/vĩ độ.</summary>
    public static (bool Ok, int Placemarks, string? Error) Validate(Stream s)
    {
        try
        {
            var st = new FeatureStats();
            var f = Read(s, st);
            var bad = f.SelectMany(x => x.Coords).Count(c => Math.Abs(c.X) > 180 || Math.Abs(c.Y) > 90);
            return (bad == 0, f.Count, bad > 0 ? $"{bad} tọa độ ngoài miền kinh/vĩ độ" : null);
        }
        catch (Exception ex) { return (false, 0, ex.Message); }
    }

    /// <summary>Bảng màu AutoCAD ACI 1–9 + xấp xỉ cho chỉ số khác (đủ cho style KML).</summary>
    public static (int R, int G, int B) Aci(int i) => i switch
    {
        1 => (255, 0, 0), 2 => (255, 255, 0), 3 => (0, 255, 0), 4 => (0, 255, 255), 5 => (0, 0, 255), 6 => (255, 0, 255), 7 => (255, 255, 255), 8 => (128, 128, 128), 9 => (192, 192, 192),
        _ => HsvAci(i),
    };
    private static (int, int, int) HsvAci(int i)
    {
        if (i < 10 || i > 249) return i >= 250 ? (51 + (i - 250) * 40, 51 + (i - 250) * 40, 51 + (i - 250) * 40) : (255, 255, 255);
        double h = (i - 10) / 10 * 15, v = (i % 10) < 2 ? 1 : (i % 10) < 4 ? 0.8 : (i % 10) < 6 ? 0.6 : (i % 10) < 8 ? 0.5 : 0.3, s = i % 2 == 0 ? 1 : 0.5;
        double c = v * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = v - c;
        var (r, g, b) = h < 60 ? (c, x, 0d) : h < 120 ? (x, c, 0d) : h < 180 ? (0d, c, x) : h < 240 ? (0d, x, c) : h < 300 ? (x, 0d, c) : (c, 0d, x);
        return ((int)((r + m) * 255), (int)((g + m) * 255), (int)((b + m) * 255));
    }
}

public sealed class GcSecurityException(string message) : Exception(message);
public sealed class GcFileException(string message) : Exception(message);
