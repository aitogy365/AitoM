using System.Text.Json.Serialization;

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
    /// <summary>
    /// Cao độ đặt đầu đo nhập ở ô H của hồ sơ hiệu chuẩn (QĐ chủ dự án 26/11/2026 – Q1a: piezometer mọi hãng tính được mực nước;
    /// BGK-4500SV §4.2 H = P·F + HEL, GINTEC XTP Hm = Pm/9,81 + H). Đổi H = phiên bản hiệu chuẩn mới → tính lại.
    /// </summary>
    public const string Calibration = "CALIBRATION_H";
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
    double? WaterDensityKgM3 = null, double? GravityMS2 = null, string? ElevationSource = null, double? LoopFaultLowMa = null, double? LoopFaultHighMa = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<FormulaExtra>? Extras = null);

/// <summary>
/// Đầu vào PHỤ của công thức gộp nhiều dây (25/11/2026): Load Cell nhiều dây (trung bình), Settlement có cảm biến chuẩn, Inclinometer cộng dồn.
/// Mỗi dây phụ giữ kênh, hệ số (hồ sơ hiệu chuẩn) và zero RIÊNG theo phần tử đo (ElementId) của cùng cảm biến; lõi tính đọc số cùng thời điểm đo.
/// </summary>
public sealed record FormulaExtra(string Code, Guid? ElementId, Guid FrequencyMeasurementId, Guid? TemperatureMeasurementId);

/// <summary>Giá trị một đầu vào phụ tại thời điểm đo + hệ số/zero của phần tử đó (hiệu lực tại thời điểm đo).</summary>
public sealed record ExtraInput(string Code, double? FrequencyHz, double? TemperatureC, IReadOnlyDictionary<string, double>? Coefficients, ZeroReading? Zero,
    string? FrequencyNote = null);

/// <summary>
/// Đầu vào một thời điểm đo: giá trị chính đã quy về đơn vị chuẩn của phương pháp (Hz, mA, V, Ω), nhiệt độ (°C), khí áp (đơn vị của S0) cùng thời điểm; null = thiếu.
/// </summary>
public sealed record MethodInput(double? FrequencyHz, double? TemperatureC, string? FrequencyNote = null, string? TemperatureNote = null, double? Barometer = null, string? BarometerNote = null,
    IReadOnlyList<ExtraInput>? Extras = null)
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
    // Đập tràn / máng đo lưu lượng (QĐ 25/11: "nhiều kiểu máng, nhiều công thức") – mực nước từ dây rung (VW_) hoặc 4–20 mA (MA_)
    public const string VwWeirV90Cone = "VW_WEIR_V90_CONE", VwWeirRectIso = "VW_WEIR_RECT_ISO", VwWeirRehbock = "VW_WEIR_REHBOCK",
        VwWeirCipolletti = "VW_WEIR_CIPOLLETTI", VwFlumeParshall = "VW_FLUME_PARSHALL";
    public const string MaWeirVNotch = "MA_WEIR_VNOTCH", MaWeirV90Cone = "MA_WEIR_V90_CONE", MaWeirRect = "MA_WEIR_RECT", MaWeirRectIso = "MA_WEIR_RECT_ISO",
        MaWeirRehbock = "MA_WEIR_REHBOCK", MaWeirCipolletti = "MA_WEIR_CIPOLLETTI", MaFlumeParshall = "MA_FLUME_PARSHALL";
    // Công thức dây rung theo hãng
    /// <summary>Soil Instruments Man106 (MN1114 Rev1.3.0) tr.22: E = G·(R0 − R1), R = f²/1000.</summary>
    public const string VwLinearR0R1 = "VW_LINEAR_R0R1";
    /// <summary>Soil Instruments Man106 (MN1114 Rev1.3.0) tr.21: E = K·(10⁷/P0² − 10⁷/P1²), P = chu kỳ × 10⁷ (s).</summary>
    public const string VwPeriod = "VW_PERIOD_K";
    // Công thức gộp nhiều dây (25/11/2026)
    /// <summary>Geokon 4900 §4 Eq.2/4: số đọc TRUNG BÌNH các dây → L = G·(R̄1 − R̄0) + K·(T1 − T0).</summary>
    public const string VwLoadCellAvg = "VW_LOADCELL_AVG";
    /// <summary>Geokon 4900 §4 Eq.3: L = A·R̄1² + B·R̄1 + C, C tính từ zero hiện trường (R̄0).</summary>
    public const string VwLoadCellAvgPoly = "VW_LOADCELL_AVG_POLY";
    /// <summary>Geokon 4650/4660 §4.1 Eq.1–2: E = E0 − [(R1 − R0)G + (T1 − T0)K] + ΔE_RES; ΔE_RES đo tự động bằng cảm biến chuẩn (lún biểu kiến của cảm biến chuẩn).</summary>
    public const string VwSettlementRef = "VW_SETTLEMENT_REF";
    /// <summary>Geokon 6300 §4.3 Eq.4: D_n = Σ L_i·sin θ_i từ đoạn dưới cùng lên.</summary>
    public const string VwIpiCumulative = "VW_IPI_CUMULATIVE";
    /// <summary>Geokon 4675LV §4.2 Eq.2: hệ số mật độ nước theo nhiệt độ (0,0002 /°C).</summary>
    public const double WeirDensityPerC = 0.0002;
    /// <summary>1 ft = 0,3048 m; 1 ft³/s = 0,028 316 846 592 m³/s (định nghĩa chính xác).</summary>
    public const double Ft = 0.3048, Cfs = 0.028316846592;
    public const string TemperatureDirect = "TEMPERATURE_DIRECT";
    // ---- Công thức THEO HÃNG (QĐ chủ dự án 25/11/2026 "chốt theo ★": Hãng → Model → Công thức; ô nhập đúng ký hiệu phiếu hiệu chuẩn)
    /// <summary>Geokon: tuyến tính G·(R1 − R0) + K·(T1 − T0) (bí danh VW_LINEAR, ký hiệu Geokon).</summary>
    public const string GeokonLinear = "GEOKON_LINEAR";
    /// <summary>Geokon: đa thức A·R1² + B·R1 + C, C tính lại từ zero hiện trường (bí danh VW_POLY2).</summary>
    public const string GeokonPoly = "GEOKON_POLY";
    /// <summary>Geokon 4200 Eq.3/8/9: µε = (R1 − R0)·B·G + (T1 − T0)·(C1 − C2).</summary>
    public const string Geokon4200 = "GEOKON_4200";
    /// <summary>Geokon 4911 Eq.2/3/5: ε = (R1 − R0)·C + (T1 − T0)·K; lực L = ε·E·A.</summary>
    public const string Geokon4911 = "GEOKON_4911";
    /// <summary>Geokon 4400/4430: D = G·(R1 − R0) + K·(T1 − T0) + LC; K = (R1·M + B)·G; LC = 17,3·10⁻⁶·L (hoặc GL − L)·(T1 − T0) (bí danh VW_GEOKON_4420_KR).</summary>
    public const string GeokonJoint = "GEOKON_JOINT";
    /// <summary>Geokon 4700 Eq.1: T = G·(R1 − R0), R0 = số đọc tại 0 °C TRÊN PHIẾU (chủ dự án 25/11: zero nhiệt kế dây rung lấy theo phiếu).</summary>
    public const string Geokon4700 = "GEOKON_4700";
    /// <summary>ACE: GF·(R − Zero Reading) − Tct·(Tc − Ti) [− Bcb·(Bc − Bi)]; R = 10³Hz² (digit).</summary>
    public const string AceLinear = "ACE_LINEAR";
    /// <summary>
    /// ACE (phiếu hiệu chuẩn 1510/1560/1910/1810/1240/1265, sổ tay 1310/1320): V = A·Hz² + B·Hz + C − Tct·(Tc − Ti) − Bcb·(Bc − Bi); biến là Hz (KHÔNG phải digit).
    /// Chủ dự án 29/11/2026: công thức và hệ số ĐÚNG như hãng – C lấy theo phiếu (không tự triệt tiêu), Ti = nhiệt độ ban đầu (đo lúc lấy số đọc ban đầu).
    /// </summary>
    public const string AcePolyHz = "ACE_POLY_HZ";
    /// <summary>ACE 1010: T = GF·(R − Z·R), Z·R trên phiếu.</summary>
    public const string Ace1010 = "ACE_1010";
    /// <summary>ACE 1010 (phiếu, ABC Factor theo Hz): T = A·Hz² + B·Hz + C (°C).</summary>
    public const string Ace1010Abc = "ACE_1010_ABC";
    /// <summary>ACE 1810: áp lực (kg/cm²) cảm biến đo − cảm biến chuẩn → lún = ΔP·10 000/SG (mm cột chất lỏng).</summary>
    public const string AceSettlementRef = "ACE_SETTLEMENT_REF";
    /// <summary>ACE 1810 (phiếu, ABC Factor theo Hz): P = A·Hz² + B·Hz + C − Tct·(Tc − Ti) mỗi cảm biến → lún = ΔP·10 000/SG.</summary>
    public const string AceSettlementRefAbc = "ACE_SETTLEMENT_REF_ABC";
    /// <summary>ACE 1380 MPBX: chuyển vị điểm (đa thức Hz) – đoạn n = điểm n − điểm 1.</summary>
    public const string AceMpbx = "ACE_MPBX_SECTION";
    /// <summary>Geositer: G·(R1 − R0) + K·(T1 − T0) (bí danh VW_LINEAR, ký hiệu Geositer).</summary>
    public const string GeositerLinear = "GEOSITER_LINEAR";
    /// <summary>Geositer: A·R1² + B·R1 + C + K·(T1 − T0), C = −A·R0² − B·R0 (bí danh VW_POLY2).</summary>
    public const string GeositerPoly = "GEOSITER_POLY";
    /// <summary>Ougan OG-YB01 (hãng Geositer phân phối): µε = G·C·(R1 − R0) + (Y1 − Y2)·(T1 − T0); Y2 trống = gắn trên thép, không bù nhiệt.</summary>
    public const string GeositerOgYb01 = "GEOSITER_OGYB01";
    /// <summary>GINTEC XTE/XTR/XTD: k·(F − F0) + b·(T − T0).</summary>
    public const string GintecLinear = "GINTEC_LINEAR";
    /// <summary>GINTEC XTP: Pm = k·(F0 − F) + b·(T − T0) (CHIỀU NGƯỢC); mực nước Hm = Pm/9,81 + H.</summary>
    public const string GintecXtp = "GINTEC_XTP";
    /// <summary>GINTEC XTS/XTS-10F/XTS-W: ε = k·(F − F0) + (b − α)·(T − T0); σ = ε·E.</summary>
    public const string GintecStrain = "GINTEC_STRAIN";
    /// <summary>GINTEC XTL: ΔL = K·(F − F0); h = h0 + ΔL; Q theo kiểu tràn của GINTEC.</summary>
    public const string GintecXtlV90 = "GINTEC_XTL_V90", GintecXtlRect = "GINTEC_XTL_RECT", GintecXtlTrap = "GINTEC_XTL_TRAP";
    /// <summary>Analog: x = (mV − Offset)/Sensitivity (ACE 4490MS – Calibration Record).</summary>
    public const string AnalogMvOffset = "ANALOG_MV_OFFSET";
    /// <summary>Hệ số giãn nở dài (µε/°C) dùng trong LC của Geokon 4400/4430 (Eq.5/7).</summary>
    public const double GeokonLcFactor = 17.3e-6;
    /// <summary>Phương pháp có tiền tố hãng – bộ chọn "Hãng → Model → Công thức" (nhóm "Khác" dùng phần còn lại).</summary>
    public static string? BrandOf(string code) => code.StartsWith("GEOKON_", StringComparison.Ordinal) ? "GEOKON"
        : code.StartsWith("ACE_", StringComparison.Ordinal) ? "ACE" : code.StartsWith("GEOSITER_", StringComparison.Ordinal) ? "GEOSITER"
        : code.StartsWith("GINTEC_", StringComparison.Ordinal) ? "GINTEC" : null;
    /// <summary>Gia tốc trọng trường chuẩn (CGPM 1901) – mặc định khi hồ sơ không nhập g tại chỗ (ISO 1438 dùng g tại vị trí đo).</summary>
    public const double StandardGravity = 9.80665;
    /// <summary>Ô hệ số khi đại lượng là mực nước (QĐ 26/11/2026 – Q1a): H = cao độ đặt đầu đo (m), PU_KPA = số kPa của một đơn vị áp lực trên phiếu.</summary>
    public const string HeadElevationCoef = "H", HeadPressureUnitCoef = "PU_KPA";
    /// <summary>Hệ số đổi áp lực → cột nước: 1/9,80665 = 0,10197 m/kPa (BGK-4500SV §4.2 Table 1: 1 kPa = 0,10197 m nước).</summary>
    public const double WaterFactorMPerKPa = 1.0 / StandardGravity;
    /// <summary>Đơn vị áp lực theo phiếu → kPa (ô PU_KPA).</summary>
    public static readonly IReadOnlyDictionary<string, double> PressureUnitKPa = new Dictionary<string, double>
        { ["kPa"] = 1.0, ["MPa"] = 1000.0, ["bar"] = 100.0, ["kg/cm²"] = 98.0665, ["psi"] = 6.894757 };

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
        new(VwLinearR0R1, "VW", "E = G·(R0 − R1); R = f²/1000 (chiều số đọc ngược – Soil Instruments)", ["G"], [], VwOuts,
            "Soil Instruments Man106 Vibrating Wire Piezometer – Standard, MN1114 Rev1.3.0, tr.22 \"Calculation using linear units\"", "1", ["SOIL-MAN106-LINEAR"],
            InputKinds.Frequency, true, new Dictionary<string, string> { ["G"] = "đơn vị đầu ra / digit" }),
        new(VwPeriod, "VW", "E = K·(10⁷/P0² − 10⁷/P1²); P = chu kỳ × 10⁷ (s) – R0 nhập là số đọc chu kỳ P0 (Soil Instruments)", ["K"], [], VwOuts,
            "Soil Instruments Man106 Vibrating Wire Piezometer – Standard, MN1114 Rev1.3.0, tr.21 \"Calculation using period units\"", "1", ["SOIL-MAN106-PERIOD"],
            InputKinds.Frequency, true, new Dictionary<string, string> { ["K"] = "đơn vị đầu ra / (10⁷/P²)" }),
        new(VwLoadCellAvg, "VW-LC", "R̄ = trung bình số đọc các dây; L = G·(R̄1 − R̄0) + K·(T1 − T0) (R̄0 = trung bình không tải; Geokon: K = G khi bù nhiệt)", ["G"], ["K"],
            [OutputKinds.Force, OutputKinds.Value],
            "Geokon Model 4900 VW Load Cell Instruction Manual §4 Data Reduction, Equation 2 (L = (R1 − R0)·G, số đọc trung bình các dây) và Equation 4 (bù nhiệt)",
            "1", ["GEOKON-4900-EQ2", "GEOKON-4900-EQ4"], InputKinds.Frequency, true,
            new Dictionary<string, string> { ["G"] = "đơn vị đầu ra / digit (âm: tải tăng thì số đọc giảm)", ["K"] = "đơn vị đầu ra / °C" }),
        new(VwLoadCellAvgPoly, "VW-LC", "R̄ = trung bình số đọc các dây; L = A·R̄1² + B·R̄1 + C, C = −(A·R̄0² + B·R̄0) (zero hiện trường) + K·(T1 − T0)", ["A", "B"], ["K"],
            [OutputKinds.Force, OutputKinds.Value],
            "Geokon Model 4900 VW Load Cell Instruction Manual §4 Data Reduction, Equation 3 (C tính từ số đọc zero hiện trường)",
            "1", ["GEOKON-4900-EQ3"], InputKinds.Frequency, true,
            new Dictionary<string, string> { ["A"] = "đơn vị đầu ra / digit²", ["B"] = "đơn vị đầu ra / digit", ["K"] = "đơn vị đầu ra / °C" }),
        new(VwSettlementRef, "VW-SETTLE", "S = [G·(R1 − R0) + K·(T1 − T0)] − [G_chuẩn·(R1c − R0c) + K_chuẩn·(T1c − T0c)] (lún, + là lún xuống; cảm biến chuẩn đặt ở điểm ổn định đo ΔE_RES)",
            ["G"], ["K"], [OutputKinds.Displacement],
            "Geokon Model 4650 VW Settlement Sensor Instruction Manual, Doc Rev T (04/30/19), §4.1 Equation 1, §4.3 Equation 2; Geokon 4660 §4.1–4.3 (ΔE_RES = thay đổi mực chất lỏng bình chứa)",
            "1", ["GEOKON-4650-EQ1", "GEOKON-4650-EQ2"], InputKinds.Frequency, true,
            new Dictionary<string, string> { ["G"] = "đơn vị đầu ra / digit", ["K"] = "đơn vị đầu ra / °C" }),
        new(VwIpiCumulative, "VW-IPI", "θ_i = G_i·(R1_i − R0_i) + K_i·(T_i − T0_i); D = Σ L_i·sin θ_i từ đoạn dưới cùng tới đoạn này (chuyển vị ngang cộng dồn)",
            ["G", "L"], ["K"], [OutputKinds.Displacement],
            "Geokon Model 6300 Vibrating Wire In-Place Inclinometer Instruction Manual, Doc Rev Q.1 (05/06/26), §4.3 Equation 4 (D1 = L1 sinθ1; D2 = L1 sinθ1 + L2 sinθ2; …)",
            "1", ["GEOKON-6300-EQ4"], InputKinds.Frequency, true,
            new Dictionary<string, string> { ["G"] = "° / digit", ["L"] = "đơn vị đầu ra (khoảng cách giữa hai khớp)", ["K"] = "° / °C" }),
        .. WeirInfos(),
        new(TemperatureDirect, "VW-TEMP", "T = T_đo + ΔT (°C) – nhiệt độ từ nhiệt điện trở của kênh dây rung, datalogger/bộ thu đã quy đổi °C", [], ["DT"],
            [OutputKinds.Temperature],
            "Nhiệt điện trở tích hợp cảm biến dây rung (Geokon 3 kΩ – Steinhart-Hart; datalogger quy đổi theo hồ sơ thiết bị); ΔT: hiệu chỉnh lệch do AITOGY nhập",
            "1", ["VW-THERMISTOR-C"], InputKinds.Temperature, false,
            new Dictionary<string, string> { ["DT"] = "°C (hiệu chỉnh lệch, mặc định 0)" }),
        // ---- THEO HÃNG (QĐ 25/11/2026 "chốt theo ★") – ô hệ số mang đúng ký hiệu phiếu hiệu chuẩn của hãng
        new(GeokonLinear, "VW", "Geokon: V = G·(R1 − R0) + K·(T1 − T0); R = Hz²/1000 (digit)", ["G"], ["K"], VwOuts,
            "Geokon 4500/4800/6350/4450 Instruction Manual – Data Reduction (Equation: P = (R1 − R0)·G; Pcorrected = (R1 − R0)·G + (T1 − T0)·K)", "1", ["GEOKON-LINEAR"],
            InputKinds.Frequency, true, new Dictionary<string, string> { ["G"] = "đơn vị đầu ra / digit (phiếu Geokon)", ["K"] = "đơn vị đầu ra / °C (thermal factor)" },
            AliasOf: VwLinear),
        new(GeokonPoly, "VW", "Geokon: V = A·R1² + B·R1 + C + K·(T1 − T0); C = −(A·R0² + B·R0) từ zero hiện trường", ["A", "B"], ["K"], VwOuts,
            "Geokon 4500 §5 / 4430 §5.1 Equation 3–4 (C tính lại từ số đọc zero hiện trường)", "1", ["GEOKON-POLY"], InputKinds.Frequency, true,
            new Dictionary<string, string> { ["A"] = "đơn vị đầu ra / digit²", ["B"] = "đơn vị đầu ra / digit", ["K"] = "đơn vị đầu ra / °C" },
            AliasOf: VwPoly2, SupportsZeroPolicy: true),
        new(Geokon4200, "VW-SG", "Geokon 4200: µε = (R1 − R0)·B·G + (T1 − T0)·(C1 − C2); C1 = 12,2 (4200-ER: 10,6), C2 = hệ số giãn nở bê tông (để trống = biến dạng thực)",
            ["B", "G"], ["C1", "C2"], [OutputKinds.Strain],
            "Geokon Model 4200 Series Instruction Manual – Equation 3 (R1 − R0)·B·G, Equation 8 (load) và 9 (actual): + (T1 − T0)·(C1 − C2)", "1", ["GEOKON-4200-EQ3", "GEOKON-4200-EQ8"],
            InputKinds.Frequency, true, new Dictionary<string, string> { ["B"] = "hệ số lô (batch factor)", ["G"] = "µε / digit (gauge factor)", ["C1"] = "µε/°C (giãn nở dây: 12,2)",
                ["C2"] = "µε/°C (giãn nở bê tông ~10; trống = 0)" }, TemperatureCoefficient: "C1"),
        new(Geokon4911, "VW-SG", "Geokon 4911: ε = (R1 − R0)·C + (T1 − T0)·K (µε); lực L = ε·E·A", ["C"], ["K", "E", "A"], [OutputKinds.Strain, OutputKinds.Force],
            "Geokon Model 4911 Rebar Strainmeter Manual – Equation 2–3 (ε = (R1 − R0)·C + (T1 − T0)·K), Equation 5 (L = ε·E·A)", "1", ["GEOKON-4911-EQ3", "GEOKON-4911-EQ5"],
            InputKinds.Frequency, true, new Dictionary<string, string> { ["C"] = "µε / digit (phiếu)", ["K"] = "µε/°C", ["E"] = "GPa (mô đun đàn hồi thép – khi tính lực)",
                ["A"] = "mm² (tiết diện thanh – khi tính lực)" }),
        new(GeokonJoint, "VW-JM", "Geokon 4400/4430: D = G·(R1 − R0) + K·(T1 − T0) + LC; K = (R1·M + B)·G; LC = 17,3·10⁻⁶·(GL − L hoặc L)·(T1 − T0)",
            ["G", "M", "B"], ["L", "GL"], [OutputKinds.Displacement],
            "Geokon Model 4400 Manual §4.2 Equation 3–5 (Table 2: M, B, L theo dải đo); Model 4430 §5.2 Equation 5–7 (LC = 17,3·10⁻⁶·(GL − L)·ΔT)", "1",
            ["GEOKON-4400-EQ3", "GEOKON-4430-EQ5"], InputKinds.Frequency, true,
            new Dictionary<string, string> { ["G"] = "mm / digit", ["M"] = "theo bảng dải đo (tự điền)", ["B"] = "theo bảng dải đo (tự điền)", ["L"] = "mm (bảng dải đo)",
                ["GL"] = "mm (chiều dài đo – chỉ 4430; trống với 4400)" }, AliasOf: Geokon4420),
        new(Geokon4700, "VW-TEMP", "Geokon 4700: T = G·(R1 − R0) (°C); R0 = số đọc tại 0 °C trên phiếu", ["G", "R0"], [], [OutputKinds.Temperature],
            "Geokon Model 4700 Temperature Gauge Manual – Equation 1 (R0 = reading at 0 °C from the calibration sheet)", "1", ["GEOKON-4700-EQ1"], InputKinds.Frequency, false,
            new Dictionary<string, string> { ["G"] = "°C / digit", ["R0"] = "digit (số đọc tại 0 °C trên phiếu)" }, TemperatureCoefficient: "-"),
        new(AceLinear, "VW", "ACE: V = GF·(R − Zero Reading) − Tct·(Tc − Ti); R = 10³Hz² (digit)", ["GF"], ["Tct", "Bcb"], VwOuts,
            "ACE Instrument Calibration Sheet (Model 1510/1560/1810/1910): Pressure = Gage Factor × (Current Reading − Zero Reading) − Tct × (Tc − Ti) − Bcb × (Bc − Bi)",
            "1", ["ACE-GF"], InputKinds.Frequency, true,
            new Dictionary<string, string> { ["GF"] = "đơn vị đầu ra / 10³Hz² (Gage Factor)", ["Tct"] = "đơn vị đầu ra / °C – nhập ĐÚNG như phiếu (hệ thống tự trừ)",
                ["Bcb"] = "Baro. Coefficient – áp dụng khi có kênh khí áp kế (chưa có)" }, TemperatureCoefficient: "Tct"),
        new(AcePolyHz, "VW", "ACE: V = A·Hz² + B·Hz + C − Tct·(Tc − Ti) − Bcb·(Bc − Bi); biến là Hz; A, B, C, Tct đúng như phiếu; Ti = nhiệt độ ban đầu", ["A", "B", "C"], ["Tct", "Bcb"], VwOuts,
            "ACE Instrument Calibration Sheet: Pressure / Microstrain = A × Hz² + B × Hz + C − Tct × (Tc − Ti) − Bcb × (Bc − Bi) (ABC Factor: Measuring [Hz]); "
            + "Model 1310/1320 manual §5: Real displacement (mm) = A × F² + B × F + C − Tct × (Tc − Ti) (\"initial value must be measured\")", "2", ["ACE-ABC-HZ"], InputKinds.Frequency, true,
            new Dictionary<string, string> { ["A"] = "đơn vị đầu ra / Hz² (A Factor)", ["B"] = "đơn vị đầu ra / Hz (B Factor)", ["C"] = "đơn vị đầu ra (C Factor)",
                ["Tct"] = "đơn vị đầu ra / °C – nhập ĐÚNG như phiếu (công thức trừ Tct·(Tc − Ti))",
                ["Bcb"] = "Baro. Coefficient – áp dụng khi có kênh khí áp kế (chưa có)" }, TemperatureCoefficient: "Tct"),
        new(Ace1010, "VW-TEMP", "ACE 1010: T = GF·(R − Z·R) (°C); Z·R trên phiếu", ["GF", "ZR"], [], [OutputKinds.Temperature],
            "ACE Instrument Calibration Sheet VW Temperature Gage Model 1010: Temp.(°C) = G·F × (Current Reading − Z·R) [10³Hz²]", "1", ["ACE-1010"], InputKinds.Frequency, false,
            new Dictionary<string, string> { ["GF"] = "°C / 10³Hz² (Gage Factor)", ["ZR"] = "10³Hz² (Zero Reading trên phiếu)" }, TemperatureCoefficient: "-"),
        new(Ace1010Abc, "VW-TEMP", "ACE 1010: T = A·Hz² + B·Hz + C (°C); A, B, C theo phiếu (ABC Factor – Measuring Hz)", ["A", "B", "C"], [], [OutputKinds.Temperature],
            "ACE Instrument Calibration Sheet VW Temperature Gage Model 1010: Temp.(°C) = A × Hz² + B × Hz + C (Where, ABC factor is reading frequency)", "1", ["ACE-1010-ABC"],
            InputKinds.Frequency, false,
            new Dictionary<string, string> { ["A"] = "°C / Hz² (A Factor)", ["B"] = "°C / Hz (B Factor)", ["C"] = "°C (C Factor)" }, TemperatureCoefficient: "-"),
        new(AceSettlementRefAbc, "VW-SETTLE", "ACE 1810: P = A·Hz² + B·Hz + C − Tct·(Tc − Ti) (kg/cm²) mỗi cảm biến; lún = (P_đo − P_chuẩn)·10 000/SG (mm)", ["A", "B", "C"], ["Tct", "SG"],
            [OutputKinds.Displacement],
            "ACE Instrument Calibration Sheet VW Settlement gage Model 1810: Pressure(kg/cm²) = A × Hz² + B × Hz + C − Tct × (Tc − Ti) − Bcb × (Bc − Bi); 1 kg/cm² = 10 m cột nước; SG = tỷ trọng chất lỏng (mặc định 1)",
            "1", ["ACE-1810-ABC"], InputKinds.Frequency, true,
            new Dictionary<string, string> { ["A"] = "kg/cm² / Hz² (A Factor)", ["B"] = "kg/cm² / Hz (B Factor)", ["C"] = "kg/cm² (C Factor)",
                ["Tct"] = "kg/cm² / °C – nhập ĐÚNG như phiếu", ["SG"] = "tỷ trọng chất lỏng (trống = 1)" }, TemperatureCoefficient: "Tct"),
        new(AceSettlementRef, "VW-SETTLE", "ACE 1810: P = GF·(R − Zero Reading) − Tct·(Tc − Ti) (kg/cm²) mỗi cảm biến; lún = (P_đo − P_chuẩn)·10 000/SG (mm)", ["GF"], ["Tct", "SG"],
            [OutputKinds.Displacement],
            "ACE Instrument Calibration Sheet VW Settlement gage Model 1810 (kg/cm²); 1 kg/cm² = 10 m cột nước; SG = tỷ trọng chất lỏng (mặc định 1)", "1", ["ACE-1810"],
            InputKinds.Frequency, true,
            new Dictionary<string, string> { ["GF"] = "kg/cm² / 10³Hz² (Gage Factor)", ["Tct"] = "kg/cm² / °C – nhập ĐÚNG như phiếu", ["SG"] = "tỷ trọng chất lỏng (trống = 1)" },
            TemperatureCoefficient: "Tct"),
        new(AceMpbx, "VW-EXT", "ACE 1380: chuyển vị điểm D = A·Hz² + B·Hz + C − Tct·(Tc − Ti); đoạn n = điểm n − điểm 1", ["A", "B", "C"], ["Tct"], [OutputKinds.Displacement],
            "ACE Model 1380 VW Borehole Rod Extensometer manual §5 – The actual displacement (mm) = A·F² + B·F + C − Tct·(Tc − Ti); n section = n Point − 1 Point", "2", ["ACE-1380"],
            InputKinds.Frequency, true,
            new Dictionary<string, string> { ["A"] = "mm / Hz² (A Factor)", ["B"] = "mm / Hz (B Factor)", ["C"] = "mm (C Factor)", ["Tct"] = "mm / °C – nhập ĐÚNG như phiếu" },
            TemperatureCoefficient: "Tct"),
        new(GeositerLinear, "VW", "Geositer: V = G·(R1 − R0) + K·(T1 − T0); R = Hz²/1000", ["G"], ["K", "F"], VwOuts,
            "Geositter GS-P01 / GS-PC01 / GS-RSM01 / Crack Meter User Manual – P = G·(R1 − R0) + K·(T1 − T0) [− F·(S1 − S0)]", "1", ["GEOSITER-LINEAR"],
            InputKinds.Frequency, true, new Dictionary<string, string> { ["G"] = "đơn vị đầu ra / digit", ["K"] = "đơn vị đầu ra / °C",
                ["F"] = "hệ số khí áp – áp dụng khi có kênh khí áp kế (chưa có)" }, AliasOf: VwLinear),
        new(GeositerPoly, "VW", "Geositer: V = A·R1² + B·R1 + C + K·(T1 − T0); C = −A·R0² − B·R0", ["A", "B"], ["K", "F"], VwOuts,
            "Geositter GS-P01 VW Piezometer User Manual – Polynomial P = A·R² + B·R + C + K·(T1 − T0); C = −A·R0² − B·R0", "1", ["GEOSITER-POLY"],
            InputKinds.Frequency, true, new Dictionary<string, string> { ["A"] = "đơn vị đầu ra / digit²", ["B"] = "đơn vị đầu ra / digit", ["K"] = "đơn vị đầu ra / °C",
                ["F"] = "hệ số khí áp – áp dụng khi có kênh khí áp kế (chưa có)" }, AliasOf: VwPoly2, SupportsZeroPolicy: true),
        new(GeositerOgYb01, "VW-SG", "Ougan OG-YB01: µε = G·C·(R1 − R0) + (Y1 − Y2)·(T1 − T0); Y1 = 12,2 (dây thép), Y2 = giãn nở bê tông (trống = gắn trên thép, không bù nhiệt)",
            ["G", "C"], ["Y1", "Y2"], [OutputKinds.Strain],
            "Zhejiang Ougan OG-YB01 Surface Strain Gauge User Manual §3 – Strain = G·C·(R1 − R0); bê tông: + (Y1 − Y2)·(T1 − T0), Y1 = 12,2 µε/°C", "1", ["OUGAN-OGYB01"],
            InputKinds.Frequency, true, new Dictionary<string, string> { ["G"] = "µε / digit (hệ số chuẩn)", ["C"] = "hệ số hiệu chỉnh trung bình (0,95–1,05 theo phiếu)",
                ["Y1"] = "µε/°C (giãn nở dây thép – trống = 12,2)", ["Y2"] = "µε/°C (giãn nở bê tông; trống = gắn trên thép, không bù nhiệt)" }, TemperatureCoefficient: "Y2"),
        new(GintecLinear, "VW", "GINTEC: V = k·(F − F0) + b·(T − T0); F = Hz²·10⁻³", ["k"], ["b"], VwOuts,
            "GINTEC XTE / XTR / XTD operating instruction §3: Pm (σm, Jm) = k·(F − F0) + b·(T − T0)", "1", ["GINTEC-LINEAR"], InputKinds.Frequency, true,
            new Dictionary<string, string> { ["k"] = "đơn vị đầu ra / F (độ nhạy)", ["b"] = "đơn vị đầu ra / °C" }, TemperatureCoefficient: "b"),
        new(GintecXtp, "VW-PZ", "GINTEC XTP: Pm = k·(F0 − F) + b·(T − T0) (kPa, CHIỀU NGƯỢC); mực nước Hm = Pm/9,81 + H", ["k"], ["b", "H"],
            [OutputKinds.Pressure, OutputKinds.Value],
            "GINTEC XTP VW Piezometer operating instruction §3: Pm = k·(F0 − F) + b·(T − T0) + (Q0 − Q); Hm = ((k·(F0 − F) + b·(T − T0))/9,81) + H", "1",
            ["GINTEC-XTP"], InputKinds.Frequency, true,
            new Dictionary<string, string> { ["k"] = "kPa / F (độ nhạy, nhập đúng như phiếu)", ["b"] = "kPa / °C", ["H"] = "m (cao độ đặt đầu đo – khi tính mực nước)" },
            TemperatureCoefficient: "b"),
        new(GintecStrain, "VW-SG", "GINTEC XTS: ε = k·(F − F0) + (b − α)·(T − T0) (10⁻⁶); σ = ε·E", ["k"], ["b", "ALPHA", "E"], [OutputKinds.Strain, OutputKinds.Pressure],
            "GINTEC XTS / XTS-10F / XTS-W operating instruction §3: εm = k·(F − F0) + (b − α)·(T − T0); σ = εm·E", "1", ["GINTEC-XTS"], InputKinds.Frequency, true,
            new Dictionary<string, string> { ["k"] = "10⁻⁶ / F", ["b"] = "10⁻⁶/°C", ["ALPHA"] = "10⁻⁶/°C (giãn nở kết cấu; bê tông 8–12; trống = 10)",
                ["E"] = "GPa (mô đun đàn hồi – khi tính ứng suất)" }, TemperatureCoefficient: "b"),
        new(GintecXtlV90, "VW-WEIR", "GINTEC XTL – tràn tam giác vuông: h = h0 + K·(F − F0); Q = 1,4·h^2,5 (m, m³/s)", ["K", "H0"], [], [OutputKinds.Value],
            "GINTEC XTL magnetomeasuring weir meter §4: ΔL = K·(F − Fo); right triangle weir Q = 1,4·h^5/2", "1", ["GINTEC-XTL-V90"], InputKinds.Frequency, true,
            new Dictionary<string, string> { ["K"] = "mm / F", ["H0"] = "mm (cột nước trên đỉnh tràn lúc lấy F0)" }, TemperatureCoefficient: "-"),
        new(GintecXtlRect, "VW-WEIR", "GINTEC XTL – tràn chữ nhật: Q = m·b·√(2g)·h^1,5; m = 0,402 + 0,054·h/p", ["K", "H0", "B", "P"], [], [OutputKinds.Value],
            "GINTEC XTL §4: rectangular weir Q = m·b·sqrt(2g)·h^3/2, m = 0,402 + 0,054·(h/p)", "1", ["GINTEC-XTL-RECT"], InputKinds.Frequency, true,
            new Dictionary<string, string> { ["K"] = "mm / F", ["H0"] = "mm (cột nước lúc lấy F0)", ["B"] = "mm (bề rộng tràn b)", ["P"] = "mm (chiều cao đỉnh tràn p)" },
            TemperatureCoefficient: "-"),
        new(GintecXtlTrap, "VW-WEIR", "GINTEC XTL – tràn hình thang: Q = 1,86·b·h^1,5", ["K", "H0", "B"], [], [OutputKinds.Value],
            "GINTEC XTL §4: trapezoidal weir Q = 1,86·b·h^3/2", "1", ["GINTEC-XTL-TRAP"], InputKinds.Frequency, true,
            new Dictionary<string, string> { ["K"] = "mm / F", ["H0"] = "mm (cột nước lúc lấy F0)", ["B"] = "mm (bề rộng đáy tràn b)" }, TemperatureCoefficient: "-"),
        new(AnalogMvOffset, "ANALOG", "x = (U[mV] − Offset) / Sensitivity", ["OFFSET", "SENS"], [],
            [OutputKinds.Value, OutputKinds.Pressure, OutputKinds.WaterLevel, OutputKinds.Displacement, OutputKinds.Temperature, OutputKinds.Force],
            "ACE Instrument Calibration Record Model 4490MS: Degree = (Reading − Offset) / Sensitivity (Reading mV)", "1", ["ACE-4490MS"], InputKinds.Voltage, false,
            new Dictionary<string, string> { ["OFFSET"] = "mV (Offset)", ["SENS"] = "mV / đơn vị đầu ra (Sensitivity)" }, TemperatureCoefficient: "-"),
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
                if (!m.RequiredCoefficients.Contains(c) && !m.OptionalCoefficients.Contains(c)
                    && !(p.Output == OutputKinds.WaterLevel && c is HeadElevationCoef or HeadPressureUnitCoef)) errors.Add($"Hệ số {c} không thuộc phương pháp {method}");
            if (p.Output == OutputKinds.WaterLevel && cal.Coefficients.TryGetValue(HeadPressureUnitCoef, out var pu) && !(pu > 0 && double.IsFinite(pu)))
                errors.Add("Đơn vị áp lực theo phiếu (PU_KPA) phải > 0");
            if (p.TemperatureCorrection && !cal.Coefficients.ContainsKey(m.TemperatureCoefficient) && TemperatureOptional(exec))
                errors.Add($"Bật bù nhiệt nhưng hồ sơ không có hệ số {m.TemperatureCoefficient}");
            if (exec == VwPoly2 && EffectiveZeroPolicy(method, p) == ZeroPolicies.CertificateAbsolute && !cal.Coefficients.ContainsKey("C"))
                errors.Add("Chính sách CERTIFICATE_ABSOLUTE cần hệ số C của chứng chỉ");
            if (exec == AnalogVoltage && cal.Coefficients.TryGetValue("V_LOW", out var vl) && cal.Coefficients.TryGetValue("V_HIGH", out var vh) && vl == vh)
                errors.Add("V_LOW phải khác V_HIGH");
            if (exec == Analog420 && cal.Coefficients.TryGetValue("X_LOW", out var xl) && cal.Coefficients.TryGetValue("X_HIGH", out var xh) && xl == xh)
                errors.Add("X_LOW phải khác X_HIGH");
            if (WeirShape(exec) is { } shape) errors.AddRange(ValidateWeir(shape, cal.Coefficients));
            if (exec == VwPeriod && zero is { } zp && !(zp.R0Digit > 0)) errors.Add("Số đọc chu kỳ P0 phải > 0");
            if (exec == VwTiltDeflection && cal.Coefficients.TryGetValue("L", out var len) && !(len > 0)) errors.Add("Khoảng cách giữa hai khớp L phải > 0");
        }
        if (cal is not null)
        {
            var cc = cal.Coefficients;
            if (exec == Geokon4911 && p.Output == OutputKinds.Force && (!cc.ContainsKey("E") || !cc.ContainsKey("A")))
                errors.Add("Geokon 4911 tính lực cần E (GPa) và A (mm²)");
            if (exec == GintecStrain && p.Output == OutputKinds.Pressure && !cc.ContainsKey("E")) errors.Add("GINTEC XTS tính ứng suất cần mô đun đàn hồi E (GPa)");
            if (exec == GintecXtp && p.Output == OutputKinds.Value && !cc.ContainsKey("H")) errors.Add("GINTEC XTP tính mực nước cần cao độ đặt đầu đo H (m)");
            if (exec is AceSettlementRef or AceSettlementRefAbc && cc.TryGetValue("SG", out var sg) && !(sg > 0)) errors.Add("Tỷ trọng chất lỏng SG phải > 0");
            if (exec is GintecXtlRect or GintecXtlTrap && cc.TryGetValue("B", out var xb) && !(xb > 0)) errors.Add("Bề rộng tràn b phải > 0");
            if (exec == GintecXtlRect && cc.TryGetValue("P", out var xp) && !(xp > 0)) errors.Add("Chiều cao đỉnh tràn p phải > 0");
            if (exec == AnalogMvOffset && cc.TryGetValue("SENS", out var sens) && sens == 0) errors.Add("Sensitivity phải khác 0");
        }
        if (exec is AceSettlementRef or AceSettlementRefAbc && p.Extras is { Count: not 1 }) errors.Add("Settlement ACE cần đúng một cảm biến chuẩn");
        var usesTemp = exec is Geokon4420 or ConcreteStrain || TemperatureOptional(exec);
        if (exec == VwSettlementRef && p.Extras is { Count: not 1 }) errors.Add("Settlement có cảm biến chuẩn cần đúng một cảm biến chuẩn");
        if (exec is VwLoadCellAvg or VwLoadCellAvgPoly && p.Extras is { Count: 0 }) errors.Add("Load Cell nhiều dây cần ít nhất hai dây");
        if (p.Output == OutputKinds.WaterLevel && WeirShape(exec) is not null) errors.Add("Đập tràn/máng cho đầu ra lưu lượng, không phải mực nước");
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
        else if (exec == VwPoly2 && method is not (BgkPoly2 or GeokonPoly or GeositerPoly)) errors.Add("Công thức đa thức phải chọn chính sách zero (FIELD_ZERO_DELTA hoặc CERTIFICATE_ABSOLUTE)");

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
                else if (src == ElevationSources.Calibration && cal is not null && !cal.Coefficients.ContainsKey(HeadElevationCoef)) errors.Add("Mực nước tuyệt đối cần cao độ đặt đầu đo H (m)");
                else if (src is not (ElevationSources.DepthPosition or ElevationSources.ManualLegacy or ElevationSources.Calibration)) errors.Add("ElevationSource: DEPTH_POSITION");
            }
        }
        return errors;
    }

    public static string EffectiveZeroPolicy(string method, FormulaParameters p) =>
        p.ZeroPolicy ?? (method is BgkPoly2 or GeokonPoly or GeositerPoly ? ZeroPolicies.FieldZeroDelta : "");

    /// <summary>
    /// Tính một thời điểm. pressureToKPa: hệ số đổi đơn vị đầu ra chứng chỉ (kPa/MPa) → kPa (mực nước); tipElevationM: cao độ đầu đo đã duyệt tại thời điểm đo (QĐ-SE-05).
    /// </summary>
    public static MethodResult Compute(string method, Calibration cal, ZeroReading? zero, FormulaParameters p, MethodInput input, double? pressureToKPa = null, double? tipElevationM = null)
    {
        var info = Find(method) ?? throw new ArgumentException($"Phương pháp không hỗ trợ: {method}");
        var exec = Resolve(method);
        var outUnit = p.Output == OutputKinds.WaterLevel ? "m" : exec is ThermistorSh or TemperatureDirect ? "°C" : WeirShape(exec) is not null ? "m3/s" : cal.OutputUnit;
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
            case VwLoadCellAvg or VwLoadCellAvgPoly or VwSettlementRef or VwIpiCumulative:
            {
                var scale = p.DigitScale ?? DefaultDigitScale;
                if (x <= 0) return new(null, outUnit, ResultQuality.Invalid, "INPUT_FREQUENCY_NOT_POSITIVE");
                var extras = input.Extras ?? [];
                foreach (var e in extras)
                    if (e.FrequencyHz is not { } ef || !double.IsFinite(ef)) return new(null, outUnit, ResultQuality.Unavailable, $"INPUT_EXTRA_MISSING {e.Code}");
                    else if (ef <= 0) return new(null, outUnit, ResultQuality.Invalid, $"INPUT_EXTRA_NOT_POSITIVE {e.Code}");
                var r1 = x * x * scale;
                var r0 = zero!.R0Digit;
                if (p.TemperatureCorrection) mid["dT"] = dT();
                switch (exec)
                {
                    case VwLoadCellAvg or VwLoadCellAvgPoly: // Geokon 4900 §4: trung bình số đọc các dây
                    {
                        var avg = (r1 + extras.Sum(e => e.FrequencyHz!.Value * e.FrequencyHz.Value * scale)) / (1 + extras.Count);
                        mid["R1_avg"] = avg; mid["R0_avg"] = r0; mid["gauges"] = 1 + extras.Count;
                        value = (exec == VwLoadCellAvg ? c["G"] * (avg - r0) : Poly2(c["A"], c["B"], avg, r0)) + c.GetValueOrDefault("K") * dT();
                        break;
                    }
                    case VwSettlementRef: // Geokon 4650: S = (R1 − R0)G + (T1 − T0)K − ΔE_RES; ΔE_RES = lún biểu kiến của cảm biến chuẩn
                    {
                        var e = extras.Single();
                        if (e.Coefficients is not { } ec || !ec.ContainsKey("G") || e.Zero is not { } ez)
                            return new(null, outUnit, ResultQuality.Unavailable, "REFERENCE_NOT_CONFIGURED");
                        var rr1 = e.FrequencyHz!.Value * e.FrequencyHz.Value * scale;
                        var dTr = p.TemperatureCorrection && ec.ContainsKey("K") && e.TemperatureC is { } tr && ez.T0Celsius is { } t0r ? tr - t0r : 0.0;
                        var sMain = c["G"] * (r1 - r0) + c.GetValueOrDefault("K") * dT();
                        var sRef = ec["G"] * (rr1 - ez.R0Digit) + ec.GetValueOrDefault("K") * dTr;
                        mid["S_sensor"] = sMain; mid["S_reference"] = sRef;
                        value = sMain - sRef;
                        break;
                    }
                    default: // VwIpiCumulative – Geokon 6300 Eq.4, từ đoạn dưới cùng (đầu vào phụ theo thứ tự) tới đoạn này
                    {
                        var sum = 0.0;
                        foreach (var e in extras)
                        {
                            if (e.Coefficients is not { } ec || !ec.ContainsKey("G") || !ec.ContainsKey("L") || e.Zero is not { } ez)
                                return new(null, outUnit, ResultQuality.Unavailable, $"SEGMENT_NOT_CONFIGURED {e.Code}");
                            var ri = e.FrequencyHz!.Value * e.FrequencyHz.Value * scale;
                            var dTi = p.TemperatureCorrection && ec.ContainsKey("K") && e.TemperatureC is { } ti && ez.T0Celsius is { } t0i ? ti - t0i : 0.0;
                            var th = ec["G"] * (ri - ez.R0Digit) + ec.GetValueOrDefault("K") * dTi;
                            mid[$"theta_{e.Code}"] = th;
                            sum += ec["L"] * Math.Sin(th * Math.PI / 180.0);
                        }
                        var own = TiltDeflection(c, r1, r0, dT(), mid);
                        mid["D_segment"] = own;
                        value = sum + own;
                        break;
                    }
                }
                break;
            }
            case VwLinear or VwPoly2 or VwLinearKb or VwLinearKbReversed or Geokon4420 or ConcreteStrain or VwTiltDeflection or VwLinearR0R1 or VwPeriod
                or VwWeirVNotch or VwWeirRect or VwWeirV90Cone or VwWeirRectIso or VwWeirRehbock or VwWeirCipolletti or VwFlumeParshall:
            {
                if (x <= 0) return new(null, outUnit, ResultQuality.Invalid, "INPUT_FREQUENCY_NOT_POSITIVE");
                var scale = exec == VwPeriod ? 1e-7 : p.DigitScale ?? DefaultDigitScale; // 10⁷/P² = f²·10⁻⁷ (P = 10⁷/f)
                var r1 = x * x * scale;
                var r0 = exec == VwPeriod ? 1e7 / (zero!.R0Digit * zero.R0Digit) : zero!.R0Digit;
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
                    Geokon4420 => (r1 - r0) * c["G"] + (r1 * c["M"] + c["B"]) * c["G"] * dT()
                        + GeokonLcFactor * (c.TryGetValue("GL", out var gl) ? gl - c.GetValueOrDefault("L") : c.GetValueOrDefault("L")) * dT(), // LC (Geokon 4400 Eq.5 / 4430 Eq.7)
                    VwTiltDeflection => TiltDeflection(c, r1, r0, dT(), mid),
                    VwLinearR0R1 => c["G"] * (r0 - r1),
                    VwPeriod => c["K"] * (r0 - r1),
                    _ when WeirShape(exec) is { } ws => WeirFlow(ws, c, VwHead(c, r1, r0, p.TemperatureCorrection ? t : null, zero.T0Celsius, mid), mid),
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
            case var bm when BrandFrequencyMethods.Contains(bm):
            {
                if (x <= 0) return new(null, outUnit, ResultQuality.Invalid, "INPUT_FREQUENCY_NOT_POSITIVE");
                var (bv, berr, bq) = Brand(exec, c, zero, p, x, input, dT(), mid, ref outUnit);
                if (berr is not null) return new(null, outUnit, bq, berr, mid);
                value = bv;
                break;
            }
            case AnalogMvOffset:
                mid["U_mV"] = x * 1000.0;
                value = (x * 1000.0 - c["OFFSET"]) / c["SENS"];
                break;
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
            case MaWeirVNotch or MaWeirV90Cone or MaWeirRect or MaWeirRectIso or MaWeirRehbock or MaWeirCipolletti or MaFlumeParshall:
            {
                var lo = p.LoopFaultLowMa ?? NamurLowMa; var hi = p.LoopFaultHighMa ?? NamurHighMa;
                mid["I_mA"] = x;
                if (x < lo || x > hi) return new(null, outUnit, ResultQuality.Invalid, $"LOOP_FAULT {x.ToString(System.Globalization.CultureInfo.InvariantCulture)} mA");
                var hMm = c["X_LOW"] + (x - 4.0) / 16.0 * (c["X_HIGH"] - c["X_LOW"]);
                mid["H_mm"] = hMm;
                value = WeirFlow(WeirShape(exec)!, c, hMm, mid);
                break;
            }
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
            if ((c.TryGetValue(HeadPressureUnitCoef, out var puKpa) ? puKpa : pressureToKPa) is not { } toKpa) return new(null, outUnit, ResultQuality.Unavailable, "PRESSURE_UNIT_UNKNOWN");
            var f = p.WaterFactorMPerKPa ?? 1000.0 / (p.WaterDensityKgM3!.Value * p.GravityMS2!.Value); // h[m] = P[Pa]/(ρg) (F-029)
            var head = value * toKpa * f;
            mid["P_kPa"] = value * toKpa; mid["h_m"] = head;
            if (p.RelativeLevel) value = head;
            else
            {
                var src = p.ElevationSource ?? ElevationSources.ManualLegacy;
                var z = src == ElevationSources.DepthPosition ? tipElevationM
                    : src == ElevationSources.Calibration ? (c.TryGetValue(HeadElevationCoef, out var hc) ? hc : null) : p.SensorElevationM;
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

    // ======================================================================= Đập tràn / máng đo lưu lượng
    public const string ShapeVNotch = "VNOTCH", ShapeV90Cone = "V90CONE", ShapeRect = "RECT", ShapeRectIso = "RECTISO", ShapeRehbock = "REHBOCK",
        ShapeCipolletti = "CIPOLLETTI", ShapeParshall = "PARSHALL";

    /// <summary>Kiểu đập tràn/máng của phương pháp (null = không phải đập tràn).</summary>
    public static string? WeirShape(string exec) => exec switch
    {
        VwWeirVNotch or MaWeirVNotch => ShapeVNotch,
        VwWeirV90Cone or MaWeirV90Cone => ShapeV90Cone,
        VwWeirRect or MaWeirRect => ShapeRect,
        VwWeirRectIso or MaWeirRectIso => ShapeRectIso,
        VwWeirRehbock or MaWeirRehbock => ShapeRehbock,
        VwWeirCipolletti or MaWeirCipolletti => ShapeCipolletti,
        VwFlumeParshall or MaFlumeParshall => ShapeParshall,
        _ => null,
    };

    /// <summary>USBR Water Measurement Manual Ch.8 §10 Table 8-6: Parshall free flow Q = C·ha^n (ft, ft³/s) theo bề rộng họng W (inch).</summary>
    public static readonly IReadOnlyDictionary<int, (double C, double N)> ParshallTable = new Dictionary<int, (double, double)>
    {
        [1] = (0.338, 1.55), [2] = (0.676, 1.55), [3] = (0.992, 1.55), [6] = (2.06, 1.58), [9] = (3.07, 1.53),
        [12] = (3.95, 1.55), [24] = (8.00, 1.55), [36] = (12.00, 1.57), [48] = (16.00, 1.58), [60] = (20.00, 1.59), [72] = (24.00, 1.59),
        [84] = (28.00, 1.60), [96] = (32.00, 1.61), [120] = (39.38, 1.60), [144] = (46.75, 1.60), [180] = (57.81, 1.60), [240] = (76.25, 1.60),
        [300] = (94.69, 1.60), [360] = (113.13, 1.60), [480] = (150.00, 1.60), [600] = (186.88, 1.60),
    };

    /// <summary>ISO 1438:2017 §9.6.3 Formula (5)–(13): Cd = a + a'·h/p theo b/B (nội suy tuyến tính giữa các giá trị b/B – như tiêu chuẩn cho phép).</summary>
    private static readonly (double R, double A, double A1)[] IsoCd =
        [(0, 0.587, -0.0023), (0.2, 0.589, -0.0018), (0.4, 0.591, 0.0058), (0.5, 0.592, 0.010), (0.6, 0.593, 0.018), (0.7, 0.594, 0.030),
         (0.8, 0.596, 0.045), (0.9, 0.598, 0.064), (1.0, 0.602, 0.083)];
    /// <summary>ISO 1438:2017 Hình 5: kb (mm) theo b/B (các điểm ghi trên hình; nội suy tuyến tính).</summary>
    private static readonly (double R, double Kb)[] IsoKb = [(0, 2.4), (0.2, 2.4), (0.4, 2.7), (0.6, 3.6), (0.8, 4.2), (1.0, -0.9)];

    private static double Interp(IReadOnlyList<(double R, double V)> t, double r)
    {
        if (r <= t[0].R) return t[0].V;
        for (var i = 1; i < t.Count; i++)
            if (r <= t[i].R) return t[i - 1].V + (t[i].V - t[i - 1].V) * (r - t[i - 1].R) / (t[i].R - t[i - 1].R);
        return t[^1].V;
    }

    public static (double A, double A1, double KbMm) IsoRectCoefficients(double bOverB) =>
        (Interp([.. IsoCd.Select(x => (x.R, x.A))], bOverB), Interp([.. IsoCd.Select(x => (x.R, x.A1))], bOverB), Interp(IsoKb, bOverB));

    /// <summary>Geokon 4675LV §4.1 Equation 1: H = (R1 − R0)·G + E (mm).</summary>
    /// <summary>
    /// Geokon 4675LV §4.1 Eq.1: H = (R1 − R0)·G + E. Có bù nhiệt/mật độ (§4.2 Eq.2, hệ số RHO_T = 0,0002/°C): mỗi số đọc chia (1 − RHO_T·T).
    /// LƯU Ý mâu thuẫn trong tài liệu hãng: Eq.2 in "R0·G/(1−0,0002T0) − R1·G/(1−0,0002T1)" (chiều R0 − R1) ngược chiều Eq.1 (R1 − R0);
    /// ở đây giữ chiều Eq.1 để hai cách tính trùng nhau khi nhiệt độ không đổi (đã báo chủ dự án).
    /// </summary>
    private static double VwHead(IReadOnlyDictionary<string, double> c, double r1, double r0, double? t1, double? t0, Dictionary<string, double> mid)
    {
        double h;
        if (t1 is { } a && t0 is { } b && c.TryGetValue("RHO_T", out var rho))
            h = c["G"] * (r1 / (1 - rho * a) - r0 / (1 - rho * b)) + c["E"];
        else h = c["G"] * (r1 - r0) + c["E"];
        mid["H_mm"] = h;
        return h;
    }

    /// <summary>Phương pháp có bù nhiệt TÙY CHỌN (bật khi hồ sơ có hệ số nhiệt của phương pháp).</summary>
    public static bool TemperatureOptional(string exec) =>
        exec is VwLinear or VwPoly2 or VwLinearKb or VwLinearKbReversed or VwTiltDeflection or VwLoadCellAvg or VwLoadCellAvgPoly or VwSettlementRef or VwIpiCumulative
            or Geokon4200 or GeositerOgYb01 or Geokon4911 or AceLinear or AcePolyHz or AceSettlementRef or AceSettlementRefAbc or AceMpbx or GintecLinear or GintecXtp or GintecStrain
        || (WeirShape(exec) is not null && exec.StartsWith("VW_", StringComparison.Ordinal));

    /// <summary>Lưu lượng (m³/s) từ cột nước H (mm) theo kiểu đập tràn/máng. Mực nước dưới ngưỡng (H ≤ 0) → Q = 0.</summary>
    private static double WeirFlow(string shape, IReadOnlyDictionary<string, double> c, double hMm, Dictionary<string, double> mid)
    {
        if (hMm <= 0) return 0;
        var h = hMm / 1000.0;
        var sq2g = Math.Sqrt(2 * c.GetValueOrDefault("GACC", StandardGravity));
        switch (shape)
        {
            case ShapeVNotch: // ISO 1438:2017 Formula (19)–(21)
            {
                var he = (hMm + c["KH"]) / 1000.0;
                return c["CD"] * 8.0 / 15.0 * Math.Tan(c["THETA"] * Math.PI / 360.0) * sq2g * Math.Pow(he, 2.5);
            }
            case ShapeV90Cone: // USBR WMM Ch.7 §11 Equation 7-6: Q = 2,49·h^2,48 (ft, ft³/s)
                return 2.49 * Math.Pow(h / Ft, 2.48) * Cfs;
            case ShapeRect: // ISO 1438:2017 Formula (1)–(4), Cd/kb/kh nhập tay
                return c["CD"] * 2.0 / 3.0 * sq2g * ((c["B"] + c["KB"]) / 1000.0) * Math.Pow((hMm + c["KH"]) / 1000.0, 1.5);
            case ShapeRectIso: // ISO 1438:2017 Formula (1)–(13), Hình 5; kh = 1 mm
            {
                var (a, a1, kb) = IsoRectCoefficients(c["B"] / c["BCH"]);
                var cd = a + a1 * h / (c["P"] / 1000.0);
                mid["Cd"] = cd; mid["kb_mm"] = kb;
                return cd * 2.0 / 3.0 * sq2g * ((c["B"] + kb) / 1000.0) * Math.Pow(h + 0.001, 1.5);
            }
            case ShapeRehbock: // ISO 1438:2017 §9.7.1 Formula (14)–(17)
            {
                var p = c["P"] / 1000.0;
                var cd = p <= 1 ? 0.602 + 0.083 * h / p : 0.602 + 0.004 * (p - 1) + (0.083 + 0.036 * (p - 1)) * h / p;
                mid["Cd"] = cd;
                return cd * 2.0 / 3.0 * sq2g * (c["B"] / 1000.0) * Math.Pow(h + 0.0012, 1.5);
            }
            case ShapeCipolletti: // USBR WMM Ch.7 §12 Equation 7-7: Q = 3,367·L·h^1,5 (ft, ft³/s)
                return 3.367 * (c["L"] / 1000.0 / Ft) * Math.Pow(h / Ft, 1.5) * Cfs;
            case ShapeParshall: // USBR WMM Ch.8 §10 Equation 8-3, Table 8-6 (chảy tự do)
            {
                var (cc, n) = ParshallTable[(int)Math.Round(c["W_IN"])];
                return cc * Math.Pow(h / Ft, n) * Cfs;
            }
            default: throw new ArgumentException(shape);
        }
    }

    private static IEnumerable<string> ValidateWeir(string shape, IReadOnlyDictionary<string, double> c)
    {
        if (c.TryGetValue("CD", out var cd) && !(cd > 0 && cd < 1)) yield return "Hệ số lưu lượng Cd phải trong (0; 1)";
        if (shape == ShapeVNotch && c.TryGetValue("THETA", out var th) && th is < 20 or > 100) yield return "Góc chữ V phải 20°–100° (ISO 1438:2017 §10.5.3)";
        if (c.TryGetValue("B", out var b) && !(b > 0)) yield return "Bề rộng ngưỡng tràn b phải > 0";
        if (c.TryGetValue("L", out var l) && !(l > 0)) yield return "Chiều dài ngưỡng tràn L phải > 0";
        if (c.TryGetValue("P", out var p) && !(p > 0)) yield return "Chiều cao ngưỡng tràn p phải > 0";
        if (shape == ShapeRectIso && c.TryGetValue("BCH", out var bch) && c.TryGetValue("B", out var b2) && !(bch >= b2))
            yield return "Bề rộng kênh dẫn B phải ≥ bề rộng ngưỡng tràn b";
        if (shape == ShapeRehbock && c.TryGetValue("P", out var pr) && pr > 2500) yield return "Rehbock: chiều cao ngưỡng p ≤ 2,5 m (ISO 1438 §9.7.1)";
        if (shape == ShapeParshall && c.TryGetValue("W_IN", out var w) && !ParshallTable.ContainsKey((int)Math.Round(w)))
            yield return "Bề rộng họng máng Parshall phải là một cỡ chuẩn USBR (inch): " + string.Join(", ", ParshallTable.Keys);
        if (c.TryGetValue("X_LOW", out var xl) && c.TryGetValue("X_HIGH", out var xh) && xl == xh) yield return "X_LOW phải khác X_HIGH";
        if (c.TryGetValue("GACC", out var ga) && !(ga is > 9.7 and < 9.9)) yield return "Gia tốc trọng trường g phải trong 9,7–9,9 m/s²";
    }

    private const string SrcGeokonHead = "Geokon Model 4675LV Weir Monitor Instruction Manual, Doc Rev N.2 (05/29/26), §4.1 Equation 1 (H = (R1 − R0)·G + E)";
    private const string SrcMaHead = SrcR01 + " – F-024 (mực nước 4–20 mA tuyến tính)";

    /// <summary>Sổ đăng ký đập tràn/máng: mỗi kiểu × (dây rung | 4–20 mA). Cột nước H (mm) → lưu lượng (m³/s; lõi tính đổi sang đơn vị đầu ra).</summary>
    private static IEnumerable<MethodInfo> WeirInfos()
    {
        (string Shape, string Formula, string[] Req, string[] Opt, string Source, Dictionary<string, string> Dims)[] shapes =
        [
            (ShapeVNotch, "Q = Cd·(8/15)·tan(θ/2)·√(2g)·(H + kh)^2,5", ["CD", "THETA", "KH"], ["GACC"],
                "ISO 1438:2017 §10.5 Kindsvater-Shen Formula (19)–(21): Cd Hình 8/9, kh Hình 10 (90° → 0,85 mm); giới hạn §10.5.3: 20°–100°, h ≥ 0,06 m",
                new() { ["CD"] = "hệ số lưu lượng Cd (ISO 1438 Hình 8/9)", ["THETA"] = "° (góc chữ V, 20–100)", ["KH"] = "mm (ISO 1438 Hình 10)" }),
            (ShapeV90Cone, "Chữ V 90°: Q = 2,49·h^2,48 (ft, ft³/s – Cone)", [], [],
                "USBR Water Measurement Manual, Ch.7 §11 Equation 7-6 (Cone); giới hạn 0,05–4,25 ft³/s, h 0,2–1,25 ft", []),
            (ShapeRect, "Q = Cd·(2/3)·√(2g)·(b + kb)·(H + kh)^1,5 (Cd, kb, kh nhập theo tiêu chuẩn)", ["CD", "B", "KB", "KH"], ["GACC"],
                "ISO 1438:2017 §9.6 Kindsvater-Carter Formula (1)–(4): Cd Hình 4, kb Hình 5, kh = 1 mm",
                new() { ["CD"] = "hệ số lưu lượng Cd (ISO 1438 Hình 4)", ["B"] = "mm (bề rộng ngưỡng tràn)", ["KB"] = "mm (ISO 1438 Hình 5)", ["KH"] = "mm (ISO 1438: 1 mm)" }),
            (ShapeRectIso, "Chữ nhật có co hẹp: Cd = a + a'·h/p theo b/B, kb theo b/B, kh = 1 mm (TỰ TÍNH); Q = Cd·(2/3)·√(2g)·(b + kb)·(h + kh)^1,5", ["B", "BCH", "P"], ["GACC"],
                "ISO 1438:2017 §9.6.1–9.6.3 Formula (1)–(13), Hình 5; giới hạn §9.6.4: h/p ≤ 2,5, h ≥ 0,03 m, b ≥ 0,15 m, p ≥ 0,10 m",
                new() { ["B"] = "mm (bề rộng ngưỡng tràn b)", ["BCH"] = "mm (bề rộng kênh dẫn B)", ["P"] = "mm (chiều cao ngưỡng p trên đáy kênh)" }),
            (ShapeRehbock, "Tràn toàn bề rộng (Rehbock): Cd = 0,602 + 0,083·h/p (p ≤ 1 m; công thức 17 khi 1–2,5 m); Q = Cd·(2/3)·√(2g)·b·(h + 0,0012)^1,5", ["B", "P"], ["GACC"],
                "ISO 1438:2017 §9.7.1 Rehbock Formula (14)–(17); giới hạn: h 0,03–1,0 m, b ≥ 0,30 m, p 0,06–2,5 m",
                new() { ["B"] = "mm (bề rộng ngưỡng = bề rộng kênh)", ["P"] = "mm (chiều cao ngưỡng p)" }),
            (ShapeCipolletti, "Cipolletti (hình thang 1:4): Q = 3,367·L·h^1,5 (ft, ft³/s)", ["L"], [],
                "USBR Water Measurement Manual, Ch.7 §12 Equation 7-7; độ chính xác ±5 %, h ≥ 0,2 ft và ≤ L/3",
                new() { ["L"] = "mm (chiều dài ngưỡng tràn)" }),
            (ShapeParshall, "Máng Parshall chảy tự do: Q = C·ha^n (ft, ft³/s), C và n theo bề rộng họng W", ["W_IN"], [],
                "USBR Water Measurement Manual, Ch.8 §10 Equation 8-3, Table 8-6; chảy tự do khi ngập ≤ 50 % (1–3 in), 60 % (6–9 in), 70 % (1–8 ft), 80 % (8–50 ft)",
                new() { ["W_IN"] = "inch (bề rộng họng: 1, 2, 3, 6, 9, 12, 24 … 600)" }),
        ];
        (string Shape, string Vw, string Ma)[] codes =
        [
            (ShapeVNotch, VwWeirVNotch, MaWeirVNotch), (ShapeV90Cone, VwWeirV90Cone, MaWeirV90Cone), (ShapeRect, VwWeirRect, MaWeirRect),
            (ShapeRectIso, VwWeirRectIso, MaWeirRectIso), (ShapeRehbock, VwWeirRehbock, MaWeirRehbock), (ShapeCipolletti, VwWeirCipolletti, MaWeirCipolletti),
            (ShapeParshall, VwFlumeParshall, MaFlumeParshall),
        ];
        foreach (var (shape, vw, ma) in codes)
        {
            var s = shapes.Single(x => x.Shape == shape);
            var opt = s.Opt.Contains("GACC") ? "; g mặc định 9,80665 m/s²" : "";
            var dimsVw = new Dictionary<string, string>(s.Dims) { ["G"] = "mm / digit", ["E"] = "mm (cột nước lúc đọc R0)" };
            var dimsMa = new Dictionary<string, string>(s.Dims) { ["X_LOW"] = "mm cột nước tại 4 mA", ["X_HIGH"] = "mm cột nước tại 20 mA" };
            if (s.Opt.Contains("GACC")) { dimsVw["GACC"] = "m/s² (mặc định 9,80665)"; dimsMa["GACC"] = "m/s² (mặc định 9,80665)"; }
            dimsVw["RHO_T"] = "1/°C (bù mật độ nước theo nhiệt độ – Geokon: 0,0002; để trống = không bù)";
            yield return new(vw, "VW-WEIR", "H = G·(R1 − R0) + E (mm) [bù nhiệt: G·(R1/(1 − ρT·T1) − R0/(1 − ρT·T0)) + E]; " + s.Formula + opt, ["G", "E", .. s.Req],
                [.. s.Opt, "RHO_T"], [OutputKinds.Value],
                SrcGeokonHead + " và §4.2 Equation 2 (bù nhiệt độ/mật độ); " + s.Source, "1", ["GEOKON-4675LV-EQ1", "GEOKON-4675LV-EQ2", "WEIR-" + shape],
                InputKinds.Frequency, true, dimsVw, TemperatureCoefficient: "RHO_T");
            yield return new(ma, "MA-WEIR", "H = X_LOW + (I − 4)/16·(X_HIGH − X_LOW) (mm); " + s.Formula + opt, ["X_LOW", "X_HIGH", .. s.Req], s.Opt, [OutputKinds.Value],
                SrcMaHead + "; " + s.Source, "1", ["F-024", "WEIR-" + shape], InputKinds.Current, false, dimsMa);
        }
    }

    /// <summary>Đa thức ACE theo Hz ĐÚNG phiếu: A·F² + B·F + C (C Factor theo phiếu – chủ dự án 29/11/2026).</summary>
    private static double AceAbc(IReadOnlyDictionary<string, double> c, double hz) => c["A"] * hz * hz + c["B"] * hz + c["C"];

    private static readonly string[] BrandFrequencyMethods =
        [Geokon4200, GeositerOgYb01, Geokon4911, Geokon4700, AceLinear, AcePolyHz, Ace1010, Ace1010Abc, AceSettlementRef, AceSettlementRefAbc, AceMpbx,
            GintecLinear, GintecXtp, GintecStrain, GintecXtlV90, GintecXtlRect, GintecXtlTrap];

    /// <summary>Công thức theo hãng (đầu vào Hz). Trả (giá trị, lý do lỗi, chất lượng); unit đổi khi công thức tính theo đơn vị cố định.</summary>
    private static (double Value, string? Error, string Quality) Brand(string exec, IReadOnlyDictionary<string, double> c, ZeroReading? zero, FormulaParameters p, double f1,
        MethodInput input, double dT, Dictionary<string, double> mid, ref string unit)
    {
        var r1 = f1 * f1 * DefaultDigitScale;
        mid["R1"] = r1;
        var r0 = zero?.R0Digit ?? double.NaN;
        if (zero is not null) mid["R0"] = r0;
        if (p.TemperatureCorrection) mid["dT"] = dT;
        double Ref(ExtraInput e, out string? err)
        {
            err = null;
            if (e.FrequencyHz is not { } ef || !double.IsFinite(ef)) { err = $"INPUT_EXTRA_MISSING {e.Code}"; return 0; }
            if (ef <= 0) { err = $"INPUT_EXTRA_NOT_POSITIVE {e.Code}"; return 0; }
            if (e.Coefficients is not { } ec || e.Zero is not { } ez) { err = $"REFERENCE_NOT_CONFIGURED {e.Code}"; return 0; }
            var dTe = p.TemperatureCorrection && ec.ContainsKey("Tct") && e.TemperatureC is { } te && ez.T0Celsius is { } t0e ? te - t0e : 0.0;
            if (exec == AceSettlementRef)
            {
                if (!ec.ContainsKey("GF")) { err = $"REFERENCE_NOT_CONFIGURED {e.Code}"; return 0; }
                return ec["GF"] * (ef * ef * DefaultDigitScale - ez.R0Digit) - ec.GetValueOrDefault("Tct") * dTe;
            }
            if (!ec.ContainsKey("A") || !ec.ContainsKey("B") || !ec.ContainsKey("C")) { err = $"REFERENCE_NOT_CONFIGURED {e.Code}"; return 0; }
            return AceAbc(ec, ef) - ec.GetValueOrDefault("Tct") * dTe; // ACE 1810 (ABC) / 1380: đúng phiếu, Ti = nhiệt độ ban đầu của dây đó
        }
        switch (exec)
        {
            case Geokon4200:
                return ((r1 - r0) * c["B"] * c["G"] + dT * (c.GetValueOrDefault("C1") - c.GetValueOrDefault("C2")), null, ResultQuality.Valid);
            case GeositerOgYb01:
                return (c["G"] * c["C"] * (r1 - r0) + (c.ContainsKey("Y2") ? (c.GetValueOrDefault("Y1", 12.2) - c["Y2"]) * dT : 0.0), null, ResultQuality.Valid);
            case Geokon4911:
            {
                var eps = c["C"] * (r1 - r0) + c.GetValueOrDefault("K") * dT;
                mid["strain_ue"] = eps;
                if (p.Output != OutputKinds.Force) return (eps, null, ResultQuality.Valid);
                unit = "kN";
                return (eps * c["E"] * c["A"] * 1e-6, null, ResultQuality.Valid); // µε·10⁻⁶ × GPa·10⁹ × mm²·10⁻⁶ = N → /1000 kN
            }
            case Geokon4700:
                unit = "°C";
                return (c["G"] * (r1 - c["R0"]), null, ResultQuality.Valid);
            case Ace1010:
                unit = "°C";
                return (c["GF"] * (r1 - c["ZR"]), null, ResultQuality.Valid);
            case AceLinear:
                return (c["GF"] * (r1 - r0) - c.GetValueOrDefault("Tct") * dT, null, ResultQuality.Valid);
            case AcePolyHz: // phiếu ACE: A·Hz² + B·Hz + C − Tct·(Tc − Ti) – KHÔNG trừ giá trị tại số đọc ban đầu (chủ dự án 29/11/2026)
                return (AceAbc(c, f1) - c.GetValueOrDefault("Tct") * dT, null, ResultQuality.Valid);
            case Ace1010Abc:
                unit = "°C";
                return (AceAbc(c, f1), null, ResultQuality.Valid);
            case AceSettlementRef or AceSettlementRefAbc:
            {
                var e = (input.Extras ?? []).SingleOrDefault();
                if (e is null) return (0, "REFERENCE_NOT_CONFIGURED", ResultQuality.Unavailable);
                var pr = Ref(e, out var err);
                if (err is not null) return (0, err, err.StartsWith("INPUT_EXTRA_NOT", StringComparison.Ordinal) ? ResultQuality.Invalid : ResultQuality.Unavailable);
                var pm = (exec == AceSettlementRefAbc ? AceAbc(c, f1) : c["GF"] * (r1 - r0)) - c.GetValueOrDefault("Tct") * dT;
                mid["P_sensor"] = pm; mid["P_reference"] = pr;
                unit = "mm";
                return ((pm - pr) * 10000.0 / c.GetValueOrDefault("SG", 1.0), null, ResultQuality.Valid);
            }
            case AceMpbx:
            {
                var own = AceAbc(c, f1) - c.GetValueOrDefault("Tct") * dT;
                mid["D_point"] = own;
                if (input.Extras is not { Count: > 0 } ex) return (own, null, ResultQuality.Valid); // điểm 1: đoạn 1 = điểm 1
                var d1 = Ref(ex[0], out var err);
                if (err is not null) return (0, err, err.StartsWith("INPUT_EXTRA_NOT", StringComparison.Ordinal) ? ResultQuality.Invalid : ResultQuality.Unavailable);
                mid["D_point1"] = d1;
                return (own - d1, null, ResultQuality.Valid);
            }
            case GintecLinear:
                return (c["k"] * (r1 - r0) + c.GetValueOrDefault("b") * dT, null, ResultQuality.Valid);
            case GintecXtp:
            {
                var pm = c["k"] * (r0 - r1) + c.GetValueOrDefault("b") * dT;
                mid["P_kPa"] = pm;
                if (p.Output != OutputKinds.Value) return (pm, null, ResultQuality.Valid);
                unit = "m";
                return (pm / 9.81 + c["H"], null, ResultQuality.Valid);
            }
            case GintecStrain:
            {
                var eps = c["k"] * (r1 - r0) + (p.TemperatureCorrection ? (c["b"] - c.GetValueOrDefault("ALPHA", 10.0)) * dT : 0.0);
                mid["strain"] = eps;
                if (p.Output != OutputKinds.Pressure) return (eps, null, ResultQuality.Valid);
                unit = "MPa";
                return (eps * c["E"] * 1e-3, null, ResultQuality.Valid); // 10⁻⁶ × GPa(10³ MPa)
            }
            default: // GINTEC XTL
            {
                var dl = c["K"] * (r1 - r0);
                var h = (c["H0"] + dl) / 1000.0;
                mid["dL_mm"] = dl; mid["h_m"] = h;
                unit = "m3/s";
                if (h <= 0) return (0, null, ResultQuality.Valid);
                return (exec switch
                {
                    GintecXtlV90 => 1.4 * Math.Pow(h, 2.5),
                    GintecXtlRect => (0.402 + 0.054 * h / (c["P"] / 1000.0)) * (c["B"] / 1000.0) * Math.Sqrt(2 * StandardGravity) * Math.Pow(h, 1.5),
                    _ => 1.86 * (c["B"] / 1000.0) * Math.Pow(h, 1.5),
                }, null, ResultQuality.Valid);
            }
        }
    }

    /// <summary>Đa thức với zero hiện trường: C tính lại để kết quả = 0 tại R0 (FIELD_ZERO_DELTA).</summary>
    public static double Poly2(double a, double b, double r1, double r0) => a * r1 * r1 + b * r1 - (a * r0 * r0 + b * r0);

    /// <summary>Cờ chất lượng nguồn được coi là nghi ngờ (từ adapter G2).</summary>
    public static bool IsSuspect(string? note) => note is not null &&
        (note.Contains("SUSPECT", StringComparison.Ordinal) || note.Contains("SENTINEL", StringComparison.Ordinal) || note.Contains("DEV_STATUS", StringComparison.Ordinal)
         || note.Contains("REVIEW", StringComparison.Ordinal) || note.Contains("OUT_OF_RANGE", StringComparison.Ordinal) || note.Contains("TEST_REPORT", StringComparison.Ordinal));
}
