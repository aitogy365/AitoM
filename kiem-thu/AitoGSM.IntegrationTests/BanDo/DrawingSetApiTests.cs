using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Api.DoHoa;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AitoGSM.IntegrationTests.BanDo;

/// <summary>
/// DH-1 (bộ bản vẽ Đồ họa 16/12/2026 – 7.1, trang 23): nhóm TMB/MCD/MCN, tuyến quan trắc, lý trình, cây theo thứ tự, đường cắt tự sinh trên TMB.
/// Số mẫu: tuyến T1 thẳng 240 m, MC-2 tại 0+072, MC-1 tại 0+024.
/// </summary>
public sealed class DrawingSetApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private async Task<HttpClient> LoginAs(Account a)
    {
        var c = fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true, AllowAutoRedirect = false });
        c.DefaultRequestHeaders.Add(UserAuth.CsrfHeader, "1");
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(a.Email, SeedData.Password))).StatusCode);
        return c;
    }

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 0, 0, 0x03, 0xE8, 0, 0, 0x01, 0xF4, 8, 2, 0, 0, 0, 0, 0, 0, 0];
    private async Task<Guid> Upload(HttpClient c, Guid p, string name, string kind)
    {
        var f = new MultipartFormDataContent { { new ByteArrayContent(Png), "file", name + ".png" }, { new StringContent(name), "name" }, { new StringContent(kind), "kind" },
            { new StringContent("1000"), "width" }, { new StringContent("500"), "height" } };
        var r = await c.PostAsync($"/api/v1/projects/{p}/drawings", f);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.GetProperty("drawingId").GetGuid();
    }

    [Fact]
    public async Task BoBanVe_Tuyen_LyTrinh_DuongCatTuSinh()
    {
        var a = await LoginAs(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var mc2 = await Upload(a, p, "MC-2", "SECTION");
        var tmb = await Upload(a, p, "TMB-01", "PLAN");
        var mc1 = await Upload(a, p, "MC-1", "SECTION");

        // Tuyến T1: thẳng hướng Đông, 0+000 tại x = 0
        var bad = await a.PostAsJsonAsync($"/api/v1/projects/{p}/monitoring-lines", new MonitoringLineIn("T1", "Tuyến T1", null, [[0, 100]], 0, 30, tmb));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bad.StatusCode); // < 2 điểm
        var lr = await a.PostAsJsonAsync($"/api/v1/projects/{p}/monitoring-lines", new MonitoringLineIn("T1", "Tuyến T1", "Cách mặt thượng lưu 20 m", [[0, 100], [240, 100]], 0, 30, tmb));
        Assert.Equal(HttpStatusCode.Created, lr.StatusCode);
        var line = JsonDocument.Parse(await lr.Content.ReadAsStringAsync()).RootElement.GetProperty("lineId").GetGuid();

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.PutAsJsonAsync($"/api/v1/projects/{p}/drawings/{mc2}", new DrawingMetaIn(null, null, null, null, Chainage: "72"))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.PutAsJsonAsync($"/api/v1/projects/{p}/drawings/{mc2}", new DrawingMetaIn(null, null, null, null, Group: "XYZ"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await a.PutAsJsonAsync($"/api/v1/projects/{p}/drawings/{mc2}",
            new DrawingMetaIn(null, null, null, null, Group: "MCN", Code: "MC-2", LineId: line, Chainage: "0+072", Block: "Khối B", ViewDir: "DOWNSTREAM", ScaleH: 1000, ScaleV: 500))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await a.PutAsJsonAsync($"/api/v1/projects/{p}/drawings/{mc1}", new DrawingMetaIn(null, null, null, null, Group: "MCN", Code: "MC-1", LineId: line, Chainage: "0+024"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await a.PutAsJsonAsync($"/api/v1/projects/{p}/drawings/{tmb}", new DrawingMetaIn(null, null, null, null, Group: "TMB", Code: "TMB-01"))).StatusCode);

        // Cây: TMB → MCN theo lý trình (MC-1 trước MC-2 dù tải lên sau)
        var list = await a.GetFromJsonAsync<JsonElement>($"/api/v1/projects/{p}/drawings");
        var codes = list.EnumerateArray().Select(x => x.GetProperty("code").GetString()).ToList();
        Assert.Equal(["TMB-01", "MC-1", "MC-2"], codes);
        var m2 = list.EnumerateArray().Single(x => x.GetProperty("code").GetString() == "MC-2");
        Assert.Equal(("MCN", "0+072", "Khối B", 1000.0, 500.0), (m2.GetProperty("group").GetString(), m2.GetProperty("chainage").GetString(), m2.GetProperty("block").GetString(),
            m2.GetProperty("scaleH").GetDouble(), m2.GetProperty("scaleV").GetDouble()));

        // Đường cắt tự sinh trên TMB: MC-2 tâm tại (72; 100), vuông góc tuyến
        var sl = await a.GetFromJsonAsync<JsonElement>($"/api/v1/projects/{p}/drawings/{tmb}/section-lines");
        var s2 = sl.GetProperty("sections").EnumerateArray().Single(x => x.GetProperty("code").GetString() == "MC-2");
        Assert.Equal(72.0, s2.GetProperty("center")[0].GetDouble(), 6);
        Assert.Equal(100.0, s2.GetProperty("center")[1].GetDouble(), 6);
        Assert.Equal(72.0, s2.GetProperty("a")[0].GetDouble(), 6);
        Assert.Equal(2, sl.GetProperty("sections").GetArrayLength());

        // Khách hàng xem được, không sửa được
        var v = await LoginAs(fx.Seed.Viewer);
        Assert.Equal(HttpStatusCode.OK, (await v.GetAsync($"/api/v1/projects/{p}/monitoring-lines")).StatusCode);
        Assert.NotEqual(HttpStatusCode.Created, (await v.PostAsJsonAsync($"/api/v1/projects/{p}/monitoring-lines", new MonitoringLineIn("T2", "T2", null, [[0, 0], [1, 1]], 0, 30, null))).StatusCode);

        // Xóa tuyến: mặt cắt giữ nguyên, chỉ bỏ gắn tuyến → không còn đường cắt
        Assert.Equal(HttpStatusCode.NoContent, (await a.DeleteAsync($"/api/v1/projects/{p}/monitoring-lines/{line}")).StatusCode);
        Assert.Equal(0, (await a.GetFromJsonAsync<JsonElement>($"/api/v1/projects/{p}/drawings/{tmb}/section-lines")).GetProperty("sections").GetArrayLength());
    }
}
