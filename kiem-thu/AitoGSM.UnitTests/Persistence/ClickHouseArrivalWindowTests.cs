using System.Net;
using AitoGSM.Infrastructure.Alarms;
using AitoGSM.Infrastructure.TimeSeries;

namespace AitoGSM.UnitTests.Persistence;

/// <summary>
/// QM-04 (21/12/2026, quy mô 1000 cảm biến): đọc theo persisted_at / computed_at không quét toàn lịch sử – chỉ mục minmax (005–008) + cận dưới measured_at
/// (35 ngày, lùi về số đo gửi bù/tính lại cũ hơn nếu có). Kiểm câu SQL gửi đi qua HttpClient giả (không cần ClickHouse); truy vấn thật: [ClickHouseFact] ở AlarmApiTests.
/// </summary>
public sealed class ClickHouseArrivalWindowTests
{
    private sealed class Capture : HttpMessageHandler
    {
        public readonly List<(string Url, string Sql)> Requests = [];
        public Func<string, HttpResponseMessage>? Reply;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var sql = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
            Requests.Add((Uri.UnescapeDataString(request.RequestUri!.ToString()), sql));
            return Reply?.Invoke(sql) ?? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("") };
        }
    }

    private static (ClickHouseClient Ch, Capture Cap) Client()
    {
        var cap = new Capture();
        return (new ClickHouseClient(new HttpClient(cap), new ClickHouseOptions { Url = "http://ch.invalid:8123", Database = "aito" }), cap);
    }

    [Fact]
    public async Task InputsAfter_CoCanDuoiMeasuredAt_LuiVeSoDoGuiBu()
    {
        var (ch, cap) = Client();
        var b = new DateTimeOffset(2026, 12, 21, 3, 0, 0, TimeSpan.Zero);
        await new EngineeringQueries(ch).InputsAfterAsync(Guid.NewGuid(), Guid.NewGuid(), b.AddMinutes(-5), b, 500, default);
        var (url, sql) = Assert.Single(cap.Requests);
        Assert.Contains("measured_at >= (SELECT ifNull(minOrNull(measured_at), {lo:DateTime64(3, 'UTC')}) FROM aito.raw_reading WHERE", sql);
        Assert.Contains("AND measured_at < {lo:DateTime64(3, 'UTC')})", sql);
        Assert.Contains("param_lo=2026-11-16 03:00:00.000", url); // đến − 35 ngày
        Assert.Contains("persisted_at > {a:DateTime64(3, 'UTC')}", sql);
    }

    [Theory]
    [InlineData("RAW", "aito.raw_reading", "persisted_at > ")]
    [InlineData("ENG", "aito.engineering_result", "computed_at > ")]
    public void HangDoiCanhBao_CoCanDuoiMeasuredAt(string src, string table, string arrival)
    {
        var sql = AlarmService.BacklogSql(src, "aito");
        Assert.Contains($"measured_at >= (SELECT ifNull(minOrNull(measured_at), {{lo:DateTime64(3, 'UTC')}}) FROM {table} WHERE", sql);
        Assert.Contains(arrival, sql);
    }

    [Fact]
    public void LuongSoDoMoi_CoCanDuoiHangSoDeCatPhanVung() =>
        Assert.Contains("measured_at > {lvmin:DateTime64(3, 'UTC')}", AlarmService.LiveSql("aito"));

    /// <summary>Lỗi CI QM-02 (21/12/2026): lọc thô «computed_at &gt; mốc nhỏ nhất» loại mất nhóm cùng mốc đang có con trỏ → phải «&gt;=».</summary>
    [Fact]
    public void KetQuaKyThuat_LocThoTheoMocNhoNhat_LaLonHonHoacBang()
    {
        Assert.Contains("computed_at >= {f:DateTime64(3, 'UTC')}", AlarmService.BacklogSql("ENG", "aito"));
        Assert.Contains("computed_at >= {f:DateTime64(3, 'UTC')}", AlarmService.LiveSql("aito"));
        Assert.DoesNotContain("computed_at > {f:", AlarmService.BacklogSql("ENG", "aito"));
    }

    /// <summary>RS-08: số đo gốc cũng đi theo con trỏ trong nhóm cùng persisted_at (lọc thô «≥» mốc nhỏ nhất + điều kiện con trỏ).</summary>
    [Fact]
    public void SoDoGoc_HangDoi_CoConTroTrongNhom()
    {
        var sql = AlarmService.BacklogSql("RAW", "aito");
        Assert.Contains("persisted_at >= {f:DateTime64(3, 'UTC')}", sql);
        Assert.DoesNotContain("persisted_at > {f:", sql);
        Assert.Contains("measured_at > arrayElement({c:", sql);
    }

    [Fact]
    public void Lo_La35NgayTruocMocDen() =>
        Assert.Equal("2026-11-16 03:00:00.000", ArrivalWindow.Lo(new DateTimeOffset(2026, 12, 21, 3, 0, 0, TimeSpan.Zero)));

    [Fact]
    public void Migration_ChiMucMinmax_VaDungMotLan()
    {
        var s = ClickHouseSchema.Scripts().ToDictionary(x => x.Version);
        Assert.Contains("ADD INDEX IF NOT EXISTS ix_persisted_at persisted_at TYPE minmax GRANULARITY 1", s["005_raw_reading_ix_persisted_at"].Sql);
        Assert.Contains("ADD INDEX IF NOT EXISTS ix_computed_at computed_at TYPE minmax GRANULARITY 1", s["006_engineering_result_ix_computed_at"].Sql);
        Assert.False(s["005_raw_reading_ix_persisted_at"].RunOnce);
        Assert.Contains("MATERIALIZE INDEX ix_persisted_at", s["007_raw_reading_materialize_ix_persisted_at"].Sql);
        Assert.Contains("MATERIALIZE INDEX ix_computed_at", s["008_engineering_result_materialize_ix_computed_at"].Sql);
        Assert.True(s["007_raw_reading_materialize_ix_persisted_at"].RunOnce);
        Assert.True(s["008_engineering_result_materialize_ix_computed_at"].RunOnce);
        // Mọi tệp khác vẫn chạy lại mỗi lần khởi động (idempotent) như trước
        Assert.All(s.Values.Where(x => !x.Version.Contains("materialize", StringComparison.Ordinal)), x => Assert.False(x.RunOnce, x.Version));
    }

    [Fact]
    public async Task Schema_MaterializeChiChayMotLan_LoiKhongChanKhoiDong()
    {
        var (ch, cap) = Client();
        var applied = "001_raw_reading\n002_engineering_result\n003_engineering_lineage\n004_raw_reading_ix_batch\n005_raw_reading_ix_persisted_at\n006_engineering_result_ix_computed_at\n007_raw_reading_materialize_ix_persisted_at\n";
        cap.Reply = sql =>
            sql.StartsWith("SELECT version", StringComparison.Ordinal) ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(applied) }
            : sql.Contains("MATERIALIZE INDEX ix_computed_at", StringComparison.Ordinal) ? new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent("ACCESS_DENIED") }
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("") };
        await new ClickHouseSchema(ch).EnsureAsync(default); // không ném lỗi
        var sent = cap.Requests.Select(r => r.Sql).ToList();
        Assert.DoesNotContain(sent, x => x.Contains("MATERIALIZE INDEX ix_persisted_at", StringComparison.Ordinal)); // đã áp → không chạy lại
        Assert.Contains(sent, x => x.Contains("MATERIALIZE INDEX ix_computed_at", StringComparison.Ordinal));
        Assert.DoesNotContain(sent, x => x.Contains("'008_engineering_result_materialize_ix_computed_at'", StringComparison.Ordinal)); // lỗi → không ghi đã áp
        Assert.Contains(sent, x => x.Contains("ADD INDEX IF NOT EXISTS ix_persisted_at", StringComparison.Ordinal)); // tệp thường vẫn chạy (idempotent)
    }
}
