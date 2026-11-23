using System.IO.Ports;
using System.Net.Sockets;

namespace AitoMonitoring.Collector.Core.Modbus;

/// <summary>Kết quả đọc Holding Registers (FC03) kèm byte hỏi/đáp nguyên văn để lưu bằng chứng.</summary>
public sealed record ModbusRead(ushort[]? Registers, byte[] Request, byte[] Response, byte? ExceptionCode, string? Error)
{
    public bool Ok => Registers is not null;
}

public interface IModbusTransport : IAsyncDisposable
{
    /// <summary>Đọc <paramref name="count"/> thanh ghi từ địa chỉ PDU gốc 0 (40001 → 0).</summary>
    Task<ModbusRead> ReadHoldingAsync(byte unitId, ushort start, ushort count, CancellationToken ct);
}

/// <summary>Khung Modbus – thuần, không I/O, để kiểm thử bằng vector (SENECA-ICD-27, D4).</summary>
public static class ModbusFrames
{
    /// <summary>CRC16 Modbus: khởi tạo 0xFFFF, đa thức 0xA001; truyền byte thấp trước.</summary>
    public static ushort Crc16(ReadOnlySpan<byte> data)
    {
        ushort crc = 0xFFFF;
        foreach (var b in data)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++) crc = (crc & 1) != 0 ? (ushort)((crc >> 1) ^ 0xA001) : (ushort)(crc >> 1);
        }
        return crc;
    }

    public static byte[] RtuReadHolding(byte unit, ushort start, ushort count)
    {
        var f = new byte[8];
        f[0] = unit; f[1] = 0x03; f[2] = (byte)(start >> 8); f[3] = (byte)start; f[4] = (byte)(count >> 8); f[5] = (byte)count;
        var crc = Crc16(f.AsSpan(0, 6)); f[6] = (byte)crc; f[7] = (byte)(crc >> 8);
        return f;
    }

    public static byte[] TcpReadHolding(ushort transactionId, byte unit, ushort start, ushort count) =>
        [(byte)(transactionId >> 8), (byte)transactionId, 0, 0, 0, 6, unit, 0x03, (byte)(start >> 8), (byte)start, (byte)(count >> 8), (byte)count];

    /// <summary>Giải phản hồi RTU: kiểm địa chỉ, mã hàm, số byte, CRC; tách riêng exception (0x83).</summary>
    public static (ushort[]? Regs, byte? Exception, string? Error) ParseRtu(ReadOnlySpan<byte> r, byte unit, ushort count)
    {
        if (r.Length < 5) return (null, null, "Khung RTU quá ngắn");
        var crc = Crc16(r[..^2]);
        if (r[^2] != (byte)crc || r[^1] != (byte)(crc >> 8)) return (null, null, "Sai CRC16");
        if (r[0] != unit) return (null, null, $"Sai địa chỉ slave {r[0]}");
        if (r[1] == 0x83) return (null, r[2], $"Modbus exception {r[2]}");
        if (r[1] != 0x03) return (null, null, $"Sai mã hàm {r[1]}");
        if (r[2] != count * 2 || r.Length != 5 + count * 2) return (null, null, "Sai số byte dữ liệu");
        return (Words(r.Slice(3, count * 2)), null, null);
    }

    /// <summary>Giải phản hồi Modbus TCP (MBAP, không CRC) – không nhầm với RTU-over-TCP (SENECA-SRS-38).</summary>
    public static (ushort[]? Regs, byte? Exception, string? Error) ParseTcp(ReadOnlySpan<byte> r, ushort transactionId, byte unit, ushort count)
    {
        if (r.Length < 9) return (null, null, "Khung MBAP quá ngắn");
        if (((r[0] << 8) | r[1]) != transactionId) return (null, null, "Sai transaction id");
        if (r[2] != 0 || r[3] != 0) return (null, null, "Protocol id khác 0");
        if (((r[4] << 8) | r[5]) != r.Length - 6) return (null, null, "Sai độ dài MBAP");
        if (r[6] != unit) return (null, null, $"Sai unit id {r[6]}");
        if (r[7] == 0x83) return (null, r[8], $"Modbus exception {r[8]}");
        if (r[7] != 0x03) return (null, null, $"Sai mã hàm {r[7]}");
        if (r[8] != count * 2 || r.Length != 9 + count * 2) return (null, null, "Sai số byte dữ liệu");
        return (Words(r.Slice(9, count * 2)), null, null);
    }

    private static ushort[] Words(ReadOnlySpan<byte> b)
    {
        var w = new ushort[b.Length / 2];
        for (var i = 0; i < w.Length; i++) w[i] = (ushort)((b[2 * i] << 8) | b[2 * i + 1]);
        return w;
    }
}

/// <summary>Modbus RTU qua cổng nối tiếp (USB-RS485). Tham số lấy từ cấu hình đã xác minh – không mặc định.</summary>
public sealed class ModbusRtuTransport(string port, int baud, Parity parity, StopBits stopBits, int timeoutMs) : IModbusTransport
{
    private SerialPort? _sp;

    public async Task<ModbusRead> ReadHoldingAsync(byte unit, ushort start, ushort count, CancellationToken ct)
    {
        var req = ModbusFrames.RtuReadHolding(unit, start, count);
        try
        {
            _sp ??= Open();
            _sp.DiscardInBuffer();
            _sp.Write(req, 0, req.Length);
            var expected = 5 + count * 2;
            var buf = new List<byte>(expected);
            var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (DateTime.UtcNow < deadline)
            {
                ct.ThrowIfCancellationRequested();
                var n = _sp.BytesToRead;
                if (n > 0) { var tmp = new byte[n]; _sp.Read(tmp, 0, n); buf.AddRange(tmp); }
                if (buf.Count >= expected || (buf.Count >= 5 && buf[1] == 0x83)) break;
                await Task.Delay(10, ct);
            }
            var resp = buf.ToArray();
            if (resp.Length == 0) return new(null, req, resp, null, "Hết thời gian chờ (timeout)");
            var (regs, ex, err) = ModbusFrames.ParseRtu(resp, unit, count);
            return new(regs, req, resp, ex, err);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or TimeoutException)
        {
            _sp?.Dispose(); _sp = null; // cắm lại USB → mở lại ở lần sau
            return new(null, req, [], null, e.Message);
        }
    }

    private SerialPort Open()
    {
        var sp = new SerialPort(port, baud, parity, 8, stopBits) { ReadTimeout = timeoutMs, WriteTimeout = timeoutMs };
        sp.Open();
        return sp;
    }

    public ValueTask DisposeAsync() { _sp?.Dispose(); return ValueTask.CompletedTask; }
}

/// <summary>Modbus TCP (MBAP) – qua Seneca Z-KEY trong LAN/VPN. Không mở ra Internet (SENECA-SRS-40/61).</summary>
public sealed class ModbusTcpTransport(string host, int port, int timeoutMs) : IModbusTransport
{
    private TcpClient? _tcp;
    private ushort _tid;

    public async Task<ModbusRead> ReadHoldingAsync(byte unit, ushort start, ushort count, CancellationToken ct)
    {
        var tid = ++_tid;
        var req = ModbusFrames.TcpReadHolding(tid, unit, start, count);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeoutMs);
        try
        {
            if (_tcp is null) { _tcp = new TcpClient { NoDelay = true }; await _tcp.ConnectAsync(host, port, cts.Token); }
            var s = _tcp.GetStream();
            await s.WriteAsync(req, cts.Token);
            var head = new byte[6];
            await s.ReadExactlyAsync(head, cts.Token); // luồng TCP có thể phân mảnh – đọc đủ theo độ dài MBAP
            var len = (head[4] << 8) | head[5];
            if (len is < 2 or > 260) { Reset(); return new(null, req, head, null, "Độ dài MBAP bất thường"); }
            var rest = new byte[len];
            await s.ReadExactlyAsync(rest, cts.Token);
            var resp = head.Concat(rest).ToArray();
            var (regs, ex, err) = ModbusFrames.ParseTcp(resp, tid, unit, count);
            if (err is not null && ex is null) Reset();
            return new(regs, req, resp, ex, err);
        }
        catch (Exception e) when (e is SocketException or IOException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            Reset();
            return new(null, req, [], null, e is OperationCanceledException ? "Hết thời gian chờ (timeout)" : e.Message);
        }
    }

    private void Reset() { _tcp?.Dispose(); _tcp = null; }
    public ValueTask DisposeAsync() { Reset(); return ValueTask.CompletedTask; }
}
