// GD-2 (hồ sơ giao diện v3 – 2.1, 4.1, khung 05/13): chữ «còn / quá hạn», bộ lọc chip, thứ tự dòng, số đỏ trên menu.
import { afterEach, describe, expect, it } from 'vitest'
import { setTxLang } from './lang/tx'
import { conLai, demChip, huyHieu, locCanhBao, thuTu, type HoSo } from './canhbao'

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
