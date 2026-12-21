using System.Globalization;
using AitoGSM.Infrastructure.TimeSeries;

namespace AitoGSM.IntegrationTests.TimeSeries;

/// <summary>
/// QM-11: bảng phụ engineering_current (ReplacingMergeTree(computed_at) + MV từ engineering_result) cho đồ thị khoảng dài phải cho KẾT QUẢ Y HỆT
/// nguồn gốc (argMax theo computed_at trên engineering_result) – kể cả sau khi TÍNH LẠI một khoảng (bản mới, có bản thành NULL/INVALID),
/// trước và sau khi ClickHouse gộp phần, và sau khi nạp ngược. ClickHouse THẬT (AITO_TEST_CH) – không có thì bỏ qua. Dữ liệu HƯ CẤU.
/// </summary>
public sealed class EngineeringCurrentChTests : IAsyncLifetime
{
    private ClickHouseOptions _opts = null!;
    private ClickHouseClient _ch = null!;
    private static readonly Guid P = Guid.NewGuid(), M = Guid.NewGuid(), M2 = Guid.NewGuid();
    private static readonly DateTimeOffset From = new(2026, 8, 25, 0, 0, 0, TimeSpan.Zero), To = From.AddDays(75); // cắt qua 4 phân vùng tháng
    private static readonly DateTimeOffset T1 = new(2026, 11, 20, 0, 0, 0, TimeSpan.Zero), T2 = T1.AddDays(1);

    public async Task InitializeAsync()
    {
        var url = Environment.GetEnvironmentVariable("AITO_TEST_CH");
        if (string.IsNullOrWhiteSpace(url)) return;
        _opts = new ClickHouseOptions
        {
            Url = url, Database = $"aito_it_{Guid.NewGuid():N}"[..24],
            User = Environment.GetEnvironmentVariable("AITO_TEST_CH_USER") ?? "default",
            Password = Environment.GetEnvironmentVariable("AITO_TEST_CH_PASSWORD"),
        };
        _ch = new ClickHouseClient(new HttpClient(), _opts);
        await new ClickHouseSchema(_ch).EnsureAsync(CancellationToken.None);
    }

    public async Task DisposeAsync()
    {
        if (_ch is not null) await _ch.ExecuteServerAsync($"DROP DATABASE IF EXISTS {_opts.Database}", CancellationToken.None);
    }

    private static string Ts(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);

    private static object Row(Guid m, DateTimeOffset at, double? value, string quality, Guid run, DateTimeOffset computed) => new Dictionary<string, object?>
    {
        ["project_id"] = P.ToString(), ["measurement_id"] = m.ToString(), ["measured_at"] = Ts(at), ["run_id"] = run.ToString(),
        ["formula_id"] = Guid.Empty.ToString(), ["calibration_id"] = null, ["zero_id"] = null, ["method"] = "AUTO", ["value"] = value, ["unit"] = "kPa",
        ["quality"] = quality, ["reason"] = null, ["qa_rule_version"] = "1", ["input_sample_ids"] = Array.Empty<string>(), ["engine_version"] = "it",
        ["computed_at"] = Ts(computed),
    };

    /// <summary>Lần tính đầu: mỗi giờ một kết quả; có nghi vấn, không hợp lệ, không tính được (NULL).</summary>
    private async Task SeedAsync()
    {
        var run = Guid.NewGuid();
        var rows = new List<object>();
        for (var t = From; t < To; t = t.AddHours(1))
        {
            var i = (int)(t - From).TotalHours;
            var q = i % 37 == 0 ? "SUSPECT" : i % 53 == 0 ? "INVALID" : "VALID";
            rows.Add(Row(M, t, i % 71 == 0 ? null : 100 + 10 * Math.Sin(i / 24.0), q, run, T1));
            rows.Add(Row(M2, t, 5000, "VALID", run, T1)); // phép đo khác cùng dự án – không được lẫn vào
        }
        await _ch.InsertJsonEachRowAsync("engineering_result", rows, $"seed-{run}", CancellationToken.None);
    }

    /// <summary>TÍNH LẠI ngày 10–20: bản mới (computed_at sau), giá trị đổi; một số thành không tính được (NULL, INVALID) – bản cũ vẫn giữ trong nguồn gốc.</summary>
    private async Task RecalcAsync()
    {
        var run = Guid.NewGuid();
        var rows = new List<object>();
        for (var t = From.AddDays(10); t < From.AddDays(20); t = t.AddHours(1))
        {
            var i = (int)(t - From).TotalHours;
            rows.Add(i % 5 == 0 ? Row(M, t, null, "INVALID", run, T2) : Row(M, t, 200 + i * 0.01, "VALID", run, T2));
        }
        await _ch.InsertJsonEachRowAsync("engineering_result", rows, $"recalc-{run}", CancellationToken.None);
    }

    private static readonly ReviewOverlay Review = new([From.AddDays(3).AddHours(5), From.AddDays(15).AddHours(2)], [From.AddDays(1).AddHours(13)]);

    private async Task AssertSameAsync(string step)
    {
        var src = new DataSeriesQueries(_ch, new LongRangeOptions { UseCurrentTable = false });
        var cur = new DataSeriesQueries(_ch, new LongRangeOptions { UseCurrentTable = true, MinDays = 31 });
        foreach (var res in new[] { DataSeriesQueries.Hour, DataSeriesQueries.Day, DataSeriesQueries.Week })
            foreach (var rv in new[] { ReviewOverlay.None, Review })
            {
                var a = await src.PageAsync(P, M, true, res, "Asia/Ho_Chi_Minh", From, To, To, 10_000, CancellationToken.None, review: rv);
                var b = await cur.PageAsync(P, M, true, res, "Asia/Ho_Chi_Minh", From, To, To, 10_000, CancellationToken.None, review: rv);
                Assert.True(a.Count > 0, step);
                Assert.True(a.Count == b.Count, $"{step} {res}: {a.Count} ≠ {b.Count} dòng");
                for (var i = 0; i < a.Count; i++)
                {
                    var (x, y) = (a[i], b[i]);
                    Assert.True(x.T == y.T && x.N == y.N && x.Bad == y.Bad && x.Min == y.Min && x.Max == y.Max && Near(x.Avg, y.Avg),
                        $"{step} {res} dòng {i}: {x} ≠ {y}");
                }
            }
        var s1 = await src.SummaryAsync(P, M, true, From, To, CancellationToken.None, review: Review);
        var s2 = await cur.SummaryAsync(P, M, true, From, To, CancellationToken.None, review: Review);
        Assert.True(s1.N == s2.N && s1.Bad == s2.Bad && s1.Suspect == s2.Suspect && s1.Min == s2.Min && s1.Max == s2.Max && Near(s1.Avg, s2.Avg)
            && s1.First == s2.First && s1.FirstAt == s2.FirstAt && s1.Last == s2.Last && s1.LastAt == s2.LastAt, $"{step} tóm tắt: {s1} ≠ {s2}");
    }

    private static bool Near(double? a, double? b) => a is null ? b is null : b is not null && Math.Abs(a.Value - b.Value) <= 1e-9 * Math.Max(1, Math.Abs(a.Value));

    [ClickHouseFact]
    public async Task BangPhu_GiongNguonGoc_KeCaSauTinhLai_VaSauGopPhan()
    {
        await SeedAsync();
        await AssertSameAsync("sau lần tính đầu");
        await RecalcAsync();
        await AssertSameAsync("sau tính lại, chưa gộp phần"); // FINAL phải chọn bản mới nhất ngay
        await _ch.ExecuteAsync($"OPTIMIZE TABLE {_opts.Database}.engineering_current FINAL", CancellationToken.None);
        await AssertSameAsync("sau tính lại, đã gộp phần");
        // nguồn gốc giữ nguyên mọi lần tính (C1): 2 lần cho ngày 10–20
        var versions = await _ch.ScalarLongAsync(
            $"SELECT count() FROM {_opts.Database}.engineering_result WHERE measurement_id = toUUID('{M}') AND measured_at = toDateTime64('{Ts(From.AddDays(12))}', 3, 'UTC')", CancellationToken.None);
        Assert.Equal(2, versions);
    }

    [ClickHouseFact]
    public async Task NapNguoc_DungBangPhuTuNguonGoc_ChayLaiAnToan()
    {
        await SeedAsync();
        await RecalcAsync();
        // giả lập dữ liệu có từ trước khi tạo MV: xóa trắng bảng PHỤ (chỉ trong CSDL kiểm thử; nguồn gốc không đụng)
        await _ch.ExecuteAsync($"TRUNCATE TABLE {_opts.Database}.engineering_current", CancellationToken.None);
        await Assert.ThrowsAnyAsync<Exception>(() => AssertSameAsync("bảng phụ trống – phải khác"));
        var log = new List<string>();
        var months = await new EngineeringCurrentBackfill(_ch).RunAsync(null, log.Add, CancellationToken.None);
        Assert.Equal(4, months); // 2026-08 … 2026-11
        Assert.DoesNotContain(log, l => l.Contains("THIẾU", StringComparison.Ordinal));
        await AssertSameAsync("sau nạp ngược");
        await new EngineeringCurrentBackfill(_ch).RunAsync("202609", log.Add, CancellationToken.None); // chạy lại một tháng
        await AssertSameAsync("sau nạp ngược lần 2");
    }
}
