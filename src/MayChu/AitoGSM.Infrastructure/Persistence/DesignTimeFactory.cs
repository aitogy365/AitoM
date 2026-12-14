using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AitoMonitoring.Infrastructure.Persistence;

/// <summary>
/// Chỉ dùng khi chạy công cụ `dotnet ef` để SINH migration (không kết nối CSDL).
/// Chuỗi kết nối giả, không chứa bí mật; áp migration thật dùng cấu hình môi trường.
/// </summary>
public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<AitoDbContext>
{
    public AitoDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<AitoDbContext>()
            .UseNpgsql("Host=khong-ket-noi;Database=thiet-ke", npg => npg.MigrationsHistoryTable("__ef_migrations_history", "core"))
            .UseSnakeCaseNamingConvention()
            .Options);
}
