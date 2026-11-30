using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using AitoMonitoring.Collector.Core.Mapping;
using AitoMonitoring.Collector.Core.Spool;
using AitoMonitoring.Collector.Core.Upload;
using AitoMonitoring.Contracts.Edge;
using AitoMonitoring.Contracts.Ingestion;
using Microsoft.Extensions.Logging;

namespace AitoMonitoring.Collector.Core;

/// <summary>Adapter theo hãng (ICD-03 §2: Driver + Transport + Normalizer). Chỉ đọc; không quy đổi kỹ thuật.</summary>
public interface IDeviceAdapter
{
    string Name { get; }
    Task RunAsync(AdapterContext ctx, CancellationToken ct);
}

/// <summary>Những gì adapter được dùng: ghi bền, báo chẩn đoán, đọc cấu hình hiện hành, báo trạng thái cho heartbeat.</summary>
public sealed class AdapterContext(CollectorEngine engine, string adapterName)
{
    public TimeProvider Clock => engine.Clock;
    public EdgeConfiguration? Configuration => engine.Configuration;
    public ILogger Log => engine.Log;

    /// <summary>Lưu bền bản tin + giá trị. Chỉ xác nhận với thiết bị SAU khi hàm này trả về. Ném <see cref="SpoolFullException"/> khi đầy.</summary>
    public Task<RecordResult> RecordAsync(RawFrame? frame, IReadOnlyList<Observation> observations, CancellationToken ct) =>
        engine.RecordAsync(frame, observations, ct);

    public void Report(string code, string? manufacturer, string? serial, object? detail = null, string? throttleKey = null) => engine.Report(code, manufacturer, serial, detail, throttleKey);

    /// <summary>Trạng thái riêng của adapter (lần đọc cuối, lỗi cuối…) – đưa vào heartbeat; collector online ≠ thiết bị đang đo.</summary>
    public void SetStatus(string key, object? value) => engine.AdapterStatus[$"{adapterName}.{key}"] = value;

    /// <summary>Ngữ cảnh con cho bộ đọc do bộ đọc khác khởi chạy (vd. cổng nhận tự mở theo cấu hình – B2).</summary>
    public AdapterContext Child(string name) => new(engine, name);
}

/// <summary>
/// Điều phối collector (ICD-R01-03 §5–7): cấu hình → ánh xạ → đóng lô → gửi (thử lại giãn cách, cùng batchId) → ACK.
/// Mỗi bước là một hàm riêng để kiểm thử độc lập; <see cref="RunAsync"/> chạy chúng theo chu kỳ.
/// </summary>
public sealed class CollectorEngine(SpoolStore spool, IPlatformClient platform, CollectorOptions options, TimeProvider clock, ILogger log, string version)
{
    public const string ConfigKey = "edge-configuration";
    private static readonly JsonSerializerOptions BatchJson = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    private readonly ConcurrentQueue<DiagnosticRequest> _diagnostics = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> _diagThrottle = new();
    /// <summary>Đo xong gửi luôn (QĐ chủ dự án 26/11/2026): mỗi lần lưu số đo đánh thức vòng gửi ngay, không chờ hết UploadIntervalSeconds.</summary>
    private TaskCompletionSource _wake = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TimeProvider Clock => clock;
    public ILogger Log => log;
    public EdgeConfiguration? Configuration { get; private set; }
    public ConcurrentDictionary<string, object?> AdapterStatus { get; } = new();

    // ------------------------------------------------------------------ cấu hình
    public async Task RefreshConfigurationAsync(CancellationToken ct)
    {
        try
        {
            var cfg = await platform.GetConfigurationAsync(ct);
            if (cfg is null) return;
            if (Configuration?.ConfigRevision != cfg.ConfigRevision)
                // máy chưa gán dự án nhận mã "chua-gan" (8 ký tự) – không được cắt cứng 12 ký tự (lỗi làm máy thu thập tự dừng, chủ dự án gặp 27/11/2026)
                log.LogInformation("Cấu hình mới {Revision}: {Devices} thiết bị, {Signals} nguồn đo",
                    cfg.ConfigRevision is { Length: > 12 } r ? r[..12] : cfg.ConfigRevision, cfg.Devices.Count, cfg.Signals.Count);
            Configuration = cfg;
            await spool.SetKvAsync(ConfigKey, JsonSerializer.Serialize(cfg, PlatformClient.Json), ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException && !ct.IsCancellationRequested)
        {
            // Mất mạng: dùng cấu hình đã lưu để vẫn ánh xạ được (không chặn thu thập).
            if (Configuration is null && await spool.GetKvAsync(ConfigKey, ct) is { } cached)
                Configuration = JsonSerializer.Deserialize<EdgeConfiguration>(cached, PlatformClient.Json);
            log.LogWarning("Không lấy được cấu hình ({Error}); dùng bản đã lưu: {Has}", ex.Message, Configuration is not null);
        }
    }

    // ------------------------------------------------------------------ ghi
    public async Task<RecordResult> RecordAsync(RawFrame? frame, IReadOnlyList<Observation> observations, CancellationToken ct)
    {
        try
        {
            var r = await spool.RecordAsync(frame, observations, ct);
            foreach (var c in r.Conflicts)
                Report(EdgeDiagnosticCodes.SampleConflict, c.Manufacturer, c.DeviceSerial, new { c.ChannelCode, c.Dimension, c.SourceSampleId });
            Volatile.Read(ref _wake).TrySetResult();
            return r;
        }
        catch (SpoolFullException)
        {
            Report(EdgeDiagnosticCodes.SpoolFull, frame?.Manufacturer, frame?.DeviceSerial);
            throw;
        }
    }

    public void Report(string code, string? manufacturer, string? serial, object? detail = null, string? throttleKey = null)
    {
        // Chống lũ chẩn đoán: cùng mã + thiết bị (+ khóa riêng, vd. từng lệnh xuống thiết bị) tối đa 1 lần / 10 phút.
        var key = $"{code}|{manufacturer}|{serial}|{throttleKey}";
        var now = clock.GetUtcNow();
        if (_diagThrottle.TryGetValue(key, out var last) && now - last < TimeSpan.FromMinutes(10)) return;
        _diagThrottle[key] = now;
        JsonElement? d = detail is null ? null : JsonSerializer.SerializeToElement(detail, PlatformClient.Json);
        if (_diagnostics.Count < 1000) _diagnostics.Enqueue(new DiagnosticRequest(now, code, manufacturer, serial, d, Configuration?.IdentityOfDevice(manufacturer, serial)));
        log.LogWarning("Chẩn đoán {Code} {Manufacturer} {Serial}", code, manufacturer, serial);
    }

    // ------------------------------------------------------------------ ánh xạ + đóng lô
    public async Task<int> MapPendingAsync(CancellationToken ct)
    {
        if (Configuration is not { } cfg) return 0;
        var pending = await spool.PendingAsync(5000, ct);
        var results = new List<(long, MappedFields?, string?)>(pending.Count);
        var mapped = 0;
        foreach (var p in pending)
        {
            var o = ObservationMapper.Map(p.Obs, cfg);
            results.Add((p.Id, o.Map, o.Reason));
            if (o.Map is not null) mapped++;
            else if (o.Reason is { } reason && EdgeDiagnosticCodes.All.Contains(reason))
                Report(reason, p.Obs.Manufacturer, p.Obs.DeviceSerial, new { p.Obs.ChannelCode, p.Obs.Dimension });
        }
        if (results.Count > 0) await spool.ApplyMappingAsync(results, ct);
        return mapped;
    }

    public async Task<int> BuildBatchesAsync(CancellationToken ct)
    {
        if (Configuration is not { } cfg) return 0;
        var n = 0;
        // một lô = một dự án (máy phục vụ nhiều dự án – 28/11/2026): nhóm theo danh tính của nguồn đo
        while (n < 20 && await spool.CreateBatchAsync(options.BatchMaxReadings, (id, items) => BuildPayload(cfg, id, items), ct,
                   i => cfg.IdentityOfSignal(i.Map.SignalSourceId)) is not null) n++;
        return n;
    }

    private string BuildPayload(EdgeConfiguration cfg, Guid batchId, IReadOnlyList<ReadyObservation> items)
    {
        var readings = items.Select(i => new CanonicalReading(
            i.Obs.SourceSampleId, i.Map.SignalSourceId, i.Map.MeasurementId, i.Map.MeasuredAt,
            i.Obs.Number is { } num ? new RawValue(RawValue.KindNumber, Number: num) : new RawValue(RawValue.KindText, Text: i.Obs.Text ?? ""),
            i.Obs.Unit, i.Map.TimestampQuality, ChannelId: i.Map.ChannelId, DataloggerId: i.Map.DataloggerId,
            MappingRevision: i.Map.MappingRevision, QualitySource: i.Obs.QualityNote is { } q ? (q.Length > 64 ? q[..64] : q) : null)).ToList();
        var identity = cfg.IdentityOfSignal(items[0].Map.SignalSourceId);
        return JsonSerializer.Serialize(new CanonicalReadingBatch("1.0.0", batchId, identity, cfg.ProjectOf(identity), clock.GetUtcNow(), readings), BatchJson);
    }

    // ------------------------------------------------------------------ gửi
    /// <summary>Gửi các lô đến hạn, cũ trước. Dừng ở lỗi tạm thời đầu tiên (mạng/429/503) để không dồn tải.</summary>
    public async Task<int> SendBatchesAsync(CancellationToken ct)
    {
        var sent = 0;
        while (await spool.NextBatchAsync(ct) is { } b)
        {
            PlatformResponse res;
            try { res = await platform.PostBatchAsync(b.Payload, ct); }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                await spool.DeferBatchAsync(b.BatchId, null, ex.Message, NextAttempt(b.Attempts), ct);
                return sent;
            }
            switch (res.Status)
            {
                case 200 or 202:
                    await spool.AckBatchAsync(b.BatchId, res.Status, ReadingStatuses(res.Body), ct);
                    sent++;
                    break;
                case 400 or 409 or 413 or 422:
                    await spool.RejectBatchAsync(b.BatchId, res.Status, res.Body, ct);
                    Report(EdgeDiagnosticCodes.BatchRejected, null, null, new { batchId = b.BatchId, status = res.Status, body = res.Body.Length > 1500 ? res.Body[..1500] : res.Body });
                    break;
                default: // 401/403 (danh tính), 429, 5xx – giữ nguyên lô, thử lại sau
                    await spool.DeferBatchAsync(b.BatchId, res.Status, res.Body.Length > 500 ? res.Body[..500] : res.Body, NextAttempt(b.Attempts), ct);
                    if (res.Status is 401 or 403) log.LogError("Máy chủ từ chối danh tính collector (HTTP {Status}) – kiểm tra token", res.Status);
                    return sent;
            }
        }
        return sent;
    }

    public async Task<int> UploadRawAsync(CancellationToken ct)
    {
        var n = 0;
        while (n < 50 && await spool.NextRawAsync(ct) is { } r)
        {
            var up = new RawArtifactUpload(r.Sha256, Convert.ToBase64String(r.Frame.Content), r.Frame.ContentType, r.Frame.Adapter, r.Frame.ParserVersion,
                r.Frame.DeviceSerial, r.Frame.CapturedAt, r.Frame.ParseStatus, r.Frame.ParseNote, Configuration?.IdentityOfDevice(r.Frame.Manufacturer, r.Frame.DeviceSerial));
            PlatformResponse res;
            try { res = await platform.PostRawAsync(up, ct); }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                await spool.DeferRawAsync(r.Id, NextAttempt(r.Attempts), ct);
                return n;
            }
            if (res.Status is 200 or 201)
            {
                var receipt = JsonSerializer.Deserialize<RawArtifactReceipt>(res.Body, PlatformClient.Json);
                await spool.CompleteRawAsync(r.Id, receipt?.ArtifactId, null, ct);
                n++;
            }
            else if (res.Status is 413 or 422) await spool.CompleteRawAsync(r.Id, null, $"HTTP {res.Status}: {res.Body}", ct);
            else { await spool.DeferRawAsync(r.Id, NextAttempt(r.Attempts), ct); return n; }
        }
        return n;
    }

    public async Task SendHeartbeatAsync(CancellationToken ct)
    {
        var snapshot = await spool.StatsAsync(ct);
        foreach (var (k, v) in AdapterStatus) snapshot[k] = v;
        snapshot["configRevision"] = Configuration?.ConfigRevision;
        snapshot["camera"] = Camera.CameraConnector.Snapshot(); // mạng con được phép cho camera (AitoCamera R04)
        if (clock is AitoMonitoring.Collector.Core.Clock.ServerSyncedClock sc)
        {
            snapshot["clock"] = sc.Snapshot();
            if (sc.IsVerified && Math.Abs(sc.Offset.TotalSeconds) > 2)
                Report(EdgeDiagnosticCodes.ClockSkew, null, null, new { offsetMs = Math.Round(sc.Offset.TotalMilliseconds), corrected = true });
        }
        try { await platform.PostHeartbeatAsync(new HeartbeatRequest(clock.GetUtcNow(), version, JsonSerializer.SerializeToElement(snapshot, PlatformClient.Json)), ct); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested) { /* mất mạng – lần sau */ }
    }

    public async Task FlushDiagnosticsAsync(CancellationToken ct)
    {
        while (_diagnostics.TryPeek(out var d))
        {
            try
            {
                var res = await platform.PostDiagnosticAsync(d, ct);
                if (res.Status >= 500 || res.Status is 401 or 403 or 429) return;
                _diagnostics.TryDequeue(out _); // 2xx hoặc 422 (không gửi lại bản tin sai hợp đồng)
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested) { return; }
        }
    }

    // ------------------------------------------------------------------ vòng chạy
    public async Task RunAsync(IEnumerable<IDeviceAdapter> adapters, CancellationToken ct)
    {
        // lỗi bất ngờ ở lần lấy cấu hình đầu không được làm dừng cả máy thu thập – vòng dưới hỏi lại sau 30 s
        try { await RefreshConfigurationAsync(ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { log.LogError(ex, "Lỗi lấy cấu hình lần đầu – thử lại ở chu kỳ sau"); }
        var adapterTasks = adapters.Select(a => RunAdapterAsync(a, ct)).ToList();
        DateTimeOffset lastConfig = clock.GetUtcNow(), lastBeat = DateTimeOffset.MinValue, lastPurge = DateTimeOffset.MinValue;
        while (!ct.IsCancellationRequested)
        {
            var now = clock.GetUtcNow();
            Interlocked.Exchange(ref _wake, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
            try
            {
                // Máy chưa gán / chưa có thiết bị → hỏi lại cấu hình mỗi 30 s để bấm "Gán" trên website là đọc ngay.
                var refresh = Configuration is null || Configuration.Devices.Count == 0 ? TimeSpan.FromSeconds(Math.Min(30, options.ConfigRefreshSeconds)) : TimeSpan.FromSeconds(options.ConfigRefreshSeconds);
                if (now - lastConfig >= refresh) { await RefreshConfigurationAsync(ct); lastConfig = now; }
                await MapPendingAsync(ct);
                await BuildBatchesAsync(ct);
                await SendBatchesAsync(ct);
                await UploadRawAsync(ct);
                await FlushDiagnosticsAsync(ct);
                if (now - lastBeat >= TimeSpan.FromSeconds(options.HeartbeatSeconds)) { await SendHeartbeatAsync(ct); lastBeat = now; }
                if (now - lastPurge >= TimeSpan.FromHours(1)) { await spool.PurgeAsync(TimeSpan.FromDays(options.RetentionDays), ct); lastPurge = now; }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex) { log.LogError(ex, "Lỗi chu kỳ collector – thử lại ở chu kỳ sau"); }
            // Chờ số đo mới (gửi ngay – gom 1 s cho các thiết bị cùng mốc) hoặc hết UploadIntervalSeconds (gửi lại/nhịp tim)
            try
            {
                var next = Volatile.Read(ref _wake).Task;
                if (await Task.WhenAny(next, Task.Delay(TimeSpan.FromSeconds(options.UploadIntervalSeconds), clock, ct)) == next)
                    await Task.Delay(TimeSpan.FromSeconds(1), clock, ct);
                ct.ThrowIfCancellationRequested();
            }
            catch (OperationCanceledException) { break; }
        }
        await Task.WhenAll(adapterTasks);
    }

    private async Task RunAdapterAsync(IDeviceAdapter a, CancellationToken ct)
    {
        var ctx = new AdapterContext(this, a.Name);
        while (!ct.IsCancellationRequested)
        {
            try { await a.RunAsync(ctx, ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception ex) { log.LogError(ex, "Adapter {Adapter} dừng bất thường – khởi động lại sau 10 s", a.Name); ctx.SetStatus("lastError", ex.Message); }
            try { await Task.Delay(TimeSpan.FromSeconds(10), clock, ct); } catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>Giãn cách mũ có trần + ngẫu nhiên ±20% (tránh mọi collector cùng gửi lại một lúc).</summary>
    public DateTimeOffset NextAttempt(int attempts)
    {
        var baseSec = Math.Min(options.MaxBackoffSeconds, 5 * Math.Pow(2, Math.Min(attempts, 20)));
        return clock.GetUtcNow() + TimeSpan.FromSeconds(baseSec * (0.8 + Random.Shared.NextDouble() * 0.4));
    }

    private static Dictionary<string, string> ReadingStatuses(string body)
    {
        try
        {
            var r = JsonSerializer.Deserialize<BatchReceipt>(body);
            return r?.Readings.GroupBy(x => x.SourceSampleId).ToDictionary(g => g.Key, g => g.First().Status) ?? [];
        }
        catch (JsonException) { return []; }
    }
}
