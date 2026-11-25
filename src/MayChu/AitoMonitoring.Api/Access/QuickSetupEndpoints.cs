using System.Text.Json;
using AitoMonitoring.Contracts.Edge;
using AitoMonitoring.Infrastructure.Access;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Api.Access;

public sealed record QuickZ8AiRequest(string SerialNumber, int[] Channels, string Port, int BaudRate, string Parity, int StopBits, int UnitId,
    int? PollSeconds, string? Reason);
public sealed record QuickChannelResult(int Channel, string MeasurementCode, string Status);
public sealed record QuickZ8AiResult(Guid DataloggerId, Guid StationId, string StationCode, Guid SourceIdentityId, string? NewToken,
    IReadOnlyList<QuickChannelResult> Channels, IReadOnlyList<string> Steps);

/// <summary>
/// Thiết lập nhanh Seneca Z-8AI (Menu 05): người dùng chỉ nhập serial, thông số RS485 và tích kênh có cảm biến.
/// Phần bên trong tự làm trong MỘT giao dịch, một nhật ký kiểm toán: trạm mặc định, thiết bị + hồ sơ + kết nối, gán trạm,
/// đủ 8 kênh "1"…"8", đại lượng dòng điện (mA), mỗi kênh một phép đo "&lt;serial&gt;-K&lt;n&gt;", danh tính collector (cấp token nếu dự án chưa có), nối kênh.
/// Chạy lại được (idempotent): phần đã có thì giữ, chỉ bổ sung phần thiếu.
/// </summary>
public static class QuickSetupEndpoints
{
    private const string Profile = "SENECA_Z8AI_R02";
    private static readonly int[] Bauds = [1200, 2400, 4800, 9600, 14400, 19200, 38400, 57600, 115200];

    public static IEndpointRouteBuilder MapQuickSetupEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization().RequireCsrfHeaderOnWrites();
        g.MapPost("/projects/{projectId:guid}/quick-setup/z8ai", async (HttpContext http, Guid projectId, QuickZ8AiRequest r, AitoDbContext db,
            AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            if (!await db.Projects.AnyAsync(p => p.ProjectId == projectId, ct)) return ApiProblem.NotFound(http);

            var serial = r.SerialNumber?.Trim() ?? "";
            var channels = (r.Channels ?? []).Distinct().Order().ToArray();
            var errors = new List<string>();
            if (serial.Length is 0 or > 64) errors.Add("Nhập số serial của Z-8AI (ghi trên tem thiết bị).");
            if (channels.Length == 0) errors.Add("Tích ít nhất một kênh có cảm biến.");
            if (channels.Any(c => c is < 1 or > 8)) errors.Add("Z-8AI có kênh 1–8.");
            if (string.IsNullOrWhiteSpace(r.Port)) errors.Add("Nhập cổng COM (vd. COM4).");
            if (!Bauds.Contains(r.BaudRate)) errors.Add("Baud rate không hợp lệ.");
            if (r.Parity is not ("None" or "Even" or "Odd")) errors.Add("Parity phải là None/Even/Odd.");
            if (r.StopBits is not (1 or 2)) errors.Add("Stop bits phải là 1 hoặc 2.");
            if (r.UnitId is < 1 or > 247) errors.Add("Địa chỉ slave 1–247.");
            var poll = r.PollSeconds ?? 60;
            if (poll is < 1 or > 86400) errors.Add("Chu kỳ đọc 1–86400 giây.");
            var profile = await db.DeviceProfiles.AsNoTracking().SingleOrDefaultAsync(p => p.Code == Profile, ct);
            if (profile is null) errors.Add($"Thiếu hồ sơ thiết bị {Profile} trên máy chủ.");
            if (errors.Count > 0) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chưa thiết lập được.", errors);

            var now = clock.GetUtcNow();
            var reason = string.IsNullOrWhiteSpace(r.Reason) ? "Thiết lập nhanh Z-8AI" : r.Reason.Trim();
            var actor = scope.AccountId.ToString();
            var steps = new List<string>();
            await using var tx = await db.Database.BeginTransactionAsync(ct);

            // 1. Thiết bị (tìm theo hãng + model + serial)
            var d = await db.Dataloggers.SingleOrDefaultAsync(x => x.Manufacturer == "Seneca" && x.ModelCode == "Z-8AI" && x.SerialNumber == serial, ct);
            if (d is null)
            {
                d = new Datalogger { DataloggerId = Guid.CreateVersion7(), Manufacturer = "Seneca", ModelCode = "Z-8AI", SerialNumber = serial };
                db.Dataloggers.Add(d);
                steps.Add($"Tạo thiết bị Z-8AI {serial}");
            }
            d.ProfileCode = Profile;
            d.Transport = Transports.Rs485;
            d.ConnectionConfig = JsonSerializer.SerializeToDocument(new
            {
                port = r.Port.Trim().ToUpperInvariant(), baudRate = r.BaudRate, dataBits = 8, parity = r.Parity, stopBits = r.StopBits,
                unitId = r.UnitId, pollSeconds = poll, timeoutMs = 500,
            });
            steps.Add($"Kết nối RS485 {r.Port.Trim().ToUpperInvariant()} {r.BaudRate} 8{r.Parity[0]}{r.StopBits} slave {r.UnitId}, đọc mỗi {poll} s");
            await db.SaveChangesAsync(ct);

            // 2. Trạm: thiết bị đang ở trạm của dự án này → giữ; ở dự án khác → dừng; chưa có → trạm đầu tiên hoặc tạo "TRAM-1"
            var current = await (from a in db.StationDeviceAssignments
                                 join s in db.Stations on a.StationId equals s.StationId
                                 where a.DeviceKind == "DATALOGGER" && a.DeviceId == d.DataloggerId && a.SupersededAt == null
                                       && a.EffectiveFrom <= now && (a.EffectiveTo == null || a.EffectiveTo > now)
                                 select s).FirstOrDefaultAsync(ct);
            if (current is not null && current.ProjectId != projectId)
                return ApiProblem.Of(http, 409, "DEVICE_IN_OTHER_PROJECT", $"Z-8AI {serial} đang thuộc trạm {current.Code} của dự án khác. Tháo khỏi dự án đó trước.");
            var station = current ?? await db.Stations.Where(s => s.ProjectId == projectId).OrderBy(s => s.Code).FirstOrDefaultAsync(ct);
            if (station is null)
            {
                station = new Station { StationId = Guid.CreateVersion7(), ProjectId = projectId, Code = "TRAM-1", Name = "Trạm 1" };
                db.Stations.Add(station);
                steps.Add("Tạo trạm TRAM-1");
            }
            if (current is null)
            {
                db.StationDeviceAssignments.Add(new StationDeviceAssignment
                {
                    AssignmentId = Guid.CreateVersion7(), StationId = station.StationId, DeviceKind = "DATALOGGER", DeviceId = d.DataloggerId,
                    EffectiveFrom = now, RecordedAt = now, ChangeReason = reason, ChangedBy = actor,
                });
                steps.Add($"Gán thiết bị vào trạm {station.Code}");
            }

            // 3. Đủ 8 kênh "1"…"8"
            var existing = await db.PhysicalChannels.Where(c => c.DataloggerId == d.DataloggerId).ToListAsync(ct);
            var byCode = existing.ToDictionary(c => c.ChannelCode, StringComparer.Ordinal);
            var added = 0;
            for (var n = 1; n <= 8; n++)
                if (!byCode.ContainsKey(n.ToString()))
                {
                    var c = new PhysicalChannel { ChannelId = Guid.CreateVersion7(), DataloggerId = d.DataloggerId, ChannelCode = n.ToString(), SignalKind = "AI" };
                    db.PhysicalChannels.Add(c); byCode[c.ChannelCode] = c; added++;
                }
            if (added > 0) steps.Add($"Tạo {added} kênh");

            // 4. Đại lượng dòng điện (mA) – dùng lại nếu đã có
            var q = await db.QuantityDefinitions.Where(x => x.Dimension == "current" && x.CanonicalUnit == "mA").OrderBy(x => x.Code).FirstOrDefaultAsync(ct);
            if (q is null)
            {
                var code = await db.QuantityDefinitions.AnyAsync(x => x.Code == "DONG_DIEN", ct) ? "DONG_DIEN_MA" : "DONG_DIEN";
                q = new QuantityDefinition { QuantityId = Guid.CreateVersion7(), Code = code, Dimension = "current", CanonicalUnit = "mA" };
                db.QuantityDefinitions.Add(q);
                steps.Add($"Tạo đại lượng {code} (mA)");
            }

            // 5. Danh tính collector của dự án – dùng cái mới nhất đang hoạt động; chưa có thì cấp mới (token trả về một lần)
            await db.SaveChangesAsync(ct);
            var identity = await db.SourceIdentities.Where(s => s.ProjectId == projectId && s.Status == "active").OrderByDescending(s => s.SourceIdentityId).FirstOrDefaultAsync(ct);
            string? token = null;
            Guid identityId;
            if (identity is null)
            {
                // QĐ 25/11: không còn mã kết nối – tạo danh tính chờ; máy thu thập tự đăng ký rồi được Gán ở "Phát hiện thiết bị".
                var waiting = new SourceIdentity { SourceIdentityId = Guid.CreateVersion7(), ProjectId = projectId, DisplayName = $"Máy trạm {station.Code}",
                    SecretHash = AitoMonitoring.Infrastructure.Setup.SensorSetupService.Unusable() };
                db.SourceIdentities.Add(waiting);
                identityId = waiting.SourceIdentityId;
                steps.Add("Tạo máy thu thập chờ gán");
            }
            else identityId = identity.SourceIdentityId;

            // 6. Mỗi kênh tích: một phép đo riêng + nối kênh (đã nối thì giữ nguyên)
            var results = new List<QuickChannelResult>();
            foreach (var n in channels)
            {
                var ch = byCode[n.ToString()];
                var linked = await (from m in db.SourceMappingVersions
                                    join me in db.Measurements on m.MeasurementId equals me.MeasurementId
                                    where m.ChannelId == ch.ChannelId && m.SupersededAt == null && (m.EffectiveTo == null || m.EffectiveTo > now)
                                    select me.Code).FirstOrDefaultAsync(ct);
                if (linked is not null) { results.Add(new(n, linked, "Đã nối từ trước")); continue; }

                var mcode = $"{serial}-K{n}";
                var meas = await db.Measurements.SingleOrDefaultAsync(x => x.ProjectId == projectId && x.Code == mcode, ct);
                if (meas is null)
                {
                    meas = new Measurement { MeasurementId = Guid.CreateVersion7(), ProjectId = projectId, QuantityId = q.QuantityId, Code = mcode };
                    db.Measurements.Add(meas);
                }
                else if (await StationEndpoints.MeasurementInUseAsync(db, meas.MeasurementId, now, null, ct) is { } used)
                    return ApiProblem.Of(http, 409, "MEASUREMENT_IN_USE", used);
                var src = new SignalSource { SignalSourceId = Guid.CreateVersion7(), ProjectId = projectId, SourceIdentityId = identityId, Kind = "VIA_CHANNEL" };
                db.SignalSources.Add(src);
                await db.SaveChangesAsync(ct);
                db.SourceMappingVersions.Add(new SourceMappingVersion
                {
                    MappingVersionId = Guid.CreateVersion7(), SignalSourceId = src.SignalSourceId, MeasurementId = meas.MeasurementId, ChannelId = ch.ChannelId,
                    EffectiveFrom = now, RecordedAt = now, Revision = 1, ChangeReason = reason, ChangedBy = actor,
                });
                results.Add(new(n, mcode, "Mới nối"));
            }
            steps.Add($"Nối {results.Count(x => x.Status == "Mới nối")} kênh vào phép đo riêng");

            svc.Audit(actor, "quick_setup.z8ai", "datalogger", d.DataloggerId, projectId,
                new { serial, channels, r.Port, r.BaudRate, r.Parity, r.StopBits, r.UnitId, poll, station = station.Code, steps, reason }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new QuickZ8AiResult(d.DataloggerId, station.StationId, station.Code, identityId, token, results, steps));
        });
        return app;
    }
}
