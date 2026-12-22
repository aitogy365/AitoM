namespace AitoGSM.Domain.Tools;

/// <summary>Điểm có tọa độ (m): X – hướng Bắc, Y – hướng Đông (quy ước trắc địa Việt Nam). Phụ thuộc: điểm gốc cố định; tự do: điểm gần đúng / mốc chuẩn chu kỳ trước.</summary>
public sealed record PnPoint(string Point, double X, double Y);
/// <summary>Góc bằng tại Mid, từ hướng Mid→Left quay thuận chiều kim đồng hồ tới Mid→Right (độ thập phân). SigmaSec: sai số riêng (″), trống = mβ chung.</summary>
public sealed record PnAngle(string Left, string Mid, string Right, double ValueDeg, double? SigmaSec = null);
/// <summary>
/// Cạnh đo From–To (m). SigmaMm: sai số riêng (mm), trống = a + b·D. Cạnh nghiêng (<see cref="PnOptions.Slope"/>): kèm góc thiên đỉnh ZenithDeg (độ)
/// hoặc chênh cao theo tia ngắm DhM (m) để quy về cạnh ngang.
/// </summary>
public sealed record PnDist(string From, string To, double ValueM, double? SigmaMm = null, double? ZenithDeg = null, double? DhM = null);
/// <summary>Phương vị đo From→To (độ thập phân). SigmaSec: sai số riêng (″), trống = mα chung.</summary>
public sealed record PnAzimuth(string From, string To, double ValueDeg, double? SigmaSec = null);
/// <summary>
/// TL-19 (22/12/2026): hướng đo tại trạm Station tới Target trong vòng đo Set (số đọc bàn độ ngang, độ thập phân). Mỗi (trạm, vòng) có MỘT ẩn định hướng z:
/// r = α − z (mô hình Gauss–Markov chuẩn – góc suy từ cùng một vòng hướng tương quan ρ ≈ −0,5, không coi là độc lập). SigmaSec: sai số riêng (″),
/// trống = <see cref="PnOptions.SigmaDirSec"/> hoặc mβ/√2.
/// </summary>
public sealed record PnDirection(string Station, string Target, double ValueDeg, double? SigmaSec = null, string Set = "1");

/// <summary>
/// Projection: none · hn72 (Gauss, k0 = 1) · utm3 (VN-2000 múi 3°, k0 = 0,9999) · utm6 (VN-2000 múi 6°, k0 = 0,9996) – cải chính cạnh về mặt phẳng chiếu.
/// Surface: none · ellipsoid (về mặt ellipsoid từ độ cao trung bình khu đo) · height (về mặt có độ cao SurfaceHeightM).
/// StabilityMm: tiêu chuẩn ổn định Ds (mm). AutoDatum: loại dần mốc không ổn định khỏi định vị lưới tự do.
/// Slope: cạnh đo là cạnh nghiêng – quy về cạnh ngang: có Z → D = S·sinZ − A·S²·sinZ·cosZ, A = (1 − k/2)/R (độ cong Trái Đất + chiết quang k);
/// có Δh → D = √(S² − Δh²).
/// </summary>
public sealed record PnOptions(bool Free = false, double SigmaAngleSec = 5, double DistAMm = 3, double DistBPpm = 2, double SigmaAzSec = 1,
    string Projection = "none", string Surface = "none", double MeanHeightM = 0, double SurfaceHeightM = 0, double StabilityMm = 5, bool AutoDatum = true,
    bool Slope = false, double RefractionK = 0.13, bool AcceptPartial = true, bool AzimuthGeodetic = true, bool Legacy = false, double PrevSigmaMm = 0,
    bool DistQuadratic = false, double GeoidN = 0, double SigmaDirSec = 0);
// TL-19: SigmaDirSec – sai số trung phương một hướng (″); 0 = mβ/√2 (góc = hiệu hai hướng).
// Rà soát 22/12/2026 (mục THẤP): DistQuadratic – sai số cạnh √(a² + (b·D)²) thay cho a + b·D; GeoidN – dị thường độ cao N (m): quy cạnh về ellipsoid
// theo độ cao trắc địa h = H + N (H – độ cao thường / thủy chuẩn nhập vào); chỉ chế độ chuẩn.
// TL-16 (22/12/2026): PrevSigmaMm – sai số trung phương mỗi thành phần tọa độ chu kỳ trước (mm, 0 = coi như không sai số), dùng trong kiểm định ổn định mốc.
// 11/12/2026 (chủ dự án – chuẩn quốc tế và Việt Nam, sửa từ AitoMap): AzimuthGeodetic – phương vị đo là phương vị trắc địa (thiên văn / con quay / GNSS) → cộng
// góc hội tụ kinh tuyến + cải chính hướng (cần phép chiếu). Legacy = true: cách tính cũ (R = 6 371 km, không cải chính hướng, không kiểm định) – chỉ để
// đối chiếu số liệu HHMaps. Xem AitoMap docs/van-de-binh-sai/SUA_LOI_BINH_SAI.md.

/// <summary>
/// Kiểm định một trị đo (Baarda): R số thừa, W = v / (σ·√r), Mdb = 4,13·σ/√r (α0 = 0,1 %, β0 = 80 %). Kind: ANGLE · DIST · AZIMUTH · DH.
/// Spill (TL-14, lưới độ cao): |w| &gt; 3,29 nhưng không phải trị đo |w| lớn nhất – có thể do ảnh hưởng lan (đo tìm từng bước chỉ kết luận một trị đo mỗi lần).
/// </summary>
public sealed record ObsTest(string Kind, string Label, int Index, double V, double Sigma, double R, double W, double Mdb, bool Outlier, bool Spill = false);
/// <summary>Kiểm định toàn cục χ² = Σ(v/σ)², khoảng chấp nhận 95 % [Lo; Hi], Variance = χ²/bậc tự do.</summary>
public sealed record GlobalTest(double Stat, double Lo, double Hi, double Variance, bool Ok);

/// <summary>Tọa độ bình sai và sai số vị trí (m). Known: điểm có trong bảng tọa độ (gốc / gần đúng).</summary>
public sealed record PnCoord(string Point, double X, double Y, double Mx, double My, double Mp, bool Known, double Ea = 0, double Eb = 0, double Eaz = 0);
/// <summary>Độ lệch (m) giữa tọa độ bình sai tự do và tọa độ chu kỳ trước. Code: STABLE · UNSTABLE. InDatum: dùng định vị lưới.</summary>
/// <remarks>
/// TL-16 (chế độ chuẩn): SigmaDs – sai số trung phương của Ds theo phương dịch chuyển (m); TStat = d_iᵀQ_ii⁺d_i / (h·Mo²) so với FCrit = F(1 − α; h, f), α = 5 %;
/// Significant – dịch chuyển có ý nghĩa thống kê (mốc thuộc nhóm đã qua kiểm định tương thích toàn cục thì không). Code: STABLE · UNSTABLE (có ý nghĩa và vượt Ds) ·
/// SIGNIFICANT (có ý nghĩa, Ds trong tiêu chuẩn) · OVER_LIMIT (vượt tiêu chuẩn Ds TCVN – tiêu chí phụ – nhưng chưa có ý nghĩa thống kê).
/// </remarks>
public sealed record PnStability(string Point, double X0, double Y0, double Dx, double Dy, double Ds, bool Stable, bool InDatum, string Code, string Status,
    double SigmaDs = 0, double TStat = 0, double FCrit = 0, bool Significant = false);
/// <summary>Một bước kiểm định tương thích toàn cục (Pelzer): nhóm mốc, Ω = dᵀQ_d⁺d (″²·cofactor), h = hạng, T = Ω / (h·Mo²), FCrit = F(1 − α; h, f); Removed – mốc bị loại sau bước này.</summary>
public sealed record PnCongruenceStep(IReadOnlyList<string> Group, double Omega, int H, double T, double FCrit, bool Pass, string? Removed);
/// <summary>Kiểm định tương thích (ổn định) nhóm mốc lưới tự do; Found = tìm được nhóm ≥ 2 mốc tương thích.</summary>
public sealed record PnCongruence(double PrevSigmaMm, double Alpha, IReadOnlyList<PnCongruenceStep> Steps, bool Found);
/// <summary>Tương hỗ vị trí điểm: S, ms (m), 1/T (làm tròn trăm), phương vị (độ), mα (″).</summary>
public sealed record PnRelative(string From, string To, double S, double Ms, double RelInv, double AzDeg, double MaSec);
public sealed record PnAngleRes(int Index, string Left, string Mid, string Right, double ObsDeg, double VSec, double AdjDeg, double SigmaSec, double CorrSec = 0);
/// <summary>CorrSlope: cải chính nghiêng về cạnh ngang (m); CorrEll / CorrProj: số cải chính về mặt chiếu (m); null = không hiệu chỉnh. V (m) là số hiệu chỉnh bình sai.</summary>
public sealed record PnDistRes(int Index, string From, string To, double ObsM, double? CorrEll, double? CorrProj, double VM, double AdjM, double SigmaMm, double? CorrSlope = null);
/// <summary>TL-19: hướng – trị đo, cải chính hướng (″), số hiệu chỉnh (″), trị bình sai (đã trừ định hướng: số đọc), định hướng z của vòng (độ).</summary>
public sealed record PnDirRes(int Index, string Station, string Target, string Set, double ObsDeg, double CorrSec, double VSec, double AdjDeg, double SigmaSec, double OrientDeg);
public sealed record PnAzimuthRes(int Index, string From, string To, double ObsDeg, double VSec, double AdjDeg, double SigmaSec, double ConvSec = 0, double CorrSec = 0);
/// <summary>Kind: STATION (khép vòng tại điểm) · TRIANGLE · FIXED (khép góc cố định giữa các điểm có tọa độ). Points: với FIXED theo thứ tự trái–giữa–phải.</summary>
public sealed record PnClosure(string Kind, IReadOnlyList<string> Points, double WSec, double LimitSec, bool Ok);
public sealed record PnResult(bool Free, string Projection, double K0, string Surface, double MeanHeightM, double SurfaceHeightM,
    int Known, int NewPoints, int Angles, int Distances, int AzimuthCount, double SigmaAngleSec, double DistAMm, double DistBPpm, double SigmaAzSec,
    IReadOnlyList<PnPoint> Initial, IReadOnlyList<PnCoord> Points, IReadOnlyList<PnStability> Stability, double StabilityMm, int Stable, int Unstable,
    IReadOnlyList<PnRelative> Relative, double Mo, int Dof, int Iterations,
    PnCoord? WeakPoint, PnCoord? BestPoint, PnRelative? WeakSide, PnRelative? BestSide, PnRelative? WeakAz, PnRelative? BestAz,
    IReadOnlyList<PnAngleRes> AngleRes, IReadOnlyList<PnDistRes> DistRes, IReadOnlyList<PnAzimuthRes> AzimuthRes, IReadOnlyList<PnClosure> Closures,
    IReadOnlyList<string> Warnings, IReadOnlyList<string> Steps, bool Slope = false, double RefractionK = 0.13,
    bool Standard = false, bool AzimuthGeodetic = false, string Ellipsoid = "", GlobalTest? Global = null, IReadOnlyList<ObsTest>? Tests = null,
    PnCongruence? Congruence = null, bool DistQuadratic = false, double GeoidN = 0,
    IReadOnlyList<PnDirRes>? DirRes = null, int DirectionCount = 0, int SetCount = 0);

/// <summary>
/// Bình sai lưới khống chế mặt bằng theo mẫu HHMaps 2019 (chủ dự án 28/11/2026) – góc, cạnh, phương vị; bình sai gián tiếp chặt chẽ lặp Gauss–Newton
/// (TCVN 9398:2012 mục 6.8). Trọng số p = mβ²/σ² ⇒ Mo = √([pvv]/(n − k)) có đơn vị giây như sai số đo góc; Mx = Mo·√Qxx.
/// Phụ thuộc: điểm gốc cố định (1 điểm gốc + phương vị đo, hoặc ≥ 2 điểm gốc). Tự do: định vị theo các điểm có tọa độ (ràng buộc tối thiểu
/// tịnh tiến + xoay: tổng độ lệch và mô-men xoay của nhóm định vị bằng 0), Ds = √(Dx² + Dy²) so với tiêu chuẩn ổn định; mốc vượt tiêu chuẩn
/// bị loại dần khỏi nhóm định vị (TCVN 9399:2012 mục 8.2 – Phụ lục C). Cải chính cạnh UTM/Gauss: k = k0·(1 + ym²/2R²), R = 6 371 km (như HHMaps);
/// giới hạn khép = 2 lần sai số trung phương (TCVN 9398:2012 mục 4.5).
/// </summary>
public static class PlanNet
{
    public const double EarthR = 6371000;
    private const double Rho = 180 * 3600 / Math.PI;

    private static double Norm360(double d) { var x = d % 360; return x < 0 ? x + 360 : x; }
    private static double Wrap180(double d) { var x = (d + 180) % 360; if (x < 0) x += 360; return x - 180; }
    /// <summary>Phương vị P→Q (độ), tọa độ (X Bắc, Y Đông).</summary>
    public static double Az((double X, double Y) p, (double X, double Y) q) => Norm360(Math.Atan2(q.Y - p.Y, q.X - p.X) * 180 / Math.PI);

    public static double K0Of(string? proj) => (proj ?? "").ToLowerInvariant() switch { "utm3" => 0.9999, "utm6" => 0.9996, "hn72" => 1, _ => 0 };

    /// <summary>Hệ số tỷ lệ trung bình trên cạnh (Gauss/UTM): k0·(1 + (y1² + y1·y2 + y2²)/(6R²)), y = Y − 500 000.</summary>
    public static double LineScale((double X, double Y) p, (double X, double Y) q, double k0)
    {
        double y1 = p.Y - 500000, y2 = q.Y - 500000;
        return k0 * (1 + (y1 * y1 + y1 * y2 + y2 * y2) / (6 * EarthR * EarthR));
    }

    // ---------------- chuẩn (11/12/2026): thống kê + hình học ellipsoid (trùng từng bit bản C++ AitoMap net_adjust.cpp)
    /// <summary>ln Γ(x) – Lanczos (g = 7, 9 hệ số).</summary>
    public static double LnGamma(double x)
    {
        double[] c = [0.99999999999980993, 676.5203681218851, -1259.1392167224028, 771.32342877765313, -176.61502916214059,
            12.507343278686905, -0.13857109526572012, 9.9843695780195716e-6, 1.5056327351493116e-7];
        x -= 1;
        var s = c[0];
        for (var i = 1; i < 9; i++) s += c[i] / (x + i);
        var t = x + 7.5;
        return 0.5 * Math.Log(2 * Math.PI) + (x + 0.5) * Math.Log(t) - t + Math.Log(s);
    }
    /// <summary>Hàm gamma chính quy dưới P(a, x) (chuỗi / liên phân số – Numerical Recipes).</summary>
    public static double GammaP(double a, double x)
    {
        if (x <= 0) return 0;
        var gln = LnGamma(a);
        if (x < a + 1)
        {
            double ap = a, sum = 1 / a, del = sum;
            for (var n = 0; n < 1000; n++) { ap += 1; del *= x / ap; sum += del; if (Math.Abs(del) < Math.Abs(sum) * 1e-15) break; }
            return sum * Math.Exp(-x + a * Math.Log(x) - gln);
        }
        double b = x + 1 - a, c = 1 / 1e-300, d = 1 / b, h = d;
        for (var i = 1; i < 1000; i++)
        {
            var an = -i * (i - a); b += 2;
            d = an * d + b; if (Math.Abs(d) < 1e-300) d = 1e-300;
            c = b + an / c; if (Math.Abs(c) < 1e-300) c = 1e-300;
            d = 1 / d; var del = d * c; h *= del;
            if (Math.Abs(del - 1) < 1e-15) break;
        }
        return 1 - Math.Exp(-x + a * Math.Log(x) - gln) * h;
    }
    /// <summary>Phân vị χ²(dof) mức p (chia đôi).</summary>
    public static double Chi2Inv(double p, int dof)
    {
        double lo = 0, hi = Math.Max(10.0, dof + 20 * Math.Sqrt(2.0 * dof) + 50);
        for (var i = 0; i < 200; i++) { var m = (lo + hi) / 2; if (GammaP(dof / 2.0, m / 2) < p) lo = m; else hi = m; }
        return (lo + hi) / 2;
    }
    public const double BaardaW = 3.29, BaardaDelta = 4.13;

    /// <summary>
    /// Hình học ellipsoid cho lưới trên mặt chiếu ngang (Gauss–Krüger / UTM / TM-3): X Bắc, Y Đông, E0 = 500 000. Kinh tuyến trục lấy 105° (chỉ hiệu Δλ có nghĩa).
    /// Cạnh trắc địa: Vincenty. Cải chính hướng, góc hội tụ, tỷ lệ cạnh chính xác (dây cung lưới / cạnh trắc địa), bán kính cong theo phương cạnh R_α.
    /// </summary>
    public sealed class GeoRed
    {
        private readonly double _a, _f; private readonly AitoGSM.Domain.GeoConvert.TransverseMercator _tm;
        public GeoRed(double a, double f, double k0) { _a = a; _f = f; _tm = new AitoGSM.Domain.GeoConvert.TransverseMercator(new AitoGSM.Domain.GeoConvert.Ellipsoid("", a, f), 0, 105, k0, 500000, 0); }
        private (double Lat, double Lon) Ll((double X, double Y) p) => _tm.Inverse(p.Y, p.X);
        public bool Geodesic(double lat1, double lon1, double lat2, double lon2, out double s, out double az1)
        {
            double a = _a, f = _f;
            double b = a * (1 - f), L = (lon2 - lon1) * Math.PI / 180;
            double U1 = Math.Atan((1 - f) * Math.Tan(lat1 * Math.PI / 180)), U2 = Math.Atan((1 - f) * Math.Tan(lat2 * Math.PI / 180));
            double sU1 = Math.Sin(U1), cU1 = Math.Cos(U1), sU2 = Math.Sin(U2), cU2 = Math.Cos(U2);
            double lam = L, sl = 0, cl = 0, ss = 0, cs = 0, sig = 0, ca2 = 0, c2sm = 0;
            for (var it = 0; it < 200; it++)
            {
                sl = Math.Sin(lam); cl = Math.Cos(lam);
                ss = Math.Sqrt(Sq(cU2 * sl) + Sq(cU1 * sU2 - sU1 * cU2 * cl));
                if (ss == 0) { s = 0; az1 = 0; return true; }
                cs = sU1 * sU2 + cU1 * cU2 * cl; sig = Math.Atan2(ss, cs);
                var sa = cU1 * cU2 * sl / ss; ca2 = 1 - sa * sa;
                c2sm = ca2 != 0 ? cs - 2 * sU1 * sU2 / ca2 : 0;
                var C = f / 16 * ca2 * (4 + f * (4 - 3 * ca2));
                var lp = lam;
                lam = L + (1 - C) * f * sa * (sig + C * ss * (c2sm + C * cs * (-1 + 2 * c2sm * c2sm)));
                if (Math.Abs(lam - lp) < 1e-14) break;
            }
            var u2 = ca2 * (a * a - b * b) / (b * b);
            double A = 1 + u2 / 16384 * (4096 + u2 * (-768 + u2 * (320 - 175 * u2))), B = u2 / 1024 * (256 + u2 * (-128 + u2 * (74 - 47 * u2)));
            var ds = B * ss * (c2sm + B / 4 * (cs * (-1 + 2 * c2sm * c2sm) - B / 6 * c2sm * (-3 + 4 * ss * ss) * (-3 + 4 * c2sm * c2sm)));
            s = b * A * (sig - ds);
            az1 = Norm360(Math.Atan2(cU2 * sl, cU1 * sU2 - sU1 * cU2 * cl) * 180 / Math.PI);
            return double.IsFinite(s);
        }
        /// <summary>Phương vị lưới của hướng Bắc thật tại điểm (độ) = góc hội tụ kinh tuyến.</summary>
        public double NorthBearing(double lat, double lon)
        {
            const double h = 1e-5;
            var (e1, n1) = _tm.Forward(lat - h, lon); var (e2, n2) = _tm.Forward(lat + h, lon);
            return Math.Atan2(e2 - e1, n2 - n1) * 180 / Math.PI;
        }
        /// <summary>Cải chính hướng (″): phương vị lưới dây cung − phương vị lưới tiếp tuyến đường trắc địa tại A.</summary>
        public double DirCorrSec((double X, double Y) A, (double X, double Y) B)
        {
            var (la1, lo1) = Ll(A); var (la2, lo2) = Ll(B);
            if (!Geodesic(la1, lo1, la2, lo2, out _, out var az)) return 0;
            return Wrap180(Az(A, B) - (az + NorthBearing(la1, lo1))) * 3600;
        }
        /// <summary>Tỷ lệ cạnh: dây cung trên mặt chiếu / cạnh trắc địa.</summary>
        public double LineScale((double X, double Y) A, (double X, double Y) B)
        {
            var (la1, lo1) = Ll(A); var (la2, lo2) = Ll(B);
            if (!Geodesic(la1, lo1, la2, lo2, out var s, out _) || s <= 0) return 1;
            return Math.Sqrt((B.X - A.X) * (B.X - A.X) + (B.Y - A.Y) * (B.Y - A.Y)) / s;
        }
        /// <summary>R_α = M·N / (N cos²α + M sin²α) tại vĩ độ giữa cạnh.</summary>
        public double RadiusAlong((double X, double Y) A, (double X, double Y) B)
        {
            var (la1, lo1) = Ll(A); var (la2, lo2) = Ll(B);
            Geodesic(la1, lo1, la2, lo2, out _, out var az);
            double e2 = _f * (2 - _f), ph = (la1 + la2) / 2 * Math.PI / 180, w = 1 - e2 * Sq(Math.Sin(ph));
            double M = _a * (1 - e2) / (w * Math.Sqrt(w)), N = _a / Math.Sqrt(w), al = az * Math.PI / 180;
            return M * N / (N * Sq(Math.Cos(al)) + M * Sq(Math.Sin(al)));
        }
        public double ConvergenceAt((double X, double Y) P) { var (la, lo) = Ll(P); return NorthBearing(la, lo); }
    }

    /// <summary>Cạnh nghiêng → cạnh ngang ở ĐỘ CAO TRUNG BÌNH CẠNH (Rüeger): S·sin z − (1 − k)/2·S²·sin z·cos z / R; theo Δh: √(S² − Δh²).</summary>
    public static double HorizontalStd(PnDist d, double k)
    {
        if (d.ZenithDeg is { } z)
        {
            double zr = z * Math.PI / 180, S = d.ValueM;
            return S * Math.Sin(zr) - (1 - k) / 2 * S * S * Math.Sin(zr) * Math.Cos(zr) / EarthR;
        }
        if (d.DhM is { } h) return Math.Sqrt(d.ValueM * d.ValueM - h * h);
        return d.ValueM;
    }

    public static PnResult Adjust(IReadOnlyList<PnPoint> pointsIn, IReadOnlyList<PnAngle> anglesIn, IReadOnlyList<PnDist> distsIn, IReadOnlyList<PnAzimuth> azIn, PnOptions o,
        IReadOnlyList<PnDirection>? dirIn = null)
    {
        if (!(o.SigmaAngleSec > 0)) throw new ToolException(Lx.T("Sai số đo góc mβ phải dương.", "The angle standard deviation mβ must be positive."));
        if (!(o.DistAMm > 0) || o.DistBPpm < 0) throw new ToolException(Lx.T("Sai số đo cạnh: a phải dương, b không âm.", "Distance standard deviation: a must be positive, b non-negative."));
        if (azIn.Count > 0 && !(o.SigmaAzSec > 0)) throw new ToolException(Lx.T("Sai số phương vị phải dương.", "The azimuth standard deviation must be positive."));
        if (o.Free && (!double.IsFinite(o.PrevSigmaMm) || o.PrevSigmaMm < 0)) throw new ToolException(Lx.T("Sai số tọa độ chu kỳ trước không được âm.", "The previous-epoch coordinate accuracy must not be negative."));
        if (o.Free && !(o.StabilityMm > 0)) throw new ToolException(Lx.T("Tiêu chuẩn ổn định Ds phải dương.", "The stability criterion Ds must be positive."));
        var k0 = K0Of(o.Projection);
        var proj = k0 > 0 ? o.Projection.ToLowerInvariant() : "none";
        var surface = (o.Surface ?? "none").ToLowerInvariant() is "ellipsoid" or "height" ? o.Surface!.ToLowerInvariant() : "none";

        // ---------------- kiểm tra và chuẩn hóa số liệu
        static string N(string? s) => s?.Trim() ?? "";
        var angles = new List<PnAngle>();
        for (var i = 0; i < anglesIn.Count; i++)
        {
            var a = anglesIn[i];
            string l = N(a.Left), m = N(a.Mid), r = N(a.Right);
            if (l.Length == 0 || m.Length == 0 || r.Length == 0) throw new ToolException(Lx.T($"Góc {i + 1}: thiếu tên điểm.", $"Angle {i + 1}: missing point name."));
            if (l == m || r == m || l == r) throw new ToolException(Lx.T($"Góc {i + 1} ({l}–{m}–{r}): tên điểm trùng nhau.", $"Angle {i + 1} ({l}–{m}–{r}): repeated point name."));
            if (!double.IsFinite(a.ValueDeg) || a.ValueDeg < 0 || a.ValueDeg >= 360) throw new ToolException(Lx.T($"Góc {i + 1} ({l}–{m}–{r}): giá trị phải trong [0°, 360°).", $"Angle {i + 1} ({l}–{m}–{r}): value must be in [0°, 360°)."));
            if (a.SigmaSec is { } s && !(s > 0)) throw new ToolException(Lx.T($"Góc {i + 1}: sai số riêng phải dương.", $"Angle {i + 1}: its own standard deviation must be positive."));
            angles.Add(new PnAngle(l, m, r, a.ValueDeg, a.SigmaSec));
        }
        var dists = new List<PnDist>();
        for (var i = 0; i < distsIn.Count; i++)
        {
            var d = distsIn[i];
            string f = N(d.From), t = N(d.To);
            if (f.Length == 0 || t.Length == 0) throw new ToolException(Lx.T($"Cạnh {i + 1}: thiếu tên điểm.", $"Distance {i + 1}: missing point name."));
            if (f == t) throw new ToolException(Lx.T($"Cạnh {i + 1}: điểm đầu và điểm cuối trùng nhau ({f}).", $"Distance {i + 1}: from and to point are the same ({f})."));
            if (!double.IsFinite(d.ValueM) || !(d.ValueM > 0)) throw new ToolException(Lx.T($"Cạnh {i + 1} ({f}–{t}): chiều dài phải dương.", $"Distance {i + 1} ({f}–{t}): length must be positive."));
            if (d.SigmaMm is { } s && !(s > 0)) throw new ToolException(Lx.T($"Cạnh {i + 1}: sai số riêng phải dương.", $"Distance {i + 1}: its own standard deviation must be positive."));
            if (o.Slope)
            {
                if (d.ZenithDeg is { } z && !(z > 0 && z < 180))
                    throw new ToolException(Lx.T($"Cạnh {i + 1} ({f}–{t}): góc thiên đỉnh phải trong khoảng (0°, 180°).", $"Distance {i + 1} ({f}–{t}): the zenith angle must be within (0°, 180°)."));
                if (d.DhM is { } h && !(double.IsFinite(h) && Math.Abs(h) < d.ValueM))
                    throw new ToolException(Lx.T($"Cạnh {i + 1} ({f}–{t}): chênh cao phải nhỏ hơn cạnh nghiêng.", $"Distance {i + 1} ({f}–{t}): the height difference must be smaller than the slope distance."));
                if (d.ZenithDeg is null && d.DhM is null)
                    throw new ToolException(Lx.T($"Cạnh nghiêng {i + 1} ({f}–{t}): cần góc thiên đỉnh Z hoặc chênh cao Δh để quy về cạnh ngang.",
                        $"Slope distance {i + 1} ({f}–{t}): a zenith angle Z or a height difference Δh is needed to reduce it to horizontal."));
            }
            dists.Add(new PnDist(f, t, d.ValueM, d.SigmaMm, o.Slope ? d.ZenithDeg : null, o.Slope ? d.DhM : null));
        }
        var azs = new List<PnAzimuth>();
        for (var i = 0; i < azIn.Count; i++)
        {
            var d = azIn[i];
            string f = N(d.From), t = N(d.To);
            if (f.Length == 0 || t.Length == 0) throw new ToolException(Lx.T($"Phương vị {i + 1}: thiếu tên điểm.", $"Azimuth {i + 1}: missing point name."));
            if (f == t) throw new ToolException(Lx.T($"Phương vị {i + 1}: điểm đầu và điểm cuối trùng nhau ({f}).", $"Azimuth {i + 1}: from and to point are the same ({f})."));
            if (!double.IsFinite(d.ValueDeg) || d.ValueDeg < 0 || d.ValueDeg >= 360) throw new ToolException(Lx.T($"Phương vị {i + 1} ({f}–{t}): giá trị phải trong [0°, 360°).", $"Azimuth {i + 1} ({f}–{t}): value must be in [0°, 360°)."));
            if (d.SigmaSec is { } s && !(s > 0)) throw new ToolException(Lx.T($"Phương vị {i + 1}: sai số riêng phải dương.", $"Azimuth {i + 1}: its own standard deviation must be positive."));
            azs.Add(new PnAzimuth(f, t, d.ValueDeg, d.SigmaSec));
        }
        // ---- TL-19: hướng đo theo vòng
        if (!double.IsFinite(o.SigmaDirSec) || o.SigmaDirSec < 0) throw new ToolException(Lx.T("Sai số hướng không được âm.", "The direction standard deviation must not be negative."));
        var dirs = new List<PnDirection>(); var dirRow = new List<int>(); var preWarn = new List<string>();
        for (var i = 0; i < (dirIn?.Count ?? 0); i++)
        {
            var d = dirIn![i];
            string st = N(d.Station), tg = N(d.Target), sk = N(d.Set) is { Length: > 0 } x ? x : "1";
            if (st.Length == 0 || tg.Length == 0) throw new ToolException(Lx.T($"Hướng {i + 1}: thiếu tên điểm.", $"Direction {i + 1}: missing point name."));
            if (st == tg) throw new ToolException(Lx.T($"Hướng {i + 1}: trạm đo và điểm ngắm trùng nhau ({st}).", $"Direction {i + 1}: station and target are the same ({st})."));
            if (!double.IsFinite(d.ValueDeg) || d.ValueDeg < 0 || d.ValueDeg >= 360) throw new ToolException(Lx.T($"Hướng {i + 1} ({st}→{tg}): giá trị phải trong [0°, 360°).", $"Direction {i + 1} ({st}→{tg}): value must be in [0°, 360°)."));
            if (d.SigmaSec is { } s && !(s > 0)) throw new ToolException(Lx.T($"Hướng {i + 1}: sai số riêng phải dương.", $"Direction {i + 1}: its own standard deviation must be positive."));
            if (dirs.Any(q => q.Station == st && q.Set == sk && q.Target == tg))
                throw new ToolException(Lx.T($"Hướng {i + 1}: vòng {sk} tại trạm {st} ngắm {tg} hai lần.", $"Direction {i + 1}: set {sk} at station {st} sights {tg} twice."));
            dirs.Add(new PnDirection(st, tg, d.ValueDeg, d.SigmaSec, sk)); dirRow.Add(i);
        }
        void DropShortSets()
        {
            foreach (var g in dirs.GroupBy(d => (d.Station, d.Set)).Where(g => g.Count() < 2).ToList())
            {
                preWarn.Add(Lx.T($"Vòng hướng {g.Key.Set} tại trạm {g.Key.Station} chỉ có 1 hướng – không có trị đo thừa nào (ẩn định hướng hấp thụ hết), bỏ qua.",
                    $"Direction set {g.Key.Set} at station {g.Key.Station} has only 1 direction – no redundancy (absorbed by the orientation unknown), skipped."));
                for (var k = dirs.Count - 1; k >= 0; k--) if (dirs[k].Station == g.Key.Station && dirs[k].Set == g.Key.Set) { dirs.RemoveAt(k); dirRow.RemoveAt(k); }
            }
        }
        DropShortSets();
        if (angles.Count + dists.Count + azs.Count + dirs.Count == 0) throw new ToolException(Lx.T("Chưa có trị đo (góc, hướng, cạnh, phương vị).", "No observations (angles, directions, distances, azimuths)."));
        var names = angles.SelectMany(a => new[] { a.Left, a.Mid, a.Right }).Concat(dists.SelectMany(d => new[] { d.From, d.To }))
            .Concat(azs.SelectMany(d => new[] { d.From, d.To })).Concat(dirs.SelectMany(d => new[] { d.Station, d.Target })).Distinct().OrderBy(x => x, NameOrder.Instance).ToList();
        var known = new Dictionary<string, (double X, double Y)>();
        var initial = new List<PnPoint>();
        foreach (var p in pointsIn)
        {
            var nm = N(p.Point);
            if (nm.Length == 0) continue;
            if (!double.IsFinite(p.X) || !double.IsFinite(p.Y)) throw new ToolException(Lx.T($"Tọa độ điểm {nm} không hợp lệ.", $"Invalid coordinates for point {nm}."));
            if (!known.TryAdd(nm, (p.X, p.Y))) throw new ToolException(Lx.T($"Điểm {nm} khai hai lần trong bảng tọa độ.", $"Point {nm} is listed twice in the coordinate table."));
            initial.Add(new PnPoint(nm, p.X, p.Y));
        }
        if (!double.IsFinite(o.GeoidN) || Math.Abs(o.GeoidN) > 200) throw new ToolException(Lx.T("Dị thường độ cao N phải trong khoảng ±200 m.", "The geoid undulation N must be within ±200 m."));
        // tọa độ Y kèm số hiệu múi (vd. 18 577 440 m) – phép chiếu tính với E0 = 500 000 m nên Y phải trong (0; 1 000 000)
        if (k0 > 0 && known.FirstOrDefault(kv => kv.Value.Y is <= 0 or >= 1_000_000) is { Key: not null } zoneBad)
            throw new ToolException(Lx.T($"Tọa độ Y của điểm {zoneBad.Key} = {zoneBad.Value.Y:0.###} m nằm ngoài (0; 1 000 000) – có vẻ đang kèm số hiệu múi; bỏ số hiệu múi (vd. 18 577 440 → 577 440) trước khi cải chính cạnh về mặt chiếu.",
                $"The Y coordinate of point {zoneBad.Key} = {zoneBad.Value.Y:0.###} m is outside (0; 1,000,000) – it seems to include a zone prefix; remove the zone number (e.g. 18,577,440 → 577,440) before reducing to the projection."));
        var warnings = new List<string>(); var steps = new List<string>();
        // 03/12/2026 (chủ dự án): kiểm tra điều kiện trước – phần không đạt (điểm gốc thừa, lưới hở, điểm thiếu trị đo) được tách ra, chỉ rõ dòng;
        // người dùng xác nhận (AcceptPartial) thì bình sai phần đạt, không thì trả danh sách vị trí cần sửa
        // TL-19: kiểm tra trước bình sai dùng góc suy từ vòng hướng (hướng đầu vòng → từng hướng) – chỉ cho liên thông / tọa độ gần đúng / khép;
        // vị trí lỗi trỏ về dòng bảng hướng ("dir")
        var nA0 = angles.Count;
        var derived0 = DerivedAngles(dirs, out var derivedRows0); var dirRow0 = dirRow.ToList();
        var set = new PnSet { A = [.. angles, .. derived0], D = dists, Z = azs, Names = names };
        var screen = Screen(set, known, initial, pointsIn, o);
        angles = [.. set.A.Where((_, k) => set.Ai[k] < nA0)]; dists = set.D; azs = set.Z; names = set.Names;
        if (dirs.Count > 0)
        {
            var keepN = names.ToHashSet();
            for (var k = dirs.Count - 1; k >= 0; k--) if (!keepN.Contains(dirs[k].Station) || !keepN.Contains(dirs[k].Target)) { dirs.RemoveAt(k); dirRow.RemoveAt(k); }
            DropShortSets();
            var keptDerived = set.Ai.Count(k => k >= nA0);
            screen = screen with
            {
                ObsTotal = screen.ObsTotal - derived0.Count + (dirIn?.Count ?? 0), ObsKept = screen.ObsKept - keptDerived + dirs.Count,
                Issues = [.. screen.Issues.Select(x => x with { Refs = [.. x.Refs.SelectMany(r => r.Table == "angle" && r.Row >= nA0
                    ? derivedRows0[r.Row - nA0].Select(z => new NetRef("dir", dirRow0[z])) : [r]).Distinct()] })],
            };
        }
        if (screen.Issues.Count > 0 && !o.AcceptPartial) throw new NetNeedsConfirmException(screen);
        warnings.AddRange(preWarn);
        warnings.AddRange(screen.Issues.Select(x => x.Message));

        if (!o.Free)
        {
            if (known.Count == 0) throw new ToolException(Lx.T("Bình sai phụ thuộc cần ít nhất 1 điểm gốc có tọa độ.", "A dependent adjustment needs at least 1 fixed point with coordinates."));
            if (known.Count == 1 && azs.Count == 0) throw new ToolException(Lx.T("Chỉ có 1 điểm gốc: cần thêm phương vị đo (hoặc thêm điểm gốc thứ hai) để định hướng lưới.",
                "Only 1 fixed point: add a measured azimuth (or a second fixed point) to orient the network."));
            if (known.Count == 1 && dists.Count == 0) throw new ToolException(Lx.T("Chỉ có 1 điểm gốc: cần ít nhất một cạnh đo để xác định tỷ lệ.", "Only 1 fixed point: at least one measured distance is needed for the scale."));
        }
        else
        {
            if (known.Count < 2) throw new ToolException(Lx.T("Bình sai tự do cần ít nhất 2 điểm có tọa độ (chu kỳ trước / gần đúng) để định vị lưới.",
                "A free adjustment needs at least 2 points with (previous-epoch / approximate) coordinates to position the network."));
            if (dists.Count == 0) throw new ToolException(Lx.T("Lưới tự do cần ít nhất một cạnh đo để xác định tỷ lệ.", "A free network needs at least one measured distance for the scale."));
        }
        if (o.Free && azs.Count > 0) warnings.Add(Lx.T("Lưới tự do có phương vị đo: hướng lưới theo phương vị đo, nhóm mốc chỉ định vị tịnh tiến.",
            "Free network with measured azimuths: the orientation follows the azimuths, the benchmarks only fix the translation."));

        // ---------------- tọa độ gần đúng, cải chính cạnh
        // cạnh nghiêng → cạnh ngang (trước khi tính tọa độ gần đúng)
        var std2 = !o.Legacy;   // chế độ chuẩn
        var slopeCorr = dists.Select(d => o.Slope ? (double?)((std2 ? HorizontalStd(d, o.RefractionK) : Horizontal(d, o.RefractionK)) - d.ValueM) : null).ToArray();
        var hDists = dists.Select((d, i) => slopeCorr[i] is { } c0 ? d with { ValueM = d.ValueM + c0 } : d).ToList();
        // hình học ellipsoid (chế độ chuẩn, có phép chiếu): VN-2000 → WGS-84, HN-72 → Krasovsky
        GeoRed? geo = std2 && k0 > 0 ? (proj == "hn72" ? new GeoRed(6378245.0, 1 / 298.3, k0) : new GeoRed(6378137.0, 1 / 298.257223563, k0)) : null;
        var azGeo = std2 && o.AzimuthGeodetic && geo is not null && azs.Count > 0;
        if (std2 && o.AzimuthGeodetic && geo is null && azs.Count > 0)
            warnings.Add(Lx.T("Phương vị đo khai là phương vị trắc địa nhưng chưa chọn phép chiếu (Cải chính cạnh) – không tính được góc hội tụ kinh tuyến; đang coi là phương vị toạ độ (lưới).",
                "Azimuths are declared geodetic but no projection is selected (distance reduction) – the meridian convergence cannot be computed; treating them as grid azimuths."));
        // độ cao từng cạnh: chế độ chuẩn + cạnh nghiêng → độ cao điểm suy từ đo cao lượng giác Δh = S·cos z + (1 − k)·S²·sin²z / 2R (hoặc Δh nhập),
        // mỗi phần lưới liên thông dịch cho trung bình = độ cao TB khu đo; cạnh dùng độ cao trung bình hai đầu
        var lineH = Enumerable.Repeat(o.MeanHeightM, dists.Count).ToArray();
        if (std2 && o.Slope)
        {
            var adjH = new Dictionary<string, List<(string to, double dh)>>();
            foreach (var d in dists)
            {
                if (d.DhM is null && d.ZenithDeg is null) continue;
                var zr = d.ZenithDeg is { } zz ? zz * Math.PI / 180 : 0;
                var dh = d.DhM is { } hh0 ? hh0 : d.ValueM * Math.Cos(zr) + (1 - o.RefractionK) * Sq(d.ValueM * Math.Sin(zr)) / (2 * EarthR);
                if (!adjH.TryGetValue(d.From, out var lf)) adjH[d.From] = lf = new(); lf.Add((d.To, dh));
                if (!adjH.TryGetValue(d.To, out var lt)) adjH[d.To] = lt = new(); lt.Add((d.From, -dh));
            }
            var hh = new Dictionary<string, double>(); var comps = 0;
            foreach (var st in names)
            {
                if (!adjH.ContainsKey(st) || hh.ContainsKey(st)) continue;
                var comp = new List<string> { st }; hh[st] = 0;
                for (var h = 0; h < comp.Count; h++)
                    foreach (var e in adjH[comp[h]]) if (!hh.ContainsKey(e.to)) { hh[e.to] = hh[comp[h]] + e.dh; comp.Add(e.to); }
                double m = 0; foreach (var x in comp) m += hh[x]; m /= comp.Count;
                foreach (var x in comp) hh[x] += o.MeanHeightM - m;
                comps++;
            }
            for (var i = 0; i < dists.Count; i++) if (hh.ContainsKey(dists[i].From) && hh.ContainsKey(dists[i].To)) lineH[i] = (hh[dists[i].From] + hh[dists[i].To]) / 2;
            if (comps > 0 && surface != "none")
                steps.Add(Lx.T($"Độ cao {hh.Count} điểm suy từ đo cao lượng giác theo cạnh nghiêng, quy về độ cao TB khu đo; mỗi cạnh quy về mặt chiếu theo độ cao trung bình của chính cạnh đó.",
                    $"Heights of {hh.Count} points derived by trigonometric levelling along the slope distances, shifted to the mean site height; each line is reduced at its own mean height."));
        }
        var dirAng = DerivedAngles(dirs, out _);
        var coord = Provisional(names, known, [.. angles, .. dirAng], hDists, azs, out var computed);
        if (computed.Count > 0 && !o.Free) steps.Add(Lx.T($"Tọa độ gần đúng tự tính cho {computed.Count} điểm mới.", $"Approximate coordinates computed for {computed.Count} new points."));
        var distRed = new List<(double obs, double? ce, double? cp, double red)>();
        var angCorr = new double[angles.Count]; var azConv = new double[azs.Count]; var azCorr = new double[azs.Count];   // giây
        var angC = angles.ToList(); var azC = azs.ToList();   // trị đo đã quy về mặt chiếu (đưa vào bình sai)
        var dirCorr = new double[dirs.Count]; var dirC = dirs.ToList();   // TL-19: hướng + cải chính hướng (dây cung)
        void Reduce(Dictionary<string, (double X, double Y)> c)
        {
            distRed.Clear();
            for (var di = 0; di < hDists.Count; di++)
            {
                var d = hDists[di]; var Hl = lineH[di];
                double? ce = null, cp = null; var s = d.ValueM;
                if (!std2)
                {
                    if (surface == "ellipsoid") { ce = -s * o.MeanHeightM / (EarthR + o.MeanHeightM); s += ce.Value; }
                    else if (surface == "height") { ce = -s * (o.MeanHeightM - o.SurfaceHeightM) / (EarthR + o.MeanHeightM); s += ce.Value; }
                    if (k0 > 0) { cp = s * (LineScale(c[d.From], c[d.To], k0) - 1); s += cp.Value; }
                }
                else
                {
                    // cạnh ngang → ellipsoid: dây cung c0 = D / (1 + H/R_α), cung s0 = 2R_α·asin(c0 / 2R_α); → mặt có độ cao H0; → mặt chiếu theo tỷ lệ cạnh chính xác
                    var Ra = geo is not null ? geo.RadiusAlong(c[d.From], c[d.To]) : EarthR;
                    // độ cao trắc địa h = H + N (N – dị thường độ cao / độ cao geoid)
                    if (surface == "ellipsoid") { var c0 = s / (1 + (Hl + o.GeoidN) / Ra); ce = 2 * Ra * Math.Asin(c0 / (2 * Ra)) - s; s += ce.Value; }
                    else if (surface == "height") { ce = s * (Ra + o.SurfaceHeightM) / (Ra + Hl) - s; s += ce.Value; }
                    if (geo is not null) { cp = s * (geo.LineScale(c[d.From], c[d.To]) - 1); s += cp.Value; }
                }
                distRed.Add((d.ValueM, ce, cp, s));
            }
            if (geo is not null)
            {
                for (var i = 0; i < angles.Count; i++)
                {
                    var g = angles[i];
                    angCorr[i] = geo.DirCorrSec(c[g.Mid], c[g.Right]) - geo.DirCorrSec(c[g.Mid], c[g.Left]);
                    angC[i] = g with { ValueDeg = Norm360(g.ValueDeg + angCorr[i] / 3600) };
                }
                for (var i = 0; i < dirs.Count; i++)
                {
                    dirCorr[i] = geo.DirCorrSec(c[dirs[i].Station], c[dirs[i].Target]);
                    dirC[i] = dirs[i] with { ValueDeg = Norm360(dirs[i].ValueDeg + dirCorr[i] / 3600) };
                }
                if (azGeo)
                    for (var i = 0; i < azs.Count; i++)
                    {
                        azConv[i] = geo.ConvergenceAt(c[azs[i].From]) * 3600;
                        azCorr[i] = geo.DirCorrSec(c[azs[i].From], c[azs[i].To]);
                        azC[i] = azs[i] with { ValueDeg = Norm360(azs[i].ValueDeg + (azConv[i] + azCorr[i]) / 3600) };
                    }
            }
        }
        Reduce(coord);
        if (k0 > 0)
        {
            var maxDef = dists.Count == 0 ? 0 : dists.Max(d => Math.Abs(LineScale(coord[d.From], coord[d.To], k0) - 1));
            if (maxDef > 1.0 / 50000) warnings.Add(Lx.T($"Biến dạng chiều dài trên mặt chiếu tới 1/{Math.Round(1 / maxDef):0} > 1/50 000 – TCVN 9398:2012 mục 4.4 yêu cầu tính chuyển (đã cải chính cạnh); cân nhắc chọn kinh tuyến trục gần khu đo.",
                $"Projection length distortion up to 1/{Math.Round(1 / maxDef):0} > 1/50,000 – TCVN 9398:2012 §4.4 requires reduction (distances corrected); consider a central meridian closer to the site."));
        }
        // 03/12/2026: tọa độ kiểu VN-2000 xa kinh tuyến trục mà chưa cải chính cạnh → cạnh đo (mặt đất) không khớp tọa độ (mặt chiếu): kết quả lệch tới dm so với HHMaps
        if (k0 == 0 && known.Count > 0 && known.Values.All(c => c.X is > 500_000 and < 2_700_000 && c.Y is > 50_000 and < 950_000))
        {
            var ym = known.Values.Average(c => c.Y) - 500_000;
            var dist3 = Math.Abs(1 - 0.9999 * (1 + ym * ym / (2 * EarthR * EarthR)));
            if (dist3 > 1.0 / 50000)
                warnings.Add(Lx.T($"Chưa cải chính cạnh nhưng tọa độ có dạng VN-2000 và cách kinh tuyến trục ≈ {Math.Abs(ym) / 1000:0} km: nếu là múi 3° thì biến dạng chiều dài ≈ 1/{1 / dist3:0} – cạnh đo trên mặt đất không khớp tọa độ, kết quả có thể lệch tới hàng dm. Chọn \"VN-2000 (UTM – 3°)\" ở mục Cải chính cạnh.",
                    $"No distance reduction, yet the coordinates look like VN-2000 and lie ≈ {Math.Abs(ym) / 1000:0} km from the central meridian: for a 3° zone the length distortion is ≈ 1/{1 / dist3:0} – ground distances do not match the grid, results may be off by decimetres. Choose \"VN-2000 (UTM – 3°)\" under distance reduction."));
        }
        if (surface == "none" && Math.Abs(o.MeanHeightM) > 32 && o.MeanHeightM != 0)
            warnings.Add(Lx.T("Độ cao khu đo lớn hơn 32 m so với mặt chiếu – TCVN 9398:2012 mục 4.4 yêu cầu tính số hiệu chỉnh do độ cao.", "The site is more than 32 m above the projection surface – TCVN 9398:2012 §4.4 requires the height correction."));

        // ---------------- trọng số p = mβ²/σ²
        double mb = o.SigmaAngleSec;
        var sigA = angles.Select(a => a.SigmaSec ?? mb).ToArray();
        var sigD = dists.Select((d, i) => d.SigmaMm ?? (o.DistQuadratic
            ? Math.Sqrt(Sq(o.DistAMm) + Sq(o.DistBPpm * distRed[i].red / 1000))   // √(a² + (b·D)²)
            : o.DistAMm + o.DistBPpm * distRed[i].red / 1000)).ToArray();
        var sigZ = azs.Select(a => a.SigmaSec ?? o.SigmaAzSec).ToArray();
        var sigR = dirs.Select(d => d.SigmaSec ?? (o.SigmaDirSec > 0 ? o.SigmaDirSec : mb / Math.Sqrt(2))).ToArray();
        var setKeys = dirs.Select(d => (d.Station, d.Set)).Distinct().ToList();
        var setOf = dirs.Select(d => setKeys.IndexOf((d.Station, d.Set))).ToArray();
        var rb = dirs.Count > 0 ? new DirBlock(dirC, setOf, setKeys.Count, sigR) : null;

        var fixedSet = o.Free ? new HashSet<string>() : known.Keys.ToHashSet();
        var unknown = names.Where(x => !fixedSet.Contains(x)).ToList();
        if (unknown.Count == 0) throw new ToolException(Lx.T("Không có điểm cần xác định tọa độ.", "There is no point whose coordinates need to be determined."));
        var col = unknown.Select((x, i) => (x, i)).ToDictionary(t => t.x, t => 2 * t.i);
        int u = 2 * unknown.Count, n = angles.Count + dists.Count + azs.Count + dirs.Count;
        var defect = o.Free ? (azs.Count > 0 ? 2 : 3) : 0;
        var dof = n - u - setKeys.Count + defect;   // TL-19: mỗi vòng hướng thêm một ẩn định hướng
        if (dof <= 0) throw new ToolException(Lx.T($"Lưới không có trị đo thừa ({n} trị đo, {u + setKeys.Count} ẩn{(o.Free ? $", thiếu hạng {defect}" : "")}) – cần đo thêm.",
            $"The network has no redundant observations ({n} observations, {u + setKeys.Count} unknowns{(o.Free ? $", datum defect {defect}" : "")}) – more measurements are needed."));

        var datum = o.Free ? known.Keys.OrderBy(x => x, NameOrder.Instance).ToList() : [];
        // chế độ chuẩn: cải chính tính từ toạ độ gần đúng → bình sai → tính lại theo toạ độ bình sai tới khi ổn định (≤ 0,01 mm / 0,0001″)
        if (geo is not null || (std2 && surface != "none"))
        {
            for (var pass = 0; pass < 4; pass++)
            {
                var s0 = Solve(coord, known, col, u, angC, dists, azC, distRed, sigA, sigD, sigZ, mb, o.Free ? datum : null, azs.Count > 0, rb: rb);
                var oldRed = distRed.ToList(); var oldA = (double[])angCorr.Clone(); var oldZ = (double[])azCorr.Clone(); var oldC = (double[])azConv.Clone(); var oldR = (double[])dirCorr.Clone();
                Reduce(s0.Coord); coord = s0.Coord;
                double ch = 0;
                for (var i = 0; i < distRed.Count; i++) ch = Math.Max(ch, Math.Abs(distRed[i].red - oldRed[i].red) * 1e5);
                for (var i = 0; i < angCorr.Length; i++) ch = Math.Max(ch, Math.Abs(angCorr[i] - oldA[i]) * 1e4);
                for (var i = 0; i < azCorr.Length; i++) ch = Math.Max(ch, Math.Abs(azCorr[i] + azConv[i] - oldZ[i] - oldC[i]) * 1e4);
                for (var i = 0; i < dirCorr.Length; i++) ch = Math.Max(ch, Math.Abs(dirCorr[i] - oldR[i]) * 1e4);
                if (ch <= 1) break;
            }
        }
        var excluded = new List<string>();
        Solution sol;
        // TL-16 (chế độ chuẩn): kiểm định tương thích toàn cục (Pelzer) chọn nhóm mốc ổn định trước, tiêu chuẩn Ds (TCVN 9399:2012) là tiêu chí phụ
        var stdFree = o.Free && std2;
        var benches = o.Free ? known.Keys.Where(col.ContainsKey).OrderBy(x => x, NameOrder.Instance).ToList() : [];
        var kdef = azs.Count > 0 ? 2 : 3;
        var cPrev = Sq(o.PrevSigmaMm / mb);
        PnCongruence? congr = null; Solution? pre = null;
        if (stdFree && benches.Count >= 2)
        {
            pre = Solve(coord, known, col, u, angC, dists, azC, distRed, sigA, sigD, sigZ, mb, datum, azs.Count > 0, benches, rb: rb);
            var (dB, qB, gB) = BenchState(pre, benches, known, col, kdef, cPrev, datum);
            var (grp, cs, found) = NetCongruence.Find(benches, dB, qB, gB, pre.Pvv / dof, dof, o.AutoDatum);
            congr = new PnCongruence(o.PrevSigmaMm, NetCongruence.Alpha, cs, found);
            foreach (var c in cs)
                steps.Add(Lx.T($"Kiểm định tương thích nhóm {string.Join(", ", c.Group)}: Ω = {c.Omega:0.000}, h = {c.H}, T = Ω/(h·Mo²) = {c.T:0.000} {(c.Pass ? "≤" : ">")} F(95 %; {c.H}, {dof}) = {c.FCrit:0.000}"
                        + (c.Pass ? " – nhóm ổn định." : c.Removed is null ? " – không đạt." : $" – không đạt, loại {c.Removed} (đóng góp lớn nhất)."),
                    $"Congruence test of {string.Join(", ", c.Group)}: Ω = {c.Omega:0.000}, h = {c.H}, T = Ω/(h·Mo²) = {c.T:0.000} {(c.Pass ? "≤" : ">")} F(95 %; {c.H}, {dof}) = {c.FCrit:0.000}"
                        + (c.Pass ? " – stable group." : c.Removed is null ? " – failed." : $" – failed, {c.Removed} removed (largest contribution).")));
            if (!found)
                warnings.Add(o.AutoDatum
                    ? Lx.T("Kiểm định tương thích: không tìm được nhóm ≥ 2 mốc ổn định – định vị theo toàn bộ mốc; kiểm tra tọa độ chu kỳ trước, sai số khai báo hoặc số liệu đo.",
                        "Congruence test: no stable group of ≥ 2 benchmarks found – positioned on all benchmarks; check the previous-epoch coordinates, declared accuracy or observations.")
                    : Lx.T("Kiểm định tương thích toàn cục các mốc định vị không đạt – có mốc dịch chuyển; bật «Tự loại dần mốc không ổn định» hoặc xem cột T.",
                        "The global congruence test of the positioning benchmarks failed – some benchmark moved; enable automatic removal or see the T column."));
            else if (o.AutoDatum && grp.Count < benches.Count)
            {
                excluded.AddRange(benches.Where((_, i) => !grp.Contains(i)));
                datum = [.. grp.Select(i => benches[i])];
                pre = null;
            }
        }
        var startDatum = datum.ToList();
        while (true)
        {
            sol = pre ?? Solve(coord, known, col, u, angC, dists, azC, distRed, sigA, sigD, sigZ, mb, o.Free ? datum : null, azs.Count > 0, o.Free ? benches : null, rb: rb);
            pre = null;
            if (!o.Free || !o.AutoDatum) break;
            var dev = datum.Select(p => (p, ds: Math.Sqrt(Sq(sol.Coord[p].X - known[p].X) + Sq(sol.Coord[p].Y - known[p].Y)))).ToList();
            var worst = dev.OrderByDescending(z => z.ds).First();
            if (worst.ds * 1000 <= o.StabilityMm) break;
            if (datum.Count <= 2)
            {
                var back = startDatum.Count == known.Count;
                steps.Add(back
                    ? Lx.T($"Còn {datum.Count} mốc định vị mà vẫn có Ds > {o.StabilityMm} mm – không tìm được nhóm mốc ổn định; định vị lại theo toàn bộ {known.Count} mốc như ban đầu.",
                        $"{datum.Count} positioning benchmarks left and Ds still > {o.StabilityMm} mm – no stable group found; positioning again on all {known.Count} benchmarks.")
                    : Lx.T($"Còn {datum.Count} mốc định vị mà vẫn có Ds > {o.StabilityMm} mm – định vị lại theo nhóm tương thích thống kê ({string.Join(", ", startDatum)}).",
                        $"{datum.Count} positioning benchmarks left and Ds still > {o.StabilityMm} mm – positioning again on the statistically congruent group ({string.Join(", ", startDatum)})."));
                warnings.Add(back
                    ? Lx.T("Không tìm được nhóm mốc chuẩn ổn định: kết quả định vị theo toàn bộ mốc – kiểm tra lại tọa độ chu kỳ trước hoặc số liệu đo.",
                        "No stable benchmark group found: the result is positioned on all benchmarks – check the previous-epoch coordinates or the observations.")
                    : Lx.T("Không có nhóm mốc nào đạt tiêu chuẩn Ds: kết quả định vị theo nhóm tương thích thống kê – kiểm tra lại tọa độ chu kỳ trước hoặc số liệu đo.",
                        "No benchmark group satisfies the Ds criterion: the result is positioned on the statistically congruent group – check the previous-epoch coordinates or the observations."));
                datum = startDatum.ToList(); excluded.Clear(); excluded.AddRange(benches.Where(b => !datum.Contains(b)));
                sol = Solve(coord, known, col, u, angC, dists, azC, distRed, sigA, sigD, sigZ, mb, datum, azs.Count > 0, benches, rb: rb);
                break;
            }
            steps.Add(Lx.T($"Định vị theo {datum.Count} mốc ({string.Join(", ", datum)}): {worst.p} lệch Ds = {worst.ds * 1000:0.0} mm > {o.StabilityMm} mm → loại {worst.p} khỏi nhóm định vị.",
                $"Positioned on {datum.Count} benchmarks ({string.Join(", ", datum)}): {worst.p} deviates Ds = {worst.ds * 1000:0.0} mm > {o.StabilityMm} mm → {worst.p} removed from the positioning group."));
            datum.Remove(worst.p); excluded.Add(worst.p);
        }
        if (o.Free) steps.Add(Lx.T($"Nhóm mốc định vị cuối cùng: {string.Join(", ", datum)}.", $"Final positioning group: {string.Join(", ", datum)}."));
        coord = sol.Coord;
        var mo = Math.Sqrt(sol.Pvv / dof);
        var q = sol.Q;

        // ---------------- điểm
        double Qv(string p, int k) => col.TryGetValue(p, out var c) ? q(c + k, c + k) : 0;
        double Qc(string p, int a, string r, int b) => col.TryGetValue(p, out var c1) && col.TryGetValue(r, out var c2) ? q(c1 + a, c2 + b) : 0;
        PnCoord Pt(string p)
        {
            double mx = mo * Math.Sqrt(Math.Max(0, Qv(p, 0))) / 1000, my = mo * Math.Sqrt(Math.Max(0, Qv(p, 1))) / 1000;
            // elip sai số 1σ từ khối Q 2×2 (X Bắc, Y Đông)
            double qx = Qv(p, 0), qy = Qv(p, 1), qxy = Qc(p, 0, p, 1);
            double hm = (qx + qy) / 2, rd = Math.Sqrt(Sq((qx - qy) / 2) + qxy * qxy);
            double ea = mo * Math.Sqrt(Math.Max(0, hm + rd)) / 1000, eb = mo * Math.Sqrt(Math.Max(0, hm - rd)) / 1000;
            var eaz = (0.5 * Math.Atan2(2 * qxy, qx - qy) * 180 / Math.PI + 180) % 180.0;
            return new PnCoord(p, coord[p].X, coord[p].Y, mx, my, Math.Sqrt(mx * mx + my * my), known.ContainsKey(p), ea, eb, eaz);
        }
        var newPts = names.Where(x => !known.ContainsKey(x)).ToList();
        var outPts = (o.Free ? newPts.Concat(known.Keys.OrderBy(x => x, NameOrder.Instance)) : newPts).Select(Pt).ToList();

        var stab = new List<PnStability>();
        if (o.Free)
        {
            // TL-16: kiểm định từng mốc trong định vị cuối – T_i ~ F(h_i, f), σ_Ds theo phương dịch chuyển; mốc thuộc nhóm đã qua kiểm định toàn cục → không có ý nghĩa
            var pt = new Dictionary<string, (double sds, double t, double fc)>();
            HashSet<string> congruent = [];
            if (stdFree && congr is not null)
            {
                var last = congr.Steps[^1];
                if (last.Pass) congruent = [.. last.Group.Where(datum.Contains)];
                var (dB, qB, _) = BenchState(sol, benches, known, col, kdef, cPrev, datum);
                var s0 = sol.Pvv / dof;
                for (var i = 0; i < benches.Count; i++)
                {
                    double[] di = [dB[2 * i], dB[2 * i + 1]];
                    var qi = new double[2, 2] { { qB[2 * i, 2 * i], qB[2 * i, 2 * i + 1] }, { qB[2 * i + 1, 2 * i], qB[2 * i + 1, 2 * i + 1] } };
                    var (om, h) = NetCongruence.QuadPinv(qi, di);
                    var t = h > 0 && s0 > 0 ? om / (h * s0) : 0;
                    var fc = h > 0 ? Dist.FUpper(NetCongruence.Alpha, h, dof) : double.NaN;
                    var len = Math.Sqrt(di[0] * di[0] + di[1] * di[1]);
                    double ux = len > 0 ? di[0] / len : Math.Sqrt(0.5), uy = len > 0 ? di[1] / len : Math.Sqrt(0.5);
                    var sds = Math.Sqrt(Math.Max(0, s0 * (ux * ux * qi[0, 0] + 2 * ux * uy * qi[0, 1] + uy * uy * qi[1, 1]))) / 1000;
                    pt[benches[i]] = (sds, t, fc);
                }
            }
            foreach (var p in known.Keys.OrderBy(x => x, NameOrder.Instance))
            {
                double dx = coord[p].X - known[p].X, dy = coord[p].Y - known[p].Y, ds = Math.Sqrt(dx * dx + dy * dy);
                var ok = ds * 1000 <= o.StabilityMm + 1e-9;
                if (!pt.TryGetValue(p, out var tp))
                {
                    stab.Add(new PnStability(p, known[p].X, known[p].Y, dx, dy, ds, ok, datum.Contains(p), ok ? "STABLE" : "UNSTABLE",
                        ok ? Lx.T("Ổn định", "Stable") : Lx.T("Không ổn định", "Unstable")));
                    continue;
                }
                var sig = !congruent.Contains(p) && tp.t > tp.fc;
                var (code, status) = (sig, ok) switch
                {
                    (false, true) => ("STABLE", Lx.T("Ổn định", "Stable")),
                    (true, false) => ("UNSTABLE", Lx.T("Không ổn định", "Unstable")),
                    (true, true) => ("SIGNIFICANT", Lx.T("Không ổn định – dịch chuyển có ý nghĩa thống kê (Ds trong tiêu chuẩn)", "Unstable – statistically significant movement (Ds within the criterion)")),
                    _ => ("OVER_LIMIT", Lx.T("Không ổn định – vượt tiêu chuẩn Ds (chưa có ý nghĩa thống kê)", "Unstable – exceeds the Ds criterion (not statistically significant)")),
                };
                stab.Add(new PnStability(p, known[p].X, known[p].Y, dx, dy, ds, code == "STABLE", datum.Contains(p), code, status, tp.sds, tp.t, tp.fc, sig));
            }
        }

        // ---------------- tương hỗ vị trí điểm
        var pairs = new HashSet<(string, string)>();
        void Pair(string a, string b) { pairs.Add((a, b)); pairs.Add((b, a)); }
        foreach (var a in angles) { Pair(a.Mid, a.Left); Pair(a.Mid, a.Right); }
        foreach (var d in dists) Pair(d.From, d.To);
        foreach (var d in azs) Pair(d.From, d.To);
        foreach (var d in dirs) Pair(d.Station, d.Target);
        var fromOrder = outPts.Select(p => p.Point).Concat(names.Where(x => !outPts.Any(p => p.Point == x))).ToList();
        var rel = new List<PnRelative>();
        foreach (var a in fromOrder)
            foreach (var b in names.Where(b => pairs.Contains((a, b))).OrderBy(x => x, NameOrder.Instance))
            {
                double dx = coord[b].X - coord[a].X, dy = coord[b].Y - coord[a].Y, s2 = dx * dx + dy * dy, s = Math.Sqrt(s2);
                // ms: g = ∂S/∂(Xa,Ya,Xb,Yb); mα: ∂α/∂(…) (″/mm)
                double[] gs = [-dx / s, -dy / s, dx / s, dy / s];
                var k = Rho / 1000 / s2;
                double[] ga = [dy * k, -dx * k, -dy * k, dx * k];
                double Var(double[] g)
                {
                    (string p, int i)[] idx = [(a, 0), (a, 1), (b, 0), (b, 1)];
                    double acc = 0;
                    for (var i = 0; i < 4; i++) for (var j = 0; j < 4; j++) acc += g[i] * g[j] * Qc(idx[i].p, idx[i].i, idx[j].p, idx[j].i);
                    return Math.Max(0, acc);
                }
                var ms = mo * Math.Sqrt(Var(gs)) / 1000;
                var ma = mo * Math.Sqrt(Var(ga));
                var inv = ms > 0 ? Math.Round(s / ms / 100) * 100 : double.PositiveInfinity;
                rel.Add(new PnRelative(a, b, s, ms, inv, Az(coord[a], coord[b]), ma));
            }
        var evalPts = o.Free ? outPts : outPts.Where(p => !p.Known).ToList();
        PnCoord? weakP = evalPts.Count == 0 ? null : evalPts.Aggregate((x, y) => y.Mp > x.Mp + 1e-12 ? y : x);
        PnCoord? bestP = evalPts.Count == 0 ? null : evalPts.Aggregate((x, y) => y.Mp < x.Mp - 1e-12 ? y : x);
        var relF = rel.Where(r => double.IsFinite(r.RelInv)).ToList();
        PnRelative? weakS = relF.Count == 0 ? null : relF.Aggregate((x, y) => y.Ms / y.S > x.Ms / x.S + 1e-15 ? y : x);
        PnRelative? bestS = relF.Count == 0 ? null : relF.Aggregate((x, y) => y.Ms / y.S < x.Ms / x.S - 1e-15 ? y : x);
        PnRelative? weakA = rel.Count == 0 ? null : rel.Aggregate((x, y) => y.MaSec > x.MaSec + 1e-9 ? y : x);
        PnRelative? bestA = rel.Count == 0 ? null : rel.Aggregate((x, y) => y.MaSec < x.MaSec - 1e-9 ? y : x);

        // ---------------- số hiệu chỉnh
        var angRes = angles.Select((a, i) => new PnAngleRes(i + 1, a.Left, a.Mid, a.Right, a.ValueDeg, sol.V[i], Norm360(angC[i].ValueDeg + sol.V[i] / 3600), sigA[i], angCorr[i])).ToList();
        var distRes = dists.Select((d, i) => new PnDistRes(i + 1, d.From, d.To, d.ValueM, distRed[i].ce, distRed[i].cp, sol.V[angles.Count + i] / 1000,
            distRed[i].red + sol.V[angles.Count + i] / 1000, sigD[i], slopeCorr[i])).ToList();
        var azRes = azs.Select((d, i) => new PnAzimuthRes(i + 1, d.From, d.To, d.ValueDeg, sol.V[angles.Count + dists.Count + i],
            Norm360(azC[i].ValueDeg + sol.V[angles.Count + dists.Count + i] / 3600), sigZ[i], azConv[i], azCorr[i])).ToList();

        var o0 = angles.Count + dists.Count + azs.Count;
        var dirRes = dirs.Select((d, i) => new PnDirRes(dirRow[i] + 1, d.Station, d.Target, d.Set, d.ValueDeg, dirCorr[i], sol.V[o0 + i],
            Norm360(dirC[i].ValueDeg + sol.V[o0 + i] / 3600), sigR[i], sol.Orient[setOf[i]])).ToList();

        // ---------------- kiểm tra sai số khép (góc đo + góc suy từ vòng hướng đã cải chính)
        var dirAngC = DerivedAngles(dirC, out _);
        var closures = Closures([.. angC, .. dirAngC], [.. sigA, .. dirAngC.Select(_ => mb)], known, mb);
        if (closures.Any(c => !c.Ok && c.Kind != "FIXED"))
            warnings.Add(Lx.T($"{closures.Count(c => !c.Ok && c.Kind != "FIXED")} sai số khép góc vượt giới hạn 2·m·√n – kiểm tra số liệu đo góc.",
                $"{closures.Count(c => !c.Ok && c.Kind != "FIXED")} angle closures exceed the 2·m·√n limit – check the angle data."));
        string ObsLabel(int i) => i < angles.Count ? Lx.T($"góc {i + 1} ({angles[i].Left}–{angles[i].Mid}–{angles[i].Right})", $"angle {i + 1} ({angles[i].Left}–{angles[i].Mid}–{angles[i].Right})")
            : i < angles.Count + dists.Count ? Lx.T($"cạnh {i - angles.Count + 1} ({dists[i - angles.Count].From}–{dists[i - angles.Count].To})", $"distance {i - angles.Count + 1} ({dists[i - angles.Count].From}–{dists[i - angles.Count].To})")
            : i < o0 ? Lx.T($"phương vị {i - angles.Count - dists.Count + 1} ({azs[i - angles.Count - dists.Count].From}–{azs[i - angles.Count - dists.Count].To})", $"azimuth {i - angles.Count - dists.Count + 1} ({azs[i - angles.Count - dists.Count].From}–{azs[i - angles.Count - dists.Count].To})")
            : Lx.T($"hướng {dirRow[i - o0] + 1} ({dirs[i - o0].Station}→{dirs[i - o0].Target}, vòng {dirs[i - o0].Set})", $"direction {dirRow[i - o0] + 1} ({dirs[i - o0].Station}→{dirs[i - o0].Target}, set {dirs[i - o0].Set})");
        GlobalTest? global = null; var tests = new List<ObsTest>();
        if (std2)
        {
            // kiểm định (chuẩn quốc tế): toàn cục χ², số thừa r_i = 1 − p_i·a_i·Q·a_iᵀ, số dư chuẩn hoá w_i = v_i / (σ_i √r_i) – Baarda
            void AddAz(List<(int c, double v)> r, string from, string to, double sign)
            {
                double dx = coord[to].X - coord[from].X, dy = coord[to].Y - coord[from].Y, k = Rho / 1000 / (dx * dx + dy * dy);
                if (col.TryGetValue(to, out var ct)) { r.Add((ct, sign * -dy * k)); r.Add((ct + 1, sign * dx * k)); }
                if (col.TryGetValue(from, out var cf)) { r.Add((cf, sign * dy * k)); r.Add((cf + 1, sign * -dx * k)); }
            }
            int nA = angles.Count, nD = dists.Count;
            double sumR = 0;
            // TL-19: tổng theo vòng S_k = Σ p·a, P_k = Σ p (p = mβ²/σ²)
            var setS = new Dictionary<int, double>[setKeys.Count]; var setP = new double[setKeys.Count];
            for (var k = 0; k < setKeys.Count; k++) setS[k] = [];
            for (var i = 0; i < dirs.Count; i++)
            {
                var r = new List<(int c, double v)>(); AddAz(r, dirs[i].Station, dirs[i].Target, 1);
                var pw = Sq(mb / sigR[i]); setP[setOf[i]] += pw;
                foreach (var (c, v) in r) setS[setOf[i]][c] = setS[setOf[i]].GetValueOrDefault(c) + pw * v;
            }
            for (var i = 0; i < n; i++)
            {
                var r = new List<(int c, double v)>(); double sg;
                if (i < nA) { AddAz(r, angles[i].Mid, angles[i].Right, 1); AddAz(r, angles[i].Mid, angles[i].Left, -1); sg = sigA[i]; }
                else if (i < nA + nD)
                {
                    var g = dists[i - nA];
                    double dx = coord[g.To].X - coord[g.From].X, dy = coord[g.To].Y - coord[g.From].Y, d = Math.Sqrt(dx * dx + dy * dy);
                    if (col.TryGetValue(g.To, out var ct)) { r.Add((ct, dx / d)); r.Add((ct + 1, dy / d)); }
                    if (col.TryGetValue(g.From, out var cf)) { r.Add((cf, -dx / d)); r.Add((cf + 1, -dy / d)); }
                    sg = sigD[i - nA];
                }
                else if (i < o0) { AddAz(r, azs[i - nA - nD].From, azs[i - nA - nD].To, 1); sg = sigZ[i - nA - nD]; }
                else { AddAz(r, dirs[i - o0].Station, dirs[i - o0].Target, 1); sg = sigR[i - o0]; }
                double aqa = 0;
                if (i >= o0)
                {
                    var k = setOf[i - o0];
                    var at = new Dictionary<int, double>();
                    foreach (var (c, v) in r) at[c] = at.GetValueOrDefault(c) + v;
                    foreach (var (c, v) in setS[k]) at[c] = at.GetValueOrDefault(c) - v / setP[k];
                    foreach (var x in at) foreach (var y in at) aqa += x.Value * y.Value * q(x.Key, y.Key);
                    aqa += 1 / setP[k];
                }
                else
                    foreach (var x in r) foreach (var y in r) aqa += x.v * y.v * q(x.c, y.c);
                var rr = Math.Clamp(1 - aqa * Sq(mb / sg), 0.0, 1.0);
                sumR += rr;
                var w = rr > 1e-6 ? sol.V[i] / (sg * Math.Sqrt(rr)) : 0;
                var mdb = rr > 1e-6 ? BaardaDelta * sg / Math.Sqrt(rr) : double.PositiveInfinity;
                tests.Add(new ObsTest(i < nA ? "ANGLE" : i < nA + nD ? "DIST" : i < o0 ? "AZIMUTH" : "DIR", ObsLabel(i), i, sol.V[i], sg, rr, w, mdb, Math.Abs(w) > BaardaW));
            }
            var stat = sol.Pvv / (mb * mb);
            double lo = Chi2Inv(0.025, dof), hi = Chi2Inv(0.975, dof);
            global = new GlobalTest(stat, lo, hi, stat / dof, stat >= lo && stat <= hi);
            steps.Add(Lx.T($"Kiểm định toàn cục χ² (95 %): Σ(v/σ)² = {global.Stat:0.00}, khoảng chấp nhận [{global.Lo:0.00}; {global.Hi:0.00}] với {dof} bậc tự do – {(global.Ok ? "đạt." : "KHÔNG đạt.")} Tổng số thừa Σr = {sumR:0.000}.",
                $"Global χ² test (95 %): Σ(v/σ)² = {global.Stat:0.00}, acceptance [{global.Lo:0.00}; {global.Hi:0.00}] with {dof} degrees of freedom – {(global.Ok ? "passed." : "FAILED.")} Sum of redundancies Σr = {sumR:0.000}."));
            if (!global.Ok)
                warnings.Add(Lx.T($"Kiểm định toàn cục χ² không đạt: hệ số phương sai σ̂0²/σ0² = {global.Variance:0.00}" + (global.Stat > global.Hi ? " (> 1) – độ chính xác đo thực tế kém hơn khai báo hoặc có sai số thô." : " (< 1) – sai số đo khai báo quá lớn so với thực tế."),
                    $"Global χ² test failed: variance factor σ̂0²/σ0² = {global.Variance:0.00}" + (global.Stat > global.Hi ? " (> 1) – actual accuracy worse than declared or a blunder." : " (< 1) – declared accuracy too pessimistic.")));
            var bad = tests.Where(t => t.Outlier).OrderByDescending(t => Math.Abs(t.W)).ToList();
            foreach (var t in bad.Take(5))
                warnings.Add(Lx.T($"Nghi sai số thô (Baarda, |w| > 3,29): {t.Label} – w = {t.W:0.00}, số thừa r = {t.R:0.00}; loại / đo lại trị đo có |w| lớn nhất trước rồi bình sai lại.",
                    $"Suspected blunder (Baarda, |w| > 3.29): {t.Label} – w = {t.W:0.00}, redundancy r = {t.R:0.00}; remove / re-measure the observation with the largest |w| first, then re-adjust."));
            var weak = tests.Count(t => t.R < 0.1);
            if (weak > 0) warnings.Add(Lx.T($"{weak} trị đo có số thừa r < 0,1 – gần như không được kiểm tra (sai số thô ở đó khó phát hiện); nên đo thêm trị đo thừa.",
                $"{weak} observations have redundancy r < 0.1 – practically uncontrolled (blunders there are hard to detect); add redundant observations."));
        }
        else if (mo > 2 * mb) warnings.Add(Lx.T($"Mo = {mo:0.00}″ lớn hơn 2 lần sai số đo góc khai báo ({mb}″) – độ chính xác đo thực tế kém hơn khai báo hoặc có sai số thô.",
            $"Mo = {mo:0.00}″ exceeds twice the declared angle accuracy ({mb}″) – the actual accuracy is worse than declared or there is a blunder."));
        var weakRes = Enumerable.Range(0, n).Select(i => (i, w: Math.Abs(sol.V[i]) / (i < angles.Count ? sigA[i] : i < angles.Count + dists.Count ? sigD[i - angles.Count] : i < o0 ? sigZ[i - angles.Count - dists.Count] : sigR[i - o0]))).OrderByDescending(z => z.w).First();
        if (!std2 && weakRes.w > 3 * Math.Max(1, mo / mb))
        {
            var i = weakRes.i;
            var label = i < angles.Count ? Lx.T($"góc {i + 1} ({angles[i].Left}–{angles[i].Mid}–{angles[i].Right})", $"angle {i + 1} ({angles[i].Left}–{angles[i].Mid}–{angles[i].Right})")
                : i < angles.Count + dists.Count ? Lx.T($"cạnh {i - angles.Count + 1} ({dists[i - angles.Count].From}–{dists[i - angles.Count].To})", $"distance {i - angles.Count + 1} ({dists[i - angles.Count].From}–{dists[i - angles.Count].To})")
                : i < o0 ? Lx.T($"phương vị {i - angles.Count - dists.Count + 1}", $"azimuth {i - angles.Count - dists.Count + 1}")
                : Lx.T($"hướng {dirRow[i - o0] + 1}", $"direction {dirRow[i - o0] + 1}");
            warnings.Add(Lx.T($"Số hiệu chỉnh lớn nhất ở {label}: |v| = {weakRes.w:0.0}·σ – nghi sai số thô, kiểm tra lại trị đo này.",
                $"Largest correction at {label}: |v| = {weakRes.w:0.0}·σ – suspected blunder, check this observation."));
        }
        if (weakS is not null && 1 / (weakS.Ms / weakS.S) < 25000)
            warnings.Add(Lx.T($"Cạnh yếu nhất {weakS.From}–{weakS.To}: 1/{weakS.RelInv:0} – kém hơn 1/25 000 (TCVN 9398:2012 Bảng 2, cấp chính xác 1).",
                $"Weakest side {weakS.From}–{weakS.To}: 1/{weakS.RelInv:0} – worse than 1/25,000 (TCVN 9398:2012 Table 2, accuracy class 1)."));

        return new PnResult(o.Free, proj, k0, surface, o.MeanHeightM, o.SurfaceHeightM, known.Count, newPts.Count, angles.Count, dists.Count, azs.Count,
            mb, o.DistAMm, o.DistBPpm, o.SigmaAzSec, initial, outPts, stab, o.StabilityMm, stab.Count(s => s.Stable), stab.Count(s => !s.Stable),
            rel, mo, dof, sol.Iterations, weakP, bestP, weakS, bestS, weakA, bestA, angRes, distRes, azRes, closures, warnings, steps, o.Slope, o.RefractionK,
            std2, azGeo, geo is null ? "" : proj == "hn72" ? "Krasovsky 1940" : "WGS-84", global, tests, congr, o.DistQuadratic, std2 ? o.GeoidN : 0,
            dirRes, dirs.Count, setKeys.Count);
    }

    /// <summary>
    /// TL-16: trạng thái các mốc trong định vị hiện tại – d (mm, 2k), Q (2k × 2k, mm²/″²) gồm cả sai số tọa độ chu kỳ trước đã biến đổi S sang nhóm định vị
    /// (cPrev = (σ_trước / mβ)²), Gk – cơ sở hạch (tịnh tiến; xoay quanh trọng tâm các mốc, đơn vị km).
    /// </summary>
    private static (double[] D, double[,] Q, double[,] G) BenchState(Solution s, List<string> benches, Dictionary<string, (double X, double Y)> known,
        Dictionary<string, int> col, int kd, double cPrev, List<string> datum)
    {
        var k = benches.Count; var m = 2 * k;
        var d = new double[m]; var q = new double[m, m]; var g = new double[m, kd];
        double cx = benches.Average(b => s.Coord[b].X), cy = benches.Average(b => s.Coord[b].Y);
        for (var i = 0; i < k; i++)
        {
            var b = benches[i];
            d[2 * i] = (s.Coord[b].X - known[b].X) * 1000; d[2 * i + 1] = (s.Coord[b].Y - known[b].Y) * 1000;
            g[2 * i, 0] = 1; g[2 * i + 1, 1] = 1;
            if (kd == 3) { g[2 * i, 2] = -(s.Coord[b].Y - cy) / 1000; g[2 * i + 1, 2] = (s.Coord[b].X - cx) / 1000; }
            for (var j = 0; j < k; j++)
                for (var a = 0; a < 2; a++)
                    for (var c = 0; c < 2; c++)
                    {
                        var v = s.Q(col[b] + a, col[benches[j]] + c);
                        q[2 * i + a, 2 * j + c] = double.IsFinite(v) ? v : 0;
                    }
        }
        if (cPrev > 0)
        {
            var mask = benches.Select(datum.Contains).ToArray();
            var sm = NetCongruence.SMatrix(g, mask);
            for (var i = 0; i < m; i++)
                for (var j = 0; j < m; j++) { double acc = 0; for (var t = 0; t < m; t++) acc += sm[i, t] * sm[j, t]; q[i, j] += cPrev * acc; }
        }
        return (d, q, g);
    }

    private static double Sq(double x) => x * x;

    /// <summary>
    /// Cạnh nghiêng → cạnh ngang. Có Z: D = Y − A·X·Y, X = S·cosZ, Y = S·|sinZ|, A = (1 − k/2)/R (công thức máy toàn đạc – độ cong Trái Đất và chiết quang);
    /// chỉ có Δh (theo tia ngắm): D = √(S² − Δh²).
    /// </summary>
    public static double Horizontal(PnDist d, double k = 0.13)
    {
        if (d.ZenithDeg is { } z)
        {
            var zr = z * Math.PI / 180;
            double x = d.ValueM * Math.Cos(zr), y = d.ValueM * Math.Abs(Math.Sin(zr));
            return y - (1 - k / 2) / EarthR * x * y;
        }
        if (d.DhM is { } h) return Math.Sqrt(d.ValueM * d.ValueM - h * h);
        return d.ValueM;
    }

    /// <summary>Q(i, j): phần tử ma trận hiệp trọng số của ẩn (mm²) – chỉ cần cho cặp ẩn cùng điểm hoặc hai điểm có trị đo chung.</summary>
    private sealed record Solution(Dictionary<string, (double X, double Y)> Coord, Func<int, int, double> Q, double[] V, double Pvv, int Iterations, double[] Orient);

    /// <summary>TL-19: khối hướng đưa vào bình sai – R (đã cải chính), vòng của từng hướng, số vòng, σ (″).</summary>
    private sealed class DirBlock(List<PnDirection> r, int[] setOf, int nSets, double[] sig)
    {
        public List<PnDirection> R { get; } = r; public int[] SetOf { get; } = setOf; public int NSets { get; } = nSets; public double[] Sig { get; } = sig;
    }

    /// <summary>TL-19: góc suy từ vòng hướng (hướng đầu vòng → từng hướng còn lại) – chỉ dùng cho kiểm tra trước bình sai, tọa độ gần đúng và sai số khép;
    /// rows[k] – chỉ số các hướng (trong danh sách) tạo nên góc k.</summary>
    private static List<PnAngle> DerivedAngles(List<PnDirection> dirs, out List<List<int>> rows)
    {
        var res = new List<PnAngle>(); rows = [];
        foreach (var g in dirs.Select((d, i) => (d, i)).GroupBy(t => (t.d.Station, t.d.Set)))
        {
            var l = g.ToList();
            for (var j = 1; j < l.Count; j++)
            {
                res.Add(new PnAngle(l[0].d.Target, g.Key.Station, l[j].d.Target, Norm360(l[j].d.ValueDeg - l[0].d.ValueDeg)));
                rows.Add([l[0].i, l[j].i]);
            }
        }
        return res;
    }

    /// <summary>
    /// Bình sai lặp Gauss–Newton. Hệ phương trình chuẩn thưa giải bằng Cholesky trong bao (<see cref="EnvelopeSpd"/>) – lưới hàng nghìn điểm vẫn nhanh.
    /// Lưới tự do: ràng buộc tối thiểu Bᵀ·x = Bᵀ·(X_chu kỳ trước − X) trên nhóm định vị, giải tương đương (N + B·Bᵀ)·x = n + B·Bᵀ·d;
    /// Q_B = (N + B·Bᵀ)⁻¹ − G·(BᵀG)⁻¹·(GᵀB)⁻¹·Gᵀ với G – cơ sở hạch của N (tịnh tiến, xoay) – đúng bằng nghịch đảo hệ viền trước đây.
    /// </summary>
    private static Solution Solve(Dictionary<string, (double X, double Y)> start, Dictionary<string, (double X, double Y)> known, Dictionary<string, int> col, int u,
        List<PnAngle> angles, List<PnDist> dists, List<PnAzimuth> azs, List<(double obs, double? ce, double? cp, double red)> red,
        double[] sigA, double[] sigD, double[] sigZ, double mb, List<string>? datum, bool hasAz, IReadOnlyList<string>? linkAll = null, DirBlock? rb = null)
    {
        var coord = new Dictionary<string, (double X, double Y)>(start);
        var nR = rb?.R.Count ?? 0; var o0 = angles.Count + dists.Count + azs.Count;
        int n = o0 + nR;
        var p = new double[n];
        for (var i = 0; i < nR; i++) p[o0 + i] = Sq(mb / rb!.Sig[i]);
        var sets = rb is null ? [] : Enumerable.Range(0, rb.NSets).Select(k => Enumerable.Range(0, nR).Where(i => rb.SetOf[i] == k).ToArray()).ToArray();
        var orient = new double[rb?.NSets ?? 0];
        // TL-19: định hướng z_k (độ) theo tọa độ hiện tại = trung bình trọng số của (α − r) trong vòng (ước lượng bình phương nhỏ nhất khi biết tọa độ)
        void Orient()
        {
            for (var k = 0; k < orient.Length; k++)
            {
                var i0 = sets[k][0]; var g0 = rb!.R[i0];
                var refz = Az(coord[g0.Station], coord[g0.Target]) - g0.ValueDeg;
                double sw = 0, sz = 0;
                foreach (var i in sets[k]) { var g = rb.R[i]; var pw = p[o0 + i]; sw += pw; sz += pw * Wrap180(Az(coord[g.Station], coord[g.Target]) - g.ValueDeg - refz); }
                orient[k] = Norm360(refz + sz / sw);
            }
        }
        for (var i = 0; i < angles.Count; i++) p[i] = Sq(mb / sigA[i]);
        for (var i = 0; i < dists.Count; i++) p[angles.Count + i] = Sq(mb / sigD[i]);
        for (var i = 0; i < azs.Count; i++) p[angles.Count + dists.Count + i] = Sq(mb / sigZ[i]);

        // ---- cấu trúc thưa: nút = điểm chưa biết (2 ẩn); cạnh đồ thị = hai điểm cùng có mặt trong một trị đo (+ nhóm định vị lưới tự do)
        var edges = new List<(int, int)>();
        void Link(params string[] pts)
        {
            var cs = pts.Where(col.ContainsKey).Select(x => col[x] / 2).Distinct().ToArray();
            for (var i = 0; i < cs.Length; i++) for (var j = i + 1; j < cs.Length; j++) edges.Add((cs[i], cs[j]));
        }
        foreach (var g in angles) Link(g.Left, g.Mid, g.Right);
        foreach (var g in dists) Link(g.From, g.To);
        foreach (var g in azs) Link(g.From, g.To);
        foreach (var k in sets) Link([rb!.R[k[0]].Station, .. k.Select(i => rb.R[i].Target)]);   // khử ẩn định hướng làm đầy cả vòng
        if (datum is not null) Link([.. datum]);
        if (linkAll is not null) Link([.. linkAll]);   // TL-16: Q đủ giữa mọi cặp mốc (kiểm định ổn định)
        var env = new EnvelopeSpd(u / 2, 2, edges);

        var rows = new List<(int c, double v)>[n];
        for (var i = 0; i < n; i++) rows[i] = new(6);
        var l = new double[n];
        void AzRow(int r, string from, string to, double sign)
        {
            double dx = coord[to].X - coord[from].X, dy = coord[to].Y - coord[from].Y, d2 = dx * dx + dy * dy;
            if (d2 < 1e-8) throw new ToolException(Lx.T($"Điểm {from} và {to} trùng vị trí – kiểm tra tọa độ.", $"Points {from} and {to} coincide – check the coordinates."));
            var k = Rho / 1000 / d2; // ″/mm
            if (col.TryGetValue(to, out var ct)) { rows[r].Add((ct, sign * -dy * k)); rows[r].Add((ct + 1, sign * dx * k)); }
            if (col.TryGetValue(from, out var cf)) { rows[r].Add((cf, sign * dy * k)); rows[r].Add((cf + 1, sign * -dx * k)); }
        }
        var kd = hasAz ? 2 : 3;
        var colPt = new string[u / 2];
        foreach (var (pt, c) in col) colPt[c / 2] = pt;
        double cx = 0, cy = 0, scale = 1, wB = 1;
        double[,]? gb = null; // (B'ᵀG)⁻¹ – lưới tự do
        var it = 0;
        while (true)
        {
            it++;
            foreach (var r in rows) r.Clear();
            for (var i = 0; i < angles.Count; i++)
            {
                var g = angles[i];
                AzRow(i, g.Mid, g.Right, 1); AzRow(i, g.Mid, g.Left, -1);
                l[i] = Wrap180(g.ValueDeg - Norm360(Az(coord[g.Mid], coord[g.Right]) - Az(coord[g.Mid], coord[g.Left]))) * 3600;
            }
            for (var i = 0; i < dists.Count; i++)
            {
                var g = dists[i]; var r = angles.Count + i;
                double dx = coord[g.To].X - coord[g.From].X, dy = coord[g.To].Y - coord[g.From].Y, d = Math.Sqrt(dx * dx + dy * dy);
                if (d < 1e-4) throw new ToolException(Lx.T($"Điểm {g.From} và {g.To} trùng vị trí – kiểm tra tọa độ.", $"Points {g.From} and {g.To} coincide – check the coordinates."));
                if (col.TryGetValue(g.To, out var ct)) { rows[r].Add((ct, dx / d)); rows[r].Add((ct + 1, dy / d)); }
                if (col.TryGetValue(g.From, out var cf)) { rows[r].Add((cf, -dx / d)); rows[r].Add((cf + 1, -dy / d)); }
                l[r] = (red[i].red - d) * 1000;
            }
            for (var i = 0; i < azs.Count; i++)
            {
                var g = azs[i]; var r = angles.Count + dists.Count + i;
                AzRow(r, g.From, g.To, 1);
                l[r] = Wrap180(g.ValueDeg - Az(coord[g.From], coord[g.To])) * 3600;
            }
            if (rb is not null)
            {
                Orient();
                for (var i = 0; i < nR; i++)
                {
                    var g = rb.R[i]; var r = o0 + i;
                    AzRow(r, g.Station, g.Target, 1);
                    l[r] = Wrap180(g.ValueDeg - (Az(coord[g.Station], coord[g.Target]) - orient[rb.SetOf[i]])) * 3600;
                }
            }
            env.Clear();
            var nv = new double[u]; var diag = new double[u];
            var cc = new int[12]; var vv = new double[12];
            for (var i = 0; i < n; i++)
            {
                // gộp các phần tử cùng cột (góc: điểm trạm xuất hiện ở cả hai hướng)
                var m = 0;
                foreach (var (c, cv) in rows[i])
                {
                    var k = Array.IndexOf(cc, c, 0, m);
                    if (k >= 0) vv[k] += cv; else { cc[m] = c; vv[m] = cv; m++; }
                }
                for (var a = 0; a < m; a++)
                {
                    if (vv[a] == 0) continue;
                    nv[cc[a]] += vv[a] * p[i] * l[i];
                    diag[cc[a]] += vv[a] * p[i] * vv[a];
                    for (var b = 0; b <= a; b++) if (vv[b] != 0) env.Add(cc[a], cc[b], vv[a] * p[i] * vv[b]);
                }
            }
            // TL-19: khử ẩn định hướng (Schreiber): N −= S·Sᵀ/P, n −= S·L/P với S = Σ p·a, L = Σ p·l, P = Σ p trên mỗi vòng
            foreach (var k in sets)
            {
                var sv = new Dictionary<int, double>(); double pk = 0, lk = 0;
                foreach (var i in k)
                {
                    var r = o0 + i; pk += p[r]; lk += p[r] * l[r];
                    foreach (var (c, cv) in rows[r]) sv[c] = sv.GetValueOrDefault(c) + p[r] * cv;
                }
                var sc = sv.Where(kv => kv.Value != 0).ToArray();
                for (var a = 0; a < sc.Length; a++)
                {
                    nv[sc[a].Key] -= sc[a].Value * lk / pk;
                    diag[sc[a].Key] -= sc[a].Value * sc[a].Value / pk;
                    for (var b = 0; b <= a; b++) env.Add(sc[a].Key, sc[b].Key, -sc[a].Value * sc[b].Value / pk);
                }
            }
            if (datum is not null)
            {
                // ràng buộc tối thiểu trên nhóm định vị (tịnh tiến X, Y; xoay nếu không có phương vị đo), B nhân hệ số cân bằng với độ lớn N
                cx = datum.Average(z => coord[z].X); cy = datum.Average(z => coord[z].Y);
                scale = Math.Sqrt(datum.Average(z => Sq(coord[z].X - cx) + Sq(coord[z].Y - cy)));
                if (scale < 1e-3) throw new ToolException(Lx.T("Các mốc định vị trùng vị trí – không định vị được lưới tự do.", "The positioning benchmarks coincide – the free network cannot be positioned."));
                var dpos = Enumerable.Range(0, u).Where(c => diag[c] > 0).Select(c => diag[c]).DefaultIfEmpty(1).Average();
                wB = Math.Sqrt(dpos);
                double[] Bv(string z, int c) // hàng của B' tại ẩn c (c chẵn = X, lẻ = Y) của điểm z
                {
                    var r = new double[kd];
                    if (c % 2 == 0) { r[0] = wB; if (kd == 3) r[2] = -(coord[z].Y - cy) / scale * wB; }
                    else { r[1] = wB; if (kd == 3) r[2] = (coord[z].X - cx) / scale * wB; }
                    return r;
                }
                var bcols = datum.SelectMany(z => new[] { (z, c: col[z]), (z, c: col[z] + 1) }).Select(t => (t.c, b: Bv(t.z, t.c),
                    d: (t.c % 2 == 0 ? known[t.z].X - coord[t.z].X : known[t.z].Y - coord[t.z].Y) * 1000)).ToList();
                var btd = new double[kd];
                foreach (var (_, b, d) in bcols) for (var k = 0; k < kd; k++) btd[k] += b[k] * d;
                for (var a = 0; a < bcols.Count; a++)
                {
                    for (var k = 0; k < kd; k++) nv[bcols[a].c] += bcols[a].b[k] * btd[k];
                    for (var b = 0; b <= a; b++)
                    {
                        double s = 0; for (var k = 0; k < kd; k++) s += bcols[a].b[k] * bcols[b].b[k];
                        if (s != 0) env.Add(bcols[a].c, bcols[b].c, s);
                    }
                }
                // B'ᵀG (kd×kd): G – hạch của N trên mọi điểm (tịnh tiến, xoay quanh trọng tâm nhóm định vị)
                var btg = new double[kd, kd];
                foreach (var (c, b, _) in bcols)
                {
                    var gr = GRow(c);
                    for (var r = 0; r < kd; r++) for (var k = 0; k < kd; k++) btg[r, k] += b[r] * gr[k];
                }
                gb = InvSmall(btg);
            }
            var bad = env.Factor(1e-10);
            if (bad >= 0)
                throw new ToolException(datum is null
                    ? Lx.T("Lưới không xác định được (thiếu trị đo, điểm chỉ có một hướng ngắm hoặc thiếu định hướng) – kiểm tra số liệu.",
                        "The network is not determinable (missing observations, points with a single sight or no orientation) – check the data.")
                    : Lx.T("Lưới tự do không xác định được (thiếu trị đo hoặc mốc định vị thẳng hàng) – kiểm tra số liệu.",
                        "The free network is not determinable (missing observations or collinear benchmarks) – check the data."));
            var x = env.Solve(nv);
            foreach (var (pt, c) in col) coord[pt] = (coord[pt].X + x[c] / 1000, coord[pt].Y + x[c + 1] / 1000);
            var maxDx = u == 0 ? 0 : x.Max(Math.Abs);
            if (maxDx < 0.01) break;
            if (it >= 30) throw new ToolException(Lx.T("Bình sai không hội tụ sau 30 lần lặp – tọa độ gần đúng sai nhiều hoặc có sai số thô lớn (sai tên điểm, sai đơn vị góc).",
                "The adjustment did not converge in 30 iterations – approximate coordinates are far off or there is a large blunder (wrong point name, wrong angle unit)."));
        }
        env.SelectedInverse();
        // G tại lần tuyến tính hóa cuối (x ≈ 0)
        double[] GRow(int c)
        {
            var r = new double[kd];
            var z = coord[colPt[c / 2]];
            if (c % 2 == 0) { r[0] = 1; if (kd == 3) r[2] = -(z.Y - cy) / scale; }
            else { r[1] = 1; if (kd == 3) r[2] = (z.X - cx) / scale; }
            return r;
        }
        Func<int, int, double> q = env.Inverse;
        if (datum is not null && gb is not null)
        {
            // H = (B'ᵀG)⁻¹·(B'ᵀG)⁻ᵀ;  Q_B(i, j) = Z(i, j) − G_i·H·G_jᵀ
            var h = new double[kd, kd];
            for (var a = 0; a < kd; a++) for (var b = 0; b < kd; b++) { double s = 0; for (var k = 0; k < kd; k++) s += gb[a, k] * gb[b, k]; h[a, b] = s; }
            q = (i, j) =>
            {
                double[] gi = GRow(i), gj = GRow(j);
                double s = 0;
                for (var a = 0; a < kd; a++) for (var b = 0; b < kd; b++) s += gi[a] * h[a, b] * gj[b];
                return env.Inverse(i, j) - s;
            };
        }
        // v = A·x − l tại lần lặp cuối (x đã rất nhỏ): tính lại trực tiếp từ tọa độ hội tụ để chính xác
        var v = new double[n];
        for (var i = 0; i < angles.Count; i++)
        {
            var g = angles[i];
            v[i] = Wrap180(Norm360(Az(coord[g.Mid], coord[g.Right]) - Az(coord[g.Mid], coord[g.Left])) - g.ValueDeg) * 3600;
        }
        for (var i = 0; i < dists.Count; i++)
        {
            var g = dists[i];
            double dx = coord[g.To].X - coord[g.From].X, dy = coord[g.To].Y - coord[g.From].Y;
            v[angles.Count + i] = (Math.Sqrt(dx * dx + dy * dy) - red[i].red) * 1000;
        }
        for (var i = 0; i < azs.Count; i++) v[angles.Count + dists.Count + i] = Wrap180(Az(coord[azs[i].From], coord[azs[i].To]) - azs[i].ValueDeg) * 3600;
        if (rb is not null)
        {
            Orient();
            for (var i = 0; i < nR; i++) { var g = rb.R[i]; v[o0 + i] = Wrap180(Az(coord[g.Station], coord[g.Target]) - orient[rb.SetOf[i]] - g.ValueDeg) * 3600; }
        }
        double pvv = 0; for (var i = 0; i < n; i++) pvv += p[i] * v[i] * v[i];
        return new Solution(coord, q, v, pvv, it, orient);
    }

    // ------------------------------------------------------------------ sai số khép góc
    /// <summary>Hướng tương đối các điểm ngắm tại một trạm, dựng từ chuỗi góc đo; kèm tập góc tạo thành mỗi hướng (để đếm số góc trong góc ghép).</summary>
    private sealed class StationDirs
    {
        public readonly Dictionary<string, (double d, HashSet<int> path, int grp)> D = new();
        public readonly List<(int idx, string l, string r, double w, int nAng)> Redundant = new();
    }

    private static Dictionary<string, StationDirs> BuildDirs(List<PnAngle> angles)
    {
        var res = new Dictionary<string, StationDirs>();
        foreach (var g in angles.Select((a, i) => (a, i)).GroupBy(t => t.a.Mid))
        {
            var sd = new StationDirs();
            var list = g.ToList();
            var used = new HashSet<int>(); var grp = 0;
            while (used.Count < list.Count)
            {
                // khởi đầu một nhóm hướng mới từ góc chưa dùng đầu tiên
                var first = list.First(t => !used.Contains(t.i));
                grp++;
                if (!sd.D.ContainsKey(first.a.Left)) sd.D[first.a.Left] = (0, [], grp);
                var changed = true;
                while (changed)
                {
                    changed = false;
                    foreach (var (a, i) in list)
                    {
                        if (used.Contains(i)) continue;
                        bool hl = sd.D.TryGetValue(a.Left, out var dl), hr = sd.D.TryGetValue(a.Right, out var dr);
                        if (hl && hr)
                        {
                            var w = Wrap180(dl.d + a.ValueDeg - dr.d) * 3600;
                            var sym = new HashSet<int>(dl.path); sym.SymmetricExceptWith(dr.path);
                            sd.Redundant.Add((i, a.Left, a.Right, w, sym.Count + 1));
                            used.Add(i); changed = true;
                        }
                        else if (hl) { sd.D[a.Right] = (Norm360(dl.d + a.ValueDeg), [.. dl.path, i], dl.grp); used.Add(i); changed = true; }
                        else if (hr) { sd.D[a.Left] = (Norm360(dr.d - a.ValueDeg), [.. dr.path, i], dr.grp); used.Add(i); changed = true; }
                    }
                }
            }
            res[g.Key] = sd;
        }
        return res;
    }

    private static List<PnClosure> Closures(List<PnAngle> angles, double[] sig, Dictionary<string, (double X, double Y)> known, double mb)
    {
        var dirs = BuildDirs(angles);
        var outp = new List<PnClosure>();
        // khép vòng tại điểm: góc thừa tại trạm (vòng quanh điểm hoặc góc ghép)
        foreach (var (st, sd) in dirs.OrderBy(k => k.Key, NameOrder.Instance).Select(k => (k.Key, k.Value)))
            foreach (var r in sd.Redundant)
            {
                var lim = 2 * Math.Sqrt(r.nAng) * mb;
                outp.Add(new PnClosure("STATION", [st], r.w, lim, Math.Abs(r.w) <= lim));
            }
        // khép tam giác: góc trong tại 3 đỉnh đều suy được từ góc đo
        (double ang, HashSet<int> path)? Inner(string m, string a, string b)
        {
            if (!dirs.TryGetValue(m, out var sd) || !sd.D.TryGetValue(a, out var da) || !sd.D.TryGetValue(b, out var db) || da.grp != db.grp) return null;
            var t = Norm360(db.d - da.d);
            var sym = new HashSet<int>(da.path); sym.SymmetricExceptWith(db.path);
            return (Math.Min(t, 360 - t), sym);
        }
        var adj = new Dictionary<string, HashSet<string>>();
        void Add(string a, string b) { (adj.TryGetValue(a, out var s) ? s : adj[a] = []).Add(b); (adj.TryGetValue(b, out var t) ? t : adj[b] = []).Add(a); }
        foreach (var (st, sd) in dirs) foreach (var t in sd.D.Keys) Add(st, t);
        var pts = adj.Keys.OrderBy(x => x, NameOrder.Instance).ToList();
        var cmp = NameOrder.Instance;
        foreach (var a in pts)
            foreach (var b in adj[a].Where(x => cmp.Compare(x, a) > 0).OrderBy(x => x, cmp))
                foreach (var c in adj[b].Where(x => cmp.Compare(x, b) > 0 && adj[a].Contains(x)).OrderBy(x => x, cmp))
                {
                    var ia = Inner(a, b, c); var ib = Inner(b, a, c); var ic = Inner(c, a, b);
                    if (ia is null || ib is null || ic is null) continue;
                    var w = (ia.Value.ang + ib.Value.ang + ic.Value.ang - 180) * 3600;
                    var lim = 2 * mb * Math.Sqrt(ia.Value.path.Count + ib.Value.path.Count + ic.Value.path.Count);
                    outp.Add(new PnClosure("TRIANGLE", [a, b, c], w, lim, Math.Abs(w) <= lim));
                }
        // khép góc cố định: góc tại điểm có tọa độ giữa các điểm có tọa độ, so với góc tính từ tọa độ
        foreach (var (st, sd) in dirs.OrderBy(k => k.Key, NameOrder.Instance).Select(k => (k.Key, k.Value)))
        {
            if (!known.ContainsKey(st)) continue;
            foreach (var grpK in sd.D.Where(kv => known.ContainsKey(kv.Key)).GroupBy(kv => kv.Value.grp))
            {
            var kn = grpK.Select(kv => kv.Key).OrderBy(x => Az(known[st], known[x])).ToList();
            if (kn.Count < 2) continue;
            var pairsK = kn.Count == 2
                ? [Norm360(Az(known[st], known[kn[1]]) - Az(known[st], known[kn[0]])) < 180 ? (kn[0], kn[1]) : (kn[1], kn[0])]
                : Enumerable.Range(0, kn.Count).Select(i => (kn[(i + 1) % kn.Count], kn[i])).ToList();
            foreach (var (l, r) in pairsK)
            {
                var meas = Norm360(sd.D[r].d - sd.D[l].d);
                var calc = Norm360(Az(known[st], known[r]) - Az(known[st], known[l]));
                var w = Wrap180(meas - calc) * 3600;
                var sym = new HashSet<int>(sd.D[l].path); sym.SymmetricExceptWith(sd.D[r].path);
                var lim = 2 * mb * Math.Sqrt(Math.Max(1, sym.Count));
                outp.Add(new PnClosure("FIXED", [l, st, r], w, lim, Math.Abs(w) <= lim));
            }
            }
        }
        return outp;
    }

    // ------------------------------------------------------------------ tọa độ gần đúng
    /// <summary>
    /// Tọa độ gần đúng: truyền từ các điểm có tọa độ (tia ngắm định hướng, giao hội thuận, giao hội cạnh). Nếu còn điểm chưa tính được
    /// (vd. các điểm gốc ở xa nhau, trạm đặt tại điểm gốc không ngắm điểm gốc nào khác để định hướng) → tính toàn lưới trong hệ cục bộ
    /// từ một điểm gốc rồi chuyển về hệ gốc bằng phép Helmert (xoay + tịnh tiến + tỷ lệ) khớp theo các điểm gốc.
    /// </summary>
    private static Dictionary<string, (double X, double Y)> Provisional(List<string> names, Dictionary<string, (double X, double Y)> known,
        List<PnAngle> angles, List<PnDist> dists, List<PnAzimuth> azs, out List<string> computed)
    {
        var dd = new Dictionary<(string, string), List<double>>();
        foreach (var x in dists)
        {
            var k = string.CompareOrdinal(x.From, x.To) < 0 ? (x.From, x.To) : (x.To, x.From);
            if (!dd.TryGetValue(k, out var lst)) dd[k] = lst = [];
            lst.Add(x.ValueM);
        }
        double? Dist(string a, string b) => dd.TryGetValue(string.CompareOrdinal(a, b) < 0 ? (a, b) : (b, a), out var lst) ? lst.Average() : null;
        var dirs = BuildDirs(angles);
        var c = Propagate(names, known, angles, dists, azs, Dist, dirs);
        if (c.Count < names.Count && known.Count >= 2)
        {
            foreach (var k0 in known.Keys.OrderBy(x => x, NameOrder.Instance))
            {
                if (!dirs.TryGetValue(k0, out var sd)) continue;
                var nb = sd.D.Keys.FirstOrDefault(t => Dist(k0, t) is not null);
                if (nb is null) continue;
                var loc = Propagate(names, new() { [k0] = (0, 0), [nb] = (Dist(k0, nb)!.Value, 0) }, angles, dists, azs, Dist, dirs);
                var common = known.Keys.Where(loc.ContainsKey).ToList();
                if (common.Count < 2) continue;
                // Helmert phẳng theo số phức: z = a·w + b (bình phương nhỏ nhất)
                double wx = common.Average(t => loc[t].X), wy = common.Average(t => loc[t].Y), zx = common.Average(t => known[t].X), zy = common.Average(t => known[t].Y);
                double sr = 0, si = 0, sw = 0;
                foreach (var t in common)
                {
                    double ux = loc[t].X - wx, uy = loc[t].Y - wy, vx = known[t].X - zx, vy = known[t].Y - zy;
                    sr += ux * vx + uy * vy; si += ux * vy - uy * vx; sw += ux * ux + uy * uy;
                }
                if (sw < 1e-6) continue;
                double ar = sr / sw, ai = si / sw;
                var sc = Math.Sqrt(ar * ar + ai * ai);
                if (sc < 0.9 || sc > 1.1) continue;
                foreach (var (t, w) in loc)
                    if (!c.ContainsKey(t))
                    {
                        double ux = w.X - wx, uy = w.Y - wy;
                        c[t] = (zx + ar * ux - ai * uy, zy + ai * ux + ar * uy);
                    }
                if (c.Count < names.Count) c = Propagate(names, c, angles, dists, azs, Dist, dirs);
                break;
            }
        }
        var missing = names.Where(x => !c.ContainsKey(x)).ToList();
        if (missing.Count > 0) throw new ProvisionalMissing(missing);
        computed = names.Where(x => !known.ContainsKey(x)).ToList();
        return c;
    }

    private static Dictionary<string, (double X, double Y)> Propagate(List<string> names, Dictionary<string, (double X, double Y)> seed,
        List<PnAngle> angles, List<PnDist> dists, List<PnAzimuth> azs, Func<string, string, double?> Dist,
        Dictionary<string, StationDirs> dirs)
    {
        var c = new Dictionary<string, (double X, double Y)>(seed);
        (double, double) Polar(string s, double az, double d) => (c[s].X + d * Math.Cos(az * Math.PI / 180), c[s].Y + d * Math.Sin(az * Math.PI / 180));
        if (c.Count == 0)
        {
            var s0 = names[0];
            c[s0] = (10000, 10000);
        }
        var changed = true;
        while (changed)
        {
            changed = false;
            // tia ngắm có phương vị: phương vị đo + hướng tại trạm đã định hướng
            var rays = new List<(string st, string to, double az)>();
            foreach (var z in azs)
            {
                if (c.ContainsKey(z.From)) rays.Add((z.From, z.To, z.ValueDeg));
                if (c.ContainsKey(z.To)) rays.Add((z.To, z.From, Norm360(z.ValueDeg + 180)));
            }
            foreach (var (st, sd) in dirs)
            {
                if (!c.ContainsKey(st)) continue;
                double? ori = null;
                var refPt = sd.D.Keys.FirstOrDefault(c.ContainsKey);
                if (refPt is not null) ori = Az(c[st], c[refPt]) - sd.D[refPt].d;
                else
                {
                    var za = rays.FirstOrDefault(r => r.st == st && sd.D.ContainsKey(r.to));
                    if (za.to is not null) ori = za.az - sd.D[za.to].d;
                }
                if (ori is null) continue;
                var g0 = refPt is not null ? sd.D[refPt].grp : sd.D[rays.First(r => r.st == st && sd.D.ContainsKey(r.to)).to].grp;
                foreach (var (t, v) in sd.D) if (v.grp == g0) rays.Add((st, t, Norm360(ori.Value + v.d)));
            }
            foreach (var r in rays)
            {
                if (c.ContainsKey(r.to) || Dist(r.st, r.to) is not { } d) continue;
                c[r.to] = Polar(r.st, r.az, d); changed = true;
            }
            if (changed) continue;
            // giao hội thuận: hai tia từ hai trạm đã biết
            foreach (var p in names.Where(x => !c.ContainsKey(x)))
            {
                var rp = rays.Where(r => r.to == p).GroupBy(r => r.st).Select(g => g.First()).ToList();
                var found = false;
                for (var i = 0; i < rp.Count && !found; i++)
                    for (var j = i + 1; j < rp.Count && !found; j++)
                    {
                        double a1 = rp[i].az * Math.PI / 180, a2 = rp[j].az * Math.PI / 180;
                        double dx1 = Math.Cos(a1), dy1 = Math.Sin(a1), dx2 = Math.Cos(a2), dy2 = Math.Sin(a2);
                        var det = dx1 * -dy2 - dy1 * -dx2;
                        if (Math.Abs(det) < Math.Sin(5 * Math.PI / 180)) continue;
                        double bx = c[rp[j].st].X - c[rp[i].st].X, by = c[rp[j].st].Y - c[rp[i].st].Y;
                        var t1 = (bx * -dy2 - by * -dx2) / det;
                        if (t1 <= 0) continue;
                        c[p] = (c[rp[i].st].X + t1 * dx1, c[rp[i].st].Y + t1 * dy1); found = true;
                    }
                if (found) { changed = true; break; }
            }
            if (changed) continue;
            // giao hội cạnh: hai cạnh tới hai điểm đã biết, chọn nghiệm khớp góc đo
            foreach (var p in names.Where(x => !c.ContainsKey(x)))
            {
                var nb = dists.Where(x => x.From == p || x.To == p).Select(x => x.From == p ? x.To : x.From).Where(c.ContainsKey).Distinct().Take(2).ToList();
                if (nb.Count < 2) continue;
                var (pa, pb) = (c[nb[0]], c[nb[1]]);
                double ra = Dist(p, nb[0])!.Value, rb = Dist(p, nb[1])!.Value;
                double dx = pb.X - pa.X, dy = pb.Y - pa.Y, dab = Math.Sqrt(dx * dx + dy * dy);
                if (dab < 1e-6 || dab > ra + rb || dab < Math.Abs(ra - rb)) continue;
                var aa = (ra * ra - rb * rb + dab * dab) / (2 * dab);
                var h = Math.Sqrt(Math.Max(0, ra * ra - aa * aa));
                double mx = pa.X + aa * dx / dab, my = pa.Y + aa * dy / dab;
                (double X, double Y)[] cand = [(mx + h * dy / dab, my - h * dx / dab), (mx - h * dy / dab, my + h * dx / dab)];
                // chọn nghiệm khớp hướng đo – dùng cả góc ghép tại trạm (chuỗi góc liền nhau), kể cả khi hai điểm gốc không ngắm thấy nhau
                double Score((double X, double Y) q)
                {
                    double s = 0; var k = 0;
                    (double X, double Y) P(string z) => z == p ? q : c[z];
                    if (dirs.TryGetValue(p, out var sp))
                        foreach (var grp in sp.D.Where(kv => c.ContainsKey(kv.Key)).GroupBy(kv => kv.Value.grp))
                        {
                            var kn = grp.ToList();
                            for (var i = 1; i < kn.Count; i++)
                            {
                                s += Math.Abs(Wrap180(Az(q, c[kn[i].Key]) - Az(q, c[kn[0].Key]) - (kn[i].Value.d - kn[0].Value.d))); k++;
                            }
                        }
                    foreach (var (st, sd) in dirs)
                    {
                        if (st == p || !c.ContainsKey(st) || !sd.D.TryGetValue(p, out var dp)) continue;
                        var other = sd.D.FirstOrDefault(kv => kv.Key != p && kv.Value.grp == dp.grp && c.ContainsKey(kv.Key));
                        if (other.Key is null) continue;
                        s += Math.Abs(Wrap180(Az(c[st], q) - Az(c[st], P(other.Key)) - (dp.d - other.Value.d))); k++;
                    }
                    return k == 0 ? double.NaN : s;
                }
                double s1 = Score(cand[0]), s2 = Score(cand[1]);
                if (double.IsNaN(s1) || double.IsNaN(s2) || Math.Abs(s1 - s2) < 1e-6) continue;
                c[p] = s1 < s2 ? cand[0] : cand[1];
                changed = true;
                break;
            }
        }
        return c;
    }

    private sealed class ProvisionalMissing(List<string> missing) : Exception("missing") { public List<string> Missing { get; } = missing; }

    private static string Short(List<string> l) => string.Join(", ", l.Take(12)) + (l.Count > 12 ? $" … (+{l.Count - 12})" : "");

    /// <summary>
    /// Kiểm tra điều kiện bình sai (03/12/2026), giữ chỉ số dòng gốc để chỉ đúng vị trí cần sửa:
    /// (1) điểm có tọa độ nhưng không có trị đo; (2) phần lưới không nối / không đủ điểm gốc (phụ thuộc: ≥ 2 gốc, hoặc 1 gốc + phương vị + cạnh;
    /// tự do: phần nhiều điểm tọa độ nhất, ≥ 2 điểm, có cạnh); (3) điểm không tự tính được tọa độ gần đúng (thiếu hướng/cạnh) – lặp tới khi ổn định.
    /// Danh sách trị đo/điểm trả về chỉ còn phần đạt.
    /// </summary>
    private sealed class PnSet { public List<PnAngle> A = []; public List<PnDist> D = []; public List<PnAzimuth> Z = []; public List<string> Names = []; public List<int> Ai = [], Di = [], Zi = []; }

    private static NetScreenResult Screen(PnSet set, Dictionary<string, (double X, double Y)> known, List<PnPoint> initial, IReadOnlyList<PnPoint> pointsIn, PnOptions o)
    {
        set.Ai = [.. Enumerable.Range(0, set.A.Count)]; set.Di = [.. Enumerable.Range(0, set.D.Count)]; set.Zi = [.. Enumerable.Range(0, set.Z.Count)];
        int obsTotal = set.A.Count + set.D.Count + set.Z.Count, ptsTotal = set.Names.Count, fixTotal = known.Count;
        var allNames = set.Names.ToList();
        var issues = new List<NetIssue>();
        var nm = set.Names;
        // (1) điểm gốc thừa
        foreach (var k in known.Keys.Where(k => !nm.Contains(k)).OrderBy(x => x, NameOrder.Instance).ToList())
        {
            var rows = pointsIn.Select((p, r) => (p, r)).Where(t => (t.p.Point ?? "").Trim() == k).Select(t => new NetRef("coord", t.r)).ToList();
            var sim = NetHints.Similar(k, allNames);
            issues.Add(new NetIssue("extra-fixed", [k], rows,
                Lx.T($"Điểm {k} có tọa độ nhưng không có trong trị đo nào – không dùng làm điểm gốc.", $"Point {k} has coordinates but appears in no observation – not used as a fixed point."),
                sim.Count > 0 ? Lx.T($"Có thể chính là {string.Join(" / ", sim)} trong bảng trị đo (gõ khác) – sửa cho thống nhất.", $"Probably the same as {string.Join(" / ", sim)} in the observations (typed differently) – make them match.")
                              : Lx.T("Kiểm tra tên điểm, hoặc xóa dòng nếu không dùng.", "Check the point name, or delete the row if unused.")));
            known.Remove(k); initial.RemoveAll(x => x.Point == k);
        }
        // (2) + (3) lặp: tách phần, rồi tọa độ gần đúng
        for (var pass = 0; pass < 25; pass++)
        {
            var angles = set.A; var dists = set.D; var azs = set.Z; var names = set.Names; var aIdx = set.Ai; var dIdx = set.Di; var zIdx = set.Zi;
            var adj = names.ToDictionary(p => p, _ => new List<string>());
            foreach (var a in angles) { adj[a.Mid].Add(a.Left); adj[a.Left].Add(a.Mid); adj[a.Mid].Add(a.Right); adj[a.Right].Add(a.Mid); }
            foreach (var d in dists) { adj[d.From].Add(d.To); adj[d.To].Add(d.From); }
            foreach (var d in azs) { adj[d.From].Add(d.To); adj[d.To].Add(d.From); }
            var parts = NetParts.Of(names, adj);
            if (parts.Count > 1)
            {
                var d0 = dists; var z0 = azs;
                string? Why(List<string> p)
                {
                    var ps = p.ToHashSet(); var k = p.Count(known.ContainsKey);
                    var hasD = d0.Any(d => ps.Contains(d.From)); var hasZ = z0.Any(d => ps.Contains(d.From));
                    if (o.Free) return k >= 2 && hasD ? null : k < 2 ? Lx.T($"chỉ có {k} điểm có tọa độ (cần ≥ 2)", $"only {k} points with coordinates (≥ 2 needed)") : Lx.T("không có cạnh đo", "no measured distance");
                    if (k >= 2 || (k == 1 && hasZ && hasD)) return null;
                    return k == 0 ? Lx.T("không có điểm gốc và không nối với lưới chính", "no fixed point and not linked to the main network")
                        : !hasZ ? Lx.T("chỉ 1 điểm gốc, thiếu phương vị để định hướng", "only 1 fixed point, no azimuth for orientation")
                        : Lx.T("chỉ 1 điểm gốc, thiếu cạnh đo để xác định tỷ lệ", "only 1 fixed point, no distance for the scale");
                }
                var good = parts.Where(p => Why(p) is null).ToList();
                if (o.Free) good = [.. good.OrderByDescending(p => p.Count(known.ContainsKey)).ThenByDescending(p => p.Count).Take(1)];
                if (good.Count == 0) break;   // không phần nào đạt → để kiểm tra điểm gốc phía sau báo lỗi rõ
                var keepSet = good.SelectMany(p => p).ToHashSet();
                foreach (var p in parts.Where(p => !good.Contains(p)))
                {
                    var ps = p.ToHashSet();
                    var refs = aIdx.Where((_, r) => ps.Contains(angles[r].Mid)).Select(x => new NetRef("angle", x))
                        .Concat(dIdx.Where((_, r) => ps.Contains(dists[r].From)).Select(x => new NetRef("dist", x)))
                        .Concat(zIdx.Where((_, r) => ps.Contains(azs[r].From)).Select(x => new NetRef("az", x))).ToList();
                    var sim = p.SelectMany(x => NetHints.Similar(x, keepSet).Select(y => $"{x} ↔ {y}")).Take(4).ToList();
                    var why = Why(p) ?? Lx.T("ít điểm gốc hơn phần chính (lưới tự do chỉ bình sai một phần)", "fewer coordinated points than the main part (a free network adjusts one part)");
                    issues.Add(new NetIssue("open-part", p, refs,
                        Lx.T($"Phần lưới {p.Count} điểm ({Short(p)}) {why} – không tính, loại {refs.Count} trị đo.", $"Network part of {p.Count} points ({Short(p)}): {why} – not computed, {refs.Count} observations excluded."),
                        sim.Count > 0 ? Lx.T($"Tên gần giống với phần chính (có thể gõ khác): {string.Join("; ", sim)}.", $"Names similar to the main part (possibly typed differently): {string.Join("; ", sim)}.")
                                      : Lx.T("Kiểm tra trị đo nối phần này vào lưới (dòng đang báo lỗi bị bỏ qua) hoặc bổ sung điểm gốc / phương vị.", "Check the observations linking this part (flagged rows are skipped) or add fixed points / an azimuth.")));
                }
                Keep(keepSet.Contains, set);
                set.Names = [.. set.Names.Where(keepSet.Contains)];
                angles = set.A; dists = set.D; azs = set.Z; names = set.Names; aIdx = set.Ai; dIdx = set.Di; zIdx = set.Zi;
                foreach (var k in known.Keys.Where(k => !keepSet.Contains(k)).ToList()) { known.Remove(k); initial.RemoveAll(x => x.Point == k); }
            }
            // (3) điểm không tính được tọa độ gần đúng – chỉ xét khi phần còn lại đủ điểm gốc định vị (thiếu gốc → để kiểm tra điểm gốc phía sau báo rõ)
            var datumOk = o.Free ? known.Count >= 2 && dists.Count > 0 : known.Count >= 2 || (known.Count == 1 && azs.Count > 0 && dists.Count > 0);
            if (!datumOk) break;
            var hd = dists.Select(d => o.Slope ? d with { ValueM = Horizontal(d, o.RefractionK) } : d).ToList();
            List<string> miss;
            try { Provisional(names, known, angles, hd, azs, out _); miss = []; }
            catch (ProvisionalMissing pm) { miss = pm.Missing; }
            catch (ToolException) { miss = []; }
            if (miss.Count == 0) break;
            var ms = miss.ToHashSet();
            foreach (var m in miss.OrderBy(x => x, NameOrder.Instance))
            {
                var refs = aIdx.Where((_, r) => angles[r].Left == m || angles[r].Mid == m || angles[r].Right == m).Select(x => new NetRef("angle", x))
                    .Concat(dIdx.Where((_, r) => dists[r].From == m || dists[r].To == m).Select(x => new NetRef("dist", x)))
                    .Concat(zIdx.Where((_, r) => azs[r].From == m || azs[r].To == m).Select(x => new NetRef("az", x))).ToList();
                int nDir = angles.Count(x => x.Left == m || x.Right == m), nSt = angles.Count(x => x.Mid == m), nD = dists.Count(x => x.From == m || x.To == m);
                var sim = NetHints.Similar(m, names);
                issues.Add(new NetIssue("undetermined", [m], refs,
                    Lx.T($"Điểm {m} không đủ trị đo để xác định (ngắm tới {nDir} lần, đặt máy {nSt} lần, {nD} cạnh) – không tính, loại {refs.Count} trị đo.",
                         $"Point {m} lacks observations to be determined (sighted {nDir} times, station {nSt} times, {nD} distances) – not computed, {refs.Count} observations excluded."),
                    sim.Count > 0 ? Lx.T($"Có thể chính là {string.Join(" / ", sim)} (gõ khác) – sửa tên cho thống nhất.", $"Probably the same as {string.Join(" / ", sim)} (typed differently) – make the names match.")
                                  : Lx.T("Cần ít nhất 2 hướng ngắm từ 2 trạm, hoặc 1 hướng + 1 cạnh; hoặc nhập tọa độ gần đúng.", "Needs at least 2 directions from 2 stations, or 1 direction + 1 distance; or enter approximate coordinates.")));
            }
            Keep(x => !ms.Contains(x), set, all: true);
            angles = set.A; dists = set.D; azs = set.Z;
            set.Names = names = [.. angles.SelectMany(x => new[] { x.Left, x.Mid, x.Right }).Concat(dists.SelectMany(x => new[] { x.From, x.To }))
                .Concat(azs.SelectMany(x => new[] { x.From, x.To })).Distinct().OrderBy(x => x, NameOrder.Instance)];
            var nn = names;
            foreach (var k in known.Keys.Where(k => !nn.Contains(k)).ToList()) { known.Remove(k); initial.RemoveAll(x => x.Point == k); }
            if (names.Count == 0) break;
        }
        return new NetScreenResult(obsTotal, set.A.Count + set.D.Count + set.Z.Count, ptsTotal, set.Names.Count, fixTotal, known.Count, issues);
    }

    /// <summary>Lọc trị đo theo điểm (all: mọi điểm của trị đo phải đạt; mặc định: theo trạm đo / điểm đầu – đủ cho lọc theo phần liên thông).</summary>
    private static void Keep(Func<string, bool> ok, PnSet s, bool all = false)
    {
        var ka = Enumerable.Range(0, s.A.Count).Where(r => all ? ok(s.A[r].Left) && ok(s.A[r].Mid) && ok(s.A[r].Right) : ok(s.A[r].Mid)).ToList();
        var kd = Enumerable.Range(0, s.D.Count).Where(r => all ? ok(s.D[r].From) && ok(s.D[r].To) : ok(s.D[r].From)).ToList();
        var kz = Enumerable.Range(0, s.Z.Count).Where(r => all ? ok(s.Z[r].From) && ok(s.Z[r].To) : ok(s.Z[r].From)).ToList();
        s.Ai = [.. ka.Select(r => s.Ai[r])]; s.A = [.. ka.Select(r => s.A[r])];
        s.Di = [.. kd.Select(r => s.Di[r])]; s.D = [.. kd.Select(r => s.D[r])];
        s.Zi = [.. kz.Select(r => s.Zi[r])]; s.Z = [.. kz.Select(r => s.Z[r])];
    }

    /// <summary>Nghịch đảo ma trận nhỏ (Gauss–Jordan chọn trụ).</summary>
    private static double[,] InvSmall(double[,] a)
    {
        var n = a.GetLength(0);
        var m = new double[n, 2 * n];
        for (var i = 0; i < n; i++) { for (var j = 0; j < n; j++) m[i, j] = a[i, j]; m[i, n + i] = 1; }
        for (var c = 0; c < n; c++)
        {
            var piv = c;
            for (var r = c + 1; r < n; r++) if (Math.Abs(m[r, c]) > Math.Abs(m[piv, c])) piv = r;
            if (Math.Abs(m[piv, c]) < 1e-12) throw new ToolException(Lx.T("Hệ phương trình suy biến – lưới không xác định được (thiếu trị đo hoặc mốc định vị thẳng hàng).", "Singular system – the network is not determinable (missing observations or collinear benchmarks)."));
            if (piv != c) for (var j = 0; j < 2 * n; j++) (m[c, j], m[piv, j]) = (m[piv, j], m[c, j]);
            var d = m[c, c];
            for (var j = 0; j < 2 * n; j++) m[c, j] /= d;
            for (var r = 0; r < n; r++)
                if (r != c && m[r, c] != 0) { var f = m[r, c]; for (var j = 0; j < 2 * n; j++) m[r, j] -= f * m[c, j]; }
        }
        var inv = new double[n, n];
        for (var i = 0; i < n; i++) for (var j = 0; j < n; j++) inv[i, j] = m[i, n + j];
        return inv;
    }
}
