using System.Net;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AitoGSM.IntegrationTests.CongKhai;

/// <summary>
/// WEB-01 (AITOGY-GSM-WEB-R01): trang giới thiệu tĩnh ở gốc «/», SPA ở «/app/». API phục vụ wwwroot (Dockerfile chép
/// src/TrangGioiThieu/dist → wwwroot/ và SPA dist → wwwroot/app/). Ca này dựng wwwroot GIẢ trong thư mục tạm với đúng bố cục đó.
/// </summary>
public sealed class TrangTinhTests(PostgresFixture fx) : IClassFixture<PostgresFixture>, IDisposable
{
    private readonly string _root = TaoWwwroot();

    private static string TaoWwwroot()
    {
        var r = Path.Combine(Path.GetTempPath(), "aito-wwwroot-" + Guid.NewGuid().ToString("N"));
        void W(string rel, string s) { var p = Path.Combine(r, rel); Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllText(p, s); }
        W("index.html", "<!doctype html><title>trang-chu</title>");
        W("thiet-bi/index.html", "<!doctype html><title>thiet-bi</title>");
        W("css/trang.css", "body{}");
        W("js/chuyen-huong.js", "/* */");
        W("app/index.html", "<!doctype html><title>spa</title>");
        W("app/assets/index-abc123.js", "console.log(1)");
        return r;
    }

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    private AitoApiFactory Api() => new(fx.ConnectionString, new Dictionary<string, string> { ["webroot"] = _root });

    [PostgresFact]
    public async Task RouteTinh_Tra200_SpaO_App()
    {
        await using var f = Api();
        var c = f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var goc = await c.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, goc.StatusCode);
        Assert.Contains("trang-chu", await goc.Content.ReadAsStringAsync());

        var tb = await c.GetAsync("/thiet-bi/");
        Assert.Equal(HttpStatusCode.OK, tb.StatusCode);
        Assert.Contains("thiet-bi", await tb.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/js/chuyen-huong.js")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/css/trang.css")).StatusCode);

        var spa = await c.GetAsync("/app/");
        Assert.Equal(HttpStatusCode.OK, spa.StatusCode);
        Assert.Contains("spa", await spa.Content.ReadAsStringAsync());
    }

    [PostgresFact]
    public async Task DuongDanKhongGachCuoi_ChuyenSangCoGach()
    {
        await using var f = Api();
        var c = f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var app = await c.GetAsync("/app");
        Assert.True(app.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Redirect, app.StatusCode.ToString());
        Assert.EndsWith("/app/", app.Headers.Location!.OriginalString);
        var tb = await c.GetAsync("/thiet-bi");
        Assert.EndsWith("/thiet-bi/", tb.Headers.Location!.OriginalString);
    }

    [PostgresFact]
    public async Task Cache_TepBamCuaSpa_Lau_TrangHtml_KiemLai()
    {
        await using var f = Api();
        var c = f.CreateClient();
        var js = await c.GetAsync("/app/assets/index-abc123.js");
        Assert.Equal(HttpStatusCode.OK, js.StatusCode);
        Assert.Contains("immutable", js.Headers.CacheControl!.ToString());
        Assert.Equal("no-cache", (await c.GetAsync("/")).Headers.CacheControl!.ToString());
        Assert.Equal("no-cache", (await c.GetAsync("/app/")).Headers.CacheControl!.ToString());
    }

    [PostgresFact]
    public async Task ApiVanChayBinhThuong()
    {
        await using var f = Api();
        var c = f.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/health")).StatusCode);
    }
}
