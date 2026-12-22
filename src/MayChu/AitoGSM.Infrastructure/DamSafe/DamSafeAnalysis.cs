using AitoGSM.Domain;
using System.Text.Json;
using AitoGSM.Domain.DamSafe;
using AitoGSM.Domain.DamSafe.Fem;
using AitoGSM.Domain.Forecast;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AitoGSM.Infrastructure.DamSafe;

public sealed record RunSummary(Guid RunId, string Module, string Subject, string Status, bool Reused);

/// <summary>
/// Chạy các mô-đun phân tích M01–M04 trên dữ liệu AitoGSM cho MỘT đập (luồng phân tích – tách khỏi luồng cảnh báo khẩn; chạy trong damsafe-worker).
/// Mỗi kết quả lưu BẤT BIẾN (ds.analysis_run) kèm phiên bản thuật toán, revision cấu hình, dấu vân tay dữ liệu – trùng thì dùng lại (R07.1 ICD §6).
/// Kết quả chỉ tạo BẰNG CHỨNG cho M05; không tự sinh cấp cảnh báo (cảnh báo cấp do quy tắc ngưỡng đã duyệt – AlarmWorker).
/// </summary>
public sealed class DamSafeAnalysis(AitoDbContext db, DamSafeData data, DamSafeEvents events, TimeProvider clock, ILogger<DamSafeAnalysis> log)
{
    private const string Sys = "SYSTEM";
    public const string ThermoVersion = "TM-1", SeepageVersion = "SP-1", StabilityVersion = "DS-1", FemVersion = "FEM-1", EvidenceVersion = "EV-1";

    private sealed class Ctx
    {
        public required Guid ProjectId; public required Guid DamId; public required DamSafeConfig Cfg; public required int Rev; public bool Full;
        public readonly List<RunSummary> Runs = []; public readonly List<Evidence.Finding> Findings = [];
        public readonly Dictionary<Guid, DamSeries> Series = []; public readonly Dictionary<Guid, string> Keys = [];
    }

    public async Task<List<RunSummary>> RunAsync(Guid projectId, Guid damId, string actor, CancellationToken ct, string[]? modules = null)
    {
        var (dam, row, cfg) = await data.DamAsync(projectId, damId, ct);
        var c = new Ctx { ProjectId = projectId, DamId = damId, Cfg = cfg, Rev = row?.Revision ?? 0, Full = modules is null };
        var to = clock.GetUtcNow(); var from = to.AddYears(-12);
        foreach (var b in cfg.Instruments)
        {
            c.Series[b.MeasurementId] = await data.SeriesAsync(projectId, b, from, to, cfg.StaleHours, ct);
            c.Keys[b.MeasurementId] = await data.IndependenceKeyAsync(b, ct);
        }
        bool On(string m) => modules is null || modules.Contains(m);
        async Task Guard(string module, Func<Task> f)
        {
            try { await f(); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "Dam Safe {Module} lỗi (đập {Dam})", module, damId);
                await SaveAsync(c, module, "*", ResultStatus.CalculationFailed, "ERR", new { error = ex.Message }, null, null, actor, ct);
            }
        }
        if (On(DsModules.Hst)) await Guard(DsModules.Hst, () => HstAsync(c, actor, ct));
        if (On(DsModules.Seepage)) await Guard(DsModules.Seepage, () => SeepageAsync(c, actor, ct));
        if (On(DsModules.Joint)) await Guard(DsModules.Joint, () => ThermoAsync(c, actor, ct));
        if (On(DsModules.Stability)) await Guard(DsModules.Stability, () => StabilityAsync(c, actor, ct));
        if (On(DsModules.SectionFem)) await Guard(DsModules.SectionFem, () => SectionFemAsync(c, actor, ct));
        if (On(DsModules.Arch3D)) await Guard(DsModules.Arch3D, () => ArchAsync(c, actor, ct));
        // dữ liệu mất / cũ → bằng chứng lỗi thiết bị (không bao giờ "bình thường")
        foreach (var (mid, s) in c.Series.Where(x => x.Value.Quality is "MISSING" or "STALE"))
            c.Findings.Add(new(Mechanisms.InstrumentFault, "DATA", Loc(s), [s.Code], true, "ACCEPTED", c.Keys[mid],
                s.Quality == "MISSING" ? $"{Loc(s)}: không có số đo hợp lệ" : $"{Loc(s)}: số đo cuối lúc {s.Last:dd/MM HH:mm} – quá {cfg.StaleHours:0.#} giờ", to));
        if (On(DsModules.Evidence)) await Guard(DsModules.Evidence, () => EvidenceAsync(c, actor, ct));
        return c.Runs;
    }

    private static string Loc(DamSeries s) => s.PointName ?? s.PointCode ?? s.Code;

    private async Task<Guid> SaveAsync(Ctx c, string module, string subject, string status, string algo, object result, DateTimeOffset? from, DateTimeOffset? to, string actor,
        CancellationToken ct, string? fingerprint = null)
    {
        var fp = fingerprint ?? DamSafeData.Hash(result);
        var exist = await db.DsRuns.AsNoTracking().Where(r => r.DamId == c.DamId && r.Module == module && r.Subject == subject && r.InputFingerprint == fp
            && r.ConfigRevision == c.Rev && r.AlgorithmVersion == algo).Select(r => (Guid?)r.RunId).FirstOrDefaultAsync(ct);
        if (exist is { } id) { c.Runs.Add(new(id, module, subject, status, true)); return id; }
        var run = new DsAnalysisRun
        {
            RunId = Guid.CreateVersion7(), ProjectId = c.ProjectId, DamId = c.DamId, Module = module, Subject = subject, Status = status, AlgorithmVersion = algo,
            ConfigRevision = c.Rev, InputFingerprint = fp, DataFrom = from, DataTo = to, CalculatedAt = clock.GetUtcNow(),
            Result = JsonSerializer.SerializeToDocument(result, DamSafeConfig.Json), CreatedBy = actor,
        };
        db.DsRuns.Add(run); await db.SaveChangesAsync(ct);
        c.Runs.Add(new(run.RunId, module, subject, status, false));
        return run.RunId;
    }

    private DamSeries? Role(Ctx c, string role) => c.Cfg.Instruments.Where(b => b.Role == role).Select(b => c.Series.GetValueOrDefault(b.MeasurementId)).FirstOrDefault(s => s is { Points.Count: > 0 });

    // ============================================================ M01 HST
    private async Task HstAsync(Ctx c, string actor, CancellationToken ct)
    {
        var level = Role(c, DamRoles.ReservoirUp);
        foreach (var b in c.Cfg.Instruments.Where(b => b.Role == DamRoles.Displacement))
        {
            var s = c.Series[b.MeasurementId];
            var seg = await data.SegmentStartAsync(b.MeasurementId, s.PointId, ct);
            var r = DamHst.Analyze(s.Points, level?.Points ?? [], seg);
            var fp = DamSafeData.Hash(new { s.Fingerprint, lv = level?.Fingerprint, seg });
            var subj = $"{Loc(s)}{(b.Component is { } k ? " · " + k : "")}";
            var runId = await SaveAsync(c, DsModules.Hst, subj, r.Status, HstCore.Version, new { binding = b, unit = s.Unit, quality = s.Quality, segmentStart = seg, result = r },
                r.From, r.To, actor, ct, fp);
            if (r.Status is ResultStatus.Valid or ResultStatus.Provisional or ResultStatus.ReviewRequired)
            {
                var recent = r.Points.Where(p => p.T >= r.Points[^1].T.AddDays(-30)).ToList();
                var flagged = recent.Count(p => p.Flag);
                c.Findings.Add(new(Mechanisms.AbnormalDisplacement, "HST", b.Section ?? Loc(s), [s.Code], flagged >= 2, s.Quality, c.Keys[b.MeasurementId],
                    flagged >= 2 ? $"{Loc(s)}: {flagged} lần đo 30 ngày gần nhất nằm ngoài khoảng dự kiến HST" : $"{Loc(s)}: chuyển vị nằm trong khoảng dự kiến HST",
                    r.Points[^1].T, runId.ToString()));
                if (r.TrendPerYear is { } tr && Math.Abs(tr) > 3 * r.Sigma && !r.Status.Equals(ResultStatus.Provisional))
                    c.Findings.Add(new(Mechanisms.Sliding, "HST", b.Section ?? Loc(s), [s.Code], true, s.Quality, c.Keys[b.MeasurementId],
                        $"{Loc(s)}: xu thế không hồi phục {tr:0.##} {s.Unit}/năm (> 3σ)", r.Points[^1].T, runId.ToString()));
            }
        }
    }

    // ============================================================ M02 thấm – áp lực
    private async Task SeepageAsync(Ctx c, string actor, CancellationToken ct)
    {
        var up = Role(c, DamRoles.ReservoirUp); var down = Role(c, DamRoles.ReservoirDown); var baro = Role(c, DamRoles.Barometric);
        var now = clock.GetUtcNow();
        // SP-02: cột nước tổng từng đầu đo (giá trị gần nhất) + gradient trong cùng vùng
        var heads = new List<(InstrumentBinding B, DamSeries S, double? H, string Status, string? Reason)>();
        foreach (var b in c.Cfg.Instruments.Where(b => b.Role is DamRoles.Piezometer or DamRoles.DrainPiezometer))
        {
            var s = c.Series[b.MeasurementId];
            if (s.Points.Count == 0) { heads.Add((b, s, null, ResultStatus.InsufficientData, "Không có số đo hợp lệ")); continue; }
            var last = s.Points[^1];
            double? atm = b.AbsolutePressure ? baro is null ? null : Align.Nearest(baro.Points, last.T, 0.1) : null;
            var g = Seepage.GaugePressure(last.V!.Value, b.AbsolutePressure, atm);
            var h = g.Value is null ? Calc<double>.No(g.Status, g.Reason!) : Seepage.Head(g.Value, b.TipElevation);
            heads.Add((b, s, h.Value, h.Status, h.Reason));
        }
        var grads = new List<object>();
        foreach (var zone in heads.Where(x => x.H is not null && x.B.Zone is not null).GroupBy(x => (x.B.Zone, x.B.Section)))
        {
            var l = zone.Where(x => x.B.X is not null).OrderBy(x => x.B.X).ToList();
            for (var i = 0; i + 1 < l.Count; i++)
            {
                var gr = Seepage.Gradient(l[i].H!.Value, l[i + 1].H!.Value, l[i + 1].B.X!.Value - l[i].B.X!.Value, l[i].B.Zone, l[i + 1].B.Zone);
                grads.Add(new { from = Loc(l[i].S), to = Loc(l[i + 1].S), zone = zone.Key.Zone, section = zone.Key.Section, gradient = gr.Value, gr.Status, gr.Reason });
            }
        }
        await SaveAsync(c, DsModules.Seepage, "*", heads.Any(h => h.H is not null) ? ResultStatus.Valid : ResultStatus.InsufficientData, SeepageVersion,
            new { heads = heads.Select(h => new { point = Loc(h.S), measurement = h.S.Code, role = h.B.Role, section = h.B.Section, zone = h.B.Zone, x = h.B.X, tip = h.B.TipElevation,
                head = h.H, h.Status, h.Reason, last = h.S.Last, quality = h.S.Quality }), gradients = grads }, null, now, actor, ct,
            DamSafeData.Hash(new { f = heads.Select(h => h.S.Fingerprint), c.Rev }));

        // SP-03: đẩy nổi thực đo theo mặt cắt (đầu đo dưới đáy y ≈ 0 có x) so với thiết kế
        foreach (var sec in c.Cfg.Sections)
        {
            var baseB = sec.Polygon.Where(p => Math.Abs(p[1]) < 1e-9).Select(p => p[0]).DefaultIfEmpty(0).Max();
            var hu = up?.Points[^1].V - sec.BaseElevation; var hd = down?.Points[^1].V - sec.BaseElevation;
            var meas = heads.Where(h => h.B.Section == sec.Code && h.B.Role == DamRoles.Piezometer && h.B.X is not null && (h.B.Y ?? 0) < 0.5 && h.H is not null)
                .Select(h => (h.B.X!.Value, HangSo.GammaW * Math.Max(0, h.H!.Value - sec.BaseElevation))).ToList();
            object result; string st;
            if (hu is null) { st = ResultStatus.InsufficientData; result = new { reason = "Thiếu mực nước thượng lưu" }; }
            else
            {
                var design = Seepage.DesignUplift(baseB, hu.Value, Math.Max(0, hd ?? 0), sec.DrainX, sec.DrainEfficiency);
                var dz = Seepage.UpliftHorizontal(design, baseB);
                // thực đo: thêm biên thượng/hạ lưu (áp lực nước hồ / hạ lưu tại gót và mũi) – nội suy có nhãn INTERPOLATED
                Seepage.UpliftResult? mz = null; List<(double X, double U)>? mpts = null;
                if (meas.Count >= 1)
                {
                    mpts = [(0, HangSo.GammaW * hu.Value), .. meas.OrderBy(m => m.Item1), (baseB, HangSo.GammaW * Math.Max(0, hd ?? 0))];
                    mz = Seepage.UpliftHorizontal(mpts, baseB);
                }
                st = mz is null ? ResultStatus.Provisional : ResultStatus.Valid;
                result = new { section = sec.Code, baseLength = baseB, headUp = hu, headDown = hd, design = new { points = design, dz.U, dz.M, dz.XU },
                    measured = mz is null ? null : new { points = mpts, mz.U, mz.M, mz.XU, sourceType = SourceTypes.Interpolated },
                    ratio = mz is null || !(dz.U > 0) ? (double?)null : mz.U / dz.U,
                    note = mz is null ? "Chưa có đầu đo áp lực đáy có tọa độ x – chỉ có phân bố thiết kế (R08 P1-04)" : "Phân bố thực đo nội suy tuyến tính giữa các đầu đo + biên thượng/hạ lưu" };
                if (mz is not null && dz.U > 0)
                {
                    var ratio = mz.U / dz.U;
                    c.Findings.Add(new(Mechanisms.Sliding, "UPLIFT", sec.Code, [.. heads.Where(h => h.B.Section == sec.Code).Select(h => h.S.Code)], ratio > 1.1,
                        "ACCEPTED", "UPLIFT-" + sec.Code, $"Mặt cắt {sec.Code}: tổng đẩy nổi thực đo = {ratio:P0} phân bố thiết kế", now));
                    c.Findings.Add(new(Mechanisms.BaseContactLoss, "UPLIFT", sec.Code, [], ratio > 1.2, "ACCEPTED", "UPLIFT-" + sec.Code,
                        $"Mặt cắt {sec.Code}: đẩy nổi thực đo {(ratio > 1.2 ? "cao hơn" : "không vượt")} thiết kế 20 %", now));
                }
            }
            await SaveAsync(c, DsModules.Uplift, sec.Code, st, SeepageVersion, result, null, now, actor, ct);
        }

        // SP-01: lưu lượng thấm chuẩn hóa theo ΔH
        foreach (var b in c.Cfg.Instruments.Where(b => b.Role == DamRoles.Flow))
        {
            var s = c.Series[b.MeasurementId];
            if (up is null) { await SaveAsync(c, DsModules.Flow, Loc(s), ResultStatus.InsufficientData, SeepageVersion, new { reason = "Thiếu mực nước thượng lưu" }, null, now, actor, ct); continue; }
            var rows = s.Points.Select(p => (p.T, q: p.V!.Value, hu: Align.Nearest(up.Points, p.T, 1), hdn: down is null ? 0 : Align.Nearest(down.Points, p.T, 1) ?? 0))
                .Where(x => x.hu is not null).Select(x => (x.T, x.q, x.hu!.Value - x.hdn)).ToList();
            var fit = Seepage.NormalizeFlow(rows);
            var id = await SaveAsync(c, DsModules.Flow, Loc(s), fit.Status, SeepageVersion,
                new { point = Loc(s), unit = s.Unit, fit.C, fit.N, fit.Count, fit.R2, fit.TrendPerYear, fit.Reason,
                    series = rows.Select((r, i) => new { t = r.T, q = r.q, dh = r.Item3, res = i < fit.Residual.Length ? fit.Residual[i] : (double?)null }) },
                rows.FirstOrDefault().T, s.Last, actor, ct, DamSafeData.Hash(new { s = s.Fingerprint, u = up.Fingerprint, d = down?.Fingerprint }));
            if (fit.Status == ResultStatus.Valid)
                c.Findings.Add(new(Mechanisms.AbnormalSeepage, "FLOW", b.Section ?? Loc(s), [s.Code], fit.TrendPerYear > 0.1, s.Quality, c.Keys[b.MeasurementId],
                    $"{Loc(s)}: lưu lượng ở cùng cột nước thay đổi {fit.TrendPerYear * 100:0.#} %/năm", s.Last ?? now, id.ToString()));
        }

        // SP-06: chỉ số thoát nước
        foreach (var b in c.Cfg.Instruments.Where(b => b.Role == DamRoles.DrainPiezometer))
        {
            var s = c.Series[b.MeasurementId];
            if (up is null || down is null || b.TipElevation is null)
            {
                await SaveAsync(c, DsModules.Drain, Loc(s), ResultStatus.InsufficientData, SeepageVersion, new { reason = "Cần mực nước thượng + hạ lưu và cao độ đầu đo hàng thoát nước" }, null, now, actor, ct);
                continue;
            }
            var rows = s.Points.Select(p => (p.T, up: Align.Nearest(up.Points, p.T, 1), dn: Align.Nearest(down.Points, p.T, 1), hd: b.TipElevation!.Value + p.V!.Value / HangSo.GammaW))
                .Where(x => x.up is not null && x.dn is not null).Select(x => (x.T, x.up!.Value, x.hd, x.dn!.Value)).ToList();
            var di = Seepage.DrainEffectiveness(rows);
            var id = await SaveAsync(c, DsModules.Drain, Loc(s), di.Status, SeepageVersion, new { point = Loc(s), di }, rows.FirstOrDefault().T, s.Last, actor, ct,
                DamSafeData.Hash(new { s = s.Fingerprint, u = up.Fingerprint, d = down.Fingerprint }));
            if (di.Status == ResultStatus.Valid)
                c.Findings.Add(new(Mechanisms.DrainageDegradation, "DRAIN", b.Section ?? Loc(s), [s.Code], di.Change < -0.1, s.Quality, c.Keys[b.MeasurementId],
                    $"{Loc(s)}: chỉ số giảm cột nước {di.Baseline:0.00} → {di.Recent:0.00} ở cùng mực nước hồ", s.Last ?? now, id.ToString()));
        }

        // SP-07: dị thường trên phần dư lưu lượng + áp lực (EWMA/CUSUM, điểm thay đổi) và SP-08 sàng lọc xói ngầm
        var field = await db.FieldLogs.AsNoTracking().Where(f => f.DamId == c.DamId && f.At >= now.AddDays(-14)).ToListAsync(ct);
        var flowRising = c.Findings.Where(f => f.SourceModule == "FLOW").Select(f => (bool?)f.Supports).DefaultIfEmpty(null).Max();
        var er = Seepage.ScreenInternalErosion(new(flowRising, null, c.Findings.Any(f => f.SourceModule == "HST" && f.Supports) ? true : null,
            field.Any(f => f.TurbidOrMaterial), field.Any(f => f.SinkholeOrWetSpot)));
        var eid = await SaveAsync(c, DsModules.Erosion, "*", ResultStatus.Valid, SeepageVersion, er, null, now, actor, ct);
        if (er.UrgentVerification || er.Supporting.Count > 0)
            c.Findings.Add(new(Mechanisms.InternalErosion, "FIELD", "Toàn đập", [], er.Evidence == EvidenceStatus.Supported, "ACCEPTED", "FIELD",
                string.Join("; ", er.Supporting), now, eid.ToString()));
        if (er.UrgentVerification)
            await events.RaiseAnalysisAsync(c.ProjectId, c.DamId, Mechanisms.InternalErosion, "Toàn đập", "FIELD:EROSION", 0,
                "Hiện trường ghi nhận nước thấm đục / mang vật liệu hoặc hố sụt – XÁC MINH KHẨN theo kế hoạch ứng phó đã duyệt (R07.2 SP-08).",
                JsonSerializer.SerializeToDocument(er, DamSafeConfig.Json), c.Cfg, ct, urgent: true);
    }

    // ============================================================ M03 nhiệt – cơ trên số đo
    private async Task ThermoAsync(Ctx c, string actor, CancellationToken ct)
    {
        var now = clock.GetUtcNow(); var air = Role(c, DamRoles.AirTemp);
        foreach (var b in c.Cfg.Instruments.Where(b => b.Role == DamRoles.Joint))
        {
            var s = c.Series[b.MeasurementId];
            var temp = b.PairedMeasurementId is { } pm && c.Series.TryGetValue(pm, out var ts) ? ts : air;
            var rows = temp is null ? [] : s.Points.Select(p => (p.T, w: p.V!.Value, t: Align.Nearest(temp.Points, p.T, 1))).Where(x => x.t is not null).Select(x => (x.T, x.w, x.t!.Value)).ToList();
            var j = temp is null ? null : ThermoMech.Joint(rows);
            var st = j?.Status ?? ResultStatus.InsufficientData;
            var id = await SaveAsync(c, DsModules.Joint, Loc(s), st, ThermoVersion,
                new { point = Loc(s), unit = s.Unit, temperature = temp?.Code, fit = j is null ? null : new { j.A, j.BTemp, j.CTimePerYear, j.Sigma, j.R2, j.RecentRatePerYear, j.ThermalAmplitude, j.Classification, j.Reason },
                    reason = temp is null ? "Thiếu nhiệt độ đồng thời (gán nhiệt kế ghép hoặc nhiệt độ không khí)" : null,
                    series = j is null ? null : rows.Select((r, i) => new { t = r.T, w = r.w, temp = r.Item3, res = j.Residual.Length > i ? j.Residual[i] : (double?)null }) },
                rows.FirstOrDefault().T, s.Last, actor, ct, DamSafeData.Hash(new { s.Fingerprint, t = temp?.Fingerprint }));
            if (j?.Status == ResultStatus.Valid)
                c.Findings.Add(new(Mechanisms.ThermalCracking, "JOINT", b.Section ?? Loc(s), [s.Code], j.Classification == "MO_DAN", s.Quality, c.Keys[b.MeasurementId],
                    j.Classification == "MO_DAN" ? $"{Loc(s)}: khe mở dần {j.CTimePerYear:0.###} {s.Unit}/năm sau khi tách nhiệt" : $"{Loc(s)}: khe dao động theo nhiệt, không mở dần", s.Last ?? now, id.ToString()));
        }
        // biến dạng: tách nhiệt / no-stress, ứng suất chỉ khi có mô hình vật liệu (TC-03)
        var strainRows = new List<object>();
        foreach (var b in c.Cfg.Instruments.Where(b => b.Role is DamRoles.Strain or DamRoles.Rebar))
        {
            var s = c.Series[b.MeasurementId]; if (s.Points.Count == 0) { strainRows.Add(new { point = Loc(s), status = ResultStatus.InsufficientData }); continue; }
            var mat = c.Cfg.Materials.FirstOrDefault(m => m.Zone == b.Zone);
            var ns = b.PairedMeasurementId is { } pm && c.Series.TryGetValue(pm, out var nss) && nss.Points.Count > 0 ? Align.Nearest(nss.Points, s.Points[^1].T, 1) : null;
            double dT = 0; // số đo strain đã bù nhiệt theo công thức hãng → ΔT chỉ dùng khi không có no-stress
            if (b.Role == DamRoles.Rebar)
            {
                var rs = ThermoMech.Rebar(s.Points[^1].V!.Value - (ns ?? 0), mat?.SteelEGpa ?? 0, mat?.YieldMpa);
                strainRows.Add(new { point = Loc(s), role = b.Role, strain = s.Points[^1].V, stressMpa = rs.SigmaMpa, rs.Status, rs.Reason, at = s.Points[^1].T });
            }
            else
            {
                var sp = ThermoMech.Split(s.Points[^1].V!.Value, dT, ns, mat is null ? null : new ThermoMech.Material(mat.Zone, mat.EGpa, mat.Poisson, mat.AlphaPerC, mat.CreepCoefficient, mat.YieldMpa, mat.Source));
                strainRows.Add(new { point = Loc(s), role = b.Role, sp.Total, sp.NoStress, sp.Mechanical, stressMpa = sp.Stress, status = sp.StressStatus, sp.Note, at = s.Points[^1].T });
            }
        }
        if (strainRows.Count > 0) await SaveAsync(c, DsModules.Thermal, "strain", ResultStatus.Valid, ThermoVersion, new { rows = strainRows }, null, now, actor, ct);
        // TC-01 trường nhiệt đo theo mặt cắt (nội suy có nhãn)
        foreach (var sec in c.Cfg.Sections)
        {
            var temps = c.Cfg.Instruments.Where(b => b.Role == DamRoles.ConcreteTemp && b.Section == sec.Code && b.X is not null && b.Y is not null)
                .Select(b => (b, s: c.Series[b.MeasurementId])).Where(x => x.s.Points.Count > 0).Select(x => (x.b.X!.Value, x.b.Y!.Value, x.s.Points[^1].V!.Value, Loc(x.s))).ToList();
            if (temps.Count == 0) continue;
            await SaveAsync(c, DsModules.Thermal, "field:" + sec.Code, temps.Count >= 3 ? ResultStatus.Valid : ResultStatus.Provisional, ThermoVersion,
                new { section = sec.Code, sensors = temps.Select(t => new { x = t.Item1, y = t.Item2, t = t.Item3, name = t.Item4 }), sourceType = SourceTypes.Interpolated,
                    note = "Trường nhiệt nội suy từ số đo – không suy trường nhiệt 3D chắc chắn từ vài cảm biến (R07.3 TC-01)" }, null, now, actor, ct);
        }
    }

    // ============================================================ M04 ổn định
    private async Task StabilityAsync(Ctx c, string actor, CancellationToken ct)
    {
        var now = clock.GetUtcNow(); var up = Role(c, DamRoles.ReservoirUp); var down = Role(c, DamRoles.ReservoirDown);
        foreach (var sec in c.Cfg.Sections)
        {
            var section = new Stability.Section([.. sec.Polygon.Select(p => (p[0], p[1]))], sec.ConcreteUnitWeight);
            var upl = c.Runs.LastOrDefault(r => r.Module == DsModules.Uplift && r.Subject == sec.Code);
            List<(double X, double U)>? measured = null;
            if (upl is not null)
            {
                var row = await db.DsRuns.AsNoTracking().FirstAsync(r => r.RunId == upl.RunId, ct);
                if (row.Result.RootElement.TryGetProperty("measured", out var me) && me.ValueKind == JsonValueKind.Object && me.TryGetProperty("points", out var pts))
                    measured = [.. pts.EnumerateArray().Select(p => (p.GetProperty("item1").GetDouble(), p.GetProperty("item2").GetDouble()))];
            }
            var cases = sec.LoadCases.Count > 0 ? sec.LoadCases : [new SectionLoadCase("HIEN_TAI", "Mực nước hiện tại", "USUAL", null, null, true, null, 0, 0, null, null)];
            foreach (var lc in cases)
            {
                double? hu = lc.UseCurrentLevels ? up?.Points[^1].V - sec.BaseElevation : lc.HeadUp;
                double? hd = lc.UseCurrentLevels ? (down?.Points[^1].V - sec.BaseElevation) ?? 0 : lc.HeadDown ?? 0;
                if (hu is null)
                {
                    await SaveAsync(c, DsModules.Stability, $"{sec.Code}/{lc.Code}", ResultStatus.InsufficientData, StabilityVersion, new { reason = "Thiếu mực nước thượng lưu" }, null, now, actor, ct);
                    continue;
                }
                var useMeasured = lc.UseCurrentLevels && measured is not null;
                var r = Stability.GravitySection(section, new Stability.LoadCase(lc.Code, lc.Name, Math.Max(0, hu.Value), Math.Max(0, hd ?? 0),
                    sec.CohesionKpa ?? double.NaN, sec.FrictionDeg ?? double.NaN, sec.DrainX, lc.DrainEfficiencyOverride ?? sec.DrainEfficiency,
                    useMeasured ? measured : null, lc.SiltHeight, sec.SiltEquivalentFluid, lc.Kh, lc.RequiredSlidingFs ?? double.NaN), c.Cfg.DamType);
                var id = await SaveAsync(c, DsModules.Stability, $"{sec.Code}/{lc.Code}", r.Status, StabilityVersion,
                    new { section = sec.Code, loadCase = lc, headUp = hu, headDown = hd, upliftSource = useMeasured ? "MEASURED" : "DESIGN", strengthSource = sec.StrengthSource, result = r },
                    null, now, actor, ct);
                if (r.Status == ResultStatus.Valid && r.MeetsRequirement is { } ok)
                    c.Findings.Add(new(Mechanisms.Sliding, "STABILITY", sec.Code, [], !ok, "ACCEPTED", $"STAB-{sec.Code}",
                        $"Mặt cắt {sec.Code}, {lc.Name}: hệ số trượt {r.SlidingFs:0.00} {(ok ? "≥" : "<")} yêu cầu {r.RequiredSlidingFs:0.00} của dự án", now, id.ToString()));
                if (r.Status == ResultStatus.Valid && r.CrackLength > 0)
                    c.Findings.Add(new(Mechanisms.BaseContactLoss, "STABILITY", sec.Code, [], true, "ACCEPTED", $"STAB-{sec.Code}",
                        $"Mặt cắt {sec.Code}, {lc.Name}: hợp lực ngoài lõi – đáy nứt {r.CrackLength:0.0} m", now, id.ToString()));
            }
        }
    }

    // ============================================================ FEM mặt cắt (Q10)
    private async Task SectionFemAsync(Ctx c, string actor, CancellationToken ct)
    {
        var now = clock.GetUtcNow(); var up = Role(c, DamRoles.ReservoirUp); var down = Role(c, DamRoles.ReservoirDown);
        foreach (var sec in c.Cfg.Sections.Where(s => s.EGpa is > 0 && s.Poisson is > 0 and < 0.5))
        {
            var poly = sec.Polygon.Select(p => (p[0], p[1])).ToList();
            Mesh2D mesh;
            try { mesh = Mesh2D.Build(poly, Math.Max(0.25, sec.MeshSize)); }
            catch (ArgumentException ex) { await SaveAsync(c, DsModules.SectionFem, sec.Code, ResultStatus.ModelInvalid, FemVersion, new { reason = ex.Message }, null, now, actor, ct); continue; }
            var temps = c.Cfg.Instruments.Where(b => b.Role == DamRoles.ConcreteTemp && b.Section == sec.Code && b.X is not null && b.Y is not null)
                .Select(b => c.Series[b.MeasurementId] is { Points.Count: > 0 } s ? (b.X!.Value, b.Y!.Value, s.Points[^1].V!.Value) : ((double, double, double)?)null).Where(x => x is not null).Select(x => x!.Value).ToList();
            double[]? dT = null; string thermal;
            if (temps.Count > 0 && sec.FoundationTemp is { } tref && sec.AlphaPerC is > 0)
            {
                dT = [.. Enumerable.Range(0, mesh.Nodes).Select(i => (ThermoMech.Idw(temps, mesh.X[i], mesh.Y[i]) ?? tref) - tref)];
                thermal = $"ΔT nội suy từ {temps.Count} nhiệt kế so với nhiệt độ tham chiếu {tref:0.#} °C (INTERPOLATED)";
            }
            else thermal = "Không xét nhiệt (thiếu nhiệt kế có tọa độ hoặc nhiệt độ tham chiếu / α)";
            var wu = up?.Points[^1].V - sec.BaseElevation; var wd = down?.Points[^1].V - sec.BaseElevation;
            var r = Section2D.ThermoElastic(mesh, new(sec.EGpa!.Value * 1e9, sec.Poisson!.Value, sec.AlphaPerC ?? 0, sec.ConcreteUnitWeight * 1000), dT, wu, wd, true);
            var maxT = r.S1.Length > 0 ? r.S1.Max() : double.NaN; var minC = r.S3.Length > 0 ? r.S3.Min() : double.NaN;
            var id = await SaveAsync(c, DsModules.SectionFem, sec.Code, r.Status, FemVersion,
                new { section = sec.Code, nodes = mesh.Nodes, elements = mesh.Tri.Length, thermal, waterUp = wu, waterDown = wd, r.Status, r.Reason, solver = r.Info,
                    maxPrincipalTensionMPa = maxT / 1e6, maxPrincipalCompressionMPa = minC / 1e6,
                    mesh = new { x = mesh.X, y = mesh.Y, tri = mesh.Tri }, s1 = r.S1.Select(v => Math.Round(v / 1e6, 4)), s3 = r.S3.Select(v => Math.Round(v / 1e6, 4)),
                    ux = r.Ux.Select(v => Math.Round(v * 1000, 4)), uy = r.Uy.Select(v => Math.Round(v * 1000, 4)),
                    note = "FEM 2D biến dạng phẳng, đáy ngàm (nền cứng) – hỗ trợ đánh giá, không thay thẩm định thiết kế." },
                null, now, actor, ct);
            if (r.Status == ResultStatus.Valid && dT is not null)
                c.Findings.Add(new(Mechanisms.ThermalCracking, "THERMAL", sec.Code, [], maxT > 0 && sec.EGpa > 0 && maxT / 1e6 > 1.5, "ACCEPTED", $"FEM-{sec.Code}",
                    $"Mặt cắt {sec.Code}: ứng suất kéo chính lớn nhất (mô hình) {maxT / 1e6:0.00} MPa", now, id.ToString()));
        }
    }

    // ============================================================ đập vòm 3D + khối nêm vai
    private async Task ArchAsync(Ctx c, string actor, CancellationToken ct)
    {
        if (c.Cfg.Arch is not { } a) return;
        var now = clock.GetUtcNow(); var up = Role(c, DamRoles.ReservoirUp);
        var temps = c.Cfg.Instruments.Where(b => b.Role == DamRoles.ConcreteTemp).Select(b => c.Series[b.MeasurementId]).Where(s => s.Points.Count > 0).Select(s => s.Points[^1].V!.Value).ToList();
        var wl = up is null ? 0 : Math.Max(0, up.Points[^1].V!.Value - a.BaseElevation);
        // TL-10: hai cấp lưới; chênh > 10 % → REVIEW_REQUIRED (không phát hành như VALID)
        var ck = ArchDam.SolveChecked(new(a.ExtradosRadius, a.HalfAngleDeg, a.Height, a.ThicknessBase, a.ThicknessCrest), new(a.EGpa * 1e9, a.Poisson, a.UnitWeight * 1000, a.AlphaPerC),
            wl, 0, true);
        var r = ck.Fine;
        var id = await SaveAsync(c, DsModules.Arch3D, "vom", r.Status, FemVersion,
            new { waterDepth = wl, crownRadialMm = r.CrownRadialDisplacementM * 1000, crownTopRadialMm = r.CrownTopRadialM * 1000, hoopCompressionMPa = r.MaxHoopCompressionPa / 1e6,
                hoopTensionMPa = r.MaxHoopTensionPa / 1e6, verticalTensionMPa = r.MaxVerticalTensionPa / 1e6, leftThrustKN = Kn(r.LeftAbutmentThrustN), rightThrustKN = Kn(r.RightAbutmentThrustN),
                r.Status, r.Reason, solver = r.Info, meshCheck = new { ck.Converged, ck.MaxRelative, ck.Diffs }, surface = new { points = r.Points, radialMm = r.RadialDisp.Select(v => v * 1000) },
                concreteTemps = temps.Count, note = "Nhiệt chưa đưa vào mô hình vòm (cần trường nhiệt 3D đã kiểm chứng – R07.3 TC-01)" },
            null, now, actor, ct);
        if (r.Status != ResultStatus.Valid) return;
        foreach (var w in a.Wedges)
        {
            var th = w.Side == "LEFT" ? r.LeftAbutmentThrustN : r.RightAbutmentThrustN;
            // lực đẩy vòm lên vai = −phản lực (N → kN, nhân bề dày tính toán của mô hình là toàn vòm)
            var f = (-th.X / 1000, -th.Y / 1000, -th.Z / 1000 - w.WeightKn);
            var wr = Stability.Wedge(f, (w.N1[0], w.N1[1], w.N1[2]), (w.N2[0], w.N2[1], w.N2[2]), w.A1, w.A2, w.C1, w.Phi1, w.C2, w.Phi2);
            var wid = await SaveAsync(c, DsModules.Wedge, w.Name, wr.Status, StabilityVersion, new { wedge = w, force = new[] { f.Item1, f.Item2, f.Item3 }, result = wr,
                meets = w.RequiredFs is { } q ? wr.Fs >= q : (bool?)null }, null, now, actor, ct);
            if (wr.Status == ResultStatus.Valid && w.RequiredFs is { } req)
                c.Findings.Add(new(Mechanisms.AbutmentInstability, "WEDGE", w.Name, [], wr.Fs < req, "ACCEPTED", "WEDGE-" + w.Name,
                    $"Khối nêm {w.Name}: FS {wr.Fs:0.00} {(wr.Fs >= req ? "≥" : "<")} yêu cầu {req:0.00}", now, wid.ToString()));
        }
        static double[] Kn((double X, double Y, double Z) v) => [v.X / 1000, v.Y / 1000, v.Z / 1000];
    }

    // ============================================================ bằng chứng theo cơ chế → sự kiện phân tích
    private async Task EvidenceAsync(Ctx c, string actor, CancellationToken ct)
    {
        var a = Evidence.Assess(c.Findings);
        var now = clock.GetUtcNow();
        await SaveAsync(c, DsModules.Evidence, "*", ResultStatus.Valid, EvidenceVersion, new { assessments = a, findings = c.Findings }, null, now, actor, ct);
        var raised = new List<string>();
        foreach (var x in a.Where(x => x.Status is EvidenceStatus.Supported))
            raised.Add((await events.RaiseAnalysisAsync(c.ProjectId, c.DamId, x.Mechanism, x.Location, $"EVIDENCE:{x.Mechanism}:{x.Location}", 0, x.PlainVi,
                JsonSerializer.SerializeToDocument(x, DamSafeConfig.Json), c.Cfg, ct)).DedupKey);
        foreach (var f in c.Findings.Where(f => f.Mechanism == Mechanisms.InstrumentFault).GroupBy(f => f.Location))
            raised.Add((await events.RaiseAnalysisAsync(c.ProjectId, c.DamId, Mechanisms.InstrumentFault, f.Key, $"DATA:{f.Key}", 0,
                f.First().Description + " – kiểm tra thiết bị / truyền tin. Không có số liệu KHÔNG có nghĩa là bình thường.",
                JsonSerializer.SerializeToDocument(f.ToList(), DamSafeConfig.Json), c.Cfg, ct, source: "DATA_LOSS")).DedupKey);
        // phát hiện không còn ở lượt này → điều kiện kết thúc (sự kiện vẫn mở chờ xử lý / đóng – R07.6 T08). Chạy một phần mô-đun: chỉ xét mất số liệu.
        await events.EndConditionsAsync(c.DamId, raised, c.Full, ct);
    }
}
