using System.Text.Json;
using System.Text.Json.Nodes;

namespace AitoGSM.Domain.Gateway;

/// <summary>
/// AR2 (R04, 19/12/2026) – lệnh nội bộ từ API sang tiến trình thu nhận («thu-nhan») khi hai tiến trình tách riêng:
/// «Đo ngay» và «Dò ADL-200A» cho USR-M100. Gửi qua Mosquitto nội bộ (cổng 1883, chỉ mạng Docker) trên chủ đề riêng;
/// tài khoản gateway không có quyền vào chủ đề này (ACL dynsec của gateway chỉ gồm chủ đề của chính nó).
/// </summary>
public static class M100Command
{
    public const string Topic = "aitomonitoring/internal/v1/m100";
    public const string Measure = "measure", Discover = "discover";

    public static byte[] Encode(string cmd, Guid gatewayId) =>
        JsonSerializer.SerializeToUtf8Bytes(new JsonObject { ["cmd"] = cmd, ["gatewayId"] = gatewayId.ToString() });

    /// <summary>Đọc lệnh; lệnh lạ / sai dạng → null (bỏ qua).</summary>
    public static (string Cmd, Guid GatewayId)? Decode(byte[] body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object) return null;
            var cmd = r.TryGetProperty("cmd", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null;
            if (cmd is not (Measure or Discover)) return null;
            return r.TryGetProperty("gatewayId", out var g) && g.ValueKind == JsonValueKind.String && Guid.TryParse(g.GetString(), out var id) ? (cmd, id) : null;
        }
        catch (JsonException) { return null; }
    }
}
