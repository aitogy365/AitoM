using AitoMonitoring.Api.Access;
using AitoMonitoring.Domain.Tools;
using AitoMonitoring.Infrastructure.BaoCao;
using AitoMonitoring.Infrastructure.Persistence;

namespace AitoMonitoring.Api.Tools;

// ---- hợp đồng nhập sơ đồ lưới độ cao (SRS sdl.md R01) – lấy từ bảng mốc / bảng chênh cao hiện có, không lưu
public sealed record LdPointIn(string Id, string? Code, bool Fixed, double? H, double? X, double? Y, string? Group);
public sealed record LdEdgeIn(string? Id, string From, string To, double? DeltaH, double? LengthM, double? Stations);
public sealed record LdPinIn(string Id, double X, double Y);
public sealed record LdOptionsIn(string? LabelMode, int? Decimals, string? Paper, bool? ShowHeights, bool? UseCoordinates, string? Title, string? Anchor, List<LdPinIn>? Pins);
public sealed record LdIn(List<LdPointIn>? Points, List<LdEdgeIn>? Edges, LdOptionsIn? Options);

/// <summary>
/// Sơ đồ lưới độ cao: dựng tự động (một tờ, tự tăng khổ A4 → A0 → tùy chỉnh) và xuất PDF véc-tơ một trang / SVG.
/// Xem trước và xuất dùng CHUNG mô hình hình học do máy chủ dựng (chữ đo bằng phông nhúng thật). Không đổi số liệu nguồn.
/// </summary>
public static partial class ToolsEndpoints
{
    /// <summary>Giới hạn thời gian dựng (dưới ngưỡng 60 s của cổng nginx).</summary>
    private static readonly TimeSpan DiagramBudget = TimeSpan.FromSeconds(45);

    public static IEndpointRouteBuilder MapDiagramToolsEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/tools/level-diagram").AllowAnonymous().RequireCsrfHeaderOnWrites();
        g.MapPost("", (HttpContext http, LdIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "level-diagram", ct, lim => Results.Ok(BuildDiagram(r, lim, ct))));
        g.MapPost("/export", (HttpContext http, string? format, LdIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "level-diagram-export", ct, lim =>
            {
                var fmt = (format ?? "pdf").ToLowerInvariant();
                if (fmt is not ("pdf" or "svg")) throw new ToolException(Lx.T("Định dạng xuất: pdf hoặc svg.", "Export format: pdf or svg."));
                var d = BuildDiagram(r, lim, ct);
                // không âm thầm xuất bản lỗi (FR-06)
                if (!d.Ok) throw new ToolException(string.Join(" ", d.Errors.Prepend(d.PaperReason)));
                var now = clock.GetUtcNow();
                var name = $"AitoMonitoring-SoDoLuoiDoCao-{d.Paper.Replace(" ", "").Replace("×", "x")}-{now:yyyyMMdd-HHmm}";
                return fmt == "svg"
                    ? Results.File(LevelDiagramRenderer.Svg(d), "image/svg+xml", name + ".svg")
                    : Results.File(LevelDiagramRenderer.Pdf(d, now.ToOffset(TimeSpan.FromHours(7))), "application/pdf", name + ".pdf");
            }));
        return app;
    }

    private static LdResult BuildDiagram(LdIn r, ToolLimits lim, CancellationToken ct)
    {
        Check(r.Edges?.Count ?? 0, x => x.LevelObs, Observations, lim);
        var o = r.Options;
        var opts = new LdOptions(o?.LabelMode ?? "stations", o?.Decimals ?? 3, o?.Paper ?? "auto", o?.ShowHeights ?? true, o?.UseCoordinates ?? false,
            string.IsNullOrWhiteSpace(o?.Title) ? null : o!.Title!.Trim()[..Math.Min(o.Title.Trim().Length, 160)], o?.Anchor,
            o?.Pins?.Select(p => new LdPin(p.Id, p.X, p.Y)).ToList());
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(DiagramBudget);
        try
        {
            return LevelDiagram.Build(
                [.. (r.Points ?? []).Select(p => new LdPoint(p.Id, p.Code ?? p.Id, p.Fixed, p.H, p.X, p.Y, p.Group))],
                [.. (r.Edges ?? []).Select(e => new LdEdge(e.Id ?? "", e.From, e.To, e.DeltaH, e.LengthM, e.Stations))],
                opts, new PdfTextMeasure(), cts.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ToolException(Lx.T($"Dựng sơ đồ quá {DiagramBudget.TotalSeconds:0} giây – lưới quá lớn/dày. Chọn khổ cố định hoặc tách sơ đồ theo nhóm.",
                $"Building the diagram took over {DiagramBudget.TotalSeconds:0} s – the network is too large/dense. Pick a fixed sheet or draw groups separately."));
        }
    }
}
