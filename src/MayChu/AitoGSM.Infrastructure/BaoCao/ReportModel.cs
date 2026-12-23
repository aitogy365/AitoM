using System.Text.Json.Serialization;
using AitoGSM.Domain.Reporting;

namespace AitoGSM.Infrastructure.BaoCao;

public static class ReportSections
{
    public const string General = "THONG_TIN_CHUNG", Summary = "TONG_HOP", Charts = "BIEU_DO", Comments = "NHAN_XET", Alarms = "CANH_BAO",
        Devices = "THIET_BI", Detail = "SO_LIEU_CHI_TIET", Appendix = "PHU_LUC";
    public static readonly string[] Default = [General, Summary, Charts, Comments, Alarms];
    public static readonly string[] Optional = [Devices, Detail, Appendix];
    /// <summary>
    /// GD-v3 3.3 (hồ sơ v3 trang 32–34): thứ tự mục trong báo cáo theo 5 mục của ngăn «Lập báo cáo» – Tóm tắt và kết luận → Bảng giá trị theo cảm biến →
    /// Biểu đồ theo nhóm → Sự kiện vượt ngưỡng và xử lý → (Tình trạng thiết bị) → Phụ lục số liệu gốc → Phụ lục phương pháp.
    /// </summary>
    public static readonly string[] Order = [General, Comments, Summary, Charts, Alarms, Devices, Detail, Appendix];
    public static readonly Dictionary<string, string> Titles = new()
    {
        [General] = "Thông tin chung", [Summary] = "Bảng giá trị theo cảm biến", [Charts] = "Biểu đồ theo nhóm", [Comments] = "Tóm tắt và kết luận",
        [Alarms] = "Sự kiện vượt ngưỡng và xử lý", [Devices] = "Tình trạng thiết bị", [Detail] = "Phụ lục số liệu gốc", [Appendix] = "Phụ lục phương pháp",
    };
    public static readonly Dictionary<string, string> TitlesEn = new()
    {
        [General] = "General information", [Summary] = "Values by sensor", [Charts] = "Charts by group", [Comments] = "Summary and conclusions",
        [Alarms] = "Threshold events and handling", [Devices] = "Device status", [Detail] = "Appendix – original data", [Appendix] = "Appendix – methods",
    };
}

/// <summary>Một mẫu báo cáo quan trắc của dự án: mã, tên (vi/en), kỳ mặc định, mục mặc định; Signers = khối ký (null = mặc định 2 bên).</summary>
public sealed record ReportTemplateDef(string Code, string TitleVi, string TitleEn, string DefaultPeriod, string[] DefaultSections, string[]? SignersVi = null, string[]? SignersEn = null);

/// <summary>
/// GD-v3 3.3: mẫu báo cáo. «Báo cáo tổng hợp quan trắc» giữ nguyên (trang Báo cáo cũ, tệp đã phát hành); thêm 3 mẫu theo hồ sơ v3 –
/// định kỳ tháng / định kỳ quý / sự kiện – khối ký theo trình tự «Lập › Kiểm tra › Phê duyệt». Cùng bộ sinh nội dung, chỉ khác tên, kỳ mặc định, mục mặc định.
/// </summary>
public static class ReportTemplates
{
    public const string TongHop = "TONG_HOP_QUAN_TRAC", Thang = "DINH_KY_THANG", Quy = "DINH_KY_QUY", SuKien = "SU_KIEN";
    private static readonly string[] SignVi = ["NGƯỜI LẬP", "NGƯỜI KIỂM TRA", "NGƯỜI PHÊ DUYỆT"];
    private static readonly string[] SignEn = ["PREPARED BY", "CHECKED BY", "APPROVED BY"];
    private static readonly string[] V3Default = [ReportSections.General, ReportSections.Comments, ReportSections.Summary, ReportSections.Charts, ReportSections.Alarms];

    public static readonly ReportTemplateDef[] All =
    [
        new(TongHop, "Báo cáo tổng hợp quan trắc", "Monitoring summary report", "MONTH", ReportSections.Default),
        new(Thang, "Báo cáo quan trắc định kỳ (tháng)", "Periodic monitoring report (monthly)", "MONTH", V3Default, SignVi, SignEn),
        new(Quy, "Báo cáo quan trắc định kỳ (quý)", "Periodic monitoring report (quarterly)", "QUARTER", V3Default, SignVi, SignEn),
        new(SuKien, "Báo cáo sự kiện", "Event report", "CUSTOM", V3Default, SignVi, SignEn),
    ];

    public static ReportTemplateDef? Find(string? code) => All.FirstOrDefault(t => t.Code == code);
    /// <summary>Mẫu theo hồ sơ v3 (biểu đồ gộp theo nhóm đại lượng, khối ký 3 bước).</summary>
    public static bool IsV3(string code) => code is Thang or Quy or SuKien;
}

public static class SectionStatus
{
    public const string HasData = "CO_DU_LIEU", NoData = "KHONG_CO_DU_LIEU", Partial = "KHONG_DAY_DU", Unavailable = "KHONG_TRUY_CAP";
}

/// <summary>Yêu cầu lập báo cáo (ICD ReportRequest). Phạm vi: toàn bộ điểm (PointIds rỗng) hoặc danh sách điểm.</summary>
public sealed record ReportRequest(string Template, string PeriodType, DateOnly Anchor, DateOnly? To, List<Guid>? PointIds, List<string> Sections,
    string Level, bool ComparePrevious, DateTimeOffset? Cutoff, string? Language = null, // GD-5 (3.3): VI | EN | BI (song ngữ)
    int? DetailRows = null, string? DetailMode = null); // TR-06: số dòng + cách in «Số liệu chi tiết» (ReportDetail) – null = 1 000 dòng đầu kỳ

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(ParagraphBlock), "p")]
[JsonDerivedType(typeof(KeyValueBlock), "kv")]
[JsonDerivedType(typeof(TableBlock), "table")]
[JsonDerivedType(typeof(ChartBlock), "chart")]
[JsonDerivedType(typeof(PolarBlock), "polar")]
public abstract record Block;
/// <summary>Kind: normal | note (chú thích trung thực) | expert (cần chuyên gia đánh giá).</summary>
public sealed record ParagraphBlock(string Text, string Kind = "normal") : Block;
public sealed record KeyValueBlock(List<KeyValuePair<string, string>> Rows) : Block;
/// <summary>Ô: string hoặc số (double) – null là THIẾU, không phải 0 (REP-B5-010). Numeric = chỉ số cột kiểu số.</summary>
public sealed record TableBlock(string? Title, List<string> Columns, List<object?[]> Rows, List<int> Numeric, string? Note = null) : Block
{
    /// <summary>Màu nền từng ô (hex "RRGGBB", null = không tô) – bản đồ độ lệch kiểu Leica Cyclone 3DR (03/12/2026). Fill[i][j] ứng với Rows[i][j].</summary>
    public List<string?[]>? Fill { get; init; }
}
/// <summary>Chuỗi của đồ thị cực: Points = [góc (°), độ lệch (mm)].</summary>
public sealed record PolarSeries(string Label, List<double[]> Points);
/// <summary>
/// Đồ thị cực độ tròn kiểu Leica Cyclone 3DR (03/12/2026): vòng tham chiếu = độ lệch 0, độ lệch phóng đại theo bán kính, 0° ở trên, góc tăng theo chiều kim đồng hồ;
/// TolMm – vẽ hai vòng dung sai ±tol (nét đứt đỏ). PDF vẽ vector; Word/Excel dùng bảng số liệu đi kèm.
/// </summary>
public sealed record PolarBlock(string Title, string Unit, List<PolarSeries> Series, double? TolMm = null, string? Note = null) : Block;
public sealed record ChartPoint(DateTimeOffset T, double? V)
{
    /// <summary>Điểm biểu đồ trục X số (ChartBlock.XName): X lưu trong T dưới dạng mili-giây Unix = X·1000.</summary>
    public static ChartPoint Num(double x, double? v) => new(DateTimeOffset.FromUnixTimeMilliseconds((long)Math.Round(x * 1000)), v);
    public double X => T.ToUnixTimeMilliseconds() / 1000.0;
}
/// <summary>Chuỗi đã rút gọn giữ min/max theo ô thời gian; V=null đánh dấu ngắt (khoảng thiếu) – không nối qua.</summary>
public sealed record ChartBlock(string Title, string Unit, string SeriesLabel, List<ChartPoint> Points, string? Note = null) : Block
{
    /// <summary>Chuỗi thêm trên cùng trục (Tools 27/11/2026: số đo + đường mô hình / dự báo). Dashed = nét đứt (đường dự báo).</summary>
    public List<ChartExtraSeries> Extra { get; init; } = [];
    /// <summary>Tên trục Y (không kèm đơn vị); trống → dùng SeriesLabel.</summary>
    public string? YName { get; init; }
    /// <summary>Trục X là SỐ thay vì thời gian (API 653 – góc vị trí điểm, 28/11/2026): giá trị X = T.ToUnixTimeMilliseconds()/1000 (dùng ChartPoint.Num); XName = tên trục X.</summary>
    public string? XName { get; init; }
    /// <summary>Chuỗi chính chỉ vẽ điểm (chấm), không nối – như "cao độ đo" của Leica Cyclone 3DR.</summary>
    public bool Markers { get; init; }
    public bool NumericX => XName is not null;
}
public sealed record ChartExtraSeries(string Label, List<ChartPoint> Points, bool Dashed = false);

public sealed record ReportSection(string Id, string Title, string Status, List<Block> Blocks);

/// <summary>DataAsOf: thời điểm chốt dữ liệu – chỉ dùng số liệu đã lưu trước mốc này (xuất dùng lại mốc của xem trước để cùng số liệu).
/// Khác Period.CutoffUtc (cuối khoảng thời gian đo được tổng hợp = min(cuối kỳ, DataAsOf)).</summary>
public sealed record ReportDocument(string Template, string TemplateTitle, string ProjectCode, string ProjectName, string? CustomerName, ResolvedPeriod Period,
    DateTimeOffset DataAsOf, DateTimeOffset GeneratedAt, string Level, List<ReportSection> Sections, List<string> Warnings)
{
    /// <summary>Báo cáo của menu Tools (27/11/2026): bìa "Kết quả tính toán", chân trang Tools, khối ký Người lập / Người kiểm tra.</summary>
    public bool Tool { get; init; }
    /// <summary>Dòng giới thiệu (bậc vãng lai): in ở bìa và mọi chân trang.</summary>
    public string? Promo { get; init; }
    /// <summary>Khung báo cáo bằng tiếng Anh (chỉ báo cáo Tools – theo ngôn ngữ người dùng, 28/11/2026).</summary>
    public bool En { get; init; }
    /// <summary>Khối ký riêng (vd. lưới độ cao kiểu HHMaps: Người đo đạc / Người tính toán / Người kiểm tra); null = mặc định.</summary>
    public string[]? Signers { get; init; }
    /// <summary>Các mục nối tiếp nhau (không sang trang mới mỗi mục) – báo cáo dạng bảng tính toán như HHMaps.</summary>
    public bool Continuous { get; init; }
    /// <summary>GD-5 (3.3): báo cáo song ngữ – nhãn khung báo cáo «Việt / Anh».</summary>
    public bool Bilingual { get; init; }
    public string L(string vi, string en) => Bilingual ? (vi == en ? vi : $"{vi} / {en}") : En ? en : vi;
}
