using System.Text;
using AitoGSM.Domain.Gateway;

namespace AitoGSM.UnitTests.Gateway;

/// <summary>
/// G0/G1/G2 – bộ đọc bản tin của hãng (Thiết kế "Kênh truyền dữ liệu" 15/12/2026, Mục 2–3): JSON phẳng, JSON lồng/mảng bản ghi, CSV, key=value / form.
/// Bản tin mẫu HƯ CẤU, đúng dạng mô tả trong tài liệu thiết kế. Nguyên tắc: không thay giá trị lỗi bằng 0; không có giờ thiết bị → giờ máy chủ + cờ.
/// </summary>
public sealed class VendorPayloadTests
{
    private static readonly DateTimeOffset Rx = new(2026, 12, 15, 10, 0, 30, TimeSpan.Zero);
    private static byte[] B(string s) => Encoding.UTF8.GetBytes(s);

    private static VendorTemplate T(string format, string? time, params (string Field, string Ch, string Dim, string Unit)[] f) =>
        new(Format: format, TimeField: time, Fields: f.Select(x => new VendorField(x.Field, x.Ch, x.Dim, x.Unit)).ToList());

    [Fact] // Mục 2, dạng 2 – JSON phẳng; giờ không ghi múi → múi thiết bị +07:00
    public void JsonPhang_GioThietBiMui7()
    {
        var r = VendorPayloadParser.Parse(B("""{"ts":"2026-12-15 09:00:00","CH1":812.4,"CH2":25.1,"rssi":-71}"""),
            T(VendorFormats.Auto, "ts", ("CH1", "1", "frequency", "Hz"), ("CH2", "2", "temperature", "°C")), Rx);
        Assert.Equal(VendorFormats.Json, r.Format);
        Assert.Empty(r.Errors);
        Assert.Equal(2, r.Samples.Count);
        var s = r.Samples.Single(x => x.Channel == "1");
        Assert.Equal(812.4, s.Value, 9);
        Assert.True(s.DeviceTime);
        Assert.Equal(new DateTimeOffset(2026, 12, 15, 2, 0, 0, TimeSpan.Zero), s.At.ToUniversalTime());
        Assert.Contains("rssi", r.UnmappedFields); // trường số chưa gán → liệt kê để quản trị gán thêm, không tự tạo
    }

    [Fact] // Mục 2, dạng 3 – JSON lồng + đường dẫn; giờ ISO có múi giữ nguyên; scale/offset
    public void JsonLong_DuongDanVaHeSo()
    {
        var t = new VendorTemplate(TimeField: "meta.time", Fields: [new VendorField("sensors.vw[0].f", "1", "frequency", "Hz"), new VendorField("sensors.p", "2", "current", "mA", Scale: 0.001, Offset: 0)]);
        var r = VendorPayloadParser.Parse(B("""{"meta":{"time":"2026-12-15T09:00:00+07:00"},"sensors":{"vw":[{"f":2501.5}],"p":12345}}"""), t, Rx);
        Assert.Empty(r.Errors);
        Assert.Equal(2501.5, r.Samples.Single(x => x.Channel == "1").Value, 9);
        Assert.Equal(12.345, r.Samples.Single(x => x.Channel == "2").Value, 9);
        Assert.Equal(new DateTimeOffset(2026, 12, 15, 2, 0, 0, TimeSpan.Zero), r.Samples[0].At.ToUniversalTime());
    }

    [Fact] // Mục 2, dạng 3 – mảng bản ghi {"data":[{"ch":"CH1","v":…}]}; Field = giá trị của khóa kênh
    public void JsonMangBanGhi()
    {
        var t = new VendorTemplate(TimeField: "ts", Records: "data", ChannelKey: "ch", ValueKey: "v",
            Fields: [new VendorField("CH1", "1", "frequency", "Hz"), new VendorField("CH2", "2", "frequency", "Hz")]);
        var r = VendorPayloadParser.Parse(B("""{"dev":"A1","ts":1797300000,"data":[{"ch":"CH1","v":812.4},{"ch":"CH2","v":"799.0"},{"ch":"CH9","v":1}]}"""), t, Rx);
        Assert.Empty(r.Errors);
        Assert.Equal(2, r.Samples.Count);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1797300000), r.Samples[0].At);
        Assert.Contains("CH9", r.UnmappedFields);
    }

    [Fact] // Mục 2, dạng 4 – CSV một dòng, không tiêu đề: gán theo số thứ tự cột
    public void CsvMotDong_TheoCot()
    {
        var r = VendorPayloadParser.Parse(B("2026-12-15 09:00:00,812.4,25.1"), T(VendorFormats.Auto, "0", ("1", "1", "frequency", "Hz"), ("2", "2", "temperature", "°C")), Rx);
        Assert.Equal(VendorFormats.Csv, r.Format);
        Assert.Empty(r.Errors);
        Assert.Equal(2, r.Samples.Count);
        Assert.True(r.Samples.All(s => s.DeviceTime));
    }

    [Fact] // Mục 3 – HTTP: CSV nhiều dòng có tiêu đề, mỗi dòng một thời điểm; ô "NAN" của logger không thành 0
    public void CsvNhieuDong_CoTieuDe_NanKhongThanh0()
    {
        var body = "TIMESTAMP;VW1;T1\r\n2026-12-15 08:00:00;812.4;25.1\r\n2026-12-15 09:00:00;NAN;25.3\r\n";
        var r = VendorPayloadParser.Parse(B(body), T(VendorFormats.Csv, "TIMESTAMP", ("VW1", "1", "frequency", "Hz"), ("T1", "2", "temperature", "°C")), Rx);
        Assert.Equal(3, r.Samples.Count); // 2 nhiệt độ + 1 tần số (ô NAN bị bỏ)
        Assert.Single(r.Errors);
        Assert.Contains("NAN", r.Errors[0]);
        Assert.DoesNotContain(r.Samples, s => s.Value == 0);
    }

    [Fact] // Mục 2, dạng 5 – key=value; form urlencoded (HTTP)
    public void KeyValue_VaForm()
    {
        var kv = VendorPayloadParser.Parse(B("ts=2026-12-15T09:00:00+07:00;CH1=812.4;CH2=25.1"), T(VendorFormats.Auto, "ts", ("CH1", "1", "frequency", "Hz")), Rx);
        Assert.Equal(VendorFormats.KeyValue, kv.Format);
        Assert.Single(kv.Samples);
        Assert.Contains("CH2", kv.UnmappedFields);
        var form = VendorPayloadParser.Parse(B("time=2026-12-15+09%3A00%3A00&p1=12.5"), T(VendorFormats.Auto, "time", ("p1", "P1", "current", "mA")), Rx);
        Assert.Empty(form.Errors);
        Assert.Equal(12.5, form.Samples.Single().Value, 9);
        Assert.Equal(new DateTimeOffset(2026, 12, 15, 2, 0, 0, TimeSpan.Zero), form.Samples[0].At.ToUniversalTime());
    }

    [Fact] // Mục 2 – không có giờ trong bản tin → giờ máy chủ nhận + cờ (DeviceTime = false)
    public void KhongCoGio_DungGioMayChu()
    {
        var r = VendorPayloadParser.Parse(B("""{"CH1":812.4}"""), T(VendorFormats.Json, null, ("CH1", "1", "frequency", "Hz")), Rx);
        Assert.Equal(Rx, r.Samples.Single().At);
        Assert.False(r.Samples[0].DeviceTime);
    }

    [Fact] // giá trị không phải số → lỗi, không thay bằng 0; trường đã gán mà bản tin không có → lỗi
    public void GiaTriLoi_KhongThay0()
    {
        var r = VendorPayloadParser.Parse(B("""{"CH1":"ERR","CH2":5}"""), T(VendorFormats.Json, null, ("CH1", "1", "frequency", "Hz"), ("CH3", "3", "frequency", "Hz")), Rx);
        Assert.Empty(r.Samples);
        Assert.Contains(r.Errors, e => e.Contains("CH1"));
        Assert.Contains(r.Errors, e => e.Contains("CH3"));
    }

    [Fact] // JSON hỏng → lỗi, không ném ngoại lệ (bản tin vào khu cách ly)
    public void JsonHong_BaoLoi()
    {
        var r = VendorPayloadParser.Parse(B("{\"CH1\":"), T(VendorFormats.Json, null, ("CH1", "1", "frequency", "Hz")), Rx);
        Assert.Empty(r.Samples);
        Assert.Contains(r.Errors, e => e.StartsWith("JSON không hợp lệ"));
    }

    [Fact] // Mục 2 – chế độ học: tự nhận dạng, liệt kê trường, gợi ý trường thời gian và mảng bản ghi
    public void CheDoHoc_JsonVaCsv()
    {
        var d = VendorPayloadParser.Discover(B("""{"ts":"2026-12-15 09:00:00","data":[{"ch":"CH1","v":812.4},{"ch":"CH2","v":799}]}"""));
        Assert.Equal(VendorFormats.Json, d.Format);
        Assert.Equal("ts", d.SuggestedTimeField);
        Assert.Equal("data", d.Records);
        Assert.Equal("ch", d.ChannelKey);
        Assert.Equal("v", d.ValueKey);
        Assert.Contains(d.Fields, f => f.Field == "CH1" && f.Numeric);

        var c = VendorPayloadParser.Discover(B("TIMESTAMP,VW1,T1\n2026-12-15 09:00:00,812.4,25.1\n"));
        Assert.Equal(VendorFormats.Csv, c.Format);
        Assert.Equal("TIMESTAMP", c.SuggestedTimeField);
        Assert.Equal(["TIMESTAMP", "VW1", "T1"], c.Fields.Select(f => f.Field));
    }

    [Fact] // mẫu thiếu/sai → báo lỗi tiếng Việt trước khi lưu
    public void KiemTraMau()
    {
        Assert.NotEmpty(new VendorTemplate().Validate());
        Assert.NotEmpty(new VendorTemplate(Records: "data", Fields: [new VendorField("CH1", "1", "frequency", "Hz")]).Validate());
        Assert.NotEmpty(new VendorTemplate(Fields: [new VendorField("a", "1", "frequency", "Hz"), new VendorField("b", "1", "frequency", "Hz")]).Validate());
        Assert.Empty(T(VendorFormats.Json, "ts", ("CH1", "1", "frequency", "Hz")).Validate());
    }

    [Fact] // định dạng thời gian khai riêng (dd/MM/yyyy) + múi giờ khác (+08:00)
    public void DinhDangThoiGianRieng()
    {
        var t = new VendorTemplate(Format: VendorFormats.KeyValue, TimeField: "t", TimeFormat: "dd/MM/yyyy HH:mm", UtcOffsetMinutes: 480,
            Fields: [new VendorField("a", "1", "frequency", "Hz")]);
        var r = VendorPayloadParser.Parse(B("t=15/12/2026 10:00;a=1.5"), t, Rx);
        Assert.Empty(r.Errors);
        Assert.Equal(new DateTimeOffset(2026, 12, 15, 2, 0, 0, TimeSpan.Zero), r.Samples[0].At.ToUniversalTime());
    }
}
