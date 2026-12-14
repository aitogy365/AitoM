using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;

namespace AitoMonitoring.Infrastructure.GeoConvert;

/// <summary>Cấu hình AitoGeoConvert (mục GeoConvert trong appsettings / biến môi trường GeoConvert__*).</summary>
public sealed class GcOptions
{
    public string Root { get; set; } = Path.Combine(Path.GetTempPath(), "aito-geoconvert");
    /// <summary>Giới hạn một tệp (MB). VPS kiểm thử 4 vCPU / 3,8 GB RAM: 200 MB – mục tiêu 1–5 GB của NFR-001 CHƯA KIỂM CHỨNG trên hạ tầng này.</summary>
    public int MaxFileMb { get; set; } = 200;
    public int ProjectQuotaMb { get; set; } = 2048;
    public int MinFreeDiskMb { get; set; } = 2048;
    public int ChunkMb { get; set; } = 8;
    public int RetentionHours { get; set; } = 24;
    public int MaxFilesPerJob { get; set; } = 200;
    public int MaxActiveJobsPerUser { get; set; } = 3;
    /// <summary>"process": chạy bộ xử lý trong tiến trình API (phát triển/kiểm thử) · "external": container geoconvert-worker riêng (VPS).</summary>
    public string Worker { get; set; } = "process";
    public int JobTimeoutMinutes { get; set; } = 60;
    /// <summary>Giới hạn RAM của tiến trình xử lý (MB) – để cảnh báo trước tệp có nguy cơ hết bộ nhớ. Đo 29/11/2026: ACadSharp ≈ 120–180 MB RAM / 1 MB DWG dày đặc.</summary>
    public int WorkerMemoryMb { get; set; } = 1536;

    public static GcOptions From(IConfiguration c) => c.GetSection("GeoConvert").Get<GcOptions>() ?? new GcOptions();
}

/// <summary>
/// Vùng lưu tạm phân theo dự án (NFR-005): {Root}/{projectId}/files/{fileId}.bin, {Root}/{projectId}/jobs/{jobId}/{tmp|out}.
/// Tên tệp người dùng KHÔNG bao giờ dùng làm đường dẫn máy chủ (chống path traversal – NFR-004).
/// </summary>
public sealed class GcStorage(GcOptions o)
{
    public GcOptions Options => o;
    public string FilePath(Guid projectId, Guid fileId) => Path.Combine(o.Root, projectId.ToString("N"), "files", fileId.ToString("N") + ".bin");
    public string PartsDir(Guid projectId, Guid fileId) => Path.Combine(o.Root, projectId.ToString("N"), "parts", fileId.ToString("N"));
    public string JobDir(Guid projectId, Guid jobId, string sub) => Path.Combine(o.Root, projectId.ToString("N"), "jobs", jobId.ToString("N"), sub);
    public string InspectDir(Guid projectId, Guid fileId) => Path.Combine(o.Root, projectId.ToString("N"), "inspect", fileId.ToString("N"));

    public long FreeBytes()
    {
        try { Directory.CreateDirectory(o.Root); return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(o.Root))!).AvailableFreeSpace; }
        catch { return long.MaxValue; }
    }

    public long ProjectBytes(Guid projectId)
    {
        var d = Path.Combine(o.Root, projectId.ToString("N"));
        if (!Directory.Exists(d)) return 0;
        return new DirectoryInfo(d).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);
    }

    /// <summary>Thư mục tương đối an toàn (FR-003 giữ cấu trúc thư mục): bỏ "..", gốc tuyệt đối, ký tự cấm; tối đa 8 cấp, 200 ký tự.</summary>
    public static string? SafeRelativeDir(string? dir)
    {
        if (string.IsNullOrWhiteSpace(dir)) return null;
        var segs = dir.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Where(s => s != "." && s != "..").Select(SafeName).Where(s => s.Length > 0).Take(8).ToList();
        var r = string.Join('/', segs);
        return r.Length == 0 ? null : r.Length > 200 ? r[..200] : r;
    }

    public static string SafeName(string s)
    {
        var sb = new StringBuilder();
        foreach (var ch in s.Trim()) sb.Append(char.IsControl(ch) || "<>:\"/\\|?*".Contains(ch) ? '_' : ch);
        var r = sb.ToString().Trim('.', ' ');
        return r.Length > 120 ? r[..120] : r;
    }

    /// <summary>Nhận dạng định dạng theo nội dung (magic bytes) – tệp giả định dạng bị từ chối (NFR-004).</summary>
    public static (string? Detected, string? Mime) Sniff(string path)
    {
        var buf = new byte[4096];
        int n;
        using (var f = File.OpenRead(path)) n = f.Read(buf, 0, buf.Length);
        if (n >= 6 && buf[0] == 'A' && buf[1] == 'C' && buf[2] == '1' && char.IsDigit((char)buf[3]) && char.IsDigit((char)buf[4]) && char.IsDigit((char)buf[5])) return ("dwg", "image/vnd.dwg");
        if (n >= 4 && buf[0] == 'P' && buf[1] == 'K' && buf[2] == 3 && buf[3] == 4)
        {
            var head = Encoding.ASCII.GetString(buf, 0, n);
            if (head.Contains("[Content_Types].xml", StringComparison.Ordinal) || head.Contains("xl/", StringComparison.Ordinal)) return ("xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
            return ("zip", "application/zip");
        }
        if (n >= 22 && Encoding.ASCII.GetString(buf, 0, 22) == "AutoCAD Binary DXF\r\n\x1a\0") return ("dxf", "image/vnd.dxf");
        if (Array.IndexOf(buf, (byte)0, 0, n) >= 0 && !(n >= 2 && ((buf[0] == 0xFF && buf[1] == 0xFE) || (buf[0] == 0xFE && buf[1] == 0xFF)))) return (null, "application/octet-stream");
        var text = Encoding.UTF8.GetString(buf, 0, n).TrimStart('﻿', ' ', '\r', '\n', '\t');
        if (text.StartsWith("<?xml", StringComparison.Ordinal) || text.StartsWith("<kml", StringComparison.Ordinal))
            return (text.Contains("<kml", StringComparison.Ordinal) ? "kml" : "xml", "application/vnd.google-earth.kml+xml");
        if (text.StartsWith('0') && (text.Contains("SECTION", StringComparison.Ordinal))) return ("dxf", "image/vnd.dxf");
        return ("text", "text/plain");
    }

    /// <summary>Đối chiếu phần mở rộng với nội dung thực.</summary>
    public static bool Matches(string format, string? detected) => format switch
    {
        "dwg" => detected == "dwg",
        "dxf" => detected == "dxf",
        "kml" => detected == "kml",
        "kmz" => detected == "zip",
        "xlsx" => detected == "xlsx",
        "csv" or "txt" => detected == "text",
        _ => false,
    };

    public static async Task<string> Sha256Async(string path, CancellationToken ct)
    {
        await using var f = File.OpenRead(path);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(f, ct));
    }

    public static void DeleteDir(string dir) { try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { /* dọn lại lần sau */ } }
    public static void DeleteFile(string f) { try { if (File.Exists(f)) File.Delete(f); } catch { /* tệp đang bị giữ – dọn lại lần sau */ } }
}
