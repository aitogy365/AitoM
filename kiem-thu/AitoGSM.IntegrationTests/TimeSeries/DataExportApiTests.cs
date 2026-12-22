using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using AitoGSM.Api.Access;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.TimeSeries;
using AitoGSM.IntegrationTests.Infrastructure;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AitoGSM.IntegrationTests.TimeSeries;

/// <summary>
/// GD-5 (hồ sơ giao diện v3 – 3.2, 37–47): ngăn Xuất dữ liệu – Excel mỗi cảm biến một trang, CSV dấu chấm thập phân, múi giờ ghi ở đầu tệp,
/// ghi nhật ký người xuất. PostgreSQL + ClickHouse THẬT.
/// </summary>
public sealed class DataExportApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>, IAsyncLifetime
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
            ["TimeSeries:ExportWindowRows"] = "2", // QM-12: cửa sổ rất nhỏ để kiểm việc ghi luồng qua nhiều cửa sổ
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
        var r = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new LoginRequest(a.Email, SeedData.Password)) };
        r.Headers.Add(UserAuth.CsrfHeader, "1");
        Assert.Equal(HttpStatusCode.NoContent, (await c.SendAsync(r)).StatusCode);
        return c;
    }

    private async Task Ingest(DateTimeOffset at, double hz)
    {
        var c = _api!.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", fx.Seed.Token);
        var body = $$"""
        {"schemaVersion":"1.0.0","batchId":"{{Guid.NewGuid()}}","sourceIdentityId":"{{fx.Seed.Identity}}","projectId":"{{fx.Seed.Project}}","sentAt":"{{DateTimeOffset.UtcNow:yyyy-MM-ddTHH:mm:ss.fffZ}}","readings":[
          {"sourceSampleId":"gd5-{{Guid.NewGuid():N}}","signalSourceId":"{{fx.Seed.Source}}","measurementId":"{{fx.Seed.Measurement}}","measuredAt":"{{at:yyyy-MM-ddTHH:mm:ss.fffZ}}","rawValue":{"kind":"number","number":{{hz.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}}},"sourceUnit":"Hz","sourceTimestampQuality":"SOURCE_CLOCK"}]}
        """;
        Assert.Equal(HttpStatusCode.Accepted, (await c.PostAsync("/api/v1/ingestion/batches", new StringContent(body, Encoding.UTF8, "application/json"))).StatusCode);
    }

    /// <summary>TL-25: gọi lại tới khi CSV chứa MỌI giá trị mong đợi (số đo vào kho không đồng thời) – tối đa 40 s. Giữ BOM (GetString thay vì ReadAsString).</summary>
    private static async Task<string> WaitAllAsync(HttpClient c, string url, params string[] expected)
    {
        var csv = "";
        for (var i = 0; i < 80; i++)
        {
            var x = await c.GetAsync(url);
            csv = Encoding.UTF8.GetString(await x.Content.ReadAsByteArrayAsync());
            if (x.IsSuccessStatusCode && expected.All(csv.Contains)) return csv;
            await Task.Delay(500);
        }
        return csv;
    }

    [ClickHouseFact]
    public async Task XuatExcel_MoiCamBienMotTrang_CSVDauCham_GhiNhatKy()
    {
        var a = await User(fx.Seed.Admin);
        var t0 = DateTimeOffset.UtcNow.AddMinutes(-30);
        await Ingest(t0, 2521.43); await Ingest(t0.AddMinutes(10), 2522.5);
        var url = $"/api/v1/projects/{fx.Seed.Project}/data/export?ids={fx.Seed.Measurement}&from={Uri.EscapeDataString(t0.AddMinutes(-5).ToString("O"))}&to={Uri.EscapeDataString(DateTimeOffset.UtcNow.AddMinutes(1).ToString("O"))}";
        // TL-25: chờ ĐỦ CẢ HAI số đo vào kho (bản cũ dừng khi thấy số đầu → Excel lúc 6 dòng, lúc 5 dòng – CI chập chờn)
        var csv = await WaitAllAsync(a, url + "&format=csv", "2521.43", "2522.5");
        Assert.Contains("# AitoGSM", csv);
        Assert.Contains("Asia/Ho_Chi_Minh", csv);          // múi giờ ghi rõ ở đầu tệp
        Assert.Contains("2521.43", csv);                     // CSV luôn dấu chấm
        Assert.DoesNotContain("2521,43", csv);

        var xl = await a.GetAsync(url + "&format=xlsx&tz=Asia/Ho_Chi_Minh");
        Assert.Equal(HttpStatusCode.OK, xl.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", xl.Content.Headers.ContentType!.MediaType);
        using (var doc = SpreadsheetDocument.Open(new MemoryStream(await xl.Content.ReadAsByteArrayAsync()), false))
        {
            var sheets = doc.WorkbookPart!.Workbook.Sheets!.Elements<Sheet>().ToList();
            Assert.Single(sheets); // mỗi cảm biến một trang
            var ws = (WorksheetPart)doc.WorkbookPart.GetPartById(sheets[0].Id!);
            Assert.Equal(3 + 1 + 2, ws.Worksheet.Descendants<Row>().Count()); // 3 dòng thông tin + tiêu đề + 2 số đo
        }
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.GetAsync(url + "&format=pdf")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.GetAsync(url + "&tz=Sao/Hoa")).StatusCode);

        using var scope = _api!.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        Assert.True(await db.AuditEvents.CountAsync(l => l.Action == "data.export" && l.ProjectId == fx.Seed.Project) >= 2); // ghi nhật ký người xuất
    }

    [ClickHouseFact] // QM-12: ghi theo luồng qua nhiều cửa sổ thời gian – đủ dòng, đúng thứ tự cũ → mới, số dòng ở đầu tệp khớp, Excel cùng nội dung
    public async Task XuatTheoLuong_NhieuCuaSo_DuDong_DungThuTu()
    {
        var a = await User(fx.Seed.Admin);
        var t0 = DateTimeOffset.UtcNow.AddHours(-3);
        var values = Enumerable.Range(0, 7).Select(i => 3100.25 + i).ToList();
        for (var i = 0; i < values.Count; i++) await Ingest(t0.AddMinutes(i * 7), values[i]);
        var url = $"/api/v1/projects/{fx.Seed.Project}/data/export?ids={fx.Seed.Measurement}&from={Uri.EscapeDataString(t0.AddMinutes(-1).ToString("O"))}&to={Uri.EscapeDataString(t0.AddMinutes(60).ToString("O"))}";
        var csv = await WaitAllAsync(a, url + "&format=csv", [.. values.Select(v => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture))]); // TL-25: chờ đủ 7 số
        var lines = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r')).ToList();
        var data = lines.Where(l => !l.StartsWith('#') && !l.StartsWith("﻿#") && !l.StartsWith("sensor,")).ToList();
        Assert.Equal(7, data.Count);
        for (var i = 0; i < values.Count; i++) Assert.Contains(values[i].ToString("R", System.Globalization.CultureInfo.InvariantCulture), data[i]); // cũ → mới
        Assert.Contains(lines, l => l.StartsWith("# Xuất lúc", StringComparison.Ordinal) && l.Contains("· 7 dòng"));
        Assert.StartsWith("﻿", csv); // vẫn có BOM UTF-8 như trước

        var xl = await a.GetAsync(url + "&format=xlsx");
        Assert.Equal(HttpStatusCode.OK, xl.StatusCode);
        using var doc = SpreadsheetDocument.Open(new MemoryStream(await xl.Content.ReadAsByteArrayAsync()), false);
        var sheet = doc.WorkbookPart!.Workbook.Sheets!.Elements<Sheet>().Single();
        var rows = ((WorksheetPart)doc.WorkbookPart.GetPartById(sheet.Id!)).Worksheet.Descendants<Row>().ToList();
        Assert.Equal(3 + 1 + 7, rows.Count);
    }
}
