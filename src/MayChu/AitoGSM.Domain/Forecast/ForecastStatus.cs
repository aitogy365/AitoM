using AitoMonitoring.Domain.Tools;

namespace AitoMonitoring.Domain.Forecast;

/// <summary>
/// Bộ trạng thái HỢP NHẤT cho mọi bài toán phân tích – dự báo (QĐ Q-13, 28/11/2026; G0-TONG/02 §4).
/// Mã của từng gói (CHUA_DU_DU_LIEU, KHONG_PHU_HOP_ASAOKA, MISSING_DRIVER…) chỉ là LÝ DO chi tiết trong <see cref="ForecastWarning"/>.
/// "Đạt kiểm định" (MODEL_VALID) KHÁC "được kỹ sư phê duyệt" (ApprovalStatus trên sổ mô hình).
/// </summary>
public static class ForecastStatus
{
    public const string DataInvalid = "DATA_INVALID";
    public const string InsufficientData = "INSUFFICIENT_DATA";
    public const string ModelNotApplicable = "MODEL_NOT_APPLICABLE";
    public const string ModelUnvalidated = "MODEL_UNVALIDATED";
    public const string ModelValid = "MODEL_VALID";
    public const string OutOfDomain = "OUT_OF_DOMAIN";
    public const string Running = "RUNNING";
    public const string ExperimentalForecast = "EXPERIMENTAL_FORECAST";
    public const string ValidatedForecast = "VALIDATED_FORECAST";
    public const string Failed = "FAILED";
    public const string ReviewRequired = "REVIEW_REQUIRED";

    public static readonly IReadOnlyList<string> All =
        [DataInvalid, InsufficientData, ModelNotApplicable, ModelUnvalidated, ModelValid, OutOfDomain, Running, ExperimentalForecast, ValidatedForecast, Failed, ReviewRequired];

    public static string Label(string code) => code switch
    {
        DataInvalid => Lx.T("Dữ liệu lỗi", "Invalid data"),
        InsufficientData => Lx.T("Chưa đủ dữ liệu", "Insufficient data"),
        ModelNotApplicable => Lx.T("Mô hình không phù hợp", "Model not applicable"),
        ModelUnvalidated => Lx.T("Mô hình chưa kiểm định", "Model not validated"),
        ModelValid => Lx.T("Mô hình đạt kiểm định", "Model validated"),
        OutOfDomain => Lx.T("Ngoài miền đã kiểm định", "Outside the validated domain"),
        Running => Lx.T("Đang tính", "Running"),
        ExperimentalForecast => Lx.T("Dự báo thử nghiệm", "Experimental forecast"),
        ValidatedForecast => Lx.T("Dự báo vận hành (mô hình đã duyệt)", "Operational forecast (approved model)"),
        Failed => Lx.T("Lỗi tính", "Failed"),
        ReviewRequired => Lx.T("Cần rà soát", "Review required"),
        _ => code,
    };
}

/// <summary>Mã lý do / cảnh báo ổn định cho API (ICD các gói) + thông điệp theo ngôn ngữ.</summary>
public static class ForecastCodes
{
    public const string InvalidReference = "INVALID_REFERENCE";
    public const string ReferenceChanged = "REFERENCE_CHANGED";
    public const string IrregularInterval = "IRREGULAR_INTERVAL";
    public const string LoadStageChanged = "LOAD_STAGE_CHANGED";
    public const string InsufficientPairs = "INSUFFICIENT_PAIRS";
    public const string UnstableBeta = "UNSTABLE_BETA";
    public const string RankDeficient = "RANK_DEFICIENT";
    public const string DuplicateTime = "DUPLICATE_TIME";
    public const string RemainingNegative = "REMAINING_NEGATIVE";
    public const string ResidualOutlier = "RESIDUAL_OUTLIER";
    public const string ResidualAutocorrelation = "RESIDUAL_AUTOCORRELATION";
    public const string ForecastOutOfScope = "FORECAST_OUT_OF_SCOPE";
    public const string IntervalNotCalibrated = "INTERVAL_NOT_CALIBRATED";
    public const string ModelNotValidated = "MODEL_NOT_VALIDATED";
    public const string NonFinite = "NON_FINITE_VALUE";
    public const string StepInvalid = "STEP_INVALID";
}

public sealed record ForecastWarning(string Code, string Message);
