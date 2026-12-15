namespace AitoGSM.Infrastructure.Persistence;

/// <summary>
/// Hồ sơ thiết bị gốc – CHỈ từ hồ sơ DAQ chủ dự án đã duyệt (QĐ-G2-01, 23/11/2026). Không chứa register map/hệ số:
/// register map Seneca nằm trong adapter kèm trích dẫn tài liệu. Model thiếu đặc tả dây (C2000 CSV thật, OG-MIX2026
/// phụ lục opcode) ở trạng thái BLOCKED_VENDOR_SPEC → collector không chạy chế độ nhận thật.
/// </summary>
public static class DeviceProfileSeed
{
    public static readonly DeviceProfile[] All =
    [
        new()
        {
            Code = "SENECA_Z8AI_R02", Manufacturer = "Seneca", ModelCode = "Z-8AI", InterfaceType = "MODBUS_RTU", SpecVersion = "R02",
            ClockPolicy = "EDGE_ASSIGNED", ApprovalStatus = "APPROVED",
            SourceDoc = "AitoMonitoring_SENECA_Z8AI_SRS-ICD_ThuatToan_R02_TCP_4G; BIEN_BAN_CHOT_SENECA_R02; Seneca MI00259-3-EN",
            Notes = "Không có đồng hồ mẫu: thời gian = lúc collector đọc (EDGE_ASSIGNED). Chỉ đọc; ghi cấu hình là bảo trì có phê duyệt.",
        },
        new()
        {
            Code = "HUASI_DCT20S_R02", Manufacturer = "Huasi", ModelCode = "DCT20S", InterfaceType = "TCP_PUSH", SpecVersion = "R02",
            ClockPolicy = "SOURCE_CLOCK", MinCycleSeconds = 300, ApprovalStatus = "APPROVED",
            SourceDoc = "AitoMonitoring_HUASI_DCT20S_SRS-ICD_ThuatToan_R02; Huasi DCT20S V2.3.2",
            Notes = "Chu kỳ dây rung >= 300 s theo thư hãng (DCT-M01). Lệnh lịch sử D0/D2/D3 khóa đến khi có bản tin hãng (DCT-M02).",
        },
        new()
        {
            Code = "HUASI_C2000_R02", Manufacturer = "Huasi", ModelCode = "C2000", InterfaceType = "SFTP_FILE", SpecVersion = "R02",
            ClockPolicy = "SOURCE_CLOCK", ApprovalStatus = "BLOCKED_VENDOR_SPEC",
            SourceDoc = "AitoMonitoring_HUASI_C2000_SRS-ICD_ThuatToan_R02",
            Notes = "Chưa có CSV thật của hãng (C2K-M01) và hệ trục X/Y/Z (C2K-M02): chỉ nhận và lưu tệp, không phân tích.",
        },
        new()
        {
            Code = "GEOSITER_VWRTU_R03", Manufacturer = "Geositer", ModelCode = "VW-RTU", InterfaceType = "TCP_PUSH", SpecVersion = "R03",
            ClockPolicy = "SOURCE_CLOCK", ApprovalStatus = "APPROVED",
            SourceDoc = "AitoMonitoring_GEOSITER_R03_SRS_ICD; Vibrating Wire RTU Parsing (EN)",
            Notes = "SL651 ASCII 30/32/33/37H; TT yyMMddHHmm theo đồng hồ thiết bị – múi giờ phải xác minh tại thiết bị (GEO-R03-SRS-10).",
        },
        new()
        {
            Code = "GEOSITER_OGMIX2026_R03", Manufacturer = "Geositer", ModelCode = "OG-MIX2026", InterfaceType = "TCP_PUSH", SpecVersion = "R03",
            ClockPolicy = "SOURCE_CLOCK", ApprovalStatus = "BLOCKED_VENDOR_SPEC",
            SourceDoc = "AitoMonitoring_GEOSITER_R03_SRS_ICD; OG-MIX2026 Q&A",
            Notes = "Thiếu phụ lục opcode/checksum/mẫu hex (GEO-R03-ICD-11).",
        },
        new()
        {
            Code = "ACE_ADL200A_R01", Manufacturer = "ACE Instrument", ModelCode = "ADL-200A", InterfaceType = "ASCII_SERIAL", SpecVersion = "R01",
            ClockPolicy = "SOURCE_CLOCK", MinCycleSeconds = 300, ApprovalStatus = "APPROVED",
            SourceDoc = "ADL-200A Specifications, Commands / Protocol (EN); Smart Logger ADL-200A manual – Documents/rfcode/ACE",
            // DATA-1 (15/12/2026): cập nhật theo QĐ 26/11/2026 (trien-khai/usr-m100/HUONG-DAN.md) – migration DATA_001
            Notes = "Lệnh ASCII >>?1,ID,MEA; máy chủ gửi lệnh ACE qua MQTT TLS, USR-M100 truyền trong suốt (QĐ 26/11/2026). Giờ đo = giờ logger, máy chủ đọc (GTT) và chỉnh khi lệch > 2 s (STT). Chỉ lệnh đo và đọc/chỉnh giờ – không ghi cấu hình logger.",
        },
    ];
}
