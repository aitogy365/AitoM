using AitoGSM.Api.Access;
using AitoGSM.Domain.Engineering;
using AitoGSM.Domain.Setup;
using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.Engineering;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.Setup;
using AitoGSM.Infrastructure.TimeSeries;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.ThietLap;

public sealed record AddDataloggerRequest(string ProfileCode, string Serial, string StationName, int? Channels, ConnectionInput? Connection = null);

/// <summary>
/// Cài đặt › Thiết lập (QĐ 24/11/2026): Datalogger → kênh → Lắp cảm biến (một lần Lưu là hoàn tất). Chỉ AITOGY.
/// Thư viện (loại cảm biến, loại datalogger, công thức) lập sẵn bằng lập trình – người dùng chỉ chọn.
/// </summary>
/// <summary>Yêu cầu Check theo phiếu hiệu chuẩn.</summary>
public sealed record SheetCheckIn(string Method, Dictionary<string, double>? Coefficients, string ReadingUnit, List<SheetRow> Rows, double? FactoryZero, string? Unit, string? Basis);

public static class SetupEndpoints
{
    public static IEndpointRouteBuilder MapSetupEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization().RequireCsrfHeaderOnWrites();

        // ---- Check theo phiếu hiệu chuẩn (29/11/2026): tính lại bảng trên phiếu bằng lõi tính thật – trả từng dòng, kết luận, chẩn đoán
        g.MapPost("/setup/calibration-check", async (HttpContext http, SheetCheckIn r) =>
        {
            if ((await http.ScopeAsync())?.IsAitogy != true) return ApiProblem.Forbidden(http);
            if (r.Rows is not { Count: <= 50 }) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Bảng tối đa 50 dòng.");
            return Results.Ok(CalibrationCheck.Run(r.Method, r.Coefficients ?? [], r.ReadingUnit, r.Rows, r.FactoryZero, r.Unit ?? "",
                r.Basis == SheetBases.Applied ? SheetBases.Applied : SheetBases.Calculated));
        });
        g.MapGet("/projects/{projectId:guid}/calibration-checks", async (HttpContext http, Guid projectId, AitoDbContext db, CancellationToken ct) =>
        {
            if ((await http.ScopeAsync())?.IsAitogy != true) return ApiProblem.Forbidden(http);
            var rows = await db.CalibrationChecks.AsNoTracking().Where(x => x.ProjectId == projectId).OrderByDescending(x => x.At).ToListAsync(ct);
            return Results.Ok(rows.GroupBy(x => (x.PointId, x.SignalCode)).Select(g => g.First()).Select(x => new
            {
                x.PointId, x.SignalCode, x.Method, x.Verdict, x.MaxDiffPctFs, x.Diagnosis, x.SkipReason, x.ReadingUnit, x.Basis, x.FactoryZero, x.At,
                coefficients = x.Coefficients.RootElement, rows = x.Rows.RootElement,
            }));
        });

        g.MapGet("/setup/library", async (HttpContext http) =>
        {
            if (await Admin(http, null, null) is { } d) return d;
            return Results.Ok(new
            {
                sensorTypes = SetupLibrary.SensorTypes.Select(t => new
                {
                    t.Code, t.NameVi, t.Group, t.Extras,
                    signals = t.Signals.Select(s => new { s.Code, s.LabelVi, s.Kind, s.WithTemperature, s.Role }),
                    quantities = t.Quantities.Select(q => new { q.Code, q.LabelVi, q.Units, q.Ranges, q.OnlyMethods, q.NativeMethods,
                        extraFields = q.HeadFields ? SetupLibrary.HeadFieldList.Select(f => new { f.Name, f.Required, f.Unit }) : null }),
                    methods = t.Methods.Select(m => Method(m)),
                    // thuật ngữ đại lượng gợi ý theo loại + tự gán (tn.xlsx 29/11/2026)
                    suggestTerms = QuantityTerms.Suggest(t.Code), defaultTerm = QuantityTerms.DefaultFor(t.Code),
                }),
                quantityTerms = QuantityTerms.All,
                dataloggerTypes = SetupLibrary.DataloggerTypes,
                // Đơn vị áp lực theo phiếu → kPa (ô PU_KPA khi đại lượng mực nước – Q1a 26/11/2026)
                pressureUnits = EngineeringMethods.PressureUnitKPa.Select(x => new { unit = x.Key, kpa = x.Value }),
                // Hãng → Model → Công thức (QĐ 25/11/2026); "Khác" = công thức chung của loại (không tiền tố hãng)
                brands = SetupLibrary.Brands.Select(b => new
                {
                    b.Code, b.NameVi,
                    models = b.Models.Select(m => new { m.Code, m.NameVi, m.SensorTypes, m.Methods, m.DefaultUnit, m.NoteVi,
                        presets = (m.Presets ?? []).Select(p => new { p.LabelVi, p.Coefficients }) }),
                }),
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
                // QĐ 25/11: không còn mã kết nối – máy thu thập tự đăng ký, gán ở khung "Phát hiện thiết bị".
                return Results.Ok(new { logger.DataloggerId, station = station.Name, channels = n });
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
            SensorSetupService svc, RecalcJobService jobs, CancellationToken ct) =>
        {
            if (await Admin(http, db, projectId) is { } d) return d;
            return await Run(http, async () =>
            {
                var recalc = await svc.UpdateAsync(projectId, pointId, r, Actor(http), ct);
                if (recalc.Count == 0) return Results.Ok(new { saved = true, recalculated = false });
                // QM-13: tính lại chạy NỀN (worker thu-nhan) – trả 202 + mã tác vụ; tiến độ: GET /projects/{p}/recalc-jobs/{jobId}
                var queued = await jobs.EnqueueAsync(recalc, Actor(http), RecalcJobService.DefaultReason, http.TraceIdentifier, ct);
                return Results.Accepted($"/api/v1/projects/{projectId}/recalc-jobs?active=true",
                    new { saved = true, recalculated = false, recalcQueued = queued.Count > 0, recalcJobIds = queued.Select(j => j.JobId) });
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
        var name = code switch
        {
            EngineeringMethods.GeokonLinear => "Geokon – tuyến tính G·(R1 − R0) + K·ΔT",
            EngineeringMethods.GeokonPoly => "Geokon – đa thức A·R² + B·R + C (C từ zero hiện trường)",
            EngineeringMethods.Geokon4200 => "Geokon 4200 – µε = (R1 − R0)·B·G + ΔT·(C1 − C2)",
            EngineeringMethods.Geokon4911 => "Geokon 4911 – ε = (R1 − R0)·C + K·ΔT; lực = ε·E·A",
            EngineeringMethods.GeokonJoint => "Geokon 4400/4430 – G, K = (R1·M + B)·G, LC",
            EngineeringMethods.Geokon4700 => "Geokon 4700 – T = G·(R1 − R0), R0 tại 0 °C trên phiếu",
            EngineeringMethods.AceLinear => "ACE – tuyến tính Gage Factor × (R − Zero Reading) − Tct·ΔT",
            EngineeringMethods.AcePolyHz => "ACE – đa thức A·Hz² + B·Hz + C − Tct·(Tc − Ti) (ABC Factor theo Hz)",
            EngineeringMethods.Ace1010 => "ACE 1010 – T = G·F × (R − Z·R) theo phiếu",
            EngineeringMethods.Ace1010Abc => "ACE 1010 – T = A·Hz² + B·Hz + C theo phiếu",
            EngineeringMethods.AceSettlementRef => "ACE 1810 – Gage Factor × (R − Zero Reading) − Tct·(Tc − Ti), trừ cảm biến chuẩn",
            EngineeringMethods.AceSettlementRefAbc => "ACE 1810 – A·Hz² + B·Hz + C − Tct·(Tc − Ti), trừ cảm biến chuẩn",
            EngineeringMethods.AceMpbx => "ACE 1380 – D = A·Hz² + B·Hz + C − Tct·(Tc − Ti); đoạn n = điểm n − điểm 1",
            EngineeringMethods.GeositerLinear => "Geositer – tuyến tính G·(R1 − R0) + K·ΔT",
            EngineeringMethods.GeositerPoly => "Geositer – đa thức A·R² + B·R + C, C = −A·R0² − B·R0",
            EngineeringMethods.GeositerOgYb01 => "Ougan OG-YB01 – G·C·(R1 − R0) + (Y1 − Y2)·ΔT",
            EngineeringMethods.GintecLinear => "GINTEC – k·(F − F0) + b·ΔT",
            EngineeringMethods.GintecXtp => "GINTEC XTP – k·(F0 − F) + b·ΔT (chiều ngược)",
            EngineeringMethods.GintecStrain => "GINTEC XTS – k·ΔF + (b − α)·ΔT; σ = ε·E",
            EngineeringMethods.GintecXtlV90 => "GINTEC XTL – tràn tam giác vuông Q = 1,4·h^2,5",
            EngineeringMethods.GintecXtlRect => "GINTEC XTL – tràn chữ nhật Q = m·b·√(2g)·h^1,5",
            EngineeringMethods.GintecXtlTrap => "GINTEC XTL – tràn hình thang Q = 1,86·b·h^1,5",
            EngineeringMethods.AnalogMvOffset => "Analog – (mV − Offset)/Sensitivity (ACE 4490MS)",
            _ => null,
        } ?? EngineeringMethods.Resolve(code) switch
        {
            EngineeringMethods.VwLinear => "Tuyến tính G·(R1 − R0) – Geokon, Geositer, BGK, Encardio",
            EngineeringMethods.VwPoly2 => "Đa thức A·R² + B·R + C – Geokon, Soil Instruments",
            EngineeringMethods.VwLinearR0R1 => "Tuyến tính G·(R0 − R1) – Soil Instruments",
            EngineeringMethods.VwPeriod => "Theo chu kỳ K·(10⁷/P0² − 10⁷/P1²) – Soil Instruments",
            EngineeringMethods.VwLinearKb => "Tuyến tính K·b (Geositer)",
            EngineeringMethods.VwLinearKbReversed => "Tuyến tính K·b chiều ngược (Geositer)",
            EngineeringMethods.Geokon4420 => "Geokon 4420 (G, M, B)",
            EngineeringMethods.ConcreteStrain => "Biến dạng bê tông (B, CF1, CF2)",
            EngineeringMethods.Analog420 => "Tuyến tính 4–20 mA theo dải đo",
            EngineeringMethods.AnalogVoltage => "Tuyến tính điện áp theo dải đo",
            EngineeringMethods.VwTiltDeflection => "Geokon 6300: góc → chuyển vị ngang (G, L, K)",
            EngineeringMethods.VwWeirVNotch or EngineeringMethods.MaWeirVNotch => "Chữ V mọi góc 20–100° – ISO 1438 Kindsvater-Shen (Cd, kh)",
            EngineeringMethods.VwWeirV90Cone or EngineeringMethods.MaWeirV90Cone => "Chữ V 90° – USBR (Cone), không cần hệ số",
            EngineeringMethods.VwWeirRect or EngineeringMethods.MaWeirRect => "Chữ nhật – ISO 1438 Kindsvater-Carter (Cd, kb, kh nhập tay)",
            EngineeringMethods.VwWeirRectIso or EngineeringMethods.MaWeirRectIso => "Chữ nhật có co hẹp – ISO 1438 (Cd, kb tự tính từ b, B, p)",
            EngineeringMethods.VwWeirRehbock or EngineeringMethods.MaWeirRehbock => "Tràn toàn bề rộng – ISO 1438 Rehbock",
            EngineeringMethods.VwWeirCipolletti or EngineeringMethods.MaWeirCipolletti => "Cipolletti – USBR",
            EngineeringMethods.VwFlumeParshall or EngineeringMethods.MaFlumeParshall => "Máng Parshall chảy tự do – USBR Table 8-6",
            EngineeringMethods.TemperatureDirect => "Nhiệt độ trực tiếp (ΔT hiệu chỉnh)",
            EngineeringMethods.VwLoadCellAvg => "Geokon 4900: trung bình các dây, tuyến tính (G, K)",
            EngineeringMethods.VwLoadCellAvgPoly => "Geokon 4900: trung bình các dây, đa thức (A, B, K)",
            EngineeringMethods.VwSettlementRef => "Geokon 4650: lún trừ cảm biến chuẩn (G, K mỗi cảm biến)",
            EngineeringMethods.VwIpiCumulative => "Geokon 6300: chuyển vị cộng dồn từ đáy (G, L, K mỗi đoạn)",
            _ => code,
        };
        return new
        {
            code, name, formula = m.Description, m.RequiresZero, temperatureCoefficient = m.TemperatureCoefficient, brand = EngineeringMethods.BrandOf(code),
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
