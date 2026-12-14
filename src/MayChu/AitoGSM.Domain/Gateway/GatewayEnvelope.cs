using AitoMonitoring.Contracts.Devices;
using System.Text.Json;

namespace AitoMonitoring.Domain.Gateway;

/// <summary>
/// WECON H-AG R03 – bản tin chung cho 4 đường truyền (P1 Ethernet+MQTT/TLS, P2 4G+MQTT/TLS, P3 Ethernet+HTTPS, P4 4G+HTTPS):
/// một schema (04_gateway_telemetry_schema_v1.json), một messageId, một mô hình số thứ tự (bootId + sequence).
/// Mở rộng tương thích ngược (QĐ chủ dự án 1a, 24/11/2026): mỗi kênh có thể kèm "scale" = thang đo Z-8AI (40014–40061) để máy chủ đổi ra mA/V;
/// trường "gatewayToken" (khi WECON không đặt được header) bị bỏ khỏi bản lưu.
/// </summary>
public sealed record GwScale(int Ess, int Ees, int Nss, int Nes, int Flags)
{
    public bool Enabled => (Flags & 0x80) != 0;
    public bool IsCurrent => (Flags & 0x01) != 0;
}

public sealed record GwChannel(int Channel, int Register, int? Raw, string Quality, GwScale? Scale);
/// <summary>
/// Thiết bị trong bản tin. Mở rộng ACE ADL-200A (chủ dự án duyệt 25/11): deviceType "ACE_ADL200A" gửi NGUYÊN VĂN các dòng phản hồi MES trong "lines",
/// kèm "port" (cổng của gateway) và "measureMs" (thời gian một lần đo – để chủ dự án tự thử nghiệm); "channels" có thể rỗng.
/// </summary>
public sealed record GwDevice(string DeviceId, string DeviceType, int SlaveId, string CommStatus, string? ErrorCode, int? Status, int? Errors, IReadOnlyList<GwChannel> Channels,
    string? Port = null, int? MeasureMs = null, IReadOnlyList<string>? Lines = null);
public sealed record GwEnvelope(string SchemaVersion, string MessageType, string ProjectId, string StationId, string GatewayId, string? GatewayModel, string BootId,
    long Sequence, string MessageId, DateTimeOffset Timestamp, string NetworkType, string TransportProtocol, IReadOnlyList<GwDevice> Devices);

public static class GwQualities
{
    public const string Good = "GOOD", CommError = "COMM_ERROR", Timeout = "TIMEOUT", DeviceError = "DEVICE_ERROR", OutOfRange = "OUT_OF_RANGE", Stale = "STALE", Unknown = "UNKNOWN";
    public static readonly string[] All = [Good, CommError, Timeout, DeviceError, OutOfRange, Stale, Unknown];
}

public static class GatewayEnvelopeParser
{
    public const string TokenField = "gatewayToken";

    /// <summary>Kiểm tra theo schema v1.0 (+ phần mở rộng "scale"). Trả bản tin đã đọc hoặc danh sách lỗi tiếng Việt.</summary>
    public static (GwEnvelope? Envelope, IReadOnlyList<string> Errors) Parse(JsonElement e)
    {
        var err = new List<string>();
        string Str(JsonElement o, string k, bool required = true)
        {
            if (o.ValueKind == JsonValueKind.Object && o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String && v.GetString()!.Length > 0) return v.GetString()!;
            if (required) err.Add($"Thiếu hoặc sai trường {k}");
            return "";
        }
        if (e.ValueKind != JsonValueKind.Object) return (null, ["Bản tin phải là đối tượng JSON"]);
        var schema = Str(e, "schemaVersion"); if (schema.Length > 0 && schema != "1.0") err.Add("schemaVersion phải là 1.0");
        var type = Str(e, "messageType"); if (type.Length > 0 && type != "telemetry") err.Add("messageType phải là telemetry");
        var project = Str(e, "projectId"); var station = Str(e, "stationId"); var gw = Str(e, "gatewayId"); var boot = Str(e, "bootId"); var mid = Str(e, "messageId");
        var model = e.TryGetProperty("gatewayModel", out var gm) && gm.ValueKind == JsonValueKind.String ? gm.GetString() : null;
        long seq = -1;
        if (!e.TryGetProperty("sequence", out var sq) || sq.ValueKind != JsonValueKind.Number || !sq.TryGetInt64(out seq) || seq < 0) err.Add("sequence phải là số nguyên ≥ 0");
        DateTimeOffset ts = default;
        if (!e.TryGetProperty("timestamp", out var t) || t.ValueKind != JsonValueKind.String || !DateTimeOffset.TryParse(t.GetString(), System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal, out ts)) err.Add("timestamp phải là thời điểm ISO 8601");
        var net = Str(e, "networkType"); if (net.Length > 0 && net is not ("ETHERNET" or "4G")) err.Add("networkType: ETHERNET hoặc 4G");
        var proto = Str(e, "transportProtocol"); if (proto.Length > 0 && proto is not ("MQTT" or "HTTPS")) err.Add("transportProtocol: MQTT hoặc HTTPS");
        var devices = new List<GwDevice>();
        if (!e.TryGetProperty("devices", out var ds) || ds.ValueKind != JsonValueKind.Array) err.Add("Thiếu mảng devices");
        else foreach (var d in ds.EnumerateArray())
        {
            var did = Str(d, "deviceId"); var dtype = Str(d, "deviceType");
            int slave = d.TryGetProperty("slaveId", out var sl) && sl.ValueKind == JsonValueKind.Number && sl.TryGetInt32(out var sv) ? sv : -1;
            if (slave is < 1 or > 255) err.Add($"{did}: slaveId 1–255");
            string comm = ""; string? code = null;
            if (d.TryGetProperty("communication", out var c) && c.ValueKind == JsonValueKind.Object)
            {
                comm = Str(c, "status"); if (comm.Length > 0 && comm is not ("GOOD" or "ERROR")) err.Add($"{did}: communication.status GOOD/ERROR");
                code = c.TryGetProperty("errorCode", out var ec) && ec.ValueKind == JsonValueKind.String ? ec.GetString() : null;
            }
            else err.Add($"{did}: thiếu communication");
            int? Int(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : null;
            var chans = new List<GwChannel>();
            var isAce = dtype == AceAdl200a.DeviceType;
            List<string>? lines = null;
            if (isAce)
            {
                // ACE: dòng MES gửi nguyên văn; giới hạn kích thước để chặn bản tin bất thường (16 kênh × ≤ 3 dòng ≈ 48 dòng)
                if (d.TryGetProperty("lines", out var ls) && ls.ValueKind == JsonValueKind.Array)
                {
                    lines = [];
                    foreach (var l in ls.EnumerateArray())
                        if (l.ValueKind != JsonValueKind.String || l.GetString()!.Length > 200) { err.Add($"{did}: lines phải là chuỗi ≤ 200 ký tự"); break; }
                        else lines.Add(l.GetString()!);
                    if (lines.Count > 200) err.Add($"{did}: tối đa 200 dòng");
                }
                else if (comm == "GOOD") err.Add($"{did}: thiếu lines");
                if (slave is > AceAdl200a.MaxLogger) err.Add($"{did}: ID logger ADL-200A 1–7");
            }
            if (!d.TryGetProperty("channels", out var cs) || cs.ValueKind != JsonValueKind.Array) { if (!isAce) err.Add($"{did}: thiếu channels"); }
            else foreach (var ch in cs.EnumerateArray())
            {
                var no = Int(ch, "channel") ?? -1; if (no is < 1 or > 8) err.Add($"{did}: channel 1–8");
                var reg = Int(ch, "register") ?? -1; if (reg < 0) err.Add($"{did}: thiếu register");
                int? raw = null;
                if (ch.TryGetProperty("raw", out var r))
                {
                    if (r.ValueKind == JsonValueKind.Number && r.TryGetInt32(out var rv)) raw = rv;
                    else if (r.ValueKind != JsonValueKind.Null) err.Add($"{did} kênh {no}: raw phải là số nguyên hoặc null");
                }
                var q = Str(ch, "quality"); if (q.Length > 0 && !GwQualities.All.Contains(q)) err.Add($"{did} kênh {no}: quality không hợp lệ");
                GwScale? scale = null;
                if (ch.TryGetProperty("scale", out var s) && s.ValueKind == JsonValueKind.Object)
                {
                    var p = new[] { Int(s, "ess"), Int(s, "ees"), Int(s, "nss"), Int(s, "nes"), Int(s, "flags") };
                    if (p.Any(x => x is null)) err.Add($"{did} kênh {no}: scale cần ess, ees, nss, nes, flags");
                    else scale = new GwScale(p[0]!.Value, p[1]!.Value, p[2]!.Value, p[3]!.Value, p[4]!.Value);
                }
                chans.Add(new GwChannel(no, reg, raw, q, scale));
            }
            var port = d.TryGetProperty("port", out var pt) && pt.ValueKind == JsonValueKind.String ? pt.GetString() : null;
            devices.Add(new GwDevice(did, dtype, slave, comm, code, Int(d, "status"), Int(d, "errors"), chans, port, Int(d, "measureMs"), lines));
        }
        if (mid.Length > 0 && gw.Length > 0 && boot.Length > 0 && seq >= 0 && mid != $"{gw}-{boot}-{seq}") err.Add("messageId phải là gatewayId-bootId-sequence");
        if (err.Count > 0) return (null, err);
        return (new GwEnvelope(schema, type, project, station, gw, model, boot, seq, mid, ts, net, proto, devices), []);
    }

    /// <summary>Bỏ mã bí mật khỏi bản tin trước khi lưu/ghi nhật ký (NFR-02: không lưu, không log bí mật).</summary>
    public static byte[] StripSecret(JsonElement e)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            foreach (var p in e.EnumerateObject()) if (p.Name != TokenField) p.WriteTo(w);
            w.WriteEndObject();
        }
        return ms.ToArray();
    }
}

/// <summary>
/// Đổi số chuẩn hóa Z-8AI → đại lượng điện, ĐÚNG công thức bộ thu thập (Collector SenecaScale, SENECA-SRS-26):
/// E = ESS + (N−NSS)×(EES−ESS)/(NES−NSS); ESS/EES theo µA (dòng) hoặc mV (áp). NES = NSS → không công bố giá trị.
/// </summary>
public static class Z8AiScale
{
    public const int RangeLimit = 32000;
    public static short ToInt16(int u) => unchecked((short)(ushort)u);

    /// <summary>Giá trị gửi vào lõi tính: mA (dòng) hoặc V (áp); null khi không đổi được.</summary>
    public static (double? Value, string Unit, string Dimension, string? Note) Convert(int raw, GwScale s)
    {
        var n = ToInt16(raw);
        short ess = ToInt16(s.Ess), ees = ToInt16(s.Ees), nss = ToInt16(s.Nss), nes = ToInt16(s.Nes);
        var unit = s.IsCurrent ? "mA" : "V"; var dim = s.IsCurrent ? "current" : "voltage";
        if (nes == nss) return (null, unit, dim, "INVALID_SCALE");
        var e = ess + (double)(n - nss) * (ees - ess) / (nes - nss);
        string? note = Math.Abs((int)n) > RangeLimit ? "N_OUT_OF_RANGE" : s.IsCurrent && ess > 0 && e < 0.9 * ess ? "SIGNAL_LOSS_SUSPECT" : null;
        return (e / 1000.0, unit, dim, note);
    }
}

/// <summary>Theo dõi số thứ tự trong một bootId (FR-006/FR-007, T10, T13).</summary>
public static class GatewaySequence
{
    /// <summary>Khoảng bị thiếu giữa lần cuối và lần này (vd. 101 → 103 thiếu 102..102). null = không thiếu / không xác định.</summary>
    public static (long From, long To)? Gap(long? last, long current) => last is { } l && current > l + 1 ? (l + 1, current - 1) : null;
}
