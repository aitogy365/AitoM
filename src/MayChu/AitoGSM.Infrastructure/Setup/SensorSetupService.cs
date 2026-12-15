using AitoGSM.Contracts.Devices;
using System.Text.Json;
using AitoGSM.Contracts.Edge;
using AitoGSM.Domain.Alarms;
using AitoGSM.Domain.Engineering;
using AitoGSM.Domain.Setup;
using AitoGSM.Infrastructure.Alarms;
using AitoGSM.Infrastructure.Engineering;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.TimeSeries;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AitoGSM.Infrastructure.Setup;

public sealed record SignalInput(string Code, Guid? ChannelId, Dictionary<string, double>? Coefficients, double? ZeroR0, double? ZeroT0,
    string? Direction, double? Yellow, double? Orange, double? Red);

public sealed record InstallSensorRequest(string Name, string SensorType, string Quantity, string Unit, string Method, string Serial,
    double? RangeMin, double? RangeMax, double? Lat, double? Lon, double? Elevation, List<SignalInput> Signals);

public sealed record UpdateSensorRequest(double? Lat, double? Lon, double? Elevation, List<SignalInput> Signals, string? Name = null, string? Serial = null,
    string? SensorType = null, string? Quantity = null, string? Unit = null, string? Method = null, double? RangeMin = null, double? RangeMax = null);
public sealed record ReplaceSensorRequest(string Serial, List<SignalInput> Signals);
/// <summary>Phương thức kết nối datalogger: COLLECTOR (máy thu thập tại trạm) hoặc WECON (qua gateway: cổng, slave, baud, parity, stop bits).</summary>
/// <summary>
/// Phương thức kết nối. COLLECTOR: máy thu thập tại trạm đọc RS485 – Port/SlaveId/BaudRate/Parity/StopBits tùy chọn (bỏ trống = giữ như cũ);
/// SourceIdentityId = máy thu thập nào đọc (thường lấy từ "Phát hiện thiết bị"). WECON: gateway WECON (GatewayId + cổng gateway…).
/// </summary>
public sealed record ConnectionInput(string Via, Guid? GatewayId = null, string? Port = null, int? SlaveId = null, int? BaudRate = null, string? Parity = null, int? StopBits = null,
    Guid? SourceIdentityId = null, int? PollSeconds = null, Guid? MachineId = null, List<string>? Dimensions = null, int? ListenPort = null, string? ClockTimezone = null,
    string? Host = null, int? TcpPort = null);
public static class Connections { public const string Collector = "COLLECTOR", Wecon = "WECON"; }
public sealed record MoveSensorRequest(List<SignalInput> Signals);

public sealed record PreviewSignal(string Code, double? Raw, string? RawUnit, double? Temperature, double? Digit, double? Value, string Unit, string Quality,
    string? Reason, bool? InRange, DateTimeOffset? At);

/// <summary>Lỗi kiểm tra đầu vào – lớp API trả 422 với danh sách lỗi tiếng Việt.</summary>
public sealed class SetupValidationException(IReadOnlyList<string> errors) : Exception(string.Join("; ", errors))
{
    public IReadOnlyList<string> Errors { get; } = errors;
}

/// <summary>
/// Thiết lập theo cảm biến (QĐ chủ dự án 24/11/2026): MỘT lần Lưu cho mỗi kênh là HOÀN TẤT – tạo cảm biến (serial), vị trí đo (= cảm biến, tọa độ WGS84),
/// nối kênh cho từng tín hiệu, hệ số theo tờ Calibration, số đọc zero, công thức, đủ 3 ngưỡng; tất cả có hiệu lực ngay (AITOGY nhập là tự duyệt),
/// không giấy tờ/phê duyệt/lý do trên giao diện – lịch sử vẫn ghi ngầm (phiên bản, người, thời điểm, nhật ký kiểm toán).
/// Khai báo muộn trên kênh đã có số đọc thô → công thức hiệu lực từ lúc kênh có số liệu, lõi tính tự tính lại số liệu cũ (QĐ 3a).
/// </summary>
public sealed class SensorSetupService(AitoDbContext db, SpatialValueQueries latest, EngineeringService eng, Access.AccessService access, TimeProvider clock,
    ILogger<SensorSetupService> log)
{
    public const string LibManufacturer = "AITOGY-LIB";
    private const string TempDimension = "temperature";

    private sealed record Ctx(Guid ProjectId, string Actor, DateTimeOffset Now);
    private sealed record ActiveMap(SourceMappingVersion Map, Measurement Meas, string Dimension);

    // ======================================================================= Thêm datalogger
    public async Task<(Datalogger Logger, Station Station, int Channels)> AddDataloggerAsync(Guid projectId, string profileCode, string serial, string stationName,
        int? channels, string actor, CancellationToken ct, ConnectionInput? connection = null)
    {
        var errors = new List<string>();
        var type = SetupLibrary.Datalogger(profileCode);
        serial = serial?.Trim() ?? ""; stationName = stationName?.Trim() ?? "";
        if (type is null) errors.Add("Chọn loại datalogger trong thư viện.");
        else if (!type.Ready) errors.Add($"{type.NameVi}: {type.NotReadyReason}.");
        // BUG-2 (15/12/2026, phương án a): cấu hình tại văn phòng trước khi có thiết bị – chưa có serial vẫn lưu được (mã tạm CHUA-CO-…, như cảm biến),
        // bổ sung serial thật sau bằng cách mở lại dự án. Giao diện coi mã tạm là "Chưa có serial".
        if (serial.Length == 0) serial = AutoSerial();
        if (serial.Length > 64) errors.Add("Serial datalogger tối đa 64 ký tự.");
        if (stationName.Length is 0 or > 80) errors.Add("Nhập tên datalogger / trạm (vd. Trạm đập chính).");
        var n = channels ?? type?.DefaultChannels ?? 0;
        if (n is < 1 or > 64) errors.Add("Số kênh 1–64.");
        if (errors.Count > 0) throw new SetupValidationException(errors);
        if (await db.Dataloggers.AnyAsync(d => d.Manufacturer == type!.Manufacturer && d.ModelCode == type.Model && d.SerialNumber == serial, ct))
            throw new SetupValidationException([$"Datalogger {type!.Model} serial {serial} đã có trong hệ thống."]);
        var profile = await db.DeviceProfiles.AsNoTracking().SingleOrDefaultAsync(p => p.Code == type!.ProfileCode, ct)
            ?? throw new SetupValidationException([$"Máy chủ thiếu hồ sơ thiết bị {type!.ProfileCode}."]);

        var now = clock.GetUtcNow();
        var d = new Datalogger
        {
            DataloggerId = Guid.CreateVersion7(), Manufacturer = type!.Manufacturer, ModelCode = type.Model, SerialNumber = serial, ProfileCode = type.ProfileCode,
            // ASCII_SERIAL (ACE ADL-200A) chưa có tuyến cho tới khi nối gateway WECON
            Transport = profile.InterfaceType switch { "MODBUS_RTU" => Transports.Rs485, "ASCII_SERIAL" => null, var it => it },
        };
        if (connection is { Via: Connections.Wecon } or { Via: Connections.Collector, Port: not null } or { Via: Connections.Collector, ListenPort: not null }
            or { Via: Connections.Collector, MachineId: not null } or { Via: Connections.Collector, Host: not null }) await ApplyConnectionAsync(projectId, d, connection, ct);
        db.Dataloggers.Add(d);
        var station = await db.Stations.FirstOrDefaultAsync(s => s.ProjectId == projectId && s.Name == stationName, ct);
        if (station is null)
        {
            var baseCode = Slug(stationName);
            var code = baseCode;
            for (var i = 2; await db.Stations.AnyAsync(s => s.ProjectId == projectId && s.Code == code, ct); i++) code = $"{baseCode}-{i}";
            station = new Station { StationId = Guid.CreateVersion7(), ProjectId = projectId, Code = code, Name = stationName };
            db.Stations.Add(station);
        }
        db.StationDeviceAssignments.Add(new StationDeviceAssignment
        {
            AssignmentId = Guid.CreateVersion7(), StationId = station.StationId, DeviceKind = "DATALOGGER", DeviceId = d.DataloggerId,
            EffectiveFrom = now, RecordedAt = now, ChangeReason = "Thêm datalogger", ChangedBy = actor,
        });
        for (var i = 1; i <= n; i++)
            db.PhysicalChannels.Add(new PhysicalChannel { ChannelId = Guid.CreateVersion7(), DataloggerId = d.DataloggerId, ChannelCode = i.ToString(), SignalKind = type.ChannelKind });
        Audit(actor, "setup.datalogger.add", "datalogger", d.DataloggerId, projectId, new { type.ProfileCode, serial, station = station.Code, channels = n });
        await db.SaveChangesAsync(ct);
        return (d, station, n);
    }

    // ======================================================================= Lắp cảm biến (một lần Lưu)
    public async Task<Guid> InstallAsync(Guid projectId, Guid dataloggerId, InstallSensorRequest r, string actor, CancellationToken ct)
    {
        var c = new Ctx(projectId, actor, clock.GetUtcNow());
        if (string.IsNullOrWhiteSpace(r.Serial)) r = r with { Serial = AutoSerial() };
        if (r.Lat is null && r.Lon is null && await db.Projects.AsNoTracking().SingleOrDefaultAsync(x => x.ProjectId == projectId, ct) is { Latitude: { } pla, Longitude: { } plo })
            r = r with { Lat = pla, Lon = plo }; // chưa nhập tọa độ → lấy vị trí dự án
        var (type, q, method) = await CheckInstallAsync(projectId, dataloggerId, r, ct);
        var name = r.Name.Trim();
        await using var tx = await TxAsync(ct);

        // Kênh đang có số đọc thô (chưa gắn cảm biến) → dùng lại phép đo thô để số liệu liền mạch; công thức hiệu lực từ lúc kênh có số liệu (3a).
        var plans = new List<(SignalDef Sig, SignalInput In, PhysicalChannel Ch, List<ActiveMap> Old)>();
        foreach (var sig in type.Signals)
        {
            var input = r.Signals.Single(s => (s.Code ?? "") == sig.Code);
            var ch = await db.PhysicalChannels.SingleAsync(x => x.ChannelId == input.ChannelId, ct);
            plans.Add((sig, input, ch, await ActiveMapsAsync(ch.ChannelId, c.Now, ct)));
        }
        // Hiệu lực từ lần ĐẦU chuỗi thô được nối (kể cả các lần nối kênh trước) → lõi tính tính lại toàn bộ số liệu cũ (3a).
        var reusedIds = plans.SelectMany(p => p.Old).Select(o => o.Meas.MeasurementId).Distinct().ToList();
        var firstMap = reusedIds.Count == 0 ? (DateTimeOffset?)null : await db.SourceMappingVersions.AsNoTracking()
            .Where(m => reusedIds.Contains(m.MeasurementId) && m.SupersededAt == null).MinAsync(m => (DateTimeOffset?)m.EffectiveFrom, ct);
        var eff0 = firstMap is { } fm && fm < c.Now ? fm : c.Now;
        // Ngưỡng cũ đặt trên số đọc thô (vd. theo mA) thay bằng ngưỡng của cảm biến – không cảnh báo theo tín hiệu thô nữa.
        foreach (var rule in await db.ThresholdRules.Where(x => reusedIds.Contains(x.MeasurementId) && x.Status == AlarmRuleStatuses.Active && x.EffectiveTo == null).ToListAsync(ct))
        { rule.EffectiveTo = c.Now; rule.Status = AlarmRuleStatuses.Revoked; rule.RevokedReason = "Thay bằng ngưỡng của cảm biến (thiết lập theo cảm biến)"; }

        var sensor = new PhysicalSensor
        {
            SensorId = Guid.CreateVersion7(), Manufacturer = LibManufacturer, ModelCode = type.Code, SerialNumber = r.Serial.Trim(), Status = "installed",
            SensorTypeCode = type.Code, RangeMin = r.RangeMin, RangeMax = r.RangeMax, RangeUnit = r.Unit,
        };
        db.PhysicalSensors.Add(sensor);
        var point = new MonitoringPoint { PointId = Guid.CreateVersion7(), ProjectId = projectId, Code = name, Name = name, PointType = type.Code };
        db.MonitoringPoints.Add(point);
        if (r.Lat is { } la0 && r.Lon is { } lo0) db.GeometryVersions.Add(Geometry(c, point.PointId, la0, lo0, r.Elevation, eff0));
        db.InstallationVersions.Add(new InstallationVersion
        {
            InstallationVersionId = Guid.CreateVersion7(), PointId = point.PointId, SensorId = sensor.SensorId, EffectiveFrom = eff0, RecordedAt = c.Now,
            ChangeReason = "Lắp cảm biến", ChangedBy = actor,
        });
        await db.SaveChangesAsync(ct);

        var identity = await IdentityForLoggerAsync(projectId, dataloggerId, ct);
        // Lượt 1: phần tử đo + chuỗi số đọc thô của MỌI tín hiệu (công thức gộp cần đủ trước khi tạo).
        var built = new Dictionary<string, Built>();
        foreach (var (sig, input, ch, old) in plans)
        {
            var element = await ElementAsync(sensor.SensorId, sig, ct);
            var outCode = type.MultiSignal ? $"{name}-{sig.Code}" : name;
            var (dim, unit) = SignalKinds.Raw(sig.Kind);
            var primary = await RawAsync(c, identity, ch, old, dim, unit, $"{outCode}-{RawSuffix(sig.Kind)}", point.PointId, sensor.SensorId, ct);
            var temp = sig.WithTemperature ? await RawAsync(c, identity, ch, old, TempDimension, "°C", $"{outCode}-T", point.PointId, sensor.SensorId, ct) : null;
            foreach (var o in old.Where(o => o.Dimension != dim && o.Dimension != TempDimension)) o.Map.EffectiveTo = c.Now; // tín hiệu khác loại trên kênh: đóng
            built[sig.Code] = new(element, primary, temp);
        }
        // Lượt 2: kết quả kỹ thuật + ngưỡng cho tín hiệu chính; dây phụ chỉ có hệ số/zero riêng (nếu có).
        foreach (var (sig, input, _, _) in plans)
        {
            var b = built[sig.Code];
            if (sig.IsAux) { AddAux(c, sensor.SensorId, b.Element, sig, r.Unit, input, eff0); continue; }
            var outCode = type.MultiSignal ? $"{name}-{sig.Code}" : name;
            var output = new Measurement { MeasurementId = Guid.CreateVersion7(), ProjectId = projectId, PointId = point.PointId, Code = outCode,
                QuantityId = (await QuantityAsync(q.Dimension, r.Unit, q.Code, ct)).QuantityId };
            db.Measurements.Add(output);
            await db.SaveChangesAsync(ct);
            AddEngineering(c, sensor.SensorId, b.Element, method, q, r.Unit, input, r.RangeMin, r.RangeMax, output.MeasurementId, b.Primary, b.Temperature, eff0, 1,
                ExtrasFor(type, sig.Code, built));
            AddRule(c, output.MeasurementId, r.Unit, input, null);
        }
        Audit(actor, "setup.sensor.install", "monitoring_point", point.PointId, projectId,
            new { name, type = type.Code, serial = sensor.SerialNumber, method, unit = r.Unit, r.RangeMin, r.RangeMax, r.Lat, r.Lon, r.Elevation, effectiveFrom = eff0,
                  signals = r.Signals.Select(s => new { s.Code, s.ChannelId, s.Coefficients, s.ZeroR0, s.ZeroT0, s.Direction, s.Yellow, s.Orange, s.Red }) });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return point.PointId;
    }

    // ======================================================================= Tính thử (không ghi gì)
    public async Task<IReadOnlyList<PreviewSignal>> PreviewAsync(Guid projectId, InstallSensorRequest r, CancellationToken ct)
    {
        var type = SetupLibrary.Sensor(r.SensorType) ?? throw new SetupValidationException(["Chọn loại cảm biến."]);
        var q = type.Quantities.FirstOrDefault(x => x.Code == r.Quantity) ?? type.Quantities[0];
        var unit = string.IsNullOrWhiteSpace(r.Unit) ? q.Units[0] : r.Unit;
        var method = string.IsNullOrWhiteSpace(r.Method) ? type.Methods[0] : r.Method;
        var info = EngineeringMethods.Find(method) ?? throw new SetupValidationException(["Công thức không có trong thư viện."]);
        var now = clock.GetUtcNow();
        var outList = new List<PreviewSignal>();
        var readings = new Dictionary<string, (double? Raw, double? T, DateTimeOffset? At)>();
        foreach (var sig in type.Signals)
        {
            var input = r.Signals?.FirstOrDefault(s => (s.Code ?? "") == sig.Code);
            var (dim, _) = SignalKinds.Raw(sig.Kind);
            var reading = input?.ChannelId is { } chId ? await LatestOnChannelAsync(projectId, chId, now, ct) : null;
            readings[sig.Code] = (reading?.GetValueOrDefault(dim).Value, reading?.GetValueOrDefault(TempDimension).Value, reading?.GetValueOrDefault(dim).At);
        }
        foreach (var sig in type.Signals)
        {
            var input = r.Signals?.FirstOrDefault(s => (s.Code ?? "") == sig.Code);
            var (_, rawUnit) = SignalKinds.Raw(sig.Kind);
            var (raw, t, at) = readings[sig.Code];
            double? digit = sig.Kind == SignalKinds.VibratingWire && raw is { } hz ? EngineeringMethods.Digit(hz) : null;
            if (sig.IsAux) { outList.Add(new(sig.Code, raw, rawUnit, t, digit, null, unit, ResultQuality.NotEvaluated, "Dây phụ – góp vào kết quả của tín hiệu chính", null, at)); continue; }
            if (raw is null) { outList.Add(new(sig.Code, null, rawUnit, t, null, null, unit, ResultQuality.Unavailable, "Kênh chưa có số đọc", null, at)); continue; }
            if (r.RangeMin is not { } lo || r.RangeMax is not { } hi) { outList.Add(new(sig.Code, raw, rawUnit, t, digit, null, unit, ResultQuality.Unavailable, "Nhập dải đo", null, at)); continue; }
            var coef = SetupLibrary.FullCoefficients(method, input?.Coefficients ?? [], lo, hi);
            var p = Params(method, q, coef);
            var zero = info.RequiresZero ? (input?.ZeroR0 is { } r0 ? new ZeroReading(r0, input.ZeroT0) : null) : null;
            if (info.RequiresZero && zero is null) { outList.Add(new(sig.Code, raw, rawUnit, t, digit, null, unit, ResultQuality.Unavailable, "Nhập số đọc zero", null, at)); continue; }
            var errs = EngineeringMethods.Validate(method, new Calibration(coef, unit), zero, p);
            if (errs.Count > 0) { outList.Add(new(sig.Code, raw, rawUnit, t, digit, null, unit, ResultQuality.Unavailable, string.Join("; ", errs), null, at)); continue; }
            var extras = type.ExtrasOf(sig.Code).Select(s =>
            {
                var inp = r.Signals?.FirstOrDefault(x => (x.Code ?? "") == s.Code);
                var rd = readings[s.Code];
                return new ExtraInput(s.Code, rd.Raw, rd.T, inp?.Coefficients, inp?.ZeroR0 is { } z ? new ZeroReading(z, inp.ZeroT0) : null);
            }).ToList();
            var res = EngineeringMethods.Compute(method, new Calibration(coef, unit), zero, p, new MethodInput(raw, t, Extras: extras.Count == 0 ? null : extras));
            bool? inRange = res.Value is { } v ? v >= Math.Min(lo, hi) - Math.Abs(hi - lo) * 0.1 && v <= Math.Max(lo, hi) + Math.Abs(hi - lo) * 0.1 : null;
            outList.Add(new(sig.Code, raw, rawUnit, t, digit, res.Value, res.Unit, res.Quality, res.Reason, inRange, at));
        }
        return outList;
    }

    // ======================================================================= Sửa (đính chính hệ số, zero, ngưỡng, tọa độ)
    public async Task<IReadOnlyList<Guid>> UpdateAsync(Guid projectId, Guid pointId, UpdateSensorRequest r, string actor, CancellationToken ct)
    {
        var c = new Ctx(projectId, actor, clock.GetUtcNow());
        var cur = await CurrentAsync(projectId, pointId, c.Now, ct);
        var errors = new List<string>();
        // Sửa được MỌI trường (QĐ 24/11/2026): ô để trống = giữ nguyên. Đổi loại chỉ trong cùng cấu trúc tín hiệu (khác cấu trúc → Xóa rồi Lắp mới).
        var type = r.SensorType is { Length: > 0 } tc ? SetupLibrary.Sensor(tc) : cur.Type;
        if (type is null) throw new SetupValidationException(["Loại cảm biến không có trong thư viện."]);
        if (!type.Signals.Select(x => (x.Code, x.Kind)).SequenceEqual(cur.Type.Signals.Select(x => (x.Code, x.Kind))))
            errors.Add("Loại mới khác cấu trúc tín hiệu (số kênh / dây rung – analog) – hãy Xóa cảm biến rồi Lắp mới.");
        var q = r.Quantity is { Length: > 0 } qc ? type.Quantities.FirstOrDefault(x => x.Code == qc) : type.Quantities.FirstOrDefault(x => x.Code == cur.Quantity.Code) ?? type.Quantities[0];
        var unit = r.Unit is { Length: > 0 } u ? u : cur.Unit;
        var method = r.Method is { Length: > 0 } mc ? mc : cur.Method;
        var lo = r.RangeMin ?? cur.Sensor.RangeMin; var hi = r.RangeMax ?? cur.Sensor.RangeMax;
        if (q is null) errors.Add("Chọn đại lượng đo.");
        else if (!q.Units.Contains(unit)) errors.Add("Đơn vị không thuộc đại lượng đã chọn.");
        if (!type.Methods.Contains(method)) errors.Add("Công thức không thuộc loại cảm biến.");
        else if (q?.OnlyMethods is { } om && !om.Contains(method)) errors.Add($"Đại lượng {q.LabelVi} chỉ tính được với công thức riêng của hãng (vd. GINTEC XTP).");
        if (RangeError(lo, hi) is { } re) errors.Add(re);
        var name = r.Name?.Trim() is { Length: > 0 } nn ? nn : cur.Name;
        if (name.Length > 40) errors.Add("Tên tối đa 40 ký tự.");
        if (name != cur.Name)
        {
            if (await db.MonitoringPoints.AnyAsync(x => x.ProjectId == projectId && x.Code == name && x.PointId != pointId, ct)) errors.Add($"Tên {name} đã có trong dự án.");
            var newCodes = cur.Signals.Select(s => type.MultiSignal ? $"{name}-{s.Code}" : name).ToList();
            var own = cur.Signals.SelectMany(s => new[] { s.Output.MeasurementId, s.Primary.MeasurementId }.Concat(s.Temperature is null ? [] : [s.Temperature.MeasurementId])).ToList();
            if (await db.Measurements.AnyAsync(m => m.ProjectId == projectId && newCodes.Contains(m.Code) && !own.Contains(m.MeasurementId), ct))
                errors.Add($"Tên {name} trùng một chuỗi số liệu đã có.");
        }
        var serial = r.Serial?.Trim() is { Length: > 0 } sn ? sn : cur.Sensor.SerialNumber;
        if (serial.Length > 64) errors.Add("Serial tối đa 64 ký tự.");
        else if (!string.Equals(serial, cur.Sensor.SerialNumber, StringComparison.OrdinalIgnoreCase) && await SerialTakenAsync(serial, ct))
            errors.Add($"Serial {serial} đã thuộc một cảm biến khác.");
        if ((r.Lat is not null || r.Lon is not null) && SetupLibrary.CheckLatLon(r.Lat, r.Lon) is { } ge) errors.Add(ge);
        if (errors.Count == 0) CheckSignals(type, method, unit, r.Signals, errors, needChannel: false, rangeMin: lo, rangeMax: hi, q: q);
        if (errors.Count > 0) throw new SetupValidationException(errors);
        await using var tx = await TxAsync(ct);
        var recalc = new List<Guid>();

        // Tên, serial, loại, dải đo – đính chính trực tiếp (lịch sử nằm ở nhật ký thay đổi)
        if (name != cur.Name)
        {
            var point = await db.MonitoringPoints.SingleAsync(x => x.PointId == pointId, ct);
            point.Code = name; point.Name = name;
            foreach (var s in cur.Signals)
            {
                var outCode = type.MultiSignal ? $"{name}-{s.Code}" : name;
                foreach (var m in new[] { s.Output, s.Primary }.Concat(s.Temperature is null ? [] : [s.Temperature]))
                    if (m == s.Output) { if (!s.Aux) m.Code = outCode; } // kết quả của dây phụ là của tín hiệu chính – giữ tên tín hiệu chính
                    else if (m.Code.StartsWith((type.MultiSignal ? $"{cur.Name}-{s.Code}" : cur.Name) + "-", StringComparison.Ordinal))
                        m.Code = outCode + m.Code[(type.MultiSignal ? $"{cur.Name}-{s.Code}" : cur.Name).Length..];
            }
        }
        cur.Sensor.SerialNumber = serial; cur.Sensor.SensorTypeCode = type.Code; cur.Sensor.ModelCode = type.Code;
        cur.Sensor.RangeMin = lo; cur.Sensor.RangeMax = hi; cur.Sensor.RangeUnit = unit;
        await db.SaveChangesAsync(ct);

        // Tọa độ: đính chính bản hiện hành (cùng hiệu lực), bản cũ giữ trong lịch sử.
        var g = await db.GeometryVersions.Where(x => x.ObjectKind == "POINT" && x.ObjectId == pointId && x.Status == ApprovalStatuses.Approved && x.SupersededAt == null)
            .OrderByDescending(x => x.EffectiveFrom).FirstOrDefaultAsync(ct);
        if (r.Lat is not null && r.Lon is not null && (g is null || g.Wgs84Lat != r.Lat || g.Wgs84Lon != r.Lon || g.Elevation != r.Elevation))
        {
            var from = g?.EffectiveFrom ?? c.Now;
            if (g is not null) { g.SupersededAt = c.Now; await db.SaveChangesAsync(ct); }
            db.GeometryVersions.Add(Geometry(c, pointId, r.Lat!.Value, r.Lon!.Value, r.Elevation, from, g is null ? 1 : g.Revision + 1));
        }
        var quantityChanged = q!.Dimension != (await db.QuantityDefinitions.AsNoTracking().SingleAsync(x => x.QuantityId == cur.Signals[0].Output.QuantityId, ct)).Dimension
            || unit != cur.Unit;
        foreach (var s in cur.Signals)
        {
            var input = r.Signals.Single(x => (x.Code ?? "") == s.Code);
            var info = EngineeringMethods.Find(method)!;
            var coef = SetupLibrary.FullCoefficients(method, input.Coefficients ?? [], lo, hi);
            if (s.Aux)
            {
                // Dây phụ: chỉ đính chính hệ số/zero riêng (cảm biến chuẩn); kết quả của tín hiệu chính tính lại.
                if (type.Signals.First(x => x.Code == s.Code).Role != SignalDef.AuxCal) continue;
                if (await SupersedeAuxAsync(c, cur.Sensor.SensorId, s.ElementId, input.Coefficients ?? [], unit, input, ct)) recalc.Add(s.Formula.FormulaId);
                continue;
            }
            if (quantityChanged) s.Output.QuantityId = (await QuantityAsync(q.Dimension, unit, q.Code, ct)).QuantityId;
            var cal = await db.CalibrationVersions.Where(x => x.SensorId == cur.Sensor.SensorId && x.ElementId == s.ElementId && x.Status == ApprovalStatuses.Approved
                && x.SupersededAt == null).OrderByDescending(x => x.EffectiveFrom).FirstAsync(ct);
            var zero = await db.ZeroReadings.Where(x => x.SensorId == cur.Sensor.SensorId && x.ElementId == s.ElementId && x.Status == ApprovalStatuses.Approved
                && x.SupersededAt == null).OrderByDescending(x => x.EffectiveFrom).FirstOrDefaultAsync(ct);
            var calChanged = !SameCoef(cal.Coefficients, coef) || cal.OutputUnit != unit;
            // zero để trống = giữ zero đang có (QĐ 26/11/2026: bổ sung dần, không bắt buộc)
            var zeroChanged = info.RequiresZero && input.ZeroR0 is not null && (zero is null || zero.R0Digit != input.ZeroR0 || zero.T0Celsius != input.ZeroT0);
            if (calChanged)
            {
                cal.SupersededAt = c.Now; await db.SaveChangesAsync(ct);
                db.CalibrationVersions.Add(Cal(c, cur.Sensor.SensorId, s.ElementId, coef, unit, cal.EffectiveFrom));
            }
            if (zeroChanged)
            {
                var from = zero?.EffectiveFrom ?? cal.EffectiveFrom;
                if (zero is not null) { zero.SupersededAt = c.Now; await db.SaveChangesAsync(ct); }
                db.ZeroReadings.Add(Zero(c, cur.Sensor.SensorId, s.ElementId, input.ZeroR0!.Value, input.ZeroT0, from));
            }
            var f = s.Formula;
            var p = Params(method, q, coef, StoredExtras(f));
            if (method != f.Method || JsonSerializer.Serialize(p, EngineeringService.ParamJson) != f.Parameters.RootElement.GetRawText())
            {
                // Đính chính công thức cùng hiệu lực; công thức mới chưa có mốc → lõi tính AUTO tự tính lại toàn bộ khoảng hiệu lực.
                f.SupersededAt = c.Now; await db.SaveChangesAsync(ct);
                var nf = Formula(c, cur.Sensor.SensorId, s.ElementId, method, q, coef, f.OutputMeasurementId, f.FrequencyMeasurementId,
                    f.TemperatureMeasurementId, f.EffectiveFrom, f.Revision + 1, StoredExtras(f));
                nf.EffectiveTo = f.EffectiveTo;
                db.Formulas.Add(nf);
                // Chủ dự án 29/11/2026: đổi hệ số → TOÀN BỘ giá trị của cảm biến cập nhật ngay. Lượt AUTO bỏ qua mốc đã có kết quả (của công thức cũ)
                // → phải tính lại tường minh toàn khoảng hiệu lực bằng công thức mới, không chờ AUTO.
                recalc.Add(nf.FormulaId);
            }
            else if (calChanged || zeroChanged || quantityChanged) recalc.Add(f.FormulaId);
            AddRule(c, s.Output.MeasurementId, unit, input, await ActiveRuleAsync(s.Output.MeasurementId, ct));
        }
        recalc = [.. recalc.Distinct()];
        Audit(actor, "setup.sensor.update", "monitoring_point", pointId, projectId,
            new { name, serial, type = type.Code, quantity = q.Code, unit, method, rangeMin = lo, rangeMax = hi, r.Lat, r.Lon, r.Elevation,
                  signals = r.Signals.Select(s => new { s.Code, s.Coefficients, s.ZeroR0, s.ZeroT0, s.Direction, s.Yellow, s.Orange, s.Red }) });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return recalc;
    }

    // ======================================================================= Sửa datalogger
    public async Task UpdateDataloggerAsync(Guid projectId, Guid dataloggerId, string? serial, string? stationName, int? channels, string actor, CancellationToken ct,
        ConnectionInput? connection = null)
    {
        var now = clock.GetUtcNow();
        if (!await LoggerInProjectAsync(projectId, dataloggerId, now, ct)) throw new SetupValidationException(["Datalogger không thuộc dự án."]);
        var d = await db.Dataloggers.SingleAsync(x => x.DataloggerId == dataloggerId, ct);
        var errors = new List<string>();
        var sn = serial?.Trim();
        if (sn is { Length: > 0 } && sn != d.SerialNumber)
        {
            if (sn.Length > 64) errors.Add("Serial tối đa 64 ký tự.");
            else if (await db.Dataloggers.AnyAsync(x => x.Manufacturer == d.Manufacturer && x.ModelCode == d.ModelCode && x.SerialNumber == sn && x.DataloggerId != d.DataloggerId, ct))
                errors.Add($"Đã có datalogger {d.ModelCode} serial {sn}.");
        }
        var chans = await db.PhysicalChannels.Where(x => x.DataloggerId == dataloggerId).ToListAsync(ct);
        var removeList = new List<PhysicalChannel>();
        if (channels is { } n)
        {
            if (n is < 1 or > 64) errors.Add("Số kênh 1–64.");
            removeList = chans.Where(x => int.TryParse(x.ChannelCode, out var k) && k > n).ToList();
            var ids = removeList.Select(x => (Guid?)x.ChannelId).ToList();
            if (await db.SourceMappingVersions.AnyAsync(m => ids.Contains(m.ChannelId), ct))
                errors.Add("Không bớt được kênh đã từng nối cảm biến/số liệu – gỡ hoặc chuyển cảm biến trước.");
        }
        if (stationName is not null && stationName.Trim().Length is 0 or > 80) errors.Add("Tên / trạm 1–80 ký tự.");
        if (errors.Count > 0) throw new SetupValidationException(errors);
        var old = new { d.SerialNumber, channels = chans.Count };
        if (sn is { Length: > 0 }) d.SerialNumber = sn;
        if (stationName is not null)
        {
            var st = await (from a in db.StationDeviceAssignments join s in db.Stations on a.StationId equals s.StationId
                            where a.DeviceId == dataloggerId && a.SupersededAt == null && (a.EffectiveTo == null || a.EffectiveTo > now) select s).FirstAsync(ct);
            st.Name = stationName.Trim();
        }
        if (channels is { } nn)
        {
            foreach (var x in removeList) db.PhysicalChannels.Remove(x);
            var type = SetupLibrary.Datalogger(d.ProfileCode);
            var have = chans.Select(x => x.ChannelCode).ToHashSet();
            for (var i = 1; i <= nn; i++)
                if (!have.Contains(i.ToString()))
                    db.PhysicalChannels.Add(new PhysicalChannel { ChannelId = Guid.CreateVersion7(), DataloggerId = d.DataloggerId, ChannelCode = i.ToString(), SignalKind = type?.ChannelKind ?? chans.FirstOrDefault()?.SignalKind });
        }
        if (connection is not null) await ApplyConnectionAsync(projectId, d, connection, ct);
        Audit(actor, "setup.datalogger.update", "datalogger", dataloggerId, projectId, new { old, serial = d.SerialNumber, stationName, channels, connection });
        await db.SaveChangesAsync(ct);
    }

    // ======================================================================= Phương thức kết nối của datalogger
    /// <summary>
    /// Nối Z-8AI qua gateway WECON (cổng RS485 của gateway, địa chỉ slave, baud…). Cấu hình này website gửi xuống gateway (điều khiển từ xa);
    /// "COLLECTOR" = trả về đọc bằng máy thu thập tại trạm (giữ cấu hình RS485 cũ nếu có).
    /// </summary>
    private async Task ApplyConnectionAsync(Guid projectId, Datalogger d, ConnectionInput c, CancellationToken ct)
    {
        var ace = d.ProfileCode == AceAdl200a.ProfileCode;
        // ACE ADL-200A: qua gateway (USR-M300 / WECON) hoặc máy thu thập đọc thẳng RS-485 (B1 – chủ dự án duyệt 26/11/2026)
        if (c.Via == Connections.Collector)
        {
            if (d.Transport == Connections.Wecon) { d.Transport = Transports.Rs485; d.ConnectionConfig = null; }
            // Thiết bị tự gửi qua mạng (VW-RTU, DCT20S – B2 26/11/2026): máy thu thập mở cổng nhận TCP theo cấu hình này
            if (d.Transport == Transports.TcpPush) { if (c.ListenPort is not null || c.MachineId is not null || c.ClockTimezone is not null) await ApplyCollectorPushAsync(projectId, d, c, ct); return; }
            if (!string.IsNullOrWhiteSpace(c.Host)) { await ApplyCollectorModbusTcpAsync(projectId, d, c, ct); return; }
            if (c.Port is not null) await ApplyCollectorRs485Async(projectId, d, c, ct);
            return;
        }
        if (c.Via != Connections.Wecon) throw new SetupValidationException(["Phương thức kết nối: COLLECTOR hoặc WECON."]);
        var errors = new List<string>();
        var g = c.GatewayId is { } gid ? await db.Gateways.SingleOrDefaultAsync(x => x.GatewayId == gid && x.ProjectId == projectId, ct) : null;
        if (g is null) errors.Add("Chọn gateway của dự án.");
        // USR-M300 (QĐ 26/11/2026): 2 cổng nối tiếp – ACE ADL-200A và Seneca Z-8AI (Node-RED trên M300 hỏi theo cấu hình này)
        var m300 = g?.Model == Domain.Gateway.UsrM300.Model;
        if (m300 && !ace && d.ProfileCode != "SENECA_Z8AI_R02") errors.Add("USR-M300 đọc ACE ADL-200A và Seneca Z-8AI.");
        // USR-M100 (khôi phục 15/12/2026): 2 cổng nối tiếp, chỉ ACE ADL-200A – máy chủ gửi lệnh MEA qua MQTT truyền trong suốt
        var m100 = g?.Model == Domain.Gateway.UsrM100.Model;
        if (m100 && !ace) errors.Add("USR-M100 chỉ dùng cho ACE ADL-200A.");
        if (m300 || m100 ? c.Port is not ("COM1" or "COM2") : c.Port is not ("COM1" or "COM2" or "COM3"))
            errors.Add(m100 ? "Cổng của USR-M100: COM1 hoặc COM2." : m300 ? "Cổng của USR-M300: COM1 hoặc COM2." : "Cổng RS485 của gateway: COM1, COM2 hoặc COM3.");
        if (ace ? c.SlaveId is not (>= 1 and <= AceAdl200a.MaxLogger) : c.SlaveId is not (>= 1 and <= 247))
            errors.Add(ace ? "ID logger ADL-200A 1–7 (đặt bằng công tắc DIP 3–5)." : "Địa chỉ slave 1–247.");
        if (c.BaudRate is not (1200 or 2400 or 4800 or 9600 or 19200 or 38400 or 57600 or 115200)) errors.Add("Baud rate không hợp lệ.");
        if (c.Parity is not ("NONE" or "EVEN" or "ODD")) errors.Add("Parity: NONE / EVEN / ODD.");
        if (c.StopBits is not (1 or 2)) errors.Add("Stop bits: 1 hoặc 2.");
        if (ace && g is not null && Gateway.GatewayService.Int(g.Config.RootElement, "pollSeconds") is { } gp && gp < AceAdl200a.MinPollSeconds)
            errors.Add($"Chu kỳ đo của gateway {g.Code} đang {gp} giây – ACE ADL-200A cần ít nhất 5 phút: sửa chu kỳ ở mục Gateway trước.");
        if (errors.Count == 0)
        {
            var others = await db.Dataloggers.Where(x => x.Transport == Connections.Wecon && x.DataloggerId != d.DataloggerId && x.ConnectionConfig != null).ToListAsync(ct);
            var bus = others.Where(x => Gateway.GatewayService.Str(x.ConnectionConfig!.RootElement, "gatewayId") == g!.GatewayId.ToString()
                && Gateway.GatewayService.Str(x.ConnectionConfig!.RootElement, "port") == c.Port).ToList();
            if (bus.Any(x => Gateway.GatewayService.Int(x.ConnectionConfig!.RootElement, "slaveId") == c.SlaveId))
                errors.Add($"Gateway {g!.Code} đã có thiết bị slave {c.SlaveId} trên {c.Port}.");
            // một cổng = một đường RS-485: một loại datalogger (ADL-200A ASCII ≠ Z-8AI Modbus), một baud rate
            if (bus.Any(x => x.ProfileCode != d.ProfileCode)) errors.Add($"{c.Port} của gateway {g!.Code} đang dùng cho loại datalogger khác – mỗi cổng một loại.");
            if (bus.Any(x => Gateway.GatewayService.Int(x.ConnectionConfig!.RootElement, "baudRate") != c.BaudRate))
                errors.Add($"{c.Port} của gateway {g!.Code} đang chạy baud rate khác – cùng cổng phải cùng tốc độ.");
        }
        if (errors.Count > 0) throw new SetupValidationException(errors);
        d.Transport = Connections.Wecon;
        // Đại lượng lấy về (chủ dự án 25/11): datalogger dây rung mặc định CHỈ tần số (Hz) + nhiệt độ (°C); thêm điện áp khi khai rõ.
        string[]? dims = null;
        if (ace)
        {
            dims = [.. (c.Dimensions is { Count: > 0 } ds ? ds.ToArray() : AceAdl200a.DefaultDimensions).Distinct()];
            if (dims.Any(x => !AceAdl200a.AllDimensions.Contains(x)))
                throw new SetupValidationException(["Đại lượng lấy về: frequency, temperature, voltage."]);
        }
        d.ConnectionConfig = JsonSerializer.SerializeToDocument(new { via = Connections.Wecon, gatewayId = g!.GatewayId.ToString(), port = c.Port, slaveId = c.SlaveId,
            baudRate = c.BaudRate, parity = c.Parity, stopBits = c.StopBits, dataBits = 8, dimensions = dims },
            new JsonSerializerOptions { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull });
        g.ConfigVersion++; // gateway tải lại danh sách thiết bị
    }

    private static readonly System.Text.RegularExpressions.Regex PortName = new(@"^(COM\d{1,3}|/dev/tty[A-Za-z0-9_]{1,32})$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// Thông số RS485 cho máy thu thập tại trạm (cổng COM, baud, parity, stop bits, slave). Lưu vào connectionConfig theo đúng khóa
    /// adapter Z-8AI đọc (port, baudRate, dataBits, parity, stopBits, unitId, pollSeconds, timeoutMs) + sourceIdentityId của máy thu thập
    /// để cấu hình gửi xuống đúng máy ngay cả khi chưa lắp cảm biến nào.
    /// </summary>
    private async Task ApplyCollectorRs485Async(Guid projectId, Datalogger d, ConnectionInput c, CancellationToken ct)
    {
        var errors = new List<string>();
        var port = c.Port?.Trim() ?? "";
        if (port.StartsWith("com", StringComparison.OrdinalIgnoreCase)) port = port.ToUpperInvariant();
        if (!PortName.IsMatch(port)) errors.Add("Cổng COM dạng COM4 (Windows) hoặc /dev/ttyUSB0 (Linux).");
        var ace = d.ProfileCode == AceAdl200a.ProfileCode;
        if (ace ? c.SlaveId is not (>= 1 and <= AceAdl200a.MaxLogger) : c.SlaveId is not (>= 1 and <= 247))
            errors.Add(ace ? "ID logger ADL-200A 1–7 (công tắc DIP 3–5)." : "Địa chỉ slave 1–247.");
        if (ace && c.Dimensions is { Count: > 0 } dd && dd.Any(x => !AceAdl200a.AllDimensions.Contains(x))) errors.Add("Đại lượng lấy về: frequency, temperature, voltage.");
        if (c.BaudRate is not (1200 or 2400 or 4800 or 9600 or 14400 or 19200 or 38400 or 57600 or 115200)) errors.Add("Baud rate không hợp lệ.");
        var parity = c.Parity?.Trim().ToUpperInvariant() switch { "NONE" or "N" => "None", "EVEN" or "E" => "Even", "ODD" or "O" => "Odd", _ => null };
        if (parity is null) errors.Add("Parity: NONE / EVEN / ODD.");
        if (c.StopBits is not (1 or 2)) errors.Add("Stop bits: 1 hoặc 2.");
        if (c.PollSeconds is < 1 or > 86400) errors.Add("Chu kỳ đọc 1–86400 giây.");
        Guid? identity = c.SourceIdentityId;
        if (identity is { } sid && !await db.SourceIdentities.AnyAsync(x => x.SourceIdentityId == sid && x.ProjectId == projectId && x.Status == "active", ct))
            errors.Add("Máy thu thập không thuộc dự án hoặc đã thu hồi.");
        EdgeMachine? machine = null;
        if (c.MachineId is { } mid && (machine = await db.EdgeMachines.SingleOrDefaultAsync(x => x.MachineId == mid, ct)) is null)
            errors.Add("Máy thu thập không còn – bấm lại trong khung Phát hiện thiết bị.");
        if (errors.Count > 0) throw new SetupValidationException(errors);

        // Cùng máy thu thập + cùng cổng + cùng slave = trùng thiết bị.
        var old = d.ConnectionConfig?.RootElement;
        if (machine is not null) identity = await BindMachineAsync(projectId, d, machine, ct);
        identity ??= old is { } o0 && Guid.TryParse(Gateway.GatewayService.Str(o0, "sourceIdentityId"), out var g0) ? g0 : null;
        var others = await db.Dataloggers.AsNoTracking().Where(x => x.Transport == Transports.Rs485 && x.DataloggerId != d.DataloggerId && x.ConnectionConfig != null).ToListAsync(ct);
        var clash = others.FirstOrDefault(x => string.Equals(Gateway.GatewayService.Str(x.ConnectionConfig!.RootElement, "port"), port, StringComparison.OrdinalIgnoreCase)
            && Gateway.GatewayService.Int(x.ConnectionConfig!.RootElement, "unitId") == c.SlaveId
            && Gateway.GatewayService.Str(x.ConnectionConfig!.RootElement, "sourceIdentityId") == identity?.ToString());
        if (clash is not null && await LoggerInProjectAsync(projectId, clash.DataloggerId, clock.GetUtcNow(), ct))
            throw new SetupValidationException([$"Datalogger {clash.ModelCode} serial {clash.SerialNumber} đã dùng {port} slave {c.SlaveId}."]);
        // Cùng máy + cùng cổng COM = cùng một đường RS-485: phải cùng baud/parity/stop bits (máy thu thập mở cổng MỘT lần – COMM-RS485-R01).
        // Một máy – nhiều dự án (28/11/2026): xét mọi dự án máy đang phục vụ (danh tính khác nhau nhưng cùng một PC, cùng một cổng).
        var sameMachine = new HashSet<string>();
        if (identity is { } me)
        {
            sameMachine.Add(me.ToString());
            var mid2 = await db.EdgeMachineIdentities.Where(l => l.SourceIdentityId == me).Select(l => (Guid?)l.MachineId).FirstOrDefaultAsync(ct);
            if (mid2 is { } mm)
                foreach (var x in await db.EdgeMachineIdentities.Where(l => l.MachineId == mm).Select(l => l.SourceIdentityId).ToListAsync(ct)) sameMachine.Add(x.ToString());
        }
        var now2 = clock.GetUtcNow();
        foreach (var bus in others.Where(x => string.Equals(Gateway.GatewayService.Str(x.ConnectionConfig!.RootElement, "port"), port, StringComparison.OrdinalIgnoreCase)
            && Gateway.GatewayService.Str(x.ConnectionConfig!.RootElement, "sourceIdentityId") is { } ow && sameMachine.Contains(ow)
            && (Gateway.GatewayService.Int(x.ConnectionConfig!.RootElement, "baudRate") != c.BaudRate
                || !string.Equals(Gateway.GatewayService.Str(x.ConnectionConfig!.RootElement, "parity"), parity, StringComparison.OrdinalIgnoreCase)
                || Gateway.GatewayService.Int(x.ConnectionConfig!.RootElement, "stopBits") != c.StopBits)))
        {
            var where = await (from a in db.StationDeviceAssignments
                               join st in db.Stations on a.StationId equals st.StationId
                               join pr in db.Projects on st.ProjectId equals pr.ProjectId
                               where a.DeviceKind == "DATALOGGER" && a.DeviceId == bus.DataloggerId && a.SupersededAt == null && a.EffectiveFrom <= now2
                                     && (a.EffectiveTo == null || a.EffectiveTo > now2)
                               select new { pr.ProjectId, pr.Code }).FirstOrDefaultAsync(ct);
            if (where is null) continue;
            throw new SetupValidationException([where.ProjectId == projectId
                ? $"{port} đang dùng cho {bus.ModelCode} {bus.SerialNumber} với tốc độ/parity khác – cùng một cổng RS-485 phải cùng baud, parity, stop bits."
                : $"{port} của máy thu thập này đang dùng cho {bus.ModelCode} {bus.SerialNumber} (dự án {where.Code}) với tốc độ/parity khác – cùng một cổng RS-485 phải cùng baud, parity, stop bits."]);
        }

        var poll = c.PollSeconds ?? (old is { } o1 ? Gateway.GatewayService.Int(o1, "pollSeconds") : null) ?? 60;
        var timeout = (old is { } o2 ? Gateway.GatewayService.Int(o2, "timeoutMs") : null) ?? 500;
        d.Transport = Transports.Rs485;
        // ADL-200A: thêm đại lượng lấy về (mặc định tần số + nhiệt độ; có cảm biến analog C/D thì thêm điện áp) – bộ đọc ACE của máy thu thập dùng
        string[]? dims = ace ? [.. (c.Dimensions is { Count: > 0 } ds ? ds.ToArray() : AceAdl200a.DefaultDimensions).Distinct()] : null;
        d.ConnectionConfig = JsonSerializer.SerializeToDocument(new
        {
            via = Connections.Collector, port, baudRate = c.BaudRate, dataBits = 8, parity, stopBits = c.StopBits, unitId = c.SlaveId,
            pollSeconds = poll, timeoutMs = timeout, sourceIdentityId = identity?.ToString(), dimensions = dims,
        }, new JsonSerializerOptions { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull });
    }

    private static readonly System.Text.RegularExpressions.Regex HostName = new(@"^(?=.{1,253}$)[A-Za-z0-9]([A-Za-z0-9\-\.]{0,251}[A-Za-z0-9])?$");

    /// <summary>
    /// Seneca Z-8AI qua Ethernet – bộ chuyển Z-KEY (hoặc bộ chuyển RS-485↔Modbus TCP tương đương) – chủ dự án duyệt 26/11/2026 (cách A, giả lập Phase 1).
    /// Lưu đúng khóa adapter Z-8AI đọc: host, tcpPort, unitId, pollSeconds, timeoutMs + sourceIdentityId của máy thu thập. Chỉ đọc (FC03).
    /// </summary>
    private async Task ApplyCollectorModbusTcpAsync(Guid projectId, Datalogger d, ConnectionInput c, CancellationToken ct)
    {
        var errors = new List<string>();
        if (d.ProfileCode != "SENECA_Z8AI_R02") errors.Add("Nối qua Ethernet (Modbus TCP) hiện chỉ cho Seneca Z-8AI.");
        var host = c.Host!.Trim();
        if (!HostName.IsMatch(host)) errors.Add("Địa chỉ IP hoặc tên máy của bộ chuyển Ethernet không hợp lệ (vd. 192.168.1.50).");
        if (c.TcpPort is not (>= 1 and <= 65535)) errors.Add("Cổng TCP 1–65535 (Modbus TCP thường là 502).");
        if (c.SlaveId is not (>= 1 and <= 247)) errors.Add("Địa chỉ slave 1–247.");
        if (c.PollSeconds is < 1 or > 86400) errors.Add("Chu kỳ đọc 1–86400 giây.");
        EdgeMachine? machine = null;
        if (c.MachineId is { } mid && (machine = await db.EdgeMachines.SingleOrDefaultAsync(x => x.MachineId == mid, ct)) is null)
            errors.Add("Máy thu thập không còn – chọn lại.");
        if (errors.Count > 0) throw new SetupValidationException(errors);

        var old = d.ConnectionConfig?.RootElement;
        Guid? identity = machine is not null ? await BindMachineAsync(projectId, d, machine, ct) : null;
        identity ??= old is { } o0 && Guid.TryParse(Gateway.GatewayService.Str(o0, "sourceIdentityId"), out var g0) ? g0 : null;
        // Cùng máy thu thập + cùng địa chỉ:cổng + cùng slave = trùng thiết bị
        var others = await db.Dataloggers.AsNoTracking().Where(x => x.Transport == Transports.ModbusTcp && x.DataloggerId != d.DataloggerId && x.ConnectionConfig != null).ToListAsync(ct);
        var clash = others.FirstOrDefault(x => string.Equals(Gateway.GatewayService.Str(x.ConnectionConfig!.RootElement, "host"), host, StringComparison.OrdinalIgnoreCase)
            && Gateway.GatewayService.Int(x.ConnectionConfig!.RootElement, "tcpPort") == c.TcpPort
            && Gateway.GatewayService.Int(x.ConnectionConfig!.RootElement, "unitId") == c.SlaveId
            && Gateway.GatewayService.Str(x.ConnectionConfig!.RootElement, "sourceIdentityId") == identity?.ToString());
        if (clash is not null && await LoggerInProjectAsync(projectId, clash.DataloggerId, clock.GetUtcNow(), ct))
            throw new SetupValidationException([$"Datalogger {clash.ModelCode} serial {clash.SerialNumber} đã dùng {host}:{c.TcpPort} slave {c.SlaveId}."]);
        var poll = c.PollSeconds ?? (old is { } o1 ? Gateway.GatewayService.Int(o1, "pollSeconds") : null) ?? 60;
        var timeout = (old is { } o2 && Gateway.GatewayService.Str(o2, "host") is not null ? Gateway.GatewayService.Int(o2, "timeoutMs") : null) ?? 1000;
        d.Transport = Transports.ModbusTcp;
        d.ConnectionConfig = JsonSerializer.SerializeToDocument(new
        {
            via = Connections.Collector, host, tcpPort = c.TcpPort, unitId = c.SlaveId, pollSeconds = poll, timeoutMs = timeout, sourceIdentityId = identity?.ToString(),
        }, new JsonSerializerOptions { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull });
    }

    /// <summary>
    /// Thiết bị tự gửi qua mạng TCP (Geositer VW-RTU, Huasi DCT20S) tới máy thu thập (B2 – duyệt 26/11/2026): cổng nhận (listenPort), máy thu thập nhận,
    /// múi giờ đồng hồ thiết bị (để trống = số liệu chờ, không đoán giờ). Cùng một cổng nhận được nhiều thiết bị CÙNG loại; khác loại phải khác cổng.
    /// Giữ nguyên các khóa khác của cấu hình (pollSeconds, clockSync…).
    /// </summary>
    private async Task ApplyCollectorPushAsync(Guid projectId, Datalogger d, ConnectionInput c, CancellationToken ct)
    {
        var errors = new List<string>();
        if (c.ListenPort is { } lp && lp is < 1024 or > 65535) errors.Add("Cổng nhận TCP 1024–65535.");
        if (c.ClockTimezone is { Length: > 0 } tz && (!tz.Contains('/') || !TimeZoneInfo.TryFindSystemTimeZoneById(tz, out _))) errors.Add("Múi giờ đồng hồ thiết bị phải là mã IANA, vd. Asia/Shanghai.");
        EdgeMachine? machine = null;
        if (c.MachineId is { } mid && (machine = await db.EdgeMachines.SingleOrDefaultAsync(x => x.MachineId == mid, ct)) is null) errors.Add("Máy thu thập không còn – chọn lại.");
        if (errors.Count > 0) throw new SetupValidationException(errors);
        var o = d.ConnectionConfig is { } cc && System.Text.Json.Nodes.JsonNode.Parse(cc.RootElement.GetRawText()) is System.Text.Json.Nodes.JsonObject x0 ? x0 : new System.Text.Json.Nodes.JsonObject();
        o["via"] = Connections.Collector;
        if (c.ListenPort is { } port) o["listenPort"] = port;
        if (c.PollSeconds is { } poll) o["pollSeconds"] = poll;
        if (machine is not null) o["sourceIdentityId"] = (await BindMachineAsync(projectId, d, machine, ct)).ToString();
        var identity = o["sourceIdentityId"]?.GetValue<string>();
        var listen = o["listenPort"]?.GetValue<int>();
        if (listen is not null && identity is not null)
        {
            var others = await db.Dataloggers.AsNoTracking().Where(x => x.Transport == Transports.TcpPush && x.DataloggerId != d.DataloggerId && x.ProfileCode != d.ProfileCode
                && x.ConnectionConfig != null).ToListAsync(ct);
            var clash = others.FirstOrDefault(x => Gateway.GatewayService.Int(x.ConnectionConfig!.RootElement, "listenPort") == listen
                && Gateway.GatewayService.Str(x.ConnectionConfig!.RootElement, "sourceIdentityId") == identity);
            if (clash is not null) throw new SetupValidationException([$"Cổng nhận {listen} của máy thu thập đang dùng cho {clash.ModelCode} {clash.SerialNumber} – loại khác phải dùng cổng khác."]);
        }
        if (c.ClockTimezone is not null) d.ClockTimezone = c.ClockTimezone.Length == 0 ? null : c.ClockTimezone;
        d.ConnectionConfig = JsonSerializer.SerializeToDocument(o);
    }

    /// <summary>Một thiết bị RS-485 máy thu thập đang thấy: cổng, địa chỉ, loại (hồ sơ) và thông số đường truyền thực tế.</summary>
    private sealed record SeenDevice(string Port, int Unit, string Profile, int Baud, string Parity, int StopBits, string Source);

    /// <summary>Máy thu thập im lặng lâu hơn mốc này = không tính là "đang thấy" thiết bị (chống gán theo kết quả dò cũ).</summary>
    public static readonly TimeSpan AutoBindMaxAge = TimeSpan.FromMinutes(30);

    /// <summary>
    /// TỰ GÁN theo thiết bị dò thấy (chủ dự án 28/11/2026: "sao lại phức tạp vậy?" → chọn "tự gán theo cổng dò thấy"):
    /// datalogger RS-485 qua máy thu thập mà CHƯA gán máy, khai cổng + địa chỉ + loại trùng với thiết bị một máy đang thấy → gán ngay cho máy đó
    /// (một máy – nhiều dự án), không cần chọn ở bước 3. Bằng chứng "đang thấy": (1) kết quả tự dò trên cổng trống (discovery.found);
    /// (2) thiết bị cùng cổng + địa chỉ + loại mà máy đang đọc được cho dự án khác (cùng một thiết bị vật lý trên cùng đường RS-485).
    /// Hai máy cùng thấy một cổng + địa chỉ → không đoán, để người dùng chọn. Thông số baud/parity/stop lấy theo thiết bị thật.
    /// Trả số datalogger đã gán.
    /// </summary>
    public async Task<int> AutoBindDiscoveredAsync(Guid machineId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var m = await db.EdgeMachines.SingleOrDefaultAsync(x => x.MachineId == machineId, ct);
        if (m?.Snapshot is null || now - m.LastSeenAt > AutoBindMaxAge) return 0;
        var snap = m.Snapshot.RootElement;
        var seen = new List<SeenDevice>();
        if (snap.TryGetProperty("discovery.found", out var found) && found.ValueKind == JsonValueKind.Array)
            foreach (var f in found.EnumerateArray())
                if (f.ValueKind == JsonValueKind.Object && Gateway.GatewayService.Str(f, "port") is { } fp && Gateway.GatewayService.Int(f, "unitId") is { } fu
                    && Gateway.GatewayService.Str(f, "profileCode") is { } fpc && Gateway.GatewayService.Int(f, "baudRate") is { } fb
                    && Gateway.GatewayService.Str(f, "parity") is { } fpar && Gateway.GatewayService.Int(f, "stopBits") is { } fs)
                    seen.Add(new(fp, fu, fpc, fb, fpar, fs, "DISCOVERY"));

        var rs485 = await (from d in db.Dataloggers
                           join a in db.StationDeviceAssignments on d.DataloggerId equals a.DeviceId
                           join st in db.Stations on a.StationId equals st.StationId
                           join pr in db.Projects on st.ProjectId equals pr.ProjectId
                           where d.Transport == Transports.Rs485 && d.ConnectionConfig != null && a.DeviceKind == "DATALOGGER" && a.SupersededAt == null
                                 && a.EffectiveFrom <= now && (a.EffectiveTo == null || a.EffectiveTo > now)
                           select new { Logger = d, st.ProjectId, pr.Code }).ToListAsync(ct);
        static string? Owner(Datalogger d) => Gateway.GatewayService.Str(d.ConnectionConfig!.RootElement, "sourceIdentityId");
        var linked = (await db.EdgeMachineIdentities.Select(l => new { l.MachineId, l.SourceIdentityId }).ToListAsync(ct))
            .ToDictionary(l => l.SourceIdentityId.ToString(), l => l.MachineId);
        // (2) thiết bị máy này đang đọc ĐƯỢC cho dự án khác (trạng thái đọc gần nhất không lỗi)
        foreach (var x in rs485.Where(x => Owner(x.Logger) is { } o && linked.TryGetValue(o, out var mm) && mm == machineId))
        {
            var c = x.Logger.ConnectionConfig!.RootElement;
            if (Gateway.GatewayService.Str(c, "port") is not { } port || Gateway.GatewayService.Int(c, "unitId") is not { } unit || x.Logger.ProfileCode is not { } prof) continue;
            if (!ReadOk(snap, x.Logger.SerialNumber)) continue;
            seen.Add(new(port, unit, prof, Gateway.GatewayService.Int(c, "baudRate") ?? 38400, Gateway.GatewayService.Str(c, "parity") ?? "None",
                Gateway.GatewayService.Int(c, "stopBits") ?? 1, "READING"));
        }
        if (seen.Count == 0) return 0;

        // máy khác cũng đang thấy cùng cổng + địa chỉ + loại → mơ hồ, không tự gán
        var others = await db.EdgeMachines.AsNoTracking().Where(x => x.MachineId != machineId && x.LastSeenAt >= now - AutoBindMaxAge && x.Snapshot != null)
            .Select(x => x.Snapshot).ToListAsync(ct);
        bool SeenElsewhere(SeenDevice v) => others.Any(o => o!.RootElement.TryGetProperty("discovery.found", out var ff) && ff.ValueKind == JsonValueKind.Array
            && ff.EnumerateArray().Any(f => f.ValueKind == JsonValueKind.Object && string.Equals(Gateway.GatewayService.Str(f, "port"), v.Port, StringComparison.OrdinalIgnoreCase)
                && Gateway.GatewayService.Int(f, "unitId") == v.Unit && Gateway.GatewayService.Str(f, "profileCode") == v.Profile));

        var bound = 0;
        foreach (var x in rs485)
        {
            var d = x.Logger; var c = d.ConnectionConfig!.RootElement;
            if (Gateway.GatewayService.Str(c, "via") is { } via && via != Connections.Collector) continue;
            if (Owner(d) is { } o && linked.ContainsKey(o)) continue;                 // đã gán máy (máy này hoặc máy khác)
            var port = Gateway.GatewayService.Str(c, "port"); var unit = Gateway.GatewayService.Int(c, "unitId");
            if (string.IsNullOrWhiteSpace(port) || unit is null || d.ProfileCode is null) continue;
            var v = seen.FirstOrDefault(s => string.Equals(s.Port, port.Trim(), StringComparison.OrdinalIgnoreCase) && s.Unit == unit && s.Profile == d.ProfileCode);
            if (v is null || SeenElsewhere(v)) continue;
            var identity = await BindMachineAsync(x.ProjectId, d, m, ct);
            var node = System.Text.Json.Nodes.JsonNode.Parse(c.GetRawText())!.AsObject();
            node["via"] = Connections.Collector; node["port"] = v.Port; node["baudRate"] = v.Baud; node["parity"] = v.Parity; node["stopBits"] = v.StopBits;
            node["sourceIdentityId"] = identity.ToString();
            d.ConnectionConfig = JsonDocument.Parse(node.ToJsonString());
            Audit("he-thong", "collector.autobind", "datalogger", d.DataloggerId, x.ProjectId,
                new { machine = m.MachineId, m.Hostname, v.Port, unit = v.Unit, v.Profile, evidence = v.Source, project = x.Code });
            await db.SaveChangesAsync(ct);
            bound++;
        }
        return bound;
    }

    /// <summary>Lần đọc gần nhất của datalogger trên máy này không lỗi (khóa "&lt;bộ đọc&gt;.&lt;serial&gt;.comm" trong nhịp tim, code rỗng = đọc được).</summary>
    private static bool ReadOk(JsonElement snap, string serial)
    {
        foreach (var p in snap.EnumerateObject())
            if (p.Name.EndsWith($".{serial}.comm", StringComparison.Ordinal) && p.Value.ValueKind == JsonValueKind.Object)
                return !p.Value.TryGetProperty("code", out var c) || c.ValueKind == JsonValueKind.Null || (c.ValueKind == JsonValueKind.String && c.GetString() is null or "" or "OK");
        return false;
    }

    /// <summary>
    /// Gán máy thu thập (tự đăng ký, không mã) vào dự án cho datalogger này. MỘT MÁY – NHIỀU DỰ ÁN (chủ dự án 28/11/2026): máy đang phục vụ
    /// dự án khác vẫn giữ dự án đó, chỉ THÊM dự án này. Danh tính của máy cho dự án này chọn theo thứ tự:
    /// (1) máy đã phục vụ dự án này → giữ; (2) danh tính mà cảm biến của datalogger đang nối (giữ nguyên chuỗi số liệu);
    /// (3) danh tính máy thu thập của dự án chưa thuộc máy nào; (4) tạo mới mang tên máy. Khóa máy chỉ lưu bản băm (trên máy, không trên danh tính).
    /// </summary>
    private async Task<Guid> BindMachineAsync(Guid projectId, Datalogger d, EdgeMachine m, CancellationToken ct)
    {
        var current = await (from l in db.EdgeMachineIdentities
                             join s in db.SourceIdentities on l.SourceIdentityId equals s.SourceIdentityId
                             where l.MachineId == m.MachineId && s.ProjectId == projectId && s.Status == "active"
                             select s).FirstOrDefaultAsync(ct);
        if (current is not null)
        {
            // Máy đã phục vụ dự án (vd. đang đọc Z-8AI, nay thêm ADL-200A cùng PC): kênh của datalogger này chuyển về đúng danh tính máy
            await RepointSignalsAsync(projectId, d, current.SourceIdentityId, ct);
            return current.SourceIdentityId;
        }

        var gatewayIds = await db.Gateways.IgnoreQueryFilters().Select(g => g.SourceIdentityId).ToListAsync(ct);
        var chIds = await db.PhysicalChannels.Where(x => x.DataloggerId == d.DataloggerId).Select(x => (Guid?)x.ChannelId).ToListAsync(ct);
        var fromSignals = await (from mv in db.SourceMappingVersions
                                 join ss in db.SignalSources on mv.SignalSourceId equals ss.SignalSourceId
                                 where chIds.Contains(mv.ChannelId) && mv.SupersededAt == null && ss.ProjectId == projectId
                                 orderby mv.EffectiveFrom descending
                                 select (Guid?)ss.SourceIdentityId).ToListAsync(ct);
        var bound = await db.EdgeMachineIdentities.Where(x => x.MachineId != m.MachineId).Select(x => x.SourceIdentityId).ToListAsync(ct);
        SourceIdentity? target = null;
        // không lấy danh tính đang thuộc MÁY KHÁC (máy kia sẽ mất quyền gửi) – kênh được chuyển sang danh tính của máy này ở dưới
        foreach (var id in fromSignals.Where(x => x is not null && !bound.Contains(x.Value)).Distinct())
            if ((target = await db.SourceIdentities.SingleOrDefaultAsync(s => s.SourceIdentityId == id && s.ProjectId == projectId, ct)) is not null && !gatewayIds.Contains(id!.Value)) break;
            else target = null;
        target ??= await db.SourceIdentities.Where(s => s.ProjectId == projectId && s.Status == "active" && !gatewayIds.Contains(s.SourceIdentityId) && !bound.Contains(s.SourceIdentityId))
            .OrderByDescending(s => s.SourceIdentityId).FirstOrDefaultAsync(ct);
        if (target is null)
        {
            target = new SourceIdentity { SourceIdentityId = Guid.CreateVersion7(), ProjectId = projectId, DisplayName = m.Hostname, SecretHash = Unusable() };
            db.SourceIdentities.Add(target);
        }
        // danh tính của dự án khác/của máy cũ không bị thu hồi; danh tính này chỉ dùng được qua khóa máy (không mang bản băm khóa)
        target.Status = "active"; target.RevokedAt = null;
        if (!await db.EdgeMachineIdentities.AnyAsync(x => x.SourceIdentityId == target.SourceIdentityId, ct))
            db.EdgeMachineIdentities.Add(new EdgeMachineIdentity { MachineId = m.MachineId, SourceIdentityId = target.SourceIdentityId, LinkedAt = clock.GetUtcNow() });
        m.SourceIdentityId ??= target.SourceIdentityId; // dự án chính = dự án gán đầu tiên
        await db.SaveChangesAsync(ct);
        await RepointSignalsAsync(projectId, d, target.SourceIdentityId, ct);
        Audit("he-thong", "collector.bind", "source_identity", target.SourceIdentityId, projectId,
            new { machine = m.MachineId, m.Hostname, datalogger = d.DataloggerId, projects = await db.EdgeMachineIdentities.CountAsync(x => x.MachineId == m.MachineId, ct) });
        return target.SourceIdentityId;
    }

    /// <summary>
    /// Chuyển nguồn tín hiệu đang hiệu lực trên các kênh của datalogger sang danh tính máy thu thập đọc nó (mỗi nguồn tín hiệu chỉ thuộc một kênh –
    /// không ảnh hưởng datalogger khác). Cảm biến lắp trước khi gán máy, hoặc datalogger chuyển sang PC khác → máy mới nhận đúng kênh, số liệu không bị
    /// "kênh chưa nối". Số liệu cũ giữ nguyên.
    /// </summary>
    private async Task RepointSignalsAsync(Guid projectId, Datalogger d, Guid identity, CancellationToken ct)
    {
        var chIds = await db.PhysicalChannels.Where(x => x.DataloggerId == d.DataloggerId).Select(x => (Guid?)x.ChannelId).ToListAsync(ct);
        var srcIds = await db.SourceMappingVersions.Where(mv => chIds.Contains(mv.ChannelId) && mv.SupersededAt == null && mv.EffectiveTo == null)
            .Select(mv => mv.SignalSourceId).Distinct().ToListAsync(ct);
        var moved = 0;
        foreach (var src in await db.SignalSources.Where(x => srcIds.Contains(x.SignalSourceId) && x.ProjectId == projectId && x.SourceIdentityId != identity).ToListAsync(ct))
        { src.SourceIdentityId = identity; moved++; }
        if (moved == 0) return;
        await db.SaveChangesAsync(ct);
        Audit("he-thong", "collector.repoint_signals", "datalogger", d.DataloggerId, projectId, new { identity, signals = moved });
    }

    /// <summary>Bản băm không thể khớp khóa nào (khóa thật băm ra 64 ký tự hex).</summary>
    public static string Unusable() => "khong-dung:" + Guid.NewGuid().ToString("N");

    // ======================================================================= Thêm / xóa từng kênh
    /// <summary>Xóa hẳn một kênh của datalogger (kênh khai thừa/nhầm). Chỉ khi kênh CHƯA TỪNG nối số liệu – có lịch sử thì xóa số liệu trên kênh trước.</summary>
    public async Task<(string Code, string? Kind)> DeleteChannelAsync(Guid projectId, Guid channelId, string actor, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var ch = await db.PhysicalChannels.SingleOrDefaultAsync(x => x.ChannelId == channelId, ct) ?? throw new SetupValidationException(["Không tìm thấy kênh."]);
        if (!await LoggerInProjectAsync(projectId, ch.DataloggerId, now, ct)) throw new SetupValidationException(["Kênh không thuộc datalogger của dự án."]);
        if (await db.SourceMappingVersions.AnyAsync(m => m.ChannelId == channelId, ct))
            throw new SetupValidationException([$"Kênh {ch.ChannelCode} còn lịch sử số liệu – chọn \"Xóa số liệu trên kênh\", rồi Xóa vĩnh viễn trong Thùng rác, sau đó mới xóa được kênh."]);
        db.PhysicalChannels.Remove(ch);
        Audit(actor, "setup.channel.delete", "physical_channel", channelId, projectId, new { ch.ChannelCode, ch.DataloggerId, ch.SignalKind });
        await db.SaveChangesAsync(ct);
        return (ch.ChannelCode, ch.SignalKind);
    }

    public async Task<Guid> AddChannelAsync(Guid projectId, Guid dataloggerId, string code, string actor, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        code = code?.Trim() ?? "";
        if (code.Length is 0 or > 16) throw new SetupValidationException(["Mã kênh 1–16 ký tự (vd. 4)."]);
        if (!await LoggerInProjectAsync(projectId, dataloggerId, now, ct)) throw new SetupValidationException(["Datalogger không thuộc dự án."]);
        if (await db.PhysicalChannels.AnyAsync(x => x.DataloggerId == dataloggerId && x.ChannelCode == code, ct)) throw new SetupValidationException([$"Đã có kênh {code}."]);
        var d = await db.Dataloggers.SingleAsync(x => x.DataloggerId == dataloggerId, ct);
        var kind = SetupLibrary.Datalogger(d.ProfileCode)?.ChannelKind ?? await db.PhysicalChannels.Where(x => x.DataloggerId == dataloggerId).Select(x => x.SignalKind).FirstOrDefaultAsync(ct);
        var ch = new PhysicalChannel { ChannelId = Guid.CreateVersion7(), DataloggerId = dataloggerId, ChannelCode = code, SignalKind = kind };
        db.PhysicalChannels.Add(ch);
        Audit(actor, "setup.channel.add", "physical_channel", ch.ChannelId, projectId, new { code, dataloggerId, kind });
        await db.SaveChangesAsync(ct);
        return ch.ChannelId;
    }

    /// <summary>Lịch sử thay đổi của một cảm biến (từ nhật ký kiểm toán) – để xem và "Quay về bản này".</summary>
    public async Task<IReadOnlyList<(DateTimeOffset At, string Actor, string Action, JsonElement? Detail)>> HistoryAsync(Guid projectId, Guid pointId, CancellationToken ct) =>
        (await db.AuditEvents.AsNoTracking().Where(a => a.ProjectId == projectId && a.TargetId == pointId && (a.Action.StartsWith("setup.sensor.") || a.Action.StartsWith("trash.")))
            .OrderByDescending(a => a.At).Take(100).ToListAsync(ct))
        .Select(a => (a.At, a.Actor, a.Action, a.Detail is null ? (JsonElement?)null : a.Detail.RootElement.Clone())).ToList();

    // ======================================================================= Thay cảm biến (giữ vị trí đo, ngưỡng, chuỗi số liệu – QĐ 1a)
    public async Task ReplaceAsync(Guid projectId, Guid pointId, ReplaceSensorRequest r, string actor, CancellationToken ct)
    {
        var c = new Ctx(projectId, actor, clock.GetUtcNow());
        var cur = await CurrentAsync(projectId, pointId, c.Now, ct);
        var errors = new List<string>();
        var serial = r.Serial?.Trim() ?? "";
        if (serial.Length is 0 or > 64) errors.Add("Nhập serial cảm biến mới.");
        else if (await SerialTakenAsync(serial, ct)) errors.Add($"Serial {serial} đã thuộc một cảm biến khác.");
        CheckSignals(cur.Type, cur.Method, cur.Unit, r.Signals, errors, needChannel: false, needThreshold: false);
        if (errors.Count > 0) throw new SetupValidationException(errors);
        await using var tx = await TxAsync(ct);

        var old = cur.Sensor;
        var neu = new PhysicalSensor
        {
            SensorId = Guid.CreateVersion7(), Manufacturer = LibManufacturer, ModelCode = old.ModelCode, SerialNumber = serial, Status = "installed",
            SensorTypeCode = old.SensorTypeCode, RangeMin = old.RangeMin, RangeMax = old.RangeMax, RangeUnit = old.RangeUnit,
        };
        db.PhysicalSensors.Add(neu);
        old.Status = "replaced";
        cur.Installation.EffectiveTo = c.Now;
        db.InstallationVersions.Add(new InstallationVersion
        {
            InstallationVersionId = Guid.CreateVersion7(), PointId = pointId, SensorId = neu.SensorId, EffectiveFrom = c.Now, RecordedAt = c.Now,
            Revision = cur.Installation.Revision + 1, ChangeReason = "Thay cảm biến", ChangedBy = actor,
        });
        await db.SaveChangesAsync(ct);
        var built = new Dictionary<string, Built>();
        foreach (var s in cur.Signals) built[s.Code] = new(await ElementAsync(neu.SensorId, cur.Type.Signals.Single(x => x.Code == s.Code), ct), s.Primary, s.Temperature);
        foreach (var s in cur.Signals)
        {
            var input = r.Signals.Single(x => (x.Code ?? "") == s.Code);
            var sig = cur.Type.Signals.Single(x => x.Code == s.Code);
            if (s.Aux) AddAux(c, neu.SensorId, built[s.Code].Element, sig, cur.Unit, input, c.Now);
            else
            {
                s.Formula.EffectiveTo = c.Now;
                AddEngineering(c, neu.SensorId, built[s.Code].Element, cur.Method, cur.Quantity, cur.Unit, input, neu.RangeMin!.Value, neu.RangeMax!.Value,
                    s.Formula.OutputMeasurementId, s.Primary, s.Temperature, c.Now, s.Formula.Revision + 1, ExtrasFor(cur.Type, s.Code, built));
            }
            foreach (var m in s.Maps) await RemapAsync(c, m, m.ChannelId!.Value, neu.SensorId, ct);
        }
        Audit(actor, "setup.sensor.replace", "monitoring_point", pointId, projectId, new { oldSerial = old.SerialNumber, newSerial = serial,
            signals = r.Signals.Select(s => new { s.Code, s.Coefficients, s.ZeroR0, s.ZeroT0 }) });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    // ======================================================================= Chuyển kênh (cảm biến đi theo, số liệu liên tục – QĐ 2)
    public async Task MoveAsync(Guid projectId, Guid pointId, MoveSensorRequest r, string actor, CancellationToken ct)
    {
        var c = new Ctx(projectId, actor, clock.GetUtcNow());
        var cur = await CurrentAsync(projectId, pointId, c.Now, ct);
        var errors = new List<string>();
        var targets = new Dictionary<string, PhysicalChannel>();
        foreach (var s in cur.Signals)
        {
            var input = r.Signals?.FirstOrDefault(x => (x.Code ?? "") == s.Code);
            if (input?.ChannelId is not { } chId) { errors.Add($"Chọn kênh mới cho {Label(cur.Type, s.Code)}."); continue; }
            var ch = await ProjectChannelAsync(projectId, chId, c.Now, ct);
            if (ch is null) { errors.Add("Kênh không thuộc datalogger của dự án."); continue; }
            var sig = cur.Type.Signals.Single(x => x.Code == s.Code);
            var chProfile = await db.Dataloggers.AsNoTracking().Where(x => x.DataloggerId == ch.DataloggerId).Select(x => x.ProfileCode).SingleOrDefaultAsync(ct);
            if (!SignalKinds.Fits(sig.Kind, ch.SignalKind ?? "", chProfile)) errors.Add($"Kênh {ch.ChannelCode} không nhận tín hiệu {sig.LabelVi}.");
            var busy = (await ActiveMapsAsync(chId, c.Now, ct)).FirstOrDefault(m => m.Map.SensorId is not null && m.Map.SensorId != cur.Sensor.SensorId);
            if (busy is not null) errors.Add($"Kênh {ch.ChannelCode} đang có cảm biến khác.");
            targets[s.Code] = ch;
        }
        if (targets.Values.Select(t => t.ChannelId).Distinct().Count() != targets.Count) errors.Add("Mỗi tín hiệu một kênh khác nhau.");
        if (errors.Count > 0) throw new SetupValidationException(errors);
        await using var tx = await TxAsync(ct);
        foreach (var s in cur.Signals)
            foreach (var m in s.Maps.Where(m => m.ChannelId != targets[s.Code].ChannelId))
                await RemapAsync(c, m, targets[s.Code].ChannelId, cur.Sensor.SensorId, ct);
        Audit(actor, "setup.sensor.move", "monitoring_point", pointId, projectId, new { channels = targets.ToDictionary(t => t.Key, t => t.Value.ChannelId) });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    // ======================================================================= Gỡ cảm biến (kênh thành Trống, số liệu cũ giữ nguyên)
    public async Task RemoveAsync(Guid projectId, Guid pointId, string actor, CancellationToken ct)
    {
        var c = new Ctx(projectId, actor, clock.GetUtcNow());
        var cur = await CurrentAsync(projectId, pointId, c.Now, ct);
        await using var tx = await TxAsync(ct);
        foreach (var s in cur.Signals)
        {
            foreach (var m in s.Maps) m.EffectiveTo = c.Now;
            s.Formula.EffectiveTo = c.Now;
            if (!s.Aux && await ActiveRuleAsync(s.Output.MeasurementId, ct) is { } rule) { rule.EffectiveTo = c.Now; rule.Status = AlarmRuleStatuses.Revoked; rule.RevokedReason = "Gỡ cảm biến"; }
        }
        cur.Installation.EffectiveTo = c.Now;
        cur.Sensor.Status = "removed";
        Audit(actor, "setup.sensor.remove", "monitoring_point", pointId, projectId, new { serial = cur.Sensor.SerialNumber });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>Tính lại toàn bộ khoảng hiệu lực của công thức sau khi đính chính hệ số/zero (chia khúc 30 ngày, giới hạn của lõi tính).</summary>
    public async Task RecalculateAsync(IReadOnlyList<Guid> formulas, string actor, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        foreach (var id in formulas)
        {
            var f = await db.Formulas.AsNoTracking().SingleAsync(x => x.FormulaId == id, ct);
            var end = f.EffectiveTo ?? now;
            for (var from = f.EffectiveFrom; from < end; from = from.AddDays(30))
            {
                var to = from.AddDays(30) < end ? from.AddDays(30) : end.AddSeconds(1);
                try { await eng.RecalculateAsync(id, from, to, "Đính chính hệ số / zero khi thiết lập cảm biến", actor, ct); }
                catch (InvalidOperationException ex) { log.LogWarning(ex, "Tính lại {Formula} {From:o}: {Msg}", id, from, ex.Message); }
            }
        }
    }

    // ======================================================================= Thùng rác: tách / gắn lại cảm biến
    /// <summary>Ảnh chụp để khôi phục cảm biến về đúng trạng thái trước khi xóa.</summary>
    public sealed record SensorTrashSnapshot(List<Guid> SensorIds, List<Guid> ClosedMaps, List<Guid> ReopenedLegacy, List<Guid> Detached, List<Guid> Formulas,
        List<Guid> Rules, Guid? Installation);

    /// <summary>
    /// Xóa cảm biến (vào Thùng rác): đóng nối kênh/công thức/ngưỡng/lắp đặt như "Gỡ" để kênh thành Trống; chuỗi số đọc thô CÓ TRƯỚC khi khai báo
    /// cảm biến (khai báo muộn) được trả lại kênh như cũ (không bị xóa theo cảm biến). Rồi ẩn vị trí, chuỗi số liệu, serial.
    /// </summary>
    public async Task<SensorTrashSnapshot> TrashSensorAsync(Guid projectId, Guid pointId, DateTimeOffset now, string actor, CancellationToken ct)
    {
        var cur = await TryCurrentAsync(projectId, pointId, now, ct, tracking: true);
        var snap = new SensorTrashSnapshot([], [], [], [], [], [], null);
        if (cur is not null)
        {
            foreach (var s in cur.Signals)
            {
                foreach (var m in s.Maps)
                {
                    m.EffectiveTo = now; snap.ClosedMaps.Add(m.MappingVersionId);
                    await db.SaveChangesAsync(ct);
                    var legacy = await db.SourceMappingVersions.AnyAsync(x => x.MeasurementId == m.MeasurementId && x.SensorId == null && x.SupersededAt == null, ct);
                    if (!legacy) continue;
                    var reopened = new SourceMappingVersion
                    {
                        MappingVersionId = Guid.CreateVersion7(), SignalSourceId = m.SignalSourceId, MeasurementId = m.MeasurementId, ChannelId = m.ChannelId,
                        EffectiveFrom = now, RecordedAt = now, ChangeReason = "Xóa cảm biến – trả số đọc thô về kênh", ChangedBy = actor,
                        Revision = await db.SourceMappingVersions.Where(x => x.SignalSourceId == m.SignalSourceId).MaxAsync(x => x.Revision, ct) + 1,
                    };
                    db.SourceMappingVersions.Add(reopened); snap.ReopenedLegacy.Add(reopened.MappingVersionId);
                    var meas = await db.Measurements.SingleAsync(x => x.MeasurementId == m.MeasurementId, ct);
                    meas.PointId = null; snap.Detached.Add(meas.MeasurementId);
                }
                if (!snap.Formulas.Contains(s.Formula.FormulaId)) { s.Formula.EffectiveTo = now; snap.Formulas.Add(s.Formula.FormulaId); }
                if (!s.Aux && await ActiveRuleAsync(s.Output.MeasurementId, ct) is { } rule)
                { rule.EffectiveTo = now; rule.Status = AlarmRuleStatuses.Revoked; rule.RevokedReason = "Xóa cảm biến (Thùng rác)"; snap.Rules.Add(rule.RuleId); }
            }
            cur.Installation.EffectiveTo = now;
            snap = snap with { Installation = cur.Installation.InstallationVersionId };
        }
        await db.SaveChangesAsync(ct);
        var sensorIds = await db.InstallationVersions.Where(i => i.PointId == pointId).Select(i => i.SensorId).Distinct().ToListAsync(ct);
        foreach (var sid in sensorIds)
            if (!await db.InstallationVersions.AnyAsync(i => i.SensorId == sid && i.PointId != pointId, ct))
            {
                var ps = await db.PhysicalSensors.SingleOrDefaultAsync(x => x.SensorId == sid, ct);
                if (ps is not null) { ps.DeletedAt = now; snap.SensorIds.Add(sid); }
            }
        foreach (var m in await db.Measurements.Where(x => x.PointId == pointId).ToListAsync(ct)) m.DeletedAt = now;
        (await db.MonitoringPoints.SingleAsync(x => x.PointId == pointId, ct)).DeletedAt = now;
        await db.SaveChangesAsync(ct);
        return snap;
    }

    /// <summary>Khôi phục cảm biến từ Thùng rác: hiện lại; nếu kênh cũ còn trống thì nối lại kênh, công thức, ngưỡng từ bây giờ. Trả cảnh báo (nếu có).</summary>
    public async Task<string?> RestoreSensorAsync(Guid projectId, Guid pointId, SensorTrashSnapshot snap, DateTimeOffset now, string actor, CancellationToken ct)
    {
        var point = await db.MonitoringPoints.IgnoreQueryFilters().SingleAsync(x => x.PointId == pointId, ct);
        if (await db.MonitoringPoints.AnyAsync(x => x.ProjectId == projectId && x.Code == point.Code, ct))
            throw new SetupValidationException([$"Đã có cảm biến khác tên {point.Code} – đổi tên cảm biến đó trước khi khôi phục."]);
        var meas = await db.Measurements.IgnoreQueryFilters().Where(x => x.PointId == pointId && x.DeletedAt != null).ToListAsync(ct);
        var codes = meas.Select(m => m.Code).ToList();
        if (await db.Measurements.AnyAsync(x => x.ProjectId == projectId && codes.Contains(x.Code), ct))
            throw new SetupValidationException(["Có chuỗi số liệu khác trùng tên – đổi tên trước khi khôi phục."]);
        var sensors = await db.PhysicalSensors.IgnoreQueryFilters().Where(x => snap.SensorIds.Contains(x.SensorId)).ToListAsync(ct);
        foreach (var s in sensors)
            if (await db.PhysicalSensors.AnyAsync(x => x.SerialNumber.ToUpper() == s.SerialNumber.ToUpper(), ct))
                throw new SetupValidationException([$"Serial {s.SerialNumber} đang thuộc cảm biến khác – không khôi phục được."]);
        point.DeletedAt = null; foreach (var m in meas) m.DeletedAt = null; foreach (var s in sensors) s.DeletedAt = null;
        await db.SaveChangesAsync(ct);
        if (snap.Installation is null) return null;

        var maps = await db.SourceMappingVersions.AsNoTracking().Where(x => snap.ClosedMaps.Contains(x.MappingVersionId)).ToListAsync(ct);
        foreach (var m in maps)
            if (await db.SourceMappingVersions.AnyAsync(x => x.ChannelId == m.ChannelId && x.SensorId != null && x.SupersededAt == null && x.EffectiveFrom <= now
                    && (x.EffectiveTo == null || x.EffectiveTo > now), ct))
                return "Kênh cũ đã có cảm biến khác – cảm biến được khôi phục ở trạng thái đã gỡ (lắp lại vào kênh khác).";
        foreach (var m in await db.Measurements.Where(x => snap.Detached.Contains(x.MeasurementId)).ToListAsync(ct)) m.PointId = pointId;
        // đóng mọi bản nối còn mở trên cùng nguồn (gồm bản trả số đọc thô về kênh) rồi mở lại bản có serial – an toàn với ràng buộc chống chồng lấn
        var sources = maps.Select(m => m.SignalSourceId).Distinct().ToList();
        foreach (var o in await db.SourceMappingVersions.Where(x => sources.Contains(x.SignalSourceId) && x.SupersededAt == null && x.EffectiveTo == null).ToListAsync(ct))
            o.EffectiveTo = now;
        await db.SaveChangesAsync(ct);
        foreach (var m in maps)
            db.SourceMappingVersions.Add(new SourceMappingVersion
            {
                MappingVersionId = Guid.CreateVersion7(), SignalSourceId = m.SignalSourceId, MeasurementId = m.MeasurementId, ChannelId = m.ChannelId, SensorId = m.SensorId,
                EffectiveFrom = now, RecordedAt = now, ChangeReason = "Khôi phục cảm biến từ Thùng rác", ChangedBy = actor,
                Revision = await db.SourceMappingVersions.Where(x => x.SignalSourceId == m.SignalSourceId).MaxAsync(x => x.Revision, ct) + 1,
            });
        foreach (var f in await db.Formulas.AsNoTracking().Where(x => snap.Formulas.Contains(x.FormulaId)).ToListAsync(ct))
            db.Formulas.Add(new FormulaVersion
            {
                FormulaId = Guid.CreateVersion7(), ProjectId = f.ProjectId, OutputMeasurementId = f.OutputMeasurementId, SensorId = f.SensorId, ElementId = f.ElementId,
                Method = f.Method, FrequencyMeasurementId = f.FrequencyMeasurementId, TemperatureMeasurementId = f.TemperatureMeasurementId,
                Parameters = JsonDocument.Parse(f.Parameters.RootElement.GetRawText()), EffectiveFrom = now, RecordedAt = now, Revision = f.Revision + 1,
                Status = ApprovalStatuses.Approved, CreatedBy = actor, ApprovedBy = actor, ApprovedAt = now, Note = "Khôi phục từ Thùng rác",
            });
        foreach (var r in await db.ThresholdRules.AsNoTracking().Where(x => snap.Rules.Contains(x.RuleId)).ToListAsync(ct))
            db.ThresholdRules.Add(new ThresholdRule
            {
                RuleId = Guid.CreateVersion7(), RuleKey = r.RuleKey, Revision = r.Revision + 1, ProjectId = r.ProjectId, MeasurementId = r.MeasurementId, Unit = r.Unit,
                Levels = JsonDocument.Parse(r.Levels.RootElement.GetRawText()), Status = AlarmRuleStatuses.Active, EffectiveFrom = now, CreatedBy = actor, CreatedAt = now,
                ApprovedBy = actor, ApprovedAt = now, Note = "Khôi phục từ Thùng rác",
            });
        var inst = await db.InstallationVersions.AsNoTracking().SingleAsync(x => x.InstallationVersionId == snap.Installation, ct);
        db.InstallationVersions.Add(new InstallationVersion
        {
            InstallationVersionId = Guid.CreateVersion7(), PointId = pointId, SensorId = inst.SensorId, EffectiveFrom = now, RecordedAt = now, Revision = inst.Revision + 1,
            ChangeReason = "Khôi phục từ Thùng rác", ChangedBy = actor,
        });
        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>Cảm biến đang lắp trên các kênh của một datalogger (để xóa kèm datalogger).</summary>
    public async Task<List<Guid>> PointsOnLoggerAsync(Guid dataloggerId, DateTimeOffset now, CancellationToken ct) =>
        await (from m in db.SourceMappingVersions
               join ch in db.PhysicalChannels on m.ChannelId equals ch.ChannelId
               join i in db.InstallationVersions on m.SensorId equals i.SensorId
               where ch.DataloggerId == dataloggerId && m.SensorId != null && m.SupersededAt == null && m.EffectiveFrom <= now && (m.EffectiveTo == null || m.EffectiveTo > now)
                     && i.EffectiveFrom <= now && (i.EffectiveTo == null || i.EffectiveTo > now)
               select i.PointId).Distinct().ToListAsync(ct);

    // ======================================================================= Đọc trạng thái thiết lập của dự án
    public sealed record ChannelRaw(Guid MeasurementId, string Code, string Dimension, double? Value, string? Unit, DateTimeOffset? At, Guid? SensorId);
    public sealed record ChannelView(Guid ChannelId, string Code, string? Kind, IReadOnlyList<ChannelRaw> Raw, Guid? PointId, string? SignalCode, bool Legacy);
    public sealed record SignalView(string Code, string Label, Guid ChannelId, string ChannelCode, Guid OutputMeasurementId, string OutputCode,
        double? Value, string Unit, string? Quality, string? Reason, DateTimeOffset? At, double? Raw, string? RawUnit, double? Temperature,
        Dictionary<string, double> Coefficients, double? ZeroR0, double? ZeroT0, string? Direction, double? Yellow, double? Orange, double? Red);
    public sealed record SensorView(Guid PointId, Guid SensorId, string Name, string Type, string TypeName, string Serial, string Quantity, string Method,
        double? RangeMin, double? RangeMax, string Unit, double? Lat, double? Lon, double? Elevation, IReadOnlyList<SignalView> Signals, string? QuantityTerm = null);
    public sealed record DataloggerView(Guid DataloggerId, string? ProfileCode, string TypeName, string Manufacturer, string Model, string Serial, string? Station,
        bool Ready, IReadOnlyList<ChannelView> Channels, IReadOnlyList<SensorView> Sensors, string? Transport = null, JsonElement? Connection = null, string? ClockTimezone = null);

    public async Task<IReadOnlyList<DataloggerView>> ProjectAsync(Guid projectId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var terms = await db.MonitoringPoints.AsNoTracking().Where(p => p.ProjectId == projectId).ToDictionaryAsync(p => p.PointId, p => p.QuantityTerm, ct);
        var loggers = await (from a in db.StationDeviceAssignments.AsNoTracking()
                             join s in db.Stations.AsNoTracking() on a.StationId equals s.StationId
                             join d in db.Dataloggers.AsNoTracking() on a.DeviceId equals d.DataloggerId
                             where s.ProjectId == projectId && a.DeviceKind == "DATALOGGER" && a.SupersededAt == null && a.EffectiveFrom <= now
                                   && (a.EffectiveTo == null || a.EffectiveTo > now)
                             orderby s.Name, d.SerialNumber
                             select new { d, s.Name }).ToListAsync(ct);
        var ids = loggers.Select(x => x.d.DataloggerId).ToList();
        var channels = await db.PhysicalChannels.AsNoTracking().Where(c => ids.Contains(c.DataloggerId)).ToListAsync(ct);
        var chIds = channels.Select(c => c.ChannelId).ToList();
        var maps = await (from m in db.SourceMappingVersions.AsNoTracking()
                          join me in db.Measurements.AsNoTracking() on m.MeasurementId equals me.MeasurementId
                          join qd in db.QuantityDefinitions.AsNoTracking() on me.QuantityId equals qd.QuantityId
                          where m.ChannelId != null && chIds.Contains(m.ChannelId.Value) && m.SupersededAt == null && m.EffectiveFrom <= now
                                && (m.EffectiveTo == null || m.EffectiveTo > now)
                          select new { m, me, qd.Dimension, qd.CanonicalUnit }).ToListAsync(ct);
        var sensorIds = maps.Where(x => x.m.SensorId != null).Select(x => x.m.SensorId!.Value).Distinct().ToList();
        var sensors = new Dictionary<Guid, Current>();
        foreach (var sid in sensorIds)
        {
            var pid = await db.InstallationVersions.AsNoTracking().Where(i => i.SensorId == sid && i.EffectiveFrom <= now && (i.EffectiveTo == null || i.EffectiveTo > now))
                .Select(i => (Guid?)i.PointId).FirstOrDefaultAsync(ct);
            if (pid is { } p && await TryCurrentAsync(projectId, p, now, ct) is { } cur) sensors[sid] = cur;
        }
        var rawIds = maps.Select(x => x.me.MeasurementId).ToList();
        var outIds = sensors.Values.SelectMany(s => s.Signals).Select(s => s.Output.MeasurementId).ToList();
        Dictionary<Guid, LatestRaw> raws = []; Dictionary<Guid, LatestEngineering> engs = [];
        try
        {
            raws = (await latest.LatestRawAsync(projectId, rawIds, now, now, ct)).ToDictionary(x => x.MeasurementId);
            engs = (await latest.LatestEngineeringAsync(projectId, outIds, now, now, ct)).ToDictionary(x => x.MeasurementId);
        }
        catch (ClickHouseException ex) { log.LogWarning(ex, "Không đọc được số mới nhất cho trang thiết lập"); }

        var result = new List<DataloggerView>();
        foreach (var x in loggers)
        {
            var lib = SetupLibrary.Datalogger(x.d.ProfileCode);
            var mine = channels.Where(c => c.DataloggerId == x.d.DataloggerId).OrderBy(c => int.TryParse(c.ChannelCode, out var n) ? n : int.MaxValue).ThenBy(c => c.ChannelCode).ToList();
            var chViews = mine.Select(ch =>
            {
                var raw = maps.Where(m => m.m.ChannelId == ch.ChannelId).Select(m =>
                {
                    raws.TryGetValue(m.me.MeasurementId, out var lr);
                    return new ChannelRaw(m.me.MeasurementId, m.me.Code, m.Dimension, lr?.RawNumber, lr?.SourceUnit ?? m.CanonicalUnit,
                        lr is null ? null : new DateTimeOffset(lr.MeasuredAt, TimeSpan.Zero), m.m.SensorId);
                }).ToList();
                var owner = raw.FirstOrDefault(r => r.SensorId is not null)?.SensorId;
                var cur = owner is { } o && sensors.TryGetValue(o, out var cc) ? cc : null;
                var sig = cur?.Signals.FirstOrDefault(s => s.Maps.Any(m => m.ChannelId == ch.ChannelId));
                return new ChannelView(ch.ChannelId, ch.ChannelCode, ch.SignalKind, raw, cur?.PointId, sig?.Code, owner is not null && cur is null);
            }).ToList();
            var sViews = sensors.Values.Where(s => s.Signals.Any(sg => sg.Maps.Any(m => mine.Any(ch => ch.ChannelId == m.ChannelId))))
                .DistinctBy(s => s.PointId).Select(s => View(s, mine, raws, engs)).Select(v => v with { QuantityTerm = QuantityTerms.Effective(terms.GetValueOrDefault(v.PointId), v.Type) }).OrderBy(s => s.Signals.Min(g => int.TryParse(g.ChannelCode, out var n) ? n : 999)).ToList();
            result.Add(new DataloggerView(x.d.DataloggerId, x.d.ProfileCode, lib?.NameVi ?? $"{x.d.Manufacturer} {x.d.ModelCode}", x.d.Manufacturer, x.d.ModelCode,
                x.d.SerialNumber, x.Name, lib?.Ready ?? false, chViews, sViews, x.d.Transport,
                x.d.ConnectionConfig?.RootElement.Clone(), x.d.ClockTimezone)); // không chứa bí mật (kiểm khi ghi)
        }
        return result;
    }

    private SensorView View(Current s, List<PhysicalChannel> chans, Dictionary<Guid, LatestRaw> raws, Dictionary<Guid, LatestEngineering> engs)
    {
        var signals = s.Signals.Select(g =>
        {
            var ch = chans.FirstOrDefault(c => g.Maps.Any(m => m.ChannelId == c.ChannelId));
            engs.TryGetValue(g.Output.MeasurementId, out var e);
            raws.TryGetValue(g.Primary.MeasurementId, out var pr);
            LatestRaw? tr = g.Temperature is { } t && raws.TryGetValue(t.MeasurementId, out var tt) ? tt : null;
            var lv = g.Rule is null ? null : JsonSerializer.Deserialize<List<ThresholdLevel>>(g.Rule.Levels.RootElement.GetRawText(), AlarmService.Json);
            double? L(string code) => lv?.FirstOrDefault(l => l.Code == code)?.Conditions.FirstOrDefault()?.Limit;
            var coef = g.Calibration?.Coefficients.Deserialize<Dictionary<string, double>>() ?? [];
            foreach (var k in new[] { "X_LOW", "X_HIGH", "V_LOW", "V_HIGH" }) if (SensorTypeDef.RangeIsCoefficient(s.Method) && k is "X_LOW" or "X_HIGH") coef.Remove(k);
            return new SignalView(g.Code, Label(s.Type, g.Code), ch?.ChannelId ?? Guid.Empty, ch?.ChannelCode ?? "?", g.Output.MeasurementId, g.Output.Code,
                e?.Value, s.Unit, e?.Quality, e?.Reason, e is null ? null : new DateTimeOffset(e.MeasuredAt, TimeSpan.Zero), pr?.RawNumber, pr?.SourceUnit, tr?.RawNumber,
                coef, g.Zero?.R0Digit, g.Zero?.T0Celsius, lv?.FirstOrDefault()?.Conditions.FirstOrDefault()?.Comparator, L("YELLOW"), L("ORANGE"), L("RED"));
        }).ToList();
        return new SensorView(s.PointId, s.Sensor.SensorId, s.Name, s.Type.Code, s.Type.NameVi, s.Sensor.SerialNumber, s.Quantity.Code, s.Method,
            s.Sensor.RangeMin, s.Sensor.RangeMax, s.Unit, s.Geometry?.Wgs84Lat, s.Geometry?.Wgs84Lon, s.Geometry?.Elevation, signals);
    }

    /// <summary>Số đọc thô mới nhất trên một kênh theo thứ nguyên (để "Lấy số đọc hiện tại" và tính thử).</summary>
    public async Task<Dictionary<string, (double? Value, DateTimeOffset? At)>> LatestOnChannelAsync(Guid projectId, Guid channelId, DateTimeOffset now, CancellationToken ct)
    {
        var maps = await ActiveMapsAsync(channelId, now, ct, tracking: false);
        var res = new Dictionary<string, (double?, DateTimeOffset?)>();
        if (maps.Count == 0) return res;
        try
        {
            var rows = await latest.LatestRawAsync(projectId, maps.Select(m => m.Meas.MeasurementId).ToList(), now, now, ct);
            foreach (var m in maps)
                if (rows.FirstOrDefault(r => r.MeasurementId == m.Meas.MeasurementId) is { } r)
                    res[m.Dimension] = (r.RawNumber, new DateTimeOffset(r.MeasuredAt, TimeSpan.Zero));
        }
        catch (ClickHouseException ex) { log.LogWarning(ex, "Không đọc được số mới nhất của kênh {Channel}", channelId); }
        return res;
    }

    // ======================================================================= kiểm tra
    private async Task<(SensorTypeDef Type, QuantityChoice Q, string Method)> CheckInstallAsync(Guid projectId, Guid dataloggerId, InstallSensorRequest r, CancellationToken ct)
    {
        var errors = new List<string>();
        var now = clock.GetUtcNow();
        var type = SetupLibrary.Sensor(r.SensorType);
        if (type is null) throw new SetupValidationException(["Chọn loại cảm biến trong thư viện."]);
        var q = type.Quantities.FirstOrDefault(x => x.Code == r.Quantity);
        if (q is null) errors.Add("Chọn đại lượng đo.");
        else if (!q.Units.Contains(r.Unit)) errors.Add("Chọn đơn vị kỹ thuật.");
        if (!type.Methods.Contains(r.Method)) errors.Add("Chọn công thức quy đổi.");
        else if (q?.OnlyMethods is { } om && !om.Contains(r.Method)) errors.Add($"Đại lượng {q.LabelVi} chỉ tính được với công thức riêng của hãng (vd. GINTEC XTP).");
        var name = r.Name?.Trim() ?? "";
        if (name.Length is 0 or > 40) errors.Add("Nhập tên cảm biến (vd. PZ-01).");
        else if (await db.MonitoringPoints.AnyAsync(p => p.ProjectId == projectId && p.Code == name, ct)) errors.Add($"Tên {name} đã có trong dự án.");
        else
        {
            var codes = type.Signals.Select(s => type.MultiSignal ? $"{name}-{s.Code}" : name).ToList();
            var chosen = (r.Signals ?? []).Where(s => s.ChannelId is not null).Select(s => s.ChannelId!.Value).ToList();
            var reusable = await db.SourceMappingVersions.AsNoTracking().Where(m => m.ChannelId != null && chosen.Contains(m.ChannelId.Value) && m.SensorId == null
                && m.SupersededAt == null && m.EffectiveFrom <= now && (m.EffectiveTo == null || m.EffectiveTo > now)).Select(m => m.MeasurementId).ToListAsync(ct);
            if (await db.Measurements.AnyAsync(m => m.ProjectId == projectId && codes.Contains(m.Code) && !reusable.Contains(m.MeasurementId), ct))
                errors.Add($"Tên {name} trùng một chuỗi số liệu đã có – chọn tên khác.");
        }
        var serial = r.Serial?.Trim() ?? "";
        if (serial.Length is 0 or > 64) errors.Add("Serial cảm biến tối đa 64 ký tự.");
        else if (await SerialTakenAsync(serial, ct)) errors.Add($"Serial {serial} đã thuộc một cảm biến khác.");
        if (RangeError(r.RangeMin, r.RangeMax) is { } re) errors.Add(re);
        if ((r.Lat is not null || r.Lon is not null) && SetupLibrary.CheckLatLon(r.Lat, r.Lon) is { } ge) errors.Add(ge);
        if (r.Elevation is { } el && !double.IsFinite(el)) errors.Add("Cao độ không hợp lệ.");

        var logger = await db.Dataloggers.AsNoTracking().SingleOrDefaultAsync(d => d.DataloggerId == dataloggerId, ct);
        if (logger is null || !await LoggerInProjectAsync(projectId, dataloggerId, now, ct)) throw new SetupValidationException(["Datalogger không thuộc dự án."]);
        var used = new HashSet<Guid>();
        foreach (var sig in type.Signals)
        {
            var input = r.Signals?.FirstOrDefault(s => (s.Code ?? "") == sig.Code);
            var label = type.MultiSignal ? $"{sig.LabelVi}: " : "";
            if (input?.ChannelId is not { } chId) { errors.Add($"{label}chọn kênh."); continue; }
            var ch = await db.PhysicalChannels.AsNoTracking().SingleOrDefaultAsync(c => c.ChannelId == chId && c.DataloggerId == dataloggerId, ct);
            if (ch is null) { errors.Add($"{label}kênh không thuộc datalogger này."); continue; }
            if (!used.Add(chId)) errors.Add($"{label}kênh {ch.ChannelCode} đã chọn cho tín hiệu khác.");
            if (!SignalKinds.Fits(sig.Kind, ch.SignalKind ?? "", logger.ProfileCode)) errors.Add($"{label}kênh {ch.ChannelCode} không nhận tín hiệu {sig.LabelVi}.");
            if ((await ActiveMapsAsync(chId, now, ct, tracking: false)).Any(m => m.Map.SensorId is not null)) errors.Add($"{label}kênh {ch.ChannelCode} đã có cảm biến.");
        }
        if (q is not null && type.Methods.Contains(r.Method)) CheckSignals(type, r.Method, r.Unit, r.Signals ?? [], errors, needChannel: false, rangeMin: r.RangeMin, rangeMax: r.RangeMax, q: q);
        if (errors.Count > 0) throw new SetupValidationException(errors);
        return (type, q!, r.Method);
    }

    private static void CheckSignals(SensorTypeDef type, string method, string unit, List<SignalInput> signals, List<string> errors, bool needChannel,
        bool needThreshold = true, double? rangeMin = null, double? rangeMax = null, QuantityChoice? q = null)
    {
        var info = EngineeringMethods.Find(method)!;
        var fields = SetupLibrary.CalibrationFields(method, unit).Concat(SetupLibrary.QuantityFields(q, method)).ToList();
        foreach (var sig in type.Signals)
        {
            var label = type.MultiSignal ? $"{sig.LabelVi}: " : "";
            var input = signals.FirstOrDefault(s => (s.Code ?? "") == sig.Code);
            if (input is null) { errors.Add($"{label}thiếu thông tin tín hiệu."); continue; }
            if (sig.Role == SignalDef.Aux) continue;                 // dây phụ chỉ góp số đọc – không hệ số, zero, ngưỡng riêng
            var needThr = needThreshold && sig.Role != SignalDef.AuxCal; // cảm biến chuẩn: hệ số + zero riêng, không ngưỡng
            var coef = input.Coefficients ?? [];
            foreach (var k in coef.Keys.Where(k => fields.All(f => f.Name != k))) errors.Add($"{label}hệ số {k} không thuộc công thức đã chọn.");
            if (coef.Values.Any(v => !double.IsFinite(v))) errors.Add($"{label}hệ số không hợp lệ.");
            if (input.ZeroR0 is { } r0 && !double.IsFinite(r0)) errors.Add($"{label}số đọc zero R₀ không hợp lệ.");
            var tempCoef = info.TemperatureCoefficient;
            var tc = coef.ContainsKey(tempCoef) || EngineeringMethods.Resolve(method) is EngineeringMethods.Geokon4420 or EngineeringMethods.ConcreteStrain;
            if (info.RequiresZero && tc && input.ZeroR0 is not null && input.ZeroT0 is null) errors.Add($"{label}nhập nhiệt độ lúc đọc zero T₀ (có bù nhiệt).");
            // Ngưỡng không bắt buộc: để trống cả ba = chưa cảnh báo; đã nhập thì phải đủ và đúng thứ tự
            var anyThr = input.Yellow is not null || input.Orange is not null || input.Red is not null;
            if (needThr && anyThr && SetupLibrary.Thresholds(input.Direction ?? ">", input.Yellow, input.Orange, input.Red).Error is { } te) errors.Add($"{label}{te}");
            if (q is not null)
            {
                var full = SetupLibrary.FullCoefficients(method, coef.Where(k => double.IsFinite(k.Value)).ToDictionary(), rangeMin, rangeMax);
                var zero = info.RequiresZero && input.ZeroR0 is { } z ? new ZeroReading(z, input.ZeroT0) : null;
                foreach (var e in EngineeringMethods.Validate(method, new Calibration(full, unit), zero, Params(method, q, full)))
                    if (!IsMissing(e)) errors.Add($"{label}{e}");
            }
        }
    }

    // ======================================================================= bản ghi kỹ thuật
    private void AddEngineering(Ctx c, Guid sensorId, Guid? elementId, string method, QuantityChoice q, string unit, SignalInput input, double? lo, double? hi,
        Guid outputId, Measurement primary, Measurement? temp, DateTimeOffset eff, int revision, IReadOnlyList<FormulaExtra>? extras = null)
    {
        var info = EngineeringMethods.Find(method)!;
        var coef = SetupLibrary.FullCoefficients(method, input.Coefficients ?? [], lo, hi);
        db.CalibrationVersions.Add(Cal(c, sensorId, elementId, coef, unit, eff));
        if (info.RequiresZero && input.ZeroR0 is { } r0) db.ZeroReadings.Add(Zero(c, sensorId, elementId, r0, input.ZeroT0, eff)); // chưa có zero → chưa tính
        db.Formulas.Add(Formula(c, sensorId, elementId, method, q, coef, outputId, primary.MeasurementId, temp?.MeasurementId, eff, revision, extras));
    }

    /// <summary>Phần tử đo + chuỗi số đọc thô của một tín hiệu (để dựng công thức gộp).</summary>
    private sealed record Built(Guid? Element, Measurement Primary, Measurement? Temperature);

    private static IReadOnlyList<FormulaExtra>? ExtrasFor(SensorTypeDef type, string code, IReadOnlyDictionary<string, Built> built)
    {
        var list = type.ExtrasOf(code).Select(s => new FormulaExtra(s.Code, built[s.Code].Element, built[s.Code].Primary.MeasurementId, built[s.Code].Temperature?.MeasurementId)).ToList();
        return list.Count == 0 ? null : list;
    }

    private static IReadOnlyList<FormulaExtra>? StoredExtras(FormulaVersion f) =>
        JsonSerializer.Deserialize<FormulaParameters>(f.Parameters.RootElement.GetRawText(), EngineeringService.ParamJson)?.Extras;

    /// <summary>Dây phụ: AUX_CAL (cảm biến chuẩn) có hồ sơ hiệu chuẩn + zero riêng; AUX (dây của Load Cell) không có gì riêng.</summary>
    private void AddAux(Ctx c, Guid sensorId, Guid? elementId, SignalDef sig, string unit, SignalInput input, DateTimeOffset eff)
    {
        if (sig.Role != SignalDef.AuxCal) return;
        db.CalibrationVersions.Add(Cal(c, sensorId, elementId, new Dictionary<string, double>(input.Coefficients ?? []), unit, eff));
        if (input.ZeroR0 is { } r0) db.ZeroReadings.Add(Zero(c, sensorId, elementId, r0, input.ZeroT0, eff));
    }

    /// <summary>Đính chính hệ số/zero của cảm biến chuẩn (cùng hiệu lực). Trả true khi có thay đổi.</summary>
    private async Task<bool> SupersedeAuxAsync(Ctx c, Guid sensorId, Guid? elementId, Dictionary<string, double> coef, string unit, SignalInput input, CancellationToken ct)
    {
        var changed = false;
        var cal = await db.CalibrationVersions.Where(x => x.SensorId == sensorId && x.ElementId == elementId && x.Status == ApprovalStatuses.Approved && x.SupersededAt == null)
            .OrderByDescending(x => x.EffectiveFrom).FirstOrDefaultAsync(ct);
        if (cal is null || !SameCoef(cal.Coefficients, coef) || cal.OutputUnit != unit)
        {
            var from = cal?.EffectiveFrom ?? c.Now;
            if (cal is not null) { cal.SupersededAt = c.Now; await db.SaveChangesAsync(ct); }
            db.CalibrationVersions.Add(Cal(c, sensorId, elementId, coef, unit, from));
            changed = true;
        }
        var zero = await db.ZeroReadings.Where(x => x.SensorId == sensorId && x.ElementId == elementId && x.Status == ApprovalStatuses.Approved && x.SupersededAt == null)
            .OrderByDescending(x => x.EffectiveFrom).FirstOrDefaultAsync(ct);
        if (input.ZeroR0 is { } r0 && (zero is null || zero.R0Digit != r0 || zero.T0Celsius != input.ZeroT0))
        {
            var from = zero?.EffectiveFrom ?? cal?.EffectiveFrom ?? c.Now;
            if (zero is not null) { zero.SupersededAt = c.Now; await db.SaveChangesAsync(ct); }
            db.ZeroReadings.Add(Zero(c, sensorId, elementId, r0, input.ZeroT0, from));
            changed = true;
        }
        return changed;
    }

    private static FormulaParameters Params(string method, QuantityChoice q, IReadOnlyDictionary<string, double> coef, IReadOnlyList<FormulaExtra>? extras = null)
    {
        var info = EngineeringMethods.Find(method)!;
        var exec = EngineeringMethods.Resolve(method);
        var tc = exec is EngineeringMethods.Geokon4420 or EngineeringMethods.ConcreteStrain
                 || (EngineeringMethods.TemperatureOptional(exec) && coef.ContainsKey(info.TemperatureCoefficient));
        var output = info.Outputs.Contains(q.Output) ? q.Output : OutputKinds.Value;
        // Mực nước (Q1a 26/11/2026): F = 0,10197 m/kPa; ô H có → cao trình tuyệt đối (H + cột nước), trống → cột nước trên đầu đo (tương đối).
        var head = output == OutputKinds.WaterLevel;
        var hasH = head && coef.ContainsKey(EngineeringMethods.HeadElevationCoef);
        return new FormulaParameters(output, tc, WaterFactorMPerKPa: head ? EngineeringMethods.WaterFactorMPerKPa : null, RelativeLevel: head && !hasH,
            ZeroPolicy: exec == EngineeringMethods.VwPoly2 ? ZeroPolicies.FieldZeroDelta : null, ElevationSource: hasH ? ElevationSources.Calibration : null, Extras: extras);
    }

    private FormulaVersion Formula(Ctx c, Guid sensorId, Guid? elementId, string method, QuantityChoice q, IReadOnlyDictionary<string, double> coef, Guid outputId,
        Guid primaryId, Guid? tempId, DateTimeOffset eff, int revision, IReadOnlyList<FormulaExtra>? extras = null) => new()
    {
        FormulaId = Guid.CreateVersion7(), ProjectId = c.ProjectId, OutputMeasurementId = outputId, SensorId = sensorId, ElementId = elementId, Method = method,
        FrequencyMeasurementId = primaryId, TemperatureMeasurementId = tempId,
        Parameters = JsonSerializer.SerializeToDocument(Params(method, q, coef, extras), EngineeringService.ParamJson),
        EffectiveFrom = eff, RecordedAt = c.Now, Revision = revision, Status = ApprovalStatuses.Approved, CreatedBy = c.Actor, ApprovedBy = c.Actor, ApprovedAt = c.Now,
        Note = "Thiết lập cảm biến",
    };

    private static CalibrationVersion Cal(Ctx c, Guid sensorId, Guid? elementId, Dictionary<string, double> coef, string unit, DateTimeOffset eff) => new()
    {
        CalibrationId = Guid.CreateVersion7(), SensorId = sensorId, ElementId = elementId, CertificateNo = "Tờ Calibration",
        Coefficients = JsonSerializer.SerializeToDocument(coef), OutputUnit = unit, EffectiveFrom = eff, RecordedAt = c.Now,
        Status = ApprovalStatuses.Approved, CreatedBy = c.Actor, ApprovedBy = c.Actor, ApprovedAt = c.Now,
    };

    private static ZeroReadingVersion Zero(Ctx c, Guid sensorId, Guid? elementId, double r0, double? t0, DateTimeOffset eff) => new()
    {
        ZeroId = Guid.CreateVersion7(), SensorId = sensorId, ElementId = elementId, R0Digit = r0, T0Celsius = t0, ZeroKind = "FIELD", ReadAt = c.Now,
        Method = "FIELD_READING", EffectiveFrom = eff, RecordedAt = c.Now, Status = ApprovalStatuses.Approved, CreatedBy = c.Actor, ApprovedBy = c.Actor, ApprovedAt = c.Now,
    };

    private static GeometryVersion Geometry(Ctx c, Guid pointId, double lat, double lon, double? elevation, DateTimeOffset eff, int revision = 1) => new()
    {
        GeometryId = Guid.CreateVersion7(), ProjectId = c.ProjectId, ObjectKind = "POINT", ObjectId = pointId, Kind = "AS_BUILT", SourceCrs = "EPSG:4326",
        SourceEast = lon, SourceNorth = lat, Elevation = elevation, ElevationType = elevation is null ? null : "ENGINEERING", Method = "MAP_PICK",
        SourceDoc = "Khai báo cảm biến", HorizontalDatum = "WGS 84", Wgs84Lon = lon, Wgs84Lat = lat, TransformNote = "WGS84 nhập trực tiếp (không chuyển đổi)",
        EffectiveFrom = eff, RecordedAt = c.Now, Revision = revision, Status = ApprovalStatuses.Approved, CreatedBy = c.Actor, ApprovedBy = c.Actor, ApprovedAt = c.Now,
    };

    private void AddRule(Ctx c, Guid measurementId, string unit, SignalInput input, ThresholdRule? current)
    {
        if (input.Yellow is null && input.Orange is null && input.Red is null)
        {
            // Để trống cả ba ngưỡng = không cảnh báo (QĐ 26/11/2026); xóa ngưỡng đang có thì thu hồi
            if (current is not null) { current.EffectiveTo = c.Now; current.Status = AlarmRuleStatuses.Revoked; current.RevokedReason = "Xóa ngưỡng ở thiết lập dự án"; }
            return;
        }
        var (levels, err) = SetupLibrary.Thresholds(input.Direction ?? ">", input.Yellow, input.Orange, input.Red);
        if (levels is null) throw new SetupValidationException([err!]);
        var doc = JsonSerializer.SerializeToDocument(levels, AlarmService.Json);
        if (current is not null && current.Unit == unit && current.Levels.RootElement.GetRawText() == doc.RootElement.GetRawText()) return; // không đổi
        if (current is not null) { current.EffectiveTo = c.Now; current.Status = AlarmRuleStatuses.Superseded; }
        db.ThresholdRules.Add(new ThresholdRule
        {
            RuleId = Guid.CreateVersion7(), RuleKey = current?.RuleKey ?? Guid.CreateVersion7(), Revision = (current?.Revision ?? 0) + 1, ProjectId = c.ProjectId,
            MeasurementId = measurementId, Unit = unit, Levels = doc, Status = AlarmRuleStatuses.Active, EffectiveFrom = c.Now, CreatedBy = c.Actor, CreatedAt = c.Now,
            ApprovedBy = c.Actor, ApprovedAt = c.Now, Note = "Thiết lập cảm biến",
        });
    }

    private Task<ThresholdRule?> ActiveRuleAsync(Guid measurementId, CancellationToken ct) =>
        db.ThresholdRules.Where(x => x.MeasurementId == measurementId && x.Status == AlarmRuleStatuses.Active && x.EffectiveTo == null)
            .OrderByDescending(x => x.Revision).FirstOrDefaultAsync(ct);

    // ======================================================================= kênh / phép đo
    private async Task<List<ActiveMap>> ActiveMapsAsync(Guid channelId, DateTimeOffset now, CancellationToken ct, bool tracking = true)
    {
        // AsNoTracking áp cho CẢ truy vấn (EF Core) → chỉ dùng khi không cần ghi; khi ghi, ánh xạ và phép đo phải được theo dõi.
        var maps = tracking ? db.SourceMappingVersions : db.SourceMappingVersions.AsNoTracking();
        var rows = await (from m in maps
                          join me in db.Measurements on m.MeasurementId equals me.MeasurementId
                          join qd in db.QuantityDefinitions on me.QuantityId equals qd.QuantityId
                          where m.ChannelId == channelId && m.SupersededAt == null && m.EffectiveFrom <= now && (m.EffectiveTo == null || m.EffectiveTo > now)
                          select new { m, me, qd.Dimension }).ToListAsync(ct);
        return rows.Select(x => new ActiveMap(x.m, x.me, x.Dimension)).ToList();
    }

    /// <summary>Phép đo thô cho (kênh, thứ nguyên): dùng lại nếu kênh đã có (số liệu liền mạch), không thì tạo mới; nối kênh với serial cảm biến.</summary>
    private async Task<Measurement> RawAsync(Ctx c, Guid identity, PhysicalChannel ch, List<ActiveMap> old, string dim, string unit, string code, Guid pointId, Guid sensorId,
        CancellationToken ct)
    {
        var reuse = old.FirstOrDefault(o => o.Dimension == dim);
        if (reuse is not null)
        {
            reuse.Meas.PointId = pointId;
            // Tên chuỗi thô cũ trùng tên cảm biến (vd. demo1 "z8-1") → đổi sang tên chuẩn của số đọc thô; mã định danh giữ nguyên nên số liệu liền mạch.
            if (reuse.Meas.Code == code[..code.LastIndexOf('-')] && !await db.Measurements.AnyAsync(m => m.ProjectId == c.ProjectId && m.Code == code, ct))
            {
                reuse.Meas.Code = code;
                await db.SaveChangesAsync(ct); // ghi đổi tên trước khi tạo chuỗi kết quả mang tên cũ (chỉ mục duy nhất dự án + mã)
            }
            await RemapAsync(c, reuse.Map, ch.ChannelId, sensorId, ct);
            return reuse.Meas;
        }
        for (var i = 2; await db.Measurements.AnyAsync(m => m.ProjectId == c.ProjectId && m.Code == code, ct); i++) code = $"{code}{i}";
        var meas = new Measurement { MeasurementId = Guid.CreateVersion7(), ProjectId = c.ProjectId, PointId = pointId, Code = code,
            QuantityId = (await QuantityAsync(dim, unit, null, ct)).QuantityId };
        db.Measurements.Add(meas);
        var src = new SignalSource { SignalSourceId = Guid.CreateVersion7(), ProjectId = c.ProjectId, SourceIdentityId = identity, Kind = "VIA_CHANNEL" };
        db.SignalSources.Add(src);
        await db.SaveChangesAsync(ct);
        db.SourceMappingVersions.Add(new SourceMappingVersion
        {
            MappingVersionId = Guid.CreateVersion7(), SignalSourceId = src.SignalSourceId, MeasurementId = meas.MeasurementId, ChannelId = ch.ChannelId, SensorId = sensorId,
            EffectiveFrom = c.Now, RecordedAt = c.Now, Revision = 1, ChangeReason = "Lắp cảm biến", ChangedBy = c.Actor,
        });
        return meas;
    }

    /// <summary>Đóng ánh xạ hiện hành, mở bản mới (cùng nguồn, cùng phép đo) trên kênh/serial mới – collector chọn bản đúng theo thời điểm đo.</summary>
    private async Task RemapAsync(Ctx c, SourceMappingVersion m, Guid channelId, Guid sensorId, CancellationToken ct)
    {
        m.EffectiveTo = c.Now;
        await db.SaveChangesAsync(ct); // đóng bản cũ TRƯỚC khi chèn bản mới – ràng buộc chống chồng lấn hiệu lực theo nguồn không hoãn được
        var rev = await db.SourceMappingVersions.Where(x => x.SignalSourceId == m.SignalSourceId).MaxAsync(x => x.Revision, ct);
        db.SourceMappingVersions.Add(new SourceMappingVersion
        {
            MappingVersionId = Guid.CreateVersion7(), SignalSourceId = m.SignalSourceId, MeasurementId = m.MeasurementId, ChannelId = channelId, SensorId = sensorId,
            EffectiveFrom = c.Now, RecordedAt = c.Now, Revision = rev + 1, ChangeReason = "Thiết lập cảm biến", ChangedBy = c.Actor,
        });
    }

    private async Task<QuantityDefinition> QuantityAsync(string dim, string unit, string? hint, CancellationToken ct)
    {
        var q = await db.QuantityDefinitions.Where(x => x.Dimension == dim && x.CanonicalUnit == unit).OrderBy(x => x.Code).FirstOrDefaultAsync(ct);
        if (q is not null) return q;
        if (!await db.Units.AnyAsync(u => u.Code == unit && u.Dimension == dim, ct)) throw new SetupValidationException([$"Đơn vị {unit} chưa có trong danh mục đơn vị."]);
        var baseCode = $"{(hint ?? dim).ToUpperInvariant()}_{Slug(unit)}";
        var code = baseCode;
        for (var i = 2; await db.QuantityDefinitions.AnyAsync(x => x.Code == code, ct); i++) code = $"{baseCode}_{i}";
        q = new QuantityDefinition { QuantityId = Guid.CreateVersion7(), Code = code, Dimension = dim, CanonicalUnit = unit };
        db.QuantityDefinitions.Add(q);
        await db.SaveChangesAsync(ct);
        return q;
    }

    private async Task<Guid?> ElementAsync(Guid sensorId, SignalDef sig, CancellationToken ct)
    {
        if (sig.Code == "") return null;
        var e = new MeasurementElement { ElementId = Guid.CreateVersion7(), SensorId = sensorId, ElementCode = sig.Code };
        db.MeasurementElements.Add(e);
        await db.SaveChangesAsync(ct);
        return e.ElementId;
    }

    /// <summary>Danh tính máy nhận số liệu của datalogger: gateway WECON (nếu nối qua gateway) hoặc collector của dự án (không lấy danh tính của gateway).</summary>
    private async Task<Guid> IdentityForLoggerAsync(Guid projectId, Guid dataloggerId, CancellationToken ct)
    {
        var d = await db.Dataloggers.AsNoTracking().SingleAsync(x => x.DataloggerId == dataloggerId, ct);
        if (d.Transport == Connections.Wecon && d.ConnectionConfig is { } cc && Guid.TryParse(Gateway.GatewayService.Str(cc.RootElement, "gatewayId"), out var gid))
            return await db.Gateways.Where(g => g.GatewayId == gid).Select(g => (Guid?)g.SourceIdentityId).SingleOrDefaultAsync(ct)
                ?? throw new SetupValidationException(["Gateway của datalogger không còn – sửa phương thức kết nối của datalogger."]);
        // Máy thu thập đã gán rõ cho datalogger (connectionConfig.sourceIdentityId) – còn hoạt động thì dùng đúng máy đó.
        if (d.ConnectionConfig is { } c2 && Guid.TryParse(Gateway.GatewayService.Str(c2.RootElement, "sourceIdentityId"), out var own)
            && await db.SourceIdentities.AnyAsync(s => s.SourceIdentityId == own && s.ProjectId == projectId && s.Status == "active", ct))
            return own;
        // Chưa gán máy: (1) cùng danh tính với các kênh khác của CHÍNH datalogger này (một datalogger – một máy); (2) danh tính chưa thuộc máy nào;
        // (3) tạo danh tính chờ. KHÔNG gắn vào máy đang đọc datalogger khác – máy đó sẽ nhận nhầm thiết bị (kiểm thử Rs485PathApiTests).
        // Gán máy sau (bước Truyền tin) → các kênh tự chuyển về đúng máy (RepointSignalsAsync).
        var chIds = await db.PhysicalChannels.Where(x => x.DataloggerId == dataloggerId).Select(x => (Guid?)x.ChannelId).ToListAsync(ct);
        var sibling = await (from mv in db.SourceMappingVersions join ss in db.SignalSources on mv.SignalSourceId equals ss.SignalSourceId
                             where chIds.Contains(mv.ChannelId) && mv.SupersededAt == null && ss.ProjectId == projectId
                             orderby mv.EffectiveFrom descending select (Guid?)ss.SourceIdentityId).FirstOrDefaultAsync(ct);
        if (sibling is { } sib && await db.SourceIdentities.AnyAsync(s => s.SourceIdentityId == sib && s.Status == "active", ct)) return sib;
        var gatewayIds = db.Gateways.Select(g => g.SourceIdentityId);
        var ids = await db.SourceIdentities.Where(s => s.ProjectId == projectId && s.Status == "active" && !gatewayIds.Contains(s.SourceIdentityId))
            .OrderByDescending(s => s.SourceIdentityId).Select(s => s.SourceIdentityId).ToListAsync(ct);
        var bound = await db.EdgeMachineIdentities.Select(x => x.SourceIdentityId).ToListAsync(ct);
        return ids.FirstOrDefault(i => !bound.Contains(i)) is { } free && free != Guid.Empty ? free : await PlaceholderIdentityAsync(projectId, ct);
    }

    /// <summary>Dự án chưa có máy thu thập: tạo danh tính chờ (không khóa nào khớp) – khi máy tự đăng ký được Gán, máy nhận đúng danh tính này.</summary>
    private async Task<Guid> PlaceholderIdentityAsync(Guid projectId, CancellationToken ct)
    {
        var s = new SourceIdentity { SourceIdentityId = Guid.CreateVersion7(), ProjectId = projectId, DisplayName = "Máy thu thập (chờ gán)", SecretHash = Unusable() };
        db.SourceIdentities.Add(s);
        await db.SaveChangesAsync(ct);
        return s.SourceIdentityId;
    }

    private Task<bool> SerialTakenAsync(string serial, CancellationToken ct)
    {
        var s = serial.ToUpperInvariant();
        return db.PhysicalSensors.AnyAsync(x => x.SerialNumber.ToUpper() == s, ct);
    }

    private async Task<bool> LoggerInProjectAsync(Guid projectId, Guid dataloggerId, DateTimeOffset now, CancellationToken ct) =>
        await (from a in db.StationDeviceAssignments
               join s in db.Stations on a.StationId equals s.StationId
               where a.DeviceKind == "DATALOGGER" && a.DeviceId == dataloggerId && s.ProjectId == projectId && a.SupersededAt == null
                     && a.EffectiveFrom <= now && (a.EffectiveTo == null || a.EffectiveTo > now)
               select a).AnyAsync(ct);

    private async Task<PhysicalChannel?> ProjectChannelAsync(Guid projectId, Guid channelId, DateTimeOffset now, CancellationToken ct)
    {
        var ch = await db.PhysicalChannels.AsNoTracking().SingleOrDefaultAsync(c => c.ChannelId == channelId, ct);
        return ch is not null && await LoggerInProjectAsync(projectId, ch.DataloggerId, now, ct) ? ch : null;
    }

    // ======================================================================= trạng thái hiện hành của một cảm biến (vị trí đo)
    /// <summary>Aux = dây phụ: không có công thức/kết quả riêng (Formula/Output là của tín hiệu chính đọc nó).</summary>
    private sealed record SignalState(string Code, Guid? ElementId, FormulaVersion Formula, Measurement Output, Measurement Primary, Measurement? Temperature,
        List<SourceMappingVersion> Maps, CalibrationVersion? Calibration, ZeroReadingVersion? Zero, ThresholdRule? Rule, bool Aux = false);
    private sealed record Current(Guid PointId, string Name, PhysicalSensor Sensor, InstallationVersion Installation, SensorTypeDef Type, QuantityChoice Quantity,
        string Method, string Unit, GeometryVersion? Geometry, List<SignalState> Signals);

    private async Task<Current> CurrentAsync(Guid projectId, Guid pointId, DateTimeOffset now, CancellationToken ct) =>
        await TryCurrentAsync(projectId, pointId, now, ct, tracking: true) ?? throw new SetupValidationException(["Không tìm thấy cảm biến đang lắp ở vị trí này."]);

    private async Task<Current?> TryCurrentAsync(Guid projectId, Guid pointId, DateTimeOffset now, CancellationToken ct, bool tracking = false)
    {
        IQueryable<T> Q<T>(DbSet<T> s) where T : class => tracking ? s : s.AsNoTracking();
        var point = await Q(db.MonitoringPoints).SingleOrDefaultAsync(p => p.PointId == pointId && p.ProjectId == projectId, ct);
        if (point is null) return null;
        var inst = await Q(db.InstallationVersions).Where(i => i.PointId == pointId && i.EffectiveFrom <= now && (i.EffectiveTo == null || i.EffectiveTo > now))
            .OrderByDescending(i => i.EffectiveFrom).FirstOrDefaultAsync(ct);
        if (inst is null) return null;
        var sensor = await Q(db.PhysicalSensors).SingleAsync(s => s.SensorId == inst.SensorId, ct);
        var type = SetupLibrary.Sensor(sensor.SensorTypeCode);
        if (type is null) return null; // cảm biến khai theo cách cũ – không quản lý ở màn hình này
        var formulas = await Q(db.Formulas).Where(f => f.SensorId == sensor.SensorId && f.Status == ApprovalStatuses.Approved && f.SupersededAt == null
            && f.EffectiveFrom <= now && (f.EffectiveTo == null || f.EffectiveTo > now)).ToListAsync(ct);
        if (formulas.Count == 0) return null;
        var elements = await Q(db.MeasurementElements).Where(e => e.SensorId == sensor.SensorId).ToDictionaryAsync(e => e.ElementId, e => e.ElementCode, ct);
        var geometry = await Q(db.GeometryVersions).Where(x => x.ObjectKind == "POINT" && x.ObjectId == pointId && x.Status == ApprovalStatuses.Approved && x.SupersededAt == null)
            .OrderByDescending(x => x.EffectiveFrom).FirstOrDefaultAsync(ct);
        var signals = new List<SignalState>();
        Measurement? anyOut = null;
        foreach (var f in formulas)
        {
            var output = await Q(db.Measurements).SingleAsync(m => m.MeasurementId == f.OutputMeasurementId, ct);
            anyOut ??= output;
            var primary = await Q(db.Measurements).SingleAsync(m => m.MeasurementId == f.FrequencyMeasurementId, ct);
            var temp = f.TemperatureMeasurementId is { } tid ? await Q(db.Measurements).SingleOrDefaultAsync(m => m.MeasurementId == tid, ct) : null;
            var mids = new List<Guid> { primary.MeasurementId }; if (temp is not null) mids.Add(temp.MeasurementId);
            var maps = await Q(db.SourceMappingVersions).Where(m => mids.Contains(m.MeasurementId) && m.SupersededAt == null && m.EffectiveFrom <= now
                && (m.EffectiveTo == null || m.EffectiveTo > now)).ToListAsync(ct);
            var cal = await Q(db.CalibrationVersions).Where(x => x.SensorId == sensor.SensorId && x.ElementId == f.ElementId && x.Status == ApprovalStatuses.Approved
                && x.SupersededAt == null).OrderByDescending(x => x.EffectiveFrom).FirstOrDefaultAsync(ct);
            var zero = await Q(db.ZeroReadings).Where(x => x.SensorId == sensor.SensorId && x.ElementId == f.ElementId && x.Status == ApprovalStatuses.Approved
                && x.SupersededAt == null).OrderByDescending(x => x.EffectiveFrom).FirstOrDefaultAsync(ct);
            var rule = await Q(db.ThresholdRules).Where(x => x.MeasurementId == output.MeasurementId && x.Status == AlarmRuleStatuses.Active && x.EffectiveTo == null)
                .OrderByDescending(x => x.Revision).FirstOrDefaultAsync(ct);
            var code = f.ElementId is { } eid && elements.TryGetValue(eid, out var ec) ? ec : "";
            signals.Add(new SignalState(code, f.ElementId, f, output, primary, temp, maps, cal, zero, rule));
        }
        // Dây phụ (đầu vào phụ của công thức gộp mà không có công thức riêng)
        var haveElems = signals.Select(s => s.ElementId).ToHashSet();
        foreach (var st in signals.ToList())
            foreach (var e in StoredExtras(st.Formula) ?? [])
            {
                if (!haveElems.Add(e.ElementId)) continue;
                var pm = await Q(db.Measurements).SingleAsync(m => m.MeasurementId == e.FrequencyMeasurementId, ct);
                var tm = e.TemperatureMeasurementId is { } etid ? await Q(db.Measurements).SingleOrDefaultAsync(m => m.MeasurementId == etid, ct) : null;
                var amids = new List<Guid> { pm.MeasurementId }; if (tm is not null) amids.Add(tm.MeasurementId);
                var amaps = await Q(db.SourceMappingVersions).Where(m => amids.Contains(m.MeasurementId) && m.SupersededAt == null && m.EffectiveFrom <= now
                    && (m.EffectiveTo == null || m.EffectiveTo > now)).ToListAsync(ct);
                var acal = await Q(db.CalibrationVersions).Where(x => x.SensorId == sensor.SensorId && x.ElementId == e.ElementId && x.Status == ApprovalStatuses.Approved
                    && x.SupersededAt == null).OrderByDescending(x => x.EffectiveFrom).FirstOrDefaultAsync(ct);
                var azero = await Q(db.ZeroReadings).Where(x => x.SensorId == sensor.SensorId && x.ElementId == e.ElementId && x.Status == ApprovalStatuses.Approved
                    && x.SupersededAt == null).OrderByDescending(x => x.EffectiveFrom).FirstOrDefaultAsync(ct);
                signals.Add(new SignalState(e.Code, e.ElementId, st.Formula, st.Output, pm, tm, amaps, acal, azero, null, Aux: true));
            }
        var unitQ = await (from qd in db.QuantityDefinitions.AsNoTracking() where qd.QuantityId == anyOut!.QuantityId select qd).SingleAsync(ct);
        var quantity = type.Quantities.FirstOrDefault(x => x.Dimension == unitQ.Dimension && x.Units.Contains(unitQ.CanonicalUnit)) ?? type.Quantities[0];
        var order = type.Signals.Select(s => s.Code).ToList();
        return new Current(pointId, point.Code, sensor, inst, type, quantity, formulas[0].Method, unitQ.CanonicalUnit, geometry,
            signals.OrderBy(s => order.IndexOf(s.Code)).ToList());
    }

    // ======================================================================= tiện ích
    private static string Label(SensorTypeDef t, string code) => t.Signals.FirstOrDefault(s => s.Code == code)?.LabelVi ?? code;
    private static string RawSuffix(string kind) => kind switch { SignalKinds.VibratingWire => "F", SignalKinds.Current => "I", SignalKinds.Thermistor => "T", _ => "U" };

    private static bool SameCoef(JsonDocument a, Dictionary<string, double> b)
    {
        var d = a.Deserialize<Dictionary<string, double>>() ?? [];
        return d.Count == b.Count && d.All(kv => b.TryGetValue(kv.Key, out var v) && v.Equals(kv.Value));
    }

    private static string Slug(string s)
    {
        var norm = s.Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder();
        foreach (var ch in norm)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            var x = ch is 'đ' or 'Đ' ? 'D' : char.ToUpperInvariant(ch);
            sb.Append(char.IsAsciiLetterOrDigit(x) ? x : '-');
        }
        var r = System.Text.RegularExpressions.Regex.Replace(sb.ToString(), "-+", "-").Trim('-');
        return r.Length == 0 ? "X" : r.Length > 30 ? r[..30] : r;
    }

    /// <summary>Giao dịch: dùng giao dịch đang mở của người gọi (lưu toàn bộ thiết lập dự án một lần – QĐ 26/11/2026), không có thì mở mới.</summary>
    private async Task<Tx> TxAsync(CancellationToken ct) =>
        db.Database.CurrentTransaction is not null ? new Tx(null) : new Tx(await db.Database.BeginTransactionAsync(ct));

    private sealed class Tx(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? own) : IAsyncDisposable
    {
        public Task CommitAsync(CancellationToken ct) => own?.CommitAsync(ct) ?? Task.CompletedTask;
        public ValueTask DisposeAsync() => own?.DisposeAsync() ?? ValueTask.CompletedTask;
    }

    /// <summary>Dải đo không bắt buộc; đã nhập thì đủ hai đầu và nhỏ nhất &lt; lớn nhất.</summary>
    private static string? RangeError(double? lo, double? hi) =>
        lo is null && hi is null ? null
        : lo is not { } a || hi is not { } b || !double.IsFinite(a) || !double.IsFinite(b) || a >= b ? "Dải đo: nhập đủ nhỏ nhất < lớn nhất (hoặc để trống cả hai)." : null;

    /// <summary>Serial tạm khi chưa có (QĐ 26/11/2026: serial cảm biến không bắt buộc, sửa sau).</summary>
    public const string AutoSerialPrefix = "CHUA-CO-";
    public static bool IsAutoSerial(string? s) => s?.StartsWith(AutoSerialPrefix, StringComparison.Ordinal) == true;
    public static string AutoSerial() => "CHUA-CO-" + Guid.CreateVersion7().ToString("N")[^10..].ToUpperInvariant();

    /// <summary>Lỗi do THIẾU số liệu hiệu chuẩn (được phép – QĐ 26/11/2026: hệ số nhập đủ hoặc bổ sung sau; thiếu thì chưa tính kỹ thuật).</summary>
    private static bool IsMissing(string e) => e.Contains("thiếu hệ số", StringComparison.OrdinalIgnoreCase) || e.Contains(" cần ", StringComparison.Ordinal)
        || e.Contains("không có hệ số", StringComparison.OrdinalIgnoreCase);

    private void Audit(string actor, string action, string kind, Guid id, Guid projectId, object detail) =>
        access.Audit(actor, action, kind, id, projectId, detail, "setup");
}
