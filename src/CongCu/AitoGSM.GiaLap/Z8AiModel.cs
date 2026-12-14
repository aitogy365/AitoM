using System.Globalization;

namespace AitoMonitoring.GiaLap;

/// <summary>
/// Kịch bản lỗi có chủ đích (thiết kế Phase 1 đã duyệt 26/11/2026). Thời điểm tính từ lúc bắt đầu chạy; với 8 giờ:
/// giờ thứ 2 cảm biến 5 vượt ngưỡng 30 phút, giờ thứ 4 Z-8AI số 3 không trả lời 15 phút, giờ thứ 6 cảm biến 11 tụt &lt; 3,6 mA (đứt dây) 10 phút.
/// Chạy ngắn hơn (thử nhanh): giữ tỉ lệ theo thời lượng, mỗi sự kiện tối thiểu 10 phút để chắc chắn có ít nhất một lần đo 5 phút rơi vào.
/// </summary>
public sealed record Scenario(DateTimeOffset Start, TimeSpan Duration, TimeSpan AlarmAt, TimeSpan AlarmFor, TimeSpan OfflineAt, TimeSpan OfflineFor,
    TimeSpan LossAt, TimeSpan LossFor, int AlarmSensor = 5, int OfflineUnit = 3, int LossSensor = 11, int Seed = 20261126)
{
    public DateTimeOffset End => Start + Duration;

    public static Scenario For(DateTimeOffset start, TimeSpan duration)
    {
        TimeSpan Part(double hoursOf8, double minMinutes = 0) =>
            TimeSpan.FromTicks(Math.Max((long)(duration.Ticks * hoursOf8 / 8.0), TimeSpan.FromMinutes(minMinutes).Ticks));
        return new(start, duration, Part(2), Part(0.5, 10), Part(4), Part(0.25, 10), Part(6), Part(10.0 / 60, 10));
    }

    public bool InAlarm(int sensor, DateTimeOffset t) => sensor == AlarmSensor && t >= Start + AlarmAt && t < Start + AlarmAt + AlarmFor;
    public bool UnitOffline(int unit, DateTimeOffset t) => unit == OfflineUnit && t >= Start + OfflineAt && t < Start + OfflineAt + OfflineFor;
    public bool InLoss(int sensor, DateTimeOffset t) => sensor == LossSensor && t >= Start + LossAt && t < Start + LossAt + LossFor;
}

/// <summary>
/// 4 bộ Seneca Z-8AI ảo (địa chỉ 1–4), 30 kênh dòng 4–20 mA (8 + 8 + 8 + 6). Thanh ghi đúng vùng adapter đọc (MI00259-3-EN, R02):
/// 0–1 định danh/trạng thái · 2–9 giá trị chuẩn hóa N (int16) · 11–12 địa chỉ/tốc độ · 13–60 thang đo 6 thanh ghi/kênh · 61–62 firmware/lỗi.
/// Thang kênh dòng: ESS = 4000 µA, EES = 20000 µA, NSS = 0, NES = 30000 → E = 4000 + N·16000/30000 µA (công thức adapter).
/// </summary>
public static class Z8AiModel
{
    public const int Units = 4, Sensors = 30, ChannelsPerUnit = 8;
    public const short Ess = 4000, Ees = 20000, Nss = 0, Nes = 30000;
    public const ushort FlagsCurrentEnabled = 0x81, FlagsDisabled = 0x00;
    public const double AlarmMilliamp = 19.2;   // 9,5 m với thang 0–10 m → vượt ngưỡng đỏ 9 m
    public const double LossMilliamp = 3.5;     // < 3,6 mA (90 % của 4 mA) → adapter đánh dấu mất tín hiệu

    public static (int Unit, int Channel) Place(int sensor) => ((sensor - 1) / ChannelsPerUnit + 1, (sensor - 1) % ChannelsPerUnit + 1);
    public static int? SensorAt(int unit, int channel) { var s = (unit - 1) * ChannelsPerUnit + channel; return unit is >= 1 and <= Units && channel is >= 1 and <= 8 && s <= Sensors ? s : null; }
    public static string Name(int sensor) => $"MN-{sensor:00}";

    /// <summary>Dòng điện (mA) "thật" của cảm biến tại thời điểm t: nền + trôi chậm chu kỳ 6 giờ + nhiễu nhỏ tất định (cùng hạt giống → cùng kết quả).</summary>
    public static double Milliamp(Scenario sc, int sensor, DateTimeOffset t)
    {
        if (sc.InLoss(sensor, t)) return LossMilliamp;
        var slot = t.ToUnixTimeSeconds() / 60;
        var noise = (Hash01(sc.Seed, sensor, slot) - 0.5) * 0.04;
        if (sc.InAlarm(sensor, t)) return AlarmMilliamp + noise;
        var baseMa = 6 + (sensor - 1) % 10 * 1.2;
        var drift = 0.3 * Math.Sin(2 * Math.PI * (t - sc.Start).TotalHours / 6 + sensor);
        return Math.Clamp(baseMa + drift + noise, 4.0, 20.0);
    }

    /// <summary>mA → giá trị chuẩn hóa N mà Z-8AI trả về (làm tròn như thiết bị), và mA mà máy thu thập sẽ tính lại từ N.</summary>
    public static (short N, double Milliamp) Encode(double milliamp)
    {
        var n = (short)Math.Round((milliamp * 1000 - Ess) * (Nes - Nss) / (Ees - Ess) + Nss, MidpointRounding.AwayFromZero);
        return (n, Decode(n));
    }
    public static double Decode(short n) => (Ess + (double)(n - Nss) * (Ees - Ess) / (Nes - Nss)) / 1000.0;

    /// <summary>Bảng thanh ghi của một bộ (giá trị đo tính tại thời điểm t).</summary>
    public static ushort[] Registers(Scenario sc, int unit, DateTimeOffset t, out List<(int Sensor, int Channel, short N, double Milliamp)> values)
    {
        var r = new ushort[63];
        r[0] = (ushort)(0x0100 + unit); r[1] = 0;                 // MachineID giả, trạng thái OK
        r[11] = (ushort)((unit << 8) | 0); r[12] = 0x0600;        // địa chỉ/parity, baud/delay (chỉ để hiển thị)
        r[61] = 0x0102; r[62] = 0;                               // firmware 1.02, không lỗi
        values = [];
        for (var ch = 1; ch <= 8; ch++)
        {
            var b = 13 + 6 * (ch - 1);
            var s = SensorAt(unit, ch);
            r[b] = unchecked((ushort)Ess); r[b + 1] = unchecked((ushort)Ees); r[b + 2] = unchecked((ushort)Nss); r[b + 3] = unchecked((ushort)Nes);
            r[b + 5] = s is null ? FlagsDisabled : FlagsCurrentEnabled;
            if (s is not { } sensor) continue;
            var (n, ma) = Encode(Milliamp(sc, sensor, t));
            r[2 + ch - 1] = unchecked((ushort)n);
            values.Add((sensor, ch, n, ma));
        }
        return r;
    }

    private static double Hash01(int seed, int sensor, long slot)
    {
        unchecked
        {
            ulong h = 1469598103934665603UL;
            foreach (var v in new[] { (ulong)seed, (ulong)sensor, (ulong)slot }) { h ^= v; h *= 1099511628211UL; h ^= h >> 29; }
            return (h % 1_000_000UL) / 1_000_000.0;
        }
    }

    public static string Iso(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
}
