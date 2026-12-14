using AitoMonitoring.Domain.Engineering;
using AitoMonitoring.Domain.Setup;
using M = AitoMonitoring.Domain.Engineering.EngineeringMethods;

namespace AitoMonitoring.UnitTests.Engineering;

/// <summary>
/// Công thức THEO HÃNG (QĐ chủ dự án 25/11/2026 "chốt theo ★"). Ca "ví dụ hãng" dùng ĐÚNG số trong tài liệu chủ dự án gửi (rfcode/LT.rar, gintec.rar):
/// phiếu hiệu chuẩn ACE 1510/1240/1010, Calibration Record ACE 4490MS, sổ tay Geokon 4800/4400/4430/4200, tài liệu Geositter PZ/ald/BF.
/// GINTEC không có ví dụ số trong tài liệu → hệ số HƯ CẤU, kiểm theo công thức tính tay.
/// </summary>
public sealed class BrandFormulaTests
{
    private static Calibration Cal(string unit, params (string K, double V)[] c) => new(c.ToDictionary(x => x.K, x => x.V), unit);
    private static double Hz(double digit) => Math.Sqrt(digit * 1000);
    private static double Digit(double hz) => hz * hz / 1000;
    private static FormulaParameters P(string output, bool temp = false, IReadOnlyList<FormulaExtra>? extras = null) => new(output, temp, Extras: extras);
    private static double V(MethodResult r) { Assert.True(r.Value is not null, r.Reason); return r.Value!.Value; }

    // ============================================================= ACE
    [Fact] // Phiếu ACE 1510 số 572594: 2973,0 Hz ↔ 0 kg/cm²; 2424,1 Hz ↔ 3,5 kg/cm² – tuyến tính GF = −0,00118, Zero Reading 8843,99 (10³Hz²)
    public void Ace1510_TuyenTinh_PhieuHieuChuan()
    {
        var r = M.Compute(M.AceLinear, Cal("kg/cm²", ("GF", -0.00118)), new ZeroReading(8843.99, null), P(OutputKinds.Pressure), new MethodInput(2424.1, null));
        Assert.InRange(V(r), 3.49, 3.51);
        Assert.Equal(-0.00118 * (Digit(2424.1) - 8843.99), V(r), 9);
    }

    [Fact] // Phiếu ACE 1510 số 572594: Pressure = A·Hz² + B·Hz + C − Tct·(Tc − Ti); A = −0,0000013328, B = 0,0008181386, C = 9,3478710120 – ĐÚNG phiếu (C không triệt tiêu)
    public void Ace1510_DaThucTheoHz_PhieuHieuChuan()
    {
        var cal = Cal("kg/cm²", ("A", -0.0000013328), ("B", 0.0008181386), ("C", 9.3478710120));
        var z = new ZeroReading(Digit(2973.0), 16);
        double Sheet(double hz) => -0.0000013328 * hz * hz + 0.0008181386 * hz + 9.3478710120;
        var r = M.Compute(M.AcePolyHz, cal, z, P(OutputKinds.Pressure), new MethodInput(2424.1, null));
        Assert.Equal(Sheet(2424.1), V(r), 12);
        Assert.Equal(3.5, V(r), 2);                     // bảng phiếu: 2424,1 Hz ↔ 3,5 kg/cm²
        Assert.Equal(0.0, V(M.Compute(M.AcePolyHz, cal, z, P(OutputKinds.Pressure), new MethodInput(2973.0, null))), 2); // 2973,0 Hz ↔ 0,0
        // Số đọc ban đầu KHÔNG tham gia công thức của hãng: đổi số đọc ban đầu không đổi kết quả
        Assert.Equal(V(r), V(M.Compute(M.AcePolyHz, cal, new ZeroReading(Digit(2900.0), 16), P(OutputKinds.Pressure), new MethodInput(2424.1, null))), 12);
        // Thiếu C → không tính (hệ số bắt buộc theo phiếu)
        Assert.Contains("Hồ sơ hiệu chuẩn thiếu hệ số C", M.Validate(M.AcePolyHz, Cal("kg/cm²", ("A", -0.0000013328), ("B", 0.0008181386)), z, P(OutputKinds.Pressure)));
        // Đa thức nhập nhầm theo digit (cách của Geokon) cho kết quả SAI hẳn → hai công thức phải tách riêng
        var wrong = M.Compute(M.GeokonPoly, Cal("kg/cm²", ("A", -0.0000013328), ("B", 0.0008181386)), z,
            new FormulaParameters(OutputKinds.Pressure, false, ZeroPolicy: ZeroPolicies.FieldZeroDelta), new MethodInput(2424.1, null));
        Assert.True(Math.Abs(V(wrong) - 3.5) > 1);
    }

    [Fact] // Phiếu ACE 1910 số 572599: A = −0,0000016894, B = −0,0000223365, C = 14,5839793867, Tct = −0,001079; 2375,5 Hz ↔ 5,0 kg/cm²; Tc − Ti = +10 °C → cộng +0,01079
    public void Ace1910_DaThuc_BuNhiet_PhieuHieuChuan()
    {
        var cal = Cal("kg/cm²", ("A", -0.0000016894), ("B", -0.0000223365), ("C", 14.5839793867), ("Tct", -0.001079));
        var z = new ZeroReading(Digit(2931.4), 14);
        var a = V(M.Compute(M.AcePolyHz, cal, z, P(OutputKinds.Pressure), new MethodInput(2375.5, 24)));
        Assert.Equal(5.0, a, 1);
        var b = V(M.Compute(M.AcePolyHz, cal, z, P(OutputKinds.Pressure, true), new MethodInput(2375.5, 24)));
        Assert.Equal(0.01079, b - a, 9);
    }

    [Fact] // Dấu bù nhiệt ACE: − Tct·(Tc − Ti). Phiếu 572594: Tct = −0,001042 kg/cm²/°C; Tc − Ti = +10 °C → cộng +0,01042
    public void Ace_BuNhiet_DauTru()
    {
        var z = new ZeroReading(8843.99, 16);
        var a = V(M.Compute(M.AceLinear, Cal("kg/cm²", ("GF", -0.00118)), z, P(OutputKinds.Pressure), new MethodInput(2424.1, 26)));
        var b = V(M.Compute(M.AceLinear, Cal("kg/cm²", ("GF", -0.00118), ("Tct", -0.001042)), z, P(OutputKinds.Pressure, true), new MethodInput(2424.1, 26)));
        Assert.Equal(0.01042, b - a, 9);
    }

    [Fact] // Phiếu ACE 1240 số 375645: Microstrain = A·Hz² + B·Hz + C; A = 0,00330859, B = 0,01341819, C = −1007,85188619; 1098,5 Hz → 2999,4 µε; 549,9 Hz → 0,0
    public void Ace1240_BienDang_PhieuHieuChuan()
    {
        var cal = Cal("µε", ("A", 0.00330859), ("B", 0.01341819), ("C", -1007.85188619));
        var z = new ZeroReading(Digit(549.9), null);
        Assert.InRange(V(M.Compute(M.AcePolyHz, cal, z, P(OutputKinds.Strain), new MethodInput(1098.5, null))), 2999.2, 2999.6);
        Assert.InRange(V(M.Compute(M.AcePolyHz, cal, z, P(OutputKinds.Strain), new MethodInput(549.9, null))), -0.5, 0.5);
    }

    [Fact] // Phiếu ACE 1265 số 375648: A = 0,00042614, B = −0,14962840, C = −862,50052278; 3191,2 Hz → 2999,8 µε (bảng "Calculated Strain")
    public void Ace1265_BienDang_PhieuHieuChuan()
    {
        var r = M.Compute(M.AcePolyHz, Cal("µε", ("A", 0.00042614), ("B", -0.14962840), ("C", -862.50052278)), new ZeroReading(Digit(1609.2), null),
            P(OutputKinds.Strain), new MethodInput(3191.2, null));
        Assert.Equal(2999.8, V(r), 0);
    }

    [Fact] // Phiếu ACE 1010 số 572602 (ABC theo Hz): T = A·Hz² + B·Hz + C; A = 0,00001714, B = 0,07552180, C = −277,55358593; 2539,6 Hz ≈ 25 °C
    public void Ace1010_Abc_PhieuHieuChuan()
    {
        Assert.False(M.Find(M.Ace1010Abc)!.RequiresZero);
        var r = M.Compute(M.Ace1010Abc, Cal("°C", ("A", 0.00001714), ("B", 0.07552180), ("C", -277.55358593)), null, P(OutputKinds.Temperature), new MethodInput(2539.6, null));
        Assert.Equal(0.00001714 * 2539.6 * 2539.6 + 0.07552180 * 2539.6 - 277.55358593, V(r), 9);
        Assert.InRange(V(r), 24.5, 25.5);
        Assert.Equal("°C", r.Unit);
    }

    [Fact] // Phiếu ACE 1810 số 766570 (ABC): A = −0,0000007561, B = 0,0002545585, C = 5,9702764969; 2466,0 Hz ↔ 2,0 kg/cm²; chuẩn 2983,4 Hz ↔ 0 → lún ≈ 20 000 mm
    public void Ace1810_Abc_TruCamBienChuan()
    {
        var c = new Dictionary<string, double> { ["A"] = -0.0000007561, ["B"] = 0.0002545585, ["C"] = 5.9702764969 };
        var ex = new FormulaExtra("REF", null, Guid.NewGuid(), null);
        var refIn = new ExtraInput("REF", 2983.4, null, c, new ZeroReading(Digit(2983.4), 19.4));
        var r = M.Compute(M.AceSettlementRefAbc, new Calibration(c, "mm"), new ZeroReading(Digit(2983.4), 19.4), P(OutputKinds.Displacement, extras: [ex]),
            new MethodInput(2466.0, null, Extras: [refIn]));
        double Pk(double hz) => -0.0000007561 * hz * hz + 0.0002545585 * hz + 5.9702764969;
        Assert.Equal((Pk(2466.0) - Pk(2983.4)) * 10000, V(r), 6);
        Assert.InRange(V(r), 19900, 20100);
    }

    [Fact] // ACE 1010 số 572602: T = GF·(R − Z·R), GF = 0,03209, Z·R = 5697,63955 – không cần zero hiện trường; 2539,6 Hz ≈ 25 °C
    public void Ace1010_NhietKeDayRung_ZeroTheoPhieu()
    {
        var info = M.Find(M.Ace1010)!;
        Assert.False(info.RequiresZero);
        var r = M.Compute(M.Ace1010, Cal("°C", ("GF", 0.03209), ("ZR", 5697.63955)), null, P(OutputKinds.Temperature), new MethodInput(2539.6, null));
        Assert.Equal(0.03209 * (Digit(2539.6) - 5697.63955), V(r), 9);
        Assert.InRange(V(r), 24, 26);
        Assert.Equal("°C", r.Unit);
    }

    [Fact] // ACE 1810: lún = (P đo − P chuẩn)·10 000/SG mm; P = GF·(R − R0) kg/cm² (hệ số HƯ CẤU)
    public void Ace1810_Lun_TruCamBienChuan()
    {
        var ex = new FormulaExtra("REF", null, Guid.NewGuid(), null);
        var zm = new ZeroReading(8900, null);
        var refIn = new ExtraInput("REF", Hz(8900 - 0.02 / 0.00075), null, new Dictionary<string, double> { ["GF"] = -0.00075 }, new ZeroReading(8900, null));
        var r = M.Compute(M.AceSettlementRef, Cal("mm", ("GF", -0.00071)), zm, P(OutputKinds.Displacement, extras: [ex]),
            new MethodInput(Hz(8900 - 0.1 / 0.00071), null, Extras: [refIn]));
        Assert.Equal(800, V(r), 6);   // (0,1 − 0,02) kg/cm² = 0,8 m nước
        Assert.Equal("mm", r.Unit);
        var sg = M.Compute(M.AceSettlementRef, Cal("mm", ("GF", -0.00071), ("SG", 1.04)), zm, P(OutputKinds.Displacement, extras: [ex]),
            new MethodInput(Hz(8900 - 0.1 / 0.00071), null, Extras: [refIn]));
        Assert.Equal(800 / 1.04, V(sg), 6);
    }

    [Fact] // ACE 1380 sổ tay §5: D = A·F² + B·F + C − Tct·(Tc − Ti) mỗi điểm; đoạn n = điểm n − điểm 1 (điểm 1 giữ nguyên) – hệ số HƯ CẤU
    public void Ace1380_ChuyenViDoan()
    {
        var c1 = new Dictionary<string, double> { ["A"] = 0.00001, ["B"] = 0.01, ["C"] = -38.5 };
        var c3 = new Dictionary<string, double> { ["A"] = 0.000012, ["B"] = 0.008, ["C"] = -52.0 };
        double D(IReadOnlyDictionary<string, double> c, double f) => c["A"] * f * f + c["B"] * f + c["C"];
        var p1 = M.Compute(M.AceMpbx, new Calibration(c1, "mm"), new ZeroReading(Digit(1500), null), P(OutputKinds.Displacement), new MethodInput(1600, null));
        Assert.Equal(D(c1, 1600), V(p1), 9);
        var e1 = new ExtraInput("P1", 1600, null, c1, new ZeroReading(Digit(1500), null));
        var p3 = M.Compute(M.AceMpbx, new Calibration(c3, "mm"), new ZeroReading(Digit(1800), null), P(OutputKinds.Displacement, extras: [new("P1", null, Guid.NewGuid(), null)]),
            new MethodInput(2000, null, Extras: [e1, new ExtraInput("P2", 1700, null, c1, new ZeroReading(Digit(1700), null))]));
        Assert.Equal(D(c3, 2000) - D(c1, 1600), V(p3), 9);
    }

    [Fact] // ACE 4490MS số 577732: Degree = (Reading − Offset)/Sensitivity; 2187 mV → 10,004° (Sensitivity 217,95; Offset 6,545)
    public void Ace4490MS_Analog_OffsetSensitivity()
    {
        var r = M.Compute(M.AnalogMvOffset, Cal("°", ("OFFSET", 6.545), ("SENS", 217.95)), null, P(OutputKinds.Value), new MethodInput(2.187, null));
        Assert.Equal(10.004, V(r), 3);
        Assert.Equal(-9.996, V(M.Compute(M.AnalogMvOffset, Cal("°", ("OFFSET", 6.545), ("SENS", 217.95)), null, P(OutputKinds.Value), new MethodInput(-2.172, null))), 3);
    }

    // ============================================================= Geokon
    [Fact] // Geokon 4800 §4.1–4.2: R0 = 9101, R1 = 7390, G = −0,1192 kPa/digit → 204 kPa; T 25 → 12 °C, K = 0,03852 → 203,5 kPa
    public void Geokon4800_ViDuSoTay()
    {
        var a = M.Compute(M.GeokonLinear, Cal("kPa", ("G", -0.1192)), new ZeroReading(9101, 25), P(OutputKinds.Pressure), new MethodInput(Hz(7390), null));
        Assert.Equal(204, V(a), 0);
        var b = M.Compute(M.GeokonLinear, Cal("kPa", ("G", -0.1192), ("K", 0.03852)), new ZeroReading(9101, 25), P(OutputKinds.Pressure, true), new MethodInput(Hz(7390), 12));
        Assert.Equal(203.5, V(b), 1);
    }

    [Fact] // Geokon 4400 §4.2: R0 3150, R1 6000, T 15,3 → 20,8 °C, G 0,00356, dải 25 mm (M 0,000369; B 0,572; L 259) → 10,224 mm (sổ tay làm tròn K = 0,0099)
    public void Geokon4400_ViDuSoTay_BuNhietVaLC()
    {
        var preset = SetupLibrary.Brands.Single(b => b.Code == "GEOKON").Models.Single(m => m.Code == "4400").Presets!.Single(p => p.LabelVi == "25 mm").Coefficients;
        var cal = new Calibration(new Dictionary<string, double>(preset) { ["G"] = 0.00356 }, "mm");
        var r = M.Compute(M.GeokonJoint, cal, new ZeroReading(3150, 15.3), P(OutputKinds.Displacement, true), new MethodInput(Hz(6000), 20.8));
        Assert.InRange(V(r), 10.222, 10.227); // sổ tay làm tròn K = 0,0099 → 10,224; chính xác 10,2252
        var noTemp = M.Compute(M.GeokonJoint, cal, new ZeroReading(3150, 20.8), P(OutputKinds.Displacement, true), new MethodInput(Hz(6000), 20.8));
        Assert.Equal(10.146, V(noTemp), 6);
    }

    [Fact] // Geokon 4430 §5.2: 100 mm (M 0,000398; B 0,0864; L 408,8), GL 762, G 0,02350, R0 4200, R1 6000, T 10 → 20 °C: D = 42,3 + 0,6425 mm
    public void Geokon4430_ViDuSoTay_LCtheoGL()
    {
        var cal = Cal("mm", ("G", 0.02350), ("M", 0.000398), ("B", 0.0864), ("L", 408.8), ("GL", 762));
        var r = M.Compute(M.GeokonJoint, cal, new ZeroReading(4200, 10), P(OutputKinds.Displacement, true), new MethodInput(Hz(6000), 20));
        Assert.InRange(V(r), 42.3 + 0.6425 - 0.001, 42.3 + 0.6425 + 0.001); // sổ tay làm tròn K = 0,05814
    }

    [Fact] // Geokon 4430 §5.1 Eq.3–4: A 6,0854E-08, B 0,02280, R0 4200 → C = −96,8334; R1 6000 → 42,157 mm (bản trích văn bản ghi "-42.15" – dấu "−" là lỗi trích, (6000 − 4200) > 0)
    public void Geokon4430_DaThuc_CTuZeroHienTruong()
    {
        var r = M.Compute(M.GeokonPoly, Cal("mm", ("A", 6.0854e-8), ("B", 0.02280)), new ZeroReading(4200, null),
            new FormulaParameters(OutputKinds.Displacement, false, ZeroPolicy: ZeroPolicies.FieldZeroDelta), new MethodInput(Hz(6000), null));
        Assert.Equal(6.0854e-8 * 6000 * 6000 + 0.02280 * 6000 - 96.8334, V(r), 3);
    }

    [Fact] // Geokon 4200 §7.3: biểu kiến (599,2 − 710,4)·0,96·3,179 = −339,4 µε; T 20 → 30 °C, C1 12,2 → thực −217,4; C2 10 → do tải −317,4
    public void Geokon4200_ViDuSoTay()
    {
        var z = new ZeroReading(710.4, 20);
        var inp = new MethodInput(Hz(599.2), 30);
        Assert.Equal(-339.4, V(M.Compute(M.Geokon4200, Cal("µε", ("B", 0.96), ("G", 3.179)), z, P(OutputKinds.Strain), inp)), 1);
        Assert.Equal(-217.4, V(M.Compute(M.Geokon4200, Cal("µε", ("B", 0.96), ("G", 3.179), ("C1", 12.2)), z, P(OutputKinds.Strain, true), inp)), 1);
        Assert.Equal(-317.4, V(M.Compute(M.Geokon4200, Cal("µε", ("B", 0.96), ("G", 3.179), ("C1", 12.2), ("C2", 10)), z, P(OutputKinds.Strain, true), inp)), 1);
    }

    [Fact] // Geokon 4911: ε = (R1 − R0)·C; lực = ε·E·A (µε × GPa × mm² × 10⁻⁶ = kN) – hệ số HƯ CẤU
    public void Geokon4911_BienDangVaLuc()
    {
        var z = new ZeroReading(5000, null);
        Assert.Equal(200, V(M.Compute(M.Geokon4911, Cal("µε", ("C", 0.4)), z, P(OutputKinds.Strain), new MethodInput(Hz(5500), null))), 9);
        var f = M.Compute(M.Geokon4911, Cal("kN", ("C", 0.4), ("E", 200), ("A", 491)), z, P(OutputKinds.Force), new MethodInput(Hz(5500), null));
        Assert.Equal((200 * 200 * 491 * 1e-6, "kN"), (V(f), f.Unit));
        Assert.Contains(M.Validate(M.Geokon4911, Cal("kN", ("C", 0.4)), z, P(OutputKinds.Force)), e => e.Contains("E (GPa)"));
    }

    [Fact] // Geokon 4700: T = G·(R1 − R0), R0 = số đọc tại 0 °C trên phiếu – không cần zero hiện trường
    public void Geokon4700_ZeroTheoPhieu()
    {
        Assert.False(M.Find(M.Geokon4700)!.RequiresZero);
        var r = M.Compute(M.Geokon4700, Cal("°C", ("G", 0.0325), ("R0", 5700)), null, P(OutputKinds.Temperature), new MethodInput(Hz(5700 + 25 / 0.0325), null));
        Assert.Equal(25.0, V(r), 6);
    }

    // ============================================================= Geositer
    [Fact] // Geositter PZ (OG-SY01) §3: R1 6200, R0 8153, T 25 → 15 °C, K −0,033, G −0,08937 → 174,86961 kPa
    public void GeositerPZ_ViDuTaiLieu()
    {
        var r = M.Compute(M.GeositerLinear, Cal("kPa", ("G", -0.08937), ("K", -0.033)), new ZeroReading(8153, 25), P(OutputKinds.Pressure, true), new MethodInput(Hz(6200), 15));
        Assert.Equal(174.86961, V(r), 4);
    }

    [Fact] // Geositter PZ đa thức: tài liệu dùng C nhà máy (744,2276) → 173,391 kPa; QĐ S2a tính C = −A·R0² − B·R0 từ zero hiện trường → 0 tại R0
    public void GeositerPZ_DaThuc_CTheoZeroHienTruong()
    {
        var cal = Cal("kPa", ("A", 0.0000004443194773), ("B", -0.0948784153636616), ("K", -0.033));
        var p = new FormulaParameters(OutputKinds.Pressure, true, ZeroPolicy: ZeroPolicies.FieldZeroDelta);
        var r = M.Compute(M.GeositerPoly, cal, new ZeroReading(8153, 25), p, new MethodInput(Hz(6200), 15));
        double F(double x) => 0.0000004443194773 * x * x - 0.0948784153636616 * x;
        Assert.Equal(F(6200) - F(8153) + 0.33, V(r), 6);
        Assert.Equal(0.0, V(M.Compute(M.GeositerPoly, cal, new ZeroReading(8153, 25), p, new MethodInput(Hz(8153), 25))), 6);
        var abs = M.Compute(M.VwPoly2, Cal("kPa", ("A", 0.0000004443194773), ("B", -0.0948784153636616), ("C", 744.22763799091100), ("K", -0.033)),
            new ZeroReading(8153, 25), p with { ZeroPolicy = ZeroPolicies.CertificateAbsolute }, new MethodInput(Hz(6200), 15));
        Assert.Equal(173.391, V(abs), 3); // đúng số tài liệu khi dùng C nhà máy
    }

    [Fact] // Geositter GS-PC01 §3.1: (5880 − 4790)·0,000411 = 0,44799 MPa; Geositter GS-RSM01 §4.1: (5470 − 4980)·0,039876 = 19,539 kN (chiều THUẬN – S1a)
    public void Geositer_ApLucDat_Rebar_ViDuTaiLieu()
    {
        Assert.Equal(0.44799, V(M.Compute(M.GeositerLinear, Cal("MPa", ("G", 0.000411)), new ZeroReading(4790, null), P(OutputKinds.Pressure), new MethodInput(Hz(5880), null))), 6);
        Assert.Equal(19.539, V(M.Compute(M.GeositerLinear, Cal("kN", ("G", 0.039876)), new ZeroReading(4980, null), P(OutputKinds.Force), new MethodInput(Hz(5470), null))), 3);
    }

    // ============================================================= GINTEC (tài liệu không có ví dụ số – hệ số HƯ CẤU)
    [Fact] // XTP: Pm = k·(F0 − F) + b·(T − T0) – CHIỀU NGƯỢC; Hm = Pm/9,81 + H
    public void GintecXtp_ChieuNguoc_MucNuoc()
    {
        var z = new ZeroReading(8000, 20);
        var p = M.Compute(M.GintecXtp, Cal("kPa", ("k", 0.15), ("b", 0.2)), z, P(OutputKinds.Pressure, true), new MethodInput(Hz(7000), 22));
        Assert.Equal(150.4, V(p), 9); // số đọc giảm → áp lực DƯƠNG
        var h = M.Compute(M.GintecXtp, Cal("m", ("k", 0.15), ("b", 0.2), ("H", 100)), z, P(OutputKinds.Value, true), new MethodInput(Hz(7000), 22));
        Assert.Equal(150.4 / 9.81 + 100, V(h), 9);
        Assert.Equal("m", h.Unit);
        Assert.Contains(M.Validate(M.GintecXtp, Cal("m", ("k", 0.15)), z, P(OutputKinds.Value)), e => e.Contains("cao độ đặt đầu đo"));
    }

    [Fact] // XTE/XTR/XTD: k·(F − F0) + b·(T − T0)
    public void GintecLinear_ChieuThuan()
    {
        var r = M.Compute(M.GintecLinear, Cal("mm", ("k", 0.01), ("b", 0.002)), new ZeroReading(5000, 20), P(OutputKinds.Displacement, true), new MethodInput(Hz(5600), 25));
        Assert.Equal(6.01, V(r), 9);
    }

    [Fact] // XTS: ε = k·ΔF + (b − α)·ΔT (α trống = 10); σ = ε·E (E GPa → MPa)
    public void GintecStrain_AlphaVaUngSuat()
    {
        var z = new ZeroReading(5000, 20);
        var inp = new MethodInput(Hz(5200), 25);
        Assert.Equal(105, V(M.Compute(M.GintecStrain, Cal("µε", ("k", 0.5), ("b", 11)), z, P(OutputKinds.Strain, true), inp)), 9);
        Assert.Equal(100 + (11 - 12) * 5, V(M.Compute(M.GintecStrain, Cal("µε", ("k", 0.5), ("b", 11), ("ALPHA", 12)), z, P(OutputKinds.Strain, true), inp)), 9);
        var s = M.Compute(M.GintecStrain, Cal("MPa", ("k", 0.5), ("b", 11), ("E", 30)), z, P(OutputKinds.Pressure, true), inp);
        Assert.Equal((3.15, "MPa"), (Math.Round(V(s), 9), s.Unit));
        Assert.Equal(100, V(M.Compute(M.GintecStrain, Cal("µε", ("k", 0.5)), z, P(OutputKinds.Strain), inp)), 9); // không b → không bù nhiệt
    }

    [Fact] // XTL: h = H0 + K·(F − F0); tam giác vuông Q = 1,4·h^2,5; chữ nhật m = 0,402 + 0,054·h/p; hình thang Q = 1,86·b·h^1,5
    public void GintecXtl_LuuLuong()
    {
        var z = new ZeroReading(5000, null);
        var inp = new MethodInput(Hz(5500), null); // ΔL = 0,1 × 500 = 50 mm → h = 0,1 m
        var v = M.Compute(M.GintecXtlV90, Cal("L/s", ("K", 0.1), ("H0", 50)), z, P(OutputKinds.Value), inp);
        Assert.Equal((1.4 * Math.Pow(0.1, 2.5), "m3/s"), (V(v), v.Unit));
        var rect = M.Compute(M.GintecXtlRect, Cal("L/s", ("K", 0.1), ("H0", 50), ("B", 500), ("P", 300)), z, P(OutputKinds.Value), inp);
        Assert.Equal((0.402 + 0.054 * 0.1 / 0.3) * 0.5 * Math.Sqrt(2 * 9.80665) * Math.Pow(0.1, 1.5), V(rect), 12);
        var trap = M.Compute(M.GintecXtlTrap, Cal("L/s", ("K", 0.1), ("H0", 50), ("B", 500)), z, P(OutputKinds.Value), inp);
        Assert.Equal(1.86 * 0.5 * Math.Pow(0.1, 1.5), V(trap), 12);
        Assert.Equal(0, V(M.Compute(M.GintecXtlV90, Cal("L/s", ("K", 0.1), ("H0", 0)), z, P(OutputKinds.Value), new MethodInput(Hz(4000), null)))); // dưới đỉnh tràn
    }

    // ============================================================= Mực nước từ piezometer mọi hãng (QĐ 26/11/2026 – Q1a)
    private static FormulaParameters Head(bool absolute) => new(OutputKinds.WaterLevel, false, WaterFactorMPerKPa: M.WaterFactorMPerKPa, RelativeLevel: !absolute,
        ElevationSource: absolute ? ElevationSources.Calibration : null);

    [Fact] // BGK-4500SV §4.2: H = P·F + HEL, F = 0,10197 m/kPa; HEL = 0 khi tính mực nước tương đối. Geositter PZ §3 (174,86961 kPa khi có bù nhiệt; ở đây không bù)
    public void MucNuoc_Geositer_kPa_TuyetDoiVaTuongDoi()
    {
        Assert.Equal(0.10197, M.WaterFactorMPerKPa, 5);
        var z = new ZeroReading(8153, null);
        var pKpa = -0.08937 * (6200 - 8153);
        var abs = M.Compute(M.GeositerLinear, Cal("m", ("G", -0.08937), (M.HeadPressureUnitCoef, 1), (M.HeadElevationCoef, 50)), z, Head(true), new MethodInput(Hz(6200), null));
        Assert.Equal(pKpa / 9.80665 + 50, V(abs), 9);
        Assert.Equal("m", abs.Unit);
        var rel = M.Compute(M.GeositerLinear, Cal("m", ("G", -0.08937), (M.HeadPressureUnitCoef, 1)), z, Head(false), new MethodInput(Hz(6200), null));
        Assert.Equal(pKpa / 9.80665, V(rel), 9);
        Assert.Contains("RELATIVE_LEVEL", rel.Reason);
    }

    [Fact] // ACE 1510 phiếu 572594 (kg/cm²): 3,5 kg/cm² ≈ 35 m nước (1 kg/cm² = 98,0665 kPa = 10 m nước); MPa (Geositer GS-PC01): 1 MPa = 101,97 m
    public void MucNuoc_DoiDonViApLucTheoPhieu()
    {
        var pKg = -0.00118 * (Digit(2424.1) - 8843.99);
        var r = M.Compute(M.AceLinear, Cal("m", ("GF", -0.00118), (M.HeadPressureUnitCoef, M.PressureUnitKPa["kg/cm²"])), new ZeroReading(8843.99, null), Head(false),
            new MethodInput(2424.1, null));
        Assert.Equal(pKg * 10, V(r), 9);
        Assert.InRange(V(r), 34.9, 35.1);
        var mpa = M.Compute(M.GeositerLinear, Cal("m", ("G", 0.000411), (M.HeadPressureUnitCoef, M.PressureUnitKPa["MPa"]), (M.HeadElevationCoef, 12.5)),
            new ZeroReading(4790, null), Head(true), new MethodInput(Hz(5880), null));
        Assert.Equal(0.44799 * 1000 / 9.80665 + 12.5, V(mpa), 6);
        // không có ô PU_KPA và đơn vị phiếu không phải áp lực → không đoán
        Assert.Equal("PRESSURE_UNIT_UNKNOWN", M.Compute(M.GeositerLinear, Cal("m", ("G", 0.000411)), new ZeroReading(4790, null), Head(false), new MethodInput(Hz(5880), null)).Reason);
    }

    [Fact] // Kiểm tra cấu hình: ô H/PU_KPA chỉ hợp lệ khi đầu ra mực nước; PU_KPA > 0; tuyệt đối cần H
    public void MucNuoc_KiemTraCauHinh()
    {
        var z = new ZeroReading(8000, null);
        Assert.Empty(M.Validate(M.GeokonLinear, Cal("m", ("G", -0.1), (M.HeadPressureUnitCoef, 1), (M.HeadElevationCoef, 10)), z, Head(true)));
        Assert.Contains(M.Validate(M.GeokonLinear, Cal("m", ("G", -0.1), (M.HeadPressureUnitCoef, 1)), z, Head(true)), e => e.Contains("cao độ đặt đầu đo H"));
        Assert.Contains(M.Validate(M.GeokonLinear, Cal("m", ("G", -0.1), (M.HeadPressureUnitCoef, 0)), z, Head(false)), e => e.Contains("PU_KPA"));
        Assert.Contains(M.Validate(M.GeokonLinear, Cal("kPa", ("G", -0.1), (M.HeadElevationCoef, 10)), z, P(OutputKinds.Pressure)), e => e.Contains("Hệ số H không thuộc"));
        // GINTEC XTP giữ công thức hãng Pm/9,81 + H (đầu ra Value) – không đổi
        Assert.DoesNotContain(OutputKinds.WaterLevel, M.Find(M.GintecXtp)!.Outputs);
    }

    // ============================================================= Ougan OG-YB01 (Geositer) – tài liệu không có ví dụ số, hệ số HƯ CẤU
    [Fact] // §3: µε = G·C·(R1 − R0); bê tông: + (Y1 − Y2)·(T1 − T0), Y1 = 12,2; Y2 trống = gắn trên thép, không bù nhiệt
    public void OgYb01_ThepVaBeTong()
    {
        var z = new ZeroReading(1700, 20);
        var inp = new MethodInput(Hz(1800), 30);
        Assert.Equal(4.0 * 0.98 * 100, V(M.Compute(M.GeositerOgYb01, Cal("µε", ("G", 4.0), ("C", 0.98)), z, P(OutputKinds.Strain), inp)), 9);
        Assert.Equal(392 + (12.2 - 10) * 10, V(M.Compute(M.GeositerOgYb01, Cal("µε", ("G", 4.0), ("C", 0.98), ("Y2", 10)), z, P(OutputKinds.Strain, true), inp)), 9);
        Assert.Equal(392 + (11.0 - 10) * 10, V(M.Compute(M.GeositerOgYb01, Cal("µε", ("G", 4.0), ("C", 0.98), ("Y1", 11), ("Y2", 10)), z, P(OutputKinds.Strain, true), inp)), 9);
        Assert.Equal("GEOSITER", M.BrandOf(M.GeositerOgYb01));
        Assert.Contains(M.Validate(M.GeositerOgYb01, Cal("µε", ("G", 4.0)), z, P(OutputKinds.Strain)), e => e.Contains("thiếu hệ số C"));
    }

    // ============================================================= Danh mục Hãng → Model
    [Fact] // Mỗi model: công thức có trong thư viện, thuộc hãng (hoặc công thức Geokon đã có), dùng được trên MỌI loại liệt kê; đơn vị mặc định hợp lệ
    public void DanhMucHang_HopLe()
    {
        Assert.Equal(["GEOKON", "ACE", "GEOSITER", "GINTEC"], SetupLibrary.Brands.Select(b => b.Code));
        foreach (var b in SetupLibrary.Brands)
            foreach (var m in b.Models)
            {
                Assert.All(m.Methods, x => Assert.NotNull(M.Find(x)));
                Assert.All(m.Methods, x => Assert.True(M.BrandOf(x) is null || M.BrandOf(x) == b.Code, $"{b.Code}/{m.Code}: {x} của hãng khác"));
                foreach (var tc in m.SensorTypes)
                {
                    var t = SetupLibrary.Sensor(tc);
                    Assert.True(t is not null, $"{b.Code}/{m.Code}: thiếu loại {tc}");
                    Assert.True(SetupLibrary.ModelMethods(m, t!).Count > 0, $"{b.Code}/{m.Code}: loại {tc} không có công thức của model");
                }
                Assert.True(m.SensorTypes.Any(tc => SetupLibrary.Sensor(tc)!.Quantities.Any(q => q.Units.Contains(m.DefaultUnit))), $"{b.Code}/{m.Code}: đơn vị {m.DefaultUnit}");
                foreach (var p in m.Presets ?? [])
                    Assert.All(p.Coefficients.Keys, k => Assert.Contains(k, m.Methods.SelectMany(x => M.Find(x)!.RequiredCoefficients.Concat(M.Find(x)!.OptionalCoefficients))));
            }
        // "Mực nước" của piezometer: mọi công thức (Q1a 26/11/2026); GINTEC XTP tự tính theo hãng – không thêm ô PU_KPA/H của đại lượng
        var head = SetupLibrary.Sensor("VW_PIEZOMETER")!.Quantities.Single(q => q.Code == "HEAD");
        Assert.Null(head.OnlyMethods);
        Assert.Equal(OutputKinds.WaterLevel, head.Output);
        Assert.Empty(SetupLibrary.QuantityFields(head, M.GintecXtp));
        Assert.Equal([M.HeadPressureUnitCoef, M.HeadElevationCoef], SetupLibrary.QuantityFields(head, M.GeositerLinear).Select(f => f.Name));
        Assert.True(SetupLibrary.QuantityFields(head, M.GeositerLinear)[0].Required);
        Assert.Empty(SetupLibrary.QuantityFields(SetupLibrary.Sensor("VW_PIEZOMETER")!.Quantities.Single(q => q.Code == "PRESSURE"), M.GeositerLinear));
        // Model OG-YB01 (Ougan) thuộc Geositer – loại Strain Gauge
        var og = SetupLibrary.Brands.Single(b => b.Code == "GEOSITER").Models.Single(m => m.Code == "OG-YB01");
        Assert.Equal([M.GeositerOgYb01], SetupLibrary.ModelMethods(og, SetupLibrary.Sensor("VW_STRAIN")!));
        // công thức chung (nhóm "Khác") vẫn còn trên loại cũ – cảm biến đã khai báo không đổi (C2a)
        Assert.Contains(M.VwLinear, SetupLibrary.Sensor("VW_PIEZOMETER")!.Methods);
        Assert.Contains(M.VwLinearKbReversed, SetupLibrary.Sensor("VW_REBAR")!.Methods);
    }

    [Fact] // Bí danh theo hãng tính ĐÚNG như phương pháp đích (Geokon/Geositer tuyến tính = VW_LINEAR) – công thức cũ không đổi kết quả
    public void BiDanhHang_TrungKetQua()
    {
        var z = new ZeroReading(9101, 25);
        var inp = new MethodInput(Hz(7390), 12);
        var cal = Cal("kPa", ("G", -0.1192), ("K", 0.03852));
        var baseR = V(M.Compute(M.VwLinear, cal, z, P(OutputKinds.Pressure, true), inp));
        Assert.Equal(baseR, V(M.Compute(M.GeokonLinear, cal, z, P(OutputKinds.Pressure, true), inp)));
        Assert.Equal(baseR, V(M.Compute(M.GeositerLinear, cal, z, P(OutputKinds.Pressure, true), inp)));
        Assert.Empty(M.Validate(M.GeokonPoly, Cal("kPa", ("A", 1e-7), ("B", -0.1)), z, new FormulaParameters(OutputKinds.Pressure, false)));
    }
}
