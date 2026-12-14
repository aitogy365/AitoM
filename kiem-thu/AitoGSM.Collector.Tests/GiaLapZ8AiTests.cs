using System.Net;
using AitoMonitoring.Collector.Core.Adapters.Seneca;
using AitoMonitoring.Collector.Core.Modbus;
using AitoMonitoring.GiaLap;

namespace AitoMonitoring.Collector.Tests;

/// <summary>
/// Chương trình giả lập Phase 1 (aito-gia-lap): bộ đọc Z-8AI THẬT của máy thu thập đọc qua Modbus TCP từ Z-8AI ảo → số đo khớp đáp án,
/// kịch bản lỗi đúng (vượt ngưỡng, không trả lời, đứt dây), báo cáo tính mốc đúng.
/// </summary>
[CollectionDefinition("GiaLapTcp", DisableParallelization = true)]
public sealed class GiaLapTcpCollection;

/// <remarks>Chạy RIÊNG (không song song): máy chủ Modbus ảo mở cổng TCP ngẫu nhiên – tránh tranh cổng với kiểm thử khác dò-cổng-rồi-mở (vd. DCT20S).</remarks>
[Collection("GiaLapTcp")]
public sealed class GiaLapZ8AiTests
{
    private sealed class FixedClock(DateTimeOffset t) : TimeProvider { public DateTimeOffset Now = t; public override DateTimeOffset GetUtcNow() => Now; }

    private static readonly DateTimeOffset T0 = new(2026, 11, 26, 1, 0, 0, TimeSpan.Zero);

    private static async Task<(ModbusTcpSlave Slave, string File)> StartAsync(Scenario sc, FixedClock clock)
    {
        var file = Path.Combine(Path.GetTempPath(), $"dap-an-{Guid.NewGuid():N}.csv");
        var slave = new ModbusTcpSlave(sc, IPAddress.Loopback, 0, file, clock, TextWriter.Null);
        slave.Start();
        await Task.Yield();
        return (slave, file);
    }

    [Fact]
    public async Task BoDocThat_DocZ8AiAo_KhopDapAn_DuBonBo()
    {
        var sc = Scenario.For(T0, TimeSpan.FromHours(8));
        var clock = new FixedClock(T0.AddMinutes(5));
        var (slave, file) = await StartAsync(sc, clock);
        await using var _ = slave;
        await using var t = new ModbusTcpTransport("127.0.0.1", slave.Port, 2000);
        var total = 0;
        for (byte unit = 1; unit <= 4; unit++)
        {
            var s = await SenecaZ8AiAdapter.ReadSessionAsync(t, unit, CancellationToken.None);
            Assert.True(s.Complete, s.Error);
            foreach (var c in s.Channels())
            {
                var sensor = Z8AiModel.SensorAt(unit, c.Channel);
                Assert.Equal(sensor is not null, c.Enabled);
                if (sensor is not { } id) continue;
                var e = SenecaScale.Electrical(SenecaScale.ToInt16(s.Data![c.Channel - 1]), c.Ess, c.Ees, c.Nss, c.Nes)!.Value / 1000.0;
                Assert.Equal(Z8AiModel.Encode(Z8AiModel.Milliamp(sc, id, clock.Now)).Milliamp, e, 9);
                Assert.InRange(e, 4.0, 20.0);
                total++;
            }
        }
        Assert.Equal(30, total);
        var truth = BaoCao.ReadTruth(file);
        Assert.Equal(30, truth.Count);
        Assert.All(truth, x => Assert.Equal(clock.Now, x.T));
    }

    [Fact]
    public async Task KichBan_VuotNguong_KhongTraLoi_DutDay()
    {
        var sc = Scenario.For(T0, TimeSpan.FromHours(8));
        Assert.Equal((TimeSpan.FromHours(2), TimeSpan.FromMinutes(30), TimeSpan.FromHours(4), TimeSpan.FromMinutes(15), TimeSpan.FromHours(6), TimeSpan.FromMinutes(10)),
            (sc.AlarmAt, sc.AlarmFor, sc.OfflineAt, sc.OfflineFor, sc.LossAt, sc.LossFor));
        var clock = new FixedClock(T0 + sc.AlarmAt + TimeSpan.FromMinutes(5));
        var (slave, _) = await StartAsync(sc, clock);
        await using var _s = slave;
        await using var t = new ModbusTcpTransport("127.0.0.1", slave.Port, 300);
        // vượt ngưỡng: MN-05 (bộ 1 kênh 5) ≈ 19,2 mA → 9,5 m > ngưỡng đỏ 9 m
        var s1 = await SenecaZ8AiAdapter.ReadSessionAsync(t, 1, CancellationToken.None);
        var n5 = SenecaScale.ToInt16(s1.Data![4]);
        Assert.InRange(Z8AiModel.Decode(n5), 19.1, 19.3);
        // không trả lời: bộ 3 trong 15 phút ở giờ thứ 4 → hết thời gian chờ, không sinh số
        clock.Now = T0 + sc.OfflineAt + TimeSpan.FromMinutes(1);
        var s3 = await SenecaZ8AiAdapter.ReadSessionAsync(t, 3, CancellationToken.None);
        Assert.False(s3.Complete);
        Assert.Null(s3.Data);
        // đứt dây: MN-11 (bộ 2 kênh 3) 3,5 mA → adapter phân loại SIGNAL_LOSS
        clock.Now = T0 + sc.LossAt + TimeSpan.FromMinutes(1);
        var s2 = await SenecaZ8AiAdapter.ReadSessionAsync(t, 2, CancellationToken.None);
        Assert.True(s2.Complete, s2.Error);
        var ch3 = s2.Channels().Single(c => c.Channel == 3);
        var n = SenecaScale.ToInt16(s2.Data![2]);
        Assert.Equal(ChannelStates.SignalLoss, ChannelStates.Classify(ch3, n, SenecaScale.Electrical(n, ch3.Ess, ch3.Ees, ch3.Nss, ch3.Nes), true));
    }

    [Fact]
    public async Task DocQua12ThanhGhi_ExceptionNhuThietBiThat()
    {
        var sc = Scenario.For(T0, TimeSpan.FromHours(8));
        var (slave, _) = await StartAsync(sc, new FixedClock(T0));
        await using var _s = slave;
        await using var t = new ModbusTcpTransport("127.0.0.1", slave.Port, 1000);
        var r = await t.ReadHoldingAsync(1, 13, 48, CancellationToken.None);
        Assert.Equal((byte)2, r.ExceptionCode);
    }

    [Fact]
    public void BaoCao_MocNamPhut_VaLechMoc()
    {
        var start = new DateTimeOffset(2026, 11, 26, 8, 3, 20, TimeSpan.FromHours(7));
        var marks = BaoCao.Marks(start, start.AddHours(8));
        Assert.Equal(96, marks.Count);
        Assert.Equal(new DateTimeOffset(2026, 11, 26, 8, 5, 0, TimeSpan.FromHours(7)), marks[0]);
        Assert.False(BaoCao.OffMark(marks[3].AddMilliseconds(180)));
        Assert.True(BaoCao.OffMark(marks[3].AddSeconds(40)));
        var shortRun = Scenario.For(start, TimeSpan.FromHours(1));
        Assert.True(shortRun.AlarmFor >= TimeSpan.FromMinutes(10) && shortRun.OfflineFor >= TimeSpan.FromMinutes(10)); // thử nhanh vẫn có ≥ 1 lần đo rơi vào
    }
}
