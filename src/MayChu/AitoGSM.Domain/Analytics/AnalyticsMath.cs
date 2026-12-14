namespace AitoMonitoring.Domain.Analytics;

// =====================================================================================
// ANALYTICS & QA R01 – thuật toán (ALG-07…ALG-15). Mọi phát hiện là CHỨNG CỨ / CAN_XAC_MINH, không phải mức cảnh báo an toàn
// (ANA-SRS-003/042, ANA-ICD-038). Không sửa/xóa dữ liệu nguồn – chỉ gắn cờ (ANA-SRS-025/033).
// Tham số (cửa sổ, k, số mẫu kẹt) do dự án chọn và được ghi vào phiên phân tích; không phải ngưỡng an toàn (ANA-SRS-065).
// =====================================================================================

public sealed class AnalyticsException(string code) : Exception(code) { public string Code { get; } = code; }

public static class Flags
{
    public const string NotEvaluated = "NOT_EVALUATED";
    public const string NotFlagged = "NOT_FLAGGED";
    public const string OutlierCandidate = "OUTLIER_CANDIDATE";
    public const string ZeroDispersionReview = "ZERO_DISPERSION_REVIEW";
}

public static class Classifications
{
    public const string CanXacMinh = "CAN_XAC_MINH";
    public const string LoiThietBi = "LOI_THIET_BI";
    public const string DaoDongBinhThuong = "DAO_DONG_BINH_THUONG";
    public const string UngXuThatGiaiThichDuoc = "UNG_XU_THAT_GIAI_THICH_DUOC";
    public const string UngXuThatChuaGiaiThichDuoc = "UNG_XU_THAT_CHUA_GIAI_THICH_DUOC";
    public static readonly string[] All = [CanXacMinh, LoiThietBi, DaoDongBinhThuong, UngXuThatGiaiThichDuoc, UngXuThatChuaGiaiThichDuoc];
}

/// <summary>Bằng chứng do kỹ sư xác nhận khi xem xét một nghi vấn (ALG-15).</summary>
public sealed record Evidence(bool QaChecked = false, bool CrossChecked = false, bool InstrumentFaultVerified = false, bool NormalEnvelopeVerified = false,
    bool PhysicalResponseVerified = false, bool CauseDocumented = false, bool CauseResearched = false);

public sealed record RobustStats(int N, double Median, double Mad, double Q1, double Q3, double Iqr, double Min, double Max);
public sealed record MannKendall(string Status, double? S, double? Z, double? PValue, string Reason);
public sealed record ChangeCandidate(int Index, double Before, double After, double Delta);

public static class AnalyticsMath
{
    public static double Median(IReadOnlyList<double> x)
    {
        if (x.Count == 0) throw new AnalyticsException("INSUFFICIENT_DATA");
        var s = x.Order().ToArray();
        var m = s.Length / 2;
        return s.Length % 2 == 1 ? s[m] : (s[m - 1] + s[m]) / 2.0;
    }

    /// <summary>median và MAD (không nhân hệ số chuẩn hóa) – ALG-07.</summary>
    public static (double Median, double Mad) MedMad(IEnumerable<double?> values)
    {
        var x = values.Where(v => v is { } d && double.IsFinite(d)).Select(v => v!.Value).ToList();
        if (x.Count == 0) throw new AnalyticsException("INSUFFICIENT_DATA");
        var m = Median(x);
        return (m, Median(x.Select(v => Math.Abs(v - m)).ToList()));
    }

    /// <summary>Phân vị nội suy tuyến tính (Hyndman–Fan loại 7, như Excel PERCENTILE.INC) – phương pháp được ghi rõ (ALG-07).</summary>
    public static double Quantile(IReadOnlyList<double> sorted, double p)
    {
        if (sorted.Count == 0) throw new AnalyticsException("INSUFFICIENT_DATA");
        var h = (sorted.Count - 1) * p;
        var lo = (int)Math.Floor(h);
        var hi = Math.Min(lo + 1, sorted.Count - 1);
        return sorted[lo] + (h - lo) * (sorted[hi] - sorted[lo]);
    }

    public static RobustStats Stats(IReadOnlyList<double> x)
    {
        var (m, mad) = MedMad(x.Select(v => (double?)v));
        var s = x.Order().ToArray();
        var q1 = Quantile(s, 0.25); var q3 = Quantile(s, 0.75);
        return new(s.Length, m, mad, q1, q3, q3 - q1, s[0], s[^1]);
    }

    /// <summary>Độ dốc Theil–Sen theo NGÀY trên thời gian thực, bước không đều (ALG-09). Thời gian phải UTC và không trùng.</summary>
    public static (double SlopePerDay, int Pairs) TheilSen(IReadOnlyList<(DateTimeOffset T, double X)> points)
    {
        if (points.Any(p => p.T.Offset != TimeSpan.Zero)) throw new AnalyticsException("TIME_NOT_UTC");
        var p = points.OrderBy(z => z.T).ToArray();
        if (p.Select(z => z.T).Distinct().Count() != p.Length) throw new AnalyticsException("TIMESTAMP_COLLISION_NEEDS_QA");
        if (p.Length > 3000) p = Thin(p, 3000); // giới hạn O(n²); lấy mẫu đều theo thời gian, ghi trong kết quả
        var slopes = new List<double>(p.Length * (p.Length - 1) / 2);
        for (var i = 0; i < p.Length; i++)
            for (var j = i + 1; j < p.Length; j++)
            {
                var dt = (p[j].T - p[i].T).TotalDays;
                if (dt > 0) slopes.Add((p[j].X - p[i].X) / dt);
            }
        if (slopes.Count == 0) throw new AnalyticsException("INSUFFICIENT_PAIRS");
        return (Median(slopes), slopes.Count);
    }

    private static (DateTimeOffset T, double X)[] Thin((DateTimeOffset T, double X)[] p, int n)
    {
        var step = (double)(p.Length - 1) / (n - 1);
        return Enumerable.Range(0, n).Select(i => p[(int)Math.Round(i * step)]).Distinct().ToArray();
    }

    /// <summary>Hampel – chỉ gắn cờ, không sửa mảng vào (ALG-08). Cửa sổ lẻ ≥ 3; MAD = 0 → không chia, đưa ZERO_DISPERSION_REVIEW.</summary>
    public static string[] Hampel(IReadOnlyList<double?> values, int window = 5, double k = 3.0)
    {
        if (window < 3 || window % 2 == 0) throw new AnalyticsException("WINDOW_ODD_REQUIRED");
        if (!(k > 0) || !double.IsFinite(k)) throw new AnalyticsException("K_INVALID");
        var r = window / 2;
        var outp = new string[values.Count];
        for (var i = 0; i < values.Count; i++)
        {
            var sub = new List<double>();
            for (var j = Math.Max(0, i - r); j < Math.Min(values.Count, i + r + 1); j++) if (values[j] is { } v) sub.Add(v);
            if (values[i] is not { } x || sub.Count < 3) { outp[i] = Flags.NotEvaluated; continue; }
            var (m, mad) = MedMad(sub.Select(v => (double?)v));
            if (mad == 0) { outp[i] = x != m ? Flags.ZeroDispersionReview : Flags.NotFlagged; continue; }
            outp[i] = Math.Abs(x - m) > k * 1.4826 * mad ? Flags.OutlierCandidate : Flags.NotFlagged;
        }
        return outp;
    }

    /// <summary>Khe theo lịch cố định (mẫu tham chiếu ALG-04): mỗi slot so với số đo trong dung sai, không tái dùng mẫu; bỏ qua cửa sổ tạm dừng.</summary>
    public static List<DateTimeOffset> DetectGaps(int expectedSeconds, IEnumerable<DateTimeOffset> observed, DateTimeOffset start, DateTimeOffset end,
        IReadOnlyList<(DateTimeOffset From, DateTimeOffset To)>? paused = null, int toleranceSeconds = 0)
    {
        if (expectedSeconds < 60) throw new AnalyticsException("INTERVAL_BELOW_PLATFORM_MINIMUM");
        if (toleranceSeconds < 0 || toleranceSeconds >= expectedSeconds / 2.0) throw new AnalyticsException("INVALID_TOLERANCE");
        var available = observed.ToList();
        var miss = new List<DateTimeOffset>();
        for (var t = start; t <= end; t = t.AddSeconds(expectedSeconds))
        {
            if (paused?.Any(p => p.From <= t && t < p.To) == true) continue;
            var slot = t;
            var hits = available.Select((v, j) => (D: Math.Abs((v - slot).TotalSeconds), J: j)).Where(h => h.D <= toleranceSeconds).OrderBy(h => h.D).ToList();
            if (hits.Count > 0) available.RemoveAt(hits[0].J);
            else miss.Add(t);
        }
        return miss;
    }

    /// <summary>Khoảng thiếu thực tế: hai số đo liên tiếp cách nhau &gt; 1,5 chu kỳ → khoảng thiếu (số lượt thiếu ước tính). Không tạo mẫu 0 (ANA-ICD-016).</summary>
    public static List<(DateTimeOffset From, DateTimeOffset To, int Missing)> GapIntervals(IReadOnlyList<DateTimeOffset> sortedTimes, int expectedSeconds)
    {
        var res = new List<(DateTimeOffset, DateTimeOffset, int)>();
        for (var i = 1; i < sortedTimes.Count; i++)
        {
            var dt = (sortedTimes[i] - sortedTimes[i - 1]).TotalSeconds;
            if (dt > 1.5 * expectedSeconds) res.Add((sortedTimes[i - 1], sortedTimes[i], (int)Math.Round(dt / expectedSeconds) - 1));
        }
        return res;
    }

    /// <summary>Mann–Kendall (ALG-10): chỉ đánh giá khi n ≥ 10 và không có tự tương quan bậc 1 đáng kể; nếu không → NOT_EVALUATED, không xuất p-value.</summary>
    public static MannKendall MannKendallTest(IReadOnlyList<double> x)
    {
        var n = x.Count;
        if (n < 10) return new(Flags.NotEvaluated, null, null, null, "Cần ≥ 10 mẫu hợp lệ");
        double s = 0;
        for (var i = 0; i < n - 1; i++) for (var j = i + 1; j < n; j++) s += Math.Sign(x[j] - x[i]);
        var r1 = Lag1(x);
        if (Math.Abs(r1) > 1.96 / Math.Sqrt(n))
            return new(Flags.NotEvaluated, s, null, null, $"Tự tương quan bậc 1 = {r1:0.00} – giả định độc lập không đạt, không báo p-value");
        var ties = x.GroupBy(v => v).Select(g => g.Count()).Where(c => c > 1);
        var varS = (n * (n - 1.0) * (2 * n + 5) - ties.Sum(t => t * (t - 1.0) * (2 * t + 5))) / 18.0;
        if (varS <= 0) return new(Flags.NotEvaluated, s, null, null, "Phương sai bằng 0 (chuỗi hằng)");
        var z = s > 0 ? (s - 1) / Math.Sqrt(varS) : s < 0 ? (s + 1) / Math.Sqrt(varS) : 0;
        return new("EVALUATED", s, z, 2 * (1 - NormalCdf(Math.Abs(z))), "Chưa xét tính mùa – chỉ tham khảo");
    }

    public static double Lag1(IReadOnlyList<double> x)
    {
        var m = x.Average();
        double num = 0, den = 0;
        for (var i = 0; i < x.Count; i++) { den += (x[i] - m) * (x[i] - m); if (i > 0) num += (x[i] - m) * (x[i - 1] - m); }
        return den == 0 ? 0 : num / den;
    }

    public static double NormalCdf(double z)
    {
        // Abramowitz–Stegun 7.1.26 (sai số < 1,5e-7)
        var t = 1 / (1 + 0.3275911 * Math.Abs(z) / Math.Sqrt(2));
        var y = 1 - (((((1.061405429 * t - 1.453152027) * t) + 1.421413741) * t - 0.284496736) * t + 0.254829592) * t * Math.Exp(-z * z / 2);
        return 0.5 * (1 + Math.Sign(z) * y);
    }

    /// <summary>Nghi vấn bước nhảy (ALG-11): chênh median hai cửa sổ cân bằng trước/sau &gt; max(k·1,4826·MAD gộp, độ lặp lại). Chỉ là nghi vấn.</summary>
    public static List<ChangeCandidate> ChangeCandidates(IReadOnlyList<double> x, int half, double k, double repeatability = 0)
    {
        var res = new List<ChangeCandidate>();
        if (half < 3 || x.Count < 2 * half) return res;
        // Nhiễu nền: lớn nhất của MAD hai cửa sổ, MAD sai phân bậc 1 của cả chuỗi (/√2) và độ lặp lại thiết bị.
        var diffs = x.Zip(x.Skip(1), (a, b) => Math.Abs(b - a)).ToList();
        var madDiff = diffs.Count > 0 ? Median(diffs) / Math.Sqrt(2) : 0; // median |Δx| bền với chính bước nhảy
        // Mỗi vùng liên tiếp vượt nhiễu → MỘT nghi vấn tại giữa vùng (tránh báo lặp quanh một bước nhảy).
        var runStart = -1;
        void Close(int end)
        {
            var c = (runStart + end) / 2;
            var (mb, _) = MedMad(x.Skip(c - half).Take(half).Select(v => (double?)v)); var (ma, _) = MedMad(x.Skip(c).Take(half).Select(v => (double?)v));
            res.Add(new(c, mb, ma, ma - mb));
        }
        for (var i = half; i <= x.Count - half; i++)
        {
            var (mb, madB) = MedMad(x.Skip(i - half).Take(half).Select(v => (double?)v)); var (ma, madA) = MedMad(x.Skip(i).Take(half).Select(v => (double?)v));
            var noise = Math.Max(k * 1.4826 * Math.Max(Math.Max(madB, madA), madDiff), repeatability);
            var hit = Math.Abs(ma - mb) > noise && Math.Abs(ma - mb) > 0;
            if (hit && runStart < 0) runStart = i;
            else if (!hit && runStart >= 0) { Close(i - 1); runStart = -1; }
        }
        if (runStart >= 0) Close(x.Count - half);
        return res;
    }

    /// <summary>Kẹt số (ANA-ICD-023): ≥ minRun giá trị bằng nhau liên tiếp → STUCK_CANDIDATE (chỉ nghi vấn, phải xét độ phân giải/DAQ).</summary>
    public static List<(int Start, int Length, double Value)> StuckRuns(IReadOnlyList<double> x, int minRun)
    {
        var res = new List<(int, int, double)>();
        if (minRun < 2) return res;
        var start = 0;
        for (var i = 1; i <= x.Count; i++)
            if (i == x.Count || x[i] != x[start])
            {
                if (i - start >= minRun) res.Add((start, i - start, x[start]));
                start = i;
            }
        return res;
    }

    /// <summary>Phân loại bốn nhóm (ALG-15): thiếu kiểm tra QA hoặc đối chiếu độc lập → CAN_XAC_MINH; không tự suy diễn.</summary>
    public static string Classify(Evidence e)
    {
        if (!e.QaChecked || !e.CrossChecked) return Classifications.CanXacMinh;
        if (e.InstrumentFaultVerified) return Classifications.LoiThietBi;
        if (e.NormalEnvelopeVerified) return Classifications.DaoDongBinhThuong;
        if (e.PhysicalResponseVerified && e.CauseDocumented) return Classifications.UngXuThatGiaiThichDuoc;
        if (e.PhysicalResponseVerified && e.CauseResearched) return Classifications.UngXuThatChuaGiaiThichDuoc;
        return Classifications.CanXacMinh;
    }
}
