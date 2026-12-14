using System.Text.Json;
using System.Text.Json.Serialization;

namespace AitoMonitoring.Infrastructure.DamSafe;

/// <summary>Vai trò của một phép đo trong phân hệ an toàn đập (gán theo từng đập – Q9).</summary>
public static class DamRoles
{
    public const string ReservoirUp = "RESERVOIR_UP", ReservoirDown = "RESERVOIR_DOWN", AirTemp = "AIR_TEMP", WaterTemp = "WATER_TEMP", Barometric = "BAROMETRIC",
        Displacement = "DISPLACEMENT", Piezometer = "PIEZOMETER", DrainPiezometer = "DRAIN_PIEZOMETER", Flow = "SEEPAGE_FLOW", Strain = "STRAIN", NoStress = "NO_STRESS",
        Rebar = "REBAR", Joint = "JOINT", ConcreteTemp = "CONCRETE_TEMP";
    public static readonly string[] All = [ReservoirUp, ReservoirDown, AirTemp, WaterTemp, Barometric, Displacement, Piezometer, DrainPiezometer, Flow, Strain, NoStress, Rebar, Joint, ConcreteTemp];
    /// <summary>Đơn vị tính toán của vai trò.</summary>
    public static string Unit(string role) => role switch
    {
        ReservoirUp or ReservoirDown => "m",
        AirTemp or WaterTemp or ConcreteTemp => "°C",
        Barometric or Piezometer or DrainPiezometer => "kPa",
        Displacement or Joint => "mm",
        Flow => "L/s",
        Strain or NoStress or Rebar => "µε",
        _ => "",
    };
}

/// <summary>Gán một phép đo có sẵn vào vai trò an toàn đập + thông tin hình học / thủy lực cần cho tính toán.</summary>
public sealed record InstrumentBinding(
    Guid MeasurementId, string Role,
    string? Section = null,           // mã mặt cắt
    string? Zone = null,              // vùng thủy lực (gradient chỉ trong cùng vùng) / vùng vật liệu
    double? TipElevation = null,      // cao độ đầu đo (m) – bắt buộc để tính cột nước tổng
    bool AbsolutePressure = false,    // cảm biến áp suất tuyệt đối → cần BAROMETRIC
    double? X = null, double? Y = null, // vị trí trong mặt cắt (m; x từ gót thượng lưu, y từ đáy) – đẩy nổi, trường nhiệt
    string? Component = null,         // chuyển vị: X (thượng–hạ lưu) / Y / Z
    Guid? PairedMeasurementId = null, // strain ↔ no-stress / joint ↔ nhiệt độ
    string? IndependenceKey = null,   // nguồn lỗi chung (datalogger / cáp) – mặc định = datalogger đang nối
    string? Label = null);

public sealed record SectionLoadCase(string Code, string Name, string Kind, // USUAL | UNUSUAL | EXTREME | SCENARIO
    double? HeadUp, double? HeadDown, bool UseCurrentLevels, double? DrainEfficiencyOverride, double Kh, double SiltHeight,
    double? RequiredSlidingFs, string? Source);

public sealed record DamSection(
    string Code, string Name,
    List<double[]> Polygon,           // [[x, y], …] ngược chiều kim đồng hồ, đáy y = 0 từ gót (x = 0) tới mũi (x = B)
    double BaseElevation,             // cao độ đáy mặt cắt (m) – quy đổi mực nước thành độ sâu
    double ConcreteUnitWeight,        // kN/m³
    double? CohesionKpa, double? FrictionDeg, string? StrengthSource,
    double? DrainX, double? DrainEfficiency,
    double SiltEquivalentFluid,
    List<SectionLoadCase> LoadCases,
    // FEM mặt cắt (Q10)
    double? Conductivity, double? HeatCapacity, double? EGpa, double? Poisson, double? AlphaPerC,
    double? WaterHtc, double? AirHtc, double? FoundationTemp, double MeshSize = 2.0);

public sealed record ArchConfig(double ExtradosRadius, double HalfAngleDeg, double Height, double ThicknessBase, double ThicknessCrest,
    double EGpa, double Poisson, double UnitWeight, double AlphaPerC, double BaseElevation, List<AbutmentWedge> Wedges);

public sealed record AbutmentWedge(string Name, double[] N1, double[] N2, double A1, double A2, double C1, double Phi1, double C2, double Phi2, double WeightKn,
    string Side, double? RequiredFs, string? Source);

public sealed record MaterialZone(string Zone, double EGpa, double Poisson, double AlphaPerC, double? CreepCoefficient, double? YieldMpa, double? SteelEGpa, string? Source);

/// <summary>Hướng dẫn ứng phó ĐÃ DUYỆT theo cơ chế (câu chữ vận hành theo mẫu, không do AI sinh – R07.5 §5).</summary>
public sealed record ResponseRule(string Mechanism, string ActionVi, string Responsible, int DueMinutes);

public sealed record DamSafeConfig
{
    public string DamType { get; init; } = "DAM_GRAVITY";
    public double? CrestElevation { get; init; }
    public double? NormalWaterLevel { get; init; }
    public List<InstrumentBinding> Instruments { get; init; } = [];
    public List<DamSection> Sections { get; init; } = [];
    public ArchConfig? Arch { get; init; }
    public List<MaterialZone> Materials { get; init; } = [];
    public List<ResponseRule> Responses { get; init; } = [];
    /// <summary>Số đo cũ hơn số giờ này → mất dữ liệu (không bao giờ hiển thị bình thường).</summary>
    public double StaleHours { get; init; } = 6;
    /// <summary>Chu kỳ chạy phân tích nền (giờ).</summary>
    public double AnalysisEveryHours { get; init; } = 6;
    /// <summary>Hạn tiếp nhận mặc định (phút) trước khi chuyển cấp thông báo.</summary>
    public int DefaultDueMinutes { get; init; } = 60;
    public string? DefaultResponsible { get; init; }
    public List<string> StandardReferences { get; init; } = [];

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        IncludeFields = true, // (x, y) tuple → {item1, item2}
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };
}
