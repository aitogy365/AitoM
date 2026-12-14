using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using AitoMonitoring.Domain.GeoConvert;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Infrastructure.GeoConvert;

/// <summary>Lỗi nghiệp vụ trả ra API: mã ICD, thông điệp tiếng Việt, HTTP, có khôi phục được không.</summary>
public sealed class GcProblem(int status, string code, string messageVi, bool recoverable = true, object? details = null) : Exception(messageVi)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public bool Recoverable { get; } = recoverable;
    public object? Details { get; } = details;
}

/// <summary>Điều phối AitoGeoConvert trên CSDL: tải lên nhiều phần, kiểm tra, tạo/cập nhật/xác nhận/hủy tác vụ (ICD §3–4).</summary>
public sealed class GcService(AitoDbContext db, GcStorage storage, GcProcessor proc, TimeProvider clock)
{
    private DateTimeOffset Now => clock.GetUtcNow();
    private DateTimeOffset Expiry => Now.AddHours(storage.Options.RetentionHours);

    // ================================================================== tải lên
    public async Task<GcFile> InitiateAsync(Guid projectId, Guid owner, string fileName, long size, string? sha256, string? relDir, CancellationToken ct)
    {
        var name = GcStorage.SafeName(Path.GetFileName(fileName ?? ""));
        var fmt = GcFormats.FromName(name) ?? throw new GcProblem(422, GcErrors.SecurityRejected, $"Định dạng tệp '{Path.GetExtension(name)}' không hỗ trợ. Nhận: {string.Join(", ", GcFormats.Inputs)}.");
        var max = storage.Options.MaxFileMb * 1024L * 1024;
        if (size <= 0) throw new GcProblem(422, GcErrors.FileCorrupt, "Tệp rỗng");
        if (size > max) throw new GcProblem(413, GcErrors.DiskQuota, $"Tệp {size / 1048576.0:0.#} MB vượt giới hạn {storage.Options.MaxFileMb} MB của máy chủ hiện tại.", false);
        if (storage.ProjectBytes(projectId) + size > storage.Options.ProjectQuotaMb * 1024L * 1024)
            throw new GcProblem(413, GcErrors.DiskQuota, $"Vượt hạn mức lưu tạm của dự án ({storage.Options.ProjectQuotaMb} MB). Tệp cũ tự xóa sau {storage.Options.RetentionHours} giờ.");
        if (storage.FreeBytes() - size < storage.Options.MinFreeDiskMb * 1024L * 1024) throw new GcProblem(503, GcErrors.DiskQuota, "Máy chủ tạm thiếu dung lượng đĩa – thử lại sau.");
        if (sha256 is not null && (sha256.Length != 64 || !sha256.All(Uri.IsHexDigit))) throw new GcProblem(422, "VALIDATION_ERROR", "sha256 phải là 64 ký tự hex");
        var chunk = storage.Options.ChunkMb * 1024 * 1024;
        var f = new GcFile
        {
            FileId = Guid.NewGuid(), ProjectId = projectId, OwnerId = owner, OriginalName = name, RelativeDir = GcStorage.SafeRelativeDir(relDir), Format = fmt,
            ByteSize = size, Sha256 = sha256?.ToLowerInvariant() ?? "", UploadStatus = "UPLOADING", StorageKey = "", ChunkSize = chunk,
            PartCount = (int)((size + chunk - 1) / chunk), CreatedAt = Now, ExpiresAt = Expiry,
        };
        f.StorageKey = Path.GetRelativePath(storage.Options.Root, storage.FilePath(projectId, f.FileId)).Replace('\\', '/');
        db.GcFiles.Add(f);
        await db.SaveChangesAsync(ct);
        Directory.CreateDirectory(storage.PartsDir(projectId, f.FileId));
        return f;
    }

    public async Task<GcFile> OwnFileAsync(Guid projectId, Guid owner, Guid fileId, bool admin, CancellationToken ct)
    {
        var f = await db.GcFiles.SingleOrDefaultAsync(x => x.FileId == fileId && x.ProjectId == projectId, ct);
        if (f is null || (f.OwnerId != owner && !admin)) throw new GcProblem(404, "NOT_FOUND", "Không tìm thấy tệp");
        return f;
    }

    public int[] ReceivedParts(GcFile f)
    {
        var d = storage.PartsDir(f.ProjectId, f.FileId);
        if (!Directory.Exists(d)) return [];
        return Directory.EnumerateFiles(d, "*.part").Select(p => int.TryParse(Path.GetFileNameWithoutExtension(p), out var n) ? n : -1).Where(n => n >= 1).Order().ToArray();
    }

    /// <summary>Nhận một phần (ghi tạm rồi đổi tên – ghi lại cùng phần là idempotent). Kiểm kích thước và SHA-256 của phần nếu có.</summary>
    public async Task PutPartAsync(GcFile f, int part, Stream body, string? partSha256, CancellationToken ct)
    {
        if (f.UploadStatus != "UPLOADING") throw new GcProblem(409, "CONFLICT", "Tệp đã hoàn tất hoặc bị từ chối");
        if (part < 1 || part > f.PartCount) throw new GcProblem(422, "VALIDATION_ERROR", $"Số phần phải từ 1 đến {f.PartCount}");
        long expect = part < f.PartCount ? f.ChunkSize : f.ByteSize - (long)f.ChunkSize * (f.PartCount - 1);
        var dir = storage.PartsDir(f.ProjectId, f.FileId); Directory.CreateDirectory(dir);
        var tmp = Path.Combine(dir, $"{part}.{Guid.NewGuid():N}.tmp");
        long n = 0;
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using (var o = File.Create(tmp))
        {
            var buf = new byte[81920]; int r;
            while ((r = await body.ReadAsync(buf, ct)) > 0)
            {
                n += r;
                if (n > expect) { o.Close(); GcStorage.DeleteFile(tmp); throw new GcProblem(413, "VALIDATION_ERROR", $"Phần {part} dài hơn {expect} byte"); }
                sha.AppendData(buf, 0, r); await o.WriteAsync(buf.AsMemory(0, r), ct);
            }
        }
        if (n != expect) { GcStorage.DeleteFile(tmp); throw new GcProblem(422, "VALIDATION_ERROR", $"Phần {part} dài {n} byte, cần {expect}"); }
        var got = Convert.ToHexStringLower(sha.GetHashAndReset());
        if (partSha256 is not null && !partSha256.Equals(got, StringComparison.OrdinalIgnoreCase)) { GcStorage.DeleteFile(tmp); throw new GcProblem(422, "CHECKSUM_MISMATCH", $"SHA-256 phần {part} không khớp – gửi lại phần này"); }
        File.Move(tmp, Path.Combine(dir, $"{part}.part"), overwrite: true);
    }

    /// <summary>Ghép phần, xác minh SHA-256 toàn tệp, nhận dạng nội dung (magic bytes) – sai thì từ chối và xóa (NFR-004).</summary>
    public async Task<GcFile> CompleteAsync(GcFile f, CancellationToken ct)
    {
        if (f.UploadStatus == "UPLOADED") return f;
        if (f.UploadStatus != "UPLOADING") throw new GcProblem(409, "CONFLICT", "Tệp đã bị từ chối");
        var have = ReceivedParts(f);
        var missing = Enumerable.Range(1, f.PartCount).Except(have).ToList();
        if (missing.Count > 0) throw new GcProblem(409, "UPLOAD_INCOMPLETE", $"Còn thiếu {missing.Count} phần", true, new { missing = missing.Take(50) });
        var final = storage.FilePath(f.ProjectId, f.FileId);
        Directory.CreateDirectory(Path.GetDirectoryName(final)!);
        var tmp = final + ".tmp";
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using (var o = File.Create(tmp))
            for (int i = 1; i <= f.PartCount; i++)
            {
                await using var p = File.OpenRead(Path.Combine(storage.PartsDir(f.ProjectId, f.FileId), $"{i}.part"));
                var buf = new byte[81920]; int r;
                while ((r = await p.ReadAsync(buf, ct)) > 0) { sha.AppendData(buf, 0, r); await o.WriteAsync(buf.AsMemory(0, r), ct); }
            }
        var hash = Convert.ToHexStringLower(sha.GetHashAndReset());
        GcStorage.DeleteDir(storage.PartsDir(f.ProjectId, f.FileId));
        if (f.Sha256.Length == 64 && hash != f.Sha256)
        {
            GcStorage.DeleteFile(tmp); f.UploadStatus = "REJECTED"; f.RejectReason = "SHA-256 toàn tệp không khớp"; await db.SaveChangesAsync(ct);
            throw new GcProblem(422, "CHECKSUM_MISMATCH", "SHA-256 toàn tệp không khớp – tải lại tệp.");
        }
        File.Move(tmp, final, overwrite: true);
        var (det, mime) = GcStorage.Sniff(final);
        f.MimeDetected = mime; f.Sha256 = hash;
        if (!GcStorage.Matches(f.Format, det))
        {
            GcStorage.DeleteFile(final); f.UploadStatus = "REJECTED"; f.RejectReason = $"Nội dung ({det ?? "nhị phân lạ"}) không khớp phần mở rộng .{f.Format}"; await db.SaveChangesAsync(ct);
            throw new GcProblem(422, GcErrors.SecurityRejected, $"Tệp bị từ chối: nội dung không phải {f.Format.ToUpperInvariant()} (giả định dạng).", false);
        }
        f.UploadStatus = "UPLOADED";
        f.Metadata = JsonDocument.Parse("{\"inspect\":\"PENDING\"}");
        await db.SaveChangesAsync(ct);
        return f;
    }

    public async Task RequestInspectAsync(GcFile f, TableIn? table, CancellationToken ct)
    {
        if (f.UploadStatus != "UPLOADED") throw new GcProblem(409, "CONFLICT", "Tệp chưa tải xong");
        var o = new JsonObject { ["inspect"] = "PENDING" };
        if (table is not null) o["tableOptions"] = JsonSerializer.SerializeToNode(table, GcSpecIn.Json);
        f.Metadata = JsonDocument.Parse(o.ToJsonString());
        await db.SaveChangesAsync(ct);
    }

    // ================================================================== tác vụ
    public async Task<(GcJob Job, bool Existing)> CreateJobAsync(Guid projectId, Guid owner, Guid[] fileIds, GcSpecIn spec, string idemKey, bool start, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(idemKey) || idemKey.Length > 100) throw new GcProblem(422, "VALIDATION_ERROR", "Thiếu idempotencyKey (≤ 100 ký tự)");
        var specJson = JsonSerializer.Serialize(spec, GcSpecIn.Json);
        var existing = await db.GcJobs.SingleOrDefaultAsync(x => x.ProjectId == projectId && x.OwnerId == owner && x.IdempotencyKey == idemKey, ct);
        if (existing is not null)
        {
            // jsonb của PostgreSQL đổi thứ tự khóa → so theo nội dung (đọc lại thành GcSpecIn rồi tuần tự hóa cùng một cách)
            var stored = JsonSerializer.Serialize(existing.Spec.Deserialize<GcSpecIn>(GcSpecIn.Json), GcSpecIn.Json);
            if (stored != specJson || !existing.FileIds.Order().SequenceEqual(fileIds.Order()))
                throw new GcProblem(409, "IDEMPOTENCY_CONFLICT", "idempotencyKey đã dùng cho một tác vụ khác");
            return (existing, true);
        }
        if (fileIds.Length == 0 || fileIds.Length > storage.Options.MaxFilesPerJob) throw new GcProblem(422, "VALIDATION_ERROR", $"Chọn 1–{storage.Options.MaxFilesPerJob} tệp");
        var active = await db.GcJobs.CountAsync(x => x.OwnerId == owner && (x.Status == GcStatus.Queued || x.Status == GcStatus.Running || x.Status == GcStatus.Verifying || x.Status == GcStatus.Inspecting), ct);
        if (active >= storage.Options.MaxActiveJobsPerUser) throw new GcProblem(429, "TOO_MANY_JOBS", $"Đang có {active} tác vụ chạy – chờ xong rồi tạo tiếp.");
        var files = await db.GcFiles.Where(x => fileIds.Contains(x.FileId) && x.ProjectId == projectId && x.OwnerId == owner).ToListAsync(ct);
        if (files.Count != fileIds.Distinct().Count()) throw new GcProblem(404, "NOT_FOUND", "Có tệp không thuộc dự án / người dùng này");
        if (files.Any(f => f.UploadStatus != "UPLOADED")) throw new GcProblem(409, "CONFLICT", "Có tệp chưa tải xong hoặc đã hết hạn");
        if (spec.Outputs.Count == 0 || spec.Outputs.Any(o => !GcFormats.Outputs.Contains(o))) throw new GcProblem(422, "VALIDATION_ERROR", "Chọn ít nhất một định dạng đầu ra hợp lệ");
        var (t, checks) = await proc.BuildAsync(spec, ct);
        // ICD: 422 nếu thiếu CRS (lỗi không phụ thuộc tệp, không xác nhận được)
        var hard = checks.Where(c => c.Blocking && c.Code == GcErrors.CrsUndefined).ToList();
        if (hard.Count > 0) throw new GcProblem(422, GcErrors.CrsUndefined, hard[0].Message, true, new { checks = hard });
        var job = new GcJob
        {
            JobId = Guid.NewGuid(), ProjectId = projectId, OwnerId = owner, IdempotencyKey = idemKey, FileIds = fileIds, Spec = JsonDocument.Parse(specJson),
            Status = GcStatus.Inspecting, CreatedAt = Now, ExpiresAt = Expiry, Progress = 0,
        };
        db.GcJobs.Add(job);
        foreach (var f in files.Where(f => f.Metadata is null || f.Metadata.RootElement.GetProperty("inspect").GetString() is "FAILED"))
            f.Metadata = JsonDocument.Parse("{\"inspect\":\"PENDING\"}");
        await db.SaveChangesAsync(ct);
        await EvaluateAsync(job, start, ct);
        return (job, false);
    }

    /// <summary>Đánh giá mục cần xác nhận khi mọi tệp đã kiểm tra: NEEDS_CONFIRMATION | READY (| QUEUED nếu start).</summary>
    public async Task EvaluateAsync(GcJob job, bool start, CancellationToken ct)
    {
        if (job.Status is not (GcStatus.Inspecting or GcStatus.NeedsConfirmation or GcStatus.Ready)) return;
        var files = await db.GcFiles.Where(x => job.FileIds.Contains(x.FileId)).ToListAsync(ct);
        var metas = files.ToDictionary(f => f.FileId, f => f.Metadata is null ? null : JsonNode.Parse(f.Metadata.RootElement.GetRawText())!.AsObject());
        if (metas.Values.Any(m => m?["inspect"]?.GetValue<string>() is "PENDING" or "RUNNING" or null)) { job.Status = GcStatus.Inspecting; await db.SaveChangesAsync(ct); return; }
        var spec = job.Spec.Deserialize<GcSpecIn>(GcSpecIn.Json)!;
        var (t, checks) = await proc.BuildAsync(spec, ct);
        foreach (var f in files)
        {
            var m = metas[f.FileId]!;
            if (m["inspect"]?.GetValue<string>() == "FAILED") { checks.Add(new(m["errorCode"]?.GetValue<string>() ?? GcErrors.FileCorrupt, $"{f.OriginalName}: {m["error"]}", true, f.FileId.ToString())); continue; }
            if (t is not null) checks.AddRange(proc.EvaluateFile(spec, t, f.FileId.ToString(), f.Format, m));
        }
        var confirmed = spec.Confirmed.ToHashSet();
        var pending = checks.Where(c => !c.Blocking && !confirmed.Contains(c.Code)).ToList();
        var blocking = checks.Where(c => c.Blocking).ToList();
        job.Confirmations = JsonDocument.Parse(JsonSerializer.Serialize(new { checks, confirmed, blocking = blocking.Count, pending = pending.Count }, GcProcessor.J));
        job.Status = blocking.Count > 0 || pending.Count > 0 ? GcStatus.NeedsConfirmation : start ? GcStatus.Queued : GcStatus.Ready;
        job.ProgressNote = job.Status == GcStatus.NeedsConfirmation ? (blocking.Count > 0 ? $"{blocking.Count} mục phải sửa" : $"{pending.Count} mục cần xác nhận") : null;
        await db.SaveChangesAsync(ct);
    }

    public async Task<GcJob> OwnJobAsync(Guid projectId, Guid owner, Guid jobId, bool admin, CancellationToken ct)
    {
        var j = await db.GcJobs.SingleOrDefaultAsync(x => x.JobId == jobId && x.ProjectId == projectId, ct);
        if (j is null || (j.OwnerId != owner && !admin)) throw new GcProblem(404, "NOT_FOUND", "Không tìm thấy tác vụ");
        return j;
    }

    /// <summary>Sửa đặc tả / xác nhận (chỉ khi chưa chạy) rồi đánh giá lại – không đọc lại tệp (kiểm kê đã lưu).</summary>
    public async Task UpdateJobAsync(GcJob job, GcSpecIn spec, bool start, CancellationToken ct)
    {
        if (job.Status is not (GcStatus.NeedsConfirmation or GcStatus.Ready or GcStatus.Inspecting)) throw new GcProblem(409, "CONFLICT", $"Tác vụ đang {job.Status} – không sửa được");
        if (spec.Outputs.Count == 0 || spec.Outputs.Any(o => !GcFormats.Outputs.Contains(o))) throw new GcProblem(422, "VALIDATION_ERROR", "Chọn ít nhất một định dạng đầu ra hợp lệ");
        job.Spec = JsonDocument.Parse(JsonSerializer.Serialize(spec, GcSpecIn.Json));
        if (job.Status != GcStatus.Inspecting) job.Status = GcStatus.Ready;
        await EvaluateAsync(job, start, ct);
    }

    public async Task StartAsync(GcJob job, CancellationToken ct)
    {
        if (job.Status == GcStatus.Ready) { job.Status = GcStatus.Queued; await db.SaveChangesAsync(ct); return; }
        if (job.Status is GcStatus.Queued or GcStatus.Running or GcStatus.Verifying) return;
        if (job.Status == GcStatus.NeedsConfirmation) { await EvaluateAsync(job, true, ct); if (job.Status == GcStatus.Queued) return; }
        throw new GcProblem(409, "CONFLICT", job.Status == GcStatus.NeedsConfirmation ? "Còn mục chưa xác nhận hoặc phải sửa" : $"Tác vụ đang {job.Status}");
    }

    public async Task CancelAsync(GcJob job, CancellationToken ct)
    {
        if (GcStatus.Terminal(job.Status)) return;
        if (job.Status is GcStatus.Running or GcStatus.Verifying) job.CancelRequested = true;
        else { job.Status = GcStatus.Cancelled; job.CompletedAt = Now; job.Errors = JsonDocument.Parse($"[{{\"code\":\"{GcErrors.JobCancelled}\",\"messageVi\":\"Người dùng hủy\"}}]"); }
        await db.SaveChangesAsync(ct);
    }
}
