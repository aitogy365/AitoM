import { useCallback, useContext, useEffect, useMemo, useRef, useState } from 'react'
import { api, type Me, type Project } from '../api'
import { LangContext } from '../i18n'
import { openDataPage, useSharedProject } from '../nav'
import { useLive } from '../live'

/**
 * Đồ họa kiểu CAD chạy song song Bản đồ (giai đoạn D, chủ dự án 15/12/2026). Bản vẽ DWG/DXF của công trình làm nền (đơn vị mét, hệ tọa độ của bản vẽ),
 * cảm biến đặt đúng tọa độ, màu theo ngưỡng, nhấp nháy khi vượt, giá trị tự cập nhật (SSE). Thao tác CAD: lăn chuột phóng to/thu nhỏ quanh con trỏ,
 * kéo để di chuyển, «Vừa khung», bật/tắt lớp, đo khoảng cách + phương vị, bắt điểm đầu mút. Chỉ AITOGY tải / xóa bản vẽ. Từ điển vi/en riêng.
 */
const T = {
  vi: {
    toMap: '⇄ Bản đồ', drawing: 'Bản vẽ', none: 'Chưa có bản vẽ nào.', upload: '+ Tải bản vẽ (DWG/DXF)', name: 'Tên bản vẽ', crs: 'Hệ tọa độ của bản vẽ', crsNone: 'Chưa rõ – chỉ đặt điểm cùng hệ',
    unit: 'Đơn vị bản vẽ', unitAuto: 'Theo bản vẽ', send: 'Tải lên', sending: 'Đang chuyển bản vẽ…', del: 'Xóa bản vẽ', confirmDel: 'Xóa bản vẽ này?', fit: 'Vừa khung',
    layers: 'Lớp', measure: 'Đo', measuring: 'Bấm 2 điểm để đo (Esc thoát)', dist: 'Khoảng cách', az: 'Phương vị', sensors: (n: number) => `${n} cảm biến trên bản vẽ`,
    noPos: 'Chưa đặt được cảm biến nào – khai báo hệ tọa độ của bản vẽ hoặc tọa độ cảm biến.', open: 'Mở dữ liệu', loading: 'Đang tải bản vẽ…', pick: 'Chọn tệp',
  },
  en: {
    toMap: '⇄ Map', drawing: 'Drawing', none: 'No drawing yet.', upload: '+ Upload drawing (DWG/DXF)', name: 'Drawing name', crs: 'Drawing coordinate system', crsNone: 'Unknown – only same-CRS points',
    unit: 'Drawing unit', unitAuto: 'From drawing', send: 'Upload', sending: 'Converting drawing…', del: 'Delete drawing', confirmDel: 'Delete this drawing?', fit: 'Fit',
    layers: 'Layers', measure: 'Measure', measuring: 'Click 2 points to measure (Esc to quit)', dist: 'Distance', az: 'Azimuth', sensors: (n: number) => `${n} sensors on the drawing`,
    noPos: 'No sensor could be placed – declare the drawing CRS or sensor coordinates.', open: 'Open data', loading: 'Loading drawing…', pick: 'Choose file',
  },
}

interface Vec { layers: { n: string; c?: number | null; k: number }[]; items: { k: 'L' | 'G' | 'P' | 'T'; l: number; c?: number; p: number[]; t?: string }[]; bbox: number[] }
interface Sheet { drawingId: string; name: string; crsId: string | null; bbox: number[]; itemCount: number; sha256: string }
interface SPoint { pointId: string; code: string; name: string; x: number; y: number; measurementIds: string[] }
interface Live { measurementId: string; value: number | null; unit: string | null; measuredAtUtc: string; alarm: { level: string; label: string; rank: number } | null }

/** Bảng màu ACI rút gọn (1–9) – màu 7 theo chủ đề sáng/tối. */
const ACI: Record<number, string> = { 1: '#e53935', 2: '#f9a825', 3: '#2e7d32', 4: '#00838f', 5: '#1565c0', 6: '#8e24aa', 8: '#808080', 9: '#b0b0b0' }

export function DrawingView({ me, go }: { me: Me; go: (route: string) => void }) {
  const lang = useContext(LangContext)
  const L = lang === 'en' ? T.en : T.vi
  const admin = me.role === 'AITOGY_ADMIN'
  const [projects, setProjects] = useState<Project[]>([])
  const [project, setProject] = useSharedProject()
  const [sheets, setSheets] = useState<Sheet[]>([])
  const [sel, setSel] = useState<string>('')
  const [vec, setVec] = useState<Vec | null>(null)
  const [hidden, setHidden] = useState<Set<number>>(new Set())
  const [pts, setPts] = useState<SPoint[]>([])
  const [live, setLive] = useState<Map<string, Live>>(new Map())
  const [note, setNote] = useState<string | null>(null)
  const [err, setErr] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [up, setUp] = useState<{ file: File | null; name: string; crs: string; unit: string } | null>(null)
  const [crsList, setCrsList] = useState<{ id: string; name: string }[]>([])
  const [measure, setMeasure] = useState(false)
  const [mpts, setMpts] = useState<[number, number][]>([])
  const [hover, setHover] = useState<SPoint | null>(null)
  const cv = useRef<HTMLCanvasElement>(null)
  const view = useRef({ cx: 0, cy: 0, s: 1 }) // tâm (m) + tỷ lệ (px/m)
  const [tick, setTick] = useState(0)
  const redraw = () => setTick(t => t + 1)

  useEffect(() => { api.projects().then(ps => { setProjects(ps); if (!project && ps[0]) setProject(ps[0].projectId) }, e => setErr((e as Error).message)) }, []) // eslint-disable-line react-hooks/exhaustive-deps
  const loadSheets = useCallback(async () => {
    if (!project) return
    try {
      const r = await fetch(`/api/v1/projects/${project}/drawings`, { credentials: 'same-origin' })
      const list = r.ok ? await r.json() as Sheet[] : []
      setSheets(list); setSel(s => list.some(x => x.drawingId === s) ? s : list[0]?.drawingId ?? '')
    } catch (e) { setErr((e as Error).message) }
  }, [project])
  useEffect(() => { setVec(null); setPts([]); void loadSheets() }, [loadSheets])

  const fit = useCallback((b: number[]) => {
    const c = cv.current; if (!c) return
    const w = c.clientWidth, h = c.clientHeight
    view.current = { cx: (b[0] + b[2]) / 2, cy: (b[1] + b[3]) / 2, s: Math.max(1e-6, 0.92 * Math.min(w / Math.max(1e-6, b[2] - b[0]), h / Math.max(1e-6, b[3] - b[1]))) }
    redraw()
  }, [])

  // tải vector + điểm cảm biến của bản vẽ đang chọn
  useEffect(() => {
    if (!project || !sel) return
    let off = false
    setBusy(true); setErr(null)
    Promise.all([
      fetch(`/api/v1/projects/${project}/drawings/${sel}/vector`, { credentials: 'same-origin' }).then(r => r.json() as Promise<Vec>),
      fetch(`/api/v1/projects/${project}/drawings/${sel}/sensors`, { credentials: 'same-origin' }).then(r => r.json() as Promise<{ note: string | null; points: SPoint[] }>),
    ]).then(([v, s]) => { if (off) return; setVec(v); setHidden(new Set()); setPts(s.points); setNote(s.points.length === 0 ? (s.note ?? L.noPos) : null); fit(v.bbox) },
      e => !off && setErr((e as Error).message)).finally(() => !off && setBusy(false))
    return () => { off = true }
  }, [project, sel, fit, L.noPos])

  const loadLive = useCallback(async () => {
    if (!project) return
    try {
      const r = await fetch(`/api/v1/projects/${project}/latest`, { credentials: 'same-origin' })
      if (!r.ok) return
      const j = await r.json() as { values: Live[] }
      setLive(new Map(j.values.map(v => [v.measurementId, v])))
    } catch { /* giữ số cũ */ }
  }, [project])
  useEffect(() => { void loadLive() }, [loadLive])
  useLive(project, () => { void loadLive() })

  // nhấp nháy khi có cảm biến vượt ngưỡng
  const anyAlarm = useMemo(() => pts.some(p => p.measurementIds.some(m => live.get(m)?.alarm)), [pts, live])
  useEffect(() => { if (!anyAlarm) return; const h = window.setInterval(redraw, 600); return () => window.clearInterval(h) }, [anyAlarm])

  const toScreen = (x: number, y: number, w: number, h: number) => { const v = view.current; return [w / 2 + (x - v.cx) * v.s, h / 2 - (y - v.cy) * v.s] as const }
  const toWorld = (sx: number, sy: number) => { const c = cv.current!; const v = view.current; return [v.cx + (sx - c.clientWidth / 2) / v.s, v.cy - (sy - c.clientHeight / 2) / v.s] as const }

  // vẽ
  useEffect(() => {
    const c = cv.current; if (!c) return
    const dpr = window.devicePixelRatio || 1, w = c.clientWidth, h = c.clientHeight
    if (c.width !== Math.round(w * dpr) || c.height !== Math.round(h * dpr)) { c.width = Math.round(w * dpr); c.height = Math.round(h * dpr) }
    const g = c.getContext('2d')!; g.setTransform(dpr, 0, 0, dpr, 0, 0)
    const css = getComputedStyle(c)
    const fg = css.getPropertyValue('--text').trim() || '#222', bg = css.getPropertyValue('--surface').trim() || '#fff'
    g.fillStyle = bg; g.fillRect(0, 0, w, h)
    if (!vec) return
    const col = (aci?: number | null) => aci == null || aci === 7 ? fg : ACI[aci] ?? fg
    g.lineWidth = 1
    const v = view.current
    for (const it of vec.items) {
      if (hidden.has(it.l)) continue
      const color = col(it.c ?? vec.layers[it.l]?.c)
      const p = it.p
      if (it.k === 'T') {
        if (v.s < 0.5) continue // quá nhỏ – không vẽ chữ
        const [sx, sy] = toScreen(p[0], p[1], w, h)
        g.fillStyle = color; g.font = '11px sans-serif'; g.fillText(it.t ?? '', sx, sy); continue
      }
      if (it.k === 'P') { const [sx, sy] = toScreen(p[0], p[1], w, h); g.fillStyle = color; g.fillRect(sx - 1.5, sy - 1.5, 3, 3); continue }
      g.strokeStyle = color; g.beginPath()
      for (let i = 0; i < p.length; i += 2) { const [sx, sy] = toScreen(p[i], p[i + 1], w, h); if (i === 0) g.moveTo(sx, sy); else g.lineTo(sx, sy) }
      if (it.k === 'G') g.closePath()
      g.stroke()
    }
    // cảm biến
    const blink = Math.floor(Date.now() / 600) % 2 === 0
    for (const sp of pts) {
      const vals = sp.measurementIds.map(m => live.get(m)).filter((x): x is Live => !!x)
      const top = vals.reduce<Live | null>((a, b) => (b.alarm?.rank ?? 0) > (a?.alarm?.rank ?? 0) ? b : a ?? b, null)
      const rank = top?.alarm?.rank ?? 0
      const fill = rank >= 3 ? '#d32f2f' : rank === 2 ? '#ef6c00' : rank === 1 ? '#f9a825' : vals.length ? '#2e7d32' : '#9e9e9e'
      const [sx, sy] = toScreen(sp.x, sp.y, w, h)
      if (rank > 0 && blink) { g.beginPath(); g.arc(sx, sy, 13, 0, Math.PI * 2); g.fillStyle = fill + '55'; g.fill() }
      g.beginPath(); g.arc(sx, sy, 6, 0, Math.PI * 2); g.fillStyle = fill; g.fill(); g.strokeStyle = bg; g.lineWidth = 2; g.stroke(); g.lineWidth = 1
      const main = vals.find(x => x.value != null)
      g.fillStyle = fg; g.font = 'bold 12px sans-serif'
      g.fillText(`${sp.code}${main ? `  ${main.value!.toFixed(3)} ${main.unit ?? ''}` : ''}`, sx + 9, sy - 8)
    }
    // đo
    if (mpts.length > 0) {
      g.strokeStyle = '#1565c0'; g.lineWidth = 2; g.beginPath()
      mpts.forEach(([x, y], i) => { const [sx, sy] = toScreen(x, y, w, h); if (i === 0) g.moveTo(sx, sy); else g.lineTo(sx, sy) })
      g.stroke(); g.lineWidth = 1
    }
  }, [vec, hidden, pts, live, mpts, tick]) // eslint-disable-line react-hooks/exhaustive-deps

  useEffect(() => { const on = () => redraw(); window.addEventListener('resize', on); return () => window.removeEventListener('resize', on) }, [])
  useEffect(() => { const on = (e: KeyboardEvent) => { if (e.key === 'Escape') { setMeasure(false); setMpts([]) } }; window.addEventListener('keydown', on); return () => window.removeEventListener('keydown', on) }, [])

  // bắt điểm: đầu mút gần con trỏ trong 8 px
  const snap = (wx: number, wy: number): [number, number] => {
    if (!vec) return [wx, wy]
    const tol = 8 / view.current.s; let best: [number, number] = [wx, wy]; let bd = tol
    for (const it of vec.items) {
      if (hidden.has(it.l) || it.k === 'T') continue
      for (let i = 0; i < it.p.length; i += 2) { const d = Math.hypot(it.p[i] - wx, it.p[i + 1] - wy); if (d < bd) { bd = d; best = [it.p[i], it.p[i + 1]] } }
    }
    return best
  }

  const drag = useRef<{ x: number; y: number; moved: boolean } | null>(null)
  const onDown = (e: React.PointerEvent) => { drag.current = { x: e.clientX, y: e.clientY, moved: false }; (e.target as Element).setPointerCapture(e.pointerId) }
  const onMove = (e: React.PointerEvent) => {
    const r = cv.current!.getBoundingClientRect()
    if (drag.current) {
      const dx = e.clientX - drag.current.x, dy = e.clientY - drag.current.y
      if (Math.abs(dx) + Math.abs(dy) > 2) drag.current.moved = true
      if (drag.current.moved) { view.current.cx -= dx / view.current.s; view.current.cy += dy / view.current.s; drag.current.x = e.clientX; drag.current.y = e.clientY; redraw() }
      return
    }
    const sx = e.clientX - r.left, sy = e.clientY - r.top
    const hit = pts.find(p => { const [px, py] = toScreen(p.x, p.y, r.width, r.height); return Math.hypot(px - sx, py - sy) < 9 }) ?? null
    if (hit !== hover) setHover(hit)
  }
  const onUp = (e: React.PointerEvent) => {
    const d = drag.current; drag.current = null
    if (d?.moved) return
    const r = cv.current!.getBoundingClientRect(); const sx = e.clientX - r.left, sy = e.clientY - r.top
    if (measure) { const [wx, wy] = toWorld(sx, sy); const p = snap(wx, wy); setMpts(m => m.length >= 2 ? [p] : [...m, p]); return }
    if (hover && project) openDataPage(project, { point: hover.pointId, measurement: hover.measurementIds[0] ?? null })
  }
  const onWheel = (e: React.WheelEvent) => {
    const r = cv.current!.getBoundingClientRect(); const sx = e.clientX - r.left, sy = e.clientY - r.top
    const [wx, wy] = toWorld(sx, sy); const k = Math.exp(-e.deltaY * 0.0015)
    const v = view.current; v.s *= k; v.cx = wx - (sx - r.width / 2) / v.s; v.cy = wy + (sy - r.height / 2) / v.s; redraw()
  }

  const openUpload = async () => {
    setUp({ file: null, name: '', crs: '', unit: '' })
    if (crsList.length === 0) try {
      const r = await fetch('/api/v1/geoconvert/crs', { credentials: 'same-origin' }); const j = await r.json() as { crs: { id: string; name: string }[] }
      setCrsList(j.crs.map(c => ({ id: c.id, name: c.name })))
    } catch { /* để trống */ }
  }
  const sendUpload = async () => {
    if (!up?.file || !project) return
    setBusy(true); setErr(null)
    try {
      let blob: Blob = up.file
      if (typeof CompressionStream !== 'undefined') try { blob = await new Response(up.file.stream().pipeThrough(new CompressionStream('gzip'))).blob() } catch { blob = up.file }
      const fd = new FormData(); fd.append('file', blob, up.file.name)
      if (up.name.trim()) fd.append('name', up.name.trim()); if (up.crs) fd.append('crsId', up.crs); if (up.unit) fd.append('unitToMetre', up.unit)
      const r = await fetch(`/api/v1/projects/${project}/drawings`, { method: 'POST', credentials: 'same-origin', headers: { 'X-Aito-Csrf': '1' }, body: fd })
      const j = await r.json().catch(() => null) as { drawingId?: string; detail?: string; title?: string } | null
      if (!r.ok) throw new Error(j?.detail ?? j?.title ?? `HTTP ${r.status}`)
      setUp(null); await loadSheets(); if (j?.drawingId) setSel(j.drawingId)
    } catch (e) { setErr((e as Error).message) } finally { setBusy(false) }
  }
  const del = async () => {
    if (!project || !sel || !window.confirm(L.confirmDel)) return
    await fetch(`/api/v1/projects/${project}/drawings/${sel}`, { method: 'DELETE', credentials: 'same-origin', headers: { 'X-Aito-Csrf': '1' } })
    await loadSheets()
  }

  const md = mpts.length === 2 ? { d: Math.hypot(mpts[1][0] - mpts[0][0], mpts[1][1] - mpts[0][1]),
    az: ((Math.atan2(mpts[1][0] - mpts[0][0], mpts[1][1] - mpts[0][1]) * 180 / Math.PI) + 360) % 360 } : null
  const azTxt = (a: number) => { const d = Math.floor(a), m = Math.floor((a - d) * 60), s = Math.round(((a - d) * 60 - m) * 60); return `${d}°${String(m).padStart(2, '0')}′${String(s).padStart(2, '0')}″` }

  return <div className="dv">
    <div className="dv-bar">
      <button type="button" className="small" onClick={() => go('ban-do')}>{L.toMap}</button>
      <select value={project} onChange={e => setProject(e.target.value)} aria-label="project">
        {projects.map(p => <option key={p.projectId} value={p.projectId}>{p.code} – {p.name}</option>)}</select>
      <select value={sel} onChange={e => setSel(e.target.value)} aria-label={L.drawing} disabled={sheets.length === 0}>
        {sheets.length === 0 && <option value="">{L.none}</option>}
        {sheets.map(s => <option key={s.drawingId} value={s.drawingId}>{s.name}</option>)}</select>
      <button type="button" className="small" onClick={() => vec && fit(vec.bbox)} disabled={!vec}>⤢ {L.fit}</button>
      <button type="button" className={'small' + (measure ? ' primary' : '')} onClick={() => { setMeasure(!measure); setMpts([]) }} disabled={!vec}>📏 {L.measure}</button>
      {admin && <button type="button" className="small" onClick={() => void openUpload()}>{L.upload}</button>}
      {admin && sel && <button type="button" className="small danger" onClick={() => void del()}>{L.del}</button>}
      <span className="grow" />
      {pts.length > 0 && <span className="muted small">{L.sensors(pts.length)}</span>}
    </div>
    {err && <div className="alert err">{err}</div>}
    {note && <div className="alert warn small">{note}</div>}
    {measure && <div className="muted small">{L.measuring}{md && <> · <b>{L.dist}: {md.d.toFixed(3)} m</b> · {L.az}: {azTxt(md.az)}</>}</div>}
    <div className="dv-main">
      <canvas ref={cv} className={'dv-canvas' + (measure ? ' measuring' : hover ? ' hovering' : '')} onPointerDown={onDown} onPointerMove={onMove} onPointerUp={onUp} onWheel={onWheel}
        title={hover ? `${hover.code} – ${hover.name} · ${L.open}` : undefined} />
      {vec && <aside className="dv-layers"><b>{L.layers}</b>{vec.layers.map((l, i) => <label key={l.n} className="small">
        <input type="checkbox" checked={!hidden.has(i)} onChange={() => { const s = new Set(hidden); if (s.has(i)) s.delete(i); else s.add(i); setHidden(s) }} />
        <i style={{ background: l.c == null || l.c === 7 ? 'var(--text)' : ACI[l.c] ?? 'var(--text)' }} /> {l.n} <span className="muted">({l.k})</span></label>)}</aside>}
      {busy && <div className="dv-busy muted">{up ? L.sending : L.loading}</div>}
    </div>
    {up && <div className="card dv-upload">
      <label className="field">{L.pick}<input type="file" accept=".dwg,.dxf" onChange={e => setUp({ ...up, file: e.target.files?.[0] ?? null })} /></label>
      <label className="field">{L.name}<input value={up.name} maxLength={120} onChange={e => setUp({ ...up, name: e.target.value })} /></label>
      <label className="field">{L.crs}<select value={up.crs} onChange={e => setUp({ ...up, crs: e.target.value })}>
        <option value="">{L.crsNone}</option>{crsList.map(c => <option key={c.id} value={c.id}>{c.id} – {c.name}</option>)}</select></label>
      <label className="field">{L.unit}<select value={up.unit} onChange={e => setUp({ ...up, unit: e.target.value })}>
        <option value="">{L.unitAuto}</option><option value="1">m</option><option value="0.001">mm</option><option value="0.01">cm</option></select></label>
      <div className="actions"><button type="button" onClick={() => setUp(null)}>✕</button>
        <button type="button" className="primary" disabled={!up.file || busy} onClick={() => void sendUpload()}>{busy ? L.sending : L.send}</button></div>
    </div>}
  </div>
}
