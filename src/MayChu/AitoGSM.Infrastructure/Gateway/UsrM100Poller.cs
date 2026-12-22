using AitoGSM.Contracts.Devices;
using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AitoGSM.Domain.Gateway;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AitoGSM.Infrastructure.Gateway;

/// <summary>
/// Phiên trao đổi byte thô qua USR-M100 (truyền trong suốt): mỗi cổng (chủ đề up) một hàng đợi – hỏi TUẦN TỰ trên một đường RS-485.
/// Byte về khi không có lệnh đang chờ = "không yêu cầu" (đếm, không đưa vào số liệu).
/// </summary>
public sealed class M100Session(Func<string, byte[], CancellationToken, Task> send)
{
    private sealed class PortState
    {
        public readonly UsrM100.LineAssembler Buf = new();
        public readonly SemaphoreSlim Lock = new(1, 1);
        public readonly object Sync = new();
        public long LastTicks;
        public bool Active;
        public long Unsolicited;
    }

    private readonly ConcurrentDictionary<string, PortState> _ports = new();
    private PortState Port(string upTopic) => _ports.GetOrAdd(upTopic, _ => new PortState());

    public void Receive(string upTopic, byte[] data)
    {
        var p = Port(upTopic);
        lock (p.Sync)
        {
            if (!p.Active) { p.Unsolicited += data.Length; return; }
            p.Buf.Add(data);
            p.LastTicks = Environment.TickCount64;
        }
    }

    public long Unsolicited(string upTopic) { var p = Port(upTopic); lock (p.Sync) return p.Unsolicited; }

    /// <summary>
    /// Gửi lệnh rồi gom phản hồi: dừng khi đã có dữ liệu và im lặng ≥ <paramref name="gapMs"/>, khi có NAK, hoặc hết <paramref name="timeoutMs"/>.
    /// </summary>
    public async Task<(IReadOnlyList<string> Lines, int Ms, int Bytes)> ExchangeAsync(string upTopic, string downTopic, string command, int timeoutMs, int gapMs,
        CancellationToken ct)
    {
        var p = Port(upTopic);
        await p.Lock.WaitAsync(ct);
        try
        {
            lock (p.Sync) { p.Buf.Clear(); p.Active = true; p.LastTicks = 0; }
            var start = Environment.TickCount64;
            await send(downTopic, Encoding.ASCII.GetBytes(command), ct);
            while (true)
            {
                await Task.Delay(50, ct);
                var now = Environment.TickCount64;
                lock (p.Sync)
                    if ((p.Buf.Bytes > 0 && now - p.LastTicks >= gapMs) || p.Buf.HasNak || now - start >= timeoutMs)
                        return (p.Buf.Lines(), (int)(now - start), p.Buf.Bytes);
            }
        }
        finally
        {
            lock (p.Sync) p.Active = false;
            p.Lock.Release();
        }
    }
}

/// <summary>
/// Bộ hỏi USR-M100 phía MÁY CHỦ (QĐ chủ dự án 26/11/2026 – không có quyền Lua trên WECON): đến đúng mốc chu kỳ (giờ dự án) hỏi các cổng SONG SONG,
/// trên mỗi cổng hỏi lần lượt từng ADL-200A bằng MEA (hỏi lại 1 lần khi không trả lời / NAK nếu còn thời gian); dựng bản tin đúng schema gateway và đưa vào
/// GatewayService – cùng chống trùng (messageId theo mốc), ánh xạ kênh, lõi tính, cảnh báo. Mỗi ngày đọc giờ logger (GDD/GTT) và chỉnh khi lệch &gt; 2 s
/// (SDD/STT + SVE – QĐ 25/11 mở lệnh chỉnh giờ có kiểm soát; ghi sự kiện cũ/mới/phản hồi). Không lấy bù LSD ở đợt này.
/// </summary>
public sealed class UsrM100Poller : BackgroundService, IM100Control
{
    private readonly IServiceScopeFactory _scopes;
    private readonly IGatewayMqtt _mqtt;
    private readonly TimeProvider _clock;
    private readonly ILogger<UsrM100Poller> _log;
    private readonly M100Session _session;
    private readonly ConcurrentDictionary<string, DateTimeOffset> _lastData = new(), _will = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> _clockOk = new(), _clockTried = new();
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> _ingestLock = new();
    /// <summary>Gateway đang được hỏi (chu kỳ định kỳ hoặc «Đo ngay») – không chồng hai lượt trên cùng đường RS-485.</summary>
    private readonly ConcurrentDictionary<Guid, byte> _busy = new();

    /// <summary>«Đo ngay» từ trang Kết nối (15/12/2026 – thử thiết bị thật không phải chờ mốc chu kỳ). false = gateway đang được hỏi.</summary>
    public bool TryMeasureNow(Guid gatewayId)
    {
        if (_busy.ContainsKey(gatewayId)) return false;
        var mark = DateTime.SpecifyKind(new DateTime(_clock.GetUtcNow().UtcDateTime.Ticks / TimeSpan.TicksPerSecond * TimeSpan.TicksPerSecond), DateTimeKind.Utc);
        _ = Task.Run(async () =>
        {
            try { await RunCycleAsync(gatewayId, mark, CancellationToken.None, manual: true); } // RS-10: chuỗi số thứ tự riêng
            catch (Exception ex) { _log.LogError(ex, "USR-M100 {Gateway}: lỗi đo ngay", gatewayId); }
        });
        return true;
    }

    public UsrM100Poller(IServiceScopeFactory scopes, IGatewayMqtt mqtt, TimeProvider clock, ILogger<UsrM100Poller> log)
    {
        (_scopes, _mqtt, _clock, _log) = (scopes, mqtt, clock, log);
        _session = new M100Session((topic, data, ct) => _mqtt.PublishRawAsync(topic, data, ct));
        _mqtt.OnRaw(OnRawAsync);
        // AR2: lệnh «Đo ngay» / «Dò ADL» từ tiến trình API (chế độ tách) – gateway đang bận thì chỉ ghi nhật ký
        _mqtt.OnCommand((cmd, id) =>
        {
            var ok = cmd == M100Command.Measure ? TryMeasureNow(id) : TryDiscover(id);
            if (!ok) _log.LogInformation("USR-M100 {Gateway}: đang hỏi – bỏ qua lệnh {Cmd} từ API", id, cmd);
        });
    }

    public bool Available => true;
    /// <summary>AR2: khi dừng tiến trình, chờ chu kỳ đang hỏi chạy xong tối đa ngần này rồi mới hủy (lượt đo không bị cắt giữa chừng).</summary>
    public static readonly TimeSpan ShutdownGrace = TimeSpan.FromSeconds(90);
    private readonly CancellationTokenSource _hardStop = new();
    private readonly HashSet<Guid> _missedChecked = [];

    /// <summary>Đồng bộ giờ tối đa 1 lần/ngày mỗi logger; đọc giờ hỏng → thử lại sau 1 giờ.</summary>
    public static readonly TimeSpan ClockEvery = TimeSpan.FromHours(24), ClockRetry = TimeSpan.FromHours(1);
    private const int ClockTimeoutMs = 10_000, ClockGapMs = 1_000;

    private static string BaseOf(string topic) => string.Join('/', topic.Split('/').Take(5));

    private async Task OnRawAsync(string topic, byte[] body)
    {
        var now = _clock.GetUtcNow();
        if (topic.EndsWith("/will", StringComparison.Ordinal))
        {
            var parts = topic.Split('/');
            _will[BaseOf(topic)] = now;
            await using var scope = _scopes.CreateAsyncScope();
            var svc = scope.ServiceProvider.GetRequiredService<GatewayService>();
            var g = await svc.ByTopicAsync(parts[2], parts[4], CancellationToken.None);
            if (g is null || g.Model != UsrM100.Model) return;
            await svc.NoteAsync(g, "GATEWAY_OFFLINE", null, new { note = "USR-M100 mất kết nối MQTT (will)", payload = Encoding.ASCII.GetString(body.AsSpan(0, Math.Min(body.Length, 100))) },
                new JsonObject { [$"{GatewayService.HealthPrefix}will"] = new JsonObject { ["at"] = now.ToString("O"), ["state"] = "OFFLINE" } }, CancellationToken.None);
            return;
        }
        _lastData[BaseOf(topic)] = now;
        _session.Receive(topic, body);
    }

    private bool Offline(string topicBase) => _will.TryGetValue(topicBase, out var w) && (!_lastData.TryGetValue(topicBase, out var d) || w > d);

    // ======================================================================= lịch đo đúng mốc
    private sealed record Plan(Guid GatewayId, int PollSeconds, TimeZoneInfo Zone);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var next = new Dictionary<Guid, (DateTime Mark, int Poll)>();
        var running = new Dictionary<Guid, Task>();
        List<Plan> plans = [];
        var refreshAt = DateTimeOffset.MinValue;
        var cycleCt = _hardStop.Token; // AR2: chu kỳ đang chạy dùng token riêng – dừng tiến trình không cắt ngang lượt hỏi
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var now = _clock.GetUtcNow();
                if (now >= refreshAt) { plans = await PlansAsync(ct); refreshAt = now.AddSeconds(30); }
                foreach (var p in plans)
                {
                    if (!next.TryGetValue(p.GatewayId, out var n) || n.Poll != p.PollSeconds)
                    {
                        var first = UsrM100.NextMark(now.UtcDateTime, p.PollSeconds, p.Zone);
                        next[p.GatewayId] = (first, p.PollSeconds);
                        if (_missedChecked.Add(p.GatewayId)) await MissedAsync(p.GatewayId, first, p.PollSeconds, ct);
                        continue;
                    }
                    if (now.UtcDateTime < n.Mark) continue;
                    next[p.GatewayId] = (UsrM100.NextMark(now.UtcDateTime, p.PollSeconds, p.Zone), p.PollSeconds);
                    if (running.TryGetValue(p.GatewayId, out var t) && !t.IsCompleted)
                    {
                        _log.LogWarning("USR-M100 {Gateway}: chu kỳ trước chưa xong – bỏ mốc {Mark:O}", p.GatewayId, n.Mark);
                        await NoteByIdAsync(p.GatewayId, "CYCLE_OVERRUN", new { mark = n.Mark, note = "Chu kỳ trước chưa hỏi xong – bỏ qua mốc này (tăng chu kỳ hoặc giảm thời gian chờ)" }, ct);
                        continue;
                    }
                    var mark = n.Mark;
                    running[p.GatewayId] = Task.Run(async () =>
                    {
                        try
                        {
                            await using (var scope = _scopes.CreateAsyncScope())
                                await scope.ServiceProvider.GetRequiredService<GatewayService>().SetCycleMarkAsync(p.GatewayId, mark, cycleCt);
                            await RunCycleAsync(p.GatewayId, mark, cycleCt);
                        }
                        catch (OperationCanceledException) when (cycleCt.IsCancellationRequested) { }
                        catch (Exception ex) { _log.LogError(ex, "USR-M100 {Gateway}: lỗi chu kỳ {Mark:O}", p.GatewayId, mark); }
                    }, CancellationToken.None);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex) { _log.LogWarning(ex, "USR-M100: lỗi lập lịch – thử lại"); refreshAt = DateTimeOffset.MinValue; }
            try { await Task.Delay(500, ct); } catch (OperationCanceledException) { break; }
        }
        // AR2: tắt máy êm – chờ các chu kỳ đang hỏi xong (tối đa ShutdownGrace) rồi mới hủy
        var pending = running.Values.Where(x => !x.IsCompleted).ToArray();
        if (pending.Length > 0)
        {
            _log.LogInformation("USR-M100: đang dừng – chờ {Count} chu kỳ đang hỏi chạy xong (tối đa {Seconds} s)", pending.Length, ShutdownGrace.TotalSeconds);
            try { await Task.WhenAll(pending).WaitAsync(ShutdownGrace); }
            catch (TimeoutException) { _log.LogWarning("USR-M100: quá {Seconds} s chưa xong – hủy chu kỳ đang chạy", ShutdownGrace.TotalSeconds); }
        }
        _hardStop.Cancel();
    }

    /// <summary>AR2: lần đầu thấy gateway sau khi tiến trình khởi động – so mốc đã hỏi gần nhất với mốc sắp hỏi, ghi MISSED_POLL nếu có mốc bị bỏ lỡ.</summary>
    private async Task MissedAsync(Guid gatewayId, DateTime firstMark, int poll, CancellationToken ct)
    {
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            var last = await scope.ServiceProvider.GetRequiredService<GatewayService>().LastCycleMarkAsync(gatewayId, ct);
            if (last is not { } l) return;
            var m = UsrM100.MissedMarks(l, firstMark, poll);
            if (m.Count == 0) return;
            _log.LogWarning("USR-M100 {Gateway}: bỏ lỡ {Count} mốc ({From:O} → {To:O}) do tiến trình thu nhận dừng", gatewayId, m.Count, m.From, m.To);
            await NoteByIdAsync(gatewayId, "MISSED_POLL", new { count = m.Count, from = m.From, to = m.To, lastMark = l,
                note = "Tiến trình thu nhận dừng / khởi động lại – không phải lỗi thiết bị" }, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { _log.LogWarning(ex, "USR-M100 {Gateway}: không tính được mốc bỏ lỡ", gatewayId); }
    }

    private async Task<List<Plan>> PlansAsync(CancellationToken ct)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var rows = await (from g in db.Gateways.AsNoTracking() join pr in db.Projects.AsNoTracking() on g.ProjectId equals pr.ProjectId
                          where g.Model == UsrM100.Model && g.Status == "active" && g.DeletedAt == null
                          select new { g.GatewayId, g.Config, pr.Timezone }).ToListAsync(ct);
        return [.. rows.Select(r => new Plan(r.GatewayId, Math.Max(AceAdl200a.MinPollSeconds, GatewayService.Int(r.Config.RootElement, "pollSeconds") ?? AceAdl200a.MinPollSeconds),
            TimeZoneInfo.TryFindSystemTimeZoneById(r.Timezone, out var z) ? z : TimeZoneInfo.Utc))];
    }

    private async Task NoteByIdAsync(Guid gatewayId, string code, object detail, CancellationToken ct)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var g = await db.Gateways.SingleOrDefaultAsync(x => x.GatewayId == gatewayId, ct);
        if (g is not null) await scope.ServiceProvider.GetRequiredService<GatewayService>().NoteAsync(g, code, null, detail, null, ct);
    }

    // ======================================================================= một chu kỳ
    private sealed record Target(string Serial, string Port, int Logger);

    // ======================================================================= tự dò ADL-200A (QĐ 15/12/2026 điểm 6)
    public const int DiscoverTimeoutMs = 2500, DiscoverGapMs = 300;

    /// <summary>«Dò ADL-200A» từ trang Kết nối: hỏi giờ (GTT – chỉ đọc, logger không đo, không ghi gì) tới ID 1–7 trên COM1 và COM2. false = đang bận.</summary>
    public bool TryDiscover(Guid gatewayId)
    {
        if (!_busy.TryAdd(gatewayId, 0)) return false;
        _ = Task.Run(async () =>
        {
            try { await DiscoverAsync(gatewayId, CancellationToken.None); }
            catch (Exception ex) { _log.LogError(ex, "USR-M100 {Gateway}: lỗi dò ADL-200A", gatewayId); }
            finally { _busy.TryRemove(gatewayId, out _); }
        });
        return true;
    }

    /// <summary>Dò (public để kiểm thử – bên gọi tự giữ khóa «đang hỏi»). Kết quả ghi vào tình trạng gateway (khóa m100.discovery) + sự kiện ACE_DISCOVERY.</summary>
    public async Task<JsonObject> DiscoverAsync(Guid gatewayId, CancellationToken ct)
    {
        string topicBase; Persistence.Gateway g; List<Target> declared;
        await using (var scope = _scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
            var svc = scope.ServiceProvider.GetRequiredService<GatewayService>();
            g = await db.Gateways.AsNoTracking().SingleAsync(x => x.GatewayId == gatewayId, ct);
            var project = await db.Projects.AsNoTracking().SingleAsync(x => x.ProjectId == g.ProjectId, ct);
            topicBase = GatewayService.TopicBase(project.Code, g);
            declared = [.. (await svc.LoggersAsync(g, ct)).Where(l => l.ProfileCode == AceAdl200a.ProfileCode)
                .Select(l => new Target(l.SerialNumber, GatewayService.Str(l.ConnectionConfig!.RootElement, "port") ?? "COM1", GatewayService.Int(l.ConnectionConfig!.RootElement, "slaveId") ?? 1))];
        }
        var result = new JsonObject { ["at"] = _clock.GetUtcNow().ToString("O") };
        if (!_mqtt.Connected) { result["error"] = "Máy chủ chưa nối môi giới MQTT"; await SaveDiscoveryAsync(g, result, ct); return result; }
        var found = new System.Collections.Concurrent.ConcurrentBag<(string Port, int Id, string? Time)>();
        await Task.WhenAll(UsrM100.Ports.Select(async port =>
        {
            for (var id = 1; id <= AceAdl200a.MaxLogger; id++)
            {
                var r = await _session.ExchangeAsync(UsrM100.UpTopic(topicBase, port), UsrM100.DownTopic(topicBase, port), AceAdl200a.Command(id, "GTT"), DiscoverTimeoutMs, DiscoverGapMs, ct);
                var tag = $",{id:00},GTT:";
                var line = r.Lines.FirstOrDefault(l => l.Contains(tag, StringComparison.Ordinal));
                if (line is not null) found.Add((port, id, line[(line.IndexOf("GTT:", StringComparison.Ordinal) + 4)..].TrimEnd(';', '\r', '\n', ' ')));
            }
        }));
        var arr = new JsonArray();
        foreach (var f in found.OrderBy(x => x.Port, StringComparer.Ordinal).ThenBy(x => x.Id))
        {
            var dec = declared.FirstOrDefault(d => d.Port == f.Port && d.Logger == f.Id);
            arr.Add(new JsonObject { ["port"] = f.Port, ["id"] = f.Id, ["deviceTime"] = f.Time, ["declared"] = dec is not null, ["serial"] = dec?.Serial });
        }
        result["found"] = arr;
        result["missing"] = new JsonArray([.. declared.Where(d => !found.Any(f => f.Port == d.Port && f.Id == d.Logger))
            .Select(d => (JsonNode)new JsonObject { ["port"] = d.Port, ["id"] = d.Logger, ["serial"] = d.Serial })]);
        await SaveDiscoveryAsync(g, result, ct);
        return result;
    }

    private async Task SaveDiscoveryAsync(Persistence.Gateway g, JsonObject result, CancellationToken ct)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var gw = await db.Gateways.SingleAsync(x => x.GatewayId == g.GatewayId, ct);
        await scope.ServiceProvider.GetRequiredService<GatewayService>().NoteAsync(gw, "ACE_DISCOVERY", null, result.ToJsonString(),
            new JsonObject { ["m100.discovery"] = JsonNode.Parse(result.ToJsonString()) }, ct);
    }

    /// <summary>Hỏi mọi ADL-200A của gateway cho MỘT mốc (public để kiểm thử).</summary>
    public async Task RunCycleAsync(Guid gatewayId, DateTime markUtc, CancellationToken ct, bool manual = false)
    {
        if (!_busy.TryAdd(gatewayId, 0)) { _log.LogWarning("USR-M100 {Gateway}: đang hỏi – bỏ lượt {Mark:O}", gatewayId, markUtc); return; }
        try { await CycleAsync(gatewayId, markUtc, ct, manual); }
        finally { _busy.TryRemove(gatewayId, out _); }
    }

    private async Task CycleAsync(Guid gatewayId, DateTime markUtc, CancellationToken ct, bool manual)
    {
        string projectCode, topicBase; Persistence.Gateway g; TimeZoneInfo zone; List<Target> targets;
        await using (var scope = _scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
            var svc = scope.ServiceProvider.GetRequiredService<GatewayService>();
            g = await db.Gateways.AsNoTracking().SingleAsync(x => x.GatewayId == gatewayId, ct);
            var project = await db.Projects.AsNoTracking().SingleAsync(x => x.ProjectId == g.ProjectId, ct);
            projectCode = project.Code;
            zone = TimeZoneInfo.TryFindSystemTimeZoneById(project.Timezone, out var z) ? z : TimeZoneInfo.Utc;
            topicBase = GatewayService.TopicBase(project.Code, g);
            targets = [.. (await svc.LoggersAsync(g, ct)).Where(l => l.ProfileCode == AceAdl200a.ProfileCode)
                .Select(l => new Target(l.SerialNumber, GatewayService.Str(l.ConnectionConfig!.RootElement, "port") ?? "COM1", GatewayService.Int(l.ConnectionConfig!.RootElement, "slaveId") ?? 1))
                .Where(t => UsrM100.Ports.Contains(t.Port))];
        }
        if (targets.Count == 0) return;
        if (!_mqtt.Connected)
        {
            await NoteByIdAsync(gatewayId, "SERVER_MQTT_DOWN", new { mark = markUtc, note = "Máy chủ chưa nối môi giới MQTT – không hỏi được USR-M100" }, ct);
            return;
        }
        var c = g.Config.RootElement;
        var poll = Math.Max(AceAdl200a.MinPollSeconds, GatewayService.Int(c, "pollSeconds") ?? AceAdl200a.MinPollSeconds);
        var timeout = GatewayService.Int(c, "aceMeasureTimeoutMs") ?? GatewayService.AceMeasureTimeoutDefault;
        var gap = GatewayService.Int(c, "aceGapMs") ?? GatewayService.AceGapDefault;
        var startUtc = _clock.GetUtcNow().UtcDateTime;
        var deadline = (markUtc > startUtc ? markUtc : startUtc).AddSeconds(poll - 10); // bắt đầu muộn (khởi động lại…) vẫn đủ thời gian hỏi lại
        await Task.WhenAll(targets.GroupBy(t => t.Port).Select(grp => PortAsync(g, projectCode, topicBase, zone, grp.Key, [.. grp.OrderBy(t => t.Logger)],
            markUtc, poll, timeout, gap, deadline, ct, manual)));
    }

    private async Task PortAsync(Persistence.Gateway g, string projectCode, string topicBase, TimeZoneInfo zone, string port, List<Target> list, DateTime markUtc, int poll,
        int timeout, int gap, DateTime deadline, CancellationToken ct, bool manual)
    {
        var up = UsrM100.UpTopic(topicBase, port); var down = UsrM100.DownTopic(topicBase, port);
        var silentPort = false;
        // N1 (R04, 16/12/2026): gateway CHƯA TỪNG gửi gì về, hoặc đã báo will "offline" → chỉ thăm dò MỘT lần, không thử lại; im lặng thì là
        // "Chờ gateway" (WAITING_GATEWAY / GATEWAY_OFFLINE), KHÔNG quy thành lỗi datalogger (TIMEOUT) và không sinh ACE_DEVICE_ERROR.
        // N2 (19/12/2026): môi giới báo M100 đang kết nối (mới hơn will) → gateway đã chứng minh trực tuyến; cổng im lặng là lỗi datalogger (TIMEOUT).
        var brokerOnline = GatewayPresence.Online(g.MqttConnectedAt, g.MqttDisconnectedAt)
                           && (!_will.TryGetValue(topicBase, out var willAt) || g.MqttConnectedAt > willAt);
        var gatewayUnproven = !brokerOnline && (Offline(topicBase) || (g.LastSeenAt is null && !_lastData.ContainsKey(topicBase)));
        foreach (var t in list)
        {
            IReadOnlyList<string> lines = []; var ms = 0; string? error = null;
            if (silentPort && gatewayUnproven) error = g.LastSeenAt is null ? "WAITING_GATEWAY" : "GATEWAY_OFFLINE";
            else
            {
                var clocked = false;
                if (!gatewayUnproven) { await ClockAsync(g, zone, up, down, t, ct); clocked = true; }
                var bytes = 0;
                for (var attempt = 0; attempt <= UsrM100.Retries; attempt++)
                {
                    if (attempt > 0 && gatewayUnproven) break; // N1: gateway chưa chứng minh đang nối và im lặng → không hỏi lại
                    if (attempt > 0 && _clock.GetUtcNow().UtcDateTime.AddMilliseconds(timeout) > deadline) break;
                    var ex = await _session.ExchangeAsync(up, down, AceAdl200a.Command(t.Logger), timeout, gap, ct);
                    (lines, ms) = (ex.Lines, ex.Ms); bytes += ex.Bytes;
                    if (bytes > 0 && gatewayUnproven)
                    {
                        // có byte đi lên = M100 đang nối → từ đây chạy như bình thường: đồng bộ giờ logger, cho phép hỏi lại
                        gatewayUnproven = false;
                        if (!clocked) { await ClockAsync(g, zone, up, down, t, ct); clocked = true; }
                    }
                    var parsed = AceAdl200a.Parse(lines, t.Logger);
                    if (parsed.Readings.Count > 0 && parsed.Nak is null) break;
                }
                if (bytes == 0) silentPort = true;
                if (bytes > 0) gatewayUnproven = false; // có byte đi lên = M100 đang nối, từ đây lỗi là của datalogger
                if (lines.Count == 0) error = bytes == 0 && gatewayUnproven ? (g.LastSeenAt is null ? "WAITING_GATEWAY" : "GATEWAY_OFFLINE") : "TIMEOUT";
            }
            var payload = UsrM100.Envelope(projectCode, g.StationCode, g.Code, markUtc, poll, port, t.Logger, t.Serial, lines, ms, error, manual);
            // RS-12: lỗi ghi của MỘT logger không làm hỏng cả cổng (Task.WhenAll) – các logger sau vẫn được hỏi và ghi
            try { await IngestAsync(g.GatewayId, payload, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException) { _log.LogError(ex, "USR-M100 {Gateway}: không ghi được số đo {Port}/{Logger} mốc {Mark:O}", g.Code, port, t.Logger, markUtc); }
        }
    }

    private async Task IngestAsync(Guid gatewayId, JsonObject payload, CancellationToken ct)
    {
        var l = _ingestLock.GetOrAdd(gatewayId, _ => new SemaphoreSlim(1, 1)); // một gateway – một dòng ghi sức khỏe tại một thời điểm
        await l.WaitAsync(ct);
        try
        {
            // RS-12: kho tạm lỗi (Unavailable / ngoại lệ CSDL tạm thời) → thử lại có giãn cách; số đo đã đọc từ ADL không mất (C1).
            // Gửi lại cùng messageId: lần trước đã ghi một phần thì máy chủ coi là trùng (chống trùng theo messageId/batchId).
            var element = JsonSerializer.SerializeToElement(payload);
            var ok = await IngestRetry.RunAsync(async c =>
            {
                await using var scope = _scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
                var g = await db.Gateways.SingleAsync(x => x.GatewayId == gatewayId, c);
                var r = await scope.ServiceProvider.GetRequiredService<GatewayService>().ProcessTelemetryAsync(g, element, "MQTT", c);
                if (r.Kind == GatewayResultKind.Unavailable) { _log.LogWarning("USR-M100 {Gateway}: kho tạm lỗi – thử ghi lại", g.Code); return false; }
                if (r.Kind is not (GatewayResultKind.Accepted or GatewayResultKind.Duplicate))
                    _log.LogWarning("USR-M100 {Gateway}: bản tin {Kind} {Errors}", g.Code, r.Kind, string.Join("; ", r.Errors));
                return true;
            }, (d, c) => Task.Delay(d, _clock, c), StoreFailures.IsUnavailable, ct);
            if (!ok) _log.LogError("USR-M100 {Gateway}: kho tạm lỗi kéo dài – bỏ bản tin {MessageId} sau {Count} lần thử", gatewayId, payload["messageId"]?.GetValue<string>(), IngestRetry.Delays.Length + 1);
        }
        finally { l.Release(); }
    }

    // ======================================================================= đồng bộ giờ ADL-200A
    private async Task ClockAsync(Persistence.Gateway g, TimeZoneInfo zone, string up, string down, Target t, CancellationToken ct)
    {
        var key = $"{g.GatewayId:N}|{t.Port}|{t.Logger}";
        var now = _clock.GetUtcNow();
        if (_clockOk.TryGetValue(key, out var ok) && now - ok < ClockEvery) return;
        if (_clockTried.TryGetValue(key, out var tried) && now - tried < ClockRetry) return;
        _clockTried[key] = now;
        var gdd = await _session.ExchangeAsync(up, down, AceAdl200a.Command(t.Logger, "GDD"), ClockTimeoutMs, ClockGapMs, ct);
        // giờ máy chủ lấy LÚC GỬI GTT (ADL trả lời ngay) – không lấy sau khi chờ hết khoảng im lặng ClockGapMs (cộng thêm vài giây → tưởng lệch, chỉnh giờ sai; sửa 15/12/2026)
        var sentGtt = _clock.GetUtcNow();
        var gtt = await _session.ExchangeAsync(up, down, AceAdl200a.Command(t.Logger, "GTT"), ClockTimeoutMs, ClockGapMs, ct);
        var serverLocal = TimeZoneInfo.ConvertTimeFromUtc(sentGtt.UtcDateTime, zone);
        var dev = UsrM100.DeviceClock([.. gdd.Lines, .. gtt.Lines]);
        await using var scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var svc = scope.ServiceProvider.GetRequiredService<GatewayService>();
        var gw = await db.Gateways.SingleAsync(x => x.GatewayId == g.GatewayId, ct);
        if (dev is not { } d)
        {
            await svc.NoteAsync(gw, "ACE_CLOCK_READ_FAILED", t.Serial, new { t.Port, logger = t.Logger, lines = gdd.Lines.Concat(gtt.Lines).Take(5) }, null, ct);
            return;
        }
        var skew = Math.Round((d - serverLocal).TotalSeconds, 1);
        var clockNode = new JsonObject { ["deviceTime"] = d.ToString("yyyy-MM-ddTHH:mm:ss"), ["serverTime"] = serverLocal.ToString("yyyy-MM-ddTHH:mm:ss"),
            ["skewSeconds"] = skew, ["checkedAt"] = _clock.GetUtcNow().ToString("O") };
        if (Math.Abs(skew) > UsrM100.ClockSyncThresholdSeconds)
        {
            var local = TimeZoneInfo.ConvertTimeFromUtc(_clock.GetUtcNow().UtcDateTime, zone);
            var sdd = await _session.ExchangeAsync(up, down, UsrM100.SetDate(t.Logger, local), ClockTimeoutMs, ClockGapMs, ct);
            var local2 = TimeZoneInfo.ConvertTimeFromUtc(_clock.GetUtcNow().UtcDateTime, zone);
            var stt = await _session.ExchangeAsync(up, down, UsrM100.SetTime(t.Logger, local2), ClockTimeoutMs, ClockGapMs, ct);
            // RS-23: SDD trước 0 h, STT sau 0 h → logger thành «ngày cũ 00:00» (lùi 24 h) → gửi lại SDD với ngày mới trước SVE
            if (UsrM100.DateRolled(local, local2)) sdd = await _session.ExchangeAsync(up, down, UsrM100.SetDate(t.Logger, local2), ClockTimeoutMs, ClockGapMs, ct);
            // Tài liệu ACE: "Always save the parameters after setting the time and date" → SVE
            var sve = await _session.ExchangeAsync(up, down, AceAdl200a.Command(t.Logger, "SVE"), ClockTimeoutMs, ClockGapMs, ct);
            var acks = new { date = UsrM100.IsAck(sdd.Lines, t.Logger), time = UsrM100.IsAck(stt.Lines, t.Logger), save = UsrM100.IsAck(sve.Lines, t.Logger) };
            clockNode["set"] = new JsonObject { ["old"] = d.ToString("yyyy-MM-ddTHH:mm:ss"), ["new"] = local2.ToString("yyyy-MM-ddTHH:mm:ss"),
                ["ackDate"] = acks.date, ["ackTime"] = acks.time, ["ackSave"] = acks.save };
            await svc.NoteAsync(gw, "ACE_CLOCK_SET", t.Serial, new { t.Port, logger = t.Logger, by = "server", old = d, @new = local2, skewSeconds = skew, acks },
                new JsonObject { [$"{GatewayService.HealthPrefix}{t.Serial}.clock"] = clockNode }, ct);
            if (acks.date && acks.time) _clockOk[key] = _clock.GetUtcNow();
            return;
        }
        await svc.NoteAsync(gw, "ACE_CLOCK_OK", t.Serial, new { t.Port, logger = t.Logger, skewSeconds = skew }, new JsonObject { [$"{GatewayService.HealthPrefix}{t.Serial}.clock"] = clockNode }, ct);
        _clockOk[key] = _clock.GetUtcNow();
    }
}
