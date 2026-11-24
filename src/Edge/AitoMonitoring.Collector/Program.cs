using AitoMonitoring.Collector;
using AitoMonitoring.Collector.Core;
using AitoMonitoring.Collector.Core.Spool;
using AitoMonitoring.Collector.Core.Upload;

// aito-collector – thu nhận dữ liệu thiết bị, đệm bền, gửi về AitoMonitoring (ICD-R01-03).
// Cấu hình: appsettings.json (+ biến môi trường AITO__...). Token máy đọc từ tệp riêng (Collector:TokenFile), không nằm trong cấu hình.
// Thiết lập tại máy trạm: chạy lần đầu tự hỏi token | ket-noi (đổi token) | cai-dich-vu | go-dich-vu
// Công cụ kiểm tra RS485 tại chỗ (không cần máy chủ/token, chỉ đọc): cong-com | quet-rs485 | kiem-tra-rs485
if (args.Length > 0 && Rs485Tools.Commands.Contains(args[0])) return await Rs485Tools.RunAsync(args);

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(o => o.ServiceName = "aito-collector");
builder.Services.AddSystemd();

var options = builder.Configuration.GetSection("Collector").Get<CollectorOptions>() ?? new CollectorOptions();
SetupTools.ApplyPlatformDefaults(options);
if (args.Length > 0 && SetupTools.Commands.Contains(args[0])) return SetupTools.Run(args, options);
if (!Uri.TryCreate(options.ServerUrl, UriKind.Absolute, out var server) || (server.Scheme != Uri.UriSchemeHttps && !server.IsLoopback))
    throw new InvalidOperationException("Collector:ServerUrl phải là địa chỉ https:// (chỉ cho phép http với localhost khi thử nghiệm).");
// Lần đầu chạy tay: chưa có token → hỏi và lưu (không cần sửa tệp cấu hình hay biến môi trường).
if (!File.Exists(options.TokenFile) && SetupTools.CanPrompt && !SetupTools.PromptAndSaveToken(options.TokenFile)) return 2;
if (!File.Exists(options.TokenFile))
    throw new InvalidOperationException($"Không thấy tệp token máy Collector:TokenFile = '{options.TokenFile}'. Token cấp tại Menu 05, chỉ hiển thị một lần.");

builder.Services.AddSingleton(options);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(sp => new SpoolStore(options.SpoolPath, options.SpoolMaxBytes, sp.GetRequiredService<TimeProvider>()));
builder.Services.AddHttpClient<IPlatformClient, PlatformClient>(c =>
{
    c.BaseAddress = new Uri(server, "/");
    c.Timeout = TimeSpan.FromSeconds(60);
    c.DefaultRequestHeaders.UserAgent.ParseAdd($"aito-collector/{CollectorHost.Version}");
}).AddTypedClient<IPlatformClient>((http, _) => new PlatformClient(http, () => File.ReadAllText(options.TokenFile).Trim()));
builder.Services.AddSingleton<IEnumerable<IDeviceAdapter>>(sp => AdapterFactory.Create(builder.Configuration.GetSection("Adapters"), sp,
    discovery: builder.Configuration.GetValue("Discovery:Enabled", true)));
builder.Services.AddHostedService<CollectorHost>();

await builder.Build().RunAsync();
return 0;
