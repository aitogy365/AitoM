using System.IO.Compression;
using System.Text.Json;
using ACadSharp;
using ACadSharp.Entities;
using ACadSharp.IO;
using ACadSharp.Tables;
using ACadSharp.Types.Units;
using AitoGSM.Infrastructure.Drawing;
using CSMath;

namespace AitoGSM.UnitTests.GeoConvert;

/// <summary>Giai đoạn D – Đồ họa kiểu CAD (15/12/2026): DWG → dữ liệu vector gọn đơn vị mét, theo lớp, có chữ; nén gzip.</summary>
public sealed class DrawingConverterTests
{
    private static string SampleDwg(UnitsType units, double scale)
    {
        var doc = new CadDocument(ACadVersion.AC1032);
        doc.Header.InsUnits = units;
        var dap = new Layer("DAP") { Color = new Color(3) };
        doc.Layers.Add(dap);
        doc.Entities.Add(new Line(new XYZ(536500 * scale, 2197500 * scale, 0), new XYZ(536600 * scale, 2197500 * scale, 0)) { Layer = dap });
        var pl = new LwPolyline { IsClosed = true, Layer = dap };
        foreach (var (x, y) in new[] { (536500.0, 2197500.0), (536550.0, 2197500.0), (536550.0, 2197540.0) })
            pl.Vertices.Add(new LwPolyline.Vertex(new XY(x * scale, y * scale)));
        doc.Entities.Add(pl);
        doc.Entities.Add(new TextEntity { Value = "PZ-01", InsertPoint = new XYZ(536510 * scale, 2197510 * scale, 0), Height = 2 * scale });
        var path = Path.Combine(Path.GetTempPath(), $"aito-drw-{Guid.NewGuid():N}.dwg");
        using (var fs = File.Create(path)) DwgWriter.Write(fs, doc);
        return path;
    }

    [Fact]
    public void Dwg_Millimetres_ToMetres_LayersTextsBbox()
    {
        var path = SampleDwg(UnitsType.Millimeters, 1000);
        try
        {
            var r = DrawingConverter.Convert(path, dxf: false);
            Assert.Equal(0.001, r.UnitToMetre, 9);
            var v = r.Vector;
            Assert.Contains(v.Layers, l => l.Name == "DAP" && l.Aci == 3 && l.Count == 2);
            Assert.Contains(v.Items, i => i.Kind == "L" && i.Points.SequenceEqual(new[] { 536500.0, 2197500.0, 536600.0, 2197500.0 }));
            Assert.Contains(v.Items, i => i.Kind == "G" && i.Points.Length >= 8);
            Assert.Contains(v.Items, i => i.Kind == "T" && i.Text == "PZ-01" && Math.Abs(i.Points[0] - 536510) < 1e-6);
            Assert.Equal(new[] { 536500.0, 2197500.0, 536600.0, 2197540.0 }, v.Bbox);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Pack_IsGzipJson_WithShortKeys()
    {
        var path = SampleDwg(UnitsType.Meters, 1);
        try
        {
            var bytes = DrawingConverter.Pack(DrawingConverter.Convert(path, false).Vector);
            using var gz = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress);
            var doc = JsonDocument.Parse(gz).RootElement;
            Assert.True(doc.GetProperty("items").GetArrayLength() >= 3);
            Assert.Equal("DAP", doc.GetProperty("layers")[doc.GetProperty("items")[0].GetProperty("l").GetInt32()].GetProperty("n").GetString());
        }
        finally { File.Delete(path); }
    }
}
