using System.Globalization;

namespace AitoMonitoring.Domain.GeoConvert;

/// <summary>Ellipsoid (a, f). Tham số lấy từ định nghĩa PROJ (+ellps / +a +rf / +b) – mã nguồn không tự đặt datum.</summary>
public sealed record Ellipsoid(string Name, double A, double F)
{
    public double E2 => F * (2 - F);
    public double B => A * (1 - F);
    public static readonly Ellipsoid Wgs84 = new("WGS84", 6378137.0, 1 / 298.257223563);
    public static readonly Ellipsoid Grs80 = new("GRS80", 6378137.0, 1 / 298.257222101);
    public static readonly Ellipsoid Krassowsky = new("krass", 6378245.0, 1 / 298.3);
    /// <summary>Tên ellipsoid PROJ được hỗ trợ (các ellipsoid dùng ở Việt Nam – Lào – khu vực).</summary>
    public static Ellipsoid? ByProjName(string n) => n switch
    {
        "WGS84" => Wgs84, "GRS80" => Grs80, "krass" => Krassowsky,
        "intl" => new("intl", 6378388.0, 1 / 297.0), "evrst30" => new("evrst30", 6377276.345, 1 / 300.8017),
        _ => null,
    };
    public bool SameAs(Ellipsoid o) => Math.Abs(A - o.A) < 1e-6 && Math.Abs(F - o.F) < 1e-15;
}

/// <summary>Bảy tham số Helmert về WGS84 theo quy ước PROJ +towgs84 (position vector): dx,dy,dz (m), rx,ry,rz (giây), ds (ppm).</summary>
public sealed record Helmert7(double Dx, double Dy, double Dz, double Rx, double Ry, double Rz, double Ds)
{
    public bool IsZero => Dx == 0 && Dy == 0 && Dz == 0 && Rx == 0 && Ry == 0 && Rz == 0 && Ds == 0;
    private const double Sec = Math.PI / (180 * 3600);
    /// <summary>Datum nguồn → WGS84: X' = T + (1+s)·R·X (R góc nhỏ, quy ước position vector như PROJ).</summary>
    public (double X, double Y, double Z) Forward(double x, double y, double z)
    {
        double rx = Rx * Sec, ry = Ry * Sec, rz = Rz * Sec, m = 1 + Ds * 1e-6;
        return (Dx + m * (x - rz * y + ry * z), Dy + m * (rz * x + y - rx * z), Dz + m * (-ry * x + rx * y + z));
    }
    /// <summary>WGS84 → datum: nghịch đảo đúng ma trận 3×3 (không xấp xỉ đổi dấu tham số).</summary>
    public (double X, double Y, double Z) Inverse(double x, double y, double z)
    {
        double rx = Rx * Sec, ry = Ry * Sec, rz = Rz * Sec, m = 1 + Ds * 1e-6;
        double ux = (x - Dx) / m, uy = (y - Dy) / m, uz = (z - Dz) / m;
        // R = [[1,-rz,ry],[rz,1,-rx],[-ry,rx,1]] → giải R·v = u (Cramer)
        double a11 = 1, a12 = -rz, a13 = ry, a21 = rz, a22 = 1, a23 = -rx, a31 = -ry, a32 = rx, a33 = 1;
        double det = a11 * (a22 * a33 - a23 * a32) - a12 * (a21 * a33 - a23 * a31) + a13 * (a21 * a32 - a22 * a31);
        double vx = (ux * (a22 * a33 - a23 * a32) - a12 * (uy * a33 - a23 * uz) + a13 * (uy * a32 - a22 * uz)) / det;
        double vy = (a11 * (uy * a33 - a23 * uz) - ux * (a21 * a33 - a23 * a31) + a13 * (a21 * uz - uy * a31)) / det;
        double vz = (a11 * (a22 * uz - uy * a32) - a12 * (a21 * uz - uy * a31) + ux * (a21 * a32 - a22 * a31)) / det;
        return (vx, vy, vz);
    }
    public bool SameAs(Helmert7 o) => Math.Abs(Dx - o.Dx) < 1e-9 && Math.Abs(Dy - o.Dy) < 1e-9 && Math.Abs(Dz - o.Dz) < 1e-9
        && Math.Abs(Rx - o.Rx) < 1e-12 && Math.Abs(Ry - o.Ry) < 1e-12 && Math.Abs(Rz - o.Rz) < 1e-12 && Math.Abs(Ds - o.Ds) < 1e-12;
}

public static class Geocentric
{
    public static (double X, double Y, double Z) FromGeodetic(Ellipsoid e, double latRad, double lonRad, double h)
    {
        double s = Math.Sin(latRad), c = Math.Cos(latRad);
        double n = e.A / Math.Sqrt(1 - e.E2 * s * s);
        return ((n + h) * c * Math.Cos(lonRad), (n + h) * c * Math.Sin(lonRad), (n * (1 - e.E2) + h) * s);
    }

    /// <summary>Nghịch đảo lặp (hội tụ &lt; 1e-14 rad, ~6e-8 mm).</summary>
    public static (double Lat, double Lon, double H) ToGeodetic(Ellipsoid e, double x, double y, double z)
    {
        double lon = Math.Atan2(y, x), p = Math.Sqrt(x * x + y * y);
        double lat = Math.Atan2(z, p * (1 - e.E2)), h = 0;
        for (int i = 0; i < 12; i++)
        {
            double s = Math.Sin(lat);
            double n = e.A / Math.Sqrt(1 - e.E2 * s * s);
            h = p / Math.Cos(lat) - n;
            double nl = Math.Atan2(z, p * (1 - e.E2 * n / (n + h)));
            if (Math.Abs(nl - lat) < 1e-14) { lat = nl; break; }
            lat = nl;
        }
        return (lat, lon, h);
    }
}

/// <summary>
/// Phép chiếu Transverse Mercator (Gauss–Krüger / UTM / VN-2000 TM-3, TM-6) – chuỗi Krüger bậc n⁶ (Karney 2011), sai số &lt; 1 mm
/// trong ±3 900 km quanh kinh tuyến trục. Kiểm chứng độc lập với PROJ 9.9 (PostGIS) trong bộ kiểm thử.
/// </summary>
public sealed class TransverseMercator
{
    private readonly double _k0, _lon0, _x0, _y0, _a1, _e, _mOrigin;
    private readonly double[] _alpha = new double[7], _beta = new double[7];

    public TransverseMercator(Ellipsoid ell, double lat0Deg, double lon0Deg, double k0, double x0, double y0)
    {
        _k0 = k0; _lon0 = lon0Deg * Math.PI / 180; _x0 = x0; _y0 = y0;
        double n = ell.F / (2 - ell.F), n2 = n * n, n3 = n2 * n, n4 = n3 * n, n5 = n4 * n, n6 = n5 * n;
        _e = Math.Sqrt(ell.E2);
        _a1 = ell.A / (1 + n) * (1 + n2 / 4 + n4 / 64 + n6 / 256);
        _alpha[1] = n / 2 - 2 * n2 / 3 + 5 * n3 / 16 + 41 * n4 / 180 - 127 * n5 / 288 + 7891 * n6 / 37800;
        _alpha[2] = 13 * n2 / 48 - 3 * n3 / 5 + 557 * n4 / 1440 + 281 * n5 / 630 - 1983433 * n6 / 1935360;
        _alpha[3] = 61 * n3 / 240 - 103 * n4 / 140 + 15061 * n5 / 26880 + 167603 * n6 / 181440;
        _alpha[4] = 49561 * n4 / 161280 - 179 * n5 / 168 + 6601661 * n6 / 7257600;
        _alpha[5] = 34729 * n5 / 80640 - 3418889 * n6 / 1995840;
        _alpha[6] = 212378941 * n6 / 319334400;
        _beta[1] = n / 2 - 2 * n2 / 3 + 37 * n3 / 96 - n4 / 360 - 81 * n5 / 512 + 96199 * n6 / 604800;
        _beta[2] = n2 / 48 + n3 / 15 - 437 * n4 / 1440 + 46 * n5 / 105 - 1118711 * n6 / 3870720;
        _beta[3] = 17 * n3 / 480 - 37 * n4 / 840 - 209 * n5 / 4480 + 5569 * n6 / 90720;
        _beta[4] = 4397 * n4 / 161280 - 11 * n5 / 504 - 830251 * n6 / 7257600;
        _beta[5] = 4583 * n5 / 161280 - 108847 * n6 / 3991680;
        _beta[6] = 20648693 * n6 / 638668800;
        _mOrigin = 0;
        _mOrigin = lat0Deg == 0 ? 0 : RawNorthing(lat0Deg * Math.PI / 180, _lon0);
    }

    private double RawNorthing(double lat, double lon) => Fwd(lat, lon).N;

    private (double E, double N) Fwd(double lat, double lon)
    {
        double dl = lon - _lon0;
        double t = Math.Sinh(Atanh(Math.Sin(lat)) - _e * Atanh(_e * Math.Sin(lat)));
        double xi = Math.Atan2(t, Math.Cos(dl)), eta = Atanh(Math.Sin(dl) / Math.Sqrt(1 + t * t));
        double x = xi, y = eta;
        for (int j = 1; j <= 6; j++) { x += _alpha[j] * Math.Sin(2 * j * xi) * Math.Cosh(2 * j * eta); y += _alpha[j] * Math.Cos(2 * j * xi) * Math.Sinh(2 * j * eta); }
        return (_k0 * _a1 * y, _k0 * _a1 * x);
    }

    /// <summary>(vĩ độ, kinh độ) độ → (Easting, Northing) m.</summary>
    public (double E, double N) Forward(double latDeg, double lonDeg)
    {
        var (e, n) = Fwd(latDeg * Math.PI / 180, lonDeg * Math.PI / 180);
        return (e + _x0, n - _mOrigin + _y0);
    }

    /// <summary>(Easting, Northing) m → (vĩ độ, kinh độ) độ.</summary>
    public (double Lat, double Lon) Inverse(double east, double north)
    {
        double xi = (north - _y0 + _mOrigin) / (_k0 * _a1), eta = (east - _x0) / (_k0 * _a1);
        double x = xi, y = eta;
        for (int j = 1; j <= 6; j++) { x -= _beta[j] * Math.Sin(2 * j * xi) * Math.Cosh(2 * j * eta); y -= _beta[j] * Math.Cos(2 * j * xi) * Math.Sinh(2 * j * eta); }
        double chi = Math.Asin(Math.Sin(x) / Math.Cosh(y));
        double lon = _lon0 + Math.Atan2(Math.Sinh(y), Math.Cos(x));
        // vĩ độ bảo giác χ → vĩ độ trắc địa: lặp Newton trên tan φ (Karney 2011 eq. 19–21)
        double tau0 = Math.Tan(chi), tau = tau0;
        for (int i = 0; i < 10; i++)
        {
            double sig = Math.Sinh(_e * Atanh(_e * tau / Math.Sqrt(1 + tau * tau)));
            double taup = tau * Math.Sqrt(1 + sig * sig) - sig * Math.Sqrt(1 + tau * tau);
            double dtau = (tau0 - taup) / Math.Sqrt(1 + taup * taup) * (1 + (1 - _e * _e) * tau * tau) / ((1 - _e * _e) * Math.Sqrt(1 + tau * tau));
            tau += dtau;
            if (Math.Abs(dtau) < 1e-14) break;
        }
        return (Math.Atan(tau) * 180 / Math.PI, lon * 180 / Math.PI);
    }

    private static double Atanh(double x) => 0.5 * Math.Log((1 + x) / (1 - x));
}

internal static class Inv
{
    public static string S(double v) => v.ToString("R", CultureInfo.InvariantCulture);
}
