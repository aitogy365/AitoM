// GD-6 (hồ sơ giao diện v3 – 2.2): đồng mức lún trên Bản đồ. Nội suy nghịch đảo khoảng cách (IDW, mũ 2) giá trị lún mới nhất của các mốc lên lưới đều,
// rồi dò đường đồng mức bằng marching squares (nội suy tuyến tính trên cạnh ô). Chỉ để hình dung xu hướng – không thay báo cáo mặt lún.
export interface DiemLun { x: number; y: number; v: number }
export interface Luoi { x0: number; y0: number; dx: number; dy: number; n: number; z: number[][] } // z[hàng y][cột x]
export interface DuongMuc { level: number; segs: [[number, number], [number, number]][] }

export function luoiIdw(pts: readonly DiemLun[], bbox: readonly [number, number, number, number] | number[], n: number, power = 2): Luoi {
  const [x0, y0, x1, y1] = bbox
  const dx = (x1 - x0) / (n - 1), dy = (y1 - y0) / (n - 1)
  const z: number[][] = []
  for (let r = 0; r < n; r++) {
    const row: number[] = []
    for (let c = 0; c < n; c++) {
      const x = x0 + c * dx, y = y0 + r * dy
      let sw = 0, sv = 0, exact: number | null = null
      for (const p of pts) {
        const d2 = (p.x - x) ** 2 + (p.y - y) ** 2
        if (d2 < 1e-18) { exact = p.v; break }
        const w = 1 / Math.pow(d2, power / 2); sw += w; sv += w * p.v
      }
      row.push(exact ?? (sw ? sv / sw : NaN))
    }
    z.push(row)
  }
  return { x0, y0, dx, dy, n, z }
}

/** Bước đồng mức «đẹp» (1 · 2 · 2,5 · 5 × 10ⁿ) cho khoảng 6–12 đường. */
export function buocDongMuc(min: number, max: number): number {
  const span = Math.max(max - min, 1e-9), raw = span / 10, e = Math.pow(10, Math.floor(Math.log10(raw)))
  return ([1, 2, 2.5, 5, 10].map(k => k * e).find(s => span / s <= 12) ?? 10 * e)
}

export function mucDongMuc(min: number, max: number): number[] {
  const s = buocDongMuc(min, max), out: number[] = []
  for (let v = Math.ceil(min / s) * s; v <= max + 1e-9; v += s) out.push(Math.round(v / s) * s)
  return out
}

export function dongMuc(g: Luoi, levels: readonly number[]): DuongMuc[] {
  const out: DuongMuc[] = []
  const P = (c: number, r: number): [number, number] => [g.x0 + c * g.dx, g.y0 + r * g.dy]
  for (const L of levels) {
    const segs: [[number, number], [number, number]][] = []
    for (let r = 0; r < g.n - 1; r++) for (let c = 0; c < g.n - 1; c++) {
      const a = g.z[r][c], b = g.z[r][c + 1], d = g.z[r + 1][c], e = g.z[r + 1][c + 1] // a─b (hàng r), d─e (hàng r+1)
      if (![a, b, d, e].every(Number.isFinite)) continue
      const cut: [number, number][] = []
      const edge = (v1: number, v2: number, p1: [number, number], p2: [number, number]) => {
        if ((v1 < L) === (v2 < L) || v1 === v2) return
        const t = (L - v1) / (v2 - v1); cut.push([p1[0] + t * (p2[0] - p1[0]), p1[1] + t * (p2[1] - p1[1])])
      }
      edge(a, b, P(c, r), P(c + 1, r)); edge(b, e, P(c + 1, r), P(c + 1, r + 1)); edge(e, d, P(c + 1, r + 1), P(c, r + 1)); edge(d, a, P(c, r + 1), P(c, r))
      if (cut.length === 2) segs.push([cut[0], cut[1]])
      else if (cut.length === 4) { segs.push([cut[0], cut[1]]); segs.push([cut[2], cut[3]]) } // ô yên ngựa
    }
    if (segs.length) out.push({ level: L, segs })
  }
  return out
}
