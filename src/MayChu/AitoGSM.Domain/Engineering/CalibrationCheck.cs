namespace AitoMonitoring.Domain.Engineering;

/// <summary>Đơn vị số đọc in trên bảng của phiếu hiệu chuẩn.</summary>
public static class SheetReadingUnits
{
    /// <summary>Tần số (Hz).</summary>
    public const string Hz = "HZ";
    /// <summary>Digit = Hz²/1000 (Geokon "B units", ACE "10³Hz²", GINTEC "F", Geositer "R").</summary>
    public const string Digit = "DIGIT";
    /// <summary>Chu kỳ × 10⁷ (Soil Instruments "period units").</summary>
    public const string Period = "PERIOD";
    public static readonly string[] All = [Hz, Digit, Period];

    /// <summary>Đổi số đọc trên phiếu → tần số Hz.</summary>
    public static double ToHz(string unit, double reading) => unit switch
    {
        Digit => Math.Sqrt(reading * 1000.0),
        Period => 1e7 / reading,
        _ => reading,
    };
}

/// <summary>Một dòng của bảng hiệu chuẩn trên phiếu: giá trị chuẩn (áp lực/chuyển vị… nhà máy đặt) và số đọc tương ứng.</summary>
public sealed record SheetRow(double Expected, double Reading);

public sealed record SheetRowResult(double Expected, double Reading, double ReadingHz, double? Computed, double? DiffPctFs, string Verdict);

/// <summary>Kết quả kiểm tra khai báo theo bảng trên phiếu: PASS / WARN / FAIL; Diagnosis = gợi ý nguyên nhân khi lệch; PassPct/WarnPct = ngưỡng đã dùng.</summary>
public sealed record SheetCheckResult(string Verdict, double? MaxDiffPctFs, string? Diagnosis, IReadOnlyList<SheetRowResult> Rows, double? FactoryZeroDigit,
    string Basis = SheetBases.Calculated, double PassPct = 0, double WarnPct = 0);

/// <summary>Cột của phiếu dùng để so sánh.</summary>
public static class SheetBases
{
    /// <summary>Cột "Calculated" – giá trị hãng tính từ CHÍNH hệ số trên phiếu: chỉ còn sai số làm tròn → ngưỡng chặt, bắt được lỗi chép số.</summary>
    public const string Calculated = "CALCULATED";
    /// <summary>Cột "Applied" – giá trị chuẩn đặt khi hiệu chuẩn: có cả độ phi tuyến thật của cảm biến → ngưỡng rộng.</summary>
    public const string Applied = "APPLIED";
}

/// <summary>
/// Kiểm tra khai báo cảm biến dây rung bằng chính bảng số trên phiếu hiệu chuẩn (chủ dự án 29/11/2026: "điền theo mẫu của hãng, có bảng check đã đúng chưa
/// trước khi sang cảm biến khác"). Tính lại từng dòng bằng LÕI TÍNH THẬT (EngineeringMethods.Compute) – không có công thức thứ hai –, không bù nhiệt
/// (hiệu chuẩn tại nhà máy ở nhiệt độ không đổi), mốc 0 = số đọc tại giá trị 0 của bảng (hoặc số đọc zero nhà máy in trên phiếu).
/// </summary>
public static class CalibrationCheck
{
    /// <summary>Ngưỡng chấm (% toàn thang = giá trị lớn nhất của bảng). So cột Calculated: ≤ 0,05 % ĐẠT, ≤ 0,1 % cảnh báo. So cột Applied: ≤ 0,5 % / ≤ 1 %
    /// (độ tuyến tính của cảm biến dây rung thường ≤ 0,5 % FS). Lớn hơn = SAI.</summary>
    public const double PassPctCalculated = 0.05, WarnPctCalculated = 0.1, PassPctApplied = 0.5, WarnPctApplied = 1.0;
    public const string Pass = "PASS", Warn = "WARN", Fail = "FAIL";

    /// <summary>Hệ số chỉ dùng khi đổi ra mực nước – không tham gia tính áp lực trên phiếu.</summary>
    private static readonly string[] HeadOnly = [EngineeringMethods.HeadElevationCoef, EngineeringMethods.HeadPressureUnitCoef];

    public static SheetCheckResult Run(string method, IReadOnlyDictionary<string, double> coefficients, string readingUnit, IReadOnlyList<SheetRow> rows, double? factoryZeroReading,
        string outputUnit = "", string basis = SheetBases.Calculated)
    {
        var (passPct, warnPct) = basis == SheetBases.Applied ? (PassPctApplied, WarnPctApplied) : (PassPctCalculated, WarnPctCalculated);
        if (EngineeringMethods.Find(method) is not { } info) return Error($"Công thức '{method}' không có trong thư viện");
        if (info.InputKind != InputKinds.Frequency) return Error("Chỉ kiểm tra được cảm biến dây rung");
        if (!SheetReadingUnits.All.Contains(readingUnit)) return Error("Đơn vị số đọc: HZ, DIGIT hoặc PERIOD");
        var used = rows.Where(r => double.IsFinite(r.Expected) && double.IsFinite(r.Reading)).ToList();
        if (used.Count < 2) return Error("Nhập ít nhất 2 dòng của bảng hiệu chuẩn (giá trị chuẩn và số đọc)");
        if (used.Any(r => r.Reading <= 0)) return Error("Số đọc trên phiếu phải lớn hơn 0");
        var coef = coefficients.Where(kv => !HeadOnly.Contains(kv.Key) && double.IsFinite(kv.Value)).ToDictionary(kv => kv.Key, kv => kv.Value);
        var missing = info.RequiredCoefficients.Where(c => !coef.ContainsKey(c)).ToList();
        if (missing.Count > 0) return Error("Chưa nhập hệ số " + string.Join(", ", missing));

        // Mốc 0 của bảng: số đọc zero nhà máy in trên phiếu, hoặc số đọc tại dòng có giá trị chuẩn = 0 (gần 0 nhất).
        var exec = EngineeringMethods.Resolve(method);
        var zeroReading = factoryZeroReading ?? used.OrderBy(r => Math.Abs(r.Expected)).First().Reading;
        var zeroHz = SheetReadingUnits.ToHz(readingUnit, zeroReading);
        var zeroValue = exec == EngineeringMethods.VwPeriod ? 1e7 / zeroHz : EngineeringMethods.Digit(zeroHz); // VW_PERIOD: R0 nhập là số đọc chu kỳ P0
        var zero = new ZeroReading(zeroValue, null, Kind: "FACTORY");
        var output = info.Outputs.Contains(OutputKinds.Pressure) ? OutputKinds.Pressure : info.Outputs[0];
        var p = new FormulaParameters(output, TemperatureCorrection: false,
            ZeroPolicy: info.SupportsZeroPolicy ? (coef.ContainsKey("C") ? ZeroPolicies.CertificateAbsolute : ZeroPolicies.FieldZeroDelta) : null);
        var cal = new Calibration(coef, outputUnit);

        var fs = used.Max(r => Math.Abs(r.Expected));
        if (!(fs > 0)) return Error("Bảng cần ít nhất một giá trị chuẩn khác 0 (để tính % toàn thang)");
        double? Calc(double hz) => EngineeringMethods.Compute(method, cal, zero, p, new MethodInput(hz, null)).Value;
        // Cột Calculated của hãng tính với R0 của ĐƯỜNG HỒI QUY (vd. phiếu Geositer GS-P01: dòng 0 kPa in −0,694) – khi phiếu không in số đọc zero,
        // khử độ lệch không đổi (trung bình) rồi mới chấm: lỗi chép HỆ SỐ vẫn lộ ra vì làm sai lệch theo độ dốc, còn lệch mốc 0 thì không.
        var zeroMatters = info.RequiresZero && exec is not EngineeringMethods.AcePolyHz
            && !(exec == EngineeringMethods.VwPoly2 && p.ZeroPolicy == ZeroPolicies.CertificateAbsolute);
        var offset = 0.0;
        if (basis == SheetBases.Calculated && zeroMatters && factoryZeroReading is null)
        {
            var dv = used.Select(r => Calc(SheetReadingUnits.ToHz(readingUnit, r.Reading)) - r.Expected).ToList();
            if (dv.All(x => x is not null)) offset = dv.Average(x => x!.Value);
        }
        var res = new List<SheetRowResult>();
        foreach (var r in used)
        {
            var hz = SheetReadingUnits.ToHz(readingUnit, r.Reading);
            var v = Calc(hz) - offset;
            var d = v is { } x ? Math.Abs(x - r.Expected) / fs * 100.0 : (double?)null;
            res.Add(new(r.Expected, r.Reading, hz, v, d, d is not { } dd ? Fail : dd <= passPct ? Pass : dd <= warnPct ? Warn : Fail));
        }
        var max = res.All(x => x.DiffPctFs is not null) ? res.Max(x => x.DiffPctFs) : null;
        var verdict = res.Any(x => x.Verdict == Fail) ? Fail : res.Any(x => x.Verdict == Warn) ? Warn : Pass;
        return new(verdict, max, verdict == Pass ? null : Diagnose(res, readingUnit, verdict, passPct, basis), res, EngineeringMethods.Digit(zeroHz), basis, passPct, warnPct);
    }

    /// <summary>Số viết kiểu Việt Nam (dấu phẩy thập phân) – không phụ thuộc thiết lập vùng của máy chủ.</summary>
    private static string Vn(double x, string fmt) => x.ToString(fmt, System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',');

    private static SheetCheckResult Error(string why) => new(Fail, null, why, [], null);

    /// <summary>Chẩn đoán lỗi khai báo thường gặp từ quan hệ giữa giá trị tính và giá trị trên phiếu.</summary>
    private static string Diagnose(IReadOnlyList<SheetRowResult> rows, string readingUnit, string verdict, double passPct, string basis)
    {
        var ok = rows.Where(r => r.Computed is not null).ToList();
        if (ok.Count < 2) return "Không tính được – kiểm tra các ô hệ số bắt buộc.";
        // Hồi quy giá trị tính theo giá trị phiếu: computed ≈ k·expected + c
        double n = ok.Count, sx = ok.Sum(r => r.Expected), sy = ok.Sum(r => r.Computed!.Value), sxx = ok.Sum(r => r.Expected * r.Expected), sxy = ok.Sum(r => r.Expected * r.Computed!.Value);
        var den = n * sxx - sx * sx;
        var k = den == 0 ? double.NaN : (n * sxy - sx * sy) / den;
        var c = (sy - k * sx) / n;
        var fs = ok.Max(r => Math.Abs(r.Expected));
        bool Near(double a, double b, double tol = 0.03) => double.IsFinite(a) && Math.Abs(a / b - 1) <= tol;
        if (Near(k, -1)) return "Kết quả NGƯỢC DẤU so với phiếu: công thức đang chọn sai chiều (thuận/ngược) hoặc hệ số G/k nhập sai dấu – nhập đúng dấu như phiếu, chọn đúng công thức của model.";
        foreach (var (f, why) in new[] { (1000.0, "nhầm Hz với digit, hoặc nhầm kPa với MPa"), (0.001, "nhầm digit với Hz, hoặc nhầm MPa với kPa"),
                     (98.0665, "đơn vị phiếu là kg/cm² nhưng giá trị chuẩn nhập theo kPa (hoặc ngược lại)"), (1 / 98.0665, "đơn vị phiếu là kPa nhưng giá trị chuẩn nhập theo kg/cm² (hoặc ngược lại)"),
                     (100.0, "nhầm bar với kPa"), (0.01, "nhầm kPa với bar"), (6.894757, "nhầm psi với kPa"), (1 / 6.894757, "nhầm kPa với psi") })
            if (Near(k, f) || Near(k, -f)) return $"Kết quả lệch đúng {Vn(f, "0.###")} lần so với phiếu: {why}.";
        if (double.IsFinite(k) && Math.Abs(k - 1) is >= 0.0005 and <= 0.25)
            return $"Độ dốc lệch {Vn((k - 1) * 100, "+0.##;-0.##")} % so với phiếu: hệ số chép sai hoặc thiếu chữ số (vd. G, A, B, k) – đối chiếu lại từng ô.";
        if (Math.Abs(c) / fs * 100 > passPct)
            return $"Lệch một lượng không đổi ≈ {Vn(c, "0.###")}: kiểm tra số đọc zero / dòng giá trị 0 của bảng hoặc hệ số C.";
        if (readingUnit == SheetReadingUnits.Hz && !rows.All(r => r.Reading is > 100 and < 10000))
            return "Số đọc không giống tần số (Hz thường 400–6000): kiểm tra lại đơn vị số đọc của bảng.";
        return verdict == Warn
            ? "Lệch nhỏ: thường do chép thiếu chữ số của hệ số hoặc số đọc – đối chiếu lại từng ô."
            : "Hệ số chưa khớp phiếu: đối chiếu lại từng ô (đúng ký hiệu, đủ chữ số, đúng dấu) và công thức đã chọn.";
    }
}
