/**
 * GL-BD (23/12/2026 – «đưa lên bản đồ và đồ họa đầy đủ»): mặt bằng CAD (DWG/DXF có hệ tọa độ) phủ lên Bản đồ 2D.
 * Máy chủ đã đổi mọi đỉnh sang kinh/vĩ độ (…/drawings/{id}/wgs84 – dùng chung với 3D); ở đây chỉ dựng GeoJSON cho MapLibre.
 * Nét: k = 'L' (hở) | 'G' (kín – khép lại điểm đầu) | 'T' (chữ, p = điểm chèn); màu ACI theo nét, không có thì theo lớp.
 */

export interface BanVeWgs {
  layers: { c: number | null }[]
  items: { k: string; l: number; c: number | null; p: number[]; t: string | null }[]
}

/** Màu ACI cơ bản giống Đồ họa; 7 (trắng/đen theo nền) và màu chưa khai → màu chữ mặc định của bản đồ. */
const ACI: Record<number, string> = { 1: '#e53935', 2: '#f9a825', 3: '#2e7d32', 4: '#00838f', 5: '#1565c0', 6: '#8e24aa', 8: '#808080', 9: '#b0b0b0' }
const MAC_DINH = '#37474f'
export const mauAci = (c: number | null | undefined): string => (c == null ? MAC_DINH : ACI[c] ?? MAC_DINH)

type Feat = { type: 'Feature'; geometry: { type: 'LineString'; coordinates: number[][] } | { type: 'Point'; coordinates: number[] }; properties: { color: string; t?: string } }

export function banVeGeoJson(v: BanVeWgs): { type: 'FeatureCollection'; features: Feat[] } {
  const features: Feat[] = []
  for (const it of v.items) {
    const color = mauAci(it.c ?? v.layers[it.l]?.c)
    if (it.k === 'T') {
      if (it.t && it.p.length >= 2) features.push({ type: 'Feature', geometry: { type: 'Point', coordinates: [it.p[0], it.p[1]] }, properties: { color, t: it.t } })
      continue
    }
    if (it.p.length < 4) continue
    const coords: number[][] = []
    for (let i = 0; i + 1 < it.p.length; i += 2) coords.push([it.p[i], it.p[i + 1]])
    if (it.k === 'G') coords.push([it.p[0], it.p[1]])
    features.push({ type: 'Feature', geometry: { type: 'LineString', coordinates: coords }, properties: { color } })
  }
  return { type: 'FeatureCollection', features }
}
