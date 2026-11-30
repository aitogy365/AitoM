using AitoMonitoring.Domain.Tools;
namespace AitoMonitoring.Domain.DamSafe;

/// <summary>
/// BẰNG CHỨNG THEO CƠ CHẾ (R07.5 AC-02/AC-03; R07.4 DS-04/DS-06; R08 §07) – dùng chung cho M04 và M05 (không làm hai lần).
/// Mỗi phát hiện (finding) đến từ một mô-đun phân tích, gắn cơ chế, ủng hộ hay phản bác, chất lượng dữ liệu và KHÓA ĐỘC LẬP (nguồn lỗi chung: cùng
/// datalogger / cùng nguồn điện / cùng cáp). Hai cảm biến cùng khóa độc lập chỉ tính MỘT bằng chứng (R07.5 TC-02). Dữ liệu không đạt chất lượng
/// không được tính là bằng chứng ủng hộ. Kết quả: SUPPORTED / INCONCLUSIVE / EVIDENCE_GAP / REFUTED + ≥ 2 diễn giải khả dĩ khi có dị thường đáng kể.
/// Không xuất xác suất phá hoại (AC-03).
/// </summary>
public static class Evidence
{
    public sealed record Finding(string Mechanism, string SourceModule, string Location, IReadOnlyList<string> SensorIds, bool Supports, string Quality,
        string IndependenceKey, string Description, DateTimeOffset ObservedAt, string? RunId = null);

    public sealed record Assessment(string Mechanism, string Location, string Status, int IndependentSupport, int Against, IReadOnlyList<Finding> Supporting,
        IReadOnlyList<Finding> Refuting, IReadOnlyList<string> Gaps, IReadOnlyList<string> Interpretations, bool Conflict, string PlainVi);

    /// <summary>Đầu vào bắt buộc của từng cơ chế (để nêu khoảng trống bằng chứng).</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Needs = new Dictionary<string, string[]>
    {
        [Mechanisms.Sliding] = ["HST", "UPLIFT", "STABILITY"],
        [Mechanisms.BaseContactLoss] = ["UPLIFT", "JOINT", "STABILITY"],
        [Mechanisms.AbnormalSeepage] = ["FLOW", "PIEZO"],
        [Mechanisms.DrainageDegradation] = ["DRAIN", "PIEZO"],
        [Mechanisms.InternalErosion] = ["FLOW", "FIELD"],
        [Mechanisms.ThermalCracking] = ["THERMAL", "JOINT", "STRAIN"],
        [Mechanisms.AbutmentInstability] = ["HST", "WEDGE"],
        [Mechanisms.AbnormalDisplacement] = ["HST"],
    };

    private static readonly Dictionary<string, (string Vi, string En)> MechVi = new()
    {
        [Mechanisms.Sliding] = ("trượt thân đập", "dam body sliding"), [Mechanisms.BaseContactLoss] = ("mất tiếp xúc đáy đập", "loss of base contact"),
        [Mechanisms.AbnormalSeepage] = ("thấm bất thường", "abnormal seepage"), [Mechanisms.DrainageDegradation] = ("suy giảm thoát nước", "drainage degradation"),
        [Mechanisms.InternalErosion] = ("xói ngầm", "internal erosion"), [Mechanisms.ThermalCracking] = ("nứt / biến dạng nhiệt", "thermal cracking / deformation"),
        [Mechanisms.AbutmentInstability] = ("mất ổn định vai đập", "abutment instability"), [Mechanisms.AbnormalDisplacement] = ("chuyển vị bất thường", "abnormal displacement"),
        [Mechanisms.InstrumentFault] = ("lỗi thiết bị", "instrument fault"),
    };
    /// <summary>Tên cơ chế theo ngôn ngữ hiện hành (Lx – Dam Safe chạy nền mặc định tiếng Việt).</summary>
    public static string NameVi(string mech) => MechVi.TryGetValue(mech, out var v) ? Lx.T(v.Vi, v.En) : mech;

    public static IReadOnlyList<Assessment> Assess(IEnumerable<Finding> findings)
    {
        var res = new List<Assessment>();
        foreach (var g in findings.Where(f => f.Mechanism != Mechanisms.InstrumentFault).GroupBy(f => (f.Mechanism, f.Location)))
        {
            var all = g.ToList();
            var good = all.Where(f => f.Quality == "ACCEPTED").ToList();
            var sup = good.Where(f => f.Supports).ToList(); var aga = good.Where(f => !f.Supports).ToList();
            var indep = sup.Select(f => f.IndependenceKey).Distinct().Count();
            var faultKeys = findings.Where(f => f.Mechanism == Mechanisms.InstrumentFault && f.Supports).Select(f => f.IndependenceKey).ToHashSet();
            // bằng chứng từ nguồn đang lỗi thiết bị không được tính
            var indepClean = sup.Where(f => !faultKeys.Contains(f.IndependenceKey)).Select(f => f.IndependenceKey).Distinct().Count();
            var gaps = new List<string>();
            var have = all.Select(f => f.SourceModule).ToHashSet();
            foreach (var need in Needs.GetValueOrDefault(g.Key.Mechanism, [])) if (!have.Contains(need)) gaps.Add(Lx.T($"Thiếu bằng chứng {need}", $"Missing {need} evidence"));
            var poorQ = all.Count(f => f.Quality != "ACCEPTED"); if (poorQ > 0) gaps.Add(Lx.T($"{poorQ} phát hiện có chất lượng dữ liệu chưa đạt – không tính", $"{poorQ} findings have unacceptable data quality – not counted"));
            var conflict = indepClean > 0 && aga.Count > 0;
            string status = indepClean >= 2 && aga.Count == 0 ? EvidenceStatus.Supported
                : indepClean >= 1 ? EvidenceStatus.Inconclusive
                : aga.Count > 0 && gaps.Count == 0 ? EvidenceStatus.Refuted : EvidenceStatus.EvidenceGap;
            var interp = new List<string>();
            if (indepClean > 0)
            {
                interp.Add(Lx.T($"Ứng xử thật của công trình liên quan {NameVi(g.Key.Mechanism)}", $"Real structural behaviour related to {NameVi(g.Key.Mechanism)}"));
                interp.Add(faultKeys.Count > 0 || indep > indepClean ? Lx.T("Lỗi / trôi thiết bị ở nguồn chung của các cảm biến", "Fault / drift at the common source of the sensors") : Lx.T("Lỗi / trôi thiết bị đo (cần kiểm tra hiện trường, đo đối chứng)", "Instrument fault / drift (field check and reference reading needed)"));
                interp.Add(Lx.T("Ảnh hưởng tải trọng / vận hành chưa được mô hình hóa (mực nước, nhiệt độ, sự kiện vận hành)", "Unmodelled load / operating effects (water level, temperature, operating events)"));
            }
            var plain = status switch
            {
                EvidenceStatus.Supported => Lx.T($"Có {indepClean} nguồn độc lập cùng cho thấy dấu hiệu {NameVi(g.Key.Mechanism)} tại {g.Key.Location} – cần kỹ sư xác minh.", $"{indepClean} independent sources indicate {NameVi(g.Key.Mechanism)} at {g.Key.Location} – engineering verification needed."),
                EvidenceStatus.Inconclusive => Lx.T($"Có dấu hiệu {NameVi(g.Key.Mechanism)} tại {g.Key.Location} nhưng chưa đủ bằng chứng độc lập", $"Signs of {NameVi(g.Key.Mechanism)} at {g.Key.Location} but not enough independent evidence") + (conflict ? Lx.T(" và có bằng chứng ngược chiều.", " and there is contrary evidence.") : "."),
                EvidenceStatus.Refuted => Lx.T($"Các số liệu hiện có không ủng hộ {NameVi(g.Key.Mechanism)} tại {g.Key.Location}.", $"The available data do not support {NameVi(g.Key.Mechanism)} at {g.Key.Location}."),
                _ => Lx.T($"Chưa đủ số liệu để đánh giá {NameVi(g.Key.Mechanism)} tại {g.Key.Location}.", $"Not enough data to assess {NameVi(g.Key.Mechanism)} at {g.Key.Location}."),
            };
            res.Add(new(g.Key.Mechanism, g.Key.Location, status, indepClean, aga.Count, sup, aga, gaps, interp, conflict, plain));
        }
        return res;
    }
}
