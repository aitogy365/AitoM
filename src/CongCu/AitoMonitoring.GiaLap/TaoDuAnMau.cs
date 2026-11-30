using System.Globalization;
using System.Text.Json;

namespace AitoMonitoring.GiaLap;

/// <summary>
/// Tạo DỰ ÁN MẪU (chủ dự án duyệt 27/11/2026) qua API thiết lập một cửa, chạy từ máy quản trị (đăng nhập):
/// 7 Huasi DCT20S tự gửi TCP tới máy thu thập "GIA-LAP-DEMO" trên VPS, 100 cảm biến dây rung, đo 1 giờ/lần, HIỆU LỰC TỪ ngày bắt đầu lịch sử
/// (để 10 tháng số liệu cũ được ghép và tính); ngưỡng cho 40 PZ; phiếu bảo trì datalogger #3 ngày 8/7; tài khoản xem cho khách (chỉ dự án mẫu).
/// </summary>
public static class TaoDuAnMau
{
    /// <summary>30/11/2026 (QĐ Q7): bộ thử nghiệm Dam Safe thay dự án mẫu "đập 100 VW" (MAU-HO-SUOI-NGOC).</summary>
    public const string ProjectCode = "MAU-DAP-THAC-BAC";
    public const string ProjectName = "Đập bê tông Thác Bạc (bộ thử nghiệm Dam Safe)";
    public const string CustomerName = "Khách hàng mẫu";
    public const string ProjectFile = "du-an-mau.json";
    public const string MachineHost = "GIA-LAP-DEMO";
    public const int ListenPort = 5021;
    /// <summary>Ngày bắt đầu lịch sử mặc định: 01/11/2025 00:00 giờ Việt Nam (13 tháng – giới hạn "hiệu lực từ ngày" của máy chủ; đủ một chu kỳ năm cho HST).</summary>
    public static readonly DateTimeOffset DefaultStart = new(2025, 11, 1, 0, 0, 0, TimeSpan.FromHours(7));

    public static object Plan(string? machineId, DateTimeOffset effectiveFrom) => new
    {
        project = new
        {
            projectId = (Guid?)null, customerId = (Guid?)null, newCustomerName = CustomerName, name = ProjectName, code = ProjectCode, timezone = DemoModel.Zone,
            description = "BỘ THỬ NGHIỆM DAM SAFE: đập bê tông trọng lực (tên giả định), 49 kênh dây rung, đo mỗi giờ, 13 tháng lịch sử có dị thường cài sẵn. Số liệu do bộ giả lập tạo ra – không phải số liệu thật.",
            address = "Công trình giả định", latitude = DemoModel.Lat0, longitude = DemoModel.Lon0, measureIntervalSeconds = DemoModel.IntervalSeconds, effectiveFrom,
        },
        transfer = (object?)null, gateways = Array.Empty<object>(),
        dataloggers = Enumerable.Range(1, DemoModel.Loggers).Select(l => new
        {
            dataloggerId = (Guid?)null, profileCode = DemoModel.ProfileCode, serial = DemoModel.LoggerSerial(l),
            connection = new { kind = "COLLECTOR", gatewayKey = (string?)null, port = (string?)null, slaveId = (int?)null, baudRate = (int?)null, parity = (string?)null,
                stopBits = (int?)null, machineId, listenPort = ListenPort, clockTimezone = DemoModel.Zone },
            sensors = DemoModel.Sensors.Where(s => s.Signals[0].Logger == l).Select(s =>
            {
                var p = DemoModel.Places[s.Name];
                return new
                {
                    pointId = (Guid?)null, name = s.Name, serial = "MAU-" + s.Name, sensorType = s.SensorType, quantity = s.Quantity, unit = s.Unit, method = s.Method,
                    rangeMin = (double?)null, rangeMax = (double?)null, lat = Math.Round(p.Lat, 7), lon = Math.Round(p.Lon, 7), elevation = (double?)p.Elevation,
                    signals = s.Signals.Select(g => new
                    {
                        code = g.Code, channel = g.Channel.ToString(CultureInfo.InvariantCulture), coefficients = g.Coef, zeroR0 = g.R0, zeroT0 = g.R0 is null ? null : g.T0,
                        direction = g.Thresholds is null ? null : ">", yellow = g.Thresholds?.Y, orange = g.Thresholds?.O, red = g.Thresholds?.R,
                    }).ToList(),
                    transferParameter = (string?)null,
                };
            }).ToList(),
        }).ToList(),
    };

    /// <summary>
    /// xuat-du-an-mau: in GÓI NHẬP dự án mẫu (bản thiết lập + máy thu thập GIA-LAP-DEMO + phiếu bảo trì đã hoàn thành) ra màn hình, để lệnh máy chủ
    /// "AitoMonitoring.Api nhap-du-an -" lưu ngay trên VPS – không cần đăng nhập từ máy quản trị (chủ dự án yêu cầu 27/11/2026: mọi thứ tự chạy trên VPS).
    /// </summary>
    public static object Bundle(DateTimeOffset start)
    {
        var l0 = DemoModel.Local(start);
        var (lf, lt) = DemoModel.Scenario.Maintenance(l0.Month <= 7 ? l0.Year : l0.Year + 1);
        return new
        {
            plan = Plan(null, start),
            machineHostname = MachineHost,
            damSafe = DamSafe(),
            maintenance = new[]
            {
                new
                {
                    dataloggerSerial = DemoModel.LoggerSerial(DemoModel.MaintenanceLogger), category = "BAO_DUONG",
                    reason = "Bảo dưỡng định kỳ 6 tháng: vệ sinh hộp, kiểm tra pin và đầu nối cáp cảm biến",
                    from = new DateTimeOffset(lf, TimeSpan.FromHours(7)), to = new DateTimeOffset(lt, TimeSpan.FromHours(7)),
                    actions = "Tắt datalogger, vệ sinh hộp và đầu nối, thay pin dự phòng, kiểm tra 16 kênh bằng máy đọc cầm tay. Không đo 3 mốc 08, 09, 10 giờ.",
                    result = "Đạt – các kênh đọc ổn định, sai khác với máy đọc cầm tay < 0,5 Hz.", assignee = "Tổ quan trắc",
                },
            },
        };
    }

    /// <summary>
    /// Hồ sơ Dam Safe của bộ thử nghiệm: hồ sơ đập + cấu hình (cảm biến theo TÊN, đổi sang phép đo khi nhập). Thông số sức kháng, hiệu quả thoát nước,
    /// hệ số yêu cầu là GIẢ ĐỊNH CHO BỘ THỬ NGHIỆM (ghi rõ trong nguồn) – công trình thật phải nhập theo hồ sơ thiết kế của chính đập (QĐ Q9).
    /// </summary>
    public static object DamSafe()
    {
        const string src = "GIẢ ĐỊNH cho bộ thử nghiệm – không phải số liệu thiết kế";
        var inst = new List<object>
        {
            new { sensor = "MN-TL", role = "RESERVOIR_UP" }, new { sensor = "MN-HL", role = "RESERVOIR_DOWN" }, new { sensor = "NK-KK", role = "AIR_TEMP" },
        };
        foreach (var s in DemoModel.Sensors)
        {
            var p = DemoModel.Places[s.Name];
            switch (p.Zone)
            {
                case "DISP": inst.Add(new { sensor = s.Name, role = "DISPLACEMENT", section = p.Section, x = p.X, y = p.Y, component = "X" }); break;
                case "BASE": inst.Add(new { sensor = s.Name, role = "PIEZOMETER", section = p.Section, zone = "NEN-" + p.Section, tipElevation = p.Elevation, x = p.X, y = p.Y }); break;
                case "DRAIN": inst.Add(new { sensor = s.Name, role = "DRAIN_PIEZOMETER", section = p.Section, zone = "NEN-" + p.Section, tipElevation = p.Elevation, x = p.X, y = p.Y }); break;
                case "DEEP": inst.Add(new { sensor = s.Name, role = "PIEZOMETER", section = p.Section, zone = "NEN-SAU", tipElevation = p.Elevation, x = p.X }); break;
                case "WEIR": inst.Add(new { sensor = s.Name, role = "SEEPAGE_FLOW", section = p.Section }); break;
                case "CONC": inst.Add(new { sensor = s.Name, role = "CONCRETE_TEMP", section = p.Section, x = p.X, y = p.Y }); break;
                case "STRAIN": inst.Add(new { sensor = s.Name, role = "STRAIN", section = p.Section, zone = "BT1", x = p.X, y = p.Y, paired = "NS-1" }); break;
                case "NOSTRESS": inst.Add(new { sensor = s.Name, role = "NO_STRESS", section = p.Section, zone = "BT1", x = p.X, y = p.Y }); break;
                case "JOINT": inst.Add(new { sensor = s.Name, role = "JOINT", section = p.Section, x = p.X, y = p.Y, paired = "NK-A5" }); break;
            }
        }
        object Case(string code, string name, string kind, double? hu, double? hd, bool cur, double? e, double kh, double? fs) =>
            new { code, name, kind, headUp = hu, headDown = hd, useCurrentLevels = cur, drainEfficiencyOverride = e, kh, siltHeight = cur ? 0.0 : 5.0, requiredSlidingFs = fs, source = src };
        object Section(string code, string name) => new
        {
            code, name, polygon = DemoModel.SectionPolygon, baseElevation = DemoModel.BaseEl, concreteUnitWeight = 24.0, cohesionKpa = 300.0, frictionDeg = 45.0, strengthSource = src,
            drainX = DemoModel.DrainX, drainEfficiency = 0.6, siltEquivalentFluid = 0.0,
            loadCases = new[]
            {
                Case("HT", "Mực nước hiện tại", "USUAL", null, null, true, null, 0, 3.0),
                Case("MNDBT", "Mực nước dâng bình thường 160 m", "USUAL", 60, 5, false, null, 0, 3.0),
                Case("LU", "Lũ kiểm tra 164 m", "UNUSUAL", 64, 8, false, null, 0, 2.0),
                Case("MATTN", "Mất thoát nước (E = 0)", "UNUSUAL", 60, 5, false, 0, 0, 2.0),
                Case("DD", "Động đất giả tĩnh kh = 0,1", "EXTREME", 60, 5, false, null, 0.1, 1.3),
            },
            conductivity = 2.5, heatCapacity = 2.3e6, eGpa = 25.0, poisson = 0.2, alphaPerC = 1e-5, waterHtc = 500.0, airHtc = 15.0, foundationTemp = 21.0, meshSize = 3.0,
        };
        return new
        {
            name = "Đập Thác Bạc (giả định)", kind = "DAM_GRAVITY", verticalDatum = "Hòn Dấu – VN-2000 (giả định)",
            config = new
            {
                damType = "DAM_GRAVITY", crestElevation = DemoModel.CrestEl, normalWaterLevel = 160.0, instruments = inst,
                sections = new[] { Section("A", "Mặt cắt A – khối tràn K0+080"), Section("B", "Mặt cắt B – khối không tràn K0+160") },
                materials = new[] { new { zone = "BT1", eGpa = 25.0, poisson = 0.2, alphaPerC = 1e-5, creepCoefficient = (double?)1.5, source = src } },
                responses = new[]
                {
                    new { mechanism = "*", actionVi = "Kiểm tra thiết bị và hiện trường tại vị trí; đo đối chứng bằng máy đọc cầm tay; báo ngay kỹ sư trực theo kế hoạch ứng phó (bộ thử nghiệm).", responsible = "Kỹ sư trực ca", dueMinutes = 60 },
                    new { mechanism = "DRAINAGE_DEGRADATION", actionVi = "Kiểm tra giếng giảm áp hành lang mặt cắt B: tắc, bùn lắng, lưu lượng chảy ra; ghi ảnh và báo kỹ sư trực.", responsible = "Tổ vận hành hành lang", dueMinutes = 120 },
                    new { mechanism = "INTERNAL_EROSION", actionVi = "Quan sát ngay vị trí thấm: màu nước, vật liệu cuốn theo; chụp ảnh có thước; giữ khoảng cách an toàn; báo lãnh đạo ca.", responsible = "Lãnh đạo ca trực", dueMinutes = 15 },
                },
                staleHours = 6.0, analysisEveryHours = 6.0, defaultDueMinutes = 60, defaultResponsible = "Kỹ sư trực ca",
                standardReferences = new[] { "TCVN 9137:2012 Công trình thủy lợi – Thiết kế đập bê tông và bê tông cốt thép", "QCVN 04-05:2022/BNNPTNT",
                    "USACE EM 1110-2-2100 (2005) Stability Analysis of Concrete Structures", "FERC Engineering Guidelines, Chapter 3 – Gravity Dams" },
            },
        };
    }

    public static int Export(Options o)
    {
        Console.Out.Write(JsonSerializer.Serialize(Bundle(o.DemoStart ?? DefaultStart)));
        return 0;
    }

    public static async Task<int> RunAsync(Options o, CancellationToken ct)
    {
        var start = o.DemoStart ?? DefaultStart;
        using var api = new PlatformApi(o.Server);
        await api.LoginAsync(ct);

        var projects = await api.GetAsync("/api/v1/projects", ct);
        if (projects.EnumerateArray().FirstOrDefault(p => p.GetProperty("code").GetString() == ProjectCode) is { ValueKind: JsonValueKind.Object } old)
        {
            Console.WriteLine($"Dự án {ProjectCode} đã có (projectId {old.GetProperty("projectId").GetString()}). Muốn tạo lại: đưa dự án cũ vào Thùng rác trên website, " +
                "xóa trạng thái bộ giả lập trên VPS (xem HUONG-DAN.md) rồi chạy lại.");
            return 2;
        }
        var machines = await api.GetAsync($"/api/v1/projects/{Guid.Empty}/collector-machines", ct);
        var mine = machines.EnumerateArray().Where(m => !m.GetProperty("assigned").GetBoolean()
            && string.Equals(m.GetProperty("hostname").GetString(), MachineHost, StringComparison.OrdinalIgnoreCase)).ToList();
        if (mine.Count == 0)
        {
            Console.WriteLine($"Chưa thấy máy thu thập \"{MachineHost}\" CHƯA GÁN dự án nào. Bộ giả lập trên VPS chưa chạy (xem HUONG-DAN.md – Dự án mẫu).");
            return 2;
        }
        var machineId = mine[0].GetProperty("machineId").GetString()!;
        var r = await api.PostAsync("/api/v1/project-plan", Plan(machineId, start), ct);
        var pid = r.GetProperty("projectId").GetString()!;
        Console.WriteLine($"Đã tạo dự án {ProjectName}: {DemoModel.Loggers} DCT20S, {DemoModel.Sensors.Count} cảm biến, hiệu lực từ {DemoModel.Local(start):dd/MM/yyyy}.");
        Directory.CreateDirectory(o.Dir);
        await File.WriteAllTextAsync(Path.Combine(o.Dir, ProjectFile), JsonSerializer.Serialize(new { projectId = pid, code = ProjectCode, server = o.Server.ToString(), machineId, start }), ct);

        // Phiếu bảo trì đã hoàn thành: datalogger #3, 8/7 08:00–11:00 (khớp 3 giờ không đo trong số liệu)
        try { await MaintenanceAsync(api, pid, start, ct); }
        catch (InvalidOperationException e) { Console.WriteLine("Chưa tạo được phiếu bảo trì mẫu (tạo tay trên website nếu cần): " + e.Message); }

        // Tài khoản xem cho khách: chỉ xem dự án mẫu
        if (!string.IsNullOrWhiteSpace(o.ViewerEmail))
            try { await ViewerAsync(api, pid, o.ViewerEmail, ct); }
            catch (InvalidOperationException e) { Console.WriteLine("Chưa tạo được tài khoản xem (tạo tay ở Cài đặt › Hệ thống): " + e.Message); }
        Console.WriteLine("Máy thu thập trên VPS nhận cấu hình trong vòng 30 giây rồi bộ giả lập bắt đầu gửi 13 tháng lịch sử (vài giờ tùy --toc-do), sau đó đo mỗi giờ tròn.");
        return 0;
    }

    private static async Task MaintenanceAsync(PlatformApi api, string pid, DateTimeOffset start, CancellationToken ct)
    {
        var setup = await api.GetAsync($"/api/v1/projects/{pid}/setup", ct);
        var logger = setup.EnumerateArray().Single(x => x.GetProperty("serial").GetString() == DemoModel.LoggerSerial(DemoModel.MaintenanceLogger));
        var year = DemoModel.Local(start).Month <= 7 ? DemoModel.Local(start).Year : DemoModel.Local(start).Year + 1;
        var (lf, lt) = DemoModel.Scenario.Maintenance(year);
        var from = new DateTimeOffset(lf, TimeSpan.FromHours(7)); var to = new DateTimeOffset(lt, TimeSpan.FromHours(7));
        var w = await api.PostAsync($"/api/v1/projects/{pid}/maintenance/work-orders", new
        {
            targetKind = "DATALOGGER", targetId = logger.GetProperty("dataloggerId").GetString(), targetLabel = (string?)null, category = "BAO_DUONG", priority = "TRUNG_BINH",
            reason = "Bảo dưỡng định kỳ 6 tháng: vệ sinh hộp, kiểm tra pin và đầu nối cáp cảm biến", dueAt = from, assignee = "Tổ quan trắc",
            sourceKind = (string?)null, sourceId = (Guid?)null, idempotencyKey = "MAU-BAO-TRI-DCT3",
        }, ct);
        var id = w.GetProperty("workOrderId").GetString();
        w = await PutAsync(api, $"/api/v1/maintenance/work-orders/{id}", new
        {
            expectedVersion = w.GetProperty("version").GetInt32(), priority = (string?)null, reason = (string?)null, dueAt = (DateTimeOffset?)null, assignee = (string?)null,
            actualFrom = from, actualTo = to, actions = "Tắt datalogger, vệ sinh hộp và đầu nối, thay pin dự phòng, kiểm tra 16 kênh bằng máy đọc cầm tay.",
            result = "Đạt – các kênh đọc ổn định, sai khác với máy đọc cầm tay < 0,5 Hz.", before = (object?)null, after = (object?)null, checklist = (object?)null,
            impact = new { suspectFrom = (DateTimeOffset?)null, suspectTo = (DateTimeOffset?)null, downtimeFrom = from, downtimeTo = to, scope = "Datalogger #3 – 16 kênh",
                zeroBaselineCalibration = (string?)null, needRecalculation = false, notes = "Không đo 3 mốc 08, 09, 10 giờ." },
            returnToService = new { outcome = "DU_DIEU_KIEN", restrictions = (string?)null, checks = new[] { "Đọc thử 16 kênh", "Kiểm tra giờ thiết bị" }, assessor = "Tổ quan trắc", assessedAt = to },
            firmwareBefore = (string?)null, firmwareAfter = (string?)null, editReason = (string?)null,
        }, ct);
        await api.PostAsync($"/api/v1/maintenance/work-orders/{id}/transition", new { expectedVersion = w.GetProperty("version").GetInt32(), to = "HOAN_THANH", reason = (string?)null }, ct);
        Console.WriteLine($"Đã tạo phiếu bảo trì hoàn thành: {DemoModel.LoggerName(DemoModel.MaintenanceLogger)} ngày {lf:dd/MM/yyyy} {lf:HH:mm}–{lt:HH:mm}.");
    }

    private static async Task ViewerAsync(PlatformApi api, string pid, string email, CancellationToken ct)
    {
        var project = (await api.GetAsync("/api/v1/projects", ct)).EnumerateArray().Single(p => p.GetProperty("projectId").GetString() == pid);
        var account = await api.PostAsync("/api/v1/accounts", new
        {
            email, displayName = "Khách xem dự án mẫu", role = "CUSTOMER_VIEWER", customerId = project.GetProperty("customerId").GetString(), preferredLanguage = "vi",
        }, ct);
        await api.PostAsync("/api/v1/project-grants", new { accountId = account.GetProperty("accountId").GetString(), projectId = pid, reason = "Tài khoản xem dự án mẫu cho khách hàng" }, ct);
        Console.WriteLine($"Đã tạo tài khoản xem cho khách: {email} – mật khẩu tạm (CHỈ HIỆN MỘT LẦN, ghi lại ngay): {account.GetProperty("temporaryPassword").GetString()}");
    }

    private static Task<JsonElement> PutAsync(PlatformApi api, string url, object body, CancellationToken ct) => api.SendAsync(HttpMethod.Put, url, body, ct);
}
