using AitoMonitoring.Domain.Engineering;
using M = AitoMonitoring.Domain.Engineering.EngineeringMethods;

namespace AitoMonitoring.UnitTests.Engineering;

/// <summary>
/// Phương pháp tính G3 đợt 1. Ca "ví dụ hãng" dùng ĐÚNG số trong tài liệu hãng (REQ-ENG-014); các ca khác dùng hệ số HƯ CẤU
/// chỉ để kiểm logic – không phải hệ số của serial thật nào.
/// </summary>
public sealed class EngineeringMethodsTests
{
    private static Calibration Cal(string unit, params (string K, double V)[] c) => new(c.ToDictionary(x => x.K, x => x.V), unit);
    private static double HzForDigit(double digit) => Math.Sqrt(digit * 1000);

    [Fact] public void Digit_BangF2Chia1000() => Assert.Equal(2500.0, M.Digit(1581.1388300841897), 9);

    /// <summary>
    /// Geositer Crack Meter §5.1 dùng R0 = 3000, R1 = 4100, G = 0.00356 và ghi kết quả "+12.446 mm". Theo đúng công thức
    /// D = (R1 − R0)·G thì 1100 × 0.00356 = 3.916 mm → VÍ DỤ CỦA HÃNG SAI SỐ HỌC (vấn đề G3-R07, đã hỏi hãng).
    /// Kiểm thử khẳng định kết quả theo công thức, KHÔNG theo con số sai trong tài liệu.
    /// </summary>
    [Fact]
    public void KheNut_ViDuTaiLieuHang()
    {
        var r = M.Compute(M.GeositerCrack, Cal("mm", ("G", 0.00356)), new ZeroReading(3000, null),
            new FormulaParameters(OutputKinds.Displacement, TemperatureCorrection: false), new MethodInput(HzForDigit(4100), null));
        Assert.Equal(3.916, r.Value!.Value, 9);
        Assert.NotEqual(12.446, r.Value!.Value, 3);
        Assert.Equal(("mm", ResultQuality.Valid), (r.Unit, r.Quality));
    }

    [Fact] // Bù nhiệt: D = (R1−R0)G + (T1−T0)K
    public void KheNut_BuNhiet()
    {
        var r = M.Compute(M.GeositerCrack, Cal("mm", ("G", 0.00356), ("K", 0.01)), new ZeroReading(3000, 25),
            new FormulaParameters(OutputKinds.Displacement, TemperatureCorrection: true), new MethodInput(HzForDigit(4100), 30));
        Assert.Equal(3.916 + 0.05, r.Value!.Value, 9);
    }

    [Fact] // BGK tuyến tính, hệ số HƯ CẤU
    public void BgkTuyenTinh()
    {
        var r = M.Compute(M.BgkLinear, Cal("kPa", ("G", -0.1), ("K", 0.05)), new ZeroReading(8000, 20),
            new FormulaParameters(OutputKinds.Pressure, true), new MethodInput(HzForDigit(7000), 22));
        Assert.Equal(-0.1 * (7000 - 8000) + 0.05 * 2, r.Value!.Value, 9);
        Assert.Equal("kPa", r.Unit);
    }

    [Fact] // BGK đa thức: tại số đọc zero thì P = 0 (C tính lại từ zero – không dùng C chứng chỉ)
    public void BgkDaThuc_TaiZeroBang0()
    {
        var cal = Cal("kPa", ("A", 1e-7), ("B", -0.12));
        var p = new FormulaParameters(OutputKinds.Pressure, false);
        Assert.Equal(0.0, M.Compute(M.BgkPoly2, cal, new ZeroReading(8500, null), p, new MethodInput(HzForDigit(8500), null)).Value!.Value, 9);
        var r = M.Compute(M.BgkPoly2, cal, new ZeroReading(8500, null), p, new MethodInput(HzForDigit(8000), null));
        Assert.Equal(1e-7 * 8000 * 8000 - 0.12 * 8000 - (1e-7 * 8500 * 8500 - 0.12 * 8500), r.Value!.Value, 9);
    }

    [Fact] // Mực nước: H = P[kPa]·F + H_EL; P chứng chỉ theo MPa được đổi sang kPa bằng hệ số danh mục đơn vị
    public void MucNuoc_DoiDonViVaCaoDo()
    {
        var r = M.Compute(M.BgkLinear, Cal("MPa", ("G", -0.0001)), new ZeroReading(8000, null),
            new FormulaParameters(OutputKinds.WaterLevel, false, WaterFactorMPerKPa: 0.10197, SensorElevationM: 100.0), new MethodInput(HzForDigit(7000), null), pressureToKPa: 1000);
        Assert.Equal(0.1 * 1000 * 0.10197 + 100.0, r.Value!.Value, 9);
        Assert.Equal("m", r.Unit);
        Assert.Null(r.Reason);
        var rel = M.Compute(M.BgkLinear, Cal("MPa", ("G", -0.0001)), new ZeroReading(8000, null),
            new FormulaParameters(OutputKinds.WaterLevel, false, WaterFactorMPerKPa: 0.10197, RelativeLevel: true), new MethodInput(HzForDigit(7000), null), pressureToKPa: 1000);
        Assert.Equal("RELATIVE_LEVEL", rel.Reason);
    }

    [Fact] // ICD05-T03 / REQ-ENG-009: mực nước tuyệt đối thiếu cao độ đầu đo → cấu hình không hợp lệ
    public void MucNuocThieuCaoDo_KhongHopLe() =>
        Assert.Contains(M.Validate(M.BgkLinear, Cal("kPa", ("G", 1)), new ZeroReading(1, null), new FormulaParameters(OutputKinds.WaterLevel, false, 0.10197)),
            e => e.Contains("cao độ đầu đo"));

    [Fact] // REQ-ENG-010: bắt buộc bù nhiệt mà thiếu nhiệt độ → UNAVAILABLE, không gán 20 °C
    public void ThieuNhietDo_KhongGiaDinh()
    {
        var r = M.Compute(M.BgkLinear, Cal("kPa", ("G", 1), ("K", 1)), new ZeroReading(1, 20), new FormulaParameters(OutputKinds.Pressure, true), new MethodInput(100, null));
        Assert.Equal((null, ResultQuality.Unavailable, "INPUT_TEMPERATURE_MISSING"), (r.Value, r.Quality, r.Reason));
    }

    [Theory] // SE-T14: thiếu/NaN không thành 0; tần số ≤ 0 → INVALID
    [InlineData(null, "UNAVAILABLE")]
    [InlineData(double.NaN, "UNAVAILABLE")]
    [InlineData(0.0, "INVALID")]
    [InlineData(-5.0, "INVALID")]
    public void DauVaoXau_KhongTaoSo(double? f, string q)
    {
        var r = M.Compute(M.BgkLinear, Cal("kPa", ("G", 1)), new ZeroReading(1, null), new FormulaParameters(OutputKinds.Pressure, false), new MethodInput(f, null));
        Assert.Null(r.Value);
        Assert.Equal(q, r.Quality);
    }

    [Fact] // SE-T29: đầu vào nghi ngờ → kết quả không VALID
    public void DauVaoNghiNgo_KetQuaSuspect()
    {
        var r = M.Compute(M.BgkLinear, Cal("kPa", ("G", 1)), new ZeroReading(1, null), new FormulaParameters(OutputKinds.Pressure, false), new MethodInput(100, null, "ZERO_FREQUENCY_REVIEW"));
        Assert.Equal(ResultQuality.Suspect, r.Quality);
    }

    [Fact] // REQ-ENG-008: không áp phương pháp piezometer cho đầu ra chuyển vị; chứng chỉ thiếu/thừa hệ số bị chặn
    public void KiemTraCauHinh()
    {
        Assert.NotEmpty(M.Validate(M.BgkLinear, Cal("mm", ("G", 1)), new ZeroReading(1, null), new FormulaParameters(OutputKinds.Displacement, false)));
        Assert.Contains(M.Validate(M.BgkPoly2, Cal("kPa", ("A", 1)), new ZeroReading(1, null), new FormulaParameters(OutputKinds.Pressure, false)), e => e.Contains("thiếu hệ số B"));
        Assert.Contains(M.Validate(M.BgkLinear, Cal("kPa", ("G", 1), ("X", 2)), new ZeroReading(1, null), new FormulaParameters(OutputKinds.Pressure, false)), e => e.Contains("X"));
        Assert.Contains(M.Validate(M.BgkLinear, Cal("kPa", ("G", 1)), new ZeroReading(1, 20), new FormulaParameters(OutputKinds.Pressure, true)), e => e.Contains("hệ số K"));
        Assert.Empty(M.Validate(M.GeositerCrack, Cal("mm", ("G", 0.00356)), new ZeroReading(3000, null), new FormulaParameters(OutputKinds.Displacement, false)));
        Assert.NotEmpty(M.Validate("TU_CHE", null, null, new FormulaParameters(OutputKinds.Pressure, false)));
    }

    [Fact] // ICD05-T10: tất định
    public void TatDinh()
    {
        var a = M.Compute(M.BgkPoly2, Cal("kPa", ("A", 1e-7), ("B", -0.12)), new ZeroReading(8500, null), new FormulaParameters(OutputKinds.Pressure, false), new MethodInput(2800, null));
        var b = M.Compute(M.BgkPoly2, Cal("kPa", ("A", 1e-7), ("B", -0.12)), new ZeroReading(8500, null), new FormulaParameters(OutputKinds.Pressure, false), new MethodInput(2800, null));
        Assert.Equal(a, b);
    }
}
