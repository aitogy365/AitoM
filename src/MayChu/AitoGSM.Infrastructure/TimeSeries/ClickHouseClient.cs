using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace AitoGSM.Infrastructure.TimeSeries;

public sealed class ClickHouseOptions
{
    /// <summary>vd. http://127.0.0.1:8123 – chỉ nội bộ (OI-24). Rỗng → tắt đường ClickHouse.</summary>
    public string? Url { get; set; }
    public string Database { get; set; } = "aitomonitoring";
    public string User { get; set; } = "default";
    /// <summary>Lấy từ biến môi trường ClickHouse__Password – không ghi vào kho mã.</summary>
    public string? Password { get; set; }
    public bool Enabled => !string.IsNullOrWhiteSpace(Url);
}

/// <summary>Lỗi ClickHouse không sẵn sàng / từ chối – để worker thử lại.</summary>
public sealed class ClickHouseException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Truy cập ClickHouse qua giao diện HTTP chuẩn (không thêm thư viện ngoài). Thông tin đăng nhập gửi bằng header
/// X-ClickHouse-User/Key, không đặt trong URL (tránh lộ trong log).
/// </summary>
public sealed class ClickHouseClient(HttpClient http, ClickHouseOptions options)
{
    public string Database => options.Database;

    public async Task ExecuteAsync(string sql, CancellationToken ct, IReadOnlyDictionary<string, string>? settings = null, string? body = null)
    {
        using var req = Request(sql, settings, body);
        await SendAsync(req, ct);
    }

    /// <summary>
    /// Lệnh cấp máy chủ (CREATE/DROP DATABASE) – KHÔNG gửi tham số database, vì CSDL có thể chưa tồn tại
    /// (lỗi phát hiện trên CI 23/11/2026: ClickHouse trả 404 UNKNOWN_DATABASE).
    /// </summary>
    public async Task ExecuteServerAsync(string sql, CancellationToken ct)
    {
        using var req = Request(sql, null, null, withDatabase: false);
        await SendAsync(req, ct);
    }

    public async Task<long> ScalarLongAsync(string sql, CancellationToken ct)
    {
        using var req = Request(sql, null, null);
        var text = (await SendAsync(req, ct)).Trim();
        return long.Parse(text.Length == 0 ? "0" : text, CultureInfo.InvariantCulture);
    }

    public async Task<IReadOnlyList<string>> ColumnAsync(string sql, CancellationToken ct)
    {
        using var req = Request(sql, null, null);
        return (await SendAsync(req, ct)).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    /// <summary>Truy vấn đọc có tham số (param_x → {x:Type} trong SQL) – không ghép chuỗi giá trị vào SQL. Chế độ readonly=2 (chỉ đọc, vẫn đặt được giới hạn thời gian).</summary>
    public async Task<string> QueryAsync(string sql, IReadOnlyDictionary<string, string> parameters, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(options.Url)) throw new ClickHouseException("ClickHouse chưa được cấu hình.");
        var settings = new Dictionary<string, string>(parameters) { ["readonly"] = "2", ["max_execution_time"] = "20", ["date_time_output_format"] = "iso" };
        using var req = Request(sql, settings, null);
        return await SendAsync(req, ct);
    }

    /// <summary>
    /// QM-12: truy vấn đọc như <see cref="QueryAsync"/> nhưng đọc phản hồi THEO LUỒNG (ResponseHeadersRead + ReadAsStreamAsync), trả từng dòng
    /// JSONEachRow đã giải mã – không giữ cả chuỗi phản hồi (trước: ReadAsString rồi Split = nhân đôi bộ nhớ). ClickHouse báo lỗi giữa chừng
    /// (vd. vượt giới hạn RAM sau khi đã gửi một phần) bằng dòng «Code: …» hoặc JSON hỏng → <see cref="ClickHouseException"/>.
    /// </summary>
    public async IAsyncEnumerable<T> QueryRowsAsync<T>(string sql, IReadOnlyDictionary<string, string> parameters,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct, JsonSerializerOptions? json = null)
    {
        if (string.IsNullOrWhiteSpace(options.Url)) throw new ClickHouseException("ClickHouse chưa được cấu hình.");
        var settings = new Dictionary<string, string>(parameters) { ["readonly"] = "2", ["max_execution_time"] = "20", ["date_time_output_format"] = "iso" };
        using var req = Request(sql, settings, null);
        HttpResponseMessage resp;
        try { resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        { throw new ClickHouseException("ClickHouse không sẵn sàng.", ex); }
        using (resp)
        {
            if (!resp.IsSuccessStatusCode)
                throw new ClickHouseException($"ClickHouse trả {(int)resp.StatusCode}: {Truncate(await resp.Content.ReadAsStringAsync(ct))}");
            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            while (true)
            {
                string? line;
                try { line = await reader.ReadLineAsync(ct); }
                catch (Exception ex) when (ex is IOException or HttpRequestException) { throw new ClickHouseException("ClickHouse ngắt luồng giữa chừng.", ex); }
                if (line is null) yield break;
                if (line.Length == 0) continue;
                if (!line.StartsWith('{'))
                    throw new ClickHouseException($"ClickHouse lỗi giữa chừng: {Truncate(line)}");
                T row;
                try { row = JsonSerializer.Deserialize<T>(line, json)!; }
                catch (JsonException ex) { throw new ClickHouseException($"ClickHouse trả dòng hỏng: {Truncate(line)}", ex); }
                yield return row;
            }
        }
    }

    /// <summary>INSERT … FORMAT JSONEachRow với mã chống trùng chèn (insert_deduplication_token).</summary>
    public Task InsertJsonEachRowAsync(string table, IEnumerable<object> rows, string dedupToken, CancellationToken ct)
    {
        var sb = new StringBuilder();
        foreach (var r in rows) sb.Append(JsonSerializer.Serialize(r)).Append('\n');
        return ExecuteAsync($"INSERT INTO {options.Database}.{table} FORMAT JSONEachRow", ct,
            new Dictionary<string, string>
            {
                ["insert_deduplication_token"] = dedupToken,
                ["date_time_input_format"] = "best_effort",
                ["input_format_skip_unknown_fields"] = "0",
            }, sb.ToString());
    }

    private HttpRequestMessage Request(string sql, IReadOnlyDictionary<string, string>? settings, string? body, bool withDatabase = true)
    {
        var qs = new StringBuilder("?");
        if (withDatabase) qs.Append("database=").Append(Uri.EscapeDataString(options.Database));
        if (settings is not null)
            foreach (var (k, v) in settings) qs.Append(qs.Length > 1 ? "&" : "").Append(k).Append('=').Append(Uri.EscapeDataString(v));
        HttpRequestMessage req;
        if (body is null)
        {
            req = new HttpRequestMessage(HttpMethod.Post, options.Url!.TrimEnd('/') + "/" + qs) { Content = new StringContent(sql, Encoding.UTF8) };
        }
        else
        {
            qs.Append(qs.Length > 1 ? "&" : "").Append("query=").Append(Uri.EscapeDataString(sql));
            req = new HttpRequestMessage(HttpMethod.Post, options.Url!.TrimEnd('/') + "/" + qs) { Content = new StringContent(body, Encoding.UTF8) };
        }
        req.Content.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        req.Headers.Add("X-ClickHouse-User", options.User);
        if (!string.IsNullOrEmpty(options.Password)) req.Headers.Add("X-ClickHouse-Key", options.Password);
        return req;
    }

    private async Task<string> SendAsync(HttpRequestMessage req, CancellationToken ct)
    {
        HttpResponseMessage resp;
        try { resp = await http.SendAsync(req, ct); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        { throw new ClickHouseException("ClickHouse không sẵn sàng.", ex); }
        using (resp)
        {
            var text = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
                throw new ClickHouseException($"ClickHouse trả {(int)resp.StatusCode}: {Truncate(text)}");
            return text;
        }
    }

    private static string Truncate(string s) => s.Length <= 400 ? s : s[..400];
}
