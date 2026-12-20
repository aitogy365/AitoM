using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Api.DoHoa;
using AitoGSM.Domain.Access;
using AitoGSM.Domain.GeoConvert;
using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.Drawing;
using AitoGSM.Infrastructure.GeoConvert;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.ThietLap;

/// <summary>Tọa độ phẳng của điểm đo theo TÊN (hệ <see cref="CrsId"/>, [Đông, Bắc]) – máy chủ đổi sang WGS-84 bằng thư viện chuyển hệ của chính nó.</summary>
public sealed record ImportCoordinates(string CrsId, Dictionary<string, double[]> Points);
/// <summary>Tuyến quan trắc (hình học theo tọa độ bản vẽ TMB <see cref="PlanDrawing"/> – mã bản vẽ trong gói).</summary>
public sealed record ImportLine(string Code, string Name, string? Description, double[][] Geometry, double ChainageOrigin, double SectionHalfWidth, string? PlanDrawing);
/// <summary>Bản vẽ DXF (nội dung chữ) + thuộc tính bộ bản vẽ + vị trí cảm biến (tên điểm → [x, y] của bản vẽ).</summary>
public sealed record ImportDrawing(string Code, string Name, string Group, string FileName, string Dxf, string? CrsId, string? Line, string? Chainage, string? ViewDir,
    double? ScaleH, double? ScaleV, double? XOriginM, int? SortOrder, Dictionary<string, double[]>? Placements);
/// <summary>Vai trò chuỗi số (RESERVOIR_UP / RESERVOIR_DOWN…) gán cho kết quả kỹ thuật của điểm cùng tên.</summary>
public sealed record ImportRole(string Sensor, string Role);
/// <summary>Tài khoản xem cho khách (chỉ xem dự án vừa nhập) – mật khẩu tạm chỉ in ra một lần.</summary>
public sealed record ImportViewer(string Email, string DisplayName);

/// <summary>
/// Phần mở rộng gói nhập (bộ giả lập đập đất 150 VW – chủ dự án duyệt 20/12/2026): tọa độ VN-2000 → WGS-84, bộ bản vẽ Đồ họa (TMB / MCD / MCN qua ĐÚNG bộ đổi DXF
/// của nút «Thêm bản vẽ»), tuyến quan trắc, vị trí cảm biến trên mặt cắt, vai trò mực nước (MNTL / MNHL trên mặt cắt), tài khoản xem cho khách.
/// </summary>
public static class ImportExtras
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Điền kinh độ / vĩ độ (WGS-84) cho cảm biến có trong <paramref name="c"/> và tâm dự án. Lỗi → thông báo (không lưu gì).</summary>
    public static async Task<(ProjectPlan? Plan, string? Error)> ApplyCoordinatesAsync(ProjectPlan plan, ImportCoordinates c, GcCatalog catalog, CancellationToken ct)
    {
        var src = (await catalog.ResolveAsync(c.CrsId, null, ct)).Crs; var wgs = (await catalog.ResolveAsync("EPSG:4326", null, ct)).Crs;
        if (src is null || wgs is null) return (null, $"Hệ tọa độ {c.CrsId} không có trong danh mục.");
        var (op, _, msg) = CrsOperation.Create(src, wgs);
        if (op is null) return (null, $"Không đổi được {c.CrsId} → WGS-84: {msg}");
        var ll = new Dictionary<string, (double Lon, double Lat)>(StringComparer.Ordinal);
        foreach (var (name, p) in c.Points)
        {
            if (p.Length < 2 || !double.IsFinite(p[0]) || !double.IsFinite(p[1])) return (null, $"Tọa độ của {name} không hợp lệ.");
            var (lon, lat) = op.Apply(p[0], p[1]);
            ll[name] = (Math.Round(lon, 9), Math.Round(lat, 9));
        }
        var loggers = plan.Dataloggers?.Select(l => l with
        {
            Sensors = [.. l.Sensors.Select(s => ll.TryGetValue(s.Name, out var x) ? s with { Lat = x.Lat, Lon = x.Lon } : s)],
        }).ToList();
        var project = ll.Count == 0 ? plan.Project : plan.Project with
        {
            Latitude = plan.Project.Latitude ?? Math.Round(ll.Values.Average(v => v.Lat), 7), Longitude = plan.Project.Longitude ?? Math.Round(ll.Values.Average(v => v.Lon), 7),
        };
        return (plan with { Project = project, Dataloggers = loggers }, null);
    }

    /// <summary>Bản vẽ + tuyến + vị trí + vai trò + tài khoản khách cho dự án vừa lưu. Trả danh sách cảnh báo (không dừng).</summary>
    public static async Task<List<string>> ApplyAsync(IServiceProvider sp, Guid projectId, ImportBundle b, string actor, string reason, CancellationToken ct)
    {
        var db = sp.GetRequiredService<AitoDbContext>();
        var catalog = sp.GetRequiredService<GcCatalog>();
        var store = sp.GetRequiredService<AitoGSM.Infrastructure.Import.SourceFileStore>();
        var audit = sp.GetRequiredService<AccessService>();
        var now = sp.GetRequiredService<TimeProvider>().GetUtcNow();
        var notes = new List<string>();
        var points = (await db.MonitoringPoints.AsNoTracking().Where(p => p.ProjectId == projectId).Select(p => new { p.PointId, p.Code }).ToListAsync(ct))
            .ToDictionary(p => p.Code, p => p.PointId, StringComparer.Ordinal);

        // 1. bản vẽ (chưa gắn tuyến) – qua đúng bộ đổi DXF của nút «Thêm bản vẽ»
        var sheets = new Dictionary<string, DrawingSheet>(StringComparer.Ordinal);
        foreach (var d in b.Drawings ?? [])
        {
            var bytes = Encoding.UTF8.GetBytes(d.Dxf);
            var tmp = Path.Combine(Path.GetTempPath(), $"aito-imp-{Guid.NewGuid():N}.dxf");
            try
            {
                await File.WriteAllBytesAsync(tmp, bytes, ct);
                var res = DrawingConverter.Convert(tmp, dxf: true);
                var group = d.Group.ToUpperInvariant();
                var sheet = new DrawingSheet
                {
                    DrawingId = Guid.CreateVersion7(), ProjectId = projectId, Name = d.Name, Kind = AitoGSM.Domain.Drawing.DrawingSet.KindOfGroup(group), FileName = d.FileName,
                    Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)), CreatedAt = now, CreatedBy = actor, UnitToMetre = res.UnitToMetre,
                    MinX = res.Vector.Bbox[0], MinY = res.Vector.Bbox[1], MaxX = res.Vector.Bbox[2], MaxY = res.Vector.Bbox[3], ItemCount = res.Vector.Items.Count,
                    Vector = DrawingConverter.Pack(res.Vector),
                };
                var err = await DrawingEndpoints.ApplyMetaAsync(sheet, new DrawingMetaIn(null, null, d.CrsId, null, Group: group, Code: d.Code, Chainage: d.Chainage,
                    ViewDir: d.ViewDir, ScaleH: d.ScaleH, ScaleV: d.ScaleV, XOriginM: d.XOriginM, SortOrder: d.SortOrder), db, catalog, projectId, ct);
                if (err is not null) { notes.Add($"Bản vẽ {d.Code}: {err}"); continue; }
                db.Drawings.Add(sheet);
                await db.SaveChangesAsync(ct);
                await store.SaveAsync(projectId, "DRAWING", d.FileName, "image/vnd.dxf", bytes, actor, ct);
                sheets[d.Code] = sheet;
            }
            catch (InvalidOperationException ex) { notes.Add($"Bản vẽ {d.Code}: {ex.Message}"); }
            finally { try { File.Delete(tmp); } catch (IOException) { /* bỏ qua */ } }
        }

        // 2. tuyến quan trắc trên TMB, rồi gắn mặt cắt vào tuyến (đường cắt trên TMB tự sinh)
        var lines = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var l in b.Lines ?? [])
        {
            var line = new MonitoringLine
            {
                LineId = Guid.CreateVersion7(), ProjectId = projectId, Code = l.Code, Name = l.Name, Description = l.Description, Geometry = JsonSerializer.Serialize(l.Geometry, Json),
                ChainageOrigin = l.ChainageOrigin, SectionHalfWidth = l.SectionHalfWidth, PlanDrawingId = l.PlanDrawing is { } pd && sheets.TryGetValue(pd, out var ps) ? ps.DrawingId : null,
                CreatedAt = now, CreatedBy = actor,
            };
            db.MonitoringLines.Add(line);
            lines[l.Code] = line.LineId;
        }
        await db.SaveChangesAsync(ct);
        foreach (var d in b.Drawings ?? [])
        {
            if (d.Line is null || !sheets.TryGetValue(d.Code, out var sheet)) continue;
            if (!lines.TryGetValue(d.Line, out var lid)) { notes.Add($"Bản vẽ {d.Code}: không có tuyến {d.Line}"); continue; }
            if (await DrawingEndpoints.ApplyMetaAsync(sheet, new DrawingMetaIn(null, null, null, null, LineId: lid), db, catalog, projectId, ct) is { } e) notes.Add($"Bản vẽ {d.Code}: {e}");
        }
        // 3. vị trí cảm biến trên bản vẽ (mặt cắt: lý trình / khoảng cách – cao độ)
        var placed = 0;
        foreach (var d in b.Drawings ?? [])
        {
            if (!sheets.TryGetValue(d.Code, out var sheet)) continue;
            foreach (var (name, xy) in d.Placements ?? [])
            {
                if (!points.TryGetValue(name, out var pid)) { notes.Add($"Bản vẽ {d.Code}: không thấy điểm đo {name}"); continue; }
                if (xy.Length < 2 || !double.IsFinite(xy[0]) || !double.IsFinite(xy[1])) { notes.Add($"Bản vẽ {d.Code}: vị trí {name} không hợp lệ"); continue; }
                db.DrawingPlacements.Add(new DrawingPlacement { DrawingId = sheet.DrawingId, PointId = pid, X = xy[0], Y = xy[1], UpdatedAt = now, UpdatedBy = actor });
                placed++;
            }
        }
        await db.SaveChangesAsync(ct);

        // 4. vai trò chuỗi số theo kết quả kỹ thuật của điểm cùng tên
        if (b.Roles is { Count: > 0 } roles)
        {
            var outs = (await (from f in db.Formulas.AsNoTracking()
                               join m in db.Measurements.AsNoTracking() on f.OutputMeasurementId equals m.MeasurementId
                               join p in db.MonitoringPoints.AsNoTracking() on m.PointId equals p.PointId
                               where p.ProjectId == projectId && f.SupersededAt == null
                               select new { p.Code, m.MeasurementId }).ToListAsync(ct))
                .GroupBy(x => x.Code).ToDictionary(g => g.Key, g => g.First().MeasurementId);
            foreach (var r in roles)
            {
                if (!SeriesRoles.Dimension.ContainsKey(r.Role)) { notes.Add($"Vai trò không hợp lệ: {r.Role}"); continue; }
                if (!outs.TryGetValue(r.Sensor, out var mid)) { notes.Add($"Vai trò {r.Role}: không thấy kết quả kỹ thuật của {r.Sensor}"); continue; }
                db.SeriesRoleSet.Add(new SeriesRole { RoleId = Guid.CreateVersion7(), ProjectId = projectId, MeasurementId = mid, Role = r.Role, Sign = 1,
                    EffectiveFrom = DateTimeOffset.UnixEpoch, RecordedAt = now, CreatedBy = actor, ChangeReason = reason });
            }
            await db.SaveChangesAsync(ct);
        }

        // 5. tài khoản xem cho khách (chỉ dự án này)
        if (b.Viewer is { } v)
        {
            var email = AccessService.NormalizeEmail(v.Email);
            var customerId = await db.Projects.AsNoTracking().Where(p => p.ProjectId == projectId).Select(p => p.CustomerId).SingleAsync(ct);
            var acc = await db.Accounts.SingleOrDefaultAsync(a => a.Email == email, ct);
            if (acc is null)
            {
                var temp = OrgEndpoints.NewTemporaryPassword();
                acc = new Account { AccountId = Guid.CreateVersion7(), Email = email, DisplayName = v.DisplayName, PasswordHash = "", Role = Roles.CustomerViewer,
                    CustomerId = customerId, PreferredLanguage = "vi", CreatedAt = now };
                acc.PasswordHash = AccessService.HashPassword(acc, temp);
                db.Accounts.Add(acc);
                audit.Audit(actor, "account.create", "account", acc.AccountId, null, new { acc.Email, acc.Role, acc.CustomerId }, "cli");
                Console.WriteLine($"Đã tạo tài khoản xem cho khách: {email} – mật khẩu tạm (CHỈ HIỆN MỘT LẦN, ghi lại ngay): {temp}");
            }
            else if (acc.Role != Roles.CustomerViewer || acc.CustomerId != customerId)
            {
                notes.Add($"Email {email} đã là tài khoản khác (không phải khách của dự án này) – không cấp quyền.");
                acc = null;
            }
            else Console.WriteLine($"Tài khoản {email} đã có – cấp thêm quyền xem dự án này (mật khẩu giữ nguyên).");
            if (acc is not null)
            {
                var grant = new ProjectGrant { GrantId = Guid.CreateVersion7(), AccountId = acc.AccountId, ProjectId = projectId, EffectiveFrom = now, RecordedAt = now,
                    GrantedBy = actor, ChangeReason = "Tài khoản xem dự án giả lập cho khách hàng" };
                db.ProjectGrants.Add(grant);
                audit.Audit(actor, "grant.set", "project_grant", grant.GrantId, projectId, new { accountId = acc.AccountId, reason }, "cli");
            }
            await db.SaveChangesAsync(ct);
        }
        if (sheets.Count > 0 || lines.Count > 0)
            Console.WriteLine($"Bộ bản vẽ: {sheets.Count} bản vẽ, {lines.Count} tuyến quan trắc, {placed} vị trí cảm biến trên bản vẽ.");
        return notes;
    }
}
