import { describe, expect, it } from 'vitest'
import { anBot, coHeSoDaNhap, docSo, gioNgan, kenhChoDuyet, khoaKenh, locKenh, maGoiY, maTrung, nhanKenh, sapKenh, soKenh, thieuDeGui, tinHieuGanNhat, trangThaiKenh, type KenhVao } from './kenh'

const hz = (v: number | null, at = '2026-12-20T00:25:00Z') => ({ dimension: 'frequency', value: v, unit: 'Hz', at })
const ch = (code: string, raw: KenhVao['raw'] = [], pointId: string | null = null): KenhVao => ({ code, pointId, raw })

describe('5.2 – trạng thái kênh', () => {
  it('Đang dùng > Chờ duyệt > Chờ gán > Trống', () => {
    expect(trangThaiKenh(ch('1', [hz(2800)], 'p1'), true)).toBe('DANG_DUNG')
    expect(trangThaiKenh(ch('1', [hz(2800)]), true)).toBe('CHO_DUYET')
    expect(trangThaiKenh(ch('1', [hz(2800)]), false)).toBe('CHO_GAN')
    expect(trangThaiKenh(ch('2', [hz(null)]), false)).toBe('TRONG')
    expect(trangThaiKenh(ch('3'), false)).toBe('TRONG')
  })
  it('tín hiệu gần nhất ưu tiên đại lượng chính, kèm nhiệt độ', () => {
    const t = tinHieuGanNhat(ch('1', [{ dimension: 'temperature', value: 25.1, unit: '°C', at: null }, hz(2845.3)]))
    expect(t?.main.value).toBe(2845.3)
    expect(t?.temp?.value).toBe(25.1)
    expect(tinHieuGanNhat(ch('1'))).toBeNull()
  })
  it('nhãn và số kênh', () => {
    expect(nhanKenh('1')).toBe('K1')
    expect(nhanKenh('01')).toBe('K1')
    expect(nhanKenh('A')).toBe('A')
    expect(soKenh('K12')).toBe(12)
  })
})

describe('5.2 – sắp và lọc bảng kênh', () => {
  const rows = ['10', '2', '1', '3'].map(code => ({ code, trangThai: code === '1' ? 'CHO_GAN' as const : 'TRONG' as const }))
  it('mặc định theo số kênh tăng (10 sau 3); tăng → giảm', () => {
    expect(sapKenh(rows, null).map(r => r.code)).toEqual(['1', '2', '3', '10'])
    expect(sapKenh(rows, { key: 'kenh', dir: 'asc' }).map(r => r.code)).toEqual(['1', '2', '3', '10'])
    expect(sapKenh(rows, { key: 'kenh', dir: 'desc' }).map(r => r.code)).toEqual(['10', '3', '2', '1'])
  })
  it('lọc theo trạng thái, "" = tất cả', () => {
    expect(locKenh(rows, 'CHO_GAN').map(r => r.code)).toEqual(['1'])
    expect(locKenh(rows, '')).toHaveLength(4)
  })
  it('K7–K16 trống: ẩn bớt, giữ tối thiểu 6 dòng', () => {
    const r16 = Array.from({ length: 16 }, (_, i) => ({ code: String(i + 1), trangThai: i === 0 ? 'CHO_GAN' as const : 'TRONG' as const }))
    const a = anBot(r16)
    expect(a.shown).toHaveLength(6)
    expect(a.hidden).toEqual({ from: '7', to: '16', count: 10 })
  })
  it('kênh có số liệu ở cuối → không ẩn; dãy trống chỉ 1 kênh → không ẩn', () => {
    const r = Array.from({ length: 8 }, (_, i) => ({ code: String(i + 1), trangThai: i === 7 ? 'DANG_DUNG' as const : 'TRONG' as const }))
    expect(anBot(r).hidden).toBeNull()
    const r7 = Array.from({ length: 7 }, (_, i) => ({ code: String(i + 1), trangThai: 'TRONG' as const }))
    expect(anBot(r7).hidden).toBeNull()
  })
})

describe('5.2 – kênh chờ duyệt từ bản thiết lập đã gửi', () => {
  it('kênh có cảm biến trong bản gửi nhưng chưa gắn → Chờ duyệt; kênh đã gắn không tính', () => {
    const plan = { dataloggers: [{ dataloggerId: 'd1', sensors: [{ signals: [{ channel: '1' }] }, { signals: [{ channel: '2' }] }] }, { dataloggerId: null, sensors: [{ signals: [{ channel: '1' }] }] }] }
    const cur = [{ dataloggerId: 'd1', channels: [{ code: '1', pointId: null }, { code: '2', pointId: 'p2' }] }]
    expect([...kenhChoDuyet(plan, cur)]).toEqual([khoaKenh('d1', '1')])
    expect(kenhChoDuyet(null, cur).size).toBe(0)
  })
})

describe('5.2 – Lưu và gửi duyệt khóa khi thiếu G, R₀ hoặc mã', () => {
  const fields = [{ name: 'G', required: true }, { name: 'K', required: false }]
  it('đủ mã + G + R₀ → mở', () => {
    expect(thieuDeGui({ name: 'PZ-01', fields, coef: { G: '-0,1234' }, requiresZero: true, r0: '8 000'.replace(' ', '') })).toEqual([])
  })
  it('thiếu từng ô → liệt kê', () => {
    expect(thieuDeGui({ name: ' ', fields, coef: {}, requiresZero: true, r0: '' })).toEqual(['CODE', 'G', 'R0'])
    expect(thieuDeGui({ name: 'PZ-01', fields, coef: { G: 'abc' }, requiresZero: false, r0: '' })).toEqual(['G'])
  })
  it('đổi công thức chỉ hỏi lại khi đã nhập hệ số', () => {
    expect(coHeSoDaNhap({ G: '' }, '', '')).toBe(false)
    expect(coHeSoDaNhap({ G: '0,1' }, '', '')).toBe(true)
    expect(coHeSoDaNhap({}, '', '25')).toBe(true)
  })
  it('mã không trùng trong dự án; gợi ý mã kế tiếp', () => {
    expect(maTrung('pz-01 ', ['PZ-01'])).toBe(true)
    expect(maTrung('PZ-02', ['PZ-01'])).toBe(false)
    expect(maGoiY('PZ-', ['PZ-01', 'PZ-07', 'EP-03'])).toBe('PZ-08')
    expect(maGoiY('PZ-', [])).toBe('PZ-01')
  })
  it('ngày giờ ngắn theo múi giờ dự án: UTC 00:25 → 20/12 07:25', () => {
    expect(gioNgan('2026-12-20T00:25:00Z', 'Asia/Ho_Chi_Minh')).toBe('20/12 07:25')
    expect(gioNgan(null)).toBe('—')
  })
  it('số kiểu Việt Nam', () => {
    expect(docSo('-0,1234')).toBeCloseTo(-0.1234)
    expect(docSo('')).toBeNull()
    expect(docSo('x')).toBeNaN()
  })
})
