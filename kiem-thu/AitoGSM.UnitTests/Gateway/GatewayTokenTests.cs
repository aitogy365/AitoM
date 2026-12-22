using AitoGSM.Infrastructure.Gateway;

namespace AitoGSM.UnitTests.Gateway;

/// <summary>
/// RS-04: gateway M300/WECON phải gửi token riêng (trước đây chỉ cần biết mã gateway → ai cũng bơm số liệu giả / lấy cấu hình).
/// Token đọc từ «Authorization: Bearer», «X-Aito-Gateway-Token», hoặc tham số ?token= (WECON Lua GET đơn giản không đặt được header).
/// </summary>
public sealed class GatewayTokenTests
{
    [Theory]
    [InlineData("Bearer abc", null, null, "abc")]
    [InlineData("bearer  abc ", null, null, "abc")]
    [InlineData(null, "xyz", null, "xyz")]
    [InlineData(null, null, "q1", "q1")]
    [InlineData("Bearer abc", "xyz", "q1", "abc")] // ưu tiên header Authorization
    [InlineData("Basic abc", null, null, null)]
    [InlineData(null, null, null, null)]
    [InlineData("Bearer ", " ", "", null)]
    public void DocToken(string? authorization, string? header, string? query, string? expected) =>
        Assert.Equal(expected, GatewayService.GatewayTokenFrom(authorization, header, query));

    [Fact]
    public void CauHinhMacDinh_M300_Wecon_CoTokenNgauNhien()
    {
        var a = GatewayService.DefaultM300Config()[GatewayService.IngestTokenKey]!.GetValue<string>();
        var b = GatewayService.DefaultConfig()[GatewayService.IngestTokenKey]!.GetValue<string>();
        Assert.True(a.Length >= 40 && b.Length >= 40);
        Assert.NotEqual(a, b);
        Assert.Null(GatewayService.DefaultM100Config()[GatewayService.IngestTokenKey]); // M100: máy chủ tự hỏi qua MQTT, không dùng đường này
    }
}
