// GD-v3 2.2 (hồ sơ giao diện v3 trang 21–23) – logic thuần màn hình Bản đồ: màu điểm theo mức, thang ngưỡng, cột nước,
// «n phút trước», đồ thị nhỏ 7 ngày, điều kiện đường đồng mức lún. Không phụ thuộc React / MapLibre để test được.

/** Mức hiển thị của một điểm trên bản đồ (chú giải 5 mục: Đỏ · Vàng · Không vượt ngưỡng · Mất dữ liệu · Cụm điểm; Cam và «Chưa cấu hình ngưỡng» chỉ hiện khi có). */
export type MucDiem = 'do' | 'cam' | 'vang' | 'ok' | 'mat' | 'chua'

/** Mã cấp cảnh báo (RED/ORANGE/YELLOW hoặc nhãn Việt) → mức; không nhận ra → theo thứ tự ưu tiên (3 = Đỏ, 2 = Cam, còn lại Vàng). */
export function mucTuCap(code: string | null | undefined, rank = 0): MucDiem {
  const c = (code ?? '').toUpperCase()
  if (c.includes('RED') || c.includes('ĐỎ') || c === 'DO') return 'do'
  if (c.includes('ORANGE') || c.includes('CAM')) return 'cam'
  if (c.includes('YELLOW') || c.includes('VÀNG') || c === 'VANG') return 'vang'
  return rank >= 3 ? 'do' : rank === 2 ? 'cam' : 'vang'
}

/**
 * Mức của điểm: đang vượt ngưỡng → màu cấp (kể cả khi số liệu cũ – hồ sơ vẫn mở); không vượt nhưng số liệu cũ / chưa có → «Mất dữ liệu»;
 * đã đánh giá không vượt và số liệu mới → «Không vượt ngưỡng»; còn lại (chưa cấu hình ngưỡng / chưa đủ căn cứ) → «chua» – KHÔNG tô xanh giả.
 */
export function mucDiem(p: { alarmState?: string | null; alarmLevel?: string | null; freshness?: string | null }): MucDiem {
  if (p.alarmState === 'ACTIVE') return mucTuCap(p.alarmLevel)
  if (p.freshness === 'STALE' || p.freshness === 'NO_DATA') return 'mat'
  if (p.alarmState === 'NORMAL') return 'ok'
  return 'chua'
}

export interface Vach { code: string; rank: number; label: string; comparator: string; limit: number }
export interface Thang {
  lo: number; hi: number
  /** vạch ngưỡng: vị trí 0…1 trên thang */
  marks: (Vach & { x: number; muc: MucDiem })[]
  /** đoạn màu liên tiếp phủ kín thang 0…1 */
  segs: { x0: number; x1: number; muc: MucDiem }[]
  /** vị trí giá trị hiện tại (null = chưa có giá trị) */
  value: number | null
}

const cmp = (c: string, x: number, l: number) => c === '>' ? x > l : c === '>=' ? x >= l : c === '<' ? x < l : c === '<=' ? x <= l : false

/** Bước «đẹp» (1 · 2 · 2,5 · 5 × 10^k) gần range / n. */
export function buocDep(range: number, n = 8): number {
  if (!(range > 0) || !Number.isFinite(range)) return 1
  const raw = range / n, p = Math.pow(10, Math.floor(Math.log10(raw)))
  const k = raw / p
  return (k <= 1 ? 1 : k <= 2 ? 2 : k <= 2.5 ? 2.5 : k <= 5 ? 5 : 10) * p
}

/**
 * Thang ngưỡng của ngăn chi tiết (mockup: «0 · Vàng 260 · Cam 300 · Đỏ 340 · 400»): gốc 0 khi mọi số không âm, đỉnh làm tròn bước đẹp trên ngưỡng cao nhất
 * (+15 % khoảng) hoặc giá trị nếu lớn hơn; màu mỗi đoạn = cấp cao nhất thỏa điều kiện tại giữa đoạn (đúng cả ngưỡng hai phía). Không có vạch → null.
 */
export function thangNguong(vach: readonly Vach[], value: number | null | undefined): Thang | null {
  const vs = vach.filter(v => Number.isFinite(v.limit))
  if (vs.length === 0) return null
  const val = value != null && Number.isFinite(value) ? value : null
  const nums = [...vs.map(v => v.limit), ...(val != null ? [val] : [])]
  const min = Math.min(...nums), max = Math.max(...nums)
  const topLimit = Math.max(...vs.map(v => v.limit)), lowLimit = Math.min(...vs.map(v => v.limit))
  let lo: number
  if (min >= 0) lo = 0
  else { const pad = 0.15 * Math.max(topLimit - lowLimit, Math.abs(lowLimit), 1); const s = buocDep(max - (min - pad)); lo = Math.floor((min - pad) / s) * s }
  const target = Math.max(topLimit + 0.15 * (topLimit - lo || Math.abs(topLimit) || 1), val != null ? val + 0.02 * Math.abs(val - lo || 1) : -Infinity)
  const step = buocDep(target - lo)
  let hi = Math.ceil(target / step) * step
  if (hi <= lo) hi = lo + step
  const x = (v: number) => Math.min(1, Math.max(0, (v - lo) / (hi - lo)))
  const mucTai = (v: number): MucDiem => {
    const hit = vs.filter(m => cmp(m.comparator, v, m.limit)).sort((a, b) => b.rank - a.rank)[0]
    return hit ? mucTuCap(hit.code, hit.rank) : 'ok'
  }
  const cuts = [...new Set([0, ...vs.map(v => x(v.limit)), 1])].sort((a, b) => a - b)
  const segs: Thang['segs'] = []
  for (let i = 0; i + 1 < cuts.length; i++) {
    if (cuts[i + 1] - cuts[i] < 1e-9) continue
    const muc = mucTai(lo + (cuts[i] + cuts[i + 1]) / 2 * (hi - lo))
    const last = segs[segs.length - 1]
    if (last && last.muc === muc) last.x1 = cuts[i + 1]; else segs.push({ x0: cuts[i], x1: cuts[i + 1], muc })
  }
  return { lo, hi, marks: vs.map(v => ({ ...v, x: x(v.limit), muc: mucTuCap(v.code, v.rank) })), segs, value: val == null ? null : x(val) }
}

/** Gia tốc trọng trường chuẩn – cột nước (m) = áp lực (kPa) / 9,80665 (hồ sơ 2.2: 362,3 / 9,80665 = 36,944 m). */
export const G_CHUAN = 9.80665
/** Cột nước từ áp lực: kPa hoặc MPa (×1000); đơn vị khác / chưa có giá trị → null. */
export function cotNuoc(v: number | null | undefined, unit: string | null | undefined): number | null {
  if (v == null || !Number.isFinite(v)) return null
  if (unit === 'kPa') return v / G_CHUAN
  if (unit === 'MPa') return v * 1000 / G_CHUAN
  return null
}

/** «n phút trước»: < 1 phút → vừa xong; < 60 phút → phút; < 48 giờ → giờ; còn lại → ngày. Thời điểm tương lai (lệch đồng hồ) → vừa xong. */
export function phutTruoc(iso: string | null | undefined, now: number = Date.now()): { n: number; don: 'vuaxong' | 'phut' | 'gio' | 'ngay' } | null {
  if (!iso) return null
  const t = new Date(iso).getTime()
  if (!Number.isFinite(t)) return null
  const m = (now - t) / 60000
  if (m < 1) return { n: 0, don: 'vuaxong' }
  if (m < 60) return { n: Math.floor(m), don: 'phut' }
  if (m < 2880) return { n: Math.floor(m / 60), don: 'gio' }
  return { n: Math.floor(m / 1440), don: 'ngay' }
}

const parts = (iso: string, tz: string) => {
  const p = new Intl.DateTimeFormat('en-GB', { timeZone: tz || 'Asia/Ho_Chi_Minh', day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit', hourCycle: 'h23' })
    .formatToParts(new Date(iso))
  const g = (t: string) => p.find(x => x.type === t)?.value ?? ''
  return { d: g('day'), mo: g('month'), h: g('hour'), mi: g('minute') }
}
/** «07:00» theo múi giờ dự án. */
export function gioPhut(iso: string | null | undefined, tz: string): string {
  if (!iso) return '—'
  try { const p = parts(iso, tz); return `${p.h}:${p.mi}` } catch { return '—' }
}
/** «14/11 10:00» theo múi giờ dự án. */
export function ngayGio(iso: string | null | undefined, tz: string): string {
  if (!iso) return '—'
  try { const p = parts(iso, tz); return `${p.d}/${p.mo} ${p.h}:${p.mi}` } catch { return '—' }
}

export interface DuongNho { d: string; lines: { y: number; label: string; limit: number; muc: MucDiem }[]; lo: number; hi: number; last: { x: number; y: number } | null }
/**
 * Đồ thị nhỏ 7 ngày (rộng w × cao h, gốc trên trái): trục thời gian theo [from, to]; thang theo số liệu, mở rộng để chứa các vạch ngưỡng nằm gần
 * (trong 1 khoảng số liệu) – vạch ở xa không kéo bẹp đồ thị. Không có số liệu → null.
 */
export function duongNho(series: readonly { t: string; v: number }[], vach: readonly Vach[], w: number, h: number, from?: number, to?: number): DuongNho | null {
  const pts = series.filter(p => Number.isFinite(p.v) && Number.isFinite(new Date(p.t).getTime()))
  if (pts.length === 0) return null
  const ts = pts.map(p => new Date(p.t).getTime())
  const t0 = from ?? Math.min(...ts), t1 = to ?? Math.max(...ts)
  const vmin = Math.min(...pts.map(p => p.v)), vmax = Math.max(...pts.map(p => p.v))
  const span = Math.max(vmax - vmin, Math.abs(vmax) * 0.01, 1e-6)
  const near = vach.filter(v => Number.isFinite(v.limit) && v.limit >= vmin - span && v.limit <= vmax + span)
  let lo = Math.min(vmin, ...near.map(v => v.limit)), hi = Math.max(vmax, ...near.map(v => v.limit))
  const pad = (hi - lo || span) * 0.1
  lo -= pad; hi += pad
  const X = (t: number) => t1 > t0 ? (t - t0) / (t1 - t0) * w : w
  const Y = (v: number) => h - (v - lo) / (hi - lo) * h
  const d = pts.map((p, i) => `${i ? 'L' : 'M'}${X(ts[i]).toFixed(1)} ${Y(p.v).toFixed(1)}`).join(' ')
  const li = pts.length - 1
  return { d, lo, hi, lines: near.map(v => ({ y: Y(v.limit), label: v.label, limit: v.limit, muc: mucTuCap(v.code, v.rank) })), last: { x: X(ts[li]), y: Y(pts[li].v) } }
}

/** Đường đồng mức lún cần ≥ 4 mốc lún có số mới (hồ sơ 2.2 – 21). */
export const MOC_LUN_TOI_THIEU = 4
export function duMocLun(values: readonly (number | null | undefined)[]): boolean {
  return values.filter(v => v != null && Number.isFinite(v)).length >= MOC_LUN_TOI_THIEU
}
/** Mã đại lượng lún trong danh sách đại lượng phân tích (SETTLEMENT…); không có → null. */
export function daiLuongLun(codes: readonly string[]): string | null {
  return codes.find(c => /SETTLEMENT|SETTLE|LUN/i.test(c)) ?? null
}

/**
 * Thước tỷ lệ của chú giải («0 — 100 m»): mét / điểm ảnh của MapLibre (ô 512 px) tại vĩ độ giữa khung nhìn, chọn độ dài tròn 1 · 2 · 5 × 10^k
 * dài nhất không quá maxPx điểm ảnh.
 */
export function thuocTyLe(lat: number, zoom: number, maxPx = 90): { px: number; m: number; nhan: string } {
  const mpp = 40075016.686 * Math.cos(lat * Math.PI / 180) / (512 * Math.pow(2, zoom))
  const maxM = mpp * maxPx
  const p = Math.pow(10, Math.floor(Math.log10(maxM)))
  const m = [5, 2, 1].map(k => k * p).find(v => v <= maxM) ?? p
  return { px: m / mpp, m, nhan: m >= 1000 ? `${m / 1000} km` : `${m} m` }
}
