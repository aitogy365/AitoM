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
