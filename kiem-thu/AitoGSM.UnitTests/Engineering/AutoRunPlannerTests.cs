using AitoGSM.Infrastructure.Engineering;

namespace AitoGSM.UnitTests.Engineering;

/// <summary>
/// QM-09 (quy mô 1000 cảm biến): lượt AUTO chỉ xét công thức có số mới. MỘT truy vấn ClickHouse trả (dự án, phép đo) → persisted_at lớn nhất trong
/// (mốc dưới, đã lắng]; công thức được chạy khi số mới nhất của đầu vào &gt; watermark của nó. Công thức chưa có watermark / watermark cũ hơn mốc dưới
/// ("cũ") vẫn được xét riêng như trước – không bỏ sót số về muộn.
/// </summary>
public sealed class AutoRunPlannerTests
{
    private static readonly DateTimeOffset Settled = new(2026, 12, 21, 6, 0, 0, TimeSpan.Zero);
    private static readonly Guid Project = Guid.NewGuid();

    private static List<AutoCandidate> Formulas(int n) =>
        [.. Enumerable.Range(0, n).Select(_ => new AutoCandidate(Guid.NewGuid(), Project, Guid.NewGuid()))];

    [Fact]
    public void NghinCongThuc_ChiBaCoSoMoi_ChiChayBa()
    {
        var fs = Formulas(1000);
        var wm = Settled.AddMinutes(-5);
        var marks = fs.ToDictionary(f => f.FormulaId, _ => wm);
        var hot = new[] { fs[7], fs[500], fs[999] };
        var fresh = hot.ToDictionary(f => (f.ProjectId, f.InputMeasurementId), _ => Settled.AddSeconds(-30).UtcDateTime);

        var lower = AutoRunPlanner.LowerBound(fs.Select(f => (DateTimeOffset?)marks[f.FormulaId]), Settled, EngineeringService.AutoLookback);
        Assert.Equal(wm, lower);                                   // mọi watermark trong cửa sổ → mốc dưới = watermark nhỏ nhất (quét ít nhất)
        var plan = AutoRunPlanner.Plan(fs, marks, fresh, lower);

        Assert.Equal(hot.Select(f => f.FormulaId), plan.Run);     // đúng 3, giữ thứ tự
        Assert.Empty(plan.Stale);
    }

    [Fact]
    public void SoMoiNhatBangWatermark_DaXuLy_KhongChay()
    {
        var fs = Formulas(2);
        var wm = Settled.AddMinutes(-1);
        var marks = fs.ToDictionary(f => f.FormulaId, _ => wm);
        var fresh = new Dictionary<(Guid, Guid), DateTime> { [(Project, fs[0].InputMeasurementId)] = wm.UtcDateTime };
        Assert.Empty(AutoRunPlanner.Plan(fs, marks, fresh, wm).Run);
    }

    [Fact]
    public void ChuaCoWatermark_HoacWatermarkCu_XetRieng()
    {
        var fs = Formulas(3);
        var marks = new Dictionary<Guid, DateTimeOffset>
        {
            [fs[1].FormulaId] = Settled.AddDays(-30),               // cảm biến lâu không gửi – watermark cũ hơn mốc dưới
            [fs[2].FormulaId] = Settled.AddMinutes(-2),
        };
        var lower = AutoRunPlanner.LowerBound([null, marks[fs[1].FormulaId], marks[fs[2].FormulaId]], Settled, EngineeringService.AutoLookback);
        Assert.Equal(Settled - EngineeringService.AutoLookback, lower);   // không quét ngược 30 ngày mỗi lượt
        var plan = AutoRunPlanner.Plan(fs, marks, new Dictionary<(Guid, Guid), DateTime>(), lower);
        Assert.Equal([fs[0].FormulaId, fs[1].FormulaId], plan.Run);
        Assert.True(plan.Stale.SetEquals([fs[0].FormulaId, fs[1].FormulaId]));
    }

    [Fact]
    public void CungMaPhepDo_KhacDuAn_KhongNhamLan()
    {
        var other = Guid.NewGuid();
        var f = new AutoCandidate(Guid.NewGuid(), Project, Guid.NewGuid());
        var marks = new Dictionary<Guid, DateTimeOffset> { [f.FormulaId] = Settled.AddMinutes(-5) };
        var fresh = new Dictionary<(Guid, Guid), DateTime> { [(other, f.InputMeasurementId)] = Settled.UtcDateTime };
        Assert.Empty(AutoRunPlanner.Plan([f], marks, fresh, Settled.AddMinutes(-5)).Run);
    }

    [Fact]
    public void CongThucDangChoDauVaoDiKem_VanDuocXetLai()
    {
        // GL-SP: lượt trước giữ watermark NGAY TRƯỚC số đo đang chờ nhiệt độ → số đó vẫn "mới" so với watermark → lượt sau xét lại (hết hạn chờ thì tính)
        var f = Formulas(1)[0];
        var waitingPersisted = Settled.AddMinutes(-3).UtcDateTime;
        var marks = new Dictionary<Guid, DateTimeOffset> { [f.FormulaId] = new DateTimeOffset(waitingPersisted.AddMilliseconds(-1), TimeSpan.Zero) };
        var fresh = new Dictionary<(Guid, Guid), DateTime> { [(Project, f.InputMeasurementId)] = waitingPersisted };
        var lower = AutoRunPlanner.LowerBound([marks[f.FormulaId]], Settled, EngineeringService.AutoLookback);
        Assert.Equal([f.FormulaId], AutoRunPlanner.Plan([f], marks, fresh, lower).Run);
    }

    [Fact]
    public void MocDuoi_KhongVuotDaLang()
    {
        var future = Settled.AddMinutes(1);   // lệch đồng hồ: watermark > đã lắng
        Assert.True(AutoRunPlanner.LowerBound([future], Settled, EngineeringService.AutoLookback) <= Settled);
    }
}
