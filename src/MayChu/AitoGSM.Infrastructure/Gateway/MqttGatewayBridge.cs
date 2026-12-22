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
            var retry = TimeSpan.FromSeconds(15);
            try
            {
                // QM-01: mỗi kết nối một «thế hệ» – bộ xử lý của kết nối cũ (còn chạy nốt hàng đợi nội bộ) không được kích hoạt ngắt kết nối mới.
                var generation = Interlocked.Increment(ref _generation);
                _gate.ClearRequest();
                _client = _factory.CreateMqttClient();
                _client.ApplicationMessageReceivedAsync += e => OnMessage(e, generation);
                // AR2: tiến trình thu nhận dùng Client ID CỐ ĐỊNH + phiên bền (clean session = false) → môi giới giữ bản tin QoS 1 trong lúc
                // «thu-nhan» khởi động lại; tiến trình API (chỉ lệnh) không đăng ký số liệu nên dùng phiên sạch.
                var clientId = _mode switch
                {
                    AcquisitionModes.Worker => cfg["Mqtt:ClientId"] ?? "aito-thu-nhan",
                    AcquisitionModes.Api => $"aito-api-lenh-{Environment.MachineName}",
                    _ => $"aito-api-{Environment.MachineName}",
                };
                if (ReceivesData)
                {
                    // RS-09: nạp bảng topic tùy chỉnh TRƯỚC khi kết nối – phiên bền: môi giới giao ngay các bản tin đang giữ sau CONNACK
                    if (await LoadCustomTopicsAsync(ct) is { } pre) ApplyCustomTopics(pre);
                    _customSubscribed.Clear(); // kết nối mới: đăng ký lại toàn bộ topic tùy chỉnh ở lượt làm mới đầu tiên
                }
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
                        // QM-07: «/up» nhận QoS 0 – không nằm trong cửa sổ max_inflight (20 bản tin QoS 1 chưa ACK) nên phản hồi ADL không phải
                        // chờ sau hàng đợi telemetry; byte thô chỉ có ích ngay lúc hỏi (mất kết nối giữa lượt thì lượt hỏi đằng nào cũng hết giờ chờ).
                        .WithTopicFilter("aitomonitoring/v1/+/+/+/+/up", MqttQualityOfServiceLevel.AtMostOnce)
                        .WithTopicFilter("aitomonitoring/v1/+/+/+/will", MqttQualityOfServiceLevel.AtLeastOnce)
                        // QĐ 15/12/2026 (G1): gateway GENERIC gửi bản tin của hãng (JSON / CSV / key=value) vào …/data
                        .WithTopicFilter("aitomonitoring/v1/+/+/+/data", MqttQualityOfServiceLevel.AtLeastOnce)
                        .WithTopicFilter($"{DynSec}/response", MqttQualityOfServiceLevel.AtLeastOnce).Build(), ct);
                    log.LogInformation("MQTT gateway: đã kết nối {Host}:{Port}", host, port);
                    await SubscribePresenceAsync(ct);
                    await PublishAllConfigsAsync(ct);
                    for (var tick = 0; _client.IsConnected && !ct.IsCancellationRequested; tick++)
                    {
                        if (tick % 12 == 0) await RefreshCustomTopicsAsync(ct); // topic tùy chỉnh của gateway GENERIC: mỗi phút (thêm/sửa trên website)
                        if (await _gate.WaitAsync(TimeSpan.FromSeconds(5), ct)) break; // QM-01: kho tạm lỗi → thức dậy ngay
                    }
                    if (_gate.ReconnectRequested)
                    {
                        // QM-01: MQTTnet KHÔNG nhận lại bản tin chưa ACK khi vẫn giữ kết nối; đủ 20 bản tin chưa ACK (max_inflight_messages) thì
                        // môi giới ngừng giao → luồng đứng, hàng đợi đầy thì Mosquitto bỏ bản tin. Ngắt chủ động (phiên bền, clean session = false):
                        // môi giới giữ bản tin chưa ACK + hàng đợi và giao lại (cờ DUP) khi nối lại; chống trùng theo messageId/batchId như cũ.
                        retry = _gate.TakeBackoff();
                        log.LogWarning("MQTT gateway (QM-01): kho dữ liệu tạm lỗi – ngắt để môi giới giao lại các bản tin chưa ACK, nối lại sau {Seconds} s", retry.TotalSeconds);
                        try { await _client.DisconnectAsync(new MqttClientDisconnectOptionsBuilder().Build(), CancellationToken.None); }
                        catch (Exception ex) { log.LogDebug(ex, "MQTT gateway: ngắt kết nối chủ động lỗi (bỏ qua)"); }
                    }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception ex) { log.LogWarning(ex, "MQTT gateway: mất kết nối, thử lại sau 15 s"); }
            try { await Task.Delay(retry, ct); } catch (OperationCanceledException) { return; }
        }
    }

    private async Task OnMessage(MqttApplicationMessageReceivedEventArgs e, int generation)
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
        // QM-07: từ đây mọi việc chạm CSDL đều đẩy sang làn của gateway (KeyedSerialDispatcher) – bộ xử lý MQTTnet (một luồng, tuần tự)
        // trả về ngay, bản tin QoS 1 chỉ được ACK sau khi làn xử lý xong (AutoAcknowledge = false → AcknowledgeAsync).
        if (topic == MosquittoLog.NoticeTopic)
        {
            var text = Encoding.UTF8.GetString(body);
            _lanes.Enqueue("$presence", () => PresenceAsync(text)); // QoS 0, giữ thứ tự sự kiện kết nối / ngắt
            return;
        }
        if (_customTopics.TryGetValue(topic, out var customGatewayId))
        {
            Dispatch(e, generation, $"gw:{customGatewayId:N}", topic, body, () => VendorAsync(customGatewayId, null, topic, body));
            return;
        }
        if (!MqttTopicRouting.IsStandard(topic))
        {
            // RS-09: topic lạ – bảng topic tùy chỉnh chưa nạp (vừa khởi động / CSDL lỗi) → KHÔNG ACK, nối lại để môi giới giao lại; đã nạp → bỏ như trước
            if (MqttTopicRouting.Unrecognized(_customLoaded) == MqttDelivery.Redeliver)
            {
                e.AutoAcknowledge = false;
                if (generation == Volatile.Read(ref _generation)) _gate.RequestReconnect();
                log.LogWarning("MQTT (RS-09): bản tin trên {Topic} khi bảng topic tùy chỉnh chưa nạp – không ACK, môi giới sẽ giao lại", topic);
            }
            return;
        }
        var parts = topic.Split('/');
        if (parts.Length == 7 && parts[6] == "up")
        {
            // phản hồi ADL cho bộ hỏi USR-M100: chỉ ghép byte vào bộ đệm trong bộ nhớ – xử lý ngay, không chờ làn nào
            if (_raw is { } h)
                try { await h(topic, body); } catch (Exception ex) { log.LogWarning(ex, "MQTT: lỗi xử lý byte thô {Topic}", topic); }
            return;
        }
        if (parts.Length != 6) return;
        var lane = string.Join('/', parts, 0, 5); // aitomonitoring/v1/{dự án}/{trạm}/{gateway}
        if (parts[5] == "will")
        {
            // «will» ghi CSDL (sự kiện mất kết nối) → vào làn gateway; lỗi chỉ ghi nhật ký rồi ACK như trước
            Dispatch(e, generation, lane, topic, body, async () =>
            {
                if (_raw is { } h)
                    try { await h(topic, body); } catch (Exception ex) { log.LogWarning(ex, "MQTT: lỗi xử lý byte thô {Topic}", topic); }
                return MqttDelivery.Ack;
            });
            return;
        }
        if (parts[5] == "data") { Dispatch(e, generation, lane, topic, body, () => VendorAsync(null, parts, topic, body)); return; }
        Dispatch(e, generation, lane, topic, body, () => GatewayAsync(parts, topic, body));
    }

    // ======================================================================= QM-07 – làn theo gateway
    private readonly KeyedSerialDispatcher _lanes = new(Math.Clamp(cfg.GetValue("Mqtt:MaxParallel", 8), 1, 64), log);

    /// <summary>Đưa bản tin QoS 1 vào làn của gateway: thứ tự trong cùng gateway giữ nguyên, gateway khác chạy song song; ACK sau khi xử lý.</summary>
    private void Dispatch(MqttApplicationMessageReceivedEventArgs e, int generation, string lane, string topic, byte[] body, Func<Task<MqttDelivery>> handle)
    {
        e.AutoAcknowledge = false;
        _lanes.Enqueue(lane, () => DeliverAsync(e, generation, topic, body, handle));
    }

    /// <summary>telemetry / heartbeat / status của gateway JSON (WECON/M300 …) – trả cách trả lời môi giới (QM-01).</summary>
    private async Task<MqttDelivery> GatewayAsync(string[] parts, string topic, byte[] body)
    {
        await using var scope = scopes.CreateAsyncScope();
        var svc = scope.ServiceProvider.GetRequiredService<GatewayService>();
        var g = await svc.ByTopicAsync(parts[2], parts[4], CancellationToken.None);
        if (g is null || g.StationCode != parts[3]) { log.LogWarning("MQTT: chủ đề {Topic} không thuộc gateway đã đăng ký – bỏ qua (ghi nhật ký)", topic); return MqttDelivery.Ack; }
        using var doc = JsonDocument.Parse(body); // không phải JSON → JsonException → khu cách ly (QM-01)
        if (parts[5] == "telemetry")
            return MqttDeliveryPolicy.ForResult((await svc.ProcessTelemetryAsync(g, doc.RootElement, "MQTT", CancellationToken.None)).Kind);
        await svc.ProcessHeartbeatAsync(g, doc.RootElement, "MQTT", CancellationToken.None);
        return MqttDelivery.Ack;
    }

    // ======================================================================= QM-01 – ACK / cách ly / giao lại
    private readonly MqttRedeliveryGate _gate = new();
    private int _generation;

    /// <summary>
    /// QM-01 (quy tắc C1): chỉ PUBACK khi bản tin đã ghi bền (hoặc hỏng vĩnh viễn và đã vào khu cách ly). Kho tạm lỗi → không ACK + yêu cầu vòng
    /// kết nối ngắt rồi nối lại có giãn cách (5 s → 120 s) để môi giới giao lại; lỗi lạ lặp lại ≥ 3 lần trên cùng bản tin → cách ly rồi ACK.
    /// </summary>
    private async Task DeliverAsync(MqttApplicationMessageReceivedEventArgs e, int generation, string topic, byte[] body, Func<Task<MqttDelivery>> handle)
    {
        // QM-07: bản tin của kết nối cũ, hoặc đang chờ ngắt để giao lại → bỏ qua, KHÔNG ACK (môi giới sẽ giao lại sau khi nối lại; xử lý tiếp
        // chỉ làm đảo thứ tự so với bản tin đã lỗi trước nó)
        if (generation != Volatile.Read(ref _generation) || _gate.ReconnectRequested) return;
        MqttDelivery d;
        string reason = "Kho dữ liệu tạm không sẵn sàng";
        try { d = await handle(); }
        catch (Exception ex)
        {
            var known = MqttDeliveryPolicy.IsTransient(ex) || MqttDeliveryPolicy.IsMalformed(ex);
            d = MqttDeliveryPolicy.ForError(ex, known ? 1 : _gate.CountFailure(topic, body));
            reason = $"{ex.GetType().Name}: {ex.Message}";
            if (d == MqttDelivery.Redeliver) log.LogWarning(ex, "MQTT (QM-01): lỗi xử lý {Topic} – không ACK, môi giới sẽ giao lại", topic);
        }
        switch (d)
        {
            case MqttDelivery.Ack:
                _gate.Succeeded();
                _gate.Forget(topic, body);
                await AckAsync(e, topic);
                break;
            case MqttDelivery.Quarantine:
                await QuarantineAsync(topic, body, reason);
                _gate.Forget(topic, body);
                await AckAsync(e, topic);
                break;
            default:
                e.AutoAcknowledge = false; // không PUBACK – môi giới giữ bản tin (phiên bền)
                if (generation == Volatile.Read(ref _generation)) _gate.RequestReconnect();
                break;
        }
    }

    /// <summary>PUBACK hoãn (QM-07). Kết nối đã đổi/mất → không gửi được: môi giới giao lại, chống trùng theo messageId/batchId lo phần còn lại.</summary>
    private async Task AckAsync(MqttApplicationMessageReceivedEventArgs e, string topic)
    {
        try { await e.AcknowledgeAsync(CancellationToken.None); }
        catch (Exception ex) { log.LogDebug(ex, "MQTT: không gửi được PUBACK cho {Topic} (kết nối đã đổi) – môi giới sẽ giao lại", topic); }
    }

    private async Task QuarantineAsync(string topic, byte[] body, string reason)
    {
        var now = DateTimeOffset.UtcNow;
        var line = MqttQuarantine.Line(topic, body, reason, now);
        if (await MqttQuarantine.AppendAsync(cfg["Mqtt:QuarantineDir"], line, now))
            log.LogWarning("MQTT (QM-01): bản tin hỏng trên {Topic} ({Size} byte) – đã vào khu cách ly {Dir}, ACK: {Reason}", topic, body.Length, cfg["Mqtt:QuarantineDir"], reason);
        else // chưa cấu hình thư mục cách ly / ghi lỗi → nhật ký là bản lưu duy nhất: ghi đủ bản gốc (base64)
            log.LogWarning("MQTT (QM-01): bản tin hỏng trên {Topic} – cách ly vào nhật ký, ACK: {QuarantineLine}", topic, line);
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

    /// <summary>Bản tin hãng: qua "{topicBase}/data" (parts) hoặc topic tùy chỉnh (gatewayId). Kho tạm lỗi → Redeliver (QoS 1, không ACK – QM-01).</summary>
    private async Task<MqttDelivery> VendorAsync(Guid? gatewayId, string[]? parts, string topic, byte[] body)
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
            return MqttDelivery.Ack;
        }
        var r = await svc.ProcessVendorAsync(g, body, "MQTT", CancellationToken.None);
        if (r.Status == "QUARANTINED") log.LogInformation("MQTT {Gateway}: bản tin vào khu cách ly – {Errors}", g.Code, string.Join("; ", r.Errors.Take(3)));
        return MqttDeliveryPolicy.ForResult(r.Kind);
    }

    /// <summary>RS-09: các topic đã đăng ký trên kết nối hiện tại (chỉ dùng trong vòng kết nối – một luồng).</summary>
    private readonly HashSet<string> _customSubscribed = new(StringComparer.Ordinal);
    private volatile bool _customLoaded;

    /// <summary>Bảng topic tùy chỉnh từ CSDL (QĐ 15/12/2026: firmware cố định topic). Topic trùng giữa 2 gateway → bỏ cả hai, ghi log. Lỗi → null (giữ bảng cũ).</summary>
    private async Task<Dictionary<string, Guid>?> LoadCustomTopicsAsync(CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
            var want = (await ActiveGatewaysAsync(db, ct)).Where(x => x.Gateway.Model == AitoGSM.Domain.Gateway.VendorGateway.Model)
                .Select(x => (Topic: GatewayService.CustomTopicOf(x.Gateway), x.Gateway.GatewayId)).Where(x => !string.IsNullOrWhiteSpace(x.Topic))
                .GroupBy(x => x.Topic!).ToList();
            foreach (var dup in want.Where(x => x.Count() > 1)) log.LogWarning("MQTT: topic tùy chỉnh {Topic} trùng ở {Count} gateway – không nhận", dup.Key, dup.Count());
            return want.Where(x => x.Count() == 1).ToDictionary(x => x.Key, x => x.Single().GatewayId, StringComparer.Ordinal);
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "MQTT: không nạp được bảng topic tùy chỉnh"); return null; }
    }

    /// <summary>Áp bảng topic → gateway (bỏ topic đã gỡ, thêm/đổi topic mới); từ đây topic lạ mới được ACK để bỏ.</summary>
    private void ApplyCustomTopics(Dictionary<string, Guid> map)
    {
        foreach (var old in _customTopics.Keys.Where(k => !map.ContainsKey(k)).ToList()) _customTopics.TryRemove(old, out _);
        foreach (var kv in map) _customTopics[kv.Key] = kv.Value;
        _customLoaded = true;
    }

    /// <summary>Làm mới bảng + đăng ký/hủy đăng ký topic tùy chỉnh trên kết nối hiện tại (thêm/sửa trên website).</summary>
    private async Task RefreshCustomTopicsAsync(CancellationToken ct)
    {
        if (await LoadCustomTopicsAsync(ct) is not { } map) return;
        ApplyCustomTopics(map); // áp TRƯỚC khi đăng ký: bản tin tới ngay sau SUBSCRIBE đã nhận diện được
        try
        {
            foreach (var old in _customSubscribed.Where(k => !map.ContainsKey(k)).ToList())
            {
                await _client!.UnsubscribeAsync(old, ct);
                _customSubscribed.Remove(old);
            }
            var add = map.Keys.Where(k => !_customSubscribed.Contains(k)).ToList();
            if (add.Count > 0)
            {
                var b = _factory.CreateSubscribeOptionsBuilder();
                foreach (var t in add) b = b.WithTopicFilter(t, MqttQualityOfServiceLevel.AtLeastOnce);
                await _client!.SubscribeAsync(b.Build(), ct);
                foreach (var t in add) _customSubscribed.Add(t);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "MQTT: không cập nhật được đăng ký topic tùy chỉnh"); }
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
