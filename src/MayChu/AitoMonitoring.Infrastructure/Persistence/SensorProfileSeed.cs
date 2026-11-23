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
            AllowedMethods = ["VW_BGK_LINEAR", "VW_BGK_POLY2"], VerificationLevel = 2, Status = "VERIFIED",
            SourceDoc = "BGK-4500SV/SVR Vibrating Wire Water Level Meter – Installation and Operation Manual Rev. A 2025 (thư mục DAQ/Geositer)",
            Notes = "Áp kế/đo mực nước dây rung có thông hơi. Hệ số G/K hoặc A/B/K theo Inspection Certificate của từng serial; C tính lại từ zero hiện trường.",
        },
        new()
        {
            Code = "GEOSITER_VW_CRACK", Manufacturer = "Geositer", ModelCode = "VW Crack Meter", SensorGroup = "VW-JM",
            AllowedMethods = ["VW_GEOSITER_CRACK_LINEAR"], VerificationLevel = 2, Status = "VERIFIED",
            SourceDoc = "Geositer Vibrating Wire Crack Meter manual §5.1",
            Notes = "D = (R1−R0)·G + (T1−T0)·K. Ví dụ số trong tài liệu hãng sai số học (12.446 thay vì 3.916 mm) – G3-R07, đã hỏi hãng.",
        },
    ];
}
