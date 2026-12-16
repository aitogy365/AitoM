using AitoGSM.Domain.Access;

namespace AitoGSM.Api.Access;

/// <summary>Đánh dấu route có {projectId} được phép bỏ qua cổng phạm vi dự án – PHẢI ghi lý do (N3, R04).</summary>
public sealed record AllowWithoutProjectScopeAttribute(string Reason);

/// <summary>
/// N3 (R04, 16/12/2026): cơ chế MẶC ĐỊNH TỪ CHỐI theo phạm vi dự án. Mọi route có tham số {projectId} đều qua cổng này trước handler:
/// người dùng không được xem dự án đó → 404 (như các handler – không lộ dự án có tồn tại hay không). Route mới quên kiểm tra quyền vẫn được bảo vệ.
/// Ngoại lệ phải khai rõ bằng <see cref="ProjectScopeGuardExtensions.AllowWithoutProjectScope"/>. Kiểm tra quyền GHI vẫn do handler (capability).
/// Danh tính máy (collector/gateway, không phải người dùng) không có AccessScope → cổng bỏ qua, xác thực máy do endpoint xử lý.
/// </summary>
public static class ProjectScopeGuard
{
    public enum Decision { Pass, NotFound }

    /// <summary>Quyết định thuần (test được không cần HTTP).</summary>
    public static Decision Decide(object? projectIdRouteValue, AccessScope? scope, bool bypass)
    {
        if (bypass || scope is null || projectIdRouteValue is null) return Decision.Pass;
        if (!Guid.TryParse(projectIdRouteValue.ToString(), out var pid)) return Decision.Pass; // ràng buộc :guid của route tự trả 404
        return scope.CanRead(pid) ? Decision.Pass : Decision.NotFound;
    }

    public static IApplicationBuilder UseProjectScopeGuard(this IApplicationBuilder app) => app.Use(async (ctx, next) =>
    {
        var ep = ctx.GetEndpoint();
        if (ep is not null && ctx.Request.RouteValues.TryGetValue("projectId", out var raw) && ctx.User.Identity?.IsAuthenticated == true)
        {
            var bypass = ep.Metadata.GetMetadata<AllowWithoutProjectScopeAttribute>() is not null;
            if (Decide(raw, await ctx.ScopeAsync(), bypass) == Decision.NotFound)
            {
                await ApiProblem.NotFound(ctx).ExecuteAsync(ctx);
                return;
            }
        }
        await next();
    });
}

public static class ProjectScopeGuardExtensions
{
    public static TBuilder AllowWithoutProjectScope<TBuilder>(this TBuilder b, string reason) where TBuilder : IEndpointConventionBuilder =>
        b.WithMetadata(new AllowWithoutProjectScopeAttribute(reason));
}
