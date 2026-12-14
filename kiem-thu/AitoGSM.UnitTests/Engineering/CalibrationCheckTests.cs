using AitoMonitoring.Domain.Engineering;

namespace AitoMonitoring.UnitTests.Engineering;

/// <summary>Bảng "Check" của tờ phiếu hiệu chuẩn Piezometer (chủ dự án 29/11/2026): tính lại bảng trên phiếu bằng lõi tính thật và chẩn đoán lỗi khai báo.</summary>
public sealed class CalibrationCheckTests
{
    private static Dictionary<string, double> C(params (string K, double V)[] x) => x.ToDictionary(t => t.K, t => t.V);

    // Geokon 4500: Linear Gage Factor G = −0,1500 kPa/digit, bảng theo digit (B units), 0 kPa ↔ 8 800 digit
    private static readonly SheetRow[] Geokon = [new(0, 8800), new(350, 8800 - 350 / 0.15), new(700, 8800 - 700 / 0.15)];

    [Fact]
    public void Geokon_linear_sheet_entered_correctly_passes()
    {
        var r = CalibrationCheck.Run(EngineeringMethods.GeokonLinear, C(("G", -0.15), ("K", 0.08)), SheetReadingUnits.Digit, Geokon, null, "kPa");
        Assert.Equal(CalibrationCheck.Pass, r.Verdict);
        Assert.All(r.Rows, x => Assert.True(x.DiffPctFs < 0.01));
        Assert.Equal(8800, r.FactoryZeroDigit!.Value, 6);
    }

    [Fact]
    public void Wrong_sign_of_gage_factor_is_diagnosed_as_reversed()
    {
        var r = CalibrationCheck.Run(EngineeringMethods.GeokonLinear, C(("G", 0.15)), SheetReadingUnits.Digit, Geokon, null, "kPa");
        Assert.Equal(CalibrationCheck.Fail, r.Verdict);
        Assert.Contains("NGƯỢC DẤU", r.Diagnosis);
    }

    [Fact]
    public void Copying_a_digit_wrong_is_caught_against_the_calculated_column_but_tolerated_against_applied()
    {
        // −0,1505 thay vì −0,1500 (sai chữ số thứ 4) → lệch 0,33 % toàn thang
        var calc = CalibrationCheck.Run(EngineeringMethods.GeokonLinear, C(("G", -0.1505)), SheetReadingUnits.Digit, Geokon, null, "kPa");
        Assert.Equal(CalibrationCheck.Fail, calc.Verdict);
        Assert.Contains("chép sai", calc.Diagnosis);
        Assert.Contains("+0,33 %", calc.Diagnosis);
        var applied = CalibrationCheck.Run(EngineeringMethods.GeokonLinear, C(("G", -0.1505)), SheetReadingUnits.Digit, Geokon, null, "kPa", SheetBases.Applied);
        Assert.Equal(CalibrationCheck.Pass, applied.Verdict); // so với áp lực đặt: nằm trong độ phi tuyến cho phép
    }

    [Fact]
    public void Ace_polynomial_in_hz_uses_certificate_c_and_detects_unit_mix_up()
    {
        // ACE 1510 (ABC Factor – Measuring Hz): P[kg/cm²] = A·Hz² + B·Hz + C
        double a = -4.0e-7, b = -0.0010, c = 4.0e-7 * 2900 * 2900 + 0.0010 * 2900;
        double P(double hz) => a * hz * hz + b * hz + c;
        SheetRow[] rows = [new(P(2900), 2900), new(P(2700), 2700), new(P(2500), 2500)];
        var ok = CalibrationCheck.Run(EngineeringMethods.AcePolyHz, C(("A", a), ("B", b), ("C", c), ("Tct", -0.0005)), SheetReadingUnits.Hz, rows, null, "kg/cm²");
        Assert.Equal(CalibrationCheck.Pass, ok.Verdict);
        // giá trị chuẩn nhập theo kPa trong khi hệ số theo kg/cm²
        SheetRow[] kpa = [.. rows.Select(x => new SheetRow(x.Expected * 98.0665, x.Reading))];
        var bad = CalibrationCheck.Run(EngineeringMethods.AcePolyHz, C(("A", a), ("B", b), ("C", c)), SheetReadingUnits.Hz, kpa, null, "kg/cm²");
        Assert.Equal(CalibrationCheck.Fail, bad.Verdict);
        Assert.Contains("kg/cm²", bad.Diagnosis);
    }

    [Fact]
    public void Gintec_xtp_reversed_direction_formula_matches_its_sheet()
    {
        // GINTEC XTP: Pm = k·(F0 − F), F = Hz²·10⁻³; k = 0,25 kPa/F, F0 = 7 000
        SheetRow[] rows = [new(0, 7000), new(250, 6000), new(500, 5000)];
        var ok = CalibrationCheck.Run(EngineeringMethods.GintecXtp, C(("k", 0.25)), SheetReadingUnits.Digit, rows, null, "kPa");
        Assert.Equal(CalibrationCheck.Pass, ok.Verdict);
        // khai cùng hệ số nhưng chọn công thức chiều thuận của GINTEC → ngược dấu
        var wrong = CalibrationCheck.Run(EngineeringMethods.GintecLinear, C(("k", 0.25)), SheetReadingUnits.Digit, rows, null, "kPa");
        Assert.Contains("NGƯỢC DẤU", wrong.Diagnosis);
    }

    [Fact]
    public void Geokon_polynomial_with_certificate_c_and_hz_table_converted_from_digits()
    {
        // A·R² + B·R + C (R = digit), C của chứng chỉ; bảng in theo Hz
        double a = 1.2e-6, b = -0.17, c = 1400.0;
        double P(double r) => a * r * r + b * r + c;
        double[] digits = [8650, 6600, 4600];
        SheetRow[] rows = [.. digits.Select(r => new SheetRow(P(r), Math.Sqrt(r * 1000)))];
        var r = CalibrationCheck.Run(EngineeringMethods.GeokonPoly, C(("A", a), ("B", b), ("C", c)), SheetReadingUnits.Hz, rows, null, "kPa");
        Assert.Equal(CalibrationCheck.Pass, r.Verdict);
    }

    [Fact]
    public void Missing_coefficients_or_rows_give_a_clear_reason_not_an_exception()
    {
        Assert.Contains("ít nhất 2 dòng", CalibrationCheck.Run(EngineeringMethods.GeokonLinear, C(("G", -0.15)), SheetReadingUnits.Digit, [new(0, 8800)], null).Diagnosis);
        Assert.Contains("Chưa nhập hệ số G", CalibrationCheck.Run(EngineeringMethods.GeokonLinear, C(), SheetReadingUnits.Digit, Geokon, null).Diagnosis);
        Assert.Contains("dây rung", CalibrationCheck.Run(EngineeringMethods.Analog420, C(("X_LOW", 0), ("X_HIGH", 1)), SheetReadingUnits.Hz, Geokon, null).Diagnosis);
    }

    [Fact]
    public void Water_level_only_coefficients_are_ignored_on_the_pressure_table()
    {
        var r = CalibrationCheck.Run(EngineeringMethods.GeokonLinear, C(("G", -0.15), ("H", 102.5), ("PU_KPA", 1)), SheetReadingUnits.Digit, Geokon, null, "kPa");
        Assert.Equal(CalibrationCheck.Pass, r.Verdict);
    }

    // ===== Phiếu THẬT: Geositer GS-P01 số 22035230710011 (21/07/2023), dải 0–350 kPa, đọc "B" (digit) – tài liệu GS-P01 VW Piezometer, Bảng 2.1
    private static readonly double[] Std = [0, 70, 140, 210, 280, 350];
    private static readonly double[] Mean = [8153.1, 7363.0, 6573.0, 5785.6, 5006.6, 4241.9];
    private static readonly double[] CalcLine = [-0.694, 69.914, 140.52, 210.89, 280.51, 348.86];
    private static readonly double[] CalcPoly = [0.211, 69.724, 139.79, 210.18, 280.34, 349.76];
    private static readonly Dictionary<string, double> Gsp01 = new() { ["G"] = -0.0893715, ["K"] = -0.03364106 };
    private static readonly Dictionary<string, double> Gsp01Poly = new() { ["A"] = 0.0000004443194773, ["B"] = -0.0948784153636616, ["C"] = 744.22763799091100, ["K"] = -0.03364106 };
    private static SheetRow[] Tbl(double[] v) => [.. v.Select((x, i) => new SheetRow(x, Mean[i]))];

    [Fact]
    public void Real_geositer_gsp01_sheet_linear_matches_its_calculated_column()
    {
        var r = CalibrationCheck.Run(EngineeringMethods.GeositerLinear, Gsp01, SheetReadingUnits.Digit, Tbl(CalcLine), null, "kPa");
        Assert.Equal(CalibrationCheck.Pass, r.Verdict);
        Assert.True(r.MaxDiffPctFs < 0.01, $"lệch {r.MaxDiffPctFs}");
    }

    [Fact]
    public void Real_geositer_gsp01_sheet_polynomial_matches_its_calculated_column_with_certificate_c()
    {
        var r = CalibrationCheck.Run(EngineeringMethods.GeositerPoly, Gsp01Poly, SheetReadingUnits.Digit, Tbl(CalcPoly), null, "kPa");
        Assert.Equal(CalibrationCheck.Pass, r.Verdict);
        Assert.True(r.MaxDiffPctFs < 0.01, $"lệch {r.MaxDiffPctFs}");
    }

    [Fact]
    public void Real_geositer_gsp01_against_standard_pressure_reproduces_the_sheet_accuracy()
    {
        // phiếu in độ chính xác tuyến tính tới −0,33 % FS → so với áp lực chuẩn vẫn ĐẠT (≤ 0,5 %)
        var r = CalibrationCheck.Run(EngineeringMethods.GeositerLinear, Gsp01, SheetReadingUnits.Digit, Tbl(Std), null, "kPa", SheetBases.Applied);
        Assert.Equal(CalibrationCheck.Pass, r.Verdict);
        Assert.InRange(r.MaxDiffPctFs!.Value, 0.2, 0.5);
    }

    [Fact]
    public void Real_geositer_gsp01_with_a_mistyped_coefficient_fails_against_calculated_column()
    {
        var typo = new Dictionary<string, double>(Gsp01) { ["G"] = -0.0839715 }; // đảo hai chữ số 9 và 3
        var r = CalibrationCheck.Run(EngineeringMethods.GeositerLinear, typo, SheetReadingUnits.Digit, Tbl(CalcLine), null, "kPa");
        Assert.Equal(CalibrationCheck.Fail, r.Verdict);
        Assert.Contains("chép sai", r.Diagnosis);
    }

    // ---- Đợt 2 (30/11/2026): tờ phiếu cho Pressure Cell, Displacement Transducer, Strain Gauge, Stressmeter

    [Fact]
    public void Geositer_pressure_cell_linear_in_mpa_passes_and_wrong_digit_is_caught()
    {
        // GS-PC01: P[MPa] = G·(R1 − R0), G = 0,000412 MPa/digit, R0 = 5 200
        SheetRow[] rows = [new(0, 5200), new(1.0, 5200 + 1.0 / 0.000412), new(2.0, 5200 + 2.0 / 0.000412)];
        Assert.Equal(CalibrationCheck.Pass, CalibrationCheck.Run(EngineeringMethods.GeositerLinear, C(("G", 0.000412)), SheetReadingUnits.Digit, rows, null, "MPa").Verdict);
        var bad = CalibrationCheck.Run(EngineeringMethods.GeositerLinear, C(("G", 0.000421)), SheetReadingUnits.Digit, rows, null, "MPa");
        Assert.Equal(CalibrationCheck.Fail, bad.Verdict);
        Assert.Contains("chép sai", bad.Diagnosis);
    }

    [Fact]
    public void Ace_jointmeter_abc_in_hz_gives_displacement_from_certificate_c()
    {
        // ACE 1310: D[mm] = A·Hz² + B·Hz + C
        double a = 3.1e-6, b = 0.0021, c = -(3.1e-6 * 2400 * 2400 + 0.0021 * 2400);
        double D(double hz) => a * hz * hz + b * hz + c;
        SheetRow[] rows = [new(D(2400), 2400), new(D(2700), 2700), new(D(3000), 3000)];
        var r = CalibrationCheck.Run(EngineeringMethods.AcePolyHz, C(("A", a), ("B", b), ("C", c), ("Tct", 0.002)), SheetReadingUnits.Hz, rows, null, "mm");
        Assert.Equal(CalibrationCheck.Pass, r.Verdict);
        Assert.Equal(D(3000), r.Rows[2].Computed!.Value, 9);
    }

    [Fact]
    public void Ace_strain_gage_without_tct_and_hz_digit_mix_up_is_diagnosed()
    {
        // ACE 1240: Microstrain = A·Hz² + B·Hz + C (phiếu không có Tct)
        double a = 4.06e-3, b = 0, c = -4.06e-3 * 800 * 800;
        double E(double hz) => a * hz * hz + b * hz + c;
        SheetRow[] rows = [new(E(800), 800), new(E(900), 900), new(E(1000), 1000)];
        Assert.Equal(CalibrationCheck.Pass, CalibrationCheck.Run(EngineeringMethods.AcePolyHz, C(("A", a), ("B", b), ("C", c)), SheetReadingUnits.Hz, rows, null, "µε").Verdict);
        // bảng in theo Hz nhưng chọn "digit" → số đọc bị hiểu sai đơn vị
        var bad = CalibrationCheck.Run(EngineeringMethods.AcePolyHz, C(("A", a), ("B", b), ("C", c)), SheetReadingUnits.Digit, rows, null, "µε");
        Assert.Equal(CalibrationCheck.Fail, bad.Verdict);
    }

    [Fact]
    public void Gintec_xtd_forward_formula_matches_and_reversed_choice_is_flagged()
    {
        // GINTEC XTD: Jm = k·(F − F0), k = 0,0125 mm/F, F0 = 4 000
        SheetRow[] rows = [new(0, 4000), new(25, 6000), new(50, 8000)];
        Assert.Equal(CalibrationCheck.Pass, CalibrationCheck.Run(EngineeringMethods.GintecLinear, C(("k", 0.0125)), SheetReadingUnits.Digit, rows, null, "mm").Verdict);
        var wrong = CalibrationCheck.Run(EngineeringMethods.GintecXtp, C(("k", 0.0125)), SheetReadingUnits.Digit, rows, null, "mm");
        Assert.Contains("NGƯỢC DẤU", wrong.Diagnosis);
    }

    [Fact]
    public void Geositer_rebar_direction_is_chosen_by_user_and_check_shows_which_matches()
    {
        // GS-RSM01 §4.1: G = 0,039876 kN/digit, R0 = 4 980 – bảng chiều thuận (số đọc tăng khi kéo)
        SheetRow[] fwd = [new(0, 4980), new(19.539, 5470), new(39.078, 5960)];
        Assert.Equal(CalibrationCheck.Pass, CalibrationCheck.Run(EngineeringMethods.GeositerLinear, C(("G", 0.039876)), SheetReadingUnits.Digit, fwd, null, "kN").Verdict);
        // cùng bảng mà người dùng chốt chiều ngược → Check báo ngược dấu
        var rev = CalibrationCheck.Run(EngineeringMethods.VwLinearKbReversed, C(("K", 0.039876)), SheetReadingUnits.Digit, fwd, null, "kN");
        Assert.Contains("NGƯỢC DẤU", rev.Diagnosis);
        // phiếu chiều ngược (số đọc giảm khi kéo) → công thức ngược khớp
        SheetRow[] back = [new(0, 4980), new(19.539, 4490), new(39.078, 4000)];
        Assert.Equal(CalibrationCheck.Pass, CalibrationCheck.Run(EngineeringMethods.VwLinearKbReversed, C(("K", 0.039876)), SheetReadingUnits.Digit, back, null, "kN").Verdict);
    }
}
