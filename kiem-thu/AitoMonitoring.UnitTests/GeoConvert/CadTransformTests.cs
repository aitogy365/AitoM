using ACadSharp;
using ACadSharp.Entities;
using ACadSharp.IO;
using ACadSharp.Tables;
using ACadSharp.Types.Units;
using AitoMonitoring.Domain.GeoConvert;
using AitoMonitoring.Infrastructure.GeoConvert;
using CSMath;
using Xunit;

namespace AitoMonitoring.UnitTests.GeoConvert;

/// <summary>
/// Bảo toàn đối tượng DWG (CAD-001…CAD-008): bản vẽ tổng hợp đủ loại (LINE, ARC, CIRCLE, ELLIPSE, LWPOLYLINE có bulge, POLYLINE 2D/3D, SPLINE, TEXT xoay,
/// MTEXT, INSERT xoay + scale không đều + thuộc tính, khối lồng, HATCH, DIMENSION, LEADER, POINT, đối tượng lật −Z) → biến đổi → GHI DWG → ĐỌC LẠI → đối chiếu.
/// </summary>
public class CadTransformTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("gc-cad-").FullName;
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }
    private const double D = Math.PI / 180;

    public static CadDocument Sample()
    {
        var doc = new CadDocument(ACadVersion.AC1032);
        doc.Header.InsUnits = UnitsType.Meters;
        var lay = new Layer("MOC_KHONG_CHE") { Color = new Color(1) }; doc.Layers.Add(lay);
        var m = doc.Entities;
        m.Add(new Line(new XYZ(536500, 2197500, 12.5), new XYZ(536600, 2197500, 12.5)) { Layer = lay });
        m.Add(new Arc { Center = new XYZ(536550, 2197550, 0), Radius = 10, StartAngle = 0, EndAngle = 90 * D });
        m.Add(new Circle { Center = new XYZ(536520, 2197520, 0), Radius = 5 });
        m.Add(new Ellipse { Center = new XYZ(536530, 2197560, 0), MajorAxisEndPoint = new XYZ(8, 0, 0), RadiusRatio = 0.5, StartParameter = 0, EndParameter = 2 * Math.PI });
        m.Add(new TextEntity { Value = "Mốc A", InsertPoint = new XYZ(536510, 2197510, 0), Height = 2.5, Rotation = 10 * D });
        m.Add(new MText { Value = "Ghi chú công trình", InsertPoint = new XYZ(536530, 2197510, 0), Height = 2, RectangleWidth = 30 });
        m.Add(new Point(new XYZ(536505, 2197505, 7.25)));
        var lw = new LwPolyline { IsClosed = false };
        lw.Vertices.Add(new LwPolyline.Vertex(new XY(536500, 2197600)) { Bulge = 0.5 });
        lw.Vertices.Add(new LwPolyline.Vertex(new XY(536510, 2197600)));
        lw.Vertices.Add(new LwPolyline.Vertex(new XY(536510, 2197610)));
        m.Add(lw);
        // đối tượng lật (pháp tuyến −Z): tâm OCS (−536540, 2197540) ≡ WCS (536540, 2197540)
        m.Add(new Circle { Center = new XYZ(-536540, 2197540, 0), Radius = 3, Normal = new XYZ(0, 0, -1) });
        var p3 = new Polyline3D(); p3.Vertices.Add(new Vertex3D(new XYZ(536500, 2197650, 1))); p3.Vertices.Add(new Vertex3D(new XYZ(536520, 2197660, 2))); m.Add(p3);
        var sp = new Spline { Degree = 3 };
        foreach (var (x, y) in new[] { (0.0, 0.0), (5.0, 10.0), (15.0, 10.0), (20.0, 0.0) }) sp.ControlPoints.Add(new XYZ(536560 + x, 2197620 + y, 0));
        sp.Knots.AddRange([0, 0, 0, 0, 1, 1, 1, 1]); m.Add(sp);
        // khối lồng + thuộc tính
        var inner = new BlockRecord("KHOI_TRONG"); inner.Entities.Add(new Circle { Center = XYZ.Zero, Radius = 0.5 }); doc.BlockRecords.Add(inner);
        var outer = new BlockRecord("MOC"); outer.Entities.Add(new Line(XYZ.Zero, new XYZ(1, 0, 0))); outer.Entities.Add(new Insert(inner) { InsertPoint = new XYZ(1, 0, 0) });
        outer.Entities.Add(new AttributeDefinition { Tag = "TEN", Value = "?", Height = 1 });
        doc.BlockRecords.Add(outer);
        var ins = new Insert(outer) { InsertPoint = new XYZ(536570, 2197510, 0), Rotation = 20 * D, XScale = 2, YScale = 1 };
        ins.Attributes.Add(new AttributeEntity { Tag = "TEN", Value = "M8", InsertPoint = new XYZ(536571, 2197511, 0), Height = 1, Rotation = 20 * D });
        m.Add(ins);
        var h = new Hatch { IsSolid = true };
        var path = new Hatch.BoundaryPath();
        var hp = new Hatch.BoundaryPath.Polyline { IsClosed = true };
        hp.Vertices.AddRange([new XYZ(536580, 2197580, 0), new XYZ(536590, 2197580, 0), new XYZ(536590, 2197590, 0), new XYZ(536580, 2197590, 0)]);
        path.Edges.Add(hp);
        h.Paths.Add(path); m.Add(h);
        m.Add(new DimensionAligned(new XYZ(536500, 2197490, 0), new XYZ(536600, 2197490, 0)) { Offset = 5 });
        var ld = new Leader(); ld.Vertices.Add(new XYZ(536600, 2197600, 0)); ld.Vertices.Add(new XYZ(536610, 2197610, 0)); m.Add(ld);
        return doc;
    }

    private string Save(CadDocument doc, string name) { var p = Path.Combine(_dir, name); DwgWriter.Write(p, doc); return p; }

    [Fact]
    public void Rigid_rotation_updates_every_orientation_correctly_and_survives_write_reread()
    {
        var src = Save(Sample(), "goc.dwg");
        var (doc, _, _, _) = CadIO.Read(src, false);
        var t = new Similarity2D(536550, 2197550, 100.25, -50.5, 28.6479, "CCW", 1);
        var stats = new CadTransformer(t, 1, 0.001).Run(doc);
        Assert.Empty(stats.Unsupported);
        var outp = Path.Combine(_dir, "xoay.dwg"); CadIO.WriteDwg(doc, outp);
        var (r, _, _, _) = CadIO.Read(outp, false);
        var text = r.Entities.OfType<TextEntity>().Single(x => x is not AttributeBase);
        Assert.Equal(10 + 28.6479, text.Rotation / D, 6);                       // CRS-004: không ép về 0, không sai dấu
        var mt = r.Entities.OfType<MText>().Single();
        Assert.Equal(28.6479, Math.Atan2(mt.AlignmentPoint.Y, mt.AlignmentPoint.X) / D, 6);
        var insr = r.Entities.OfType<Insert>().Single();
        Assert.Equal(20 + 28.6479, insr.Rotation / D, 6);
        Assert.Equal(2, insr.XScale, 9); Assert.Equal(1, insr.YScale, 9);      // scale không đều giữ nguyên
        // INSERT tự sinh ATTRIB từ ATTDEF (góc 0) + ATTRIB "M8" góc 20° – mỗi cái quay thêm đúng θ
        Assert.Equal(20 + 28.6479, insr.Attributes.Single(a => a.Value == "M8").Rotation / D, 6);
        Assert.All(insr.Attributes.Where(a => a.Value != "M8"), a => Assert.Equal(28.6479, a.Rotation / D, 6));
        var arc = r.Entities.OfType<Arc>().Single();
        Assert.Equal(28.6479, arc.StartAngle / D, 6); Assert.Equal(90 + 28.6479, arc.EndAngle / D, 6);
        // điểm: đúng công thức ICD; Z giữ nguyên
        var line = r.Entities.OfType<Line>().Single();
        var e = t.Apply(536500, 2197500);
        Assert.Equal(e.X, line.StartPoint.X, 6); Assert.Equal(e.Y, line.StartPoint.Y, 6); Assert.Equal(12.5, line.StartPoint.Z);
        Assert.Equal(7.25, r.Entities.OfType<Point>().Single().Location.Z);
        // đối tượng lật −Z: tâm WCS phải đi theo phép biến đổi
        var flipped = r.Entities.OfType<Circle>().Single(c => c is not Arc && c.Normal.Z < 0);
        var fe = t.Apply(536540, 2197540);
        Assert.Equal(fe.X, -flipped.Center.X, 6); Assert.Equal(fe.Y, flipped.Center.Y, 6);
        // khoảng cách bảo toàn (phép cứng)
        Assert.Equal(100, Math.Sqrt(Math.Pow(line.EndPoint.X - line.StartPoint.X, 2) + Math.Pow(line.EndPoint.Y - line.StartPoint.Y, 2)), 9);
        // hatch, leader, spline, dimension
        var hv = ((Hatch.BoundaryPath.Polyline)r.Entities.OfType<Hatch>().Single().Paths[0].Edges[0]).Vertices[0];
        var he = t.Apply(536580, 2197580); Assert.Equal(he.X, hv.X, 6); Assert.Equal(he.Y, hv.Y, 6);
        var dim = r.Entities.OfType<DimensionAligned>().Single(); Assert.Equal(100, dim.Measurement, 6);
        // xác minh độc lập (đọc lại cả nguồn và đích)
        var v = CadVerifier.Verify(src, false, outp, false, t, 1, stats, 0.001);
        Assert.True(v.Reopened);
        Assert.Empty(v.Problems);
        Assert.True(v.PointsChecked >= 8);
        Assert.True(v.MaxPointError < 1e-6);
    }

    [Fact]
    public void Clockwise_input_angle_is_applied_as_negative_CAD_rotation()
    {
        var (doc, _, _, _) = CadIO.Read(Save(Sample(), "a.dwg"), false);
        new CadTransformer(new Similarity2D(0, 0, 0, 0, 15, "CW", 1), 1, 0.001).Run(doc);
        Assert.Equal(10 - 15, doc.Entities.OfType<TextEntity>().Single(x => x is not AttributeBase).Rotation / D, 6);
    }

    [Fact]
    public void Projection_change_vn2000_meridians_moves_points_exactly_and_rotates_by_local_convergence()
    {
        var src = Save(Sample(), "goc.dwg");
        var (doc, _, _, _) = CadIO.Read(src, false);
        var op = CrsOperation.Create(GeodesyTests.Crs("5897"), GeodesyTests.Crs("VN105.5")).Op!;
        var t = new CrsPlaneTransform(op);
        var stats = new CadTransformer(t, 1, 0.001).Run(doc);
        var outp = Path.Combine(_dir, "tm.dwg"); CadIO.WriteDwg(doc, outp);
        var (r, _, _, _) = CadIO.Read(outp, false);
        var line = r.Entities.OfType<Line>().Single();
        var e = op.Apply(536500, 2197500);
        Assert.Equal(e.X, line.StartPoint.X, 6); Assert.Equal(e.Y, line.StartPoint.Y, 6);
        // góc quay cục bộ = hướng ảnh của vectơ đơn vị
        var a = op.Apply(536510, 2197510); var b = op.Apply(536511, 2197510);
        var conv = Math.Atan2(b.Y - a.Y, b.X - a.X) / D;
        var text = r.Entities.OfType<TextEntity>().Single(x => x is not AttributeBase);
        Assert.Equal(10 + conv, text.Rotation / D, 5);
        Assert.True(stats.MaxDeviation < 0.001, $"lệch {stats.MaxDeviation}");
        var v = CadVerifier.Verify(src, false, outp, false, t, 1, stats, 0.001);
        Assert.Empty(v.Problems);
    }

    [Fact]
    public void Millimetre_drawing_is_converted_through_metres()
    {
        var doc0 = Sample();
        foreach (var l in doc0.Entities.OfType<Line>()) { l.StartPoint = new XYZ(l.StartPoint.X * 1000, l.StartPoint.Y * 1000, 0); l.EndPoint = new XYZ(l.EndPoint.X * 1000, l.EndPoint.Y * 1000, 0); }
        var (doc, _, _, _) = CadIO.Read(Save(doc0, "mm.dwg"), false);
        var op = CrsOperation.Create(GeodesyTests.Crs("5897"), GeodesyTests.Crs("VN105.5")).Op!;
        new CadTransformer(new CrsPlaneTransform(op), 0.001, 1).Run(doc);
        var line = doc.Entities.OfType<Line>().Single();
        var e = op.Apply(536500, 2197500);
        Assert.Equal(e.X * 1000, line.StartPoint.X, 3); Assert.Equal(e.Y * 1000, line.StartPoint.Y, 3);
    }

    [Fact]
    public void Tight_tolerance_densifies_arcs_with_id_map_and_generated_segments()
    {
        var (doc, _, _, _) = CadIO.Read(Save(Sample(), "a.dwg"), false);
        // phép chiếu với kinh tuyến trục xa (102°) → biến dạng lớn hơn; dung sai cực nhỏ 1e-7 m buộc rời rạc
        var op = CrsOperation.Create(GeodesyTests.Crs("5897"), GeodesyTests.Crs("3406")).Op!;
        var stats = new CadTransformer(new CrsPlaneTransform(op), 1, 1e-7).Run(doc);
        Assert.NotEmpty(stats.IdMap);
        Assert.True(stats.GeneratedSegments > 0);
        Assert.All(stats.IdMap, m => Assert.False(string.IsNullOrEmpty(m.To)));
    }

    [Fact]
    public void Inventory_counts_types_layers_blocks_and_requires_units_when_missing()
    {
        var d = Sample(); d.Header.InsUnits = UnitsType.Unitless;
        var (doc, pe, po, _) = CadIO.Read(Save(d, "u.dwg"), false);
        var inv = CadIO.Inspect(doc, pe, po);
        Assert.Equal(1, inv.EntityTypeCounts["INSERT"]);
        Assert.True(inv.LayerCounts.ContainsKey("0"));
        Assert.Contains(inv.Warnings, w => w.Contains("đơn vị"));
        Assert.NotNull(inv.Bbox);
        Assert.True(inv.Bbox![0] > 536000 && inv.Bbox[3] < 2198000);
    }

    [Fact]
    public void Dxf_output_reopens()
    {
        var (doc, _, _, _) = CadIO.Read(Save(Sample(), "a.dwg"), false);
        new CadTransformer(new Similarity2D(0, 0, 10, 10, 5, "CCW", 1), 1, 0.001).Run(doc);
        var p = Path.Combine(_dir, "o.dxf"); CadIO.WriteDxf(doc, p);
        var (r, _, _, _) = CadIO.Read(p, true);
        Assert.Equal(doc.Entities.Count(), r.Entities.Count());
    }
}
