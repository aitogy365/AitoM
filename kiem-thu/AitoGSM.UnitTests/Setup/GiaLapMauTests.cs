using AitoMonitoring.Domain.DamSafe;
using AitoMonitoring.Domain.Engineering;
using AitoMonitoring.Domain.Forecast;
using AitoMonitoring.Domain.Setup;
using AitoMonitoring.GiaLap;

namespace AitoMonitoring.UnitTests.Setup;

/// <summary>
/// BỘ THỬ NGHIỆM DAM SAFE (chủ dự án 30/11/2026, QĐ Q7 – thay dự án mẫu "đập 100 VW"): đập bê tông trọng lực giả định 48 kênh trên 4 DCT20S, 13 tháng lịch sử.
/// (1) khai đúng thư viện thiết lập; (2) công thức tự cài (đáp án) = lõi tính thật của máy chủ ở mọi kênh; (3) lõi Dam Safe PHÁT HIỆN ĐÚNG từng dị thường đã cài
/// và KHÔNG báo nhầm ở kênh bình thường.
/// </summary>
public sealed class GiaLapMauTests
{
    private static readonly DateTimeOffset Start = TaoDuAnMau.DefaultStart;
    private static readonly DateTimeOffset Live = new(2026, 11, 30, 10, 0, 0, TimeSpan.FromHours(7));
    private static readonly DemoModel.Scenario Sc = new(Start, Live);
    private static DateTimeOffset Vn(int y, int mo, int d, int h) => new(y, mo, d, h, 0, 0, TimeSpan.FromHours(7));
    private static VwSignal Sig(string name) => DemoModel.Signals.Single(s => s.Sensor == name);
    /// <summary>Chuỗi "giá trị kỹ thuật đọc lại" (qua Hz như thiết bị thật) mỗi ngày 07:00 trong [from, to).</summary>
    private static List<ObsPoint> Daily(string name, DateTimeOffset from, DateTimeOffset to)
    {
        var s = Sig(name); var l = new List<ObsPoint>();
        for (var t = from.Date.AddHours(7); t < to; t = t.AddDays(1))
        {
            var m = new DateTimeOffset(t, TimeSpan.FromHours(7)); var r = DemoModel.Read(Sc, s, m);
            if (r.Hz is not null) l.Add(new(m, DemoModel.Expected(s, r.Hz, r.Celsius)));
        }
        return l;
    }

    [Fact]
    public void BoCuc_48Kenh_4Datalogger_DuLoaiCamBienDamSafe()
    {
        Assert.Equal(48, DemoModel.Signals.Count);
        Assert.Equal(DemoModel.Signals.Count, DemoModel.Signals.Select(s => (s.Logger, s.Channel)).Distinct().Count());
        Assert.All(DemoModel.Signals, s => { Assert.InRange(s.Logger, 1, DemoModel.Loggers); Assert.InRange(s.Channel, 1, DemoModel.ChannelsPerLogger); });
        Assert.All(DemoModel.Sensors, s => Assert.True(DemoModel.Places.ContainsKey(s.Name)));
        foreach (var z in new[] { "RES", "TAIL", "DISP", "BASE", "DRAIN", "DEEP", "WEIR", "CONC", "AIR", "STRAIN", "NOSTRESS", "JOINT" })
            Assert.Contains(DemoModel.Places.Values, p => p.Zone == z);
    }

    [Fact]
    public void KhaiBao_DungThuVienThietLap_KeCaNguong()
    {
        foreach (var s in DemoModel.Sensors)
        {
            var type = Assert.Single(SetupLibrary.SensorTypes, t => t.Code == s.SensorType);
            Assert.Contains(s.Method, type.Methods);
            var q = Assert.Single(type.Quantities, x => x.Code == s.Quantity);
            Assert.Contains(s.Unit, q.Units);
            foreach (var g in s.Signals)
            {
                var (cal, zero, p) = Server(s, g, asPressure: s.Quantity == "HEAD");
                Assert.Empty(EngineeringMethods.Validate(s.Method, cal, zero, p));
                if (g.Thresholds is { } th) Assert.Null(SetupLibrary.Thresholds(">", th.Y, th.O, th.R).Error);
            }
        }
    }

    [Fact]
    public void CongThucGiaLap_KhopLoiTinhThat_Suot13Thang()
    {
        var n = 0;
        var marks = DemoModel.Marks(Start, Live).Where((_, i) => i % 97 == 0).ToList();
        foreach (var s in DemoModel.Sensors)
            foreach (var g in s.Signals)
            {
                var head = s.Quantity == "HEAD";
                var (cal, zero, p) = Server(s, g, asPressure: head);
                foreach (var t in marks)
                {
                    var r = DemoModel.Read(Sc, g, t);
                    if (r.Hz is null) continue;
                    Assert.InRange(r.Hz.Value, 400, 6000);
                    var mine = (head ? VwModel.Forward(g, r.Hz, r.Celsius) : DemoModel.Expected(g, r.Hz, r.Celsius))!.Value;
                    var server = EngineeringMethods.Compute(s.Method, cal, zero, p, new MethodInput(r.Hz, r.Celsius));
                    var sv = server.Value * (s.Unit == "L/s" ? 1000 : 1); // lõi tính đập tràn trả m³/s – dịch vụ kỹ thuật đổi sang đơn vị đầu ra
                    Assert.True(sv is { } v && Math.Abs(v - mine) <= 1e-6 * Math.Max(1, Math.Abs(v)), $"{g.Output} {t:yyyy-MM-dd HH}: giả lập {mine} ≠ máy chủ {server.Value} ({server.Reason})");
                    var target = head ? (r.Target - g.Coef["H"]) * 9.80665 : r.Target;
                    Assert.True(Math.Abs(mine - target) <= Math.Max(0.1 * g.Drift, 0.05) + 0.01 * Math.Abs(target), $"{g.Output} {t:yyyy-MM-dd HH}: {mine} so với mục tiêu {target}");
                    n++;
                }
            }
        Assert.True(n > 3500);
    }

    // ------------------------------------------------------------ dị thường cài sẵn → lõi Dam Safe phát hiện đúng
    [Fact]
    public void HST_CL_A1_BinhThuong_CL_B1_TangToc_CanXacMinh()
    {
        var lv = Daily("MN-TL", Start, Live);
        var a = DamHst.Analyze(Daily("CL-A1", Start, Live), lv, null);
        var b = DamHst.Analyze(Daily("CL-B1", Start, Live), lv, null);
        Assert.True(a.Status is ResultStatus.Valid or ResultStatus.ReviewRequired, $"{a.Status}: {a.Reason} {string.Join(" / ", a.Warnings)}"); // 13 tháng: có thể chưa hơn đối chứng "giữ giá trị gần nhất" trên chuỗi ngày
        Assert.True(a.Points.TakeLast(60).Count(p => p.Flag) <= 3, "CL-A1 không được báo nhầm");
        Assert.True(b.TrendPerYear > a.TrendPerYear + 2, $"CL-B1 xu thế {b.TrendPerYear} so với CL-A1 {a.TrendPerYear}");
    }

    [Fact]
    public void ThoatNuoc_MatCatB_SuyGiam_MatCatA_OnDinh()
    {
        (DateTimeOffset, double, double, double) Row(ObsPoint p, List<ObsPoint> up, List<ObsPoint> dn) =>
            (p.T, Align.Nearest(up, p.T, 0.1)!.Value, DemoModel.BaseEl + p.V!.Value / 9.80665, Align.Nearest(dn, p.T, 0.1)!.Value);
        var up = Daily("MN-TL", Start, Live); var dn = Daily("MN-HL", Start, Live);
        var a = Seepage.DrainEffectiveness([.. Daily("PZD-A", Start, Live).Select(p => Row(p, up, dn))], 2.5);
        var b = Seepage.DrainEffectiveness([.. Daily("PZD-B", Start, Live).Select(p => Row(p, up, dn))], 2.5);
        Assert.Equal(ResultStatus.Valid, a.Status); Assert.Equal(ResultStatus.Valid, b.Status);
        Assert.True(Math.Abs(a.Change!.Value) < 0.05, $"A thay đổi {a.Change}");
        Assert.True(b.Change < -0.2, $"B thay đổi {b.Change}");
    }

    [Fact]
    public void Khe_JM4_MoDan_JM1_DaoDongNhiet()
    {
        (DateTimeOffset, double, double) R(ObsPoint p, List<ObsPoint> tt) => (p.T, p.V!.Value, Align.Nearest(tt, p.T, 0.1)!.Value);
        var temp = Daily("NK-A5", Start, Live);
        var j1 = ThermoMech.Joint([.. Daily("JM-1", Start, Live).Select(p => R(p, temp))]);
        var j4 = ThermoMech.Joint([.. Daily("JM-4", Start, Live).Select(p => R(p, temp))]);
        Assert.NotEqual("MO_DAN", j1.Classification);
        Assert.Equal("MO_DAN", j4.Classification);
    }

    [Fact]
    public void Tham_DT2_TangOCungCotNuoc_DT1_KhongTang()
    {
        var up = Daily("MN-TL", Start, Live); var dn = Daily("MN-HL", Start, Live);
        List<(DateTimeOffset, double, double)> Rows(string n) => [.. Daily(n, Start, Live).Select(p => (p.T, p.V!.Value, Align.Nearest(up, p.T, 1)!.Value - Align.Nearest(dn, p.T, 1)!.Value))];
        var f1 = Seepage.NormalizeFlow(Rows("DT-1")); var f2 = Seepage.NormalizeFlow(Rows("DT-2"));
        Assert.True(Math.Abs(f1.TrendPerYear) < 0.1, $"DT-1 {f1.TrendPerYear}");
        Assert.True(f2.TrendPerYear > f1.TrendPerYear + 0.15, $"DT-2 {f2.TrendPerYear} / DT-1 {f1.TrendPerYear}");
    }

    [Fact]
    public void KetSo_PZ_A4_LaLoiThietBi_PZ_A3_Khong()
    {
        List<double> Hourly(string n, int d0, int d1) => [.. DemoModel.Marks(Start.AddDays(d0), Start.AddDays(d1)).Select(t => DemoModel.Read(Sc, Sig(n), t)).Where(r => r.Hz is not null)
            .Select(r => DemoModel.Expected(Sig(n), r.Hz, r.Celsius)!.Value)];
        Assert.True(Anomaly.Stuck(Hourly("PZ-A4", 100, 110), 24, 1e-9));
        Assert.False(Anomaly.Stuck(Hourly("PZ-A3", 100, 110), 24, 1e-9));
    }

    [Fact]
    public void DayNoi_MatCatB_CuoiKy_VuotThietKe_OnDinhTinhDuoc()
    {
        var t = Live.AddDays(-3);
        double U(string sec)
        {
            var pts = new List<(double X, double U)> { (0, 9.80665 * (DemoModel.ReservoirLevel(t) - DemoModel.BaseEl)) };
            for (var i = 1; i <= 6; i++) { var p = DemoModel.Places[$"PZ-{sec}{i}"]; pts.Add((p.X, DemoModel.Engineering(Sc, Sig($"PZ-{sec}{i}"), t))); }
            pts.Add((DemoModel.BaseWidth, 9.80665 * (DemoModel.TailLevel(t) - DemoModel.BaseEl)));
            return Seepage.UpliftHorizontal(pts, DemoModel.BaseWidth).U;
        }
        var design = Seepage.UpliftHorizontal(Seepage.DesignUplift(DemoModel.BaseWidth, DemoModel.ReservoirLevel(t) - DemoModel.BaseEl, DemoModel.TailLevel(t) - DemoModel.BaseEl,
            DemoModel.DrainX, 0.6), DemoModel.BaseWidth).U;
        Assert.InRange(U("A") / design, 0.9, 1.1);
        Assert.True(U("B") / design > 1.2, $"B / thiết kế = {U("B") / design}");
        var sec = new Stability.Section([.. DemoModel.SectionPolygon.Select(p => (p[0], p[1]))], 24);
        var r = Stability.GravitySection(sec, new("HT", "Hiện tại", DemoModel.ReservoirLevel(t) - DemoModel.BaseEl, DemoModel.TailLevel(t) - DemoModel.BaseEl, 300, 45, DemoModel.DrainX, 0.6));
        Assert.Equal(ResultStatus.Valid, r.Status); Assert.True(r.SlidingFs > 1);
    }

    [Fact]
    public void CanhBaoHangTuan_PZ_A1_ChiKhiChayThat_DutDay_BaoTri_MatKetNoi()
    {
        var s = Sig(DemoModel.AlarmSensor); var (y, o, _) = s.Thresholds!.Value;
        var tue = Vn(2026, 12, 1, 11); Assert.Equal(DayOfWeek.Tuesday, DemoModel.Local(tue).DayOfWeek);
        Assert.InRange(DemoModel.Engineering(Sc, s, tue), y, o);
        Assert.True(DemoModel.Engineering(Sc, s, Vn(2026, 11, 24, 11)) < y); // thứ Ba trong lịch sử: không
        var w = Sig(DemoModel.WireBreakSensor);
        Assert.Null(DemoModel.Read(Sc, w, Vn(2026, 5, 13, 0)).Hz);
        Assert.NotNull(DemoModel.Read(Sc, w, Vn(2026, 5, 14, 8)).Hz);
        Assert.Equal(3, DemoModel.Marks(Start, Live).Count(t => DemoModel.Scenario.InMaintenance(DemoModel.MaintenanceLogger, t)));
        Assert.True(Sc.InOutage(DemoModel.OutageLogger, Vn(2026, 12, 6, 3)));
        Assert.False(Sc.InOutage(DemoModel.OutageLogger, Vn(2026, 11, 1, 3)));
    }

    /// <summary>Đúng như máy chủ dựng khi thiết lập (SensorSetupService.Params / AddEngineering).</summary>
    private static (Calibration Cal, ZeroReading? Zero, FormulaParameters P) Server(VwSensor s, VwSignal g, bool asPressure = false)
    {
        var type = SetupLibrary.SensorTypes.Single(t => t.Code == s.SensorType);
        var q = type.Quantities.Single(x => x.Code == s.Quantity);
        var info = EngineeringMethods.Find(s.Method)!;
        var exec = EngineeringMethods.Resolve(s.Method);
        var coef = SetupLibrary.FullCoefficients(s.Method, asPressure ? g.Coef.Where(k => k.Key is not ("H" or "PU_KPA")).ToDictionary() : g.Coef, null, null);
        var tc = exec is EngineeringMethods.Geokon4420 or EngineeringMethods.ConcreteStrain
                 || (EngineeringMethods.TemperatureOptional(exec) && coef.ContainsKey(info.TemperatureCoefficient));
        var output = asPressure ? OutputKinds.Pressure : info.Outputs.Contains(q.Output) ? q.Output : OutputKinds.Value;
        var p = new FormulaParameters(output, tc, ZeroPolicy: exec == EngineeringMethods.VwPoly2 ? ZeroPolicies.FieldZeroDelta : null);
        var zero = info.RequiresZero && g.R0 is { } r0 ? new ZeroReading(r0, g.T0) : null;
        return (new Calibration(coef, asPressure ? "kPa" : s.Unit), zero, p);
    }
}
