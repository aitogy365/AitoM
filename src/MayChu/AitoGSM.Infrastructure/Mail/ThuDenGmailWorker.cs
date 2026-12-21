using AitoGSM.Infrastructure.Persistence;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Auth.OAuth2.Flows;
using Google.Apis.Auth.OAuth2.Responses;
using Google.Apis.Gmail.v1;
using Google.Apis.Gmail.v1.Data;
using Google.Apis.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AitoGSM.Infrastructure.Mail;

/// <summary>
/// WEB-06: đọc định kỳ hộp thư Gmail bằng Gmail API, chỉ quyền đọc (gmail.readonly) – không đánh dấu đã đọc, không xóa, không gửi.
/// Cấu hình (bí mật đặt trên máy chủ, KHÔNG đưa vào repo): Gmail:ClientId, Gmail:ClientSecret, Gmail:RefreshToken.
/// Gmail:Mailbox (mặc định me = tài khoản đã cấp quyền), Gmail:Query (mặc định in:inbox newer_than:14d), Gmail:PollSeconds (mặc định 120).
/// Thư đã lưu được bỏ qua theo mã thư Gmail (khóa duy nhất), nên đọc lặp hoặc nhiều tiến trình cùng đọc không tạo bản trùng.
/// </summary>
public sealed class ThuDenGmailWorker(IServiceScopeFactory scopes, IConfiguration cfg, TimeProvider clock, ILogger<ThuDenGmailWorker> log)
    : BackgroundService
{
    private const string Me = "me";
    private GmailService? _gmail;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (string.IsNullOrWhiteSpace(cfg["Gmail:RefreshToken"]))
        {
            log.LogWarning("Thư đến Gmail: đã bật nhưng thiếu Gmail:RefreshToken – không đọc thư.");
            return;
        }
        var poll = TimeSpan.FromSeconds(Math.Max(30, cfg.GetValue("Gmail:PollSeconds", 120)));
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await PollOnceAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { log.LogError(ex, "Thư đến Gmail: lần đọc lỗi, sẽ thử lại sau {Giay}s", poll.TotalSeconds); }
            await Task.Delay(poll, stoppingToken);
        }
    }

    internal async Task PollOnceAsync(CancellationToken ct)
    {
        _gmail ??= TaoDichVu();
        var req = _gmail.Users.Messages.List(Me);
        req.Q = cfg["Gmail:Query"] is { Length: > 0 } q ? q : "in:inbox newer_than:14d";
        req.MaxResults = 50;
        var listed = await req.ExecuteAsync(ct);
        var ids = (listed.Messages ?? []).Select(m => m.Id).Where(id => !string.IsNullOrEmpty(id)).ToList();
        if (ids.Count == 0) return;

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var daCo = await db.ThuDens.Where(x => ids.Contains(x.GmailMessageId)).Select(x => x.GmailMessageId).ToListAsync(ct);
        var moi = ids.Except(daCo).ToList();
        if (moi.Count == 0) return;

        var now = clock.GetUtcNow();
        foreach (var id in moi)
        {
            var get = _gmail.Users.Messages.Get(Me, id);
            get.Format = UsersResource.MessagesResource.GetRequest.FormatEnum.Full;
            var msg = await get.ExecuteAsync(ct);
            db.ThuDens.Add(ChuyenDoi(msg, now));
        }
        try
        {
            await db.SaveChangesAsync(ct);
            log.LogInformation("Thư đến Gmail: đã lưu {So} thư mới", moi.Count);
        }
        catch (DbUpdateException ex)
        {
            // Tiến trình khác vừa lưu cùng thư (khóa duy nhất) – lần đọc sau sẽ thấy đã có, không mất dữ liệu.
            log.LogWarning(ex, "Thư đến Gmail: có thư đã được tiến trình khác lưu, bỏ qua lần này");
        }
    }

    internal static ThuDen ChuyenDoi(Message msg, DateTimeOffset now)
    {
        var headers = msg.Payload?.Headers ?? [];
        string? Header(string n) => headers.FirstOrDefault(x => string.Equals(x.Name, n, StringComparison.OrdinalIgnoreCase))?.Value;
        var (name, addr) = ThuDenPhanTich.TachNguoiGui(Header("From"));
        return new ThuDen
        {
            ThuDenId = Guid.CreateVersion7(),
            GmailMessageId = msg.Id ?? "",
            GmailThreadId = ThuDenPhanTich.Cat(msg.ThreadId, 64),
            FromAddress = addr.Length > 0 ? addr : "(không rõ)",
            FromName = name,
            Subject = ThuDenPhanTich.Cat(Header("Subject"), ThuDenPhanTich.SubjectMax) ?? "(không có tiêu đề)",
            ReceivedAt = msg.InternalDate is long ms ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : now,
            BodyText = ThuDenPhanTich.Cat(TimVanBan(msg.Payload), ThuDenPhanTich.BodyMax),
            HasAttachments = CoTepDinhKem(msg.Payload),
            FetchedAt = now,
        };
    }

    /// <summary>Lấy phần text/plain đầu tiên (duyệt đệ quy các phần con).</summary>
    public static string? TimVanBan(MessagePart? p)
    {
        if (p is null) return null;
        if (string.Equals(p.MimeType, "text/plain", StringComparison.OrdinalIgnoreCase) && p.Body?.Data is { Length: > 0 } d)
        {
            var t = ThuDenPhanTich.GiaiMaBase64Url(d);
            if (!string.IsNullOrWhiteSpace(t)) return t;
        }
        foreach (var c in p.Parts ?? [])
        {
            var t = TimVanBan(c);
            if (!string.IsNullOrWhiteSpace(t)) return t;
        }
        return null;
    }

    public static bool CoTepDinhKem(MessagePart? p) =>
        p is not null && (!string.IsNullOrEmpty(p.Filename) || (p.Parts ?? []).Any(CoTepDinhKem));

    private GmailService TaoDichVu()
    {
        var flow = new GoogleAuthorizationCodeFlow(new GoogleAuthorizationCodeFlow.Initializer
        {
            ClientSecrets = new ClientSecrets { ClientId = cfg["Gmail:ClientId"], ClientSecret = cfg["Gmail:ClientSecret"] },
            Scopes = [GmailService.Scope.GmailReadonly],
        });
        var cred = new UserCredential(flow, "mailbox", new TokenResponse { RefreshToken = cfg["Gmail:RefreshToken"] });
        return new GmailService(new BaseClientService.Initializer { HttpClientInitializer = cred, ApplicationName = "AitoGSM" });
    }
}
