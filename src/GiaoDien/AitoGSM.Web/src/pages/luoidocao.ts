// GD-v3 6.2 – Bình sai lưới độ cao (hồ sơ giao diện v3, trang 54–56): logic thuần của bố cục mới.
// KHÔNG đụng lõi bình sai (máy chủ LevelNet.Adjust) – chỉ: sơ đồ lưới dạng sơ đồ (không có tọa độ → bố trí lực đẩy tất định), trị đo liên quan khi bấm điểm,
// gán số hiệu chỉnh v về đúng dòng bảng, kết luận tuyến khép, nhãn trọng số / hạn sai, văn bản «Chép kết quả».

export type ObsDong = { i: number; f: string; to: string }
export type DiemSoDo = { name: string; x: number; y: number; fixed: boolean }

/** Trần số điểm vẽ sơ đồ trên màn hình (bố trí O(n²) mỗi vòng) – lưới lớn hơn dùng «Sơ đồ lưới (PDF)». */
export const SO_DO_TOI_DA = 200

/**
 * Bố trí sơ đồ lưới (Fruchterman–Reingold) TẤT ĐỊNH: khởi đầu trên vòng tròn theo thứ tự tên, 250 vòng, nguội dần; chuẩn hóa về [0, 1] × [0, 1].
 * Chỉ để nhìn cấu trúc lưới (điểm nào nối điểm nào) – không phải vị trí thật.
 */
export function boTriSoDo(names: readonly string[], edges: readonly [string, string][], fixed: ReadonlySet<string>): DiemSoDo[] {
  const ns = [...new Set(names)].sort((a, b) => a.localeCompare(b, 'vi', { numeric: true }))
  const n = ns.length
  if (n === 0) return []
  if (n === 1) return [{ name: ns[0], x: 0.5, y: 0.5, fixed: fixed.has(ns[0]) }]
  const at = new Map(ns.map((p, i) => [p, i]))
  const E = edges.map(([a, b]) => [at.get(a), at.get(b)] as const).filter((e): e is readonly [number, number] => e[0] != null && e[1] != null && e[0] !== e[1])
  const x = ns.map((_, i) => Math.cos(2 * Math.PI * i / n)), y = ns.map((_, i) => Math.sin(2 * Math.PI * i / n))
  const k = Math.sqrt(4 / n) // diện tích khung 2 × 2
  let temp = 0.2
  const ITER = 250
  for (let it = 0; it < ITER; it++) {
    const dx = new Array<number>(n).fill(0), dy = new Array<number>(n).fill(0)
    for (let i = 0; i < n; i++) for (let j = i + 1; j < n; j++) {
      let ex = x[i] - x[j], ey = y[i] - y[j]; let d = Math.hypot(ex, ey)
      if (d < 1e-9) { ex = 1e-3 * (i - j); ey = 1e-3; d = Math.hypot(ex, ey) }
      const f = k * k / d
      dx[i] += ex / d * f; dy[i] += ey / d * f; dx[j] -= ex / d * f; dy[j] -= ey / d * f
    }
    for (const [a, b] of E) {
      const ex = x[a] - x[b], ey = y[a] - y[b]; const d = Math.max(1e-9, Math.hypot(ex, ey))
      const f = d * d / k
      dx[a] -= ex / d * f; dy[a] -= ey / d * f; dx[b] += ex / d * f; dy[b] += ey / d * f
    }
    for (let i = 0; i < n; i++) {
      const d = Math.hypot(dx[i], dy[i]); if (d < 1e-12) continue
      const s = Math.min(d, temp) / d
      x[i] += dx[i] * s; y[i] += dy[i] * s
    }
    temp = Math.max(0.002, temp * 0.98)
  }
  const minX = Math.min(...x), maxX = Math.max(...x), minY = Math.min(...y), maxY = Math.max(...y)
  const sx = maxX - minX || 1, sy = maxY - minY || 1
  return ns.map((name, i) => ({ name, x: (x[i] - minX) / sx, y: (y[i] - minY) / sy, fixed: fixed.has(name) }))
}

/** Trị đo (số dòng bảng) có đầu mút là điểm đã bấm – tô sáng trên sơ đồ và trong bảng «Chênh cao đo». */
export function triDoLienQuan(point: string | null, obs: readonly ObsDong[]): Set<number> {
  const out = new Set<number>()
  if (!point) return out
  for (const o of obs) if (o.f === point || o.to === point) out.add(o.i)
  return out
}

export type SoHieuChinh = { index: number; from: string; to: string; vm: number }
/**
 * Số hiệu chỉnh v (mm) theo DÒNG bảng: máy chủ trả trị đo theo thứ tự gửi đi (Index 1-based = thứ tự dòng hợp lệ);
 * chỉ gán khi Từ/Đến khớp (an toàn nếu bảng đã sửa sau khi bình sai). vm tính bằng m → nhân 1000.
 */
export function vTheoDong(res: readonly SoHieuChinh[] | null | undefined, obs: readonly ObsDong[]): Map<number, number> {
  const out = new Map<number, number>()
  for (const r of res ?? []) {
    const o = obs[r.index - 1]
    if (o && o.f === r.from && o.to === r.to && Number.isFinite(r.vm)) out.set(o.i, r.vm * 1000)
  }
  return out
}

/**
 * Ô «Tuyến khép»: đạt khi mọi tuyến đạt; null khi không có tuyến kiểm tra.
 * TL-12: tuyến kind = 'COMPARE' (lưới tự do, nối hai mốc chuẩn – so sánh chu kỳ) không tính vào kết luận.
 */
export function ketLuanTuyen(routes: readonly { ok: boolean; whMm?: number | null; kind?: string }[] | null | undefined): { ok: boolean; dat: number; tong: number } | null {
  const r = (routes ?? []).filter(x => x.whMm !== null && x.kind !== 'COMPARE')
  if (r.length === 0) return null
  const dat = r.filter(x => x.ok).length
  return { ok: dat === r.length, dat, tong: r.length }
}

/** Số theo ngôn ngữ, số lẻ cố định (VI dấu phẩy); bỏ dấu trừ của số 0 («-0,0» → «0,0»). */
export function soTheo(v: number | null | undefined, dp: number, lang: 'vi' | 'en'): string {
  if (v == null || !Number.isFinite(v)) return '—'
  const s = v.toLocaleString(lang === 'en' ? 'en-US' : 'vi-VN', { minimumFractionDigits: dp, maximumFractionDigits: dp, useGrouping: false })
  return /^[-−][0.,]+$/.test(s) ? s.slice(1) : s
}

/** TL-13: cột «T / F tới hạn» của bảng ổn định mốc (kiểm định F từng mốc). */
export const tTrenF = (t: number | null | undefined, f: number | null | undefined, lang: 'vi' | 'en') =>
  t == null || f == null || !Number.isFinite(t) || !Number.isFinite(f) ? '—' : `${soTheo(t, 2, lang)} / ${soTheo(f, 2, lang)}`

/** TL-13: ô «SSTP độ cao chu kỳ trước (mm)» – trống: null (máy chủ coi chu kỳ trước cùng độ chính xác chu kỳ này); số âm / không hợp lệ: null. */
export function docSaiSoTruoc(s: string): number | null {
  const t = s.trim().replace(/\s/g, '').replace(',', '.')
  if (t === '') return null
  const v = Number(t)
  return Number.isFinite(v) && v >= 0 ? v : null
}

/** TL-14: dòng nêu giả thiết σ0 tiên nghiệm (máy chủ: SigmaPrioriMm = hệ số sai số khép / 2) – rỗng khi chế độ cũ (σ0 = 0). */
export function giaThietS0(s0: number | null | undefined, byStation: boolean, lang: 'vi' | 'en'): string {
  if (s0 == null || !(s0 > 0)) return ''
  return lang === 'en'
    ? `Assumption: a-priori σ0 = closure coefficient / 2 = ${soTheo(s0, 2, lang)} ${byStation ? 'mm/√station' : 'mm/√km'} (closure tolerance = 2 × standard error).`
    : `Giả thiết: σ0 tiên nghiệm = hệ số sai số khép / 2 = ${soTheo(s0, 2, lang)} ${byStation ? 'mm/√trạm' : 'mm/√km'} (hạn sai khép = 2 × sai số trung phương).`
}

/** Chip điểm gốc «A · 100,0000 m». */
export const nhanDiemGoc = (p: string, hM: number, lang: 'vi' | 'en') => `${p} · ${soTheo(hM, 4, lang)} m`

/** «Thêm điểm gốc»: đọc tên + độ cao (chấp nhận dấu phẩy thập phân). */
export function docDiemGoc(name: string, h: string): { p: string; h: number } | null {
  const p = name.trim(); const t = h.trim().replace(/\s/g, '').replace(',', '.')
  const v = t === '' ? NaN : Number(t)
  return p && Number.isFinite(v) ? { p, h: v } : null
}

/** Văn bản «Chép kết quả» (dán thẳng vào Excel): Điểm · H bình sai (m) · mH (mm). */
export function ketQuaTsv(points: readonly { point: string; hm: number; sigmaMm: number }[], head: readonly [string, string, string], hDec = 4, eDec = 2): string {
  return [head.join('\t'), ...points.map(p => `${p.point}\t${p.hm.toFixed(hDec)}\t${p.sigmaMm.toFixed(eDec)}`)].join('\n')
}

/** Đơn vị Mo theo cách tính trọng số. */
export const donViMo = (byStation: boolean, lang: 'vi' | 'en') => byStation ? (lang === 'en' ? 'mm/√station' : 'mm/√trạm') : 'mm/√km'
