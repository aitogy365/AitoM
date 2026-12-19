// GD-6 (hồ sơ giao diện v3 – 2.2): đồng mức lún trên Bản đồ – nội suy IDW giá trị lún mới nhất của các mốc, vẽ đường đồng mức (marching squares).
import { describe, expect, it } from 'vitest'
import { buocDongMuc, dongMuc, luoiIdw } from './dongmuc'

describe('luoiIdw', () => {
  const pts = [{ x: 0, y: 0, v: 0 }, { x: 10, y: 0, v: 10 }, { x: 0, y: 10, v: 0 }, { x: 10, y: 10, v: 10 }]
  const g = luoiIdw(pts, [0, 0, 10, 10], 11)
  it('đi qua đúng giá trị tại mốc', () => { expect(g.z[0][0]).toBeCloseTo(0); expect(g.z[0][10]).toBeCloseTo(10) })
  it('giữa hai mốc nằm giữa hai giá trị', () => { const m = g.z[5][5]; expect(m).toBeGreaterThan(2); expect(m).toBeLessThan(8) })
})

describe('buocDongMuc – bước đẹp theo khoảng giá trị', () => {
  it.each([[0, 10, 1], [0, 47, 5], [-3, 0.4, 0.5], [0, 230, 20]] as const)('%d…%d → %d', (a, b, s) => expect(buocDongMuc(a, b)).toBe(s))
})

describe('dongMuc – marching squares', () => {
  it('mặt phẳng nghiêng theo x: đường 5 là đường thẳng đứng x = 5', () => {
    const g = luoiIdw([{ x: 0, y: 0, v: 0 }, { x: 10, y: 0, v: 10 }, { x: 0, y: 10, v: 0 }, { x: 10, y: 10, v: 10 }], [0, 0, 10, 10], 11)
    const ls = dongMuc(g, [5])
    expect(ls.length).toBe(1)
    const xs = ls[0].segs.flatMap(s => [s[0][0], s[1][0]])
    for (const x of xs) expect(x).toBeCloseTo(5, 0)
  })
  it('mức ngoài khoảng giá trị → không có đường', () => {
    const g = luoiIdw([{ x: 0, y: 0, v: 0 }, { x: 10, y: 10, v: 1 }], [0, 0, 10, 10], 6)
    expect(dongMuc(g, [5])).toEqual([])
  })
})
