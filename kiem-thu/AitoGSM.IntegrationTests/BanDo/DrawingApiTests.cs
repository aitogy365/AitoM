using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ACadSharp;
using ACadSharp.Entities;
using ACadSharp.IO;
using ACadSharp.Types.Units;
using AitoGSM.Api.Access;
using AitoGSM.Domain.Access;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.IntegrationTests.Infrastructure;
using CSMath;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AitoGSM.IntegrationTests.BanDo;

/// <summary>Giai đoạn D – bản vẽ nền Đồ họa (15/12/2026): tải DWG (AITOGY) → danh sách → vector gzip → cảm biến → xóa; khách xem, không tải lên. Dữ liệu HƯ CẤU.</summary>
public sealed class DrawingApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private async Task<HttpClient> LoginAs(Account a)
    {
        var c = fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true, AllowAutoRedirect = false });
        c.DefaultRequestHeaders.Add(UserAuth.CsrfHeader, "1");
        var r = await c.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(a.Email, SeedData.Password));
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
        return c;
    }

    private static byte[] Dwg()
    {
        var doc = new CadDocument(ACadVersion.AC1032);
        doc.Header.InsUnits = UnitsType.Meters;
        doc.Entities.Add(new Line(new XYZ(536500, 2197500, 0), new XYZ(536600, 2197500, 0)));
        doc.Entities.Add(new TextEntity { Value = "DAP CHINH", InsertPoint = new XYZ(536510, 2197510, 0), Height = 2 });
        using var ms = new MemoryStream(); DwgWriter.Write(ms, doc); return ms.ToArray();
    }

    private static MultipartFormDataContent Form(byte[] dwg, string name) =>
        new() { { new ByteArrayContent(dwg), "file", "mat-bang.dwg" }, { new StringContent(name), "name" } };

    [PostgresFact]
    public async Task TaiLen_DanhSach_Vector_CamBien_Xoa_PhanQuyen()
    {
        var admin = await LoginAs(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var up = await admin.PostAsync($"/api/v1/projects/{p}/drawings", Form(Dwg(), "Mặt bằng đập"));
        Assert.Equal(HttpStatusCode.OK, up.StatusCode);
        var id = JsonDocument.Parse(await up.Content.ReadAsStringAsync()).RootElement.GetProperty("drawingId").GetGuid();

        var list = JsonDocument.Parse(await admin.GetStringAsync($"/api/v1/projects/{p}/drawings")).RootElement;
        Assert.Contains(list.EnumerateArray(), d => d.GetProperty("drawingId").GetGuid() == id && d.GetProperty("itemCount").GetInt32() >= 2);

        var vr = await admin.GetAsync($"/api/v1/projects/{p}/drawings/{id}/vector");
        Assert.Equal(HttpStatusCode.OK, vr.StatusCode);
        Assert.Contains("gzip", vr.Content.Headers.ContentEncoding);
        Assert.NotNull(vr.Headers.ETag);

        var sens = JsonDocument.Parse(await admin.GetStringAsync($"/api/v1/projects/{p}/drawings/{id}/sensors")).RootElement;
        Assert.True(sens.TryGetProperty("points", out _));

        var viewer = await LoginAs(fx.Seed.Viewer);
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync($"/api/v1/projects/{p}/drawings")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsync($"/api/v1/projects/{p}/drawings", Form(Dwg(), "x"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.DeleteAsync($"/api/v1/projects/{p}/drawings/{id}")).StatusCode);
        var outsider = await LoginAs(fx.Seed.Outsider);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"/api/v1/projects/{p}/drawings/{id}/vector")).StatusCode);

        var bad = await admin.PostAsync($"/api/v1/projects/{p}/drawings", new MultipartFormDataContent { { new ByteArrayContent([1, 2, 3]), "file", "x.pdf" } });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bad.StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/v1/projects/{p}/drawings/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/projects/{p}/drawings/{id}/vector")).StatusCode);
    }
}
