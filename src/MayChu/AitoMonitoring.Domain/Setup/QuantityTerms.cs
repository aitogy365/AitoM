namespace AitoMonitoring.Domain.Setup;

/// <summary>Một thuật ngữ đại lượng đã duyệt: mã bất biến, tên tiếng Việt và tiếng Anh ĐÚNG như bảng của chủ dự án.</summary>
public sealed record QuantityTerm(string Code, string Vi, string En);

/// <summary>
/// Danh mục «Dữ liệu đo» (đại lượng đo) THỐNG NHẤT TOÀN AitoMonitoring – chủ dự án chốt lại 04/12/2026 theo tệp C:\Users\AITOGY\Desktop\test\tn.docx
/// (04/12/2026 15:37 bổ sung thành 28 cặp: đổi tên mục 18, thêm 21–28; thay bảng 27 cặp tn.xlsx 29/11/2026). Viết đúng chữ hoa/thường như bảng, kể cả tiếng Anh. Khai cảm biến chọn một thuật ngữ;
/// menu Dữ liệu nhóm + thống kê theo đúng tên này.
/// </summary>
/// <remarks>
/// Mã đã lưu trong CSDL được GIỮ khi khái niệm tương ứng (chỉ đổi tên hiển thị): JOINT_DISPLACEMENT = «Chuyển vị khe nhiệt», SETTLEMENT = «Lún sâu»,
/// TILT = «Đo góc nghiêng», EARTH_PRESSURE = «Áp lực đất»… Mã của bảng cũ đã bỏ được quy về thuật ngữ mới qua <see cref="Legacy"/> – không cần sửa dữ liệu.
/// </remarks>
public static class QuantityTerms
{
    public static readonly IReadOnlyList<QuantityTerm> All =
    [
        new("RESERVOIR_WATER_LEVEL", "Mực nước hồ", "Reservoir Water Level"),
        new("TAILWATER_LEVEL", "Mực nước hạ lưu", "Tailwater Level"),
        new("GROUNDWATER_LEVEL", "Mực nước ngầm", "Groundwater Level"),
        new("PHREATIC_LINE", "Đường bão hòa", "Phreatic Line"),
        new("ABUTMENT_SEEPAGE", "Áp lực thấm qua vai đập", "Seepage in Abutments"),
        new("FOUNDATION_SEEPAGE", "Áp lực thấm qua nền đập", "Seepage in Foundation"),
        new("PORE_WATER_PRESSURE", "Áp lực nước lỗ rỗng", "Pore Water Pressure"),
        new("UPLIFT_PRESSURE", "Áp lực đẩy nổi", "Uplift Pressure"),
        new("WATER_FLOW", "Lưu lượng nước", "Water Flow"),
        new("JOINT_DISPLACEMENT", "Chuyển vị khe nhiệt", "Joint Movement"),
        new("DAM_DISPLACEMENT", "Chuyển vị nền đập", "Dam Displacement"),
        new("CONCRETE_STRESS", "Ứng suất bê tông", "Concrete Stress"),
        new("REINFORCEMENT_STRESS", "Ứng suất cốt thép", "Reinforcing Steel Stress"),
        new("HYDRODYNAMIC_PRESSURE", "Áp lực mạch động", "Pressure Fluctuations"),
        new("EARTH_PRESSURE", "Áp lực đất", "Earth Pressure"),
        new("SETTLEMENT", "Lún sâu", "Subsurface Settlement"),
        new("CONCRETE_TEMPERATURE", "Nhiệt độ bê tông", "Concrete Temperature"),
        new("INCLINOMETER", "Thiết bị đo nghiêng đa trục", "Inclinometer"),
        new("TILT", "Đo góc nghiêng", "Tilt Measurement"),
        new("ROCK_DEFORMATION", "Biến dạng nền đá", "Rock Deformation"),
        new("RAINFALL", "Lượng mưa", "Rain fall"),
        new("DISTANCE", "Khoảng cách", "Distance"),
        new("PRESSURE", "Áp suất", "Pressure"),
        new("ANALOG_FLOW", "Lưu lượng (Analog)", "Flow"),
        new("ANALOG_TILT", "Đo góc nghiêng (Analog)", "Tilt Meter"),
        new("ANALOG_INCLINOMETER", "Inclinometer (Analog)", "Inclinometer"),
        new("GNSS", "GNSS", "GNSS"),
        new("TOTAL_STATION", "Total Station", "Total Station"),
    ];

    /// <summary>Mã của bảng cũ (tn.xlsx 29/11/2026) đã bỏ → thuật ngữ mới tương ứng. Không có tương ứng (dung tích hồ) → bỏ chọn.</summary>
    public static readonly IReadOnlyDictionary<string, string?> Legacy = new Dictionary<string, string?>
    {
        ["DISPLACEMENT"] = "DAM_DISPLACEMENT",
        ["ROCK_FOUNDATION_DISPLACEMENT"] = "ROCK_DEFORMATION",
        ["ABUTMENT_SEEPAGE_FLOW"] = "WATER_FLOW",
        ["FOUNDATION_SEEPAGE_FLOW"] = "WATER_FLOW",
        ["RESERVOIR_INFLOW"] = "WATER_FLOW",
        ["SPILLWAY_DISCHARGE"] = "WATER_FLOW",
        ["RESERVOIR_OUTFLOW"] = "WATER_FLOW",
        ["ENVIRONMENTAL_FLOW"] = "WATER_FLOW",
        ["FLOW_RATE"] = "ANALOG_FLOW",
        ["RESERVOIR_STORAGE"] = null,
    };

    /// <summary>Tìm thuật ngữ theo mã; mã của bảng cũ được quy về thuật ngữ mới.</summary>
    public static QuantityTerm? Find(string? code)
    {
        if (code is null) return null;
        if (All.FirstOrDefault(t => t.Code == code) is { } t0) return t0;
        return Legacy.TryGetValue(code, out var m) && m is not null ? All.First(t => t.Code == m) : null;
    }

    /// <summary>Mã chuẩn để lưu: mã hiện hành / mã cũ đổi sang mã mới; không có trong danh mục → null.</summary>
    public static string? Normalize(string? code) => Find(code)?.Code;

    private static readonly string[] Piezo = ["PORE_WATER_PRESSURE", "UPLIFT_PRESSURE", "ABUTMENT_SEEPAGE", "FOUNDATION_SEEPAGE", "GROUNDWATER_LEVEL", "PHREATIC_LINE",
        "RESERVOIR_WATER_LEVEL", "TAILWATER_LEVEL", "HYDRODYNAMIC_PRESSURE"];

    /// <summary>Thuật ngữ gợi ý theo loại cảm biến (đứng đầu danh sách chọn). Thứ tự = mức phổ biến.</summary>
    public static IReadOnlyList<string> Suggest(string? sensorType)
    {
        var t = sensorType ?? "";
        if (t is "VW_PIEZOMETER" or "PIEZOMETER") return Piezo;
        if (t == "VW_EARTH_PRESSURE") return ["EARTH_PRESSURE"];
        if (t is "MA_PRESSURE") return ["PRESSURE", "PORE_WATER_PRESSURE", "HYDRODYNAMIC_PRESSURE", "UPLIFT_PRESSURE", "ABUTMENT_SEEPAGE", "FOUNDATION_SEEPAGE", "EARTH_PRESSURE"];
        if (t.StartsWith("MA_TILT", StringComparison.Ordinal)) return ["ANALOG_INCLINOMETER", "ANALOG_TILT"];
        if (t == "MA_FLOW") return ["ANALOG_FLOW", "WATER_FLOW"];
        if (t == "MA_SENSOR") return ["RAINFALL", "DISTANCE", "PRESSURE", "ANALOG_FLOW", "ANALOG_TILT", "ANALOG_INCLINOMETER"];
        if (t is "MA_WATER_LEVEL") return ["RESERVOIR_WATER_LEVEL", "GROUNDWATER_LEVEL", "TAILWATER_LEVEL", "PHREATIC_LINE"];
        if (t is "VW_STRAIN" or "VW_STRESSMETER") return ["CONCRETE_STRESS", "REINFORCEMENT_STRESS"];
        if (t == "VW_REBAR") return ["REINFORCEMENT_STRESS"];
        if (t == "VW_CRACKMETER") return ["JOINT_DISPLACEMENT", "DAM_DISPLACEMENT"];
        if (t.StartsWith("VW_SETTLEMENT", StringComparison.Ordinal)) return ["SETTLEMENT"];
        if (t.StartsWith("VW_TILTMETER", StringComparison.Ordinal)) return ["TILT"];
        if (t.StartsWith("VW_INCLINOMETER", StringComparison.Ordinal) || t.StartsWith("VW_IPI", StringComparison.Ordinal)) return ["INCLINOMETER", "DAM_DISPLACEMENT"];
        if (t.StartsWith("VW_EXTENSOMETER", StringComparison.Ordinal) || t.StartsWith("VW_MPBX", StringComparison.Ordinal))
            return ["ROCK_DEFORMATION", "SETTLEMENT", "DAM_DISPLACEMENT"];
        if (t.StartsWith("VW_TEMPERATURE", StringComparison.Ordinal)) return ["CONCRETE_TEMPERATURE"];
        if (t.Contains("WEIR", StringComparison.Ordinal) || t.Contains("FLUME", StringComparison.Ordinal) ) return ["WATER_FLOW"];
        if (t == "MA_DISTANCE") return ["DISTANCE", "RESERVOIR_WATER_LEVEL", "TAILWATER_LEVEL", "GROUNDWATER_LEVEL", "SETTLEMENT", "DAM_DISPLACEMENT"];
        return [];
    }

    /// <summary>
    /// Thuật ngữ TỰ GÁN cho cảm biến chưa chọn (cảm biến cũ): chỉ khi loại cảm biến xác định MỘT thuật ngữ duy nhất. Loại mơ hồ (vd. mực nước 4–20 mA: hồ / ngầm / hạ lưu;
    /// strain gauge: ứng suất bê tông hay cốt thép; nhiệt kế; cảm biến 4–20 mA khác) → null – không đoán, nhắc người khai chọn.
    /// </summary>
    public static string? DefaultFor(string? sensorType) => sensorType switch
    {
        "VW_PIEZOMETER" or "PIEZOMETER" => "PORE_WATER_PRESSURE",
        "VW_EARTH_PRESSURE" => "EARTH_PRESSURE",
        "VW_REBAR" => "REINFORCEMENT_STRESS",
        "VW_CRACKMETER" => "JOINT_DISPLACEMENT",
        "MA_FLOW" => "ANALOG_FLOW",
        "MA_PRESSURE" => "PRESSURE",
        "MA_DISTANCE" => "DISTANCE",
        { } t when t.Contains("WEIR", StringComparison.Ordinal) || t.Contains("FLUME", StringComparison.Ordinal) => "WATER_FLOW",
        { } t when t.StartsWith("VW_SETTLEMENT", StringComparison.Ordinal) => "SETTLEMENT",
        { } t when t.StartsWith("VW_TILTMETER", StringComparison.Ordinal) => "TILT",
        { } t when t.StartsWith("MA_TILT", StringComparison.Ordinal) => "ANALOG_INCLINOMETER",
        { } t when t.StartsWith("VW_INCLINOMETER", StringComparison.Ordinal) || t.StartsWith("VW_IPI", StringComparison.Ordinal) => "INCLINOMETER",
        _ => null,
    };

    /// <summary>Thuật ngữ hiệu lực của một điểm đo: đã chọn → dùng (mã cũ quy về mã mới); chưa chọn → tự gán theo loại (nếu xác định được).</summary>
    public static string? Effective(string? chosen, string? sensorType) => Find(chosen)?.Code ?? DefaultFor(sensorType);
}
