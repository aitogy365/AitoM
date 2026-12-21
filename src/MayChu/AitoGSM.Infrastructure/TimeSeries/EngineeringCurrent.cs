using System.Globalization;
using System.Text.RegularExpressions;

namespace AitoGSM.Infrastructure.TimeSeries;

/// <summary>
/// QM-11: cấu hình đọc bảng phụ engineering_current (co-so-du-lieu/clickhouse/006, 007) cho đồ thị khoảng dài. Mục cấu hình «TimeSeries:LongRange».
/// Mặc định TẮT – chỉ bật (TimeSeries__LongRange__UseCurrentTable=true) sau khi đã nạp ngược dữ liệu cũ bằng lệnh <c>nap-nguoc-hien-hanh</c>.
/// </summary>
public sealed class LongRangeOptions
{
    public bool UseCurrentTable { get; set; }
    /// <summary>Khoảng thời gian (ngày) từ đó trở lên mới đọc bảng phụ; khoảng ngắn vẫn đọc engineering_result.</summary>
    public int MinDays { get; set; } = 31;
}

/// <summary>QM-11: chọn nguồn cho một truy vấn chuỗi – bảng phụ hay nguồn gốc.</summary>
public static class SeriesSource
{
    /// <summary>
    /// Bảng phụ chỉ khi: công tắc bật, cảm biến có công thức (giá trị kỹ thuật), xem GỘP (Giờ/Ngày/Tuần – hoặc tóm tắt, truyền res = null)
    /// và khoảng ≥ MinDays ngày. Từng lần đo (RAW) cần mã mẫu đầu vào + lý do nghi vấn → luôn nguồn gốc.
    /// </summary>
    public static bool UseCurrent(LongRangeOptions? o, bool engineering, string? res, DateTimeOffset from, DateTimeOffset to) =>
        o is { UseCurrentTable: true } && engineering && res != DataSeriesQueries.Raw && to - from >= TimeSpan.FromDays(Math.Max(0, o.MinDays));
}

/// <summary>
/// QM-11: nạp ngược bảng phụ engineering_current từ engineering_result theo TỪNG phân vùng tháng (lệnh quản trị, không chạy tự động).
/// Chèn luồng không gom nhóm (ít RAM – ClickHouse VPS chỉ 1,2 GB); ReplacingMergeTree(computed_at) giữ bản tính mới nhất nên chạy lại / trùng với MV
/// là an toàn (idempotent). Chỉ ĐỌC engineering_result.
/// </summary>
public sealed partial class EngineeringCurrentBackfill(ClickHouseClient ch)
{
    [GeneratedRegex("^[0-9]{6}$")]
    private static partial Regex PartitionId();

    public static string InsertSql(string db, string partition)
    {
        if (!PartitionId().IsMatch(partition)) throw new ArgumentException($"Phân vùng tháng phải dạng YYYYMM: {partition}", nameof(partition));
        return $"INSERT INTO {db}.engineering_current (project_id, measurement_id, measured_at, computed_at, value, quality) "
             + $"SELECT project_id, measurement_id, measured_at, computed_at, value, quality FROM {db}.engineering_result WHERE _partition_id = '{partition}'";
    }

    /// <summary>Các phân vùng tháng đang có của engineering_result (tăng dần). QM-19: đọc cột ảo _partition_id của chính bảng – KHÔNG dùng
    /// system.parts (tài khoản ứng dụng aito_app chỉ được allow_databases = CSDL ứng dụng → 403 khi triển khai VPS 21/12/2026).</summary>
    public Task<IReadOnlyList<string>> PartitionsAsync(CancellationToken ct) =>
        ch.ColumnAsync($"SELECT DISTINCT _partition_id FROM {ch.Database}.engineering_result ORDER BY _partition_id", ct);

    /// <summary>Nạp một tháng (<paramref name="onlyPartition"/> = YYYYMM) hoặc mọi tháng. Trả số tháng đã nạp.</summary>
    public async Task<int> RunAsync(string? onlyPartition, Action<string> log, CancellationToken ct)
    {
        IReadOnlyList<string> parts = onlyPartition is null ? await PartitionsAsync(ct) : [onlyPartition];
        var settings = new Dictionary<string, string> { ["max_threads"] = "1", ["max_insert_threads"] = "1" };
        foreach (var part in parts)
        {
            await ch.ExecuteAsync(InsertSql(ch.Database, part), ct, settings);
            // đối chiếu xấp xỉ (uniq – RAM cố định) số thời điểm đo hai bên; đủ để thấy tháng nào thiếu
            var src = await ch.ScalarLongAsync($"SELECT uniq(project_id, measurement_id, measured_at) FROM {ch.Database}.engineering_result WHERE _partition_id = '{part}'", ct);
            var dst = await ch.ScalarLongAsync($"SELECT uniq(project_id, measurement_id, measured_at) FROM {ch.Database}.engineering_current WHERE _partition_id = '{part}'", ct);
            log(string.Create(CultureInfo.InvariantCulture, $"Tháng {part}: nguồn ≈ {src} thời điểm đo, bảng phụ ≈ {dst}{(dst < src ? " – THIẾU, chạy lại tháng này" : "")}"));
        }
        return parts.Count;
    }
}
