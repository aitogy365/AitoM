using System.Net;
using System.Text;
using AitoGSM.Infrastructure.TimeSeries;

namespace AitoGSM.UnitTests.TimeSeries;

/// <summary>ClickHouse giả qua HTTP: ghi lại câu SQL + tham số mỗi lần gọi, trả nội dung định sẵn (không cần máy chủ thật).</summary>
public sealed class FakeClickHouse : HttpMessageHandler
{
    public List<(string Sql, string Query)> Calls { get; } = [];
    public Func<string, string> Respond { get; set; } = _ => "";
    /// <summary>QM-12: trả thân phản hồi dạng luồng (đo được đã đọc bao nhiêu byte).</summary>
    public Func<string, Stream>? RespondStream { get; set; }

    public ClickHouseClient Client() => new(new HttpClient(this), new ClickHouseOptions { Url = "http://ch.gia:8123", Database = "aito" });

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        var query = Uri.UnescapeDataString(request.RequestUri!.Query);
        // INSERT gửi câu lệnh trong tham số query=…, dữ liệu trong thân; truy vấn đọc gửi câu lệnh trong thân
        var qi = query.IndexOf("query=", StringComparison.Ordinal);
        var sql = qi >= 0 ? query[(qi + 6)..] : body;
        Calls.Add((sql, query));
        HttpContent content = RespondStream is { } rs ? new StreamContent(rs(sql)) : new StringContent(Respond(sql), Encoding.UTF8);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }
}

/// <summary>Luồng sinh dòng dần dần (không có sẵn trong bộ nhớ), đếm số byte đã bị đọc.</summary>
public sealed class LazyLineStream(int lines, Func<int, string> line) : Stream
{
    private int _next;
    private byte[] _buf = [];
    private int _pos;
    public long BytesRead { get; private set; }
    public override int Read(byte[] buffer, int offset, int count)
    {
        if (_pos >= _buf.Length)
        {
            if (_next >= lines) return 0;
            _buf = Encoding.UTF8.GetBytes(line(_next++) + "\n"); _pos = 0;
        }
        var n = Math.Min(count, _buf.Length - _pos);
        Array.Copy(_buf, _pos, buffer, offset, n);
        _pos += n; BytesRead += n;
        return n;
    }
    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => BytesRead; set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}

/// <summary>Luồng chỉ ghi, không tua được – như thân phản hồi HTTP.</summary>
public sealed class WriteOnlyStream(Stream inner) : Stream
{
    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => inner.Position; set => throw new NotSupportedException(); }
    public override void Flush() => inner.Flush();
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);
}
