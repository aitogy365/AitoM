using AitoMonitoring.Api.Access;
using AitoMonitoring.Domain.Engineering;
using AitoMonitoring.Domain.Setup;
using AitoMonitoring.Infrastructure.Access;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.Infrastructure.Setup;
using AitoMonitoring.Infrastructure.TimeSeries;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Api.ThietLap;

public sealed record AddDataloggerRequest(string ProfileCode, string Serial, string StationName, int? Channels, ConnectionInput? Connection = null);

/// <summary>
/// Cài đặt › Thiết lập (QĐ 24/11/2026): Datalogger → kênh → Lắp cảm biến (một lần Lưu là hoàn tất). Chỉ AITOGY.
/// Thư viện (loại cảm biến, loại datalogger, công thức) lập sẵn bằng lập trình – người dùng chỉ chọn.
/// </summary>
public static class SetupEndpoints
{
    public static IEndpointRouteBuilder MapSetupEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization().RequireCsrfHeaderOnWrites();

        g.MapGet("/setup/library", async (HttpContext http) =>
        {
            if (await Admin(http, null, null) is { } d) return d;
            return Results.Ok(new
            {
                sensorTypes = SetupLibrary.SensorTypes.Select(t => new
                {
                    t.Code, t.NameVi, t.Group,
                    signals = t.Signals.Select(s => new { s.Code, s.LabelVi, s.Kind, s.WithTemperature }),
                    quantities = t.Quantities.Select(q => new { q.Code, q.LabelVi, q.Units, q.Ranges }),
                    methods = t.Methods.Select(m => Method(m)),
                }),
                dataloggerTypes = SetupLibrary.DataloggerTypes,
            });
        });

        g.MapGet("/projects/{projectId:guid}/setup", async (HttpContext http, Guid projectId, AitoDbContext db, SensorSetupService svc, CancellationToken ct) =>
            await Admin(http, db, projectId) is { } d ? d : Results.Ok(await svc.ProjectAsync(projectId, ct)));

        // Thiết bị máy thu thập tự dò thấy mà dự án chưa khai (QĐ 24/11 điểm 4) – website hiện "Phát hiện … – Thêm?".
        g.MapGet("/projects/{projectId:guid}/setup/discoveries", async (HttpContext http, Guid projectId, AitoDbContext db, DiscoveryService svc, CancellationToken ct) =>
            await Admin(http, db, projectId) is { } d ? d : Results.Ok(await svc.ListAsync(projectId, ct)));

        g.MapPost("/projects/{projectId:guid}/setup/dataloggers", async (HttpContext http, Guid projectId, AddDataloggerRequest r, AitoDbContext db,
            SensorSetupService svc, AccessService access, CancellationToken ct) =>
        {
            if (await Admin(http, db, projectId) is { } d) return d;
            return await Run(http, async () =>
            {
                var (logger, station, n) = await svc.AddDataloggerAsync(projectId, r.ProfileCode, r.Serial, r.StationName, r.Channels, Actor(http), ct, r.Connection);
                // Datalogger cần máy thu thập (collector) của dự án để nối kênh – chưa có thì cấp mã kết nối (trả về MỘT lần).
                string? token = null;
                if (!await db.SourceIdentities.AnyAsync(s => s.ProjectId == projectId && s.Status == "active", ct))
                    token = (await access.IssueCredentialAsync((await http.ScopeAsync())!, projectId, $"Máy thu thập {station.Code}", http.TraceIdentifier, ct)).Token;
                http.Response.Headers.CacheControl = "no-store";
                return Results.Ok(new { logger.DataloggerId, station = station.Name, channels = n, collectorToken = token });
            });
        });

        g.MapPost("/projects/{projectId:guid}/setup/dataloggers/{dataloggerId:guid}/sensors", async (HttpContext http, Guid projectId, Guid dataloggerId,
            InstallSensorRequest r, AitoDbContext db, SensorSetupService svc, CancellationToken ct) =>
            await Admin(http, db, projectId) is { } d ? d
            : await Run(http, async () => Results.Ok(new { pointId = await svc.InstallAsync(projectId, dataloggerId, r, Actor(http), ct) })));

        g.MapPost("/projects/{projectId:guid}/setup/preview", async (HttpContext http, Guid projectId, InstallSensorRequest r, AitoDbContext db, SensorSetupService svc,
            CancellationToken ct) =>
            await Admin(http, db, projectId) is { } d ? d : await Run(http, async () => Results.Ok(await svc.PreviewAsync(projectId, r, ct))));

        g.MapGet("/projects/{projectId:guid}/setup/channels/{channelId:guid}/latest", async (HttpContext http, Guid projectId, Guid channelId, AitoDbContext db,
            SensorSetupService svc, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http, db, projectId) is { } d) return d;
            var x = await svc.LatestOnChannelAsync(projectId, channelId, clock.GetUtcNow(), ct);
            double? hz = x.TryGetValue("frequency", out var f) ? f.Value : null;
            return Results.Ok(new
            {
                readings = x.Select(kv => new { dimension = kv.Key, value = kv.Value.Value, at = kv.Value.At }),
                digit = hz is { } h ? EngineeringMethods.Digit(h) : (double?)null,
                temperature = x.TryGetValue("temperature", out var t) ? t.Value : null,
            });
        });

        g.MapPut("/projects/{projectId:guid}/setup/sensors/{pointId:guid}", async (HttpContext http, Guid projectId, Guid pointId, UpdateSensorRequest r, AitoDbContext db,
            SensorSetupService svc, CancellationToken ct) =>
        {
            if (await Admin(http, db, projectId) is { } d) return d;
            return await Run(http, async () =>
            {
                var recalc = await svc.UpdateAsync(projectId, pointId, r, Actor(http), ct);
                if (recalc.Count > 0)
                    try { await svc.RecalculateAsync(recalc, Actor(http), ct); }
                    catch (ClickHouseException) { return Results.Ok(new { saved = true, recalculated = false }); }
                return Results.Ok(new { saved = true, recalculated = recalc.Count > 0 });
            });
        });

        g.MapPost("/projects/{projectId:guid}/setup/sensors/{pointId:guid}/replace", async (HttpContext http, Guid projectId, Guid pointId, ReplaceSensorRequest r,
            AitoDbContext db, SensorSetupService svc, CancellationToken ct) =>
            await Admin(http, db, projectId) is { } d ? d
            : await Run(http, async () => { await svc.ReplaceAsync(projectId, pointId, r, Actor(http), ct); return Results.NoContent(); }));

        g.MapPost("/projects/{projectId:guid}/setup/sensors/{pointId:guid}/move", async (HttpContext http, Guid projectId, Guid pointId, MoveSensorRequest r,
            AitoDbContext db, SensorSetupService svc, CancellationToken ct) =>
            await Admin(http, db, projectId) is { } d ? d
            : await Run(http, async () => { await svc.MoveAsync(projectId, pointId, r, Actor(http), ct); return Results.NoContent(); }));

        // Gỡ = tháo cảm biến khỏi kênh (giữ lịch sử); Xóa = vào Thùng rác (POST /trash hoặc DELETE bên dưới)
        g.MapPost("/projects/{projectId:guid}/setup/sensors/{pointId:guid}/remove", async (HttpContext http, Guid projectId, Guid pointId, AitoDbContext db,
            SensorSetupService svc, CancellationToken ct) =>
            await Admin(http, db, projectId) is { } d ? d
            : await Run(http, async () => { await svc.RemoveAsync(projectId, pointId, Actor(http), ct); return Results.NoContent(); }));

        return app;
    }

    /// <summary>Tên dễ hiểu của công thức + các ô hệ số theo tờ Calibration (đơn vị ghi "đơn vị đầu ra" để giao diện thay bằng đơn vị đã chọn).</summary>
    private static object Method(string code)
    {
        var m = EngineeringMethods.Find(code)!;
        var name = EngineeringMethods.Resolve(code) switch
        {
            EngineeringMethods.VwLinear => "Tuyến tính (G, K)",
            EngineeringMethods.VwPoly2 => "Đa thức (A, B, C, K)",
            EngineeringMethods.VwLinearKb => "Tuyến tính K·b (Geositer)",
            EngineeringMethods.VwLinearKbReversed => "Tuyến tính K·b chiều ngược (Geositer)",
            EngineeringMethods.Geokon4420 => "Geokon 4420 (G, M, B)",
            EngineeringMethods.ConcreteStrain => "Biến dạng bê tông (B, CF1, CF2)",
            EngineeringMethods.Analog420 => "Tuyến tính 4–20 mA theo dải đo",
            EngineeringMethods.AnalogVoltage => "Tuyến tính điện áp theo dải đo",
            _ => code,
        };
        return new
        {
            code, name, formula = m.Description, m.RequiresZero, temperatureCoefficient = m.TemperatureCoefficient,
            fields = SetupLibrary.CalibrationFields(code, "{u}").Select(f => new { f.Name, f.Required, f.Unit }),
        };
    }

    private static async Task<IResult> Run(HttpContext http, Func<Task<IResult>> f)
    {
        try { return await f(); }
        catch (SetupValidationException ex) { return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chưa lưu được – kiểm tra các ô được đánh dấu.", ex.Errors); }
        catch (ClickHouseException) { return ApiProblem.Of(http, 503, "TIMESERIES_UNAVAILABLE", "Kho chuỗi thời gian chưa sẵn sàng – thử lại sau."); }
    }

    private static async Task<IResult?> Admin(HttpContext http, AitoDbContext? db, Guid? projectId)
    {
        var scope = await http.ScopeAsync();
        if (scope is null) return Results.Unauthorized();
        if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
        if (db is not null && projectId is { } p && !await db.Projects.AnyAsync(x => x.ProjectId == p)) return ApiProblem.NotFound(http);
        return null;
    }

    private static string Actor(HttpContext http) => http.User.AccountId().ToString();
}
