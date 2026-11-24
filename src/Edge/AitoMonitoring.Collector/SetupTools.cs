using System.Diagnostics;
using AitoMonitoring.Collector.Core;

namespace AitoMonitoring.Collector;

/// <summary>
/// Thiết lập đơn giản tại máy trạm (người dùng chỉ thao tác bên ngoài):
///   aito-collector            → lần đầu chưa có token thì hỏi "Dán token", tự lưu, rồi chạy.
///   aito-collector ket-noi    → dán token mới (thay token cũ).
///   aito-collector cai-dich-vu / go-dich-vu → cài/gỡ dịch vụ Windows tự chạy cùng máy (cần quyền quản trị).
/// Windows: tệp token và spool mặc định ở C:\ProgramData\AitoCollector\ (không cần biến môi trường).
/// </summary>
public static class SetupTools
{
    public static readonly string[] Commands = ["ket-noi", "cai-dich-vu", "go-dich-vu"];
    public const string ServiceName = "aito-collector";
    public static string DataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "AitoCollector");

    /// <summary>Đường dẫn kiểu Linux trong appsettings (/etc/..., /var/lib/...) → thư mục ProgramData trên Windows.</summary>
    public static void ApplyPlatformDefaults(CollectorOptions o)
    {
        if (!OperatingSystem.IsWindows()) return;
        if (string.IsNullOrWhiteSpace(o.TokenFile) || o.TokenFile.StartsWith('/')) o.TokenFile = Path.Combine(DataDir, "token");
        if (string.IsNullOrWhiteSpace(o.SpoolPath) || o.SpoolPath.StartsWith('/')) o.SpoolPath = Path.Combine(DataDir, "spool", "aito-collector.db");
    }

    public static bool CanPrompt => Environment.UserInteractive && !Console.IsInputRedirected;

    /// <summary>Hỏi token, kiểm tra định dạng, lưu tệp. Trả false nếu người dùng bỏ trống.</summary>
    public static bool PromptAndSaveToken(string tokenFile)
    {
        Console.WriteLine("Dán token collector (cấp ở Menu 05 › Collector – chỉ hiện một lần), rồi Enter:");
        var t = (Console.ReadLine() ?? "").Trim();
        if (t.Length == 0) { Console.Error.WriteLine("Chưa nhập token – dừng."); return false; }
        if (t.Length < 20 || t.Any(char.IsWhiteSpace)) { Console.Error.WriteLine("Token không đúng định dạng (dán đủ một dòng, không có khoảng trắng)."); return false; }
        Directory.CreateDirectory(Path.GetDirectoryName(tokenFile)!);
        File.WriteAllText(tokenFile, t);
        Console.WriteLine($"Đã lưu token vào {tokenFile}.");
        return true;
    }

    public static int Run(string[] args, CollectorOptions o)
    {
        switch (args[0])
        {
            case "ket-noi":
                return PromptAndSaveToken(o.TokenFile) ? 0 : 2;
            case "cai-dich-vu":
            {
                if (!OperatingSystem.IsWindows()) { Console.Error.WriteLine("Lệnh này dành cho Windows (Linux dùng systemd)."); return 64; }
                if (!File.Exists(o.TokenFile) && !(CanPrompt && PromptAndSaveToken(o.TokenFile))) return 2;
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
