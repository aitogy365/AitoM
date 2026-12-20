// GD-v3 1.x (hồ sơ giao diện v3 – 1.1, 1.2, khung 01–16): logic thuần của khung ứng dụng – kiểm thử được, không phụ thuộc giao diện.

/** Hình nhãn trạng thái (hồ sơ 1.1 «luôn kèm nhãn và biểu tượng, không chỉ màu»): ▲ tam giác cấp cảnh báo · ● chấm không vượt ·
 *  vòng nét đứt mất dữ liệu · viền nét đứt chưa cấu hình ngưỡng · nền xanh chờ gán cảm biến. */
export type HinhTT = 'do' | 'cam' | 'vang' | 'khong-vuot' | 'mat-du-lieu' | 'chua-nguong' | 'cho-gan' | 'chua-co'

/** Trạng thái dự án (máy chủ – ProjectStatus) hoặc cấp cảnh báo (RED/ORANGE/YELLOW) → hình nhãn. */
export function hinhTrangThai(status: string, level?: string | null): HinhTT {
  if (status === 'ALARM' || status === 'RED' || status === 'ORANGE' || status === 'YELLOW') {
    const lv = status === 'ALARM' ? level : status
    return lv === 'YELLOW' ? 'vang' : lv === 'ORANGE' ? 'cam' : 'do'
  }
  switch (status) {
    case 'OFFLINE': case 'STALE': return 'mat-du-lieu'
    case 'NOT_CONFIGURED': return 'chua-nguong'
    case 'AWAITING_ASSIGNMENT': return 'cho-gan'
    case 'NORMAL': return 'khong-vuot'
    default: return 'chua-co'
  }
}

/** Bỏ dấu tiếng Việt + chữ thường – tìm dự án theo tên/mã gõ không dấu («thac bac» ⇒ «Đập Thác Bạc»). */
export const boDau = (s: string) => s.normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/đ/g, 'd').replace(/Đ/g, 'D').toLowerCase()

/** Khung 01: lọc danh sách dự án theo tên hoặc mã (không phân biệt dấu / hoa thường). */
export function locDuAn<T extends { name: string; code: string }>(rows: readonly T[], q: string): T[] {
  const k = boDau(q.trim())
  return k ? rows.filter(p => boDau(p.name).includes(k) || boDau(p.code).includes(k)) : [...rows]
}

/** «07:27 (UTC+7)» – giờ theo múi giờ (mặc định Asia/Ho_Chi_Minh) + nhãn độ lệch. */
export function gioMuiGio(at: Date, tz?: string | null): string {
  const zone = tz || 'Asia/Ho_Chi_Minh'
  let hm: string
  try { hm = new Intl.DateTimeFormat('en-GB', { timeZone: zone, hour: '2-digit', minute: '2-digit', hour12: false }).format(at) } catch { hm = at.toTimeString().slice(0, 5) }
  let off = 'UTC+7'
  try {
    const p = new Intl.DateTimeFormat('en-US', { timeZone: zone, timeZoneName: 'shortOffset' }).formatToParts(at).find(x => x.type === 'timeZoneName')?.value ?? 'GMT+7'
    off = p === 'GMT' ? 'UTC+0' : p.replace('GMT', 'UTC')
  } catch { /* giữ UTC+7 */ }
  return `${hm} (${off})`
}

/** Khung 13: chuông lọc theo dự án đang chọn – '' («Tất cả dự án») = mọi dự án. Chỉ hồ sơ chưa xem, chưa đóng. */
export function chuaXem<T extends { projectId: string; read: boolean; closedAt: string | null }>(rows: readonly T[], project: string): T[] {
  return rows.filter(a => !a.read && !a.closedAt && (!project || a.projectId === project))
}

/** Đầu trang: «Nhóm › Dự án [› Menu]» + tiêu đề. Có thẻ con → tiêu đề = tên thẻ con, đường dẫn thêm tên menu. */
export function dauTrang(group: string, project: string | null, menu: string, sub?: string | null): { crumbs: string[]; title: string } {
  const base = [group, ...(project ? [project] : [])]
  return sub ? { crumbs: [...base, menu], title: sub } : { crumbs: base, title: menu }
}

/** Tổng quan 2.1 – dòng thiết bị trên thẻ dự án: «1 gateway USR-M100 · trực tuyến», «1 máy thu thập · chu kỳ 1 giờ», bỏ số 0. */
export interface ThietBiDA { gateways: number; gatewaysOffline: number; collectors: number; collectorsOffline: number; gatewayModels?: string[]; intervalSeconds: number | null }
export function chuKy(sec: number | null | undefined, en: boolean): string | null {
  if (!sec || sec <= 0) return null
  if (sec % 3600 === 0) { const h = sec / 3600; return en ? `${h} h` : `${h} giờ` }
  if (sec % 60 === 0) { const m = sec / 60; return en ? `${m} min` : `${m} phút` }
  return en ? `${sec} s` : `${sec} giây`
}
export function dongThietBi(p: ThietBiDA, en: boolean): { text: string; off: boolean }[] {
  const out: { text: string; off: boolean }[] = []
  if (p.gateways > 0) {
    const model = p.gatewayModels?.length === 1 ? ` ${p.gatewayModels[0]}` : ''
    const off = p.gatewaysOffline > 0
    const state = off ? (p.gatewaysOffline === p.gateways ? (en ? 'offline' : 'mất kết nối') : (en ? `${p.gateways - p.gatewaysOffline}/${p.gateways} online` : `${p.gateways - p.gatewaysOffline}/${p.gateways} trực tuyến`)) : (en ? 'online' : 'trực tuyến')
    out.push({ text: `${p.gateways} gateway${model} · ${state}`, off })
  }
  if (p.collectors > 0) {
    const off = p.collectorsOffline > 0
    const ck = chuKy(p.intervalSeconds, en)
    const name = en ? (p.collectors === 1 ? 'collector' : 'collectors') : 'máy thu thập'
    const state = off ? (p.collectorsOffline === p.collectors ? (en ? 'offline' : 'mất kết nối') : (en ? `${p.collectors - p.collectorsOffline}/${p.collectors} online` : `${p.collectors - p.collectorsOffline}/${p.collectors} trực tuyến`))
      : ck ? (en ? `interval ${ck}` : `chu kỳ ${ck}`) : (en ? 'online' : 'trực tuyến')
    out.push({ text: `${p.collectors} ${name} · ${state}`, off })
  }
  return out
}

/** Thẻ dự án: «Lần đo cuối 27 phút» (trong ngày) hoặc «Lần đo cuối 27/11» (từ 1 ngày) – theo múi giờ dự án. */
export function lanDoCuoi(lastIso: string | null, now: number, tz: string | null | undefined, en: boolean): string {
  if (!lastIso) return en ? 'no data yet' : 'chưa có số'
  const t = new Date(lastIso).getTime()
  const m = Math.max(0, Math.floor((now - t) / 60000))
  if (m < 1) return en ? 'just now' : 'vừa xong'
  if (m < 60) return en ? `${m} min` : `${m} phút`
  if (m < 1440) { const h = Math.floor(m / 60); return en ? `${h} h` : `${h} giờ` }
  try { return new Intl.DateTimeFormat('en-GB', { timeZone: tz || 'Asia/Ho_Chi_Minh', day: '2-digit', month: '2-digit' }).format(new Date(t)) } catch { return new Date(t).toLocaleDateString() }
}
