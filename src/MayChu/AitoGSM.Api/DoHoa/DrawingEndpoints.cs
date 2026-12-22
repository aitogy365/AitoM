using AitoGSM.Domain.Access;
using AitoGSM.Domain.Drawing;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Domain.Engineering;
using AitoGSM.Domain.GeoConvert;
using AitoGSM.Infrastructure.BaoCao;
using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.Drawing;
using AitoGSM.Infrastructure.GeoConvert;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.DoHoa;

/// <summary>Nắn ảnh 2 điểm: điểm ảnh (px, py – gốc trên trái) → tọa độ mét (x, y).</summary>
public sealed record DrawingMetaIn(string? Name, string? Kind, string? CrsId, Georef? Georef, bool ClearCrs = false,
    // DH-1: nhóm + thuộc tính trong bộ bản vẽ (null = giữ nguyên; ClearLine = bỏ gắn tuyến)
    string? Group = null, string? Code = null, Guid? LineId = null, bool ClearLine = false, string? Chainage = null, string? Block = null, string? ViewDir = null,
    double? ScaleH = null, double? ScaleV = null, double? XOriginM = null, int? SortOrder = null);
public sealed record MonitoringLineIn(string? Code, string? Name, string? Description, double[][]? Geometry, double? ChainageOrigin, double? SectionHalfWidth, Guid? PlanDrawingId);
public sealed record PlacementIn(double X, double Y);
/// <summary>DH-3 (7.5): một tờ in – ảnh PNG/JPG (base64) do màn hình Đồ họa vẽ (nền trắng nét đen).</summary>
public sealed record PrintPageIn(Guid DrawingId, string? Scale, string Image, DateTimeOffset? MeasuredAt = null, List<PrintSensorIn>? Sensors = null);
/// <summary>GD-v3 7.5 (ô «Bảng cảm biến cuối trang»): một dòng bảng – mã, giá trị đã định dạng (kèm đơn vị), mức.</summary>
public sealed record PrintSensorIn(string Code, string? Value, string? Level);
/// <summary>GD-v3 7.4: trả lại bản thuộc tính chờ duyệt (bắt buộc lý do).</summary>
public sealed record MetaDecisionIn(string? Reason);
/// <summary>GD-v3 7.5: TitleBlock = ô «Khung tên, thước tỷ lệ, mũi tên Bắc» (tắt → không vẽ khung tên).</summary>
public sealed record PrintSetIn(string? Paper, List<PrintPageIn> Pages, bool TitleBlock = true);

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

        g.MapGet("", async (HttpContext http, Guid projectId, AitoDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if (await ReadAsync(http, projectId) is { } f) return f;
            var list = await db.Drawings.AsNoTracking().Where(d => d.ProjectId == projectId)
                .Select(d => new { d.DrawingId, d.Name, d.Kind, d.SourceType, d.FileName, d.CrsId, d.UnitToMetre, bbox = new[] { d.MinX, d.MinY, d.MaxX, d.MaxY }, d.ItemCount, d.Sha256,
                    d.CreatedAt, d.Georef, d.Markup, d.Group, d.Code, d.LineId, d.ChainageM, d.Block, d.ViewDir, d.ScaleH, d.ScaleV, d.XOriginM, d.SortOrder,
                    d.PendingMeta, d.MetaStatus, d.MetaSubmittedBy, d.MetaSubmittedAt, d.MetaRejectReason })
                .ToListAsync(ct);
            // GD-v3 7.1: cảm biến trên từng bản vẽ (đặt tay + theo hồ sơ tọa độ) và số cảnh báo theo bản vẽ – cây «Chỉ bản vẽ có cảnh báo», huy hiệu Đỏ n / Vàng n,
            // tìm mã cảm biến → mở bản vẽ có cảm biến đó, chân cây đếm không trùng.
            var ids = list.Select(d => d.DrawingId).ToList();
            var placedBy = (await db.DrawingPlacements.AsNoTracking().Where(p => ids.Contains(p.DrawingId)).Select(p => new { p.DrawingId, p.PointId }).ToListAsync(ct))
                .GroupBy(p => p.DrawingId).ToDictionary(x => x.Key, x => x.Select(p => p.PointId).ToList());
            var survey = await SurveyAsync(db, projectId, clock.GetUtcNow(), ct);
            var ranks = await RanksAsync(db, projectId, ct);
            var onSheet = list.ToDictionary(d => d.DrawingId, d => DrawingSet.PointsOnSheet(d.Kind, d.CrsId, placedBy.GetValueOrDefault(d.DrawingId, []), survey));
            var tally = onSheet.ToDictionary(x => x.Key, x => DrawingSet.Tally(x.Value, ranks));
            var scope = (await http.ScopeAsync())!;
            var admins = scope.IsAitogy ? await db.Accounts.CountAsync(a => a.Role == Roles.AitogyAdmin && a.Status == "active", ct) : 0;
            // DH-1: cây bộ bản vẽ – TMB → MCD → MCN theo lý trình; nhóm mặc định theo Kind cho bản vẽ cũ
            var keyed = list.Select(d => (d, key: new DrawingSet.SheetKey(d.Code ?? d.Name, d.Group ?? (d.Kind == "SECTION" ? DrawingSet.Cross : DrawingSet.Plan), d.ChainageM, d.SortOrder))).ToList();
            var order = DrawingSet.Order(keyed.Select(x => x.key)).ToList();
            return Results.Ok(keyed.OrderBy(x => order.IndexOf(x.key)).Select(x => x.d).Select(d => new { d.DrawingId, d.Name, d.Kind, d.SourceType, d.FileName, d.CrsId, d.UnitToMetre, d.bbox, d.ItemCount, d.Sha256, d.CreatedAt,
                georef = d.Georef is null ? null : JsonSerializer.Deserialize<Georef>(d.Georef, Json), markup = d.Markup is null ? (JsonElement?)null : JsonDocument.Parse(d.Markup).RootElement.Clone(),
                group = d.Group ?? (d.Kind == "SECTION" ? DrawingSet.Cross : DrawingSet.Plan), d.Code, d.LineId, d.ChainageM,
                chainage = d.ChainageM is { } c ? DrawingSet.FormatChainage(c) : null, d.Block, d.ViewDir, d.ScaleH, d.ScaleV, d.XOriginM, d.SortOrder,
                sensorCount = onSheet[d.DrawingId].Count, pointIds = onSheet[d.DrawingId],
                alarmRed = tally[d.DrawingId].Red, alarmOrange = tally[d.DrawingId].Orange, alarmYellow = tally[d.DrawingId].Yellow,
                // GD-v3 7.4: thuộc tính chờ duyệt
                d.MetaStatus, pendingMeta = d.PendingMeta is null ? (JsonElement?)null : JsonDocument.Parse(d.PendingMeta).RootElement.Clone(), d.MetaSubmittedBy, d.MetaSubmittedAt,
                d.MetaRejectReason,
                canApproveMeta = scope.IsAitogy && d.MetaStatus == ApprovalFlow.Pending && d.MetaSubmittedBy is { } by && !TwoPersonRule.Blocks(by, scope.AccountId.ToString(), admins),
            }));
        });

        // GD-v3 7.6: thống kê dự án cho ngăn phải khi chưa có bản vẽ (số cảm biến, số đã có tọa độ) + chân cây (tổng cảm biến)
        g.MapGet("/summary", async (HttpContext http, Guid projectId, AitoDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if (await ReadAsync(http, projectId) is { } f) return f;
            var sensors = await db.MonitoringPoints.AsNoTracking().CountAsync(p => p.ProjectId == projectId, ct);
            var withCoords = (await SurveyAsync(db, projectId, clock.GetUtcNow(), ct)).Count;
            var drawings = await db.Drawings.AsNoTracking().CountAsync(d => d.ProjectId == projectId, ct);
            return Results.Ok(new { sensors, withCoords, drawings });
        });

        g.MapPost("", async (HttpContext http, Guid projectId, [FromForm] IFormFile file, [FromForm] string? name, [FromForm] string? kind, [FromForm] string? crsId,
            [FromForm] double? unitToMetre, [FromForm] int? width, [FromForm] int? height, AitoDbContext db, GcCatalog catalog, AitoGSM.Infrastructure.Import.SourceFileStore store,
            TimeProvider clock, CancellationToken ct,
            // GD-v3 7.5 (hộp «Thêm bản vẽ vào bộ»): nhóm, mã, tuyến, lý trình, khối, hướng nhìn, tỷ lệ – xếp thẳng vào bộ khi tải lên
            [FromForm] string? group = null, [FromForm] string? code = null, [FromForm] string? lineId = null, [FromForm] string? chainage = null,
            [FromForm] string? block = null, [FromForm] string? viewDir = null, [FromForm] double? scaleH = null, [FromForm] double? scaleV = null) =>
        {
            if (await WriteAsync(http, projectId) is { } f) return f;
            if (group is { Length: > 0 })
            {
                group = group.ToUpperInvariant();
                if (!DrawingSet.IsGroup(group)) return Bad(http, "Nhóm bản vẽ: TMB, MCD hoặc MCN.");
                kind = DrawingSet.KindOfGroup(group);
            }
            Guid? lid = null;
            if (lineId is { Length: > 0 }) { if (!Guid.TryParse(lineId, out var g0)) return Bad(http, "Tuyến quan trắc không hợp lệ."); lid = g0; }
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
                if (group is { Length: > 0 } || code is not null || lid is not null || chainage is not null || block is not null || viewDir is not null || scaleH is not null || scaleV is not null)
                {
                    var err2 = await ApplyMetaAsync(d, new DrawingMetaIn(null, null, null, null, Group: group is { Length: > 0 } ? group : null, Code: code, LineId: lid, Chainage: chainage,
                        Block: block, ViewDir: string.IsNullOrWhiteSpace(viewDir) ? null : viewDir, ScaleH: scaleH, ScaleV: scaleV), db, catalog, projectId, ct);
                    if (err2 is not null) return Bad(http, err2);
                }
                db.Drawings.Add(d);
                await db.SaveChangesAsync(ct);
                // Kiến trúc R01 tầng ①: giữ nguyên bản tệp bản vẽ / ảnh (vector chỉ là bản phái sinh)
                await store.SaveAsync(projectId, image ? "IMAGE" : "DRAWING", bare, image ? mime : (ext == ".dxf" ? "image/vnd.dxf" : "image/vnd.dwg"), bytes, d.CreatedBy, ct);
                return Results.Ok(new { d.DrawingId, d.Name, d.Kind, d.SourceType, d.ItemCount, bbox = new[] { d.MinX, d.MinY, d.MaxX, d.MaxY }, d.UnitToMetre });
            }
            finally { try { File.Delete(tmp); } catch (IOException) { /* bỏ qua */ } }
        }).AuditWrite("drawing.upload", "drawing").DisableAntiforgery().WithMetadata(new RequestSizeLimitAttribute(101L * 1024 * 1024)); // RS-06 + RS-17: tệp ≤ MaxBytes (100 MB) + phần form – Kestrel mặc định chỉ ≈ 28,6 MB

        // sửa tên / loại / hệ tọa độ / nắn ảnh 2 điểm
        g.MapPut("/{drawingId:guid}", async (HttpContext http, Guid projectId, Guid drawingId, DrawingMetaIn r, AitoDbContext db, GcCatalog catalog, CancellationToken ct) =>
        {
            if (await WriteAsync(http, projectId) is { } f) return f;
            var d = await db.Drawings.SingleOrDefaultAsync(x => x.DrawingId == drawingId && x.ProjectId == projectId, ct);
            if (d is null) return ApiProblem.NotFound(http);
            if (await ApplyMetaAsync(d, r, db, catalog, projectId, ct) is { } bad) return Bad(http, bad);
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
            return Results.Ok(new { d.DrawingId, d.Name, d.Kind, d.CrsId, bbox = new[] { d.MinX, d.MinY, d.MaxX, d.MaxY }, d.Group, d.Code, d.LineId, d.ChainageM });
        }).AuditWrite("drawing.update", "drawing"); // RS-06

        // GD-v3 7.4 «Lưu và gửi duyệt»: thuộc tính bản vẽ sửa trên màn hình Đồ họa thành bản CHỜ DUYỆT – người thứ hai duyệt mới áp vào bản vẽ
        // (TwoPersonRule: hệ thống chỉ 1 quản trị thì cho tự duyệt, có nhật ký). Kiểm tra hợp lệ ngay khi gửi (trên bản sao) để không duyệt phải bản lỗi.
        g.MapPost("/{drawingId:guid}/meta", async (HttpContext http, Guid projectId, Guid drawingId, DrawingMetaIn r, AitoDbContext db, GcCatalog catalog, AccessService audit,
            TimeProvider clock, CancellationToken ct) =>
        {
            if (await WriteAsync(http, projectId) is { } f) return f;
            var d = await db.Drawings.SingleOrDefaultAsync(x => x.DrawingId == drawingId && x.ProjectId == projectId, ct);
            if (d is null) return ApiProblem.NotFound(http);
            var meta = r with { Georef = null };
            if (await ApplyMetaAsync(CloneMeta(d), meta, db, catalog, projectId, ct) is { } bad) return Bad(http, bad);
            var scope = (await http.ScopeAsync())!;
            d.PendingMeta = JsonSerializer.Serialize(meta, Json);
            d.MetaStatus = d.MetaStatus == ApprovalFlow.Rejected ? ApprovalFlow.Next(ApprovalFlow.Rejected, ApprovalFlow.Submit) : ApprovalFlow.Pending;
            d.MetaSubmittedBy = scope.AccountId.ToString(); d.MetaSubmittedAt = clock.GetUtcNow(); d.MetaDecidedBy = null; d.MetaDecidedAt = null; d.MetaRejectReason = null;
            audit.Audit(scope.AccountId.ToString(), "drawing.meta.submit", "drawing", drawingId, projectId, meta, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { d.DrawingId, d.MetaStatus });
        });
        g.MapPost("/{drawingId:guid}/meta/approve", async (HttpContext http, Guid projectId, Guid drawingId, AitoDbContext db, GcCatalog catalog, AccessService audit,
            TimeProvider clock, CancellationToken ct) =>
        {
            if (await WriteAsync(http, projectId) is { } f) return f;
            var d = await db.Drawings.SingleOrDefaultAsync(x => x.DrawingId == drawingId && x.ProjectId == projectId, ct);
            if (d is null) return ApiProblem.NotFound(http);
            if (d.MetaStatus is not { } st || ApprovalFlow.Next(st, ApprovalFlow.Approve) is not { } next || d.PendingMeta is null)
                return Bad(http, "Chỉ duyệt được bản thuộc tính đang chờ duyệt.");
            var scope = (await http.ScopeAsync())!;
            var admins = await db.Accounts.CountAsync(a => a.Role == Roles.AitogyAdmin && a.Status == "active", ct);
            if (TwoPersonRule.Blocks(d.MetaSubmittedBy ?? "", scope.AccountId.ToString(), admins))
                return ApiProblem.Of(http, 403, "SEPARATION_OF_DUTIES", "Người duyệt phải khác người gửi.");
            var meta = JsonSerializer.Deserialize<DrawingMetaIn>(d.PendingMeta, Json)!;
            if (await ApplyMetaAsync(d, meta, db, catalog, projectId, ct) is { } bad) return Bad(http, bad);
            d.MetaStatus = next; d.PendingMeta = null; d.MetaDecidedBy = scope.AccountId.ToString(); d.MetaDecidedAt = clock.GetUtcNow();
            audit.Audit(scope.AccountId.ToString(), "drawing.meta.approve", "drawing", drawingId, projectId, new { selfApproved = d.MetaSubmittedBy == scope.AccountId.ToString() }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
        g.MapPost("/{drawingId:guid}/meta/reject", async (HttpContext http, Guid projectId, Guid drawingId, MetaDecisionIn b, AitoDbContext db, AccessService audit,
            TimeProvider clock, CancellationToken ct) =>
        {
            if (await WriteAsync(http, projectId) is { } f) return f;
            var d = await db.Drawings.SingleOrDefaultAsync(x => x.DrawingId == drawingId && x.ProjectId == projectId, ct);
            if (d is null) return ApiProblem.NotFound(http);
            if (string.IsNullOrWhiteSpace(b.Reason)) return Bad(http, "Trả lại cần lý do.");
            if (d.MetaStatus is not { } st || ApprovalFlow.Next(st, ApprovalFlow.Reject) is not { } next) return Bad(http, "Chỉ trả lại được bản đang chờ duyệt.");
            var scope = (await http.ScopeAsync())!;
            d.MetaStatus = next; d.MetaRejectReason = b.Reason.Trim()[..Math.Min(1000, b.Reason.Trim().Length)]; d.MetaDecidedBy = scope.AccountId.ToString(); d.MetaDecidedAt = clock.GetUtcNow();
            audit.Audit(scope.AccountId.ToString(), "drawing.meta.reject", "drawing", drawingId, projectId, new { reason = d.MetaRejectReason }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // DH-3 (7.4 – 38): thay tệp bản vẽ – giữ vị trí cảm biến + vẽ thêm + thuộc tính bộ bản vẽ; báo nếu khung bản vẽ lệch (> 5 % đường chéo).
        // Cùng loại nguồn (CAD ↔ CAD, ảnh ↔ ảnh). Tệp cũ vẫn ở kho tệp gốc (theo SHA-256).
        g.MapPost("/{drawingId:guid}/replace", async (HttpContext http, Guid projectId, Guid drawingId, [FromForm] IFormFile file, [FromForm] double? unitToMetre,
            [FromForm] int? width, [FromForm] int? height, AitoDbContext db, AitoGSM.Infrastructure.Import.SourceFileStore store, CancellationToken ct) =>
        {
            if (await WriteAsync(http, projectId) is { } f) return f;
            var d = await db.Drawings.SingleOrDefaultAsync(x => x.DrawingId == drawingId && x.ProjectId == projectId, ct);
            if (d is null) return ApiProblem.NotFound(http);
            if (file is null || file.Length == 0) return Bad(http, "Chưa chọn tệp bản vẽ.");
            var original = Path.GetFileName(file.FileName ?? "ban-ve.dwg");
            var bare = original.EndsWith(".gz", StringComparison.OrdinalIgnoreCase) ? original[..^3] : original;
            var ext = Path.GetExtension(bare).ToLowerInvariant();
            var image = ImageMime.TryGetValue(ext, out var mime);
            if (!image && ext is not (".dwg" or ".dxf")) return Bad(http, "Bản vẽ: .dwg, .dxf hoặc ảnh .png / .jpg / .webp.");
            if (image != (d.SourceType == "IMAGE")) return Bad(http, "Tệp thay phải cùng loại với tệp cũ (bản vẽ CAD ↔ CAD, ảnh ↔ ảnh).");
            if (image && (width is not > 0 || height is not > 0 || width > 30000 || height > 30000)) return Bad(http, "Ảnh nền: thiếu kích thước (rộng / cao điểm ảnh).");
            var old = new[] { d.MinX, d.MinY, d.MaxX, d.MaxY };
            var tmp = Path.Combine(Path.GetTempPath(), $"aito-drw-{Guid.NewGuid():N}{ext}");
            try
            {
                if (await SaveAsync(file, tmp, ct) is { } err) return Bad(http, err);
                var bytes = await File.ReadAllBytesAsync(tmp, ct);
                if (image)
                {
                    d.ImageMime = mime; d.Vector = bytes; d.ItemCount = 1;
                    var gr = d.Georef is null ? new Georef(0, height!.Value, 0, 0, width!.Value, 0, width.Value, height.Value) : JsonSerializer.Deserialize<Georef>(d.Georef, Json)!;
                    d.Georef = JsonSerializer.Serialize(gr, Json);
                    DrawingGeoref.SetBbox(d, gr, width!.Value, height!.Value); // giữ phép nắn cũ
                }
                else
                {
                    DrawingConverter.Result res;
                    try { res = DrawingConverter.Convert(tmp, ext == ".dxf", unitToMetre ?? d.UnitToMetre); }
                    catch (Exception ex) when (ex is not OperationCanceledException) { return ApiProblem.Of(http, 422, "DRAWING_INVALID", $"Không đọc được bản vẽ: {ex.Message}"); }
                    d.UnitToMetre = res.UnitToMetre; d.MinX = res.Vector.Bbox[0]; d.MinY = res.Vector.Bbox[1]; d.MaxX = res.Vector.Bbox[2]; d.MaxY = res.Vector.Bbox[3];
                    d.ItemCount = res.Vector.Items.Count; d.Vector = DrawingConverter.Pack(res.Vector);
                }
                d.FileName = bare; d.Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
                await db.SaveChangesAsync(ct);
                await store.SaveAsync(projectId, image ? "IMAGE" : "DRAWING", bare, image ? mime : (ext == ".dxf" ? "image/vnd.dxf" : "image/vnd.dwg"), bytes, http.User.AccountId().ToString(), ct);
                var diag = Math.Max(1e-9, Math.Sqrt((old[2] - old[0]) * (old[2] - old[0]) + (old[3] - old[1]) * (old[3] - old[1])));
                var shift = new[] { d.MinX - old[0], d.MinY - old[1], d.MaxX - old[2], d.MaxY - old[3] }.Max(Math.Abs) / diag;
                return Results.Ok(new { d.DrawingId, d.FileName, bbox = new[] { d.MinX, d.MinY, d.MaxX, d.MaxY }, shiftRatio = shift,
                    warning = shift > 0.05 ? $"Khung bản vẽ mới lệch {shift:P0} so với bản cũ – kiểm tra vị trí cảm biến và vẽ thêm (vẫn giữ nguyên tọa độ cũ)." : null });
            }
            finally { try { File.Delete(tmp); } catch (IOException) { /* bỏ qua */ } }
        }).AuditWrite("drawing.replace", "drawing").DisableAntiforgery().WithMetadata(new RequestSizeLimitAttribute(101L * 1024 * 1024)); // RS-06 + RS-17: tệp ≤ MaxBytes (100 MB) + phần form – Kestrel mặc định chỉ ≈ 28,6 MB

        // DH-1: đường cắt TỰ SINH trên Tổng mặt bằng – mỗi mặt cắt ngang có tuyến + lý trình → đoạn vuông góc tuyến (bấm được → mở mặt cắt)
        g.MapGet("/{drawingId:guid}/section-lines", async (HttpContext http, Guid projectId, Guid drawingId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await ReadAsync(http, projectId) is { } f) return f;
            if (!await db.Drawings.AnyAsync(x => x.DrawingId == drawingId && x.ProjectId == projectId, ct)) return ApiProblem.NotFound(http);
            var lines = await db.MonitoringLines.AsNoTracking().Where(l => l.ProjectId == projectId && (l.PlanDrawingId == null || l.PlanDrawingId == drawingId)).ToListAsync(ct);
            var cross = await db.Drawings.AsNoTracking().Where(x => x.ProjectId == projectId && x.LineId != null && x.ChainageM != null && (x.Group == DrawingSet.Cross || (x.Group == null && x.Kind == "SECTION")))
                .Select(x => new { x.DrawingId, x.Code, x.Name, x.LineId, x.ChainageM, x.Block }).ToListAsync(ct);
            var outLines = lines.Select(l => new { l.LineId, l.Code, l.Name, geometry = JsonSerializer.Deserialize<double[][]>(l.Geometry, Json) ?? [], l.ChainageOrigin }).ToList();
            var sections = cross.Select(c =>
            {
                var l = lines.FirstOrDefault(x => x.LineId == c.LineId);
                if (l is null) return null;
                var g2 = (JsonSerializer.Deserialize<double[][]>(l.Geometry, Json) ?? []).Where(p => p.Length >= 2).Select(p => (p[0], p[1])).ToList();
                var s2 = DrawingSet.SectionLine(g2, l.ChainageOrigin, c.ChainageM!.Value, l.SectionHalfWidth);
                return s2 is { } v ? new { c.DrawingId, code = c.Code ?? c.Name, chainage = DrawingSet.FormatChainage(c.ChainageM.Value), c.Block, lineCode = l.Code,
                    a = new[] { v.A.X, v.A.Y }, b = new[] { v.B.X, v.B.Y }, center = new[] { v.Center.X, v.Center.Y } } : null;
            }).Where(x => x is not null).ToList();
            return Results.Ok(new { lines = outLines, sections });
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
        }).AuditWrite("drawing.markup", "drawing"); // RS-06

        // DH-3 (bộ bản vẽ – 7.5): in PDF CẢ BỘ – mỗi tờ một trang khổ ngang + khung tên; tên/mã/loại lấy từ hồ sơ bản vẽ (không tin giao diện). Mọi người xem được dự án đều in được.
        g.MapPost("/print-pdf", async (HttpContext http, Guid projectId, PrintSetIn r, AitoDbContext db, AccessService audit, TimeProvider clock, CancellationToken ct) =>
        {
            if (await ReadAsync(http, projectId) is { } f) return f;
            if (r.Pages is not { Count: > 0 and <= 200 }) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chọn 1–200 tờ để in.");
            var ids = r.Pages.Select(x => x.DrawingId).Distinct().ToList();
            var meta = await db.Drawings.AsNoTracking().Where(x => x.ProjectId == projectId && ids.Contains(x.DrawingId) && x.DeletedAt == null)
                .Select(x => new { x.DrawingId, x.Name, x.Code, x.Kind }).ToDictionaryAsync(x => x.DrawingId, ct);
            if (meta.Count != ids.Count) return ApiProblem.NotFound(http);
            var pages = new List<DrawingPrintPage>();
            long total = 0;
            foreach (var x in r.Pages)
            {
                byte[] img;
                try { img = Convert.FromBase64String(x.Image.Contains(',') ? x.Image[(x.Image.IndexOf(',') + 1)..] : x.Image); }
                catch (FormatException) { return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Ảnh tờ in không hợp lệ."); }
                bool png = img.Length > 8 && img[0] == 0x89 && img[1] == 0x50, jpg = img.Length > 3 && img[0] == 0xFF && img[1] == 0xD8;
                if (!png && !jpg) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Tờ in phải là ảnh PNG hoặc JPG.");
                total += img.Length;
                var m = meta[x.DrawingId];
                if (x.Sensors is { Count: > 500 }) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Bảng cảm biến tối đa 500 dòng mỗi tờ.");
                var rows = x.Sensors?.Select(s => new DrawingPrintSensor(Cut(s.Code, 40), s.Value is null ? null : Cut(s.Value, 40), s.Level is null ? null : Cut(s.Level, 24))).ToList();
                pages.Add(new DrawingPrintPage(m.Name, m.Code, m.Kind == "SECTION" ? "Mặt cắt" : "Mặt bằng", string.IsNullOrWhiteSpace(x.Scale) ? null : x.Scale.Trim()[..Math.Min(20, x.Scale.Trim().Length)], img,
                    x.MeasuredAt, rows));
            }
            if (total > 120L * 1024 * 1024) return ApiProblem.Of(http, 413, "PAYLOAD_TOO_LARGE", "Tổng ảnh quá 120 MB – in ít tờ hơn.");
            var proj = await db.Projects.AsNoTracking().Where(x => x.ProjectId == projectId).Select(x => new { x.Code, x.Name }).SingleAsync(ct);
            var bytes = DrawingSetPdf.Render(pages, r.Paper ?? "A3", $"{proj.Code} – {proj.Name}", clock.GetUtcNow().ToOffset(TimeSpan.FromHours(7)), r.TitleBlock);
            var scope = (await http.ScopeAsync())!;
            audit.Audit(scope.AccountId.ToString(), "drawing.print", "project", projectId, projectId, new { pages = pages.Count, paper = r.Paper ?? "A3", size = bytes.Length }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            http.Response.Headers.CacheControl = "no-store";
            return Results.File(bytes, "application/pdf", $"AitoGSM_{proj.Code}_BoBanVe.pdf");
        }).WithMetadata(new RequestSizeLimitAttribute(170L * 1024 * 1024));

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

        // DH-3 (7.4 – 39): xóa = vào Thùng rác 30 ngày (khôi phục được, kèm vị trí cảm biến và vẽ thêm) – trước đây xóa mềm không khôi phục được
        g.MapDelete("/{drawingId:guid}", async (HttpContext http, Guid projectId, Guid drawingId, AitoDbContext db, AitoGSM.Infrastructure.Setup.TrashService trash, CancellationToken ct) =>
        {
            if (await WriteAsync(http, projectId) is { } f) return f;
            if (!await db.Drawings.AnyAsync(x => x.DrawingId == drawingId && x.ProjectId == projectId, ct)) return ApiProblem.NotFound(http);
            var item = await trash.TrashAsync(TrashKinds.Drawing, drawingId, http.User.AccountId(), ct);
            return Results.Ok(new { item.TrashId, item.Label, purgeAfter = item.DeletedAt + AitoGSM.Infrastructure.Setup.TrashService.Retention });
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
        }).AuditWrite("drawing.placement.set", "drawing"); // RS-06
        g.MapDelete("/{drawingId:guid}/placements/{pointId:guid}", async (HttpContext http, Guid projectId, Guid drawingId, Guid pointId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await WriteAsync(http, projectId) is { } f) return f;
            await db.DrawingPlacements.Where(x => x.DrawingId == drawingId && x.PointId == pointId).ExecuteDeleteAsync(ct);
            return Results.NoContent();
        }).AuditWrite("drawing.placement.remove", "drawing"); // RS-06

        // cảm biến trên bản vẽ: đặt tay (ưu tiên) → hồ sơ tọa độ (mặt bằng); kèm danh sách điểm chưa đặt
        g.MapGet("/{drawingId:guid}/sensors", async (HttpContext http, Guid projectId, Guid drawingId, AitoDbContext db, GcCatalog catalog, TimeProvider clock, CancellationToken ct) =>
        {
            if (await ReadAsync(http, projectId) is { } f) return f;
            var d = await db.Drawings.AsNoTracking().Where(x => x.DrawingId == drawingId && x.ProjectId == projectId).Select(x => new { x.CrsId, x.Kind }).SingleOrDefaultAsync(ct);
            if (d is null) return ApiProblem.NotFound(http);
            var at = clock.GetUtcNow();
            var points = await db.MonitoringPoints.AsNoTracking().Where(p => p.ProjectId == projectId).OrderBy(p => p.Code)
                .Select(p => new { p.PointId, p.Code, p.Name, p.PointType, p.QuantityTerm }).ToListAsync(ct);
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
                if (x is null || y is null || !double.IsFinite(x.Value) || !double.IsFinite(y.Value)) { unplaced.Add(new { p.PointId, p.Code, p.Name, p.PointType, p.QuantityTerm, measurementIds = mids }); continue; }
                rows.Add(new { p.PointId, p.Code, p.Name, p.PointType, p.QuantityTerm, x, y, source = src, elevation = gv?.Elevation, measurementIds = mids }); // quantityTerm: ký hiệu TCVN 8215
            }
            return Results.Ok(new { crsId = d.CrsId, kind = d.Kind, note, points = rows, unplaced });
        });
        // DH-1: tuyến quan trắc (mã, tên, mô tả, hình học trên TMB). AITOGY sửa; khách hàng xem.
        var lg = app.MapGroup("/api/v1/projects/{projectId:guid}/monitoring-lines").RequireAuthorization().RequireCsrfHeaderOnWrites();
        lg.MapGet("", async (HttpContext http, Guid projectId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await ReadAsync(http, projectId) is { } f) return f;
            var list = await db.MonitoringLines.AsNoTracking().Where(l => l.ProjectId == projectId).OrderBy(l => l.Code).ToListAsync(ct);
            return Results.Ok(list.Select(l => new { l.LineId, l.Code, l.Name, l.Description, geometry = JsonSerializer.Deserialize<double[][]>(l.Geometry, Json), l.ChainageOrigin, l.SectionHalfWidth, l.PlanDrawingId }));
        });
        lg.MapPost("", async (HttpContext http, Guid projectId, MonitoringLineIn r, AitoDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if (await WriteAsync(http, projectId) is { } f) return f;
            if (LineError(r, true) is { } e) return Bad(http, e);
            if (await db.MonitoringLines.AnyAsync(l => l.ProjectId == projectId && l.Code == r.Code!.Trim(), ct)) return Bad(http, $"Đã có tuyến mã {r.Code!.Trim()}.");
            var l = new MonitoringLine
            {
                LineId = Guid.CreateVersion7(), ProjectId = projectId, Code = r.Code!.Trim(), Name = (r.Name ?? r.Code!).Trim(), Description = r.Description?.Trim(),
                Geometry = JsonSerializer.Serialize(r.Geometry, Json), ChainageOrigin = r.ChainageOrigin ?? 0, SectionHalfWidth = r.SectionHalfWidth ?? 30,
                PlanDrawingId = r.PlanDrawingId, CreatedAt = clock.GetUtcNow(), CreatedBy = http.User.AccountId().ToString(),
            };
            db.MonitoringLines.Add(l);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/projects/{projectId}/monitoring-lines/{l.LineId}", new { l.LineId, l.Code });
        }).AuditWrite("monitoring_line.create", "monitoring_line"); // RS-06
        lg.MapPut("/{lineId:guid}", async (HttpContext http, Guid projectId, Guid lineId, MonitoringLineIn r, AitoDbContext db, CancellationToken ct) =>
        {
            if (await WriteAsync(http, projectId) is { } f) return f;
            var l = await db.MonitoringLines.SingleOrDefaultAsync(x => x.LineId == lineId && x.ProjectId == projectId, ct);
            if (l is null) return ApiProblem.NotFound(http);
            if (LineError(r, false) is { } e) return Bad(http, e);
            if (r.Code is { } c) l.Code = c.Trim();
            if (r.Name is { } n) l.Name = n.Trim();
            if (r.Description is { } d) l.Description = d.Trim();
            if (r.Geometry is { } g2) l.Geometry = JsonSerializer.Serialize(g2, Json);
            if (r.ChainageOrigin is { } o) l.ChainageOrigin = o;
            if (r.SectionHalfWidth is { } w) l.SectionHalfWidth = w;
            if (r.PlanDrawingId is { } pd) l.PlanDrawingId = pd;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }).AuditWrite("monitoring_line.update", "monitoring_line"); // RS-06
        lg.MapDelete("/{lineId:guid}", async (HttpContext http, Guid projectId, Guid lineId, AitoDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if (await WriteAsync(http, projectId) is { } f) return f;
            var l = await db.MonitoringLines.SingleOrDefaultAsync(x => x.LineId == lineId && x.ProjectId == projectId, ct);
            if (l is null) return ApiProblem.NotFound(http);
            l.DeletedAt = clock.GetUtcNow();
            foreach (var d in await db.Drawings.Where(x => x.LineId == lineId).ToListAsync(ct)) d.LineId = null; // mặt cắt giữ nguyên, chỉ bỏ gắn tuyến
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }).AuditWrite("monitoring_line.delete", "monitoring_line"); // RS-06

        return app;
    }

    private static string Cut(string s, int n) { var t = s.Trim(); return t.Length > n ? t[..n] : t; }

    /// <summary>Áp thuộc tính (tên, loại, hệ tọa độ, nhóm, mã, tuyến, lý trình, khối, hướng nhìn, tỷ lệ, gốc trục, thứ tự) – null = giữ nguyên. Lỗi → câu báo.</summary>
    internal static async Task<string?> ApplyMetaAsync(DrawingSheet d, DrawingMetaIn r, AitoDbContext db, GcCatalog catalog, Guid projectId, CancellationToken ct)
    {
        if (r.Name is { } n) d.Name = Clip(n, d.Name);
        if (r.Kind is { } k) { k = k.ToUpperInvariant(); if (k is not ("PLAN" or "SECTION")) return "Loại bản vẽ: PLAN hoặc SECTION."; d.Kind = k; if (k == "SECTION") d.CrsId = null; }
        if (r.Group is { } grp)
        {
            grp = grp.ToUpperInvariant();
            if (!DrawingSet.IsGroup(grp)) return "Nhóm bản vẽ: TMB, MCD hoặc MCN.";
            d.Group = grp;
            if (r.Kind is null) { d.Kind = DrawingSet.KindOfGroup(grp); if (d.Kind == "SECTION") d.CrsId = null; } // GD-v3 7.4: đổi nhóm → đổi loại theo
        }
        if (r.ClearCrs) d.CrsId = null;
        else if (r.CrsId is { Length: > 0 } c && d.Kind == "PLAN")
        {
            if ((await catalog.ResolveAsync(c, null, ct)).Crs is null) return $"Hệ tọa độ {c} không có trong danh mục.";
            d.CrsId = c;
        }
        // DH-1: thuộc tính trong bộ bản vẽ
        if (r.Code is { } code) d.Code = string.IsNullOrWhiteSpace(code) ? null : code.Trim()[..Math.Min(code.Trim().Length, 40)];
        if (r.ClearLine) d.LineId = null;
        else if (r.LineId is { } lid)
        {
            if (!await db.MonitoringLines.AnyAsync(l => l.LineId == lid && l.ProjectId == projectId, ct)) return "Tuyến quan trắc không thuộc dự án.";
            d.LineId = lid;
        }
        if (r.Chainage is { } ch)
        {
            if (string.IsNullOrWhiteSpace(ch)) d.ChainageM = null;
            else if (DrawingSet.ParseChainage(ch) is { } m) d.ChainageM = m;
            else return "Lý trình viết dạng 0+072.";
        }
        if (r.Block is { } blk) d.Block = string.IsNullOrWhiteSpace(blk) ? null : blk.Trim()[..Math.Min(blk.Trim().Length, 60)];
        if (r.ViewDir is { } vd) { vd = vd.ToUpperInvariant(); if (vd is not ("DOWNSTREAM" or "UPSTREAM" or "LEFT" or "RIGHT")) return "Hướng nhìn không hợp lệ."; d.ViewDir = vd; }
        if (r.ScaleH is { } sh) { if (sh <= 0) return "Tỷ lệ ngang phải dương."; d.ScaleH = sh; }
        if (r.ScaleV is { } sv) { if (sv <= 0) return "Tỷ lệ đứng phải dương."; d.ScaleV = sv; }
        if (r.XOriginM is { } xo) d.XOriginM = xo;
        if (r.SortOrder is { } so) d.SortOrder = so;
        return null;
    }

    /// <summary>Bản sao chỉ phần thuộc tính – để kiểm tra bản chờ duyệt mà không sửa bản vẽ thật.</summary>
    private static DrawingSheet CloneMeta(DrawingSheet d) => new()
    {
        DrawingId = d.DrawingId, ProjectId = d.ProjectId, Name = d.Name, Kind = d.Kind, FileName = d.FileName, Sha256 = d.Sha256, CreatedBy = d.CreatedBy, Vector = [],
        CrsId = d.CrsId, SourceType = d.SourceType, Group = d.Group, Code = d.Code, LineId = d.LineId, ChainageM = d.ChainageM, Block = d.Block, ViewDir = d.ViewDir,
        ScaleH = d.ScaleH, ScaleV = d.ScaleV, XOriginM = d.XOriginM, SortOrder = d.SortOrder,
    };

    /// <summary>Điểm có hồ sơ tọa độ đã duyệt, đang hiệu lực (cùng điều kiện GET …/sensors).</summary>
    private static async Task<List<DrawingSet.SurveyPos>> SurveyAsync(AitoDbContext db, Guid projectId, DateTimeOffset at, CancellationToken ct)
    {
        var pts = (await db.MonitoringPoints.AsNoTracking().Where(p => p.ProjectId == projectId).Select(p => p.PointId).ToListAsync(ct)).ToHashSet();
        var geo = await db.GeometryVersions.AsNoTracking().Where(x => x.ProjectId == projectId && x.ObjectKind == "POINT" && x.SupersededAt == null
                && x.Status == ApprovalStatuses.Approved && x.EffectiveFrom <= at && (x.EffectiveTo == null || x.EffectiveTo > at))
            .Select(x => new { x.ObjectId, x.EffectiveFrom, x.SourceCrs, x.Wgs84Lon, x.Wgs84Lat }).ToListAsync(ct);
        return geo.Where(x => pts.Contains(x.ObjectId)).GroupBy(x => x.ObjectId).Select(x => x.OrderByDescending(v => v.EffectiveFrom).First())
            .Select(x => new DrawingSet.SurveyPos(x.ObjectId, x.SourceCrs, x.Wgs84Lon is not null && x.Wgs84Lat is not null)).ToList();
    }

    /// <summary>Cấp cảnh báo đang mở cao nhất theo điểm đo (3 Đỏ · 2 Cam · 1 Vàng).</summary>
    private static async Task<Dictionary<Guid, int>> RanksAsync(AitoDbContext db, Guid projectId, CancellationToken ct)
    {
        var rows = await (from s in db.AlarmStates.AsNoTracking().Where(x => x.ProjectId == projectId && x.OpenEpisodeId != null)
                          join e in db.AlarmEpisodes.AsNoTracking() on s.OpenEpisodeId equals (Guid?)e.EpisodeId
                          join m in db.Measurements.AsNoTracking() on s.MeasurementId equals m.MeasurementId
                          where m.PointId != null
                          select new { PointId = m.PointId!.Value, e.LevelRank }).ToListAsync(ct);
        return rows.GroupBy(x => x.PointId).ToDictionary(x => x.Key, x => x.Max(v => v.LevelRank));
    }

    private static string? LineError(MonitoringLineIn r, bool create)
    {
        if (create && string.IsNullOrWhiteSpace(r.Code)) return "Tuyến cần mã (vd. T1).";
        if (r.Code is { Length: > 40 }) return "Mã tuyến tối đa 40 ký tự.";
        if ((create || r.Geometry is not null) && (r.Geometry is null || r.Geometry.Length < 2 || r.Geometry.Any(p => p.Length < 2 || !double.IsFinite(p[0]) || !double.IsFinite(p[1]))))
            return "Hình học tuyến cần ít nhất 2 điểm [x, y].";
        if (r.SectionHalfWidth is <= 0) return "Bề rộng đường cắt phải dương.";
        return null;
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
