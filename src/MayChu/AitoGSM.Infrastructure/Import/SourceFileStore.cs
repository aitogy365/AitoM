using System.IO.Compression;
using System.Security.Cryptography;
using AitoGSM.Infrastructure.GeoConvert;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Infrastructure.Import;

/// <summary>Kho tệp gốc theo SHA-256 (Kiến trúc R01 tầng ①). Cùng nội dung chỉ lưu một lần; lỗi ghi đĩa không làm hỏng thao tác chính (trả null, ghi chú).</summary>
public sealed class SourceFileStore(AitoDbContext db, GcOptions gc, TimeProvider clock)
{
    public string Root => Path.Combine(gc.Root, "kho-goc");
    public static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private string PathOf(string sha) => Path.Combine(Root, sha[..2], sha + ".gz");

    public async Task<string?> SaveAsync(Guid projectId, string kind, string fileName, string? mime, byte[] bytes, string actor, CancellationToken ct)
    {
        var sha = Sha(bytes);
        try
        {
            var path = PathOf(sha);
            if (!File.Exists(path))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var tmp = path + ".tmp-" + Guid.NewGuid().ToString("N");
                await using (var fs = File.Create(tmp))
                await using (var gz = new GZipStream(fs, CompressionLevel.Optimal)) await gz.WriteAsync(bytes, ct);
                File.Move(tmp, path, overwrite: true);
            }
            if (!await db.SourceFiles.AnyAsync(x => x.ProjectId == projectId && x.Sha256 == sha && x.Kind == kind, ct))
            {
                db.SourceFiles.Add(new SourceFile { ProjectId = projectId, Sha256 = sha, Kind = kind, FileName = fileName.Length > 260 ? fileName[..260] : fileName, Mime = mime,
                    SizeBytes = bytes.LongLength, CreatedAt = clock.GetUtcNow(), CreatedBy = actor });
                await db.SaveChangesAsync(ct);
            }
            return sha;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    public async Task<(SourceFile Meta, byte[] Bytes)?> GetAsync(Guid projectId, string sha, CancellationToken ct)
    {
        var meta = await db.SourceFiles.AsNoTracking().FirstOrDefaultAsync(x => x.ProjectId == projectId && x.Sha256 == sha, ct);
        if (meta is null || !File.Exists(PathOf(sha))) return null;
        await using var fs = File.OpenRead(PathOf(sha));
        await using var gz = new GZipStream(fs, CompressionMode.Decompress);
        using var ms = new MemoryStream(); await gz.CopyToAsync(ms, ct);
        return (meta, ms.ToArray());
    }
}
