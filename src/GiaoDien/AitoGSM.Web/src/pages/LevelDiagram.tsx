// Sơ đồ lưới độ cao (SRS sdl.md R01, chủ dự án 03/12/2026): dựng tự động trên MỘT tờ (A4 → A0 → khổ tùy chỉnh), kéo mốc / khóa / dựng lại, xuất PDF véc-tơ một trang / SVG.
// Hình học do máy chủ dựng (chữ đo bằng phông nhúng thật) – xem trước ở đây và PDF xuất dùng chung một mô hình. Không đổi số liệu đo.
import { useEffect, useMemo, useRef, useState } from 'react'

type Txt = { text: string; x: number; y: number; w: number; h: number; ascent: number; pt: number }
type NodeOut = { id: string; code: string; fixed: boolean; x: number; y: number; r: number; name: Txt; height: Txt | null; pinned: boolean }
type EdgeOut = { id: string; from: string; to: string; p: number[]; label: Txt; arrows: { x: number; y: number; angleDeg: number }[]; selfLoop: boolean }
type Box = { x: number; y: number; w: number; h: number }
export type LdResult = {
  ok: boolean; paper: string; pageW: number; pageH: number; custom: boolean; paperReason: string; area: Box; header: Box; footer: Box
  nodes: NodeOut[]; edges: EdgeOut[]; title: string; subtitle: string; note: string
  analysis: { points: number; edges: number; components: number; cycles: number; bridges: number; junctions: number; ends: number; componentKinds: string[]; crossings: number }
  warnings: string[]; errors: string[]; layout: string; algorithm: string; sourceHash: string; strokeMm: number; arrowLenMm: number; arrowWidthMm: number
}
export type LdPointIn = { id: string; code?: string; fixed: boolean; h?: number | null }
export type LdEdgeIn = { id: string; from: string; to: string; deltaH?: number | null; lengthM?: number | null; stations?: number | null }
type Pins = Record<string, { x: number; y: number }>

const PT = 25.4 / 72
const PAPERS = ['auto', 'A4', 'A3', 'A2', 'A1', 'A0'] as const

const TXT = {
  vi: {
    build: 'Dựng sơ đồ', rebuild: 'Dựng lại (giữ mốc đã khóa)', building: 'Đang dựng…', unlock: 'Bỏ khóa tất cả', undo: '↶ Hoàn tác', redo: '↷ Làm lại',
    pdf: 'Xuất PDF', svg: 'Xuất SVG', label: 'Nhãn đoạn', st: 'Số trạm', m: 'Chiều dài (m)', km: 'Chiều dài (km)', dec: 'Số lẻ', paper: 'Khổ giấy', auto: 'Tự động',
    heights: 'Ghi độ cao mốc gốc', fit: 'Vừa khung', zoom: 'Phóng', empty: 'Nhập độ cao gốc và chênh cao đo rồi bấm "Dựng sơ đồ".',
    drag: 'Kéo mốc để chỉnh hình – mốc đã kéo được khóa (viền xanh). Kéo hình không đổi số liệu đo.',
    pts: (n: number) => `${n} mốc`, eds: (n: number) => `${n} đoạn`, cyc: (n: number) => `${n} vòng độc lập`, comp: (n: number) => `${n} nhóm`, cross: (n: number) => `${n} giao cắt (vẽ vượt nét)`,
    locked: (n: number) => `${n} mốc đã khóa`, notOk: 'Chưa đạt – không xuất', print: 'In đúng tỷ lệ 100 %; thu nhỏ khổ lớn xuống A4 không còn bảo đảm độ rõ.',
    stale: 'Số liệu đã thay đổi so với sơ đồ đang xem – bấm Dựng sơ đồ.', restored: 'Đã khôi phục chỉnh sửa đã lưu cho bộ số liệu này.',
  },
  en: {
    build: 'Build diagram', rebuild: 'Rebuild (keep locked points)', building: 'Building…', unlock: 'Unlock all', undo: '↶ Undo', redo: '↷ Redo',
    pdf: 'Export PDF', svg: 'Export SVG', label: 'Segment label', st: 'Stations', m: 'Length (m)', km: 'Length (km)', dec: 'Decimals', paper: 'Sheet', auto: 'Auto',
    heights: 'Show fixed-point heights', fit: 'Fit', zoom: 'Zoom', empty: 'Enter reference heights and height differences, then press "Build diagram".',
    drag: 'Drag points to adjust – dragged points get locked (blue ring). Dragging never changes the measurements.',
    pts: (n: number) => `${n} points`, eds: (n: number) => `${n} segments`, cyc: (n: number) => `${n} independent loops`, comp: (n: number) => `${n} groups`, cross: (n: number) => `${n} crossings (drawn as over-passes)`,
    locked: (n: number) => `${n} locked points`, notOk: 'Not legible – export blocked', print: 'Print at 100 %; shrinking a large sheet to A4 no longer guarantees legibility.',
    stale: 'Data changed since this diagram was built – press Build diagram.', restored: 'Restored the saved edits for this data set.',
  },
}

async function call<T>(path: string, body: unknown, lang: string): Promise<T> {
  const k = (() => { try { return localStorage.getItem('aito.tools.key') } catch { return null } })()
  const h: Record<string, string> = { 'X-Aito-Csrf': '1', 'Accept-Language': lang, 'Content-Type': 'application/json' }
  if (k) h['X-Tools-Key'] = k
  const res = await fetch('/api/v1/tools/level-diagram' + path, { method: 'POST', credentials: 'same-origin', headers: h, body: JSON.stringify(body) })
  if (!res.ok) { let m = `HTTP ${res.status}`; try { const j = await res.json() as { detail?: string; title?: string }; m = j.detail ?? j.title ?? m } catch { /* */ } throw new Error(m) }
  if (path.startsWith('/export')) {
    const blob = await res.blob()
    const name = /filename\*?=(?:UTF-8'')?"?([^";]+)/i.exec(res.headers.get('Content-Disposition') ?? '')?.[1] ?? 'so-do-luoi'
    const url = URL.createObjectURL(blob); const a = document.createElement('a'); a.href = url; a.download = decodeURIComponent(name); a.click(); setTimeout(() => URL.revokeObjectURL(url), 1000)
    return undefined as T
  }
  return await res.json() as T
}

const store = (key: string) => ({
  get: <T,>(): T | null => { try { const s = localStorage.getItem(key); return s ? JSON.parse(s) as T : null } catch { return null } },
  set: (v: unknown) => { try { localStorage.setItem(key, JSON.stringify(v)) } catch { /* trình duyệt chặn – bỏ qua */ } },
})

function chevron(a: { x: number; y: number; angleDeg: number }, len: number, wid: number) {
  const th = a.angleDeg * Math.PI / 180, ux = Math.cos(th), uy = Math.sin(th), nx = -uy, ny = ux
  const tx = a.x + ux * len / 2, ty = a.y + uy * len / 2, bx = a.x - ux * len / 2, by = a.y - uy * len / 2
  return `${bx + nx * wid / 2},${by + ny * wid / 2} ${tx},${ty} ${bx - nx * wid / 2},${by - ny * wid / 2}`
}

export function LevelDiagram({ lang, title, points, edges, byStation }: { lang: 'vi' | 'en'; title: string; points: LdPointIn[]; edges: LdEdgeIn[]; byStation: boolean }) {
  const T = TXT[lang]
  const [mode, setMode] = useState<'stations' | 'm' | 'km'>(byStation ? 'stations' : 'km')
  const [dec, setDec] = useState(byStation ? 0 : 3)
  const [paper, setPaper] = useState<(typeof PAPERS)[number]>('auto')
  const [heights, setHeights] = useState(true)
  const [res, setRes] = useState<LdResult | null>(null)
  const [busy, setBusy] = useState(false); const [err, setErr] = useState<string | null>(null); const [info, setInfo] = useState<string | null>(null)
  const [locked, setLocked] = useState<Pins>({})
  const [past, setPast] = useState<Pins[]>([]); const [future, setFuture] = useState<Pins[]>([])
  const [zoom, setZoom] = useState(0)            // 0 = vừa khung; > 0 px/mm
  const [drag, setDrag] = useState<{ id: string; x: number; y: number } | null>(null)
  const svgRef = useRef<SVGSVGElement>(null)
  useEffect(() => { setMode(byStation ? 'stations' : 'km'); setDec(byStation ? 0 : 3) }, [byStation])

  const srcKey = useMemo(() => JSON.stringify([points.map(p => [p.id, p.fixed]), edges.map(e => [e.id, e.from, e.to])]), [points, edges])
  const [builtKey, setBuiltKey] = useState('')
  const body = (pins?: Pins, paperOverride?: string) => ({
    points, edges,
    options: {
      labelMode: mode, decimals: mode === 'stations' ? 0 : dec, paper: paperOverride ?? paper, showHeights: heights, title,
      pins: pins ? Object.entries(pins).map(([id, p]) => ({ id, x: p.x, y: p.y })) : [],
    },
  })
  const run = async (pins: Pins, paperOverride?: string) => {
    setBusy(true); setErr(null)
    try {
      const r = await call<LdResult>('', body(pins, paperOverride), lang)
      setRes(r); setBuiltKey(srcKey)
      store('aito-ld-' + r.sourceHash).set({ locked: pins, mode, dec, paper, heights })
      return r
    } catch (e) { setErr(e instanceof Error ? e.message : String(e)); return null } finally { setBusy(false) }
  }
  const build = async () => {
    setInfo(null)
    // khôi phục chỉnh sửa đã lưu theo dấu kiểm nguồn (chỉ mốc còn tồn tại)
    const r = await run(locked)
    if (r && Object.keys(locked).length === 0) {
      const saved = store('aito-ld-' + r.sourceHash).get<{ locked: Pins }>()
      const ids = new Set(r.nodes.map(n => n.id))
      const keep = Object.fromEntries(Object.entries(saved?.locked ?? {}).filter(([id]) => ids.has(id)))
      if (Object.keys(keep).length > 0) { setLocked(keep); setInfo(T.restored); await run(keep) }
    }
  }
  const commitPins = async (next: Pins) => {
    setPast(p => [...p.slice(-49), locked]); setFuture([]); setLocked(next)
    // mọi mốc giữ đúng chỗ đang thấy + mốc kéo → máy chủ chỉ dựng lại cung, nhãn, mũi tên (không bố trí lại)
    const all: Pins = Object.fromEntries((res?.nodes ?? []).map(n => [n.id, { x: n.x, y: n.y }]))
    await run({ ...all, ...next }, res && !res.custom ? res.paper : 'auto')
  }
  const undo = async () => { const prev = past.at(-1); if (!prev) return; setPast(p => p.slice(0, -1)); setFuture(f => [locked, ...f]); setLocked(prev); await run(prev) }
  const redo = async () => { const nx = future[0]; if (!nx) return; setFuture(f => f.slice(1)); setPast(p => [...p, locked]); setLocked(nx); await run(nx) }
  const exp = async (fmt: 'pdf' | 'svg') => {
    if (!res) return
    setBusy(true); setErr(null)
    try {
      const all: Pins = Object.fromEntries(res.nodes.map(n => [n.id, { x: n.x, y: n.y }]))
      await call('/export?format=' + fmt, body(Object.keys(locked).length ? all : undefined, Object.keys(locked).length && !res.custom ? res.paper : undefined), lang)
    } catch (e) { setErr(e instanceof Error ? e.message : String(e)) } finally { setBusy(false) }
  }

  // ---- kéo mốc (tọa độ mm của trang)
  const toMm = (ev: React.PointerEvent) => {
    const svg = svgRef.current; if (!svg || !res) return null
    const pt = svg.createSVGPoint(); pt.x = ev.clientX; pt.y = ev.clientY
    const m = svg.getScreenCTM(); if (!m) return null
    const p = pt.matrixTransform(m.inverse())
    return { x: Math.min(res.area.x + res.area.w, Math.max(res.area.x, p.x)), y: Math.min(res.area.y + res.area.h, Math.max(res.area.y, p.y)) }
  }
  const nodeAt = (id: string) => res?.nodes.find(n => n.id === id)
  const pos = (n: NodeOut) => drag?.id === n.id ? drag : n

  const stale = res != null && builtKey !== srcKey
  const width = res ? (zoom > 0 ? res.pageW * zoom : undefined) : undefined
  return <div className="ld">
    <div className="ld-bar">
      <label>{T.label}<select value={mode} onChange={e => setMode(e.target.value as typeof mode)}>
        <option value="stations">{T.st}</option><option value="m">{T.m}</option><option value="km">{T.km}</option></select></label>
      {mode !== 'stations' && <label>{T.dec}<select value={dec} onChange={e => setDec(+e.target.value)}>{[0, 1, 2, 3].map(d => <option key={d} value={d}>{d}</option>)}</select></label>}
      <label>{T.paper}<select value={paper} onChange={e => setPaper(e.target.value as typeof paper)}>{PAPERS.map(p => <option key={p} value={p}>{p === 'auto' ? T.auto : p + (lang === 'vi' ? ' dọc' : ' portrait')}</option>)}</select></label>
      <label className="check"><input type="checkbox" checked={heights} onChange={e => setHeights(e.target.checked)} />{T.heights}</label>
      <span className="grow" />
      <button type="button" className="primary" disabled={busy || edges.length === 0} onClick={() => void (res ? run(locked) : build())}>{busy ? T.building : res ? T.rebuild : T.build}</button>
    </div>
    {err && <div className="alert err">{err}</div>}
    {info && <div className="sg-info" role="status">{info}</div>}
    {stale && <div className="alert warn">{T.stale}</div>}
    {!res && !err && <p className="muted">{T.empty}</p>}
    {res && <>
      <div className="ld-status">
        <b className={res.ok ? 'ok' : 'bad'}>{res.ok ? '✓ ' : '✗ '}{res.paper}{lang === 'vi' ? ' dọc' : ' portrait'}</b>
        <span>{res.paperReason}</span>
      </div>
      <div className="ln-summary">
        <span>{T.pts(res.analysis.points)}</span><span>{T.eds(res.analysis.edges)}</span><span>{T.cyc(res.analysis.cycles)}</span>
        {res.analysis.components > 1 && <span className="warn">{T.comp(res.analysis.components)}</span>}
        {res.analysis.crossings > 0 && <span>{T.cross(res.analysis.crossings)}</span>}
        {res.analysis.componentKinds.slice(0, 3).map((k, i) => <span key={i}>{k}</span>)}
        {Object.keys(locked).length > 0 && <span>{T.locked(Object.keys(locked).length)}</span>}
      </div>
      {res.errors.map((e, i) => <div key={i} className="alert err">{e}</div>)}
      {/* TR-03: hiện đủ mọi cảnh báo (trước chỉ 12, không báo) */}
      {res.warnings.length > 0 && <ul className="ld-warn scroll-y">{res.warnings.map((w, i) => <li key={i}>⚠ {w}</li>)}</ul>}
      <div className="ld-tools">
        <button type="button" disabled={busy || past.length === 0} onClick={() => void undo()}>{T.undo}</button>
        <button type="button" disabled={busy || future.length === 0} onClick={() => void redo()}>{T.redo}</button>
        <button type="button" disabled={busy || Object.keys(locked).length === 0} onClick={() => { setPast(p => [...p, locked]); setFuture([]); setLocked({}); void run({}) }}>{T.unlock}</button>
        <span className="ld-sep" />
        <button type="button" onClick={() => setZoom(0)} className={zoom === 0 ? 'on' : ''}>{T.fit}</button>
        {[2, 3.78, 6].map(z => <button key={z} type="button" className={zoom === z ? 'on' : ''} onClick={() => setZoom(z)}>{z === 3.78 ? '100 %' : `${Math.round(z / 3.78 * 100)} %`}</button>)}
        <span className="grow" />
        <button type="button" className="primary" disabled={busy || !res.ok} title={res.ok ? '' : T.notOk} onClick={() => void exp('pdf')}>{T.pdf}</button>
        <button type="button" disabled={busy || !res.ok} title={res.ok ? '' : T.notOk} onClick={() => void exp('svg')}>{T.svg}</button>
      </div>
      <p className="muted small">{T.drag} {T.print}</p>
      <div className="ld-canvas" style={{ maxHeight: zoom === 0 ? '80vh' : undefined }}>
        <svg ref={svgRef} viewBox={`0 0 ${res.pageW} ${res.pageH}`} width={width} style={zoom === 0 ? { width: '100%', height: 'auto', maxHeight: '80vh' } : undefined}
          className="ld-svg" fontFamily="'Roboto Condensed', Arial, sans-serif" role="img" aria-label={res.title}
          onPointerMove={e => { if (!drag) return; const p = toMm(e); if (p) setDrag({ id: drag.id, ...p }) }}
          onPointerUp={() => { if (!drag) return; const d = drag; setDrag(null); const n = nodeAt(d.id); if (n && (Math.abs(n.x - d.x) > 0.3 || Math.abs(n.y - d.y) > 0.3)) void commitPins({ ...locked, [d.id]: { x: d.x, y: d.y } }) }}>
          <rect width={res.pageW} height={res.pageH} fill="#fff" />
          <rect x={res.area.x} y={res.area.y} width={res.area.w} height={res.area.h} fill="none" stroke="#e3ebf3" strokeWidth={0.3} strokeDasharray="2 2" />
          <text x={res.header.x} y={res.header.y + 4.4} fontSize={12 * PT} fontWeight={700}>{res.title}</text>
          <text x={res.header.x} y={res.header.y + 9.6} fontSize={8.5 * PT} fill="#55606e">{res.subtitle}</text>
          <text x={res.header.x + res.header.w} y={res.header.y + 9.6} fontSize={8.5 * PT} fill="#55606e" textAnchor="end">{res.paper}{lang === 'vi' ? ' dọc' : ' portrait'}</text>
          {res.edges.map(e => {
            const d = `M${e.p[0]} ${e.p[1]}C${e.p[2]} ${e.p[3]} ${e.p[4]} ${e.p[5]} ${e.p[6]} ${e.p[7]}`
            return <g key={e.id}><path d={d} fill="none" stroke="#fff" strokeWidth={res.strokeMm + 1.4} /><path d={d} fill="none" stroke="#000" strokeWidth={res.strokeMm} strokeLinecap="round" /></g>
          })}
          {drag && res.edges.filter(e => e.from === drag.id || e.to === drag.id).map(e => {
            const a = pos(nodeAt(e.from)!), b = pos(nodeAt(e.to)!)
            return <line key={'d' + e.id} x1={a.x} y1={a.y} x2={b.x} y2={b.y} stroke="#1f6fd1" strokeWidth={0.4} strokeDasharray="1.5 1" />
          })}
          {res.edges.flatMap(e => e.arrows.map((a, i) => <polyline key={e.id + 'a' + i} points={chevron(a, res.arrowLenMm, res.arrowWidthMm)} fill="none" stroke="#000" strokeWidth={res.strokeMm * 1.3} strokeLinecap="round" strokeLinejoin="round" />))}
          {res.edges.map(e => <text key={'l' + e.id} x={e.label.x} y={e.label.y + e.label.ascent} fontSize={e.label.pt * PT}>{e.label.text}</text>)}
          {res.nodes.map(n => {
            const p = pos(n); const k = n.r * 0.7071; const isLocked = locked[n.id] != null
            return <g key={n.id} className="ld-node" onPointerDown={ev => { (ev.target as Element).setPointerCapture?.(ev.pointerId); setDrag({ id: n.id, x: n.x, y: n.y }) }}>
              {isLocked && <circle cx={p.x} cy={p.y} r={n.r + 1} fill="none" stroke="#1f6fd1" strokeWidth={0.5} />}
              <circle cx={p.x} cy={p.y} r={n.r} fill="#fff" stroke="#000" strokeWidth={res.strokeMm * 1.2} />
              {n.fixed && <path d={`M${p.x - k} ${p.y - k}L${p.x + k} ${p.y + k}M${p.x - k} ${p.y + k}L${p.x + k} ${p.y - k}`} stroke="#000" strokeWidth={res.strokeMm * 1.2} />}
              <circle cx={p.x} cy={p.y} r={n.r + 2} fill="transparent" style={{ cursor: 'grab' }}><title>{n.code}</title></circle>
              {!drag || drag.id !== n.id
                ? <><text x={n.name.x} y={n.name.y + n.name.ascent} fontSize={n.name.pt * PT} fontWeight={700}>{n.name.text}</text>
                  {n.height && <text x={n.height.x} y={n.height.y + n.height.ascent} fontSize={n.height.pt * PT} fill="#55606e">{n.height.text}</text>}</>
                : <text x={p.x + n.r + 1.5} y={p.y - n.r - 1} fontSize={n.name.pt * PT} fontWeight={700} fill="#1f6fd1">{n.code}</text>}
            </g>
          })}
          <line x1={res.footer.x} y1={res.footer.y} x2={res.footer.x + res.footer.w} y2={res.footer.y} stroke="#c9d3de" strokeWidth={0.25} />
          <text x={res.footer.x} y={res.footer.y + 4.6} fontSize={8.5 * PT}>{res.note}</text>
        </svg>
      </div>
    </>}
  </div>
}
