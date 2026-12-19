using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AitoGSM.Domain.Gateway;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MQTTnet;
using MQTTnet.Client;
using MQTTnet.Protocol;

namespace AitoGSM.Infrastructure.Gateway;

/// <summary>Cầu nối MQTT cho gateway (P1/P2). Bản "tắt" dùng khi chưa bật MQTT (Mqtt:Enabled=false) – HTTPS (P3/P4) vẫn chạy đủ.</summary>
public interface IGatewayMqtt
{
    bool Enabled { get; }
    /// <summary>Tạo/cập nhật tài khoản MQTT riêng của gateway (mật khẩu = mã kết nối) + quyền chủ đề chỉ trong không gian của chính nó.</summary>
    Task<string?> ProvisionAsync(string username, string password, string topicBase, CancellationToken ct);
    /// <summary>Gửi cấu hình (giữ lại – retained) xuống gateway: website điều khiển chu kỳ đo/gửi, thiết bị, đường truyền.</summary>
    Task PublishConfigAsync(string topicBase, JsonObject config, CancellationToken ct);
    /// <summary>Tạo/cập nhật tài khoản MQTT với danh sách quyền chủ đề riêng (USR-M100: 2 cổng up/down + will).</summary>
    Task<string?> ProvisionAsync(string username, string password, JsonArray acls, CancellationToken ct);
    /// <summary>Đang nối môi giới MQTT (USR-M100: máy chủ chỉ hỏi được khi đang nối).</summary>
    bool Connected { get; }
    /// <summary>Gửi byte thô (truyền trong suốt) – USR-M100 đẩy nguyên văn ra RS-485 của cổng.</summary>
    Task PublishRawAsync(string topic, byte[] payload, CancellationToken ct);
    /// <summary>Nhận byte thô từ chủ đề .../comN/up và .../will (USR-M100).</summary>
    void OnRaw(Func<string, byte[], Task> handler);
    /// <summary>AR2: nhận lệnh nội bộ «Đo ngay» / «Dò ADL» từ tiến trình API (chỉ tiến trình thu nhận chế độ Worker mới nghe chủ đề lệnh).</summary>
    void OnCommand(Action<string, Guid> handler) { }
}

public sealed class NoGatewayMqtt : IGatewayMqtt
{
    public bool Enabled => false;
    public Task<string?> ProvisionAsync(string username, string password, string topicBase, CancellationToken ct) => Task.FromResult<string?>("MQTT chưa bật trên máy chủ – gateway dùng HTTPS (P3/P4).");
    public Task PublishConfigAsync(string topicBase, JsonObject config, CancellationToken ct) => Task.CompletedTask;
    public Task<string?> ProvisionAsync(string username, string password, JsonArray acls, CancellationToken ct) => Task.FromResult<string?>("MQTT chưa bật trên máy chủ – USR-M100 cần MQTT.");
    public bool Connected => false;
    public Task PublishRawAsync(string topic, byte[] payload, CancellationToken ct) => Task.CompletedTask;
    public void OnRaw(Func<string, byte[], Task> handler) { }
}

/// <summary>
/// MQTT (Mosquitto, mạng nội bộ Docker): nhận aitomonitoring/v1/{project}/{station}/{gateway}/telemetry|heartbeat|status (QoS 1)
/// và chuyển vào GatewayService – CÙNG xử lý với HTTPS (một payload, một chống trùng, một lõi tính). Môi giới xác thực gateway bằng
/// tài khoản riêng + ACL chỉ cho phép chủ đề của chính nó (dynamic-security); máy chủ vẫn đối chiếu gatewayId trong bản tin với chủ đề.
/// </summary>
public sealed class MqttGatewayBridge(IServiceScopeFactory scopes, IConfiguration cfg, ILogger<MqttGatewayBridge> log) : BackgroundService, IGatewayMqtt
{
    public bool Enabled => true;
    /// <summary>AR2: false ở chế độ Api – chỉ nối để gửi lệnh / cấp tài khoản, không nhận số liệu (tiến trình «thu-nhan» nhận).</summary>
    public bool ReceivesData => _mode != AcquisitionModes.Api;
    private readonly string _mode = AcquisitionModes.Of(cfg);
    private Action<string, Guid>? _command;
    public void OnCommand(Action<string, Guid> handler) => _command = handler;
    private readonly MqttFactory _factory = new();
    private IMqttClient? _client;
    private readonly ConcurrentDictionary<string, TaskCompletionSource<JsonElement>> _pending = new();
    private const string DynSec = "$CONTROL/dynamic-security/v1";
    private Func<string, byte[], Task>? _raw;
    public bool Connected => _client is { IsConnected: true };
    public void OnRaw(Func<string, byte[], Task> handler) => _raw = handler;

    public async Task PublishRawAsync(string topic, byte[] payload, CancellationToken ct)
    {
        if (_client is not { IsConnected: true }) throw new InvalidOperationException("Máy chủ chưa nối môi giới MQTT");
        await _client.PublishAsync(new MqttApplicationMessageBuilder().WithTopic(topic).WithPayload(payload)
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce).WithRetainFlag(false).Build(), ct);
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var host = cfg["Mqtt:Host"] ?? "mosquitto"; var port = cfg.GetValue("Mqtt:Port", 1883);
        while (!ct.IsCancellationRequested)
        {
            try
            {
                _client = _factory.CreateMqttClient();
                _client.ApplicationMessageReceivedAsync += OnMessage;
                // AR2: tiến trình thu nhận dùng Client ID CỐ ĐỊNH + phiên bền (clean session = false) → môi giới giữ bản tin QoS 1 trong lúc
                // «thu-nhan» khởi động lại; tiến trình API (chỉ lệnh) không đăng ký số liệu nên dùng phiên sạch.
                var clientId = _mode switch
                {
                    AcquisitionModes.Worker => cfg["Mqtt:ClientId"] ?? "aito-thu-nhan",
                    AcquisitionModes.Api => $"aito-api-lenh-{Environment.MachineName}",
                    _ => $"aito-api-{Environment.MachineName}",
                };
                var opts = new MqttClientOptionsBuilder().WithTcpServer(host, port).WithClientId(clientId)
                    .WithCredentials(cfg["Mqtt:Username"], cfg["Mqtt:Password"]).WithCleanSession(!ReceivesData).WithKeepAlivePeriod(TimeSpan.FromSeconds(30)).Build();
                await _client.ConnectAsync(opts, ct);
                if (!ReceivesData)
                {
                    await _client.SubscribeAsync(_factory.CreateSubscribeOptionsBuilder()
                        .WithTopicFilter($"{DynSec}/response", MqttQualityOfServiceLevel.AtLeastOnce).Build(), ct);
                    await GrantInternalAsync(ct);
                    log.LogInformation("MQTT (API – chỉ lệnh, AR2): đã kết nối {Host}:{Port}", host, port);
                    while (_client.IsConnected && !ct.IsCancellationRequested) await Task.Delay(TimeSpan.FromSeconds(5), ct);
                }
                else
                {
                    if (_mode == AcquisitionModes.Worker)
                        await _client.SubscribeAsync(_factory.CreateSubscribeOptionsBuilder().WithTopicFilter(M100Command.Topic, MqttQualityOfServiceLevel.AtMostOnce) /* QoS 0: lệnh cũ không bị giữ lại chạy sau khi khởi động lại */.Build(), ct);
                    await _client.SubscribeAsync(_factory.CreateSubscribeOptionsBuilder()
                        .WithTopicFilter("aitomonitoring/v1/+/+/+/telemetry", MqttQualityOfServiceLevel.AtLeastOnce)
                        .WithTopicFilter("aitomonitoring/v1/+/+/+/heartbeat", MqttQualityOfServiceLevel.AtLeastOnce)
                        .WithTopicFilter("aitomonitoring/v1/+/+/+/status", MqttQualityOfServiceLevel.AtLeastOnce)
                        // USR-M100 (QĐ 26/11, khôi phục 15/12/2026): byte thô từ RS-485 của từng cổng + bản tin "will" khi M100 mất kết nối
                        .WithTopicFilter("aitomonitoring/v1/+/+/+/+/up", MqttQualityOfServiceLevel.AtLeastOnce)
                        .WithTopicFilter("aitomonitoring/v1/+/+/+/will", MqttQualityOfServiceLevel.AtLeastOnce)
                        // QĐ 15/12/2026 (G1): gateway GENERIC gửi bản tin của hãng (JSON / CSV / key=value) vào …/data
                        .WithTopicFilter("aitomonitoring/v1/+/+/+/data", MqttQualityOfServiceLevel.AtLeastOnce)
                        .WithTopicFilter($"{DynSec}/response", MqttQualityOfServiceLevel.AtLeastOnce).Build(), ct);
                    log.LogInformation("MQTT gateway: đã kết nối {Host}:{Port}", host, port);
                    await SubscribePresenceAsync(ct);
                    await PublishAllConfigsAsync(ct);
                    _customTopics.Clear();
                    for (var tick = 0; _client.IsConnected && !ct.IsCancellationRequested; tick++)
                    {
                        if (tick % 12 == 0) await RefreshCustomTopicsAsync(ct); // topic tùy chỉnh của gateway GENERIC: mỗi phút (thêm/sửa trên website)
                        await Task.Delay(TimeSpan.FromSeconds(5), ct);
                    }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception ex) { log.LogWarning(ex, "MQTT gateway: mất kết nối, thử lại sau 15 s"); }
            try { await Task.Delay(TimeSpan.FromSeconds(15), ct); } catch (OperationCanceledException) { return; }
        }
    }

    private async Task OnMessage(MqttApplicationMessageReceivedEventArgs e)
    {
        var topic = e.ApplicationMessage.Topic;
        var body = e.ApplicationMessage.PayloadSegment.ToArray();
        if (topic == $"{DynSec}/response")
        {
            try
            {
                using var doc = JsonDocument.Parse(body);
                foreach (var r in doc.RootElement.GetProperty("responses").EnumerateArray())
                    if (r.TryGetProperty("correlationData", out var c) && _pending.TryRemove(c.GetString()!, out var tcs)) tcs.TrySetResult(r.Clone());
            }
            catch (Exception ex) { log.LogWarning(ex, "MQTT dynsec: phản hồi không đọc được"); }
            return;
        }
        if (topic == M100Command.Topic)
        {
            if (M100Command.Decode(body) is { } c && _command is { } h) h(c.Cmd, c.GatewayId);
            else log.LogWarning("MQTT: lệnh nội bộ không hợp lệ / chưa có bộ xử lý");
            return;
        }
        if (topic == MosquittoLog.NoticeTopic)
        {
            await PresenceAsync(Encoding.UTF8.GetString(body));
            return;
        }
        if (_customTopics.TryGetValue(topic, out var customGatewayId))
        {
            await VendorAsync(customGatewayId, null, topic, body);
            return;
        }
        var parts = topic.Split('/');
        if ((parts.Length == 7 && parts[6] == "up") || (parts.Length == 6 && parts[5] == "will"))
        {
            if (_raw is { } h)
                try { await h(topic, body); } catch (Exception ex) { log.LogWarning(ex, "MQTT: lỗi xử lý byte thô {Topic}", topic); }
            return;
        }
        if (parts.Length != 6) return;
        if (parts[5] == "data") { await VendorAsync(null, parts, topic, body); return; }
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var svc = scope.ServiceProvider.GetRequiredService<GatewayService>();
            var g = await svc.ByTopicAsync(parts[2], parts[4], CancellationToken.None);
            if (g is null || g.StationCode != parts[3]) { log.LogWarning("MQTT: chủ đề {Topic} không thuộc gateway đã đăng ký – bỏ qua (ghi nhật ký)", topic); return; }
            using var doc = JsonDocument.Parse(body);
            if (parts[5] == "telemetry")
            {
                var r = await svc.ProcessTelemetryAsync(g, doc.RootElement, "MQTT", CancellationToken.None);
                if (r.Kind == GatewayResultKind.Unavailable) throw new InvalidOperationException("Kho dữ liệu tạm không sẵn sàng"); // không ACK → môi giới giao lại (QoS 1)
            }
            else await svc.ProcessHeartbeatAsync(g, doc.RootElement, "MQTT", CancellationToken.None);
        }
        catch (JsonException ex) { log.LogWarning(ex, "MQTT: bản tin không phải JSON trên {Topic}", topic); }
    }

    // ======================================================================= N2 – gateway trực tuyến theo môi giới
    /// <summary>
    /// N2 (R04): cấp quyền đọc nhật ký notice cho vai trò của máy chủ (dynsec addRoleACL – đã có thì Mosquitto báo lỗi trùng, bỏ qua) rồi đăng ký
    /// <see cref="MosquittoLog.NoticeTopic"/>. Cần mosquitto.conf có «log_dest topic»; thiếu thì không có tin nào đến, phần còn lại vẫn chạy như cũ.
    /// Đăng ký tách riêng: bị từ chối (SUBACK lỗi) không ảnh hưởng các chủ đề số liệu.
    /// </summary>
    private async Task SubscribePresenceAsync(CancellationToken ct)
    {
        try
        {
            var role = cfg["Mqtt:Role"] ?? cfg["Mqtt:Username"] ?? "aito-api";
            await CommandAsync(new JsonObject { ["command"] = "addRoleACL", ["rolename"] = role, ["acltype"] = "subscribePattern",
                ["topic"] = MosquittoLog.NoticeTopic, ["allow"] = true }, ct);
            var r = await _client!.SubscribeAsync(_factory.CreateSubscribeOptionsBuilder().WithTopicFilter(MosquittoLog.NoticeTopic, MqttQualityOfServiceLevel.AtMostOnce).Build(), ct);
            var code = r.Items.FirstOrDefault()?.ResultCode;
            if (code is MqttClientSubscribeResultCode.GrantedQoS0 or MqttClientSubscribeResultCode.GrantedQoS1 or MqttClientSubscribeResultCode.GrantedQoS2)
                log.LogInformation("MQTT: đang nghe sự kiện kết nối gateway ({Topic})", MosquittoLog.NoticeTopic);
            else log.LogWarning("MQTT: không đăng ký được {Topic} ({Code}) – trạng thái «gateway trực tuyến» chỉ dựa vào số liệu", MosquittoLog.NoticeTopic, code);
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "MQTT: không đăng ký được nhật ký kết nối"); }
    }

    /// <summary>AR2: tiến trình API cần quyền gửi lệnh vào chủ đề nội bộ (vai trò aito-api dùng chung cho cả hai tiến trình; đã có thì Mosquitto báo trùng – bỏ qua).</summary>
    private async Task GrantInternalAsync(CancellationToken ct)
    {
        try
        {
            var role = cfg["Mqtt:Role"] ?? cfg["Mqtt:Username"] ?? "aito-api";
            await CommandAsync(new JsonObject { ["command"] = "addRoleACL", ["rolename"] = role, ["acltype"] = "publishClientSend",
                ["topic"] = "aitomonitoring/internal/#", ["allow"] = true }, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "MQTT: không cấp được quyền chủ đề lệnh nội bộ"); }
    }

    private async Task PresenceAsync(string text)
    {
        // một bản tin có thể chứa một dòng; tách dòng cho chắc
        foreach (var line in text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (MosquittoLog.Parse(line) is not { } e) continue;
            if (e.Kind == MosquittoLog.Connected && e.GatewayId is null) continue; // máy chủ ứng dụng / tài khoản khác
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<GatewayService>().NotePresenceAsync(e, CancellationToken.None);
            }
            catch (Exception ex) { log.LogWarning(ex, "MQTT: lỗi ghi trạng thái kết nối {Client}", e.ClientId); }
        }
    }

    // ======================================================================= G1 – bản tin của hãng (gateway GENERIC)
    private readonly ConcurrentDictionary<string, Guid> _customTopics = new(StringComparer.Ordinal);

    /// <summary>Bản tin hãng: qua "{topicBase}/data" (parts) hoặc topic tùy chỉnh (gatewayId). Kho tạm lỗi → ném để môi giới giao lại (QoS 1, không ACK).</summary>
    private async Task VendorAsync(Guid? gatewayId, string[]? parts, string topic, byte[] body)
    {
        await using var scope = scopes.CreateAsyncScope();
        var svc = scope.ServiceProvider.GetRequiredService<GatewayService>();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var g = gatewayId is { } id
            ? await db.Gateways.SingleOrDefaultAsync(x => x.GatewayId == id && x.Status == "active", CancellationToken.None)
            : await svc.ByTopicAsync(parts![2], parts[4], CancellationToken.None);
        if (g is null || g.Model != AitoGSM.Domain.Gateway.VendorGateway.Model || (parts is not null && g.StationCode != parts[3]))
        {
            log.LogWarning("MQTT: chủ đề {Topic} không thuộc gateway GENERIC đã đăng ký – bỏ qua", topic);
            return;
        }
        var r = await svc.ProcessVendorAsync(g, body, "MQTT", CancellationToken.None);
        if (r.Kind == GatewayResultKind.Unavailable) throw new InvalidOperationException("Kho dữ liệu tạm không sẵn sàng");
        if (r.Status == "QUARANTINED") log.LogInformation("MQTT {Gateway}: bản tin vào khu cách ly – {Errors}", g.Code, string.Join("; ", r.Errors.Take(3)));
    }

    /// <summary>Đăng ký nhận topic tùy chỉnh (firmware cố định topic – QĐ 15/12/2026). Topic phải duy nhất; trùng giữa 2 gateway → bỏ cả hai, ghi log.</summary>
    private async Task RefreshCustomTopicsAsync(CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
            var want = (await ActiveGatewaysAsync(db, ct)).Where(x => x.Gateway.Model == AitoGSM.Domain.Gateway.VendorGateway.Model)
                .Select(x => (Topic: GatewayService.CustomTopicOf(x.Gateway), x.Gateway.GatewayId)).Where(x => !string.IsNullOrWhiteSpace(x.Topic))
                .GroupBy(x => x.Topic!).ToList();
            foreach (var dup in want.Where(x => x.Count() > 1)) log.LogWarning("MQTT: topic tùy chỉnh {Topic} trùng ở {Count} gateway – không nhận", dup.Key, dup.Count());
            var map = want.Where(x => x.Count() == 1).ToDictionary(x => x.Key, x => x.Single().GatewayId, StringComparer.Ordinal);
            foreach (var old in _customTopics.Keys.Where(k => !map.ContainsKey(k)).ToList())
            {
                _customTopics.TryRemove(old, out _);
                await _client!.UnsubscribeAsync(old, ct);
            }
            var add = map.Where(kv => !_customTopics.ContainsKey(kv.Key)).ToList();
            if (add.Count > 0)
            {
                var b = _factory.CreateSubscribeOptionsBuilder();
                foreach (var kv in add) b = b.WithTopicFilter(kv.Key, MqttQualityOfServiceLevel.AtLeastOnce);
                await _client!.SubscribeAsync(b.Build(), ct);
            }
            foreach (var kv in map) _customTopics[kv.Key] = kv.Value;
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "MQTT: không cập nhật được topic tùy chỉnh"); }
    }

    private async Task PublishAllConfigsAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var svc = scope.ServiceProvider.GetRequiredService<GatewayService>();
        // Chỉ gateway còn dùng của dự án còn dùng (27/11/2026: dự án "001" vào Thùng rác, gateway WECON của nó vẫn "active" → SingleAsync ném lỗi
        // → cầu nối ngắt/kết nối lại mỗi 15 giây, MỌI gateway mất đường MQTT). Lỗi một gateway chỉ ghi log, không kéo đổ cả cầu nối.
        foreach (var (g, code) in (await ActiveGatewaysAsync(db, ct)).Where(x => x.Gateway.Model != AitoGSM.Domain.Gateway.UsrM100.Model && x.Gateway.Model != AitoGSM.Domain.Gateway.VendorGateway.Model)) // M100 truyền trong suốt – không nhận cấu hình JSON
            try { await PublishConfigAsync(GatewayService.TopicBase(code, g), await svc.BuildConfigAsync(g, ct), ct); }
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "MQTT gateway: không gửi được cấu hình cho {Gateway}", g.Code); }
    }

    /// <summary>Gateway đang dùng kèm mã dự án – bỏ gateway đã xóa và gateway của dự án đã vào Thùng rác (bộ lọc DeletedAt của Project).</summary>
    public static async Task<List<(Persistence.Gateway Gateway, string ProjectCode)>> ActiveGatewaysAsync(AitoDbContext db, CancellationToken ct)
    {
        var rows = await (from g in db.Gateways.AsNoTracking()
                          join p in db.Projects.AsNoTracking() on g.ProjectId equals p.ProjectId
                          where g.Status == "active" && g.DeletedAt == null
                          select new { g, p.Code }).ToListAsync(ct);
        return rows.Select(x => (x.g, x.Code)).ToList();
    }

    public async Task PublishConfigAsync(string topicBase, JsonObject config, CancellationToken ct)
    {
        if (_client is not { IsConnected: true }) return; // gateway tự tải qua HTTPS khi khởi động / định kỳ
        await _client.PublishAsync(new MqttApplicationMessageBuilder().WithTopic($"{topicBase}/config").WithPayload(config.ToJsonString())
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce).WithRetainFlag(true).Build(), ct);
    }

    public Task<string?> ProvisionAsync(string username, string password, string topicBase, CancellationToken ct) =>
        ProvisionAsync(username, password, new JsonArray(
            new JsonObject { ["acltype"] = "publishClientSend", ["topic"] = $"{topicBase}/telemetry", ["allow"] = true },
            new JsonObject { ["acltype"] = "publishClientSend", ["topic"] = $"{topicBase}/heartbeat", ["allow"] = true },
            new JsonObject { ["acltype"] = "publishClientSend", ["topic"] = $"{topicBase}/status", ["allow"] = true },
            new JsonObject { ["acltype"] = "subscribeLiteral", ["topic"] = $"{topicBase}/config", ["allow"] = true },
            new JsonObject { ["acltype"] = "publishClientReceive", ["topic"] = $"{topicBase}/config", ["allow"] = true }), ct);

    public async Task<string?> ProvisionAsync(string username, string password, JsonArray acls, CancellationToken ct)
    {
        if (_client is not { IsConnected: true }) return "Máy chủ chưa kết nối được Mosquitto – tài khoản MQTT sẽ cần tạo lại (cấp lại mật khẩu).";
        var role = username;
        // tạo mới; đã có thì cập nhật (lỗi "already exists" của lệnh tạo không phải lỗi thật)
        await CommandAsync(new JsonObject { ["command"] = "createRole", ["rolename"] = role, ["acls"] = acls }, ct);
        var create = await CommandAsync(new JsonObject { ["command"] = "createClient", ["username"] = username, ["password"] = password,
            ["roles"] = new JsonArray(new JsonObject { ["rolename"] = role }) }, ct);
        if (create is { } c && c.TryGetProperty("error", out var err) && err.GetString() is { } msg)
        {
            if (!msg.Contains("already exists", StringComparison.OrdinalIgnoreCase)) return $"Mosquitto: {msg}";
            var set = await CommandAsync(new JsonObject { ["command"] = "setClientPassword", ["username"] = username, ["password"] = password }, ct);
            if (set is { } s && s.TryGetProperty("error", out var e2) && e2.GetString() is { } m2) return $"Mosquitto: {m2}";
        }
        return create is null ? "Mosquitto không phản hồi lệnh tạo tài khoản." : null;
    }

    private async Task<JsonElement?> CommandAsync(JsonObject command, CancellationToken ct)
    {
        var id = Guid.NewGuid().ToString("N");
        command["correlationData"] = id;
        var tcs = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = tcs;
        await _client!.PublishAsync(new MqttApplicationMessageBuilder().WithTopic(DynSec)
            .WithPayload(new JsonObject { ["commands"] = new JsonArray(command) }.ToJsonString()).WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce).Build(), ct);
        var done = await Task.WhenAny(tcs.Task, Task.Delay(TimeSpan.FromSeconds(5), ct));
        _pending.TryRemove(id, out _);
        return done == tcs.Task ? tcs.Task.Result : null;
    }
}
