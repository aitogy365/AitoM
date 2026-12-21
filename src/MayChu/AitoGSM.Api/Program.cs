using AitoGSM.Api.DuBao;
using AitoGSM.Api.Gateway;
using AitoGSM.Api.TruyenDuLieu;
using AitoGSM.Api.ThietLap;
using System.Text.Json;
using AitoGSM.Api;
using AitoGSM.Api.Access;
using AitoGSM.Api.Data;
using AitoGSM.Api.Edge;
using AitoGSM.Api.KyThuat;
using AitoGSM.Api.BanDo;
using AitoGSM.Api.TongQuan;
using AitoGSM.Api.CanhBao;
using AitoGSM.Api.PhanTich;
using AitoGSM.Api.BaoCao;
using AitoGSM.Api.BaoTri;
using AitoGSM.Api.Ingestion;
using AitoGSM.Infrastructure;

// Healthcheck cho container: image runtime không có wget/curl → ứng dụng tự gọi /health (thoát 0 = khỏe).
if (args.Length > 0 && args[0] == "kiem-tra-suc-khoe")
{
    try
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
        var r = await http.GetAsync("http://127.0.0.1:8080/health");
        return r.IsSuccessStatusCode ? 0 : 1;
    }
    catch (Exception) { return 1; }
}

// AR2 (R04, 19/12/2026): tiến trình THU NHẬN riêng (container thu-nhan) – cầu nối MQTT nhận số liệu, bộ hỏi USR-M100, ghi kho, tính kỹ thuật, cảnh báo.
// Khởi động lại / triển khai API (Acquisition:Mode=Api) không làm dừng hỏi số liệu. Không mở cổng web.
if (args.Length > 0 && args[0] == "thu-nhan")
{
    var wb = Host.CreateApplicationBuilder(args.Skip(1).ToArray());
    wb.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Acquisition:Mode"] = AitoGSM.Infrastructure.Gateway.AcquisitionModes.Worker });
    // tắt máy êm: chờ chu kỳ đang hỏi xong (UsrM100Poller.ShutdownGrace 90 s) – compose đặt stop_grace_period ≥ 120 s
    wb.Services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(120));
    wb.Services.AddAitoInfrastructure(wb.Configuration);
    await wb.Build().RunAsync();
    return 0;
}
if (args.Length > 0 && args[0] == "kiem-tra-thu-nhan")
    return AitoGSM.Infrastructure.Gateway.AcquisitionHeartbeat.Check(new ConfigurationBuilder().AddEnvironmentVariables().Build());

// AitoGeoConvert R02: tiến trình xử lý nền riêng (container geoconvert-worker, giới hạn RAM/CPU riêng – không làm nghẽn API)
if (args.Length > 0 && args[0] == "geoconvert-worker")
{
    var wb = Host.CreateApplicationBuilder(args.Skip(1).ToArray());
    // chỉ CSDL + GeoConvert: tắt mọi worker khác của AitoGSM trong tiến trình này
    wb.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["ClickHouse:WorkerEnabled"] = "false", ["Mqtt:Enabled"] = "false", ["ClickHouse:Url"] = "" });
    wb.Services.AddAitoInfrastructure(wb.Configuration);
    AitoGSM.Infrastructure.GeoConvert.GcRegistration.AddAitoGeoConvert(wb.Services, wb.Configuration, hostWorker: true);
    await wb.Build().RunAsync();
    return 0;
}

// AitoDam Safety: tiến trình phân tích nặng riêng (container damsafe-worker) – tách khỏi API và luồng cảnh báo khẩn (R08 §04, R07.4/R07.5)
if (args.Length > 0 && args[0] == "damsafe-worker")
{
    var wb = Host.CreateApplicationBuilder(args.Skip(1).ToArray());
    // đọc ClickHouse (chuỗi số đo) nhưng tắt mọi worker tiếp nhận / tính / cảnh báo của AitoGSM trong tiến trình này
    wb.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["ClickHouse:WorkerEnabled"] = "false", ["Mqtt:Enabled"] = "false" });
    wb.Services.AddAitoInfrastructure(wb.Configuration);
    AitoGSM.Infrastructure.DamSafe.DamSafeRegistration.AddAitoDamSafe(wb.Services, wb.Configuration, analysisWorker: true);
    await wb.Build().RunAsync();
    return 0;
}

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = ctx =>
    ctx.ProblemDetails.Extensions["correlationId"] = ctx.HttpContext.TraceIdentifier);
builder.Services.AddExceptionHandler<AitoGSM.Api.StoreUnavailableExceptionHandler>();
builder.Services.AddExceptionHandler<AitoGSM.Api.BadRequestExceptionHandler>();
builder.Services.AddAitoInfrastructure(builder.Configuration);
AitoGSM.Infrastructure.DamSafe.DamSafeRegistration.AddAitoDamSafe(builder.Services, builder.Configuration, analysisWorker: false); // Dam Safe: luồng cảnh báo khẩn 15 s
AitoGSM.Infrastructure.Camera.CameraRegistration.AddAitoCamera(builder.Services, builder.Configuration, worker: true); // AitoCamera R04 (30/11/2026)
// Trợ lý AI (dịch vụ trả phí, 29/11/2026) – khóa API qua biến môi trường Assistant__ApiKey
builder.Services.AddSingleton(AitoGSM.Infrastructure.Assistant.AssistantOptions.From(builder.Configuration));
builder.Services.AddSingleton<AitoGSM.Infrastructure.Assistant.AssistantLimiter>();
builder.Services.AddSingleton<AitoGSM.Infrastructure.Assistant.AssistantAi>();
AitoGSM.Infrastructure.GeoConvert.GcRegistration.AddAitoGeoConvert(builder.Services, builder.Configuration,
    hostWorker: AitoGSM.Infrastructure.GeoConvert.GcOptions.From(builder.Configuration).Worker == "process");
builder.Services.AddAitoUserAuth();
builder.Services.AddAitoRateLimits(builder.Configuration);
builder.Services.AddSingleton<AitoGSM.Api.Tools.ToolsRateLimiter>();
// Đứng sau Nginx: lấy IP thật của client từ X-Forwarded-For CHỈ khi yêu cầu đến từ mạng Docker nội bộ
// (không tin header do client tự đặt) – để giới hạn đăng nhập theo IP đúng người, cookie Secure/HTTPS đúng.
builder.Services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor
                       | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto;
    o.ForwardLimit = 1;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
    foreach (var net in (builder.Configuration["ReverseProxy:TrustedNetworks"] ?? "172.16.0.0/12").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(net));
});
builder.Services.Configure<Microsoft.AspNetCore.Http.Json.JsonOptions>(o =>
    o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase);

var app = builder.Build();

if (args.Length > 0 && args[0] == BootstrapAdmin.Command)
    return await BootstrapAdmin.RunAsync(app.Services, args);
if (args.Length > 0 && args[0] == AitoGSM.Api.CanhBao.DemoThresholdCli.Command) // WEB-17 ngưỡng mẫu cho dự án giả lập
    return await AitoGSM.Api.CanhBao.DemoThresholdCli.RunAsync(app.Services, args);
if (args.Length > 0 && args[0] == DemoAccountCli.Command) // WEB-16 tài khoản demo công khai
    return await DemoAccountCli.RunAsync(app.Services);
if (args.Length > 0 && args[0] == ResetMfaCli.Command)
    return await ResetMfaCli.RunAsync(app.Services, args);
if (args.Length > 0 && args[0] == AitoGSM.Api.ThietLap.PurgeProjectCli.Command)
    return await AitoGSM.Api.ThietLap.PurgeProjectCli.RunAsync(app.Services, args);
if (args.Length > 0 && args[0] == AitoGSM.Api.ThietLap.ImportProjectCli.Command)
    return await AitoGSM.Api.ThietLap.ImportProjectCli.RunAsync(app.Services, args);
if (args.Length > 0 && args[0] == AitoGSM.Api.KyThuat.RepairInputsCli.Command)
    return await AitoGSM.Api.KyThuat.RepairInputsCli.RunAsync(app.Services, args);
if (args.Length > 0 && args[0] == AitoGSM.Api.Data.CurrentBackfillCli.Command) // QM-11 nạp ngược bảng phụ engineering_current
    return await AitoGSM.Api.Data.CurrentBackfillCli.RunAsync(app.Services, args);

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.Use(async (ctx, next) =>
{
    // ICD-06 §1: mỗi phản hồi có correlationId trong header.
    ctx.Response.Headers["X-Correlation-Id"] = ctx.TraceIdentifier;
    // QĐ 25/11/2026 đồng bộ thời gian: giờ máy chủ (NTP) – bộ thu đo độ lệch đồng hồ theo kiểu NTP trên mỗi lần hỏi.
    ctx.Response.Headers["X-Aito-Server-Time"] = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture);
    await next();
});

// Giao diện web tĩnh. WEB-01 (AITOGY-GSM-WEB-R01): wwwroot/ = trang giới thiệu tĩnh (src/TrangGioiThieu, gốc «/», /thiet-bi/ …),
// wwwroot/app/ = SPA quan trắc (src/GiaoDien, vite base /app/). «/app» và «/thiet-bi» không gạch cuối → chuyển sang có gạch (DefaultFiles).
// Tệp có băm trong tên (/app/assets) → cache lâu; HTML luôn kiểm tra lại.
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl =
        ctx.Context.Request.Path.StartsWithSegments("/app/assets") ? "public, max-age=31536000, immutable" : "no-cache",
});

app.UseWebSockets(); // đường hầm camera của máy thu thập (AitoCamera R04)
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseAdminMfaEnforcement();
app.UseProjectScopeGuard(); // N3 (R04): mặc định từ chối – mọi route {projectId} phải thuộc phạm vi được xem

app.MapGet("/health", () => Results.Ok(new { trangThai = "OK", commit = AuditLogEndpoints.Commit() })); // A1 (R04): trả mã commit đang chạy
app.MapIngestionEndpoints();
AitoGSM.Api.TrucTiep.LiveEndpoints.MapLiveEndpoints(app); // Kiến trúc R01 tầng ④: giá trị hiện thời + SSE
AitoGSM.Api.NhapTep.CsvImportEndpoints.MapCsvImportEndpoints(app); // Kiến trúc R01 tầng ⓪: nhập tệp CSV trên web
AitoGSM.Api.NhapTep.ManualSheetEndpoints.MapManualSheetEndpoints(app); // Nhập tay đợt đo (chủ dự án 15/12/2026)
AitoGSM.Api.KetNoi.ConnectEndpoints.MapConnectEndpoints(app); // Giai đoạn C: Tổng quan nhẹ + Kết nối
AitoGSM.Api.DoHoa.DrawingEndpoints.MapDrawingEndpoints(app); // Giai đoạn D: bản vẽ nền Đồ họa kiểu CAD
AitoGSM.Api.NhapTep.SourceFileEndpoints.MapSourceFileEndpoints(app); // Kiến trúc R01 tầng ①: kho tệp gốc
AitoGSM.Api.DoHoa.Scene3dEndpoints.MapScene3dEndpoints(app); // 3D bản sao số – bước 3D-1
app.MapUserEndpoints();
app.MapDemoAccountEndpoints(); // WEB-16
app.MapConfigEndpoints();
app.MapOrgEndpoints();
app.MapEdgeEndpoints();
app.MapStationEndpoints();
app.MapQuickSetupEndpoints();
app.MapSetupEndpoints();
app.MapConnectionCheckEndpoints();
AitoGSM.Api.Tools.ToolsEndpoints.MapToolsEndpoints(app); // Tools công khai – không cần đăng nhập (27/11/2026)
AitoGSM.Api.CongKhai.LeadEndpoints.MapLeadEndpoints(app); // WEB-05: khách liên hệ từ trang công khai /lien-he – không cần đăng nhập
AitoGSM.Api.Mail.ThuDenEndpoints.MapThuDenEndpoints(app); // WEB-06: thư đến hộp Gmail – chỉ quản trị AITOGY
AitoGSM.Api.Tools.ToolsEndpoints.MapFcToolsEndpoints(app); // 5 module phân tích – dự báo trong Tools (28/11/2026)
AitoGSM.Api.Tools.ToolsEndpoints.MapDsToolsEndpoints(app); // lõi Dam Safe trong Tools – nhập tay (30/11/2026)
AitoGSM.Api.Tools.ToolsEndpoints.MapDiagramToolsEndpoints(app); // sơ đồ lưới độ cao – dựng tự động một tờ, xuất PDF/SVG (03/12/2026, SRS sdl.md R01)
app.MapProjectPlanEndpoints();
app.MapRecalcJobEndpoints(); // QM-13: trạng thái tính lại nền
app.MapTrashEndpoints();
app.MapAuditLogEndpoints(); // C1 (R04): màn hình nhật ký; A1: mã commit
app.MapGatewayEndpoints();
app.MapVendorIngestEndpoints(); // QĐ 15/12/2026: thiết bị của hãng (MQTT …/data, HTTP mở /api/v1/ingest)
app.MapTransferEndpoints();
app.MapSeriesEndpoints();
app.MapReadingReviewEndpoints(); // GD-5 (3.2) «Xem xét từng số»
app.MapOverviewEndpoints();
app.MapAlarmEndpoints();
app.MapAnalyticsEndpoints();
app.MapReportEndpoints();
app.MapMaintenanceEndpoints();
app.MapDataEndpoints();
app.MapEngineeringEndpoints();
app.MapPointEndpoints();
app.MapSearchEndpoints(); // GD-3: Tìm nhanh Ctrl + K
app.MapStructureEndpoints();
app.MapManualEntryEndpoints();
app.MapForecastEndpoints();
app.MapProblemEndpoints();
AitoGSM.Api.DamSafe.DamSafeEndpoints.MapDamSafeEndpoints(app); // AitoDam Safety R09 (30/11/2026)
AitoGSM.Api.Camera.CameraEndpoints.MapCameraEndpoints(app); // AitoCamera R04 (30/11/2026)
app.MapMfaEndpoints();
app.MapGisEndpoints();
app.MapBasemapEndpoints();
app.MapAnalysisEndpoints();
AitoGSM.Api.Tools.GeoConvertEndpoints.MapGeoConvertEndpoints(app);
AitoGSM.Api.Access.AssistantEndpoints.MapAssistantEndpoints(app);

await app.RunAsync();
return 0;

/// <summary>Cho WebApplicationFactory trong kiểm thử tích hợp.</summary>
public partial class Program;
