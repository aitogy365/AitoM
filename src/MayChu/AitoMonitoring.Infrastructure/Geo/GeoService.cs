using System.Data.Common;
using System.Globalization;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;

namespace AitoMonitoring.Infrastructure.Geo;

public sealed record CrsInfo(string Code, string Name, string? Datum, bool Geographic, bool Transformable, string? Reason, string Kind);

public sealed record TransformResult(double? Lon, double? Lat, string? HorizontalDatum, string Note, string? Revision, string? ErrorCode)
{
    public bool Ok => ErrorCode is null && Lon is not null;
}

/// <summary>
/// Chuyển tọa độ nguồn → WGS84 (EPSG:4326) bằng PostGIS/PROJ (DMD-R01 §12; QĐ-GIS-02; GISR05-ICD-004). Mã nguồn KHÔNG chứa tham số
/// chuyển datum nào: EPSG lấy từ cơ sở EPSG của PROJ; hệ địa phương lấy từ geo.local_crs đã được kỹ sư trắc địa duyệt.
/// Chặn: CRS ngoài danh mục, datum ≠ WGS84 mà không có tham số chuyển datum (tránh PROJ tự dùng phép "ballpark" sai hàng trăm mét),
/// hệ địa phương chưa duyệt, kết quả ngoài vùng hợp lệ (thường do đảo E/N – hồ sơ VN ghi X là Bắc).
/// </summary>
public sealed class GeoService(AitoDbContext db, IConfiguration config)
{
    /// <summary>Danh mục CRS Việt Nam + Lào (QĐ chủ dự án 23/11/2026). Chỉ là MÃ – tham số đọc từ PROJ.</summary>
    public static readonly int[] CatalogSrids =
    [
        4326, 32647, 32648, 32649,                         // WGS 84 và UTM 47N/48N/49N
        4756, 3405, 3406,                                  // VN-2000 địa lý, UTM 48N/49N
        5896, 5897, 5898, 5899, 6956, 6957, 6958, 6959,    // VN-2000 TM-3 (múi 481/482/491/Đà Nẵng)
        4677, 4678,                                        // Lao 1993, Lao 1997
    ];

    /// <summary>Vùng hợp lệ [minLon, minLat, maxLon, maxLat] – mặc định bao Việt Nam + Lào; cấu hình Gis:VungHopLe.</summary>
    public double[] ValidRegion => config.GetSection("Gis:VungHopLe").Get<double[]>() is { Length: 4 } r ? r : [97.0, 5.0, 118.5, 24.0];

    public async Task<IReadOnlyList<CrsInfo>> CatalogAsync(CancellationToken ct)
    {
        var list = new List<CrsInfo>();
        await using (var cmd = await CommandAsync(ct, """
            SELECT srid, split_part(split_part(srtext, '"', 2), '"', 1), substring(srtext from 'DATUM\["([^"]+)"'),
                   srtext LIKE 'GEOGCS%', proj4text
            FROM spatial_ref_sys WHERE auth_name = 'EPSG' AND srid = ANY(@ids) ORDER BY srid
            """, ("ids", CatalogSrids)))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
            {
                var datum = r.IsDBNull(2) ? null : r.GetString(2);
                var (ok, reason) = DatumShiftAvailable(datum, r.IsDBNull(4) ? "" : r.GetString(4));
                list.Add(new CrsInfo($"EPSG:{r.GetInt32(0)}", r.GetString(1), datum, r.GetBoolean(3), ok, reason, "EPSG"));
            }
        foreach (var l in await db.LocalCrs.AsNoTracking().OrderBy(x => x.Code).ToListAsync(ct))
            list.Add(new CrsInfo($"LOCAL:{l.Code}", l.Name, null, false, l.Status == ApprovalStatuses.Approved,
                l.Status == ApprovalStatuses.Approved ? null : "Hệ địa phương chưa được duyệt", "LOCAL"));
        return list;
    }

    /// <summary>Datum WGS84 không cần chuyển; datum khác phải có +towgs84 hoặc +nadgrids trong định nghĩa PROJ.</summary>
    public static (bool Ok, string? Reason) DatumShiftAvailable(string? datum, string proj4)
    {
        if (datum is not null && (datum.Equals("WGS_1984", StringComparison.OrdinalIgnoreCase) || datum.Contains("World Geodetic System 1984", StringComparison.OrdinalIgnoreCase)))
            return (true, null);
        if (proj4.Contains("+towgs84=", StringComparison.Ordinal) || proj4.Contains("+nadgrids=", StringComparison.Ordinal)) return (true, null);
        return (false, "Không có tham số chuyển datum về WGS84 trong định nghĩa PROJ – cần hồ sơ trắc địa (GIS-D11)");
    }

    public async Task<TransformResult> TransformAsync(string sourceCrs, double east, double north, CancellationToken ct)
    {
        if (!double.IsFinite(east) || !double.IsFinite(north)) return Fail("INVALID_COORDINATE", "Tọa độ không phải số hữu hạn");
        string? datum; string fromExpr; object fromArg; string what;
        if (sourceCrs.StartsWith("EPSG:", StringComparison.Ordinal) && int.TryParse(sourceCrs.AsSpan(5), NumberStyles.None, CultureInfo.InvariantCulture, out var srid))
        {
            if (!CatalogSrids.Contains(srid)) return Fail("CRS_NOT_IN_CATALOG", $"{sourceCrs} không thuộc danh mục CRS Việt Nam – Lào");
            bool geographic; string proj4;
            // Đọc xong và đóng reader trước khi chạy lệnh SQL khác trên cùng kết nối.
            await using (var cmd = await CommandAsync(ct, """
                SELECT substring(srtext from 'DATUM\["([^"]+)"'), srtext LIKE 'GEOGCS%', proj4text FROM spatial_ref_sys WHERE auth_name = 'EPSG' AND srid = @s
                """, ("s", srid)))
            await using (var r = await cmd.ExecuteReaderAsync(ct))
            {
                if (!await r.ReadAsync(ct)) return Fail("CRS_UNKNOWN", $"PROJ không có định nghĩa {sourceCrs}");
                datum = r.IsDBNull(0) ? null : r.GetString(0);
                geographic = r.GetBoolean(1);
                proj4 = r.IsDBNull(2) ? "" : r.GetString(2);
            }
            var (ok, reason) = DatumShiftAvailable(datum, proj4);
            if (!ok) return new(null, null, datum, reason!, null, "NO_DATUM_TRANSFORM");
            if (geographic && (Math.Abs(east) > 180 || Math.Abs(north) > 90)) return Fail("INVALID_COORDINATE", "Hệ địa lý: kinh độ (E) trong ±180, vĩ độ (N) trong ±90");
            if (srid == 4326) return await Finish(east, north, datum, "Nguồn đã là WGS84 (EPSG:4326) – không chuyển", ct);
            fromExpr = "ST_Transform(ST_SetSRID(ST_MakePoint(@e, @n), @src), 4326)"; fromArg = srid; what = $"PostGIS ST_Transform {sourceCrs} → EPSG:4326 (phép chuyển theo cơ sở EPSG của PROJ)";
        }
        else if (sourceCrs.StartsWith("LOCAL:", StringComparison.Ordinal))
        {
            var code = sourceCrs[6..];
            var l = await db.LocalCrs.AsNoTracking().SingleOrDefaultAsync(x => x.Code == code, ct);
            if (l is null) return Fail("CRS_UNKNOWN", $"Chưa khai báo hệ địa phương {code}");
            if (l.Status != ApprovalStatuses.Approved) return new(null, null, null, $"Hệ địa phương {code} chưa được kỹ sư trắc địa duyệt", null, "LOCAL_CRS_NOT_APPROVED");
            datum = l.Name;
            fromExpr = "ST_Transform(ST_MakePoint(@e, @n), @src::text, 4326)"; fromArg = l.ProjDefinition;
            what = $"PostGIS ST_Transform hệ địa phương {code} (duyệt {l.ApprovedAt:yyyy-MM-dd}, nguồn: {l.SourceDoc}) → EPSG:4326";
        }
        else return Fail("CRS_UNKNOWN", "CRS nguồn phải có dạng EPSG:<mã> hoặc LOCAL:<mã>");

        double lon, lat;
        try
        {
            await using var cmd = await CommandAsync(ct, $"SELECT ST_X(g), ST_Y(g) FROM (SELECT {fromExpr} AS g) t", ("e", east), ("n", north), ("src", fromArg));
            await using var r = await cmd.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            (lon, lat) = (r.GetDouble(0), r.GetDouble(1));
        }
        catch (Npgsql.PostgresException ex)
        {
            return Fail("TRANSFORM_FAILED", "PROJ không chuyển được: " + ex.MessageText);
        }
        return await Finish(lon, lat, datum, what, ct);
    }

    private async Task<TransformResult> Finish(double lon, double lat, string? datum, string what, CancellationToken ct)
    {
        if (!double.IsFinite(lon) || !double.IsFinite(lat) || Math.Abs(lon) > 180 || Math.Abs(lat) > 90)
            return Fail("TRANSFORM_FAILED", "Kết quả chuyển không hợp lệ");
        var reg = ValidRegion;
        if (lon < reg[0] || lon > reg[2] || lat < reg[1] || lat > reg[3])
            return new(null, null, datum, $"Kết quả ({lon:F6}, {lat:F6}) nằm ngoài vùng hợp lệ – kiểm tra CRS và thứ tự trục (hồ sơ VN ghi X là Bắc, Y là Đông)", null, "OUTSIDE_VALID_REGION");
        return new(Math.Round(lon, 9), Math.Round(lat, 9), datum, what, await RevisionAsync(ct), null);
    }

    /// <summary>Thử định nghĩa PROJ của hệ địa phương (chỉ kiểm cú pháp/khả năng chuyển, KHÔNG thay kiểm chứng điểm độc lập).</summary>
    public async Task<string?> ProbeProjAsync(string proj, double east, double north, CancellationToken ct)
    {
        if (!proj.Contains("+towgs84=", StringComparison.Ordinal) && !proj.Contains("+nadgrids=", StringComparison.Ordinal))
            return "Định nghĩa phải nêu rõ tham số chuyển datum (+towgs84= hoặc +nadgrids=)";
        try
        {
            await using var cmd = await CommandAsync(ct, "SELECT ST_X(g), ST_Y(g) FROM (SELECT ST_Transform(ST_MakePoint(@e, @n), @p::text, 4326) AS g) t", ("e", east), ("n", north), ("p", proj));
            await using var r = await cmd.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            return double.IsFinite(r.GetDouble(0)) && double.IsFinite(r.GetDouble(1)) ? null : "PROJ trả kết quả không hữu hạn";
        }
        catch (Npgsql.PostgresException ex) { return "PROJ từ chối định nghĩa: " + ex.MessageText; }
    }

    private string? _revision;
    public async Task<string> RevisionAsync(CancellationToken ct)
    {
        if (_revision is not null) return _revision;
        await using var cmd = await CommandAsync(ct, "SELECT postgis_lib_version(), split_part(postgis_proj_version(), ' ', 1)");
        await using var r = await cmd.ExecuteReaderAsync(ct);
        await r.ReadAsync(ct);
        return _revision = $"PostGIS {r.GetString(0)} / PROJ {r.GetString(1)}";
    }

    private async Task<DbCommand> CommandAsync(CancellationToken ct, string sql, params (string Name, object Value)[] ps)
    {
        var conn = db.Database.GetDbConnection();
        if (conn.State != System.Data.ConnectionState.Open) await db.Database.OpenConnectionAsync(ct);
        var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        foreach (var (n, v) in ps)
        {
            var p = cmd.CreateParameter(); p.ParameterName = n; p.Value = v; cmd.Parameters.Add(p);
        }
        return cmd;
    }

    private static TransformResult Fail(string code, string note) => new(null, null, null, note, null, code);
}
