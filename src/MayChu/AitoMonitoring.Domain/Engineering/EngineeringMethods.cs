namespace AitoMonitoring.Domain.Engineering;

/// <summary>Chất lượng kết quả kỹ thuật (ICD-R01-05 §6; SE-ICD-030). Thiếu dữ liệu là UNAVAILABLE, không bao giờ là số 0.</summary>
public static class ResultQuality
{
    public const string Valid = "VALID";
    public const string Suspect = "SUSPECT";
    public const string Invalid = "INVALID";
    public const string NotEvaluated = "NOT_EVALUATED";
    public const string Unavailable = "UNAVAILABLE";
}

/// <summary>Loại đầu ra của phép tính (thứ nguyên của phép đo đầu ra được kiểm ở API).</summary>
public static class OutputKinds
{
    public const string Pressure = "PRESSURE";
    public const string WaterLevel = "WATER_LEVEL";
    public const string Displacement = "DISPLACEMENT";
    public const string Strain = "STRAIN";
    public const string Force = "FORCE";
    public const string Temperature = "TEMPERATURE";
    /// <summary>Đại lượng tuyến tính của transmitter analog – thứ nguyên theo đơn vị đầu ra của hồ sơ hiệu chuẩn.</summary>
    public const string Value = "VALUE";
}

/// <summary>Loại tín hiệu đầu vào chính (SE-ICD-009/010). Đơn vị cụ thể lấy từ đại lượng của phép đo đầu vào, quy về đơn vị chuẩn của phương pháp.</summary>
public static class InputKinds
{
    public const string Frequency = "FREQUENCY";   // Hz
    public const string Current = "CURRENT";       // mA
    public const string Voltage = "VOLTAGE";       // V
    public const string Resistance = "RESISTANCE"; // Ω
    /// <summary>Nhiệt độ (°C) đã quy đổi sẵn từ nhiệt điện trở của kênh dây rung (loại cảm biến Temperature).</summary>
    public const string Temperature = "TEMPERATURE"; // °C
}

/// <summary>Chính sách zero của công thức đa thức (QĐ-SE-01; F-004/F-013; SE-ICD-021).</summary>
public static class ZeroPolicies
{
    /// <summary>C tính lại để kết quả = 0 tại số đọc zero hiện trường đã duyệt (sai khác so với lúc lắp).</summary>
    public const string FieldZeroDelta = "FIELD_ZERO_DELTA";
    /// <summary>Dùng hệ số C của chứng chỉ (giá trị tuyệt đối theo chứng chỉ, không trừ zero lần nữa).</summary>
    public const string CertificateAbsolute = "CERTIFICATE_ABSOLUTE";
}

/// <summary>Chế độ khí áp (QĐ-SE-03; F-003; SE-ICD-008). Không trừ khí áp hai lần.</summary>
public static class BarometricModes
{
    public const string None = "NONE";
    /// <summary>Cảm biến kín (unvented): trừ (S1 − S0)·Fbar; cần phép đo khí áp cùng thời điểm và S0 tại zero.</summary>
    public const string UnventedDelta = "UNVENTED_DELTA";
    /// <summary>Cảm biến thông hơi: khí áp đã cân bằng qua ống thông – không trừ.</summary>
    public const string Vented = "VENTED";
}

/// <summary>Nguồn cao độ đầu đo cho mực nước tuyệt đối (QĐ-SE-05).</summary>
public static class ElevationSources
{
    /// <summary>Vị trí chiều sâu ĐÃ DUYỆT của cảm biến tại thời điểm đo (geo.depth_position, có mốc cao độ).</summary>
    public const string DepthPosition = "DEPTH_POSITION";
    /// <summary>Cũ (trước QĐ-SE-05) – giữ để tính lại công thức đã duyệt; không cho tạo mới.</summary>
    public const string ManualLegacy = "MANUAL";
}

/// <summary>
/// Một phương pháp tính trong sổ đăng ký (QĐ-SE-02; SE-SRS-004, SE-ICD-004): mã bất biến + phiên bản, mã công thức F-xxx của gói SENSOR_ENGINE R01,
/// nhóm/hãng/model áp dụng (tham khảo – ràng buộc thật qua hồ sơ cảm biến), loại đầu vào, hệ số bắt buộc/tùy chọn kèm thứ nguyên, có dùng zero hay không.
/// Không có biểu thức tự do (REQ-ENG-003). AliasOf ≠ null: mã cũ, tính đúng như phương pháp đích (giữ kết quả đã tính).
/// </summary>
public sealed record MethodInfo(
    string Code,
    string SensorGroup,
    string Description,
    IReadOnlyList<string> RequiredCoefficients,
    IReadOnlyList<string> OptionalCoefficients,
    IReadOnlyList<string> Outputs,
    string Source,
    string Version = "1",
    IReadOnlyList<string>? FormulaIds = null,
    string InputKind = InputKinds.Frequency,
    bool RequiresZero = true,
    IReadOnlyDictionary<string, string>? CoefficientDimensions = null,
    string? AliasOf = null,
    bool SupportsBarometric = false,
    bool SupportsZeroPolicy = false,
    string TemperatureCoefficient = "K");

/// <summary>Hệ số từ hồ sơ hiệu chuẩn do AITOGY thiết lập; OutputUnit là đơn vị đầu ra; CoefficientUnits (tùy chọn) ghi đơn vị từng hệ số (SE-SRS-019).</summary>
public sealed record Calibration(IReadOnlyDictionary<string, double> Coefficients, string OutputUnit, IReadOnlyDictionary<string, string>? CoefficientUnits = null);

/// <summary>Số đọc zero đã duyệt (REQ-ENG-006): R0 (digit theo cùng quy ước DigitScale), T0 (°C), S0 khí áp tại zero, loại zero FACTORY/FIELD (SE-ICD-005).</summary>
public sealed record ZeroReading(double R0Digit, double? T0Celsius, double? BarometerAtZero = null, string Kind = "FIELD");

/// <summary>
/// Tham số công thức (không thuộc chứng chỉ). Giữ nguyên thứ tự cũ để tương thích; trường mới ở cuối, null = mặc định của phương pháp.
/// DigitScale: R = f²·DigitScale (mặc định 0,001 – "digit" Hz²/1000, F-001). Đặt 1 khi hệ số tính theo Hz² (EDS-20V GF/Hz², F-020).
/// </summary>
public sealed record FormulaParameters(string Output, bool TemperatureCorrection, double? WaterFactorMPerKPa = null, double? SensorElevationM = null, bool RelativeLevel = false,
    double? DigitScale = null, string? ZeroPolicy = null, string? BarometricMode = null, double? BarometerFactor = null, Guid? BarometerMeasurementId = null,
    double? WaterDensityKgM3 = null, double? GravityMS2 = null, string? ElevationSource = null, double? LoopFaultLowMa = null, double? LoopFaultHighMa = null);

/// <summary>
/// Đầu vào một thời điểm đo: giá trị chính đã quy về đơn vị chuẩn của phương pháp (Hz, mA, V, Ω), nhiệt độ (°C), khí áp (đơn vị của S0) cùng thời điểm; null = thiếu.
/// </summary>
public sealed record MethodInput(double? FrequencyHz, double? TemperatureC, string? FrequencyNote = null, string? TemperatureNote = null, double? Barometer = null, string? BarometerNote = null)
{
    /// <summary>Giá trị đầu vào chính (tên cũ FrequencyHz giữ cho tương thích).</summary>
    public double? Primary => FrequencyHz;
}

public sealed record MethodResult(double? Value, string Unit, string Quality, string? Reason, IReadOnlyDictionary<string, double>? Intermediate = null)
{
    /// <summary>So sánh theo NỘI DUNG (kể cả giá trị trung gian) – để kiểm tính tất định (ICD05-T10).</summary>
    public bool Equals(MethodResult? o) => o is not null && Nullable.Equals(Value, o.Value) && Unit == o.Unit && Quality == o.Quality && Reason == o.Reason
        && (Intermediate is null ? o.Intermediate is null : o.Intermediate is not null && Intermediate.Count == o.Intermediate.Count
            && Intermediate.All(kv => o.Intermediate.TryGetValue(kv.Key, out var v) && v.Equals(kv.Value)));
    public override int GetHashCode() => HashCode.Combine(Value, Unit, Quality, Reason, Intermediate?.Count ?? -1);
}

/// <summary>
/// Thư viện phương pháp tính – sổ đăng ký theo SENSOR_ENGINE R01 (rfcode/7; QĐ-SE-01…07 duyệt 24/11/2026). Hàm thuần, tất định (ICD05-T10).
/// Chủ dự án 24/11/2026: hệ số do AITOGY thiết lập là căn cứ – không chặn vì thiếu tệp chứng chỉ hãng (QĐ-SE-07 điều chỉnh).
/// QA cơ bản (BASIC-2): thiếu đầu vào, ngoài miền xác định (Hz ≤ 0, Ω ≤ 0, vòng dòng lỗi), cờ nghi ngờ nguồn, thiếu nhiệt/khí áp khi bắt buộc.
/// </summary>
public static class EngineeringMethods
{
    public const string QaRuleVersion = "BASIC-2";
    public const double DefaultDigitScale = 1e-3;
    /// <summary>NAMUR NE43: tín hiệu &lt; 3,6 mA hoặc &gt; 21 mA là lỗi vòng (mặc định khi hồ sơ không nêu dải lỗi của hãng).</summary>
    public const double NamurLowMa = 3.6, NamurHighMa = 21.0;
    /// <summary>F-021: hằng số trong công thức Steinhart-Hart của tài liệu Encardio EDS-20V-E (giữ đúng 273,2 như hãng).</summary>
    public const double ThermistorKelvinOffset = 273.2;

    // Mã cũ (G3 đợt 1) – bí danh, kết quả giữ nguyên
    public const string BgkLinear = "VW_BGK_LINEAR";
    public const string BgkPoly2 = "VW_BGK_POLY2";
    public const string GeositerCrack = "VW_GEOSITER_CRACK_LINEAR";
    // Sổ đăng ký R02
    public const string VwLinear = "VW_LINEAR";
    public const string VwPoly2 = "VW_POLY2";
    public const string VwLinearKb = "VW_LINEAR_KB";
    public const string VwLinearKbReversed = "VW_LINEAR_KB_REVERSED";
    public const string Geokon4420 = "VW_GEOKON_4420_KR";
    public const string ConcreteStrain = "VW_CONCRETE_STRAIN";
    public const string Analog420 = "ANALOG_CURRENT_4_20";
    public const string AnalogVoltage = "ANALOG_VOLTAGE";
    public const string ThermistorSh = "THERMISTOR_SH";
    // Danh mục cấu trúc lại 25/11/2026 (chủ dự án: "cấu trúc sẵn theo các hãng nổi tiếng")
    public const string VwTiltDeflection = "VW_TILT_DEFLECTION";
    public const string VwWeirVNotch = "VW_WEIR_VNOTCH";
    public const string VwWeirRect = "VW_WEIR_RECT";
    public const string TemperatureDirect = "TEMPERATURE_DIRECT";
    /// <summary>Gia tốc trọng trường chuẩn (CGPM 1901) – mặc định khi hồ sơ không nhập g tại chỗ (ISO 1438 dùng g tại vị trí đo).</summary>
    public const double StandardGravity = 9.80665;

    private const string SrcR01 = "AitoMonitoring SENSOR_ENGINE R01 (rfcode/7) – Thư viện công thức nguồn hãng";
    private static readonly string[] PressureOuts = [OutputKinds.Pressure, OutputKinds.WaterLevel];
    private static readonly string[] VwOuts = [OutputKinds.Pressure, OutputKinds.WaterLevel, OutputKinds.Displacement, OutputKinds.Strain, OutputKinds.Force, OutputKinds.Value];

    public static readonly IReadOnlyList<MethodInfo> All =
    [
        new(VwLinear, "VW", "V = G·(R1 − R0) + K·(T1 − T0) [− (S1 − S0)·Fbar]; R = f²·DigitScale", ["G"], ["K"], VwOuts,
            SrcR01 + " – F-002/005/009/012/015/016/020; Geokon 4500/4800/4420, Geositer GS-P01/VWJM01/SG02, Encardio EDS-20V",
            "1", ["F-002", "F-003", "F-005", "F-009", "F-012", "F-015", "F-016", "F-020"], InputKinds.Frequency, true,
            new Dictionary<string, string> { ["G"] = "đơn vị đầu ra / digit", ["K"] = "đơn vị đầu ra / °C" }, SupportsBarometric: true),
        new(VwPoly2, "VW", "V = A·R1² + B·R1 + C + K·(T1 − T0) [− (S1 − S0)·Fbar]; C theo chính sách zero (FIELD_ZERO_DELTA | CERTIFICATE_ABSOLUTE)", ["A", "B"], ["C", "K"], VwOuts,
            SrcR01 + " – F-004/011/013", "1", ["F-004", "F-011", "F-013"], InputKinds.Frequency, true,
            new Dictionary<string, string> { ["A"] = "đơn vị đầu ra / digit²", ["B"] = "đơn vị đầu ra / digit", ["C"] = "đơn vị đầu ra", ["K"] = "đơn vị đầu ra / °C" },
            SupportsBarometric: true, SupportsZeroPolicy: true),
        new(VwLinearKb, "VW", "V = K·(Fi − F0) + b·(Ti − T0); F = f²·DigitScale (Geositer Earth Pressure, nhãn K/b theo chứng chỉ)", ["K"], ["b"], VwOuts,
            SrcR01 + " – F-014", "1", ["F-014"], InputKinds.Frequency, true,
            new Dictionary<string, string> { ["K"] = "đơn vị đầu ra / digit", ["b"] = "đơn vị đầu ra / °C" }, TemperatureCoefficient: "b"),
        new(VwLinearKbReversed, "VW", "N = K·(F0 − Fi) + b·(Ti − T0) (Geositer GS-RSM01 – chiều số đọc NGƯỢC)", ["K"], ["b"], VwOuts,
            SrcR01 + " – F-017", "1", ["F-017"], InputKinds.Frequency, true,
            new Dictionary<string, string> { ["K"] = "đơn vị đầu ra / digit", ["b"] = "đơn vị đầu ra / °C" }, TemperatureCoefficient: "b"),
        new(Geokon4420, "VW-JM", "D = (R1 − R0)·G + K(R1)·(T1 − T0); K(R1) = (R1·M + B)·G (M, B theo dải hành trình model 4420)", ["G", "M", "B"], [], [OutputKinds.Displacement],
            SrcR01 + " – F-010 (Geokon 4420)", "1", ["F-010"], InputKinds.Frequency, true,
            new Dictionary<string, string> { ["G"] = "mm / digit", ["M"] = "1/digit/°C (theo bảng model)", ["B"] = "1/°C (theo bảng model)" }),
        new(ConcreteStrain, "VW-SG", "ε = (R1 − R0)·B + (T1 − T0)·(CF1 − CF2) (biến dạng do tải trong bê tông)", ["B", "CF1", "CF2"], [], [OutputKinds.Strain],
            SrcR01 + " – F-007 (Geokon 4000)", "1", ["F-007"], InputKinds.Frequency, true,
            new Dictionary<string, string> { ["B"] = "µε / đơn vị số đọc", ["CF1"] = "µε/°C (thiết bị)", ["CF2"] = "µε/°C (bê tông thực tế)" }),
        new(Analog420, "ANALOG", "x = X_LOW + (I − 4)/16·(X_HIGH − X_LOW); I (mA), lỗi vòng ngoài [3,6; 21] mA hoặc dải hãng", ["X_LOW", "X_HIGH"], [], [OutputKinds.Value, OutputKinds.Pressure, OutputKinds.WaterLevel, OutputKinds.Displacement, OutputKinds.Temperature, OutputKinds.Force],
            SrcR01 + " – F-024", "1", ["F-024"], InputKinds.Current, false,
            new Dictionary<string, string> { ["X_LOW"] = "đơn vị đầu ra tại 4 mA", ["X_HIGH"] = "đơn vị đầu ra tại 20 mA" }),
        new(AnalogVoltage, "ANALOG", "x = X_LOW + (U − V_LOW)/(V_HIGH − V_LOW)·(X_HIGH − X_LOW); U (V)", ["V_LOW", "V_HIGH", "X_LOW", "X_HIGH"], [], [OutputKinds.Value, OutputKinds.Pressure, OutputKinds.WaterLevel, OutputKinds.Displacement, OutputKinds.Temperature, OutputKinds.Force],
            SrcR01 + " – F-025", "1", ["F-025"], InputKinds.Voltage, false,
            new Dictionary<string, string> { ["V_LOW"] = "V", ["V_HIGH"] = "V", ["X_LOW"] = "đơn vị đầu ra", ["X_HIGH"] = "đơn vị đầu ra" }),
        new(ThermistorSh, "THERMISTOR", "T = 1/(A + B·ln R + C·(ln R)³) − 273,2 (°C); R (Ω)", ["A", "B", "C"], [], [OutputKinds.Temperature],
            SrcR01 + " – F-021 (Encardio EDS-20V-E thermistor)", "1", ["F-021"], InputKinds.Resistance, false,
            new Dictionary<string, string> { ["A"] = "1/K", ["B"] = "1/K", ["C"] = "1/K" }),
        // ---- danh mục cấu trúc lại 25/11/2026 – công thức nguyên văn tài liệu hãng / tiêu chuẩn
        new(VwTiltDeflection, "VW-IPI", "θ = G·(R1 − R0) + K·(T1 − T0) (°); D = L·sin θ (chuyển vị ngang của đoạn, cùng đơn vị với L)", ["G", "L"], ["K"],
            [OutputKinds.Displacement],
            "Geokon Model 6300 Vibrating Wire In-Place Inclinometer Instruction Manual, Doc Rev Q.1 (05/06/26), §4.1 Equation 1, §4.2 Equation 3 (K = 0,5·G), §4.3 Equation 4",
            "1", ["GEOKON-6300-EQ1", "GEOKON-6300-EQ3", "GEOKON-6300-EQ4"], InputKinds.Frequency, true,
            new Dictionary<string, string> { ["G"] = "° / digit", ["L"] = "đơn vị đầu ra (khoảng cách giữa hai khớp)", ["K"] = "° / °C" }),
        new(VwWeirVNotch, "VW-WEIR", "H = G·(R1 − R0) + E (mm); Q = Cd·(8/15)·tan(θ/2)·√(2g)·(H + kh)^2,5 (m³/s; H, kh đổi ra m)", ["G", "E", "CD", "THETA", "KH"], ["GACC"],
            [OutputKinds.Value],
            "Geokon Model 4675LV Weir Monitor Instruction Manual, Doc Rev N.2 (05/29/26), §4.1 Equation 1 (H = (R1 − R0)·G + E); " +
            "ISO 1438:2017 §10.5 Kindsvater-Shen, Formula (19)–(21): Cd theo Hình 8 (90°) / Hình 9, kh theo Hình 10 (90° → 0,85 mm); giới hạn §10.5.3: 20°–100°, h ≥ 0,06 m",
            "1", ["GEOKON-4675LV-EQ1", "ISO1438-2017-F19"], InputKinds.Frequency, true,
            new Dictionary<string, string> { ["G"] = "mm / digit", ["E"] = "mm (cột nước trên đỉnh chữ V lúc đọc R0)", ["CD"] = "hệ số lưu lượng Cd (ISO 1438 Hình 8/9)",
                ["THETA"] = "° (góc chữ V, 20–100)", ["KH"] = "mm (ISO 1438 Hình 10)", ["GACC"] = "m/s² (mặc định 9,80665)" }),
        new(VwWeirRect, "VW-WEIR", "H = G·(R1 − R0) + E (mm); Q = Cd·(2/3)·√(2g)·(b + kb)·(H + kh)^1,5 (m³/s; b, kb, H, kh đổi ra m)", ["G", "E", "CD", "B", "KB", "KH"], ["GACC"],
            [OutputKinds.Value],
            "Geokon Model 4675LV Weir Monitor Instruction Manual, Doc Rev N.2 (05/29/26), §4.1 Equation 1; " +
            "ISO 1438:2017 §9.6 Kindsvater-Carter, Formula (1)–(4): Cd theo Hình 4, kb theo Hình 5, kh = 1 mm",
            "1", ["GEOKON-4675LV-EQ1", "ISO1438-2017-F1"], InputKinds.Frequency, true,
            new Dictionary<string, string> { ["G"] = "mm / digit", ["E"] = "mm (cột nước trên ngưỡng lúc đọc R0)", ["CD"] = "hệ số lưu lượng Cd (ISO 1438 Hình 4)",
                ["B"] = "mm (bề rộng ngưỡng tràn)", ["KB"] = "mm (ISO 1438 Hình 5)", ["KH"] = "mm (ISO 1438: 1 mm)", ["GACC"] = "m/s² (mặc định 9,80665)" }),
        new(TemperatureDirect, "VW-TEMP", "T = T_đo + ΔT (°C) – nhiệt độ từ nhiệt điện trở của kênh dây rung, datalogger/bộ thu đã quy đổi °C", [], ["DT"],
            [OutputKinds.Temperature],
            "Nhiệt điện trở tích hợp cảm biến dây rung (Geokon 3 kΩ – Steinhart-Hart; datalogger quy đổi theo hồ sơ thiết bị); ΔT: hiệu chỉnh lệch do AITOGY nhập",
            "1", ["VW-THERMISTOR-C"], InputKinds.Temperature, false,
            new Dictionary<string, string> { ["DT"] = "°C (hiệu chỉnh lệch, mặc định 0)" }),
        // ---- mã cũ (bí danh – tính như phương pháp đích)
        new(BgkLinear, "VW-PZ", "Bí danh của VW_LINEAR (BGK-4500SV)", ["G"], ["K"], PressureOuts,
            "BGK-4500SV/SVR Installation and Operation Manual Rev. A 2025, §4.1–4.2", "1", ["F-002", "F-012"], AliasOf: VwLinear, SupportsBarometric: true),
        new(BgkPoly2, "VW-PZ", "Bí danh của VW_POLY2 với zero hiện trường (BGK-4500SV)", ["A", "B"], ["K"], PressureOuts,
            "BGK-4500SV/SVR Installation and Operation Manual Rev. A 2025, §4.1–4.2", "1", ["F-004", "F-013"], AliasOf: VwPoly2, SupportsBarometric: true, SupportsZeroPolicy: true),
        new(GeositerCrack, "VW-JM", "Bí danh của VW_LINEAR (Geositer crack meter)", ["G"], ["K"], [OutputKinds.Displacement],
            "Geositer Vibrating Wire Crack Meter manual, §5.1 (Formula 1–3)", "1", ["F-015"], AliasOf: VwLinear),
    ];

    public static MethodInfo? Find(string code) => All.FirstOrDefault(m => m.Code == code);

    /// <summary>Mã phương pháp thực thi (giải bí danh).</summary>
    public static string Resolve(string code) => Find(code)?.AliasOf ?? code;

    /// <summary>Digit (frequency modulus) = f² / 1000 (F-001).</summary>
    public static double Digit(double frequencyHz) => frequencyHz * frequencyHz / 1000.0;

    /// <summary>Kiểm tra cấu hình trước khi duyệt/chạy. Trả danh sách lỗi (rỗng = hợp lệ).</summary>
    public static IReadOnlyList<string> Validate(string method, Calibration? cal, ZeroReading? zero, FormulaParameters p)
    {
        var errors = new List<string>();
        var m = Find(method);
        if (m is null) { errors.Add($"Phương pháp '{method}' không có trong thư viện"); return errors; }
        var exec = Resolve(method);
        if (!m.Outputs.Contains(p.Output)) errors.Add($"Phương pháp {method} không cho đầu ra {p.Output}");
        if (cal is not null)
        {
            foreach (var c in m.RequiredCoefficients)
                if (!cal.Coefficients.TryGetValue(c, out var v) || !double.IsFinite(v)) errors.Add($"Hồ sơ hiệu chuẩn thiếu hệ số {c}");
            foreach (var c in cal.Coefficients.Keys)
                if (!m.RequiredCoefficients.Contains(c) && !m.OptionalCoefficients.Contains(c)) errors.Add($"Hệ số {c} không thuộc phương pháp {method}");
            if (p.TemperatureCorrection && !cal.Coefficients.ContainsKey(m.TemperatureCoefficient) && exec is VwLinear or VwPoly2 or VwLinearKb or VwLinearKbReversed or VwTiltDeflection)
                errors.Add($"Bật bù nhiệt nhưng hồ sơ không có hệ số {m.TemperatureCoefficient}");
            if (exec == VwPoly2 && EffectiveZeroPolicy(method, p) == ZeroPolicies.CertificateAbsolute && !cal.Coefficients.ContainsKey("C"))
                errors.Add("Chính sách CERTIFICATE_ABSOLUTE cần hệ số C của chứng chỉ");
            if (exec == AnalogVoltage && cal.Coefficients.TryGetValue("V_LOW", out var vl) && cal.Coefficients.TryGetValue("V_HIGH", out var vh) && vl == vh)
                errors.Add("V_LOW phải khác V_HIGH");
            if (exec == Analog420 && cal.Coefficients.TryGetValue("X_LOW", out var xl) && cal.Coefficients.TryGetValue("X_HIGH", out var xh) && xl == xh)
                errors.Add("X_LOW phải khác X_HIGH");
            if (exec is VwWeirVNotch or VwWeirRect)
            {
                if (cal.Coefficients.TryGetValue("CD", out var cd) && !(cd > 0 && cd < 1)) errors.Add("Hệ số lưu lượng Cd phải trong (0; 1)");
                if (exec == VwWeirVNotch && cal.Coefficients.TryGetValue("THETA", out var th) && th is < 20 or > 100)
                    errors.Add("Góc chữ V phải 20°–100° (ISO 1438:2017 §10.5.3)");
                if (exec == VwWeirRect && cal.Coefficients.TryGetValue("B", out var bw) && !(bw > 0)) errors.Add("Bề rộng ngưỡng tràn b phải > 0");
                if (cal.Coefficients.TryGetValue("GACC", out var ga) && !(ga is > 9.7 and < 9.9)) errors.Add("Gia tốc trọng trường g phải trong 9,7–9,9 m/s²");
            }
            if (exec == VwTiltDeflection && cal.Coefficients.TryGetValue("L", out var len) && !(len > 0)) errors.Add("Khoảng cách giữa hai khớp L phải > 0");
        }
        var usesTemp = exec is VwLinear or VwPoly2 or VwLinearKb or VwLinearKbReversed or Geokon4420 or ConcreteStrain or VwTiltDeflection;
        if (exec is Geokon4420 or ConcreteStrain && !p.TemperatureCorrection) errors.Add($"Phương pháp {method} bắt buộc có nhiệt độ (bù nhiệt là một phần công thức)");
        if (!usesTemp && p.TemperatureCorrection) errors.Add($"Phương pháp {method} không dùng nhiệt độ");
        if (m.RequiresZero && p.TemperatureCorrection && zero is { T0Celsius: null }) errors.Add("Bật bù nhiệt nhưng zero không có nhiệt độ ban đầu T0");
        if (p.DigitScale is { } ds && (!double.IsFinite(ds) || ds <= 0)) errors.Add("DigitScale phải > 0");
        if (p.DigitScale is not null && m.InputKind != InputKinds.Frequency) errors.Add("DigitScale chỉ dùng cho cảm biến dây rung");

        // Chính sách zero (QĐ-SE-01)
        if (p.ZeroPolicy is not null)
        {
            if (!m.SupportsZeroPolicy) errors.Add($"Phương pháp {method} không có chính sách zero");
            else if (p.ZeroPolicy is not (ZeroPolicies.FieldZeroDelta or ZeroPolicies.CertificateAbsolute)) errors.Add("ZeroPolicy: FIELD_ZERO_DELTA hoặc CERTIFICATE_ABSOLUTE");
        }
        else if (exec == VwPoly2 && method != BgkPoly2) errors.Add("Công thức đa thức phải chọn chính sách zero (FIELD_ZERO_DELTA hoặc CERTIFICATE_ABSOLUTE)");

        // Khí áp (QĐ-SE-03)
        var baro = p.BarometricMode ?? BarometricModes.None;
        if (baro is not (BarometricModes.None or BarometricModes.UnventedDelta or BarometricModes.Vented)) errors.Add("BarometricMode: NONE, UNVENTED_DELTA hoặc VENTED");
        else if (baro != BarometricModes.None && !m.SupportsBarometric) errors.Add($"Phương pháp {method} không có hiệu chỉnh khí áp");
        if (baro == BarometricModes.UnventedDelta)
        {
            if (p.BarometerFactor is not { } fb || !double.IsFinite(fb)) errors.Add("Khí áp UNVENTED_DELTA cần hệ số Fbar (quy đổi đơn vị khí áp → đơn vị đầu ra)");
            if (p.BarometerMeasurementId is null) errors.Add("Khí áp UNVENTED_DELTA cần chọn phép đo khí áp");
            if (zero is { BarometerAtZero: null }) errors.Add("Khí áp UNVENTED_DELTA cần khí áp S0 tại thời điểm zero");
        }

        // Analog
        if (p.LoopFaultLowMa is not null || p.LoopFaultHighMa is not null)
        {
            if (exec != Analog420) errors.Add("Dải lỗi vòng chỉ dùng cho 4–20 mA");
            else if ((p.LoopFaultLowMa ?? NamurLowMa) >= 4 || (p.LoopFaultHighMa ?? NamurHighMa) <= 20) errors.Add("Dải lỗi vòng phải bao ngoài 4–20 mA");
        }

        // Mực nước (F-029/F-030, QĐ-SE-05)
        if (p.Output == OutputKinds.WaterLevel)
        {
            var hasF = p.WaterFactorMPerKPa is > 0;
            var hasRhoG = p.WaterDensityKgM3 is > 0 && p.GravityMS2 is > 0;
            if (!hasF && !hasRhoG) errors.Add("Đầu ra mực nước cần hệ số F (m/kPa) hoặc ρ (kg/m³) và g (m/s²) của dự án – không có mặc định (SE-ICD-011)");
            if (hasF && hasRhoG) errors.Add("Chỉ chọn một: hệ số F hoặc ρ, g");
            if (!p.RelativeLevel)
            {
                var src = p.ElevationSource ?? (p.SensorElevationM is null ? null : ElevationSources.ManualLegacy);
                if (src == ElevationSources.ManualLegacy && p.SensorElevationM is null) errors.Add("Cao độ đầu đo thủ công bị thiếu");
                else if (src is null) errors.Add("Mực nước tuyệt đối cần cao độ đầu đo: ElevationSource = DEPTH_POSITION (vị trí chiều sâu đã duyệt) – hoặc chọn mực nước tương đối");
                else if (src is not (ElevationSources.DepthPosition or ElevationSources.ManualLegacy)) errors.Add("ElevationSource: DEPTH_POSITION");
            }
        }
        return errors;
    }

    public static string EffectiveZeroPolicy(string method, FormulaParameters p) =>
        p.ZeroPolicy ?? (method == BgkPoly2 ? ZeroPolicies.FieldZeroDelta : "");

    /// <summary>
    /// Tính một thời điểm. pressureToKPa: hệ số đổi đơn vị đầu ra chứng chỉ (kPa/MPa) → kPa (mực nước); tipElevationM: cao độ đầu đo đã duyệt tại thời điểm đo (QĐ-SE-05).
    /// </summary>
    public static MethodResult Compute(string method, Calibration cal, ZeroReading? zero, FormulaParameters p, MethodInput input, double? pressureToKPa = null, double? tipElevationM = null)
    {
        var info = Find(method) ?? throw new ArgumentException($"Phương pháp không hỗ trợ: {method}");
        var exec = Resolve(method);
        var outUnit = p.Output == OutputKinds.WaterLevel ? "m" : exec is ThermistorSh or TemperatureDirect ? "°C" : exec is VwWeirVNotch or VwWeirRect ? "m3/s" : cal.OutputUnit;
        var c = cal.Coefficients;
        var mid = new Dictionary<string, double>();
        var inWord = info.InputKind switch { InputKinds.Current => "CURRENT", InputKinds.Voltage => "VOLTAGE", InputKinds.Resistance => "RESISTANCE",
            InputKinds.Temperature => "TEMPERATURE", _ => "FREQUENCY" };
        if (input.Primary is not { } x || !double.IsFinite(x)) return new(null, outUnit, ResultQuality.Unavailable, $"INPUT_{inWord}_MISSING");
        if (info.RequiresZero && zero is null) return new(null, outUnit, ResultQuality.Unavailable, "NO_APPROVED_ZERO");
        double? t = input.TemperatureC is { } tc && double.IsFinite(tc) ? tc : null;
        if (p.TemperatureCorrection && t is null) return new(null, outUnit, ResultQuality.Unavailable, "INPUT_TEMPERATURE_MISSING"); // không tự gán 20 °C (REQ-ENG-010)
        double dT() => p.TemperatureCorrection ? t!.Value - zero!.T0Celsius!.Value : 0.0;

        double value;
        switch (exec)
        {
            case VwLinear or VwPoly2 or VwLinearKb or VwLinearKbReversed or Geokon4420 or ConcreteStrain or VwTiltDeflection or VwWeirVNotch or VwWeirRect:
            {
                if (x <= 0) return new(null, outUnit, ResultQuality.Invalid, "INPUT_FREQUENCY_NOT_POSITIVE");
                var scale = p.DigitScale ?? DefaultDigitScale;
                var r1 = x * x * scale;
                var r0 = zero!.R0Digit;
                mid["R1"] = r1; mid["R0"] = r0;
                if (p.TemperatureCorrection) mid["dT"] = dT();
                value = exec switch
                {
                    VwLinear => c["G"] * (r1 - r0) + c.GetValueOrDefault("K") * dT(),
                    VwPoly2 => EffectiveZeroPolicy(method, p) == ZeroPolicies.CertificateAbsolute
                        ? c["A"] * r1 * r1 + c["B"] * r1 + c["C"] + c.GetValueOrDefault("K") * dT()
                        : Poly2(c["A"], c["B"], r1, r0) + c.GetValueOrDefault("K") * dT(),
                    VwLinearKb => c["K"] * (r1 - r0) + c.GetValueOrDefault("b") * dT(),
                    VwLinearKbReversed => c["K"] * (r0 - r1) + c.GetValueOrDefault("b") * dT(),
                    Geokon4420 => (r1 - r0) * c["G"] + (r1 * c["M"] + c["B"]) * c["G"] * dT(),
                    VwTiltDeflection => TiltDeflection(c, r1, r0, dT(), mid),
                    VwWeirVNotch or VwWeirRect => WeirFlow(exec, c, r1, r0, mid),
                    _ => (r1 - r0) * c["B"] + dT() * (c["CF1"] - c["CF2"]), // ConcreteStrain
                };
                if ((p.BarometricMode ?? BarometricModes.None) == BarometricModes.UnventedDelta)
                {
                    if (input.Barometer is not { } s1 || !double.IsFinite(s1)) return new(null, outUnit, ResultQuality.Unavailable, "INPUT_BAROMETER_MISSING");
                    var baro = (s1 - zero.BarometerAtZero!.Value) * p.BarometerFactor!.Value;
                    mid["baro"] = baro;
                    value -= baro;
                }
                break;
            }
            case Analog420:
            {
                var lo = p.LoopFaultLowMa ?? NamurLowMa; var hi = p.LoopFaultHighMa ?? NamurHighMa;
                mid["I_mA"] = x;
                if (x < lo || x > hi) return new(null, outUnit, ResultQuality.Invalid, $"LOOP_FAULT {x.ToString(System.Globalization.CultureInfo.InvariantCulture)} mA");
                value = c["X_LOW"] + (x - 4.0) / 16.0 * (c["X_HIGH"] - c["X_LOW"]);
                break;
            }
            case AnalogVoltage:
                mid["U_V"] = x;
                value = c["X_LOW"] + (x - c["V_LOW"]) / (c["V_HIGH"] - c["V_LOW"]) * (c["X_HIGH"] - c["X_LOW"]);
                break;
            case TemperatureDirect:
                mid["T_in"] = x;
                value = x + c.GetValueOrDefault("DT");
                break;
            case ThermistorSh:
            {
                if (x <= 0) return new(null, outUnit, ResultQuality.Invalid, "INPUT_RESISTANCE_NOT_POSITIVE");
                var ln = Math.Log(x);
                mid["lnR"] = ln;
                value = 1.0 / (c["A"] + c["B"] * ln + c["C"] * ln * ln * ln) - ThermistorKelvinOffset;
                break;
            }
            default: throw new ArgumentException($"Phương pháp không hỗ trợ: {method}");
        }

        if (p.Output == OutputKinds.WaterLevel)
        {
            if (pressureToKPa is not { } toKpa) return new(null, outUnit, ResultQuality.Unavailable, "PRESSURE_UNIT_UNKNOWN");
            var f = p.WaterFactorMPerKPa ?? 1000.0 / (p.WaterDensityKgM3!.Value * p.GravityMS2!.Value); // h[m] = P[Pa]/(ρg) (F-029)
            var head = value * toKpa * f;
            mid["P_kPa"] = value * toKpa; mid["h_m"] = head;
            if (p.RelativeLevel) value = head;
            else
            {
                var z = (p.ElevationSource ?? ElevationSources.ManualLegacy) == ElevationSources.DepthPosition ? tipElevationM : p.SensorElevationM;
                if (z is not { } zt) return new(null, outUnit, ResultQuality.Unavailable, "NO_APPROVED_DEPTH_ELEVATION", mid);
                mid["z_tip"] = zt;
                value = zt + head; // F-030: cao trình đo áp tại vị trí cảm biến
            }
        }
        if (!double.IsFinite(value)) return new(null, outUnit, ResultQuality.Invalid, "RESULT_NOT_FINITE", mid);

        var notes = new List<string>();
        if (IsSuspect(input.FrequencyNote)) notes.Add($"INPUT_{inWord}_SUSPECT");
        if (p.TemperatureCorrection && IsSuspect(input.TemperatureNote)) notes.Add("INPUT_TEMPERATURE_SUSPECT");
        if ((p.BarometricMode ?? BarometricModes.None) == BarometricModes.UnventedDelta && IsSuspect(input.BarometerNote)) notes.Add("INPUT_BAROMETER_SUSPECT");
        if (p.Output == OutputKinds.WaterLevel && p.RelativeLevel) notes.Add("RELATIVE_LEVEL");
        var quality = notes.Any(n => n.EndsWith("_SUSPECT", StringComparison.Ordinal)) ? ResultQuality.Suspect : ResultQuality.Valid;
        return new(value, outUnit, quality, notes.Count == 0 ? null : string.Join(";", notes), mid);
    }

    /// <summary>Geokon 6300 §4.1–4.3: θ = G·(R1 − R0) + K·(T1 − T0) (độ); D = L·sin θ.</summary>
    private static double TiltDeflection(IReadOnlyDictionary<string, double> c, double r1, double r0, double dT, Dictionary<string, double> mid)
    {
        var theta = c["G"] * (r1 - r0) + c.GetValueOrDefault("K") * dT;
        mid["theta_deg"] = theta;
        return c["L"] * Math.Sin(theta * Math.PI / 180.0);
    }

    /// <summary>
    /// Geokon 4675LV §4.1: H = G·(R1 − R0) + E (mm). ISO 1438:2017: chữ V Formula (19) Q = Cd·8/15·tan(θ/2)·√(2g)·he^2,5;
    /// chữ nhật Formula (1) Q = Cd·2/3·√(2g)·be·he^1,5; he = h + kh, be = b + kb (m). Mực nước dưới đỉnh tràn (he ≤ 0) → Q = 0.
    /// </summary>
    private static double WeirFlow(string exec, IReadOnlyDictionary<string, double> c, double r1, double r0, Dictionary<string, double> mid)
    {
        var hMm = c["G"] * (r1 - r0) + c["E"];
        mid["H_mm"] = hMm;
        var he = (hMm + c["KH"]) / 1000.0;
        if (he <= 0) return 0;
        var sq2g = Math.Sqrt(2 * c.GetValueOrDefault("GACC", StandardGravity));
        return exec == VwWeirVNotch
            ? c["CD"] * 8.0 / 15.0 * Math.Tan(c["THETA"] * Math.PI / 360.0) * sq2g * Math.Pow(he, 2.5)
            : c["CD"] * 2.0 / 3.0 * sq2g * ((c["B"] + c["KB"]) / 1000.0) * Math.Pow(he, 1.5);
    }

    /// <summary>Đa thức với zero hiện trường: C tính lại để kết quả = 0 tại R0 (FIELD_ZERO_DELTA).</summary>
    public static double Poly2(double a, double b, double r1, double r0) => a * r1 * r1 + b * r1 - (a * r0 * r0 + b * r0);

    /// <summary>Cờ chất lượng nguồn được coi là nghi ngờ (từ adapter G2).</summary>
    public static bool IsSuspect(string? note) => note is not null &&
        (note.Contains("SUSPECT", StringComparison.Ordinal) || note.Contains("SENTINEL", StringComparison.Ordinal) || note.Contains("DEV_STATUS", StringComparison.Ordinal)
         || note.Contains("REVIEW", StringComparison.Ordinal) || note.Contains("OUT_OF_RANGE", StringComparison.Ordinal) || note.Contains("TEST_REPORT", StringComparison.Ordinal));
}
