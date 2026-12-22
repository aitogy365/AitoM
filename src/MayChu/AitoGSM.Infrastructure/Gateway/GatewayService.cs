using AitoGSM.Contracts.Devices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AitoGSM.Contracts.Ingestion;
using AitoGSM.Domain.Gateway;
using AitoGSM.Infrastructure.Ingestion;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AitoGSM.Infrastructure.Gateway;

public enum GatewayResultKind { Accepted, Duplicate, Rejected, Forbidden, Unavailable }
public sealed record GatewayResult(GatewayResultKind Kind, IReadOnlyList<string> Errors, int Readings = 0, (long From, long To)? Missing = null, int ConfigVersion = 0);

/// <summary>
/// WECON H-AG R03 – Unified Ingestion phía máy chủ (SRS §10): MỘT xử lý cho bản tin từ MQTT (P1/P2) và HTTPS (P3/P4).
/// Kiểm schema → nhận diện gateway theo MÃ GATEWAY (QĐ 25/11: không còn mã kết nối) → đối chiếu gateway/dự án → lưu bản tin gốc (đã bỏ mã bí mật) → theo dõi số thứ tự
/// (thiếu → sự kiện MISSING_SEQUENCE, không tạo số giả) → đổi Z-8AI ra mA/V bằng thang đo gửi kèm → chuyển thành lô chuẩn và đưa vào
/// IngestionService SẴN CÓ (chống trùng theo batchId = f(messageId), sổ mẫu, outbox, lõi tính, cảnh báo) → cập nhật sức khỏe.
/// Không có đường xử lý song song; kênh GOOD chưa nối → tự tạo chuỗi số đọc thô (tự dò, QĐ 24/11/2026); kênh lỗi → không gửi số (không thay bằng 0).
/// </summary>
public sealed partial class GatewayService(AitoDbContext db, IngestionService ingestion, IConfiguration cfg, TimeProvider clock, ILogger<GatewayService> log, MqttSecret secret,
    GatewayLookupCache cache)
{
    public const string Adapter = "WECON_HAG_R03";
    public const string Via = "WECON";
    /// <summary>N4 (R04): tiền tố khóa chẩn đoán của gateway (trước 19/12/2026 là "wecon." – tên sót từ phương án WECON đã bỏ, dễ nhầm khi chẩn đoán USR-M100).</summary>
    public const string HealthPrefix = "gateway.";
    private const string LegacyHealthPrefix = "wecon.";
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull }; // schema lô chuẩn: không gửi trường null

    /// <summary>Cấu hình mặc định (website sửa được): chu kỳ đo/gửi, 4 đường truyền theo ưu tiên, thử lại, chống dao động khi quay về đường chính.</summary>
    public static JsonObject DefaultConfig() => new()
    {
        ["pollSeconds"] = 60, ["publishSeconds"] = 60, ["heartbeatSeconds"] = 300, ["configCheckSeconds"] = 600,
        ["retryCount"] = 3, ["backoffSeconds"] = new JsonArray(2, 5, 10), ["recoveryHoldSeconds"] = 300, ["queueMax"] = 500,
        ["modbusTimeoutMs"] = 500, ["modbusRetry"] = 2,
        [IngestTokenKey] = NewIngestToken(), // RS-04: token riêng – gateway phải gửi kèm (không chỉ nhận diện bằng mã)
        ["profiles"] = new JsonArray(
            new JsonObject { ["id"] = "P1", ["network"] = "ETHERNET", ["protocol"] = "MQTT", ["priority"] = 1, ["enabled"] = true },
            new JsonObject { ["id"] = "P2", ["network"] = "4G", ["protocol"] = "MQTT", ["priority"] = 2, ["enabled"] = true },
            new JsonObject { ["id"] = "P3", ["network"] = "ETHERNET", ["protocol"] = "HTTPS", ["priority"] = 3, ["enabled"] = true },
            new JsonObject { ["id"] = "P4", ["network"] = "4G", ["protocol"] = "HTTPS", ["priority"] = 4, ["enabled"] = true }),
    };

    /// <summary>
    /// Cấu hình mặc định USR-M300 (QĐ 26/11/2026): M300 tự chuyển Ethernet ↔ 4G nên không có danh sách đường truyền; đo xong gửi luôn (không chu kỳ gửi);
    /// chương trình Node-RED gửi HTTPS có xác nhận (200/202) – chưa xác nhận thì còn trong hàng đợi tệp (queueMax bản tin), gửi bù theo thứ tự; kiểm cấu hình mỗi phút.
    /// </summary>
    public static JsonObject DefaultM300Config() => new()
    {
        ["pollSeconds"] = AceAdl200a.MinPollSeconds, ["heartbeatSeconds"] = 300, ["configCheckSeconds"] = 60, ["queueMax"] = 5000,
        ["modbusTimeoutMs"] = 1000, ["modbusRetry"] = 2, ["aceMeasureTimeoutMs"] = AceMeasureTimeoutDefault, ["aceGapMs"] = AceGapDefault,
        [IngestTokenKey] = NewIngestToken(), // RS-04
    };

    /// <summary>
    /// RS-04: token gateway trong yêu cầu – «Authorization: Bearer …» (ưu tiên), «X-Aito-Gateway-Token», hoặc ?token= (WECON Lua: GET đơn giản
    /// không đặt được header). Rỗng / sai kiểu → null.
    /// </summary>
    public static string? GatewayTokenFrom(string? authorization, string? header, string? query)
    {
        if (authorization?.Trim() is { Length: > 7 } a && a.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) && a[7..].Trim() is { Length: > 0 } b) return b;
        if (header?.Trim() is { Length: > 0 } h) return h;
        if (query?.Trim() is { Length: > 0 } q) return q;
        return null;
    }

    /// <summary>RS-04: gateway tạo trước khi có token → sinh token khi quản trị mở cấu hình / tải chương trình (để cài vào thiết bị). Trả true nếu vừa sinh.</summary>
    public static bool EnsureIngestToken(Persistence.Gateway g)
    {
        if (g.Model == UsrM100.Model || g.Model == VendorGateway.Model || Str(g.Config.RootElement, IngestTokenKey) is { Length: > 0 }) return false;
        var o = JsonNode.Parse(g.Config.RootElement.GetRawText())!.AsObject();
        o[IngestTokenKey] = NewIngestToken();
        g.Config = JsonSerializer.SerializeToDocument(o);
        return true;
    }

    /// <summary>Cấu hình mặc định USR-M100 (QĐ 26/11): chỉ ACE ADL-200A – chu kỳ đo ≥ 5 phút, thời gian chờ ACE; máy chủ tự hỏi nên không có đường truyền/chu kỳ gửi.</summary>
    public static JsonObject DefaultM100Config() => new()
    {
        ["pollSeconds"] = AceAdl200a.MinPollSeconds, ["aceMeasureTimeoutMs"] = AceMeasureTimeoutDefault, ["aceGapMs"] = AceGapDefault,
    };

    /// <summary>Quyền chủ đề của tài khoản MQTT USR-M100: gửi up của 2 cổng + will; nhận down của 2 cổng. Không quyền nào khác.</summary>
    public static JsonArray M100Acls(string topicBase)
    {
        var a = new JsonArray();
        foreach (var port in UsrM100.Ports)
        {
            a.Add(new JsonObject { ["acltype"] = "publishClientSend", ["topic"] = UsrM100.UpTopic(topicBase, port), ["allow"] = true });
            a.Add(new JsonObject { ["acltype"] = "subscribeLiteral", ["topic"] = UsrM100.DownTopic(topicBase, port), ["allow"] = true });
            a.Add(new JsonObject { ["acltype"] = "publishClientReceive", ["topic"] = UsrM100.DownTopic(topicBase, port), ["allow"] = true });
        }
        a.Add(new JsonObject { ["acltype"] = "publishClientSend", ["topic"] = UsrM100.WillTopic(topicBase), ["allow"] = true });
        return a;
    }

    public string PublicBaseUrl => (cfg["Gateway:PublicBaseUrl"] ?? "https://monitoring.aitogy.vn").TrimEnd('/');
    public string MqttPublicUrl => cfg["Mqtt:PublicUrl"] ?? "ssl://mqtt.aitogy.vn:8883";
    public static string MqttUser(Persistence.Gateway g) => $"gw-{g.GatewayId:N}";
    /// <summary>Mật khẩu MQTT do máy chủ tự sinh, lưu trong cấu hình gateway; chỉ gửi cho gateway qua HTTPS (gateway giữ trong RAM – Lua WECON không có lưu bền).</summary>
    public const string MqttPasswordKey = "mqttPassword";

    /// <summary>Bản cấu hình gateway để TRẢ RA API quản trị – bỏ mật khẩu MQTT (B1, 16/12/2026). Mật khẩu chỉ xem qua GET …/mqtt-password (ghi nhật ký).</summary>
    public static JsonObject Redacted(JsonDocument config)
    {
        var o = JsonNode.Parse(config.RootElement.GetRawText())!.AsObject();
        o.Remove(MqttPasswordKey);
        o["hasMqttPassword"] = config.RootElement.TryGetProperty(MqttPasswordKey, out var v) && v.ValueKind == JsonValueKind.String;
        return o;
    }
    public static string NewMqttPassword() => Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Gateway đang hoạt động theo mã (duy nhất toàn hệ thống). Trùng mã ở nhiều dự án → null (bắt đổi mã).</summary>
    public async Task<Persistence.Gateway?> ByCodeAsync(string? code, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Length > 32) return null;
        var list = await db.Gateways.Where(g => g.Code == code && g.Status == "active").Take(2).ToListAsync(ct);
        return list.Count == 1 ? list[0] : null;
    }
    public static string TopicBase(string projectCode, Persistence.Gateway g) => $"aitomonitoring/v1/{projectCode}/{g.StationCode}/{g.Code}";

    // ======================================================================= cấu hình gửi cho gateway (website điều khiển)
    /// <param name="forGateway">true = bản gửi cho chính gateway qua HTTPS (kèm mật khẩu MQTT); false = bản xem trên website / gửi qua MQTT (không kèm).</param>
    public async Task<JsonObject> BuildConfigAsync(Persistence.Gateway g, CancellationToken ct, bool forGateway = false)
    {
        var project = await db.Projects.AsNoTracking().SingleAsync(p => p.ProjectId == g.ProjectId, ct);
        if (g.Model == UsrM100.Model) return await M100SettingsAsync(g, project, ct);
        var cfgNode = JsonNode.Parse(g.Config.RootElement.GetRawText())!.AsObject();
        var mqttPassword = cfgNode[MqttPasswordKey]?.GetValue<string>() is { } storedPw ? secret.Unprotect(storedPw) : null; // C2
        cfgNode.Remove(MqttPasswordKey);
        var devices = new JsonArray();
        foreach (var d in await LoggersAsync(g, ct))
        {
            var c = d.ConnectionConfig!.RootElement;
            if (d.ProfileCode == AceAdl200a.ProfileCode)
            {
                // ACE ADL-200A: lệnh ASCII MEA, gateway gửi nguyên văn dòng MES (QĐ 25/11). Tài liệu ACE: 38 400 bps; bộ điều khiển cố định 1.
                devices.Add(new JsonObject
                {
                    ["deviceId"] = d.SerialNumber, ["deviceType"] = AceAdl200a.DeviceType, ["port"] = Str(c, "port") ?? "COM2", ["slaveId"] = Int(c, "slaveId") ?? 1,
                    ["controllerId"] = AceAdl200a.Controller, ["baudRate"] = Int(c, "baudRate") ?? 38400, ["parity"] = Str(c, "parity") ?? "NONE",
                    ["stopBits"] = Int(c, "stopBits") ?? 1, ["dataBits"] = 8, ["command"] = "MEA",
                });
                continue;
            }
            devices.Add(new JsonObject
            {
                ["deviceId"] = d.SerialNumber, ["deviceType"] = "SENECA_Z8AI", ["port"] = Str(c, "port") ?? "COM2", ["slaveId"] = Int(c, "slaveId") ?? 1,
                ["baudRate"] = Int(c, "baudRate") ?? 9600, ["parity"] = Str(c, "parity") ?? "NONE", ["stopBits"] = Int(c, "stopBits") ?? 1, ["dataBits"] = 8,
                // thanh ghi logic 4xxxx → địa chỉ PDU = logic − 40001 (T02: phải xác minh trên thiết bị thật, cấm sửa ±1 theo cảm tính)
                ["blocks"] = new JsonArray(
                    new JsonObject { ["name"] = "status", ["register"] = 40002, ["offset"] = 1, ["count"] = 1 },
                    new JsonObject { ["name"] = "channels", ["register"] = 40003, ["offset"] = 2, ["count"] = 8 },
                    // Z-8AI thật từ chối đọc 48 thanh ghi một lần (exception 2 – thử 24/11): đọc theo từng kênh 6 thanh ghi
                    new JsonObject { ["name"] = "scale", ["register"] = 40014, ["offset"] = 13, ["count"] = 48, ["chunk"] = 6 },
                    new JsonObject { ["name"] = "errors", ["register"] = 40063, ["offset"] = 62, ["count"] = 1 }),
            });
        }
        var topic = TopicBase(project.Code, g);
        cfgNode["schemaVersion"] = "1.0"; cfgNode["configVersion"] = g.ConfigVersion;
        cfgNode["projectId"] = project.Code; cfgNode["stationId"] = g.StationCode; cfgNode["gatewayId"] = g.Code; cfgNode["gatewayModel"] = g.Model;
        cfgNode["devices"] = devices;
        // ACE: thời gian chờ đo / im lặng kết thúc phản hồi – chỉnh từ website để chủ dự án tự thử nghiệm (mặc định khi chưa đặt)
        cfgNode["aceMeasureTimeoutMs"] ??= AceMeasureTimeoutDefault;
        cfgNode["aceGapMs"] ??= AceGapDefault;
        cfgNode["https"] = new JsonObject
        {
            ["telemetryUrl"] = $"{PublicBaseUrl}/api/v1/gateway-ingestion/telemetry", ["heartbeatUrl"] = $"{PublicBaseUrl}/api/v1/gateway-ingestion/heartbeat",
            ["configUrl"] = $"{PublicBaseUrl}/api/v1/gateway-ingestion/config",
        };
        cfgNode["mqtt"] = new JsonObject
        {
            ["serverUrl"] = MqttPublicUrl, ["clientId"] = $"{g.Code}-{g.GatewayId.ToString("N")[..8]}", ["username"] = MqttUser(g), ["qos"] = 1, ["retain"] = false,
            ["telemetryTopic"] = $"{topic}/telemetry", ["heartbeatTopic"] = $"{topic}/heartbeat", ["statusTopic"] = $"{topic}/status", ["configTopic"] = $"{topic}/config",
        };
        if (forGateway && mqttPassword is not null) cfgNode["mqtt"]!["password"] = mqttPassword;
        if (forGateway)
        {
            // QĐ 25/11 đồng bộ thời gian: giờ máy chủ (NTP) + múi giờ dự án → gateway tự hiệu chỉnh giờ và đo đúng mốc tròn
            var nowUtc = clock.GetUtcNow();
            var zone = TimeZoneInfo.TryFindSystemTimeZoneById(project.Timezone, out var z) ? z : null;
            cfgNode["serverEpoch"] = nowUtc.ToUnixTimeSeconds();
            cfgNode["tzOffsetSeconds"] = (int)(zone?.GetUtcOffset(nowUtc).TotalSeconds ?? 0);
        }
        return cfgNode;
    }

    /// <summary>
    /// Thông số cài đặt USR-M100 (hiện trên website để nhập vào trang web của M100 – sổ tay V1.0.1 §3.1.3, §3.1.5, §7): MQTT TLS 1.2, tài khoản,
    /// topic theo cổng (truyền trong suốt, KHÔNG kèm topic), will; cổng nối tiếp 38 400 8N1 theo tài liệu ACE. Không có mật khẩu (chỉ hiện một lần khi cấp).
    /// </summary>
    private async Task<JsonObject> M100SettingsAsync(Persistence.Gateway g, Project project, CancellationToken ct)
    {
        var topic = TopicBase(project.Code, g);
        var uri = Uri.TryCreate(MqttPublicUrl, UriKind.Absolute, out var u) ? u : new Uri("ssl://mqtt.aitogy.vn:8883");
        var c = g.Config.RootElement;
        var loggers = await LoggersAsync(g, ct);
        var ports = new JsonArray();
        foreach (var port in UsrM100.Ports)
            ports.Add(new JsonObject
            {
                ["port"] = port, ["serial"] = port == "COM1" ? "RS485 (chọn RS485 – cổng RS232/485)" : "RS485",
                ["baudRate"] = 38400, ["dataBits"] = 8, ["parity"] = "NONE", ["stopBits"] = 1, ["flowControl"] = "NONE",
                ["publishTopic"] = UsrM100.UpTopic(topic, port), ["publishMode"] = "Transparent transmission", ["subscribeTopic"] = UsrM100.DownTopic(topic, port),
                ["carryTopic"] = false, ["qos"] = 1, ["retain"] = false,
                ["loggers"] = new JsonArray([.. loggers.Where(l => (Str(l.ConnectionConfig!.RootElement, "port") ?? "") == port)
                    .Select(l => (JsonNode)new JsonObject { ["serial"] = l.SerialNumber, ["loggerId"] = Int(l.ConnectionConfig!.RootElement, "slaveId") })]),
            });
        return new JsonObject
        {
            ["gatewayId"] = g.Code, ["gatewayModel"] = g.Model, ["projectId"] = project.Code, ["stationId"] = g.StationCode,
            ["pollSeconds"] = Int(c, "pollSeconds") ?? AceAdl200a.MinPollSeconds,
            ["aceMeasureTimeoutMs"] = Int(c, "aceMeasureTimeoutMs") ?? AceMeasureTimeoutDefault, ["aceGapMs"] = Int(c, "aceGapMs") ?? AceGapDefault,
            ["mqtt"] = new JsonObject
            {
                ["server"] = uri.Host, ["port"] = uri.Port > 0 ? uri.Port : 8883, ["version"] = "3.1.1", ["ssl"] = "TLSv1.2 – không xác thực chứng chỉ phía thiết bị (None)",
                ["clientId"] = g.Code, ["username"] = MqttUser(g), ["password"] = Str(c, MqttPasswordKey) is null ? "(chưa có – bấm \"Cấp lại mật khẩu\")" : "(ẩn – bấm \"Xem\")", // B1: không bao giờ trả mật khẩu trong phiếu
                ["keepAlive"] = 60, ["cleanSession"] = true,
                ["will"] = new JsonObject { ["topic"] = UsrM100.WillTopic(topic), ["payload"] = "offline", ["qos"] = 1, ["retain"] = false },
            },
            ["ports"] = ports,
        };
    }

    /// <summary>Ghi sự kiện + tình trạng của gateway (đồng bộ giờ, chu kỳ chậm, mất kết nối…; cả bộ hỏi USR-M100 phía máy chủ).</summary>
    public async Task NoteAsync(Persistence.Gateway g, string code, string? serial, object detail, JsonObject? health, CancellationToken ct)
    {
        Diag(g, code, serial, detail);
        if (health is not null)
        {
            var identity = await db.SourceIdentities.SingleAsync(s => s.SourceIdentityId == g.SourceIdentityId, ct);
            var now = clock.GetUtcNow();
            await MergeHealthAsync(identity, g, health, now, now, ct);
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>AR2: mốc chu kỳ định kỳ gần nhất đã bắt đầu hỏi (khóa health "gateway.cycle") – để tính MISSED_POLL sau khi tiến trình thu nhận dừng.</summary>
    public async Task<DateTime?> LastCycleMarkAsync(Guid gatewayId, CancellationToken ct)
    {
        var sid = await db.Gateways.AsNoTracking().Where(x => x.GatewayId == gatewayId).Select(x => (Guid?)x.SourceIdentityId).SingleOrDefaultAsync(ct);
        if (sid is null) return null;
        var h = await db.CollectorHealth.AsNoTracking().SingleOrDefaultAsync(x => x.SourceIdentityId == sid, ct);
        return h is not null && h.Snapshot.RootElement.TryGetProperty($"{HealthPrefix}cycle", out var c) && c.TryGetProperty("mark", out var m)
               && m.ValueKind == JsonValueKind.String
               && DateTimeOffset.TryParse(m.GetString(), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var t)
            ? t.UtcDateTime : null;
    }

    public async Task SetCycleMarkAsync(Guid gatewayId, DateTime markUtc, CancellationToken ct)
    {
        var g = await db.Gateways.SingleOrDefaultAsync(x => x.GatewayId == gatewayId, ct);
        if (g is null) return;
        var identity = await db.SourceIdentities.SingleAsync(s => s.SourceIdentityId == g.SourceIdentityId, ct);
        var now = clock.GetUtcNow();
        await MergeHealthAsync(identity, g, new JsonObject { [$"{HealthPrefix}cycle"] = new JsonObject { ["mark"] = DateTime.SpecifyKind(markUtc, DateTimeKind.Utc).ToString("O") } }, now, now, ct);
        await db.SaveChangesAsync(ct);
    }

    public async Task<List<Datalogger>> LoggersAsync(Persistence.Gateway g, CancellationToken ct)
    {
        // QM-07: lọc gatewayId ngay trong SQL (connection_config->>'gatewayId') thay cho tải MỌI datalogger WECON rồi lọc JSON trong bộ nhớ;
        // vẫn lọc lại bằng Str() cho chắc (cùng quy tắc so sánh như cũ).
        var id = g.GatewayId.ToString();
        var rows = await db.Dataloggers.AsNoTracking()
            .Where(d => d.Transport == Via && d.ConnectionConfig != null && d.ConnectionConfig.RootElement.GetProperty("gatewayId").GetString() == id).ToListAsync(ct);
        return rows.Where(d => Str(d.ConnectionConfig!.RootElement, "gatewayId") == id).OrderBy(d => Int(d.ConnectionConfig!.RootElement, "slaveId")).ToList();
    }

    // ======================================================================= QM-07 – tra cứu có đệm (chỉ đọc)
    /// <summary>Datalogger của gateway qua bộ đệm ngắn hạn (chỉ đọc – đường thu nhận). Thiết lập/cấu hình gửi gateway dùng <see cref="LoggersAsync"/>.</summary>
    private Task<List<Datalogger>> CachedLoggersAsync(Persistence.Gateway g, CancellationToken ct, Func<List<Datalogger>, bool>? stale = null) =>
        cache.GetAsync($"dl:{g.GatewayId:N}", () => LoggersAsync(g, ct), stale ?? (_ => false));

    /// <summary>Kênh vật lý của datalogger (AsNoTracking, chỉ đọc) qua bộ đệm ngắn hạn.</summary>
    private Task<List<PhysicalChannel>> CachedChannelsAsync(Guid dataloggerId, CancellationToken ct, Func<List<PhysicalChannel>, bool>? stale = null) =>
        cache.GetAsync($"ch:{dataloggerId:N}", () => db.PhysicalChannels.AsNoTracking().Where(c => c.DataloggerId == dataloggerId).ToListAsync(ct), stale ?? (_ => false));

    /// <summary>Danh tính nguồn của gateway – chỉ dùng SourceIdentityId/ProjectId (không đổi theo thời gian) nên đệm an toàn.</summary>
    private Task<SourceIdentity> CachedIdentityAsync(Persistence.Gateway g, CancellationToken ct) =>
        cache.GetAsync($"si:{g.SourceIdentityId:N}", () => db.SourceIdentities.AsNoTracking().SingleAsync(s => s.SourceIdentityId == g.SourceIdentityId, ct));

    private Task<string> CachedProjectCodeAsync(Guid projectId, CancellationToken ct) =>
        cache.GetAsync($"pj:{projectId:N}", () => db.Projects.AsNoTracking().Where(p => p.ProjectId == projectId).Select(p => p.Code).SingleAsync(ct));

    /// <summary>
    /// QM-07: nạp MỘT lần mọi ánh xạ hiện hành (kênh, thứ nguyên) của các kênh một thiết bị tại thời điểm <paramref name="at"/> – thay cho một truy vấn
    /// nối 4 bảng mỗi kênh. Không đệm qua bản tin (ánh xạ đổi khi lắp/thay cảm biến; dùng bản cũ sẽ làm số đọc bị cách ly SOURCE_NOT_MAPPED).
    /// </summary>
    private async Task<Dictionary<(Guid ChannelId, string Dimension), MapRef>> PreloadMapsAsync(Persistence.Gateway g, IReadOnlyCollection<Guid> channelIds, DateTimeOffset at, CancellationToken ct)
    {
        if (channelIds.Count == 0) return [];
        var ids = channelIds.Select(x => (Guid?)x).ToList(); // channel_id có thể null (ánh xạ không qua kênh)
        var rows = await (from mv in db.SourceMappingVersions
                          join me in db.Measurements on mv.MeasurementId equals me.MeasurementId
                          join q in db.QuantityDefinitions on me.QuantityId equals q.QuantityId
                          join s in db.SignalSources on mv.SignalSourceId equals s.SignalSourceId
                          where ids.Contains(mv.ChannelId) && s.SourceIdentityId == g.SourceIdentityId && mv.SupersededAt == null
                                && mv.EffectiveFrom <= at && (mv.EffectiveTo == null || mv.EffectiveTo > at)
                          select new { mv.ChannelId, q.Dimension, mv.SignalSourceId, mv.MeasurementId, mv.Revision }).AsNoTracking().ToListAsync(ct);
        // cùng quy tắc với MappingAsync: nhiều bản thì lấy Revision lớn nhất
        return rows.GroupBy(x => (ChannelId: x.ChannelId!.Value, x.Dimension))
            .ToDictionary(x => x.Key, x => x.OrderByDescending(r => r.Revision).Select(r => new MapRef(r.SignalSourceId, r.MeasurementId, r.Revision)).First());
    }

    public Task<Persistence.Gateway?> ByIdentityAsync(Guid sourceIdentityId, CancellationToken ct) =>
        db.Gateways.SingleOrDefaultAsync(g => g.SourceIdentityId == sourceIdentityId && g.Status == "active", ct);

    public async Task<Persistence.Gateway?> ByTopicAsync(string projectCode, string gatewayCode, CancellationToken ct) =>
        await (from g in db.Gateways join p in db.Projects on g.ProjectId equals p.ProjectId
               where p.Code == projectCode && g.Code == gatewayCode && g.Status == "active" select g).SingleOrDefaultAsync(ct);

    // ======================================================================= bản tin đo
    public async Task<GatewayResult> ProcessTelemetryAsync(Persistence.Gateway g, JsonElement payload, string transport, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var identity = await CachedIdentityAsync(g, ct); // QM-07: đệm (chỉ đọc)
        var clean = GatewayEnvelopeParser.StripSecret(payload);
        var (env, errors) = GatewayEnvelopeParser.Parse(payload);
        var projectCode = await CachedProjectCodeAsync(g.ProjectId, ct);
        if (env is not null)
        {
            if (env.GatewayId != g.Code) errors = [$"gatewayId {env.GatewayId} không khớp gateway của mã kết nối ({g.Code})"];
            else if (env.ProjectId != projectCode) errors = [$"projectId {env.ProjectId} không khớp dự án {projectCode}"];
        }
        var artifactNew = await StoreArtifactAsync(identity, g, clean, env, errors, now, ct);
        if (errors.Count > 0)
        {
            Diag(g, "GATEWAY_MESSAGE_REJECTED", null, new { transport, errors });
            await db.SaveChangesAsync(ct);
            return new(env is null ? GatewayResultKind.Rejected : GatewayResultKind.Forbidden, errors);
        }

        // số thứ tự trong phiên khởi động: thiếu → sự kiện, không tạo dữ liệu giả
        var st = await db.GatewaySequences.SingleOrDefaultAsync(x => x.GatewayId == g.GatewayId && x.BootId == env!.BootId, ct);
        var gap = GatewaySequence.Gap(st?.LastSequence, env!.Sequence);
        if (gap is { } m) Diag(g, "MISSING_SEQUENCE", null, new { env.BootId, from = m.From, to = m.To, count = m.To - m.From + 1 });
        if (st is null) db.GatewaySequences.Add(new GatewaySequenceState { GatewayId = g.GatewayId, BootId = env.BootId, LastSequence = env.Sequence, LastMessageAt = env.Timestamp, UpdatedAt = now });
        else if (env.Sequence > st.LastSequence) { st.LastSequence = env.Sequence; st.LastMessageAt = env.Timestamp; st.UpdatedAt = now; }

        // thiết bị → datalogger theo slaveId; kênh GOOD → số đọc mA/V
        // RS-22: thiết bị trong bản tin chưa có trong bản đệm (datalogger vừa thêm ở tiến trình API) → nạp lại ngay, không bỏ số đọc 30 s
        var loggers = await CachedLoggersAsync(g, ct, l => env.Devices.Any(dev => !l.Any(x => x.SerialNumber == dev.DeviceId)
            && (dev.DeviceType == AceAdl200a.DeviceType || !l.Any(x => Int(x.ConnectionConfig!.RootElement, "slaveId") == dev.SlaveId))));
        var readings = new List<CanonicalReading>();
        var health = new JsonObject();
        foreach (var dev in env.Devices)
        {
            // Theo serial trước (nhiều cổng có thể trùng ID logger/slave); Z-8AI cũ: theo slave như trước.
            var d = loggers.FirstOrDefault(x => x.SerialNumber == dev.DeviceId)
                    ?? (dev.DeviceType == AceAdl200a.DeviceType ? null : loggers.FirstOrDefault(x => Int(x.ConnectionConfig!.RootElement, "slaveId") == dev.SlaveId));
            if (d is null) { Diag(g, "UNREGISTERED_DEVICE", dev.DeviceId, new { dev.SlaveId, dev.DeviceType }); continue; }
            if (dev.DeviceType == AceAdl200a.DeviceType)
            {
                await AceDeviceAsync(g, env, dev, d, readings, health, now, ct);
                continue;
            }
            health[$"{HealthPrefix}{d.SerialNumber}.comm"] = dev.CommStatus == "GOOD"
                ? new JsonObject { ["at"] = env.Timestamp.ToString("O"), ["transport"] = $"{env.NetworkType}+{env.TransportProtocol}" }
                : new JsonObject { ["code"] = dev.ErrorCode ?? "COMM_ERROR", ["error"] = dev.ErrorCode ?? "Gateway báo lỗi đọc Z-8AI", ["at"] = env.Timestamp.ToString("O") };
            var states = new JsonArray();
            var suspect = (dev.Status is { } stt && (stt & 0xE000) != 0) || dev.Errors is > 0;
            var channels = await CachedChannelsAsync(d.DataloggerId, ct, // RS-22: kênh vừa thêm chưa có trong bản đệm → nạp lại ngay
                cs => dev.Channels.Any(c => c.Quality == GwQualities.Good && !cs.Any(x => x.ChannelCode == c.Channel.ToString())));
            var maps = await PreloadMapsAsync(g, channels.Select(x => x.ChannelId).ToList(), env.Timestamp, ct); // QM-07: 1 truy vấn / thiết bị
            foreach (var c in dev.Channels)
            {
                var state = c.Quality;
                (double? Value, string Unit, string Dimension, string? Note) conv = (null, "", "", null);
                if (c.Quality == GwQualities.Good && c.Raw is { } raw)
                {
                    if (c.Scale is null) state = "NO_SCALE";
                    else if (!c.Scale.Enabled) state = "DISABLED_IN_DEVICE";
                    else { conv = Z8AiScale.Convert(raw, c.Scale); if (conv.Value is null) state = conv.Note!; }
                }
                states.Add(new JsonObject { ["channel"] = c.Channel, ["state"] = state, ["n"] = c.Raw, ["electrical"] = conv.Value, ["unit"] = conv.Unit });
                if (conv.Value is not { } value) continue;
                var ch = channels.FirstOrDefault(x => x.ChannelCode == c.Channel.ToString());
                if (ch is null) continue; // kênh đã bị xóa khỏi datalogger – không nhận số
                var map = maps.TryGetValue((ch.ChannelId, conv.Dimension), out var known) ? known : await MappingAsync(g, d, ch, conv.Dimension, conv.Unit, env.Timestamp, now, ct);
                var notes = new List<string>();
                if (suspect) notes.Add($"DEV_STATUS_{dev.Status ?? 0:X4}_ERR_{dev.Errors ?? 0:X4}");
                if (conv.Note is not null) notes.Add(conv.Note);
                readings.Add(new CanonicalReading($"{env.MessageId}/{dev.DeviceId}/ch{c.Channel}", map.SignalSourceId, map.MeasurementId, env.Timestamp,
                    new RawValue(RawValue.KindNumber, value), conv.Unit, SourceTimestampQualities.SourceClock, env.Sequence, ch.ChannelId, d.DataloggerId,
                    MappingRevision: map.Revision, QualitySource: notes.Count == 0 ? null : string.Join(";", notes)));
            }
            health[$"{HealthPrefix}{d.SerialNumber}.channels"] = states;
        }
        health[$"{HealthPrefix}info"] = new JsonObject
        {
            ["code"] = g.Code, ["network"] = env.NetworkType, ["transport"] = env.TransportProtocol, ["bootId"] = env.BootId, ["sequence"] = env.Sequence,
            ["messageAt"] = env.Timestamp.ToString("O"),
        };
        // USR-M100: bản tin do máy chủ tự dựng – chỉ coi là "trực tuyến" khi M100 thật sự trả lời (có dòng phản hồi)
        if (g.Model != UsrM100.Model || env.Devices.Any(x => x.CommStatus == "GOOD")) { g.LastSeenAt = now; g.LastNetwork = env.NetworkType; g.LastTransport = env.TransportProtocol; }
        await MergeHealthAsync(identity, g, health, env.Timestamp, now, ct);
        await db.SaveChangesAsync(ct);

        if (readings.Count == 0) return new(artifactNew ? GatewayResultKind.Accepted : GatewayResultKind.Duplicate, [], 0, gap, g.ConfigVersion);
        // batchId tất định theo messageId → gửi lại (QoS 1 / thử lại / đổi đường truyền) = cùng lô = không ghi lại (FR-007, T09)
        var batch = new CanonicalReadingBatch("1.0.0", DeterministicId(g.GatewayId, env.MessageId), identity.SourceIdentityId, identity.ProjectId, env.Timestamp, readings);
        var r = await ingestion.IngestAsync(identity, JsonSerializer.SerializeToElement(batch, Json), ct);
        return r.Kind switch
        {
            IngestionResultKind.DurableAccepted => new(GatewayResultKind.Accepted, [], readings.Count, gap, g.ConfigVersion),
            IngestionResultKind.AlreadyAccepted => new(GatewayResultKind.Duplicate, [], 0, gap, g.ConfigVersion),
            // cùng messageId nhưng nội dung khác: vẫn là bản tin đã nhận (dedup theo messageId – FR-007), không ghi lại; ghi sự kiện để soát lỗi gateway
            IngestionResultKind.Collision => await ReusedAsync(g, env.MessageId, ct),
            IngestionResultKind.Unavailable => new(GatewayResultKind.Unavailable, ["Kho dữ liệu tạm không sẵn sàng – gửi lại sau"]),
            _ => new(GatewayResultKind.Rejected, r.Violations ?? [r.Kind.ToString()]),
        };
    }

    public const int AceMeasureTimeoutDefault = 120_000, AceGapDefault = 3_000;

    /// <summary>
    /// ACE ADL-200A qua gateway: phân tích dòng MES → tần số (Hz), nhiệt độ (°C – thermistor 3K), điện áp (V) theo kênh; mỗi (kênh, thứ nguyên) một số đọc.
    /// Giờ số liệu = giờ mốc của gateway (đã hiệu chỉnh theo máy chủ); giờ thiết bị giữ trong bản tin gốc. Lỗi/tần số 0 → không gửi số (không thay bằng 0).
    /// </summary>
    private async Task AceDeviceAsync(Persistence.Gateway g, GwEnvelope env, GwDevice dev, Datalogger d, List<CanonicalReading> readings, JsonObject health,
        DateTimeOffset now, CancellationToken ct)
    {
        var cfg = d.ConnectionConfig!.RootElement;
        var parsed = AceAdl200a.Parse(dev.Lines ?? [], dev.SlaveId);
        var comm = new JsonObject { ["at"] = env.Timestamp.ToString("O"), ["transport"] = $"{env.NetworkType}+{env.TransportProtocol}", ["port"] = dev.Port,
            ["logger"] = dev.SlaveId, ["measureMs"] = dev.MeasureMs, ["lines"] = dev.Lines?.Count ?? 0, ["readings"] = parsed.Readings.Count };
        string? error = dev.CommStatus != "GOOD" ? dev.ErrorCode ?? "COMM_ERROR" : parsed.Nak is { } nk ? $"NAK:{nk}" : parsed.Readings.Count == 0 ? "NO_MES_LINE" : null;
        if (error is not null) { comm["code"] = error; comm["error"] = error switch { "TIMEOUT" => "ADL-200A không trả lời trong thời gian chờ đo",
            "GATEWAY_OFFLINE" => "Chờ gateway: USR-M100 mất kết nối – chưa hỏi được ADL-200A",
            "WAITING_GATEWAY" => "Chờ gateway: USR-M100 chưa kết nối MQTT lần nào – chưa hỏi được ADL-200A", _ => $"ADL-200A: {error}" }; }
        if (parsed.Unknown.Count > 0) { comm["unknownLines"] = parsed.Unknown.Count; Diag(g, "ACE_UNKNOWN_LINES", d.SerialNumber, new { lines = parsed.Unknown.Take(5) }); }
        health[$"{HealthPrefix}{d.SerialNumber}.comm"] = comm;
        if (error is not null)
        {
            // N1: gateway chưa nối / mất nối KHÔNG phải lỗi datalogger → không ghi ACE_DEVICE_ERROR
            if (error is not ("GATEWAY_OFFLINE" or "WAITING_GATEWAY")) Diag(g, "ACE_DEVICE_ERROR", d.SerialNumber, new { error, dev.Port, logger = dev.SlaveId, dev.MeasureMs });
            return;
        }

        var temp = (Str(cfg, "temperatureSensor") ?? "THERMISTOR_3K").ToUpperInvariant();
        double D(string k, double def) => cfg.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var x) ? x : def;
        var (ta, tb, tc) = (D("thermistorA", AceAdl200a.ThA), D("thermistorB", AceAdl200a.ThB), D("thermistorC", AceAdl200a.ThC));
        var channels = await CachedChannelsAsync(d.DataloggerId, ct);
        var maps = await PreloadMapsAsync(g, channels.Select(x => x.ChannelId).ToList(), env.Timestamp, ct); // QM-07: 1 truy vấn / thiết bị
        // chỉ lấy đại lượng đã khai (mặc định Hz + °C); khác → giữ trong bản tin gốc, không tạo chuỗi số liệu
        var wanted = cfg.TryGetProperty("dimensions", out var dv) && dv.ValueKind == JsonValueKind.Array
            ? dv.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToHashSet()
            : [.. AceAdl200a.DefaultDimensions];
        var states = new JsonArray();
        foreach (var r in parsed.Readings)
        {
            var (v, note) = AceAdl200a.Convert(r, temp, ta, tb, tc);
            if (v is not null && !wanted.Contains(v.Dimension)) (v, note) = (null, "NOT_SELECTED");
            states.Add(new JsonObject { ["channel"] = r.Channel, ["type"] = r.Type, ["raw"] = r.Raw, ["deviceTime"] = r.DeviceLocal.ToString("yyyy-MM-ddTHH:mm:ss"),
                ["value"] = v?.Value, ["unit"] = v?.Unit, ["state"] = note ?? "OK" });
            if (v is null) continue;
            var ch = channels.FirstOrDefault(x => x.ChannelCode == r.Channel.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (ch is null) continue; // kênh đã bị xóa khỏi datalogger
            var map = maps.TryGetValue((ch.ChannelId, v.Dimension), out var known) ? known : await MappingAsync(g, d, ch, v.Dimension, v.Unit, env.Timestamp, now, ct);
            readings.Add(new CanonicalReading($"{env.MessageId}/{dev.DeviceId}/ch{r.Channel}/{v.Dimension}", map.SignalSourceId, map.MeasurementId, env.Timestamp,
                new RawValue(RawValue.KindNumber, v.Value), v.Unit, SourceTimestampQualities.SourceClock, env.Sequence, ch.ChannelId, d.DataloggerId,
                MappingRevision: map.Revision));
        }
        health[$"{HealthPrefix}{d.SerialNumber}.channels"] = states;
    }

    private async Task<GatewayResult> ReusedAsync(Persistence.Gateway g, string messageId, CancellationToken ct)
    {
        Diag(g, "MESSAGE_ID_REUSED", null, new { messageId, note = "Cùng messageId, nội dung khác – giữ bản đã nhận" });
        await db.SaveChangesAsync(ct);
        return new(GatewayResultKind.Duplicate, [], 0, null, g.ConfigVersion);
    }

    // ======================================================================= heartbeat / trạng thái
    public async Task<int> ProcessHeartbeatAsync(Persistence.Gateway g, JsonElement payload, string transport, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var identity = await db.SourceIdentities.SingleAsync(s => s.SourceIdentityId == g.SourceIdentityId, ct);
        var node = JsonNode.Parse(GatewayEnvelopeParser.StripSecret(payload))!.AsObject();
        node["receivedVia"] = transport; node["receivedAt"] = now.ToString("O");
        var at = payload.TryGetProperty("timestamp", out var t) && t.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(t.GetString(), out var ts) ? ts : now;
        // độ lệch giờ gateway (giờ trên heartbeat − giờ máy chủ nhận; gồm độ trễ mạng) – hiện ở trang thiết bị, cảnh báo > 2 s / > 60 s
        if (at != now) node["clockSkewMs"] = Math.Round((at - now).TotalMilliseconds);
        g.LastSeenAt = now;
        if (payload.TryGetProperty("networkType", out var n) && n.ValueKind == JsonValueKind.String) g.LastNetwork = n.GetString();
        g.LastTransport = transport;
        await MergeHealthAsync(identity, g, new JsonObject { [$"{HealthPrefix}heartbeat"] = node }, at, now, ct);
        await db.SaveChangesAsync(ct);
        return g.ConfigVersion;
    }

    // ======================================================================= tiện ích
    private sealed record MapRef(Guid SignalSourceId, Guid MeasurementId, int Revision);

    /// <summary>Ánh xạ hiện hành của (kênh, thứ nguyên); chưa có → tự tạo chuỗi số đọc thô (tự dò kênh có tín hiệu) với nguồn của gateway.</summary>
    private async Task<MapRef> MappingAsync(Persistence.Gateway g, Datalogger d, PhysicalChannel ch, string dim, string unit, DateTimeOffset at, DateTimeOffset now, CancellationToken ct)
    {
        var m = await (from mv in db.SourceMappingVersions
                       join me in db.Measurements on mv.MeasurementId equals me.MeasurementId
                       join q in db.QuantityDefinitions on me.QuantityId equals q.QuantityId
                       join s in db.SignalSources on mv.SignalSourceId equals s.SignalSourceId
                       where mv.ChannelId == ch.ChannelId && q.Dimension == dim && s.SourceIdentityId == g.SourceIdentityId && mv.SupersededAt == null
                             && mv.EffectiveFrom <= at && (mv.EffectiveTo == null || mv.EffectiveTo > at)
                       orderby mv.Revision descending
                       select new MapRef(mv.SignalSourceId, mv.MeasurementId, mv.Revision)).FirstOrDefaultAsync(ct);
        if (m is not null) return m;
        // Kênh đang nối CÙNG THỨ NGUYÊN với nguồn khác (vd. vừa chuyển từ collector sang gateway) → đóng bản cũ để không nhận hai nơi.
        // Chỉ cùng thứ nguyên: kênh dây rung có tần số + nhiệt độ (ACE ADL-200A) – tạo ánh xạ nhiệt độ không được đóng ánh xạ tần số (lỗi bắt được 25/11).
        var busy = await (from x in db.SourceMappingVersions
                          join me in db.Measurements on x.MeasurementId equals me.MeasurementId
                          join q in db.QuantityDefinitions on me.QuantityId equals q.QuantityId
                          where x.ChannelId == ch.ChannelId && x.SupersededAt == null && x.EffectiveTo == null && q.Dimension == dim
                          select x).ToListAsync(ct);
        var q0 = await db.QuantityDefinitions.Where(x => x.Dimension == dim && x.CanonicalUnit == unit).OrderBy(x => x.Code).FirstOrDefaultAsync(ct);
        if (q0 is null) { q0 = new QuantityDefinition { QuantityId = Guid.CreateVersion7(), Code = $"{dim.ToUpperInvariant()}_{unit.ToUpperInvariant()}", Dimension = dim, CanonicalUnit = unit }; db.QuantityDefinitions.Add(q0); }
        var reuse = busy.Count > 0 ? await db.Measurements.SingleOrDefaultAsync(x => x.MeasurementId == busy[0].MeasurementId && x.QuantityId == q0.QuantityId, ct) : null;
        var from = at < now ? at.AddSeconds(-1) : now;
        foreach (var b in busy) b.EffectiveTo = from > b.EffectiveFrom ? from : b.EffectiveFrom.AddMilliseconds(1);
        await db.SaveChangesAsync(ct);
        var meas = reuse;
        if (meas is null)
        {
            var code = $"{d.SerialNumber}-K{ch.ChannelCode}";
            for (var i = 2; await db.Measurements.AnyAsync(x => x.ProjectId == g.ProjectId && x.Code == code, ct); i++) code = $"{d.SerialNumber}-K{ch.ChannelCode}-{i}";
            meas = new Measurement { MeasurementId = Guid.CreateVersion7(), ProjectId = g.ProjectId, QuantityId = q0.QuantityId, Code = code };
            db.Measurements.Add(meas);
        }
        var src = new SignalSource { SignalSourceId = Guid.CreateVersion7(), ProjectId = g.ProjectId, SourceIdentityId = g.SourceIdentityId, Kind = "VIA_CHANNEL" };
        db.SignalSources.Add(src);
        await db.SaveChangesAsync(ct);
        var sensorId = busy.FirstOrDefault(x => x.MeasurementId == meas.MeasurementId)?.SensorId;
        var mv2 = new SourceMappingVersion
        {
            MappingVersionId = Guid.CreateVersion7(), SignalSourceId = src.SignalSourceId, MeasurementId = meas.MeasurementId, ChannelId = ch.ChannelId, SensorId = sensorId,
            EffectiveFrom = from, RecordedAt = now, Revision = 1, ChangeReason = "Gateway WECON: kênh có tín hiệu – tự nối", ChangedBy = $"gateway:{g.Code}",
        };
        db.SourceMappingVersions.Add(mv2);
        Diag(g, "CHANNEL_AUTO_MAPPED", d.SerialNumber, new { channel = ch.ChannelCode, measurement = meas.Code, dim, unit });
        await db.SaveChangesAsync(ct);
        return new MapRef(src.SignalSourceId, meas.MeasurementId, 1);
    }

    private async Task<bool> StoreArtifactAsync(SourceIdentity identity, Persistence.Gateway g, byte[] clean, GwEnvelope? env, IReadOnlyList<string> errors, DateTimeOffset now, CancellationToken ct)
    {
        var sha = Convert.ToHexStringLower(SHA256.HashData(clean));
        if (await db.RawArtifacts.AnyAsync(a => a.SourceIdentityId == identity.SourceIdentityId && a.Sha256 == sha, ct)) return false;
        db.RawArtifacts.Add(new RawArtifact
        {
            ArtifactId = Guid.CreateVersion7(), SourceIdentityId = identity.SourceIdentityId, ProjectId = identity.ProjectId, Sha256 = sha, SizeBytes = clean.Length,
            ContentType = "application/json", Content = clean, Adapter = Adapter, ParserVersion = "1.0", DeviceSerial = g.Code,
            CapturedAt = env?.Timestamp ?? now, ReceivedAt = now, ParseStatus = errors.Count == 0 ? "PARSED" : "REJECTED",
            ParseNote = errors.Count == 0 ? $"{env!.MessageId} {env.NetworkType}+{env.TransportProtocol}" : string.Join("; ", errors).Length > 500 ? string.Join("; ", errors)[..500] : string.Join("; ", errors),
        });
        return true;
    }

    /// <summary>
    /// N2 (R04): sự kiện kết nối / ngắt kết nối từ nhật ký Mosquitto. Kết nối: tìm gateway theo tài khoản gw-{GatewayId:N}; ngắt: Mosquitto chỉ ghi mã client
    /// → tìm gateway có Code = mã client (USR-M100 đặt Client ID = mã gateway). Không đổi LastSeenAt (đó là «datalogger trả lời»).
    /// Sự kiện cũ hơn mốc đã ghi bị bỏ qua (thứ tự giao tin không bảo đảm khi cầu nối kết nối lại). Trả false khi không khớp gateway nào.
    /// </summary>
    public async Task<bool> NotePresenceAsync(MosquittoLogEvent e, CancellationToken ct)
    {
        var at = e.At ?? clock.GetUtcNow();
        Persistence.Gateway? g;
        if (e.Kind == MosquittoLog.Connected)
        {
            if (e.GatewayId is not { } id) return false;
            g = await db.Gateways.SingleOrDefaultAsync(x => x.GatewayId == id && x.Status == "active", ct);
        }
        else
        {
            var list = await db.Gateways.Where(x => x.Code == e.ClientId && x.Status == "active").ToListAsync(ct);
            g = list.Count == 1 ? list[0] : list.Where(x => x.MqttConnectedAt != null).OrderByDescending(x => x.MqttConnectedAt).FirstOrDefault();
        }
        if (g is null) return false;
        if (e.Kind == MosquittoLog.Connected)
        {
            if (g.MqttConnectedAt is { } c && c >= at) return true;
            g.MqttConnectedAt = at;
        }
        else
        {
            if (g.MqttDisconnectedAt is { } d && d >= at) return true;
            g.MqttDisconnectedAt = at;
        }
        var identity = await db.SourceIdentities.SingleAsync(s => s.SourceIdentityId == g.SourceIdentityId, ct);
        await MergeHealthAsync(identity, g, new JsonObject
        {
            [$"{HealthPrefix}mqtt"] = new JsonObject { ["state"] = e.Kind == MosquittoLog.Connected ? "ONLINE" : "OFFLINE", ["at"] = at.ToString("O"), ["clientId"] = e.ClientId },
        }, at, clock.GetUtcNow(), ct);
        await db.SaveChangesAsync(ct);
        log.LogInformation("Gateway {Gateway}: MQTT {Kind} lúc {At:O}", g.Code, e.Kind, at);
        return true;
    }

    private async Task MergeHealthAsync(SourceIdentity identity, Persistence.Gateway g, JsonObject add, DateTimeOffset reportedAt, DateTimeOffset now, CancellationToken ct)
    {
        var h = await db.CollectorHealth.SingleOrDefaultAsync(x => x.SourceIdentityId == identity.SourceIdentityId, ct);
        var node = h is null ? new JsonObject() : JsonNode.Parse(h.Snapshot.RootElement.GetRawText())!.AsObject();
        // N4: bỏ khóa "wecon.*" cũ – nếu để lại, bộ đọc theo đuôi ".{serial}.comm" (PointHealth) có thể đọc nhầm trạng thái cũ
        foreach (var k in node.Select(x => x.Key).Where(k => k.StartsWith(LegacyHealthPrefix, StringComparison.Ordinal)).ToList()) node.Remove(k);
        foreach (var kv in add.ToList()) { add.Remove(kv.Key); node[kv.Key] = kv.Value; }
        var doc = JsonSerializer.SerializeToDocument(node);
        if (h is null) db.CollectorHealth.Add(new CollectorHealth { SourceIdentityId = identity.SourceIdentityId, ProjectId = g.ProjectId, ReportedAt = reportedAt, ReceivedAt = now, CollectorVersion = g.Model, Snapshot = doc });
        else { h.ReportedAt = reportedAt; h.ReceivedAt = now; h.CollectorVersion = g.Model; h.Snapshot = doc; }
    }

    private void Diag(Persistence.Gateway g, string code, string? serial, object detail)
    {
        log.LogInformation("Gateway {Gateway}: {Code} {Serial}", g.Code, code, serial);
        db.EdgeDiagnostics.Add(new EdgeDiagnostic
    {
        DiagnosticId = Guid.CreateVersion7(), SourceIdentityId = g.SourceIdentityId, ProjectId = g.ProjectId, OccurredAt = clock.GetUtcNow(), ReceivedAt = clock.GetUtcNow(),
        Code = code, DeviceSerial = serial ?? g.Code, Detail = JsonSerializer.SerializeToDocument(detail),
    });
    }

    /// <summary>Định danh lô tất định từ (gateway, messageId) – cùng messageId qua bất kỳ đường truyền nào = cùng lô.</summary>
    public static Guid DeterministicId(Guid gatewayId, string messageId)
    {
        var h = SHA256.HashData(Encoding.UTF8.GetBytes($"{gatewayId:N}|{messageId}"));
        var b = h[..16];
        b[6] = (byte)((b[6] & 0x0F) | 0x50); b[8] = (byte)((b[8] & 0x3F) | 0x80); // dạng UUID v5
        return new Guid(b, bigEndian: true);
    }

    public static string? Str(JsonElement c, string k) => c.TryGetProperty(k, out var v) ? v.ValueKind == JsonValueKind.String ? v.GetString() : v.ValueKind == JsonValueKind.Number ? v.GetRawText() : null : null;
    public static int? Int(JsonElement c, string k) => c.TryGetProperty(k, out var v) ? v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i
        : v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), out var j) ? j : null : null;
}
