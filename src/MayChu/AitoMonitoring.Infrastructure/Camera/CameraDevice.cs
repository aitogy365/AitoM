using System.Net;
using System.Net.Http.Headers;
using System.Text;
using AitoMonitoring.Domain.Camera;

namespace AitoMonitoring.Infrastructure.Camera;

/// <summary>Đích nối: camera / đầu ghi trong LAN công trường, đi qua máy thu thập <see cref="MachineId"/>.</summary>
public sealed record CameraTarget(Guid MachineId, string Host, int OnvifPort, string OnvifPath, int RtspPort, IReadOnlyList<string> Networks, string? User, string? Password);

/// <summary>Kết quả hỏi ONVIF: thông tin thiết bị, các kênh (mỗi nguồn video), đường RTSP, ảnh chụp, PTZ.</summary>
public sealed record OnvifProbe(OnvifDeviceInfo Info, IReadOnlyList<OnvifChannel> Channels, string? PtzXAddr, bool Replay);
public sealed record OnvifChannel(int Number, string Source, string MainProfile, string? SubProfile, string? MainUri, string? SubUri, string? SnapshotUri, string? Codec, int Width, int Height, bool Ptz);

/// <summary>
/// Bộ kết nối thiết bị (AC-CONNECT-01): ONVIF chung (mọi hãng) → RTSP mẫu theo hãng (dự phòng). Mọi kết nối đi qua đường hầm của máy thu thập;
/// tài khoản dùng cho cả WS-Security (ONVIF) và HTTP Digest (một số hãng dùng HTTP Digest thay WS-Security). Không dò mật khẩu: sai một lần → AUTH_FAILED.
/// </summary>
public sealed class CameraDevice(CameraTunnelBroker broker, TimeProvider clock)
{
    private HttpClient Http(CameraTarget t, TimeSpan timeout)
    {
        var h = new SocketsHttpHandler
        {
            ConnectCallback = async (ctx, ct) => await broker.OpenAsync(t.MachineId, ctx.DnsEndPoint.Host, ctx.DnsEndPoint.Port, t.Networks, ct),
            MaxConnectionsPerServer = 1, PooledConnectionIdleTimeout = TimeSpan.FromSeconds(5), AllowAutoRedirect = false, UseProxy = false,
            Credentials = t.User is null ? null : new NetworkCredential(t.User, t.Password ?? ""), PreAuthenticate = false,
        };
        return new HttpClient(h, disposeHandler: true) { Timeout = timeout };
    }

    /// <summary>XAddr thiết bị tự báo có thể mang IP/tên khác (NAT nội bộ) – luôn đi về đúng IP đã kiểm, giữ cổng + đường dẫn.</summary>
    private static Uri Fix(CameraTarget t, string? xaddr, string fallbackPath)
    {
        if (Uri.TryCreate(xaddr, UriKind.Absolute, out var u) && u.Scheme is "http")
            return new UriBuilder(u) { Host = t.Host }.Uri;
        return new Uri($"http://{t.Host}:{t.OnvifPort}{fallbackPath}");
    }

    private async Task<string> Soap(HttpClient http, Uri url, string body, CameraTarget t, TimeSpan offset, bool auth, CancellationToken ct)
    {
        var env = Onvif.Envelope(body, auth ? t.User : null, t.Password, clock.GetUtcNow() + offset);
        using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(env, Encoding.UTF8) };
        req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/soap+xml") { CharSet = "utf-8" };
        HttpResponseMessage res;
        try { res = await http.SendAsync(req, ct); }
        catch (CameraException) { throw; }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new CameraException(CamError.Timeout, "Camera không trả lời kịp thời."); }
        catch (HttpRequestException ex) when (ex.InnerException is CameraException ce) { throw ce; }
        catch (HttpRequestException) { throw new CameraException(CamError.Unreachable, "Không nối được tới camera."); }
        using (res)
        {
            var text = await res.Content.ReadAsStringAsync(ct);
            if (res.StatusCode == HttpStatusCode.Unauthorized) throw new CameraException(CamError.AuthFailed, "Camera yêu cầu đăng nhập.");
            if (Onvif.FaultCode(text) is { } fault) throw new CameraException(fault, fault == CamError.AuthFailed ? "Sai tài khoản camera." : "Camera từ chối yêu cầu ONVIF.");
            if (!res.IsSuccessStatusCode) throw new CameraException(CamError.VideoUnavailable, $"ONVIF trả HTTP {(int)res.StatusCode}.");
            return text;
        }
    }

    /// <summary>Thiết bị có ONVIF không (hỏi giờ – không cần đăng nhập theo chuẩn). Trả độ lệch giờ thiết bị so với máy chủ.</summary>
    public async Task<TimeSpan?> OnvifTimeAsync(CameraTarget t, CancellationToken ct)
    {
        using var http = Http(t with { User = null }, TimeSpan.FromSeconds(12));
        try
        {
            var x = await Soap(http, Fix(t, null, t.OnvifPath), Onvif.GetSystemDateAndTime, t with { User = null }, TimeSpan.Zero, false, ct);
            return Onvif.ParseSystemTime(x) is { } dev ? dev - clock.GetUtcNow() : TimeSpan.Zero;
        }
        catch (CameraException ex) when (ex.Code is CamError.VideoUnavailable or CamError.Unreachable or CamError.Timeout) { return null; }
        catch (CameraException ex) when (ex.Code == CamError.AuthFailed) { return TimeSpan.Zero; } // có ONVIF nhưng khóa cả lệnh hỏi giờ
        catch (System.Xml.XmlException) { return null; }
    }

    /// <summary>Hỏi đầy đủ ONVIF (cần đăng nhập): thông tin, khả năng, các kênh + URI luồng chính / phụ + ảnh chụp.</summary>
    public async Task<OnvifProbe> OnvifProbeAsync(CameraTarget t, TimeSpan offset, CancellationToken ct)
    {
        using var http = Http(t, TimeSpan.FromSeconds(15));
        var dev = Fix(t, null, t.OnvifPath);
        var info = Onvif.ParseDeviceInfo(await Soap(http, dev, Onvif.GetDeviceInformation, t, offset, true, ct));
        var caps = Onvif.ParseCapabilities(await Soap(http, dev, Onvif.GetCapabilities, t, offset, true, ct));
        var media = Fix(t, caps.Media, t.OnvifPath);
        var profiles = Onvif.ParseProfiles(await Soap(http, media, Onvif.GetProfiles, t, offset, true, ct));
        if (profiles.Count == 0) throw new CameraException(CamError.VideoUnavailable, "Thiết bị không có cấu hình luồng video (ONVIF profile).");
        var list = new List<OnvifChannel>(); var n = 0;
        foreach (var (src, main, sub) in Onvif.Channels(profiles).Take(64))
        {
            n++;
            async Task<string?> Uri(string body) { try { return Onvif.ParseUri(await Soap(http, media, body, t, offset, true, ct)); } catch (CameraException ex) when (ex.Code != CamError.AuthFailed) { return null; } }
            var mu = await Uri(Onvif.GetStreamUri(main.Token));
            var su = sub is null ? null : await Uri(Onvif.GetStreamUri(sub.Token));
            var snap = await Uri(Onvif.GetSnapshotUri((sub ?? main).Token));
            list.Add(new(n, src, main.Token, sub?.Token, mu, su, snap, Norm(main.Encoding), main.Width, main.Height, main.HasPtz && caps.Ptz is not null));
        }
        return new(info, list, caps.Ptz, caps.Replay is not null);
    }

    private static string? Norm(string? enc) => enc?.ToUpperInvariant() switch { "H264" => "H264", "H265" or "HEVC" => "H265", "JPEG" => "MJPEG", var x => x };

    /// <summary>DESCRIBE RTSP qua đường hầm: kiểm đăng nhập + codec thật (SDP). 401 lần 2 → AUTH_FAILED (không thử tiếp).</summary>
    public async Task<string> RtspCodecAsync(CameraTarget t, string pathAndQuery, CancellationToken ct)
    {
        await using var s = await broker.OpenAsync(t.MachineId, t.Host, t.RtspPort, t.Networks, ct);
        var url = $"rtsp://{t.Host}:{t.RtspPort}{pathAndQuery}";
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct); cts.CancelAfter(TimeSpan.FromSeconds(12));
        var r = await Exchange(s, Rtsp.Describe(url, 1, null), cts.Token);
        if (r.Status == 401)
        {
            if (t.User is null) throw new CameraException(CamError.AuthFailed, "Camera yêu cầu đăng nhập.");
            var auth = Rtsp.Authorization(r.Headers.GetValueOrDefault("WWW-Authenticate"), "DESCRIBE", url, t.User, t.Password ?? "")
                ?? throw new CameraException(CamError.AuthFailed, "Kiểu xác thực RTSP không hỗ trợ.");
            r = await Exchange(s, Rtsp.Describe(url, 2, auth), cts.Token);
            if (r.Status == 401) throw new CameraException(CamError.AuthFailed, "Sai tài khoản camera.");
        }
        if (r.Status == 404) throw new CameraException(CamError.VideoUnavailable, "Không có luồng video tại đường dẫn này.");
        if (r.Status != 200) throw new CameraException(CamError.VideoUnavailable, $"RTSP trả {r.Status}.");
        return Rtsp.VideoCodec(r.Body) ?? throw new CameraException(CamError.VideoUnavailable, "Luồng không có video.");
    }

    private static async Task<RtspResponse> Exchange(Stream s, string request, CancellationToken ct)
    {
        try
        {
            await s.WriteAsync(Encoding.UTF8.GetBytes(request), ct);
            var sb = new StringBuilder(); var buf = new byte[8192];
            while (true)
            {
                var n = await s.ReadAsync(buf, ct);
                if (n == 0) throw new CameraException(CamError.VideoUnavailable, "Camera đóng kết nối RTSP.");
                sb.Append(Encoding.UTF8.GetString(buf, 0, n));
                if (sb.Length > 256_000) throw new CameraException(CamError.VideoUnavailable, "Phản hồi RTSP quá lớn.");
                if (Rtsp.TryParse(sb.ToString()) is { } r) return r;
            }
        }
        catch (OperationCanceledException) { throw new CameraException(CamError.Timeout, "Camera không trả lời RTSP kịp thời."); }
        catch (IOException) { throw new CameraException(CamError.Unreachable, "Mất kết nối tới camera."); }
    }

    /// <summary>Ảnh chụp JPEG (ONVIF GetSnapshotUri) qua đường hầm, ≤ 3 MB, kiểm chữ ký JPEG.</summary>
    public async Task<byte[]> SnapshotAsync(CameraTarget t, string snapshotUri, CancellationToken ct)
    {
        using var http = Http(t, TimeSpan.FromSeconds(15));
        var u = Fix(t, snapshotUri, "/");
        HttpResponseMessage res;
        try { res = await http.GetAsync(u, HttpCompletionOption.ResponseHeadersRead, ct); }
        catch (HttpRequestException ex) when (ex.InnerException is CameraException ce) { throw ce; }
        catch (HttpRequestException) { throw new CameraException(CamError.Unreachable, "Không nối được tới camera."); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new CameraException(CamError.Timeout, "Camera không trả ảnh kịp thời."); }
        using (res)
        {
            if (res.StatusCode == HttpStatusCode.Unauthorized) throw new CameraException(CamError.AuthFailed, "Sai tài khoản camera.");
            if (!res.IsSuccessStatusCode) throw new CameraException(CamError.VideoUnavailable, $"Ảnh chụp trả HTTP {(int)res.StatusCode}.");
            await using var st = await res.Content.ReadAsStreamAsync(ct);
            using var ms = new MemoryStream(); var buf = new byte[16384]; int n;
            while ((n = await st.ReadAsync(buf, ct)) > 0) { ms.Write(buf, 0, n); if (ms.Length > 3_000_000) throw new CameraException(CamError.VideoUnavailable, "Ảnh quá lớn."); }
            var b = ms.ToArray();
            if (b.Length < 4 || b[0] != 0xFF || b[1] != 0xD8) throw new CameraException(CamError.VideoUnavailable, "Không phải ảnh JPEG.");
            return b;
        }
    }

    /// <summary>PTZ: chạy liên tục trong <paramref name="ms"/> rồi dừng (chỉ khi thiết bị báo có PTZ – SRS-VID-03).</summary>
    public async Task PtzAsync(CameraTarget t, string ptzXAddr, string profile, double pan, double tilt, double zoom, int ms, CancellationToken ct)
    {
        var offset = await OnvifTimeAsync(t, ct) ?? TimeSpan.Zero;
        using var http = Http(t, TimeSpan.FromSeconds(10));
        var u = Fix(t, ptzXAddr, t.OnvifPath);
        await Soap(http, u, Onvif.ContinuousMove(profile, pan, tilt, zoom), t, offset, true, ct);
        await Task.Delay(Math.Clamp(ms, 100, 2000), ct);
        await Soap(http, u, Onvif.Stop(profile), t, offset, true, ct);
    }
}
