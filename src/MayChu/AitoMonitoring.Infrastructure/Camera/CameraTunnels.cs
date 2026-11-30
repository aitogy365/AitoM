using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AitoMonitoring.Contracts.Camera;
using AitoMonitoring.Domain.Camera;
using Microsoft.Extensions.Configuration;

namespace AitoMonitoring.Infrastructure.Camera;

/// <summary>
/// Bí mật camera (SRS-SEC-01): AES-256-GCM, khóa dẫn xuất HKDF từ Security:MfaKey (không thêm bí mật cấu hình mới), dữ liệu liên kết = dự án
/// → bản mã của dự án này không giải mã được ở dự án khác. Thiếu khóa → không lưu được tài khoản camera (báo rõ, không lưu thô).
/// </summary>
public sealed class CameraSecrets(IConfiguration config)
{
    private readonly byte[]? _key = config["Security:MfaKey"] is { Length: > 0 } k
        ? HKDF.DeriveKey(HashAlgorithmName.SHA256, Convert.FromBase64String(k), 32, info: Encoding.UTF8.GetBytes("aito-camera-credential-v1")) : null;

    public bool Configured => _key is { Length: 32 };

    public byte[] Protect(Guid projectId, string user, string password)
    {
        if (!Configured) throw new CameraException(CamError.Internal, "Máy chủ chưa cấu hình khóa mã hóa (Security:MfaKey) – không lưu được tài khoản camera.");
        var plain = JsonSerializer.SerializeToUtf8Bytes(new Cred(user, password));
        var nonce = RandomNumberGenerator.GetBytes(12); var cipher = new byte[plain.Length]; var tag = new byte[16];
        using var aes = new AesGcm(_key!, 16);
        aes.Encrypt(nonce, plain, cipher, tag, projectId.ToByteArray());
        CryptographicOperations.ZeroMemory(plain);
        return [.. nonce, .. tag, .. cipher];
    }

    public (string User, string Password)? Unprotect(Guid projectId, byte[]? blob)
    {
        if (blob is null || blob.Length < 29 || !Configured) return null;
        var plain = new byte[blob.Length - 28];
        using var aes = new AesGcm(_key!, 16);
        aes.Decrypt(blob.AsSpan(0, 12), blob.AsSpan(28), blob.AsSpan(12, 16), plain, projectId.ToByteArray());
        var c = JsonSerializer.Deserialize<Cred>(plain)!;
        CryptographicOperations.ZeroMemory(plain);
        return (c.U, c.P);
    }

    private sealed record Cred(string U, string P);
}

/// <summary>
/// Điều phối máy thu thập ↔ máy chủ (một tiến trình API). Máy thu thập hỏi việc dài (long-poll) – máy chủ giao DISCOVER / TUNNEL;
/// đường hầm = WebSocket máy thu thập MỞ RA tới máy chủ rồi nối TCP tới camera trong LAN (đã kiểm phạm vi ở cả hai đầu).
/// </summary>
public sealed class CameraTunnelBroker(TimeProvider clock)
{
    public static readonly TimeSpan OnlineWindow = TimeSpan.FromSeconds(75);
    /// <summary>Đường hầm đồng thời tối đa mỗi máy (4 luồng xem + điều khiển) – giới hạn băng thông thực hiện ở máy thu thập (QĐ Q8).</summary>
    public const int MaxTunnelsPerMachine = 6;
    public const long MaxBitsPerSecond = 4_000_000;

    private sealed class MachineQueue
    {
        public readonly ConcurrentQueue<CameraTask> Tasks = new();
        public readonly SemaphoreSlim Signal = new(0);
        public DateTimeOffset LastPoll;
        public int Open;
    }
    private sealed record Pending(Guid MachineId, TaskCompletionSource<(WebSocket Ws, TaskCompletionSource Done)> Tcs);

    private readonly ConcurrentDictionary<Guid, MachineQueue> _machines = new();
    private readonly ConcurrentDictionary<Guid, Pending> _pending = new();

    private MachineQueue Q(Guid m) => _machines.GetOrAdd(m, _ => new MachineQueue());

    public bool IsOnline(Guid machineId) => _machines.TryGetValue(machineId, out var q) && clock.GetUtcNow() - q.LastPoll < OnlineWindow;
    public DateTimeOffset? LastPoll(Guid machineId) => _machines.TryGetValue(machineId, out var q) && q.LastPoll != default ? q.LastPoll : null;

    /// <summary>Máy thu thập chờ việc tối đa <paramref name="wait"/>; có việc trả ngay.</summary>
    public async Task<IReadOnlyList<CameraTask>> PollAsync(Guid machineId, TimeSpan wait, CancellationToken ct)
    {
        var q = Q(machineId); q.LastPoll = clock.GetUtcNow();
        if (q.Tasks.IsEmpty)
        {
            try { await q.Signal.WaitAsync(wait, ct); } catch (OperationCanceledException) { }
        }
        q.LastPoll = clock.GetUtcNow();
        var list = new List<CameraTask>();
        while (list.Count < 16 && q.Tasks.TryDequeue(out var t)) list.Add(t);
        return list;
    }

    public void EnqueueDiscovery(Guid machineId, Guid sessionId)
    {
        var q = Q(machineId); q.Tasks.Enqueue(new CameraTask("DISCOVER", sessionId, TimeoutSeconds: 6)); q.Signal.Release();
    }

    /// <summary>Mở đường hầm TCP tới camera qua máy thu thập; trả Stream (đóng Stream = đóng đường hầm).</summary>
    public async Task<Stream> OpenAsync(Guid machineId, string host, int port, IEnumerable<string> networks, CancellationToken ct, int timeoutSeconds = 10)
    {
        if (NetScope.Check(host, port, networks) is { } deny) throw new CameraException(deny, "Địa chỉ nằm ngoài phạm vi mạng được phép.");
        if (!IsOnline(machineId)) throw new CameraException(CamError.ConnectorMissing, "Máy thu thập công trường đang không kết nối.");
        var q = Q(machineId);
        if (Interlocked.Increment(ref q.Open) > MaxTunnelsPerMachine) { Interlocked.Decrement(ref q.Open); throw new CameraException(CamError.RateLimited, "Quá số đường hầm đồng thời của công trường."); }
        var id = Guid.NewGuid();
        var p = new Pending(machineId, new TaskCompletionSource<(WebSocket, TaskCompletionSource)>(TaskCreationOptions.RunContinuationsAsynchronously));
        _pending[id] = p;
        try
        {
            q.Tasks.Enqueue(new CameraTask("TUNNEL", id, host, port, timeoutSeconds)); q.Signal.Release();
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct); cts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds + 5));
            (WebSocket ws, TaskCompletionSource done) = await p.Tcs.Task.WaitAsync(cts.Token);
            return new TunnelStream(ws, done, () => Interlocked.Decrement(ref q.Open));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            Interlocked.Decrement(ref q.Open);
            throw new CameraException(CamError.Timeout, "Máy thu thập không mở được đường hầm kịp thời.");
        }
        catch { Interlocked.Decrement(ref q.Open); throw; }
        finally { _pending.TryRemove(id, out _); }
    }

    /// <summary>WebSocket của máy thu thập tới: ghép vào yêu cầu đang chờ; trả Task kết thúc khi phía máy chủ đóng đường hầm.</summary>
    public Task? Accept(Guid tunnelId, Guid machineId, WebSocket ws)
    {
        if (!_pending.TryGetValue(tunnelId, out var p) || p.MachineId != machineId) return null;
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        return p.Tcs.TrySetResult((ws, done)) ? done.Task : null;
    }

    public void Fail(Guid tunnelId, Guid machineId, string code)
    {
        if (_pending.TryGetValue(tunnelId, out var p) && p.MachineId == machineId)
            p.Tcs.TrySetException(new CameraException(CamError.All.Contains(code) ? code : CamError.Unreachable, "Máy thu thập không nối được tới camera."));
    }
}

/// <summary>Stream trên WebSocket nhị phân (mỗi gói = một đoạn byte TCP).</summary>
public sealed class TunnelStream(WebSocket ws, TaskCompletionSource done, Action onClose) : Stream
{
    private int _closed;
    public override bool CanRead => true; public override bool CanWrite => true; public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException(); public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();
    public override void Write(byte[] buffer, int offset, int count) => WriteAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
    {
        if (ws.State is not (WebSocketState.Open or WebSocketState.CloseSent)) return 0;
        try
        {
            var r = await ws.ReceiveAsync(buffer, ct);
            return r.MessageType == WebSocketMessageType.Close ? 0 : r.Count;
        }
        catch (WebSocketException) { return 0; }
    }

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
    {
        try { await ws.SendAsync(buffer, WebSocketMessageType.Binary, true, ct); }
        catch (WebSocketException ex) { throw new IOException("Đường hầm đã đóng.", ex); }
    }

    protected override void Dispose(bool disposing)
    {
        if (Interlocked.Exchange(ref _closed, 1) == 0)
        {
            try { if (ws.State == WebSocketState.Open) ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None).Wait(TimeSpan.FromSeconds(2)); } catch { /* đã đóng */ }
            done.TrySetResult(); onClose();
        }
        base.Dispose(disposing);
    }
}
