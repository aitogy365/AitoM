using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using ACadSharp;
using AitoGSM.Infrastructure.GeoConvert;

namespace AitoGSM.Infrastructure.Drawing;

/// <summary>Một lớp của bản vẽ (tên + màu ACI).</summary>
public sealed record DrawingLayer([property: JsonPropertyName("n")] string Name, [property: JsonPropertyName("c")] int? Aci, [property: JsonPropertyName("k")] int Count);

/// <summary>Một đối tượng vẽ: k = L (đường) | G (vùng kín) | P (điểm) | T (chữ); p = tọa độ phẳng [x0, y0, x1, y1…] đơn vị MÉT (X Đông, Y Bắc như bản vẽ).</summary>
public sealed record DrawingItem(
    [property: JsonPropertyName("k")] string Kind, [property: JsonPropertyName("l")] int Layer,
    [property: JsonPropertyName("c"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Aci,
    [property: JsonPropertyName("p")] double[] Points,
    [property: JsonPropertyName("t"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Text);

/// <summary>Dữ liệu vector gọn của một bản vẽ – trình duyệt vẽ bằng canvas (giai đoạn D, Đồ họa kiểu CAD, chủ dự án 15/12/2026).</summary>
public sealed record DrawingVector(
    [property: JsonPropertyName("layers")] IReadOnlyList<DrawingLayer> Layers, [property: JsonPropertyName("items")] IReadOnlyList<DrawingItem> Items,
    [property: JsonPropertyName("bbox")] double[] Bbox);

/// <summary>
/// DWG/DXF → dữ liệu vector gọn (đường, vùng, điểm, chữ theo lớp + màu), quy về MÉT theo đơn vị bản vẽ – dùng lại bộ đọc + bộ tách của AitoGeoConvert
/// (cung/đường cong rời rạc hóa theo dung sai). Tọa độ giữ nguyên hệ của bản vẽ (VN-2000…) để đặt cảm biến bằng phép chuyển hệ tọa độ.
/// </summary>
public static class DrawingConverter
{
    public const int MaxItems = 200_000;
    private static readonly JsonSerializerOptions Json = new() { NumberHandling = JsonNumberHandling.Strict };

    public sealed record Result(DrawingVector Vector, double UnitToMetre, int Lost, IReadOnlyList<string> Notes);

    public static Result Convert(string path, bool dxf, double? unitToMetreOverride = null)
    {
        var (doc, _, _, notes) = CadIO.Read(path, dxf);
        var unit = unitToMetreOverride ?? CadIO.UnitToMetre(doc.Header.InsUnits) ?? 1.0;
        var st = new FeatureStats();
        // dung sai rời rạc hóa cung: 2 cm ngoài thực địa (theo đơn vị bản vẽ)
        var feats = CadToFeatures.Extract(doc, 0.02 / unit, new CadToFeatures.Options(Texts: true, Blocks: true, Vertices: false, KeepZ: false), st);
        if (feats.Count > MaxItems) throw new InvalidOperationException($"Bản vẽ có {feats.Count:N0} đối tượng – tối đa {MaxItems:N0}; tách bản vẽ hoặc xóa lớp không cần.");
        var layerIdx = new Dictionary<string, int>(StringComparer.Ordinal);
        var layers = new List<(string Name, int? Aci, int Count)>();
        var items = new List<DrawingItem>(feats.Count);
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var f in feats)
        {
            if (f.Coords.Count == 0) continue;
            if (!layerIdx.TryGetValue(f.Layer, out var li))
            {
                li = layers.Count; layerIdx[f.Layer] = li;
                var lay = doc.Layers.TryGetValue(f.Layer, out var l) ? l : null;
                layers.Add((f.Layer, lay?.Color.Index is >= 1 and <= 255 ? lay.Color.Index : null, 0));
            }
            layers[li] = (layers[li].Name, layers[li].Aci, layers[li].Count + 1);
            var p = new double[f.Coords.Count * 2];
            for (var i = 0; i < f.Coords.Count; i++)
            {
                double x = Math.Round(f.Coords[i].X * unit, 3), y = Math.Round(f.Coords[i].Y * unit, 3);
                p[2 * i] = x; p[2 * i + 1] = y;
                if (double.IsFinite(x) && double.IsFinite(y)) { minX = Math.Min(minX, x); minY = Math.Min(minY, y); maxX = Math.Max(maxX, x); maxY = Math.Max(maxY, y); }
            }
            var text = f.Attributes.TryGetValue("CHU", out var t) && !string.IsNullOrWhiteSpace(t) ? t.Trim() : null;
            var kind = text is not null ? "T" : f.Kind switch { "Line" => "L", "Polygon" => "G", _ => "P" };
            var aci = f.AciColor == layers[li].Aci ? null : f.AciColor; // trùng màu lớp → bỏ cho gọn
            items.Add(new DrawingItem(kind, li, aci, p, text));
        }
        if (items.Count == 0) throw new InvalidOperationException("Bản vẽ không có đối tượng vẽ được trong Model Space.");
        var vec = new DrawingVector([.. layers.Select(l => new DrawingLayer(l.Name, l.Aci, l.Count))], items, [minX, minY, maxX, maxY]);
        return new Result(vec, unit, st.NotRepresentable.Values.Sum(), notes);
    }

    public static byte[] Pack(DrawingVector v)
    {
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.SmallestSize, leaveOpen: true)) JsonSerializer.Serialize(gz, v, Json);
        return ms.ToArray();
    }
}
