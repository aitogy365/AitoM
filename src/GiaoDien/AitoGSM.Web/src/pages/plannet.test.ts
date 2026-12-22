import { describe, expect, it } from 'vitest'
import { horizontalFromSlope } from './plannet'

// TL-18: xem trước cạnh ngang phải trùng máy chủ PlanNet.HorizontalStd – D = S·sinZ − (1 − k)/2·S²·sinZ·cosZ / R, R = 6 371 000 m, k do người dùng nhập.
describe('horizontalFromSlope (TL-18)', () => {
  it('trùng công thức máy chủ ở S = 1000 m, Z = 80°, k = 0,13 (giá trị tính độc lập 984,796077 m)', () => {
    expect(horizontalFromSlope(1000, 80, null, 0.13)).toBeCloseTo(984.7960768, 6)
    // công thức cũ (1 − k/2)/R cho 984,782656 m – lệch 13 mm, không được dùng nữa
    expect(Math.abs(horizontalFromSlope(1000, 80, null, 0.13)! - 984.7826558)).toBeGreaterThan(0.013)
  })
  it('dùng hệ số k người dùng nhập (k = 0,2 → 984,797016 m)', () => {
    expect(horizontalFromSlope(1000, 80, null, 0.2)).toBeCloseTo(984.7970162, 6)
  })
  it('chỉ có Δh: D = √(S² − Δh²); không có Z, Δh: giữ S', () => {
    expect(horizontalFromSlope(500, null, 30, 0.13)).toBeCloseTo(Math.sqrt(500 * 500 - 900), 9)
    expect(horizontalFromSlope(500, null, null, 0.13)).toBe(500)
  })
})
