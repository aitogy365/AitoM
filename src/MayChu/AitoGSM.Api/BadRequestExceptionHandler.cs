using Microsoft.AspNetCore.Diagnostics;

namespace AitoMonitoring.Api;

/// <summary>
/// Yêu cầu sai dạng (thiếu tham số bắt buộc, JSON không đọc được…) → trả đúng 4xx kèm Problem Details, KHÔNG thành 500
/// (G5-B quét bảo mật 25/11: môi trường phát triển ném BadHttpRequestException, bộ xử lý lỗi chung từng đổi thành 500).
/// </summary>
public sealed class BadRequestExceptionHandler(IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken ct)
    {
        if (exception is not BadHttpRequestException bad) return false;
        http.Response.StatusCode = bad.StatusCode;
        return await problems.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            ProblemDetails = { Status = bad.StatusCode, Title = "BAD_REQUEST", Detail = "Yêu cầu thiếu hoặc sai tham số." },
        });
    }
}
