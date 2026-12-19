using System.Text.Json;
using AitoGSM.Domain.Engineering;
using M = AitoGSM.Domain.Engineering.EngineeringMethods;

namespace AitoGSM.UnitTests.Engineering;

/// <summary>
/// TT2 (R04, S1) – công thức hiệu chuẩn kiểm bằng VÍ DỤ SỐ TRÊN PHIẾU THẬT của hãng.
/// Bộ dữ liệu: kiem-thu/bo-du-lieu/TT2-geositer/phieu-geositer.json – trích từ phiếu Geositter (DU LIEU PHAT TRIEN AITOMONITORING/Geositer):
/// 23 piezometer GS-P01-0.5MPa + 19 joint meter GS-VWJM01-50mm (phiếu 1625051378 hãng in thiếu hệ số B – không đưa vào).
/// Mỗi phiếu: 6 cấp, số đọc trung bình (digit = f²/1000), cột «Calculated Linear» và «Calculated Polynomial» của hãng.
/// Phát hiện: phiếu piezometer 2226032474 có hệ số KHÔNG khớp bảng của chính nó (G in −0,0942 – bảng cho ≈ −0,1085 kPa/digit) → bộ kiểm phải báo FAIL.
/// Trạng thái: PREPARED (Claude, 19/12/2026) – chờ kỹ sư chuyên ngành CHECK (CLAUDE.md: mục đo đạc kèm bộ dữ liệu + kỹ sư xác nhận).
/// </summary>
public sealed class Tt2GeositerSheetTests
{
    public const string BadCoefficients = "2226032474";

    private sealed record Step(double Base, double Mean, double Linear, double Poly);
    private sealed record Sheet(string Kind, string Serial, string Unit, double G, double A, double B, double C, double K, List<Step> Steps);

    private static readonly Lazy<List<Sheet>> All = new(Load);

    private static List<Sheet> Load()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AitoGSM.slnx"))) dir = dir.Parent;
        var path = Path.Combine(dir?.FullName ?? throw new InvalidOperationException("Không tìm thấy gốc kho mã"), "kiem-thu", "bo-du-lieu", "TT2-geositer", "phieu-geositer.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return doc.RootElement.GetProperty("phieu").EnumerateArray().Select(s => new Sheet(
            s.GetProperty("kind").GetString()!, s.GetProperty("serial").GetString()!, s.GetProperty("unit").GetString()!,
            s.GetProperty("G").GetDouble(), s.GetProperty("A").GetDouble(), s.GetProperty("B").GetDouble(), s.GetProperty("C").GetDouble(), s.GetProperty("K").GetDouble(),
            s.GetProperty("steps").EnumerateArray().Select(x => new Step(x.GetProperty("base").GetDouble(), x.GetProperty("mean").GetDouble(),
                x.GetProperty("linear").GetDouble(), x.GetProperty("poly").GetDouble())).ToList())).ToList();
    }

    public static TheoryData<string> Valid() { var d = new TheoryData<string>(); foreach (var s in All.Value.Where(x => x.Serial != BadCoefficients)) d.Add(s.Serial); return d; }
    private static Sheet Of(string serial) => All.Value.Single(x => x.Serial == serial);
    private static double Hz(double digit) => Math.Sqrt(digit * 1000);
    /// <summary>Dung sai = độ làm tròn của phiếu (kPa: 2 số lẻ; mm: 3 số lẻ) + làm tròn số đọc trung bình (0,1 digit).</summary>
    private static (double Poly, double Lin) Tol(Sheet s) => s.Unit == "kPa" ? (0.012, 0.02) : (0.0012, 0.002);

    [Fact]
    public void BoDuLieu_DuPhieu()
    {
        Assert.Equal(23, All.Value.Count(x => x.Kind == "PIEZOMETER"));
        Assert.Equal(19, All.Value.Count(x => x.Kind == "JOINT_METER"));
        Assert.All(All.Value, s => Assert.Equal(6, s.Steps.Count));
    }

    [Theory, MemberData(nameof(Valid))] // đa thức với C của phiếu (CERTIFICATE_ABSOLUTE) = đúng cột «Calculated Polynomial» của hãng
    public void DaThuc_HeSoPhieu_TaiLapCotHang(string serial)
    {
        var s = Of(serial); var tol = Tol(s);
        var cal = new Calibration(new Dictionary<string, double> { ["A"] = s.A, ["B"] = s.B, ["C"] = s.C, ["K"] = s.K }, s.Unit);
        var p = new FormulaParameters(s.Unit == "kPa" ? OutputKinds.Pressure : OutputKinds.Displacement, true, ZeroPolicy: ZeroPolicies.CertificateAbsolute);
        foreach (var x in s.Steps)
        {
            var r = M.Compute(M.GeositerPoly, cal, new ZeroReading(s.Steps[0].Mean, 24), p, new MethodInput(Hz(x.Mean), 24));
            Assert.True(r.Value is not null, r.Reason);
            Assert.True(Math.Abs(r.Value!.Value - x.Poly) <= tol.Poly, $"{serial} cấp {x.Base}: máy tính {r.Value:0.####} – phiếu {x.Poly}");
        }
    }

    [Theory, MemberData(nameof(Valid))] // tuyến tính G·(R1 − R0): độ chênh so với cấp 0 = độ chênh cột «Calculated Linear» (kiểm dấu, đơn vị digit)
    public void TuyenTinh_TaiLapDoChenhCotHang(string serial)
    {
        var s = Of(serial); var tol = Tol(s);
        var cal = new Calibration(new Dictionary<string, double> { ["G"] = s.G, ["K"] = s.K }, s.Unit);
        var p = new FormulaParameters(s.Unit == "kPa" ? OutputKinds.Pressure : OutputKinds.Displacement, true);
        foreach (var x in s.Steps)
        {
            var r = M.Compute(M.GeositerLinear, cal, new ZeroReading(s.Steps[0].Mean, 24), p, new MethodInput(Hz(x.Mean), 24));
            Assert.True(r.Value is not null, r.Reason);
            Assert.True(Math.Abs(r.Value!.Value - (x.Linear - s.Steps[0].Linear)) <= tol.Lin, $"{serial} cấp {x.Base}: máy tính {r.Value:0.####} – phiếu Δ {x.Linear - s.Steps[0].Linear}");
        }
    }

    [Theory, MemberData(nameof(Valid))] // bộ kiểm phiếu ở màn hình khai báo (bảng Check) chấm ĐẠT khi nhập đúng hệ số trên phiếu
    public void BangCheck_PhieuDung_Dat(string serial)
    {
        var s = Of(serial);
        var rows = s.Steps.Select(x => new SheetRow(x.Poly, x.Mean)).ToArray();
        var r = CalibrationCheck.Run(M.GeositerPoly, new Dictionary<string, double> { ["A"] = s.A, ["B"] = s.B, ["C"] = s.C, ["K"] = s.K },
            SheetReadingUnits.Digit, rows, null, s.Unit);
        Assert.True(r.Verdict == CalibrationCheck.Pass, $"{serial}: {r.Verdict} – {r.Diagnosis}");
    }

    [Fact] // phiếu hãng sai hệ số: bộ kiểm phải chặn (cả tuyến tính lẫn đa thức) – không để khai báo trót lọt rồi ra số sai ~66 kPa ở 500 kPa
    public void BangCheck_PhieuSaiHeSo_KhongDat()
    {
        var s = Of(BadCoefficients);
        var poly = CalibrationCheck.Run(M.GeositerPoly, new Dictionary<string, double> { ["A"] = s.A, ["B"] = s.B, ["C"] = s.C, ["K"] = s.K },
            SheetReadingUnits.Digit, s.Steps.Select(x => new SheetRow(x.Poly, x.Mean)).ToArray(), null, s.Unit);
        Assert.Equal(CalibrationCheck.Fail, poly.Verdict);
        var lin = CalibrationCheck.Run(M.GeositerLinear, new Dictionary<string, double> { ["G"] = s.G, ["K"] = s.K },
            SheetReadingUnits.Digit, s.Steps.Select(x => new SheetRow(x.Linear, x.Mean)).ToArray(), null, s.Unit);
        Assert.Equal(CalibrationCheck.Fail, lin.Verdict);
    }
}
