using System.Globalization;

namespace AitoGSM.Domain.Reporting;

// =====================================================================================
// GD-v3 2.1 (17) – «Xuất bản tin trạng thái»: bản tin PDF 1 trang (4 chỉ số + mất kết nối, danh sách cần xử lý, trạng thái từng dự án),
// có giờ lập và người lập; không gửi tự động. Phần chữ / số tách ra đây để kiểm thử đơn vị; vẽ PDF ở Infrastructure/BaoCao/StatusBulletinPdf.
// =====================================================================================

public sealed record BulletinKpi(string Label, string Value, bool Alert = false);
public sealed record BulletinAlarm(string Level, string Sensor, string Project, string ValueLimit, string Unacked, bool Overdue);
public sealed record BulletinProject(string Name, string Code, string Status, string Fresh, string Last, string Devices);
public sealed record StatusBulletin(string Title, string Scope, string MadeLine, IReadOnlyList<BulletinKpi> Kpis, string AlarmsTitle, IReadOnlyList<string> AlarmColumns,
    IReadOnlyList<BulletinAlarm> Alarms, string NoAlarms, string ProjectsTitle, IReadOnlyList<string> ProjectColumns, IReadOnlyList<BulletinProject> Projects, string Footer);

public static class StatusBulletinText
{
    /// <summary>Số lẻ theo đơn vị – cùng bảng với giao diện (so.ts, hồ sơ 1.1): kPa 0,1 · m 0,01 · mm 0,01 · L/s 0,01 · Hz 0,1 · °C 0,01; khác 3 số lẻ.</summary>
    public static int Decimals(string? unit) => unit switch
    {
        "kPa" or "Hz" => 1, "m" or "mm" or "L/s" or "°C" or "cm" or "%" => 2, _ => 3,
    };

    /// <summary>Giá trị theo ngôn ngữ (VI dấu phẩy, EN dấu chấm); null → «—».</summary>
    public static string Num(double? v, string? unit, bool en)
    {
        if (v is not { } x || !double.IsFinite(x)) return "—";
        var c = CultureInfo.GetCultureInfo(en ? "en-US" : "vi-VN");
        return x.ToString("N" + Decimals(unit), c);
    }

    /// <summary>Cột «Chưa tiếp nhận»: «Quá hạn · 31 ngày» · «Quá hạn · 1 giờ 27 phút» · «Trong hạn · còn 1 giờ 33 phút» (làm tròn xuống tới phút) – như canhbao.ts.</summary>
    public static string Due(DateTimeOffset? due, DateTimeOffset now, bool en)
    {
        if (due is not { } d) return en ? "Unacknowledged" : "Chưa tiếp nhận";
        var over = d < now;
        var total = (long)Math.Floor(Math.Abs((d - now).TotalMinutes));
        long days = total / 1440, h = total % 1440 / 60, m = total % 60;
        if (over) return days >= 1 ? (en ? $"Overdue · {days} d" : $"Quá hạn · {days} ngày") : (en ? $"Overdue · {h} h {m} min" : $"Quá hạn · {h} giờ {m} phút");
        var left = days >= 1 ? (en ? $"{days} d {h} h left" : $"còn {days} ngày {h} giờ") : (en ? $"{h} h {m} min left" : $"còn {h} giờ {m} phút");
        return en ? $"Within deadline · {left}" : $"Trong hạn · {left}";
    }

    /// <summary>Giờ địa phương «16/12/2026 07:27 (UTC+7)» theo múi giờ IANA (không đọc được → UTC+7).</summary>
    public static string Local(DateTimeOffset at, string? timezone)
    {
        TimeZoneInfo tz;
        try { tz = TimeZoneInfo.FindSystemTimeZoneById(string.IsNullOrWhiteSpace(timezone) ? "Asia/Ho_Chi_Minh" : timezone); }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException) { tz = TimeZoneInfo.CreateCustomTimeZone("UTC+7", TimeSpan.FromHours(7), "UTC+7", "UTC+7"); }
        var local = TimeZoneInfo.ConvertTime(at, tz);
        var off = local.Offset;
        var sign = off < TimeSpan.Zero ? "-" : "+";
        var abs = off.Duration();
        var offText = abs.Minutes == 0 ? $"{(int)abs.TotalHours}" : $"{(int)abs.TotalHours}:{abs.Minutes:00}";
        return $"{local.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)} (UTC{sign}{offText})";
    }

    /// <summary>Tên tệp theo giờ địa phương: ban-tin-trang-thai-20261216-0727.pdf.</summary>
    public static string FileName(DateTimeOffset at, string? timezone, string? projectCode)
    {
        var l = Local(at, timezone);
        var stamp = $"{l[6..10]}{l[3..5]}{l[..2]}-{l[11..13]}{l[14..16]}";
        var code = string.IsNullOrWhiteSpace(projectCode) ? "" : "-" + new string(projectCode.Where(ch => char.IsAsciiLetterOrDigit(ch) || ch == '-').ToArray()).ToLowerInvariant();
        return $"ban-tin-trang-thai{code}-{stamp}.pdf";
    }
}
