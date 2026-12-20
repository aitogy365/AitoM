// GD-4 (hồ sơ giao diện v3 – 4.2): kiểm tra trước khi gửi phê duyệt – nút «Gửi phê duyệt» bị khóa khi chưa đạt.
import { describe, expect, it } from 'vitest'
import { chuoiSoSanh, dieuKienGui, ghepHan, kiemTraNguong, moPhongHoSo, type MucNguong, noiSuyMucNuoc, tachHan, xemTruocNguong } from './nguong'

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
  it('tốc độ thay đổi tính theo GIỜ giữa hai lần đo liền kề (cùng đơn vị với máy chủ)', () => {
    const d = [{ t: 0, v: 0 }, { t: 12 * H, v: 1 }, { t: 24 * H, v: 1.2 }]   // 0,083/giờ rồi 0,017/giờ
    expect(xemTruocNguong(d, [{ code: 'YELLOW', upper: 0.05, n: 1, immediate: true }], 'RATE')[0]).toMatchObject({ points: 1, episodes: 1, firstAt: 12 * H })
  })
  it('không có số liệu → 0, không lỗi', () => expect(xemTruocNguong([], [{ code: 'RED', upper: 1, n: 1, immediate: true }], 'ABSOLUTE')[0])
    .toMatchObject({ points: 0, episodes: 0, firstAt: null }))
})

// GD-v3 4.2 – theo mực nước hồ, mô phỏng hồ sơ 30 ngày, khung «Kiểm tra trước khi gửi», hạn giờ/phút
describe('4.2 – Theo mực nước hồ (cùng quy tắc máy chủ)', () => {
  const H = 3600000
  const curve = [{ level: 150, value: 300 }, { level: 158, value: 380 }]
  it('nội suy tuyến tính, ngoài bảng lấy đầu bảng', () => {
    expect([noiSuyMucNuoc(curve, 154), noiSuyMucNuoc(curve, 140), noiSuyMucNuoc(curve, 170), noiSuyMucNuoc([curve[0]], 150)]).toEqual([340, 300, 380, null])
  })
  it('chuỗi so sánh = số đo − giá trị chuẩn theo mực nước lúc đo; thiếu mực nước (quá 24 giờ) bỏ điểm', () => {
    expect(chuoiSoSanh([{ t: 0, v: 365 }, { t: 30 * H, v: 400 }], 'RESERVOIR', { reservoir: [{ t: -H, v: 154 }], curve })).toEqual([{ t: 0, v: 25 }])
  })
})

describe('4.2 – câu kết quả xem trước 30 ngày', () => {
  const H = 3600000
  const LV = [{ code: 'YELLOW', upper: 260, clear: 255, n: 3, immediate: false }, { code: 'ORANGE', upper: 300, clear: 295, n: 2, immediate: false },
    { code: 'RED', upper: 340, clear: 335, n: 1, immediate: true }]
  it('hồ sơ Đỏ đang mở, số liệu không xuống dưới 335 → 0 hồ sơ mới, thấp nhất 349,3', () => {
    const vals = [362, 355, 349.3, 358, 365.9].map((v, i) => ({ t: i * H, v }))
    expect(moPhongHoSo(vals, LV, 3)).toEqual({ moi: 0, lapLai: 0, duoiHoiPhuc: false, thapNhat: 349.3, caoNhat: 365.9 })
  })
  it('không có hồ sơ mở: mở 1 hồ sơ mới, lần vượt sau khi hồi phục là vượt lặp lại', () => {
    const vals = [250, 345, 250, 346, 250].map((v, i) => ({ t: i * H, v })) // 345 mở Đỏ (báo ngay) → 250 hồi phục → 346 vượt lại
    expect(moPhongHoSo(vals, LV, 0)).toMatchObject({ moi: 1, lapLai: 1, duoiHoiPhuc: true })
  })
})

describe('4.2 – khung vàng «Kiểm tra trước khi gửi» luôn hiện danh sách điều kiện', () => {
  const OK2 = [{ code: 'YELLOW', upper: 260, clear: 255, n: 3, immediate: false }, { code: 'RED', upper: 340, clear: 335, n: 1, immediate: true }]
  it('đạt hết với bảng mẫu', () => expect(dieuKienGui(OK2, 'Quy trình vận hành hồ chứa (THỬ)', NOW, NOW).every(c => c.ok)).toBe(true))
  it('thiếu căn cứ và cấp không báo ngay chỉ 1 lần đo → hai điều kiện chưa đạt', () => {
    const r = dieuKienGui([{ ...OK2[0], n: 1 }, OK2[1]], ' ', NOW, NOW)
    expect(r.filter(c => !c.ok).map(c => c.label)).toEqual(['Có căn cứ', 'Cấp không báo ngay phải ≥ 2 lần đo xác nhận'])
  })
  it('theo mực nước hồ: bảng phải ≥ 2 dòng tăng dần', () => {
    const r = dieuKienGui(OK2, 'x', NOW, NOW, { kind: 'RESERVOIR', curve: [{ level: 150, value: 1 }] })
    expect(r.find(c => c.label.startsWith('Bảng'))?.ok).toBe(false)
  })
})

describe('4.2 – hạn tiếp nhận giờ / phút', () => {
  it('24 giờ · 4 giờ · 30 phút', () => {
    expect([tachHan(1440), tachHan(240), tachHan(30), tachHan(null)]).toEqual([{ n: '24', unit: 'h' }, { n: '4', unit: 'h' }, { n: '30', unit: 'm' }, { n: '', unit: 'h' }])
    expect([ghepHan('24', 'h'), ghepHan('30', 'm'), ghepHan('', 'h'), ghepHan('0', 'm')]).toEqual([1440, 30, null, null])
  })
})
