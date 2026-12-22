using AitoGSM.Infrastructure.TimeSeries;

namespace AitoGSM.IntegrationTests.TimeSeries;

/// <summary>
/// RS-08 (rà soát 22/12/2026): lõi tính AUTO đọc raw theo <c>persisted_at &gt; watermark … LIMIT 5000</c> rồi đặt watermark = persisted_at lớn nhất
/// của lô. persisted_at mặc định now64(3) – GIỐNG NHAU cho cả một INSERT, mà QM-08 gom tới 50 000 dòng / INSERT → một phép đo có &gt; 5 000 dòng
/// trong cùng INSERT (máy thu thập gửi bù nhiều ngày) bị cắt giữa nhóm, phần dư không bao giờ được tính (không kết quả kỹ thuật, không xét cảnh báo).
/// Nay truy vấn KHÔNG cắt giữa một nhóm cùng persisted_at: đọc trọn nhóm (kể cả nhóm lớn hơn giới hạn), dừng ở ranh giới nhóm.
/// ClickHouse THẬT – chỉ chạy khi có AITO_TEST_CH.
/// </summary>
public sealed class EngineeringInputGroupTests : IAsyncLifetime
{
    private ClickHouseOptions _opts = null!;
    private ClickHouseClient _ch = null!;

    public async Task InitializeAsync()
    {
        var url = Environment.GetEnvironmentVariable("AITO_TEST_CH");
        if (string.IsNullOrWhiteSpace(url)) return;
        _opts = new ClickHouseOptions
        {
            Url = url, Database = $"aito_it_{Guid.NewGuid():N}"[..24],
            User = Environment.GetEnvironmentVariable("AITO_TEST_CH_USER") ?? "default", Password = Environment.GetEnvironmentVariable("AITO_TEST_CH_PASSWORD"),
        };
        _ch = new ClickHouseClient(new HttpClient(), _opts);
        await new ClickHouseSchema(_ch).EnsureAsync(CancellationToken.None);
    }

    public async Task DisposeAsync()
    {
        if (_opts is not null) await _ch.ExecuteServerAsync($"DROP DATABASE IF EXISTS {_opts.Database}", CancellationToken.None);
    }

    /// <summary>Chèn <paramref name="n"/> dòng; dòng thứ i có persisted_at = p0 + intDiv(i, per) ms (per = số dòng mỗi nhóm cùng persisted_at).</summary>
    private Task Insert(Guid project, Guid measurement, DateTimeOffset p0, int n, int per) => _ch.ExecuteAsync($"""
        INSERT INTO {_opts.Database}.raw_reading (project_id, sample_id, source_identity_id, signal_source_id, measurement_id, source_sample_id, measured_at,
          raw_kind, raw_number, source_unit, source_timestamp_quality, payload_hash, batch_id, schema_version, server_received_at, persisted_at)
        SELECT toUUID('{project}'), generateUUIDv4(), generateUUIDv4(), generateUUIDv4(), toUUID('{measurement}'), toString(number),
          toDateTime64('{p0:yyyy-MM-dd HH:mm:ss.fff}', 3, 'UTC') - toIntervalMinute(number), 'number', 2500.0, 'Hz', 'SOURCE_CLOCK', repeat('0', 64), generateUUIDv4(), '1.0.0',
          toDateTime64('{p0:yyyy-MM-dd HH:mm:ss.fff}', 3, 'UTC'), toDateTime64('{p0:yyyy-MM-dd HH:mm:ss.fff}', 3, 'UTC') + toIntervalMillisecond(intDiv(number, {per}))
        FROM numbers({n})
        """, default);

    private static DateTimeOffset Ms(DateTimeOffset t) => new(t.UtcDateTime.Ticks / TimeSpan.TicksPerMillisecond * TimeSpan.TicksPerMillisecond, TimeSpan.Zero);

    [ClickHouseFact]
    public async Task MotNhomLonHonGioiHan_DocTronNhom()
    {
        Guid p = Guid.NewGuid(), m = Guid.NewGuid();
        var p0 = Ms(DateTimeOffset.UtcNow.AddMinutes(-5));
        await Insert(p, m, p0, 5760, 5760); // gửi bù 4 ngày số liệu 1 phút trong MỘT INSERT
        var q = new EngineeringQueries(_ch);
        var rows = await q.InputsAfterAsync(p, m, DateTimeOffset.UnixEpoch, p0.AddSeconds(1), 5000, default);
        Assert.Equal(5760, rows.Count);
        Assert.Equal(5760, rows.Select(r => r.SampleId).Distinct().Count());
        // watermark = persisted_at lớn nhất → lượt sau không còn gì (không mất, không lặp)
        Assert.Empty(await q.InputsAfterAsync(p, m, new DateTimeOffset(DateTime.SpecifyKind(rows.Max(r => r.PersistedAt), DateTimeKind.Utc)), p0.AddSeconds(1), 5000, default));
    }

    [ClickHouseFact]
    public async Task NhieuNhomNho_DungORanhGioiNhom_DiHetKhongSot()
    {
        Guid p = Guid.NewGuid(), m = Guid.NewGuid();
        var p0 = Ms(DateTimeOffset.UtcNow.AddMinutes(-5));
        const int n = 12_001, per = 7; // 7 dòng / mili giây – giới hạn 5000 rơi giữa nhóm
        await Insert(p, m, p0, n, per);
        var q = new EngineeringQueries(_ch);
        var seen = new HashSet<Guid>();
        var after = DateTimeOffset.UnixEpoch;
        for (var i = 0; i < 10; i++)
        {
            var rows = await q.InputsAfterAsync(p, m, after, p0.AddSeconds(30), 5000, default);
            if (rows.Count == 0) break;
            Assert.True(rows.Count <= 5000 + per);
            var last = rows.Max(r => r.PersistedAt);
            Assert.Equal(rows.Count(r => r.PersistedAt == last), (int)Math.Min(per, n - (long)(last - p0.UtcDateTime).TotalMilliseconds * per)); // nhóm cuối đủ
            foreach (var r in rows) Assert.True(seen.Add(r.SampleId));
            after = new DateTimeOffset(DateTime.SpecifyKind(last, DateTimeKind.Utc));
        }
        Assert.Equal(n, seen.Count);
    }
}
