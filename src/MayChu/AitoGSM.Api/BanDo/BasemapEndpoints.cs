using System.Text.RegularExpressions;
using AitoGSM.Api.Access;
using Microsoft.Net.Http.Headers;

namespace AitoGSM.Api.BanDo;

/// <summary>
/// Bản đồ nền tự lưu (QĐ-GIS-01, lớp L01): một tệp PMTiles OSM cắt vùng Việt Nam + Lào, phông chữ (glyph PBF) và sprite
/// đặt trong thư mục <c>Gis:BanDoNen:ThuMuc</c> trên máy chủ. Không gọi máy chủ tile cộng đồng; trình duyệt chỉ nói chuyện với
/// cùng tên miền (CSP connect-src 'self'). Bản đồ nền là dữ liệu chung, không thuộc dự án nào → chỉ cần đăng nhập
/// (GISR05-SRS-003/004 áp cho dữ liệu dự án qua <see cref="GisEndpoints"/>). Đọc theo đoạn (HTTP Range) để PMTiles chỉ tải
/// phần cần thiết. Cache-Control private – không cho bộ đệm dùng chung giữ (GISR05-ICD-008).
/// </summary>
public static partial class BasemapEndpoints
{
    private const string TilesFile = "vn-lao.pmtiles";
    /// <summary>GD-v3 2.2 (nút Nền bản đồ – «ảnh vệ tinh»): ảnh vệ tinh / ảnh trực giao dạng PMTiles raster TỰ LƯU cùng thư mục, chỉ khi đơn vị vận hành
    /// có nguồn được phép dùng (giấy phép). Không có tệp → không có lựa chọn ảnh vệ tinh (không gọi máy chủ tile bên ngoài – QĐ-GIS-01, CSP 'self').</summary>
    private const string SatelliteFile = "ve-tinh.pmtiles";
    private const string CacheHeader = "private, max-age=86400";
    public const string Attribution = "© OpenStreetMap contributors (ODbL) – bản đồ nền tự lưu";

    [GeneratedRegex(@"^[A-Za-z0-9 _\-]{1,64}(,[A-Za-z0-9 _\-]{1,64}){0,3}$")]
    private static partial Regex FontStackRx();

    [GeneratedRegex(@"^\d{1,5}-\d{1,5}$")]
    private static partial Regex GlyphRangeRx();

    [GeneratedRegex(@"^[a-z0-9_\-]{1,40}(@2x)?\.(json|png)$")]
    private static partial Regex SpriteRx();

    public static string Root(IConfiguration cfg) => Path.GetFullPath(cfg["Gis:BanDoNen:ThuMuc"] ?? "/var/lib/aitomonitoring/ban-do-nen");

    public static FileInfo TilesInfo(IConfiguration cfg) => new(Path.Combine(Root(cfg), TilesFile));
    public static FileInfo SatelliteInfo(IConfiguration cfg) => new(Path.Combine(Root(cfg), SatelliteFile));

    public static IEndpointRouteBuilder MapBasemapEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/map/basemap").RequireAuthorization();

        g.MapGet("", (IConfiguration cfg) =>
        {
            var root = Root(cfg);
            var tiles = TilesInfo(cfg);
            var fonts = Directory.Exists(Path.Combine(root, "fonts"));
            var sprite = File.Exists(Path.Combine(root, "sprites", "light.json"));
            var sat = SatelliteInfo(cfg);
            return Results.Ok(new
            {
                available = tiles.Exists,
                tilesUrl = tiles.Exists ? "/api/v1/map/basemap/" + TilesFile : null,
                glyphsUrl = fonts ? "/api/v1/map/basemap/fonts/{fontstack}/{range}.pbf" : null,
                spriteUrl = sprite ? "/api/v1/map/basemap/sprites/light" : null,
                sizeBytes = tiles.Exists ? tiles.Length : (long?)null,
                updatedAt = tiles.Exists ? new DateTimeOffset(tiles.LastWriteTimeUtc, TimeSpan.Zero) : (DateTimeOffset?)null,
                attribution = Attribution,
                satelliteUrl = sat.Exists ? "/api/v1/map/basemap/" + SatelliteFile : null,
                satelliteAttribution = sat.Exists ? cfg["Gis:BanDoNen:VeTinhGhiCong"] ?? "Ảnh vệ tinh tự lưu" : null,
                note = tiles.Exists ? null : "Chưa cài tệp bản đồ nền tự lưu trên máy chủ (QĐ-GIS-01) – bản đồ vẫn hiển thị điểm đã định vị trên nền trống",
            });
        });

        g.MapGet("/" + TilesFile, (HttpContext http, IConfiguration cfg) =>
        {
            var f = TilesInfo(cfg);
            return f.Exists ? Serve(http, f, "application/vnd.pmtiles") : ApiProblem.NotFound(http);
        });

        g.MapGet("/" + SatelliteFile, (HttpContext http, IConfiguration cfg) =>
        {
            var f = SatelliteInfo(cfg);
            return f.Exists ? Serve(http, f, "application/vnd.pmtiles") : ApiProblem.NotFound(http);
        });

        g.MapGet("/fonts/{fontstack}/{range}.pbf", (HttpContext http, string fontstack, string range, IConfiguration cfg) =>
        {
            if (!FontStackRx().IsMatch(fontstack) || !GlyphRangeRx().IsMatch(range)) return ApiProblem.NotFound(http);
            // MapLibre gửi danh sách phông "A,B"; dùng phông đầu tiên có tệp.
            foreach (var font in fontstack.Split(','))
            {
                if (Inside(Root(cfg), Path.Combine("fonts", font.Trim(), range + ".pbf")) is { Exists: true } f)
                    return Serve(http, f, "application/x-protobuf");
            }
            return ApiProblem.NotFound(http);
        });

        g.MapGet("/sprites/{name}", (HttpContext http, string name, IConfiguration cfg) =>
            SpriteRx().IsMatch(name) && Inside(Root(cfg), Path.Combine("sprites", name)) is { Exists: true } f
                ? Serve(http, f, name.EndsWith(".json", StringComparison.Ordinal) ? "application/json" : "image/png")
                : ApiProblem.NotFound(http));

        return app;
    }

    /// <summary>Chỉ trả tệp nằm trong thư mục gốc (chặn ../ dù regex đã lọc).</summary>
    private static FileInfo? Inside(string root, string relative)
    {
        var full = Path.GetFullPath(Path.Combine(root, relative));
        var prefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        return full.StartsWith(prefix, StringComparison.Ordinal) ? new FileInfo(full) : null;
    }

    private static IResult Serve(HttpContext http, FileInfo f, string contentType)
    {
        http.Response.Headers.CacheControl = CacheHeader;
        var etag = new EntityTagHeaderValue($"\"{f.Length:x}-{f.LastWriteTimeUtc.Ticks:x}\"");
        return Results.File(f.FullName, contentType, lastModified: new DateTimeOffset(f.LastWriteTimeUtc, TimeSpan.Zero), entityTag: etag, enableRangeProcessing: true);
    }
}
