using AitoMonitoring.Domain.Temporal;

namespace AitoMonitoring.UnitTests.Temporal;

/// <summary>QĐ 25/11/2026 – giá trị tại mốc: một số đo gần mốc nhất mỗi mốc chu kỳ (giờ dự án), giữ đủ số đo gốc.</summary>
public class MarkSelectionTests
{
    private static readonly TimeZoneInfo Vn = TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");
    private static DateTime U(int h, int m, int s = 0) => new(2026, 11, 25, h, m, s, DateTimeKind.Utc);

    private sealed record S(string Id, DateTime At, DateTime Persisted);
    private static S X(string id, DateTime at, DateTime? persisted = null) => new(id, at, persisted ?? at.AddSeconds(1));

    private static MarkPlan<S> Plan(IReadOnlyCollection<S> fresh, IEnumerable<S> cand, int period, DateTime now, Func<DateTime, bool>? done = null) =>
        MarkSelection.Plan(fresh, cand, done ?? (_ => false), x => x.At, x => x.Persisted, x => x.Id, period, Vn, now);

    [Fact]
    public void Moc_TheoGioDiaPhuong_KhoangXetNuaChuKy()
    {
        // ngày (86400 s): mốc là nửa đêm giờ Việt Nam = 17:00 UTC hôm trước, không phải 00:00 UTC
        Assert.Equal(new DateTime(2026, 11, 24, 17, 0, 0, DateTimeKind.Utc), MarkSelection.MarkOf(U(3, 0), 86400, Vn));
        // 10 phút: 10:04:59 → mốc 10:00; 10:05:00 (đầu khoảng của mốc sau) → mốc 10:10
        Assert.Equal(U(10, 0), MarkSelection.MarkOf(U(10, 4, 59), 600, Vn));
        Assert.Equal(U(10, 10), MarkSelection.MarkOf(U(10, 5), 600, Vn));
        Assert.Equal((U(9, 55), U(10, 5)), MarkSelection.Window(U(10, 0), 600));
    }

    [Fact]
    public void GanMocNhat_BangNhauLaySoSomHon()
    {
        var best = MarkSelection.Nearest([X("a", U(9, 58)), X("b", U(10, 2)), X("c", U(10, 1, 30)), X("d", U(10, 8))], x => x.At, x => x.Id, 600, Vn);
        Assert.Equal("c", best[U(10, 0)].Id);
        Assert.Equal("d", best[U(10, 10)].Id);
        var tie = MarkSelection.Nearest([X("sau", U(10, 1)), X("truoc", U(9, 59))], x => x.At, x => x.Id, 600, Vn);
        Assert.Equal("truoc", tie[U(10, 0)].Id);
    }

    [Fact]
    public void SatMoc_ChotNgay_KhongSatThiCho()
    {
        // 10:00:20 lệch 20 s ≤ 5 % của 600 s (30 s) → chốt ngay dù khoảng xét chưa hết
        var near = X("n", U(10, 0, 20));
        var p1 = Plan([near], [], 600, U(10, 0, 30));
        Assert.Equal("n", Assert.Single(p1.Selected).Id);
        Assert.Null(p1.HoldFromPersisted);
        // 10:02 lệch 2 phút → chờ tới hết khoảng (10:05) + thời gian chờ (60 s)
        var far = X("f", U(10, 2));
        var p2 = Plan([far], [], 600, U(10, 5, 30));
        Assert.Empty(p2.Selected);
        Assert.Equal(far.Persisted, p2.HoldFromPersisted);
        Assert.Equal(1, p2.OpenMarks);
        Assert.Equal("f", Assert.Single(Plan([far], [], 600, U(10, 6)).Selected).Id);
    }

    [Fact]
    public void MocDaCo_KetQua_SoVeMuonKhongChonLai()
    {
        var late = X("late", U(10, 0, 5), U(11, 0));
        var p = Plan([late], [], 600, U(11, 0), done: m => m == U(10, 0));
        Assert.Empty(p.Selected);
        Assert.Null(p.HoldFromPersisted);
        Assert.Equal(U(11, 0), MarkSelection.NextWatermark([late], x => x.Persisted, p.HoldFromPersisted));
    }

    [Fact]
    public void UngVienCu_ThamGiaChon_MocDoGiuTruocSoChoDauTien()
    {
        // ứng viên đã lưu trước (10:00:10) gần hơn số mới (10:03) → chọn ứng viên; mốc 10:10 (10:12) còn chờ → mốc đọc dừng trước nó
        var old = X("old", U(10, 0, 10));
        var a = X("a", U(10, 3), U(10, 20));
        var b = X("b", U(10, 12), U(10, 13));
        var p = Plan([a, b], [old], 600, U(10, 13));
        Assert.Equal("old", Assert.Single(p.Selected).Id);
        Assert.Equal(b.Persisted, p.HoldFromPersisted);
        Assert.Null(MarkSelection.NextWatermark([a, b], x => x.Persisted, p.HoldFromPersisted)); // a lưu sau b → chưa tiến mốc đọc
    }

    [Fact]
    public void KhongCoSoDoTrongKhoang_MocTrong_KhongNoiSuy()
    {
        var best = MarkSelection.Nearest([X("a", U(10, 0)), X("b", U(10, 30))], x => x.At, x => x.Id, 600, Vn);
        Assert.Equal([U(10, 0), U(10, 30)], best.Keys.Order());
    }

    [Fact]
    public void DoiChuKy_ChonTheoChuKyMoi()
    {
        S[] xs = [X("a", U(10, 0)), X("b", U(10, 1)), X("c", U(10, 2))];
        Assert.Equal(3, MarkSelection.Nearest(xs, x => x.At, x => x.Id, 60, Vn).Count);   // 1 phút: mỗi số đo một mốc
        Assert.Equal("a", Assert.Single(MarkSelection.Nearest(xs, x => x.At, x => x.Id, 600, Vn)).Value.Id); // 10 phút: chỉ 10:00
    }
}
