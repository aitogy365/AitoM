using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Api.BanDo;
using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.Setup;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.ThietLap;

/// <summary>Model: loại gateway (USR-M100 / USR-M300 / WECON) tách riêng khỏi Name (BUG-1, 15/12/2026 – trước đây ghép "{Model} {Name}" → "USR-M100 USR-M100 1").</summary>
public sealed record ConnLink(string Kind, string? Name, string State, string Reason, DateTimeOffset? LastSeenAt, string? Model = null);
public sealed record ConnSensor(Guid PointId, string Name, string State, string Reason, double? Value, string? Unit, DateTimeOffset? At);
public sealed record ConnDatalogger(Guid DataloggerId, string Model, string Serial, ConnLink Link, string State, string Reason, DateTimeOffset? HeartbeatAt,
    int PollSeconds, IReadOnlyList<ConnSensor> Sensors);
public sealed record ConnCheck(DateTimeOffset At, string State, string Summary, IReadOnlyList<ConnDatalogger> Dataloggers);

/// <summary>
/// Kiểm tra kết nối sau khi khai báo (chủ dự án 27/11/2026: "sau khi kết thúc khai báo cần biết AitoGSM đã kết nối được với các cảm biến
/// và datalogger chưa"). Ba tầng, mỗi tầng một trạng thái + lý do dễ hiểu:
///  1. Đường truyền: máy thu thập (báo về ≤ 5 phút) hoặc USR-M300 / gateway;
///  2. Datalogger: lượt đọc gần nhất của máy thu thập (thiết bị được hỏi) hoặc bản tin gần nhất (thiết bị tự gửi) – cùng logic Bản đồ / Tổng quan;
///  3. Cảm biến: số đo gần nhất trong 3 chu kỳ đo, kèm lý do khi chưa có (chờ hệ số, ngoài dải…).
/// Kết luận chung: OK (đủ cả) · WAITING (chưa có lỗi, đang chờ lượt đọc/số đo đầu tiên) · PROBLEM (có tầng lỗi – nêu cái đầu tiên cần sửa).
/// </summary>
public static class ConnectionCheckEndpoints
{
    public static readonly TimeSpan MachineSilence = TimeSpan.FromMinutes(5);

    public static IEndpointRouteBuilder MapConnectionCheckEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization();
        g.MapGet("/projects/{projectId:guid}/setup/connection", async (HttpContext http, Guid projectId, AitoDbContext db, SensorSetupService svc, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            if (!await db.Projects.AnyAsync(x => x.ProjectId == projectId, ct)) return ApiProblem.NotFound(http);
            var now = clock.GetUtcNow();
            var loggers = await svc.ProjectAsync(projectId, ct);
            var health = await db.CollectorHealth.AsNoTracking().Where(h => h.ProjectId == projectId).ToListAsync(ct);
            var mine = await db.SourceIdentities.AsNoTracking().Where(x => x.ProjectId == projectId && x.Status == "active").Select(x => (Guid?)x.SourceIdentityId).ToListAsync(ct);
            // một máy – nhiều dự án (28/11/2026): mỗi danh tính liên kết của máy là một dòng
            var machines = await (from l in db.EdgeMachineIdentities.AsNoTracking()
                                  join m in db.EdgeMachines.AsNoTracking() on l.MachineId equals m.MachineId
                                  select new { SourceIdentityId = (Guid?)l.SourceIdentityId, m.Hostname, m.LastSeenAt }).ToListAsync(ct);
            // Datalogger không ghi máy cụ thể → mọi máy thu thập của dự án đều đọc (EdgeService) → xét các máy đó, mới nhất trước.
            var gateways = await db.Gateways.AsNoTracking().Where(x => x.ProjectId == projectId && x.DeletedAt == null).Select(x => new { x.GatewayId, x.SourceIdentityId, x.Name, x.Model, x.LastSeenAt, x.MqttConnectedAt, x.MqttDisconnectedAt }).ToListAsync(ct);
            return Results.Ok(Build(now, loggers, health,
                sid => machines.Where(m => sid is null ? mine.Contains(m.SourceIdentityId) : m.SourceIdentityId == sid).OrderByDescending(m => m.LastSeenAt)
                    .Select(m => (m.Hostname, m.LastSeenAt)).FirstOrDefault(),
                (gid, sid) => gateways.Where(x => x.GatewayId == gid || (sid is not null && x.SourceIdentityId == sid)).Select(x => ((string?)x.Name, (string?)x.Model, x.LastSeenAt)).FirstOrDefault(),
                (gid, sid) => gateways.Where(x => x.GatewayId == gid || (sid is not null && x.SourceIdentityId == sid))
                    .Select(x => AitoGSM.Domain.Gateway.GatewayPresence.Online(x.MqttConnectedAt, x.MqttDisconnectedAt) ? x.MqttConnectedAt : null).FirstOrDefault()));
        });
        return app;
    }

    /// <summary>Lý do gateway chưa / không gửi về – theo loại (BUG-1): USR-M100 truyền trong suốt (máy chủ hỏi), không có Node-RED; USR-M300 / WECON chạy chương trình gateway.</summary>
    public static string GatewaySilent(string name, string? model, DateTimeOffset now, DateTimeOffset? lastSeen) => model == AitoGSM.Domain.Gateway.UsrM100.Model
        ? lastSeen is { } l
            ? $"{name} không gửi về từ {Ago(now, l)} – kiểm tra nguồn, SIM/4G và cấu hình MQTT (Subscribe tắt «kèm Topic»)."
            : $"{name} chưa gửi về lần nào – nạp cấu hình MQTT TLS và truyền trong suốt theo «Thông số cài đặt», rồi khởi động lại M100."
        : lastSeen is { } l2
            ? $"{name} không gửi về từ {Ago(now, l2)} – kiểm tra nguồn, SIM/mạng và chương trình Node-RED."
            : $"{name} chưa gửi về lần nào – nạp chương trình Node-RED và cấu hình MQTT.";

    public static ConnCheck Build(DateTimeOffset now, IReadOnlyList<SensorSetupService.DataloggerView> loggers, List<CollectorHealth> health,
        Func<Guid?, (string Hostname, DateTimeOffset LastSeenAt)> machineOf, Func<Guid?, Guid?, (string? Name, string? Model, DateTimeOffset? LastSeenAt)> gatewayOf,
        Func<Guid?, Guid?, DateTimeOffset?>? mqttSince = null)
    {
        var list = new List<ConnDatalogger>();
        foreach (var d in loggers)
        {
            var c = d.Connection is { ValueKind: JsonValueKind.Object } o ? o : default;
            string? S(string k) => c.ValueKind == JsonValueKind.Object && c.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            Guid? G(string k) => Guid.TryParse(S(k), out var x) ? x : null;
            var poll = c.ValueKind == JsonValueKind.Object && c.TryGetProperty("pollSeconds", out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var pv) && pv > 0 ? pv : 300;
            var via = S("via");

            // 1. Đường truyền
            ConnLink link;
            if (via == Connections.Collector)
            {
                var m = machineOf(G("sourceIdentityId"));
                link = m.Hostname is null
                    ? new("COLLECTOR", null, "NONE", "Chưa có máy thu thập nào nhận datalogger này – bật phần mềm thu thập trên máy tính cắm datalogger: máy thấy đúng cổng + địa chỉ là tự gán trong khoảng 1 phút (hoặc chọn máy ở bước 3. Truyền tin).", null)
                    : now - m.LastSeenAt <= MachineSilence
                        ? new("COLLECTOR", m.Hostname, "ONLINE", $"Máy thu thập {m.Hostname} đang chạy", m.LastSeenAt)
                        : new("COLLECTOR", m.Hostname, "OFFLINE", $"Máy thu thập {m.Hostname} không báo về từ {Ago(now, m.LastSeenAt)} – máy tắt, phần mềm thu thập không chạy hoặc mất Internet.", m.LastSeenAt);
            }
            else if (via is not null)
            {
                var gw = gatewayOf(G("gatewayId"), G("sourceIdentityId"));
                // N2 (R04): môi giới báo gateway đang kết nối MQTT → «trực tuyến» ngay, kèm tình trạng datalogger tách riêng
                var since = gw.Name is null ? null : mqttSince?.Invoke(G("gatewayId"), G("sourceIdentityId"));
                var answering = gw.LastSeenAt is { } la && now - la <= TimeSpan.FromSeconds(Math.Max(3 * poll, MachineSilence.TotalSeconds));
                link = gw.Name is null ? new("GATEWAY", null, "NONE", "Chưa gán bộ truyền tin – chọn ở bước 3. Truyền tin rồi Lưu.", null)
                    : answering
                        ? new("GATEWAY", gw.Name, "ONLINE", $"{gw.Name} đang gửi về", gw.LastSeenAt, gw.Model)
                    : since is { } sc
                        ? new("GATEWAY", gw.Name, "ONLINE", $"{gw.Name} trực tuyến (đã kết nối MQTT lúc {sc:yyyy-MM-dd HH:mm} UTC) – datalogger "
                            + (gw.LastSeenAt is { } l0 ? $"không trả lời từ {Ago(now, l0)}." : "chưa trả lời lần nào."), sc, gw.Model)
                        : new("GATEWAY", gw.Name, gw.LastSeenAt is null ? "NONE" : "OFFLINE", GatewaySilent(gw.Name, gw.Model, now, gw.LastSeenAt), gw.LastSeenAt, gw.Model);
            }
            else link = new("NONE", null, "NONE", "Chưa chọn cách truyền tin – chọn ở bước 3. Truyền tin.", null);

            // 2. Datalogger (cùng logic Bản đồ / Tổng quan)
            var dev = PointHealth.Device(health, d.Serial, poll, now);
            var (state, reason) = dev.State switch
            {
                "ONLINE" => ("ONLINE", dev.Comm is null ? dev.Reason : "Đã đọc được datalogger"),
                // N1 (R04): gateway chưa trực tuyến thì không quy lỗi cho datalogger
                PointHealth.WaitingGateway => ("WAITING", $"Chờ gateway – {dev.Reason}. Xử lý đường truyền trước (mục 1), datalogger chưa được hỏi."),
                "DEVICE_ERROR" when link.State != "ONLINE" => ("WAITING", $"Chờ gateway – {link.Reason}"),
                "DEVICE_ERROR" => ("ERROR", Explain(dev.Comm, dev.Reason)),
                "OFFLINE" => ("OFFLINE", dev.Reason),
                _ => link.State == "ONLINE"
                    ? ("WAITING", $"Đường truyền đã sẵn sàng, đang chờ lượt đọc đầu tiên (đo mỗi {Cycle(poll)}).")
                    : ("WAITING", "Chưa có lượt đọc nào – xử lý đường truyền trước."),
            };

            // 3. Cảm biến
            var maxAge = TimeSpan.FromSeconds(3 * poll);
            var sensors = d.Sensors.Select(s =>
            {
                var sig = s.Signals.FirstOrDefault();
                if (sig?.Value is { } v && sig.At is { } at)
                {
                    if (now - at > maxAge) return new ConnSensor(s.PointId, s.Name, "LATE", $"Số cuối lúc {at:yyyy-MM-dd HH:mm} UTC – quá 3 chu kỳ đo chưa có số mới", v, sig.Unit, at);
                    return sig.Quality is null or "VALID"
                        ? new ConnSensor(s.PointId, s.Name, "OK", "Đã có số đo", v, sig.Unit, at)
                        : new ConnSensor(s.PointId, s.Name, "SUSPECT", sig.Reason ?? "Số đo nghi vấn", v, sig.Unit, at);
                }
                if (sig?.Raw is { } raw && sig.At is { } rat && now - rat <= maxAge)
                    return new ConnSensor(s.PointId, s.Name, "RAW_ONLY", $"Đã nhận số gốc {raw.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)} {sig.RawUnit} – {sig.Reason ?? "chưa tính được giá trị (thiếu hệ số / zero?)"}", null, sig.Unit, rat);
                return new ConnSensor(s.PointId, s.Name, "NO_DATA", sig?.Reason ?? "Chưa có số đo", null, sig?.Unit, null);
            }).ToList();
            list.Add(new ConnDatalogger(d.DataloggerId, d.Model, d.Serial, link, state, reason, dev.Heartbeat, poll, sensors));
        }

        // Kết luận chung – lỗi đầu tiên cần sửa theo thứ tự đường truyền → datalogger → cảm biến
        var all = list.SelectMany(x => x.Sensors).ToList();
        var okS = all.Count(s => s.State == "OK");
        var problem = list.Where(x => x.Link.State is "OFFLINE" or "NONE").Select(x => $"{x.Model} {x.Serial}: {x.Link.Reason}")
            .Concat(list.Where(x => x.State is "ERROR" or "OFFLINE").Select(x => $"{x.Model} {x.Serial}: {x.Reason}"))
            .Concat(list.Where(x => x.State == "ONLINE").SelectMany(x => x.Sensors.Where(s => s.State is "LATE" or "SUSPECT" or "RAW_ONLY").Select(s => $"{s.Name}: {s.Reason}")))
            .FirstOrDefault();
        var (st, summary) = list.Count == 0 ? ("WAITING", "Chưa khai báo datalogger nào.")
            : problem is not null ? ("PROBLEM", problem)
            : list.All(x => x.State == "ONLINE") && okS == all.Count ? ("OK", $"Đã kết nối: {list.Count}/{list.Count} datalogger, {okS}/{all.Count} cảm biến có số đo.")
            : ("WAITING", $"Đang chờ số đo: {list.Count(x => x.State == "ONLINE")}/{list.Count} datalogger đã đọc được, {okS}/{all.Count} cảm biến có số đo.");
        return new ConnCheck(now, st, summary, list);
    }

    /// <summary>Mã lỗi truyền thông của máy thu thập (CommCodes) → việc cần làm tại hiện trường.</summary>
    public static string Explain(JsonElement? comm, string fallback)
    {
        var code = comm is { ValueKind: JsonValueKind.Object } c && c.TryGetProperty("code", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        var err = comm is { ValueKind: JsonValueKind.Object } c2 && c2.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;
        // ADL-200A (giao thức ASCII của ACE, KHÔNG phải Modbus – N1): gợi ý riêng, không dùng cụm "địa chỉ slave"
        var ace = comm is { ValueKind: JsonValueKind.Object } c3 && c3.TryGetProperty("logger", out _) && c3.TryGetProperty("measureMs", out _);
        if (ace && code is "TIMEOUT" or "NO_MES_LINE")
            return "ADL-200A không trả lời – kiểm tra nguồn datalogger, dây A/B, ID logger (DIP 3–5), DIP 2 = OFF, cổng 38400-8-N-1; trên USR-M100: Subscribe chọn «Without Topic»."
                + (err is null ? "" : $" ({code}: {err})");
        if (code is "WAITING_GATEWAY" or "GATEWAY_OFFLINE") return err ?? "Chờ gateway – datalogger chưa được hỏi.";
        var hint = code switch
        {
            "PORT_NOT_FOUND" => "Máy thu thập không thấy cổng COM đã chọn – kiểm tra cáp USB-RS485 đã cắm, hoặc chọn lại cổng ở bước 3.",
            "PORT_IN_USE" => "Cổng COM đang bị phần mềm khác mở – tắt phần mềm đó (phần mềm hãng, terminal…).",
            "PORT_DISCONNECTED" => "Cáp USB-RS485 vừa bị rút / mất kết nối – cắm lại.",
            "RECONNECT_WAIT" => "Đang chờ để mở lại cổng COM (vừa mất kết nối).",
            "SETTINGS_CONFLICT" => "Hai datalogger dùng chung cổng nhưng khác tốc độ / parity – đặt giống nhau.",
            "TIMEOUT" => "Datalogger không trả lời – kiểm tra nguồn datalogger, dây A/B, địa chỉ slave và tốc độ baud / parity.",
            "PARTIAL_FRAME" or "CRC_ERROR" or "BAD_FRAME" => "Phản hồi bị lỗi / nhiễu – kiểm tra dây RS-485, điện trở đầu cuối, tốc độ baud.",
            "WRONG_SLAVE" => "Một thiết bị khác trả lời – kiểm tra địa chỉ slave.",
            "MODBUS_EXCEPTION" => "Datalogger từ chối lệnh đọc – kiểm tra đúng loại datalogger.",
            _ => null,
        };
        return hint is null ? (err ?? fallback) : err is null ? hint : $"{hint} ({code}: {err})";
    }

    private static string Ago(DateTimeOffset now, DateTimeOffset t)
    {
        var m = (int)Math.Round((now - t).TotalMinutes);
        return m < 60 ? $"{m} phút trước" : m < 2880 ? $"{m / 60} giờ trước" : $"{m / 1440} ngày trước";
    }

    private static string Cycle(int s) => s % 3600 == 0 ? $"{s / 3600} giờ" : s % 60 == 0 ? $"{s / 60} phút" : $"{s} giây";
}
