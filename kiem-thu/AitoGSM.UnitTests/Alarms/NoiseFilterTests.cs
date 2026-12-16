using AitoGSM.Domain.Alarms;

namespace AitoGSM.UnitTests.Alarms;

/// <summary>
/// TT1 (R04, 16/12/2026) – bộ lọc nhiễu của bộ xét ngưỡng. Bộ dữ liệu chuẩn (R04 TT1 mục 3): nhiễu trắng sát ngưỡng, bước nhảy, trôi chậm.
/// Tiêu chí: nhiễu trắng sát ngưỡng kích hoạt KHÔNG quá 1 lần; vượt ngưỡng thật kích hoạt trong vòng N chu kỳ.
/// Kỳ vọng số lần kích hoạt ghi rõ trong từng ca.
/// </summary>
public sealed class NoiseFilterTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    private static AlarmInput At(int i, double v, double stepMin = 60) =>
        new($"r{i}", 1, T0.AddMinutes(i * stepMin), T0.AddMinutes(i * stepMin), v, "kPa", "VALID", true, null, null);

    /// <summary>Chạy chuỗi số đo qua Evaluate + Step; trả số lần MỞ (0 → ≥1) và chỉ số mẫu mở lần đầu.</summary>
    private static (int opens, int firstOpen) Run(IReadOnlyList<double> values, IReadOnlyList<ThresholdLevel> levels, double stepMin = 60)
    {
        var s = new EpisodeState(); var opens = 0; var first = -1; AlarmInput? prev = null;
        for (var i = 0; i < values.Count; i++)
        {
            var x = At(i, values[i], stepMin);
            var v = ThresholdEngine.Evaluate(x, "kPa", levels, previous: prev, history: s.Samples); // như AlarmService: số đo trước + bộ đệm cửa sổ
            prev = x;
            var t = EpisodeTracker.Step(s, v, levels, x.MeasuredAt);
            EpisodeTracker.Remember(s, x, levels);
            if (t is { FromRank: 0, ToRank: > 0 }) { opens++; if (first < 0) first = i; }
        }
        return (opens, first);
    }

    /// <summary>Nhiễu trắng giả ngẫu nhiên tất định (seed cố định) quanh tâm, biên độ ±a.</summary>
    private static List<double> Noise(int n, double center, double a, int seed = 7)
    {
        var rnd = new Random(seed);
        return [.. Enumerable.Range(0, n).Select(_ => center + (rnd.NextDouble() * 2 - 1) * a)];
    }

    private static ThresholdLevel Yellow(int n = 1, int? m = null, double? clear = null, int? minMin = null) =>
        new("YELLOW", 1, "Vàng", ThresholdKinds.Absolute, [new(">", 340)], n, false, clear is { } c ? new("<", c) : null, 1, null, m, minMin);

    [Fact]
    public void NhieuTrangSatNguong_KhongLoc_BatTatNhieuLan_LamBangChungChoBaiToan()
    {
        // Ca đối chứng: không dải trễ, 1 lần đo → nhiễu ±1 kPa quanh 340 làm cảnh báo mở lại rất nhiều lần (đúng lỗi B2/A2 ở DT-2)
        var (opens, _) = Run(Noise(500, 340, 1), [Yellow()]);
        Assert.True(opens > 20, $"đối chứng phải bật tắt nhiều lần, thực tế {opens}");
    }

    [Fact]
    public void NhieuTrangSatNguong_CoDaiTre_VaNTrongM_KichHoatKhongQua1Lan()
    {
        // Kỳ vọng: ≤ 1 lần. Dải trễ 5 kPa (hồi phục < 335) + 4 trong 6 mẫu.
        var (opens, _) = Run(Noise(500, 340, 1), [Yellow(n: 4, m: 6, clear: 335)]);
        Assert.True(opens <= 1, $"nhiễu sát ngưỡng kích hoạt {opens} lần");
    }

    [Fact]
    public void BuocNhay_KichHoatTrongVongNChuKy()
    {
        // 20 mẫu 330 rồi nhảy lên 360: N = 4 trong M = 6 → mở đúng ở mẫu thứ 4 sau bước nhảy (chỉ số 23). Kỳ vọng: đúng 1 lần.
        var values = Enumerable.Repeat(330.0, 20).Concat(Enumerable.Repeat(360.0, 20)).ToList();
        var (opens, first) = Run(values, [Yellow(n: 4, m: 6, clear: 335)]);
        Assert.Equal(1, opens);
        Assert.Equal(23, first);
    }

    [Fact]
    public void NTrongM_ChiuDuocMotMauLotXuong()
    {
        // 360, 360, 338 (lọt xuống do nhiễu), 360… → "4 trong 6" mở ở mẫu thứ 5 (chỉ số 4); "4 liên tiếp" phải chờ thêm 4 mẫu sau lần lọt (chỉ số 6)
        var values = new List<double> { 360, 360, 338, 360, 360, 360, 360, 360 };
        Assert.Equal(4, Run(values, [Yellow(n: 4, m: 6, clear: 335)]).firstOpen);
        Assert.Equal(6, Run(values, [Yellow(n: 4, clear: 335)]).firstOpen);
    }

    [Fact]
    public void ThoiGianToiThieu_ChuaDuThoiGianThiChuaMo()
    {
        // Đo 10 phút/lần, cần vượt liên tục ≥ 30 phút: mẫu 0 vượt lúc 00:00 → mở ở mẫu 00:30 (chỉ số 3)
        var values = Enumerable.Repeat(360.0, 10).ToList();
        Assert.Equal(3, Run(values, [Yellow(n: 1, clear: 335, minMin: 30)], stepMin: 10).firstOpen);
    }

    private static ThresholdLevel RateLevel(double? windowH, int minSamples = 3) =>
        new("RATE", 1, "Tốc độ", ThresholdKinds.Rate, [new(">", 0.5)], 1, false, null, 1, null, null, null, windowH, minSamples);

    [Fact]
    public void Rate_HaiDiem_NhayTheoNhieu_HoiQuyCuaSo_KhongNhay()
    {
        // Trôi chậm 0,1 kPa/giờ + nhiễu ±1 kPa, đo mỗi giờ. Ngưỡng tốc độ 0,5 kPa/giờ.
        // Kỳ vọng: 2 điểm → nhiều lần vượt giả; hồi quy cửa sổ 12 giờ → 0 lần.
        var rnd = new Random(11);
        var values = Enumerable.Range(0, 200).Select(i => 300 + 0.1 * i + (rnd.NextDouble() * 2 - 1)).ToList();
        Assert.True(Run(values, [RateLevel(null)]).opens > 5);
        Assert.Equal(0, Run(values, [RateLevel(12, minSamples: 8)]).opens);
    }

    [Fact]
    public void Rate_HoiQuyCuaSo_PhatHienTroiThat_VaCanDuSoMau()
    {
        // Trôi thật 1 kPa/giờ, không nhiễu: hồi quy 6 giờ, tối thiểu 4 mẫu → mở ở mẫu thứ 4 (chỉ số 3), trước đó "chưa đủ số mẫu"
        var values = Enumerable.Range(0, 20).Select(i => 300 + 1.0 * i).ToList();
        Assert.Equal(3, Run(values, [RateLevel(6, minSamples: 4)]).firstOpen);
        var slope = ThresholdEngine.RateWindow([(T0, 0), (T0.AddHours(1), 1), (T0.AddHours(2), 2)], 6, 3);
        Assert.Equal(1.0, slope!.Value, 9);
        Assert.Null(ThresholdEngine.RateWindow([(T0, 0), (T0.AddHours(1), 1)], 6, 3));
    }

    [Fact]
    public void KiemTraCauHinh_NTrongM_VaCuaSoTocDo()
    {
        Assert.Contains(ThresholdEngine.Validate("kPa", [Yellow(n: 5, m: 4)]), e => e.Contains("N trong M"));
        Assert.Contains(ThresholdEngine.Validate("kPa", [RateLevel(0.1, 2)]), e => e.Contains("cửa sổ"));
        Assert.Empty(ThresholdEngine.Validate("kPa", [Yellow(n: 4, m: 6, clear: 335, minMin: 30)]));
    }
}
