using System.Net.Http.Json;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using MimeKit;

namespace AitoGSM.Infrastructure.ThongBao;

/// <summary>
/// Gửi thư (Smtp:*) và tin Telegram – hạ tầng dùng chung của Dam Safe (DamSafeNotifier) và khách liên hệ công khai (WEB-05).
/// Tách nguyên văn từ DamSafeNotifier (20/12/2026), không đổi hành vi.
/// </summary>
public static class GuiThongBao
{
    public static bool SmtpDaCauHinh(IConfiguration cfg) => !string.IsNullOrWhiteSpace(cfg["Smtp:Host"]);

    public static async Task ThuAsync(IConfiguration cfg, string to, string subject, string body, CancellationToken ct)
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

    public static async Task TelegramAsync(HttpClient client, string token, string chatId, string text, CancellationToken ct, string apiBase = "https://api.telegram.org")
    {
        client.Timeout = TimeSpan.FromSeconds(20);
        var res = await client.PostAsJsonAsync($"{apiBase.TrimEnd('/')}/bot{token}/sendMessage", new { chat_id = chatId, text, disable_web_page_preview = true }, ct);
        if (!res.IsSuccessStatusCode) throw new InvalidOperationException($"Telegram trả {(int)res.StatusCode}: {await res.Content.ReadAsStringAsync(ct)}");
    }
}
