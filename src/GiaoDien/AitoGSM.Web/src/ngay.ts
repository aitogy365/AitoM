// Bộ đọc ngày dùng chung cho các bảng nhập (Tools, dự báo…) – 30/11/2026.
// Hiểu: số hoặc TÊN tháng (Sep, September, thg 9, tháng 9, T9), năm 2 hoặc 4 chữ số, giờ (24 h hoặc AM/PM), ISO, số ngày Excel.
// "Tự nhận": thử mọi thứ tự trên CẢ CỘT, chọn kiểu đọc được nhiều ô nhất; hòa → kiểu cho chuỗi thời gian tăng dần; vẫn hòa → ngày/tháng/năm (Việt Nam) và báo "có thể nhầm" để người dùng tự chọn.

export type DateOrder = 'dmy' | 'mdy' | 'ymd' | 'serial'
export type DateMode = 'auto' | DateOrder
export type DateParts = { y: number; mo: number; d: number; h: number; mi: number; s: number }

const MONTHS: Record<string, number> = {
  jan: 1, january: 1, feb: 2, february: 2, mar: 3, march: 3, apr: 4, april: 4, may: 5, jun: 6, june: 6, jul: 7, july: 7, aug: 8, august: 8,
  sep: 9, sept: 9, september: 9, oct: 10, october: 10, nov: 11, november: 11, dec: 12, december: 12,
}

/** Năm 2 chữ số: ≤ năm hiện tại + 10 → 20xx, còn lại 19xx (11 → 2011, 98 → 1998). */
export function fullYear(y: number, raw: string): number {
  if (raw.length > 2) return y
  const cut = (new Date().getFullYear() % 100) + 10
  return y <= cut ? 2000 + y : 1900 + y
}

type Tok = { v: number; raw: string; name: boolean }

/** Tách phần ngày thành 3 thành phần; tên tháng đánh dấu name = true. */
function tokens(datePart: string): Tok[] | null {
  let t = datePart.toLowerCase().normalize('NFC')
    .replace(/(tháng|thang|thg)\s*(\d{1,2})/g, ' m$2 ') // tháng 9 / thg 9
    .replace(/(^|[\s/.,-])t(\d{1,2})(?=[\s/.,-]|$)/g, '$1 m$2 ') // T9
  t = t.replace(/[,]/g, ' ').trim()
  const parts = t.split(/[\s/.\-_]+/).filter(Boolean)
  if (parts.length !== 3) return null
  const out: Tok[] = []
  for (const p of parts) {
    if (/^m\d{1,2}$/.test(p)) { out.push({ v: +p.slice(1), raw: p, name: true }); continue }
    if (/^\d{1,4}$/.test(p)) { out.push({ v: +p, raw: p, name: false }); continue }
    const k = p.replace(/\.$/, '')
    if (MONTHS[k]) { out.push({ v: MONTHS[k], raw: p, name: true }); continue }
    return null
  }
  return out.filter(x => x.name).length > 1 ? null : out
}

function valid(y: number, mo: number, d: number): boolean {
  if (y < 1800 || y > 2200 || mo < 1 || mo > 12 || d < 1) return false
  const dt = new Date(Date.UTC(y, mo - 1, d))
  return dt.getUTCMonth() === mo - 1 && dt.getUTCDate() === d
}

/** Tách phần giờ "hh:mm[:ss] [am|pm|sa|ch]" ở cuối; trả phần ngày còn lại. */
function splitTime(s: string): { date: string; h: number; mi: number; sec: number } | null {
  const m = /[\sT](\d{1,2}):(\d{2})(?::(\d{2})(?:[.,]\d+)?)?\s*(am|pm|sa|ch|a\.m\.|p\.m\.)?\s*(z|[+-]\d{2}:?\d{2})?$/i.exec(s)
  if (!m) return { date: s, h: 0, mi: 0, sec: 0 }
  let h = +m[1]; const ap = (m[4] ?? '').toLowerCase()
  if (ap) { if (h < 1 || h > 12) return null; if (ap.startsWith('p') || ap === 'ch') h = h % 12 + 12; else h = h % 12 }
  if (h > 23 || +m[2] > 59 || +(m[3] ?? 0) > 59) return null
  return { date: s.slice(0, m.index).trim(), h, mi: +m[2], sec: +(m[3] ?? 0) }
}

/** Số ngày Excel (hệ 1900; 25569 = 01/01/1970), có thể kèm phần giờ thập phân. */
function fromSerial(s: string): DateParts | null {
  if (!/^\d{4,6}([.,]\d+)?$/.test(s)) return null
  const n = Number(s.replace(',', '.')); if (n < 1 || n > 150000) return null
  const ms = Math.round((n - 25569) * 86400000); const d = new Date(ms)
  return { y: d.getUTCFullYear(), mo: d.getUTCMonth() + 1, d: d.getUTCDate(), h: d.getUTCHours(), mi: d.getUTCMinutes(), s: d.getUTCSeconds() }
}

/** Đọc một ô theo thứ tự cho trước; null nếu không hợp lệ. Tên tháng luôn được hiểu là tháng, bất kể thứ tự. */
export function parseWith(cell: string, order: DateOrder): DateParts | null {
  const raw = (cell ?? '').trim(); if (!raw) return null
  if (order === 'serial') return fromSerial(raw)
  const tm = splitTime(raw); if (!tm) return null
  const tk = tokens(tm.date); if (!tk) return null
  let y: Tok, mo: Tok, d: Tok
  const ni = tk.findIndex(x => x.name)
  if (tk[0].raw.length === 4 && !tk[0].name) { y = tk[0]; [mo, d] = ni === 2 ? [tk[2], tk[1]] : [tk[1], tk[2]] } // yyyy-mm-dd luôn rõ
  else if (ni >= 0) { // có tên tháng: hai số còn lại là ngày + năm
    mo = tk[ni]; const rest = tk.filter((_, i) => i !== ni)
    if (order === 'ymd') [y, d] = rest; else [d, y] = rest
    if (d.raw.length === 4) [d, y] = [y, d]
  } else if (order === 'dmy') [d, mo, y] = tk
  else if (order === 'mdy') [mo, d, y] = tk
  else [y, mo, d] = tk
  if (y.raw.length === 3 || y.raw.length > 4 || d.raw.length > 2 || (!mo.name && mo.raw.length > 2)) return null
  const yy = fullYear(y.v, y.raw)
  return valid(yy, mo.v, d.v) ? { y: yy, mo: mo.v, d: d.v, h: tm.h, mi: tm.mi, s: tm.sec } : null
}

const ORDERS: DateOrder[] = ['dmy', 'mdy', 'ymd', 'serial']

export type Detected = { order: DateOrder; ambiguous: boolean; ok: number; total: number }

/** Chọn thứ tự cho cả cột: đọc được nhiều ô nhất → chuỗi tăng dần nhiều nhất → ngày/tháng/năm. */
export function detect(cells: string[]): Detected {
  const vals = cells.map(c => (c ?? '').trim()).filter(Boolean)
  if (vals.length === 0) return { order: 'dmy', ambiguous: false, ok: 0, total: 0 }
  const score = ORDERS.map(o => {
    const ps = vals.map(v => parseWith(v, o)); const ok = ps.filter(Boolean).length
    let mono = 0; let prev: number | null = null
    for (const p of ps) { if (!p) continue; const t = Date.UTC(p.y, p.mo - 1, p.d, p.h, p.mi, p.s); if (prev != null && t >= prev) mono++; prev = t }
    return { o, ok, mono }
  })
  const best = Math.max(...score.map(s => s.ok))
  const top = score.filter(s => s.ok === best)
  const bestMono = Math.max(...top.map(s => s.mono))
  const top2 = top.filter(s => s.mono === bestMono)
  const chosen = top2.find(s => s.o === 'dmy') ?? top2[0]
  // nhầm được: còn thứ tự khác đọc được cùng số ô và cho kết quả KHÁC
  const ambiguous = best > 0 && top2.length > 1 && top2.some(s => s.o !== chosen.o && vals.some(v => key(parseWith(v, s.o)) !== key(parseWith(v, chosen.o))))
  return { order: chosen.o, ambiguous, ok: best, total: vals.length }
}
const key = (p: DateParts | null) => p ? `${p.y}-${p.mo}-${p.d}-${p.h}-${p.mi}` : ''

/** Thứ tự dùng thật: chế độ người dùng chọn, hoặc tự nhận trên cột. */
export function resolveOrder(mode: DateMode, cells: string[]): Detected {
  if (mode !== 'auto') {
    const vals = cells.map(c => (c ?? '').trim()).filter(Boolean)
    return { order: mode, ambiguous: false, ok: vals.filter(v => parseWith(v, mode)).length, total: vals.length }
  }
  return detect(cells)
}

const p2 = (n: number) => String(n).padStart(2, '0')
/** yyyy-mm-dd (bỏ giờ). */
export const isoDay = (p: DateParts) => `${p.y}-${p2(p.mo)}-${p2(p.d)}`
/** ISO đầy đủ theo giờ Việt Nam. */
export const isoVn = (p: DateParts) => `${isoDay(p)}T${p2(p.h)}:${p2(p.mi)}:${p2(p.s)}+07:00`
/** Hiển thị dd/mm/yyyy[ hh:mm]. */
export const showVn = (p: DateParts) => `${p2(p.d)}/${p2(p.mo)}/${p.y}${p.h || p.mi ? ` ${p2(p.h)}:${p2(p.mi)}` : ''}`
