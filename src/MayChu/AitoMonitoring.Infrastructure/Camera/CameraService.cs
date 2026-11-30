using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AitoMonitoring.Contracts.Camera;
using AitoMonitoring.Domain.Camera;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AitoMonitoring.Infrastructure.Camera;

public sealed record CamTestRequest(Guid? SessionId, string? CandidateId, string? ManualHost, int? ManualPort, Guid? MachineId, string? User, string? Password,
    int? Channel, string? Brand, string? CloudDeviceId, Guid? CameraId);
public sealed record CamCreateRequest(Guid? TestId, string DisplayName, string? TransportKind, double? Latitude, double? Longitude, Guid? LocationPointId,
    Guid[]? LinkPointIds, string? Brand);
public sealed record CamUpdateRequest(string? DisplayName, string? TransportKind, double? Latitude, double? Longitude, Guid? LocationPointId, bool ClearLocation = false);
public sealed record CamCandidate(string CandidateId, string Address, string MaskedAddress, string? EndpointRef, string Brand, string? Model, string? Name,
    int OnvifPort, string OnvifPath, Guid? RegisteredCameraId, IReadOnlyList<string> Capabilities, double Confidence, string Method);

/// <summary>
/// Nghiệp vụ AitoCamera R04 (AC-DISCOVER-01, AC-CONNECT-01, AC-RECOVER-01): Tự tìm → Chọn → Xem thử → Lưu. Không bao giờ trả bí mật / địa chỉ thật
/// ra trình duyệt; chỉ VERIFIED khi có khung hình thật + người dùng xác nhận; camera mất mạng không đụng tới luồng cảm biến.
/// </summary>
public sealed class CameraService(AitoDbContext db, CameraTunnelBroker broker, CameraDevice device, CameraVideo video, CameraSecrets secrets, ImouCloud imou,
    TimeProvider clock, ILogger<CameraService> log)
{
    public static readonly TimeSpan SessionLife = TimeSpan.FromMinutes(30), TestLife = TimeSpan.FromMinutes(30);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    /// <summary>Phiên bản máy thu thập tối thiểu có bộ kết nối camera.</summary>
    public static readonly Version MinCollector = new(1, 3, 0);

    // ------------------------------------------------------------------ site connector
    public sealed record Connector(Guid MachineId, string Hostname, string? Version, bool Online, bool CameraCapable, DateTimeOffset LastSeenAt, IReadOnlyList<string> Networks);

    public async Task<IReadOnlyList<Connector>> ConnectorsAsync(Guid projectId, CancellationToken ct)
    {
        var machines = await (from mi in db.EdgeMachineIdentities.AsNoTracking()
                              join si in db.SourceIdentities.AsNoTracking() on mi.SourceIdentityId equals si.SourceIdentityId
                              join m in db.EdgeMachines.AsNoTracking() on mi.MachineId equals m.MachineId
                              where si.ProjectId == projectId
                              select m).Distinct().ToListAsync(ct);
        return [.. machines.Select(m =>
        {
            var capable = Version.TryParse(m.CollectorVersion, out var v) && v >= MinCollector;
            return new Connector(m.MachineId, m.Hostname, m.CollectorVersion, broker.IsOnline(m.MachineId), capable, m.LastSeenAt, Networks(m.Snapshot));
        })];
    }

    /// <summary>Mạng con máy thu thập báo trong nhịp tim (snapshot.camera.networks).</summary>
    private static IReadOnlyList<string> Networks(JsonDocument? snap)
    {
        if (snap?.RootElement is not { ValueKind: JsonValueKind.Object } r || !r.TryGetProperty("camera", out var c) || !c.TryGetProperty("networks", out var n) || n.ValueKind != JsonValueKind.Array) return [];
        return [.. n.EnumerateArray().Select(x => x.GetString()).Where(x => x is not null && NetScope.TryParseCidr(x, out _, out _))!];
    }

    private async Task<Connector> PickConnectorAsync(Guid projectId, Guid? machineId, CancellationToken ct)
    {
        var list = await ConnectorsAsync(projectId, ct);
        var c = machineId is { } m ? list.FirstOrDefault(x => x.MachineId == m) : list.Where(x => x.Online && x.CameraCapable).OrderByDescending(x => x.LastSeenAt).FirstOrDefault();
        if (c is null || !c.Online || !c.CameraCapable)
            throw new CameraException(CamError.ConnectorMissing, "Chưa có bộ kết nối tại công trường (máy thu thập ≥ 1.3 đang chạy). Máy chủ đám mây không thể tự tìm camera trong mạng nội bộ.");
        return c;
    }

    // ------------------------------------------------------------------ AC-DISCOVER-01
    public async Task<CameraDiscoverySession> StartDiscoveryAsync(Guid projectId, Guid? machineId, string actor, CancellationToken ct)
    {
        var c = await PickConnectorAsync(projectId, machineId, ct);
        var now = clock.GetUtcNow();
        var recent = await db.CameraDiscoverySessions.CountAsync(s => s.MachineId == c.MachineId && s.StartedAt > now.AddMinutes(-1), ct);
        if (recent >= 3) throw new CameraException(CamError.RateLimited, "Đã tìm nhiều lần trong một phút – đợi một chút rồi thử lại.");
        var s = new CameraDiscoverySession { SessionId = Guid.CreateVersion7(), ProjectId = projectId, MachineId = c.MachineId, InitiatedBy = actor, StartedAt = now,
            ExpiresAt = now + SessionLife, Status = "DISCOVERING" };
        db.CameraDiscoverySessions.Add(s);
        await AuditAsync(projectId, null, actor, "DISCOVER_START", "OK", new { machine = c.MachineId }, ct);
        await db.SaveChangesAsync(ct);
        broker.EnqueueDiscovery(c.MachineId, s.SessionId);
        return s;
    }

    /// <summary>Máy thu thập báo kết quả: chuẩn hóa, loại trùng theo định danh thiết bị (EndpointRef), đối chiếu camera đã đăng ký.</summary>
    public async Task<bool> ReportDiscoveryAsync(Guid machineId, DiscoveryReport r, CancellationToken ct)
    {
        var s = await db.CameraDiscoverySessions.FirstOrDefaultAsync(x => x.SessionId == r.SessionId && x.MachineId == machineId, ct);
        if (s is null || s.Status != "DISCOVERING") return false;
        var nets = r.Networks.Where(n => NetScope.TryParseCidr(n, out var ip, out _) && NetScope.IsPrivate(ip)).Distinct().Take(16).ToList();
        var registered = await (from c in db.CameraConnections.AsNoTracking() join cam in db.Cameras.AsNoTracking() on c.CameraId equals cam.CameraId
                                where c.MachineId == machineId && cam.ProjectId == s.ProjectId select new { c.Host, cam.CameraId }).ToListAsync(ct);
        var cands = new List<CamCandidate>();
        foreach (var g in r.Devices.Where(d => NetScope.Check(d.Address, 80, nets) is null || d.XAddrs.Count > 0).GroupBy(d => d.EndpointRef ?? d.Address).Take(256))
        {
            var d = g.First();
            if (NetScope.Check(d.Address, 80, nets) is not null) continue; // ngoài phạm vi mạng máy thu thập đang nối
            var x = d.XAddrs.Select(a => Uri.TryCreate(a, UriKind.Absolute, out var u) ? u : null).FirstOrDefault(u => u is not null && u.Scheme == "http" && u.Host == d.Address)
                    ?? d.XAddrs.Select(a => Uri.TryCreate(a, UriKind.Absolute, out var u) ? u : null).FirstOrDefault(u => u is not null && u.Scheme == "http");
            var port = x?.Port ?? 80; if (!NetScope.AllowedPorts.Contains(port)) port = 80;
            var name = Brands.FromScopes(d.Scopes, "name"); var hw = Brands.FromScopes(d.Scopes, "hardware");
            var brand = Brands.Guess([name, hw, .. d.Scopes]);
            var id = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{s.SessionId}|{d.EndpointRef}|{d.Address}")))[..16];
            cands.Add(new(id, d.Address, NetScope.Mask(d.Address), d.EndpointRef, brand, hw, name, port, x?.AbsolutePath is { Length: > 1 } p ? p : "/onvif/device_service",
                registered.FirstOrDefault(z => z.Host == d.Address)?.CameraId, ["ONVIF"], brand == Brands.Onvif ? 0.6 : 0.8, "WS_DISCOVERY"));
        }
        s.Networks = JsonSerializer.SerializeToDocument(nets, Json);
        s.Candidates = JsonSerializer.SerializeToDocument(cands, Json);
        s.Status = r.Error is null || cands.Count > 0 ? "DONE" : "FAILED";
        s.ErrorCode = cands.Count == 0 ? (r.Error is { } e && CamError.All.Contains(e) ? e : CamError.NotFound) : null;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public static IReadOnlyList<CamCandidate> Candidates(CameraDiscoverySession s) =>
        s.Candidates is null ? [] : JsonSerializer.Deserialize<List<CamCandidate>>(s.Candidates.RootElement.GetRawText(), Json) ?? [];

    // ------------------------------------------------------------------ Chọn → kiểm tra (AC-CONNECT-01)
    public async Task<(CameraConnectionTest Test, ViewTicket? Preview, string? PreviewUrl)> TestAsync(Guid projectId, CamTestRequest r, Guid accountId, string actor, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var pending = await db.CameraConnectionTests.CountAsync(t => t.ProjectId == projectId && t.CreatedAt > now.AddMinutes(-1), ct);
        if (pending >= 10) throw new CameraException(CamError.RateLimited, "Kiểm tra quá nhiều lần trong một phút.");
        var test = new CameraConnectionTest { TestId = Guid.CreateVersion7(), ProjectId = projectId, Status = CamStatus.Testing, Result = JsonDocument.Parse("{}"), CreatedBy = actor, CreatedAt = now, ExpiresAt = now + TestLife };
        var user = string.IsNullOrEmpty(r.User) ? null : r.User.Trim(); var pass = r.Password;
        var res = new Dictionary<string, object?>();
        try
        {
            // ---- nhánh đám mây chính thức (Imou) – theo tài khoản của dự án
            if (!string.IsNullOrWhiteSpace(r.CloudDeviceId))
            {
                var brand = r.Brand ?? Brands.Imou;
                if (!Brands.HasOfficialCloud(brand)) throw new CameraException(CamError.CloudUnsupported, "Hãng này chưa có kết nối đám mây chính thức.");
                var acc = await db.CameraCloudAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.ProjectId == projectId && a.Provider == brand, ct)
                    ?? throw new CameraException(CamError.CloudAuthRequired, "Dự án chưa có tài khoản nền tảng mở của hãng.");
                var secret = secrets.Unprotect(projectId, acc.SecretProtected)?.Password ?? throw new CameraException(CamError.CloudAuthRequired, "Không đọc được khóa nền tảng.");
                var ch = Math.Max(0, r.Channel ?? 0);
                var url = await imou.LiveHlsAsync(acc.Endpoint, acc.AppId, secret, r.CloudDeviceId.Trim(), ch, true, ct);
                res["kind"] = "CLOUD"; res["brand"] = brand; res["cloudDeviceId"] = r.CloudDeviceId.Trim(); res["channel"] = ch; res["codec"] = null;
                res["capabilities"] = new CamCapabilities(false, false, false, false, true, null, 1);
                Finish(test, CamStatus.Found, null, res);
                db.CameraConnectionTests.Add(test); await db.SaveChangesAsync(ct);
                return (test, null, url);
            }

            // ---- nhánh LAN qua máy thu thập
            Guid machineId; IReadOnlyList<string> nets; string host; int onvifPort; string onvifPath; string brandGuess; string? model = null; int? rtspPortHint = null;
            if (r.SessionId is { } sid)
            {
                var s = await db.CameraDiscoverySessions.AsNoTracking().FirstOrDefaultAsync(x => x.SessionId == sid && x.ProjectId == projectId, ct)
                    ?? throw new CameraException(CamError.NotFound, "Phiên tìm đã hết hạn – hãy tìm lại.");
                machineId = s.MachineId; nets = s.Networks is null ? [] : JsonSerializer.Deserialize<List<string>>(s.Networks.RootElement.GetRawText()) ?? [];
                if (r.CandidateId is { } cid)
                {
                    var c = Candidates(s).FirstOrDefault(x => x.CandidateId == cid) ?? throw new CameraException(CamError.NotFound, "Không còn thiết bị đã chọn – hãy tìm lại.");
                    host = c.Address; onvifPort = c.OnvifPort; onvifPath = c.OnvifPath; brandGuess = r.Brand ?? c.Brand; model = c.Model;
                }
                else { host = r.ManualHost?.Trim() ?? throw new CameraException(CamError.NotFound, "Chọn một camera hoặc nhập địa chỉ."); onvifPort = r.ManualPort ?? 80; onvifPath = "/onvif/device_service"; brandGuess = r.Brand ?? Brands.Onvif; }
            }
            else
            {
                var c = await PickConnectorAsync(projectId, r.MachineId, ct);
                machineId = c.MachineId; nets = c.Networks;
                if (nets.Count == 0) throw new CameraException(CamError.ScopeDenied, "Chưa biết mạng công trường – hãy bấm Tự tìm Camera trước.");
                host = r.ManualHost?.Trim() ?? throw new CameraException(CamError.NotFound, "Nhập địa chỉ camera hoặc đầu ghi.");
                onvifPort = r.ManualPort is { } mp && mp != 554 ? mp : 80; onvifPath = "/onvif/device_service"; brandGuess = r.Brand ?? Brands.Onvif;
                if (r.ManualPort == 554) rtspPortHint = 554;
            }
            if (NetScope.Check(host, onvifPort, nets) is { } deny) throw new CameraException(deny, "Địa chỉ nằm ngoài mạng công trường được phép.");
            if (!broker.IsOnline(machineId)) throw new CameraException(CamError.ConnectorMissing, "Máy thu thập công trường đang không kết nối.");
            test.MachineId = machineId;
            var t = new CameraTarget(machineId, host, onvifPort, onvifPath, rtspPortHint ?? 554, nets, user, pass);
            res["kind"] = "LAN"; res["host"] = host; res["maskedAddress"] = NetScope.Mask(host); res["onvifPort"] = onvifPort; res["onvifPath"] = onvifPath; res["machineId"] = machineId;

            var offset = await device.OnvifTimeAsync(t, ct);
            string? mainPath = null, subPath = null, codec = null, snap = null, ptz = null, mainProfile = null, subProfile = null, serial = null, firmware = null;
            int rtspPort = 554, channel = Math.Max(1, r.Channel ?? 1), channels = 1; bool hasPtz = false, replay = false;
            if (offset is { } off)
            {
                OnvifProbe p;
                try { p = await device.OnvifProbeAsync(t, off, ct); }
                catch (CameraException ex) when (ex.Code == CamError.AuthFailed && user is null)
                { res["brand"] = brandGuess; res["model"] = model; Finish(test, CamStatus.AuthRequired, null, res); db.CameraConnectionTests.Add(test); await db.SaveChangesAsync(ct); return (test, null, null); }
                brandGuess = Brands.Guess([p.Info.Manufacturer, p.Info.Model, brandGuess == Brands.Onvif ? null : brandGuess]);
                model = p.Info.Model ?? model; serial = p.Info.Serial; firmware = p.Info.Firmware; channels = p.Channels.Count; replay = p.Replay;
                res["channels"] = p.Channels.Select(c => new { c.Number, c.Codec, c.Width, c.Height, c.Ptz }).ToList();
                if (p.Channels.Count > 1 && r.Channel is null)
                { // đầu ghi nhiều kênh: người dùng chọn kênh (xem thử từng kênh) – không đoán
                    res["brand"] = brandGuess; res["model"] = model; res["needChannel"] = true; res["serialHash"] = Hash(serial);
                    test.CredentialProtected = user is null ? null : secrets.Protect(projectId, user, pass ?? "");
                    Finish(test, CamStatus.Found, null, res); db.CameraConnectionTests.Add(test); await db.SaveChangesAsync(ct); return (test, null, null);
                }
                var ch = p.Channels.FirstOrDefault(c => c.Number == channel) ?? throw new CameraException(CamError.NotFound, "Không có kênh đã chọn trên thiết bị.");
                var mu = ch.MainUri is { } a && Uri.TryCreate(a, UriKind.Absolute, out var ua) ? ua : null;
                var su = ch.SubUri is { } b && Uri.TryCreate(b, UriKind.Absolute, out var ub) ? ub : null;
                if (mu is null) throw new CameraException(CamError.VideoUnavailable, "Thiết bị không cấp địa chỉ luồng video.");
                rtspPort = mu.Port > 0 ? mu.Port : 554; mainPath = mu.PathAndQuery; subPath = su?.PathAndQuery;
                mainProfile = ch.MainProfile; subProfile = ch.SubProfile; snap = ch.SnapshotUri; ptz = ch.Ptz ? p.PtzXAddr : null; hasPtz = ch.Ptz;
                res["protocol"] = "ONVIF"; res["sourceKind"] = p.Channels.Count > 1 ? "NVR" : "DIRECT";
            }
            else
            {
                // không có ONVIF → RTSP mẫu đã công bố theo hãng (AC-HIK/DAH/KBV/IMO); hãng không có mẫu → không dò đoán
                var main = Brands.RtspPaths(brandGuess, channel, false); var sub = Brands.RtspPaths(brandGuess, channel, true);
                if (main.Count == 0) throw new CameraException(CamError.NotFound, "Thiết bị không trả lời ONVIF. Hãy chọn hãng camera để thử cách nối theo hãng, hoặc bật ONVIF trên camera.");
                mainPath = main[0]; subPath = sub.FirstOrDefault(); res["protocol"] = "RTSP"; res["sourceKind"] = r.Channel is > 1 ? "NVR" : "DIRECT";
            }
            t = t with { RtspPort = rtspPort };
            try { codec = await device.RtspCodecAsync(t, subPath ?? mainPath!, ct); }
            catch (CameraException ex) when (ex.Code == CamError.AuthFailed && user is null)
            { res["brand"] = brandGuess; Finish(test, CamStatus.AuthRequired, null, res); db.CameraConnectionTests.Add(test); await db.SaveChangesAsync(ct); return (test, null, null); }
            catch (CameraException ex) when (ex.Code == CamError.VideoUnavailable && subPath is not null)
            { subPath = null; codec = await device.RtspCodecAsync(t, mainPath!, ct); }
            res["brand"] = brandGuess; res["model"] = model; res["firmware"] = firmware; res["serialHash"] = Hash(serial); res["channel"] = channel; res["rtspPort"] = rtspPort;
            res["mainPath"] = mainPath; res["subPath"] = subPath; res["mainProfile"] = mainProfile; res["subProfile"] = subProfile; res["snapshotUri"] = snap; res["ptzXAddr"] = ptz;
            res["codec"] = codec;
            res["capabilities"] = new CamCapabilities(offset is not null, hasPtz, snap is not null, false /* xem lại: chưa hỗ trợ (ONVIF Profile G – đợt sau) */, subPath is not null, codec, channels);
            var serialHash = Hash(serial);
            res["registeredCameraId"] = await db.CameraConnections.AsNoTracking().Where(c => c.MachineId == machineId && c.Host == host && c.ChannelNumber == channel)
                .Join(db.Cameras.AsNoTracking().Where(x => x.ProjectId == projectId), c => c.CameraId, x => x.CameraId, (c, x) => (Guid?)x.CameraId).FirstOrDefaultAsync(ct);
            test.CredentialProtected = user is null ? null : secrets.Protect(projectId, user, pass ?? "");
            if (!Rtsp.BrowserPlayable(codec))
            {
                Finish(test, CamStatus.Unsupported, CamError.CodecUnsupported, res);
                db.CameraConnectionTests.Add(test); await db.SaveChangesAsync(ct); return (test, null, null);
            }
            Finish(test, CamStatus.Found, null, res); // có luồng – CHỜ khung hình thật + xác nhận (chưa VERIFIED)
            db.CameraConnectionTests.Add(test);
            await AuditAsync(projectId, r.CameraId, actor, "TEST", "FOUND", new { test.TestId, brand = brandGuess, model, codec, channel }, ct);
            await db.SaveChangesAsync(ct);
            var ticket = await video.OpenViewAsync(new StreamSource(test.TestId, projectId, subPath is not null, t, subPath ?? mainPath!), accountId, ct);
            return (test, ticket, null);
        }
        catch (CameraException ex)
        {
            Finish(test, ex.Code == CamError.CodecUnsupported || ex.Code == CamError.CloudUnsupported ? CamStatus.Unsupported : "FAILED", ex.Code, res);
            db.CameraConnectionTests.Add(test);
            await AuditAsync(projectId, r.CameraId, actor, "TEST", ex.Code, null, ct);
            await db.SaveChangesAsync(ct);
            return (test, null, null);
        }
    }

    private static string? Hash(string? serial) => string.IsNullOrWhiteSpace(serial) ? null : Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(serial.Trim().ToUpperInvariant())));

    private static void Finish(CameraConnectionTest t, string status, string? error, Dictionary<string, object?> res)
    { t.Status = status; t.ErrorCode = error; t.Result = JsonSerializer.SerializeToDocument(res, Json); }

    /// <summary>Trình duyệt đã giải mã khung hình (videoWidth &gt; 0) + người dùng xác nhận đúng camera → VERIFIED (AT-07). Máy chủ video phải đang nhận dữ liệu thật.</summary>
    public async Task<CameraConnectionTest> ConfirmFrameAsync(Guid projectId, Guid testId, int width, int height, string actor, CancellationToken ct)
    {
        var t = await db.CameraConnectionTests.FirstOrDefaultAsync(x => x.TestId == testId && x.ProjectId == projectId, ct) ?? throw new CameraException(CamError.NotFound, "Không có lần kiểm tra.");
        if (t.ExpiresAt < clock.GetUtcNow()) throw new CameraException(CamError.Timeout, "Lần kiểm tra đã hết hạn – kiểm tra lại.");
        if (t.Status is not (CamStatus.Found or CamStatus.Verified)) throw new CameraException(CamError.VideoUnavailable, "Chưa có luồng video để xác nhận.");
        if (width <= 0 || height <= 0) throw new CameraException(CamError.VideoUnavailable, "Trình duyệt chưa giải mã được khung hình.");
        var lan = t.Result.RootElement.TryGetProperty("kind", out var k) && k.GetString() == "LAN";
        if (lan)
        {
            var sub = t.Result.RootElement.TryGetProperty("subPath", out var sp) && sp.ValueKind == JsonValueKind.String;
            var st = await video.StatusAsync(CameraVideo.PathName(testId, sub), ct);
            if (!st.Ready || st.Bytes <= 0) throw new CameraException(CamError.VideoUnavailable, "Máy chủ video chưa nhận được dữ liệu hình từ camera.");
        }
        t.Status = CamStatus.Verified; t.FrameConfirmedAt = clock.GetUtcNow();
        t.Result = JsonSerializer.SerializeToDocument(Merge(t.Result, new { frameWidth = width, frameHeight = height }), Json);
        await AuditAsync(projectId, null, actor, "CONFIRM_FRAME", "VERIFIED", new { testId, width, height }, ct);
        await db.SaveChangesAsync(ct);
        return t;
    }

    private static Dictionary<string, object?> Merge(JsonDocument a, object b)
    {
        var d = JsonSerializer.Deserialize<Dictionary<string, object?>>(a.RootElement.GetRawText(), Json) ?? [];
        foreach (var p in JsonSerializer.SerializeToElement(b, Json).EnumerateObject()) d[p.Name] = p.Value;
        return d;
    }

    // ------------------------------------------------------------------ Lưu
    public async Task<Persistence.Camera> CreateAsync(Guid projectId, CamCreateRequest r, string actor, CancellationToken ct)
    {
        var name = (r.DisplayName ?? "").Trim();
        if (name.Length is < 1 or > 120) throw new CameraException("VALIDATION_ERROR", "Tên camera 1–120 ký tự.");
        if (r.Latitude is { } la && la is < -90 or > 90 || r.Longitude is { } lo && lo is < -180 or > 180) throw new CameraException("VALIDATION_ERROR", "Tọa độ không hợp lệ.");
        var transport = r.TransportKind ?? "FIXED_INTERNET";
        if (transport is not ("FIXED_INTERNET" or "FIBER" or "CELLULAR" or "LAN" or "CLOUD")) throw new CameraException("VALIDATION_ERROR", "Đường truyền không hợp lệ.");
        await CheckPointsAsync(projectId, [.. r.LinkPointIds ?? [], .. r.LocationPointId is { } lp ? [lp] : Array.Empty<Guid>()], ct);
        var now = clock.GetUtcNow();
        var cam = new Persistence.Camera { CameraId = Guid.CreateVersion7(), ProjectId = projectId, DisplayName = name, Brand = r.Brand is { } b && Brands.All.Contains(b) ? b : Brands.Onvif,
            DeviceKind = "IP", LocationPointId = r.LocationPointId, Latitude = r.Latitude, Longitude = r.Longitude, Status = CamStatus.Unverified,
            Capabilities = JsonSerializer.SerializeToDocument(new CamCapabilities(false, false, false, false, false, null, 1), Json), CreatedAt = now, UpdatedAt = now, CreatedBy = actor };
        if (r.TestId is { } tid)
        {
            var t = await db.CameraConnectionTests.FirstOrDefaultAsync(x => x.TestId == tid && x.ProjectId == projectId, ct) ?? throw new CameraException(CamError.NotFound, "Không có lần kiểm tra.");
            if (t.Status != CamStatus.Verified || t.FrameConfirmedAt is null) throw new CameraException(CamError.VideoUnavailable, "Chỉ lưu được khi đã xem thử thấy hình và xác nhận đúng camera.");
            if (t.ExpiresAt < now) throw new CameraException(CamError.Timeout, "Lần kiểm tra đã hết hạn – kiểm tra lại.");
            var conn = Apply(cam, t, transport);
            if (cam.SerialHash is { } sh && await db.Cameras.AnyAsync(x => x.ProjectId == projectId && x.SerialHash == sh && x.CameraId != cam.CameraId, ct))
                throw new CameraException("ALREADY_REGISTERED", "Camera này đã có trong dự án – dùng camera hiện có.");
            if (conn.MachineId is { } m && await db.CameraConnections.AnyAsync(c => c.MachineId == m && c.Host == conn.Host && c.ChannelNumber == conn.ChannelNumber
                    && db.Cameras.Any(x => x.CameraId == c.CameraId && x.ProjectId == projectId), ct))
                throw new CameraException("ALREADY_REGISTERED", "Camera / kênh này đã có trong dự án – dùng camera hiện có.");
            db.CameraConnections.Add(conn);
            db.CameraConnectionTests.Remove(t);
        }
        db.Cameras.Add(cam);
        foreach (var p in (r.LinkPointIds ?? []).Distinct())
            db.CameraSensorLinks.Add(new CameraSensorLink { CameraId = cam.CameraId, PointId = p, RelationKind = "VIEW_OF", CreatedAt = now, CreatedBy = actor });
        await AuditAsync(projectId, cam.CameraId, actor, "CREATE", cam.Status, new { cam.DisplayName, cam.Brand, links = r.LinkPointIds?.Length ?? 0 }, ct);
        await db.SaveChangesAsync(ct);
        return cam;
    }

    /// <summary>Kiểm tra lại / đổi kết nối camera đã có bằng một lần kiểm tra mới đã VERIFIED.</summary>
    public async Task<Persistence.Camera> ReconnectAsync(Guid projectId, Guid cameraId, Guid testId, string? transport, string actor, CancellationToken ct)
    {
        var cam = await db.Cameras.FirstOrDefaultAsync(x => x.CameraId == cameraId && x.ProjectId == projectId, ct) ?? throw new CameraException(CamError.NotFound, "Không có camera.");
        var t = await db.CameraConnectionTests.FirstOrDefaultAsync(x => x.TestId == testId && x.ProjectId == projectId, ct) ?? throw new CameraException(CamError.NotFound, "Không có lần kiểm tra.");
        if (t.Status != CamStatus.Verified || t.FrameConfirmedAt is null || t.ExpiresAt < clock.GetUtcNow()) throw new CameraException(CamError.VideoUnavailable, "Chỉ cập nhật khi đã xem thử thấy hình và xác nhận.");
        var old = await db.CameraConnections.FirstOrDefaultAsync(c => c.CameraId == cameraId, ct);
        var conn = Apply(cam, t, transport ?? old?.TransportKind ?? "FIXED_INTERNET");
        if (old is not null) db.CameraConnections.Remove(old);
        db.CameraConnections.Add(conn); db.CameraConnectionTests.Remove(t);
        await video.ForgetAsync(cameraId);
        await AuditAsync(projectId, cameraId, actor, "RECONNECT", cam.Status, null, ct);
        await db.SaveChangesAsync(ct);
        return cam;
    }

    private CameraConnection Apply(Persistence.Camera cam, CameraConnectionTest t, string transport)
    {
        var e = t.Result.RootElement;
        string? S(string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        int? I(string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null;
        var cloud = S("kind") == "CLOUD";
        cam.Brand = S("brand") is { } b && Brands.All.Contains(b) ? b : cam.Brand;
        cam.Model = S("model"); cam.Firmware = S("firmware"); cam.SerialHash = S("serialHash") is { } sh ? $"{sh}:{I("channel") ?? 1}" : null;
        cam.DeviceKind = cloud ? "CLOUD" : S("sourceKind") == "NVR" ? "NVR_CHANNEL" : "IP";
        if (e.TryGetProperty("capabilities", out var cap)) cam.Capabilities = JsonDocument.Parse(cap.GetRawText());
        cam.Status = CamStatus.Verified; cam.VerifiedAt = t.FrameConfirmedAt; cam.VerifiedBy = t.CreatedBy; cam.LastFrameAt = t.FrameConfirmedAt; cam.LastError = null; cam.UpdatedAt = clock.GetUtcNow();
        return new CameraConnection
        {
            ConnectionId = Guid.CreateVersion7(), CameraId = cam.CameraId, TransportKind = cloud ? "CLOUD" : transport, SourceKind = cloud ? "CLOUD" : S("sourceKind") ?? "DIRECT",
            MachineId = cloud ? null : t.MachineId, Protocol = cloud ? "CLOUD" : S("protocol") ?? "RTSP", Host = S("host"), OnvifPort = I("onvifPort") ?? 80, RtspPort = I("rtspPort") ?? 554,
            OnvifPath = S("onvifPath"), ProfileMain = S("mainProfile"), ProfileSub = S("subProfile"), RtspMainPath = S("mainPath"), RtspSubPath = S("subPath"),
            ChannelNumber = I("channel"), CloudDeviceId = S("cloudDeviceId"), CredentialProtected = t.CredentialProtected, LastSuccessAt = t.FrameConfirmedAt,
            NextCheckAt = clock.GetUtcNow().AddMinutes(10),
        };
    }

    private async Task CheckPointsAsync(Guid projectId, IEnumerable<Guid> ids, CancellationToken ct)
    {
        var want = ids.Distinct().ToList(); if (want.Count == 0) return;
        var ok = await db.MonitoringPoints.AsNoTracking().CountAsync(p => want.Contains(p.PointId) && p.ProjectId == projectId, ct);
        if (ok != want.Count) throw new CameraException("VALIDATION_ERROR", "Điểm đo không thuộc dự án.");
    }

    public async Task UpdateAsync(Guid projectId, Guid cameraId, CamUpdateRequest r, string actor, CancellationToken ct)
    {
        var cam = await db.Cameras.FirstOrDefaultAsync(x => x.CameraId == cameraId && x.ProjectId == projectId, ct) ?? throw new CameraException(CamError.NotFound, "Không có camera.");
        if (r.DisplayName is { } n) { n = n.Trim(); if (n.Length is < 1 or > 120) throw new CameraException("VALIDATION_ERROR", "Tên camera 1–120 ký tự."); cam.DisplayName = n; }
        if (r.ClearLocation) { cam.Latitude = null; cam.Longitude = null; cam.LocationPointId = null; }
        if (r.Latitude is { } la && r.Longitude is { } lo) { if (la is < -90 or > 90 || lo is < -180 or > 180) throw new CameraException("VALIDATION_ERROR", "Tọa độ không hợp lệ."); cam.Latitude = la; cam.Longitude = lo; }
        if (r.LocationPointId is { } lp) { await CheckPointsAsync(projectId, [lp], ct); cam.LocationPointId = lp; }
        if (r.TransportKind is { } tk)
        {
            if (tk is not ("FIXED_INTERNET" or "FIBER" or "CELLULAR" or "LAN")) throw new CameraException("VALIDATION_ERROR", "Đường truyền không hợp lệ.");
            var c = await db.CameraConnections.FirstOrDefaultAsync(x => x.CameraId == cameraId, ct); if (c is not null && c.Protocol != "CLOUD") c.TransportKind = tk;
        }
        cam.UpdatedAt = clock.GetUtcNow();
        await AuditAsync(projectId, cameraId, actor, "UPDATE", "OK", new { r.DisplayName, r.TransportKind }, ct);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Xóa thiết bị (có xác nhận ở giao diện) – liên kết cảm biến xóa theo; số liệu cảm biến không bị đụng tới.</summary>
    public async Task DeleteAsync(Guid projectId, Guid cameraId, string actor, CancellationToken ct)
    {
        var cam = await db.Cameras.FirstOrDefaultAsync(x => x.CameraId == cameraId && x.ProjectId == projectId, ct) ?? throw new CameraException(CamError.NotFound, "Không có camera.");
        await video.ForgetAsync(cameraId);
        db.CameraSensorLinks.RemoveRange(db.CameraSensorLinks.Where(l => l.CameraId == cameraId));
        db.CameraConnections.RemoveRange(db.CameraConnections.Where(c => c.CameraId == cameraId));
        db.CameraEventLinks.RemoveRange(db.CameraEventLinks.Where(c => c.CameraId == cameraId));
        db.Cameras.Remove(cam);
        await AuditAsync(projectId, cameraId, actor, "DELETE", "OK", new { cam.DisplayName }, ct);
        await db.SaveChangesAsync(ct);
    }

    public async Task LinkAsync(Guid projectId, Guid cameraId, Guid pointId, string? relation, string actor, CancellationToken ct)
    {
        if (!await db.Cameras.AnyAsync(x => x.CameraId == cameraId && x.ProjectId == projectId, ct)) throw new CameraException(CamError.NotFound, "Không có camera.");
        await CheckPointsAsync(projectId, [pointId], ct);
        var rel = relation is "NEARBY" ? "NEARBY" : "VIEW_OF";
        var have = await db.CameraSensorLinks.FirstOrDefaultAsync(l => l.CameraId == cameraId && l.PointId == pointId, ct);
        if (have is not null) { have.RelationKind = rel; }
        else db.CameraSensorLinks.Add(new CameraSensorLink { CameraId = cameraId, PointId = pointId, RelationKind = rel, CreatedAt = clock.GetUtcNow(), CreatedBy = actor });
        await AuditAsync(projectId, cameraId, actor, "LINK", "OK", new { pointId, rel }, ct);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Bỏ liên kết – KHÔNG xóa camera dùng chung (AT-09).</summary>
    public async Task UnlinkAsync(Guid projectId, Guid cameraId, Guid pointId, string actor, CancellationToken ct)
    {
        if (!await db.Cameras.AnyAsync(x => x.CameraId == cameraId && x.ProjectId == projectId, ct)) throw new CameraException(CamError.NotFound, "Không có camera.");
        var l = await db.CameraSensorLinks.FirstOrDefaultAsync(x => x.CameraId == cameraId && x.PointId == pointId, ct);
        if (l is null) return;
        db.CameraSensorLinks.Remove(l);
        await AuditAsync(projectId, cameraId, actor, "UNLINK", "OK", new { pointId }, ct);
        await db.SaveChangesAsync(ct);
    }

    // ------------------------------------------------------------------ xem
    private async Task<(Persistence.Camera Cam, CameraConnection Conn)> LoadAsync(Guid projectId, Guid cameraId, CancellationToken ct)
    {
        var cam = await db.Cameras.FirstOrDefaultAsync(x => x.CameraId == cameraId && x.ProjectId == projectId, ct) ?? throw new CameraException(CamError.NotFound, "Không có camera.");
        var conn = await db.CameraConnections.FirstOrDefaultAsync(c => c.CameraId == cameraId, ct) ?? throw new CameraException(CamError.VideoUnavailable, "Camera chưa có kết nối đã kiểm chứng.");
        return (cam, conn);
    }

    public CameraTarget Target(Guid projectId, CameraConnection c)
    {
        var cred = secrets.Unprotect(projectId, c.CredentialProtected);
        return new CameraTarget(c.MachineId ?? Guid.Empty, c.Host ?? "", c.OnvifPort, c.OnvifPath ?? "/onvif/device_service", c.RtspPort, [$"{c.Host}/32"], cred?.User, cred?.Password);
    }

    public sealed record ViewResult(string Kind, string? Token, string? Path, string? Url, DateTimeOffset? ExpiresAt, bool Sub);

    public async Task<ViewResult> ViewAsync(Guid projectId, Guid cameraId, bool sub, Guid accountId, string actor, CancellationToken ct)
    {
        var (cam, conn) = await LoadAsync(projectId, cameraId, ct);
        if (cam.Status is not (CamStatus.Verified or CamStatus.Offline)) throw new CameraException(CamError.VideoUnavailable, "Camera chưa được kiểm chứng hình ảnh.");
        if (conn.Protocol == "CLOUD")
        {
            var acc = await db.CameraCloudAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.ProjectId == projectId && a.Provider == cam.Brand, ct)
                ?? throw new CameraException(CamError.CloudAuthRequired, "Dự án chưa có tài khoản nền tảng mở của hãng.");
            var secret = secrets.Unprotect(projectId, acc.SecretProtected)?.Password ?? throw new CameraException(CamError.CloudAuthRequired, "Không đọc được khóa nền tảng.");
            var url = await imou.LiveHlsAsync(acc.Endpoint, acc.AppId, secret, conn.CloudDeviceId!, conn.ChannelNumber ?? 0, sub, ct);
            return new("CLOUD", null, null, url, null, sub);
        }
        if (!broker.IsOnline(conn.MachineId ?? Guid.Empty)) throw new CameraException(CamError.ConnectorMissing, "Máy thu thập công trường đang không kết nối.");
        var useSub = sub && conn.RtspSubPath is not null || conn.RtspMainPath is null;
        var path = useSub ? conn.RtspSubPath! : conn.RtspMainPath!;
        var t = await video.OpenViewAsync(new StreamSource(cameraId, projectId, useSub, Target(projectId, conn), path), accountId, ct);
        await AuditAsync(projectId, cameraId, actor, "VIEW", "OK", new { sub = useSub }, ct);
        await db.SaveChangesAsync(ct);
        return new("HLS", t.Token, t.Path, null, t.ExpiresAt, useSub);
    }

    public async Task<byte[]> SnapshotAsync(Guid projectId, Guid cameraId, CancellationToken ct)
    {
        var (_, conn) = await LoadAsync(projectId, cameraId, ct);
        var cap = await db.Cameras.AsNoTracking().Where(x => x.CameraId == cameraId).Select(x => x.Capabilities).FirstAsync(ct);
        if (conn.Protocol == "CLOUD" || !(cap.RootElement.TryGetProperty("snapshot", out var s) && s.ValueKind == JsonValueKind.True))
            throw new CameraException(CamError.VideoUnavailable, "Camera không hỗ trợ chụp ảnh.");
        var t = Target(projectId, conn);
        var offset = await device.OnvifTimeAsync(t, ct) ?? TimeSpan.Zero;
        var probe = await device.OnvifProbeAsync(t, offset, ct);
        var ch = probe.Channels.FirstOrDefault(c => c.Number == (conn.ChannelNumber ?? 1)) ?? probe.Channels[0];
        return await device.SnapshotAsync(t, ch.SnapshotUri ?? throw new CameraException(CamError.VideoUnavailable, "Không có địa chỉ chụp ảnh."), ct);
    }

    public async Task PtzAsync(Guid projectId, Guid cameraId, double pan, double tilt, double zoom, string actor, CancellationToken ct)
    {
        var (cam, conn) = await LoadAsync(projectId, cameraId, ct);
        if (!(cam.Capabilities.RootElement.TryGetProperty("ptz", out var p) && p.ValueKind == JsonValueKind.True) || conn.ProfileMain is null)
            throw new CameraException(CamError.VideoUnavailable, "Camera không hỗ trợ điều khiển xoay / thu phóng.");
        var t = Target(projectId, conn);
        var offset = await device.OnvifTimeAsync(t, ct) ?? TimeSpan.Zero;
        var probe = await device.OnvifProbeAsync(t, offset, ct);
        await device.PtzAsync(t, probe.PtzXAddr ?? throw new CameraException(CamError.VideoUnavailable, "Không có dịch vụ PTZ."), conn.ProfileMain, pan, tilt, zoom, 500, ct);
        await AuditAsync(projectId, cameraId, actor, "PTZ", "OK", new { pan, tilt, zoom }, ct);
        await db.SaveChangesAsync(ct);
    }

    // ------------------------------------------------------------------ sức khỏe + khôi phục (AC-RECOVER-01)
    public async Task<int> HealthSweepAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow(); var n = 0;
        var due = await (from c in db.CameraConnections join cam in db.Cameras on c.CameraId equals cam.CameraId
                         where c.Protocol != "CLOUD" && c.NextCheckAt != null && c.NextCheckAt <= now && (cam.Status == CamStatus.Verified || cam.Status == CamStatus.Offline)
                         orderby c.NextCheckAt select new { c, cam }).Take(10).ToListAsync(ct);
        foreach (var x in due)
        {
            n++;
            string? err = null;
            if (!broker.IsOnline(x.c.MachineId ?? Guid.Empty)) err = CamError.ConnectorMissing;
            else
            {
                try { await device.RtspCodecAsync(Target(x.cam.ProjectId, x.c), x.c.RtspSubPath ?? x.c.RtspMainPath!, ct); }
                catch (CameraException ex) { err = ex.Code; }
            }
            if (err is null)
            {
                if (x.cam.Status == CamStatus.Offline) await AuditAsync(x.cam.ProjectId, x.cam.CameraId, "SYSTEM", "RECOVER", "VERIFIED", null, ct);
                x.c.FailCount = 0; x.c.LastSuccessAt = now; x.c.NextCheckAt = now.AddMinutes(10); x.cam.Status = CamStatus.Verified; x.cam.LastError = null;
            }
            else
            {
                x.c.FailCount++; x.cam.LastError = err;
                if (CamError.Permanent(err)) { x.c.NextCheckAt = null; x.cam.Status = err == CamError.AuthFailed ? CamStatus.AuthRequired : CamStatus.Unsupported; } // không dò mật khẩu
                else
                {
                    x.c.NextCheckAt = now + Backoff.Delay(x.c.FailCount, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(30));
                    if (x.c.FailCount >= 2 && x.cam.Status != CamStatus.Offline) { x.cam.Status = CamStatus.Offline; log.LogWarning("Camera {Cam}: mất kết nối ({Err})", x.cam.CameraId, err); await AuditAsync(x.cam.ProjectId, x.cam.CameraId, "SYSTEM", "OFFLINE", err, null, ct); }
                }
            }
            x.cam.UpdatedAt = now;
            await db.SaveChangesAsync(ct);
        }
        return n;
    }

    /// <summary>Ảnh tham khảo khi cảnh báo mở (QĐ Q6): đợt ACTIVE mở trong 15 phút qua, điểm đo có camera liên kết hỗ trợ chụp ảnh, chưa có ảnh.</summary>
    public async Task<int> SnapshotSweepAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow(); var since = now.AddMinutes(-15);
        var rows = await (from e in db.AlarmEpisodes.AsNoTracking()
                          join m in db.Measurements.AsNoTracking() on e.MeasurementId equals m.MeasurementId
                          join l in db.CameraSensorLinks.AsNoTracking() on m.PointId equals l.PointId
                          join cam in db.Cameras.AsNoTracking() on l.CameraId equals cam.CameraId
                          where e.Status == "ACTIVE" && e.OpenedAt >= since && cam.Status == CamStatus.Verified
                                && !db.CameraEventLinks.Any(x => x.CameraId == cam.CameraId && x.EpisodeId == e.EpisodeId)
                          select new { e.EpisodeId, e.ProjectId, e.OpenedAt, cam.CameraId, cam.Capabilities }).Take(5).ToListAsync(ct);
        foreach (var x in rows)
        {
            var link = new CameraEventLink { LinkId = Guid.CreateVersion7(), ProjectId = x.ProjectId, CameraId = x.CameraId, EpisodeId = x.EpisodeId, EventTime = x.OpenedAt, Status = "OK", CreatedAt = now };
            try
            {
                if (!(x.Capabilities.RootElement.TryGetProperty("snapshot", out var s) && s.ValueKind == JsonValueKind.True)) throw new CameraException(CamError.VideoUnavailable, "không chụp ảnh được");
                link.Snapshot = await SnapshotAsync(x.ProjectId, x.CameraId, ct); link.SnapshotType = "image/jpeg";
            }
            catch (CameraException ex) { link.Status = "FAILED"; link.ErrorCode = ex.Code; }
            db.CameraEventLinks.Add(link);
            await db.SaveChangesAsync(ct);
        }
        return rows.Count;
    }

    public async Task CleanupAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await db.CameraDiscoverySessions.Where(s => s.ExpiresAt < now).ExecuteDeleteAsync(ct);
        await db.CameraConnectionTests.Where(s => s.ExpiresAt < now).ExecuteDeleteAsync(ct);
        await db.CameraDiscoverySessions.Where(s => s.Status == "DISCOVERING" && s.StartedAt < now.AddMinutes(-2))
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.Status, "FAILED").SetProperty(s => s.ErrorCode, CamError.Timeout), ct);
        await video.CleanupAsync(ct);
    }

    // ------------------------------------------------------------------ tài khoản nền tảng đám mây theo dự án (QĐ Q3)
    public async Task SetCloudAccountAsync(Guid projectId, string provider, string appId, string appSecret, string? endpoint, string actor, CancellationToken ct)
    {
        if (provider != "IMOU") throw new CameraException(CamError.CloudUnsupported, "Chỉ hỗ trợ nền tảng Imou Open Platform.");
        if (string.IsNullOrWhiteSpace(appId) || string.IsNullOrWhiteSpace(appSecret) || appId.Length > 200 || appSecret.Length > 500) throw new CameraException("VALIDATION_ERROR", "Nhập appId và appSecret.");
        if (endpoint is { Length: > 0 } ep && (!Uri.TryCreate(ep, UriKind.Absolute, out var u) || u.Scheme != "https" || !(u.Host.EndsWith(".easy4ip.com", StringComparison.OrdinalIgnoreCase) || u.Host.EndsWith(".imoulife.com", StringComparison.OrdinalIgnoreCase) || u.Host.EndsWith(".lechange.cn", StringComparison.OrdinalIgnoreCase))))
            throw new CameraException(CamError.ScopeDenied, "Địa chỉ nền tảng phải là máy chủ HTTPS chính thức của Imou."); // chống SSRF
        var acc = await db.CameraCloudAccounts.FirstOrDefaultAsync(a => a.ProjectId == projectId && a.Provider == provider, ct);
        var blob = secrets.Protect(projectId, "app", appSecret);
        if (acc is null) db.CameraCloudAccounts.Add(new CameraCloudAccount { AccountId = Guid.CreateVersion7(), ProjectId = projectId, Provider = provider, AppId = appId.Trim(), SecretProtected = blob, Endpoint = endpoint, CreatedAt = clock.GetUtcNow(), CreatedBy = actor });
        else { acc.AppId = appId.Trim(); acc.SecretProtected = blob; acc.Endpoint = endpoint; }
        await AuditAsync(projectId, null, actor, "CLOUD_ACCOUNT", "OK", new { provider }, ct);
        await db.SaveChangesAsync(ct);
    }

    private Task AuditAsync(Guid projectId, Guid? cameraId, string actor, string action, string result, object? detail, CancellationToken ct)
    {
        db.CameraAudits.Add(new CameraAudit { AuditId = Guid.CreateVersion7(), ProjectId = projectId, CameraId = cameraId, Actor = actor, Action = action, Result = result,
            Detail = detail is null ? null : JsonSerializer.SerializeToDocument(detail, Json), At = clock.GetUtcNow() });
        return Task.CompletedTask;
    }
}
