namespace AitoGSM.GiaLap;

/// <summary>
/// Một dự án mẫu chạy trên VPS (bộ thiết bị ảo <see cref="DemoDevice"/> dùng chung): các Huasi DCT20S, số kênh mỗi mốc, kịch bản mất kết nối.
/// Thác Bạc (Dam Safe, 30/11/2026), 5 lỗ khoan (04/12/2026) và đập đất 150 VW (20/12/2026) – cùng máy thu thập GIA-LAP-DEMO, cùng cổng 5021 (máy thu thập nhận DCT20S theo số serial).
/// </summary>
public interface IDemoSite
{
    string Title { get; }
    int Loggers { get; }
    int IntervalSeconds { get; }
    int SensorCount { get; }
    int SignalCount { get; }
    string OutageNote { get; }
    string LoggerSerial(int logger);
    string LoggerName(int logger);
    DateTime Local(DateTimeOffset utc);
    /// <summary>Các kênh có số của một mốc (null = datalogger không đo ở mốc này).</summary>
    IReadOnlyList<VwModel.Reading>? Rows(int logger, DateTimeOffset mark);
    bool InOutage(int logger, DateTimeOffset now);

    IEnumerable<DateTimeOffset> Marks(DateTimeOffset from, DateTimeOffset to)
    {
        var p = TimeSpan.FromSeconds(IntervalSeconds).Ticks;
        for (var x = new DateTimeOffset((from.UtcTicks + p - 1) / p * p, TimeSpan.Zero); x <= to; x = x.AddTicks(p)) yield return x;
    }

    public const string ThacBac = "thac-bac", LoKhoan = "lo-khoan", DapDat = "dap-dat";

    static IDemoSite Create(string kind, DateTimeOffset start, DateTimeOffset liveFrom) => kind switch
    {
        ThacBac => new ThacBacSite(new DemoModel.Scenario(start, liveFrom)),
        LoKhoan => new LoKhoanSite(new LkModel.Scenario(start, liveFrom)),
        DapDat => new DapDatSite(new DapDatModel.Scenario(start, liveFrom)),
        _ => throw new InvalidOperationException($"Không có dự án mẫu \"{kind}\" (--du-an {ThacBac} | {LoKhoan} | {DapDat})."),
    };
}

/// <summary>Bộ thử nghiệm Dam Safe – đập Thác Bạc (giả định).</summary>
public sealed class ThacBacSite(DemoModel.Scenario sc) : IDemoSite
{
    public string Title => "Dự án mẫu Thác Bạc";
    public int Loggers => DemoModel.Loggers;
    public int IntervalSeconds => DemoModel.IntervalSeconds;
    public int SensorCount => DemoModel.Sensors.Count;
    public int SignalCount => DemoModel.Signals.Count;
    public string OutageNote => "Chủ nhật đầu tháng 02–08 giờ";
    public string LoggerSerial(int logger) => DemoModel.LoggerSerial(logger);
    public string LoggerName(int logger) => DemoModel.LoggerName(logger);
    public DateTime Local(DateTimeOffset utc) => DemoModel.Local(utc);
    public IReadOnlyList<VwModel.Reading>? Rows(int logger, DateTimeOffset mark) => DemoModel.Scenario.InMaintenance(logger, mark) ? null
        : DemoModel.OnLogger(logger).Select(s => DemoModel.Read(sc, s, mark)).Where(r => r.Hz is not null).ToList();
    public bool InOutage(int logger, DateTimeOffset now) => sc.InOutage(logger, now);
}

/// <summary>Quan trắc nền – 5 lỗ khoan (giả định).</summary>
public sealed class LoKhoanSite(LkModel.Scenario sc) : IDemoSite
{
    public string Title => "Dự án mẫu 5 lỗ khoan";
    public int Loggers => LkModel.Loggers;
    public int IntervalSeconds => LkModel.IntervalSeconds;
    public int SensorCount => LkModel.Sensors.Count;
    public int SignalCount => LkModel.Signals.Count;
    public string OutageNote => "";
    public string LoggerSerial(int logger) => LkModel.LoggerSerial(logger);
    public string LoggerName(int logger) => LkModel.LoggerName(logger);
    public DateTime Local(DateTimeOffset utc) => DemoModel.Local(utc);
    public IReadOnlyList<VwModel.Reading>? Rows(int logger, DateTimeOffset mark) =>
        LkModel.OnLogger(logger).Select(s => LkModel.Read(sc, s, mark)).Where(r => r.Hz is not null).ToList();
    public bool InOutage(int logger, DateTimeOffset now) => false;
}


/// <summary>Đập đất giả lập 150 cảm biến dây rung – 11 DCT20S có 4G, đo mỗi 5 phút (chủ dự án duyệt 20/12/2026).</summary>
public sealed class DapDatSite(DapDatModel.Scenario sc) : IDemoSite
{
    public string Title => "Đập đất giả lập 150 VW";
    public int Loggers => DapDatModel.Loggers;
    public int IntervalSeconds => DapDatModel.IntervalSeconds;
    public int SensorCount => DapDatModel.Transducers;
    public int SignalCount => DapDatModel.Signals.Count;
    public string OutageNote => "DL-07 – Chủ nhật đầu tháng 02–06 giờ";
    public string LoggerSerial(int logger) => DapDatModel.LoggerSerial(logger);
    public string LoggerName(int logger) => DapDatModel.LoggerName(logger);
    public DateTime Local(DateTimeOffset utc) => DapDatModel.Local(utc);
    public IReadOnlyList<VwModel.Reading>? Rows(int logger, DateTimeOffset mark) =>
        DapDatModel.OnLogger(logger).Select(s => DapDatModel.Read(sc, s, mark)).Where(r => r.Hz is not null).ToList();
    public bool InOutage(int logger, DateTimeOffset now) => sc.InOutage(logger, now);
}
