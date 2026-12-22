using AitoGSM.Infrastructure.Gateway;

namespace AitoGSM.UnitTests.Gateway;

/// <summary>
/// RS-09 (rà soát 22/12/2026, quy tắc C1): cầu nối dùng phiên bền – sau khi khởi động lại / nối lại, môi giới giao NGAY các bản tin QoS 1 đang giữ.
/// Trước: bảng topic tùy chỉnh (gateway GENERIC) bị xóa khi nối lại và chỉ nạp sau đó → bản tin rơi vào nhánh «topic lạ» và được ACK tự động
/// → môi giới xóa, số đo mất vĩnh viễn. Nay: topic chuẩn nhận diện được không cần bảng; topic lạ chỉ ACK (bỏ) khi bảng topic tùy chỉnh ĐÃ nạp,
/// chưa nạp → không ACK, để môi giới giao lại.
/// </summary>
public sealed class MqttTopicRoutingTests
{
    [Theory]
    [InlineData("aitomonitoring/v1/DA-01/ST01/VBOX1/telemetry", true)]
    [InlineData("aitomonitoring/v1/DA-01/ST01/VBOX1/heartbeat", true)]
    [InlineData("aitomonitoring/v1/DA-01/ST01/VBOX1/status", true)]
    [InlineData("aitomonitoring/v1/DA-01/ST01/VBOX1/will", true)]
    [InlineData("aitomonitoring/v1/DA-01/ST01/VBOX1/data", true)]
    [InlineData("aitomonitoring/v1/DA-01/ST01/M100A/COM1/up", true)]
    [InlineData("hang-x/thiet-bi/123/du-lieu", false)]                 // topic tùy chỉnh của firmware hãng
    [InlineData("aitomonitoring/v1/DA-01/ST01/VBOX1/khac", false)]
    [InlineData("aitomonitoring/v2/DA-01/ST01/VBOX1/telemetry", false)]
    public void TopicChuan(string topic, bool standard) => Assert.Equal(standard, MqttTopicRouting.IsStandard(topic));

    [Fact]
    public void TopicLa_ChuaNapBangTopicTuyChinh_KhongAck() =>
        Assert.Equal(MqttDelivery.Redeliver, MqttTopicRouting.Unrecognized(customTopicsLoaded: false));

    [Fact]
    public void TopicLa_DaNapBang_Ack() => // topic đã gỡ khỏi gateway (bản tin còn sót trong phiên) – bỏ như trước
        Assert.Equal(MqttDelivery.Ack, MqttTopicRouting.Unrecognized(customTopicsLoaded: true));
}
