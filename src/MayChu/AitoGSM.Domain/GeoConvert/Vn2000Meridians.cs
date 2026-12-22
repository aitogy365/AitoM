using System.Globalization;
using AitoGSM.Domain.Tools;

namespace AitoGSM.Domain.GeoConvert;

/// <summary>
/// Một dòng bảng kinh tuyến trục VN-2000 theo tỉnh (TL-24). Province giữ NGUYÊN VĂN tên trong Thông tư 973/2001/TT-TCĐC (tên tỉnh năm 2001 – chưa tách,
/// chưa nhập, chưa sắp xếp 2025); Verified = đã đối chiếu với ít nhất một nguồn độc lập; Check – ghi chú đối chiếu.
/// </summary>
public sealed record ProvinceMeridian(int No, string Province, int Degrees, int Minutes, bool Verified, string Check)
{
    /// <summary>Kinh tuyến trục (độ thập phân).</summary>
    public double Decimal => Degrees + Minutes / 60.0;
    /// <summary>Dạng độ–phút như văn bản: 105°30′.</summary>
    public string Dms => string.Create(CultureInfo.InvariantCulture, $"{Degrees}°{Minutes:00}′");
}

/// <summary>
/// TL-24 (22/12/2026): kinh tuyến trục hệ VN-2000 cho bản đồ địa chính từng tỉnh, thành phố – múi chiếu 3°, k0 = 0,9999 – theo Thông tư số 973/2001/TT-TCĐC
/// ngày 20/6/2001 của Tổng cục Địa chính, mục IV.1.c, Bảng 4 (61 tỉnh, thành phố năm 2001). Số liệu KHÔNG lấy từ trí nhớ: chép từ hai bản công bố toàn văn
/// Thông tư 973 (caselaw.vn, luatminhkhue.vn – trùng khớp cả 61 dòng) và đối chiếu từng dòng với Phụ lục số 02 Thông tư 25/2014/TT-BTNMT (60/61 dòng trùng;
/// dòng Hà Tây không có trong bảng 2014 vì tỉnh đã nhập vào Hà Nội năm 2008 – chỉ đối chiếu được giữa hai bản công bố Thông tư 973). Chi tiết nguồn, ngày truy cập
/// và kết quả từng dòng: mô tả PR TL-24. Không tự suy kinh tuyến trục cho tỉnh mới sau sắp xếp 2025 (34 tỉnh) – chưa có văn bản chính thức kiểm chứng được.
/// Kỹ sư trắc địa xác nhận: CHƯA.
/// </summary>
public static class Vn2000Meridians
{
    public const string Source = "Thông tư 973/2001/TT-TCĐC (Tổng cục Địa chính, 20/6/2001), mục IV.1.c, Bảng 4";
    public const string SourceEn = "Circular 973/2001/TT-TCĐC (General Department of Land Administration, 20 Jun 2001), section IV.1.c, Table 4";
    /// <summary>Hệ số tỷ lệ múi 3° (Thông tư 973, Phụ lục mục I.1: k0 = 0,9999 cho múi 3°).</summary>
    public const double ScaleFactor = 0.9999;
    public const double FalseEasting = 500000;
    public const double FalseNorthing = 0;

    private const string C2 = "Khớp: caselaw.vn = luatminhkhue.vn (TT 973) = Phụ lục 02 TT 25/2014/TT-BTNMT";
    private const string C1 = "Khớp: caselaw.vn = luatminhkhue.vn (TT 973); không có trong TT 25/2014 (tỉnh đã nhập vào Hà Nội 2008)";

    /// <summary>Bảng 4 – đúng thứ tự STT và tên tỉnh như văn bản.</summary>
    public static IReadOnlyList<ProvinceMeridian> All { get; } =
    [
        new(1, "Lai Châu", 103, 0, true, C2),
        new(2, "Sơn La", 104, 0, true, C2),
        new(3, "Kiên Giang", 104, 30, true, C2),
        new(4, "Cà Mau", 104, 30, true, C2),
        new(5, "Lào Cai", 104, 45, true, C2),
        new(6, "Yên Bái", 104, 45, true, C2),
        new(7, "Nghệ An", 104, 45, true, C2),
        new(8, "Phú Thọ", 104, 45, true, C2),
        new(9, "An Giang", 104, 45, true, C2),
        new(10, "Thanh Hoá", 105, 0, true, C2),
        new(11, "Vĩnh Phúc", 105, 0, true, C2),
        new(12, "Hà Tây", 105, 0, true, C1),
        new(13, "Đồng Tháp", 105, 0, true, C2),
        new(14, "Cần Thơ", 105, 0, true, C2),
        new(15, "Bạc Liêu", 105, 0, true, C2),
        new(16, "Hà Nội", 105, 0, true, C2),
        new(17, "Ninh Bình", 105, 0, true, C2),
        new(18, "Hà Nam", 105, 0, true, C2),
        new(19, "Hà Giang", 105, 30, true, C2),
        new(20, "Hải Dương", 105, 30, true, C2),
        new(21, "Hà Tĩnh", 105, 30, true, C2),
        new(22, "Bắc Ninh", 105, 30, true, C2),
        new(23, "Hưng Yên", 105, 30, true, C2),
        new(24, "Thái Bình", 105, 30, true, C2),
        new(25, "Nam Định", 105, 30, true, C2),
        new(26, "Tây Ninh", 105, 30, true, C2),
        new(27, "Vĩnh Long", 105, 30, true, C2),
        new(28, "Sóc Trăng", 105, 30, true, C2),
        new(29, "Trà Vinh", 105, 30, true, C2),
        new(30, "Cao Bằng", 105, 45, true, C2),
        new(31, "Long An", 105, 45, true, C2),
        new(32, "Tiền Giang", 105, 45, true, C2),
        new(33, "Bến Tre", 105, 45, true, C2),
        new(34, "Hải Phòng", 105, 45, true, C2),
        new(35, "TP. HCM", 105, 45, true, C2),
        new(36, "Bình Dương", 105, 45, true, C2),
        new(37, "Tuyên Quang", 106, 0, true, C2),
        new(38, "Hoà Bình", 106, 0, true, C2),
        new(39, "Quảng Bình", 106, 0, true, C2),
        new(40, "Quảng Trị", 106, 15, true, C2),
        new(41, "Bình Phước", 106, 15, true, C2),
        new(42, "Bắc Kạn", 106, 30, true, C2),
        new(43, "Thái Nguyên", 106, 30, true, C2),
        new(44, "Bắc Giang", 107, 0, true, C2),
        new(45, "TT-Huế", 107, 0, true, C2),
        new(46, "Lạng Sơn", 107, 15, true, C2),
        new(47, "Kon Tum", 107, 30, true, C2),
        new(48, "Quảng Ninh", 107, 45, true, C2),
        new(49, "Đồng Nai", 107, 45, true, C2),
        new(50, "BR_Vũng Tầu", 107, 45, true, C2),
        new(51, "Quảng Nam", 107, 45, true, C2),
        new(52, "Lâm Đồng", 107, 45, true, C2),
        new(53, "Đà Nẵng", 107, 45, true, C2),
        new(54, "Quảng Ngãi", 108, 0, true, C2),
        new(55, "Ninh Thuận", 108, 15, true, C2),
        new(56, "Khánh Hoà", 108, 15, true, C2),
        new(57, "Bình Định", 108, 15, true, C2),
        new(58, "Đắc Lắc", 108, 30, true, C2),
        new(59, "Phú Yên", 108, 30, true, C2),
        new(60, "Gia Lai", 108, 30, true, C2),
        new(61, "Bình Thuận", 108, 30, true, C2),
    ];

    /// <summary>Dòng được phép chọn trên giao diện – chỉ dòng đã đối chiếu; dòng «chưa xác minh» (nếu có) buộc người dùng nhập tay.</summary>
    public static IReadOnlyList<ProvinceMeridian> Selectable { get; } = [.. All.Where(x => x.Verified)];

    public static ProvinceMeridian? Find(string? province) =>
        string.IsNullOrWhiteSpace(province) ? null : All.FirstOrDefault(x => string.Equals(x.Province, province.Trim().Normalize(), StringComparison.Ordinal));

    /// <summary>Kiểm tham số khai theo tỉnh: tỉnh có trong bảng và đã xác minh, kinh tuyến trục và k0 đúng bảng. Trả null khi hợp lệ, ngược lại thông điệp lỗi (Lx).</summary>
    public static string? Validate(string? province, double centralMeridian, double scaleFactor)
    {
        var p = Find(province);
        if (p is null) return Lx.T($"«{province}» không có trong bảng kinh tuyến trục ({Source}).", $"“{province}” is not in the central meridian table ({SourceEn}).");
        if (!p.Verified) return Lx.T($"Kinh tuyến trục của {p.Province} chưa xác minh – nhập tay.", $"The central meridian of {p.Province} is unverified – enter it manually.");
        if (Math.Abs(centralMeridian - p.Decimal) > 1e-9)
            return Lx.T($"Kinh tuyến trục {centralMeridian.ToString(CultureInfo.InvariantCulture)}° không khớp bảng: {p.Province} = {p.Dms}.",
                $"Central meridian {centralMeridian.ToString(CultureInfo.InvariantCulture)}° does not match the table: {p.Province} = {p.Dms}.");
        if (Math.Abs(scaleFactor - ScaleFactor) > 1e-12)
            return Lx.T($"Bảng kinh tuyến trục theo tỉnh dùng múi 3°, k0 = 0,9999 (đang khai {scaleFactor.ToString(CultureInfo.InvariantCulture)}).",
                $"The provincial central meridian table uses the 3° zone, k0 = 0.9999 (declared {scaleFactor.ToString(CultureInfo.InvariantCulture)}).");
        return null;
    }

    /// <summary>Kiểm hệ tùy chỉnh khai theo tỉnh (GeoConvert): chỉ datum VN-2000, FE 500 000, FN 0, vĩ tuyến gốc 0°, rồi kiểm L0/k0 theo bảng.</summary>
    public static string? ValidateCustom(string? province, string? baseDatum, double centralMeridian, double scaleFactor, double falseEasting, double falseNorthing, double latitudeOrigin)
    {
        if (baseDatum != "VN-2000" || falseEasting != FalseEasting || falseNorthing != FalseNorthing || latitudeOrigin != 0)
            return Lx.T("Bảng kinh tuyến trục theo tỉnh chỉ dùng cho VN-2000 (False Easting 500 000, False Northing 0, vĩ tuyến gốc 0°).",
                "The provincial central meridian table applies only to VN-2000 (False Easting 500,000, False Northing 0, latitude of origin 0°).");
        return Validate(province, centralMeridian, scaleFactor);
    }

    /// <summary>Tên hệ hiển thị ở kết quả / báo cáo: «VN-2000 / TM-3 L0 = 105°30′ – Hà Tĩnh (TT 973/2001/TT-TCĐC)».</summary>
    public static string CrsName(ProvinceMeridian p) => $"VN-2000 / TM-3 L0 = {p.Dms} – {p.Province} (TT 973/2001/TT-TCĐC)";

    /// <summary>Dòng ghi trong báo cáo bình sai: kinh tuyến trục + tỉnh + văn bản.</summary>
    public static string ReportLine(ProvinceMeridian p) =>
        Lx.T($"kinh tuyến trục L0 = {p.Dms} – {p.Province} ({Source})", $"central meridian L0 = {p.Dms} – {p.Province} ({SourceEn})");
}
