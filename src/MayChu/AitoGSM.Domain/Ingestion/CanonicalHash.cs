using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AitoMonitoring.Domain.Ingestion;

/// <summary>
/// Băm SHA-256 trên biểu diễn JSON chuẩn hóa (khóa sắp xếp theo thứ tự ordinal, không khoảng trắng,
/// số giữ nguyên chuỗi gốc). Dùng cho payload_hash của lô và của từng mẫu (ICD-04 §3:
/// "payload_hash từ canonical byte representation").
/// </summary>
public static class CanonicalHash
{
    public static string Of(JsonElement element)
    {
        var buffer = new StringBuilder();
        Write(element, buffer);
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(buffer.ToString()));
        return Convert.ToHexStringLower(bytes);
    }

    public static string Canonicalize(JsonElement element)
    {
        var buffer = new StringBuilder();
        Write(element, buffer);
        return buffer.ToString();
    }

    private static void Write(JsonElement e, StringBuilder sb)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.Object:
                sb.Append('{');
                var first = true;
                foreach (var p in e.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append(JsonSerializer.Serialize(p.Name)).Append(':');
                    Write(p.Value, sb);
                }
                sb.Append('}');
                break;
            case JsonValueKind.Array:
                sb.Append('[');
                var i = 0;
                foreach (var item in e.EnumerateArray())
                {
                    if (i++ > 0) sb.Append(',');
                    Write(item, sb);
                }
                sb.Append(']');
                break;
            case JsonValueKind.String:
                sb.Append(JsonSerializer.Serialize(e.GetString()));
                break;
            case JsonValueKind.Number:
                sb.Append(e.GetRawText());
                break;
            case JsonValueKind.True: sb.Append("true"); break;
            case JsonValueKind.False: sb.Append("false"); break;
            case JsonValueKind.Null: sb.Append("null"); break;
            default:
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Kiểu JSON không hỗ trợ: {e.ValueKind}"));
        }
    }
}
