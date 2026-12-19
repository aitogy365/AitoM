// DH-3: mực áp – số mẫu bộ bản vẽ 7.2/7.3 (đã đối chiếu trong hồ sơ).
import { describe, expect, it } from 'vitest'
import { headOf } from './dohoa'

describe('headOf – mực áp tại đầu đo', () => {
  it('7.3: PZ-B3 362,3 kPa, đầu đo 100,00 m → 136,94 m', () => expect(headOf({ value: 362.3, unit: 'kPa' }, 100)!).toBeCloseTo(136.944, 3))
  it('7.2: PZ-A1 459,1 kPa → 146,82 m', () => expect(headOf({ value: 459.1, unit: 'kPa' }, 100)!).toBeCloseTo(146.815, 3))
  it('7.3: PZ-B4 78,5 kPa → 108,00 m', () => expect(headOf({ value: 78.5, unit: 'kPa' }, 100)!).toBeCloseTo(108.005, 3))
  it('đã là cột nước (m) → dùng thẳng; đơn vị lạ hoặc thiếu số → null', () => {
    expect(headOf({ value: 158.34, unit: 'm' }, 100)).toBe(158.34)
    expect(headOf({ value: 1, unit: 'Hz' }, 100)).toBeNull()
    expect(headOf({ value: null, unit: 'kPa' }, 100)).toBeNull()
  })
  it('MPa, bar, kg/cm² quy về kPa', () => {
    expect(headOf({ value: 0.3623, unit: 'MPa' }, 100)!).toBeCloseTo(136.944, 3)
    expect(headOf({ value: 3.623, unit: 'bar' }, 100)!).toBeCloseTo(136.944, 3)
  })
})
