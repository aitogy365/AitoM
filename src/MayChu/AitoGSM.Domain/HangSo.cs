namespace AitoGSM.Domain;

/// <summary>
/// Hằng số kỹ thuật dùng chung. WEB-11 (AITOGY-GSM-WEB-R01) – lỗi T03 phụ lục kiểm tra 16/12/2026: γw chưa thống nhất giữa các mô-đun
/// (9,81 và 9,80665). Mọi mô-đun Tools / Dam Safe dùng HangSo.GammaW; giá trị theo W-QĐ-03 (mặc định đề xuất 9,81 kN/m³).
/// Không áp cho công thức hiệu chuẩn theo phiếu hãng (Engineering – hệ số F/0,10197 do hãng quy định).
/// </summary>
public static class HangSo
{
    /// <summary>Trọng lượng riêng của nước γw (kN/m³) – 1 m cột nước = 9,81 kPa.</summary>
    public const double GammaW = 9.81;

    /// <summary>γw theo N/m³ (mô hình FEM dùng đơn vị N, m, Pa).</summary>
    public const double GammaWNm3 = GammaW * 1000;
}
