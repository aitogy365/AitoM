import { describe, expect, it } from 'vitest'
import { boTriSoDo, docDiemGoc, docSaiSoTruoc, giaThietS0, tTrenF, donViMo, ketLuanTuyen, ketQuaTsv, nhanDiemGoc, soTheo, triDoLienQuan, vTheoDong, type ObsDong } from './luoidocao'

// bộ kiểm tra số học 16/12 (hồ sơ v3 trang 56): 7 trị đo, gốc A, D; dòng 2 của bảng để trống (i = chỉ số dòng bảng)
const OBS: ObsDong[] = [{ i: 0, f: 'A', to: 'P1' }, { i: 1, f: 'P1', to: 'P2' }, { i: 3, f: 'P2', to: 'D' }, { i: 4, f: 'A', to: 'P2' },
  { i: 5, f: 'P1', to: 'D' }, { i: 6, f: 'P2', to: 'P3' }, { i: 7, f: 'P3', to: 'D' }]

describe('GD-v3 6.2 – bố cục bình sai lưới độ cao (lõi tính toán không đổi)', () => {
  it('bấm điểm → đúng các trị đo liên quan (tô sáng sơ đồ + bảng)', () => {
    expect([...triDoLienQuan('P3', OBS)].sort()).toEqual([6, 7])
    expect([...triDoLienQuan('A', OBS)].sort()).toEqual([0, 4])
    expect(triDoLienQuan(null, OBS).size).toBe(0)
  })
  it('v (mm) điền về đúng dòng bảng sau bình sai, bỏ qua khi bảng đã sửa', () => {
    const res = [{ index: 1, from: 'A', to: 'P1', vm: -0.00127 }, { index: 3, from: 'P2', to: 'D', vm: -0.0004 }, { index: 7, from: 'P3', to: 'X', vm: 0.001 }]
    const v = vTheoDong(res, OBS)
    expect(v.get(0)).toBeCloseTo(-1.27, 9); expect(v.get(3)).toBeCloseTo(-0.4, 9)
    expect(v.has(7)).toBe(false) // Từ/Đến không khớp
    expect(vTheoDong(null, OBS).size).toBe(0)
  })
  it('ô Tuyến khép: Đạt khi mọi tuyến đạt; không có tuyến → null', () => {
    expect(ketLuanTuyen([{ ok: true, whMm: 1.8 }, { ok: true, whMm: -3 }])).toEqual({ ok: true, dat: 2, tong: 2 })
    expect(ketLuanTuyen([{ ok: true, whMm: 1 }, { ok: false, whMm: 50 }])).toEqual({ ok: false, dat: 1, tong: 2 })
    expect(ketLuanTuyen([{ ok: false, whMm: null }])).toBeNull()
    expect(ketLuanTuyen([])).toBeNull()
  })
  it('TL-14: nêu giả thiết σ0 tiên nghiệm = hệ số sai số khép / 2', () => {
    expect(giaThietS0(1.5, true, 'vi')).toBe('Giả thiết: σ0 tiên nghiệm = hệ số sai số khép / 2 = 1,50 mm/√trạm (hạn sai khép = 2 × sai số trung phương).')
    expect(giaThietS0(2, false, 'en')).toBe('Assumption: a-priori σ0 = closure coefficient / 2 = 2.00 mm/√km (closure tolerance = 2 × standard error).')
    expect(giaThietS0(0, true, 'vi')).toBe('')
  })
  it('TL-13: cột «T / F tới hạn» và sai số chu kỳ trước (trống = cùng độ chính xác chu kỳ này)', () => {
    expect(tTrenF(22.781, 10.128, 'vi')).toBe('22,78 / 10,13')
    expect(tTrenF(22.781, 10.128, 'en')).toBe('22.78 / 10.13')
    expect(tTrenF(null, 10.1, 'vi')).toBe('—')
    expect(docSaiSoTruoc('')).toBeNull(); expect(docSaiSoTruoc('  ')).toBeNull()
    expect(docSaiSoTruoc('0,5')).toBe(0.5); expect(docSaiSoTruoc('0')).toBe(0)
    expect(docSaiSoTruoc('-1')).toBeNull(); expect(docSaiSoTruoc('abc')).toBeNull()
  })
  it('TL-12: lưới tự do – tuyến so sánh chu kỳ (nối hai mốc chuẩn) không tính vào kết luận đạt / không đạt', () => {
    expect(ketLuanTuyen([{ ok: true, whMm: 0.4, kind: 'LOOP' }, { ok: true, whMm: 3, kind: 'COMPARE' }])).toEqual({ ok: true, dat: 1, tong: 1 })
    expect(ketLuanTuyen([{ ok: true, whMm: 3, kind: 'COMPARE' }])).toBeNull()
  })
  it('số theo ngôn ngữ (VI dấu phẩy), không in «-0,0»', () => {
    expect(soTheo(100.51223, 4, 'vi')).toBe('100,5122'); expect(soTheo(100.51223, 4, 'en')).toBe('100.5122')
    expect(soTheo(-0.04, 1, 'vi')).toBe('0,0'); expect(soTheo(-1.27, 1, 'vi')).toBe('-1,3')
    expect(soTheo(NaN, 2, 'vi')).toBe('—')
    expect(nhanDiemGoc('A', 100, 'vi')).toBe('A · 100,0000 m')
  })
  it('«Thêm điểm gốc»: cần tên và độ cao hợp lệ', () => {
    expect(docDiemGoc(' D ', '102,0000')).toEqual({ p: 'D', h: 102 })
    expect(docDiemGoc('D', 'abc')).toBeNull(); expect(docDiemGoc('', '1')).toBeNull()
  })
  it('«Chép kết quả»: bảng Điểm · H bình sai (m) · mH (mm) dán được vào Excel', () => {
    const t = ketQuaTsv([{ point: 'P1', hm: 100.51223, sigmaMm: 0.583 }, { point: 'P2', hm: 101.2419, sigmaMm: 0.557 }], ['Điểm', 'H bình sai (m)', 'mH (mm)'])
    expect(t).toBe('Điểm\tH bình sai (m)\tmH (mm)\nP1\t100.5122\t0.58\nP2\t101.2419\t0.56')
  })
  it('đơn vị Mo theo trọng số', () => {
    expect(donViMo(false, 'vi')).toBe('mm/√km'); expect(donViMo(true, 'vi')).toBe('mm/√trạm')
  })
  it('sơ đồ lưới: tất định, đủ điểm, trong khung [0,1], điểm gốc đánh dấu', () => {
    const edges = OBS.map(o => [o.f, o.to] as [string, string])
    const names = ['A', 'P1', 'P2', 'P3', 'D']
    const a = boTriSoDo(names, edges, new Set(['A', 'D'])), b = boTriSoDo(names, edges, new Set(['A', 'D']))
    expect(a).toEqual(b)
    expect(a.map(p => p.name).sort()).toEqual([...names].sort())
    for (const p of a) { expect(p.x).toBeGreaterThanOrEqual(0); expect(p.x).toBeLessThanOrEqual(1); expect(p.y).toBeGreaterThanOrEqual(0); expect(p.y).toBeLessThanOrEqual(1) }
    expect(a.filter(p => p.fixed).map(p => p.name).sort()).toEqual(['A', 'D'])
    // không có hai điểm chồng nhau
    for (let i = 0; i < a.length; i++) for (let j = i + 1; j < a.length; j++) expect(Math.hypot(a[i].x - a[j].x, a[i].y - a[j].y)).toBeGreaterThan(0.05)
    expect(boTriSoDo([], [], new Set())).toEqual([])
  })
})
