using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using ACadSharp;
using ACadSharp.Types.Units;
using AitoMonitoring.Domain.GeoConvert;

namespace AitoMonitoring.Infrastructure.GeoConvert;

/// <summary>Mục cần xác nhận / chặn trước khi chạy (FR-004, UX-002).</summary>
public sealed record GcCheck(string Code, string Message, bool Blocking, string? FileId = null, string? Fix = null);

/// <summary>Tệp kết quả (ICD resultAssets).</summary>
public sealed record GcAsset(string AssetId, string Name, string Format, long Size, string Sha256, string Kind, string? SourceFileId);

/// <summary>Phép biến đổi đã dựng cho một tác vụ.</summary>
public sealed class GcTransform
{
    public required string Mode { get; init; }
    public Similarity2D? Planar { get; init; }
    public CrsOperation? Op { get; init; }
    public CrsDefinition? Source { get; init; }
    public CrsDefinition? Target { get; init; }
    public DatumOperation? Datum { get; init; }
    public PlanarFit.Result? Fit { get; init; }
    /// <summary>Đích → WGS84 lon/lat (để xuất KML và cột kinh/vĩ độ).</summary>
    public CrsOperation? TargetToWgs { get; init; }
    public CrsOperation? SourceToWgs { get; init; }
    public IPlaneTransform Plane => Planar is not null ? Planar : new CrsPlaneTransform(Op!);
    public string Describe => Planar?.Describe ?? Op!.Description;
}

/// <summary>
/// Bộ xử lý AitoGeoConvert: kiểm tra tệp (kiểm kê, xem trước, gợi ý hệ tọa độ – KHÔNG tự gán), đánh giá các mục phải xác nhận, chạy chuyển đổi từng tệp,
/// xác minh đầu ra (đọc lại DWG, KML hợp lệ, đối chiếu PROJ, điểm kiểm tra độc lập), lập báo cáo JSON + HTML, đóng gói ZIP giữ cấu trúc thư mục.
/// </summary>
public sealed class GcProcessor(GcCatalog? catalog, GcStorage storage)
{
    public static readonly JsonSerializerOptions J = new(JsonSerializerDefaults.Web) { WriteIndented = false, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    public static readonly double[] ValidRegion = [97.0, 5.0, 118.5, 24.0];

    // ================================================================== 1. KIỂM TRA TỆP
    public JsonObject Inspect(Guid projectId, Guid fileId, string format, string path, TableIn? table)
    {
        var meta = new JsonObject { ["inspect"] = "DONE", ["format"] = format, ["inspectedAt"] = DateTimeOffset.UtcNow.ToString("O") };
        var hints = new JsonArray(); var warnings = new JsonArray();
        var dir = storage.InspectDir(projectId, fileId); Directory.CreateDirectory(dir);
        if (GcFormats.IsCad(format))
        {
            var (doc, pe, po, notes) = CadIO.Read(path, format == "dxf");
            var inv = CadIO.Inspect(doc, pe, po);
            meta["inventory"] = JsonSerializer.SerializeToNode(inv, J);
            foreach (var w in inv.Warnings) warnings.Add(w);
            foreach (var n in notes.Take(10)) warnings.Add("Thư viện đọc DWG báo: " + n);
            var unit = CadIO.UnitToMetre(doc.Header.InsUnits);
            meta["unitToMetre"] = unit;
            meta["bbox"] = inv.Bbox is null ? null : new JsonArray(inv.Bbox.Select(v => (JsonNode)v).ToArray());
            if (inv.Bbox is { } bb) foreach (var h in CrsHints(bb, unit ?? 1)) hints.Add(h);
            hints.Add("Bản vẽ DWG không lưu định nghĩa hệ tọa độ được xác minh – hãy chọn hệ nguồn theo hồ sơ; hệ thống không tự đoán (FR-004).");
            var feats = CadToFeatures.Extract(doc, Math.Max(1e-9, Diag(inv.Bbox) / 4000), new CadToFeatures.Options(), new FeatureStats());
            WritePreview(Path.Combine(dir, "preview.json"), feats, "drawing");
        }
        else if (GcFormats.IsKml(format))
        {
            var st = new FeatureStats();
            List<GcFeature> f;
            using (var s = File.OpenRead(path)) f = format == "kmz" ? KmlIO.ReadKmz(s, st, new ZipLimits()) : KmlIO.Read(s, st);
            var all = f.SelectMany(x => x.Coords.Concat(x.Holes.SelectMany(h => h))).ToList();
            meta["placemarks"] = f.Count;
            meta["kinds"] = JsonSerializer.SerializeToNode(st.Converted, J);
            meta["notRepresentable"] = JsonSerializer.SerializeToNode(st.NotRepresentable, J);
            meta["layers"] = new JsonArray(f.Select(x => x.Layer).Distinct().Take(200).Select(x => (JsonNode)x!).ToArray());
            if (all.Count > 0) meta["bbox"] = new JsonArray(all.Min(c => c.X), all.Min(c => c.Y), all.Max(c => c.X), all.Max(c => c.Y));
            meta["hasZ"] = all.Any(c => c.Z is not null && c.Z != 0);
            hints.Add("KML/KMZ theo chuẩn OGC luôn dùng kinh độ, vĩ độ WGS 84 (EPSG:4326) – nguồn tin cậy: đặc tả KML 2.2.");
            foreach (var i in st.Issues.Take(20)) warnings.Add(i.Message);
            WritePreview(Path.Combine(dir, "preview.json"), f, "lonlat");
        }
        else
        {
            var o = ToTableOptions(table);
            var t = TableIO.Read(path, format, o, new ZipLimits());
            meta["table"] = new JsonObject
            {
                ["header"] = new JsonArray(t.Header.Select(h => (JsonNode)h!).ToArray()),
                ["sample"] = new JsonArray(t.Rows.Take(15).Select(r => (JsonNode)new JsonArray(r.Select(c => (JsonNode)c!).ToArray())).ToArray()),
                ["rows"] = t.Rows.Count, ["delimiter"] = t.Delimiter, ["encoding"] = t.Encoding,
                ["sheets"] = new JsonArray(t.Sheets.Select(s => (JsonNode)s!).ToArray()),
            };
            hints.Add("Bảng tọa độ không mang thông tin hệ tọa độ – chọn hệ nguồn và đúng cột Đông (E) / Bắc (N). Hồ sơ Việt Nam ghi X là Bắc, Y là Đông.");
            var (pts, _) = TablePoints(t, o);
            if (pts.Count > 0)
            {
                var bb = new[] { pts.Min(p => p.X), pts.Min(p => p.Y), pts.Max(p => p.X), pts.Max(p => p.Y) };
                meta["bbox"] = new JsonArray(bb.Select(v => (JsonNode)v).ToArray());
                foreach (var h in CrsHints(bb, 1)) hints.Add(h);
                WritePreview(Path.Combine(dir, "preview.json"), pts.Select(p => new GcFeature { Kind = "Point", Layer = "Bảng", Name = p.Id, Coords = [(p.X, p.Y, p.Z)] }).ToList(), "table");
            }
        }
        meta["crsHints"] = hints; meta["warnings"] = warnings;
        return meta;
    }

    private static double Diag(double[]? bb) => bb is null ? 1 : Math.Sqrt(Math.Pow(bb[2] - bb[0], 2) + Math.Pow(bb[3] - bb[1], 2));

    /// <summary>Gợi ý (không gán) theo khung tọa độ – chỉ là dấu hiệu, người dùng quyết định (UX-002).</summary>
    private static IEnumerable<string> CrsHints(double[] bb, double unitToMetre)
    {
        double e = (bb[0] + bb[2]) / 2 * unitToMetre, n = (bb[1] + bb[3]) / 2 * unitToMetre;
        if (Math.Abs(e) <= 180 && Math.Abs(n) <= 90 && bb[0] >= 97 && bb[2] <= 118.5 && bb[1] >= 5 && bb[3] <= 24)
            yield return "Tọa độ nằm trong khoảng kinh độ/vĩ độ Việt Nam – có thể là hệ địa lý (độ). Cần xác nhận theo hồ sơ.";
        else if (e is > 100_000 and < 900_000 && n is > 900_000 and < 2_700_000)
            yield return FormattableString.Invariant($"Khung tọa độ (E ≈ {e:0}, N ≈ {n:0} m) phù hợp hệ phẳng Transverse Mercator khu vực Việt Nam (VN-2000 TM-3/UTM hoặc WGS 84 UTM). Không đủ để xác định kinh tuyến trục.");
        else if (n is > 100_000 and < 900_000 && e is > 900_000 and < 2_700_000)
            yield return "Giá trị cột Đông lớn hơn cột Bắc – nghi ĐẢO TRỤC (hồ sơ VN ghi X là Bắc). Kiểm tra lại cột/thứ tự trục.";
        else yield return "Khung tọa độ là hệ địa phương/giả định (không giống hệ quốc gia) – dùng chế độ dời–xoay theo cặp điểm hoặc tham số đã biết.";
    }

    /// <summary>Dữ liệu xem trước nhẹ (UX-003): đơn giản hóa Douglas–Peucker theo khung, tối đa 60 000 đỉnh; không gửi toàn bộ bản vẽ.</summary>
    public static void WritePreview(string path, List<GcFeature> feats, string space)
    {
        var all = feats.SelectMany(f => f.Coords).ToList();
        if (all.Count == 0) { File.WriteAllText(path, "{\"space\":\"" + space + "\",\"features\":[]}"); return; }
        double minX = all.Min(c => c.X), minY = all.Min(c => c.Y), maxX = all.Max(c => c.X), maxY = all.Max(c => c.Y);
        var tol = Math.Max(maxX - minX, maxY - minY) / 1500;
        var layers = feats.Select(f => f.Layer).Distinct().ToList();
        var outF = new JsonArray(); int budget = 60_000, dropped = 0;
        foreach (var f in feats)
        {
            var pts = f.Kind == "Point" ? f.Coords : Simplify(f.Coords, tol);
            if (budget - pts.Count < 0) { dropped++; continue; }
            budget -= pts.Count;
            var arr = new JsonArray();
            foreach (var p in pts) { arr.Add(Math.Round(p.X, 6)); arr.Add(Math.Round(p.Y, 6)); }
            outF.Add(new JsonObject { ["l"] = layers.IndexOf(f.Layer), ["k"] = f.Kind[0].ToString(), ["c"] = arr, ["n"] = f.Name is { Length: > 0 } nm ? (nm.Length > 40 ? nm[..40] : nm) : null });
        }
        var o = new JsonObject
        {
            ["space"] = space, ["bbox"] = new JsonArray(minX, minY, maxX, maxY), ["layers"] = new JsonArray(layers.Select(l => (JsonNode)l!).ToArray()),
            ["features"] = outF, ["total"] = feats.Count, ["dropped"] = dropped,
        };
        File.WriteAllText(path, o.ToJsonString(J));
    }

    private static List<(double X, double Y, double? Z)> Simplify(List<(double X, double Y, double? Z)> p, double tol)
    {
        if (p.Count <= 2) return p;
        var keep = new bool[p.Count]; keep[0] = keep[^1] = true;
        var st = new Stack<(int, int)>(); st.Push((0, p.Count - 1));
        while (st.Count > 0)
        {
            var (a, b) = st.Pop(); double md = 0; int mi = -1;
            for (int i = a + 1; i < b; i++)
            {
                double dx = p[b].X - p[a].X, dy = p[b].Y - p[a].Y, L = Math.Sqrt(dx * dx + dy * dy);
                double d = L < 1e-12 ? Math.Sqrt(Math.Pow(p[i].X - p[a].X, 2) + Math.Pow(p[i].Y - p[a].Y, 2)) : Math.Abs(dy * p[i].X - dx * p[i].Y + p[b].X * p[a].Y - p[b].Y * p[a].X) / L;
                if (d > md) { md = d; mi = i; }
            }
            if (mi > 0 && md > tol) { keep[mi] = true; st.Push((a, mi)); st.Push((mi, b)); }
        }
        return p.Where((_, i) => keep[i]).ToList();
    }

    // ================================================================== 2. DỰNG PHÉP BIẾN ĐỔI + ĐÁNH GIÁ XÁC NHẬN
    public async Task<(GcTransform? T, List<GcCheck> Checks)> BuildAsync(GcSpecIn s, CancellationToken ct)
    {
        var checks = new List<GcCheck>();
        CrsDefinition? src = null, dst = null; DatumOperation? dop = null;
        if (s.SourceCrs is not null) { var r = await catalog!.ResolveAsync(s.SourceCrs, s.CustomSource, ct); src = r.Crs; if (r.Crs is null) checks.Add(new(r.Code!, "Hệ nguồn: " + r.Message, true)); }
        if (s.TargetCrs is not null) { var r = await catalog!.ResolveAsync(s.TargetCrs, s.CustomTarget, ct); dst = r.Crs; if (r.Crs is null) checks.Add(new(r.Code!, "Hệ đích: " + r.Message, true)); }
        foreach (var c in new[] { src, dst })
            if (c?.VerifiedStatus == CrsVerified.UserDeclared)
                checks.Add(new(GcErrors.CrsParameterUnverified, $"{c.Name}: tham số phép chiếu do người dùng khai, chưa được kiểm chứng. Xác nhận đúng kinh tuyến trục, hệ số tỷ lệ, false easting/northing theo hồ sơ.", false,
                    Fix: "Đối chiếu kinh tuyến trục của tỉnh/công trình trong hồ sơ trắc địa."));
        // phép chuyển datum: chọn rõ ràng khi có nhiều phép (VN-2000: toàn quốc / ĐBSCL)
        var datumName = src?.Datum == "VN-2000" || dst?.Datum == "VN-2000" ? "VN-2000" : src?.Datum ?? dst?.Datum;
        if (datumName is not null && DatumOperations.ForDatum(datumName).Count > 0)
        {
            var ops = DatumOperations.ForDatum(datumName);
            dop = (s.DatumOperation is null ? null : ops.FirstOrDefault(o => o.Id == s.DatumOperation)) ?? ops.First(o => o.Default);
            if (s.DatumOperation is not null && ops.All(o => o.Id != s.DatumOperation)) checks.Add(new(GcErrors.CrsParameterUnverified, $"Phép chuyển datum {s.DatumOperation} không áp dụng cho {datumName}", true));
            if (src is not null && src.Datum == datumName) src = DatumOperations.WithOperation(src, dop.Id);
            if (dst is not null && dst.Datum == datumName) dst = DatumOperations.WithOperation(dst, dop.Id);
        }
        Similarity2D? planar = null; PlanarFit.Result? fit = null; CrsOperation? op = null;
        if (s.Mode is GcModes.Rigid2D or GcModes.Similarity2D)
        {
            if (s.FitFromPoints)
            {
                var cp = (s.ControlPoints ?? []).Select(p => new ControlPair(p.Id, p.X, p.Y, p.Xt, p.Yt)).ToList();
                var kp = (s.CheckPoints ?? []).Select(p => new ControlPair(p.Id, p.X, p.Y, p.Xt, p.Yt)).ToList();
                var (r, err) = PlanarFit.Fit(cp, kp, s.Mode == GcModes.Similarity2D);
                if (r is null) checks.Add(new("FIT_FAILED", err!, true));
                else
                {
                    fit = r; planar = r.Transform;
                    if (kp.Count == 0) checks.Add(new("CHECK_POINTS_REQUIRED", "Tham số xác định từ cặp điểm phải có ít nhất 1 điểm kiểm tra ĐỘC LẬP (không tham gia xác định tham số – CRS-006).", true,
                        Fix: "Thêm điểm kiểm tra ở bảng 'Điểm kiểm tra'."));
                }
            }
            else
            {
                try { planar = new Similarity2D(s.OriginX, s.OriginY, s.TranslateX, s.TranslateY, s.RotationDegrees, s.RotationConvention, s.Mode == GcModes.Similarity2D ? s.Scale : 1); }
                catch (ArgumentException ex) { checks.Add(new("INVALID_PARAMETER", ex.Message, true)); }
            }
            if (s.Mode == GcModes.Rigid2D && s.Scale != 1 && !s.FitFromPoints) checks.Add(new("INVALID_PARAMETER", "Phép cứng (RIGID_2D) có tỷ lệ = 1 – dùng SIMILARITY_2D để có tỷ lệ.", true));
        }
        else if (s.Mode == GcModes.CrsOperation)
        {
            if (src is null && !checks.Any(c => c.Blocking)) checks.Add(new(GcErrors.CrsUndefined, "Chưa chọn hệ tọa độ nguồn – không tự đoán (FR-004).", true));
            if (dst is null && !checks.Any(c => c.Blocking)) checks.Add(new(GcErrors.CrsUndefined, "Chưa chọn hệ tọa độ đích.", true));
            if (src is not null && dst is not null)
            {
                var r = CrsOperation.Create(src, dst);
                if (r.Op is null) checks.Add(new(r.Code!, r.Message!, true)); else op = r.Op;
            }
        }
        else checks.Add(new("INVALID_PARAMETER", $"Chế độ {s.Mode} không hợp lệ", true));
        if (s.GeometryToleranceM is <= 0 or > 10) checks.Add(new("INVALID_PARAMETER", "Dung sai hình học phải trong (0; 10] m", true));
        if (s.KmlAltitudeMode == "absolute" && string.IsNullOrWhiteSpace(s.VerticalDatum))
            checks.Add(new(GcErrors.VerticalDatumUnknown, "KML cao độ tuyệt đối cần khai hệ cao độ (vd. Hòn Dấu – VN-2000) – hệ thống không tự đổi cao độ (CRS-007).", true));
        if (checks.Any(c => c.Blocking)) return (null, checks);
        CrsOperation? toWgs = null, srcToWgs = null;
        if (catalog is not null && (src is not null || dst is not null))
        {
            var wgs = (await catalog.ResolveAsync("EPSG:4326", null, ct)).Crs!;
            if (dst is not null) toWgs = CrsOperation.Create(dst, wgs).Op;
            if (src is not null) srcToWgs = CrsOperation.Create(src, wgs).Op;
        }
        return (new GcTransform { Mode = s.Mode, Planar = planar, Op = op, Source = src, Target = dst, Datum = dop, Fit = fit, TargetToWgs = toWgs, SourceToWgs = srcToWgs }, checks);
    }

    /// <summary>Các mục phải xác nhận theo từng tệp (đã kiểm tra): đơn vị, vùng phép datum, ngoài vùng hợp lệ / đảo trục, proxy, XREF, đầu ra không hợp lệ.</summary>
    public List<GcCheck> EvaluateFile(GcSpecIn s, GcTransform t, string fileId, string format, JsonObject meta)
    {
        var checks = new List<GcCheck>();
        foreach (var o in s.Outputs)
            if (!GcFormats.AllowedOutputs(format).Contains(o)) checks.Add(new("OUTPUT_NOT_SUPPORTED", $"Không chuyển {format.ToUpperInvariant()} → {o.ToUpperInvariant()}", true, fileId));
        var needsWgs = s.Outputs.Any(GcFormats.IsKml) || s.AddLonLat;
        if (GcFormats.IsKml(format) && t.Mode != GcModes.CrsOperation) checks.Add(new(GcErrors.CrsUndefined, "KML/KMZ → DWG/bảng cần chế độ chuyển hệ tọa độ (nguồn WGS 84 → hệ phẳng đích).", true, fileId));
        if (GcFormats.IsKml(format) && t.Source is not null && !(t.Source.Geographic && t.Source.IsWgs84Datum)) checks.Add(new(GcErrors.CrsUndefined, "Nguồn KML phải là WGS 84 (EPSG:4326).", true, fileId));
        if (needsWgs && t.TargetToWgs is null && !(GcFormats.IsKml(format)))
            checks.Add(new(GcErrors.CrsUndefined, "Xuất KML/KMZ hoặc cột kinh/vĩ độ cần hệ tọa độ đích xác định (chọn 'Hệ của tọa độ kết quả').", true, fileId));
        double? unit = null;
        if (GcFormats.IsCad(format))
        {
            unit = s.DrawingUnit == "auto" ? meta["unitToMetre"]?.GetValue<double?>() : GcFormats.Unit(s.DrawingUnit);
            if (unit is null && (t.Mode == GcModes.CrsOperation || needsWgs))
                checks.Add(new("DRAWING_UNIT_UNKNOWN", "Bản vẽ không ghi đơn vị – chọn đơn vị tọa độ của bản vẽ (m, mm…) trước khi chuyển hệ.", true, fileId, "Chọn 'Đơn vị bản vẽ'."));
            var inv = meta["inventory"];
            var unsupported = inv?["UnsupportedEntities"]?.AsObject().Sum(kv => kv.Value?.GetValue<int>() ?? 0) ?? 0;
            var proxyObj = inv?["ProxyObjectCount"]?.GetValue<int>() ?? 0;
            if (unsupported > 0)
            {
                var detail = string.Join(", ", inv!["UnsupportedEntities"]!.AsObject().Select(kv => $"{kv.Key}×{kv.Value}"));
                if (s.UnsupportedPolicy == GcPolicy.BlockJob)
                    checks.Add(new(GcErrors.CadProxyUnresolved, $"Bản vẽ có {unsupported} đối tượng không chuyển được ({detail}). Chính sách hiện tại BLOCK_JOB chặn tác vụ – không bỏ âm thầm.", true, fileId,
                        "Explode/EXPORTTOAUTOCAD trong phần mềm gốc, hoặc chọn chính sách 'Bỏ qua có báo cáo'."));
                else checks.Add(new(GcErrors.CadProxyUnresolved, $"Chấp nhận KHÔNG có trong đầu ra {unsupported} đối tượng ({detail}) – liệt kê trong báo cáo.", false, fileId));
            }
            if (proxyObj > 0) checks.Add(new("CAD_CUSTOM_DATA", $"{proxyObj} đối tượng dữ liệu tùy biến (Civil 3D/ứng dụng khác, không hình học) sẽ không có trong DWG đầu ra.", false, fileId));
            if (meta["byteSize"]?.GetValue<long>() is long bytes)
            {
                var perMb = s.Outputs.Any(GcFormats.IsKml) || t.Mode == GcModes.CrsOperation ? 180.0 : 130.0;
                var need = bytes / 1048576.0 * perMb + 120;
                if (need > storage.Options.WorkerMemoryMb)
                    checks.Add(new(GcErrors.OutOfMemory, FormattableString.Invariant($"Ước tính cần ~{need:0} MB RAM (đo thực: {perMb:0} MB RAM cho mỗi MB DWG dày đặc) > giới hạn {storage.Options.WorkerMemoryMb} MB của máy xử lý – có thể thất bại do hết bộ nhớ."), false, fileId,
                        "Tách bản vẽ nhỏ hơn (theo lớp/khu vực), PURGE/AUDIT trước khi tải, hoặc nâng cấp máy chủ."));
            }
            var xr = inv?["XrefList"]?.AsArray().Count ?? 0;
            if (xr > 0) checks.Add(new(GcErrors.XrefMissing, $"{xr} tham chiếu ngoài (XREF) – chỉ biến đổi vị trí chèn, không mở tệp XREF.", false, fileId, "Tải tệp XREF cùng lô hoặc Bind trước."));
        }
        // vùng hợp lệ + phép datum theo vùng (cần nguồn có hệ địa lý xác định)
        if (meta["bbox"] is JsonArray bb && bb.Count == 4)
        {
            var u = GcFormats.IsCad(format) ? unit ?? 1 : 1;
            CrsOperation? toLonLat = GcFormats.IsKml(format) ? null : t.SourceToWgs;
            double[] b = [bb[0]!.GetValue<double>(), bb[1]!.GetValue<double>(), bb[2]!.GetValue<double>(), bb[3]!.GetValue<double>()];
            (double, double)[] corners = [(b[0], b[1]), (b[2], b[1]), (b[2], b[3]), (b[0], b[3])];
            List<(double Lon, double Lat)>? ll = GcFormats.IsKml(format) ? corners.Select(c => (c.Item1, c.Item2)).ToList()
                : toLonLat is not null ? corners.Select(c => toLonLat.Apply(c.Item1 * u, c.Item2 * u)).ToList() : null;
            if (ll is not null)
            {
                double w = ll.Min(c => c.Lon), so = ll.Min(c => c.Lat), e = ll.Max(c => c.Lon), n = ll.Max(c => c.Lat);
                if (!double.IsFinite(w) || w < ValidRegion[0] || e > ValidRegion[2] || so < ValidRegion[1] || n > ValidRegion[3])
                    checks.Add(new(GcErrors.AxisAmbiguous, FormattableString.Invariant($"Dữ liệu theo hệ nguồn đã chọn nằm ngoài vùng Việt Nam – Lào (kinh độ {w:0.###}…{e:0.###}, vĩ độ {so:0.###}…{n:0.###}). Nghi sai hệ nguồn, sai đơn vị hoặc đảo trục X/Y."), false, fileId,
                        "Kiểm tra hệ nguồn, đơn vị bản vẽ và cột Đông/Bắc."));
                if (t.Datum is { } d && (t.Source?.Datum == d.Datum) != (t.Target?.Datum == d.Datum))
                {
                    var other = DatumOperations.ForDatum(d.Datum).Where(o => o.Id != d.Id && o.Intersects(w, so, e, n)).ToList();
                    foreach (var o in other)
                        checks.Add(new("DATUM_OPERATION_REGION", $"Dữ liệu nằm trong phạm vi {o.Name} ({o.Id}); đang dùng {d.Name} ({d.Id}). Hai phép lệch nhau cỡ dm–m; PROJ/PostGIS tự chọn {o.Id} trong vùng này. Xác nhận phép theo hồ sơ.", false, fileId,
                            "Chọn đúng 'Phép chuyển datum' theo hồ sơ dự án."));
                    if (!d.Intersects(w, so, e, n)) checks.Add(new("DATUM_OPERATION_REGION", $"Dữ liệu nằm ngoài phạm vi áp dụng của {d.Id} ({d.ExtentName}).", false, fileId));
                }
            }
        }
        return checks;
    }

    // ================================================================== 3. CHẠY MỘT TỆP
    public sealed class FileRun
    {
        public required string FileId { get; init; }
        public required string Name { get; init; }
        public string? RelativeDir { get; init; }
        public List<(string Format, string Path)> Outputs { get; } = [];
        public List<GcIssue> Issues { get; } = [];
        public JsonObject Report { get; } = new();
        public bool Failed { get; set; }
        public string? ErrorCode { get; set; }
    }

    public async Task<FileRun> RunFileAsync(GcSpecIn s, GcTransform t, string fileId, string name, string? relDir, string format, string path, JsonObject meta, string outDir,
        Func<string, double, Task> progress, Func<bool> cancelled, CancellationToken ct)
    {
        var run = new FileRun { FileId = fileId, Name = name, RelativeDir = relDir };
        var baseName = Path.GetFileNameWithoutExtension(GcStorage.SafeName(name));
        var tag = OutputTag(t);
        string Out(string ext) => Path.Combine(outDir, $"{baseName}_{tag}.{ext}");
        var rep = run.Report;
        rep["file"] = name; rep["format"] = format; rep["relativeDir"] = relDir; rep["transform"] = t.Describe; rep["mode"] = t.Mode;
        rep["sourceCrs"] = t.Source is null ? null : CrsNode(t.Source); rep["targetCrs"] = t.Target is null ? null : CrsNode(t.Target);
        if (t.Datum is { } dd) rep["datumOperation"] = new JsonObject { ["id"] = dd.Id, ["name"] = dd.Name, ["accuracyM"] = dd.AccuracyM, ["areaOfUse"] = dd.ExtentName, ["source"] = DatumOperations.Source };
        var verify = new JsonObject(); rep["verification"] = verify;
        var samples = new List<(double X, double Y)>();
        double tolM = s.GeometryToleranceM;
        bool keepZ = s.ElevationPolicy != "DROP";
        bool kmlAbs = s.KmlAltitudeMode == "absolute";

        if (GcFormats.IsCad(format))
        {
            var unit = (s.DrawingUnit == "auto" ? meta["unitToMetre"]?.GetValue<double?>() : GcFormats.Unit(s.DrawingUnit)) ?? 1;
            var tolDu = tolM / unit;
            await progress("READ", 0.05);
            var (doc, pe, po, _) = CadIO.Read(path, format == "dxf");
            if (cancelled()) throw new OperationCanceledException();
            var srcSummary = CadVerifier.Summarize(doc);   // ảnh chụp nguồn TRƯỚC biến đổi – không phải đọc lại tệp nguồn (tiết kiệm bộ nhớ)
            // điểm mẫu cho kiểm chứng PROJ (đơn vị mét, hệ nguồn)
            samples = doc.ModelSpace.Entities.Select(CadIO.KeyPoint).Where(p => p is not null).Take(50).Select(p => (p!.Value.X * unit, p.Value.Y * unit)).ToList();
            await progress("TRANSFORM", 0.25);
            var planeForCad = t.Planar is not null ? (IPlaneTransform)t.Planar : new CrsPlaneTransform(t.Op!);
            var tr = new CadTransformer(planeForCad, unit, tolDu);
            var stats = tr.Run(doc);
            foreach (var (k, v) in pe) stats.Unsupported[k] = stats.Unsupported.GetValueOrDefault(k) + v;
            if (pe.Count > 0) stats.Issues.Add(new(GcErrors.CadProxyUnresolved, "error", $"{pe.Values.Sum()} đối tượng tùy biến/proxy không đọc được hình học ({string.Join(", ", pe.Select(kv => kv.Key + "×" + kv.Value))}) – không có trong đầu ra.",
                Fix: "Explode/EXPORTTOAUTOCAD trong phần mềm gốc trước khi chuyển."));
            run.Issues.AddRange(stats.Issues);
            rep["cad"] = new JsonObject
            {
                ["transformed"] = JsonSerializer.SerializeToNode(stats.Transformed, J), ["unsupported"] = JsonSerializer.SerializeToNode(stats.Unsupported, J),
                ["proxyObjects"] = po.Values.Sum(), ["maxDeviation"] = stats.MaxDeviation, ["maxDeviationM"] = stats.MaxDeviation * unit, ["generatedSegments"] = stats.GeneratedSegments,
                ["approximated"] = stats.Approximated, ["dimensionBlocksTransformed"] = stats.BlocksTransformed, ["unitToMetre"] = unit, ["toleranceM"] = tolM,
                ["idMapCount"] = stats.IdMap.Count, ["paperSpaceUntouched"] = doc.PaperSpace?.Entities.Count() ?? 0,
            };
            if (stats.Unsupported.Count > 0 && s.UnsupportedPolicy == GcPolicy.BlockJob)
            { run.Failed = true; run.ErrorCode = pe.Count > 0 ? GcErrors.CadProxyUnresolved : GcErrors.CadUnsupportedEntity; return run; }
            if (stats.IdMap.Count > 0)
            {
                var mp = Out("anh-xa-id.csv");
                TableIO.WriteCsv(mp, ["HANDLE_NGUON", "HANDLE_DICH", "LY_DO"], stats.IdMap.Select(m => new List<string> { m.From, m.To, m.Reason }));
                run.Outputs.Add(("csv", mp));
            }
            if (cancelled()) throw new OperationCanceledException();
            try { var pb = CadIO.Inspect(doc, [], []).Bbox; WritePreview(Path.Combine(outDir, "preview.json"), CadToFeatures.Extract(doc, Math.Max(1e-9, Diag(pb) / 4000), new CadToFeatures.Options(), new FeatureStats()), "drawing"); } catch { /* xem trước không bắt buộc */ }
            await progress("WRITE", 0.5);
            var written = new List<(string Fmt, string Path)>();
            foreach (var fmt in s.Outputs.Where(GcFormats.IsCad))
            {
                var o = Out(fmt);
                if (fmt == "dwg") { var (ver, warn) = CadIO.WriteDwg(doc, o); rep["dwgVersion"] = ver; if (warn is not null) run.Issues.Add(new("DWG_VERSION", "warning", warn)); }
                else CadIO.WriteDxf(doc, o);
                written.Add((fmt, o));
            }
            List<GcFeature>? feats = null; FeatureStats? fst = null;
            if (s.Outputs.Any(f => GcFormats.IsKml(f) || GcFormats.IsTable(f)))
            {
                fst = new FeatureStats();
                feats = CadToFeatures.Extract(doc, tolDu, new CadToFeatures.Options(s.IncludeTexts, s.IncludeBlocks, false, keepZ), fst);
            }
            doc = null!;                                         // giải phóng bản vẽ đã biến đổi trước khi đọc lại để xác minh
            GC.Collect(2, GCCollectionMode.Aggressive, true, true);
            foreach (var (fmt, o) in written)
            {
                await progress("VERIFY", 0.65);
                var v = CadVerifier.Verify(path, format == "dxf", o, fmt == "dxf", planeForCad, unit, stats, Math.Max(tolDu, 1e-6), srcSummary);
                verify[fmt] = JsonSerializer.SerializeToNode(new { v.Reopened, Counts = v.Counts.ToDictionary(kv => kv.Key, kv => new[] { kv.Value.Before, kv.Value.After }), v.LayersBefore, v.LayersAfter, v.BlocksBefore, v.BlocksAfter, v.PointsChecked, MaxPointError = v.MaxPointError, MaxPointErrorM = v.MaxPointError * unit, v.Problems }, J);
                if (!v.Reopened) { run.Failed = true; run.ErrorCode = GcErrors.FileCorrupt; run.Issues.Add(new(GcErrors.FileCorrupt, "error", "Tệp kết quả không mở lại được: " + string.Join("; ", v.Problems))); return run; }
                foreach (var p in v.Problems) run.Issues.Add(new("VERIFY_MISMATCH", "warning", p));
                run.Outputs.Add((fmt, o));
            }
            if (feats is not null)
            {
                run.Issues.AddRange(fst!.Issues);
                rep["features"] = new JsonObject { ["converted"] = JsonSerializer.SerializeToNode(fst.Converted, J), ["notRepresentable"] = JsonSerializer.SerializeToNode(fst.NotRepresentable, J) };
                await WriteFeatureOutputs(s, t, feats, unit, keepZ, kmlAbs, Out, run, verify, baseName);
            }
        }
        else if (GcFormats.IsKml(format))
        {
            await progress("READ", 0.05);
            var fst = new FeatureStats();
            List<GcFeature> feats;
            using (var st = File.OpenRead(path)) feats = format == "kmz" ? KmlIO.ReadKmz(st, fst, new ZipLimits()) : KmlIO.Read(st, fst);
            samples = feats.SelectMany(f => f.Coords).Take(50).Select(c => (c.X, c.Y)).ToList();
            await progress("TRANSFORM", 0.25);
            var tu = GcFormats.Unit(s.TargetDrawingUnit) ?? 1;
            foreach (var f in feats)
            {
                f.Coords = f.Coords.Select(c => { var (x, y) = t.Op!.Apply(c.X, c.Y); return (x / tu, y / tu, keepZ ? c.Z : null); }).ToList();
                f.Holes = f.Holes.Select(h => h.Select(c => { var (x, y) = t.Op!.Apply(c.X, c.Y); return (x / tu, y / tu, keepZ ? c.Z : null); }).ToList()).ToList();
            }
            WritePreview(Path.Combine(outDir, "preview.json"), feats, "drawing");
            await progress("WRITE", 0.5);
            foreach (var fmt in s.Outputs.Where(GcFormats.IsCad))
            {
                var doc = FeaturesToCad.Build(feats, new FeaturesToCad.Options(s.Labels, 2.0 / tu, keepZ, s.TargetDrawingUnit == "mm" ? UnitsType.Millimeters : UnitsType.Meters), fst);
                var o = Out(fmt);
                if (fmt == "dwg") CadIO.WriteDwg(doc, o); else CadIO.WriteDxf(doc, o);
                await progress("VERIFY", 0.65);
                try
                {
                    var (back, _, _, _) = CadIO.Read(o, fmt == "dxf");
                    var expect = doc.ModelSpace.Entities.Count(); var got = back.ModelSpace.Entities.Count();
                    verify[fmt] = new JsonObject { ["reopened"] = true, ["entitiesWritten"] = expect, ["entitiesReread"] = got, ["layers"] = back.Layers.Count() };
                    if (expect != got) run.Issues.Add(new("VERIFY_MISMATCH", "warning", $"Số đối tượng ghi {expect} ≠ đọc lại {got}"));
                }
                catch (Exception ex) { run.Failed = true; run.ErrorCode = GcErrors.FileCorrupt; run.Issues.Add(new(GcErrors.FileCorrupt, "error", "DWG kết quả không mở lại được: " + ex.Message)); return run; }
                run.Outputs.Add((fmt, o));
            }
            if (feats.Any(f => f.Attributes.Count > 0 || !string.IsNullOrEmpty(f.Description)) && s.Outputs.Any(GcFormats.IsCad))
            {
                // GIS-003: dữ liệu không biểu diễn tương đương trong DWG → tệp thuộc tính kèm theo
                var keys = feats.SelectMany(f => f.Attributes.Keys).Distinct().Take(100).ToList();
                var ap = Out("thuoc-tinh.csv");
                TableIO.WriteCsv(ap, ["STT", "LOP", "LOAI", "TEN", "MO_TA", "E_DAU", "N_DAU", .. keys],
                    feats.Select((f, i) => new List<string> { (i + 1).ToString(Inv), f.Layer, f.Kind, f.Name ?? "", f.Description ?? "", F(f.Coords[0].X * tu), F(f.Coords[0].Y * tu) }.Concat(keys.Select(k => f.Attributes.GetValueOrDefault(k) ?? "")).ToList()));
                run.Outputs.Add(("csv", ap));
                run.Issues.Add(new("NOT_REPRESENTABLE", "info", $"Mô tả/thuộc tính mở rộng của {feats.Count(f => f.Attributes.Count > 0 || f.Description is not null)} đối tượng KML không có kiểu tương đương trong DWG – ghi ở tệp thuộc tính kèm theo."));
            }
            run.Issues.AddRange(fst.Issues);
            rep["features"] = new JsonObject { ["converted"] = JsonSerializer.SerializeToNode(fst.Converted, J), ["notRepresentable"] = JsonSerializer.SerializeToNode(fst.NotRepresentable, J) };
            if (s.Outputs.Any(GcFormats.IsTable)) await WriteTableOfFeatures(s, t, feats, tu, keepZ, Out, run, verify);
        }
        else
        {
            await progress("READ", 0.05);
            var o = ToTableOptions(s.Table);
            var tbl = TableIO.Read(path, format, o, new ZipLimits());
            var (pts, rowIssues) = TablePoints(tbl, o);
            samples = pts.Take(50).Select(p => (p.X, p.Y)).ToList();
            await progress("TRANSFORM", 0.3);
            var plane = t.Plane;
            var outRows = new List<List<string>>();
            var dup = pts.GroupBy(p => p.Id).Where(g => g.Count() > 1 && g.Key.Length > 0).Select(g => g.Key).ToHashSet();
            var byRow = pts.ToDictionary(p => p.Row);
            var issuesByRow = rowIssues.GroupBy(i => i.Row).ToDictionary(g => g.Key, g => string.Join("; ", g.Select(x => x.Message)));
            var tgtGeo = t.Target?.Geographic == true;
            var header = new List<string>(tbl.Header);
            while (header.Count < (tbl.Rows.Count > 0 ? tbl.Rows.Max(r => r.Count) : 0)) header.Add($"COT_{header.Count + 1}");
            header.AddRange(tgtGeo ? ["KINH_DO_MOI", "VI_DO_MOI"] : ["E_MOI (Dong)", "N_MOI (Bac)"]);
            if (s.AddLonLat && !tgtGeo) header.AddRange(["KINH_DO_WGS84", "VI_DO_WGS84"]);
            header.Add("TRANG_THAI");
            var feats = new List<GcFeature>();
            for (int i = 0; i < tbl.Rows.Count; i++)
            {
                var row = new List<string>(tbl.Rows[i]); while (row.Count < tbl.Header.Count) row.Add("");
                string status = issuesByRow.GetValueOrDefault(i) ?? "OK";
                if (byRow.TryGetValue(i, out var p))
                {
                    var (x, y) = plane.Apply(p.X, p.Y);
                    row.Add(tgtGeo ? F9(x) : F(x)); row.Add(tgtGeo ? F9(y) : F(y));
                    if (s.AddLonLat && !tgtGeo && t.TargetToWgs is { } w) { var (lo, la) = w.Apply(x, y); row.Add(F9(lo)); row.Add(F9(la)); }
                    else if (s.AddLonLat && !tgtGeo) { row.Add(""); row.Add(""); }
                    if (dup.Contains(p.Id)) status = (status == "OK" ? "" : status + "; ") + "ID trùng";
                    feats.Add(new GcFeature { Kind = "Point", Layer = "DIEM", Name = p.Id, Coords = [(x, y, keepZ ? p.Z : null)] });
                }
                else { row.Add(""); row.Add(""); if (s.AddLonLat && !tgtGeo) { row.Add(""); row.Add(""); } }
                row.Add(status);
                outRows.Add(row);
            }
            WritePreview(Path.Combine(outDir, "preview.json"), feats, t.Target?.Geographic == true ? "lonlat" : "table");
            foreach (var g in dup) run.Issues.Add(new("TABLE_DUPLICATE_ID", "warning", $"ID '{g}' xuất hiện nhiều lần – giữ nguyên tất cả các dòng (TAB-002)."));
            foreach (var ri in rowIssues.Take(200)) run.Issues.Add(new(ri.Code, "warning", $"Dòng {ri.Row + o.HeaderRow + 2}: {ri.Message}"));
            rep["table"] = new JsonObject { ["rows"] = tbl.Rows.Count, ["converted"] = pts.Count, ["rowIssues"] = rowIssues.Count, ["duplicateIds"] = dup.Count, ["delimiter"] = tbl.Delimiter, ["encoding"] = tbl.Encoding };
            await progress("WRITE", 0.55);
            var numeric = new HashSet<int>(Enumerable.Range(tbl.Header.Count, 4));
            if (s.Outputs.Contains("csv")) { var op = Out("csv"); TableIO.WriteCsv(op, header, outRows); run.Outputs.Add(("csv", op)); }
            if (s.Outputs.Contains("xlsx")) { var op = Out("xlsx"); TableIO.WriteXlsx(op, "Ket qua", header, outRows, numeric); run.Outputs.Add(("xlsx", op)); }
            verify["table"] = new JsonObject { ["rowsIn"] = tbl.Rows.Count, ["rowsOut"] = outRows.Count, ["orderPreserved"] = true };
            if (outRows.Count != tbl.Rows.Count) run.Issues.Add(new("VERIFY_MISMATCH", "error", "Số dòng đầu ra khác đầu vào"));
            if (s.Outputs.Any(f => GcFormats.IsKml(f) || GcFormats.IsCad(f)))
            {
                var tu = GcFormats.Unit(s.TargetDrawingUnit) ?? 1;
                if (s.Outputs.Any(GcFormats.IsKml)) await WriteKml(s, t, feats, 1, kmlAbs, Out, run, verify, baseName);
                foreach (var fmt in s.Outputs.Where(GcFormats.IsCad))
                {
                    var fs2 = new FeatureStats();
                    var scaled = feats.Select(f => new GcFeature { Kind = f.Kind, Layer = f.Layer, Name = f.Name, Coords = f.Coords.Select(c => (c.X / tu, c.Y / tu, c.Z)).ToList() }).ToList();
                    var doc = FeaturesToCad.Build(scaled, new FeaturesToCad.Options(s.Labels, 2.0 / tu, keepZ, s.TargetDrawingUnit == "mm" ? UnitsType.Millimeters : UnitsType.Meters), fs2);
                    var op = Out(fmt);
                    if (fmt == "dwg") CadIO.WriteDwg(doc, op); else CadIO.WriteDxf(doc, op);
                    var (back, _, _, _) = CadIO.Read(op, fmt == "dxf");
                    verify[fmt] = new JsonObject { ["reopened"] = true, ["entitiesWritten"] = doc.ModelSpace.Entities.Count(), ["entitiesReread"] = back.ModelSpace.Entities.Count() };
                    run.Outputs.Add((fmt, op));
                }
            }
        }

        // ------------------------------------------------ kiểm chứng
        await progress("VERIFY", 0.8);
        if (t.Op is not null && t.Source is not null && t.Target is not null && catalog is null)
            run.Issues.Add(new("PROJ_CHECK_UNAVAILABLE", "warning", "Không có kết nối PROJ/PostGIS để kiểm chứng độc lập."));
        else if (t.Op is not null && t.Source is not null && t.Target is not null)
        {
            var pc = await catalog!.CheckWithProjAsync(t.Source, t.Target, t.Op, samples, ct);
            verify["projIndependent"] = JsonSerializer.SerializeToNode(pc, J);
            if (pc.Error is null && pc.MaxM > 0.001) run.Issues.Add(new("PROJ_MISMATCH", "error", $"Lệch so với PROJ tới {pc.MaxM:0.####} m (> 1 mm) – không công bố kết quả."));
            if (pc.Error is not null) run.Issues.Add(new("PROJ_CHECK_UNAVAILABLE", "warning", pc.Error));
        }
        if (t.Fit is { } fit)
            verify["fit"] = JsonSerializer.SerializeToNode(new { fit.RmsControl, fit.RmsCheck, fit.MaxControl, fit.MaxCheck, fit.Redundancy, Theta = fit.Transform.ThetaDeg, fit.Transform.Scale, fit.Residuals }, J);
        if (t.Op is not null && s.CheckPoints is { Count: > 0 } cps)
        {
            var res = cps.Select(p => { var (x, y) = t.Op.Apply(p.X, p.Y); return new PointResidual(p.Id, p.Xt - x, p.Yt - y, Math.Sqrt(Math.Pow(p.Xt - x, 2) + Math.Pow(p.Yt - y, 2)), true); }).ToList();
            verify["checkPoints"] = JsonSerializer.SerializeToNode(new { Count = res.Count, Rms = Math.Sqrt(res.Average(r => r.D * r.D)), Max = res.Max(r => r.D), Residuals = res }, J);
        }
        verify["status"] = run.Issues.Any(i => i.Severity == "error") ? "FAILED" : run.Issues.Any(i => i.Severity == "warning") ? "VERIFIED_WITH_WARNINGS" : "VERIFIED";
        if (run.Issues.Any(i => (i.Code is "PROJ_MISMATCH" or "VERIFY_MISMATCH") && i.Severity == "error")) { run.Failed = true; run.ErrorCode ??= GcErrors.GeometryToleranceExceeded; }
        rep["issues"] = JsonSerializer.SerializeToNode(run.Issues.Take(500), J);
        rep["outputs"] = new JsonArray(run.Outputs.Select(o => (JsonNode)Path.GetFileName(o.Path)).ToArray());
        return run;
    }

    private async Task WriteFeatureOutputs(GcSpecIn s, GcTransform t, List<GcFeature> feats, double unit, bool keepZ, bool kmlAbs, Func<string, string> Out, FileRun run, JsonObject verify, string baseName)
    {
        if (s.Outputs.Any(GcFormats.IsKml)) await WriteKml(s, t, feats, unit, kmlAbs, Out, run, verify, baseName);
        if (s.Outputs.Any(GcFormats.IsTable)) await WriteTableOfFeatures(s, t, feats, unit, keepZ, Out, run, verify);
    }

    /// <summary>Đặc trưng đang ở hệ ĐÍCH (đơn vị bản vẽ) → KML lon/lat WGS84.</summary>
    private static Task WriteKml(GcSpecIn s, GcTransform t, List<GcFeature> feats, double unit, bool kmlAbs, Func<string, string> Out, FileRun run, JsonObject verify, string baseName)
    {
        var w = t.TargetToWgs!;
        var ll = feats.Select(f => new GcFeature
        {
            Kind = f.Kind, Layer = f.Layer, Name = f.Name, Description = f.Description, SourceId = f.SourceId, AciColor = f.AciColor,
            Coords = f.Coords.Select(c => { var (lo, la) = w.Apply(c.X * unit, c.Y * unit); return (lo, la, c.Z); }).ToList(),
            Holes = f.Holes.Select(h => h.Select(c => { var (lo, la) = w.Apply(c.X * unit, c.Y * unit); return (lo, la, c.Z); }).ToList()).ToList(),
        }).ToList();
        for (int i = 0; i < feats.Count; i++) foreach (var (k, v) in feats[i].Attributes) ll[i].Attributes[k] = v;
        var desc = $"AitoGeoConvert R02 · {t.Describe}";
        foreach (var fmt in s.Outputs.Where(GcFormats.IsKml))
        {
            var o = Out(fmt);
            using (var fs = File.Create(o)) { if (fmt == "kmz") KmlIO.WriteKmz(fs, baseName, ll, kmlAbs, desc); else KmlIO.Write(fs, baseName, ll, kmlAbs, desc); }
            (bool ok, int n, string? err) v;
            if (fmt == "kmz") { using var fs = File.OpenRead(o); using var z = new ZipArchive(fs); using var ks = z.GetEntry("doc.kml")!.Open(); v = KmlIO.Validate(ks); }
            else { using var fs = File.OpenRead(o); v = KmlIO.Validate(fs); }
            verify[fmt] = new JsonObject { ["valid"] = v.ok, ["placemarks"] = v.n, ["expected"] = ll.Count, ["error"] = v.err };
            if (!v.ok || v.n != ll.Count) run.Issues.Add(new("VERIFY_MISMATCH", v.ok ? "warning" : "error", $"KML: {v.n}/{ll.Count} placemark; {v.err}"));
            run.Outputs.Add((fmt, o));
        }
        return Task.CompletedTask;
    }

    /// <summary>Bảng điểm từ đặc trưng (DWG → CSV/XLSX: POINT, INSERT, TEXT; KML → bảng: mọi đỉnh kèm mã đối tượng).</summary>
    private static Task WriteTableOfFeatures(GcSpecIn s, GcTransform t, List<GcFeature> feats, double unit, bool keepZ, Func<string, string> Out, FileRun run, JsonObject verify)
    {
        var keys = feats.SelectMany(f => f.Attributes.Keys).Distinct().Take(60).ToList();
        var geo = t.Target?.Geographic == true;
        var header = new List<string> { "STT", "MA_DOI_TUONG", "LOP", "LOAI", "TEN", "DINH", geo ? "KINH_DO" : "E (Dong)", geo ? "VI_DO" : "N (Bac)" };
        if (keepZ) header.Add("Z");
        if (s.AddLonLat && !geo && t.TargetToWgs is not null) header.AddRange(["KINH_DO_WGS84", "VI_DO_WGS84"]);
        header.AddRange(keys);
        var rows = new List<List<string>>(); int stt = 0;
        foreach (var f in feats)
        {
            var verts = f.Kind == "Point" ? f.Coords.Take(1) : f.Coords;
            int vi = 0;
            foreach (var c in verts)
            {
                vi++;
                var r = new List<string> { (++stt).ToString(Inv), f.SourceId ?? "", f.Layer, f.Kind, f.Name ?? "", vi.ToString(Inv), geo ? F9(c.X * unit) : F(c.X * unit), geo ? F9(c.Y * unit) : F(c.Y * unit) };
                if (keepZ) r.Add(c.Z is { } z ? F(z) : "");
                if (s.AddLonLat && !geo && t.TargetToWgs is { } w) { var (lo, la) = w.Apply(c.X * unit, c.Y * unit); r.Add(F9(lo)); r.Add(F9(la)); }
                r.AddRange(keys.Select(k => f.Attributes.GetValueOrDefault(k) ?? ""));
                rows.Add(r);
            }
        }
        var numeric = new HashSet<int>([6, 7, 8, 9, 10]);
        if (s.Outputs.Contains("csv")) { var o = Out("diem.csv"); TableIO.WriteCsv(o, header, rows); run.Outputs.Add(("csv", o)); }
        if (s.Outputs.Contains("xlsx")) { var o = Out("diem.xlsx"); TableIO.WriteXlsx(o, "Diem", header, rows, numeric); run.Outputs.Add(("xlsx", o)); }
        verify["pointTable"] = new JsonObject { ["rows"] = rows.Count, ["features"] = feats.Count };
        return Task.CompletedTask;
    }

    // ------------------------------------------------------------------ bảng: đọc điểm
    public static TableOptions ToTableOptions(TableIn? t) => t is null ? new TableOptions() : new TableOptions(t.Sheet, t.HeaderRow, t.Delimiter, t.Encoding, t.Decimal, t.IdCol, t.XCol, t.YCol, t.ZCol);

    public sealed record TPoint(int Row, string Id, double X, double Y, double? Z);

    /// <summary>Đọc điểm từ bảng; dòng lỗi được báo riêng, KHÔNG xóa (TAB-002).</summary>
    public static (List<TPoint> Points, List<TableRowIssue> Issues) TablePoints(TableData t, TableOptions o)
    {
        var pts = new List<TPoint>(); var iss = new List<TableRowIssue>();
        for (int i = 0; i < t.Rows.Count; i++)
        {
            var r = t.Rows[i];
            if (r.All(string.IsNullOrWhiteSpace)) { iss.Add(new(i, "TABLE_EMPTY_ROW", "dòng trống")); continue; }
            string C(int c) => c < r.Count ? r[c] : "";
            if (!TableIO.TryNum(C(o.XCol), o.Decimal, out var x) || !TableIO.TryNum(C(o.YCol), o.Decimal, out var y))
            { iss.Add(new(i, "TABLE_NOT_NUMBER", $"tọa độ không phải số ('{C(o.XCol)}', '{C(o.YCol)}')")); continue; }
            double? z = null;
            if (o.ZCol is { } zc && C(zc).Trim().Length > 0) { if (TableIO.TryNum(C(zc), o.Decimal, out var zz)) z = zz; else iss.Add(new(i, "TABLE_NOT_NUMBER", $"cao độ không phải số ('{C(zc)}')")); }
            pts.Add(new(i, C(o.IdCol).Trim(), x, y, z));
        }
        return (pts, iss);
    }

    // ------------------------------------------------------------------ báo cáo
    private static string OutputTag(GcTransform t) => t.Mode switch
    {
        GcModes.CrsOperation => Slug(t.Target?.Id == "CUSTOM" ? FormattableString.Invariant($"TM{t.Target.CentralMeridian}") : t.Target?.Id ?? "crs"),
        GcModes.Similarity2D => "dong-dang", _ => "doi-xoay",
    };
    private static string Slug(string s) => new(s.Select(ch => char.IsLetterOrDigit(ch) || ch == '.' ? ch : '-').ToArray());
    private static string F(double v) => v.ToString("0.0000", Inv);
    private static string F9(double v) => v.ToString("0.000000000", Inv);

    private static JsonObject CrsNode(CrsDefinition c) => new()
    {
        ["id"] = c.Id, ["name"] = c.Name, ["datum"] = c.Datum, ["ellipsoid"] = c.Ellipsoid.Name, ["projection"] = c.Projection, ["centralMeridian"] = c.CentralMeridian,
        ["latitudeOrigin"] = c.LatitudeOrigin, ["scaleFactor"] = c.ScaleFactor, ["falseEasting"] = c.FalseEasting, ["falseNorthing"] = c.FalseNorthing, ["axisOrder"] = c.AxisOrder,
        ["linearUnit"] = c.LinearUnit, ["angularUnit"] = c.AngularUnit, ["parameterSource"] = c.ParameterSource, ["verifiedStatus"] = c.VerifiedStatus, ["proj4"] = c.Proj4 ?? Proj4.ToProj4(c),
    };

    public static string Html(JsonObject batch, IEnumerable<JsonObject> files)
    {
        static string E(string? s) => System.Net.WebUtility.HtmlEncode(s ?? "");
        var sb = new StringBuilder();
        sb.Append("<!doctype html><html lang=\"vi\"><head><meta charset=\"utf-8\"><title>Báo cáo AitoGeoConvert</title><style>body{font:14px/1.5 'Segoe UI',Roboto,sans-serif;margin:24px;color:#1b2a3a}h1{font-size:20px}h2{font-size:16px;margin-top:28px;border-bottom:2px solid #2e8de6}table{border-collapse:collapse;margin:8px 0}td,th{border:1px solid #cfd8e3;padding:4px 8px;text-align:left;vertical-align:top}th{background:#eef4fb}.err{color:#b3261e}.warn{color:#8a5a00}.ok{color:#1e7d32}code{font-family:'Roboto Mono',Consolas,monospace;font-size:12px}</style></head><body>");
        sb.Append($"<h1>Báo cáo chuyển đổi AitoGeoConvert R02</h1><p>Tác vụ <code>{E(batch["jobId"]?.ToString())}</code> · {E(batch["completedAt"]?.ToString())} · trạng thái <b>{E(batch["status"]?.ToString())}</b></p>");
        sb.Append($"<p><b>Phép biến đổi:</b> {E(batch["transform"]?.ToString())}</p>");
        if (batch["datumOperation"] is JsonObject d) sb.Append($"<p><b>Phép chuyển datum:</b> {E(d["id"]?.ToString())} – {E(d["name"]?.ToString())}, độ chính xác {E(d["accuracyM"]?.ToString())} m, phạm vi {E(d["areaOfUse"]?.ToString())}</p>");
        sb.Append($"<p>Số tệp: {E(batch["files"]?.ToString())} · thành công {E(batch["succeeded"]?.ToString())} · lỗi {E(batch["failed"]?.ToString())}</p>");
        foreach (var f in files)
        {
            sb.Append($"<h2>{E(f["relativeDir"] is { } rd ? rd + "/" : "")}{E(f["file"]?.ToString())}</h2>");
            if (f["verification"] is JsonObject v)
            {
                sb.Append($"<p>Kiểm chứng: <b class=\"{(v["status"]?.ToString() == "VERIFIED" ? "ok" : "warn")}\">{E(v["status"]?.ToString())}</b></p><table><tr><th>Mục</th><th>Kết quả</th></tr>");
                foreach (var (k, val) in v) if (k != "status") sb.Append($"<tr><td>{E(k)}</td><td><code>{E(val?.ToJsonString(J))}</code></td></tr>");
                sb.Append("</table>");
            }
            foreach (var key in new[] { "cad", "features", "table" }) if (f[key] is JsonObject o) sb.Append($"<p><b>{E(key)}:</b> <code>{E(o.ToJsonString(J))}</code></p>");
            if (f["issues"] is JsonArray iss && iss.Count > 0)
            {
                sb.Append("<table><tr><th>Mã</th><th>Mức</th><th>Nội dung</th><th>Đối tượng</th><th>Cách khắc phục</th></tr>");
                foreach (var i in iss.Take(300))
                    sb.Append($"<tr class=\"{(i?["severity"]?.ToString() == "error" ? "err" : i?["severity"]?.ToString() == "warning" ? "warn" : "")}\"><td>{E(i?["code"]?.ToString())}</td><td>{E(i?["severity"]?.ToString())}</td><td>{E(i?["message"]?.ToString())}</td><td>{E(i?["entityType"]?.ToString())} {E(i?["handle"]?.ToString())} {E(i?["layer"]?.ToString())}</td><td>{E(i?["fix"]?.ToString())}</td></tr>");
                sb.Append("</table>");
            }
        }
        sb.Append("<p style=\"margin-top:32px;color:#667\">AitoMonitoring · AitoGeoConvert R02 · Aitogy Co.,Ltd</p></body></html>");
        return sb.ToString();
    }

    /// <summary>Đóng gói tất cả đầu ra + báo cáo vào một ZIP, giữ cấu trúc thư mục nguồn (FR-003).</summary>
    public static void Package(string zipPath, IEnumerable<(string Path, string EntryName)> files)
    {
        using var fs = File.Create(zipPath);
        using var z = new ZipArchive(fs, ZipArchiveMode.Create);
        foreach (var (p, n) in files) z.CreateEntryFromFile(p, n, CompressionLevel.Optimal);
    }
}
