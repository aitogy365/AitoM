// GD-4 (hồ sơ giao diện v3 – 4.2): kiểm tra bộ ngưỡng trước khi gửi phê duyệt. Trả danh sách lỗi (rỗng = đạt).
import { tx } from './lang/tx'

export interface MucNguong { code: string; upper?: number | null; lower?: number | null; clear?: number | null; n: number; immediate: boolean }
const TEN: Record<string, string> = { YELLOW: 'Vàng', ORANGE: 'Cam', RED: 'Đỏ' }

export function kiemTraNguong(levels: readonly MucNguong[], basis: string, effectiveFrom: number, now: number): string[] {
  const err: string[] = []
  const ups = levels.map(l => l.upper).filter((v): v is number => v != null)
  const lows = levels.map(l => l.lower).filter((v): v is number => v != null)
  if (ups.some((v, i) => i > 0 && v <= ups[i - 1])) err.push(tx('Ngưỡng vượt phải tăng dần: Vàng < Cam < Đỏ.'))
  if (lows.some((v, i) => i > 0 && v >= lows[i - 1])) err.push(tx('Ngưỡng dưới phải giảm dần: Vàng > Cam > Đỏ.'))
  for (const l of levels) {
    const name = tx(TEN[l.code] as 'Vàng' | 'Cam' | 'Đỏ' ?? 'Vàng')
    if (l.clear != null && l.upper != null && l.lower == null && l.clear >= l.upper) err.push(tx('Mức {a}: ngưỡng hồi phục phải thấp hơn ngưỡng vượt.', { a: name }))
    if (l.clear != null && l.lower != null && l.upper == null && l.clear <= l.lower) err.push(tx('Mức {a}: ngưỡng hồi phục phải cao hơn ngưỡng vượt.', { a: name }))
    if (!l.immediate && l.n < 2) err.push(tx('Mức {a}: cần ≥ 2 lần đo xác nhận nếu không báo ngay.', { a: name }))
  }
  if (!basis.trim()) err.push(tx('Cần ghi căn cứ (văn bản, điều, bảng).'))
  if (effectiveFrom < now - 5 * 60000) err.push(tx('Hiệu lực không được lùi về quá khứ.'))
  return err
}

// ------------------------------------------------------------------ GD-v3 4.2
export type LoaiNguong = 'ABSOLUTE' | 'RATE' | 'RESERVOIR'
export interface DiemMucNuoc { level: number; value: number }
export interface Diem { t: number; v: number }

/** Giá trị chuẩn theo mực nước hồ – nội suy tuyến tính, ngoài bảng lấy đầu bảng gần nhất (cùng quy tắc ThresholdEngine.ReservoirExpected ở máy chủ). */
export function noiSuyMucNuoc(curve: readonly DiemMucNuoc[] | null | undefined, h: number): number | null {
  if (!curve || curve.length < 2 || !Number.isFinite(h)) return null
  const c = [...curve].sort((a, b) => a.level - b.level)
  if (h <= c[0].level) return c[0].value
  if (h >= c[c.length - 1].level) return c[c.length - 1].value
  for (let i = 1; i < c.length; i++)
    if (h <= c[i].level) { const a = c[i - 1], b = c[i]; return b.level === a.level ? b.value : a.value + (b.value - a.value) * (h - a.level) / (b.level - a.level) }
  return c[c.length - 1].value
}

/** Mực nước hồ gần nhất trước hoặc tại t, không cũ quá 24 giờ (cùng quy tắc ReservoirLookup ở máy chủ). */
export function mucNuocTai(sorted: readonly Diem[], t: number): number | null {
  let best: Diem | null = null
  for (const p of sorted) { if (p.t > t) break; best = p }
  return best && t - best.t <= 24 * 3600000 ? best.v : null
}

/**
 * Chuỗi đem so với ngưỡng theo loại: Giá trị tuyệt đối = số đo; Tốc độ thay đổi = (đơn vị)/GIỜ giữa hai lần đo liền kề (như máy chủ);
 * Theo mực nước hồ = số đo − giá trị chuẩn theo mực nước hồ lúc đo (thiếu mực nước → bỏ điểm).
 */
export function chuoiSoSanh(pts: readonly Diem[], kind: LoaiNguong, extra?: { reservoir?: readonly Diem[]; curve?: readonly DiemMucNuoc[] | null }): Diem[] {
  const s = [...pts].filter(p => Number.isFinite(p.v)).sort((a, b) => a.t - b.t)
  if (kind === 'RATE') return s.slice(1).map((p, i) => ({ t: p.t, v: (p.v - s[i].v) / Math.max((p.t - s[i].t) / 3600000, 1e-9) }))
  if (kind === 'RESERVOIR') {
    const r = [...(extra?.reservoir ?? [])].sort((a, b) => a.t - b.t)
    return s.flatMap(p => { const h = mucNuocTai(r, p.t); const e = h == null ? null : noiSuyMucNuoc(extra?.curve, h); return e == null ? [] : [{ t: p.t, v: p.v - e }] })
  }
  return s
}

/** 4.2 «Xem trước 30 ngày»: áp thử bộ ngưỡng lên chuỗi số liệu (t = ms, v = giá trị).
 *  points = số lần đo vượt; episodes = số đợt sẽ báo (chuỗi vượt liên tiếp đạt N lần, hoặc báo ngay); firstAt = lúc lần báo đầu tiên. */
export interface MucXemTruoc { code: string; upper?: number | null; lower?: number | null; n: number; immediate: boolean; clear?: number | null }
export interface KetQuaXemTruoc { code: string; points: number; episodes: number; firstAt: number | null }
export function xemTruocNguong(pts: readonly Diem[], levels: readonly MucXemTruoc[], kind: LoaiNguong, extra?: { reservoir?: readonly Diem[]; curve?: readonly DiemMucNuoc[] | null }): KetQuaXemTruoc[] {
  const vals = chuoiSoSanh(pts, kind, extra)
  return levels.map(l => {
    const need = l.immediate ? 1 : Math.max(1, l.n)
    let points = 0, episodes = 0, run = 0, firstAt: number | null = null
    for (const p of vals) {
      const over = (l.upper != null && p.v > l.upper) || (l.lower != null && p.v < l.lower)
      if (!over) { run = 0; continue }
      points++; run++
      if (run === need) { episodes++; if (firstAt == null) firstAt = p.t }
    }
    return { code: l.code, points, episodes, firstAt }
  })
}

/**
 * 4.2 câu kết quả xem trước: mô phỏng vòng đời hồ sơ trên chuỗi so sánh với vùng trễ hồi phục (một hồ sơ mỗi cảm biến cho tới khi đóng).
 * openRank = cấp của hồ sơ đang mở (chưa đóng) của cảm biến từ trước khoảng xem (0 = không có). Kết quả: số hồ sơ MỚI, số lần vượt lặp lại
 * ghi vào hồ sơ, có lúc nào xuống dưới ngưỡng hồi phục của hồ sơ đang mở, giá trị thấp nhất / cao nhất của chuỗi.
 */
export interface MoPhong { moi: number; lapLai: number; duoiHoiPhuc: boolean; thapNhat: number | null; caoNhat: number | null }
export function moPhongHoSo(vals: readonly Diem[], levels: readonly MucXemTruoc[], openRank = 0): MoPhong {
  const s = [...vals].sort((a, b) => a.t - b.t)
  let state = openRank, hasEpisode = openRank > 0, moi = 0, lapLai = 0, duoi = false
  const counts = levels.map(() => 0)
  const over = (l: MucXemTruoc, v: number) => (l.upper != null && v > l.upper) || (l.lower != null && v < l.lower)
  const cleared = (l: MucXemTruoc, v: number) => l.clear == null ? !over(l, v) : l.upper != null ? v < l.clear : v > l.clear
  for (const p of s) {
    let hit = 0
    levels.forEach((l, i) => { if (over(l, p.v)) hit = i + 1 })
    levels.forEach((_, i) => { counts[i] = hit >= i + 1 ? counts[i] + 1 : 0 })
    if (hit > state) {
      let target = state
      levels.forEach((l, i) => { if (i + 1 > state && i + 1 <= hit && counts[i] >= (l.immediate ? 1 : Math.max(1, l.n))) target = i + 1 })
      if (target > state) { if (state === 0) { if (hasEpisode) lapLai++; else { moi++; hasEpisode = true } } state = target }
    } else if (hit < state && state > 0) {
      if (cleared(levels[state - 1], p.v)) { state = hit; if (hit === 0) duoi = true }
    }
  }
  const v = s.map(p => p.v)
  return { moi, lapLai, duoiHoiPhuc: duoi, thapNhat: v.length ? Math.min(...v) : null, caoNhat: v.length ? Math.max(...v) : null }
}

/** 4.2 khung vàng «Kiểm tra trước khi gửi»: danh sách điều kiện, mỗi điều kiện đạt / chưa (luôn hiện). */
export interface DieuKien { label: string; ok: boolean }
export function dieuKienGui(levels: readonly MucNguong[], basis: string, effectiveFrom: number, now: number, extra?: { kind?: LoaiNguong; curve?: readonly DiemMucNuoc[] | null }): DieuKien[] {
  const ups = levels.map(l => l.upper).filter((v): v is number => v != null)
  const lows = levels.map(l => l.lower).filter((v): v is number => v != null)
  const out: DieuKien[] = [
    { label: tx('Mỗi cấp đang bật có ngưỡng vượt'), ok: levels.length > 0 && levels.every(l => l.upper != null || l.lower != null) },
    { label: tx('Các cấp tăng dần'), ok: !ups.some((v, i) => i > 0 && v <= ups[i - 1]) && !lows.some((v, i) => i > 0 && v >= lows[i - 1]) },
    { label: tx('Hồi phục thấp hơn ngưỡng vượt'), ok: levels.every(l => l.clear == null || (l.upper != null && l.lower == null ? l.clear < l.upper : l.lower != null && l.upper == null ? l.clear > l.lower : true)) },
    { label: tx('Có căn cứ'), ok: basis.trim() !== '' },
    { label: tx('Cấp không báo ngay phải ≥ 2 lần đo xác nhận'), ok: levels.every(l => l.immediate || l.n >= 2) },
    { label: tx('Hiệu lực không lùi về quá khứ'), ok: effectiveFrom >= now - 5 * 60000 },
  ]
  if (extra?.kind === 'RESERVOIR') {
    const c = extra.curve ?? []
    out.push({ label: tx('Bảng theo mực nước hồ ≥ 2 dòng, mực nước tăng dần'), ok: c.length >= 2 && c.every((p, i) => Number.isFinite(p.level) && Number.isFinite(p.value) && (i === 0 || p.level > c[i - 1].level)) })
  }
  return out
}

/** Hạn tiếp nhận (phút) ⇄ ô nhập «24 giờ» / «30 phút». */
export function tachHan(min: number | null | undefined): { n: string; unit: 'h' | 'm' } {
  if (min == null || !Number.isFinite(min) || min <= 0) return { n: '', unit: 'h' }
  return min % 60 === 0 ? { n: String(min / 60), unit: 'h' } : { n: String(min), unit: 'm' }
}
export function ghepHan(n: string, unit: 'h' | 'm'): number | null {
  const v = Number(n.trim().replace(',', '.'))
  if (n.trim() === '' || !Number.isFinite(v) || v <= 0) return null
  return Math.round(unit === 'h' ? v * 60 : v)
}
