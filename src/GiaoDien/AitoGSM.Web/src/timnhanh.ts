// GD-3 (hồ sơ giao diện v3 – khung 12): Tìm nhanh cảm biến, điểm đo, dự án, lệnh. Máy chủ chỉ trả dữ liệu được phép xem (GET /api/v1/search).
import { routeOf } from './nav'

export interface KetQua {
  sensors: { measurementId: string; projectId: string; pointId: string | null; code: string; projectCode: string }[]
  points: { pointId: string; projectId: string; code: string; name: string; projectCode: string }[]
  projects: { projectId: string; code: string; name: string }[]
}
export interface Lenh { id: string; label: string }
export interface MucTim { kind: 'sensor' | 'point' | 'project' | 'command'; key: string; title: string; sub: string; route: string; projectId?: string }

export const boDau = (s: string) => s.normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/[đĐ]/g, 'd').toLowerCase().trim()
export const duTimKiem = (q: string) => q.trim().length >= 2

/** Lệnh (mục menu) khớp không dấu; khớp đầu từ xếp trước. */
export function khopLenh(q: string, lenh: readonly Lenh[]): Lenh[] {
  const k = boDau(q)
  if (k.length < 2) return []
  return lenh.map(l => ({ l, n: boDau(l.label) })).filter(x => x.n.includes(k))
    .sort((a, b) => Number(!(a.n.startsWith(k) || a.n.includes(' ' + k))) - Number(!(b.n.startsWith(k) || b.n.includes(' ' + k)))).map(x => x.l)
}

/** Danh sách phẳng theo thứ tự nhóm Cảm biến · Điểm đo · Dự án · Lệnh – Enter mở mục đầu. */
export function danhSachPhang(r: KetQua, lenh: readonly Lenh[]): MucTim[] {
  return [
    ...r.sensors.map(s => ({ kind: 'sensor' as const, key: 's' + s.measurementId, title: s.code, sub: s.projectCode, projectId: s.projectId, route: routeOf('du-lieu', { p: s.projectId, m: s.measurementId }) })),
    ...r.points.map(p => ({ kind: 'point' as const, key: 'p' + p.pointId, title: p.code, sub: `${p.name} · ${p.projectCode}`, projectId: p.projectId, route: routeOf('ban-do', { p: p.projectId, pt: p.pointId }) })),
    ...r.projects.map(p => ({ kind: 'project' as const, key: 'd' + p.projectId, title: p.code, sub: p.name, projectId: p.projectId, route: routeOf('tong-quan', { p: p.projectId }) })),
    ...lenh.map(l => ({ kind: 'command' as const, key: 'c' + l.id, title: l.label, sub: '', route: l.id })),
  ]
}
