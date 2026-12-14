using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace AitoMonitoring.GiaLap;

/// <summary>
/// Máy chủ Modbus TCP đóng vai bộ chuyển Ethernet (Z-KEY) nối 4 Z-8AI. Chỉ FC03 (đọc thanh ghi giữ) – đúng như máy thu thập dùng.
/// Như thiết bị thật: đọc quá 12 thanh ghi một lần → exception 02; bộ "đang mất" (kịch bản) hoặc địa chỉ lạ → KHÔNG trả lời (máy thu thập hết thời gian chờ).
/// Mỗi lần máy thu thập đọc vùng giá trị (thanh ghi 2–9) được ghi vào tệp đáp án <c>dap-an.csv</c> để đối chiếu sau.
/// </summary>
public sealed class ModbusTcpSlave(Scenario scenario, IPAddress address, int port, string answerFile, TimeProvider clock, TextWriter log) : IAsyncDisposable
{
    public const int MaxRegistersPerRead = 12;
    private readonly TcpListener _listener = new(address, port);
    private readonly Lock _gate = new();
    private readonly CancellationTokenSource _stop = new();
    private Task? _accept;
    public int Reads, DataReads, Silenced;
    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public void Start()
    {
        if (!File.Exists(answerFile)) File.WriteAllText(answerFile, "thoi_diem_utc,bo,kenh,cam_bien,n,ma\n", Encoding.UTF8);
        _listener.Start();
        _accept = AcceptLoopAsync(_stop.Token);
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient c;
            try { c = await _listener.AcceptTcpClientAsync(ct); } catch (OperationCanceledException) { return; } catch (ObjectDisposedException) { return; }
            _ = ServeAsync(c, ct);
        }
    }

    private async Task ServeAsync(TcpClient client, CancellationToken ct)
    {
        using var _ = client;
        client.NoDelay = true;
        var s = client.GetStream();
        var head = new byte[7];
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await s.ReadExactlyAsync(head, ct);
                var len = BinaryPrimitives.ReadUInt16BigEndian(head.AsSpan(4));
                if (len is < 2 or > 254) return;
                var pdu = new byte[len - 1];
                await s.ReadExactlyAsync(pdu, ct);
                var reply = Handle(head, pdu);
                if (reply is not null) await s.WriteAsync(reply, ct);
            }
        }
        catch (Exception e) when (e is IOException or EndOfStreamException or OperationCanceledException or SocketException) { /* máy thu thập đóng kết nối */ }
    }

    /// <summary>Xử lý một yêu cầu (tách riêng để kiểm thử). null = không trả lời.</summary>
    internal byte[]? Handle(byte[] head, byte[] pdu)
    {
        Interlocked.Increment(ref Reads);
        var unit = head[6];
        var now = clock.GetUtcNow();
        if (unit is < 1 or > Z8AiModel.Units || scenario.UnitOffline(unit, now)) { Interlocked.Increment(ref Silenced); return null; }
        if (pdu.Length < 5 || pdu[0] != 0x03) return Exception(head, pdu.Length > 0 ? pdu[0] : (byte)0, 0x01);
        var start = BinaryPrimitives.ReadUInt16BigEndian(pdu.AsSpan(1));
        var count = BinaryPrimitives.ReadUInt16BigEndian(pdu.AsSpan(3));
        if (count is < 1 or > MaxRegistersPerRead || start + count > 63) return Exception(head, 0x03, 0x02);
        var regs = Z8AiModel.Registers(scenario, unit, now, out var values);
        if (start == 2 && count == 8)
        {
            Interlocked.Increment(ref DataReads);
            var sb = new StringBuilder();
            foreach (var v in values)
                sb.Append(CultureInfo.InvariantCulture, $"{Z8AiModel.Iso(now)},{unit},{v.Channel},{Z8AiModel.Name(v.Sensor)},{v.N},{v.Milliamp:0.######}\n");
            lock (_gate) File.AppendAllText(answerFile, sb.ToString(), Encoding.UTF8);
            log.WriteLine($"{now.ToLocalTime():HH:mm:ss} đọc Z-8AI #{unit}: {string.Join("  ", values.Select(v => $"{Z8AiModel.Name(v.Sensor)}={v.Milliamp:0.000}"))}");
        }
        var r = new byte[9 + 2 * count];
        Array.Copy(head, r, 4);                                            // transaction id + protocol id
        BinaryPrimitives.WriteUInt16BigEndian(r.AsSpan(4), (ushort)(3 + 2 * count));
        r[6] = unit; r[7] = 0x03; r[8] = (byte)(2 * count);
        for (var i = 0; i < count; i++) BinaryPrimitives.WriteUInt16BigEndian(r.AsSpan(9 + 2 * i), regs[start + i]);
        return r;
    }

    private static byte[] Exception(byte[] head, byte fc, byte code)
    {
        var r = new byte[9];
        Array.Copy(head, r, 4);
        BinaryPrimitives.WriteUInt16BigEndian(r.AsSpan(4), 3);
        r[6] = head[6]; r[7] = (byte)(fc | 0x80); r[8] = code;
        return r;
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Stop();
        if (_accept is not null) try { await _accept; } catch (OperationCanceledException) { }
        _stop.Dispose();
    }
}
