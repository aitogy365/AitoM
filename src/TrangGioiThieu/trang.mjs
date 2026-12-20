// Danh mục trang công khai (AITOGY-GSM-WEB-R01). Mỗi mã WEB-xx thêm trang của mình vào đây.
// Nội dung chữ lấy NGUYÊN VĂN mục 5 của yêu cầu – đặt trong noi-dung.mjs, không viết chữ trực tiếp ở đây.

/** @type {{ duong: string, tieuDe: string, moTa?: string, than: () => string, chuyenHuong?: boolean, script?: string[] }[]} */
export const TRANG = [
  // WEB-01: trang gốc mang script chuyển hướng liên kết cũ /#/… → /app/#/…; nội dung trang chủ ở WEB-02.
  { duong: '/', tieuDe: 'AitoGSM', than: () => '', chuyenHuong: true },
]
