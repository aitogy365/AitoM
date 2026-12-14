using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AitoMonitoring.IntegrationTests.BanDo;

/// <summary>
/// GIS-W2 – bản đồ nền tự lưu (QĐ-GIS-01, L01): cần đăng nhập, đọc theo đoạn (Range) cho PMTiles, Cache-Control private,
/// chặn đường dẫn thoát thư mục. Tệp PMTiles ở đây là byte HƯ CẤU (không phải bản đồ thật) – chỉ kiểm cơ chế phục vụ.
/// </summary>
public sealed class BasemapApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private async Task<HttpClient> Login(AitoApiFactory f, Account a)
    {
        var c = f.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        var r = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new LoginRequest(a.Email, SeedData.Password)) };
        r.Headers.Add(UserAuth.CsrfHeader, "1");
        Assert.Equal(HttpStatusCode.NoContent, (await c.SendAsync(r)).StatusCode);
        return c;
    }

    [PostgresFact]
    public async Task BanDoNen_TuLuu_DocTheoDoan_CanDangNhap_ChanThoatThuMuc()
    {
        var root = Path.Combine(Path.GetTempPath(), "aito-ban-do-nen-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(root);
        try
        {
            await using var f = new AitoApiFactory(fx.ConnectionString, new Dictionary<string, string> { ["Gis:BanDoNen:ThuMuc"] = root });

            // Chưa đăng nhập → 401, kể cả tệp tile
            var anon = f.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/v1/map/basemap")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/v1/map/basemap/vn-lao.pmtiles")).StatusCode);

            var v = await Login(f, fx.Seed.Viewer);

            // Chưa cài tệp: báo rõ, không giả có nền; L01 không khả dụng
            var info = await v.GetFromJsonAsync<JsonElement>("/api/v1/map/basemap");
            Assert.False(info.GetProperty("available").GetBoolean());
            Assert.Equal(JsonValueKind.Null, info.GetProperty("tilesUrl").ValueKind);
            Assert.Equal(HttpStatusCode.NotFound, (await v.GetAsync("/api/v1/map/basemap/vn-lao.pmtiles")).StatusCode);
            var layers = await v.GetFromJsonAsync<JsonElement>($"/api/v1/projects/{fx.Seed.Project}/map/layers");
            Assert.False(layers.GetProperty("layers").EnumerateArray().Single(l => l.GetProperty("layerId").GetString() == "L01").GetProperty("available").GetBoolean());

            // Cài tệp HƯ CẤU
            var bytes = Enumerable.Range(0, 1000).Select(i => (byte)(i % 251)).ToArray();
            await File.WriteAllBytesAsync(Path.Combine(root, "vn-lao.pmtiles"), bytes);
            Directory.CreateDirectory(Path.Combine(root, "fonts", "Noto Sans Regular"));
            await File.WriteAllBytesAsync(Path.Combine(root, "fonts", "Noto Sans Regular", "0-255.pbf"), [1, 2, 3]);
            await File.WriteAllTextAsync(Path.Combine(Path.GetDirectoryName(root)!, "bi-mat-ngoai-thu-muc.txt"), "khong duoc doc");

            info = await v.GetFromJsonAsync<JsonElement>("/api/v1/map/basemap");
            Assert.True(info.GetProperty("available").GetBoolean());
            Assert.Equal("/api/v1/map/basemap/vn-lao.pmtiles", info.GetProperty("tilesUrl").GetString());
            Assert.Equal(1000, info.GetProperty("sizeBytes").GetInt64());
            Assert.NotEqual(JsonValueKind.Null, info.GetProperty("glyphsUrl").ValueKind);
            Assert.Equal(JsonValueKind.Null, info.GetProperty("spriteUrl").ValueKind);

            // Range: PMTiles chỉ đọc đoạn cần
            var req = new HttpRequestMessage(HttpMethod.Get, "/api/v1/map/basemap/vn-lao.pmtiles");
            req.Headers.Range = new RangeHeaderValue(100, 109);
            var part = await v.SendAsync(req);
            Assert.Equal(HttpStatusCode.PartialContent, part.StatusCode);
            Assert.Equal(bytes[100..110], await part.Content.ReadAsByteArrayAsync());
            Assert.True(part.Headers.CacheControl is { Private: true, Public: false, MaxAge.TotalSeconds: 86400 }, part.Headers.CacheControl?.ToString());
            Assert.NotNull(part.Headers.ETag);

            // Phông: danh sách "A,B" → dùng phông đầu tiên có tệp
            var glyph = await v.GetAsync("/api/v1/map/basemap/fonts/Noto%20Sans%20Regular,Noto%20Sans%20Italic/0-255.pbf");
            Assert.Equal(HttpStatusCode.OK, glyph.StatusCode);
            Assert.Equal([1, 2, 3], await glyph.Content.ReadAsByteArrayAsync());
            Assert.Equal(HttpStatusCode.NotFound, (await v.GetAsync("/api/v1/map/basemap/fonts/Noto%20Sans%20Bold/0-255.pbf")).StatusCode);

            // Thoát thư mục / tên lạ → 404
            foreach (var bad in new[]
            {
                "/api/v1/map/basemap/fonts/..%2F..%2Fbi-mat-ngoai-thu-muc.txt/0-255.pbf",
                "/api/v1/map/basemap/fonts/Noto%20Sans%20Regular/..%2F0-255.pbf",
                "/api/v1/map/basemap/sprites/..%2Fvn-lao.pmtiles",
                "/api/v1/map/basemap/sprites/light.svg",
            })
                Assert.Equal(HttpStatusCode.NotFound, (await v.GetAsync(bad)).StatusCode);

            layers = await v.GetFromJsonAsync<JsonElement>($"/api/v1/projects/{fx.Seed.Project}/map/layers");
            Assert.True(layers.GetProperty("layers").EnumerateArray().Single(l => l.GetProperty("layerId").GetString() == "L01").GetProperty("available").GetBoolean());
        }
        finally
        {
            // Chỉ xóa đúng thư mục tạm do ca này tạo (tên có tiền tố cố định + GUID) và tệp mồi đã biết tên.
            if (Path.GetFileName(root).StartsWith("aito-ban-do-nen-", StringComparison.Ordinal)) Directory.Delete(root, recursive: true);
            File.Delete(Path.Combine(Path.GetDirectoryName(root)!, "bi-mat-ngoai-thu-muc.txt"));
        }
    }
}
