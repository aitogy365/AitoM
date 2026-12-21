using System.Net;
using AitoGSM.Infrastructure.TimeSeries;

namespace AitoGSM.UnitTests.Engineering;

/// <summary>
/// QM-16 (quy mô 1000 cảm biến): trang Dữ liệu mở / tự tải lại → RawCountsAsync đếm TOÀN BỘ lịch sử raw_reading của dự án trên ClickHouse
/// (tăng theo thời gian: ~100 triệu dòng/năm ở 1000 cảm biến). Nay: bộ đệm ngắn 60 s theo (CSDL, dự án) – nhiều người/nhiều tab mở cùng lúc chỉ đếm
/// một lần; con số giữ đúng ý nghĩa «tổng số mẫu đã lưu» (chỉ trễ tối đa 60 s). Bản có khoảng thời gian (Tổng quan 24 giờ) đọc theo phân vùng tháng, không đệm.
/// ClickHouse giả bằng HttpMessageHandler đếm số lần gọi. Dữ liệu HƯ CẤU.
/// </summary>
public sealed class RawCountsCacheTests
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeClickHouse(Func<int, string> reply) : HttpMessageHandler
    {
        public int Calls;
        public List<(string Sql, string Query)> Requests = [];
        public bool Fail;
        public TimeSpan Delay;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            if (Delay > TimeSpan.Zero) await Task.Delay(Delay, ct);
            Requests.Add((await request.Content!.ReadAsStringAsync(ct), Uri.UnescapeDataString(request.RequestUri!.Query)));
            if (Fail) return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("Code: 999. hư cấu") };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(reply(Calls)) };
        }
    }

    private static readonly Guid M1 = Guid.Parse("01a29765-0000-7000-8000-000000000001");
    private static string Row(Guid m, long n) => $"{{\"mid\":\"{m}\",\"n\":{n},\"last\":\"2026-12-21T01:02:03.000Z\"}}\n";

    private static (EngineeringQueries Q, FakeClickHouse H, Clock C) Make(string db, Func<int, string>? reply = null)
    {
        var h = new FakeClickHouse(reply ?? (n => Row(M1, 100 * n)));
        var c = new Clock(new DateTimeOffset(2026, 12, 21, 8, 0, 0, TimeSpan.Zero));
        var ch = new ClickHouseClient(new HttpClient(h), new ClickHouseOptions { Url = "http://ch.hu-cau.test:8123", Database = db });
        return (new EngineeringQueries(ch, c), h, c);
    }

    private static string Db() => $"qm16_{Guid.NewGuid():N}"[..20];

    [Fact]
    public async Task HaiLanMoTrong60Giay_ChiDemMotLan_GiongKetQua()
    {
        var (q, h, c) = Make(Db());
        var p = Guid.NewGuid();
        var a = await q.RawCountsAsync(p, CancellationToken.None);
        c.Now = c.Now.AddSeconds(59);
        var b = await q.RawCountsAsync(p, CancellationToken.None);
        Assert.Equal(1, h.Calls);
        Assert.Equal(a, b);
        Assert.Equal(100, Assert.Single(b).Count);
    }

    [Fact]
    public async Task Qua60Giay_DemLai_SoMoi()
    {
        var (q, h, c) = Make(Db());
        var p = Guid.NewGuid();
        await q.RawCountsAsync(p, CancellationToken.None);
        c.Now = c.Now.AddSeconds(61);
        var b = await q.RawCountsAsync(p, CancellationToken.None);
        Assert.Equal(2, h.Calls);
        Assert.Equal(200, Assert.Single(b).Count);
    }

    [Fact]
    public async Task DuAnKhac_HoacCsdlKhac_KhongDungChungBoDem()
    {
        var db = Db();
        var (q, h, _) = Make(db);
        await q.RawCountsAsync(Guid.NewGuid(), CancellationToken.None);
        await q.RawCountsAsync(Guid.NewGuid(), CancellationToken.None);
        Assert.Equal(2, h.Calls);
        // cùng dự án, khác CSDL ClickHouse (môi trường khác) → đếm riêng
        var p = Guid.NewGuid();
        var (q1, h1, _) = Make(Db());
        var (q2, h2, _) = Make(Db());
        await q1.RawCountsAsync(p, CancellationToken.None);
        await q2.RawCountsAsync(p, CancellationToken.None);
        Assert.Equal(1, h1.Calls);
        Assert.Equal(1, h2.Calls);
    }

    [Fact]
    public async Task GhiThemRawCuaDuAn_XoaBoDem_DemLaiNgay()
    {
        var db = Db();
        var (q, h, _) = Make(db);
        var p = Guid.NewGuid();
        var other = Guid.NewGuid();
        await q.RawCountsAsync(p, CancellationToken.None);
        await q.RawCountsAsync(other, CancellationToken.None);
        EngineeringQueries.ForgetRawCounts(db, [p, p]); // RawPersistenceService gọi sau khi chèn lô vào raw_reading (cùng tiến trình)
        var b = await q.RawCountsAsync(p, CancellationToken.None);
        await q.RawCountsAsync(other, CancellationToken.None);
        Assert.Equal(3, h.Calls); // p đếm lại; dự án khác vẫn dùng bộ đệm
        Assert.Equal(300, Assert.Single(b).Count);
    }

    [Fact]
    public async Task ClickHouseLoi_KhongDemLoiVaoBoDem_LanSauHoiLai()
    {
        var (q, h, _) = Make(Db());
        var p = Guid.NewGuid();
        h.Fail = true;
        await Assert.ThrowsAsync<ClickHouseException>(() => q.RawCountsAsync(p, CancellationToken.None)); // trang Dữ liệu còn rơi về PostgreSQL
        h.Fail = false;
        var b = await q.RawCountsAsync(p, CancellationToken.None);
        Assert.Equal(2, h.Calls);
        Assert.Single(b);
    }

    [Fact]
    public async Task NhieuYeuCauDongThoi_ChiMotTruyVan()
    {
        var (q, h, _) = Make(Db());
        h.Delay = TimeSpan.FromMilliseconds(100);
        var p = Guid.NewGuid();
        var tasks = Enumerable.Range(0, 8).Select(_ => q.RawCountsAsync(p, CancellationToken.None)).ToList();
        var all = await Task.WhenAll(tasks);
        Assert.Equal(1, h.Calls);
        Assert.All(all, r => Assert.Equal(100, Assert.Single(r).Count));
    }

    [Fact]
    public async Task TheoKhoangThoiGian_CoGioiHanMeasuredAt_KhongDem()
    {
        var (q, h, _) = Make(Db());
        var p = Guid.NewGuid();
        var from = new DateTimeOffset(2026, 12, 20, 8, 0, 0, TimeSpan.Zero);
        var to = from.AddHours(24);
        await q.RawCountsAsync(p, from, to, CancellationToken.None);
        await q.RawCountsAsync(p, from, to, CancellationToken.None);
        Assert.Equal(2, h.Calls); // khoảng trượt theo giờ hiện tại – không đệm
        var (sql, qs) = h.Requests[0];
        Assert.Contains("measured_at >= {a:DateTime64(3, 'UTC')}", sql);
        Assert.Contains("measured_at < {b:DateTime64(3, 'UTC')}", sql);
        Assert.Contains("project_id = {p:UUID}", sql);
        Assert.Contains("param_a=2026-12-20 08:00:00.000", qs);
        Assert.Contains("param_b=2026-12-21 08:00:00.000", qs);
    }
}
