using AitoGSM.Domain.Tools;

namespace AitoGSM.UnitTests.Tools;

/// <summary>
/// TL-16 – đánh giá ổn định mốc lưới tự do bằng kiểm định thống kê (chế độ chuẩn): kiểm định tương thích toàn cục (Pelzer) Ω = dᵀQ_d⁺d,
/// T = Ω / (h·Mo²) ~ F(h, f) với loại dần mốc làm Ω giảm nhiều nhất; từng mốc T_i = d_iᵀQ_ii⁺d_i / (2·Mo²) ~ F(2, f); σ_Ds theo phương dịch chuyển;
/// tiêu chuẩn Ds của TCVN giữ làm tiêu chí phụ. Số tham chiếu tính ĐỘC LẬP bằng numpy (bình sai đặc, hệ viền, phép biến đổi S,
/// giả nghịch đảo theo trị riêng, phân vị F bằng tích phân số) – kịch bản kiểm toán: lưới 5 mốc A–E, góc 2″, cạnh 2 mm + 2 ppm, nhiễu seed 7.
/// </summary>
public sealed class PlanNetOnDinhTests
{
    private static readonly PnAngle[] AngA = [new("B", "A", "E", 311.4677061), new("E", "A", "D", 298.249901465), new("A", "B", "E", 30.499680935), new("E", "B", "C", 37.354491955), new("B", "C", "E", 63.612632859), new("E", "C", "D", 51.653874131), new("C", "D", "E", 31.115365728), new("E", "D", "A", 35.480722698), new("A", "E", "B", 259.031854369), new("B", "E", "C", 280.967527474), new("C", "E", "D", 262.770029495)];
    private static readonly PnDist[] DistA = [new("A", "B", 912.41574), new("B", "C", 763.21725), new("C", "D", 905.53497), new("D", "A", 806.22567), new("A", "E", 471.7011), new("B", "E", 696.41485), new("C", "E", 471.69771), new("D", "E", 715.88453)];
    // lưới đo chính xác hơn (0,5″, 0,5 mm + 0,5 ppm), C dịch 4 mm – dưới tiêu chuẩn Ds = 5 mm nhưng có ý nghĩa thống kê
    private static readonly PnAngle[] AngB = [new("B", "A", "E", 311.467705587), new("E", "A", "D", 298.249776987), new("A", "B", "E", 30.499795159), new("E", "B", "C", 37.354863035), new("B", "C", "E", 63.612822306), new("E", "C", "D", 51.654287317), new("C", "D", "E", 31.115340668), new("E", "D", "A", 35.480164275), new("A", "E", "B", 259.032059455), new("B", "E", "C", 280.967786006), new("C", "E", "D", 262.769825394)];
    private static readonly PnDist[] DistB = [new("A", "B", 912.41472), new("B", "C", 763.21697), new("C", "D", 905.53763), new("D", "A", 806.22575), new("A", "E", 471.69957), new("B", "E", 696.41827), new("C", "E", 471.69872), new("D", "E", 715.88942)];

    /// <summary>Tọa độ chu kỳ trước = tọa độ đúng, riêng C lùi <paramref name="shift"/> (m) theo X (tức C đã dịch +shift).</summary>
    private static PnPoint[] Prev(double shift) => [new("A", 1000, 1000), new("B", 1150, 1900), new("C", 1800 - shift, 1500), new("D", 1700, 600), new("E", 1400, 1250)];

    private static PnOptions Opt(double sa = 2, double d = 2, double prevSigma = 0) =>
        new(Free: true, SigmaAngleSec: sa, DistAMm: d, DistBPpm: d, StabilityMm: 5, AutoDatum: true, PrevSigmaMm: prevSigma);

    [Fact]
    public void PhanVi_F_DungBangTra()
    {
        // F(0,95; 2, f) = f/2·(0,05^(−2/f) − 1) – dạng đóng; F(0,95; 7, 12), F(0,95; 5, 12) tính tích phân số (numpy)
        Assert.Equal(6 * (Math.Pow(0.05, -2.0 / 12) - 1), Dist.FUpper(0.05, 2, 12), 6);
        Assert.Equal(3.8852938, Dist.FUpper(0.05, 2, 12), 5);
        Assert.Equal(2.9133582, Dist.FUpper(0.05, 7, 12), 4);
        Assert.Equal(3.1058753, Dist.FUpper(0.05, 5, 12), 4);
    }

    [Fact]
    public void MocC_Dich15mm_KiemDinhTuongThich_LoaiC_TrungNumpy()
    {
        var r = PlanNet.Adjust(Prev(0.015), AngA, DistA, [], Opt());
        Assert.Equal(12, r.Dof);
        Assert.Equal(1.287177, r.Mo, 4);
        var c = Assert.IsType<PnCongruence>(r.Congruence);
        Assert.True(c.Found);
        Assert.Equal(2, c.Steps.Count);
        // bước 1: cả 5 mốc – Ω = 229,967, h = 7, T = 19,829 > F = 2,913 → loại C
        Assert.Equal(["A", "B", "C", "D", "E"], c.Steps[0].Group);
        Assert.Equal(7, c.Steps[0].H);
        Assert.Equal(229.967, c.Steps[0].Omega, 1);
        Assert.Equal(19.8286, c.Steps[0].T, 2);
        Assert.Equal(2.91336, c.Steps[0].FCrit, 3);
        Assert.False(c.Steps[0].Pass);
        Assert.Equal("C", c.Steps[0].Removed);
        // bước 2: A, B, D, E – Ω = 23,473, h = 5, T = 2,8335 ≤ F = 3,1059 → tương thích
        Assert.Equal(["A", "B", "D", "E"], c.Steps[1].Group);
        Assert.Equal(5, c.Steps[1].H);
        Assert.Equal(23.4731, c.Steps[1].Omega, 2);
        Assert.Equal(2.8335, c.Steps[1].T, 3);
        Assert.True(c.Steps[1].Pass);

        var st = r.Stability.ToDictionary(s => s.Point);
        // C: Ds = 16,443 mm, σ_Ds = 1,4634 mm, T = 65,02 > F(2, 12) = 3,885 → không ổn định, ngoài nhóm định vị
        Assert.Equal(16.443, st["C"].Ds * 1000, 2);
        Assert.Equal(1.4634, st["C"].SigmaDs * 1000, 3);
        Assert.Equal(65.024, st["C"].TStat, 1);
        Assert.Equal(3.88529, st["C"].FCrit, 4);
        Assert.True(st["C"].Significant);
        Assert.False(st["C"].Stable); Assert.False(st["C"].InDatum);
        Assert.Equal("UNSTABLE", st["C"].Code);
        // A, B, D, E: Ds và σ_Ds trùng numpy; thuộc nhóm tương thích → ổn định (dù T của D lớn hơn F đơn lẻ – nhóm đã qua kiểm định toàn cục)
        (string P, double Ds, double Sds, double T)[] exp = [("A", 2.13866, 1.09923, 1.97967), ("B", 2.40482, 1.10771, 2.51495), ("D", 3.93172, 1.15245, 5.82490), ("E", 1.29065, 0.91756, 1.04477)];
        foreach (var (p, ds, sds, t) in exp)
        {
            Assert.Equal(ds, st[p].Ds * 1000, 3);
            Assert.Equal(sds, st[p].SigmaDs * 1000, 3);
            Assert.Equal(t, st[p].TStat, 2);
            Assert.True(st[p].InDatum, p);
            Assert.False(st[p].Significant, p);
            Assert.True(st[p].Stable, p);
        }
        Assert.Equal((4, 1), (r.Stable, r.Unstable));
    }

    [Fact]
    public void MocC_Dich4mm_DuoiTieuChuanDs_VanPhatHienBangThongKe()
    {
        // cách cũ chỉ so Ds với 5 mm: Ds(C) ≈ 3,3 mm khi định vị theo cả 5 mốc → coi là ổn định và làm nhòe lưới
        var r = PlanNet.Adjust(Prev(0.004), AngB, DistB, [], Opt(0.5, 0.5));
        var c = r.Congruence!;
        Assert.Equal(22.1716, c.Steps[0].T, 2);
        Assert.Equal("C", c.Steps[0].Removed);
        Assert.True(c.Steps[1].Pass);
        var s = r.Stability.Single(x => x.Point == "C");
        Assert.True(s.Ds * 1000 < 5);
        Assert.Equal(4.3604, s.Ds * 1000, 3);
        Assert.Equal(72.853, s.TStat, 1);
        Assert.True(s.Significant); Assert.False(s.Stable); Assert.False(s.InDatum);
        Assert.Equal("SIGNIFICANT", s.Code);
    }

    [Fact]
    public void SaiSoChuKyTruoc_LamTangSigmaDs_GiamT()
    {
        var r = PlanNet.Adjust(Prev(0.015), AngA, DistA, [], Opt(prevSigma: 3));
        var c = r.Congruence!;
        Assert.Equal(3, c.PrevSigmaMm);
        Assert.Equal(5.81817, c.Steps[0].T, 2);
        Assert.Equal(0.95618, c.Steps[1].T, 3);
        var st = r.Stability.ToDictionary(s => s.Point);
        Assert.Equal(2.68519, st["C"].SigmaDs * 1000, 3);
        Assert.Equal(18.7589, st["C"].TStat, 1);
        Assert.Equal(1.97628, st["A"].SigmaDs * 1000, 3);
        Assert.Equal(0.59298, st["A"].TStat, 3);
    }

    [Fact]
    public void VuotDs_NhungKhongCoYNghiaThongKe_VanKhongOnDinh_TieuChiPhu()
    {
        // tiêu chuẩn Ds 1 mm (rất chặt): A, B, D vượt 1 mm nhưng không có ý nghĩa thống kê → mã OVER_LIMIT (tiêu chí phụ TCVN vẫn giữ)
        var r = PlanNet.Adjust(Prev(0.015), AngA, DistA, [], Opt() with { StabilityMm = 1, AutoDatum = false });
        Assert.NotNull(r.Congruence);
        Assert.False(r.Congruence!.Steps[0].Pass);   // không tự loại: chỉ báo kiểm định toàn cục không đạt
        Assert.Single(r.Congruence.Steps);
        var e = r.Stability.Single(x => x.Point == "E");
        Assert.False(e.Significant);
        Assert.Equal(3.5637, e.TStat, 2);   // định vị theo cả 5 mốc (numpy) – dưới F(2, 12) = 3,885
        Assert.True(e.Ds * 1000 > 1);
        Assert.Equal("OVER_LIMIT", e.Code);
        Assert.False(e.Stable);
    }

    [Fact]
    public void CheDoCu_Legacy_KhongKiemDinh()
    {
        var r = PlanNet.Adjust(Prev(0.015), AngA, DistA, [], Opt() with { Legacy = true });
        Assert.Null(r.Congruence);
        Assert.All(r.Stability, s => Assert.Equal(0, s.TStat));
    }
}
