using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AitoGSM.Domain.Gateway;

/// <summary>
/// G0 – Bộ đọc dùng chung cho bản tin của HÃNG (không theo schema Aitogy) – Thiết kế "Kênh truyền dữ liệu" 15/12/2026 §1–3.
/// Một bộ đọc cho MQTT ("…/data" hoặc topic tùy chỉnh) và HTTP mở (POST /api/v1/ingest/{mã}); sau này dùng lại cho kênh tệp (G3).
/// Dạng bản tin: JSON phẳng, JSON lồng/mảng (đường dẫn "a.b", "data[0].v", mảng bản ghi), CSV (một hoặc nhiều dòng), key=value / form.
/// Nguyên tắc: không đoán giá trị – trường không đọc được thì báo lỗi, không thay bằng 0; số dùng dấu chấm thập phân (InvariantCulture).
/// </summary>
/// <summary>Gateway loại "thiết bị chung" (MQTT/HTTP của hãng) – QĐ chủ dự án 15/12/2026.</summary>
public static class VendorGateway
{
    public const string Model = "GENERIC";
}

public static class VendorFormats
{
    public const string Auto = "AUTO";
    public const string Json = "JSON";
    public const string Csv = "CSV";
    public const string KeyValue = "KV";
    public static readonly string[] All = [Auto, Json, Csv, KeyValue];
}

/// <summary>Ánh xạ một trường của bản tin vào một kênh của datalogger gắn gateway. Scale/Offset: giá trị = thô × Scale + Offset (mặc định 1 và 0).</summary>
public sealed record VendorField(
    [property: JsonPropertyName("field")] string Field,
    [property: JsonPropertyName("channel")] string Channel,
    [property: JsonPropertyName("dimension")] string Dimension,
    [property: JsonPropertyName("unit")] string Unit,
    [property: JsonPropertyName("scale")] double? Scale = null,
    [property: JsonPropertyName("offset")] double? Offset = null);

/// <summary>
/// Mẫu thiết bị (một lần cho mỗi model; thiết bị cùng model dùng lại). Lưu trong cấu hình gateway, khóa "vendor".
/// TimeField: đường dẫn JSON / tên cột hoặc số thứ tự cột CSV (từ 0) / khóa KV; null = dùng giờ máy chủ nhận.
/// TimeFormat: null = tự nhận (ISO-8601, "yyyy-MM-dd HH:mm:ss", "dd/MM/yyyy HH:mm:ss", epoch giây/mili-giây).
/// UtcOffsetMinutes: múi giờ của đồng hồ thiết bị khi chuỗi thời gian không ghi múi (mặc định +07:00 – Việt Nam/Lào).
/// Records + ChannelKey + ValueKey: bản tin dạng mảng bản ghi, vd. {"data":[{"ch":"CH1","v":812.4}]} → Records="data", ChannelKey="ch", ValueKey="v";
/// khi đó VendorField.Field là GIÁ TRỊ của ChannelKey ("CH1"). TimeKey: khóa thời gian trong từng bản ghi (nếu có).
/// </summary>
public sealed record VendorTemplate(
    [property: JsonPropertyName("format")] string Format = VendorFormats.Auto,
    [property: JsonPropertyName("timeField")] string? TimeField = null,
    [property: JsonPropertyName("timeFormat")] string? TimeFormat = null,
    [property: JsonPropertyName("utcOffsetMinutes")] int UtcOffsetMinutes = 420,
    [property: JsonPropertyName("delimiter")] string? Delimiter = null,
    [property: JsonPropertyName("hasHeader")] bool? HasHeader = null,
    [property: JsonPropertyName("records")] string? Records = null,
    [property: JsonPropertyName("channelKey")] string? ChannelKey = null,
    [property: JsonPropertyName("valueKey")] string? ValueKey = null,
    [property: JsonPropertyName("timeKey")] string? TimeKey = null,
    [property: JsonPropertyName("loggerSerial")] string? LoggerSerial = null,
    [property: JsonPropertyName("fields")] IReadOnlyList<VendorField>? Fields = null)
{
    /// <summary>Lỗi cấu hình mẫu (tiếng Việt) – rỗng = dùng được.</summary>
    public IReadOnlyList<string> Validate()
    {
        var e = new List<string>();
        if (!VendorFormats.All.Contains(Format)) e.Add($"Dạng bản tin không hỗ trợ: {Format} (AUTO, JSON, CSV, KV).");
        if (UtcOffsetMinutes is < -720 or > 840) e.Add("Múi giờ thiết bị phải trong khoảng −12:00 … +14:00.");
        if (Records is not null && (string.IsNullOrWhiteSpace(ChannelKey) || string.IsNullOrWhiteSpace(ValueKey)))
            e.Add("Bản tin mảng bản ghi cần khai cả khóa kênh (channelKey) và khóa giá trị (valueKey).");
        if (Fields is null || Fields.Count == 0) e.Add("Chưa gán trường nào vào kênh.");
        else
        {
            foreach (var f in Fields)
            {
                if (string.IsNullOrWhiteSpace(f.Field)) e.Add("Có dòng ánh xạ thiếu tên trường.");
                if (string.IsNullOrWhiteSpace(f.Channel) || f.Channel.Length > 32) e.Add($"Trường {f.Field}: mã kênh 1–32 ký tự.");
                if (string.IsNullOrWhiteSpace(f.Dimension)) e.Add($"Trường {f.Field}: thiếu đại lượng (vd. frequency, temperature, current).");
                if (string.IsNullOrWhiteSpace(f.Unit)) e.Add($"Trường {f.Field}: thiếu đơn vị.");
                if (f.Scale is 0) e.Add($"Trường {f.Field}: hệ số nhân không được bằng 0.");
            }
            foreach (var dup in Fields.GroupBy(f => (f.Channel, f.Dimension)).Where(g => g.Count() > 1))
                e.Add($"Kênh {dup.Key.Channel} / {dup.Key.Dimension} được gán cho nhiều trường.");
        }
        return e;
    }

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
}

/// <summary>Một giá trị đã đọc và quy đổi. DeviceTime = true: giờ lấy từ bản tin (đồng hồ thiết bị); false: giờ máy chủ nhận.</summary>
public sealed record VendorSample(DateTimeOffset At, bool DeviceTime, string Field, string Channel, string Dimension, string Unit, double Value, double Raw);

public sealed record VendorParseResult(string Format, IReadOnlyList<VendorSample> Samples, IReadOnlyList<string> Errors, IReadOnlyList<string> UnmappedFields);

/// <summary>Một trường tìm thấy trong bản tin (chế độ "học").</summary>
public sealed record VendorFieldInfo(
    [property: JsonPropertyName("field")] string Field,
    [property: JsonPropertyName("sample")] string Sample,
    [property: JsonPropertyName("numeric")] bool Numeric,
    [property: JsonPropertyName("time")] bool LooksLikeTime);

/// <summary>Kết quả "học" bản tin: dạng đoán được, các trường, gợi ý trường thời gian và mẫu đề xuất (quản trị chỉ việc xác nhận).</summary>
public sealed record VendorDiscovery(
    [property: JsonPropertyName("format")] string Format,
    [property: JsonPropertyName("fields")] IReadOnlyList<VendorFieldInfo> Fields,
    [property: JsonPropertyName("suggestedTimeField")] string? SuggestedTimeField,
    [property: JsonPropertyName("records")] string? Records,
    [property: JsonPropertyName("channelKey")] string? ChannelKey,
    [property: JsonPropertyName("valueKey")] string? ValueKey,
    [property: JsonPropertyName("errors")] IReadOnlyList<string> Errors);

public static class VendorPayloadParser
{
    public const string ParserVersion = "1.0";
    public const int MaxBytes = 256 * 1024;
    private static readonly string[] ChannelKeyNames = ["ch", "channel", "chan", "name", "id", "tag", "key", "sensor"];
    private static readonly string[] ValueKeyNames = ["v", "value", "val", "data", "reading"];
    private static readonly string[] TimeKeyNames = ["ts", "time", "timestamp", "datetime", "date_time", "t", "measuredat", "date"];
    private static readonly string[] TimeFormats =
    [
        "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm:ss.fff", "yyyy-MM-dd'T'HH:mm:ss", "yyyy-MM-dd'T'HH:mm:ss.fff", "yyyy/MM/dd HH:mm:ss",
        "dd/MM/yyyy HH:mm:ss", "dd-MM-yyyy HH:mm:ss", "yyyyMMddHHmmss", "yyyy-MM-dd HH:mm",
    ];

    // ======================================================================= nhận dạng
    public static string Detect(ReadOnlySpan<byte> body)
    {
        var s = Text(body).TrimStart();
        if (s.StartsWith('{') || s.StartsWith('[')) return VendorFormats.Json;
        var first = s.Split('\n', 2)[0];
        // key=value / form: có '=' hoặc 'k:v' tách bằng ; & , – và không phải CSV thời gian kiểu "2026-…,"
        if (first.Contains('=') ) return VendorFormats.KeyValue;
        return VendorFormats.Csv;
    }

    private static string Text(ReadOnlySpan<byte> body)
    {
        var s = Encoding.UTF8.GetString(body);
        return s.Length > 0 && s[0] == '﻿' ? s[1..] : s;
    }

    // ======================================================================= chế độ học
    public static VendorDiscovery Discover(ReadOnlySpan<byte> body, VendorTemplate? hint = null)
    {
        if (body.Length > MaxBytes) return new(VendorFormats.Auto, [], null, null, null, null, [$"Bản tin quá lớn (> {MaxBytes / 1024} KB)."]);
        var fmt = hint is { Format: not VendorFormats.Auto } ? hint.Format : Detect(body);
        try
        {
            switch (fmt)
            {
                case VendorFormats.Json:
                {
                    using var doc = JsonDocument.Parse(body.ToArray());
                    var root = doc.RootElement;
                    // mảng bản ghi: tìm mảng đối tượng đầu tiên có khóa kênh + khóa giá trị
                    var (recPath, chKey, valKey) = FindRecords(root, "");
                    var leaves = new List<VendorFieldInfo>();
                    if (recPath is not null)
                    {
                        var arr = Resolve(root, recPath);
                        if (arr is { ValueKind: JsonValueKind.Array } a)
                            foreach (var rec in a.EnumerateArray())
                                if (rec.ValueKind == JsonValueKind.Object && rec.TryGetProperty(chKey!, out var c) && rec.TryGetProperty(valKey!, out var v))
                                    leaves.Add(Info(Scalar(c) ?? "", v));
                    }
                    var flat = new List<(string Path, JsonElement Value)>();
                    Flatten(root, "", flat, recPath);
                    leaves.AddRange(flat.Select(x => Info(x.Path, x.Value)));
                    var time = leaves.FirstOrDefault(l => l.LooksLikeTime && TimeKeyNames.Contains(Last(l.Field).ToLowerInvariant()))?.Field
                               ?? leaves.FirstOrDefault(l => l.LooksLikeTime)?.Field;
                    return new(fmt, leaves, time, recPath, chKey, valKey, []);
                }
                case VendorFormats.KeyValue:
                {
                    var pairs = KeyValues(Text(body), hint?.Delimiter);
                    var leaves = pairs.Select(p => InfoText(p.Key, p.Value)).ToList();
                    var time = leaves.FirstOrDefault(l => l.LooksLikeTime)?.Field;
                    return new(fmt, leaves, time, null, null, null, []);
                }
                default:
                {
                    var (header, rows) = CsvRows(Text(body), hint?.Delimiter, hint?.HasHeader);
                    if (rows.Count == 0) return new(VendorFormats.Csv, [], null, null, null, null, ["Không có dòng số liệu."]);
                    var first = rows[0];
                    var leaves = first.Select((v, i) => InfoText(header is not null && i < header.Count ? header[i] : i.ToString(CultureInfo.InvariantCulture), v)).ToList();
                    var time = leaves.FirstOrDefault(l => l.LooksLikeTime)?.Field;
                    return new(VendorFormats.Csv, leaves, time, null, null, null, []);
                }
            }
        }
        catch (JsonException ex) { return new(fmt, [], null, null, null, null, [$"JSON không hợp lệ: {ex.Message}"]); }
    }

    // ======================================================================= đọc theo mẫu
    public static VendorParseResult Parse(ReadOnlySpan<byte> body, VendorTemplate t, DateTimeOffset receivedAt)
    {
        if (body.Length == 0) return new(t.Format, [], ["Bản tin rỗng."], []);
        if (body.Length > MaxBytes) return new(t.Format, [], [$"Bản tin quá lớn (> {MaxBytes / 1024} KB)."], []);
        var fmt = t.Format == VendorFormats.Auto ? Detect(body) : t.Format;
        var map = (t.Fields ?? []).GroupBy(f => f.Field, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var errors = new List<string>();
        var samples = new List<VendorSample>();
        var unmapped = new List<string>();

        void Emit(string field, string? rawText, DateTimeOffset at, bool deviceTime)
        {
            if (!map.TryGetValue(field, out var targets)) { if (!unmapped.Contains(field)) unmapped.Add(field); return; }
            if (!TryNumber(rawText, out var raw)) { errors.Add($"Trường {field}: '{Short(rawText)}' không phải số – bỏ qua (không thay bằng 0)."); return; }
            foreach (var f in targets)
                samples.Add(new VendorSample(at.ToUniversalTime(), deviceTime, field, f.Channel, f.Dimension, f.Unit, raw * (f.Scale ?? 1) + (f.Offset ?? 0), raw)); // UTC (PostgreSQL timestamptz chỉ nhận offset 0)
        }

        try
        {
            switch (fmt)
            {
                case VendorFormats.Json:
                {
                    using var doc = JsonDocument.Parse(body.ToArray());
                    var root = doc.RootElement;
                    var (rootAt, rootDev) = TimeOf(t.TimeField is null ? null : Resolve(root, t.TimeField), t, receivedAt, errors);
                    if (t.Records is not null)
                    {
                        var arr = Resolve(root, t.Records);
                        if (arr is not { ValueKind: JsonValueKind.Array } a) { errors.Add($"Không thấy mảng bản ghi '{t.Records}'."); break; }
                        foreach (var rec in a.EnumerateArray())
                        {
                            if (rec.ValueKind != JsonValueKind.Object) continue;
                            if (!rec.TryGetProperty(t.ChannelKey!, out var c) || !rec.TryGetProperty(t.ValueKey!, out var v)) { errors.Add("Có bản ghi thiếu khóa kênh hoặc khóa giá trị."); continue; }
                            var (at, dev) = t.TimeKey is not null && rec.TryGetProperty(t.TimeKey, out var rt) ? TimeOf(rt, t, receivedAt, errors) : (rootAt, rootDev);
                            Emit(Scalar(c) ?? "", Scalar(v), at, dev);
                        }
                    }
                    var flat = new List<(string Path, JsonElement Value)>();
                    Flatten(root, "", flat, t.Records);
                    foreach (var (path, value) in flat)
                    {
                        if (path == t.TimeField) continue;
                        if (map.ContainsKey(path)) Emit(path, Scalar(value), rootAt, rootDev);
                        else if (value.ValueKind is JsonValueKind.Number && !unmapped.Contains(path)) unmapped.Add(path);
                    }
                    break;
                }
                case VendorFormats.KeyValue:
                {
                    var pairs = KeyValues(Text(body), t.Delimiter);
                    var tv = t.TimeField is null ? null : pairs.FirstOrDefault(p => p.Key == t.TimeField).Value;
                    if (t.TimeField is not null && tv is null) errors.Add($"Không thấy trường thời gian '{t.TimeField}' – dùng giờ máy chủ.");
                    var (at, dev) = TimeOfText(tv, t, receivedAt, errors);
                    foreach (var (k, v) in pairs) { if (k == t.TimeField) continue; Emit(k, v, at, dev); }
                    break;
                }
                default:
                {
                    var (header, rows) = CsvRows(Text(body), t.Delimiter, t.HasHeader);
                    int timeIdx = -1;
                    if (t.TimeField is not null)
                    {
                        timeIdx = header?.IndexOf(t.TimeField) ?? -1;
                        if (timeIdx < 0 && int.TryParse(t.TimeField, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ti)) timeIdx = ti;
                        if (timeIdx < 0) errors.Add($"Không thấy cột thời gian '{t.TimeField}' – dùng giờ máy chủ.");
                    }
                    if (rows.Count == 0) errors.Add("Không có dòng số liệu.");
                    foreach (var row in rows)
                    {
                        var (at, dev) = TimeOfText(timeIdx >= 0 && timeIdx < row.Count ? row[timeIdx] : null, t, receivedAt, errors);
                        for (var i = 0; i < row.Count; i++)
                        {
                            if (i == timeIdx) continue;
                            var name = header is not null && i < header.Count ? header[i] : i.ToString(CultureInfo.InvariantCulture);
                            if (!map.ContainsKey(name) && map.ContainsKey(i.ToString(CultureInfo.InvariantCulture))) name = i.ToString(CultureInfo.InvariantCulture);
                            Emit(name, row[i], at, dev);
                        }
                    }
                    break;
                }
            }
        }
        catch (JsonException ex) { errors.Add($"JSON không hợp lệ: {ex.Message}"); }
        foreach (var f in map.Keys.Where(k => !samples.Any(s => s.Field == k) && !errors.Any(e => e.StartsWith($"Trường {k}:", StringComparison.Ordinal))))
            errors.Add($"Bản tin không có trường đã gán '{f}'.");
        return new(fmt, samples, errors, unmapped);
    }

    // ======================================================================= thời gian
    private static (DateTimeOffset At, bool Device) TimeOf(JsonElement? e, VendorTemplate t, DateTimeOffset received, List<string> errors)
    {
        if (e is not { } v) { if (t.TimeField is not null) errors.Add($"Không thấy trường thời gian '{t.TimeField}' – dùng giờ máy chủ."); return (received, false); }
        if (v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var n)) return Epoch(n, received, errors);
        return TimeOfText(Scalar(v), t, received, errors);
    }

    public static (DateTimeOffset At, bool Device) TimeOfText(string? s, VendorTemplate t, DateTimeOffset received, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(s)) return (received, false);
        s = s.Trim();
        var offset = TimeSpan.FromMinutes(t.UtcOffsetMinutes);
        if (t.TimeFormat is not null)
        {
            if (DateTime.TryParseExact(s, t.TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dx)) return (new DateTimeOffset(DateTime.SpecifyKind(dx, DateTimeKind.Unspecified), offset), true);
            errors.Add($"Thời gian '{Short(s)}' không đúng định dạng {t.TimeFormat} – dùng giờ máy chủ.");
            return (received, false);
        }
        if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var num) && !s.Contains('-') && !s.Contains(':') && s.Length != 14) return Epoch(num, received, errors);
        // có múi giờ (Z hoặc ±hh:mm) → giữ nguyên; không có → múi của thiết bị
        if (HasZone(s) && DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dto)) return (dto, true);
        if (DateTime.TryParseExact(s, TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            || DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out d))
            return (new DateTimeOffset(DateTime.SpecifyKind(d, DateTimeKind.Unspecified), offset), true);
        errors.Add($"Không đọc được thời gian '{Short(s)}' – dùng giờ máy chủ.");
        return (received, false);
    }

    private static bool HasZone(string s) =>
        s.EndsWith('Z') || s.EndsWith('z') || (s.Length > 6 && (s[^6] is '+' or '-') && s[^3] == ':') || (s.Length > 5 && (s[^5] is '+' or '-') && s.IndexOf('T') > 0 && char.IsDigit(s[^1]));

    private static (DateTimeOffset, bool) Epoch(double n, DateTimeOffset received, List<string> errors)
    {
        // > 1e12 → mili-giây; > 1e9 → giây (từ 2001 trở đi); nhỏ hơn → không phải thời gian
        if (n > 1e12 && n < 1e14) return (DateTimeOffset.FromUnixTimeMilliseconds((long)n), true);
        if (n > 1e9 && n < 1e11) return (DateTimeOffset.FromUnixTimeMilliseconds((long)Math.Round(n * 1000)), true);
        errors.Add($"Thời gian số '{n.ToString(CultureInfo.InvariantCulture)}' không phải epoch giây/mili-giây – dùng giờ máy chủ.");
        return (received, false);
    }

    private static bool LooksLikeTime(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return false;
        s = s.Trim();
        if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) return (n > 1e9 && n < 1e11) || (n > 1e12 && n < 1e14);
        return (s.Contains('-') || s.Contains('/')) && s.Contains(':') && DateTime.TryParse(s.TrimEnd('Z'), CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
               || DateTime.TryParseExact(s, TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
    }

    // ======================================================================= JSON
    /// <summary>Đường dẫn "a.b.c", "data[0].v". Không thấy → null.</summary>
    public static JsonElement? Resolve(JsonElement root, string path)
    {
        var cur = root;
        foreach (var seg in path.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            var name = seg; int? idx = null;
            var b = seg.IndexOf('[');
            if (b >= 0 && seg.EndsWith(']'))
            {
                name = seg[..b];
                var inner = seg[(b + 1)..^1];
                if (inner.Length > 0) { if (!int.TryParse(inner, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i)) return null; idx = i; }
            }
            if (name.Length > 0) { if (cur.ValueKind != JsonValueKind.Object || !cur.TryGetProperty(name, out cur)) return null; }
            if (idx is { } k) { if (cur.ValueKind != JsonValueKind.Array || k < 0 || k >= cur.GetArrayLength()) return null; cur = cur[k]; }
        }
        return cur;
    }

    private static void Flatten(JsonElement e, string prefix, List<(string, JsonElement)> output, string? skip)
    {
        if (skip is not null && prefix == skip) return;
        switch (e.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var p in e.EnumerateObject()) Flatten(p.Value, prefix.Length == 0 ? p.Name : $"{prefix}.{p.Name}", output, skip);
                break;
            case JsonValueKind.Array:
                var i = 0;
                foreach (var x in e.EnumerateArray()) { if (i >= 64) break; Flatten(x, $"{prefix}[{i}]", output, skip); i++; }
                break;
            default:
                if (prefix.Length > 0 && output.Count < 512) output.Add((prefix, e));
                break;
        }
    }

    private static (string? Path, string? ChannelKey, string? ValueKey) FindRecords(JsonElement e, string prefix)
    {
        if (e.ValueKind == JsonValueKind.Array && e.GetArrayLength() > 0 && e[0].ValueKind == JsonValueKind.Object)
        {
            var names = e[0].EnumerateObject().Select(p => p.Name).ToList();
            var ch = names.FirstOrDefault(n => ChannelKeyNames.Contains(n.ToLowerInvariant()) && e[0].GetProperty(n).ValueKind is JsonValueKind.String or JsonValueKind.Number);
            var val = names.FirstOrDefault(n => n != ch && ValueKeyNames.Contains(n.ToLowerInvariant()) && e[0].GetProperty(n).ValueKind is JsonValueKind.Number or JsonValueKind.String);
            if (ch is not null && val is not null) return (prefix, ch, val);
        }
        if (e.ValueKind == JsonValueKind.Object)
            foreach (var p in e.EnumerateObject())
            {
                var r = FindRecords(p.Value, prefix.Length == 0 ? p.Name : $"{prefix}.{p.Name}");
                if (r.Path is not null) return r;
            }
        return (null, null, null);
    }

    private static string? Scalar(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.String => e.GetString(),
        JsonValueKind.Number => e.GetRawText(),
        JsonValueKind.True => "1",
        JsonValueKind.False => "0",
        _ => null,
    };

    private static VendorFieldInfo Info(string field, JsonElement v)
    {
        var s = Scalar(v) ?? v.GetRawText();
        return new(field, Short(s), v.ValueKind == JsonValueKind.Number || TryNumber(s, out _), LooksLikeTime(s));
    }

    private static VendorFieldInfo InfoText(string field, string v) => new(field, Short(v), TryNumber(v, out _), LooksLikeTime(v));

    private static string Last(string path) { var i = path.LastIndexOf('.'); return i < 0 ? path : path[(i + 1)..]; }

    // ======================================================================= KV / CSV
    public static List<KeyValuePair<string, string>> KeyValues(string s, string? delimiter)
    {
        var result = new List<KeyValuePair<string, string>>();
        var form = s.Contains('&') && !s.Contains(';');
        IEnumerable<string> parts = delimiter is { Length: > 0 } d
            ? s.Split(d, StringSplitOptions.RemoveEmptyEntries)
            : s.Split(['&', ';', '\n', '\r', ','], StringSplitOptions.RemoveEmptyEntries);
        foreach (var part in parts)
        {
            var i = part.IndexOf('=');
            if (i < 0) i = part.IndexOf(':');
            if (i <= 0) continue;
            var k = part[..i].Trim(); var v = part[(i + 1)..].Trim();
            if (form) { k = Uri.UnescapeDataString(k.Replace('+', ' ')); v = Uri.UnescapeDataString(v.Replace('+', ' ')); }
            if (k.Length > 0) result.Add(new(k, v));
        }
        return result;
    }

    public static (List<string>? Header, List<List<string>> Rows) CsvRows(string s, string? delimiter, bool? hasHeader)
    {
        var lines = s.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Trim().Length > 0).ToList();
        if (lines.Count == 0) return (null, []);
        var d = delimiter is { Length: > 0 } x ? x[0] : lines[0].Contains(';') && !lines[0].Contains(',') ? ';' : lines[0].Contains('\t') && !lines[0].Contains(',') ? '\t' : ',';
        var rows = lines.Select(l => SplitCsv(l, d)).ToList();
        // tự nhận tiêu đề: dòng đầu không có ô nào là số và không có ô nào giống thời gian, trong khi dòng sau có số
        var header = hasHeader ?? (rows.Count > 1 && rows[0].All(c => !TryNumber(c, out _) && !LooksLikeTime(c)) && rows[1].Any(c => TryNumber(c, out _)));
        if (!header) return (null, rows);
        return (rows[0].Select(c => c.Trim()).ToList(), rows.Skip(1).ToList());
    }

    private static List<string> SplitCsv(string line, char d)
    {
        var cells = new List<string>(); var sb = new StringBuilder(); var q = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (q) { if (c == '"') { if (i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; } else q = false; } else sb.Append(c); }
            else if (c == '"') q = true;
            else if (c == d) { cells.Add(sb.ToString().Trim()); sb.Clear(); }
            else sb.Append(c);
        }
        cells.Add(sb.ToString().Trim());
        return cells;
    }

    public static bool TryNumber(string? s, out double v)
    {
        v = 0;
        if (string.IsNullOrWhiteSpace(s)) return false;
        s = s.Trim().Trim('"');
        if (s.Equals("NAN", StringComparison.OrdinalIgnoreCase) || s == "-9999" || s == "-99999") return false; // giá trị rỗng quy ước của logger
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && double.IsFinite(v);
    }

    private static string Short(string? s) => s is null ? "" : s.Length <= 40 ? s : s[..40] + "…";
}
