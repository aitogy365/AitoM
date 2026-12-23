using System.Diagnostics;
using AitoGSM.Domain.Tools;

namespace AitoGSM.UnitTests.Tools;

/// <summary>
/// TR-07 (chủ dự án 23/12/2026 «chỉ khách hàng có tài khoản mới được tính toán lâu, còn khách vãng lai chỉ được 2 phút»): ngân sách thời gian mỗi lần tính.
/// Có hạn → hết hạn thì DỪNG phép tính (vòng lặp kiểm tra ToolBudget.Check) và báo ToolTimeoutException; không hạn (khách có tài khoản) → chạy tới khi xong.
/// </summary>
public sealed class ToolBudgetTests
{
    private static int Loop(TimeSpan dur, Action? onTick = null)
    {
        var sw = Stopwatch.StartNew(); var n = 0;
        while (sw.Elapsed < dur) { ToolBudget.Check(); n++; onTick?.Invoke(); Thread.SpinWait(1000); }
        return n;
    }

    [Fact]
    public async Task CoHan_DungPhepTinhVaBaoHetGio()
    {
        var stopped = false;
        var sw = Stopwatch.StartNew();
        var e = await Assert.ThrowsAsync<ToolTimeoutException>(() => ToolBudget.RunAsync(() =>
        {
            try { return Loop(TimeSpan.FromSeconds(30)); }
            catch (OperationCanceledException) { stopped = true; throw; }
        }, TimeSpan.FromMilliseconds(200)));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), $"{sw.Elapsed}");
        Assert.Equal(TimeSpan.FromMilliseconds(200), e.Limit);
        Assert.True(stopped); // phép tính thật sự dừng, không chạy ngầm tiếp
    }

    [Fact]
    public async Task KhongHan_ChayDenKhiXong()
    {
        var n = await ToolBudget.RunAsync(() => Loop(TimeSpan.FromMilliseconds(600)), null);
        Assert.True(n > 0);
    }

    [Fact]
    public async Task PhepTinhKhongKiemTra_VanTraLoiDungHan()
    {
        // vòng lặp không gọi Check (mã cũ) → vẫn trả lời đúng hạn (phép tính chạy nốt ở nền)
        var sw = Stopwatch.StartNew();
        await Assert.ThrowsAsync<ToolTimeoutException>(() => ToolBudget.RunAsync(() => { Thread.Sleep(3000); return 1; }, TimeSpan.FromMilliseconds(200)));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(2), $"{sw.Elapsed}");
    }

    [Fact]
    public async Task LoiCuaPhepTinh_GiuNguyen()
    {
        await Assert.ThrowsAsync<ToolException>(() => ToolBudget.RunAsync<int>(() => throw new ToolException("sai số liệu"), TimeSpan.FromSeconds(5)));
        Assert.False(ToolBudget.Token.CanBeCanceled); // ngoài phép tính: không có hạn
    }
}
