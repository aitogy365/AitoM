using System.Text.Json;
using System.Text.Json.Serialization;

namespace AitoGSM.Domain.Tools;

/// <summary>
/// Tùy chọn JSON trả kết quả Tools về giao diện (15/12/2026). Kiểm định Baarda: trị đo không được kiểm tra (số thừa r = 0) có MDB = +∞ – JSON chuẩn
/// không có ∞ nên ghi thành chuỗi "Infinity" (giao diện hiện "∞") thay vì làm API lỗi 500.
/// </summary>
public static class ToolJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };
}
