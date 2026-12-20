// DH-3 (bộ bản vẽ Đồ họa – 7.4): bắt điểm kiểu CAD trên nền DWG/DXF. Ưu tiên: đỉnh / đầu mút (END) → giao điểm hai nét (INT) → điểm gần nhất trên nét (NEAR).
// Chỉ mục lưới đều (≈ 256 × 256 ô theo khung bản vẽ): mỗi lần di chuột chỉ xét các nét quanh con trỏ – tránh duyệt 200 nghìn nét (rủi ro ghi ở kế hoạch).
// GD-v3 7.4: nét có thể mang nhãn `tag` (vd. 1 = tuyến quan trắc) – kết quả bắt điểm trả lại nhãn để chú thích «bắt điểm: giao tuyến».
export interface NetVe { k: 'L' | 'G' | 'P' | 'T'; l: number; p: number[]; tag?: number }
interface Seg { ax: number; ay: number; bx: number; by: number; t?: number }
export interface ChiMuc { x0: number; y0: number; cell: number; nx: number; ny: number; grid: Map<number, Seg[]> }
export interface KetQuaBat { x: number; y: number; kind: 'END' | 'INT' | 'NEAR'; tag?: number }

export function taoChiMuc(items: readonly NetVe[], hidden: ReadonlySet<number>): ChiMuc {
  const segs: Seg[] = []
  for (const it of items) {
    if (it.k === 'T' || hidden.has(it.l)) continue
    const p = it.p
    const t = it.tag
    if (p.length === 2) segs.push({ ax: p[0], ay: p[1], bx: p[0], by: p[1], t })
    for (let i = 0; i + 3 < p.length; i += 2) segs.push({ ax: p[i], ay: p[i + 1], bx: p[i + 2], by: p[i + 3], t })
    if (it.k === 'G' && p.length >= 6) segs.push({ ax: p[p.length - 2], ay: p[p.length - 1], bx: p[0], by: p[1], t }) // vùng kín
  }
  let x0 = Infinity, y0 = Infinity, x1 = -Infinity, y1 = -Infinity
  for (const s of segs) { x0 = Math.min(x0, s.ax, s.bx); y0 = Math.min(y0, s.ay, s.by); x1 = Math.max(x1, s.ax, s.bx); y1 = Math.max(y1, s.ay, s.by) }
  if (!segs.length) return { x0: 0, y0: 0, cell: 1, nx: 1, ny: 1, grid: new Map() }
  const cell = Math.max((x1 - x0) / 256, (y1 - y0) / 256, 1e-9)
  const nx = Math.floor((x1 - x0) / cell) + 1, ny = Math.floor((y1 - y0) / cell) + 1
  const grid = new Map<number, Seg[]>()
  for (const s of segs) {
    const cx0 = Math.floor((Math.min(s.ax, s.bx) - x0) / cell), cx1 = Math.floor((Math.max(s.ax, s.bx) - x0) / cell)
    const cy0 = Math.floor((Math.min(s.ay, s.by) - y0) / cell), cy1 = Math.floor((Math.max(s.ay, s.by) - y0) / cell)
    if ((cx1 - cx0 + 1) * (cy1 - cy0 + 1) > 4096) { // nét rất dài: chỉ ghi các ô nó thực sự đi qua (lấy mẫu dọc nét)
      const n = Math.ceil(Math.hypot(s.bx - s.ax, s.by - s.ay) / cell) + 1
      for (let i = 0; i <= n; i++) { const t = i / n; add(grid, Math.floor((s.ax + t * (s.bx - s.ax) - x0) / cell) + Math.floor((s.ay + t * (s.by - s.ay) - y0) / cell) * nx, s) }
      continue
    }
    for (let cy = cy0; cy <= cy1; cy++) for (let cx = cx0; cx <= cx1; cx++) add(grid, cx + cy * nx, s)
  }
  return { x0, y0, cell, nx, ny, grid }
}
function add(g: Map<number, Seg[]>, k: number, s: Seg) { const a = g.get(k); if (a) { if (a[a.length - 1] !== s) a.push(s) } else g.set(k, [s]) }

function near(ix: ChiMuc, x: number, y: number, tol: number): Seg[] {
  const cx0 = Math.max(0, Math.floor((x - tol - ix.x0) / ix.cell)), cx1 = Math.min(ix.nx - 1, Math.floor((x + tol - ix.x0) / ix.cell))
  const cy0 = Math.max(0, Math.floor((y - tol - ix.y0) / ix.cell)), cy1 = Math.min(ix.ny - 1, Math.floor((y + tol - ix.y0) / ix.cell))
  const out = new Set<Seg>()
  if ((cx1 - cx0 + 1) * (cy1 - cy0 + 1) > 10000) return [] // thu nhỏ quá – dung sai phủ cả bản vẽ, bỏ bắt điểm
  for (let cy = cy0; cy <= cy1; cy++) for (let cx = cx0; cx <= cx1; cx++) for (const s of ix.grid.get(cx + cy * ix.nx) ?? []) out.add(s)
  return [...out]
}

export function batDiem(ix: ChiMuc, x: number, y: number, tol: number): KetQuaBat | null {
  const segs = near(ix, x, y, tol)
  if (!segs.length) return null
  // 1. đỉnh / đầu mút
  let best: KetQuaBat | null = null, bd = tol
  for (const s of segs) for (const [px, py] of [[s.ax, s.ay], [s.bx, s.by]] as const) {
    const d = Math.hypot(px - x, py - y); if (d <= bd) { bd = d; best = { x: px, y: py, kind: 'END', ...(s.t != null ? { tag: s.t } : {}) } }
  }
  if (best) return best
  // 2. giao điểm hai nét gần con trỏ (giới hạn số cặp)
  const lim = segs.slice(0, 300)
  for (let i = 0; i < lim.length; i++) for (let j = i + 1; j < lim.length; j++) {
    const p = giao(lim[i], lim[j]); if (!p) continue
    const d = Math.hypot(p[0] - x, p[1] - y); if (d <= bd) { const tg = lim[i].t ?? lim[j].t; bd = d; best = { x: p[0], y: p[1], kind: 'INT', ...(tg != null ? { tag: tg } : {}) } }
  }
  if (best) return best
  // 3. điểm gần nhất trên nét
  for (const s of segs) {
    const dx = s.bx - s.ax, dy = s.by - s.ay, L2 = dx * dx + dy * dy
    const t = L2 ? Math.max(0, Math.min(1, ((x - s.ax) * dx + (y - s.ay) * dy) / L2)) : 0
    const px = s.ax + t * dx, py = s.ay + t * dy, d = Math.hypot(px - x, py - y)
    if (d <= bd) { bd = d; best = { x: px, y: py, kind: 'NEAR', ...(s.t != null ? { tag: s.t } : {}) } }
  }
  return best
}

function giao(a: Seg, b: Seg): [number, number] | null {
  const d1x = a.bx - a.ax, d1y = a.by - a.ay, d2x = b.bx - b.ax, d2y = b.by - b.ay
  const den = d1x * d2y - d1y * d2x
  if (Math.abs(den) < 1e-12) return null
  const t = ((b.ax - a.ax) * d2y - (b.ay - a.ay) * d2x) / den, u = ((b.ax - a.ax) * d1y - (b.ay - a.ay) * d1x) / den
  return t >= 0 && t <= 1 && u >= 0 && u <= 1 ? [a.ax + t * d1x, a.ay + t * d1y] : null
}
