import { useEffect, useRef, useState } from 'react'
import * as maplibregl from 'maplibre-gl'
import 'maplibre-gl/dist/maplibre-gl.css'
import { buildStyle, ensureProtocol, type Basemap } from './pages/MapPage'
import { tx } from './lang/tx'
import { pal } from './palette'

/**
 * Chọn tọa độ cảm biến trên bản đồ (kiểu Google Maps, WGS84): bấm để đặt điểm, kéo để chỉnh.
 * Các cảm biến khác của dự án hiện chấm xám để tham chiếu. Tải riêng (lazy) – chỉ khi mở biểu mẫu lắp cảm biến.
 */
export function PickMap({ lat, lon, others, onPick }: { lat: number | null; lon: number | null; others: { name: string; lat: number; lon: number }[];
  onPick: (lat: number, lon: number) => void }) {
  const el = useRef<HTMLDivElement>(null)
  const map = useRef<maplibregl.Map | null>(null)
  const marker = useRef<maplibregl.Marker | null>(null)
  const pick = useRef(onPick)
  pick.current = onPick
  const [basemap, setBasemap] = useState<Basemap | null | undefined>(undefined)

  useEffect(() => {
    fetch('/api/v1/map/basemap', { credentials: 'same-origin' }).then(r => r.ok ? r.json() : null).then(setBasemap, () => setBasemap(null))
  }, [])

  useEffect(() => {
    if (!el.current || basemap === undefined) return
    ensureProtocol()
    const dark = window.matchMedia?.('(prefers-color-scheme: dark)').matches ?? false
    const pts = others.filter(o => Number.isFinite(o.lat) && Number.isFinite(o.lon))
    const center: [number, number] = lat != null && lon != null ? [lon, lat] : pts[0] ? [pts[0].lon, pts[0].lat] : [105.8542, 21.0285]
    const m = new maplibregl.Map({ container: el.current, style: buildStyle(basemap, 'vi', dark), center, zoom: lat != null || pts.length ? 15 : 5, attributionControl: false })
    m.addControl(new maplibregl.NavigationControl({ showCompass: false }), 'top-right')
    m.on('load', () => {
      m.addSource('khac', { type: 'geojson', data: { type: 'FeatureCollection', features: pts.map(o => ({ type: 'Feature', properties: { name: o.name }, geometry: { type: 'Point', coordinates: [o.lon, o.lat] } })) } })
      m.addLayer({ id: 'khac', type: 'circle', source: 'khac', paint: { 'circle-radius': 5, 'circle-color': pal().off, 'circle-stroke-width': 1, 'circle-stroke-color': '#fff' } })
    })
    m.on('click', e => pick.current(Number(e.lngLat.lat.toFixed(7)), Number(e.lngLat.lng.toFixed(7))))
    map.current = m
    return () => { marker.current = null; m.remove(); map.current = null }
  }, [basemap]) // eslint-disable-line react-hooks/exhaustive-deps

  useEffect(() => {
    const m = map.current
    if (!m) return
    if (lat == null || lon == null) { marker.current?.remove(); marker.current = null; return }
    if (!marker.current) {
      marker.current = new maplibregl.Marker({ draggable: true, color: pal().selected }).setLngLat([lon, lat]).addTo(m)
      marker.current.on('dragend', () => { const p = marker.current!.getLngLat(); pick.current(Number(p.lat.toFixed(7)), Number(p.lng.toFixed(7))) })
    } else marker.current.setLngLat([lon, lat])
  }, [lat, lon, basemap])

  return <div>
    <div ref={el} className="pick-map" role="application" aria-label={tx('Bản đồ chọn vị trí cảm biến')} />
    <p className="muted small">{tx('Bấm lên bản đồ để đặt vị trí, kéo điểm cam để chỉnh. Chấm xám: các cảm biến khác của dự án.')}
      {basemap === null || (basemap && !basemap.available) ? ' ' + tx('Bản đồ nền chưa cài trên máy chủ – vẫn chọn được tọa độ hoặc nhập tay.') : ''}</p>
  </div>
}
