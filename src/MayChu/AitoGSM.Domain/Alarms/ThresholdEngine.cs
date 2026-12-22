using System.Text.Json.Serialization;

namespace AitoGSM.Domain.Alarms;

// =====================================================================================
// CẢNH BÁO VƯỢT NGƯỠNG R01 (ALM-SRS-01…54). Máy tính ngưỡng DUY NHẤT phía máy chủ (ALM-SRS-02).
// Chỉ đánh giá vượt ngưỡng + vòng đời sự kiện; KHÔNG có kế hoạch ứng phó/TARP/phân công (ALM-SRS-01/08/54).
// Không có số ngưỡng mặc định (ALM-SRS-15). Thiếu quy tắc → NOT_CONFIGURED, không bao giờ NORMAL (ALM-SRS-07/27).
// =====================================================================================

public static class AlarmStates
{
    public const string Normal = "NORMAL";
    public const string Active = "ACTIVE";
    public const string NotConfigured = "NOT_CONFIGURED";
    public const string InsufficientData = "INSUFFICIENT_DATA";
}

public static class ThresholdKinds
{
    public const string Absolute = "ABSOLUTE";
    /// <summary>Thay đổi so với baseline đã duyệt (cùng đơn vị) – ALM-SRS-12.</summary>
    public const string BaselineDelta = "BASELINE_DELTA";
    /// <summary>Tốc độ thay đổi theo giờ giữa hai số đo hợp lệ liên tiếp cùng phiên hiệu chuẩn/zero – ALM-SRS-12/24.</summary>
    public const string Rate = "RATE";
    /// <summary>
    /// GD-v3 4.2 «Theo mực nước hồ»: so sánh độ chênh của số đo với GIÁ TRỊ CHUẨN theo mực nước hồ (bảng nội suy tuyến tính mực nước → giá trị,
    /// ngoài bảng lấy giá trị ở đầu bảng gần nhất). Ngưỡng vượt / hồi phục là độ chênh so với giá trị chuẩn đó (cùng đơn vị số đo).
    /// </summary>
    public const string Reservoir = "RESERVOIR";
    public static readonly string[] All = [Absolute, BaselineDelta, Rate, Reservoir];
}

public sealed record ThresholdCondition(string Comparator, double Limit);

/// <summary>Một dòng bảng «Theo mực nước hồ»: mực nước hồ (m) → giá trị chuẩn của số đo.</summary>
public sealed record ReservoirPoint(double Level, double Value);

/// <summary>
/// Một cấp vượt ngưỡng (ALM-ICD-07/08/09/10). Conditions là "bất kỳ điều kiện nào thỏa" – ngưỡng hai phía = hai điều kiện (&lt; thấp, &gt; cao).
/// Thứ tự ưu tiên theo Rank (lớn hơn = nghiêm trọng hơn), KHÔNG theo màu (ALM-SRS-30).
/// </summary>
public sealed record ThresholdLevel(
    string Code, int Rank, string LabelVi, string Kind, IReadOnlyList<ThresholdCondition> Conditions,
    int ConsecutiveValidCount = 1, bool Immediate = false,
    ThresholdCondition? Clear = null, int ConsecutiveClearCount = 1,
    // Hạn tiếp nhận của cấp (phút) – hồ sơ 4.2 cột "Hạn tiếp nhận" (vd Vàng 24 giờ, Cam 4 giờ, Đỏ 30 phút). Null = theo cấu hình ứng phó của đập.
    int? AckMinutes = null,
    // TT1 (R04, 16/12/2026) – lọc nhiễu: mở khi ≥ N (ConsecutiveValidCount) trong M mẫu hợp lệ gần nhất (null = N liên tiếp như cũ);
    // thời gian vượt liên tục tối thiểu (phút); RATE tính bằng hồi quy trên cửa sổ (giờ) với số mẫu tối thiểu (null = giữa 2 số đo như cũ).
    int? WindowCount = null, int? MinDurationMinutes = null, double? RateWindowHours = null, int? RateMinSamples = null,
    // GD-v3 4.2 – loại RESERVOIR: bảng mực nước hồ → giá trị chuẩn; phép đo mực nước hồ (null = cảm biến «Mực nước thượng lưu» của cấu hình đập).
    IReadOnlyList<ReservoirPoint>? ReservoirCurve = null, Guid? ReservoirMeasurementId = null);

/// <summary>Một mẫu hợp lệ lưu trong trạng thái theo dõi để tính tốc độ trên cửa sổ (TT1).</summary>
public sealed record RateSample([property: JsonPropertyName("t")] DateTimeOffset T, [property: JsonPropertyName("v")] double V);

public sealed record AlarmInput(
    string ReadingKey, int ResultVersion, DateTimeOffset MeasuredAt, DateTimeOffset ReceivedAt, double? Value, string? Unit,
    string Quality, bool TimestampTrusted, Guid? CalibrationId, Guid? ZeroId);

public sealed record Verdict(string State, int Rank, string? Level, double? Compared, double? Limit, string? Comparator, double? Exceedance, string Reason)
{
    /// <summary>RS-03: đại lượng đã so của TỪNG cấp (rank → giá trị; null = cấp đó chưa tính được). Dùng cho điều kiện hồi phục của cấp đang mở.</summary>
    public IReadOnlyDictionary<int, double?>? Quantities { get; init; }
}

public static class ThresholdEngine
{
    public static readonly string[] Comparators = [">", ">=", "<", "<="];

    public static bool Compare(string c, double x, double limit) => c switch
    {
        ">" => x > limit, ">=" => x >= limit, "<" => x < limit, "<=" => x <= limit,
        _ => throw new ArgumentException($"Phép so sánh không hợp lệ: {c}"),
    };

    private static bool Upper(string c) => c is ">" or ">=";

    /// <summary>Kiểm tra cấu hình trước khi cho hiệu lực (ALM-SRS-10/11/14, ALM-TC-001/002/008). Trả danh sách lỗi tiếng Việt.</summary>
    public static List<string> Validate(string unit, IReadOnlyList<ThresholdLevel> levels)
    {
        var e = new List<string>();
        if (string.IsNullOrWhiteSpace(unit)) e.Add("Thiếu đơn vị ngưỡng.");
        if (levels.Count == 0) { e.Add("Cần ít nhất một cấp vượt ngưỡng."); return e; }
        if (levels.Select(l => l.Rank).Distinct().Count() != levels.Count || levels.Any(l => l.Rank < 1)) e.Add("Thứ tự ưu tiên (rank) phải ≥ 1 và không trùng.");
        if (levels.Select(l => l.Code).Distinct(StringComparer.OrdinalIgnoreCase).Count() != levels.Count) e.Add("Mã cấp không được trùng.");
        foreach (var l in levels)
        {
            if (string.IsNullOrWhiteSpace(l.Code)) e.Add("Thiếu mã cấp.");
            if (!ThresholdKinds.All.Contains(l.Kind)) e.Add($"Cấp {l.Code}: loại ngưỡng phải là ABSOLUTE / BASELINE_DELTA / RATE / RESERVOIR.");
            if (l.Kind == ThresholdKinds.Reservoir)
            {
                var c = l.ReservoirCurve ?? [];
                if (c.Count < 2) e.Add($"Cấp {l.Code}: bảng theo mực nước hồ cần ít nhất 2 dòng.");
                else if (c.Any(p => !double.IsFinite(p.Level) || !double.IsFinite(p.Value))) e.Add($"Cấp {l.Code}: bảng theo mực nước hồ có giá trị không hợp lệ.");
                else if (c.Zip(c.Skip(1)).Any(z => z.Second.Level <= z.First.Level)) e.Add($"Cấp {l.Code}: mực nước hồ trong bảng phải tăng dần, không trùng.");
            }
            else if (l.ReservoirCurve is { Count: > 0 }) e.Add($"Cấp {l.Code}: bảng mực nước hồ chỉ dùng cho loại RESERVOIR.");
            if (l.Conditions.Count is 0 or > 2) e.Add($"Cấp {l.Code}: cần 1 điều kiện (một phía) hoặc 2 điều kiện (hai phía).");
            foreach (var c in l.Conditions)
            {
                if (!Comparators.Contains(c.Comparator)) e.Add($"Cấp {l.Code}: phép so sánh '{c.Comparator}' không hợp lệ (>, >=, <, <=).");
                if (!double.IsFinite(c.Limit)) e.Add($"Cấp {l.Code}: giá trị ngưỡng không hợp lệ.");
            }
            if (l.Conditions.Count == 2)
            {
                var up = l.Conditions.Where(c => Upper(c.Comparator)).ToList(); var lo = l.Conditions.Where(c => !Upper(c.Comparator)).ToList();
                if (up.Count != 1 || lo.Count != 1) e.Add($"Cấp {l.Code}: ngưỡng hai phía cần một điều kiện dưới (<, <=) và một điều kiện trên (>, >=).");
                else if (lo[0].Limit >= up[0].Limit) e.Add($"Cấp {l.Code}: ngưỡng dưới phải nhỏ hơn ngưỡng trên (không dùng miền đảo).");
            }
            if (l.ConsecutiveValidCount < 1 || l.ConsecutiveValidCount > 1000) e.Add($"Cấp {l.Code}: số mẫu xác nhận 1–1000.");
            if (l.ConsecutiveClearCount < 1 || l.ConsecutiveClearCount > 1000) e.Add($"Cấp {l.Code}: số mẫu hồi phục 1–1000.");
            if (l.Clear is { } cl && (!Comparators.Contains(cl.Comparator) || !double.IsFinite(cl.Limit))) e.Add($"Cấp {l.Code}: điều kiện hồi phục không hợp lệ.");
            if (l.AckMinutes is { } am && (am < 1 || am > 7 * 24 * 60)) e.Add($"Cấp {l.Code}: hạn tiếp nhận 1 phút – 7 ngày.");
            if (l.WindowCount is { } m && (m < l.ConsecutiveValidCount || m > 1000)) e.Add($"Cấp {l.Code}: N trong M – M phải ≥ N và ≤ 1000.");
            if (l.MinDurationMinutes is { } md && (md < 0 || md > 7 * 24 * 60)) e.Add($"Cấp {l.Code}: thời gian vượt tối thiểu 0 phút – 7 ngày.");
            if (l.RateWindowHours is { } wh && (wh < 1 || wh > 24 * 30)) e.Add($"Cấp {l.Code}: cửa sổ tính tốc độ 1 giờ – 30 ngày.");
            if (l.RateMinSamples is { } rm && (rm < 3 || rm > 10000)) e.Add($"Cấp {l.Code}: số mẫu tối thiểu của cửa sổ tốc độ ≥ 3.");
            if ((l.RateWindowHours is not null || l.RateMinSamples is not null) && l.Kind != ThresholdKinds.Rate) e.Add($"Cấp {l.Code}: cửa sổ tốc độ chỉ dùng cho loại RATE.");
        }
        // Cấp nghiêm trọng hơn phải "xa" hơn theo đúng chiều (ALM-TC-002): phía trên tăng dần, phía dưới giảm dần.
        var ordered = levels.OrderBy(l => l.Rank).ToList();
        for (var i = 1; i < ordered.Count; i++)
        {
            var a = ordered[i - 1]; var b = ordered[i];
            if (a.Kind != b.Kind) continue;
            var au = a.Conditions.FirstOrDefault(c => Upper(c.Comparator)); var bu = b.Conditions.FirstOrDefault(c => Upper(c.Comparator));
            var al = a.Conditions.FirstOrDefault(c => !Upper(c.Comparator)); var bl = b.Conditions.FirstOrDefault(c => !Upper(c.Comparator));
            if (au is not null && bu is not null && bu.Limit < au.Limit) e.Add($"Cấp {b.Code} (nghiêm trọng hơn) có ngưỡng trên nhỏ hơn cấp {a.Code} – cấu hình đảo chiều.");
            if (al is not null && bl is not null && bl.Limit > al.Limit) e.Add($"Cấp {b.Code} (nghiêm trọng hơn) có ngưỡng dưới lớn hơn cấp {a.Code} – cấu hình đảo chiều.");
        }
        return e;
    }

    /// <summary>
    /// Đánh giá MỘT số đo theo quy tắc đang hiệu lực (ALM-SRS-25…30). Không tự nâng SUSPECT/INVALID thành VALID; sai đơn vị/đồng hồ → INSUFFICIENT_DATA.
    /// baseline: giá trị baseline đã duyệt cùng đơn vị (cho BASELINE_DELTA); previous: số đo hợp lệ trước đó (cho RATE).
    /// </summary>
    public static Verdict Evaluate(AlarmInput x, string ruleUnit, IReadOnlyList<ThresholdLevel> levels, double? baseline = null, AlarmInput? previous = null,
        IReadOnlyList<RateSample>? history = null, double? reservoirLevel = null)
    {
        if (levels.Count == 0) return new(AlarmStates.NotConfigured, 0, null, null, null, null, null, "Chưa cấu hình ngưỡng");
        if (x.Quality != "VALID") return Insufficient($"Chất lượng số đo {x.Quality} – không đủ căn cứ kết luận");
        if (!x.TimestampTrusted) return Insufficient("Đồng hồ nguồn không đáng tin");
        if (x.Value is not { } v || !double.IsFinite(v)) return Insufficient("Không có giá trị số hợp lệ");
        if (string.IsNullOrWhiteSpace(x.Unit)) return Insufficient("Số đo không có đơn vị");
        if (!string.Equals(x.Unit, ruleUnit, StringComparison.Ordinal)) return Insufficient($"Đơn vị số đo {x.Unit} khác đơn vị ngưỡng {ruleUnit}");

        Verdict? top = null;
        string? insufficient = null;
        var quantities = new Dictionary<int, double?>();
        foreach (var l in levels.OrderByDescending(l => l.Rank))
        {
            double? cmp = l.Kind switch
            {
                ThresholdKinds.Absolute => v,
                ThresholdKinds.BaselineDelta => baseline is { } b ? v - b : null,
                ThresholdKinds.Rate when l.RateWindowHours is { } wh =>
                    RateWindow([.. (history ?? []).Where(h => h.T < x.MeasuredAt).Select(h => (h.T, h.V)), (x.MeasuredAt, v)], wh, l.RateMinSamples ?? 3),
                ThresholdKinds.Rate => Rate(x, previous),
                ThresholdKinds.Reservoir => reservoirLevel is { } h && ReservoirExpected(l.ReservoirCurve, h) is { } ex ? v - ex : null,
                _ => null,
            };
            quantities[l.Rank] = cmp;
            if (cmp is not { } c)
            {
                insufficient ??= l.Kind == ThresholdKinds.Reservoir ? "Chưa có số đo mực nước hồ hợp lệ gần thời điểm đo"
                    : l.Kind != ThresholdKinds.Rate ? "Chưa có baseline đã duyệt"
                    : l.RateWindowHours is { } w ? $"Chưa đủ {l.RateMinSamples ?? 3} số đo hợp lệ trong cửa sổ {w:0.#} giờ để tính tốc độ"
                    : "Chưa đủ hai số đo hợp lệ cùng phiên hiệu chuẩn/zero để tính tốc độ";
                continue;
            }
            foreach (var cond in l.Conditions)
                if (Compare(cond.Comparator, c, cond.Limit))
                {
                    top = new(AlarmStates.Active, l.Rank, l.Code, c, cond.Limit, cond.Comparator, Math.Abs(c - cond.Limit), $"Vượt cấp {l.Code}");
                    break;
                }
            if (top is not null) break;
        }
        if (top is not null) return top with { Quantities = quantities };
        if (insufficient is not null && levels.All(l => l.Kind != ThresholdKinds.Absolute)) return Insufficient(insufficient);
        return new(AlarmStates.Normal, 0, null, v, null, null, null, "Không vượt ngưỡng (không đồng nghĩa công trình an toàn)") { Quantities = quantities };
    }

    /// <summary>
    /// GD-v3 4.2: giá trị chuẩn theo mực nước hồ – nội suy tuyến tính trên bảng (sắp theo mực nước); ngoài phạm vi bảng lấy giá trị đầu bảng gần nhất.
    /// Bảng thiếu (&lt; 2 dòng) hoặc mực nước không hợp lệ → null.
    /// </summary>
    public static double? ReservoirExpected(IReadOnlyList<ReservoirPoint>? curve, double level)
    {
        if (curve is not { Count: >= 2 } || !double.IsFinite(level)) return null;
        var c = curve.OrderBy(p => p.Level).ToList();
        if (level <= c[0].Level) return c[0].Value;
        if (level >= c[^1].Level) return c[^1].Value;
        for (var i = 1; i < c.Count; i++)
            if (level <= c[i].Level)
            {
                var a = c[i - 1]; var b = c[i];
                return b.Level == a.Level ? b.Value : a.Value + (b.Value - a.Value) * (level - a.Level) / (b.Level - a.Level);
            }
        return c[^1].Value;
    }

    /// <summary>Tốc độ /giờ; không tính khi Δt ≤ 0 hoặc khác phiên hiệu chuẩn/zero (ALM-TC-027/028).</summary>
    public static double? Rate(AlarmInput x, AlarmInput? prev)
    {
        if (prev?.Value is not { } pv || x.Value is not { } v) return null;
        if (prev.CalibrationId != x.CalibrationId || prev.ZeroId != x.ZeroId) return null;
        var h = (x.MeasuredAt - prev.MeasuredAt).TotalHours;
        return h <= 0 ? null : (v - pv) / h;
    }

    /// <summary>
    /// TT1: tốc độ /giờ = hệ số góc hồi quy bình phương nhỏ nhất trên các mẫu trong cửa sổ [t_cuối − windowH, t_cuối].
    /// Ít hơn minSamples mẫu hoặc mọi mẫu cùng thời điểm → null (không kết luận).
    /// </summary>
    public static double? RateWindow(IEnumerable<(DateTimeOffset T, double V)> samples, double windowH, int minSamples)
    {
        var all = samples.OrderBy(s => s.T).ToList();
        if (all.Count == 0) return null;
        var end = all[^1].T;
        var w = all.Where(s => (end - s.T).TotalHours <= windowH).ToList();
        if (w.Count < Math.Max(2, minSamples)) return null;
        var xs = w.Select(s => (s.T - end).TotalHours).ToList();
        double mx = xs.Average(), my = w.Average(s => s.V), sxx = 0, sxy = 0;
        for (var i = 0; i < w.Count; i++) { sxx += (xs[i] - mx) * (xs[i] - mx); sxy += (xs[i] - mx) * (w[i].V - my); }
        return sxx <= 0 ? null : sxy / sxx;
    }

    /// <summary>
    /// Điều kiện hồi phục của cấp đang mở: có Clear (vùng trễ) thì phải thỏa Clear; không có thì chỉ cần không còn vượt cấp đó.
    /// RS-03: so với đại lượng của CHÍNH cấp đang mở (tốc độ / chênh baseline / chênh theo mực nước hồ), không phải giá trị tuyệt đối hay đại lượng
    /// của cấp khác; cấp đang mở chưa tính được (thiếu số liệu) → không hồi phục (ALM-SRS-36).
    /// </summary>
    public static bool ClearSatisfied(ThresholdLevel open, Verdict v)
    {
        if (!(v.State == AlarmStates.Normal || (v.State == AlarmStates.Active && v.Rank < open.Rank))) return false;
        double? q = v.Quantities is { } d ? d.GetValueOrDefault(open.Rank) : v.Compared;
        if (q is not { } c) return false;
        return open.Clear is null || Compare(open.Clear.Comparator, c, open.Clear.Limit);
    }

    private static Verdict Insufficient(string reason) => new(AlarmStates.InsufficientData, 0, null, null, null, null, null, reason);
}

/// <summary>Trạng thái theo dõi của một (quy tắc, phép đo): cấp đang mở và bộ đếm xác nhận/hồi phục. Lưu bền để khởi động lại không mất (ALM-SRS-50).</summary>
public sealed class EpisodeState
{
    [JsonPropertyName("open")] public int OpenRank { get; set; }
    /// <summary>Số mẫu hợp lệ liên tiếp đạt ≥ cấp k (theo rank).</summary>
    [JsonPropertyName("counts")] public Dictionary<int, int> Counts { get; set; } = [];
    [JsonPropertyName("clear")] public int ClearCount { get; set; }
    /// <summary>TT1 – N trong M: chuỗi kết quả M mẫu gần nhất theo cấp ('1' = đạt ≥ cấp, '0' = không).</summary>
    [JsonPropertyName("hist")] public Dictionary<int, string> Hist { get; set; } = [];
    /// <summary>TT1 – thời gian tối thiểu: thời điểm bắt đầu chuỗi vượt liên tục theo cấp.</summary>
    [JsonPropertyName("run")] public Dictionary<int, DateTimeOffset> RunStart { get; set; } = [];
    /// <summary>TT1 – mẫu hợp lệ gần đây (cùng phiên hiệu chuẩn/zero) để tính tốc độ trên cửa sổ.</summary>
    [JsonPropertyName("samples")] public List<RateSample> Samples { get; set; } = [];
    [JsonPropertyName("cal")] public Guid? SampleCalibrationId { get; set; }
    [JsonPropertyName("zero")] public Guid? SampleZeroId { get; set; }
    /// <summary>QM-02 – con trỏ hàng đợi trong nhóm cùng mốc (kết quả kỹ thuật): xem <see cref="AlarmQueue"/>. Chỉ dùng khi <see cref="QueueTs"/> = mốc hiện tại.</summary>
    [JsonPropertyName("qts")] public DateTime? QueueTs { get; set; }
    [JsonPropertyName("qat")] public DateTime? QueueMeasuredAt { get; set; }
}

public sealed record Transition(int FromRank, int ToRank);

public static class EpisodeTracker
{
    /// <summary>
    /// Áp một kết quả đánh giá (số đo trực tiếp, không phải gửi bù) vào trạng thái. Trả chuyển cấp nếu có.
    /// - INSUFFICIENT_DATA: ngắt chuỗi xác nhận, KHÔNG tự đóng sự kiện (ALM-SRS-36, ALM-TC-035).
    /// - Lên cấp: cần N mẫu hợp lệ liên tiếp ≥ cấp đó, trừ cấp Immediate (ALM-SRS-31/32).
    /// - Xuống cấp/hồi phục: cần điều kiện hồi phục (vùng trễ) đủ số mẫu (ALM-SRS-33/34).
    /// </summary>
    public static Transition? Step(EpisodeState s, Verdict v, IReadOnlyList<ThresholdLevel> levels, DateTimeOffset? at = null)
    {
        if (v.State is AlarmStates.InsufficientData or AlarmStates.NotConfigured) { s.Counts.Clear(); s.Hist.Clear(); s.RunStart.Clear(); s.ClearCount = 0; return null; }
        var rank = v.State == AlarmStates.Active ? v.Rank : 0;
        foreach (var l in levels)
        {
            var hit = rank >= l.Rank;
            s.Counts[l.Rank] = hit ? s.Counts.GetValueOrDefault(l.Rank) + 1 : 0;
            if (l.WindowCount is { } m)
            {
                var h = s.Hist.GetValueOrDefault(l.Rank, "") + (hit ? '1' : '0');
                s.Hist[l.Rank] = h.Length > m ? h[^m..] : h;
            }
            if (!hit) s.RunStart.Remove(l.Rank);
            else if (at is { } t && !s.RunStart.ContainsKey(l.Rank)) s.RunStart[l.Rank] = t;
        }

        // TT1: đủ điều kiện mở cấp – báo ngay; hoặc (N liên tiếp | N trong M) và đã vượt liên tục đủ thời gian tối thiểu
        bool Ready(ThresholdLevel l)
        {
            if (l.Immediate) return true;
            var enough = l.WindowCount is not null
                ? s.Hist.GetValueOrDefault(l.Rank, "").Count(ch => ch == '1') >= l.ConsecutiveValidCount
                : s.Counts[l.Rank] >= l.ConsecutiveValidCount;
            if (!enough) return false;
            if (l.MinDurationMinutes is not { } md || at is not { } now) return true;
            return s.RunStart.TryGetValue(l.Rank, out var st) && (now - st).TotalMinutes >= md;
        }

        // RS-02: bản quy tắc mới không còn cấp đang mở (bỏ cấp / đổi số cấp) → đồng bộ ngay về cấp theo quy tắc mới.
        // Không có vùng trễ của cấp đã bỏ để chờ; trước đây levels.Single(...) ném lỗi làm đứng cả bộ đánh giá.
        if (s.OpenRank > 0 && !levels.Any(l => l.Rank == s.OpenRank))
        {
            s.ClearCount = 0;
            var sync = new Transition(s.OpenRank, rank);
            s.OpenRank = rank;
            return sync.FromRank == sync.ToRank ? null : sync;
        }
        if (rank > s.OpenRank)
        {
            s.ClearCount = 0;
            var target = levels.Where(l => l.Rank > s.OpenRank && l.Rank <= rank && Ready(l))
                .Select(l => l.Rank).DefaultIfEmpty(0).Max();
            if (target <= s.OpenRank) return null;
            var t = new Transition(s.OpenRank, target);
            s.OpenRank = target;
            return t;
        }
        if (rank < s.OpenRank)
        {
            var open = levels.Single(l => l.Rank == s.OpenRank);
            if (!ThresholdEngine.ClearSatisfied(open, v)) { s.ClearCount = 0; return null; }
            s.ClearCount++;
            if (s.ClearCount < open.ConsecutiveClearCount) return null;
            s.ClearCount = 0;
            var t = new Transition(s.OpenRank, rank);
            s.OpenRank = rank;
            return t;
        }
        s.ClearCount = 0;
        return null;
    }

    /// <summary>
    /// TT1: ghi số đo hợp lệ (trực tiếp) vào bộ đệm tốc độ khi quy tắc có cấp RATE theo cửa sổ. Đổi phiên hiệu chuẩn/zero → xóa bộ đệm
    /// (không tính tốc độ qua hai phiên). Chỉ giữ mẫu trong cửa sổ lớn nhất, tối đa 5 000 mẫu.
    /// </summary>
    public static void Remember(EpisodeState s, AlarmInput x, IReadOnlyList<ThresholdLevel> levels)
    {
        var win = levels.Where(l => l.Kind == ThresholdKinds.Rate && l.RateWindowHours is not null).Select(l => l.RateWindowHours!.Value).DefaultIfEmpty(0).Max();
        if (win <= 0) { s.Samples.Clear(); return; }
        if (x.Quality != "VALID" || !x.TimestampTrusted || x.Value is not { } v || !double.IsFinite(v)) return;
        if (s.SampleCalibrationId != x.CalibrationId || s.SampleZeroId != x.ZeroId)
        {
            s.Samples.Clear(); s.SampleCalibrationId = x.CalibrationId; s.SampleZeroId = x.ZeroId;
        }
        if (s.Samples.Count > 0 && x.MeasuredAt <= s.Samples[^1].T) return; // chỉ số đo mới hơn
        s.Samples.Add(new RateSample(x.MeasuredAt, v));
        s.Samples.RemoveAll(r => (x.MeasuredAt - r.T).TotalHours > win);
        if (s.Samples.Count > 5000) s.Samples.RemoveRange(0, s.Samples.Count - 5000);
    }
}

/// <summary>GD-v3 4.2: mực nước hồ dùng cho một số đo – số đo mực nước gần nhất TRƯỚC hoặc TẠI thời điểm đo, không cũ quá <c>maxAge</c>.</summary>
public static class ReservoirLookup
{
    public static double? At(IReadOnlyList<(DateTimeOffset T, double V)> sorted, DateTimeOffset at, TimeSpan maxAge)
    {
        double? best = null; DateTimeOffset bt = default;
        foreach (var (t, v) in sorted)
        {
            if (t > at) break;
            best = v; bt = t;
        }
        return best is { } b && at - bt <= maxAge ? b : null;
    }
}
