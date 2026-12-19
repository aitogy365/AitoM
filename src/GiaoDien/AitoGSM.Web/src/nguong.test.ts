// GD-4 (hồ sơ giao diện v3 – 4.2): kiểm tra trước khi gửi phê duyệt – nút «Gửi phê duyệt» bị khóa khi chưa đạt.
import { describe, expect, it } from 'vitest'
import { kiemTraNguong, type MucNguong, xemTruocNguong } from './nguong'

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

// GD-4 (4.2 – «xem trước 30 ngày»): áp thử bộ ngưỡng lên số liệu 30 ngày qua – bao nhiêu lần sẽ báo mỗi mức.
describe('xemTruocNguong – áp thử bộ ngưỡng lên số liệu đã có', () => {
  const H = 3600000
  const pts = [1, 2, 6, 7, 3, 8, 9, 10, 2, 12].map((v, i) => ({ t: i * H, v }))
  it('đếm số lần đo vượt và số đợt cảnh báo (N lần liên tiếp)', () => {
    const r = xemTruocNguong(pts, [{ code: 'YELLOW', upper: 5, n: 2, immediate: false }, { code: 'RED', upper: 9, n: 1, immediate: true }], 'ABSOLUTE')
    expect(r[0]).toMatchObject({ code: 'YELLOW', points: 6, episodes: 2, firstAt: 3 * H })   // 6,7 → đợt 1 (xác nhận ở lần 2); 8,9,10 → đợt 2; 12 lẻ không đủ 2 lần
    expect(r[1]).toMatchObject({ code: 'RED', points: 2, episodes: 2, firstAt: 7 * H })       // 10 và 12 – báo ngay
  })
  it('ngưỡng dưới', () => expect(xemTruocNguong(pts, [{ code: 'YELLOW', lower: 2.5, n: 1, immediate: true }], 'ABSOLUTE')[0])
    .toMatchObject({ points: 3, episodes: 2 }))   // 1,2 liền nhau = 1 đợt; 2 cuối = 1 đợt
  it('tốc độ thay đổi tính theo ngày giữa hai lần đo liền kề', () => {
    const d = [{ t: 0, v: 0 }, { t: 12 * H, v: 1 }, { t: 24 * H, v: 1.2 }]   // 2/ngày rồi 0,4/ngày
    expect(xemTruocNguong(d, [{ code: 'YELLOW', upper: 1, n: 1, immediate: true }], 'RATE')[0]).toMatchObject({ points: 1, episodes: 1, firstAt: 12 * H })
  })
  it('không có số liệu → 0, không lỗi', () => expect(xemTruocNguong([], [{ code: 'RED', upper: 1, n: 1, immediate: true }], 'ABSOLUTE')[0])
    .toMatchObject({ points: 0, episodes: 0, firstAt: null }))
})
