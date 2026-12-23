using AitoGSM.Infrastructure.BaoCao;
using AitoGSM.Domain.Reporting;

namespace AitoGSM.UnitTests.Reporting;

/// <summary>
/// TR-06 (chủ dự án 23/12/2026 «người dùng tự tạo số dòng in, cách in của họ»): mục «Số liệu chi tiết» của báo cáo không còn cố định 1 000 dòng ĐẦU KỲ –
/// người lập chọn số dòng mỗi cảm biến và cách chọn: đầu kỳ, cuối kỳ, trải đều cả kỳ, trung bình ngày, tất cả.
/// </summary>
public sealed class ReportDetailOptionsTests
{
    [Fact]
    public void MacDinh_GiuNhuCu_DauKy1000()
    {
        Assert.Equal((ReportDetail.First, 1000), ReportDetail.Normalize(null, null));
        Assert.Equal((ReportDetail.Last, 50), ReportDetail.Normalize("cuoi_ky", 50));
        Assert.Equal((ReportDetail.All, 0), ReportDetail.Normalize(ReportDetail.All, 7));     // tất cả: bỏ qua số dòng
    }

    [Theory]
    [InlineData("LA", 10)]
    [InlineData(ReportDetail.First, 0)]
    [InlineData(ReportDetail.Even, -5)]
    public void ThamSoSai_BaoLoi(string mode, int rows) => Assert.Throws<PeriodException>(() => ReportDetail.Normalize(mode, rows));

    [Fact]
    public void SoDongLon_KhongBiChan() => Assert.Equal((ReportDetail.First, 5_000_000), ReportDetail.Normalize(ReportDetail.First, 5_000_000));

    [Fact]
    public void CauTruyVan_TheoCachIn()
    {
        const string b = "SELECT 1";
        Assert.Contains("ORDER BY mid, t LIMIT 10 BY mid", ReportDetail.Sql(ReportDetail.First, 10, b));
        Assert.Contains("ORDER BY mid, t DESC LIMIT 10 BY mid", ReportDetail.Sql(ReportDetail.Last, 10, b));
        Assert.Contains("row_number() OVER (PARTITION BY mid ORDER BY measured_at)", ReportDetail.Sql(ReportDetail.Even, 10, b));
        Assert.Contains("toStartOfDay(measured_at, {tz:String})", ReportDetail.Sql(ReportDetail.DailyAvg, 10, b));
        Assert.DoesNotMatch(@"LIMIT \d+ BY", ReportDetail.Sql(ReportDetail.All, 0, b));
    }

    [Fact]
    public void GhiChu_NoiRoCachIn()
    {
        Assert.Contains("200", ReportDetail.Note(ReportDetail.Even, 200, (vi, _) => vi));
        Assert.Contains("trải đều", ReportDetail.Note(ReportDetail.Even, 200, (vi, _) => vi));
        Assert.Contains("Toàn bộ", ReportDetail.Note(ReportDetail.All, 0, (vi, _) => vi));
    }
}
