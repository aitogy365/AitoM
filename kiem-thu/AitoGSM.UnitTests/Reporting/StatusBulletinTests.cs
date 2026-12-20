using AitoGSM.Domain.Reporting;
using AitoGSM.Infrastructure.BaoCao;
using PdfSharp.Pdf.IO;

namespace AitoGSM.UnitTests.Reporting;

/// <summary>GD-v3 2.1 (17): «Xuất bản tin trạng thái» – PDF 1 trang tải xuống trực tiếp, chữ/số theo hồ sơ (Quá hạn · 31 ngày, còn 1 giờ 33 phút).</summary>
public sealed class StatusBulletinTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 0, 27, 0, TimeSpan.Zero); // 16/12 07:27 (UTC+7)

    [Fact] public void QuaHan_31Ngay_LamTronXuong() =>
        // Hạn 14/11 10:30 (UTC+7) → 16/12 07:27 = 31 ngày 20 giờ 57 phút → «31 ngày»
        Assert.Equal("Quá hạn · 31 ngày", StatusBulletinText.Due(new DateTimeOffset(2026, 11, 14, 3, 30, 0, TimeSpan.Zero), Now, false));

    [Fact] public void TrongHan_Con1Gio33Phut() =>
        Assert.Equal("Trong hạn · còn 1 giờ 33 phút", StatusBulletinText.Due(new DateTimeOffset(2026, 12, 16, 2, 0, 0, TimeSpan.Zero), Now, false));

    [Fact] public void SoTheoDonViVaNgonNgu()
    {
        Assert.Equal("362,3", StatusBulletinText.Num(362.3, "kPa", false));
        Assert.Equal("362.3", StatusBulletinText.Num(362.3, "kPa", true));
        Assert.Equal("22,15", StatusBulletinText.Num(22.15, "L/s", false));
        Assert.Equal("—", StatusBulletinText.Num(null, "mm", false));
    }

    [Fact] public void GioDiaPhuong_VaTenTep()
    {
        Assert.Equal("16/12/2026 07:27 (UTC+7)", StatusBulletinText.Local(Now, "Asia/Ho_Chi_Minh"));
        Assert.Equal("ban-tin-trang-thai-mau-dap-20261216-0727.pdf", StatusBulletinText.FileName(Now, "Asia/Ho_Chi_Minh", "MAU-DAP"));
        Assert.Equal("ban-tin-trang-thai-20261216-0727.pdf", StatusBulletinText.FileName(Now, null, null));
    }

    [Fact] public void Pdf_MotTrang_KeCaKhiDanhSachDai()
    {
        var alarms = Enumerable.Range(1, 40).Select(i => new BulletinAlarm("Đỏ", $"PZ-{i}", "Đập Thác Bạc", "362,3 / 340,0 kPa", "Quá hạn · 31 ngày", true)).ToList();
        var projects = Enumerable.Range(1, 40).Select(i => new BulletinProject($"Dự án {i}", $"DA{i}", "Mất dữ liệu · 19 ngày", "0/35", "27/11/2026 07:00 (UTC+7)", "0/1")).ToList();
        var b = new StatusBulletin("Bản tin trạng thái quan trắc", "Tất cả dự án (40)", "Lập lúc 16/12/2026 07:27 (UTC+7) · người lập Quản trị AITOGY",
            [new("Dự án", "40"), new("Cảm biến có số mới", "48 / 89"), new("Mất dữ liệu", "41"), new("Đang vượt ngưỡng", "3", true), new("Thiết bị mất kết nối", "1")],
            "Cần xử lý ngay", ["Mức", "Cảm biến", "Dự án", "Giá trị / ngưỡng", "Chưa tiếp nhận"], alarms, "—",
            "Dự án", ["Dự án", "Trạng thái", "Có số mới", "Lần đo cuối", "Thiết bị"], projects, "AitoGSM");
        var bytes = StatusBulletinPdf.Render(b);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        using var doc = PdfReader.Open(new MemoryStream(bytes), PdfDocumentOpenMode.Import);
        Assert.Equal(1, doc.PageCount);
    }
}
