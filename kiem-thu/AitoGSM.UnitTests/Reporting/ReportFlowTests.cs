using AitoGSM.Domain.Analytics;
using AitoGSM.Domain.Reporting;
using AitoGSM.Infrastructure.BaoCao;

namespace AitoGSM.UnitTests.Reporting;

/// <summary>GD-v3 3.3 (hồ sơ giao diện v3 trang 32–34): trình tự ký Lập › Kiểm tra › Phê duyệt, mẫu báo cáo tháng / quý / sự kiện, 5 mục theo hồ sơ,
/// và 4 loại kết luận kỹ sư chọn tay (QĐ chủ dự án 20/12/2026).</summary>
public sealed class ReportFlowTests
{
    [Theory]
    [InlineData("DRAFT", "SUBMIT", "PENDING")]
    [InlineData("REJECTED", "SUBMIT", "PENDING")]
    [InlineData("PENDING", "CHECK", "CHECKED")]
    [InlineData("CHECKED", "APPROVE", "APPROVED")]
    [InlineData("PENDING", "REJECT", "REJECTED")]
    [InlineData("CHECKED", "REJECT", "REJECTED")]
    public void ChuyenTrangThaiHopLe(string from, string action, string to) => Assert.Equal(to, ReportFlow.Next(from, action));

    [Theory]
    [InlineData("DRAFT", "APPROVE")]   // bản đang lập không duyệt thẳng
    [InlineData("DRAFT", "CHECK")]
    [InlineData("PENDING", "APPROVE")] // phải qua bước Kiểm tra
    [InlineData("APPROVED", "REJECT")]
    [InlineData("APPROVED", "SUBMIT")]
    [InlineData("CHECKED", "CHECK")]
    [InlineData("DRAFT", "REJECT")]
    public void ChuyenTrangThaiBiChan(string from, string action) => Assert.Null(ReportFlow.Next(from, action));

    [Theory]
    [InlineData("DRAFT", 0)]
    [InlineData("REJECTED", 0)]
    [InlineData("PENDING", 1)]
    [InlineData("CHECKED", 2)]
    [InlineData("APPROVED", 3)]
    public void BuocTrinhTuKy(string status, int step) => Assert.Equal(step, ReportFlow.Step(status));

    [Theory]
    [InlineData("a", "a", 2, true)]
    [InlineData("a", "b", 2, false)]
    [InlineData("a", "a", 1, false)] // chỉ 1 quản trị: cho phép (có nhật ký)
    public void NguoiKiemTraKhacNguoiLap(string by, string checker, int admins, bool blocked) => Assert.Equal(blocked, ReportFlow.BlocksCheck(by, checker, admins));

    [Theory]
    [InlineData("a", "b", "a", 2, true)]   // tự lập – tự duyệt
    [InlineData("a", "b", "b", 2, false)]  // 2 quản trị: người kiểm tra được phê duyệt (không khóa cứng)
    [InlineData("a", "b", "b", 3, true)]   // ≥ 3 quản trị: phê duyệt khác kiểm tra
    [InlineData("a", "b", "c", 3, false)]
    [InlineData("a", null, "a", 1, false)]
    public void NguoiPheDuyet(string by, string? checker, string approver, int admins, bool blocked) =>
        Assert.Equal(blocked, ReportFlow.BlocksApprove(by, checker, approver, admins));

    [Fact]
    public void MauBaoCao_ThangQuySuKien_KhoiKyBaBuoc()
    {
        Assert.Equal(ReportTemplates.TongHop, ReportTemplates.All[0].Code); // mẫu cũ giữ đầu danh sách (trang Báo cáo cũ)
        Assert.Equal("MONTH", ReportTemplates.Find(ReportTemplates.Thang)!.DefaultPeriod);
        Assert.Equal("QUARTER", ReportTemplates.Find(ReportTemplates.Quy)!.DefaultPeriod);
        Assert.Equal("CUSTOM", ReportTemplates.Find(ReportTemplates.SuKien)!.DefaultPeriod);
        Assert.Equal(["NGƯỜI LẬP", "NGƯỜI KIỂM TRA", "NGƯỜI PHÊ DUYỆT"], ReportTemplates.Find(ReportTemplates.Thang)!.SignersVi!);
        Assert.Null(ReportTemplates.Find(ReportTemplates.TongHop)!.SignersVi);
        Assert.Null(ReportTemplates.Find("KHONG_CO"));
        Assert.True(ReportTemplates.IsV3(ReportTemplates.SuKien));
        Assert.False(ReportTemplates.IsV3(ReportTemplates.TongHop));
    }

    [Fact]
    public void NamMucTheoHoSo_ThuTuVaTieuDe()
    {
        Assert.Equal("Tóm tắt và kết luận", ReportSections.Titles[ReportSections.Comments]);
        Assert.Equal("Bảng giá trị theo cảm biến", ReportSections.Titles[ReportSections.Summary]);
        Assert.Equal("Biểu đồ theo nhóm", ReportSections.Titles[ReportSections.Charts]);
        Assert.Equal("Sự kiện vượt ngưỡng và xử lý", ReportSections.Titles[ReportSections.Alarms]);
        Assert.Equal("Phụ lục số liệu gốc", ReportSections.Titles[ReportSections.Detail]);
        Assert.Equal([ReportSections.General, ReportSections.Comments, ReportSections.Summary, ReportSections.Charts, ReportSections.Alarms],
            ReportSections.Order.Take(5));
        Assert.All(ReportSections.Order, s => Assert.True(ReportSections.TitlesEn.ContainsKey(s)));
        Assert.DoesNotContain(ReportSections.Detail, ReportTemplates.Find(ReportTemplates.Thang)!.DefaultSections); // phụ lục số liệu gốc mặc định tắt (tệp lớn)
    }

    [Fact]
    public void XuLySuKien_TheoMocChot()
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");
        var asOf = new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero);
        Assert.Equal("Chưa tiếp nhận", ReportBuilder.Handling(null, null, null, asOf, tz));
        Assert.Equal("Đã tiếp nhận 14/11/2026 17:00", ReportBuilder.Handling(new DateTimeOffset(2026, 11, 14, 10, 0, 0, TimeSpan.Zero), null, null, asOf, tz));
        Assert.Equal("Đã đóng 15/11/2026 07:00 – Lỗi thiết bị", ReportBuilder.Handling(new DateTimeOffset(2026, 11, 14, 10, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 11, 15, 0, 0, 0, TimeSpan.Zero), "Lỗi thiết bị", asOf, tz));
        // đóng SAU mốc chốt → báo cáo không được biết
        Assert.Equal("Chưa tiếp nhận", ReportBuilder.Handling(null, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), "x", asOf, tz));
    }

    [Theory]
    [InlineData("LOI_THIET_BI", true)]
    [InlineData("DAO_DONG_BINH_THUONG", true)]
    [InlineData("CAN_XAC_MINH", true)]
    [InlineData("UNG_XU_THAT", true)] // kỹ sư được chọn tay «Ứng xử thật» (QĐ 20/12/2026)
    [InlineData("UNG_XU_THAT_GIAI_THICH_DUOC", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void BonLoaiKetLuan(string? code, bool ok) => Assert.Equal(ok, ConclusionClasses.IsValid(code));

    [Fact]
    public void BonLoaiKetLuan_ThuTuNutVaGhiChu()
    {
        Assert.Equal(["LOI_THIET_BI", "DAO_DONG_BINH_THUONG", "CAN_XAC_MINH", "UNG_XU_THAT"], ConclusionClasses.All);
        Assert.Null(ConclusionClasses.CleanNote("   "));
        Assert.Equal("đo đối chứng", ConclusionClasses.CleanNote("  đo đối chứng "));
        Assert.Equal(1000, ConclusionClasses.CleanNote(new string('x', 1500))!.Length);
    }
}
