using AitoMonitoring.Contracts.Edge;

namespace AitoMonitoring.Collector.Core.Adapters.Huasi;

/// <summary>
/// Vùng nhận tệp Huasi C2000 (HUASI_C2000_R02 – BLOCKED_VENDOR_SPEC). Chỉ NHẬN và LƯU NGUYÊN tệp (B3/B4), KHÔNG phân tích CSV:
/// chưa có tệp CSV thật của hãng và hệ trục X/Y/Z (C2K-M01/M02) – không viết parser theo cột mô phỏng.
/// Cấu trúc: &lt;thư mục gốc&gt;/&lt;serial C2000&gt;/…/tệp. Tệp được "niêm phong" khi kích thước + thời điểm sửa không đổi qua hai lượt quét;
/// tệp *.tmp/*.part/ẩn bị bỏ qua. Sau khi lưu bền vào spool, tệp chuyển sang &lt;gốc&gt;/.da-nhan/… (không xóa).
/// </summary>
public sealed class C2000LandingAdapter(string root, int scanSeconds = 30, long maxFileBytes = 8 * 1024 * 1024) : IDeviceAdapter
{
    public const string ProfileCode = "HUASI_C2000_R02";
    public const string ParserVersion = "0.0.0-landing";
    public const string Manufacturer = "Huasi";
    public string Name => "huasi-c2000-landing";
    private readonly Dictionary<string, (long Size, DateTime Mtime, int Stable)> _seen = [];

    public async Task RunAsync(AdapterContext ctx, CancellationToken ct)
    {
        Directory.CreateDirectory(root);
        ctx.SetStatus("root", root);
        while (!ct.IsCancellationRequested)
        {
            await ScanOnceAsync(ctx, ct);
            await Task.Delay(TimeSpan.FromSeconds(scanSeconds), ctx.Clock, ct);
        }
    }

    public async Task<int> ScanOnceAsync(AdapterContext ctx, CancellationToken ct)
    {
        var rootFull = Path.GetFullPath(root);
        var done = 0;
        foreach (var dir in Directory.EnumerateDirectories(rootFull))
        {
            var serial = Path.GetFileName(dir);
            if (serial.StartsWith('.')) continue;
            var dev = ctx.Configuration?.Devices.FirstOrDefault(d => d.ProfileCode == ProfileCode && d.SerialNumber == serial);
            foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                var info = new FileInfo(file);
                var full = info.FullName;
                // Chống path traversal / liên kết: chỉ tệp thường nằm thật trong thư mục gốc.
                if (!full.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.Ordinal) || info.LinkTarget is not null
                    || info.Name.StartsWith('.') || info.Extension is ".tmp" or ".part" || full.Contains($"{Path.DirectorySeparatorChar}.da-nhan{Path.DirectorySeparatorChar}"))
                    continue;
                // Niêm phong: kích thước và thời điểm sửa ổn định qua 2 lượt (B3) – tránh đọc tệp đang tải dở.
                var key = full;
                var stableNow = _seen.TryGetValue(key, out var prev) && prev.Size == info.Length && prev.Mtime == info.LastWriteTimeUtc ? prev.Stable + 1 : 0;
                _seen[key] = (info.Length, info.LastWriteTimeUtc, stableNow);
                if (stableNow < 1) continue;

                var rel = Path.GetRelativePath(rootFull, full);
                if (info.Length > maxFileBytes)
                {
                    ctx.Report(EdgeDiagnosticCodes.FrameInvalid, Manufacturer, serial, new { file = rel, bytes = info.Length, error = "Tệp vượt giới hạn tải lên" });
                    continue; // để nguyên tại chỗ chờ người xử lý – không xóa
                }
                var content = await File.ReadAllBytesAsync(full, ct);
                var status = dev is null ? RawParseStatuses.Quarantined : RawParseStatuses.PendingProfile;
                var note = dev is null ? $"Thư mục '{serial}' không khớp C2000 đã đăng ký; tệp {rel}" : $"Chờ hồ sơ CSV của hãng (C2K-M01); tệp {rel}";
                await ctx.RecordAsync(new RawFrame(content, "text/csv", Name, ParserVersion, Manufacturer, serial, ctx.Clock.GetUtcNow(), status, note), [], ct);
                if (dev is null) ctx.Report(EdgeDiagnosticCodes.UnregisteredDevice, Manufacturer, serial, new { file = rel });

                var dest = Path.Combine(rootFull, ".da-nhan", rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                if (File.Exists(dest)) dest += "." + ctx.Clock.GetUtcNow().ToUnixTimeMilliseconds(); // trùng tên: không ghi đè
                File.Move(full, dest);
                _seen.Remove(key);
                done++;
                ctx.SetStatus($"{serial}.lastFileAt", ctx.Clock.GetUtcNow());
            }
        }
        return done;
    }
}
