using System.Collections.Concurrent;
using System.Globalization;
using System.Text;

namespace AitoGSM.GiaLap;

public enum ThuTaiCheDo { ThuongXuyen, GuiBu, LichSu }

/// <summary>
/// QM-15 – tham số dòng lệnh của bộ thử tải. Đích: --may-chu, hoặc biến môi trường AITO_THU_TAI_MAY_CHU, mặc định http://localhost:8080 (API của compose).
/// Máy chủ *.aitogy.vn bị chặn trừ khi có --cho-phep-may-chu-that (chỉ khi chủ dự án cho phép rõ ràng TỪNG LẦN).
/// </summary>
public sealed record ThuTaiOptions(string Command, ThuTaiCheDo CheDo, Uri MayChu, bool ChoPhepMayChuThat, ThuTaiCauHinh CauHinh)
{
    public const string BienMayChu = "AITO_THU_TAI_MAY_CHU";
    public static readonly Uri MayChuMacDinh = new("http://localhost:8080");
    public static readonly string[] Lenh = ["thu-tai", "thu-tai-dang-ky", "xuat-du-an-thu-tai"];

    /// <summary>Thường xuyên: số giờ chạy.</summary>
    public double Gio { get; init; } = 1;
    /// <summary>Gửi bù: số giờ số liệu mỗi gateway dồn lại trước khi «kết nối lại».</summary>
    public double GioBu { get; init; } = 10;
    public DateTimeOffset? Tu { get; init; }
    public DateTimeOffset? Den { get; init; }
    /// <summary>Giới hạn tốc độ (lô/giây, toàn bộ). 0 = không giới hạn.</summary>
    public double TocDo { get; init; }
    /// <summary>Số gateway gửi đồng thời (null = theo chế độ: thường xuyên/gửi bù = mọi gateway, lịch sử = 8).</summary>
    public int? SongSong { get; init; }
    /// <summary>Số giá trị tối đa mỗi lô (hợp đồng cho phép 10 000).</summary>
    public int LoToiDa { get; init; } = 5000;
    /// <summary>Lệch ngẫu nhiên tối đa (giây) lúc gateway gửi sau mốc đo – thiết bị thật không gửi cùng một mili giây.</summary>
    public int LechGiay { get; init; } = 5;
    public int MauDoTre { get; init; } = 5;
    /// <summary>Đăng nhập tài khoản quản trị để đo độ trễ / đối chiếu / thời gian truy vấn (tắt bằng --khong-dang-nhap).</summary>
    public bool DangNhap { get; init; } = true;
    public bool ChayKho { get; init; }
    /// <summary>Lịch sử: gồm cả cảm biến cảnh báo (mặc định bỏ – tránh hàng chục nghìn hồ sơ cảnh báo).</summary>
    public bool GomCanhBao { get; init; }
    /// <summary>Chờ tối đa (phút) cho máy chủ xử lý xong sau khi gửi (gửi bù / lịch sử).</summary>
    public double ChoToiDa { get; init; } = 60;
    /// <summary>Gói nhập: ngày hiệu lực của dự án (đủ sớm để nạp lịch sử).</summary>
    public DateTimeOffset? BatDau { get; init; }
    public string ThuMuc { get; init; } = Options.DefaultDir;

    public string? LoiDich => ThuTaiModel.KiemTraDich(MayChu, ChoPhepMayChuThat);

    public static string Ten(ThuTaiCheDo c) => c switch { ThuTaiCheDo.GuiBu => "gui-bu", ThuTaiCheDo.LichSu => "lich-su", _ => "thuong-xuyen" };

    public const string Help = """
        aito-gia-lap – bộ THỬ TẢI 1000 cảm biến (QM-15) – chỉ cho dự án mã GIALAP…; xem tai-lieu/quy-mo/QM-15-THU-TAI.md

          aito-gia-lap thu-tai-dang-ky     [--may-chu http://localhost:8080]          đăng ký máy thu thập ảo THU-TAI-GIALAP (khóa lưu trong --thu-muc)
          aito-gia-lap xuat-du-an-thu-tai  [--cam-bien 1000] [--gateway 100] [--chu-ky 1] [--bat-dau 2025-12-01]   in gói cho «AitoGSM.Api nhap-du-an -»
          aito-gia-lap thu-tai --che-do thuong-xuyen [--gio 1] [--lech-giay 5]
          aito-gia-lap thu-tai --che-do gui-bu       [--gio-bu 10] [--den <yyyy-MM-ddTHH:mm>]
          aito-gia-lap thu-tai --che-do lich-su      [--tu 2025-12-21] [--den 2026-12-21] [--toc-do 20] [--gom-canh-bao]
          chung: [--cam-bien 1000] [--gateway 100] [--chu-ky 1|5|10|15|30|60] [--song-song N] [--lo-toi-da 5000] [--mau-do-tre 5]
                 [--cho-toi-da 60] [--khong-dang-nhap] [--chay-kho] [--thu-muc …] [--may-chu URL | AITO_THU_TAI_MAY_CHU]
          Máy chủ *.aitogy.vn bị CHẶN; chỉ khi chủ dự án cho phép rõ ràng cho LẦN NÀY mới thêm --cho-phep-may-chu-that.
        """;

    /// <summary>Đọc tham số; sai (chế độ lạ, cấu hình sai, ngày sai) → null.</summary>
    public static ThuTaiOptions? Parse(string[] a, Func<string, string?> env)
    {
        if (a.Length == 0 || !Lenh.Contains(a[0]) || a.Any(x => x is "--help" or "-h" or "--?" or "/?")) return null;
        string? Get(string k) { var i = Array.IndexOf(a, k); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }
        bool Has(string k) => Array.IndexOf(a, k) > 0;
        int? Int(string k) => int.TryParse(Get(k), NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : null;
        double? Dbl(string k) => double.TryParse(Get(k), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v >= 0 ? v : null;
        DateTimeOffset? Date(string k)
        {
            var s = Get(k);
            if (s is null) return null;
            string[] fmts = ["yyyy-MM-dd", "yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd HH:mm"];
            return DateTime.TryParseExact(s, fmts, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? new DateTimeOffset(d, TimeSpan.FromHours(7)) : DateTimeOffset.MinValue;
        }

        var cheDo = Get("--che-do") switch
        {
            null or "thuong-xuyen" => ThuTaiCheDo.ThuongXuyen,
            "gui-bu" => ThuTaiCheDo.GuiBu,
            "lich-su" => ThuTaiCheDo.LichSu,
            _ => (ThuTaiCheDo?)null,
        };
        if (cheDo is null) return null;
        var url = Get("--may-chu") ?? env(BienMayChu);
        Uri mayChu = MayChuMacDinh;
        if (url is not null && !Uri.TryCreate(url, UriKind.Absolute, out mayChu!)) return null;
        var cfg = new ThuTaiCauHinh(Int("--cam-bien") ?? 1000, Int("--kenh") ?? 3, Int("--gateway") ?? 100, Int("--chu-ky") ?? 1);
        if (cfg.Loi().Count > 0) return null;
        var (tu, den, batDau) = (Date("--tu"), Date("--den"), Date("--bat-dau"));
        if (tu == DateTimeOffset.MinValue || den == DateTimeOffset.MinValue || batDau == DateTimeOffset.MinValue) return null;
        var loToiDa = Int("--lo-toi-da") ?? 5000;
        if (loToiDa is < 1 or > 10000) return null;
        return new(a[0], cheDo.Value, mayChu, Has(ThuTaiModel.CoChoPhep), cfg)
        {
            Gio = Dbl("--gio") is { } g and > 0 ? g : 1,
            GioBu = Dbl("--gio-bu") is { } gb and > 0 ? gb : 10,
            Tu = tu, Den = den, BatDau = batDau,
            TocDo = Dbl("--toc-do") ?? 0,
            SongSong = Int("--song-song") is { } ss and > 0 ? ss : null,
            LoToiDa = loToiDa,
            LechGiay = Int("--lech-giay") ?? 5,
            MauDoTre = Int("--mau-do-tre") ?? 5,
            DangNhap = !Has("--khong-dang-nhap"),
            ChayKho = Has("--chay-kho"),
            GomCanhBao = Has("--gom-canh-bao"),
            ChoToiDa = Dbl("--cho-toi-da") is { } c and > 0 ? c : 60,
            ThuMuc = Get("--thu-muc") ?? Options.DefaultDir,
        };
    }
}

/// <summary>QM-15 – số đo của một lần thử tải (an toàn đa luồng) + báo cáo Markdown / CSV.</summary>
public sealed class ThuTaiThongKe
{
    private readonly Lock _gate = new();
    private readonly List<double> _msLo = [];
    private readonly ConcurrentDictionary<int, long> _maHttp = new();
    private readonly ConcurrentDictionary<string, List<double>> _doTre = new(StringComparer.Ordinal);
    private readonly List<(string Ten, string GiaTri)> _ghiChu = [];
    private long _yeuCau, _429, _loi, _mauNhan, _mauGui, _mauTrung, _mauTuChoi;
    public DateTimeOffset BatDau { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? KetThuc { get; private set; }

    public long SoYeuCau => Interlocked.Read(ref _yeuCau);
    public long So429 => Interlocked.Read(ref _429);
    public long SoLoi => Interlocked.Read(ref _loi);
    public long SoMauDaNhan => Interlocked.Read(ref _mauNhan);
    public long SoMauDaGui => Interlocked.Read(ref _mauGui);

    public void Bat() => BatDau = DateTimeOffset.UtcNow;
    public void Dung() => KetThuc = DateTimeOffset.UtcNow;
    public void GhiMauGui(int n) => Interlocked.Add(ref _mauGui, n);

    /// <summary>Một yêu cầu HTTP: mã 0 = lỗi mạng. 2xx cộng số mẫu máy chủ nhận; 429 đếm riêng; mã khác ≥ 400 / 0 là lỗi.</summary>
    public void GhiLo(int maHttp, int soMauNhan, TimeSpan thoiGian, int soMauTrung = 0, int soMauTuChoi = 0)
    {
        Interlocked.Increment(ref _yeuCau);
        _maHttp.AddOrUpdate(maHttp, 1, (_, v) => v + 1);
        if (maHttp is >= 200 and < 300) { Interlocked.Add(ref _mauNhan, soMauNhan); Interlocked.Add(ref _mauTrung, soMauTrung); Interlocked.Add(ref _mauTuChoi, soMauTuChoi); }
        else if (maHttp == 429) Interlocked.Increment(ref _429);
        else Interlocked.Increment(ref _loi);
        lock (_gate) _msLo.Add(thoiGian.TotalMilliseconds);
    }

    public void GhiDoTre(string loai, TimeSpan tre)
    {
        var l = _doTre.GetOrAdd(loai, _ => []);
        lock (l) l.Add(tre.TotalSeconds);
    }

    public void GhiChu(string ten, string giaTri) { lock (_gate) _ghiChu.Add((ten, giaTri)); }

    /// <summary>Phân vị theo hạng gần nhất (nearest-rank); danh sách rỗng → null.</summary>
    public static double? PhanVi(IReadOnlyList<double> v, double p)
    {
        if (v.Count == 0) return null;
        var s = v.OrderBy(x => x).ToList();
        var i = (int)Math.Ceiling(p * s.Count) - 1;
        return s[Math.Clamp(i, 0, s.Count - 1)];
    }

    private static string F(double? v, string fmt = "0.###") => v is { } x ? x.ToString(fmt, CultureInfo.InvariantCulture) : "–";

    private List<(string Ten, string GiaTri)> Dong(TimeSpan? thoiGianChay = null)
    {
        var dur = thoiGianChay ?? ((KetThuc ?? DateTimeOffset.UtcNow) - BatDau);
        List<double> ms; lock (_gate) ms = [.. _msLo];
        var rows = new List<(string, string)>
        {
            ("thoi_gian_chay_giay", F(dur.TotalSeconds, "0.#")),
            ("so_yeu_cau", SoYeuCau.ToString(CultureInfo.InvariantCulture)),
            ("so_mau_da_gui", SoMauDaGui.ToString(CultureInfo.InvariantCulture)),
            ("so_mau_may_chu_nhan_moi", SoMauDaNhan.ToString(CultureInfo.InvariantCulture)),
            ("so_mau_trung_da_co", Interlocked.Read(ref _mauTrung).ToString(CultureInfo.InvariantCulture)),
            ("so_mau_bi_tu_choi", Interlocked.Read(ref _mauTuChoi).ToString(CultureInfo.InvariantCulture)),
            ("toc_do_mau_moi_giay", F(dur.TotalSeconds > 0 ? SoMauDaGui / dur.TotalSeconds : null, "0.#")),
            ("toc_do_lo_moi_giay", F(dur.TotalSeconds > 0 ? SoYeuCau / dur.TotalSeconds : null, "0.##")),
            ("so_429", So429.ToString(CultureInfo.InvariantCulture)),
            ("ty_le_429_phan_tram", F(SoYeuCau > 0 ? 100.0 * So429 / SoYeuCau : null, "0.##")),
            ("so_loi", SoLoi.ToString(CultureInfo.InvariantCulture)),
            ("ty_le_loi_phan_tram", F(SoYeuCau > 0 ? 100.0 * SoLoi / SoYeuCau : null, "0.##")),
            ("thoi_gian_lo_ms_p50", F(PhanVi(ms, 0.5), "0.#")),
            ("thoi_gian_lo_ms_p95", F(PhanVi(ms, 0.95), "0.#")),
            ("thoi_gian_lo_ms_max", F(ms.Count > 0 ? ms.Max() : null, "0.#")),
        };
        foreach (var (k, v) in _maHttp.OrderBy(x => x.Key)) rows.Add(($"ma_http_{k}", v.ToString(CultureInfo.InvariantCulture)));
        foreach (var (k, l) in _doTre.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            List<double> c; lock (l) c = [.. l];
            rows.Add(($"tre_{k}_so_mau", c.Count.ToString(CultureInfo.InvariantCulture)));
            rows.Add(($"tre_{k}_giay_p50", F(PhanVi(c, 0.5), "0.#")));
            rows.Add(($"tre_{k}_giay_p95", F(PhanVi(c, 0.95), "0.#")));
            rows.Add(($"tre_{k}_giay_max", F(c.Count > 0 ? c.Max() : null, "0.#")));
        }
        lock (_gate) rows.AddRange(_ghiChu);
        return rows;
    }

    public string Csv()
    {
        var sb = new StringBuilder("chi_tieu,gia_tri\n");
        foreach (var (k, v) in Dong()) sb.Append(k).Append(',').Append(v.Contains(',', StringComparison.Ordinal) ? "\"" + v.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : v).Append('\n');
        return sb.ToString();
    }

    public string Markdown(string cheDo, Uri mayChu, TimeSpan chuKy, ThuTaiCauHinh? cfg = null)
    {
        var sb = new StringBuilder();
        sb.Append("# Kết quả thử tải QM-15 – ").Append(cheDo).Append('\n').Append('\n');
        sb.Append("- Máy chủ: ").Append(mayChu).Append('\n');
        sb.Append("- Bắt đầu (UTC): ").Append(BatDau.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append('\n');
        if (KetThuc is { } k) sb.Append("- Kết thúc (UTC): ").Append(k.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append('\n');
        sb.Append("- Chu kỳ đo: ").Append(chuKy.TotalMinutes.ToString(CultureInfo.InvariantCulture)).Append(" phút").Append('\n');
        if (cfg is not null) sb.Append("- Cấu hình: ").Append(cfg.CamBien).Append(" cảm biến × ").Append(cfg.KenhMoiCamBien).Append(" kênh, ").Append(cfg.Gateway).Append(" gateway").Append('\n');
        sb.Append('\n').Append("| Chỉ tiêu | Giá trị |\n|---|---|\n");
        foreach (var (ten, v) in Dong()) sb.Append("| ").Append(ten).Append(" | ").Append(v.Replace("|", "\\|", StringComparison.Ordinal)).Append(" |\n");
        sb.Append('\n').Append("Ghi chú: «tre_do-api» = mốc đo → giá trị đọc được qua API; «tre_do-canh-bao» = mốc đo vượt ngưỡng → máy chủ phát hiện (DetectedAt − OpenedAt); ")
          .Append("429 = máy chủ yêu cầu gửi chậm lại (bộ thử tải chờ Retry-After rồi gửi lại cùng lô).\n");
        return sb.ToString();
    }
}
