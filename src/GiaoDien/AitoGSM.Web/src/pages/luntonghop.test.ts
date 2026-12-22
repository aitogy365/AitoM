import { describe, expect, it } from 'vitest'
import { trangThaiTongHop, trongSoTongHop, type SettleCombined } from './luntonghop'

// TL-23 (22/12/2026, thay E1): hiện giá trị tổng hợp S∞ có trọng số 1/σ² + kiểm định χ² trên giao diện Tools
const base: SettleCombined = {
  ultimate: 102, sigma: 1.789, lo: 98.49, hi: 105.51, chi2: 0.2, chi2Crit: 3.84, dof: 1, consistent: true,
  methods: [{ code: 'HYPERBOLIC', method: 'Hyperbol', ultimate: 100, sigma: 2, weight: 0.8 }, { code: 'ASAOKA', method: 'Asaoka', ultimate: 110, sigma: 4, weight: 0.2 }],
}

describe('trangThaiTongHop', () => {
  it('không có giá trị tổng hợp → none', () => {
    expect(trangThaiTongHop(null)).toBe('none')
    expect(trangThaiTongHop(undefined)).toBe('none')
  })
  it('dữ liệu hỏng (σ không hữu hạn, không phương pháp) → none', () => {
    expect(trangThaiTongHop({ ...base, sigma: Number.NaN })).toBe('none')
    expect(trangThaiTongHop({ ...base, methods: [] })).toBe('none')
  })
  it('phù hợp → ok; không phù hợp → warn', () => {
    expect(trangThaiTongHop(base)).toBe('ok')
    expect(trangThaiTongHop({ ...base, chi2: 5, consistent: false })).toBe('warn')
  })
  it('một phương pháp (0 bậc tự do, không kiểm định) → single', () => {
    expect(trangThaiTongHop({ ...base, dof: 0, chi2: null, chi2Crit: null, methods: [base.methods[0]] })).toBe('single')
  })
})

describe('trongSoTongHop', () => {
  it('trọng số theo phần trăm, giữ thứ tự phương pháp', () => {
    expect(trongSoTongHop(base).map(m => [m.code, m.pct])).toEqual([['HYPERBOLIC', 80], ['ASAOKA', 20]])
  })
  it('không có giá trị tổng hợp → rỗng', () => {
    expect(trongSoTongHop(null)).toEqual([])
  })
})
