using System.IO.Compression;
using System.Text;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Domain.Access;
using AitoGSM.Infrastructure.Import;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.NhapTep;

/// <summary>
/// Nhập tệp số liệu trên web (Kiến trúc R01 tầng ⓪, chủ dự án 15/12/2026: "CSV tải dữ liệu trên web"): xem trước → ghép cột với cảm biến → nhập.
/// Trình duyệt nén gzip trước khi gửi (nginx giới hạn 16 MB/yêu cầu) – máy chủ nhận ra theo 2 byte đầu 1F 8B; sau giải nén tối đa 200 MB.
/// Quyền: AITOGY hoặc tài khoản có config:write của dự án.
/// </summary>
public static class CsvImportEndpoints
{
    public const long MaxUnzipped = 200L * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static IEndpointRouteBuilder MapCsvImportEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/projects/{projectId:guid}/import/csv").RequireAuthorization().RequireCsrfHeaderOnWrites(); // RS-07: form multipart chéo trang

        g.MapPost("/preview", async (HttpContext http, Guid projectId, [FromForm] IFormFile file, [FromForm] string? tz, [FromForm] string? dateOrder,
            AitoDbContext db, CsvImportService svc, CancellationToken ct) =>
        {
            if (await GuardAsync(http, projectId) is { } fail) return fail;
            var (text, err, raw) = await ReadAsync(file, ct);
            if (err is not null) return ApiProblem.Of(http, 422, "CSV_FILE", err);
            var zone = await ZoneAsync(db, projectId, tz, ct);
            var pv = await svc.PreviewAsync(projectId, text!, zone, Order(dateOrder), ct);
            var p = pv.Parsed;
            return Results.Ok(new
            {
                fileName = file.FileName, p.Format, delimiter = p.Delimiter == '\t' ? "TAB" : p.Delimiter.ToString(), decimalSeparator = p.DecimalSeparator.ToString(),
                p.DateOrder, timezone = zone.Id, p.Station, p.Signature, p.Header, p.TimeColumns,
                columns = p.Columns, sensors = p.Sensors, rowCount = p.Rows.Count, fromUtc = p.From, toUtc = p.To,
                sample = p.Rows.Take(10).Select(r => new { r.Line, timeUtc = r.Time.ToUniversalTime(), values = r.Values.ToDictionary(k => k.Key.ToString(System.Globalization.CultureInfo.InvariantCulture), k => k.Value), r.Sensor, r.Value, r.Unit }),
                errorCount = p.Errors.Count, errors = p.Errors.Take(50),
                targets = pv.Targets, suggested = pv.Suggested,
            });
        }).DisableAntiforgery();

        g.MapPost("/commit", async (HttpContext http, Guid projectId, [FromForm] IFormFile file, [FromForm] string? tz, [FromForm] string? dateOrder,
            [FromForm] string mapping, AitoDbContext db, CsvImportService svc, SourceFileStore store, CancellationToken ct) =>
        {
            if (await GuardAsync(http, projectId) is { } fail) return fail;
            Dictionary<string, Guid>? map;
            try { map = JsonSerializer.Deserialize<Dictionary<string, Guid>>(mapping, Json); }
            catch (JsonException) { return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Bảng ghép cột không hợp lệ."); }
            if (map is not { Count: > 0 }) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chưa ghép cột nào với cảm biến.");
            var (text, err, raw) = await ReadAsync(file, ct);
            if (err is not null) return ApiProblem.Of(http, 422, "CSV_FILE", err);
            var zone = await ZoneAsync(db, projectId, tz, ct);
            try
            {
                var r = await svc.CommitAsync(projectId, text!, zone, Order(dateOrder), map, http.User.AccountId().ToString(), ct);
                // Kiến trúc R01 tầng ①: giữ nguyên bản tệp đã nhập (truy nguồn)
                var sha = await store.SaveAsync(projectId, "CSV", file.FileName ?? "so-lieu.csv", "text/csv", raw!, http.User.AccountId().ToString(), ct);
                return Results.Ok(new { r.Readings, r.Accepted, r.Rejected, r.Batches, r.Problems, r.From, r.To, sourceSha256 = sha });
            }
            catch (InvalidOperationException ex) { return ApiProblem.Of(http, 422, "VALIDATION_ERROR", ex.Message); }
        }).DisableAntiforgery();
        return app;
    }

    private static async Task<IResult?> GuardAsync(HttpContext http, Guid projectId)
    {
        var scope = await http.ScopeAsync();
        if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
        return scope.IsAitogy || scope.Has(projectId, Capabilities.ConfigWrite) ? null
            : ApiProblem.Of(http, 403, "FORBIDDEN", "Chỉ AITOGY hoặc người quản trị dự án được nhập số liệu.");
    }

    private static string? Order(string? o) => o?.ToUpperInvariant() is "DMY" or "MDY" or "YMD" ? o.ToUpperInvariant() : null;

    private static async Task<TimeZoneInfo> ZoneAsync(AitoDbContext db, Guid projectId, string? tz, CancellationToken ct)
    {
        foreach (var id in new[] { tz, await db.Projects.AsNoTracking().Where(p => p.ProjectId == projectId).Select(p => p.Timezone).FirstOrDefaultAsync(ct), "Asia/Ho_Chi_Minh" })
            if (!string.IsNullOrWhiteSpace(id) && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var z)) return z;
        return TimeZoneInfo.Utc;
    }

    /// <summary>Đọc tệp (gzip tự nhận), UTF-8; không phải UTF-8 hợp lệ → Windows-1258 (Excel tiếng Việt cũ).</summary>
    private static async Task<(string? Text, string? Error, byte[]? Bytes)> ReadAsync(IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0) return (null, "Chưa chọn tệp.", null);
        await using var raw = file.OpenReadStream();
        using var ms = new MemoryStream();
        var head = new byte[2];
        var n = await raw.ReadAsync(head, ct);
        Stream src = raw;
        var gz = n == 2 && head[0] == 0x1F && head[1] == 0x8B;
        var prefix = new MemoryStream(head, 0, n);
        Stream joined = new ConcatStream(prefix, raw);
        if (gz) src = new GZipStream(joined, CompressionMode.Decompress); else src = joined;
        var buf = new byte[81920];
        int read;
        while ((read = await src.ReadAsync(buf, ct)) > 0)
        {
            ms.Write(buf, 0, read);
            if (ms.Length > MaxUnzipped) return (null, "Tệp quá lớn (tối đa 200 MB sau giải nén) – tách tệp theo năm.", null);
        }
        var bytes = ms.ToArray();
        try { return (new UTF8Encoding(false, true).GetString(bytes), null, bytes); }
        catch (DecoderFallbackException)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return (Encoding.GetEncoding(1258).GetString(bytes), null, bytes);
        }
    }

    /// <summary>Nối 2 byte đã đọc thử với phần còn lại của luồng.</summary>
    private sealed class ConcatStream(Stream a, Stream b) : Stream
    {
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException(); public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) { var r = a.Read(buffer, offset, count); return r > 0 ? r : b.Read(buffer, offset, count); }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) { var r = await a.ReadAsync(buffer, ct); return r > 0 ? r : await b.ReadAsync(buffer, ct); }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
