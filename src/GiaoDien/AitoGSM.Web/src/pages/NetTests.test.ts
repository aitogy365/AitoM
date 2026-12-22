import { describe, expect, it } from 'vitest'
import { danhGia, vClass, type ObsTest } from './NetTests'

const T = (o: Partial<ObsTest>): ObsTest => ({ kind: 'DH', label: 'x', index: 0, v: 1, sigma: 1, r: 0.5, w: 1, mdb: 4, outlier: false, ...o })

describe('TL-14 – đo tìm sai số thô từng bước (Baarda)', () => {
  it('chỉ trị đo |w| lớn nhất là «nghi sai số thô»; các trị đo khác vượt 3,29 là «có thể do ảnh hưởng lan»', () => {
    expect(danhGia(T({ outlier: true, w: 7.4 }))).toBe('blunder')
    expect(danhGia(T({ spill: true, w: -4.5 }))).toBe('spill')
    expect(danhGia(T({ r: 0 }))).toBe('unchecked')
    expect(danhGia(T({}))).toBe('pass')
  })
  it('tô màu số hiệu chỉnh: đỏ cho nghi sai số thô, vàng cho ảnh hưởng lan', () => {
    expect(vClass(T({ outlier: true }))).toContain('err-text')
    expect(vClass(T({ spill: true }))).toContain('warn-text')
    expect(vClass(T({}))).toBe('num mono')
  })
})
