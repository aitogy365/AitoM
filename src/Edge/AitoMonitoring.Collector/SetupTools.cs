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
                var r = Sc($"create {ServiceName} binPath= \"\\\"{exe}\\\"\" start= auto DisplayName= \"AitoMonitoring Collector\"");
                if (r != 0) { Console.Error.WriteLine("Không cài được dịch vụ – chạy lại trong cửa sổ PowerShell 'Run as administrator'."); return r; }
                Sc($"failure {ServiceName} reset= 86400 actions= restart/60000/restart/60000/restart/60000");
                Sc($"start {ServiceName}");
                Console.WriteLine("Đã cài và khởi động dịch vụ 'aito-collector' (tự chạy khi bật máy, tự khởi động lại khi lỗi).");
                return 0;
            }
            case "go-dich-vu":
                Sc($"stop {ServiceName}");
                return Sc($"delete {ServiceName}");
        }
        return 64;
    }

    private static int Sc(string arguments)
    {
        using var p = Process.Start(new ProcessStartInfo("sc.exe", arguments) { UseShellExecute = false })!;
        p.WaitForExit();
        return p.ExitCode;
    }
}
