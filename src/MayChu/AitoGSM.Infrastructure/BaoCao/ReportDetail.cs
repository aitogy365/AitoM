using System.Globalization;
using AitoGSM.Domain.Reporting;

namespace AitoGSM.Infrastructure.BaoCao;

/// <summary>
/// TR-06 (chủ dự án 23/12/2026 «người dùng tự tạo số dòng in, cách in của họ»): mục «Số liệu chi tiết» – người lập báo cáo chọn số dòng mỗi cảm biến
/// và cách chọn dòng. Mặc định giữ như cũ: 1 000 dòng đầu kỳ. Không có trần số dòng (người dùng tự quyết độ dài báo cáo).
/// </summary>
public static class ReportDetail
{
    /// <summary>Đầu kỳ: n số đo đầu tiên.</summary>
    public const string First = "DAU_KY";
    /// <summary>Cuối kỳ: n số đo cuối cùng.</summary>
    public const string Last = "CUOI_KY";
    /// <summary>Trải đều cả kỳ: n số đo cách đều theo thứ tự (lấy mẫu đều), luôn có số đo đầu tiên.</summary>
    public const string Even = "TRAI_DEU";
    /// <summary>Trung bình ngày (theo múi giờ dự án): mỗi ngày một dòng, tối đa n ngày đầu kỳ.</summary>
    public const string DailyAvg = "TB_NGAY";
    /// <summary>Tất cả số đo của kỳ (bỏ qua số dòng).</summary>
    public const string All = "TAT_CA";
    public const int DefaultRows = 1000;
    public static readonly string[] Modes = [First, Last, Even, DailyAvg, All];

    /// <summary>Chuẩn hóa lựa chọn; sai → <see cref="PeriodException"/> (API trả 422).</summary>
    public static (string Mode, int Rows) Normalize(string? mode, int? rows)
    {
        var m = string.IsNullOrWhiteSpace(mode) ? First : mode.Trim().ToUpperInvariant();
        if (!Modes.Contains(m)) throw new PeriodException("Cách in số liệu chi tiết không hợp lệ (DAU_KY, CUOI_KY, TRAI_DEU, TB_NGAY, TAT_CA).");
        if (m == All) return (All, 0);
        var n = rows ?? DefaultRows;
        if (n < 1) throw new PeriodException("Số dòng in số liệu chi tiết phải từ 1 trở lên.");
        return (m, n);
    }

    /// <summary>
    /// Câu truy vấn ClickHouse từ chuỗi cơ sở <paramref name="baseSql"/> (cột mid, measured_at, v, q). Kết quả: mid (chuỗi), t, v, q.
    /// TB_NGAY dùng tham số {tz:String} (múi giờ dự án).
    /// </summary>
    public static string Sql(string mode, int n, string baseSql)
    {
        var lim = n.ToString(CultureInfo.InvariantCulture);
        return mode switch
        {
            Last => $"SELECT toString(mid) AS mid, measured_at AS t, v, q FROM ({baseSql}) ORDER BY mid, t DESC LIMIT {lim} BY mid FORMAT JSONEachRow",
            Even => $"""
                SELECT toString(mid) AS mid, t, v, q FROM (
                  SELECT mid, measured_at AS t, v, q,
                         toInt64(row_number() OVER (PARTITION BY mid ORDER BY measured_at)) AS rn, toInt64(count() OVER (PARTITION BY mid)) AS cnt
                  FROM ({baseSql}))
                WHERE cnt <= {lim} OR rn = 1 OR intDiv((rn - 1) * {lim}, cnt) != intDiv((rn - 2) * {lim}, cnt)
                ORDER BY mid, t FORMAT JSONEachRow
                """,
            DailyAvg => $"""
                SELECT toString(m0) AS mid, toTimeZone(toStartOfDay(t0, {"{tz:String}"}), 'UTC') AS t, avg(x0) AS v,
                       if(countIf(q0 != 'VALID') = 0, 'VALID', 'SUSPECT') AS q
                FROM (SELECT mid AS m0, measured_at AS t0, v AS x0, q AS q0 FROM ({baseSql}) WHERE v IS NOT NULL AND isFinite(v))
                GROUP BY m0, t ORDER BY m0, t LIMIT {lim} BY m0 FORMAT JSONEachRow
                """,
            All => $"SELECT toString(mid) AS mid, measured_at AS t, v, q FROM ({baseSql}) ORDER BY mid, t FORMAT JSONEachRow",
            _ => $"SELECT toString(mid) AS mid, measured_at AS t, v, q FROM ({baseSql}) ORDER BY mid, t LIMIT {lim} BY mid FORMAT JSONEachRow",
        };
    }

    /// <summary>Ghi chú dưới bảng – nói rõ cách in đã chọn.</summary>
    public static string Note(string mode, int n, Func<string, string, string> L)
    {
        var s = n.ToString("N0", CultureInfo.GetCultureInfo("vi-VN"));
        var e = n.ToString("N0", CultureInfo.InvariantCulture);
        return mode switch
        {
            Last => L($"{s} số đo cuối kỳ mỗi cảm biến (người lập chọn).", $"The last {e} readings of the period per sensor (chosen by the author)."),
            Even => L($"{s} số đo trải đều cả kỳ mỗi cảm biến (người lập chọn).", $"{e} readings spread evenly over the period per sensor (chosen by the author)."),
            DailyAvg => L($"Trung bình ngày (theo múi giờ dự án), tối đa {s} ngày mỗi cảm biến (người lập chọn).", $"Daily averages (project time zone), up to {e} days per sensor (chosen by the author)."),
            All => L("Toàn bộ số đo của kỳ (người lập chọn).", "All readings of the period (chosen by the author)."),
            _ => L($"{s} số đo đầu kỳ mỗi cảm biến; dữ liệu đầy đủ tải ở mục Dữ liệu.", $"The first {e} readings of the period per sensor; download the full data from the Data page."),
        };
    }
}
