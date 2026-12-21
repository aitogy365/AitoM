using AitoGSM.Infrastructure.Events;

namespace AitoGSM.UnitTests.Events;

/// <summary>
/// QM-10 (quy mô 1000 cảm biến): mỗi lần ghi giá trị hiện thời phát một NOTIFY aito_value → trước đây tới ~3000 sự kiện «value» mỗi lượt tính cho một dự án,
/// mỗi sự kiện làm trình duyệt tải lại /latest. Cổng gộp phía máy chủ: tối đa 1 sự kiện «value» mỗi dự án mỗi cửa sổ (sự kiện đầu đi ngay, sự kiện cuối không
/// bị mất – phát ở cuối cửa sổ); dự án khác nhau không gộp lẫn; «alarm» đi ngay, không trễ.
/// </summary>
public sealed class ProjectEventGateTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 21, 7, 0, 0, TimeSpan.Zero);
    private static readonly Guid A = Guid.NewGuid();
    private static readonly Guid B = Guid.NewGuid();

    private static List<ProjectEvent> Drain(System.Threading.Channels.ChannelReader<ProjectEvent> r)
    {
        var l = new List<ProjectEvent>();
        while (r.TryRead(out var e)) l.Add(e);
        return l;
    }

    [Fact]
    public void NhieuSuKienTrongCuaSo_ThanhMot_SuKienCuoiPhatCuoiCuaSo()
    {
        var hub = new ProjectEventHub();
        var (_, reader) = hub.Subscribe(A);
        var gate = new ProjectEventGate(hub);
        for (var i = 0; i < 3000; i++) gate.Accept(new ProjectEvent("value", A), T0.AddMilliseconds(i * 0.3));   // 3000 sự kiện trong 0,9 s

        Assert.Single(Drain(reader));                                  // sự kiện đầu đi ngay
        gate.Flush(T0.AddMilliseconds(900));
        Assert.Empty(Drain(reader));                                   // chưa hết cửa sổ
        gate.Flush(T0 + ProjectEventGate.ValueWindow);
        Assert.Equal([new ProjectEvent("value", A)], Drain(reader));   // sự kiện cuối không mất
        gate.Flush(T0 + ProjectEventGate.ValueWindow * 3);
        Assert.Empty(Drain(reader));                                   // không phát thừa
    }

    [Fact]
    public void MotSuKienLe_DiNgay_KhongTre()
    {
        var hub = new ProjectEventHub();
        var (_, reader) = hub.Subscribe(A);
        var gate = new ProjectEventGate(hub);
        gate.Accept(new ProjectEvent("value", A), T0);
        Assert.Single(Drain(reader));
        gate.Accept(new ProjectEvent("value", A), T0 + ProjectEventGate.ValueWindow * 2);   // đã qua cửa sổ → đi ngay
        Assert.Single(Drain(reader));
    }

    [Fact]
    public void DuAnKhacNhau_KhongGopLan()
    {
        var hub = new ProjectEventHub();
        var (_, all) = hub.Subscribe(_ => true);
        var gate = new ProjectEventGate(hub);
        foreach (var i in Enumerable.Range(0, 50))
        {
            gate.Accept(new ProjectEvent("value", A), T0.AddMilliseconds(i));
            gate.Accept(new ProjectEvent("value", B), T0.AddMilliseconds(i));
        }
        Assert.Equal([new ProjectEvent("value", A), new ProjectEvent("value", B)], Drain(all));
        gate.Flush(T0 + ProjectEventGate.ValueWindow);
        Assert.Equal(new[] { A, B }.Order(), Drain(all).Select(e => e.ProjectId!.Value).Order());   // mỗi dự án đúng một sự kiện cuối
    }

    [Fact]
    public void Alarm_KhongBiGop_KhongTre()
    {
        var hub = new ProjectEventHub();
        var (_, reader) = hub.Subscribe(A);
        var gate = new ProjectEventGate(hub);
        gate.Accept(new ProjectEvent("value", A), T0);
        gate.Accept(new ProjectEvent("value", A), T0.AddMilliseconds(10));
        gate.Accept(new ProjectEvent("alarm", A), T0.AddMilliseconds(20));
        gate.Accept(new ProjectEvent("alarm", null), T0.AddMilliseconds(30));
        gate.Accept(new ProjectEvent("alarm", A), T0.AddMilliseconds(40));
        Assert.Equal(["value", "alarm", "alarm", "alarm"], Drain(reader).Select(e => e.Kind));
    }

    [Fact]
    public void SuKienMoiDuAn_GopRieng()
    {
        var hub = new ProjectEventHub();
        var (_, reader) = hub.Subscribe(A);
        var gate = new ProjectEventGate(hub);
        gate.Accept(new ProjectEvent("value", null), T0);
        gate.Accept(new ProjectEvent("value", A), T0.AddMilliseconds(1));   // khóa khác → không bị nuốt bởi sự kiện "mọi dự án"
        gate.Accept(new ProjectEvent("value", null), T0.AddMilliseconds(2));
        Assert.Equal(2, Drain(reader).Count);
        gate.Flush(T0 + ProjectEventGate.ValueWindow);
        Assert.Equal([new ProjectEvent("value", null)], Drain(reader));
    }
}
