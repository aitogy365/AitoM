using AitoGSM.Domain.CongKhai;
using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.ThongBao;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AitoGSM.Infrastructure.CongKhai;

/// <summary>
/// WEB-05 (AITOGY-GSM-WEB-R01): lưu khách liên hệ vào crm.lead + ghi nhật ký tiếp nhận, rồi báo ngay qua Email (Smtp:*, người nhận Web:LeadEmailTo)
/// và Telegram (bot/chat riêng: Web:TelegramBotToken, Web:TelegramChatId). Bản ghi được lưu TRƯỚC khi gửi – gửi thất bại chỉ ghi trạng thái,
/// không làm mất bản ghi. Mẫu câu cố định (KhachLienHe.MauThongBao), không do AI sinh.
/// </summary>
public sealed class LeadService(AitoDbContext db, AccessService access, IConfiguration cfg, IHttpClientFactory http, IHostEnvironment env,
    TimeProvider clock, ILogger<LeadService> log)
{
    public const string TelegramClient = "web-telegram";

    public sealed record TepVao(byte[] NoiDung, string TenGoc, string Loai);

    /// <summary>Thư mục lưu tệp đính kèm – NGOÀI wwwroot (mặc định &lt;content root&gt;/du-lieu/lien-he).</summary>
    public string ThuMucTep => Path.GetFullPath(cfg["Web:LeadUploadDir"] is { Length: > 0 } d ? d : Path.Combine(env.ContentRootPath, "du-lieu", "lien-he"));

    public async Task<Guid> TiepNhanAsync(KhachLienHe.DuLieu d, TepVao? tep, (string? Source, string? Medium, string? Campaign, string? Content) utm,
        string? trangNguon, string correlationId, CancellationToken ct)
    {
        static string? G(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : (s.Trim().Length > max ? s.Trim()[..max] : s.Trim());
        var lead = new Lead
        {
            LeadId = Guid.CreateVersion7(), ReceivedAt = clock.GetUtcNow(),
            FullName = d.HoTen!.Trim(), Phone = d.SoDienThoai!.Trim(), Email = G(d.Email, 200), Organization = G(d.DonVi, 200),
            Need = string.IsNullOrEmpty(d.NhuCau) ? "khac" : d.NhuCau, Project = G(d.CongTrinh, 20), PreferredTime = G(d.ThoiGianMongMuon, 100),
            Message = G(d.LoiNhan, 2000), Consent = d.DongY,
            UtmSource = G(utm.Source, 200), UtmMedium = G(utm.Medium, 200), UtmCampaign = G(utm.Campaign, 200), UtmContent = G(utm.Content, 200),
            SourcePage = G(trangNguon, 300),
        };
        if (tep is not null)
        {
            var dir = ThuMucTep;
            Directory.CreateDirectory(dir);
            var ten = $"{lead.LeadId:N}.{tep.Loai}"; // tên do máy chủ đặt – không dùng tên/đường dẫn người dùng gửi
            await File.WriteAllBytesAsync(Path.Combine(dir, ten), tep.NoiDung, ct);
            (lead.FileStoredName, lead.FileType, lead.FileSize, lead.FileOriginalName) = (ten, tep.Loai, tep.NoiDung.LongLength, G(tep.TenGoc, 255));
        }
        db.Leads.Add(lead);
        access.Audit("cong-khai", "LEAD_RECEIVED", "lead", lead.LeadId, null,
            new { nhuCau = lead.Need, maVideo = lead.UtmContent, coTep = lead.FileStoredName is not null, trangNguon = lead.SourcePage }, correlationId);
        await db.SaveChangesAsync(ct);
        log.LogInformation("Khách liên hệ {LeadId}: nhu cầu {Need}, mã video {Utm}", lead.LeadId, lead.Need, lead.UtmContent);

        await ThongBaoAsync(lead, ct);
        return lead.LeadId;
    }

    private async Task ThongBaoAsync(Lead lead, CancellationToken ct)
    {
        var (tieuDe, noiDung) = KhachLienHe.MauThongBao(lead.Need, lead.FullName, lead.Phone, lead.UtmContent, lead.Email, lead.Organization, lead.LeadId);
        var loi = new List<string>();

        var to = cfg["Web:LeadEmailTo"];
        if (!GuiThongBao.SmtpDaCauHinh(cfg) || string.IsNullOrWhiteSpace(to)) lead.EmailStatus = "NOT_CONFIGURED";
        else
        {
            try { await GuiThongBao.ThuAsync(cfg, to, tieuDe, noiDung, ct); lead.EmailStatus = "SENT"; }
            catch (Exception ex) when (ex is not OperationCanceledException) { lead.EmailStatus = "FAILED"; loi.Add("Email: " + ex.Message); }
        }

        var token = cfg["Web:TelegramBotToken"]; var chat = cfg["Web:TelegramChatId"];
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(chat)) lead.TelegramStatus = "NOT_CONFIGURED";
        else
        {
            try
            {
                using var client = http.CreateClient(TelegramClient);
                await GuiThongBao.TelegramAsync(client, token, chat, tieuDe + "\n\n" + noiDung, ct, cfg["Web:TelegramApiBase"] ?? "https://api.telegram.org");
                lead.TelegramStatus = "SENT";
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { lead.TelegramStatus = "FAILED"; loi.Add("Telegram: " + ex.Message); }
        }

        if (loi.Count > 0)
        {
            var tg = string.Join(" | ", loi);
            lead.NotifyError = tg.Length > 1000 ? tg[..1000] : tg;
            log.LogWarning("Khách liên hệ {LeadId}: gửi thông báo lỗi – {Err}", lead.LeadId, lead.NotifyError);
        }
        await db.SaveChangesAsync(CancellationToken.None); // bản ghi đã lưu ở trên; đây chỉ cập nhật trạng thái gửi
    }
}
