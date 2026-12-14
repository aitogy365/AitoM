using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AitoMonitoring.Collector.Core.Clock;
using AitoMonitoring.Collector.Core.Modbus;
using AitoMonitoring.Contracts.Edge;

namespace AitoMonitoring.Collector.Core.Adapters;

/// <summary>Phiên TCP được phép gửi byte về thiết bị (chỉ dùng cho 2 lệnh đã duyệt – QĐ 25/11/2026).</summary>
public interface IReplySession
{
    Func<byte[], CancellationToken, Task>? Send { get; set; }
}

/// <summary>
/// Chính sách lệnh xuống datalogger (QĐ 25/11/2026 – chủ dự án mở CÓ KIỂM SOÁT đúng 2 lệnh: CHỈNH GIỜ và ĐẶT CHU KỲ ĐO; mọi lệnh SET khác vẫn khóa).
/// · Chỉ khi múi giờ đồng hồ thiết bị đã khai (không đoán) – thiếu thì không gửi lệnh nào.
/// · Chỉnh giờ khi |lệch| &gt; 5 s, tối đa 1 lần / giờ / thiết bị; tắt được bằng connectionConfig.clockSync = false.
/// · Chu kỳ đo = connectionConfig.pollSeconds; gửi lại tối đa 1 lần / giờ tới khi thiết bị xác nhận.
/// · Mỗi lệnh: lưu nguyên byte gửi đi (bằng chứng) + chẩn đoán DEVICE_COMMAND (lúc, thiết bị, lệnh, giá trị cũ/mới); phản hồi thiết bị cũng lưu nguyên.
/// </summary>
public static class DeviceCommandPolicy
{
    public static readonly TimeSpan SkewThreshold = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan MinGap = TimeSpan.FromHours(1);
    private static readonly ConcurrentDictionary<string, DateTimeOffset> LastSent = new();

    public static TimeZoneInfo? Zone(EdgeDevice dev) => MarkSchedule.Zone(dev.ClockTimezone);

    public static bool ClockSyncEnabled(EdgeDevice dev) =>
        !(dev.ConnectionConfig is { ValueKind: JsonValueKind.Object } c && c.TryGetProperty("clockSync", out var v)
          && (v.ValueKind == JsonValueKind.False || (v.ValueKind == JsonValueKind.String && string.Equals(v.GetString(), "false", StringComparison.OrdinalIgnoreCase))));

    public static int? DesiredInterval(EdgeDevice dev) =>
        dev.ConnectionConfig is { ValueKind: JsonValueKind.Object } c && c.TryGetProperty("pollSeconds", out var v) && v.TryGetInt32(out var s) && s > 0 ? s : null;

    /// <summary>Đã tới lúc được gửi lệnh <paramref name="kind"/> cho thiết bị chưa (giới hạn 1 lần / giờ); true thì ghi nhận lần gửi.</summary>
    public static bool TryClaim(string serial, string kind, DateTimeOffset now)
    {
        var key = serial + "|" + kind;
        if (LastSent.TryGetValue(key, out var last) && now - last < MinGap) return false;
        LastSent[key] = now;
        return true;
    }

    public static void Forget(string serial, string kind) => LastSent.TryRemove(serial + "|" + kind, out _);

    public static DateTime Local(DateTimeOffset utc, TimeZoneInfo zone) => TimeZoneInfo.ConvertTime(utc, zone).DateTime;

    public static DateTimeOffset Utc(DateTime local, TimeZoneInfo zone) =>
        new DateTimeOffset(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), zone.GetUtcOffset(DateTime.SpecifyKind(local, DateTimeKind.Unspecified))).ToUniversalTime();
}

/// <summary>
/// Bản tin chiều xuống SL651 (Geositer VW RTU): SOH | trạm 10 | trung tâm 2 | mật khẩu 4 | mã hàm 2 | "8"+độ dài 3 HEX | STX | thân | ENQ | CRC 4 HEX.
/// Thân = số thứ tự 4 HEX + giờ gửi yyMMddHHmmss (+ tham số). CRC16 như chiều lên – đã kiểm khớp ví dụ 4AH của hãng (1F9D).
/// </summary>
public static class Sl651Commands
{
    public const byte Enq = 0x05;

    public static byte[] Build(string station, string central, string password, string function, int serial, DateTime deviceLocal, string? parameters = null)
    {
        var body = serial.ToString("X4", CultureInfo.InvariantCulture) + deviceLocal.ToString("yyMMddHHmmss", CultureInfo.InvariantCulture) + (parameters ?? "");
        var head = station + central + password + function + "8" + body.Length.ToString("X3", CultureInfo.InvariantCulture);
        var bytes = new List<byte> { Geositer.Sl651Framer.Soh };
        bytes.AddRange(Encoding.ASCII.GetBytes(head));
        bytes.Add(Geositer.Sl651Framer.Stx);
        bytes.AddRange(Encoding.ASCII.GetBytes(body));
        bytes.Add(Enq);
        var crc = ModbusFrames.Crc16(bytes.ToArray());
        bytes.AddRange(Encoding.ASCII.GetBytes(crc.ToString("X4", CultureInfo.InvariantCulture)));
        return [.. bytes];
    }

    /// <summary>4AH – trung tâm đặt giờ trạm: giờ đặt chính là giờ gửi trong thân.</summary>
    public static byte[] SetTime(string station, string central, string password, int serial, DateTime deviceLocal) =>
        Build(station, central, password, "4A", serial, deviceLocal);

    /// <summary>42H – sửa tham số vận hành: 23H = chu kỳ lấy mẫu (giây, 60–59940).</summary>
    public static byte[] SetSamplingInterval(string station, string central, string password, int serial, DateTime deviceLocal, int seconds)
    {
        if (seconds is < 60 or > 59940) throw new ArgumentOutOfRangeException(nameof(seconds), "Geositer: chu kỳ lấy mẫu 60–59940 giây.");
        return Build(station, central, password, "42", serial, deviceLocal, $"23 {seconds.ToString(CultureInfo.InvariantCulture)} ");
    }

    /// <summary>Giá trị tham số trong phản hồi 42H/43H (thân sau giờ gửi: "ST 0000000001 20 02 23 3600").</summary>
    public static string? Param(string body, string id)
    {
        var tok = (body.Length > 16 ? body[16..] : "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var i = tok.Length > 1 && tok[0] == "ST" ? 2 : 0; // bỏ "ST <địa chỉ trạm>", sau đó là các cặp mã–giá trị
        for (; i + 1 < tok.Length; i += 2) if (tok[i] == id) return tok[i + 1];
        return null;
    }
}

/// <summary>
/// Lệnh chiều xuống DCT20S V2.3.2: FE | seq u16 | product (0000 GET / 0001 SET) | trường TLV… | EF 04 định danh u32 | XOR (seq→hết dữ liệu) | 0D 0A.
/// Chỉ 2 lệnh: GET 0xE2 (đọc giờ thiết bị – chỉ đọc) và SET 0xE2 (chỉnh giờ). SET 0xE5 (chu kỳ) KHÔNG gửi: tài liệu hãng mâu thuẫn
/// (mô tả "32-bit mili giây" ↔ ví dụ 2 byte phút) – chờ hãng xác nhận.
/// </summary>
public static class Dct20sCommands
{
    public static byte[] GetTime(ushort seq, uint ident) => Frame(seq, 0x0000, [new(0xE2, [])], ident);

    public static byte[] SetTime(ushort seq, DateTime deviceLocal, uint ident)
    {
        var ms = deviceLocal.Millisecond;
        byte[] t = [(byte)(deviceLocal.Year - 2000), (byte)deviceLocal.Month, (byte)deviceLocal.Day, (byte)deviceLocal.Hour, (byte)deviceLocal.Minute,
            (byte)deviceLocal.Second, (byte)(ms >> 8), (byte)(ms & 0xFF)];
        return Frame(seq, 0x0001, [new(0xE2, t)], ident);
    }

    public static byte[] Frame(ushort seq, ushort product, IReadOnlyList<Huasi.Dct20sField> fields, uint ident)
    {
        var b = new List<byte> { 0xFE, (byte)(seq >> 8), (byte)seq, (byte)(product >> 8), (byte)product };
        foreach (var f in fields) { b.Add(f.Type); b.Add((byte)f.Data.Length); b.AddRange(f.Data); }
        b.AddRange([0xEF, 0x04, (byte)(ident >> 24), (byte)(ident >> 16), (byte)(ident >> 8), (byte)ident]);
        byte x = 0;
        for (var i = 1; i < b.Count; i++) x ^= b[i];
        b.Add(x); b.Add(0x0D); b.Add(0x0A);
        return [.. b];
    }

    public static uint? Ident(Huasi.Dct20sFrame f) =>
        f.Fields.FirstOrDefault(x => x.Type == 0xEF && x.Data.Length == 4) is { } e ? (uint)((e.Data[0] << 24) | (e.Data[1] << 16) | (e.Data[2] << 8) | e.Data[3]) : null;
}
