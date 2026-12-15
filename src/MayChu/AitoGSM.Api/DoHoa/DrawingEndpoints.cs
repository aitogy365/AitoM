using System.IO.Compression;
using System.Security.Cryptography;
using AitoGSM.Api.Access;
using AitoGSM.Domain.Engineering;
using AitoGSM.Domain.GeoConvert;
using AitoGSM.Infrastructure.Drawing;
using AitoGSM.Infrastructure.GeoConvert;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.DoHoa;

/// <summary>
/// Giai đoạn D – màn hình Đồ họa kiểu CAD chạy song song Bản đồ (chủ dự án 15/12/2026). Bản vẽ DWG/DXF tải lên → dữ liệu vector gọn (gzip);
/// cảm biến đặt theo tọa độ: cùng hệ với hồ sơ vị trí → dùng thẳng Đông/Bắc gốc (không sai số chuyển đổi); khác hệ → chuyển qua WGS-84.
/// Tải lên / xóa: chỉ AITOGY. Xem: mọi người có quyền xem dự án.
/// </summary>
public static class DrawingEndpoints
{
    public const long MaxBytes = 100L * 1024 * 1024;

    public static IEndpointRouteBuilder MapDrawingEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/projects/{projectId:guid}/drawings").RequireAuthorization().RequireCsrfHeaderOnWrites();

        g.MapGet("", async (HttpContext http, Guid projectId, AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            var list = await db.Drawings.AsNoTracking().Where(d => d.ProjectId == projectId).OrderBy(d => d.Name)
                .Select(d => new { d.DrawingId, d.Name, d.Kind, d.FileName, d.CrsId, d.UnitToMetre, bbox = new[] { d.MinX, d.MinY, d.MaxX, d.MaxY }, d.ItemCount, d.Sha256, d.CreatedAt })
                .ToListAsync(ct);
            return Results.Ok(list);
        });

        g.MapPost("", async (HttpContext http, Guid projectId, [FromForm] IFormFile file, [FromForm] string? name, [FromForm] string? crsId, [FromForm] double? unitToMetre,
            AitoDbContext db, GcCatalog catalog, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            if (!scope.IsAitogy) return ApiProblem.Of(http, 403, "FORBIDDEN", "Chỉ AITOGY tải bản vẽ lên.");
            if (file is null || file.Length == 0) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chưa chọn tệp bản vẽ.");
            var original = Path.GetFileName(file.FileName ?? "ban-ve.dwg");
            var bare = original.EndsWith(".gz", StringComparison.OrdinalIgnoreCase) ? original[..^3] : original;
            var ext = Path.GetExtension(bare).ToLowerInvariant();
            if (ext is not (".dwg" or ".dxf")) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Bản vẽ phải là tệp .dwg hoặc .dxf.");
            if (crsId is { Length: > 0 } && (await catalog.ResolveAsync(crsId, null, ct)).Crs is null)
                return ApiProblem.Of(http, 422, "VALIDATION_ERROR", $"Hệ tọa độ {crsId} không có trong danh mục.");
            if (unitToMetre is { } u && (u <= 0 || u > 1000)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Đơn vị bản vẽ không hợp lệ.");
            var tmp = Path.Combine(Path.GetTempPath(), $"aito-drw-{Guid.NewGuid():N}{ext}");
            try
            {
                await using (var src = file.OpenReadStream())
                {
                    var head = new byte[2]; var n = await src.ReadAsync(head, ct);
                    await using var outFs = File.Create(tmp);
                    Stream body = new ConcatStream(new MemoryStream(head, 0, n), src);
                    if (n == 2 && head[0] == 0x1F && head[1] == 0x8B) body = new GZipStream(body, CompressionMode.Decompress);
                    var buf = new byte[81920]; int r; long total = 0;
                    while ((r = await body.ReadAsync(buf, ct)) > 0)
                    {
                        total += r; if (total > MaxBytes) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Bản vẽ quá lớn (tối đa 100 MB).");
                        await outFs.WriteAsync(buf.AsMemory(0, r), ct);
                    }
                }
                DrawingConverter.Result res;
                try { res = DrawingConverter.Convert(tmp, ext == ".dxf", unitToMetre); }
                catch (InvalidOperationException ex) { return ApiProblem.Of(http, 422, "DRAWING_INVALID", ex.Message); }
                catch (Exception ex) when (ex is not OperationCanceledException) { return ApiProblem.Of(http, 422, "DRAWING_INVALID", $"Không đọc được bản vẽ: {ex.Message}"); }
                var sha = Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(tmp, ct)));
                var d = new DrawingSheet
                {
                    DrawingId = Guid.CreateVersion7(), ProjectId = projectId, Name = string.IsNullOrWhiteSpace(name) ? Path.GetFileNameWithoutExtension(bare) : name.Trim()[..Math.Min(120, name.Trim().Length)],
                    Kind = "PLAN", FileName = bare, Sha256 = sha, CrsId = string.IsNullOrWhiteSpace(crsId) ? null : crsId.Trim(), UnitToMetre = res.UnitToMetre,
                    MinX = res.Vector.Bbox[0], MinY = res.Vector.Bbox[1], MaxX = res.Vector.Bbox[2], MaxY = res.Vector.Bbox[3], ItemCount = res.Vector.Items.Count,
                    Vector = DrawingConverter.Pack(res.Vector), CreatedAt = clock.GetUtcNow(), CreatedBy = scope.AccountId.ToString(),
                };
                db.Drawings.Add(d);
                await db.SaveChangesAsync(ct);
                return Results.Ok(new { d.DrawingId, d.Name, d.ItemCount, layers = res.Vector.Layers.Count, lost = res.Lost, bbox = res.Vector.Bbox, d.UnitToMetre });
            }
            finally { try { File.Delete(tmp); } catch (IOException) { /* bỏ qua */ } }
        }).DisableAntiforgery();

        g.MapGet("/{drawingId:guid}/vector", async (HttpContext http, Guid projectId, Guid drawingId, AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            var d = await db.Drawings.AsNoTracking().Where(x => x.DrawingId == drawingId && x.ProjectId == projectId).Select(x => new { x.Vector, x.Sha256 }).SingleOrDefaultAsync(ct);
            if (d is null) return ApiProblem.NotFound(http);
            var etag = $"\"{d.Sha256}\"";
            if (http.Request.Headers.IfNoneMatch.ToString() == etag) return Results.StatusCode(304);
            http.Response.Headers.ETag = etag;
            http.Response.Headers.CacheControl = "private, max-age=86400";
            http.Response.Headers.ContentEncoding = "gzip"; // đã nén sẵn – trình duyệt tự giải nén
            return Results.Bytes(d.Vector, "application/json");
        });

        g.MapDelete("/{drawingId:guid}", async (HttpContext http, Guid projectId, Guid drawingId, AitoDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            if (!scope.IsAitogy) return ApiProblem.Of(http, 403, "FORBIDDEN", "Chỉ AITOGY xóa bản vẽ.");
            var d = await db.Drawings.SingleOrDefaultAsync(x => x.DrawingId == drawingId && x.ProjectId == projectId, ct);
            if (d is null) return ApiProblem.NotFound(http);
            d.DeletedAt = clock.GetUtcNow();
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // Cảm biến (điểm đo) đặt trên bản vẽ: tọa độ trong hệ của bản vẽ + các phép đo (trình duyệt ghép giá trị hiện thời từ /latest)
        g.MapGet("/{drawingId:guid}/sensors", async (HttpContext http, Guid projectId, Guid drawingId, AitoDbContext db, GcCatalog catalog, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            var d = await db.Drawings.AsNoTracking().Where(x => x.DrawingId == drawingId && x.ProjectId == projectId).Select(x => new { x.CrsId }).SingleOrDefaultAsync(ct);
            if (d is null) return ApiProblem.NotFound(http);
            var at = clock.GetUtcNow();
            var points = await db.MonitoringPoints.AsNoTracking().Where(p => p.ProjectId == projectId).Select(p => new { p.PointId, p.Code, p.Name, p.PointType }).ToListAsync(ct);
            var geo = (await db.GeometryVersions.AsNoTracking().Where(x => x.ProjectId == projectId && x.ObjectKind == "POINT" && x.SupersededAt == null
                    && x.Status == ApprovalStatuses.Approved && x.EffectiveFrom <= at && (x.EffectiveTo == null || x.EffectiveTo > at)).ToListAsync(ct))
                .GroupBy(x => x.ObjectId).ToDictionary(x => x.Key, x => x.OrderByDescending(v => v.EffectiveFrom).First());
            var meas = (await db.Measurements.AsNoTracking().Where(m => m.ProjectId == projectId && m.PointId != null).Select(m => new { m.MeasurementId, m.PointId }).ToListAsync(ct))
                .GroupBy(m => m.PointId!.Value).ToDictionary(x => x.Key, x => x.Select(m => m.MeasurementId).ToArray());
            CrsOperation? fromWgs = null; string? note = null;
            if (d.CrsId is { } cid)
            {
                var dst = (await catalog.ResolveAsync(cid, null, ct)).Crs; var wgs = (await catalog.ResolveAsync("EPSG:4326", null, ct)).Crs;
                if (dst is not null && wgs is not null) (fromWgs, _, note) = CrsOperation.Create(wgs, dst);
            }
            else note = "Bản vẽ chưa khai báo hệ tọa độ – chỉ đặt được điểm có hồ sơ vị trí cùng hệ.";
            var rows = new List<object>();
            foreach (var p in points)
            {
                if (!geo.TryGetValue(p.PointId, out var gv)) continue;
                double? x = null, y = null;
                if (d.CrsId is not null && string.Equals(gv.SourceCrs, d.CrsId, StringComparison.OrdinalIgnoreCase)) { x = gv.SourceEast; y = gv.SourceNorth; }
                else if (fromWgs is not null && gv.Wgs84Lon is { } lon && gv.Wgs84Lat is { } lat) { var (e, n) = fromWgs.Apply(lon, lat); x = e; y = n; }
                if (x is null || y is null || !double.IsFinite(x.Value) || !double.IsFinite(y.Value)) continue;
                rows.Add(new { p.PointId, p.Code, p.Name, p.PointType, x, y, elevation = gv.Elevation, measurementIds = meas.GetValueOrDefault(p.PointId, []) });
            }
            return Results.Ok(new { crsId = d.CrsId, note, points = rows });
        });
        return app;
    }

    private sealed class ConcatStream(Stream a, Stream b) : Stream
    {
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException(); public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) { var r = a.Read(buffer, offset, count); return r > 0 ? r : b.Read(buffer, offset, count); }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) { var r = await a.ReadAsync(buffer, ct); return r > 0 ? r : await b.ReadAsync(buffer, ct); }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
