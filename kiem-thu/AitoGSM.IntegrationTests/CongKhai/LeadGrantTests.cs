using AitoGSM.Infrastructure.Persistence;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AitoGSM.IntegrationTests.CongKhai;

/// <summary>
/// WEB-05: bảng crm.lead ở schema MỚI → migration WEB_001 phải GRANT cho vai trò ứng dụng aito_app (VPS chạy bằng aito_app, không phải chủ bảng).
/// Ca này tạo vai trò aito_app (NOLOGIN, không mật khẩu) nếu cụm PostgreSQL kiểm thử chưa có, dựng CSDL MỚI, áp toàn bộ migration rồi hỏi quyền thật.
/// </summary>
public sealed class LeadGrantTests
{
    [PostgresFact]
    public async Task Migration_CapQuyen_CrmLead_ChoAitoApp()
    {
        var adminCs = Environment.GetEnvironmentVariable(PostgresFixture.EnvVar)!;
        var dbName = $"aito_grant_{Guid.NewGuid():N}"[..30];
        await using (var admin = new NpgsqlConnection(adminCs))
        {
            await admin.OpenAsync();
            await using (var c = new NpgsqlCommand("DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN CREATE ROLE aito_app NOLOGIN; END IF; END $$;", admin))
                await c.ExecuteNonQueryAsync();
            await using (var c = new NpgsqlCommand($"CREATE DATABASE \"{dbName}\"", admin)) await c.ExecuteNonQueryAsync();
        }
        var cs = new NpgsqlConnectionStringBuilder(adminCs) { Database = dbName }.ConnectionString;
        try
        {
            await using (var db = new AitoDbContext(new DbContextOptionsBuilder<AitoDbContext>()
                .UseNpgsql(cs, n => n.MigrationsHistoryTable("__ef_migrations_history", "core")).UseSnakeCaseNamingConvention().Options))
                await db.Database.MigrateAsync();

            await using var conn = new NpgsqlConnection(cs);
            await conn.OpenAsync();
            async Task<bool> Q(string sql) { await using var c = new NpgsqlCommand(sql, conn); return (bool)(await c.ExecuteScalarAsync())!; }
            Assert.True(await Q("SELECT has_schema_privilege('aito_app', 'crm', 'USAGE')"));
            Assert.True(await Q("SELECT has_table_privilege('aito_app', 'crm.lead', 'SELECT')"));
            Assert.True(await Q("SELECT has_table_privilege('aito_app', 'crm.lead', 'INSERT')"));
            Assert.True(await Q("SELECT has_table_privilege('aito_app', 'crm.lead', 'UPDATE')"));
            Assert.False(await Q("SELECT has_table_privilege('aito_app', 'crm.lead', 'DELETE')")); // giữ hồ sơ tiếp nhận
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var admin = new NpgsqlConnection(adminCs);
            await admin.OpenAsync();
            await using var c = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{dbName}\" WITH (FORCE)", admin);
            await c.ExecuteNonQueryAsync();
        }
    }
}
