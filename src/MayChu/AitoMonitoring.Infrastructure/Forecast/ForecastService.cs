using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AitoMonitoring.Domain.Access;
using AitoMonitoring.Domain.Forecast;
using AitoMonitoring.Infrastructure.Analytics;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Infrastructure.Forecast;

public sealed record AsaokaRequest(Guid MeasurementId, Guid? LoadEventId, DateTimeOffset? From, DateTimeOffset? To, double StepDays, double ToleranceDays = 0.5,
    int MinPairs = 5, bool Resample = false, double Alpha = 0.05, int MaxH = 5, AcceptanceCriteria? Acceptance = null);

/// <summary>Chuỗi lún đã chuẩn hóa (mm, + xuống) dùng cho mô hình + nguồn gốc (vai trò, mốc, đơn vị, số điểm bị loại).</summary>
public sealed record SettlementSeries(IReadOnlyList<ObsPoint> Points, string Role, string SourceUnit, Guid? BaselineId, double? BaselineValueM,
    int Excluded, bool Truncated, string Fingerprint, DateTimeOffset Cutoff);

public sealed record AsaokaCheck(string Status, IReadOnlyList<ForecastWarning> Warnings, int Points, DateTimeOffset? First, DateTimeOffset? Last,
    IReadOnlyList<AsaokaStepOption> Steps, IReadOnlyList<object> HoldStages, string? Role);

/// <summary>
/// F6 – dự báo gắn dự án cho Asaoka (Đợt 1): đọc chuỗi qua Cổng QA của Phân tích (AnalyticsService, data cutoff) → chuẩn hóa lún theo vai trò
/// (SETTLEMENT: đổi về mm × dấu; MARK_ELEVATION: s = 1000·(Z0 − Z) với baseline ĐÃ DUYỆT) → cửa sổ giữ tải (nhật ký tải) → hiệu chỉnh + kiểm định
/// → phiên bản mô hình BẤT BIẾN. Lần dự báo tính lại từ đúng snapshot (cutoff) và đối chiếu fingerprint → tái lập.
/// Không tự đặt ngưỡng chấp nhận (QĐ-G1-06); "đạt kiểm định" ≠ "được duyệt" (Q-07).
/// </summary>
public sealed class ForecastService(AitoDbContext db, AnalyticsService analytics, TimeProvider clock)
{
    public const string ProblemEmbankment = "SETTLEMENT_EMBANKMENT";
    public const int MaxNodes = 3000;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };
    private static readonly string[] LoadChange = [LoadEventKinds.Fill, LoadEventKinds.Unload, LoadEventKinds.Excavate, LoadEventKinds.Load, LoadEventKinds.Dewater];

    public async Task<SettlementSeries> SeriesAsync(Guid projectId, Guid measurementId, DateTimeOffset from, DateTimeOffset to, DateTimeOffset cutoff, CancellationToken ct)
    {
        var role = await db.SeriesRoleSet.AsNoTracking().Where(r => r.MeasurementId == measurementId && r.ProjectId == projectId && r.SupersededAt == null)
            .OrderByDescending(r => r.EffectiveFrom).FirstOrDefaultAsync(ct)
            ?? throw new ForecastException("MISSING_ROLE", "Phép đo chưa được gắn vai trò (Cài đặt › Dự án › Vai trò chuỗi): cần SETTLEMENT hoặc MARK_ELEVATION.");
        if (role.Role is not ("SETTLEMENT" or "MARK_ELEVATION"))
            throw new ForecastException("MISSING_ROLE", $"Vai trò {role.Role} không dùng cho dự báo lún – cần SETTLEMENT hoặc MARK_ELEVATION.");
        double? z0 = null;
        if (role.Role == "MARK_ELEVATION")
        {
            var b = role.BaselineId is { } bid ? await db.Baselines.AsNoTracking().SingleOrDefaultAsync(x => x.BaselineId == bid && x.Status == ApprovalStatuses.Approved, ct) : null;
            if (b is null) throw new ForecastException(ForecastCodes.InvalidReference, "Chuỗi cao độ cần mốc tham chiếu Z0 ĐÃ DUYỆT (baseline) gắn trong vai trò – không tự lấy lần đo đầu.");
            z0 = await ToSi(b.Value, b.Unit, ct);
        }
        var (pts, unit, _, _, truncated) = await analytics.SeriesAsync(projectId, measurementId, from, to, cutoff, new AnalysisParams(), ct);
        var f = await ToSi(1, unit, ct); // hệ số về mét (length)
        var used = pts.Where(p => p.Included && p.Value is { } v && double.IsFinite(v)).OrderBy(p => p.MeasuredAt).ToList();
        var outp = used.Select(p => new ObsPoint(p.MeasuredAt, role.Role == "SETTLEMENT" ? role.Sign * p.Value!.Value * f * 1000 : 1000 * (z0!.Value - p.Value!.Value * f) * role.Sign)).ToList();
        var fp = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", outp.Select(o => $"{o.T.UtcTicks}|{o.V:R}")) + $"|{role.Role}|{role.Sign}|{z0:R}")));
        return new SettlementSeries(outp, role.Role, unit, role.BaselineId, z0, pts.Count - used.Count, truncated, fp, cutoff);
    }

    private async Task<double> ToSi(double v, string unit, CancellationToken ct)
    {
        var u = await db.Units.AsNoTracking().SingleOrDefaultAsync(x => x.Code == unit, ct) ?? throw new ForecastException("INVALID_UNIT", $"Đơn vị {unit} chưa có trong danh mục.");
        if (u.Dimension != "length") throw new ForecastException("INVALID_UNIT", $"Đơn vị {unit} không phải độ dài – không dùng cho lún.");
        return v * u.ToSiFactor + u.ToSiOffset;
    }

    /// <summary>Cửa sổ: sự kiện giữ tải (HOLD) được chọn hoặc khoảng người dùng nhập. Cảnh báo LOAD_STAGE_CHANGED khi trong cửa sổ có sự kiện làm đổi tải áp cho điểm.</summary>
    private async Task<(DateTimeOffset From, DateTimeOffset To, List<ForecastWarning> Warnings)> WindowAsync(Guid projectId, Guid measurementId, AsaokaRequest r, CancellationToken ct)
    {
        var point = await db.Measurements.AsNoTracking().Where(m => m.MeasurementId == measurementId && m.ProjectId == projectId).Select(m => m.PointId).SingleOrDefaultAsync(ct);
        var events = await db.LoadEvents.AsNoTracking().Where(e => e.ProjectId == projectId && e.SupersededAt == null).ToListAsync(ct);
        bool Applies(LoadEvent e) => e.PointIds.Length == 0 || (point is { } pid && e.PointIds.Contains(pid));
        DateTimeOffset from, to;
        if (r.LoadEventId is { } eid)
        {
            var hold = events.SingleOrDefault(e => e.EventId == eid) ?? throw new ForecastException("LOAD_STAGE_NOT_FOUND", "Không tìm thấy giai đoạn tải đã chọn.");
            if (hold.Kind != LoadEventKinds.Hold) throw new ForecastException(ForecastCodes.LoadStageChanged, "Asaoka chỉ áp dụng trong giai đoạn GIỮ TẢI (HOLD).");
            from = r.From is { } f0 && f0 > hold.StartAt ? f0 : hold.StartAt;
            to = r.To ?? hold.EndAt ?? clock.GetUtcNow();
            if (hold.EndAt is { } he && to > he) to = he;
        }
        else
        {
            from = r.From ?? throw new ForecastException("WINDOW_REQUIRED", "Chọn giai đoạn giữ tải hoặc nhập khoảng phân tích.");
            to = r.To ?? clock.GetUtcNow();
        }
        if (to <= from) throw new ForecastException(ForecastCodes.StepInvalid, "Khoảng phân tích không hợp lệ.");
        var w = new List<ForecastWarning>();
        var changes = events.Where(e => Applies(e) && LoadChange.Contains(e.Kind) && e.StartAt < to && (e.EndAt ?? e.StartAt) > from).ToList();
        if (changes.Count > 0)
            w.Add(new(ForecastCodes.LoadStageChanged, $"Trong cửa sổ có {changes.Count} sự kiện làm đổi tải ({string.Join(", ", changes.Select(c => $"{c.Kind} {c.StartAt:dd/MM/yyyy}"))}) – Asaoka không áp dụng xuyên các đợt đắp/dỡ tải; tách giai đoạn."));
        if (!events.Any(e => Applies(e) && e.Kind == LoadEventKinds.Hold && e.StartAt <= from && (e.EndAt is null || e.EndAt >= to)))
            w.Add(new("LOAD_LOG_MISSING", "Cửa sổ không nằm trong một giai đoạn GIỮ TẢI đã khai báo ở nhật ký tải – kết quả chỉ ở mức thử nghiệm."));
        return (from, to, w);
    }

    public async Task<AsaokaCheck> CheckAsync(Guid projectId, AsaokaRequest r, CancellationToken ct)
    {
        var (from, to, w) = await WindowAsync(projectId, r.MeasurementId, r, ct);
        var s = await SeriesAsync(projectId, r.MeasurementId, from, to, clock.GetUtcNow(), ct);
        if (s.Excluded > 0) w.Add(new("QA_EXCLUDED", $"{s.Excluded} số đo bị Cổng QA loại (trùng/xung đột/đồng hồ không tin cậy/không hợp lệ)."));
        var steps = Asaoka.SuggestSteps(s.Points, from, to, r.ToleranceDays, r.MinPairs);
        var holds = await db.LoadEvents.AsNoTracking().Where(e => e.ProjectId == projectId && e.SupersededAt == null && e.Kind == LoadEventKinds.Hold).OrderBy(e => e.StartAt)
            .Select(e => (object)new { e.EventId, e.StartAt, e.EndAt, e.Note }).ToListAsync(ct);
        var status = s.Points.Count < r.MinPairs + 1 ? ForecastStatus.InsufficientData : w.Any(x => x.Code == ForecastCodes.LoadStageChanged) ? ForecastStatus.DataInvalid
            : steps.Count == 0 ? ForecastStatus.InsufficientData : ForecastStatus.ModelUnvalidated;
        return new AsaokaCheck(status, w, s.Points.Count, s.Points.FirstOrDefault()?.T, s.Points.LastOrDefault()?.T, steps, holds, s.Role);
    }

    public async Task<ModelVersion> CreateAsaokaAsync(Guid projectId, AsaokaRequest r, string actor, CancellationToken ct)
    {
        if (r.MaxH is < 1 or > 50) throw new ForecastException(ForecastCodes.StepInvalid, "Số bước kiểm định H phải từ 1 đến 50.");
        var (from, to, w) = await WindowAsync(projectId, r.MeasurementId, r, ct);
        var cutoff = clock.GetUtcNow();
        var s = await SeriesAsync(projectId, r.MeasurementId, from, to, cutoff, ct);
        var p = new AsaokaParams(r.StepDays, r.ToleranceDays, r.MinPairs, r.Resample, r.Alpha);
        if ((to - from).TotalDays / r.StepDays > MaxNodes) throw new ForecastException(ForecastCodes.StepInvalid, $"Quá nhiều nút lưới (> {MaxNodes}) – tăng Δt hoặc thu hẹp cửa sổ.");
        var fit = Asaoka.Fit(s.Points, from, to, p);
        var seed = BitConverter.ToInt32(Convert.FromHexString(s.Fingerprint[..8]));
        var val = Asaoka.Validate(s.Points, from, to, p, r.MaxH, seed);
        var (accStatus, reasons) = Asaoka.Accept(fit, val, r.Acceptance);
        var warnings = w.Concat(fit.Warnings).ToList();
        if (s.Truncated) warnings.Add(new("TRUNCATED", $"Chuỗi vượt {AnalyticsService.MaxPoints} điểm – chỉ dùng phần đầu; thu hẹp cửa sổ."));
        var status = w.Any(x => x.Code == ForecastCodes.LoadStageChanged) ? ForecastStatus.DataInvalid : !fit.Identified ? fit.Status : accStatus;
        var result = new
        {
            fit = new { fit.Status, fit.Beta0, fit.Beta1, fit.Cov00, fit.Cov01, fit.Cov11, fit.Sigma, fit.R2, fit.DurbinWatson, fit.Lag1, fit.Beta1Lo, fit.Beta1Hi, fit.SInf, fit.SInfSigma,
                fit.AnchorK, fit.Tn, fit.Sn, fit.Remaining, fit.Ratio, fit.ResampledCount, pairs = fit.Pairs, nodes = fit.Nodes },
            validation = val, acceptanceReasons = reasons, warnings,
            series = new { s.Role, s.SourceUnit, s.BaselineId, s.BaselineValueM, points = s.Points.Count, s.Excluded, s.Truncated },
            timeTo90 = Asaoka.TimeToRatio(fit, 0.9),
        };
        var mv = new ModelVersion
        {
            ModelId = Guid.CreateVersion7(), ProjectId = projectId, Problem = ProblemEmbankment, Algorithm = "ASAOKA", AlgorithmVersion = Asaoka.AlgorithmVersion,
            MeasurementId = r.MeasurementId, WindowFrom = from, WindowTo = to, LoadEventId = r.LoadEventId, Params = JsonSerializer.SerializeToDocument(new { p.StepDays, p.ToleranceDays, p.MinPairs, p.Resample, p.Alpha, r.MaxH }, Json),
            DataCutoff = cutoff, InputFingerprint = s.Fingerprint, Result = JsonSerializer.SerializeToDocument(result, Json),
            Acceptance = r.Acceptance is null ? null : JsonSerializer.SerializeToDocument(r.Acceptance, Json),
            ValidStatus = status, ApprovalStatus = ApprovalStatuses.Draft, CreatedBy = actor, CreatedAt = cutoff,
        };
        db.ModelVersions.Add(mv);
        await db.SaveChangesAsync(ct);
        return mv;
    }

    /// <summary>Duyệt (Q-07): chỉ mô hình MODEL_VALID; người duyệt khác người lập khi có ≥ 2 tài khoản AITOGY đang hoạt động.</summary>
    public async Task<ModelVersion> DecideAsync(Guid modelId, bool approve, string? note, string actor, CancellationToken ct)
    {
        var m = await db.ModelVersions.SingleOrDefaultAsync(x => x.ModelId == modelId, ct) ?? throw new ForecastException("NOT_FOUND", "Không tìm thấy mô hình.");
        if (m.ApprovalStatus != ApprovalStatuses.Draft) throw new ForecastException("ALREADY_DECIDED", "Mô hình đã có quyết định.");
        if (approve)
        {
            if (m.ValidStatus != ForecastStatus.ModelValid)
                throw new ForecastException(ForecastCodes.ModelNotValidated, "Chỉ duyệt được mô hình ĐẠT KIỂM ĐỊNH theo tiêu chí kỹ sư đã nhập (Q-07).");
            var admins = await db.Accounts.AsNoTracking().CountAsync(a => a.Role == Roles.AitogyAdmin && a.Status == "active", ct);
            if (admins >= 2 && m.CreatedBy == actor) throw new ForecastException("SELF_APPROVAL", "Người duyệt phải khác người lập mô hình (có ≥ 2 tài khoản AITOGY).");
        }
        else if (string.IsNullOrWhiteSpace(note)) throw new ForecastException("REASON_REQUIRED", "Từ chối cần ghi lý do.");
        m.ApprovalStatus = approve ? ApprovalStatuses.Approved : ApprovalStatuses.Rejected;
        m.ApprovedBy = actor; m.ApprovedAt = clock.GetUtcNow(); m.DecisionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        await db.SaveChangesAsync(ct);
        return m;
    }

    /// <summary>Lần dự báo BẤT BIẾN: tính lại đúng snapshot của mô hình (cutoff) và đối chiếu fingerprint; khoảng chỉ có khi độ phủ đã hiệu chỉnh.</summary>
    public async Task<ForecastRun> RunAsync(Guid modelId, double horizonDays, string actor, CancellationToken ct)
    {
        var m = await db.ModelVersions.AsNoTracking().SingleOrDefaultAsync(x => x.ModelId == modelId, ct) ?? throw new ForecastException("NOT_FOUND", "Không tìm thấy mô hình.");
        if (m.Algorithm != "ASAOKA") throw new ForecastException("NOT_SUPPORTED", "Thuật toán chưa hỗ trợ.");
        if (!(horizonDays > 0) || horizonDays > 3650) throw new ForecastException(ForecastCodes.StepInvalid, "Thời hạn dự báo phải từ 1 ngày đến 10 năm.");
        var pr = m.Params.RootElement;
        var p = new AsaokaParams(pr.GetProperty("stepDays").GetDouble(), pr.GetProperty("toleranceDays").GetDouble(), pr.GetProperty("minPairs").GetInt32(),
            pr.GetProperty("resample").GetBoolean(), pr.GetProperty("alpha").GetDouble());
        var s = await SeriesAsync(m.ProjectId, m.MeasurementId, m.WindowFrom, m.WindowTo, m.DataCutoff, ct);
        if (s.Fingerprint != m.InputFingerprint) throw new ForecastException("SOURCE_REVISION_CHANGED", "Dữ liệu nguồn của mô hình đã thay đổi so với snapshot – lập mô hình mới.");
        var fit = Asaoka.Fit(s.Points, m.WindowFrom, m.WindowTo, p);
        if (!fit.Identified) throw new ForecastException(ForecastCodes.UnstableBeta, "Mô hình không nhận dạng được – không dự báo.");
        var v = m.Result.RootElement.GetProperty("validation");
        var maxH = v.GetProperty("maxValidatedH").GetInt32();
        var acc = m.Acceptance is null ? null : JsonSerializer.Deserialize<AcceptanceCriteria>(m.Acceptance.RootElement.GetRawText(), Json);
        double? cov90 = v.TryGetProperty("coverage90", out var c9) && c9.ValueKind == JsonValueKind.Number ? c9.GetDouble() : null;
        var samples = v.GetProperty("samples").GetInt32();
        var calibrated = acc?.MinCoverage90 is { } need && cov90 >= need && samples >= Math.Max(1, acc.MinSamples);
        var steps = (int)Math.Ceiling(horizonDays / p.StepDays);
        var seed = BitConverter.ToInt32(Convert.FromHexString(s.Fingerprint[8..16]));
        var iv = calibrated ? Asaoka.Intervals(fit, steps, seed) : null;
        var series = new List<ForecastPoint>();
        for (var k = 1; k <= steps; k++)
        {
            var t = fit.Tn!.Value.AddDays(k * p.StepDays);
            var q = iv?[k - 1];
            series.Add(new ForecastPoint(t, Asaoka.Predict(fit, t), q?.Q05, q?.Q95, k, k > maxH));
        }
        var warnings = new List<ForecastWarning>();
        if (!calibrated) warnings.Add(new(ForecastCodes.IntervalNotCalibrated, "Khoảng dự báo chưa hiệu chỉnh (chưa có tiêu chí độ phủ của kỹ sư hoặc chưa đạt) – không hiển thị khoảng."));
        if (steps > maxH) warnings.Add(new(ForecastCodes.ForecastOutOfScope, $"Các bước sau {maxH}·Δt = {maxH * p.StepDays:0.#} ngày nằm ngoài thời hạn đã kiểm định."));
        var status = m.ApprovalStatus == ApprovalStatuses.Approved && m.ValidStatus == ForecastStatus.ModelValid ? ForecastStatus.ValidatedForecast : ForecastStatus.ExperimentalForecast;
        var last = series[^1];
        var run = new ForecastRun
        {
            RunId = Guid.CreateVersion7(), ProjectId = m.ProjectId, ModelId = m.ModelId, OriginAt = fit.Tn!.Value, HorizonDays = horizonDays, Status = status,
            Series = JsonSerializer.SerializeToDocument(series, Json),
            Outputs = JsonSerializer.SerializeToDocument(new
            {
                originSettlementMm = fit.Sn, targetAt = last.T, predictedSettlementMm = last.Value, predictedChangeMm = last.Value - fit.Sn!.Value,
                sInfMm = fit.SInf, sInfSigmaMm = fit.SInfSigma, remainingMm = fit.Remaining, modelRatio = fit.Ratio, timeTo90 = Asaoka.TimeToRatio(fit, 0.9),
                intervalLevel = calibrated ? 0.9 : (double?)null, coverage90 = cov90, maxValidatedSteps = maxH, stepDays = p.StepDays,
            }, Json),
            Warnings = JsonSerializer.SerializeToDocument(warnings, Json), CreatedBy = actor, CreatedAt = clock.GetUtcNow(),
        };
        db.ForecastRuns.Add(run);
        await db.SaveChangesAsync(ct);
        return run;
    }
}
