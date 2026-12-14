using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Api.BanDo;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;

namespace AitoMonitoring.IntegrationTests.BanDo;

/// <summary>
/// GIS-W1 – nền dữ liệu không gian + API bản đồ (GIS R01/R03/R05; TC-15/16, ICD07-T07). Dữ liệu và tọa độ HƯ CẤU.
/// Kiểm thử CRS ở đây là kiểm tra NHẤT QUÁN (khứ hồi, có áp dịch chuyển datum, chặn ballpark) – KHÔNG thay kiểm chứng độ chính xác
/// trên điểm khống chế độc lập của dự án (GIS-D11, QĐ-GIS-05: NOT_EXECUTED đến khi chủ dự án cung cấp).
/// </summary>
public sealed class GisApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private static readonly DateTimeOffset T1 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset T2 = new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset AsOfLate = new(2026, 9, 1, 0, 0, 0, TimeSpan.Zero);

    private async Task<HttpClient> User(Account a)
    {
        var c = fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        Assert.Equal(HttpStatusCode.NoContent, (await c.SendAsync(W(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(a.Email, SeedData.Password)))).StatusCode);
        return c;
    }
    private static HttpRequestMessage W(HttpMethod m, string url, object? body = null)
    {
        var r = new HttpRequestMessage(m, url) { Content = body is null ? null : JsonContent.Create(body) };
        r.Headers.Add(UserAuth.CsrfHeader, "1");
        return r;
    }
    private static async Task<JsonElement> Ok(HttpResponseMessage r)
    {
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
        return r.StatusCode == HttpStatusCode.NoContent ? default : await r.Content.ReadFromJsonAsync<JsonElement>();
    }
    private static string U() => Guid.NewGuid().ToString("N")[..6];

    private async Task<(Guid Id, string Code)> NewPoint(HttpClient a, Guid project)
    {
        var code = "GIS-" + U();
        var e = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{project}/points", new CreatePointRequest(code, "Điểm thử GIS", "PIEZOMETER", null))));
        return (e.GetProperty("pointId").GetGuid(), code);
    }

    private static CreateGeometryRequest Geo(Guid point, string crs, double e, double n, DateTimeOffset from, string kind = "DESIGN", double? elev = null,
        string? elevType = null, string? datum = null, DateTimeOffset? srcDate = null) =>
        new("POINT", point, kind, crs, e, n, elev, elevType, datum, 0.05, "GNSS_RTK", "HỒ SƠ HƯ CẤU GIS-01", srcDate, from, null);

    private static async Task<HttpResponseMessage> Approve(HttpClient a, Guid geometryId) => await a.SendAsync(W(HttpMethod.Post, $"/api/v1/geometries/{geometryId}/approve"));

    private static JsonElement? FeatureOf(JsonElement fc, Guid point) =>
        fc.GetProperty("features").EnumerateArray().Cast<JsonElement?>().FirstOrDefault(f => f!.Value.GetProperty("id").GetGuid() == point);

    [PostgresFact] // GISR01-ICD-005, GISR05-SRS-002/011: chỉ vị trí đã duyệt, hiệu lực tại asOf mới thành marker
    public async Task ViTriDaDuyet_LenBanDo_TheoPhienBanThoiGian()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var (pt, code) = await NewPoint(a, p);
        var g1 = (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/geometries", Geo(pt, "EPSG:4326", 105.80, 21.00, T1))))).GetProperty("geometryId").GetGuid();

        // Bản nháp: chưa có marker, nằm trong danh sách chưa định vị với lý do chờ duyệt
        Assert.Null(FeatureOf(await Ok(await a.GetAsync($"/api/v1/projects/{p}/map/features?asOf={AsOfLate:yyyy-MM-dd}")), pt));
        var un = await Ok(await a.GetAsync($"/api/v1/projects/{p}/map/unlocated"));
        var mine = un.GetProperty("items").EnumerateArray().Single(x => x.GetProperty("objectId").GetGuid() == pt);
        Assert.Equal("PENDING_APPROVAL", mine.GetProperty("reason").GetString());
        Assert.Equal(JsonValueKind.Null, mine.GetProperty("geometry").ValueKind);

        await Ok(await Approve(a, g1));
        var f = FeatureOf(await Ok(await a.GetAsync($"/api/v1/projects/{p}/map/features?asOf={AsOfLate:yyyy-MM-dd}")), pt)!.Value;
        var c = f.GetProperty("geometry").GetProperty("coordinates");
        Assert.Equal((105.80, 21.00), (c[0].GetDouble(), c[1].GetDouble())); // thứ tự kinh độ, vĩ độ (GISR05-SRS-009)
        var pr = f.GetProperty("properties");
        Assert.Equal(("DESIGN", "EPSG:4326", "EPSG:4326", code, 1), (pr.GetProperty("geometryStatus").GetString(), pr.GetProperty("crs").GetString(),
            pr.GetProperty("sourceCrs").GetString(), pr.GetProperty("code").GetString(), pr.GetProperty("geometryRevision").GetInt32()));
        // Không có dữ liệu/lõi → không tô xanh giả (GISR05-SRS-024)
        Assert.Equal(("NO_DATA", "NOT_EVALUATED", "UNKNOWN", JsonValueKind.Null), (pr.GetProperty("freshness").GetString(), pr.GetProperty("dataQuality").GetString(),
            pr.GetProperty("connectivity").GetString(), pr.GetProperty("alarmLevel").ValueKind));

        // bbox không chứa điểm → không trả; bbox sai → 422
        Assert.Null(FeatureOf(await Ok(await a.GetAsync($"/api/v1/projects/{p}/map/features?bbox=100,10,101,11&asOf={AsOfLate:yyyy-MM-dd}")), pt));
        Assert.NotNull(FeatureOf(await Ok(await a.GetAsync($"/api/v1/projects/{p}/map/features?bbox=105,20,106,22&asOf={AsOfLate:yyyy-MM-dd}")), pt));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.GetAsync($"/api/v1/projects/{p}/map/features?bbox=106,20,105,22")).StatusCode);

        // Phiên bản 2 (hoàn công) từ T2: bản 1 tự đóng tại T2; xem tại thời điểm trước T2 vẫn thấy vị trí cũ
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/geometries", Geo(pt, "EPSG:4326", 105.81, 21.01, T2, "AS_BUILT")))).StatusCode);
        var g2 = (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/geometries", Geo(pt, "EPSG:4326", 105.81, 21.01, T2, "AS_BUILT", srcDate: T2))))).GetProperty("geometryId").GetGuid();
        await Ok(await Approve(a, g2));
        var before = FeatureOf(await Ok(await a.GetAsync($"/api/v1/projects/{p}/map/features?asOf=2026-03-01")), pt)!.Value;
        var after = FeatureOf(await Ok(await a.GetAsync($"/api/v1/projects/{p}/map/features?asOf=2026-08-01")), pt)!.Value;
        Assert.Equal(105.80, before.GetProperty("geometry").GetProperty("coordinates")[0].GetDouble());
        Assert.Equal(("AS_BUILT", 2), (after.GetProperty("properties").GetProperty("geometryStatus").GetString(), after.GetProperty("properties").GetProperty("geometryRevision").GetInt32()));
        Assert.Null(FeatureOf(await Ok(await a.GetAsync($"/api/v1/projects/{p}/map/features?asOf=2025-12-01")), pt)); // trước mọi phiên bản

        // Chi tiết điểm: lịch sử đủ 2 phiên bản, bốn trục trạng thái riêng
        var d = await Ok(await a.GetAsync($"/api/v1/projects/{p}/map/points/{pt}?asOf=2026-08-01"));
        Assert.Equal(2, d.GetProperty("geometryHistory").GetArrayLength());
        foreach (var axis in new[] { "alarm", "quality", "connectivity", "freshness" }) Assert.True(d.GetProperty("status").TryGetProperty(axis, out _));
        Assert.Equal("NO_DATA", d.GetProperty("status").GetProperty("freshness").GetProperty("state").GetString());
    }

    [PostgresFact] // TC-15 / ICD07-T07 (nhất quán): VN-2000 UTM 48N (EPSG:3405) → WGS84 có áp dịch chuyển datum, khứ hồi ≤ 1 cm
    public async Task Vn2000_ChuyenWgs84_CoDichChuyenDatum_KhuHoi()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var (pt, _) = await NewPoint(a, p);
        const double e = 585000, n = 2324000; // HƯ CẤU, khu vực Hà Nội
        var g = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/geometries", Geo(pt, "EPSG:3405", e, n, T1))));
        var lon = g.GetProperty("lon").GetDouble();
        var lat = g.GetProperty("lat").GetDouble();
        Assert.Contains("ST_Transform EPSG:3405", g.GetProperty("transformNote").GetString());
        Assert.StartsWith("PostGIS ", g.GetProperty("transformRevision").GetString());
        Assert.False(string.IsNullOrEmpty(g.GetProperty("horizontalDatum").GetString()));

        await using var conn = new NpgsqlConnection(fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand("""
            SELECT ST_X(b), ST_Y(b), ST_DistanceSphere(ST_SetSRID(ST_MakePoint(@lon, @lat), 4326), naive)
            FROM (SELECT ST_Transform(ST_SetSRID(ST_MakePoint(@lon, @lat), 4326), 3405) b,
                         ST_Transform(ST_SetSRID(ST_MakePoint(@e, @n), 32648), 4326) naive) t
            """, conn);
        cmd.Parameters.AddWithValue("lon", lon); cmd.Parameters.AddWithValue("lat", lat); cmd.Parameters.AddWithValue("e", e); cmd.Parameters.AddWithValue("n", n);
        await using var r = await cmd.ExecuteReaderAsync();
        await r.ReadAsync();
        Assert.InRange(Math.Abs(r.GetDouble(0) - e), 0, 0.01);   // khứ hồi E
        Assert.InRange(Math.Abs(r.GetDouble(1) - n), 0, 0.01);   // khứ hồi N
        // So với coi nhầm tọa độ VN-2000 là WGS84 (cùng phép chiếu UTM 48N): phải lệch cỡ trăm mét → đã áp dịch chuyển datum, không phải "ballpark".
        Assert.InRange(r.GetDouble(2), 100, 400);
    }

    [PostgresFact] // TC-16 / GISR05-SRS-007: CRS thiếu tham số datum → vẫn lưu nguồn, KHÔNG lên bản đồ, có lý do
    public async Task CrsThieuThamSoDatum_CachLy_KhongLenBanDo()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var (pt, _) = await NewPoint(a, p);
        var g = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/geometries", Geo(pt, "EPSG:4677", 102.60, 17.97, T1)))); // Lao 1993
        Assert.Equal(JsonValueKind.Null, g.GetProperty("lon").ValueKind);
        Assert.StartsWith("[NO_DATUM_TRANSFORM]", g.GetProperty("transformNote").GetString());
        await Ok(await Approve(a, g.GetProperty("geometryId").GetGuid()));
        Assert.Null(FeatureOf(await Ok(await a.GetAsync($"/api/v1/projects/{p}/map/features?asOf={AsOfLate:yyyy-MM-dd}")), pt));
        var item = (await Ok(await a.GetAsync($"/api/v1/projects/{p}/map/unlocated?asOf={AsOfLate:yyyy-MM-dd}"))).GetProperty("items").EnumerateArray()
            .Single(x => x.GetProperty("objectId").GetGuid() == pt);
        Assert.Equal("NOT_TRANSFORMABLE", item.GetProperty("reason").GetString());

        // Danh mục: Lao 1993 có trong danh mục nhưng đánh dấu không chuyển được; VN-2000 chuyển được
        var cat = (await Ok(await a.GetAsync($"/api/v1/projects/{p}/map/crs"))).EnumerateArray().ToList();
        Assert.False(cat.Single(x => x.GetProperty("code").GetString() == "EPSG:4677").GetProperty("transformable").GetBoolean());
        Assert.True(cat.Single(x => x.GetProperty("code").GetString() == "EPSG:4756").GetProperty("transformable").GetBoolean());
        Assert.Equal(17, cat.Count(x => x.GetProperty("kind").GetString() == "EPSG"));
    }

    [PostgresFact] // QA đầu vào: đảo trục E/N, CRS ngoài danh mục, cao độ thiếu mốc → từ chối, không đoán
    public async Task DauVaoSai_TuChoi()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var (pt, _) = await NewPoint(a, p);
        async Task<string> Err(CreateGeometryRequest r)
        {
            var res = await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/geometries", r));
            Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
            return await res.Content.ReadAsStringAsync();
        }
        Assert.Contains("OUTSIDE_VALID_REGION", await Err(Geo(pt, "EPSG:3405", 2324000, 585000, T1)));   // đảo E/N
        Assert.Contains("CRS_NOT_IN_CATALOG", await Err(Geo(pt, "EPSG:2154", 650000, 6860000, T1)));    // Pháp – ngoài danh mục
        Assert.Contains("CRS_UNKNOWN", await Err(Geo(pt, "VN2000", 1, 1, T1)));
        Assert.Contains("mốc cao độ", await Err(Geo(pt, "EPSG:4326", 105.8, 21, T1, elev: 12.5, elevType: "ENGINEERING")));
        Assert.Contains("loại", await Err(Geo(pt, "EPSG:4326", 105.8, 21, T1, elev: 12.5)));
        Assert.Contains("ngày", await Err(Geo(pt, "EPSG:4326", 105.8, 21, T1, kind: "AS_BUILT")));
        // Đối tượng của dự án khác → từ chối
        var (other, _) = await NewPoint(a, fx.Seed.OtherProject);
        Assert.Contains("không thuộc dự án", await Err(Geo(other, "EPSG:4326", 105.8, 21, T1)));
    }

    [PostgresFact] // QĐ-GIS-02: hệ địa phương chỉ dùng sau khi duyệt có kiểm chứng điểm độc lập
    public async Task HeDiaPhuong_ChiDungSauKhiDuyet()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var code = "HU-CAU-" + U();
        // Thiếu tham số datum → từ chối
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, "/api/v1/local-crs",
            new CreateLocalCrsRequest(code, "Hệ hư cấu", "+proj=tmerc +lat_0=0 +lon_0=105.5 +k=0.9999 +x_0=500000 +y_0=0 +ellps=WGS84 +units=m", "HƯ CẤU", 500000, 2300000)))).StatusCode);
        // Định nghĩa HƯ CẤU (ellipsoid WGS84, dịch chuyển 0) – KHÔNG phải VN-2000
        const string proj = "+proj=tmerc +lat_0=0 +lon_0=105.5 +k=0.9999 +x_0=500000 +y_0=0 +ellps=WGS84 +towgs84=0,0,0,0,0,0,0 +units=m +no_defs";
        await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/local-crs", new CreateLocalCrsRequest(code, "Hệ hư cấu kiểm thử", proj, "HƯ CẤU", 500000, 2300000))));

        var (pt, _) = await NewPoint(a, p);
        var g = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/geometries", Geo(pt, "LOCAL:" + code, 500000, 2300000, T1))));
        Assert.StartsWith("[LOCAL_CRS_NOT_APPROVED]", g.GetProperty("transformNote").GetString());

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/local-crs/{code}/approve", new ApproveLocalCrsRequest("ok")))).StatusCode);
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/local-crs/{code}/approve",
            new ApproveLocalCrsRequest("HƯ CẤU: kiểm trên 3 điểm khống chế độc lập KC-1..3, sai lệch ≤ 2 cm"))));
        var g2 = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/geometries", Geo(pt, "LOCAL:" + code, 500000, 2300000, T2))));
        Assert.InRange(g2.GetProperty("lon").GetDouble(), 105.5 - 1e-6, 105.5 + 1e-6); // trên kinh tuyến trục, E = x_0
        Assert.Equal(2, g2.GetProperty("revision").GetInt32());
    }

    [PostgresFact] // GISR05-SRS-003/004, GISR05-ICD-008: quyền máy chủ, 404 đồng nhất, không cache dùng chung
    public async Task PhanQuyen_DaDuAn_KhongCacheChung()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var (pt, code) = await NewPoint(a, p);
        await Ok(await Approve(a, (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/geometries", Geo(pt, "EPSG:4326", 105.9, 21.1, T1))))).GetProperty("geometryId").GetGuid()));

        var v = await User(fx.Seed.Viewer);
        var res = await v.GetAsync($"/api/v1/projects/{p}/map/features");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Contains("no-store", res.Headers.CacheControl!.ToString());
        Assert.Contains("private", res.Headers.CacheControl!.ToString());
        Assert.Equal(HttpStatusCode.OK, (await v.GetAsync($"/api/v1/projects/{p}/map/search?q={code}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await v.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/geometries", Geo(pt, "EPSG:4326", 105.9, 21.1, T2)))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await v.GetAsync($"/api/v1/projects/{p}/geometries")).StatusCode);

        var o = await User(fx.Seed.Outsider);
        foreach (var url in new[] { "map/features", "map/unlocated", "map/layers", "map/crs", $"map/search?q={code}", $"map/points/{pt}", $"map/points/{pt}/depth" })
            Assert.Equal(HttpStatusCode.NotFound, (await o.GetAsync($"/api/v1/projects/{p}/{url}")).StatusCode);
        // Dự án hợp lệ của người khác nhưng ID điểm thuộc dự án này → 404 (không lộ tồn tại)
        Assert.Equal(HttpStatusCode.NotFound, (await a.GetAsync($"/api/v1/projects/{fx.Seed.OtherProject}/map/points/{pt}")).StatusCode);
        // Tìm kiếm trong dự án khác không thấy điểm của dự án này
        Assert.Equal(0, (await Ok(await a.GetAsync($"/api/v1/projects/{fx.Seed.OtherProject}/map/search?q={code}"))).GetArrayLength());
    }

    [PostgresFact] // GIS-R03 SRS-017…027: nhập lô → xem trước → xác nhận tạo bản NHÁP; chống X/Y mơ hồ
    public async Task NhapLo_XemTruoc_XacNhan()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var (pt, code) = await NewPoint(a, p);
        string B64(string s) => Convert.ToBase64String(Encoding.UTF8.GetBytes(s));
        CreateImportRequest Req(string fmt, string content, string? crs) => new(fmt, "vi-tri.csv", B64(content), crs, "DESIGN", "DESIGN_DRAWING", "BẢN VẼ HƯ CẤU", null, T1);
        var url = $"/api/v1/projects/{p}/map/imports";

        var xy = await a.SendAsync(W(HttpMethod.Post, url, Req("CSV", "code,x,y\nA,1,2\n", "EPSG:3405")));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, xy.StatusCode);
        Assert.Contains("X/Y", await xy.Content.ReadAsStringAsync());

        var csv = $"code;east;north;elevation;elevation_type;vertical_datum\n{code};585000;2324000;12.5;ENGINEERING;Hòn Dấu (hư cấu)\nKHONG-CO;585100;2324100;;;\n{code}x;58,5;1;;;\n";
        var b = await Ok(await a.SendAsync(W(HttpMethod.Post, url, Req("CSV", csv, "EPSG:3405"))));
        Assert.Equal(("PREVIEW", 3, 2), (b.GetProperty("status").GetString(), b.GetProperty("rowCount").GetInt32(), b.GetProperty("errorCount").GetInt32()));
        var rows = b.GetProperty("preview").GetProperty("rows").EnumerateArray().ToList();
        Assert.Equal("OK", rows[0].GetProperty("status").GetString());
        Assert.InRange(rows[0].GetProperty("lon").GetDouble(), 105, 107);
        Assert.Contains("Không tìm thấy mã", rows[1].GetProperty("errors")[0].GetString());
        Assert.Contains("dấu chấm", string.Join(" ", rows[2].GetProperty("errors").EnumerateArray().Select(x => x.GetString())));

        var batchId = b.GetProperty("batchId").GetGuid();
        var c = await Ok(await a.SendAsync(W(HttpMethod.Post, $"{url}/{batchId}/confirm")));
        Assert.Equal(1, c.GetProperty("created").GetInt32());
        Assert.Equal(HttpStatusCode.Conflict, (await a.SendAsync(W(HttpMethod.Post, $"{url}/{batchId}/confirm"))).StatusCode);
        var hist = await Ok(await a.GetAsync($"/api/v1/projects/{p}/geometries?objectId={pt}"));
        var gv = Assert.Single(hist.EnumerateArray());
        Assert.Equal(("DRAFT", batchId, "ENGINEERING"), (gv.GetProperty("status").GetString(), gv.GetProperty("importBatchId").GetGuid(), gv.GetProperty("elevationType").GetString()));

        // GeoJSON: tọa độ thứ 3 là độ cao ellipsoid (RFC 7946) – không thành cao độ kỹ thuật; CRS khác WGS84 → từ chối
        var gj = $$$"""{"type":"FeatureCollection","features":[{"type":"Feature","geometry":{"type":"Point","coordinates":[105.8,21.0,30.2]},"properties":{"code":"{{{code}}}"}}]}""";
        var gb = await Ok(await a.SendAsync(W(HttpMethod.Post, url, Req("GEOJSON", gj, null))));
        var r0 = gb.GetProperty("preview").GetProperty("rows")[0];
        Assert.Equal(("OK", "ELLIPSOIDAL"), (r0.GetProperty("status").GetString(), r0.GetProperty("elevationType").GetString()));
        var bad = """{"type":"FeatureCollection","crs":{"type":"name","properties":{"name":"urn:ogc:def:crs:EPSG::3405"}},"features":[]}""";
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, url, Req("GEOJSON", bad, null)))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await a.SendAsync(W(HttpMethod.Post, $"{url}/{gb.GetProperty("batchId").GetGuid()}/discard"))).StatusCode);
    }

    [PostgresFact] // GISR05-SRS-012, R02-07: nhiều cảm biến cùng XY, xếp theo MD; sơ đồ cao độ chỉ khi đủ cao độ + mốc
    public async Task DepthView_NhieuCamBienCungDiem()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var (pt, _) = await NewPoint(a, p);
        var s = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            var sid = (await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/sensors", new CreateSensorRequest("BGK", "4500SV/SVR", $"D{i}-" + U()))))).GetProperty("id").GetGuid();
            await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/sensors/{sid}/installations", new InstallRequest(pt, null, T1, "Lắp"))));
            s.Add(sid);
        }
        var foreign = (await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/sensors", new CreateSensorRequest("BGK", "4500SV/SVR", "F-" + U()))))).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/depths",
            new CreateDepthRequest(pt, foreign, null, 10, null, null, false, "HƯ CẤU", T1, null)))).StatusCode); // chưa lắp tại điểm
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/depths",
            new CreateDepthRequest(pt, s[0], null, 10, 50.0, null, false, "HƯ CẤU", T1, null)))).StatusCode); // cao độ thiếu mốc

        var d1 = (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/depths", new CreateDepthRequest(pt, s[0], null, 25.0, 35.0, "Hòn Dấu (hư cấu)", false, "HƯ CẤU", T1, null))))).GetProperty("depthId").GetGuid();
        var d2 = (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/depths", new CreateDepthRequest(pt, s[1], null, 10.0, null, null, true, "HƯ CẤU", T1, null))))).GetProperty("depthId").GetGuid();
        foreach (var id in new[] { d1, d2 }) await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/depths/{id}/approve")));

        var v = await User(fx.Seed.Viewer);
        var dv = await Ok(await v.GetAsync($"/api/v1/projects/{p}/map/points/{pt}/depth?asOf={AsOfLate:yyyy-MM-dd}"));
        var items = dv.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(new[] { 10.0, 25.0 }, items.Select(x => x.GetProperty("measuredDepthM").GetDouble()));
        Assert.True(items[0].GetProperty("inclined").GetBoolean());
        Assert.False(dv.GetProperty("elevationVerified").GetBoolean()); // một đầu đo thiếu cao độ → chỉ hiển thị theo MD
        Assert.Equal(s[2], Assert.Single(dv.GetProperty("sensorsWithoutDepth").EnumerateArray()).GetGuid());
    }
}
