/**
 * Phần thuần (không giao diện) của thẻ lưới mặt bằng – số liệu mẫu tổng hợp, kiểm tra khép sơ bộ, cấp chính xác TCVN 9398:2012 (chủ dự án 28/11/2026).
 */
import { fmtDmsSp } from './angle'

/** TCVN 9398:2012 Bảng 2 – sai số trung phương khi lập lưới khống chế thi công: đo góc (″), đo cạnh (tỉ lệ). */
export const CLASSES: { key: 'c1' | 'c2' | 'c3' | 'c4'; mb: number; rel: number }[] = [
  { key: 'c1', mb: 3, rel: 25000 }, { key: 'c2', mb: 5, rel: 10000 }, { key: 'c3', mb: 10, rel: 5000 }, { key: 'c4', mb: 30, rel: 2000 }]
// ---------------------------------------------------------------- số liệu mẫu tổng hợp (không phải số liệu khách hàng)
function rng(seed: number) { let s = seed >>> 0; return () => { s = (1664525 * s + 1013904223) >>> 0; return (s + 0.5) / 4294967296 } }
function gauss(r: () => number, sd: number) { return sd * Math.sqrt(-2 * Math.log(r())) * Math.cos(2 * Math.PI * r()) }
const azOf = (p: [number, number], q: [number, number]) => { const a = Math.atan2(q[1] - p[1], q[0] - p[0]) * 180 / Math.PI; return a < 0 ? a + 360 : a }
/** đpg liền: 51°52′07.17″ → "515207.17". */
const packed = (deg: number) => { const s = fmtDmsSp(deg, 2).split(' '); return `${s[0]}${s[1]}${s[2]}` }
export function samplePn(free: boolean) {
  const r = rng(free ? 77 : 23)
  const P: Record<string, [number, number]> = { GPS1: [1305210.000, 568420.000], GPS2: [1305820.000, 568610.000], GPS3: [1305760.000, 569260.000], GPS4: [1305150.000, 569180.000],
    DC1: [1305470.000, 568890.000], DC2: [1305990.000, 568980.000] }
  const ST: Record<string, string[]> = { GPS1: ['GPS2', 'DC1', 'GPS4'], GPS2: ['DC2', 'DC1', 'GPS1'], GPS3: ['GPS4', 'DC1', 'DC2'], GPS4: ['GPS1', 'DC1', 'GPS3'],
    DC1: ['GPS1', 'GPS2', 'DC2', 'GPS3', 'GPS4'], DC2: ['GPS3', 'DC1', 'GPS2'] }
  const ang: string[][] = []
  for (const [m, list] of Object.entries(ST)) {
    const sorted = [...list].sort((a, b) => azOf(P[m], P[a]) - azOf(P[m], P[b]))
    for (let i = 0; i < sorted.length; i++) {
      const l = sorted[i], rr = sorted[(i + 1) % sorted.length]
      if (sorted.length < 3 && i > 0) break
      let v = azOf(P[m], P[rr]) - azOf(P[m], P[l]); if (v < 0) v += 360
      if (v > 200 && sorted.length > 2) continue
      ang.push([l, m, rr, packed(v + gauss(r, 2) / 3600), '', ''])
    }
  }
  const E: [string, string][] = [['GPS1', 'GPS2'], ['GPS2', 'DC2'], ['DC2', 'GPS3'], ['GPS3', 'GPS4'], ['GPS4', 'GPS1'], ['GPS1', 'DC1'], ['GPS2', 'DC1'], ['GPS3', 'DC1'], ['GPS4', 'DC1'], ['DC1', 'DC2']]
  const dist = E.map(([a, b]) => [a, b, (Math.hypot(P[b][0] - P[a][0], P[b][1] - P[a][1]) + gauss(r, 0.003)).toFixed(3), '', ''])
  const known = free ? ['GPS1', 'GPS2', 'GPS3', 'GPS4'] : ['GPS1', 'GPS3']
  const xy = known.map(k => [k, (P[k][0] + (free && k === 'GPS3' ? 0.012 : 0)).toFixed(3), (P[k][1] + (free && k === 'GPS3' ? -0.009 : 0)).toFixed(3), ''])
  return { xy, ang, dist, az: [] as string[][] }
}

// ---------------------------------------------------------------- kiểm tra khép sơ bộ (cùng thuật toán với máy chủ)
export interface PreAng { l: string; m: string; r: string; v: number; s: number }
export function preClosures(angles: PreAng[]) {
  const by = new Map<string, PreAng[]>(); angles.forEach(a => by.set(a.m, [...(by.get(a.m) ?? []), a]))
  const dirs = new Map<string, Map<string, { d: number; g: number; path: Set<number> }>>()
  const station: { st: string; w: number; lim: number }[] = []
  for (const [m, list] of by) {
    const D = new Map<string, { d: number; g: number; path: Set<number> }>(); const used = new Set<number>(); let g = 0
    const idx = list.map(a => angles.indexOf(a))
    while (used.size < list.length) {
      const k0 = list.findIndex((_, k) => !used.has(k)); g++
      if (!D.has(list[k0].l)) D.set(list[k0].l, { d: 0, g, path: new Set() })
      let ch = true
      while (ch) {
        ch = false
        list.forEach((a, k) => {
          if (used.has(k)) return
          const dl = D.get(a.l), dr = D.get(a.r)
          if (dl && dr) {
            let w = ((dl.d + a.v - dr.d) % 360 + 540) % 360 - 180
            w *= 3600; const sym = new Set([...dl.path].filter(x => !dr.path.has(x)).concat([...dr.path].filter(x => !dl.path.has(x))))
            station.push({ st: m, w, lim: 2 * a.s * Math.sqrt(sym.size + 1) }); used.add(k); ch = true
          } else if (dl) { D.set(a.r, { d: (dl.d + a.v) % 360, g: dl.g, path: new Set([...dl.path, idx[k]]) }); used.add(k); ch = true }
          else if (dr) { D.set(a.l, { d: ((dr.d - a.v) % 360 + 360) % 360, g: dr.g, path: new Set([...dr.path, idx[k]]) }); used.add(k); ch = true }
        })
      }
    }
    dirs.set(m, D)
  }
  const inner = (m: string, a: string, b: string) => {
    const D = dirs.get(m); const da = D?.get(a), db = D?.get(b)
    if (!da || !db || da.g !== db.g) return null
    const t = ((db.d - da.d) % 360 + 360) % 360
    return { v: Math.min(t, 360 - t), n: new Set([...da.path].filter(x => !db.path.has(x)).concat([...db.path].filter(x => !da.path.has(x)))).size }
  }
  const adj = new Map<string, Set<string>>(); const add = (a: string, b: string) => { adj.set(a, (adj.get(a) ?? new Set()).add(b)); adj.set(b, (adj.get(b) ?? new Set()).add(a)) }
  dirs.forEach((D, m) => D.forEach((_, t) => add(m, t)))
  const pts = [...adj.keys()].sort(); const tri: { p: string[]; w: number; lim: number }[] = []
  const mb = angles.length ? angles.reduce((s, a) => s + a.s, 0) / angles.length : 1
  for (const a of pts) for (const b of [...adj.get(a)!].filter(x => x > a).sort()) for (const c of [...adj.get(b)!].filter(x => x > b && adj.get(a)!.has(x)).sort()) {
    const ia = inner(a, b, c), ib = inner(b, a, c), ic = inner(c, a, b)
    if (!ia || !ib || !ic) continue
    tri.push({ p: [a, b, c], w: (ia.v + ib.v + ic.v - 180) * 3600, lim: 2 * mb * Math.sqrt(ia.n + ib.n + ic.n) })
  }
  return { station, tri }
}

/** Bán kính Trái Đất dùng khi quy cạnh nghiêng (m) – như máy chủ PlanNet.EarthR. */
export const EARTH_R = 6371000
/**
 * Cạnh nghiêng → cạnh ngang, TRÙNG máy chủ (PlanNet.HorizontalStd, Rüeger – ở độ cao trung bình cạnh):
 * có Z: D = S·sinZ − (1 − k)/2·S²·sinZ·cosZ / R; chỉ có Δh: D = √(S² − Δh²); không có cả hai: D = S. k – hệ số chiết quang người dùng nhập.
 */
export function horizontalFromSlope(S: number, zDeg: number | null, dh: number | null, k: number): number {
  if (zDeg != null) { const z = zDeg * Math.PI / 180; return S * Math.sin(z) - (1 - k) / 2 * S * S * Math.sin(z) * Math.cos(z) / EARTH_R }
  if (dh != null) return Math.sqrt(S * S - dh * dh)
  return S
}

