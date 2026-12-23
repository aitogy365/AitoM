// GD-v3 3.1 / 3.2 (hồ sơ giao diện v3, trang 24–31): tiêu chí nghiệm thu phần logic thuần của màn hình Dữ liệu.
import { describe, expect, it } from 'vitest'
import {
  chenDongThieu, chonCamBien, xemRieng, TOI_DA_CHUOI, chuThichBieuDo, demBang, docKhoang, docKhoangNav, dongCoVanDe, dongDem, duongNguong, giaTriMacDinh, isoSangONhap, khoangMat,
  khopTim, kiemTraKhoang, luuKhoang, taiToanBo, mauHopLe, ngayGio, nhomChatLuong, oNhapSangIso, sapKe, sapTrang, tenTep, tomTatXuat, type DongBang,
} from './dulieu'

const TZ = 'Asia/Ho_Chi_Minh'
const h = (s: string) => new Date(`2026-12-${s}:00+07:00`).toISOString() // '16T07:00' → ISO

describe('3.1 – khoảng thời gian', () => {
  it('tham số nav khoang do Bản đồ truyền sang', () => {
    expect(docKhoangNav('30d')).toBe('30d'); expect(docKhoangNav('24H')).toBe('24h'); expect(docKhoangNav('1h')).toBeNull(); expect(docKhoangNav(null)).toBeNull()
  })
  it('mặc định 30 ngày; nhớ theo người dùng; trình duyệt chặn lưu không lỗi', () => {
    const m = new Map<string, string>()
    const store = { getItem: (k: string) => m.get(k) ?? null, setItem: (k: string, v: string) => { m.set(k, v) } }
    expect(docKhoang('u1', store).preset).toBe('30d')
    luuKhoang('u1', { preset: '7d' }, store)
    expect(docKhoang('u1', store).preset).toBe('7d')
    expect(docKhoang('u2', store).preset).toBe('30d') // người khác không bị ảnh hưởng
    const broken = { getItem: () => { throw new Error('blocked') }, setItem: () => { throw new Error('blocked') } }
    expect(docKhoang('u1', broken).preset).toBe('30d')
    expect(() => luuKhoang('u1', { preset: '1y' }, broken)).not.toThrow()
    m.set('aito.du-lieu.khoang.u3', '{"preset":"bậy"}')
    expect(docKhoang('u3', store).preset).toBe('30d')
  })
  it('chặn Đến ≤ Từ; TR-05: không còn trần 10 năm', () => {
    const a = new Date('2016-01-01T00:00:00Z')
    expect(kiemTraKhoang(a, new Date('2025-12-31T00:00:00Z'))).toBeNull()
    expect(kiemTraKhoang(new Date('2001-01-01T00:00:00Z'), new Date('2026-02-01T00:00:00Z'))).toBeNull() // 25 năm
    expect(kiemTraKhoang(a, a)).not.toBeNull()
  })
  it('TR-05: taiToanBo đọc hết các trang theo con trỏ (không dừng ở trang đầu 5 000 dòng)', async () => {
    const pages: Record<string, { rows: number[]; nextBefore: string | null }> = { '': { rows: [5, 4], nextBefore: 'b1' }, b1: { rows: [3, 2], nextBefore: 'b2' }, b2: { rows: [1], nextBefore: null } }
    const seen: (string | null)[] = []
    const all = await taiToanBo(async (before: string | null) => { seen.push(before); return pages[before ?? ''] })
    expect(all).toEqual([5, 4, 3, 2, 1])
    expect(seen).toEqual([null, 'b1', 'b2'])
  })
  it('Giá trị mặc định Từng lần đo; 1 năm → trung bình ngày', () => {
    expect(giaTriMacDinh('30d')).toBe('RAW'); expect(giaTriMacDinh('1y')).toBe('DAY')
  })
  it('ô Từ/Đến theo múi giờ dự án (UTC+7), khứ hồi đúng', () => {
    expect(isoSangONhap('2026-12-15T15:00:00.000Z', TZ)).toBe('2026-12-15T22:00')
    expect(oNhapSangIso('2026-12-15T22:00', TZ)).toBe('2026-12-15T15:00:00.000Z')
    expect(oNhapSangIso('', TZ)).toBe('')
    expect(ngayGio('2026-12-16T00:00:00Z', TZ)).toBe('16/12 07:00')
  })
})

describe('3.1 – chọn cảm biến', () => {
  const unit = (id: string) => ({ a: 'kPa', b: 'kPa', c: 'm', d: 'L/s' } as Record<string, string>)[id[0]]
  it('khác đơn vị → thêm (trục phải), không xóa lựa chọn', () => {
    expect(chonCamBien(['a1'], 'c1', unit)).toEqual({ sel: ['a1', 'c1'], loi: null })
  })
  it('đơn vị thứ ba bị chặn kèm lời nhắc', () => {
    const r = chonCamBien(['a1', 'c1'], 'd1', unit); expect(r.sel).toEqual(['a1', 'c1']); expect(r.loi).toBeTruthy()
  })
  it('chuỗi thứ 7 bị chặn; bỏ đánh dấu thì bỏ chuỗi', () => {
    const six = ['a1', 'a2', 'a3', 'a4', 'a5', 'a6']
    expect(chonCamBien(six, 'a7', unit).loi).toBeTruthy()
    expect(chonCamBien(six, 'a3', unit).sel).toEqual(['a1', 'a2', 'a4', 'a5', 'a6'])
  })
  it('tìm theo mã hoặc loại', () => {
    expect(khopTim('áp lực', 'PZ-B3', 'Áp lực nước lỗ rỗng')).toBe(true); expect(khopTim('pz-b', 'PZ-B3')).toBe(true); expect(khopTim('JM', 'PZ-B3', 'Áp lực')).toBe(false)
  })
})

describe('3.1 – thống kê, ngưỡng, chú thích', () => {
  it('Mẫu hợp lệ 718 / 720 – 1 thiếu · 1 nghi vấn', () => {
    expect(mauHopLe({ n: 718, bad: 0, suspect: 1, expected: 720, missing: 1 })).toEqual({ x: 718, y: 720, thieu: 1, nghiVan: 1 })
    expect(mauHopLe({ n: 10, bad: 1 })).toEqual({ x: 10, y: 11, thieu: 0, nghiVan: 0 }) // máy chủ cũ chưa có lịch đo
  })
  it('đường ngưỡng chỉ lấy bộ đang hiệu lực, bỏ ngưỡng tốc độ', () => {
    const rules = [
      { measurementId: 'm', status: 'SUPERSEDED', levels: [{ code: 'RED', labelVi: 'Đỏ', kind: 'ABSOLUTE', conditions: [{ comparator: '<', limit: 1 }] }] },
      { measurementId: 'm', status: 'ACTIVE', levels: [
        { code: 'RED', labelVi: 'Đỏ', kind: 'ABSOLUTE', conditions: [{ comparator: '<', limit: 340 }] },
        { code: 'YELLOW', labelVi: 'Vàng', kind: 'ABSOLUTE', conditions: [{ comparator: '<', limit: 345 }] },
        { code: 'ORANGE', labelVi: 'Cam', kind: 'RATE', conditions: [{ comparator: '>', limit: 5 }] }] },
    ]
    expect(duongNguong(rules, 'm')).toEqual([{ code: 'YELLOW', label: 'Vàng', value: 345 }, { code: 'RED', label: 'Đỏ', value: 340 }])
    expect(duongNguong(rules, 'x')).toEqual([])
  })
  it('khoảng mất dữ liệu theo chu kỳ đo – mốc đầu tiên bị thiếu', () => {
    const g = khoangMat([h('16T00:00'), h('16T01:00'), h('16T03:00'), h('16T04:00')], 3600)
    expect(g).toEqual([{ from: h('16T02:00'), to: h('16T03:00') }])
  })
  it('câu chú thích dưới biểu đồ', () => {
    const s = chuThichBieuDo({ smooth: false, gaps: [{ from: h('16T02:00'), to: h('16T03:00') }], suspect: 1, avg: false }, TZ)
    expect(s).toBe('Đường nối thẳng giữa các lần đo – không làm trơn. Khoảng mất dữ liệu (16/12 02:00) để trống, không nối qua. Số nghi vấn chỉ đánh dấu, không tính vào thống kê.')
  })
})

describe('3.2 – bảng số liệu', () => {
  type C = { avg: number | null; quality: string | null; review?: string | null }
  const row = (t: string, avg: number, quality = 'VALID'): DongBang<C> => ({ t: h(t), cell: { avg, quality } })
  // hồ sơ v3: 15/12 22:00 – 16/12 07:00, thiếu 02:00, nghi vấn 04:00 → 10 dòng · 1 thiếu · 1 nghi vấn
  const rows = [row('16T07:00', 362.3), row('16T06:00', 362.4), row('16T05:00', 362.1), row('16T04:00', 396.7, 'SUSPECT'), row('16T03:00', 362.0),
    row('16T01:00', 361.8), row('16T00:00', 361.9), row('15T23:00', 361.7), row('15T22:00', 361.6)]
  const full = chenDongThieu(rows, 3600, h('15T22:00'), h('16T07:30'), new Date(h('16T07:30')).getTime())
  it('sinh dòng «Thiếu số liệu» theo chu kỳ đo', () => {
    expect(full).toHaveLength(10)
    expect(full[5]).toEqual({ t: h('16T02:00'), cell: null, thieu: true })
    expect(demBang(full)).toEqual({ thieu: 1, nghiVan: 1 })
    expect(dongDem(0, 10, full.length, 1, 1)).toBe('Dòng 1–10 / 10 · 1 thiếu · 1 nghi vấn')
  })
  it('không có chu kỳ → không sinh dòng thiếu', () => expect(chenDongThieu(rows, null, h('15T22:00'), h('16T07:30'))).toHaveLength(9))
  it('đầu khoảng: thiếu tới bây giờ cũng sinh dòng', () => {
    const r = chenDongThieu([row('16T05:00', 1)], 3600, h('16T05:00'), h('16T08:00'), new Date(h('16T07:10')).getTime())
    expect(r.map(x => !!x.thieu)).toEqual([true, true, false])
  })
  it('chỉ dòng có vấn đề gồm cả dòng thiếu', () => {
    expect(full.filter(dongCoVanDe).map(r => nhomChatLuong(r))).toEqual(['SUSPECT', 'MISSING'])
  })
  it('sắp theo giá trị trên trang: tăng → giảm → mặc định; dòng thiếu cuối', () => {
    let s = sapKe({ key: null, dir: 'asc' }, 'v'); expect(s).toEqual({ key: 'v', dir: 'asc' })
    const asc = sapTrang(full, s.key, s.dir); expect(asc[0].cell?.avg).toBe(361.6); expect(asc.at(-1)?.thieu).toBe(true)
    s = sapKe(s, 'v'); expect(sapTrang(full, s.key, s.dir)[0].cell?.avg).toBe(396.7)
    s = sapKe(s, 'v'); expect(s.key).toBeNull(); expect(sapTrang(full, s.key, s.dir)).toEqual(full)
  })
})

describe('3.2 – xuất', () => {
  it('tên tệp và dòng tóm tắt theo giờ dự án', () => {
    expect(tenTep('TB', h('15T22:00'), h('16T07:00'), TZ, 'xlsx')).toBe('TB_20261215-2200_20261216-0700.xlsx')
    expect(tomTatXuat(1, 10, h('15T22:00'), h('16T07:00'), TZ)).toBe('1 cảm biến · 10 dòng · 15/12 22:00 – 16/12 07:00')
  })
})

// GL-DT (chủ dự án 20/12/2026): mặc định 1 đường của đại lượng đo chính; chỉ cảm biến đo NHIỀU đại lượng (nghiêng 2 trục, chuỗi nghiêng, extensometer nhiều điểm)
// mới vẽ nhiều đường – các trục của chính cảm biến đó. So sánh nhiều cảm biến chỉ khi chủ động đánh dấu.
describe('xemRieng', () => {
  const list = [
    { measurementId: 'pz', pointId: 'P1' },
    { measurementId: 'ngA', pointId: 'P2' }, { measurementId: 'ngB', pointId: 'P2' },
    { measurementId: 'le', pointId: null },
    ...Array.from({ length: 8 }, (_, i) => ({ measurementId: `s${i}`, pointId: 'P3' })),
  ]
  it('cảm biến một đại lượng → đúng 1 đường', () => expect(xemRieng(list, 'pz')).toEqual(['pz']))
  it('nghiêng 2 trục → cả 2 trục của chính cảm biến đó', () => {
    expect(xemRieng(list, 'ngA')).toEqual(['ngA', 'ngB'])
    expect(xemRieng(list, 'ngB')).toEqual(['ngA', 'ngB'])
  })
  it('không gắn điểm đo → chỉ chính nó; quá 6 trục → cắt 6', () => {
    expect(xemRieng(list, 'le')).toEqual(['le'])
    expect(xemRieng(list, 's3')).toHaveLength(TOI_DA_CHUOI)
    expect(xemRieng(list, 's7')).toContain('s7')
  })
  it('không thấy trong danh sách → rỗng', () => expect(xemRieng(list, 'x')).toEqual([]))
})
