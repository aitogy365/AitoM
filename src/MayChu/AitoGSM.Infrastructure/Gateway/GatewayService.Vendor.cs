using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AitoGSM.Contracts.Ingestion;
using AitoGSM.Domain.Gateway;
using AitoGSM.Infrastructure.Ingestion;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AitoGSM.Infrastructure.Gateway;

/// <summary>Kết quả xử lý một bản tin của hãng. Status: ACCEPTED / DUPLICATE / LEARNING / QUARANTINED / RETRY.</summary>
public sealed record VendorOutcome(GatewayResultKind Kind, string Status, int Readings, IReadOnlyList<string> Errors, IReadOnlyList<string> Unmapped);

/// <summary>
/// G1 (MQTT đa định dạng) + G2 (HTTP mở) – Thiết kế "Kênh truyền dữ liệu" 15/12/2026 §2–3, dùng chung bộ đọc G0 (<see cref="VendorPayloadParser"/>).
/// Gateway loại "GENERIC": hiện trường chỉ điền Host/Port/User/Password/Topic (MQTT) hoặc URL/Token (HTTP) do hệ thống sinh.
/// Luồng: bản gốc vào kho (RawArtifact, SHA-256) → chưa có mẫu: giữ bản tin, "học" trường (PENDING_PROFILE) → có mẫu: đọc → kênh của datalogger
/// gắn gateway (thiếu kênh thì tạo) → ánh xạ tự nối như gateway WECON (MappingAsync) → lô chuẩn vào IngestionService SẴN CÓ.
/// Đọc lỗi → QUARANTINED (giữ nguyên bản gốc, xử lý lại được sau khi sửa mẫu). Không có đường xử lý song song, không thay giá trị lỗi bằng 0.
/// </summary>
public sealed partial class GatewayService
{
    public const string VendorAdapter = "VENDOR_PAYLOAD";
    public const string VendorKey = "vendor", IngestTokenKey = "ingestToken", TokenInUrlKey = "allowTokenInUrl", PlainKey = "allowPlain", CustomTopicKey = "customTopic";
    /// <summary>Giá trị có thời gian quá mốc này so với giờ máy chủ bị loại (đồng hồ thiết bị sai) – không ghi số ở tương lai.</summary>
    public static readonly TimeSpan VendorFutureTolerance = TimeSpan.FromMinutes(10);

    public static JsonObject DefaultVendorConfig() => new()
    {
        [IngestTokenKey] = NewIngestToken(),
        [TokenInUrlKey] = false, // QĐ 15/12/2026: token trong URL chỉ bật theo từng thiết bị
        [PlainKey] = false,      // QĐ 15/12/2026: cổng không mã hóa (MQTT 1883 / HTTP 80) mặc định tắt
    };

    public static string NewIngestToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Quyền MQTT của gateway GENERIC: chỉ gửi vào "{topicBase}/data" và (nếu có) topic tùy chỉnh gắn với chính tài khoản này.</summary>
    public static JsonArray VendorAcls(string topicBase, string? customTopic)
    {
        var a = new JsonArray(new JsonObject { ["acltype"] = "publishClientSend", ["topic"] = $"{topicBase}/data", ["allow"] = true });
        if (!string.IsNullOrWhiteSpace(customTopic)) a.Add(new JsonObject { ["acltype"] = "publishClientSend", ["topic"] = customTopic, ["allow"] = true });
        return a;
    }

    public static VendorTemplate? TemplateOf(Persistence.Gateway g) =>
        g.Config.RootElement.TryGetProperty(VendorKey, out var v) && v.ValueKind == JsonValueKind.Object ? v.Deserialize<VendorTemplate>(VendorTemplate.Json) : null;

    public static string? CustomTopicOf(Persistence.Gateway g) => Str(g.Config.RootElement, CustomTopicKey);
    public static bool Flag(Persistence.Gateway g, string key) => g.Config.RootElement.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.True;

    /// <summary>So token hằng thời gian (không lộ độ dài khớp qua thời gian phản hồi).</summary>
    public static bool TokenMatches(Persistence.Gateway g, string? token)
    {
        var expected = Str(g.Config.RootElement, IngestTokenKey);
        if (string.IsNullOrEmpty(expected) || string.IsNullOrEmpty(token)) return false;
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(token));
    }

    public Task<Persistence.Gateway?> VendorByCodeAsync(string code, CancellationToken ct) =>
        db.Gateways.SingleOrDefaultAsync(g => g.Code == code && g.Status == "active" && g.Model == VendorGateway.Model, ct);

    /// <summary>Datalogger ảo của gateway GENERIC (giữ các kênh). Chưa có → tạo; đã có → dùng (theo serial trong mẫu nếu khai).</summary>
    public async Task<Datalogger> EnsureVendorLoggerAsync(Persistence.Gateway g, string? serial, CancellationToken ct)
    {
        var loggers = await LoggersAsync(g, ct);
        var d = serial is null ? loggers.FirstOrDefault() : loggers.FirstOrDefault(x => x.SerialNumber == serial);
        if (d is not null) return d;
        d = new Datalogger
        {
            DataloggerId = Guid.CreateVersion7(), Manufacturer = "GENERIC", ModelCode = VendorGateway.Model, SerialNumber = serial ?? g.Code, Transport = Via,
            ConnectionConfig = JsonSerializer.SerializeToDocument(new { gatewayId = g.GatewayId.ToString(), slaveId = 1 }),
        };
        db.Dataloggers.Add(d);
        // gắn vào trạm của gateway (giống thêm datalogger trên trang Thiết lập) để hiện trong Thiết lập và lắp cảm biến được
        var now = clock.GetUtcNow();
        var station = await db.Stations.FirstOrDefaultAsync(s => s.ProjectId == g.ProjectId && s.Code == g.StationCode, ct);
        if (station is null)
        {
            station = new Station { StationId = Guid.CreateVersion7(), ProjectId = g.ProjectId, Code = g.StationCode, Name = g.StationCode };
            db.Stations.Add(station);
        }
        db.StationDeviceAssignments.Add(new StationDeviceAssignment
        {
            AssignmentId = Guid.CreateVersion7(), StationId = station.StationId, DeviceKind = "DATALOGGER", DeviceId = d.DataloggerId,
            EffectiveFrom = now, RecordedAt = now, ChangeReason = "Thiết bị chung (MQTT/HTTP của hãng) – tự tạo", ChangedBy = $"gateway:{g.Code}",
        });
        await db.SaveChangesAsync(ct);
        cache.Invalidate($"dl:{g.GatewayId:N}"); // QM-07: datalogger mới – bỏ danh sách đã đệm
        return d;
    }

    /// <summary>Loại kênh theo đại lượng (để lắp cảm biến lên kênh được – SignalKinds.Fits): Hz/°C → kênh dây rung, mA/V → kênh analog; khác → chưa phân loại.</summary>
    public static string? VendorChannelKind(string dimension) => dimension switch
    {
        "frequency" or "temperature" => Domain.Setup.ChannelKinds.VibratingWire,
        "current" or "voltage" => Domain.Setup.ChannelKinds.Analog,
        _ => null,
    };

    // ======================================================================= tiếp nhận
    public async Task<VendorOutcome> ProcessVendorAsync(Persistence.Gateway g, byte[] body, string transport, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var identity = await db.SourceIdentities.SingleAsync(s => s.SourceIdentityId == g.SourceIdentityId, ct);
        var sha = Convert.ToHexStringLower(SHA256.HashData(body));
        var art = await db.RawArtifacts.SingleOrDefaultAsync(a => a.SourceIdentityId == identity.SourceIdentityId && a.Sha256 == sha, ct);
        g.LastSeenAt = now; g.LastTransport = transport;
        if (art is { ParseStatus: "PARSED" })
        {
            await db.SaveChangesAsync(ct);
            return new(GatewayResultKind.Duplicate, "DUPLICATE", 0, [], []); // gửi lại đúng bản tin đã nhận (QoS 1 / thử lại HTTP)
        }
        if (art is null)
        {
            art = new RawArtifact
            {
                ArtifactId = Guid.CreateVersion7(), SourceIdentityId = identity.SourceIdentityId, ProjectId = identity.ProjectId, Sha256 = sha, SizeBytes = body.Length,
                ContentType = "application/octet-stream", Content = body, Adapter = VendorAdapter, ParserVersion = VendorPayloadParser.ParserVersion, DeviceSerial = g.Code,
                CapturedAt = now, ReceivedAt = now, ParseStatus = "PENDING_PROFILE",
            };
            db.RawArtifacts.Add(art);
        }
        return await VendorCoreAsync(g, identity, art, transport, now, ct);
    }

    /// <summary>Xử lý lại các bản tin trong khu cách ly / chờ mẫu của gateway sau khi lưu hoặc sửa mẫu (cũ nhất trước, tối đa <paramref name="max"/>).</summary>
    public async Task<(int Done, int Readings, int StillPending)> ReprocessVendorAsync(Persistence.Gateway g, int max, CancellationToken ct)
    {
        var identity = await db.SourceIdentities.SingleAsync(s => s.SourceIdentityId == g.SourceIdentityId, ct);
        var list = await db.RawArtifacts.Where(a => a.SourceIdentityId == identity.SourceIdentityId && a.Adapter == VendorAdapter && a.ParseStatus != "PARSED")
            .OrderBy(a => a.ReceivedAt).Take(max).ToListAsync(ct);
        int done = 0, readings = 0, pending = 0;
        foreach (var a in list)
        {
            var r = await VendorCoreAsync(g, identity, a, "REPROCESS", a.ReceivedAt, ct);
            if (r.Kind == GatewayResultKind.Unavailable) break;
            if (r.Status is "ACCEPTED" or "DUPLICATE") { done++; readings += r.Readings; } else pending++;
        }
        return (done, readings, pending);
    }

    /// <summary>Mẫu bản tin mới nhất (để "học" trên website): chỉ đọc kho bản gốc, không ghi gì.</summary>
    public async Task<(VendorDiscovery Discovery, string Sample, DateTimeOffset ReceivedAt, string Status)?> LatestVendorSampleAsync(Persistence.Gateway g, CancellationToken ct)
    {
        var a = await db.RawArtifacts.AsNoTracking().Where(x => x.SourceIdentityId == g.SourceIdentityId && x.Adapter == VendorAdapter)
            .OrderByDescending(x => x.ReceivedAt).FirstOrDefaultAsync(ct);
        if (a is null) return null;
        var text = Encoding.UTF8.GetString(a.Content);
        return (VendorPayloadParser.Discover(a.Content, TemplateOf(g)), text.Length > 4000 ? text[..4000] : text, a.ReceivedAt, a.ParseStatus);
    }

    private async Task<VendorOutcome> VendorCoreAsync(Persistence.Gateway g, SourceIdentity identity, RawArtifact art, string transport, DateTimeOffset receivedAt, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var template = TemplateOf(g);
        // ---- chưa có mẫu: chế độ "học" – giữ bản tin, ghi các trường tìm thấy để quản trị gán (không tạo số liệu)
        if (template is null || template.Validate().Count > 0)
        {
            var disc = VendorPayloadParser.Discover(art.Content, template);
            art.ParseStatus = "PENDING_PROFILE";
            art.ParseNote = Trim500($"Chờ mẫu thiết bị – {disc.Format}, {disc.Fields.Count} trường");
            await MergeHealthAsync(identity, g, new JsonObject
            {
                ["vendor.learn"] = new JsonObject
                {
                    ["at"] = receivedAt.ToString("O"), ["transport"] = transport, ["format"] = disc.Format,
                    ["fields"] = JsonSerializer.SerializeToNode(disc.Fields.Take(100), VendorTemplate.Json), ["suggestedTimeField"] = disc.SuggestedTimeField,
                    ["records"] = disc.Records, ["channelKey"] = disc.ChannelKey, ["valueKey"] = disc.ValueKey,
                },
            }, receivedAt, now, ct);
            await db.SaveChangesAsync(ct);
            return new(GatewayResultKind.Accepted, "LEARNING", 0, disc.Errors, []);
        }

        var parsed = VendorPayloadParser.Parse(art.Content, template, receivedAt);
        var errors = parsed.Errors.ToList();
        var samples = new List<VendorSample>();
        foreach (var s in parsed.Samples)
        {
            if (s.DeviceTime && s.At > now + VendorFutureTolerance) { errors.Add($"Trường {s.Field}: thời gian {s.At:O} ở tương lai – kiểm tra đồng hồ thiết bị (không ghi)."); continue; }
            samples.Add(s);
        }
        var last = new JsonObject
        {
            ["at"] = receivedAt.ToString("O"), ["transport"] = transport, ["format"] = parsed.Format, ["samples"] = samples.Count,
            ["errors"] = JsonSerializer.SerializeToNode(errors.Take(10)), ["unmapped"] = JsonSerializer.SerializeToNode(parsed.UnmappedFields.Take(20)),
            ["deviceTime"] = samples.Count == 0 ? null : samples.All(x => x.DeviceTime),
        };
        if (samples.Count == 0)
        {
            art.ParseStatus = "QUARANTINED";
            art.ParseNote = Trim500(errors.Count == 0 ? "Không có giá trị nào khớp mẫu" : string.Join("; ", errors));
            Diag(g, "VENDOR_QUARANTINED", null, new { transport, errors = errors.Take(10), unmapped = parsed.UnmappedFields.Take(20) });
            await MergeHealthAsync(identity, g, new JsonObject { ["vendor.last"] = last }, receivedAt, now, ct);
            await db.SaveChangesAsync(ct);
            return new(GatewayResultKind.Rejected, "QUARANTINED", 0, errors, parsed.UnmappedFields);
        }
        if (errors.Count > 0) Diag(g, "VENDOR_PARTIAL", null, new { transport, errors = errors.Take(10) });

        // ---- kênh của datalogger gắn gateway (thiếu thì tạo) → ánh xạ hiện hành (thiếu thì tự nối) → số đọc chuẩn
        var logger = await EnsureVendorLoggerAsync(g, template.LoggerSerial, ct);
        var channels = await db.PhysicalChannels.Where(c => c.DataloggerId == logger.DataloggerId).ToListAsync(ct);
        var readings = new List<CanonicalReading>();
        foreach (var s in samples)
        {
            var ch = channels.FirstOrDefault(x => x.ChannelCode == s.Channel);
            if (ch is null)
            {
                ch = new PhysicalChannel { ChannelId = Guid.CreateVersion7(), DataloggerId = logger.DataloggerId, ChannelCode = s.Channel, SignalKind = VendorChannelKind(s.Dimension) };
                db.PhysicalChannels.Add(ch);
                await db.SaveChangesAsync(ct);
                channels.Add(ch);
                cache.Invalidate($"ch:{logger.DataloggerId:N}"); // QM-07
                Diag(g, "VENDOR_CHANNEL_CREATED", logger.SerialNumber, new { channel = s.Channel, field = s.Field });
            }
            var map = await MappingAsync(g, logger, ch, s.Dimension, s.Unit, s.At, now, ct);
            var note = s.Raw != s.Value ? $"RAW={s.Raw.ToString(System.Globalization.CultureInfo.InvariantCulture)}" : null;
            readings.Add(new CanonicalReading($"v/{s.Field}/{s.Dimension}@{s.At.UtcDateTime:yyyyMMdd'T'HHmmss.fff'Z'}", map.SignalSourceId, map.MeasurementId, s.At,
                new RawValue(RawValue.KindNumber, s.Value), s.Unit, s.DeviceTime ? SourceTimestampQualities.SourceClock : SourceTimestampQualities.EdgeAssigned,
                null, ch.ChannelId, logger.DataloggerId, MappingRevision: map.Revision, QualitySource: note));
        }
        // bản gốc bất biến (trigger tg_raw_artifact_bat_bien: content/sha256/size/captured_at) – chỉ đổi trạng thái + ghi chú.
        // bản gốc chỉ thành PARSED khi kho đã nhận lô – kho tạm lỗi thì gửi lại / xử lý lại vẫn được (không mất số liệu)
        art.ParseNote = Trim500($"Đang ghi {readings.Count} giá trị qua {transport}");
        await MergeHealthAsync(identity, g, new JsonObject { ["vendor.last"] = last }, receivedAt, now, ct);
        await db.SaveChangesAsync(ct);

        // lô tất định theo (bản tin, phiên bản mẫu): gửi lại cùng bản tin = cùng lô; xử lý lại sau khi sửa mẫu = lô mới, số đọc trùng vẫn bị chặn theo sourceSampleId
        var templateHash = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(template, VendorTemplate.Json)))[..16];
        var batch = new CanonicalReadingBatch("1.0.0", DeterministicId(g.GatewayId, $"vendor:{art.Sha256}:{templateHash}"), identity.SourceIdentityId, identity.ProjectId, now, readings);
        var r = await ingestion.IngestAsync(identity, JsonSerializer.SerializeToElement(batch, Json), ct);
        if (r.Kind is IngestionResultKind.DurableAccepted or IngestionResultKind.AlreadyAccepted or IngestionResultKind.Collision)
        {
            art.ParseStatus = "PARSED";
            art.ParseNote = Trim500($"{parsed.Format} {readings.Count} giá trị qua {transport}" + (errors.Count > 0 ? $"; {errors.Count} lỗi" : ""));
            await db.SaveChangesAsync(ct);
        }
        return r.Kind switch
        {
            IngestionResultKind.DurableAccepted => new(GatewayResultKind.Accepted, "ACCEPTED", readings.Count, errors, parsed.UnmappedFields),
            IngestionResultKind.AlreadyAccepted or IngestionResultKind.Collision => new(GatewayResultKind.Duplicate, "DUPLICATE", 0, errors, parsed.UnmappedFields),
            IngestionResultKind.Unavailable => new(GatewayResultKind.Unavailable, "RETRY", 0, ["Kho dữ liệu tạm không sẵn sàng – gửi lại sau"], []),
            _ => new(GatewayResultKind.Rejected, "REJECTED", 0, r.Violations ?? [r.Kind.ToString()], parsed.UnmappedFields),
        };
    }

    private static string Trim500(string s) => s.Length > 500 ? s[..500] : s;
}
