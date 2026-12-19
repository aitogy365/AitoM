// GD-2 (hồ sơ giao diện v3 – 2.1, 4.1, khung 05/13): hàm dùng chung cho hồ sơ cảnh báo – không phụ thuộc giao diện để kiểm thử được.
import { tx } from './lang/tx'

/** Phần của AlarmItem cần cho lọc / sắp / đếm. */
export interface HoSo { episodeId: string; projectId: string; levelRank: number; level: string; levelSince: string | null; ackDueAt: string | null
  awaitingAck: boolean; closedAt: string | null; status: string }

const ms = (iso: string | null | undefined) => iso ? new Date(iso).getTime() : NaN

/** «Quá hạn · 31 ngày» · «Quá hạn · 1 giờ 27 phút» · «còn 1 giờ 33 phút» (làm tròn xuống tới phút); không có hạn → ''. */
export function conLai(due: string | null | undefined, now: number = Date.now()): string {
  const d = ms(due)
  if (!Number.isFinite(d)) return ''
  const over = d < now
  const total = Math.floor(Math.abs(d - now) / 60000)
  const days = Math.floor(total / 1440), h = Math.floor(total % 1440 / 60), m = total % 60
  if (over) return days >= 1 ? tx('Quá hạn · {a} ngày', { a: days }) : tx('Quá hạn · {a} giờ {b} phút', { a: h, b: m })
  return days >= 1 ? tx('còn {a} ngày {b} giờ', { a: days, b: h }) : tx('còn {a} giờ {b} phút', { a: h, b: m })
}

export const quaHan = (x: HoSo, now: number) => x.awaitingAck && Number.isFinite(ms(x.ackDueAt)) && ms(x.ackDueAt) < now

/** Theo mức (cao trước), rồi thời gian chờ (chờ lâu hơn trước). */
export function thuTu<T extends HoSo>(rows: readonly T[]): T[] {
  return [...rows].sort((a, b) => b.levelRank - a.levelRank || (ms(a.levelSince) || 0) - (ms(b.levelSince) || 0))
}

export type Chip = 'all' | 'RED' | 'ORANGE' | 'YELLOW' | 'overdue'
export function demChip(rows: readonly HoSo[], now: number): Record<Chip, number> {
  return { all: rows.length, RED: rows.filter(x => x.level === 'RED').length, ORANGE: rows.filter(x => x.level === 'ORANGE').length,
    YELLOW: rows.filter(x => x.level === 'YELLOW').length, overdue: rows.filter(x => quaHan(x, now)).length }
}
export function locCanhBao<T extends HoSo>(rows: readonly T[], chip: Chip, onlyUnacked: boolean, now: number): T[] {
  return thuTu(rows.filter(x => (chip === 'all' || (chip === 'overdue' ? quaHan(x, now) : x.level === chip)) && (!onlyUnacked || x.awaitingAck)))
}

/** Khung 05: số đỏ = hồ sơ đang mở (chưa đóng) của dự án đang chọn; '' = «Tất cả dự án». 0 → giao diện ẩn số. */
export const huyHieu = (open: readonly HoSo[], project: string) => open.filter(x => !x.closedAt && (!project || x.projectId === project)).length
