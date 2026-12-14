using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace AitoMonitoring.GiaLap;

/// <summary>
/// CAMERA GIẢ LẬP cho kiểm thử AitoCamera R04 (QĐ Q7: chưa có camera thật) – tên thiết bị "AITO-SIM", KHÔNG giả danh hãng nào.
/// · WS-Discovery (UDP 3702 multicast) – trả ProbeMatches như camera ONVIF.
/// · ONVIF SOAP (HTTP) – GetSystemDateAndTime không cần đăng nhập; các lệnh khác kiểm WS-UsernameToken PasswordDigest; GetProfiles 2 luồng;
///   GetStreamUri; GetSnapshotUri (ảnh JPEG thật); PTZ ContinuousMove/Stop dịch chuyển hình.
/// · RTSP (Digest) + RTP/AVP/TCP xen kẽ – luồng H.264 THẬT (Baseline, mọi macroblock I_PCM – giải mã được bởi mọi bộ giải mã H.264), hình sọc màu chạy.
/// Đây là thiết bị mô phỏng: kết quả kiểm thử với nó KHÔNG thay cho nghiệm thu thiết bị thật (AT-11…AT-16 vẫn CHƯA KIỂM CHỨNG THIẾT BỊ).
/// </summary>
public static class CameraGiaLap
{
    public sealed record Config(int HttpPort, int RtspPort, string User, string Password, string Name, bool Discovery = true);

    private static double _pan, _tilt, _panV, _tiltV;

    public static async Task<int> RunAsync(Config c, CancellationToken ct)
    {
        Console.WriteLine($"Camera giả lập AITO-SIM: ONVIF http :{c.HttpPort}, RTSP :{c.RtspPort}, WS-Discovery udp 3702; tài khoản {c.User}/***");
        var tasks = new List<Task> { HttpLoop(c, ct), RtspLoop(c, ct), PtzLoop(ct) }; if (c.Discovery) tasks.Add(DiscoveryLoop(c, ct));
        try { await Task.WhenAll(tasks); } catch (OperationCanceledException) { }
        return 0;
    }

    private static async Task PtzLoop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested) { _pan += _panV * 4; _tilt += _tiltV * 4; try { await Task.Delay(100, ct); } catch (OperationCanceledException) { return; } }
    }

    private static string LocalIp(EndPoint? remote)
    {
        try
        {
            using var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            s.Connect(remote is IPEndPoint ep ? ep.Address : IPAddress.Parse("10.255.255.255"), 9);
            return ((IPEndPoint)s.LocalEndPoint!).Address.ToString();
        }
        catch (SocketException) { return "127.0.0.1"; }
    }

    // ================================================================ WS-Discovery
    private static async Task DiscoveryLoop(Config c, CancellationToken ct)
    {
        using var udp = new UdpClient(AddressFamily.InterNetwork);
        udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        udp.Client.Bind(new IPEndPoint(IPAddress.Any, 3702));
        udp.JoinMulticastGroup(IPAddress.Parse("239.255.255.250"));
        var uuid = Guid.NewGuid();
        while (!ct.IsCancellationRequested)
        {
            UdpReceiveResult r;
            try { r = await udp.ReceiveAsync(ct); } catch (OperationCanceledException) { return; }
            var text = Encoding.UTF8.GetString(r.Buffer);
            if (!text.Contains("Probe", StringComparison.Ordinal) || text.Contains("ProbeMatches", StringComparison.Ordinal)) continue;
            var rel = Regex.Match(text, @"MessageID[^>]*>([^<]+)<").Groups[1].Value;
            var ip = LocalIp(r.RemoteEndPoint);
            var resp = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><s:Envelope xmlns:s=\"http://www.w3.org/2003/05/soap-envelope\" xmlns:a=\"http://schemas.xmlsoap.org/ws/2004/08/addressing\" xmlns:d=\"http://schemas.xmlsoap.org/ws/2005/04/discovery\" xmlns:dn=\"http://www.onvif.org/ver10/network/wsdl\">" +
                $"<s:Header><a:MessageID>uuid:{Guid.NewGuid()}</a:MessageID><a:RelatesTo>{rel}</a:RelatesTo><a:To>http://schemas.xmlsoap.org/ws/2004/08/addressing/role/anonymous</a:To>" +
                "<a:Action>http://schemas.xmlsoap.org/ws/2005/04/discovery/ProbeMatches</a:Action></s:Header><s:Body><d:ProbeMatches><d:ProbeMatch>" +
                $"<a:EndpointReference><a:Address>urn:uuid:{uuid}</a:Address></a:EndpointReference><d:Types>dn:NetworkVideoTransmitter</d:Types>" +
                $"<d:Scopes>onvif://www.onvif.org/type/video_encoder onvif://www.onvif.org/name/{Uri.EscapeDataString(c.Name)} onvif://www.onvif.org/hardware/AITO-SIM-CAM onvif://www.onvif.org/Profile/Streaming</d:Scopes>" +
                $"<d:XAddrs>http://{ip}:{c.HttpPort}/onvif/device_service</d:XAddrs><d:MetadataVersion>1</d:MetadataVersion></d:ProbeMatch></d:ProbeMatches></s:Body></s:Envelope>";
            try { await udp.SendAsync(Encoding.UTF8.GetBytes(resp), r.RemoteEndPoint, ct); } catch (SocketException) { }
        }
    }

    // ================================================================ HTTP / ONVIF
    private static async Task HttpLoop(Config c, CancellationToken ct)
    {
        var l = new TcpListener(IPAddress.Any, c.HttpPort); l.Start();
        while (!ct.IsCancellationRequested)
        {
            TcpClient cl;
            try { cl = await l.AcceptTcpClientAsync(ct); } catch (OperationCanceledException) { return; }
            _ = Task.Run(() => HttpConn(c, cl, ct), ct);
        }
    }

    private static async Task HttpConn(Config c, TcpClient cl, CancellationToken ct)
    {
        using (cl)
        {
            var s = cl.GetStream();
            try
            {
                while (true)
                {
                    var head = await ReadHead(s, ct); if (head is null) return;
                    var lines = head.Split("\r\n"); var req = lines[0].Split(' ');
                    var len = lines.Select(x => Regex.Match(x, @"^Content-Length:\s*(\d+)", RegexOptions.IgnoreCase)).FirstOrDefault(m => m.Success)?.Groups[1].Value;
                    var body = new byte[int.Parse(len ?? "0")]; var got = 0;
                    while (got < body.Length) { var n = await s.ReadAsync(body.AsMemory(got), ct); if (n == 0) return; got += n; }
                    var ip = ((IPEndPoint)cl.Client.LocalEndPoint!).Address.ToString();
                    if (req[0] == "GET" && req[1].StartsWith("/snapshot.jpg", StringComparison.Ordinal))
                    {
                        if (!BasicOrDigestOk(c, lines, "GET", req[1])) { await Send(s, 401, "text/plain", "Unauthorized"u8.ToArray(), "WWW-Authenticate: Digest realm=\"AITO-SIM\", nonce=\"" + Nonce + "\", qop=\"auth\"\r\n", ct); continue; }
                        await Send(s, 200, "image/jpeg", Jpeg.Encode(320, 240, Frame.Luma(320, 240, Environment.TickCount64 / 200, _pan, _tilt)), null, ct); continue;
                    }
                    var xml = Encoding.UTF8.GetString(body);
                    var (status, resp) = Soap(c, xml, ip);
                    await Send(s, status, "application/soap+xml; charset=utf-8", Encoding.UTF8.GetBytes(resp), null, ct);
                }
            }
            catch (Exception e) when (e is IOException or SocketException or OperationCanceledException) { }
        }
    }

    private static readonly string Nonce = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    private static bool BasicOrDigestOk(Config c, string[] lines, string method, string uri)
    {
        var a = lines.FirstOrDefault(x => x.StartsWith("Authorization:", StringComparison.OrdinalIgnoreCase))?[14..].Trim();
        return a is not null && DigestOk(c, a, method);
    }

    private static async Task Send(Stream s, int status, string type, byte[] body, string? extra, CancellationToken ct)
    {
        var h = $"HTTP/1.1 {status} {(status == 200 ? "OK" : status == 401 ? "Unauthorized" : "Bad Request")}\r\nContent-Type: {type}\r\nContent-Length: {body.Length}\r\n{extra}\r\n";
        await s.WriteAsync(Encoding.ASCII.GetBytes(h), ct); await s.WriteAsync(body, ct);
    }

    private static async Task<string?> ReadHead(Stream s, CancellationToken ct)
    {
        var sb = new StringBuilder(); var b = new byte[1];
        while (sb.Length < 16384)
        {
            var n = await s.ReadAsync(b, ct); if (n == 0) return null;
            sb.Append((char)b[0]);
            if (sb.Length >= 4 && sb[^1] == '\n' && sb[^2] == '\r' && sb[^3] == '\n' && sb[^4] == '\r') return sb.ToString(0, sb.Length - 4);
        }
        return null;
    }

    private static bool WsseOk(Config c, string xml)
    {
        string? V(string n) => Regex.Match(xml, $@"<(?:\w+:)?{n}[^>]*>([^<]*)</").Groups is { } g && g[1].Success ? g[1].Value : null;
        var user = V("Username"); var pwd = V("Password"); var nonce = V("Nonce"); var created = V("Created");
        if (user != c.User || pwd is null || nonce is null || created is null) return false;
        var digest = Convert.ToBase64String(SHA1.HashData([.. Convert.FromBase64String(nonce), .. Encoding.UTF8.GetBytes(created), .. Encoding.UTF8.GetBytes(c.Password)]));
        return digest == pwd;
    }

    private static (int, string) Soap(Config c, string xml, string ip)
    {
        string Env(string b) => "<?xml version=\"1.0\" encoding=\"UTF-8\"?><s:Envelope xmlns:s=\"http://www.w3.org/2003/05/soap-envelope\" xmlns:tds=\"http://www.onvif.org/ver10/device/wsdl\" " +
                                "xmlns:trt=\"http://www.onvif.org/ver10/media/wsdl\" xmlns:tt=\"http://www.onvif.org/ver10/schema\" xmlns:tptz=\"http://www.onvif.org/ver20/ptz/wsdl\"><s:Body>" + b + "</s:Body></s:Envelope>";
        bool Has(string op) => Regex.IsMatch(xml, $@"<(?:\w+:)?{op}[\s/>]");
        if (Has("GetSystemDateAndTime"))
        {
            var n = DateTime.UtcNow;
            return (200, Env($"<tds:GetSystemDateAndTimeResponse><tds:SystemDateAndTime><tt:DateTimeType>NTP</tt:DateTimeType><tt:UTCDateTime><tt:Time><tt:Hour>{n.Hour}</tt:Hour><tt:Minute>{n.Minute}</tt:Minute><tt:Second>{n.Second}</tt:Second></tt:Time>" +
                             $"<tt:Date><tt:Year>{n.Year}</tt:Year><tt:Month>{n.Month}</tt:Month><tt:Day>{n.Day}</tt:Day></tt:Date></tt:UTCDateTime></tds:SystemDateAndTime></tds:GetSystemDateAndTimeResponse>"));
        }
        if (!WsseOk(c, xml))
            return (400, Env("<s:Fault><s:Code><s:Value>s:Sender</s:Value><s:Subcode><s:Value>ter:NotAuthorized</s:Value></s:Subcode></s:Code><s:Reason><s:Text xml:lang=\"en\">Sender not Authorized</s:Text></s:Reason></s:Fault>"));
        var dev = $"http://{ip}:{c.HttpPort}/onvif/device_service";
        if (Has("GetDeviceInformation"))
            return (200, Env("<tds:GetDeviceInformationResponse><tds:Manufacturer>AITO-SIM</tds:Manufacturer><tds:Model>AITO-SIM-CAM</tds:Model><tds:FirmwareVersion>1.0-gia-lap</tds:FirmwareVersion>" +
                             $"<tds:SerialNumber>SIM-{c.Name.GetHashCode() & 0xffff:X4}</tds:SerialNumber><tds:HardwareId>SIM</tds:HardwareId></tds:GetDeviceInformationResponse>"));
        if (Has("GetCapabilities"))
            return (200, Env($"<tds:GetCapabilitiesResponse><tds:Capabilities><tt:Device><tt:XAddr>{dev}</tt:XAddr></tt:Device><tt:Media><tt:XAddr>{dev}</tt:XAddr></tt:Media>" +
                             $"<tt:PTZ><tt:XAddr>{dev}</tt:XAddr></tt:PTZ></tds:Capabilities></tds:GetCapabilitiesResponse>"));
        string Prof(string token, string name, int w, int h) =>
            $"<trt:Profiles token=\"{token}\" fixed=\"true\"><tt:Name>{name}</tt:Name><tt:VideoSourceConfiguration token=\"VSC\"><tt:Name>VSC</tt:Name><tt:SourceToken>VS1</tt:SourceToken></tt:VideoSourceConfiguration>" +
            $"<tt:VideoEncoderConfiguration token=\"VE{token}\"><tt:Name>VE</tt:Name><tt:Encoding>H264</tt:Encoding><tt:Resolution><tt:Width>{w}</tt:Width><tt:Height>{h}</tt:Height></tt:Resolution></tt:VideoEncoderConfiguration>" +
            "<tt:PTZConfiguration token=\"PTZ\"><tt:Name>PTZ</tt:Name></tt:PTZConfiguration></trt:Profiles>";
        if (Has("GetProfiles")) return (200, Env("<trt:GetProfilesResponse>" + Prof("main", "MainStream", 320, 240) + Prof("sub", "SubStream", 160, 112) + "</trt:GetProfilesResponse>"));
        if (Has("GetStreamUri"))
        {
            var sub = xml.Contains(">sub<", StringComparison.Ordinal);
            return (200, Env($"<trt:GetStreamUriResponse><trt:MediaUri><tt:Uri>rtsp://{ip}:{c.RtspPort}/{(sub ? "sub" : "main")}</tt:Uri><tt:InvalidAfterConnect>false</tt:InvalidAfterConnect>" +
                             "<tt:InvalidAfterReboot>false</tt:InvalidAfterReboot><tt:Timeout>PT0S</tt:Timeout></trt:MediaUri></trt:GetStreamUriResponse>"));
        }
        if (Has("GetSnapshotUri"))
            return (200, Env($"<trt:GetSnapshotUriResponse><trt:MediaUri><tt:Uri>http://{ip}:{c.HttpPort}/snapshot.jpg</tt:Uri></trt:MediaUri></trt:GetSnapshotUriResponse>"));
        if (Has("ContinuousMove"))
        {
            double A(string n) => double.TryParse(Regex.Match(xml, $@"{n}=""(-?[\d.]+)""").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0;
            _panV = A("x"); _tiltV = Regex.Matches(xml, @"y=""(-?[\d.]+)""").Count > 0 ? A("y") : 0;
            Console.WriteLine($"PTZ: chạy pan {_panV}, tilt {_tiltV}");
            return (200, Env("<tptz:ContinuousMoveResponse/>"));
        }
        if (Has("Stop")) { _panV = 0; _tiltV = 0; return (200, Env("<tptz:StopResponse/>")); }
        return (400, Env("<s:Fault><s:Code><s:Value>s:Receiver</s:Value><s:Subcode><s:Value>ter:ActionNotSupported</s:Value></s:Subcode></s:Code></s:Fault>"));
    }

    // ================================================================ RTSP
    private static bool DigestOk(Config c, string auth, string method)
    {
        if (!auth.StartsWith("Digest", StringComparison.OrdinalIgnoreCase)) return false;
        var p = Regex.Matches(auth, @"(\w+)=(?:""([^""]*)""|([^,\s]+))").ToDictionary(m => m.Groups[1].Value.ToLowerInvariant(), m => m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value);
        if (p.GetValueOrDefault("username") != c.User || p.GetValueOrDefault("nonce") != Nonce) return false;
        static string Md5(string s) => Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(s)));
        var ha1 = Md5($"{c.User}:AITO-SIM:{c.Password}"); var ha2 = Md5($"{method}:{p.GetValueOrDefault("uri")}");
        var expect = p.TryGetValue("qop", out var q) && q == "auth"
            ? Md5($"{ha1}:{Nonce}:{p.GetValueOrDefault("nc")}:{p.GetValueOrDefault("cnonce")}:auth:{ha2}") : Md5($"{ha1}:{Nonce}:{ha2}");
        return p.GetValueOrDefault("response") == expect;
    }

    private static async Task RtspLoop(Config c, CancellationToken ct)
    {
        var l = new TcpListener(IPAddress.Any, c.RtspPort); l.Start();
        while (!ct.IsCancellationRequested)
        {
            TcpClient cl;
            try { cl = await l.AcceptTcpClientAsync(ct); } catch (OperationCanceledException) { return; }
            _ = Task.Run(() => RtspConn(c, cl, ct), ct);
        }
    }

    private static async Task RtspConn(Config c, TcpClient cl, CancellationToken ct)
    {
        using (cl)
        {
            var s = cl.GetStream(); var session = Random.Shared.Next(100000, 999999).ToString(); var sub = false;
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var wlock = new SemaphoreSlim(1, 1);
            try
            {
                while (true)
                {
                    var head = await ReadRtspHead(s, stop.Token); if (head is null) return;
                    var lines = head.Split("\r\n"); var req = lines[0].Split(' ');
                    var cseq = lines.FirstOrDefault(x => x.StartsWith("CSeq", StringComparison.OrdinalIgnoreCase))?.Split(':')[1].Trim() ?? "0";
                    var auth = lines.FirstOrDefault(x => x.StartsWith("Authorization:", StringComparison.OrdinalIgnoreCase))?[14..].Trim();
                    async Task Reply(string extra, string? body = null)
                    {
                        var b = body is null ? "" : body;
                        var msg = $"RTSP/1.0 200 OK\r\nCSeq: {cseq}\r\n{extra}" + (body is null ? "" : $"Content-Type: application/sdp\r\nContent-Length: {Encoding.UTF8.GetByteCount(b)}\r\n") + "\r\n" + b;
                        await wlock.WaitAsync(stop.Token); try { await s.WriteAsync(Encoding.UTF8.GetBytes(msg), stop.Token); } finally { wlock.Release(); }
                    }
                    if (req[0] == "OPTIONS") { await Reply("Public: OPTIONS, DESCRIBE, SETUP, PLAY, TEARDOWN, GET_PARAMETER\r\n"); continue; }
                    if (req[0] != "OPTIONS" && (auth is null || !DigestOk(c, auth, req[0])))
                    {
                        var msg = $"RTSP/1.0 401 Unauthorized\r\nCSeq: {cseq}\r\nWWW-Authenticate: Digest realm=\"AITO-SIM\", nonce=\"{Nonce}\"\r\n\r\n";
                        await s.WriteAsync(Encoding.UTF8.GetBytes(msg), stop.Token); continue;
                    }
                    if (req[0] == "DESCRIBE")
                    {
                        sub = req[1].Contains("/sub", StringComparison.Ordinal);
                        var (w, h) = sub ? (160, 112) : (320, 240);
                        var sps = H264Pcm.Sps(w, h); var pps = H264Pcm.Pps();
                        var sdp = $"v=0\r\no=- 0 0 IN IP4 0.0.0.0\r\ns=AITO-SIM\r\nc=IN IP4 0.0.0.0\r\nt=0 0\r\nm=video 0 RTP/AVP 96\r\na=rtpmap:96 H264/90000\r\n" +
                                  $"a=fmtp:96 packetization-mode=1;profile-level-id=42C01E;sprop-parameter-sets={Convert.ToBase64String(sps)},{Convert.ToBase64String(pps)}\r\na=control:trackID=0\r\n";
                        await Reply($"Content-Base: {req[1].TrimEnd('/')}/\r\n", sdp); continue;
                    }
                    if (req[0] == "SETUP") { await Reply($"Transport: RTP/AVP/TCP;unicast;interleaved=0-1\r\nSession: {session};timeout=60\r\n"); continue; }
                    if (req[0] == "PLAY")
                    {
                        await Reply($"Session: {session}\r\nRange: npt=0.000-\r\n");
                        _ = Task.Run(() => PushAsync(s, wlock, sub, stop.Token));
                        continue;
                    }
                    if (req[0] == "TEARDOWN") { await Reply($"Session: {session}\r\n"); return; }
                    await Reply($"Session: {session}\r\n");
                }
            }
            catch (Exception e) when (e is IOException or SocketException or OperationCanceledException) { }
            finally { await stop.CancelAsync(); }
        }
    }

    private static async Task<string?> ReadRtspHead(Stream s, CancellationToken ct)
    {
        var sb = new StringBuilder(); var b = new byte[1];
        while (sb.Length < 16384)
        {
            var n = await s.ReadAsync(b, ct); if (n == 0) return null;
            if (sb.Length == 0 && b[0] == (byte)'$') // gói RTCP xen kẽ từ phía khách – bỏ qua
            {
                var hdr = new byte[3]; var g = 0; while (g < 3) { var k = await s.ReadAsync(hdr.AsMemory(g), ct); if (k == 0) return null; g += k; }
                var len = hdr[1] << 8 | hdr[2]; var skip = new byte[len]; g = 0; while (g < len) { var k = await s.ReadAsync(skip.AsMemory(g), ct); if (k == 0) return null; g += k; }
                continue;
            }
            sb.Append((char)b[0]);
            if (sb.Length >= 4 && sb[^1] == '\n' && sb[^2] == '\r' && sb[^3] == '\n' && sb[^4] == '\r') return sb.ToString(0, sb.Length - 4);
        }
        return null;
    }

    private static async Task PushAsync(NetworkStream s, SemaphoreSlim wlock, bool sub, CancellationToken ct)
    {
        var (w, h, fps) = sub ? (160, 112, 5) : (320, 240, 3);
        ushort seq = 0; var ssrc = (uint)Random.Shared.Next(); var t0 = Environment.TickCount64; var n = 0;
        var sps = H264Pcm.Sps(w, h); var pps = H264Pcm.Pps();
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var ts = (uint)((Environment.TickCount64 - t0) * 90);
                var idr = H264Pcm.Idr(w, h, Frame.Luma(w, h, n, _pan, _tilt), n);
                var packets = new List<byte[]>();
                foreach (var nal in new[] { sps, pps }) packets.Add(Rtp(nal, ref seq, ts, ssrc, false));
                const int max = 1400;
                var hdr = idr[0]; var payload = idr.AsSpan(1);
                for (var off = 0; off < payload.Length; off += max)
                {
                    var len = Math.Min(max, payload.Length - off); var last = off + len >= payload.Length;
                    var fu = new byte[len + 2];
                    fu[0] = (byte)((hdr & 0xE0) | 28); fu[1] = (byte)((off == 0 ? 0x80 : 0) | (last ? 0x40 : 0) | (hdr & 0x1F));
                    payload.Slice(off, len).CopyTo(fu.AsSpan(2));
                    packets.Add(Rtp(fu, ref seq, ts, ssrc, last));
                }
                await wlock.WaitAsync(ct);
                try { foreach (var p in packets) { var f = new byte[4 + p.Length]; f[0] = (byte)'$'; f[1] = 0; f[2] = (byte)(p.Length >> 8); f[3] = (byte)p.Length; p.CopyTo(f, 4); await s.WriteAsync(f, ct); } }
                finally { wlock.Release(); }
                n++;
                await Task.Delay(1000 / fps, ct);
            }
        }
        catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or ObjectDisposedException) { }
    }

    private static byte[] Rtp(byte[] payload, ref ushort seq, uint ts, uint ssrc, bool marker)
    {
        var p = new byte[12 + payload.Length];
        p[0] = 0x80; p[1] = (byte)((marker ? 0x80 : 0) | 96);
        p[2] = (byte)(seq >> 8); p[3] = (byte)seq; seq++;
        p[4] = (byte)(ts >> 24); p[5] = (byte)(ts >> 16); p[6] = (byte)(ts >> 8); p[7] = (byte)ts;
        p[8] = (byte)(ssrc >> 24); p[9] = (byte)(ssrc >> 16); p[10] = (byte)(ssrc >> 8); p[11] = (byte)ssrc;
        payload.CopyTo(p, 12);
        return p;
    }
}

/// <summary>Hình thử: sọc dọc chạy + khối sáng theo số khung; PTZ dịch hình.</summary>
public static class Frame
{
    public static byte[] Luma(int w, int h, long n, double pan, double tilt)
    {
        var y = new byte[w * h];
        for (var r = 0; r < h; r++)
            for (var c = 0; c < w; c++)
            {
                var x = c + (int)pan; var yy = r + (int)tilt;
                var bar = ((x + n * 2) / 20 % 8 + 8) % 8;
                var v = 40 + bar * 25;
                if (Math.Abs(c - (int)(n * 3 % w)) < 6 && r > h / 3 && r < 2 * h / 3) v = 250;
                if (((yy / 16) & 1) == 1 && c < 8) v = 20;
                y[r * w + c] = (byte)Math.Clamp(v, 1, 254);
            }
        return y;
    }
}

/// <summary>Bộ mã hóa H.264 Baseline tối giản: SPS/PPS + lát IDR toàn macroblock I_PCM (mẫu thô, không nén) – hợp lệ theo ITU-T H.264 §7.3.</summary>
public static class H264Pcm
{
    private sealed class Bits
    {
        private readonly List<byte> _b = []; private int _cur, _n;
        public void U(int bits, long v) { for (var i = bits - 1; i >= 0; i--) Bit((int)((v >> i) & 1)); }
        public void Bit(int b) { _cur = (_cur << 1) | b; if (++_n == 8) { _b.Add((byte)_cur); _cur = 0; _n = 0; } }
        public void Ue(uint v) { var x = v + 1; var len = 0; for (var t = x; t > 1; t >>= 1) len++; U(len, 0); U(len + 1, x); }
        public void Se(int v) => Ue(v <= 0 ? (uint)(-2 * v) : (uint)(2 * v - 1));
        public bool Aligned => _n == 0;
        public void AlignZero() { while (_n != 0) Bit(0); }
        public void Byte(byte v) => _b.Add(v);
        public byte[] Trailing() { Bit(1); AlignZero(); return [.. _b]; }
    }

    /// <summary>Chèn byte chống giả mã khởi đầu (0x000003) – §7.4.1.</summary>
    public static byte[] Ep(byte header, byte[] rbsp)
    {
        var o = new List<byte>(rbsp.Length + rbsp.Length / 64 + 2) { header }; var z = 0;
        foreach (var b in rbsp)
        {
            if (z >= 2 && b <= 3) { o.Add(3); z = 0; }
            o.Add(b); z = b == 0 ? z + 1 : 0;
        }
        return [.. o];
    }

    public static byte[] Sps(int w, int h)
    {
        var b = new Bits();
        b.U(8, 66); b.U(8, 0xC0); b.U(8, 30); // Baseline, constraint_set0/1, level 3.0
        b.Ue(0); b.Ue(0); b.Ue(2); b.Ue(0); b.U(1, 0); // sps_id, log2_max_frame_num-4, poc_type 2, max_ref 0, gaps 0
        b.Ue((uint)(w / 16 - 1)); b.Ue((uint)(h / 16 - 1)); b.U(1, 1); b.U(1, 1); b.U(1, 0); b.U(1, 0); // frame_mbs_only, direct8x8, no crop, no vui
        return Ep(0x67, b.Trailing());
    }

    public static byte[] Pps()
    {
        var b = new Bits();
        b.Ue(0); b.Ue(0); b.U(1, 0); b.U(1, 0); b.Ue(0); b.Ue(0); b.Ue(0); b.U(1, 0); b.U(2, 0); b.Se(0); b.Se(0); b.Se(0); b.U(1, 0); b.U(1, 0); b.U(1, 0);
        return Ep(0x68, b.Trailing());
    }

    /// <summary>Một khung IDR: mỗi macroblock mb_type = I_PCM (25), 256 mẫu sáng + 2×64 mẫu màu (xám).</summary>
    public static byte[] Idr(int w, int h, byte[] luma, long frame)
    {
        var b = new Bits();
        b.Ue(0); b.Ue(7); b.Ue(0); b.U(4, 0); b.Ue((uint)(frame & 1)); // first_mb, slice_type I(7), pps, frame_num, idr_pic_id
        b.U(1, 0); b.U(1, 0); b.Se(0); // dec_ref_pic_marking (no_output_of_prior, long_term), slice_qp_delta
        for (var my = 0; my < h / 16; my++)
            for (var mx = 0; mx < w / 16; mx++)
            {
                b.Ue(25); b.AlignZero();
                for (var r = 0; r < 16; r++) for (var c = 0; c < 16; c++) b.Byte(Math.Clamp(luma[(my * 16 + r) * w + mx * 16 + c], (byte)1, (byte)254));
                for (var i = 0; i < 128; i++) b.Byte(128);
            }
        return Ep(0x65, b.Trailing());
    }
}

/// <summary>Bộ mã hóa JPEG Baseline xám tối giản (chỉ hệ số DC mỗi khối 8×8, bảng lượng tử = 1) – ảnh khối, đủ làm ảnh chụp thử.</summary>
public static class Jpeg
{
    private static readonly (int Len, int Code)[] Dc = [(2, 0b00), (3, 0b010), (3, 0b011), (3, 0b100), (3, 0b101), (3, 0b110), (4, 0b1110), (5, 0b11110), (6, 0b111110), (7, 0b1111110), (8, 0b11111110), (9, 0b111111110)];

    public static byte[] Encode(int w, int h, byte[] luma)
    {
        var o = new List<byte> { 0xFF, 0xD8 };
        void Seg(byte m, IEnumerable<byte> d) { var a = d.ToArray(); o.AddRange([0xFF, m, (byte)((a.Length + 2) >> 8), (byte)(a.Length + 2)]); o.AddRange(a); }
        Seg(0xE0, [(byte)'J', (byte)'F', (byte)'I', (byte)'F', 0, 1, 1, 0, 0, 1, 0, 1, 0, 0]);
        Seg(0xDB, [0, .. Enumerable.Repeat((byte)1, 64)]);
        Seg(0xC0, [8, (byte)(h >> 8), (byte)h, (byte)(w >> 8), (byte)w, 1, 1, 0x11, 0]);
        Seg(0xC4, [0x00, 0, 1, 5, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11]);
        Seg(0xC4, [0x10, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x00]); // AC: chỉ EOB = mã "0"
        Seg(0xDA, [1, 1, 0x00, 0, 63, 0]);
        int acc = 0, n = 0;
        void Put(int len, int code) { for (var i = len - 1; i >= 0; i--) { acc = (acc << 1) | ((code >> i) & 1); if (++n == 8) { o.Add((byte)acc); if (acc == 0xFF) o.Add(0); acc = 0; n = 0; } } }
        var prev = 0;
        for (var by = 0; by < h / 8; by++)
            for (var bx = 0; bx < w / 8; bx++)
            {
                var sum = 0; for (var r = 0; r < 8; r++) for (var c = 0; c < 8; c++) sum += luma[(by * 8 + r) * w + bx * 8 + c] - 128;
                var dc = sum / 8; var diff = dc - prev; prev = dc;
                var mag = Math.Abs(diff); var cat = 0; while (mag >> cat > 0) cat++;
                Put(Dc[cat].Len, Dc[cat].Code);
                if (cat > 0) Put(cat, diff > 0 ? diff : diff - 1 + (1 << cat));
                Put(1, 0); // EOB
            }
        while (n != 0) Put(1, 1);
        o.AddRange([0xFF, 0xD9]);
        return [.. o];
    }
}
