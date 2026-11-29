using AitoMonitoring.Domain.Setup;

namespace AitoMonitoring.UnitTests.Setup;

/// <summary>Bộ thuật ngữ đại lượng chủ dự án duyệt 29/11/2026 (Desktop/653/tn.xlsx) – đúng từng chữ, kể cả chữ hoa/thường tiếng Anh.</summary>
public sealed class QuantityTermsTests
{
    [Fact]
    public void Matches_the_approved_table_word_for_word_in_order()
    {
        (string Vi, string En)[] tn =
        [
            ("Chuyển vị ngang", "Displacement"), ("Chuyển vị đứng", "Settlement"), ("Nghiêng", "Tilt"), ("Khe biến dạng", "Joint Displacement"),
            ("Áp lực nước lỗ rỗng", "Pore Water Pressure"), ("Áp lực đẩy nổi", "Uplift Pressure"), ("Đường bão hòa", "Phreatic Line"), ("Mực nước ngầm", "Groundwater Level"),
            ("Mực nước hồ", "Reservoir Water Level"), ("Lưu lượng thấm qua vai đập", "Abutment Seepage Flow"), ("Lưu lượng thấm qua nền đập", "Foundation Seepage Flow"),
            ("Ứng suất bê tông", "Concrete Stress"), ("Ứng suất cốt thép", "Reinforcement Stress"), ("Nhiệt độ bê tông", "Concrete Temperature"),
            ("Chuyển vị nền đá", "Rock Foundation Displacement"), ("Áp lực mạch động", "Hydrodynamic Pressure"), ("Áp lực nền đắp", "Earth Pressure"),
            ("Mực nước hạ lưu", "Tailwater Level"), ("Lượng mưa", "Rainfall"), ("Dung tích hồ chứa", "Reservoir Storage"), ("Lưu lượng đến hồ", "Reservoir Inflow"),
            ("Lưu lượng xả qua tràn", "Spillway Discharge"), ("Lưu lượng ra khỏi hồ", "Reservoir Outflow"), ("Dòng chảy môi trường", "Environmental Flow"),
            ("Khoảng cách", "Distance"), ("Áp lực", "Pressure"), ("Lưu lượng", "Flow Rate"),
        ];
        Assert.Equal(tn, QuantityTerms.All.Select(t => (t.Vi, t.En)).ToArray());
        Assert.Equal(27, QuantityTerms.All.Select(t => t.Code).Distinct().Count());
    }

    [Theory]
    [InlineData("VW_PIEZOMETER", "PORE_WATER_PRESSURE")]
    [InlineData("VW_EARTH_PRESSURE", "EARTH_PRESSURE")]
    [InlineData("VW_CRACKMETER", "JOINT_DISPLACEMENT")]
    [InlineData("VW_SETTLEMENT_REF", "SETTLEMENT")]
    [InlineData("VW_TILTMETER_2", "TILT")]
    [InlineData("VW_IPI_STRING_5", "DISPLACEMENT")]
    [InlineData("MA_DISTANCE", "DISTANCE")]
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
