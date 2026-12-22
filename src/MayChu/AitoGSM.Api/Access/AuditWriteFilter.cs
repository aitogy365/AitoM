using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.Persistence;

namespace AitoGSM.Api.Access;

/// <summary>
/// RS-06 (rà soát 22/12/2026): ghi nhật ký cho thao tác GHI thành công (2xx) của endpoint chưa tự gọi <see cref="AccessService.Audit"/>
/// (kênh nhận cảnh báo Dam Safe, cấu hình đập, bản vẽ, tuyến quan trắc…). Nhật ký có: người làm, dự án (route projectId), đối tượng
/// (route id đầu tiên theo <see cref="TargetKeys"/>), các route value khác, tham số truy vấn và thân yêu cầu dạng DTO của API (không có tệp tải lên).
/// Lần bị từ chối (4xx/5xx) không ghi. Endpoint đã tự ghi nhật ký thì KHÔNG gắn bộ lọc này (tránh ghi đôi).
/// </summary>
public static class AuditWriteFilter
{
    private static readonly string[] TargetKeys = ["id", "drawingId", "lineId", "eventId", "damId", "channelId", "gatewayId"];

    public static RouteHandlerBuilder AuditWrite(this RouteHandlerBuilder b, string action, string targetKind) => b.AddEndpointFilter(async (ctx, next) =>
    {
        var result = await next(ctx);
        var status = result is IStatusCodeHttpResult s ? s.StatusCode ?? StatusCodes.Status200OK : StatusCodes.Status200OK;
        var http = ctx.HttpContext;
        if (status is < 200 or >= 300 || http.User.Identity?.IsAuthenticated != true) return result;

        var rv = http.Request.RouteValues;
        Guid? project = rv.TryGetValue("projectId", out var pv) && Guid.TryParse(pv?.ToString(), out var pg) ? pg : null;
        Guid? target = null;
        foreach (var k in TargetKeys)
            if (rv.TryGetValue(k, out var v) && Guid.TryParse(v?.ToString(), out var g)) { target = g; break; }
        var detail = new Dictionary<string, object?>();
        foreach (var (k, v) in rv) if (k != "projectId") detail[k] = v?.ToString();
        if (http.Request.Query.Count > 0) detail["query"] = http.Request.Query.ToDictionary(q => q.Key, q => q.Value.ToString());
        foreach (var a in ctx.Arguments)
            if (a is not null && a.GetType().Namespace?.StartsWith("AitoGSM.Api", StringComparison.Ordinal) == true) detail["request"] = a;

        http.RequestServices.GetRequiredService<AccessService>()
            .Audit(http.User.AccountId().ToString(), action, targetKind, target, project, detail, http.TraceIdentifier);
        await http.RequestServices.GetRequiredService<AitoDbContext>().SaveChangesAsync(http.RequestAborted);
        return result;
    });
}
