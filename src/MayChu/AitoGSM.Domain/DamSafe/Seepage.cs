using AitoGSM.Domain.Tools;
namespace AitoGSM.Domain.DamSafe;

/// <summary>Một kết quả số có trạng thái + lý do (null khi không tính được – không bao giờ 0 giả).</summary>
public sealed record Calc<T>(T? Value, string Status, string? Reason = null) where T : struct
{
    public static Calc<T> Ok(T v) => new(v, ResultStatus.Valid);
    public static Calc<T> No(string status, string reason) => new(null, status, reason);
}

/// <summary>
/// THẤM VÀ ÁP LỰC NƯỚC – R07.2 SP-01…SP-08 (đập bê tông trọng lực, RCC, vòm). Công thức:
/// H = z + u/γw (u áp lực dư); áp suất tuyệt đối phải trừ khí quyển trước (T07); i = (H1 − H2)/L chỉ khi hai đầu đo cùng vùng thủy lực (T05);
/// đẩy nổi đáy ngang U = ∫u dx, M = ∫x·u dx, xU = M/U; mặt nghiêng F = −∫ u·n dS (SP-03). Q ≈ C·ΔHⁿ chỉ là quan hệ thực nghiệm (SP-01).
/// Tham chiếu: USACE EM 1110-2-2100 (2005) Ch.3 – uplift; USACE EM 1110-2-2200 (1995) Gravity Dam Design; FERC Engineering Guidelines Ch.3
/// (uplift, drain efficiency); TCVN 9137:2012 (áp lực thấm đập bê tông). Giá trị γw mặc định 9,81 kN/m³ (R07.2 T01).
/// </summary>
public static class Seepage
{
    public const double GammaW = HangSo.GammaW; // WEB-11: hằng số chung (W-QĐ-03)

    // ------------------------------------------------------------ SP-02 áp lực lỗ rỗng → cột nước
    /// <summary>Đổi áp suất đo (kPa) sang áp lực dư: tuyệt đối → trừ khí quyển (bắt buộc có số đo khí quyển).</summary>
    public static Calc<double> GaugePressure(double pressureKpa, bool absolute, double? atmosphericKpa)
    {
        if (!double.IsFinite(pressureKpa)) return Calc<double>.No(ResultStatus.InsufficientData, Lx.T("Thiếu số đo áp lực", "Missing pressure reading"));
        if (!absolute) return Calc<double>.Ok(pressureKpa);
        return atmosphericKpa is { } a && double.IsFinite(a) ? Calc<double>.Ok(pressureKpa - a)
            : Calc<double>.No(ResultStatus.InsufficientData, Lx.T("Cảm biến áp suất tuyệt đối: thiếu số đo khí quyển đồng thời – không quy đổi (R07.2 T07)", "Absolute pressure sensor: no simultaneous atmospheric reading – not converted (R07.2 T07)"));
    }

    /// <summary>Cột nước tổng H = z + u/γw (m). Thiếu cao độ đầu đo → chặn kết luận (T06).</summary>
    public static Calc<double> Head(double? gaugeKpa, double? tipElevation, double gammaW = GammaW)
    {
        if (tipElevation is not { } z || !double.IsFinite(z)) return Calc<double>.No(ResultStatus.InsufficientData, Lx.T("Thiếu cao độ đầu đo – không tính cột nước tổng (R07.2 T06)", "Missing tip elevation – total head not computed (R07.2 T06)"));
        if (gaugeKpa is not { } u || !double.IsFinite(u)) return Calc<double>.No(ResultStatus.InsufficientData, Lx.T("Thiếu áp lực", "Missing pressure"));
        return Calc<double>.Ok(z + u / gammaW);
    }

    /// <summary>Gradient thủy lực i = (H1 − H2)/L – chỉ khi hai đầu đo cùng vùng thủy lực đã khai báo và L &gt; 0 (R07.2 SP-02, T05).</summary>
    public static Calc<double> Gradient(double h1, double h2, double lengthM, string? zone1, string? zone2)
    {
        if (string.IsNullOrWhiteSpace(zone1) || string.IsNullOrWhiteSpace(zone2))
            return Calc<double>.No(ResultStatus.InsufficientData, Lx.T("Chưa khai báo vùng thủy lực của hai đầu đo", "Hydraulic zone of the two piezometers not declared"));
        if (!string.Equals(zone1, zone2, StringComparison.OrdinalIgnoreCase))
            return Calc<double>.No(ResultStatus.NotApplicable, Lx.T($"Hai đầu đo khác vùng thủy lực ({zone1} ≠ {zone2}) – không tính gradient (R07.2 T05)", $"The two piezometers are in different hydraulic zones ({zone1} ≠ {zone2}) – no gradient (R07.2 T05)"));
        if (!(lengthM > 0)) return Calc<double>.No(ResultStatus.NotApplicable, Lx.T("Khoảng cách đường thấm phải > 0", "The seepage path length must be > 0"));
        return Calc<double>.Ok((h1 - h2) / lengthM);
    }

    // ------------------------------------------------------------ SP-03 áp lực đẩy nổi
    public sealed record UpliftResult(double U, double M, double? XU, string Status, string? Reason);

    /// <summary>
    /// Đáy ngang: u(x) tuyến tính từng đoạn qua các điểm (x tăng dần, kPa), tích phân chính xác: U = Σ (b−a)(uₐ+u_b)/2 (kN/m),
    /// M = Σ (b−a)/6·[uₐ(2a+b) + u_b(a+2b)] (kN·m/m, quanh x = 0), xU = M/U khi U ≠ 0. Cần ≥ 2 điểm phủ toàn chiều dài đáy [0, B].
    /// </summary>
    public static UpliftResult UpliftHorizontal(IReadOnlyList<(double X, double U)> pts, double baseLength)
    {
        var p = pts.Where(q => double.IsFinite(q.X) && double.IsFinite(q.U)).OrderBy(q => q.X).ToList();
        if (p.Count < 2) return new(double.NaN, double.NaN, null, ResultStatus.InsufficientData, Lx.T("Cần ≥ 2 điểm áp lực trên đáy", "At least 2 pressure points on the base are needed"));
        if (Math.Abs(p[0].X) > 1e-9 || Math.Abs(p[^1].X - baseLength) > 1e-9)
            return new(double.NaN, double.NaN, null, ResultStatus.InsufficientData,
                Lx.T($"Phân bố áp lực phải phủ toàn đáy 0 – {baseLength} m (hình học chưa đủ – R08 P1-04); bổ sung giá trị biên thượng/hạ lưu", $"The pressure distribution must cover the whole base 0 – {baseLength} m (geometry incomplete – R08 P1-04); add upstream/downstream boundary values"));
        double U = 0, M = 0;
        for (var i = 0; i + 1 < p.Count; i++)
        {
            double a = p[i].X, b = p[i + 1].X, ua = p[i].U, ub = p[i + 1].U;
            U += (b - a) * (ua + ub) / 2;
            M += (b - a) / 6 * (ua * (2 * a + b) + ub * (a + 2 * b));
        }
        return new(U, M, Math.Abs(U) > 1e-12 ? M / U : null, ResultStatus.Valid, null);
    }

    public sealed record SurfaceForce(double Fx, double Fy, double Mz, string Status, string? Reason);

    /// <summary>
    /// Mặt chịu áp lực bất kỳ (đường gấp khúc 2D, nút (x, y) và u tại nút): F = −∫ u·n dS với n là pháp tuyến đơn vị hướng RA KHỎI khối bê tông
    /// (khối nằm bên TRÁI chiều đi của đường gấp khúc), Mz = ∫ (r × dF)_z quanh gốc tọa độ. u tuyến tính trên từng đoạn – tích phân chính xác.
    /// </summary>
    public static SurfaceForce PressureOnSurface(IReadOnlyList<(double X, double Y, double U)> nodes)
    {
        if (nodes.Count < 2) return new(double.NaN, double.NaN, double.NaN, ResultStatus.InsufficientData, Lx.T("Cần ≥ 2 nút", "At least 2 nodes are needed"));
        double fx = 0, fy = 0, mz = 0;
        for (var i = 0; i + 1 < nodes.Count; i++)
        {
            var (x1, y1, u1) = nodes[i]; var (x2, y2, u2) = nodes[i + 1];
            double dx = x2 - x1, dy = y2 - y1, len = Math.Sqrt(dx * dx + dy * dy);
            if (len == 0) continue;
            // khối ở bên trái chiều đi → pháp tuyến ra ngoài = phải: (dy, −dx)/len; lực nước tác dụng vào khối = −u·n
            double nx = dy / len, ny = -dx / len;
            var area = len * (u1 + u2) / 2;
            fx += -nx * area; fy += -ny * area;
            // mômen: ∫ (x(s)·dFy − y(s)·dFx), x,y,u tuyến tính theo s ∈ [0,1]: ∫ r·u ds = len·[r1(2u1+u2) + r2(u1+2u2)]/6
            double xu = len * (x1 * (2 * u1 + u2) + x2 * (u1 + 2 * u2)) / 6, yu = len * (y1 * (2 * u1 + u2) + y2 * (u1 + 2 * u2)) / 6;
            mz += xu * (-ny) - yu * (-nx);
        }
        return new(fx, fy, mz, ResultStatus.Valid, null);
    }

    /// <summary>
    /// Phân bố đẩy nổi THIẾT KẾ dưới đáy (để so với thực đo – phải tách riêng, R07.2 SP-03): áp lực thượng lưu γw·h_up tại x = 0, hạ lưu γw·h_down tại x = B;
    /// có hàng thoát nước tại x_d: cột nước tại hàng = h_down + (1 − E)·(h_lin(x_d) − h_down), E = hiệu quả thoát nước do kỹ sư nhập (FERC Ch.3 §3-3;
    /// USACE EM 1110-2-2100 Ch.3). Không có hàng thoát nước → tuyến tính.
    /// </summary>
    public static IReadOnlyList<(double X, double U)> DesignUplift(double baseLength, double hUp, double hDown, double? drainX, double? drainEfficiency, double gammaW = GammaW)
    {
        hDown = Math.Max(0, hDown); hUp = Math.Max(0, hUp);
        if (drainX is not { } xd || drainEfficiency is not { } e || xd <= 0 || xd >= baseLength)
            return [(0, gammaW * hUp), (baseLength, gammaW * hDown)];
        e = Math.Clamp(e, 0, 1);
        var hLin = hUp + (hDown - hUp) * xd / baseLength;
        var hd = hDown + (1 - e) * (hLin - hDown);
        return [(0, gammaW * hUp), (xd, gammaW * hd), (baseLength, gammaW * hDown)];
    }

    // ------------------------------------------------------------ SP-01 lưu lượng thấm chuẩn hóa
    public sealed record FlowFit(double C, double N, int Count, double R2, double[] Residual, double TrendPerYear, string Status, string? Reason);

    /// <summary>
    /// Q ≈ C·ΔHⁿ·e^(β·t) khớp ĐỒNG THỜI trên log (ΔH &gt; 0, Q &gt; 0): ln Q = ln C + n·ln ΔH + β·t (t = năm kể từ lần đo đầu, QR Householder).
    /// β = xu thế lưu lượng ở CÙNG cột nước (TrendPerYear, ln/năm → (e^β − 1)·100 %/năm) – lưu lượng TĂNG ở cùng cột nước → dấu hiệu cần xem xét.
    /// Phần dư = ln Q − (ln C + n·ln ΔH): thay đổi ở cùng cột nước theo thời gian (gồm cả xu thế). Q tăng cùng H KHÔNG phải bằng chứng xói ngầm (R07.2 T04).
    /// TL-02 (22/12/2026): bản cũ khớp ln Q theo ln ΔH TRƯỚC rồi mới hồi quy phần dư theo thời gian → khi mực nước hồ dâng dần qua các năm,
    /// phần tăng thật bị hút vào số mũ n (n thật 1,5 → 1,96; xu thế 4,98 → 0,94 %/năm – bỏ sót dấu hiệu xói ngầm).
    /// </summary>
    public static FlowFit NormalizeFlow(IReadOnlyList<(DateTimeOffset T, double Q, double DeltaH)> data, int minPoints = 12)
    {
        var p = data.Where(d => d.Q > 0 && d.DeltaH > 0 && double.IsFinite(d.Q) && double.IsFinite(d.DeltaH)).OrderBy(d => d.T).ToList();
        if (p.Count < minPoints) return new(double.NaN, double.NaN, p.Count, double.NaN, [], double.NaN, ResultStatus.InsufficientData, Lx.T($"Cần ≥ {minPoints} cặp Q, ΔH dương; có {p.Count}", $"At least {minPoints} positive Q, ΔH pairs are needed; got {p.Count}"));
        var lx = p.Select(d => Math.Log(d.DeltaH)).ToArray(); var ly = p.Select(d => Math.Log(d.Q)).ToArray();
        var years = p.Select(d => (d.T - p[0].T).TotalDays / 365.2425).ToArray();
        double mx = lx.Average(), my = ly.Average(), mt = years.Average(), sxx = lx.Sum(v => (v - mx) * (v - mx)), stt = years.Sum(v => (v - mt) * (v - mt));
        if (sxx < 1e-10) return new(double.NaN, double.NaN, p.Count, double.NaN, [], double.NaN, ResultStatus.NotApplicable, Lx.T("Cột nước gần như không đổi – không tách được ảnh hưởng ΔH", "The head is almost constant – the ΔH effect cannot be separated"));
        double c0, n, beta;
        if (stt < 1e-12) { n = lx.Zip(ly).Sum(z => (z.First - mx) * (z.Second - my)) / sxx; c0 = my - n * mx; beta = double.NaN; } // mọi lần đo cùng thời điểm
        else
        {
            // biến đã trừ trung bình (điều kiện số tốt), rồi khôi phục hệ số tự do
            var a = new double[p.Count, 2]; var l = new double[p.Count];
            for (var i = 0; i < p.Count; i++) { a[i, 0] = lx[i] - mx; a[i, 1] = years[i] - mt; l[i] = ly[i] - my; }
            LsqResult fit;
            try { fit = LinAlg.LeastSquares(a, l); }
            catch (ToolException) { return new(double.NaN, double.NaN, p.Count, double.NaN, [], double.NaN, ResultStatus.NotApplicable, Lx.T("Cột nước thay đổi cùng nhịp với thời gian – không tách được ảnh hưởng ΔH và xu thế", "The head changes in step with time – the ΔH effect and the trend cannot be separated")); }
            n = fit.X[0]; beta = fit.X[1]; c0 = my - n * mx - beta * mt;
        }
        var res = lx.Zip(ly).Select(z => z.Second - (c0 + n * z.First)).ToArray();
        var full = double.IsNaN(beta) ? res : [.. res.Select((r, i) => r - beta * years[i])];
        double sst = ly.Sum(v => (v - my) * (v - my)), sse = full.Sum(v => v * v);
        return new(Math.Exp(c0), n, p.Count, sst > 0 ? 1 - sse / sst : double.NaN, res, beta, ResultStatus.Valid, null);
    }

    internal static double Slope(IReadOnlyList<double> x, IReadOnlyList<double> y)
    {
        double mx = x.Average(), my = y.Average(), sxx = 0, sxy = 0;
        for (var i = 0; i < x.Count; i++) { sxx += (x[i] - mx) * (x[i] - mx); sxy += (x[i] - mx) * (y[i] - my); }
        return sxx > 0 ? sxy / sxx : double.NaN;
    }

    // ------------------------------------------------------------ SP-06 hiệu quả thoát nước (chỉ số giám sát)
    public sealed record DrainIndex(double? Baseline, double? Recent, double? Change, int BaselineN, int RecentN, string Status, string? Reason);

    /// <summary>
    /// Chỉ số giảm cột nước R = (H_up − H_drain)/(H_up − H_down) (1 = thoát hoàn toàn về hạ lưu, 0 = không giảm). So median R của giai đoạn gần đây
    /// với giai đoạn đầu CHỈ trong cùng dải mực nước hồ (±tol m) – điều kiện tương đương. Là chỉ số GIÁM SÁT, không phải hệ số hiệu quả thiết kế.
    /// </summary>
    public static DrainIndex DrainEffectiveness(IReadOnlyList<(DateTimeOffset T, double HUp, double HDrain, double HDown)> data, double levelTol = 1.0, double recentFraction = 0.25)
    {
        var p = data.Where(d => double.IsFinite(d.HUp) && double.IsFinite(d.HDrain) && double.IsFinite(d.HDown) && d.HUp - d.HDown > 0.5).OrderBy(d => d.T).ToList();
        if (p.Count < 16) return new(null, null, null, 0, 0, ResultStatus.InsufficientData, Lx.T("Cần ≥ 16 lần đo đồng thời thượng lưu – hàng thoát nước – hạ lưu", "At least 16 simultaneous upstream – drain – downstream readings are needed"));
        var cut = (int)(p.Count * (1 - recentFraction));
        var recent = p.Skip(cut).ToList(); var hRef = recent.Select(d => d.HUp).OrderBy(v => v).ElementAt(recent.Count / 2);
        static double R((DateTimeOffset T, double HUp, double HDrain, double HDown) d) => (d.HUp - d.HDrain) / (d.HUp - d.HDown);
        var rb = p.Take(cut).Where(d => Math.Abs(d.HUp - hRef) <= levelTol).Select(R).ToList();
        var rr = recent.Where(d => Math.Abs(d.HUp - hRef) <= levelTol).Select(R).ToList();
        if (rb.Count < 4 || rr.Count < 4) return new(null, null, null, rb.Count, rr.Count, ResultStatus.InsufficientData, Lx.T($"Không đủ lần đo ở cùng mực nước hồ ≈ {hRef:0.00} ± {levelTol} m để so sánh", $"Not enough readings at the same reservoir level ≈ {hRef:0.00} ± {levelTol} m to compare"));
        var b = Anomaly.RobustScale(rb).Median; var r = Anomaly.RobustScale(rr).Median;
        return new(b, r, r - b, rb.Count, rr.Count, ResultStatus.Valid, null);
    }

    // ------------------------------------------------------------ SP-08 hỗ trợ nhận diện xói ngầm (logic cơ chế, không xác suất)
    public sealed record ErosionInputs(bool? FlowRisingAtSameHead, bool? GradientRising, bool? DeformationNearby, bool FieldTurbidOrMaterial, bool FieldSinkholeOrWetSpot);
    public sealed record ErosionScreen(string Evidence, bool UrgentVerification, IReadOnlyList<string> Supporting, IReadOnlyList<string> Against, IReadOnlyList<string> Gaps);

    /// <summary>
    /// Sàng lọc nguy cơ xói ngầm theo bằng chứng (R07.2 SP-08; R07.5 TC-04/05): nước thấm mang vật liệu / đục quan sát tại hiện trường → XÁC MINH KHẨN.
    /// Hệ thống không có cảm biến độ đục (QĐ Q-11 30/11/2026) – chỉ nhận ghi nhận hiện trường. Không xuất xác suất phá hoại.
    /// </summary>
    public static ErosionScreen ScreenInternalErosion(ErosionInputs x)
    {
        var sup = new List<string>(); var ag = new List<string>(); var gap = new List<string>();
        void Add(bool? v, string yes, string no, string unknown) { if (v is true) sup.Add(yes); else if (v is false) ag.Add(no); else gap.Add(unknown); }
        Add(x.FlowRisingAtSameHead, Lx.T("Lưu lượng thấm tăng ở cùng cột nước", "Seepage flow rising at the same head"), Lx.T("Lưu lượng ổn định ở cùng cột nước", "Seepage flow stable at the same head"), Lx.T("Chưa có quan hệ lưu lượng – cột nước đủ tin cậy", "No reliable flow – head relation yet"));
        Add(x.GradientRising, Lx.T("Gradient thấm tăng", "Seepage gradient rising"), Lx.T("Gradient thấm ổn định", "Seepage gradient stable"), Lx.T("Chưa tính được gradient cùng vùng thủy lực", "No same-zone gradient computed yet"));
        Add(x.DeformationNearby, Lx.T("Biến dạng bất thường lân cận", "Abnormal deformation nearby"), Lx.T("Không có biến dạng bất thường lân cận", "No abnormal deformation nearby"), Lx.T("Chưa có số liệu biến dạng lân cận", "No nearby deformation data yet"));
        if (x.FieldTurbidOrMaterial) sup.Add(Lx.T("Hiện trường ghi nhận nước đục / mang vật liệu", "Field: turbid water / transported material observed"));
        if (x.FieldSinkholeOrWetSpot) sup.Add(Lx.T("Hiện trường ghi nhận hố sụt / vùng ẩm mới", "Field: sinkhole / new wet area observed"));
        var urgent = x.FieldTurbidOrMaterial || x.FieldSinkholeOrWetSpot;
        var ev = urgent || sup.Count >= 2 ? EvidenceStatus.Supported : sup.Count == 1 ? EvidenceStatus.Inconclusive : gap.Count >= 2 ? EvidenceStatus.EvidenceGap : EvidenceStatus.Refuted;
        return new(ev, urgent, sup, ag, gap);
    }
}
