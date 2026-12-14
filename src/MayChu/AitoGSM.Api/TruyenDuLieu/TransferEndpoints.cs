using AitoMonitoring.Api.Access;
using AitoMonitoring.Infrastructure.Access;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.Infrastructure.Setup;
using AitoMonitoring.Infrastructure.Transfer;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Api.TruyenDuLieu;

public sealed record TransferItemRequest(Guid MeasurementId, string StationCode, string ParameterCode, string Unit);
public sealed record TransferRequest(string Name, string Agency, string Protocol, string Format, string ProvinceCode, string FacilityCode,
    string? Host, int? Port, string? RemotePath, string? Url, string? AuthMode, string? Username, string? Secret, string? EmailTo,
    string? Separator, int IntervalMinutes, bool Enabled, IReadOnlyList<TransferItemRequest> Items);
public sealed record ResendRequest(DateTimeOffset From, DateTimeOffset To);

/// <summary>
/// Menu "Truyền dữ liệu" (chỉ AITOGY): cấu hình nơi nhận (Cục Quản lý TNN / Sở TN&amp;MT…), chọn cảm biến + ký hiệu trạm/thông số theo
/// TT 17/2021 Phụ lục III, kiểm tra kết nối (không gửi số liệu), xem trước tệp, gửi lại khoảng, nhật ký. Mật khẩu/khóa API không bao giờ trả về.
/// </summary>
public static class TransferEndpoints
{
    public static IEndpointRouteBuilder MapTransferEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization().RequireCsrfHeaderOnWrites();

        g.MapGet("/transfer/library", async (HttpContext http) => await Admin(http) is { } d ? d : Results.Ok(new
        {
            provinces = TransferFormats.Provinces.Select(p => new { name = p.Name, code = p.Code }),
            stations = TransferFormats.Stations.Select(s => new { station = s.Station, parameter = s.Parameter, label = s.Label }),
            formats = TransferFormats.All, protocols = TransferFormats.Protocols,
        }));

        g.MapGet("/projects/{projectId:guid}/transfers", async (HttpContext http, Guid projectId, AitoDbContext db, TransferService svc, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var now = clock.GetUtcNow();
            var list = await db.TransferDestinations.AsNoTracking().Where(x => x.ProjectId == projectId).OrderBy(x => x.Name).ToListAsync(ct);
            var ids = list.Select(x => x.DestinationId).ToList();
            var items = await (from i in db.TransferItems.AsNoTracking()
                               join m in db.Measurements.AsNoTracking() on i.MeasurementId equals m.MeasurementId
                               join p in db.MonitoringPoints.AsNoTracking() on m.PointId equals p.PointId into pj
                               from p in pj.DefaultIfEmpty()
                               where ids.Contains(i.DestinationId)
                               orderby i.SortOrder
                               select new { i.DestinationId, i.MeasurementId, i.StationCode, i.ParameterCode, i.Unit, Sensor = p == null ? m.Code : p.Code }).ToListAsync(ct);
            return Results.Ok(list.Select(x =>
            {
                var since = x.LastSuccessAt ?? x.CreatedAt;
                return new
                {
                    x.DestinationId, x.Name, x.Agency, x.Protocol, x.Format, x.ProvinceCode, x.FacilityCode, x.Host, x.Port, x.RemotePath, x.Url, x.AuthMode,
                    x.Username, hasSecret = x.SecretEnc is { Length: > 0 }, secret = Reveal(svc, x), x.EmailTo, x.Separator, x.IntervalMinutes, x.Enabled, x.SentUntil, x.LastRunAt,
                    x.LastSuccessAt, x.LastError,
                    // Phụ lục III I.2.d: gián đoạn > 12 giờ → phải thông báo cơ quan bằng văn bản/email
                    gap12h = x.Enabled && now - since > TransferService.GapNotice,
                    items = items.Where(i => i.DestinationId == x.DestinationId).Select(i => new { i.MeasurementId, i.Sensor, i.StationCode, i.ParameterCode, i.Unit }),
                };
            }));
        });

        // Cảm biến có thể gửi (giá trị kỹ thuật; số đọc thô đầu vào của công thức ẩn) – cùng cách hiển thị theo cảm biến
        g.MapGet("/projects/{projectId:guid}/transfer-candidates", async (HttpContext http, Guid projectId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var roles = await SensorRoleMap.LoadAsync(db, projectId, ct);
            var rows = await (from m in db.Measurements.AsNoTracking()
                              join q in db.QuantityDefinitions.AsNoTracking() on m.QuantityId equals q.QuantityId
                              join p in db.MonitoringPoints.AsNoTracking() on m.PointId equals p.PointId into pj
                              from p in pj.DefaultIfEmpty()
                              where m.ProjectId == projectId
                              select new { m.MeasurementId, m.Code, Point = p == null ? null : p.Code, PointName = p == null ? null : p.Name, q.Dimension, Unit = q.CanonicalUnit })
                .ToListAsync(ct);
            return Results.Ok(rows.Where(r => roles.Visible(r.MeasurementId)).OrderBy(r => r.Point ?? r.Code, StringComparer.Ordinal)
                .Select(r => new { r.MeasurementId, sensor = r.Point ?? r.Code, r.PointName, r.Dimension, r.Unit }));
        });

        g.MapPost("/projects/{projectId:guid}/transfers", async (HttpContext http, Guid projectId, TransferRequest r, AitoDbContext db, TransferService svc,
            AccessService access, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            if (!await db.Projects.AnyAsync(p => p.ProjectId == projectId, ct)) return ApiProblem.NotFound(http);
            var errors = await ValidateAsync(db, projectId, r, ct);
            if (errors.Count > 0) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chưa lưu được nơi nhận.", errors);
            var now = clock.GetUtcNow();
            var x = new TransferDestination
            {
                DestinationId = Guid.CreateVersion7(), ProjectId = projectId, Name = r.Name.Trim(), Agency = r.Agency.Trim(), Protocol = r.Protocol, Format = r.Format,
                ProvinceCode = r.ProvinceCode.Trim(), FacilityCode = r.FacilityCode.Trim(), CreatedAt = now, CreatedBy = http.User.AccountId().ToString(),
                SentUntil = now, // gửi số liệu về từ lúc tạo; số liệu cũ: "Gửi lại khoảng"
            };
            Apply(x, r);
            try { if (!string.IsNullOrEmpty(r.Secret)) x.SecretEnc = svc.Protect(x.DestinationId, r.Secret); }
            catch (TransferException ex) { return ApiProblem.Of(http, 422, "VALIDATION_ERROR", ex.Message); }
            db.TransferDestinations.Add(x);
            AddItems(db, x.DestinationId, r.Items);
            access.Audit(http.User.AccountId().ToString(), "transfer.create", "transfer_destination", x.DestinationId, projectId,
                new { x.Name, x.Agency, x.Protocol, x.Format, x.ProvinceCode, x.FacilityCode, x.Host, x.Url, x.EmailTo, items = r.Items.Count }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { x.DestinationId });
        });

        g.MapPut("/projects/{projectId:guid}/transfers/{id:guid}", async (HttpContext http, Guid projectId, Guid id, TransferRequest r, AitoDbContext db,
            TransferService svc, AccessService access, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var x = await db.TransferDestinations.SingleOrDefaultAsync(z => z.DestinationId == id && z.ProjectId == projectId, ct);
            if (x is null) return ApiProblem.NotFound(http);
            var errors = await ValidateAsync(db, projectId, r, ct);
            if (errors.Count > 0) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chưa lưu được nơi nhận.", errors);
            var before = new { x.Name, x.Protocol, x.Format, x.ProvinceCode, x.FacilityCode, x.Host, x.Url, x.EmailTo, x.IntervalMinutes, x.Enabled };
            x.Name = r.Name.Trim(); x.Agency = r.Agency.Trim(); x.Protocol = r.Protocol; x.Format = r.Format;
            x.ProvinceCode = r.ProvinceCode.Trim(); x.FacilityCode = r.FacilityCode.Trim();
            Apply(x, r);
            try { if (r.Secret is not null) x.SecretEnc = r.Secret.Length == 0 ? null : svc.Protect(x.DestinationId, r.Secret); } // null = giữ nguyên
            catch (TransferException ex) { return ApiProblem.Of(http, 422, "VALIDATION_ERROR", ex.Message); }
            db.TransferItems.RemoveRange(await db.TransferItems.Where(i => i.DestinationId == id).ToListAsync(ct));
            AddItems(db, id, r.Items);
            access.Audit(http.User.AccountId().ToString(), "transfer.update", "transfer_destination", id, projectId,
                new { before, after = new { x.Name, x.Protocol, x.Format, x.ProvinceCode, x.FacilityCode, x.Host, x.Url, x.EmailTo, x.IntervalMinutes, x.Enabled },
                      secretChanged = r.Secret is not null, items = r.Items.Count }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        g.MapDelete("/projects/{projectId:guid}/transfers/{id:guid}", async (HttpContext http, Guid projectId, Guid id, AitoDbContext db, AccessService access,
            TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var x = await db.TransferDestinations.SingleOrDefaultAsync(z => z.DestinationId == id && z.ProjectId == projectId, ct);
            if (x is null) return ApiProblem.NotFound(http);
            x.DeletedAt = clock.GetUtcNow(); x.Enabled = false;
            access.Audit(http.User.AccountId().ToString(), "transfer.delete", "transfer_destination", id, projectId, new { x.Name }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // Hoàn tác xóa (bật lại phải chủ động bật)
        g.MapPost("/projects/{projectId:guid}/transfers/{id:guid}/restore", async (HttpContext http, Guid projectId, Guid id, AitoDbContext db, AccessService access,
            CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var x = await db.TransferDestinations.IgnoreQueryFilters().SingleOrDefaultAsync(z => z.DestinationId == id && z.ProjectId == projectId && z.DeletedAt != null, ct);
            if (x is null) return ApiProblem.NotFound(http);
            x.DeletedAt = null;
            access.Audit(http.User.AccountId().ToString(), "transfer.restore", "transfer_destination", id, projectId, new { x.Name }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        g.MapPost("/projects/{projectId:guid}/transfers/{id:guid}/test", async (HttpContext http, Guid projectId, Guid id, AitoDbContext db, TransferService svc,
            ITransferTransport transport, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var x = await db.TransferDestinations.AsNoTracking().SingleOrDefaultAsync(z => z.DestinationId == id && z.ProjectId == projectId, ct);
            if (x is null) return ApiProblem.NotFound(http);
            try { return Results.Ok(new { ok = true, message = await transport.TestAsync(x, svc.Reveal(x), ct) }); }
            catch (TransferException ex) { return Results.Ok(new { ok = false, message = ex.Message }); }
        });

        g.MapGet("/projects/{projectId:guid}/transfers/{id:guid}/preview", async (HttpContext http, Guid projectId, Guid id, int? hours, AitoDbContext db,
            TransferService svc, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var x = await db.TransferDestinations.AsNoTracking().SingleOrDefaultAsync(z => z.DestinationId == id && z.ProjectId == projectId, ct);
            if (x is null) return ApiProblem.NotFound(http);
            try
            {
                var (files, records) = await svc.PreviewAsync(x, hours ?? 1, ct);
                return Results.Ok(new { records, files = files.Take(10).Select(f => new { f.FileName, f.ContentType, text = System.Text.Encoding.UTF8.GetString(f.Content) }) });
            }
            catch (Infrastructure.TimeSeries.ClickHouseException) { return ApiProblem.Of(http, 503, "TIMESERIES_UNAVAILABLE", "Kho số liệu tạm không đọc được."); }
        });

        // Gửi lại một khoảng (cơ quan yêu cầu) – không đổi mốc tự động; cảnh báo có thể trùng ở giao diện
        g.MapPost("/projects/{projectId:guid}/transfers/{id:guid}/resend", async (HttpContext http, Guid projectId, Guid id, ResendRequest r, AitoDbContext db,
            TransferService svc, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var x = await db.TransferDestinations.SingleOrDefaultAsync(z => z.DestinationId == id && z.ProjectId == projectId, ct);
            if (x is null) return ApiProblem.NotFound(http);
            if (r.From >= r.To || r.To - r.From > TimeSpan.FromDays(7) || r.To > clock.GetUtcNow())
                return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Khoảng gửi lại không hợp lệ (tối đa 7 ngày, không quá hiện tại).");
            var res = await svc.RunWindowAsync(x, r.From, r.To, "RESEND", http.User.AccountId().ToString(), ct);
            return Results.Ok(res);
        });

        g.MapGet("/projects/{projectId:guid}/transfers/{id:guid}/logs", async (HttpContext http, Guid projectId, Guid id, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            return Results.Ok(await db.TransferLogs.AsNoTracking().Where(l => l.DestinationId == id && l.ProjectId == projectId).OrderByDescending(l => l.StartedAt).Take(200)
                .Select(l => new { l.StartedAt, l.Kind, l.Status, l.Records, l.PeriodFrom, l.PeriodTo, l.Files, l.Error }).ToListAsync(ct));
        });
        return app;
    }

    /// <summary>Mật khẩu nơi nhận – luôn hiện cho AITOGY (QĐ 26/11/2026); không giải mã được (đổi khóa) thì null.</summary>
    private static string? Reveal(TransferService svc, TransferDestination x)
    {
        try { return svc.Reveal(x); } catch (System.Security.Cryptography.CryptographicException) { return null; }
    }

    internal static void Apply(TransferDestination x, TransferRequest r)
    {
        x.Host = Clean(r.Host); x.Port = r.Port; x.RemotePath = Clean(r.RemotePath); x.Url = Clean(r.Url); x.AuthMode = r.AuthMode is "BEARER" or "BASIC" ? r.AuthMode : "NONE";
        x.Username = Clean(r.Username); x.EmailTo = Clean(r.EmailTo); x.Separator = r.Separator == "COMMA" ? "COMMA" : "TAB";
        x.IntervalMinutes = r.IntervalMinutes; x.Enabled = r.Enabled;
    }

    internal static void AddItems(AitoDbContext db, Guid destinationId, IReadOnlyList<TransferItemRequest> items)
    {
        var n = 0;
        foreach (var i in items)
            db.TransferItems.Add(new TransferItem
            {
                ItemId = Guid.CreateVersion7(), DestinationId = destinationId, MeasurementId = i.MeasurementId, StationCode = i.StationCode.Trim(),
                ParameterCode = i.ParameterCode.Trim(), Unit = i.Unit.Trim(), SortOrder = n++,
            });
    }

    internal static async Task<List<string>> ValidateAsync(AitoDbContext db, Guid projectId, TransferRequest r, CancellationToken ct)
    {
        var e = new List<string>();
        if (r.Name?.Trim().Length is not (> 0 and <= 80)) e.Add("Tên nơi nhận 1–80 ký tự.");
        if (r.Agency?.Trim().Length is not (> 0 and <= 160)) e.Add("Nhập cơ quan tiếp nhận (vd. Cục Quản lý tài nguyên nước, Sở TN&MT …).");
        if (!TransferFormats.Protocols.Contains(r.Protocol)) e.Add("Chọn cách truyền: FTP, FTPS, SFTP, HTTPS hoặc Email.");
        if (!TransferFormats.All.Contains(r.Format)) e.Add("Chọn định dạng dữ liệu.");
        if (!TransferFormats.IsCode(r.ProvinceCode?.Trim(), 8)) e.Add("Ký hiệu tỉnh (MaTinh) viết liền không dấu, vd. LCa, HN, HCM.");
        if (!TransferFormats.IsCode(r.FacilityCode?.Trim(), 16)) e.Add("Ký hiệu công trình (KyHieuCongTrinh) viết liền không dấu, tối đa 16 ký tự.");
        switch (r.Protocol)
        {
            case "FTP" or "FTPS" or "SFTP":
                if (string.IsNullOrWhiteSpace(r.Host)) e.Add("Nhập địa chỉ máy chủ FTP/SFTP do cơ quan cấp.");
                if (r.Port is < 1 or > 65535) e.Add("Cổng 1–65535.");
                if (string.IsNullOrWhiteSpace(r.Username)) e.Add("Nhập tên đăng nhập do cơ quan cấp.");
                break;
            case "HTTPS":
                if (!Uri.TryCreate(r.Url, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps) e.Add("Địa chỉ dịch vụ phải là https://…");
                break;
            case "EMAIL":
                if (string.IsNullOrWhiteSpace(r.EmailTo) || !r.EmailTo.Contains('@')) e.Add("Nhập email nhận (nhiều địa chỉ cách nhau bằng dấu phẩy).");
                break;
        }
        if (r.IntervalMinutes is < 1 or > 1440) e.Add("Chu kỳ gửi 1–1440 phút (Phụ lục III: chậm nhất 5 phút sau khi có kết quả).");
        if (r.Items is null || r.Items.Count == 0) e.Add("Chọn ít nhất một cảm biến để gửi.");
        else
        {
            if (r.Items.GroupBy(i => i.MeasurementId).Any(g => g.Count() > 1)) e.Add("Một cảm biến chỉ chọn một lần.");
            var ids = r.Items.Select(i => i.MeasurementId).ToList();
            var ok = await db.Measurements.AsNoTracking().Where(m => ids.Contains(m.MeasurementId) && m.ProjectId == projectId).CountAsync(ct);
            if (ok != ids.Distinct().Count()) e.Add("Có cảm biến không thuộc dự án.");
            foreach (var i in r.Items)
            {
                if (!TransferFormats.IsCode(i.StationCode?.Trim(), 16)) { e.Add($"Ký hiệu trạm \"{i.StationCode}\" viết liền không dấu, tối đa 16 ký tự."); break; }
                if (!TransferFormats.IsCode(i.ParameterCode?.Trim(), 32)) { e.Add($"Ký hiệu thông số \"{i.ParameterCode}\" viết liền không dấu (vd. MUCNUOC, LUULUONG)."); break; }
                if (i.Unit?.Trim().Length is not (> 0 and <= 16)) { e.Add("Đơn vị tính 1–16 ký tự (vd. m, m3/s)."); break; }
            }
        }
        return e;
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static async Task<IResult?> Admin(HttpContext http)
    {
        var scope = await http.ScopeAsync();
        if (scope is null) return Results.Unauthorized();
        return scope.IsAitogy ? null : ApiProblem.Forbidden(http);
    }
}
