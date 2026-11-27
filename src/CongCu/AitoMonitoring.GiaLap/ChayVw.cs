using System.Globalization;
using System.Text;
using System.Text.Json;

namespace AitoMonitoring.GiaLap;

/// <summary>Chạy Phase 2: 10 datalogger dây rung ảo (5 VW-RTU + 5 DCT20S), mỗi giây một nhịp; ghi kich-ban.json, dap-an.csv, lenh.csv, nhat-ky.txt.</summary>
public static class ChayVw
{
    public static async Task<int> RunAsync(Options o, CancellationToken ct)
    {
        var clock = TimeProvider.System;
        var start = clock.GetUtcNow();
        var sc = new VwScenario(start, TimeSpan.FromHours(o.Hours));
        var (rtuPort, dctPort) = o.VwPorts;
        var dir = Path.Combine(o.Dir, "lan-chay-vw-" + start.ToLocalTime().ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, "kich-ban.json"), JsonSerializer.Serialize(Describe(sc, o, rtuPort, dctPort), new JsonSerializerOptions { WriteIndented = true }), ct);
        using var logFile = new StreamWriter(Path.Combine(dir, "nhat-ky.txt"), append: true, Encoding.UTF8) { AutoFlush = true };
        var log = new Tee(Console.Out, logFile);
        var answers = new VwAnswers(dir);
        answers.Init();
        var devices = Enumerable.Range(1, VwModel.Loggers)
            .Select(l => new VwDevice(l, sc, o.ModbusHost, VwModel.IsRtu(l) ? rtuPort : dctPort, clock, answers, log)).ToList();
        foreach (var d in devices) d.Init();
        string L(DateTimeOffset t) => t.ToLocalTime().ToString("dd/MM HH:mm", CultureInfo.InvariantCulture);
        log.WriteLine($"Giả lập 5 VW-RTU (cổng {rtuPort}) + 5 DCT20S (cổng {dctPort}) tại {o.ModbusHost} – {VwModel.Sensors.Count} cảm biến, {VwModel.Signals.Count} kênh – " +
            $"từ {L(sc.Start)} đến {L(sc.End)} ({o.Hours:0.##} giờ). Thư mục: {dir}");
        log.WriteLine($"Kịch bản: VW-RTU #{VwScenario.SkewLogger} lệch giờ +2' lúc {L(sc.SkewAt)} · {VwScenario.AlarmSensor} vượt ngưỡng {L(sc.Alarm.From)}–{L(sc.Alarm.To)} · " +
            $"DCT20S #{VwScenario.OutageLogger - VwModel.RtuCount} mất kết nối {L(sc.Outage.From)}–{L(sc.Outage.To)} · CRC hỏng (VW-RTU #{VwScenario.CrcLogger}) + gửi lặp " +
            $"(DCT20S #{VwScenario.DupLogger - VwModel.RtuCount}) từ {L(sc.FaultFramesAt)} · {VwScenario.LossSensor} đứt dây {L(sc.Loss.From)}–{L(sc.Loss.To)} · " +
            $"{VwScenario.TempFaultSensor} lỗi nhiệt điện trở {L(sc.TempFault.From)}–{L(sc.TempFault.To)} · {VwScenario.RampSensor} tăng dần {L(sc.Ramp.From)}–{L(sc.Ramp.To)}");
        log.WriteLine("Ctrl+C để dừng sớm. Không để máy ngủ. Máy thu thập Phase 2 phải đang chạy.");
        var nextSummary = start + TimeSpan.FromMinutes(5);
        try
        {
            while (clock.GetUtcNow() < sc.End + TimeSpan.FromSeconds(30))
            {
                foreach (var d in devices) await d.TickAsync(ct);
                if (clock.GetUtcNow() >= nextSummary)
                {
                    nextSummary += TimeSpan.FromMinutes(5);
                    log.WriteLine($"── {L(clock.GetUtcNow())}: {devices.Sum(d => d.Frames)} bản tin đã đo, {devices.Sum(d => d.Sent)} đã gửi, " +
                        $"còn {Math.Max(0, (sc.End - clock.GetUtcNow()).TotalMinutes):0} phút");
                }
                await Task.Delay(1000, ct);
            }
            // gửi nốt bản tin còn chờ (tối đa 2 phút)
            for (var i = 0; i < 120 && devices.Any(d => d.Pending > 0); i++)
            {
                foreach (var d in devices) await d.TickAsync(ct);
                await Task.Delay(1000, ct);
            }
        }
        catch (OperationCanceledException) { log.WriteLine("Dừng sớm theo yêu cầu."); }
        finally { foreach (var d in devices) await d.DisposeAsync(); }
        log.WriteLine($"Kết thúc: {devices.Sum(d => d.Frames)} bản tin đã đo, {devices.Sum(d => d.Sent)} đã gửi. " +
            "Chạy \"aito-gia-lap bao-cao\" sau khoảng 5 phút (máy thu thập gửi hết, máy chủ tính xong).");
        return 0;
    }

    private static object Describe(VwScenario sc, Options o, int rtuPort, int dctPort) => new
    {
        loai = RunKind.Vw, start = sc.Start, end = sc.End, hours = o.Hours, host = o.ModbusHost, rtuPort, dctPort, intervalSeconds = VwDevice.IntervalSeconds, seed = sc.Seed,
        skew = new { logger = VwModel.LoggerSerial(VwScenario.SkewLogger), at = sc.SkewAt, seconds = VwScenario.SkewAmount.TotalSeconds },
        alarm = new { sensor = VwScenario.AlarmSensor, from = sc.Alarm.From, to = sc.Alarm.To, value = 380 },
        outage = new { logger = VwModel.LoggerSerial(VwScenario.OutageLogger), from = sc.Outage.From, to = sc.Outage.To },
        faultFrames = new { at = sc.FaultFramesAt, crcLogger = VwModel.LoggerSerial(VwScenario.CrcLogger), dupLogger = VwModel.LoggerSerial(VwScenario.DupLogger) },
        loss = new { sensor = VwScenario.LossSensor, from = sc.Loss.From, to = sc.Loss.To },
        tempFault = new { sensor = VwScenario.TempFaultSensor, from = sc.TempFault.From, to = sc.TempFault.To },
        ramp = new { sensor = VwScenario.RampSensor, from = sc.Ramp.From, to = sc.Ramp.To, peak = 270 },
    };
}
