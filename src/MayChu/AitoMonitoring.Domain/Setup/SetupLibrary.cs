using AitoMonitoring.Domain.Alarms;
using AitoMonitoring.Domain.Engineering;

namespace AitoMonitoring.Domain.Setup;

/// <summary>
/// Thư viện thiết lập LẬP SẴN BẰNG LẬP TRÌNH (QĐ chủ dự án 24/11/2026): loại cảm biến, loại datalogger, loại kênh.
/// Người dùng chỉ CHỌN đúng loại – không tạo/sửa thư viện trên giao diện. Công thức tính lấy từ <see cref="EngineeringMethods"/>.
/// Mô hình: Kênh (của datalogger) ≠ Tín hiệu (của cảm biến) ≠ Giá trị (kết quả kỹ thuật). Loại cảm biến quy định tín hiệu và giá trị;
/// loại kênh quy định nhận được tín hiệu gì → hệ thống tự biết một cảm biến chiếm mấy kênh.
/// </summary>
public static class ChannelKinds
{
    /// <summary>Kênh dây rung: đọc tần số (Hz) và nhiệt điện trở (°C) trên CÙNG một kênh.</summary>
    public const string VibratingWire = "VW";
    /// <summary>Kênh analog dòng 4–20 mA / điện áp (Seneca Z-8AI cấu hình từng kênh).</summary>
    public const string Analog = "AI";
}

public static class SignalKinds
{
    public const string VibratingWire = "VW";
    public const string Current = "MA";
    public const string Voltage = "V";

    /// <summary>Tín hiệu nào cắm được vào loại kênh nào.</summary>
    public static bool Fits(string signal, string channel) => (signal, channel) switch
    {
        (VibratingWire, ChannelKinds.VibratingWire) => true,
        (Current or Voltage, ChannelKinds.Analog) => true,
        _ => false,
    };

    /// <summary>Thứ nguyên + đơn vị của số đọc thô chính mà collector gửi cho tín hiệu (khớp Dimensions phía collector).</summary>
    public static (string Dimension, string Unit) Raw(string signal) => signal switch
    {
        VibratingWire => ("frequency", "Hz"),
        Current => ("current", "mA"),
        Voltage => ("voltage", "V"),
        _ => throw new ArgumentException($"Tín hiệu không hỗ trợ: {signal}"),
    };
}

/// <summary>Một tín hiệu của cảm biến. Code rỗng = cảm biến một tín hiệu; "A"/"B"/"P1"… khi nhiều tín hiệu.</summary>
public sealed record SignalDef(string Code, string LabelVi, string Kind)
{
    public bool WithTemperature => Kind == SignalKinds.VibratingWire;
}

/// <summary>Đại lượng chọn được cho loại cảm biến (đầu ra kỹ thuật + đơn vị cho phép).</summary>
public sealed record QuantityChoice(string Code, string LabelVi, string Output, string Dimension, IReadOnlyList<string> Units, IReadOnlyList<double[]> Ranges);

public sealed record SensorTypeDef(string Code, string NameVi, string Group, IReadOnlyList<SignalDef> Signals, IReadOnlyList<string> Methods,
    IReadOnlyList<QuantityChoice> Quantities)
{
    public bool MultiSignal => Signals.Count > 1;
    /// <summary>Hệ số dải đo: với analog, X_LOW/X_HIGH = dải đo (không nhập thêm); với dây rung, hệ số theo tờ Calibration.</summary>
    public static bool RangeIsCoefficient(string method) => EngineeringMethods.Resolve(method) is EngineeringMethods.Analog420 or EngineeringMethods.AnalogVoltage;
}

public sealed record DataloggerTypeDef(string ProfileCode, string NameVi, string Manufacturer, string Model, int DefaultChannels, string ChannelKind,
    bool Ready, string? NotReadyReason);

public static class SetupLibrary
{
    private static readonly double[][] PressureRanges = [[0, 350], [0, 700], [0, 1000], [0, 2000], [0, 3000]];
    private static QuantityChoice Pressure(params double[][] r) => new("PRESSURE", "Áp lực", OutputKinds.Pressure, "pressure", ["kPa", "MPa", "bar"], r.Length > 0 ? r : PressureRanges);
    private static QuantityChoice Displacement(params double[][] r) => new("DISPLACEMENT", "Chuyển vị", OutputKinds.Displacement, "length", ["mm", "cm", "m"], r);
    private static readonly QuantityChoice WaterLevel = new("WATER_LEVEL", "Mực nước", OutputKinds.Value, "length", ["m", "cm"], [[0, 5], [0, 10], [0, 20], [0, 50]]);
    private static readonly QuantityChoice Temperature = new("TEMPERATURE", "Nhiệt độ", OutputKinds.Temperature, "temperature", ["°C"], [[-20, 80], [0, 100]]);
    private static readonly QuantityChoice Force = new("FORCE", "Lực", OutputKinds.Force, "force", ["kN", "N"], [[0, 500], [0, 1000], [0, 2000]]);
    private static readonly QuantityChoice Angle = new("ANGLE", "Góc nghiêng", OutputKinds.Value, "angle", ["°"], [[-15, 15], [-30, 30]]);
    private static readonly QuantityChoice Strain = new("STRAIN", "Biến dạng", OutputKinds.Strain, "strain", ["µε"], [[0, 3000]]);

    private static readonly SignalDef[] OneVw = [new("", "Dây rung", SignalKinds.VibratingWire)];
    private static readonly SignalDef[] OneMa = [new("", "4–20 mA", SignalKinds.Current)];
    private static readonly SignalDef[] OneV = [new("", "Điện áp", SignalKinds.Voltage)];
    private static SignalDef[] VwPoints(int n) => [.. Enumerable.Range(1, n).Select(i => new SignalDef($"P{i}", $"Điểm {i}", SignalKinds.VibratingWire))];

    public static readonly IReadOnlyList<SensorTypeDef> SensorTypes =
    [
        new("VW_PIEZOMETER", "Piezometer dây rung", "VW", OneVw, [EngineeringMethods.VwLinear, EngineeringMethods.VwPoly2], [Pressure()]),
        new("VW_CRACKMETER", "Đo khe nứt dây rung", "VW", OneVw, [EngineeringMethods.VwLinear, EngineeringMethods.Geokon4420], [Displacement([0, 12.5], [0, 25], [0, 50], [0, 100])]),
        new("VW_STRAIN", "Đo biến dạng dây rung", "VW", OneVw, [EngineeringMethods.ConcreteStrain, EngineeringMethods.VwLinear], [Strain]),
        new("VW_EARTH_PRESSURE", "Áp lực đất dây rung", "VW", OneVw, [EngineeringMethods.VwLinear, EngineeringMethods.VwLinearKb], [Pressure()]),
        new("VW_LOAD_CELL", "Lực kế dây rung", "VW", OneVw, [EngineeringMethods.VwLinear, EngineeringMethods.VwPoly2], [Force]),
        new("VW_EXTENSOMETER_2", "Extensometer dây rung 2 điểm", "VW", VwPoints(2), [EngineeringMethods.VwLinear, EngineeringMethods.VwPoly2], [Displacement([0, 50], [0, 100], [0, 150])]),
        new("VW_EXTENSOMETER_3", "Extensometer dây rung 3 điểm", "VW", VwPoints(3), [EngineeringMethods.VwLinear, EngineeringMethods.VwPoly2], [Displacement([0, 50], [0, 100], [0, 150])]),
        new("VW_EXTENSOMETER_4", "Extensometer dây rung 4 điểm", "VW", VwPoints(4), [EngineeringMethods.VwLinear, EngineeringMethods.VwPoly2], [Displacement([0, 50], [0, 100], [0, 150])]),
        new("MA_SENSOR", "Cảm biến 4–20 mA", "ANALOG", OneMa, [EngineeringMethods.Analog420],
            [Pressure(), WaterLevel, Displacement([0, 50], [0, 100], [0, 500]), Temperature, Force, Angle]),
        new("MA_TILT_2AXIS", "Đo nghiêng 2 trục 4–20 mA", "ANALOG",
            [new("A", "Trục A", SignalKinds.Current), new("B", "Trục B", SignalKinds.Current)], [EngineeringMethods.Analog420], [Angle]),
        new("V_SENSOR", "Cảm biến 0–10 V", "ANALOG", OneV, [EngineeringMethods.AnalogVoltage],
            [Pressure(), WaterLevel, Displacement([0, 50], [0, 100], [0, 500]), Temperature, Force, Angle]),
    ];

    public static readonly IReadOnlyList<DataloggerTypeDef> DataloggerTypes =
    [
        new("SENECA_Z8AI_R02", "Seneca Z-8AI (8 kênh analog)", "Seneca", "Z-8AI", 8, ChannelKinds.Analog, true, null),
        new("GEOSITER_VWRTU_R03", "Geositer VW-RTU (dây rung)", "Geositer", "VW-RTU", 16, ChannelKinds.VibratingWire, true, null),
        new("HUASI_DCT20S_R02", "Huasi DCT20S (dây rung)", "Huasi", "DCT20S", 16, ChannelKinds.VibratingWire, true, null),
        new("HUASI_C2000_R02", "Huasi C2000", "Huasi", "C2000", 8, ChannelKinds.Analog, false, "Chưa có tệp số liệu mẫu của hãng – chưa đọc được số đo"),
        new("GEOSITER_OGMIX2026_R03", "Geositer OG-MIX2026", "Geositer", "OG-MIX2026", 8, ChannelKinds.VibratingWire, false, "Thiếu phụ lục giao thức của hãng"),
    ];

    public static SensorTypeDef? Sensor(string? code) => SensorTypes.FirstOrDefault(t => t.Code == code);
    public static DataloggerTypeDef? Datalogger(string? profileCode) => DataloggerTypes.FirstOrDefault(t => t.ProfileCode == profileCode);

    /// <summary>Hệ số người dùng nhập theo tờ Calibration (không gồm hệ số suy từ dải đo).</summary>
    public static IReadOnlyList<(string Name, bool Required, string Unit)> CalibrationFields(string method, string outUnit)
    {
        var m = EngineeringMethods.Find(method) ?? throw new ArgumentException($"Công thức không có trong thư viện: {method}");
        var exec = EngineeringMethods.Resolve(method);
        var fromRange = exec is EngineeringMethods.Analog420 ? new[] { "X_LOW", "X_HIGH" }
            : exec is EngineeringMethods.AnalogVoltage ? ["X_LOW", "X_HIGH"] : [];
        string U(string c) => m.CoefficientDimensions is { } d && d.TryGetValue(c, out var s) ? s.Replace("đơn vị đầu ra", outUnit) : "";
        return [.. m.RequiredCoefficients.Where(c => !fromRange.Contains(c)).Select(c => (c, true, U(c))),
                .. m.OptionalCoefficients.Where(c => !fromRange.Contains(c)).Select(c => (c, false, U(c)))];
    }

    /// <summary>Hệ số đầy đủ gửi vào lõi tính: hệ số nhập + hệ số suy từ dải đo (analog). Điện áp mặc định 0–10 V nếu không nhập.</summary>
    public static Dictionary<string, double> FullCoefficients(string method, IReadOnlyDictionary<string, double> entered, double rangeMin, double rangeMax)
    {
        var c = new Dictionary<string, double>(entered);
        var exec = EngineeringMethods.Resolve(method);
        if (exec is EngineeringMethods.Analog420 or EngineeringMethods.AnalogVoltage) { c["X_LOW"] = rangeMin; c["X_HIGH"] = rangeMax; }
        if (exec is EngineeringMethods.AnalogVoltage) { c.TryAdd("V_LOW", 0); c.TryAdd("V_HIGH", 10); }
        return c;
    }

    /// <summary>
    /// Ba ngưỡng Vàng · Cam · Đỏ bắt buộc (QĐ 24/11). Chiều "&gt;" (vượt khi lớn hơn): Vàng &lt; Cam &lt; Đỏ; chiều "&lt;": Vàng &gt; Cam &gt; Đỏ.
    /// </summary>
    public static (IReadOnlyList<ThresholdLevel>? Levels, string? Error) Thresholds(string direction, double? yellow, double? orange, double? red)
    {
        if (direction is not (">" or "<")) return (null, "Chiều ngưỡng phải là \">\" (vượt khi lớn hơn) hoặc \"<\" (vượt khi nhỏ hơn).");
        if (yellow is not { } y || orange is not { } o || red is not { } r || !double.IsFinite(y) || !double.IsFinite(o) || !double.IsFinite(r))
            return (null, "Nhập đủ ba ngưỡng Vàng, Cam, Đỏ.");
        var ok = direction == ">" ? y < o && o < r : y > o && o > r;
        if (!ok) return (null, direction == ">" ? "Ngưỡng phải tăng dần: Vàng < Cam < Đỏ." : "Ngưỡng phải giảm dần: Vàng > Cam > Đỏ.");
        ThresholdLevel L(string code, int rank, string label, double v) => new(code, rank, label, ThresholdKinds.Absolute, [new(direction, v)]);
        return ([L("YELLOW", 1, "Vàng", y), L("ORANGE", 2, "Cam", o), L("RED", 3, "Đỏ", r)], null);
    }

    /// <summary>Tọa độ WGS84 kiểu Google Maps.</summary>
    public static string? CheckLatLon(double? lat, double? lon) =>
        lat is not { } a || lon is not { } o ? "Nhập tọa độ (vĩ độ, kinh độ) hoặc chọn trên bản đồ."
        : !double.IsFinite(a) || !double.IsFinite(o) || a is < -90 or > 90 || o is < -180 or > 180 ? "Tọa độ không hợp lệ (vĩ độ −90…90, kinh độ −180…180)."
        : a == 0 && o == 0 ? "Tọa độ 0, 0 không hợp lệ – kiểm tra lại." : null;
}
