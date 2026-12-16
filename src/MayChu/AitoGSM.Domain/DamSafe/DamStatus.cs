namespace AitoGSM.Domain.DamSafe;

// =====================================================================================
// AITODAM SAFETY (R09; R07.1–R07.6; R08 – chủ dự án duyệt 30/11/2026). Từ điển trạng thái DÙNG CHUNG xuyên 6 mô-đun (R08 P0-01, §05).
// Ba trục TÁCH NHAU: chất lượng dữ liệu · tình trạng mô hình/kết quả · cấp cảnh báo (theo dự án). Không trục nào suy ra "an toàn".
// Thiếu dữ liệu / không áp dụng: giá trị null + trạng thái, KHÔNG BAO GIỜ gán 0 (R08 §06).
// =====================================================================================

/// <summary>Trạng thái kết quả phân tích (R07.1 §5 ICD; R07.2; R07.3; R07.4 ICD).</summary>
public static class ResultStatus
{
    public const string Valid = "VALID";
    public const string Provisional = "PROVISIONAL";
    public const string ReviewRequired = "REVIEW_REQUIRED";
    public const string InsufficientData = "INSUFFICIENT_DATA";
    public const string OutOfDomain = "OUT_OF_DOMAIN";
    public const string NotApplicable = "NOT_APPLICABLE";
    public const string ModelInvalid = "MODEL_INVALID";
    public const string CalculationFailed = "CALCULATION_FAILED";
    public static readonly string[] All = [Valid, Provisional, ReviewRequired, InsufficientData, OutOfDomain, NotApplicable, ModelInvalid, CalculationFailed];
}

/// <summary>Nguồn của một giá trị (R07.2 ICD; R08 P0-03).</summary>
public static class SourceTypes
{
    public const string Raw = "RAW", Converted = "CONVERTED", Corrected = "CORRECTED", Interpolated = "INTERPOLATED", Simulated = "SIMULATED", Predicted = "PREDICTED";
}

/// <summary>Đánh giá bằng chứng theo cơ chế (R08 §05; R07.5 ICD assessment).</summary>
public static class EvidenceStatus
{
    public const string Supported = "SUPPORTED";
    public const string Inconclusive = "INCONCLUSIVE";
    public const string EvidenceGap = "EVIDENCE_GAP";
    public const string Refuted = "REFUTED";
}

/// <summary>Phân loại một tín hiệu bất thường (R07.1 §6, R07.2 SP-07, R07.5 AC-02).</summary>
public static class AnomalyClass
{
    public const string InstrumentFault = "INSTRUMENT_FAULT";
    public const string NormalVariation = "NORMAL_VARIATION";
    public const string ExplainedBehaviour = "EXPLAINED_BEHAVIOUR";
    public const string UnexplainedBehaviour = "UNEXPLAINED_BEHAVIOUR";
}

/// <summary>Cơ chế an toàn đập (R07.5 AC-03).</summary>
public static class Mechanisms
{
    public const string Sliding = "SLIDING";
    public const string BaseContactLoss = "BASE_CONTACT_LOSS";
    public const string AbnormalSeepage = "ABNORMAL_SEEPAGE";
    public const string DrainageDegradation = "DRAINAGE_DEGRADATION";
    public const string InternalErosion = "INTERNAL_EROSION";
    public const string ThermalCracking = "THERMAL_CRACKING";
    public const string AbutmentInstability = "ABUTMENT_INSTABILITY";
    public const string AbnormalDisplacement = "ABNORMAL_DISPLACEMENT";
    public const string InstrumentFault = "INSTRUMENT_FAULT";
    public static readonly string[] All = [Sliding, BaseContactLoss, AbnormalSeepage, DrainageDegradation, InternalErosion, ThermalCracking, AbutmentInstability, AbnormalDisplacement, InstrumentFault];
}

/// <summary>Vòng đời sự kiện (R07.6 §Trạng thái; R07.5 §4). Tách khỏi cấp cảnh báo; xác nhận không hạ cấp.</summary>
public static class EventStatus
{
    public const string New = "NEW", Acknowledged = "ACKNOWLEDGED", Investigating = "INVESTIGATING", ActionPending = "ACTION_PENDING", Resolved = "RESOLVED",
        Closed = "CLOSED", Reopened = "REOPENED", DuplicateLinked = "DUPLICATE_LINKED", CannotVerify = "CANNOT_VERIFY";
    public static readonly string[] All = [New, Acknowledged, Investigating, ActionPending, Resolved, Closed, Reopened, DuplicateLinked, CannotVerify];

    private static readonly Dictionary<string, string[]> Next = new()
    {
        [New] = [Acknowledged, Investigating, DuplicateLinked, CannotVerify],
        [Reopened] = [Acknowledged, Investigating, DuplicateLinked, CannotVerify],
        [Acknowledged] = [Investigating, ActionPending, Resolved, CannotVerify, DuplicateLinked],
        [Investigating] = [ActionPending, Resolved, CannotVerify],
        [ActionPending] = [Investigating, Resolved],
        [Resolved] = [Closed, Reopened],
        [Closed] = [Reopened],
        [DuplicateLinked] = [Reopened],
        [CannotVerify] = [Investigating, Closed, Reopened],
    };

    /// <summary>Chuyển trạng thái hợp lệ? (mọi chuyển đổi đều được lưu vết ở tầng lưu trữ).</summary>
    public static bool CanMove(string from, string to) => Next.TryGetValue(from, out var n) && n.Contains(to);
    public static bool IsOpen(string s) => s is not (Closed or DuplicateLinked);

    /// <summary>Chưa ai tiếp nhận (mới hoặc vừa mở lại).</summary>
    public static bool AwaitingAck(string s) => s is New or Reopened;
}

/// <summary>
/// HẠN TIẾP NHẬN VÀ LEO THANG (Báo cáo kiểm tra độc lập 16/12/2026, A3 – S1; hồ sơ giao diện 4.1).
/// Trước 16/12: mỗi lượt quét 15 s gặp hồ sơ quá hạn thì cộng EscalationLevel và ĐẨY hạn thêm 60 phút → hạn không bao giờ quá,
/// ô "Quá hạn chưa tiếp nhận" = 0 và EscalationLevel tăng tới hàng trăm (PZ-B3: 380).
/// Nay: hạn CỐ ĐỊNH = giờ mở + hạn tiếp nhận của cấp; EscalationLevel là BẬC NGƯỜI NHẬN (0 = bậc 1, 1 = bậc 2, 2 = bậc 3):
/// bậc 2 khi quá hạn, bậc 3 khi quá hạn + 1 giờ; không vượt bậc 3.
/// </summary>
public static class AckEscalation
{
    /// <summary>EscalationLevel lớn nhất (bậc 3).</summary>
    public const int MaxLevel = 2;

    /// <summary>Khoảng cách giữa hai bậc sau khi quá hạn.</summary>
    public static readonly TimeSpan Step = TimeSpan.FromHours(1);

    /// <summary>Bậc người nhận đúng tại <paramref name="now"/> theo hạn cố định <paramref name="due"/>.</summary>
    public static int LevelAt(DateTimeOffset due, DateTimeOffset now) =>
        now < due ? 0 : Math.Min(MaxLevel, 1 + (int)Math.Floor((now - due) / Step));

    /// <summary>Hồ sơ quá hạn tiếp nhận: chưa tiếp nhận và đã qua hạn.</summary>
    public static bool IsOverdue(string status, DateTimeOffset? due, DateTimeOffset now) =>
        EventStatus.AwaitingAck(status) && due is { } d && d < now;

    /// <summary>Thời điểm chuyển sang bậc <paramref name="level"/> (1 hoặc 2).</summary>
    public static DateTimeOffset LevelStartsAt(DateTimeOffset due, int level) => due + (level - 1) * Step;
}
