// GD-2 (hồ sơ giao diện v3 – 2.1, 4.1, khung 05/13): chữ «còn / quá hạn», bộ lọc chip, thứ tự dòng, số đỏ trên menu.
import { afterEach, describe, expect, it } from 'vitest'
import { setTxLang } from './lang/tx'
import { chuXuLy, conLai, demChip, dienBien, huyHieu, locCanhBao, locLichSu, ngayGio, nguoiNhan, thoiLuong, thuTu, type HoSo } from './canhbao'

afterEach(() => setTxLang('vi'))
const at = (s: string) => new Date(s + '+07:00').getTime()
const NOW = at('2026-12-16T07:27:00')
const hs = (o: Partial<HoSo>): HoSo => ({ episodeId: 'x', projectId: 'p1', levelRank: 1, level: 'YELLOW', levelSince: '2026-12-16T00:00:00Z', ackDueAt: null,
  awaitingAck: true, closedAt: null, status: 'ACTIVE', ...o })
// Bộ mẫu của hồ sơ: PZ-B3 Đỏ (hạn 14/11 10:30, quá hạn), DT-2 Vàng mở 15/12 09:00 (hạn 16/12 09:00), JM-4 Vàng mở 15/12 11:00 (hạn 16/12 11:00)
const PZ = hs({ episodeId: 'PZ-B3', levelRank: 3, level: 'RED', levelSince: '2026-11-14T10:00:00+07:00', ackDueAt: '2026-11-14T10:30:00+07:00' })
const DT = hs({ episodeId: 'DT-2', levelSince: '2026-12-15T09:00:00+07:00', ackDueAt: '2026-12-16T09:00:00+07:00' })
const JM = hs({ episodeId: 'JM-4', levelSince: '2026-12-15T11:00:00+07:00', ackDueAt: '2026-12-16T11:00:00+07:00' })
const DEMO = hs({ episodeId: 'K', projectId: 'p2', awaitingAck: false, ackDueAt: null })

describe('conLai – chữ hạn tiếp nhận', () => {
  it('2.1: Quá hạn · 31 ngày (làm tròn xuống)', () => expect(conLai(PZ.ackDueAt, NOW)).toBe('Quá hạn · 31 ngày'))
  it('2.1: còn 1 giờ 33 phút · còn 3 giờ 33 phút', () => {
    expect(conLai(DT.ackDueAt, NOW)).toBe('còn 1 giờ 33 phút')
    expect(conLai(JM.ackDueAt, NOW)).toBe('còn 3 giờ 33 phút')
  })
  it('quá hạn dưới 1 ngày ghi giờ phút; không có hạn → trống', () => {
    expect(conLai('2026-12-16T06:00:00+07:00', NOW)).toBe('Quá hạn · 1 giờ 27 phút')
    expect(conLai(null, NOW)).toBe('')
  })
  it('tiếng Anh', () => { setTxLang('en'); expect(conLai(DT.ackDueAt, NOW)).toBe('1 h 33 min left'); expect(conLai(PZ.ackDueAt, NOW)).toBe('Overdue · 31 days') })
})

describe('thứ tự và lọc', () => {
  it('2.1: theo mức, rồi thời gian chờ – DT-2 chờ lâu hơn lên trước JM-4', () => expect(thuTu([JM, DT, PZ]).map(x => x.episodeId)).toEqual(['PZ-B3', 'DT-2', 'JM-4']))
  it('4.1: Tất cả 3 · Đỏ 1 · Vàng 2 · Quá hạn 1', () => expect(demChip([PZ, DT, JM], NOW)).toEqual({ all: 3, RED: 1, ORANGE: 0, YELLOW: 2, overdue: 1 }))
  it('chip Quá hạn và «Chỉ chưa tiếp nhận»', () => {
    expect(locCanhBao([PZ, DT, JM], 'overdue', false, NOW).map(x => x.episodeId)).toEqual(['PZ-B3'])
    expect(locCanhBao([PZ, DT, { ...JM, awaitingAck: false }], 'all', true, NOW).map(x => x.episodeId)).toEqual(['PZ-B3', 'DT-2'])
    expect(locCanhBao([PZ, DT, JM], 'YELLOW', false, NOW).map(x => x.episodeId)).toEqual(['DT-2', 'JM-4'])
  })
})

describe('khung 05 – số đỏ trên mục Cảnh báo', () => {
  it('= hồ sơ đang mở của dự án đang chọn; dự án không có hồ sơ → 0 (ẩn số)', () => {
    expect(huyHieu([PZ, DT, JM, DEMO], 'p1')).toBe(3)
    expect(huyHieu([PZ, DT, JM], 'p2')).toBe(0)
    expect(huyHieu([PZ, DT, JM, DEMO], '')).toBe(4) // «Tất cả dự án»
  })
  it('hồ sơ đã đóng không đếm', () => expect(huyHieu([{ ...PZ, closedAt: '2026-12-16T00:00:00Z' }, DT], 'p1')).toBe(1))
})

// GD-v3 4.1 – cột Bắt đầu / Xử lý, ngăn hồ sơ, diễn biến, lọc Lịch sử
describe('4.1 – chữ trên bảng và ngăn hồ sơ', () => {
  it('Bắt đầu «14/11 10:00» theo múi giờ dự án', () => {
    expect(ngayGio('2026-11-14T03:00:00Z', 'Asia/Ho_Chi_Minh')).toBe('14/11 10:00')
    expect(ngayGio(null, 'Asia/Ho_Chi_Minh')).toBe('—')
  })
  it('Xử lý: «Quá hạn 31 ngày · bậc 3» (đỏ) · «Chưa tiếp nhận · còn 1 giờ 33 phút»', () => {
    expect(chuXuLy({ ...PZ, tier: 3 }, NOW)).toEqual({ text: 'Quá hạn 31 ngày · bậc 3', tone: 'err' })
    expect(chuXuLy(DT, NOW)).toEqual({ text: 'Chưa tiếp nhận · còn 1 giờ 33 phút', tone: '' })
    expect(chuXuLy({ ...DT, awaitingAck: false }, NOW).text).toBe('Đã tiếp nhận')
  })
  it('Thời hạn cấp: 30 phút · 4 giờ · 24 giờ', () => {
    expect([thoiLuong(30), thoiLuong(240), thoiLuong(1440), thoiLuong(90), thoiLuong(null)]).toEqual(['30 phút', '4 giờ', '24 giờ', '1 giờ 30 phút', '—'])
  })
  it('người nhận · kênh', () => {
    expect(nguoiNhan({ tier: 1, recipients: 'Kỹ sư trực ca', channels: ['TELEGRAM', 'EMAIL'] })).toBe('Kỹ sư trực ca · Telegram, email')
    expect(nguoiNhan(undefined)).toBe('Chưa khai báo người nhận')
  })
})

describe('4.1 – Diễn biến dạng dòng thời gian (PZ-B3)', () => {
  const ESC = { tiers: [{ tier: 1, recipients: 'Kỹ sư trực ca', channels: ['TELEGRAM', 'EMAIL'] }, { tier: 2, recipients: 'Chủ nhiệm dự án', channels: [] },
    { tier: 3, recipients: 'Lãnh đạo', channels: [] }], repeatHours: 24, repeatMax: 7 }
  const fmt = (v: number | null) => v == null ? '—' : `${v.toFixed(1).replace('.', ',')} kPa`
  const base = { transitions: [{ seq: 1, fromLevel: null, toLevel: 'RED', changedAt: '2026-11-14T10:00:00+07:00', value: 341.2, limit: 340 }],
    levelSince: '2026-11-14T10:00:00+07:00', ackDueAt: '2026-11-14T10:30:00+07:00', ackedAt: null, ackedBy: null, closedAt: null, closeResult: null, fieldChecks: [], escalation: ESC, fmt }
  it('Mở cảnh báo Đỏ «341,2 kPa > 340,0 kPa» · Báo bậc 1 · Quá hạn → bậc 2 · Bậc 3 nhắc 24 giờ tối đa 7 lần', () => {
    const r = dienBien(base, NOW)
    expect(r.map(x => [ngayGio(new Date(x.at).toISOString(), 'Asia/Ho_Chi_Minh'), x.title, x.tone])).toEqual([
      ['14/11 10:00', 'Mở cảnh báo Đỏ', 'red'], ['14/11 10:00', 'Báo bậc 1', 'blue'], ['14/11 10:30', 'Quá hạn → bậc 2', 'orange'], ['14/11 11:30', 'Bậc 3', 'red']])
    expect(r[0].sub).toBe('341,2 kPa > 340,0 kPa')
    expect(r[1].sub).toBe('Kỹ sư trực ca · Telegram, email')
    expect(r[3].sub).toBe('Lãnh đạo · nhắc lại mỗi 24 giờ, tối đa 7 lần')
  })
  it('tiếp nhận trước hạn → không leo thang; vượt lặp lại ghi «Vượt lặp lại»', () => {
    const r = dienBien({ ...base, ackedAt: '2026-11-14T10:10:00+07:00', ackedBy: 'Kỹ sư A', transitions: [...base.transitions,
      { seq: 2, fromLevel: 'RED', toLevel: null, changedAt: '2026-11-20T08:00:00+07:00', value: 330, limit: null },
      { seq: 3, fromLevel: null, toLevel: 'RED', changedAt: '2026-11-21T08:00:00+07:00', value: 342, limit: 340 }] }, NOW)
    expect(r.map(x => x.title)).toEqual(['Mở cảnh báo Đỏ', 'Báo bậc 1', 'Tiếp nhận', 'Hết vượt – dưới ngưỡng hồi phục', 'Vượt lặp lại · Đỏ'])
  })
})

describe('4.1 – lọc Lịch sử theo ngày / cảm biến / mức', () => {
  const closed = [{ ...PZ, measurementId: 'm1', openedAt: '2026-11-14T03:00:00Z', closedAt: '2026-11-20T00:00:00Z' },
    { ...DT, measurementId: 'm2', openedAt: '2026-12-15T02:00:00Z', closedAt: '2026-12-16T00:00:00Z' }]
  it('theo cảm biến, mức, khoảng ngày', () => {
    expect(locLichSu(closed, { sensor: 'm2' }).map(x => x.episodeId)).toEqual(['DT-2'])
    expect(locLichSu(closed, { level: 'RED' }).map(x => x.episodeId)).toEqual(['PZ-B3'])
    expect(locLichSu(closed, { from: at('2026-12-01T00:00:00') }).map(x => x.episodeId)).toEqual(['DT-2'])
    expect(locLichSu(closed, { to: at('2026-11-30T00:00:00') }).map(x => x.episodeId)).toEqual(['PZ-B3'])
  })
})
