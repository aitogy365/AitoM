using System.Globalization;
using System.Text;
using System.Text.Json;

namespace AitoGSM.GiaLap;

/// <summary>
/// kiem-tra-dap-dat: đối chiếu số liệu dự án đập đất giả lập trên website với đáp án (mô hình tất định – không cần tệp đáp án):
/// đủ mốc 5 phút (MC4-DBH02 đứt dây 5–7/12 PHẢI thiếu), Hz đúng từng mốc, giá trị kỹ thuật = công thức hãng tính từ Hz/°C trên máy chủ (chuỗi nghiêng cộng dồn),
/// gần giá trị chọn trước; lũ 25–28/11 làm áp lực đẩy nổi dưới ngưỡng tràn vượt ngưỡng vàng. Ghi kiem-tra-dap-dat-*.csv (các điểm lệch).
/// </summary>
public static class KiemTraDapDat
{
    public static async Task<int> RunAsync(Options o, CancellationToken ct)
    {
        using var api = new PlatformApi(o.Server);
        await api.LoginAsync(ct);
        var project = (await api.GetAsync("/api/v1/projects", ct)).EnumerateArray().FirstOrDefault(p => p.GetProperty("code").GetString() == DapDatModel.ProjectCode);
        if (project.ValueKind != JsonValueKind.Object) throw new InvalidOperationException($"Chưa có dự án {DapDatModel.ProjectCode} trên {o.Server}.");
        var pid = project.GetProperty("projectId").GetString()!;
        var start = o.DemoStart ?? DapDatModel.DefaultStart;
        // LiveFrom thật nằm trên VPS → bỏ phần so với giá trị chọn trước ở 2 cảm biến có kịch bản chạy thật (MC3-PZ05 thứ Ba, Q-03 xu thế)
        var sc = new DapDatModel.Scenario(start, DateTimeOffset.MaxValue);
        var to = DateTimeOffset.UtcNow - TimeSpan.FromMinutes(15);
        var meas = (await api.GetAsync($"/api/v1/projects/{pid}/data/measurements", ct)).EnumerateArray()
            .GroupBy(m => m.GetProperty("code").GetString()!).ToDictionary(g => g.Key, g => g.First().GetProperty("measurementId").GetString()!);
        var site = new DapDatSite(sc);
        var marks = ((IDemoSite)site).Marks(start, to).ToList();
        var markSet = marks.ToHashSet();
        var bad = new List<string> { "cam_bien,thoi_diem_vn,muc,may_chu,dap_an" };
        int expected = 0, got = 0, missing = 0, extra = 0, hzBad = 0, engBad = 0, targetBad = 0, gapOk = 0, gapBad = 0, checkedPts = 0;
        Console.WriteLine($"Đối chiếu {DapDatModel.Signals.Count} kênh × {marks.Count} mốc 5 phút ({DapDatModel.Local(start):dd/MM/yyyy} → {DapDatModel.Local(to):dd/MM/yyyy HH:mm})…");
        var n = 0;
        async Task<Dictionary<DateTimeOffset, double?>> S(string code, bool all) => meas.TryGetValue(code, out var id)
            ? (await BaoCao.SeriesAsync(api, pid, id, start.AddMinutes(-1), to, all, ct)).GroupBy(x => x.T).ToDictionary(g => g.Key, g => g.First().V) : [];
        foreach (var sensor in DapDatModel.Sensors)
        {
            if (++n % 10 == 0) Console.WriteLine($"  … {n}/{DapDatModel.Sensors.Count} điểm đo");
            var series = new Dictionary<string, (Dictionary<DateTimeOffset, double?> Hz, Dictionary<DateTimeOffset, double?> T, Dictionary<DateTimeOffset, double?> E)>();
            foreach (var g in sensor.Signals) series[g.Output] = (await S(g.Output + "-F", true), await S(g.Output + "-T", true), await S(g.Output, false));
            var skipTarget = sensor.Name is DapDatModel.AlarmSensor or DapDatModel.TrendSensor;
            foreach (var m in marks)
            {
                if (sc.WireBroken(sensor.Name, m))
                {
                    foreach (var g in sensor.Signals) if (series[g.Output].Hz.ContainsKey(m)) { gapBad++; bad.Add(Row(g, m, "CO_SO_LIEU_O_KHOANG_PHAI_THIEU", null, null)); } else gapOk++;
                    continue;
                }
                var sent = new Dictionary<string, (double? Hz, double? C)>();
                foreach (var g in sensor.Signals)
                {
                    expected++;
                    var (hz, tc, _) = series[g.Output];
                    if (!hz.TryGetValue(m, out var h)) { missing++; if (missing <= 2000) bad.Add(Row(g, m, "THIEU", null, null)); continue; }
                    got++;
                    sent[g.Output] = (h, tc.GetValueOrDefault(m));
                    var r = DapDatModel.Read(sc, g, m);
                    if (!skipTarget && Math.Abs(h!.Value - r.Hz!.Value) > 0.01) { hzBad++; bad.Add(Row(g, m, "HZ", h, r.Hz)); }
                }
                if (sent.Count != sensor.Signals.Count) continue;
                foreach (var g in sensor.Signals)
                {
                    var mine = DapDatModel.Expected(g, sent);
                    if (mine is null) continue;
                    checkedPts++;
                    var server = series[g.Output].E.GetValueOrDefault(m);
                    if (server is not { } v || Math.Abs(v - mine.Value) > 1e-6 * Math.Max(1, Math.Abs(mine.Value)) + 5e-4) { engBad++; bad.Add(Row(g, m, "GIA_TRI_KY_THUAT", server, mine)); }
                    else if (!skipTarget)
                    {
                        var target = DapDatModel.Read(sc, g, m).Target;
                        var step = Math.Abs((VwModel.Forward(g, sent[g.Output].Hz + 0.1, sent[g.Output].C) ?? 0) - (VwModel.Forward(g, sent[g.Output].Hz, sent[g.Output].C) ?? 0));
                        var tol = sensor.Quantity == "HEAD" ? step / 9.80665 : step;
                        if (Math.Abs(v - target) > tol * sensor.Signals.Count + 0.05 + 0.002 * Math.Abs(target)) { targetBad++; bad.Add(Row(g, m, "XA_GIA_TRI_CHON", v, target)); }
                    }
                }
            }
            foreach (var g in sensor.Signals) extra += series[g.Output].Hz.Keys.Count(k => k >= start && k <= to && !markSet.Contains(k));
        }
        // lũ 25–28/11: TR-AD01 / TR-AD02 (dưới ngưỡng tràn) vượt ngưỡng vàng ở giá trị trên máy chủ
        var flood = new List<string>();
        foreach (var name in new[] { "TR-AD01", "TR-AD02" })
        {
            var g = DapDatModel.Signals.Single(x => x.Output == name);
            if (!meas.TryGetValue(name, out var id)) continue;
            var ser = await BaoCao.SeriesAsync(api, pid, id, start.AddDays(5), start.AddDays(10), false, ct);
            if (ser.Any(x => x.V > g.Thresholds!.Value.Y)) flood.Add(name);
        }
        Directory.CreateDirectory(o.Dir);
        var csv = Path.Combine(o.Dir, $"kiem-tra-dap-dat-{DateTime.Now:yyyyMMdd-HHmm}.csv");
        await File.WriteAllLinesAsync(csv, bad, new UTF8Encoding(true), ct);
        bool Ok(bool c, string text) { Console.ForegroundColor = c ? ConsoleColor.Green : ConsoleColor.Red; Console.WriteLine((c ? "ĐẠT       " : "KHÔNG ĐẠT ") + text); Console.ResetColor(); return c; }
        var pass = true;
        var tailMissing = 3 * DapDatModel.Signals.Count; // 3 mốc gần nhất có thể còn trên đường gửi
        pass &= Ok(missing <= tailMissing, $"Đủ mốc 5 phút: {got}/{expected} có số liệu, thiếu {missing} (cho phép ≤ {tailMissing} ở 3 mốc gần nhất); thừa {extra}");
        pass &= Ok(gapBad == 0 && gapOk > 0, $"Khoảng PHẢI thiếu (MC4-DBH02 đứt dây): {gapOk} mốc thiếu đúng, {gapBad} mốc sai");
        pass &= Ok(hzBad == 0, $"Tần số (Hz) đúng đáp án từng mốc: lệch {hzBad}");
        pass &= Ok(engBad == 0, $"Giá trị kỹ thuật = công thức hãng tính từ Hz/°C trên máy chủ: {checkedPts} điểm, lệch {engBad}");
        pass &= Ok(targetBad == 0, $"Gần giá trị chọn trước (sai số làm tròn 0,1 Hz): lệch {targetBad}");
        pass &= Ok(flood.Count == 2, $"Lũ 25–28/11: áp lực đẩy nổi dưới ngưỡng tràn vượt ngưỡng vàng – {flood.Count}/2 ({string.Join(", ", flood)})");
        Console.WriteLine($"Chi tiết lệch: {csv}");
        Console.WriteLine(pass ? "KẾT LUẬN: ĐẠT" : "KẾT LUẬN: KHÔNG ĐẠT – gửi tệp csv cho Claude");
        return pass ? 0 : 3;
    }

    private static string Row(VwSignal s, DateTimeOffset m, string what, double? server, double? truth) =>
        string.Join(",", s.Output, DapDatModel.Local(m).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), what,
            server?.ToString("0.######", CultureInfo.InvariantCulture) ?? "", truth?.ToString("0.######", CultureInfo.InvariantCulture) ?? "");
}
