using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AitoGSM.Contracts.Edge;
using AitoGSM.Contracts.Ingestion;

namespace AitoGSM.GiaLap;

/// <summary>
/// QM-15 – bộ chạy thử tải. Đóng vai máy thu thập ảo THU-TAI-GIALAP: lấy cấu hình qua GET /api/v1/edge/configuration (khóa máy tự sinh, lưu trong --thu-muc),
/// gửi lô chuẩn qua đường tiếp nhận CHÍNH THỨC POST /api/v1/ingestion/batches (429 → chờ Retry-After rồi gửi lại đúng lô đó; 503 → chờ 5 s).
/// Đo: tốc độ, tỷ lệ 429 / lỗi, trễ «đo → có trong API», trễ «đo → cảnh báo», thời gian xử lý xong gửi bù, thời gian truy vấn dài hạn, đối chiếu số mẫu.
/// Báo cáo: &lt;thu-muc&gt;/thu-tai/lan-&lt;giờ&gt;-&lt;chế độ&gt;/bao-cao.md + bao-cao.csv.
/// </summary>
public static class ThuTai
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public static async Task<int> RunAsync(ThuTaiOptions o, CancellationToken ct)
    {
        if (o.Command == "xuat-du-an-thu-tai") return ThuTaiGoi.Export(o);
        if (o.ChayKho) return ChayKho(o);
        if (o.LoiDich is { } loi)
        {
            Console.ForegroundColor = ConsoleColor.Red; Console.WriteLine(loi); Console.ResetColor();
            return 3;
        }
        if (o.Command == "thu-tai-dang-ky") return await DangKyAsync(o, ct);
        return await ChayAsync(o, ct);
    }

    // ======================================================================= khóa máy + cấu hình
    private static string KeyPath(ThuTaiOptions o) => Path.Combine(o.ThuMuc, "thu-tai", "khoa-may.txt");

    private static string Key(ThuTaiOptions o)
    {
        var p = KeyPath(o);
        if (File.Exists(p)) return File.ReadAllText(p).Trim();
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        var key = "tt" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
        File.WriteAllText(p, key);
        return key;
    }

    private static HttpClient Client(Uri server, string key)
    {
        var h = new HttpClient(new SocketsHttpHandler { MaxConnectionsPerServer = 256, PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
        { BaseAddress = server, Timeout = TimeSpan.FromSeconds(180) };
        h.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
        h.DefaultRequestHeaders.Add("X-Aito-Machine", ThuTaiModel.MachineHost);
        h.DefaultRequestHeaders.UserAgent.ParseAdd("aito-gia-lap-thu-tai/1.0");
        return h;
    }

    private static async Task<EdgeConfiguration> ConfigAsync(HttpClient h, CancellationToken ct)
    {
        var r = await h.GetAsync("/api/v1/edge/configuration", ct);
        var body = await r.Content.ReadAsStringAsync(ct);
        if (!r.IsSuccessStatusCode) throw new InvalidOperationException($"GET /api/v1/edge/configuration → {(int)r.StatusCode}: {body}");
        return JsonSerializer.Deserialize<EdgeConfiguration>(body, Web) ?? throw new InvalidOperationException("Cấu hình rỗng.");
    }

    private static async Task<int> DangKyAsync(ThuTaiOptions o, CancellationToken ct)
    {
        using var h = Client(o.MayChu, Key(o));
        var c = await ConfigAsync(h, ct);
        Console.WriteLine($"Máy thu thập ảo {ThuTaiModel.MachineHost} đã đăng ký với {o.MayChu}. Khóa máy: {KeyPath(o)} (bí mật – KHÔNG đưa vào Git).");
        if (c.Signals.Count == 0)
            Console.WriteLine("Máy chưa gán dự án. Bước tiếp: aito-gia-lap xuat-du-an-thu-tai > goi.json rồi trên máy chủ: AITO_LY_DO=\"QM-15 thử tải\" AitoGSM.Api nhap-du-an - < goi.json");
        else
            Console.WriteLine($"Máy đã gán: {c.Signals.Count} nguồn tín hiệu, {c.Devices.Count} datalogger.");
        return 0;
    }

    // ======================================================================= chạy khô (không mạng)
    private static int ChayKho(ThuTaiOptions o)
    {
        var cfg = o.CauHinh;
        var dong = ThuTaiModel.DongGiaLap(cfg);
        var (marks, ten) = MocCuaCheDo(o, DateTimeOffset.UtcNow);
        var dongGui = LocCanhBao(o, dong);
        var lo = ThuTaiModel.LoTheoGateway(dongGui, marks.Take(Math.Max(1, o.LoToiDa)).ToList(), o.LoToiDa, ten).ToList();
        var mau = lo.Count > 0 ? Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(lo[0].Lo, ThuTaiModel.Json)) : 0;
        var perMark = dongGui.Count;
        var tongMau = (long)marks.Count * perMark;
        var moiGateway = Math.Max(1, perMark / cfg.Gateway);
        var mocMoiLo = Math.Max(1, o.LoToiDa / moiGateway);
        var soLo = (long)Math.Ceiling(marks.Count / (double)mocMoiLo) * cfg.Gateway;
        Console.WriteLine($"CHẠY KHÔ – {ThuTaiOptions.Ten(o.CheDo)}: {cfg.CamBien} cảm biến × {cfg.KenhMoiCamBien} kênh, {cfg.Gateway} gateway, chu kỳ {cfg.ChuKyPhut} phút");
        Console.WriteLine($"  {marks.Count:N0} mốc ({(marks.Count > 0 ? marks[0].ToString("u", CultureInfo.InvariantCulture) : "–")} → {(marks.Count > 0 ? marks[^1].ToString("u", CultureInfo.InvariantCulture) : "–")}), {perMark:N0} giá trị/mốc");
        Console.WriteLine($"  tổng {tongMau:N0} giá trị ≈ {soLo:N0} lô; lô đầu {lo.FirstOrDefault().Lo?.Readings.Count ?? 0:N0} giá trị ≈ {mau / 1024.0:N0} KB JSON");
        Console.WriteLine("  (không gửi gì – bỏ --chay-kho để chạy thật vào máy chủ thử)");
        return 0;
    }

    private static IReadOnlyList<ThuTaiDong> LocCanhBao(ThuTaiOptions o, IReadOnlyList<ThuTaiDong> dong) =>
        o.CheDo == ThuTaiCheDo.LichSu && !o.GomCanhBao ? dong.Where(d => !ThuTaiModel.LaCamBienCanhBao(d.CamBien)).ToList() : dong;

    /// <summary>Mốc của chế độ gửi bù / lịch sử (thường xuyên: mốc tới, tính khi chạy).</summary>
    private static (List<DateTimeOffset> Marks, string Ten) MocCuaCheDo(ThuTaiOptions o, DateTimeOffset now)
    {
        var ck = o.CauHinh.ChuKy;
        switch (o.CheDo)
        {
            case ThuTaiCheDo.GuiBu:
            {
                var den = ThuTaiModel.LamTronXuong(o.Den ?? now, ck);
                return (ThuTaiModel.MocDo(den - TimeSpan.FromHours(o.GioBu), den, ck).ToList(), "gui-bu");
            }
            case ThuTaiCheDo.LichSu:
            {
                var den = ThuTaiModel.LamTronXuong(o.Den ?? now, ck);
                var tu = o.Tu ?? den.AddDays(-365);
                return (ThuTaiModel.MocDo(tu, den, ck).ToList(), "lich-su");
            }
            default:
                return (ThuTaiModel.MocDo(now, now + TimeSpan.FromHours(o.Gio), ck).ToList(), "thuong-xuyen");
        }
    }

    // ======================================================================= chạy thật
    private static async Task<int> ChayAsync(ThuTaiOptions o, CancellationToken ct)
    {
        var cfg = o.CauHinh;
        using var h = Client(o.MayChu, Key(o));
        var edge = await ConfigAsync(h, ct);
        var (dongTatCa, boQua) = ThuTaiModel.DongTuCauHinh(edge, cfg);
        foreach (var b in boQua.Take(10)) Console.WriteLine("  bỏ qua: " + b);
        if (boQua.Count > 10) Console.WriteLine($"  … và {boQua.Count - 10} nguồn khác bị bỏ qua");
        if (dongTatCa.Count == 0)
            throw new InvalidOperationException($"Máy {ThuTaiModel.MachineHost} không có nguồn nào thuộc dự án GIALAP… (cảm biến TT-xxxx trên gateway GLTT…). Chạy thu-tai-dang-ky rồi nhap-du-an gói xuat-du-an-thu-tai.");
        var dong = LocCanhBao(o, dongTatCa);
        var soCamBien = dong.Select(d => d.CamBien).Distinct().Count();
        var soGateway = dong.Select(d => d.Gateway).Distinct().Count();
        var minFrom = edge.Signals.Where(s => dong.Any(d => d.SignalSourceId == s.SignalSourceId)).Select(s => s.EffectiveFrom).DefaultIfEmpty(DateTimeOffset.MinValue).Max();

        var stamp = DateTimeOffset.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var dir = Path.Combine(o.ThuMuc, "thu-tai", $"lan-{stamp}-{ThuTaiOptions.Ten(o.CheDo)}");
        Directory.CreateDirectory(dir);
        using var logFile = new StreamWriter(Path.Combine(dir, "nhat-ky.txt"), append: true, Encoding.UTF8) { AutoFlush = true };
        var log = new Tee(Console.Out, logFile);
        log.WriteLine($"Thử tải QM-15 – {ThuTaiOptions.Ten(o.CheDo)} → {o.MayChu}: {soCamBien} cảm biến, {dong.Count} nguồn, {soGateway} gateway, chu kỳ {cfg.ChuKyPhut} phút. Thư mục: {dir}");

        PlatformApi? api = null;
        if (o.DangNhap)
        {
            api = new PlatformApi(o.MayChu);
            await api.LoginAsync(ct);
        }
        var tk = new ThuTaiThongKe();
        var sender = new Sender(h, tk, o.TocDo, log);
        var projectId = dong[0].ProjectId;
        var mau = ChonMau(dong, o.MauDoTre);
        tk.Bat();
        try
        {
            switch (o.CheDo)
            {
                case ThuTaiCheDo.ThuongXuyen: await ThuongXuyenAsync(o, dong, sender, api, projectId, mau, tk, log, ct); break;
                case ThuTaiCheDo.GuiBu:
                case ThuTaiCheDo.LichSu:
                {
                    var (marks, ten) = MocCuaCheDo(o, DateTimeOffset.UtcNow);
                    if (marks.Count == 0) throw new InvalidOperationException("Không có mốc nào trong khoảng đã chọn.");
                    if (marks[0] < minFrom) log.WriteLine($"⚠ Mốc đầu {marks[0]:u} sớm hơn hiệu lực ánh xạ {minFrom:u} – máy chủ sẽ từ chối phần trước đó (xuất lại gói với --bat-dau sớm hơn).");
                    await DonAsync(o, dong, marks, ten, sender, api, projectId, mau, tk, log, ct);
                    break;
                }
            }
        }
        catch (OperationCanceledException) { log.WriteLine("Dừng sớm theo yêu cầu."); }
        tk.Dung();
        if (api is not null)
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(10));
            try { await CanhBaoAsync(api, projectId, tk.BatDau, tk, log, cts.Token); }
            catch (Exception e) when (e is InvalidOperationException or HttpRequestException or OperationCanceledException) { log.WriteLine("Không đọc được cảnh báo: " + e.Message); }
            if (o.CheDo == ThuTaiCheDo.LichSu)
            {
                try { await TruyVanDaiHanAsync(api, projectId, dong, o, tk, log, cts.Token); }
                catch (Exception e) when (e is InvalidOperationException or HttpRequestException or OperationCanceledException) { log.WriteLine("Không đo được truy vấn dài hạn: " + e.Message); }
            }
            api.Dispose();
        }
        var md = tk.Markdown(ThuTaiOptions.Ten(o.CheDo), o.MayChu, cfg.ChuKy, cfg with { CamBien = soCamBien, Gateway = soGateway });
        await File.WriteAllTextAsync(Path.Combine(dir, "bao-cao.md"), md, Encoding.UTF8, CancellationToken.None);
        await File.WriteAllTextAsync(Path.Combine(dir, "bao-cao.csv"), tk.Csv(), new UTF8Encoding(true), CancellationToken.None);
        log.WriteLine(md);
        log.WriteLine($"Báo cáo: {Path.Combine(dir, "bao-cao.md")} + bao-cao.csv");
        return tk.SoLoi == 0 ? 0 : 4;
    }

    /// <summary>Mẫu đo độ trễ: kênh tần số của N cảm biến rải đều các gateway (kèm cảm biến cảnh báo đầu tiên nếu có).</summary>
    private static IReadOnlyList<ThuTaiDong> ChonMau(IReadOnlyList<ThuTaiDong> dong, int n)
    {
        var f = dong.Where(d => d.Loai == ThuTaiLoai.TanSo).OrderBy(d => d.CamBien).ToList();
        if (f.Count == 0 || n <= 0) return [];
        return Enumerable.Range(0, Math.Min(n, f.Count)).Select(i => f[(int)((long)i * f.Count / Math.Min(n, f.Count))]).Distinct().ToList();
    }

    // ----------------------------------------------------------------------- thường xuyên
    private static async Task ThuongXuyenAsync(ThuTaiOptions o, IReadOnlyList<ThuTaiDong> dong, Sender sender, PlatformApi? api, Guid projectId,
        IReadOnlyList<ThuTaiDong> mau, ThuTaiThongKe tk, TextWriter log, CancellationToken ct)
    {
        var ck = o.CauHinh.ChuKy;
        var end = DateTimeOffset.UtcNow + TimeSpan.FromHours(o.Gio);
        var probes = new List<Task>();
                var song = o.SongSong ?? int.MaxValue;
        for (var mark = ThuTaiModel.LamTronLen(DateTimeOffset.UtcNow.AddSeconds(1), ck); mark < end; mark += ck)
        {
            var wait = mark - DateTimeOffset.UtcNow;
            if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);
            var lo = ThuTaiModel.LoTheoGateway(dong, [mark], o.LoToiDa, "thuong-xuyen").ToList();
            var sw = Stopwatch.StartNew();
            using var gate = new SemaphoreSlim(Math.Min(song, Math.Max(1, lo.Count)));
            await Task.WhenAll(lo.Select(async x =>
            {
                var lech = o.LechGiay > 0 ? TimeSpan.FromMilliseconds(Random.Shared.Next(o.LechGiay * 1000)) : TimeSpan.Zero;
                await Task.Delay(lech, ct);
                await gate.WaitAsync(ct);
                try { await sender.SendAsync(x.Lo, ct); } finally { gate.Release(); }
            }));
            tk.GhiDoTre("gui-xong-moc", DateTimeOffset.UtcNow - mark);
            log.WriteLine($"── {mark.ToOffset(TimeSpan.FromHours(7)):HH:mm} gửi {lo.Count} lô / {lo.Sum(x => x.Lo.Readings.Count)} giá trị trong {sw.Elapsed.TotalSeconds:0.0} s · tổng {tk.SoYeuCau} yêu cầu, 429: {tk.So429}, lỗi: {tk.SoLoi}");
            if (api is not null && mau.Count > 0)
            {
                var m = mark;
                probes.Add(Task.Run(() => DoTreApiAsync(api, projectId, mau, m, m, ck, tk, ct), ct));
            }
        }
        await Task.WhenAll(probes);
    }

    /// <summary>Hỏi API tới khi mốc <paramref name="cuoi"/> của từng chuỗi mẫu đọc được (tối đa 1 chu kỳ + 2 phút) → trễ «đo → có trong API».</summary>
    private static async Task DoTreApiAsync(PlatformApi api, Guid projectId, IReadOnlyList<ThuTaiDong> mau, DateTimeOffset cuoi, DateTimeOffset goc, TimeSpan han,
        ThuTaiThongKe tk, CancellationToken ct)
    {
        var deadline = DateTimeOffset.UtcNow + han + TimeSpan.FromMinutes(2);
        var con = mau.ToList();
        while (con.Count > 0 && DateTimeOffset.UtcNow < deadline && !ct.IsCancellationRequested)
        {
            foreach (var d in con.ToList())
            {
                try
                {
                    if (await SoMauAsync(api, projectId, d.MeasurementId, cuoi, cuoi, ct) > 0) { tk.GhiDoTre("do-api", DateTimeOffset.UtcNow - goc); con.Remove(d); }
                }
                catch (InvalidOperationException) { /* kho chuỗi thời gian bận – hỏi lại */ }
            }
            if (con.Count > 0) await Task.Delay(TimeSpan.FromSeconds(2), ct);
        }
        foreach (var d in con) tk.GhiChu("khong_thay_trong_han", $"{d.MaPhepDo} @ {cuoi:u}");
    }

    private static async Task<long> SoMauAsync(PlatformApi api, Guid projectId, Guid measurementId, DateTimeOffset tu, DateTimeOffset den, CancellationToken ct)
    {
        var f = Uri.EscapeDataString(tu.AddSeconds(-1).ToString("O", CultureInfo.InvariantCulture));
        var t = Uri.EscapeDataString(den.AddSeconds(1).ToString("O", CultureInfo.InvariantCulture));
        var r = await api.GetAsync($"/api/v1/projects/{projectId}/data/readings?measurementId={measurementId}&from={f}&to={t}&limit=1", ct);
        return r.TryGetProperty("total", out var n) ? n.GetInt64() : 0;
    }

    // ----------------------------------------------------------------------- gửi bù / lịch sử
    private static async Task DonAsync(ThuTaiOptions o, IReadOnlyList<ThuTaiDong> dong, IReadOnlyList<DateTimeOffset> marks, string ten, Sender sender, PlatformApi? api,
        Guid projectId, IReadOnlyList<ThuTaiDong> mau, ThuTaiThongKe tk, TextWriter log, CancellationToken ct)
    {
        var lo = ThuTaiModel.LoTheoGateway(dong, marks, o.LoToiDa, ten).GroupBy(x => x.Gateway).ToList();
        var tong = lo.Sum(g => g.Count());
        var song = o.SongSong ?? (o.CheDo == ThuTaiCheDo.GuiBu ? lo.Count : 8);
        log.WriteLine($"{(o.CheDo == ThuTaiCheDo.GuiBu ? "Gửi bù" : "Nạp lịch sử")}: {marks.Count:N0} mốc {marks[0]:u} → {marks[^1]:u}, {tong:N0} lô, {lo.Count} gateway (song song {song}), tốc độ {(o.TocDo > 0 ? o.TocDo + " lô/s" : "không giới hạn")}");
        var batDau = DateTimeOffset.UtcNow;
        long done = 0;
        using var gate = new SemaphoreSlim(Math.Max(1, song));
        using var progressCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var progress = Task.Run(async () =>
        {
            while (!progressCts.IsCancellationRequested)
            {
                try { await Task.Delay(TimeSpan.FromSeconds(15), progressCts.Token); } catch (OperationCanceledException) { break; }
                var d = Interlocked.Read(ref done);
                var el = DateTimeOffset.UtcNow - batDau;
                var eta = d > 0 ? TimeSpan.FromSeconds(el.TotalSeconds * (tong - d) / d) : TimeSpan.Zero;
                log.WriteLine($"  … {d:N0}/{tong:N0} lô, {tk.SoMauDaGui:N0} giá trị, {tk.SoMauDaGui / Math.Max(1, el.TotalSeconds):N0} giá trị/s, 429: {tk.So429}, lỗi: {tk.SoLoi}, còn ≈ {eta:hh\\:mm\\:ss}");
            }
        }, CancellationToken.None);
        // mỗi gateway gửi TUẦN TỰ theo thời gian (cũ trước) như thiết bị thật gửi bù; các gateway song song
        await Task.WhenAll(lo.Select(async g =>
        {
            await gate.WaitAsync(ct);
            try
            {
                foreach (var x in g) { await sender.SendAsync(x.Lo, ct); Interlocked.Increment(ref done); }
            }
            finally { gate.Release(); }
        }));
        await progressCts.CancelAsync();
        await progress;
        var guiXong = DateTimeOffset.UtcNow - batDau;
        tk.GhiChu("gui_xong_giay", guiXong.TotalSeconds.ToString("0.#", CultureInfo.InvariantCulture));
        log.WriteLine($"Đã gửi xong sau {guiXong:hh\\:mm\\:ss}. Chờ máy chủ xử lý (tối đa {o.ChoToiDa} phút)…");
        if (api is null || mau.Count == 0) return;
        // xử lý xong = mọi chuỗi mẫu có đủ số mốc trong khoảng (không mất mẫu) – đối chiếu số đã gửi với số trong kho
        var deadline = DateTimeOffset.UtcNow + TimeSpan.FromMinutes(o.ChoToiDa);
        var con = mau.ToDictionary(d => d, _ => 0L);
        while (con.Count > 0 && DateTimeOffset.UtcNow < deadline)
        {
            foreach (var d in con.Keys.ToList())
            {
                try
                {
                    var n = await SoMauAsync(api, projectId, d.MeasurementId, marks[0], marks[^1], ct);
                    con[d] = n;
                    if (n >= marks.Count) con.Remove(d);
                }
                catch (InvalidOperationException) { }
            }
            if (con.Count > 0) await Task.Delay(TimeSpan.FromSeconds(5), ct);
        }
        var xuLy = DateTimeOffset.UtcNow - batDau;
        if (con.Count == 0)
        {
            tk.GhiChu("xu_ly_xong_giay", xuLy.TotalSeconds.ToString("0.#", CultureInfo.InvariantCulture));
            tk.GhiChu("doi_chieu_mau", $"ĐẠT – {mau.Count} chuỗi mẫu đủ {marks.Count} mốc");
            log.WriteLine($"Máy chủ xử lý xong sau {xuLy:hh\\:mm\\:ss} (từ lúc bắt đầu gửi); {mau.Count} chuỗi mẫu đủ {marks.Count:N0} mốc.");
        }
        else
        {
            tk.GhiChu("doi_chieu_mau", $"CHƯA ĐẠT sau {o.ChoToiDa} phút – " + string.Join("; ", con.Select(kv => $"{kv.Key.MaPhepDo} {kv.Value}/{marks.Count}")));
            log.WriteLine("⚠ Hết thời gian chờ: " + string.Join("; ", con.Select(kv => $"{kv.Key.MaPhepDo} có {kv.Value:N0}/{marks.Count:N0}")));
        }
    }

    // ----------------------------------------------------------------------- cảnh báo + truy vấn
    /// <summary>Trễ «đo → cảnh báo» = DetectedAt − OpenedAt (OpenedAt = thời điểm đo của giá trị vượt ngưỡng) của hồ sơ cảnh báo cảm biến TT-xx50 từ lúc bắt đầu.</summary>
    private static async Task CanhBaoAsync(PlatformApi api, Guid projectId, DateTimeOffset tu, ThuTaiThongKe tk, TextWriter log, CancellationToken ct)
    {
        var f = Uri.EscapeDataString(tu.AddHours(-1).ToString("O", CultureInfo.InvariantCulture));
        var list = await api.GetAsync($"/api/v1/projects/{projectId}/alarms?from={f}", ct);
        var n = 0;
        foreach (var a in list.EnumerateArray())
        {
            var code = a.GetProperty("measurementCode").GetString();
            if (ThuTaiModel.SoCamBien(code) is not { } i || !ThuTaiModel.LaCamBienCanhBao(i)) continue;
            var opened = a.GetProperty("openedAt").GetDateTimeOffset();
            var detected = a.GetProperty("detectedAt").GetDateTimeOffset();
            if (detected < tu) continue;
            tk.GhiDoTre("do-canh-bao", detected - opened);
            n++;
        }
        var nham = list.EnumerateArray().Count(a => ThuTaiModel.SoCamBien(a.GetProperty("measurementCode").GetString()) is { } i && !ThuTaiModel.LaCamBienCanhBao(i)
            && a.GetProperty("detectedAt").GetDateTimeOffset() >= tu);
        tk.GhiChu("ho_so_canh_bao_tt_xx50", n.ToString(CultureInfo.InvariantCulture));
        tk.GhiChu("canh_bao_nham", nham.ToString(CultureInfo.InvariantCulture));
        log.WriteLine($"Cảnh báo: {n} hồ sơ ở cảm biến cảnh báo, {nham} cảnh báo nhầm ở cảm biến khác (phải = 0).");
    }

    /// <summary>Sau nạp lịch sử: đo thời gian API của các màn hình dài hạn (đồ thị 1 năm 1 / 10 cảm biến, Tổng quan, danh sách phép đo, trạng thái cảnh báo).</summary>
    private static async Task TruyVanDaiHanAsync(PlatformApi api, Guid projectId, IReadOnlyList<ThuTaiDong> dong, ThuTaiOptions o, ThuTaiThongKe tk, TextWriter log, CancellationToken ct)
    {
        async Task<TimeSpan> Do(string ten, string url)
        {
            var sw = Stopwatch.StartNew();
            await api.GetAsync(url, ct);
            sw.Stop();
            tk.GhiChu($"truy_van_{ten}_ms", sw.Elapsed.TotalMilliseconds.ToString("0", CultureInfo.InvariantCulture));
            log.WriteLine($"  {ten}: {sw.Elapsed.TotalMilliseconds:0} ms");
            return sw.Elapsed;
        }
        log.WriteLine("Thời gian truy vấn dài hạn (API, chưa gồm vẽ trên trình duyệt):");
        var meas = await api.GetAsync($"/api/v1/projects/{projectId}/data/measurements", ct);
        await Do("danh_sach_phep_do", $"/api/v1/projects/{projectId}/data/measurements");
        var names = dong.Select(d => ThuTaiModel.TenCamBien(d.CamBien)).Distinct().ToHashSet(StringComparer.Ordinal);
        var eng = meas.EnumerateArray().Where(m => names.Contains(m.GetProperty("code").GetString() ?? "")).Select(m => m.GetProperty("measurementId").GetString()!).ToList();
        var den = ThuTaiModel.LamTronXuong(o.Den ?? DateTimeOffset.UtcNow, o.CauHinh.ChuKy);
        var tu = den.AddDays(-365);
        var (f, t) = (Uri.EscapeDataString(tu.ToString("O", CultureInfo.InvariantCulture)), Uri.EscapeDataString(den.ToString("O", CultureInfo.InvariantCulture)));
        if (eng.Count > 0)
        {
            await Do("do_thi_1_nam_1_cam_bien", $"/api/v1/projects/{projectId}/data/series?ids={eng[0]}&from={f}&to={t}");
            await Do("do_thi_1_nam_10_cam_bien", $"/api/v1/projects/{projectId}/data/series?ids={string.Join(',', eng.Take(10))}&from={f}&to={t}");
            await Do("do_thi_1_nam_10_cam_bien_theo_ngay", $"/api/v1/projects/{projectId}/data/series?ids={string.Join(',', eng.Take(10))}&from={f}&to={t}&res=DAY");
        }
        await Do("tong_quan_du_an", $"/api/v1/projects/{projectId}/overview");
        await Do("trang_thai_canh_bao", $"/api/v1/projects/{projectId}/alarm-states");
        await Do("tong_quan_chung", "/api/v1/overview/summary");
    }

    // ======================================================================= gửi lô
    /// <summary>Gửi một lô: 429 → chờ Retry-After rồi gửi lại ĐÚNG lô đó; 503 → chờ 5 s; lỗi mạng → chờ 5 s (tối đa 30 lần). Giới hạn tốc độ toàn cục tùy chọn.</summary>
    private sealed class Sender(HttpClient http, ThuTaiThongKe tk, double tocDo, TextWriter log)
    {
        private readonly Lock _gate = new();
        private DateTimeOffset _next = DateTimeOffset.MinValue;
        private int _loiIn;

        private async Task PaceAsync(CancellationToken ct)
        {
            if (tocDo <= 0) return;
            TimeSpan wait;
            lock (_gate)
            {
                var now = DateTimeOffset.UtcNow;
                var slot = _next > now ? _next : now;
                _next = slot + TimeSpan.FromSeconds(1 / tocDo);
                wait = slot - now;
            }
            if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);
        }

        public async Task SendAsync(CanonicalReadingBatch lo, CancellationToken ct)
        {
            var body = JsonSerializer.SerializeToUtf8Bytes(lo, ThuTaiModel.Json);
            tk.GhiMauGui(lo.Readings.Count);
            for (var attempt = 1; attempt <= 30; attempt++)
            {
                await PaceAsync(ct);
                var sw = Stopwatch.StartNew();
                HttpResponseMessage r;
                try
                {
                    using var content = new ByteArrayContent(body);
                    content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                    r = await http.PostAsync("/api/v1/ingestion/batches", content, ct);
                }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
                {
                    tk.GhiLo(0, 0, sw.Elapsed);
                    In($"lỗi mạng: {e.Message}");
                    await Task.Delay(TimeSpan.FromSeconds(5), ct);
                    continue;
                }
                using (r)
                {
                    var code = (int)r.StatusCode;
                    if (r.IsSuccessStatusCode)
                    {
                        var receipt = await r.Content.ReadFromJsonAsync<BatchReceipt>(ct);
                        var dup = receipt?.Readings.Count(x => x.Status == ReadingStatuses.Duplicate) ?? 0;
                        var bad = receipt?.Readings.Count(x => x.Status is ReadingStatuses.Rejected or ReadingStatuses.Quarantined or ReadingStatuses.Conflict) ?? 0;
                        var accepted = code == 200 ? 0 : receipt?.AcceptedCount ?? 0; // 200 = lô đã nhận trước đó
                        tk.GhiLo(code, accepted, sw.Elapsed, code == 200 ? lo.Readings.Count : dup, bad);
                        if (bad > 0) In($"lô {lo.BatchId}: {bad} giá trị bị từ chối/cách ly – vd. {receipt!.Readings.First(x => x.Status is not (ReadingStatuses.Accepted or ReadingStatuses.Duplicate)).Code}");
                        return;
                    }
                    tk.GhiLo(code, 0, sw.Elapsed);
                    if (code == (int)HttpStatusCode.TooManyRequests)
                    {
                        var ra = r.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(int.TryParse(r.Headers.TryGetValues("Retry-After", out var v) ? v.FirstOrDefault() : null, out var s) ? s : 5);
                        await Task.Delay(ra, ct);
                        continue;
                    }
                    if (code == (int)HttpStatusCode.ServiceUnavailable) { await Task.Delay(TimeSpan.FromSeconds(5), ct); continue; }
                    In($"lô {lo.BatchId} → {code}: {Cut(await r.Content.ReadAsStringAsync(ct))}");
                    return; // 4xx khác: không gửi lại (lỗi hợp đồng / quyền)
                }
            }
            In($"lô {lo.BatchId}: bỏ sau 30 lần thử");
        }

        private void In(string s) { if (Interlocked.Increment(ref _loiIn) <= 50) log.WriteLine("  ⚠ " + s); }
        private static string Cut(string s) => s.Length > 300 ? s[..300] + "…" : s;
    }
}
