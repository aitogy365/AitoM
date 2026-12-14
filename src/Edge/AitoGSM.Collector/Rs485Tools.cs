using System.Globalization;
using System.IO.Ports;
using AitoMonitoring.Collector.Core.Adapters.Seneca;
using AitoMonitoring.Collector.Core.Comm;
using AitoMonitoring.Collector.Core.Modbus;

namespace AitoMonitoring.Collector;

/// <summary>
/// Công cụ kiểm tra RS485 tại máy trạm (COMM-RS485-R01 §V) – chạy độc lập, KHÔNG cần máy chủ/token, KHÔNG ghi thiết bị (chỉ FC03):
///   aito-collector cong-com                       – liệt kê cổng COM và trạng thái (rảnh / đang bị phần mềm khác giữ)
///   aito-collector quet-rs485 --port COM4 [...]   – dò baud/parity/địa chỉ slave bằng cách đọc 40001 (MachineID)
///   aito-collector kiem-tra-rs485 --port COM4 --baud 38400 --parity None --stop 1 --unit 1 [--kenh 1,2,3,4,5] [--lan 3] [--chu-ky 5]
/// Dùng chung tầng cổng nối tiếp + Modbus RTU + phiên đọc Z-8AI của dịch vụ (không viết trùng).
/// </summary>
public static class Rs485Tools
{
    public static readonly string[] Commands = ["cong-com", "quet-rs485", "kiem-tra-rs485", "doc-thanh-ghi"];

    public static async Task<int> RunAsync(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var opt = Parse(args.Skip(1).ToArray());
        try
        {
            return args[0] switch
            {
                "cong-com" => ListPorts(),
                "quet-rs485" => await ScanAsync(opt),
                "doc-thanh-ghi" => await ReadRegistersAsync(opt),
                _ => await TestAsync(opt),
            };
        }
        catch (ArgumentException ex) { Console.Error.WriteLine("Tham số sai: " + ex.Message); return 64; }
    }

    private static int ListPorts()
    {
        var ports = SerialPortManager.Shared.ListPorts(probe: true);
        if (ports.Count == 0) { Console.WriteLine("Không thấy cổng COM nào. Kiểm tra bộ chuyển USB–RS485 và driver (vd. CH340/FTDI/CP210x)."); return 2; }
        Console.WriteLine("Cổng    Trạng thái         Ghi chú");
        foreach (var (p, st, detail) in ports)
            Console.WriteLine($"{p,-7} {Vi(st),-18} {detail}");
        return 0;
    }

    private static async Task<int> ScanAsync(Dictionary<string, string> o)
    {
        var port = Req(o, "port");
        var bauds = List(o, "baud", "4800,9600,19200,38400,57600,115200").Select(int.Parse).ToList();
        var parities = List(o, "parity", "None,Even,Odd").Select(p => SerialSettings.ParseParity(p) ?? throw new ArgumentException($"parity {p}")).ToList();
        var stops = List(o, "stop", "1").Select(s => SerialSettings.ParseStopBits(s) ?? throw new ArgumentException($"stop {s}")).ToList();
        var (u0, u1) = Range(o.GetValueOrDefault("unit", "1-10"));
        var timeout = int.Parse(o.GetValueOrDefault("timeout", "200"), CultureInfo.InvariantCulture);
        Console.WriteLine($"Quét {port}: baud [{string.Join(", ", bauds)}] × parity [{string.Join(", ", parities)}] × stop [{string.Join(", ", stops.Select(StopText))}] × slave {u0}–{u1}; chỉ đọc 40001 (FC03), timeout {timeout} ms.");
        var found = 0;
        foreach (var baud in bauds)
        foreach (var parity in parities)
        foreach (var stop in stops)
        {
            var s = new SerialSettings(port, baud, 8, parity, stop);
            await using var t = new ModbusRtuTransport(s, timeout);
            var heard = false;
            for (var u = u0; u <= u1; u++)
            {
                var r = await t.ReadHoldingAsync((byte)u, SenecaZ8AiAdapter.RegIdentity, 2, CancellationToken.None);
                if (r.Code is CommCodes.PortNotFound or CommCodes.PortInUse or CommCodes.SettingsConflict) { Console.WriteLine($"✗ {Vi(r.Code)}: {r.Error}"); return 2; }
                if (r.Ok)
                {
                    found++;
                    Console.WriteLine($"✓ PHẢN HỒI: {s} slave {u} – MachineID 0x{r.Registers![0]:X4}, Status 0x{r.Registers[1]:X4} ({r.ElapsedMs} ms)");
                }
                else if (r.Response.Length > 0 && !heard)
                {
                    heard = true; // có byte về nhưng sai khung → baud/parity gần đúng hoặc nhiễu
                    Console.WriteLine($"· {s} slave {u}: có tín hiệu nhưng {Vi(r.Code)} ({Convert.ToHexString(r.Response)})");
                }
            }
        }
        Console.WriteLine(found == 0
            ? "Không thiết bị nào phản hồi. Kiểm tra: nguồn Z-8AI, dây A/B (thử đảo), GND chung, điện trở đầu cuối, cổng COM đúng, DIP switch tốc độ/địa chỉ trên thiết bị."
            : $"Tìm thấy {found} phản hồi. Ghi lại đúng tham số trên vào Menu 05 › Trạm & Thiết bị › Kết nối.");
        return found == 0 ? 2 : 0;
    }

    private static async Task<int> TestAsync(Dictionary<string, string> o)
    {
        var parity = SerialSettings.ParseParity(Req(o, "parity")) ?? throw new ArgumentException("parity None/Even/Odd");
        var stop = SerialSettings.ParseStopBits(Req(o, "stop")) ?? throw new ArgumentException("stop 1/2");
        var s = new SerialSettings(Req(o, "port"), int.Parse(Req(o, "baud"), CultureInfo.InvariantCulture), int.Parse(o.GetValueOrDefault("data", "8"), CultureInfo.InvariantCulture), parity, stop);
        if (s.Validate() is { } err) throw new ArgumentException(err);
        var unit = byte.Parse(Req(o, "unit"), CultureInfo.InvariantCulture);
        var timeout = int.Parse(o.GetValueOrDefault("timeout", "500"), CultureInfo.InvariantCulture);
        HashSet<string>? used = o.TryGetValue("kenh", out var k) ? k.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet() : null;
        var rounds = int.Parse(o.GetValueOrDefault("lan", "1"), CultureInfo.InvariantCulture);
        var every = int.Parse(o.GetValueOrDefault("chu-ky", "5"), CultureInfo.InvariantCulture);

        await using var t = new ModbusRtuTransport(s, timeout);
        var ok = 0;
        for (var i = 1; i <= rounds; i++)
        {
            Console.WriteLine($"\n== Lần {i}/{rounds} · {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz} · {s} · slave {unit} (chỉ đọc FC03)");
            var ss = await SenecaZ8AiAdapter.ReadSessionAsync(t, unit, CancellationToken.None);
            if (!ss.Complete)
            {
                Console.WriteLine($"✗ {Vi(ss.ErrorCode)}: {ss.Error}");
                foreach (var p in SerialPortManager.Shared.Snapshot()) if (p.NextRetryAt is { } nr) Console.WriteLine($"  Cổng {p.Port}: thử mở lại sau {nr.ToLocalTime():HH:mm:ss} (lần lỗi liên tiếp {p.ConsecutiveFailures})");
            }
            else
            {
                ok++;
                var id = ss.Identity!; var fw = ss.Firmware!;
                Console.WriteLine($"✓ Kết nối được ({ss.LastElapsedMs} ms/lần đọc cuối)");
                Console.WriteLine($"  40001 MachineID 0x{id[0]:X4} · 40002 Status 0x{id[1]:X4}{((id[1] & 0xE000) != 0 ? " (CÓ BIT LỖI)" : "")} · 40062 FW 0x{fw[0]:X4} · 40063 Errors 0x{fw[1]:X4}{(fw[1] != 0 ? " (≠ 0)" : "")}");
                if (ss.Comm is { } c) Console.WriteLine($"  40012 Address/Parity 0x{c[0]:X4} · 40013 Baud/Delay 0x{c[1]:X4} (giá trị gốc – đối chiếu sổ tay MI00259)");
                Console.WriteLine("  Kênh Loại  N(raw)   E(điện)        ESS/EES        NSS/NES      Trạng thái");
                foreach (var ch in ss.Channels())
                {
                    var n = SenecaScale.ToInt16(ss.Data![ch.Channel - 1]);
                    var e = SenecaScale.Electrical(n, ch.Ess, ch.Ees, ch.Nss, ch.Nes);
                    var state = ChannelStates.Classify(ch, n, e, used?.Contains(ch.Channel.ToString(CultureInfo.InvariantCulture)));
                    var u = ch.IsCurrent ? "µA" : "mV";
                    Console.WriteLine($"  {ch.Channel,-4} {(ch.IsCurrent ? "dòng" : "áp"),-5} {n,7}  {(e is null ? "—" : $"{e.Value:0.###} {u}"),-14} {ch.Ess,6}/{ch.Ees,-7} {ch.Nss,6}/{ch.Nes,-6} {Vi(state)}");
                }
            }
            if (i < rounds) await Task.Delay(TimeSpan.FromSeconds(every));
        }
        Console.WriteLine($"\nKết quả: {ok}/{rounds} lần đọc đủ. Không ghi thanh ghi nào vào thiết bị.");
        return ok == rounds ? 0 : 2;
    }

    /// <summary>Chẩn đoán: đọc Holding Registers (FC03) theo số 4xxxx, in hex + số nguyên có dấu. --step chia khối nhỏ. CHỈ ĐỌC.</summary>
    private static async Task<int> ReadRegistersAsync(Dictionary<string, string> o)
    {
        var parity = SerialSettings.ParseParity(Req(o, "parity")) ?? throw new ArgumentException("parity None/Even/Odd");
        var stop = SerialSettings.ParseStopBits(Req(o, "stop")) ?? throw new ArgumentException("stop 1/2");
        var s = new SerialSettings(Req(o, "port"), int.Parse(Req(o, "baud"), CultureInfo.InvariantCulture), 8, parity, stop);
        var unit = byte.Parse(Req(o, "unit"), CultureInfo.InvariantCulture);
        var start = int.Parse(Req(o, "start"), CultureInfo.InvariantCulture);
        var count = int.Parse(o.GetValueOrDefault("count", "1"), CultureInfo.InvariantCulture);
        var step = int.Parse(o.GetValueOrDefault("step", count.ToString(CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture);
        if (start is < 40001 or > 49999 || count is < 1 or > 125 || step is < 1 or > 125) throw new ArgumentException("start 40001–49999, count/step 1–125");
        await using var t = new ModbusRtuTransport(s, int.Parse(o.GetValueOrDefault("timeout", "500"), CultureInfo.InvariantCulture));
        var bad = 0;
        for (var a = start; a < start + count; a += step)
        {
            var n = Math.Min(step, start + count - a);
            var r = await t.ReadHoldingAsync(unit, (ushort)(a - 40001), (ushort)n, CancellationToken.None);
            if (!r.Ok) { bad++; Console.WriteLine($"{a}–{a + n - 1}: ✗ {Vi(r.Code)} {r.Error}"); continue; }
            for (var i = 0; i < n; i++)
                Console.WriteLine($"{a + i}: 0x{r.Registers![i]:X4}  {SenecaScale.ToInt16(r.Registers[i]),7}");
        }
        return bad == 0 ? 0 : 2;
    }

    // ---------------------------------------------------------------- tiện ích
    private static string Vi(string? code) => code switch
    {
        "FREE" => "Rảnh", "PRESENT" => "Có", "OPEN_BY_COLLECTOR" => "Collector đang dùng",
        CommCodes.PortNotFound => "Không có cổng", CommCodes.PortInUse => "Đang bị phần mềm khác giữ", CommCodes.PortDisconnected => "Mất kết nối cổng (rút USB?)",
        CommCodes.ReconnectWait => "Đang chờ thử mở lại", CommCodes.SettingsConflict => "Xung đột tham số", CommCodes.Timeout => "Không phản hồi (timeout)",
        CommCodes.PartialFrame => "Phản hồi thiếu byte", CommCodes.CrcError => "Sai CRC", CommCodes.WrongSlave => "Sai địa chỉ slave",
        CommCodes.BadFrame => "Khung sai", CommCodes.ModbusException => "Thiết bị báo lỗi Modbus", CommCodes.IoError => "Lỗi I/O",
        ChannelStates.Ok => "Đang dùng – hợp lệ", ChannelStates.DisabledInDevice => "Tắt trong thiết bị", ChannelStates.NotUsed => "Chưa sử dụng (không gán cảm biến)",
        ChannelStates.InvalidScale => "Thang đo không hợp lệ", ChannelStates.OutOfRange => "Vượt dải đo", ChannelStates.SignalLoss => "MẤT TÍN HIỆU (dòng dưới mức sống)",
        ChannelStates.UnknownMapping => "Bật – chưa khai báo có dùng (--kenh)",
        _ => code ?? "—",
    };

    private static string StopText(StopBits s) => s == StopBits.Two ? "2" : s == StopBits.OnePointFive ? "1.5" : "1";

    private static Dictionary<string, string> Parse(string[] a)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < a.Length; i++)
        {
            if (!a[i].StartsWith("--", StringComparison.Ordinal)) throw new ArgumentException($"không hiểu '{a[i]}'");
            d[a[i][2..]] = i + 1 < a.Length && !a[i + 1].StartsWith("--", StringComparison.Ordinal) ? a[++i] : "true";
        }
        return d;
    }

    private static string Req(Dictionary<string, string> o, string k) => o.TryGetValue(k, out var v) && v.Length > 0 ? v : throw new ArgumentException($"thiếu --{k}");
    private static IEnumerable<string> List(Dictionary<string, string> o, string k, string def) => o.GetValueOrDefault(k, def).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static (int, int) Range(string s)
    {
        var p = s.Split('-');
        var a = int.Parse(p[0], CultureInfo.InvariantCulture); var b = p.Length > 1 ? int.Parse(p[1], CultureInfo.InvariantCulture) : a;
        if (a < 1 || b > 247 || a > b) throw new ArgumentException("slave 1–247");
        return (a, b);
    }
}
