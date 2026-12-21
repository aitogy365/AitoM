// WEB-12 (AITOGY-GSM-WEB-R01): ngữ cảnh ngôn ngữ khi dựng trang. Tiếng Việt trước; bản EN chỉ sinh khi ĐỦ lời EN
// (noi-dung.en.mjs – 21/12/2026 chủ dự án giao tự dịch). Khóa bắt đầu bằng «_» là siêu dữ liệu (đường dẫn, mã), giữ nguyên giữa hai ngôn ngữ.
import * as NOI_DUNG from './noi-dung.mjs'
import { NHAN } from './nhan-giao-dien.mjs'
import { EN } from './noi-dung.en.mjs'

export { EN }
/** Bộ chữ tiếng Việt: nội dung mục 5 + nhãn giao diện. */
export const VI = { ...NOI_DUNG, NHAN }

let hien = { ma: 'vi', B: VI }
/** Bộ chữ của ngôn ngữ đang dựng. */
export const nd = () => hien.B
/** Mã ngôn ngữ đang dựng: 'vi' | 'en'. */
export const ngon = () => hien.ma
/** Dựng f() trong ngữ cảnh ngôn ngữ (ma, B). */
export function voiNgonNgu(ma, B, f) { const cu = hien; hien = { ma, B }; try { return f() } finally { hien = cu } }
/** Liên kết nội bộ theo ngôn ngữ đang dựng (EN → tiền tố /en). Không áp cho /app/ và /api/. */
export const lk = duong => hien.ma === 'en' ? '/en' + duong : duong

/** Cấu trúc khóa (chuỗi → ''), để so khuôn EN với bản VI. */
export function khuonRong(o) {
  if (typeof o === 'string') return ''
  if (Array.isArray(o)) return o.map(khuonRong)
  if (o && typeof o === 'object') return Object.fromEntries(Object.entries(o).map(([k, v]) => [k, k.startsWith('_') ? v : khuonRong(v)]))
  return o
}
/** Danh sách chỗ còn thiếu lời (chuỗi rỗng / không phải chuỗi) trong bộ chữ EN. */
export function choThieu(o, duong = '') {
  if (typeof o === 'string') return o.trim() ? [] : [duong]
  if (Array.isArray(o)) return o.flatMap((x, i) => choThieu(x, `${duong}[${i}]`))
  if (o && typeof o === 'object') return Object.entries(o).flatMap(([k, v]) => k.startsWith('_') ? [] : choThieu(v, duong ? `${duong}.${k}` : k))
  return [duong]
}
export const enDayDu = o => !!o && choThieu(o).length === 0
