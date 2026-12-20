// GD-v3 7.1–7.6 (hồ sơ «Đồ họa – bộ bản vẽ kiểu AutoCAD», 16/12/2026): logic thuần của màn hình Đồ họa – định dạng số / lý trình kiểu VN,
// tỷ lệ, thước, đếm cây bộ bản vẽ, tìm cảm biến, nắn ảnh 2 điểm, đo, mốc lý trình trên tuyến. Không phụ thuộc React / DOM → test Vitest (bobanve.test.ts).
import { txLang } from './lang/tx'

export type Lang = 'vi' | 'en'
const cur = (): Lang => (txLang() === 'en' ? 'en' : 'vi')

/** Số có nhóm nghìn: vi «553 421,80» (khoảng trắng + dấu phẩy) · en «553,421.80». */
export function soNhom(v: number, d = 0, lang: Lang = cur()): string {
  if (!Number.isFinite(v)) return '—'
  const neg = v < 0
  const s = Math.abs(v).toFixed(d)
  const [i, f] = s.split('.')
  const g = i.replace(/\B(?=(\d{3})+(?!\d))/g, lang === 'en' ? ',' : ' ')
  const out = f ? `${g}${lang === 'en' ? '.' : ','}${f}` : g
  return (neg && Number(s) !== 0 ? '−' : '') + out
}

/** Lý trình «km+mét»: 24 → «0+024»; 150 (1 số lẻ) → «0+150,0»; 1 250,5 → «1+250,5». */
export function lyTrinh(m: number, d = 0, lang: Lang = cur()): string {
  if (!Number.isFinite(m)) return '—'
  const neg = m < 0
  const a = Math.abs(m)
  const r = Number(a.toFixed(d))
  const km = Math.floor(r / 1000 + 1e-9)
  const rest = r - km * 1000
  const [i, f] = rest.toFixed(d).split('.')
  return `${neg ? '−' : ''}${km}+${i.padStart(3, '0')}${f ? (lang === 'en' ? '.' : ',') + f : ''}`
}

/** Đọc lý trình «0+072» / «0+072,5» hoặc số thường «72» / «72,5» → mét; sai dạng → null. */
export function docLyTrinh(s: string): number | null {
  const t = s.trim().replace(/\s/g, '')
  const m = /^(-?)(\d+)\+(\d+(?:[.,]\d+)?)$/.exec(t)
  if (m) return (m[1] ? -1 : 1) * (Number(m[2]) * 1000 + Number(m[3].replace(',', '.')))
  const n = Number(t.replace(',', '.'))
  return t !== '' && Number.isFinite(n) ? n : null
}

/** Số thực từ ô nhập (dấu phẩy hoặc chấm, bỏ khoảng trắng nhóm nghìn); trống / sai → null. */
export function docSo(s: string): number | null {
  const t = s.trim().replace(/[\s ]/g, '').replace(',', '.').replace('−', '-')
  if (t === '') return null
  const n = Number(t)
  return Number.isFinite(n) ? n : null
}

/** Mẫu số tỷ lệ màn hình (96 dpi: 1 px = 0,2645833 mm) từ s = điểm ảnh / mét; làm tròn 2 chữ số có nghĩa (1:1 000, 1:2 500). */
export function tyLeMan(s: number): number {
  const n = 1000 / (Math.max(1e-12, s) * 0.2645833)
  return tronTyLe(n)
}
export function tronTyLe(n: number): number {
  if (!Number.isFinite(n) || n <= 0) return 1
  const p = Math.pow(10, Math.max(0, Math.floor(Math.log10(n)) - 1))
  return Math.max(1, Math.round(n / p) * p)
}

export const SCALES = [100, 200, 500, 1000, 2000, 5000, 10000] as const
/** Tỷ lệ chuẩn gần nhất (theo log) – Xuất PDF nhanh dùng tỷ lệ đang xem. */
export function tyLeChuan(n: number): number {
  let best: number = SCALES[0]
  for (const s of SCALES) if (Math.abs(Math.log(s / n)) < Math.abs(Math.log(best / n))) best = s
  return best
}

/** Thước tỷ lệ: số mét «đẹp» sao cho dài ≥ minPx điểm ảnh. */
export function thuocTyLe(s: number, minPx = 100): number {
  const nice = [0.1, 0.2, 0.5, 1, 2, 5, 10, 20, 50, 100, 200, 500, 1000, 2000, 5000, 10000]
  return nice.find(m => m * s >= minPx) ?? 20000
}

/** Bước lưới / nhãn trục «đẹp» sao cho mỗi ô ≥ minPx điểm ảnh. */
export function buocLuoi(s: number, minPx = 60): number {
  const nice = [0.5, 1, 2, 5, 10, 20, 50, 100, 200, 500, 1000]
  return nice.find(x => x * s >= minPx) ?? 2000
}

/** Phóng đứng của mặt cắt = mẫu số tỷ lệ ngang / mẫu số tỷ lệ đứng (1:1 000 / 1:500 → 2). Mặt bằng hoặc thiếu tỷ lệ → 1. */
export function phongDung(x: { kind?: string; scaleH?: number | null; scaleV?: number | null }): number {
  if (x.kind !== 'SECTION' || !x.scaleH || !x.scaleV || x.scaleH <= 0 || x.scaleV <= 0) return 1
  const e = x.scaleH / x.scaleV
  return e > 0.05 && e < 50 ? e : 1
}

// ---------------------------------------------------------------- cây bộ bản vẽ
export interface TreeSheet {
  drawingId: string; code?: string | null; name: string; chainage?: string | null; block?: string | null
  pointIds?: string[]; alarmRed?: number; alarmOrange?: number; alarmYellow?: number
}

/** Chân cây «n bản vẽ · n đã đặt · n chưa đặt» – cảm biến đếm KHÔNG trùng (một cảm biến trên nhiều bản vẽ đếm 1 lần). */
export function demChan(sheets: readonly TreeSheet[], totalSensors: number): { sheets: number; placed: number; unplaced: number } {
  const set = new Set<string>()
  for (const s of sheets) for (const id of s.pointIds ?? []) set.add(id)
  return { sheets: sheets.length, placed: set.size, unplaced: Math.max(0, totalSensors - set.size) }
}

export const coCanhBao = (s: TreeSheet) => (s.alarmRed ?? 0) + (s.alarmOrange ?? 0) + (s.alarmYellow ?? 0) > 0

/** Lọc cây: mã / tên / lý trình / khối, hoặc có cảm biến mã khớp; «Chỉ bản vẽ có cảnh báo». */
export function locCay<T extends TreeSheet>(sheets: readonly T[], q: string, alarmOnly: boolean, codeOf: (pointId: string) => string | undefined): T[] {
  const k = q.trim().toLowerCase()
  return sheets.filter(x => {
    if (alarmOnly && !coCanhBao(x)) return false
    if (!k) return true
    if ([x.code, x.name, x.chainage, x.block].some(v => v?.toLowerCase().includes(k))) return true
    return (x.pointIds ?? []).some(id => codeOf(id)?.toLowerCase().includes(k))
  })
}

/** Tìm mã cảm biến → bản vẽ đầu tiên (theo thứ tự cây) có cảm biến đó. Ưu tiên mã trùng khớp, rồi mã bắt đầu bằng chuỗi tìm. */
export function timCamBien(sheets: readonly TreeSheet[], q: string, points: readonly { pointId: string; code: string }[]): { drawingId: string; pointId: string } | null {
  const k = q.trim().toLowerCase()
  if (!k) return null
  const hit = points.find(p => p.code.toLowerCase() === k) ?? points.find(p => p.code.toLowerCase().startsWith(k))
  if (!hit) return null
  const s = sheets.find(x => (x.pointIds ?? []).includes(hit.pointId))
  return s ? { drawingId: s.drawingId, pointId: hit.pointId } : null
}

/** Bản vẽ trước / sau trong bộ (theo thứ tự cây). */
export function ganKe<T extends { drawingId: string }>(sheets: readonly T[], id: string): { prev: T | null; next: T | null } {
  const i = sheets.findIndex(x => x.drawingId === id)
  return { prev: i > 0 ? sheets[i - 1] : null, next: i >= 0 && i + 1 < sheets.length ? sheets[i + 1] : null }
}

/** Gợi ý mã + tên khi thêm bản vẽ (7.5 – hộp 1): MCN → «MC-6» + «Lý trình 0+232»; MCD → «MCD-T1»; TMB → «TMB-02». */
export function goiYMa(group: 'TMB' | 'MCD' | 'MCN', codes: readonly (string | null | undefined)[], o: { chainage?: string; lineCode?: string } = {}, lang: Lang = cur()): { code: string; name: string } {
  const next = (prefix: string, pad: number) => {
    const rx = new RegExp(`^${prefix}-?(\\d+)$`, 'i')
    const n = codes.reduce((a, c) => { const m = c ? rx.exec(c.trim()) : null; return m ? Math.max(a, Number(m[1])) : a }, 0)
    return `${prefix}-${String(n + 1).padStart(pad, '0')}`
  }
  if (group === 'MCN') {
    const m = o.chainage ? docLyTrinh(o.chainage) : null
    return { code: next('MC', 1), name: m != null ? `${lang === 'en' ? 'Chainage' : 'Lý trình'} ${lyTrinh(m, 0, lang)}` : '' } // i18n-bo-qua: tên mặc định theo ngôn ngữ
  }
  if (group === 'MCD') return { code: o.lineCode ? `MCD-${o.lineCode}` : next('MCD', 1), name: o.lineCode ? `${lang === 'en' ? 'Line' : 'Tuyến'} ${o.lineCode}` : '' } // i18n-bo-qua
  return { code: next('TMB', 2), name: '' }
}

// ---------------------------------------------------------------- cảnh báo / loại cảm biến
export type Muc = 'red' | 'orange' | 'yellow' | 'ok' | 'none'
/** Cấp mức (rank 3 Đỏ · 2 Cam · 1 Vàng) → mức hiển thị; có số mà không vượt → ok; chưa có số → none. */
export function mucCua(rank: number, hasValue: boolean): Muc {
  return rank >= 3 ? 'red' : rank === 2 ? 'orange' : rank === 1 ? 'yellow' : hasValue ? 'ok' : 'none'
}

export type NhomLoai = 'PIEZO' | 'JOINT' | 'SETTLE' | 'SEEP' | 'LEVEL' | 'OTHER'
/** Nhóm loại cảm biến cho danh sách «Chưa đặt» (7.4): áp kế · khe co giãn · đo lún · đo thấm · mực nước · khác. */
export function nhomLoai(x: { pointType?: string | null; quantityTerm?: string | null; code?: string }): NhomLoai {
  const t = `${x.quantityTerm ?? ''} ${x.pointType ?? ''}`.toUpperCase()
  if (/PIEZO|PORE_WATER|UPLIFT|FOUNDATION_SEEPAGE|ABUTMENT_SEEPAGE/.test(t)) return 'PIEZO'
  if (/JOINT|CRACK/.test(t)) return 'JOINT'
  if (/SETTLE/.test(t)) return 'SETTLE'
  if (/SEEP|FLOW|WEIR|LEAK/.test(t)) return 'SEEP'
  if (/LEVEL|STANDPIPE|PHREATIC|RESERVOIR/.test(t)) return 'LEVEL'
  const c = (x.code ?? '').toUpperCase()
  if (/^PZ/.test(c)) return 'PIEZO'
  if (/^JM|^KH/.test(c)) return 'JOINT'
  if (/^LUN|^SM/.test(c)) return 'SETTLE'
  if (/^DT|^QT/.test(c)) return 'SEEP'
  if (/^MN/.test(c)) return 'LEVEL'
  return 'OTHER'
}

// ---------------------------------------------------------------- nắn ảnh 2 điểm
export interface Georef { px1: number; py1: number; x1: number; y1: number; px2: number; py2: number; x2: number; y2: number }

/** Phép đồng dạng điểm ảnh → mét (trùng máy chủ DrawingGeoref.Apply): w = a·z + b, z = (px, −py). */
export function sim(g: Georef) {
  const z1r = g.px1, z1i = -g.py1, dzr = g.px2 - g.px1, dzi = -(g.py2 - g.py1), dwr = g.x2 - g.x1, dwi = g.y2 - g.y1
  const den = dzr * dzr + dzi * dzi
  const ar = (dwr * dzr + dwi * dzi) / den, ai = (dwi * dzr - dwr * dzi) / den
  return { ar, ai, br: g.x1 - (ar * z1r - ai * z1i), bi: g.y1 - (ar * z1i + ai * z1r) }
}
export function pixelOf(g: Georef, x: number, y: number): [number, number] {
  const { ar, ai, br, bi } = sim(g); const wr = x - br, wi = y - bi; const den = ar * ar + ai * ai
  const zr = (wr * ar + wi * ai) / den, zi = (wi * ar - wr * ai) / den
  return [zr, -zi]
}

/** 7.5 – hộp 2: tỷ lệ ảnh (m/px) và góc xoay (độ) của phép nắn 2 điểm; chưa đủ / trùng điểm → null. */
export function nanAnh(g: Partial<Georef>): { mPerPx: number; rotDeg: number } | null {
  const v = [g.px1, g.py1, g.x1, g.y1, g.px2, g.py2, g.x2, g.y2]
  if (v.some(x => x == null || !Number.isFinite(x))) return null
  const G = g as Georef
  const dp = Math.hypot(G.px2 - G.px1, G.py2 - G.py1), dw = Math.hypot(G.x2 - G.x1, G.y2 - G.y1)
  if (dp < 10 || dw <= 0) return null
  const aw = Math.atan2(G.y2 - G.y1, G.x2 - G.x1) * 180 / Math.PI
  const ap = Math.atan2(-(G.py2 - G.py1), G.px2 - G.px1) * 180 / Math.PI
  let rot = aw - ap
  while (rot > 180) rot -= 360
  while (rot <= -180) rot += 360
  return { mPerPx: dw / dp, rotDeg: rot }
}

// ---------------------------------------------------------------- đo
export interface KetQuaDo { d: number; dx: number; dh: number; az: number; slope: number | null }
/** Đo 2 điểm: khoảng cách, phương vị (độ, từ Bắc theo chiều kim đồng hồ); mặt cắt: chênh cao Δh và độ dốc Δh/|Δx| (%). */
export function do2Diem(a: readonly [number, number], b: readonly [number, number]): KetQuaDo {
  const dx = b[0] - a[0], dy = b[1] - a[1]
  return { d: Math.hypot(dx, dy), dx, dh: dy, az: ((Math.atan2(dx, dy) * 180 / Math.PI) + 360) % 360, slope: dx !== 0 ? dy / Math.abs(dx) * 100 : null }
}
/** Phương vị độ-phút-giây: 82,648 → «82°38′53″». */
export function phuongVi(a: number): string {
  let d = Math.floor(a), m = Math.floor((a - d) * 60), s = Math.round(((a - d) * 60 - m) * 60)
  if (s === 60) { s = 0; m++ }
  if (m === 60) { m = 0; d++ }
  return `${d % 360}°${String(m).padStart(2, '0')}′${String(s).padStart(2, '0')}″`
}

// ---------------------------------------------------------------- tuyến quan trắc
/** Mốc lý trình dọc đa tuyến (mỗi `step` mét, tính từ lý trình gốc `origin`): điểm + lý trình. */
export function mocLyTrinh(line: readonly (readonly number[])[], origin: number, step: number): { x: number; y: number; m: number }[] {
  const out: { x: number; y: number; m: number }[] = []
  if (line.length < 2 || step <= 0) return out
  let acc = 0
  let next = Math.ceil(origin / step - 1e-9) * step - origin // khoảng cách tới mốc chẵn đầu tiên
  for (let i = 1; i < line.length; i++) {
    const [x0, y0] = line[i - 1], [x1, y1] = line[i]
    const len = Math.hypot(x1 - x0, y1 - y0)
    while (len > 0 && next <= acc + len + 1e-9) {
      const t = (next - acc) / len
      out.push({ x: x0 + t * (x1 - x0), y: y0 + t * (y1 - y0), m: origin + next })
      next += step
      if (out.length > 500) return out
    }
    acc += len
  }
  return out
}
export const doDaiTuyen = (line: readonly (readonly number[])[]) => line.reduce((a, p, i) => i === 0 ? 0 : a + Math.hypot(p[0] - line[i - 1][0], p[1] - line[i - 1][1]), 0)
/** Bước mốc lý trình «đẹp» cho tuyến dài `len` m (≈ 4–10 mốc). */
export function buocMoc(len: number): number {
  const nice = [1, 2, 5, 10, 12, 20, 24, 25, 48, 50, 100, 200, 250, 500, 1000]
  return nice.find(s => len / s <= 10) ?? 2000
}
/** Đọc hình học tuyến dán từ bảng («x y» hoặc «x;y» hoặc «x,y» mỗi dòng; vi «553 421,8» không hỗ trợ khoảng trắng nhóm nghìn). */
export function docHinhHoc(text: string): number[][] | null {
  const rows = text.split(/\r?\n/).map(l => l.trim()).filter(Boolean)
  const pts: number[][] = []
  for (const r of rows) {
    const parts = r.includes(';') || r.includes('\t') ? r.split(/[;\t]/) : r.split(/[\s,]+/)
    const nums = parts.map(p => Number(p.trim().replace(',', '.'))).filter(Number.isFinite)
    if (nums.length < 2) return null
    pts.push([nums[0], nums[1]])
  }
  return pts.length >= 2 ? pts : null
}

/** Khóa nhớ lớp theo người dùng + bản vẽ (localStorage). */
export const khoaLop = (accountId: string, drawingId: string) => `aito.dh.lop.${accountId}.${drawingId}`
export interface LopNho { cad: number[]; sensors: boolean; markup: boolean; sections: boolean }
export function docLop(raw: string | null): LopNho | null {
  if (!raw) return null
  try {
    const v = JSON.parse(raw) as Partial<LopNho>
    return { cad: Array.isArray(v.cad) ? v.cad.filter(n => typeof n === 'number') : [], sensors: v.sensors !== false, markup: v.markup !== false, sections: v.sections !== false }
  } catch { return null }
}

/** «07:00 · 27 phút trước» – giờ theo múi giờ dự án, số phút / giờ trước. */
export function phutTruoc(iso: string | null | undefined, now: number, lang: Lang = cur()): string {
  if (!iso) return '—'
  const t = Date.parse(iso)
  if (!Number.isFinite(t)) return '—'
  const m = Math.max(0, Math.round((now - t) / 60000))
  if (lang === 'en') return m < 60 ? `${m} min ago` : m < 1440 ? `${Math.floor(m / 60)} h ${m % 60} min ago` : `${Math.floor(m / 1440)} d ago`
  return m < 60 ? `${m} phút trước` : m < 1440 ? `${Math.floor(m / 60)} giờ ${m % 60} phút trước` : `${Math.floor(m / 1440)} ngày trước` // i18n-bo-qua: theo ngôn ngữ
}
// ---------------------------------------------------------------- in
/** Khung bản vẽ trên tờ in (mm) – trùng máy chủ DrawingPrint.Layout + SensorTable: lề 10, khung tên 18; bảng cảm biến ≤ 35 % chiều cao. */
export const KHO: Record<string, [number, number]> = { A4: [297, 210], A3: [420, 297], A2: [594, 420], A1: [841, 594] }
export function khungIn(paper: string, sensorRows = 0): { w: number; h: number } {
  const [pw, ph] = KHO[paper] ?? KHO.A3
  const w = pw - 20, h = ph - 20 - 18
  if (sensorRows <= 0) return { w, h }
  const cols = w >= 380 ? 4 : w >= 260 ? 3 : 2
  const maxRows = Math.max(1, Math.floor((h * 0.35 - 6) / 4.5))
  const rows = Math.min(Math.ceil(sensorRows / cols), maxRows)
  return { w, h: h - (6 + rows * 4.5) }
}

export function gioPhut(iso: string | null | undefined, tz = 'Asia/Ho_Chi_Minh'): string {
  if (!iso) return '—'
  const d = new Date(iso)
  if (!Number.isFinite(d.getTime())) return '—'
  try { return new Intl.DateTimeFormat('en-GB', { timeZone: tz, hour: '2-digit', minute: '2-digit', hour12: false }).format(d) } catch { return d.toISOString().slice(11, 16) }
}
