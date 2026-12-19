using System.Text.Json;
using System.Text.Json.Nodes;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AitoGSM.Infrastructure.Gateway;

/// <summary>
/// C2 (R04, 19/12/2026) – một lần lúc khởi động: mã hóa các mật khẩu MQTT còn lưu dạng rõ (gateway tạo trước bản này).
/// Không đổi mật khẩu (gateway đang chạy không phải cài lại), không đổi ConfigVersion. Chưa cấu hình khóa → chỉ ghi cảnh báo.
/// Lỗi CSDL không làm hỏng khởi động – lần khởi động sau sẽ làm lại (thao tác lặp lại an toàn).
/// </summary>
public sealed class MqttSecretMigration(IServiceScopeFactory scopes, MqttSecret secret, ILogger<MqttSecretMigration> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!secret.Configured)
        {
            log.LogWarning("C2: chưa cấu hình Security:MfaKey – mật khẩu MQTT của gateway đang lưu dạng rõ.");
            return;
        }
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
            var n = await RunAsync(db, secret, ct);
            if (n > 0) log.LogInformation("C2: đã mã hóa mật khẩu MQTT của {Count} gateway", n);
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "C2: chưa mã hóa được mật khẩu MQTT cũ – sẽ thử lại ở lần khởi động sau"); }
    }

    /// <summary>Mã hóa mọi mật khẩu dạng rõ; trả số gateway đã sửa.</summary>
    public static async Task<int> RunAsync(AitoDbContext db, MqttSecret secret, CancellationToken ct)
    {
        var n = 0;
        foreach (var g in await db.Gateways.IgnoreQueryFilters().ToListAsync(ct))
        {
            if (!g.Config.RootElement.TryGetProperty(GatewayService.MqttPasswordKey, out var v) || v.ValueKind != JsonValueKind.String) continue;
            var pw = v.GetString()!;
            if (MqttSecret.IsProtected(pw)) continue;
            var node = JsonNode.Parse(g.Config.RootElement.GetRawText())!.AsObject();
            node[GatewayService.MqttPasswordKey] = secret.Protect(pw);
            g.Config = JsonSerializer.SerializeToDocument(node);
            n++;
        }
        if (n > 0) await db.SaveChangesAsync(ct);
        return n;
    }
}
