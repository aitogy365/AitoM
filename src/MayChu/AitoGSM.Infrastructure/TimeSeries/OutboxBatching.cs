using System.Security.Cryptography;
using System.Text;

namespace AitoGSM.Infrastructure.TimeSeries;

/// <summary>
/// QM-08 (21/12/2026): logic thuần của việc gom job outbox RAW_PERSIST thành một INSERT ClickHouse (test đơn vị được, không cần CSDL).
/// </summary>
public static class OutboxBatching
{
    /// <summary>Số dòng tối đa của một INSERT gộp (một khối ClickHouse ~ một part; 50 000 dòng ≈ vài MB JSON).</summary>
    public const int MaxRowsPerInsert = 50_000;
    /// <summary>Số lô tối đa một nhóm (giữ IN (…) của truy vấn đếm / PostgreSQL vừa phải).</summary>
    public const int MaxBatchesPerInsert = 500;

    /// <summary>
    /// Chia các lô (giữ thứ tự) thành nhóm có tổng số dòng ≤ <paramref name="maxRows"/> và ≤ <paramref name="maxBatches"/> lô.
    /// Một lô tự nó vượt giới hạn thì đi riêng một nhóm (không tách lô – chống trùng và đếm kiểm theo lô).
    /// </summary>
    public static List<List<Guid>> Chunk(IReadOnlyList<(Guid BatchId, int Rows)> items, int maxRows = MaxRowsPerInsert, int maxBatches = MaxBatchesPerInsert)
    {
        var groups = new List<List<Guid>>();
        var cur = new List<Guid>();
        long rows = 0;
        foreach (var (id, n) in items)
        {
            if (cur.Count > 0 && (rows + n > maxRows || cur.Count >= maxBatches))
            {
                groups.Add(cur);
                (cur, rows) = ([], 0);
            }
            cur.Add(id);
            rows += n;
        }
        if (cur.Count > 0) groups.Add(cur);
        return groups;
    }

    /// <summary>
    /// Mã chống trùng chèn cho INSERT gộp: tất định theo TẬP lô (không phụ thuộc thứ tự) → gửi lại đúng nhóm đó bị ClickHouse bỏ qua.
    /// Lô đơn giữ mã cũ «batch:{id}» để lần thử lại của job đang dở trước khi triển khai vẫn được chống trùng.
    /// </summary>
    public static string Token(IReadOnlyCollection<Guid> batches)
    {
        if (batches.Count == 1) return $"batch:{batches.First()}";
        var h = SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(',', batches.Select(b => b.ToString()).Order(StringComparer.Ordinal))));
        return $"batches:{batches.Count}:{Convert.ToHexStringLower(h)[..32]}";
    }

    public static readonly TimeSpan ReconcileFull = TimeSpan.FromHours(24), ReconcileFullEvery = TimeSpan.FromHours(6), ReconcileOverlap = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Cửa sổ đối soát: lần đầu sau khởi động và mỗi 6 giờ quét đủ 24 giờ như cũ; giữa hai lần đó chỉ quét phần mới kể từ lần trước + 15 phút chồng lấn.
    /// Lô DONE đã được đếm kiểm ngay lúc ghi (job chỉ DONE khi ClickHouse đủ mẫu) – đối soát chỉ để bắt mất mát SAU đó, nên quét đủ 6 giờ/lần vẫn giữ.
    /// </summary>
    public static (TimeSpan Window, bool Full) ReconcileWindow(DateTimeOffset now, DateTimeOffset? lastRun, DateTimeOffset? lastFull)
    {
        if (lastRun is null || lastFull is null || now - lastFull.Value >= ReconcileFullEvery) return (ReconcileFull, true);
        var w = now - lastRun.Value + ReconcileOverlap;
        return (w > ReconcileFull ? ReconcileFull : w, false);
    }
}
