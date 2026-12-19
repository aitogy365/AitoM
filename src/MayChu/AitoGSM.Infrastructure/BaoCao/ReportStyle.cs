using System.Text.RegularExpressions;
using PdfSharp.Fonts;

namespace AitoGSM.Infrastructure.BaoCao;

/// <summary>
/// MỘT nơi cho diện mạo mọi báo cáo – theo chuẩn báo cáo AitoGrout V3 (services/report_style.py, bộ mẫu Rev02 chủ dự án duyệt 20/11/2026;
/// AitoGSM áp dụng theo QĐ chủ dự án 27/11/2026 "thống nhất phông + trình bày báo cáo giống AitoGrout"). PDF, Word, Excel đọc từ đây –
/// không bộ xuất nào tự đặt phông, cỡ, màu, lề.
/// Phông: Roboto Condensed (chữ) và Roboto Mono (số, thời gian, mã) – nhúng trong mã kèm giấy phép (Apache-2.0 / OFL-1.1), nhúng NGUYÊN tệp vào PDF.
/// </summary>
public static class ReportStyle
{
    public const string FamilyText = "Roboto Condensed", FamilyMono = "Roboto Mono";

    /// <summary>Cỡ chữ (pt).</summary>
    public const double Title = 18, Subtitle = 11, Heading = 12, Body = 11, Note = 9, Table = 9, Header = 8, Footer = 8, Chart = 9;

    /// <summary>Màu (hex không #): chữ, chữ phụ, navy đầu bảng, dòng xen kẽ, lưới bảng, dòng tổng, đỏ cảnh báo, chữ đầu bảng.</summary>
    public const string Ink = "111111", Muted = "444444", Navy = "1F3A52", Alt = "EEF2F6", Grid = "C8D1DB", Total = "E3E9F1", Red = "B00020", HeadText = "FFFFFF";

    /// <summary>Biểu đồ: đường số liệu, lưới (chính / phụ), trục.</summary>
    public const string ChartSeries = "2E5C82", ChartGrid = "E4E8EC", ChartMinor = "F1F3F5", ChartAxis = "222222";

    /// <summary>Khổ A4 dọc (cm): lề trái/phải 1,8; trên 2,0; dưới 1,8; chừa 1,5 cm cho chữ ký.</summary>
    public const double MarginLrCm = 1.8, MarginTopCm = 2.0, MarginBottomCm = 1.8, SignSpaceCm = 1.5;

    /// <summary>Khối ký cuối báo cáo (theo mẫu ký 2 bên của AitoGrout, đổi bên thi công thành đơn vị quan trắc).</summary>
    public static readonly string[] SignRoles = ["ĐƠN VỊ QUAN TRẮC", "TƯ VẤN GIÁM SÁT"];
    public const string SignLine = "Họ tên và chữ ký";
    public static string SignLineFor(bool en) => en ? "Full name and signature" : SignLine;
    /// <summary>Khối ký báo cáo Tools (không phải báo cáo quan trắc của dự án).</summary>
    public static readonly string[] SignRolesTool = ["NGƯỜI LẬP", "NGƯỜI KIỂM TRA"];
    public static readonly string[] SignRolesToolEn = ["PREPARED BY", "CHECKED BY"];
    public static readonly string[] SignRolesEn = ["MONITORING CONTRACTOR", "SUPERVISION CONSULTANT"];
    public static string[] RolesFor(ReportDocument d) => d.Signers ?? (d.Tool ? (d.En ? SignRolesToolEn : SignRolesTool)
        : d.Bilingual ? SignRoles.Zip(SignRolesEn, (v, e) => $"{v} / {e}").ToArray() : d.En ? SignRolesEn : SignRoles);
    /// <summary>Màu các chuỗi thêm trên biểu đồ (cam, xanh lá, tím – bảng màu AitoGrout).</summary>
    public static readonly string[] ChartExtra = ["C38321", "159447", "7A3FB0", "C64040"];

    public static double Pt(double cm) => cm / 2.54 * 72;
    /// <summary>twip (1/20 pt) cho Word.</summary>
    public static int Twip(double cm) => (int)Math.Round(cm / 2.54 * 1440);

    private static readonly Regex IdLike = new(@"^[0-9][0-9/:\-. ]*[0-9]$|^[A-Z0-9][A-Z0-9_\-.]*$", RegexOptions.Compiled);
    /// <summary>Ô kiểu mã / thời gian (vd. "27/11/2026 17:10", "PZ-01") → Roboto Mono, căn giữa – như kiểu ô Mono/Tm của AitoGrout.</summary>
    public static bool IsIdLike(string s) => s.Length is > 0 and <= 24 && IdLike.IsMatch(s);
}

/// <summary>Phông nhúng trong mã (Roboto Condensed + Roboto Mono, có dấu tiếng Việt) – không phụ thuộc phông của máy chủ.</summary>
internal sealed class EmbeddedFontResolver : IFontResolver
{
    private static readonly Lazy<EmbeddedFontResolver> Instance = new(() => new EmbeddedFontResolver());
    private static readonly object Gate = new();
    public static void Ensure()
    {
        lock (Gate) { if (GlobalFontSettings.FontResolver is not EmbeddedFontResolver) GlobalFontSettings.FontResolver = Instance.Value; }
    }
    public FontResolverInfo? ResolveTypeface(string familyName, bool bold, bool italic)
    {
        var mono = string.Equals(familyName, ReportStyle.FamilyMono, StringComparison.OrdinalIgnoreCase);
        return new((mono ? "RobotoMono" : "RobotoCondensed") + (bold ? "-Bold" : "-Regular"), false, italic); // nghiêng mô phỏng
    }
    public byte[]? GetFont(string faceName) => Bytes(faceName);

    public static byte[] Bytes(string faceName)
    {
        using var s = typeof(EmbeddedFontResolver).Assembly.GetManifestResourceStream($"Phong.{faceName}.ttf") ?? throw new InvalidOperationException($"Thiếu phông nhúng {faceName}");
        using var ms = new MemoryStream(); s.CopyTo(ms); return ms.ToArray();
    }
}
