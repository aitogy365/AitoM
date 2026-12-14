using System.Globalization;

namespace AitoMonitoring.Domain.GeoConvert;

/// <summary>Trạng thái kiểm chứng tham số CRS (CRS-001, ICD CRSDefinition.verifiedStatus).</summary>
public static class CrsVerified
{
    /// <summary>Lấy nguyên từ cơ sở EPSG của PROJ (PostGIS spatial_ref_sys).</summary>
    public const string Epsg = "EPSG_PROJ";
    /// <summary>Hệ địa phương đã được kỹ sư trắc địa duyệt (geo.local_crs).</summary>
    public const string Approved = "APPROVED_LOCAL";
    /// <summary>Người dùng tự khai tham số phép chiếu trên datum có sẵn – CHƯA kiểm chứng, phải xác nhận trước khi chạy.</summary>
    public const string UserDeclared = "USER_DECLARED_UNVERIFIED";
}

/// <summary>
/// Định nghĩa CRS đầy đủ (CRS-001): datum/ellipsoid, phép chiếu, kinh tuyến trục, vĩ tuyến gốc, hệ số tỷ lệ, false easting/northing,
/// đơn vị, thứ tự trục, nguồn tham số và trạng thái kiểm chứng. Projection: "longlat" | "tmerc".
/// AxisOrder luôn "E,N" (Đông, Bắc) cho hệ phẳng và "Lon,Lat" cho hệ địa lý – hồ sơ VN ghi X là Bắc nên giao diện đặt tên cột rõ ràng.
/// </summary>
public sealed record CrsDefinition(
    string Id, string Name, string Datum, Ellipsoid Ellipsoid, Helmert7? ToWgs84, string Projection,
    double? CentralMeridian, double? LatitudeOrigin, double? ScaleFactor, double? FalseEasting, double? FalseNorthing,
    string AxisOrder, string LinearUnit, string AngularUnit, string ParameterSource, string VerifiedStatus, string? Proj4 = null,
    string? VerticalDatum = null, string? Authority = null)
{
    public bool Geographic => Projection == "longlat";
    /// <summary>Datum là WGS84 (không cần tham số chuyển).</summary>
    public bool IsWgs84Datum => ToWgs84 is null ? Ellipsoid.SameAs(Ellipsoid.Wgs84) && Datum.Contains("WGS", StringComparison.OrdinalIgnoreCase) : ToWgs84.IsZero && Ellipsoid.SameAs(Ellipsoid.Wgs84);
    /// <summary>Có đường chuyển về WGS84 không (datum WGS84 hoặc có +towgs84).</summary>
    public bool HasDatumShift => IsWgs84Datum || ToWgs84 is not null;
}

public static class Proj4
{
    /// <summary>
    /// Đọc chuỗi PROJ (+proj=longlat|tmerc|utm …) thành CrsDefinition. Chỉ nhận phép chiếu được hỗ trợ; phép khác trả null + lý do.
    /// Không bổ sung tham số nào ngoài chuỗi (thiếu +towgs84 với datum ≠ WGS84 → ToWgs84 = null → không chuyển datum được).
    /// </summary>
    public static (CrsDefinition? Crs, string? Error) Parse(string id, string name, string proj4, string source, string verified)
    {
        var kv = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var tok in proj4.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!tok.StartsWith('+')) continue;
            var i = tok.IndexOf('=');
            if (i < 0) kv[tok[1..]] = ""; else kv[tok[1..i]] = tok[(i + 1)..];
        }
        double D(string k, double def = 0) => kv.TryGetValue(k, out var v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : def;
        if (!kv.TryGetValue("proj", out var proj)) return (null, "Thiếu +proj");
        Ellipsoid? ell = null; string datum;
        if (kv.TryGetValue("datum", out var dn))
        {
            if (dn != "WGS84") return (null, $"Datum PROJ '{dn}' chưa hỗ trợ");
            ell = Ellipsoid.Wgs84; datum = "WGS 84";
        }
        else if (kv.TryGetValue("ellps", out var en)) { ell = Ellipsoid.ByProjName(en); datum = en == "WGS84" ? "WGS84 ellipsoid" : en; if (ell is null) return (null, $"Ellipsoid '{en}' chưa hỗ trợ"); }
        else if (kv.ContainsKey("a")) { var a = D("a"); var f = kv.ContainsKey("rf") ? 1 / D("rf") : kv.ContainsKey("b") ? (a - D("b")) / a : 0; ell = new Ellipsoid("custom", a, f); datum = "custom"; }
        else return (null, "Thiếu ellipsoid (+ellps/+datum/+a)");
        Helmert7? tw = null;
        if (kv.TryGetValue("towgs84", out var t))
        {
            var p = t.Split(',').Select(x => double.Parse(x, NumberStyles.Float, CultureInfo.InvariantCulture)).ToArray();
            if (p.Length == 3) tw = new(p[0], p[1], p[2], 0, 0, 0, 0);
            else if (p.Length == 7) tw = new(p[0], p[1], p[2], p[3], p[4], p[5], p[6]);
            else return (null, "+towgs84 phải có 3 hoặc 7 tham số");
        }
        if (kv.ContainsKey("nadgrids")) return (null, "Lưới chuyển datum (+nadgrids) chưa hỗ trợ");
        if (kv.TryGetValue("units", out var u) && u != "m") return (null, $"Đơn vị '{u}' chưa hỗ trợ – chỉ mét");
        // Nhận datum theo THAM SỐ (+towgs84 trùng một phép EPSG trong danh mục), không theo tên hệ (FR-004).
        if (tw is not null)
            datum = DatumOperations.All.FirstOrDefault(o => o.Params.SameAs(tw) && (ell.SameAs(Ellipsoid.Wgs84) || o.Datum != "VN-2000"))?.Datum ?? $"{datum} (+towgs84)";
        switch (proj)
        {
            case "longlat":
            case "latlong":
                return (new CrsDefinition(id, name, datum, ell, tw, "longlat", null, null, null, null, null, "Lon,Lat", "degree", "degree", source, verified, proj4), null);
            case "tmerc":
                return (new CrsDefinition(id, name, datum, ell, tw, "tmerc", D("lon_0"), D("lat_0"), D("k", D("k_0", 1)), D("x_0"), D("y_0"), "E,N", "m", "degree", source, verified, proj4), null);
            case "utm":
                if (kv.ContainsKey("south")) return (null, "UTM bán cầu Nam chưa hỗ trợ");
                var zone = (int)D("zone");
                if (zone < 1 || zone > 60) return (null, "Múi UTM không hợp lệ");
                return (new CrsDefinition(id, name, datum, ell, tw, "tmerc", zone * 6 - 183, 0, 0.9996, 500000, 0, "E,N", "m", "degree", source, verified, proj4), null);
            default:
                return (null, $"Phép chiếu '{proj}' chưa hỗ trợ");
        }
    }

    /// <summary>Chuỗi PROJ tương đương (để đối chứng độc lập bằng PROJ/PostGIS).</summary>
    public static string ToProj4(CrsDefinition c)
    {
        var inv = CultureInfo.InvariantCulture;
        var ell = c.Ellipsoid.Name is "WGS84" or "GRS80" or "krass" or "intl" or "evrst30" ? $"+ellps={c.Ellipsoid.Name}" : $"+a={c.Ellipsoid.A.ToString("R", inv)} +rf={(1 / c.Ellipsoid.F).ToString("R", inv)}";
        var tw = c.ToWgs84 is { } h ? string.Create(inv, $" +towgs84={h.Dx},{h.Dy},{h.Dz},{h.Rx},{h.Ry},{h.Rz},{h.Ds}") : "";
        return c.Geographic
            ? $"+proj=longlat {ell}{tw} +no_defs"
            : string.Create(inv, $"+proj=tmerc +lat_0={c.LatitudeOrigin ?? 0} +lon_0={c.CentralMeridian} +k={c.ScaleFactor} +x_0={c.FalseEasting} +y_0={c.FalseNorthing} {ell}{tw} +units=m +no_defs");
    }
}

/// <summary>
/// Chuỗi phép biến đổi giữa hai CRS (CRS-003 chế độ B): phẳng → địa lý (TM nghịch) → [ECEF → Helmert về WGS84 → Helmert nghịch về datum đích] → phẳng đích.
/// Cùng ellipsoid và cùng tham số datum → bỏ bước datum (chính xác tuyệt đối). Z: chỉ dùng h = 0 cho bước datum (như PROJ 2D); không đổi Z bản vẽ
/// trừ khi có phép biến đổi cao độ được xác nhận (CRS-007).
/// </summary>
public sealed class CrsOperation
{
    public CrsDefinition Source { get; }
    public CrsDefinition Target { get; }
    private readonly TransverseMercator? _srcTm, _dstTm;
    private readonly bool _datum;
    public string Description { get; }

    private CrsOperation(CrsDefinition s, CrsDefinition t)
    {
        Source = s; Target = t;
        if (!s.Geographic) _srcTm = new TransverseMercator(s.Ellipsoid, s.LatitudeOrigin ?? 0, s.CentralMeridian!.Value, s.ScaleFactor!.Value, s.FalseEasting!.Value, s.FalseNorthing!.Value);
        if (!t.Geographic) _dstTm = new TransverseMercator(t.Ellipsoid, t.LatitudeOrigin ?? 0, t.CentralMeridian!.Value, t.ScaleFactor!.Value, t.FalseEasting!.Value, t.FalseNorthing!.Value);
        var sameDatum = s.Ellipsoid.SameAs(t.Ellipsoid) && ((s.ToWgs84 is null && t.ToWgs84 is null) || (s.ToWgs84 is not null && t.ToWgs84 is not null && s.ToWgs84.SameAs(t.ToWgs84)));
        _datum = !sameDatum;
        var steps = new List<string>();
        steps.Add(s.Geographic ? $"{s.Name}: kinh độ/vĩ độ" : $"TM nghịch ({s.Name}: L0 = {s.CentralMeridian}°, k0 = {s.ScaleFactor})");
        if (_datum)
        {
            if (s.ToWgs84 is not null && !s.ToWgs84.IsZero) steps.Add($"Helmert 7 tham số {s.Datum} → WGS84 (+towgs84 của PROJ)");
            if (t.ToWgs84 is not null && !t.ToWgs84.IsZero) steps.Add($"Helmert 7 tham số WGS84 → {t.Datum} (nghịch đảo đúng)");
        }
        else steps.Add("Cùng datum – không chuyển datum");
        steps.Add(t.Geographic ? $"{t.Name}: kinh độ/vĩ độ" : $"TM thuận ({t.Name}: L0 = {t.CentralMeridian}°, k0 = {t.ScaleFactor})");
        Description = string.Join(" → ", steps);
    }

    /// <summary>Tạo phép biến đổi; lỗi (mã ICD) nếu thiếu đường chuyển datum.</summary>
    public static (CrsOperation? Op, string? Code, string? Message) Create(CrsDefinition s, CrsDefinition t)
    {
        var sameDatum = s.Ellipsoid.SameAs(t.Ellipsoid) && ((s.ToWgs84 is null && t.ToWgs84 is null) || (s.ToWgs84 is not null && t.ToWgs84 is not null && s.ToWgs84.SameAs(t.ToWgs84)));
        if (!sameDatum && (!s.HasDatumShift || !t.HasDatumShift))
            return (null, GcErrors.CrsParameterUnverified, $"Không có tham số chuyển datum giữa {s.Name} và {t.Name} (thiếu +towgs84) – cần hồ sơ trắc địa.");
        return (new CrsOperation(s, t), null, null);
    }

    /// <summary>Biến đổi một điểm. Hệ địa lý: x = kinh độ, y = vĩ độ (độ). Hệ phẳng: x = Easting, y = Northing (m).</summary>
    public (double X, double Y) Apply(double x, double y)
    {
        double lat, lon;
        if (_srcTm is null) { lon = x; lat = y; } else (lat, lon) = _srcTm.Inverse(x, y);
        if (_datum)
        {
            var (X, Y, Z) = Geocentric.FromGeodetic(Source.Ellipsoid, lat * Math.PI / 180, lon * Math.PI / 180, 0);
            if (Source.ToWgs84 is { } a) (X, Y, Z) = a.Forward(X, Y, Z);
            if (Target.ToWgs84 is { } b) (X, Y, Z) = b.Inverse(X, Y, Z);
            var g = Geocentric.ToGeodetic(Target.Ellipsoid, X, Y, Z);
            lat = g.Lat * 180 / Math.PI; lon = g.Lon * 180 / Math.PI;
        }
        if (_dstTm is null) return (lon, lat);
        var (e, n) = _dstTm.Forward(lat, lon);
        return (e, n);
    }
}

/// <summary>Phép chuyển datum về WGS84 có mã EPSG, phạm vi áp dụng và độ chính xác (ICD TransformSpec.operationId / areaOfUse / accuracyClaim).</summary>
public sealed record DatumOperation(string Id, string Name, string Datum, bool Default, Helmert7 Params, double AccuracyM,
    string ExtentName, double South, double North, double West, double East, string Note)
{
    public bool Contains(double lon, double lat) => lat >= South && lat <= North && lon >= West && lon <= East;
    public bool Intersects(double w, double s, double e, double n) => !(e < West || w > East || n < South || s > North);
}

public static class DatumOperations
{
    public static string Source { get; }
    public static IReadOnlyList<DatumOperation> All { get; }

    static DatumOperations()
    {
        using var st = typeof(DatumOperations).Assembly.GetManifestResourceStream("GeoConvert.datum-operations.json")
            ?? throw new InvalidOperationException("Thiếu tài nguyên datum-operations.json");
        using var doc = System.Text.Json.JsonDocument.Parse(st);
        Source = doc.RootElement.GetProperty("source").GetString()!;
        var list = new List<DatumOperation>();
        foreach (var o in doc.RootElement.GetProperty("operations").EnumerateArray())
        {
            double N(string k) => o.GetProperty(k).GetDouble();
            var ex = o.GetProperty("extent");
            list.Add(new(o.GetProperty("id").GetString()!, o.GetProperty("name").GetString()!, o.GetProperty("datum").GetString()!, o.GetProperty("default").GetBoolean(),
                new Helmert7(N("dx"), N("dy"), N("dz"), N("rx"), N("ry"), N("rz"), N("ds")), N("accuracyM"),
                ex.GetProperty("name").GetString()!, ex.GetProperty("south").GetDouble(), ex.GetProperty("north").GetDouble(), ex.GetProperty("west").GetDouble(), ex.GetProperty("east").GetDouble(),
                o.GetProperty("note").GetString()!));
        }
        All = list;
    }

    public static IReadOnlyList<DatumOperation> ForDatum(string datum) => All.Where(o => o.Datum == datum).ToList();
    public static DatumOperation? Find(string id) => All.FirstOrDefault(o => o.Id == id);

    /// <summary>Áp phép chuyển datum đã chọn cho CRS (cùng datum). Datum không có trong danh mục → giữ +towgs84 của định nghĩa PROJ.</summary>
    public static CrsDefinition WithOperation(CrsDefinition c, string? operationId)
    {
        var ops = ForDatum(c.Datum);
        if (ops.Count == 0) return c;
        var op = (operationId is null ? null : ops.FirstOrDefault(o => o.Id == operationId)) ?? ops.First(o => o.Default);
        return c with { ToWgs84 = op.Params };
    }
}
