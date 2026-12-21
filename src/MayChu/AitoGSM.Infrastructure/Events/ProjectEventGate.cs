namespace AitoGSM.Infrastructure.Events;

/// <summary>
/// QM-10 (quy mô 1000 cảm biến): cổng gộp sự kiện SSE phía máy chủ, đặt giữa bộ nghe NOTIFY và <see cref="ProjectEventHub"/>.
/// «value» (giá trị hiện thời đổi – trình duyệt tải lại /latest): tối đa MỘT sự kiện mỗi dự án mỗi <see cref="ValueWindow"/>. Sự kiện đầu của một đợt đi NGAY;
/// sự kiện đến trong cửa sổ được gộp thành một, phát khi hết cửa sổ (<see cref="Flush"/>) – sự kiện cuối không bị mất. Mỗi dự án (và "mọi dự án") gộp riêng.
/// «alarm» và loại khác đi ngay, không gộp, không trễ. An toàn đa luồng (bộ nghe NOTIFY và vòng xả chạy song song).
/// </summary>
public sealed class ProjectEventGate(ProjectEventHub hub)
{
    public const string ValueKind = "value";
    public static readonly TimeSpan ValueWindow = TimeSpan.FromSeconds(1);
    /// <summary>Nhịp vòng xả sự kiện cuối cửa sổ (bộ nghe gọi <see cref="Flush"/>).</summary>
    public static readonly TimeSpan FlushInterval = TimeSpan.FromMilliseconds(250);

    private sealed class Slot { public DateTimeOffset LastSent; public bool Pending; }

    private readonly Dictionary<Guid, Slot> _slots = [];   // khóa Guid.Empty = "mọi dự án"
    private readonly Lock _lock = new();

    public void Accept(ProjectEvent e, DateTimeOffset now)
    {
        if (e.Kind != ValueKind) { hub.Publish(e); return; }
        var key = e.ProjectId ?? Guid.Empty;
        lock (_lock)
        {
            if (_slots.TryGetValue(key, out var s) && now - s.LastSent < ValueWindow) { s.Pending = true; return; }
            if (s is null) _slots[key] = s = new Slot();
            s.LastSent = now; s.Pending = false;
        }
        hub.Publish(e);
    }

    /// <summary>Phát sự kiện «value» đã gộp của các dự án hết cửa sổ; dọn khe đã nguội để từ điển không phình.</summary>
    public void Flush(DateTimeOffset now)
    {
        List<Guid>? due = null;
        lock (_lock)
        {
            List<Guid>? idle = null;
            foreach (var (k, s) in _slots)
            {
                if (now - s.LastSent < ValueWindow) continue;
                if (s.Pending) { s.Pending = false; s.LastSent = now; (due ??= []).Add(k); }
                else if (now - s.LastSent >= ValueWindow * 10) (idle ??= []).Add(k);
            }
            if (idle is not null) foreach (var k in idle) _slots.Remove(k);
        }
        if (due is null) return;
        foreach (var k in due) hub.Publish(new ProjectEvent(ValueKind, k == Guid.Empty ? null : k));
    }
}
