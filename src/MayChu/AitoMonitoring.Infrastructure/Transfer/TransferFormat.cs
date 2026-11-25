using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AitoMonitoring.Infrastructure.Transfer;

/// <summary>Một bản ghi gửi đi: một giá trị của một thông số tại một trạm.</summary>
public sealed record TransferRecord(string StationCode, string ParameterCode, double Value, string Unit, DateTimeOffset MeasuredAt, string DeviceStatus);

/// <summary>Một tệp/gói tin dựng xong để gửi.</summary>
public sealed record TransferPayload(string FileName, string ContentType, byte[] Content);

public static class TransferFormats
{
    public const string Ftp01 = "TT17_FTP_01", Ftp02 = "TT17_FTP_02", Ftp03 = "TT17_FTP_03", Json = "TT17_JSON", Csv = "CSV";
    public static readonly string[] All = [Ftp01, Ftp02, Ftp03, Json, Csv];
    public static readonly string[] Protocols = ["FTP", "FTPS", "SFTP", "HTTPS", "EMAIL"];

    /// <summary>Trạng thái thiết bị đo (Phụ lục III, bảng (*2)): 00 đang đo, 01 hiệu chuẩn, 02 báo lỗi thiết bị.</summary>
    public const string Measuring = "00", Calibrating = "01", DeviceError = "02";

    /// <summary>Giờ Việt Nam GMT+7 (Phụ lục III I.2.c) – cố định, không theo múi giờ dự án.</summary>
    public static readonly TimeSpan Vn = TimeSpan.FromHours(7);

    /// <summary>yyyyMMddHHmmss theo GMT+7 (Phụ lục III, (*1)).</summary>
    public static string Time(DateTimeOffset t) => t.ToOffset(Vn).ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);

    /// <summary>Giá trị đo: số thực, dấu chấm, 3 chữ số thập phân (quy ước hiển thị toàn hệ thống 25/11).</summary>
    public static string Value(double v) => v.ToString("0.000", CultureInfo.InvariantCulture);

    /// <summary>
    /// Danh mục ký hiệu tỉnh (*3) – TT 17/2021/TT-BTNMT Phụ lục III (nguyên văn, 63 tỉnh trước sắp xếp 2025). Ô nhập vẫn cho gõ tự do vì cơ quan có thể cấp ký hiệu mới.
    /// </summary>
    public static readonly (string Name, string Code)[] Provinces =
    [
        ("An Giang", "AG"), ("Bắc Cạn", "BC"), ("Bình Dương", "BD"), ("Bình Định", "BDD"), ("Bắc Giang", "BG"), ("Bạc Liêu", "BL"), ("Bắc Ninh", "BN"),
        ("Bình Phước", "BP"), ("Bến Tre", "BT"), ("Bình Thuận", "BTh"), ("Bà Rịa-Vũng Tàu", "BV"), ("Cao Bằng", "CB"), ("Cà Mau", "CM"), ("Cần Thơ", "CT"),
        ("Đà Nẵng", "DNa"), ("Đắc Lắc", "DL"), ("Đắc Nông", "DNo"), ("Điện Biên", "DB"), ("Đồng Nai", "DN"), ("Đồng Tháp", "DT"), ("Gia Lai", "GL"),
        ("Hà Giang", "HG"), ("Hà Nam", "HNa"), ("Hà Nội", "HN"), ("Hà Tĩnh", "HT"), ("Hải Dương", "HD"), ("Hải Phòng", "HP"), ("Hậu Giang", "HGi"),
        ("Hòa Bình", "HB"), ("Hưng Yên", "HY"), ("Kiên Giang", "KG"), ("Khánh Hòa", "KH"), ("Kon Tum", "KT"), ("Lai Châu", "LC"), ("Lâm Đồng", "LD"),
        ("Lạng Sơn", "LS"), ("Lào Cai", "LCa"), ("Long An", "LA"), ("Nam Định", "ND"), ("Nghệ An", "NA"), ("Ninh Bình", "NB"), ("Ninh Thuận", "NT"),
        ("Phú Thọ", "PT"), ("Phú Yên", "PY"), ("Quảng Bình", "QB"), ("Quảng Nam", "QNa"), ("Quảng Ngãi", "QNg"), ("Quảng Ninh", "QN"), ("Quảng Trị", "QT"),
        ("Tp. Hồ Chí Minh", "HCM"), ("Sơn La", "SL"), ("Sóc Trăng", "ST"), ("Tây Ninh", "TN"), ("Thái Bình", "TB"), ("Thái Nguyên", "TNg"), ("Thanh Hóa", "TH"),
        ("Thừa Thiên Huế", "TTH"), ("Tiền Giang", "TG"), ("Tuyên Quang", "TQ"), ("Trà Vinh", "TV"), ("Vĩnh Long", "VL"), ("Vĩnh Phúc", "VP"), ("Yên Bái", "YB"),
    ];

    /// <summary>Ký hiệu trạm/thông số theo bảng (*4) Phụ lục III – gợi ý chọn nhanh.</summary>
    public static readonly (string Station, string Parameter, string Label)[] Stations =
    [
        ("THUONGLUU", "MUCNUOC", "Hồ chứa phát điện – mực nước hồ thượng lưu"),
        ("HALUU", "MUCNUOC", "Hồ chứa phát điện – mực nước hạ lưu"),
        ("DCTT", "LUULUONG", "Lưu lượng xả duy trì dòng chảy tối thiểu"),
        ("NHAMAY", "LUULUONG", "Lưu lượng xả qua nhà máy"),
        ("QUATRAN", "LUULUONG", "Lưu lượng xả qua tràn"),
        ("HM", "MUCNUOC", "Hồ chứa nông nghiệp/mục đích khác – mực nước hồ"),
        ("HMKT", "LUULUONG", "Lưu lượng khai thác (hạng mục khai thác)"),
        ("HM", "LUULUONG", "Cống, trạm bơm – lưu lượng khai thác"),
        ("QUANTRAC", "", "Chất lượng nước – thông số theo giấy phép"),
        ("KH", "LUULUONG", "Nước dưới đất – lưu lượng khai thác (KH = số hiệu giếng)"),
        ("KH", "MUCNUOC", "Nước dưới đất – mực nước giếng khai thác/quan trắc"),
    ];

    /// <summary>Ký hiệu viết liền không dấu (chữ, số, gạch dưới), tối đa <paramref name="max"/> ký tự.</summary>
    public static bool IsCode(string? s, int max = 16) =>
        !string.IsNullOrEmpty(s) && s.Length <= max && s.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');

    /// <summary>
    /// Dựng tệp/gói tin theo định dạng. Tên tệp đúng Phụ lục III II.5:
    ///  FTP_01: MaTinh_KyHieuCongTrinh_KyHieuTram_ThongSoDo_ThoiGianGui.txt – dòng: thời gian đo, giá trị, đơn vị, trạng thái;
    ///  FTP_02: MaTinh_KyHieuCongTrinh_KyHieuTram_ThoiGianGui.txt – dòng: thông số, giá trị, đơn vị, thời gian đo, trạng thái;
    ///  FTP_03: MaTinh_KyHieuCongTrinh_ThoiGianGui.txt – dòng: ký hiệu trạm, thông số, giá trị, đơn vị, thời gian đo, trạng thái.
    /// TT17_JSON: tên trường theo Phụ lục III II.4 (GiaTriDo kiểu Double, còn lại chuỗi) – CẤU TRÚC GÓI CHỜ ĐỐI CHIẾU tài liệu kết nối cơ quan cấp
    /// (hình minh họa JSON trong văn bản không đọc được; TT 64/2025 thay TT 17/2021).
    /// </summary>
    public static List<TransferPayload> Build(string format, string province, string facility, IReadOnlyList<TransferRecord> records, DateTimeOffset sentAt, string separator)
    {
        var sep = separator == "COMMA" ? "," : "\t";
        var ts = Time(sentAt);
        var ordered = records.OrderBy(r => r.MeasuredAt).ThenBy(r => r.StationCode, StringComparer.Ordinal).ThenBy(r => r.ParameterCode, StringComparer.Ordinal).ToList();
        string Line(params string[] f) => string.Join(sep, f);
        TransferPayload Txt(string name, IEnumerable<string> lines) =>
            new(name, "text/plain", Encoding.UTF8.GetBytes(string.Join("\r\n", lines) + "\r\n"));

        switch (format)
        {
            case Ftp01:
                return ordered.GroupBy(r => (r.StationCode, r.ParameterCode)).Select(g =>
                    Txt($"{province}_{facility}_{g.Key.StationCode}_{g.Key.ParameterCode}_{ts}.txt",
                        g.Select(r => Line(Time(r.MeasuredAt), Value(r.Value), r.Unit, r.DeviceStatus)))).ToList();
            case Ftp02:
                return ordered.GroupBy(r => r.StationCode).Select(g =>
                    Txt($"{province}_{facility}_{g.Key}_{ts}.txt",
                        g.Select(r => Line(r.ParameterCode, Value(r.Value), r.Unit, Time(r.MeasuredAt), r.DeviceStatus)))).ToList();
            case Ftp03:
                return [Txt($"{province}_{facility}_{ts}.txt",
                    ordered.Select(r => Line(r.StationCode, r.ParameterCode, Value(r.Value), r.Unit, Time(r.MeasuredAt), r.DeviceStatus)))];
            case Csv:
                return [new($"{province}_{facility}_{ts}.csv", "text/csv",
                    Encoding.UTF8.GetBytes("KyHieuTram,ThongSoDo,GiaTriDo,DonViTinh,ThoiGianDo,TrangThaiThietBi\r\n" +
                        string.Concat(ordered.Select(r => $"{r.StationCode},{r.ParameterCode},{Value(r.Value)},{r.Unit},{Time(r.MeasuredAt)},{r.DeviceStatus}\r\n"))))];
            case Json:
            {
                var arr = new JsonArray();
                foreach (var r in ordered)
                    arr.Add(new JsonObject
                    {
                        ["KyHieuTram"] = r.StationCode, ["ThongSoDo"] = r.ParameterCode, ["GiaTriDo"] = Math.Round(r.Value, 3),
                        ["DonViTinh"] = r.Unit, ["ThoiGianDo"] = Time(r.MeasuredAt), ["TrangThaiThietBi"] = r.DeviceStatus,
                    });
                var doc = new JsonObject { ["MaTinh"] = province, ["KyHieuCongTrinh"] = facility, ["ThoiGianGui"] = ts, ["DuLieu"] = arr };
                return [new($"{province}_{facility}_{ts}.json", "application/json", Encoding.UTF8.GetBytes(doc.ToJsonString(new JsonSerializerOptions { WriteIndented = false })))];
            }
            default: throw new ArgumentException($"Định dạng không hỗ trợ: {format}");
        }
    }

    /// <summary>Trạng thái thiết bị từ chất lượng số đo: INVALID → 02 (báo lỗi thiết bị); còn lại → 00 (đang đo).</summary>
    public static string StatusFromQuality(string? quality) => quality is "INVALID" ? DeviceError : Measuring;
}
