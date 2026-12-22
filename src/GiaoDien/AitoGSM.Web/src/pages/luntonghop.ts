// TL-23 (chủ dự án duyệt 22/12/2026, thay quyết định E1 của R04 16/12/2026): giá trị tổng hợp S∞ có trọng số nghịch đảo phương sai (1/σ²)
// do máy chủ tính (SettlementForecast.Combine) – ở đây chỉ phân loại trạng thái hiển thị và đổi trọng số sang phần trăm.

export type SettleWeight = { code: string; method: string; ultimate: number; sigma: number; weight: number }
export type SettleCombined = {
  ultimate: number; sigma: number; lo: number; hi: number; methods: SettleWeight[]
  chi2: number | null; chi2Crit: number | null; dof: number; consistent: boolean
}
/** none: không có giá trị tổng hợp; single: một phương pháp (không kiểm định); ok: χ² phù hợp; warn: các phương pháp mâu thuẫn – không nên dựa vào giá trị tổng hợp. */
export type TrangThaiTongHop = 'none' | 'single' | 'ok' | 'warn'

const huuHan = (v: unknown): v is number => typeof v === 'number' && Number.isFinite(v)

export function trangThaiTongHop(c: SettleCombined | null | undefined): TrangThaiTongHop {
  if (!c || !huuHan(c.ultimate) || !huuHan(c.sigma) || !Array.isArray(c.methods) || c.methods.length === 0) return 'none'
  if (c.methods.length === 1 || c.dof < 1 || !huuHan(c.chi2)) return 'single'
  return c.consistent ? 'ok' : 'warn'
}

export function trongSoTongHop(c: SettleCombined | null | undefined): (SettleWeight & { pct: number })[] {
  return trangThaiTongHop(c) === 'none' ? [] : c!.methods.map(m => ({ ...m, pct: m.weight * 100 }))
}
