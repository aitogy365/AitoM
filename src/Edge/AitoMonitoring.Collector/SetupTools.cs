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
    public static readonly string[] Commands = ["cai-dich-vu", "go-dich-vu"];
    public const string ServiceName = "aito-collector";
    public static string DataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "AitoCollector");

    /// <summary>Đường dẫn kiểu Linux trong appsettings (/etc/..., /var/lib/...) → thư mục ProgramData trên Windows.</summary>
    public static void ApplyPlatformDefaults(CollectorOptions o)
    {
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
                    Console.Error.WriteLine("Hãy chạy lệnh từ bản đã publish (aito-collector.exe), không qua 'dotnet run'.");
                    return 64;
                }
                var bin = $"binPath= \"\\\"{exe}\\\"\" start= auto DisplayName= \"AitoMonitoring Collector\"";
                // Cài lại được: dịch vụ đã có (vd. bản cũ) → dừng, cập nhật đường dẫn; chưa có → tạo mới.
                var exists = Sc($"query {ServiceName}", quiet: true) == 0;
                if (exists)
                {
                    Sc($"stop {ServiceName}", quiet: true);
                    for (var i = 0; i < 30 && !ScOutput($"query {ServiceName}").Contains("STOPPED"); i++) Thread.Sleep(1000);
                }
                var r = exists ? Sc($"config {ServiceName} {bin}") : Sc($"create {ServiceName} {bin}");
                if (r != 0) { Console.Error.WriteLine("Không cài được dịch vụ – chạy lại trong cửa sổ PowerShell 'Run as administrator'."); return r; }
                Sc($"description {ServiceName} \"AitoMonitoring – thu thập số liệu datalogger, lưu bền tại chỗ, gửi về máy chủ\"", quiet: true);
                // Mất điện/tắt máy/đăng xuất: dịch vụ tự chạy khi Windows khởi động (không cần đăng nhập).
                // Lỗi: khởi động lại sau 10 s / 30 s / 60 s; failureflag 1 = cả khi tiến trình tự thoát với mã lỗi (không chỉ khi sập).
                Sc($"failure {ServiceName} reset= 86400 actions= restart/10000/restart/30000/restart/60000");
                Sc($"failureflag {ServiceName} 1");
                Sc($"start {ServiceName}");
                Console.WriteLine("Đã cài và khởi động dịch vụ 'aito-collector' (tự chạy khi bật máy kể cả chưa đăng nhập, tự khởi động lại khi lỗi).");
                return 0;
            }
            case "go-dich-vu":
                Sc($"stop {ServiceName}");
                return Sc($"delete {ServiceName}");
        }
        return 64;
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
