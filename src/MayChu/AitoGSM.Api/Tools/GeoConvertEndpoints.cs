using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AitoGSM.Api.Access;
using AitoGSM.Domain.GeoConvert;
using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.GeoConvert;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.Tools;

public sealed record GcInitiateIn(string FileName, long Size, string? Sha256, string? RelativeDir, string? Format);
public sealed record GcInspectIn(TableIn? Table);
public sealed record GcJobIn(Guid[] FileIds, GcSpecIn Spec, string IdempotencyKey, bool Start = false, string? RequestId = null, string? SchemaVersion = null);
public sealed record GcJobPatchIn(GcSpecIn Spec, bool Start = false);
public sealed record GcValidateIn(string? Id, CustomCrsIn? Custom);

/// <summary>
/// AitoGeoConvert R02 – API (ICD §3). Đường dẫn: /api/v1/projects/{projectId}/geoconvert/… (theo kiến trúc hiện hữu: quyền theo dự án, cookie + CSRF,
/// không đăng nhập riêng – FR-001). Lỗi trả ProblemDetails có code, detail (messageVi), recoverable, correlationId; không lộ đường dẫn máy chủ.
/// Tải xuống: liên kết ký HMAC có thời hạn 15 phút + vẫn yêu cầu phiên đăng nhập (ICD §6).
/// </summary>
public static class GeoConvertEndpoints
{
    private static readonly byte[] LinkKey = RandomNumberGenerator.GetBytes(32);   // khóa ký liên kết tải – đổi mỗi lần khởi động (liên kết cũ hết hiệu lực)

    public static IEndpointRouteBuilder MapGeoConvertEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/geoconvert/health", (GcStorage st) => Results.Ok(new
        {
            status = "ok", version = "R02", worker = st.Options.Worker, maxFileMb = st.Options.MaxFileMb, retentionHours = st.Options.RetentionHours,
            freeDiskMb = st.FreeBytes() == long.MaxValue ? (long?)null : st.FreeBytes() / 1048576,
        }));

        var g = app.MapGroup("/api/v1").RequireAuthorization().RequireCsrfHeaderOnWrites()
            .AddEndpointFilter(async (ctx, next) =>
            {
                ctx.HttpContext.Response.Headers.CacheControl = "private, no-store";
                try { return await next(ctx); }
                catch (GcProblem p) { return Problem(ctx.HttpContext, p.Status, p.Code, p.Message, p.Recoverable, p.Details); }
            });

        // ------------------------------------------------------------------ danh mục
        g.MapGet("/geoconvert/contracts", () => Results.Ok(new { version = "R02", jobStatuses = GcStatus.All, transformModes = GcModes.All, errorCodes = GcErrors.All, inputs = GcFormats.Inputs, outputs = GcFormats.Outputs }));
        g.MapGet("/geoconvert/crs", async (GcCatalog cat, CancellationToken ct) => Results.Ok(new
        {
            crs = await cat.ListAsync(ct),
            datumOperations = DatumOperations.All.Select(o => new { o.Id, o.Name, o.Datum, o.Default, o.AccuracyM, areaOfUse = o.ExtentName, bbox = new[] { o.West, o.South, o.East, o.North }, o.Note }),
            datumSource = DatumOperations.Source,
            meridians = ToolsEndpoints.MeridianTable(),   // TL-24: kinh tuyến trục VN-2000 theo tỉnh (TT 973/2001/TT-TCĐC)
        }));
        g.MapPost("/geoconvert/crs/validate", async (GcValidateIn r, GcCatalog cat, CancellationToken ct) =>
        {
            var (c, code, msg) = await cat.ResolveAsync(r.Id, r.Custom, ct);
            var missing = new List<string>();
            if (c is not null)
            {
                if (!c.Geographic && (c.CentralMeridian is null || c.ScaleFactor is null || c.FalseEasting is null || c.FalseNorthing is null)) missing.Add("tham số phép chiếu");
                if (!c.HasDatumShift) missing.Add("tham số chuyển datum về WGS84");
            }
            return Results.Ok(new { valid = c is not null && missing.Count == 0, code, message = msg, missing, crs = c is null ? null : new { c.Id, c.Name, c.Datum, ellipsoid = c.Ellipsoid.Name, c.Projection, c.CentralMeridian, c.LatitudeOrigin, c.ScaleFactor, c.FalseEasting, c.FalseNorthing, c.AxisOrder, c.LinearUnit, c.ParameterSource, c.VerifiedStatus, proj4 = c.Proj4 ?? Proj4.ToProj4(c) }, areaOfUse = c?.Datum is { } d ? DatumOperations.ForDatum(d).Select(o => new { o.Id, o.ExtentName }) : null });
        });

        // ------------------------------------------------------------------ tải lên nhiều phần
        g.MapPost("/projects/{projectId:guid}/geoconvert/uploads/initiate", async (HttpContext http, Guid projectId, GcInitiateIn r, GcService svc, AccessService audit, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var f = await svc.InitiateAsync(projectId, Me(http), r.FileName, r.Size, r.Sha256, r.RelativeDir, ct);
            audit.Audit(Me(http).ToString(), "geoconvert.upload", "gc_file", f.FileId, projectId, new { f.OriginalName, f.ByteSize, f.Format }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { uploadId = f.FileId, fileId = f.FileId, chunkSize = f.ChunkSize, partCount = f.PartCount, format = f.Format, expiresAt = f.ExpiresAt });
        });
        g.MapGet("/projects/{projectId:guid}/geoconvert/uploads/{uploadId:guid}", async (HttpContext http, Guid projectId, Guid uploadId, GcService svc, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var f = await svc.OwnFileAsync(projectId, Me(http), uploadId, await Admin(http), ct);
            return Results.Ok(new { uploadId, status = f.UploadStatus, partCount = f.PartCount, received = svc.ReceivedParts(f), chunkSize = f.ChunkSize });
        });
        g.MapPut("/projects/{projectId:guid}/geoconvert/uploads/{uploadId:guid}/parts/{partNumber:int}", async (HttpContext http, Guid projectId, Guid uploadId, int partNumber, GcService svc, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var f = await svc.OwnFileAsync(projectId, Me(http), uploadId, false, ct);
            await svc.PutPartAsync(f, partNumber, http.Request.Body, http.Request.Headers["X-Part-Sha256"].FirstOrDefault(), ct);
            return Results.NoContent();
        }).WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(16 * 1024 * 1024));
        g.MapPost("/projects/{projectId:guid}/geoconvert/uploads/{uploadId:guid}/complete", async (HttpContext http, Guid projectId, Guid uploadId, GcService svc, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var f = await svc.OwnFileAsync(projectId, Me(http), uploadId, false, ct);
            f = await svc.CompleteAsync(f, ct);
            return Results.Ok(FileDto(f));
        });

        // ------------------------------------------------------------------ tệp
        g.MapGet("/projects/{projectId:guid}/geoconvert/files", async (HttpContext http, Guid projectId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var me = Me(http);
            var list = await db.GcFiles.AsNoTracking().Where(f => f.ProjectId == projectId && f.OwnerId == me && f.UploadStatus != "EXPIRED").OrderByDescending(f => f.CreatedAt).Take(300).ToListAsync(ct);
            return Results.Ok(list.Select(FileDto));
        });
        g.MapGet("/projects/{projectId:guid}/geoconvert/files/{fileId:guid}", async (HttpContext http, Guid projectId, Guid fileId, GcService svc, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            return Results.Ok(FileDto(await svc.OwnFileAsync(projectId, Me(http), fileId, await Admin(http), ct)));
        });
        g.MapPost("/projects/{projectId:guid}/geoconvert/files/{fileId:guid}/inspect", async (HttpContext http, Guid projectId, Guid fileId, GcInspectIn? r, GcService svc, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var f = await svc.OwnFileAsync(projectId, Me(http), fileId, false, ct);
            await svc.RequestInspectAsync(f, r?.Table, ct);
            return Results.Accepted($"/api/v1/projects/{projectId}/geoconvert/files/{fileId}", FileDto(f));
        });
        g.MapGet("/projects/{projectId:guid}/geoconvert/files/{fileId:guid}/preview", async (HttpContext http, Guid projectId, Guid fileId, string? bbox, string? layer, int? limit, GcService svc, GcStorage st, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var f = await svc.OwnFileAsync(projectId, Me(http), fileId, await Admin(http), ct);
            return Preview(Path.Combine(st.InspectDir(projectId, fileId), "preview.json"), bbox, layer, limit);
        });

        // ------------------------------------------------------------------ tác vụ
        g.MapPost("/projects/{projectId:guid}/geoconvert/jobs", async (HttpContext http, Guid projectId, GcJobIn r, GcService svc, AccessService audit, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var (job, existing) = await svc.CreateJobAsync(projectId, Me(http), r.FileIds ?? [], r.Spec ?? new GcSpecIn(), r.IdempotencyKey, r.Start, ct);
            if (!existing)
            {
                audit.Audit(Me(http).ToString(), "geoconvert.job.create", "gc_job", job.JobId, projectId, new { job.FileIds, mode = r.Spec?.Mode, r.Spec?.SourceCrs, r.Spec?.TargetCrs, r.Spec?.Outputs, r.RequestId }, http.TraceIdentifier);
                await db.SaveChangesAsync(ct);
            }
            return Results.Accepted($"/api/v1/projects/{projectId}/geoconvert/jobs/{job.JobId}", JobDto(job));
        });
        g.MapGet("/projects/{projectId:guid}/geoconvert/jobs", async (HttpContext http, Guid projectId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var me = Me(http);
            var list = await db.GcJobs.AsNoTracking().Where(j => j.ProjectId == projectId && j.OwnerId == me).OrderByDescending(j => j.CreatedAt).Take(50).ToListAsync(ct);
            return Results.Ok(list.Select(JobDto));
        });
        g.MapGet("/projects/{projectId:guid}/geoconvert/jobs/{jobId:guid}", async (HttpContext http, Guid projectId, Guid jobId, GcService svc, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            return Results.Ok(JobDto(await svc.OwnJobAsync(projectId, Me(http), jobId, await Admin(http), ct)));
        });
        g.MapPatch("/projects/{projectId:guid}/geoconvert/jobs/{jobId:guid}", async (HttpContext http, Guid projectId, Guid jobId, GcJobPatchIn r, GcService svc, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var j = await svc.OwnJobAsync(projectId, Me(http), jobId, false, ct);
            await svc.UpdateJobAsync(j, r.Spec, r.Start, ct);
            return Results.Ok(JobDto(j));
        });
        g.MapPost("/projects/{projectId:guid}/geoconvert/jobs/{jobId:guid}/start", async (HttpContext http, Guid projectId, Guid jobId, GcService svc, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var j = await svc.OwnJobAsync(projectId, Me(http), jobId, false, ct);
            await svc.StartAsync(j, ct);
            return Results.Accepted(null, JobDto(j));
        });
        g.MapPost("/projects/{projectId:guid}/geoconvert/jobs/{jobId:guid}/cancel", async (HttpContext http, Guid projectId, Guid jobId, GcService svc, AccessService audit, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var j = await svc.OwnJobAsync(projectId, Me(http), jobId, false, ct);
            await svc.CancelAsync(j, ct);
            audit.Audit(Me(http).ToString(), "geoconvert.job.cancel", "gc_job", j.JobId, projectId, new { j.Status }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { jobId, status = j.Status, cancelRequested = j.CancelRequested });
        });
        g.MapGet("/projects/{projectId:guid}/geoconvert/jobs/{jobId:guid}/preview", async (HttpContext http, Guid projectId, Guid jobId, int? file, string? bbox, string? layer, int? limit, GcService svc, GcStorage st, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            await svc.OwnJobAsync(projectId, Me(http), jobId, await Admin(http), ct);
            return Preview(Path.Combine(st.JobDir(projectId, jobId, "out"), $"preview-{Math.Max(0, file ?? 0)}.json"), bbox, layer, limit);
        });
        g.MapGet("/projects/{projectId:guid}/geoconvert/jobs/{jobId:guid}/results", async (HttpContext http, Guid projectId, Guid jobId, GcService svc, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var j = await svc.OwnJobAsync(projectId, Me(http), jobId, await Admin(http), ct);
            if (!GcStatus.Terminal(j.Status)) return Problem(http, 409, "CONFLICT", "Tác vụ chưa hoàn thành", true);
            var assets = j.ResultAssets?.Deserialize<List<GcAsset>>(GcProcessor.J) ?? [];
            var exp = DateTimeOffset.UtcNow.AddMinutes(15).ToUnixTimeSeconds();
            return Results.Ok(new
            {
                jobId, status = j.Status, expiresAt = j.ExpiresAt, counts = Node(j.Counts),
                assets = assets.Select(a => new { a.AssetId, a.Name, a.Format, a.Size, a.Sha256, a.Kind, a.SourceFileId,
                    downloadUrl = $"/api/v1/projects/{projectId}/geoconvert/jobs/{jobId}/download/{a.AssetId}?exp={exp}&sig={Sign(jobId, a.AssetId, exp)}", linkExpiresAt = DateTimeOffset.FromUnixTimeSeconds(exp) }),
            });
        });
        g.MapGet("/projects/{projectId:guid}/geoconvert/jobs/{jobId:guid}/download/{assetId}", async (HttpContext http, Guid projectId, Guid jobId, string assetId, long exp, string sig, GcService svc, GcStorage st, AccessService audit, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var j = await svc.OwnJobAsync(projectId, Me(http), jobId, await Admin(http), ct);
            if (exp < DateTimeOffset.UtcNow.ToUnixTimeSeconds() || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Sign(jobId, assetId, exp)), Encoding.ASCII.GetBytes(sig ?? "")))
                return Problem(http, 403, "LINK_EXPIRED", "Liên kết tải đã hết hạn – mở lại danh sách kết quả để lấy liên kết mới.", true);
            var a = (j.ResultAssets?.Deserialize<List<GcAsset>>(GcProcessor.J) ?? []).FirstOrDefault(x => x.AssetId == assetId);
            if (a is null) return Problem(http, 404, "NOT_FOUND", "Kết quả không còn (đã hết hạn lưu?)", false);
            var p = Path.Combine(st.JobDir(projectId, jobId, "out"), a.AssetId + Path.GetExtension(a.Name));
            if (!File.Exists(p)) return Problem(http, 404, "NOT_FOUND", "Kết quả không còn trên máy chủ", false);
            audit.Audit(Me(http).ToString(), "geoconvert.download", "gc_job", jobId, projectId, new { a.AssetId, a.Name }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.File(p, Mime(a.Format), Path.GetFileName(a.Name));
        });
        g.MapGet("/projects/{projectId:guid}/geoconvert/jobs/{jobId:guid}/report", async (HttpContext http, Guid projectId, Guid jobId, string? format, GcService svc, GcStorage st, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var j = await svc.OwnJobAsync(projectId, Me(http), jobId, await Admin(http), ct);
            var a = (j.ResultAssets?.Deserialize<List<GcAsset>>(GcProcessor.J) ?? []).FirstOrDefault(x => x.Name == (format == "html" ? "bao-cao.html" : "bao-cao.json"));
            if (a is null) return Results.Ok(new { jobId, status = j.Status, errors = Node(j.Errors), warnings = Node(j.Warnings), confirmations = Node(j.Confirmations) });
            var p = Path.Combine(st.JobDir(projectId, jobId, "out"), a.AssetId + Path.GetExtension(a.Name));
            return Results.File(p, format == "html" ? "text/html; charset=utf-8" : "application/json");
        });
        return app;
    }

    // ------------------------------------------------------------------ tiện ích
    private static async Task<IResult?> Read(HttpContext http, Guid projectId)
    {
        var scope = await http.ScopeAsync();
        return scope is null || !scope.CanRead(projectId) ? ApiProblem.NotFound(http) : null;
    }
    private static async Task<bool> Admin(HttpContext http) => (await http.ScopeAsync())?.IsAitogy == true;
    private static Guid Me(HttpContext http) => http.User.AccountId();

    private static IResult Problem(HttpContext http, int status, string code, string msg, bool recoverable, object? details = null)
    {
        var ext = new Dictionary<string, object?> { ["code"] = code, ["messageVi"] = msg, ["recoverable"] = recoverable, ["correlationId"] = http.TraceIdentifier };
        if (details is not null) ext["details"] = details;
        return Results.Problem(detail: msg, statusCode: status, title: code, extensions: ext);
    }

    private static string Sign(Guid jobId, string assetId, long exp) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(LinkKey, Encoding.UTF8.GetBytes($"{jobId:N}|{assetId}|{exp}")))[..32];

    private static string Mime(string f) => f switch
    {
        "dwg" => "image/vnd.dwg", "dxf" => "image/vnd.dxf", "kml" => "application/vnd.google-earth.kml+xml", "kmz" => "application/vnd.google-earth.kmz",
        "csv" => "text/csv; charset=utf-8", "xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "zip" => "application/zip",
        "json" => "application/json", "html" => "text/html; charset=utf-8", _ => "application/octet-stream",
    };

    private static JsonNode? Node(JsonDocument? d) => d is null ? null : JsonNode.Parse(d.RootElement.GetRawText());

    private static object FileDto(GcFile f)
    {
        var m = Node(f.Metadata);
        return new { fileId = f.FileId, originalName = f.OriginalName, relativeDir = f.RelativeDir, format = f.Format, byteSize = f.ByteSize, sha256 = f.Sha256, mimeDetected = f.MimeDetected,
            uploadStatus = f.UploadStatus, rejectReason = f.RejectReason, expiresAt = f.ExpiresAt, createdAt = f.CreatedAt, metadata = m };
    }

    private static object JobDto(GcJob j) => new
    {
        jobId = j.JobId, projectId = j.ProjectId, fileIds = j.FileIds, status = j.Status, stage = j.Stage, progress = j.Progress, progressNote = j.ProgressNote,
        transformSpec = Node(j.Spec), counts = Node(j.Counts), warnings = Node(j.Warnings), errors = Node(j.Errors), confirmations = Node(j.Confirmations),
        verification = Node(j.Verification), resultAssets = Node(j.ResultAssets), cancelRequested = j.CancelRequested, attempt = j.Attempt,
        createdAt = j.CreatedAt, startedAt = j.StartedAt, completedAt = j.CompletedAt, expiresAt = j.ExpiresAt,
        progressDescription = "Tiến độ theo giai đoạn READ → TRANSFORM → WRITE → VERIFY → PACKAGE của từng tệp; không tuyến tính theo thời gian, chỉ đạt 100 % sau khi xác minh và đóng gói.",
    };

    /// <summary>Lọc dữ liệu xem trước theo khung nhìn + lớp, giới hạn số đối tượng (UX-003).</summary>
    private static IResult Preview(string path, string? bbox, string? layer, int? limit)
    {
        if (!File.Exists(path)) return Results.Ok(new { ready = false });
        var root = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        double[]? bb = bbox?.Split(',').Select(s => double.Parse(s, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        int lim = Math.Clamp(limit ?? 20000, 1, 60000), li = -1;
        if (layer is not null && root["layers"] is JsonArray ls) li = ls.Select(x => x?.ToString()).ToList().IndexOf(layer);
        var outF = new JsonArray(); int n = 0;
        foreach (var f in root["features"]!.AsArray())
        {
            if (li >= 0 && f!["l"]!.GetValue<int>() != li) continue;
            if (bb is { Length: 4 })
            {
                var c = f!["c"]!.AsArray(); bool hit = false;
                for (int i = 0; i + 1 < c.Count; i += 2) { var x = c[i]!.GetValue<double>(); var y = c[i + 1]!.GetValue<double>(); if (x >= bb[0] && x <= bb[2] && y >= bb[1] && y <= bb[3]) { hit = true; break; } }
                if (!hit) continue;
            }
            if (++n > lim) break;
            outF.Add(f!.DeepClone());
        }
        root["features"] = outF; root["ready"] = true; root["truncated"] = n > lim;
        return Results.Content(root.ToJsonString(), "application/json");
    }

}
