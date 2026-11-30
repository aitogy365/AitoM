using System.Net.Http.Json;
using AitoMonitoring.Infrastructure.Persistence;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MimeKit;

namespace AitoMonitoring.Infrastructure.DamSafe;

/// <summary>
/// Gửi thông báo sự kiện (QĐ Q6: Email + Telegram; SMS sau). Kênh chính trước; tất cả kênh chính thất bại → kênh dự phòng (R07.5 TC-14); mọi lần gửi ghi
/// nhật ký giao nhận (E_DELIVERY_FAILED). Nội dung = mẫu câu đã duyệt của sự kiện (không do AI sinh – R07.5 §5). Cấu hình máy chủ: Smtp:* (dùng chung
/// với truyền dữ liệu), DamSafe:TelegramBotToken.
/// </summary>
public sealed class DamSafeNotifier(AitoDbContext db, IConfiguration cfg, IHttpClientFactory http, TimeProvider clock, ILogger<DamSafeNotifier> log)
{
    public async Task<int> SendAsync(SafetyEvent e, string reason, bool urgent, CancellationToken ct)
    {
        var chans = await db.NotifyChannels.AsNoTracking().Where(c => c.ProjectId == e.ProjectId && c.Enabled).ToListAsync(ct);
        var rank = Math.Max(e.LevelRank, urgent ? int.MaxValue : 0);
        var primary = chans.Where(c => !c.IsBackup && c.MinRank <= rank).ToList();
        var backup = chans.Where(c => c.IsBackup && c.MinRank <= rank).ToList();
        var (subject, body) = Compose(e, reason);
        var ok = 0;
        foreach (var c in primary) if (await TryAsync(e, c, reason, subject, body, ct)) ok++;
        // dự phòng: khi không có kênh chính nào thành công (kể cả không có kênh chính) – hoặc chuyển cấp
        if (ok == 0 || reason == "ESCALATE")
            foreach (var c in backup) if (await TryAsync(e, c, reason, subject, body, ct)) ok++;
        if (primary.Count == 0 && backup.Count == 0)
        {
            db.NotifyDeliveries.Add(new() { DeliveryId = Guid.CreateVersion7(), EventId = e.EventId, ProjectId = e.ProjectId, Kind = "NONE", Reason = reason, Attempt = 1,
                Status = "SKIPPED", Error = "Dự án chưa khai báo kênh thông báo phù hợp cấp này", At = clock.GetUtcNow() });
            await db.SaveChangesAsync(ct);
        }
        return ok;
    }

    public static (string Subject, string Body) Compose(SafetyEvent e, string reason)
    {
        var pre = reason == "ESCALATE" ? "[CHUYỂN CẤP] " : reason == "TEST" ? "[THỬ] " : "";
        var lvl = e.LevelLabel ?? (e.LevelRank > 0 ? $"Cấp {e.LevelRank}" : "Cần xác minh");
        return ($"{pre}[{lvl}] {e.TitleVi}", $"{pre}{e.MessageVi}\n\nMã sự kiện: {e.EventId}\nTrạng thái xử lý: {e.Status}\n" +
            "Phần mềm hỗ trợ cảnh báo – KHÔNG phải kết luận an toàn đập. Làm theo kế hoạch ứng phó đã được phê duyệt.");
    }

    private async Task<bool> TryAsync(SafetyEvent e, NotifyChannel c, string reason, string subject, string body, CancellationToken ct)
    {
        var attempt = await db.NotifyDeliveries.CountAsync(d => d.EventId == e.EventId && d.ChannelId == c.ChannelId, ct) + 1;
        string status = "SENT"; string? err = null;
        try
        {
            if (c.Kind == "EMAIL") await MailAsync(c.Target, subject, body, ct);
            else await TelegramAsync(c.Target, subject + "\n\n" + body, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            status = "FAILED"; err = ex.Message;
            log.LogWarning("Dam Safe: gửi {Kind} tới {Label} thất bại: {Err}", c.Kind, c.Label, ex.Message);
        }
        db.NotifyDeliveries.Add(new() { DeliveryId = Guid.CreateVersion7(), EventId = e.EventId, ProjectId = e.ProjectId, ChannelId = c.ChannelId, Kind = c.Kind, Reason = reason,
            Attempt = attempt, Status = status, Error = err, At = clock.GetUtcNow() });
        await db.SaveChangesAsync(ct);
        return status == "SENT";
    }

    private async Task MailAsync(string to, string subject, string body, CancellationToken ct)
    {
        var host = cfg["Smtp:Host"];
        if (string.IsNullOrWhiteSpace(host)) throw new InvalidOperationException("Máy chủ chưa cấu hình gửi thư (Smtp:Host)");
        var msg = new MimeMessage();
        msg.From.Add(MailboxAddress.Parse(cfg["Smtp:From"] ?? cfg["Smtp:User"] ?? "no-reply@aitogy.vn"));
        msg.To.AddRange(InternetAddressList.Parse(to.Replace(';', ',')));
        msg.Subject = subject; msg.Body = new TextPart("plain") { Text = body };
        using var smtp = new SmtpClient { Timeout = 20000 };
        await smtp.ConnectAsync(host, cfg.GetValue("Smtp:Port", 587), SecureSocketOptions.Auto, ct);
        if (cfg["Smtp:User"] is { Length: > 0 } user) await smtp.AuthenticateAsync(user, cfg["Smtp:Password"] ?? "", ct);
        await smtp.SendAsync(new MailKit.SendRequest(msg), ct);
        await smtp.DisconnectAsync(true, ct);
    }

    private async Task TelegramAsync(string chatId, string text, CancellationToken ct)
    {
        var token = cfg["DamSafe:TelegramBotToken"];
        if (string.IsNullOrWhiteSpace(token)) throw new InvalidOperationException("Máy chủ chưa cấu hình Telegram (DamSafe:TelegramBotToken)");
        using var client = http.CreateClient("damsafe-telegram");
        client.Timeout = TimeSpan.FromSeconds(20);
        var res = await client.PostAsJsonAsync($"https://api.telegram.org/bot{token}/sendMessage", new { chat_id = chatId, text, disable_web_page_preview = true }, ct);
        if (!res.IsSuccessStatusCode) throw new InvalidOperationException($"Telegram trả {(int)res.StatusCode}: {await res.Content.ReadAsStringAsync(ct)}");
    }
}
