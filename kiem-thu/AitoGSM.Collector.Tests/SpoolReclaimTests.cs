using AitoGSM.Collector.Core;
using AitoGSM.Collector.Core.Spool;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;

namespace AitoGSM.Collector.Tests;

/// <summary>
/// GL-SP (sự cố VPS 20/12/2026 – nạp 30 ngày × 5 phút đập đất 150 VW): spool 2 GB «đầy» vĩnh viễn vì (1) giới hạn tính theo KÍCH THƯỚC TỆP mà SQLite không tự co
/// khi xóa dòng, (2) bản đã được máy chủ xác nhận phải giữ đủ RetentionDays kể cả khi thiếu chỗ, (3) không trả dung lượng về ổ đĩa.
/// Yêu cầu: chỉ báo đầy khi dữ liệu CHƯA GỬI vượt giới hạn; thiếu chỗ thì dọn bản đã xác nhận ngay; không bao giờ xóa dữ liệu chưa xác nhận; tệp co lại sau khi dọn.
/// </summary>
public sealed class SpoolReclaimTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "aito-spool-rc-" + Guid.NewGuid().ToString("N"));
    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 12, 20, 6, 0, 0, TimeSpan.Zero));
    private const string Serial = "HS-HU-CAU-01";
    private int _seq;

    public SpoolReclaimTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private string PathOf => System.IO.Path.Combine(_dir, "spool.db");
    private SpoolStore Spool(long max) => new(PathOf, max, _clock);
    private CollectorEngine Engine(SpoolStore s, FakePlatform p) => new(s, p, new CollectorOptions { BatchMaxReadings = 500 }, _clock, NullLogger.Instance, "test");
    private long FileBytes => new FileInfo(PathOf).Length + (File.Exists(PathOf + "-wal") ? new FileInfo(PathOf + "-wal").Length : 0);

    /// <summary>Một khối 200 mẫu (100 mốc × tần số + nhiệt độ) – mỗi mẫu có ghi chú dài để spool lớn nhanh.</summary>
    private List<Observation> Block()
    {
        var l = new List<Observation>();
        for (var k = 0; k < 100; k++)
        {
            var i = _seq++;
            var local = new DateTime(2026, 11, 20, 0, 0, 0).AddMinutes(5 * i);
            l.Add(new("Huasi", Serial, "1", "frequency", "Hz", 1600 + i % 7, null, TimeBases.SourceClock, null, local, $"{Serial}|{i}", new string('x', 400)));
            l.Add(new("Huasi", Serial, "1", "temperature", "°C", 25, null, TimeBases.SourceClock, null, local, $"{Serial}|{i}", new string('y', 400)));
        }
        return l;
    }

    private static async Task SendAllAsync(CollectorEngine e)
    {
        for (var n = 0; n < 50; n++)
        {
            var mapped = await e.MapPendingAsync(default);
            await e.BuildBatchesAsync(default);
            await e.SendBatchesAsync(default);
            if (mapped == 0) break;
        }
    }

    private static long Count(SpoolStore s, string state) => s.StatsAsync().Result.TryGetValue("observations" + state, out var v) ? (long)v! : 0;

    [Fact]
    public async Task DaXacNhan_ChiemCho_DuocDonNgay_KhongKetSpoolDay()
    {
        const long max = 1L << 20; // 1 MB
        using var s = Spool(max);
        var p = new FakePlatform(CollectorEngineTests.Cfg());
        var e = Engine(s, p);
        await e.RefreshConfigurationAsync(default);
        // 40 khối × 200 mẫu ≈ 8 lần giới hạn – tất cả đều được máy chủ xác nhận ngay
        for (var k = 0; k < 40; k++)
        {
            await e.RecordAsync(null, Block(), default);   // mã cũ: SpoolFullException khi tệp đã vượt 1 MB (kể cả khi toàn bộ đã ACK)
            await SendAllAsync(e);
        }
        Assert.Equal(0, Count(s, "PENDING") + Count(s, "READY") + Count(s, "IN_BATCH"));
        Assert.True(FileBytes < 4 * max, $"tệp spool phải được giới hạn: {FileBytes} byte");
        var st = await s.StatsAsync();
        Assert.True((long)st["spoolBytes"]! <= 2 * max, $"dung lượng đang dùng {st["spoolBytes"]} – được vượt giới hạn tối đa một lần ghi");
        Assert.True(st.ContainsKey("spoolFileBytes"));
    }

    [Fact]
    public async Task ChuaGui_VuotGioiHan_VanBaoDay_KhongXoaMauChuaXacNhan()
    {
        const long max = 1L << 20;
        using var s = Spool(max);
        var p = new FakePlatform(CollectorEngineTests.Cfg()) { Offline = true };
        var e = Engine(s, p);
        var inserted = 0; var full = false;
        for (var k = 0; k < 60 && !full; k++)
        {
            try { inserted += (await e.RecordAsync(null, Block(), default)).Inserted; }
            catch (SpoolFullException) { full = true; }
        }
        Assert.True(full, "dữ liệu chưa gửi vượt giới hạn → phải báo đầy (ICD03-T08)");
        Assert.Equal(inserted, Count(s, "PENDING"));   // không mẫu chưa xác nhận nào bị xóa để lấy chỗ
        await e.FlushDiagnosticsAsync(default);
    }

    [Fact]
    public async Task DonDinhKy_TraDungLuongVeODia()
    {
        using var s = Spool(1L << 30);
        var p = new FakePlatform(CollectorEngineTests.Cfg());
        var e = Engine(s, p);
        await e.RefreshConfigurationAsync(default);
        for (var k = 0; k < 15; k++) { await e.RecordAsync(null, Block(), default); await SendAllAsync(e); }
        var before = FileBytes;
        _clock.Now = _clock.Now.AddDays(8);
        await s.PurgeAsync(TimeSpan.FromDays(7));
        Assert.Equal(0, Count(s, "ACKED"));
        Assert.True(FileBytes < before / 3, $"tệp phải co lại sau khi dọn: {before} → {FileBytes} byte");   // mã cũ: tệp giữ nguyên kích thước
    }

    [Fact]
    public async Task DonDinhKy_ThieuCho_DonCaBanDaXacNhanChuaQuaHan()
    {
        const long max = 2L << 20;
        using var s = Spool(max);
        var p = new FakePlatform(CollectorEngineTests.Cfg());
        var e = Engine(s, p);
        await e.RefreshConfigurationAsync(default);
        for (var k = 0; k < 8; k++) { await e.RecordAsync(null, Block(), default); await SendAllAsync(e); }
        Assert.True((long)(await s.StatsAsync())["spoolBytes"]! >= max * 8 / 10, "điều kiện thử: spool đã quá 80 %");
        await s.PurgeAsync(TimeSpan.FromDays(7));   // chưa quá hạn nhưng spool đã quá 80 % → dọn bản đã xác nhận
        Assert.Equal(0, Count(s, "ACKED"));
    }

    [Fact]
    public async Task BoDemCu_KhongAutoVacuum_NhieuTrangTrong_TuCoKhiMo()
    {
        // bộ đệm do phiên bản cũ tạo (auto_vacuum = NONE) đã dọn xong nhưng tệp vẫn to (tình trạng thật trên VPS 20/12/2026)
        using (var s = Spool(1L << 30))
        {
            var p = new FakePlatform(CollectorEngineTests.Cfg());
            var e = Engine(s, p);
            await e.RefreshConfigurationAsync(default);
            for (var k = 0; k < 15; k++) { await e.RecordAsync(null, Block(), default); await SendAllAsync(e); }
        }
        SqliteConnection.ClearAllPools();
        using (var c = new SqliteConnection($"Data Source={PathOf};Pooling=False"))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "PRAGMA auto_vacuum=NONE; VACUUM; DELETE FROM observation; DELETE FROM batch; PRAGMA wal_checkpoint(TRUNCATE);";
            cmd.ExecuteNonQuery();
            cmd.CommandText = "PRAGMA auto_vacuum"; Assert.Equal(0L, (long)cmd.ExecuteScalar()!);
        }
        SqliteConnection.ClearAllPools();
        var before = FileBytes;
        using (Spool(1L << 30)) { }   // mở bằng phiên bản mới
        SqliteConnection.ClearAllPools();
        Assert.True(FileBytes < before / 3, $"bộ đệm cũ phải co lại khi mở: {before} → {FileBytes} byte");
        using var c2 = new SqliteConnection($"Data Source={PathOf};Pooling=False");
        c2.Open();
        using var q = c2.CreateCommand(); q.CommandText = "PRAGMA auto_vacuum";
        Assert.Equal(2L, (long)q.ExecuteScalar()!);   // đã chuyển sang INCREMENTAL – lần sau tự trả dung lượng
    }
}
