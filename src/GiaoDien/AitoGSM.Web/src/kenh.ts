// GD-v3 5.2 – Cài đặt › Cảm biến & kênh: logic thuần của bảng kênh và ngăn «Gán cảm biến cho kênh Kn» (có test kenh.test.ts).
import { sortRows, type SortState } from './bang'

/** Trạng thái kênh theo hồ sơ v3 (5.2 – cột Trạng thái). */
export type TrangThaiKenh = 'CHO_GAN' | 'TRONG' | 'CHO_DUYET' | 'DANG_DUNG'
export const TRANG_THAI_KENH: readonly TrangThaiKenh[] = ['CHO_GAN', 'TRONG', 'CHO_DUYET', 'DANG_DUNG']

export interface SoThoKenh { dimension: string; value: number | null; unit: string | null; at: string | null }
export interface KenhVao { code: string; pointId: string | null; raw: readonly SoThoKenh[] }

/** Khóa duy nhất của một kênh trong dự án. */
export const khoaKenh = (dataloggerId: string, code: string) => `${dataloggerId}|${code}`

/** Số thứ tự kênh (mã '1', 'K1', 'CH01'…) – không có số thì xếp cuối. */
export function soKenh(code: string): number {
  const m = /(\d+)/.exec(code)
  return m ? Number(m[1]) : Number.MAX_SAFE_INTEGER
}
/** Nhãn kênh hiển thị: mã số '1' → 'K1'; mã có chữ giữ nguyên. */
export const nhanKenh = (code: string) => /^\d+$/.test(code.trim()) ? `K${Number(code)}` : code

export const coSoLieu = (ch: KenhVao) => ch.raw.some(r => r.value != null)

/** Đang dùng (đã có cảm biến) > Chờ duyệt (đã gửi duyệt, chưa áp) > Chờ gán (có số liệu, chưa cảm biến) > Trống. */
export function trangThaiKenh(ch: KenhVao, choDuyet: boolean): TrangThaiKenh {
  if (ch.pointId) return 'DANG_DUNG'
  if (choDuyet) return 'CHO_DUYET'
  return coSoLieu(ch) ? 'CHO_GAN' : 'TRONG'
}

/** Số thô gần nhất của kênh: ưu tiên đại lượng chính (tần số, mA…), kèm nhiệt độ nếu có. */
export function tinHieuGanNhat(ch: KenhVao): { main: SoThoKenh; temp: SoThoKenh | null } | null {
  const has = ch.raw.filter(r => r.value != null)
  if (has.length === 0) return null
  const main = has.find(r => r.dimension !== 'temperature') ?? has[0]
  const temp = has.find(r => r.dimension === 'temperature' && r !== main) ?? null
  return { main, temp }
}

/** Sắp theo cột Kênh: tăng → giảm → mặc định (thứ tự số kênh tăng). */
export function sapKenh<T extends { code: string }>(rows: readonly T[], s: SortState): T[] {
  const base = [...rows].sort((a, b) => soKenh(a.code) - soKenh(b.code))
  return s?.key === 'kenh' ? sortRows(base, s, { kenh: r => soKenh(r.code) }) : base
}

/** Lọc theo trạng thái ('' = tất cả). */
export function locKenh<T extends { trangThai: TrangThaiKenh }>(rows: readonly T[], f: TrangThaiKenh | ''): T[] {
  return f ? rows.filter(r => r.trangThai === f) : [...rows]
}

/**
 * «K7 – K16: trống, ẩn bớt»: dãy kênh Trống liền nhau ở CUỐI bảng (sau kênh cuối có số liệu / cảm biến) được ẩn, giữ tối thiểu `min` dòng.
 * Chỉ ẩn khi dãy đó có từ 2 kênh trở lên.
 */
export function anBot<T extends { code: string; trangThai: TrangThaiKenh }>(rows: readonly T[], min = 6): { shown: T[]; hidden: { from: string; to: string; count: number } | null } {
  let last = -1
  rows.forEach((r, i) => { if (r.trangThai !== 'TRONG') last = i })
  const keep = Math.max(last + 1, min)
  const rest = rows.slice(keep)
  if (rest.length < 2) return { shown: [...rows], hidden: null }
  return { shown: rows.slice(0, keep), hidden: { from: rest[0].code, to: rest[rest.length - 1].code, count: rest.length } }
}

/** Kênh đang nằm trong bản thiết lập chờ duyệt: kênh có tín hiệu cảm biến trong bản gửi nhưng hiện chưa gắn cảm biến. */
export function kenhChoDuyet(
  plan: { dataloggers: readonly { dataloggerId: string | null; sensors: readonly { signals: readonly { channel: string | null }[] }[] }[] } | null,
  hienTai: readonly { dataloggerId: string; channels: readonly { code: string; pointId: string | null }[] }[],
): Set<string> {
  const out = new Set<string>()
  if (!plan) return out
  for (const d of plan.dataloggers) {
    if (!d.dataloggerId) continue
    const cur = hienTai.find(x => x.dataloggerId === d.dataloggerId)
    if (!cur) continue
    for (const s of d.sensors) for (const g of s.signals) {
      if (!g.channel) continue
      const ch = cur.channels.find(c => c.code === g.channel)
      if (ch && !ch.pointId) out.add(khoaKenh(d.dataloggerId, ch.code))
    }
  }
  return out
}

/** Số nhập kiểu Việt Nam (dấu phẩy thập phân); ô trống = null; sai = NaN. */
export function docSo(s: string): number | null {
  const t = s.trim().replace(',', '.')
  if (!t) return null
  const v = Number(t)
  return Number.isFinite(v) ? v : NaN
}

/**
 * Ô còn thiếu để «Lưu và gửi duyệt» (nút khóa khi danh sách khác rỗng): mã cảm biến, các hệ số bắt buộc của công thức (vd. G),
 * R₀ khi công thức cần số đọc ban đầu. Ô có chữ nhưng không phải số cũng tính là thiếu.
 */
export function thieuDeGui(x: { name: string; fields: readonly { name: string; required: boolean }[]; coef: Record<string, string>; requiresZero: boolean; r0: string }): string[] {
  const out: string[] = []
  if (!x.name.trim()) out.push('CODE')
  for (const f of x.fields) if (f.required) {
    const v = x.coef[f.name] ?? ''
    if (f.name === 'PU_KPA' ? !v.trim() : !Number.isFinite(docSo(v) ?? NaN)) out.push(f.name)
  }
  if (x.requiresZero && !Number.isFinite(docSo(x.r0) ?? NaN)) out.push('R0')
  return out
}

/** Đổi công thức xóa hệ số đã nhập → chỉ hỏi lại khi đã có ô hệ số / số đọc ban đầu được nhập. */
export function coHeSoDaNhap(coef: Record<string, string>, r0: string, t0: string): boolean {
  return Object.values(coef).some(v => v.trim() !== '') || r0.trim() !== '' || t0.trim() !== ''
}

/** Mã cảm biến không trùng trong dự án (so không phân biệt hoa/thường, bỏ khoảng trắng hai đầu). */
export function maTrung(name: string, names: readonly string[]): boolean {
  const n = name.trim().toLowerCase()
  return n !== '' && names.some(x => x.trim().toLowerCase() === n)
}

/** Ngày giờ ngắn «16/12 07:00» theo múi giờ dự án (mặc định giờ Việt Nam). */
export function gioNgan(iso: string | null | undefined, tz = 'Asia/Ho_Chi_Minh'): string {
  if (!iso) return '—'
  const d = new Date(iso)
  if (Number.isNaN(d.getTime())) return '—'
  const o: Intl.DateTimeFormatOptions = { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit', hourCycle: 'h23' }
  let parts: Intl.DateTimeFormatPart[]
  try { parts = new Intl.DateTimeFormat('en-GB', { ...o, timeZone: tz || 'Asia/Ho_Chi_Minh' }).formatToParts(d) } catch { parts = new Intl.DateTimeFormat('en-GB', { ...o, timeZone: 'Asia/Ho_Chi_Minh' }).formatToParts(d) }
  const p = Object.fromEntries(parts.map(x => [x.type, x.value]))
  return `${p.day}/${p.month} ${p.hour}:${p.minute}`
}

/** Gợi ý mã kế tiếp theo tiền tố loại (PZ-01, PZ-02…) – lấy số lớn nhất đang có + 1. */
export function maGoiY(prefix: string, names: readonly string[]): string {
  if (!prefix) return ''
  const used = names.map(x => x.trim()).filter(x => x.toUpperCase().startsWith(prefix.toUpperCase())).map(x => Number(/(\d+)\s*$/.exec(x)?.[1] ?? 0))
  const n = (used.length ? Math.max(...used) : 0) + 1
  return `${prefix}${String(n).padStart(2, '0')}`
}
