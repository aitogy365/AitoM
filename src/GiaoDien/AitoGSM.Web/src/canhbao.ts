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

// ------------------------------------------------------------------ GD-v3 4.1 – Đang vượt / Lịch sử / ngăn Hồ sơ cảnh báo
/** «14/11 10:00» theo múi giờ dự án (ngày/tháng giờ:phút, 24 giờ). */
export function ngayGio(iso: string | null | undefined, tz: string | null | undefined): string {
  const t = ms(iso)
  if (!Number.isFinite(t)) return '—'
  const p = Object.fromEntries(new Intl.DateTimeFormat('en-GB', { timeZone: tz || 'Asia/Ho_Chi_Minh', day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit', hourCycle: 'h23' })
    .formatToParts(new Date(t)).map(x => [x.type, x.value]))
  return `${p.day}/${p.month} ${p.hour}:${p.minute}`
}

/** Thời lượng theo phút: «30 phút» · «4 giờ» · «24 giờ» · «1 giờ 30 phút» · «2 ngày» (hồ sơ 4.1 «Thời hạn cấp Đỏ 30 phút»). */
export function thoiLuong(min: number | null | undefined): string {
  if (min == null || !Number.isFinite(min) || min <= 0) return '—'
  const m = Math.round(min)
  if (m < 60) return tx('{a} phút', { a: m })
  if (m % 1440 === 0 && m > 1440) return tx('{a} ngày', { a: m / 1440 })
  return m % 60 === 0 ? tx('{a} giờ', { a: m / 60 }) : tx('{a} giờ {b} phút', { a: Math.floor(m / 60), b: m % 60 })
}

/** Khoảng đã quá hạn, làm tròn xuống: «31 ngày» · «1 giờ 27 phút». */
function quaBaoLau(due: number, now: number): string {
  const total = Math.floor((now - due) / 60000)
  const days = Math.floor(total / 1440)
  return days >= 1 ? tx('{a} ngày', { a: days }) : tx('{a} giờ {b} phút', { a: Math.floor(total % 1440 / 60), b: total % 60 })
}

export interface XuLy { text: string; tone: '' | 'err' | 'ok' | 'muted' }
/** Cột «Xử lý» (4.1): «Quá hạn 31 ngày · bậc 3» (đỏ) · «Chưa tiếp nhận · còn 1 giờ 33 phút» · «Đã tiếp nhận» · «Đã đóng». */
export function chuXuLy(a: HoSo & { tier?: number }, now: number): XuLy {
  if (a.closedAt) return { text: tx('Đã đóng'), tone: 'muted' }
  if (!a.awaitingAck) return { text: tx('Đã tiếp nhận'), tone: 'ok' }
  const d = ms(a.ackDueAt)
  if (!Number.isFinite(d)) return { text: tx('Chưa tiếp nhận'), tone: 'err' }
  if (d < now) return { text: tx('Quá hạn {a} · bậc {b}', { a: quaBaoLau(d, now), b: Math.max(2, a.tier ?? 2) }), tone: 'err' }
  return { text: `${tx('Chưa tiếp nhận')} · ${conLai(a.ackDueAt, now)}`, tone: '' }
}

const LV_TEN: Record<string, 'Vàng' | 'Cam' | 'Đỏ'> = { YELLOW: 'Vàng', ORANGE: 'Cam', RED: 'Đỏ' }
export const tenMuc = (code: string | null | undefined): string => code && LV_TEN[code] ? tx(LV_TEN[code]) : code ?? ''
const KENH: Record<string, 'trong ứng dụng' | 'email' | 'Telegram' | 'gọi điện' | 'SMS'> = { IN_APP: 'trong ứng dụng', EMAIL: 'email', TELEGRAM: 'Telegram', CALL: 'gọi điện', SMS: 'SMS' }
export const tenKenh = (c: string): string => KENH[c] ? tx(KENH[c]) : c
export interface BacNhan { tier: number; recipients: string | null; channels: string[] }
/** «Kỹ sư trực ca · Telegram, email» – chưa khai báo người nhận thì ghi rõ. */
export function nguoiNhan(t: BacNhan | undefined): string {
  const ch = (t?.channels ?? []).map(tenKenh).join(', ')
  const who = t?.recipients?.trim() || tx('Chưa khai báo người nhận')
  return ch ? `${who} · ${ch}` : who
}

export interface MocDienBien { at: number; title: string; sub: string; tone: 'red' | 'orange' | 'yellow' | 'blue' | 'green' | 'grey' }
export interface DienBienVao {
  transitions: readonly { seq: number; fromLevel: string | null; toLevel: string | null; changedAt: string; value: number | null; limit: number | null }[]
  levelSince: string | null; ackDueAt: string | null; ackedAt: string | null; ackedBy: string | null; closedAt: string | null; closeResult: string | null
  fieldChecks: readonly { checkedAt: string; handheldValue: number | null; note: string; createdBy: string | null }[]
  escalation: { tiers: readonly BacNhan[]; repeatHours: number; repeatMax: number } | null
  /** định dạng giá trị kèm đơn vị, vd «341,2 kPa» */ fmt: (v: number | null) => string
}
const TONE: Record<string, MocDienBien['tone']> = { RED: 'red', ORANGE: 'orange', YELLOW: 'yellow' }
const GIO = 3600000
const THU_TU = ['YELLOW', 'ORANGE', 'RED']

/**
 * Diễn biến hồ sơ (4.1) dạng dòng thời gian: Mở cảnh báo «giá trị > ngưỡng» · Báo bậc 1 (người nhận · kênh) · Quá hạn → bậc 2 · Bậc 3 (nhắc lại mỗi 24 giờ,
 * tối đa 7 lần) · vượt lặp lại / lên – hạ cấp / hết vượt · kiểm tra hiện trường · tiếp nhận · đóng. Bậc chỉ hiện khi đã tới mốc và chưa tiếp nhận trước mốc.
 */
export function dienBien(x: DienBienVao, now: number): MocDienBien[] {
  const out: (MocDienBien & { k: number })[] = []
  let opened = false
  for (const t of [...x.transitions].sort((a, b) => a.seq - b.seq)) {
    const at = ms(t.changedAt)
    const cmp = t.value != null && t.limit != null ? `${x.fmt(t.value)} ${t.value >= t.limit ? '>' : '<'} ${x.fmt(t.limit)}` : x.fmt(t.value)
    if (t.toLevel && !t.fromLevel) {
      out.push({ at, k: 0, title: opened ? tx('Vượt lặp lại · {a}', { a: tenMuc(t.toLevel) }) : tx('Mở cảnh báo {a}', { a: tenMuc(t.toLevel) }), sub: cmp, tone: TONE[t.toLevel] ?? 'red' })
      opened = true
    } else if (t.toLevel && t.fromLevel) {
      const up = THU_TU.indexOf(t.toLevel) > THU_TU.indexOf(t.fromLevel)
      out.push({ at, k: 0, title: up ? tx('Lên cấp {a}', { a: tenMuc(t.toLevel) }) : tx('Hạ cấp {a}', { a: tenMuc(t.toLevel) }), sub: cmp, tone: TONE[t.toLevel] ?? 'red' })
    } else out.push({ at, k: 0, title: tx('Hết vượt – dưới ngưỡng hồi phục'), sub: x.fmt(t.value), tone: 'green' })
  }
  const since = ms(x.levelSince), due = ms(x.ackDueAt), acked = ms(x.ackedAt)
  const tier = (n: number) => x.escalation?.tiers.find(t => t.tier === n)
  const before = (mark: number) => !Number.isFinite(acked) || acked > mark
  if (Number.isFinite(since)) out.push({ at: since, k: 1, title: tx('Báo bậc 1'), sub: nguoiNhan(tier(1)), tone: 'blue' })
  if (Number.isFinite(due) && now >= due && before(due)) out.push({ at: due, k: 1, title: tx('Quá hạn → bậc 2'), sub: nguoiNhan(tier(2)), tone: 'orange' })
  if (Number.isFinite(due) && now >= due + GIO && before(due + GIO)) {
    const r = x.escalation ?? { repeatHours: 24, repeatMax: 7 }
    out.push({ at: due + GIO, k: 1, title: tx('Bậc 3'), sub: `${nguoiNhan(tier(3))} · ${tx('nhắc lại mỗi {a} giờ, tối đa {b} lần', { a: r.repeatHours, b: r.repeatMax })}`, tone: 'red' })
  }
  for (const f of x.fieldChecks)
    out.push({ at: ms(f.checkedAt), k: 2, title: tx('Ghi kiểm tra hiện trường'), sub: [f.handheldValue != null ? tx('số đọc cầm tay {a}', { a: x.fmt(f.handheldValue) }) : '', f.note, f.createdBy ?? ''].filter(Boolean).join(' · '), tone: 'grey' })
  if (Number.isFinite(acked)) out.push({ at: acked, k: 3, title: tx('Tiếp nhận'), sub: x.ackedBy ?? '', tone: 'green' })
  if (x.closedAt) out.push({ at: ms(x.closedAt), k: 4, title: tx('Đóng hồ sơ'), sub: x.closeResult ?? '', tone: 'grey' })
  return out.filter(o => Number.isFinite(o.at)).sort((a, b) => a.at - b.at || a.k - b.k).map(o => ({ at: o.at, title: o.title, sub: o.sub, tone: o.tone }))
}

/** Lịch sử (4.1 – 18): lọc hồ sơ đã đóng theo ngày (khoảng giao với thời gian hồ sơ mở), cảm biến, mức. */
export function locLichSu<T extends HoSo & { measurementId: string; openedAt: string }>(rows: readonly T[], f: { from?: number | null; to?: number | null; sensor?: string; level?: string }): T[] {
  return rows.filter(x => (!f.sensor || x.measurementId === f.sensor) && (!f.level || x.level === f.level)
    && (f.from == null || (ms(x.closedAt) || Infinity) >= f.from) && (f.to == null || ms(x.openedAt) <= f.to))
}
