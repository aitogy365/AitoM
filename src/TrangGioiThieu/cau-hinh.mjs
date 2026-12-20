// Cấu hình chung trang giới thiệu (AITOGY-GSM-WEB-R01). Mọi giá trị «dễ thay» đặt ở MỘT chỗ này.

/** Tên miền công khai (canonical, sitemap, OG). */
export const TEN_MIEN = 'https://monitoring.aitogy.vn'

/**
 * Logo: dùng logo hiện hành cho đến khi logo AitoGSM mới được duyệt (Cổng G4).
 * Đổi logo = thay tệp nguồn ở đây (tệp được chép vào /anh/ khi build).
 */
export const LOGO = { nguon: '../GiaoDien/AitoGSM.Web/public/logo-aitogsm.svg', ten: 'logo-aitogsm.svg', rong: 36, cao: 36 }

/** Đường dẫn ứng dụng quan trắc (SPA) – W-QĐ-01. */
export const DUONG_APP = '/app/'

/**
 * Ảnh màn hình thật (WEB-02): chụp từ AitoGSM, dự án DEMO/giả lập → luôn kèm nhãn «Dữ liệu thử» (khung.mjs tự gắn).
 * Đặt tệp WebP vào tai-nguyen/anh/<tep> rồi đổi co: true và kích thước thật. CHỜ CHỦ DỰ ÁN cấp/duyệt ảnh chụp.
 */
export const ANH = {
  hero: { tep: 'tong-quan-hero.webp', rong: 1600, cao: 1000, co: false, alt: 'Ảnh màn hình AitoGSM' },
  'tong-quan': { tep: 'tong-quan.webp', rong: 1200, cao: 750, co: false, alt: 'Ảnh màn hình AitoGSM' },
  'canh-bao': { tep: 'canh-bao.webp', rong: 1200, cao: 750, co: false, alt: 'Ảnh màn hình AitoGSM' },
  'du-lieu': { tep: 'du-lieu.webp', rong: 1200, cao: 750, co: false, alt: 'Ảnh màn hình AitoGSM' },
  'bao-cao': { tep: 'bao-cao.webp', rong: 1200, cao: 750, co: false, alt: 'Ảnh màn hình AitoGSM' },
}

/** Liên kết «hồ sơ năng lực» ở khối AITOGY (WEB-02) – CHỜ CHỦ DỰ ÁN cấp địa chỉ; null = chưa hiện liên kết. */
export const HO_SO_NANG_LUC = null

/**
 * Câu cam kết phản hồi trên trang Dịch vụ (W-QĐ-06; mặc định đề xuất: báo nhận trong 4 giờ làm việc, báo giá sơ bộ trong 2 ngày làm việc).
 * CHỜ CHỦ DỰ ÁN duyệt câu chữ → null = chưa hiện.
 */
export const CAM_KET_PHAN_HOI = null

/**
 * Câu báo kết quả sau khi gửi biểu mẫu Liên hệ (WEB-05). Mục 5.4 KHÔNG có câu này → tạm dùng câu ngắn trung tính,
 * CHỜ CHỦ DỰ ÁN duyệt câu chữ.
 */
export const THONG_BAO_GUI = { ok: 'Đã gửi.', loi: 'Chưa gửi được.' }

/**
 * Ảnh OG 1200×630 (WEB-07): làm từ ảnh màn hình THẬT + logo, không dùng cảnh AI. Đặt tệp vào tai-nguyen/anh/ rồi khai báo
 * { tep: 'og-aitogsm.jpg' }. CHỜ CHỦ DỰ ÁN cấp ảnh → null = chưa khai og:image.
 */
export const OG_ANH = null

/** Nút Zalo nổi trên di động (WEB-13) – W-QĐ-05, mặc định đề xuất zalo.me theo số hotline. CHỜ CHỦ DỰ ÁN chốt (hoặc thay bằng Zalo OA). */
export const ZALO = 'https://zalo.me/0867751331'
