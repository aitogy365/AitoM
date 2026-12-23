using AitoGSM.Domain.DamSafe;
using AitoGSM.Domain.DamSafe.Fem;
using AitoGSM.Domain.Forecast;
using AitoGSM.Domain.Tools;
using AitoGSM.Infrastructure.BaoCao;

namespace AitoGSM.Api.Tools;

public static partial class ToolsEndpoints
{
    // ================================================================ 1. HST chuyển vị đập (lõi HST-2 của Dam Safe)
    public static DsOut SolveDsHst(DsHstIn r)
    {
        var rows = (r.Rows ?? []).Where(x => double.IsFinite(x.H) && double.IsFinite(x.Y)).OrderBy(x => x.T).ToList();
        if (rows.Count < 20) throw new ToolException(Lx.T($"Cần ít nhất 20 lần đo có cả mực nước H và giá trị chuyển vị; hiện có {rows.Count}.", $"At least 20 readings with both level H and displacement are needed; got {rows.Count}."));
        var u = string.IsNullOrWhiteSpace(r.Unit) ? "" : " " + r.Unit!.Trim();
        var disp = rows.Select(x => new ObsPoint(x.T, x.Y)).ToList(); var lvl = rows.Select(x => new ObsPoint(x.T, x.H)).ToList();
        var res = DamHst.Analyze(disp, lvl, null);
        var last = rows[^1];
        List<string[]> inputs =
        [
            [Lx.T("Số lần đo", "Readings"), $"{rows.Count} ({Dd(rows[0].T)} → {Dd(last.T)})"],
            [Lx.T("Mực nước hồ", "Reservoir level"), $"{Fm(rows.Min(x => x.H))} – {Fm(rows.Max(x => x.H))} m"],
            [Lx.T("Kịch bản dự báo", "Forecast scenario"), r.Scenario == "HOLD" ? Lx.T($"Giữ mực nước {Fm(r.HoldLevel ?? last.H)} m", $"Hold level {Fm(r.HoldLevel ?? last.H)} m")
                : Lx.T("Lặp lại diễn biến mực nước năm trước", "Repeat last year's level pattern")],
            [Lx.T("Thời hạn dự báo", "Forecast horizon"), $"{r.HorizonDays} {Lx.T("ngày", "days")}"],
        ];
        var kpis = new List<DsKpi>(); var summary = new List<string>(); var tables = new List<DsTable>(); var charts = new List<DsChart>(); var defs = new List<string>(); string? eq = null;
        var notes = new List<string>(res.Warnings);
        if (res.Reason is { } rs) notes.Insert(0, rs);
        tables.Add(new(Lx.T("Các mô hình ứng viên (chọn theo sai số ngoài mẫu, không theo R²)", "Candidate models (chosen by out-of-sample error, not R²)"),
            [Lx.T("Bậc H (p)", "H degree (p)"), Lx.T("Số điều hòa mùa (m)", "Seasonal harmonics (m)"), "ln(1+θ)", "RMSE", "MAE", Lx.T("RMSE đối chứng", "Baseline RMSE"), Lx.T("Độ phủ 90 %", "Coverage 90 %"), "VIF max", Lx.T("Loại vì", "Rejected because")],
            [.. res.Candidates.Select(c => new object?[] { (double)c.HDegree, (double)c.Harmonics, c.TimeLog ? Lx.T("có", "yes") : Lx.T("không", "no"), c.Rmse, c.Mae, c.BaselineRmse, c.Coverage90 * 100, c.MaxVif, c.Rejected ?? "" })],
            [0, 1, 3, 4, 5, 6, 7]));
        if (res.Selected is { } sel && res.Points.Count > 0)
        {
            var sb = new System.Text.StringBuilder("y = ");
            for (var i = 0; i < res.Coefficients.Count; i++)
            {
                var (name, val) = res.Coefficients[i]; var dot = name.IndexOf("· ", StringComparison.Ordinal); var term = dot >= 0 ? name[(dot + 2)..].Trim() : "";
                sb.Append(i == 0 ? Fm(val, 4) : Sg(val, 4)).Append(term.Length > 0 ? "·" + term : "");
            }
            eq = sb.ToString();
            defs.Add(Lx.T($"z = (Hmax − H)/(Hmax − Hmin), Hmin = {Fm(res.HMin)} m, Hmax = {Fm(res.HMax)} m – thành phần THỦY TĨNH (mực nước)", $"z = (Hmax − H)/(Hmax − Hmin), Hmin = {Fm(res.HMin)} m, Hmax = {Fm(res.HMax)} m – HYDROSTATIC component"));
            defs.Add(Lx.T("S = 2π·t/365,2425, t = số ngày tính liên tục từ 01/01/2000 (năm Gregory trung bình) – thành phần MÙA (nhiệt độ theo mùa)", "S = 2π·t/365.2425, t = days counted continuously from 2000-01-01 (mean Gregorian year) – SEASONAL component"));
            defs.Add(Lx.T($"θ = số ngày kể từ {Dd(res.From!.Value)} / 100 – thành phần THỜI GIAN (không hồi phục)", $"θ = days since {Dd(res.From!.Value)} / 100 – TIME (irreversible) component"));
            defs.Add(Lx.T($"Khoảng dự báo 90 %: hiệu chỉnh ngoài mẫu tới {Fm(res.ValidationHorizonDays, 0)} ngày, xa hơn thì nới rộng theo bất định tham số (xᵀQx, có hiệu chỉnh tự tương quan phần dư) – càng xa càng rộng",
                $"90 % forecast band: calibrated out of sample up to {Fm(res.ValidationHorizonDays, 0)} days, widened beyond that by parameter uncertainty (xᵀQx, corrected for residual autocorrelation) – wider at longer horizons"));
            var lp = res.Points[^1];
            var r2 = LinAlg.R2([.. res.Points.Select(p => p.Observed)], [.. res.Points.Select(p => p.Predicted)]);
            kpis.Add(new(Lx.T("Mô hình chọn", "Selected model"), $"p = {sel.HDegree}, m = {sel.Harmonics}{(sel.TimeLog ? ", ln(1+θ)" : "")}", "ok"));
            kpis.Add(new(Lx.T("Sai số ngoài mẫu / đối chứng", "Out-of-sample / baseline RMSE"), $"{Fm(sel.Rmse, 3)} / {Fm(sel.BaselineRmse, 3)}{u}", sel.Rmse < sel.BaselineRmse ? "ok" : "warn"));
            kpis.Add(new("σ · R²", $"{Fm(res.Sigma, 3)}{u} · {Fm(r2, 4)}"));
            kpis.Add(new(Lx.T("Xu thế không hồi phục", "Irreversible trend"), res.TrendPerYear is { } tr ? $"{Fm(tr, 3)}{u}/{Lx.T("năm", "year")}" : "—"));
            summary.Add(Lx.T($"Lần đo cuối {Dd(lp.T)}: đo {Fm(lp.Observed, 2)}{u}, mô hình {Fm(lp.Predicted, 2)}{u} (khoảng dự kiến {Fm(lp.Lower, 2)} – {Fm(lp.Upper, 2)}{u}) → {(lp.Flag ? "NGOÀI khoảng dự kiến – cần xác minh" : "trong khoảng dự kiến")}.",
                $"Last reading {Dd(lp.T)}: observed {Fm(lp.Observed, 2)}{u}, model {Fm(lp.Predicted, 2)}{u} (expected band {Fm(lp.Lower, 2)} – {Fm(lp.Upper, 2)}{u}) → {(lp.Flag ? "OUTSIDE the expected band – verify" : "within the expected band")}."));
            summary.Add(Lx.T($"Tách thành phần tại lần đo cuối: thủy tĩnh {Fm(lp.Hydro, 2)}{u}, mùa {Fm(lp.Season, 2)}{u}, thời gian {Fm(lp.Time, 2)}{u}.",
                $"Components at the last reading: hydrostatic {Fm(lp.Hydro, 2)}{u}, seasonal {Fm(lp.Season, 2)}{u}, time {Fm(lp.Time, 2)}{u}."));
            var flagged = res.Points.Count(p => p.Flag); var rec = res.Points.Where(p => p.T >= lp.T.AddDays(-30)).Count(p => p.Flag);
            summary.Add(Lx.T($"Số lần đo ngoài khoảng dự kiến: {flagged}/{res.Points.Count} (30 ngày gần nhất: {rec}).", $"Readings outside the expected band: {flagged}/{res.Points.Count} (last 30 days: {rec})."));
            if (res.TrendPerYear is { } tr2) summary.Add(Math.Abs(tr2) > 3 * res.Sigma
                ? Lx.T($"Xu thế không hồi phục {Fm(tr2, 3)}{u}/năm, lớn hơn 3σ – cần kỹ sư đánh giá (có thể là từ biến hoặc dấu hiệu bất thường).", $"Irreversible trend {Fm(tr2, 3)}{u}/year exceeds 3σ – engineering review needed.")
                : Lx.T($"Xu thế không hồi phục {Fm(tr2, 3)}{u}/năm, nhỏ so với nhiễu (≤ 3σ).", $"Irreversible trend {Fm(tr2, 3)}{u}/year is small relative to noise (≤ 3σ)."));
            summary.Add(sel.Rmse < sel.BaselineRmse
                ? Lx.T($"Độ tin cậy: sai số kiểm định ngoài mẫu {Fm(sel.Rmse, 3)}{u}, nhỏ hơn cách «giữ nguyên giá trị» ({Fm(sel.BaselineRmse, 3)}{u}).", $"Reliability: out-of-sample error {Fm(sel.Rmse, 3)}{u}, lower than ‘keep the value’ ({Fm(sel.BaselineRmse, 3)}{u}).")
                : Lx.T("Độ tin cậy: mô hình KHÔNG tốt hơn cách «giữ nguyên giá trị» – chỉ tham khảo.", "Reliability: the model is NOT better than ‘keep the value’ – reference only."));
            tables.Add(new(Lx.T("Hệ số mô hình", "Model coefficients"), [Lx.T("Số hạng", "Term"), Lx.T("Hệ số", "Coefficient")],
                [.. res.Coefficients.Select(c => new object?[] { c.Name, c.Value })], [1]));
            tables.Add(new(Lx.T("Bảng tách thành phần theo từng lần đo", "Component separation per reading"),
                [Lx.T("Ngày", "Date"), "H (m)", Lx.T("Đo", "Observed"), Lx.T("Mô hình", "Model"), Lx.T("Thủy tĩnh", "Hydrostatic"), Lx.T("Mùa", "Seasonal"), Lx.T("Thời gian", "Time"),
                 Lx.T("Phần dư", "Residual"), Lx.T("Cận dưới", "Lower"), Lx.T("Cận trên", "Upper"), Lx.T("Ngoài khoảng", "Outside")],
                [.. res.Points.Select(p => new object?[] { Dd(p.T), rows.FirstOrDefault(x => x.T == p.T)?.H, p.Observed, p.Predicted, p.Hydro, p.Season, p.Time, p.Residual, p.Lower, p.Upper, p.Flag ? "!" : "" })],
                [1, 2, 3, 4, 5, 6, 7, 8, 9]));
            // dự báo theo kịch bản mực nước
            var step = Math.Max(1, r.HorizonDays / 60);
            var times = Enumerable.Range(1, Math.Max(1, r.HorizonDays / step)).Select(k => last.T.AddDays(k * step)).ToList();
            double LevelAt(DateTimeOffset t)
            {
                if (r.Scenario == "HOLD") return r.HoldLevel ?? last.H;
                var back = t.AddDays(-365); var near = rows.MinBy(x => Math.Abs((x.T - back).TotalDays))!;
                return Math.Abs((near.T - back).TotalDays) <= 15 ? near.H : last.H;
            }
            var fc = DamHst.Forecast(res, disp, lvl, null, [.. times.Select(t => (t, LevelAt(t)))]);
            if (fc.Count > 0)
            {
                tables.Add(new(Lx.T("Dự báo theo kịch bản mực nước", "Forecast under the level scenario"), [Lx.T("Ngày", "Date"), "H (m)", Lx.T("Dự báo", "Forecast"), Lx.T("Cận dưới", "Lower"), Lx.T("Cận trên", "Upper"), Lx.T("Ghi chú", "Note")],
                    [.. fc.Select(p => new object?[] { Dd(p.T), p.H, p.Value, p.Lower, p.Upper, p.Status == ResultStatus.OutOfDomain ? Lx.T("ngoài miền mực nước đã đo", "outside the observed level range") : "" })], [1, 2, 3, 4]));
                foreach (var (d, vi, en) in new[] { (30, "Sau 1 tháng", "After 1 month"), (182, "Sau 6 tháng", "After 6 months"), (365, "Sau 1 năm", "After 1 year") })
                {
                    var p = fc.MinBy(x => Math.Abs((x.T - last.T).TotalDays - d))!;
                    if (Math.Abs((p.T - last.T).TotalDays - d) <= Math.Max(step, 3))
                        summary.Add(Lx.T($"{vi} ({Dd(p.T)}, H = {Fm(p.H)} m): dự báo {Fm(p.Value, 2)}{u} (khoảng {Fm(p.Lower, 2)} – {Fm(p.Upper, 2)}{u}).",
                            $"{en} ({Dd(p.T)}, H = {Fm(p.H)} m): forecast {Fm(p.Value, 2)}{u} (band {Fm(p.Lower, 2)} – {Fm(p.Upper, 2)}{u})."));
                }
            }
            charts.Add(new(Lx.T("Chuyển vị đo, mô hình HST và dự báo", "Observed displacement, HST model and forecast"), "time", "", Lx.T("Chuyển vị", "Displacement"), r.Unit ?? "",
            [
                new(Lx.T("Đo", "Observed"), [.. res.Points.Select(p => new[] { Ms(p.T), p.Observed })], false, true),
                new(Lx.T("Mô hình", "Model"), [.. res.Points.Select(p => new[] { Ms(p.T), p.Predicted })]),
                new(Lx.T("Cận dưới", "Lower"), [.. res.Points.Select(p => new[] { Ms(p.T), p.Lower }), .. fc.Select(p => new[] { Ms(p.T), p.Lower })], true),
                new(Lx.T("Cận trên", "Upper"), [.. res.Points.Select(p => new[] { Ms(p.T), p.Upper }), .. fc.Select(p => new[] { Ms(p.T), p.Upper })], true),
                new(Lx.T("Dự báo", "Forecast"), [.. fc.Select(p => new[] { Ms(p.T), p.Value })], true),
            ]));
            charts.Add(new(Lx.T("Các thành phần: thủy tĩnh – mùa – thời gian", "Components: hydrostatic – seasonal – time"), "time", "", Lx.T("Thành phần", "Component"), r.Unit ?? "",
            [
                new(Lx.T("Thủy tĩnh", "Hydrostatic"), [.. res.Points.Select(p => new[] { Ms(p.T), p.Hydro })]),
                new(Lx.T("Mùa", "Seasonal"), [.. res.Points.Select(p => new[] { Ms(p.T), p.Season })]),
                new(Lx.T("Thời gian", "Time"), [.. res.Points.Select(p => new[] { Ms(p.T), p.Time })]),
            ]));
            charts.Add(new(Lx.T("Phần dư (đo − mô hình)", "Residuals (observed − model)"), "time", "", Lx.T("Phần dư", "Residual"), r.Unit ?? "",
                [new(Lx.T("Phần dư", "Residual"), [.. res.Points.Select(p => new[] { Ms(p.T), p.Residual })], false, true)]));
        }
        notes.Add(Lx.T("Lõi HST-2 của Dam Safe (USACE EM 1110-2-4300 / ICOLD): chọn mô hình theo sai số kiểm định cuộn ngoài mẫu; hình ảnh và con số chỉ để hỗ trợ kỹ sư, không phải kết luận an toàn.",
            "Dam Safe HST-2 core: model chosen by rolling out-of-sample error; results support engineers and are not a safety conclusion."));
        return Out("ds-hst", Lx.T("Chuyển vị đập (HST) – lõi Dam Safe", "Dam displacement (HST) – Dam Safe core"), res.Status, inputs, kpis, eq, defs, summary, tables, charts, notes);
    }

    // ================================================================ 2. Thấm & đẩy nổi
    public static DsOut SolveDsSeep(DsSeepIn r)
    {
        var inputs = new List<string[]>(); var kpis = new List<DsKpi>(); var summary = new List<string>(); var tables = new List<DsTable>(); var charts = new List<DsChart>(); var notes = new List<string>(); var defs = new List<string>();
        string status = ResultStatus.Valid; string? eq = null;
        // --- cột nước từ piezometer
        var heads = new Dictionary<string, (double H, string? Zone)>(StringComparer.OrdinalIgnoreCase);
        if (r.Piezos is { Count: > 0 } pz)
        {
            inputs.Add([Lx.T("Đầu đo áp lực", "Piezometers"), pz.Count.ToString()]);
            var rows = new List<object?[]>();
            foreach (var p in pz)
            {
                var g = Seepage.GaugePressure(p.PressureKpa, p.Absolute, p.AtmKpa);
                var h = Seepage.Head(g.Value, p.TipElevation);
                if (h.Value is { } hv) heads[p.Code.Trim()] = (hv, p.Zone);
                rows.Add([p.Code, p.PressureKpa, g.Value, p.TipElevation, g.Value / Seepage.GammaW, h.Value, p.Zone ?? "", h.Reason ?? g.Reason ?? ""]);
            }
            tables.Add(new(Lx.T("Cột nước tổng từ áp lực đầu đo", "Total head from piezometer pressure"),
                [Lx.T("Đầu đo", "Piezometer"), Lx.T("Áp lực đo (kPa)", "Pressure (kPa)"), Lx.T("Áp lực dư (kPa)", "Gauge (kPa)"), Lx.T("Cao độ đầu đo z (m)", "Tip elevation z (m)"),
                 "u/γw (m)", Lx.T("Cột nước tổng h (m)", "Total head h (m)"), Lx.T("Vùng thủy lực", "Hydraulic zone"), Lx.T("Ghi chú", "Note")], rows, [1, 2, 3, 4, 5]));
            defs.Add(Lx.T($"h = z + u/γw (γw = {AitoGSM.Domain.HangSo.GammaW.ToString("0.###", System.Globalization.CultureInfo.GetCultureInfo("vi-VN"))} kN/m³); cảm biến áp suất tuyệt đối trừ áp suất khí quyển đồng thời", $"h = z + u/γw (γw = {AitoGSM.Domain.HangSo.GammaW.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)} kN/m³); absolute sensors minus simultaneous atmospheric pressure")); // WEB-11: theo hằng số chung
        }
        if (r.Pairs is { Count: > 0 } prs)
        {
            var rows = prs.Select(q =>
            {
                heads.TryGetValue(q.A.Trim(), out var a); heads.TryGetValue(q.B.Trim(), out var b);
                var gr = heads.ContainsKey(q.A.Trim()) && heads.ContainsKey(q.B.Trim()) ? Seepage.Gradient(a.H, b.H, q.LengthM, a.Zone, b.Zone) : Calc<double>.No(ResultStatus.InsufficientData, Lx.T("Thiếu cột nước của đầu đo", "Missing piezometer head"));
                return new object?[] { q.A, q.B, q.LengthM, heads.ContainsKey(q.A.Trim()) ? a.H : null, heads.ContainsKey(q.B.Trim()) ? b.H : null, gr.Value, gr.Reason ?? "" };
            }).ToList();
            tables.Add(new(Lx.T("Gradient thủy lực i = (h₁ − h₂)/L (chỉ cùng vùng thủy lực)", "Hydraulic gradient i = (h₁ − h₂)/L (same hydraulic zone only)"),
                [Lx.T("Đầu đo 1", "Piezometer 1"), Lx.T("Đầu đo 2", "Piezometer 2"), "L (m)", "h₁ (m)", "h₂ (m)", "i", Lx.T("Ghi chú", "Note")], rows, [2, 3, 4, 5]));
            var gmax = rows.Select(x => x[5] as double?).Where(x => x is not null).DefaultIfEmpty().Max();
            if (gmax is { } gm) { kpis.Add(new(Lx.T("Gradient lớn nhất", "Max gradient"), Fm(gm, 3))); summary.Add(Lx.T($"Gradient thủy lực lớn nhất i = {Fm(gm, 3)} – so với gradient cho phép của vật liệu nền/thân đập theo hồ sơ thiết kế.", $"Largest hydraulic gradient i = {Fm(gm, 3)} – compare with the design allowable gradient.")); }
        }
        // --- đẩy nổi đáy
        if (r.Uplift is { } up && up.BaseLength > 0)
        {
            var B = up.BaseLength; var pts = (up.Points ?? []).Select(p => (p.X, p.U)).ToList();
            if (up.FromPiezos && r.Piezos is { } pz2) foreach (var p in pz2.Where(p => p.X is not null)) { var g = Seepage.GaugePressure(p.PressureKpa, p.Absolute, p.AtmKpa); if (g.Value is { } gv) pts.Add((p.X!.Value, gv)); }
            var added = new List<string>();
            if (!pts.Any(p => Math.Abs(p.X) < 1e-9)) { pts.Add((0, Seepage.GammaW * Math.Max(0, up.HUp))); added.Add(Lx.T("gót thượng lưu u = γw·H₁", "heel u = γw·H₁")); }
            if (!pts.Any(p => Math.Abs(p.X - B) < 1e-9)) { pts.Add((B, Seepage.GammaW * Math.Max(0, up.HDown))); added.Add(Lx.T("mũi hạ lưu u = γw·H₂", "toe u = γw·H₂")); }
            pts = [.. pts.Where(p => p.X >= 0 && p.X <= B).OrderBy(p => p.X)];
            var meas = Seepage.UpliftHorizontal(pts, B);
            var design = Seepage.DesignUplift(B, up.HUp, up.HDown, up.DrainX, up.DrainEfficiency);
            var des = Seepage.UpliftHorizontal(design, B);
            inputs.Add([Lx.T("Đáy đập B / độ sâu nước H₁, H₂", "Base B / water depths H₁, H₂"), $"{Fm(B)} m / {Fm(up.HUp)} m, {Fm(up.HDown)} m"]);
            inputs.Add([Lx.T("Hàng thoát nước (x, hiệu quả E)", "Drain line (x, efficiency E)"), up.DrainX is { } dx ? $"x = {Fm(dx)} m, E = {Fm(up.DrainEfficiency * 100, 0)} %" : Lx.T("không có", "none")]);
            if (added.Count > 0) notes.Add(Lx.T("Đã thêm giá trị biên: ", "Boundary values added: ") + string.Join("; ", added) + ".");
            var ratio = des.U > 0 && double.IsFinite(meas.U) ? meas.U / des.U : double.NaN;
            kpis.Add(new(Lx.T("Đẩy nổi thực đo / thiết kế", "Measured / design uplift"), double.IsFinite(ratio) ? $"{Fm(ratio * 100, 0)} %" : "—", ratio > 1.1 ? "err" : ratio > 1 ? "warn" : "ok"));
            tables.Add(new(Lx.T("Tổng lực đẩy nổi trên đáy (trên 1 m dài đập)", "Total uplift force on the base (per metre of dam)"),
                [Lx.T("Phân bố", "Distribution"), "U (kN/m)", Lx.T("Mômen quanh gót M (kN·m/m)", "Moment about heel M (kN·m/m)"), Lx.T("Điểm đặt x_U (m)", "Point of action x_U (m)")],
                [[Lx.T("Thực đo (nội suy tuyến tính giữa các điểm)", "Measured (linear between points)"), meas.U, meas.M, meas.XU], [Lx.T("Thiết kế", "Design"), des.U, des.M, des.XU]], [1, 2, 3], meas.Reason));
            tables.Add(new(Lx.T("Áp lực đẩy nổi theo vị trí trên đáy", "Uplift pressure along the base"), ["x (m)", Lx.T("u thực đo (kPa)", "u measured (kPa)"), Lx.T("u thiết kế (kPa)", "u design (kPa)")],
                [.. pts.Select(p => new object?[] { p.X, p.U, Interp(design, p.X) })], [0, 1, 2]));
            eq = "U = ∫₀ᴮ u(x)·dx ;  M = ∫₀ᴮ u(x)·x·dx ;  x_U = M/U";
            defs.Add(Lx.T("Thiết kế: u tuyến tính từ γw·H₁ (gót) tới γw·H₂ (mũi); có hàng thoát nước tại x_d: cột nước tại x_d = H₂ + (1 − E)·(H tuyến tính − H₂)", "Design: linear u from γw·H₁ (heel) to γw·H₂ (toe); with drains at x_d: head at x_d = H₂ + (1 − E)·(linear H − H₂)"));
            if (double.IsFinite(ratio)) summary.Add(ratio > 1
                ? Lx.T($"Tổng đẩy nổi thực đo U = {Fm(meas.U, 0)} kN/m, LỚN HƠN thiết kế {Fm(des.U, 0)} kN/m ({Fm(ratio * 100, 0)} %) – kiểm tra hàng thoát nước / màn chống thấm và tính lại ổn định với đẩy nổi thực đo.",
                       $"Measured uplift U = {Fm(meas.U, 0)} kN/m EXCEEDS design {Fm(des.U, 0)} kN/m ({Fm(ratio * 100, 0)} %) – check drains / grout curtain and re-run stability with measured uplift.")
                : Lx.T($"Tổng đẩy nổi thực đo U = {Fm(meas.U, 0)} kN/m, bằng {Fm(ratio * 100, 0)} % thiết kế ({Fm(des.U, 0)} kN/m) – trong giả thiết thiết kế.",
                       $"Measured uplift U = {Fm(meas.U, 0)} kN/m is {Fm(ratio * 100, 0)} % of design ({Fm(des.U, 0)} kN/m) – within the design assumption."));
            charts.Add(new(Lx.T("Phân bố áp lực đẩy nổi trên đáy", "Uplift pressure distribution on the base"), "xy", Lx.T("Khoảng cách từ gót x (m)", "Distance from heel x (m)"), "u", "kPa",
                [new(Lx.T("Thực đo", "Measured"), [.. pts.Select(p => new[] { p.X, p.U })], false, true), new(Lx.T("Thiết kế", "Design"), [.. design.Select(p => new[] { p.X, p.U })], true)]));
        }
        // --- lưu lượng thấm chuẩn hóa
        if (r.Flow is { Count: > 0 } fl)
        {
            var ff = Seepage.NormalizeFlow([.. fl.Select(x => (x.T, x.Q, x.DeltaH))]);
            inputs.Add([Lx.T("Lần đo lưu lượng thấm", "Seepage flow readings"), fl.Count.ToString()]);
            if (ff.Status == ResultStatus.Valid)
            {
                var pct = (Math.Exp(ff.TrendPerYear) - 1) * 100;
                eq = (eq is null ? "" : eq + "   |   ") + $"Q = {Fm(ff.C, 4)}·ΔH^{Fm(ff.N, 3)}";
                defs.Add(Lx.T("Q – lưu lượng thấm; ΔH – chênh mực nước thượng – hạ lưu; khớp đồng thời ln Q = ln C + n·ln ΔH + β·t (t năm) – β là xu thế lưu lượng ở CÙNG cột nước, tách khỏi ảnh hưởng mực nước dâng dần; phần dư theo thời gian = thay đổi lưu lượng ở cùng cột nước", "Q – seepage flow; ΔH – head difference; joint fit ln Q = ln C + n·ln ΔH + β·t (t in years) – β is the flow trend at the SAME head, separated from a gradually rising reservoir; residual over time = flow change at the same head"));
                kpis.Add(new(Lx.T("Lưu lượng ở cùng cột nước", "Flow at the same head"), $"{(pct >= 0 ? "+" : "")}{Fm(pct, 1)} %/{Lx.T("năm", "year")}", Math.Abs(pct) > 10 ? "warn" : "ok"));
                summary.Add(Lx.T($"Quan hệ lưu lượng – cột nước Q = {Fm(ff.C, 4)}·ΔH^{Fm(ff.N, 3)} (R² = {Fm(ff.R2, 3)}, {ff.Count} lần đo). Ở cùng cột nước, lưu lượng thay đổi {(pct >= 0 ? "+" : "")}{Fm(pct, 1)} %/năm" + (pct > 10 ? " – TĂNG đáng kể, cần kiểm tra (xói ngầm, nứt, suy giảm màn chống thấm)." : "."),
                    $"Flow–head relation Q = {Fm(ff.C, 4)}·ΔH^{Fm(ff.N, 3)} (R² = {Fm(ff.R2, 3)}, {ff.Count} readings). At the same head the flow changes {(pct >= 0 ? "+" : "")}{Fm(pct, 1)} %/year" + (pct > 10 ? " – a significant INCREASE, inspect." : ".")));
                var ord = fl.Where(x => x.Q > 0 && x.DeltaH > 0).OrderBy(x => x.DeltaH).ToList();
                charts.Add(new(Lx.T("Lưu lượng thấm theo chênh cột nước", "Seepage flow versus head difference"), "xy", "ΔH (m)", "Q", "",
                    [new(Lx.T("Đo", "Measured"), [.. ord.Select(x => new[] { x.DeltaH, x.Q })], false, true), new(Lx.T("Q = C·ΔHⁿ", "Q = C·ΔHⁿ"), [.. ord.Select(x => new[] { x.DeltaH, ff.C * Math.Pow(x.DeltaH, ff.N) })])]));
                var fo = fl.Where(x => x.Q > 0 && x.DeltaH > 0).OrderBy(x => x.T).ToList();
                charts.Add(new(Lx.T("Lưu lượng chuẩn hóa về cùng cột nước (phần dư) theo thời gian", "Flow normalised to the same head (residual) over time"), "time", "", Lx.T("Phần dư ln Q", "ln Q residual"), "",
                    [new(Lx.T("Phần dư", "Residual"), [.. fo.Select((x, i) => new[] { Ms(x.T), i < ff.Residual.Length ? ff.Residual[i] : double.NaN })], false, true)]));
            }
            else notes.Add(Lx.T("Lưu lượng thấm: ", "Seepage flow: ") + ff.Reason);
        }
        // --- hiệu quả giếng giảm áp
        if (r.Drain is { Count: > 0 } dr)
        {
            var di = Seepage.DrainEffectiveness([.. dr.Select(x => (x.T, x.HUp, x.HDrain, x.HDown))]);
            inputs.Add([Lx.T("Lần đo hàng thoát nước", "Drain-line readings"), dr.Count.ToString()]);
            defs.Add(Lx.T("Chỉ số giảm cột nước R = (H_TL − H_drain)/(H_TL − H_HL): 1 = giảm hết, 0 = không giảm; so sánh giai đoạn đầu và 25 % gần nhất ở CÙNG mực nước hồ", "Head-reduction index R = (H_up − H_drain)/(H_up − H_down): 1 = full relief, 0 = none; early vs latest 25 % at the SAME reservoir level"));
            if (di.Status == ResultStatus.Valid)
            {
                kpis.Add(new(Lx.T("Chỉ số giảm cột nước", "Head-reduction index"), $"{Fm(di.Baseline, 2)} → {Fm(di.Recent, 2)}", di.Change < -0.1 ? "err" : di.Change < -0.05 ? "warn" : "ok"));
                summary.Add(Lx.T($"Hàng thoát nước: chỉ số giảm cột nước {Fm(di.Baseline, 2)} (giai đoạn đầu) → {Fm(di.Recent, 2)} (gần đây), thay đổi {Fm(di.Change, 2)}" + (di.Change < -0.1 ? " – SUY GIẢM rõ, cần kiểm tra tắc giếng / bùn lắng." : "."),
                    $"Drain line: head-reduction index {Fm(di.Baseline, 2)} (early) → {Fm(di.Recent, 2)} (recent), change {Fm(di.Change, 2)}" + (di.Change < -0.1 ? " – clear DEGRADATION, check clogged wells." : ".")));
            }
            else notes.Add(Lx.T("Hàng thoát nước: ", "Drain line: ") + di.Reason);
            var ok = dr.Where(x => x.HUp - x.HDown > 0.5).OrderBy(x => x.T).ToList();
            if (ok.Count > 0) charts.Add(new(Lx.T("Chỉ số giảm cột nước theo thời gian", "Head-reduction index over time"), "time", "", "R", "",
                [new("R", [.. ok.Select(x => new[] { Ms(x.T), (x.HUp - x.HDrain) / (x.HUp - x.HDown) })], false, true)]));
        }
        // --- sàng lọc xói ngầm
        if (r.Erosion is { } er)
        {
            var sc = Seepage.ScreenInternalErosion(new(er.FlowRising, er.GradientRising, er.Deformation, er.Turbid, er.Sinkhole));
            tables.Add(new(Lx.T("Sàng lọc dấu hiệu xói ngầm (logic cơ chế, không phải xác suất)", "Internal erosion screening (mechanism logic, not probability)"),
                [Lx.T("Nhóm", "Group"), Lx.T("Nội dung", "Item")],
                [.. sc.Supporting.Select(x => new object?[] { Lx.T("Ủng hộ", "Supporting"), x }), .. sc.Against.Select(x => new object?[] { Lx.T("Ngược chiều", "Against"), x }), .. sc.Gaps.Select(x => new object?[] { Lx.T("Còn thiếu", "Gap"), x })], []));
            summary.Add(sc.UrgentVerification
                ? Lx.T("XÓI NGẦM: hiện trường ghi nhận nước đục / vật liệu cuốn theo hoặc hố sụt / vùng ẩm mới → XÁC MINH KHẨN tại hiện trường, báo ngay lãnh đạo ca.", "INTERNAL EROSION: turbid water / transported material or sinkhole / new wet area observed → URGENT field verification.")
                : Lx.T($"Xói ngầm: {sc.Supporting.Count} dấu hiệu ủng hộ, {sc.Against.Count} ngược chiều, {sc.Gaps.Count} còn thiếu số liệu.", $"Internal erosion: {sc.Supporting.Count} supporting, {sc.Against.Count} against, {sc.Gaps.Count} gaps."));
            if (sc.UrgentVerification) status = ResultStatus.ReviewRequired;
        }
        // 03/12/2026: lưu lượng / hàng thoát nước chỉ tạo chỉ số + đồ thị (không có bảng) – xét theo mục đã nhập, không theo số bảng
        if (tables.Count == 0 && inputs.Count == 0) throw new ToolException(Lx.T("Chưa nhập số liệu nào (đầu đo, đẩy nổi, lưu lượng, hàng thoát nước hoặc xói ngầm).", "No data entered (piezometers, uplift, flow, drains or erosion)."));
        notes.Add(Lx.T("Lõi Thấm & đẩy nổi của Dam Safe (USBR Design of Small Dams, FERC Ch. 3, USACE EM 1110-2-2100): kết quả hỗ trợ kỹ sư, không phải kết luận an toàn.", "Dam Safe seepage & uplift core: results support engineers, not a safety conclusion."));
        return Out("ds-seepage", Lx.T("Thấm và áp lực đẩy nổi – lõi Dam Safe", "Seepage and uplift – Dam Safe core"), status, inputs, kpis, eq, defs, summary, tables, charts, notes);
    }

    private static double? Interp(IReadOnlyList<(double X, double U)> pts, double x)
    {
        for (var i = 0; i + 1 < pts.Count; i++)
            if (x >= pts[i].X - 1e-9 && x <= pts[i + 1].X + 1e-9) { var f = (x - pts[i].X) / Math.Max(1e-12, pts[i + 1].X - pts[i].X); return pts[i].U + f * (pts[i + 1].U - pts[i].U); }
        return null;
    }

    // ================================================================ 3. Ổn định đập trọng lực + khối nêm vai
    public static DsOut SolveDsStab(DsStabIn r)
    {
        var poly = (r.Polygon ?? []).Select(p => (p.X, p.Y)).ToList();
        if (poly.Count < 3) throw new ToolException(Lx.T("Nhập tọa độ các đỉnh mặt cắt (≥ 3 đỉnh, đáy trên y = 0, gót thượng lưu tại x = 0, ngược chiều kim đồng hồ).", "Enter the section vertices (≥ 3, base on y = 0, heel at x = 0, counter-clockwise)."));
        var (area, cx, cy) = Stability.Geometry(poly);
        if (area < 0) { poly.Reverse(); (area, cx, cy) = Stability.Geometry(poly); }
        var B = poly.Where(p => Math.Abs(p.Y) < 1e-9).Select(p => p.X).DefaultIfEmpty().Max();
        var Hd = poly.Max(p => p.Y);
        var sec = new Stability.Section(poly, r.UnitWeight);
        var cases = (r.Cases ?? []).Where(c => !string.IsNullOrWhiteSpace(c.Code)).ToList();
        if (cases.Count == 0) throw new ToolException(Lx.T("Nhập ít nhất một tổ hợp tải.", "Enter at least one load case."));
        var meas = r.MeasuredUplift is { Count: >= 2 } mu ? mu.Select(p => (p.X, p.U)).ToList() : null;
        var res = cases.Select(c => (c, Stability.GravitySection(sec, new Stability.LoadCase(c.Code, c.Name ?? c.Code, c.HUp, c.HDown, r.CohesionKpa, r.FrictionDeg, r.DrainX,
            c.DrainEfficiency ?? r.DrainEfficiency, c.UseMeasuredUplift ? meas : null, c.SiltHeight, c.SiltFluid, c.Kh, c.RequiredFs ?? double.NaN)))).ToList();
        List<string[]> inputs =
        [
            [Lx.T("Mặt cắt", "Section"), Lx.T($"{poly.Count} đỉnh; diện tích {Fm(area, 1)} m²; đáy B = {Fm(B)} m; cao H = {Fm(Hd)} m; trọng tâm ({Fm(cx)}; {Fm(cy)}) m", $"{poly.Count} vertices; area {Fm(area, 1)} m²; base B = {Fm(B)} m; height H = {Fm(Hd)} m; centroid ({Fm(cx)}; {Fm(cy)}) m")],
            [Lx.T("Trọng lượng riêng bê tông", "Concrete unit weight"), $"{Fm(r.UnitWeight, 1)} kN/m³"],
            [Lx.T("Sức kháng mặt trượt (đáy)", "Sliding plane strength (base)"), $"c = {Fm(r.CohesionKpa, 0)} kPa, φ = {Fm(r.FrictionDeg, 1)}°"],
            [Lx.T("Hàng thoát nước", "Drain line"), r.DrainX is { } dx ? $"x = {Fm(dx)} m, E = {Fm(r.DrainEfficiency * 100, 0)} %" : Lx.T("không có", "none")],
        ];
        var defs = new List<string>
        {
            Lx.T("Trượt (Mohr–Coulomb): FS = (c·L_nén + N′·tanφ)/ΣH, N′ = ΣV − U", "Sliding (Mohr–Coulomb): FS = (c·L_comp + N′·tanφ)/ΣH, N′ = ΣV − U"),
            Lx.T("Ứng suất đáy: σ = N′/B·(1 ± 6e/B) khi e ≤ B/6; e > B/6 → đáy nứt, tính lặp lại chiều dài vùng nén và đẩy nổi trong vết nứt", "Base stresses: σ = N′/B·(1 ± 6e/B) for e ≤ B/6; e > B/6 → cracked base, iterate compressed length and uplift in the crack"),
            Lx.T("e – độ lệch tâm hợp lực so với giữa đáy; lõi giữa = |e| ≤ B/6; lực tính trên 1 m dài đập (kN/m)", "e – eccentricity of the resultant from mid-base; middle third = |e| ≤ B/6; forces per metre (kN/m)"),
        };
        var tables = new List<DsTable>
        {
            new(Lx.T("Kết quả theo tổ hợp tải", "Results per load case"),
                [Lx.T("Tổ hợp", "Case"), Lx.T("H₁ / H₂ (m)", "H₁ / H₂ (m)"), "ΣH (kN/m)", "ΣV (kN/m)", "U (kN/m)", "N′ (kN/m)", Lx.T("FS trượt", "Sliding FS"), Lx.T("FS yêu cầu", "Required FS"), Lx.T("Đạt", "OK"),
                 "e (m)", Lx.T("Lõi giữa", "Middle third"), Lx.T("Nứt đáy (m)", "Base crack (m)"), Lx.T("σ gót (kPa)", "σ heel (kPa)"), Lx.T("σ mũi (kPa)", "σ toe (kPa)"), Lx.T("Hệ số lật", "Overturning ratio")],
                [.. res.Select(x => new object?[] { $"{x.c.Code} – {x.c.Name}", $"{Fm(x.c.HUp, 1)} / {Fm(x.c.HDown, 1)}", x.Item2.SumH, x.Item2.SumV, x.Item2.Uplift, x.Item2.NEffective, x.Item2.SlidingFs,
                    x.Item2.RequiredSlidingFs, x.Item2.MeetsRequirement is { } m ? (m ? Lx.T("Đạt", "Yes") : Lx.T("KHÔNG", "NO")) : "—", x.Item2.Eccentricity, x.Item2.InMiddleThird ? Lx.T("có", "yes") : Lx.T("không", "no"),
                    x.Item2.CrackLength, x.Item2.SigmaHeel, x.Item2.SigmaToe, x.Item2.OverturningRatio })], [2, 3, 4, 5, 6, 7, 9, 11, 12, 13, 14]),
        };
        foreach (var (c, rr) in res.Where(x => x.Item2.Forces.Count > 0))
            tables.Add(new(Lx.T($"Các lực – tổ hợp {c.Code}", $"Forces – case {c.Code}"), [Lx.T("Lực", "Force"), "Fx (kN/m)", "Fy (kN/m)", Lx.T("x đặt (m)", "x (m)"), Lx.T("y đặt (m)", "y (m)")],
                [.. rr.Forces.Select(f => new object?[] { f.Name, f.Fx, f.Fy, f.X, f.Y })], [1, 2, 3, 4]));
        var kpis = new List<DsKpi>(); var summary = new List<string>(); var notes = new List<string>();
        foreach (var (c, rr) in res)
        {
            if (rr.Status != ResultStatus.Valid) { notes.Add($"{c.Code}: {rr.Reason}"); continue; }
            var verdict = rr.MeetsRequirement is { } m ? (m ? Lx.T("ĐẠT yêu cầu", "MEETS the requirement") : Lx.T("KHÔNG ĐẠT yêu cầu", "does NOT meet the requirement")) : Lx.T("chưa nhập FS yêu cầu", "no required FS entered");
            summary.Add(Lx.T($"{c.Code} ({c.Name}): FS trượt = {Fm(rr.SlidingFs, 2)}" + (rr.RequiredSlidingFs is { } q ? $" so với yêu cầu {Fm(q, 2)} → {verdict}" : $" ({verdict})")
                    + $"; hợp lực cách mũi {Fm(rr.ResultantFromToe)} m, e = {Fm(rr.Eccentricity)} m ({(rr.InMiddleThird ? "trong lõi giữa" : "NGOÀI lõi giữa")}); σ gót {Fm(rr.SigmaHeel, 0)} kPa, σ mũi {Fm(rr.SigmaToe, 0)} kPa"
                    + (rr.CrackLength > 1e-6 ? $"; ĐÁY NỨT dài {Fm(rr.CrackLength)} m." : "."),
                $"{c.Code} ({c.Name}): sliding FS = {Fm(rr.SlidingFs, 2)}" + (rr.RequiredSlidingFs is { } q2 ? $" vs required {Fm(q2, 2)} → {verdict}" : $" ({verdict})")
                    + $"; resultant {Fm(rr.ResultantFromToe)} m from the toe, e = {Fm(rr.Eccentricity)} m ({(rr.InMiddleThird ? "within the middle third" : "OUTSIDE the middle third")}); σ heel {Fm(rr.SigmaHeel, 0)} kPa, σ toe {Fm(rr.SigmaToe, 0)} kPa"
                    + (rr.CrackLength > 1e-6 ? $"; CRACKED base {Fm(rr.CrackLength)} m." : ".")));
            notes.AddRange(rr.Notes.Select(n => $"{c.Code}: {n}"));
        }
        var valid = res.Where(x => x.Item2.Status == ResultStatus.Valid).ToList();
        if (valid.Count > 0)
        {
            var worst = valid.MinBy(x => x.Item2.SlidingFs);
            kpis.Add(new(Lx.T("FS trượt nhỏ nhất", "Lowest sliding FS"), $"{Fm(worst.Item2.SlidingFs, 2)} ({worst.c.Code})", worst.Item2.MeetsRequirement == false ? "err" : "ok"));
            kpis.Add(new(Lx.T("Tổ hợp không đạt", "Cases not met"), valid.Count(x => x.Item2.MeetsRequirement == false).ToString(), valid.Any(x => x.Item2.MeetsRequirement == false) ? "err" : "ok"));
            kpis.Add(new(Lx.T("Ứng suất gót nhỏ nhất", "Lowest heel stress"), $"{Fm(valid.Min(x => x.Item2.SigmaHeel), 0)} kPa", valid.Any(x => x.Item2.SigmaHeel < 0) ? "warn" : ""));
        }
        var charts = new List<DsChart>
        {
            new(Lx.T("Mặt cắt đập và mực nước", "Dam section and water levels"), "xy", "x (m)", "y (m)", "m",
            [
                new(Lx.T("Mặt cắt", "Section"), [.. poly.Append(poly[0]).Select(p => new[] { p.X, p.Y })]),
                .. cases.Select(c => new DsSeries($"{Lx.T("Mực nước TL", "Upstream level")} {c.Code}", [[-0.15 * B, c.HUp], [0, c.HUp]], true)),
                .. cases.Where(c => c.HDown > 0).Select(c => new DsSeries($"{Lx.T("Mực nước HL", "Downstream level")} {c.Code}", [[B, c.HDown], [1.15 * B, c.HDown]], true)),
            ], null, true),
        };
        string? eq = null;
        if (r.Wedge is { } w && w.F.Length == 3 && w.N1.Length == 3 && w.N2.Length == 3)
        {
            var wr = Stability.Wedge((w.F[0], w.F[1], w.F[2]), (w.N1[0], w.N1[1], w.N1[2]), (w.N2[0], w.N2[1], w.N2[2]), w.A1, w.A2, w.C1, w.Phi1, w.C2, w.Phi2);
            tables.Add(new(Lx.T("Khối nêm vai đập (Hoek – Bray, véc-tơ)", "Abutment wedge (Hoek – Bray vector method)"), [Lx.T("Đại lượng", "Quantity"), Lx.T("Giá trị", "Value")],
            [
                ["FS", wr.Fs], [Lx.T("Phản lực pháp tuyến mặt 1 N₁ (kN)", "Normal reaction plane 1 N₁ (kN)"), wr.N1], [Lx.T("Phản lực pháp tuyến mặt 2 N₂ (kN)", "Normal reaction plane 2 N₂ (kN)"), wr.N2],
                [Lx.T("Tiếp xúc mặt 1 / 2", "Contact plane 1 / 2"), $"{(wr.Contact1 ? Lx.T("có", "yes") : Lx.T("tách", "lifted"))} / {(wr.Contact2 ? Lx.T("có", "yes") : Lx.T("tách", "lifted"))}"],
                [Lx.T("FS yêu cầu", "Required FS"), w.RequiredFs], [Lx.T("Ghi chú", "Note"), wr.Reason ?? ""],
            ], [1]));
            kpis.Add(new(Lx.T("FS khối nêm vai", "Abutment wedge FS"), Fm(wr.Fs, 2), w.RequiredFs is { } wq && wr.Fs < wq ? "err" : "ok"));
            summary.Add(Lx.T($"Khối nêm vai: FS = {Fm(wr.Fs, 2)}" + (w.RequiredFs is { } q3 ? (wr.Fs >= q3 ? $" ≥ yêu cầu {Fm(q3, 2)} → ĐẠT." : $" < yêu cầu {Fm(q3, 2)} → KHÔNG ĐẠT.") : "."),
                $"Abutment wedge: FS = {Fm(wr.Fs, 2)}" + (w.RequiredFs is { } q4 ? (wr.Fs >= q4 ? $" ≥ required {Fm(q4, 2)} → OK." : $" < required {Fm(q4, 2)} → NOT OK.") : ".")));
        }
        notes.Add(Lx.T("Lõi Ổn định của Dam Safe (USACE EM 1110-2-2100, FERC Ch. 3, TCVN 9137:2012): sức kháng c, φ, hiệu quả thoát nước và FS yêu cầu phải lấy theo hồ sơ thiết kế của chính đập; kết quả hỗ trợ kỹ sư, không thay thẩm định.",
            "Dam Safe stability core: c, φ, drain efficiency and required FS must come from the dam's own design documents; results support engineers."));
        var status = valid.Count == 0 ? res[0].Item2.Status : valid.Any(x => x.Item2.MeetsRequirement == false) ? ResultStatus.ReviewRequired : ResultStatus.Valid;
        return Out("ds-stability", Lx.T("Ổn định đập bê tông trọng lực – lõi Dam Safe", "Concrete gravity dam stability – Dam Safe core"), status, inputs, kpis, eq, defs, summary, tables, charts, notes);
    }

    // ================================================================ 4. Khe & biến dạng nhiệt (+ phát hiện bất thường)
    public static DsOut SolveDsTherm(DsThermIn r)
    {
        var inputs = new List<string[]>(); var kpis = new List<DsKpi>(); var summary = new List<string>(); var tables = new List<DsTable>(); var charts = new List<DsChart>(); var notes = new List<string>(); var defs = new List<string>();
        string? eq = null; var status = ResultStatus.Valid;
        if (r.Joint is { Count: > 0 } jn)
        {
            var jf = ThermoMech.Joint([.. jn.Select(x => (x.T, x.W, x.Temp))]);
            inputs.Add([Lx.T("Lần đo khe (độ mở + nhiệt độ)", "Joint readings (opening + temperature)"), jn.Count.ToString()]);
            if (jf.Status is ResultStatus.Valid or ResultStatus.Provisional or ResultStatus.ReviewRequired)
            {
                eq = $"w = {Fm(jf.A, 3)}{Sg(jf.BTemp, 4)}·T{Sg(jf.CTimePerYear, 4)}·τ";
                defs.Add(Lx.T("w – độ mở khe (mm); T – nhiệt độ (°C); τ – thời gian (năm) kể từ lần đo đầu; b·T phần NHIỆT thuận nghịch, c·τ phần KHÔNG hồi phục", "w – joint opening (mm); T – temperature (°C); τ – time (years) since first reading; b·T reversible THERMAL part, c·τ IRREVERSIBLE part"));
                kpis.Add(new(Lx.T("Mở dần (không hồi phục)", "Irreversible opening"), $"{Fm(jf.CTimePerYear, 3)} mm/{Lx.T("năm", "year")}", jf.CTimePerYear > 2 * jf.Sigma ? "warn" : "ok"));
                kpis.Add(new(Lx.T("Biên độ do nhiệt", "Thermal amplitude"), $"{Fm(jf.ThermalAmplitude, 3)} mm"));
                summary.Add(Lx.T($"Khe: độ mở phụ thuộc nhiệt độ {Fm(jf.BTemp, 4)} mm/°C (biên độ nhiệt {Fm(jf.ThermalAmplitude, 3)} mm); sau khi tách nhiệt, xu thế không hồi phục {Fm(jf.CTimePerYear, 3)} mm/năm (gần đây {Fm(jf.RecentRatePerYear, 3)} mm/năm) → {JointClass(jf.Classification)}.",
                    $"Joint: temperature sensitivity {Fm(jf.BTemp, 4)} mm/°C (thermal amplitude {Fm(jf.ThermalAmplitude, 3)} mm); after removing temperature, irreversible trend {Fm(jf.CTimePerYear, 3)} mm/year (recent {Fm(jf.RecentRatePerYear, 3)}) → {JointClass(jf.Classification)}."));
                summary.Add(Lx.T($"Độ khớp: R² = {Fm(jf.R2, 3)}, σ = {Fm(jf.Sigma, 3)} mm. Khe thi công mở theo nhiệt là bình thường – chỉ đáng chú ý khi xu thế c có ý nghĩa thống kê (|c| > 2 sai số chuẩn) và độ mở tích lũy c × thời gian đo > 2σ.", $"Fit: R² = {Fm(jf.R2, 3)}, σ = {Fm(jf.Sigma, 3)} mm. Construction joints opening with temperature is normal – it matters only when the trend c is statistically significant (|c| > 2 standard errors) and the accumulated opening c × record length > 2σ."));
                var jo = jn.OrderBy(x => x.T).ToList(); var t0 = jo[0].T;
                charts.Add(new(Lx.T("Độ mở khe: đo, mô hình và phần nhiệt", "Joint opening: measured, model and thermal part"), "time", "", Lx.T("Độ mở", "Opening"), "mm",
                [
                    new(Lx.T("Đo", "Measured"), [.. jo.Select(x => new[] { Ms(x.T), x.W })], false, true),
                    new(Lx.T("Mô hình", "Model"), [.. jo.Select(x => new[] { Ms(x.T), jf.A + jf.BTemp * x.Temp + jf.CTimePerYear * (x.T - t0).TotalDays / 365.2425 })]),
                    new(Lx.T("Xu thế không hồi phục", "Irreversible trend"), [.. jo.Select(x => new[] { Ms(x.T), jf.A + jf.BTemp * jo.Average(z => z.Temp) + jf.CTimePerYear * (x.T - t0).TotalDays / 365.2425 })], true),
                ]));
            }
            else notes.Add(Lx.T("Khe: ", "Joint: ") + jf.Reason);
        }
        if (r.Strains is { Count: > 0 } st)
        {
            ThermoMech.Material? mat = r.EGpa is > 0 && r.Poisson is > 0 and < 0.5 && r.AlphaPerC is > 0 ? new("Tool", r.EGpa.Value, r.Poisson.Value, r.AlphaPerC.Value, r.Creep) : null;
            inputs.Add([Lx.T("Vật liệu", "Material"), mat is null ? Lx.T("chưa nhập (không tính ứng suất)", "not entered (no stress)") : $"E = {Fm(mat.EGpa, 1)} GPa, ν = {Fm(mat.Poisson, 2)}, α = {mat.AlphaPerC:0.0e+0}/°C" + (mat.CreepCoefficient is { } cr ? $", φ = {Fm(cr, 2)}" : "")]);
            var rows = st.Select(s =>
            {
                var sp = ThermoMech.Split(s.TotalMicro, s.DeltaT, s.NoStressMicro, mat);
                var rb = r.RebarEsGpa is { } es ? ThermoMech.Rebar(sp.Mechanical, es, r.RebarFyMpa) : null;
                return new object?[] { s.Code, s.TotalMicro, s.DeltaT, sp.Thermal, sp.NoStress, sp.Mechanical, sp.Stress, rb?.SigmaMpa, sp.Note ?? rb?.Reason ?? "" };
            }).ToList();
            tables.Add(new(Lx.T("Tách biến dạng và ứng suất", "Strain separation and stress"),
                [Lx.T("Cảm biến", "Gauge"), "ε tổng (με)", "ΔT (°C)", "ε nhiệt (με)", "ε no-stress (με)", "ε cơ học (με)", Lx.T("σ bê tông (MPa)", "σ concrete (MPa)"), Lx.T("σ cốt thép (MPa)", "σ rebar (MPa)"), Lx.T("Ghi chú", "Note")],
                rows, [1, 2, 3, 4, 5, 6, 7]));
            defs.Add(Lx.T("ε cơ học = ε tổng − ε no-stress (nếu có) hoặc − α·ΔT; σ = E/(1 + φ)·ε cơ học (chỉ khi đã nhập vật liệu); σ thép = Es·ε cơ học trong miền đàn hồi", "ε_mech = ε_total − ε_no-stress (if any) or − α·ΔT; σ = E/(1 + φ)·ε_mech (only with material); σ_steel = Es·ε_mech in the elastic range"));
            var smax = rows.Select(x => x[6] as double?).Where(x => x is not null).DefaultIfEmpty().Max();
            if (smax is { } sm) { kpis.Add(new(Lx.T("Ứng suất kéo lớn nhất", "Max tensile stress"), $"{Fm(sm, 2)} MPa", sm > 1.5 ? "warn" : "")); summary.Add(Lx.T($"Biến dạng: ứng suất bê tông lớn nhất {Fm(sm, 2)} MPa (dương = kéo) – so với cường độ kéo cho phép của bê tông.", $"Strain: largest concrete stress {Fm(sm, 2)} MPa (positive = tension) – compare with the allowable tensile strength.")); }
        }
        if (r.Series is { Count: > 0 } se)
        {
            var s = se.Where(x => double.IsFinite(x.V)).OrderBy(x => x.T).ToList();
            inputs.Add([Lx.T("Chuỗi kiểm tra bất thường", "Series for anomaly check"), $"{s.Count} {Lx.T("lần đo", "readings")}"]);
            if (s.Count >= 10)
            {
                var vals = s.Select(x => x.V).ToList();
                var med = vals.Select((_, i) => { var w = vals.Skip(Math.Max(0, i - 3)).Take(7).OrderBy(v => v).ToList(); return w[w.Count / 2]; }).ToList();
                var resid = vals.Zip(med, (a, b) => a - b).ToList();
                var z = Anomaly.Standardize(resid); var zz = z.Select(v => v ?? 0).ToList(); var ew = Anomaly.Ewma(zz);
                var stuck = Anomaly.Stuck(vals);
                // TL-04: bước nhảy dò trên nền mùa + xu thế (không chạy trên chuỗi thô – dao động mùa từng bị báo bước nhảy giả)
                var cp = Anomaly.ChangePointSeasonal([.. s.Select(x => ((x.T - s[0].T).TotalDays / 365.2425, x.V))]);
                var flagged = s.Select((x, i) => (x, i)).Where(q => Math.Abs(zz[q.i]) > 3.5 || ew[q.i]).ToList();
                tables.Add(new(Lx.T("Lần đo bất thường (z bền vững > 3,5 hoặc EWMA)", "Anomalous readings (robust z > 3.5 or EWMA)"), [Lx.T("Ngày", "Date"), Lx.T("Giá trị", "Value"), Lx.T("Trung vị trượt", "Rolling median"), "z", "EWMA"],
                    [.. flagged.Select(q => new object?[] { Dd(q.x.T), q.x.V, med[q.i], zz[q.i], ew[q.i] ? "!" : "" })], [1, 2, 3]));
                kpis.Add(new(Lx.T("Lần đo bất thường", "Anomalous readings"), $"{flagged.Count}/{s.Count}", flagged.Count > 0 ? "warn" : "ok"));
                summary.Add(Lx.T($"Bất thường: {flagged.Count} lần đo lệch khỏi trung vị trượt quá 3,5 độ lệch chuẩn bền vững hoặc vượt giới hạn EWMA."
                        + (stuck ? " Cảm biến có dấu hiệu ĐỨNG SỐ (giá trị lặp lại liên tục) – kiểm tra thiết bị." : "")
                        + (cp is { } c ? $" Có bước nhảy (điểm thay đổi) tại {Dd(s[c.Index].T)}, độ lệch {Fm(c.Shift, 3)} – kiểm tra thay cảm biến / đổi mốc / sự kiện." : ""),
                    $"Anomalies: {flagged.Count} readings deviate from the rolling median by more than 3.5 robust SD or exceed the EWMA limit."
                        + (stuck ? " The sensor appears STUCK – inspect." : "") + (cp is { } c2 ? $" Step change at {Dd(s[c2.Index].T)}, shift {Fm(c2.Shift, 3)}." : "")));
                charts.Add(new(Lx.T("Chuỗi kiểm tra bất thường", "Anomaly check series"), "time", "", Lx.T("Giá trị", "Value"), "",
                [
                    new(Lx.T("Đo", "Measured"), [.. s.Select(x => new[] { Ms(x.T), x.V })], false, true),
                    new(Lx.T("Trung vị trượt", "Rolling median"), [.. s.Select((x, i) => new[] { Ms(x.T), med[i] })]),
                    new(Lx.T("Bất thường", "Anomaly"), [.. flagged.Select(q => new[] { Ms(q.x.T), q.x.V })], false, true),
                ]));
                defs.Add(Lx.T("Bất thường: phần dư so với trung vị trượt 7 lần đo, chuẩn hóa bằng MAD (z bền vững); EWMA λ = 0,2, giới hạn 3σ; đứng số = giá trị lặp ≥ 12 lần; bước nhảy: hồi quy nền a + b·t + mùa năm (sin, cos) kèm biến giả bước nhảy, báo khi |t| ≥ 4", "Anomaly: residual from a 7-reading rolling median, scaled by MAD (robust z); EWMA λ = 0.2, 3σ limit; stuck = value repeated ≥ 12 times; step change: baseline a + b·t + annual season (sin, cos) regression with a step dummy, flagged when |t| ≥ 4"));
            }
            else notes.Add(Lx.T("Chuỗi bất thường: cần ≥ 10 lần đo.", "Anomaly series: at least 10 readings needed."));
        }
        if (inputs.Count == 0) throw new ToolException(Lx.T("Chưa nhập số liệu nào (khe, biến dạng hoặc chuỗi kiểm tra bất thường).", "No data entered (joint, strain or anomaly series)."));
        notes.Add(Lx.T("Lõi Khe & biến dạng nhiệt của Dam Safe (ACI 207.1R, ACI 209R, USACE EM 1110-2-2201): ứng suất chỉ tính khi có mô hình vật liệu do kỹ sư nhập; không dùng E·ε tổng làm ứng suất.", "Dam Safe joint & thermal strain core: stress only with an engineer-supplied material model; E·ε_total is never used as stress."));
        return Out("ds-thermal", Lx.T("Khe và biến dạng nhiệt – lõi Dam Safe", "Joints and thermal strain – Dam Safe core"), status, inputs, kpis, eq, defs, summary, tables, charts, notes);
    }

    /// <summary>Khóa đại lượng kiểm tra hội tụ lưới vòm 3D (TL-10) → chữ theo ngôn ngữ.</summary>
    private static string MeshKey(string key) => key switch
    {
        "crownTop" => Lx.T("u_r đỉnh vòm (mm)", "Crown top u_r (mm)"), "crownMid" => Lx.T("u_r giữa chiều cao (mm)", "Mid-height u_r (mm)"),
        "hoopCompression" => Lx.T("Nén vòng lớn nhất (MPa)", "Max hoop compression (MPa)"), "hoopTension" => Lx.T("Kéo vòng lớn nhất (MPa)", "Max hoop tension (MPa)"),
        "verticalTension" => Lx.T("Kéo đứng lớn nhất (MPa)", "Max vertical tension (MPa)"), _ => key,
    };

    /// <summary>Mã phân loại khe (lõi) → chữ theo ngôn ngữ.</summary>
    private static string JointClass(string code) => code switch
    {
        "MO_DAN" => Lx.T("MỞ DẦN (không hồi phục) – cần kỹ sư đánh giá", "PROGRESSIVE OPENING (irreversible) – engineering review needed"),
        "DONG_DAN" => Lx.T("khép dần", "progressive closing"), "KHE_NHIET_CHU_KY" => Lx.T("khe dao động theo nhiệt (chu kỳ, bình thường)", "thermal cyclic joint (normal)"),
        "ON_DINH" => Lx.T("ổn định", "stable"), "CHUA_DU_CHU_KY" => Lx.T("chưa đủ một chu kỳ năm để kết luận", "less than one annual cycle – no conclusion yet"), _ => code,
    };

    // ================================================================ 5. FEM mặt cắt 2D / đập vòm 3D
    public static DsOut SolveDsFem(DsFemIn r, int maxNodes)
    {
        var notes = new List<string>(); var kpis = new List<DsKpi>(); var summary = new List<string>(); var tables = new List<DsTable>(); var charts = new List<DsChart>(); var defs = new List<string>();
        if (!(r.EGpa > 0) || !(r.Poisson is > 0 and < 0.5) || !(r.UnitWeight > 0)) throw new ToolException(Lx.T("Nhập vật liệu: E (GPa) > 0, 0 < ν < 0,5, trọng lượng riêng > 0.", "Enter material: E (GPa) > 0, 0 < ν < 0.5, unit weight > 0."));
        if (r.Mode == "ARCH")
        {
            if (!(r.ExtradosRadius > 0 && r.HalfAngleDeg is > 0 and < 90 && r.Height > 0 && r.ThicknessBase > 0 && r.ThicknessCrest > 0))
                throw new ToolException(Lx.T("Nhập hình học vòm: bán kính mặt thượng lưu, nửa góc ở tâm (0–90°), chiều cao, bề dày chân và đỉnh.", "Enter arch geometry: extrados radius, half central angle (0–90°), height, base and crest thickness."));
            // TL-10: giải hai cấp lưới, kết quả = lưới mịn, báo chênh lệch; > 10 % → REVIEW_REQUIRED
            var ck = ArchDam.SolveChecked(new ArchDam.Geometry(r.ExtradosRadius, r.HalfAngleDeg, r.Height, r.ThicknessBase, r.ThicknessCrest), new ArchDam.Material(r.EGpa * 1e9, r.Poisson, r.UnitWeight * 1000, r.AlphaPerC),
                Math.Clamp(r.WaterDepth, 0, r.Height), r.DeltaT, r.SelfWeight);
            var a = ck.Fine; ArchDam.Mesh mc = ArchDam.CoarseMesh, mf = ArchDam.FineMesh;
            List<string[]> inputsA =
            [
                [Lx.T("Vòm", "Arch"), Lx.T($"R thượng lưu {Fm(r.ExtradosRadius, 1)} m, nửa góc {Fm(r.HalfAngleDeg, 1)}°, cao {Fm(r.Height, 1)} m, dày chân/đỉnh {Fm(r.ThicknessBase, 1)}/{Fm(r.ThicknessCrest, 1)} m",
                    $"extrados R {Fm(r.ExtradosRadius, 1)} m, half angle {Fm(r.HalfAngleDeg, 1)}°, height {Fm(r.Height, 1)} m, thickness base/crest {Fm(r.ThicknessBase, 1)}/{Fm(r.ThicknessCrest, 1)} m")],
                [Lx.T("Vật liệu", "Material"), $"E = {Fm(r.EGpa, 1)} GPa, ν = {Fm(r.Poisson, 2)}, γ = {Fm(r.UnitWeight, 1)} kN/m³, α = {r.AlphaPerC:0.0e+0}/°C"],
                [Lx.T("Tải", "Loads"), Lx.T($"nước sâu {Fm(r.WaterDepth, 1)} m, ΔT = {Fm(r.DeltaT, 1)} °C, trọng lượng bản thân {(r.SelfWeight ? "có" : "không")}", $"water depth {Fm(r.WaterDepth, 1)} m, ΔT = {Fm(r.DeltaT, 1)} °C, self-weight {(r.SelfWeight ? "yes" : "no")}")],
                [Lx.T("Lưới", "Mesh"), Lx.T($"phần tử khối 8 nút (mode không tương thích Wilson–Taylor), hai cấp: {mc.Arc} × {mc.Through} × {mc.Up} và {mf.Arc} × {mf.Through} × {mf.Up} (cung × chiều dày × tầng)",
                    $"8-node hexahedra (Wilson–Taylor incompatible modes), two levels: {mc.Arc} × {mc.Through} × {mc.Up} and {mf.Arc} × {mf.Through} × {mf.Up} (arc × through × lifts)")],
            ];
            if (a.Status is ResultStatus.Valid or ResultStatus.ReviewRequired)
            {
                kpis.Add(new(Lx.T("Chuyển vị hướng tâm đỉnh vòm (u_r)", "Crown radial displacement (u_r)"), $"{Fm(a.CrownTopRadialM * 1000, 2)} mm"));
                kpis.Add(new(Lx.T("Chênh lệch giữa hai cấp lưới", "Difference between mesh levels"), $"{Fm(ck.MaxRelative * 100, 1)} %", ck.Converged ? "ok" : "warn"));
                kpis.Add(new(Lx.T("Nén vòng lớn nhất", "Max hoop compression"), $"{Fm(a.MaxHoopCompressionPa / 1e6, 2)} MPa"));
                kpis.Add(new(Lx.T("Kéo vòng / kéo đứng lớn nhất", "Max hoop / vertical tension"), $"{Fm(a.MaxHoopTensionPa / 1e6, 2)} / {Fm(a.MaxVerticalTensionPa / 1e6, 2)} MPa", Math.Max(a.MaxHoopTensionPa, a.MaxVerticalTensionPa) / 1e6 > 1.5 ? "warn" : ""));
                summary.Add(Lx.T($"Đỉnh vòm (giữa nhịp) dịch chuyển {ArchDam.RadialDirection(a.CrownTopRadialM)} {Fm(Math.Abs(a.CrownTopRadialM) * 1000, 2)} mm (u_r = {Fm(a.CrownTopRadialM * 1000, 2)} mm); tại giữa chiều cao {ArchDam.RadialDirection(a.CrownRadialDisplacementM)} {Fm(Math.Abs(a.CrownRadialDisplacementM) * 1000, 2)} mm.",
                    $"Crown top (mid-span) moves {ArchDam.RadialDirection(a.CrownTopRadialM)} {Fm(Math.Abs(a.CrownTopRadialM) * 1000, 2)} mm (u_r = {Fm(a.CrownTopRadialM * 1000, 2)} mm); at mid-height {ArchDam.RadialDirection(a.CrownRadialDisplacementM)} {Fm(Math.Abs(a.CrownRadialDisplacementM) * 1000, 2)} mm."));
                summary.Add(ck.Converged
                    ? Lx.T($"Hội tụ lưới: chuyển vị và ứng suất thay đổi tối đa {Fm(ck.MaxRelative * 100, 1)} % giữa hai cấp lưới (≤ {Fm(ArchDam.MeshTolerance * 100, 0)} %).", $"Mesh convergence: displacements and stresses change by at most {Fm(ck.MaxRelative * 100, 1)} % between the two mesh levels (≤ {Fm(ArchDam.MeshTolerance * 100, 0)} %).")
                    : Lx.T($"CHƯA hội tụ lưới: kết quả thay đổi {Fm(ck.MaxRelative * 100, 1)} % giữa hai cấp lưới (> {Fm(ArchDam.MeshTolerance * 100, 0)} %) – cần kỹ sư xem xét trước khi dùng.", $"NOT mesh-converged: results change by {Fm(ck.MaxRelative * 100, 1)} % between the two mesh levels (> {Fm(ArchDam.MeshTolerance * 100, 0)} %) – engineering review needed."));
                summary.Add(Lx.T($"Ứng suất vòng: nén lớn nhất {Fm(a.MaxHoopCompressionPa / 1e6, 2)} MPa, kéo lớn nhất {Fm(a.MaxHoopTensionPa / 1e6, 2)} MPa; kéo đứng lớn nhất {Fm(a.MaxVerticalTensionPa / 1e6, 2)} MPa – so với cường độ cho phép của bê tông.",
                    $"Hoop stress: max compression {Fm(a.MaxHoopCompressionPa / 1e6, 2)} MPa, max tension {Fm(a.MaxHoopTensionPa / 1e6, 2)} MPa; max vertical tension {Fm(a.MaxVerticalTensionPa / 1e6, 2)} MPa – compare with allowable concrete strengths."));
                summary.Add(Lx.T($"Lực đẩy vòm lên vai trái ({Fm(a.LeftAbutmentThrustN.X / 1e3, 0)}; {Fm(a.LeftAbutmentThrustN.Y / 1e3, 0)}; {Fm(a.LeftAbutmentThrustN.Z / 1e3, 0)}) kN, vai phải ({Fm(a.RightAbutmentThrustN.X / 1e3, 0)}; {Fm(a.RightAbutmentThrustN.Y / 1e3, 0)}; {Fm(a.RightAbutmentThrustN.Z / 1e3, 0)}) kN – dùng cho kiểm tra khối nêm vai (thẻ Ổn định).",
                    $"Arch thrust on the left abutment ({Fm(a.LeftAbutmentThrustN.X / 1e3, 0)}; {Fm(a.LeftAbutmentThrustN.Y / 1e3, 0)}; {Fm(a.LeftAbutmentThrustN.Z / 1e3, 0)}) kN, right ({Fm(a.RightAbutmentThrustN.X / 1e3, 0)}; {Fm(a.RightAbutmentThrustN.Y / 1e3, 0)}; {Fm(a.RightAbutmentThrustN.Z / 1e3, 0)}) kN – use in the abutment wedge check."));
                tables.Add(new(Lx.T("Kiểm tra hội tụ lưới", "Mesh convergence check"), [Lx.T("Đại lượng", "Quantity"), Lx.T("Lưới thô", "Coarse mesh"), Lx.T("Lưới mịn", "Fine mesh"), Lx.T("Chênh lệch (%)", "Difference (%)")],
                    [.. ck.Diffs.Select(d => new object?[] { MeshKey(d.Key), d.Key.StartsWith("crown", StringComparison.Ordinal) ? d.Coarse * 1000 : d.Coarse / 1e6, d.Key.StartsWith("crown", StringComparison.Ordinal) ? d.Fine * 1000 : d.Fine / 1e6, d.Relative * 100 })], [1, 2, 3]));
                tables.Add(new(Lx.T("Chuyển vị hướng tâm mặt thượng lưu theo vị trí (u_r < 0: về hạ lưu)", "Radial displacement of the upstream face (u_r < 0: downstream)"), ["x (m)", "y (m)", "z (m)", Lx.T("u_r (mm)", "u_r (mm)")],
                    [.. a.Points.Select((p, i) => new object?[] { p[0], p[1], p[2], a.RadialDisp[i] * 1000 })], [0, 1, 2, 3]));
                tables.Add(new(Lx.T("Lời giải", "Solver"), [Lx.T("Số vòng lặp", "Iterations"), Lx.T("Phần dư tương đối", "Relative residual"), Lx.T("Hội tụ", "Converged")],
                    [[(double)a.Info.Iterations, a.Info.RelativeResidual, a.Info.Converged ? Lx.T("có", "yes") : Lx.T("KHÔNG", "NO")]], [0, 1]));
                defs.Add(Lx.T("u_r: chuyển vị hướng tâm, âm = về hạ lưu (phía tâm cong), dương = về thượng lưu; ứng suất dương = kéo, âm = nén", "u_r: radial displacement, negative = downstream (towards the centre of curvature), positive = upstream; stress positive = tension, negative = compression"));
                defs.Add(Lx.T($"Ứng suất vòng / đứng lớn nhất: trên mặt thượng và hạ lưu, tại lưới điểm chuẩn NGOÀI dải sát ngàm (vai {Fm(ArchDam.FixedBandFraction * r.HalfAngleDeg, 1)}°, đáy {Fm(ArchDam.FixedBandFraction * r.Height, 1)} m). Tại góc ngàm cứng ứng suất kỳ dị, tăng khi chia lưới mịn: đỉnh ở đó (nén vòng {Fm(a.BoundaryPeak.HoopCompressionPa / 1e6, 2)}, kéo đứng {Fm(a.BoundaryPeak.VerticalTensionPa / 1e6, 2)} MPa) chỉ để tham khảo.",
                    $"Max hoop / vertical stresses: on the upstream and downstream faces, at standard points OUTSIDE the band next to the fixed boundary (abutments {Fm(ArchDam.FixedBandFraction * r.HalfAngleDeg, 1)}°, base {Fm(ArchDam.FixedBandFraction * r.Height, 1)} m). At the rigid fixed corner the stress is singular and grows with mesh refinement: the peak there (hoop compression {Fm(a.BoundaryPeak.HoopCompressionPa / 1e6, 2)}, vertical tension {Fm(a.BoundaryPeak.VerticalTensionPa / 1e6, 2)} MPa) is for reference only."));
            }
            if (a.Status != ResultStatus.Valid) notes.Add(a.Reason ?? "");
            notes.Add(Lx.T("FEM vòm 3D (USACE EM 1110-2-2201, USBR Design of Arch Dams): móng ngàm cứng, đàn hồi tuyến tính – hỗ trợ đánh giá, không thay phân tích thiết kế (trial-load / FEM có nền đàn hồi).",
                "3D arch FEM: rigid fixed foundation, linear elastic – supports assessment, not a design analysis."));
            return Out("ds-fem", Lx.T("FEM đập vòm 3D – lõi Dam Safe", "3D arch dam FEM – Dam Safe core"), a.Status, inputsA, kpis, null, defs, summary, tables, charts, notes);
        }

        var poly = (r.Polygon ?? []).Select(p => (p.X, p.Y)).ToList();
        if (poly.Count < 3) throw new ToolException(Lx.T("Nhập tọa độ các đỉnh mặt cắt (≥ 3 đỉnh, đáy trên y = 0).", "Enter the section vertices (≥ 3, base on y = 0)."));
        if (Stability.Geometry(poly).Area < 0) poly.Reverse();
        var area = Stability.Geometry(poly).Area;
        var h = r.MeshSize > 0 ? r.MeshSize : Math.Sqrt(area / 400);
        var estNodes = area / (h * h * 0.433) / 2 + poly.Count;
        double? coarsened = null;
        if (estNodes > maxNodes) { coarsened = h; h = Math.Sqrt(area / ((maxNodes - poly.Count) * 2 * 0.433)) * 1.05; }
        Mesh2D mesh;
        try { mesh = Mesh2D.Build(poly, h); } catch (ArgumentException ex) { throw new ToolException(ex.Message); }
        if (coarsened is { } h0) notes.Add(Lx.T($"Bước lưới yêu cầu {Fm(h0, 3)} m cho khoảng {Fm(estNodes, 0)} nút – vượt mức kỹ thuật {maxNodes} nút nên đã nới thành {Fm(h, 3)} m ({mesh.Nodes} nút).",
            $"Requested mesh size {Fm(h0, 3)} m gives about {Fm(estNodes, 0)} nodes – above the technical limit of {maxNodes} nodes, so it was enlarged to {Fm(h, 3)} m ({mesh.Nodes} nodes)."));
        if (mesh.Nodes > maxNodes) throw new ToolException(Lx.T($"Lưới {mesh.Nodes} nút vượt mức kỹ thuật ({maxNodes} nút) – tăng bước lưới.", $"Mesh of {mesh.Nodes} nodes exceeds the technical limit ({maxNodes} nodes) – increase the mesh size."));
        double[]? dT = null; string thermal;
        var temps = (r.Temps ?? []).Where(t => double.IsFinite(t.T)).Select(t => (t.X, t.Y, t.T)).ToList();
        if (temps.Count > 0 && r.TRef is { } tref && r.AlphaPerC > 0)
        {
            dT = [.. Enumerable.Range(0, mesh.Nodes).Select(i => (ThermoMech.Idw(temps, mesh.X[i], mesh.Y[i]) ?? tref) - tref)];
            thermal = Lx.T($"ΔT nội suy (IDW) từ {temps.Count} nhiệt kế so với nhiệt độ tham chiếu {Fm(tref, 1)} °C", $"ΔT interpolated (IDW) from {temps.Count} thermometers relative to {Fm(tref, 1)} °C");
        }
        else thermal = Lx.T("Không xét nhiệt (chưa nhập nhiệt kế có tọa độ và nhiệt độ tham chiếu)", "No thermal load (no thermometers with coordinates and reference temperature)");
        var res = Section2D.ThermoElastic(mesh, new(r.EGpa * 1e9, r.Poisson, r.AlphaPerC, r.UnitWeight * 1000), dT, r.WaterUp, r.WaterDown, r.Gravity);
        List<string[]> inputs =
        [
            [Lx.T("Mặt cắt / lưới", "Section / mesh"), Lx.T($"{poly.Count} đỉnh, diện tích {Fm(area, 1)} m²; lưới tam giác Delaunay bước {Fm(h, 2)} m: {mesh.Nodes} nút, {mesh.Tri.Length} phần tử", $"{poly.Count} vertices, area {Fm(area, 1)} m²; Delaunay triangles size {Fm(h, 2)} m: {mesh.Nodes} nodes, {mesh.Tri.Length} elements")],
            [Lx.T("Vật liệu", "Material"), $"E = {Fm(r.EGpa, 1)} GPa, ν = {Fm(r.Poisson, 2)}, α = {r.AlphaPerC:0.0e+0}/°C, γ = {Fm(r.UnitWeight, 1)} kN/m³"],
            [Lx.T("Tải", "Loads"), Lx.T($"nước TL {Fm(r.WaterUp, 1)} m, HL {Fm(r.WaterDown, 1)} m, trọng lượng bản thân {(r.Gravity ? "có" : "không")}; {thermal}", $"upstream water {Fm(r.WaterUp, 1)} m, downstream {Fm(r.WaterDown, 1)} m, self-weight {(r.Gravity ? "yes" : "no")}; {thermal}")],
        ];
        if (res.Status == ResultStatus.Valid)
        {
            // TL-01 (22/12/2026): ứng suất CST tính THEO PHẦN TỬ (S1.Length = số tam giác) – cực trị báo tại TRỌNG TÂM phần tử; đồ thị đáy dùng giá trị
            // làm trơn về nút (trung bình theo diện tích). Bản cũ đọc mảng phần tử bằng chỉ số nút → sai vị trí, sai dấu σy đáy, bỏ sót nửa số phần tử.
            var ne = mesh.Tri.Length;
            var i1 = Array.IndexOf(res.S1, res.S1.Max()); var i3 = Array.IndexOf(res.S3, res.S3.Min());
            var (x1, y1) = Section2D.Centroid(mesh, i1); var (x3, y3) = Section2D.Centroid(mesh, i3);
            var ud = Enumerable.Range(0, mesh.Nodes).Select(i => Math.Sqrt(res.Ux[i] * res.Ux[i] + res.Uy[i] * res.Uy[i])).ToArray(); var iu = Array.IndexOf(ud, ud.Max());
            kpis.Add(new(Lx.T("Ứng suất kéo chính lớn nhất σ₁", "Max principal tension σ₁"), $"{Fm(res.S1[i1] / 1e6, 2)} MPa", res.S1[i1] / 1e6 > 1.5 ? "warn" : ""));
            kpis.Add(new(Lx.T("Ứng suất nén chính lớn nhất σ₃", "Max principal compression σ₃"), $"{Fm(res.S3[i3] / 1e6, 2)} MPa"));
            kpis.Add(new(Lx.T("Chuyển vị lớn nhất", "Max displacement"), $"{Fm(ud[iu] * 1000, 2)} mm"));
            summary.Add(Lx.T($"Kéo chính lớn nhất σ₁ = {Fm(res.S1[i1] / 1e6, 2)} MPa tại phần tử có trọng tâm ({Fm(x1)}; {Fm(y1)}) m – so với cường độ kéo cho phép của bê tông (vùng kéo thường ở gót thượng lưu).",
                $"Max principal tension σ₁ = {Fm(res.S1[i1] / 1e6, 2)} MPa in the element centred at ({Fm(x1)}; {Fm(y1)}) m – compare with the allowable tensile strength (usually at the upstream heel)."));
            summary.Add(Lx.T($"Nén chính lớn nhất σ₃ = {Fm(res.S3[i3] / 1e6, 2)} MPa tại phần tử có trọng tâm ({Fm(x3)}; {Fm(y3)}) m.", $"Max principal compression σ₃ = {Fm(res.S3[i3] / 1e6, 2)} MPa in the element centred at ({Fm(x3)}; {Fm(y3)}) m."));
            summary.Add(Lx.T($"Chuyển vị lớn nhất {Fm(ud[iu] * 1000, 2)} mm tại nút ({Fm(mesh.X[iu])}; {Fm(mesh.Y[iu])}) m (thường ở đỉnh đập, về hạ lưu).", $"Max displacement {Fm(ud[iu] * 1000, 2)} mm at node ({Fm(mesh.X[iu])}; {Fm(mesh.Y[iu])}) m."));
            var syNode = Section2D.NodalAverage(mesh, res.Sy); // chỉ dùng cho đồ thị đáy
            var top = Enumerable.Range(0, ne).OrderByDescending(e => res.S1[e]).Take(10).Concat(Enumerable.Range(0, ne).OrderBy(e => res.S3[e]).Take(10)).Distinct().ToList();
            object?[] Row(int e)
            {
                var (cx, cy) = Section2D.Centroid(mesh, e); var t = mesh.Tri[e];
                return [(double)e, cx, cy, res.Sx[e] / 1e6, res.Sy[e] / 1e6, res.Txy[e] / 1e6, res.S1[e] / 1e6, res.S3[e] / 1e6,
                    t.Average(i => res.Ux[i]) * 1000, t.Average(i => res.Uy[i]) * 1000];
            }
            tables.Add(new(Lx.T("Các phần tử có ứng suất lớn nhất (10 kéo + 10 nén) – tọa độ trọng tâm", "Elements with the largest stresses (10 tension + 10 compression) – centroid coordinates"),
                [Lx.T("Phần tử", "Element"), "x (m)", "y (m)", "σx (MPa)", "σy (MPa)", "τxy (MPa)", "σ₁ (MPa)", "σ₃ (MPa)", "ux (mm)", "uy (mm)"],
                [.. top.Select(Row)], [0, 1, 2, 3, 4, 5, 6, 7, 8, 9]));
            var bx = Enumerable.Range(0, mesh.Nodes).Where(i => Math.Abs(mesh.Y[i]) < 1e-6).OrderBy(i => mesh.X[i]).ToList();
            if (bx.Count > 1) charts.Add(new(Lx.T("Ứng suất đứng σy dọc đáy đập (âm = nén)", "Vertical stress σy along the base (negative = compression)"), "xy", Lx.T("Khoảng cách từ gót x (m)", "Distance from heel x (m)"), "σy", "MPa",
                [new("σy", [.. bx.Select(i => new[] { mesh.X[i], syNode[i] / 1e6 })], false, true)],
                Lx.T("Giá trị tại nút = trung bình theo diện tích các phần tử quanh nút.", "Nodal value = area-weighted average of the surrounding elements.")));
            tables.Add(new(Lx.T("Lời giải", "Solver"), [Lx.T("Số vòng lặp", "Iterations"), Lx.T("Phần dư tương đối", "Relative residual"), Lx.T("Hội tụ", "Converged")],
                [[(double)res.Info.Iterations, res.Info.RelativeResidual, res.Info.Converged ? Lx.T("có", "yes") : Lx.T("KHÔNG", "NO")]], [0, 1]));
            defs.Add(Lx.T("Biến dạng phẳng, phần tử tam giác 3 nút (CST – ứng suất hằng trong phần tử), đáy ngàm (nền cứng); σ₁ ≥ σ₃ ứng suất chính trong mặt phẳng; dương = kéo", "Plane strain, 3-node triangles (CST – constant stress per element), fixed base (rigid foundation); principal stresses σ₁ ≥ σ₃; positive = tension"));
        }
        else notes.Add(res.Reason ?? "");
        notes.Add(Lx.T("FEM mặt cắt 2D: hỗ trợ đánh giá, không thay thẩm định thiết kế; nền cứng làm ứng suất gót lớn hơn thực tế.", "2D section FEM: supports assessment, not a design review; the rigid base overstates heel stresses."));
        return Out("ds-fem", Lx.T("FEM nhiệt – ứng suất mặt cắt 2D – lõi Dam Safe", "2D section thermal–stress FEM – Dam Safe core"), res.Status, inputs, kpis, null, defs, summary, tables, charts, notes)
            with { Mesh = res.Status == ResultStatus.Valid ? new DsMesh(mesh.X, mesh.Y, mesh.Tri, [.. res.S1.Select(v => double.IsFinite(v) ? Math.Round(v / 1e6, 4) : 0)], "σ₁", "MPa") : null };
    }
}
