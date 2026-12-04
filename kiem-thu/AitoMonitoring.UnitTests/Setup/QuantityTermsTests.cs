using AitoMonitoring.Domain.Setup;

namespace AitoMonitoring.UnitTests.Setup;

/// <summary>Danh mục «Dữ liệu đo» chủ dự án chốt 04/12/2026 (Desktop/test/tn.docx, 28 cặp – bổ sung 15:37) – đúng từng chữ và thứ tự, kể cả chữ hoa/thường tiếng Anh.</summary>
public sealed class QuantityTermsTests
{
    [Fact]
    public void Matches_the_approved_table_word_for_word_in_order()
    {
        (string Vi, string En)[] tn =
        [
            ("Mực nước hồ", "Reservoir Water Level"), ("Mực nước hạ lưu", "Tailwater Level"), ("Mực nước ngầm", "Groundwater Level"), ("Đường bão hòa", "Phreatic Line"),
            ("Áp lực thấm qua vai đập", "Seepage in Abutments"), ("Áp lực thấm qua nền đập", "Seepage in Foundation"), ("Áp lực nước lỗ rỗng", "Pore Water Pressure"),
            ("Áp lực đẩy nổi", "Uplift Pressure"), ("Lưu lượng nước", "Water Flow"), ("Chuyển vị khe nhiệt", "Joint Movement"), ("Chuyển vị nền đập", "Dam Displacement"),
            ("Ứng suất bê tông", "Concrete Stress"), ("Ứng suất cốt thép", "Reinforcing Steel Stress"), ("Áp lực mạch động", "Pressure Fluctuations"),
            ("Áp lực đất", "Earth Pressure"), ("Lún sâu", "Subsurface Settlement"), ("Nhiệt độ bê tông", "Concrete Temperature"),
            ("Thiết bị đo nghiêng đa trục", "Inclinometer"), ("Đo góc nghiêng", "Tilt Measurement"), ("Biến dạng nền đá", "Rock Deformation"),
            ("Lượng mưa", "Rain fall"), ("Khoảng cách", "Distance"), ("Áp suất", "Pressure"), ("Lưu lượng (Analog)", "Flow"), ("Đo góc nghiêng (Analog)", "Tilt Meter"),
            ("Inclinometer (Analog)", "Inclinometer"), ("GNSS", "GNSS"), ("Total Station", "Total Station"),
        ];
        Assert.Equal(tn, QuantityTerms.All.Select(t => (t.Vi, t.En)).ToArray());
        Assert.Equal(28, QuantityTerms.All.Select(t => t.Code).Distinct().Count());
    }

    [Theory] // mã đang lưu trong CSDL (04/12/2026) giữ nguyên; mã của bảng cũ quy về thuật ngữ mới
    [InlineData("PORE_WATER_PRESSURE", "PORE_WATER_PRESSURE")]
    [InlineData("RESERVOIR_WATER_LEVEL", "RESERVOIR_WATER_LEVEL")]
    [InlineData("JOINT_DISPLACEMENT", "JOINT_DISPLACEMENT")]
    [InlineData("SETTLEMENT", "SETTLEMENT")]
    [InlineData("ABUTMENT_SEEPAGE_FLOW", "WATER_FLOW")]
    [InlineData("FLOW_RATE", "ANALOG_FLOW")]
    [InlineData("DISPLACEMENT", "DAM_DISPLACEMENT")]
    [InlineData("ROCK_FOUNDATION_DISPLACEMENT", "ROCK_DEFORMATION")]
    [InlineData("RAINFALL", "RAINFALL")]
    [InlineData("PRESSURE", "PRESSURE")]
    [InlineData("RESERVOIR_STORAGE", null)]
    [InlineData("KHONG_CO", null)]
    public void Stored_and_legacy_codes_resolve_to_the_new_table(string code, string? expected) => Assert.Equal(expected, QuantityTerms.Normalize(code));

    [Theory]
    [InlineData("VW_PIEZOMETER", "PORE_WATER_PRESSURE")]
    [InlineData("VW_EARTH_PRESSURE", "EARTH_PRESSURE")]
    [InlineData("VW_CRACKMETER", "JOINT_DISPLACEMENT")]
    [InlineData("VW_SETTLEMENT_REF", "SETTLEMENT")]
    [InlineData("VW_TILTMETER_2", "TILT")]
    [InlineData("VW_IPI_STRING_5", "INCLINOMETER")]
    [InlineData("MA_DISTANCE", "DISTANCE")]
    [InlineData("VW_WEIR_V", "WATER_FLOW")]
    [InlineData("MA_PRESSURE", "PRESSURE")]
    [InlineData("MA_FLOW", "ANALOG_FLOW")]
    [InlineData("MA_TILT_2AXIS", "ANALOG_INCLINOMETER")]
    [InlineData("MA_WATER_LEVEL", null)] // hồ / ngầm / hạ lưu – không đoán
    [InlineData("VW_STRAIN", null)]      // ứng suất bê tông hay cốt thép – không đoán
    [InlineData("VW_TEMPERATURE_VW", null)]
    public void Auto_assignment_only_when_the_sensor_type_fixes_one_term(string type, string? expected) => Assert.Equal(expected, QuantityTerms.DefaultFor(type));

    [Fact]
    public void Chosen_term_wins_over_auto_assignment_and_suggestions_are_valid_codes()
    {
        Assert.Equal("UPLIFT_PRESSURE", QuantityTerms.Effective("UPLIFT_PRESSURE", "VW_PIEZOMETER"));
        Assert.Equal("PORE_WATER_PRESSURE", QuantityTerms.Effective(null, "VW_PIEZOMETER"));
        Assert.Equal("PORE_WATER_PRESSURE", QuantityTerms.Effective("KHONG_CO", "VW_PIEZOMETER"));
        foreach (var t in AitoMonitoring.Domain.Setup.SetupLibrary.SensorTypes)
            Assert.All(QuantityTerms.Suggest(t.Code), c => Assert.NotNull(QuantityTerms.Find(c)));
    }
}
