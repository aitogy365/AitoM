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
  hero: { tep: 'tong-quan-hero.webp', rong: 1600, cao: 1000, co: false },
  'tong-quan': { tep: 'tong-quan.webp', rong: 1200, cao: 750, co: false },
  'canh-bao': { tep: 'canh-bao.webp', rong: 1200, cao: 750, co: false },
  'du-lieu': { tep: 'du-lieu.webp', rong: 1200, cao: 750, co: false },
  'bao-cao': { tep: 'bao-cao.webp', rong: 1200, cao: 750, co: false },
}

/** Liên kết «hồ sơ năng lực» ở khối AITOGY (WEB-02) – CHỜ CHỦ DỰ ÁN cấp địa chỉ; null = chưa hiện liên kết. */
export const HO_SO_NANG_LUC = null

/**
 * Câu cam kết phản hồi trên trang Dịch vụ (W-QĐ-06; mặc định đề xuất: báo nhận trong 4 giờ làm việc, báo giá sơ bộ trong 2 ngày làm việc).
 * CHỜ CHỦ DỰ ÁN duyệt câu chữ → null = chưa hiện.
 */
export const CAM_KET_PHAN_HOI = null


/**
 * Ảnh OG 1200×630 (WEB-07): làm từ ảnh màn hình THẬT + logo, không dùng cảnh AI. Đặt tệp vào tai-nguyen/anh/ rồi khai báo
 * { tep: 'og-aitogsm.jpg' }. CHỜ CHỦ DỰ ÁN cấp ảnh → null = chưa khai og:image.
 */
export const OG_ANH = null

/**
 * WEB-14: mã QR Zalo CÁ NHÂN (danh thiếp Zalo «Aitogy», chủ dự án gửi 21/12/2026 – W-QĐ-05 chốt Zalo cá nhân).
 * url = nội dung giải mã từ ảnh gốc; tep = ảnh đã cắt + đen trắng (tai-nguyen/anh/), canh = cạnh ảnh (px).
 */
export const ZALO_QR = { url: 'https://zaloapp.com/qr/p/1m2vbpaybygyn', tep: 'zalo-qr.png', canh: 320 }

/** Nút Zalo nổi trên di động (WEB-13) – mở cùng danh thiếp với mã QR (không phụ thuộc quyền «tìm bằng số điện thoại»). */
export const ZALO = ZALO_QR.url

/**
 * WEB-16: nút «Vào xem demo» – mở trang Đăng nhập của ứng dụng với tài khoản demo điền sẵn (email + mật khẩu demo công khai,
 * quyết định chủ dự án 21/12/2026; máy chủ cấp qua GET /api/v1/auth/demo, chỉ xem dự án giả lập).
 */
export const DEMO_URL = '/app/?demo=1'
