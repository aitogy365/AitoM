using System.IO.Compression;
using System.Text;
using AitoGSM.Domain.CongKhai;

namespace AitoGSM.UnitTests.CongKhai;

/// <summary>WEB-05 (AITOGY-GSM-WEB-R01): kiểm tra biểu mẫu khách liên hệ, nhận dạng tệp theo NỘI DUNG, mẫu câu thông báo cố định.</summary>
public sealed class KhachLienHeTests
{
    private static KhachLienHe.DuLieu Hop(string? hoTen = "Nguyễn Văn A", string? sdt = "0912 345 678", string? nhuCau = "trinh-dien", bool dongY = true,
        string? email = null, string? loiNhan = null, string? congTrinh = null) =>
        new(hoTen, sdt, email, "Ban QLDA thử", nhuCau, congTrinh, null, loiNhan, dongY);

    [Fact]
    public void HopLe_KhongCoLoi() => Assert.Empty(KhachLienHe.KiemTra(Hop(email: "a@b.vn", congTrinh: "dap-ho-chua")));

    [Theory]
    [InlineData(null, "0912345678", "ho_ten")]
    [InlineData("  ", "0912345678", "ho_ten")]
    [InlineData("Nguyễn Văn A", null, "so_dien_thoai")]
    [InlineData("Nguyễn Văn A", "12", "so_dien_thoai")]
    [InlineData("Nguyễn Văn A", "abc-xyz-1234", "so_dien_thoai")]
    public void ThieuHoacSaiTruongBatBuoc(string? hoTen, string? sdt, string truong) =>
        Assert.Contains(KhachLienHe.KiemTra(Hop(hoTen, sdt)), l => l.Truong == truong);

    [Theory]
    [InlineData("+84 867 751 331")]
    [InlineData("0867.751.331")]
    [InlineData("(024) 3765 4321")]
    public void SoDienThoaiHopLe(string sdt) => Assert.DoesNotContain(KhachLienHe.KiemTra(Hop(sdt: sdt)), l => l.Truong == "so_dien_thoai");

    [Fact]
    public void BatBuocTickDongY() => Assert.Contains(KhachLienHe.KiemTra(Hop(dongY: false)), l => l.Truong == "dong_y");

    [Fact]
    public void NhuCauChiNhanDanhMuc()
    {
        foreach (var n in new[] { "trinh-dien", "bao-gia", "thiet-bi", "khac" }) Assert.Empty(KhachLienHe.KiemTra(Hop(nhuCau: n)));
        Assert.Contains(KhachLienHe.KiemTra(Hop(nhuCau: "spam")), l => l.Truong == "nhu_cau");
        Assert.Contains(KhachLienHe.KiemTra(Hop(congTrinh: "nha-may")), l => l.Truong == "cong_trinh");
    }

    [Fact]
    public void KiemTraDoDai()
    {
        Assert.Contains(KhachLienHe.KiemTra(Hop(hoTen: new string('a', 121))), l => l.Truong == "ho_ten");
        Assert.Contains(KhachLienHe.KiemTra(Hop(loiNhan: new string('a', 2001))), l => l.Truong == "loi_nhan");
        Assert.Contains(KhachLienHe.KiemTra(Hop(email: "khong-phai-email")), l => l.Truong == "email");
    }

    private static byte[] Xlsx()
    {
        using var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            z.CreateEntry("[Content_Types].xml"); z.CreateEntry("xl/workbook.xml");
        }
        return ms.ToArray();
    }

    [Fact]
    public void NhanDangTepTheoNoiDung_KhongTheoTen()
    {
        Assert.Equal("pdf", KhachLienHe.LoaiTep(Encoding.ASCII.GetBytes("%PDF-1.7\n...")));
        Assert.Equal("png", KhachLienHe.LoaiTep([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0]));
        Assert.Equal("jpg", KhachLienHe.LoaiTep([0xFF, 0xD8, 0xFF, 0xE0, 0, 0]));
        Assert.Equal("xlsx", KhachLienHe.LoaiTep(Xlsx()));
        // tệp văn bản / mã chạy đặt tên .pdf vẫn bị từ chối; zip bất kỳ (không phải bảng tính) cũng bị từ chối
        Assert.Null(KhachLienHe.LoaiTep(Encoding.ASCII.GetBytes("MZ\x90\0 day la exe")));
        Assert.Null(KhachLienHe.LoaiTep(Encoding.UTF8.GetBytes("<script>alert(1)</script>")));
        using var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true)) z.CreateEntry("virus.exe");
        Assert.Null(KhachLienHe.LoaiTep(ms.ToArray()));
        Assert.Null(KhachLienHe.LoaiTep([]));
    }

    [Fact]
    public void TepToiDa5MB() => Assert.Equal(5 * 1024 * 1024, KhachLienHe.TepToiDa);

    [Fact]
    public void MauThongBaoCoDinh_CoNhuCauTenSdtMaVideo()
    {
        var (tieuDe, noiDung) = KhachLienHe.MauThongBao("trinh-dien", "Nguyễn Văn A", "0912 345 678", "VID-03", "a@b.vn", "Ban QLDA", Guid.Empty);
        Assert.Equal("[AitoGSM] Khách liên hệ – Đặt lịch xem trình diễn", tieuDe);
        Assert.Contains("Nhu cầu: Đặt lịch xem trình diễn", noiDung);
        Assert.Contains("Họ tên: Nguyễn Văn A", noiDung);
        Assert.Contains("Số điện thoại: 0912 345 678", noiDung);
        Assert.Contains("Mã video nguồn: VID-03", noiDung);
        var (_, khongVideo) = KhachLienHe.MauThongBao("bao-gia", "B", "0912345678", null, null, null, Guid.Empty);
        Assert.Contains("Mã video nguồn: (không có)", khongVideo);
    }
}
