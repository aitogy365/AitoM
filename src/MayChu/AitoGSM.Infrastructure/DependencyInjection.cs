using AitoGSM.Domain.Ingestion;
using AitoGSM.Infrastructure.Ingestion;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AitoGSM.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Đăng ký CSDL và dịch vụ tiếp nhận. Chuỗi kết nối lấy từ cấu hình "ConnectionStrings:Postgres" (không để trong kho mã).</summary>
    public static IServiceCollection AddAitoInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        var cs = config.GetConnectionString("Postgres")
                 ?? throw new InvalidOperationException("Thiếu ConnectionStrings:Postgres (đặt qua biến môi trường, không ghi vào kho mã).");
        services.AddDbContext<AitoDbContext>(o => o
            .UseNpgsql(cs, npg => npg.MigrationsHistoryTable("__ef_migrations_history", "core"))
            .UseSnakeCaseNamingConvention());

        var toleranceMinutes = config.GetValue<int?>("Ingestion:FutureClockToleranceMinutes");
        // AR1 (R04): Production từ chối nguồn SIMULATED (đặt riêng bằng Ingestion:RejectSimulated). Môi trường KiemThu hiện hành: không đổi hành vi.
        var env = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT");
        var rejectSim = config.GetValue<bool?>("Ingestion:RejectSimulated") ?? string.Equals(env, "Production", StringComparison.OrdinalIgnoreCase);
        services.AddSingleton((toleranceMinutes is { } m ? new IngestionPolicy(TimeSpan.FromMinutes(m)) : IngestionPolicy.Default) with { RejectSimulated = rejectSim });
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IngestionService>();
        services.AddScoped<Access.AccessService>();
        services.Configure<Access.DemoOptions>(config.GetSection("Demo")); // WEB-16 tài khoản demo công khai
        services.AddScoped<CongKhai.LeadService>(); // WEB-05: khách liên hệ từ trang công khai
        services.AddHttpClient(CongKhai.LeadService.TelegramClient);
        if (config.GetValue("Gmail:Enabled", false)) services.AddHostedService<Mail.ThuDenGmailWorker>(); // WEB-06: đọc thư hộp Gmail (mặc định tắt)
        services.AddSingleton<Access.MfaService>();
        services.AddScoped<Edge.EdgeService>();

        // ClickHouse (G1-6). Tắt khi chưa cấu hình ClickHouse:Url – tiếp nhận vẫn chạy, outbox chờ (ICD-02 §6).
        var chOptions = config.GetSection("ClickHouse").Get<TimeSeries.ClickHouseOptions>() ?? new TimeSeries.ClickHouseOptions();
        services.AddSingleton(chOptions);
        services.AddSingleton(RetryPolicy.Default);
        services.AddHttpClient<TimeSeries.ClickHouseClient>(c => c.Timeout = TimeSpan.FromSeconds(config.GetValue("ClickHouse:TimeoutSeconds", 30))); // lệnh quản trị dài (xoa-du-an) đặt lớn hơn
        services.AddScoped<TimeSeries.ClickHouseSchema>();
        services.AddScoped<TimeSeries.RawPersistenceService>();
        services.AddScoped<TimeSeries.LatestValueRebuild>();
        services.AddScoped<TimeSeries.DataQueryService>();
        services.AddScoped<TimeSeries.EngineeringQueries>();
        // QM-11: bảng phụ engineering_current cho khoảng dài – mặc định TẮT tới khi nạp ngược xong (TimeSeries__LongRange__UseCurrentTable=true)
        services.AddSingleton(config.GetSection("TimeSeries:LongRange").Get<TimeSeries.LongRangeOptions>() ?? new TimeSeries.LongRangeOptions());
        services.AddScoped<TimeSeries.DataSeriesQueries>();
        services.AddScoped<TimeSeries.EngineeringCurrentBackfill>();
        services.AddScoped<TimeSeries.SpatialValueQueries>();
        services.AddScoped<Engineering.EngineeringService>();
        services.AddScoped<Engineering.RecalcJobService>(); // QM-13: hàng đợi tính lại nền (API xếp việc, thu-nhan chạy)
        services.AddSingleton<Engineering.IRecalcChunkRunner, Engineering.EngineRecalcChunkRunner>();
        services.AddScoped<Setup.SensorSetupService>();
        services.AddScoped<Setup.DiscoveryService>();
        // Truyền dữ liệu về cơ quan quản lý (TT 17/2021 Phụ lục III; TT 64/2025)
        services.AddHttpClient(Transfer.TransferTransport.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(60));
        services.AddSingleton<Transfer.ITransferTransport, Transfer.TransferTransport>();
        services.AddScoped<Transfer.TransferService>();
        services.AddScoped<Setup.TrashService>();
        services.AddScoped<Gateway.GatewayService>();
        // QM-07: bộ đệm tra cứu ngắn hạn cho đường thu nhận gateway (danh tính, mã dự án, datalogger, kênh)
        services.AddSingleton(sp => new Gateway.GatewayLookupCache(sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<IConfiguration>()));
        services.AddSingleton<Gateway.MqttSecret>(); // C2 (R04): mã hóa mật khẩu MQTT khi lưu
        services.AddHostedService<Gateway.MqttSecretMigration>();
        // AR2 (R04, 19/12/2026): Acquisition:Mode = InProcess (mặc định – như cũ) | Api (chỉ web) | Worker (tiến trình «thu-nhan»)
        var mode = Gateway.AcquisitionModes.Of(config);
        var acquire = mode != Gateway.AcquisitionModes.Api;
        // WECON P1/P2: MQTT qua Mosquitto nội bộ (Mqtt:Enabled=true); tắt thì HTTPS (P3/P4) vẫn đủ
        if (config.GetValue("Mqtt:Enabled", false))
        {
            // chế độ Api: cầu nối vẫn nối môi giới nhưng chỉ để gửi lệnh / cấp tài khoản gateway (ReceivesData = false)
            services.AddSingleton<Gateway.MqttGatewayBridge>();
            services.AddSingleton<Gateway.IGatewayMqtt>(sp => sp.GetRequiredService<Gateway.MqttGatewayBridge>());
            services.AddHostedService(sp => sp.GetRequiredService<Gateway.MqttGatewayBridge>());
            if (acquire)
            {
                // USR-M100 (QĐ 26/11/2026, khôi phục 15/12/2026): máy chủ gửi lệnh ACE ADL-200A qua MQTT truyền trong suốt
                services.AddSingleton<Gateway.UsrM100Poller>();
                services.AddSingleton<Gateway.IM100Control>(sp => sp.GetRequiredService<Gateway.UsrM100Poller>());
                services.AddHostedService(sp => sp.GetRequiredService<Gateway.UsrM100Poller>());
            }
            else services.AddSingleton<Gateway.IM100Control, Gateway.RemoteM100Control>();
        }
        else
        {
            services.AddSingleton<Gateway.IGatewayMqtt, Gateway.NoGatewayMqtt>();
            services.AddSingleton<Gateway.IM100Control, Gateway.NoM100Control>();
        }
        if (mode == Gateway.AcquisitionModes.Worker) services.AddHostedService<Gateway.AcquisitionHeartbeat>();
        services.AddScoped<Geo.GeoService>();
        services.AddScoped<Alarms.AlarmService>();
        services.AddScoped<Alarms.AlarmEscalationService>(); // RS-26
        services.AddHttpClient(Alarms.AlarmEscalationService.HttpClientName);
        services.AddScoped<Analytics.AnalyticsService>();
        services.AddScoped<Forecast.ManualEntryService>();
        services.AddScoped<Import.CsvImportService>();
        services.AddScoped<Import.SourceFileStore>(); // Kiến trúc R01 tầng ①: kho tệp gốc theo SHA-256 // Kiến trúc R01 tầng ⓪: nhập tệp CSV / TOA5 / số đo tay
        services.AddScoped<Forecast.ForecastService>();
        services.AddScoped<Forecast.ProblemService>();
        services.AddScoped<BaoCao.ReportBuilder>();
        // Kiến trúc R01 tầng ②: chuông sự kiện PostgreSQL LISTEN/NOTIFY – đánh thức worker ngay khi có số (vòng quét giữ làm lưới an toàn)
        services.AddSingleton(new Events.EventBell(cs));
        services.AddSingleton<Events.ProjectEventHub>();
        services.AddHostedService<Events.EventBellListener>(); // nghe chuông + chuyển sự kiện SSE (mọi tiến trình API)
        // AR2: chế độ Api không chạy worker nền – tiến trình «thu-nhan» chạy (ghi kho, tính kỹ thuật, cảnh báo, truyền dữ liệu, thùng rác, bảo trì)
        if (acquire && chOptions.Enabled && config.GetValue("ClickHouse:WorkerEnabled", true))
        {
            services.AddHostedService<TimeSeries.RawPersistenceWorker>();
            // G3: tính tự động kết quả kỹ thuật (tắt riêng bằng Engineering:WorkerEnabled=false)
            if (config.GetValue("Engineering:WorkerEnabled", true)) services.AddHostedService<Engineering.EngineeringWorker>();
            // QM-13: tính lại sau khi sửa hệ số / zero – chạy nền, không trong yêu cầu HTTP (tắt riêng bằng Recalc:WorkerEnabled=false)
            if (config.GetValue("Recalc:WorkerEnabled", true)) services.AddHostedService<Engineering.RecalcJobWorker>();
            // ALM-R01: đánh giá vượt ngưỡng (tắt riêng bằng Alarms:WorkerEnabled=false)
            if (config.GetValue("Alarms:WorkerEnabled", true)) services.AddHostedService<Alarms.AlarmWorker>();
            // RS-26: gửi leo thang EMAIL / TELEGRAM (tắt riêng bằng Alarms:EscalationEnabled=false)
            if (config.GetValue("Alarms:WorkerEnabled", true) && config.GetValue("Alarms:EscalationEnabled", true)) services.AddHostedService<Alarms.AlarmEscalationWorker>();
            if (config.GetValue("Transfer:WorkerEnabled", true)) services.AddHostedService<Transfer.TransferWorker>();
            // Thùng rác: tự xóa vĩnh viễn sau 30 ngày (tắt bằng Trash:AutoPurge=false)
            if (config.GetValue("Trash:AutoPurge", true)) services.AddHostedService<Setup.TrashWorker>();
            // F4 (R04): tự tạo việc «Xác minh lỗi» khi thiết bị truyền tin mất liên lạc quá N chu kỳ (tắt bằng Maintenance:AutoOfflineTask=false)
            if (config.GetValue("Maintenance:AutoOfflineTask", true)) services.AddHostedService<Maintenance.OfflineMaintenanceWorker>();
        }
        return services;
    }
}
