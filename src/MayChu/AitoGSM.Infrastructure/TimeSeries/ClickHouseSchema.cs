using Microsoft.Extensions.Logging;

namespace AitoGSM.Infrastructure.TimeSeries;

/// <summary>
/// Áp schema ClickHouse theo thứ tự (tệp co-so-du-lieu/clickhouse/NNN_*.sql nhúng vào assembly). Idempotent.
/// Ghi phiên bản đã áp vào bảng {db}.schema_version để truy vết.
/// QM-04 (21/12/2026): tệp có dòng <c>-- @chay-mot-lan</c> (vd. MATERIALIZE INDEX – mutation tốn đĩa) chỉ chạy khi phiên bản CHƯA có trong schema_version;
/// lỗi ở tệp loại này chỉ ghi cảnh báo và thử lại lần khởi động sau (không chặn ghi số liệu vào ClickHouse).
/// </summary>
public sealed class ClickHouseSchema(ClickHouseClient ch, ILogger<ClickHouseSchema>? log = null)
{
    public const string RunOnceMarker = "-- @chay-mot-lan";

    public sealed record Script(string Version, string Sql, bool RunOnce);

    /// <summary>Các tệp schema nhúng, theo thứ tự tên.</summary>
    public static IReadOnlyList<Script> Scripts()
    {
        var asm = typeof(ClickHouseSchema).Assembly;
        var list = new List<Script>();
        foreach (var name in asm.GetManifestResourceNames().Where(n => n.StartsWith("clickhouse/", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            using var stream = asm.GetManifestResourceStream(name)!;
            using var reader = new StreamReader(stream);
            var sql = reader.ReadToEnd();
            list.Add(new Script(Path.GetFileNameWithoutExtension(name["clickhouse/".Length..]), sql, IsRunOnce(sql)));
        }
        return list;
    }

    public static bool IsRunOnce(string sql) => sql.Split('\n').Any(l => l.Trim() == RunOnceMarker);

    /// <summary>Tệp cần chạy ở lần khởi động này: mọi tệp thường (idempotent), tệp chạy-một-lần chỉ khi chưa áp.</summary>
    public static IEnumerable<Script> ToRun(IEnumerable<Script> scripts, IReadOnlySet<string> applied) => scripts.Where(s => !s.RunOnce || !applied.Contains(s.Version));

    public async Task EnsureAsync(CancellationToken ct)
    {
        await ch.ExecuteServerAsync($"CREATE DATABASE IF NOT EXISTS {ch.Database}", ct);
        await ch.ExecuteAsync($"CREATE TABLE IF NOT EXISTS {ch.Database}.schema_version (version String, applied_at DateTime64(3,'UTC') DEFAULT now64(3)) ENGINE = MergeTree ORDER BY version", ct);
        var applied = (await ch.ColumnAsync($"SELECT version FROM {ch.Database}.schema_version", ct)).ToHashSet();

        foreach (var s in ToRun(Scripts(), applied))
        {
            var sql = StripComments(s.Sql.Replace("{db}", ch.Database, StringComparison.Ordinal));
            try { await ch.ExecuteAsync(sql, ct); }
            catch (ClickHouseException ex) when (s.RunOnce)
            {
                log?.LogWarning(ex, "Schema ClickHouse: tệp chạy một lần {Version} lỗi – bỏ qua, thử lại lần khởi động sau.", s.Version);
                continue;
            }
            if (!applied.Contains(s.Version))
                await ch.ExecuteAsync($"INSERT INTO {ch.Database}.schema_version (version) VALUES ('{s.Version}')", ct);
        }
    }

    private static string StripComments(string sql) =>
        string.Join('\n', sql.Split('\n').Where(l => !l.TrimStart().StartsWith("--", StringComparison.Ordinal))).Trim().TrimEnd(';');
}
