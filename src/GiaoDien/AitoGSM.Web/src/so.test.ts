// A5 (R04) + C1/D6 (BC 16/12/2026): kiểm thử giao diện tự động – định dạng số theo ngôn ngữ giao diện và độ phân giải đơn vị.
import { afterEach, describe, expect, it } from 'vitest'
import { setTxLang } from './lang/tx'
import { so3Csv, soDo, soLe, tzNhan } from './so'

afterEach(() => setTxLang('vi'))

describe('soDo – định dạng số đo', () => {
  it('tiếng Việt dùng dấu phẩy thập phân, kPa 1 số lẻ (362,3 – không được hiện 362.330)', () => {
    setTxLang('vi')
    expect(soDo(362.33011999999997, 'kPa')).toBe('362,3')
  })
  it('tiếng Anh dùng dấu chấm thập phân', () => {
    setTxLang('en')
    expect(soDo(362.33011999999997, 'kPa')).toBe('362.3')
  })
  it('độ phân giải theo hồ sơ giao diện 1.1: kPa 0,1 · m 0,01 · mm 0,01 · L/s 0,01 · Hz 0,1 · °C 0,01', () => {
    expect([soLe('kPa'), soLe('m'), soLe('mm'), soLe('L/s'), soLe('Hz'), soLe('°C')]).toEqual([1, 2, 2, 2, 1, 2])
    setTxLang('vi')
    expect(soDo(158.344, 'm')).toBe('158,34')
    expect(soDo(22.151, 'L/s')).toBe('22,15')
    expect(soDo(2521.43, 'Hz')).toBe('2.521,4')
  })
  it('đơn vị lạ giữ 3 số lẻ; thiếu số → gạch ngang', () => {
    setTxLang('vi')
    expect(soDo(1.23456, 'xyz')).toBe('1,235')
    expect(soDo(null, 'kPa')).toBe('—')
    expect(soDo(Number.NaN, 'kPa')).toBe('—')
  })
  it('CSV luôn dấu chấm, không theo ngôn ngữ', () => {
    setTxLang('vi')
    expect(so3Csv(362.33011999999997)).toBe('362.330')
  })
})

describe('tzNhan – C8 nhãn múi giờ', () => {
  it('Việt Nam / Lào = (UTC+7)', () => {
    expect(tzNhan('Asia/Ho_Chi_Minh')).toBe('(UTC+7)')
    expect(tzNhan('Asia/Vientiane')).toBe('(UTC+7)')
    expect(tzNhan('UTC')).toBe('(UTC+0)')
  })
})
