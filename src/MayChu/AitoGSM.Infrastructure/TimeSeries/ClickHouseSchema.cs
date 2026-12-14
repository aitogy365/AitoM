using System.Reflection;

namespace AitoMonitoring.Infrastructure.TimeSeries;

/// <summary>
/// Áp schema ClickHouse theo thứ tự (tệp co-so-du-lieu/clickhouse/NNN_*.sql nhúng vào assembly). Idempotent.
/// Ghi phiên bản đã áp vào bảng {db}.schema_version để truy vết.
/// </summary>
public sealed class ClickHouseSchema(ClickHouseClient ch)
{
    public async Task EnsureAsync(CancellationToken ct)
    {
        await ch.ExecuteServerAsync($"CREATE DATABASE IF NOT EXISTS {ch.Database}", ct);
        await ch.ExecuteAsync($"CREATE TABLE IF NOT EXISTS {ch.Database}.schema_version (version String, applied_at DateTime64(3,'UTC') DEFAULT now64(3)) ENGINE = MergeTree ORDER BY version", ct);
        var applied = (await ch.ColumnAsync($"SELECT version FROM {ch.Database}.schema_version", ct)).ToHashSet();

        var asm = typeof(ClickHouseSchema).Assembly;
        foreach (var name in asm.GetManifestResourceNames().Where(n => n.StartsWith("clickhouse/", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            var version = Path.GetFileNameWithoutExtension(name["clickhouse/".Length..]);
            using var stream = asm.GetManifestResourceStream(name)!;
            using var reader = new StreamReader(stream);
            var sql = (await reader.ReadToEndAsync(ct)).Replace("{db}", ch.Database, StringComparison.Ordinal);
            await ch.ExecuteAsync(StripComments(sql), ct);
            if (!applied.Contains(version))
                await ch.ExecuteAsync($"INSERT INTO {ch.Database}.schema_version (version) VALUES ('{version}')", ct);
        }
    }

    private static string StripComments(string sql) =>
        string.Join('\n', sql.Split('\n').Where(l => !l.TrimStart().StartsWith("--", StringComparison.Ordinal))).Trim().TrimEnd(';');
}
