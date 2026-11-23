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
            if (a.GetValue("Enabled", true) is false) continue;
            list.Add(type switch
            {
                // Seneca Z-8AI: tham số kết nối lấy từ cấu hình thiết bị trên máy chủ (Menu 05), không đặt ở đây.
                "SenecaZ8AI" => new Core.Adapters.Seneca.SenecaZ8AiAdapter(),
                _ => throw new InvalidOperationException($"Adapter '{type}' chưa được hỗ trợ trong phiên bản này."),
            });
        }
        return list;
    }
}
