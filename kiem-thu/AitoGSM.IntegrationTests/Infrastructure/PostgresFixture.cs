using AitoGSM.Domain.Access;
using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.Ingestion;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AitoGSM.IntegrationTests.Infrastructure;

/// <summary>
/// Kiểm thử tích hợp chạy với PostgreSQL 18 + PostGIS THẬT. Chuỗi kết nối lấy từ biến môi trường AITO_TEST_PG
/// (GitHub Actions dùng service container postgis/postgis ghim digest như VPS kiểm thử). Không có biến → bỏ qua (Skip),
/// KHÔNG tính là đạt.
/// </summary>
public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(PostgresFixture.EnvVar)))
            Skip = $"Bỏ qua: chưa đặt {PostgresFixture.EnvVar} (cần PostgreSQL thật – chạy trên CI).";
    }
}

/// <summary>Mỗi lần chạy tạo CSDL riêng, áp migration thật, gieo dữ liệu HƯ CẤU, xóa CSDL khi xong.</summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    public const string EnvVar = "AITO_TEST_PG";

    public string ConnectionString { get; private set; } = "";
    public AitoApiFactory Factory { get; private set; } = null!;
    public SeedData Seed { get; } = new();
    private string? _adminCs;
    private string? _dbName;

    public async Task InitializeAsync()
    {
        _adminCs = Environment.GetEnvironmentVariable(EnvVar);
        if (string.IsNullOrWhiteSpace(_adminCs)) return;

        _dbName = $"aito_it_{Guid.NewGuid():N}"[..30];
        await using (var admin = new NpgsqlConnection(_adminCs))
        {
            await admin.OpenAsync();
            await using var cmd = new NpgsqlCommand($"CREATE DATABASE \"{_dbName}\"", admin);
            await cmd.ExecuteNonQueryAsync();
        }
        ConnectionString = new NpgsqlConnectionStringBuilder(_adminCs) { Database = _dbName }.ConnectionString;

        await using (var db = CreateDb())
        {
            await db.Database.MigrateAsync(); // áp ĐÚNG migration của mã nguồn, không dùng SQL REFERENCE
            await Seed.ApplyAsync(db);
        }
        Factory = new AitoApiFactory(ConnectionString);
    }

    public AitoDbContext CreateDb() => new(new DbContextOptionsBuilder<AitoDbContext>()
        .UseNpgsql(ConnectionString, n => n.MigrationsHistoryTable("__ef_migrations_history", "core"))
        .UseSnakeCaseNamingConvention().Options);

    public async Task DisposeAsync()
    {
        if (_dbName is null || _adminCs is null) return;
        await Factory.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        await using var admin = new NpgsqlConnection(_adminCs);
        await admin.OpenAsync();
        await using var cmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_dbName}\" WITH (FORCE)", admin);
        await cmd.ExecuteNonQueryAsync();
    }
}

public sealed class AitoApiFactory(string connectionString, IReadOnlyDictionary<string, string>? settings = null) : WebApplicationFactory<Program>
{
    // UseSetting có hiệu lực NGAY khi Program.cs đọc builder.Configuration (minimal hosting);
    // ConfigureAppConfiguration áp dụng quá muộn so với lúc đăng ký dịch vụ.
    // Mặc định nới giới hạn đăng nhập để các ca kiểm thử khác không bị 429 ngẫu nhiên; ca riêng truyền ngưỡng thấp.
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Postgres", connectionString);
        builder.UseSetting("RateLimit:LoginPerMinute", "10000");
        builder.UseSetting("RateLimit:IngestionPerMinute", "10000");
        // MFA: khóa HƯ CẤU chỉ cho kiểm thử; mặc định không bắt buộc để các ca khác dùng admin gieo sẵn. Ca MFA truyền RequireAdminMfa=true.
        builder.UseSetting("Security:MfaKey", "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8=");
        builder.UseSetting("Security:RequireAdminMfa", "false");
        foreach (var (k, v) in settings ?? new Dictionary<string, string>()) builder.UseSetting(k, v);
    }
}

/// <summary>Dữ liệu gieo HƯ CẤU (không phải thiết bị/hệ số thật).</summary>
public sealed class SeedData
{
    public Guid Customer { get; } = Guid.CreateVersion7();
    public Guid Customer2 { get; } = Guid.CreateVersion7();
    public Guid Customer2Project { get; } = Guid.CreateVersion7();
    public Guid Project { get; } = Guid.CreateVersion7();
    public Guid OtherProject { get; } = Guid.CreateVersion7();
    public Guid Identity { get; } = Guid.CreateVersion7();
    public Guid RevokedIdentity { get; } = Guid.CreateVersion7();
    public Guid Source { get; } = Guid.CreateVersion7();
    public Guid Quantity { get; } = Guid.CreateVersion7();
    public Guid Measurement { get; } = Guid.CreateVersion7();
    public string Token { get; } = $"tok-hu-cau-{Guid.NewGuid():N}";
    public string RevokedToken { get; } = $"tok-thu-hoi-{Guid.NewGuid():N}";
    public static readonly DateTimeOffset MappingFrom = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    // Tài khoản HƯ CẤU cho kiểm thử quyền (G1-4). Mật khẩu chỉ dùng trong CSDL tạm của kiểm thử.
    public const string Password = "mat-khau-kiem-thu-hu-cau";
    public Account Admin { get; } = Acc("quantri@hu-cau.test", Roles.AitogyAdmin, null);
    /// <summary>Quản trị thứ hai – duyệt xóa vĩnh viễn 2 người (C1 phần 2, R04).</summary>
    public Account Admin2 { get; } = Acc("quantri2@hu-cau.test", Roles.AitogyAdmin, null);
    public Account Viewer { get; private set; } = null!;
    public Account Outsider { get; private set; } = null!;

    private static Account Acc(string email, string role, Guid? customer)
    {
        var a = new Account { AccountId = Guid.CreateVersion7(), Email = email, DisplayName = email, Role = role, CustomerId = customer, PasswordHash = "", CreatedAt = DateTimeOffset.UtcNow };
        a.PasswordHash = AccessService.HashPassword(a, Password);
        return a;
    }

    private static ProjectGrant Grant(Account a, Guid project) => new()
    {
        GrantId = Guid.CreateVersion7(), AccountId = a.AccountId, ProjectId = project,
        EffectiveFrom = DateTimeOffset.UtcNow.AddMinutes(-1), RecordedAt = DateTimeOffset.UtcNow, GrantedBy = "kiem-thu", ChangeReason = "gieo",
    };

    public async Task ApplyAsync(AitoDbContext db)
    {
        db.Customers.Add(new Customer { CustomerId = Customer, Code = "KH-HU-CAU", Name = "Khách hàng hư cấu" });
        db.Projects.Add(new Project { ProjectId = Project, CustomerId = Customer, Code = "DA-01", Name = "Dự án hư cấu 01", Timezone = "Asia/Ho_Chi_Minh" });
        db.Projects.Add(new Project { ProjectId = OtherProject, CustomerId = Customer, Code = "DA-02", Name = "Dự án hư cấu 02", Timezone = "Asia/Ho_Chi_Minh" });
        db.SourceIdentities.Add(new SourceIdentity { SourceIdentityId = Identity, ProjectId = Project, DisplayName = "Collector hư cấu", SecretHash = IngestionService.HashToken(Token) });
        db.SourceIdentities.Add(new SourceIdentity { SourceIdentityId = RevokedIdentity, ProjectId = Project, DisplayName = "Collector đã thu hồi", SecretHash = IngestionService.HashToken(RevokedToken), Status = "revoked", RevokedAt = DateTimeOffset.UtcNow });
        db.SignalSources.Add(new SignalSource { SignalSourceId = Source, ProjectId = Project, SourceIdentityId = Identity, Kind = "DIRECT" });
        db.QuantityDefinitions.Add(new QuantityDefinition { QuantityId = Quantity, Code = "frequency_hu_cau", Dimension = "frequency", CanonicalUnit = "Hz" });
        db.Measurements.Add(new Measurement { MeasurementId = Measurement, ProjectId = Project, QuantityId = Quantity, Code = "PZ-HC-01.freq" });
        db.SourceMappingVersions.Add(new SourceMappingVersion
        {
            MappingVersionId = Guid.CreateVersion7(), SignalSourceId = Source, MeasurementId = Measurement,
            EffectiveFrom = MappingFrom, RecordedAt = DateTimeOffset.UtcNow, Revision = 1,
            ChangeReason = "Gieo kiểm thử", ChangedBy = "kiem-thu",
        });
        db.Customers.Add(new Customer { CustomerId = Customer2, Code = "KH-HU-CAU-2", Name = "Khách hàng hư cấu 2" });
        db.Projects.Add(new Project { ProjectId = Customer2Project, CustomerId = Customer2, Code = "DA-KH2", Name = "Dự án khách hàng 2", Timezone = "Asia/Ho_Chi_Minh" });
        Viewer = Acc("khach@hu-cau.test", Roles.CustomerViewer, Customer);
        Outsider = Acc("khach2@hu-cau.test", Roles.CustomerViewer, Customer2);
        await db.SaveChangesAsync();
        db.Accounts.AddRange(Admin, Viewer, Outsider); // Admin2 KHÔNG gieo sẵn: ≥ 2 quản trị bật quy tắc tách nhiệm vụ cho mọi test
        await db.SaveChangesAsync();
        db.ProjectGrants.Add(Grant(Viewer, Project));
        await db.SaveChangesAsync();
    }
}
