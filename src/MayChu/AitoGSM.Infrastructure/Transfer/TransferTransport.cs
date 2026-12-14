using System.Net.Http.Headers;
using System.Text;
using AitoMonitoring.Infrastructure.Persistence;
using FluentFTP;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using MimeKit;
using Renci.SshNet;

namespace AitoMonitoring.Infrastructure.Transfer;

/// <summary>Lỗi truyền có thông điệp dễ hiểu (hiện ở nhật ký truyền).</summary>
public sealed class TransferException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Đường truyền tới cơ quan. Tách giao diện để kiểm thử thay bằng bản giả.</summary>
public interface ITransferTransport
{
    /// <summary>Gửi các tệp/gói tin; ném <see cref="TransferException"/> khi thất bại (không gửi nửa chừng mà báo thành công).</summary>
    Task SendAsync(TransferDestination d, string? secret, IReadOnlyList<TransferPayload> files, CancellationToken ct);
    /// <summary>Kiểm tra kết nối/đăng nhập, KHÔNG gửi số liệu (Phụ lục III cấm truyền trùng). Trả mô tả kết quả.</summary>
    Task<string> TestAsync(TransferDestination d, string? secret, CancellationToken ct);
}

/// <summary>FTP / FTPS (FluentFTP) · SFTP (SSH.NET) · HTTPS (HttpClient) · Email (MailKit, máy chủ SMTP cấu hình ở Smtp:*).</summary>
public sealed class TransferTransport(IHttpClientFactory http, IConfiguration cfg) : ITransferTransport
{
    public const string HttpClientName = "transfer";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    public async Task SendAsync(TransferDestination d, string? secret, IReadOnlyList<TransferPayload> files, CancellationToken ct)
    {
        if (files.Count == 0) return;
        try
        {
            switch (d.Protocol)
            {
                case "FTP" or "FTPS":
                {
                    await using var c = await FtpAsync(d, secret, ct);
                    foreach (var f in files)
                    {
                        var final = Remote(d, f.FileName); var tmp = final + ".tmp";
                        var st = await c.UploadBytes(f.Content, tmp, FtpRemoteExists.Overwrite, true, null, ct);
                        if (st != FtpStatus.Success) throw new TransferException($"Không tải được tệp {f.FileName} lên máy chủ FTP.");
                        if (!await c.MoveFile(tmp, final, FtpRemoteExists.Overwrite, ct)) throw new TransferException($"Không đổi được tên tệp tạm thành {f.FileName}.");
                    }
                    await c.Disconnect(ct);
                    break;
                }
                case "SFTP":
                    await Task.Run(() =>
                    {
                        using var c = Sftp(d, secret);
                        c.Connect();
                        foreach (var f in files)
                        {
                            var final = Remote(d, f.FileName); var tmp = final + ".tmp";
                            using (var ms = new MemoryStream(f.Content)) c.UploadFile(ms, tmp, true);
                            if (c.Exists(final)) c.DeleteFile(final);
                            c.RenameFile(tmp, final);
                        }
                        c.Disconnect();
                    }, ct);
                    break;
                case "HTTPS":
                {
                    var client = http.CreateClient(HttpClientName);
                    foreach (var f in files)
                    {
                        using var req = new HttpRequestMessage(HttpMethod.Post, Url(d)) { Content = new ByteArrayContent(f.Content) };
                        req.Content.Headers.ContentType = new MediaTypeHeaderValue(f.ContentType) { CharSet = "utf-8" };
                        Auth(req, d, secret);
                        using var res = await client.SendAsync(req, ct);
                        if (!res.IsSuccessStatusCode)
                        {
                            var body = await res.Content.ReadAsStringAsync(ct);
                            throw new TransferException($"Máy chủ cơ quan trả HTTP {(int)res.StatusCode}: {(body.Length > 300 ? body[..300] : body)}");
                        }
                    }
                    break;
                }
                case "EMAIL":
                    await MailAsync(d, $"[AitoMonitoring] Số liệu quan trắc {d.ProvinceCode}_{d.FacilityCode}",
                        $"Kính gửi {d.Agency},\r\n\r\nĐính kèm số liệu quan trắc tự động của công trình {d.FacilityCode} ({files.Count} tệp, giờ GMT+7).\r\n\r\nAitoMonitoring – AITOGY",
                        files, ct);
                    break;
                default: throw new TransferException($"Cách truyền không hỗ trợ: {d.Protocol}");
            }
        }
        catch (TransferException) { throw; }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) { throw new TransferException(Friendly(d, ex), ex); }
    }

    public async Task<string> TestAsync(TransferDestination d, string? secret, CancellationToken ct)
    {
        try
        {
            switch (d.Protocol)
            {
                case "FTP" or "FTPS":
                {
                    await using var c = await FtpAsync(d, secret, ct);
                    var dir = string.IsNullOrWhiteSpace(d.RemotePath) ? "/" : d.RemotePath!;
                    var exists = await c.DirectoryExists(dir, ct);
                    await c.Disconnect(ct);
                    return exists ? $"Đăng nhập {d.Protocol} được; thư mục {dir} có sẵn." : $"Đăng nhập {d.Protocol} được; thư mục {dir} CHƯA có (sẽ tự tạo khi gửi).";
                }
                case "SFTP":
                    return await Task.Run(() =>
                    {
                        using var c = Sftp(d, secret);
                        c.Connect();
                        var dir = string.IsNullOrWhiteSpace(d.RemotePath) ? "." : d.RemotePath!;
                        var exists = c.Exists(dir);
                        c.Disconnect();
                        return exists ? $"Đăng nhập SFTP được; thư mục {dir} có sẵn." : $"Đăng nhập SFTP được; thư mục {dir} CHƯA có.";
                    }, ct);
                case "HTTPS":
                {
                    // Không gửi số liệu khi thử (cấm truyền trùng): chỉ kiểm tra tên miền, chứng chỉ TLS và máy chủ có trả lời.
                    using var req = new HttpRequestMessage(HttpMethod.Options, Url(d));
                    Auth(req, d, secret);
                    using var res = await http.CreateClient(HttpClientName).SendAsync(req, ct);
                    return $"Kết nối HTTPS được (chứng chỉ hợp lệ); máy chủ trả HTTP {(int)res.StatusCode} cho yêu cầu thử (không gửi số liệu).";
                }
                case "EMAIL":
                    await MailAsync(d, "[AitoMonitoring] Thư thử kết nối", "Thư thử cấu hình gửi số liệu quan trắc – không kèm số liệu.", [], ct);
                    return $"Đã gửi thư thử tới {d.EmailTo}.";
                default: throw new TransferException($"Cách truyền không hỗ trợ: {d.Protocol}");
            }
        }
        catch (TransferException) { throw; }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) { throw new TransferException(Friendly(d, ex), ex); }
    }

    // ------------------------------------------------------------------ tiện ích
    private static async Task<AsyncFtpClient> FtpAsync(TransferDestination d, string? secret, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(d.Host)) throw new TransferException("Chưa nhập địa chỉ máy chủ FTP.");
        var c = new AsyncFtpClient(d.Host, d.Username ?? "anonymous", secret ?? "", d.Port ?? 21);
        c.Config.EncryptionMode = d.Protocol == "FTPS" ? FtpEncryptionMode.Explicit : FtpEncryptionMode.None;
        c.Config.ConnectTimeout = (int)Timeout.TotalMilliseconds;
        c.Config.ReadTimeout = (int)Timeout.TotalMilliseconds;
        c.Config.DataConnectionConnectTimeout = (int)Timeout.TotalMilliseconds;
        c.Config.DataConnectionReadTimeout = (int)Timeout.TotalMilliseconds;
        await c.Connect(ct);
        return c;
    }

    private static SftpClient Sftp(TransferDestination d, string? secret)
    {
        if (string.IsNullOrWhiteSpace(d.Host)) throw new TransferException("Chưa nhập địa chỉ máy chủ SFTP.");
        var c = new SftpClient(d.Host, d.Port ?? 22, d.Username ?? "", secret ?? "");
        c.ConnectionInfo.Timeout = Timeout;
        c.OperationTimeout = Timeout;
        return c;
    }

    private static string Remote(TransferDestination d, string file)
    {
        var dir = (d.RemotePath ?? "").Trim();
        return dir.Length == 0 ? file : dir.TrimEnd('/') + "/" + file;
    }

    private static Uri Url(TransferDestination d) =>
        Uri.TryCreate(d.Url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps ? u
            : throw new TransferException("Địa chỉ dịch vụ phải là https://… (Phụ lục III: truyền qua Web Service an toàn).");

    private static void Auth(HttpRequestMessage req, TransferDestination d, string? secret)
    {
        switch (d.AuthMode)
        {
            case "BEARER" when !string.IsNullOrEmpty(secret): req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret); break;
            case "BASIC":
                req.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{d.Username}:{secret}")));
                break;
        }
    }

    private async Task MailAsync(TransferDestination d, string subject, string body, IReadOnlyList<TransferPayload> files, CancellationToken ct)
    {
        var host = cfg["Smtp:Host"];
        if (string.IsNullOrWhiteSpace(host)) throw new TransferException("Máy chủ chưa cấu hình gửi thư (Smtp:Host). Liên hệ AITOGY để khai báo máy chủ SMTP.");
        if (string.IsNullOrWhiteSpace(d.EmailTo)) throw new TransferException("Chưa nhập địa chỉ email nhận.");
        var msg = new MimeMessage();
        msg.From.Add(MailboxAddress.Parse(cfg["Smtp:From"] ?? cfg["Smtp:User"] ?? "no-reply@aitogy.vn"));
        msg.To.AddRange(InternetAddressList.Parse(d.EmailTo.Replace(';', ',')));
        msg.Subject = subject;
        var b = new BodyBuilder { TextBody = body };
        foreach (var f in files) b.Attachments.Add(f.FileName, f.Content, ContentType.Parse(f.ContentType));
        msg.Body = b.ToMessageBody();
        using var smtp = new SmtpClient { Timeout = (int)Timeout.TotalMilliseconds };
        await smtp.ConnectAsync(host, cfg.GetValue("Smtp:Port", 587), SecureSocketOptions.Auto, ct);
        if (cfg["Smtp:User"] is { Length: > 0 } user) await smtp.AuthenticateAsync(user, cfg["Smtp:Password"] ?? "", ct);
        await smtp.SendAsync(new MailKit.SendRequest(msg), ct); // MailKit 5: gửi qua SendRequest
        await smtp.DisconnectAsync(true, ct);
    }

    private static string Friendly(TransferDestination d, Exception ex) => ex switch
    {
        System.Net.Sockets.SocketException or TimeoutException => $"Không kết nối được tới {d.Host ?? d.Url} (sai địa chỉ/cổng, tường lửa hoặc máy chủ cơ quan không trả lời): {ex.Message}",
        Renci.SshNet.Common.SshAuthenticationException => "Sai tên đăng nhập hoặc mật khẩu SFTP.",
        FluentFTP.Exceptions.FtpAuthenticationException => "Sai tên đăng nhập hoặc mật khẩu FTP.",
        AuthenticationException => $"Lỗi xác thực / chứng chỉ: {ex.Message}",
        HttpRequestException h => $"Không gọi được dịch vụ của cơ quan: {h.Message}",
        _ => $"{ex.GetType().Name}: {ex.Message}",
    };
}
