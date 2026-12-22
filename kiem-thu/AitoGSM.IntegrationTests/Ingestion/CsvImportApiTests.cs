using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Domain.Access;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.IntegrationTests.Ingestion;

/// <summary>Nhập CSV trên web (Kiến trúc R01 tầng ⓪, 15/12/2026): xem trước → ghép → nhập qua cổng tiếp nhận chuẩn; nhập lại không trùng; phân quyền. Dữ liệu HƯ CẤU.</summary>
public sealed class CsvImportApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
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

    private const string Csv = "Thời gian;PZ_Hz\n01/12/2026 08:00;2500,5\n01/12/2026 08:05;2500,7\nsai;1\n";

    private static MultipartFormDataContent Form(string csv, string? mapping = null)
    {
        var f = new MultipartFormDataContent { { new ByteArrayContent(Encoding.UTF8.GetBytes(csv)), "file", "so-lieu.csv" } };
        if (mapping is not null) f.Add(new StringContent(mapping), "mapping");
        return f;
    }

    [PostgresFact]
    public async Task XemTruoc_Nhap_NhapLaiKhongTrung()
    {
        var c = await LoginAs(fx.Seed.Admin);
        // RS-07: form multipart gửi chéo trang (không có header X-Aito-Csrf) → từ chối, như mọi nhóm ghi khác
        c.DefaultRequestHeaders.Remove(UserAuth.CsrfHeader);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsync($"/api/v1/projects/{fx.Seed.Project}/import/csv/commit", Form(Csv, "{}"))).StatusCode);
        c.DefaultRequestHeaders.Add(UserAuth.CsrfHeader, "1");
        var pr = await c.PostAsync($"/api/v1/projects/{fx.Seed.Project}/import/csv/preview", Form(Csv));
        Assert.Equal(HttpStatusCode.OK, pr.StatusCode);
        var pv = JsonDocument.Parse(await pr.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("WIDE", pv.GetProperty("format").GetString());
        Assert.Equal(2, pv.GetProperty("rowCount").GetInt32());
        Assert.Equal(1, pv.GetProperty("errorCount").GetInt32());
        Assert.Contains(pv.GetProperty("targets").EnumerateArray(), t => t.GetProperty("measurementId").GetGuid() == fx.Seed.Measurement);

        var map = JsonSerializer.Serialize(new Dictionary<string, Guid> { ["1"] = fx.Seed.Measurement }, J);
        var r1 = await c.PostAsync($"/api/v1/projects/{fx.Seed.Project}/import/csv/commit", Form(Csv, map));
        Assert.Equal(HttpStatusCode.OK, r1.StatusCode);
        var res1 = JsonDocument.Parse(await r1.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(2, res1.GetProperty("accepted").GetInt32());
        // Kiến trúc R01 tầng ①: tệp gốc giữ nguyên bản theo SHA-256, tải lại đúng nội dung
        var sha = res1.GetProperty("sourceSha256").GetString()!;
        Assert.Equal(64, sha.Length);
        Assert.Equal(Csv, await c.GetStringAsync($"/api/v1/projects/{fx.Seed.Project}/source-files/{sha}"));
        Assert.Contains(JsonDocument.Parse(await c.GetStringAsync($"/api/v1/projects/{fx.Seed.Project}/source-files")).RootElement.EnumerateArray(),
            x => x.GetProperty("sha256").GetString() == sha && x.GetProperty("kind").GetString() == "CSV");

        long Count() { using var db = fx.CreateDb(); return db.IngestSamples.AsNoTracking().LongCount(s => s.MeasurementId == fx.Seed.Measurement && s.SourceSampleId.StartsWith("M|")); }
        var before = Count();
        var r2 = await c.PostAsync($"/api/v1/projects/{fx.Seed.Project}/import/csv/commit", Form(Csv, map));
        Assert.Equal(HttpStatusCode.OK, r2.StatusCode);
        Assert.Equal(before, Count()); // nhập lại cùng tệp: không thêm mẫu
    }

    [PostgresFact]
    public async Task PhanQuyen_KhachXem403_NgoaiDuAn404()
    {
        var v = await LoginAs(fx.Seed.Viewer);
        Assert.Equal(HttpStatusCode.Forbidden, (await v.PostAsync($"/api/v1/projects/{fx.Seed.Project}/import/csv/preview", Form(Csv))).StatusCode);
        var o = await LoginAs(fx.Seed.Outsider);
        Assert.Equal(HttpStatusCode.NotFound, (await o.PostAsync($"/api/v1/projects/{fx.Seed.Project}/import/csv/preview", Form(Csv))).StatusCode);
    }
}
