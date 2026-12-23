using AitoGSM.Infrastructure.Analytics;

namespace AitoGSM.UnitTests.Analytics;

/// <summary>
/// TR-01 (rà soát trần dữ liệu 23/12/2026): chuỗi phân tích từng lấy 20 000 điểm SỚM NHẤT (ORDER BY measured_at … LIMIT) – An toàn đập (cửa sổ 12 năm)
/// và Dự báo mất phần số liệu mới nhất, trạng thái báo nhầm «STALE». Không giới hạn → không có LIMIT; có giới hạn → giữ phần MỚI NHẤT.
/// </summary>
public sealed class SeriesSqlTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void KhongGioiHan_KhongCoLimitTong(bool eng)
    {
        var sql = AnalyticsService.SeriesSql(eng, "aito", null);
        Assert.DoesNotMatch(@"LIMIT \d+(?! BY)", sql);   // chỉ còn LIMIT 1 BY (khử trùng), không có LIMIT số dòng
        Assert.EndsWith("FORMAT JSONEachRow", sql.Trim());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CoGioiHan_GiuPhanMoiNhat(bool eng)
    {
        var sql = AnalyticsService.SeriesSql(eng, "aito", 1000);
        Assert.Contains("ORDER BY measured_at DESC", sql);  // chọn n+1 điểm mới nhất
        Assert.Contains("LIMIT 1001", sql);
        Assert.Matches(@"\)\s*ORDER BY measured_at, k\s+FORMAT JSONEachRow\s*$", sql.Trim()); // rồi xếp lại tăng dần theo thời gian
    }
}
