using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;

namespace AitoGSM.Collector.Core.Spool;

public sealed record PendingObservation(long Id, Observation Obs, string? Reason);
public sealed record MappedFields(Guid SignalSourceId, Guid MeasurementId, int MappingRevision, Guid? ChannelId, Guid? DataloggerId, DateTimeOffset MeasuredAt, string TimestampQuality);
public sealed record ReadyObservation(long Id, Observation Obs, MappedFields Map);
public sealed record SpoolBatch(Guid BatchId, string Payload, int Attempts);
public sealed record SpoolRaw(long Id, RawFrame Frame, string Sha256, int Attempts);
public sealed record RecordResult(int Inserted, int Duplicates, IReadOnlyList<Observation> Conflicts);

/// <summary>
/// Spool bền tại collector (ICD-R01-03 §6, IEdgeSpool): SQLite WAL + synchronous=FULL – một bản ghi đã trả về là đã fsync.
/// Trạng thái mẫu: PENDING (chưa ánh xạ được) → READY → IN_BATCH → ACKED | REJECTED. Không bao giờ xóa mẫu chưa ACK.
/// Đầy dung lượng → <see cref="SpoolFullException"/> (không âm thầm bỏ – ICD03-T08). Dung lượng = phần đang dùng; thiếu chỗ thì dọn bản đã ACK trước (GL-SP).
/// </summary>
public sealed class SpoolStore : IDisposable
{
    private readonly SqliteConnection _db;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly TimeProvider _clock;
    private readonly long _maxBytes;
    private readonly string _path;

    public SpoolStore(string path, long maxBytes, TimeProvider clock)
    {
        _path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        _clock = clock; _maxBytes = maxBytes;
        _db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _path, Pooling = false }.ToString());
        _db.Open();
        // GL-SP (20/12/2026): trả dung lượng đã dọn về ổ đĩa – bộ đệm mới bật auto_vacuum=INCREMENTAL (phải đặt trước khi tạo bảng);
        // bộ đệm cũ (auto_vacuum=NONE) có nhiều trang trống thì chuyển đổi bằng VACUUM khi mở (chỉ chép phần đang dùng – nhanh).
        var fresh = Scalar("PRAGMA page_count") == 0;
        if (fresh) Exec("PRAGMA auto_vacuum=INCREMENTAL;");
        Exec("PRAGMA journal_mode=WAL; PRAGMA synchronous=FULL; PRAGMA foreign_keys=ON;");
        if (!fresh && Scalar("PRAGMA auto_vacuum") != 2)
        {
            long pages = Scalar("PRAGMA page_count"), free = Scalar("PRAGMA freelist_count");
            if (free * 4 >= pages || pages * Scalar("PRAGMA page_size") < LegacyConvertAlwaysBytes)
                Exec("PRAGMA auto_vacuum=INCREMENTAL; VACUUM; PRAGMA wal_checkpoint(TRUNCATE);");
        }
        Exec("""
            CREATE TABLE IF NOT EXISTS raw_frame(
              id INTEGER PRIMARY KEY, sha256 TEXT NOT NULL UNIQUE, content BLOB NOT NULL, content_type TEXT NOT NULL,
              adapter TEXT NOT NULL, parser_version TEXT NOT NULL, manufacturer TEXT, device_serial TEXT, captured_at TEXT NOT NULL,
              parse_status TEXT NOT NULL, parse_note TEXT, artifact_id TEXT, uploaded_at TEXT, upload_error TEXT,
              attempts INTEGER NOT NULL DEFAULT 0, next_attempt_at TEXT);
            CREATE TABLE IF NOT EXISTS observation(
              id INTEGER PRIMARY KEY, manufacturer TEXT NOT NULL, device_serial TEXT NOT NULL, channel_code TEXT NOT NULL,
              dimension TEXT NOT NULL, unit TEXT NOT NULL, number REAL, text TEXT, time_basis TEXT NOT NULL,
              measured_at_utc TEXT, device_local_time TEXT, source_sample_id TEXT NOT NULL, quality_note TEXT, raw_sha256 TEXT,
              created_at TEXT NOT NULL, state TEXT NOT NULL, state_reason TEXT,
              signal_source_id TEXT, measurement_id TEXT, mapping_revision INTEGER, channel_id TEXT, datalogger_id TEXT,
              resolved_measured_at TEXT, timestamp_quality TEXT, batch_id TEXT, receipt_status TEXT,
              UNIQUE(manufacturer, device_serial, channel_code, dimension, source_sample_id));
            CREATE INDEX IF NOT EXISTS ix_observation_state ON observation(state, id);
            CREATE TABLE IF NOT EXISTS batch(
              batch_id TEXT PRIMARY KEY, payload TEXT NOT NULL, reading_count INTEGER NOT NULL, created_at TEXT NOT NULL,
              state TEXT NOT NULL, attempts INTEGER NOT NULL DEFAULT 0, next_attempt_at TEXT, last_status INTEGER, last_error TEXT, acked_at TEXT);
            CREATE TABLE IF NOT EXISTS kv(key TEXT PRIMARY KEY, value TEXT NOT NULL);
            """);
        // Chỉ mục cho xác nhận lô / gửi bản tin gốc (27/11/2026): thiếu chúng, mỗi lần máy chủ xác nhận một lô 500 mẫu là ~500 lần quét CẢ bảng observation
        // → khi bộ đệm lớn (gửi bù sau nhiều ngày mất mạng, nạp 10 tháng dự án mẫu) tốc độ gửi tụt từ ~430 xuống ~12 mẫu/giây.
        // Tạo trên bộ đệm cũ khi khởi động (IF NOT EXISTS) – vài giây với hàng triệu dòng.
        Exec("""
            CREATE INDEX IF NOT EXISTS ix_observation_batch ON observation(batch_id, source_sample_id);
            CREATE INDEX IF NOT EXISTS ix_raw_frame_pending ON raw_frame(uploaded_at, id);
            CREATE INDEX IF NOT EXISTS ix_batch_state ON batch(state, created_at);
            """);
    }

    public string DatabasePath => _path;

    // ------------------------------------------------------------------ ghi mẫu
    /// <summary>Lưu bản tin gốc + các giá trị trong MỘT giao dịch bền. Chỉ sau khi hàm trả về mới được xác nhận với thiết bị.</summary>
    public async Task<RecordResult> RecordAsync(RawFrame? frame, IReadOnlyList<Observation> observations, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            // GL-SP: thiếu chỗ → dọn ngay bản ĐÃ được máy chủ xác nhận (không chờ hết hạn giữ); chỉ báo đầy khi dữ liệu CHƯA GỬI vượt giới hạn.
            if (UsedBytes() >= _maxBytes) Reclaim(null);
            if (UsedBytes() >= _maxBytes) throw new SpoolFullException($"Spool đạt giới hạn {_maxBytes} byte dữ liệu chưa gửi – ngừng nhận để không ghi đè dữ liệu chưa gửi.");
            using var tx = _db.BeginTransaction();
            string? sha = null;
            if (frame is not null)
            {
                sha = Convert.ToHexStringLower(SHA256.HashData(frame.Content));
                Cmd("""
                    INSERT OR IGNORE INTO raw_frame(sha256, content, content_type, adapter, parser_version, manufacturer, device_serial, captured_at, parse_status, parse_note)
                    VALUES($s,$c,$ct,$a,$pv,$m,$ds,$cap,$ps,$pn)
                    """, tx, ("$s", sha), ("$c", frame.Content), ("$ct", frame.ContentType), ("$a", frame.Adapter), ("$pv", frame.ParserVersion),
                    ("$m", frame.Manufacturer), ("$ds", frame.DeviceSerial), ("$cap", Iso(frame.CapturedAt)), ("$ps", frame.ParseStatus), ("$pn", frame.ParseNote))
                    .ExecuteNonQuery();
            }
            int inserted = 0, dup = 0; var conflicts = new List<Observation>();
            var now = Iso(_clock.GetUtcNow());
            foreach (var o in observations)
            {
                var n = Cmd("""
                    INSERT OR IGNORE INTO observation(manufacturer, device_serial, channel_code, dimension, unit, number, text, time_basis,
                      measured_at_utc, device_local_time, source_sample_id, quality_note, raw_sha256, created_at, state)
                    VALUES($m,$s,$ch,$d,$u,$n,$t,$tb,$mu,$lt,$id,$q,$raw,$now,'PENDING')
                    """, tx, ("$m", o.Manufacturer), ("$s", o.DeviceSerial), ("$ch", o.ChannelCode), ("$d", o.Dimension), ("$u", o.Unit),
                    ("$n", o.Number), ("$t", o.Text), ("$tb", o.TimeBasis), ("$mu", o.MeasuredAtUtc is { } mu ? Iso(mu) : null),
                    ("$lt", o.DeviceLocalTime?.ToString("yyyy-MM-ddTHH:mm:ss.fff", CultureInfo.InvariantCulture)), ("$id", o.SourceSampleId),
                    ("$q", o.QualityNote), ("$raw", sha), ("$now", now)).ExecuteNonQuery();
                if (n == 1) { inserted++; continue; }
                // Đã có cùng định danh: giống hệt → trùng (bỏ có kiểm toán); khác giá trị → xung đột, KHÔNG ghi đè.
                using var r = Cmd("SELECT number, text, unit FROM observation WHERE manufacturer=$m AND device_serial=$s AND channel_code=$ch AND dimension=$d AND source_sample_id=$id",
                    tx, ("$m", o.Manufacturer), ("$s", o.DeviceSerial), ("$ch", o.ChannelCode), ("$d", o.Dimension), ("$id", o.SourceSampleId)).ExecuteReader();
                r.Read();
                double? en = r.IsDBNull(0) ? null : r.GetDouble(0); string? et = r.IsDBNull(1) ? null : r.GetString(1); var eu = r.GetString(2);
                if (Nullable.Equals(en, o.Number) && et == o.Text && eu == o.Unit) dup++; else conflicts.Add(o);
            }
            tx.Commit();
            return new RecordResult(inserted, dup, conflicts);
        }
        finally { _lock.Release(); }
    }

    // ------------------------------------------------------------------ ánh xạ
    public async Task<IReadOnlyList<PendingObservation>> PendingAsync(int limit, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            using var r = Cmd($"SELECT {ObsCols}, state_reason FROM observation WHERE state='PENDING' ORDER BY id LIMIT $l", null, ("$l", limit)).ExecuteReader();
            var list = new List<PendingObservation>();
            while (r.Read()) list.Add(new PendingObservation(r.GetInt64(0), ReadObs(r), r.IsDBNull(13) ? null : r.GetString(13)));
            return list;
        }
        finally { _lock.Release(); }
    }

    public async Task ApplyMappingAsync(IReadOnlyList<(long Id, MappedFields? Map, string? Reason)> results, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            using var tx = _db.BeginTransaction();
            foreach (var (id, map, reason) in results)
            {
                if (map is null)
                    Cmd("UPDATE observation SET state_reason=$r WHERE id=$id AND state='PENDING'", tx, ("$r", reason), ("$id", id)).ExecuteNonQuery();
                else
                    Cmd("""
                        UPDATE observation SET state='READY', state_reason=NULL, signal_source_id=$s, measurement_id=$m, mapping_revision=$rev,
                          channel_id=$c, datalogger_id=$d, resolved_measured_at=$t, timestamp_quality=$q WHERE id=$id AND state='PENDING'
                        """, tx, ("$s", map.SignalSourceId.ToString()), ("$m", map.MeasurementId.ToString()), ("$rev", map.MappingRevision),
                        ("$c", map.ChannelId?.ToString()), ("$d", map.DataloggerId?.ToString()), ("$t", Iso(map.MeasuredAt)), ("$q", map.TimestampQuality), ("$id", id))
                        .ExecuteNonQuery();
            }
            tx.Commit();
        }
        finally { _lock.Release(); }
    }

    // ------------------------------------------------------------------ đóng lô
    /// <summary>
    /// Lấy tối đa <paramref name="max"/> mẫu READY, dựng payload bằng <paramref name="build"/>, lưu lô + chuyển mẫu sang IN_BATCH trong một giao dịch.
    /// <paramref name="group"/>: mỗi lô chỉ một nhóm (máy phục vụ nhiều dự án – một lô = một dự án); mẫu nhóm khác ở lại READY cho lô sau.
    /// </summary>
    public async Task<SpoolBatch?> CreateBatchAsync(int max, Func<Guid, IReadOnlyList<ReadyObservation>, string> build, CancellationToken ct = default,
        Func<ReadyObservation, Guid>? group = null)
    {
        await _lock.WaitAsync(ct);
        try
        {
            using var tx = _db.BeginTransaction();
            var items = new List<ReadyObservation>();
            using (var r = Cmd($"""
                SELECT {ObsCols}, signal_source_id, measurement_id, mapping_revision, channel_id, datalogger_id, resolved_measured_at, timestamp_quality
                FROM observation WHERE state='READY' ORDER BY id LIMIT $l
                """, tx, ("$l", max)).ExecuteReader())
                while (r.Read())
                    items.Add(new ReadyObservation(r.GetInt64(0), ReadObs(r), new MappedFields(
                        Guid.Parse(r.GetString(13)), Guid.Parse(r.GetString(14)), r.GetInt32(15),
                        r.IsDBNull(16) ? null : Guid.Parse(r.GetString(16)), r.IsDBNull(17) ? null : Guid.Parse(r.GetString(17)),
                        DateTimeOffset.Parse(r.GetString(18), CultureInfo.InvariantCulture), r.GetString(19))));
            if (items.Count == 0) return null;
            if (group is not null) { var g0 = group(items[0]); items = items.Where(i => group(i) == g0).ToList(); }
            var batchId = Guid.CreateVersion7();
            var payload = build(batchId, items);
            Cmd("INSERT INTO batch(batch_id, payload, reading_count, created_at, state) VALUES($b,$p,$n,$t,'PENDING')", tx,
                ("$b", batchId.ToString()), ("$p", payload), ("$n", items.Count), ("$t", Iso(_clock.GetUtcNow()))).ExecuteNonQuery();
            foreach (var i in items)
                Cmd("UPDATE observation SET state='IN_BATCH', batch_id=$b WHERE id=$id", tx, ("$b", batchId.ToString()), ("$id", i.Id)).ExecuteNonQuery();
            tx.Commit();
            return new SpoolBatch(batchId, payload, 0);
        }
        finally { _lock.Release(); }
    }

    public async Task<SpoolBatch?> NextBatchAsync(CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            using var r = Cmd("SELECT batch_id, payload, attempts FROM batch WHERE state='PENDING' AND (next_attempt_at IS NULL OR next_attempt_at <= $now) ORDER BY created_at, rowid LIMIT 1",
                null, ("$now", Iso(_clock.GetUtcNow()))).ExecuteReader();
            return r.Read() ? new SpoolBatch(Guid.Parse(r.GetString(0)), r.GetString(1), r.GetInt32(2)) : null;
        }
        finally { _lock.Release(); }
    }

    /// <summary>Máy chủ đã xác nhận lưu bền (202/200): chỉ lúc này mẫu mới thành ACKED (ICD03-T07).</summary>
    public async Task AckBatchAsync(Guid batchId, int httpStatus, IReadOnlyDictionary<string, string> readingStatuses, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            using var tx = _db.BeginTransaction();
            var now = Iso(_clock.GetUtcNow());
            Cmd("UPDATE batch SET state='ACKED', acked_at=$t, last_status=$s, attempts=attempts+1 WHERE batch_id=$b", tx,
                ("$t", now), ("$s", httpStatus), ("$b", batchId.ToString())).ExecuteNonQuery();
            Cmd("UPDATE observation SET state='ACKED' WHERE batch_id=$b", tx, ("$b", batchId.ToString())).ExecuteNonQuery();
            foreach (var (sid, st) in readingStatuses)
                Cmd("UPDATE observation SET receipt_status=$st WHERE batch_id=$b AND source_sample_id=$sid", tx,
                    ("$st", st), ("$b", batchId.ToString()), ("$sid", sid)).ExecuteNonQuery();
            tx.Commit();
        }
        finally { _lock.Release(); }
    }

    /// <summary>Lỗi vĩnh viễn (422/409/413/400): giữ lại lô và mẫu ở trạng thái REJECTED để người xem – không gửi lặp vô hạn.</summary>
    public async Task RejectBatchAsync(Guid batchId, int httpStatus, string error, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            using var tx = _db.BeginTransaction();
            Cmd("UPDATE batch SET state='REJECTED', last_status=$s, last_error=$e, attempts=attempts+1 WHERE batch_id=$b", tx,
                ("$s", httpStatus), ("$e", Cap(error, 2000)), ("$b", batchId.ToString())).ExecuteNonQuery();
            Cmd("UPDATE observation SET state='REJECTED' WHERE batch_id=$b", tx, ("$b", batchId.ToString())).ExecuteNonQuery();
            tx.Commit();
        }
        finally { _lock.Release(); }
    }

    /// <summary>Lỗi tạm thời: giữ nguyên lô (cùng batchId, cùng nội dung) để gửi lại sau – idempotent phía máy chủ.</summary>
    public async Task DeferBatchAsync(Guid batchId, int? httpStatus, string error, DateTimeOffset nextAttemptAt, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            Cmd("UPDATE batch SET attempts=attempts+1, next_attempt_at=$n, last_status=$s, last_error=$e WHERE batch_id=$b", null,
                ("$n", Iso(nextAttemptAt)), ("$s", httpStatus), ("$e", Cap(error, 2000)), ("$b", batchId.ToString())).ExecuteNonQuery();
        }
        finally { _lock.Release(); }
    }

    // ------------------------------------------------------------------ bản tin gốc
    public async Task<SpoolRaw?> NextRawAsync(CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            using var r = Cmd("""
                SELECT id, content, content_type, adapter, parser_version, manufacturer, device_serial, captured_at, parse_status, parse_note, sha256, attempts
                FROM raw_frame WHERE uploaded_at IS NULL AND (next_attempt_at IS NULL OR next_attempt_at <= $now) ORDER BY id LIMIT 1
                """, null, ("$now", Iso(_clock.GetUtcNow()))).ExecuteReader();
            if (!r.Read()) return null;
            var f = new RawFrame((byte[])r["content"], r.GetString(2), r.GetString(3), r.GetString(4), Str(r, 5), Str(r, 6),
                DateTimeOffset.Parse(r.GetString(7), CultureInfo.InvariantCulture), r.GetString(8), Str(r, 9));
            return new SpoolRaw(r.GetInt64(0), f, r.GetString(10), r.GetInt32(11));
        }
        finally { _lock.Release(); }
    }

    public async Task CompleteRawAsync(long id, Guid? artifactId, string? error, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            Cmd("UPDATE raw_frame SET uploaded_at=$t, artifact_id=$a, upload_error=$e, attempts=attempts+1 WHERE id=$id", null,
                ("$t", Iso(_clock.GetUtcNow())), ("$a", artifactId?.ToString()), ("$e", error is null ? null : Cap(error, 1000)), ("$id", id)).ExecuteNonQuery();
        }
        finally { _lock.Release(); }
    }

    public async Task DeferRawAsync(long id, DateTimeOffset nextAttemptAt, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            Cmd("UPDATE raw_frame SET attempts=attempts+1, next_attempt_at=$n WHERE id=$id", null, ("$n", Iso(nextAttemptAt)), ("$id", id)).ExecuteNonQuery();
        }
        finally { _lock.Release(); }
    }

    // ------------------------------------------------------------------ tiện ích
    public async Task<Dictionary<string, object?>> StatsAsync(CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var s = new Dictionary<string, object?>();
            using (var r = Cmd("SELECT state, COUNT(*) FROM observation GROUP BY state", null).ExecuteReader())
                while (r.Read()) s["observations" + r.GetString(0)] = r.GetInt64(1);
            s["oldestPendingAt"] = Cmd("SELECT MIN(created_at) FROM observation WHERE state IN ('PENDING','READY','IN_BATCH')", null).ExecuteScalar() as string;
            s["lastServerAckAt"] = Cmd("SELECT MAX(acked_at) FROM batch", null).ExecuteScalar() as string;
            s["batchesPending"] = Cmd("SELECT COUNT(*) FROM batch WHERE state='PENDING'", null).ExecuteScalar();
            s["batchesRejected"] = Cmd("SELECT COUNT(*) FROM batch WHERE state='REJECTED'", null).ExecuteScalar();
            s["rawPendingUpload"] = Cmd("SELECT COUNT(*) FROM raw_frame WHERE uploaded_at IS NULL", null).ExecuteScalar();
            s["spoolBytes"] = UsedBytes();
            s["spoolFileBytes"] = FileBytes();
            s["spoolMaxBytes"] = _maxBytes;
            return s;
        }
        finally { _lock.Release(); }
    }

    public async Task<string?> GetKvAsync(string key, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try { return Cmd("SELECT value FROM kv WHERE key=$k", null, ("$k", key)).ExecuteScalar() as string; }
        finally { _lock.Release(); }
    }

    public async Task SetKvAsync(string key, string value, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try { Cmd("INSERT INTO kv(key, value) VALUES($k,$v) ON CONFLICT(key) DO UPDATE SET value=excluded.value", null, ("$k", key), ("$v", value)).ExecuteNonQuery(); }
        finally { _lock.Release(); }
    }

    /// <summary>
    /// Xóa bản sao cục bộ ĐÃ được máy chủ xác nhận, quá hạn giữ – hoặc mọi bản đã xác nhận khi spool đã dùng quá <see cref="HighWaterFraction"/> giới hạn
    /// (GL-SP 20/12/2026). Không đụng dữ liệu chưa ACK. Sau khi dọn trả dung lượng về ổ đĩa (incremental_vacuum) và thu gọn WAL.
    /// </summary>
    public async Task<int> PurgeAsync(TimeSpan retention, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try { return Reclaim(UsedBytes() >= (long)(_maxBytes * HighWaterFraction) ? null : Iso(_clock.GetUtcNow() - retention)); }
        finally { _lock.Release(); }
    }

    /// <summary>Spool đã dùng quá tỉ lệ này của giới hạn → dọn định kỳ xóa cả bản đã xác nhận chưa quá hạn giữ.</summary>
    public const double HighWaterFraction = 0.8;
    /// <summary>Bộ đệm cũ nhỏ hơn mức này luôn được chuyển sang auto_vacuum khi mở (VACUUM rất nhanh).</summary>
    private const long LegacyConvertAlwaysBytes = 64L << 20;

    /// <summary>Dọn bản đã ACK (cutoff null = mọi bản đã ACK) + bản tin gốc đã gửi; gọi khi đang giữ khóa.</summary>
    private int Reclaim(string? cutoff)
    {
        cutoff ??= "9999-12-31T23:59:59.9999999Z";
        int n;
        using (var tx = _db.BeginTransaction())
        {
            n = Cmd("DELETE FROM observation WHERE state='ACKED' AND batch_id IN (SELECT batch_id FROM batch WHERE state='ACKED' AND acked_at < $c)", tx, ("$c", cutoff)).ExecuteNonQuery();
            n += Cmd("DELETE FROM batch WHERE state='ACKED' AND acked_at < $c AND NOT EXISTS (SELECT 1 FROM observation o WHERE o.batch_id = batch.batch_id)", tx, ("$c", cutoff)).ExecuteNonQuery();
            n += Cmd("DELETE FROM raw_frame WHERE artifact_id IS NOT NULL AND uploaded_at < $c", tx, ("$c", cutoff)).ExecuteNonQuery();
            tx.Commit();
        }
        if (n > 0) Exec("PRAGMA incremental_vacuum; PRAGMA wal_checkpoint(TRUNCATE);");
        return n;
    }

    public void Dispose() { _db.Dispose(); _lock.Dispose(); }

    // ------------------------------------------------------------------ nội bộ
    private const string ObsCols = "id, manufacturer, device_serial, channel_code, dimension, unit, number, text, time_basis, measured_at_utc, device_local_time, source_sample_id, quality_note";

    private static Observation ReadObs(SqliteDataReader r) => new(
        r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5),
        r.IsDBNull(6) ? null : r.GetDouble(6), Str(r, 7), r.GetString(8),
        r.IsDBNull(9) ? null : DateTimeOffset.Parse(r.GetString(9), CultureInfo.InvariantCulture),
        r.IsDBNull(10) ? null : DateTime.ParseExact(r.GetString(10), "yyyy-MM-ddTHH:mm:ss.fff", CultureInfo.InvariantCulture),
        r.GetString(11), Str(r, 12));

    /// <summary>
    /// Dung lượng ĐANG DÙNG (GL-SP 20/12/2026): trang có dữ liệu × kích thước trang + WAL. Không dùng kích thước tệp – SQLite không tự co tệp khi xóa dòng,
    /// tính theo tệp làm spool «đầy» vĩnh viễn sau một đợt nạp lớn dù đã dọn.
    /// </summary>
    private long UsedBytes()
    {
        var used = (Scalar("PRAGMA page_count") - Scalar("PRAGMA freelist_count")) * Scalar("PRAGMA page_size");
        return used + (File.Exists(_path + "-wal") ? new FileInfo(_path + "-wal").Length : 0);
    }

    private long FileBytes()
    {
        long size = 0;
        foreach (var f in new[] { _path, _path + "-wal" })
            if (File.Exists(f)) size += new FileInfo(f).Length;
        return size;
    }

    private long Scalar(string sql) { using var c = _db.CreateCommand(); c.CommandText = sql; return Convert.ToInt64(c.ExecuteScalar(), CultureInfo.InvariantCulture); }

    private static string? Str(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);
    private static string Iso(DateTimeOffset t) => t.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffffffZ", CultureInfo.InvariantCulture);
    private static string Cap(string s, int n) => s.Length > n ? s[..n] : s;

    private void Exec(string sql) { using var c = _db.CreateCommand(); c.CommandText = sql; c.ExecuteNonQuery(); }

    private SqliteCommand Cmd(string sql, SqliteTransaction? tx, params (string Name, object? Value)[] ps)
    {
        var c = _db.CreateCommand();
        c.CommandText = sql; c.Transaction = tx;
        foreach (var (n, v) in ps) c.Parameters.AddWithValue(n, v ?? DBNull.Value);
        return c;
    }
}
