// GD-4 (hồ sơ giao diện v3 – 4.2): kiểm tra trước khi gửi phê duyệt – nút «Gửi phê duyệt» bị khóa khi chưa đạt.
import { describe, expect, it } from 'vitest'
import { kiemTraNguong, type MucNguong } from './nguong'

const NOW = new Date('2026-12-16T07:27:00+07:00').getTime()
// Bảng mẫu của hồ sơ: vượt 260/300/340, hồi phục 255/295/335, xác nhận 3/2/1, Đỏ báo ngay
const OK: MucNguong[] = [
  { code: 'YELLOW', upper: 260, clear: 255, n: 3, immediate: false },
  { code: 'ORANGE', upper: 300, clear: 295, n: 2, immediate: false },
  { code: 'RED', upper: 340, clear: 335, n: 1, immediate: true },
]
const run = (lv: MucNguong[], basis = 'QCVN 04-05:2022 bảng 3 (THỬ)', from = NOW) => kiemTraNguong(lv, basis, from, NOW)

describe('kiemTraNguong', () => {
  it('bảng mẫu 4.2 đạt', () => expect(run(OK)).toEqual([]))
  it('Vàng < Cam < Đỏ', () => expect(run([OK[0], { ...OK[1], upper: 250 }, OK[2]])).toContain('Ngưỡng vượt phải tăng dần: Vàng < Cam < Đỏ.'))
  it('hồi phục phải thấp hơn vượt (ngưỡng trên)', () => expect(run([{ ...OK[0], clear: 265 }, OK[1], OK[2]])).toContain('Mức Vàng: ngưỡng hồi phục phải thấp hơn ngưỡng vượt.'))
  it('không báo ngay thì ≥ 2 lần đo xác nhận', () => expect(run([{ ...OK[0], n: 1 }, OK[1], OK[2]])).toContain('Mức Vàng: cần ≥ 2 lần đo xác nhận nếu không báo ngay.'))
  it('căn cứ bắt buộc', () => expect(run(OK, '  ')).toContain('Cần ghi căn cứ (văn bản, điều, bảng).'))
  it('hiệu lực không lùi về quá khứ (cho lệch 5 phút)', () => {
    expect(run(OK, 'x', NOW - 4 * 60000)).toEqual([])
    expect(run(OK, 'x', NOW - 60 * 60000)).toContain('Hiệu lực không được lùi về quá khứ.')
  })
  it('ngưỡng dưới (vượt khi <): Vàng > Đỏ và hồi phục cao hơn vượt', () => {
    const low: MucNguong[] = [{ code: 'YELLOW', lower: 10, clear: 12, n: 2, immediate: false }, { code: 'RED', lower: 5, clear: 6, n: 1, immediate: true }]
    expect(run(low)).toEqual([])
    expect(run([low[0], { ...low[1], lower: 15 }])).toContain('Ngưỡng dưới phải giảm dần: Vàng > Cam > Đỏ.')
  })
})
