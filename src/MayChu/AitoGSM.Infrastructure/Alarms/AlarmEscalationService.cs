using System.Globalization;
using System.Text.Json;
using AitoGSM.Domain.Alarms;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AitoGSM.Infrastructure.Alarms;

/// <summary>
/// RS-26 (rà soát 22/12/2026): GỬI leo thang của cảnh báo thường. Trước đây cấu hình leo thang (bậc 1–3, EMAIL / TELEGRAM / CALL / SMS) chỉ được
/// lưu – không mã nào gửi → hồ sơ quá hạn tiếp nhận mà không ai nhận được tin. Mỗi lượt: hồ sơ ĐANG VƯỢT, chưa đóng, chưa tiếp nhận ở cấp hiện tại →
/// các lượt tới hạn (<see cref="AlarmEscalation.Due"/>) × địa chỉ nhận (ô «người nhận» của bậc; trống → kênh thông báo của dự án cùng loại, cấp phù hợp).
/// Mỗi (lần lên cấp, kênh, bậc, lần nhắc, địa chỉ) một dòng alm.notification (khóa duy nhất – không gửi trùng); lỗi → thử lại sau 5 phút, tối đa 3 lần.
/// CALL / SMS: chưa có nhà cung cấp → ghi UNSUPPORTED (hiện trong hồ sơ, không im lặng). Nội dung là mẫu cố định (không do AI sinh).
/// </summary>
public sealed class AlarmEscalationService(AitoDbContext db, IConfiguration cfg, IHttpClientFactory http, TimeProvider clock, ILogger<AlarmEscalationService> log)
{
    public const int MaxAttempts = 3;
    public static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(5);
    public const string HttpClientName = "alarm-telegram";

    public async Task<int> RunAsync(CancellationToken ct)
    {
        if (!db.Database.IsNpgsql()) return 0;
        var now = clock.GetUtcNow();
        var eps = await db.AlarmEpisodes.AsNoTracking()
            .Where(e => e.Status == "ACTIVE" && e.ClosedAt == null && e.LevelRank > 0 && (e.AckedRank == null || e.AckedRank < e.LevelRank)).ToListAsync(ct);
        var sent = 0;
        foreach (var ep in eps)
        {
            var rule = await db.ThresholdRules.AsNoTracking().FirstOrDefaultAsync(r => r.RuleId == ep.RuleId, ct);
            var policy = AlarmEscalation.Normalize(rule?.Escalation is null ? null
                : JsonSerializer.Deserialize<EscalationPolicy>(rule.Escalation.RootElement.GetRawText(), AlarmService.Json));
            var due = AlarmEscalation.Due(policy, ep.LevelSince ?? ep.OpenedAt, ep.AckDueAt, now);
            if (due.Count == 0) continue;
            // mốc: lần lên cấp hiện tại – lên cấp lại (hoặc mở lại) là một chuỗi leo thang mới
            var anchor = await db.AlarmTransitions.AsNoTracking().Where(t => t.EpisodeId == ep.EpisodeId && t.ToRank == ep.LevelRank && t.FromRank < t.ToRank)
                .OrderByDescending(t => t.Seq).Select(t => (Guid?)t.TransitionId).FirstOrDefaultAsync(ct);
            if (anchor is not { } tid) continue;
            var have = await db.AlarmNotifications.Where(n => n.TransitionId == tid && n.Channel != "IN_APP").ToListAsync(ct);
            var info = await (from m in db.Measurements.AsNoTracking()
                              join p in db.Projects.AsNoTracking() on m.ProjectId equals p.ProjectId
                              where m.MeasurementId == ep.MeasurementId
                              select new { m.Code, Project = p.Code, p.Name, p.Timezone }).FirstOrDefaultAsync(ct);
            foreach (var s in due)
            {
                var tier = policy.Tiers.First(t => t.Tier == s.Tier);
                foreach (var target in await TargetsAsync(ep, s.Channel, tier.Recipients, ct))
                {
                    var row = have.FirstOrDefault(n => n.Channel == s.Channel && n.Tier == s.Tier && n.Reminder == s.Reminder && n.Target == target.Address);
                    if (row is null)
                    {
                        row = new AlarmNotification
                        {
                            NotificationId = Guid.CreateVersion7(), ProjectId = ep.ProjectId, EpisodeId = ep.EpisodeId, TransitionId = tid,
                            Channel = s.Channel, State = "CREATED", CreatedAt = now, Tier = s.Tier, Reminder = s.Reminder, Target = target.Address,
                        };
                        db.AlarmNotifications.Add(row);
                        have.Add(row);
                    }
                    else if (row.State is "SENT" or "SKIPPED" or "UNSUPPORTED" || row.Attempts >= MaxAttempts
                             || (row.LastAttemptAt is { } la && now - la < RetryAfter)) continue;
                    if (target.Skip is { } why) { row.State = why.State; row.Error = why.Error; row.LastAttemptAt = now; continue; }
                    row.Attempts++;
                    row.LastAttemptAt = now;
                    try
                    {
                        var (subject, body) = Compose(ep, s, info?.Code ?? ep.MeasurementId.ToString(), info?.Project ?? "", info?.Name ?? "", info?.Timezone);
                        if (s.Channel == "EMAIL") await ThongBao.GuiThongBao.ThuAsync(cfg, target.Address, subject, body, ct);
                        else await TelegramAsync(target.Address, subject + "\n\n" + body, ct);
                        row.State = "SENT";
                        row.Error = null;
                        sent++;
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        row.State = "FAILED";
                        row.Error = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
                        log.LogWarning("Leo thang cảnh báo {Episode} bậc {Tier} {Channel} → {Target} thất bại (lần {N}): {Err}",
                            ep.EpisodeId, s.Tier, s.Channel, target.Address, row.Attempts, ex.Message);
                    }
                }
            }
            await db.SaveChangesAsync(ct);
        }
        return sent;
    }

    private sealed record Dest(string Address, (string State, string Error)? Skip = null);

    private async Task<List<Dest>> TargetsAsync(AlarmEpisode ep, string channel, string? recipients, CancellationToken ct)
    {
        if (channel is "CALL" or "SMS") return [new("", ("UNSUPPORTED", $"Kênh {channel} chưa có nhà cung cấp trên máy chủ – chưa gửi được."))];
        var list = AlarmEscalation.Targets(recipients, channel);
        if (list.Count == 0)
            list = await db.NotifyChannels.AsNoTracking()
                .Where(c => c.ProjectId == ep.ProjectId && c.Enabled && !c.IsBackup && c.Kind == channel && c.MinRank <= ep.LevelRank)
                .Select(c => c.Target).ToListAsync(ct);
        return list.Count == 0
            ? [new("", ("SKIPPED", "Chưa có địa chỉ nhận: ghi email / mã chat Telegram vào ô «Người nhận» của bậc, hoặc khai kênh thông báo của dự án."))]
            : [.. list.Distinct().Select(a => new Dest(a.Length > 200 ? a[..200] : a))];
    }

    /// <summary>Nội dung tin – mẫu cố định, giờ theo múi giờ dự án.</summary>
    public static (string Subject, string Body) Compose(AlarmEpisode ep, EscalationSend s, string measurement, string projectCode, string projectName, string? timezone)
    {
        var zone = timezone is not null && TimeZoneInfo.TryFindSystemTimeZoneById(timezone, out var z) ? z : TimeZoneInfo.Utc;
        string T(DateTimeOffset? t) => t is { } v ? TimeZoneInfo.ConvertTime(v, zone).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture) : "—";
        string N(double? v) => v is { } x ? x.ToString("0.###", CultureInfo.InvariantCulture) : "—";
        var nhac = s.Reminder > 0 ? $" – nhắc lại lần {s.Reminder}" : "";
        var subject = $"[AitoGSM][{ep.LevelLabel}] {projectCode} – {measurement}: chưa tiếp nhận (bậc {s.Tier}{nhac})";
        var body = $"Cảnh báo {ep.LevelLabel} CHƯA được tiếp nhận.\n"
                   + $"Dự án: {projectCode} – {projectName}\nPhép đo: {measurement}\n"
                   + $"Giá trị gần nhất: {N(ep.LastValue)} {ep.Unit} (ngưỡng {N(ep.LastLimit)} {ep.Unit}), đo lúc {T(ep.LastMeasuredAt)}\n"
                   + $"Vượt cấp từ: {T(ep.LevelSince ?? ep.OpenedAt)} · Hạn tiếp nhận: {T(ep.AckDueAt)}\n"
                   + $"Bậc leo thang: {s.Tier}{nhac}\nMã hồ sơ: {ep.EpisodeId}\n\n"
                   + "Vào AitoGSM › Cảnh báo để tiếp nhận. Phần mềm hỗ trợ cảnh báo – không thay thế quy trình ứng phó đã được phê duyệt.";
        return (subject, body);
    }

    private async Task TelegramAsync(string chatId, string text, CancellationToken ct)
    {
        var token = cfg["Alarms:TelegramBotToken"] is { Length: > 0 } t ? t : cfg["DamSafe:TelegramBotToken"];
        if (string.IsNullOrWhiteSpace(token)) throw new InvalidOperationException("Máy chủ chưa cấu hình Telegram (Alarms:TelegramBotToken hoặc DamSafe:TelegramBotToken)");
        using var client = http.CreateClient(HttpClientName);
        await ThongBao.GuiThongBao.TelegramAsync(client, token, chatId, text, ct);
    }
}
