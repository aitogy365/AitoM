using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using AitoGSM.Api.Access;
using Microsoft.AspNetCore.RateLimiting;

namespace AitoGSM.Api;

/// <summary>
/// Áp lực ngược (backpressure) – ICD-04 §4 (429 RATE_LIMIT + Retry-After), NFR-PERF-05, ICD04-T14.
/// Phân vùng theo danh tính máy (bản băm token, không lưu token thô) để một collector gửi dồn không chặn collector khác
/// (NFR-REL-02). Đăng nhập giới hạn theo IP chống dò mật khẩu. Ngưỡng là tham số G1 – cấu hình được, chốt sau benchmark.
/// </summary>
public static class RateLimits
{
    public const string Ingestion = "tiep-nhan";
    public const string Login = "dang-nhap";
    /// <summary>WEB-05: biểu mẫu khách liên hệ công khai – theo IP, mặc định 5 yêu cầu/giờ (RateLimit:LeadPerHour).</summary>
    public const string Lead = "lien-he";

    public static IServiceCollection AddAitoRateLimits(this IServiceCollection services, IConfiguration config)
    {
        var ingestPerMinute = config.GetValue("RateLimit:IngestionPerMinute", 600);
        var loginPerMinute = config.GetValue("RateLimit:LoginPerMinute", 20);
        var leadPerHour = config.GetValue("RateLimit:LeadPerHour", 5);

        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.OnRejected = async (ctx, ct) =>
            {
                var retry = ctx.Lease.TryGetMetadata(MetadataName.RetryAfter, out var ra) ? ra : TimeSpan.FromSeconds(30);
                ctx.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(retry.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                await ApiProblem.Of(ctx.HttpContext, 429, "RATE_LIMIT", "Quá tải – gửi lại sau thời gian Retry-After; giữ nguyên bộ đệm.")
                    .ExecuteAsync(ctx.HttpContext);
            };

            o.AddPolicy(Ingestion, http => RateLimitPartition.GetFixedWindowLimiter(
                "may:" + TokenKey(http), _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = ingestPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true,
                }));

            o.AddPolicy(Login, http => RateLimitPartition.GetFixedWindowLimiter(
                "ip:" + (http.Connection.RemoteIpAddress?.ToString() ?? "khong-ro"), _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = loginPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true,
                }));

            o.AddPolicy(Lead, http => RateLimitPartition.GetFixedWindowLimiter(
                "lh:" + (http.Connection.RemoteIpAddress?.ToString() ?? "khong-ro"), _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = leadPerHour, Window = TimeSpan.FromHours(1), QueueLimit = 0, AutoReplenishment = true,
                }));
        });
        return services;
    }

    private static string TokenKey(HttpContext http)
    {
        var h = http.Request.Headers.Authorization.ToString();
        return h.Length == 0 ? "an-danh" : Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(h)))[..24];
    }
}
