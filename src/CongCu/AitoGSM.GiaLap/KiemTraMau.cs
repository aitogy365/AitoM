using System.Globalization;
using System.Text;
using System.Text.Json;

namespace AitoMonitoring.GiaLap;

/// <summary>
/// kiem-tra-mau: đối chiếu số liệu dự án mẫu trên website với đáp án (mô hình tất định – không cần tệp đáp án):
/// đủ mốc giờ (trừ đứt dây PZ-17 và bảo trì datalogger #3 – PHẢI thiếu), Hz đúng từng mốc, giá trị kỹ thuật = công thức hãng tính từ Hz/°C trên máy chủ,
/// giá trị gần giá trị chọn trước (sai số làm tròn 0,1 Hz), lũ tháng 9 làm PZ thượng lưu vượt ngưỡng vàng. Ghi kiem-tra-mau-*.csv (các điểm lệch).
/// </summary>
public static class KiemTraMau
{
    public static async Task<int> RunAsync(Options o, CancellationToken ct)
    {
        var file = Path.Combine(o.Dir, TaoDuAnMau.ProjectFile);
        if (!File.Exists(file)) throw new InvalidOperationException($"Chưa có {file} – chạy \"aito-gia-lap tao-du-an-mau\" trước.");
        var info = JsonDocument.Parse(await File.ReadAllTextAsync(file, ct)).RootElement;
        var pid = info.GetProperty("projectId").GetString()!;
        var start = info.GetProperty("start").GetDateTimeOffset();
        // LiveFrom thật nằm trên VPS; PZ-05 các thứ Ba 9–14 giờ (cảnh báo định kỳ) bỏ qua phần so với giá trị chọn trước
        var sc = new DemoModel.Scenario(start, DateTimeOffset.MaxValue);
        using var api = new PlatformApi(o.Server);
        await api.LoginAsync(ct);
        var now = DateTimeOffset.UtcNow;
        var to = now - TimeSpan.FromMinutes(10);
        var meas = (await api.GetAsync($"/api/v1/projects/{pid}/data/measurements", ct)).EnumerateArray()
            .GroupBy(m => m.GetProperty("code").GetString()!).ToDictionary(g => g.Key, g => g.First().GetProperty("measurementId").GetString()!);
        var marks = DemoModel.Marks(start, to).ToList();
        var markSet = marks.ToHashSet();
        var bad = new List<string> { "cam_bien,thoi_diem_vn,muc,may_chu,dap_an,ghi_chu" };
        int expected = 0, got = 0, missing = 0, extra = 0, hzBad = 0, engBad = 0, targetBad = 0, gapOk = 0, gapBad = 0, checkedPts = 0;
        var lastMark = DateTimeOffset.MinValue;
        Console.WriteLine($"Đối chiếu {DemoModel.Signals.Count} kênh × {marks.Count} mốc giờ ({DemoModel.Local(start):dd/MM/yyyy} → {DemoModel.Local(to):dd/MM/yyyy HH:mm})…");
        var n = 0;
        foreach (var s in DemoModel.Signals)
        {
            if (++n % 10 == 0) Console.WriteLine($"  … {n}/{DemoModel.Signals.Count} kênh");
            async Task<Dictionary<DateTimeOffset, double?>> S(string code, bool all) => meas.TryGetValue(code, out var id)
                ? (await BaoCao.SeriesAsync(api, pid, id, start.AddMinutes(-1), to, all, ct)).GroupBy(x => x.T).ToDictionary(g => g.Key, g => g.First().V) : [];
            var hz = await S(s.Output + "-F", true);
            var tc = await S(s.Output + "-T", true);
            var eng = await S(s.Output, false);
            foreach (var m in marks)
            {
                var logger = s.Logger;
                var gap = DemoModel.Scenario.WireBroken(s.Sensor, m) || DemoModel.Scenario.InMaintenance(logger, m);
                var has = hz.ContainsKey(m);
                if (gap) { if (has) { gapBad++; bad.Add(Row(s, m, "CO_SO_LIEU_O_KHOANG_PHAI_THIEU", hz[m], null)); } else gapOk++; continue; }
                expected++;
                if (!has) { missing++; if (missing <= 2000) bad.Add(Row(s, m, "THIEU", null, null)); continue; }
                got++;
                if (m > lastMark) lastMark = m;
                var r = DemoModel.Read(sc, s, m);
                var skipTarget = s.Sensor == DemoModel.AlarmSensor && DemoModel.Local(m).DayOfWeek == DayOfWeek.Tuesday && DemoModel.Local(m).Hour is >= 9 and <= 14;
                if (!skipTarget && Math.Abs(hz[m]!.Value - r.Hz!.Value) > 0.01) { hzBad++; bad.Add(Row(s, m, "HZ", hz[m], r.Hz)); }
                var t = tc.GetValueOrDefault(m);
                var mine = DemoModel.Expected(s, hz[m], t);
                var server = eng.GetValueOrDefault(m);
                if (mine is not null)
                {
                    checkedPts++;
                    if (server is not { } v || Math.Abs(v - mine.Value) > 1e-6 * Math.Max(1, Math.Abs(mine.Value)) + 5e-4) { engBad++; bad.Add(Row(s, m, "GIA_TRI_KY_THUAT", server, mine)); }
                    else if (!skipTarget && Math.Abs(v - r.Target) > Math.Max(0.1 * s.Drift, 0.05) + 0.01 * Math.Abs(r.Target)) { targetBad++; bad.Add(Row(s, m, "XA_GIA_TRI_CHON", v, r.Target)); }
                }
            }
            extra += hz.Keys.Count(k => k >= start && k <= to && !markSet.Contains(k));
        }
        // lũ tháng 9: PZ thượng lưu vượt ngưỡng vàng ở giá trị trên máy chủ
        var flood = new List<string>();
        foreach (var s in DemoModel.Signals.Where(x => x.Thresholds is not null && DemoModel.Places[x.Sensor].Zone == "Thuong"))
        {
            var sep = marks.Where(m => DemoModel.Local(m) is { Month: 9, Day: >= 14 and <= 30 }).ToList();
            if (sep.Count == 0 || !meas.TryGetValue(s.Output, out var id)) continue;
            var ser = await BaoCao.SeriesAsync(api, pid, id, sep[0], sep[^1], false, ct);
            if (ser.Any(x => x.V > s.Thresholds!.Value.Y)) flood.Add(s.Sensor);
        }
        var csv = Path.Combine(o.Dir, $"kiem-tra-mau-{DateTime.Now:yyyyMMdd-HHmm}.csv");
        await File.WriteAllLinesAsync(csv, bad, new UTF8Encoding(true), ct);
        bool Ok(bool c, string text) { Console.ForegroundColor = c ? ConsoleColor.Green : ConsoleColor.Red; Console.WriteLine((c ? "ĐẠT       " : "KHÔNG ĐẠT ") + text); Console.ResetColor(); return c; }
        var pass = true;
        // mốc cuối cùng có thể còn trên đường gửi → cho phép thiếu ở 2 mốc gần nhất
        var tailMissing = 2 * DemoModel.Signals.Count;
        pass &= Ok(missing <= tailMissing, $"Đủ mốc giờ: {got}/{expected} có số liệu, thiếu {missing} (cho phép ≤ {tailMissing} ở 2 mốc gần nhất); thừa {extra}");
        pass &= Ok(gapBad == 0 && gapOk > 0, $"Khoảng PHẢI thiếu (PZ-17 đứt dây, bảo trì datalogger #3): {gapOk} mốc thiếu đúng, {gapBad} mốc sai");
        pass &= Ok(hzBad == 0, $"Tần số (Hz) đúng đáp án từng mốc: lệch {hzBad}");
        pass &= Ok(engBad == 0, $"Giá trị kỹ thuật = công thức hãng tính từ Hz/°C trên máy chủ: {checkedPts} điểm, lệch {engBad}");
        pass &= Ok(targetBad == 0, $"Gần giá trị chọn trước (sai số làm tròn 0,1 Hz): lệch {targetBad}");
        pass &= Ok(flood.Count >= 5, $"Lũ tháng 9: PZ thượng lưu vượt ngưỡng vàng – {flood.Count}/10 ({string.Join(", ", flood)})");
        Console.WriteLine($"Mốc mới nhất có số liệu: {(lastMark == DateTimeOffset.MinValue ? "—" : DemoModel.Local(lastMark).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture))}. Chi tiết lệch: {csv}");
        Console.WriteLine(pass ? "KẾT LUẬN: ĐẠT" : "KẾT LUẬN: KHÔNG ĐẠT – gửi tệp csv cho Claude");
        return pass ? 0 : 3;
    }

    private static string Row(VwSignal s, DateTimeOffset m, string what, double? server, double? truth) =>
        string.Join(",", s.Output, DemoModel.Local(m).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), what,
            server?.ToString("0.######", CultureInfo.InvariantCulture) ?? "", truth?.ToString("0.######", CultureInfo.InvariantCulture) ?? "", "");
}
