namespace AitoMonitoring.Domain.Engineering;

/// <summary>Chất lượng kết quả kỹ thuật (ICD-R01-05 §6). Thiếu dữ liệu là UNAVAILABLE, không bao giờ là số 0.</summary>
public static class ResultQuality
{
    public const string Valid = "VALID";
    public const string Suspect = "SUSPECT";
    public const string Invalid = "INVALID";
    public const string NotEvaluated = "NOT_EVALUATED";
    public const string Unavailable = "UNAVAILABLE";
}

/// <summary>Đầu ra của phép tính: loại áp suất / mực nước / chuyển vị.</summary>
public static class OutputKinds
{
    public const string Pressure = "PRESSURE";
    public const string WaterLevel = "WATER_LEVEL";
    public const string Displacement = "DISPLACEMENT";
}

/// <summary>Một phương pháp tính có NGUỒN tài liệu hãng (mức xác minh 2 – SENSOR_ENGINE §10). Không có biểu thức tự do (REQ-ENG-003).</summary>
public sealed record MethodInfo(
    string Code,
    string SensorGroup,
    string Description,
    IReadOnlyList<string> RequiredCoefficients,
    IReadOnlyList<string> OptionalCoefficients,
    IReadOnlyList<string> Outputs,
    string Source);

/// <summary>Hệ số từ chứng chỉ serial; CoefficientUnit là đơn vị đầu ra trên mỗi digit (vd. kPa, MPa, mm).</summary>
public sealed record Calibration(IReadOnlyDictionary<string, double> Coefficients, string OutputUnit);

/// <summary>Số đọc zero/ban đầu đã duyệt (REQ-ENG-006): R0 (digit) và T0 (°C, có thể không có).</summary>
public sealed record ZeroReading(double R0Digit, double? T0Celsius);

/// <summary>Tham số không thuộc chứng chỉ, có nguồn: kiểu đầu ra, hệ số F đổi kPa → m nước (bảng BGK), cao độ đầu đo, có bù nhiệt hay không.</summary>
public sealed record FormulaParameters(string Output, bool TemperatureCorrection, double? WaterFactorMPerKPa = null, double? SensorElevationM = null, bool RelativeLevel = false);

/// <summary>Đầu vào một thời điểm đo: tần số (Hz) và nhiệt độ (°C) cùng thời điểm; null = thiếu. Cờ nguồn chuyển sang đánh giá chất lượng.</summary>
public sealed record MethodInput(double? FrequencyHz, double? TemperatureC, string? FrequencyNote = null, string? TemperatureNote = null);

public sealed record MethodResult(double? Value, string Unit, string Quality, string? Reason);

/// <summary>
/// Thư viện phương pháp tính G3 đợt 1 (QĐ-G3-03). Mọi công thức trích từ tài liệu hãng có trong hồ sơ dự án; hệ số chỉ từ chứng chỉ serial.
/// Hàm thuần, tất định (ICD05-T10). QA cơ bản (quy tắc BASIC-1): thiếu đầu vào, tần số ≤ 0, cờ nghi ngờ từ nguồn, thiếu nhiệt khi bắt buộc.
/// </summary>
public static class EngineeringMethods
{
    public const string QaRuleVersion = "BASIC-1";
    public const string BgkLinear = "VW_BGK_LINEAR";
    public const string BgkPoly2 = "VW_BGK_POLY2";
    public const string GeositerCrack = "VW_GEOSITER_CRACK_LINEAR";
    private const string BgkSource = "BGK-4500SV/SVR Installation and Operation Manual Rev. A 2025, §4.1–4.2";
    private const string CrackSource = "Geositer Vibrating Wire Crack Meter manual, §5.1 (Formula 1–3)";

    public static readonly IReadOnlyList<MethodInfo> All =
    [
        new(BgkLinear, "VW-PZ", "P = G·(R1 − R0) + K·(T1 − T0); R = f²/1000 (digit)", ["G"], ["K"], [OutputKinds.Pressure, OutputKinds.WaterLevel], BgkSource),
        new(BgkPoly2, "VW-PZ", "P = A·R1² + B·R1 + C + K·(T1 − T0); C = −(A·R0² + B·R0) từ zero hiện trường", ["A", "B"], ["K"], [OutputKinds.Pressure, OutputKinds.WaterLevel], BgkSource),
        new(GeositerCrack, "VW-JM", "D = (R1 − R0)·G + (T1 − T0)·K; R = Hz²/1000 (digit)", ["G"], ["K"], [OutputKinds.Displacement], CrackSource),
    ];

    public static MethodInfo? Find(string code) => All.FirstOrDefault(m => m.Code == code);

    /// <summary>Digit (frequency modulus) = f² / 1000 – cả hai tài liệu hãng (BGK §3.1/4.1, Geositer Formula 1).</summary>
    public static double Digit(double frequencyHz) => frequencyHz * frequencyHz / 1000.0;

    /// <summary>Kiểm tra cấu hình trước khi duyệt/chạy. Trả danh sách lỗi (rỗng = hợp lệ).</summary>
    public static IReadOnlyList<string> Validate(string method, Calibration? cal, ZeroReading? zero, FormulaParameters p)
    {
        var errors = new List<string>();
        var m = Find(method);
        if (m is null) { errors.Add($"Phương pháp '{method}' không có trong thư viện"); return errors; }
        if (!m.Outputs.Contains(p.Output)) errors.Add($"Phương pháp {method} không cho đầu ra {p.Output}");
        if (cal is not null)
        {
            foreach (var c in m.RequiredCoefficients)
                if (!cal.Coefficients.TryGetValue(c, out var v) || !double.IsFinite(v)) errors.Add($"Chứng chỉ thiếu hệ số {c}");
            foreach (var c in cal.Coefficients.Keys)
                if (!m.RequiredCoefficients.Contains(c) && !m.OptionalCoefficients.Contains(c)) errors.Add($"Hệ số {c} không thuộc phương pháp {method}");
            if (p.TemperatureCorrection && !cal.Coefficients.ContainsKey("K")) errors.Add("Bật bù nhiệt nhưng chứng chỉ không có hệ số K");
        }
        if (p.TemperatureCorrection && zero is { T0Celsius: null }) errors.Add("Bật bù nhiệt nhưng zero không có nhiệt độ ban đầu T0");
        if (p.Output == OutputKinds.WaterLevel)
        {
            if (p.WaterFactorMPerKPa is not > 0) errors.Add("Đầu ra mực nước cần hệ số F (m/kPa) có nguồn");
            if (!p.RelativeLevel && p.SensorElevationM is null) errors.Add("Mực nước tuyệt đối cần cao độ đầu đo (REQ-ENG-009); hoặc chọn mực nước tương đối");
        }
        return errors;
    }

    /// <summary>
    /// Tính một thời điểm. pressureToKPa: hệ số đổi đơn vị đầu ra chứng chỉ (kPa/MPa) → kPa, lấy từ danh mục đơn vị (null nếu không phải áp suất).
    /// </summary>
    public static MethodResult Compute(string method, Calibration cal, ZeroReading zero, FormulaParameters p, MethodInput input, double? pressureToKPa = null)
    {
        var outUnit = p.Output == OutputKinds.WaterLevel ? "m" : cal.OutputUnit;
        if (input.FrequencyHz is not { } f || !double.IsFinite(f)) return new(null, outUnit, ResultQuality.Unavailable, "INPUT_FREQUENCY_MISSING");
        if (f <= 0) return new(null, outUnit, ResultQuality.Invalid, "INPUT_FREQUENCY_NOT_POSITIVE");
        double? t = input.TemperatureC is { } tc && double.IsFinite(tc) ? tc : null;
        if (p.TemperatureCorrection && t is null) return new(null, outUnit, ResultQuality.Unavailable, "INPUT_TEMPERATURE_MISSING"); // không tự gán 20 °C (REQ-ENG-010)

        var r1 = Digit(f);
        var k = cal.Coefficients.GetValueOrDefault("K");
        var tempTerm = p.TemperatureCorrection ? k * (t!.Value - zero.T0Celsius!.Value) : 0.0;
        double value = method switch
        {
            BgkLinear => cal.Coefficients["G"] * (r1 - zero.R0Digit) + tempTerm,
            BgkPoly2 => Poly2(cal.Coefficients["A"], cal.Coefficients["B"], r1, zero.R0Digit) + tempTerm,
            GeositerCrack => (r1 - zero.R0Digit) * cal.Coefficients["G"] + tempTerm,
            _ => throw new ArgumentException($"Phương pháp không hỗ trợ: {method}"),
        };

        if (p.Output == OutputKinds.WaterLevel)
        {
            if (pressureToKPa is not { } toKpa) return new(null, outUnit, ResultQuality.Unavailable, "PRESSURE_UNIT_UNKNOWN");
            value = value * toKpa * p.WaterFactorMPerKPa!.Value + (p.RelativeLevel ? 0 : p.SensorElevationM!.Value);
        }
        if (!double.IsFinite(value)) return new(null, outUnit, ResultQuality.Invalid, "RESULT_NOT_FINITE");

        var notes = new List<string>();
        if (IsSuspect(input.FrequencyNote)) notes.Add("INPUT_FREQUENCY_SUSPECT");
        if (p.TemperatureCorrection && IsSuspect(input.TemperatureNote)) notes.Add("INPUT_TEMPERATURE_SUSPECT");
        if (p.Output == OutputKinds.WaterLevel && p.RelativeLevel) notes.Add("RELATIVE_LEVEL");
        var quality = notes.Any(n => n.EndsWith("_SUSPECT", StringComparison.Ordinal)) ? ResultQuality.Suspect : ResultQuality.Valid;
        return new(value, outUnit, quality, notes.Count == 0 ? null : string.Join(";", notes));
    }

    /// <summary>BGK: C tính lại từ zero hiện trường bằng cách đặt P = 0 tại R0 (C của chứng chỉ chỉ để tham khảo).</summary>
    public static double Poly2(double a, double b, double r1, double r0) => a * r1 * r1 + b * r1 - (a * r0 * r0 + b * r0);

    /// <summary>Cờ chất lượng nguồn được coi là nghi ngờ (từ adapter G2).</summary>
    public static bool IsSuspect(string? note) => note is not null &&
        (note.Contains("SUSPECT", StringComparison.Ordinal) || note.Contains("SENTINEL", StringComparison.Ordinal) || note.Contains("DEV_STATUS", StringComparison.Ordinal)
         || note.Contains("REVIEW", StringComparison.Ordinal) || note.Contains("OUT_OF_RANGE", StringComparison.Ordinal) || note.Contains("TEST_REPORT", StringComparison.Ordinal));
}
