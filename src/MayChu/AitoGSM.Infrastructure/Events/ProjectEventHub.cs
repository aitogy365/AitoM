using System.Collections.Concurrent;
using System.Threading.Channels;

namespace AitoGSM.Infrastructure.Events;

/// <summary>Một sự kiện đẩy ra trình duyệt (Kiến trúc R01 tầng ④ – SSE). Kind: value (giá trị hiện thời đổi), alarm (trạng thái cảnh báo đổi).</summary>
public sealed record ProjectEvent(string Kind, Guid? ProjectId);

/// <summary>
/// Phân phối sự kiện tới các kết nối SSE đang mở trong tiến trình API. Nguồn: NOTIFY aito_value (payload = mã dự án) / aito_almx (mọi dự án)
/// do EventBellListener nghe. Mỗi kết nối một hàng đợi nhỏ, đầy thì bỏ sự kiện cũ (trình duyệt chỉ cần biết "có thay đổi" rồi tự tải bảng nhỏ).
/// </summary>
public sealed class ProjectEventHub
{
    private readonly ConcurrentDictionary<Guid, (Func<Guid, bool> Sees, Channel<ProjectEvent> Ch)> _subs = new();

    public int Count => _subs.Count;

    public (Guid Id, ChannelReader<ProjectEvent> Reader) Subscribe(Guid projectId) => Subscribe(p => p == projectId);

    /// <summary>Một kết nối theo dõi NHIỀU dự án (Tổng quan, chủ dự án 15/12/2026: "cho Tổng quan cập nhật tức thì") – sees: dự án người xem được đọc.</summary>
    public (Guid Id, ChannelReader<ProjectEvent> Reader) Subscribe(Func<Guid, bool> sees)
    {
        var ch = Channel.CreateBounded<ProjectEvent>(new BoundedChannelOptions(8) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
        var id = Guid.NewGuid();
        _subs[id] = (sees, ch);
        return (id, ch.Reader);
    }

    public void Unsubscribe(Guid id) { if (_subs.TryRemove(id, out var s)) s.Ch.Writer.TryComplete(); }

    /// <summary>ProjectId null = mọi dự án.</summary>
    public void Publish(ProjectEvent e)
    {
        foreach (var (_, s) in _subs)
            if (e.ProjectId is not { } p || s.Sees(p)) s.Ch.Writer.TryWrite(e);
    }
}
