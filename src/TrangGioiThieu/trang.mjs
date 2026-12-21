// Danh mục trang công khai (AITOGY-GSM-WEB-R01). Mỗi mã WEB-xx thêm trang của mình vào đây.
// Chữ lấy theo ngôn ngữ đang dựng (ngon-ngu.mjs): VI = NGUYÊN VĂN mục 5 (noi-dung.mjs) + nhãn giao diện (nhan-giao-dien.mjs).
import { MENU } from './khung.mjs'
import { nd } from './ngon-ngu.mjs'
import { trangChu } from './trang-chu.mjs'
import { trangThietBi } from './thiet-bi.mjs'
import { trangDichVu } from './dich-vu.mjs'
import { trangLienHe } from './lien-he.mjs'
import { trangPhapLy } from './phap-ly.mjs'

/**
 * meta: khóa trong META (mục 5.6) → <title> + description; tieuDeKhoa: khóa nhãn trong NHAN khi trang chưa có meta 5.6.
 * chiMuc: trang cho phép lập chỉ mục (WEB-07: bỏ noindex, canonical, OG, có trong sitemap.xml). menu: khóa nhãn menu trong NHAN.
 * @type {{ duong: string, meta?: string, tieuDeKhoa?: string, chiMuc?: boolean, than: () => string, chuyenHuong?: boolean, menu?: string, script?: string[] }[]}
 */
export const TRANG = [
  // WEB-01: trang gốc mang script chuyển hướng liên kết cũ /#/… → /app/#/…; WEB-02: nội dung trang chủ (mục 5.1).
  { duong: '/', meta: '/', chiMuc: true, than: trangChu, chuyenHuong: true },
  // WEB-03: mục 5.2
  { duong: '/thiet-bi', meta: '/thiet-bi', chiMuc: true, than: trangThietBi, menu: 'thietBi' },
  // WEB-04: mục 5.3
  { duong: '/dich-vu', meta: '/dich-vu', chiMuc: true, than: trangDichVu, menu: 'dichVu' },
  // WEB-05: mục 5.4 – 2 biểu mẫu gửi API công khai /api/v1/cong-khai/lien-he
  { duong: '/lien-he', meta: '/lien-he', chiMuc: true, than: trangLienHe, menu: 'lienHe', script: ['/js/lien-he.js'] },
  // WEB-06: trang khung pháp lý – nội dung mục 5.5 CHƯA CÓ trong tài liệu (CHỜ CHỦ DỰ ÁN / luật sư); WEB-07: bản thảo → giữ noindex, không vào sitemap
  { duong: '/dieu-khoan', tieuDeKhoa: 'dieuKhoanTieuDe', than: () => trangPhapLy(nd().CHAN_TRANG.dieuKhoan) },
  { duong: '/bao-mat', tieuDeKhoa: 'baoMatTieuDe', than: () => trangPhapLy(nd().CHAN_TRANG.baoMat) },
]

/** Tiêu đề + mô tả của trang theo ngôn ngữ đang dựng. */
export const tieuDeCua = t => t.meta ? { tieuDe: nd().META[t.meta].title, moTa: nd().META[t.meta].description } : { tieuDe: nd().NHAN[t.tieuDeKhoa] }

// Thanh menu theo thứ tự danh mục
for (const t of TRANG) if (t.menu) MENU.push({ duong: t.duong, khoa: t.menu })
