using System.Globalization;
using System.IO.Compression;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Spreadsheet;

namespace AitoGSM.Infrastructure.BaoCao;

/// <summary>
/// QM-12: định dạng tệp Xuất dữ liệu (GD-5) tách khỏi endpoint để ghi theo luồng từng dòng – giữ Y HỆT định dạng cũ
/// (CSV: dòng «# …», «sensor,…», thời điểm yyyy-MM-ddTHH:mm:ss, số «R» dấu chấm, ô có , " xuống dòng thì đặt trong ngoặc kép).
/// </summary>
public static class DataExportFile
{
    public static string CsvInfo(string line) => "# " + line;
    public static string CsvHeader(IEnumerable<string> header) => "sensor," + string.Join(',', header.Select(CsvCell));
    public static string CsvRow(string label, object?[] row) => CsvCell(label) + "," + string.Join(',', row.Select(v => v switch
    {
        DateTime t => t.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
        double d => d.ToString("R", CultureInfo.InvariantCulture),
        null => "",
        _ => CsvCell(v.ToString() ?? ""),
    }));
    public static string CsvCell(string v) => v.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
}

/// <summary>
/// QM-12: ghi sổ Excel Xuất dữ liệu THEO LUỒNG – zip ghi tuần tự (ZipArchiveMode.Create, luồng chỉ-ghi được), mỗi trang ghi từng dòng bằng OpenXmlWriter;
/// không dựng cây DOM hàng triệu ô và không giữ từng phần zip trong bộ nhớ (System.IO.Packaging chế độ đọc–ghi giữ cả phần chưa nén tới khi đóng;
/// chế độ chỉ-ghi thì OpenXML SDK 3 không nhận). Nội dung trang/ô/kiểu y hệt <see cref="OfficeReportRenderer.DataWorkbook"/>.
/// Dùng: new(stream, số trang) → BeginSheet → WriteRow… → BeginSheet (trang sau) … → Dispose (ghi workbook, kiểu, quan hệ).
/// </summary>
public sealed class DataWorkbookWriter : IDisposable
{
    private const string RelNs = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string DocRel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    /// <summary>Giới hạn dòng mỗi trang của Excel.</summary>
    public const int ExcelMaxRows = 1_048_576;
    private readonly ZipArchive _zip;
    private readonly int _sheetCount;
    private readonly int _maxRows;
    private int _rows;
    private string _curName = "";
    private IReadOnlyList<string> _curInfo = [];
    private IReadOnlyList<string> _curHeader = [];
    private int _part2;
    private readonly HashSet<string> _names = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _sheets = [];
    private Stream? _part;
    private OpenXmlWriter? _w;
    private bool _done;

    /// <param name="sheetCount">Số trang tối thiểu (số cảm biến). TR-05: trang vượt <paramref name="maxRowsPerSheet"/> dòng → tự thêm trang «Tên (2)»…</param>
    public DataWorkbookWriter(Stream output, int sheetCount, int maxRowsPerSheet = ExcelMaxRows)
    {
        _sheetCount = Math.Max(1, sheetCount);
        _maxRows = Math.Max(2, maxRowsPerSheet);
        _zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        Text("_rels/.rels", $"""<?xml version="1.0" encoding="utf-8"?><Relationships xmlns="{RelNs}"><Relationship Type="{DocRel}/officeDocument" Target="/xl/workbook.xml" Id="rId1" /></Relationships>""");
    }

    /// <summary>[Content_Types].xml ghi lúc đóng – khi đã biết số trang thật (kể cả trang tiếp do tràn dòng).</summary>
    private void ContentTypes()
    {
        var types = new StringBuilder("""<?xml version="1.0" encoding="utf-8"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">""")
            .Append("""<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml" />""")
            .Append("""<Default Extension="xml" ContentType="application/xml" />""")
            .Append("""<Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml" />""")
            .Append("""<Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml" />""");
        for (var i = 1; i <= _sheets.Count; i++)
            types.Append($"""<Override PartName="/xl/worksheets/sheet{i}.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml" />""");
        Text("[Content_Types].xml", types.Append("</Types>").ToString());
    }

    public void BeginSheet(string name, IReadOnlyList<string> info, IReadOnlyList<string> header)
    {
        _curName = name; _curInfo = info; _curHeader = header; _part2 = 1;
        Open(name, info, header);
    }

    private void Open(string name, IReadOnlyList<string> info, IReadOnlyList<string> header)
    {
        EndSheet();
        _sheets.Add(OfficeReportRenderer.DataSheetName(name, _names));
        _part = _zip.CreateEntry($"xl/worksheets/sheet{_sheets.Count}.xml", CompressionLevel.Fastest).Open();
        _w = OpenXmlWriter.Create(_part, Encoding.UTF8);
        _w.WriteStartDocument();
        _w.WriteStartElement(new Worksheet());
        _w.WriteStartElement(new SheetData());
        foreach (var line in info) _w.WriteElement(new Row(OfficeReportRenderer.DataStr(line)));
        _w.WriteElement(new Row(header.Select(h => OfficeReportRenderer.DataStr(h, 1)).ToArray()));
        _rows = info.Count + 1;
    }

    public void WriteRow(object?[] r)
    {
        if (_w is null) throw new InvalidOperationException("Chưa BeginSheet.");
        if (_rows >= _maxRows) Open($"{_curName} ({++_part2})", _curInfo, _curHeader); // TR-05: tràn trang → trang tiếp, không bỏ dòng
        _w!.WriteElement(new Row(r.Select(OfficeReportRenderer.DataCell).ToArray()));
        _rows++;
    }

    private void EndSheet()
    {
        if (_w is null) return;
        _w.WriteEndElement(); // SheetData
        _w.WriteEndElement(); // Worksheet
        _w.Close();
        _part!.Dispose();
        _w = null; _part = null;
    }

    public void Dispose()
    {
        if (_done) return;
        _done = true;
        EndSheet();
        // trang trống cho đủ số đã khai báo (không xảy ra khi endpoint khai đúng số cảm biến)
        while (_sheets.Count < _sheetCount) { BeginSheet("Sheet", [], []); EndSheet(); }
        ContentTypes();
        var wb = new Workbook(new Sheets(_sheets.Select((n, i) => new Sheet { Name = n, SheetId = (uint)(i + 1), Id = $"rId{i + 1}" })));
        using (var s = _zip.CreateEntry("xl/workbook.xml", CompressionLevel.Fastest).Open()) wb.Save(s);
        using (var s = _zip.CreateEntry("xl/styles.xml", CompressionLevel.Fastest).Open()) OfficeReportRenderer.DataStylesheet().Save(s);
        var rels = new StringBuilder($"""<?xml version="1.0" encoding="utf-8"?><Relationships xmlns="{RelNs}">""");
        for (var i = 1; i <= _sheets.Count; i++) rels.Append($"""<Relationship Type="{DocRel}/worksheet" Target="/xl/worksheets/sheet{i}.xml" Id="rId{i}" />""");
        rels.Append($"""<Relationship Type="{DocRel}/styles" Target="/xl/styles.xml" Id="rIdS" /></Relationships>""");
        Text("xl/_rels/workbook.xml.rels", rels.ToString());
        _zip.Dispose();
    }

    private void Text(string path, string content)
    {
        using var s = _zip.CreateEntry(path, CompressionLevel.Fastest).Open();
        var b = new UTF8Encoding(false).GetBytes(content);
        s.Write(b, 0, b.Length);
    }
}
