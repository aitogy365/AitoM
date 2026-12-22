import { describe, expect, it } from 'vitest'
import { giaTriTamGiac } from './femluoi'

// TL-01 (22/12/2026): máy chủ gửi ứng suất THEO PHẦN TỬ (value.length = tri.length) – tô màu tam giác i bằng value[i], không lấy value[nút].
describe('giaTriTamGiac', () => {
  const tri = [[0, 1, 2], [0, 2, 3]]
  it('giá trị theo phần tử: dùng đúng phần tử', () => {
    expect(giaTriTamGiac([-5, 7], tri, 0)).toBe(-5)
    expect(giaTriTamGiac([-5, 7], tri, 1)).toBe(7)
  })
  it('giá trị theo nút (4 nút): trung bình 3 đỉnh', () => {
    expect(giaTriTamGiac([0, 3, 6, 9], tri, 1)).toBe(5)
  })
})
