using System.Reflection;
using System.Text.RegularExpressions;
using AitoGSM.Domain;
using AitoGSM.Domain.DamSafe;
using AitoGSM.Domain.DamSafe.Fem;

namespace AitoGSM.UnitTests.DamSafe;

/// <summary>
/// WEB-11 (AITOGY-GSM-WEB-R01) – lỗi T03 phụ lục 16/12/2026: γw chưa thống nhất giữa các mô-đun (9,81 và 9,80665).
/// Một hằng số HangSo.GammaW dùng chung mọi mô-đun Tools / Dam Safe, giá trị theo W-QĐ-03 (9,81 kN/m³).
/// </summary>
public sealed partial class HangSoGammaWTests
{
    [Fact]
    public void GiaTriTheoWQD03() => Assert.Equal(9.81, HangSo.GammaW);

    [Fact]
    public void CacMoDunDungChungMotHangSo()
    {
        Assert.Equal(HangSo.GammaW, Seepage.GammaW);
        Assert.Equal(HangSo.GammaW, new Stability.LoadCase("x", "x", 0, 0, 0, 0).GammaW);
        // FEM dùng N/m³: mặc định = HangSo.GammaW × 1000
        var hexa = typeof(ArchDam).GetMethod(nameof(ArchDam.Solve))!.GetParameters().Single(p => p.Name == "gammaW");
        Assert.Equal(HangSo.GammaW * 1000, (double)hexa.DefaultValue!, 9);
        var sec = typeof(Section2D).GetMethod(nameof(Section2D.ThermoElastic))!.GetParameters().Single(p => p.Name == "gammaW");
        Assert.Equal(HangSo.GammaW * 1000, (double)sec.DefaultValue!, 9);
    }

    [Fact] // hai mô-đun từng lệch nhau: cột nước từ áp lực (thấm – Seepage.Head) và áp lực đẩy nổi từ cột nước (Seepage.DesignUplift) phải khứ hồi đúng
    public void ThamVaDayNoi_KhuHoiCungKetQua()
    {
        const double kPa = 196.2, z = 100;
        var h = Seepage.Head(kPa, z);
        Assert.Equal(ResultStatus.Valid, h.Status);
        var hv = h.Value!.Value;
        var u = Seepage.DesignUplift(10, hv - z, 0, null, null);
        Assert.Equal(kPa, u[0].U, 9);
        Assert.Equal(20, hv - z, 9); // 196,2 / 9,81 = 20 m (với 9,80665 sẽ ra 20,0068 m)
    }

    [GeneratedRegex(@"(?<![\w.])(9\.81|9\.80665|9810|9806\.65|0\.10197)(?![\w])")]
    private static partial Regex SoGoCung();

    [Fact] // không còn số γw gõ cứng trong các mô-đun Tools / Dam Safe – chỉ HangSo.cs
    public void KhongConGammaWGoCungTrongToolsDamSafe()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AitoGSM.slnx"))) dir = dir.Parent;
        var may = Path.Combine(dir!.FullName, "src", "MayChu");
        string[] thuMuc = [Path.Combine(may, "AitoGSM.Domain", "DamSafe"), Path.Combine(may, "AitoGSM.Infrastructure", "DamSafe"), Path.Combine(may, "AitoGSM.Api", "Tools")];
        var vi = thuMuc.SelectMany(d => Directory.GetFiles(d, "*.cs", SearchOption.AllDirectories))
            .SelectMany(f => File.ReadAllLines(f).Select((l, i) => (f, i, l)))
            .Where(x => !x.l.TrimStart().StartsWith("//", StringComparison.Ordinal) && !x.l.TrimStart().StartsWith("///", StringComparison.Ordinal))
            .Where(x => SoGoCung().IsMatch(x.l.Split("Lx.T(")[0]))
            .Select(x => $"{Path.GetFileName(x.f)}:{x.i + 1}: {x.l.Trim()}").ToList();
        Assert.Empty(vi);
    }
}
