using AitoGSM.Domain.Tools;
using AitoGSM.Infrastructure.BaoCao;
using Xunit.Abstractions;

namespace AitoGSM.UnitTests.Tools;

/// <summary>
/// Lưới độ cao tự do – rà soát TL (22/12/2026). Lưới mẫu: 4 mốc chuẩn M1–M4 (vòng khép M1→M2→M3→M4→M1) + 2 điểm P1, P2;
/// độ cao chu kỳ trước M1 10,000 · M2 10,500 · M3 10,800 · M4 10,700 m; chu kỳ này M4 trồi thật 3 mm, M1–M2 đo lệch 1,2 mm (sai số đo, cả hai ổn định).
/// </summary>
public sealed class LevelNetFreeTests(ITestOutputHelper log)
{
    internal static readonly LnObs[] Obs =
    [
        new("M1", "M2", 0.5012, 2), new("M2", "M3", 0.2995, 2), new("M3", "M4", -0.0970, 2), new("M4", "M1", -0.7028, 2),
        new("M1", "P1", 1.0000, 1), new("P1", "M3", -0.2003, 1), new("M2", "P2", 0.3000, 1), new("P2", "M4", -0.0961, 1),
    ];
    internal static readonly LnBenchmark[] Bench = [new("M1", 10.0), new("M2", 10.5), new("M3", 10.8), new("M4", 10.7)];

    private static bool BenchToBench(LnRouteCheck r) => r.Points[0] != r.Points[^1] && Bench.Any(b => b.Point == r.Points[0]) && Bench.Any(b => b.Point == r.Points[^1]);

    [Fact] // TL-12: lưới tự do – tuyến nối hai mốc chuẩn chỉ là so sánh chu kỳ, không kết luận đạt / không đạt
    public void TuDo_TuyenNoiHaiMocChuan_LaSoSanhChuKy_KhongDanhGiaDat()
    {
        var r = LevelNet.Adjust(Obs, Bench, null, new LnOptions(Free: true, ByStation: true, ClosureCoef: 1.0, StabilityMm: 1));
        foreach (var x in r.Routes) log.WriteLine($"{string.Join("→", x.Points)} W = {x.WhMm:0.000} / {x.LimitMm:0.000} {x.Kind} {x.Ok}");
        var cmp = r.Routes.Where(BenchToBench).ToList();
        Assert.NotEmpty(cmp);
        Assert.All(cmp, x =>
        {
            Assert.Equal("COMPARE", x.Kind);
            Assert.True(x.Ok);                    // không bị tính là «vượt hạn»
            Assert.Empty(x.Suspects);
            Assert.NotNull(x.WhMm);               // vẫn in chênh lệch so với chu kỳ trước để tham khảo
        });
        // tuyến M3–M4 (tự tạo): W = 3 mm > 1,41 mm chính là M4 trồi – trước đây báo «không đạt»
        Assert.Contains(cmp, x => x.Points[0] == "M3" && x.Points[^1] == "M4" && Math.Abs(x.WhMm!.Value - 3.0) < 1e-6);
        // vòng khép vẫn được kiểm tra hạn sai
        var loops = r.Routes.Where(x => x.Points[0] == x.Points[^1]).ToList();
        Assert.NotEmpty(loops);
        Assert.All(loops, x => Assert.Equal("LOOP", x.Kind));
        Assert.All(loops, x => Assert.True(x.Ok));
    }

    [Fact] // TL-12: tuyến khai tay M1→M2 (cả hai ổn định, W = 1,2 mm) – lưới tự do không được báo «không đạt»
    public void TuDo_TuyenKhaiTayGiuaHaiMoc_KhongBaoVuotHan()
    {
        var r = LevelNet.Adjust(Obs, Bench, [new LnRoute(["M1", "M2"]), new LnRoute(["M1", "M2", "M3", "M4", "M1"])], new LnOptions(Free: true, ClosureCoef: 0.6));
        Assert.Equal("COMPARE", r.Routes[0].Kind);
        Assert.True(r.Routes[0].Ok);
        Assert.Equal(1.2, r.Routes[0].WhMm!.Value, 6);
        Assert.Equal("LOOP", r.Routes[1].Kind);
    }

    [Fact] // TL-12: lưới phụ thuộc – tuyến nối hai điểm gốc cố định vẫn kiểm tra hạn sai như cũ
    public void PhuThuoc_TuyenNoiHaiDiemGoc_VanKiemTraHanSai()
    {
        var r = LevelNet.Adjust(Obs, Bench, [new LnRoute(["M3", "M4"])], new LnOptions(Free: false, ClosureCoef: 0.6));
        var x = Assert.Single(r.Routes);
        Assert.Equal("FIXED", x.Kind);
        Assert.False(x.Ok);   // 3 mm > 0,6·√2 = 0,85 mm
    }

    internal static string ReportText(LnResult r)
    {
        var doc = ToolReportBuilder.LevelNet(r, new LevelNetFormat(false, 4, false, 4, 2), "Lưới thử", null, DateTimeOffset.UtcNow, null);
        return string.Join("\n", doc.Sections.SelectMany(s => s.Blocks).Select(b => b switch
        {
            ParagraphBlock p => p.Text, KeyValueBlock kv => string.Join("\n", kv.Rows.Select(x => x.Key + ": " + x.Value)),
            TableBlock t => (t.Title ?? "") + "\n" + (t.Note ?? "") + "\n" + string.Join("\n", t.Rows.Select(x => string.Join(" | ", x))), _ => "",
        }));
    }

    [Fact] // TL-12: báo cáo – tuyến so sánh chu kỳ không in «VƯỢT HẠN»
    public void BaoCao_TuyenSoSanhChuKy_KhongInVuotHan()
    {
        var r = LevelNet.Adjust(Obs, Bench, [new LnRoute(["M3", "M4"])], new LnOptions(Free: true, ClosureCoef: 0.6));
        var text = ReportText(r);
        Assert.Contains("So sánh chu kỳ", text);
        Assert.DoesNotContain("VƯỢT HẠN", text);
    }
}
