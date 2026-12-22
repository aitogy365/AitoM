using System.Text.Json;
using AitoGSM.Domain.Tools;
using Xunit.Abstractions;

namespace AitoGSM.UnitTests.Tools;

/// <summary>
/// Bình sai lưới độ cao kiểu HHMaps (chủ dự án 28/11/2026): đối chiếu TỪNG SỐ với hai báo cáo HHMaps 2019 của cùng một lưới
/// (4 mốc chuẩn MC1–MC4, 81 điểm, 113 chênh cao đo theo trạm – MauHhmaps/hhmaps-*.json trích từ báo cáo) và ví dụ Phụ lục G TCVN 9360:2024.
/// Trị đo trong báo cáo đã làm tròn 0,1 mm nên so trong phạm vi làm tròn.
/// </summary>
public sealed class LevelNetHhmapsTests(ITestOutputHelper log)
{
    private sealed record Fx(List<FxH> Fixed, List<FxP> Heights, List<FxO> Obs, List<FxR> Routes, List<FxS> Stability, JsonElement Summary);
    private sealed record FxH(string Point, double H);
    private sealed record FxP(string Point, double H, double SigmaMm);
    private sealed record FxO(string From, string To, double Dh, double V, double Adj, double SigmaMm, int N);
    private sealed record FxR(List<string> Points, int Stations, int Segments, double Wh, double Limit);
    private sealed record FxS(string Point, double H, double DevMm, double SigmaMm, string Status);

    private static Fx Load(string name) => JsonSerializer.Deserialize<Fx>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Tools", "MauHhmaps", name)),
        new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

    // độ cao mốc chuẩn đúng như nhập trong HHMaps (ảnh 6.1) – báo cáo chỉ in 4 số lẻ
    private static readonly Dictionary<string, double> Mc = new() { ["MC2"] = 5.16158, ["MC3"] = 4.87284, ["MC4"] = 4.99466 };

    private static LnResult Run(Fx fx, bool free, double mc1, double coef, double s = 1.0) =>
        LevelNet.Adjust([.. fx.Obs.Select(o => new LnObs(o.From, o.To, o.Dh, o.N))],
            [new("MC2", Mc["MC2"]), new("MC3", Mc["MC3"]), new("MC4", Mc["MC4"]), new("MC1", mc1)],
            [.. fx.Routes.Select(r => new LnRoute(r.Points))], new LnOptions(free, true, coef, s));

    private double Kb = 1;

    private void Compare(Fx fx, LnResult r)
    {
        var pts = r.Points.ToDictionary(p => p.Point);
        double dh = 0, ds = 0;
        foreach (var e in fx.Heights)
        {
            var p = pts[e.Point];
            dh = Math.Max(dh, Math.Abs(p.HM - e.H)); ds = Math.Max(ds, Math.Abs(p.SigmaMm - e.SigmaMm));
        }
        double dv = 0, dso = 0;
        for (var i = 0; i < fx.Obs.Count; i++)
        {
            var e = fx.Obs[i]; var x = r.Residuals[i];
            dv = Math.Max(dv, Math.Abs(x.VM - e.V)); dso = Math.Max(dso, Math.Abs(x.SigmaMm - e.SigmaMm));
        }
        double dw = 0, dl = 0;
        for (var i = 0; i < fx.Routes.Count; i++)
        {
            var e = fx.Routes[i]; var x = r.Routes[i];
            Assert.Equal(e.Stations, (int)Math.Round(x.SumWeight));
            Assert.Equal(e.Segments, x.Segments);
            dw = Math.Max(dw, Math.Abs(x.WhMm!.Value - e.Wh)); dl = Math.Max(dl, Math.Abs(x.LimitMm - e.Limit));
        }
        // Báo cáo in trị đo đến 0,1 mm (số liệu gốc nhập 0,01 mm) → Mo tính lại từ trị đo đã làm tròn bị nhiễu. Kiểm đúng mô hình bằng TRỌNG SỐ ĐẢO:
        // lấy Mo mà HHMaps đã dùng (suy từ chính các sai số độ cao trong báo cáo) → mọi sai số độ cao, chênh cao phải trùng đến mức làm tròn 0,005 mm,
        // và Mo đó làm tròn phải đúng số in trong báo cáo.
        var moHh = fx.Summary.GetProperty("mo").GetDouble();
        var kb = fx.Heights.Sum(e => e.SigmaMm * pts[e.Point].SigmaMm) / fx.Heights.Sum(e => pts[e.Point].SigmaMm * pts[e.Point].SigmaMm);
        var qs = fx.Heights.Max(e => Math.Abs(pts[e.Point].SigmaMm * kb - e.SigmaMm));
        var qo = fx.Obs.Select((e, i) => Math.Abs(r.Residuals[i].SigmaMm * kb - e.SigmaMm)).Max();
        log.WriteLine($"Mo (trị đo làm tròn) {r.Mo:0.0000} · Mo HHMaps suy ra {kb * r.Mo:0.0000} (in {moHh}) · σH lệch {qs:0.0000} · σΔh lệch {qo:0.0000} mm · " +
                      $"H lệch {dh * 1000:0.000} mm · v lệch {dv * 1000:0.000} mm · Wh lệch {dw:0.000} · Wh(gh) lệch {dl:0.000}");
        Assert.Equal(moHh, Math.Round(kb * r.Mo, 2));
        Assert.InRange(qs, 0, 0.0055);
        Assert.InRange(qo, 0, 0.0055);
        Assert.InRange(dh, 0, 0.00015);   // độ cao: trong phạm vi nhiễu làm tròn trị đo
        Assert.InRange(dv, 0, 0.00012);
        Assert.InRange(dl, 0, 0.0051);    // hạn sai khép: đúng tuyệt đối
        Assert.InRange(dw, 0, 0.35);      // sai số khép: tổng các trị đo đã làm tròn 0,1 mm
        Assert.Equal(fx.Summary.GetProperty("maxH")[0].GetString(), r.MaxH!.Point);
        Assert.Equal(fx.Summary.GetProperty("minH")[0].GetString(), r.MinH!.Point);
        Kb = kb;
    }

    [Fact]
    public void PhuThuoc_KhopBaoCaoHhmaps()
    {
        var fx = Load("hhmaps-phu-thuoc.json");
        var r = Run(fx, free: false, mc1: 5.0, coef: 2);
        Assert.Equal((4, 81, 113), (r.Benchmarks, r.NewPoints, r.Observations));
        Compare(fx, r);
        Assert.All(r.Routes, x => Assert.True(x.Ok));
    }

    [Fact]
    public void TuDo_OnDinhMocChuan_KhopBaoCaoHhmaps()
    {
        var fx = Load("hhmaps-tu-do.json");
        var r = Run(fx, free: true, mc1: 5.5, coef: 0.5, s: 1.0);
        Compare(fx, r);
        foreach (var e in fx.Stability)
        {
            var s = r.Stability.Single(x => x.Point == e.Point);
            log.WriteLine($"{e.Point}: H {s.HM:0.0000}/{e.H} · lệch {s.DevMm:0.00}/{e.DevMm} · σ {s.SigmaMm:0.00}/{e.SigmaMm} · {s.Status}/{e.Status}");
            Assert.Equal(e.Status, s.Status);
            Assert.InRange(Math.Abs(s.DevMm - e.DevMm), 0, 0.15);
            Assert.InRange(Math.Abs(s.SigmaMm * Kb - e.SigmaMm), 0, 0.0055);
        }
        Assert.Equal((3, 1), (r.Stable, r.Unstable));
        // tuyến 29, 32 nối hai mốc chuẩn: HHMaps báo «vượt hạn» vì MC1 lún – đó là chuyển dịch thật của mốc, không phải sai số đo.
        // TL-12 (22/12/2026): lưới tự do chỉ so sánh chu kỳ (W vẫn khớp số HHMaps), không kết luận đạt / không đạt, không nêu đoạn nghi ngờ.
        foreach (var k in new[] { 28, 29, 30, 31 })
        {
            Assert.Equal("COMPARE", r.Routes[k].Kind);
            Assert.True(r.Routes[k].Ok);
            Assert.Empty(r.Routes[k].Suspects);
        }
        Assert.All(r.Routes.Take(28), x => Assert.Equal("LOOP", x.Kind));
    }

    /// <summary>Phụ lục G TCVN 9360:2024: 3 mốc, mỗi chu kỳ bình sai tự do định vị theo độ cao chu kỳ 0, S = 0,9 mm.</summary>
    [Theory]
    [InlineData(1, -0.26169, -0.15911, 0.42118, 10.42087, 10.15911, 9.99986, "STABLE", "STABLE", "STABLE")]
    [InlineData(2, -0.26183, -0.15955, 0.42101, 10.42092, 10.15916, 9.99975, "STABLE", "STABLE", "STABLE")]
    [InlineData(3, -0.26168, -0.16066, 0.42209, 10.42074, 10.15910, 9.99854, "STABLE", "STABLE", "SUBSIDENCE")]
    public void TcvnPhuLucG_DanhGiaOnDinhMocChuan(int cycle, double d12, double d23, double d31, double h1, double h2, double h3, string s1, string s2, string s3)
    {
        Assert.Equal(0.894, LevelNet.StabilityCriterion(1.0), 3);   // cấp I: |S| ≤ 0,9 mm
        LnObs[] c0 = [new("R1", "R2", -0.26132, 3), new("R2", "R3", -0.15905, 6), new("R3", "R1", 0.42081, 7)];
        var r0 = LevelNet.Adjust(c0, [new("R3", 10.0)], null, new LnOptions(false, true, 0.3, AutoRoutes: false));
        var h0 = r0.Points.ToDictionary(p => p.Point, p => p.HM);
        h0["R3"] = 10.0;
        Assert.InRange(Math.Abs(h0["R1"] - 10.42062), 0, 0.000006); Assert.InRange(Math.Abs(h0["R2"] - 10.15922), 0, 0.000006);    // Bảng G.2
        var r = LevelNet.Adjust([new("R1", "R2", d12, 3), new("R2", "R3", d23, 6), new("R3", "R1", d31, 7)],
            [new("R1", h0["R1"]), new("R2", h0["R2"]), new("R3", h0["R3"])], null, new LnOptions(true, true, 0.3, 0.9, AutoRoutes: false));
        var st = r.Stability.ToDictionary(x => x.Point);
        log.WriteLine($"chu kỳ {cycle}: {string.Join(" · ", r.Stability.Select(x => $"{x.Point} {x.HM:0.00000} {x.DevMm:0.00} {x.Code}"))}");
        Assert.InRange(Math.Abs(st["R1"].HM - h1), 0, 0.000015); Assert.InRange(Math.Abs(st["R2"].HM - h2), 0, 0.000015); Assert.InRange(Math.Abs(st["R3"].HM - h3), 0, 0.000015);
        Assert.Equal((s1, s2, s3), (st["R1"].Code, st["R2"].Code, st["R3"].Code));
    }
}
