using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Domain.Engineering;
using AitoGSM.Domain.GeoConvert;
using AitoGSM.Infrastructure.Drawing;
using AitoGSM.Infrastructure.GeoConvert;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.DoHoa;

/// <summary>Nắn ảnh 2 điểm: điểm ảnh (px, py – gốc trên trái) → tọa độ mét (x, y).</summary>
public sealed record DrawingMetaIn(string? Name, string? Kind, string? CrsId, Georef? Georef, bool ClearCrs = false);
public sealed record PlacementIn(double X, double Y);

/// <summary>
/// Giai đoạn D – Đồ họa kiểu CAD chạy song song Bản đồ (chủ dự án 15/12/2026: "làm hoàn thiện đồ họa"):
/// - bản vẽ DWG/DXF (vector gzip) hoặc ảnh PNG/JPG nền (nắn 2 điểm) – mặt bằng (X Đông, Y Bắc) hoặc mặt cắt (X lý trình, Y cao độ);
/// - cảm biến: vị trí kéo thả trên bản vẽ (ưu tiên) → không có thì từ hồ sơ tọa độ (mặt bằng: cùng hệ dùng Đông/Bắc gốc, khác hệ qua WGS-84);
/// - vẽ thêm (đường / vùng / chữ) lưu kèm bản vẽ. Tải lên / sửa / xóa / đặt cảm biến: chỉ AITOGY. Xem: mọi người có quyền xem dự án.
/// </summary>
public static class DrawingEndpoints
{
    public const long MaxBytes = 100L * 1024 * 1024;
    public const int MaxMarkupBytes = 512 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly Dictionary<string, string> ImageMime = new(StringComparer.OrdinalIgnoreCase) { [".png"] = "image/png", [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".webp"] = "image/webp" };

    public static IEndpointRouteBuilder MapDrawingEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/projects/{projectId:guid}/drawings").RequireAuthorization().RequireCsrfHeaderOnWrites();

        g.MapGet("", async (HttpContext http, Guid projectId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await ReadAsync(http, projectId) is { } f) return f;
            var list = await db.Drawings.AsNoTracking().Where(d => d.ProjectId == projectId).OrderBy(d => d.Name)
                .Select(d => new { d.DrawingId, d.Name, d.Kind, d.SourceType, d.FileName, d.CrsId, d.UnitToMetre, bbox = new[] { d.MinX, d.MinY, d.MaxX, d.MaxY }, d.ItemCount, d.Sha256,
                    d.CreatedAt, d.Georef, d.Markup })
                .ToListAsync(ct);
            return Results.Ok(list.Select(d => new { d.DrawingId, d.Name, d.Kind, d.SourceType, d.FileName, d.CrsId, d.UnitToMetre, d.bbox, d.ItemCount, d.Sha256, d.CreatedAt,
                georef = d.Georef is null ? null : JsonSerializer.Deserialize<Georef>(d.Georef, Json), markup = d.Markup is null ? (JsonElement?)null : JsonDocument.Parse(d.Markup).RootElement.Clone() }));
        });

        g.MapPost("", async (HttpContext http, Guid projectId, [FromForm] IFormFile file, [FromForm] string? name, [FromForm] string? kind, [FromForm] string? crsId,
            [FromForm] double? unitToMetre, [FromForm] int? width, [FromForm] int? height, AitoDbContext db, GcCatalog catalog, AitoGSM.Infrastructure.Import.SourceFileStore store,
            TimeProvider clock, CancellationToken ct) =>
        {
            if (await WriteAsync(http, projectId) is { } f) return f;
            if (file is null || file.Length == 0) return Bad(http, "Chưa chọn tệp bản vẽ.");
            var original = Path.GetFileName(file.FileName ?? "ban-ve.dwg");
            var bare = original.EndsWith(".gz", StringComparison.OrdinalIgnoreCase) ? original[..^3] : original;
            var ext = Path.GetExtension(bare).ToLowerInvariant();
            var image = ImageMime.TryGetValue(ext, out var mime);
            if (!image && ext is not (".dwg" or ".dxf")) return Bad(http, "Bản vẽ: .dwg, .dxf hoặc ảnh .png / .jpg / .webp (trang PDF: xuất ra ảnh trước).");
            var k = (kind ?? "PLAN").ToUpperInvariant();
            if (k is not ("PLAN" or "SECTION")) return Bad(http, "Loại bản vẽ: PLAN (mặt bằng) hoặc SECTION (mặt cắt).");
            if (k == "SECTION") crsId = null; // mặt cắt: lý trình – cao độ, không có hệ tọa độ địa lý
            if (crsId is { Length: > 0 } && (await catalog.ResolveAsync(crsId, null, ct)).Crs is null) return Bad(http, $"Hệ tọa độ {crsId} không có trong danh mục.");
            if (unitToMetre is { } u && (u <= 0 || u > 1000)) return Bad(http, "Đơn vị bản vẽ không hợp lệ.");
            if (image && (width is not > 0 || height is not > 0 || width > 30000 || height > 30000)) return Bad(http, "Ảnh nền: thiếu kích thước (rộng / cao điểm ảnh).");
            var tmp = Path.Combine(Path.GetTempPath(), $"aito-drw-{Guid.NewGuid():N}{ext}");
            try
            {
                if (await SaveAsync(file, tmp, ct) is { } err) return Bad(http, err);
                var bytes = await File.ReadAllBytesAsync(tmp, ct);
                var d = new DrawingSheet
                {
                    DrawingId = Guid.CreateVersion7(), ProjectId = projectId, Name = Clip(name, Path.GetFileNameWithoutExtension(bare)), Kind = k, FileName = bare,
                    Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)), CrsId = string.IsNullOrWhiteSpace(crsId) ? null : crsId.Trim(), CreatedAt = clock.GetUtcNow(),
                    CreatedBy = http.User.AccountId().ToString(), Vector = [],
                };
                if (image)
                {
                    // mặc định 1 điểm ảnh = 1 m, gốc dưới trái (người dùng nắn 2 điểm sau)
                    var gr = new Georef(0, height!.Value, 0, 0, width!.Value, 0, width.Value, height.Value);
                    d.SourceType = "IMAGE"; d.ImageMime = mime; d.Vector = bytes; d.UnitToMetre = 1; d.ItemCount = 1; d.Georef = JsonSerializer.Serialize(gr, Json);
                    DrawingGeoref.SetBbox(d, gr, width.Value, height.Value);
                }
                else
                {
                    DrawingConverter.Result res;
                    try { res = DrawingConverter.Convert(tmp, ext == ".dxf", unitToMetre); }
                    catch (InvalidOperationException ex) { return ApiProblem.Of(http, 422, "DRAWING_INVALID", ex.Message); }
                    catch (Exception ex) when (ex is not OperationCanceledException) { return ApiProblem.Of(http, 422, "DRAWING_INVALID", $"Không đọc được bản vẽ: {ex.Message}"); }
                    d.UnitToMetre = res.UnitToMetre; d.MinX = res.Vector.Bbox[0]; d.MinY = res.Vector.Bbox[1]; d.MaxX = res.Vector.Bbox[2]; d.MaxY = res.Vector.Bbox[3];
                    d.ItemCount = res.Vector.Items.Count; d.Vector = DrawingConverter.Pack(res.Vector);
                }
                db.Drawings.Add(d);
                await db.SaveChangesAsync(ct);
                // Kiến trúc R01 tầng ①: giữ nguyên bản tệp bản vẽ / ảnh (vector chỉ là bản phái sinh)
                await store.SaveAsync(projectId, image ? "IMAGE" : "DRAWING", bare, image ? mime : (ext == ".dxf" ? "image/vnd.dxf" : "image/vnd.dwg"), bytes, d.CreatedBy, ct);
                return Results.Ok(new { d.DrawingId, d.Name, d.Kind, d.SourceType, d.ItemCount, bbox = new[] { d.MinX, d.MinY, d.MaxX, d.MaxY }, d.UnitToMetre });
            }
            finally { try { File.Delete(tmp); } catch (IOException) { /* bỏ qua */ } }
        }).DisableAntiforgery();

        // sửa tên / loại / hệ tọa độ / nắn ảnh 2 điểm
        g.MapPut("/{drawingId:guid}", async (HttpContext http, Guid projectId, Guid drawingId, DrawingMetaIn r, AitoDbContext db, GcCatalog catalog, CancellationToken ct) =>
        {
            if (await WriteAsync(http, projectId) is { } f) return f;
            var d = await db.Drawings.SingleOrDefaultAsync(x => x.DrawingId == drawingId && x.ProjectId == projectId, ct);
            if (d is null) return ApiProblem.NotFound(http);
            if (r.Name is { } n) d.Name = Clip(n, d.Name);
            if (r.Kind is { } k) { k = k.ToUpperInvariant(); if (k is not ("PLAN" or "SECTION")) return Bad(http, "Loại bản vẽ: PLAN hoặc SECTION."); d.Kind = k; if (k == "SECTION") d.CrsId = null; }
            if (r.ClearCrs) d.CrsId = null;
            else if (r.CrsId is { Length: > 0 } c && d.Kind == "PLAN")
            {
                if ((await catalog.ResolveAsync(c, null, ct)).Crs is null) return Bad(http, $"Hệ tọa độ {c} không có trong danh mục.");
                d.CrsId = c;
            }
            if (r.Georef is { } gr)
            {
                if (d.SourceType != "IMAGE") return Bad(http, "Nắn 2 điểm chỉ dành cho ảnh nền.");
                var dp = double.Hypot(gr.Px2 - gr.Px1, gr.Py2 - gr.Py1); var dw = double.Hypot(gr.X2 - gr.X1, gr.Y2 - gr.Y1);
                if (!new[] { gr.Px1, gr.Py1, gr.X1, gr.Y1, gr.Px2, gr.Py2, gr.X2, gr.Y2 }.All(double.IsFinite) || dp < 10 || dw <= 0)
                    return Bad(http, "Hai điểm nắn phải khác nhau (cách nhau ≥ 10 điểm ảnh) và có tọa độ hợp lệ.");
                                var (w, h) = DrawingGeoref.ReadImageSize(d.Vector) ?? (d.MaxX - d.MinX, d.MaxY - d.MinY);
                d.Georef = JsonSerializer.Serialize(gr, Json);
                DrawingGeoref.SetBbox(d, gr, w, h);
            }
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { d.DrawingId, d.Name, d.Kind, d.CrsId, bbox = new[] { d.MinX, d.MinY, d.MaxX, d.MaxY } });
        });

        g.MapPut("/{drawingId:guid}/markup", async (HttpContext http, Guid projectId, Guid drawingId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await WriteAsync(http, projectId) is { } f) return f;
            var d = await db.Drawings.SingleOrDefaultAsync(x => x.DrawingId == drawingId && x.ProjectId == projectId, ct);
            if (d is null) return ApiProblem.NotFound(http);
            using var sr = new StreamReader(http.Request.Body);
            var text = await sr.ReadToEndAsync(ct);
            if (text.Length > MaxMarkupBytes) return Bad(http, "Phần vẽ thêm quá lớn (tối đa 512 KB).");
            try { using var doc = JsonDocument.Parse(text); if (doc.RootElement.ValueKind != JsonValueKind.Array) return Bad(http, "Phần vẽ thêm phải là danh sách."); }
            catch (JsonException) { return Bad(http, "Phần vẽ thêm không hợp lệ."); }
            d.Markup = text;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        g.MapGet("/{drawingId:guid}/vector", async (HttpContext http, Guid projectId, Guid drawingId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await ReadAsync(http, projectId) is { } f) return f;
            var d = await db.Drawings.AsNoTracking().Where(x => x.DrawingId == drawingId && x.ProjectId == projectId)
                .Select(x => new { x.Vector, x.Sha256, x.SourceType, x.ImageMime }).SingleOrDefaultAsync(ct);
            if (d is null) return ApiProblem.NotFound(http);
            var etag = $"\"{d.Sha256}\"";
            if (http.Request.Headers.IfNoneMatch.ToString() == etag) return Results.StatusCode(304);
            http.Response.Headers.ETag = etag;
            http.Response.Headers.CacheControl = "private, max-age=86400";
            if (d.SourceType == "IMAGE") return Results.Bytes(d.Vector, d.ImageMime ?? "application/octet-stream");
            http.Response.Headers.ContentEncoding = "gzip"; // đã nén sẵn – trình duyệt tự giải nén
            return Results.Bytes(d.Vector, "application/json");
        });

        g.MapDelete("/{drawingId:guid}", async (HttpContext http, Guid projectId, Guid drawingId, AitoDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if (await WriteAsync(http, projectId) is { } f) return f;
            var d = await db.Drawings.SingleOrDefaultAsync(x => x.DrawingId == drawingId && x.ProjectId == projectId, ct);
            if (d is null) return ApiProblem.NotFound(http);
            d.DeletedAt = clock.GetUtcNow();
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // đặt / gỡ vị trí cảm biến (điểm đo) trên bản vẽ – kéo thả
        g.MapPut("/{drawingId:guid}/placements/{pointId:guid}", async (HttpContext http, Guid projectId, Guid drawingId, Guid pointId, PlacementIn r, AitoDbContext db,
            TimeProvider clock, CancellationToken ct) =>
        {
            if (await WriteAsync(http, projectId) is { } f) return f;
            if (!double.IsFinite(r.X) || !double.IsFinite(r.Y)) return Bad(http, "Tọa độ không hợp lệ.");
            if (!await db.Drawings.AnyAsync(x => x.DrawingId == drawingId && x.ProjectId == projectId, ct)
                || !await db.MonitoringPoints.AnyAsync(x => x.PointId == pointId && x.ProjectId == projectId, ct)) return ApiProblem.NotFound(http);
            var pl = await db.DrawingPlacements.SingleOrDefaultAsync(x => x.DrawingId == drawingId && x.PointId == pointId, ct);
            if (pl is null) db.DrawingPlacements.Add(pl = new DrawingPlacement { DrawingId = drawingId, PointId = pointId, UpdatedBy = "" });
            pl.X = Math.Round(r.X, 3); pl.Y = Math.Round(r.Y, 3); pl.UpdatedAt = clock.GetUtcNow(); pl.UpdatedBy = http.User.AccountId().ToString();
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { pl.X, pl.Y });
        });
        g.MapDelete("/{drawingId:guid}/placements/{pointId:guid}", async (HttpContext http, Guid projectId, Guid drawingId, Guid pointId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await WriteAsync(http, projectId) is { } f) return f;
            await db.DrawingPlacements.Where(x => x.DrawingId == drawingId && x.PointId == pointId).ExecuteDeleteAsync(ct);
            return Results.NoContent();
        });

        // cảm biến trên bản vẽ: đặt tay (ưu tiên) → hồ sơ tọa độ (mặt bằng); kèm danh sách điểm chưa đặt
        g.MapGet("/{drawingId:guid}/sensors", async (HttpContext http, Guid projectId, Guid drawingId, AitoDbContext db, GcCatalog catalog, TimeProvider clock, CancellationToken ct) =>
        {
            if (await ReadAsync(http, projectId) is { } f) return f;
            var d = await db.Drawings.AsNoTracking().Where(x => x.DrawingId == drawingId && x.ProjectId == projectId).Select(x => new { x.CrsId, x.Kind }).SingleOrDefaultAsync(ct);
            if (d is null) return ApiProblem.NotFound(http);
            var at = clock.GetUtcNow();
            var points = await db.MonitoringPoints.AsNoTracking().Where(p => p.ProjectId == projectId).OrderBy(p => p.Code)
                .Select(p => new { p.PointId, p.Code, p.Name, p.PointType }).ToListAsync(ct);
            var placed = await db.DrawingPlacements.AsNoTracking().Where(x => x.DrawingId == drawingId).ToDictionaryAsync(x => x.PointId, ct);
            var geo = (await db.GeometryVersions.AsNoTracking().Where(x => x.ProjectId == projectId && x.ObjectKind == "POINT" && x.SupersededAt == null
                    && x.Status == ApprovalStatuses.Approved && x.EffectiveFrom <= at && (x.EffectiveTo == null || x.EffectiveTo > at)).ToListAsync(ct))
                .GroupBy(x => x.ObjectId).ToDictionary(x => x.Key, x => x.OrderByDescending(v => v.EffectiveFrom).First());
            var meas = (await db.Measurements.AsNoTracking().Where(m => m.ProjectId == projectId && m.PointId != null).Select(m => new { m.MeasurementId, m.PointId }).ToListAsync(ct))
                .GroupBy(m => m.PointId!.Value).ToDictionary(x => x.Key, x => x.Select(m => m.MeasurementId).ToArray());
            CrsOperation? fromWgs = null; string? note = null;
            if (d.Kind == "PLAN" && d.CrsId is { } cid)
            {
                var dst = (await catalog.ResolveAsync(cid, null, ct)).Crs; var wgs = (await catalog.ResolveAsync("EPSG:4326", null, ct)).Crs;
                if (dst is not null && wgs is not null) (fromWgs, _, note) = CrsOperation.Create(wgs, dst);
            }
            else if (d.Kind == "PLAN") note = "Bản vẽ chưa khai báo hệ tọa độ – kéo cảm biến từ danh sách vào bản vẽ để đặt.";
            var rows = new List<object>(); var unplaced = new List<object>();
            foreach (var p in points)
            {
                double? x = null, y = null; var src = "";
                geo.TryGetValue(p.PointId, out var gv);
                if (placed.TryGetValue(p.PointId, out var pl)) { x = pl.X; y = pl.Y; src = "MANUAL"; }
                else if (d.Kind == "PLAN" && gv is not null)
                {
                    if (d.CrsId is not null && string.Equals(gv.SourceCrs, d.CrsId, StringComparison.OrdinalIgnoreCase)) { x = gv.SourceEast; y = gv.SourceNorth; src = "SURVEY"; }
                    else if (fromWgs is not null && gv.Wgs84Lon is { } lon && gv.Wgs84Lat is { } lat) { var (e, n) = fromWgs.Apply(lon, lat); x = e; y = n; src = "WGS84"; }
                }
                var mids = meas.GetValueOrDefault(p.PointId, []);
                if (x is null || y is null || !double.IsFinite(x.Value) || !double.IsFinite(y.Value)) { unplaced.Add(new { p.PointId, p.Code, p.Name, p.PointType, measurementIds = mids }); continue; }
                rows.Add(new { p.PointId, p.Code, p.Name, p.PointType, x, y, source = src, elevation = gv?.Elevation, measurementIds = mids });
            }
            return Results.Ok(new { crsId = d.CrsId, kind = d.Kind, note, points = rows, unplaced });
        });
        return app;
    }

    private static IResult Bad(HttpContext http, string m) => ApiProblem.Of(http, 422, "VALIDATION_ERROR", m);
    private static string Clip(string? s, string fallback) { var t = string.IsNullOrWhiteSpace(s) ? fallback : s.Trim(); return t.Length > 120 ? t[..120] : t; }

    private static async Task<IResult?> ReadAsync(HttpContext http, Guid projectId)
    {
        var scope = await http.ScopeAsync();
        return scope is null || !scope.CanRead(projectId) ? ApiProblem.NotFound(http) : null;
    }

    private static async Task<IResult?> WriteAsync(HttpContext http, Guid projectId)
    {
        var scope = await http.ScopeAsync();
        if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
        return scope.IsAitogy ? null : ApiProblem.Of(http, 403, "FORBIDDEN", "Chỉ AITOGY tải / sửa bản vẽ và đặt cảm biến (khách hàng xem).");
    }

    private static async Task<string?> SaveAsync(IFormFile file, string path, CancellationToken ct)
    {
        await using var src = file.OpenReadStream();
        var head = new byte[2]; var n = await src.ReadAsync(head, ct);
        await using var outFs = File.Create(path);
        Stream body = new ConcatStream(new MemoryStream(head, 0, n), src);
        if (n == 2 && head[0] == 0x1F && head[1] == 0x8B) body = new GZipStream(body, CompressionMode.Decompress);
        var buf = new byte[81920]; int r; long total = 0;
        while ((r = await body.ReadAsync(buf, ct)) > 0)
        {
            total += r; if (total > MaxBytes) return "Bản vẽ quá lớn (tối đa 100 MB).";
            await outFs.WriteAsync(buf.AsMemory(0, r), ct);
        }
        return null;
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
