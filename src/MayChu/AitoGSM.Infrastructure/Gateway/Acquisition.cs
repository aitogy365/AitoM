using AitoGSM.Domain.Gateway;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AitoGSM.Infrastructure.Gateway;

/// <summary>
/// AR2 (R04, S1, 19/12/2026) – nơi chạy phần thu nhận (cầu nối MQTT nhận số liệu, bộ hỏi USR-M100, ghi kho, tính kỹ thuật, cảnh báo…).
/// <list type="bullet">
/// <item><see cref="InProcess"/> (mặc định khi không đặt): chạy chung tiến trình API như trước 19/12/2026.</item>
/// <item><see cref="Api"/>: tiến trình web – KHÔNG thu nhận; vẫn nối môi giới ở chế độ chỉ lệnh (cấp tài khoản gateway, gửi lệnh «Đo ngay» / «Dò ADL»).</item>
/// <item><see cref="Worker"/>: tiến trình «thu-nhan» (cùng image, lệnh <c>thu-nhan</c>) – toàn bộ thu nhận, không mở cổng web.</item>
/// </list>
/// Khởi động lại / triển khai API (chế độ Api) không làm dừng việc hỏi số liệu; chỉ triển khai lại «thu-nhan» khi phần thu nhận thay đổi.
/// </summary>
public static class AcquisitionModes
{
    public const string InProcess = "InProcess", Api = "Api", Worker = "Worker";

    public static string Of(IConfiguration cfg) => cfg["Acquisition:Mode"] switch
    {
        null or "" => InProcess,
        var m when string.Equals(m, InProcess, StringComparison.OrdinalIgnoreCase) => InProcess,
        var m when string.Equals(m, Api, StringComparison.OrdinalIgnoreCase) => Api,
        var m when string.Equals(m, Worker, StringComparison.OrdinalIgnoreCase) => Worker,
        var m => throw new InvalidOperationException($"Acquisition:Mode = «{m}» không hợp lệ (InProcess | Api | Worker)."),
    };
}

/// <summary>Điều khiển USR-M100 từ trang Kết nối: «Đo ngay», «Dò ADL-200A». false = gateway đang được hỏi.</summary>
public interface IM100Control
{
    /// <summary>false khi máy chủ chưa bật MQTT.</summary>
    bool Available { get; }
    bool TryMeasureNow(Guid gatewayId);
    bool TryDiscover(Guid gatewayId);
}

/// <summary>Máy chủ chưa bật MQTT – không hỏi được USR-M100.</summary>
public sealed class NoM100Control : IM100Control
{
    public bool Available => false;
    public bool TryMeasureNow(Guid gatewayId) => false;
    public bool TryDiscover(Guid gatewayId) => false;
}

/// <summary>
/// Chế độ Api: chuyển lệnh sang tiến trình thu nhận qua chủ đề nội bộ <see cref="M100Command.Topic"/>. Không biết trước gateway có đang bận không
/// → luôn nhận lệnh; tiến trình thu nhận bỏ qua (ghi nhật ký) nếu gateway đang được hỏi.
/// </summary>
public sealed class RemoteM100Control(IGatewayMqtt mqtt, ILogger<RemoteM100Control> log) : IM100Control
{
    public bool Available => mqtt.Enabled;
    public bool TryMeasureNow(Guid gatewayId) => Send(M100Command.Measure, gatewayId);
    public bool TryDiscover(Guid gatewayId) => Send(M100Command.Discover, gatewayId);

    private bool Send(string cmd, Guid gatewayId)
    {
        if (!mqtt.Connected) throw new InvalidOperationException("Máy chủ chưa nối được môi giới MQTT – thử lại sau ít giây.");
        _ = Task.Run(async () =>
        {
            try { await mqtt.PublishRawAsync(M100Command.Topic, M100Command.Encode(cmd, gatewayId), CancellationToken.None); }
            catch (Exception ex) { log.LogWarning(ex, "Không gửi được lệnh {Cmd} cho gateway {Gateway} sang tiến trình thu nhận", cmd, gatewayId); }
        });
        return true;
    }
}

/// <summary>
/// Chế độ Worker: ghi tệp nhịp sống mỗi 30 s cho healthcheck của container «thu-nhan» (lệnh <c>kiem-tra-thu-nhan</c>: tệp mới hơn 120 s = khỏe).
/// </summary>
public sealed class AcquisitionHeartbeat(IConfiguration cfg, ILogger<AcquisitionHeartbeat> log) : BackgroundService
{
    public static string FilePath(IConfiguration cfg) => cfg["Acquisition:HeartbeatFile"] ?? Path.Combine(Path.GetTempPath(), "aito-thu-nhan.alive");
    public static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(120);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var path = FilePath(cfg);
        while (!ct.IsCancellationRequested)
        {
            try { await File.WriteAllTextAsync(path, DateTimeOffset.UtcNow.ToString("O"), ct); }
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "Không ghi được tệp nhịp sống {Path}", path); }
            try { await Task.Delay(TimeSpan.FromSeconds(30), ct); } catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>Healthcheck: 0 = khỏe (tệp nhịp sống mới hơn <see cref="MaxAge"/>).</summary>
    public static int Check(IConfiguration cfg)
    {
        var f = new FileInfo(FilePath(cfg));
        return f.Exists && DateTime.UtcNow - f.LastWriteTimeUtc <= MaxAge ? 0 : 1;
    }
}
