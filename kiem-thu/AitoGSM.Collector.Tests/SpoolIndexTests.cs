using AitoMonitoring.Collector.Core.Spool;
using Microsoft.Data.Sqlite;

namespace AitoMonitoring.Collector.Tests;

/// <summary>
/// Bộ đệm lớn vẫn gửi nhanh (lỗi bắt được 27/11/2026 khi nạp 10 tháng dự án mẫu: xác nhận lô quét cả bảng → ~12 mẫu/giây):
/// các câu xác nhận lô / gửi bản tin gốc / lấy lô chờ dùng chỉ mục, kể cả bộ đệm tạo bằng phiên bản cũ (chưa có chỉ mục).
/// </summary>
public sealed class SpoolIndexTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "aito-spool-ix-" + Guid.NewGuid().ToString("N"));
    public SpoolIndexTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private static string Plan(SqliteConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = "EXPLAIN QUERY PLAN " + sql;
        foreach (var p in new[] { "$b", "$sid", "$now" }) cmd.Parameters.AddWithValue(p, "x");
        using var r = cmd.ExecuteReader();
        var s = new List<string>();
        while (r.Read()) s.Add(r.GetString(3));
        return string.Join(" | ", s);
    }

    [Fact]
    public void XacNhanLo_GuiBanTinGoc_DungChiMuc_KeCaBoDemCu()
    {
        var path = Path.Combine(_dir, "s.db");
        // bộ đệm do phiên bản cũ tạo: chỉ có ix_observation_state
        using (var old = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            old.Open();
            using var cmd = old.CreateCommand();
            cmd.CommandText = """
                CREATE TABLE observation(id INTEGER PRIMARY KEY, manufacturer TEXT NOT NULL, device_serial TEXT NOT NULL, channel_code TEXT NOT NULL,
                  dimension TEXT NOT NULL, unit TEXT NOT NULL, number REAL, text TEXT, time_basis TEXT NOT NULL, measured_at_utc TEXT, device_local_time TEXT,
                  source_sample_id TEXT NOT NULL, quality_note TEXT, raw_sha256 TEXT, created_at TEXT NOT NULL, state TEXT NOT NULL, state_reason TEXT,
                  signal_source_id TEXT, measurement_id TEXT, mapping_revision INTEGER, channel_id TEXT, datalogger_id TEXT, resolved_measured_at TEXT,
                  timestamp_quality TEXT, batch_id TEXT, receipt_status TEXT, UNIQUE(manufacturer, device_serial, channel_code, dimension, source_sample_id));
                CREATE INDEX ix_observation_state ON observation(state, id);
                """;
            cmd.ExecuteNonQuery();
        }
        using (new SpoolStore(path, 1L << 30, TimeProvider.System)) { }   // mở bằng phiên bản mới → tự thêm chỉ mục

        using var c = new SqliteConnection($"Data Source={path};Pooling=False");
        c.Open();
        Assert.Contains("ix_observation_batch", Plan(c, "UPDATE observation SET state='ACKED' WHERE batch_id=$b"));
        Assert.Contains("ix_observation_batch", Plan(c, "UPDATE observation SET receipt_status='A' WHERE batch_id=$b AND source_sample_id=$sid"));
        Assert.Contains("ix_raw_frame_pending", Plan(c, "SELECT id FROM raw_frame WHERE uploaded_at IS NULL AND (next_attempt_at IS NULL OR next_attempt_at <= $now) ORDER BY id LIMIT 1"));
        Assert.Contains("ix_batch_state", Plan(c, "SELECT batch_id FROM batch WHERE state='PENDING' AND (next_attempt_at IS NULL OR next_attempt_at <= $now) ORDER BY created_at, rowid LIMIT 1"));
    }
}
