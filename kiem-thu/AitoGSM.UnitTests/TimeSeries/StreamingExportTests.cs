using AitoGSM.Domain.Engineering;
using AitoGSM.Infrastructure.BaoCao;
using AitoGSM.Infrastructure.Engineering;
using AitoGSM.Infrastructure.TimeSeries;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace AitoGSM.UnitTests.TimeSeries;

/// <summary>
/// QM-12 (quy mô 1 000 cảm biến): xuất dữ liệu ghi theo luồng – số đo gốc đọc theo phép đo đầu vào (khóa sắp xếp) thay vì ~1 300 truy vấn
/// lọc sample_id quét cả dự án; đọc ClickHouse từng dòng (không ReadAsString rồi Split); Excel/CSV ghi dần ra phản hồi, nội dung tệp giữ y hệt.
/// </summary>
public sealed class StreamingExportTests
{
    private static readonly Guid P = Guid.NewGuid(), M1 = Guid.NewGuid(), M2 = Guid.NewGuid();
    private static readonly DateTimeOffset From = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero), To = From.AddDays(30);

    [Fact]
    public async Task RawBySamples_LocTheoPhepDoDauVao_MotTruyVan()
    {
        var ids = Enumerable.Range(0, 1000).Select(_ => Guid.NewGuid().ToString()).ToList();
        var fake = new FakeClickHouse
        {
            Respond = _ => string.Join("\n", ids.Take(3).Select(i => $$"""{"sid":"{{i}}","raw_number":2500.5,"source_unit":"Hz"}"""))
                + "\n" + $$"""{"sid":"{{Guid.NewGuid()}}","raw_number":1,"source_unit":"Hz"}""" + "\n", // mẫu không được hỏi – bỏ
        };
        var q = new EngineeringQueries(fake.Client());
        var r = await q.RawBySamplesAsync(P, [M1, M2], ids, From, To, CancellationToken.None);
        var (sql, query) = fake.Calls.Single(); // 1 000 mã mẫu → vẫn MỘT truy vấn (trước: 4 truy vấn quét cả dự án)
        Assert.Contains("measurement_id IN {ms:Array(UUID)}", sql);
        Assert.DoesNotContain("sample_id IN", sql);
        Assert.Contains(M1.ToString(), query);
        Assert.Contains(M2.ToString(), query);
        Assert.Equal(3, r.Count);
        Assert.Equal(2500.5, r[ids[0]].RawNumber);
    }

    [Fact]
    public async Task RawBySamples_ChuaBietPhepDoDauVao_GiuCachCu()
    {
        var fake = new FakeClickHouse();
        var q = new EngineeringQueries(fake.Client());
        await q.RawBySamplesAsync(P, [], Enumerable.Range(0, 650).Select(_ => Guid.NewGuid().ToString()).ToList(), From, To, CancellationToken.None);
        Assert.Equal(3, fake.Calls.Count); // nhóm 300 mã như trước
        Assert.All(fake.Calls, c => Assert.Contains("sample_id IN", c.Sql));
    }

    [Fact]
    public async Task DocLuong_KhongGiuToanBoChuoi()
    {
        var stream = new LazyLineStream(200_000, i => $$"""{"sid":"{{Guid.Empty}}","raw_number":{{i}},"source_unit":"Hz"}""");
        var fake = new FakeClickHouse { RespondStream = _ => stream };
        var seen = 0;
        await foreach (var row in fake.Client().QueryRowsAsync<RawInputValue>("SELECT 1", new Dictionary<string, string>(), CancellationToken.None))
        {
            Assert.Equal(seen, row.RawNumber);
            if (++seen == 10) break;
        }
        Assert.Equal(10, seen);
        // ~14 MB dữ liệu nhưng mới đọc vài chục KB – không dựng cả chuỗi trong bộ nhớ
        Assert.True(stream.BytesRead < 256 * 1024, $"đã đọc {stream.BytesRead} byte");
    }

    [Fact]
    public async Task DocLuong_LoiGiuaChung_BaoClickHouseException()
    {
        var lines = new[] { """{"sid":"a","raw_number":1,"source_unit":"Hz"}""", "Code: 241. DB::Exception: Memory limit (total) exceeded" };
        var fake = new FakeClickHouse { RespondStream = _ => new LazyLineStream(lines.Length, i => lines[i]) };
        await Assert.ThrowsAsync<ClickHouseException>(async () =>
        {
            await foreach (var _ in fake.Client().QueryRowsAsync<RawInputValue>("SELECT 1", new Dictionary<string, string>(), CancellationToken.None)) { }
        });
    }

    [Fact]
    public void DauVaoCongThuc_GomChinhNhietKhiApDayPhu()
    {
        Guid f = Guid.NewGuid(), t = Guid.NewGuid(), b = Guid.NewGuid(), x1 = Guid.NewGuid(), x1t = Guid.NewGuid();
        var p = new FormulaParameters("PRESSURE", true, BarometerMeasurementId: b, Extras: [new FormulaExtra("B", null, x1, x1t), new FormulaExtra("C", null, f, null)]);
        var set = FormulaInputs.Of(f, t, p).ToHashSet();
        Assert.Equal(new HashSet<Guid> { f, t, b, x1, x1t }, set);
        Assert.Equal([f], FormulaInputs.Of(f, null, null));
    }

    [Fact]
    public void ChiaCuaSoXuat_LienTuc_PhuKin()
    {
        var start = From.AddMilliseconds(123);
        var w = ExportWindows.Split(start, To, 12_345, 5_000);
        Assert.Equal(3, w.Count);
        Assert.Equal(start, w[0].From);
        Assert.Equal(To, w[^1].To);
        for (var i = 1; i < w.Count; i++) Assert.Equal(w[i - 1].To, w[i].From);
        Assert.All(w, x => Assert.True(x.From < x.To && x.From.Ticks % TimeSpan.TicksPerMillisecond == 0));
        Assert.Single(ExportWindows.Split(start, To, 10, 5_000));
        Assert.Single(ExportWindows.Split(start, To, 0, 5_000));
    }

    [Fact]
    public async Task ThongKeXuat_GioiHanDongMoiNhat_DemKhongLoai()
    {
        var fake = new FakeClickHouse { Respond = _ => """{"n":7,"kept":5,"start":"2026-12-02T00:00:00.000Z"}""" + "\n" };
        var q = new DataSeriesQueries(fake.Client());
        var s = await q.ExportStatsAsync(P, M1, true, DataSeriesQueries.Raw, "UTC", From, To, 200_000, CancellationToken.None);
        Assert.Equal((7, 5), (s.N, s.Kept));
        var sql = fake.Calls.Single().Sql;
        Assert.Contains("ORDER BY t DESC LIMIT {n:UInt32}", sql);
        Assert.Contains("ifNull(quality, '') NOT IN ('REJECTED', 'INVALID')", sql);
    }

    [Fact]
    public void Csv_DinhDangGiuNguyen()
    {
        Assert.Equal("# AitoGSM – dự án X", DataExportFile.CsvInfo("AitoGSM – dự án X"));
        Assert.Equal("sensor,Thời điểm (Asia/Ho_Chi_Minh),\"Giá trị (kPa, tuyệt đối)\",Chất lượng",
            DataExportFile.CsvHeader(["Thời điểm (Asia/Ho_Chi_Minh)", "Giá trị (kPa, tuyệt đối)", "Chất lượng"]));
        Assert.Equal("\"P1 \"\"x\"\"\",2026-12-01T07:05:09,12.5,,0.1,Hợp lệ,\"a,b\"",
            DataExportFile.CsvRow("P1 \"x\"", [new DateTime(2026, 12, 1, 7, 5, 9), 12.5, null, 0.1, "Hợp lệ", "a,b"]));
        Assert.Equal("P2,2026-12-01T00:00:00,-1.25E-05,0.30000000000000004", DataExportFile.CsvRow("P2", [new DateTime(2026, 12, 1), -1.25E-05, 0.1 + 0.2]));
    }

    private static List<(string Name, IReadOnlyList<string> Info, IReadOnlyList<string> Header, IEnumerable<object?[]> Rows)> Sheets() =>
    [
        ("VW-01 [hố]: áp lực/kẽ rỗng rất dài vượt quá 28 ký tự", ["AitoGSM – dự án X", "Khoảng: …"], ["Thời điểm", "Giá trị (kPa)", "Chất lượng"],
            Enumerable.Range(0, 50).Select(i => new object?[] { new DateTime(2026, 12, 1).AddMinutes(i), i * 0.1, i % 7 == 0 ? null : "Hợp lệ" }).ToList()),
        ("VW-01 [hố]: áp lực/kẽ rỗng rất dài vượt quá 28 ký tự", ["b"], ["Thời điểm", "Trung bình", "Số mẫu"],
            [[new DateTime(2026, 12, 2), null, 3.0], [new DateTime(2026, 12, 3), double.NaN, 4.0]]),
        ("", [], ["x"], []),
    ];

    [Fact]
    public void Excel_GhiLuong_GiongHetBanDungTrongBoNho()
    {
        var expected = OfficeReportRenderer.DataWorkbook(Sheets());
        using var ms = new MemoryStream();
        using (var w = new DataWorkbookWriter(new WriteOnlyStream(ms), Sheets().Count)) // như thân phản hồi HTTP: chỉ ghi, không tua
            foreach (var (name, info, header, rows) in Sheets())
            {
                w.BeginSheet(name, info, header);
                foreach (var r in rows) w.WriteRow(r);
            }
        using var a = SpreadsheetDocument.Open(new MemoryStream(expected), false);
        using var b = SpreadsheetDocument.Open(new MemoryStream(ms.ToArray()), false);
        var sa = a.WorkbookPart!.Workbook.Sheets!.Elements<Sheet>().ToList();
        var sb = b.WorkbookPart!.Workbook.Sheets!.Elements<Sheet>().ToList();
        Assert.Equal(sa.Select(s => (s.Name?.Value, s.SheetId?.Value)), sb.Select(s => (s.Name?.Value, s.SheetId?.Value)));
        for (var i = 0; i < sa.Count; i++)
        {
            var wa = ((WorksheetPart)a.WorkbookPart.GetPartById(sa[i].Id!)).Worksheet.OuterXml;
            var wb = ((WorksheetPart)b.WorkbookPart.GetPartById(sb[i].Id!)).Worksheet.OuterXml;
            Assert.Equal(wa, wb);
        }
        Assert.Equal(a.WorkbookPart.WorkbookStylesPart!.Stylesheet.OuterXml, b.WorkbookPart.WorkbookStylesPart!.Stylesheet.OuterXml);
        Assert.Empty(new DocumentFormat.OpenXml.Validation.OpenXmlValidator().Validate(b)); // gói hợp lệ theo lược đồ OpenXML
    }
}

/// <summary>
/// TR-05 (rà soát trần dữ liệu 23/12/2026): xuất không còn trần 200 000 dòng/cảm biến → một cảm biến có thể vượt giới hạn 1 048 576 dòng/trang của Excel.
/// Bộ ghi tự sang trang tiếp «Tên (2)», «Tên (3)»… (lặp dòng thông tin + tiêu đề), không bỏ dòng nào; gói vẫn hợp lệ OpenXML.
/// </summary>
public sealed class StreamingExportOverflowTests
{
    [Fact]
    public void VuotSoDongMotTrang_TuSangTrangTiep_KhongMatDong()
    {
        using var ms = new MemoryStream();
        using (var w = new DataWorkbookWriter(ms, 2, maxRowsPerSheet: 10))
        {
            w.BeginSheet("VW-01", ["thông tin 1", "thông tin 2", "thông tin 3"], ["Thời điểm", "Giá trị"]); // 4 dòng đầu → 6 dòng số liệu mỗi trang
            for (var i = 0; i < 20; i++) w.WriteRow([new DateTime(2026, 1, 1).AddHours(i), i * 1.0]);
            w.BeginSheet("VW-02", ["x"], ["Thời điểm", "Giá trị"]);
            w.WriteRow([new DateTime(2026, 1, 1), 5.0]);
        }
        using var doc = SpreadsheetDocument.Open(new MemoryStream(ms.ToArray()), false);
        var sheets = doc.WorkbookPart!.Workbook.Sheets!.Elements<Sheet>().ToList();
        Assert.Equal(["VW-01", "VW-01 (2)", "VW-01 (3)", "VW-01 (4)", "VW-02"], sheets.Select(x => x.Name!.Value!));
        var rows = sheets.Select(x => ((WorksheetPart)doc.WorkbookPart.GetPartById(x.Id!)).Worksheet.Descendants<Row>().Count()).ToList();
        Assert.All(rows, n => Assert.True(n <= 10));
        Assert.Equal(20, rows.Take(4).Sum(n => n - 4));          // đủ 20 dòng số liệu, mỗi trang lặp 4 dòng đầu
        Assert.Empty(new DocumentFormat.OpenXml.Validation.OpenXmlValidator().Validate(doc));
    }
}

/// <summary>
/// Đo bộ nhớ là đo TOÀN TIẾN TRÌNH → chạy riêng, KHÔNG song song với test khác (trước đây chập chờn 1/3 lần khi chạy cả bộ).
/// xUnit chạy các bộ DisableParallelization sau khi các bộ song song đã xong.
/// </summary>
[CollectionDefinition(nameof(DoBoNhoKhongSongSong), DisableParallelization = true)]
public sealed class DoBoNhoKhongSongSong;

[Collection(nameof(DoBoNhoKhongSongSong))]
public sealed class StreamingExportMemoryTests
{
    /// <summary>Bộ nhớ còn giữ sau GC (lấy nhỏ nhất của vài lần đo để bỏ nhiễu tạm thời).</summary>
    private static long Retained() => Enumerable.Range(0, 3).Min(_ => GC.GetTotalMemory(forceFullCollection: true));

    [Fact]
    public void Excel_GhiLuong_BoNhoKhongTangTheoSoDong()
    {
        // So bộ nhớ còn giữ sau N = 20 000 dòng với sau 10N = 200 000 dòng của CÙNG một trang đang ghi:
        // bản dựng DOM cũ giữ mọi ô → tăng thêm hàng trăm MB; ghi luồng chỉ giữ bộ đệm nén → gần như không đổi.
        long atN = 0, at10N = 0;
        using (var w = new DataWorkbookWriter(new WriteOnlyStream(Stream.Null), 1))
        {
            w.BeginSheet("VW-01", ["a", "b", "c"], ["Thời điểm", "Giá trị", "Số đọc gốc", "Nhiệt độ", "Hệ số", "Chất lượng"]);
            for (var i = 0; i < 200_000; i++)
            {
                w.WriteRow([new DateTime(2026, 1, 1).AddMinutes(i), i * 0.001, 2500.0 + i, 25.1, "GF=0.0123 · R0=8000", "Hợp lệ"]);
                if (i == 19_999) atN = Retained();
            }
            at10N = Retained();
            GC.KeepAlive(w);
        }
        var growth = at10N - atN; // 180 000 dòng thêm
        Assert.True(growth < 32L * 1024 * 1024, $"bộ nhớ còn giữ tăng {growth / 1024 / 1024} MB khi ghi thêm 180 000 dòng");
    }
}
