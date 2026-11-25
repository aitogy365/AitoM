import { lazy, Suspense, useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { api, type AlarmStateItem, type DataMeasurement, type Me, type OverviewData, type Project, type SeriesColumn, type SeriesPage, type SeriesRes,
  type SeriesSummary } from '../api'
import type { ASeries } from '../AnalysisChart'
import { msg, tx, type MsgRef } from '../lang/tx'
import { ErrorBox } from '../ui'
import { TrendTab } from './Analysis'
import { ReportsPage } from './Reports'
import { so3, so3Csv } from '../so'

const AnalysisChart = lazy(() => import('../AnalysisChart').then(m => ({ default: m.AnalysisChart })))
const PROJECT_KEY = 'aito.project'
const SEL_KEY = 'aito.du-lieu.chon'
const MAX_SERIES = 4
const PAGE = 200
const CHART_POINTS = 2000
const QUALITY: Record<string, MsgRef> = { VALID: msg('Hợp lệ'), SUSPECT: msg('Nghi vấn'), INVALID: msg('Không hợp lệ'), OTHER: msg('Khác') }
const STATUS: Record<string, [string, MsgRef]> = {
  OK: ['ok', msg('Bình thường')], TRE: ['warn', msg('Trễ số liệu')], CHUA_CO_SO_LIEU: ['', msg('Chưa có số liệu')], CHUA_NOI: ['', msg('Chưa nối thiết bị')],
}
type Preset = '1h' | '24h' | '7d' | '30d' | 'custom'
const PRESETS: [Preset, MsgRef, number][] = [['1h', msg('1 giờ'), 1], ['24h', msg('24 giờ'), 24], ['7d', msg('7 ngày'), 168], ['30d', msg('30 ngày'), 720]]
const RES: [SeriesRes, MsgRef][] = [['RAW', msg('Từng lần đo')], ['HOUR', msg('Giờ')], ['DAY', msg('Ngày')], ['WEEK', msg('Tuần')]]
type View = 'tom-tat' | 'bieu-do' | 'bang' | 'xu-the'
const VIEWS: [View, MsgRef][] = [['tom-tat', msg('Tóm tắt')], ['bieu-do', msg('Biểu đồ')], ['bang', msg('Bảng')], ['xu-the', msg('Xu thế & bất thường')]]

const num = so3 // 3 chữ số thập phân toàn hệ thống
/** Độ phân giải gợi ý theo độ dài khoảng (chủ dự án 25/11): ≤ 1 ngày từng lần đo, ≤ 14 ngày theo giờ, ≤ 120 ngày theo ngày, còn lại theo tuần. */
function autoRes(ms: number): SeriesRes { const h = ms / 3600000; return h <= 24 ? 'RAW' : h <= 24 * 14 ? 'HOUR' : h <= 24 * 120 ? 'DAY' : 'WEEK' }
function fmtT(iso: string | null | undefined, tz: string, res: SeriesRes = 'RAW') {
  if (!iso) return '—'
  const o: Intl.DateTimeFormatOptions = res === 'RAW' ? { year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', second: '2-digit' }
    : res === 'HOUR' ? { year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit' } : { year: 'numeric', month: '2-digit', day: '2-digit' }
  try { const s = new Intl.DateTimeFormat('sv-SE', { timeZone: tz, ...o }).format(new Date(iso)); return res === 'WEEK' ? tx('Tuần từ {a}', { a: s }) : s } catch { return iso }
}
const localInput = (d: Date) => new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 16)

/**
 * Dữ liệu (tái cấu trúc 25/11/2026 – chủ dự án chốt): chọn cảm biến bên trái (tích ≤ 4 để so sánh); khung số mới nhất luôn hiện;
 * thanh Thời gian (1 giờ / 24 giờ / 7 ngày / 30 ngày / Từ–đến) · Xem theo (Từng lần đo / Giờ / Ngày / Tuần, tự gợi ý theo khoảng) ·
 * Hiển thị (Tóm tắt / Biểu đồ / Bảng / Xu thế) – CHỈ phần đang chọn mới tải. Bảng mới nhất ở trên, cuộn xuống tự tải tiếp; gộp có TB/nhỏ nhất/lớn nhất/số mẫu.
 */
export function DataHub({ me, tab, go }: { me: Me; tab?: string; go: (r: string) => void }) {
  const admin = me.role === 'AITOGY_ADMIN'
  const [projects, setProjects] = useState<Project[] | null>(null)
  const [project, setProject] = useState(() => { try { return localStorage.getItem(PROJECT_KEY) ?? '' } catch { return '' } })
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { api.projects().then(p => { setProjects(p); if (!p.some(x => x.projectId === project) && p[0]) setProject(p[0].projectId) }, setError) }, []) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { try { if (project) localStorage.setItem(PROJECT_KEY, project) } catch { /* bỏ qua */ } }, [project])
  const p = projects?.find(x => x.projectId === project)

  if (tab === 'bao-cao') return <>
    <div className="toolbar"><button type="button" onClick={() => go('du-lieu')}>{tx('← Quay lại dữ liệu')}</button></div>
    <ReportsPage />
  </>
  if (projects?.length === 0) return <section className="card"><p className="muted">{tx('Chưa có dự án')}</p></section>
  return (
    <>
      <ErrorBox error={error} />
      {p && <Workspace key={p.projectId} project={p} projects={projects ?? []} setProject={setProject} admin={admin} go={go} />}
    </>
  )
}

function Workspace({ project, projects, setProject, admin, go }: { project: Project; projects: Project[]; setProject: (p: string) => void; admin: boolean; go: (r: string) => void }) {
  const tz = project.timezone
  const [list, setList] = useState<DataMeasurement[] | null>(null)
  const [ov, setOv] = useState<OverviewData | null>(null)
  const [al, setAl] = useState<Record<string, AlarmStateItem>>({})
  const [sel, setSel] = useState<string[]>([])
  const [q, setQ] = useState('')
  const [preset, setPreset] = useState<Preset>('24h')
  const [custom, setCustom] = useState(() => ({ from: localInput(new Date(Date.now() - 86400000)), to: localInput(new Date()) }))
  const [res, setRes] = useState<SeriesRes | null>(null) // null = tự gợi ý theo khoảng
  const [view, setView] = useState<View>('tom-tat')
  const [tick, setTick] = useState(0) // bấm "Làm mới" → khoảng "đến bây giờ" cập nhật
  const [error, setError] = useState<unknown>(null)

  useEffect(() => {
    Promise.all([api.dataMeasurements(project.projectId), api.overview(project.projectId).catch(() => null), api.alarmStates(project.projectId).catch(() => [] as AlarmStateItem[])])
      .then(([l0, o, a]) => {
        const l = l0.filter(m => m.role !== 'INPUT') // theo cảm biến: số đọc thô đầu vào của công thức ẩn phía sau
        setList(l); setOv(o); setAl(Object.fromEntries(a.map(x => [x.measurementId, x])))
        let saved: string[] = []
        try { saved = JSON.parse(localStorage.getItem(SEL_KEY) ?? '[]') as string[] } catch { /* bỏ qua */ }
        const ok = saved.filter(id => l.some(m => m.measurementId === id))
        setSel(ok.length ? ok : l.filter(m => m.acceptedSamples > 0).slice(0, 1).map(m => m.measurementId))
      }, setError)
  }, [project.projectId, tick])
  useEffect(() => { try { localStorage.setItem(SEL_KEY, JSON.stringify(sel)) } catch { /* bỏ qua */ } }, [sel])

  const range = useMemo(() => {
    if (preset === 'custom') { const f = new Date(custom.from), t = new Date(custom.to); return { from: f, to: t, ok: f < t } }
    const to = new Date(); to.setSeconds(0, 0); to.setMinutes(to.getMinutes() + 1)
    const h = PRESETS.find(x => x[0] === preset)![2]
    return { from: new Date(to.getTime() - h * 3600000), to, ok: true }
  }, [preset, custom, tick]) // eslint-disable-line react-hooks/exhaustive-deps
  const effRes = res ?? autoRes(range.to.getTime() - range.from.getTime())

  const toggle = (id: string) => setSel(s => s.includes(id) ? s.filter(x => x !== id) : s.length >= MAX_SERIES ? [...s.slice(1), id] : [...s, id])
  const only = (id: string) => setSel([id])
  const groups = useMemo(() => {
    const k = q.trim().toLowerCase()
    const f = (list ?? []).filter(m => !k || m.code.toLowerCase().includes(k) || (m.pointCode ?? '').toLowerCase().includes(k) || (m.pointName ?? '').toLowerCase().includes(k))
    const g = new Map<string, DataMeasurement[]>()
    for (const m of f) { const key = m.pointCode ? `${m.pointCode} – ${m.pointName ?? ''}` : tx('(chưa gắn điểm)'); g.set(key, [...(g.get(key) ?? []), m]) }
    return [...g.entries()]
  }, [list, q])
  const latest = (id: string) => ov?.sensors.find(s => s.measurementId === id)
  const label = (id: string) => { const m = list?.find(x => x.measurementId === id); return m ? (m.pointCode ?? m.code) : id }
  const primary = list?.find(m => m.measurementId === sel[0])
  const args = { project: project.projectId, ids: sel, from: range.from.toISOString(), to: range.to.toISOString(), res: effRes, tz }

  return (
    <>
      <div className="toolbar data-bar">
        {projects.length > 1 && <select value={project.projectId} onChange={e => setProject(e.target.value)} aria-label={tx('Dự án')}>
          {projects.map(x => <option key={x.projectId} value={x.projectId}>{x.code} – {x.name}</option>)}</select>}
        <span className="grow" />
        <button type="button" onClick={() => setTick(t => t + 1)}>{tx('Làm mới')}</button>
        <button type="button" className="primary" onClick={() => go('du-lieu/bao-cao')}>{tx('Lập báo cáo')}</button>
      </div>

      <div className="split data-split">
        <section className="card list">
          <input className="wide" placeholder={tx('Tìm cảm biến, điểm…')} value={q} onChange={e => setQ(e.target.value)} />
          <p className="muted small">{tx('Bấm để xem; tích ô để so sánh (tối đa {a}).', { a: MAX_SERIES })}</p>
          {list?.length === 0 && <p className="muted">{tx('Dự án chưa có cảm biến.')}</p>}
          {groups.map(([g, ms]) => <div key={g}>
            <div className="group-head small">{g}</div>
            <ul className="items">{ms.map(m => {
              const s = latest(m.measurementId); const a = al[m.measurementId]; const st = s ? STATUS[s.status] : undefined
              return <li key={m.measurementId} className={sel.includes(m.measurementId) ? 'on' : ''} onClick={() => only(m.measurementId)}>
                <span className="row-line">
                  <input type="checkbox" checked={sel.includes(m.measurementId)} onClick={e => e.stopPropagation()} onChange={() => toggle(m.measurementId)} aria-label={tx('So sánh')} />
                  <span className={'dot ' + (st?.[0] ?? '')} title={st ? tx(st[1]) : ''} />
                  <span className="mono grow">{m.pointCode ?? m.code}</span>
                  <span className="mono">{s?.value == null ? '—' : `${num(s.value)} ${s.unit}`}</span>
                </span>
                {a?.state === 'ACTIVE' && <span className={'tag small ' + (a.level === 'RED' ? 'err' : 'warn')}>{tx('Vượt {a}', { a: a.levelLabel })}</span>}
              </li>
            })}</ul>
          </div>)}
        </section>

        <section className="card detail">
          {sel.length === 0 ? <p className="muted">{tx('Chọn một cảm biến ở bên trái.')}</p> : <>
            {/* khung số mới nhất – luôn hiện, nhẹ nhất */}
            <div className="now-strip">{sel.map(id => {
              const s = latest(id); const a = al[id]; const st = s ? STATUS[s.status] : undefined
              return <div key={id} className="now-card">
                <span className="mono small">{label(id)}</span>
                <b className="mono">{s?.value == null ? '—' : `${num(s.value)} ${s.unit}`}</b>
                <span className="muted small">{s?.measuredAt ? fmtT(s.measuredAt, tz) : tx('Chưa có số liệu')}
                  {st && <> · {tx(st[1])}</>}{a?.state === 'ACTIVE' ? <span className={'tag small ' + (a.level === 'RED' ? 'err' : 'warn')}> {tx('Vượt {a}', { a: a.levelLabel })}</span>
                    : a ? <> · {tx('Không vượt')}</> : null}</span>
              </div>
            })}</div>

            <div className="seg-bar">
              <span className="seg-label">{tx('Thời gian')}</span>
              <div className="lang" role="group">{PRESETS.map(([k, l]) => <button key={k} type="button" className={preset === k ? 'on' : ''} onClick={() => setPreset(k)}>{tx(l)}</button>)}
                <button type="button" className={preset === 'custom' ? 'on' : ''} onClick={() => setPreset('custom')}>{tx('Từ… đến…')}</button></div>
              {preset === 'custom' && <span className="row-line">
                <input type="datetime-local" value={custom.from} onChange={e => setCustom(c => ({ ...c, from: e.target.value }))} aria-label={tx('Từ')} />
                <span>→</span>
                <input type="datetime-local" value={custom.to} onChange={e => setCustom(c => ({ ...c, to: e.target.value }))} aria-label={tx('Đến')} /></span>}
            </div>
            <div className="seg-bar">
              <span className="seg-label">{tx('Xem theo')}</span>
              <div className="lang" role="group">{RES.map(([k, l]) => <button key={k} type="button" className={effRes === k ? 'on' : ''} onClick={() => setRes(k)}>{tx(l)}</button>)}</div>
              {res !== null && <button type="button" className="small" onClick={() => setRes(null)}>{tx('Tự chọn theo khoảng')}</button>}
            </div>
            <div className="seg-bar">
              <span className="seg-label">{tx('Hiển thị')}</span>
              <div className="lang" role="group">{VIEWS.map(([k, l]) => <button key={k} type="button" className={view === k ? 'on' : ''} onClick={() => setView(k)}
                disabled={k === 'xu-the' && sel.length > 1}>{tx(l)}</button>)}</div>
            </div>

            <ErrorBox error={error} />
            {!range.ok ? <p className="alert warn">{tx('Thời điểm "Từ" phải trước "Đến".')}</p> : <>
              {view === 'tom-tat' && <SummaryView key={JSON.stringify(args)} {...args} />}
              {view === 'bieu-do' && <ChartView key={JSON.stringify(args)} {...args} />}
              {view === 'bang' && <TableView key={JSON.stringify(args)} {...args} projectCode={project.code} />}
              {view === 'xu-the' && primary && <>
                <TrendTab project={project.projectId} m={primary.measurementId} code={primary.pointCode ?? primary.code} from={range.from} to={range.to} admin={false} />
                {admin && <p className="muted small">{tx('Kết luận các mục cần xem xét ở')} <a href="#/cai-dat/bat-thuong">{tx('Cài đặt › Duyệt bất thường')}</a>.</p>}
              </>}
            </>}
          </>}
        </section>
      </div>
    </>
  )
}

interface ViewArgs { project: string; ids: string[]; from: string; to: string; res: SeriesRes; tz: string }

// ======================================================================= Tóm tắt
function SummaryView({ project, ids, from, to, tz }: ViewArgs) {
  const [rows, setRows] = useState<SeriesSummary[] | null>(null)
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { api.dataSummary(project, ids, from, to).then(setRows, setError) }, []) // eslint-disable-line react-hooks/exhaustive-deps
  if (error) return <ErrorBox error={error} />
  if (!rows) return <p className="muted">{tx('Đang tải…')}</p>
  return <div className="tiles small-tiles">{rows.map(s => <div key={s.measurementId} className="tile">
    <span className="mono">{s.label}{s.engineering && <span className="tag small"> {tx('đã quy đổi')}</span>}</span>
    {s.n === 0 ? <span className="muted">{tx('Không có số đo hợp lệ trong khoảng này.')}</span> : <dl className="kv-grid small">
      <dt>{tx('Mới nhất')}</dt><dd className="mono">{num(s.last)} {s.unit} <span className="muted">· {fmtT(s.lastAt, tz)}</span></dd>
      <dt>{tx('Nhỏ nhất')}</dt><dd className="mono">{num(s.min)} {s.unit}</dd>
      <dt>{tx('Lớn nhất')}</dt><dd className="mono">{num(s.max)} {s.unit}</dd>
      <dt>{tx('Trung bình')}</dt><dd className="mono">{num(s.avg)} {s.unit}</dd>
      <dt>{tx('Thay đổi trong khoảng')}</dt><dd className="mono">{s.first != null && s.last != null ? `${num(s.last - s.first)} ${s.unit}` : '—'}</dd>
      <dt>{tx('Số mẫu')}</dt><dd className="mono">{s.n}{s.bad > 0 && <span className="warn-text"> · {tx('{a} không hợp lệ', { a: s.bad })}</span>}</dd>
    </dl>}
  </div>)}</div>
}

// ======================================================================= Biểu đồ
function ChartView({ project, ids, from, to, res, tz }: ViewArgs) {
  const [page, setPage] = useState<SeriesPage | null>(null)
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { api.dataSeries(project, ids, from, to, res, null, CHART_POINTS).then(setPage, setError) }, []) // eslint-disable-line react-hooks/exhaustive-deps
  if (error) return <ErrorBox error={error} />
  if (!page) return <p className="muted">{tx('Đang tải…')}</p>
  const asc = [...page.rows].reverse()
  const series: ASeries[] = page.columns.map((c, i) => ({
    label: res === 'RAW' ? c.label : `${c.label} (${tx('TB')})`, unit: c.unit, gaps: [],
    points: asc.filter(r => r.cells[i] != null).map(r => { const x = r.cells[i]!; return { t: r.t, v: x.avg, q: x.quality ?? (x.n === 0 ? 'INVALID' : 'VALID'), flags: [], inc: true } }),
  }))
  if (series.every(s => s.points.length === 0)) return <p className="muted">{tx('Không có số đo trong khoảng này.')}</p>
  return <>
    <Suspense fallback={<div className="chart" />}><AnalysisChart series={series} tz={tz} /></Suspense>
    {page.nextBefore && <p className="muted small">{tx('Đang vẽ {a} mốc gần nhất. Chọn xem theo Giờ/Ngày/Tuần để thấy trọn khoảng.', { a: page.rows.length })}</p>}
    {res !== 'RAW' && <p className="muted small">{tx('Đường vẽ là giá trị trung bình mỗi khoảng; nhỏ nhất/lớn nhất xem ở Bảng.')}</p>}
  </>
}

// ======================================================================= Bảng – mới nhất ở trên, cuộn tự tải tiếp
function TableView({ project, ids, from, to, res, tz, projectCode }: ViewArgs & { projectCode: string }) {
  const [cols, setCols] = useState<SeriesColumn[]>([])
  const [rows, setRows] = useState<SeriesPage['rows']>([])
  const [next, setNext] = useState<string | null | undefined>(undefined) // undefined = chưa tải trang đầu; null = hết
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const box = useRef<HTMLDivElement>(null)
  const end = useRef<HTMLDivElement>(null)

  const more = useCallback(async () => {
    if (busy || next === null) return
    setBusy(true)
    try {
      const p = await api.dataSeries(project, ids, from, to, res, next ?? null, PAGE)
      setCols(p.columns); setRows(r => [...r, ...p.rows]); setNext(p.nextBefore)
    } catch (e) { setError(e) } finally { setBusy(false) }
  }, [busy, next, project, ids, from, to, res])
  useEffect(() => { void more() }, []) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => {
    const el = end.current; if (!el || !box.current) return
    const o = new IntersectionObserver(es => { if (es.some(x => x.isIntersecting)) void more() }, { root: box.current, rootMargin: '200px' })
    o.observe(el); return () => o.disconnect()
  }, [more])

  const exportCsv = async () => {
    setBusy(true)
    try {
      const all: SeriesPage['rows'] = []; let cur: string | null = null; let c: SeriesColumn[] = cols
      do { const p: SeriesPage = await api.dataSeries(project, ids, from, to, res, cur, 2000); c = p.columns; all.push(...p.rows); cur = p.nextBefore } while (cur && all.length < 100000)
      const head = ['thoi_diem', ...c.flatMap(x => res === 'RAW' ? [`${x.label}_${x.unit}`, `${x.label}_chat_luong`] : [`${x.label}_tb`, `${x.label}_nho_nhat`, `${x.label}_lon_nhat`, `${x.label}_so_mau`])]
      const lines = [head.join(','), ...all.map(r => [fmtT(r.t, tz, res), ...r.cells.flatMap(x => res === 'RAW' ? [so3Csv(x?.avg), x?.quality ?? ''] : [so3Csv(x?.avg), so3Csv(x?.min), so3Csv(x?.max), x ? String(x.n) : ''])].join(','))]
      const url = URL.createObjectURL(new Blob(['﻿' + lines.join('\r\n')], { type: 'text/csv;charset=utf-8' }))
      const a = document.createElement('a'); a.href = url; a.download = `${projectCode}-du-lieu-${res.toLowerCase()}.csv`; a.click(); setTimeout(() => URL.revokeObjectURL(url), 1000)
    } catch (e) { setError(e) } finally { setBusy(false) }
  }

  const rawCol = (c: SeriesColumn) => res === 'RAW' && c.engineering
  return <>
    <div className="toolbar"><span className="muted small grow">{tx('Mới nhất ở trên – cuộn xuống để xem tiếp. Đã tải {a} dòng.', { a: rows.length })}</span>
      <button type="button" disabled={busy || rows.length === 0} onClick={() => void exportCsv()}>{tx('Xuất CSV')}</button></div>
    <ErrorBox error={error} />
    <div className="scroll table-scroll" ref={box}>
      <table className="grid small sticky-head">
        <thead>
          {cols.length > 1 && <tr><th />{cols.map(c => <th key={c.measurementId} colSpan={res === 'RAW' ? (rawCol(c) ? 3 : 2) : 4} className="ta-c">{c.label}</th>)}</tr>}
          <tr><th>{res === 'RAW' ? tx('Thời điểm đo') : tx('Khoảng')}</th>{cols.map(c => res === 'RAW'
            ? <Frag key={c.measurementId}><th className="right">{tx('Giá trị ({a})', { a: c.unit })}</th>{rawCol(c) && <th className="right">{tx('Số đo gốc')}</th>}<th>{tx('Chất lượng')}</th></Frag>
            : <Frag key={c.measurementId}><th className="right">{tx('TB ({a})', { a: c.unit })}</th><th className="right">{tx('Nhỏ nhất')}</th><th className="right">{tx('Lớn nhất')}</th><th className="right">{tx('Số mẫu')}</th></Frag>)}</tr>
        </thead>
        <tbody>{rows.map(r => <tr key={r.t}>
          <td className="mono nowrap">{fmtT(r.t, tz, res)}</td>
          {r.cells.map((x, i) => res === 'RAW'
            ? <Frag key={i}><td className="mono right">{x ? num(x.avg) : ''}</td>
                {rawCol(cols[i]) && <td className="mono right muted">{x?.inputs?.map(v => `${num(v.value)} ${v.unit}`).join(' · ') ?? ''}</td>}
                <td>{x && <span className={'tag ' + (x.quality === 'VALID' ? 'ok' : x.quality === 'SUSPECT' ? 'warn' : 'off')}>{tx(QUALITY[x.quality ?? 'OTHER'] ?? QUALITY.OTHER)}</span>}</td></Frag>
            : <Frag key={i}><td className="mono right">{x ? num(x.avg) : ''}</td><td className="mono right">{x ? num(x.min) : ''}</td><td className="mono right">{x ? num(x.max) : ''}</td>
                <td className="mono right">{x ? <>{x.n}{x.bad > 0 && <span className="warn-text" title={tx('Không hợp lệ')}> +{x.bad}</span>}</> : ''}</td></Frag>)}
        </tr>)}</tbody>
      </table>
      <div ref={end} className="muted small ta-c">{busy ? tx('Đang tải…') : next === null ? (rows.length === 0 ? tx('Không có số đo trong khoảng này.') : tx('Hết dữ liệu trong khoảng.')) : ''}</div>
    </div>
  </>
}

function Frag({ children }: { children: React.ReactNode }) { return <>{children}</> }
