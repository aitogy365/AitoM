using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using AitoGSM.GiaLap;

// aito-gia-lap – giả lập thiết bị cho AitoGSM (Phase 1: 30 cảm biến Seneca Z-8AI qua Ethernet/Modbus TCP, chủ dự án duyệt 26/11/2026).
//   tao-du-an  : tạo dự án "GIẢ LẬP – Z-8AI (Phase 1)" trên website (đăng nhập quản trị)
//   chay       : chạy 4 Z-8AI ảo (mặc định 8 giờ) – máy thu thập thật đọc qua Modbus TCP
//   bao-cao    : đối chiếu đáp án với số liệu trên máy chủ → bao-cao.html + bao-cao.csv (ĐẠT / KHÔNG ĐẠT) – lần chạy mới nhất, Phase 1 hoặc Phase 2
// Phase 2 (chủ dự án duyệt 27/11/2026): 150 cảm biến dây rung trên 5 Geositer VW-RTU + 5 Huasi DCT20S tự gửi TCP tới máy thu thập.
//   tao-du-an-vw : tạo dự án "GIẢ LẬP – Dây rung (Phase 2)"
//   chay-vw      : chạy 10 datalogger dây rung ảo (mặc định 8 giờ)
// Dự án MẪU để quảng cáo (chủ dự án duyệt 27/11/2026): đập đất hồ chứa giả định, 100 cảm biến dây rung trên 7 DCT20S, 10 tháng lịch sử + đo mỗi giờ mãi mãi.
//   demo-thiet-bi : (trên VPS, cạnh máy thu thập riêng) chạy 7 DCT20S ảo – nạp lịch sử rồi đo mỗi giờ
//   tao-du-an-mau : tạo dự án mẫu (hiệu lực từ ngày bắt đầu lịch sử), phiếu bảo trì, tài khoản xem cho khách
//   kiem-tra-mau  : đối chiếu số liệu trên website với đáp án
// Dự án MẪU 5 lỗ khoan (chủ dự án 04/12/2026): 5 lỗ sâu 30 m cách 5 m, mỗi lỗ 3 PZ + 1 extensometer + 1 nhiệt kế; 2 DCT20S, cùng máy thu thập GIA-LAP-DEMO.
//   xuat-du-an-lo-khoan : in gói nhập cho lệnh máy chủ "nhap-du-an -"
//   demo-thiet-bi --du-an lo-khoan : chạy 2 DCT20S ảo của dự án này (trên VPS)
// Bộ giả lập ĐẬP ĐẤT 150 VW (chủ dự án duyệt 20/12/2026): 11 DCT20S có 4G, đo mỗi 5 phút, 7 bản vẽ (TMB + MCD + 5 MCN), lịch sử từ 20/11/2026, tài khoản xem cho khách.
//   xuat-du-an-dap-dat : in gói nhập cho lệnh máy chủ "nhap-du-an -"
//   demo-thiet-bi --du-an dap-dat : chạy 11 DCT20S ảo (trên VPS)
//   kiem-tra-dap-dat   : đối chiếu số liệu trên website với đáp án
Console.OutputEncoding = Encoding.UTF8;
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
// AitoCamera R04 (30/11/2026): camera giả lập ONVIF + RTSP H.264 cho kiểm thử (KHÔNG thay thiết bị thật)
//   camera-gia-lap [--http 80] [--rtsp 554] [--tai-khoan aito] [--mat-khau ...] [--ten "Camera gia lap"]
if (args.Length > 0 && args[0] == "camera-gia-lap")
{
    string A(string k, string d) { var i = Array.IndexOf(args, k); return i > 0 && i + 1 < args.Length ? args[i + 1] : Environment.GetEnvironmentVariable("CAM_" + k.TrimStart('-').Replace('-', '_').ToUpperInvariant()) ?? d; }
    using var cc = new CancellationTokenSource(); Console.CancelKeyPress += (_, e) => { e.Cancel = true; cc.Cancel(); };
    return await CameraGiaLap.RunAsync(new CameraGiaLap.Config(int.Parse(A("--http", "80")), int.Parse(A("--rtsp", "554")), A("--tai-khoan", "aito"),
        A("--mat-khau", "AitoSim-2026"), A("--ten", "Camera gia lap")), cc.Token);
}
// QM-15 (21/12/2026): bộ THỬ TẢI 1000 cảm biến – thu-tai-dang-ky | xuat-du-an-thu-tai | thu-tai --che-do thuong-xuyen|gui-bu|lich-su (tai-lieu/quy-mo/QM-15-THU-TAI.md)
if (args.Length > 0 && ThuTaiOptions.Lenh.Contains(args[0]))
{
    var tt = ThuTaiOptions.Parse(args, Environment.GetEnvironmentVariable);
    if (tt is null) { Console.WriteLine(ThuTaiOptions.Help); return 1; }
    using var tc = new CancellationTokenSource(); Console.CancelKeyPress += (_, e) => { e.Cancel = true; tc.Cancel(); };
    try { return await ThuTai.RunAsync(tt, tc.Token); }
    catch (Exception e) when (e is InvalidOperationException or HttpRequestException or IOException or JsonException)
    {
        Console.ForegroundColor = ConsoleColor.Red; Console.WriteLine("Lỗi: " + e.Message); Console.ResetColor();
        return 2;
    }
}
var o = Options.Parse(args);
if (o is null) { Console.WriteLine(Options.Help); return 1; }
using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
try
{
    return o.Command switch
    {
        "tao-du-an" => await TaoDuAn.RunAsync(o, cts.Token),
        "chay" => await Chay.RunAsync(o, cts.Token),
        "tao-du-an-vw" => await TaoDuAnVw.RunAsync(o, cts.Token),
        "chay-vw" => await ChayVw.RunAsync(o, cts.Token),
        "demo-thiet-bi" => await DemoThietBi.RunAsync(o, cts.Token),
        "tao-du-an-mau" => await TaoDuAnMau.RunAsync(o, cts.Token),
        "xuat-du-an-mau" => TaoDuAnMau.Export(o),
        "xuat-du-an-lo-khoan" => LkModel.Export(o),
        "xuat-du-an-dap-dat" => DapDatGoi.Export(o),
        "kiem-tra-dap-dat" => await KiemTraDapDat.RunAsync(o, cts.Token),
        "kiem-tra-mau" => await KiemTraMau.RunAsync(o, cts.Token),
        "bao-cao" => RunKind.IsVw(o) ? await BaoCaoVw.RunAsync(o, cts.Token) : await BaoCao.RunAsync(o, cts.Token),
        _ => 1,
    };
}
catch (Exception e) when (e is InvalidOperationException or HttpRequestException or IOException or JsonException)
{
    Console.ForegroundColor = ConsoleColor.Red; Console.WriteLine("Lỗi: " + e.Message); Console.ResetColor();
    return 2;
}

namespace AitoGSM.GiaLap
{
    public sealed record Options(string Command, Uri Server, string Dir, string ModbusHost, int ModbusPort, double Hours, string? Run, int? PortArg = null)
    {
        /// <summary>Dự án mẫu: ngày bắt đầu lịch sử (--bat-dau yyyy-MM-dd, 00:00 giờ Việt Nam).</summary>
        public DateTimeOffset? DemoStart { get; init; }
        /// <summary>Dự án mẫu: tốc độ gửi bù tối đa (bản tin/giây/datalogger).</summary>
        public double Pace { get; init; } = 2;
        /// <summary>Dự án mẫu: email tài khoản xem cho khách (bỏ trống = không tạo).</summary>
        public string? ViewerEmail { get; init; }
        /// <summary>Cổng nhận trên máy thu thập cho Phase 2: VW-RTU = --cong (mặc định 5601), DCT20S = cổng kế tiếp.</summary>
        public (int Rtu, int Dct) VwPorts => PortArg is { } p ? (p, p + 1) : (5601, 5602);
        /// <summary>Dự án mẫu của demo-thiet-bi (--du-an thac-bac | lo-khoan).</summary>
        public string Site { get; init; } = IDemoSite.ThacBac;
        public static string DefaultDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "aito-gia-lap");

        public const string Help = """
            aito-gia-lap – giả lập thiết bị cho AitoGSM

            Phase 1 – 30 cảm biến Seneca Z-8AI (Modbus TCP):
              aito-gia-lap tao-du-an    [--may-chu https://monitoring.aitogy.vn] [--cong 5502]
              aito-gia-lap chay         [--gio 8] [--cong 5502] [--dia-chi 127.0.0.1]
            Phase 2 – 150 cảm biến dây rung (5 VW-RTU + 5 DCT20S tự gửi TCP):
              aito-gia-lap tao-du-an-vw [--may-chu https://monitoring.aitogy.vn] [--cong 5601]   (DCT20S dùng cổng kế tiếp)
              aito-gia-lap chay-vw      [--gio 8] [--cong 5601] [--dia-chi 127.0.0.1]
            Dự án mẫu quảng cáo – 100 cảm biến dây rung, 10 tháng + mỗi giờ (bộ giả lập chạy trên VPS):
              aito-gia-lap tao-du-an-mau [--may-chu …] [--bat-dau 2026-01-27] [--email-khach xem.mau@aitogy.vn]
              aito-gia-lap kiem-tra-mau  [--may-chu …]
              aito-gia-lap demo-thiet-bi [--dia-chi demo-collector] [--cong 5021] [--bat-dau 2026-01-27] [--toc-do 2] [--du-an thac-bac|lo-khoan|dap-dat]   (trên VPS)
            Dự án mẫu 5 lỗ khoan (25 cảm biến dây rung, lịch sử từ 01/09/2026 + mỗi giờ):
              aito-gia-lap xuat-du-an-lo-khoan [--bat-dau 2026-09-01]   (in gói nhập cho "AitoGSM.Api nhap-du-an -")
            Bộ giả lập đập đất 150 cảm biến dây rung (11 DCT20S 4G, mỗi 5 phút, 7 bản vẽ, lịch sử từ 20/11/2026):
              aito-gia-lap xuat-du-an-dap-dat [--bat-dau 2026-11-20] [--email-khach xem.dapdat@aitogy.vn | --khong-khach]
              aito-gia-lap kiem-tra-dap-dat   [--may-chu …] [--bat-dau 2026-11-20]
            Chung:
              aito-gia-lap bao-cao      [--lan <thư mục lần chạy>]   (mặc định: lần chạy mới nhất)
            Thử tải 1000 cảm biến (QM-15, chỉ dự án GIALAP…, mặc định http://localhost:8080 – xem tai-lieu/quy-mo/QM-15-THU-TAI.md):
              aito-gia-lap thu-tai-dang-ky | xuat-du-an-thu-tai | thu-tai --che-do thuong-xuyen|gui-bu|lich-su   ("aito-gia-lap thu-tai --help" xem tham số)

              --thu-muc <đường dẫn>   nơi lưu du-an.json và các lần chạy (mặc định %USERPROFILE%\aito-gia-lap)
            Xem HUONG-DAN.md cạnh chương trình.
            """;

        public static Options? Parse(string[] a)
        {
            if (a.Length == 0 || a[0] is not ("tao-du-an" or "chay" or "bao-cao" or "tao-du-an-vw" or "chay-vw" or "demo-thiet-bi" or "tao-du-an-mau" or "kiem-tra-mau" or "xuat-du-an-mau" or "xuat-du-an-lo-khoan" or "xuat-du-an-dap-dat" or "kiem-tra-dap-dat")) return null;
            string? Get(string k) { var i = Array.IndexOf(a, k); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }
            var server = new Uri(Get("--may-chu") ?? "https://monitoring.aitogy.vn");
            var hours = double.TryParse(Get("--gio"), NumberStyles.Float, CultureInfo.InvariantCulture, out var h) && h > 0 ? h : 8;
            var port = int.TryParse(Get("--cong"), out var p) && p is > 0 and < 65536 ? p : a[0] == "demo-thiet-bi" ? TaoDuAnMau.ListenPort : 5502;
            var site = Get("--du-an") ?? IDemoSite.ThacBac;
            DateTimeOffset? start = DateTime.TryParseExact(Get("--bat-dau"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                ? new DateTimeOffset(d, TimeSpan.FromHours(7))
                : a[0] == "xuat-du-an-lo-khoan" || (a[0] == "demo-thiet-bi" && site == IDemoSite.LoKhoan) ? LkModel.DefaultStart
                : a[0] is "xuat-du-an-dap-dat" or "kiem-tra-dap-dat" || (a[0] == "demo-thiet-bi" && site == IDemoSite.DapDat) ? DapDatModel.DefaultStart
                : a[0] is "demo-thiet-bi" or "tao-du-an-mau" or "xuat-du-an-mau" ? TaoDuAnMau.DefaultStart : null;
            var pace = double.TryParse(Get("--toc-do"), NumberStyles.Float, CultureInfo.InvariantCulture, out var pc) && pc is > 0 and <= 50 ? pc : 2;
            return new(a[0], server, Get("--thu-muc") ?? DefaultDir, Get("--dia-chi") ?? "127.0.0.1", port, hours, Get("--lan"),
                int.TryParse(Get("--cong"), out var pa) && pa is > 1023 and < 65535 ? pa : null)
            { DemoStart = start, Pace = pace, Site = site, ViewerEmail = Array.IndexOf(a, "--khong-khach") > 0 ? null
                : Get("--email-khach") ?? (a[0] == "tao-du-an-mau" ? "xem.mau@aitogy.vn" : a[0] == "xuat-du-an-dap-dat" ? DapDatModel.ViewerEmail : null) };
        }
    }

    /// <summary>Loại lần chạy (Phase 1 Z-8AI / Phase 2 dây rung) theo kich-ban.json của thư mục lần chạy.</summary>
    public static class RunKind
    {
        public const string Vw = "VW";

        /// <summary>Thư mục lần chạy: --lan, hoặc mới tạo nhất trong thư mục giả lập (cả hai phase).</summary>
        public static string Latest(Options o) => o.Run ?? Directory.GetDirectories(o.Dir, "lan-chay-*").OrderByDescending(Directory.GetCreationTimeUtc).FirstOrDefault()
            ?? throw new InvalidOperationException($"Chưa có lần chạy nào trong {o.Dir}.");

        public static bool IsVw(Options o)
        {
            var f = Path.Combine(Latest(o), "kich-ban.json");
            return File.Exists(f) && JsonDocument.Parse(File.ReadAllText(f)).RootElement.TryGetProperty("loai", out var k) && k.GetString() == Vw;
        }
    }

    public static class Chay
    {
        public static async Task<int> RunAsync(Options o, CancellationToken ct)
        {
            var clock = TimeProvider.System;
            var start = clock.GetUtcNow();
            var sc = Scenario.For(start, TimeSpan.FromHours(o.Hours));
            var dir = Path.Combine(o.Dir, "lan-chay-" + start.ToLocalTime().ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture));
            Directory.CreateDirectory(dir);
            await File.WriteAllTextAsync(Path.Combine(dir, "kich-ban.json"), JsonSerializer.Serialize(new
            {
                start = sc.Start, end = sc.End, hours = o.Hours, host = o.ModbusHost, port = o.ModbusPort, intervalSeconds = 300,
                alarm = new { sensor = Z8AiModel.Name(sc.AlarmSensor), from = sc.Start + sc.AlarmAt, to = sc.Start + sc.AlarmAt + sc.AlarmFor, milliamp = Z8AiModel.AlarmMilliamp },
                offline = new { unit = sc.OfflineUnit, from = sc.Start + sc.OfflineAt, to = sc.Start + sc.OfflineAt + sc.OfflineFor },
                loss = new { sensor = Z8AiModel.Name(sc.LossSensor), from = sc.Start + sc.LossAt, to = sc.Start + sc.LossAt + sc.LossFor, milliamp = Z8AiModel.LossMilliamp },
                seed = sc.Seed,
            }, new JsonSerializerOptions { WriteIndented = true }), ct);
            using var logFile = new StreamWriter(Path.Combine(dir, "nhat-ky.txt"), append: true, Encoding.UTF8) { AutoFlush = true };
            var log = new Tee(Console.Out, logFile);
            await using var slave = new ModbusTcpSlave(sc, IPAddress.Parse(o.ModbusHost), o.ModbusPort, Path.Combine(dir, "dap-an.csv"), clock, log);
            slave.Start();
            string L(DateTimeOffset t) => t.ToLocalTime().ToString("dd/MM HH:mm", CultureInfo.InvariantCulture);
            log.WriteLine($"Giả lập 4 Z-8AI (30 cảm biến) tại {o.ModbusHost}:{slave.Port} – từ {L(sc.Start)} đến {L(sc.End)} ({o.Hours:0.##} giờ). Thư mục: {dir}");
            log.WriteLine($"Kịch bản: {Z8AiModel.Name(sc.AlarmSensor)} vượt ngưỡng {L(sc.Start + sc.AlarmAt)}–{L(sc.Start + sc.AlarmAt + sc.AlarmFor)} · " +
                $"Z-8AI #{sc.OfflineUnit} không trả lời {L(sc.Start + sc.OfflineAt)}–{L(sc.Start + sc.OfflineAt + sc.OfflineFor)} · " +
                $"{Z8AiModel.Name(sc.LossSensor)} đứt dây {L(sc.Start + sc.LossAt)}–{L(sc.Start + sc.LossAt + sc.LossFor)}");
            log.WriteLine("Ctrl+C để dừng sớm. Không để máy ngủ.");
            try
            {
                var lastReads = -1L;
                while (clock.GetUtcNow() < sc.End)
                {
                    await Task.Delay(TimeSpan.FromMinutes(5) < sc.End - clock.GetUtcNow() ? TimeSpan.FromMinutes(5) : (sc.End - clock.GetUtcNow()) + TimeSpan.FromMilliseconds(50), ct);
                    var left = sc.End - clock.GetUtcNow();
                    log.WriteLine($"── {L(clock.GetUtcNow())}: {slave.DataReads} lần đọc số đo, {slave.Silenced} yêu cầu không trả lời (kịch bản), còn {Math.Max(0, left.TotalMinutes):0} phút");
                    // 5 phút không ai đọc = máy thu thập không chạy (chủ dự án mất 1 giờ chạy thử 27/11/2026 vì không thấy điều này)
                    if (slave.DataReads == lastReads && left > TimeSpan.Zero)
                        log.WriteLine("   ⚠ 5 phút qua KHÔNG có lần đọc nào – kiểm tra cửa sổ máy thu thập còn chạy không (lần chạy này sẽ thiếu số liệu).");
                    lastReads = slave.DataReads;
                }
            }
            catch (OperationCanceledException) { log.WriteLine("Dừng sớm theo yêu cầu."); }
            log.WriteLine($"Kết thúc: {slave.DataReads} lần đọc số đo. Chạy \"aito-gia-lap bao-cao\" sau khi máy thu thập gửi hết (khoảng 5 phút).");
            return 0;
        }
    }

    /// <summary>Ghi đồng thời ra màn hình và tệp nhật ký.</summary>
    internal sealed class Tee(TextWriter a, TextWriter b) : TextWriter
    {
        private readonly Lock _gate = new();
        public override Encoding Encoding => Encoding.UTF8;
        public override void WriteLine(string? value) { lock (_gate) { a.WriteLine(value); b.WriteLine(value); } }
        public override void Write(char value) { lock (_gate) { a.Write(value); b.Write(value); } }
    }
}
