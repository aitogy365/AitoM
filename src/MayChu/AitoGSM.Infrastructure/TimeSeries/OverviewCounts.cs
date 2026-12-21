using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Infrastructure.TimeSeries;

/// <summary>Phép đo đang nối kênh/datalogger (Tổng quan – cột Thiết bị/Kênh).</summary>
public sealed record OverviewLink(Guid MeasurementId, string ChannelCode, Guid DataloggerId, string SerialNumber);

/// <summary>
/// QM-16 (quy mô 1000 cảm biến): truy vấn đếm/nối cho trang Tổng quan một dự án – trang Dữ liệu gọi lại Tổng quan MỖI lần có số mới, nên phải rẻ.
/// </summary>
public static class OverviewCounts
{
    /// <summary>Mọi phép đo của dự án, kể cả đã xóa mềm (số liệu gốc của chúng vẫn được đếm như trước – C1).</summary>
    public static IQueryable<Guid> ProjectMeasurementIds(AitoDbContext db, Guid projectId) =>
        db.Measurements.IgnoreQueryFilters().AsNoTracking().Where(m => m.ProjectId == projectId).Select(m => m.MeasurementId);

    /// <summary>Ánh xạ kênh hiện hành – CHỈ phép đo của dự án (trước QM-16 nạp ánh xạ của MỌI dự án rồi lọc trong bộ nhớ).</summary>
    public static IQueryable<OverviewLink> LinksQuery(AitoDbContext db, Guid projectId, DateTimeOffset now) =>
        from mv in db.SourceMappingVersions.AsNoTracking()
        join c in db.PhysicalChannels.AsNoTracking() on mv.ChannelId equals c.ChannelId
        join d in db.Dataloggers.AsNoTracking() on c.DataloggerId equals d.DataloggerId
        where mv.SupersededAt == null && (mv.EffectiveTo == null || mv.EffectiveTo > now)
              && ProjectMeasurementIds(db, projectId).Contains(mv.MeasurementId)
        select new OverviewLink(mv.MeasurementId, c.ChannelCode, d.DataloggerId, d.SerialNumber);

    /// <summary>
    /// Đếm mẫu một trạng thái trong [since, now) theo chỉ mục ix_sample_ledger_measurement (measurement_id, status, measured_at) – không đọc heap lấy status như
    /// cách cũ (ix (project_id, measured_at) + lọc status trên ~1,5 triệu dòng/ngày ở 1000 cảm biến).
    /// </summary>
    public static IQueryable<long> PgCountQuery(AitoDbContext db, IReadOnlyCollection<Guid> pmids, string status, DateTimeOffset since, DateTimeOffset now)
    {
        var ids = pmids as List<Guid> ?? [.. pmids];
        return db.IngestSamples.AsNoTracking().Where(s => ids.Contains(s.MeasurementId) && s.Status == status && s.MeasuredAt >= since && s.MeasuredAt < now)
            .GroupBy(s => 1).Select(g => g.LongCount());
    }

    /// <summary>
    /// Số mẫu ACCEPTED / QUARANTINED theo thời điểm đo trong [since, now). ACCEPTED đếm trên ClickHouse raw_reading (dự án + khoảng thời gian đo, chỉ đọc phân vùng
    /// tháng liên quan; raw_reading chỉ chứa mẫu ACCEPTED, ghi sau vài giây); ClickHouse lỗi / chưa cấu hình → PostgreSQL theo chỉ mục. QUARANTINED (ít) luôn ở PostgreSQL.
    /// </summary>
    public static async Task<(long Accepted, long Quarantined)> SamplesAsync(AitoDbContext db, EngineeringQueries eq, Guid projectId, DateTimeOffset since, DateTimeOffset now, CancellationToken ct)
    {
        var pmids = await ProjectMeasurementIds(db, projectId).ToListAsync(ct);
        if (pmids.Count == 0) return (0, 0);
        long acc;
        try { acc = (await eq.RawCountsAsync(projectId, since, now, ct)).Sum(r => r.Count); }
        catch (Exception ex) when (ex is ClickHouseException or InvalidOperationException or HttpRequestException)
        {
            acc = await PgCountQuery(db, pmids, "ACCEPTED", since, now).SingleOrDefaultAsync(ct);
        }
        var qua = await PgCountQuery(db, pmids, "QUARANTINED", since, now).SingleOrDefaultAsync(ct);
        return (acc, qua);
    }
}
