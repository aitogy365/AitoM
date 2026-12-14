using AitoMonitoring.Domain.Engineering;
using AitoMonitoring.Domain.Setup;
using AitoMonitoring.GiaLap;

namespace AitoMonitoring.UnitTests.Setup;

/// <summary>
/// DỰ ÁN MẪU 5 LỖ KHOAN (chủ dự án 04/12/2026): 5 lỗ sâu 30 m cách nhau 5 m, mỗi lỗ 3 piezometer + 1 extensometer + 1 nhiệt kế (25 kênh, 2 DCT20S).
/// (1) bố trí + khai đúng thư viện thiết lập; (2) công thức tự cài (đáp án) = lõi tính thật của máy chủ; (3) số liệu theo đúng quy luật cố kết đã mô tả.
/// </summary>
public sealed class GiaLapLoKhoanTests
{
    private static readonly DateTimeOffset Start = LkModel.DefaultStart;
    private static readonly LkModel.Scenario Sc = new(Start, Start.AddDays(94));
    private static VwSignal Sig(string name) => LkModel.Signals.Single(s => s.Sensor == name);
    private static double Value(string name, double day)
    {
        var g = Sig(name); var t = Start.AddDays(day); var r = LkModel.Read(Sc, g, t);
        return VwModel.Forward(g, r.Hz, r.Celsius)!.Value;
    }

    [Fact]
    public void BoTri_5LoKhoan_Cach5m_MoiLo5CamBien_2Datalogger()
    {
        Assert.Equal(25, LkModel.Sensors.Count);
        Assert.Equal(25, LkModel.Signals.Count);
        Assert.Equal(25, LkModel.Signals.Select(s => (s.Logger, s.Channel)).Distinct().Count());
        Assert.All(LkModel.Signals, s => { Assert.InRange(s.Logger, 1, LkModel.Loggers); Assert.InRange(s.Channel, 1, LkModel.ChannelsPerLogger); });
        Assert.All(Enumerable.Range(1, LkModel.Loggers), l => Assert.Equal(14, LkModel.LoggerSerial(l).Length)); // DCT20S: SN đúng 14 ký tự
        Assert.DoesNotContain(Enumerable.Range(1, LkModel.Loggers).Select(LkModel.LoggerSerial), s => Enumerable.Range(1, DemoModel.Loggers).Select(DemoModel.LoggerSerial).Contains(s));
        for (var h = 1; h <= LkModel.Holes; h++)
        {
            var ps = LkModel.Places.Values.Where(p => p.Hole == h).ToList();
            Assert.Equal(5, ps.Count);
            Assert.Equal(3, ps.Count(p => p.Kind == "PZ")); Assert.Single(ps, p => p.Kind == "LS"); Assert.Single(ps, p => p.Kind == "NK");
            Assert.All(ps, p => Assert.InRange(p.Depth, 0, LkModel.HoleDepth));
            Assert.Single(ps.Select(p => (p.Lat, p.Lon)).Distinct());
        }
        // khoảng cách giữa hai lỗ liền nhau trên thực địa = 5 m
        for (var h = 1; h < LkModel.Holes; h++)
        {
            var a = LkModel.Places.Values.First(p => p.Hole == h); var b = LkModel.Places.Values.First(p => p.Hole == h + 1);
            var dx = (b.Lon - a.Lon) * 111320.0 * Math.Cos(a.Lat * Math.PI / 180); var dy = (b.Lat - a.Lat) * 111320.0;
            Assert.InRange(Math.Sqrt(dx * dx + dy * dy), 4.95, 5.05);
        }
    }

    [Fact]
    public void KhaiBao_DungThuVienThietLap_KeCaNguong_VaDuLieuDo()
    {
        foreach (var s in LkModel.Sensors)
        {
            var type = Assert.Single(SetupLibrary.SensorTypes, t => t.Code == s.SensorType);
            Assert.Contains(s.Method, type.Methods);
            var q = Assert.Single(type.Quantities, x => x.Code == s.Quantity);
            Assert.Contains(s.Unit, q.Units);
            foreach (var g in s.Signals)
            {
                Assert.Contains(type.Signals, x => x.Code == g.Code);
                var (cal, zero, p) = Server(s, g);
                Assert.Empty(EngineeringMethods.Validate(s.Method, cal, zero, p));
                if (g.Thresholds is { } th) Assert.Null(SetupLibrary.Thresholds(">", th.Y, th.O, th.R).Error);
            }
            var kind = LkModel.Places[s.Name].Kind;
            if (kind != "NK") Assert.Contains(kind == "PZ" ? "PORE_WATER_PRESSURE" : "SETTLEMENT", QuantityTerms.Suggest(s.SensorType));
        }
    }

    [Fact]
    public void CongThucGiaLap_KhopLoiTinhThat_VaGanGiaTriChon()
    {
        var n = 0;
        foreach (var s in LkModel.Sensors)
            foreach (var g in s.Signals)
            {
                var (cal, zero, p) = Server(s, g);
                foreach (var t in Enumerable.Range(0, 120).Select(i => Start.AddHours(i * 23 + 1)))
                {
                    var r = LkModel.Read(Sc, g, t);
                    if (r.Hz is null) continue;
                    Assert.InRange(r.Hz.Value, 400, 6000);
                    var mine = VwModel.Forward(g, r.Hz, r.Celsius)!.Value;
                    var server = EngineeringMethods.Compute(s.Method, cal, zero, p, new MethodInput(r.Hz, r.Celsius));
                    Assert.True(server.Value is { } v && Math.Abs(v - mine) <= 1e-6 * Math.Max(1, Math.Abs(v)), $"{g.Output} {t:yyyy-MM-dd HH}: giả lập {mine} ≠ máy chủ {server.Value} ({server.Reason})");
                    Assert.True(Math.Abs(mine - r.Target) <= 0.05, $"{g.Output} {t:yyyy-MM-dd HH}: {mine} so với mục tiêu {r.Target}");
                    n++;
                }
            }
        Assert.True(n > 2900);
    }

    [Fact]
    public void CoKet_ApLucThangDuTangKhiDap_RoiTieuTan_LunTangDan()
    {
        // trước khi đắp: thủy tĩnh (± mùa) – sâu hơn áp lực lớn hơn
        Assert.InRange(Value("LK3-PZ08", 1), 60, 75);
        Assert.True(Value("LK3-PZ24", 1) > Value("LK3-PZ16", 1) + 70);
        // cuối đợt 2 (ngày 43) lỗ giữa vượt ngưỡng vàng; ~3 tháng sau đã tiêu tán dưới ngưỡng vàng
        foreach (var z in new[] { "08", "16", "24" })
        {
            var th = Sig($"LK3-PZ{z}").Thresholds!.Value;
            Assert.True(Value($"LK3-PZ{z}", 43) > th.Y, $"LK3-PZ{z} ngày 43");
            Assert.True(Value($"LK3-PZ{z}", 94) < th.Y, $"LK3-PZ{z} ngày 94");
            Assert.True(Value($"LK3-PZ{z}", 43) < th.R, $"LK3-PZ{z} không lên đỏ");
        }
        // càng sâu tiêu tán càng chậm: phần thặng dư còn lại ở 24 m > 8 m (ngày 70)
        double Ex(string z, double d) => Value($"LK3-PZ{z}", d) - LkModel.U0(double.Parse(z), LkModel.WaterDepth(Start.AddDays(d)));
        Assert.True(Ex("24", 70) / LkModel.Excess(24, 1) > Ex("08", 70) / LkModel.Excess(8, 1));
        // lún: 0 trước đắp, tăng đơn điệu theo ngày, lỗ giữa lớn nhất, chưa tới ngưỡng vàng ở ngày 94
        Assert.InRange(Value("LK3-LS30", 1), -0.3, 0.3);
        var daily = Enumerable.Range(0, 95).Select(d => Value("LK3-LS30", d)).ToList();
        Assert.All(daily.Zip(daily.Skip(1)), x => Assert.True(x.Second >= x.First - 0.3));
        Assert.InRange(daily[^1], 60, 95);
        Assert.True(Value("LK3-LS30", 94) > Value("LK2-LS30", 94) && Value("LK2-LS30", 94) > Value("LK1-LS30", 94));
        Assert.True(Value("LK3-LS30", 94) < Sig("LK3-LS30").Thresholds!.Value.Y);
        // nhiệt độ đất 15 m gần như không đổi
        Assert.InRange(Value("LK1-NK15", 10), 25.0, 26.0);
        Assert.InRange(Math.Abs(Value("LK1-NK15", 90) - Value("LK1-NK15", 10)), 0, 0.3);
    }

    [Fact]
    public void DutDay_LK4PZ16_KhongCoSo_ChiTrong2Ngay()
    {
        var g = Sig(LkModel.WireBreakSensor);
        Assert.Null(LkModel.Read(Sc, g, Start.AddDays(50.5)).Hz);
        Assert.NotNull(LkModel.Read(Sc, g, Start.AddDays(52.1)).Hz);
        Assert.NotNull(LkModel.Read(Sc, Sig("LK4-PZ08"), Start.AddDays(50.5)).Hz);
        var site = new LoKhoanSite(Sc);
        Assert.Equal(9, site.Rows(2, Start.AddDays(50.5))!.Count);
        Assert.Equal(15, site.Rows(1, Start.AddDays(50.5))!.Count);
    }

    private static (Calibration Cal, ZeroReading? Zero, FormulaParameters P) Server(VwSensor s, VwSignal g)
    {
        var type = SetupLibrary.SensorTypes.Single(t => t.Code == s.SensorType);
        var q = type.Quantities.Single(x => x.Code == s.Quantity);
        var info = EngineeringMethods.Find(s.Method)!;
        var exec = EngineeringMethods.Resolve(s.Method);
        var coef = SetupLibrary.FullCoefficients(s.Method, g.Coef, null, null);
        var tc = EngineeringMethods.TemperatureOptional(exec) && coef.ContainsKey(info.TemperatureCoefficient);
        var output = info.Outputs.Contains(q.Output) ? q.Output : OutputKinds.Value;
        var zero = info.RequiresZero && g.R0 is { } r0 ? new ZeroReading(r0, g.T0) : null;
        return (new Calibration(coef, s.Unit), zero, new FormulaParameters(output, tc));
    }
}
