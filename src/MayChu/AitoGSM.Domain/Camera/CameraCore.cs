using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace AitoMonitoring.Domain.Camera;

/// <summary>Trạng thái camera (ICD §4). VERIFIED chỉ khi đã có khung hình thật + người dùng xác nhận.</summary>
public static class CamStatus
{
    public const string Discovering = "DISCOVERING", Found = "FOUND", AuthRequired = "AUTH_REQUIRED", Testing = "TESTING", Verified = "VERIFIED",
        Unverified = "UNVERIFIED", Offline = "OFFLINE", Unsupported = "UNSUPPORTED";
    public static readonly IReadOnlySet<string> All = new HashSet<string> { Discovering, Found, AuthRequired, Testing, Verified, Unverified, Offline, Unsupported };
}

/// <summary>Mã lỗi ổn định (ICD §4) – văn bản VI/EN do giao diện tra theo mã; không chứa bí mật.</summary>
public static class CamError
{
    public const string ConnectorMissing = "DISCOVERY_CONNECTOR_MISSING", ScopeDenied = "DISCOVERY_SCOPE_DENIED", NotFound = "DEVICE_NOT_FOUND",
        AuthFailed = "AUTH_FAILED", Unreachable = "NETWORK_UNREACHABLE", VideoUnavailable = "VIDEO_UNAVAILABLE", CodecUnsupported = "CODEC_UNSUPPORTED",
        CloudAuthRequired = "CLOUD_AUTH_REQUIRED", CloudUnsupported = "CLOUD_PROVIDER_UNSUPPORTED", RateLimited = "RATE_LIMITED", Timeout = "TIMEOUT",
        Internal = "INTERNAL_ERROR";
    public static readonly IReadOnlySet<string> All = new HashSet<string> { ConnectorMissing, ScopeDenied, NotFound, AuthFailed, Unreachable, VideoUnavailable,
        CodecUnsupported, CloudAuthRequired, CloudUnsupported, RateLimited, Timeout, Internal };
    /// <summary>Lỗi vĩnh viễn: không tự thử lại (AUTH_FAILED không dò mật khẩu liên tục – AC-RECOVER-01).</summary>
    public static bool Permanent(string code) => code is AuthFailed or CodecUnsupported or CloudAuthRequired or CloudUnsupported or ScopeDenied;
}

public sealed class CameraException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>Khả năng thật của thiết bị – giao diện chỉ hiện nút khi có (SRS-VID-03).</summary>
public sealed record CamCapabilities(bool Onvif, bool Ptz, bool Snapshot, bool Playback, bool SubStream, string? Codec, int Channels);

/// <summary>Sổ đăng ký hãng → cách nối (AC-HIK-01, AC-DAH-01, AC-KBV-01, AC-IMO-01). RTSP mẫu chỉ là DỰ PHÒNG khi ONVIF không có; luôn kiểm thật.</summary>
public static class Brands
{
    public const string Hikvision = "HIKVISION", Dahua = "DAHUA", Kbvision = "KBVISION", Imou = "IMOU", Onvif = "ONVIF";
    public static readonly IReadOnlyList<string> All = [Hikvision, Dahua, Kbvision, Imou, Onvif];

    /// <summary>Đoán hãng từ scope WS-Discovery / tên nhà sản xuất ONVIF. Không chắc → ONVIF chung.</summary>
    public static string Guess(IEnumerable<string?> hints)
    {
        var t = string.Join(' ', hints.Where(h => h is not null)).ToUpperInvariant();
        if (t.Contains("HIKVISION") || Regex.IsMatch(t, @"\bDS-\d")) return Hikvision;
        if (t.Contains("KBVISION") || Regex.IsMatch(t, @"\bKX-")) return Kbvision;
        if (t.Contains("IMOU") || Regex.IsMatch(t, @"\bIPC-[A-Z]\d+[A-Z]*-IMOU")) return Imou;
        if (t.Contains("DAHUA") || Regex.IsMatch(t, @"\b(IPC|DH|NVR|XVR)-[A-Z0-9]")) return Dahua;
        return Onvif;
    }

    /// <summary>Đường RTSP dự phòng đã công bố theo hãng (kênh 1..n; sub = luồng phụ). Hãng không có mẫu → rỗng (không dò đoán vô hạn).</summary>
    public static IReadOnlyList<string> RtspPaths(string brand, int channel, bool sub) => brand switch
    {
        Hikvision => [$"/Streaming/Channels/{channel}0{(sub ? 2 : 1)}"],
        Dahua or Kbvision or Imou => [$"/cam/realmonitor?channel={channel}&subtype={(sub ? 1 : 0)}"],
        _ => [],
    };

    /// <summary>Thiết bị đám mây mà dự án cần tài khoản nền tảng mở chính thức của hãng (QĐ Q3: cấu hình theo từng dự án).</summary>
    public static bool HasOfficialCloud(string brand) => brand == Imou;

    public static string? FromScopes(IEnumerable<string> scopes, string key) =>
        scopes.Select(s => s.Trim()).Where(s => s.StartsWith($"onvif://www.onvif.org/{key}/", StringComparison.OrdinalIgnoreCase))
            .Select(s => Uri.UnescapeDataString(s[($"onvif://www.onvif.org/{key}/").Length..])).FirstOrDefault();
}

/// <summary>Lùi thời gian thử lại: hàm mũ + nhiễu ngẫu nhiên, có trần (AC-RECOVER-01, SRS-PERF-01).</summary>
public static class Backoff
{
    public static TimeSpan Delay(int attempt, TimeSpan baseDelay, TimeSpan cap, Random? rnd = null)
    {
        var exp = Math.Min(cap.TotalSeconds, baseDelay.TotalSeconds * Math.Pow(2, Math.Clamp(attempt, 0, 20)));
        var j = (rnd ?? Random.Shared).NextDouble();
        return TimeSpan.FromSeconds(exp / 2 + j * exp / 2); // "equal jitter"
    }
}

// ================================================================================================ ONVIF (Core / Media / PTZ)
public sealed record OnvifDeviceInfo(string? Manufacturer, string? Model, string? Firmware, string? Serial, string? Hardware);
public sealed record OnvifServices(string? Media, string? Ptz, string? Imaging, string? Replay);
public sealed record OnvifProfile(string Token, string Name, string? Encoding, int Width, int Height, string? VideoSourceToken, bool HasPtz);

/// <summary>ONVIF SOAP 1.2 + WS-UsernameToken (PasswordDigest). Phân tích theo local-name để chịu được tiền tố khác nhau của từng hãng.</summary>
public static class Onvif
{
    private const string NsDevice = "http://www.onvif.org/ver10/device/wsdl", NsMedia = "http://www.onvif.org/ver10/media/wsdl", NsPtz = "http://www.onvif.org/ver20/ptz/wsdl";

    public static string Envelope(string body, string? user, string? password, DateTimeOffset created, byte[]? nonce = null)
    {
        var header = "";
        if (!string.IsNullOrEmpty(user))
        {
            nonce ??= RandomNumberGenerator.GetBytes(16);
            var c = created.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
            header = "<s:Header><wsse:Security s:mustUnderstand=\"1\" xmlns:wsse=\"http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-secext-1.0.xsd\" " +
                     "xmlns:wsu=\"http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-utility-1.0.xsd\"><wsse:UsernameToken>" +
                     $"<wsse:Username>{X(user)}</wsse:Username>" +
                     $"<wsse:Password Type=\"http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-username-token-profile-1.0#PasswordDigest\">{Digest(nonce, c, password ?? "")}</wsse:Password>" +
                     $"<wsse:Nonce EncodingType=\"http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-soap-message-security-1.0#Base64Binary\">{Convert.ToBase64String(nonce)}</wsse:Nonce>" +
                     $"<wsu:Created>{c}</wsu:Created></wsse:UsernameToken></wsse:Security></s:Header>";
        }
        return $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><s:Envelope xmlns:s=\"http://www.w3.org/2003/05/soap-envelope\">{header}<s:Body>{body}</s:Body></s:Envelope>";
    }

    /// <summary>PasswordDigest = Base64(SHA1(nonce + created + password)) – WSS UsernameToken Profile 1.0.</summary>
    public static string Digest(byte[] nonce, string created, string password) =>
        Convert.ToBase64String(SHA1.HashData([.. nonce, .. Encoding.UTF8.GetBytes(created), .. Encoding.UTF8.GetBytes(password)]));

    private static string X(string s) => System.Security.SecurityElement.Escape(s) ?? "";

    public static string GetSystemDateAndTime => $"<GetSystemDateAndTime xmlns=\"{NsDevice}\"/>";
    public static string GetDeviceInformation => $"<GetDeviceInformation xmlns=\"{NsDevice}\"/>";
    public static string GetCapabilities => $"<GetCapabilities xmlns=\"{NsDevice}\"><Category>All</Category></GetCapabilities>";
    public static string GetProfiles => $"<GetProfiles xmlns=\"{NsMedia}\"/>";
    public static string GetStreamUri(string profile) =>
        $"<GetStreamUri xmlns=\"{NsMedia}\"><StreamSetup><Stream xmlns=\"http://www.onvif.org/ver10/schema\">RTP-Unicast</Stream>" +
        $"<Transport xmlns=\"http://www.onvif.org/ver10/schema\"><Protocol>RTSP</Protocol></Transport></StreamSetup><ProfileToken>{X(profile)}</ProfileToken></GetStreamUri>";
    public static string GetSnapshotUri(string profile) => $"<GetSnapshotUri xmlns=\"{NsMedia}\"><ProfileToken>{X(profile)}</ProfileToken></GetSnapshotUri>";
    public static string ContinuousMove(string profile, double pan, double tilt, double zoom) =>
        $"<ContinuousMove xmlns=\"{NsPtz}\"><ProfileToken>{X(profile)}</ProfileToken><Velocity>" +
        $"<PanTilt xmlns=\"http://www.onvif.org/ver10/schema\" x=\"{F(pan)}\" y=\"{F(tilt)}\"/><Zoom xmlns=\"http://www.onvif.org/ver10/schema\" x=\"{F(zoom)}\"/></Velocity></ContinuousMove>";
    public static string Stop(string profile) => $"<Stop xmlns=\"{NsPtz}\"><ProfileToken>{X(profile)}</ProfileToken><PanTilt>true</PanTilt><Zoom>true</Zoom></Stop>";
    private static string F(double v) => Math.Clamp(v, -1, 1).ToString("0.###", CultureInfo.InvariantCulture);

    private static XElement? Body(string xml) => XDocument.Parse(xml).Descendants().FirstOrDefault(e => e.Name.LocalName == "Body");
    private static string? V(XElement? root, string name) => root?.Descendants().FirstOrDefault(e => e.Name.LocalName == name)?.Value?.Trim();

    /// <summary>SOAP Fault → mã lỗi (NotAuthorized / sender auth → AUTH_FAILED); null nếu không phải fault.</summary>
    public static string? FaultCode(string xml)
    {
        try
        {
            var b = Body(xml); var f = b?.Elements().FirstOrDefault(e => e.Name.LocalName == "Fault"); if (f is null) return null;
            var all = string.Join(' ', f.Descendants().Select(e => e.Value)).ToLowerInvariant();
            return all.Contains("notauthorized") || all.Contains("not authorized") || all.Contains("authority") || all.Contains("authentication") || all.Contains("password")
                ? CamError.AuthFailed : CamError.VideoUnavailable;
        }
        catch (System.Xml.XmlException) { return CamError.Internal; }
    }

    public static DateTimeOffset? ParseSystemTime(string xml)
    {
        var u = Body(xml)?.Descendants().FirstOrDefault(e => e.Name.LocalName == "UTCDateTime"); if (u is null) return null;
        int I(string n) => int.TryParse(V(u, n), out var x) ? x : -1;
        try { return new DateTimeOffset(I("Year"), I("Month"), I("Day"), I("Hour"), I("Minute"), I("Second"), TimeSpan.Zero); }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    public static OnvifDeviceInfo ParseDeviceInfo(string xml)
    {
        var b = Body(xml);
        return new(V(b, "Manufacturer"), V(b, "Model"), V(b, "FirmwareVersion"), V(b, "SerialNumber"), V(b, "HardwareId"));
    }

    public static OnvifServices ParseCapabilities(string xml)
    {
        var b = Body(xml);
        string? X(string n) => b?.Descendants().FirstOrDefault(e => e.Name.LocalName == n)?.Elements().FirstOrDefault(e => e.Name.LocalName == "XAddr")?.Value?.Trim();
        return new(X("Media"), X("PTZ"), X("Imaging"), X("Replay"));
    }

    public static IReadOnlyList<OnvifProfile> ParseProfiles(string xml)
    {
        var b = Body(xml); if (b is null) return [];
        return [.. b.Descendants().Where(e => e.Name.LocalName == "Profiles").Select(p =>
        {
            var enc = p.Descendants().FirstOrDefault(e => e.Name.LocalName == "VideoEncoderConfiguration");
            var res = enc?.Descendants().FirstOrDefault(e => e.Name.LocalName == "Resolution");
            int I(XElement? r, string n) => int.TryParse(V(r, n), out var x) ? x : 0;
            var src = p.Descendants().FirstOrDefault(e => e.Name.LocalName == "VideoSourceConfiguration");
            return new OnvifProfile((string?)p.Attribute("token") ?? "", V(p, "Name") ?? "", V(enc, "Encoding"), I(res, "Width"), I(res, "Height"),
                V(src, "SourceToken"), p.Descendants().Any(e => e.Name.LocalName == "PTZConfiguration"));
        }).Where(p => p.Token.Length > 0)];
    }

    public static string? ParseUri(string xml) => V(Body(xml), "Uri");

    /// <summary>Nhóm profile theo nguồn video (NVR: mỗi nguồn = một kênh); trong nhóm: luồng chính = độ phân giải lớn nhất, luồng phụ = nhỏ nhất.</summary>
    public static IReadOnlyList<(string Source, OnvifProfile Main, OnvifProfile? Sub)> Channels(IReadOnlyList<OnvifProfile> profiles) =>
        [.. profiles.GroupBy(p => p.VideoSourceToken ?? "").Select(g =>
        {
            var o = g.OrderByDescending(p => p.Width * p.Height).ToList();
            return (g.Key, o[0], o.Count > 1 ? o[^1] : (OnvifProfile?)null);
        })];
}

// ================================================================================================ RTSP (DESCRIBE để kiểm tra đăng nhập + codec)
public sealed record RtspResponse(int Status, IReadOnlyDictionary<string, string> Headers, string Body);

public static class Rtsp
{
    public static string Describe(string url, int cseq, string? authorization) =>
        $"DESCRIBE {url} RTSP/1.0\r\nCSeq: {cseq}\r\nAccept: application/sdp\r\nUser-Agent: AitoMonitoring\r\n" +
        (authorization is null ? "" : $"Authorization: {authorization}\r\n") + "\r\n";

    /// <summary>Đọc phản hồi; null nếu chưa đủ byte (đầu + thân theo Content-Length).</summary>
    public static RtspResponse? TryParse(string text)
    {
        var end = text.IndexOf("\r\n\r\n", StringComparison.Ordinal); if (end < 0) return null;
        var lines = text[..end].Split("\r\n");
        var m = Regex.Match(lines[0], @"^RTSP/1\.0 (\d{3})"); if (!m.Success) throw new CameraException(CamError.VideoUnavailable, "Không phải phản hồi RTSP.");
        var h = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var l in lines.Skip(1)) { var i = l.IndexOf(':'); if (i > 0) h[l[..i].Trim()] = h.TryGetValue(l[..i].Trim(), out var old) ? old + ", " + l[(i + 1)..].Trim() : l[(i + 1)..].Trim(); }
        var len = h.TryGetValue("Content-Length", out var cl) && int.TryParse(cl, out var n) ? n : 0;
        var body = text[(end + 4)..];
        if (Encoding.UTF8.GetByteCount(body) < len) return null;
        return new(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), h, body);
    }

    /// <summary>Authorization cho RTSP: Digest (RFC 2617, MD5, không qop hoặc qop=auth) hoặc Basic.</summary>
    public static string? Authorization(string? wwwAuthenticate, string method, string uri, string user, string password, string? cnonce = null)
    {
        if (string.IsNullOrEmpty(wwwAuthenticate)) return null;
        var digest = Regex.Match(wwwAuthenticate, @"Digest\s+(.*?)(?=,\s*Basic\b|$)", RegexOptions.IgnoreCase);
        if (digest.Success)
        {
            var p = Regex.Matches(digest.Groups[1].Value, @"(\w+)\s*=\s*(?:""([^""]*)""|([^,\s]+))").ToDictionary(x => x.Groups[1].Value.ToLowerInvariant(), x => x.Groups[2].Success ? x.Groups[2].Value : x.Groups[3].Value);
            var realm = p.GetValueOrDefault("realm", ""); var nonce = p.GetValueOrDefault("nonce", "");
            static string Md5(string s) => Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(s)));
            var ha1 = Md5($"{user}:{realm}:{password}"); var ha2 = Md5($"{method}:{uri}");
            if (p.TryGetValue("qop", out var qop) && qop.Split(',').Any(q => q.Trim() == "auth"))
            {
                cnonce ??= Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8));
                var resp = Md5($"{ha1}:{nonce}:00000001:{cnonce}:auth:{ha2}");
                return $"Digest username=\"{user}\", realm=\"{realm}\", nonce=\"{nonce}\", uri=\"{uri}\", qop=auth, nc=00000001, cnonce=\"{cnonce}\", response=\"{resp}\"";
            }
            return $"Digest username=\"{user}\", realm=\"{realm}\", nonce=\"{nonce}\", uri=\"{uri}\", response=\"{Md5($"{ha1}:{nonce}:{ha2}")}\"";
        }
        return wwwAuthenticate.Contains("Basic", StringComparison.OrdinalIgnoreCase) ? "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{password}")) : null;
    }

    /// <summary>Codec video đầu tiên trong SDP (H264 / H265 / MJPEG / tên khác); null nếu không có track video.</summary>
    public static string? VideoCodec(string sdp)
    {
        var inVideo = false; string? pt = null;
        foreach (var raw in sdp.Split('\n'))
        {
            var l = raw.Trim();
            if (l.StartsWith("m=", StringComparison.Ordinal)) { inVideo = l.StartsWith("m=video", StringComparison.Ordinal); if (inVideo) { var f = l.Split(' '); pt = f.Length > 3 ? f[3] : null; if (pt == "26") return "MJPEG"; } continue; }
            if (inVideo && pt is not null && l.StartsWith($"a=rtpmap:{pt} ", StringComparison.Ordinal))
            {
                var name = l[($"a=rtpmap:{pt} ").Length..].Split('/')[0].ToUpperInvariant();
                return name switch { "H264" => "H264", "H265" or "HEVC" => "H265", "JPEG" => "MJPEG", _ => name };
            }
        }
        return inVideo ? "UNKNOWN" : null;
    }

    /// <summary>Trình duyệt phát được qua HLS: H.264 mọi nơi; H.265 tùy máy (Safari, Chrome có phần cứng) → vẫn cho thử, người dùng xác nhận khung hình.</summary>
    public static bool BrowserPlayable(string? codec) => codec is "H264" or "H265";

    /// <summary>Gắn tài khoản vào URL RTSP (chỉ dùng nội bộ máy chủ video – không bao giờ ra trình duyệt / nhật ký).</summary>
    public static string WithCredentials(string url, string? user, string? password)
    {
        if (string.IsNullOrEmpty(user)) return url;
        var u = new UriBuilder(url) { UserName = Uri.EscapeDataString(user), Password = Uri.EscapeDataString(password ?? "") };
        return u.Uri.AbsoluteUri;
    }

    /// <summary>Thay host:port của URL camera bằng điểm chuyển tiếp nội bộ (đường hầm) – giữ nguyên đường dẫn + truy vấn.</summary>
    public static string Rehost(string url, string host, int port)
    {
        var u = new UriBuilder(url) { Host = host, Port = port };
        return u.Uri.GetComponents(UriComponents.SchemeAndServer | UriComponents.PathAndQuery, UriFormat.UriEscaped);
    }
}
