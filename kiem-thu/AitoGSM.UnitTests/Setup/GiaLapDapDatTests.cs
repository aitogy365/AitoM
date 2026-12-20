using AitoGSM.Domain.Engineering;
using AitoGSM.Domain.Setup;
using AitoGSM.GiaLap;
using AitoGSM.Infrastructure.Drawing;

namespace AitoGSM.UnitTests.Setup;

/// <summary>
/// BỘ SỐ LIỆU GIẢ LẬP ĐẬP ĐẤT 150 VW (chủ dự án duyệt 20/12/2026 – tai-lieu/gia-lap-dap-dat/THIET-KE.md):
/// (1) bố trí 150 đầu đo / 139 điểm / 153 kênh / 11 DCT20S, đủ 20 thuật ngữ; (2) khai đúng thư viện thiết lập; (3) công thức tự cài (đáp án) = lõi tính
/// thật của máy chủ (kể cả chuỗi nghiêng cộng dồn); (4) vị trí hợp lý trong thân đập / nền; (5) 7 bản vẽ DXF đọc được bằng bộ đổi của máy chủ, cảm biến nằm
/// trong khung bản vẽ, đúng số cảm biến từng mặt cắt; (6) kịch bản và không cảnh báo nhầm.
/// </summary>
public sealed class GiaLapDapDatTests
{
    private static readonly DateTimeOffset Start = DapDatModel.DefaultStart;
    private static readonly DateTimeOffset Live = Start.AddDays(30);
    private static readonly DapDatModel.Scenario Sc = new(Start, Live);
    private static VwSignal Sig(string output) => DapDatModel.Signals.Single(s => s.Output == output);
    private static int HeadsOf(IEnumerable<string> names) => names.Sum(n => DapDatModel.Sensors.Single(s => s.Name == n) is var s && s.SensorType == "VW_TILTMETER_2" ? 1 : s.Signals.Count);

    [Fact]
    public void BoTri_150DauDo_139Diem_153Kenh_11Datalogger_Du20ThuatNgu()
    {
        Assert.Equal(139, DapDatModel.Sensors.Count);
        Assert.Equal(153, DapDatModel.Signals.Count);
        Assert.Equal(150, DapDatModel.Transducers);
        Assert.Equal(DapDatModel.Sensors.Count, DapDatModel.Sensors.Select(s => s.Name).Distinct().Count());
        Assert.Equal(153, DapDatModel.Signals.Select(s => (s.Logger, s.Channel)).Distinct().Count());
        Assert.All(DapDatModel.Signals, s => { Assert.InRange(s.Logger, 1, DapDatModel.Loggers); Assert.InRange(s.Channel, 1, DapDatModel.ChannelsPerLogger); });
        Assert.All(DapDatModel.Sensors, s => Assert.Single(s.Signals.Select(g => g.Logger).Distinct()));
        int[] perLogger = [12, 16, 13, 16, 16, 16, 16, 12, 11, 13, 12];
        Assert.Equal(perLogger, Enumerable.Range(1, 11).Select(l => DapDatModel.OnLogger(l).Count()));
        // số serial DCT20S 14 ký tự, không trùng các dự án mẫu khác (cùng máy thu thập GIA-LAP-DEMO)
        var others = Enumerable.Range(1, DemoModel.Loggers).Select(DemoModel.LoggerSerial).Concat(Enumerable.Range(1, LkModel.Loggers).Select(LkModel.LoggerSerial)).ToHashSet();
        Assert.All(Enumerable.Range(1, 11).Select(DapDatModel.LoggerSerial), s => { Assert.Equal(14, s.Length); Assert.DoesNotContain(s, others); });
        // đủ 20 thuật ngữ «Dữ liệu đo», đúng số đầu đo theo thiết kế mục 5
        var byTerm = DapDatModel.Places.GroupBy(kv => kv.Value.Term).ToDictionary(g => g.Key, g => HeadsOf(g.Select(kv => kv.Key)));
        var want = new Dictionary<string, int>
        {
            ["RESERVOIR_WATER_LEVEL"] = 2, ["TAILWATER_LEVEL"] = 2, ["GROUNDWATER_LEVEL"] = 9, ["PHREATIC_LINE"] = 16, ["ABUTMENT_SEEPAGE"] = 10, ["FOUNDATION_SEEPAGE"] = 9,
            ["PORE_WATER_PRESSURE"] = 25, ["UPLIFT_PRESSURE"] = 4, ["WATER_FLOW"] = 4, ["JOINT_DISPLACEMENT"] = 6, ["DAM_DISPLACEMENT"] = 4, ["CONCRETE_STRESS"] = 5,
            ["REINFORCEMENT_STRESS"] = 5, ["HYDRODYNAMIC_PRESSURE"] = 2, ["EARTH_PRESSURE"] = 13, ["SETTLEMENT"] = 13, ["CONCRETE_TEMPERATURE"] = 6, ["INCLINOMETER"] = 6,
            ["TILT"] = 3, ["ROCK_DEFORMATION"] = 6,
        };
        Assert.Equal(want.OrderBy(x => x.Key), byTerm.OrderBy(x => x.Key));
        Assert.All(want.Keys, k => Assert.NotNull(QuantityTerms.Find(k)));
    }

    [Fact]
    public void KhaiBao_DungThuVienThietLap_KeCaNguong_VaThuatNguGoiY()
    {
        foreach (var s in DapDatModel.Sensors)
        {
            var type = Assert.Single(SetupLibrary.SensorTypes, t => t.Code == s.SensorType);
            Assert.Contains(s.Method, type.Methods);
            var q = Assert.Single(type.Quantities, x => x.Code == s.Quantity);
            Assert.Contains(s.Unit, q.Units);
            Assert.Equal(type.Signals.Select(x => x.Code), s.Signals.Select(x => x.Code));
            Assert.Contains(DapDatModel.Places[s.Name].Term, QuantityTerms.Suggest(s.SensorType));
            foreach (var g in s.Signals)
            {
                var (cal, zero, p) = Server(s, g, asPressure: s.Quantity == "HEAD"); // mực nước: máy chủ thêm cao độ đầu đo khi thiết lập (như Thác Bạc)
                Assert.Empty(EngineeringMethods.Validate(s.Method, cal, zero, p));
                Assert.Equal(p.TemperatureCorrection, g.UsesTemperature);
                if (g.Thresholds is { } th) Assert.Null(SetupLibrary.Thresholds(">", th.Y, th.O, th.R).Error);
            }
        }
        Assert.Equal((43.0, 43.8, 44.6), Sig("MNH-01").Thresholds);
        Assert.True(DapDatModel.Signals.Count(g => g.Thresholds is not null) > 100);
    }

    [Fact]
    public void CongThucGiaLap_KhopLoiTinhThat_MoiDauDo_KeCaChuoiNghiengCongDon()
    {
        var n = 0;
        var marks = Enumerable.Range(0, 70).Select(i => Start.AddHours(i * 11 + 0.25)).ToList();
        foreach (var s in DapDatModel.Sensors)
        {
            var head = s.Quantity == "HEAD";
            foreach (var t in marks)
            {
                var rows = s.Signals.Select(g => DapDatModel.Read(Sc, g, t)).ToList();
                if (rows.Any(r => r.Hz is null)) continue;
                var sent = rows.ToDictionary(r => r.Signal.Output, r => (r.Hz, r.Celsius));
                foreach (var r in rows)
                {
                    var g = r.Signal;
                    Assert.InRange(r.Hz!.Value, 400, 6000);
                    var (cal, zero, p) = Server(s, g, asPressure: head);
                    var extras = s.Method == "VW_IPI_CUMULATIVE"
                        ? rows.Where(x => string.CompareOrdinal(x.Signal.Code, g.Code) < 0).Select(x => new ExtraInput(x.Signal.Code, x.Hz, x.Celsius,
                            SetupLibrary.FullCoefficients(s.Method, x.Signal.Coef, null, null), new ZeroReading(x.Signal.R0!.Value, x.Signal.T0))).ToList()
                        : null;
                    var server = EngineeringMethods.Compute(s.Method, cal, zero, p, new MethodInput(r.Hz, r.Celsius, Extras: extras));
                    var sv = server.Value * (s.Unit == "L/s" ? 1000 : 1); // lõi tính đập tràn trả m³/s
                    var mine = head ? VwModel.Forward(g, r.Hz, r.Celsius) : DapDatModel.Expected(g, sent);
                    Assert.True(sv is { } v && mine is { } m && Math.Abs(v - m) <= 1e-6 * Math.Max(1, Math.Abs(v)), $"{g.Output} {t:MM-dd HH:mm}: giả lập {mine} ≠ máy chủ {server.Value} ({server.Reason})");
                    // làm tròn 0,1 Hz / 0,01 °C chỉ lệch nhỏ so với giá trị chọn trước
                    var target = head ? (r.Target - g.Coef["H"]) * 9.80665 : r.Target;
                    var step = Math.Abs((VwModel.Forward(g, r.Hz + 0.1, r.Celsius) ?? 0) - (VwModel.Forward(g, r.Hz, r.Celsius) ?? 0));
                    Assert.True(Math.Abs(mine!.Value - target) <= step * s.Signals.Count + 0.05 + 0.002 * Math.Abs(target), $"{g.Output} {t:MM-dd HH:mm}: {mine} so với mục tiêu {target}");
                    n++;
                }
            }
        }
        Assert.True(n > 9000, $"{n}");
        // mực nước hồ: đáp án (m) = cao độ đầu đo + P/γ ≈ mực nước hồ mô hình
        var mnh = DapDatModel.Read(Sc, Sig("MNH-01"), Start.AddDays(7.6));
        Assert.InRange(DapDatModel.Expected(Sig("MNH-01"), new Dictionary<string, (double?, double?)> { ["MNH-01"] = (mnh.Hz, mnh.Celsius) })!.Value, 43.9, 44.1);
    }

    [Fact]
    public void ViTri_HopLy_TrongThanDap_LoiSet_Nen_DungKhuVuc()
    {
        foreach (var (name, p) in DapDatModel.Places)
        {
            var zg = p.Section > 0 ? DapDatModel.Ground(DapDatModel.SectionChainage[p.Section]) : DapDatModel.Ground(p.Ch);
            switch (p.Kind)
            {
                case "PZ" or "EP" or "LS" or "DBH" or "PZTL":
                    Assert.True(p.Z >= zg && p.Z < DapDatModel.Surface(p.Off) - 1, $"{name}: ({p.Off}; {p.Z}) phải nằm trong thân đập (đáy {zg})");
                    if (p.Kind == "PZ") Assert.True(Math.Abs(p.Off) < DapDatModel.CoreHalf(p.Z), $"{name}: áp kế lõi phải nằm trong lõi sét");
                    if (p.Kind == "DBH") Assert.True(p.Off > DapDatModel.CoreHalf(p.Z), $"{name}: đường bão hòa đo ở vỏ hạ lưu");
                    if (p.Kind == "PZTL") Assert.True(p.Off < -DapDatModel.CoreHalf(p.Z), $"{name}: vỏ thượng lưu");
                    break;
                case "TN": Assert.True(p.Z < zg, $"{name}: thấm nền phải dưới mặt nền {zg}"); break;
                case "TV": Assert.True(p.Ch is < 100 or > 500 && p.Z < DapDatModel.Ground(p.Ch) - 5, $"{name}: thấm vai ở hai vai, sâu dưới mặt đất"); break;
                case "IN": Assert.True(p.Heads.Min() < zg && p.Heads.Max() < p.Z && DapDatModel.Surface(p.Off) == p.Z, $"{name}: chuỗi nghiêng từ cơ xuống nền"); break;
                case "BD": Assert.True(p.Heads.All(h => h < p.Z), name); break;
                case "EPC" or "SGC" or "CTC" or "KNC" or "NKC": Assert.InRange(p.Z, 27, 29.8); Assert.Equal(1, p.Section); break;
                case "MNH": Assert.True(p.Off < DapDatModel.Toes(zg).Up && p.Z < DapDatModel.Mnc, name); break;
                case "Q": Assert.True(p.Off > DapDatModel.Toes(DapDatModel.Ground(p.Ch)).Down, name); break;
                case "GN": Assert.True(p.Off > DapDatModel.Toes(DapDatModel.Ground(p.Ch)).Down && p.Z < DapDatModel.Terrain(p.Ch, p.Off) - 10, name); break;
            }
            if (p.Area.StartsWith("MC", StringComparison.Ordinal)) Assert.Equal(p.Area, $"MC{p.Section}");
            if (p.Area == "TR") Assert.InRange(p.Ch, 610, 650);
        }
        // tọa độ mặt bằng: K0+000 đúng gốc, tim đập phương vị 60°, 600 m
        Assert.Equal((DapDatModel.E0, DapDatModel.N0), DapDatModel.PlanXY(0, 0));
        var (e, n) = DapDatModel.PlanXY(600, 0);
        Assert.Equal(600, Math.Round(Math.Sqrt((e - DapDatModel.E0) * (e - DapDatModel.E0) + (n - DapDatModel.N0) * (n - DapDatModel.N0)), 3));
        Assert.Equal(60, Math.Round(Math.Atan2(e - DapDatModel.E0, n - DapDatModel.N0) * 180 / Math.PI, 3));
    }

    [Fact]
    public void BanVe_7Ban_DocDuocBangBoDoiMayChu_CamBienTrongKhung_DungSoLuong()
    {
        var sheets = DdBanVe.All();
        Assert.Equal(["TMB-01", "MCD-T1", "MC-1", "MC-2", "MC-3", "MC-4", "MC-5"], sheets.Select(s => s.Code));
        Assert.Equal(["TMB", "MCD", "MCN", "MCN", "MCN", "MCN", "MCN"], sheets.Select(s => s.Group));
        var want = new Dictionary<string, int> { ["MCD-T1"] = 38, ["MC-1"] = 23, ["MC-2"] = 16, ["MC-3"] = 33, ["MC-4"] = 16, ["MC-5"] = 10 };
        foreach (var sh in sheets)
        {
            var file = Path.Combine(Path.GetTempPath(), $"dd-{Guid.NewGuid():N}.dxf");
            try
            {
                File.WriteAllText(file, sh.Dxf);
                var res = DrawingConverter.Convert(file, dxf: true);
                Assert.Equal(1.0, res.UnitToMetre);
                Assert.True(res.Vector.Items.Count > 20, $"{sh.Code}: {res.Vector.Items.Count} đối tượng");
                Assert.True(res.Vector.Items.Any(i => i.Kind == "T" && i.Text!.Contains("GIẢ ĐỊNH", StringComparison.Ordinal)), // chữ tiếng Việt giữ nguyên
                    $"{sh.Code}: {string.Join(" | ", res.Vector.Items.Where(i => i.Kind == "T").Take(5).Select(i => i.Text))}");
                Assert.True(res.Vector.Layers.Count >= 8, $"{sh.Code}: {res.Vector.Layers.Count} lớp: {string.Join(", ", res.Vector.Layers.Select(l => l.Name))}");
                var bb = res.Vector.Bbox;
                if (sh.Group == "TMB")
                {
                    Assert.Empty(sh.Placements);       // mặt bằng: cảm biến tự đặt theo tọa độ VN-2000
                    Assert.Equal("EPSG:5899", sh.CrsId);
                    foreach (var p in DapDatModel.Places.Values)
                    {
                        var (x, y) = DapDatModel.PlanXY(p.Ch, p.Off);
                        Assert.True(x > bb[0] && x < bb[2] && y > bb[1] && y < bb[3], $"TMB-01: điểm ({p.Ch}; {p.Off}) ngoài khung bản vẽ");
                    }
                    continue;
                }
                Assert.Equal(want[sh.Code], HeadsOf(sh.Placements.Keys));
                foreach (var (name, xy) in sh.Placements)
                    Assert.True(xy[0] > bb[0] && xy[0] < bb[2] && xy[1] > bb[1] && xy[1] < bb[3], $"{sh.Code}: {name} ({xy[0]}; {xy[1]}) ngoài khung [{string.Join("; ", bb)}]");
                if (sh.Group == "MCN") { Assert.Equal("RIGHT", sh.ViewDir); Assert.NotNull(sh.Chainage); Assert.Equal(DapDatModel.SectionChainage[int.Parse(sh.Code[3..])], AitoGSM.Domain.Drawing.DrawingSet.ParseChainage(sh.Chainage)); }
            }
            finally { File.Delete(file); }
        }
        // mỗi cảm biến mặt cắt ngang có trên đúng mặt cắt của nó; MNH trên MC-1, MHL-01 trên MC-3
        var onMcn = sheets.Where(s => s.Group == "MCN").SelectMany(s => s.Placements.Keys).ToList();
        Assert.Equal(onMcn.Count, onMcn.Distinct().Count());
        Assert.Contains("MNH-01", sheets.Single(s => s.Code == "MC-1").Placements.Keys);
        Assert.Contains("MHL-01", sheets.Single(s => s.Code == "MC-3").Placements.Keys);
        // đường cắt tự sinh trên TMB tại lý trình mặt cắt nằm vuông góc tim đập, cắt qua đúng cảm biến của mặt cắt đó
        var line = new[] { DapDatModel.PlanXY(0, 0), DapDatModel.PlanXY(DdBanVe.LineEnd, 0) };
        var cut = AitoGSM.Domain.Drawing.DrawingSet.SectionLine(line, 0, 300, DdBanVe.SectionHalfWidth)!.Value;
        var (ex, ey) = DapDatModel.PlanXY(300, 42);
        var (ax, ay, bx, by) = (cut.A.X, cut.A.Y, cut.B.X, cut.B.Y);
        Assert.True(Math.Abs((bx - ax) * (ey - ay) - (by - ay) * (ex - ax)) / Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay)) < 0.01); // tọa độ làm tròn mm
        Assert.True(Math.Sqrt((ex - bx) * (ex - bx) + (ey - by) * (ey - by)) < Math.Sqrt((ex - ax) * (ex - ax) + (ey - ay) * (ey - ay)), "đầu B của đường cắt ở phía hạ lưu");
    }

    [Fact]
    public void MoHinh_Lu_ApLucThamTheoMucNuoc_LunTangDan_BeTongTheoNhiet()
    {
        double V(string o, double day)
        {
            var g = Sig(o); var t = Start.AddDays(day);
            var sent = DapDatModel.Signals.Where(x => x.Sensor == g.Sensor).Select(x => DapDatModel.Read(Sc, x, t)).ToDictionary(r => r.Signal.Output, r => (r.Hz, r.Celsius));
            return DapDatModel.Expected(g, sent)!.Value;
        }
        Assert.InRange(DapDatModel.Reservoir(Start.AddDays(7.6)), 43.95, 44.05);
        Assert.InRange(DapDatModel.Reservoir(Start.AddDays(30)), 41.4, 41.6);   // hạ ~3 cm/ngày sau lũ
        Assert.True(DapDatModel.SpillHead(Start.AddDays(7.6)) > 1.9 && DapDatModel.SpillHead(Start.AddDays(2)) == 0);
        Assert.InRange(DapDatModel.Tail(Start.AddDays(7.6)), 15.5, 16.5);
        // áp lực thấm: vỏ thượng lưu đáp ứng nhanh hơn lõi; lõi giảm dần từ thượng lưu sang hạ lưu
        Assert.True(V("MC3-PZ10", 8) - V("MC3-PZ10", 3) > 15);
        Assert.True(V("MC3-PZ01", 17) > V("MC3-PZ02", 17) && V("MC3-PZ02", 17) > V("MC3-PZ03", 17));
        Assert.True(V("MC3-DBH01", 17) > V("MC3-DBH04", 17));
        Assert.True(V("MC3-TN01", 17) > V("MC3-TN03", 17) + 50);
        Assert.True(V("TR-AD01", 7.6) > V("TR-AD01", 2) + 15);
        Assert.All(new[] { "TR-AD01", "TR-AD02" }, n => Assert.True(V(n, 7.6) > Sig(n).Thresholds!.Value.Y && V(n, 2) < Sig(n).Thresholds!.Value.Y, $"{n}: lũ vượt vàng (kiem-tra-dap-dat)"));
        // lún tăng dần, giữa thân lớn hơn đáy; mặt cắt cao lún nhiều hơn mặt cắt thấp
        Assert.True(V("MC3-LS02", 29) > V("MC3-LS02", 1) + 3);
        Assert.True(V("MC3-LS02", 20) > V("MC3-LS01", 20));
        Assert.True(V("MC3-LS02", 20) > V("MC1-LS01", 20));
        // chuỗi nghiêng cộng dồn: đoạn trên ≥ đoạn dưới; bê tông tràn dao động ngày đêm rõ hơn cống
        Assert.True(V("MC3-IN-S4", 10) > V("MC3-IN-S3", 10) && V("MC3-IN-S3", 10) > V("MC3-IN-S1", 10));
        double Swing(string o) { var xs = Enumerable.Range(0, 24).Select(h => V(o, 25 + h / 24.0)).ToList(); return xs.Max() - xs.Min(); }
        Assert.True(Swing("TR-NK01") > 3 && Swing("CG-NK02") < 1.5);
        Assert.True(Swing("TR-KN01") > 0.1);
    }

    [Fact]
    public void KichBan_DutDay_KetSo_VuotNguongThuBa_MatKetNoi_XuThe_KhongCanhBaoNham()
    {
        Assert.Null(DapDatModel.Read(Sc, Sig(DapDatModel.WireBreakSensor), Start.AddDays(16)).Hz);
        Assert.NotNull(DapDatModel.Read(Sc, Sig(DapDatModel.WireBreakSensor), Start.AddDays(17.1)).Hz);
        Assert.Equal(DapDatModel.Read(Sc, Sig(DapDatModel.StuckSensor), Start.AddDays(20.3)).Hz, DapDatModel.Read(Sc, Sig(DapDatModel.StuckSensor), Start.AddDays(21.7)).Hz);
        Assert.NotEqual(DapDatModel.Read(Sc, Sig(DapDatModel.StuckSensor), Start.AddDays(20.3)).Hz, DapDatModel.Read(Sc, Sig(DapDatModel.StuckSensor), Start.AddDays(29)).Hz);
        var site = new DapDatSite(Sc);
        Assert.Equal(15, site.Rows(7, Start.AddDays(16))!.Count);   // DL-07 có MC4-DBH02 đứt dây
        // thứ Ba đầu tiên sau khi chạy thật (22/12/2026), 11:00 → MC3-PZ05 giữa vàng và cam
        var tue = new DateTimeOffset(2026, 12, 22, 11, 0, 0, TimeSpan.FromHours(7));
        var pz = Sig(DapDatModel.AlarmSensor); var th = pz.Thresholds!.Value;
        Assert.InRange(DapDatModel.Target(Sc, pz, tue), th.Y, th.O);
        Assert.True(DapDatModel.Target(Sc, pz, tue.AddHours(-3)) < th.Y);
        Assert.True(Sc.InOutage(7, new DateTimeOffset(2027, 1, 3, 3, 0, 0, TimeSpan.FromHours(7))));
        Assert.False(Sc.InOutage(7, new DateTimeOffset(2027, 1, 10, 3, 0, 0, TimeSpan.FromHours(7))));
        Assert.False(Sc.InOutage(6, new DateTimeOffset(2027, 1, 3, 3, 0, 0, TimeSpan.FromHours(7))));
        var q = Sig(DapDatModel.TrendSensor);
        Assert.True(DapDatModel.Target(Sc, q, Live.AddDays(40)) > q.Thresholds!.Value.Y);
        Assert.True(DapDatModel.Target(Sc, q, Live.AddDays(5)) < q.Thresholds!.Value.Y);
        // không cảnh báo nhầm: 25 ngày chạy thật (mỗi 3 giờ), mọi cảm biến có ngưỡng ngoài kịch bản đều dưới ngưỡng vàng; tần số trong dải dây rung
        foreach (var g in DapDatModel.Signals)
            foreach (var t in Enumerable.Range(0, 200).Select(i => Live.AddHours(3 * i + 0.5)))
            {
                var r = DapDatModel.Read(Sc, g, t);
                if (r.Hz is { } hz) Assert.InRange(hz, 400, 6000);
                if (g.Thresholds is { } t0 && g.Sensor is not (DapDatModel.AlarmSensor or DapDatModel.TrendSensor))
                    Assert.True(r.Target < t0.Y, $"{g.Output} {t:MM-dd HH}: {r.Target} ≥ vàng {t0.Y}");
            }
    }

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
