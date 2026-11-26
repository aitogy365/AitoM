import { useEffect, useState } from 'react'

/**
 * Điều hướng giữa các trang – MỘT chỗ dùng chung (rà soát 26/11/2026). Trước đây mỗi trang tự ghi các khóa localStorage riêng
 * (aito.menu07.*, aito.menu03.*) mà trang đích không đọc → bấm "Xem dữ liệu"/"Mở điểm" không mở đúng chỗ.
 * Nay: dự án đang chọn dùng chung qua useSharedProject(); chuyển trang mang tham số trên đường dẫn: #/du-lieu?p=&m=&pt=, #/ban-do?p=&pt=.
 */
export const PROJECT_KEY = 'aito.project'

export function readProject(): string { try { return localStorage.getItem(PROJECT_KEY) ?? '' } catch { return '' } }
export function saveProject(id: string) { try { if (id) localStorage.setItem(PROJECT_KEY, id) } catch { /* bỏ qua */ } }

/** Dự án đang chọn, dùng chung mọi trang (đọc khi mở trang, ghi khi đổi). */
export function useSharedProject(initial?: string | null): [string, (p: string) => void] {
  const [p, setP] = useState(() => initial || readProject())
  useEffect(() => saveProject(p), [p])
  return [p, setP]
}

export interface NavParams { p: string | null; m: string | null; pt: string | null }

/** Tham số chuyển trang trên đường dẫn của trang `page` (không sửa gì – gọi được nhiều lần). */
export function readNav(page: string): NavParams | null {
  const [path, q] = window.location.hash.replace(/^#\/?/, '').split('?')
  if (path !== page || !q) return null
  const s = new URLSearchParams(q)
  return { p: s.get('p'), m: s.get('m'), pt: s.get('pt') }
}
/** Đã dùng tham số → bỏ khỏi đường dẫn (không kích hoạt chuyển trang). */
export function clearNav(page: string) {
  if (window.location.hash.includes('?')) window.history.replaceState(null, '', '#/' + page)
}

function goTo(page: string, params: Record<string, string | null | undefined>) {
  const s = new URLSearchParams()
  for (const [k, v] of Object.entries(params)) if (v) s.set(k, v)
  if (params.p) saveProject(params.p)
  window.location.hash = '/' + page + (s.toString() ? '?' + s.toString() : '')
}

/** Mở trang Dữ liệu đúng dự án và đúng cảm biến (measurement) hoặc các cảm biến của một điểm (point). */
export function openDataPage(project: string, target: { measurement?: string | null; point?: string | null }) {
  goTo('du-lieu', { p: project, m: target.measurement, pt: target.point })
}
/** Mở Bản đồ đúng dự án và (nếu có) đúng điểm. */
export function openOnMap(project: string, point?: string | null) { goTo('ban-do', { p: project, pt: point }) }
