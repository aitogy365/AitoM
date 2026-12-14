using System.Globalization;
using AitoMonitoring.Domain.GeoConvert;
using Xunit;

namespace AitoMonitoring.UnitTests.GeoConvert;

internal static class H { public static double Hyp(double a, double b) => Math.Sqrt(a * a + b * b); }

/// <summary>
/// Kiểm chứng ĐỘC LẬP (CRS-006, ACC-003): máy chuyển tọa độ AitoGeoConvert so với PROJ 9.9.0 (PostGIS ST_Transform) – 80 điểm phủ Việt Nam,
/// 8 hệ đích (UTM WGS84, VN-2000 địa lý, VN-2000 UTM 48/49, TM-3 105°/107°45', TM-3 kinh tuyến tùy chỉnh 105°30'). Không dùng kiểm tra thuận–ngược thay thế.
/// </summary>
public class GeodesyTests
{
    private const string VnTowgs = "+towgs84=-191.90441429,-39.30318279,-111.45032835,0.00928836,-0.01975479,0.00427372,0.252906278";
    public static readonly Dictionary<string, string> Defs = new()
    {
        ["4326"] = "+proj=longlat +datum=WGS84 +no_defs",
        ["32648"] = "+proj=utm +zone=48 +datum=WGS84 +units=m +no_defs",
        ["3405"] = $"+proj=utm +zone=48 +ellps=WGS84 {VnTowgs} +units=m +no_defs",
        ["3406"] = $"+proj=utm +zone=49 +ellps=WGS84 {VnTowgs} +units=m +no_defs",
        ["4756"] = $"+proj=longlat +ellps=WGS84 {VnTowgs} +no_defs",
        ["5897"] = $"+proj=tmerc +lat_0=0 +lon_0=105 +k=0.9999 +x_0=500000 +y_0=0 +ellps=WGS84 {VnTowgs} +units=m +no_defs",
        ["5899"] = $"+proj=tmerc +lat_0=0 +lon_0=107.75 +k=0.9999 +x_0=500000 +y_0=0 +ellps=WGS84 {VnTowgs} +units=m +no_defs",
        ["6957"] = $"+proj=tmerc +lat_0=0 +lon_0=105 +k=0.9999 +x_0=0 +y_0=500000 +ellps=WGS84 {VnTowgs} +units=m +no_defs",
        ["VN105.5"] = $"+proj=tmerc +lat_0=0 +lon_0=105.5 +k=0.9999 +x_0=500000 +y_0=0 +ellps=WGS84 {VnTowgs} +units=m +no_defs",
    };
    public static CrsDefinition Crs(string code) => Proj4.Parse(code, code == "4326" ? "WGS 84" : "VN-2000 " + code, Defs[code], "test", CrsVerified.Epsg).Crs!;

    /// <summary>Mô phỏng cách PROJ chọn phép chuyển datum cho mã EPSG: phép có phạm vi nhỏ nhất chứa điểm.</summary>
    public static CrsDefinition AsProj(string code, double lon, double lat)
    {
        var c = Crs(code);
        if (!char.IsDigit(code[0]) || c.Datum != "VN-2000") return c;
        // PROJ chỉ xét phép có phạm vi giao với phạm vi của CRS: EPSG:3406 (UTM 49N, phía đông 108°) không giao vùng ĐBSCL → luôn phép toàn quốc.
        var op = DatumOperations.ForDatum("VN-2000").Where(o => o.Contains(lon, lat) && (code != "3406" || o.East >= 108)).OrderBy(o => (o.North - o.South) * (o.East - o.West)).First();
        return DatumOperations.WithOperation(c, op.Id);
    }

    public static IEnumerable<object[]> Refs()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "GeoConvert", "proj-ref.txt");
        foreach (var l in File.ReadAllLines(path).Where(l => !l.StartsWith('#') && l.Contains('|')))
        {
            var p = l.Split('|');
            yield return [p[0], int.Parse(p[1]), D(p[2]), D(p[3]), D(p[4]), D(p[5])];
        }
    }
    private static double D(string s) => double.Parse(s, CultureInfo.InvariantCulture);

    [Theory]
    [MemberData(nameof(Refs))]
    public void Wgs84_to_target_matches_PROJ(string code, int id, double lon, double lat, double x, double y)
    {
        // PROJ dùng mã EPSG → tự chọn phép datum theo phạm vi (EPSG:5194 trong vùng ĐBSCL); chuỗi PROJ (VN105.5) → +towgs84 (toàn quốc).
        var (op, _, err) = CrsOperation.Create(Crs("4326"), AsProj(code, lon, lat));
        Assert.True(op is not null, err);
        var (rx, ry) = op!.Apply(lon, lat);
        if (Crs(code).Geographic)
        {
            // độ → mét (1e-9° ≈ 0,1 mm)
            Assert.True(Math.Abs(rx - x) < 2e-9 && Math.Abs(ry - y) < 2e-9, $"{code}#{id}: ({rx:R}, {ry:R}) ≠ PROJ ({x}, {y})");
        }
        else Assert.True(Math.Abs(rx - x) < 1e-3 && Math.Abs(ry - y) < 1e-3, $"{code}#{id}: lệch ({rx - x:E2}, {ry - y:E2}) m so với PROJ");
    }

    [Theory]
    [MemberData(nameof(Refs))]
    public void Target_back_to_wgs84_matches_PROJ_point(string code, int id, double lon, double lat, double x, double y)
    {
        // Chiều ngược kiểm theo tọa độ PROJ (đầu vào là kết quả của PROJ, không phải của chính máy tính – vẫn độc lập)
        var (op, _, _) = CrsOperation.Create(AsProj(code, lon, lat), Crs("4326"));
        var (rlon, rlat) = op!.Apply(x, y);
        Assert.True(Math.Abs(rlon - lon) < 2e-8 && Math.Abs(rlat - lat) < 2e-8, $"{code}#{id}: ({rlon:R}, {rlat:R})");
    }

    [Fact]
    public void Vn2000_between_two_meridians_same_datum_needs_no_helmert_and_matches_PROJ_chain()
    {
        // 5897 (L0 = 105°) → VN105.5: ghép hai điểm tham chiếu PROJ của cùng một điểm WGS84 → phải trùng < 1 mm
        var rows = Refs().Select(r => (Code: (string)r[0], Id: (int)r[1], X: (double)r[4], Y: (double)r[5])).ToList();
        var (op, _, _) = CrsOperation.Create(Crs("5897"), Crs("VN105.5"));
        Assert.Contains("Cùng datum", op!.Description);
        // #4 (TP.HCM) bỏ qua: PROJ dùng EPSG:5194 cho mã 5897 nhưng +towgs84 toàn quốc cho chuỗi VN105.5 – hai tham chiếu không cùng datum.
        foreach (var a in rows.Where(r => r.Code == "5897" && r.Id != 4))
        {
            var b = rows.Single(r => r.Code == "VN105.5" && r.Id == a.Id);
            var (x, y) = op.Apply(a.X, a.Y);
            Assert.True(H.Hyp(x - b.X, y - b.Y) < 1e-3, $"#{a.Id}: lệch {H.Hyp(x - b.X, y - b.Y):E2} m");
        }
    }

    [Fact]
    public void Datum_operations_have_provenance_and_dbscl_differs_from_national_by_decimetres()
    {
        Assert.Contains("EPSG v13.102", DatumOperations.Source);
        var nat = DatumOperations.Find("EPSG:6960")!; var dbscl = DatumOperations.Find("EPSG:5194")!;
        Assert.True(nat.Default); Assert.False(dbscl.Default);
        Assert.True(nat.Params.SameAs(Crs("4756").ToWgs84!), "EPSG:6960 phải trùng +towgs84 của PROJ");
        var a = CrsOperation.Create(Crs("4326"), DatumOperations.WithOperation(Crs("5897"), "EPSG:6960")).Op!.Apply(106.7, 10.78);
        var b = CrsOperation.Create(Crs("4326"), DatumOperations.WithOperation(Crs("5897"), "EPSG:5194")).Op!.Apply(106.7, 10.78);
        Assert.InRange(H.Hyp(a.X - b.X, a.Y - b.Y), 0.5, 1.2);
    }

    [Fact]
    public void Missing_datum_parameters_is_rejected_not_guessed()
    {
        var krass = Proj4.Parse("4677", "Lao 1993", "+proj=longlat +ellps=krass +no_defs", "test", CrsVerified.Epsg).Crs!;
        var (op, code, _) = CrsOperation.Create(krass, Crs("4326"));
        Assert.Null(op);
        Assert.Equal(GcErrors.CrsParameterUnverified, code);
    }

    [Fact]
    public void Unsupported_projection_reports_reason()
    {
        var (c, err) = Proj4.Parse("x", "LCC", "+proj=lcc +lat_1=10 +ellps=WGS84", "test", CrsVerified.Epsg);
        Assert.Null(c);
        Assert.Contains("lcc", err);
    }

    [Fact]
    public void ToProj4_roundtrips_parameters()
    {
        var c = Crs("VN105.5");
        var again = Proj4.Parse("y", "VN-2000 y", Proj4.ToProj4(c), "test", CrsVerified.UserDeclared).Crs!;
        Assert.Equal(c.CentralMeridian, again.CentralMeridian);
        Assert.Equal(c.ScaleFactor, again.ScaleFactor);
        Assert.True(c.ToWgs84!.SameAs(again.ToWgs84!));
    }
}

public class PlanarTests
{
    [Fact]
    public void Rigid_rotation_follows_ICD_formula_and_preserves_distances()
    {
        // p' = o + t + R(θ)(p − o); θ = 90° CCW quanh (10, 10), t = (5, −2): (20, 10) → (10+5, 20−2)
        var t = new Similarity2D(10, 10, 5, -2, 90, "CCW", 1);
        var (x, y) = t.Apply(20, 10);
        Assert.Equal(15, x, 9); Assert.Equal(18, y, 9);
        var a = t.Apply(1, 2); var b = t.Apply(4, 6);
        Assert.Equal(5, H.Hyp(a.X - b.X, a.Y - b.Y), 9);
    }

    [Fact]
    public void Clockwise_convention_flips_sign()
    {
        var cw = new Similarity2D(0, 0, 0, 0, 30, "CW", 1);
        var ccw = new Similarity2D(0, 0, 0, 0, -30, "CCW", 1);
        Assert.Equal(ccw.Apply(3, 4), cw.Apply(3, 4));
        Assert.Equal(-30, cw.ThetaDeg, 12);
    }

    [Fact]
    public void Matrix_equals_point_formula()
    {
        var t = new Similarity2D(536500, 2197550, 120.5, -33.25, 12.345678, "CCW", 1.0000234);
        var (a, b, c, d, e, f) = t.Matrix;
        foreach (var (x, y) in new[] { (536465.1, 2197495.6), (536588.3, 2197607.0), (0.0, 0.0) })
        {
            var p = t.Apply(x, y);
            Assert.Equal(p.X, a * x + b * y + c, 6); Assert.Equal(p.Y, d * x + e * y + f, 6);
        }
    }

    [Fact]
    public void Fit_recovers_parameters_and_reports_independent_check_points()
    {
        var truth = new Similarity2D(0, 0, 1000, -500, 33.3, "CCW", 1);
        var src = new[] { (0.0, 0.0), (100.0, 0.0), (100.0, 100.0), (0.0, 100.0), (50.0, 50.0) };
        var pairs = src.Select((p, i) => { var q = truth.Apply(p.Item1, p.Item2); return new ControlPair("P" + i, p.Item1, p.Item2, q.X, q.Y); }).ToList();
        var (r, err) = PlanarFit.Fit(pairs.Take(3).ToList(), pairs.Skip(3).ToList(), similarity: false);
        Assert.Null(err);
        Assert.Equal(33.3, r!.Transform.ThetaDeg, 9);
        Assert.Equal(1, r.Transform.Scale);
        Assert.True(r.MaxCheck < 1e-9);
        Assert.Equal(3, r.Redundancy);
        Assert.Equal(2, r.Residuals.Count(x => x.Check));
    }

    [Fact]
    public void Fit_needs_two_distinct_points()
    {
        Assert.NotNull(PlanarFit.Fit([new("A", 1, 1, 2, 2)], [], false).Error);
        Assert.NotNull(PlanarFit.Fit([new("A", 1, 1, 2, 2), new("B", 1, 1, 3, 3)], [], false).Error);
    }

    [Fact]
    public void Local_jacobian_of_projection_change_is_near_similarity()
    {
        var (op, _, _) = CrsOperation.Create(GeodesyTests.Crs("5897"), GeodesyTests.Crs("VN105.5"));
        var tr = new CrsPlaneTransform(op!);
        var j = LocalJacobian.At(tr, 536500, 2197550, 1);
        var (s, th) = LocalJacobian.Similarity(j);
        Assert.InRange(s, 0.999, 1.001);
        Assert.InRange(Math.Abs(th * 180 / Math.PI), 0.01, 1.0); // hội tụ kinh tuyến giữa hai kinh tuyến trục ~0,13°
        Assert.True(Math.Abs(j.A - j.D) < 1e-6 && Math.Abs(j.B + j.C) < 1e-6, "TM→TM là phép bảo giác – Jacobian phải là đồng dạng");
    }
}
