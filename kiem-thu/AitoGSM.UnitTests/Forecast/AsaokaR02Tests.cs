using AitoMonitoring.Domain.Forecast;

namespace AitoMonitoring.UnitTests.Forecast;

/// <summary>
/// Asaoka R02 – bộ nghiệm tham chiếu TC01–TC04 (G1-DOT1/02_VALIDATION_PLAN §1). Không sửa ca kiểm thử để che lỗi.
/// </summary>
public sealed class AsaokaR02Tests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static List<ObsPoint> Exact(int n = 30, double step = 10, Func<int, double>? s = null, Func<int, double>? shiftHours = null) =>
        [.. Enumerable.Range(0, n + 1).Select(i => new ObsPoint(T0.AddDays(step * i).AddHours(shiftHours?.Invoke(i) ?? 0), (s ?? (k => 240 - 120 * Math.Pow(0.8, k)))(i)))];

    private static AsaokaFit Fit(List<ObsPoint> x, double step = 10, bool resample = false) =>
        Asaoka.Fit(x, x[0].T, x[^1].T, new AsaokaParams(step, Resample: resample));

    [Fact]
    public void TC01a_KhoiPhuc_Beta_SInf()
    {
        var f = Fit(Exact());
        Assert.Equal(ForecastStatus.ModelUnvalidated, f.Status);
        Assert.Equal(30, f.Pairs.Count);
        Assert.Equal(48, f.Beta0!.Value, 1e-9);
        Assert.Equal(0.8, f.Beta1!.Value, 1e-12);
        Assert.Equal(240, f.SInf!.Value, 1e-9);
        Assert.Equal(1, f.R2!.Value, 1e-12);
        Assert.Equal(30, f.AnchorK);
        Assert.Equal(240 - 120 * Math.Pow(0.8, 30), f.Sn!.Value, 1e-12);
        Assert.Equal(f.SInf!.Value - f.Sn!.Value, f.Remaining!.Value, 1e-12);
    }

    [Fact]
    public void TC01b_DuBao_NeoTaiSn_KhopChuoiGoc()
    {
        var f = Fit(Exact());
        for (var k = 1; k <= 10; k++)
            Assert.Equal(240 - 120 * Math.Pow(0.8, 30 + k), Asaoka.Predict(f, T0.AddDays(10 * (30 + k))), 1e-9);
        // tỷ lệ theo mô hình p = 0,999 → giải ngược đúng k
        var t = Asaoka.TimeToRatio(f, 0.9999999);
        Assert.NotNull(t);
        Assert.Equal(240 * 0.9999999, Asaoka.Predict(f, t!.Value), 1e-6);
    }

    [Fact]
    public void TC01c_GioDoLech_6h_VanGhepDuCap()
    {
        var x = Exact(shiftHours: i => i % 2 == 0 ? 6 : -6);
        var f = Asaoka.Fit(x, T0, T0.AddDays(300), new AsaokaParams(10));
        Assert.Equal(30, f.Pairs.Count);
        Assert.Equal(0.8, f.Beta1!.Value, 1e-9); // giá trị S không đổi theo giờ lệch → β1 đúng, ghép nút theo τ = 0,5 ngày
        Assert.All(f.Nodes, n => Assert.False(n.Resampled));
    }

    [Theory]
    [InlineData("b1=1")]
    [InlineData("b1>1")]
    [InlineData("b1<=0")]
    public void TC02abc_Beta1NgoaiMien_KhongCongBo(string kind)
    {
        Func<int, double> s = kind switch
        {
            "b1=1" => k => 5.0 * k,
            "b1>1" => k => 10 * (Math.Pow(1.05, k) - 1),
            _ => k => 100 + 20 * Math.Pow(-0.5, k),
        };
        var f = Fit(Exact(s: s));
        Assert.Equal(ForecastStatus.ModelNotApplicable, f.Status);
        Assert.Null(f.SInf);
        Assert.Contains(f.Warnings, w => w.Code == ForecastCodes.UnstableBeta);
        Assert.Throws<ForecastException>(() => Asaoka.Predict(f, T0.AddDays(400)));
    }

    [Fact]
    public void TC02d_Beta1GanMot_KhoangTinCayChua1_KhongNhanDang()
    {
        var rnd = new Random(7);
        var x = Exact(12, 10, k => 2000 - 2000 * Math.Pow(0.995, k) + (rnd.NextDouble() - 0.5) * 1.0);
        var f = Fit(x);
        Assert.Equal(ForecastStatus.ModelNotApplicable, f.Status);
        Assert.Null(f.SInf);
        Assert.True(f.Beta1Hi >= 1, $"cận trên β1 = {f.Beta1Hi}");
    }

    [Fact]
    public void TC02e_KhongDuCap()
    {
        var f = Fit(Exact(4));
        Assert.Equal(ForecastStatus.InsufficientData, f.Status);
        Assert.Contains(f.Warnings, w => w.Code == ForecastCodes.InsufficientPairs);
    }

    [Fact]
    public void TC02f_HangSo_SuyBien()
    {
        var f = Fit(Exact(s: _ => 50));
        Assert.Equal(ForecastStatus.ModelNotApplicable, f.Status);
        Assert.Contains(f.Warnings, w => w.Code == ForecastCodes.RankDeficient);
    }

    [Fact]
    public void TC03a_TuCaoDo_TheoMocDaDuyet()
    {
        var z = Exact(s: k => 12.5 - (240 - 120 * Math.Pow(0.8, k)) / 1000.0);
        var s = SettlementMath.FromElevation(z, 12.5);
        var f = Fit([.. s]);
        Assert.Equal(240, f.SInf!.Value, 1e-6);
        Assert.Equal(120, s[0].V!.Value, 1e-9);
    }

    [Fact]
    public void TC03b_ThieuMoc_TuChoi() =>
        Assert.Equal(ForecastCodes.InvalidReference, Assert.Throws<ForecastException>(() => SettlementMath.FromElevation(Exact(), double.NaN)).Code);

    [Fact]
    public void TC03c_Troi_GiuDauAm()
    {
        var x = Exact(s: k => -(240 - 120 * Math.Pow(0.8, k)));
        var f = Fit(x);
        Assert.Equal(-240, f.SInf!.Value, 1e-9); // trồi giữ dấu âm, không lấy trị tuyệt đối
        Assert.Equal(0.8, f.Beta1!.Value, 1e-12);
    }

    [Fact]
    public void TC03d_TrungThoiDiem_GanCo_DungBanMoiNhat()
    {
        var x = Exact();
        x.Insert(5, new ObsPoint(x[5].T, 999)); // bản cũ trùng thời điểm
        var f = Fit(x);
        Assert.Contains(f.Warnings, w => w.Code == ForecastCodes.DuplicateTime);
        Assert.Equal(0.8, f.Beta1!.Value, 1e-12); // bản sau cùng (giá trị đúng) được dùng
    }

    [Fact]
    public void TC03e_ThieuKy_KhongNoiSuy_CatChuoiCap()
    {
        var x = Exact().Where((_, i) => i % 3 != 1).ToList(); // bỏ nút 1, 4, 7, … 28 (10 nút)
        var f = Asaoka.Fit(x, T0, T0.AddDays(300), new AsaokaParams(10));
        Assert.All(f.Nodes, n => Assert.False(n.Resampled));
        // còn 21 nút thật; cặp liên tiếp chỉ có ở (3j+2, 3j+3) với j = 0..9 → 10 cặp
        Assert.Equal(10, f.Pairs.Count);
        Assert.Equal(0.8, f.Beta1!.Value, 1e-12); // cặp thật vẫn đúng quan hệ
        Assert.Contains(f.Warnings, w => w.Code == ForecastCodes.IrregularInterval);
    }

    [Fact]
    public void TC03f_TaiLayMau_CoCo_VaLechSoVoiCapThat()
    {
        var x = Exact().Where((_, i) => i % 3 != 1).ToList();
        var real = Asaoka.Fit(x, T0, T0.AddDays(300), new AsaokaParams(10));
        var rs = Asaoka.Fit(x, T0, T0.AddDays(300), new AsaokaParams(10, Resample: true));
        Assert.Equal(10, rs.ResampledCount);
        Assert.Equal(30, rs.Pairs.Count);
        Assert.Contains(rs.Pairs, p => p.Resampled);
        Assert.Contains(rs.Warnings, w => w.Code == ForecastCodes.IrregularInterval && w.Message.Contains("NỘI SUY"));
        Assert.NotEqual(real.Beta1!.Value, rs.Beta1!.Value); // nội suy làm lệch hệ số → báo nhạy cảm
    }

    [Fact]
    public void TC03i_NgoaiLe_GanCo_KhongTuXoa()
    {
        var x = Exact();
        x[20] = x[20] with { V = x[20].V + 30 };
        var f = Fit(x);
        Assert.Contains(f.Warnings, w => w.Code == ForecastCodes.ResidualOutlier);
        Assert.Equal(30, f.Pairs.Count); // không loại cặp nào
    }

    [Fact]
    public void CuaSo_BatDauGiuaHaiKyDo_LuoiNeoTaiLanDoDau()
    {
        // cửa sổ bắt đầu lệch 5 ngày so với lịch đo 10 ngày: lưới phải neo vào lần đo thật đầu tiên, không mất cặp
        var f = Asaoka.Fit(Exact(), T0.AddDays(105), T0.AddDays(300), new AsaokaParams(10));
        Assert.Equal(T0.AddDays(110), f.Nodes[0].T);
        Assert.Equal(19, f.Pairs.Count);
        Assert.Equal(0.8, f.Beta1!.Value, 1e-12);
    }

    [Fact]
    public void Tham_So_KhongHopLe()
    {
        Assert.Throws<ForecastException>(() => Fit(Exact(), step: 0));
        Assert.Throws<ForecastException>(() => Asaoka.Fit(Exact(), T0, T0.AddDays(300), new AsaokaParams(10, ToleranceDays: 5)));
    }

    [Fact]
    public void GoiY_Dt_SapTheoSoCapThat()
    {
        var opts = Asaoka.SuggestSteps(Exact(), T0, T0.AddDays(300));
        Assert.NotEmpty(opts);
        Assert.Equal(10, opts[0].StepDays);
        Assert.Equal(30, opts[0].RealPairs);
    }

    private static List<ObsPoint> Noisy(int seed, int n = 40) // TC04: TC01 + nhiễu N(0; 0,3 mm)
    {
        var r = new Random(seed);
        return Exact(n, 10, k => 240 - 120 * Math.Pow(0.8, k) + 0.3 * Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble()));
    }

    [Fact]
    public void TC04a_CuonChieu_TotHonDoiChung()
    {
        var x = Noisy(11);
        var v = Asaoka.Validate(x, T0, T0.AddDays(400), new AsaokaParams(10), 5, seed: 1, drawsPerOrigin: 200);
        Assert.True(v.Origins > 20);
        Assert.Equal(5, v.MaxValidatedH);
        Assert.True(v.Rmse < 1.5, $"RMSE {v.Rmse}");
        Assert.True(v.Rmse < v.BaselineRmse, $"RMSE {v.Rmse} vs đối chứng {v.BaselineRmse}");
        Assert.True(v.SInfMax - v.SInfMin < 30, $"S∞ dao động {v.SInfMin}–{v.SInfMax}");
    }

    [Fact]
    public void TC04b_DoPhu_KhoangDuBao()
    {
        // Monte Carlo: nhiều chuỗi độc lập → độ phủ thực nghiệm gần mức danh định (ghi nhận giá trị)
        int inside90 = 0, inside95 = 0, total = 0;
        for (var s = 0; s < 200; s++)
        {
            var x = Noisy(1000 + s, 45);
            var f = Asaoka.Fit(x.Take(41).ToList(), T0, T0.AddDays(400), new AsaokaParams(10));
            if (!f.Identified) continue;
            var iv = Asaoka.Intervals(f, 1, s, 600)!;
            var actual = x[41].V!.Value; total++;
            if (actual >= iv[0].Q05 && actual <= iv[0].Q95) inside90++;
            if (actual >= iv[0].Q025 && actual <= iv[0].Q975) inside95++;
        }
        var c90 = inside90 / (double)total; var c95 = inside95 / (double)total;
        Assert.InRange(c90, 0.85, 0.95);
        Assert.InRange(c95, 0.91, 0.99);
    }

    [Fact]
    public void TC04c_TaiLap_CungHatGiong()
    {
        var x = Noisy(3);
        var f1 = Asaoka.Fit(x, T0, T0.AddDays(400), new AsaokaParams(10));
        var f2 = Asaoka.Fit(x, T0, T0.AddDays(400), new AsaokaParams(10));
        Assert.Equal(f1.Beta1, f2.Beta1);
        Assert.Equal(Asaoka.Intervals(f1, 5, 42), Asaoka.Intervals(f2, 5, 42));
    }

    [Fact]
    public void ChapNhan_KhongCoTieuChi_ThiChuaKiemDinh()
    {
        var x = Noisy(5);
        var f = Asaoka.Fit(x, T0, T0.AddDays(400), new AsaokaParams(10));
        var v = Asaoka.Validate(x, T0, T0.AddDays(400), new AsaokaParams(10), 3, 1, 100);
        Assert.Equal(ForecastStatus.ModelUnvalidated, Asaoka.Accept(f, v, null).Status);
        Assert.Equal(ForecastStatus.ModelValid, Asaoka.Accept(f, v, new AcceptanceCriteria(MaxRmseMm: 5, MinSamples: 10)).Status);
        var bad = Asaoka.Accept(f, v, new AcceptanceCriteria(MaxRmseMm: 0.01));
        Assert.Equal(ForecastStatus.ModelUnvalidated, bad.Status);
        Assert.NotEmpty(bad.Reasons);
    }
}
