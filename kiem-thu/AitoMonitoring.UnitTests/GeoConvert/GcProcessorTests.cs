using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using ACadSharp.IO;
using AitoMonitoring.Domain.GeoConvert;
using AitoMonitoring.Infrastructure.GeoConvert;
using Xunit;

namespace AitoMonitoring.UnitTests.GeoConvert;

/// <summary>Luồng đầu-cuối của bộ xử lý (không CSDL): DWG ↔ KML/KMZ ↔ bảng, đóng gói, an toàn tệp (NFR-004), dòng lỗi bảng (TAB-002).</summary>
public class GcProcessorTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("gc-proc-").FullName;
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }
    private GcProcessor Proc() => new(null, new GcStorage(new GcOptions { Root = Path.Combine(_dir, "root") }));
    private static Task Noop(string s, double f) => Task.CompletedTask;

    private static GcTransform Crs(string from, string to)
    {
        var s = GeodesyTests.Crs(from); var t = GeodesyTests.Crs(to); var w = GeodesyTests.Crs("4326");
        return new GcTransform { Mode = GcModes.CrsOperation, Op = CrsOperation.Create(s, t).Op, Source = s, Target = t, TargetToWgs = CrsOperation.Create(t, w).Op, SourceToWgs = CrsOperation.Create(s, w).Op };
    }

    private string SampleDwg()
    {
        var p = Path.Combine(_dir, "mau.dwg");
        DwgWriter.Write(p, CadTransformTests.Sample());
        return p;
    }

    [Fact]
    public async Task Dwg_rigid_to_dwg_dxf_csv_with_verification_report()
    {
        var src = SampleDwg();
        var proc = Proc();
        var meta = proc.Inspect(Guid.NewGuid(), Guid.NewGuid(), "dwg", src, null);
        Assert.Equal("DONE", meta["inspect"]!.GetValue<string>());
        var spec = new GcSpecIn { Mode = GcModes.Rigid2D, OriginX = 536550, OriginY = 2197550, TranslateX = 10, TranslateY = -5, RotationDegrees = 12.5, Outputs = ["dwg", "dxf", "csv"] };
        var (t, checks) = await proc.BuildAsync(spec, default);
        Assert.NotNull(t); Assert.DoesNotContain(checks, c => c.Blocking);
        var outDir = Path.Combine(_dir, "o1"); Directory.CreateDirectory(outDir);
        var run = await proc.RunFileAsync(spec, t!, "f1", "mau.dwg", "Du an/Mat bang", "dwg", src, meta, outDir, Noop, () => false, default);
        Assert.False(run.Failed, string.Join("; ", run.Issues.Select(i => i.Message)));
        Assert.Contains(run.Outputs, o => o.Format == "dwg"); Assert.Contains(run.Outputs, o => o.Format == "dxf"); Assert.Contains(run.Outputs, o => o.Format == "csv");
        var v = run.Report["verification"]!.AsObject();
        Assert.True(v["dwg"]!["reopened"]!.GetValue<bool>());
        Assert.Empty(v["dwg"]!["problems"]!.AsArray());
        Assert.True(v["dwg"]!["maxPointError"]!.GetValue<double>() < 1e-6);
        Assert.True(File.Exists(Path.Combine(outDir, "preview.json")));
        var html = GcProcessor.Html(new JsonObject { ["jobId"] = "x", ["status"] = "COMPLETED" }, [run.Report]);
        Assert.Contains("mau.dwg", html);
    }

    [Fact]
    public async Task Dwg_projection_change_to_kmz_lonlat_and_csv_with_lonlat()
    {
        var src = SampleDwg();
        var proc = Proc();
        var meta = proc.Inspect(Guid.NewGuid(), Guid.NewGuid(), "dwg", src, null);
        var spec = new GcSpecIn { Mode = GcModes.CrsOperation, SourceCrs = "EPSG:5897", TargetCrs = "VN105.5", Outputs = ["dwg", "kmz", "xlsx"], AddLonLat = true };
        var t = Crs("5897", "VN105.5");
        var checks = proc.EvaluateFile(spec, t, "f", "dwg", meta);
        Assert.DoesNotContain(checks, c => c.Blocking);
        var outDir = Path.Combine(_dir, "o2"); Directory.CreateDirectory(outDir);
        var run = await proc.RunFileAsync(spec, t, "f", "mau.dwg", null, "dwg", src, meta, outDir, Noop, () => false, default);
        Assert.False(run.Failed, string.Join("; ", run.Issues.Select(i => i.Message)));
        var kmz = run.Outputs.Single(o => o.Format == "kmz").Path;
        using var z = ZipFile.OpenRead(kmz);
        using var ks = z.GetEntry("doc.kml")!.Open();
        var feats = KmlIO.Read(ks, new FeatureStats());
        Assert.NotEmpty(feats);
        Assert.All(feats.SelectMany(f => f.Coords), c => { Assert.InRange(c.X, 102, 110); Assert.InRange(c.Y, 8, 24); });
        Assert.True(run.Report["verification"]!["kmz"]!["valid"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Kml_to_dwg_with_folders_holes_attributes_sidecar()
    {
        var kml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <kml xmlns="http://www.opengis.net/kml/2.2"><Document><name>T</name>
            <Folder><name>Mốc</name>
              <Placemark><name>M1</name><ExtendedData><Data name="CAO_DO"><value>12.3</value></Data></ExtendedData><Point><coordinates>105.85,21.03,5</coordinates></Point></Placemark>
              <Placemark><name>Tuyến</name><LineString><coordinates>105.85,21.03 105.851,21.031 105.852,21.03</coordinates></LineString></Placemark>
            </Folder>
            <Folder><name>Vùng</name>
              <Placemark><name>Ao</name><Polygon><outerBoundaryIs><LinearRing><coordinates>105.85,21.03 105.86,21.03 105.86,21.04 105.85,21.04 105.85,21.03</coordinates></LinearRing></outerBoundaryIs>
              <innerBoundaryIs><LinearRing><coordinates>105.852,21.032 105.853,21.032 105.853,21.033 105.852,21.032</coordinates></LinearRing></innerBoundaryIs></Polygon></Placemark>
              <Placemark><name>Ảnh</name><Model><Location/></Model></Placemark>
            </Folder></Document></kml>
            """;
        var src = Path.Combine(_dir, "a.kml"); File.WriteAllText(src, kml, new UTF8Encoding(false));
        var proc = Proc();
        var meta = proc.Inspect(Guid.NewGuid(), Guid.NewGuid(), "kml", src, null);
        Assert.Equal(3, meta["placemarks"]!.GetValue<int>());
        var spec = new GcSpecIn { Mode = GcModes.CrsOperation, SourceCrs = "EPSG:4326", TargetCrs = "EPSG:5897", Outputs = ["dwg", "csv"] };
        var outDir = Path.Combine(_dir, "o3"); Directory.CreateDirectory(outDir);
        var run = await proc.RunFileAsync(spec, Crs("4326", "5897"), "f", "a.kml", null, "kml", src, meta, outDir, Noop, () => false, default);
        Assert.False(run.Failed, string.Join("; ", run.Issues.Select(i => i.Message)));
        var dwg = run.Outputs.Single(o => o.Format == "dwg").Path;
        var (doc, _, _, _) = CadIO.Read(dwg, false);
        Assert.Contains(doc.Layers, l => l.Name == "Mốc");
        Assert.Contains(doc.Layers, l => l.Name == "Vùng");
        var pt = doc.Entities.OfType<ACadSharp.Entities.Point>().Single();
        var exp = CrsOperation.Create(GeodesyTests.Crs("4326"), GeodesyTests.Crs("5897")).Op!.Apply(105.85, 21.03);
        Assert.Equal(exp.X, pt.Location.X, 6); Assert.Equal(exp.Y, pt.Location.Y, 6);
        Assert.Equal(2, doc.Entities.OfType<ACadSharp.Entities.LwPolyline>().Count(l => l.IsClosed));   // biên ngoài + lỗ
        Assert.Contains(run.Outputs, o => o.Path.EndsWith("thuoc-tinh.csv", StringComparison.Ordinal));
        Assert.Contains(run.Issues, i => i.Code == "NOT_REPRESENTABLE");                                 // Model báo, không bỏ âm thầm
    }

    [Fact]
    public async Task Table_keeps_every_row_and_order_reports_bad_rows_and_duplicates()
    {
        var csv = "Ten;E;N;H\nA;536500,123;2197500,5;10\nB;536510;2197510;11\nC;abc;2197520;12\nA;536520;2197520;\n\nD;536530;2197530;x\n";
        var src = Path.Combine(_dir, "b.csv"); File.WriteAllText(src, csv, Encoding.UTF8);
        var proc = Proc();
        var spec = new GcSpecIn { Mode = GcModes.Rigid2D, TranslateX = 100, TranslateY = 200, Outputs = ["csv", "xlsx"], Table = new TableIn(Decimal: ",", IdCol: 0, XCol: 1, YCol: 2, ZCol: 3) };
        var meta = proc.Inspect(Guid.NewGuid(), Guid.NewGuid(), "csv", src, spec.Table);
        Assert.Equal(";", meta["table"]!["delimiter"]!.GetValue<string>());
        var (t, _) = await proc.BuildAsync(spec, default);
        var outDir = Path.Combine(_dir, "o4"); Directory.CreateDirectory(outDir);
        var run = await proc.RunFileAsync(spec, t!, "f", "b.csv", null, "csv", src, meta, outDir, Noop, () => false, default);
        var lines = File.ReadAllLines(run.Outputs.Single(o => o.Format == "csv").Path);
        Assert.Equal(7, lines.Length);                          // tiêu đề + 6 dòng (kể cả dòng trống, dòng lỗi) – không xóa dữ liệu
        Assert.StartsWith("A,", lines[1]); Assert.Contains("536600.1230", lines[1]);
        Assert.Contains("không phải số", lines[3]);
        Assert.Contains("ID trùng", lines[4]);
        Assert.Contains(run.Issues, i => i.Code == "TABLE_DUPLICATE_ID");
        Assert.Contains(run.Outputs, o => o.Format == "xlsx");
    }

    [Fact]
    public async Task Missing_source_crs_blocks_and_units_unknown_blocks_crs_mode()
    {
        var proc = Proc();
        var spec = new GcSpecIn { Mode = GcModes.CrsOperation, Outputs = ["dwg"] };
        var (t, checks) = await proc.BuildAsync(spec, default);
        Assert.Null(t);
        Assert.Contains(checks, c => c.Code == GcErrors.CrsUndefined && c.Blocking);
        var meta = new JsonObject { ["unitToMetre"] = null, ["inventory"] = new JsonObject() };
        var c2 = proc.EvaluateFile(spec with { SourceCrs = "x" }, Crs("5897", "VN105.5"), "f", "dwg", meta);
        Assert.Contains(c2, c => c.Code == "DRAWING_UNIT_UNKNOWN" && c.Blocking);
    }

    [Fact]
    public async Task Fitted_rigid_parameters_require_independent_check_points()
    {
        var proc = Proc();
        var spec = new GcSpecIn { Mode = GcModes.Rigid2D, FitFromPoints = true, Outputs = ["dwg"],
            ControlPoints = [new("A", 0, 0, 100, 100), new("B", 10, 0, 110, 100), new("C", 0, 10, 100, 110)] };
        var (_, checks) = await proc.BuildAsync(spec, default);
        Assert.Contains(checks, c => c.Code == "CHECK_POINTS_REQUIRED" && c.Blocking);
        var (t2, c3) = await proc.BuildAsync(spec with { CheckPoints = [new("K", 5, 5, 105, 105)] }, default);
        Assert.NotNull(t2); Assert.DoesNotContain(c3, c => c.Blocking);
    }

    [Fact]
    public void Dbscl_region_requires_explicit_datum_operation_confirmation()
    {
        var proc = Proc();
        var src = GeodesyTests.Crs("5897"); var w = GeodesyTests.Crs("4326");
        var t = new GcTransform { Mode = GcModes.CrsOperation, Op = CrsOperation.Create(src, w).Op, Source = src, Target = w, Datum = DatumOperations.Find("EPSG:6960"), SourceToWgs = CrsOperation.Create(src, w).Op, TargetToWgs = null };
        // khung TP.HCM theo VN-2000 L0 = 105° (E ≈ 685 km, N ≈ 1 192 km)
        var meta = new JsonObject { ["bbox"] = new JsonArray(685000.0, 1192000.0, 686000.0, 1193000.0), ["unitToMetre"] = 1.0, ["inventory"] = new JsonObject() };
        var checks = proc.EvaluateFile(new GcSpecIn { Mode = GcModes.CrsOperation, Outputs = ["dwg"] }, t, "f", "dwg", meta);
        Assert.Contains(checks, c => c.Code == "DATUM_OPERATION_REGION" && c.Message.Contains("EPSG:5194") && !c.Blocking);
    }

    [Fact]
    public void Sniff_rejects_fake_extension_and_zip_bomb_and_dtd()
    {
        var fake = Path.Combine(_dir, "x.dwg"); File.WriteAllText(fake, "hello");
        Assert.False(GcStorage.Matches("dwg", GcStorage.Sniff(fake).Detected));
        var real = SampleDwg();
        Assert.True(GcStorage.Matches("dwg", GcStorage.Sniff(real).Detected));
        // zip có mục "../" → từ chối
        var zp = Path.Combine(_dir, "bad.kmz");
        using (var z = ZipFile.Open(zp, ZipArchiveMode.Create)) { using var s = z.CreateEntry("../evil.kml").Open(); s.Write("<kml/>"u8); }
        using (var fs = File.OpenRead(zp)) Assert.Throws<GcSecurityException>(() => KmlIO.ReadKmz(fs, new FeatureStats(), new ZipLimits()));
        // zip bomb: tỷ lệ nén cực lớn
        var bomb = Path.Combine(_dir, "bomb.kmz");
        using (var z = ZipFile.Open(bomb, ZipArchiveMode.Create)) { using var s = z.CreateEntry("doc.kml", CompressionLevel.SmallestSize).Open(); var zero = new byte[1 << 20]; for (int i = 0; i < 40; i++) s.Write(zero); }
        using (var fs = File.OpenRead(bomb)) Assert.Throws<GcSecurityException>(() => KmlIO.ReadKmz(fs, new FeatureStats(), new ZipLimits()));
        // XML có DTD/thực thể ngoài → không xử lý
        var xxe = "<?xml version=\"1.0\"?><!DOCTYPE kml [<!ENTITY x SYSTEM \"file:///etc/passwd\">]><kml xmlns=\"http://www.opengis.net/kml/2.2\"><Placemark><name>&x;</name></Placemark></kml>";
        using var ms = new MemoryStream(Encoding.UTF8.GetBytes(xxe));
        Assert.Throws<GcFileException>(() => KmlIO.Read(ms, new FeatureStats()));
    }

    [Fact]
    public void Safe_relative_dir_strips_traversal()
    {
        Assert.Equal("a/b", GcStorage.SafeRelativeDir("../a/./b/.."));
        Assert.Equal("C_/x", GcStorage.SafeRelativeDir("C:/x"));
        Assert.Null(GcStorage.SafeRelativeDir("../.."));
    }
}
