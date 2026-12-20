// GD-v3 4.3 (Dam Safe – Tổng quan): biểu đồ áp lực đẩy nổi dưới đáy một mặt cắt – thực đo từ các đầu đo và đường thiết kế.
// Logic thuần (không phụ thuộc giao diện) để kiểm thử: áp lực ở gót / chân theo mực nước, đường thiết kế có hàng thoát nước
// (hạ lưu + 1/3 chênh tại hàng thoát nước), nội suy đường thực đo, hiệu quả thoát nước, chữ «hh:mm hôm nay».

/** Trọng lượng riêng của nước (kN/m³) – WEB-11: hằng số chung (hangso.ts). */
import { GAMMA_W } from './hangso'
export { GAMMA_W }

/** Áp lực nước (kPa) ứng với cột nước h (m) trên cao độ đáy; mực nước dưới đáy → 0. */
export const apLuc = (mucNuoc: number | null | undefined, caoDoDay: number): number | null =>
  mucNuoc == null || !Number.isFinite(mucNuoc) ? null : GAMMA_W * Math.max(0, mucNuoc - caoDoDay)

/** Đổi số đo đầu đo áp lực về kPa theo đơn vị (m cột nước, MPa, bar, kPa); đơn vị khác → null (không vẽ, không đoán). */
export function veKPa(v: number | null | undefined, unit: string | null | undefined): number | null {
  if (v == null || !Number.isFinite(v)) return null
  switch ((unit ?? '').trim()) {
    case 'kPa': return v
    case 'MPa': return v * 1000
    case 'bar': return v * 100
    case 'm': case 'mH2O': case 'm H2O': return v * GAMMA_W
    default: return null
  }
}

export interface DiemAp { x: number; p: number }

/** Đường thiết kế: gót (x = 0) = áp lực thượng lưu, hàng thoát nước = hạ lưu + 1/3 chênh, chân (x = B) = áp lực hạ lưu.
 *  Không có hàng thoát nước (drainX null / ngoài đáy) → đường thẳng gót – chân. */
export function duongThietKe(B: number, pUp: number, pDown: number, drainX: number | null | undefined): DiemAp[] {
  const out: DiemAp[] = [{ x: 0, p: pUp }]
  if (drainX != null && drainX > 0 && drainX < B) out.push({ x: drainX, p: pDown + (pUp - pDown) / 3 })
  out.push({ x: B, p: pDown })
  return out
}

/** Đường thực đo: gót và chân lấy theo mực nước (biên), giữa là các đầu đo sắp theo x (bỏ đầu đo ngoài đáy). */
export function duongThucDo(B: number, pUp: number | null, pDown: number | null, dauDo: readonly DiemAp[]): DiemAp[] {
  const mid = dauDo.filter(d => Number.isFinite(d.x) && Number.isFinite(d.p) && d.x > 0 && d.x < B).sort((a, b) => a.x - b.x)
  return [...(pUp != null ? [{ x: 0, p: pUp }] : []), ...mid, ...(pDown != null ? [{ x: B, p: pDown }] : [])]
}

/** Nội suy tuyến tính áp lực tại x trên một đường (đã sắp theo x); ngoài đường → null. */
export function noiSuyAp(line: readonly DiemAp[], x: number): number | null {
  if (line.length === 0) return null
  if (line.length === 1) return line[0].x === x ? line[0].p : null
  for (let i = 1; i < line.length; i++) {
    const a = line[i - 1], b = line[i]
    if (x >= a.x && x <= b.x) return b.x === a.x ? b.p : a.p + (b.p - a.p) * (x - a.x) / (b.x - a.x)
  }
  return null
}

/**
 * Hiệu quả thoát nước tại hàng thoát nước = 1 − (p_đo − p_hạ) / (p_thượng − p_hạ). Thiết kế (hạ lưu + 1/3 chênh) = 2/3.
 * Trả null khi thiếu số liệu hoặc chênh mực nước ≤ 0.
 */
export function hieuQuaThoatNuoc(pDrain: number | null, pUp: number | null, pDown: number | null): number | null {
  if (pDrain == null || pUp == null || pDown == null || pUp - pDown <= 0) return null
  return 1 - (pDrain - pDown) / (pUp - pDown)
}
export const HIEU_QUA_THIET_KE = 2 / 3

/** «04:35 hôm nay» (cùng ngày theo múi giờ dự án) · «19/12 04:35» (ngày khác) · '—'. */
export function gioGanNhat(iso: string | null | undefined, tz: string, now: number, homNay: string): string {
  if (!iso) return '—'
  const t = new Date(iso)
  if (Number.isNaN(t.getTime())) return '—'
  const f = (d: Date) => Object.fromEntries(new Intl.DateTimeFormat('en-GB', { timeZone: tz || 'Asia/Ho_Chi_Minh', year: 'numeric', day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit', hourCycle: 'h23' })
    .formatToParts(d).map(x => [x.type, x.value]))
  const a = f(t), b = f(new Date(now))
  return a.year === b.year && a.month === b.month && a.day === b.day ? `${a.hour}:${a.minute} ${homNay}` : `${a.day}/${a.month} ${a.hour}:${a.minute}`
}
