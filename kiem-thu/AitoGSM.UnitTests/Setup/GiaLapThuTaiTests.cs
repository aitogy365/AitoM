using System.Text.Json;
using AitoGSM.Contracts.Edge;
using AitoGSM.Contracts.Ingestion;
using AitoGSM.Domain.Engineering;
using AitoGSM.Domain.Setup;
using AitoGSM.GiaLap;

namespace AitoGSM.UnitTests.Setup;

/// <summary>
/// QM-15 – bộ thử tải 1000 cảm biến (tai-lieu/quy-mo/QM-15-THU-TAI.md): bộ sinh số liệu phải cho đúng số mẫu, mã cảm biến ổn định, dấu thời gian đúng mốc
/// chu kỳ, gửi bù theo đúng thứ tự thời gian, lô đúng hợp đồng canonical-reading-batch v1; và CHẶN chạy vào máy chủ thật / dự án không phải GIALAP… khi thiếu cờ.
/// </summary>
public sealed class GiaLapThuTaiTests
{
    private static readonly ThuTaiCauHinh MacDinh = new();
    private static readonly DateTimeOffset T0 = new(2026, 12, 21, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void MacDinh_1000CamBien_3Kenh_100Gateway_Chuky1Phut()
    {
        Assert.Equal(1000, MacDinh.CamBien);
        Assert.Equal(3, MacDinh.KenhMoiCamBien);
        Assert.Equal(100, MacDinh.Gateway);
        Assert.Equal(1, MacDinh.ChuKyPhut);
        Assert.Empty(MacDinh.Loi());
        Assert.NotEmpty(new ThuTaiCauHinh(ChuKyPhut: 7).Loi());     // chỉ 1/5/10/15/30/60 phút
        Assert.NotEmpty(new ThuTaiCauHinh(CamBien: 10, Gateway: 20).Loi()); // gateway nhiều hơn cảm biến
        Assert.NotEmpty(new ThuTaiCauHinh(CamBien: 1000, Gateway: 10).Loi()); // > 16 cảm biến/gateway (DCT20S 16 kênh)
    }

    [Fact]
    public void MaCamBien_OnDinh_KhongTrung_ChiaDeuGateway()
    {
        var dong = ThuTaiModel.DongGiaLap(MacDinh);
        Assert.Equal(3000, dong.Count);
        Assert.Equal("TT-0001", ThuTaiModel.TenCamBien(1));
        Assert.Equal("TT-1000", ThuTaiModel.TenCamBien(1000));
        Assert.Equal(1000, dong.Select(d => d.CamBien).Distinct().Count());
        Assert.Equal(3000, dong.Select(d => d.MaPhepDo).Distinct().Count());
        Assert.Equal(3000, dong.Select(d => d.SignalSourceId).Distinct().Count());
        // gọi lại → cùng mã định danh (chạy lại / gửi lại không tạo nguồn mới)
        Assert.Equal(dong.Select(d => d.SignalSourceId), ThuTaiModel.DongGiaLap(MacDinh).Select(d => d.SignalSourceId));
        Assert.All(Enumerable.Range(1, 100), g => Assert.Equal(10, dong.Where(d => d.Gateway == g).Select(d => d.CamBien).Distinct().Count()));
        Assert.Equal(1, ThuTaiModel.GatewayCua(1, MacDinh));
        Assert.Equal(100, ThuTaiModel.GatewayCua(1000, MacDinh));
        // tên ⇄ số thứ tự, serial ⇄ gateway (máy chủ trả về trong cấu hình máy thu thập)
        Assert.Equal(37, ThuTaiModel.SoCamBien("TT-0037"));
        Assert.Equal(37, ThuTaiModel.SoCamBien("TT-0037-F"));
        Assert.Null(ThuTaiModel.SoCamBien("MC1-PZ01-F"));
        Assert.Equal(14, ThuTaiModel.SerialGateway(5).Length);
        Assert.Equal(5, ThuTaiModel.SoGateway(ThuTaiModel.SerialGateway(5)));
        Assert.Null(ThuTaiModel.SoGateway("MAUDDDCT200001"));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(10)]
    public void MocDo_DungMocChuKy_DungSoLuong(int phut)
    {
        var from = T0.AddSeconds(17); // giữa chu kỳ → mốc đầu là mốc kế tiếp
        var to = T0.AddHours(2);
        var marks = ThuTaiModel.MocDo(from, to, TimeSpan.FromMinutes(phut)).ToList();
        Assert.Equal(120 / phut - 1, marks.Count); // [from, to): bỏ mốc T0 (trước from), không gồm mốc "to"
        Assert.All(marks, m => { Assert.Equal(0, m.Second); Assert.Equal(0, m.Minute % phut); Assert.Equal(TimeSpan.Zero, m.Offset); });
        Assert.Equal(T0.AddMinutes(phut), marks[0]);
        Assert.True(marks.Zip(marks.Skip(1)).All(p => p.Second - p.First == TimeSpan.FromMinutes(phut)));
        // mốc giờ Việt Nam cũng tròn (UTC+7 chia hết chu kỳ)
        Assert.All(marks, m => Assert.Equal(0, m.ToOffset(TimeSpan.FromHours(7)).Minute % phut));
    }

    [Fact]
    public void ThuongXuyen_MotMoc_MoiGatewayMotLo_DuSoMau()
    {
        var dong = ThuTaiModel.DongGiaLap(MacDinh);
        var lo = ThuTaiModel.LoTheoGateway(dong, [T0], 5000, "thuong-xuyen").ToList();
        Assert.Equal(100, lo.Count);
        Assert.Equal(3000, lo.Sum(l => l.Lo.Readings.Count));
        Assert.All(lo, l => Assert.Equal(30, l.Lo.Readings.Count));
        Assert.All(lo.SelectMany(l => l.Lo.Readings), r => Assert.Equal(T0, r.MeasuredAt));
        Assert.Equal(3000, lo.SelectMany(l => l.Lo.Readings).Select(r => (r.SignalSourceId, r.SourceSampleId)).Distinct().Count());
    }

    [Fact]
    public void Lo_DungHopDongCanonical_MaLoVaMaMauOnDinh()
    {
        var dong = ThuTaiModel.DongGiaLap(new ThuTaiCauHinh(CamBien: 20, Gateway: 2));
        var a = ThuTaiModel.LoTheoGateway(dong, [T0, T0.AddMinutes(1)], 5000, "x").ToList();
        var b = ThuTaiModel.LoTheoGateway(dong, [T0, T0.AddMinutes(1)], 5000, "x").ToList();
        Assert.Equal(a.Select(l => l.Lo.BatchId), b.Select(l => l.Lo.BatchId));      // gửi lại → cùng batchId (máy chủ trả 200 đã nhận, không ghi trùng)
        Assert.Equal(a.Count, a.Select(l => l.Lo.BatchId).Distinct().Count());
        foreach (var (_, lo) in a)
        {
            var json = JsonSerializer.SerializeToElement(lo, ThuTaiModel.Json); // bỏ trường null như máy thu thập (additionalProperties: false)
            var kq = ContractSchemas.ValidateBatch(json);
            Assert.True(kq.IsValid, string.Join("; ", kq.Violations));
        }
        var r = a[0].Lo.Readings[0];
        Assert.Equal($"{r.SourceSampleId}", ThuTaiModel.MaMau(dong.Single(d => d.SignalSourceId == r.SignalSourceId), r.MeasuredAt));
        Assert.Contains("TT-0001", r.SourceSampleId, StringComparison.Ordinal);
    }

    [Fact]
    public void GuiBu_10Gio_DungThuTuThoiGian_ChiaLoKhongQuaToiDa_KhongMatMau()
    {
        var cfg = new ThuTaiCauHinh(ChuKyPhut: 1);
        var dong = ThuTaiModel.DongGiaLap(cfg).Where(d => d.Gateway == 7).ToList();
        var reconnect = T0.AddHours(10);
        var marks = ThuTaiModel.MocDo(T0, reconnect, TimeSpan.FromMinutes(1)).ToList();
        Assert.Equal(600, marks.Count);
        var lo = ThuTaiModel.LoTheoGateway(dong, marks, 5000, "gui-bu").ToList();
        Assert.All(lo, l => Assert.InRange(l.Lo.Readings.Count, 1, 5000));
        Assert.Equal(600 * 30, lo.Sum(l => l.Lo.Readings.Count));
        var times = lo.SelectMany(l => l.Lo.Readings).Select(x => x.MeasuredAt).ToList();
        Assert.True(times.Zip(times.Skip(1)).All(p => p.First <= p.Second), "gửi bù phải theo thứ tự thời gian tăng dần (cũ trước, mới sau)");
        Assert.Equal(T0, times[0]);
        Assert.Equal(reconnect.AddMinutes(-1), times[^1]);
        // một mốc không bị cắt đôi giữa hai lô (mỗi lô chứa trọn các mốc)
        Assert.All(lo, l => Assert.Equal(0, l.Lo.Readings.Count % 30));
    }

    [Fact]
    public void GiaTri_XacDinh_HopLy_CamBienCanhBaoVuotNguongTrongCuaSo()
    {
        var dong = ThuTaiModel.DongGiaLap(MacDinh);
        var f = dong.First(d => d.CamBien == 1 && d.Loai == ThuTaiLoai.TanSo);
        var t = dong.First(d => d.CamBien == 1 && d.Loai == ThuTaiLoai.NhietDo);
        Assert.Equal(ThuTaiModel.GiaTri(f, T0), ThuTaiModel.GiaTri(f, T0));
        Assert.InRange(ThuTaiModel.GiaTri(f, T0), 2000, 3500);
        Assert.InRange(ThuTaiModel.GiaTri(t, T0), 15, 35);
        Assert.Equal(10, Enumerable.Range(1, 1000).Count(ThuTaiModel.LaCamBienCanhBao));
        var a = ThuTaiModel.DongGiaLap(MacDinh).First(d => ThuTaiModel.LaCamBienCanhBao(d.CamBien));
        var giuaCuaSo = new DateTimeOffset(2026, 12, 21, 9, 22, 0, TimeSpan.FromHours(7));
        var ngoai = giuaCuaSo.AddMinutes(10);
        Assert.True(ThuTaiModel.TrongCuaSoCanhBao(giuaCuaSo));
        Assert.False(ThuTaiModel.TrongCuaSoCanhBao(ngoai));
        Assert.True(ThuTaiModel.ApLucKpa(a.CamBien, giuaCuaSo) > ThuTaiModel.NguongDo);
        Assert.True(ThuTaiModel.ApLucKpa(a.CamBien, ngoai) < ThuTaiModel.NguongVang);
        Assert.True(ThuTaiModel.ApLucKpa(1, giuaCuaSo) < ThuTaiModel.NguongVang); // cảm biến thường không bao giờ vượt
        // tần số gửi đi suy ngược đúng áp lực mục tiêu theo công thức Geokon tuyến tính (sai số do làm tròn 0,1 Hz)
        var fa = dong.First(d => d.CamBien == a.CamBien && d.Loai == ThuTaiLoai.TanSo);
        var ta = dong.First(d => d.CamBien == a.CamBien && d.Loai == ThuTaiLoai.NhietDo);
        var p = ThuTaiModel.ApLucTuSoDoc(a.CamBien, ThuTaiModel.GiaTri(fa, giuaCuaSo), ThuTaiModel.GiaTri(ta, giuaCuaSo));
        Assert.Equal(ThuTaiModel.ApLucKpa(a.CamBien, giuaCuaSo), p, 0.2);
    }

    [Fact]
    public void UocLuong_1Nam_ChuKy10Phut()
    {
        var cfg = new ThuTaiCauHinh(ChuKyPhut: 10);
        var marks = ThuTaiModel.MocDo(T0.AddDays(-365), T0, TimeSpan.FromMinutes(10)).LongCount();
        Assert.Equal(365 * 144, marks);
        Assert.Equal(365L * 144 * 3000, ThuTaiModel.SoMau(cfg, marks));
    }

    [Theory]
    [InlineData("https://monitoring.aitogy.vn", false, true)]
    [InlineData("https://MONITORING.aitogy.vn/", false, true)]
    [InlineData("https://aitogy.vn", false, true)]
    [InlineData("https://www.aitogy.vn", false, true)]
    [InlineData("https://monitoring.aitogy.vn", true, false)]
    [InlineData("http://localhost:8080", false, false)]
    [InlineData("http://127.0.0.1:5161", false, false)]
    [InlineData("http://thu-tai.lan:8080", false, false)]
    public void ChanMayChuThat_KhiThieuCo(string url, bool coCo, bool biChan)
    {
        var loi = ThuTaiModel.KiemTraDich(new Uri(url), coCo);
        Assert.Equal(biChan, loi is not null);
        if (biChan) Assert.Contains("--cho-phep-may-chu-that", loi, StringComparison.Ordinal);
    }

    [Fact]
    public void ThamSo_MacDinhLocalhost_BienMoiTruong_VaChanMayChuThat()
    {
        var o = ThuTaiOptions.Parse(["thu-tai", "--che-do", "thuong-xuyen"], _ => null)!;
        Assert.Equal(new Uri("http://localhost:8080"), o.MayChu);
        Assert.Null(o.LoiDich);
        var env = ThuTaiOptions.Parse(["thu-tai"], k => k == "AITO_THU_TAI_MAY_CHU" ? "http://may-thu:8080" : null)!;
        Assert.Equal(new Uri("http://may-thu:8080"), env.MayChu);
        var that = ThuTaiOptions.Parse(["thu-tai", "--may-chu", "https://monitoring.aitogy.vn"], _ => null)!;
        Assert.NotNull(that.LoiDich);
        var choPhep = ThuTaiOptions.Parse(["thu-tai", "--may-chu", "https://monitoring.aitogy.vn", "--cho-phep-may-chu-that"], _ => null)!;
        Assert.Null(choPhep.LoiDich);
        var p = ThuTaiOptions.Parse(["thu-tai", "--che-do", "gui-bu", "--cam-bien", "500", "--gateway", "50", "--chu-ky", "5", "--gio-bu", "10", "--toc-do", "20"], _ => null)!;
        Assert.Equal(ThuTaiCheDo.GuiBu, p.CheDo);
        Assert.Equal(new ThuTaiCauHinh(500, 3, 50, 5), p.CauHinh);
        Assert.Equal(10, p.GioBu);
        Assert.Equal(20, p.TocDo);
        Assert.Null(ThuTaiOptions.Parse(["thu-tai", "--che-do", "khong-co"], _ => null));
    }

    [Theory]
    [InlineData("GIALAP-THU-TAI", true)]
    [InlineData("gialap-dap-dat", true)]
    [InlineData("DEMO6", false)]
    [InlineData("THAC-BAC", false)]
    [InlineData(null, false)]
    public void ChiChoDuAnGiaLap(string? code, bool duoc) => Assert.Equal(duoc, ThuTaiModel.LaDuAnGiaLap(code));

    [Fact]
    public void ThongKe_PhanVi_VaBaoCao()
    {
        Assert.Equal(5.0, ThuTaiThongKe.PhanVi([1, 2, 3, 4, 5, 6, 7, 8, 9, 10], 0.5));
        Assert.Equal(10.0, ThuTaiThongKe.PhanVi([1, 2, 3, 4, 5, 6, 7, 8, 9, 10], 0.95));
        Assert.Null(ThuTaiThongKe.PhanVi([], 0.5));
        var tk = new ThuTaiThongKe();
        tk.GhiLo(202, 30, TimeSpan.FromMilliseconds(40));
        tk.GhiLo(202, 30, TimeSpan.FromMilliseconds(60));
        tk.GhiLo(429, 0, TimeSpan.FromMilliseconds(5));
        tk.GhiLo(500, 0, TimeSpan.FromMilliseconds(5));
        tk.GhiDoTre("do-api", TimeSpan.FromSeconds(12));
        Assert.Equal(4, tk.SoYeuCau);
        Assert.Equal(1, tk.So429);
        Assert.Equal(1, tk.SoLoi);
        Assert.Equal(60, tk.SoMauDaNhan);
        var md = tk.Markdown("thuong-xuyen", new Uri("http://localhost:8080"), TimeSpan.FromMinutes(1));
        Assert.Contains("429", md, StringComparison.Ordinal);
        Assert.Contains("do-api", md, StringComparison.Ordinal);
        var csv = tk.Csv();
        Assert.StartsWith("chi_tieu,gia_tri", csv, StringComparison.Ordinal);
    }

    [Fact]
    public void GoiNhap_DungThuVienThietLap_CongThucKhopLoiTinhThat()
    {
        var type = Assert.Single(SetupLibrary.SensorTypes, t => t.Code == "VW_PIEZOMETER");
        Assert.Contains("GEOKON_LINEAR", type.Methods);
        var q = Assert.Single(type.Quantities, x => x.Code == "PRESSURE");
        Assert.Contains("kPa", q.Units);
        Assert.Equal([""], type.Signals.Select(x => x.Code));
        Assert.Contains("PORE_WATER_PRESSURE", QuantityTerms.Suggest("VW_PIEZOMETER"));
        Assert.Null(SetupLibrary.Thresholds(">", ThuTaiModel.NguongVang, ThuTaiModel.NguongCam, ThuTaiModel.NguongDo).Error);
        var info = EngineeringMethods.Find("GEOKON_LINEAR")!;
        var coef = SetupLibrary.FullCoefficients("GEOKON_LINEAR", new Dictionary<string, double> { ["G"] = ThuTaiModel.HeSoG, ["K"] = ThuTaiModel.HeSoK }, null, null);
        var p = new FormulaParameters(info.Outputs.Contains(q.Output) ? q.Output : OutputKinds.Value, coef.ContainsKey(info.TemperatureCoefficient));
        foreach (var i in new[] { 1, 50, 777, 1000 })
            foreach (var t in Enumerable.Range(0, 48).Select(h => T0.AddMinutes(h * 37)))
            {
                var (hz, tc) = (ThuTaiModel.TanSo(i, t), ThuTaiModel.NhietDo(i, t));
                var server = EngineeringMethods.Compute("GEOKON_LINEAR", new Calibration(coef, "kPa"), new ZeroReading(ThuTaiModel.SoDocZero(i), ThuTaiModel.T0), p, new MethodInput(hz, tc));
                Assert.True(server.Value is { } v && Math.Abs(v - ThuTaiModel.ApLucTuSoDoc(i, hz, tc)) < 1e-6, $"TT-{i} {t:HH:mm}: máy chủ {server.Value} ({server.Reason})");
                Assert.Equal(ThuTaiModel.ApLucKpa(i, t), server.Value!.Value, 0.2);
            }

        // gói nhập: G datalogger, N cảm biến, chỉ cảm biến cảnh báo có ngưỡng, dự án mã GIALAP…, gán máy thu thập ảo
        var cfg = new ThuTaiCauHinh(CamBien: 200, Gateway: 20);
        var goi = JsonSerializer.SerializeToElement(ThuTaiGoi.Bundle(cfg, T0.AddDays(-400)));
        Assert.Equal(ThuTaiModel.MachineHost, goi.GetProperty("machineHostname").GetString());
        var plan = goi.GetProperty("plan");
        Assert.True(ThuTaiModel.LaDuAnGiaLap(plan.GetProperty("project").GetProperty("code").GetString()));
        var dls = plan.GetProperty("dataloggers").EnumerateArray().ToList();
        Assert.Equal(20, dls.Count);
        var sensors = dls.SelectMany(d => d.GetProperty("sensors").EnumerateArray()).ToList();
        Assert.Equal(200, sensors.Count);
        Assert.Equal(2, sensors.Count(s => s.GetProperty("signals")[0].GetProperty("red").ValueKind == JsonValueKind.Number));
        Assert.All(dls, d => Assert.NotNull(ThuTaiModel.SoGateway(d.GetProperty("serial").GetString())));
    }

    [Fact]
    public void CauHinhMayThuThap_ChiLayDuAnGiaLap_CamBienTT_GatewayGLTT()
    {
        Guid G(string k) => ThuTaiModel.MaXacDinh("test:" + k);
        var (idGl, idThat) = (G("id-gl"), G("id-that"));
        var (pGl, pThat) = (G("p-gl"), G("p-that"));
        EdgeDevice Dev(string key, string serial, Guid id) => new(G(key), "Huasi", "DCT20S", serial, "ACTIVE", "HUASI_DCT20S_R02", null, null, null, null, null, null, [], id);
        EdgeSignal Sig(string code, string dim, string unit, string dev, Guid id, DateTimeOffset? to = null, int rev = 1) =>
            new(G("s:" + code), "VIA_CHANNEL", G("m:" + code + rev), code, "Q", dim, unit, G("c:" + code), G(dev), rev, T0.AddDays(-400), to, id);
        var cfg = new EdgeConfiguration(idGl, pGl, "r1", T0,
            [Dev("dl1", ThuTaiModel.SerialGateway(1), idGl), Dev("dl-that", "DCT20S0000001", idThat), Dev("dl-x", "MAUDDDCT200001", idGl)],
            [
                Sig("TT-0001-F", "frequency", "Hz", "dl1", idGl),
                Sig("TT-0001-T", "temperature", "°C", "dl1", idGl),
                Sig("TT-0002-F", "frequency", "Hz", "dl1", idGl, to: T0, rev: 1),   // ánh xạ cũ đã đóng
                Sig("TT-0002-F", "frequency", "Hz", "dl1", idGl, rev: 2),
                Sig("TT-0003-F", "frequency", "Hz", "dl-that", idThat),            // dự án thật trên cùng máy → KHÔNG gửi
                Sig("MC1-PZ01-F", "frequency", "Hz", "dl-x", idGl),               // cảm biến không phải thử tải
                Sig("TT-0999-F", "frequency", "Hz", "dl1", idGl),                 // ngoài --cam-bien 10
            ],
            Projects: [new(idGl, pGl, "GIALAP-THU-TAI", "Asia/Ho_Chi_Minh"), new(idThat, pThat, "DEMO6", "Asia/Ho_Chi_Minh")]);
        var (dong, boQua) = ThuTaiModel.DongTuCauHinh(cfg, new ThuTaiCauHinh(CamBien: 10, Gateway: 1));
        Assert.Equal(["TT-0001-F", "TT-0001-T", "TT-0002-F"], dong.Select(d => d.MaPhepDo));
        Assert.All(dong, d => { Assert.Equal(pGl, d.ProjectId); Assert.Equal(idGl, d.SourceIdentityId); Assert.Equal(1, d.Gateway); });
        Assert.Equal(2, dong.Single(d => d.MaPhepDo == "TT-0002-F").MappingRevision);
        Assert.Equal([ThuTaiLoai.TanSo, ThuTaiLoai.NhietDo, ThuTaiLoai.TanSo], dong.Select(d => d.Loai));
        Assert.Contains(boQua, b => b.Contains("DEMO6", StringComparison.Ordinal));
        Assert.Equal(3, boQua.Count);
        // không dự án GIALAP nào → không có gì để gửi
        var chiThat = cfg with { Projects = [new(idGl, pGl, "DEMO6", null), new(idThat, pThat, "DEMO6", null)] };
        Assert.Empty(ThuTaiModel.DongTuCauHinh(chiThat, new ThuTaiCauHinh(CamBien: 10, Gateway: 1)).Dong);
    }
}
