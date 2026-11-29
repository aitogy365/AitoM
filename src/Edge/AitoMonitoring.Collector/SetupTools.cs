using System.Diagnostics;
using AitoMonitoring.Collector.Core;

namespace AitoMonitoring.Collector;

/// <summary>
/// Thiết lập đơn giản tại máy trạm (QĐ 25/11: không còn mã kết nối):
///   aito-collector            → lần đầu tự sinh khóa máy (ngầm, không hỏi gì), tự đăng ký lên website rồi chạy.
///   aito-collector cai-dich-vu / go-dich-vu → cài/gỡ dịch vụ Windows tự chạy cùng máy (cần quyền quản trị).
/// Windows: tệp khóa máy và spool mặc định ở C:\ProgramData\AitoCollector\ (không cần biến môi trường).
/// </summary>
public static class SetupTools
{
    public static readonly string[] Commands = ["cai-dich-vu", "go-dich-vu", "tu-chay-khi-dang-nhap"];
    public const string ServiceName = "aito-collector";
    public static string DataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "AitoCollector");

    /// <summary>Đường dẫn kiểu Linux trong appsettings (/etc/..., /var/lib/...) → thư mục ProgramData trên Windows.</summary>
    public const string DefaultServerUrl = "https://monitoring.aitogy.vn";

    public static void ApplyPlatformDefaults(CollectorOptions o)
    {
        // Bản phát hành một tệp (tải từ website) chạy không cần appsettings.json → mặc định máy chủ AitoMonitoring.
        if (string.IsNullOrWhiteSpace(o.ServerUrl)) o.ServerUrl = DefaultServerUrl;
        if (!OperatingSystem.IsWindows()) return;
        if (string.IsNullOrWhiteSpace(o.TokenFile) || o.TokenFile.StartsWith('/')) o.TokenFile = Path.Combine(DataDir, "token");
        if (string.IsNullOrWhiteSpace(o.SpoolPath) || o.SpoolPath.StartsWith('/')) o.SpoolPath = Path.Combine(DataDir, "spool", "aito-collector.db");
    }

    /// <summary>
    /// Khóa máy: chưa có thì tự sinh 32 byte ngẫu nhiên (base64url) và lưu. Máy chủ chỉ lưu bản băm. Tệp khóa cũ (mã kết nối trước đây)
    /// vẫn dùng tiếp – máy giữ nguyên dự án đang gán. Không bao giờ in khóa ra màn hình/nhật ký.
    /// </summary>
    public static void EnsureMachineKey(string keyFile)
    {
        if (File.Exists(keyFile) && File.ReadAllText(keyFile).Trim().Length >= 32) return;
        var key = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(keyFile))!);
        File.WriteAllText(keyFile, key);
        Console.WriteLine($"Đã tạo khóa máy ({keyFile}). Vào website › Cài đặt › Thiết lập › Phát hiện thiết bị để Gán máy này.");
    }

    public static int Run(string[] args, CollectorOptions o)
    {
        switch (args[0])
        {
            case "cai-dich-vu":
            {
                if (!OperatingSystem.IsWindows()) { Console.Error.WriteLine("Lệnh này dành cho Windows (Linux dùng systemd)."); return 64; }
                EnsureMachineKey(o.TokenFile);
                var exe = Environment.ProcessPath!;
                if (Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                {
                    Console.Error.WriteLine("Hãy chạy lệnh từ aito-collector.exe, không qua 'dotnet run'.");
                    return 64;
                }
                // Cài lại được: dịch vụ đã có (vd. bản cũ) → dừng, cập nhật đường dẫn; chưa có → tạo mới.
                var exists = Sc($"query {ServiceName}", quiet: true) == 0;
                if (exists)
                {
                    Sc($"stop {ServiceName}", quiet: true);
                    for (var i = 0; i < 30 && !ScOutput($"query {ServiceName}").Contains("STOPPED"); i++) Thread.Sleep(1000);
                }
                // Chép chương trình vào thư mục cố định (Program Files\AitoCollector) – dịch vụ không phụ thuộc nơi giải nén/thư mục build.
                var appDir = Path.GetFullPath(AppContext.BaseDirectory).TrimEnd('\\');
                if (!string.Equals(appDir, InstallDir, StringComparison.OrdinalIgnoreCase))
                {
                    CopyProgram(appDir, InstallDir);
                    exe = Path.Combine(InstallDir, Path.GetFileName(exe));
                    Console.WriteLine($"Đã chép chương trình vào {InstallDir}");
                }
                var bin = $"binPath= \"\\\"{exe}\\\"\" start= auto DisplayName= \"AitoMonitoring Collector\"";
                var r = exists ? Sc($"config {ServiceName} {bin}") : Sc($"create {ServiceName} {bin}");
                if (r != 0) { Console.Error.WriteLine("Không cài được dịch vụ – chạy lại trong cửa sổ PowerShell 'Run as administrator'."); return r; }
                Sc($"description {ServiceName} \"AitoMonitoring – thu thập số liệu datalogger, lưu bền tại chỗ, gửi về máy chủ\"", quiet: true);
                // Mất điện/tắt máy/đăng xuất: dịch vụ tự chạy khi Windows khởi động (không cần đăng nhập).
                // Lỗi: khởi động lại sau 10 s / 30 s / 60 s; failureflag 1 = cả khi tiến trình tự thoát với mã lỗi (không chỉ khi sập).
                Sc($"failure {ServiceName} reset= 86400 actions= restart/10000/restart/30000/restart/60000");
                Sc($"failureflag {ServiceName} 1");
                Sc($"start {ServiceName}");
                RemoveUserAutostart();
                Console.WriteLine("Đã cài và khởi động dịch vụ 'aito-collector' (tự chạy khi bật máy kể cả chưa đăng nhập, tự khởi động lại khi lỗi).");
                return 0;
            }
            case "tu-chay-khi-dang-nhap":
                if (!OperatingSystem.IsWindows()) { Console.Error.WriteLine("Lệnh này dành cho Windows."); return 64; }
                Console.WriteLine($"Đã đặt collector tự chạy khi đăng nhập Windows: {InstallUserAutostart()}");
                return 0;
            case "go-dich-vu":
                Sc($"stop {ServiceName}");
                return Sc($"delete {ServiceName}");
        }
        return 64;
    }

    public static string InstallDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "AitoCollector");

    /// <summary>
    /// Máy thu thập tại công trường phải TỰ ĐO LẠI sau khi máy tính mở lại (chủ dự án 29/11/2026) → trên Windows, mở aito-collector.exe
    /// bằng tay mà chưa có dịch vụ thì tự cài thành dịch vụ (xin quyền quản trị một lần qua UAC) rồi để dịch vụ chạy.
    /// Trả về mã thoát nếu tiến trình này nên dừng (dịch vụ đã/đang chạy thay), null nếu cứ chạy tay trong cửa sổ.
    /// Chạy tay để gỡ lỗi: thêm tham số --chay-tay.
    /// </summary>
    public static int? EnsureServiceOnWindows(string[] args)
    {
        if (!OperatingSystem.IsWindows() || args.Contains("--chay-tay") ||
            Microsoft.Extensions.Hosting.WindowsServices.WindowsServiceHelpers.IsWindowsService()) return null;
        var exe = Environment.ProcessPath!;
        if (Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase)) return null;
        var autostart = args.Contains(AutostartFlag);

        if (Sc($"query {ServiceName}", quiet: true) == 0)
        {
            if (autostart) { RemoveUserAutostart(); return 0; } // dịch vụ đã lo – lối tự chạy khi đăng nhập không cần nữa
            if (!ScOutput($"query {ServiceName}").Contains("RUNNING")) Sc($"start {ServiceName}", quiet: true);
            Console.WriteLine("Dịch vụ 'aito-collector' đã được cài và đang chạy nền (tự chạy lại mỗi khi bật máy). Cửa sổ này không cần mở.");
            Console.WriteLine("Muốn chạy tay để gỡ lỗi: dừng dịch vụ rồi chạy 'aito-collector --chay-tay'.");
            return 0;
        }
        if (autostart) return null; // tự chạy khi đăng nhập (chưa có dịch vụ) → đo luôn, không hỏi gì

        Console.WriteLine("Lần đầu chạy: cài collector thành dịch vụ Windows để tự đo lại sau khi máy tính mở lại – bấm Yes ở hộp thoại quản trị.");
        try
        {
            using var p = Process.Start(new ProcessStartInfo(exe, "cai-dich-vu") { UseShellExecute = true, Verb = "runas" })!;
            p.WaitForExit();
            if (p.ExitCode == 0) { RemoveUserAutostart(); Console.WriteLine("Đã cài dịch vụ – collector chạy nền từ bây giờ."); return 0; }
            Console.Error.WriteLine($"Cài dịch vụ không thành công (mã {p.ExitCode}).");
        }
        catch (System.ComponentModel.Win32Exception)
        {
            Console.Error.WriteLine("Không được cấp quyền quản trị.");
        }
        // Dự phòng không cần quyền quản trị: tự chạy mỗi khi đăng nhập Windows (bật máy → đăng nhập → đo tiếp, không thao tác gì).
        var target = InstallUserAutostart();
        Console.Error.WriteLine($"Chưa có dịch vụ: đã đặt collector TỰ CHẠY KHI ĐĂNG NHẬP Windows ({target}). Muốn đo cả khi chưa đăng nhập: chạy lại và bấm Yes.");
        return null;
    }

    public const string AutostartFlag = "--tu-khoi-dong";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static string UserInstallDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AitoCollector");

    /// <summary>
    /// Tự chạy khi đăng nhập (HKCU\…\Run – không cần quyền quản trị): chép chương trình vào %LOCALAPPDATA%\AitoCollector (không phụ thuộc
    /// thư mục build/giải nén) rồi ghi lệnh "&lt;exe&gt; --tu-khoi-dong". Bản tự chạy sẽ tự thoát khi máy đã có dịch vụ. Trả về đường dẫn exe đã đăng ký.
    /// </summary>
    public static string InstallUserAutostart()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var exe = Environment.ProcessPath!;
        var appDir = Path.GetFullPath(AppContext.BaseDirectory).TrimEnd('\\');
        if (!string.Equals(appDir, UserInstallDir, StringComparison.OrdinalIgnoreCase))
        {
            try { CopyProgram(appDir, UserInstallDir); exe = Path.Combine(UserInstallDir, Path.GetFileName(exe)); }
            catch (IOException) { /* bản cũ đang chạy giữ tệp – đăng ký bản hiện tại */ }
        }
        using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey);
        key.SetValue(ServiceName, $"\"{exe}\" {AutostartFlag}");
        return exe;
    }

    public static void RemoveUserAutostart()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        key?.DeleteValue(ServiceName, throwOnMissingValue: false);
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool FreeConsole();

    /// <summary>Bản tự chạy khi đăng nhập chạy NGẦM: bỏ cửa sổ console để người dùng không vô tình đóng làm dừng đo.</summary>
    public static void HideConsoleIfAutostart(string[] args)
    {
        if (OperatingSystem.IsWindows() && args.Contains(AutostartFlag)) FreeConsole();
    }

    /// <summary>
    /// Chép chương trình sang thư mục cài. Bản một tệp (tải từ website, thường nằm trong Downloads): CHỈ chép aito-collector.exe
    /// (+ appsettings.json nếu có cạnh nó) – không bao giờ chép cả thư mục chứa. Bản publish/build nhiều tệp: chép cả thư mục chương trình.
    /// </summary>
    private static void CopyProgram(string from, string to)
    {
        var singleFile = !File.Exists(Path.Combine(from, "aito-collector.dll")); // bản nhiều tệp luôn có aito-collector.dll cạnh exe
        if (!singleFile) { CopyDirectory(from, to); return; }
        Directory.CreateDirectory(to);
        File.Copy(Environment.ProcessPath!, Path.Combine(to, Path.GetFileName(Environment.ProcessPath!)), overwrite: true);
        var cfg = Path.Combine(from, "appsettings.json");
        if (File.Exists(cfg)) File.Copy(cfg, Path.Combine(to, "appsettings.json"), overwrite: true);
    }

    private static void CopyDirectory(string from, string to)
    {
        foreach (var dir in Directory.GetDirectories(from, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, dir)));
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
            File.Copy(file, Path.Combine(to, Path.GetRelativePath(from, file)), overwrite: true);
    }

    private static string ScOutput(string arguments)
    {
        using var p = Process.Start(new ProcessStartInfo("sc.exe", arguments) { UseShellExecute = false, RedirectStandardOutput = true })!;
        var s = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return s;
    }

    private static int Sc(string arguments, bool quiet = false)
    {
        using var p = Process.Start(new ProcessStartInfo("sc.exe", arguments) { UseShellExecute = false, RedirectStandardOutput = quiet, RedirectStandardError = quiet })!;
        if (quiet) { p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd(); }
        p.WaitForExit();
        return p.ExitCode;
    }
}
