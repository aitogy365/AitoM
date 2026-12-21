using AitoGSM.Infrastructure.TimeSeries;

namespace AitoGSM.UnitTests.Ingestion;

/// <summary>
/// QM-08 (21/12/2026, quy mô 1000 cảm biến): worker outbox gom nhiều lô vào MỘT lệnh INSERT ClickHouse (≤ 50 000 dòng) thay cho một INSERT mỗi lô
/// (gửi bù hàng chục nghìn lô → «Too many parts»). Mã chống trùng chèn phải tất định theo TẬP lô (gửi lại đúng nhóm → ClickHouse bỏ qua),
/// lô đơn giữ đúng mã cũ «batch:{id}» (tương thích các lần thử lại đang dở khi triển khai).
/// </summary>
public sealed class OutboxBatchingTests
{
    private static Guid G(int n) => new($"00000000-0000-0000-0000-{n:D12}");

    [Fact]
    public void Gom_TheoGioiHanDong_GiuThuTu()
    {
        var items = new List<(Guid, int)> { (G(1), 20_000), (G(2), 20_000), (G(3), 20_000), (G(4), 5), (G(5), 0) };
        var groups = OutboxBatching.Chunk(items, 50_000);
        Assert.Equal([[G(1), G(2)], [G(3), G(4), G(5)]], groups);
    }

    [Fact]
    public void LoQuaLon_DiRieng()
    {
        var items = new List<(Guid, int)> { (G(1), 10), (G(2), 80_000), (G(3), 10) };
        Assert.Equal([[G(1)], [G(2)], [G(3)]], OutboxBatching.Chunk(items, 50_000));
    }

    [Fact]
    public void GioiHanSoLoMoiNhom()
    {
        var items = Enumerable.Range(1, 1200).Select(i => (G(i), 1)).ToList();
        var groups = OutboxBatching.Chunk(items, 50_000, maxBatches: 500);
        Assert.Equal([500, 500, 200], groups.Select(g => g.Count));
        Assert.Equal(items.Select(x => x.Item1), groups.SelectMany(g => g));
    }

    [Fact]
    public void MaChongTrung_TatDinh_KhongPhuThuocThuTu()
    {
        var a = OutboxBatching.Token([G(3), G(1), G(2)]);
        var b = OutboxBatching.Token([G(1), G(2), G(3)]);
        Assert.Equal(a, b);
        Assert.StartsWith("batches:", a);
        Assert.NotEqual(a, OutboxBatching.Token([G(1), G(2)])); // tập khác → mã khác (không bị ClickHouse bỏ qua nhầm)
        Assert.Equal($"batch:{G(7)}", OutboxBatching.Token([G(7)])); // lô đơn: đúng mã cũ
    }

    [Fact]
    public void DoiSoat_TangDan_VaQuetDuDinhKy()
    {
        var t0 = new DateTimeOffset(2026, 12, 21, 0, 0, 0, TimeSpan.Zero);
        Assert.Equal((TimeSpan.FromHours(24), true), OutboxBatching.ReconcileWindow(t0, null, null)); // lần đầu sau khởi động: quét đủ 24 giờ
        var w = OutboxBatching.ReconcileWindow(t0.AddMinutes(10), t0, t0);
        Assert.Equal((TimeSpan.FromMinutes(25), false), w); // 10 phút từ lần trước + 15 phút chồng lấn
        Assert.Equal((TimeSpan.FromHours(24), true), OutboxBatching.ReconcileWindow(t0.AddHours(6), t0.AddHours(5.9), t0)); // ≥ 6 giờ → quét đủ
        Assert.Equal((TimeSpan.FromHours(24), false), OutboxBatching.ReconcileWindow(t0.AddHours(5), t0.AddHours(-30), t0)); // không vượt 24 giờ
    }
}
