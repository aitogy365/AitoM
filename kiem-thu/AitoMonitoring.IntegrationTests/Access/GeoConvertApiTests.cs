using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ACadSharp;
using ACadSharp.Entities;
using ACadSharp.IO;
using ACadSharp.Types.Units;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Domain.Access;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.IntegrationTests.Infrastructure;
using CSMath;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AitoMonitoring.IntegrationTests.Access;

/// <summary>
/// AitoGeoConvert R02 – luồng API thật trên PostgreSQL/PostGIS (worker chạy trong tiến trình): tải nhiều phần + SHA-256, kiểm tra, tạo tác vụ có
/// idempotency, xác nhận, chạy, kết quả + liên kết tải có hạn, đối chứng PROJ; từ chối giả định dạng; 422 thiếu CRS; cách ly người dùng/dự án.
/// </summary>
public sealed class GeoConvertApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private static readonly JsonSerializerOptions J = new(JsonSerializerDefaults.Web);

    private async Task<HttpClient> LoginAs(Account a)
    {
        var c = fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true, AllowAutoRedirect = false });
        c.DefaultRequestHeaders.Add(UserAuth.CsrfHeader, "1");
        var r = await c.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(a.Email, SeedData.Password));
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
        return c;
    }

    private static byte[] SampleDwg()
    {
        var doc = new CadDocument(ACadVersion.AC1032);
        doc.Header.InsUnits = UnitsType.Meters;
        doc.Entities.Add(new Line(new XYZ(536500, 2197500, 0), new XYZ(536600, 2197500, 0)));
        doc.Entities.Add(new TextEntity { Value = "M1", InsertPoint = new XYZ(536510, 2197510, 0), Height = 2, Rotation = 0.2 });
        doc.Entities.Add(new Point(new XYZ(536550, 2197550, 3)));
        using var ms = new MemoryStream();
        DwgWriter.Write(ms, doc);
        return ms.ToArray();
    }

    private async Task<Guid> Upload(HttpClient c, Guid project, string name, byte[] data)
    {
        var sha = Convert.ToHexStringLower(SHA256.HashData(data));
        var init = await (await c.PostAsJsonAsync($"/api/v1/projects/{project}/geoconvert/uploads/initiate", new { fileName = name, size = data.Length, sha256 = sha, relativeDir = "Du an/Mat bang" })).Content.ReadFromJsonAsync<JsonElement>();
        var id = init.GetProperty("uploadId").GetGuid(); var chunk = init.GetProperty("chunkSize").GetInt32(); var parts = init.GetProperty("partCount").GetInt32();
        for (int i = 1; i <= parts; i++)
        {
            var seg = data.Skip((i - 1) * chunk).Take(chunk).ToArray();
            var req = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/projects/{project}/geoconvert/uploads/{id}/parts/{i}") { Content = new ByteArrayContent(seg) };
            req.Headers.Add("X-Part-Sha256", Convert.ToHexStringLower(SHA256.HashData(seg)));
            Assert.Equal(HttpStatusCode.NoContent, (await c.SendAsync(req)).StatusCode);
        }
        var done = await c.PostAsync($"/api/v1/projects/{project}/geoconvert/uploads/{id}/complete", null);
        Assert.True(done.IsSuccessStatusCode, await done.Content.ReadAsStringAsync());
        return id;
    }

    private static async Task<JsonElement> WaitFile(HttpClient c, Guid p, Guid f)
    {
        for (int i = 0; i < 150; i++)
        {
            var j = await (await c.GetAsync($"/api/v1/projects/{p}/geoconvert/files/{f}")).Content.ReadFromJsonAsync<JsonElement>();
            if (j.GetProperty("metadata").TryGetProperty("inspect", out var s) && s.GetString() is "DONE" or "FAILED") return j;
            await Task.Delay(200);
        }
        throw new TimeoutException("Kiểm tra tệp quá lâu");
    }

    private static async Task<JsonElement> WaitJob(HttpClient c, Guid p, Guid job, params string[] until)
    {
        for (int i = 0; i < 300; i++)
        {
            var j = await (await c.GetAsync($"/api/v1/projects/{p}/geoconvert/jobs/{job}")).Content.ReadFromJsonAsync<JsonElement>();
            if (until.Contains(j.GetProperty("status").GetString())) return j;
            await Task.Delay(200);
        }
        throw new TimeoutException("Tác vụ quá lâu");
    }

    [PostgresFact]
    public async Task Upload_inspect_convert_verify_download_end_to_end()
    {
        var c = await LoginAs(fx.Seed.Viewer);
        var p = fx.Seed.Project;
        var crs = await (await c.GetAsync("/api/v1/geoconvert/crs")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains(crs.GetProperty("crs").EnumerateArray(), x => x.GetProperty("id").GetString() == "EPSG:5897");
        Assert.Contains(crs.GetProperty("datumOperations").EnumerateArray(), x => x.GetProperty("id").GetString() == "EPSG:5194");

        var fid = await Upload(c, p, "mat bang.dwg", SampleDwg());
        var f = await WaitFile(c, p, fid);
        Assert.Equal("DONE", f.GetProperty("metadata").GetProperty("inspect").GetString());
        Assert.Equal(1, f.GetProperty("metadata").GetProperty("inventory").GetProperty("entityTypeCounts").GetProperty("TEXT").GetInt32());

        // thiếu CRS → 422 CRS_UNDEFINED
        var bad = await c.PostAsJsonAsync($"/api/v1/projects/{p}/geoconvert/jobs", new { fileIds = new[] { fid }, spec = new { mode = "CRS_OPERATION", outputs = new[] { "dwg" } }, idempotencyKey = "k-bad" });
        Assert.Equal((HttpStatusCode)422, bad.StatusCode);
        Assert.Contains("CRS_UNDEFINED", await bad.Content.ReadAsStringAsync());

        // VN-2000 TM-3 105° → kinh tuyến tùy chỉnh 105°30' (CUSTOM) → cần xác nhận tham số người dùng khai
        var spec = new Dictionary<string, object?> { ["mode"] = "CRS_OPERATION", ["sourceCrs"] = "EPSG:5897", ["targetCrs"] = "CUSTOM",
            ["customTarget"] = new { @base = "VN-2000", centralMeridian = 105.5, scaleFactor = 0.9999, falseEasting = 500000, falseNorthing = 0 }, ["outputs"] = new[] { "dwg", "kmz", "csv" } };
        var cr = await c.PostAsJsonAsync($"/api/v1/projects/{p}/geoconvert/jobs", new { fileIds = new[] { fid }, spec, idempotencyKey = "k-1", start = true });
        Assert.Equal(HttpStatusCode.Accepted, cr.StatusCode);
        var job = await cr.Content.ReadFromJsonAsync<JsonElement>();
        var jid = job.GetProperty("jobId").GetGuid();
        // idempotency: gửi lại cùng khóa → cùng tác vụ; khác đặc tả → 409
        var again = await (await c.PostAsJsonAsync($"/api/v1/projects/{p}/geoconvert/jobs", new { fileIds = new[] { fid }, spec, idempotencyKey = "k-1", start = true })).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(jid, again.GetProperty("jobId").GetGuid());
        var conflict = await c.PostAsJsonAsync($"/api/v1/projects/{p}/geoconvert/jobs", new { fileIds = new[] { fid }, spec = new { mode = "RIGID_2D", outputs = new[] { "dwg" } }, idempotencyKey = "k-1" });
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);

        var st = await WaitJob(c, p, jid, "NEEDS_CONFIRMATION", "QUEUED", "RUNNING", "COMPLETED", "COMPLETED_WITH_WARNINGS", "FAILED");
        Assert.Equal("NEEDS_CONFIRMATION", st.GetProperty("status").GetString());
        var codes = st.GetProperty("confirmations").GetProperty("checks").EnumerateArray().Select(x => x.GetProperty("code").GetString()).ToList();
        Assert.Contains("CRS_PARAMETER_UNVERIFIED", codes);
        spec["confirmed"] = codes.Distinct().ToArray();
        var pr = await c.PatchAsJsonAsync($"/api/v1/projects/{p}/geoconvert/jobs/{jid}", new { spec, start = true });
        Assert.True(pr.IsSuccessStatusCode, await pr.Content.ReadAsStringAsync());
        var fin = await WaitJob(c, p, jid, "COMPLETED", "COMPLETED_WITH_WARNINGS", "FAILED");
        Assert.True(fin.GetProperty("status").GetString()!.StartsWith("COMPLETED"), fin.ToString());
        var v = fin.GetProperty("verification")[0].GetProperty("verification");
        Assert.True(v.GetProperty("dwg").GetProperty("reopened").GetBoolean());
        Assert.True(v.GetProperty("projIndependent").GetProperty("maxM").GetDouble() < 0.001, v.GetProperty("projIndependent").ToString());

        var res = await (await c.GetAsync($"/api/v1/projects/{p}/geoconvert/jobs/{jid}/results")).Content.ReadFromJsonAsync<JsonElement>();
        var assets = res.GetProperty("assets").EnumerateArray().ToList();
        Assert.Contains(assets, a => a.GetProperty("name").GetString()!.StartsWith("Du an/Mat bang/", StringComparison.Ordinal) && a.GetProperty("format").GetString() == "dwg");
        var zip = assets.Single(a => a.GetProperty("format").GetString() == "zip");
        var dl = await c.GetAsync(zip.GetProperty("downloadUrl").GetString());
        Assert.Equal(HttpStatusCode.OK, dl.StatusCode);
        var bytes = await dl.Content.ReadAsByteArrayAsync();
        Assert.Equal(zip.GetProperty("sha256").GetString(), Convert.ToHexStringLower(SHA256.HashData(bytes)));
        // liên kết sai chữ ký → 403
        var forged = await c.GetAsync(zip.GetProperty("downloadUrl").GetString()!.Replace("sig=", "sig=0"));
        Assert.Equal(HttpStatusCode.Forbidden, forged.StatusCode);

        // người khác (cùng khách hàng nhưng không phải chủ tác vụ – Admin xem được, Outsider không thấy dự án)
        var other = await LoginAs(fx.Seed.Outsider);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/v1/projects/{p}/geoconvert/jobs/{jid}")).StatusCode);
        // nhật ký truy cập
        await using var db = fx.CreateDb();
        Assert.True(db.AuditEvents.Any(a => a.Action == "geoconvert.download" && a.TargetId == jid));
    }

    [PostgresFact]
    public async Task Fake_extension_and_bad_checksum_are_rejected()
    {
        var c = await LoginAs(fx.Seed.Viewer);
        var p = fx.Seed.Project;
        var data = Encoding.UTF8.GetBytes("day khong phai dwg");
        var init = await (await c.PostAsJsonAsync($"/api/v1/projects/{p}/geoconvert/uploads/initiate", new { fileName = "gia.dwg", size = data.Length, sha256 = Convert.ToHexStringLower(SHA256.HashData(data)) })).Content.ReadFromJsonAsync<JsonElement>();
        var id = init.GetProperty("uploadId").GetGuid();
        await c.PutAsync($"/api/v1/projects/{p}/geoconvert/uploads/{id}/parts/1", new ByteArrayContent(data));
        var done = await c.PostAsync($"/api/v1/projects/{p}/geoconvert/uploads/{id}/complete", null);
        Assert.Equal((HttpStatusCode)422, done.StatusCode);
        Assert.Contains("SECURITY_REJECTED", await done.Content.ReadAsStringAsync());

        var ext = await c.PostAsJsonAsync($"/api/v1/projects/{p}/geoconvert/uploads/initiate", new { fileName = "virus.exe", size = 10 });
        Assert.Equal((HttpStatusCode)422, ext.StatusCode);

        var data2 = SampleDwg();
        var init2 = await (await c.PostAsJsonAsync($"/api/v1/projects/{p}/geoconvert/uploads/initiate", new { fileName = "a.dwg", size = data2.Length, sha256 = new string('0', 64) })).Content.ReadFromJsonAsync<JsonElement>();
        var id2 = init2.GetProperty("uploadId").GetGuid();
        await c.PutAsync($"/api/v1/projects/{p}/geoconvert/uploads/{id2}/parts/1", new ByteArrayContent(data2));
        var d2 = await c.PostAsync($"/api/v1/projects/{p}/geoconvert/uploads/{id2}/complete", null);
        Assert.Contains("CHECKSUM_MISMATCH", await d2.Content.ReadAsStringAsync());
    }

    [PostgresFact]
    public async Task Rigid_table_job_runs_without_confirmation_and_can_be_listed()
    {
        var c = await LoginAs(fx.Seed.Viewer);
        var p = fx.Seed.Project;
        var fid = await Upload(c, p, "diem.csv", Encoding.UTF8.GetBytes("Ten,E,N\nA,100,200\nB,110,210\n"));
        await WaitFile(c, p, fid);
        var cr = await (await c.PostAsJsonAsync($"/api/v1/projects/{p}/geoconvert/jobs", new
        {
            fileIds = new[] { fid }, idempotencyKey = Guid.NewGuid().ToString(), start = true,
            spec = new { mode = "RIGID_2D", translateX = 1000, translateY = 2000, rotationDegrees = 90, outputs = new[] { "xlsx", "csv" }, table = new { idCol = 0, xCol = 1, yCol = 2 } },
        })).Content.ReadFromJsonAsync<JsonElement>();
        var fin = await WaitJob(c, p, cr.GetProperty("jobId").GetGuid(), "COMPLETED", "COMPLETED_WITH_WARNINGS", "FAILED", "NEEDS_CONFIRMATION");
        Assert.Equal("COMPLETED", fin.GetProperty("status").GetString());
        var list = await (await c.GetAsync($"/api/v1/projects/{p}/geoconvert/jobs")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(list.GetArrayLength() >= 1);
    }
}
