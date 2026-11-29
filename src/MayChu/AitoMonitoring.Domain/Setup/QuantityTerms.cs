namespace AitoMonitoring.Domain.Setup;

/// <summary>Một thuật ngữ đại lượng đã duyệt: mã bất biến, tên tiếng Việt và tiếng Anh ĐÚNG như bảng của chủ dự án.</summary>
public sealed record QuantityTerm(string Code, string Vi, string En);

/// <summary>
/// Bộ thuật ngữ đại lượng chính – chủ dự án duyệt 29/11/2026 (C:\Users\AITOGY\Desktop\653\tn.xlsx, 27 cặp). Viết đúng chữ hoa/thường như bảng,
/// kể cả tiếng Anh (Title Case). Khai cảm biến chọn một thuật ngữ; menu Dữ liệu nhóm + thống kê theo đúng tên này.
/// </summary>
public static class QuantityTerms
{
    public static readonly IReadOnlyList<QuantityTerm> All =
    [
        new("DISPLACEMENT", "Chuyển vị ngang", "Displacement"),
        new("SETTLEMENT", "Chuyển vị đứng", "Settlement"),
        new("TILT", "Nghiêng", "Tilt"),
        new("JOINT_DISPLACEMENT", "Khe biến dạng", "Joint Displacement"),
        new("PORE_WATER_PRESSURE", "Áp lực nước lỗ rỗng", "Pore Water Pressure"),
        new("UPLIFT_PRESSURE", "Áp lực đẩy nổi", "Uplift Pressure"),
        new("PHREATIC_LINE", "Đường bão hòa", "Phreatic Line"),
        new("GROUNDWATER_LEVEL", "Mực nước ngầm", "Groundwater Level"),
        new("RESERVOIR_WATER_LEVEL", "Mực nước hồ", "Reservoir Water Level"),
        new("ABUTMENT_SEEPAGE_FLOW", "Lưu lượng thấm qua vai đập", "Abutment Seepage Flow"),
        new("FOUNDATION_SEEPAGE_FLOW", "Lưu lượng thấm qua nền đập", "Foundation Seepage Flow"),
        new("CONCRETE_STRESS", "Ứng suất bê tông", "Concrete Stress"),
        new("REINFORCEMENT_STRESS", "Ứng suất cốt thép", "Reinforcement Stress"),
        new("CONCRETE_TEMPERATURE", "Nhiệt độ bê tông", "Concrete Temperature"),
        new("ROCK_FOUNDATION_DISPLACEMENT", "Chuyển vị nền đá", "Rock Foundation Displacement"),
        new("HYDRODYNAMIC_PRESSURE", "Áp lực mạch động", "Hydrodynamic Pressure"),
        new("EARTH_PRESSURE", "Áp lực nền đắp", "Earth Pressure"),
        new("TAILWATER_LEVEL", "Mực nước hạ lưu", "Tailwater Level"),
        new("RAINFALL", "Lượng mưa", "Rainfall"),
        new("RESERVOIR_STORAGE", "Dung tích hồ chứa", "Reservoir Storage"),
        new("RESERVOIR_INFLOW", "Lưu lượng đến hồ", "Reservoir Inflow"),
        new("SPILLWAY_DISCHARGE", "Lưu lượng xả qua tràn", "Spillway Discharge"),
        new("RESERVOIR_OUTFLOW", "Lưu lượng ra khỏi hồ", "Reservoir Outflow"),
        new("ENVIRONMENTAL_FLOW", "Dòng chảy môi trường", "Environmental Flow"),
        new("DISTANCE", "Khoảng cách", "Distance"),
        new("PRESSURE", "Áp lực", "Pressure"),
        new("FLOW_RATE", "Lưu lượng", "Flow Rate"),
    ];

    public static QuantityTerm? Find(string? code) => code is null ? null : All.FirstOrDefault(t => t.Code == code);

    /// <summary>Thuật ngữ gợi ý theo loại cảm biến (đứng đầu danh sách chọn). Thứ tự = mức phổ biến.</summary>
    public static IReadOnlyList<string> Suggest(string? sensorType)
    {
        var t = sensorType ?? "";
        if (t is "VW_PIEZOMETER" or "PIEZOMETER") return ["PORE_WATER_PRESSURE", "UPLIFT_PRESSURE", "GROUNDWATER_LEVEL", "PHREATIC_LINE", "RESERVOIR_WATER_LEVEL", "TAILWATER_LEVEL"];
        if (t == "VW_EARTH_PRESSURE") return ["EARTH_PRESSURE", "PRESSURE"];
        if (t is "MA_PRESSURE") return ["PRESSURE", "PORE_WATER_PRESSURE", "HYDRODYNAMIC_PRESSURE", "UPLIFT_PRESSURE"];
        if (t is "MA_WATER_LEVEL") return ["RESERVOIR_WATER_LEVEL", "GROUNDWATER_LEVEL", "TAILWATER_LEVEL", "PHREATIC_LINE"];
        if (t is "VW_STRAIN" or "VW_STRESSMETER") return ["CONCRETE_STRESS", "REINFORCEMENT_STRESS"];
        if (t == "VW_REBAR") return ["REINFORCEMENT_STRESS"];
        if (t == "VW_CRACKMETER") return ["JOINT_DISPLACEMENT"];
        if (t.StartsWith("VW_SETTLEMENT", StringComparison.Ordinal)) return ["SETTLEMENT"];
        if (t.StartsWith("VW_TILTMETER", StringComparison.Ordinal) || t.StartsWith("MA_TILT", StringComparison.Ordinal)) return ["TILT"];
        if (t.StartsWith("VW_INCLINOMETER", StringComparison.Ordinal) || t.StartsWith("VW_IPI", StringComparison.Ordinal)) return ["DISPLACEMENT"];
        if (t.StartsWith("VW_EXTENSOMETER", StringComparison.Ordinal) || t.StartsWith("VW_MPBX", StringComparison.Ordinal))
            return ["ROCK_FOUNDATION_DISPLACEMENT", "DISPLACEMENT", "SETTLEMENT"];
        if (t.StartsWith("VW_TEMPERATURE", StringComparison.Ordinal)) return ["CONCRETE_TEMPERATURE"];
        if (t.Contains("WEIR", StringComparison.Ordinal) || t.Contains("FLUME", StringComparison.Ordinal) || t == "MA_FLOW")
            return ["FLOW_RATE", "ABUTMENT_SEEPAGE_FLOW", "FOUNDATION_SEEPAGE_FLOW", "SPILLWAY_DISCHARGE", "RESERVOIR_INFLOW", "RESERVOIR_OUTFLOW", "ENVIRONMENTAL_FLOW"];
        if (t == "MA_DISTANCE") return ["DISTANCE"];
        return [];
    }

    /// <summary>
    /// Thuật ngữ TỰ GÁN cho cảm biến chưa chọn (cảm biến cũ): chỉ khi loại cảm biến xác định MỘT thuật ngữ duy nhất. Loại mơ hồ (vd. mực nước 4–20 mA: hồ / ngầm / hạ lưu;
    /// strain gauge: ứng suất bê tông hay cốt thép; nhiệt kế; đập tràn) → null – không đoán, nhắc người khai chọn.
    /// </summary>
    public static string? DefaultFor(string? sensorType) => sensorType switch
    {
        "VW_PIEZOMETER" or "PIEZOMETER" => "PORE_WATER_PRESSURE",
        "VW_EARTH_PRESSURE" => "EARTH_PRESSURE",
        "VW_REBAR" => "REINFORCEMENT_STRESS",
        "VW_CRACKMETER" => "JOINT_DISPLACEMENT",
        "MA_DISTANCE" => "DISTANCE",
        "MA_PRESSURE" => "PRESSURE",
        "MA_FLOW" => "FLOW_RATE",
        { } t when t.StartsWith("VW_SETTLEMENT", StringComparison.Ordinal) => "SETTLEMENT",
        { } t when t.StartsWith("VW_TILTMETER", StringComparison.Ordinal) || t.StartsWith("MA_TILT", StringComparison.Ordinal) => "TILT",
        { } t when t.StartsWith("VW_INCLINOMETER", StringComparison.Ordinal) || t.StartsWith("VW_IPI", StringComparison.Ordinal) => "DISPLACEMENT",
        _ => null,
    };

    /// <summary>Thuật ngữ hiệu lực của một điểm đo: đã chọn → dùng; chưa chọn → tự gán theo loại (nếu xác định được).</summary>
    public static string? Effective(string? chosen, string? sensorType) => Find(chosen)?.Code ?? DefaultFor(sensorType);
}
