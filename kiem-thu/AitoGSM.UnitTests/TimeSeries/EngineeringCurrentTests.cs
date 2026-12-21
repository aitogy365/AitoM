using AitoGSM.Infrastructure.TimeSeries;

namespace AitoGSM.UnitTests.TimeSeries;

/// <summary>
/// QM-11 (quy mô 1 000 cảm biến): bảng phụ engineering_current (giá trị kỹ thuật HIỆN HÀNH, một dòng mỗi thời điểm đo) cho đồ thị khoảng dài.
/// Chọn nguồn theo khoảng + công tắc cấu hình (mặc định TẮT cho tới khi nạp ngược xong); nguồn gốc engineering_result giữ nguyên (C1).
/// </summary>
public sealed class EngineeringCurrentTests
{
    private static readonly Guid P = Guid.NewGuid(), M = Guid.NewGuid();
    private static readonly DateTimeOffset To = new(2026, 12, 21, 0, 0, 0, TimeSpan.Zero);
    private const string SummaryRow = """{"n":0,"bad":0,"suspect":0,"min":null,"max":null,"avg":null,"first":null,"first_at":null,"last":null,"last_at":null}""";

    [Fact]
    public void MacDinh_Tat_LuonDocNguonGoc()
    {
        var o = new LongRangeOptions();
        Assert.False(o.UseCurrentTable);
        Assert.False(SeriesSource.UseCurrent(o, engineering: true, DataSeriesQueries.Day, To.AddYears(-10), To));
    }

    [Theory]
    [InlineData(true, "DAY", 60, true)]
    [InlineData(true, "WEEK", 3650, true)]
    [InlineData(true, "HOUR", 31, true)]    // đúng ngưỡng → bảng phụ
    [InlineData(true, "HOUR", 30, false)]   // dưới ngưỡng → nguồn gốc
    [InlineData(true, "RAW", 3650, false)]  // từng lần đo cần mã mẫu đầu vào + lý do → luôn nguồn gốc
    [InlineData(false, "DAY", 3650, false)] // số đo gốc (không công thức) → không có bảng phụ
    public void ChonNguonTheoKhoang(bool engineering, string res, int days, bool expected)
    {
        var o = new LongRangeOptions { UseCurrentTable = true, MinDays = 31 };
        Assert.Equal(expected, SeriesSource.UseCurrent(o, engineering, res, To.AddDays(-days), To));
    }

    [Fact]
    public void NguongCauHinhDuoc()
    {
        var o = new LongRangeOptions { UseCurrentTable = true, MinDays = 7 };
        Assert.True(SeriesSource.UseCurrent(o, true, DataSeriesQueries.Hour, To.AddDays(-7), To));
        Assert.False(SeriesSource.UseCurrent(o, true, DataSeriesQueries.Hour, To.AddDays(-6), To));
    }

    [Fact]
    public async Task Page_KhoangDai_BatCongTac_DocBangPhuFinal()
    {
        var fake = new FakeClickHouse();
        var q = new DataSeriesQueries(fake.Client(), new LongRangeOptions { UseCurrentTable = true });
        await q.PageAsync(P, M, true, DataSeriesQueries.Day, "Asia/Ho_Chi_Minh", To.AddYears(-10), To, To, 200, CancellationToken.None);
        var (sql, query) = fake.Calls.Single();
        Assert.Contains("aito.engineering_current FINAL", sql);
        Assert.DoesNotContain("engineering_result", sql);
        Assert.Contains("measurement_id = {m:UUID}", sql);
        Assert.Contains("toStartOfDay(measured_at, {z:String})", sql); // gộp ngày vẫn theo múi giờ dự án
        Assert.Contains("do_not_merge_across_partitions_select_final=1", query);
    }

    [Fact]
    public async Task Page_CongTacTat_DocNguonGoc()
    {
        var fake = new FakeClickHouse();
        var q = new DataSeriesQueries(fake.Client(), new LongRangeOptions { UseCurrentTable = false });
        await q.PageAsync(P, M, true, DataSeriesQueries.Day, "UTC", To.AddYears(-10), To, To, 200, CancellationToken.None);
        Assert.Contains("aito.engineering_result", fake.Calls.Single().Sql);
        Assert.DoesNotContain("engineering_current", fake.Calls.Single().Sql);
    }

    [Fact]
    public async Task Page_KhoangNgan_DocNguonGoc()
    {
        var fake = new FakeClickHouse();
        var q = new DataSeriesQueries(fake.Client(), new LongRangeOptions { UseCurrentTable = true });
        await q.PageAsync(P, M, true, DataSeriesQueries.Hour, "UTC", To.AddDays(-7), To, To, 200, CancellationToken.None);
        Assert.Contains("aito.engineering_result", fake.Calls.Single().Sql);
    }

    [Fact]
    public async Task Summary_KhoangDai_BatCongTac_DocBangPhu_GiuXemXet()
    {
        var fake = new FakeClickHouse { Respond = _ => SummaryRow + "\n" };
        var q = new DataSeriesQueries(fake.Client(), new LongRangeOptions { UseCurrentTable = true });
        var rv = new ReviewOverlay([To.AddDays(-100)], []);
        await q.SummaryAsync(P, M, true, To.AddYears(-3), To, CancellationToken.None, review: rv);
        var sql = fake.Calls.Single().Sql;
        Assert.Contains("aito.engineering_current FINAL", sql);
        Assert.Contains("'REJECTED'", sql); // quyết định Loại khi xem xét vẫn áp lên bảng phụ
    }

    [Fact]
    public void NapNguoc_TheoTungPhanVungThang_KhongGomNhom()
    {
        var sql = EngineeringCurrentBackfill.InsertSql("aito", "202612");
        Assert.StartsWith("INSERT INTO aito.engineering_current", sql);
        Assert.Contains("FROM aito.engineering_result WHERE _partition_id = '202612'", sql);
        Assert.DoesNotContain("GROUP BY", sql); // nạp luồng – ReplacingMergeTree tự giữ bản tính mới nhất, không tốn RAM gom nhóm
        Assert.Throws<ArgumentException>(() => EngineeringCurrentBackfill.InsertSql("aito", "2026'; DROP TABLE x"));
        Assert.Throws<ArgumentException>(() => EngineeringCurrentBackfill.InsertSql("aito", "20261"));
    }

    [Fact] // QM-19: triển khai VPS 21/12/2026 – tài khoản aito_app (allow_databases = aitomonitoring) bị 403 khi đọc system.parts
    public async Task NapNguoc_LietKeThang_KhongDungBangHeThong()
    {
        var fake = new FakeClickHouse { Respond = s => s.Contains("DISTINCT _partition_id") ? "202611\n202612\n" : "" };
        var parts = await new EngineeringCurrentBackfill(fake.Client()).PartitionsAsync(CancellationToken.None);
        Assert.Equal(["202611", "202612"], parts);
        var sql = Assert.Single(fake.Calls).Sql;
        Assert.DoesNotContain("system.", sql);
        Assert.Contains("FROM aito.engineering_result", sql);
    }

    [Fact]
    public async Task NapNguoc_ChiMotThang_VaTatCaThang()
    {
        var fake = new FakeClickHouse { Respond = s => s.Contains("DISTINCT _partition_id") ? "202611\n202612\n" : s.Contains("uniq(") ? "5\n" : "" };
        var b = new EngineeringCurrentBackfill(fake.Client());
        var log = new List<string>();
        var n = await b.RunAsync("202612", log.Add, CancellationToken.None);
        Assert.Equal(1, n);
        Assert.Single(fake.Calls, c => c.Sql.StartsWith("INSERT INTO aito.engineering_current", StringComparison.Ordinal) && c.Sql.Contains("'202612'"));
        fake.Calls.Clear();
        n = await b.RunAsync(null, log.Add, CancellationToken.None);
        Assert.Equal(2, n);
        Assert.Equal(2, fake.Calls.Count(c => c.Sql.StartsWith("INSERT INTO aito.engineering_current", StringComparison.Ordinal)));
        Assert.NotEmpty(log);
    }

    [Fact]
    public void SchemaPhu_ReplacingTheoComputedAt_VaMvTuNguonGoc()
    {
        var asm = typeof(ClickHouseSchema).Assembly;
        string Read(string suffix)
        {
            var name = asm.GetManifestResourceNames().Single(n => n.StartsWith("clickhouse/", StringComparison.Ordinal) && n.EndsWith(suffix, StringComparison.Ordinal));
            using var r = new StreamReader(asm.GetManifestResourceStream(name)!);
            return r.ReadToEnd();
        }
        var table = Read("_engineering_current.sql");
        Assert.Contains("ReplacingMergeTree(computed_at)", table);
        Assert.Contains("ORDER BY (project_id, measurement_id, measured_at)", table);
        Assert.Contains("PARTITION BY toYYYYMM(measured_at)", table);
        var mv = Read("_engineering_current_mv.sql");
        Assert.Contains("TO {db}.engineering_current", mv);
        Assert.Contains("FROM {db}.engineering_result", mv);
        // ClickHouseSchema gửi cả tệp trong MỘT lệnh HTTP → mỗi tệp chỉ một câu lệnh
        foreach (var n in asm.GetManifestResourceNames().Where(n => n.StartsWith("clickhouse/", StringComparison.Ordinal)))
        {
            using var r = new StreamReader(asm.GetManifestResourceStream(n)!);
            var body = string.Join('\n', r.ReadToEnd().Split('\n').Where(l => !l.TrimStart().StartsWith("--", StringComparison.Ordinal))).Trim().TrimEnd(';');
            Assert.DoesNotContain(";", body);
        }
    }
}
