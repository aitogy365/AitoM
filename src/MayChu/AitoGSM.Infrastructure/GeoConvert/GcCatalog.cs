using System.Data.Common;
using System.Globalization;
using AitoGSM.Domain.GeoConvert;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Infrastructure.GeoConvert;

public sealed record GcCrsInfo(string Id, string Name, string Datum, string Projection, double? CentralMeridian, double? ScaleFactor, double? FalseEasting,
    double? FalseNorthing, string AxisOrder, string LinearUnit, string ParameterSource, string VerifiedStatus, bool Supported, string? Reason, string? Proj4);

public sealed record ProjCheck(int Points, double MaxM, double RmsM, string Engine, string? Error);

/// <summary>
/// Danh mục CRS của AitoGeoConvert (GET /crs, POST /crs/validate). Tham số đọc từ cơ sở EPSG của PROJ trong PostGIS (spatial_ref_sys) và hệ địa phương
/// ĐÃ DUYỆT (geo.local_crs) – mã nguồn không chứa tham số datum. Kiểm chứng độc lập (CRS-006) bằng PostGIS ST_Transform với cùng chuỗi PROJ.
/// </summary>
public sealed class GcCatalog(AitoDbContext db)
{
    /// <summary>Hệ hỗ trợ: WGS84, UTM 47–49N, VN-2000 địa lý/UTM/TM-3 (102°, 105°, 108°, 107°45'), Lao 1997. EPSG:6956–6959 (TM-3 khai theo trục
    /// Bắc–Đông, false easting 0 / false northing 500 000 trong PROJ) không đưa vào để tránh nhầm thứ tự trục (AXIS_AMBIGUOUS).</summary>
    public static readonly int[] Srids = [4326, 32647, 32648, 32649, 4756, 3405, 3406, 5896, 5897, 5898, 5899, 4678, 4677];

    public async Task<List<GcCrsInfo>> ListAsync(CancellationToken ct)
    {
        var list = new List<GcCrsInfo>();
        await using (var cmd = await Cmd(ct, "SELECT srid, split_part(split_part(srtext, '\"', 2), '\"', 1), proj4text FROM spatial_ref_sys WHERE auth_name = 'EPSG' AND srid = ANY(@ids) ORDER BY srid", ("ids", Srids)))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
            {
                var id = $"EPSG:{r.GetInt32(0)}"; var name = r.GetString(1); var p4 = r.IsDBNull(2) ? "" : r.GetString(2).Trim();
                list.Add(Info(id, name, p4, "PROJ " + id, CrsVerified.Epsg));
            }
        foreach (var l in await db.LocalCrs.AsNoTracking().OrderBy(x => x.Code).ToListAsync(ct))
        {
            var approved = l.Status == ApprovalStatuses.Approved;
            var i = Info($"LOCAL:{l.Code}", l.Name, l.ProjDefinition, $"Hệ địa phương – {l.SourceDoc}", approved ? CrsVerified.Approved : "NOT_APPROVED");
            list.Add(approved ? i : i with { Supported = false, Reason = "Hệ địa phương chưa được kỹ sư trắc địa duyệt" });
        }
        return list;
    }

    private static GcCrsInfo Info(string id, string name, string p4, string source, string verified)
    {
        var (c, err) = Proj4.Parse(id, name, p4, source, verified);
        if (c is null) return new(id, name, "?", "?", null, null, null, null, "?", "?", source, verified, false, err, p4);
        var reason = !c.HasDatumShift ? "Không có tham số chuyển datum về WGS84 (+towgs84) – chỉ dùng được khi nguồn và đích cùng datum" : null;
        return new(id, name, c.Datum, c.Projection, c.CentralMeridian, c.ScaleFactor, c.FalseEasting, c.FalseNorthing, c.AxisOrder, c.LinearUnit, source, verified, true, reason, p4);
    }

    /// <summary>Tìm CRS theo mã hoặc khai báo tùy chỉnh. Lỗi trả mã ICD (CRS_UNDEFINED, CRS_PARAMETER_UNVERIFIED).</summary>
    public async Task<(CrsDefinition? Crs, string? Code, string? Message)> ResolveAsync(string? id, CustomCrsIn? custom, CancellationToken ct)
    {
        if (id == "CUSTOM")
        {
            if (custom is null) return (null, GcErrors.CrsUndefined, "Chưa khai tham số hệ tọa độ tùy chỉnh");
            if (custom.CentralMeridian is < 90 or > 125 || custom.ScaleFactor is < 0.99 or > 1.01) return (null, GcErrors.CrsParameterUnverified, "Kinh tuyến trục hoặc hệ số tỷ lệ ngoài phạm vi hợp lý");
            // TL-24: chọn tỉnh theo bảng kinh tuyến trục (TT 973/2001/TT-TCĐC) – chỉ cho VN-2000, L0/k0/FE/FN phải đúng bảng
            ProvinceMeridian? prov = null;
            if (!string.IsNullOrWhiteSpace(custom.Province))
            {
                if (Vn2000Meridians.ValidateCustom(custom.Province, custom.Base, custom.CentralMeridian, custom.ScaleFactor, custom.FalseEasting, custom.FalseNorthing, custom.LatitudeOrigin) is { } perr)
                    return (null, GcErrors.CrsParameterUnverified, perr);
                prov = Vn2000Meridians.Find(custom.Province);
            }
            var baseId = custom.Base == "WGS84" ? "EPSG:4326" : "EPSG:4756";
            var b = await ResolveAsync(baseId, null, ct);
            if (b.Crs is null) return b;
            var name = custom.Name ?? (prov is not null ? Vn2000Meridians.CrsName(prov)
                : FormattableString.Invariant($"{(custom.Base == "WGS84" ? "WGS 84" : "VN-2000")} / TM L0={custom.CentralMeridian}° k0={custom.ScaleFactor}"));
            var def = b.Crs with
            {
                Id = "CUSTOM", Name = name, Projection = "tmerc", CentralMeridian = custom.CentralMeridian, LatitudeOrigin = custom.LatitudeOrigin, ScaleFactor = custom.ScaleFactor,
                FalseEasting = custom.FalseEasting, FalseNorthing = custom.FalseNorthing, AxisOrder = "E,N", LinearUnit = "m",
                ParameterSource = prov is not null
                    ? $"Kinh tuyến trục {prov.Dms} – {prov.Province} theo {Vn2000Meridians.Source}; datum {b.Crs.Datum} theo {baseId} (PROJ)"
                    : $"Người dùng khai phép chiếu; datum {b.Crs.Datum} theo {baseId} (PROJ)", VerifiedStatus = CrsVerified.UserDeclared,
            };
            return (def with { Proj4 = Proj4.ToProj4(def) }, null, null);
        }
        if (string.IsNullOrWhiteSpace(id)) return (null, GcErrors.CrsUndefined, "Chưa chọn hệ tọa độ");
        var all = await ListAsync(ct);
        var info = all.FirstOrDefault(x => x.Id == id);
        if (info is null) return (null, GcErrors.CrsUndefined, $"{id} không có trong danh mục");
        if (!info.Supported) return (null, info.VerifiedStatus == "NOT_APPROVED" ? GcErrors.CrsParameterUnverified : GcErrors.CrsUndefined, info.Reason);
        var (c, err) = Proj4.Parse(info.Id, info.Name, info.Proj4!, info.ParameterSource, info.VerifiedStatus);
        return c is null ? (null, GcErrors.CrsUndefined, err) : (c, null, null);
    }

    /// <summary>
    /// Kiểm chứng ĐỘC LẬP bằng PROJ (PostGIS ST_Transform, chuỗi PROJ cùng tham số datum đã chọn) trên các điểm mẫu của dữ liệu thật.
    /// Không thay thế điểm kiểm tra thực địa (CRS-006) – là kiểm tra cài đặt thuật toán.
    /// </summary>
    public async Task<ProjCheck> CheckWithProjAsync(CrsDefinition s, CrsDefinition t, CrsOperation op, IReadOnlyList<(double X, double Y)> samples, CancellationToken ct)
    {
        if (samples.Count == 0) return new(0, 0, 0, "PROJ (PostGIS)", "Không có điểm mẫu");
        try
        {
            var from = Proj4.ToProj4(s); var to = Proj4.ToProj4(t);
            var xs = samples.Select(p => p.X).ToArray(); var ys = samples.Select(p => p.Y).ToArray();
            var res = new List<(double, double)>();
            await using (var cmd = await Cmd(ct, "SELECT ST_X(g), ST_Y(g) FROM (SELECT ST_Transform(ST_MakePoint(x, y), @f, @t) g, o FROM unnest(@xs, @ys) WITH ORDINALITY u(x, y, o)) q ORDER BY o",
                ("f", from), ("t", to), ("xs", xs), ("ys", ys)))
            await using (var r = await cmd.ExecuteReaderAsync(ct))
                while (await r.ReadAsync(ct)) res.Add((r.GetDouble(0), r.GetDouble(1)));
            string ver = "PROJ";
            await using (var cmd = await Cmd(ct, "SELECT postgis_proj_version()"))
                ver = "PROJ " + (await cmd.ExecuteScalarAsync(ct))?.ToString()?.Split(' ')[0] + " (PostGIS ST_Transform)";
            double max = 0, sum = 0;
            for (int i = 0; i < samples.Count; i++)
            {
                var (ex, ey) = op.Apply(samples[i].X, samples[i].Y);
                var (px, py) = res[i];
                double d = t.Geographic ? Deg2M(ex - px, ey - py, ey) : Math.Sqrt(Math.Pow(ex - px, 2) + Math.Pow(ey - py, 2));
                max = Math.Max(max, d); sum += d * d;
            }
            return new(samples.Count, max, Math.Sqrt(sum / samples.Count), ver, null);
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException) { return new(0, 0, 0, "PROJ (PostGIS)", "Không chạy được kiểm chứng PROJ: " + ex.Message); }
    }

    private static double Deg2M(double dLon, double dLat, double lat) => Math.Sqrt(Math.Pow(dLon * 111320 * Math.Cos(lat * Math.PI / 180), 2) + Math.Pow(dLat * 110574, 2));

    private async Task<DbCommand> Cmd(CancellationToken ct, string sql, params (string, object)[] ps)
    {
        var conn = db.Database.GetDbConnection();
        if (conn.State != System.Data.ConnectionState.Open) await db.Database.OpenConnectionAsync(ct);
        var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (n, v) in ps) { var p = cmd.CreateParameter(); p.ParameterName = n; p.Value = v; cmd.Parameters.Add(p); }
        return cmd;
    }
}
