using AitoMonitoring.Collector.Core;

namespace AitoMonitoring.Collector;

/// <summary>
/// Tạo adapter theo mục "Adapters" trong cấu hình. Mỗi mục: { "Type": "...", ...tham số }. Adapter từng hãng được bổ sung ở G2-3…G2-6;
/// loại không biết → dừng khởi động (không chạy âm thầm thiếu adapter).
/// </summary>
public static class AdapterFactory
{
    public static IEnumerable<IDeviceAdapter> Create(IConfigurationSection section, IServiceProvider sp, bool discovery = true)
    {
        var list = new List<IDeviceAdapter>();
        // Tự dò thiết bị RS485/Modbus trên cổng COM chưa dùng (chỉ đọc) – báo lên website "Phát hiện … – Thêm?". Tắt: Discovery:Enabled=false.
        if (discovery) list.Add(new Core.Discovery.DiscoveryAdapter());
        // Không khai báo adapter nào → bật Seneca Z-8AI (chỉ đọc thiết bị máy chủ giao cho collector này; không có thiết bị thì không làm gì).
        // ACE ADL-200A cũng bật mặc định (B1 – 26/11/2026): chỉ hỏi logger hồ sơ ACE_ADL200A_R01 mà máy chủ giao cho máy này qua RS-485.
        // VW-RTU / DCT20S: cổng nhận TCP tự mở theo cấu hình từ website (B2 – 26/11/2026); cổng khai tay ở dưới (cách cũ) được bỏ qua để không mở trùng.
        var manual = section.GetChildren().Where(a => a.GetValue("Enabled", true) && a["Listen"] is { Length: > 0 } l && System.Net.IPEndPoint.TryParse(l, out _))
            .Select(a => System.Net.IPEndPoint.Parse(a["Listen"]!).Port).ToHashSet();
        list.Add(new Core.Adapters.AutoPushAdapter(manual));
        if (!section.GetChildren().Any()) { list.Add(new Core.Adapters.Seneca.SenecaZ8AiAdapter()); list.Add(new Core.Adapters.Ace.AceAdl200aAdapter()); return list; }
        foreach (var a in section.GetChildren())
        {
            var type = a["Type"] ?? throw new InvalidOperationException($"Adapters:{a.Key} thiếu Type");
            if (a.GetValue("Enabled", true) is false) continue;
            list.Add(type switch
            {
                // Seneca Z-8AI: tham số kết nối lấy từ cấu hình thiết bị trên máy chủ (Menu 05), không đặt ở đây.
                "SenecaZ8AI" => new Core.Adapters.Seneca.SenecaZ8AiAdapter(),
                // ACE Instrument ADL-200A: lệnh ASCII MEA qua cổng COM (RS-485); tham số kết nối lấy từ máy chủ.
                "AceADL200A" => new Core.Adapters.Ace.AceAdl200aAdapter(),
                // Huasi DCT20S: cổng nghe riêng; chỉ nhận thiết bị có SN đã đăng ký (QĐ-G2-03).
                "HuasiDCT20S" => new Core.Adapters.Huasi.Dct20sAdapter(Endpoint(a, "Listen")),
                // Geositer VW RTU (SL651): cổng nghe riêng; chỉ nhận trạm có địa chỉ đã đăng ký.
                "GeositerVWRTU" => new Core.Adapters.Geositer.VwRtuAdapter(Endpoint(a, "Listen")),
                // Huasi C2000: thư mục nhận tệp (SFTP đổ vào); chỉ lưu nguyên, không phân tích (hồ sơ đang khóa).
                "HuasiC2000Landing" => new Core.Adapters.Huasi.C2000LandingAdapter(a["Directory"] is { Length: > 0 } dir ? dir
                    : throw new InvalidOperationException($"Adapters:{a.Key}:Directory chưa khai báo")),
                _ => throw new InvalidOperationException($"Adapter '{type}' chưa được hỗ trợ trong phiên bản này."),
            });
        }
        return list;
    }

    private static System.Net.IPEndPoint Endpoint(IConfigurationSection a, string key) =>
        System.Net.IPEndPoint.TryParse(a[key] ?? "", out var ep) ? ep
            : throw new InvalidOperationException($"Adapters:{a.Key}:{key} phải là địa chỉ IP:cổng, ví dụ 0.0.0.0:5020");
}
