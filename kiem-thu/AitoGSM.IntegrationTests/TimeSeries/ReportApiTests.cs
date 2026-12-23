using Microsoft.EntityFrameworkCore;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Api.BaoCao;
using AitoGSM.Infrastructure.BaoCao;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.TimeSeries;
using AitoGSM.IntegrationTests.Infrastructure;
using DocumentFormat.OpenXml.Packaging;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AitoGSM.IntegrationTests.TimeSeries;

/// <summary>Reporting R01 đầu-cuối với PostgreSQL + ClickHouse THẬT. Số liệu GIẢ LẬP (tháng 9/2026, đã kết thúc).</summary>
public sealed class ReportApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private ClickHouseOptions _opts = null!;
    private AitoApiFactory? _api;

    public async Task InitializeAsync()
    {
        var url = Environment.GetEnvironmentVariable("AITO_TEST_CH");
        if (string.IsNullOrWhiteSpace(url)) return;
        _opts = new ClickHouseOptions
        {
            Url = url, Database = $"aito_it_{Guid.NewGuid():N}"[..24],
            User = Environment.GetEnvironmentVariable("AITO_TEST_CH_USER") ?? "default", Password = Environment.GetEnvironmentVariable("AITO_TEST_CH_PASSWORD"),
        };
        await new ClickHouseSchema(new ClickHouseClient(new HttpClient(), _opts)).EnsureAsync(CancellationToken.None);
        _api = new AitoApiFactory(fx.ConnectionString, new Dictionary<string, string>
        {
            ["ClickHouse:Url"] = _opts.Url!, ["ClickHouse:Database"] = _opts.Database, ["ClickHouse:User"] = _opts.User, ["ClickHouse:Password"] = _opts.Password ?? "",
            ["Engineering:WorkerEnabled"] = "false", ["Alarms:WorkerEnabled"] = "false",
        });
    }

    public async Task DisposeAsync()
    {
        if (_api is not null) await _api.DisposeAsync();
        if (_opts is not null) await new ClickHouseClient(new HttpClient(), _opts).ExecuteServerAsync($"DROP DATABASE IF EXISTS {_opts.Database}", CancellationToken.None);
    }

    private async Task<HttpClient> User(Account a)
    {
        var c = _api!.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        Assert.Equal(HttpStatusCode.NoContent, (await c.SendAsync(W(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(a.Email, SeedData.Password)))).StatusCode);
        return c;
    }
    private static HttpRequestMessage W(HttpMethod m, string url, object? body = null)
    {
        var r = new HttpRequestMessage(m, url) { Content = body is null ? null : JsonContent.Create(body) };
        r.Headers.Add(UserAuth.CsrfHeader, "1");
        return r;
    }

    private static ReportRequest Req(List<string>? sections = null, DateTimeOffset? cutoff = null) => new(ReportBuilder.TemplateCode, "MONTH", new DateOnly(2026, 9, 15), null, null,
        sections ?? [.. ReportSections.Default, ReportSections.Detail, ReportSections.Appendix], "STANDARD", false, cutoff);

    [ClickHouseFact]
    public async Task NamBuoc_XemTruoc_XuatBaDinhDang_CungSoLieu()
    {
        // 9 số đo 1 Hz tăng dần ngày 10/09/2026 (giờ VN) + 1 số đo ngoài kỳ (01/10 00:00 VN = 30/09 17:00 UTC – cận cuối loại trừ)
        var c = _api!.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", fx.Seed.Token);
        var t0 = new DateTimeOffset(2026, 9, 10, 0, 0, 0, TimeSpan.Zero);
        var rows = Enumerable.Range(0, 9).Select(i => (t0.AddHours(i), 100.0 + i)).Append((new DateTimeOffset(2026, 9, 30, 17, 0, 0, TimeSpan.Zero), 999.0));
        var readings = string.Join(",", rows.Select(r =>
            $$"""{"sourceSampleId":"bc-{{r.Item1.UtcTicks}}","signalSourceId":"{{fx.Seed.Source}}","measurementId":"{{fx.Seed.Measurement}}","measuredAt":"{{r.Item1:yyyy-MM-ddTHH:mm:ss.fffZ}}","rawValue":{"kind":"number","number":{{r.Item2.ToString("R", CultureInfo.InvariantCulture)}}},"sourceUnit":"Hz","sourceTimestampQuality":"SOURCE_CLOCK"}"""));
        Assert.Equal(HttpStatusCode.Accepted, (await c.PostAsync("/api/v1/ingestion/batches", new StringContent(
            $$"""{"schemaVersion":"1.0.0","batchId":"{{Guid.NewGuid()}}","sourceIdentityId":"{{fx.Seed.Identity}}","projectId":"{{fx.Seed.Project}}","sentAt":"2026-10-01T00:00:00Z","readings":[{{readings}}]}""",
            Encoding.UTF8, "application/json"))).StatusCode);
        using (var scope = _api.Services.CreateScope())
        {
            var dq = scope.ServiceProvider.GetRequiredService<EngineeringQueries>();
            for (var i = 0; i < 60 && (await dq.InputsByTimeAsync(fx.Seed.Project, fx.Seed.Measurement, t0.AddHours(8), t0.AddHours(8), 10, default)).Count == 0; i++) await Task.Delay(500);
        }

        var a = await User(fx.Seed.Admin);
        var templates = await a.GetFromJsonAsync<JsonElement>("/api/v1/reports/templates");
        Assert.Equal(ReportBuilder.TemplateCode, templates[0].GetProperty("code").GetString());

        // B4 xem trước
        var pr = await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/reports/preview", Req()));
        Assert.True(pr.IsSuccessStatusCode, await pr.Content.ReadAsStringAsync());
        var doc = await pr.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(doc.GetProperty("period").GetProperty("complete").GetBoolean());
        var summary = doc.GetProperty("sections").EnumerateArray().Single(s => s.GetProperty("id").GetString() == ReportSections.Summary);
        var row = summary.GetProperty("blocks")[0].GetProperty("rows").EnumerateArray().Single(r => r[1].GetString() != null && r[2].GetInt32() > 0);
        Assert.Equal((9, 100.0, 108.0, 8.0), (row[2].GetInt32(), row[3].GetDouble(), row[4].GetDouble(), row[5].GetDouble())); // 999 ngoài kỳ bị loại (cận cuối)
        var cutoff = doc.GetProperty("dataAsOf").GetDateTimeOffset();

        // TR-06: người lập chọn số dòng in + cách in của mục «Số liệu chi tiết» (9 số đo 100…108 cách nhau 1 giờ, cùng một ngày VN)
        async Task<List<double>> Detail(string mode, int? rows)
        {
            var rq = Req([ReportSections.General, ReportSections.Detail], cutoff) with { DetailMode = mode, DetailRows = rows };
            var rs = await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/reports/preview", rq));
            Assert.True(rs.IsSuccessStatusCode, await rs.Content.ReadAsStringAsync());
            var d = await rs.Content.ReadFromJsonAsync<JsonElement>();
            var sec = d.GetProperty("sections").EnumerateArray().Single(s => s.GetProperty("id").GetString() == ReportSections.Detail);
            return [.. sec.GetProperty("blocks")[0].GetProperty("rows").EnumerateArray().Select(r => r[2].GetDouble())];
        }
        Assert.Equal([100.0, 101, 102], await Detail("DAU_KY", 3));
        Assert.Equal([106.0, 107, 108], await Detail("CUOI_KY", 3));
        Assert.Equal([100.0, 103, 106], await Detail("TRAI_DEU", 3));
        Assert.Equal([104.0], await Detail("TB_NGAY", 3));
        Assert.Equal(9, (await Detail("TAT_CA", null)).Count);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/reports/preview",
            Req([ReportSections.General, ReportSections.Detail]) with { DetailMode = "DAU_KY", DetailRows = 0 }))).StatusCode);

        // B5 xuất 3 định dạng – cùng cutoff → cùng số liệu
        foreach (var fmt in new[] { "PDF", "DOCX", "XLSX" })
        {
            var r = await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/reports/export", new ExportRequest(Req(cutoff: cutoff), fmt, "../bao cao:thang 9", null, null, null)));
            Assert.True(r.IsSuccessStatusCode, $"{fmt}: {await r.Content.ReadAsStringAsync()}");
            var bytes = await r.Content.ReadAsByteArrayAsync();
            var name = r.Content.Headers.ContentDisposition!.FileNameStar ?? r.Content.Headers.ContentDisposition.FileName!;
            Assert.DoesNotContain("/", name); Assert.DoesNotContain("..", name); Assert.EndsWith("." + fmt.ToLowerInvariant(), name.Trim('"'));
            if (fmt == "DOCX")
            {
                using var d = WordprocessingDocument.Open(new MemoryStream(bytes), false);
                var text = d.MainDocumentPart!.Document.Body!.InnerText;
                Assert.Contains("108", text); Assert.DoesNotContain("999", text);
            }
            if (fmt == "XLSX") using (var x = SpreadsheetDocument.Open(new MemoryStream(bytes), false)) Assert.True(x.WorkbookPart!.Workbook.Sheets!.Count() >= 5);
            if (fmt == "PDF") Assert.Equal("%PDF", Encoding.ASCII.GetString(bytes, 0, 4));
        }

        // Lỗi nhập, phạm vi, quyền
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/reports/preview", Req([ReportSections.General])))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/reports/preview",
            Req() with { PeriodType = "CUSTOM", Anchor = new DateOnly(2026, 9, 20), To = new DateOnly(2026, 9, 1) }))).StatusCode);
        var o = await User(fx.Seed.Outsider);
        Assert.Equal(HttpStatusCode.NotFound, (await o.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/reports/preview", Req()))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await o.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/reports/export", new ExportRequest(Req(), "PDF", null, null, null, null)))).StatusCode);
        var v = await User(fx.Seed.Viewer); // khách hàng được xem dự án → được lập báo cáo
        Assert.True((await v.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/reports/export", new ExportRequest(Req(), "XLSX", null, null, null, null)))).IsSuccessStatusCode);
    }

    // GD-v3 3.3 (hồ sơ giao diện v3 trang 32–34): trình tự ký Lập › Kiểm tra › Phê duyệt. «Tạo bản nháp» → Lập (DRAFT) → Gửi kiểm tra (PENDING)
    // → Kiểm tra (CHECKED, người khác người lập) → Phê duyệt (APPROVED, người khác người lập); trả lại có lý do; tệp chưa duyệt mang dấu BẢN NHÁP.
    [ClickHouseFact]
    public async Task BanNhap_Lap_KiemTra_PheDuyet_TraLaiCoLyDo()
    {
        await SetAdmin2(true);
        try
        {
            var v = await User(fx.Seed.Viewer);   // người lập: khách hàng được xem dự án
            var a = await User(fx.Seed.Admin);
            var a2 = await User(fx.Seed.Admin2);
            var p = fx.Seed.Project;
            var c = await v.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/reports/drafts", new ExportRequest(Req() with { Template = ReportTemplates.Thang }, "DOCX", "bao cao duyet", null, null, null)));
            Assert.Equal(HttpStatusCode.Created, c.StatusCode);
            var created = await c.Content.ReadFromJsonAsync<JsonElement>();
            var id = created.GetProperty("draftId").GetGuid();
            Assert.Equal("DRAFT", created.GetProperty("status").GetString()); // trạng thái Lập

            var list = await a.GetFromJsonAsync<JsonElement>($"/api/v1/projects/{p}/reports/drafts");
            Assert.Equal("DRAFT", list[0].GetProperty("status").GetString());
            Assert.False(list[0].GetProperty("canApprove").GetBoolean());
            Assert.Equal(0, list[0].GetProperty("step").GetInt32());
            var f = await a.GetAsync($"/api/v1/report-drafts/{id}/file");
            Assert.Equal(HttpStatusCode.OK, f.StatusCode);
            Assert.Contains("_BAN-NHAP", f.Content.Headers.ContentDisposition!.FileNameStar ?? f.Content.Headers.ContentDisposition.FileName);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/report-drafts/{id}/approve"))).StatusCode); // đang Lập
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/report-drafts/{id}/check"))).StatusCode);   // chưa gửi kiểm tra

            // Gửi kiểm tra → chưa kiểm tra thì chưa phê duyệt được
            Assert.Equal(HttpStatusCode.NoContent, (await v.SendAsync(W(HttpMethod.Post, $"/api/v1/report-drafts/{id}/submit"))).StatusCode);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/report-drafts/{id}/approve"))).StatusCode);
            // khách hàng không được kiểm tra / duyệt; trả lại phải có lý do
            Assert.Equal(HttpStatusCode.Forbidden, (await v.SendAsync(W(HttpMethod.Post, $"/api/v1/report-drafts/{id}/check"))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await v.SendAsync(W(HttpMethod.Post, $"/api/v1/report-drafts/{id}/approve"))).StatusCode);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/report-drafts/{id}/reject", new DraftReason(" ")))).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/report-drafts/{id}/reject", new DraftReason("Thiếu nhận xét mục 3")))).StatusCode);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/report-drafts/{id}/check"))).StatusCode); // đã trả lại
            Assert.Equal(HttpStatusCode.NoContent, (await v.SendAsync(W(HttpMethod.Post, $"/api/v1/report-drafts/{id}/resubmit"))).StatusCode); // tên cũ vẫn dùng được
            Assert.Equal(HttpStatusCode.NoContent, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/report-drafts/{id}/check"))).StatusCode);
            list = await a2.GetFromJsonAsync<JsonElement>($"/api/v1/projects/{p}/reports/drafts");
            Assert.Equal("CHECKED", list[0].GetProperty("status").GetString());
            Assert.Equal(fx.Seed.Admin.AccountId, list[0].GetProperty("checkedBy").GetGuid());
            Assert.True(list[0].GetProperty("canApprove").GetBoolean()); // 2 quản trị: người duyệt khác người lập là đủ
            Assert.Equal(HttpStatusCode.NoContent, (await a2.SendAsync(W(HttpMethod.Post, $"/api/v1/report-drafts/{id}/approve"))).StatusCode);
            var ok = await v.GetAsync($"/api/v1/report-drafts/{id}/file");
            Assert.DoesNotContain("_BAN-NHAP", ok.Content.Headers.ContentDisposition!.FileNameStar ?? ok.Content.Headers.ContentDisposition.FileName);

            // tạo và gửi kiểm tra ngay (?submit=true); tự lập – tự kiểm tra / tự duyệt bị chặn khi có ≥ 2 quản trị
            var c2 = await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/reports/drafts?submit=true", new ExportRequest(Req(), "PDF", null, null, null, null)));
            var d2 = await c2.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("PENDING", d2.GetProperty("status").GetString());
            var id2 = d2.GetProperty("draftId").GetGuid();
            var selfCheck = await a.SendAsync(W(HttpMethod.Post, $"/api/v1/report-drafts/{id2}/check"));
            Assert.Equal(HttpStatusCode.Forbidden, selfCheck.StatusCode);
            Assert.Contains("SEPARATION_OF_DUTIES", await selfCheck.Content.ReadAsStringAsync());
            Assert.Equal(HttpStatusCode.NoContent, (await a2.SendAsync(W(HttpMethod.Post, $"/api/v1/report-drafts/{id2}/check"))).StatusCode);
            var self = await a.SendAsync(W(HttpMethod.Post, $"/api/v1/report-drafts/{id2}/approve"));
            Assert.Equal(HttpStatusCode.Forbidden, self.StatusCode);
            Assert.Contains("SEPARATION_OF_DUTIES", await self.Content.ReadAsStringAsync());
        }
        finally { await SetAdmin2(false); }
    }

    // GD-v3 3.3: mẫu định kỳ tháng – tên mẫu, 5 mục theo hồ sơ, biểu đồ theo nhóm, khối ký Lập/Kiểm tra/Phê duyệt (Word sinh được)
    [ClickHouseFact]
    public async Task MauThang_NamMucTheoHoSo()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var templates = await a.GetFromJsonAsync<JsonElement>("/api/v1/reports/templates");
        Assert.Contains(templates.EnumerateArray(), t => t.GetProperty("code").GetString() == ReportTemplates.Thang);
        var r = Req([ReportSections.General, ReportSections.Comments, ReportSections.Summary, ReportSections.Charts, ReportSections.Alarms]) with { Template = ReportTemplates.Thang };
        var doc = await (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/reports/preview", r))).Content.ReadFromJsonAsync<JsonElement>(ReportEndpoints.Json);
        Assert.Equal("Báo cáo quan trắc định kỳ (tháng)", doc.GetProperty("templateTitle").GetString());
        Assert.Equal(["Thông tin chung", "Tóm tắt và kết luận", "Bảng giá trị theo cảm biến", "Biểu đồ theo nhóm", "Sự kiện vượt ngưỡng và xử lý"],
            doc.GetProperty("sections").EnumerateArray().Select(s => s.GetProperty("title").GetString()!).ToArray());
        Assert.True((await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/reports/export", new ExportRequest(r, "DOCX", null, null, null, null)))).IsSuccessStatusCode);
    }

    // GD-5 (hồ sơ giao diện v3 – 3.3): ngôn ngữ báo cáo – English / song ngữ; tệp Word sinh được, khung và nội dung theo ngôn ngữ đã chọn
    [ClickHouseFact]
    public async Task NgonNgu_TiengAnh_SongNgu()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var en = await (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/reports/preview", Req() with { Language = "EN" }))).Content.ReadFromJsonAsync<JsonElement>(ReportEndpoints.Json);
        Assert.Equal("Monitoring summary report", en.GetProperty("templateTitle").GetString());
        Assert.Equal("General information", en.GetProperty("sections")[0].GetProperty("title").GetString());
        Assert.StartsWith("Month 09/2026", en.GetProperty("period").GetProperty("label").GetString());
        var bi = await (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/reports/preview", Req() with { Language = "BI" }))).Content.ReadFromJsonAsync<JsonElement>(ReportEndpoints.Json);
        Assert.Equal("Báo cáo tổng hợp quan trắc / Monitoring summary report", bi.GetProperty("templateTitle").GetString());
        var vi = await (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/reports/preview", Req()))).Content.ReadFromJsonAsync<JsonElement>(ReportEndpoints.Json);
        Assert.Equal("Báo cáo tổng hợp quan trắc", vi.GetProperty("templateTitle").GetString()); // mặc định Tiếng Việt như cũ
        foreach (var fmt in new[] { "PDF", "DOCX", "XLSX" })
            Assert.True((await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/reports/export", new ExportRequest(Req() with { Language = "BI" }, fmt, null, null, null, null)))).IsSuccessStatusCode, fmt);
    }

    /// <summary>Quản trị thứ hai chỉ bật trong ca cần duyệt hai người (≥ 2 quản trị bật quy tắc tách nhiệm vụ) – như SetupApiTests.</summary>
    private async Task SetAdmin2(bool active)
    {
        using var scope = _api!.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var acc = await db.Accounts.SingleOrDefaultAsync(a => a.AccountId == fx.Seed.Admin2.AccountId);
        if (acc is null) { if (!active) return; db.Accounts.Add(fx.Seed.Admin2); }
        else acc.Status = active ? "active" : "disabled";
        await db.SaveChangesAsync();
    }
}
