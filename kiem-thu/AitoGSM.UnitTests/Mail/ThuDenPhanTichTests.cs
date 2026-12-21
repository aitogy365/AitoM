using System.Text;
using AitoGSM.Infrastructure.Mail;
using Google.Apis.Gmail.v1.Data;

namespace AitoGSM.UnitTests.Mail;

/// <summary>WEB-06: đọc thư Gmail – tách tên/địa chỉ người gửi, giải mã nội dung, nhận biết tệp đính kèm.</summary>
public class ThuDenPhanTichTests
{
    private static string Base64Url(string s) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(s)).Replace('+', '-').Replace('/', '_').TrimEnd('=');

    [Fact]
    public void TachNguoiGui_TachTenVaDiaChi()
    {
        var (name, addr) = ThuDenPhanTich.TachNguoiGui("Nguyễn Văn A <a@b.vn>");
        Assert.Equal("Nguyễn Văn A", name);
        Assert.Equal("a@b.vn", addr);
    }

    [Fact]
    public void TachNguoiGui_BoDauNhaySauTen()
    {
        var (name, addr) = ThuDenPhanTich.TachNguoiGui("\"Khách, có dấu phẩy\" <x@y.com>");
        Assert.Equal("Khách, có dấu phẩy", name);
        Assert.Equal("x@y.com", addr);
    }

    [Fact]
    public void TachNguoiGui_ChiCoDiaChi()
    {
        var (name, addr) = ThuDenPhanTich.TachNguoiGui("chi@y.com");
        Assert.Null(name);
        Assert.Equal("chi@y.com", addr);
    }

    [Fact]
    public void TachNguoiGui_ThieuTieuDe_TraChuoiRong()
    {
        var (name, addr) = ThuDenPhanTich.TachNguoiGui(null);
        Assert.Null(name);
        Assert.Equal("", addr);
    }

    [Fact]
    public void Cat_CatTheoDoDaiVaBoKhoangTrang()
    {
        Assert.Null(ThuDenPhanTich.Cat("   ", 10));
        Assert.Equal("abcde", ThuDenPhanTich.Cat("  abcdefgh  ", 5));
        Assert.Equal("ab", ThuDenPhanTich.Cat(" ab ", 10));
    }

    [Fact]
    public void GiaiMaBase64Url_KhoiPhucVanBanUtf8()
    {
        Assert.Equal("Xin chào, khách hàng", ThuDenPhanTich.GiaiMaBase64Url(Base64Url("Xin chào, khách hàng")));
    }

    [Fact]
    public void GiaiMaBase64Url_RongHoacSai_TraNull()
    {
        Assert.Null(ThuDenPhanTich.GiaiMaBase64Url(null));
        Assert.Null(ThuDenPhanTich.GiaiMaBase64Url("!!!"));
    }

    [Fact]
    public void TimVanBan_LayTextPlainTrongPhanCon()
    {
        var part = new MessagePart
        {
            MimeType = "multipart/alternative",
            Parts =
            [
                new MessagePart { MimeType = "text/html", Body = new MessagePartBody { Data = Base64Url("<b>html</b>") } },
                new MessagePart { MimeType = "text/plain", Body = new MessagePartBody { Data = Base64Url("nội dung thuần") } },
            ],
        };
        Assert.Equal("nội dung thuần", ThuDenGmailWorker.TimVanBan(part));
    }

    [Fact]
    public void CoTepDinhKem_NhanBietTenTep()
    {
        var khongCo = new MessagePart { MimeType = "text/plain", Filename = "" };
        var co = new MessagePart
        {
            MimeType = "multipart/mixed",
            Parts = [new MessagePart { MimeType = "text/plain" }, new MessagePart { MimeType = "application/pdf", Filename = "bao-gia.pdf" }],
        };
        Assert.False(ThuDenGmailWorker.CoTepDinhKem(khongCo));
        Assert.True(ThuDenGmailWorker.CoTepDinhKem(co));
    }
}
