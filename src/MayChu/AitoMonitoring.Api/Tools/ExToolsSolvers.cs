using AitoMonitoring.Domain.DamSafe;
using AitoMonitoring.Domain.Tools;
using AitoMonitoring.Infrastructure.BaoCao;

namespace AitoMonitoring.Api.Tools;

/// <summary>Bộ giải nhóm "Hố đào – tầng hầm" (03/12/2026) – mỗi hàm trả khuôn chung DsOut; công thức ghi theo số hiệu của tài liệu gốc.</summary>
public static partial class ToolsEndpoints
{
    private static string Src => Lx.T("Tài liệu gốc: luận án TS Trần Ngọc Đông (2014), ĐH Mỏ – Địa chất – quan trắc, phân tích biến dạng nền móng và tầng hầm nhà cao tầng.",
        "Source: PhD thesis of Tran Ngoc Dong (2014), Hanoi University of Mining and Geology – monitoring and deformation analysis of high-rise foundations and basements.");
    private static string Yn(bool b) => b ? Lx.T("có", "yes") : Lx.T("không", "no");
    private static string Ratio(double v) => double.IsFinite(v) && v != 0 ? $"{Fm(v * 1000, 3)}·10⁻³ (1/{Fm(1 / Math.Abs(v), 0)})" : "0";
    private static object? Nd(double? v) => v is { } x && double.IsFinite(x) ? x : null;

    private static string FText(ExFTest? f) => f is null ? Lx.T("không kiểm định (thiếu sai số đo của điểm)", "not tested (point errors missing)")
        : $"F = {Fm(f.F, 3)} {(f.Pass ? "≤" : ">")} F₀.₀₅({f.Df1}; {f.Df2}) = {Fm(f.FCrit, 3)}";

    // ================================================================ 1. Thiết kế quan trắc hố đào
    public static DsOut SolveExDesign(ExDesignIn r)
    {
        var z = ExDesign.Zone(r.WallDepth, r.Phi, r.ExcDepth, r.Width, r.Sw1, r.Sw2);
        var inputs = new List<string[]>
        {
            new[] { Lx.T("Độ sâu kết cấu tường chắn H", "Retaining wall depth H"), $"{Fm(r.WallDepth)} m" },
            new[] { Lx.T("Góc ma sát trong φ (bình quân gia quyền theo bề dày lớp)", "Friction angle φ (thickness-weighted)"), $"{Fm(r.Phi, 1)}°" },
            new[] { Lx.T("Độ sâu hố đào h₀", "Excavation depth h₀"), $"{Fm(r.ExcDepth)} m" },
            new[] { Lx.T("Bề rộng hố móng B_j", "Excavation width B_j"), r.Width is { } w ? $"{Fm(w)} m" : "—" },
            new[] { Lx.T("Tổn thất đất do chuyển dịch thân tường S_w1", "Soil loss from wall movement S_w1"), r.Sw1 is { } s1 ? $"{Fm(s1, 3)} m³/m" : "—" },
            new[] { "ε", Fm(r.Eps, 1) }, new[] { "k", Fm(r.K, 1) }, new[] { Lx.T("Cấp công trình hố đào (Bảng 4.2)", "Excavation grade (Table 4.2)"), r.Grade.ToString() },
        };
        var kpis = new List<DsKpi> { new(Lx.T("Phạm vi ảnh hưởng B₀", "Influence zone B₀"), $"{Fm(z.Bo)} m"), new(Lx.T("Phạm vi lún nghiêm trọng D_i", "Critical zone D_i"), $"{Fm(z.Di)} m") };
        if (z.Smax is { } sm) kpis.Add(new(Lx.T("Lún lớn nhất ước tính S_max", "Estimated max settlement S_max"), $"{Fm(sm * 1000, 1)} mm"));
        var summary = new List<string>
        {
            Lx.T($"Vùng đất quanh hố đào bị ảnh hưởng lún tới khoảng {Fm(z.Bo, 1)} m tính từ mép tường – bố trí mốc lún bề mặt và công trình lân cận trong phạm vi này (mặt cắt cách nhau 30–50 m).",
                $"Ground settlement around the excavation extends about {Fm(z.Bo, 1)} m from the wall – place surface and adjacent-building marks within this zone (sections 30–50 m apart)."),
            Lx.T($"Vùng lún nghiêm trọng nhất sau tường rộng khoảng {Fm(z.Di, 1)} m – nên dày mốc ở dải này.", $"The most severe settlement behind the wall spans about {Fm(z.Di, 1)} m – densify marks in this strip."),
        };
        if (z.Smax is { } smx) summary.Add(Lx.T($"Lún lớn nhất mặt đất ước tính {Fm(smx * 1000, 1)} mm; lún lệch lớn nhất trong D_i khoảng {Fm(z.Imax!.Value * 1000, 1)} mm.",
            $"Estimated maximum ground settlement {Fm(smx * 1000, 1)} mm; maximum differential settlement within D_i about {Fm(z.Imax!.Value * 1000, 1)} mm."));
        else summary.Add(Lx.T("Chưa nhập S_w1 (và B_j hoặc S_w2) nên chưa ước tính S_max, I_max.", "S_w1 (and B_j or S_w2) not given, so S_max and I_max are not estimated."));
        var tables = new List<DsTable>
        {
            new(Lx.T("Vùng ảnh hưởng quanh hố đào (2.1)–(2.5)", "Influence zone around the excavation (2.1)–(2.5)"), [Lx.T("Đại lượng", "Quantity"), Lx.T("Công thức", "Formula"), Lx.T("Giá trị", "Value"), Lx.T("Đơn vị", "Unit")],
            [
                ["B₀", "H·tg(45° − φ/2)", z.Bo, "m"],
                ["S_w2", "B_j·(0,5h₀ + 0,4h₀²)/300", Nd(z.Sw2), "m³/m"],
                ["V₀", "S_w1 + S_w2", Nd(z.Vo), "m³/m"],
                ["S_max", "V₀·tg(45° − φ/2)/h₀", Nd(z.Smax * 1000), "mm"],
                ["D_i", "h₀ / (√(2π)·tg(45° − φ/2))", z.Di, "m"],
                ["I_max", "1,53·V₀·tg²(45° − φ/2)/h₀", Nd(z.Imax * 1000), "mm"],
            ], [2]),
        };
        var acc = new List<object?[]>();
        if (r.PredSettle is { } ps)
        {
            var ms = ExDesign.RequiredAccuracy(ps, r.Eps); var lv = ExDesign.Leveling(ms, r.K);
            acc.Add([Lx.T("Độ lún", "Settlement"), ps, ms, lv.MTotal, lv.MBase, lv.MObs, Lx.T("TCVN 9360 cấp ", "TCVN 9360 grade ") + ExDesign.LevelingGrade(ms)]);
            kpis.Add(new(Lx.T("m_S yêu cầu", "Required m_S"), $"±{Fm(ms, 2)} mm"));
            summary.Add(Lx.T($"Với độ lún dự báo {Fm(ps, 1)} mm giữa hai chu kỳ: sai số đo lún cho phép ±{Fm(ms, 2)} mm (cấp {ExDesign.LevelingGrade(ms)}); lưới cơ sở ±{Fm(lv.MBase, 2)} mm, lưới quan trắc ±{Fm(lv.MObs, 2)} mm.",
                $"For a predicted {Fm(ps, 1)} mm between epochs: allowed settlement error ±{Fm(ms, 2)} mm (grade {ExDesign.LevelingGrade(ms)}); base network ±{Fm(lv.MBase, 2)} mm, observation network ±{Fm(lv.MObs, 2)} mm."));
        }
        if (r.PredDisp is { } pq)
        {
            var mq = ExDesign.RequiredAccuracy(pq, r.Eps); var hz = ExDesign.Horizontal(mq, r.K);
            acc.Add([Lx.T("Chuyển dịch ngang", "Horizontal displacement"), pq, mq, null, hz.MBase, hz.MObs, Lx.T("Bảng 3.1 cấp ", "Table 3.1 grade ") + ExDesign.HorizontalGrade(mq)]);
            kpis.Add(new(Lx.T("m_q yêu cầu", "Required m_q"), $"±{Fm(mq, 2)} mm"));
            summary.Add(Lx.T($"Với chuyển dịch ngang dự báo {Fm(pq, 1)} mm: sai số cho phép ±{Fm(mq, 2)} mm; lưới cơ sở ±{Fm(hz.MBase, 2)} mm, lưới quan trắc ±{Fm(hz.MObs, 2)} mm.",
                $"For a predicted horizontal displacement of {Fm(pq, 1)} mm: allowed error ±{Fm(mq, 2)} mm; base network ±{Fm(hz.MBase, 2)} mm, observation network ±{Fm(hz.MObs, 2)} mm."));
        }
        if (acc.Count > 0)
            tables.Add(new(Lx.T("Yêu cầu độ chính xác (2.6)–(2.10), (3.1)–(3.4)", "Accuracy requirements (2.6)–(2.10), (3.1)–(3.4)"),
                [Lx.T("Loại", "Type"), Lx.T("Giá trị dự báo giữa 2 chu kỳ (mm)", "Predicted between epochs (mm)"), Lx.T("m yêu cầu = |S|/(2ε) (mm)", "Required m = |S|/(2ε) (mm)"),
                 Lx.T("m tổng hợp các bậc (mm)", "Combined m (mm)"), Lx.T("m lưới cơ sở (mm)", "Base network m (mm)"), Lx.T("m lưới quan trắc (mm)", "Observation network m (mm)"), Lx.T("Cấp đo", "Grade")], acc, [1, 2, 3, 4, 5]));
        var ctl = new List<object?[]>(); var worst = "NORMAL";
        var names = new Dictionary<string, string> { ["TOP"] = Lx.T("Chuyển dịch đỉnh tường", "Wall top displacement"), ["BODY"] = Lx.T("Chuyển dịch lớn nhất thân tường", "Max wall body displacement"), ["GROUND"] = Lx.T("Lún lớn nhất mặt đất", "Max ground settlement") };
        var meas = new Dictionary<string, double?> { ["TOP"] = r.MeasTop, ["BODY"] = r.MeasBody, ["GROUND"] = r.MeasGround };
        foreach (var (key, mon, des) in ExDesign.ControlValues(r.Grade))
        {
            var mm = meas[key]; string? lvl = mm is { } v ? ExDesign.ControlLevel(v / 10, mon, des) : null;
            if (lvl == "STOP" || (lvl == "WARN" && worst == "NORMAL")) worst = lvl;
            ctl.Add([names[key], mon * 10, des * 10, Nd(mm), lvl switch { "STOP" => Lx.T("Đạt trị thiết kế – DỪNG thi công", "Design value reached – STOP"), "WARN" => Lx.T("Đạt trị giám sát – tăng gấp đôi tần suất", "Monitoring value reached – double the frequency"), "NORMAL" => Lx.T("Dưới trị giám sát", "Below monitoring value"), _ => "—" }]);
        }
        tables.Add(new(Lx.T($"Trị khống chế hố đào – công trình cấp {r.Grade} (Bảng 4.2)", $"Excavation control values – grade {r.Grade} (Table 4.2)"),
            [Lx.T("Đại lượng", "Quantity"), Lx.T("Trị giám sát khống chế (mm)", "Monitoring value (mm)"), Lx.T("Trị thiết kế (mm)", "Design value (mm)"), Lx.T("Số đo (mm)", "Measured (mm)"), Lx.T("Đánh giá", "Assessment")], ctl, [1, 2, 3],
            Lx.T("Khi thiết kế có chỉ định trị riêng thì dùng trị của thiết kế.", "Use the designer's values when specified.")));
        if (meas.Values.Any(v => v is not null))
        {
            summary.Add(worst switch
            {
                "STOP" => Lx.T("CÓ đại lượng đạt trị thiết kế: nhà thầu dừng ngay các hoạt động xây lắp, báo chủ đầu tư và triển khai biện pháp khẩn cấp.", "A quantity reached the design value: the contractor must stop work immediately, notify the owner and apply emergency measures."),
                "WARN" => Lx.T("Có đại lượng đạt trị giám sát (ngưỡng cảnh báo): tăng gấp đôi tần suất quan trắc để phát hiện kịp thời diễn biến.", "A quantity reached the monitoring (warning) value: double the monitoring frequency."),
                _ => Lx.T("Các số đo đều dưới trị giám sát – tiếp tục theo chu kỳ hiện hành.", "All measurements are below the monitoring values – continue the current schedule."),
            });
            kpis.Add(new(Lx.T("Kiểm soát Bảng 4.2", "Table 4.2 control"), worst == "STOP" ? Lx.T("DỪNG", "STOP") : worst == "WARN" ? Lx.T("CẢNH BÁO", "WARNING") : Lx.T("BÌNH THƯỜNG", "NORMAL"), worst == "STOP" ? "err" : worst == "WARN" ? "warn" : "ok"));
        }
        var notes = new List<string>
        {
            Lx.T("Công thức (2.1)–(2.5) là công thức ước tính kinh nghiệm – dùng khi thiết kế không chỉ định vùng cần quan trắc.", "Formulas (2.1)–(2.5) are empirical estimates – use them when the design does not define the monitoring zone."),
            Lx.T("Chu kỳ: lún và trồi đáy hố đo trước khi đào, sau khi đào xong và trước khi đổ bê tông móng; công trình chính đo sau mỗi sàn tầng hầm.", "Epochs: heave is measured before excavation, after excavation and before casting the raft; the main building after each basement slab."),
            Src,
        };
        return Out("ex-design", Lx.T("Thiết kế quan trắc hố đào", "Excavation monitoring design"), ResultStatus.Valid, inputs, kpis,
            $"B₀ = H·tg(45° − φ/2) = {Fm(z.Bo)} m;  D_i = h₀/(√(2π)·tg(45° − φ/2)) = {Fm(z.Di)} m", [Lx.T($"tg(45° − φ/2) = {Fm(z.TanFactor, 4)}", $"tan(45° − φ/2) = {Fm(z.TanFactor, 4)}")], summary, tables, [], notes);
    }

    // ================================================================ 2. Lún theo lớp – đĩa từ
    public static DsOut SolveExMagnet(ExMagIn r)
    {
        var refCode = string.IsNullOrWhiteSpace(r.RefCode) ? "REF" : r.RefCode!.Trim();
        var reads = (r.Reads ?? []).Where(x => !string.IsNullOrWhiteSpace(x.Point) && double.IsFinite(x.Dist)).Select(x => new ExMagRead(x.T, x.Point, x.Dist)).ToList();
        var top = (r.Top ?? []).Where(x => double.IsFinite(x.H)).GroupBy(x => x.T).ToDictionary(g => g.Key, g => g.Last().H);
        var res = ExMagnet.Compute(reads, top, r.Mode, r.H0, refCode);
        var stable = res.Mode == "STABLE";
        var last = res.Rows.Max(x => x.T);
        var lastRows = res.Rows.Where(x => x.T == last).OrderBy(x => x.Dist).ToList();
        var maxS = lastRows.MinBy(x => x.S);
        var inputs = new List<string[]>
        {
            new[] { Lx.T("Trường hợp", "Case"), stable ? Lx.T("Đáy ống neo vào lớp ổn định – mốc chuẩn đáy", "Casing bottom anchored in stable stratum – bottom reference") : Lx.T("Đáy ống không ổn định – lấy đỉnh ống (thủy chuẩn) làm chuẩn", "Unstable bottom – levelled casing top as reference") },
            new[] { Lx.T("Số kỳ đo", "Epochs"), res.Rows.Select(x => x.T).Distinct().Count().ToString() },
            new[] { Lx.T("Số bàn đo lún", "Settlement plates"), res.Rows.Select(x => x.Point).Distinct().Count().ToString() },
        };
        if (stable) inputs.Add([Lx.T("Mã mốc chuẩn đáy / độ cao H₀", "Bottom reference code / height H₀"), $"{refCode} / {Fm(r.H0, 3)} m"]);
        var kpis = new List<DsKpi> { new(Lx.T("Kỳ cuối", "Last epoch"), Dd(last)) };
        if (maxS is not null) kpis.Add(new(Lx.T("Lún lớn nhất (kỳ cuối)", "Max settlement (last epoch)"), $"{Fm(maxS.S, 1)} mm – {maxS.Point}"));
        var closure = res.Top.Where(x => x.Closure is not null).Select(x => x.Closure!.Value).ToList();
        if (closure.Count > 0) kpis.Add(new(Lx.T("Sai số khép đỉnh ống lớn nhất", "Max casing-top closure"), $"{Fm(closure.MaxBy(Math.Abs), 1)} mm", Math.Abs(closure.MaxBy(Math.Abs)) > 5 ? "warn" : ""));
        var summary = new List<string>();
        if (maxS is not null) summary.Add(Lx.T($"Kỳ {Dd(last)}: bàn {maxS.Point} (sâu {Fm(maxS.Dist, 2)} m dưới đỉnh ống) lún nhiều nhất {Fm(maxS.S, 1)} mm so với kỳ đầu.", $"Epoch {Dd(last)}: plate {maxS.Point} ({Fm(maxS.Dist, 2)} m below the top) settled most, {Fm(maxS.S, 1)} mm since the first epoch."));
        if (stable && closure.Count > 0) summary.Add(Lx.T("Độ lún đỉnh ống đo bằng thủy chuẩn được coi là đúng; sai số khép với đĩa từ được phân phối cho các bàn theo tỉ lệ khoảng cách tới đáy ống (2.20) – bàn càng gần đỉnh nhận số hiệu chỉnh càng lớn.",
            "The levelled casing-top settlement is taken as true; the closure with the magnets is distributed to the plates in proportion to their distance from the bottom (2.20) – plates nearer the top get larger corrections."));
        if (!stable) summary.Add(Lx.T("Độ cao từng bàn = độ cao đỉnh ống (thủy chuẩn) − khoảng cách đỉnh ống → bàn; ống không cần neo vào lớp đất đá ổn định.", "Each plate height = levelled top height − top-to-plate distance; the casing need not be anchored in a stable stratum."));
        var tables = new List<DsTable>
        {
            new(Lx.T("Độ lún các bàn đo lún theo kỳ", "Plate settlement per epoch"), [Lx.T("Bàn", "Plate"), Lx.T("Ngày", "Date"), Lx.T("Đỉnh ống → bàn (m)", "Top → plate (m)"), Lx.T("Độ cao bàn (m)", "Plate height (m)"),
                stable ? Lx.T("Lún theo đĩa từ (mm)", "Magnet settlement (mm)") : Lx.T("Độ lún (mm)", "Settlement (mm)"), Lx.T("Số hiệu chỉnh (mm)", "Correction (mm)"), Lx.T("Độ lún sau hiệu chỉnh (mm)", "Corrected settlement (mm)")],
                [.. res.Rows.OrderBy(x => x.Point).ThenBy(x => x.T).Select(x => new object?[] { x.Point, Dd(x.T), x.Dist, x.Height, x.SRaw, Nd(x.Correction), x.S })], [2, 3, 4, 5, 6]),
        };
        if (res.Top.Any(x => x.TopByLevel is not null))
            tables.Add(new(Lx.T("Độ lún đỉnh ống – đĩa từ và thủy chuẩn (2.19)", "Casing-top settlement – magnets vs levelling (2.19)"), [Lx.T("Ngày", "Date"), Lx.T("Theo đĩa từ (mm)", "By magnets (mm)"), Lx.T("Theo thủy chuẩn (mm)", "By levelling (mm)"), Lx.T("Sai số khép Δ (mm)", "Closure Δ (mm)")],
                [.. res.Top.Select(x => new object?[] { Dd(x.T), Nd(x.TopByMagnet), Nd(x.TopByLevel), Nd(x.Closure) })], [1, 2, 3]));
        var charts = new List<DsChart>
        {
            new(Lx.T("Độ lún theo thời gian", "Settlement over time"), "time", "", Lx.T("Độ lún", "Settlement"), "mm",
                [.. res.Rows.GroupBy(x => x.Point).OrderBy(g => g.Min(x => x.Dist)).Select(g => new DsSeries(g.Key, [.. g.OrderBy(x => x.T).Select(x => new[] { Ms(x.T), x.S })]))]),
            new(Lx.T($"Độ lún theo độ sâu – kỳ {Dd(last)}", $"Settlement vs depth – {Dd(last)}"), "xy", Lx.T("Độ lún (mm)", "Settlement (mm)"), Lx.T("Độ sâu dưới đỉnh ống (m, âm)", "Depth below top (m, negative)"), "m",
                [new(Lx.T("Độ lún", "Settlement"), [.. lastRows.Select(x => new[] { x.S, -x.Dist })])]),
        };
        var notes = new List<string>(res.Notes)
        {
            Lx.T("Quy ước dấu: độ lún âm = điểm hạ thấp so với kỳ đầu.", "Sign: negative settlement = point lowered since the first epoch."),
            Lx.T("Sai số trung phương đo lún bằng đĩa từ cỡ 5–8 mm; kết hợp thủy chuẩn đỉnh ống nâng độ chính xác các bàn sâu.", "Magnet extensometer settlement error is about 5–8 mm; levelling the top improves the deep plates."),
            Src,
        };
        return Out("ex-magnet", Lx.T("Lún theo lớp – đĩa từ kết hợp thủy chuẩn", "Layer settlement – magnet extensometer with levelling"), ResultStatus.Valid, inputs, kpis,
            stable ? "H_P = H₀ + (L₀ − L_P);  Δ = S_ĐT(đỉnh) − S_TĐ(đỉnh);  S_P = S_ĐT(P) − Δ·L_OP/L_OA" : "H_P(i) = H_A(i) − L_P(i);  S_P = H_P(i) − H_P(1)",
            [Lx.T("L₀: đỉnh ống → mốc chuẩn đáy; L_P: đỉnh ống → bàn P; L_OP: đáy ống → bàn P; L_OA: đáy → đỉnh ống; H_A: độ cao đỉnh ống đo thủy chuẩn.", "L₀: top → bottom reference; L_P: top → plate P; L_OP: bottom → plate P; L_OA: bottom → top; H_A: levelled top height.")],
            summary, tables, charts, notes);
    }

    // ================================================================ 3. Inclinometer + trắc địa miệng ống
    public static DsOut SolveExIncl(ExIclIn r)
    {
        var raw = r.Input == "RAW"; var disp = r.Input == "DISP";
        if (raw && !(r.Ic > 0)) throw new ToolException(Lx.T("Hằng số đầu đo IC phải dương (số đọc = IC·sinθ).", "Probe constant IC must be positive (reading = IC·sinθ)."));
        if (raw && !(r.Interval > 0)) throw new ToolException(Lx.T("Khoảng đo L phải dương.", "Reading interval L must be positive."));
        var reads = new List<ExIclRead>(); var chk = new List<(DateTimeOffset, double, double)>();
        foreach (var g in (r.Reads ?? []).GroupBy(x => x.T))
        {
            var sums = new List<double>();
            foreach (var x in g)
            {
                if (raw)
                {
                    if (x.A0 is not { } a0 || x.A180 is not { } a180) continue;
                    double b = x.B0 is { } b0 && x.B180 is { } b180 ? ExIncl.Segment(b0, b180, r.Interval, r.Ic) : 0;
                    reads.Add(new(x.T, x.Depth, ExIncl.Segment(a0, a180, r.Interval, r.Ic), b)); sums.Add(a0 + a180);
                }
                else if (x.A is { } a) reads.Add(new(x.T, x.Depth, a, x.B ?? 0));
            }
            if (sums.Count > 1) { var m = sums.Average(); chk.Add((g.Key, m, Math.Sqrt(sums.Sum(s => (s - m) * (s - m)) / (sums.Count - 1)))); }
        }
        var geo = (r.Geo ?? []).Where(x => double.IsFinite(x.Qx) && double.IsFinite(x.Qy)).Select(x => new ExIclGeo(x.T, x.Qx, x.Qy)).ToList();
        var res = ExIncl.Compute(reads, geo, r.Alpha, r.BottomStable, disp, chk);
        var last = res.Rows.Max(x => x.T);
        var lr = res.Rows.Where(x => x.T == last).OrderBy(x => x.Depth).ToList();
        var mA = lr.MaxBy(x => Math.Abs(x.FinalA))!; var mB = lr.MaxBy(x => Math.Abs(x.FinalB))!;
        var lt = res.Top.Single(x => x.T == last);
        var corrected = lt.OmegaA is not null;
        var inputs = new List<string[]>
        {
            new[] { Lx.T("Dạng số liệu", "Input"), raw ? Lx.T($"Số đọc thô A₀/A₁₈₀/B₀/B₁₈₀ – L = {Fm(r.Interval, 2)} m, IC = {Fm(r.Ic, 0)}", $"Raw readings A0/A180/B0/B180 – L = {Fm(r.Interval, 2)} m, IC = {Fm(r.Ic, 0)}")
                : disp ? Lx.T("Chuyển dịch đã tính so với kỳ gốc (mm)", "Displacement since baseline (mm)") : Lx.T("Độ lệch từng đoạn (mm)", "Segment deviation (mm)") },
            new[] { Lx.T("Độ sâu đo", "Depths"), $"{Fm(res.DepthTop, 1)} – {Fm(res.DepthBottom, 1)} m ({lr.Count})" },
            new[] { Lx.T("Góc xoay α (trục X trắc địa → trục A)", "Rotation α (geodetic X → axis A)"), $"{Fm(r.Alpha, 4)}°" },
            new[] { Lx.T("Đáy ống", "Casing bottom"), r.BottomStable ? Lx.T("ổn định – phân phối sai số khép theo độ cao (3.35)", "stable – closure distributed by height (3.35)") : Lx.T("không ổn định – lấy miệng ống làm chuẩn (3.36)", "unstable – top as reference (3.36)") },
        };
        var kpis = new List<DsKpi>
        {
            new(Lx.T("Chuyển dịch lớn nhất trục A", "Max displacement axis A"), $"{Fm(mA.FinalA, 2)} mm @ {Fm(mA.Depth, 1)} m"),
            new(Lx.T("Chuyển dịch lớn nhất trục B", "Max displacement axis B"), $"{Fm(mB.FinalB, 2)} mm @ {Fm(mB.Depth, 1)} m"),
        };
        if (corrected) kpis.Add(new(Lx.T("Sai số khép miệng ống ω_A / ω_B", "Top closure ω_A / ω_B"), $"{Fm(lt.OmegaA!.Value, 2)} / {Fm(lt.OmegaB!.Value, 2)} mm", Math.Abs(lt.OmegaA.Value) > 6 || Math.Abs(lt.OmegaB!.Value) > 6 ? "warn" : ""));
        var summary = new List<string>
        {
            Lx.T($"Kỳ {Dd(last)}: tường chuyển dịch lớn nhất {Fm(mA.FinalA, 2)} mm theo trục A (thường vuông góc tường) ở độ sâu {Fm(mA.Depth, 1)} m.",
                $"Epoch {Dd(last)}: the wall moved at most {Fm(mA.FinalA, 2)} mm along axis A (usually normal to the wall) at {Fm(mA.Depth, 1)} m depth."),
        };
        if (corrected)
        {
            summary.Add(Lx.T($"Miệng ống: Inclinometer cho {Fm(lt.TopA, 2)} / {Fm(lt.TopB, 2)} mm, trắc địa (quy về hệ Inclinometer) cho {Fm(lt.GeoA!.Value, 2)} / {Fm(lt.GeoB!.Value, 2)} mm – chênh lệch là sai số khép của Inclinometer.",
                $"Casing top: inclinometer {Fm(lt.TopA, 2)} / {Fm(lt.TopB, 2)} mm, geodetic (in inclinometer axes) {Fm(lt.GeoA!.Value, 2)} / {Fm(lt.GeoB!.Value, 2)} mm – the difference is the inclinometer closure."));
            summary.Add(r.BottomStable
                ? Lx.T("Sai số khép được phân phối tuyến tính theo độ cao so với đáy ống: đáy không hiệu chỉnh, miệng ống nhận toàn bộ.", "The closure is distributed linearly with height above the bottom: none at the bottom, all at the top.")
                : Lx.T("Đáy ống coi như không ổn định: toàn bộ dãy được dịch bằng chuyển dịch miệng ống đo trắc địa.", "Bottom considered unstable: the whole profile is shifted to the geodetic top displacement."));
        }
        var tables = new List<DsTable>
        {
            new(Lx.T("Chuyển dịch theo độ sâu", "Displacement by depth"), [Lx.T("Ngày", "Date"), Lx.T("Độ sâu (m)", "Depth (m)"), Lx.T("q_A Inclinometer (mm)", "q_A inclinometer (mm)"), Lx.T("q_B Inclinometer (mm)", "q_B inclinometer (mm)"),
                Lx.T("Hiệu chỉnh A (mm)", "Correction A (mm)"), Lx.T("Hiệu chỉnh B (mm)", "Correction B (mm)"), Lx.T("q_A kết hợp (mm)", "q_A combined (mm)"), Lx.T("q_B kết hợp (mm)", "q_B combined (mm)")],
                [.. res.Rows.Where(x => x.T != res.Rows.Min(y => y.T) || disp).Select(x => new object?[] { Dd(x.T), x.Depth, x.QA, x.QB, Nd(x.CorrA), Nd(x.CorrB), x.FinalA, x.FinalB })], [1, 2, 3, 4, 5, 6, 7]),
            new(Lx.T("Miệng ống – Inclinometer và trắc địa (3.33)–(3.34)", "Casing top – inclinometer vs geodetic (3.33)–(3.34)"), [Lx.T("Ngày", "Date"), "q_A ICL", "q_B ICL", Lx.T("q_A trắc địa", "q_A geodetic"), Lx.T("q_B trắc địa", "q_B geodetic"), "ω_A", "ω_B"],
                [.. res.Top.Select(x => new object?[] { Dd(x.T), x.TopA, x.TopB, Nd(x.GeoA), Nd(x.GeoB), Nd(x.OmegaA), Nd(x.OmegaB) })], [1, 2, 3, 4, 5, 6], Lx.T("mm", "mm")),
        };
        if (res.Checksum.Count > 0)
            tables.Add(new(Lx.T("Tổng kiểm tra A₀ + A₁₈₀ (độ lệch đầu đo)", "Checksum A0 + A180 (probe bias)"), [Lx.T("Ngày", "Date"), Lx.T("Trung bình", "Mean"), Lx.T("Độ lệch chuẩn", "Std. dev.")],
                [.. res.Checksum.Select(c => new object?[] { Dd(c.T), c.Mean, c.Sd })], [1, 2], Lx.T("Độ lệch chuẩn lớn hoặc trung bình đổi giữa các kỳ: kiểm tra đầu đo, cáp, rãnh ống.", "A large std. dev. or a mean shift between epochs: check the probe, cable and casing grooves.")));
        var charts = new List<DsChart>();
        foreach (var (ax, sel, raw2) in new[] { ("A", (Func<ExIclRow, double>)(x => x.FinalA), (Func<ExIclRow, double>)(x => x.QA)), ("B", x => x.FinalB, x => x.QB) })
        {
            var series = res.Rows.GroupBy(x => x.T).Where(g => disp || g.Key != res.Rows.Min(y => y.T)).Select(g => new DsSeries(Dd(g.Key), [.. g.OrderBy(x => x.Depth).Select(x => new[] { sel(x), -x.Depth })])).ToList();
            if (corrected) series.Add(new(Lx.T($"{Dd(last)} – chưa hiệu chỉnh", $"{Dd(last)} – uncorrected"), [.. lr.Select(x => new[] { raw2(x), -x.Depth })], Dashed: true));
            charts.Add(new(Lx.T($"Chuyển dịch theo trục {ax}", $"Displacement along axis {ax}"), "xy", Lx.T("Chuyển dịch (mm)", "Displacement (mm)"), Lx.T("Độ sâu (m, âm)", "Depth (m, negative)"), "m", series));
        }
        var notes = new List<string>(res.Notes)
        {
            Lx.T("Tích lũy độ lệch từ đáy ống lên (3.32); chuyển dịch = độ lệch tích lũy kỳ i − kỳ gốc. Nên dùng cùng đầu đo và cáp ở mọi kỳ.", "Deviations are accumulated from the bottom up (3.32); displacement = cumulative deviation at epoch i − baseline. Use the same probe and cable every epoch."),
            Lx.T("α: góc từ trục X của hệ trắc địa tới trục A₀ của Inclinometer (theo chiều kim đồng hồ) – xác định trên bản vẽ hoặc đo góc nhỏ tại miệng ống.", "α: angle from the geodetic X axis to the inclinometer A0 axis (clockwise) – from drawings or a small-angle measurement at the top."),
            Src,
        };
        return Out("ex-incl", Lx.T("Inclinometer kết hợp trắc địa miệng ống", "Inclinometer combined with geodetic casing top"), corrected ? ResultStatus.Valid : ResultStatus.Provisional, inputs, kpis,
            "q_A,TĐ = q_X·cosα + q_Y·sinα;  q_B,TĐ = −q_X·sinα + q_Y·cosα;  ω = q_ICL(miệng) − q_TĐ;  " + (r.BottomStable ? "q'ᵢ = qᵢ − (Hᵢ/H)·ω" : "q'ᵢ = qᵢ − ω"),
            [Lx.T("Hᵢ: độ cao điểm i so với đáy ống; H: độ cao miệng ống so với đáy ống.", "Hᵢ: height of point i above the casing bottom; H: height of the top above the bottom."),
             raw ? Lx.T("dᵢ = L·(A₀ − A₁₈₀)/(2·IC) (mm).", "dᵢ = L·(A0 − A180)/(2·IC) (mm).") : ""], summary, tables, charts, notes);
    }

    // ================================================================ 4. Chuyển dịch ngang tường vây
    public static DsOut SolveExWall(ExWallIn r)
    {
        var pts = (r.Points ?? []).Where(p => !string.IsNullOrWhiteSpace(p.Code)).Select(p => new ExWallPt(p.Code.Trim(), p.X, p.Y, p.Qx, p.Qy, p.Mqx, p.Mqy, p.Normal, p.InModel)).ToList();
        var edge = (r.Edge ?? []).Where(p => !string.IsNullOrWhiteSpace(p.Code)).ToList();
        var vert = (r.Vertical ?? []).Where(p => !string.IsNullOrWhiteSpace(p.Code)).ToList();
        var sts = (r.Stations ?? []).Where(p => !string.IsNullOrWhiteSpace(p.Point)).ToList();
        if (pts.Count == 0 && edge.Count == 0 && vert.Count == 0 && sts.Count == 0) throw new ToolException(Lx.T("Chưa có số liệu.", "No data."));
        var inputs = new List<string[]>(); var kpis = new List<DsKpi>(); var summary = new List<string>(); var tables = new List<DsTable>(); var charts = new List<DsChart>(); var defs = new List<string>();
        var eq = new List<string>(); var status = ResultStatus.Valid;
        if (pts.Count > 0)
        {
            inputs.Add([Lx.T("Điểm quan trắc đỉnh tường", "Wall-top points"), $"{pts.Count} ({pts.Count(p => p.InModel)} {Lx.T("tham gia mô hình", "in the model")})"]);
            var loc = pts.Select(ExWall.Local).ToList();
            var mx = loc.MaxBy(x => x.Q)!;
            kpis.Add(new(Lx.T("Chuyển dịch tổng hợp lớn nhất", "Max total displacement"), $"{Fm(mx.Q, 1)} mm – {mx.Code}"));
            var withN = loc.Where(x => x.QNormal is not null).ToList();
            if (withN.Count > 0) { var mn = withN.MaxBy(x => Math.Abs(x.QNormal!.Value))!; kpis.Add(new(Lx.T("Lớn nhất theo hướng vuông góc tường", "Max normal to the wall"), $"{Fm(mn.QNormal!.Value, 1)} mm – {mn.Code}")); }
            tables.Add(new(Lx.T("Tham số chuyển dịch cục bộ (3.8)–(3.13)", "Local displacement parameters (3.8)–(3.13)"), [Lx.T("Điểm", "Point"), "X (m)", "Y (m)", "q_X (mm)", "q_Y (mm)", "Q (mm)", Lx.T("Phương vị Q", "Azimuth of Q"),
                Lx.T("φ pháp tuyến (°)", "Normal φ (°)"), Lx.T("q_φ vuông góc tường (mm)", "q_φ normal (mm)"), Lx.T("q_T dọc tường (mm)", "q_T along wall (mm)")],
                [.. pts.Zip(loc).Select(z => new object?[] { z.First.Code, z.First.X, z.First.Y, z.First.Qx, z.First.Qy, z.Second.Q, ExStat.Dms(z.Second.AzDeg), Nd(z.First.NormalAzDeg), Nd(z.Second.QNormal), Nd(z.Second.QTangent) })], [1, 2, 3, 4, 5, 7, 8, 9]));
            if (pts.Count(p => p.InModel) >= 2)
            {
                var h = ExWall.Helmert(pts);
                eq.Add($"q_X = {Fm(h.Ax, 2)}{Sg(-h.AlphaRad * 1e3, 5)}·Ȳ{Sg(h.DeltaM * 1e3, 5)}·X̄;  q_Y = {Fm(h.Ay, 2)}{Sg(h.AlphaRad * 1e3, 5)}·X̄{Sg(h.DeltaM * 1e3, 5)}·Ȳ (mm)");
                defs.Add(Lx.T($"X̄ = X − {Fm(h.X0, 3)}, Ȳ = Y − {Fm(h.Y0, 3)} (m, quy về trọng tâm các điểm tham gia).", $"X̄ = X − {Fm(h.X0, 3)}, Ȳ = Y − {Fm(h.Y0, 3)} (m, reduced to the centroid of model points)."));
                kpis.Add(new(Lx.T("Tịnh tiến chung a_X / a_Y", "Common shift a_X / a_Y"), $"{Fm(h.Ax, 1)} / {Fm(h.Ay, 1)} mm"));
                kpis.Add(new(Lx.T("Góc xoay / tỉ lệ", "Rotation / scale"), $"{ExStat.Dms(ExStat.Deg(h.AlphaRad))} / {(1 + h.DeltaM).ToString("F6", System.Globalization.CultureInfo.CurrentCulture)}"));
                if (h.Test is { } ft) kpis.Add(new(Lx.T("Kiểm định biến dạng tường", "Wall deformation test"), ft.Pass ? Lx.T("Không biến dạng", "No deformation") : Lx.T("CÓ biến dạng", "DEFORMED"), ft.Pass ? "ok" : "warn"));
                summary.Add(Lx.T($"Toàn bộ tường tịnh tiến {Fm(h.Ax, 1)} mm theo X và {Fm(h.Ay, 1)} mm theo Y, xoay {ExStat.Dms(ExStat.Deg(h.AlphaRad))}, hệ số tỉ lệ {1 + h.DeltaM:F6}; sai số mô hình m_MH = {Fm(h.Fit.MMh, 2)} mm.",
                    $"The wall as a whole shifted {Fm(h.Ax, 1)} mm in X and {Fm(h.Ay, 1)} mm in Y, rotated {ExStat.Dms(ExStat.Deg(h.AlphaRad))}, scale {1 + h.DeltaM:F6}; model error m_MH = {Fm(h.Fit.MMh, 2)} mm."));
                if (h.Test is { } t2) summary.Add(t2.Pass
                    ? Lx.T($"Sai số mô hình nằm trong giới hạn sai số đo (m₀ = {Fm(t2.M0, 2)} mm; {FText(t2)}): tường chuyển dịch như một khối cứng – không bị biến dạng.", $"The model error is within the measurement error (m₀ = {Fm(t2.M0, 2)} mm; {FText(t2)}): the wall moved as a rigid body – no deformation.")
                    : Lx.T($"Sai số mô hình vượt sai số đo (m₀ = {Fm(t2.M0, 2)} mm; {FText(t2)}): tường có biến dạng cục bộ – xem các điểm có phần dư lớn.", $"The model error exceeds the measurement error (m₀ = {Fm(t2.M0, 2)} mm; {FText(t2)}): the wall deforms locally – check points with large residuals."));
                if (h.Test is { Pass: false }) status = ResultStatus.ReviewRequired;
                tables.Add(new(Lx.T("Mô hình mặt phẳng ngang – đo và nội suy (4.15)", "Horizontal-plane model – measured vs modelled (4.15)"), [Lx.T("Điểm", "Point"), Lx.T("Mô hình", "In model"), Lx.T("q_X đo", "q_X meas."), Lx.T("q_X mô hình", "q_X model"), Lx.T("q_Y đo", "q_Y meas."), Lx.T("q_Y mô hình", "q_Y model"), Lx.T("Lệch X", "Diff X"), Lx.T("Lệch Y", "Diff Y")],
                    [.. pts.Select(p => { var (mxv, myv) = ExWall.HelmertAt(h, p.X, p.Y); return new object?[] { p.Code, Yn(p.InModel), p.Qx, mxv, p.Qy, myv, p.Qx - mxv, p.Qy - myv }; })], [2, 3, 4, 5, 6, 7], "mm"));
            }
            var sc = Math.Max(1e-9, loc.Max(x => x.Q)); var span = Math.Max(pts.Max(p => p.X) - pts.Min(p => p.X), pts.Max(p => p.Y) - pts.Min(p => p.Y)); var k = span * 0.08 / sc;
            charts.Add(new(Lx.T($"Sơ đồ véc-tơ chuyển dịch (phóng đại ×{Fm(k * 1000, 0)})", $"Displacement vectors (exaggerated ×{Fm(k * 1000, 0)})"), "xy", "Y (m)", "X (m)", "m",
                [new(Lx.T("Điểm", "Points"), [.. pts.Select(p => new[] { p.Y, p.X })], Markers: true), .. pts.Select(p => new DsSeries(p.Code, [[p.Y, p.X], [p.Y + p.Qy * k, p.X + p.Qx * k]]))], Equal: true));
        }
        if (edge.Count > 0)
        {
            var m = ExModel.Space([.. edge.Select(e => new ExSpPt(e.Code, e.X, 0, e.Q, e.Mq, e.InModel))], "LINE");
            eq.Add(Lx.T($"Cạnh tường: q = {Fm(m.Fit.Coef[0], 5)}·x{Sg(m.Fit.Coef[1], 2)} (mm, x m)", $"Wall edge: q = {Fm(m.Fit.Coef[0], 5)}·x{Sg(m.Fit.Coef[1], 2)} (mm, x m)"));
            summary.Add(Lx.T($"Cạnh tường: chuyển dịch tại gốc x = 0 là {Fm(m.Fit.Coef[1], 2)} mm, thay đổi {Fm(m.Fit.Coef[0] * 10, 3)} mm mỗi 10 m dọc cạnh (góc nghiêng {ExStat.Dms(ExStat.Deg(m.TiltRad ?? 0))}); m_MH = {Fm(m.Fit.MMh, 2)} mm.",
                $"Wall edge: displacement at x = 0 is {Fm(m.Fit.Coef[1], 2)} mm, changing {Fm(m.Fit.Coef[0] * 10, 3)} mm per 10 m (slope {ExStat.Dms(ExStat.Deg(m.TiltRad ?? 0))}); m_MH = {Fm(m.Fit.MMh, 2)} mm."));
            tables.Add(new(Lx.T("Mô hình đường thẳng theo cạnh tường (4.24)", "Straight-line model along a wall edge (4.24)"), [Lx.T("Điểm", "Point"), Lx.T("x dọc cạnh (m)", "x along edge (m)"), Lx.T("q đo (mm)", "q meas. (mm)"), Lx.T("q mô hình (mm)", "q model (mm)"), Lx.T("Lệch (mm)", "Diff (mm)")],
                [.. edge.Select(e => { var v = m.Fit.At(ExModel.Row("LINE", e.X, 0)).Value; return new object?[] { e.Code, e.X, e.Q, v, e.Q - v }; })], [1, 2, 3, 4], FText(m.Test)));
            charts.Add(new(Lx.T("Chuyển dịch dọc cạnh tường", "Displacement along the wall edge"), "xy", Lx.T("x dọc cạnh (m)", "x along edge (m)"), "q", "mm",
                [new(Lx.T("Đo", "Measured"), [.. edge.Select(e => new[] { e.X, e.Q })], Markers: true), new(Lx.T("Mô hình", "Model"), [.. new[] { edge.Min(e => e.X), edge.Max(e => e.X) }.Select(x => new[] { x, m.Fit.At(ExModel.Row("LINE", x, 0)).Value })])]));
        }
        if (vert.Count > 0)
        {
            var m = ExModel.Space([.. vert.Select(e => new ExSpPt(e.Code, e.X, e.H, e.Q, e.Mq, e.InModel))], "VPLANE");
            eq.Add(Lx.T($"Mặt phẳng đứng: q = {Fm(m.Fit.Coef[0], 5)}·X{Sg(m.Fit.Coef[1], 5)}·H{Sg(m.Fit.Coef[2], 2)} (mm)", $"Vertical plane: q = {Fm(m.Fit.Coef[0], 5)}·X{Sg(m.Fit.Coef[1], 5)}·H{Sg(m.Fit.Coef[2], 2)} (mm)"));
            summary.Add(Lx.T($"Mặt phẳng chuyển dịch theo chiều sâu: góc nghiêng lớn nhất {ExStat.Dms(ExStat.Deg(m.TiltRad ?? 0))}; m_MH = {Fm(m.Fit.MMh, 2)} mm; {FText(m.Test)} – {(m.Test is null ? "" : m.Test.Pass ? Lx.T("tường không biến dạng", "no wall deformation") : Lx.T("tường có biến dạng", "the wall deforms"))}.",
                $"Displacement plane with depth: max slope {ExStat.Dms(ExStat.Deg(m.TiltRad ?? 0))}; m_MH = {Fm(m.Fit.MMh, 2)} mm; {FText(m.Test)} – {(m.Test is null ? "" : m.Test.Pass ? "no wall deformation" : "the wall deforms")}."));
            if (m.Test is { Pass: false }) status = ResultStatus.ReviewRequired;
            tables.Add(new(Lx.T("Mô hình mặt phẳng đứng (4.25)–(4.27)", "Vertical-plane model (4.25)–(4.27)"), [Lx.T("Điểm", "Point"), "X (m)", "H (m)", Lx.T("Mô hình", "In model"), Lx.T("q đo (mm)", "q meas. (mm)"), Lx.T("q mô hình (mm)", "q model (mm)"), Lx.T("Lệch (mm)", "Diff (mm)")],
                [.. vert.Select(e => { var v = m.Fit.At(ExModel.Row("VPLANE", e.X, e.H)).Value; return new object?[] { e.Code, e.X, e.H, Yn(e.InModel), e.Q, v, e.Q - v }; })], [1, 2, 4, 5, 6]));
        }
        if (sts.Count > 0)
        {
            var f = ExWall.Fuse([.. sts.Select(s => new ExStationObs(s.Point, s.Station, s.Xs, s.Ys, s.X, s.Y, s.Ms, s.Mb))]);
            inputs.Add([Lx.T("Quan trắc tự động nhiều trạm", "Multi-station automatic monitoring"), $"{sts.Count} {Lx.T("trị đo", "observations")} / {f.Count} {Lx.T("điểm", "points")}"]);
            summary.Add(Lx.T("Tọa độ đo từ nhiều trạm toàn đạc tự động được bình sai với trọng số theo sai số đo cạnh và góc của từng trạm (3.19) – có trị đo thừa nên tin cậy hơn một trạm.",
                "Coordinates from several robotic total stations are adjusted with weights from each station's distance and angle errors (3.19) – redundancy makes them more reliable than a single station."));
            tables.Add(new(Lx.T("Tọa độ hợp nhất nhiều trạm (3.14)–(3.22)", "Multi-station fused coordinates (3.14)–(3.22)"), [Lx.T("Điểm", "Point"), Lx.T("Số trạm", "Stations"), "X (m)", "Y (m)", "m_X (mm)", "m_Y (mm)", Lx.T("μ hậu nghiệm", "A-posteriori μ"), Lx.T("Phần dư từng trạm (mm)", "Residuals per station (mm)")],
                [.. f.Select(x => new object?[] { x.Point, (double)x.Count, x.X, x.Y, x.Mx, x.My, Nd(x.Mu), string.Join("; ", x.Residuals.Select(v => $"{v.Station}: {Fm(v.Vx, 1)}/{Fm(v.Vy, 1)}")) })], [1, 2, 3, 4, 5, 6]));
        }
        var notes = new List<string>
        {
            Lx.T("q_X, q_Y: chuyển dịch giữa hai chu kỳ (mm) trong hệ tọa độ trắc địa (X bắc, Y đông); φ: phương vị pháp tuyến tường hướng ra hố đào (tính từ trục X theo chiều kim đồng hồ).", "q_X, q_Y: displacement between two epochs (mm) in the geodetic system (X north, Y east); φ: azimuth of the wall normal pointing into the excavation (clockwise from X)."),
            Lx.T("Kiểm định Fisher: F = m_MH²/m₀² với m₀ = √(Σmᵢ²/n); F ≤ F₀.₀₅ ⇒ sai số mô hình chỉ do sai số đo – tường không biến dạng.", "Fisher test: F = m_MH²/m₀² with m₀ = √(Σmᵢ²/n); F ≤ F₀.₀₅ ⇒ model error is measurement noise only – no wall deformation."),
            Lx.T("m_MH mô hình mặt phẳng ngang tính đúng công thức (4.21) √([v²]/(2n − k)).", "The horizontal-plane m_MH follows formula (4.21) √([v²]/(2n − k))."),
            Src,
        };
        return Out("ex-wall", Lx.T("Chuyển dịch ngang tường vây", "Diaphragm wall horizontal displacement"), status, inputs, kpis, eq.Count > 0 ? string.Join("\n", eq) : null, defs, summary, tables, charts, notes);
    }

    // ================================================================ 5. Mô hình biến dạng – không gian / thời gian / tương quan
    public static DsOut SolveExModel(ExModelIn r) => r.Mode switch
    {
        "TIME" => ExTime(r),
        "CORR" => ExCorrOut(r),
        _ => ExSpace(r),
    };

    private static DsOut ExSpace(ExModelIn r)
    {
        var kind = r.Kind is "LINE" or "PARABOLA" ? r.Kind : "PLANE";
        var pts = (r.Points ?? []).Where(p => !string.IsNullOrWhiteSpace(p.Code)).Select(p => new ExSpPt(p.Code.Trim(), p.X, p.Y, p.S, p.Ms, p.InModel)).ToList();
        var m = ExModel.Space(pts, kind);
        var c = m.Fit.Coef;
        string eq = kind switch
        {
            "LINE" => $"S = {Fm(c[0], 5)}·x{Sg(c[1], 2)} (mm; x m)",
            "PARABOLA" => $"S = {Fm(c[0], 3)}{Sg(c[1], 5)}·x{Sg(c[2], 5)}·y{Sg(c[3], 6)}·x²{Sg(c[4], 6)}·xy{Sg(c[5], 6)}·y² (mm; x, y m)",
            _ => $"S = {Fm(c[0], 5)}·x{Sg(c[1], 5)}·y{Sg(c[2], 2)} (mm; x, y m)",
        };
        var name = kind switch { "LINE" => Lx.T("đường thẳng (theo trục)", "straight line (along an axis)"), "PARABOLA" => Lx.T("parabol bậc hai (phễu lún nền)", "second-order paraboloid (settlement trough)"), _ => Lx.T("mặt phẳng (móng cứng)", "plane (rigid foundation)") };
        var inputs = new List<string[]> { new[] { Lx.T("Mô hình", "Model"), name }, new[] { Lx.T("Số điểm tham gia / kiểm tra", "Model / check points"), $"{pts.Count(p => p.InModel)} / {pts.Count(p => !p.InModel)}" } };
        var kpis = new List<DsKpi> { new(Lx.T("Sai số mô hình m_MH", "Model error m_MH"), $"{Fm(m.Fit.MMh, 2)} mm"), new(Lx.T("Giá trị tại trọng tâm", "Value at centroid"), $"{Fm(m.ValueAtCentroid, 2)} mm") };
        if (m.TiltRad is { } tr) kpis.Add(new(Lx.T("Góc nghiêng lớn nhất", "Max tilt"), $"{ExStat.Dms(ExStat.Deg(tr))} ({Ratio(Math.Tan(tr))})"));
        if (m.Test is { } ft) kpis.Add(new(Lx.T("Kiểm định biến dạng", "Deformation test"), ft.Pass ? Lx.T("Không biến dạng", "No deformation") : Lx.T("CÓ biến dạng", "DEFORMED"), ft.Pass ? "ok" : "warn"));
        var summary = new List<string> { Lx.T($"Mô hình {name}: {eq}; sai số mô hình {Fm(m.Fit.MMh, 2)} mm.", $"Model {name}: {eq}; model error {Fm(m.Fit.MMh, 2)} mm.") };
        if (m.DirDeg is { } dd) summary.Add(Lx.T($"Mặt phẳng nghiêng lớn nhất {ExStat.Dms(ExStat.Deg(m.TiltRad!.Value))} về phương vị {ExStat.Dms(dd)} (phía giá trị S đại số giảm – lún nhiều hơn nếu lún ghi âm).",
            $"The plane tilts most, {ExStat.Dms(ExStat.Deg(m.TiltRad!.Value))}, towards azimuth {ExStat.Dms(dd)} (where S decreases algebraically – more settlement when settlement is negative)."));
        if (m.Test is { } t2) summary.Add(t2.Pass ? Lx.T($"Sai số mô hình nằm trong sai số đo (m₀ = {Fm(t2.M0, 2)} mm; {FText(t2)}): móng/nền lún theo mô hình, không biến dạng thêm.", $"Model error within measurement error (m₀ = {Fm(t2.M0, 2)} mm; {FText(t2)}): the foundation follows the model, no extra deformation.")
            : Lx.T($"Sai số mô hình vượt sai số đo (m₀ = {Fm(t2.M0, 2)} mm; {FText(t2)}): có biến dạng ngoài mô hình – xem điểm phần dư lớn.", $"Model error exceeds measurement error (m₀ = {Fm(t2.M0, 2)} mm; {FText(t2)}): deformation beyond the model – check large residuals."));
        var tables = new List<DsTable>
        {
            new(Lx.T("Độ lún đo và nội suy từ mô hình", "Measured vs modelled settlement"), [Lx.T("Mốc", "Mark"), "x (m)", "y (m)", Lx.T("Mô hình", "In model"), Lx.T("S đo (mm)", "S meas. (mm)"), Lx.T("S mô hình (mm)", "S model (mm)"), Lx.T("m mô hình (mm)", "Model σ (mm)"), Lx.T("Lệch (mm)", "Diff (mm)")],
                [.. pts.Select(p => { var (v, s) = m.Fit.At(ExModel.Row(kind, p.X, p.Y)); return new object?[] { p.Code, p.X, kind == "LINE" ? null : p.Y, Yn(p.InModel), p.S, v, s, p.S - v }; })], [1, 2, 4, 5, 6, 7]),
            new(Lx.T("Hệ số mô hình", "Model coefficients"), [Lx.T("Hệ số", "Coefficient"), Lx.T("Giá trị (mm, m)", "Value (mm, m)"), Lx.T("Sai số trung phương", "Std. error")],
                [.. c.Select((v, i) => new object?[] { kind == "PARABOLA" ? $"a{i}" : ((char)('a' + i)).ToString(), v, double.IsFinite(m.Fit.MMh) ? m.Fit.MMh * Math.Sqrt(m.Fit.Qxx[i, i]) : null })], [1, 2]),
        };
        var charts = new List<DsChart>();
        if (kind == "LINE")
        {
            var xs = pts.Select(p => p.X).ToList();
            charts.Add(new(Lx.T("Độ lún theo trục", "Settlement along the axis"), "xy", "x (m)", "S", "mm", [new(Lx.T("Đo", "Measured"), [.. pts.Select(p => new[] { p.X, p.S })], Markers: true),
                new(Lx.T("Mô hình", "Model"), [.. new[] { xs.Min(), xs.Max() }.Select(x => new[] { x, m.Fit.At(ExModel.Row("LINE", x, 0)).Value })])]));
        }
        else charts.Add(new(Lx.T("Mặt bằng mốc", "Mark layout"), "xy", "y (m)", "x (m)", "m", [new(Lx.T("Tham gia mô hình", "Model points"), [.. pts.Where(p => p.InModel).Select(p => new[] { p.Y, p.X })], Markers: true),
            new(Lx.T("Kiểm tra", "Check points"), [.. pts.Where(p => !p.InModel).Select(p => new[] { p.Y, p.X })], Markers: true)], Equal: true));
        var notes = new List<string>
        {
            Lx.T("Mặt phẳng: mặt phẳng gần đúng nhất ([v²] → min) với đa diện chứa các mốc, điều kiện ở chu kỳ đầu các mốc cùng nằm trên một mặt phẳng. Parabol cần ≥ 6 điểm, nên ≥ 8.", "Plane: best-fit plane ([v²] → min), assuming the marks were coplanar at the first epoch. The paraboloid needs ≥ 6 points, ≥ 8 recommended."),
            Lx.T("Điểm không tham gia mô hình dùng để kiểm tra khả năng nội suy.", "Points not in the model check the interpolation."),
            Src,
        };
        return Out("ex-model", Lx.T("Mô hình lún trong không gian", "Spatial settlement model"), m.Test is { Pass: false } ? ResultStatus.ReviewRequired : ResultStatus.Valid, inputs, kpis, eq, [], summary, tables, charts, notes);
    }

    private static DsOut ExTime(ExModelIn r)
    {
        var raw = (r.Series ?? []).Where(x => double.IsFinite(x.S) && (x.T is not null || x.Date is not null)).ToList();
        if (raw.Count < 3) throw new ToolException(Lx.T("Cần ít nhất 3 chu kỳ (thời gian + độ lún).", "At least 3 epochs (time + settlement) are needed."));
        var useDate = raw.All(x => x.T is null);
        var t0 = useDate ? raw.Min(x => x.Date!.Value) : default;
        var ser = raw.Select(x => (T: useDate ? (x.Date!.Value - t0).TotalDays : x.T!.Value, x.S, x.Ms)).OrderBy(x => x.T).ToList();
        var unit = useDate ? Lx.T("ngày", "days") : (string.IsNullOrWhiteSpace(r.TimeUnit) ? Lx.T("tháng", "months") : r.TimeUnit!.Trim());
        double[] t = [.. ser.Select(x => x.T)], s = [.. ser.Select(x => x.S)];
        List<double>? ms = ser.All(x => x.Ms is > 0) ? [.. ser.Select(x => x.Ms!.Value)] : null;
        var rows = ExModel.Polynomials(t, s, ms, Math.Min(5, t.Length - 2));
        var deg = r.Degree is { } dg && rows.Any(x => x.Degree == dg) ? dg : ExModel.ChooseDegree(rows);
        var sel = rows.Single(x => x.Degree == deg);
        var ex = ExModel.Exponential(t, s, ms);
        var eq = "S(t) = " + string.Join("", sel.Fit.Coef.Select((c, i) => i == 0 ? Fm(c, 3) : $"{Sg(c, 4)}·t{(i > 1 ? Sup(i) : "")}")) + $" (mm; t {unit})";
        var horizon = (r.Forecast ?? []).Where(double.IsFinite).ToList();
        if (horizon.Count == 0) { var step = t.Length > 1 ? (t[^1] - t[0]) / (t.Length - 1) : 1; horizon = [.. Enumerable.Range(1, 4).Select(i => t[^1] + i * step)]; }
        var fc = horizon.Select(h => (T: h, P: sel.Fit.At(ExModel.PolyRow(h, deg)))).ToList();
        var inputs = new List<string[]> { new[] { Lx.T("Số chu kỳ", "Epochs"), t.Length.ToString() }, new[] { Lx.T("Đơn vị thời gian", "Time unit"), unit + (useDate ? Lx.T($" (tính từ {Dd(t0)})", $" (from {Dd(t0)})") : "") },
            new[] { Lx.T("Chọn bậc", "Degree choice"), r.Degree is not null ? Lx.T("người dùng chỉ định", "user-specified") : Lx.T("tự động – bậc nhỏ nhất qua kiểm định F", "automatic – lowest degree passing the F test") } };
        var kpis = new List<DsKpi> { new(Lx.T("Bậc đa thức chọn", "Selected degree"), deg.ToString()), new(Lx.T("Sai số mô hình m_MH", "Model error m_MH"), $"{Fm(sel.Fit.MMh, 3)} mm") };
        if (sel.Test is { } st) kpis.Add(new(Lx.T("Kiểm định Fisher", "Fisher test"), st.Pass ? Lx.T("Phù hợp", "Adequate") : Lx.T("Chưa phù hợp", "Inadequate"), st.Pass ? "ok" : "warn"));
        var lastF = fc[^1];
        kpis.Add(new(Lx.T($"Dự báo t = {Fm(lastF.T, 2)} {unit}", $"Forecast t = {Fm(lastF.T, 2)} {unit}"), $"{Fm(lastF.P.Value, 2)} ± {Fm(lastF.P.Sigma, 2)} mm"));
        var summary = new List<string>
        {
            Lx.T($"Mô hình chọn: đa thức bậc {deg} – {eq}; sai số mô hình {Fm(sel.Fit.MMh, 3)} mm{(ms is null ? "" : Lx.T($", sai số đo trung bình {Fm(sel.Test!.M0, 3)} mm", $", mean measurement error {Fm(sel.Test!.M0, 3)} mm"))}.",
                $"Selected model: degree-{deg} polynomial – {eq}; model error {Fm(sel.Fit.MMh, 3)} mm{(ms is null ? "" : $", mean measurement error {Fm(sel.Test!.M0, 3)} mm")}."),
            Lx.T($"Dự báo: tại t = {Fm(lastF.T, 2)} {unit} độ lún khoảng {Fm(lastF.P.Value, 2)} mm (sai số dự báo ±{Fm(lastF.P.Sigma, 2)} mm). Càng xa chu kỳ cuối, sai số dự báo càng lớn.",
                $"Forecast: at t = {Fm(lastF.T, 2)} {unit} settlement about {Fm(lastF.P.Value, 2)} mm (forecast error ±{Fm(lastF.P.Sigma, 2)} mm). The further from the last epoch, the larger the error."),
        };
        if (ex is not null) summary.Add(Lx.T($"Đối chiếu hàm mũ S = S_tp·(1 − e^(−α·t)): S_tp = {Fm(ex.Stp, 2)} mm (độ lún toàn phần), α = {Fm(ex.Alpha, 4)}/{unit}, m_MH = {Fm(ex.MMh, 3)} mm{(ex.Test is null ? "" : "; " + FText(ex.Test))}.",
            $"Exponential check S = S_tp·(1 − e^(−α·t)): S_tp = {Fm(ex.Stp, 2)} mm (final settlement), α = {Fm(ex.Alpha, 4)}/{unit}, m_MH = {Fm(ex.MMh, 3)} mm{(ex.Test is null ? "" : "; " + FText(ex.Test))}."));
        var tables = new List<DsTable>
        {
            new(Lx.T("Mô hình đa thức các bậc và kiểm định Fisher (4.38)–(4.40)", "Polynomial models and Fisher test (4.38)–(4.40)"),
                [Lx.T("Bậc", "Degree"), "a₀", "a₁", "a₂", "a₃", "a₄", "a₅", "m_MH (mm)", "m₀ (mm)", "F", "F₀.₀₅", Lx.T("Phù hợp", "Adequate")],
                [.. rows.Select(x => (object?[])[(double)x.Degree, .. Enumerable.Range(0, 6).Select(i => i < x.Fit.Coef.Length ? (object?)x.Fit.Coef[i] : null), Nd(x.Fit.MMh), Nd(x.Test?.M0), Nd(x.Test?.F), Nd(x.Test?.FCrit), x.Test is null ? "—" : Yn(x.Test.Pass)])],
                [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10], Lx.T("Đa thức được chọn là đa thức có số bậc nhỏ nhất mà sai số mô hình tương đương sai số đo.", "The selected polynomial is the lowest degree whose model error matches the measurement error.")),
            new(Lx.T("Số đo, mô hình và dự báo", "Measured, model and forecast"), [Lx.T("t", "t") + $" ({unit})", Lx.T("S đo (mm)", "S meas. (mm)"), Lx.T("S mô hình (mm)", "S model (mm)"), Lx.T("Sai số (mm)", "σ (mm)"), Lx.T("Ghi chú", "Note")],
                [.. ser.Select(x => { var p = sel.Fit.At(ExModel.PolyRow(x.T, deg)); return new object?[] { x.T, x.S, p.Value, p.Sigma, "" }; }),
                 .. fc.Select(f => new object?[] { f.T, null, f.P.Value, f.P.Sigma, Lx.T("dự báo", "forecast") })], [0, 1, 2, 3]),
        };
        var tMax = Math.Max(t[^1], horizon.Max());
        var grid = Enumerable.Range(0, 61).Select(i => t[0] + (tMax - t[0]) * i / 60.0).ToList();
        var charts = new List<DsChart>
        {
            new(Lx.T("Độ lún theo thời gian và dự báo", "Settlement over time and forecast"), "xy", $"t ({unit})", "S", "mm",
            [
                new(Lx.T("Đo", "Measured"), [.. ser.Select(x => new[] { x.T, x.S })], Markers: true),
                new(Lx.T($"Đa thức bậc {deg}", $"Degree-{deg} polynomial"), [.. grid.Select(g => new[] { g, sel.Fit.At(ExModel.PolyRow(g, deg)).Value })]),
                new(Lx.T("Cận trên ±2σ", "Upper ±2σ"), [.. grid.Where(g => g >= t[^1]).Select(g => { var p = sel.Fit.At(ExModel.PolyRow(g, deg)); return new[] { g, p.Value + 2 * p.Sigma }; })], Dashed: true),
                new(Lx.T("Cận dưới ±2σ", "Lower ±2σ"), [.. grid.Where(g => g >= t[^1]).Select(g => { var p = sel.Fit.At(ExModel.PolyRow(g, deg)); return new[] { g, p.Value - 2 * p.Sigma }; })], Dashed: true),
                .. ex is null ? Array.Empty<DsSeries>() : [new DsSeries(Lx.T("Hàm mũ", "Exponential"), [.. grid.Select(g => new[] { g, ex.Stp * (1 - Math.Exp(-ex.Alpha * g)) })], Dashed: true)],
            ]),
        };
        var notes = new List<string>
        {
            Lx.T("Kiểm định Fisher F = m_MH²/m₀², bậc tự do (n − k, n); n: số chu kỳ (không kể chu kỳ đầu), k: số tham số. F ≤ F₀.₀₅ ⇒ mô hình phù hợp.", "Fisher test F = m_MH²/m₀², df (n − k, n); n: epochs (excluding the first), k: parameters. F ≤ F₀.₀₅ ⇒ model adequate."),
            Lx.T("Sai số dự báo m = m_MH·√(fᵀ(AᵀA)⁻¹f) – chỉ phản ánh sai số mô hình, không gồm thay đổi tải/điều kiện thi công.", "Forecast error m = m_MH·√(fᵀ(AᵀA)⁻¹f) – reflects model error only, not changes in load or construction."),
            Src,
        };
        return Out("ex-model", Lx.T("Mô hình lún theo thời gian và dự báo", "Settlement time model and forecast"), sel.Test is { Pass: false } ? ResultStatus.ReviewRequired : ResultStatus.Valid, inputs, kpis, eq, [], summary, tables, charts, notes);
    }

    private static string Sup(int i) => i switch { 2 => "²", 3 => "³", 4 => "⁴", 5 => "⁵", _ => "^" + i };

    private static DsOut ExCorrOut(ExModelIn r)
    {
        var p = (r.Pairs ?? []).Where(x => double.IsFinite(x.X) && double.IsFinite(x.Y)).ToList();
        var c = ExModel.Correlation([.. p.Select(x => x.X)], [.. p.Select(x => x.Y)]);
        var xn = string.IsNullOrWhiteSpace(r.XName) ? "X" : r.XName!.Trim(); var yn = string.IsNullOrWhiteSpace(r.YName) ? "Y" : r.YName!.Trim();
        var strength = c.Strength switch { "STRONG" => Lx.T("mạnh", "strong"), "MODERATE" => Lx.T("vừa", "moderate"), _ => Lx.T("yếu", "weak") };
        var eq = $"{yn} = {Fm(c.A, 5)}·{xn}{Sg(c.B, 4)}";
        var inputs = new List<string[]> { new[] { Lx.T("Số cặp số liệu", "Pairs"), c.N.ToString() }, new[] { Lx.T("Đại lượng X (nhân tố)", "Variable X (factor)"), xn }, new[] { Lx.T("Đại lượng Y (chuyển dịch)", "Variable Y (displacement)"), yn } };
        var kpis = new List<DsKpi> { new(Lx.T("Hệ số tương quan r", "Correlation r"), Fm(c.R, 3)), new(Lx.T("Mức độ", "Strength"), strength), new(Lx.T("Quan hệ tương quan", "Correlation"), c.Established ? Lx.T("Được thiết lập", "Established") : Lx.T("Chưa thiết lập", "Not established"), c.Established ? "ok" : "warn") };
        var test = c.SigmaR is { } sr ? $"σ_r = (1 − r²)/√n = {Fm(sr, 4)}; |r| {(c.Established ? "≥" : "<")} 3σ_r = {Fm(3 * sr, 4)}"
            : $"Z = ½·ln((1 + r)/(1 − r)) = {Fm(c.Z!.Value, 4)}; σ_Z = 1/√(n − 3) = {Fm(c.SigmaZ!.Value, 4)}; |Z| {(c.Established ? "≥" : "<")} 3σ_Z = {Fm(3 * c.SigmaZ.Value, 4)}";
        var summary = new List<string>
        {
            Lx.T($"Hệ số tương quan r = {Fm(c.R, 3)} – tương quan {strength}{(c.R < 0 ? ", ngược chiều" : ", cùng chiều")}.", $"Correlation r = {Fm(c.R, 3)} – {strength}{(c.R < 0 ? ", inverse" : ", direct")} correlation."),
            c.Established ? Lx.T($"Kiểm định ({test}): quan hệ giữa {xn} và {yn} được thiết lập – {xn} có ảnh hưởng tới {yn}.", $"Test ({test}): the relation between {xn} and {yn} is established – {xn} influences {yn}.")
                : Lx.T($"Kiểm định ({test}): chưa đủ căn cứ khẳng định {xn} ảnh hưởng tới {yn}.", $"Test ({test}): not enough evidence that {xn} influences {yn}."),
            Lx.T($"Hàm hồi quy tuyến tính: {eq} – khi {xn} tăng 1 đơn vị, {yn} thay đổi {Fm(c.A, 4)} đơn vị.", $"Linear regression: {eq} – when {xn} rises by 1 unit, {yn} changes by {Fm(c.A, 4)} units."),
        };
        var xs = p.Select(x => x.X).ToList();
        var tables = new List<DsTable> { new(Lx.T("Số liệu và giá trị hồi quy", "Data and regression values"), [xn, yn, Lx.T($"{yn} hồi quy", $"{yn} regression"), Lx.T("Phần dư", "Residual")],
            [.. p.Select(x => new object?[] { x.X, x.Y, c.A * x.X + c.B, x.Y - (c.A * x.X + c.B) })], [0, 1, 2, 3]) };
        var charts = new List<DsChart> { new(Lx.T("Biểu đồ tương quan", "Scatter plot"), "xy", xn, yn, "", [new(Lx.T("Số liệu", "Data"), [.. p.Select(x => new[] { x.X, x.Y })], Markers: true),
            new(Lx.T("Hồi quy", "Regression"), [.. new[] { xs.Min(), xs.Max() }.Select(x => new[] { x, c.A * x + c.B })])]) };
        var notes = new List<string>
        {
            Lx.T("n ≥ 50 dùng σ_r = (1 − r²)/√n; n < 50 dùng biến đổi Fisher Z. Quan hệ tuyến tính không thay được phân tích cơ chế; quan hệ phi tuyến có thể đưa về tuyến tính (lũy thừa, mũ, logarit…).", "n ≥ 50 uses σ_r = (1 − r²)/√n; n < 50 uses the Fisher Z transform. A linear relation does not replace mechanism analysis; nonlinear relations can be linearised (power, exponential, log…)."),
            Src,
        };
        return Out("ex-model", Lx.T("Phân tích tương quan tuyến tính đơn", "Simple linear correlation analysis"), ResultStatus.Valid, inputs, kpis, eq, [], summary, tables, charts, notes);
    }

    // ================================================================ 6. Hư hại công trình lân cận
    public static DsOut SolveExDamage(ExDamageIn r)
    {
        var spans = (r.Spans ?? []).Where(s => !string.IsNullOrWhiteSpace(s.Name)).ToList();
        if (spans.Count == 0) throw new ToolException(Lx.T("Chưa có nhịp nào.", "No span entered."));
        var res = spans.Select(s => ExDamage.Assess(new ExSpan(s.Name.Trim(), s.L, s.H, s.Av, s.Bv, s.Al, s.Bl, s.Cl, s.Dl, s.Crack))).ToList();
        var worst = res.MaxBy(x => x.Class)!;
        string Cls(int c) => c switch
        {
            0 => Lx.T("0 – Không đáng kể", "0 – Negligible"), 1 => Lx.T("1 – Rất nhẹ", "1 – Very slight"), 2 => Lx.T("2 – Nhẹ", "2 – Slight"),
            3 => Lx.T("3 – Trung bình", "3 – Moderate"), 4 => Lx.T("4 – Nặng", "4 – Severe"), _ => Lx.T("5 – Rất nặng", "5 – Very severe"),
        };
        string Desc(int c) => c switch
        {
            0 => Lx.T("Dấu nứt mỏng.", "Hairline cracks."),
            1 => Lx.T("Nứt mảnh, dễ xử lý khi trang trí bình thường.", "Fine cracks, treated during normal decoration."),
            2 => Lx.T("Vết nứt dễ trám; cần trang trí lại, trát chống thấm; cửa có thể bị kẹt nhẹ.", "Cracks easily filled; redecoration and repointing needed; doors may stick slightly."),
            3 => Lx.T("Vết nứt phải đục ra vá lại; trát lại mặt ngoài; cửa, cửa sổ bị kẹt; đường ống có thể gãy.", "Cracks need opening and patching; repointing outside; doors and windows stick; pipes may fracture."),
            4 => Lx.T("Sửa chữa gồm phá và xây lại một phần tường; khung cửa uốn, sàn dốc rõ, tường nghiêng.", "Repair includes breaking out and rebuilding wall sections; frames distort, floors slope, walls lean."),
            _ => Lx.T("Sửa chữa lớn, có thể phải xây lại; dầm mất khả năng chịu lực, tường nghiêng cần chống đỡ – nguy cơ mất ổn định.", "Major repair, possibly rebuilding; beams lose bearing, walls lean and need shoring – danger of instability."),
        };
        var inputs = new List<string[]> { new[] { Lx.T("Số nhịp", "Spans"), res.Count.ToString() } };
        var kpis = new List<DsKpi>
        {
            new(Lx.T("Cấp hư hại chung", "Overall damage class"), Cls(worst.Class), worst.Class >= 4 ? "err" : worst.Class >= 2 ? "warn" : "ok"),
            new(Lx.T("Nhịp bất lợi nhất", "Critical span"), worst.Name),
            new(Lx.T("Biến dạng góc lớn nhất", "Max angular distortion"), Ratio(res.Max(x => Math.Abs(x.Beta ?? x.Slope)))),
        };
        var summary = new List<string>
        {
            Lx.T($"Nhịp {worst.Name} bất lợi nhất: cấp {Cls(worst.Class)} – {Desc(worst.Class)}", $"Span {worst.Name} is critical: class {Cls(worst.Class)} – {Desc(worst.Class)}"),
            worst.Class >= 3 ? Lx.T("Cần khảo sát hiện trạng công trình lân cận, xem xét gia cố tường chắn hoặc thay đổi biện pháp thi công hố đào.", "Survey the adjacent building, consider strengthening the retaining wall or changing the excavation method.")
                : Lx.T("Mức hư hại ở giới hạn kiến trúc – tiếp tục quan trắc theo chu kỳ, theo dõi vết nứt.", "Damage is at the aesthetic level – keep monitoring and track cracks."),
        };
        var tables = new List<DsTable>
        {
            new(Lx.T("Thông số biến dạng công trình lân cận (4.54)–(4.59)", "Adjacent building deformation parameters (4.54)–(4.59)"),
                [Lx.T("Nhịp", "Span"), Lx.T("Độ dốc S", "Slope S"), Lx.T("Độ nghiêng T", "Tilt T"), Lx.T("Biến dạng góc β = S − T", "Angular distortion β = S − T"), "ε_lat(T)", "ε_lat(F)", Lx.T("Lún lệch Δ (mm)", "Differential Δ (mm)")],
                [.. res.Select(x => new object?[] { x.Name, Ratio(x.Slope), x.Tilt is { } t ? Ratio(t) : "—", x.Beta is { } b ? Ratio(b) : "—", x.EpsTop is { } e1 ? Ratio(e1) : "—", x.EpsFoot is { } e2 ? Ratio(e2) : "—", x.DeltaMm })], [6]),
            new(Lx.T("Phân cấp hư hại theo Bảng 4.1 (Boone 1996)", "Damage classes per Table 4.1 (Boone 1996)"),
                [Lx.T("Nhịp", "Span"), Lx.T("Theo biến dạng góc", "By angular distortion"), Lx.T("Theo lún lệch", "By differential settlement"), Lx.T("Theo bề rộng vết nứt", "By crack width"), Lx.T("Cấp chung", "Overall")],
                [.. res.Select(x => new object?[] { x.Name, Cls(x.ClassBeta), Cls(x.ClassDelta), x.ClassCrack is { } cc ? Cls(cc) : "—", Cls(x.Class) })], [],
                Lx.T("Ngưỡng: β < 1/300 · 1/300–1/240 · 1/240–1/175 · 1/175–1/120 · 1/120–1/70 · > 1/70; Δ < 3 · 3–4 · 4–5 · 5–8 · 8–13 · > 13 cm; vết nứt 0,1 · 1 · 5 · 5–15 · 15–25 · > 25 mm.",
                    "Limits: β < 1/300 · 1/300–1/240 · 1/240–1/175 · 1/175–1/120 · 1/120–1/70 · > 1/70; Δ < 3 · 3–4 · 4–5 · 5–8 · 8–13 · > 13 cm; crack 0.1 · 1 · 5 · 5–15 · 15–25 · > 25 mm.")),
        };
        var charts = new List<DsChart> { new(Lx.T("Biến dạng góc từng nhịp so với ngưỡng 1/300 và 1/120", "Angular distortion per span vs 1/300 and 1/120"), "xy", Lx.T("Nhịp (thứ tự)", "Span (order)"), "β ×10⁻³", "",
            [new("|β|", [.. res.Select((x, i) => new[] { i + 1.0, Math.Abs(x.Beta ?? x.Slope) * 1000 })], Markers: true),
             new("1/300", [[0.5, 1000.0 / 300], [res.Count + 0.5, 1000.0 / 300]], Dashed: true), new("1/120", [[0.5, 1000.0 / 120], [res.Count + 0.5, 1000.0 / 120]], Dashed: true)]) };
        var notes = new List<string>
        {
            Lx.T("A, B: chân tường hai đầu nhịp; C, D: đỉnh tường phía trên A, B. A_v, B_v: lún (mm, dương = xuống); A_l…D_l: chuyển dịch ngang (mm). L: chiều dài nhịp, H: chiều cao (m).", "A, B: wall feet at the span ends; C, D: wall tops above A, B. A_v, B_v: settlement (mm, positive down); A_l…D_l: horizontal displacement (mm). L: span length, H: height (m)."),
            Lx.T("Độ nghiêng T lấy trung bình hai cột (C−A, D−B)/H theo Cording et al. (2001); thiếu chuyển dịch ngang thì β lấy theo Burland Δ/L.", "Tilt T averages the two columns (C−A, D−B)/H per Cording et al. (2001); without horizontal data β uses Burland's Δ/L."),
            Lx.T("Cần khảo sát hiện trạng công trình lân cận trước khi thi công và quan trắc suốt quá trình đào.", "Survey adjacent buildings before construction and monitor throughout the excavation."),
            Src,
        };
        return Out("ex-damage", Lx.T("Hư hại công trình lân cận hố đào", "Damage to buildings adjacent to the excavation"), worst.Class >= 3 ? ResultStatus.ReviewRequired : ResultStatus.Valid, inputs, kpis,
            "S = (A_v − B_v)/L;  T = [(C_l − A_l) + (D_l − B_l)]/(2H);  β = S − T;  ε_lat(T) = (C_l − D_l)/L;  ε_lat(F) = (A_l − B_l)/L", [], summary, tables, charts, notes);
    }
}
