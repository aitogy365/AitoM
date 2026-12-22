import { describe, expect, it } from 'vitest'
import { detectAngleUnit, needsUnitPick, parseAngle } from './angle'

// TL-17: cột góc gon toàn giá trị < 360 (vd. 57.6318 gon) từng bị nhận chắc chắn là độ thập phân → bình sai sai đơn vị mà không cảnh báo.
// Khi chưa chắc (sure = false) người dùng phải chọn đơn vị trước khi bình sai.
describe('detectAngleUnit – không tự quyết khi có thể là gon (TL-17)', () => {
  it('cột gon < 360 không được coi là chắc chắn', () => {
    const d = detectAngleUnit(['57.6318', '123.4512', '300.1050'])
    expect(d.sure).toBe(false)
    expect(needsUnitPick('auto', d)).toBe(true)
  })
  it('số thập phân thường (độ hay gon đều được) → chưa chắc', () => {
    const d = detectAngleUnit(['51.868658', '120.5', '33.25', '210.125'])
    expect(d.unit).toBe('deg')
    expect(d.sure).toBe(false)
  })
  it('có giá trị 360–400 → gon nhưng vẫn chưa chắc', () => {
    const d = detectAngleUnit(['370.1234', '57.6318', '12.5'])
    expect(d.unit).toBe('gon')
    expect(d.sure).toBe(false)
  })
  it('D.MMSS ít giá trị (cột gon có thể tình cờ có phút, giây < 60) → chưa chắc', () => {
    const d = detectAngleUnit(['57.4512', '123.3015', '212.0510', '88.5959'])
    expect(d.unit).toBe('dmmss')
    expect(d.sure).toBe(false)
  })
  it('D.MMSS đủ nhiều giá trị (≥ 8) → chắc', () => {
    const d = detectAngleUnit(['51.520717', '78.404146', '120.153050', '33.152210', '95.411205', '140.250833', '12.033544', '250.104710'])
    expect(d).toMatchObject({ unit: 'dmmss', sure: true })
  })
  it('đpg liền và độ-phút-giây có ký hiệu vẫn nhận chắc chắn', () => {
    expect(detectAngleUnit(['515207.17', '784041.46', '1201530.5'])).toMatchObject({ unit: 'dpg', sure: true })
    expect(detectAngleUnit(['51°52′07.17″', '78 40 41.46'])).toMatchObject({ unit: 'dms', sure: true })
    expect(needsUnitPick('auto', detectAngleUnit(['515207.17', '784041.46', '1201530.5']))).toBe(false)
  })
  it('đã chọn tay đơn vị hoặc cột trống → không phải hỏi', () => {
    const d = detectAngleUnit(['57.6318', '123.4512', '300.1050'])
    expect(needsUnitPick('gon', d)).toBe(false)
    expect(needsUnitPick('deg', d)).toBe(false)
    expect(needsUnitPick('auto', detectAngleUnit([]))).toBe(false)
  })
  it('chọn gon: 57.6318 gon = 51.86862°', () => {
    expect(parseAngle('57.6318', 'gon').deg).toBeCloseTo(51.86862, 9)
  })
})
