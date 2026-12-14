using System.Globalization;
using System.Text.Json;

namespace AitoMonitoring.Api.BanDo;

/// <summary>
/// Đọc tệp vị trí (GIS-R03 SRS-017…027). Không đoán: thiếu cột/giá trị sai → lỗi từng dòng; tọa độ dùng dấu chấm thập phân.
/// CSV bắt buộc cột east/north (Đông/Bắc) – TỪ CHỐI cột X/Y vì hồ sơ trắc địa VN ghi X là Bắc (nguy cơ đảo trục).
/// GeoJSON theo RFC 7946: tọa độ [kinh độ, vĩ độ] WGS84; thành phần thứ 3 là độ cao ellipsoid (không phải cao độ kỹ thuật).
/// </summary>
internal static class ImportParser
{
    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["code"] = "code", ["ma"] = "code", ["mã"] = "code",
        ["east"] = "east", ["dong"] = "east", ["đông"] = "east", ["e"] = "east",
        ["north"] = "north", ["bac"] = "north", ["bắc"] = "north", ["n"] = "north",
        ["object_kind"] = "object_kind", ["loai_doi_tuong"] = "object_kind",
        ["elevation"] = "elevation", ["cao_do"] = "elevation",
        ["elevation_type"] = "elevation_type", ["loai_cao_do"] = "elevation_type",
        ["vertical_datum"] = "vertical_datum", ["moc_cao_do"] = "vertical_datum",
        ["accuracy_m"] = "accuracy_m", ["do_chinh_xac_m"] = "accuracy_m",
    };

    public static (List<GisEndpoints.GeoRow> Rows, List<string> FileErrors) Csv(string text)
    {
        var rows = new List<GisEndpoints.GeoRow>();
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        if (lines.Length == 0 || string.IsNullOrWhiteSpace(lines[0])) return (rows, ["Tệp CSV không có dòng tiêu đề"]);
        var delim = lines[0].Contains(';') ? ';' : ',';
        var header = Split(lines[0], delim).Select(h => h.Trim()).ToList();
        var bad = header.Where(h => h.Equals("x", StringComparison.OrdinalIgnoreCase) || h.Equals("y", StringComparison.OrdinalIgnoreCase)).ToList();
        if (bad.Count > 0) return (rows, ["Không dùng cột X/Y (hồ sơ VN ghi X là Bắc, Y là Đông) – đổi tên thành east/north (Đông/Bắc) cho rõ trục"]);
        var unknown = header.Where(h => h.Length > 0 && !Aliases.ContainsKey(h)).ToList();
        if (unknown.Count > 0) return (rows, [$"Cột không nhận diện: {string.Join(", ", unknown)}"]);
        var idx = header.Select((h, i) => (Key: Aliases.GetValueOrDefault(h, ""), i)).Where(x => x.Key != "").ToDictionary(x => x.Key, x => x.i);
        foreach (var req in new[] { "code", "east", "north" })
            if (!idx.ContainsKey(req)) return (rows, [$"Thiếu cột bắt buộc '{req}'"]);

        for (var n = 1; n < lines.Length; n++)
        {
            if (string.IsNullOrWhiteSpace(lines[n])) continue;
            var cells = Split(lines[n], delim);
            string? Cell(string k) => idx.TryGetValue(k, out var i) && i < cells.Count && cells[i].Trim() is { Length: > 0 } v ? v.Trim() : null;
            var errs = new List<string>();
            double? Number(string k, bool required)
            {
                var v = Cell(k);
                if (v is null) { if (required) errs.Add($"Thiếu {k}"); return null; }
                if (v.Contains(',')) { errs.Add($"{k}: dùng dấu chấm thập phân"); return null; }
                if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d)) return d;
                errs.Add($"{k}: '{v}' không phải số"); return null;
            }
            var code = Cell("code");
            if (code is null) errs.Add("Thiếu mã");
            var e = Number("east", true); var no = Number("north", true);
            var el = Number("elevation", false); var acc = Number("accuracy_m", false);
            rows.Add(new GisEndpoints.GeoRow((Cell("object_kind") ?? "POINT").ToUpperInvariant(), Guid.Empty, code, e ?? 0, no ?? 0, el, Cell("elevation_type"),
                Cell("vertical_datum"), acc, n + 1, errs));
        }
        return (rows, []);
    }

    public static (List<GisEndpoints.GeoRow> Rows, List<string> FileErrors) GeoJson(string text)
    {
        var rows = new List<GisEndpoints.GeoRow>();
        JsonDocument doc;
        try { doc = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 32 }); } catch (JsonException) { return (rows, ["GeoJSON không hợp lệ"]); }
        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("type", out var t) || t.GetString() != "FeatureCollection"
                || !root.TryGetProperty("features", out var feats) || feats.ValueKind != JsonValueKind.Array)
                return (rows, ["Cần FeatureCollection có mảng features"]);
            // Thành viên "crs" (GeoJSON 2008) khác WGS84 → không đoán, từ chối cả tệp.
            if (root.TryGetProperty("crs", out var crs) && crs.GetRawText() is var raw && !raw.Contains("4326", StringComparison.Ordinal) && !raw.Contains("CRS84", StringComparison.Ordinal))
                return (rows, ["GeoJSON khai báo CRS khác WGS84 – chuyển sang EPSG:4326 hoặc nhập CSV kèm CRS nguồn"]);
            var i = 0;
            foreach (var f in feats.EnumerateArray())
            {
                i++;
                var errs = new List<string>();
                var p = f.TryGetProperty("properties", out var pp) && pp.ValueKind == JsonValueKind.Object ? pp : default;
                string? S(string k) => p.ValueKind == JsonValueKind.Object && p.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String && v.GetString()!.Trim() is { Length: > 0 } s ? s : null;
                double? D(string k) => p.ValueKind == JsonValueKind.Object && p.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
                var code = S("code") ?? S("ma");
                if (code is null) errs.Add("Thiếu properties.code");
                double lon = 0, lat = 0; double? h = null;
                if (!f.TryGetProperty("geometry", out var g) || g.ValueKind != JsonValueKind.Object || !g.TryGetProperty("type", out var gt) || gt.GetString() != "Point"
                    || !g.TryGetProperty("coordinates", out var c) || c.ValueKind != JsonValueKind.Array || c.GetArrayLength() is < 2 or > 3
                    || c.EnumerateArray().Any(x => x.ValueKind != JsonValueKind.Number))
                    errs.Add("Chỉ nhận geometry Point [kinh độ, vĩ độ(, độ cao ellipsoid)]");
                else
                {
                    lon = c[0].GetDouble(); lat = c[1].GetDouble();
                    if (c.GetArrayLength() == 3) h = c[2].GetDouble();
                }
                var el = D("elevation"); var et = S("elevation_type");
                if (el is null && h is not null) { el = h; et = "ELLIPSOIDAL"; }
                rows.Add(new GisEndpoints.GeoRow((S("object_kind") ?? "POINT").ToUpperInvariant(), Guid.Empty, code, lon, lat, el, et, S("vertical_datum"), D("accuracy_m"), i, errs));
            }
        }
        return (rows, []);
    }

    /// <summary>Tách CSV có hỗ trợ ô trong ngoặc kép.</summary>
    private static List<string> Split(string line, char delim)
    {
        var res = new List<string>();
        var sb = new System.Text.StringBuilder();
        var q = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (q)
            {
                if (ch == '"' && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                else if (ch == '"') q = false;
                else sb.Append(ch);
            }
            else if (ch == '"') q = true;
            else if (ch == delim) { res.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(ch);
        }
        res.Add(sb.ToString());
        return res;
    }
}
