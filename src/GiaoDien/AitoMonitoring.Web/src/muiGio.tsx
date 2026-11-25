import { tx } from './lang/tx'

/** Múi giờ thường gặp ở các dự án/thiết bị (đặt lên đầu ô chọn). Mã IANA – máy chủ kiểm lại bằng TimeZoneInfo. */
const COMMON = [
  'Asia/Ho_Chi_Minh', 'Asia/Bangkok', 'Asia/Jakarta', 'Asia/Vientiane', 'Asia/Phnom_Penh', 'Asia/Yangon',
  'Asia/Shanghai', 'Asia/Hong_Kong', 'Asia/Taipei', 'Asia/Singapore', 'Asia/Kuala_Lumpur', 'Asia/Manila',
  'Asia/Tokyo', 'Asia/Seoul', 'Asia/Kolkata', 'Asia/Dubai', 'Australia/Sydney', 'Europe/London', 'Europe/Paris',
  'Europe/Berlin', 'Europe/Moscow', 'America/New_York', 'America/Chicago', 'America/Los_Angeles', 'Etc/UTC',
]

let all: string[] | null = null
function allZones(): string[] {
  if (all) return all
  let list: string[] = []
  try { list = (Intl as unknown as { supportedValuesOf?: (k: string) => string[] }).supportedValuesOf?.('timeZone') ?? [] } catch { list = [] }
  // Trình duyệt có thể trả tên cũ (Asia/Saigon) – vẫn hợp lệ, nhưng tên chuẩn nằm ở nhóm thường dùng.
  all = [...new Set(list.filter(z => z.includes('/') && !COMMON.includes(z)))].sort()
  return all
}

/** "UTC+07:00" theo thời điểm hiện tại (đã tính giờ mùa hè). */
export function utcOffset(zone: string): string {
  try {
    const p = new Intl.DateTimeFormat('en-US', { timeZone: zone, timeZoneName: 'longOffset' }).formatToParts(new Date()).find(x => x.type === 'timeZoneName')?.value ?? ''
    return p === 'GMT' ? 'UTC+00:00' : p.replace('GMT', 'UTC')
  } catch { return '' }
}

const label = (z: string) => { const o = utcOffset(z); return o ? `(${o}) ${z}` : z }

/** Ô chọn múi giờ: nhóm thường dùng + toàn bộ múi giờ IANA. allowEmpty: thêm lựa chọn "chưa xác minh" (đồng hồ thiết bị). */
export function TimezoneSelect({ value, onChange, allowEmpty, required }: { value: string; onChange: (v: string) => void; allowEmpty?: boolean; required?: boolean }) {
  const rest = allZones()
  const known = value === '' || COMMON.includes(value) || rest.includes(value)
  return <select value={value} required={required} onChange={e => onChange(e.target.value)}>
    {allowEmpty && <option value="">{tx('— Chưa xác minh (để trống) —')}</option>}
    {!known && <option value={value}>{label(value)}</option>}
    <optgroup label={tx('Thường dùng')}>{COMMON.map(z => <option key={z} value={z}>{label(z)}</option>)}</optgroup>
    {rest.length > 0 && <optgroup label={tx('Tất cả múi giờ')}>{rest.map(z => <option key={z} value={z}>{label(z)}</option>)}</optgroup>}
  </select>
}
