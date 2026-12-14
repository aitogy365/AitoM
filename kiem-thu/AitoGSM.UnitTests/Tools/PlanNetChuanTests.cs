using System.Globalization;
using AitoMonitoring.Domain.Tools;
using Xunit.Abstractions;

namespace AitoMonitoring.UnitTests.Tools;

/// <summary>
/// Chế độ CHUẨN của bình sai (chủ dự án 11/12/2026: "cập nhật toàn bộ lõi Bình sai để đáp ứng đúng – đầy đủ theo chuẩn quốc tế và Việt Nam";
/// sửa trước ở AitoMap – docs/van-de-binh-sai/SUA_LOI_BINH_SAI.md, bản C++ và C# trùng từng bit qua tests\oracle\NetOracle của AitoMap).
/// Lưới mô phỏng MauChuan/mo_phong.txt sinh từ PROJ (AitoMap tools/binh_sai/sinh_luoi_mo_phong.py): toạ độ lưới đúng biết trước → góc = hiệu phương vị
/// đường trắc địa, cạnh nghiêng = dây cung không gian giữa hai mốc ở độ cao h, thiên đỉnh hình học − k·S/2R, phương vị trắc địa. Bình sai đúng phải trả
/// lại toạ độ ban đầu. Cách cũ (Legacy) sai 38 mm – 1,9 m trên cùng số liệu.
/// </summary>
public sealed class PlanNetChuanTests(ITestOutputHelper log)
{
    private sealed record Sim(string Name, string Proj, string Surface, double MeanH, List<PnPoint> Truth, List<string> Known, List<PnAngle> A, List<PnDist> D, List<PnAzimuth> Z);

    private static List<Sim> Load()
    {
        var inv = CultureInfo.InvariantCulture; var v = new List<Sim>();
        foreach (var l in File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Tools", "MauChuan", "mo_phong.txt")))
        {
            if (l.Length == 0 || l[0] == '#') continue;
            var t = l.Split('\t');
            switch (t[0])
            {
                case "CASE": v.Add(new Sim(t[1], t[2], t[4], double.Parse(t[5], inv), [], [], [], [], [])); break;
                case "P": v[^1].Truth.Add(new PnPoint(t[1], double.Parse(t[2], inv), double.Parse(t[3], inv))); if (t[5] == "1") v[^1].Known.Add(t[1]); break;
                case "A": v[^1].A.Add(new PnAngle(t[1], t[2], t[3], double.Parse(t[4], inv))); break;
                case "D": v[^1].D.Add(new PnDist(t[1], t[2], double.Parse(t[3], inv), null, double.Parse(t[4], inv))); break;
                case "Z": v[^1].Z.Add(new PnAzimuth(t[1], t[2], double.Parse(t[3], inv))); break;
            }
        }
        return v;
    }
    private static PnOptions Opt(Sim c, bool legacy = false) => new(SigmaAngleSec: 2, DistAMm: 2, DistBPpm: 2, SigmaAzSec: 2, Projection: c.Proj, Surface: c.Surface,
        MeanHeightM: c.MeanH, Slope: true, RefractionK: 0.13, AzimuthGeodetic: true, Legacy: legacy);
    private static List<PnPoint> KnownOf(Sim c) => c.Truth.Where(p => c.Known.Contains(p.Point)).ToList();
    private static double Err(Sim c, PnResult r) => r.Points.Max(p => { var t = c.Truth.Single(q => q.Point == p.Point); return Math.Sqrt((p.X - t.X) * (p.X - t.X) + (p.Y - t.Y) * (p.Y - t.Y)); });

    [Fact]
    public void Luoi_mo_phong_tra_lai_toa_do_dung()
    {
        foreach (var c in Load())
        {
            var r = PlanNet.Adjust(KnownOf(c), c.A, c.D, c.Z, Opt(c));
            var e = Err(c, r); var eOld = Err(c, PlanNet.Adjust(KnownOf(c), c.A, c.D, c.Z, Opt(c, legacy: true)));
            log.WriteLine($"{c.Name}: {e * 1000:0.00} mm (cách cũ {eOld * 1000:0.0} mm), Σr = {r.Tests!.Sum(t => t.R):0.000000} / {r.Dof}, {r.Ellipsoid}");
            Assert.True(r.Standard);
            Assert.True(e < 0.002, $"{c.Name}: {e * 1000:0.00} mm");
            Assert.Equal(r.Dof, r.Tests!.Sum(t => t.R), 6);
            Assert.All(r.Points, p => Assert.True(Math.Abs(p.Ea * p.Ea + p.Eb * p.Eb - p.Mp * p.Mp) < 1e-12 && p.Ea >= Math.Max(p.Mx, p.My) - 1e-12));
        }
    }

    [Fact]
    public void Baarda_chi_dung_goc_cai_sai_12_giay()
    {
        var c = Load()[0];
        var rnd = new Random(4242);
        double N() => Math.Sqrt(-2 * Math.Log(1 - rnd.NextDouble())) * Math.Cos(2 * Math.PI * rnd.NextDouble());
        var a = c.A.Select((x, i) => x with { ValueDeg = x.ValueDeg + (N() * 2 + (i == 7 ? 12 : 0)) / 3600 }).ToList();
        var d = c.D.Select(x => x with { ValueM = x.ValueM + N() * (2 + 2 * x.ValueM / 1000) / 1000 }).ToList();
        var r = PlanNet.Adjust(KnownOf(c), a, d, c.Z, Opt(c));
        var top = r.Tests!.MaxBy(t => Math.Abs(t.W))!;
        log.WriteLine($"{top.Label}: w = {top.W:0.00}, r = {top.R:0.00}, MDB = {top.Mdb:0.0}″");
        Assert.Equal("ANGLE", top.Kind); Assert.Equal(7, top.Index); Assert.True(top.Outlier);
        Assert.Contains(r.Warnings, w => w.Contains("Baarda"));
    }

    [Fact]
    public void Do_cao_baarda_va_chi2()
    {
        double[] H = [10.0, 12.345, 15.678, 11.111, 9.876];
        int[][] ed = [[0, 1], [1, 2], [2, 3], [3, 4], [4, 0], [1, 3], [0, 2], [2, 4]];
        var obs = ed.Select((e, i) => new LnObs("M" + e[0], "M" + e[1], H[e[1]] - H[e[0]] + (i == 3 ? 0.040 : 0), 1.0 + 0.3 * i)).ToList();
        var r = LevelNet.Adjust(obs, [new("M0", 10.0)], null, new LnOptions(ByStation: false, ClosureCoef: 4, AutoRoutes: false, CheckInvalid: false));
        var top = r.Tests!.MaxBy(t => Math.Abs(t.W))!;
        Assert.True(r.Standard);
        Assert.Equal(r.Dof, r.Tests!.Sum(t => t.R), 6);
        Assert.Equal(3, top.Index); Assert.True(top.Outlier);
        Assert.False(r.Global!.Ok);
    }
}
