using System.Net;
using System.Text;
using AitoGSM.Infrastructure.TimeSeries;

namespace AitoGSM.UnitTests.TimeSeries;

/// <summary>ClickHouse giả qua HTTP: ghi lại câu SQL + tham số mỗi lần gọi, trả nội dung định sẵn (không cần máy chủ thật).</summary>
public sealed class FakeClickHouse : HttpMessageHandler
{
    public List<(string Sql, string Query)> Calls { get; } = [];
    public Func<string, string> Respond { get; set; } = _ => "";

    public ClickHouseClient Client() => new(new HttpClient(this), new ClickHouseOptions { Url = "http://ch.gia:8123", Database = "aito" });

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        var query = Uri.UnescapeDataString(request.RequestUri!.Query);
        // INSERT gửi câu lệnh trong tham số query=…, dữ liệu trong thân; truy vấn đọc gửi câu lệnh trong thân
        var qi = query.IndexOf("query=", StringComparison.Ordinal);
        var sql = qi >= 0 ? query[(qi + 6)..] : body;
        Calls.Add((sql, query));
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Respond(sql), Encoding.UTF8) };
    }
}
