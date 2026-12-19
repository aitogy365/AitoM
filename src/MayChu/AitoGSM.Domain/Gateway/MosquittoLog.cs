using System.Globalization;
using System.Text.RegularExpressions;

namespace AitoGSM.Domain.Gateway;

/// <summary>Một sự kiện kết nối / ngắt kết nối đọc từ nhật ký Mosquitto.</summary>
/// <param name="Username">Chỉ có ở sự kiện kết nối (Mosquitto không ghi tài khoản khi ngắt).</param>
/// <param name="At">Dấu thời gian Unix đầu dòng (nếu có).</param>
public sealed record MosquittoLogEvent(string Kind, string ClientId, string? Username, DateTimeOffset? At)
{
    /// <summary>Tài khoản gateway do máy chủ cấp có dạng "gw-{GatewayId:N}" (GatewayService.MqttUser) → mã gateway; tài khoản khác → null.</summary>
    public Guid? GatewayId => Username is { Length: 35 } u && u.StartsWith("gw-", StringComparison.Ordinal) && Guid.TryParseExact(u[3..], "N", out var g) ? g : null;
}

/// <summary>
/// N2 (R04, 19/12/2026) – máy chủ biết gateway đang kết nối MQTT ngay cả khi chưa có số đo.
/// USR-M100 (firmware V2.0.31) không có gói đăng ký / nhịp tim cho chế độ MQTT (chỉ có cho TCP/UDP – sổ tay 1.0.1 mục 7.2–7.3),
/// nên lấy sự kiện từ chính Mosquitto: <c>log_dest topic</c> phát nhật ký mức notice lên <c>$SYS/broker/log/N</c>.
/// Chỉ đọc 2 loại dòng: «New client connected … as CLIENT (…, u'USER').» và các dạng ngắt kết nối của một client.
/// «already connected, closing old connection» KHÔNG coi là ngắt (phiên mới thay ngay sau đó).
/// </summary>
public static partial class MosquittoLog
{
    public const string Connected = "CONNECTED", Disconnected = "DISCONNECTED";
    /// <summary>Chủ đề nhật ký mức notice của Mosquitto khi bật log_dest topic.</summary>
    public const string NoticeTopic = "$SYS/broker/log/N";

    [GeneratedRegex(@"^(?:(?<ts>\d{9,11}):\s+)?(?<msg>.+?)\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex LineRx();

    [GeneratedRegex(@"^New client connected from \S+ as (?<id>\S+) \((?<opts>[^)]*)\)\.?$", RegexOptions.CultureInvariant)]
    private static partial Regex ConnectRx();

    [GeneratedRegex(@"\bu'(?<u>[^']*)'", RegexOptions.CultureInvariant)]
    private static partial Regex UserRx();

    [GeneratedRegex(@"^(?:Client (?<id>\S+)(?: \[[^\]]*\])? (?:disconnected\b.*|closed its connection\.?|has exceeded timeout, disconnecting\.?)|Socket error on client (?<id2>[^,\s]+), disconnecting\.?)$",
        RegexOptions.CultureInvariant)]
    private static partial Regex DisconnectRx();

    /// <summary>Đọc một dòng nhật ký; dòng không phải kết nối/ngắt kết nối → null.</summary>
    public static MosquittoLogEvent? Parse(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        var m = LineRx().Match(line.Trim());
        if (!m.Success) return null;
        DateTimeOffset? at = m.Groups["ts"].Success && long.TryParse(m.Groups["ts"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var ts)
            ? DateTimeOffset.FromUnixTimeSeconds(ts) : null;
        var msg = m.Groups["msg"].Value;

        var c = ConnectRx().Match(msg);
        if (c.Success)
        {
            var u = UserRx().Match(c.Groups["opts"].Value);
            return new(Connected, c.Groups["id"].Value, u.Success ? u.Groups["u"].Value : null, at);
        }
        if (msg.Contains("already connected, closing old connection", StringComparison.Ordinal)) return null;
        var d = DisconnectRx().Match(msg);
        if (!d.Success) return null;
        return new(Disconnected, d.Groups["id"].Success ? d.Groups["id"].Value : d.Groups["id2"].Value, null, at);
    }
}

/// <summary>Trạng thái «gateway trực tuyến» theo môi giới MQTT – tách riêng với «datalogger trả lời» (N2).</summary>
public static class GatewayPresence
{
    /// <summary>Trực tuyến khi đã có lần kết nối và lần kết nối mới hơn lần ngắt gần nhất.</summary>
    public static bool Online(DateTimeOffset? connectedAt, DateTimeOffset? disconnectedAt) =>
        connectedAt is { } c && (disconnectedAt is not { } d || c > d);

    /// <summary>Gateway đang hoạt động: môi giới báo đang kết nối HOẶC có số gửi về trong cửa sổ <paramref name="window"/>.</summary>
    public static bool Up(DateTimeOffset? lastSeenAt, DateTimeOffset? connectedAt, DateTimeOffset? disconnectedAt, DateTimeOffset now, TimeSpan window) =>
        Online(connectedAt, disconnectedAt) || (lastSeenAt is { } ls && now - ls <= window);
}
