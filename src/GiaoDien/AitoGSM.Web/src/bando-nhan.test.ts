// WEB-17 (2/3) – chủ dự án 21/12/2026 (ảnh Bản đồ dự án giả lập): nhãn tên điểm chồng chéo, không đọc được khi điểm dày.
import { describe, expect, it } from 'vitest'
import { NHAN_DIEM_LAYOUT, UU_TIEN_NHAN } from './bando-nhan'

describe('nhãn điểm đo trên bản đồ', () => {
  it('không cho nhãn đè nhau (bản đồ tự ẩn nhãn va chạm, hiện lại khi phóng to)', () => {
    expect(NHAN_DIEM_LAYOUT['text-allow-overlap']).toBe(false)
    expect(NHAN_DIEM_LAYOUT['text-ignore-placement']).toBe(false)
    expect(NHAN_DIEM_LAYOUT['text-optional']).toBe(true) // ẩn nhãn nhưng vẫn giữ chấm điểm
  })

  it('nhãn tự chọn chỗ trống quanh điểm (dưới → trên → phải → trái)', () => {
    expect(NHAN_DIEM_LAYOUT['text-variable-anchor']).toEqual(['top', 'bottom', 'left', 'right'])
    expect(NHAN_DIEM_LAYOUT['text-radial-offset']).toBeGreaterThan(0)
    expect(NHAN_DIEM_LAYOUT).not.toHaveProperty('text-anchor')
    expect(NHAN_DIEM_LAYOUT).not.toHaveProperty('text-offset')
  })

  it('ưu tiên hiện nhãn điểm đang cảnh báo: Đỏ → Cam → Vàng → mất dữ liệu → bình thường → chưa cài ngưỡng', () => {
    expect(NHAN_DIEM_LAYOUT['symbol-sort-key']).toEqual(UU_TIEN_NHAN)
    const ds = UU_TIEN_NHAN as readonly unknown[]
    const thuTu = ['do', 'cam', 'vang', 'mat', 'ok', 'chua'].map(m => ds.indexOf(m) + 1)
    expect(thuTu.every(i => i > 0)).toBe(true)
    // ['match', ['get','muc'], 'do', 0, 'cam', 1, …, mặc định] – số nhỏ hơn được đặt trước
    const khoa = (m: string) => ds[ds.indexOf(m) + 1] as number
    expect(['do', 'cam', 'vang', 'mat', 'ok', 'chua'].map(khoa)).toEqual([0, 1, 2, 3, 4, 5])
  })

  it('giữ nội dung nhãn như cũ (mã + giá trị, hoặc nhãn gộp nhiều cảm biến)', () => {
    expect(JSON.stringify(NHAN_DIEM_LAYOUT['text-field'])).toContain('vlabel')
    expect(JSON.stringify(NHAN_DIEM_LAYOUT['text-field'])).toContain('stackLabel')
  })
})
