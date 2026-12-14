using AitoMonitoring.Domain.Engineering;
using AitoMonitoring.Domain.Setup;

namespace AitoMonitoring.UnitTests.Setup;

/// <summary>Thư viện thiết lập lập sẵn (QĐ 24/11/2026): loại cảm biến/datalogger, khớp kênh, hệ số theo tờ Calibration, 3 ngưỡng, tọa độ.</summary>
public sealed class SetupLibraryTests
{
    [Fact]
    public void ThuVien_MoiLoaiCamBien_DungCongThucCoTrongBoCongThuc_VaDonViCoNghia()
    {
        Assert.Equal(SetupLibrary.SensorTypes.Count, SetupLibrary.SensorTypes.Select(t => t.Code).Distinct().Count());
        foreach (var t in SetupLibrary.SensorTypes)
        {
            Assert.NotEmpty(t.Signals);
            Assert.NotEmpty(t.Quantities);
            Assert.Equal(t.Signals.Count, t.Signals.Select(s => s.Code).Distinct().Count());
            foreach (var m in t.Methods)
            {
                var info = EngineeringMethods.Find(m);
                Assert.NotNull(info);
                // không dùng mã cũ cho khai báo mới; bí danh THEO HÃNG (GEOKON_/GEOSITER_ – QĐ 25/11) là mã mới mang ký hiệu của hãng
                Assert.True(info!.AliasOf is null || EngineeringMethods.BrandOf(m) is not null, $"{t.Code}: {m} là mã cũ");
                foreach (var s in t.Signals)
                    Assert.Equal(s.Kind switch
                    {
                        SignalKinds.VibratingWire => InputKinds.Frequency, SignalKinds.Current => InputKinds.Current,
                        SignalKinds.Thermistor => InputKinds.Temperature, _ => InputKinds.Voltage,
                    }, info.InputKind);
            }
            foreach (var q in t.Quantities) { Assert.NotEmpty(q.Units); Assert.All(q.Ranges, r => Assert.True(r[0] < r[1])); }
        }
        Assert.Equal(6, SetupLibrary.DataloggerTypes.Count); // + ACE ADL-200A (25/11)
        Assert.Equal((16, ChannelKinds.VibratingWire), (SetupLibrary.Datalogger("ACE_ADL200A_R01")!.DefaultChannels, SetupLibrary.Datalogger("ACE_ADL200A_R01")!.ChannelKind));
        Assert.Equal(8, SetupLibrary.Datalogger("SENECA_Z8AI_R02")!.DefaultChannels);
    }

    [Theory]
    [InlineData(SignalKinds.VibratingWire, ChannelKinds.VibratingWire, true)]
    [InlineData(SignalKinds.VibratingWire, ChannelKinds.Analog, false)]
    [InlineData(SignalKinds.Current, ChannelKinds.Analog, true)]
    [InlineData(SignalKinds.Voltage, ChannelKinds.Analog, true)]
    [InlineData(SignalKinds.Current, ChannelKinds.VibratingWire, false)]
    public void TinHieu_ChiCamVaoKenhDungLoai(string signal, string channel, bool ok) => Assert.Equal(ok, SignalKinds.Fits(signal, channel));

    [Fact]
    public void CamBienNhieuTinHieu_ChiemNhieuKenh()
    {
        Assert.Equal(2, SetupLibrary.Sensor("MA_TILT_2AXIS")!.Signals.Count);
        Assert.Equal(3, SetupLibrary.Sensor("VW_EXTENSOMETER_3")!.Signals.Count);
        Assert.True(SetupLibrary.Sensor("VW_PIEZOMETER")!.Signals.Single().WithTemperature); // dây rung: tần số + nhiệt trên cùng kênh
        Assert.False(SetupLibrary.Sensor("MA_SENSOR")!.Signals.Single().WithTemperature);
    }

    [Fact]
    public void HeSo_TheoToCalibration_Analog_LayTuDaiDo()
    {
        var vw = SetupLibrary.CalibrationFields(EngineeringMethods.VwLinear, "kPa");
        Assert.Contains(vw, f => f.Name == "G" && f.Required && f.Unit == "kPa / digit");
        Assert.Contains(vw, f => f.Name == "K" && !f.Required);
        Assert.Empty(SetupLibrary.CalibrationFields(EngineeringMethods.Analog420, "kPa")); // 4–20 mA: không nhập hệ số, tính từ dải đo
        var full = SetupLibrary.FullCoefficients(EngineeringMethods.Analog420, new Dictionary<string, double>(), 0, 700);
        Assert.Equal((0d, 700d), (full["X_LOW"], full["X_HIGH"]));
        var r = EngineeringMethods.Compute(EngineeringMethods.Analog420, new Calibration(full, "kPa"), null, new FormulaParameters(OutputKinds.Pressure, false),
            new MethodInput(12, null));
        Assert.Equal(350, r.Value!.Value, 9);
        var v = SetupLibrary.FullCoefficients(EngineeringMethods.AnalogVoltage, new Dictionary<string, double>(), -15, 15);
        Assert.Equal((0d, 10d), (v["V_LOW"], v["V_HIGH"])); // mặc định 0–10 V
    }

    [Fact]
    public void BaNguong_BatBuoc_DungThuTu()
    {
        Assert.NotNull(SetupLibrary.Thresholds(">", 400, null, 600).Error);
        Assert.NotNull(SetupLibrary.Thresholds(">", 400, 600, 500).Error);
        Assert.NotNull(SetupLibrary.Thresholds("<", 10, 20, 30).Error);
        Assert.NotNull(SetupLibrary.Thresholds("=", 1, 2, 3).Error);
        var (levels, err) = SetupLibrary.Thresholds(">", 400, 500, 600);
        Assert.Null(err);
        Assert.Equal(["YELLOW", "ORANGE", "RED"], levels!.Select(l => l.Code));
        Assert.Equal([1, 2, 3], levels!.Select(l => l.Rank));
        Assert.Empty(AitoMonitoring.Domain.Alarms.ThresholdEngine.Validate("kPa", levels!)); // hợp lệ theo bộ máy cảnh báo
        Assert.Empty(AitoMonitoring.Domain.Alarms.ThresholdEngine.Validate("mm", SetupLibrary.Thresholds("<", -10, -20, -30).Levels!));
    }

    [Theory]
    [InlineData(21.0285, 105.8542, true)]
    [InlineData(null, 105.8, false)]
    [InlineData(91.0, 105.8, false)]
    [InlineData(21.0, 181.0, false)]
    [InlineData(0.0, 0.0, false)]
    public void ToaDo_KieuGoogleMaps(double? lat, double? lon, bool ok) => Assert.Equal(ok, SetupLibrary.CheckLatLon(lat, lon) is null);
}
