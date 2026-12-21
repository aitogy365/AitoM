using AitoGSM.Infrastructure.Alarms;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.IntegrationTests.BanDo;

/// <summary>
/// QM-05 (quy mô 1000 cảm biến): trục «Chất lượng» trên Bản đồ lấy lần đánh giá ngưỡng gần nhất (≤ at) của từng phép đo.
/// Trước đây GroupBy(MeasurementId).First() → EF dịch ROW_NUMBER() OVER (PARTITION BY …) trên MỌI phiên đánh giá của các phép đo
/// (WindowAgg – hàng trăm triệu dòng/năm), chạy mỗi lần tải /map/features. Nay: mỗi phép đo một LATERAL … ORDER BY … LIMIT 1
/// trên ix_evaluation_measurement_id_measured_at. Kiểm: kết quả GIỐNG HỆT truy vấn cũ (kể cả xem lại thời điểm quá khứ) + kế hoạch
/// truy vấn không có WindowAgg. Dữ liệu HƯ CẤU.
/// </summary>
public sealed class PointHealthLastEvalTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Truy vấn CŨ (trước QM-05) giữ nguyên làm chuẩn đối chiếu.</summary>
    private static Task<List<LastEvaluation>> OldAsync(AitoDbContext db, List<Guid> mids, DateTimeOffset at) =>
        db.AlarmEvaluations.AsNoTracking().Where(e => mids.Contains(e.MeasurementId) && e.MeasuredAt <= at)
            .GroupBy(e => e.MeasurementId)
            .Select(g => g.OrderByDescending(e => e.MeasuredAt).ThenByDescending(e => e.EvaluatedAt)
                .Select(e => new LastEvaluation(e.MeasurementId, e.MeasuredAt, e.Quality)).First())
            .ToListAsync();

    private async Task<List<Guid>> SeedAsync()
    {
        await using var db = fx.CreateDb();
        var mids = Enumerable.Range(0, 6).Select(_ => Guid.CreateVersion7()).ToList();
        foreach (var (m, i) in mids.Select((m, i) => (m, i)))
            db.Measurements.Add(new Measurement { MeasurementId = m, ProjectId = fx.Seed.Project, QuantityId = fx.Seed.Quantity, Code = $"QM05-{i}-{m:N}"[..20] });
        var rnd = new Random(5);
        string[] q = ["VALID", "SUSPECT", "INVALID"];
        void Ev(Guid m, DateTimeOffset measured, DateTimeOffset evaluated, string quality) => db.AlarmEvaluations.Add(new AlarmEvaluation
        {
            EvaluationId = Guid.CreateVersion7(), ProjectId = fx.Seed.Project, MeasurementId = m, RuleId = Guid.CreateVersion7(), RuleRevision = 1,
            ReadingKey = Guid.NewGuid().ToString("N"), Source = "RAW", MeasuredAt = measured, ReceivedAt = measured, Quality = quality, State = "NORMAL",
            Reason = "hư cấu", EvaluatedAt = evaluated,
        });
        // m0..m3: nhiều phiên theo giờ, mỗi mốc 1–3 quy tắc đánh giá ở các thời điểm khác nhau (đánh giá lại → evaluated_at muộn hơn thắng)
        for (var k = 0; k < 4; k++)
            for (var h = 0; h < 48; h++)
                for (var r = 0; r < 1 + (h + k) % 3; r++)
                    Ev(mids[k], T0.AddHours(h), T0.AddHours(h).AddMinutes(1 + r * 7 + rnd.Next(3)), q[rnd.Next(3)]);
        // m4: mọi phiên ở TƯƠNG LAI so với các mốc xem lại sớm → không có dòng
        for (var h = 40; h < 48; h++) Ev(mids[4], T0.AddHours(h), T0.AddHours(h).AddMinutes(2), "SUSPECT");
        // m5: không có phiên đánh giá nào
        await db.SaveChangesAsync();
        return mids;
    }

    [PostgresFact]
    public async Task LanDanhGiaCuoi_GiongHetTruyVanCu_KeCaXemLaiQuaKhu()
    {
        var mids = await SeedAsync();
        await using var db = fx.CreateDb();
        DateTimeOffset[] ats = [T0.AddHours(-1), T0, T0.AddHours(10).AddMinutes(30), T0.AddHours(39).AddMinutes(59), T0.AddHours(40), T0.AddHours(47), T0.AddDays(30)];
        foreach (var at in ats)
        {
            var oldRows = (await OldAsync(db, mids, at)).OrderBy(r => r.MeasurementId).ToList();
            var newRows = (await LastEvaluationQueries.LastAsync(db, mids, at, CancellationToken.None)).OrderBy(r => r.MeasurementId).ToList();
            Assert.Equal(oldRows, newRows);
        }
        // kiểm thêm giá trị cụ thể: at = T0+10h30 → mốc 10:00 của m0, chưa có m4/m5
        var r1030 = await LastEvaluationQueries.LastAsync(db, mids, T0.AddHours(10).AddMinutes(30), CancellationToken.None);
        Assert.Equal(4, r1030.Count);
        Assert.All(r1030, r => Assert.Equal(T0.AddHours(10), r.MeasuredAt));
        Assert.Empty(await LastEvaluationQueries.LastAsync(db, [], T0, CancellationToken.None));
    }

    [PostgresFact]
    public async Task KeHoachTruyVan_KhongWindowAgg_DungLimitTheoPhepDo()
    {
        var mids = await SeedAsync();
        await using var db = fx.CreateDb();
        await db.Database.ExecuteSqlRawAsync("ANALYZE alm.evaluation");
        var plan = await ExplainAsync(db, LastEvaluationQueries.LastQuery(db, mids, T0.AddHours(20)));
        Assert.False(plan.Contains("WindowAgg"), plan + "\n---\n" + LastEvaluationQueries.LastQuery(db, mids, T0.AddHours(20)).ToQueryString());
        Assert.Contains("Limit", plan);
        Assert.DoesNotContain("Seq Scan on evaluation", plan);

        // đối chứng: truy vấn cũ đúng là WindowAgg (ROW_NUMBER trên mọi phiên)
        var old = db.AlarmEvaluations.AsNoTracking().Where(e => mids.Contains(e.MeasurementId) && e.MeasuredAt <= T0.AddHours(20))
            .GroupBy(e => e.MeasurementId).Select(g => g.OrderByDescending(e => e.MeasuredAt).ThenByDescending(e => e.EvaluatedAt)
                .Select(e => new LastEvaluation(e.MeasurementId, e.MeasuredAt, e.Quality)).First());
        Assert.Contains("WindowAgg", await ExplainAsync(db, old));
    }

    private static async Task<string> ExplainAsync<T>(AitoDbContext db, IQueryable<T> q)
    {
        await db.Database.OpenConnectionAsync();
        await using var cmd = q.CreateDbCommand();
        // bảng nhỏ trong kiểm thử: tắt seq scan để thấy đường đi chỉ mục mà kế hoạch thật (bảng lớn) sẽ chọn
        await using (var s = db.Database.GetDbConnection().CreateCommand()) { s.CommandText = "SET enable_seqscan = off"; await s.ExecuteNonQueryAsync(); }
        cmd.CommandText = "EXPLAIN " + cmd.CommandText;
        var lines = new List<string>();
        await using var rd = await cmd.ExecuteReaderAsync();
        while (await rd.ReadAsync()) lines.Add(rd.GetString(0));
        return string.Join('\n', lines);
    }
}
