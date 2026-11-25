using System.Text;
using System.Text.Json;
using AitoMonitoring.Infrastructure.Transfer;

namespace AitoMonitoring.UnitTests.Transfer;

/// <summary>Định dạng truyền dữ liệu theo TT 17/2021/TT-BTNMT Phụ lục III II.4–II.5 (ví dụ trong văn bản: nhà máy bia Heineken, HCM).</summary>
public sealed class TransferFormatTests
{
    // 14/02/2021 09:31:30 giờ Việt Nam = 02:31:30 UTC
    private static readonly DateTimeOffset T1 = new(2021, 2, 14, 2, 31, 30, TimeSpan.Zero);
    private static readonly DateTimeOffset T2 = new(2021, 2, 14, 2, 32, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Sent = new(2021, 2, 14, 2, 32, 30, TimeSpan.Zero);

    private static readonly TransferRecord[] Records =
    [
        new("Gieng01", "MUCNUOC", 8.3, "m", T2, "00"),
        new("Gieng01", "LUULUONG", 1644.92, "m3/h", T1, "00"),
        new("Gieng02", "LUULUONG", 1504.86, "m3/h", T1, "02"),
    ];

    private static string Text(TransferPayload p) => Encoding.UTF8.GetString(p.Content);

    [Fact]
    public void GioViet_Nam_GMT7_DungKhuonDang() => Assert.Equal("20210214093130", TransferFormats.Time(T1));

    [Fact]
    public void Ftp02_TenTep_VaDong_TheoPhuLucIII()
    {
        var files = TransferFormats.Build(TransferFormats.Ftp02, "HCM", "nhamayheinekenVN", Records, Sent, "TAB");
        Assert.Equal(["HCM_nhamayheinekenVN_Gieng01_20210214093230.txt", "HCM_nhamayheinekenVN_Gieng02_20210214093230.txt"], files.Select(f => f.FileName));
        Assert.Equal("LUULUONG\t1644.920\tm3/h\t20210214093130\t00\r\nMUCNUOC\t8.300\tm\t20210214093200\t00\r\n", Text(files[0]));
    }

    [Fact]
    public void Ftp01_MoiThongSoMotTep_DauPhay()
    {
        var files = TransferFormats.Build(TransferFormats.Ftp01, "HCM", "nhamayheinekenVN", Records, Sent, "COMMA");
        var f = files.Single(x => x.FileName == "HCM_nhamayheinekenVN_Gieng01_LUULUONG_20210214093230.txt");
        Assert.Equal("20210214093130,1644.920,m3/h,00\r\n", Text(f));
        Assert.Equal(3, files.Count);
    }

    [Fact]
    public void Ftp03_MotTep_NhieuTram_TrangThaiLoi02()
    {
        var f = Assert.Single(TransferFormats.Build(TransferFormats.Ftp03, "HCM", "nhamayheinekenVN", Records, Sent, "TAB"));
        Assert.Equal("HCM_nhamayheinekenVN_20210214093230.txt", f.FileName);
        var lines = Text(f).TrimEnd().Split("\r\n");
        Assert.Equal("Gieng01\tLUULUONG\t1644.920\tm3/h\t20210214093130\t00", lines[0]);
        Assert.Equal("Gieng02\tLUULUONG\t1504.860\tm3/h\t20210214093130\t02", lines[1]);
        Assert.Equal("Gieng01\tMUCNUOC\t8.300\tm\t20210214093200\t00", lines[2]);
    }

    [Fact]
    public void Json_GiaTriDoLaSoThuc_ConLaiLaChuoi()
    {
        var f = Assert.Single(TransferFormats.Build(TransferFormats.Json, "LCa", "TDNAM1", Records, Sent, "TAB"));
        var doc = JsonDocument.Parse(f.Content).RootElement;
        Assert.Equal(("LCa", "TDNAM1", "20210214093230"), (doc.GetProperty("MaTinh").GetString(), doc.GetProperty("KyHieuCongTrinh").GetString(), doc.GetProperty("ThoiGianGui").GetString()));
        var r = doc.GetProperty("DuLieu")[0];
        Assert.Equal(JsonValueKind.Number, r.GetProperty("GiaTriDo").ValueKind);
        Assert.Equal(1644.92, r.GetProperty("GiaTriDo").GetDouble(), 6);
        Assert.Equal(JsonValueKind.String, r.GetProperty("ThoiGianDo").ValueKind);
        Assert.Equal("00", r.GetProperty("TrangThaiThietBi").GetString());
    }

    [Theory]
    [InlineData("TDNAM1", true)]
    [InlineData("Thuy dien", false)]       // có khoảng trắng
    [InlineData("ThủyĐiện", false)]        // có dấu
    [InlineData("ABCDEFGHIJKLMNOPQ", false)] // 17 ký tự
    public void KyHieu_VietLienKhongDau_Toi16(string code, bool ok) => Assert.Equal(ok, TransferFormats.IsCode(code));

    [Fact]
    public void DanhMucTinh_Du63_KhongTrungKyHieu()
    {
        Assert.Equal(63, TransferFormats.Provinces.Length);
        Assert.Equal(63, TransferFormats.Provinces.Select(p => p.Code).Distinct().Count());
        Assert.Contains(("Lào Cai", "LCa"), TransferFormats.Provinces);
    }
}
