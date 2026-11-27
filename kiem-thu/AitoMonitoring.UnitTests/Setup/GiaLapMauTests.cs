using AitoMonitoring.Domain.Engineering;
using AitoMonitoring.Domain.Setup;
using AitoMonitoring.GiaLap;

namespace AitoMonitoring.UnitTests.Setup;

/// <summary>
/// Dự án MẪU quảng cáo (chủ dự án duyệt 27/11/2026): 100 cảm biến dây rung trên 7 DCT20S, 10 tháng lịch sử + mỗi giờ. Khai đúng thư viện thiết lập,
/// công thức tự cài (đáp án) = lõi tính thật ở mọi cảm biến suốt 10 tháng, kịch bản lũ / cảnh báo hằng tuần / đứt dây / bảo trì / mất kết nối đúng thiết kế.
/// </summary>
public sealed class GiaLapMauTests
{
    private static readonly DateTimeOffset Start = TaoDuAnMau.DefaultStart;
    private static readonly DateTimeOffset Live = new(2026, 11, 27, 10, 0, 0, TimeSpan.FromHours(7));
    private static readonly DemoModel.Scenario Sc = new(Start, Live);
    private static DateTimeOffset Vn(int y, int mo, int d, int h) => new(y, mo, d, h, 0, 0, TimeSpan.FromHours(7));

    [Fact]
    public void BoCuc_100CamBien_105Kenh_7DatalOgger()
    {
        Assert.Equal(100, DemoModel.Sensors.Count);
        Assert.Equal(105, DemoModel.Signals.Count);
        Assert.Equal(DemoModel.Signals.Count, DemoModel.Signals.Select(s => (s.Logger, s.Channel)).Distinct().Count());
        Assert.All(DemoModel.Signals, s => { Assert.InRange(s.Logger, 1, DemoModel.Loggers); Assert.InRange(s.Channel, 1, DemoModel.ChannelsPerLogger); });
        Assert.All(DemoModel.Sensors, s => Assert.Single(s.Signals.Select(g => g.Logger).Distinct()));
        Assert.Equal(40, DemoModel.Sensors.Count(s => s.Name.StartsWith("PZ", StringComparison.Ordinal)));
        Assert.All(DemoModel.Sensors, s => Assert.True(DemoModel.Places.ContainsKey(s.Name)));
        Assert.All(Enumerable.Range(1, DemoModel.Loggers), l => Assert.Equal(14, DemoModel.LoggerSerial(l).Length));
        Assert.All(DemoModel.Signals.Where(s => s.Sensor.StartsWith("PZ", StringComparison.Ordinal)), s => Assert.NotNull(s.Thresholds));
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
                var (cal, zero, p) = Server(s, g);
                Assert.Empty(EngineeringMethods.Validate(s.Method, cal, zero, p));
                Assert.Equal(p.TemperatureCorrection, g.UsesTemperature);
                if (g.Thresholds is { } th) Assert.Null(SetupLibrary.Thresholds(">", th.Y, th.O, th.R).Error);
            }
        }
    }

    [Fact]
    public void CongThucGiaLap_KhopLoiTinhThat_Suot10Thang()
    {
        var checkedValues = 0;
        var marks = DemoModel.Marks(Start, Live.AddDays(60)).Where((_, i) => i % 37 == 0).ToList(); // ~200 mốc rải đều mọi giờ trong ngày, mọi mùa
        foreach (var s in DemoModel.Sensors)
            foreach (var g in s.Signals)
            {
                var (cal, zero, p) = Server(s, g);
                foreach (var t in marks)
                {
                    var r = DemoModel.Read(Sc, g, t);
                    if (r.Hz is null) continue;
                    Assert.InRange(r.Hz.Value, 400, 6000);
                    var mine = VwModel.Forward(g, r.Hz, r.Celsius)!.Value;
                    var server = EngineeringMethods.Compute(s.Method, cal, zero, p, new MethodInput(r.Hz, r.Celsius));
                    Assert.True(server.Value is { } v && Math.Abs(v - mine) <= 1e-9 * Math.Max(1, Math.Abs(v)), $"{g.Output} {t:yyyy-MM-dd HH}: giả lập {mine} ≠ máy chủ {server.Value} ({server.Reason})");
                    Assert.True(Math.Abs(mine - r.Target) <= Math.Max(0.1 * g.Drift, 0.05) + 0.01 * Math.Abs(r.Target), $"{g.Output} {t:yyyy-MM-dd HH}: {mine} so với mục tiêu {r.Target}");
                    checkedValues++;
                }
            }
        Assert.True(checkedValues > 20000);
    }

    [Fact]
    public void Lu_Thang9_ThuongLuuVuotVangCam_LoiVuotVang_HaLuuKhong_KhongAiDo()
    {
        var pz = DemoModel.Signals.Where(s => s.Sensor.StartsWith("PZ", StringComparison.Ordinal)).ToList();
        double Max(VwSignal s, DateTimeOffset a, DateTimeOffset b) => DemoModel.Marks(a, b).Max(t => DemoModel.Engineering(Sc, s, t));
        // trước lũ (27/1 → 31/8): không cảm biến nào chạm ngưỡng vàng
        Assert.All(pz, s => Assert.True(Max(s, Start, Vn(2026, 8, 31, 23)) < s.Thresholds!.Value.Y, s.Sensor));
        var a = Vn(2026, 9, 10, 0); var b = Vn(2026, 10, 15, 0);
        string Zone(VwSignal s) => DemoModel.Places[s.Sensor].Zone;
        var up = pz.Where(s => Zone(s) == "Thuong").ToList();
        Assert.True(up.Count(s => Max(s, a, b) > s.Thresholds!.Value.Y) >= 8);
        Assert.True(up.Count(s => Max(s, a, b) > s.Thresholds!.Value.O) >= 1);
        Assert.Contains(pz.Where(s => Zone(s) == "Loi"), s => Max(s, a, b) > s.Thresholds!.Value.Y);
        Assert.All(pz.Where(s => Zone(s) == "Ha"), s => Assert.True(Max(s, a, b) < s.Thresholds!.Value.Y, s.Sensor));
        Assert.All(pz, s => Assert.True(Max(s, Start, Live) < s.Thresholds!.Value.R, s.Sensor));
        // sau lũ (từ 15/10 tới lúc chạy thật): về dưới vàng
        Assert.All(pz, s => Assert.True(Max(s, b, Live) < s.Thresholds!.Value.Y, s.Sensor));
    }

    [Fact]
    public void CanhBaoHangTuan_ChiKhiChayThat_VuotVangKhongToiCam()
    {
        var s = DemoModel.Signals.Single(x => x.Sensor == DemoModel.AlarmSensor);
        var (y, o, _) = s.Thresholds!.Value;
        var tue = Vn(2026, 12, 1, 11); // thứ Ba sau ngày chạy thật
        Assert.Equal(DayOfWeek.Tuesday, DemoModel.Local(tue).DayOfWeek);
        var v = DemoModel.Engineering(Sc, s, tue);
        Assert.InRange(v, y + 0.5, o - 0.5);
        Assert.True(DemoModel.Engineering(Sc, s, Vn(2026, 12, 1, 15)) < y);
        Assert.True(DemoModel.Engineering(Sc, s, Vn(2026, 12, 1, 8)) < y);
        // thứ Ba trong lịch sử: không có
        Assert.True(DemoModel.Engineering(Sc, s, Vn(2026, 11, 24, 11)) < y);
        // các PZ khác không bị kéo theo
        Assert.All(DemoModel.Signals.Where(x => x.Sensor.StartsWith("PZ", StringComparison.Ordinal) && x.Sensor != DemoModel.AlarmSensor),
            x => Assert.True(DemoModel.Engineering(Sc, x, tue) < x.Thresholds!.Value.Y, x.Sensor));
    }

    [Fact]
    public void DutDay_BaoTri_MatKetNoi()
    {
        var pz17 = DemoModel.Signals.Single(x => x.Sensor == DemoModel.WireBreakSensor);
        Assert.Null(DemoModel.Read(Sc, pz17, Vn(2026, 5, 13, 0)).Hz);
        Assert.NotNull(DemoModel.Read(Sc, pz17, Vn(2026, 5, 14, 8)).Hz);
        Assert.NotNull(DemoModel.Read(Sc, pz17, Vn(2026, 5, 12, 7)).Hz);
        Assert.Equal(48, DemoModel.Marks(Start, Live).Count(t => DemoModel.Scenario.WireBroken(pz17.Sensor, t)));
        Assert.Equal(3, DemoModel.Marks(Start, Live).Count(t => DemoModel.Scenario.InMaintenance(DemoModel.MaintenanceLogger, t)));
        Assert.Equal(0, DemoModel.Marks(Start, Live).Count(t => DemoModel.Scenario.InMaintenance(DemoModel.MaintenanceLogger + 1, t)));
        // mất kết nối: Chủ nhật đầu tháng 02–08 giờ, chỉ khi chạy thật, chỉ DCT20S #4
        Assert.True(Sc.InOutage(DemoModel.OutageLogger, Vn(2026, 12, 6, 3)));
        Assert.False(Sc.InOutage(DemoModel.OutageLogger, Vn(2026, 12, 6, 8)));
        Assert.False(Sc.InOutage(DemoModel.OutageLogger, Vn(2026, 12, 13, 3)));
        Assert.False(Sc.InOutage(DemoModel.OutageLogger, Vn(2026, 11, 1, 3)));       // trước ngày chạy thật
        Assert.False(Sc.InOutage(DemoModel.OutageLogger - 1, Vn(2026, 12, 6, 3)));
    }

    [Fact]
    public void MocGio_TronGio_ThuTuTang()
    {
        var m = DemoModel.Marks(Start.AddMinutes(1), Start.AddHours(3)).ToList();
        Assert.Equal([Start.AddHours(1), Start.AddHours(2), Start.AddHours(3)], m);
        Assert.Equal(7296, DemoModel.Marks(Start, new DateTimeOffset(2026, 11, 27, 0, 0, 0, TimeSpan.FromHours(7)).AddHours(-1)).Count());
    }

    /// <summary>Đúng như máy chủ dựng khi thiết lập (SensorSetupService.Params / AddEngineering).</summary>
    private static (Calibration Cal, ZeroReading? Zero, FormulaParameters P) Server(VwSensor s, VwSignal g)
    {
        var type = SetupLibrary.SensorTypes.Single(t => t.Code == s.SensorType);
        var q = type.Quantities.Single(x => x.Code == s.Quantity);
        var info = EngineeringMethods.Find(s.Method)!;
        var exec = EngineeringMethods.Resolve(s.Method);
        var coef = SetupLibrary.FullCoefficients(s.Method, g.Coef, null, null);
        var tc = exec is EngineeringMethods.Geokon4420 or EngineeringMethods.ConcreteStrain
                 || (EngineeringMethods.TemperatureOptional(exec) && coef.ContainsKey(info.TemperatureCoefficient));
        var output = info.Outputs.Contains(q.Output) ? q.Output : OutputKinds.Value;
        var p = new FormulaParameters(output, tc, ZeroPolicy: exec == EngineeringMethods.VwPoly2 ? ZeroPolicies.FieldZeroDelta : null);
        var zero = info.RequiresZero && g.R0 is { } r0 ? new ZeroReading(r0, g.T0) : null;
        return (new Calibration(coef, s.Unit), zero, p);
    }
}
