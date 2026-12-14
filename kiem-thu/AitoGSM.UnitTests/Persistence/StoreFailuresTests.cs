using AitoMonitoring.Infrastructure.Persistence;
using Npgsql;

namespace AitoMonitoring.UnitTests.Persistence;

/// <summary>Hồi quy lỗi phát hiện trên CI 23/11/2026: EF Core bọc lỗi kết nối → API trả 500 thay vì 503 (ICD08-T02).</summary>
public class StoreFailuresTests
{
    [Fact]
    public void LoiKetNoiBiEfCoreBoc_LaKhongSanSang() =>
        Assert.True(StoreFailures.IsUnavailable(new InvalidOperationException("transient",
            new NpgsqlException("Failed to connect", new TimeoutException()))));

    [Fact]
    public void QuaThoiGian_LaKhongSanSang() => Assert.True(StoreFailures.IsUnavailable(new TimeoutException()));

    [Fact]
    public void LoiNghiepVuKhongLienQuanCsdl_KhongPhai503() =>
        Assert.False(StoreFailures.IsUnavailable(new InvalidOperationException("khác")));

    [Fact]
    public void ViPhamRangBuocDuLieu_KhongPhai503() =>
        Assert.False(StoreFailures.IsUnavailable(new InvalidOperationException("x",
            new PostgresException("trùng khóa", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation))));
}
