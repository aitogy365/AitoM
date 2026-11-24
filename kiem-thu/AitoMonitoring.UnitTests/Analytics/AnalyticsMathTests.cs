using AitoMonitoring.Domain.Analytics;

namespace AitoMonitoring.UnitTests.Analytics;

/// <summary>ANA-R01: đối chiếu 19 ca tham chiếu Python (04_KiemThu/test_analytics_reference.py) + ca bổ sung. Dữ liệu GIẢ LẬP.</summary>
public sealed class AnalyticsMathTests
{
    private static readonly DateTimeOffset T = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact] public void MedianMad() => Assert.Equal((2.0, 1.0), AnalyticsMath.MedMad([1, 2, 100]));
    [Fact] public void ThieuDuLieu() => Assert.Equal("INSUFFICIENT_DATA", Assert.Throws<AnalyticsException>(() => AnalyticsMath.MedMad([null, null])).Code);
    [Fact] public void Slope_DeuDan() => Assert.Equal(2, AnalyticsMath.TheilSen([(T, 0), (T.AddDays(1), 2), (T.AddDays(2), 4)]).SlopePerDay, 9);
    [Fact] public void Slope_KhongDeu() => Assert.Equal(2, AnalyticsMath.TheilSen([(T, 0), (T.AddDays(2), 4), (T.AddDays(5), 10)]).SlopePerDay, 9);
    [Fact] public void Slope_TrungThoiDiem() => Assert.Equal("TIMESTAMP_COLLISION_NEEDS_QA", Assert.Throws<AnalyticsException>(() => AnalyticsMath.TheilSen([(T, 0), (T, 200), (T.AddDays(1), 2)])).Code);
    [Fact] public void Slope_MotThoiDiem() => Assert.Throws<AnalyticsException>(() => AnalyticsMath.TheilSen([(T, 0), (T, 1)]));
    [Fact] public void Slope_KhongPhaiUtc() => Assert.Equal("TIME_NOT_UTC", Assert.Throws<AnalyticsException>(() =>
        AnalyticsMath.TheilSen([(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.FromHours(7)), 0), (new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.FromHours(7)), 1)])).Code);
    [Fact] public void Hampel_MadBang0() => Assert.Contains(Flags.ZeroDispersionReview, AnalyticsMath.Hampel([5, 5, 5, 5, 9]));
    [Fact] public void Hampel_KhongSuaDauVao() { double?[] x = [5, 5, 5, 5, 9]; AnalyticsMath.Hampel(x); Assert.Equal([5, 5, 5, 5, 9], x); }
    [Fact] public void Hampel_CuaSoChan() => Assert.Equal("WINDOW_ODD_REQUIRED", Assert.Throws<AnalyticsException>(() => AnalyticsMath.Hampel([1, 2, 3], 4)).Code);
    [Fact] public void Hampel_ToanThieu() => Assert.Equal([Flags.NotEvaluated, Flags.NotEvaluated, Flags.NotEvaluated], AnalyticsMath.Hampel([null, null, null]));
    [Fact] public void Hampel_PhatHienDiemLech() => Assert.Equal(Flags.OutlierCandidate, AnalyticsMath.Hampel([1, 2, 1.5, 2.2, 30, 1.8, 2.1], 5)[4]);
    [Fact] public void Gap_5Phut_KhongGia() => Assert.Empty(AnalyticsMath.DetectGaps(300, [T, T.AddMinutes(5), T.AddMinutes(10)], T, T.AddMinutes(10)));
    [Fact] public void Gap_ThieuMot() => Assert.Equal([T.AddMinutes(1)], AnalyticsMath.DetectGaps(60, [T, T.AddMinutes(2)], T, T.AddMinutes(2)));
    [Fact] public void Gap_DungSai() => Assert.Empty(AnalyticsMath.DetectGaps(60, [T.AddSeconds(4), T.AddMinutes(1).AddSeconds(3)], T, T.AddMinutes(1), null, 6));
    [Fact] public void Gap_TamDung() => Assert.Empty(AnalyticsMath.DetectGaps(60, [], T, T.AddMinutes(2), [(T, T.AddMinutes(3))]));
    [Fact] public void Gap_DuoiMin() => Assert.Equal("INTERVAL_BELOW_PLATFORM_MINIMUM", Assert.Throws<AnalyticsException>(() => AnalyticsMath.DetectGaps(30, [], T, T)).Code);
    [Fact] public void PhanLoai_CanKiemTra() => Assert.Equal(Classifications.CanXacMinh, AnalyticsMath.Classify(new(QaChecked: true)));
    [Fact] public void PhanLoai_LoiThietBi() => Assert.Equal(Classifications.LoiThietBi, AnalyticsMath.Classify(new(true, true, InstrumentFaultVerified: true)));
    [Fact] public void PhanLoai_UngXuThat() => Assert.Equal(Classifications.UngXuThatGiaiThichDuoc, AnalyticsMath.Classify(new(true, true, PhysicalResponseVerified: true, CauseDocumented: true)));

    // ---- bổ sung
    [Fact] // khoảng thiếu thực tế không sinh mẫu 0
    public void KhoangThieu()
    {
        var g = AnalyticsMath.GapIntervals([T, T.AddMinutes(1), T.AddMinutes(5), T.AddMinutes(6)], 60);
        Assert.Equal((T.AddMinutes(1), T.AddMinutes(5), 3), Assert.Single(g));
    }

    [Fact]
    public void MannKendall_TuTuongQuan_KhongBaoP()
    {
        var trend = Enumerable.Range(0, 30).Select(i => (double)i).ToList(); // xu thế tuyến tính → tự tương quan rất cao
        var r = AnalyticsMath.MannKendallTest(trend);
        Assert.Equal(Flags.NotEvaluated, r.Status);
        Assert.Null(r.PValue);
        Assert.Equal(Flags.NotEvaluated, AnalyticsMath.MannKendallTest([1, 2, 3]).Status);
    }

    [Fact]
    public void ThongKe_IQR_Loai7() // Excel PERCENTILE.INC
    {
        var s = AnalyticsMath.Stats([1, 2, 3, 4, 5, 6, 7, 8]);
        Assert.Equal((2.75, 6.25, 3.5, 4.5), (s.Q1, s.Q3, s.Iqr, s.Median));
    }

    [Fact]
    public void BuocNhay_VaKetSo()
    {
        var x = Enumerable.Range(0, 10).Select(i => 1.0 + (i % 2) * 0.01).Concat(Enumerable.Range(0, 10).Select(i => 5.0 + (i % 2) * 0.01)).ToList();
        var c = Assert.Single(AnalyticsMath.ChangeCandidates(x, 5, 3));
        Assert.Equal(10, c.Index);
        Assert.Equal((2, 4, 7.0), AnalyticsMath.StuckRuns([1, 2, 7, 7, 7, 7, 3], 4).Single());
        Assert.Empty(AnalyticsMath.StuckRuns([1, 2, 7, 7, 3], 4));
    }
}
