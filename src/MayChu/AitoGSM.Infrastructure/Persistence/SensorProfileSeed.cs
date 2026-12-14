namespace AitoMonitoring.Infrastructure.Persistence;

/// <summary>
/// Hồ sơ model cảm biến G3 đợt 1 (QĐ-G3-03): chỉ hai model có tài liệu hãng trong hồ sơ dự án (mức xác minh 2 – chưa có chứng chỉ serial).
/// VERIFIED ở đây = tài liệu model đã được chủ dự án chấp nhận làm căn cứ; hệ số serial vẫn bắt buộc qua chứng chỉ được duyệt.
/// </summary>
public static class SensorProfileSeed
{
    public static readonly SensorProfile[] All =
    [
        new()
        {
            Code = "BGK_4500SV", Manufacturer = "BGK", ModelCode = "4500SV/SVR", SensorGroup = "VW-PZ",
            AllowedMethods = ["VW_BGK_LINEAR", "VW_BGK_POLY2", "VW_LINEAR", "VW_POLY2"], VerificationLevel = 2, Status = "VERIFIED",
            SourceDoc = "BGK-4500SV/SVR Vibrating Wire Water Level Meter – Installation and Operation Manual Rev. A 2025 (thư mục DAQ/Geositer)",
            Notes = "Áp kế/đo mực nước dây rung có thông hơi. Hệ số G/K hoặc A/B/K theo Inspection Certificate của từng serial; C tính lại từ zero hiện trường.",
        },
        new()
        {
            Code = "GEOSITER_VW_CRACK", Manufacturer = "Geositer", ModelCode = "VW Crack Meter", SensorGroup = "VW-JM",
            AllowedMethods = ["VW_GEOSITER_CRACK_LINEAR", "VW_LINEAR", "VW_POLY2"], VerificationLevel = 2, Status = "VERIFIED",
            SourceDoc = "Geositer Vibrating Wire Crack Meter manual §5.1",
            Notes = "D = (R1−R0)·G + (T1−T0)·K. Ví dụ số trong tài liệu hãng sai số học (12.446 thay vì 3.916 mm) – G3-R07, đã hỏi hãng.",
        },
        // ---- SENSOR_ENGINE R01 (rfcode/7), QĐ-SE-04/07 điều chỉnh 24/11/2026: AITOGY thiết lập hồ sơ hiệu chuẩn là căn cứ.
        P("GEOKON_4500", "Geokon", "4500 VW Piezometer", "VW-PZ", ["VW_LINEAR", "VW_POLY2"], "SENSOR_ENGINE R01 F-002/003/004 (Geokon 4500 manual)", "Khí áp UNVENTED_DELTA cho loại kín; vented không trừ."),
        P("GEOKON_4800", "Geokon", "4800 Earth Pressure Cell", "VW-EP", ["VW_LINEAR", "VW_POLY2"], "SENSOR_ENGINE R01 F-005 (Geokon 4800 manual)", "Áp lực tổng; không tự suy ra áp lực hữu hiệu."),
        P("GEOKON_4420", "Geokon", "4420 Crackmeter", "VW-JM", ["VW_GEOKON_4420_KR", "VW_LINEAR", "VW_POLY2"], "SENSOR_ENGINE R01 F-009/010/011 (Geokon 4420 manual)", "M, B theo dải hành trình model."),
        P("GEOKON_4000", "Geokon", "4000/4050 VW Strain Gauge", "VW-SG", ["VW_LINEAR", "VW_CONCRETE_STRAIN"], "SENSOR_ENGINE R01 F-006/007 (Geokon 4000 manual)", "Số đọc theo chế độ hãng → đặt DigitScale cho đúng; CF2 theo bê tông thực tế."),
        P("GEOSITER_GS_P01", "Geositer", "GS-P01 Piezometer", "VW-PZ", ["VW_LINEAR", "VW_POLY2"], "SENSOR_ENGINE R01 F-012/013", "Tuyến tính và đa thức loại trừ nhau (SE-ICD-021)."),
        P("GEOSITER_EP", "Geositer", "Earth Pressure Cell", "VW-EP", ["VW_LINEAR_KB"], "SENSOR_ENGINE R01 F-014", "Nhãn K/b theo chứng chỉ; đơn vị b theo chứng chỉ."),
        P("GEOSITER_VWJM01", "Geositer", "GS-VWJM01 Joint Meter", "VW-JM", ["VW_LINEAR", "VW_POLY2"], "SENSOR_ENGINE R01 F-015", null),
        P("GEOSITER_SG02", "Geositer", "GS-SG02 Embedment Strain Gauge", "VW-SG", ["VW_LINEAR"], "SENSOR_ENGINE R01 F-016", null),
        P("GEOSITER_RSM01", "Geositer", "GS-RSM01 Rebar Strain Meter", "VW-RB", ["VW_LINEAR_KB_REVERSED"], "SENSOR_ENGINE R01 F-017", "Lực dọc N = K(F0−Fi)+b(Ti−T0) – chiều ngược; ứng suất cần diện tích thực."),
        P("ENCARDIO_EDS20V", "Encardio Rite", "EDS-20V-E Strain Gauge", "VW-SG", ["VW_LINEAR"], "SENSOR_ENGINE R01 F-020", "GF theo Hz² → DigitScale = 1; theo digit → mặc định."),
        P("ENCARDIO_EPP30V", "Encardio Rite", "EPP-30V Piezometer", "VW-PZ", ["VW_LINEAR", "VW_POLY2"], "SENSOR_ENGINE R01 F-022", "Hệ số theo hồ sơ AITOGY thiết lập."),
        P("ENCARDIO_ELC31V", "Encardio Rite", "ELC-31V Load Cell", "VW-LC", ["VW_LINEAR", "VW_POLY2"], "SENSOR_ENGINE R01 F-023", "Hệ số theo hồ sơ AITOGY thiết lập."),
        P("THERMISTOR_SH", "Nhiều hãng", "Thermistor (Steinhart-Hart)", "THERMISTOR", ["THERMISTOR_SH"], "SENSOR_ENGINE R01 F-021", "A/B/C đúng loại nhiệt điện trở; datalogger đã trả °C thì không dùng."),
        P("ANALOG_4_20MA", "Nhiều hãng", "Transmitter 4–20 mA", "ANALOG", ["ANALOG_CURRENT_4_20"], "SENSOR_ENGINE R01 F-024", "4 mA không mặc nhiên là 0 kỹ thuật; lỗi vòng theo NAMUR NE43 hoặc dải hãng."),
        P("ANALOG_VOLTAGE", "Nhiều hãng", "Transmitter điện áp", "ANALOG", ["ANALOG_VOLTAGE"], "SENSOR_ENGINE R01 F-025", "Kiểm chuỗi đơn vị mV/V."),
    ];

    private static SensorProfile P(string code, string manufacturer, string model, string group, string[] methods, string source, string? notes) => new()
    {
        Code = code, Manufacturer = manufacturer, ModelCode = model, SensorGroup = group, AllowedMethods = methods, VerificationLevel = 2, Status = "VERIFIED",
        SourceDoc = source, Notes = notes,
    };
}
