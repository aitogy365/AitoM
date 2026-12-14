using System.Text.Json;
using AitoMonitoring.Domain.Gateway;

namespace AitoMonitoring.UnitTests.Gateway;

/// <summary>WECON H-AG R03: bản tin chung (schema 1.0 + thang đo), đổi Z-8AI ra mA/V, số thứ tự (T09/T10/T13).</summary>
public sealed class GatewayEnvelopeTests
{
    private const string Sample = """
    {"schemaVersion":"1.0","messageType":"telemetry","projectId":"PROJECT01","stationId":"ST01","gatewayId":"VBOX001","gatewayModel":"WECON-H-AG",
     "bootId":"20261124T083000Z","sequence":12578,"messageId":"VBOX001-20261124T083000Z-12578","timestamp":"2026-11-24T08:30:10Z",
     "networkType":"ETHERNET","transportProtocol":"MQTT","gatewayToken":"bi-mat",
     "devices":[{"deviceId":"Z8AI001","deviceType":"SENECA_Z8AI","slaveId":1,"communication":{"status":"GOOD","errorCode":null},
       "channels":[{"channel":1,"register":40003,"raw":5000,"quality":"GOOD","scale":{"ess":4000,"ees":20000,"nss":0,"nes":10000,"flags":129}},
                   {"channel":2,"register":40004,"raw":null,"quality":"TIMEOUT"}]}]}
    """;

    [Fact]
    public void MauChinhHang_HopLe_VaDocDuThangDo()
    {
        using var doc = JsonDocument.Parse(Sample);
        var (env, err) = GatewayEnvelopeParser.Parse(doc.RootElement);
        Assert.Empty(err);
        Assert.Equal(("VBOX001", 12578L, "MQTT"), (env!.GatewayId, env.Sequence, env.TransportProtocol));
        Assert.Equal(new GwScale(4000, 20000, 0, 10000, 129), env.Devices[0].Channels[0].Scale);
        Assert.Null(env.Devices[0].Channels[1].Raw); // lỗi = null, không phải 0 (FR-008)
    }

    [Fact]
    public void MauHttps4G_TrongGoiR03_HopLe()
    {
        var samples = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Gateway", "05_sample_payloads.json")));
        foreach (var p in samples.RootElement.EnumerateObject()) Assert.Empty(GatewayEnvelopeParser.Parse(p.Value).Errors);
    }

    [Theory]
    [InlineData("\"sequence\":12578", "\"sequence\":-1")]
    [InlineData("\"networkType\":\"ETHERNET\"", "\"networkType\":\"WIFI\"")]
    [InlineData("\"quality\":\"TIMEOUT\"", "\"quality\":\"BAD\"")]
    [InlineData("\"messageId\":\"VBOX001-20261124T083000Z-12578\"", "\"messageId\":\"khac\"")]
    [InlineData("\"slaveId\":1", "\"slaveId\":0")]
    public void BanTinSai_BiTuChoi(string from, string to)
    {
        using var doc = JsonDocument.Parse(Sample.Replace(from, to));
        Assert.NotEmpty(GatewayEnvelopeParser.Parse(doc.RootElement).Errors);
    }

    [Fact]
    public void MaBiMat_BiBoTruocKhiLuu()
    {
        using var doc = JsonDocument.Parse(Sample);
        var clean = System.Text.Encoding.UTF8.GetString(GatewayEnvelopeParser.StripSecret(doc.RootElement));
        Assert.DoesNotContain("bi-mat", clean);
        Assert.Contains("VBOX001-20261124T083000Z-12578", clean);
    }

    [Fact]
    public void ThangDo_DungCongThucCollector()
    {
        var cur = new GwScale(4000, 20000, 0, 10000, 0x81);           // 4–20 mA ↔ 0–10000
        Assert.Equal(12.0, Z8AiScale.Convert(5000, cur).Value!.Value, 9);
        Assert.Equal(("mA", "current"), (Z8AiScale.Convert(5000, cur).Unit, Z8AiScale.Convert(5000, cur).Dimension));
        Assert.Equal("SIGNAL_LOSS_SUSPECT", Z8AiScale.Convert(-3000, cur).Note); // 2,8 mA < 90 % × 4 mA
        Assert.Null(Z8AiScale.Convert(100, new GwScale(0, 10000, 5, 5, 0x80)).Value); // NES = NSS → không công bố
        var volt = new GwScale(0, 10000, 0, 10000, 0x80);              // 0–10 V
        Assert.Equal((5.0, "V"), (Z8AiScale.Convert(5000, volt).Value!.Value, Z8AiScale.Convert(5000, volt).Unit));
        Assert.Equal(-1.0, Z8AiScale.Convert(0xFC18, volt).Value!.Value, 9); // −1000 dạng không dấu từ thanh ghi
    }

    [Fact]
    public void SoThuTu_PhatHienThieu()
    {
        Assert.Equal((102L, 102L), GatewaySequence.Gap(101, 103));   // T10: 100,101,103 → thiếu 102
        Assert.Null(GatewaySequence.Gap(101, 102));
        Assert.Null(GatewaySequence.Gap(null, 5));                    // T13: phiên khởi động mới
        Assert.Null(GatewaySequence.Gap(10, 10));                     // gửi lại
    }
}
