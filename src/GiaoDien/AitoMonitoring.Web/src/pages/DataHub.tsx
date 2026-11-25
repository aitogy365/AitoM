import { lazy, Suspense, useCallback, useEffect, useMemo, useState } from 'react'
import { api, type AlarmStateItem, type DataMeasurement, type Me, type OverviewData, type Project } from '../api'
import type { ASeries, APoint } from '../AnalysisChart'
import { msg, tx, type MsgRef } from '../lang/tx'
import { ErrorBox } from '../ui'
import { TrendTab } from './Analysis'
import { ReportsPage } from './Reports'

const AnalysisChart = lazy(() => import('../AnalysisChart').then(m => ({ default: m.AnalysisChart })))
const PROJECT_KEY = 'aito.project'
const SEL_KEY = 'aito.du-lieu.chon'
const MAX_SERIES = 4
/** raw: số đo gốc (mA, Hz, °C…) theo từng điểm – chỉ có khi hiện kết quả kỹ thuật. */
type Series = ASeries & { eng: boolean; raw?: string[] }
const QUALITY: Record<string, MsgRef> = { VALID: msg('Hợp lệ'), SUSPECT: msg('Nghi vấn'), INVALID: msg('Không hợp lệ'), OTHER: msg('Khác') }
const RANGES: [MsgRef, number][] = [[msg('24 giờ'), 1], [msg('7 ngày'), 7], [msg('30 ngày'), 30], [msg('90 ngày'), 90]]
const STATUS: Record<string, [string, MsgRef]> = {
  OK: ['ok', msg('Bình thường')], TRE: ['warn', msg('Trễ số liệu')], CHUA_CO_SO_LIEU: ['', msg('Chưa có số liệu')], CHUA_NOI: ['', msg('Chưa nối thiết bị')],
}

/** Xuất đúng số liệu đang hiển thị (giá trị kỹ thuật nếu cảm biến đã quy đổi), giờ theo múi giờ dự án. */
function downloadCsv(series: Series[], tz: string, code: string) {
  const esc = (v: string) => /[",\n;]/.test(v) ? `"${v.replace(/"/g, '""')}"` : v
  const lines = ['sensor,measured_at,value,unit,quality']
  for (const s of series) for (const p of s.points) lines.push([s.label, fmt(p.t, tz), p.v == null ? '' : String(p.v), s.unit, p.q].map(esc).join(','))
  const url = URL.createObjectURL(new Blob(['﻿' + lines.join('\r\n')], { type: 'text/csv;charset=utf-8' }))
  const a = document.createElement('a'); a.href = url; a.download = `${code}-du-lieu.csv`; a.click(); setTimeout(() => URL.revokeObjectURL(url), 1000)
}

const num = (v: number | null | undefined) => v == null ? '—' : v.toLocaleString(undefined, { maximumFractionDigits: 4 })
function fmt(iso: string | null | undefined, tz: string) {
  if (!iso) return '—'
  try { return new Intl.DateTimeFormat('sv-SE', { timeZone: tz, year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', second: '2-digit' }).format(new Date(iso)) } catch { return iso }
}

/**
 * Dữ liệu – một màn hình làm việc (tái cấu trúc triệt để 24/11/2026): chọn cảm biến bên trái (tích nhiều để so sánh), biểu đồ + tóm tắt ở giữa,
 * mở rộng Xu thế & bất thường / Bảng số liệu ngay bên dưới; Lập báo cáo và Xuất CSV trên cùng một thanh công cụ. Không có thẻ lồng.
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
  const [days, setDays] = useState(7)
  const [series, setSeries] = useState<Series[] | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [open, setOpen] = useState<'' | 'xt' | 'bang'>('')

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
  }, [project.projectId])
  useEffect(() => { try { localStorage.setItem(SEL_KEY, JSON.stringify(sel)) } catch { /* bỏ qua */ } }, [sel])

  const range = useMemo(() => { const to = new Date(); to.setSeconds(0, 0); return { from: new Date(to.getTime() - days * 86400000), to } }, [days])
  const load = useCallback(async () => {
    if (!list || sel.length === 0) { setSeries([]); return }
    setBusy(true); setError(null)
    try {
      const out = await Promise.all(sel.map(async id => {
        const m = list.find(x => x.measurementId === id)!
        const label = m.pointCode ? `${m.pointCode} · ${m.code}` : m.code
        // Có công thức/hệ số đã duyệt → hiện kết quả kỹ thuật; chưa có → số đo gốc (người xem chỉ thấy một con số)
        const e = await api.engineering(project.projectId, id, range.from.toISOString(), range.to.toISOString()).catch(() => null)
        if (e && e.rows.some(r => r.value !== null)) {
          // điểm không tính được giữ null để biểu đồ đứt nét, không vẽ thành 0
          const points: APoint[] = e.rows.map(r => ({ t: r.measuredAt, v: r.value, q: r.quality, flags: [], inc: r.value === null || r.quality !== 'INVALID' }))
          const raw = e.rows.map(r => (r.inputs ?? []).map(x => x.value === null ? '—' : `${num(x.value)} ${x.unit}`).join(' · '))
          return { label, unit: e.rows.find(r => r.value !== null)?.unit ?? m.canonicalUnit, points, gaps: [], eng: true, raw } as Series
        }
        const s = await api.analyticsSeries(project.projectId, id, range.from.toISOString(), range.to.toISOString())
        return { label, unit: s.unit, points: s.points, gaps: s.gaps, eng: false } as Series
      }))
      setSeries(out)
    } catch (e) { setError(e); setSeries(null) } finally { setBusy(false) }
  }, [project.projectId, list, sel, range])
  useEffect(() => { void load() }, [load])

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
  const primary = list?.find(m => m.measurementId === sel[0])

  return (
    <>
      <div className="toolbar data-bar">
        {projects.length > 1 && <select value={project.projectId} onChange={e => setProject(e.target.value)} aria-label={tx('Dự án')}>
          {projects.map(x => <option key={x.projectId} value={x.projectId}>{x.code} – {x.name}</option>)}</select>}
        <div className="lang" role="group">{RANGES.map(([l, d]) => <button key={d} type="button" className={d === days ? 'on' : ''} onClick={() => setDays(d)}>{tx(l)}</button>)}</div>
        <span className="grow" />
        {series && series.some(s => s.points.length > 0) && <button type="button" onClick={() => downloadCsv(series, tz, project.code)}>{tx('Xuất CSV')}</button>}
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
                  <span className="mono grow">{m.code}</span>
                  <span className="mono">{s?.value == null ? '—' : `${num(s.value)} ${s.unit}`}</span>
                </span>
                <span className="muted small">{s?.measuredAt ? fmt(s.measuredAt, tz) : tx('Chưa có số liệu')}
                  {a?.state === 'ACTIVE' && <span className={'tag small ' + (a.level === 'RED' ? 'err' : 'warn')}> {tx('Vượt {a}', { a: a.levelLabel })}</span>}</span>
              </li>
            })}</ul>
          </div>)}
        </section>

        <section className="card detail">
          {sel.length === 0 ? <p className="muted">{tx('Chọn một cảm biến ở bên trái.')}</p> : <>
            <ErrorBox error={error} />
            {busy && !series && <p className="muted">{tx('Đang tải…')}</p>}
            {series && <>
              <div className="tiles small-tiles">{series.map((s, i) => {
                const v = s.points.filter(p => p.inc && p.v !== null).map(p => p.v!)
                const last = [...s.points].reverse().find(p => p.inc && p.v !== null)
                return <div key={i} className="tile">
                  <span className="mono">{s.label}{s.eng && <span className="tag small"> {tx('đã quy đổi')}</span>}</span>
                  <b>{last ? `${num(last.v)} ${s.unit}` : '—'}</b>
                  <span>{v.length ? tx('nhỏ nhất {a} · lớn nhất {b} · thay đổi {c}', { a: num(Math.min(...v)), b: num(Math.max(...v)), c: num(v[v.length - 1] - v[0]) }) : tx('Không có số đo hợp lệ trong khoảng này.')}</span>
                  {s.gaps.length > 0 && <span className="warn-text">{tx('{a} khoảng thiếu số liệu', { a: s.gaps.length })}</span>}
                </div>
              })}</div>
              {series.every(s => s.points.length === 0) ? <p className="muted">{tx('Không có số đo trong khoảng này.')}</p>
                : <Suspense fallback={<div className="chart" />}><AnalysisChart series={series} tz={tz} /></Suspense>}
              <p className="muted small">{tx('Nền xám = khoảng thiếu số liệu (không vẽ thành 0). ◆ đỏ = điểm lệch/xung đột/không hợp lệ; ▲ vàng = nghi vấn. Kéo/cuộn để phóng to.')}</p>
            </>}

            {primary && <>
              <button type="button" className="expander" onClick={() => setOpen(open === 'xt' ? '' : 'xt')}>{open === 'xt' ? '▾' : '▸'} {tx('Xu thế & bất thường – {a}', { a: primary.code })}</button>
              {open === 'xt' && <>
                <TrendTab project={project.projectId} m={primary.measurementId} code={primary.code} from={range.from} to={range.to} admin={false} />
                {admin && <p className="muted small">{tx('Kết luận các mục cần xem xét ở')} <a href="#/cai-dat/bat-thuong">{tx('Cài đặt › Duyệt bất thường')}</a>.</p>}
              </>}
              <button type="button" className="expander" onClick={() => setOpen(open === 'bang' ? '' : 'bang')}>{open === 'bang' ? '▾' : '▸'} {tx('Bảng số liệu – {a}', { a: primary.code })}</button>
              {open === 'bang' && series?.[0] && <div className="scroll"><table className="grid small">
                <thead><tr><th>{tx('Thời điểm đo')}</th><th className="right">{tx('Giá trị')}</th><th>{tx('Đơn vị')}</th>
                  {series[0].raw && <th className="right">{tx('Số đo gốc')}</th>}<th>{tx('Chất lượng')}</th></tr></thead>
                <tbody>{series[0].points.map((r, i) => ({ r, raw: series[0].raw?.[i] })).reverse().map(({ r, raw }, i) => <tr key={i}>
                  <td className="mono">{fmt(r.t, tz)}</td><td className="mono right">{r.v === null ? '—' : r.v}</td><td>{series[0].unit}</td>
                  {series[0].raw && <td className="mono right">{raw || '—'}</td>}
                  <td><span className={'tag ' + (r.q === 'VALID' ? 'ok' : r.q === 'SUSPECT' ? 'warn' : 'off')}>{tx(QUALITY[r.q] ?? QUALITY.OTHER)}</span></td></tr>)}</tbody></table></div>}
            </>}
          </>}
        </section>
      </div>
    </>
  )
}

