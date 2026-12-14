using AitoMonitoring.Contracts.Ingestion;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.AspNetCore.Diagnostics;

namespace AitoMonitoring.Api;

/// <summary>
/// Mọi endpoint: lỗi kho bền không sẵn sàng → 503 Problem Details (ICD-08 §2 DURABLE_STORE_UNAVAILABLE),
/// không trả 500 và không lộ chi tiết nội bộ (ICD-08 §1).
/// </summary>
public sealed class StoreUnavailableExceptionHandler(IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken ct)
    {
        if (!StoreFailures.IsUnavailable(exception)) return false;
        http.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        return await problems.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            Exception = exception,
            ProblemDetails =
            {
                Status = StatusCodes.Status503ServiceUnavailable,
                Title = IngestionErrorCodes.DurableStoreUnavailable,
                Detail = "Kho bền chưa sẵn sàng; chưa có xác nhận – thử lại sau.",
                Extensions = { ["code"] = IngestionErrorCodes.DurableStoreUnavailable },
            },
        });
    }
}
