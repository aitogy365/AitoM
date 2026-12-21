using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AitoGSM.Contracts.Edge;
using AitoGSM.Contracts.Ingestion;

namespace AitoGSM.GiaLap;

/// <summary>QM-15: tham số bộ thử tải. Mặc định 1000 cảm biến × 3 kênh (Hz, °C thô + giá trị kỹ thuật máy chủ tính), 100 gateway, đo mỗi 1 phút.</summary>
public sealed record ThuTaiCauHinh(int CamBien = 1000, int KenhMoiCamBien = 3, int Gateway = 100, int ChuKyPhut = 1)
{
    public static readonly int[] ChuKyChoPhep = [1, 5, 10, 15, 30, 60];
    /// <summary>Huasi DCT20S có 16 kênh dây rung.</summary>
    public const int KenhMoiGateway = 16;

    public TimeSpan ChuKy => TimeSpan.FromMinutes(ChuKyPhut);

    public IReadOnlyList<string> Loi()
    {
        var e = new List<string>();
        if (CamBien is < 1 or > 20000) e.Add("Số cảm biến 1–20 000.");
        if (KenhMoiCamBien is < 1 or > 8) e.Add("Số kênh/cảm biến 1–8.");
        if (Gateway < 1 || Gateway > CamBien) e.Add("Số gateway 1 … số cảm biến.");
        else if ((CamBien + Gateway - 1) / Gateway > KenhMoiGateway) e.Add($"Mỗi gateway tối đa {KenhMoiGateway} cảm biến (DCT20S 16 kênh) – tăng số gateway.");
        if (!ChuKyChoPhep.Contains(ChuKyPhut)) e.Add("Chu kỳ đo chỉ 1, 5, 10, 15, 30 hoặc 60 phút.");
        return e;
    }
}

public enum ThuTaiLoai { TanSo, NhietDo, GiaTri }

/// <summary>Một chuỗi số đọc thô (một nguồn tín hiệu → một phép đo) mà bộ thử tải gửi lên – lấy từ cấu hình máy thu thập của máy chủ, hoặc tự sinh khi chạy khô.</summary>
public sealed record ThuTaiDong(Guid SignalSourceId, Guid MeasurementId, Guid SourceIdentityId, Guid ProjectId, Guid? ChannelId, Guid? DataloggerId, int? MappingRevision,
    string DonVi, int CamBien, ThuTaiLoai Loai, int Gateway, string MaPhepDo);

/// <summary>
/// QM-15 – bộ sinh số liệu thử tải (logic thuần, có test đơn vị). Cảm biến TT-0001 … TT-N, cảm biến dây rung Geokon 4500 (công thức tuyến tính) trên gateway
/// DCT20S ảo GLTT0000000001 …; giá trị XÁC ĐỊNH theo (cảm biến, thời điểm) nên gửi lại cho đúng cùng bản tin → máy chủ nhận là trùng, không ghi hai lần.
/// Cảm biến cảnh báo (mỗi 100 cảm biến một, số thứ tự tận cùng 50) vượt ngưỡng ĐỎ trong 5 phút đầu mỗi cửa sổ phút 20–24 hằng giờ (giờ Việt Nam) – dùng đo
/// độ trễ «đo → cảnh báo». CHỈ cho dự án mã GIALAP…; CHẶN máy chủ *.aitogy.vn khi thiếu cờ --cho-phep-may-chu-that.
/// </summary>
public static class ThuTaiModel
{
    public const string ProjectCode = "GIALAP-THU-TAI";
    public const string ProjectName = "GIẢ LẬP – Thử tải 1000 cảm biến (QM-15)";
    /// <summary>Tên máy thu thập ảo mà bộ thử tải đăng ký (gói nhập dự án gán các gateway vào máy này).</summary>
    public const string MachineHost = "THU-TAI-GIALAP";
    public const string CoChoPhep = "--cho-phep-may-chu-that";
    /// <summary>Tên miền thật (VPS kiểm thử / chính thức) – chặn nếu thiếu cờ.</summary>
    public static readonly string[] TenMienThat = ["aitogy.vn"];
    public const int SoKyTuMaPhepDo = 16;

    // Hệ số tờ hiệu chuẩn tiêu biểu (Geokon 4500S, như GIALAP-DAP-DAT): P = G·(R1 − R0) + K·(T1 − T0), R = Hz²/1000.
    public const double HeSoG = -0.155, HeSoK = 0.12, T0 = 25;
    public const double NguongVang = 30, NguongCam = 40, NguongDo = 50, ApLucVuot = 62;
    private static readonly TimeSpan GioVn = TimeSpan.FromHours(7);

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    // ======================================================================= mã ổn định
    public static string TenCamBien(int i) => $"TT-{i:0000}";
    public static string SerialGateway(int g) => $"GLTT{g:0000000000}";
    public static string TenGateway(int g) => $"TT-GW-{g:000}";

    /// <summary>Số thứ tự cảm biến từ tên «TT-0037» hoặc mã phép đo «TT-0037-F»; không phải cảm biến thử tải → null.</summary>
    public static int? SoCamBien(string? ma)
    {
        if (ma is null || !ma.StartsWith("TT-", StringComparison.Ordinal) || ma.Length < 7) return null;
        var end = ma.IndexOf('-', 3);
        var s = end < 0 ? ma[3..] : ma[3..end];
        return s.Length == 4 && int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : null;
    }

    public static int? SoGateway(string? serial) =>
        serial is { Length: 14 } && serial.StartsWith("GLTT", StringComparison.Ordinal)
        && int.TryParse(serial[4..], NumberStyles.None, CultureInfo.InvariantCulture, out var g) && g > 0 ? g : null;

    /// <summary>Gateway của cảm biến: chia khối liền nhau, đều nhau (1000/100 → TT-0001…0010 trên gateway 1).</summary>
    public static int GatewayCua(int camBien, ThuTaiCauHinh c) => (int)((long)(camBien - 1) * c.Gateway / c.CamBien) + 1;

    public static bool LaCamBienCanhBao(int camBien) => camBien % 100 == 50;

    public static bool LaDuAnGiaLap(string? code) => code is not null && code.StartsWith("GIALAP", StringComparison.OrdinalIgnoreCase);

    /// <summary>Kiểm đích: máy chủ thật (*.aitogy.vn) bị chặn nếu thiếu cờ xác nhận. Trả null = được chạy.</summary>
    public static string? KiemTraDich(Uri mayChu, bool choPhepMayChuThat)
    {
        var host = mayChu.Host.TrimEnd('.').ToLowerInvariant();
        var that = TenMienThat.Any(d => host == d || host.EndsWith("." + d, StringComparison.Ordinal));
        if (!that || choPhepMayChuThat) return null;
        return $"Từ chối chạy thử tải vào máy chủ thật {mayChu.Host}. Chỉ chạy khi chủ dự án cho phép RÕ RÀNG cho LẦN NÀY, rồi thêm cờ {CoChoPhep}. "
            + "Mặc định dùng http://localhost:8080 (hoặc AITO_THU_TAI_MAY_CHU).";
    }

    public static Guid MaXacDinh(string key)
    {
        var h = SHA256.HashData(Encoding.UTF8.GetBytes("aito-thu-tai/" + key));
        h[6] = (byte)((h[6] & 0x0F) | 0x50); // phiên bản 5 (băm)
        h[8] = (byte)((h[8] & 0x3F) | 0x80); // biến thể RFC 4122
        return new Guid(h.AsSpan(0, 16), bigEndian: true);
    }

    // ======================================================================= thời gian
    public static DateTimeOffset LamTronLen(DateTimeOffset t, TimeSpan chuKy)
    {
        var u = t.UtcTicks;
        var r = u % chuKy.Ticks;
        return new DateTimeOffset(r == 0 ? u : u - r + chuKy.Ticks, TimeSpan.Zero);
    }

    public static DateTimeOffset LamTronXuong(DateTimeOffset t, TimeSpan chuKy) => new(t.UtcTicks - t.UtcTicks % chuKy.Ticks, TimeSpan.Zero);

    /// <summary>Mốc đo trong [from, to): đúng mốc chu kỳ (UTC; giờ Việt Nam cũng tròn vì +7 giờ chia hết mọi chu kỳ cho phép).</summary>
    public static IEnumerable<DateTimeOffset> MocDo(DateTimeOffset from, DateTimeOffset to, TimeSpan chuKy)
    {
        for (var t = LamTronLen(from, chuKy); t < to; t += chuKy) yield return t;
    }

    public static long SoMau(ThuTaiCauHinh c, long soMoc) => soMoc * c.CamBien * c.KenhMoiCamBien;

    // ======================================================================= giá trị
    private static double Ngay(DateTimeOffset t) => (t.ToOffset(GioVn).TimeOfDay.TotalHours) / 24.0;

    public static bool TrongCuaSoCanhBao(DateTimeOffset t) => t.ToOffset(GioVn).Minute is >= 20 and < 25;

    /// <summary>Áp lực mục tiêu (kPa). Cảm biến thường 3–17 kPa (không bao giờ tới vàng 30); cảm biến cảnh báo 62 kPa (&gt; đỏ 50) trong cửa sổ.</summary>
    public static double ApLucKpa(int camBien, DateTimeOffset t) =>
        LaCamBienCanhBao(camBien) && TrongCuaSoCanhBao(t) ? ApLucVuot : 5 + camBien % 10 + 2 * Math.Sin(2 * Math.PI * Ngay(t) + camBien);

    public static double SoDocZero(int camBien) => 8800 + 7 * (camBien % 40);

    public static double NhietDo(int camBien, DateTimeOffset t) =>
        Math.Round(T0 + 3 * Math.Sin(2 * Math.PI * (Ngay(t) - 0.375)) + 0.5 * Math.Sin(camBien), 1, MidpointRounding.AwayFromZero);

    /// <summary>Tần số (Hz, làm tròn 0,1 như thiết bị) cho ra đúng áp lực mục tiêu với nhiệt độ đã gửi.</summary>
    public static double TanSo(int camBien, DateTimeOffset t)
    {
        var r1 = SoDocZero(camBien) + (ApLucKpa(camBien, t) - HeSoK * (NhietDo(camBien, t) - T0)) / HeSoG;
        return Math.Round(Math.Sqrt(1000 * r1), 1, MidpointRounding.AwayFromZero);
    }

    /// <summary>Công thức thuận (đáp án độc lập, không dùng mã máy chủ).</summary>
    public static double ApLucTuSoDoc(int camBien, double hz, double tc) => HeSoG * (hz * hz / 1000 - SoDocZero(camBien)) + HeSoK * (tc - T0);

    public static double GiaTri(ThuTaiDong d, DateTimeOffset t) => d.Loai switch
    {
        ThuTaiLoai.TanSo => TanSo(d.CamBien, t),
        ThuTaiLoai.NhietDo => NhietDo(d.CamBien, t),
        _ => Math.Round(ApLucKpa(d.CamBien, t), 3),
    };

    public static string MaMau(ThuTaiDong d, DateTimeOffset t) => $"{d.MaPhepDo}@{t.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture)}";

    // ======================================================================= chuỗi + lô
    /// <summary>Chuỗi tự sinh (chạy khô / test): mã định danh xác định theo mã phép đo.</summary>
    public static IReadOnlyList<ThuTaiDong> DongGiaLap(ThuTaiCauHinh c)
    {
        var project = MaXacDinh("du-an"); var identity = MaXacDinh("danh-tinh");
        var list = new List<ThuTaiDong>(c.CamBien * c.KenhMoiCamBien);
        for (var i = 1; i <= c.CamBien; i++)
        {
            var g = GatewayCua(i, c);
            for (var k = 1; k <= c.KenhMoiCamBien; k++)
            {
                var (loai, hau, dv) = k switch { 1 => (ThuTaiLoai.TanSo, "F", "Hz"), 2 => (ThuTaiLoai.NhietDo, "T", "°C"), _ => (ThuTaiLoai.GiaTri, k == 3 ? "V" : $"V{k}", "kPa") };
                var ma = $"{TenCamBien(i)}-{hau}";
                list.Add(new(MaXacDinh("nguon:" + ma), MaXacDinh("phep-do:" + ma), identity, project, MaXacDinh($"kenh:{g}:{i}:{k}"), MaXacDinh("dl:" + g), 1, dv, i, loai, g, ma));
            }
        }
        return list;
    }

    /// <summary>
    /// Lô theo gateway: với mỗi gateway, các mốc theo thứ tự thời gian tăng dần, mỗi lô chứa TRỌN một số mốc (≤ <paramref name="toiDa"/> giá trị).
    /// batchId và sentAt xác định (sentAt = mốc cuối của lô) → gửi lại cùng lô được máy chủ trả «đã nhận», không 409.
    /// Thứ tự trả về: theo gateway (1 → G), trong gateway theo thời gian – bộ chạy gửi tuần tự trong một gateway, song song giữa các gateway.
    /// </summary>
    public static IEnumerable<(int Gateway, CanonicalReadingBatch Lo)> LoTheoGateway(IReadOnlyList<ThuTaiDong> dong, IReadOnlyList<DateTimeOffset> moc, int toiDa, string kichBan)
    {
        if (moc.Count == 0) yield break;
        foreach (var grp in dong.GroupBy(d => d.Gateway).OrderBy(g => g.Key))
        {
            var ds = grp.OrderBy(d => d.CamBien).ThenBy(d => d.Loai).ThenBy(d => d.MaPhepDo, StringComparer.Ordinal).ToList();
            foreach (var part in ds.GroupBy(d => (d.SourceIdentityId, d.ProjectId)))
            {
                var p = part.ToList();
                var mocMoiLo = Math.Max(1, toiDa / p.Count);
                for (var i = 0; i < moc.Count; i += mocMoiLo)
                {
                    var chunk = moc.Skip(i).Take(mocMoiLo).ToList();
                    var readings = new List<CanonicalReading>(chunk.Count * p.Count);
                    foreach (var t in chunk)
                        foreach (var d in p)
                            readings.Add(new CanonicalReading(MaMau(d, t), d.SignalSourceId, d.MeasurementId, t,
                                new RawValue(RawValue.KindNumber, GiaTri(d, t)), d.DonVi, SourceTimestampQualities.SourceClock,
                                ChannelId: d.ChannelId, DataloggerId: d.DataloggerId, MappingRevision: d.MappingRevision));
                    var id = MaXacDinh($"lo:{kichBan}:{grp.Key}:{part.Key.SourceIdentityId}:{chunk[0]:O}:{chunk[^1]:O}:{readings.Count}");
                    yield return (grp.Key, new CanonicalReadingBatch("1.0.0", id, part.Key.SourceIdentityId, part.Key.ProjectId, chunk[^1], readings));
                }
            }
        }
    }

    /// <summary>
    /// Chuỗi từ cấu hình máy thu thập (GET /api/v1/edge/configuration): CHỈ nguồn thuộc dự án mã GIALAP…, cảm biến TT-xxxx (≤ số cảm biến tham số) trên gateway GLTT…;
    /// ánh xạ đang hiệu lực (bản mới nhất). Trả kèm lý do bỏ qua để in ra màn hình.
    /// </summary>
    public static (IReadOnlyList<ThuTaiDong> Dong, IReadOnlyList<string> BoQua) DongTuCauHinh(EdgeConfiguration c, ThuTaiCauHinh cfg)
    {
        var list = new List<ThuTaiDong>(); var skip = new List<string>();
        var codeOf = (c.Projects ?? []).GroupBy(p => p.ProjectId).ToDictionary(g => g.Key, g => g.First().Code);
        var serialOf = c.Devices.GroupBy(d => d.DataloggerId).ToDictionary(g => g.Key, g => g.First().SerialNumber);
        foreach (var s in c.Signals.Where(x => x.EffectiveTo is null).GroupBy(x => x.SignalSourceId).Select(g => g.OrderByDescending(x => x.MappingRevision).First()))
        {
            var identity = s.SourceIdentityId ?? c.SourceIdentityId;
            var project = c.ProjectOf(identity);
            if (!LaDuAnGiaLap(codeOf.GetValueOrDefault(project))) { skip.Add($"{s.MeasurementCode}: dự án {codeOf.GetValueOrDefault(project) ?? "(không rõ mã)"} không phải GIALAP… – KHÔNG gửi"); continue; }
            if (SoCamBien(s.MeasurementCode) is not { } i || i > cfg.CamBien) { skip.Add($"{s.MeasurementCode}: không thuộc TT-0001…TT-{cfg.CamBien:0000}"); continue; }
            if (s.DataloggerId is not { } dl || SoGateway(serialOf.GetValueOrDefault(dl)) is not { } g) { skip.Add($"{s.MeasurementCode}: không nằm trên gateway GLTT…"); continue; }
            var loai = string.Equals(s.Dimension, "temperature", StringComparison.OrdinalIgnoreCase) ? ThuTaiLoai.NhietDo
                : s.MeasurementCode.EndsWith("-F", StringComparison.Ordinal) ? ThuTaiLoai.TanSo : ThuTaiLoai.GiaTri;
            list.Add(new(s.SignalSourceId, s.MeasurementId, identity, project, s.ChannelId, s.DataloggerId, s.MappingRevision, s.CanonicalUnit, i, loai, g, s.MeasurementCode));
        }
        return (list.OrderBy(d => d.Gateway).ThenBy(d => d.CamBien).ThenBy(d => d.Loai).ToList(), skip);
    }
}
