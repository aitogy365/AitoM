using System.IO.Compression;
using System.Text.RegularExpressions;

namespace AitoGSM.Domain.CongKhai;

/// <summary>
/// WEB-05 (AITOGY-GSM-WEB-R01): khách liên hệ từ trang công khai /lien-he (biểu mẫu «Đặt lịch xem trình diễn» và «Gửi danh sách thiết bị /
/// nhận báo giá»). Logic thuần: kiểm tra trường + độ dài, nhận dạng tệp đính kèm theo NỘI DUNG (không theo tên), mẫu câu thông báo cố định
/// (không do AI sinh).
/// </summary>
public static partial class KhachLienHe
{
    /// <summary>Nhu cầu (enum API): trinh-dien | bao-gia | thiet-bi | khac.</summary>
    public static readonly IReadOnlyDictionary<string, string> NhuCau = new Dictionary<string, string>
    {
        ["trinh-dien"] = "Đặt lịch xem trình diễn", ["bao-gia"] = "Nhận báo giá dịch vụ", ["thiet-bi"] = "Gửi danh sách thiết bị", ["khac"] = "Khác",
    };

    /// <summary>Công trình quan tâm (biểu mẫu «Đặt lịch xem trình diễn», mục 5.4): đập/hồ chứa, nền đắp, bồn chứa, khác.</summary>
    public static readonly IReadOnlySet<string> CongTrinh = new HashSet<string> { "dap-ho-chua", "nen-dap", "bon-chua", "khac" };

    /// <summary>Tệp đính kèm tối đa 5 MB (.xlsx .pdf .png .jpg).</summary>
    public const long TepToiDa = 5 * 1024 * 1024;

    public sealed record DuLieu(string? HoTen, string? SoDienThoai, string? Email, string? DonVi, string? NhuCau, string? CongTrinh,
        string? ThoiGianMongMuon, string? LoiNhan, bool DongY);

    public sealed record Loi(string Truong, string ThongDiep);

    [GeneratedRegex(@"^\+?[0-9 .()\-]{8,20}$")]
    private static partial Regex SdtRx();
    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailRx();

    public static IReadOnlyList<Loi> KiemTra(DuLieu d)
    {
        var loi = new List<Loi>();
        void DoDai(string truong, string? v, int max) { if (v is { Length: > 0 } && v.Length > max) loi.Add(new(truong, $"Tối đa {max} ký tự")); }

        if (string.IsNullOrWhiteSpace(d.HoTen)) loi.Add(new("ho_ten", "Bắt buộc"));
        DoDai("ho_ten", d.HoTen, 120);
        var sdt = d.SoDienThoai?.Trim();
        if (string.IsNullOrEmpty(sdt)) loi.Add(new("so_dien_thoai", "Bắt buộc"));
        else if (!SdtRx().IsMatch(sdt) || sdt.Count(char.IsAsciiDigit) < 8) loi.Add(new("so_dien_thoai", "Số điện thoại không hợp lệ"));
        if (!string.IsNullOrWhiteSpace(d.Email) && (d.Email.Length > 200 || !EmailRx().IsMatch(d.Email.Trim()))) loi.Add(new("email", "Email không hợp lệ"));
        DoDai("don_vi", d.DonVi, 200);
        if (!string.IsNullOrEmpty(d.NhuCau) && !NhuCau.ContainsKey(d.NhuCau)) loi.Add(new("nhu_cau", "Nhu cầu không hợp lệ"));
        if (!string.IsNullOrEmpty(d.CongTrinh) && !CongTrinh.Contains(d.CongTrinh)) loi.Add(new("cong_trinh", "Công trình không hợp lệ"));
        DoDai("thoi_gian_mong_muon", d.ThoiGianMongMuon, 100);
        DoDai("loi_nhan", d.LoiNhan, 2000);
        if (!d.DongY) loi.Add(new("dong_y", "Cần đồng ý cho AITOGY lưu và dùng thông tin để liên hệ tư vấn"));
        return loi;
    }

    /// <summary>
    /// Nhận dạng tệp theo chữ ký nội dung: PDF (%PDF-), PNG, JPEG, XLSX (ZIP OOXML có xl/workbook.xml). Khác → null (từ chối).
    /// Tên tệp người dùng gửi KHÔNG được dùng để quyết định loại.
    /// </summary>
    public static string? LoaiTep(ReadOnlySpan<byte> b)
    {
        if (b.Length >= 5 && b[..5].SequenceEqual("%PDF-"u8)) return "pdf";
        if (b.Length >= 8 && b[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return "png";
        if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return "jpg";
        if (b.Length >= 4 && b[..4].SequenceEqual("PK\x03\x04"u8))
        {
            try
            {
                using var z = new ZipArchive(new MemoryStream(b.ToArray(), false), ZipArchiveMode.Read);
                var ten = z.Entries.Select(e => e.FullName).ToHashSet(StringComparer.Ordinal);
                return ten.Contains("[Content_Types].xml") && ten.Contains("xl/workbook.xml") ? "xlsx" : null;
            }
            catch (InvalidDataException) { return null; }
        }
        return null;
    }

    /// <summary>Mẫu câu thông báo cố định (Email + Telegram): nhu cầu, tên, SĐT, mã video nguồn (utm_content).</summary>
    public static (string TieuDe, string NoiDung) MauThongBao(string? nhuCau, string hoTen, string soDienThoai, string? maVideo, string? email, string? donVi, Guid leadId)
    {
        var nc = nhuCau is not null && NhuCau.TryGetValue(nhuCau, out var n) ? n : NhuCau["khac"];
        var dong = new List<string>
        {
            $"Nhu cầu: {nc}", $"Họ tên: {hoTen}", $"Số điện thoại: {soDienThoai}",
            $"Mã video nguồn: {(string.IsNullOrWhiteSpace(maVideo) ? "(không có)" : maVideo)}",
        };
        if (!string.IsNullOrWhiteSpace(email)) dong.Add($"Email: {email}");
        if (!string.IsNullOrWhiteSpace(donVi)) dong.Add($"Đơn vị: {donVi}");
        dong.Add($"Mã tiếp nhận: {leadId}");
        return ($"[AitoGSM] Khách liên hệ – {nc}", string.Join('\n', dong));
    }
}
