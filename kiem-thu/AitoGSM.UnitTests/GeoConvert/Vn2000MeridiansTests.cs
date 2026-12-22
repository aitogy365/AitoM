using AitoGSM.Domain.GeoConvert;
using AitoGSM.Domain.Tools;
using Xunit;

namespace AitoGSM.UnitTests.GeoConvert;

/// <summary>
/// TL-24 – bảng kinh tuyến trục VN-2000 theo tỉnh (Thông tư 973/2001/TT-TCĐC, mục IV.1.c, Bảng 4; múi 3°, k0 = 0,9999).
/// Số liệu đối chiếu: hai bản công bố toàn văn Thông tư 973 (caselaw.vn, luatminhkhue.vn – trùng khớp 61/61 dòng) và Phụ lục số 02
/// Thông tư 25/2014/TT-BTNMT (60/61 dòng khớp; Hà Tây không còn trong bảng 2014 vì đã nhập vào Hà Nội từ 2008).
/// </summary>
public class Vn2000MeridiansTests
{
    [Fact]
    public void Bang_co_dung_61_dong_theo_STT_1_den_61()
    {
        Assert.Equal(61, Vn2000Meridians.All.Count);
        Assert.Equal(Enumerable.Range(1, 61), Vn2000Meridians.All.Select(x => x.No));
        Assert.Equal(61, Vn2000Meridians.All.Select(x => x.Province).Distinct().Count());
    }

    [Fact]
    public void Kinh_tuyen_trong_khoang_102_110_va_la_boi_so_15_phut()
    {
        foreach (var r in Vn2000Meridians.All)
        {
            Assert.InRange(r.Decimal, 102.0, 110.0);
            Assert.InRange(r.Minutes, 0, 59);
            Assert.Equal(0, r.Minutes % 15);
            Assert.Equal(r.Degrees + r.Minutes / 60.0, r.Decimal, 12);
        }
        Assert.Equal(0.9999, Vn2000Meridians.ScaleFactor);
    }

    [Theory]
    [InlineData(1, "Lai Châu", 103, 0)]
    [InlineData(3, "Kiên Giang", 104, 30)]
    [InlineData(12, "Hà Tây", 105, 0)]
    [InlineData(16, "Hà Nội", 105, 0)]
    [InlineData(21, "Hà Tĩnh", 105, 30)]
    [InlineData(35, "TP. HCM", 105, 45)]
    [InlineData(40, "Quảng Trị", 106, 15)]
    [InlineData(46, "Lạng Sơn", 107, 15)]
    [InlineData(47, "Kon Tum", 107, 30)]
    [InlineData(50, "BR_Vũng Tầu", 107, 45)]
    [InlineData(54, "Quảng Ngãi", 108, 0)]
    [InlineData(57, "Bình Định", 108, 15)]
    [InlineData(61, "Bình Thuận", 108, 30)]
    public void Dong_doi_chieu_dung_nguyen_van(int no, string province, int deg, int min)
    {
        var r = Vn2000Meridians.All.Single(x => x.No == no);
        Assert.Equal(province, r.Province);
        Assert.Equal(deg, r.Degrees);
        Assert.Equal(min, r.Minutes);
    }

    [Fact]
    public void So_dong_theo_tung_kinh_tuyen_khop_ban_goc()
    {
        // đếm theo Bảng 4: 103°00′ 1 · 104°00′ 1 · 104°30′ 2 · 104°45′ 5 · 105°00′ 9 · 105°30′ 11 · 105°45′ 7 · 106°00′ 3 · 106°15′ 2 · 106°30′ 2
        // · 107°00′ 2 · 107°15′ 1 · 107°30′ 1 · 107°45′ 6 · 108°00′ 1 · 108°15′ 3 · 108°30′ 4
        var exp = new Dictionary<string, int>
        {
            ["103°00′"] = 1, ["104°00′"] = 1, ["104°30′"] = 2, ["104°45′"] = 5, ["105°00′"] = 9, ["105°30′"] = 11, ["105°45′"] = 7, ["106°00′"] = 3,
            ["106°15′"] = 2, ["106°30′"] = 2, ["107°00′"] = 2, ["107°15′"] = 1, ["107°30′"] = 1, ["107°45′"] = 6, ["108°00′"] = 1, ["108°15′"] = 3, ["108°30′"] = 4,
        };
        var got = Vn2000Meridians.All.GroupBy(x => x.Dms).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(exp.OrderBy(x => x.Key), got.OrderBy(x => x.Key));
    }

    [Fact]
    public void Chi_dong_da_xac_minh_moi_duoc_chon_va_moi_dong_co_ghi_chu_doi_chieu()
    {
        Assert.All(Vn2000Meridians.All, r => Assert.False(string.IsNullOrWhiteSpace(r.Check)));
        Assert.Equal(Vn2000Meridians.All.Where(x => x.Verified).Select(x => x.No), Vn2000Meridians.Selectable.Select(x => x.No));
        Assert.Equal(61, Vn2000Meridians.Selectable.Count);
        Assert.Contains("973/2001/TT-TCĐC", Vn2000Meridians.Source);
    }

    [Fact]
    public void Tim_theo_ten_tinh_va_kiem_tham_so()
    {
        var r = Vn2000Meridians.Find("Hà Tĩnh");
        Assert.NotNull(r);
        Assert.Equal(105.5, r!.Decimal, 12);
        Assert.Null(Vn2000Meridians.Find("Tỉnh không có"));
        Assert.Null(Vn2000Meridians.Validate("Hà Tĩnh", 105.5, 0.9999));
        Assert.NotNull(Vn2000Meridians.Validate("Hà Tĩnh", 105.0, 0.9999));   // sai kinh tuyến
        Assert.NotNull(Vn2000Meridians.Validate("Hà Tĩnh", 105.5, 0.9996));   // sai k0
        Assert.NotNull(Vn2000Meridians.Validate("Tỉnh không có", 105.5, 0.9999));
    }

    [Fact]
    public void He_tuy_chinh_theo_tinh_chi_nhan_VN2000_FE500000()
    {
        Assert.Null(Vn2000Meridians.ValidateCustom("Hà Tĩnh", "VN-2000", 105.5, 0.9999, 500000, 0, 0));
        Assert.NotNull(Vn2000Meridians.ValidateCustom("Hà Tĩnh", "WGS84", 105.5, 0.9999, 500000, 0, 0));
        Assert.NotNull(Vn2000Meridians.ValidateCustom("Hà Tĩnh", "VN-2000", 105.5, 0.9999, 0, 500000, 0));
        Assert.NotNull(Vn2000Meridians.ValidateCustom("Hà Tĩnh", "VN-2000", 105.75, 0.9999, 500000, 0, 0));
    }

    [Fact]
    public void Ten_he_va_dong_bao_cao_ghi_ro_tinh_va_van_ban()
    {
        var r = Vn2000Meridians.Find("Lạng Sơn")!;
        var name = Vn2000Meridians.CrsName(r);
        Assert.Contains("Lạng Sơn", name);
        Assert.Contains("107°15′", name);
        Assert.Contains("973/2001/TT-TCĐC", name);
    }

    [Fact]
    public void Bao_cao_luoi_mat_bang_UTM3_ghi_tinh_da_chon()
    {
        PnPoint[] pts = [new("A", 2_300_000, 500_000), new("B", 2_300_150, 500_900)];
        PnDist[] d = [new("A", "C", 806.22277), new("B", "C", 763.21625)];
        PnAngle[] a = [new("B", "A", "C", 45.0)];
        var r = PlanNet.Adjust(pts, a, d, [], new PnOptions(Projection: "utm3"));
        var p = Vn2000Meridians.Find("Lạng Sơn")!;
        var doc = AitoGSM.Infrastructure.BaoCao.ToolReportBuilder.PlanNet(r, new AitoGSM.Infrastructure.BaoCao.PlanNetFormat(), "Thử", null, DateTimeOffset.UtcNow, null, p);
        var kv = doc.Sections.SelectMany(s => s.Blocks.OfType<AitoGSM.Infrastructure.BaoCao.KeyValueBlock>()).SelectMany(b => b.Rows).Select(x => x.Value).ToList();
        Assert.Contains(kv, v => v.Contains("UTM") && v.Contains("107°15′") && v.Contains("Lạng Sơn") && v.Contains("973/2001/TT-TCĐC"));
        // không chọn tỉnh → giữ nguyên dòng cũ, không tự ghi kinh tuyến trục
        var doc0 = AitoGSM.Infrastructure.BaoCao.ToolReportBuilder.PlanNet(r, new AitoGSM.Infrastructure.BaoCao.PlanNetFormat(), "Thử", null, DateTimeOffset.UtcNow, null);
        Assert.DoesNotContain(doc0.Sections.SelectMany(s => s.Blocks.OfType<AitoGSM.Infrastructure.BaoCao.KeyValueBlock>()).SelectMany(b => b.Rows), x => x.Value.Contains("973/2001"));
    }
}
