using System.Text.Json;
using AitoMonitoring.Contracts.Ingestion;
using AitoMonitoring.Infrastructure.Ingestion;
using Microsoft.AspNetCore.Mvc;

namespace AitoMonitoring.Api.Ingestion;

/// <summary>
/// POST /api/v1/ingestion/batches – ICD-04 §4. Chỉ nhận danh tính máy (machine credential), không nhận tài khoản người
/// (ICD06-T11). Mã HTTP: 202 bền vững · 200 đã nhận · 400 · 401 · 403 · 409 · 422 · 503.
/// </summary>
public static class IngestionEndpoints
{
    /// <summary>Giới hạn thân lô (ĐX tạm; chốt sau benchmark – ICD04-T14).</summary>
    public const long MaxBodyBytes = 16 * 1024 * 1024;

    public static IEndpointRouteBuilder MapIngestionEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/ingestion");

        g.MapPost("/batches", async (HttpContext http, IngestionService svc, CancellationToken ct) =>
        {
            // đọc thân trước để biết lô thuộc dự án nào (máy thu thập phục vụ nhiều dự án – 28/11/2026); thứ tự mã lỗi giữ nguyên: 401 trước 400
            JsonElement? body = null;
            try
            {
                using var doc = await JsonDocument.ParseAsync(http.Request.Body, cancellationToken: ct);
                body = doc.RootElement.Clone();
            }
            catch (JsonException) { }
            Guid? hint = body is { ValueKind: JsonValueKind.Object } bo && bo.TryGetProperty("sourceIdentityId", out var sid) && sid.ValueKind == JsonValueKind.String
                && Guid.TryParse(sid.GetString(), out var g0) ? g0 : null;
            Infrastructure.Persistence.SourceIdentity? identity;
            try { identity = await svc.AuthenticateAsync(BearerToken(http), ct, hint); }
            catch (Exception ex) when (Infrastructure.Persistence.StoreFailures.IsUnavailable(ex))
            {
                // Không xác thực được vì kho không sẵn sàng → 503, không phải 500 và không xác nhận giả (ICD08-T02).
                return Problem(http, 503, IngestionErrorCodes.DurableStoreUnavailable, "Kho bền chưa sẵn sàng; chưa có xác nhận – gửi lại cùng batchId.");
            }
            if (identity is null)
                return Problem(http, 401, IngestionErrorCodes.SourceAuthFailed, "Danh tính nguồn không hợp lệ hoặc đã thu hồi.");

            if (body is not { } payload)
                return Problem(http, 400, IngestionErrorCodes.ContractInvalid, "Thân yêu cầu không phải JSON hợp lệ.");

            var result = await svc.IngestAsync(identity, payload, ct);
            return result.Kind switch
            {
                IngestionResultKind.DurableAccepted => Results.Json(result.Receipt, statusCode: StatusCodes.Status202Accepted),
                IngestionResultKind.AlreadyAccepted => Results.Json(result.Receipt, statusCode: StatusCodes.Status200OK),
                IngestionResultKind.InvalidContract when result.Receipt is not null =>
                    Results.Json(result.Receipt, statusCode: StatusCodes.Status422UnprocessableEntity),
                IngestionResultKind.InvalidContract =>
                    Problem(http, 422, IngestionErrorCodes.ContractInvalid, "Bản tin không đúng hợp đồng.", result.Violations),
                IngestionResultKind.ForbiddenSource =>
                    Problem(http, 403, IngestionErrorCodes.ProjectAccessDenied, "Danh tính nguồn không được gửi cho phạm vi này."),
                IngestionResultKind.Collision =>
                    Problem(http, 409, IngestionErrorCodes.SampleIdCollision, "batchId đã tồn tại với nội dung khác; không ghi đè."),
                IngestionResultKind.Unavailable =>
                    Problem(http, 503, IngestionErrorCodes.DurableStoreUnavailable, "Kho bền chưa sẵn sàng; chưa có xác nhận – gửi lại cùng batchId."),
                _ => Problem(http, 400, IngestionErrorCodes.ContractInvalid, "Yêu cầu không hợp lệ."),
            };
        })
        .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes))
        .RequireRateLimiting(RateLimits.Ingestion);

        g.MapGet("/batches/{batchId:guid}", async (HttpContext http, Guid batchId, IngestionService svc, CancellationToken ct) =>
        {
            var identities = await svc.AuthenticateAllAsync(BearerToken(http), ct);
            if (identities.Count == 0)
                return Problem(http, 401, IngestionErrorCodes.SourceAuthFailed, "Danh tính nguồn không hợp lệ hoặc đã thu hồi.");
            Contracts.Ingestion.BatchReceipt? receipt = null;
            foreach (var identity in identities) if ((receipt = await svc.GetReceiptAsync(identity, batchId, ct)) is not null) break;
            // 404 đồng nhất cho "không có" và "thuộc nguồn khác" để không lộ thông tin (ICD-06 §3).
            return receipt is null
                ? Problem(http, 404, IngestionErrorCodes.ResourceNotFound, "Không tìm thấy lô.")
                : Results.Json(receipt);
        });

        return app;
    }

    private static string? BearerToken(HttpContext http)
    {
        var h = http.Request.Headers.Authorization.ToString();
        return h.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? h["Bearer ".Length..].Trim() : null;
    }

    private static IResult Problem(HttpContext http, int status, string code, string detail, IReadOnlyList<string>? violations = null)
    {
        var ext = new Dictionary<string, object?> { ["code"] = code, ["correlationId"] = http.TraceIdentifier };
        if (violations is { Count: > 0 }) ext["violations"] = violations;
        return Results.Problem(detail: detail, statusCode: status, title: code, extensions: ext);
    }
}
