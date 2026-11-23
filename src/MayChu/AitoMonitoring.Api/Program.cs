using System.Text.Json;
using AitoMonitoring.Api;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Api.Ingestion;
using AitoMonitoring.Infrastructure;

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

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = ctx =>
    ctx.ProblemDetails.Extensions["correlationId"] = ctx.HttpContext.TraceIdentifier);
builder.Services.AddExceptionHandler<AitoMonitoring.Api.StoreUnavailableExceptionHandler>();
builder.Services.AddAitoInfrastructure(builder.Configuration);
builder.Services.AddAitoUserAuth();
builder.Services.AddAitoRateLimits(builder.Configuration);
builder.Services.Configure<Microsoft.AspNetCore.Http.Json.JsonOptions>(o =>
    o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase);

var app = builder.Build();

if (args.Length > 0 && args[0] == BootstrapAdmin.Command)
    return await BootstrapAdmin.RunAsync(app.Services, args);

app.UseExceptionHandler();
app.Use(async (ctx, next) =>
{
    // ICD-06 §1: mỗi phản hồi có correlationId trong header.
    ctx.Response.Headers["X-Correlation-Id"] = ctx.TraceIdentifier;
    await next();
});

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { trangThai = "OK" }));
app.MapIngestionEndpoints();
app.MapUserEndpoints();
app.MapConfigEndpoints();

await app.RunAsync();
return 0;

/// <summary>Cho WebApplicationFactory trong kiểm thử tích hợp.</summary>
public partial class Program;
