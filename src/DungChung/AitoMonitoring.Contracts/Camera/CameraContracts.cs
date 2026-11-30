using System.Net;
using System.Net.Sockets;
using System.Xml.Linq;

namespace AitoMonitoring.Contracts.Camera;

// AitoCamera R04 (30/11/2026) – hợp đồng máy thu thập (site connector) ↔ máy chủ. Dùng chung cho API và aito-collector ≥ 1.3.
// Không có trường bí mật: mật khẩu camera KHÔNG bao giờ gửi xuống công trường (máy chủ tự nói ONVIF/RTSP qua đường hầm).

/// <summary>Việc máy chủ giao cho máy thu thập. Kind: DISCOVER (tìm ONVIF trong LAN) | TUNNEL (mở đường hầm TCP tới Host:Port).</summary>
public sealed record CameraTask(string Kind, Guid Id, string? Host = null, int Port = 0, int TimeoutSeconds = 8);

public sealed record CameraPollResponse(IReadOnlyList<CameraTask> Tasks, int MaxTunnels, long MaxBitsPerSecond);

/// <summary>Một thiết bị trả lời WS-Discovery (địa chỉ IP thật chỉ máy chủ thấy; trình duyệt nhận địa chỉ đã che).</summary>
public sealed record DiscoveredDevice(string Address, string? EndpointRef, IReadOnlyList<string> XAddrs, IReadOnlyList<string> Scopes, IReadOnlyList<string> Types);

/// <summary>Kết quả tìm của máy thu thập: các mạng con đang nối (CIDR) + thiết bị; Error = mã lỗi nếu không tìm được.</summary>
public sealed record DiscoveryReport(Guid SessionId, IReadOnlyList<string> Networks, IReadOnlyList<DiscoveredDevice> Devices, string? Error = null);

/// <summary>Máy thu thập báo kết quả mở đường hầm (khi không nối được tới camera – để máy chủ trả lỗi ngay, không chờ hết giờ).</summary>
public sealed record TunnelFailure(Guid TunnelId, string Code);

/// <summary>
/// Phạm vi mạng được phép (AC-SAFE-01, SRS-SEC-02): chỉ IPv4 RIÊNG (10/8, 172.16/12, 192.168/16) và nằm trong mạng con máy thu thập đang nối
/// (hoặc CIDR khai báo thêm); chặn loopback, link-local/metadata 169.254/16, multicast, broadcast, 0/8, 100.64/10 (CGNAT); chỉ các cổng camera.
/// Kiểm tra trên CẢ máy chủ và máy thu thập; máy thu thập nối đúng IP đã kiểm (không phân giải tên → chống DNS rebinding).
/// </summary>
public static class NetScope
{
    public static readonly IReadOnlySet<int> AllowedPorts = new HashSet<int> { 80, 443, 554, 8000, 8080, 8443, 8554, 8899 };

    public static bool IsPrivate(IPAddress ip)
    {
        if (ip.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = ip.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168);
    }

    public static bool IsForbidden(IPAddress ip)
    {
        if (ip.AddressFamily != AddressFamily.InterNetwork) return true; // IPv6 chưa hỗ trợ – chặn
        var b = ip.GetAddressBytes();
        return b[0] == 0 || b[0] == 127 || (b[0] == 169 && b[1] == 254) || b[0] >= 224 || (b[0] == 100 && b[1] >= 64 && b[1] <= 127) || b[3] == 255 || b[3] == 0;
    }

    public static bool TryParseCidr(string s, out IPAddress net, out int prefix)
    {
        net = IPAddress.None; prefix = 0;
        var p = (s ?? "").Split('/');
        if (p.Length != 2 || !IPAddress.TryParse(p[0], out var a) || a.AddressFamily != AddressFamily.InterNetwork || !int.TryParse(p[1], out prefix) || prefix is < 8 or > 32) return false;
        net = a; return true;
    }

    public static bool InCidr(IPAddress ip, string cidr)
    {
        if (!TryParseCidr(cidr, out var net, out var prefix) || ip.AddressFamily != AddressFamily.InterNetwork) return false;
        uint U(IPAddress x) { var b = x.GetAddressBytes(); return (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]); }
        var mask = prefix == 0 ? 0u : uint.MaxValue << (32 - prefix);
        return (U(ip) & mask) == (U(net) & mask);
    }

    /// <summary>null = được phép; khác null = lý do chặn (mã ổn định).</summary>
    public static string? Check(string host, int port, IEnumerable<string> networks)
    {
        if (!IPAddress.TryParse(host, out var ip)) return "DISCOVERY_SCOPE_DENIED"; // chỉ nhận IP – không phân giải tên
        if (!AllowedPorts.Contains(port)) return "DISCOVERY_SCOPE_DENIED";
        if (IsForbidden(ip) || !IsPrivate(ip)) return "DISCOVERY_SCOPE_DENIED";
        return networks.Any(n => InCidr(ip, n)) ? null : "DISCOVERY_SCOPE_DENIED";
    }

    /// <summary>Che địa chỉ cho giao diện: 192.168.1.64 → 192.168.1.•••.</summary>
    public static string Mask(string? address) =>
        IPAddress.TryParse(address, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork
            ? string.Join('.', ip.GetAddressBytes().Take(3)) + ".•••" : "•••";
}

/// <summary>WS-Discovery (ONVIF Core §7) – gói Probe UDP multicast 239.255.255.250:3702 và đọc ProbeMatches.</summary>
public static class WsDiscovery
{
    public const string MulticastAddress = "239.255.255.250";
    public const int Port = 3702;

    public static string Probe(Guid messageId) =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
        "<e:Envelope xmlns:e=\"http://www.w3.org/2003/05/soap-envelope\" xmlns:w=\"http://schemas.xmlsoap.org/ws/2004/08/addressing\" " +
        "xmlns:d=\"http://schemas.xmlsoap.org/ws/2005/04/discovery\" xmlns:dn=\"http://www.onvif.org/ver10/network/wsdl\">" +
        $"<e:Header><w:MessageID>uuid:{messageId}</w:MessageID><w:To e:mustUnderstand=\"true\">urn:schemas-xmlsoap-org:ws:2005:04:discovery</w:To>" +
        "<w:Action e:mustUnderstand=\"true\">http://schemas.xmlsoap.org/ws/2005/04/discovery/Probe</w:Action></e:Header>" +
        "<e:Body><d:Probe><d:Types>dn:NetworkVideoTransmitter</d:Types></d:Probe></e:Body></e:Envelope>";

    /// <summary>Đọc ProbeMatches; lỗi cú pháp → rỗng (gói lạ trên mạng không làm hỏng lượt tìm).</summary>
    public static IReadOnlyList<DiscoveredDevice> ParseMatches(string xml, string fromAddress)
    {
        try
        {
            var doc = XDocument.Parse(xml);
            return [.. doc.Descendants().Where(e => e.Name.LocalName == "ProbeMatch").Select(m =>
            {
                string? V(string n) => m.Descendants().FirstOrDefault(e => e.Name.LocalName == n)?.Value?.Trim();
                string[] L(string n) => (V(n) ?? "").Split((char[])[' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
                return new DiscoveredDevice(fromAddress, V("Address"), L("XAddrs"), L("Scopes"), L("Types"));
            })];
        }
        catch (System.Xml.XmlException) { return []; }
    }
}
