using AitoGSM.Domain.DamSafe;

namespace AitoGSM.UnitTests.DamSafe;

/// <summary>Bộ kiểm thử khoa học R07.2 (thấm – áp lực) và R07.4 (ổn định) – đáp số giải tích tính tay.</summary>
public sealed class SeepageStabilityTests
{
    // ---------------------------------------------------------------- R07.2
    [Fact] // T01: 98,1 kPa, γw = 9,81 → 10 m cột nước
    public void T01_PressureToHead()
    {
        var h = Seepage.Head(98.1, 0);
        Assert.Equal(ResultStatus.Valid, h.Status); Assert.Equal(10.0, h.Value!.Value, 12);
        Assert.Equal(112.5, Seepage.Head(98.1, 102.5).Value!.Value, 12);
    }

    [Fact] // T02 + T03: B = 60 m, u = [400, 150, 50] kPa tại x = [0, 20, 60]
    public void T02_T03_UpliftResultant()
    {
        var r = Seepage.UpliftHorizontal([(0, 400), (20, 150), (60, 50)], 60);
        Assert.Equal(9500, r.U, 9);
        // ∫x·u dx chính xác: đoạn 0–20: 46 666,667; đoạn 20–60: ∫(200x − 2,5x²)dx = 146 666,667 → M = 193 333,333; xU = 20,350877.
        // GHI CHÚ ĐỐI CHIẾU: tài liệu R07.2 T03 ghi M = 206 666,6667, xU = 21,754386 – kiểm tra tay cho thấy giá trị đó SAI (tương đương đặt hợp lực đoạn 2
        // tại trung điểm x = 40). Hệ thống dùng tích phân chính xác; đã báo chủ dự án (R08: không mặc định tài liệu khớp).
        Assert.Equal(193333.3333333, r.M, 6);
        Assert.Equal(20.350877193, r.XU!.Value, 8);
    }

    [Fact]
    public void Uplift_NotCoveringWholeBase_IsBlocked()
    {
        var r = Seepage.UpliftHorizontal([(0, 400), (20, 150)], 60);
        Assert.Equal(ResultStatus.InsufficientData, r.Status); // R08 P1-04
    }

    [Fact] // T05: khác tầng chứa nước → không tính gradient
    public void T05_GradientDifferentZones_NotApplicable()
    {
        Assert.Equal(ResultStatus.NotApplicable, Seepage.Gradient(105, 100, 20, "NEN-A", "NEN-B").Status);
        Assert.Equal(0.25, Seepage.Gradient(105, 100, 20, "NEN-A", "nen-a").Value!.Value, 12);
    }

    [Fact] // T06 thiếu cao độ đầu đo; T07 áp suất tuyệt đối phải trừ khí quyển
    public void T06_T07_MissingElevation_AbsolutePressure()
    {
        Assert.Equal(ResultStatus.InsufficientData, Seepage.Head(50, null).Status);
        Assert.Equal(ResultStatus.InsufficientData, Seepage.GaugePressure(201.3, true, null).Status);
        Assert.Equal(100.0, Seepage.GaugePressure(201.3, true, 101.3).Value!.Value, 9);
    }

    [Fact] // mặt đứng cao h: Fx = ½γw h², đặt tại h/3
    public void PressureOnVerticalFace_MatchesHydrostatics()
    {
        const double h = 30, g = 9.81;
        // mặt thượng lưu đi từ trên xuống (khối ở bên trái chiều đi = phía +x)
        var f = Seepage.PressureOnSurface([(0, h, 0), (0, 0, g * h)]);
        Assert.Equal(0.5 * g * h * h, f.Fx, 9); Assert.Equal(0, f.Fy, 9);
        Assert.Equal(h / 3, -f.Mz / f.Fx, 9); // Mz = x·Fy − y·Fx → y = −Mz/Fx
    }

    [Fact] // T04: Q tăng cùng ΔH theo đúng quan hệ → phần dư không có xu thế
    public void T04_FlowRisingWithHead_NoTrend()
    {
        var t0 = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var data = Enumerable.Range(0, 120).Select(i => { var dh = 30 + 10 * Math.Sin(i / 9.0) + i * 0.05; return (t0.AddDays(5 * i), 0.8 * Math.Pow(dh, 1.5), dh); }).ToList();
        var r = Seepage.NormalizeFlow(data);
        Assert.Equal(1.5, r.N, 9); Assert.Equal(0.8, r.C, 9); Assert.True(Math.Abs(r.TrendPerYear) < 1e-9);
        // lưu lượng tăng dần ở cùng cột nước → xu thế phần dư dương
        var drift = data.Select((d, i) => (d.Item1, d.Item2 * Math.Exp(0.0005 * i), d.dh)).ToList();
        Assert.True(Seepage.NormalizeFlow(drift).TrendPerYear > 0.02);
    }

    [Fact] // TL-02 (22/12/2026): cột nước TĂNG DẦN theo năm + lưu lượng tăng 5 %/năm ở cùng cột nước → phải tách được cả n lẫn xu thế (khớp đồng thời)
    public void TL02_HeadRisingOverYears_TrendNotAbsorbedIntoExponent()
    {
        var t0 = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var data = Enumerable.Range(0, 183).Select(i =>
        {
            var y = 10.0 * i / 365.2425; // 10 ngày/lần, 5 năm
            var dh = 40 + 6 * Math.Sin(2 * Math.PI * y) + 3 * y; // mực nước hồ dâng dần
            return (t0.AddDays(10 * i), 0.8 * Math.Pow(dh, 1.5) * Math.Pow(1.05, y), dh);
        }).ToList();
        var r = Seepage.NormalizeFlow(data);
        Assert.Equal(1.5, r.N, 6);          // bản cũ: 1,96
        Assert.Equal(0.8, r.C, 6);
        Assert.Equal(Math.Log(1.05), r.TrendPerYear, 6); // bản cũ: ≈ 0,0094 (0,94 %/năm)
        // phần dư = thay đổi ở cùng cột nước (gồm cả xu thế) – tăng tuyến tính theo năm
        Assert.Equal(r.Residual[^1] - r.Residual[0], Math.Log(1.05) * 10.0 * 182 / 365.2425, 6);
    }

    [Fact] // SP-06: chỉ số giảm cột nước suy giảm ở CÙNG mực nước hồ
    public void DrainIndex_DetectsDegradationAtSameLevel()
    {
        var t0 = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var d = Enumerable.Range(0, 200).Select(i =>
        {
            var hu = 100 + 3 * Math.Sin(i / 7.0); const double hd = 60; var r = i < 150 ? 0.7 : 0.55;
            return (t0.AddDays(i), hu, hu - r * (hu - hd), hd);
        }).ToList();
        var x = Seepage.DrainEffectiveness(d);
        Assert.Equal(ResultStatus.Valid, x.Status);
        Assert.Equal(0.7, x.Baseline!.Value, 6); Assert.True(x.Change < -0.1);
    }

    [Fact] // R07.5 TC-04/05 + SP-08: vật liệu mang theo → xác minh khẩn; Q tăng theo H bình thường → không kết luận
    public void InternalErosionScreen()
    {
        var urgent = Seepage.ScreenInternalErosion(new(null, null, null, true, false));
        Assert.True(urgent.UrgentVerification); Assert.Equal(EvidenceStatus.Supported, urgent.Evidence);
        var normal = Seepage.ScreenInternalErosion(new(false, false, false, false, false));
        Assert.False(normal.UrgentVerification); Assert.Equal(EvidenceStatus.Refuted, normal.Evidence);
    }

    // ---------------------------------------------------------------- R07.4
    private static Stability.Section Block(double b, double h) => new([(0, 0), (b, 0), (b, h), (0, h)], 24);

    [Fact] // TC-01 cân bằng lực/mômen: khối chữ nhật B = 10, H = 20, nước 15 m, φ = 45°, c = 0, không thoát nước
    public void TC01_RectangularBlock_HandCalculation()
    {
        var r = Stability.GravitySection(Block(10, 20), new("U1", "Bình thường", 15, 0, 0, 45));
        Assert.Equal(ResultStatus.Valid, r.Status);
        const double W = 24 * 200, P = 0.5 * 9.81 * 225, U = 0.5 * 9.81 * 15 * 10;
        Assert.Equal(P, r.SumH, 6); Assert.Equal(U, r.Uplift, 6); Assert.Equal(W - U, r.NEffective, 6);
        Assert.Equal((W - U) / P, r.SlidingFs, 6);
        // hợp lực tới mũi: [W·5 − P·5 − U·(10 − 10/3)]/N
        var xr = (W * 5 - P * 5 - U * (10 - 10.0 / 3)) / (W - U);
        Assert.Equal(xr, r.ResultantFromToe, 6);
        Assert.True(r.InMiddleThird);
        Assert.Equal((W - U) / 10 * (1 + 6 * (5 - xr) / 10), r.SigmaToe, 6);
    }

    [Fact] // TC-02: đẩy nổi nhiều đoạn có hàng thoát nước (E nhập) và TC-08 mất thoát nước (E = 0) → FS giảm
    public void TC02_TC08_DrainEffect()
    {
        var withDrain = Stability.GravitySection(Block(10, 20), new("D", "Có thoát nước", 15, 0, 0, 45, DrainX: 2, DrainEfficiency: 0.5));
        var noDrain = Stability.GravitySection(Block(10, 20), new("N", "Mất thoát nước", 15, 0, 0, 45, DrainX: 2, DrainEfficiency: 0));
        Assert.True(withDrain.Uplift < noDrain.Uplift); Assert.True(withDrain.SlidingFs > noDrain.SlidingFs);
        // E = 0: trùng phân bố tuyến tính
        Assert.Equal(0.5 * 9.81 * 15 * 10, noDrain.Uplift, 6);
    }

    [Fact] // TC-03: lực pháp tuyến hữu hiệu âm → không phát hành FS
    public void TC03_NegativeNormal_ReviewRequired()
    {
        var r = Stability.GravitySection(new([(0, 0), (10, 0), (10, 2), (0, 2)], 5), new("X", "Nổi", 30, 0, 0, 45));
        Assert.Equal(ResultStatus.ReviewRequired, r.Status); Assert.True(double.IsNaN(r.SlidingFs));
    }

    [Fact] // TC-04: hợp lực ngoài lõi → đáy nứt, ứng suất gót = 0, chiều dài nén = 3·xr
    public void TC04_CrackedBase()
    {
        var r = Stability.GravitySection(Block(12, 30), new("C", "Nứt", 20, 0, 0, 45));
        Assert.Equal(ResultStatus.Valid, r.Status);
        Assert.False(r.InMiddleThird); Assert.True(r.CrackLength > 0); Assert.Equal(0, r.SigmaHeel);
        Assert.Equal(3 * r.ResultantFromToe, r.CompressedLength, 3);
    }

    [Fact] // TC-06 / P1-07: đập vòm không dùng lật 2D
    public void TC06_ArchDam_NotApplicable()
    {
        Assert.Equal(ResultStatus.NotApplicable, Stability.GravitySection(Block(10, 20), new("A", "Vòm", 15, 0, 0, 45), "DAM_ARCH").Status);
    }

    [Fact] // thiếu φ (kỹ sư chưa nhập) → không tính
    public void MissingStrength_InsufficientData()
    {
        Assert.Equal(ResultStatus.InsufficientData, Stability.GravitySection(Block(10, 20), new("U", "?", 15, 0, double.NaN, double.NaN)).Status);
    }

    [Fact] // DS-03: nêm đối xứng – Hoek & Bray: FS = tanφ·cosψ/(sinψ·sin(ξ/2))
    public void Wedge_Symmetric_MatchesWedgeFactor()
    {
        double psi = 35 * Math.PI / 180, xi = 100 * Math.PI / 180, phi = 40, w = 1000;
        double c = Math.Cos(psi), s = Math.Sin(psi);
        (double, double, double) e1 = (1, 0, 0), e2 = (0, s, c);
        var n1 = (Math.Sin(xi / 2) * e2.Item1 + Math.Cos(xi / 2) * e1.Item1, Math.Sin(xi / 2) * e2.Item2, Math.Sin(xi / 2) * e2.Item3);
        var n2 = (Math.Sin(xi / 2) * e2.Item1 - Math.Cos(xi / 2) * e1.Item1, Math.Sin(xi / 2) * e2.Item2, Math.Sin(xi / 2) * e2.Item3);
        var r = Stability.Wedge((0, 0, -w), n1, n2, 1, 1, 0, phi, 0, phi);
        var expect = Math.Tan(phi * Math.PI / 180) * c / (s * Math.Sin(xi / 2));
        Assert.Equal(expect, r.Fs, 9); Assert.Equal(r.N1, r.N2, 9);
    }

    [Fact] // EWMA/CUSUM/điểm thay đổi phát hiện bước nhảy; kẹt số
    public void Anomaly_Detectors()
    {
        var rnd = new Random(3);
        var y = Enumerable.Range(0, 200).Select(i => (i < 120 ? 0 : 3.0) + (rnd.NextDouble() - 0.5)).ToList();
        var cp = Anomaly.ChangePoint(y); Assert.NotNull(cp); Assert.InRange(cp!.Value.Index, 118, 122);
        var z = Anomaly.Standardize(y.Take(100).Concat(y.Skip(100)).ToList()).Select(v => v ?? 0).ToList();
        Assert.True(Anomaly.Cusum(z).Index >= 0);
        Assert.True(Anomaly.Stuck([.. Enumerable.Repeat(5.0, 20)]));
        Assert.False(Anomaly.Stuck(y));
    }

    [Fact] // vòng đời sự kiện: không đóng thẳng từ NEW, mở lại được từ CLOSED
    public void EventLifecycle()
    {
        Assert.False(EventStatus.CanMove(EventStatus.New, EventStatus.Closed));
        Assert.True(EventStatus.CanMove(EventStatus.Closed, EventStatus.Reopened));
        Assert.True(EventStatus.CanMove(EventStatus.New, EventStatus.Acknowledged));
    }
}
