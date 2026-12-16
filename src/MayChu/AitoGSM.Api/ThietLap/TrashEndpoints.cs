using AitoGSM.Api.Access;
using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.Setup;
using AitoGSM.Infrastructure.TimeSeries;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.ThietLap;

public sealed record TrashRequest(string Kind, Guid Id);
public sealed record PurgeRequest(string Confirm);
public sealed record UpdateDataloggerRequest(string? Serial, string? StationName, int? Channels, ConnectionInput? Connection = null);
public sealed record UpdateCustomerRequest(string Code, string Name);
public sealed record UpdateProjectRequest(string Code, string Name, string Timezone);
public sealed record UpdateAccountRequest(string DisplayName);
public sealed record AddChannelRequest(string Code);

/// <summary>
/// Thêm – sửa – xóa toàn dự án (QĐ 24/11/2026): Xóa vào Thùng rác (khôi phục 30 ngày), Xóa vĩnh viễn (AITOGY, gõ đúng tên để xác nhận, tự sao lưu),
/// sửa mọi đối tượng, lịch sử thay đổi của cảm biến. Chỉ AITOGY.
/// </summary>
public static class TrashEndpoints
{
    public static IEndpointRouteBuilder MapTrashEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization().RequireCsrfHeaderOnWrites();

        g.MapPost("/trash", async (HttpContext http, TrashRequest r, TrashService svc, CancellationToken ct) =>
            await Admin(http) is { } d ? d : await Run(http, async () =>
            {
                if (!TrashKinds.All.Contains(r.Kind)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Loại đối tượng không hợp lệ.");
                var item = await svc.TrashAsync(r.Kind, r.Id, http.User.AccountId(), ct);
                return Results.Ok(new { item.TrashId, item.Label, purgeAfter = item.DeletedAt + TrashService.Retention });
            }));

        g.MapGet("/trash", async (HttpContext http, Guid? projectId, TrashService svc, CancellationToken ct) =>
            await Admin(http) is { } d ? d : Results.Ok(await svc.ListAsync(projectId, ct)));

        g.MapPost("/trash/{id:guid}/restore", async (HttpContext http, Guid id, TrashService svc, CancellationToken ct) =>
            await Admin(http) is { } d ? d : await Run(http, async () => Results.Ok(new { warnings = await svc.RestoreAsync(id, http.User.AccountId(), ct) })));

        // C1 phần 2 (R04, 16/12/2026): xóa vĩnh viễn cần HAI quản trị – lần gọi thứ nhất ghi đề nghị (202 PURGE_REQUESTED),
        // lần gọi của một quản trị KHÁC thì thực hiện. Cùng người gọi lại → 409. Mọi bước ghi nhật ký. Số liệu đo gốc vẫn không bị xóa (C1).
        g.MapPost("/trash/{id:guid}/purge", async (HttpContext http, Guid id, PurgeRequest r, AitoDbContext db, TrashService svc, AccessService access, TimeProvider clock, CancellationToken ct) =>
            await Admin(http) is { } d ? d : await Run(http, async () =>
            {
                var item = await db.TrashItems.SingleOrDefaultAsync(x => x.TrashId == id, ct);
                if (item is null) return ApiProblem.NotFound(http);
                if (!string.Equals(r.Confirm?.Trim(), item.Label, StringComparison.Ordinal))
                    return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Gõ đúng tên đối tượng để xác nhận xóa vĩnh viễn.");
                var me = http.User.AccountId().ToString();
                if (item.PurgeRequestedBy is null)
                {
                    item.PurgeRequestedBy = me; item.PurgeRequestedAt = clock.GetUtcNow();
                    access.Audit(me, "trash.purge_request", "trash", item.TrashId, item.ProjectId, new { item.Kind, item.Label }, http.TraceIdentifier);
                    await db.SaveChangesAsync(ct);
                    return Results.Json(new { status = "PURGE_REQUESTED", requestedBy = me, message = "Đã ghi đề nghị xóa vĩnh viễn – cần một quản trị khác duyệt." }, statusCode: 202);
                }
                if (item.PurgeRequestedBy == me)
                    return ApiProblem.Of(http, 409, "SECOND_APPROVER_REQUIRED", "Người đề nghị không tự duyệt được – cần một quản trị khác xác nhận xóa vĩnh viễn.");
                access.Audit(me, "trash.purge_approve", "trash", item.TrashId, item.ProjectId, new { item.Kind, item.Label, requestedBy = item.PurgeRequestedBy }, http.TraceIdentifier);
                await db.SaveChangesAsync(ct);
                return Results.Ok(new { backupFile = await svc.PurgeAsync(id, $"{item.PurgeRequestedBy}+{me}", ct) });
            }));

        // ---------- sửa
        g.MapPut("/projects/{projectId:guid}/setup/dataloggers/{dataloggerId:guid}", async (HttpContext http, Guid projectId, Guid dataloggerId, UpdateDataloggerRequest r,
            SensorSetupService svc, CancellationToken ct) =>
            await Admin(http) is { } d ? d : await Run(http, async () =>
            {
                await svc.UpdateDataloggerAsync(projectId, dataloggerId, r.Serial, r.StationName, r.Channels, http.User.AccountId().ToString(), ct, r.Connection);
                return Results.NoContent();
            }));

        g.MapDelete("/projects/{projectId:guid}/setup/channels/{channelId:guid}", async (HttpContext http, Guid projectId, Guid channelId, SensorSetupService svc,
            CancellationToken ct) => await Admin(http) is { } d ? d : await Run(http, async () =>
            {
                var (code, _) = await svc.DeleteChannelAsync(projectId, channelId, http.User.AccountId().ToString(), ct);
                return Results.Ok(new { code });
            }));
        g.MapPost("/projects/{projectId:guid}/setup/dataloggers/{dataloggerId:guid}/channels", async (HttpContext http, Guid projectId, Guid dataloggerId, AddChannelRequest r,
            SensorSetupService svc, CancellationToken ct) => await Admin(http) is { } d ? d : await Run(http, async () =>
                Results.Ok(new { channelId = await svc.AddChannelAsync(projectId, dataloggerId, r.Code, http.User.AccountId().ToString(), ct) })));

        g.MapGet("/projects/{projectId:guid}/setup/sensors/{pointId:guid}/history", async (HttpContext http, Guid projectId, Guid pointId, SensorSetupService svc,
            AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var rows = await svc.HistoryAsync(projectId, pointId, ct);
            var ids = rows.Select(x => Guid.TryParse(x.Actor, out var a) ? a : Guid.Empty).Distinct().ToList();
            var names = await db.Accounts.AsNoTracking().IgnoreQueryFilters().Where(a => ids.Contains(a.AccountId)).ToDictionaryAsync(a => a.AccountId.ToString(), a => a.DisplayName, ct);
            return Results.Ok(rows.Select(x => new { at = x.At, actor = names.GetValueOrDefault(x.Actor, x.Actor), action = x.Action, detail = x.Detail }));
        });

        g.MapPut("/customers/{id:guid}", async (HttpContext http, Guid id, UpdateCustomerRequest r, AitoDbContext db, AccessService audit, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var c = await db.Customers.SingleOrDefaultAsync(x => x.CustomerId == id, ct);
            if (c is null) return ApiProblem.NotFound(http);
            var code = r.Code?.Trim() ?? ""; var name = r.Name?.Trim() ?? "";
            var errors = new List<string>();
            if (code.Length is 0 or > 64) errors.Add("Mã khách hàng 1–64 ký tự");
            if (name.Length is 0 or > 256) errors.Add("Tên khách hàng 1–256 ký tự");
            if (await db.Customers.AnyAsync(x => x.Code == code && x.CustomerId != id, ct)) errors.Add($"Đã có khách hàng mã {code}");
            if (errors.Count > 0) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chưa lưu được.", errors);
            audit.Audit(http.User.AccountId().ToString(), "customer.update", "customer", id, null, new { old = new { c.Code, c.Name }, code, name }, http.TraceIdentifier);
            c.Code = code; c.Name = name;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        g.MapPut("/projects/{id:guid}", async (HttpContext http, Guid id, UpdateProjectRequest r, AitoDbContext db, AccessService audit, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var p = await db.Projects.SingleOrDefaultAsync(x => x.ProjectId == id, ct);
            if (p is null) return ApiProblem.NotFound(http);
            var code = r.Code?.Trim() ?? ""; var name = r.Name?.Trim() ?? ""; var tz = r.Timezone?.Trim() ?? "";
            var errors = new List<string>();
            if (code.Length is 0 or > 64) errors.Add("Mã dự án 1–64 ký tự");
            if (name.Length is 0 or > 256) errors.Add("Tên dự án 1–256 ký tự");
            if (!tz.Contains('/') || !TimeZoneInfo.TryFindSystemTimeZoneById(tz, out _)) errors.Add("Múi giờ phải là mã IANA hợp lệ, ví dụ Asia/Ho_Chi_Minh");
            if (await db.Projects.AnyAsync(x => x.CustomerId == p.CustomerId && x.Code == code && x.ProjectId != id, ct)) errors.Add($"Khách hàng đã có dự án mã {code}");
            if (errors.Count > 0) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chưa lưu được.", errors);
            audit.Audit(http.User.AccountId().ToString(), "project.update", "project", id, id, new { old = new { p.Code, p.Name, p.Timezone }, code, name, tz }, http.TraceIdentifier);
            p.Code = code; p.Name = name; p.Timezone = tz;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        g.MapPut("/accounts/{id:guid}", async (HttpContext http, Guid id, UpdateAccountRequest r, AitoDbContext db, AccessService audit, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var a = await db.Accounts.SingleOrDefaultAsync(x => x.AccountId == id, ct);
            if (a is null) return ApiProblem.NotFound(http);
            var name = r.DisplayName?.Trim() ?? "";
            if (name.Length is 0 or > 128) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Tên hiển thị 1–128 ký tự.");
            audit.Audit(http.User.AccountId().ToString(), "account.update", "account", id, null, new { old = a.DisplayName, name }, http.TraceIdentifier);
            a.DisplayName = name;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
        return app;
    }

    private static async Task<IResult> Run(HttpContext http, Func<Task<IResult>> f)
    {
        try { return await f(); }
        catch (SetupValidationException ex) { return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chưa thực hiện được.", ex.Errors); }
        catch (ClickHouseException) { return ApiProblem.Of(http, 503, "TIMESERIES_UNAVAILABLE", "Kho chuỗi thời gian chưa sẵn sàng – thử lại sau."); }
    }

    private static async Task<IResult?> Admin(HttpContext http)
    {
        var scope = await http.ScopeAsync();
        if (scope is null) return Results.Unauthorized();
        return scope.IsAitogy ? null : ApiProblem.Forbidden(http);
    }
}
