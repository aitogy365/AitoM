using AitoGSM.Domain.Alarms;
using AitoGSM.Domain.Map;

namespace AitoGSM.UnitTests.Map;

/// <summary>GD-v3 2.2 (Bản đồ – ngăn chi tiết điểm): chọn phép đo chính, vạch thang ngưỡng, rút gọn chuỗi 7 ngày.</summary>
public sealed class PointCardTests
{
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid();

    [Fact]
    public void PhepDoChinh_UuTienHoSoMoCapCaoNhat()
    {
        var list = new[]
        {
            new CardCandidate(A, "PZ-B3", null, true, true),
            new CardCandidate(B, "PZ-B3-T", 1, true, false),
            new CardCandidate(C, "PZ-B3-F", 3, true, false),
        };
        Assert.Equal(C, PointCard.PickMain(list, "PZ-B3")!.MeasurementId);
    }

    [Fact]
    public void PhepDoChinh_KhongHoSo_CoNguong_RoiMaTrungMaDiem_RoiDauRaCongThuc()
    {
        Assert.Equal(B, PointCard.PickMain([new(A, "PZ-B3", null, false, true), new(B, "X", null, true, false)], "PZ-B3")!.MeasurementId);
        Assert.Equal(A, PointCard.PickMain([new(A, "PZ-B3", null, false, false), new(B, "X", null, false, true)], "PZ-B3")!.MeasurementId);
        Assert.Equal(B, PointCard.PickMain([new(A, "A1", null, false, false), new(B, "B1", null, false, true)], "PZ")!.MeasurementId);
        Assert.Null(PointCard.PickMain([], "PZ"));
    }

    [Fact]
    public void VachThang_ChiNguongTuyetDoi_SapTheoGiaTri()
    {
        var levels = new[]
        {
            new ThresholdLevel("RED", 3, "Đỏ", ThresholdKinds.Absolute, [new(">", 340)]),
            new ThresholdLevel("YELLOW", 1, "Vàng", ThresholdKinds.Absolute, [new(">", 260)]),
            new ThresholdLevel("ORANGE", 2, "Cam", ThresholdKinds.Absolute, [new(">=", 300)]),
            new ThresholdLevel("RATE", 4, "Tốc độ", ThresholdKinds.Rate, [new(">", 5)]),
        };
        var m = PointCard.Marks(levels);
        Assert.Equal(["YELLOW", "ORANGE", "RED"], m.Select(x => x.Code));
        Assert.Equal([260d, 300d, 340d], m.Select(x => x.Limit));
        Assert.Equal(">=", m[1].Comparator);
    }

    [Fact]
    public void VachThang_NguongHaiPhia_HaiVach()
    {
        var m = PointCard.Marks([new ThresholdLevel("RED", 3, "Đỏ", ThresholdKinds.Absolute, [new("<", -20), new(">", 20)])]);
        Assert.Equal([-20d, 20d], m.Select(x => x.Limit));
    }

    [Fact]
    public void RutGon_GiuDinhVaDay_KhongVuotGioiHan()
    {
        var t0 = new DateTimeOffset(2026, 12, 9, 0, 0, 0, TimeSpan.Zero);
        var pts = Enumerable.Range(0, 2016).Select(i => new CardSample(t0.AddMinutes(5 * i), 350 + Math.Sin(i / 50.0))).ToList();
        pts[1000] = pts[1000] with { V = 999 }; // gai
        pts[1500] = pts[1500] with { V = -5 };  // đáy
        var r = PointCard.Downsample(pts, 240);
        Assert.True(r.Count <= 240);
        Assert.Contains(r, p => p.V == 999);
        Assert.Contains(r, p => p.V == -5);
        Assert.True(r.Zip(r.Skip(1)).All(x => x.First.T <= x.Second.T)); // theo thời gian
    }

    [Fact]
    public void RutGon_ItDiem_GiuNguyen_BoGiaTriKhongHuuHan()
    {
        var t0 = DateTimeOffset.UnixEpoch;
        var r = PointCard.Downsample([new(t0, 1), new(t0.AddHours(1), double.NaN), new(t0.AddHours(2), 3)], 240);
        Assert.Equal([1d, 3d], r.Select(p => p.V));
    }
}
