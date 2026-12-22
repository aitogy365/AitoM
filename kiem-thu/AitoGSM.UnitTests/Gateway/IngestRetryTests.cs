using AitoGSM.Infrastructure.Gateway;

namespace AitoGSM.UnitTests.Gateway;

/// <summary>
/// RS-12 (rà soát 22/12/2026, quy tắc C1): USR-M100 do MÁY CHỦ tự hỏi – không có hàng đợi / gửi lại như MQTT QoS 1. Trước: kho tạm (PostgreSQL) lỗi đúng lúc
/// ghi → chỉ ghi log cảnh báo, số đo vừa đọc từ ADL mất khỏi chuỗi số liệu; ngoại lệ CSDL còn làm hỏng cả Task.WhenAll của cổng (các logger khác cũng mất).
/// Nay: thử lại có giãn cách khi kho tạm lỗi; lỗi khác không thử lại (lớp gọi ghi log, logger sau vẫn chạy).
/// </summary>
public sealed class IngestRetryTests
{
    private static readonly InvalidOperationException Transient = new("kho tạm lỗi");

    [Fact]
    public async Task KhoTamLoi_ThuLai_GhiDuoc()
    {
        var attempts = 0; var waits = new List<TimeSpan>();
        var ok = await IngestRetry.RunAsync(_ =>
        {
            attempts++;
            if (attempts == 1) return Task.FromResult(false);  // ProcessTelemetry trả Unavailable
            if (attempts == 2) throw Transient;                // ngoại lệ CSDL tạm thời
            return Task.FromResult(true);
        }, (d, _) => { waits.Add(d); return Task.CompletedTask; }, ex => ex == Transient, CancellationToken.None);
        Assert.True(ok);
        Assert.Equal(3, attempts);
        Assert.Equal(IngestRetry.Delays.Take(2), waits);
    }

    [Fact]
    public async Task KhoTamLoiMai_HetLuot_TraFalse()
    {
        var attempts = 0;
        var ok = await IngestRetry.RunAsync(_ => { attempts++; return Task.FromResult(false); }, (_, _) => Task.CompletedTask, _ => true, CancellationToken.None);
        Assert.False(ok);
        Assert.Equal(IngestRetry.Delays.Length + 1, attempts);
        Assert.True(IngestRetry.Delays.Aggregate(TimeSpan.Zero, (a, b) => a + b) < TimeSpan.FromMinutes(5)); // xong trước mốc chu kỳ ACE kế tiếp (≥ 5 phút)
    }

    [Fact]
    public async Task LoiKhac_KhongThuLai()
    {
        var attempts = 0;
        await Assert.ThrowsAsync<FormatException>(() => IngestRetry.RunAsync(_ => { attempts++; throw new FormatException(); }, (_, _) => Task.CompletedTask, _ => false, CancellationToken.None));
        Assert.Equal(1, attempts);
    }
}
