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
    /// <summary>Chỉ dùng nhiệt điện trở của kênh dây rung (loại cảm biến Temperature) – số đọc °C datalogger đã quy đổi.</summary>
    public const string Thermistor = "TH";

    /// <summary>Tín hiệu nào cắm được vào loại kênh nào.</summary>
    public static bool Fits(string signal, string channel) => (signal, channel) switch
    {
        (VibratingWire or Thermistor, ChannelKinds.VibratingWire) => true,
        (Current or Voltage, ChannelKinds.Analog) => true,
        _ => false,
    };

    /// <summary>Thứ nguyên + đơn vị của số đọc thô chính mà collector gửi cho tín hiệu (khớp Dimensions phía collector).</summary>
    public static (string Dimension, string Unit) Raw(string signal) => signal switch
    {
        VibratingWire => ("frequency", "Hz"),
        Current => ("current", "mA"),
        Voltage => ("voltage", "V"),
        Thermistor => ("temperature", "°C"),
        _ => throw new ArgumentException($"Tín hiệu không hỗ trợ: {signal}"),
    };
}

/// <summary>
/// Một tín hiệu của cảm biến. Code rỗng = cảm biến một tín hiệu; "A"/"B"/"P1"… khi nhiều tín hiệu.
/// Role: "" = tín hiệu chính (có kết quả kỹ thuật, ngưỡng riêng); AUX = dây phụ chỉ góp số đọc (Load Cell nhiều dây);
/// AUX_CAL = dây phụ có hệ số + zero riêng nhưng không có kết quả/ngưỡng riêng (cảm biến chuẩn của Settlement).
/// </summary>
public sealed record SignalDef(string Code, string LabelVi, string Kind, string Role = "")
{
    public const string Aux = "AUX", AuxCal = "AUX_CAL";
    public bool WithTemperature => Kind == SignalKinds.VibratingWire;
    public bool IsAux => Role is Aux or AuxCal;
}

/// <summary>Đại lượng chọn được cho loại cảm biến (đầu ra kỹ thuật + đơn vị cho phép).</summary>
public sealed record QuantityChoice(string Code, string LabelVi, string Output, string Dimension, IReadOnlyList<string> Units, IReadOnlyList<double[]> Ranges);

/// <summary>
/// Extras: cách công thức của tín hiệu chính đọc thêm các tín hiệu khác cùng thời điểm – null (không), OTHERS (tín hiệu chính đọc mọi dây phụ:
/// Load Cell trung bình, Settlement trừ cảm biến chuẩn), BELOW (tín hiệu thứ k đọc các tín hiệu 1…k−1: Inclinometer cộng dồn từ đáy).
/// </summary>
public sealed record SensorTypeDef(string Code, string NameVi, string Group, IReadOnlyList<SignalDef> Signals, IReadOnlyList<string> Methods,
    IReadOnlyList<QuantityChoice> Quantities, string? Extras = null)
{
    public const string ExtrasOthers = "OTHERS", ExtrasBelow = "BELOW";
    public bool MultiSignal => Signals.Count > 1;

    /// <summary>Các tín hiệu mà công thức của tín hiệu <paramref name="code"/> đọc thêm (theo thứ tự).</summary>
    public IReadOnlyList<SignalDef> ExtrasOf(string code)
    {
        var sig = Signals.FirstOrDefault(s => s.Code == code);
        if (sig is null || sig.IsAux) return [];
        return Extras switch
        {
            ExtrasOthers => [.. Signals.Where(s => s.IsAux)],
            ExtrasBelow => [.. Signals.TakeWhile(s => s.Code != code)],
            _ => [],
        };
    }
    /// <summary>Hệ số dải đo: với analog, X_LOW/X_HIGH = dải đo (không nhập thêm); với dây rung, hệ số theo tờ Calibration.</summary>
    public static bool RangeIsCoefficient(string method) => EngineeringMethods.Resolve(method) is EngineeringMethods.Analog420 or EngineeringMethods.AnalogVoltage;
}

public sealed record DataloggerTypeDef(string ProfileCode, string NameVi, string Manufacturer, string Model, int DefaultChannels, string ChannelKind,
    bool Ready, string? NotReadyReason);

/// <summary>
/// Danh mục loại cảm biến (cấu trúc lại 25/11/2026 – chủ dự án: "cấu trúc sẵn theo thông tin các hãng nổi tiếng"). Nhóm A dây rung theo dòng sản phẩm
/// chuẩn của Geokon / Geositer / ACE Instrument / Cyber-Terra / Encardio; nhóm B analog 4–20 mA (và 0–10 V). Mã loại cũ GIỮ NGUYÊN (dữ liệu đang có
/// không phải khai lại) – chỉ đổi tên hiển thị. Công thức mới ghi nguồn tại <see cref="EngineeringMethods"/>.
/// </summary>
public static class SetupLibrary
{
    private static readonly double[][] PressureRanges = [[0, 350], [0, 700], [0, 1000], [0, 2000], [0, 3000]];
    private static QuantityChoice Pressure(params double[][] r) => new("PRESSURE", "Áp lực", OutputKinds.Pressure, "pressure", ["kPa", "MPa", "bar", "kg/cm²"], r.Length > 0 ? r : PressureRanges);
    private static QuantityChoice Displacement(params double[][] r) => new("DISPLACEMENT", "Chuyển vị", OutputKinds.Displacement, "length", ["mm", "cm", "m"], r);
    private static readonly QuantityChoice WaterLevel = new("WATER_LEVEL", "Mực nước", OutputKinds.Value, "length", ["m", "cm"], [[0, 5], [0, 10], [0, 20], [0, 50]]);
    private static readonly QuantityChoice Temperature = new("TEMPERATURE", "Nhiệt độ", OutputKinds.Temperature, "temperature", ["°C"], [[-20, 80], [0, 100]]);
    private static readonly QuantityChoice Force = new("FORCE", "Lực", OutputKinds.Force, "force", ["kN", "N"], [[0, 500], [0, 1000], [0, 2000]]);
    private static readonly QuantityChoice Angle = new("ANGLE", "Góc nghiêng", OutputKinds.Value, "angle", ["°"], [[-15, 15], [-30, 30]]);
    private static readonly QuantityChoice Strain = new("STRAIN", "Biến dạng", OutputKinds.Strain, "strain", ["µε"], [[0, 3000]]);
    /// <summary>Geokon 4650 §4.1: E = E0 − (R1 − R0)·G → lún (dương = lún xuống) = (R1 − R0)·G (+ K·ΔT). Chưa trừ thay đổi bình chứa ERES.</summary>
    private static readonly QuantityChoice Settlement = new("SETTLEMENT", "Lún (+ là lún xuống)", OutputKinds.Displacement, "length", ["mm", "cm", "m"], [[0, 3500], [0, 7000], [0, 17000]]);
    private static readonly QuantityChoice Deflection = new("DEFLECTION", "Chuyển vị ngang", OutputKinds.Displacement, "length", ["mm", "cm"], [[-50, 50], [-100, 100]]);
    private static readonly QuantityChoice Tilt = new("TILT", "Góc nghiêng", OutputKinds.Value, "angle", ["°"], [[-10, 10], [-15, 15]]);
    private static readonly QuantityChoice Stress = new("STRESS", "Ứng suất", OutputKinds.Pressure, "pressure", ["MPa", "kPa", "kg/cm²"], [[0, 10], [0, 20], [0, 70]]);
    private static readonly QuantityChoice Flow = new("FLOW", "Lưu lượng", OutputKinds.Value, "flow", ["L/s", "m3/s"], [[0, 10], [0, 50], [0, 100]]);
    private static readonly QuantityChoice Distance = new("DISTANCE", "Khoảng cách", OutputKinds.Value, "length", ["m", "cm", "mm"], [[0, 5], [0, 10], [0, 30]]);

    private static readonly SignalDef[] OneVw = [new("", "Dây rung", SignalKinds.VibratingWire)];
    private static readonly SignalDef[] OneMa = [new("", "4–20 mA", SignalKinds.Current)];
    private static readonly SignalDef[] OneV = [new("", "Điện áp", SignalKinds.Voltage)];
    private static readonly SignalDef[] OneTh = [new("", "Nhiệt điện trở (kênh dây rung)", SignalKinds.Thermistor)];
    private static readonly SignalDef[] VwAxes = [new("A", "Trục A", SignalKinds.VibratingWire), new("B", "Trục B", SignalKinds.VibratingWire)];
    private static readonly SignalDef[] MaAxes = [new("A", "Trục A", SignalKinds.Current), new("B", "Trục B", SignalKinds.Current)];
    private static SignalDef[] VwPoints(int n) => [.. Enumerable.Range(1, n).Select(i => new SignalDef($"P{i}", $"Điểm {i}", SignalKinds.VibratingWire))];
    /// <summary>Công thức dây rung chuẩn theo hãng: G·(R1 − R0) (Geokon, Geositer, BGK, Encardio) · đa thức · G·(R0 − R1) và theo chu kỳ (Soil Instruments).</summary>
    private static readonly string[] VwStd = [EngineeringMethods.VwLinear, EngineeringMethods.VwPoly2, EngineeringMethods.VwLinearR0R1, EngineeringMethods.VwPeriod];
    private static readonly string[] VwStdKb = [.. VwStd, EngineeringMethods.VwLinearKb, EngineeringMethods.VwLinearKbReversed];
    private static SensorTypeDef LoadCell(int n) =>
        new($"VW_LOAD_CELL_{n}", $"Load Cell {n} dây – trung bình (dây rung)", "VW",
            [new("G1", "Dây 1 (kết quả, zero = trung bình không tải)", SignalKinds.VibratingWire),
             .. Enumerable.Range(2, n - 1).Select(i => new SignalDef($"G{i}", $"Dây {i}", SignalKinds.VibratingWire, SignalDef.Aux))],
            [EngineeringMethods.VwLoadCellAvg, EngineeringMethods.VwLoadCellAvgPoly], [Force], SensorTypeDef.ExtrasOthers);
    private static SensorTypeDef IpiString(int n) =>
        new($"VW_IPI_STRING_{n}", $"Inclinometer đặt cố định – chuỗi {n} đoạn, cộng dồn từ đáy (dây rung)", "VW",
            [.. Enumerable.Range(1, n).Select(i => new SignalDef($"S{i}", i == 1 ? "Đoạn 1 (dưới cùng)" : $"Đoạn {i}", SignalKinds.VibratingWire))],
            [EngineeringMethods.VwIpiCumulative], [Deflection], SensorTypeDef.ExtrasBelow);
    private static SensorTypeDef Ext(int n) =>
        new($"VW_EXTENSOMETER_{n}", $"Extensometer {n} điểm (dây rung)", "VW", VwPoints(n), VwStd, [Displacement([0, 50], [0, 100], [0, 150])]);
    private static readonly QuantityChoice[] AnalogAny =
        [Pressure(), WaterLevel, Displacement([0, 50], [0, 100], [0, 500]), Temperature, Force, Angle, Flow, Distance];

    public static readonly IReadOnlyList<SensorTypeDef> SensorTypes =
    [
        // ---- A. Dây rung (Geokon, Geositer, ACE Instrument, Cyber-Terra, Encardio…)
        new("VW_PIEZOMETER", "Piezometer – áp lực nước lỗ rỗng (dây rung)", "VW", OneVw, VwStdKb, [Pressure()]),
        new("VW_INCLINOMETER_1", "Inclinometer đặt cố định 1 trục (dây rung)", "VW", OneVw, [EngineeringMethods.VwTiltDeflection], [Deflection]),
        new("VW_INCLINOMETER_2", "Inclinometer đặt cố định 2 trục (dây rung)", "VW", VwAxes, [EngineeringMethods.VwTiltDeflection], [Deflection]),
        IpiString(3), IpiString(4), IpiString(5), IpiString(6), IpiString(8), IpiString(10),
        new("VW_STRAIN", "Strain Gauge – biến dạng (dây rung)", "VW", OneVw, [EngineeringMethods.ConcreteStrain, EngineeringMethods.VwLinear], [Strain]),
        new("VW_CRACKMETER", "Displacement Transducer – khe nứt, khe co giãn (dây rung)", "VW", OneVw, [EngineeringMethods.VwLinear, EngineeringMethods.Geokon4420,
                EngineeringMethods.VwPoly2, EngineeringMethods.VwLinearR0R1, EngineeringMethods.VwPeriod],
            [Displacement([0, 12.5], [0, 25], [0, 50], [0, 100])]),
        Ext(1), Ext(2), Ext(3), Ext(4), Ext(5), Ext(6),
        new("VW_SETTLEMENT", "Settlement Sensor – lún thủy tĩnh (dây rung)", "VW", OneVw, VwStd, [Settlement]),
        new("VW_SETTLEMENT_REF", "Settlement Sensor – có cảm biến chuẩn ở điểm ổn định (dây rung)", "VW",
            [new("S", "Cảm biến đo lún", SignalKinds.VibratingWire), new("REF", "Cảm biến chuẩn (điểm ổn định / bình chứa)", SignalKinds.VibratingWire, SignalDef.AuxCal)],
            [EngineeringMethods.VwSettlementRef], [Settlement], SensorTypeDef.ExtrasOthers),
        new("VW_EARTH_PRESSURE", "Pressure Cell – áp lực đất (dây rung)", "VW", OneVw, VwStdKb, [Pressure()]),
        new("VW_LOAD_CELL", "Load Cell – lực (dây rung)", "VW", OneVw, VwStdKb, [Force]),
        LoadCell(3), LoadCell(4), LoadCell(6),
        new("VW_REBAR", "Rebar Stress Meter – lực cốt thép (dây rung)", "VW", OneVw,
            [EngineeringMethods.VwLinearKbReversed, EngineeringMethods.VwLinear, EngineeringMethods.VwLinearR0R1], [Force]),
        new("VW_TILTMETER_1", "Tiltmeter 1 trục (dây rung)", "VW", OneVw, VwStd, [Tilt]),
        new("VW_TILTMETER_2", "Tiltmeter 2 trục (dây rung)", "VW", VwAxes, VwStd, [Tilt]),
        new("VW_STRESSMETER", "Stressmeter – ứng suất (dây rung)", "VW", OneVw, VwStd, [Stress]),
        new("VW_TEMPERATURE", "Temperature – nhiệt độ (nhiệt điện trở kênh dây rung)", "VW", OneTh, [EngineeringMethods.TemperatureDirect], [Temperature]),
        new("VW_WEIR_V", "Weir Monitor – đập tràn chữ V (dây rung)", "VW", OneVw, [EngineeringMethods.VwWeirVNotch, EngineeringMethods.VwWeirV90Cone], [Flow]),
        new("VW_WEIR_RECT", "Weir Monitor – đập tràn chữ nhật (dây rung)", "VW", OneVw,
            [EngineeringMethods.VwWeirRectIso, EngineeringMethods.VwWeirRect, EngineeringMethods.VwWeirRehbock], [Flow]),
        new("VW_WEIR_CIPOLLETTI", "Weir Monitor – đập tràn hình thang Cipolletti (dây rung)", "VW", OneVw, [EngineeringMethods.VwWeirCipolletti], [Flow]),
        new("VW_FLUME_PARSHALL", "Weir Monitor – máng Parshall (dây rung)", "VW", OneVw, [EngineeringMethods.VwFlumeParshall], [Flow]),
        // ---- B. Analog 4–20 mA / 0–10 V
        new("MA_WATER_LEVEL", "Mực nước (4–20 mA)", "ANALOG", OneMa, [EngineeringMethods.Analog420], [WaterLevel]),
        new("MA_TILT_1AXIS", "Inclinometer 1 trục (4–20 mA)", "ANALOG", OneMa, [EngineeringMethods.Analog420], [Angle]),
        new("MA_TILT_2AXIS", "Inclinometer 2 trục (4–20 mA)", "ANALOG", MaAxes, [EngineeringMethods.Analog420], [Angle]),
        new("MA_PRESSURE", "Áp suất (4–20 mA)", "ANALOG", OneMa, [EngineeringMethods.Analog420], [Pressure()]),
        new("MA_FLOW", "Lưu lượng (4–20 mA)", "ANALOG", OneMa, [EngineeringMethods.Analog420], [Flow]),
        new("MA_WEIR_V", "Đập tràn chữ V – mực nước 4–20 mA → lưu lượng", "ANALOG", OneMa, [EngineeringMethods.MaWeirVNotch, EngineeringMethods.MaWeirV90Cone], [Flow]),
        new("MA_WEIR_RECT", "Đập tràn chữ nhật – mực nước 4–20 mA → lưu lượng", "ANALOG", OneMa,
            [EngineeringMethods.MaWeirRectIso, EngineeringMethods.MaWeirRect, EngineeringMethods.MaWeirRehbock], [Flow]),
        new("MA_WEIR_CIPOLLETTI", "Đập tràn Cipolletti – mực nước 4–20 mA → lưu lượng", "ANALOG", OneMa, [EngineeringMethods.MaWeirCipolletti], [Flow]),
        new("MA_FLUME_PARSHALL", "Máng Parshall – mực nước 4–20 mA → lưu lượng", "ANALOG", OneMa, [EngineeringMethods.MaFlumeParshall], [Flow]),
        new("MA_DISTANCE", "Khoảng cách (4–20 mA)", "ANALOG", OneMa, [EngineeringMethods.Analog420], [Distance]),
        new("MA_SENSOR", "Cảm biến 4–20 mA khác (tự chọn đại lượng)", "ANALOG", OneMa, [EngineeringMethods.Analog420], AnalogAny),
        new("V_SENSOR", "Cảm biến 0–10 V (tự chọn đại lượng)", "ANALOG", OneV, [EngineeringMethods.AnalogVoltage], AnalogAny),
    ];

    public static readonly IReadOnlyList<DataloggerTypeDef> DataloggerTypes =
    [
        new("SENECA_Z8AI_R02", "Seneca Z-8AI (8 kênh analog)", "Seneca", "Z-8AI", 8, ChannelKinds.Analog, true, null),
        new("GEOSITER_VWRTU_R03", "Geositer VW-RTU (dây rung)", "Geositer", "VW-RTU", 16, ChannelKinds.VibratingWire, true, null),
        new("HUASI_DCT20S_R02", "Huasi DCT20S (dây rung)", "Huasi", "DCT20S", 16, ChannelKinds.VibratingWire, true, null),
        new("ACE_ADL200A_R01", "ACE ADL-200A Smart Logger (16 kênh dây rung, qua gateway WECON)", "ACE Instrument", "ADL-200A", 16, ChannelKinds.VibratingWire, true, null),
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
