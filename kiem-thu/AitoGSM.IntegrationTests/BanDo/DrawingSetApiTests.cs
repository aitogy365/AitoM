using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Api.DoHoa;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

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

    [Fact] // DH-3 (7.4 – 38): thay tệp giữ vẽ thêm + thuộc tính; khác loại nguồn → từ chối; khung lệch → cảnh báo
    public async Task ThayTep_GiuVeThem_CanhBaoKhungLech()
    {
        var a = await LoginAs(fx.Seed.Admin);
        var p = fx.Seed.OtherProject;
        var id = await Upload(a, p, "TMB-THAY", "PLAN");
        Assert.Equal(HttpStatusCode.OK, (await a.PutAsJsonAsync($"/api/v1/projects/{p}/drawings/{id}", new DrawingMetaIn(null, null, null, null, Group: "TMB", Code: "TMB-THAY"))).StatusCode);
        var mk = new StringContent("[{\"k\":\"T\",\"p\":[10,10],\"c\":\"#d32f2f\",\"t\":\"ghi chú\"}]", System.Text.Encoding.UTF8, "application/json");
        Assert.True((await a.PutAsync($"/api/v1/projects/{p}/drawings/{id}/markup", mk)).IsSuccessStatusCode);

        var dxf = new MultipartFormDataContent { { new ByteArrayContent([1, 2, 3]), "file", "x.dxf" } };
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.PostAsync($"/api/v1/projects/{p}/drawings/{id}/replace", dxf)).StatusCode); // ảnh ↔ CAD

        var same = new MultipartFormDataContent { { new ByteArrayContent(Png), "file", "moi.png" }, { new StringContent("1000"), "width" }, { new StringContent("500"), "height" } };
        var r1 = await a.PostAsync($"/api/v1/projects/{p}/drawings/{id}/replace", same);
        Assert.Equal(HttpStatusCode.OK, r1.StatusCode);
        Assert.Equal(JsonValueKind.Null, JsonDocument.Parse(await r1.Content.ReadAsStringAsync()).RootElement.GetProperty("warning").ValueKind);

        var big = new MultipartFormDataContent { { new ByteArrayContent(Png), "file", "lon.png" }, { new StringContent("3000"), "width" }, { new StringContent("1500"), "height" } };
        var r2 = await a.PostAsync($"/api/v1/projects/{p}/drawings/{id}/replace", big);
        Assert.Equal(HttpStatusCode.OK, r2.StatusCode);
        Assert.NotEqual(JsonValueKind.Null, JsonDocument.Parse(await r2.Content.ReadAsStringAsync()).RootElement.GetProperty("warning").ValueKind);

        var d = (await a.GetFromJsonAsync<JsonElement>($"/api/v1/projects/{p}/drawings")).EnumerateArray().Single(x => x.GetProperty("drawingId").GetGuid() == id);
        Assert.Equal(("TMB-THAY", "lon.png", 1), (d.GetProperty("code").GetString(), d.GetProperty("fileName").GetString(), d.GetProperty("markup").GetArrayLength()));
    }

    // DH-3 (7.5): in PDF cả bộ – mỗi tờ một trang, tên tờ lấy từ hồ sơ bản vẽ; ảnh không hợp lệ bị chặn; có nhật ký
    [Fact]
    public async Task InPdf_CaBo_MoiToMotTrang()
    {
        var a = await LoginAs(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var d1 = await Upload(a, p, "TMB in thử", "PLAN");
        var d2 = await Upload(a, p, "MC in thử", "SECTION");
        const string Px = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";
        var r = await a.PostAsJsonAsync($"/api/v1/projects/{p}/drawings/print-pdf", new PrintSetIn("A3", [new(d1, "1:500", "data:image/png;base64," + Px), new(d2, "1:200", Px)]));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("application/pdf", r.Content.Headers.ContentType!.MediaType);
        var bytes = await r.Content.ReadAsByteArrayAsync();
        using (var pdf = PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(bytes), PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import))
            Assert.Equal(2, pdf.PageCount);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.PostAsJsonAsync($"/api/v1/projects/{p}/drawings/print-pdf", new PrintSetIn("A3", [new(d1, null, "bm90IGFuIGltYWdl")]))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await a.PostAsJsonAsync($"/api/v1/projects/{p}/drawings/print-pdf", new PrintSetIn("A3", [new(Guid.NewGuid(), null, Px)]))).StatusCode);
        var v = await LoginAs(fx.Seed.Viewer); // khách hàng xem được dự án → in được
        Assert.Equal(HttpStatusCode.OK, (await v.PostAsJsonAsync($"/api/v1/projects/{p}/drawings/print-pdf", new PrintSetIn(null, [new(d2, null, Px)]))).StatusCode);
    }

    // GD-v3 7.5 (hộp «Thêm bản vẽ vào bộ»): tải lên kèm nhóm / mã / tuyến / lý trình / khối / hướng nhìn → xếp thẳng vào bộ; nhóm sai → 422
    [Fact]
    public async Task ThemBanVe_KemNhomTuyenLyTrinh()
    {
        var a = await LoginAs(fx.Seed.Admin);
        var p = fx.Seed.OtherProject;
        var tmb = await Upload(a, p, "TMB-THEM", "PLAN");
        var lr = await a.PostAsJsonAsync($"/api/v1/projects/{p}/monitoring-lines", new MonitoringLineIn("T9", "Tuyến T9", null, [[0, 0], [240, 0]], 0, 30, tmb));
        var line = JsonDocument.Parse(await lr.Content.ReadAsStringAsync()).RootElement.GetProperty("lineId").GetGuid();
        var f = new MultipartFormDataContent { { new ByteArrayContent(Png), "file", "MC-6_0+232.png" }, { new StringContent("1000"), "width" }, { new StringContent("500"), "height" },
            { new StringContent("MCN"), "group" }, { new StringContent("MC-6"), "code" }, { new StringContent("Lý trình 0+232"), "name" }, { new StringContent(line.ToString()), "lineId" },
            { new StringContent("0+232"), "chainage" }, { new StringContent("E"), "block" }, { new StringContent("DOWNSTREAM"), "viewDir" } };
        var r = await a.PostAsync($"/api/v1/projects/{p}/drawings", f);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var id = JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.GetProperty("drawingId").GetGuid();
        var d = (await a.GetFromJsonAsync<JsonElement>($"/api/v1/projects/{p}/drawings")).EnumerateArray().Single(x => x.GetProperty("drawingId").GetGuid() == id);
        Assert.Equal(("MCN", "SECTION", "MC-6", "0+232", "E", "DOWNSTREAM"), (d.GetProperty("group").GetString(), d.GetProperty("kind").GetString(), d.GetProperty("code").GetString(),
            d.GetProperty("chainage").GetString(), d.GetProperty("block").GetString(), d.GetProperty("viewDir").GetString()));
        Assert.Equal(JsonValueKind.Array, d.GetProperty("pointIds").ValueKind);
        Assert.Equal(0, d.GetProperty("alarmRed").GetInt32());

        var bad = new MultipartFormDataContent { { new ByteArrayContent(Png), "file", "x.png" }, { new StringContent("1000"), "width" }, { new StringContent("500"), "height" }, { new StringContent("XYZ"), "group" } };
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.PostAsync($"/api/v1/projects/{p}/drawings", bad)).StatusCode);

        var sum = await a.GetFromJsonAsync<JsonElement>($"/api/v1/projects/{p}/drawings/summary");
        Assert.True(sum.GetProperty("drawings").GetInt32() >= 2);
        Assert.True(sum.GetProperty("sensors").GetInt32() >= sum.GetProperty("withCoords").GetInt32());
    }

    // GD-v3 7.4 «Lưu và gửi duyệt»: thuộc tính vào bản chờ duyệt (chưa áp), người gửi không tự duyệt khi có ≥ 2 quản trị, người thứ hai duyệt → áp; trả lại cần lý do
    [Fact]
    public async Task ThuocTinh_GuiDuyet_NguoiThuHaiDuyet()
    {
        var a = await LoginAs(fx.Seed.Admin);
        var p = fx.Seed.OtherProject;
        var id = await Upload(a, p, "TMB-DUYET", "PLAN");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.PostAsJsonAsync($"/api/v1/projects/{p}/drawings/{id}/meta", new DrawingMetaIn(null, null, null, null, Group: "XYZ"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await a.PostAsJsonAsync($"/api/v1/projects/{p}/drawings/{id}/meta", new DrawingMetaIn("Tổng mặt bằng đập", null, null, null, Group: "TMB", Code: "TMB-09", SortOrder: 1))).StatusCode);
        JsonElement Row(JsonElement list) => list.EnumerateArray().Single(x => x.GetProperty("drawingId").GetGuid() == id);
        var d = Row(await a.GetFromJsonAsync<JsonElement>($"/api/v1/projects/{p}/drawings"));
        Assert.Equal("PENDING", d.GetProperty("metaStatus").GetString());
        Assert.Equal(JsonValueKind.Null, d.GetProperty("code").ValueKind); // chưa áp
        Assert.Equal("TMB-09", d.GetProperty("pendingMeta").GetProperty("code").GetString());

        await SetAdmin2(true);
        try
        {
            Assert.False(Row(await a.GetFromJsonAsync<JsonElement>($"/api/v1/projects/{p}/drawings")).GetProperty("canApproveMeta").GetBoolean());
            Assert.Equal(HttpStatusCode.Forbidden, (await a.PostAsync($"/api/v1/projects/{p}/drawings/{id}/meta/approve", null)).StatusCode); // người gửi tự duyệt → chặn
            var a2 = await LoginAs(fx.Seed.Admin2);
            Assert.True(Row(await a2.GetFromJsonAsync<JsonElement>($"/api/v1/projects/{p}/drawings")).GetProperty("canApproveMeta").GetBoolean());
            Assert.Equal(HttpStatusCode.NoContent, (await a2.PostAsync($"/api/v1/projects/{p}/drawings/{id}/meta/approve", null)).StatusCode);
            d = Row(await a.GetFromJsonAsync<JsonElement>($"/api/v1/projects/{p}/drawings"));
            Assert.Equal(("APPROVED", "TMB-09", "Tổng mặt bằng đập"), (d.GetProperty("metaStatus").GetString(), d.GetProperty("code").GetString(), d.GetProperty("name").GetString()));

            // vòng 2: trả lại cần lý do → REJECTED → gửi lại → PENDING
            Assert.Equal(HttpStatusCode.OK, (await a.PostAsJsonAsync($"/api/v1/projects/{p}/drawings/{id}/meta", new DrawingMetaIn(null, null, null, null, Code: "TMB-10"))).StatusCode);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a2.PostAsJsonAsync($"/api/v1/projects/{p}/drawings/{id}/meta/reject", new MetaDecisionIn(" "))).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await a2.PostAsJsonAsync($"/api/v1/projects/{p}/drawings/{id}/meta/reject", new MetaDecisionIn("Sai mã"))).StatusCode);
            Assert.Equal("REJECTED", Row(await a.GetFromJsonAsync<JsonElement>($"/api/v1/projects/{p}/drawings")).GetProperty("metaStatus").GetString());
            Assert.Equal(HttpStatusCode.OK, (await a.PostAsJsonAsync($"/api/v1/projects/{p}/drawings/{id}/meta", new DrawingMetaIn(null, null, null, null, Code: "TMB-11"))).StatusCode);
            Assert.Equal("PENDING", Row(await a.GetFromJsonAsync<JsonElement>($"/api/v1/projects/{p}/drawings")).GetProperty("metaStatus").GetString());
        }
        finally { await SetAdmin2(false); }

        var v = await LoginAs(fx.Seed.Viewer); // khách hàng không gửi duyệt được
        Assert.NotEqual(HttpStatusCode.OK, (await v.PostAsJsonAsync($"/api/v1/projects/{p}/drawings/{id}/meta", new DrawingMetaIn(null, null, null, null, Code: "X"))).StatusCode);
    }

    // GD-v3 7.5: in có giờ số đo + bảng cảm biến cuối trang
    [Fact]
    public async Task InPdf_GioSoDo_BangCamBien()
    {
        var a = await LoginAs(fx.Seed.Admin);
        var p = fx.Seed.OtherProject;
        var d1 = await Upload(a, p, "TMB in bảng", "PLAN");
        const string Px = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";
        var rows = Enumerable.Range(1, 30).Select(i => new PrintSensorIn($"PZ-{i}", "362,3 kPa", i == 1 ? "Đỏ" : null)).ToList();
        var r = await a.PostAsJsonAsync($"/api/v1/projects/{p}/drawings/print-pdf", new PrintSetIn("A3", [new(d1, "1:500", Px, DateTimeOffset.UtcNow, rows)]));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var tooMany = Enumerable.Range(1, 501).Select(i => new PrintSensorIn($"X{i}", null, null)).ToList();
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.PostAsJsonAsync($"/api/v1/projects/{p}/drawings/print-pdf", new PrintSetIn("A3", [new(d1, null, Px, null, tooMany)]))).StatusCode);
    }

    /// <summary>Quản trị thứ hai chỉ bật trong ca cần duyệt hai người (như ReportApiTests).</summary>
    private async Task SetAdmin2(bool active)
    {
        using var scope = fx.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var acc = await db.Accounts.SingleOrDefaultAsync(x => x.AccountId == fx.Seed.Admin2.AccountId);
        if (acc is null) { if (!active) return; db.Accounts.Add(fx.Seed.Admin2); }
        else acc.Status = active ? "active" : "disabled";
        await db.SaveChangesAsync();
    }
}
