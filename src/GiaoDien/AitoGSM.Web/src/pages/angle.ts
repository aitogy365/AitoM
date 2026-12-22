/**
 * Đơn vị góc thông minh cho lưới mặt bằng (chủ dự án 28/11/2026). Hàm thuần, không phụ thuộc giao diện.
 * Nhận các cách ghi góc thường gặp ở Việt Nam:
 *  - dpg  : "đpg" viết liền kiểu HHMaps / sổ đo – DDDMMSS.ss (515207.17 = 51°52′07,17″; 030814 = 3°08′14″)
 *  - dmmss: kiểu máy tính bỏ túi D.MMSSss (51.520717 = 51°52′07,17″)
 *  - dms  : độ phút giây tách rời – 51°52′07.17″ · 51 52 07.17 · 51-52-07.17 · 51:52:07.17 · 51d52m07.17s
 *  - deg  : độ thập phân (51.868658)
 *  - gon  : grad/gon (57.6318)
 * Tự nhận đơn vị theo cả cột (không theo từng ô) để tránh hiểu lẫn, kèm lý do; người dùng có thể ép đơn vị.
 */
export type AngUnit = 'dpg' | 'dmmss' | 'dms' | 'deg' | 'gon'
export type AngMode = 'auto' | AngUnit

export interface AngParse { deg: number; err?: 'empty' | 'format' | 'min' | 'sec' | 'range' }

const SEP_DMS = /^\s*([+-]?\d+(?:[.,]\d+)?)\s*(?:°|º|d|\s|-|:)\s*(\d+(?:[.,]\d+)?)\s*(?:['′’m]|\s|-|:)?\s*(?:(\d+(?:[.,]\d+)?)\s*(?:["″”s]|'')?)?\s*$/i
const NUM = /^\s*[+-]?(\d+)(?:[.,](\d*))?\s*$/

const num = (s: string) => Number(s.replace(',', '.'))

/** Đọc một góc theo đơn vị đã biết → độ thập phân. Kiểm tra phút, giây < 60 và góc trong [0, 360). */
export function parseAngle(raw: string, unit: AngUnit): AngParse {
  const s = (raw ?? '').replace(/[−‒–—]/g, '-').replace(/[  ]/g, ' ').trim()
  if (s === '') return { deg: NaN, err: 'empty' }
  let d: number, m = 0, sec = 0
  if (unit === 'dms') {
    const x = SEP_DMS.exec(s)
    if (!x) { const n = NUM.exec(s); if (!n) return { deg: NaN, err: 'format' }; d = num(s); return check(d, 0, 0) }
    d = num(x[1]); m = num(x[2]); sec = x[3] ? num(x[3]) : 0
    return check(d, m, sec)
  }
  const n = NUM.exec(s)
  if (!n) return { deg: NaN, err: 'format' }
  const v = num(s)
  if (unit === 'deg') return v < 0 || v >= 360 ? { deg: v, err: 'range' } : { deg: v }
  if (unit === 'gon') return v < 0 || v >= 400 ? { deg: v * 0.9, err: 'range' } : { deg: v * 0.9 }
  if (unit === 'dpg') {
    const ip = n[1], fp = n[2] ?? ''
    const iv = Number(ip)
    d = Math.floor(iv / 10000); m = Math.floor((iv % 10000) / 100); sec = (iv % 100) + (fp ? Number('0.' + fp) : 0)
    return check(d, m, sec)
  }
  // dmmss: D.MMSSss
  const ip = n[1], fp = (n[2] ?? '').padEnd(4, '0')
  d = Number(ip); m = Number(fp.slice(0, 2)); sec = Number(fp.slice(2, 4) + (fp.length > 4 ? '.' + fp.slice(4) : ''))
  return check(d, m, sec)
}

function check(d: number, m: number, s: number): AngParse {
  if (![d, m, s].every(Number.isFinite)) return { deg: NaN, err: 'format' }
  if (m >= 60) return { deg: NaN, err: 'min' }
  if (s >= 60) return { deg: NaN, err: 'sec' }
  const v = Math.abs(d) + m / 60 + s / 3600
  const deg = d < 0 ? -v : v
  return deg < 0 || deg >= 360 ? { deg, err: 'range' } : { deg }
}

export interface AngDetect { unit: AngUnit; sure: boolean; why: 'symbols' | 'packed' | 'calc' | 'gon' | 'decimal' | 'none' }

/**
 * Tự nhận đơn vị của một cột góc. Thứ tự: có ký hiệu/khoảng trắng → dms; phần nguyên ≥ 5 chữ số (hoặc có số 0 đứng đầu) và phút, giây hợp lệ → dpg;
 * mọi giá trị đọc được kiểu D.MMSS (phần lẻ ≥ 4 chữ số, phút, giây < 60) → dmmss; có giá trị trong [360, 400) → gon; còn lại → độ thập phân.
 * sure = false khi chỉ có ít giá trị hoặc nhiều cách hiểu cùng hợp lệ – giao diện BẮT người dùng chọn đơn vị trước khi bình sai (TL-17, xem needsUnitPick).
 * TL-17: số thập phân thường luôn chưa chắc (cột gon toàn giá trị < 360, vd. 57.6318 gon, không phân biệt được với độ thập phân);
 * D.MMSS chỉ chắc khi ≥ 8 giá trị (cột gon/độ ngẫu nhiên có "phút, giây" < 60 ở cả 8 giá trị: xác suất ≈ 0,36⁸ < 0,03 %).
 */
export function detectAngleUnit(values: string[]): AngDetect {
  const v = values.map(x => (x ?? '').replace(/[  ]/g, ' ').trim()).filter(x => x !== '')
  if (v.length === 0) return { unit: 'dpg', sure: false, why: 'none' }
  const symbolic = v.filter(x => /[°º'′"″:dm]|\d\s+\d|\d-\d/i.test(x))
  if (symbolic.length >= Math.ceil(v.length * 0.5)) return { unit: 'dms', sure: true, why: 'symbols' }
  const nums = v.filter(x => NUM.test(x))
  if (nums.length === 0) return { unit: 'dms', sure: false, why: 'none' }
  const intLen = nums.map(x => NUM.exec(x)![1].length)
  const lead0 = nums.some(x => /^\s*0\d{3,}/.test(x))
  // đa số hợp lệ (≥ 90 %, cho phép 1 ô gõ sai) – một ô sai không làm đổi đơn vị cả cột, ô đó được báo lỗi riêng
  const okAll = (u: AngUnit) => { const ok = nums.filter(x => !parseAngle(x, u).err).length; return nums.length < 3 ? ok === nums.length : ok >= Math.max(nums.length - 1, Math.ceil(nums.length * 0.9)) }
  const longShare = intLen.filter(l => l >= 5).length / nums.length
  if ((longShare >= 0.6 || lead0) && okAll('dpg')) return { unit: 'dpg', sure: nums.length >= 3 || longShare === 1, why: 'packed' }
  const fracLen = nums.map(x => (NUM.exec(x)![2] ?? '').length)
  const vals = nums.map(num).sort((p, q) => p - q); const maxVal = vals[Math.max(0, vals.length - 1 - Math.floor(vals.length * 0.1))] // bỏ 10 % lớn nhất (ô gõ sai)
  if (maxVal < 360 && fracLen.filter(l => l >= 4).length >= Math.ceil(nums.length * 0.6) && okAll('dmmss'))
    return { unit: 'dmmss', sure: nums.length >= 8, why: 'calc' }
  if (maxVal >= 360 && maxVal < 400 && okAll('gon')) return { unit: 'gon', sure: false, why: 'gon' }
  if (maxVal >= 360 && okAll('dpg')) return { unit: 'dpg', sure: false, why: 'packed' }
  return { unit: 'deg', sure: false, why: 'decimal' }
}

/** TL-17: đang để "Tự động" mà máy chưa chắc đơn vị (có số liệu) → phải chọn đơn vị rõ ràng trước khi bình sai. */
export function needsUnitPick(mode: AngMode, det: AngDetect): boolean {
  return mode === 'auto' && det.why !== 'none' && !det.sure
}

/** Góc ra chuỗi 51°52′07.17″. */
export function fmtDms(deg: number, dec = 2): string {
  if (!Number.isFinite(deg)) return '—'
  const unit = Math.pow(10, dec)
  const tot = Math.round(Math.abs(deg) * 3600 * unit) / unit
  const d = Math.floor(tot / 3600 + 1e-12); const rem = tot - d * 3600; const m = Math.floor(rem / 60 + 1e-12); const s = Math.max(0, rem - m * 60)
  return `${deg < 0 ? '-' : ''}${d % 360}°${String(m).padStart(2, '0')}′${s.toFixed(dec).padStart(dec ? dec + 3 : 2, '0')}″`
}
/** Góc ra kiểu báo cáo HHMaps "171 14 52.61". */
export function fmtDmsSp(deg: number, dec = 2): string { return fmtDms(deg, dec).replace('°', ' ').replace('′', ' ').replace('″', '') }

/** Tách 3 ô "51" "52" "07.17" bị khoảng trắng chia (dán từ văn bản) thành một ô góc. */
export function looksDmsTriple(a: string, b: string, c: string): boolean {
  const d = Number(a), m = Number(b), s = Number((c ?? '').replace(',', '.'))
  return /^\d{1,3}$/.test(a ?? '') && /^\d{1,2}$/.test(b ?? '') && /^\d{1,2}([.,]\d+)?$/.test(c ?? '') && d < 360 && m < 60 && s < 60
}
