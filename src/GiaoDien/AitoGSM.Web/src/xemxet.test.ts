// GD-5 (hồ sơ giao diện v3 – 3.2): «Xem xét từng số» – Chấp nhận / Loại / Ghi chú; «chỉ dòng có vấn đề». Quy tắc khớp máy chủ (ReadingReviewRules).
import { describe, expect, it } from 'vitest'
import { chatLuongSau, coVanDe, kiemTraXemXet } from './xemxet'

describe('chatLuongSau – chất lượng sau quyết định (giống máy chủ)', () => {
  it.each([
    ['VALID', 'REJECTED', 'REJECTED'], ['SUSPECT', 'REJECTED', 'REJECTED'], ['SUSPECT', 'ACCEPTED', 'VALID'],
    ['INVALID', 'ACCEPTED', 'INVALID'], ['SUSPECT', 'NOTE', 'SUSPECT'], ['VALID', null, 'VALID'],
  ] as const)('%s + %s → %s', (q, d, e) => expect(chatLuongSau(q, d)).toBe(e))
})

describe('kiemTraXemXet', () => {
  it('Loại phải có lý do', () => expect(kiemTraXemXet('REJECTED', ' ')).toBe('Loại số đo phải ghi lý do.'))
  it('Ghi chú không trống', () => expect(kiemTraXemXet('NOTE', '')).toBe('Ghi chú không được để trống.'))
  it('Chấp nhận không bắt buộc ghi chú', () => expect(kiemTraXemXet('ACCEPTED', '')).toBeNull())
  it('tối đa 1000 ký tự', () => expect(kiemTraXemXet('NOTE', 'a'.repeat(1001))).toBe('Ghi chú tối đa 1000 ký tự.'))
})

describe('coVanDe – lọc «chỉ dòng có vấn đề»', () => {
  it('nghi vấn, không hợp lệ, đã loại, có ghi chú → có vấn đề', () => {
    expect(coVanDe([{ quality: 'SUSPECT' }])).toBe(true)
    expect(coVanDe([{ quality: 'INVALID' }])).toBe(true)
    expect(coVanDe([{ quality: 'REJECTED', review: 'REJECTED' }])).toBe(true)
    expect(coVanDe([{ quality: 'VALID', review: 'NOTE' }])).toBe(true)
  })
  it('hợp lệ (kể cả đã chấp nhận) hoặc ô trống → không', () => {
    expect(coVanDe([{ quality: 'VALID' }, null])).toBe(false)
    expect(coVanDe([{ quality: 'VALID', review: 'ACCEPTED' }])).toBe(false)
  })
})
