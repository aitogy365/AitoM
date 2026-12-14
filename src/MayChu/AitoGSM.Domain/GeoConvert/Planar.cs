namespace AitoMonitoring.Domain.GeoConvert;

/// <summary>Trạng thái tác vụ, chế độ biến đổi, mã lỗi – đúng 04_Contracts_R02.json.</summary>
public static class GcStatus
{
    public const string Uploading = "UPLOADING", Uploaded = "UPLOADED", Inspecting = "INSPECTING", NeedsConfirmation = "NEEDS_CONFIRMATION", Ready = "READY",
        Queued = "QUEUED", Running = "RUNNING", Verifying = "VERIFYING", Completed = "COMPLETED", CompletedWithWarnings = "COMPLETED_WITH_WARNINGS",
        Failed = "FAILED", Cancelled = "CANCELLED";
    public static readonly string[] All = [Uploading, Uploaded, Inspecting, NeedsConfirmation, Ready, Queued, Running, Verifying, Completed, CompletedWithWarnings, Failed, Cancelled];
    public static bool Terminal(string s) => s is Completed or CompletedWithWarnings or Failed or Cancelled;
}

public static class GcModes
{
    public const string Rigid2D = "RIGID_2D", Similarity2D = "SIMILARITY_2D", CrsOperation = "CRS_OPERATION";
    public static readonly string[] All = [Rigid2D, Similarity2D, CrsOperation];
}

public static class GcErrors
{
    public const string CrsUndefined = "CRS_UNDEFINED", CrsParameterUnverified = "CRS_PARAMETER_UNVERIFIED", AxisAmbiguous = "AXIS_AMBIGUOUS",
        VerticalDatumUnknown = "VERTICAL_DATUM_UNKNOWN", CadUnsupportedEntity = "CAD_UNSUPPORTED_ENTITY", CadProxyUnresolved = "CAD_PROXY_UNRESOLVED",
        XrefMissing = "XREF_MISSING", GeometryToleranceExceeded = "GEOMETRY_TOLERANCE_EXCEEDED", OutOfMemory = "OUT_OF_MEMORY", DiskQuota = "DISK_QUOTA",
        FileCorrupt = "FILE_CORRUPT", SecurityRejected = "SECURITY_REJECTED", LicenseUnavailable = "LICENSE_UNAVAILABLE", JobCancelled = "JOB_CANCELLED";
    public static readonly string[] All = [CrsUndefined, CrsParameterUnverified, AxisAmbiguous, VerticalDatumUnknown, CadUnsupportedEntity, CadProxyUnresolved,
        XrefMissing, GeometryToleranceExceeded, OutOfMemory, DiskQuota, FileCorrupt, SecurityRejected, LicenseUnavailable, JobCancelled];
}

/// <summary>Chính sách đối tượng không hỗ trợ (ICD §5): mặc định BLOCK_JOB – không bao giờ bỏ âm thầm.</summary>
public static class GcPolicy
{
    public const string BlockJob = "BLOCK_JOB", SkipWithReport = "SKIP_WITH_REPORT", ApproximateWithReport = "APPROXIMATE_WITH_REPORT";
}

/// <summary>Phép biến đổi phẳng 2D dùng chung cho CAD / KML / bảng: điểm chính xác + Jacobian cục bộ (cho chữ, khối, cung).</summary>
public interface IPlaneTransform
{
    (double X, double Y) Apply(double x, double y);
    /// <summary>Tuyến tính (rigid/similarity): mọi đối tượng biến đổi đúng tuyệt đối bằng một ma trận.</summary>
    bool IsLinear { get; }
    string Describe { get; }
}

/// <summary>
/// RIGID_2D / SIMILARITY_2D theo ICD §5: p' = o + t + s·R(θ)(p − o), R = [[cos, −sin], [sin, cos]] trong hệ trục phẳng thuận (X Đông, Y Bắc như CAD).
/// θ dương = ngược chiều kim đồng hồ (quy ước CAD). Quy ước "CW" (theo chiều kim đồng hồ, như phương vị) được đổi dấu ngay khi tạo.
/// </summary>
public sealed class Similarity2D : IPlaneTransform
{
    public double OriginX { get; }
    public double OriginY { get; }
    public double Tx { get; }
    public double Ty { get; }
    /// <summary>Góc quay theo quy ước CAD (CCW dương), độ.</summary>
    public double ThetaDeg { get; }
    public double Scale { get; }
    private readonly double _c, _s;
    public bool IsLinear => true;

    public Similarity2D(double originX, double originY, double tx, double ty, double rotationDeg, string convention, double scale)
    {
        if (!double.IsFinite(scale) || scale <= 0) throw new ArgumentException("Tỷ lệ phải > 0");
        OriginX = originX; OriginY = originY; Tx = tx; Ty = ty; Scale = scale;
        ThetaDeg = convention == "CW" ? -rotationDeg : rotationDeg;
        var th = ThetaDeg * Math.PI / 180;
        _c = Math.Cos(th) * scale; _s = Math.Sin(th) * scale;
    }

    public (double X, double Y) Apply(double x, double y)
    {
        double dx = x - OriginX, dy = y - OriginY;
        return (OriginX + Tx + _c * dx - _s * dy, OriginY + Ty + _s * dx + _c * dy);
    }

    /// <summary>Ma trận 3×3 thuần nhất [a b c; d e f; 0 0 1] để áp cho toàn bộ đối tượng CAD.</summary>
    public (double A, double B, double C, double D, double E, double F) Matrix =>
        (_c, -_s, OriginX + Tx - _c * OriginX + _s * OriginY, _s, _c, OriginY + Ty - _s * OriginX - _c * OriginY);

    public string Describe => FormattableString.Invariant($"tâm quay ({OriginX:0.###}, {OriginY:0.###}); dời ({Tx:0.####}, {Ty:0.####}); quay {ThetaDeg:0.########}° (ngược chiều kim đồng hồ dương); tỷ lệ {Scale:0.##########}");
}

/// <summary>Bọc CrsOperation thành phép biến đổi phẳng (phi tuyến).</summary>
public sealed class CrsPlaneTransform(CrsOperation op) : IPlaneTransform
{
    public CrsOperation Op => op;
    public (double X, double Y) Apply(double x, double y) => op.Apply(x, y);
    public bool IsLinear => false;
    public string Describe => op.Description;
}

/// <summary>Biến đổi cục bộ: Jacobian số (sai phân trung tâm) → tỷ lệ cục bộ, góc quay cục bộ (hội tụ kinh tuyến + khác biệt phép chiếu).</summary>
public static class LocalJacobian
{
    public static (double A, double B, double C, double D) At(IPlaneTransform t, double x, double y, double h)
    {
        var px = t.Apply(x + h, y); var mx = t.Apply(x - h, y);
        var py = t.Apply(x, y + h); var my = t.Apply(x, y - h);
        return ((px.X - mx.X) / (2 * h), (py.X - my.X) / (2 * h), (px.Y - mx.Y) / (2 * h), (py.Y - my.Y) / (2 * h));
    }

    /// <summary>Phần đồng dạng gần nhất của Jacobian: tỷ lệ s và góc quay θ (rad, CCW).</summary>
    public static (double Scale, double Theta) Similarity((double A, double B, double C, double D) j)
    {
        double a = (j.A + j.D) / 2, b = (j.C - j.B) / 2;
        return (Math.Sqrt(a * a + b * b), Math.Atan2(b, a));
    }
}

public sealed record ControlPair(string Id, double X, double Y, double Xt, double Yt);
public sealed record PointResidual(string Id, double Dx, double Dy, double D, bool Check);

/// <summary>
/// Xác định tham số RIGID_2D / SIMILARITY_2D từ cặp điểm (bình phương nhỏ nhất – Procrustes) và kiểm tra ĐỘC LẬP bằng điểm kiểm tra
/// không tham gia xác định tham số (CRS-006). Tâm quay = trọng tâm điểm nguồn.
/// </summary>
public static class PlanarFit
{
    internal static double Hyp(double a, double b) => Math.Sqrt(a * a + b * b);
    public sealed record Result(Similarity2D Transform, IReadOnlyList<PointResidual> Residuals, double RmsControl, double? RmsCheck, double MaxControl, double? MaxCheck, int Redundancy);

    public static (Result? R, string? Error) Fit(IReadOnlyList<ControlPair> control, IReadOnlyList<ControlPair> check, bool similarity)
    {
        int need = 2;
        if (control.Count < need) return (null, $"Cần ít nhất {need} điểm khống chế để xác định tham số");
        double cx = control.Average(p => p.X), cy = control.Average(p => p.Y), tx = control.Average(p => p.Xt), ty = control.Average(p => p.Yt);
        double sxx = 0, sxy = 0, ss = 0;
        foreach (var p in control)
        {
            double ax = p.X - cx, ay = p.Y - cy, bx = p.Xt - tx, by = p.Yt - ty;
            sxx += ax * bx + ay * by; sxy += ax * by - ay * bx; ss += ax * ax + ay * ay;
        }
        if (ss < 1e-12) return (null, "Các điểm khống chế trùng nhau – không xác định được góc quay");
        var theta = Math.Atan2(sxy, sxx);
        var scale = similarity ? Math.Sqrt(sxx * sxx + sxy * sxy) / ss : 1.0;
        // p' = c_t + sR(p − c)  ⇒ origin = c, t = c_t − c
        var tr = new Similarity2D(cx, cy, tx - cx, ty - cy, theta * 180 / Math.PI, "CCW", scale);
        var res = new List<PointResidual>();
        foreach (var p in control) { var q = tr.Apply(p.X, p.Y); res.Add(new(p.Id, p.Xt - q.X, p.Yt - q.Y, Hyp(p.Xt - q.X, p.Yt - q.Y), false)); }
        foreach (var p in check) { var q = tr.Apply(p.X, p.Y); res.Add(new(p.Id, p.Xt - q.X, p.Yt - q.Y, Hyp(p.Xt - q.X, p.Yt - q.Y), true)); }
        var ctl = res.Where(r => !r.Check).ToList(); var chk = res.Where(r => r.Check).ToList();
        int unknowns = similarity ? 4 : 3, redundancy = 2 * control.Count - unknowns;
        double rmsC = redundancy > 0 ? Math.Sqrt(ctl.Sum(r => r.D * r.D) / redundancy) : 0;
        double? rmsK = chk.Count > 0 ? Math.Sqrt(chk.Average(r => r.D * r.D)) : null;
        return (new Result(tr, res, rmsC, rmsK, ctl.Max(r => r.D), chk.Count > 0 ? chk.Max(r => r.D) : null, redundancy), null);
    }
}
