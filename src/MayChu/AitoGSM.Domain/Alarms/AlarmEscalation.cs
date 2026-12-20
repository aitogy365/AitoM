using System.Text.Json.Serialization;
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

public static class AlarmEscalation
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
}
