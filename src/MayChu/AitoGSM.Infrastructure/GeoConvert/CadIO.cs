using System.Text.RegularExpressions;
using ACadSharp;
using ACadSharp.Entities;
using ACadSharp.IO;
using ACadSharp.Tables;
using AitoMonitoring.Domain.GeoConvert;
using ACadSharp.Types.Units;
using CSMath;

namespace AitoMonitoring.Infrastructure.GeoConvert;

/// <summary>Kiểm kê bản vẽ (ICD CadInventory).</summary>
public sealed record CadInventory(
    string Version, string Units, Dictionary<string, int> EntityTypeCounts, Dictionary<string, int> LayerCounts, int LayerTotal, int BlockCount,
    List<string> XrefList, Dictionary<string, int> UnsupportedEntities, double[]? Bbox, int ModelSpaceCount, int PaperSpaceCount, List<string> Warnings,
    int ProxyObjectCount, string? CodePage);

public static partial class CadIO
{
    /// <summary>Đơn vị (INSUNITS) → mét. Không suy đoán: bản vẽ không ghi đơn vị → null (người dùng phải chọn).</summary>
    public static double? UnitToMetre(UnitsType u) => u switch
    {
        UnitsType.Millimeters => 0.001, UnitsType.Centimeters => 0.01, UnitsType.Meters => 1, UnitsType.Kilometers => 1000,
        UnitsType.Inches => 0.0254, UnitsType.Feet => 0.3048, UnitsType.USSurveyFeet => 1200.0 / 3937, UnitsType.Decimeters => 0.1,
        _ => null,
    };

    [GeneratedRegex("Unlisted object with DXF name (\\S+) has been read as an Unknown(Entity|NonGraphicalObject)")]
    private static partial Regex UnknownRx();

    /// <summary>Đọc DWG/DXF; gom thông báo của thư viện để phát hiện proxy/đối tượng tùy biến bị bỏ khi đọc (CAD-007 – không bỏ âm thầm).</summary>
    public static (CadDocument Doc, Dictionary<string, int> ProxyEntities, Dictionary<string, int> ProxyObjects, List<string> Notes) Read(string path, bool dxf)
    {
        var pe = new Dictionary<string, int>(); var po = new Dictionary<string, int>(); var notes = new List<string>();
        void On(object? s, NotificationEventArgs e)
        {
            if (e.NotificationType == NotificationType.None) return;
            var m = UnknownRx().Match(e.Message ?? "");
            if (m.Success) { var d = m.Groups[2].Value == "Entity" ? pe : po; d[m.Groups[1].Value] = d.GetValueOrDefault(m.Groups[1].Value) + 1; return; }
            if (e.NotificationType is NotificationType.Error && notes.Count < 200) notes.Add(e.Message ?? "");
        }
        CadDocument doc = dxf
            ? DxfReader.Read(path, On)
            : DwgReader.Read(path, new DwgReaderConfiguration { Failsafe = true }, On);
        return (doc, pe, po, notes);
    }

    public static CadInventory Inspect(CadDocument doc, Dictionary<string, int> proxyEntities, Dictionary<string, int> proxyObjects)
    {
        var types = new Dictionary<string, int>(); var layers = new Dictionary<string, int>(); var unsupported = new Dictionary<string, int>(proxyEntities);
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var e in doc.ModelSpace.Entities)
        {
            types[e.ObjectName] = types.GetValueOrDefault(e.ObjectName) + 1;
            var ln = e.Layer?.Name ?? "0"; layers[ln] = layers.GetValueOrDefault(ln) + 1;
            if (e is UnknownEntity or Solid3D or Region) unsupported[e.ObjectName] = unsupported.GetValueOrDefault(e.ObjectName) + 1;
            try
            {
                var b = e.GetBoundingBox();
                // ACadSharp 3.8 tính khung bao của đối tượng pháp tuyến −Z theo tọa độ OCS → lật X về WCS
                if (NormalOf(e) is { Z: < 0 } nz && Math.Abs(nz.X) < 1e-9 && Math.Abs(nz.Y) < 1e-9) b = new BoundingBox(new XYZ(-b.Max.X, b.Min.Y, b.Min.Z), new XYZ(-b.Min.X, b.Max.Y, b.Max.Z));
                if (b.Extent != BoundingBoxExtent.Null && double.IsFinite(b.Min.X) && double.IsFinite(b.Max.X) && e is not XLine and not Ray)
                { minX = Math.Min(minX, b.Min.X); minY = Math.Min(minY, b.Min.Y); maxX = Math.Max(maxX, b.Max.X); maxY = Math.Max(maxY, b.Max.Y); }
            }
            catch { /* đối tượng không có khung bao */ }
        }
        var xrefs = doc.BlockRecords.Where(b => b.Flags.HasFlag(ACadSharp.Blocks.BlockTypeFlags.XRef) || b.Flags.HasFlag(ACadSharp.Blocks.BlockTypeFlags.XRefOverlay))
            .Select(b => b.Name).ToList();
        var warnings = new List<string>();
        if (proxyEntities.Count > 0) warnings.Add($"{proxyEntities.Values.Sum()} đối tượng tùy biến/proxy ({string.Join(", ", proxyEntities.Select(kv => $"{kv.Key}×{kv.Value}"))}) – thư viện không đọc được hình học, sẽ MẤT nếu ghi lại");
        if (proxyObjects.Count > 0) warnings.Add($"{proxyObjects.Values.Sum()} đối tượng dữ liệu tùy biến (không hình học: {string.Join(", ", proxyObjects.Keys.Take(6))}) – không ghi lại được");
        if (xrefs.Count > 0) warnings.Add($"{xrefs.Count} tham chiếu ngoài (XREF): {string.Join(", ", xrefs.Take(10))} – không mở tệp ngoài");
        var units = doc.Header.InsUnits.ToString();
        if (UnitToMetre(doc.Header.InsUnits) is null) warnings.Add($"Bản vẽ không ghi đơn vị đo rõ ràng (INSUNITS = {units}) – phải chọn đơn vị tọa độ trước khi chuyển hệ");
        var paper = doc.PaperSpace?.Entities.Count() ?? 0;
        return new CadInventory(doc.Header.Version.ToString(), units, types, layers, doc.Layers.Count(), doc.BlockRecords.Count(b => !b.Name.StartsWith('*')),
            xrefs, unsupported, minX <= maxX ? [minX, minY, maxX, maxY] : null, doc.ModelSpace.Entities.Count(), paper, warnings, proxyObjects.Values.Sum(),
            doc.Header.CodePage);
    }

    public static XYZ? NormalOf(Entity e) => e switch
    {
        Circle c => c.Normal, LwPolyline l => l.Normal, Insert i => i.Normal, TextEntity t => t.Normal, Hatch h => h.Normal, Solid s => s.Normal,
        Polyline2D p => p.Normal, Shape sh => sh.Normal, Point pt => pt.Normal, _ => null,
    };

    /// <summary>Ghi DWG cùng phiên bản nguồn nếu thư viện hỗ trợ, không thì AC1032 (2018) và cảnh báo.</summary>
    public static (string Version, string? Warning) WriteDwg(CadDocument doc, string path)
    {
        var v = doc.Header.Version;
        try
        {
            DwgWriter.Write(path, doc);
            return (v.ToString(), null);
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or ArgumentException)
        {
            if (File.Exists(path)) File.Delete(path);
            doc.Header.Version = ACadVersion.AC1032;
            DwgWriter.Write(path, doc);
            return ("AC1032", $"Phiên bản {v} chưa ghi được ({ex.Message}) – đã ghi AutoCAD 2018 (AC1032).");
        }
    }

    public static void WriteDxf(CadDocument doc, string path) => DxfWriter.Write(path, doc, false);

    /// <summary>Điểm đặc trưng của một đối tượng (để đối chiếu vị trí trước/sau) – null nếu không có.</summary>
    public static XYZ? KeyPoint(Entity e) => e switch
    {
        Point p => p.Location, Line l => l.StartPoint, Circle c when c.Normal.Z > 0 => c.Center, TextEntity t when t.Normal.Z > 0 => t.InsertPoint, MText m => m.InsertPoint,
        Insert i when i.Normal.Z > 0 => i.InsertPoint,
        LwPolyline lw when lw.Vertices.Count > 0 && lw.Normal.Z > 0 => new XYZ(lw.Vertices[0].Location.X, lw.Vertices[0].Location.Y, lw.Elevation),
        Ellipse el => el.Center, _ => null,
    };
}

/// <summary>
/// Xác minh đầu ra DWG/DXF (CAD-008): đọc lại tệp kết quả bằng bộ đọc độc lập với bộ nhớ đã biến đổi, đối chiếu kiểm kê trước/sau (số đối tượng theo loại,
/// số lớp, số khối), khung bao, và vị trí điểm đặc trưng so với ảnh chính xác của bản vẽ NGUỒN (đọc lại từ tệp gốc).
/// </summary>
public static class CadVerifier
{
    public sealed record Result(bool Reopened, Dictionary<string, (int Before, int After)> Counts, int LayersBefore, int LayersAfter, int BlocksBefore, int BlocksAfter,
        int PointsChecked, double MaxPointError, List<string> Problems);

    /// <summary>Tóm tắt nhẹ của một bản vẽ (để đối chiếu mà không giữ hai bản vẽ trong bộ nhớ cùng lúc).</summary>
    public sealed record Summary(Dictionary<string, int> Counts, int Layers, int Blocks, Dictionary<ulong, (string Type, XYZ P)> Keys);

    public static Summary Summarize(CadDocument d) => new(
        d.ModelSpace.Entities.GroupBy(e => e.ObjectName).ToDictionary(g => g.Key, g => g.Count()), d.Layers.Count(), d.BlockRecords.Count(),
        d.ModelSpace.Entities.Select(e => (e, k: CadIO.KeyPoint(e))).Where(x => x.k is not null).GroupBy(x => x.e.Handle).ToDictionary(g => g.Key, g => (g.First().e.ObjectName, g.First().k!.Value)));

    /// <summary>Đọc tệp → tóm tắt → bỏ bản vẽ khỏi bộ nhớ (bản vẽ lớn tốn ~5–10 KB/đối tượng trong ACadSharp).</summary>
    public static Summary SummarizeFile(string path, bool dxf)
    {
        var s = Summarize(CadIO.Read(path, dxf).Doc);
        GC.Collect(2, GCCollectionMode.Aggressive, true, true);
        return s;
    }

    public static Result Verify(string sourcePath, bool sourceDxf, string outputPath, bool outDxf, IPlaneTransform t, double unitToMetre, CadTransformStats stats, double tol, Summary? source = null)
    {
        var problems = new List<string>();
        Summary src, outp;
        try { src = source ?? SummarizeFile(sourcePath, sourceDxf); }
        catch (Exception ex) { return new(false, [], 0, 0, 0, 0, 0, 0, ["Không đọc lại được tệp nguồn: " + ex.Message]); }
        try { outp = SummarizeFile(outputPath, outDxf); }
        catch (Exception ex) { return new(false, [], 0, 0, 0, 0, 0, 0, ["Tệp kết quả KHÔNG mở lại được: " + ex.Message]); }
        var before = src.Counts; var after = outp.Counts;
        var replaced = stats.IdMap.Count;
        var counts = before.Keys.Union(after.Keys).ToDictionary(k => k, k => (before.GetValueOrDefault(k), after.GetValueOrDefault(k)));
        int totalBefore = before.Values.Sum(), totalAfter = after.Values.Sum();
        if (totalBefore != totalAfter) problems.Add($"Tổng số đối tượng mô hình {totalBefore} → {totalAfter}");
        foreach (var (k, (b, a)) in counts)
            if (b != a && !(k == "LWPOLYLINE" && a - b <= replaced) && !(replaced > 0 && a < b && stats.IdMap.Any(m => m.Reason.Contains(k, StringComparison.OrdinalIgnoreCase))))
                problems.Add($"{k}: {b} → {a}");
        if (src.Layers != outp.Layers) problems.Add($"Số lớp {src.Layers} → {outp.Layers}");
        if (src.Blocks != outp.Blocks) problems.Add($"Số khối {src.Blocks} → {outp.Blocks}");
        // vị trí điểm đặc trưng: so theo handle (handle được giữ khi ghi)
        int n = 0; double maxErr = 0; double u = unitToMetre;
        foreach (var (h, (type, kp)) in src.Keys)
        {
            if (!outp.Keys.TryGetValue(h, out var o) || o.Type != type) continue;
            var exp = t.IsLinear ? t.Apply(kp.X, kp.Y) : Scale(t.Apply(kp.X * u, kp.Y * u), 1 / u);
            var err = Math.Sqrt(Math.Pow(o.P.X - exp.X, 2) + Math.Pow(o.P.Y - exp.Y, 2));
            maxErr = Math.Max(maxErr, err); n++;
            if (Math.Abs(o.P.Z - kp.Z) > 1e-9 && type != "LWPOLYLINE") problems.Add($"Z của {type} {h:X} bị đổi {kp.Z} → {o.P.Z} (không được đổi cao độ – CRS-007)");
        }
        if (maxErr > tol) problems.Add($"Vị trí điểm đặc trưng lệch tối đa {maxErr:0.######} > dung sai {tol}");
        return new(true, counts, src.Layers, outp.Layers, src.Blocks, outp.Blocks, n, maxErr, problems.Take(50).ToList());
    }
    private static (double X, double Y) Scale((double X, double Y) p, double k) => (p.X * k, p.Y * k);
}
