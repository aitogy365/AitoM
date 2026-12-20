// Danh mục trang công khai (AITOGY-GSM-WEB-R01). Mỗi mã WEB-xx thêm trang của mình vào đây.
import { MENU } from './khung.mjs'
import { trangChu } from './trang-chu.mjs'
import { trangThietBi } from './thiet-bi.mjs'
import { trangDichVu } from './dich-vu.mjs'
import { trangLienHe } from './lien-he.mjs'
import { trangPhapLy } from './phap-ly.mjs'
import { META } from './noi-dung.mjs'
// Nội dung chữ lấy NGUYÊN VĂN mục 5 của yêu cầu – đặt trong noi-dung.mjs, không viết chữ trực tiếp ở đây.

/** chiMuc: trang cho phép lập chỉ mục (WEB-07: bỏ noindex, canonical, OG, có trong sitemap.xml).
 * @type {{ duong: string, tieuDe: string, moTa?: string, chiMuc?: boolean, than: () => string, chuyenHuong?: boolean, menu?: string, script?: string[] }[]} */
export const TRANG = [
  // WEB-01: trang gốc mang script chuyển hướng liên kết cũ /#/… → /app/#/…; WEB-02: nội dung trang chủ (mục 5.1).
  { duong: '/', tieuDe: META['/'].title, moTa: META['/'].description, chiMuc: true, than: trangChu, chuyenHuong: true },
  // WEB-03: mục 5.2; tiêu đề theo mục 5.6
  { duong: '/thiet-bi', tieuDe: META['/thiet-bi'].title, moTa: META['/thiet-bi'].description, chiMuc: true, than: trangThietBi, menu: 'Thiết bị tương thích' },
  // WEB-04: mục 5.3
  { duong: '/dich-vu', tieuDe: META['/dich-vu'].title, moTa: META['/dich-vu'].description, chiMuc: true, than: trangDichVu, menu: 'Dịch vụ và chi phí' },
  // WEB-05: mục 5.4 – 2 biểu mẫu gửi API công khai /api/v1/cong-khai/lien-he
  { duong: '/lien-he', tieuDe: META['/lien-he'].title, moTa: META['/lien-he'].description, chiMuc: true, than: trangLienHe, menu: 'Liên hệ', script: ['/js/lien-he.js'] },
  // WEB-06: trang khung pháp lý – nội dung mục 5.5 CHƯA CÓ trong tài liệu (CHỜ CHỦ DỰ ÁN / luật sư); WEB-07: bản thảo → giữ noindex, không vào sitemap
  { duong: '/dieu-khoan', tieuDe: 'Điều khoản sử dụng — AitoGSM', than: () => trangPhapLy('Điều khoản sử dụng') },
  { duong: '/bao-mat', tieuDe: 'Bảo mật dữ liệu — AitoGSM', than: () => trangPhapLy('Bảo mật dữ liệu') },
]

// Thanh menu theo thứ tự danh mục
for (const t of TRANG) if (t.menu) MENU.push({ duong: t.duong, nhan: t.menu })
