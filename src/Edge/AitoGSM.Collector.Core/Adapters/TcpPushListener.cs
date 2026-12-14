using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;

namespace AitoMonitoring.Collector.Core.Adapters;

/// <summary>Phiên của một kết nối thiết bị tự đẩy TCP. Serial = null khi chưa xác định được thiết bị đã đăng ký.</summary>
public interface IPushSession
{
    string? Serial { get; }
    /// <summary>Xử lý byte nhận được; false = đóng kết nối (thiết bị không hợp lệ/chưa đăng ký).</summary>
    Task<bool> FeedAsync(ReadOnlyMemory<byte> data, CancellationToken ct);
    /// <summary>Luồng nhàn rỗi hoặc đóng: xử lý phần còn trong bộ đệm.</summary>
    Task<bool> FlushAsync(CancellationToken ct);
}

/// <summary>
/// Bộ nghe TCP cô lập dùng chung cho thiết bị tự đẩy qua 4G (DCT20S, Geositer VW RTU). Mặc định chỉ NHẬN; phiên IReplySession được gửi 2 lệnh đã duyệt (QĐ 25/11).
/// Giới hạn số kết nối; kết nối chưa xác định được thiết bị đã đăng ký trong <paramref name="firstFrameTimeoutSeconds"/> giây bị đóng (QĐ-G2-03).
/// </summary>
public sealed class TcpPushListener(IPEndPoint listen, Func<string?, IPushSession> sessionFactory, int maxConnections = 200,
    int firstFrameTimeoutSeconds = 120, int idleTimeoutSeconds = 1800)
{
    private int _connections;

    public async Task RunAsync(AdapterContext ctx, CancellationToken ct)
    {
        var listener = new TcpListener(listen);
        listener.Start();
        ctx.SetStatus("listen", listen.ToString());
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var client = await listener.AcceptTcpClientAsync(ct);
                if (Interlocked.Increment(ref _connections) > maxConnections) { Interlocked.Decrement(ref _connections); client.Dispose(); continue; }
                ctx.SetStatus("connections", _connections);
                _ = Task.Run(async () =>
                {
                    try { await HandleAsync(ctx, client, ct); }
                    catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException) { }
                    catch (Exception ex) { ctx.Log.LogError(ex, "Phiên TCP thiết bị lỗi"); }
                    finally { client.Dispose(); ctx.SetStatus("connections", Interlocked.Decrement(ref _connections)); }
                }, ct);
            }
        }
        finally { listener.Stop(); }
    }

    private async Task HandleAsync(AdapterContext ctx, TcpClient client, CancellationToken ct)
    {
        var session = sessionFactory(client.Client.RemoteEndPoint?.ToString());
        var stream = client.GetStream();
        // QĐ 25/11/2026: phiên được phép gửi đúng 2 lệnh đã duyệt (chỉnh giờ, đặt chu kỳ) – các phiên khác vẫn chỉ nhận
        if (session is IReplySession rs) rs.Send = async (bytes, c) => { await stream.WriteAsync(bytes, c); await stream.FlushAsync(c); };
        var buf = new byte[2048];
        while (!ct.IsCancellationRequested)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(session.Serial is null ? firstFrameTimeoutSeconds : idleTimeoutSeconds));
            int n;
            try { n = await stream.ReadAsync(buf, cts.Token); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                await session.FlushAsync(ct);
                if (session.Serial is null) return; // chưa xác định thiết bị trong thời hạn → đóng
                continue;
            }
            if (n == 0) { await session.FlushAsync(ct); return; }
            if (!await session.FeedAsync(buf.AsMemory(0, n), ct)) return;
        }
    }
}
