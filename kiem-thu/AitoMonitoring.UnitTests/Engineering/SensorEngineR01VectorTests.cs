using AitoMonitoring.Domain.Engineering;
using M = AitoMonitoring.Domain.Engineering.EngineeringMethods;

namespace AitoMonitoring.UnitTests.Engineering;

/// <summary>
/// QĐ-SE-06: vector đối chứng SENSOR_ENGINE R01 (rfcode/7 – 06_KiemThu/Vectors_DoiChung_R01.json) chạy qua mã sản xuất.
/// Mức PASSED_SIMULATION (SE-SRS-052) – không phải đối chiếu phần cứng. Đầu vào đưa dạng tần số Hz như dữ liệu thật (R = f²·DigitScale).
/// Chưa có phương pháp (ghi rõ, không giả đạt): V006 load cell nhiều phần tử, V019/V020 đại lượng dẫn xuất nhiều đầu vào.
/// </summary>
public sealed class SensorEngineR01VectorTests
{
    private static double Hz(double digit, double scale = 1e-3) => Math.Sqrt(digit / scale);
    private static Calibration Cal(string unit, params (string K, double V)[] c) => new(c.ToDictionary(x => x.K, x => x.V), unit);
    private static readonly FormulaParameters PNoT = new(OutputKinds.Pressure, false);

    private static double V(MethodResult r)
    {
        Assert.True(r.Value is not null, $"{r.Quality} {r.Reason}");
        return r.Value!.Value;
    }

    [Fact] public void V001_Digit() => Assert.Equal(4000.0, M.Digit(2000), 12);

    [Theory] // V002 / V004 / V007 / V009 / V010 – tuyến tính G(R1−R0), giữ dấu G của chứng chỉ
    [InlineData("V002", 7000, 8000, -0.1, 100, 1e-9)]
    [InlineData("V004", 7390, 9101, -0.1192, 203.9512, 1e-9)]
    [InlineData("V007", 6000, 4200, 0.01211, 21.798, 1e-9)]
    [InlineData("V009", 8146.6, 9113.4, -0.1039987, 100.546, 0.01)]
    [InlineData("V010", 3789.3, 2850.8, 0.01069419, 10.035, 0.01)]
    public void TuyenTinh(string id, double r1, double r0, double g, double expected, double tol)
    {
        var r = M.Compute(M.VwLinear, Cal("kPa", ("G", g)), new ZeroReading(r0, null), PNoT, new MethodInput(Hz(r1), null));
        Assert.True(Math.Abs(V(r) - expected) <= tol, $"{id}: {r.Value} ≠ {expected}");
        Assert.Equal(r1, r.Intermediate!["R1"], 6); // SE-SRS-036 giá trị trung gian
    }

    [Fact] // V003 – khí áp UNVENTED_DELTA: (R1−R0)G + (T1−T0)K − (S1−S0)Fbar = 98,5
    public void V003_KhiAp()
    {
        var p = new FormulaParameters(OutputKinds.Pressure, true, BarometricMode: BarometricModes.UnventedDelta, BarometerFactor: 1, BarometerMeasurementId: Guid.NewGuid());
        var cal = Cal("kPa", ("G", -0.1), ("K", 0.1));
        var z = new ZeroReading(8000, 20, BarometerAtZero: 100);
        Assert.Empty(M.Validate(M.VwLinear, cal, z, p));
        Assert.Equal(98.5, V(M.Compute(M.VwLinear, cal, z, p, new MethodInput(Hz(7000), 25, Barometer: 102))), 9);
        // thiếu S1 cùng thời điểm → không tính (không tự lấy khí áp chuẩn)
        Assert.Equal("INPUT_BAROMETER_MISSING", M.Compute(M.VwLinear, cal, z, p, new MethodInput(Hz(7000), 25)).Reason);
        // thiếu S0 tại zero → lỗi cấu hình; vented → không trừ khí áp
        Assert.Contains(M.Validate(M.VwLinear, cal, new ZeroReading(8000, 20), p), e => e.Contains("S0"));
        var vented = p with { BarometricMode = BarometricModes.Vented, BarometerFactor = null, BarometerMeasurementId = null };
        Assert.Equal(100.5, V(M.Compute(M.VwLinear, cal, z, vented, new MethodInput(Hz(7000), 25, Barometer: 102))), 9);
    }

    [Fact] // V005 – biến dạng bê tông do tải: (R1−R0)B + (T1−T0)(CF1−CF2) = −73
    public void V005_BeTong()
    {
        var r = M.Compute(M.ConcreteStrain, Cal("µε", ("B", 0.91), ("CF1", 12.2), ("CF2", 10.4)), new ZeroReading(3000, 20),
            new FormulaParameters(OutputKinds.Strain, true), new MethodInput(Hz(2900), 30));
        Assert.Equal(-73, V(r), 9);
    }

    [Fact] // V008 – Geokon 4420: (R1−R0)G + ((R1·M + B)·G)(T1−T0) ≈ −7,8842
    public void V008_Geokon4420()
    {
        var r = M.Compute(M.Geokon4420, Cal("mm", ("G", 0.0473), ("M", 0.000396), ("B", -0.4428)), new ZeroReading(4773, 20.3),
            new FormulaParameters(OutputKinds.Displacement, true), new MethodInput(Hz(4589), 32.9));
        Assert.True(Math.Abs(V(r) - -7.8842) <= 0.0005, $"{r.Value}");
        Assert.Contains(M.Validate(M.Geokon4420, null, null, new FormulaParameters(OutputKinds.Displacement, false)), e => e.Contains("bắt buộc có nhiệt độ"));
    }

    [Fact] // V011 – nhiệt điện trở Steinhart-Hart (hằng 273,2 theo hãng)
    public void V011_NhietDienTro()
    {
        var r = M.Compute(M.ThermistorSh, Cal("°C", ("A", 0.0014051), ("B", 0.0002369), ("C", 1.019e-07)), null,
            new FormulaParameters(OutputKinds.Temperature, false), new MethodInput(3000, null));
        Assert.Equal(24.942042342649188, V(r), 9);
        Assert.Equal(ResultQuality.Invalid, M.Compute(M.ThermistorSh, Cal("°C", ("A", 1), ("B", 1), ("C", 1)), null,
            new FormulaParameters(OutputKinds.Temperature, false), new MethodInput(0, null)).Quality);
    }

    [Theory] // V012 / V013 – 4–20 mA (4 mA không mặc nhiên là 0)
    [InlineData(12, 0, 100, 50)]
    [InlineData(4, -20, 80, -20)]
    public void V012_V013_Analog420(double ma, double lo, double hi, double expected)
    {
        var r = M.Compute(M.Analog420, Cal("kPa", ("X_LOW", lo), ("X_HIGH", hi)), null, new FormulaParameters(OutputKinds.Value, false), new MethodInput(ma, null));
        Assert.Equal(expected, V(r), 9);
    }

    [Theory] // lỗi vòng: ngoài [3,6; 21] mA → INVALID, không công bố số
    [InlineData(2.0)]
    [InlineData(22.5)]
    public void Analog420_LoiVong(double ma)
    {
        var r = M.Compute(M.Analog420, Cal("kPa", ("X_LOW", 0), ("X_HIGH", 100)), null, new FormulaParameters(OutputKinds.Value, false), new MethodInput(ma, null));
        Assert.Equal((null, ResultQuality.Invalid), (r.Value, r.Quality));
        Assert.StartsWith("LOOP_FAULT", r.Reason);
    }

    [Fact] // V014 – điện áp tuyến tính
    public void V014_DienAp() =>
        Assert.Equal(-50, V(M.Compute(M.AnalogVoltage, Cal("mm", ("V_LOW", 0), ("V_HIGH", 10), ("X_LOW", -100), ("X_HIGH", 100)), null,
            new FormulaParameters(OutputKinds.Value, false), new MethodInput(2.5, null))), 9);

    [Fact] // V018 – cột nước h = P/(ρg) với ρ, g của dự án (không mặc định 1000)
    public void V018_CotNuoc()
    {
        var p = new FormulaParameters(OutputKinds.WaterLevel, false, RelativeLevel: true, WaterDensityKgM3: 1000, GravityMS2: 9.81);
        Assert.Empty(M.Validate(M.VwLinear, Cal("kPa", ("G", 1)), new ZeroReading(8000, null), p));
        var r = M.Compute(M.VwLinear, Cal("kPa", ("G", 1)), new ZeroReading(8000, null), p, new MethodInput(Hz(8100), null), pressureToKPa: 1);
        Assert.Equal(10.19367991845056, V(r), 8);
        Assert.Contains(M.Validate(M.VwLinear, null, null, new FormulaParameters(OutputKinds.WaterLevel, false, RelativeLevel: true)), e => e.Contains("không có mặc định"));
    }

    [Fact] // QĐ-SE-05 – cao trình đo áp H = z_tip + h, z_tip từ vị trí chiều sâu đã duyệt; thiếu → không tính
    public void CaoTrinh_TuViTriChieuSau()
    {
        var p = new FormulaParameters(OutputKinds.WaterLevel, false, WaterFactorMPerKPa: 0.1, ElevationSource: ElevationSources.DepthPosition);
        Assert.Empty(M.Validate(M.VwLinear, Cal("kPa", ("G", 1)), new ZeroReading(8000, null), p));
        var ok = M.Compute(M.VwLinear, Cal("kPa", ("G", 1)), new ZeroReading(8000, null), p, new MethodInput(Hz(8100), null), 1, tipElevationM: 95.0);
        Assert.Equal(105.0, V(ok), 9);
        Assert.Equal(95.0, ok.Intermediate!["z_tip"]);
        var missing = M.Compute(M.VwLinear, Cal("kPa", ("G", 1)), new ZeroReading(8000, null), p, new MethodInput(Hz(8100), null), 1, tipElevationM: null);
        Assert.Equal((null, "NO_APPROVED_DEPTH_ELEVATION"), (missing.Value, missing.Reason));
    }

    [Fact] // QĐ-SE-01 – chính sách zero đa thức: bắt buộc chọn; CERTIFICATE_ABSOLUTE dùng C, không trừ zero lần nữa
    public void DaThuc_ChinhSachZero()
    {
        var cal = Cal("kPa", ("A", 1e-7), ("B", -0.12), ("C", 1000));
        Assert.Contains(M.Validate(M.VwPoly2, cal, new ZeroReading(8500, null), PNoT), e => e.Contains("chính sách zero"));
        var abs = PNoT with { ZeroPolicy = ZeroPolicies.CertificateAbsolute };
        var r = M.Compute(M.VwPoly2, cal, new ZeroReading(8500, null), abs, new MethodInput(Hz(8000), null));
        Assert.Equal(1e-7 * 8000 * 8000 + -0.12 * 8000 + 1000, V(r), 6);
        var field = PNoT with { ZeroPolicy = ZeroPolicies.FieldZeroDelta };
        Assert.Equal(0.0, V(M.Compute(M.VwPoly2, Cal("kPa", ("A", 1e-7), ("B", -0.12)), new ZeroReading(8500, null), field, new MethodInput(Hz(8500), null))), 9);
        Assert.Contains(M.Validate(M.VwPoly2, Cal("kPa", ("A", 1e-7), ("B", -0.12)), new ZeroReading(8500, null), abs), e => e.Contains("hệ số C"));
        // mã cũ VW_BGK_POLY2 giữ hành vi zero hiện trường (kết quả đã tính không đổi)
        Assert.Empty(M.Validate(M.BgkPoly2, Cal("kPa", ("A", 1e-7), ("B", -0.12)), new ZeroReading(8500, null), PNoT));
    }

    [Fact] // F-017 – GS-RSM01 chiều ngược K(F0−Fi); F-014 – K(Fi−F0); nhãn K/b theo chứng chỉ
    public void Geositer_KB_VaChieuNguoc()
    {
        var p = new FormulaParameters(OutputKinds.Force, true);
        var cal = Cal("kN", ("K", 0.5), ("b", 0.2));
        var fwd = V(M.Compute(M.VwLinearKb, cal, new ZeroReading(5000, 20), p, new MethodInput(Hz(5200), 25)));
        var rev = V(M.Compute(M.VwLinearKbReversed, cal, new ZeroReading(5000, 20), p, new MethodInput(Hz(5200), 25)));
        Assert.Equal(0.5 * 200 + 0.2 * 5, fwd, 9);
        Assert.Equal(0.5 * -200 + 0.2 * 5, rev, 9);
    }

    [Fact] // F-020 – EDS-20V GF theo Hz²: DigitScale = 1 → ε = (f1² − f0²)·GF
    public void Eds20v_GfTheoHz2()
    {
        var p = new FormulaParameters(OutputKinds.Strain, false, DigitScale: 1);
        var f0 = 800.0; var f1 = 820.0;
        var r = M.Compute(M.VwLinear, Cal("µε", ("G", 0.004)), new ZeroReading(f0 * f0, null), p, new MethodInput(f1, null));
        Assert.Equal((f1 * f1 - f0 * f0) * 0.004, V(r), 9);
    }

    [Fact] // SE-SRS-050 – sai model (hệ số lạ), thiếu K khi bù nhiệt, thiếu T, sai phương pháp, không bù nhiệt cho analog
    public void CauHinhSai_BiChan()
    {
        Assert.Contains(M.Validate(M.VwLinear, Cal("kPa", ("G", 1), ("CF1", 2)), new ZeroReading(1, null), PNoT), e => e.Contains("CF1"));
        Assert.Contains(M.Validate(M.VwLinear, Cal("kPa", ("G", 1)), new ZeroReading(1, 20), new FormulaParameters(OutputKinds.Pressure, true)), e => e.Contains("hệ số K"));
        Assert.Equal("INPUT_TEMPERATURE_MISSING", M.Compute(M.VwLinear, Cal("kPa", ("G", 1), ("K", 1)), new ZeroReading(1, 20),
            new FormulaParameters(OutputKinds.Pressure, true), new MethodInput(100, null)).Reason);
        Assert.Contains(M.Validate(M.Analog420, null, null, new FormulaParameters(OutputKinds.Value, true)), e => e.Contains("không dùng nhiệt độ"));
        Assert.Contains(M.Validate(M.Analog420, Cal("kPa", ("X_LOW", 5), ("X_HIGH", 5)), null, new FormulaParameters(OutputKinds.Value, false)), e => e.Contains("X_LOW"));
        Assert.Contains(M.Validate(M.ThermistorSh, null, null, new FormulaParameters(OutputKinds.Temperature, false, DigitScale: 1)), e => e.Contains("DigitScale"));
        Assert.Equal("INPUT_CURRENT_MISSING", M.Compute(M.Analog420, Cal("kPa", ("X_LOW", 0), ("X_HIGH", 1)), null, new FormulaParameters(OutputKinds.Value, false), new MethodInput(null, null)).Reason);
    }

    [Fact] // QĐ-SE-02 – sổ đăng ký: mọi phương pháp có phiên bản + mã F-xxx; bí danh trỏ tới phương pháp có thật
    public void SoDangKy_DayDu()
    {
        foreach (var m in M.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(m.Version));
            Assert.NotEmpty(m.FormulaIds!);
            if (m.AliasOf is { } a) Assert.NotNull(M.Find(a));
        }
        Assert.Equal(M.VwLinear, M.Resolve(M.BgkLinear));
        Assert.Equal(M.VwLinear, M.Resolve(M.GeositerCrack));
        Assert.Equal(M.VwPoly2, M.Resolve(M.BgkPoly2));
    }
}
