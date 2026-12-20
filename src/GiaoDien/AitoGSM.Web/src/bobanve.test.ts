// GD-v3 7.1–7.6: tiêu chí nghiệm thu phần logic thuần của màn hình Đồ họa (số mẫu lấy từ hồ sơ dh.txt).
import { describe, expect, it } from 'vitest'
import {
  buocMoc, demChan, do2Diem, docHinhHoc, docLop, docLyTrinh, docSo, ganKe, goiYMa, locCay, lyTrinh, mocLyTrinh, mucCua, nanAnh, nhomLoai, phongDung,
  khungIn, phuongVi, phutTruoc, pixelOf, sim, soNhom, thuocTyLe, timCamBien, tyLeChuan, tyLeMan,
} from './bobanve'

describe('khung in (trùng máy chủ DrawingPrint)', () => {
  it('A3 ngang: 400 × 259 mm; có bảng 16 cảm biến (4 cột × 4 dòng) → thu 24 mm', () => {
    expect(khungIn('A3')).toEqual({ w: 400, h: 259 })
    expect(khungIn('A3', 16)).toEqual({ w: 400, h: 259 - 24 })
    expect(khungIn('A4')).toEqual({ w: 277, h: 172 })
  })
})

describe('soNhom – số kiểu VN trên thanh trạng thái', () => {
  it('7.1: E 553 421,80 · N 2 345 097,15', () => {
    expect(soNhom(553421.8, 2, 'vi')).toBe('553 421,80')
    expect(soNhom(2345097.15, 2, 'vi')).toBe('2 345 097,15')
  })
  it('tiếng Anh: nhóm dấu phẩy, thập phân dấu chấm; số âm', () => {
    expect(soNhom(553421.8, 2, 'en')).toBe('553,421.80')
    expect(soNhom(-0.25, 2, 'vi')).toBe('−0,25')
    expect(soNhom(1000, 0, 'vi')).toBe('1 000')
  })
})

describe('lyTrinh – nhãn trục / thanh trạng thái', () => {
  it('7.2: 0+024 · 0+240 · 0+150,0', () => {
    expect(lyTrinh(24, 0, 'vi')).toBe('0+024')
    expect(lyTrinh(240, 0, 'vi')).toBe('0+240')
    expect(lyTrinh(150, 1, 'vi')).toBe('0+150,0')
    expect(lyTrinh(1250.5, 1, 'en')).toBe('1+250.5')
  })
  it('đọc lại «0+072», «0+072,5», số thường', () => {
    expect(docLyTrinh('0+072')).toBe(72)
    expect(docLyTrinh('0 + 072,5')).toBe(72.5)
    expect(docLyTrinh('33,00')).toBe(33)
    expect(docLyTrinh('abc')).toBeNull()
    expect(docSo('553 352,80')).toBeCloseTo(553352.8, 6)
    expect(docSo('')).toBeNull()
  })
})

describe('tỷ lệ', () => {
  it('7.1: 2,55 px/m ≈ 1:1 500 màn hình; tỷ lệ chuẩn gần nhất', () => {
    expect(tyLeMan(1000 / (1000 * 0.2645833))).toBe(1000)
    expect(tyLeChuan(1300)).toBe(1000)
    expect(tyLeChuan(380)).toBe(500)
  })
  it('7.2: ngang 1:1 000 · đứng 1:500 → phóng đứng 2 lần; mặt bằng → 1', () => {
    expect(phongDung({ kind: 'SECTION', scaleH: 1000, scaleV: 500 })).toBe(2)
    expect(phongDung({ kind: 'PLAN', scaleH: 1000, scaleV: 500 })).toBe(1)
    expect(phongDung({ kind: 'SECTION', scaleH: null, scaleV: 500 })).toBe(1)
  })
  it('thước tỷ lệ 7.1: 2,55 px/m → 50 m', () => expect(thuocTyLe(2.55, 100)).toBe(50))
})

describe('cây bộ bản vẽ', () => {
  const sheets = [
    { drawingId: 'tmb', code: 'TMB-01', name: 'Tổng mặt bằng đập', pointIds: ['a', 'b', 'c'], alarmRed: 1 },
    { drawingId: 'mcd', code: 'MCD-T1', name: 'Tuyến T1', pointIds: ['a', 'b', 'd'], alarmYellow: 1 },
    { drawingId: 'mc2', code: 'MC-2', name: 'Lý trình 0+072', chainage: '0+072', block: 'Khối B', pointIds: ['c'] },
  ]
  const codes: Record<string, string> = { a: 'PZ-A1', b: 'PZ-B2', c: 'PZ-B3', d: 'DT-2' }
  it('chân cây đếm không trùng: 4 đã đặt / 48 → 44 chưa đặt (16 + 32 = 48 như hồ sơ)', () => {
    expect(demChan(sheets, 48)).toEqual({ sheets: 3, placed: 4, unplaced: 44 })
  })
  it('lọc theo lý trình, theo mã cảm biến, chỉ bản vẽ có cảnh báo', () => {
    expect(locCay(sheets, '0+072', false, id => codes[id]).map(x => x.drawingId)).toEqual(['mc2'])
    expect(locCay(sheets, 'dt-2', false, id => codes[id]).map(x => x.drawingId)).toEqual(['mcd'])
    expect(locCay(sheets, '', true, id => codes[id]).map(x => x.drawingId)).toEqual(['tmb', 'mcd'])
  })
  it('tìm mã cảm biến → bản vẽ đầu tiên có nó', () => {
    const pts = Object.entries(codes).map(([pointId, code]) => ({ pointId, code }))
    expect(timCamBien(sheets, 'PZ-B3', pts)).toEqual({ drawingId: 'tmb', pointId: 'c' })
    expect(timCamBien(sheets, 'DT', pts)).toEqual({ drawingId: 'mcd', pointId: 'd' })
    expect(timCamBien(sheets, 'XX', pts)).toBeNull()
  })
  it('bản vẽ trước / sau', () => {
    expect(ganKe(sheets, 'mcd')).toEqual({ prev: sheets[0], next: sheets[2] })
    expect(ganKe(sheets, 'tmb').prev).toBeNull()
  })
  it('gợi ý mã khi thêm: MC-6 · Lý trình 0+232 (7.5)', () => {
    expect(goiYMa('MCN', ['MC-1', 'MC-2', 'MC-5', 'TMB-01'], { chainage: '0+232' }, 'vi')).toEqual({ code: 'MC-6', name: 'Lý trình 0+232' })
    expect(goiYMa('MCD', [], { lineCode: 'T1' }, 'vi').code).toBe('MCD-T1')
    expect(goiYMa('TMB', ['TMB-01'], {}, 'vi').code).toBe('TMB-02')
  })
})

describe('mức + loại', () => {
  it('mức theo cấp', () => {
    expect(mucCua(3, true)).toBe('red'); expect(mucCua(1, true)).toBe('yellow'); expect(mucCua(0, true)).toBe('ok'); expect(mucCua(0, false)).toBe('none')
  })
  it('nhóm loại «Chưa đặt»: áp kế · khe co giãn · đo lún', () => {
    expect(nhomLoai({ pointType: 'VW_PIEZOMETER' })).toBe('PIEZO')
    expect(nhomLoai({ quantityTerm: 'JOINT_DISPLACEMENT' })).toBe('JOINT')
    expect(nhomLoai({ code: 'LUN-01' })).toBe('SETTLE')
    expect(nhomLoai({ code: 'XYZ' })).toBe('OTHER')
  })
})

describe('nắn ảnh 2 điểm (7.5 – hộp 2)', () => {
  const g = { px1: 412, py1: 1288, x1: 0, y1: 100, px2: 540, py2: 260, x2: 8, y2: 162 }
  it('tỷ lệ 0,06035 m/px · xoay −0,25°', () => {
    const r = nanAnh(g)!
    expect(r.mPerPx).toBeCloseTo(0.06035, 5)
    expect(r.rotDeg).toBeCloseTo(-0.254, 2)
  })
  it('chưa đủ điểm / trùng điểm → null (nút Áp dụng khóa)', () => {
    expect(nanAnh({ px1: 1, py1: 1, x1: 0, y1: 0 })).toBeNull()
    expect(nanAnh({ ...g, px2: 412, py2: 1290 })).toBeNull()
  })
  it('phép đồng dạng đi – về khớp', () => {
    const { ar, ai, br, bi } = sim(g)
    const w = [ar * 540 - ai * -260 + br, ar * -260 + ai * 540 + bi]
    expect(w[0]).toBeCloseTo(8, 6); expect(w[1]).toBeCloseTo(162, 6)
    const p = pixelOf(g, 0, 100); expect(p[0]).toBeCloseTo(412, 6); expect(p[1]).toBeCloseTo(1288, 6)
  })
})

describe('đo', () => {
  it('khoảng cách, phương vị, chênh cao, độ dốc', () => {
    const r = do2Diem([0, 100], [8, 162])
    expect(r.d).toBeCloseTo(62.514, 3)
    expect(r.dh).toBe(62)
    expect(r.slope).toBeCloseTo(775, 6)
    expect(phuongVi(r.az)).toBe('7°21′09″')
    expect(phuongVi(90)).toBe('90°00′00″')
  })
})

describe('tuyến quan trắc', () => {
  it('mốc lý trình mỗi 48 m trên tuyến 240 m: 0+000 … 0+240', () => {
    const m = mocLyTrinh([[0, 100], [240, 100]], 0, 48)
    expect(m.map(x => x.m)).toEqual([0, 48, 96, 144, 192, 240])
    expect(m[2]).toEqual({ x: 96, y: 100, m: 96 })
    expect(buocMoc(240)).toBe(24)
  })
  it('gốc lý trình lẻ: mốc đầu là bội số kế tiếp', () => expect(mocLyTrinh([[0, 0], [100, 0]], 10, 50).map(x => x.m)).toEqual([50, 100]))
  it('dán hình học từ bảng', () => {
    expect(docHinhHoc('0;100\n240;100')).toEqual([[0, 100], [240, 100]])
    expect(docHinhHoc('0 100')).toBeNull()
  })
})

describe('nhớ lớp + thời gian', () => {
  it('đọc lớp đã nhớ; hỏng → null', () => {
    expect(docLop('{"cad":[1,3],"sensors":false}')).toEqual({ cad: [1, 3], sensors: false, markup: true, sections: true })
    expect(docLop('x')).toBeNull()
  })
  it('n phút trước', () => {
    const now = Date.parse('2026-12-16T00:27:00Z')
    expect(phutTruoc('2026-12-16T00:00:00Z', now, 'vi')).toBe('27 phút trước')
    expect(phutTruoc('2026-12-15T22:54:00Z', now, 'vi')).toBe('1 giờ 33 phút trước')
  })
})
