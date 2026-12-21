using System.Text.Json;
using AitoGSM.Domain.Forecast;
using AitoGSM.Domain.Tools;

namespace AitoGSM.UnitTests.Forecast;

/// <summary>
/// QM-03 – Asaoka chạy được với số liệu đo HẰNG NGÀY (Δt = 1 ngày). Lỗi cũ: τ mặc định 0,5 ngày, kiểm tra τ &lt; Δt/2 → Δt = 1 luôn ném
/// «Dung sai ghép τ phải nhỏ hơn Δt/2» (cả khi Tools tự gợi ý Δt rồi làm tròn về 1, cả khi người dùng nhập Δt = 1).
/// Sửa: khi người dùng KHÔNG đặt τ → τ = min(0,5; 0,45·Δt); người dùng tự đặt τ thì vẫn kiểm τ &lt; Δt/2.
/// Bộ dữ liệu: kiem-thu/bo-du-lieu/QM-03-asaoka-hang-ngay/chuoi-lun-hang-ngay.json (hàm mũ cố kết đã biết S∞ = 250 mm, β1 = 0,97/ngày).
/// Trạng thái: PREPARED (Claude, 21/12/2026) – chờ kỹ sư chuyên ngành CHECK.
/// </summary>
public sealed class AsaokaHangNgayTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private sealed record BoDuLieu(double S0, double SInf, double Beta1, double Beta0, List<(int Ngay, double S)> ChinhXac, List<(int Ngay, double GioLech, double S)> CoNhieu);

    private static readonly Lazy<BoDuLieu> Data = new(Load);

    private static BoDuLieu Load()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AitoGSM.slnx"))) dir = dir.Parent;
        var path = Path.Combine(dir?.FullName ?? throw new InvalidOperationException("Không tìm thấy gốc kho mã"), "kiem-thu", "bo-du-lieu", "QM-03-asaoka-hang-ngay", "chuoi-lun-hang-ngay.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var r = doc.RootElement; var p = r.GetProperty("thamSo");
        return new BoDuLieu(p.GetProperty("S0_mm").GetDouble(), p.GetProperty("SInf_mm").GetDouble(), p.GetProperty("beta1").GetDouble(), p.GetProperty("beta0_mm").GetDouble(),
            [.. r.GetProperty("chinhXac").GetProperty("doLun").EnumerateArray().Select(x => (x.GetProperty("ngay").GetInt32(), x.GetProperty("s").GetDouble()))],
            [.. r.GetProperty("coNhieu").GetProperty("doLun").EnumerateArray().Select(x => (x.GetProperty("ngay").GetInt32(), x.GetProperty("gioLech").GetDouble(), x.GetProperty("s").GetDouble()))]);
    }

    private static List<ObsPoint> ChinhXac() => [.. Data.Value.ChinhXac.Select(x => new ObsPoint(T0.AddDays(x.Ngay), x.S))];
    private static List<ObsPoint> CoNhieu() => [.. Data.Value.CoNhieu.Select(x => new ObsPoint(T0.AddDays(x.Ngay).AddHours(8 + x.GioLech), x.S))];
    private static List<SettleRow> Rows() => [.. Data.Value.ChinhXac.Select(x => new SettleRow(DateOnly.FromDateTime(T0.AddDays(x.Ngay).UtcDateTime), x.S))];

    [Fact]
    public void BoDuLieu_DungHamMu()
    {
        var d = Data.Value;
        Assert.Equal(151, d.ChinhXac.Count);
        Assert.Equal(151, d.CoNhieu.Count);
        Assert.Equal(d.SInf * (1 - d.Beta1), d.Beta0, 1e-9);
        foreach (var (k, s) in d.ChinhXac) Assert.Equal(d.SInf - (d.SInf - d.S0) * Math.Pow(d.Beta1, k), s, 1e-6);
    }

    [Fact]
    public void LoiAsaoka_Dt1_TauMacDinh_ChayDuoc_SInfKhopLyThuyet()
    {
        var d = Data.Value; var x = ChinhXac();
        var f = Asaoka.Fit(x, x[0].T, x[^1].T, new AsaokaParams(1));
        Assert.True(f.Identified, string.Join(" | ", f.Warnings.Select(w => w.Message)));
        Assert.Equal(150, f.Pairs.Count);
        Assert.Equal(0, f.ResampledCount);
        Assert.Equal(d.Beta1, f.Beta1!.Value, 1e-7);
        Assert.Equal(d.Beta0, f.Beta0!.Value, 1e-4);
        Assert.Equal(d.SInf, f.SInf!.Value, 1e-3);
    }

    [Fact]
    public void LoiAsaoka_Dt1_CoNhieu_GioDoLech_SInfTrongDungSai()
    {
        var d = Data.Value; var x = CoNhieu();
        var f = Asaoka.Fit(x, x[0].T, x[^1].T, new AsaokaParams(1));
        Assert.True(f.Identified, string.Join(" | ", f.Warnings.Select(w => w.Message)));
        Assert.Equal(150, f.Pairs.Count); // giờ đo lệch ±2 h vẫn ghép đủ (τ tự co = 0,45 ngày)
        Assert.Equal(0, f.ResampledCount);
        Assert.InRange(f.SInf!.Value, d.SInf * 0.99, d.SInf * 1.01); // dung sai 1 % S∞ (nhiễu ±0,3 mm)
        Assert.InRange(f.Beta1!.Value, 0.965, 0.975);
    }

    [Theory]
    [InlineData(1, null, 0.45)]
    [InlineData(0.5, null, 0.225)]
    [InlineData(10, null, 0.5)]   // Δt ≥ 1,12 ngày: như trước (0,5 ngày)
    [InlineData(1, 0.2, 0.2)]     // người dùng tự đặt τ: giữ nguyên
    public void Tau_TuCoTheoBuoc_KhiNguoiDungKhongDat(double step, double? tau, double expected) =>
        Assert.Equal(expected, new AsaokaParams(step, tau).Tau, 1e-12);

    [Fact]
    public void Tools_BuocThuc_KhongLamTron()
    {
        var r = SettlementForecast.Forecast(Rows(), new SettleOptions(AsaokaStepDays: 2.5, AsaokaFrom: Rows()[0].Date));
        Assert.Equal(2.5, r.AsaokaStep);
        Assert.Contains("Δt = 2.5", r.Methods.Single(m => m.Code == "ASAOKA").Detail.Replace(',', '.'));
    }

    [Fact]
    public void LoiAsaoka_NguoiDungTuDatTau_VanKiemTauNhoHonNuaDt()
    {
        var x = ChinhXac();
        var e = Assert.Throws<ForecastException>(() => Asaoka.Fit(x, x[0].T, x[^1].T, new AsaokaParams(1, ToleranceDays: 0.5)));
        Assert.Equal(ForecastCodes.StepInvalid, e.Code);
        // τ do người dùng đặt hợp lệ (< Δt/2) vẫn được dùng
        var f = Asaoka.Fit(x, x[0].T, x[^1].T, new AsaokaParams(1, ToleranceDays: 0.2));
        Assert.True(f.Identified);
        Assert.Equal(Data.Value.SInf, f.SInf!.Value, 1e-3);
    }

    [Fact]
    public void LoiAsaoka_BuocThuc_NuaNgay()
    {
        // đo 2 lần/ngày, Δt = 0,5 ngày (bước không nguyên) – τ tự co 0,225 ngày
        var d = Data.Value;
        var x = Enumerable.Range(0, 201).Select(i => new ObsPoint(T0.AddDays(0.5 * i), d.SInf - (d.SInf - d.S0) * Math.Pow(d.Beta1, 0.5 * i))).ToList();
        var f = Asaoka.Fit(x, x[0].T, x[^1].T, new AsaokaParams(0.5));
        Assert.True(f.Identified, string.Join(" | ", f.Warnings.Select(w => w.Message)));
        Assert.Equal(200, f.Pairs.Count);
        Assert.Equal(Math.Sqrt(d.Beta1), f.Beta1!.Value, 1e-7);
        Assert.Equal(d.SInf, f.SInf!.Value, 1e-3);
    }

    [Fact]
    public void GoiY_Dt_HangNgay_LaMotNgay()
    {
        var x = ChinhXac();
        var opts = Asaoka.SuggestSteps(x, x[0].T, x[^1].T);
        Assert.NotEmpty(opts);
        Assert.Equal(1, opts[0].StepDays);
        Assert.Equal(150, opts[0].RealPairs);
    }

    [Fact]
    public void Tools_DuBaoLun_HangNgay_TuChonDt_ChayDuoc()
    {
        var d = Data.Value;
        var r = SettlementForecast.Forecast(Rows(), new SettleOptions());
        var a = r.Methods.Single(m => m.Code == "ASAOKA");
        Assert.True(a.Ok, a.Detail);
        Assert.Equal(1, r.AsaokaStep);
        Assert.Equal(d.SInf, a.Ultimate!.Value, 1e-3);
    }

    [Fact]
    public void Tools_DuBaoLun_HangNgay_NguoiDungNhapDt1_ChayDuoc()
    {
        var d = Data.Value;
        var r = SettlementForecast.Forecast(Rows(), new SettleOptions(AsaokaStepDays: 1, AsaokaFrom: Rows()[0].Date));
        var a = r.Methods.Single(m => m.Code == "ASAOKA");
        Assert.True(a.Ok, a.Detail);
        Assert.Equal(1, r.AsaokaStep);
        Assert.Equal(150, r.AsaokaPairs.Count);
        Assert.Equal(d.Beta1, r.AsaokaB1!.Value, 1e-7);
        Assert.Equal(d.SInf, a.Ultimate!.Value, 1e-3);
    }
}
