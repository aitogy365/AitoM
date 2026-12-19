// GD-6 (hồ sơ giao diện v3 – 2.2): đọc tọa độ gõ vào ô tìm Bản đồ + thước đo khoảng cách (m).
export type ToaDo = { kind: 'WGS84'; lat: number; lon: number } | { kind: 'PROJ'; east: number; north: number } | { kind: 'ERROR' }

/** Hai số (phân cách dấu phẩy / chấm phẩy / cách; chấp nhận dấu phẩy thập phân khi đã có «;» hoặc cách) → tọa độ; không phải dạng số → null (tìm theo mã). */
export function docToaDo(text: string): ToaDo | null {
  let t = text.trim().replace(/\b[EN]\s*[:=]?\s*/gi, ' ').trim()
  if (!/^[-+\d.,;\s]+$/.test(t)) return null
  // «21,0285; 105,8542» hoặc «21,0285 105,8542»: dấu phẩy là thập phân
  if (/;/.test(t) || (/\s/.test(t) && !/,\s/.test(t) && (t.match(/,/g)?.length ?? 0) === 2)) t = t.replace(/,/g, '.')
  const nums = t.split(/[;,\s]+/).filter(Boolean).map(Number)
  if (nums.length !== 2 || nums.some(n => !Number.isFinite(n))) return null
  const [a, b] = nums
  const lat = (v: number) => Math.abs(v) <= 90, lon = (v: number) => Math.abs(v) <= 180
  if (Math.abs(a) <= 180 && Math.abs(b) <= 180) {
    // Việt Nam: vĩ độ 5–24, kinh độ 97–118 → nhận thứ tự nào cũng được
    if (lat(a) && lon(b) && Math.abs(a) < Math.abs(b)) return { kind: 'WGS84', lat: a, lon: b }
    if (lat(b) && lon(a) && Math.abs(b) < Math.abs(a)) return { kind: 'WGS84', lat: b, lon: a }
    return { kind: 'ERROR' }
  }
  // mét (VN-2000 / UTM): N (Bắc) Việt Nam ~ 0,5–2,7 triệu; E ~ 100 000–900 000
  if (a > 1000 && b > 1000) return a > b ? { kind: 'PROJ', east: b, north: a } : { kind: 'PROJ', east: a, north: b }
  return { kind: 'ERROR' }
}

/** Tổng chiều dài đa tuyến [kinh độ, vĩ độ] theo cầu bán kính 6 371 008,8 m (mét). */
export function khoangCachM(pts: readonly (readonly [number, number])[]): number {
  const R = 6371008.8, rad = Math.PI / 180
  let s = 0
  for (let i = 1; i < pts.length; i++) {
    const [lo1, la1] = pts[i - 1], [lo2, la2] = pts[i]
    const dla = (la2 - la1) * rad, dlo = (lo2 - lo1) * rad
    const h = Math.sin(dla / 2) ** 2 + Math.cos(la1 * rad) * Math.cos(la2 * rad) * Math.sin(dlo / 2) ** 2
    s += 2 * R * Math.asin(Math.min(1, Math.sqrt(h)))
  }
  return s
}
