using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace AitoMonitoring.GiaLap;

/// <summary>
/// Báo cáo đối chiếu sau lần chạy: đáp án (mọi lần máy thu thập đọc số đo của Z-8AI ảo) ↔ số liệu trên máy chủ (số đọc gốc mA, mọi mẫu – all=true)
/// và giá trị kỹ thuật (m, giá trị tại mốc). Tiêu chí: đủ lần đo theo mốc 5 phút, không thiếu, không trùng, đúng mốc, đúng giá trị mA và m,
/// cảnh báo bật/tắt đúng kịch bản, không cảnh báo nhầm. Ra bao-cao.html + bao-cao.csv trong thư mục lần chạy.
/// </summary>
public static class BaoCao
{
    public const double MilliampTolerance = 0.0005, MeterTolerance = 0.001;
    public static readonly TimeSpan MatchWindow = TimeSpan.FromSeconds(20), MarkTolerance = TimeSpan.FromSeconds(10), Interval = TimeSpan.FromMinutes(5);

    public sealed record Truth(DateTimeOffset T, int Unit, int Channel, string Sensor, short N, double Milliamp);
    public sealed record Row(string Sensor, int Expected, int Truths, int Server, int Missing, int Extra, int OffMark, int BadValue, int EngRows, int EngBad, string Note)
    {
        public bool Pass => Missing == 0 && Extra == 0 && OffMark == 0 && BadValue == 0 && EngBad == 0 && Truths >= Expected;
    }

    public static async Task<int> RunAsync(Options o, CancellationToken ct)
    {
        var runDir = RunKind.Latest(o);
        var project = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(o.Dir, "du-an.json"), ct)).RootElement;
        var pid = project.GetProperty("projectId").GetString()!;
        var sc = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(runDir, "kich-ban.json"), ct)).RootElement;
        var start = sc.GetProperty("start").GetDateTimeOffset(); var end = sc.GetProperty("end").GetDateTimeOffset();
        var truths = ReadTruth(Path.Combine(runDir, "dap-an.csv"));
        Console.WriteLine($"Lần chạy {Path.GetFileName(runDir)}: {truths.Count} giá trị đáp án, dự án {pid}.");

        using var api = new PlatformApi(new Uri(project.TryGetProperty("server", out var sv) ? sv.GetString()! : o.Server.ToString()));
        await api.LoginAsync(ct);
        var meas = (await api.GetAsync($"/api/v1/projects/{pid}/data/measurements", ct)).EnumerateArray().ToList();
        var from = start.AddMinutes(-1); var to = end.AddMinutes(15);
        var rows = new List<Row>();
        var offline = (sc.GetProperty("offline").GetProperty("unit").GetInt32(), sc.GetProperty("offline").GetProperty("from").GetDateTimeOffset(), sc.GetProperty("offline").GetProperty("to").GetDateTimeOffset());
        var marks = Marks(start, end);
        for (var s = 1; s <= Z8AiModel.Sensors; s++)
        {
            var name = Z8AiModel.Name(s);
            var mine = truths.Where(t => t.Sensor == name).OrderBy(t => t.T).ToList();
            var unit = Z8AiModel.Place(s).Unit;
            var expected = marks.Count(m => !(unit == offline.Item1 && m >= offline.Item2 && m < offline.Item3));
            var input = meas.FirstOrDefault(m => m.GetProperty("pointCode").GetString() == name && m.GetProperty("role").GetString() == "INPUT");
            var output = meas.FirstOrDefault(m => m.GetProperty("pointCode").GetString() == name && m.GetProperty("role").GetString() != "INPUT");
            if (input.ValueKind != JsonValueKind.Object) { rows.Add(new(name, expected, mine.Count, 0, mine.Count, 0, 0, 0, 0, 0, "không thấy số đọc gốc của cảm biến trên máy chủ")); continue; }
            var server = await SeriesAsync(api, pid, input.GetProperty("measurementId").GetString()!, from, to, all: true, ct);
            // ghép từng giá trị đáp án với mẫu gần nhất trên máy chủ (máy thu thập ghi giờ sau khi đọc xong – vài mili giây)
            var used = new HashSet<int>(); int missing = 0, bad = 0;
            foreach (var t in mine)
            {
                var best = -1; var bestGap = TimeSpan.MaxValue;
                for (var i = 0; i < server.Count; i++) { var g = (server[i].T - t.T).Duration(); if (g < bestGap && !used.Contains(i)) { best = i; bestGap = g; } }
                if (best < 0 || bestGap > MatchWindow) { missing++; continue; }
                used.Add(best);
                if (server[best].V is not { } v || Math.Abs(v - t.Milliamp) > MilliampTolerance) bad++;
            }
            var extra = server.Count - used.Count;
            var offMark = server.Count(x => OffMark(x.T));
            // giá trị kỹ thuật (m) = (I − 4)/16 × 10 tại mốc; mẫu mất tín hiệu không được công bố giá trị
            int engRows = 0, engBad = 0;
            if (output.ValueKind == JsonValueKind.Object)
            {
                var eng = await SeriesAsync(api, pid, output.GetProperty("measurementId").GetString()!, from, to, all: false, ct);
                engRows = eng.Count(x => x.V is not null);
                foreach (var e in eng.Where(x => x.V is not null))
                {
                    var t = mine.Where(x => (x.T - e.T).Duration() <= MatchWindow).OrderBy(x => (x.T - e.T).Duration()).FirstOrDefault();
                    if (t is null || t.Milliamp < 3.6) continue;
                    if (Math.Abs(e.V!.Value - (t.Milliamp - 4) / 16 * 10) > MeterTolerance) engBad++;
                }
            }
            var note = unit == offline.Item1 ? $"Z-8AI #{unit} không trả lời theo kịch bản" : "";
            if (name == sc.GetProperty("loss").GetProperty("sensor").GetString()) note = "đứt dây theo kịch bản (giá trị kỹ thuật không công bố trong lúc đứt)";
            if (name == sc.GetProperty("alarm").GetProperty("sensor").GetString()) note = "vượt ngưỡng theo kịch bản";
            rows.Add(new(name, expected, mine.Count, server.Count, missing, extra, offMark, bad, engRows, engBad, note));
            Console.WriteLine($"  {name}: đáp án {mine.Count}/{expected}, máy chủ {server.Count}, thiếu {missing}, thừa {extra}, lệch mốc {offMark}, sai số {bad}, kỹ thuật sai {engBad}");
        }

        // cảnh báo
        var alarmSensor = sc.GetProperty("alarm").GetProperty("sensor").GetString()!;
        var aFrom = sc.GetProperty("alarm").GetProperty("from").GetDateTimeOffset(); var aTo = sc.GetProperty("alarm").GetProperty("to").GetDateTimeOffset();
        // chỉ cảnh báo BẬT trong lần chạy này (cảnh báo còn mở từ lần chạy trước không tính)
        var alarms = (await api.GetAsync($"/api/v1/projects/{pid}/alarms?from={Q(from)}&to={Q(to)}", ct)).EnumerateArray()
            .Where(a => a.GetProperty("openedAt").GetDateTimeOffset() >= from).ToList();
        var mineAlarms = alarms.Where(a => a.GetProperty("pointCode").GetString() == alarmSensor).ToList();
        var others = alarms.Where(a => a.GetProperty("pointCode").GetString() != alarmSensor).ToList();
        var opened = mineAlarms.Select(a => a.GetProperty("openedAt").GetDateTimeOffset()).DefaultIfEmpty().Min();
        var cleared = mineAlarms.Select(a => a.TryGetProperty("clearedAt", out var c) && c.ValueKind == JsonValueKind.String ? c.GetDateTimeOffset() : (DateTimeOffset?)null).Max();
        var alarmOk = mineAlarms.Count > 0 && opened >= aFrom.AddMinutes(-1) && opened <= aFrom + Interval + TimeSpan.FromMinutes(2)
            && cleared is { } cl && cl >= aTo.AddMinutes(-1) && cl <= aTo + Interval + TimeSpan.FromMinutes(2);
        var levels = string.Join(", ", mineAlarms.Select(a => a.GetProperty("levelLabel").GetString()).Distinct());

        var pass = rows.All(r => r.Pass) && alarmOk && others.Count == 0;
        await WriteAsync(runDir, rows, pass, alarmSensor, aFrom, aTo, mineAlarms.Count > 0 ? opened : null, cleared, levels, alarmOk, others, start, end, ct);
        Console.ForegroundColor = pass ? ConsoleColor.Green : ConsoleColor.Red;
        Console.WriteLine(pass ? "KẾT LUẬN: ĐẠT" : "KẾT LUẬN: KHÔNG ĐẠT");
        Console.ResetColor();
        Console.WriteLine("Báo cáo: " + Path.Combine(runDir, "bao-cao.html"));
        return pass ? 0 : 3;
    }

    /// <summary>Các mốc 5 phút tròn (giờ dự án UTC+7 trùng mốc 5 phút UTC) trong khoảng chạy.</summary>
    public static List<DateTimeOffset> Marks(DateTimeOffset start, DateTimeOffset end)
    {
        var first = new DateTimeOffset(start.UtcTicks / Interval.Ticks * Interval.Ticks, TimeSpan.Zero);
        if (first <= start) first += Interval;
        var l = new List<DateTimeOffset>();
        for (var m = first; m < end; m += Interval) l.Add(m);
        return l;
    }
    public static bool OffMark(DateTimeOffset t)
    {
        var r = t.UtcTicks % Interval.Ticks;
        return TimeSpan.FromTicks(Math.Min(r, Interval.Ticks - r)) > MarkTolerance;
    }

    internal static string Q(DateTimeOffset t) => Uri.EscapeDataString(t.UtcDateTime.ToString("o", CultureInfo.InvariantCulture));

    internal static async Task<List<(DateTimeOffset T, double? V)>> SeriesAsync(PlatformApi api, string pid, string id, DateTimeOffset from, DateTimeOffset to, bool all, CancellationToken ct)
    {
        var list = new List<(DateTimeOffset, double?)>();
        DateTimeOffset? before = null;
        for (var page = 0; page < 50; page++)
        {
            var url = $"/api/v1/projects/{pid}/data/series?ids={id}&from={Q(from)}&to={Q(to)}&res=RAW&limit=2000&all={(all ? "true" : "false")}" + (before is { } b ? $"&before={Q(b)}" : "");
            var r = await api.GetAsync(url, ct);
            foreach (var row in r.GetProperty("rows").EnumerateArray())
            {
                var cell = row.GetProperty("cells")[0];
                list.Add((row.GetProperty("t").GetDateTimeOffset(), cell.ValueKind == JsonValueKind.Object && cell.GetProperty("avg").ValueKind == JsonValueKind.Number ? cell.GetProperty("avg").GetDouble() : null));
            }
            if (r.GetProperty("nextBefore").ValueKind != JsonValueKind.String) break;
            before = r.GetProperty("nextBefore").GetDateTimeOffset();
        }
        return list.OrderBy(x => x.Item1).ToList();
    }

    public static List<Truth> ReadTruth(string file) => File.ReadLines(file).Skip(1).Where(l => l.Length > 0).Select(l =>
    {
        var p = l.Split(',');
        return new Truth(DateTimeOffset.Parse(p[0], CultureInfo.InvariantCulture), int.Parse(p[1], CultureInfo.InvariantCulture), int.Parse(p[2], CultureInfo.InvariantCulture),
            p[3], short.Parse(p[4], CultureInfo.InvariantCulture), double.Parse(p[5], CultureInfo.InvariantCulture));
    }).ToList();

    private static async Task WriteAsync(string dir, List<Row> rows, bool pass, string alarmSensor, DateTimeOffset aFrom, DateTimeOffset aTo, DateTimeOffset? opened, DateTimeOffset? cleared,
        string levels, bool alarmOk, List<JsonElement> others, DateTimeOffset start, DateTimeOffset end, CancellationToken ct)
    {
        static string L(DateTimeOffset? t) => t is { } x ? x.ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture) : "—";
        static string E(string s) => WebUtility.HtmlEncode(s);
        var csv = new StringBuilder("cam_bien,ky_vong,dap_an,may_chu,thieu,thua,lech_moc,sai_gia_tri_mA,ky_thuat_so_moc,ky_thuat_sai,ket_qua,ghi_chu\n");
        foreach (var r in rows) csv.Append(CultureInfo.InvariantCulture, $"{r.Sensor},{r.Expected},{r.Truths},{r.Server},{r.Missing},{r.Extra},{r.OffMark},{r.BadValue},{r.EngRows},{r.EngBad},{(r.Pass ? "DAT" : "KHONG DAT")},\"{r.Note}\"\n");
        await File.WriteAllTextAsync(Path.Combine(dir, "bao-cao.csv"), csv.ToString(), new UTF8Encoding(true), ct);

        var crit = new (string Name, bool Ok, string Detail)[]
        {
            ("Đủ số lần đo theo mốc 5 phút", rows.All(r => r.Truths >= r.Expected), $"{rows.Sum(r => r.Truths)} / {rows.Sum(r => r.Expected)} lần đọc của máy thu thập"),
            ("Máy chủ nhận đủ – không thiếu", rows.All(r => r.Missing == 0), $"thiếu {rows.Sum(r => r.Missing)}"),
            ("Không trùng / không thừa", rows.All(r => r.Extra == 0), $"thừa {rows.Sum(r => r.Extra)}"),
            ("Đúng mốc giờ (±10 giây)", rows.All(r => r.OffMark == 0), $"lệch mốc {rows.Sum(r => r.OffMark)}"),
            ("Giá trị mA khớp đáp án (±0,0005 mA)", rows.All(r => r.BadValue == 0), $"sai {rows.Sum(r => r.BadValue)}"),
            ("Giá trị kỹ thuật m khớp công thức 4–20 mA (±0,001 m)", rows.All(r => r.EngBad == 0), $"{rows.Sum(r => r.EngRows)} mốc, sai {rows.Sum(r => r.EngBad)}"),
            ($"Cảnh báo {alarmSensor} bật/tắt đúng kịch bản", alarmOk, $"kịch bản {L(aFrom)} → {L(aTo)}; máy chủ bật {L(opened)}, tắt {L(cleared)} ({(levels.Length > 0 ? levels : "không có")})"),
            ("Không cảnh báo nhầm cảm biến khác", others.Count == 0, others.Count == 0 ? "không có" : string.Join(", ", others.Select(a => a.GetProperty("pointCode").GetString()))),
        };
        var h = new StringBuilder();
        h.Append($$"""
            <!doctype html><html lang="vi"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Báo cáo giả lập Z-8AI</title>
            <style>body{font-family:system-ui,Segoe UI,Arial,sans-serif;margin:24px;color:#1b2b33;background:#fff}h1{font-size:20px}table{border-collapse:collapse;margin:12px 0;font-size:13px}
            td,th{border:1px solid #cfd8dc;padding:4px 8px;text-align:right}td:first-child,th:first-child,td.l{text-align:left}.ok{color:#1b7f3b;font-weight:700}.ko{color:#c62828;font-weight:700}
            .big{font-size:22px;padding:8px 14px;display:inline-block;border-radius:8px}.big.ok{background:#e6f4ea}.big.ko{background:#fdecea}</style></head><body>
            <h1>Báo cáo giả lập AitoMonitoring – Phase 1: 30 cảm biến Z-8AI</h1>
            <p>Thời gian chạy: {{E(L(start))}} → {{E(L(end))}} · chu kỳ 5 phút · lập lúc {{E(L(DateTimeOffset.Now))}}</p>
            <p class="big {{(pass ? "ok" : "ko")}}">KẾT LUẬN: {{(pass ? "ĐẠT" : "KHÔNG ĐẠT")}}</p>
            <h2>Tiêu chí</h2><table><tr><th>Tiêu chí</th><th>Kết quả</th><th>Chi tiết</th></tr>
            """);
        foreach (var c in crit) h.Append($"<tr><td>{E(c.Name)}</td><td class=\"{(c.Ok ? "ok" : "ko")}\">{(c.Ok ? "ĐẠT" : "KHÔNG ĐẠT")}</td><td class=\"l\">{E(c.Detail)}</td></tr>");
        h.Append("</table><h2>Từng cảm biến</h2><table><tr><th>Cảm biến</th><th>Kỳ vọng</th><th>Đáp án</th><th>Máy chủ</th><th>Thiếu</th><th>Thừa</th><th>Lệch mốc</th><th>Sai mA</th><th>Mốc kỹ thuật</th><th>Sai m</th><th>Kết quả</th><th>Ghi chú</th></tr>");
        foreach (var r in rows)
            h.Append(CultureInfo.InvariantCulture, $"<tr><td>{E(r.Sensor)}</td><td>{r.Expected}</td><td>{r.Truths}</td><td>{r.Server}</td><td>{r.Missing}</td><td>{r.Extra}</td><td>{r.OffMark}</td><td>{r.BadValue}</td><td>{r.EngRows}</td><td>{r.EngBad}</td><td class=\"{(r.Pass ? "ok" : "ko")}\">{(r.Pass ? "ĐẠT" : "KHÔNG ĐẠT")}</td><td class=\"l\">{E(r.Note)}</td></tr>");
        h.Append("</table><p>Kỳ vọng = số mốc 5 phút trong lần chạy, trừ các mốc Z-8AI bị cho \"không trả lời\" theo kịch bản. Đáp án = số lần máy thu thập thật sự đọc được số đo từ Z-8AI ảo.</p></body></html>");
        await File.WriteAllTextAsync(Path.Combine(dir, "bao-cao.html"), h.ToString(), Encoding.UTF8, ct);
    }
}
