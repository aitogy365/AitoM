using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using AitoMonitoring.Domain.DamSafe;
using AitoMonitoring.Domain.Reporting;
using AitoMonitoring.Infrastructure.BaoCao;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Infrastructure.DamSafe;

/// <summary>
/// Báo cáo AitoDam Safety (R07.6 OC-05; R07.5 AC-06): ca / ngày / tháng / sự kiện × lớp Công nhân · Kỹ sư · Quản lý – CÙNG một nguồn sự kiện và bằng chứng.
/// Mỗi lần lập là MỘT PHIÊN BẢN bất biến (số liệu bổ sung muộn → phiên bản mới, bản cũ truy nguyên được – T09); ghi đúng phiên bản quy tắc tại thời điểm sự kiện (T16).
/// Khách hàng chỉ xem nhưng được cung cấp đầy đủ báo cáo cả ba lớp (QĐ Q2 30/11/2026).
/// </summary>
public sealed class DamSafeReports(AitoDbContext db, DamSafeData data, TimeProvider clock)
{
    public static readonly string[] Scopes = ["SHIFT", "DAY", "MONTH", "EVENT"];
    public static readonly string[] Layers = ["WORKER", "ENGINEER", "MANAGER"];

    public sealed record Request(Guid DamId, string Scope, string Layer, DateOnly? Date, int ShiftStartHour = 6, int ShiftHours = 8, Guid? EventId = null, string Format = "PDF");

    public async Task<DsReport> GenerateAsync(Guid projectId, Request r, string actor, CancellationToken ct)
    {
        if (!Scopes.Contains(r.Scope) || !Layers.Contains(r.Layer)) throw new DamSafeException("VALIDATION_ERROR", "Phạm vi / lớp báo cáo không hợp lệ.");
        var project = await db.Projects.AsNoTracking().FirstAsync(p => p.ProjectId == projectId, ct);
        var (dam, cfgRow, cfg) = await data.DamAsync(projectId, r.DamId, ct);
        var tz = TimeZoneInfo.FindSystemTimeZoneById(project.Timezone);
        var now = clock.GetUtcNow(); var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, tz).DateTime);
        var d = r.Date ?? today;
        DateTimeOffset Utc(DateOnly day, int hour) { var local = day.ToDateTime(new TimeOnly(0, 0)).AddHours(hour); return new DateTimeOffset(local, tz.GetUtcOffset(local)).ToUniversalTime(); }
        SafetyEvent? one = null;
        (DateTimeOffset from, DateTimeOffset to, string label) = r.Scope switch
        {
            "SHIFT" => (Utc(d, r.ShiftStartHour), Utc(d, r.ShiftStartHour + Math.Clamp(r.ShiftHours, 1, 24)), $"Ca {r.ShiftStartHour:00}:00–{(r.ShiftStartHour + r.ShiftHours) % 24:00}:00 ngày {d:dd/MM/yyyy}"),
            "DAY" => (Utc(d, 0), Utc(d.AddDays(1), 0), $"Ngày {d:dd/MM/yyyy}"),
            "MONTH" => (Utc(new DateOnly(d.Year, d.Month, 1), 0), Utc(new DateOnly(d.Year, d.Month, 1).AddMonths(1), 0), $"Tháng {d:MM/yyyy}"),
            _ => (DateTimeOffset.MinValue, now, "Sự kiện"),
        };
        if (r.Scope == "EVENT")
        {
            one = await db.SafetyEvents.AsNoTracking().FirstOrDefaultAsync(e => e.EventId == r.EventId && e.ProjectId == projectId, ct) ?? throw new DamSafeException("NOT_FOUND", "Không tìm thấy sự kiện.");
            from = one.CreatedAt; label = $"Sự kiện {one.TitleVi}";
        }
        var cut = to < now ? to : now;
        var evs = one is not null ? [one] : await db.SafetyEvents.AsNoTracking()
            .Where(e => e.DamId == r.DamId && e.CreatedAt < cut && (e.Status != EventStatus.Closed || e.UpdatedAt >= from)).OrderByDescending(e => e.LevelRank).ThenBy(e => e.CreatedAt).ToListAsync(ct);
        var ids = evs.Select(e => e.EventId).ToList();
        var acts = await db.SafetyEventActions.AsNoTracking().Where(a => ids.Contains(a.EventId) && a.At < cut).OrderBy(a => a.At).ToListAsync(ct);
        var logFrom = one is null ? from : one.CreatedAt;
        var logs = await db.FieldLogs.AsNoTracking().Where(f => f.DamId == r.DamId && f.At >= logFrom && f.At < cut).OrderBy(f => f.At).ToListAsync(ct);
        var runs = await db.DsRuns.AsNoTracking().Where(x => x.DamId == r.DamId && x.CalculatedAt < cut).GroupBy(x => new { x.Module, x.Subject })
            .Select(g => g.OrderByDescending(x => x.CalculatedAt).First()).ToListAsync(ct);
        string T(DateTimeOffset t) => TimeZoneInfo.ConvertTime(t, tz).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
        string Lv(SafetyEvent e) => e.LevelLabel ?? (e.LevelRank > 0 ? $"Cấp {e.LevelRank}" : "Cần xác minh");

        var sections = new List<ReportSection>();
        var layerName = r.Layer switch { "WORKER" => "Công nhân", "ENGINEER" => "Kỹ sư", _ => "Quản lý" };
        sections.Add(new("CHUNG", "Thông tin chung", SectionStatus.HasData, [new KeyValueBlock([
            new("Công trình", dam.Name), new("Loại đập", dam.Kind switch { "DAM_GRAVITY" => "Bê tông trọng lực", "DAM_RCC" => "Bê tông đầm lăn (RCC)", "DAM_ARCH" => "Vòm", _ => dam.Kind }),
            new("Kỳ báo cáo", label), new("Lớp báo cáo", layerName), new("Dữ liệu chốt lúc", T(cut)), new("Cấu hình đập", $"phiên bản {cfgRow?.Revision ?? 0}"),
            new("Sự kiện trong kỳ", $"{evs.Count} (đang mở {evs.Count(e => EventStatus.IsOpen(e.Status))})"),
        ]), new ParagraphBlock("Phần mềm hỗ trợ đánh giá và cảnh báo. Báo cáo KHÔNG phải kết luận an toàn đập; không có sự kiện KHÔNG đồng nghĩa với an toàn. " +
            "Quyết định vận hành thuộc người có thẩm quyền theo kế hoạch ứng phó đã phê duyệt.", "note")]));

        // ---------------- lớp công nhân: hiện tượng – vị trí – thời điểm – mức – việc cần làm – người nhận
        var evRows = evs.Select(e => new object?[] { T(e.CreatedAt), Lv(e), e.Location, e.TitleVi, e.ActionVi, e.Responsible, e.Status, e.ConditionActive ? "Còn" : "Hết" }).ToList();
        sections.Add(new("SU_KIEN", "Cảnh báo và sự kiện", evs.Count > 0 ? SectionStatus.HasData : SectionStatus.NoData,
            evs.Count > 0 ? [new TableBlock(null, ["Thời điểm", "Mức", "Vị trí", "Hiện tượng", "Việc cần làm", "Người nhận", "Xử lý", "Điều kiện"], evRows, [])]
                : [new ParagraphBlock("Không có sự kiện trong kỳ – điều này KHÔNG có nghĩa là công trình an toàn; xem mục tình trạng dữ liệu.", "note")]));
        if (logs.Count > 0)
            sections.Add(new("HIEN_TRUONG", "Nhật ký ca và kiểm tra hiện trường", SectionStatus.HasData, [new TableBlock(null, ["Thời điểm", "Loại", "Người ghi", "Nội dung", "Nước đục / vật liệu", "Hố sụt / vùng ẩm"],
                [.. logs.Select(f => new object?[] { T(f.At), f.Kind == "SHIFT" ? "Ca trực" : "Kiểm tra hiện trường", f.Author, f.Text, f.TurbidOrMaterial ? "CÓ" : "không", f.SinkholeOrWetSpot ? "CÓ" : "không" })], [])]));
        if (r.Scope == "EVENT" || r.Layer != "WORKER")
            sections.Add(new("DONG_THOI_GIAN", "Dòng thời gian xử lý", acts.Count > 0 ? SectionStatus.HasData : SectionStatus.NoData, [new TableBlock(null, ["Thời điểm", "Sự kiện", "Thao tác", "Người thực hiện", "Trạng thái", "Ghi chú"],
                [.. acts.Select(a => new object?[] { T(a.At), evs.First(e => e.EventId == a.EventId).Location, a.ActionType, a.Actor, $"{a.FromStatus} → {a.ToStatus}", a.Note })], [])]));

        // ---------------- lớp kỹ sư: kết quả phân tích, phương pháp, phiên bản, trạng thái
        if (r.Layer is "ENGINEER" or "MANAGER")
        {
            var rows = runs.OrderBy(x => x.Module).ThenBy(x => x.Subject).Select(x => new object?[] { x.Module, x.Subject, x.Status, x.AlgorithmVersion, T(x.CalculatedAt), Key(x) }).ToList();
            sections.Add(new("PHAN_TICH", "Kết quả phân tích (lần chạy mới nhất mỗi đối tượng)", rows.Count > 0 ? SectionStatus.HasData : SectionStatus.NoData,
                [new TableBlock(null, ["Mô-đun", "Đối tượng", "Trạng thái", "Phiên bản", "Tính lúc", "Kết quả chính"], rows, []),
                 new ParagraphBlock("Mỗi kết quả truy nguyên được theo mã lần chạy, phiên bản thuật toán, phiên bản cấu hình và dấu vân tay dữ liệu (xem trên phần mềm). " +
                    "Kết quả mô hình (HST, thấm, FEM, ổn định) là hỗ trợ kỹ thuật – cần kỹ sư có thẩm quyền xem xét.", "note")]));
            if (r.Layer == "ENGINEER")
                foreach (var h in runs.Where(x => x.Module == DsModules.Hst && x.Status is ResultStatus.Valid or ResultStatus.Provisional or ResultStatus.ReviewRequired))
                {
                    var res = h.Result.RootElement.GetProperty("result");
                    var pts = res.GetProperty("points").EnumerateArray().ToList();
                    var obs = pts.Select(p => new ChartPoint(p.GetProperty("t").GetDateTimeOffset(), p.GetProperty("observed").GetDouble())).ToList();
                    var pre = pts.Select(p => new ChartPoint(p.GetProperty("t").GetDateTimeOffset(), p.GetProperty("predicted").GetDouble())).ToList();
                    var unit = h.Result.RootElement.GetProperty("unit").GetString() ?? "";
                    sections.Add(new("HST_" + h.Subject, $"HST – {h.Subject}", SectionStatus.HasData, [new ChartBlock($"Chuyển vị đo và mô hình HST – {h.Subject}", unit, "Đo", obs) { Extra = [new("HST", pre, true)] }]));
                }
        }
        // ---------------- lớp quản lý: tình trạng theo cơ chế
        if (r.Layer == "MANAGER")
        {
            var ev = runs.Where(x => x.Module == DsModules.Evidence).OrderByDescending(x => x.CalculatedAt).FirstOrDefault();
            var rows = new List<object?[]>();
            if (ev is not null && ev.Result.RootElement.TryGetProperty("assessments", out var arr))
                foreach (var a in arr.EnumerateArray())
                    rows.Add([Evidence.NameVi(a.GetProperty("mechanism").GetString()!), a.GetProperty("location").GetString(), a.GetProperty("status").GetString(), a.GetProperty("plainVi").GetString()]);
            sections.Add(new("CO_CHE", "Tình trạng theo cơ chế (bằng chứng)", rows.Count > 0 ? SectionStatus.HasData : SectionStatus.NoData,
                rows.Count > 0 ? [new TableBlock(null, ["Cơ chế", "Vị trí", "Bằng chứng", "Diễn giải"], rows, [])] : [new ParagraphBlock("Chưa có đánh giá bằng chứng.", "note")]));
            var overdue = evs.Count(e => EventStatus.IsOpen(e.Status) && e.DueAt < now && e.Status is EventStatus.New or EventStatus.Reopened);
            sections.Add(new("QUYET_DINH", "Việc cần quyết định", SectionStatus.HasData, [new KeyValueBlock([
                new("Sự kiện đang mở", evs.Count(e => EventStatus.IsOpen(e.Status)).ToString(CultureInfo.InvariantCulture)),
                new("Quá hạn chưa tiếp nhận", overdue.ToString(CultureInfo.InvariantCulture)),
                new("Điều kiện vượt ngưỡng còn tồn tại", evs.Count(e => e.ConditionActive && e.Source == "ALARM").ToString(CultureInfo.InvariantCulture)),
            ])]));
        }
        var period = new ResolvedPeriod(r.Scope, DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(from == DateTimeOffset.MinValue ? now : from, tz).DateTime),
            DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(to, tz).DateTime), from, to, cut, to <= now, label, project.Timezone);
        var doc = new ReportDocument("DAM_SAFE", $"Báo cáo an toàn đập – {layerName}", project.Code, project.Name, null, period, cut, now, r.Layer, sections, [])
        { Signers = r.Layer == "WORKER" ? ["Người trực ca", "Kỹ sư phụ trách"] : ["Người lập", "Kỹ sư phụ trách", "Lãnh đạo đơn vị"] };
        var bytes = r.Format == "DOCX" ? OfficeReportRenderer.Docx(doc, false, false) : PdfReportRenderer.Render(doc, false, false, true);
        var ruleRevs = evs.Where(e => e.RuleId is not null).Select(e => new { e.EventId, e.RuleId, e.RuleRevision }).ToList();
        var src = new { configRevision = cfgRow?.Revision ?? 0, runs = runs.Select(x => new { x.RunId, x.Module, x.Subject, x.AlgorithmVersion, x.InputFingerprint }), rules = ruleRevs,
            events = ids, dataAsOf = cut };
        var startKey = r.Scope == "EVENT" ? one!.CreatedAt : from;
        var ver = await db.DsReports.Where(x => x.DamId == r.DamId && x.Scope == r.Scope && x.PeriodStart == startKey && x.Layer == r.Layer).MaxAsync(x => (int?)x.Version, ct) ?? 0;
        var rep = new DsReport
        {
            ReportId = Guid.CreateVersion7(), ProjectId = projectId, DamId = r.DamId, Scope = r.Scope, PeriodStart = startKey, PeriodEnd = to, EventId = one?.EventId, Version = ver + 1,
            Layer = r.Layer, Format = r.Format == "DOCX" ? "DOCX" : "PDF", SourceRevisions = JsonSerializer.SerializeToDocument(src, DamSafeConfig.Json), Content = bytes,
            Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)), GeneratedAt = now, GeneratedBy = actor,
        };
        db.DsReports.Add(rep); await db.SaveChangesAsync(ct);
        return rep;
    }

    /// <summary>Tóm tắt một dòng kết quả cho bảng báo cáo.</summary>
    public static string Key(DsAnalysisRun x)
    {
        var r = x.Result.RootElement;
        try
        {
            return x.Module switch
            {
                DsModules.Hst when r.GetProperty("result").TryGetProperty("selected", out var s) && s.ValueKind == JsonValueKind.Object =>
                    $"p={s.GetProperty("hDegree").GetInt32()}, m={s.GetProperty("harmonics").GetInt32()}, RMSE ngoài mẫu {s.GetProperty("rmse").GetDouble():0.###}",
                DsModules.Stability when r.TryGetProperty("result", out var s) && s.GetProperty("slidingFs").ValueKind == JsonValueKind.Number =>
                    $"FS trượt {s.GetProperty("slidingFs").GetDouble():0.00}" + (s.GetProperty("requiredSlidingFs").ValueKind == JsonValueKind.Number ? $" / yêu cầu {s.GetProperty("requiredSlidingFs").GetDouble():0.00}" : ""),
                DsModules.Uplift when r.TryGetProperty("ratio", out var q) && q.ValueKind == JsonValueKind.Number => $"Đẩy nổi thực đo / thiết kế = {q.GetDouble():P0}",
                DsModules.Arch3D => $"Chuyển vị đỉnh vòm {r.GetProperty("crownRadialMm").GetDouble():0.0} mm",
                DsModules.SectionFem when r.TryGetProperty("maxPrincipalTensionMPa", out var q) && q.ValueKind == JsonValueKind.Number => $"σ1 max {q.GetDouble():0.00} MPa",
                DsModules.Joint when r.TryGetProperty("fit", out var f) && f.ValueKind == JsonValueKind.Object => f.GetProperty("classification").GetString() ?? "",
                _ => r.TryGetProperty("reason", out var rs) && rs.ValueKind == JsonValueKind.String ? rs.GetString()! : "",
            };
        }
        catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException) { return ""; }
    }
}
