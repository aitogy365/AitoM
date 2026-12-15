using AitoGSM.Domain.Import;

namespace AitoGSM.UnitTests.Ingestion;

/// <summary>Bộ đọc tệp số liệu (Kiến trúc R01 tầng ⓪ – nhập CSV trên web, chủ dự án 15/12/2026). Dữ liệu HƯ CẤU.</summary>
public sealed class CsvTableTests
{
    private static readonly TimeZoneInfo Vn = TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");

    [Fact]
    public void Toa5_Campbell_ReadsUnitsSkipsRecord_LocalTimeAsLogger()
    {
        const string f = """
            "TOA5","DAP-CR1000X","CR1000X","12345","CR1000X.Std.07","CPU:dap.CR1X","1234","Bang15"
            "TIMESTAMP","RECORD","PZ1_Hz","PZ1_T","PZ2_Hz"
            "TS","RN","Hz","Deg C","Hz"
            "","","Smp","Smp","Smp"
            "2026-12-01 08:00:00",1,2512.3,24.1,2601.8
            "2026-12-01 08:15:00",2,2512.1,24.2,"NAN"
            """;
        var p = CsvTable.Parse(f, Vn);
        Assert.Equal("TOA5", p.Format);
        Assert.Equal("DAP-CR1000X", p.Station);
        Assert.Equal(["PZ1_Hz", "PZ1_T", "PZ2_Hz"], p.Columns.Select(c => c.Name));
        Assert.Equal("Hz", p.Columns[0].Unit);
        Assert.Equal("Deg C", p.Columns[1].Unit);
        Assert.Equal(2, p.Rows.Count);
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 1, 0, 0, TimeSpan.Zero), p.Rows[0].Time.ToUniversalTime());
        Assert.False(p.Rows[1].Values.ContainsKey(4)); // NAN = bỏ trống, không lỗi
        Assert.Empty(p.Errors);
    }

    [Fact]
    public void VietnameseExcel_SemicolonCommaDecimal_DayFirst()
    {
        const string f = "Thời gian;P1 (kPa);P2 (kPa)\n15/12/2026 07:30;12,5;13,75\n15/12/2026 07:35;12,6;\n";
        var p = CsvTable.Parse(f, Vn);
        Assert.Equal("WIDE", p.Format);
        Assert.Equal(';', p.Delimiter);
        Assert.Equal(',', p.DecimalSeparator);
        Assert.Equal("DMY", p.DateOrder);
        Assert.Equal("kPa", p.Columns[0].Unit);
        Assert.Equal(12.5, p.Rows[0].Values[1]);
        Assert.Equal(13.75, p.Rows[0].Values[2]);
        Assert.Equal(new DateTimeOffset(2026, 12, 15, 7, 30, 0, TimeSpan.FromHours(7)), p.Rows[0].Time);
        Assert.Single(p.Rows[1].Values);
    }

    [Fact]
    public void SeparateDateAndTimeColumns_AndMonthFirstDetected()
    {
        const string f = "Date,Time,Level\n12/25/2026,8:00,101.25\n12/25/2026,8:30:15,101.30\n";
        var p = CsvTable.Parse(f, TimeZoneInfo.Utc);
        Assert.Equal("MDY", p.DateOrder);
        Assert.Equal([0, 1], p.TimeColumns);
        Assert.Equal(new DateTimeOffset(2026, 12, 25, 8, 30, 15, TimeSpan.Zero), p.Rows[1].Time);
    }

    [Fact]
    public void LongFormat_ManualReadings_SensorValueUnit()
    {
        const string f = "Ngày đo,Cảm biến,Số đọc,Đơn vị\n01/12/2026 09:00,PZ-01,2512.4,Hz\n01/12/2026 09:05,PZ-02,2633.1,Hz\n02/12/2026 09:00,PZ-01,2511.9,Hz\n";
        var p = CsvTable.Parse(f, Vn);
        Assert.Equal("LONG", p.Format);
        Assert.Equal(["PZ-01", "PZ-02"], p.Sensors);
        Assert.Equal(3, p.Rows.Count);
        Assert.Equal("PZ-02", p.Rows[1].Sensor);
        Assert.Equal(2633.1, p.Rows[1].Value);
        Assert.Equal("Hz", p.Rows[1].Unit);
    }

    [Fact]
    public void BadLines_ReportedWithLineNumbers_GoodLinesKept_IsoWithOffsetHonoured()
    {
        const string f = "time,A\n2026-12-01T08:00:00+07:00,1.5\nhôm qua,2\n2026-12-01T08:10:00Z,abc\n2026-12-01T08:20:00Z,3\n";
        var p = CsvTable.Parse(f, Vn);
        Assert.Equal(2, p.Rows.Count);
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 1, 0, 0, TimeSpan.Zero), p.Rows[0].Time.ToUniversalTime());
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 8, 20, 0, TimeSpan.Zero), p.Rows[1].Time.ToUniversalTime());
        Assert.Contains(p.Errors, e => e.Line == 3);
        Assert.Contains(p.Errors, e => e.Line == 4);
    }

    [Fact]
    public void NoTimeColumn_ClearError_AndSignatureStable()
    {
        var p = CsvTable.Parse("a,b\n1,2\n", Vn);
        Assert.Empty(p.Rows);
        Assert.Single(p.Errors);
        Assert.Equal(CsvTable.Signature(["A", "b "]), CsvTable.Signature(["a", "B"]));
    }

    [Fact]
    public void Suggest_MatchesPointCode_AndUsesUnitToSplitFrequencyFromTemperature()
    {
        Guid hz = Guid.NewGuid(), t = Guid.NewGuid(), other = Guid.NewGuid();
        var targets = new List<AitoGSM.Infrastructure.Import.CsvTarget>
        {
            new(hz, "PZ1-F", "PZ1 · FREQ (Hz)", "Hz", "PZ1", "Áp kế PZ1"),
            new(t, "PZ1-T", "PZ1 · TEMP (°C)", "°C", "PZ1", "Áp kế PZ1"),
            new(other, "PZ2-F", "PZ2 · FREQ (Hz)", "Hz", "PZ2", "Áp kế PZ2"),
        };
        Assert.Equal(hz, AitoGSM.Infrastructure.Import.CsvImportService.Suggest("PZ1_Hz", "Hz", targets)?.MeasurementId);
        Assert.Equal(t, AitoGSM.Infrastructure.Import.CsvImportService.Suggest("PZ1_T", "Deg C", targets)?.MeasurementId);
        Assert.Equal(other, AitoGSM.Infrastructure.Import.CsvImportService.Suggest("PZ2-F", null, targets)?.MeasurementId);
        Assert.Null(AitoGSM.Infrastructure.Import.CsvImportService.Suggest("Lượng mưa", "mm", targets));
    }
}
