using System.Globalization;
using System.Text;

namespace AitoGSM.Domain.Import;

/// <summary>Một cột số liệu của tệp (dạng ngang: mỗi cột một kênh/cảm biến).</summary>
public sealed record CsvColumn(int Index, string Name, string? Unit, int Numbers, int Blanks, string? Sample);

/// <summary>Một dòng số liệu đã đọc: thời điểm + giá trị theo chỉ số cột (dạng ngang) hoặc tên cảm biến (dạng dọc).</summary>
public sealed record CsvRow(int Line, DateTimeOffset Time, IReadOnlyDictionary<int, double> Values, string? Sensor = null, double? Value = null, string? Unit = null);

public sealed record CsvError(int Line, string Message);

/// <summary>Kết quả đọc một tệp CSV / TOA5 / số đo tay (Kiến trúc R01 tầng ⓪ – nhập tệp, chủ dự án 15/12/2026).</summary>
public sealed record CsvParsed(
    string Format,            // TOA5 | WIDE (mỗi cột một kênh) | LONG (thời điểm | cảm biến | giá trị [| đơn vị])
    char Delimiter, char DecimalSeparator, string DateOrder,     // DMY | MDY | YMD
    IReadOnlyList<string> Header, IReadOnlyList<int> TimeColumns, IReadOnlyList<CsvColumn> Columns,
    IReadOnlyList<CsvRow> Rows, IReadOnlyList<CsvError> Errors, IReadOnlyList<string> Sensors, string? Station, string Signature)
{
    public DateTimeOffset? From => Rows.Count == 0 ? null : Rows.Min(r => r.Time);
    public DateTimeOffset? To => Rows.Count == 0 ? null : Rows.Max(r => r.Time);
}

/// <summary>
/// Bộ đọc tệp số liệu: tự nhận định dạng Campbell TOA5, CSV có tiêu đề (dạng ngang) và dạng dọc của số đo tay; tự nhận dấu phân cách
/// (, ; tab |), dấu thập phân, cột thời gian (một cột ngày-giờ hoặc hai cột ngày + giờ), thứ tự ngày (dd/MM ưu tiên kiểu Việt Nam khi không phân biệt được).
/// Giờ không kèm múi giờ hiểu theo <c>tz</c> (giờ của datalogger / dự án). Lỗi báo theo từng dòng, dòng lỗi bỏ qua – phần đạt vẫn nhập được.
/// </summary>
public static class CsvTable
{
    public const int MaxErrors = 200;
    private static readonly string[] Missing = ["", "NAN", "NA", "N/A", "NULL", "-", "--", "INF", "-INF", "#N/A"];

    public static CsvParsed Parse(string text, TimeZoneInfo tz, string? dateOrder = null)
    {
        text = text.TrimStart('﻿');
        var rawLines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var delim = DetectDelimiter(rawLines);
        var lines = new List<(int No, string[] Cells)>();
        for (var i = 0; i < rawLines.Length; i++)
            if (rawLines[i].Trim().Length > 0) lines.Add((i + 1, SplitLine(rawLines[i], delim)));
        if (lines.Count == 0) return Empty(delim);

        string format; string[] header; string?[] units; int dataStart; string? station = null;
        if (lines[0].Cells.Length > 0 && lines[0].Cells[0].Trim().Equals("TOA5", StringComparison.OrdinalIgnoreCase) && lines.Count >= 4)
        {
            format = "TOA5"; station = lines[0].Cells.Length > 1 ? lines[0].Cells[1].Trim() : null;
            header = lines[1].Cells.Select(c => c.Trim()).ToArray();
            units = lines[2].Cells.Select(c => (string?)c.Trim()).ToArray();
            dataStart = 4;
        }
        else
        {
            var h = IsHeader(lines[0].Cells);
            header = h ? lines[0].Cells.Select(c => c.Trim()).ToArray() : Enumerable.Range(1, lines[0].Cells.Length).Select(i => $"Cột {i}").ToArray();
            units = new string?[header.Length];
            for (var i = 0; i < header.Length; i++) // "Áp lực (kPa)" / "P1 [kPa]" → đơn vị trong ngoặc
                if (UnitInName(header[i]) is { } u) units[i] = u;
            dataStart = h ? 1 : 0;
            format = "WIDE";
        }
        var data = lines.Skip(dataStart).ToList();
        var width = Math.Max(header.Length, data.Count == 0 ? 0 : data.Max(d => d.Cells.Length));
        string Cell(string[] c, int i) => i < c.Length ? c[i].Trim().Trim('"') : "";

        var sample = data.Take(50).ToList();
        var decSep = DetectDecimal(sample.SelectMany(d => d.Cells).Select(c => c.Trim().Trim('"')), delim);
        var order = dateOrder ?? DetectDateOrder(sample.SelectMany(d => d.Cells.Take(3)).Select(c => c.Trim().Trim('"')));

        // cột thời gian: một cột ngày-giờ, hoặc cột ngày + cột giờ liền nhau
        var timeCols = new List<int>();
        for (var c = 0; c < width && timeCols.Count == 0; c++)
        {
            var vals = sample.Select(d => Cell(d.Cells, c)).Where(v => v.Length > 0).ToList();
            if (vals.Count == 0) continue;
            // cặp ngày + giờ xét TRƯỚC (cột chỉ có ngày cũng đọc được thành thời điểm 00:00 – sẽ mất giờ)
            var next = c + 1 < width ? sample.Select(d => Cell(d.Cells, c + 1)).Where(v => v.Length > 0).ToList() : [];
            if (vals.Count(v => TryDate(v, order, out _)) >= Math.Max(1, vals.Count * 8 / 10) && next.Count > 0 && next.All(v => TryClock(v, out _)))
            { timeCols.Add(c); timeCols.Add(c + 1); }
            else if (vals.Count(v => TryTime(v, order, tz, out _)) >= Math.Max(1, vals.Count * 8 / 10)) timeCols.Add(c);
        }

        var errors = new List<CsvError>();
        void Err(int line, string msg) { if (errors.Count < MaxErrors) errors.Add(new CsvError(line, msg)); }
        if (timeCols.Count == 0)
        {
            Err(data.Count > 0 ? data[0].No : 1, "Không tìm thấy cột thời gian (ngày giờ) – cần cột kiểu 15/12/2026 08:00 hoặc 2026-12-15 08:00.");
            return new(format, delim, decSep, order, header, [], [], [], errors, [], station, Signature(header));
        }

        // cột còn lại: số → kênh (dạng ngang); có đúng một cột chữ lặp lại + cột số → dạng dọc (cảm biến | giá trị)
        var other = Enumerable.Range(0, width).Where(c => !timeCols.Contains(c)).ToList();
        if (format == "TOA5") other.RemoveAll(c => c < header.Length && header[c].Equals("RECORD", StringComparison.OrdinalIgnoreCase));
        int CountNum(int c) => sample.Count(d => TryNumber(Cell(d.Cells, c), decSep, out _));
        int CountText(int c) => sample.Count(d => { var v = Cell(d.Cells, c); return v.Length > 0 && !TryNumber(v, decSep, out _) && !IsMissing(v); });
        var textCols = other.Where(c => CountText(c) >= Math.Max(1, sample.Count / 2)).ToList();
        var numCols = other.Where(c => CountNum(c) > 0 && !textCols.Contains(c)).ToList();
        int? sensorCol = null, valueCol = null, unitCol = null;
        if (format != "TOA5" && textCols.Count is 1 or 2 && numCols.Count >= 1)
        {
            // cột cảm biến = cột chữ có nhiều giá trị khác nhau hơn; cột đơn vị = cột chữ ngắn còn lại
            var ordered = textCols.OrderByDescending(c => sample.Select(d => Cell(d.Cells, c)).Distinct().Count()).ToList();
            sensorCol = ordered[0];
            if (ordered.Count == 2) unitCol = ordered[1];
            valueCol = numCols[0];
            format = "LONG";
        }

        var rows = new List<CsvRow>();
        var sensors = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var (no, cells) in data)
        {
            var tText = timeCols.Count == 2 ? $"{Cell(cells, timeCols[0])} {Cell(cells, timeCols[1])}" : Cell(cells, timeCols[0]);
            if (!TryTime(tText, order, tz, out var t)) { Err(no, $"Thời điểm \"{tText}\" không đọc được."); continue; }
            if (format == "LONG")
            {
                var s = Cell(cells, sensorCol!.Value); var vText = Cell(cells, valueCol!.Value);
                if (s.Length == 0) { Err(no, "Thiếu tên cảm biến."); continue; }
                if (IsMissing(vText)) continue;
                if (!TryNumber(vText, decSep, out var v)) { Err(no, $"Giá trị \"{vText}\" không phải số."); continue; }
                sensors.Add(s);
                rows.Add(new CsvRow(no, t, new Dictionary<int, double>(), s, v, unitCol is { } uc ? NullIfEmpty(Cell(cells, uc)) : null));
            }
            else
            {
                var vals = new Dictionary<int, double>();
                foreach (var c in numCols)
                {
                    var vText = Cell(cells, c);
                    if (IsMissing(vText)) continue;
                    if (TryNumber(vText, decSep, out var v)) vals[c] = v;
                    else Err(no, $"Cột \"{Name(header, c)}\": \"{vText}\" không phải số.");
                }
                if (vals.Count > 0) rows.Add(new CsvRow(no, t, vals));
            }
        }
        var columns = (format == "LONG" ? [valueCol!.Value] : numCols).Select(c => new CsvColumn(c, Name(header, c), c < units.Length ? NullIfEmpty(units[c]) : null,
            data.Count(d => TryNumber(Cell(d.Cells, c), decSep, out _)), data.Count(d => IsMissing(Cell(d.Cells, c))),
            sample.Select(d => Cell(d.Cells, c)).FirstOrDefault(v => v.Length > 0))).ToList();
        return new(format, delim, decSep, order, header, timeCols, columns, rows, errors, [.. sensors], station, Signature(header));
    }

    private static CsvParsed Empty(char d) => new("WIDE", d, '.', "DMY", [], [], [], [], [new CsvError(1, "Tệp trống.")], [], null, "");

    private static string Name(string[] header, int c) => c < header.Length && header[c].Length > 0 ? header[c] : $"Cột {c + 1}";
    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static bool IsMissing(string v) => Missing.Contains(v.Trim().ToUpperInvariant());

    /// <summary>Dấu hiệu tiêu đề (đã chuẩn hóa) – nhớ cách ghép cột cho các tệp cùng mẫu.</summary>
    public static string Signature(IEnumerable<string> header) =>
        Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("|", header.Select(h => h.Trim().ToLowerInvariant())))))[..16];

    private static string? UnitInName(string name)
    {
        foreach (var (o, c) in new[] { ('(', ')'), ('[', ']') })
        {
            int a = name.LastIndexOf(o), b = name.LastIndexOf(c);
            if (a >= 0 && b > a + 1 && b - a <= 12) return name[(a + 1)..b].Trim();
        }
        return null;
    }

    private static char DetectDelimiter(string[] lines)
    {
        var sample = lines.Where(l => l.Trim().Length > 0).Take(20).ToList();
        var best = ','; var bestScore = -1.0;
        foreach (var d in new[] { ',', ';', '\t', '|' })
        {
            var counts = sample.Select(l => SplitLine(l, d).Length).ToList();
            if (counts.Count == 0 || counts.Max() < 2) continue;
            var mode = counts.GroupBy(x => x).OrderByDescending(g => g.Count()).First();
            var score = mode.Count() * 100.0 + mode.Key; // nhất quán trước, nhiều cột sau
            if (score > bestScore) { bestScore = score; best = d; }
        }
        return best;
    }

    public static string[] SplitLine(string line, char d)
    {
        var res = new List<string>(); var sb = new StringBuilder(); var q = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (ch == '"') { if (q && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; } else q = !q; }
            else if (ch == d && !q) { res.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(ch);
        }
        res.Add(sb.ToString());
        return [.. res];
    }

    private static bool IsHeader(string[] cells)
    {
        var nonEmpty = cells.Select(c => c.Trim().Trim('"')).Where(c => c.Length > 0).ToList();
        if (nonEmpty.Count == 0) return false;
        var textual = nonEmpty.Count(c => !double.TryParse(c.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out _) && !TryTime(c, "DMY", TimeZoneInfo.Utc, out _));
        return textual * 2 >= nonEmpty.Count;
    }

    private static char DetectDecimal(IEnumerable<string> cells, char delim)
    {
        if (delim == ',') return '.';
        int comma = 0, dot = 0;
        foreach (var c in cells.Take(500))
        {
            if (c.Length == 0 || c.Count(ch => ch == ',' || ch == '.') != 1 || c.Any(ch => char.IsLetter(ch) || ch == ':' || ch == '/')) continue;
            if (c.Contains(',')) comma++; else dot++;
        }
        return comma > dot ? ',' : '.';
    }

    public static bool TryNumber(string text, char decSep, out double v)
    {
        var t = text.Trim().Trim('"').Replace(" ", "").Replace(" ", "");
        if (decSep == ',') t = t.Replace(".", "").Replace(',', '.');
        return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && double.IsFinite(v);
    }

    private static string DetectDateOrder(IEnumerable<string> cells)
    {
        foreach (var c in cells)
        {
            var p = c.Split(' ', 'T')[0].Split('/', '-', '.');
            if (p.Length != 3 || !p.All(x => x.All(char.IsDigit))) continue;
            if (p[0].Length == 4) return "YMD";
            if (int.Parse(p[0], CultureInfo.InvariantCulture) > 12) return "DMY";
            if (int.Parse(p[1], CultureInfo.InvariantCulture) > 12) return "MDY";
        }
        return "DMY"; // không phân biệt được → kiểu Việt Nam
    }

    private static readonly string[] Clock = ["H:mm", "HH:mm", "H:mm:ss", "HH:mm:ss", "HH:mm:ss.f", "HH:mm:ss.ff", "HH:mm:ss.fff"];

    private static string[] DateFormats(string order) => order switch
    {
        "MDY" => ["M/d/yyyy", "M-d-yyyy", "M.d.yyyy"],
        "YMD" => ["yyyy-M-d", "yyyy/M/d", "yyyy.M.d"],
        _ => ["d/M/yyyy", "d-M-yyyy", "d.M.yyyy"],
    };

    private static bool TryDate(string v, string order, out DateTime d) =>
        DateTime.TryParseExact(v.Trim(), [.. DateFormats(order), "yyyy-M-d", "yyyy/M/d"], CultureInfo.InvariantCulture, DateTimeStyles.None, out d);

    private static bool TryClock(string v, out TimeSpan t)
    {
        t = default;
        return DateTime.TryParseExact(v.Trim(), Clock, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && (t = d.TimeOfDay) >= TimeSpan.Zero;
    }

    /// <summary>Thời điểm: có múi giờ (Z, +07:00) thì theo đó; không có thì theo <paramref name="tz"/>. Bắt buộc có giờ hoặc ngày đầy đủ.</summary>
    public static bool TryTime(string v, string order, TimeZoneInfo tz, out DateTimeOffset t)
    {
        t = default;
        var s = v.Trim().Trim('"');
        if (s.Length < 8 || !char.IsDigit(s[0])) return false;
        if ((s.Contains('Z') || s.LastIndexOf('+') > 8 || (s.Length > 19 && s[^6] is '+' or '-' && s[^3] == ':'))
            && DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var o) && s.Contains('-'))
        { t = o; return true; }
        var dates = DateFormats(order).Concat(["yyyy-M-d", "yyyy/M/d"]).ToArray();
        var fmts = dates.SelectMany(d => Clock.Select(c => $"{d} {c}").Concat(Clock.Select(c => $"{d}'T'{c}")).Append(d)).ToArray();
        if (!DateTime.TryParseExact(s, fmts, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)) return false;
        if (local.Year < 1990 || local.Year > 2100) return false;
        t = new DateTimeOffset(local, tz.GetUtcOffset(local));
        return true;
    }
}
