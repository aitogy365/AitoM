using AitoGSM.Domain.Alarms;
using AitoGSM.Domain.Engineering;

namespace AitoGSM.Domain.Setup;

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

    /// <summary>Theo loại datalogger: ACE ADL-200A đọc thêm điện áp ở cổng C/D của kênh dây rung (chủ dự án chọn "cách B" 26/11/2026).</summary>
    public static bool Fits(string signal, string channel, string? profileCode) =>
        Fits(signal, channel) || (signal == Voltage && channel == ChannelKinds.VibratingWire && profileCode == "ACE_ADL200A_R01");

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

/// <summary>
/// Đại lượng chọn được cho loại cảm biến (đầu ra kỹ thuật + đơn vị cho phép). OnlyMethods ≠ null: chỉ các công thức này tính được đại lượng.
/// HeadFields: đại lượng mực nước tính từ áp lực của phiếu → thêm ô PU_KPA (đơn vị áp lực theo phiếu) và H (cao độ đặt đầu đo), trừ các
/// công thức NativeMethods tự tính mực nước theo tài liệu hãng (GINTEC XTP: Pm/9,81 + H).
/// </summary>
public sealed record QuantityChoice(string Code, string LabelVi, string Output, string Dimension, IReadOnlyList<string> Units, IReadOnlyList<double[]> Ranges,
    IReadOnlyList<string>? OnlyMethods = null, IReadOnlyList<string>? NativeMethods = null, bool HeadFields = false);

/// <summary>Bộ hệ số điền sẵn theo dải đo của model (vd. Geokon 4400 Table 2: M, B, L).</summary>
public sealed record ModelPreset(string LabelVi, IReadOnlyDictionary<string, double> Coefficients);

/// <summary>
/// Model của hãng (QĐ 25/11/2026 "chốt theo ★"): loại cảm biến dùng được + công thức của hãng (giao diện lấy giao của Methods với công thức của loại),
/// đơn vị mặc định theo phiếu hãng, ghi chú, bộ hệ số theo dải đo.
/// </summary>
public sealed record BrandModel(string Code, string NameVi, IReadOnlyList<string> SensorTypes, IReadOnlyList<string> Methods, string DefaultUnit, string? NoteVi = null,
    IReadOnlyList<ModelPreset>? Presets = null);

/// <summary>Hãng cảm biến dây rung – chỉ các model có trong tài liệu chủ dự án gửi (rfcode/LT.rar, gintec.rar). Hãng khác → nhóm "Khác".</summary>
public sealed record SensorBrand(string Code, string NameVi, IReadOnlyList<BrandModel> Models);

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
        new($"VW_EXTENSOMETER_{n}", $"Extensometer {n} điểm (dây rung)", "VW", VwPoints(n),
            [.. VwStd, EngineeringMethods.GeokonLinear, EngineeringMethods.GeokonPoly, EngineeringMethods.GeokonJoint, EngineeringMethods.AcePolyHz],
            [Displacement([0, 50], [0, 100], [0, 150])]);
    /// <summary>ACE 1380: chuyển vị từng đoạn so với điểm 1 (điểm k đọc thêm điểm 1…k−1, dùng điểm 1).</summary>
    private static SensorTypeDef Mpbx(int n) =>
        new($"VW_MPBX_SECTION_{n}", $"Extensometer lỗ khoan {n} điểm – chuyển vị từng đoạn so với điểm 1 (ACE 1380)", "VW", VwPoints(n),
            [EngineeringMethods.AceMpbx], [Displacement([0, 50], [0, 100], [0, 150])], SensorTypeDef.ExtrasBelow);
    /// <summary>
    /// Mực nước từ piezometer (QĐ chủ dự án 26/11/2026 – Q1a): mọi hãng. H = P(kPa)·0,10197 + cao độ đặt đầu đo (BGK-4500SV §4.2); H trống = cột nước trên
    /// đầu đo (mực nước tương đối, HEL = 0). GINTEC XTP giữ công thức hãng Pm/9,81 + H.
    /// </summary>
    private static readonly QuantityChoice Head = new("HEAD", "Mực nước (= áp lực quy đổi ra cột nước + cao độ đặt đầu đo)", OutputKinds.WaterLevel, "length", ["m"],
        [[0, 50], [0, 100], [0, 500]], NativeMethods: [EngineeringMethods.GintecXtp], HeadFields: true);
    private static readonly string[] PzBrand = [EngineeringMethods.GeokonLinear, EngineeringMethods.GeokonPoly, EngineeringMethods.AceLinear, EngineeringMethods.AcePolyHz,
        EngineeringMethods.GeositerLinear, EngineeringMethods.GeositerPoly];
    private static readonly QuantityChoice[] AnalogAny =
        [Pressure(), WaterLevel, Displacement([0, 50], [0, 100], [0, 500]), Temperature, Force, Angle, Flow, Distance];

    public static readonly IReadOnlyList<SensorTypeDef> SensorTypes =
    [
        // ---- A. Dây rung (Geokon, Geositer, ACE Instrument, Cyber-Terra, Encardio…)
        new("VW_PIEZOMETER", "Piezometer – áp lực nước lỗ rỗng (dây rung)", "VW", OneVw, [.. VwStdKb, .. PzBrand, EngineeringMethods.GintecXtp], [Pressure(), Head]),
        new("VW_INCLINOMETER_1", "Inclinometer đặt cố định 1 trục (dây rung)", "VW", OneVw, [EngineeringMethods.VwTiltDeflection], [Deflection]),
        new("VW_INCLINOMETER_2", "Inclinometer đặt cố định 2 trục (dây rung)", "VW", VwAxes, [EngineeringMethods.VwTiltDeflection], [Deflection]),
        IpiString(3), IpiString(4), IpiString(5), IpiString(6), IpiString(8), IpiString(10),
        new("VW_STRAIN", "Strain Gauge – biến dạng (dây rung)", "VW", OneVw, [EngineeringMethods.ConcreteStrain, EngineeringMethods.VwLinear,
                EngineeringMethods.Geokon4200, EngineeringMethods.Geokon4911, EngineeringMethods.AcePolyHz, EngineeringMethods.AceLinear, EngineeringMethods.GintecStrain,
                EngineeringMethods.GeositerOgYb01], [Strain]),
        new("VW_CRACKMETER", "Displacement Transducer – khe biến dạng (dây rung)", "VW", OneVw, [EngineeringMethods.VwLinear, EngineeringMethods.Geokon4420,
                EngineeringMethods.VwPoly2, EngineeringMethods.VwLinearR0R1, EngineeringMethods.VwPeriod,
                EngineeringMethods.GeokonJoint, EngineeringMethods.GeokonLinear, EngineeringMethods.GeokonPoly, EngineeringMethods.AcePolyHz, EngineeringMethods.AceLinear,
                EngineeringMethods.GeositerLinear, EngineeringMethods.GintecLinear],
            [Displacement([0, 12.5], [0, 25], [0, 50], [0, 100])]),
        Ext(1), Ext(2), Ext(3), Ext(4), Ext(5), Ext(6),
        Mpbx(2), Mpbx(3), Mpbx(4), Mpbx(5), Mpbx(6),
        new("VW_SETTLEMENT", "Settlement Sensor – chuyển vị đứng, đo thủy tĩnh (dây rung)", "VW", OneVw, VwStd, [Settlement]),
        new("VW_SETTLEMENT_REF", "Settlement Sensor – có cảm biến chuẩn ở điểm ổn định (dây rung)", "VW",
            [new("S", "Cảm biến đo lún", SignalKinds.VibratingWire), new("REF", "Cảm biến chuẩn (điểm ổn định / bình chứa)", SignalKinds.VibratingWire, SignalDef.AuxCal)],
            [EngineeringMethods.VwSettlementRef, EngineeringMethods.AceSettlementRef, EngineeringMethods.AceSettlementRefAbc], [Settlement], SensorTypeDef.ExtrasOthers),
        new("VW_EARTH_PRESSURE", "Pressure Cell – áp lực nền đắp (dây rung)", "VW", OneVw, [.. VwStdKb, .. PzBrand, EngineeringMethods.GintecLinear], [Pressure()]),
        new("VW_LOAD_CELL", "Load Cell – lực (dây rung)", "VW", OneVw, VwStdKb, [Force]),
        LoadCell(3), LoadCell(4), LoadCell(6),
        new("VW_REBAR", "Rebar Stress Meter – ứng suất cốt thép (dây rung)", "VW", OneVw,
            [EngineeringMethods.VwLinearKbReversed, EngineeringMethods.VwLinear, EngineeringMethods.VwLinearR0R1,
                EngineeringMethods.Geokon4911, EngineeringMethods.GeositerLinear], [Force]),
        new("VW_TILTMETER_1", "Tiltmeter 1 trục (dây rung)", "VW", OneVw, [.. VwStd, EngineeringMethods.GeokonLinear, EngineeringMethods.GeokonPoly], [Tilt]),
        new("VW_TILTMETER_2", "Tiltmeter 2 trục (dây rung)", "VW", VwAxes, [.. VwStd, EngineeringMethods.GeokonLinear, EngineeringMethods.GeokonPoly], [Tilt]),
        new("VW_STRESSMETER", "Stressmeter – ứng suất (dây rung)", "VW", OneVw, [.. VwStd, EngineeringMethods.GintecLinear, EngineeringMethods.GintecStrain], [Stress]),
        new("VW_TEMPERATURE", "Temperature – nhiệt độ (nhiệt điện trở kênh dây rung)", "VW", OneTh, [EngineeringMethods.TemperatureDirect], [Temperature]),
        new("VW_TEMPERATURE_VW", "Nhiệt kế dây rung – nhiệt độ từ tần số dây (Geokon 4700, ACE 1010)", "VW", OneVw,
            [EngineeringMethods.Geokon4700, EngineeringMethods.Ace1010, EngineeringMethods.Ace1010Abc], [Temperature]),
        new("VW_WEIR_V", "Weir Monitor – đập tràn chữ V (dây rung)", "VW", OneVw,
            [EngineeringMethods.VwWeirVNotch, EngineeringMethods.VwWeirV90Cone, EngineeringMethods.GintecXtlV90], [Flow]),
        new("VW_WEIR_RECT", "Weir Monitor – đập tràn chữ nhật (dây rung)", "VW", OneVw,
            [EngineeringMethods.VwWeirRectIso, EngineeringMethods.VwWeirRect, EngineeringMethods.VwWeirRehbock, EngineeringMethods.GintecXtlRect], [Flow]),
        new("VW_WEIR_CIPOLLETTI", "Weir Monitor – đập tràn hình thang Cipolletti (dây rung)", "VW", OneVw,
            [EngineeringMethods.VwWeirCipolletti, EngineeringMethods.GintecXtlTrap], [Flow]),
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
        new("V_SENSOR", "Cảm biến 0–10 V (tự chọn đại lượng)", "ANALOG", OneV, [EngineeringMethods.AnalogVoltage, EngineeringMethods.AnalogMvOffset], AnalogAny),
    ];

    private static Dictionary<string, double> P(double m, double b, double l) => new() { ["M"] = m, ["B"] = b, ["L"] = l };
    private static string[] Types(string prefix, params int[] n) => [.. n.Select(i => $"{prefix}{i}")];
    private const string Gk = EngineeringMethods.GeokonLinear, GkPoly = EngineeringMethods.GeokonPoly;

    /// <summary>
    /// Hãng → Model (QĐ chủ dự án 25/11/2026 "chốt theo ★", C1a/C5a): chỉ model có trong tài liệu đã gửi. Giao diện: Hãng → Model → Công thức của hãng
    /// (giao của Methods với công thức của loại cảm biến). "Khác" = mọi loại cảm biến với công thức chung (không tiền tố hãng).
    /// </summary>
    public static readonly IReadOnlyList<SensorBrand> Brands =
    [
        new("GEOKON", "Geokon", [
            new("4500", "4500 – Piezometer", ["VW_PIEZOMETER"], [Gk, GkPoly], "kPa"),
            new("4800", "4800 – Earth Pressure Cell", ["VW_EARTH_PRESSURE"], [Gk, GkPoly], "kPa"),
            new("4200", "4200 – Strain Gauge", ["VW_STRAIN"], [EngineeringMethods.Geokon4200], "µε",
                "B = batch factor, G = gauge factor trên phiếu; C1 = 12,2 µε/°C (4200-ER: 10,6); C2 = giãn nở bê tông (~10) – để trống C2 = biến dạng thực (Eq.9)."),
            new("4911", "4911 – Rebar Strainmeter (sister bar)", ["VW_STRAIN", "VW_REBAR"], [EngineeringMethods.Geokon4911], "µε",
                "Biến dạng: ε = (R1 − R0)·C + (T1 − T0)·K. Lực (loại Rebar): thêm E (GPa) và A (mm²)."),
            new("4400", "4400 – Embedment Jointmeter", ["VW_CRACKMETER"], [EngineeringMethods.GeokonJoint, Gk], "mm",
                "Chọn dải đo để điền M, B, L theo Table 2 (sổ tay 4400).",
                [new("12 mm", P(0.000375, 1.08, 267)), new("25 mm", P(0.000369, 0.572, 259)), new("50 mm", P(0.000376, 0.328, 162)), new("100 mm", P(0.000398, 0.0864, 162))]),
            new("4430", "4430 – Deformation Meter / Soil Extensometer", ["VW_CRACKMETER", .. Types("VW_EXTENSOMETER_", 1)], [EngineeringMethods.GeokonJoint, Gk, GkPoly], "mm",
                "Chọn dải đo để điền M, B, L theo Table 2 (sổ tay 4430); nhập GL = chiều dài đo (mm) → LC = 17,3·10⁻⁶·(GL − L)·ΔT.",
                [new("3 mm", P(0.000520, 3.567, 184)), new("12 mm", P(0.000375, 1.08, 186.5)), new("25 mm", P(0.000369, 0.572, 205.8)), new("50 mm", P(0.000376, 0.328, 272.4)),
                 new("100 mm", P(0.000398, 0.0864, 408.8)), new("150 mm", P(0.000384, -0.3482, 473.8)), new("200 mm", P(0.000396, -0.1128, 672)),
                 new("300 mm", P(0.000424, -0.6778, 939))]),
            new("4450", "4450 / 1100 – Displacement Transducer, Borehole Extensometer", ["VW_CRACKMETER", .. Types("VW_EXTENSOMETER_", 1, 2, 3, 4, 5, 6)], [Gk, GkPoly], "mm",
                "Sổ tay 1100 không có công thức – dùng công thức của đầu đo 4450 (K3a, cần đối chiếu sổ tay 4450)."),
            new("4700", "4700 – Temperature Gauge (dây rung)", ["VW_TEMPERATURE_VW"], [EngineeringMethods.Geokon4700], "°C",
                "R0 = số đọc tại 0 °C trên phiếu (không lấy zero hiện trường)."),
            new("4900", "4900 – Load Cell (3/4/6 dây)", Types("VW_LOAD_CELL_", 3, 4, 6), [EngineeringMethods.VwLoadCellAvg, EngineeringMethods.VwLoadCellAvgPoly], "kN"),
            new("4650", "4650 / 4660 – Settlement (có cảm biến chuẩn)", ["VW_SETTLEMENT_REF"], [EngineeringMethods.VwSettlementRef], "mm"),
            new("6300", "6300 – In-Place Inclinometer", ["VW_INCLINOMETER_1", "VW_INCLINOMETER_2", .. Types("VW_IPI_STRING_", 3, 4, 5, 6, 8, 10)],
                [EngineeringMethods.VwTiltDeflection, EngineeringMethods.VwIpiCumulative], "mm"),
            new("6350", "6350 – Tiltmeter", ["VW_TILTMETER_1", "VW_TILTMETER_2"], [Gk, GkPoly], "°"),
        ]),
        new("ACE", "ACE Instrument", [
            new("1510", "1510 / 1560 – VW Piezometer (vented)", ["VW_PIEZOMETER"], [EngineeringMethods.AcePolyHz, EngineeringMethods.AceLinear], "kg/cm²",
                "Đúng phiếu ACE. Đa thức (ABC Factor – Hz): nhập A, B, C, Tct như phiếu. Tuyến tính (Gage Factor – 10³Hz²): nhập Gage Factor, Zero Reading. "
                + "Ti = nhiệt độ ban đầu (đo lúc lấy số đọc ban đầu)."),
            new("1910", "1910 – VW Earth Pressure Cell", ["VW_EARTH_PRESSURE"], [EngineeringMethods.AcePolyHz, EngineeringMethods.AceLinear], "kg/cm²",
                "Đúng phiếu ACE: A, B, C (Hz) hoặc Gage Factor + Zero Reading (10³Hz²); Tct như phiếu; Ti = nhiệt độ ban đầu."),
            new("1810", "1810 – VW Settlement Gage (có cảm biến chuẩn)", ["VW_SETTLEMENT_REF"], [EngineeringMethods.AceSettlementRefAbc, EngineeringMethods.AceSettlementRef], "mm",
                "Phiếu cho áp lực (kg/cm²): A, B, C (Hz) hoặc Gage Factor + Zero Reading; lún = (P đo − P chuẩn)·10 000/SG mm."),
            new("1240", "1240 – VW Embedment Strain Gage", ["VW_STRAIN"], [EngineeringMethods.AcePolyHz], "µε",
                "Phiếu: Microstrain = A × Hz² + B × Hz + C – nhập A, B, C như phiếu; phiếu không có hệ số nhiệt (Tct để trống)."),
            new("1265", "1265 – VW Rebar Stressmeter (µε)", ["VW_STRAIN"], [EngineeringMethods.AcePolyHz], "µε",
                "Phiếu: Microstrain = A × Hz² + B × Hz + C – nhập A, B, C như phiếu; phiếu không có hệ số nhiệt (Tct để trống)."),
            new("1010", "1010 – VW Temperature Gage", ["VW_TEMPERATURE_VW"], [EngineeringMethods.Ace1010Abc, EngineeringMethods.Ace1010], "°C",
                "Phiếu có hai cách: A, B, C (Hz) hoặc G·F + Z·R (10³Hz²) – lấy đúng theo phiếu, không lấy số đọc hiện trường."),
            new("1310", "1310 / 1320 – VW Jointmeter", ["VW_CRACKMETER"], [EngineeringMethods.AcePolyHz, EngineeringMethods.AceLinear], "mm",
                "Sổ tay §5: Real displacement (mm) = A × F² + B × F + C − Tct × (Tc − Ti) – nhập A, B, C, Tct như phiếu; Ti = nhiệt độ ban đầu."),
            new("1380", "1380 – VW Borehole Rod Extensometer (MPBX)", [.. Types("VW_MPBX_SECTION_", 2, 3, 4, 5, 6), .. Types("VW_EXTENSOMETER_", 1, 2, 3, 4, 5, 6)],
                [EngineeringMethods.AceMpbx, EngineeringMethods.AcePolyHz], "mm",
                "Sổ tay §5: D = A × F² + B × F + C − Tct × (Tc − Ti) mỗi điểm; loại \"chuyển vị từng đoạn\": đoạn n = điểm n − điểm 1; loại Extensometer: chuyển vị từng điểm."),
        ]),
        new("GEOSITER", "Geositer (Geositter)", [
            new("GS-P01", "GS-P01 / OG-SY01 – VW Piezometer", ["VW_PIEZOMETER"], [EngineeringMethods.GeositerLinear, EngineeringMethods.GeositerPoly], "kPa"),
            new("GS-PC01", "GS-PC01 – Earth Pressure Cell", ["VW_EARTH_PRESSURE"], [EngineeringMethods.GeositerLinear], "MPa"),
            new("GS-RSM01", "GS-RSM01 – Rebar Strain Meter", ["VW_REBAR"], [EngineeringMethods.GeositerLinear, EngineeringMethods.VwLinearKbReversed], "kN",
                "Chiều do người dùng tự chốt theo phiếu hiệu chuẩn (chủ dự án 30/11/2026): thuận F = G·(R1 − R0) + K·(T1 − T0) (tài liệu GS-RSM01 §4.1) "
                + "hoặc ngược N = K·(F0 − Fi) + b·(Ti − T0). Bảng Check báo \"ngược dấu\" nếu chọn sai chiều."),
            new("CRACK", "Vibrating Wire Crack Meter", ["VW_CRACKMETER"], [EngineeringMethods.GeositerLinear], "mm"),
            new("OG-YB01", "OG-YB01 – Surface Strain Gauge (Ougan)", ["VW_STRAIN"], [EngineeringMethods.GeositerOgYb01], "µε",
                "Theo tài liệu OG-YB01: µε = G·C·(R1 − R0). Gắn trên bê tông: nhập Y2 = giãn nở bê tông (Y1 trống = 12,2) → cộng (Y1 − Y2)·(T1 − T0). Gắn trên thép: để trống Y2."),
            new("HK-1000", "HK-1000 – Thermometer (thermistor 3 kΩ)", ["VW_TEMPERATURE"], [EngineeringMethods.TemperatureDirect], "°C"),
        ]),
        new("GINTEC", "GINTEC", [
            new("XTP", "XTP – VW Piezometer", ["VW_PIEZOMETER"], [EngineeringMethods.GintecXtp], "kPa",
                "Chiều NGƯỢC: Pm = k·(F0 − F) + b·(T − T0). Đại lượng \"Mực nước\": Hm = Pm/9,81 + H (nhập H)."),
            new("XTE", "XTE – Soil Pressure Gauge", ["VW_EARTH_PRESSURE"], [EngineeringMethods.GintecLinear], "kPa"),
            new("XTR", "XTR – Steel Bar Gauge (ứng suất)", ["VW_STRESSMETER"], [EngineeringMethods.GintecLinear], "MPa",
                "Tài liệu: đã tự bù nhiệt – b không bắt buộc."),
            new("XTD", "XTD – Joint / Seam Gauge (gắn mặt, chôn)", ["VW_CRACKMETER"], [EngineeringMethods.GintecLinear], "mm",
                "Tài liệu: đã tự bù nhiệt – b không bắt buộc."),
            new("XTS", "XTS / XTS-10F – Strain Gauge", ["VW_STRAIN", "VW_STRESSMETER"], [EngineeringMethods.GintecStrain], "µε",
                "ε = k·ΔF + (b − α)·ΔT; α trống = 10·10⁻⁶/°C (bê tông). Ứng suất (loại Stressmeter): nhập E (GPa)."),
            new("XTS-W", "XTS-W – No-Stress Gauge", ["VW_STRAIN"], [EngineeringMethods.GintecStrain], "µε"),
            new("XTL", "XTL – Weir Meter", ["VW_WEIR_V", "VW_WEIR_RECT", "VW_WEIR_CIPOLLETTI"],
                [EngineeringMethods.GintecXtlV90, EngineeringMethods.GintecXtlRect, EngineeringMethods.GintecXtlTrap], "L/s",
                "h = H0 + K·(F − F0); H0 = cột nước trên đỉnh tràn lúc lấy F0."),
            new("RT-1", "RT-1 – Resistance Thermometer", ["VW_TEMPERATURE"], [EngineeringMethods.TemperatureDirect], "°C"),
        ]),
    ];

    /// <summary>Công thức của model dùng được trên loại cảm biến (giao, giữ thứ tự của model).</summary>
    public static IReadOnlyList<string> ModelMethods(BrandModel m, SensorTypeDef t) => [.. m.Methods.Where(t.Methods.Contains)];

    public static readonly IReadOnlyList<DataloggerTypeDef> DataloggerTypes =
    [
        new("SENECA_Z8AI_R02", "Seneca Z-8AI (8 kênh analog)", "Seneca", "Z-8AI", 8, ChannelKinds.Analog, true, null),
        new("GEOSITER_VWRTU_R03", "Geositer VW-RTU (dây rung)", "Geositer", "VW-RTU", 16, ChannelKinds.VibratingWire, true, null),
        new("HUASI_DCT20S_R02", "Huasi DCT20S (dây rung)", "Huasi", "DCT20S", 16, ChannelKinds.VibratingWire, true, null),
        new("ACE_ADL200A_R01", "ACE ADL-200A Smart Logger (16 kênh dây rung; qua USR-M100 4G – máy chủ hỏi theo chu kỳ – hoặc máy thu thập RS-485)", "ACE Instrument", "ADL-200A", 16, ChannelKinds.VibratingWire, true, null),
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

    /// <summary>Ô thêm của đại lượng mực nước (Q1a): đơn vị áp lực theo phiếu (bắt buộc – số kPa của 1 đơn vị) và cao độ đặt đầu đo (trống = tương đối).</summary>
    public static readonly IReadOnlyList<(string Name, bool Required, string Unit)> HeadFieldList =
        [(EngineeringMethods.HeadPressureUnitCoef, true, "kPa"), (EngineeringMethods.HeadElevationCoef, false, "m")];

    /// <summary>Ô hệ số thêm theo đại lượng (mực nước từ áp lực phiếu), rỗng khi công thức tự tính đại lượng theo tài liệu hãng.</summary>
    public static IReadOnlyList<(string Name, bool Required, string Unit)> QuantityFields(QuantityChoice? q, string method) =>
        q is { HeadFields: true } && !(q.NativeMethods ?? []).Contains(method) ? HeadFieldList : [];

    /// <summary>Hệ số đầy đủ gửi vào lõi tính: hệ số nhập + hệ số suy từ dải đo (analog). Điện áp mặc định 0–10 V nếu không nhập.</summary>
    public static Dictionary<string, double> FullCoefficients(string method, IReadOnlyDictionary<string, double> entered, double? rangeMin, double? rangeMax)
    {
        var c = new Dictionary<string, double>(entered);
        var exec = EngineeringMethods.Resolve(method);
        // Analog: dải đo là hệ số quy đổi – chưa nhập dải đo thì chưa tính (QĐ 26/11/2026: bổ sung sau)
        if (exec is EngineeringMethods.Analog420 or EngineeringMethods.AnalogVoltage && rangeMin is { } lo && rangeMax is { } hi) { c["X_LOW"] = lo; c["X_HIGH"] = hi; }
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
