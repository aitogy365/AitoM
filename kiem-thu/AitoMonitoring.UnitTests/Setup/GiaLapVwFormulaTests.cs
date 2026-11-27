using AitoMonitoring.Domain.Engineering;
using AitoMonitoring.Domain.Setup;
using AitoMonitoring.GiaLap;

namespace AitoMonitoring.UnitTests.Setup;

/// <summary>
/// Giả lập Phase 2 (chủ dự án duyệt 27/11/2026): 150 cảm biến dây rung khai đúng thư viện thiết lập (loại, đại lượng, đơn vị, công thức theo hãng, tên hệ số),
/// và công thức tự cài trong chương trình giả lập (đáp án) cho CÙNG kết quả với lõi tính thật – kể cả khi đứt dây / thiếu nhiệt độ (không công bố).
/// </summary>
public sealed class GiaLapVwFormulaTests
{
    private static readonly VwScenario Sc = new(new DateTimeOffset(2026, 11, 27, 1, 0, 0, TimeSpan.Zero), TimeSpan.FromHours(8));

    [Fact]
    public void BoCucKenh_150CamBien_155Kenh_KichBanDungLoaiDatalogger()
    {
        Assert.Equal(150, VwModel.Sensors.Count);
        Assert.Equal(155, VwModel.Signals.Count);
        Assert.Equal(VwModel.Signals.Count, VwModel.Signals.Select(s => (s.Logger, s.Channel)).Distinct().Count());
        Assert.All(VwModel.Signals, s => { Assert.InRange(s.Logger, 1, 10); Assert.InRange(s.Channel, 1, 16); });
        Assert.All(VwModel.Sensors, s => Assert.Single(s.Signals.Select(g => g.Logger).Distinct()));            // tiltmeter 2 trục: 2 kênh cùng datalogger
        string Sig(string n) => n;
        Assert.True(VwModel.IsRtu(VwModel.Signals.Single(s => s.Output == Sig(VwScenario.LossSensor)).Logger));        // "M" là của SL651
        Assert.True(VwModel.IsRtu(VwModel.Signals.Single(s => s.Output == Sig(VwScenario.TempFaultSensor)).Logger));
        Assert.Equal("GINTEC_XTP", VwModel.Sensors.Single(s => s.Name == VwScenario.AlarmSensor).Method);
        Assert.True(VwModel.IsRtu(VwScenario.SkewLogger) && VwModel.IsRtu(VwScenario.CrcLogger));
        Assert.False(VwModel.IsRtu(VwScenario.OutageLogger) || VwModel.IsRtu(VwScenario.DupLogger));
        Assert.Equal(14, VwModel.LoggerSerial(6).Length);
        Assert.Equal(10, VwModel.LoggerSerial(1).Length);
    }

    [Fact]
    public void KhaiBao_DungThuVienThietLap()
    {
        foreach (var s in VwModel.Sensors)
        {
            var type = Assert.Single(SetupLibrary.SensorTypes, t => t.Code == s.SensorType);
            Assert.Contains(s.Method, type.Methods);
            var q = Assert.Single(type.Quantities, x => x.Code == s.Quantity);
            Assert.Contains(s.Unit, q.Units);
            Assert.Equal(type.Signals.Select(x => x.Code), s.Signals.Select(x => x.Code));
            var fields = SetupLibrary.CalibrationFields(s.Method, s.Unit).Concat(SetupLibrary.QuantityFields(q, s.Method)).ToList();
            foreach (var g in s.Signals)
            {
                Assert.All(g.Coef.Keys, k => Assert.Contains(fields, f => f.Name == k));
                Assert.All(fields.Where(f => f.Required), f => Assert.True(g.Coef.ContainsKey(f.Name), $"{g.Output}: thiếu hệ số {f.Name}"));
                var (cal, zero, p) = Server(s, g);
                Assert.Empty(EngineeringMethods.Validate(s.Method, cal, zero, p));
                Assert.Equal(p.TemperatureCorrection, g.UsesTemperature);
                if (g.Thresholds is { } th) Assert.Null(SetupLibrary.Thresholds(">", th.Y, th.O, th.R).Error);
            }
        }
    }

    [Fact]
    public void CongThucGiaLap_KhopLoiTinhThat_MoiCamBien_MoiKichBan()
    {
        var times = Enumerable.Range(0, 96).Select(i => Sc.Start + TimeSpan.FromMinutes(5 * i)).ToList();
        var checkedValues = 0;
        foreach (var s in VwModel.Sensors)
            foreach (var g in s.Signals)
            {
                var (cal, zero, p) = Server(s, g);
                foreach (var t in times)
                {
                    var r = VwModel.Read(Sc, g, t);
                    var mine = VwModel.Forward(g, r.Hz, r.Celsius);
                    var server = EngineeringMethods.Compute(s.Method, cal, zero, p, new MethodInput(r.Hz, r.Celsius));
                    if (mine is null) { Assert.Null(server.Value); continue; }
                    Assert.True(server.Value is { } v && Math.Abs(v - mine.Value) <= 1e-9 * Math.Max(1, Math.Abs(v)), $"{g.Output} {t:HH:mm}: giả lập {mine} ≠ máy chủ {server.Value} ({server.Reason})");
                    // làm tròn 0,1 Hz của thiết bị chỉ lệch rất nhỏ so với giá trị chọn trước
                    // (0,1 Hz; 0,1 °C với VW-RTU – strain gauge 12,2 µε/°C nên lệch tới ~1 µε là đúng vật lý)
                    Assert.True(Math.Abs(mine.Value - r.Target) <= Math.Max(0.1 * g.Drift, 0.05) + 0.01 * Math.Abs(r.Target), $"{g.Output}: {mine} so với mục tiêu {r.Target}");
                    checkedValues++;
                }
                // không làm tròn: tính ngược rồi tính xuôi ra đúng giá trị mục tiêu
                var e = VwModel.Engineering(Sc, g, Sc.Start); var tc = VwModel.Temperature(Sc, g, Sc.Start);
                Assert.Equal(e, VwModel.Forward(g, Math.Sqrt(VwModel.InvertDigit(g, e, tc) * 1000), tc)!.Value, 6);
            }
        Assert.True(checkedValues > 14000);
    }

    [Fact]
    public void KichBan_VuotNguong_TangDan_DutDay_LoiNhiet()
    {
        var pz = VwModel.Signals.Single(s => s.Output == VwScenario.AlarmSensor);
        Assert.True(VwModel.Forward(pz, VwModel.Read(Sc, pz, Sc.Alarm.From + TimeSpan.FromMinutes(5)).Hz, 25) > pz.Thresholds!.Value.R);
        Assert.True(VwModel.Engineering(Sc, pz, Sc.Start) < pz.Thresholds!.Value.Y);
        var ep = VwModel.Signals.Single(s => s.Output == VwScenario.RampSensor);
        var mid = Sc.Ramp.From + (Sc.Ramp.To - Sc.Ramp.From) / 2;
        var top = VwModel.Engineering(Sc, ep, mid);
        Assert.InRange(top, ep.Thresholds!.Value.O, ep.Thresholds!.Value.R);
        Assert.Null(VwModel.Read(Sc, VwModel.Signals.Single(s => s.Output == VwScenario.LossSensor), Sc.Loss.From).Hz);
        var sg = VwModel.Signals.Single(s => s.Output == VwScenario.TempFaultSensor);
        var bad = VwModel.Read(Sc, sg, Sc.TempFault.From);
        Assert.Null(bad.Celsius);
        Assert.Null(VwModel.Forward(sg, bad.Hz, bad.Celsius));                                                        // không tự gán nhiệt độ
        // không cảm biến nào khác chạm ngưỡng; tần số luôn dương, trong dải dây rung thông dụng
        foreach (var g in VwModel.Signals)
            foreach (var t in Enumerable.Range(0, 96).Select(i => Sc.Start + TimeSpan.FromMinutes(5 * i)))
            {
                var r = VwModel.Read(Sc, g, t);
                if (r.Hz is { } hz) Assert.InRange(hz, 400, 6000);
            }
        // chạy ngắn (1 giờ): mọi sự kiện nằm trong lần chạy, kết thúc trước giờ dừng ≥ 5 phút
        var s1 = new VwScenario(Sc.Start, TimeSpan.FromHours(1));
        foreach (var (a, b) in new[] { s1.Alarm, s1.Outage, s1.Loss, s1.TempFault, s1.Ramp })
        {
            Assert.True(a >= s1.Start && b <= s1.End - TimeSpan.FromMinutes(5), $"{a:HH:mm}–{b:HH:mm}");
            Assert.True(b - a >= TimeSpan.FromMinutes(10));
        }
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
