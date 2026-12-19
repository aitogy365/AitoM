import { describe, expect, it } from 'vitest'
import { alarmRowClass } from './OverviewRail'

// C5 (Báo cáo kiểm tra độc lập 16/12/2026): dòng cảnh báo Vàng không được có nền giống dòng Đỏ
describe('alarmRowClass', () => {
  it('theo mức', () => {
    expect(alarmRowClass('RED')).toBe('alarm lv-err')
    expect(alarmRowClass('ORANGE')).toBe('alarm lv-warn')
    expect(alarmRowClass('YELLOW')).toBe('alarm lv-warn-y')
  })
  it('mức lạ / thiếu → coi như Đỏ', () => {
    expect(alarmRowClass(undefined)).toBe('alarm lv-err')
    expect(alarmRowClass('X')).toBe('alarm lv-err')
  })
})
