using System.IO.Ports;

namespace AitoMonitoring.Collector.Core.Comm;

/// <summary>
/// Tầng CỔNG NỐI TIẾP dùng chung của AitoMonitoring (COMM-RS485-R01). Tách ba tầng:
///   (1) vật lý RS485 – dây A/B, điện trở đầu cuối, bias: do phần cứng/bộ chuyển USB–RS485 đảm nhận, phần mềm không điều khiển;
///   (2) cổng nối tiếp – mở/đóng cổng COM, baud/data bits/parity/stop bits, chia sẻ một cổng cho nhiều thiết bị cùng bus, tự kết nối lại;
///   (3) giao thức – Modbus RTU (<see cref="Modbus.ModbusRtuTransport"/>) hoặc giao thức khác của hãng dùng lại tầng (2).
/// RS485 KHÔNG mặc định là Modbus: tầng (2) không biết gì về Modbus.
/// </summary>
public sealed record SerialSettings(string Port, int BaudRate, int DataBits, Parity Parity, StopBits StopBits)
{
    public static readonly int[] StandardBaudRates = [1200, 2400, 4800, 9600, 14400, 19200, 38400, 57600, 115200];

    /// <summary>Kiểm tham số tầng cổng nối tiếp (chung mọi giao thức). Trả null nếu hợp lệ.</summary>
    public string? Validate()
    {
        if (string.IsNullOrWhiteSpace(Port) || Port.Length > 64) return "Thiếu tên cổng (vd. COM4 hoặc /dev/ttyUSB0)";
        if (BaudRate is < 300 or > 921600) return "Baud rate 300–921600";
        if (DataBits is < 5 or > 8) return "Data bits 5–8";
        if (StopBits is StopBits.None) return "Stop bits phải là 1, 1.5 hoặc 2";
        return null;
    }

    public override string ToString() => $"{Port} {BaudRate} {DataBits}{Parity.ToString()[0]}{(StopBits == StopBits.Two ? 2 : StopBits == StopBits.OnePointFive ? 1.5 : 1)}";

    public static Parity? ParseParity(string? s) => s?.Trim().ToUpperInvariant() switch
    {
        "NONE" or "N" => Parity.None, "EVEN" or "E" => Parity.Even, "ODD" or "O" => Parity.Odd, _ => null,
    };

    public static StopBits? ParseStopBits(string? s) => s?.Trim() switch
    {
        "1" => StopBits.One, "2" => StopBits.Two, "1.5" => StopBits.OnePointFive, _ => null,
    };
}

/// <summary>Mã lỗi truyền thông phân loại (để Menu 05 hiển thị nguyên nhân, không gộp chung "lỗi").</summary>
public static class CommCodes
{
    public const string PortNotFound = "PORT_NOT_FOUND";       // không có cổng COM đó trên máy
    public const string PortInUse = "PORT_IN_USE";             // phần mềm khác đang mở cổng
    public const string PortDisconnected = "PORT_DISCONNECTED"; // đang dùng thì mất (rút USB)
    public const string ReconnectWait = "RECONNECT_WAIT";      // đang chờ đến lượt thử mở lại (backoff)
    public const string SettingsConflict = "SETTINGS_CONFLICT"; // hai thiết bị cùng cổng nhưng khác baud/parity
    public const string Timeout = "TIMEOUT";                   // không phản hồi (sai baud/parity/slave hoặc thiết bị tắt)
    public const string PartialFrame = "PARTIAL_FRAME";        // phản hồi thiếu byte
    public const string CrcError = "CRC_ERROR";
    public const string WrongSlave = "WRONG_SLAVE";
    public const string BadFrame = "BAD_FRAME";
    public const string ModbusException = "MODBUS_EXCEPTION";
    public const string IoError = "IO_ERROR";
}

public sealed class SerialCommException(string code, string message, Exception? inner = null) : Exception(message, inner)
{
    public string Code { get; } = code;
}

/// <summary>Trạng thái một cổng do collector quản lý (đưa vào heartbeat → Menu 05).</summary>
public sealed record SerialPortState(string Port, string Settings, bool IsOpen, int Users, string? LastErrorCode, string? LastError, DateTimeOffset? LastOpenedAt,
    DateTimeOffset? NextRetryAt, int ConsecutiveFailures);

/// <summary>
/// Quản lý cổng nối tiếp trong một tiến trình collector:
/// - MỖI cổng COM chỉ mở MỘT lần dù nhiều thiết bị cùng bus RS485 (không mở trùng cổng); giao dịch tuần tự qua khóa (bus bán song công);
/// - hai thiết bị cùng cổng nhưng khác tham số → SETTINGS_CONFLICT (không âm thầm đổi tham số của thiết bị kia);
/// - lỗi I/O (rút USB) → đóng cổng, thử mở lại có kiểm soát theo backoff 1 s → 2 s → … ≤ 30 s (không vòng lặp nóng);
/// - mọi thao tác I/O chạy trên luồng nền với thời gian chờ → không treo luồng gọi.
/// </summary>
public sealed class SerialPortManager(TimeProvider clock)
{
    public static SerialPortManager Shared { get; } = new(TimeProvider.System);
    public static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(30);

    private sealed class Entry(SerialSettings settings)
    {
        public SerialSettings Settings { get; } = settings;
        public SemaphoreSlim Gate { get; } = new(1, 1);
        public SerialPort? Port;
        public int Users;
        public string? LastErrorCode, LastError;
        public DateTimeOffset? LastOpenedAt, NextRetryAt;
        public int Failures;
    }

    private readonly Dictionary<string, Entry> _ports = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _lock = new();

    /// <summary>Đăng ký dùng cổng. Ném SETTINGS_CONFLICT nếu cổng đã được thiết bị khác dùng với tham số khác.</summary>
    public SerialLease Acquire(SerialSettings s)
    {
        if (s.Validate() is { } err) throw new SerialCommException(CommCodes.SettingsConflict, err);
        lock (_lock)
        {
            if (_ports.TryGetValue(s.Port, out var e))
            {
                if (e.Settings != s with { Port = e.Settings.Port }) // tên cổng không phân biệt hoa thường
                    throw new SerialCommException(CommCodes.SettingsConflict, $"Cổng {s.Port} đang dùng {e.Settings} – thiết bị này yêu cầu {s}. Các thiết bị cùng bus RS485 phải cùng baud/parity.");
                e.Users++;
            }
            else _ports[s.Port] = e = new Entry(s) { Users = 1 };
            return new SerialLease(this, e.Settings);
        }
    }

    internal void Release(SerialSettings s)
    {
        Entry? close = null;
        lock (_lock)
        {
            if (_ports.TryGetValue(s.Port, out var e) && --e.Users <= 0) { _ports.Remove(s.Port); close = e; }
        }
        if (close is not null) { try { close.Port?.Dispose(); } catch (IOException) { } close.Port = null; }
    }

    /// <summary>Chạy một giao dịch độc quyền trên cổng (mở nếu cần, tôn trọng backoff, phân loại lỗi, đóng cổng khi lỗi I/O).</summary>
    internal async Task<T> ExecuteAsync<T>(SerialSettings s, Func<SerialPort, CancellationToken, Task<T>> op, CancellationToken ct)
    {
        Entry e;
        lock (_lock) e = _ports.TryGetValue(s.Port, out var x) ? x : throw new InvalidOperationException($"Cổng {s.Port} chưa được đăng ký");
        await e.Gate.WaitAsync(ct);
        try
        {
            if (e.Port is not { IsOpen: true })
            {
                if (e.NextRetryAt is { } next && clock.GetUtcNow() < next)
                    throw new SerialCommException(CommCodes.ReconnectWait, $"Chờ thử mở lại {s.Port} lúc {next:HH:mm:ss} UTC (lỗi trước: {e.LastError})");
                try
                {
                    e.Port = await Task.Run(() => Open(s), ct);
                    e.LastOpenedAt = clock.GetUtcNow(); e.Failures = 0; e.NextRetryAt = null; e.LastErrorCode = null; e.LastError = null;
                }
                catch (SerialCommException ex) { Fail(e, ex); throw; }
            }
            try { return await op(e.Port!, ct); }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
            {
                // Mất cổng giữa chừng (rút USB–RS485) → đóng, chờ backoff rồi mở lại.
                var sce = new SerialCommException(CommCodes.PortDisconnected, $"Mất kết nối cổng {s.Port}: {ex.Message}", ex);
                try { e.Port?.Dispose(); } catch (IOException) { }
                e.Port = null;
                Fail(e, sce);
                throw sce;
            }
        }
        finally { e.Gate.Release(); }
    }

    private void Fail(Entry e, SerialCommException ex)
    {
        e.Failures++;
        e.LastErrorCode = ex.Code; e.LastError = ex.Message;
        var wait = TimeSpan.FromSeconds(Math.Min(MaxBackoff.TotalSeconds, Math.Pow(2, Math.Min(e.Failures - 1, 5))));
        e.NextRetryAt = clock.GetUtcNow() + wait;
    }

    /// <summary>Mở cổng; phân loại: không có cổng / đang bị phần mềm khác giữ / lỗi khác.</summary>
    public static SerialPort Open(SerialSettings s)
    {
        if (OperatingSystem.IsWindows() && !SerialPort.GetPortNames().Contains(s.Port, StringComparer.OrdinalIgnoreCase))
            throw new SerialCommException(CommCodes.PortNotFound, $"Không có cổng {s.Port} trên máy (các cổng hiện có: {string.Join(", ", SerialPort.GetPortNames())})");
        // Linux: mở đường dẫn không tồn tại báo "không có quyền" → kiểm tồn tại trước để không nhầm thành PORT_IN_USE.
        if (!OperatingSystem.IsWindows() && !File.Exists(s.Port))
            throw new SerialCommException(CommCodes.PortNotFound, $"Không có cổng {s.Port} trên máy");
        var sp = new SerialPort(s.Port, s.BaudRate, s.Parity, s.DataBits, s.StopBits) { ReadTimeout = 500, WriteTimeout = 500, Handshake = Handshake.None };
        try { sp.Open(); return sp; }
        catch (UnauthorizedAccessException ex) { sp.Dispose(); throw new SerialCommException(CommCodes.PortInUse, $"Cổng {s.Port} đang bị phần mềm khác sử dụng hoặc không có quyền", ex); }
        catch (FileNotFoundException ex) { sp.Dispose(); throw new SerialCommException(CommCodes.PortNotFound, $"Không có cổng {s.Port}", ex); }
        catch (IOException ex) { sp.Dispose(); throw new SerialCommException(CommCodes.IoError, $"Không mở được {s.Port}: {ex.Message}", ex); }
        catch (ArgumentException ex) { sp.Dispose(); throw new SerialCommException(CommCodes.PortNotFound, $"Tên cổng không hợp lệ {s.Port}: {ex.Message}", ex); }
    }

    public IReadOnlyList<SerialPortState> Snapshot()
    {
        lock (_lock)
            return _ports.Values.Select(e => new SerialPortState(e.Settings.Port, e.Settings.ToString(), e.Port?.IsOpen == true, e.Users, e.LastErrorCode, e.LastError,
                e.LastOpenedAt, e.NextRetryAt, e.Failures)).ToList();
    }

    /// <summary>
    /// Liệt kê cổng COM của máy. probe = true: thử mở rồi đóng ngay để biết cổng rảnh hay đang bị phần mềm khác giữ (không gửi byte nào).
    /// Cổng đang do chính collector giữ thì báo OPEN_BY_COLLECTOR, không thử mở lại.
    /// </summary>
    public IReadOnlyList<(string Port, string State, string? Detail)> ListPorts(bool probe)
    {
        HashSet<string> mine;
        lock (_lock) mine = _ports.Values.Where(e => e.Port?.IsOpen == true).Select(e => e.Settings.Port).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var list = new List<(string, string, string?)>();
        foreach (var p in SerialPort.GetPortNames().Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase))
        {
            if (mine.Contains(p)) { list.Add((p, "OPEN_BY_COLLECTOR", null)); continue; }
            if (!probe) { list.Add((p, "PRESENT", null)); continue; }
            try { using var sp = Open(new SerialSettings(p, 9600, 8, Parity.None, StopBits.One)); list.Add((p, "FREE", null)); }
            catch (SerialCommException ex) { list.Add((p, ex.Code, ex.Message)); }
        }
        return list;
    }
}

/// <summary>Quyền dùng một cổng của một thiết bị. Dispose để trả cổng (cổng đóng khi không còn ai dùng).</summary>
public sealed class SerialLease(SerialPortManager manager, SerialSettings settings) : IAsyncDisposable
{
    public SerialSettings Settings { get; } = settings;
    private int _disposed;

    public Task<T> ExecuteAsync<T>(Func<SerialPort, CancellationToken, Task<T>> op, CancellationToken ct) => manager.ExecuteAsync(Settings, op, ct);

    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0) manager.Release(Settings);
        return ValueTask.CompletedTask;
    }
}
