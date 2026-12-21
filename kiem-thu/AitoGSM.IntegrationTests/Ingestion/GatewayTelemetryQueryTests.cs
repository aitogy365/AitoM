using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Api.Gateway;
using AitoGSM.Api.ThietLap;
using AitoGSM.Infrastructure.Gateway;
using AitoGSM.Infrastructure.Setup;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AitoGSM.IntegrationTests.Ingestion;

/// <summary>
/// QM-07 (21/12/2026, quy mô 1000 cảm biến): một bản tin telemetry của gateway (1 Z-8AI, 8 kênh GOOD) trước đây tốn ~15 truy vấn cố định +
/// 1 truy vấn / thiết bị + 1 truy vấn ánh xạ (nối 4 bảng) / KÊNH, và LoggersAsync tải MỌI datalogger WECON rồi lọc JSON trong bộ nhớ.
/// Sau QM-07: danh tính / mã dự án / datalogger / kênh lấy từ bộ đệm ngắn hạn, ánh xạ nạp MỘT lần cho cả thiết bị.
/// Đếm số lệnh SQL EF gửi đi trong ProcessTelemetryAsync của bản tin «ấm» (gateway đã có ánh xạ).
/// </summary>
public sealed class GatewayTelemetryQueryTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private static readonly AsyncLocal<StrongBox<List<string>>?> Current = new();
    private static readonly IDisposable Subscription = DiagnosticListener.AllListeners.Subscribe(new ListenerObserver());

    private sealed class ListenerObserver : IObserver<DiagnosticListener>
    {
        public void OnNext(DiagnosticListener l)
        {
            if (l.Name == "Microsoft.EntityFrameworkCore") l.Subscribe(new CommandObserver());
        }
        public void OnCompleted() { }
        public void OnError(Exception error) { }
    }

    private sealed class CommandObserver : IObserver<KeyValuePair<string, object?>>
    {
        public void OnNext(KeyValuePair<string, object?> kv)
        {
            if (kv.Key == "Microsoft.EntityFrameworkCore.Database.Command.CommandExecuting" && Current.Value is { } box)
                lock (box) box.Value!.Add(kv.Value is Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData c ? c.Command.CommandText : "?");
        }
        public void OnCompleted() { }
        public void OnError(Exception error) { }
    }

    private static string Msg(string gw, long seq) => $$"""
    {"schemaVersion":"1.0","messageType":"telemetry","projectId":"DA-01","stationId":"ST07","gatewayId":"{{gw}}","gatewayModel":"WECON-H-AG",
     "bootId":"B1","sequence":{{seq}},"messageId":"{{gw}}-B1-{{seq}}","timestamp":"{{DateTimeOffset.UtcNow.AddSeconds(-5):yyyy-MM-ddTHH:mm:ss.fffZ}}",
     "networkType":"ETHERNET","transportProtocol":"MQTT",
     "devices":[{"deviceId":"Z8-QM07","deviceType":"SENECA_Z8AI","slaveId":1,"communication":{"status":"GOOD","errorCode":null},"status":0,"errors":0,
       "channels":[{{string.Join(",", Enumerable.Range(1, 8).Select(c =>
           $$$"""{"channel":{{{c}}},"register":{{{40002 + c}}},"raw":{{{4000 + 100 * c + seq}}},"quality":"GOOD","scale":{"ess":4000,"ees":20000,"nss":0,"nes":10000,"flags":129}}"""))}}]}]}
    """;

    [PostgresFact]
    public async Task BanTinAm_SoTruyVanGiam_KhongPhuThuocSoKenh()
    {
        var c = fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        c.DefaultRequestHeaders.Add(UserAuth.CsrfHeader, "1");
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(fx.Seed.Admin.Email, SeedData.Password))).StatusCode);
        var gw = await (await c.PostAsJsonAsync($"/api/v1/projects/{fx.Seed.Project}/gateways", new CreateGatewayRequest("QM07GW", "Gateway QM-07", "ST07"))).Content.ReadFromJsonAsync<JsonElement>();
        var gwId = gw.GetProperty("gatewayId").GetGuid();
        var dl = await c.PostAsJsonAsync($"/api/v1/projects/{fx.Seed.Project}/setup/dataloggers",
            new AddDataloggerRequest("SENECA_Z8AI_R02", "Z8-QM07", "Trạm QM-07", null, new ConnectionInput("WECON", gwId, "COM2", 1, 9600, "NONE", 1)));
        Assert.True(dl.IsSuccessStatusCode, await dl.Content.ReadAsStringAsync());

        async Task<(GatewayResult R, List<string> Sql)> Send(long seq)
        {
            await using var scope = fx.Factory.Services.CreateAsyncScope(); // cầu nối MQTT: mỗi bản tin một scope
            var svc = scope.ServiceProvider.GetRequiredService<GatewayService>();
            var g = (await svc.ByTopicAsync("DA-01", "QM07GW", CancellationToken.None))!;
            using var doc = JsonDocument.Parse(Msg("QM07GW", seq));
            var box = new StrongBox<List<string>>([]);
            Current.Value = box;
            try { return (await svc.ProcessTelemetryAsync(g, doc.RootElement, "MQTT", CancellationToken.None), box.Value!); }
            finally { Current.Value = null; }
        }

        var cold = await Send(1); // lần đầu: tự nối 8 kênh
        Assert.Equal((GatewayResultKind.Accepted, 8), (cold.R.Kind, cold.R.Readings));
        await Send(2);
        var warm = await Send(3);
        Assert.Equal((GatewayResultKind.Accepted, 8), (warm.R.Kind, warm.R.Readings));
        GC.KeepAlive(Subscription);
        // Trước QM-07: 24 lệnh (đo tại máy 21/12/2026, 8 lệnh ánh xạ – mỗi kênh một lệnh); sau QM-07: 13 lệnh.
        Assert.True(warm.Sql.Count <= 14, $"Bản tin ấm gửi {warm.Sql.Count} lệnh SQL:\n{string.Join("\n---\n", warm.Sql)}");
        Assert.True(warm.Sql.Count(s => s.Contains("source_mapping_version", StringComparison.Ordinal) && s.Contains("quantity_definition", StringComparison.Ordinal)) <= 1,
            "Ánh xạ phải nạp một lần cho cả thiết bị, không phải một lần mỗi kênh");
        Assert.DoesNotContain(warm.Sql, s => s.Contains("FROM core.datalogger", StringComparison.Ordinal) || s.Contains("FROM ingest.datalogger", StringComparison.Ordinal) || s.Contains("datalogger AS d", StringComparison.Ordinal));
    }
}
