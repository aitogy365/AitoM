using Npgsql;

namespace AitoMonitoring.Infrastructure.Persistence;

/// <summary>
/// Nhận diện lỗi "kho bền không sẵn sàng" (ICD-08 DURABLE_STORE_UNAVAILABLE → 503).
/// EF Core bọc lỗi kết nối Npgsql trong InvalidOperationException ("transient failure"), nên phải duyệt cả chuỗi InnerException.
/// Vi phạm ràng buộc dữ liệu (PostgresException có SqlState) KHÔNG phải lỗi sẵn sàng.
/// </summary>
public static class StoreFailures
{
    public static bool IsUnavailable(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
        {
            if (e is PostgresException) return false;
            if (e is NpgsqlException or TimeoutException) return true;
        }
        return false;
    }
}
