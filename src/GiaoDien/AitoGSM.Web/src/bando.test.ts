import { describe, expect, it } from 'vitest'
import { cotNuoc, daiLuongLun, duMocLun, duongNho, gioPhut, mucDiem, mucTuCap, ngayGio, phutTruoc, thangNguong, thuocTyLe, type Vach } from './bando'

// GD-v3 2.2 – Bản đồ (hồ sơ giao diện v3 trang 21–23). Số liệu theo bảng «2.2 – từng con số» của hồ sơ (minh họa).
const VACH: Vach[] = [
  { code: 'YELLOW', rank: 1, label: 'Vàng', comparator: '>', limit: 260 },
  { code: 'ORANGE', rank: 2, label: 'Cam', comparator: '>', limit: 300 },
  { code: 'RED', rank: 3, label: 'Đỏ', comparator: '>', limit: 340 },
]

describe('màu điểm theo mức', () => {
  it('đang vượt → màu cấp, kể cả số liệu cũ', () => {
    expect(mucDiem({ alarmState: 'ACTIVE', alarmLevel: 'RED', freshness: 'FRESH' })).toBe('do')
    expect(mucDiem({ alarmState: 'ACTIVE', alarmLevel: 'ORANGE', freshness: 'STALE' })).toBe('cam')
    expect(mucDiem({ alarmState: 'ACTIVE', alarmLevel: 'YELLOW' })).toBe('vang')
  })
  it('không vượt + số liệu cũ / chưa có → Mất dữ liệu; mới + đã đánh giá → Không vượt; chưa ngưỡng → không tô xanh giả', () => {
    expect(mucDiem({ alarmState: 'NORMAL', freshness: 'STALE' })).toBe('mat')
    expect(mucDiem({ alarmState: 'NOT_CONFIGURED', freshness: 'NO_DATA' })).toBe('mat')
    expect(mucDiem({ alarmState: 'NORMAL', freshness: 'FRESH' })).toBe('ok')
    expect(mucDiem({ alarmState: 'NOT_CONFIGURED', freshness: 'FRESH' })).toBe('chua')
    expect(mucDiem({ alarmState: 'INSUFFICIENT_DATA', freshness: 'FRESH' })).toBe('chua')
  })
  it('mã cấp lạ → theo thứ tự ưu tiên', () => {
    expect(mucTuCap('L3', 3)).toBe('do'); expect(mucTuCap('L2', 2)).toBe('cam'); expect(mucTuCap('X', 1)).toBe('vang'); expect(mucTuCap('Đỏ')).toBe('do')
  })
})

describe('thang ngưỡng', () => {
  it('mockup: 0 · Vàng 260 · Cam 300 · Đỏ 340 · 400; giá trị 362,3 nằm vùng Đỏ', () => {
    const t = thangNguong(VACH, 362.3)!
    expect([t.lo, t.hi]).toEqual([0, 400])
    expect(t.marks.map(m => m.x)).toEqual([0.65, 0.75, 0.85])
    expect(t.value).toBeCloseTo(0.90575, 5)
    expect(t.segs.map(s => s.muc)).toEqual(['ok', 'vang', 'cam', 'do'])
    expect(t.segs[0].x0).toBe(0); expect(t.segs[t.segs.length - 1].x1).toBe(1)
  })
  it('giá trị vượt đỉnh → thang nới ra chứa giá trị', () => {
    const t = thangNguong(VACH, 520)!
    expect(t.hi).toBeGreaterThanOrEqual(520); expect(t.value!).toBeLessThanOrEqual(1)
  })
  it('ngưỡng hai phía (< −20 Đỏ, > 20 Đỏ): hai đầu đỏ, giữa không vượt', () => {
    const t = thangNguong([{ code: 'RED', rank: 3, label: 'Đỏ', comparator: '<', limit: -20 }, { code: 'RED', rank: 3, label: 'Đỏ', comparator: '>', limit: 20 }], 5)!
    expect(t.lo).toBeLessThan(-20); expect(t.hi).toBeGreaterThan(20)
    expect(t.segs.map(s => s.muc)).toEqual(['do', 'ok', 'do'])
  })
  it('không có ngưỡng → null; chưa có giá trị → không có kim', () => {
    expect(thangNguong([], 1)).toBeNull()
    expect(thangNguong(VACH, null)!.value).toBeNull()
  })
})

describe('cột nước = kPa / 9,80665', () => {
  it('362,3 kPa → 36,944 m (hồ sơ: đã sửa từ 36,95)', () => { expect(cotNuoc(362.3, 'kPa')!).toBeCloseTo(36.944, 3) })
  it('MPa ×1000; đơn vị khác / không giá trị → null', () => {
    expect(cotNuoc(0.3623, 'MPa')!).toBeCloseTo(36.944, 3)
    expect(cotNuoc(10, 'mm')).toBeNull(); expect(cotNuoc(null, 'kPa')).toBeNull()
  })
})

describe('«n phút trước» và giờ theo múi giờ dự án', () => {
  const now = Date.parse('2026-12-16T00:27:00Z') // 07:27 (UTC+7)
  it('27 phút trước', () => { expect(phutTruoc('2026-12-16T00:00:00Z', now)).toEqual({ n: 27, don: 'phut' }) })
  it('vừa xong · giờ · ngày; thiếu → null', () => {
    expect(phutTruoc('2026-12-16T00:26:30Z', now)?.don).toBe('vuaxong')
    expect(phutTruoc('2026-12-15T21:27:00Z', now)).toEqual({ n: 3, don: 'gio' })
    expect(phutTruoc('2026-12-12T00:27:00Z', now)).toEqual({ n: 4, don: 'ngay' })
    expect(phutTruoc(null, now)).toBeNull()
  })
  it('07:00 và 14/11 10:00 theo UTC+7', () => {
    expect(gioPhut('2026-12-16T00:00:00Z', 'Asia/Ho_Chi_Minh')).toBe('07:00')
    expect(ngayGio('2026-11-14T03:00:00Z', 'Asia/Ho_Chi_Minh')).toBe('14/11 10:00')
  })
})

describe('đồ thị nhỏ 7 ngày', () => {
  const series = Array.from({ length: 8 }, (_, i) => ({ t: new Date(Date.UTC(2026, 11, 9 + i)).toISOString(), v: 350 + i * 3 }))
  it('đường Đỏ 340 nằm DƯỚI số liệu (y lớn hơn mọi điểm); vạch ở xa (Vàng 260) không kéo bẹp thang', () => {
    const r = duongNho(series, VACH, 300, 80)!
    const ys = [...r.d.matchAll(/[ML][\d.]+ ([\d.]+)/g)].map(m => Number(m[1]))
    const red = r.lines.find(l => l.label === 'Đỏ')!
    expect(red).toBeTruthy()
    expect(Math.min(...ys.map(y => red.y - y))).toBeGreaterThan(0)
    expect(r.lines.some(l => l.label === 'Vàng')).toBe(false)
    expect(r.lo).toBeLessThan(340); expect(r.hi).toBeGreaterThan(371)
  })
  it('không có số liệu → null', () => { expect(duongNho([], VACH, 300, 80)).toBeNull() })
})

describe('đường đồng mức lún', () => {
  it('cần ≥ 4 mốc có số', () => {
    expect(duMocLun([1, 2, 3])).toBe(false)
    expect(duMocLun([1, 2, null, 3, 4])).toBe(true)
  })
  it('tìm đại lượng lún', () => { expect(daiLuongLun(['PORE_PRESSURE', 'SETTLEMENT'])).toBe('SETTLEMENT'); expect(daiLuongLun(['X'])).toBeNull() })
})

describe('thước tỷ lệ', () => {
  it('độ dài tròn 1·2·5×10^k không quá maxPx', () => {
    const t = thuocTyLe(21, 16, 90)
    expect([1, 2, 5].some(k => [1, 10, 100, 1000].some(p => Math.abs(t.m - k * p) < 1e-9))).toBe(true)
    expect(t.px).toBeLessThanOrEqual(90); expect(t.px).toBeGreaterThan(30)
    expect(t.nhan.endsWith(' m')).toBe(true)
  })
  it('thu nhỏ → km', () => { expect(thuocTyLe(21, 6, 90).nhan.endsWith(' km')).toBe(true) })
})
