using AitoMonitoring.Collector.Core;

namespace AitoMonitoring.Collector;

/// <summary>
/// Tạo adapter theo mục "Adapters" trong cấu hình. Mỗi mục: { "Type": "...", ...tham số }. Adapter từng hãng được bổ sung ở G2-3…G2-6;
/// loại không biết → dừng khởi động (không chạy âm thầm thiếu adapter).
/// </summary>
public static class AdapterFactory
{
    public static IEnumerable<IDeviceAdapter> Create(IConfigurationSection section, IServiceProvider sp)
    {
        var list = new List<IDeviceAdapter>();
        foreach (var a in section.GetChildren())
        {
            var type = a["Type"] ?? throw new InvalidOperationException($"Adapters:{a.Key} thiếu Type");
            throw new InvalidOperationException($"Adapter '{type}' chưa được hỗ trợ trong phiên bản này.");
        }
        return list;
    }
}
