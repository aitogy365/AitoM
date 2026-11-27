import { lazy, Suspense, useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { api, type AlarmStateItem, type DataMeasurement, type Me, type OverviewData, type Project, type SeriesColumn, type SeriesPage, type SeriesRes,
  type SeriesSummary } from '../api'
import { useSharedProject, readNav, navPush, navReplace, routeOf, type NavParams } from '../nav'
import type { ASeries } from '../AnalysisChart'
import { msg, tx, type MsgRef } from '../lang/tx'
import { ErrorBox } from '../ui'
import { TrendTab } from './Analysis'
import { ReportsPage } from './Reports'
import { so3, so3Csv } from '../so'
import { cycleText } from './cycle'

const AnalysisChart = lazy(() => import('../AnalysisChart').then(m => ({ default: m.AnalysisChart })))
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
type View = 'bieu-do' | 'bang' | 'xu-the'
const VIEWS: [View, MsgRef][] = [['bieu-do', msg('Biểu đồ')], ['bang', msg('Bảng')], ['xu-the', msg('Xu thế & bất thường')]]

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
  // Dự án · cảm biến đang chọn · khung xem nằm trên đường dẫn (#/du-lieu?p=&m=&v=) → nút Quay lại / Back lùi đúng màn hình trước (Sửa lỗi đợt 1, 27/11/2026)
  const [nav, setNav] = useState(() => readNav('du-lieu'))
  useEffect(() => {
    const on = () => setNav(readNav('du-lieu'))
    window.addEventListener('hashchange', on)
    return () => window.removeEventListener('hashchange', on)
  }, [])
  const [projects, setProjects] = useState<Project[] | null>(null)
  const [project, setProject] = useSharedProject(nav?.p)
  useEffect(() => { if (nav?.p && nav.p !== project) setProject(nav.p) }, [nav?.p]) // eslint-disable-line react-hooks/exhaustive-deps
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { api.projects().then(p => { setProjects(p); if (!p.some(x => x.projectId === project) && p[0]) setProject(p[0].projectId) }, setError) }, []) // eslint-disable-line react-hooks/exhaustive-deps
  const p = projects?.find(x => x.projectId === project)

  if (tab === 'bao-cao') return <ReportsPage /> // quay lại: nút "← Dữ liệu" chung trên thanh trên cùng
  if (projects?.length === 0) return <section className="card"><p className="muted">{tx('Chưa có dự án')}</p></section>
  return (
    <>
      <ErrorBox error={error} />
      {p && <Workspace key={p.projectId} project={p} projects={projects ?? []} admin={admin} go={go} want={!nav?.p || nav.p === p.projectId ? nav : null}
        setProject={id => { setProject(id); navPush(routeOf('du-lieu', { p: id })) }} />}
    </>
  )
}

const asView = (v: string | null | undefined): View => VIEWS.some(([k]) => k === v) ? v as View : 'bieu-do'

function Workspace({ project, projects, setProject, admin, go, want }: { project: Project; projects: Project[]; setProject: (p: string) => void; admin: boolean
  go: (r: string) => void; want: NavParams | null }) {
  const wantRef = useRef(want) // chỉ áp dụng lần tải đầu
  const tz = project.timezone
  const [list, setList] = useState<DataMeasurement[] | null>(null)
  const [ov, setOv] = useState<OverviewData | null>(null)
  const [al, setAl] = useState<Record<string, AlarmStateItem>>({})
  const [sel, setSel] = useState<string[]>([])
  const [q, setQ] = useState('')
  const [preset, setPreset] = useState<Preset>('24h')
  const [custom, setCustom] = useState(() => ({ from: localInput(new Date(Date.now() - 86400000)), to: localInput(new Date()) }))
  const [view, setView] = useState<View>(() => asView(want?.v))
  const [tick, setTick] = useState(0) // tự cập nhật: khoảng "đến bây giờ" trượt theo
  const [autoOk, setAutoOk] = useState(true)
  const [error, setError] = useState<unknown>(null)
  const first = useRef(true)
  const listRef = useRef<DataMeasurement[] | null>(null)
  const selRef = useRef(sel); selRef.current = sel
  const viewRef = useRef(view); viewRef.current = view
  /** Ghi màn hình đang xem lên đường dẫn: push = thêm bước lịch sử (đổi cảm biến / khung xem), không thì thay bước hiện tại. */
  const sync = (s: string[], v: View, push: boolean) => {
    const r = routeOf('du-lieu', { p: project.projectId, m: s.join(','), v: v === 'bieu-do' ? null : v })
    if (push) navPush(r); else navReplace(r)
  }

  useEffect(() => {
    Promise.all([api.dataMeasurements(project.projectId), api.overview(project.projectId).catch(() => null), api.alarmStates(project.projectId).catch(() => [] as AlarmStateItem[])])
      .then(([l0, o, a]) => {
        const l = l0.filter(m => m.role !== 'INPUT') // theo cảm biến: số đọc thô đầu vào của công thức ẩn phía sau
        setList(l); setOv(o); setAl(Object.fromEntries(a.map(x => [x.measurementId, x])))
        let saved: string[] = []
        try { saved = JSON.parse(localStorage.getItem(SEL_KEY) ?? '[]') as string[] } catch { /* bỏ qua */ }
        listRef.current = l
        if (!first.current) return // tự cập nhật 60 s: giữ nguyên lựa chọn
        first.current = false
        const w = wantRef.current; wantRef.current = null
        const wantM = (w?.m ?? '').split(',').filter(id => l.some(m => m.measurementId === id)).slice(0, MAX_SERIES)
        if (wantM.length) saved = wantM
        else if (w?.pt) { const ofPoint = l.filter(m => m.pointId === w.pt).slice(0, MAX_SERIES).map(m => m.measurementId); if (ofPoint.length) saved = ofPoint }
        const ok = saved.filter(id => l.some(m => m.measurementId === id))
        const s = ok.length ? ok : l.filter(m => m.acceptedSamples > 0).slice(0, 1).map(m => m.measurementId)
        setSel(s)
        sync(s, viewRef.current, false) // bước lịch sử hiện tại ghi đúng màn hình đang xem
      }, setError)
  }, [project.projectId, tick]) // eslint-disable-line react-hooks/exhaustive-deps
  // Back / Forward / "← Quay lại": đường dẫn đổi → hiện lại đúng cảm biến + khung xem của bước đó
  useEffect(() => {
    const on = () => {
      const n = readNav('du-lieu')
      if (n?.p && n.p !== project.projectId) return
      const ids = (n?.m ?? '').split(',').filter(id => listRef.current?.some(m => m.measurementId === id))
      if (!ids.length) { sync(selRef.current, viewRef.current, false); return } // bấm menu "Dữ liệu" khi đang ở đây: giữ nguyên
      setSel(cur => cur.join(',') === ids.join(',') ? cur : ids)
      setView(asView(n?.v))
    }
    window.addEventListener('hashchange', on)
    return () => window.removeEventListener('hashchange', on)
  }, [project.projectId]) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { try { localStorage.setItem(SEL_KEY, JSON.stringify(sel)) } catch { /* bỏ qua */ } }, [sel])
  // D1 (26/11/2026): không có nút Làm mới – tự cập nhật mỗi 60 giây khi khoảng tính đến hiện tại và đang xem Biểu đồ
  // (Bảng không tự tải lại để khỏi mất vị trí cuộn; Xu thế chạy khi bấm Phân tích).
  useEffect(() => {
    const t = window.setInterval(() => { if (document.visibilityState === 'visible') setAutoOk(true) }, 60000)
    return () => window.clearInterval(t)
  }, [])

  const range = useMemo(() => {
    if (preset === 'custom') { const f = new Date(custom.from), t = new Date(custom.to); return { from: f, to: t, ok: f < t } }
    const to = new Date(); to.setSeconds(0, 0); to.setMinutes(to.getMinutes() + 1)
    const h = PRESETS.find(x => x[0] === preset)![2]
    return { from: new Date(to.getTime() - h * 3600000), to, ok: true }
  }, [preset, custom, tick]) // eslint-disable-line react-hooks/exhaustive-deps
  const effRes = autoRes(range.to.getTime() - range.from.getTime()) // D2: luôn tự chọn theo khoảng (chủ dự án 26/11/2026)

  useEffect(() => {
    if (!autoOk) return
    setAutoOk(false)
    if (preset !== 'custom' && view === 'bieu-do' && list) setTick(t => t + 1)
  }, [autoOk]) // eslint-disable-line react-hooks/exhaustive-deps
  // tích so sánh: thay bước hiện tại (không chồng lịch sử mỗi lần tích); bấm chọn một cảm biến / đổi khung xem: bước mới
  const toggle = (id: string) => { const s = sel.includes(id) ? sel.filter(x => x !== id) : sel.length >= MAX_SERIES ? [...sel.slice(1), id] : [...sel, id]; setSel(s); sync(s, view, false) }
  const only = (id: string) => { if (sel.length === 1 && sel[0] === id) return; setSel([id]); sync([id], view, true) }
  const pickView = (v: View) => { if (v === view) return; setView(v); sync(sel, v, true) }
  const shownView: View = view === 'xu-the' && sel.length > 1 ? 'bieu-do' : view
  const shown = useMemo(() => {
    const k = q.trim().toLowerCase()
    return (list ?? []).filter(m => !k || m.code.toLowerCase().includes(k) || (m.pointCode ?? '').toLowerCase().includes(k) || (m.pointName ?? '').toLowerCase().includes(k))
      .sort((x, y) => (x.pointCode ?? x.code).localeCompare(y.pointCode ?? y.code, undefined, { numeric: true }))
  }, [list, q])
  const latest = (id: string) => ov?.sensors.find(s => s.measurementId === id)
  const label = (id: string) => { const m = list?.find(x => x.measurementId === id); return m ? (m.pointCode ?? m.code) : id }
  const primary = list?.find(m => m.measurementId === sel[0])
  const args = { project: project.projectId, ids: sel, from: range.from.toISOString(), to: range.to.toISOString(), res: effRes, tz }

  const ago = (iso: string | null | undefined) => {
    if (!iso) return tx('Chưa có số liệu')
    const m = Math.round((Date.now() - new Date(iso).getTime()) / 60000)
    return m < 1 ? tx('vừa xong') : m < 60 ? tx('{a} phút trước', { a: m }) : m < 1440 ? tx('{a} giờ trước', { a: Math.round(m / 60) }) : fmtT(iso, tz)
  }
  const alarmChip = (id: string) => { const a = al[id]; return a?.state === 'ACTIVE' ? <span className={'chip ' + (a.level === 'RED' ? 'err' : 'warn')}>{tx('Vượt {a}', { a: a.levelLabel })}</span> : a ? <span className="chip ok">{tx('Không vượt ngưỡng')}</span> : null }

  return (
    <div className="dh">
      <div className="dh-top">
        {projects.length > 1 && <select className="dh-project" value={project.projectId} onChange={e => setProject(e.target.value)} aria-label={tx('Dự án')}>
          {projects.map(x => <option key={x.projectId} value={x.projectId}>{x.code} – {x.name}</option>)}</select>}
        <span className="grow" />
        <button type="button" className="primary" onClick={() => go('du-lieu/bao-cao')}>{tx('Lập báo cáo')}</button>
      </div>

      <div className="dh-work">
        <aside className="card dh-list">
          <input type="search" placeholder={tx('Tìm cảm biến…')} value={q} onChange={e => setQ(e.target.value)} aria-label={tx('Tìm cảm biến…')} />
          {list?.length === 0 && <p className="muted">{tx('Dự án chưa có cảm biến.')}</p>}
          <div className="dh-items">{shown.map(m => {
            const s = latest(m.measurementId); const st = s ? STATUS[s.status] : undefined; const on = sel.includes(m.measurementId)
            return <div key={m.measurementId} className={'dh-sensor' + (on ? ' on' : '')} onClick={() => only(m.measurementId)} role="button" tabIndex={0}
              onKeyDown={e => { if (e.key === 'Enter') only(m.measurementId) }}>
              <input type="checkbox" checked={on} onClick={e => e.stopPropagation()} onChange={() => toggle(m.measurementId)} aria-label={tx('So sánh')} title={tx('Tích để so sánh (tối đa {a})', { a: MAX_SERIES })} />
              <span className="dh-name">{m.pointCode ?? m.code}</span>
              <span className="dh-val num">{s?.value == null ? '—' : num(s.value)}{s?.value != null && <small>{s.unit}</small>}</span>
              <span className="dh-sub">{m.pointName && m.pointName !== m.pointCode ? m.pointName : m.quantityCode}</span>
              <span className="dh-age"><span className={'dot ' + (st?.[0] ?? '')} title={st ? tx(st[1]) : ''} />{ago(s?.measuredAt)}</span>
              {al[m.measurementId]?.state === 'ACTIVE' && <span className="dh-alarm">{alarmChip(m.measurementId)}</span>}
            </div>
          })}</div>
        </aside>

        <section className="card dh-panel">
          {sel.length === 0 ? <p className="muted">{tx('Chọn một cảm biến ở bên trái.')}</p> : <>
            {sel.length === 1 ? (() => {
              const id = sel[0]; const s = latest(id); const st = s ? STATUS[s.status] : undefined
              return <div className="dh-now">
                <div className="dh-who"><span className="muted small">{primary?.pointName && primary.pointName !== primary.pointCode ? `${primary.pointName} · ` : ''}{primary?.quantityCode}</span>
                  <strong>{label(id)}</strong></div>
                <div><span className="dh-big num">{s?.value == null ? '—' : num(s.value)}</span>{s?.value != null && <span className="dh-unit">{s.unit}</span>}</div>
                <div className="dh-chips">
                  <span className="chip">{s?.measuredAt ? fmtT(s.measuredAt, tz) : tx('Chưa có số liệu')}</span>
                  {st && <span className={'chip ' + (st[0] === 'ok' ? 'ok' : st[0] === 'warn' ? 'warn' : '')}>{tx(st[1])}</span>}
                  {alarmChip(id)}
                </div>
              </div>
            })() : <div className="dh-cmp">{sel.map(id => { const s = latest(id)
              return <div key={id} className="dh-cmp-card"><span className="muted small">{label(id)}</span>
                <span><b className="num">{s?.value == null ? '—' : num(s.value)}</b>{s?.value != null && <span className="dh-unit">{s.unit}</span>}</span>
                <span className="muted small">{ago(s?.measuredAt)}</span></div> })}</div>}

            <div className="dh-bar">
              <div className="dh-ctl"><span className="muted small">{tx('Thời gian')}</span>
                <div className="seg" role="group">{PRESETS.map(([k, l]) => <button key={k} type="button" className={preset === k ? 'on' : ''} onClick={() => setPreset(k)}>{tx(l)}</button>)}
                  <button type="button" className={preset === 'custom' ? 'on' : ''} onClick={() => setPreset('custom')}>{tx('Từ… đến…')}</button></div></div>
              {preset === 'custom' && <div className="dh-ctl">
                <input type="datetime-local" value={custom.from} onChange={e => setCustom(c => ({ ...c, from: e.target.value }))} aria-label={tx('Từ')} />
                <span>→</span>
                <input type="datetime-local" value={custom.to} onChange={e => setCustom(c => ({ ...c, to: e.target.value }))} aria-label={tx('Đến')} /></div>}
              <span className="muted small">{tx('Xem theo: {a}', { a: tx(RES.find(r => r[0] === effRes)![1]) })}</span>
            </div>
            <div className="dh-tabs" role="tablist">{VIEWS.map(([k, l]) => <button key={k} type="button" role="tab" aria-selected={shownView === k} className={shownView === k ? 'on' : ''}
              onClick={() => pickView(k)} disabled={k === 'xu-the' && sel.length > 1}>{tx(l)}</button>)}</div>

            <ErrorBox error={error} />
            {!range.ok ? <p className="alert warn">{tx('Thời điểm "Từ" phải trước "Đến".')}</p> : <div className="dh-view">
              {shownView === 'bieu-do' && <><SummaryView key={'s' + JSON.stringify(args)} {...args} /><ChartView key={JSON.stringify(args)} {...args} /></>}
              {shownView === 'bang' && <TableView key={JSON.stringify(args)} {...args} projectCode={project.code} />}
              {shownView === 'xu-the' && primary && <>
                <TrendTab project={project.projectId} m={primary.measurementId} code={primary.pointCode ?? primary.code} from={range.from} to={range.to} admin={false} />
                {admin && <p className="muted small">{tx('Kết luận các mục cần xem xét ở')} <a href="#/cai-dat/bat-thuong">{tx('Cài đặt › Duyệt bất thường')}</a>.</p>}
              </>}
            </div>}
          </>}
        </section>
      </div>
    </div>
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
  return <>
    {rows.map(s => <div key={s.measurementId} className="dh-sum">
      {rows.length > 1 && <div className="dh-sum-head small"><b>{s.label}</b>{s.engineering && <span className="muted"> · {tx('đã quy đổi')}</span>}</div>}
      {s.n === 0 ? <p className="muted">{tx('Không có số đo hợp lệ trong khoảng này.')}</p> : <div className="kpis">
        <div className="kpi"><span>{tx('Mới nhất')}</span><b className="num">{num(s.last)}</b><i>{s.unit} · {fmtT(s.lastAt, tz)}</i></div>
        <div className="kpi"><span>{tx('Nhỏ nhất')}</span><b className="num">{num(s.min)}</b><i>{s.unit}</i></div>
        <div className="kpi"><span>{tx('Lớn nhất')}</span><b className="num">{num(s.max)}</b><i>{s.unit}</i></div>
        <div className="kpi"><span>{tx('Trung bình')}</span><b className="num">{num(s.avg)}</b><i>{s.unit}</i></div>
        <div className="kpi"><span>{tx('Biên độ')}</span><b className="num">{s.min != null && s.max != null ? num(s.max - s.min) : '—'}</b><i>{s.unit}</i></div>
        <div className="kpi"><span>{tx('Số mẫu')}</span><b className="num">{s.n.toLocaleString()}</b>
          <i>{s.bad > 0 ? <span className="warn-text">{tx('{a} không hợp lệ', { a: s.bad })}</span> : tx('hợp lệ')}</i></div>
      </div>}
    </div>)}
  </>
}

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
function TableView(props: ViewArgs & { projectCode: string }) {
  const [all, setAll] = useState(false)
  return <TableList key={String(all)} {...props} all={all} setAll={setAll} />
}

function TableList({ project, ids, from, to, res, tz, projectCode, all, setAll }: ViewArgs & { projectCode: string; all: boolean; setAll: (v: boolean) => void }) {
  const [cols, setCols] = useState<SeriesColumn[]>([])
  const [rows, setRows] = useState<SeriesPage['rows']>([])
  const [next, setNext] = useState<string | null | undefined>(undefined) // undefined = chưa tải trang đầu; null = hết
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const box = useRef<HTMLDivElement>(null)
  const end = useRef<HTMLDivElement>(null)

  // Khóa bằng ref (không bằng state): lần tải đầu và ô "cuộn tới cuối" gọi gần như cùng lúc, state chưa kịp đổi → trước 27/11/2026
  // tải trang đầu HAI lần, bảng hiện mỗi mốc hai dòng (chủ dự án thấy 07:40:00 lặp).
  const inFlight = useRef(false)
  const more = useCallback(async () => {
    if (inFlight.current || next === null) return
    inFlight.current = true; setBusy(true)
    try {
      const p = await api.dataSeries(project, ids, from, to, res, next ?? null, PAGE, all)
      setCols(p.columns); setRows(r => { const seen = new Set(r.map(x => x.t)); return [...r, ...p.rows.filter(x => !seen.has(x.t))] }); setNext(p.nextBefore)
    } catch (e) { setError(e) } finally { inFlight.current = false; setBusy(false) }
  }, [next, project, ids, from, to, res, all])
  useEffect(() => { void more() }, []) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => {
    const el = end.current; if (!el || !box.current) return
    const o = new IntersectionObserver(es => { if (es.some(x => x.isIntersecting)) void more() }, { root: box.current, rootMargin: '200px' })
    o.observe(el); return () => o.disconnect()
  }, [more])

  const exportCsv = async () => {
    setBusy(true)
    try {
      const acc: SeriesPage['rows'] = []; let cur: string | null = null; let c: SeriesColumn[] = cols
      do { const p: SeriesPage = await api.dataSeries(project, ids, from, to, res, cur, 2000, all); c = p.columns; acc.push(...p.rows); cur = p.nextBefore } while (cur && acc.length < 100000)
      const head = ['thoi_diem', ...c.flatMap(x => res === 'RAW' ? [`${x.label}_${x.unit}`, `${x.label}_chat_luong`] : [`${x.label}_tb`, `${x.label}_nho_nhat`, `${x.label}_lon_nhat`, `${x.label}_so_mau`])]
      const lines = [head.join(','), ...acc.map(r => [fmtT(r.t, tz, res), ...r.cells.flatMap(x => res === 'RAW' ? [so3Csv(x?.avg), x?.quality ?? ''] : [so3Csv(x?.avg), so3Csv(x?.min), so3Csv(x?.max), x ? String(x.n) : ''])].join(','))]
      const url = URL.createObjectURL(new Blob(['﻿' + lines.join('\r\n')], { type: 'text/csv;charset=utf-8' }))
      const a = document.createElement('a'); a.href = url; a.download = `${projectCode}-du-lieu-${res.toLowerCase()}.csv`; a.click(); setTimeout(() => URL.revokeObjectURL(url), 1000)
    } catch (e) { setError(e) } finally { setBusy(false) }
  }

  const rawCol = (c: SeriesColumn) => res === 'RAW' && c.engineering
  const mark = cols.find(c => c.atMarkSeconds)?.atMarkSeconds
  return <>
    <div className="toolbar"><span className="muted small grow">{tx('Mới nhất ở trên – cuộn xuống để xem tiếp. Đã tải {a} dòng.', { a: rows.length })}
      {mark ? ' ' + tx('Giá trị tại mốc: mỗi mốc {a} một số đo gần mốc nhất.', { a: cycleText(mark) }) : ''}</span>
      {res === 'RAW' && (mark || all) && <label className="inline" style={{ margin: 0 }}><input type="checkbox" checked={all} onChange={e => setAll(e.target.checked)} /> {tx('Hiện cả số đo gốc')}</label>}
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
