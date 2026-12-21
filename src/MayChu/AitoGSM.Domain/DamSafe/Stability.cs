using AitoGSM.Domain.Tools;
namespace AitoGSM.Domain.DamSafe;

/// <summary>
/// ỔN ĐỊNH ĐẬP – R07.4 DS-01 (trượt), DS-02 (lật / vị trí hợp lực / ứng suất nền, đáy nứt), DS-03 (khối nêm nền – vai), DS-05 (kịch bản tải).
/// Cân bằng giới hạn trên MẶT CẮT 2D (bề rộng 1 m) cho đập trọng lực / RCC. ĐẬP VÒM: không dùng kết quả lật 2D làm kết luận chính (R08 P1-07)
/// → trả NOT_APPLICABLE và dùng mô hình 3D (ArchFem3D).
/// Mọi thông số sức kháng (c, φ), trọng lượng riêng, hiệu quả thoát nước, hệ số động đất, hệ số an toàn YÊU CẦU do kỹ sư nhập theo từng đập
/// (QĐ chủ dự án Q9 30/11/2026) – hệ thống không tự điền. Kết quả chỉ so với yêu cầu của dự án; KHÔNG kết luận "đập an toàn".
/// Căn cứ phương pháp: USACE EM 1110-2-2100 (2005) Stability Analysis of Concrete Structures – Ch.3 (sliding FS = (c·L' + N'·tanφ)/T, vị trí hợp lực,
/// đáy nứt: áp lực nước toàn phần trong vết nứt, thoát nước mất hiệu lực khi nứt vượt hàng thoát nước); FERC Engineering Guidelines Ch.3 Gravity Dams;
/// USBR Design of Gravity Dams (1976) – áp lực động Westergaard ≈ (7/12)·kh·γw·h² tại 0,4h; Hoek &amp; Bray, Rock Slope Engineering – trượt phẳng / nêm.
/// Đối chiếu Việt Nam: TCVN 9137:2012 (đập bê tông), QCVN 04-05:2022/BNNPTNT (tổ hợp tải, hệ số tin cậy).
/// </summary>
public static class Stability
{
    /// <summary>Mặt cắt: đa giác (x, y) NGƯỢC chiều kim đồng hồ, đáy trên y = 0 từ x = 0 (gót thượng lưu) đến x = B (mũi hạ lưu).</summary>
    public sealed record Section(IReadOnlyList<(double X, double Y)> Polygon, double ConcreteUnitWeight);

    public sealed record LoadCase(
        string Code, string Name,
        double HeadUp, double HeadDown,            // độ sâu nước trên đáy (m)
        double CohesionKpa, double FrictionDeg,    // sức kháng mặt trượt (đáy) – kỹ sư nhập
        double? DrainX = null, double? DrainEfficiency = null,
        IReadOnlyList<(double X, double U)>? MeasuredUplift = null,   // áp lực đẩy nổi thực đo (kPa) – thay phân bố thiết kế khi có
        double SiltHeight = 0, double SiltEquivalentFluid = 0,        // kN/m³ (áp lực ngang bùn cát tương đương chất lỏng)
        double Kh = 0,                                                // hệ số động đất ngang giả tĩnh (hướng hạ lưu)
        double RequiredSlidingFs = double.NaN, double GammaW = Seepage.GammaW,
        IReadOnlyList<(double Fx, double Fy, double X, double Y)>? ExtraLoads = null);

    public sealed record Force(string Name, double Fx, double Fy, double X, double Y);

    public sealed record Result(
        string Code, string Status, string? Reason,
        IReadOnlyList<Force> Forces,
        double SumH, double SumV, double Uplift, double NEffective,
        double SlidingFs, double? RequiredSlidingFs, bool? MeetsRequirement,
        double ResultantFromToe, double Eccentricity, bool InMiddleThird,
        double CrackLength, double CompressedLength, double SigmaHeel, double SigmaToe, double OverturningRatio,
        IReadOnlyList<string> Notes);

    public static (double Area, double Cx, double Cy) Geometry(IReadOnlyList<(double X, double Y)> poly)
    {
        double a = 0, cx = 0, cy = 0;
        for (var i = 0; i < poly.Count; i++)
        {
            var (x1, y1) = poly[i]; var (x2, y2) = poly[(i + 1) % poly.Count];
            var cr = x1 * y2 - x2 * y1; a += cr; cx += (x1 + x2) * cr; cy += (y1 + y2) * cr;
        }
        a /= 2; return (a, cx / (6 * a), cy / (6 * a));
    }

    /// <summary>Lực nước lên các cạnh của đa giác (trừ đáy): nước thượng lưu lên cạnh có pháp tuyến ngoài hướng −x, hạ lưu lên cạnh hướng +x.</summary>
    private static Force FaceWater(IReadOnlyList<(double X, double Y)> poly, double head, bool upstream, double gw, string name)
    {
        double fx = 0, fy = 0, mz = 0;
        for (var i = 0; i < poly.Count; i++)
        {
            var (x1, y1) = poly[i]; var (x2, y2) = poly[(i + 1) % poly.Count];
            if (Math.Abs(y1) < 1e-9 && Math.Abs(y2) < 1e-9) continue; // đáy
            double dx = x2 - x1, dy = y2 - y1, len = Math.Sqrt(dx * dx + dy * dy); if (len == 0) continue;
            var nxOut = dy / len; // đa giác ngược chiều kim đồng hồ: pháp tuyến ngoài = (dy, −dx)/len
            if (upstream ? nxOut >= -1e-9 : nxOut <= 1e-9) continue;
            // cắt cạnh tại mực nước
            var segs = Clip((x1, y1), (x2, y2), head);
            foreach (var (p, q) in segs)
            {
                var r = Seepage.PressureOnSurface([(p.X, p.Y, gw * Math.Max(0, head - p.Y)), (q.X, q.Y, gw * Math.Max(0, head - q.Y))]);
                fx += r.Fx; fy += r.Fy; mz += r.Mz;
            }
        }
        // điểm đặt: trên đường tác dụng, chọn giao với... trả về dạng (Fx, Fy) + mômen quanh gốc → quy về điểm đặt ở y = 0 nếu Fy ≠ 0, ngược lại x = 0
        return ToForce(name, fx, fy, mz);
    }

    private static List<((double X, double Y) P, (double X, double Y) Q)> Clip((double X, double Y) a, (double X, double Y) b, double level)
    {
        if (a.Y >= level && b.Y >= level) return [];
        if (a.Y <= level && b.Y <= level) return [(a, b)];
        var t = (level - a.Y) / (b.Y - a.Y); var m = (a.X + t * (b.X - a.X), level);
        return a.Y < level ? [(a, m)] : [(m, b)];
    }

    /// <summary>Quy (Fx, Fy, Mz quanh gốc) về một điểm đặt trên đường tác dụng: Mz = x·Fy − y·Fx.</summary>
    private static Force ToForce(string name, double fx, double fy, double mz) =>
        Math.Abs(fy) > 1e-9 ? new(name, fx, fy, mz / fy, 0) : Math.Abs(fx) > 1e-9 ? new(name, fx, fy, 0, -mz / fx) : new(name, 0, 0, 0, 0);

    public static Result GravitySection(Section s, LoadCase c, string damType = "DAM_GRAVITY")
    {
        var notes = new List<string>();
        if (damType == "DAM_ARCH")
            return Empty(c, ResultStatus.NotApplicable, Lx.T("Đập vòm: không dùng kiểm tra trượt/lật mặt cắt 2D làm kết luận chính (R08 P1-07, R07.4 DS-02) – dùng mô hình 3D vòm.", "Arch dam: a 2D sliding/overturning section check is not the main conclusion (R08 P1-07, R07.4 DS-02) – use the 3D arch model."));
        if (s.Polygon.Count < 3) return Empty(c, ResultStatus.InsufficientData, Lx.T("Chưa khai báo hình học mặt cắt", "Section geometry not declared"));
        var (area, cx, cy) = Geometry(s.Polygon);
        if (!(area > 0)) return Empty(c, ResultStatus.ModelInvalid, Lx.T("Đa giác mặt cắt phải ngược chiều kim đồng hồ, diện tích dương", "The section polygon must be counter-clockwise with positive area"));
        var baseNodes = s.Polygon.Where(p => Math.Abs(p.Y) < 1e-9).Select(p => p.X).ToList();
        if (baseNodes.Count < 2) return Empty(c, ResultStatus.ModelInvalid, Lx.T("Mặt cắt cần đáy nằm trên y = 0", "The section base must lie on y = 0"));
        double x0 = baseNodes.Min(), B = baseNodes.Max() - x0;
        if (Math.Abs(x0) > 1e-9) return Empty(c, ResultStatus.ModelInvalid, Lx.T("Gót thượng lưu phải ở x = 0", "The upstream heel must be at x = 0"));
        if (!(s.ConcreteUnitWeight > 0)) return Empty(c, ResultStatus.InsufficientData, Lx.T("Chưa nhập trọng lượng riêng bê tông", "Concrete unit weight not entered"));
        if (!(c.FrictionDeg >= 0 && c.FrictionDeg < 90) || !(c.CohesionKpa >= 0)) return Empty(c, ResultStatus.InsufficientData, Lx.T("Chưa nhập thông số sức kháng c, φ của mặt trượt (Q9)", "Sliding plane strength c, φ not entered (Q9)"));

        var forces = new List<Force>();
        var W = s.ConcreteUnitWeight * area;
        forces.Add(new(Lx.T("Trọng lượng bản thân", "Self-weight"), 0, -W, cx, cy));
        if (c.HeadUp > 0) forces.Add(FaceWater(s.Polygon, c.HeadUp, true, c.GammaW, Lx.T("Áp lực nước thượng lưu", "Upstream water pressure")));
        if (c.HeadDown > 0) forces.Add(FaceWater(s.Polygon, c.HeadDown, false, c.GammaW, Lx.T("Áp lực nước hạ lưu", "Downstream water pressure")));
        if (c.SiltHeight > 0 && c.SiltEquivalentFluid > 0)
            forces.Add(new(Lx.T("Bùn cát", "Silt"), 0.5 * c.SiltEquivalentFluid * c.SiltHeight * c.SiltHeight, 0, 0, c.SiltHeight / 3));
        if (c.Kh > 0)
        {
            forces.Add(new(Lx.T("Quán tính động đất (giả tĩnh)", "Seismic inertia (pseudo-static)"), c.Kh * W, 0, cx, cy));
            if (c.HeadUp > 0) forces.Add(new(Lx.T("Áp lực nước động (Westergaard)", "Hydrodynamic pressure (Westergaard)"), 7.0 / 12 * c.Kh * c.GammaW * c.HeadUp * c.HeadUp, 0, 0, 0.4 * c.HeadUp));
            notes.Add(Lx.T("Động đất giả tĩnh: kh do kỹ sư nhập theo hồ sơ động đất của dự án; áp lực nước động theo Westergaard (USBR).", "Pseudo-static earthquake: kh entered by the engineer from the project seismic study; hydrodynamic pressure per Westergaard (USBR)."));
        }
        foreach (var (fx, fy, x, y) in c.ExtraLoads ?? []) forces.Add(new(Lx.T("Tải bổ sung", "Additional load"), fx, fy, x, y));

        // tổng hợp không kể đẩy nổi; mômen quanh mũi hạ lưu (x = B, y = 0), dương = chống lật (quay về thượng lưu)
        double H = forces.Sum(f => f.Fx), Vdown = -forces.Sum(f => f.Fy);
        double Mtoe = 0, Mover = 0, Mresist = 0;
        foreach (var f in forces)
        {
            // mômen quanh mũi: M = (x − B)·Fy − y·Fx; quy ước + = ngược chiều kim đồng hồ (lật về hạ lưu là âm)
            var m = (f.X - B) * f.Fy - f.Y * f.Fx;
            Mtoe += m; if (m >= 0) Mresist += m; else Mover += -m;
        }

        // đẩy nổi – lặp theo chiều dài vết nứt (USACE: vết nứt chịu áp lực thượng lưu toàn phần; nứt qua hàng thoát nước → thoát nước mất hiệu lực)
        double crack = 0, U = 0, xU = 0, N = 0, xr = 0; var measured = c.MeasuredUplift is { Count: >= 2 };
        for (var it = 0; it < 200; it++)
        {
            IReadOnlyList<(double X, double U)> dist;
            if (measured) dist = c.MeasuredUplift!;
            else
            {
                var drainLost = c.DrainX is { } xd && crack >= xd;
                var lin = Seepage.DesignUplift(B - crack, c.HeadUp, c.HeadDown, drainLost ? null : c.DrainX - crack, drainLost ? null : c.DrainEfficiency, c.GammaW);
                dist = crack > 0 ? [(0, c.GammaW * c.HeadUp), .. lin.Select(p => (p.X + crack, p.U))] : lin;
            }
            var up = Seepage.UpliftHorizontal(dist, B);
            if (up.Status != ResultStatus.Valid) return Empty(c, up.Status, up.Reason);
            U = up.U; xU = up.XU ?? B / 2;
            N = Vdown - U;
            if (N <= 0) break;
            var mU = (xU - B) * U; // đẩy nổi hướng lên: Fy = +U
            xr = (Mtoe + mU) / N; // khoảng cách hợp lực tới mũi (dương = phía thượng lưu của mũi)
            // chiều dài nén khi hợp lực ngoài lõi: phân bố tam giác 3·xr từ mũi
            var newCrack = xr < B / 3 ? Math.Clamp(B - 3 * xr, 0, B) : 0;
            if (measured || Math.Abs(newCrack - crack) < 1e-4 * B) { crack = measured ? newCrack : newCrack; break; }
            crack = crack + 0.5 * (newCrack - crack);
        }
        if (N <= 0)
            return new(c.Code, ResultStatus.ReviewRequired, Lx.T("Lực pháp tuyến hữu hiệu ≤ 0 (đẩy nổi ≥ trọng lượng) – không tính được hệ số trượt; kiểm tra số liệu đẩy nổi / hình học (R07.4 TC-03)", "Effective normal force ≤ 0 (uplift ≥ weight) – no sliding factor; check uplift data / geometry (R07.4 TC-03)"),
                forces, H, Vdown, U, N, double.NaN, Req(c), null, double.NaN, double.NaN, false, crack, double.NaN, double.NaN, double.NaN, double.NaN, notes);

        var e = B / 2 - xr;
        var bc = BaseContact(B, N, xr);
        var (inMiddle, lc, sh, st) = (bc.InMiddleThird, bc.CompressedLength, bc.SigmaHeel, bc.SigmaToe);
        // WEB-10 (AITOGY-GSM-WEB-R01, lỗi T01 phụ lục 16/12/2026): hợp lực ngoài đáy móng (|e| ≥ B/2 – vùng nén tính ra ≤ 0) trước đây vẫn trả VALID.
        // Nay: KHÔNG HỢP LỆ, không phát hành hệ số trượt; vẫn trả bảng lực + vị trí hợp lực để kỹ sư kiểm tra. [CHỜ KỸ SƯ] xác nhận câu chữ + ngưỡng biên.
        if (!bc.Valid)
            return new(c.Code, ResultStatus.ModelInvalid,
                Lx.T($"Hợp lực nằm ngoài đáy móng (độ lệch tâm |e| = {Math.Abs(e):0.###} m ≥ B/2 = {B / 2:0.###} m, vùng nén = 0) – mặt cắt mất ổn định lật; kết quả KHÔNG HỢP LỆ, không dùng hệ số trượt. Cần kỹ sư kiểm tra lại hình học và tải trọng.",
                    $"The resultant falls outside the base (eccentricity |e| = {Math.Abs(e):0.###} m ≥ B/2 = {B / 2:0.###} m, compressed length = 0) – the section overturns; result NOT VALID, no sliding factor. An engineer must re-check geometry and loads."),
                forces, H, Vdown, U, N, double.NaN, Req(c), null, xr, e, false, crack, 0, double.NaN, double.NaN, double.NaN, notes);
        var tanPhi = Math.Tan(c.FrictionDeg * Math.PI / 180);
        var T = Math.Abs(H);
        var fs = T > 1e-9 ? (c.CohesionKpa * lc + N * tanPhi) / T : double.PositiveInfinity;
        var req = Req(c);
        var mUplift = -(xU - B) * U; // mômen lật của đẩy nổi quanh mũi
        var otr = (Mover + Math.Max(0, mUplift)) > 0 ? Mresist / (Mover + Math.Max(0, mUplift)) : double.PositiveInfinity;
        if (crack > 0) notes.Add(Lx.T($"Đáy nứt dài {crack:0.00} m từ gót – lực dính chỉ tính trên chiều dài nén {lc:0.00} m.", $"Base cracked {crack:0.00} m from the heel – cohesion counted only on the compressed length {lc:0.00} m."));
        if (measured) notes.Add(Lx.T("Đẩy nổi theo phân bố THỰC ĐO (nội suy giữa các đầu đo – có nhãn INTERPOLATED).", "Uplift from the MEASURED distribution (interpolated between piezometers – labelled INTERPOLATED)."));
        else notes.Add(c.DrainX is not null ? Lx.T($"Đẩy nổi thiết kế có hàng thoát nước tại x = {c.DrainX:0.##} m, hiệu quả E = {c.DrainEfficiency:0.##} (kỹ sư nhập).", $"Design uplift with a drain line at x = {c.DrainX:0.##} m, efficiency E = {c.DrainEfficiency:0.##} (engineer input).") : Lx.T("Đẩy nổi thiết kế tuyến tính (không kể thoát nước).", "Linear design uplift (drains ignored)."));
        return new(c.Code, ResultStatus.Valid, null, forces, H, Vdown, U, N, fs, req, req is { } r ? fs >= r : null, xr, e, inMiddle, crack, lc, sh, st, otr, notes);
    }

    /// <summary>Tiếp xúc đáy theo vị trí hợp lực xr (tính từ mũi hạ lưu): lõi giữa → phân bố hình thang; ngoài lõi → tam giác, vùng nén 3·xr
    /// (phía mũi) hoặc 3·(B − xr) (phía gót); ngoài đáy hoặc đúng mép (|e| ≥ B/2) → vùng nén = 0.</summary>
    public sealed record Contact(bool InMiddleThird, double CompressedLength, double SigmaHeel, double SigmaToe, bool Valid);

    public static Contact BaseContact(double B, double N, double xr)
    {
        var e = B / 2 - xr;
        if (Math.Abs(e) <= B / 6 + 1e-9) return new(true, B, N / B * (1 - 6 * e / B), N / B * (1 + 6 * e / B), true);
        if (xr > 0 && xr < B / 2) { var lc = Math.Min(B, 3 * xr); return new(false, lc, 0, 2 * N / lc, true); }
        if (xr >= B / 2 && xr < B) { var lc = Math.Min(B, 3 * (B - xr)); return new(false, lc, 2 * N / lc, 0, true); }
        return new(false, 0, double.NaN, double.NaN, false); // WEB-10 (T01): ngoài đáy / đúng mép → KHÔNG HỢP LỆ
    }

    private static double? Req(LoadCase c) => double.IsFinite(c.RequiredSlidingFs) && c.RequiredSlidingFs > 0 ? c.RequiredSlidingFs : null;

    private static Result Empty(LoadCase c, string status, string? reason) =>
        new(c.Code, status, reason, [], double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, Req(c), null, double.NaN, double.NaN, false, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, []);

    /// <summary>DS-05: chạy nhiều tổ hợp / kịch bản (mực nước cao, mất thoát nước E = 0, động đất…) – mỗi kịch bản có nguồn do kỹ sư khai báo.</summary>
    public static IReadOnlyList<Result> Scenarios(Section s, IEnumerable<LoadCase> cases, string damType) => [.. cases.Select(c => GravitySection(s, c, damType))];

    // ------------------------------------------------------------ DS-03 khối nền – vai
    public sealed record WedgeResult(double Fs, double N1, double N2, bool Contact1, bool Contact2, string Status, string? Reason);

    /// <summary>
    /// Khối nêm hai mặt (Hoek &amp; Bray – phương pháp vectơ): lực tác dụng tổng F (trọng lượng + nước + lực đẩy vòm, kN, hệ x Đông, y Bắc, z lên),
    /// pháp tuyến ĐƠN VỊ n1, n2 hướng TỪ khối đá nền VÀO khối nêm, diện tích A1, A2, (c, φ) từng mặt. Giải F + N1·n1 + N2·n2 + S·d = 0 với d là phương
    /// đường giao tuyến (hướng trượt). Mặt có N &lt; 0 → mất tiếp xúc, giải lại trượt trên một mặt. FS = Σ(cA + N·tanφ)/|S|.
    /// </summary>
    public static WedgeResult Wedge((double X, double Y, double Z) F, (double X, double Y, double Z) n1, (double X, double Y, double Z) n2,
        double a1, double a2, double c1, double phi1, double c2, double phi2)
    {
        static (double, double, double) Cross((double X, double Y, double Z) a, (double X, double Y, double Z) b) => (a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
        static double Dot((double X, double Y, double Z) a, (double X, double Y, double Z) b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        var d = Cross(n1, n2); var dl = Math.Sqrt(Dot(d, d));
        if (dl < 1e-9) return new(double.NaN, 0, 0, false, false, ResultStatus.ModelInvalid, Lx.T("Hai mặt song song – không tạo khối nêm", "The two planes are parallel – no wedge"));
        d = (d.Item1 / dl, d.Item2 / dl, d.Item3 / dl);
        if (Dot(F, d) < 0) d = (-d.Item1, -d.Item2, -d.Item3); // hướng trượt theo thành phần lực
        // giải 3x3: [n1 n2 d]·[N1 N2 S]ᵀ = −F (Cramer)
        double Det((double X, double Y, double Z) a, (double X, double Y, double Z) b, (double X, double Y, double Z) c) => Dot(a, Cross(b, c));
        var mF = (-F.X, -F.Y, -F.Z);
        var det = Det(n1, n2, d);
        double N1 = Det(mF, n2, d) / det, N2 = Det(n1, mF, d) / det, S = Det(n1, n2, mF) / det;
        bool k1 = N1 > 0, k2 = N2 > 0;
        double tf1 = Math.Tan(phi1 * Math.PI / 180), tf2 = Math.Tan(phi2 * Math.PI / 180);
        if (k1 && k2)
        {
            var fs = Math.Abs(S) > 1e-9 ? (c1 * a1 + N1 * tf1 + c2 * a2 + N2 * tf2) / Math.Abs(S) : double.PositiveInfinity;
            return new(fs, N1, N2, true, true, ResultStatus.Valid, null);
        }
        // một mặt: trượt phẳng trên mặt còn tiếp xúc
        if (!k1 && !k2) return new(0, N1, N2, false, false, ResultStatus.ReviewRequired, Lx.T("Khối nêm mất tiếp xúc cả hai mặt (lực nâng) – FS = 0", "The wedge loses contact on both planes (lifting) – FS = 0"));
        var (n, a, cc, tf) = k1 ? (n1, a1, c1, tf1) : (n2, a2, c2, tf2);
        var Nn = -Dot(F, n); var Ft = (F.X + Nn * n.X, F.Y + Nn * n.Y, F.Z + Nn * n.Z); var St = Math.Sqrt(Dot(Ft, Ft));
        if (Nn <= 0) return new(0, k1 ? Nn : 0, k2 ? Nn : 0, false, false, ResultStatus.ReviewRequired, Lx.T("Mất tiếp xúc", "Contact lost"));
        var fsp = St > 1e-9 ? (cc * a + Nn * tf) / St : double.PositiveInfinity;
        return new(fsp, k1 ? Nn : 0, k2 ? Nn : 0, k1, k2, ResultStatus.Valid, Lx.T("Một mặt mất tiếp xúc – trượt phẳng trên mặt còn lại", "One plane loses contact – planar sliding on the other"));
    }
}
