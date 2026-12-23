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
using Microsoft.EntityFrameworkCore;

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
        // 3D-1: cảnh 3D của dự án; bản vẽ chưa có hệ tọa độ thì không phủ lên địa cầu được (422)
        var scene = JsonDocument.Parse(await admin.GetStringAsync($"/api/v1/projects/{p}/scene3d")).RootElement;
        Assert.Equal(JsonValueKind.Array, scene.GetProperty("points").ValueKind);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.GetAsync($"/api/v1/projects/{p}/drawings/{id}/wgs84")).StatusCode);

        var viewer = await LoginAs(fx.Seed.Viewer);
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync($"/api/v1/projects/{p}/drawings")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsync($"/api/v1/projects/{p}/drawings", Form(Dwg(), "x"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.DeleteAsync($"/api/v1/projects/{p}/drawings/{id}")).StatusCode);
        var outsider = await LoginAs(fx.Seed.Outsider);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"/api/v1/projects/{p}/drawings/{id}/vector")).StatusCode);

        var bad = await admin.PostAsync($"/api/v1/projects/{p}/drawings", new MultipartFormDataContent { { new ByteArrayContent([1, 2, 3]), "file", "x.pdf" } });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bad.StatusCode);

        // DH-3 (7.4 – 39): xóa = vào Thùng rác 30 ngày, khôi phục được
        var del = await admin.DeleteAsync($"/api/v1/projects/{p}/drawings/{id}");
        Assert.Equal(HttpStatusCode.OK, del.StatusCode);
        var trashId = JsonDocument.Parse(await del.Content.ReadAsStringAsync()).RootElement.GetProperty("trashId").GetGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/projects/{p}/drawings/{id}/vector")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/v1/trash/{trashId}/restore", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/v1/projects/{p}/drawings/{id}/vector")).StatusCode);
    }

    [PostgresFact] // GL-BD (23/12/2026): mặt bằng DWG/DXF có hệ tọa độ → phủ lên Bản đồ 2D dạng nét (không còn bị bỏ qua «CAD»)
    public async Task MatBangCad_CoHeToaDo_PhuLenBanDo()
    {
        var admin = await LoginAs(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var f = Form(Dwg(), "Mặt bằng có hệ tọa độ"); f.Add(new StringContent("EPSG:3405"), "crsId");
        var up = await admin.PostAsync($"/api/v1/projects/{p}/drawings", f);
        Assert.Equal(HttpStatusCode.OK, up.StatusCode);
        var id = JsonDocument.Parse(await up.Content.ReadAsStringAsync()).RootElement.GetProperty("drawingId").GetGuid();
        var noCrs = JsonDocument.Parse(await (await admin.PostAsync($"/api/v1/projects/{p}/drawings", Form(Dwg(), "Mặt bằng thiếu hệ tọa độ"))).Content.ReadAsStringAsync())
            .RootElement.GetProperty("drawingId").GetGuid();

        var viewer = await LoginAs(fx.Seed.Viewer);
        var ov = JsonDocument.Parse(await viewer.GetStringAsync($"/api/v1/projects/{p}/map/drawing-overlays")).RootElement;
        var it = ov.GetProperty("items").EnumerateArray().Single(x => x.GetProperty("drawingId").GetGuid() == id);
        Assert.Equal("VECTOR", it.GetProperty("type").GetString());
        Assert.Equal($"/api/v1/projects/{p}/drawings/{id}/wgs84", it.GetProperty("url").GetString());
        Assert.Contains(ov.GetProperty("skipped").EnumerateArray(), x => x.GetProperty("drawingId").GetGuid() == noCrs && x.GetProperty("reason").GetString() == "NO_CRS");

        var w = JsonDocument.Parse(await viewer.GetStringAsync(it.GetProperty("url").GetString())).RootElement;
        var line = w.GetProperty("items").EnumerateArray().First(x => x.GetProperty("k").GetString() == "L").GetProperty("p");
        Assert.InRange(line[0].GetDouble(), 104, 107); Assert.InRange(line[1].GetDouble(), 19, 21); // VN-2000 UTM 48N → kinh/vĩ độ miền Bắc
    }

    [PostgresFact] // ảnh nền + nắn 2 điểm; mặt cắt + đặt cảm biến kéo thả + vẽ thêm
    public async Task AnhNen_Nan2Diem_MatCat_DatCamBien_VeThem()
    {
        var admin = await LoginAs(fx.Seed.Admin);
        var p = fx.Seed.Project;
        // phần đầu PNG khai 1000×500 điểm ảnh (máy chủ đọc kích thước thật từ đầu tệp khi nắn)
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 0, 0, 0x03, 0xE8, 0, 0, 0x01, 0xF4, 8, 2, 0, 0, 0, 0, 0, 0, 0];
        var f = new MultipartFormDataContent { { new ByteArrayContent(png), "file", "mat-cat.png" }, { new StringContent("Mặt cắt K0+120"), "name" },
            { new StringContent("SECTION"), "kind" }, { new StringContent("1000"), "width" }, { new StringContent("500"), "height" } };
        var up = await admin.PostAsync($"/api/v1/projects/{p}/drawings", f);
        Assert.Equal(HttpStatusCode.OK, up.StatusCode);
        var id = JsonDocument.Parse(await up.Content.ReadAsStringAsync()).RootElement.GetProperty("drawingId").GetGuid();
        var img = await admin.GetAsync($"/api/v1/projects/{p}/drawings/{id}/vector");
        Assert.Equal("image/png", img.Content.Headers.ContentType?.MediaType);

        // nắn: px (0,500) → lý trình 0, cao độ 100; px (1000,500) → lý trình 50, cao độ 100 (0,05 m/px)
        var put = await admin.PutAsJsonAsync($"/api/v1/projects/{p}/drawings/{id}", new { georef = new { px1 = 0, py1 = 500, x1 = 0, y1 = 100, px2 = 1000, py2 = 500, x2 = 50, y2 = 100 } });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        var bbox = JsonDocument.Parse(await put.Content.ReadAsStringAsync()).RootElement.GetProperty("bbox");
        Assert.Equal(0, bbox[0].GetDouble(), 6); Assert.Equal(50, bbox[2].GetDouble(), 6); Assert.Equal(125, bbox[3].GetDouble(), 6);

        var sens = JsonDocument.Parse(await admin.GetStringAsync($"/api/v1/projects/{p}/drawings/{id}/sensors")).RootElement;
        Assert.Equal("SECTION", sens.GetProperty("kind").GetString());
        var pointId = Guid.CreateVersion7();
        await using (var db = fx.CreateDb())
        {
            db.MonitoringPoints.Add(new MonitoringPoint { PointId = pointId, ProjectId = p, Code = $"PZ-{pointId.ToString("N")[..6]}", Name = "Áp kế thử", PointType = "VW_PIEZOMETER" });
            await db.SaveChangesAsync();
        }
        sens = JsonDocument.Parse(await admin.GetStringAsync($"/api/v1/projects/{p}/drawings/{id}/sensors")).RootElement;
        Assert.Contains(sens.GetProperty("unplaced").EnumerateArray(), u => u.GetProperty("pointId").GetGuid() == pointId);
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/v1/projects/{p}/drawings/{id}/placements/{pointId}", new { x = 12.5, y = 96.25 })).StatusCode);
        sens = JsonDocument.Parse(await admin.GetStringAsync($"/api/v1/projects/{p}/drawings/{id}/sensors")).RootElement;
        var placed = sens.GetProperty("points").EnumerateArray().Single(x => x.GetProperty("pointId").GetGuid() == pointId);
        Assert.Equal(12.5, placed.GetProperty("x").GetDouble()); Assert.Equal("MANUAL", placed.GetProperty("source").GetString());

        var mk = new StringContent("""[{"k":"L","p":[0,100,50,100],"c":"#d32f2f"},{"k":"T","p":[10,110],"c":"#000000","t":"Mực nước TK"}]""", System.Text.Encoding.UTF8, "application/json");
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsync($"/api/v1/projects/{p}/drawings/{id}/markup", mk)).StatusCode);
        var list = JsonDocument.Parse(await admin.GetStringAsync($"/api/v1/projects/{p}/drawings")).RootElement;
        Assert.Equal(2, list.EnumerateArray().Single(d => d.GetProperty("drawingId").GetGuid() == id).GetProperty("markup").GetArrayLength());

        var viewer = await LoginAs(fx.Seed.Viewer);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PutAsJsonAsync($"/api/v1/projects/{p}/drawings/{id}/placements/{pointId}", new { x = 1, y = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/v1/projects/{p}/drawings/{id}/placements/{pointId}")).StatusCode);

        // RS-06: đặt / gỡ cảm biến, vẽ thêm trên bản vẽ có nhật ký (đúng dự án + bản vẽ); lần bị từ chối (khách hàng) không ghi
        await using (var db = fx.CreateDb())
        {
            var ev = await db.AuditEvents.AsNoTracking().Where(e => e.TargetId == id && e.Action.StartsWith("drawing.")).ToListAsync();
            Assert.Single(ev, e => e.Action == "drawing.placement.set" && e.ProjectId == p && e.Detail!.RootElement.GetRawText().Contains(pointId.ToString()));
            Assert.Single(ev, e => e.Action == "drawing.placement.remove");
            Assert.Single(ev, e => e.Action == "drawing.markup");
        }
    }
}
