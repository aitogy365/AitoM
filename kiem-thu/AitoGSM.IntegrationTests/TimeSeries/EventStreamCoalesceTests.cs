using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using AitoGSM.Api.Access;
using AitoGSM.Infrastructure.Events;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;

namespace AitoGSM.IntegrationTests.TimeSeries;

/// <summary>
/// QM-10 đầu-cuối với PostgreSQL THẬT: 200 NOTIFY aito_value cho một dự án (như một lượt tính 3000 công thức trước QM-09) → luồng SSE chỉ nhận vài sự kiện
/// «value» (tối đa 1 / dự án / giây + sự kiện cuối), «alarm» vẫn tới ngay.
/// </summary>
public sealed class EventStreamCoalesceTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private async Task NotifyAsync(string channel, string payload)
    {
        await using var conn = new NpgsqlConnection(fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand("SELECT pg_notify(@c, @p)", conn);
        cmd.Parameters.AddWithValue("c", channel);
        cmd.Parameters.AddWithValue("p", payload);
        await cmd.ExecuteNonQueryAsync();
    }

    [PostgresFact]
    public async Task NhieuNotifyValue_SseGopLai_AlarmKhongTre()
    {
        var c = fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true, AllowAutoRedirect = false });
        c.DefaultRequestHeaders.Add(UserAuth.CsrfHeader, "1");
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(fx.Seed.Viewer.Email, SeedData.Password))).StatusCode);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        using var res = await c.GetAsync("/api/v1/stream", HttpCompletionOption.ResponseHeadersRead, cts.Token);
        using var reader = new StreamReader(await res.Content.ReadAsStreamAsync(cts.Token));
        var events = new List<(string Kind, TimeSpan At)>();
        var clock = Stopwatch.StartNew();
        var pump = Task.Run(async () =>
        {
            try
            {
                while (await reader.ReadLineAsync(cts.Token) is { } line)
                    if (line.StartsWith("event: ", StringComparison.Ordinal)) lock (events) events.Add((line[7..], clock.Elapsed));
            }
            catch (OperationCanceledException) { }
            catch (IOException) { }
        });
        int Count(string kind) { lock (events) return events.Count(e => e.Kind == kind); }

        // đồng bộ: chờ bộ nghe LISTEN sẵn sàng (gửi alarm tới khi nhận được)
        for (var i = 0; i < 40 && Count("alarm") == 0; i++) { await NotifyAsync(EventBell.AlarmChanged, ""); await Task.Delay(250); }
        Assert.True(Count("alarm") > 0, "bộ nghe chưa sẵn sàng");
        await Task.Delay(ProjectEventGate.ValueWindow * 2);
        var alarmsBefore = Count("alarm");

        var sw = Stopwatch.StartNew();
        for (var i = 0; i < 200; i++) await NotifyAsync(EventBell.Value, fx.Seed.Project.ToString());   // mỗi lệnh một giao dịch → PostgreSQL không tự gộp
        var sendSeconds = sw.Elapsed.TotalSeconds;
        var alarmSent = clock.Elapsed;
        await NotifyAsync(EventBell.AlarmChanged, fx.Seed.Project.ToString());
        await Task.Delay(ProjectEventGate.ValueWindow * 2.5);
        cts.Cancel();
        await pump;

        var values = Count("value");
        Assert.True(values >= 1, "phải nhận ít nhất một sự kiện value (sự kiện cuối không mất)");
        Assert.True(values <= Math.Ceiling(sendSeconds / ProjectEventGate.ValueWindow.TotalSeconds) + 2,
            $"200 NOTIFY trong {sendSeconds:F2} s → nhận {values} sự kiện value (phải gộp ≤ 1 / giây)");
        List<(string Kind, TimeSpan At)> alarms;
        lock (events) alarms = [.. events.Where(e => e.Kind == "alarm").Skip(alarmsBefore)];
        var alarm = Assert.Single(alarms);
        Assert.True(alarm.At - alarmSent < TimeSpan.FromSeconds(1), $"alarm trễ {(alarm.At - alarmSent).TotalMilliseconds:F0} ms");
    }
}
