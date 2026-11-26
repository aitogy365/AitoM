using AitoMonitoring.Contracts.Devices;
using System.Text.Json;
using AitoMonitoring.Domain.Gateway;

namespace AitoMonitoring.UnitTests.Gateway;

/// <summary>
/// ACE ADL-200A (tài liệu "ADL-200A Specifications, Commands / Protocol"): dòng MES, NAK, sai địa chỉ, quy đổi đơn vị theo bảng "Main Functions",
/// bản tin gateway mở rộng (deviceType ACE_ADL200A, lines). Số liệu THỬ.
/// </summary>
public sealed class AceAdl200aTests
{
    [Fact] // Định dạng ví dụ trong tài liệu: <<!01,01,MES:15,1,18/11/24,18:25:31,0000000000;
    public void DongMes_TheoViDuTaiLieu()
    {
        var p = AceAdl200a.Parse(["<<!01,01,MES:15,1,18/11/24,18:25:31,0000000000;"], 1);
        var r = Assert.Single(p.Readings);
        Assert.Equal((15, 1, new DateTime(2018, 11, 24, 18, 25, 31), 0m), (r.Channel, r.Type, r.DeviceLocal, r.Raw));
        Assert.Null(p.Nak);
        Assert.Empty(p.Unknown);
    }

    [Fact] // Nhiều dòng dính nhau (gateway gửi cả khối), dòng khác logger / bộ điều khiển / kênh > 16 / ngày sai → vào "không hiểu"
    public void NhieuDong_LocDiaChi()
    {
        var p = AceAdl200a.Parse([
            "<<!01,03,MES:1,1,26/11/25,10:05:02,0000245631;\r\n<<!01,03,MES:1,5,26/11/25,10:05:02,0000003012;",
            "<<!01,02,MES:1,1,26/11/25,10:05:02,0000245631;",   // logger khác
            "<<!02,03,MES:1,1,26/11/25,10:05:02,0000245631;",   // bộ điều khiển khác (cố định 1)
            "<<!01,03,MES:17,1,26/11/25,10:05:02,0000245631;",  // kênh 17
            "<<!01,03,MES:2,1,26/13/25,10:05:02,0000245631;",   // tháng 13
            "rác",
        ], 3);
        Assert.Equal(2, p.Readings.Count);
        Assert.Equal(5, p.Unknown.Count);
    }

    [Fact]
    public void Nak() => Assert.Equal("04", AceAdl200a.Parse(["<<!01,01,NAK:04;"], 1).Nak);

    [Fact] // Bảng "Main Functions": dây rung ×0,01 Hz; điện áp ×0,1 mV; cầu µV; điện trở Ω (thermistor 3K → °C); MPI chưa hỗ trợ
    public void QuyDoi_DonVi()
    {
        AceReading R(int type, decimal raw) => new(1, type, new DateTime(2026, 11, 25, 10, 0, 0), raw, "");
        Assert.Equal(2456.31, AceAdl200a.Convert(R(1, 245631)).Value!.Value, 9);
        Assert.Equal(("frequency", "Hz"), (AceAdl200a.Convert(R(1, 245631)).Value!.Dimension, AceAdl200a.Convert(R(1, 245631)).Value!.Unit));
        Assert.Equal((null, "NO_SIGNAL"), (AceAdl200a.Convert(R(1, 0)).Value, AceAdl200a.Convert(R(1, 0)).Note)); // không thay bằng 0
        Assert.Equal(1.2345, AceAdl200a.Convert(R(2, 12345)).Value!.Value, 9);      // 12345 × 0,1 mV = 1234,5 mV = 1,2345 V
        Assert.Equal(-0.5, AceAdl200a.Convert(R(2, -5000)).Value!.Value, 9);        // dấu âm (cần hãng xác nhận dạng ghi)
        Assert.Equal(0.000250, AceAdl200a.Convert(R(3, 250)).Value!.Value, 12);     // 250 µV
        var ln = Math.Log(3000);
        Assert.Equal(1.0 / (1.4051e-3 + 2.369e-4 * ln + 1.019e-7 * ln * ln * ln) - 273.2, AceAdl200a.Convert(R(5, 3000)).Value!.Value, 9);
        Assert.InRange(AceAdl200a.Convert(R(6, 3000)).Value!.Value, 24.5, 25.5);    // 3 kΩ ≈ 25 °C
        Assert.Equal("RESISTANCE_ONLY", AceAdl200a.Convert(R(5, 3000), "RESISTANCE").Note);
        Assert.Equal("UNSUPPORTED_TYPE", AceAdl200a.Convert(R(4, 1)).Note);
    }

    [Fact] // Bản tin gateway mở rộng: ACE gửi lines (channels có thể rỗng); thiếu lines khi GOOD → lỗi; ID logger > 7 → lỗi; Z-8AI vẫn bắt buộc channels
    public void BanTin_MoRong()
    {
        string Env(string device) => "{\"schemaVersion\":\"1.0\",\"messageType\":\"telemetry\",\"projectId\":\"DA\",\"stationId\":\"ST\",\"gatewayId\":\"G\",\"bootId\":\"B\","
            + "\"sequence\":1,\"messageId\":\"G-B-1\",\"timestamp\":\"2026-11-25T10:05:00Z\",\"networkType\":\"4G\",\"transportProtocol\":\"HTTPS\",\"devices\":[" + device + "]}";
        var ok = GatewayEnvelopeParser.Parse(JsonDocument.Parse(Env(
            "{\"deviceId\":\"ADL\",\"deviceType\":\"ACE_ADL200A\",\"port\":\"COM2\",\"slaveId\":3,\"communication\":{\"status\":\"GOOD\",\"errorCode\":null},\"measureMs\":12000,"
            + "\"lines\":[\"<<!01,03,MES:1,1,26/11/25,10:05:02,0000245631;\"]}")).RootElement);
        Assert.Empty(ok.Errors);
        var d = Assert.Single(ok.Envelope!.Devices);
        Assert.Equal(("COM2", 12000, 1), (d.Port, d.MeasureMs, d.Lines!.Count));
        Assert.NotEmpty(GatewayEnvelopeParser.Parse(JsonDocument.Parse(Env(
            "{\"deviceId\":\"ADL\",\"deviceType\":\"ACE_ADL200A\",\"slaveId\":3,\"communication\":{\"status\":\"GOOD\"}}")).RootElement).Errors);   // thiếu lines
        Assert.Empty(GatewayEnvelopeParser.Parse(JsonDocument.Parse(Env(
            "{\"deviceId\":\"ADL\",\"deviceType\":\"ACE_ADL200A\",\"slaveId\":3,\"communication\":{\"status\":\"ERROR\",\"errorCode\":\"TIMEOUT\"}}")).RootElement).Errors); // lỗi: không cần lines
        Assert.Contains(GatewayEnvelopeParser.Parse(JsonDocument.Parse(Env(
            "{\"deviceId\":\"ADL\",\"deviceType\":\"ACE_ADL200A\",\"slaveId\":8,\"communication\":{\"status\":\"GOOD\"},\"lines\":[]}")).RootElement).Errors, e => e.Contains("1–7"));
        Assert.Contains(GatewayEnvelopeParser.Parse(JsonDocument.Parse(Env(
            "{\"deviceId\":\"Z8\",\"deviceType\":\"SENECA_Z8AI\",\"slaveId\":1,\"communication\":{\"status\":\"GOOD\"}}")).RootElement).Errors, e => e.Contains("channels"));
    }

    [Fact]
    public void Lenh_Mea() => Assert.Equal(">>?1,3,MEA;\r", AceAdl200a.Command(3));
}
