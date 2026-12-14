using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace AitoMonitoring.GiaLap;

/// <summary>
/// Báo cáo đối chiếu Phase 2 (dây rung): đáp án (mỗi kênh mỗi lần đo: Hz, °C đúng như thiết bị ảo đã gửi) ↔ máy chủ (số đọc gốc Hz/°C – mọi mẫu, và giá trị kỹ thuật
/// tại mốc). Giá trị kỹ thuật kỳ vọng tính bằng công thức hãng tự cài trong giả lập (VwModel.Forward) – độc lập với mã máy chủ. Thêm các tiêu chí kịch bản:
/// CRC hỏng, gửi lặp, gửi bù, đứt dây, lỗi nhiệt điện trở, chỉnh giờ / đặt chu kỳ, cảnh báo PZ-07 và EP-03.
/// </summary>
public static class BaoCaoVw
{
    public const double HzTol = 0.01, TempTol = 0.005, EngTol = 0.001;
    private static readonly TimeSpan Match = TimeSpan.FromSeconds(2);

    public sealed record Series(List<(DateTimeOffset T, double? V)> Hz, List<(DateTimeOffset T, double? V)> Temp, List<(DateTimeOffset T, double? V)> Eng);

    public sealed record Row(string Output, string Method, string Logger, int Expected, int Truths, int ServerHz, int Missing, int Extra, int OffMark, int BadHz, int BadTemp,
        int EngExpected, int EngMissing, int EngBad, int EngUnexpected, string Note)
    {
        public bool Pass => Missing == 0 && Extra == 0 && OffMark == 0 && BadHz == 0 && BadTemp == 0 && EngMissing == 0 && EngBad == 0 && EngUnexpected == 0 && Truths >= Expected;
    }

    /// <summary>So một tín hiệu (tách riêng để kiểm thử).</summary>
    public static Row Compare(VwSignal sig, string method, IReadOnlyList<VwAnswers.Truth> truths, Series server, int expectedMarks, string note)
    {
        var sent = truths.Where(t => !t.Crc).ToList();
        int Near(List<(DateTimeOffset T, double? V)> list, DateTimeOffset t, HashSet<int> used)
        {
            var best = -1; var gap = TimeSpan.MaxValue;
            for (var i = 0; i < list.Count; i++) { var g = (list[i].T - t).Duration(); if (g <= Match && g < gap && !used.Contains(i)) { best = i; gap = g; } }
            return best;
        }
        static bool Same(double? a, double? b, double tol) => a is null ? b is null : b is { } x && Math.Abs(x - a.Value) <= tol;
        var usedHz = new HashSet<int>(); var usedT = new HashSet<int>(); var usedE = new HashSet<int>();
        int missing = 0, badHz = 0, badT = 0, engExp = 0, engMiss = 0, engBad = 0, engUnexp = 0;
        foreach (var t in sent)
        {
            var i = Near(server.Hz, t.T, usedHz);
            if (i >= 0) { usedHz.Add(i); if (!Same(t.Hz, server.Hz[i].V, HzTol)) badHz++; }
            else if (t.Hz is not null) missing++; // "M" (lỗi đo) không phải số → chuỗi số đọc gốc không có dòng số tại mốc đó là đúng
            var j = Near(server.Temp, t.T, usedT);
            if (j >= 0) { usedT.Add(j); if (!Same(t.Celsius, server.Temp[j].V, TempTol)) badT++; }
            else if (t.Celsius is not null) badT++;
            var exp = VwModel.Forward(sig, t.Hz, t.Celsius);
            var k = Near(server.Eng, t.T, usedE);
            if (k >= 0) usedE.Add(k);
            var got = k >= 0 ? server.Eng[k].V : null;
            if (exp is { } e)
            {
                engExp++;
                if (got is not { } g) engMiss++;
                else if (Math.Abs(g - e) > EngTol) engBad++;
            }
            else if (got is not null) engUnexp++;
        }
        // số trên máy chủ không ứng với lần gửi hợp lệ nào (gửi lặp, bản tin CRC hỏng lọt vào…) = thừa
        var extra = server.Hz.Count - usedHz.Count;
        var offMark = server.Hz.Count(x => BaoCao.OffMark(x.T));
        return new(sig.Output, method, truths.FirstOrDefault()?.Logger ?? "", expectedMarks, truths.Count, server.Hz.Count, missing, extra, offMark, badHz, badT,
            engExp, engMiss, engBad, engUnexp, note);
    }

    public static async Task<int> RunAsync(Options o, CancellationToken ct)
    {
        var runDir = RunKind.Latest(o);
        var project = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(o.Dir, TaoDuAnVw.ProjectFile), ct)).RootElement;
        var pid = project.GetProperty("projectId").GetString()!;
        var sc = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(runDir, "kich-ban.json"), ct)).RootElement;
        DateTimeOffset D(string a, string b) => sc.GetProperty(a).GetProperty(b).GetDateTimeOffset();
        var start = sc.GetProperty("start").GetDateTimeOffset(); var end = sc.GetProperty("end").GetDateTimeOffset();
        var truths = VwAnswers.Read(Path.Combine(runDir, "dap-an.csv"));
        var cmds = VwAnswers.ReadCommands(Path.Combine(runDir, "lenh.csv"));
        Console.WriteLine($"Lần chạy {Path.GetFileName(runDir)}: {truths.Count} giá trị đáp án, {cmds.Count} lệnh/sự kiện, dự án {pid}.");

        using var api = new PlatformApi(new Uri(project.GetProperty("server").GetString()!));
        await api.LoginAsync(ct);
        var meas = (await api.GetAsync($"/api/v1/projects/{pid}/data/measurements", ct)).EnumerateArray()
            .GroupBy(m => m.GetProperty("code").GetString()!).ToDictionary(g => g.Key, g => g.First().GetProperty("measurementId").GetString()!);
        var from = start.AddMinutes(-1); var to = end.AddMinutes(15);
        var marks = BaoCao.Marks(start, end).Count;
        var rows = new List<Row>();
        var bySignal = truths.GroupBy(t => t.Output).ToDictionary(g => g.Key, g => g.OrderBy(t => t.T).ToList());
        var lossFrom = D("loss", "from"); var lossTo = D("loss", "to");
        var tfFrom = D("tempFault", "from"); var tfTo = D("tempFault", "to");
        foreach (var sensor in VwModel.Sensors)
            foreach (var sig in sensor.Signals)
            {
                async Task<List<(DateTimeOffset, double?)>> S(string code, bool all) =>
                    meas.TryGetValue(code, out var id) ? await BaoCao.SeriesAsync(api, pid, id, from, to, all, ct) : [];
                var server = new Series(await S(sig.Output + "-F", true), await S(sig.Output + "-T", true), await S(sig.Output, false));
                var note = sig.Logger == VwScenario.OutageLogger ? "datalogger mất kết nối rồi gửi bù theo kịch bản" : "";
                if (sig.Logger == VwScenario.CrcLogger) note = "một bản tin hỏng CRC theo kịch bản (mốc đó không có số)";
                if (sig.Logger == VwScenario.DupLogger) note = "một bản tin gửi lặp theo kịch bản";
                if (sig.Logger == VwScenario.SkewLogger) note = "đồng hồ datalogger lệch 2 phút theo kịch bản";
                if (sig.Sensor == VwScenario.AlarmSensor) note = "vượt ngưỡng theo kịch bản";
                if (sig.Sensor == VwScenario.RampSensor) note = "tăng dần qua ngưỡng vàng, cam theo kịch bản";
                if (sig.Sensor == VwScenario.LossSensor) note = "đứt dây theo kịch bản – không công bố giá trị kỹ thuật lúc đứt";
                if (sig.Sensor == VwScenario.TempFaultSensor) note = "lỗi nhiệt điện trở theo kịch bản – không công bố giá trị kỹ thuật lúc lỗi";
                if (!meas.ContainsKey(sig.Output)) note = "KHÔNG thấy chuỗi số liệu của cảm biến trên máy chủ";
                var row = Compare(sig, sensor.Method, bySignal.GetValueOrDefault(sig.Output) ?? [], server, marks, note);
                rows.Add(row);
                Console.WriteLine($"  {row.Output,-9} đáp án {row.Truths}/{row.Expected}, máy chủ {row.ServerHz}, thiếu {row.Missing}, thừa {row.Extra}, lệch mốc {row.OffMark}, " +
                    $"sai Hz {row.BadHz}, sai °C {row.BadTemp}, kỹ thuật {row.EngExpected - row.EngMissing - row.EngBad}/{row.EngExpected} đúng" +
                    (row.EngUnexpected > 0 ? $", công bố sai {row.EngUnexpected}" : ""));
            }

        // ---- kịch bản
        var crcTruths = truths.Where(t => t.Crc).ToList();
        var crcLeak = 0;
        foreach (var g in crcTruths.GroupBy(t => t.Output))
            if (meas.TryGetValue(g.Key + "-F", out var id))
            {
                var s = await BaoCao.SeriesAsync(api, pid, id, g.Min(t => t.T).AddSeconds(-5), g.Max(t => t.T).AddSeconds(5), true, ct);
                crcLeak += s.Count;
            }
        var dupLogger = sc.GetProperty("faultFrames").GetProperty("dupLogger").GetString();
        var dupTruths = truths.Where(t => t.Note.Contains("GUI_LAP", StringComparison.Ordinal)).ToList();
        var dupRows = rows.Where(r => r.Logger == dupLogger).ToList();
        var backfill = truths.Where(t => t.Note.Contains("GUI_BU", StringComparison.Ordinal)).ToList();
        var outageRows = rows.Where(r => r.Logger == sc.GetProperty("outage").GetProperty("logger").GetString()).ToList();
        var lossTruths = truths.Where(t => t.Output == VwScenario.LossSensor && t.Hz is null).ToList();
        var lossRow = rows.Single(r => r.Output == VwScenario.LossSensor);
        var tfTruths = truths.Where(t => t.Output == VwScenario.TempFaultSensor && t.Celsius is null).ToList();
        var tfRow = rows.Single(r => r.Output == VwScenario.TempFaultSensor);

        var skewSerial = sc.GetProperty("skew").GetProperty("logger").GetString()!;
        var skewAt = cmds.FirstOrDefault(c => c.Kind == "KICH_BAN_LECH_GIO")?.T;
        var fix = cmds.FirstOrDefault(c => c.Logger == skewSerial && c.Kind == "SET_TIME_4AH" && skewAt is { } s0 && c.T >= s0);
        var clockOk = skewAt is not null && fix is not null && fix.T - skewAt.Value <= TimeSpan.FromMinutes(10);
        var rtuIntervals = cmds.Where(c => c.Kind == "SET_INTERVAL_42H" && c.Detail.Contains("300", StringComparison.Ordinal)).Select(c => c.Logger).Distinct().Count();
        var dctGets = cmds.Where(c => c.Kind == "GET_TIME_E2").Select(c => c.Logger).Distinct().Count();
        var otherSetTime = cmds.Where(c => c.Kind.StartsWith("SET_TIME", StringComparison.Ordinal) && c.Logger != skewSerial).ToList();

        // ---- cảnh báo
        // chỉ cảnh báo BẬT trong lần chạy này (cảnh báo còn mở từ lần chạy trước không tính)
        var alarms = (await api.GetAsync($"/api/v1/projects/{pid}/alarms?from={BaoCao.Q(from)}&to={BaoCao.Q(to)}", ct)).EnumerateArray()
            .Where(a => a.GetProperty("openedAt").GetDateTimeOffset() >= from).ToList();
        static DateTimeOffset? Cleared(JsonElement a) => a.TryGetProperty("clearedAt", out var c) && c.ValueKind == JsonValueKind.String ? c.GetDateTimeOffset() : null;
        var pz = alarms.Where(a => a.GetProperty("pointCode").GetString() == VwScenario.AlarmSensor).ToList();
        var aFrom = D("alarm", "from"); var aTo = D("alarm", "to");
        var pzOpened = pz.Select(a => (DateTimeOffset?)a.GetProperty("openedAt").GetDateTimeOffset()).Min();
        var pzCleared = pz.Select(Cleared).Max();
        var iv = TimeSpan.FromMinutes(5);
        var pzOk = pz.Count > 0 && pzOpened >= aFrom.AddMinutes(-1) && pzOpened <= aFrom + iv + TimeSpan.FromMinutes(3)
            && pzCleared is { } pc && pc >= aTo.AddMinutes(-1) && pc <= aTo + iv + TimeSpan.FromMinutes(3);
        // EP-03: thời điểm kỳ vọng tính từ đáp án (giá trị kỹ thuật tại các mốc) – mốc đầu tiên ≥ vàng và mốc đầu tiên sau đó trở lại dưới vàng
        var epSig = VwModel.Signals.Single(s => s.Output == VwScenario.RampSensor);
        var epSeries = (bySignal.GetValueOrDefault(VwScenario.RampSensor) ?? []).Where(t => !t.Crc).Select(t => (t.T, V: VwModel.Forward(epSig, t.Hz, t.Celsius))).ToList();
        var (y, or, rd) = epSig.Thresholds!.Value;
        var epOpenExp = epSeries.FirstOrDefault(x => x.V > y).T;
        var epClearExp = epSeries.FirstOrDefault(x => x.T > epOpenExp && x.V <= y).T;
        var epPeakExp = epSeries.Where(x => x.V is not null).Select(x => x.V!.Value).DefaultIfEmpty().Max();
        var ep = alarms.Where(a => a.GetProperty("pointCode").GetString() == VwScenario.RampSensor).ToList();
        var epOpened = ep.Select(a => (DateTimeOffset?)a.GetProperty("openedAt").GetDateTimeOffset()).Min();
        var epCleared = ep.Select(Cleared).Max();
        var epPeak = ep.Select(a => a.TryGetProperty("peak", out var p) && p.ValueKind == JsonValueKind.Number ? p.GetDouble() : double.NaN).DefaultIfEmpty(double.NaN).Max();
        var epOk = ep.Count > 0 && epOpenExp != default && epOpened is { } eo && (eo - epOpenExp).Duration() <= TimeSpan.FromMinutes(1)
            && (epClearExp == default ? epCleared is null : epCleared is { } ec && (ec - epClearExp).Duration() <= TimeSpan.FromMinutes(1))
            && epPeak >= or && epPeak < rd && epPeakExp >= or;
        var others = alarms.Where(a => a.GetProperty("pointCode").GetString() is not (VwScenario.AlarmSensor or VwScenario.RampSensor)).ToList();

        static string L(DateTimeOffset? t) => t is { } x ? x.ToLocalTime().ToString("dd/MM HH:mm:ss", CultureInfo.InvariantCulture) : "—";
        var crit = new List<(string Name, bool Ok, string Detail)>
        {
            ("Thiết bị ảo đo đủ mốc 5 phút", rows.All(r => r.Truths >= r.Expected), $"{rows.Sum(r => r.Truths)} / {rows.Sum(r => r.Expected)} lần đo (kênh × mốc)"),
            ("Máy chủ nhận đủ số đọc Hz – không thiếu", rows.All(r => r.Missing == 0), $"thiếu {rows.Sum(r => r.Missing)}"),
            ("Không trùng / không thừa", rows.All(r => r.Extra == 0), $"thừa {rows.Sum(r => r.Extra)}"),
            ("Đúng mốc giờ (±10 giây)", rows.All(r => r.OffMark == 0), $"lệch mốc {rows.Sum(r => r.OffMark)}"),
            ($"Đúng tần số (±{HzTol} Hz)", rows.All(r => r.BadHz == 0), $"sai {rows.Sum(r => r.BadHz)}"),
            ($"Đúng nhiệt độ kênh (±{TempTol} °C)", rows.All(r => r.BadTemp == 0), $"sai {rows.Sum(r => r.BadTemp)}"),
            ($"Đúng giá trị kỹ thuật theo công thức từng hãng (±{EngTol})", rows.All(r => r.EngMissing == 0 && r.EngBad == 0),
                $"{rows.Sum(r => r.EngExpected)} mốc, thiếu {rows.Sum(r => r.EngMissing)}, sai {rows.Sum(r => r.EngBad)}"),
            ("Bản tin hỏng CRC không thành số liệu", crcTruths.Count > 0 && crcLeak == 0,
                $"{crcTruths.Count} kênh trong bản tin hỏng; máy chủ có {crcLeak} số ở mốc đó"),
            ("Bản tin gửi lặp chỉ ghi một lần", dupTruths.Count > 0 && dupRows.All(r => r.Extra == 0),
                $"{dupTruths.Count} kênh gửi lặp; số thừa trên máy chủ của datalogger đó: {dupRows.Sum(r => r.Extra)}"),
            ("Mất kết nối → gửi bù đủ, đúng giá trị", backfill.Count > 0 && outageRows.All(r => r.Missing == 0 && r.EngMissing == 0 && r.EngBad == 0),
                $"{backfill.Count} giá trị gửi bù; thiếu {outageRows.Sum(r => r.Missing)}, kỹ thuật thiếu {outageRows.Sum(r => r.EngMissing)}"),
            ($"Đứt dây {VwScenario.LossSensor}: không công bố giá trị kỹ thuật", lossTruths.Count > 0 && lossRow.EngUnexpected == 0 && lossRow.BadHz == 0,
                $"{lossTruths.Count} mốc \"M\" ({L(lossFrom)} → {L(lossTo)}); công bố sai {lossRow.EngUnexpected}, sai Hz {lossRow.BadHz}"),
            ($"Lỗi nhiệt điện trở {VwScenario.TempFaultSensor}: không công bố giá trị kỹ thuật (không tự gán nhiệt độ)", tfTruths.Count > 0 && tfRow.EngUnexpected == 0,
                $"{tfTruths.Count} mốc lỗi nhiệt độ ({L(tfFrom)} → {L(tfTo)}); công bố sai {tfRow.EngUnexpected}"),
            ($"Máy thu thập chỉnh giờ VW-RTU #{VwScenario.SkewLogger} (lệch 2 phút) trong 10 phút", clockOk,
                $"lệch lúc {L(skewAt)}; nhận lệnh 4AH lúc {L(fix?.T)} ({fix?.Detail ?? "không có"})"),
            ("Không chỉnh giờ nhầm thiết bị khác", otherSetTime.Count == 0, otherSetTime.Count == 0 ? "không có" : string.Join(", ", otherSetTime.Select(c => c.Logger))),
            ("Máy thu thập đặt chu kỳ 300 s cho 5 VW-RTU (42H) và đọc giờ 5 DCT20S", rtuIntervals == 5 && dctGets == 5, $"42H: {rtuIntervals}/5 · GET 0xE2: {dctGets}/5"),
            ($"Cảnh báo {VwScenario.AlarmSensor} bật/tắt đúng kịch bản", pzOk,
                $"kịch bản {L(aFrom)} → {L(aTo)}; máy chủ bật {L(pzOpened)}, tắt {L(pzCleared)} ({string.Join(", ", pz.Select(a => a.GetProperty("levelLabel").GetString()).Distinct())})"),
            ($"Cảnh báo {VwScenario.RampSensor} lên vàng rồi cam, không tới đỏ", epOk,
                $"kỳ vọng bật {L(epOpenExp)}, tắt {L(epClearExp == default ? null : epClearExp)}, đỉnh {epPeakExp:0.##}; máy chủ bật {L(epOpened)}, tắt {L(epCleared)}, đỉnh {epPeak:0.##} " +
                $"(ngưỡng {y}/{or}/{rd})"),
            ("Không cảnh báo nhầm cảm biến khác", others.Count == 0, others.Count == 0 ? "không có" : string.Join(", ", others.Select(a => a.GetProperty("pointCode").GetString()).Distinct())),
        };
        var pass = crit.All(c => c.Ok) && rows.All(r => r.Pass);
        await WriteAsync(runDir, rows, crit, pass, start, end, ct);
        Console.ForegroundColor = pass ? ConsoleColor.Green : ConsoleColor.Red;
        foreach (var c in crit.Where(c => !c.Ok)) Console.WriteLine($"  KHÔNG ĐẠT: {c.Name} – {c.Detail}");
        Console.WriteLine(pass ? "KẾT LUẬN: ĐẠT" : "KẾT LUẬN: KHÔNG ĐẠT");
        Console.ResetColor();
        Console.WriteLine("Báo cáo: " + Path.Combine(runDir, "bao-cao.html"));
        return pass ? 0 : 3;
    }

    private static async Task WriteAsync(string dir, List<Row> rows, List<(string Name, bool Ok, string Detail)> crit, bool pass, DateTimeOffset start, DateTimeOffset end, CancellationToken ct)
    {
        static string L(DateTimeOffset t) => t.ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture);
        static string E(string s) => WebUtility.HtmlEncode(s);
        var csv = new StringBuilder("tin_hieu,cong_thuc,datalogger,ky_vong,dap_an,may_chu,thieu,thua,lech_moc,sai_hz,sai_nhiet,ky_thuat_ky_vong,ky_thuat_thieu,ky_thuat_sai,cong_bo_sai,ket_qua,ghi_chu\n");
        foreach (var r in rows)
            csv.Append(CultureInfo.InvariantCulture, $"{r.Output},{r.Method},{r.Logger},{r.Expected},{r.Truths},{r.ServerHz},{r.Missing},{r.Extra},{r.OffMark},{r.BadHz},{r.BadTemp}," +
                $"{r.EngExpected},{r.EngMissing},{r.EngBad},{r.EngUnexpected},{(r.Pass ? "DAT" : "KHONG DAT")},\"{r.Note}\"\n");
        await File.WriteAllTextAsync(Path.Combine(dir, "bao-cao.csv"), csv.ToString(), new UTF8Encoding(true), ct);

        var h = new StringBuilder();
        h.Append($$"""
            <!doctype html><html lang="vi"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Báo cáo giả lập dây rung</title>
            <style>body{font-family:system-ui,Segoe UI,Arial,sans-serif;margin:24px;color:#1b2b33;background:#fff}h1{font-size:20px}table{border-collapse:collapse;margin:12px 0;font-size:13px}
            td,th{border:1px solid #cfd8dc;padding:4px 8px;text-align:right}td:first-child,th:first-child,td.l{text-align:left}.ok{color:#1b7f3b;font-weight:700}.ko{color:#c62828;font-weight:700}
            .big{font-size:22px;padding:8px 14px;display:inline-block;border-radius:8px}.big.ok{background:#e6f4ea}.big.ko{background:#fdecea}</style></head><body>
            <h1>Báo cáo giả lập AitoMonitoring – Phase 2: 150 cảm biến dây rung (5 VW-RTU + 5 DCT20S)</h1>
            <p>Thời gian chạy: {{E(L(start))}} → {{E(L(end))}} · chu kỳ 5 phút · lập lúc {{E(L(DateTimeOffset.Now))}}</p>
            <p class="big {{(pass ? "ok" : "ko")}}">KẾT LUẬN: {{(pass ? "ĐẠT" : "KHÔNG ĐẠT")}}</p>
            <h2>Tiêu chí</h2><table><tr><th>Tiêu chí</th><th>Kết quả</th><th>Chi tiết</th></tr>
            """);
        foreach (var c in crit) h.Append($"<tr><td>{E(c.Name)}</td><td class=\"{(c.Ok ? "ok" : "ko")}\">{(c.Ok ? "ĐẠT" : "KHÔNG ĐẠT")}</td><td class=\"l\">{E(c.Detail)}</td></tr>");
        h.Append("</table><h2>Theo công thức hãng</h2><table><tr><th>Công thức</th><th>Tín hiệu</th><th>Mốc kỹ thuật</th><th>Thiếu</th><th>Sai</th><th>Công bố sai</th><th>Kết quả</th></tr>");
        foreach (var g in rows.GroupBy(r => r.Method).OrderBy(g => g.Key))
        {
            var ok = g.All(r => r.EngMissing == 0 && r.EngBad == 0 && r.EngUnexpected == 0);
            h.Append(CultureInfo.InvariantCulture, $"<tr><td>{E(g.Key)}</td><td>{g.Count()}</td><td>{g.Sum(r => r.EngExpected)}</td><td>{g.Sum(r => r.EngMissing)}</td><td>{g.Sum(r => r.EngBad)}</td>" +
                $"<td>{g.Sum(r => r.EngUnexpected)}</td><td class=\"{(ok ? "ok" : "ko")}\">{(ok ? "ĐẠT" : "KHÔNG ĐẠT")}</td></tr>");
        }
        h.Append("</table><h2>Từng tín hiệu</h2><table><tr><th>Tín hiệu</th><th>Công thức</th><th>Datalogger</th><th>Kỳ vọng</th><th>Đáp án</th><th>Máy chủ</th><th>Thiếu</th><th>Thừa</th>" +
            "<th>Lệch mốc</th><th>Sai Hz</th><th>Sai °C</th><th>Mốc kỹ thuật</th><th>Thiếu</th><th>Sai</th><th>Công bố sai</th><th>Kết quả</th><th>Ghi chú</th></tr>");
        foreach (var r in rows)
            h.Append(CultureInfo.InvariantCulture, $"<tr><td>{E(r.Output)}</td><td class=\"l\">{E(r.Method)}</td><td>{E(r.Logger)}</td><td>{r.Expected}</td><td>{r.Truths}</td><td>{r.ServerHz}</td>" +
                $"<td>{r.Missing}</td><td>{r.Extra}</td><td>{r.OffMark}</td><td>{r.BadHz}</td><td>{r.BadTemp}</td><td>{r.EngExpected}</td><td>{r.EngMissing}</td><td>{r.EngBad}</td>" +
                $"<td>{r.EngUnexpected}</td><td class=\"{(r.Pass ? "ok" : "ko")}\">{(r.Pass ? "ĐẠT" : "KHÔNG ĐẠT")}</td><td class=\"l\">{E(r.Note)}</td></tr>");
        h.Append("</table><p>Kỳ vọng = số mốc 5 phút trong lần chạy. Đáp án = số lần thiết bị ảo đo (kể cả bản tin hỏng CRC – mốc đó không được có số trên máy chủ). " +
            "Giá trị kỹ thuật kỳ vọng tính từ đúng Hz/°C thiết bị ảo đã gửi theo công thức của hãng (cài độc lập trong chương trình giả lập).</p></body></html>");
        await File.WriteAllTextAsync(Path.Combine(dir, "bao-cao.html"), h.ToString(), Encoding.UTF8, ct);
    }
}
