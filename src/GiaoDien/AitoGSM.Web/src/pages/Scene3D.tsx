import { useCallback, useContext, useEffect, useRef, useState } from 'react'
import { api, type Project } from '../api'
import { LangContext } from '../i18n'
import { openDataPage, useSharedProject } from '../nav'
import { useLive } from '../live'
import 'cesium/Build/Cesium/Widgets/widgets.css'

/**
 * 3D bản sao số – bước 3D-1 (Kiến trúc tổng thể R01, chủ dự án 15/12/2026; CesiumJS tự chủ, KHÔNG Cesium ion).
 * Địa cầu + (tùy chọn) ảnh nền OpenStreetMap; cảm biến đặt đúng kinh độ / vĩ độ / cao độ, lỗ khoan là cột đứng tới đầu đo sâu nhất, đầu đo theo độ sâu;
 * bản vẽ MẶT BẰNG có hệ tọa độ phủ lên địa cầu; màu theo ngưỡng, nhấp nháy khi vượt, số tự cập nhật (SSE); bấm cảm biến → Dữ liệu.
 * Bước 3D-2: địa hình DEM; 3D-3: DWG 3D, IFC/BIM. Từ điển vi/en riêng (CO_TU_DIEN_RIENG).
 */
const T = {
  vi: { toMap: '⇄ Bản đồ', toDrawing: '⇄ Đồ họa', project: 'Dự án', drawing: 'Phủ bản vẽ', noDrawing: '— Không phủ bản vẽ —', imagery: 'Ảnh nền OSM', home: 'Về dự án',
    loading: 'Đang tải 3D…', noPos: 'Dự án chưa có cảm biến nào có tọa độ – khai báo vị trí ở Cài đặt › Dự án hoặc Bản đồ.', sensors: (n: number) => `${n} cảm biến`,
    hint: 'Kéo trái: xoay · kéo phải / lăn: phóng · Ctrl + kéo: nghiêng. Địa hình thật (DEM) có ở bước sau.', depth: 'sâu' },
  en: { toMap: '⇄ Map', toDrawing: '⇄ Drawing', project: 'Project', drawing: 'Drape drawing', noDrawing: '— No drawing —', imagery: 'OSM imagery', home: 'To project',
    loading: 'Loading 3D…', noPos: 'No sensor of this project has coordinates yet – set positions in Setup › Project or on the Map.', sensors: (n: number) => `${n} sensors`,
    hint: 'Left-drag: rotate · right-drag / wheel: zoom · Ctrl + drag: tilt. Real terrain (DEM) comes in the next step.', depth: 'depth' },
}

interface P3 { pointId: string; code: string; name: string; pointType: string; lon: number; lat: number; elevation: number | null; tips: { measuredDepthM: number; tipElevationM: number | null }[]; measurementIds: string[] }
interface Live { measurementId: string; value: number | null; unit: string | null; alarm: { rank: number; label: string } | null }
interface Sheet { drawingId: string; name: string; kind: string; sourceType: string; crsId: string | null }
const ACI: Record<number, string> = { 1: '#e53935', 2: '#f9a825', 3: '#2e7d32', 4: '#00838f', 5: '#1565c0', 6: '#8e24aa', 8: '#808080', 9: '#b0b0b0' }

type CesiumNs = typeof import('cesium')

export function Scene3D({ go }: { go: (route: string) => void }) {
  const lang = useContext(LangContext)
  const L = lang === 'en' ? T.en : T.vi
  const box = useRef<HTMLDivElement>(null)
  const cz = useRef<{ C: CesiumNs; viewer: import('cesium').Viewer } | null>(null)
  const [projects, setProjects] = useState<Project[]>([])
  const [project, setProject] = useSharedProject()
  const [pts, setPts] = useState<P3[]>([])
  const [center, setCenter] = useState<{ lon: number; lat: number } | null>(null)
  const [sheets, setSheets] = useState<Sheet[]>([])
  const [drw, setDrw] = useState('')
  const [osm, setOsm] = useState(true)
  const [live, setLive] = useState<Map<string, Live>>(new Map())
  const [busy, setBusy] = useState(true)
  const [err, setErr] = useState<string | null>(null)

  useEffect(() => { api.projects().then(ps => { setProjects(ps); if (!project && ps[0]) setProject(ps[0].projectId) }, e => setErr((e as Error).message)) }, []) // eslint-disable-line react-hooks/exhaustive-deps

  // khởi tạo Cesium (một lần) – không ion, không Bing, không geocoder
  useEffect(() => {
    let dead = false
    ;(window as unknown as { CESIUM_BASE_URL: string }).CESIUM_BASE_URL = '/cesium/'
    import('cesium').then(C => {
      if (dead || !box.current) return
      C.Ion.defaultAccessToken = ''
      const viewer = new C.Viewer(box.current, {
        baseLayer: false, baseLayerPicker: false, geocoder: false, timeline: false, animation: false, navigationHelpButton: false, fullscreenButton: true,
        infoBox: false, selectionIndicator: false, sceneModePicker: true, homeButton: false, terrainProvider: new C.EllipsoidTerrainProvider(),
      })
      viewer.scene.globe.baseColor = C.Color.fromCssColorString('#dfe6e9')
      viewer.scene.screenSpaceCameraController.enableCollisionDetection = false // nhìn được đầu đo dưới mặt đất
      viewer.scene.globe.translucency.enabled = true
      viewer.scene.globe.translucency.frontFaceAlpha = 0.85
      const h = new C.ScreenSpaceEventHandler(viewer.scene.canvas)
      h.setInputAction((e: { position: import('cesium').Cartesian2 }) => {
        const picked = viewer.scene.pick(e.position) as { id?: { properties?: { pointId?: { getValue(): string } } } } | undefined
        const pid = picked?.id?.properties?.pointId?.getValue()
        const pr = (window as unknown as { __aitoProject?: string }).__aitoProject
        if (pid && pr) openDataPage(pr, { point: pid })
      }, C.ScreenSpaceEventType.LEFT_CLICK)
      cz.current = { C, viewer }
      setBusy(false)
    }, e => setErr(String(e)))
    return () => { dead = true; cz.current?.viewer.destroy(); cz.current = null }
  }, [])

  useEffect(() => { (window as unknown as { __aitoProject?: string }).__aitoProject = project }, [project])

  // ảnh nền OSM (tùy chọn – tải không được vẫn có địa cầu + cảm biến + bản vẽ)
  useEffect(() => {
    const z = cz.current; if (!z) return
    const layers = z.viewer.imageryLayers
    layers.removeAll()
    if (osm) layers.addImageryProvider(new z.C.OpenStreetMapImageryProvider({ url: 'https://tile.openstreetmap.org/' }))
  }, [osm, busy])

  const loadScene = useCallback(async () => {
    if (!project) return
    try {
      const r = await fetch(`/api/v1/projects/${project}/scene3d`, { credentials: 'same-origin' })
      const j = await r.json() as { center: { lon: number; lat: number } | null; points: P3[] }
      setPts(j.points); setCenter(j.center)
      const d = await fetch(`/api/v1/projects/${project}/drawings`, { credentials: 'same-origin' })
      const list = d.ok ? (await d.json() as Sheet[]).filter(s => s.kind === 'PLAN' && s.sourceType === 'CAD' && s.crsId) : []
      setSheets(list); setDrw(x => list.some(s => s.drawingId === x) ? x : '')
    } catch (e) { setErr((e as Error).message) }
  }, [project])
  useEffect(() => { void loadScene() }, [loadScene])

  const loadLive = useCallback(async () => {
    if (!project) return
    try { const r = await fetch(`/api/v1/projects/${project}/latest`, { credentials: 'same-origin' }); const j = await r.json() as { values: Live[] }; setLive(new Map(j.values.map(v => [v.measurementId, v]))) } catch { /* giữ số cũ */ }
  }, [project])
  useEffect(() => { void loadLive() }, [loadLive])
  useLive(project, () => { void loadLive() })

  const flyHome = useCallback(() => {
    const z = cz.current; if (!z || !center) return
    z.viewer.camera.flyTo({ destination: z.C.Cartesian3.fromDegrees(center.lon, center.lat - 0.012, 1400), orientation: { heading: 0, pitch: z.C.Math.toRadians(-40), roll: 0 }, duration: 1.2 })
  }, [center])
  useEffect(() => { if (!busy) flyHome() }, [busy, center]) // eslint-disable-line react-hooks/exhaustive-deps

  // cảm biến + lỗ khoan
  useEffect(() => {
    const z = cz.current; if (!z) return
    const { C, viewer } = z
    viewer.entities.removeAll()
    const blinkOn = () => Math.floor(Date.now() / 600) % 2 === 0
    for (const p of pts) {
      const vals = p.measurementIds.map(m => live.get(m)).filter((x): x is Live => !!x)
      const rank = vals.reduce((a, b) => Math.max(a, b.alarm?.rank ?? 0), 0)
      const css = rank >= 3 ? '#d32f2f' : rank === 2 ? '#ef6c00' : rank === 1 ? '#f9a825' : vals.length ? '#2e7d32' : '#9e9e9e'
      const color = C.Color.fromCssColorString(css)
      const ground = p.elevation ?? 0
      const main = vals.find(v => v.value != null)
      const deepest = p.tips.reduce<number | null>((a, t) => t.tipElevationM == null ? a : a == null ? t.tipElevationM : Math.min(a, t.tipElevationM), null)
      viewer.entities.add({
        position: C.Cartesian3.fromDegrees(p.lon, p.lat, ground),
        properties: { pointId: p.pointId },
        point: { pixelSize: rank > 0 ? new C.CallbackProperty(() => blinkOn() ? 16 : 11, false) as unknown as number : 11, color, outlineColor: C.Color.WHITE, outlineWidth: 2,
          disableDepthTestDistance: Number.POSITIVE_INFINITY, heightReference: p.elevation == null ? C.HeightReference.CLAMP_TO_GROUND : C.HeightReference.NONE },
        label: { text: `${p.code}${main ? `\n${main.value!.toFixed(3)} ${main.unit ?? ''}` : ''}`, font: 'bold 13px sans-serif', fillColor: C.Color.BLACK, outlineColor: C.Color.WHITE,
          outlineWidth: 3, style: C.LabelStyle.FILL_AND_OUTLINE, pixelOffset: new C.Cartesian2(0, -24), disableDepthTestDistance: Number.POSITIVE_INFINITY,
          distanceDisplayCondition: new C.DistanceDisplayCondition(0, 8000) },
      })
      if (deepest != null && p.elevation != null) {
        viewer.entities.add({ polyline: { positions: C.Cartesian3.fromDegreesArrayHeights([p.lon, p.lat, ground, p.lon, p.lat, deepest]), width: 4, material: color.withAlpha(0.8) },
          properties: { pointId: p.pointId } })
        for (const t of p.tips) if (t.tipElevationM != null)
          viewer.entities.add({ position: C.Cartesian3.fromDegrees(p.lon, p.lat, t.tipElevationM), properties: { pointId: p.pointId },
            point: { pixelSize: 7, color, disableDepthTestDistance: Number.POSITIVE_INFINITY },
            label: { text: `${L.depth} ${t.measuredDepthM.toFixed(1)} m`, font: '11px sans-serif', pixelOffset: new C.Cartesian2(12, 0), horizontalOrigin: C.HorizontalOrigin.LEFT,
              fillColor: C.Color.BLACK, outlineColor: C.Color.WHITE, outlineWidth: 2, style: C.LabelStyle.FILL_AND_OUTLINE, disableDepthTestDistance: Number.POSITIVE_INFINITY,
              distanceDisplayCondition: new C.DistanceDisplayCondition(0, 1500) } })
      }
    }
  }, [pts, live, busy, L.depth])

  // phủ bản vẽ mặt bằng (đã đổi sang WGS-84 ở máy chủ) – PolylineCollection cho nhanh
  useEffect(() => {
    const z = cz.current; if (!z) return
    const { C, viewer } = z
    const coll = new C.PolylineCollection(); const labels = new C.LabelCollection()
    viewer.scene.primitives.add(coll); viewer.scene.primitives.add(labels)
    let off = false
    if (drw && project) {
      const h = pts.length ? pts.reduce((a, p) => a + (p.elevation ?? 0), 0) / pts.length : 0
      fetch(`/api/v1/projects/${project}/drawings/${drw}/wgs84`, { credentials: 'same-origin' }).then(r => r.json()).then((v: { layers: { c: number | null }[]; items: { k: string; l: number; c: number | null; p: number[]; t: string | null }[] }) => {
        if (off) return
        let nText = 0
        for (const it of v.items) {
          const aci = it.c ?? v.layers[it.l]?.c ?? 7
          const color = C.Color.fromCssColorString(ACI[aci] ?? '#37474f')
          if (it.k === 'T') { if (nText++ < 1500 && it.t) labels.add({ position: C.Cartesian3.fromDegrees(it.p[0], it.p[1], h), text: it.t, font: '11px sans-serif', fillColor: color,
            distanceDisplayCondition: new C.DistanceDisplayCondition(0, 1200) }); continue }
          if (it.p.length < 4) continue
          const pos: number[] = []; for (let i = 0; i < it.p.length; i += 2) pos.push(it.p[i], it.p[i + 1], h)
          if (it.k === 'G') pos.push(it.p[0], it.p[1], h)
          coll.add({ positions: C.Cartesian3.fromDegreesArrayHeights(pos), width: 1.5, material: C.Material.fromType('Color', { color }) })
        }
      }, e => !off && setErr(String(e)))
    }
    return () => { off = true; if (!viewer.isDestroyed()) { viewer.scene.primitives.remove(coll); viewer.scene.primitives.remove(labels) } }
  }, [drw, project, busy, pts])

  return <div className="s3">
    <div className="dv-bar">
      <button type="button" className="small" onClick={() => go('ban-do')}>{L.toMap}</button>
      <button type="button" className="small" onClick={() => go('ban-do/do-hoa')}>{L.toDrawing}</button>
      <select value={project} onChange={e => setProject(e.target.value)} aria-label={L.project}>
        {projects.map(p => <option key={p.projectId} value={p.projectId}>{p.code} – {p.name}</option>)}</select>
      <select value={drw} onChange={e => setDrw(e.target.value)} aria-label={L.drawing}>
        <option value="">{L.noDrawing}</option>{sheets.map(s => <option key={s.drawingId} value={s.drawingId}>{s.name}</option>)}</select>
      <label className="small"><input type="checkbox" checked={osm} onChange={e => setOsm(e.target.checked)} /> {L.imagery}</label>
      <button type="button" className="small" onClick={flyHome} disabled={!center}>⌂ {L.home}</button>
      <span className="grow" /><span className="muted small">{L.sensors(pts.length)}</span>
    </div>
    {err && <div className="alert err" onClick={() => setErr(null)}>{err}</div>}
    {!busy && pts.length === 0 && <div className="alert warn small">{L.noPos}</div>}
    <p className="muted small">{L.hint}</p>
    <div className="s3-view" ref={box}>{busy && <div className="dv-busy muted">{L.loading}</div>}</div>
  </div>
}
