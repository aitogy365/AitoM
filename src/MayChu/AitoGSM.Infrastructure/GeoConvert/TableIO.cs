using System.Globalization;
using System.IO.Compression;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace AitoMonitoring.Infrastructure.GeoConvert;

/// <summary>Tùy chọn đọc bảng (TAB-001). Cột tính từ 0. Encoding: "auto" | "utf-8" | "windows-1258" | "utf-16".</summary>
public sealed record TableOptions(
    string? Sheet = null, int HeaderRow = 0, string Delimiter = "auto", string Encoding = "auto", string Decimal = ".",
    int IdCol = 0, int XCol = 1, int YCol = 2, int? ZCol = null);

public sealed record TableData(List<string> Header, List<List<string>> Rows, string Delimiter, string Encoding, List<string> Sheets);

public sealed record TableRowIssue(int Row, string Code, string Message);

public static class TableIO
{
    static TableIO() { CodePagesEncodingProvider.Instance.GetEncoding(1258); Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); }

    public static TableData Read(string path, string format, TableOptions o, ZipLimits lim)
    {
        if (format == "xlsx") return ReadXlsx(path, o, lim);
        var bytes = File.ReadAllBytes(path);
        var (text, enc) = Decode(bytes, o.Encoding);
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').ToList();
        while (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        var delim = o.Delimiter == "auto" ? Guess(lines.Skip(o.HeaderRow).Take(20).ToList()) : o.Delimiter == "\\t" ? "\t" : o.Delimiter;
        var rows = lines.Select(l => Split(l, delim)).ToList();
        var header = rows.Count > o.HeaderRow && o.HeaderRow >= 0 ? rows[o.HeaderRow] : [];
        return new(header, rows.Skip(o.HeaderRow + 1).ToList(), delim, enc, []);
    }

    private static (string, string) Decode(byte[] b, string want)
    {
        if (want != "auto")
        {
            var e = want switch { "utf-16" => Encoding.Unicode, "windows-1258" => Encoding.GetEncoding(1258), _ => new UTF8Encoding(false, true) };
            return (e.GetString(b).TrimStart('﻿'), want);
        }
        if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) return (Encoding.Unicode.GetString(b, 2, b.Length - 2), "utf-16");
        if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) return (Encoding.UTF8.GetString(b, 3, b.Length - 3), "utf-8");
        try { return (new UTF8Encoding(false, true).GetString(b), "utf-8"); }
        catch (DecoderFallbackException) { return (Encoding.GetEncoding(1258).GetString(b), "windows-1258"); }
    }

    private static string Guess(List<string> sample)
    {
        foreach (var d in new[] { "\t", ";", ",", "|" })
        {
            var counts = sample.Where(s => s.Length > 0).Select(s => Split(s, d).Count).ToList();
            if (counts.Count > 0 && counts.Min() >= 2 && counts.Distinct().Count() == 1) return d;
        }
        var ws = sample.Where(s => s.Length > 0).Select(s => s.Split((char[])[' ', '\t'], StringSplitOptions.RemoveEmptyEntries).Length).ToList();
        return ws.Count > 0 && ws.Min() >= 2 ? "space" : ",";
    }

    private static List<string> Split(string line, string d)
    {
        if (d == "space") return line.Split((char[])[' ', '\t'], StringSplitOptions.RemoveEmptyEntries).ToList();
        var res = new List<string>(); var sb = new StringBuilder(); bool q = false;
        for (int i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (q) { if (ch == '"') { if (i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; } else q = false; } else sb.Append(ch); }
            else if (ch == '"' && sb.Length == 0) q = true;
            else if (string.CompareOrdinal(line, i, d, 0, d.Length) == 0) { res.Add(sb.ToString()); sb.Clear(); i += d.Length - 1; }
            else sb.Append(ch);
        }
        res.Add(sb.ToString());
        return res;
    }

    private static TableData ReadXlsx(string path, TableOptions o, ZipLimits lim)
    {
        using (var fs = File.OpenRead(path)) using (var z = new ZipArchive(fs, ZipArchiveMode.Read))
            if (SafeZip.Check(z, lim) is { } bad) throw new GcSecurityException(bad);
        using var doc = SpreadsheetDocument.Open(path, false);
        var wb = doc.WorkbookPart ?? throw new GcFileException("Tệp Excel không có workbook");
        var sheets = wb.Workbook.Sheets?.OfType<Sheet>().ToList() ?? [];
        var sheet = (o.Sheet is null ? sheets.FirstOrDefault() : sheets.FirstOrDefault(s => s.Name == o.Sheet)) ?? throw new GcFileException($"Không có trang tính '{o.Sheet}'");
        var ws = (WorksheetPart)wb.GetPartById(sheet.Id!);
        var sst = wb.SharedStringTablePart?.SharedStringTable.Elements<SharedStringItem>().Select(x => x.InnerText).ToList() ?? [];
        var rows = new List<List<string>>();
        foreach (var r in ws.Worksheet.Descendants<Row>())
        {
            var idx = (int)(r.RowIndex?.Value ?? (uint)(rows.Count + 1)) - 1;
            while (rows.Count < idx) rows.Add([]);
            var cells = new List<string>();
            foreach (var c in r.Elements<Cell>())
            {
                var col = ColIndex(c.CellReference?.Value);
                while (cells.Count < col) cells.Add("");
                var v = c.CellValue?.Text ?? c.InlineString?.InnerText ?? "";
                if (c.DataType?.Value == CellValues.SharedString && int.TryParse(v, out var si) && si < sst.Count) v = sst[si];
                cells.Add(v);
            }
            rows.Add(cells);
            if (rows.Count > 1_000_000) throw new GcFileException("Bảng quá 1 000 000 dòng");
        }
        var header = rows.Count > o.HeaderRow ? rows[o.HeaderRow] : [];
        return new(header, rows.Skip(o.HeaderRow + 1).ToList(), "xlsx", "xlsx", sheets.Select(s => s.Name?.Value ?? "").ToList());
    }

    private static int ColIndex(string? cellRef)
    {
        if (cellRef is null) return 0;
        int n = 0; foreach (var ch in cellRef) { if (!char.IsLetter(ch)) break; n = n * 26 + (char.ToUpperInvariant(ch) - 'A' + 1); }
        return Math.Max(0, n - 1);
    }

    /// <summary>Đọc số theo dấu thập phân đã chọn; không nhận NaN/vô cực (TAB-002).</summary>
    public static bool TryNum(string s, string dec, out double v)
    {
        s = s.Trim().Replace(" ", "").Replace(" ", "");
        if (dec == ",") s = s.Replace(".", "").Replace(',', '.');
        else s = s.Replace(",", "");
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && double.IsFinite(v);
    }

    public static void WriteCsv(string path, List<string> header, IEnumerable<List<string>> rows)
    {
        using var w = new StreamWriter(path, false, new UTF8Encoding(true));
        static string Q(string s) => s.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        w.WriteLine(string.Join(",", header.Select(Q)));
        foreach (var r in rows) w.WriteLine(string.Join(",", r.Select(Q)));
    }

    /// <summary>XLSX tối giản: một trang, dòng tiêu đề đậm, số ghi dạng số (không làm tròn).</summary>
    public static void WriteXlsx(string path, string sheetName, List<string> header, IEnumerable<List<string>> rows, ISet<int> numericCols)
    {
        using var doc = SpreadsheetDocument.Create(path, SpreadsheetDocumentType.Workbook);
        var wb = doc.AddWorkbookPart(); wb.Workbook = new Workbook();
        var styles = wb.AddNewPart<WorkbookStylesPart>();
        styles.Stylesheet = new Stylesheet(
            new Fonts(new Font(), new Font(new Bold())), new Fills(new Fill(new PatternFill { PatternType = PatternValues.None }), new Fill(new PatternFill { PatternType = PatternValues.Gray125 })),
            new Borders(new Border()), new CellFormats(new CellFormat(), new CellFormat { FontId = 1, ApplyFont = true }));
        var ws = wb.AddNewPart<WorksheetPart>();
        var data = new SheetData();
        uint r = 1;
        Row R(IEnumerable<string> cells, bool head)
        {
            var row = new Row { RowIndex = r };
            int c = 0;
            foreach (var v in cells)
            {
                var cell = new Cell { CellReference = Col(c) + r };
                if (!head && numericCols.Contains(c) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) { cell.CellValue = new CellValue(d); cell.DataType = CellValues.Number; }
                else { cell.InlineString = new InlineString(new Text(v ?? "")); cell.DataType = CellValues.InlineString; }
                if (head) cell.StyleIndex = 1;
                row.Append(cell); c++;
            }
            r++;
            return row;
        }
        data.Append(R(header, true));
        foreach (var row in rows) data.Append(R(row, false));
        ws.Worksheet = new Worksheet(data);
        var sheets = wb.Workbook.AppendChild(new Sheets());
        sheets.Append(new Sheet { Id = wb.GetIdOfPart(ws), SheetId = 1, Name = sheetName.Length > 31 ? sheetName[..31] : sheetName });
        wb.Workbook.Save();
    }

    private static string Col(int i) { var s = ""; i++; while (i > 0) { var m = (i - 1) % 26; s = (char)('A' + m) + s; i = (i - 1) / 26; } return s; }
}
