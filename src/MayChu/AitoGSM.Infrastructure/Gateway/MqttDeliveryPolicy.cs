using System.Collections.Concurrent;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Infrastructure.Gateway;

/// <summary>QM-01: cách cầu nối MQTT trả lời môi giới cho một bản tin QoS 1.</summary>
public enum MqttDelivery
{
    /// <summary>Đã ghi bền (hoặc đã xử lý xong / bỏ qua có chủ ý) → PUBACK.</summary>
    Ack,
    /// <summary>Bản tin hỏng vĩnh viễn → ghi khu cách ly (giữ nguyên bản gốc) rồi PUBACK để không chiếm chỗ «đang giao».</summary>
    Quarantine,
    /// <summary>Kho tạm lỗi → KHÔNG PUBACK, ngắt rồi nối lại có giãn cách để môi giới giao lại (phiên bền giữ hàng đợi).</summary>
    Redeliver,
}

/// <summary>
/// QM-01 (21/12/2026, quy tắc C1): logic quyết định thuần cho cầu nối MQTT (test đơn vị được, không cần môi giới).
/// Nguyên tắc: lỗi thuộc CSDL / kho tạm / quá hạn → LUÔN để môi giới giao lại (thà luồng đứng chờ còn hơn ACK làm mất bản tin);
/// chỉ bản tin không phân tích được mới cách ly ngay; lỗi lạ khác thử lại <see cref="MaxPoisonAttempts"/> lần rồi cách ly.
/// </summary>
public static class MqttDeliveryPolicy
{
    /// <summary>Số lần một bản tin gây lỗi lạ (không phải CSDL) trước khi bị coi là «bản tin độc» và cách ly.</summary>
    public const int MaxPoisonAttempts = 3;
    private static readonly TimeSpan BackoffBase = TimeSpan.FromSeconds(5), BackoffMax = TimeSpan.FromSeconds(120);

    public static MqttDelivery ForResult(GatewayResultKind kind) => kind == GatewayResultKind.Unavailable ? MqttDelivery.Redeliver : MqttDelivery.Ack;

    /// <param name="attempts">Số lần bản tin này đã lỗi (kể cả lần hiện tại, đếm bằng <see cref="MqttRedeliveryGate.CountFailure"/>).</param>
    public static MqttDelivery ForError(Exception ex, int attempts)
    {
        if (IsTransient(ex)) return MqttDelivery.Redeliver;
        if (IsMalformed(ex)) return MqttDelivery.Quarantine;
        return attempts >= MaxPoisonAttempts ? MqttDelivery.Quarantine : MqttDelivery.Redeliver;
    }

    /// <summary>Lỗi thuộc kho tạm: bất kỳ lỗi CSDL nào (Npgsql/Postgres/EF), quá hạn, hủy do hết giờ lệnh – xét cả chuỗi lỗi bên trong.</summary>
    public static bool IsTransient(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
        {
            if (e is DbException or DbUpdateException or TimeoutException or OperationCanceledException or IOException or System.Net.Sockets.SocketException) return true;
            if (e is AggregateException agg && agg.InnerExceptions.Any(IsTransient)) return true;
        }
        return false;
    }

    /// <summary>Bản tin không phân tích được (không phải JSON / không phải UTF-8) – giao lại bao nhiêu lần cũng hỏng.</summary>
    public static bool IsMalformed(Exception ex) => ex is JsonException or DecoderFallbackException;

    /// <summary>Giãn cách nối lại: 5 s, 10 s, 20 s, 40 s, 80 s, rồi giữ 120 s.</summary>
    public static TimeSpan Backoff(int consecutive)
    {
        if (consecutive <= 1) return BackoffBase;
        var s = BackoffBase.TotalSeconds * Math.Pow(2, Math.Min(consecutive - 1, 10));
        return s >= BackoffMax.TotalSeconds ? BackoffMax : TimeSpan.FromSeconds(s);
    }
}

/// <summary>
/// QM-01: trạng thái dùng chung giữa bộ xử lý bản tin (luồng MQTTnet) và vòng kết nối của cầu nối:
/// yêu cầu ngắt/nối lại, số lần nối lại liên tiếp (giãn cách), số lần lỗi của từng bản tin (nhận ra bản tin độc). An toàn đa luồng.
/// </summary>
public sealed class MqttRedeliveryGate
{
    private const int MaxTracked = 10_000;
    private readonly ConcurrentDictionary<string, int> _failures = new(StringComparer.Ordinal);
    private readonly object _lock = new();
    private TaskCompletionSource _signal = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _requested;
    private int _consecutive;

    public bool ReconnectRequested { get { lock (_lock) return _requested; } }

    /// <summary>Tăng và trả số lần bản tin (chủ đề + nội dung) đã lỗi.</summary>
    public int CountFailure(string topic, byte[] body)
    {
        if (_failures.Count >= MaxTracked) _failures.Clear(); // chặn phình bộ nhớ; tệ nhất chỉ thử lại thêm vài lần
        return _failures.AddOrUpdate(Key(topic, body), 1, (_, n) => n + 1);
    }

    public void Forget(string topic, byte[] body)
    {
        if (!_failures.IsEmpty) _failures.TryRemove(Key(topic, body), out _); // đường thường (không có lỗi nào) không tốn công băm
    }

    /// <summary>Bỏ yêu cầu nối lại còn sót (gọi khi bắt đầu một kết nối mới – bản tin chưa ACK của kết nối cũ đằng nào cũng được giao lại).</summary>
    public void ClearRequest()
    {
        lock (_lock)
        {
            _requested = false;
            if (_signal.Task.IsCompleted) _signal = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    public void RequestReconnect()
    {
        lock (_lock) { _requested = true; _signal.TrySetResult(); }
    }

    /// <summary>Một bản tin đã ghi bền → kho tạm đang sống: giãn cách quay về mức đầu.</summary>
    public void Succeeded() => Interlocked.Exchange(ref _consecutive, 0);

    /// <summary>Nhận yêu cầu nối lại: xóa cờ, tăng số lần liên tiếp và trả thời gian chờ trước khi nối lại.</summary>
    public TimeSpan TakeBackoff()
    {
        ClearRequest();
        return MqttDeliveryPolicy.Backoff(Interlocked.Increment(ref _consecutive));
    }

    /// <summary>Chờ tối đa <paramref name="timeout"/>; trả true ngay khi có yêu cầu nối lại.</summary>
    public async Task<bool> WaitAsync(TimeSpan timeout, CancellationToken ct)
    {
        Task signal;
        lock (_lock) { if (_requested) return true; signal = _signal.Task; }
        await Task.WhenAny(signal, Task.Delay(timeout, ct));
        ct.ThrowIfCancellationRequested();
        return ReconnectRequested;
    }

    private static string Key(string topic, byte[] body)
    {
        using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        h.AppendData(Encoding.UTF8.GetBytes(topic));
        h.AppendData([0]);
        h.AppendData(body);
        return Convert.ToHexString(h.GetHashAndReset());
    }
}

/// <summary>QM-01: khu cách ly bản tin MQTT hỏng vĩnh viễn – mỗi bản tin một dòng JSON, giữ NGUYÊN từng byte gốc (base64) để xử lý lại sau.</summary>
public static class MqttQuarantine
{
    public static string Line(string topic, byte[] body, string reason, DateTimeOffset at) => new JsonObject
    {
        ["at"] = at.ToString("O"),
        ["topic"] = topic,
        ["reason"] = reason.Length > 1000 ? reason[..1000] : reason,
        ["sizeBytes"] = body.Length,
        ["sha256"] = Convert.ToHexStringLower(SHA256.HashData(body)),
        ["payloadBase64"] = Convert.ToBase64String(body),
    }.ToJsonString();

    /// <summary>Ghi thêm vào tệp {dir}/mqtt-cach-ly-yyyyMMdd.jsonl; trả false nếu chưa cấu hình thư mục hoặc ghi lỗi (khi đó chỉ còn nhật ký).</summary>
    public static async Task<bool> AppendAsync(string? dir, string line, DateTimeOffset at)
    {
        if (string.IsNullOrWhiteSpace(dir)) return false;
        try
        {
            Directory.CreateDirectory(dir);
            await File.AppendAllTextAsync(Path.Combine(dir, $"mqtt-cach-ly-{at:yyyyMMdd}.jsonl"), line + "\n");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }
}

/// <summary>
/// RS-09 (rà soát 22/12/2026, quy tắc C1): nhận diện topic trên cầu nối MQTT. Topic chuẩn nhận diện được không cần bảng topic tùy chỉnh;
/// topic lạ (topic tùy chỉnh của gateway GENERIC) chỉ được ACK để bỏ khi bảng topic tùy chỉnh ĐÃ nạp – chưa nạp (vừa khởi động lại / CSDL lỗi)
/// thì KHÔNG ACK, môi giới giữ bản tin (phiên bền) và giao lại sau khi nối lại.
/// </summary>
public static class MqttTopicRouting
{
    public static bool IsStandard(string topic)
    {
        var p = topic.Split('/');
        if (p.Length < 6 || p[0] != "aitomonitoring" || p[1] != "v1") return false;
        return p.Length == 6 ? p[5] is "telemetry" or "heartbeat" or "status" or "will" or "data" : p.Length == 7 && p[6] == "up";
    }

    public static MqttDelivery Unrecognized(bool customTopicsLoaded) => customTopicsLoaded ? MqttDelivery.Ack : MqttDelivery.Redeliver;
}
