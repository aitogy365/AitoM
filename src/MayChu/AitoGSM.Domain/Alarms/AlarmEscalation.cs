using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using AitoGSM.Domain.DamSafe;

namespace AitoGSM.Domain.Alarms;

/// <summary>Một bậc người nhận khi hồ sơ chưa được tiếp nhận (GD-v3 4.2 «Leo thang khi quá hạn»).</summary>
public sealed record EscalationTier(
    [property: JsonPropertyName("tier")] int Tier,
    [property: JsonPropertyName("recipients")] string? Recipients,
    [property: JsonPropertyName("channels")] IReadOnlyList<string> Channels);

/// <summary>
/// Cấu hình leo thang của một quy tắc ngưỡng (lưu cùng phiên bản quy tắc, duyệt cùng quy tắc).
/// Mốc bậc CỐ ĐỊNH theo <see cref="AckEscalation"/>: bậc 1 ngay khi mở · bậc 2 khi quá hạn · bậc 3 quá hạn + 1 giờ; sau bậc 3 nhắc lại mỗi
/// <see cref="RepeatHours"/> giờ, tối đa <see cref="RepeatMax"/> lần. Hạn không tự lùi.
/// </summary>
public sealed record EscalationPolicy(
    [property: JsonPropertyName("tiers")] IReadOnlyList<EscalationTier> Tiers,
    [property: JsonPropertyName("repeatHours")] int RepeatHours = 24,
    [property: JsonPropertyName("repeatMax")] int RepeatMax = 7);

/// <summary>RS-26: một lượt gửi leo thang đã tới hạn – bậc (1–3), lần nhắc lại sau bậc 3 (0 = lượt chính), kênh ngoài (EMAIL / TELEGRAM / CALL / SMS).</summary>
public sealed record EscalationSend(int Tier, int Reminder, string Channel);

public static partial class AlarmEscalation
{
    public static readonly string[] Channels = ["IN_APP", "EMAIL", "TELEGRAM", "CALL", "SMS"];

    /// <summary>Mặc định khi quy tắc chưa khai báo: 3 bậc chưa có người nhận (chỉ thông báo trong ứng dụng), nhắc 24 giờ, tối đa 7 lần.</summary>
    public static EscalationPolicy Default { get; } = new([new(1, null, ["IN_APP"]), new(2, null, ["IN_APP"]), new(3, null, ["IN_APP"])]);

    /// <summary>Bổ sung bậc thiếu, sắp theo bậc (dữ liệu cũ / gửi thiếu).</summary>
    public static EscalationPolicy Normalize(EscalationPolicy? p)
    {
        if (p is null) return Default;
        var tiers = Enumerable.Range(1, 3).Select(t => p.Tiers?.FirstOrDefault(x => x.Tier == t) is { } x
            ? x with { Recipients = string.IsNullOrWhiteSpace(x.Recipients) ? null : x.Recipients.Trim(), Channels = x.Channels ?? [] }
            : new EscalationTier(t, null, ["IN_APP"])).ToList();
        return p with { Tiers = tiers };
    }

    public static List<string> Validate(EscalationPolicy? p)
    {
        var e = new List<string>();
        if (p is null) return e;
        if (p.Tiers is null || p.Tiers.Count > 3 || p.Tiers.Any(t => t.Tier is < 1 or > 3) || p.Tiers.Select(t => t.Tier).Distinct().Count() != p.Tiers.Count)
            e.Add("Leo thang: tối đa 3 bậc (1, 2, 3), không trùng.");
        foreach (var t in p.Tiers ?? [])
        {
            if (t.Recipients is { Length: > 200 }) e.Add($"Leo thang bậc {t.Tier}: người nhận tối đa 200 ký tự.");
            if ((t.Channels ?? []).Any(c => !Channels.Contains(c))) e.Add($"Leo thang bậc {t.Tier}: kênh phải là {string.Join(" / ", Channels)}.");
        }
        if (p.RepeatHours is < 1 or > 168) e.Add("Leo thang: nhắc lại mỗi 1–168 giờ.");
        if (p.RepeatMax is < 0 or > 30) e.Add("Leo thang: số lần nhắc lại 0–30.");
        return e;
    }

    /// <summary>Thời điểm vào bậc <paramref name="tier"/> (1–3); null khi cấp không đặt hạn (bậc 2, 3).</summary>
    public static DateTimeOffset? TierStart(int tier, DateTimeOffset levelSince, DateTimeOffset? due) => tier switch
    {
        1 => levelSince,
        2 or 3 when due is { } d => AckEscalation.LevelStartsAt(d, tier - 1),
        _ => null,
    };

    /// <summary>Số lần nhắc lại đã tới hạn sau bậc 3 tại <paramref name="now"/> (0…RepeatMax).</summary>
    public static int RemindersDue(DateTimeOffset due, DateTimeOffset now, EscalationPolicy p)
    {
        var t3 = AckEscalation.LevelStartsAt(due, 2);
        if (now < t3 || p.RepeatHours <= 0) return 0;
        return Math.Min(p.RepeatMax, (int)Math.Floor((now - t3).TotalHours / p.RepeatHours));
    }

    /// <summary>
    /// RS-26: các lượt gửi ra NGOÀI ứng dụng đã tới hạn tại <paramref name="now"/>: bậc đã bắt đầu (<see cref="TierStart"/>) × kênh của bậc (bỏ IN_APP –
    /// đã có chuông trong ứng dụng); sau bậc 3 thêm các lần nhắc lại (<see cref="RemindersDue"/>) tới kênh của bậc 3. Lớp gọi chống gửi trùng theo khóa.
    /// </summary>
    public static List<EscalationSend> Due(EscalationPolicy p, DateTimeOffset levelSince, DateTimeOffset? due, DateTimeOffset now)
    {
        var n = Normalize(p);
        var list = new List<EscalationSend>();
        foreach (var t in n.Tiers)
            if (TierStart(t.Tier, levelSince, due) is { } s && s <= now)
                foreach (var c in t.Channels.Where(c => c != "IN_APP").Distinct()) list.Add(new(t.Tier, 0, c));
        if (due is { } d && n.Tiers.FirstOrDefault(t => t.Tier == 3) is { } t3)
            for (var r = 1; r <= RemindersDue(d, now, n); r++)
                foreach (var c in t3.Channels.Where(c => c != "IN_APP").Distinct()) list.Add(new(3, r, c));
        return list;
    }

    /// <summary>
    /// RS-26: địa chỉ nhận của một kênh lấy từ ô «người nhận» của bậc (chữ tự do ≤ 200 ký tự): EMAIL = các địa chỉ thư; TELEGRAM = mã chat số
    /// (≥ 6 chữ số, có thể âm) hoặc @tên_kênh. Tên người / chức danh bỏ qua (lớp gọi dùng kênh thông báo của dự án khi không có địa chỉ).
    /// </summary>
    public static List<string> Targets(string? recipients, string channel)
    {
        if (string.IsNullOrWhiteSpace(recipients)) return [];
        var tokens = recipients.Split((char[])[',', ';', ' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries);
        return channel switch
        {
            "EMAIL" => [.. tokens.Where(t => Email().IsMatch(t)).Distinct(StringComparer.OrdinalIgnoreCase)],
            "TELEGRAM" => [.. tokens.Where(t => Telegram().IsMatch(t)).Distinct()],
            _ => [],
        };
    }

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[A-Za-z]{2,}$")] private static partial Regex Email();
    [GeneratedRegex(@"^(-?\d{6,}|@[A-Za-z][A-Za-z0-9_]{4,})$")] private static partial Regex Telegram();
}
