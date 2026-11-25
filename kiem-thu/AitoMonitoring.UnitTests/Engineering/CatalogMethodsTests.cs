using AitoMonitoring.Domain.Engineering;
using AitoMonitoring.Domain.Setup;
using M = AitoMonitoring.Domain.Engineering.EngineeringMethods;

namespace AitoMonitoring.UnitTests.Engineering;

/// <summary>
/// Danh mục đại lượng cấu trúc lại 25/11/2026. Ca "ví dụ hãng / tiêu chuẩn" dùng ĐÚNG số trong tài liệu (REQ-ENG-014):
/// Geokon 4650 Doc Rev T §4.1, Geokon 4300 §4 Table 1, ISO 1438:2017 §12.5. Các ca khác dùng hệ số HƯ CẤU chỉ để kiểm logic.
/// </summary>
public sealed class CatalogMethodsTests
{
    private static Calibration Cal(string unit, params (string K, double V)[] c) => new(c.ToDictionary(x => x.K, x => x.V), unit);
    private static double HzForDigit(double digit) => Math.Sqrt(digit * 1000);
    private static FormulaParameters P(string output, bool temp = false) => new(output, temp);

    [Fact] // Geokon 4650 §4.1 ví dụ: R0 = 9030, R1 = 8800, G = −0,001765 m/digit → lún (R1 − R0)·G = 0,40595 m (tài liệu: 0,416 m GỒM ERES −10 mm – chưa áp)
    public void Lun_ViDuGeokon4650()
    {
        var r = M.Compute(M.VwLinear, Cal("m", ("G", -0.001765)), new ZeroReading(9030, null), P(OutputKinds.Displacement), new MethodInput(HzForDigit(8800), null));
        Assert.Equal(0.40595, r.Value!.Value, 9);
        Assert.Equal(0.416, r.Value.Value + 0.010, 2); // khớp con số tài liệu khi cộng thay đổi bình chứa 10 mm
    }

    [Fact] // Geokon 4300 §4 Table 1 (EX): R0 = 10 000, R1 = 12 000, G = 0,50 → σ = 1 000 psi; bù nhiệt (T1 − T0)·2G
    public void UngSuat_ViDuGeokon4300()
    {
        var r = M.Compute(M.VwLinear, Cal("MPa", ("G", 0.5)), new ZeroReading(10000, null), P(OutputKinds.Pressure), new MethodInput(HzForDigit(12000), null));
        Assert.Equal(1000, r.Value!.Value, 6);
        var t = M.Compute(M.VwLinear, Cal("MPa", ("G", 0.5), ("K", 1.0)), new ZeroReading(10000, 20), P(OutputKinds.Pressure, true), new MethodInput(HzForDigit(12000), 25));
        Assert.Equal(1000 + 5 * 1.0, t.Value!.Value, 6);
    }

    [Fact] // Tiltmeter Geokon 6350 §4.1: θ = (R1 − R0)·G (độ) – đầu ra góc (Value), hệ số HƯ CẤU
    public void Tiltmeter_GocTuyenTinh()
    {
        var r = M.Compute(M.VwLinear, Cal("°", ("G", 0.0005)), new ZeroReading(5000, null), P(OutputKinds.Value), new MethodInput(HzForDigit(5400), null));
        Assert.Equal(0.2, r.Value!.Value, 9);
        Assert.Equal("°", r.Unit);
    }

    [Fact] // Geokon 6300 §4.1–4.3: θ = G(R1 − R0) + K(T1 − T0); D = L·sin θ – hệ số HƯ CẤU (G = 0,001 °/digit, L = 1000 mm)
    public void Inclinometer_ChuyenViNgang()
    {
        var r = M.Compute(M.VwTiltDeflection, Cal("mm", ("G", 0.001), ("L", 1000)), new ZeroReading(6000, null), P(OutputKinds.Displacement),
            new MethodInput(HzForDigit(6500), null));
        Assert.Equal(1000 * Math.Sin(0.5 * Math.PI / 180), r.Value!.Value, 9); // θ = 0,5° → D ≈ 8,7265 mm
        Assert.Equal(0.5, r.Intermediate!["theta_deg"], 9);
        // bù nhiệt K = 0,5·G (Geokon §4.2): +10 °C → θ thêm 0,005°
        var t = M.Compute(M.VwTiltDeflection, Cal("mm", ("G", 0.001), ("L", 1000), ("K", 0.0005)), new ZeroReading(6000, 20), P(OutputKinds.Displacement, true),
            new MethodInput(HzForDigit(6500), 30));
        Assert.Equal(1000 * Math.Sin(0.505 * Math.PI / 180), t.Value!.Value, 9);
    }

    [Fact] // ISO 1438:2017 §12.5 ví dụ: chữ V 90°, h = 0,212 m, kh = 0,000 85 m, Cd = 0,600 → Q = 0,029 6 m³/s
    public void DapTranChuV_ViDuIso1438()
    {
        // R1 = R0 → H = E = 212 mm; g = 9,80665 (ISO dùng √(2g) = 4,429)
        var r = M.Compute(M.VwWeirVNotch, Cal("L/s", ("G", -0.05), ("E", 212), ("CD", 0.600), ("THETA", 90), ("KH", 0.85)), new ZeroReading(4000, null),
            P(OutputKinds.Value), new MethodInput(HzForDigit(4000), null));
        Assert.Equal("m3/s", r.Unit); // lõi tính đổi sang đơn vị đầu ra (L/s) bằng danh mục đơn vị
        Assert.Equal(0.0296, r.Value!.Value, 4);
        Assert.Equal(212, r.Intermediate!["H_mm"], 9);
    }

    [Fact] // Mực nước dưới đỉnh tràn → lưu lượng 0 (không âm, không NaN)
    public void DapTran_DuoiDinh_LuuLuong0()
    {
        var r = M.Compute(M.VwWeirVNotch, Cal("L/s", ("G", 1), ("E", 0), ("CD", 0.58), ("THETA", 90), ("KH", 0.85)), new ZeroReading(5000, null),
            P(OutputKinds.Value), new MethodInput(HzForDigit(4000), null));
        Assert.Equal(0, r.Value!.Value);
    }

    [Fact] // ISO 1438:2017 Formula (1) Kindsvater-Carter – kiểm theo công thức, hệ số HƯ CẤU: b = 500 mm, kb = 2,4 mm, kh = 1 mm, H = 100 mm, Cd = 0,6
    public void DapTranChuNhat_KindsvaterCarter()
    {
        var r = M.Compute(M.VwWeirRect, Cal("m3/s", ("G", 1), ("E", 100), ("CD", 0.6), ("B", 500), ("KB", 2.4), ("KH", 1)), new ZeroReading(4000, null),
            P(OutputKinds.Value), new MethodInput(HzForDigit(4000), null));
        var expected = 0.6 * 2.0 / 3.0 * Math.Sqrt(2 * M.StandardGravity) * 0.5024 * Math.Pow(0.101, 1.5);
        Assert.Equal(expected, r.Value!.Value, 12);
    }

    [Fact]
    public void DapTran_KiemCauHinh()
    {
        var p = P(OutputKinds.Value);
        Assert.Contains(M.Validate(M.VwWeirVNotch, Cal("L/s", ("G", 1), ("E", 0), ("CD", 0.6), ("THETA", 120), ("KH", 0.85)), new ZeroReading(1, null), p),
            e => e.Contains("20°–100°"));
        Assert.Contains(M.Validate(M.VwWeirVNotch, Cal("L/s", ("G", 1), ("E", 0), ("CD", 1.2), ("THETA", 90), ("KH", 0.85)), new ZeroReading(1, null), p),
            e => e.Contains("Cd"));
        Assert.Contains(M.Validate(M.VwWeirVNotch, Cal("L/s", ("G", 1), ("E", 0), ("CD", 0.6), ("THETA", 90)), new ZeroReading(1, null), p), e => e.Contains("KH"));
        Assert.Empty(M.Validate(M.VwWeirVNotch, Cal("L/s", ("G", 1), ("E", 0), ("CD", 0.6), ("THETA", 90), ("KH", 0.85)), new ZeroReading(1, null), p));
    }

    // ---- Kiểu đập tràn / máng (H từ dây rung: R1 = R0 → H = E; từ 4–20 mA: H = X_LOW + (I − 4)/16·(X_HIGH − X_LOW))
    private static MethodResult Vw(string m, double hMm, params (string K, double V)[] c) =>
        M.Compute(m, Cal("L/s", [("G", 1.0), ("E", hMm), .. c]), new ZeroReading(4000, null), P(OutputKinds.Value), new MethodInput(HzForDigit(4000), null));
    private const double FtM = 0.3048, Cfs = 0.028316846592;

    [Fact] // USBR WMM Ch.7 §11 Eq. 7-6 (Cone): h = 1 ft → Q = 2,49 ft³/s
    public void ChuV90_Cone_Usbr() => Assert.Equal(2.49 * Cfs, Vw(M.VwWeirV90Cone, 304.8).Value!.Value, 12);

    [Fact] // USBR WMM Ch.7 §12 Eq. 7-7: L = 1 ft, h = 1 ft → Q = 3,367 ft³/s
    public void Cipolletti_Usbr() => Assert.Equal(3.367 * Cfs, Vw(M.VwWeirCipolletti, 304.8, ("L", 304.8)).Value!.Value, 12);

    [Theory] // USBR WMM Ch.8 §10 Table 8-6: họng 1 ft → C 3,95 n 1,55; 6 in → 2,06 / 1,58; 10 ft → 39,38 / 1,60 (h = 1,5 ft)
    [InlineData(12, 3.95, 1.55)]
    [InlineData(6, 2.06, 1.58)]
    [InlineData(120, 39.38, 1.60)]
    public void Parshall_BangUsbr(int w, double c, double n) =>
        Assert.Equal(c * Math.Pow(1.5, n) * Cfs, Vw(M.VwFlumeParshall, 1.5 * FtM * 1000, ("W_IN", w)).Value!.Value, 12);

    [Fact] // Parshall: bề rộng họng ngoài bảng chuẩn → từ chối
    public void Parshall_CoKhongChuan_TuChoi() =>
        Assert.Contains(M.Validate(M.VwFlumeParshall, Cal("L/s", ("G", 1), ("E", 0), ("W_IN", 7)), new ZeroReading(1, null), P(OutputKinds.Value)), e => e.Contains("Parshall"));

    [Fact] // ISO 1438:2017 §9.7.1 Rehbock (p ≤ 1 m): Cd = 0,602 + 0,083·h/p; he = h + 0,0012
    public void Rehbock_Iso1438()
    {
        var r = Vw(M.VwWeirRehbock, 200, ("B", 1000), ("P", 500));
        var cd = 0.602 + 0.083 * 0.2 / 0.5;
        Assert.Equal(cd * 2.0 / 3.0 * Math.Sqrt(2 * M.StandardGravity) * 1.0 * Math.Pow(0.2012, 1.5), r.Value!.Value, 12);
        Assert.Equal(cd, r.Intermediate!["Cd"], 12);
    }

    [Fact] // ISO 1438:2017 §9.6.3: b/B = 1 → Cd = 0,602 + 0,083 h/p, kb = −0,9 mm (Hình 5); b/B = 0,5 → Cd = 0,592 + 0,010 h/p, kb nội suy 0,4–0,6 = 3,15 mm
    public void ChuNhatIso_TuTinhCdKb()
    {
        var full = Vw(M.VwWeirRectIso, 100, ("B", 600), ("BCH", 600), ("P", 300));
        Assert.Equal(0.602 + 0.083 * 0.1 / 0.3, full.Intermediate!["Cd"], 12);
        Assert.Equal(-0.9, full.Intermediate["kb_mm"], 12);
        var half = Vw(M.VwWeirRectIso, 100, ("B", 300), ("BCH", 600), ("P", 300));
        Assert.Equal(0.592 + 0.010 * 0.1 / 0.3, half.Intermediate!["Cd"], 12);
        Assert.Equal(3.15, half.Intermediate["kb_mm"], 12);
        var cd = 0.592 + 0.010 * 0.1 / 0.3;
        Assert.Equal(cd * 2.0 / 3.0 * Math.Sqrt(2 * M.StandardGravity) * ((300 + 3.15) / 1000.0) * Math.Pow(0.101, 1.5), half.Value!.Value, 12);
    }

    [Fact] // Mực nước 4–20 mA: 12 mA trên dải 0–400 mm → H = 200 mm; lỗi vòng 2 mA → INVALID
    public void DapTran_MucNuoc420()
    {
        var c = Cal("L/s", ("X_LOW", 0), ("X_HIGH", 400), ("CD", 0.6), ("THETA", 90), ("KH", 0.85));
        var r = M.Compute(M.MaWeirVNotch, c, null, P(OutputKinds.Value), new MethodInput(12, null));
        Assert.Equal(200, r.Intermediate!["H_mm"], 12);
        Assert.Equal(0.6 * 8.0 / 15.0 * Math.Sqrt(2 * M.StandardGravity) * Math.Pow(0.20085, 2.5), r.Value!.Value, 12);
        Assert.Equal(ResultQuality.Invalid, M.Compute(M.MaWeirVNotch, c, null, P(OutputKinds.Value), new MethodInput(2, null)).Quality);
    }

    [Fact] // Soil Instruments Man106 tr.22: E = G·(R0 − R1)
    public void SoilInstruments_TuyenTinhNguoc()
    {
        var r = M.Compute(M.VwLinearR0R1, Cal("kPa", ("G", 0.2)), new ZeroReading(8000, null), P(OutputKinds.Pressure), new MethodInput(HzForDigit(7500), null));
        Assert.Equal(100, r.Value!.Value, 9);
    }

    [Fact] // Soil Instruments Man106 tr.21: E = K·(10⁷/P0² − 10⁷/P1²), P = 10⁷/f – P0 = 4000 (f0 = 2500 Hz), f1 = 2400 Hz
    public void SoilInstruments_TheoChuKy()
    {
        var r = M.Compute(M.VwPeriod, Cal("kPa", ("K", 1000)), new ZeroReading(4000, null), P(OutputKinds.Pressure), new MethodInput(2400, null));
        var p1 = 1e7 / 2400;
        Assert.Equal(1000 * (1e7 / (4000.0 * 4000) - 1e7 / (p1 * p1)), r.Value!.Value, 9); // = 1000·(0,625 − 0,576) = 49
        Assert.Equal(49, r.Value!.Value, 9);
    }

    [Fact] // Mỗi phương pháp đập tràn đều có biến thể dây rung và 4–20 mA, có nguồn
    public void DapTran_DuBienThe_CoNguon()
    {
        var weirs = M.All.Where(m => M.WeirShape(m.Code) is not null).ToList();
        Assert.Equal(14, weirs.Count);
        Assert.All(weirs, m => Assert.False(string.IsNullOrWhiteSpace(m.Source)));
        Assert.Equal(7, weirs.Select(m => M.WeirShape(m.Code)).Distinct().Count());
    }

    [Fact] // Nhiệt độ trực tiếp từ nhiệt điện trở kênh dây rung: T = T_đo + ΔT, không cần zero
    public void NhietDo_TrucTiep()
    {
        var r = M.Compute(M.TemperatureDirect, Cal("°C", ("DT", -0.3)), null, P(OutputKinds.Temperature), new MethodInput(25.0, null));
        Assert.Equal((24.7, "°C", ResultQuality.Valid), (Math.Round(r.Value!.Value, 9), r.Unit, r.Quality));
        Assert.Equal(25.0, M.Compute(M.TemperatureDirect, Cal("°C"), null, P(OutputKinds.Temperature), new MethodInput(25.0, null)).Value);
    }

    [Fact] // Danh mục: mỗi loại có công thức trong thư viện, đầu ra hợp lệ; nhiệt độ cắm được kênh dây rung; mã cũ giữ nguyên
    public void DanhMuc_HopLe_GiuMaCu()
    {
        foreach (var t in SetupLibrary.SensorTypes)
            foreach (var m in t.Methods)
            {
                var info = M.Find(m);
                Assert.True(info is not null, $"{t.Code}: thiếu {m}");
                Assert.All(t.Quantities, q => Assert.True(info!.Outputs.Contains(q.Output) || q.Output == OutputKinds.Value || info.Outputs.Contains(OutputKinds.Value),
                    $"{t.Code}/{m}: đầu ra {q.Output}"));
            }
        string[] old = ["VW_PIEZOMETER", "VW_CRACKMETER", "VW_STRAIN", "VW_EARTH_PRESSURE", "VW_LOAD_CELL", "VW_EXTENSOMETER_2", "VW_EXTENSOMETER_3", "VW_EXTENSOMETER_4",
            "MA_SENSOR", "MA_TILT_2AXIS", "V_SENSOR"];
        Assert.All(old, c => Assert.NotNull(SetupLibrary.Sensor(c)));
        Assert.True(SignalKinds.Fits(SignalKinds.Thermistor, ChannelKinds.VibratingWire));
        Assert.False(SignalKinds.Fits(SignalKinds.Thermistor, ChannelKinds.Analog));
        Assert.Equal(("temperature", "°C"), SignalKinds.Raw(SignalKinds.Thermistor));
        // nhóm A: 13 loại của chủ dự án = 20 mã (Inclinometer/Tiltmeter 1–2 trục, Extensometer 1–6 điểm, Weir chữ V/chữ nhật); nhóm B: 5 loại + 2 trục + 2 "tự chọn"
        Assert.Equal((22, 12), (SetupLibrary.SensorTypes.Count(t => t.Group == "VW"), SetupLibrary.SensorTypes.Count(t => t.Group == "ANALOG")));
    }
}
