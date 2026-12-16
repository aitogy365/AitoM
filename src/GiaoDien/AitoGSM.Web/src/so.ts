import { txLang } from './lang/tx'
// Định dạng số đo thống nhất toàn hệ thống (chủ dự án 25/11): giá trị kỹ thuật và giá trị đo luôn 3 chữ số sau dấu phẩy.
// Không dùng cho tọa độ, khoảng cách, diện tích, phần trăm, số đếm.

/** Giá trị hiển thị: 3 chữ số thập phân theo ngôn ngữ giao diện (vd. 4,003 · 350,000); null → "—". */
export const so3 = (v: number | null | undefined): string =>
  v == null || !Number.isFinite(v) ? '—' : v.toLocaleString(soLocale(), { minimumFractionDigits: 3, maximumFractionDigits: 3 })

/** Giá trị cho tệp CSV (máy đọc): dấu chấm thập phân, 3 chữ số, không phân tách hàng nghìn. */
export const so3Csv = (v: number | null | undefined): string => v == null || !Number.isFinite(v) ? '' : v.toFixed(3)


/** Ngôn ngữ định dạng số theo NGÔN NGỮ GIAO DIỆN (không theo trình duyệt) – C1/D6: "362,3" (vi) · "362.3" (en). */
export const soLocale = (): string => txLang() === 'en' ? 'en-US' : 'vi-VN'

/** Độ phân giải hiển thị theo đơn vị (hồ sơ giao diện 1.1): kPa 0,1 · m 0,01 · mm 0,01 · L/s 0,01 · Hz 0,1 · °C 0,01. Đơn vị khác: 3 số lẻ. */
const RES: Record<string, number> = { kPa: 1, MPa: 3, m: 2, mm: 2, cm: 2, 'L/s': 2, 'l/s': 2, 'm3/s': 3, 'm³/s': 3, Hz: 1, '°C': 2, digit: 1, 'µε': 1, 'με': 1, '%': 1 }
export const soLe = (unit: string | null | undefined): number => unit != null && unit in RES ? RES[unit] : 3

/** Giá trị đo theo độ phân giải của đơn vị và ngôn ngữ giao diện; null → "—". Giá trị gốc trong CSDL không đổi. */
export const soDo = (v: number | null | undefined, unit?: string | null): string => {
  if (v == null || !Number.isFinite(v)) return '—'
  const d = soLe(unit)
  return v.toLocaleString(soLocale(), { minimumFractionDigits: d, maximumFractionDigits: d })
}

/** C8 (BC 16/12/2026): nhãn múi giờ của dự án để ghi cạnh mọi thời điểm – "(UTC+7)". API trả UTC, giao diện hiển thị theo múi giờ dự án. */
export const tzNhan = (tz: string | null | undefined, at: Date = new Date()): string => {
  try {
    const p = new Intl.DateTimeFormat('en-US', { timeZone: tz || 'Asia/Ho_Chi_Minh', timeZoneName: 'shortOffset' }).formatToParts(at).find(x => x.type === 'timeZoneName')?.value ?? 'GMT+7'
    return `(${p.replace('GMT', 'UTC') === 'UTC' ? 'UTC+0' : p.replace('GMT', 'UTC')})`
  } catch { return '(UTC+7)' }
}
