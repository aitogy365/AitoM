namespace AitoMonitoring.Domain.Gateway;

/// <summary>
/// Gateway USR-M300 (PUSR) – QĐ chủ dự án 26/11/2026 thay USR-M100: gateway biên Linux, Ethernet + 4G dự phòng cho nhau (thiết bị tự chuyển),
/// 2 cổng nối tiếp (COM1 = RS232/485, COM2 = RS485), Node-RED. Chạy chương trình Node-RED do AITOGY lập (src/Edge/M300NodeRed – "cách 1"):
/// tải cấu hình qua HTTPS, đo đúng mốc chu kỳ dự án, hỏi ACE ADL-200A (lệnh ASCII MEA) và đọc Seneca Z-8AI (Modbus RTU), gửi bản tin gateway
/// schema 1.0 qua MQTT TLS (dự phòng HTTPS), đệm vào tệp khi mất mạng rồi gửi bù. Máy chủ xử lý CHUNG đường gateway (GatewayService) với WECON.
/// </summary>
public static class UsrM300
{
    public const string Model = "USR-M300";
    public static readonly string[] Ports = ["COM1", "COM2"];
}
