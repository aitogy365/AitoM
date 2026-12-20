// GD-v3 4.3 – Mặt cắt áp lực đẩy nổi. Số liệu theo hồ sơ (minh họa, cần kỹ sư chuyên ngành xác nhận khi áp cho công trình thật):
// MNTL 158,34 m, MNHL 104,50 m, đáy 100,00 m → gót 572 kPa (58,34 m nước), chân 44 kPa; thiết kế: hàng thoát nước = hạ lưu + 1/3 chênh ≈ 220 kPa.
import { describe, expect, it } from 'vitest'
import { apLuc, duongThietKe, duongThucDo, gioGanNhat, HIEU_QUA_THIET_KE, hieuQuaThoatNuoc, noiSuyAp, veKPa } from './daynoi'

const UP = apLuc(158.34, 100)!, DOWN = apLuc(104.5, 100)!

describe('áp lực ở gót / chân theo mực nước', () => {
  it('gót 572 kPa (58,34 m nước) · chân 44 kPa', () => {
    expect(Math.round(UP)).toBe(572)
    expect(Math.round(DOWN)).toBe(44)
    expect(apLuc(99, 100)).toBe(0)
    expect(apLuc(null, 100)).toBeNull()
  })
  it('đổi đơn vị đầu đo về kPa; đơn vị lạ không đoán', () => {
    expect([veKPa(521, 'kPa'), veKPa(0.5, 'MPa'), veKPa(2, 'bar'), veKPa(10, 'm'), veKPa(1, 'Hz')]).toEqual([521, 500, 200, 98.10000000000001, null])
  })
})

describe('đường thiết kế và thực đo', () => {
  const B = 80, DRAIN = 20
  it('thiết kế: hàng thoát nước = hạ lưu + 1/3 chênh (TK 220)', () => {
    const d = duongThietKe(B, UP, DOWN, DRAIN)
    expect(d.map(p => [p.x, Math.round(p.p)])).toEqual([[0, 572], [20, 220], [80, 44]])
  })
  it('không có hàng thoát nước → đường thẳng gót – chân', () => expect(duongThietKe(B, UP, DOWN, null)).toHaveLength(2))
  it('thực đo: gót, các đầu đo (sắp theo x), chân; bỏ đầu đo ngoài đáy', () => {
    const m = duongThucDo(B, UP, DOWN, [{ x: 60, p: 362.3 }, { x: 10, p: 521 }, { x: 35, p: 415.5 }, { x: 75, p: 236 }, { x: 95, p: 9 }])
    expect(m.map(p => p.x)).toEqual([0, 10, 35, 60, 75, 80])
  })
  it('hiệu quả thoát nước từ thực đo so với thiết kế', () => {
    const m = duongThucDo(B, UP, DOWN, [{ x: 10, p: 521 }, { x: 35, p: 415.5 }])
    const pDrain = noiSuyAp(m, DRAIN)! // nội suy giữa 521 (x=10) và 415,5 (x=35) → 478,8
    expect(pDrain).toBeCloseTo(478.8, 1)
    expect(hieuQuaThoatNuoc(pDrain, UP, DOWN)).toBeCloseTo(0.177, 3) // 1 − (478,8 − 44,1) / (572,3 − 44,1)
    expect(hieuQuaThoatNuoc(duongThietKe(B, UP, DOWN, DRAIN)[1].p, UP, DOWN)).toBeCloseTo(HIEU_QUA_THIET_KE, 9)
    expect(hieuQuaThoatNuoc(300, 40, 44)).toBeNull()
  })
  it('nội suy ngoài đường → null', () => expect(noiSuyAp([{ x: 0, p: 1 }, { x: 10, p: 2 }], 11)).toBeNull())
})

describe('Phân tích gần nhất «hh:mm hôm nay»', () => {
  const now = new Date('2026-12-16T07:27:00+07:00').getTime()
  it('cùng ngày theo múi giờ dự án', () => expect(gioGanNhat('2026-12-15T21:35:00Z', 'Asia/Ho_Chi_Minh', now, 'hôm nay')).toBe('04:35 hôm nay'))
  it('ngày khác', () => expect(gioGanNhat('2026-12-14T21:35:00Z', 'Asia/Ho_Chi_Minh', now, 'hôm nay')).toBe('15/12 04:35'))
  it('chưa phân tích', () => expect(gioGanNhat(null, 'Asia/Ho_Chi_Minh', now, 'hôm nay')).toBe('—'))
})
