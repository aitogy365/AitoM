using AitoGSM.Api.Access;
using AitoGSM.Infrastructure.Mail;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.Mail;

/// <summary>
/// WEB-06: danh sách thư đến từ hộp Gmail (chỉ đọc). Chỉ quản trị AITOGY (IsAitogy) được xem.
/// GET /api/v1/thu-den?take=50 (tối đa 200) → mới nhất trước.
/// </summary>
public static class ThuDenEndpoints
{
    public const string Route = "/api/v1/thu-den";

    public static void MapThuDenEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet(Route, List);
    }

    private static async Task<IResult> List(HttpContext http, AitoDbContext db, int take = 50, CancellationToken ct = default)
    {
        if ((await http.ScopeAsync())?.IsAitogy != true) return ApiProblem.Forbidden(http);
        take = Math.Clamp(take, 1, 200);
        var rows = await db.ThuDens.AsNoTracking()
            .OrderByDescending(x => x.ReceivedAt)
            .Take(take)
            .Select(x => new { x.ThuDenId, x.ReceivedAt, x.FromName, x.FromAddress, x.Subject, x.HasAttachments, x.BodyText })
            .ToListAsync(ct);
        return Results.Ok(rows.Select(x => new
        {
            x.ThuDenId,
            x.ReceivedAt,
            x.FromName,
            x.FromAddress,
            x.Subject,
            x.HasAttachments,
            Snippet = ThuDenPhanTich.Cat(x.BodyText, 300),
        }));
    }
}
