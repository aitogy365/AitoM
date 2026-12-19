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

/** 4.2 «Xem trước 30 ngày»: áp thử bộ ngưỡng lên chuỗi số liệu (t = ms, v = giá trị). RATE = tốc độ/ngày giữa hai lần đo liền kề.
 *  points = số lần đo vượt; episodes = số đợt sẽ báo (chuỗi vượt liên tiếp đạt N lần, hoặc báo ngay); firstAt = lúc lần báo đầu tiên. */
export interface MucXemTruoc { code: string; upper?: number | null; lower?: number | null; n: number; immediate: boolean }
export interface KetQuaXemTruoc { code: string; points: number; episodes: number; firstAt: number | null }
export function xemTruocNguong(pts: readonly { t: number; v: number }[], levels: readonly MucXemTruoc[], kind: 'ABSOLUTE' | 'RATE'): KetQuaXemTruoc[] {
  const s = [...pts].filter(p => Number.isFinite(p.v)).sort((a, b) => a.t - b.t)
  const vals = kind === 'RATE'
    ? s.slice(1).map((p, i) => ({ t: p.t, v: (p.v - s[i].v) / Math.max((p.t - s[i].t) / 86400000, 1e-9) }))
    : s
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
