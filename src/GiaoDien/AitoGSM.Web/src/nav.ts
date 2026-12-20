import { useEffect, useState } from 'react'

/**
 * Điều hướng giữa các trang – MỘT chỗ dùng chung (rà soát 26/11/2026). Trước đây mỗi trang tự ghi các khóa localStorage riêng
 * (aito.menu07.*, aito.menu03.*) mà trang đích không đọc → bấm "Xem dữ liệu"/"Mở điểm" không mở đúng chỗ.
 * Nay: dự án đang chọn dùng chung qua useSharedProject(); chuyển trang mang tham số trên đường dẫn: #/du-lieu?p=&m=&pt=, #/ban-do?p=&pt=.
 */
export const PROJECT_KEY = 'aito.project'

export function readProject(): string { try { return localStorage.getItem(PROJECT_KEY) ?? '' } catch { return '' } }
export function saveProject(id: string) {
  if (id === readProject()) return
  try { if (id) localStorage.setItem(PROJECT_KEY, id); else localStorage.removeItem(PROJECT_KEY) } catch { /* bỏ qua */ }
  // GD-3 (khung 01): ô chọn dự án ở khung và các trang dùng chung một giá trị – báo cho mọi nơi đang mở
  window.dispatchEvent(new CustomEvent('aito-project', { detail: id }))
}

/** Dự án đang chọn, dùng chung mọi trang (đọc khi mở trang, ghi khi đổi). */
export function useSharedProject(initial?: string | null): [string, (p: string) => void] {
  const [p, setP] = useState(() => initial || readProject())
  useEffect(() => { if (p) saveProject(p) }, [p])
  useEffect(() => {
    const on = (e: Event) => { const id = (e as CustomEvent<string>).detail; if (id) setP(id) }
    window.addEventListener('aito-project', on)
    return () => window.removeEventListener('aito-project', on)
  }, [])
  return [p, setP]
}

/** p = dự án · m = cảm biến (nhiều thì cách bằng dấu phẩy) · pt = điểm · v = khung xem · o = đang mở chi tiết · da = dự án đang thiết lập */
export interface NavParams { p: string | null; m: string | null; pt: string | null; v: string | null; o: string | null; da: string | null
  /** GD-6 (5.1) «Gán ngay»: gateway|cổng|ID|serial của ADL dò thấy */ gan?: string | null }

/** Tham số chuyển trang trên đường dẫn của trang `page` (không sửa gì – gọi được nhiều lần). */
export function readNav(page: string): NavParams | null {
  const [path, q] = currentRoute().split('?')
  if (path !== page || !q) return null
  const s = new URLSearchParams(q)
  return { p: s.get('p'), m: s.get('m'), pt: s.get('pt'), v: s.get('v'), o: s.get('o'), da: s.get('da'), gan: s.get('gan') }
}
/** Đã dùng tham số → bỏ khỏi đường dẫn (không kích hoạt chuyển trang, giữ nguyên bước lịch sử). */
export function clearNav(page: string) {
  if (window.location.hash.includes('?')) navReplace(page)
}

export function routeOf(page: string, params: Record<string, string | null | undefined>) {
  const s = new URLSearchParams()
  for (const [k, v] of Object.entries(params)) if (v) s.set(k, v)
  return page + (s.toString() ? '?' + s.toString() : '')
}

// ------------------------------------------------------------------ lịch sử điều hướng (Sửa lỗi đợt 1, chủ dự án 27/11/2026)
// Mọi màn hình đều nằm trên đường dẫn (#/trang?tham-so) nên nút Back của trình duyệt và nút "← Quay lại" trên thanh trên cùng
// đi CÙNG một lịch sử. Mỗi bước lịch sử mang số thứ tự (history.state.aitoNav); danh sách đường dẫn theo thứ tự lưu ở sessionStorage
// để nút Quay lại biết tên màn hình trước đó ("← Bản đồ").
const TRAIL_KEY = 'aito.trail'
let index = 0

export function currentRoute(): string { return window.location.hash.replace(/^#\/?/, '') || 'ban-do' }
function readTrail(): string[] { try { const v = JSON.parse(sessionStorage.getItem(TRAIL_KEY) ?? '[]'); return Array.isArray(v) ? v as string[] : [] } catch { return [] } }
function saveTrail(t: string[]) { try { sessionStorage.setItem(TRAIL_KEY, JSON.stringify(t)) } catch { /* bỏ qua */ } }
function stateIndex(): number | null { const v = (window.history.state as { aitoNav?: unknown } | null)?.aitoNav; return typeof v === 'number' ? v : null }

/** Gọi khi mở ứng dụng và sau mỗi lần đổi đường dẫn: bước mới → số kế tiếp; Back/Forward → dùng lại số của bước đó. */
export function trackRoute() {
  const route = currentRoute()
  let i = stateIndex()
  const t = readTrail()
  if (i === null) {
    i = t.length === 0 ? 0 : index + 1
    window.history.replaceState({ ...(window.history.state ?? {}), aitoNav: i }, '')
    t.length = Math.min(t.length, i) // đi nhánh mới: bỏ các bước "tới" cũ
  }
  index = i
  t[i] = route
  saveTrail(t)
}

/** Đổi đường dẫn của bước hiện tại (không thêm bước lịch sử). */
export function navReplace(route: string) {
  window.history.replaceState(window.history.state, '', '#/' + route)
  const t = readTrail(); t[index] = route; saveTrail(t)
}
/** Sang màn hình mới (thêm một bước lịch sử). */
export function navPush(route: string) { if (currentRoute() !== route) window.location.hash = '/' + route }
/** Bước ngay trước trong ứng dụng (null = không có – vừa mở thẳng trang này). */
export function previousRoute(): string | null { return index > 0 ? readTrail()[index - 1] ?? null : null }
/** Rời màn hình con về `route`: nếu vừa đi từ đó tới thì lùi một bước (không chồng lịch sử), không thì chuyển sang. */
export function leaveTo(route: string) {
  if (previousRoute() === route) window.history.back(); else navPush(route)
}

function goTo(page: string, params: Record<string, string | null | undefined>) {
  if (params.p) saveProject(params.p)
  navPush(routeOf(page, params))
}

/** Mở trang Dữ liệu đúng dự án và đúng cảm biến (measurement) hoặc các cảm biến của một điểm (point). */
export function openDataPage(project: string, target: { measurement?: string | null; point?: string | null }) {
  goTo('du-lieu', { p: project, m: target.measurement, pt: target.point })
}
/** Mở Bản đồ đúng dự án và (nếu có) đúng điểm. */
export function openOnMap(project: string, point?: string | null) { goTo('ban-do', { p: project, pt: point }) }

/**
 * B5 (R04, 16/12/2026): màn hình Cảnh báo / Dam Safe mở ra là thấy cảnh báo đang mở. Một lần khi vào trang: nếu dự án đang chọn
 * KHÔNG có cảnh báo mở mà dự án khác có → chuyển sang dự án có cấp cảnh báo cao nhất. Người dùng đổi dự án sau đó thì giữ lựa chọn.
 */
export function usePreferAlarmProject(project: string, setProject: (p: string) => void,
  load: () => Promise<{ projects: { projectId: string; status: string; alarmRank: number | null }[] }>) {
  useEffect(() => {
    let alive = true
    load().then(h => {
      if (!alive) return
      const cur = h.projects.find(p => p.projectId === project)
      if (cur?.status === 'ALARM') return
      const top = [...h.projects].filter(p => p.status === 'ALARM').sort((a, b) => (b.alarmRank ?? 0) - (a.alarmRank ?? 0))[0]
      if (top) setProject(top.projectId)
    }, () => undefined)
    return () => { alive = false }
    // chỉ chạy khi vào trang
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])
}

// ------------------------------------------------------------------ GD-v3 1.x (hồ sơ v3 – khung 04): Dữ liệu nhớ lựa chọn lần trước
// «Mở Dữ liệu, thẻ Biểu đồ – nhớ cảm biến và khoảng thời gian chọn lần trước (theo người dùng)». Lưu ở trình duyệt theo người dùng + dự án;
// trang Dữ liệu (DataHub – nhóm Dữ liệu) gọi readDataMemory khi mở và saveDataMemory khi người dùng đổi lựa chọn.
/** range: mã khoảng có sẵn (vd. '24h', '7d', '30d') hoặc 'custom' kèm from/to (ISO). */
export interface DataMemory { sensors?: string[]; range?: string; from?: string | null; to?: string | null }
const DATA_MEM_KEY = 'aito.du-lieu.nho'
const DATA_MEM_MAX = 50 // giữ tối đa 50 cặp người dùng–dự án gần nhất
type DataMemoryRow = DataMemory & { at?: number }

/** Thuần (kiểm thử được): đọc lựa chọn của (user, project) từ chuỗi đã lưu. */
export function pickDataMemory(stored: string | null, user: string, project: string): DataMemory | null {
  try {
    const v = (JSON.parse(stored ?? '{}') as Record<string, DataMemoryRow>)[`${user}|${project}`]
    if (!v) return null
    const rest: DataMemoryRow = { ...v }
    delete rest.at
    return rest
  } catch { return null }
}
/** Thuần: ghi lựa chọn mới, bỏ bớt mục cũ nhất khi quá DATA_MEM_MAX. */
export function putDataMemory(stored: string | null, user: string, project: string, v: DataMemory, now = Date.now()): string {
  let m: Record<string, DataMemoryRow> = {}
  try { m = (JSON.parse(stored ?? '{}') as Record<string, DataMemoryRow> | null) ?? {} } catch { m = {} }
  m[`${user}|${project}`] = { ...v, at: now }
  const keys = Object.keys(m).sort((a, b) => (m[b].at ?? 0) - (m[a].at ?? 0))
  for (const k of keys.slice(DATA_MEM_MAX)) delete m[k]
  return JSON.stringify(m)
}
export function readDataMemory(user: string, project: string): DataMemory | null {
  try { return pickDataMemory(localStorage.getItem(DATA_MEM_KEY), user, project) } catch { return null }
}
export function saveDataMemory(user: string, project: string, v: DataMemory) {
  try { localStorage.setItem(DATA_MEM_KEY, putDataMemory(localStorage.getItem(DATA_MEM_KEY), user, project, v)) } catch { /* trình duyệt chặn lưu trữ – bỏ qua */ }
}
