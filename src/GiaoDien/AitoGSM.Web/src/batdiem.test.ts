// DH-3 (bộ bản vẽ Đồ họa – 7.4): bắt điểm kiểu CAD – đỉnh (đầu mút) ưu tiên, rồi giao điểm hai nét, rồi điểm gần nhất trên tuyến; chỉ mục lưới cho bản vẽ lớn.
import { describe, expect, it } from 'vitest'
import { taoChiMuc, batDiem } from './batdiem'

const items = [
  { k: 'L' as const, l: 0, p: [0, 0, 10, 10] },     // đường chéo
  { k: 'L' as const, l: 0, p: [0, 10, 10, 0] },     // chéo ngược – giao tại (5,5)
  { k: 'P' as const, l: 1, p: [20, 0, 30, 0, 30, 10] }, // đa tuyến
  { k: 'T' as const, l: 0, p: [5, 5] },             // chữ – không bắt
]

describe('batDiem', () => {
  const ix = taoChiMuc(items, new Set())
  it('bắt đỉnh gần nhất trong dung sai', () => expect(batDiem(ix, 0.3, 9.8, 1)).toEqual({ x: 0, y: 10, kind: 'END' }))
  it('bắt giao điểm hai nét', () => expect(batDiem(ix, 5.2, 4.9, 1)).toMatchObject({ x: 5, y: 5, kind: 'INT' }))
  it('bắt điểm gần nhất trên tuyến khi không có đỉnh/giao điểm', () => {
    const r = batDiem(ix, 25, 0.4, 1)!
    expect(r.kind).toBe('NEAR'); expect(r.x).toBeCloseTo(25); expect(r.y).toBeCloseTo(0)
  })
  it('đỉnh ưu tiên hơn điểm trên tuyến', () => expect(batDiem(ix, 29.6, 0.3, 1)).toEqual({ x: 30, y: 0, kind: 'END' }))
  it('ngoài dung sai → null', () => expect(batDiem(ix, 50, 50, 1)).toBeNull())
  it('lớp đang ẩn không bắt', () => expect(batDiem(taoChiMuc(items, new Set([1])), 25, 0.4, 1)).toBeNull())
  it('bản vẽ lớn: 20 000 nét vẫn trả kết quả đúng', () => {
    const many = Array.from({ length: 20000 }, (_, i) => ({ k: 'L' as const, l: 0, p: [i, 0, i, 1] }))
    const t0 = performance.now(); const r = batDiem(taoChiMuc(many, new Set()), 12345.1, 0.98, 0.5)
    expect(r).toEqual({ x: 12345, y: 1, kind: 'END' }); expect(performance.now() - t0).toBeLessThan(1000)
  })
})

describe('batDiem – bắt tuyến (GD-v3 7.4)', () => {
  const ix = taoChiMuc([{ k: 'L' as const, l: 0, p: [0, 0, 0, 20] }, { k: 'L' as const, l: -1, p: [-10, 10, 10, 10], tag: 1 }], new Set())
  it('giao giữa nét CAD và tuyến quan trắc → nhãn tuyến', () => expect(batDiem(ix, 0.2, 10.3, 1)).toEqual({ x: 0, y: 10, kind: 'INT', tag: 1 }))
  it('trên tuyến', () => expect(batDiem(ix, 5, 10.4, 1)).toMatchObject({ kind: 'NEAR', tag: 1 }))
  it('nét CAD không có nhãn', () => expect(batDiem(ix, 0.1, 19.8, 1)).toEqual({ x: 0, y: 20, kind: 'END' }))
})
