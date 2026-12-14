using AitoMonitoring.Collector;
using AitoMonitoring.Collector.Core;
using AitoMonitoring.Collector.Core.Spool;
using AitoMonitoring.Collector.Core.Upload;

// aito-collector – thu nhận dữ liệu thiết bị, đệm bền, gửi về AitoMonitoring (ICD-R01-03).
// Cấu hình: appsettings.json (+ biến môi trường AITO__...). Token máy đọc từ tệp riêng (Collector:TokenFile), không nằm trong cấu hình.
// QĐ 25/11: KHÔNG còn mã kết nối – lần đầu chạy tự sinh khóa máy (ngầm), tự đăng ký lên website; AITOGY bấm Gán ở "Phát hiện thiết bị".
// Thiết lập tại máy trạm: cai-dich-vu | go-dich-vu (Windows: mở exe lần đầu là tự cài dịch vụ; chạy tay gỡ lỗi: --chay-tay)
// Công cụ kiểm tra RS485 tại chỗ (không cần máy chủ/token, chỉ đọc): cong-com | quet-rs485 | kiem-tra-rs485
if (args.Length > 0 && Rs485Tools.Commands.Contains(args[0])) return await Rs485Tools.RunAsync(args);
// Máy thu thập công trường phải tự đo lại sau khi máy tính mở lại (29/11/2026): mở tay lần đầu → tự cài dịch vụ Windows. Gỡ lỗi: --chay-tay
if (args.Length == 0 || args[0].StartsWith('-')) { if (SetupTools.EnsureServiceOnWindows(args) is { } exit) return exit; }
SetupTools.HideConsoleIfAutostart(args);
args = args.Where(a => a != "--chay-tay" && a != SetupTools.AutostartFlag).ToArray();

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(o => o.ServiceName = "aito-collector");
builder.Services.AddSystemd();

var options = builder.Configuration.GetSection("Collector").Get<CollectorOptions>() ?? new CollectorOptions();
SetupTools.ApplyPlatformDefaults(options);
if (args.Length > 0 && SetupTools.Commands.Contains(args[0])) return SetupTools.Run(args, options);
if (!Uri.TryCreate(options.ServerUrl, UriKind.Absolute, out var server) || (server.Scheme != Uri.UriSchemeHttps && !server.IsLoopback))
    throw new InvalidOperationException("Collector:ServerUrl phải là địa chỉ https:// (chỉ cho phép http với localhost khi thử nghiệm).");
SetupTools.EnsureMachineKey(options.TokenFile);

builder.Services.AddSingleton(options);
var serverClock = new AitoMonitoring.Collector.Core.Clock.ServerSyncedClock(TimeProvider.System);
builder.Services.AddSingleton<TimeProvider>(serverClock); // giờ số liệu theo máy chủ (NTP), không phụ thuộc đồng hồ máy tính
builder.Services.AddSingleton(sp => new SpoolStore(options.SpoolPath, options.SpoolMaxBytes, sp.GetRequiredService<TimeProvider>()));
builder.Services.AddHttpClient<IPlatformClient, PlatformClient>(c =>
{
    c.BaseAddress = new Uri(server, "/");
    c.Timeout = TimeSpan.FromSeconds(60);
    c.DefaultRequestHeaders.UserAgent.ParseAdd($"aito-collector/{CollectorHost.Version}");
    c.DefaultRequestHeaders.TryAddWithoutValidation("X-Aito-Machine", Uri.EscapeDataString(Environment.MachineName)); // để nhận ra máy khi Gán
}).AddTypedClient<IPlatformClient>((http, _) => new PlatformClient(http, () => File.ReadAllText(options.TokenFile).Trim(), serverClock));
builder.Services.AddSingleton<IEnumerable<IDeviceAdapter>>(sp => AdapterFactory.Create(builder.Configuration.GetSection("Adapters"), sp,
    discovery: builder.Configuration.GetValue("Discovery:Enabled", true)));
builder.Services.AddHostedService<CollectorHost>();
// AitoCamera R04 (collector 1.3): bộ kết nối camera – tiến trình nền riêng, tắt được bằng Camera:Enabled = false
if (builder.Configuration.GetValue("Camera:Enabled", true))
{
    builder.Services.AddHttpClient("camera", c =>
    {
        c.BaseAddress = new Uri(server, "/");
        c.Timeout = TimeSpan.FromSeconds(45); // hỏi việc dài 25 s
        c.DefaultRequestHeaders.UserAgent.ParseAdd($"aito-collector/{CollectorHost.Version}");
        c.DefaultRequestHeaders.TryAddWithoutValidation("X-Aito-Machine", Uri.EscapeDataString(Environment.MachineName));
    });
    builder.Services.AddHostedService(sp => new CameraHost(new AitoMonitoring.Collector.Core.Camera.CameraConnector(
        sp.GetRequiredService<IHttpClientFactory>().CreateClient("camera"), () => File.ReadAllText(options.TokenFile).Trim(),
        Uri.EscapeDataString(Environment.MachineName), sp.GetRequiredService<ILogger<CameraHost>>())));
}

await builder.Build().RunAsync();
return 0;
