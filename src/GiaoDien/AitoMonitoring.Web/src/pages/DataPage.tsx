import { Suspense, lazy, useCallback, useEffect, useMemo, useState } from 'react'
import { api, type DataLog, type DataMeasurement, type EngReadings, type Me, type Project, type Readings } from '../api'
import { useT } from '../i18n'
import { ErrorBox } from '../ui'
import { so3 } from '../so'
// ECharts chỉ tải khi cần (tách gói) – trang đăng nhập/menu khác không phải tải thư viện biểu đồ.
const TimeChart = lazy(() => import('../TimeChart').then(m => ({ default: m.TimeChart })))

/**
 * Menu 07 – Dữ liệu (SRS Ch.08): tab Quan trắc (mọi người dùng có quyền dự án) và Chất lượng & Nhật ký (AITOGY).
 * Giờ hiển thị theo múi giờ dự án (REQ-DAT-003). Giá trị là lớp RAW – chưa tính toán kỹ thuật (G3). Lỗi đo ("M") không hiển thị thành 0.
 */
const PROJECT_KEY = 'aito.project' // một dự án đang chọn dùng chung mọi trang
const RANGES: [string, number][] = [['24h', 1], ['7d', 7], ['30d', 30], ['90d', 90]]

function fmt(iso: string | null | undefined, tz: string) {
  if (!iso) return '—'
  try {
    return new Intl.DateTimeFormat('sv-SE', { timeZone: tz, year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', second: '2-digit' }).format(new Date(iso))
  } catch { return iso }
}

export function DataPage({ me }: { me: Me }) {
  const t = useT()
  const [projects, setProjects] = useState<Project[] | null>(null)
  const [project, setProject] = useState(() => { try { return localStorage.getItem(PROJECT_KEY) ?? '' } catch { return '' } })
  const [tab, setTab] = useState<'qt' | 'nk'>('qt')
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { api.projects().then(p => { setProjects(p); if (!p.some(x => x.projectId === project) && p[0]) setProject(p[0].projectId) }, setError) }, []) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { try { if (project) localStorage.setItem(PROJECT_KEY, project) } catch { /* bỏ qua */ } }, [project])
  const p = projects?.find(x => x.projectId === project)
  const admin = me.role === 'AITOGY_ADMIN'

  if (projects?.length === 0) return <section className="card"><p className="muted">{t('none')}</p></section>
  return (
    <>
      <div className="toolbar">
        <label className="inline">{t('project')}
          <select value={project} onChange={e => setProject(e.target.value)}>
            {projects?.map(x => <option key={x.projectId} value={x.projectId}>{x.code} – {x.name}</option>)}
          </select></label>
        {p && <span className="muted small">{t('timezone')}: {p.timezone}</span>}
      </div>
      <div className="tabs">
        <button className={tab === 'qt' ? 'on' : ''} onClick={() => setTab('qt')}>{t('tabObservations')}</button>
        {admin && <button className={tab === 'nk' ? 'on' : ''} onClick={() => setTab('nk')}>{t('tabQualityLog')}</button>}
      </div>
      <ErrorBox error={error} />
      {p && (tab === 'qt' || !admin ? <Observations key={p.projectId} project={p} /> : <QualityLog key={p.projectId} project={p} />)}
    </>
  )
}

function Observations({ project }: { project: Project }) {
  const t = useT()
  const tz = project.timezone
  const [list, setList] = useState<DataMeasurement[] | null>(null)
  const [sel, setSel] = useState<string | null>(null)
  const [days, setDays] = useState(7)
  const [data, setData] = useState<Readings | null>(null)
  const [eng, setEng] = useState<EngReadings | null>(null)
  const [layer, setLayer] = useState<'raw' | 'eng'>('raw')
  const [error, setError] = useState<unknown>(null)
  const [busy, setBusy] = useState(false)
  useEffect(() => {
    api.dataMeasurements(project.projectId).then(l => {
      setList(l)
      let wanted: string | null = null
      try { wanted = localStorage.getItem('aito.menu07.measurement'); localStorage.removeItem('aito.menu07.measurement') } catch { /* bỏ qua */ }
      setSel(l.find(m => m.measurementId === wanted)?.measurementId ?? l.find(m => m.acceptedSamples > 0)?.measurementId ?? l[0]?.measurementId ?? null)
    }, setError)
  }, [project.projectId])
  const range = useMemo(() => { const to = new Date(); return { from: new Date(to.getTime() - days * 86400000).toISOString(), to: to.toISOString() } }, [days, sel]) // eslint-disable-line react-hooks/exhaustive-deps
  const load = useCallback(async () => {
    if (!sel) return
    setBusy(true); setError(null)
    try {
      if (layer === 'raw') { setEng(null); setData(await api.readings(project.projectId, sel, range.from, range.to)) }
      else { setData(null); setEng(await api.engineering(project.projectId, sel, range.from, range.to)) }
    } catch (e) { setError(e); setData(null); setEng(null) } finally { setBusy(false) }
  }, [project.projectId, sel, range, layer])
  useEffect(() => { void load() }, [load])
  const m = list?.find(x => x.measurementId === sel)

  return (
    <div className="split">
      <section className="card list">
        <ul className="items">
          {list?.length === 0 && <li className="muted">{t('none')}</li>}
          {list?.map(x => <li key={x.measurementId} className={sel === x.measurementId ? 'on' : ''} onClick={() => setSel(x.measurementId)}>
            <span>{x.pointCode ? <b>{x.pointCode} · </b> : null}<span className="mono">{x.code}</span></span>
            <span className="muted small">{x.quantityCode} [{x.canonicalUnit}]</span>
            <span className="small">{x.acceptedSamples} {t('samples')}{x.quarantinedSamples > 0 && <span className="tag off"> {x.quarantinedSamples} {t('quarantinedShort')}</span>}
              {x.lastMeasuredAt && <span className="muted"> · {fmt(x.lastMeasuredAt, tz)}</span>}</span>
          </li>)}
        </ul>
      </section>
      <section className="card detail">
        {!m ? <p className="muted">{t('selectItem')}</p> : <>
          <div className="toolbar">
            <h3 className="grow">{m.pointCode ? `${m.pointCode} · ` : ''}{m.code}</h3>
            <div className="lang" role="group">{RANGES.map(([label, d]) => <button key={label} type="button" className={d === days ? 'on' : ''} onClick={() => setDays(d)}>{label}</button>)}</div>
            <div className="lang" role="group"><button type="button" className={layer === 'raw' ? 'on' : ''} onClick={() => setLayer('raw')}>{t('layerRaw')}</button>
              <button type="button" className={layer === 'eng' ? 'on' : ''} onClick={() => setLayer('eng')}>{t('layerEng')}</button></div>
            {layer === 'raw' && <a className="button" href={api.readingsCsvUrl(project.projectId, m.measurementId, range.from, range.to)}>{t('exportCsv')}</a>}
          </div>
          <p className="muted small">{layer === 'raw' ? t('rawNote') : t('engNote')}</p>
          <ErrorBox error={error} />
          {busy && <p className="muted">{t('loading')}</p>}
          {eng && eng.rows.length > 0 && <>
            <Suspense fallback={<div className="chart" />}><TimeChart points={eng.rows.map(r => ({ t: r.measuredAt, v: r.value }))} unit={eng.rows[0].unit} tz={tz} label={m.code} /></Suspense>
            <GapNote n={eng.rows.filter(r => r.value === null).length} />
          </>}
          {eng && (eng.rows.length === 0 ? <p className="muted">{t('noData')}</p> :
            <div className="scroll"><table className="grid">
              <thead><tr><th>{t('measuredAt')}</th><th className="right">{t('value')}</th><th>{t('unit')}</th><th>{t('quality')}</th><th>{t('reason')}</th><th>{t('method')}</th><th className="right">{t('versions')}</th></tr></thead>
              <tbody>{eng.rows.map(r => <tr key={r.measuredAt}>
                <td className="mono">{fmt(r.measuredAt, tz)}</td>
                <td className="mono right">{r.value !== null ? so3(r.value) : <span className="tag off">{t('unavailable')}</span>}</td>
                <td>{r.unit}</td><td><span className={'tag ' + (r.quality === 'VALID' ? 'ok' : r.quality === 'SUSPECT' ? '' : 'off')}>{r.quality}</span></td>
                <td className="small">{r.reason ?? ''}</td><td className="mono small">{r.method}</td><td className="right">{r.versions}</td>
              </tr>)}</tbody></table></div>)}
          {data && data.rows.length > 0 && <>
            <Suspense fallback={<div className="chart" />}><TimeChart points={data.rows.map(r => ({ t: r.measuredAt, v: r.number }))} unit={data.rows[0].unit} tz={tz} label={m.code} /></Suspense>
            <GapNote n={data.rows.filter(r => r.number === null).length} />
          </>}
          {data && <>
            <p className="small">{t('shown')}: {data.rows.length} / {data.total}{data.truncated && <span className="tag off"> {t('truncated')}</span>}</p>
            {data.rows.length === 0 ? <p className="muted">{t('noData')}</p> :
              <div className="scroll"><table className="grid">
                <thead><tr><th>{t('measuredAt')}</th><th className="right">{t('value')}</th><th>{t('unit')}</th><th>{t('timeSource')}</th><th>{t('qualityNote')}</th><th>{t('receivedAt')}</th></tr></thead>
                <tbody>{data.rows.map(r => <tr key={r.sampleId}>
                  <td className="mono">{fmt(r.measuredAt, tz)}</td>
                  <td className="mono right">{r.number !== null ? r.number : <span className="tag off">{r.text ?? String(r.boolean)}</span>}</td>
                  <td>{r.unit}</td>
                  <td className="small">{r.timestampQuality === 'SOURCE_CLOCK' ? t('clockDevice') : r.timestampQuality === 'EDGE_ASSIGNED' ? t('clockCollector') : r.timestampQuality}</td>
                  <td className="small">{r.qualitySource ?? ''}</td>
                  <td className="mono small muted">{fmt(r.serverReceivedAt, tz)}</td>
                </tr>)}</tbody>
              </table></div>}
          </>}
        </>}
      </section>
    </div>
  )
}

export function QualityLog({ project }: { project: Project }) {
  const t = useT()
  const tz = project.timezone
  const [days, setDays] = useState(7)
  const [log, setLog] = useState<DataLog | null>(null)
  const [error, setError] = useState<unknown>(null)
  useEffect(() => {
    const to = new Date(); const from = new Date(to.getTime() - days * 86400000)
    setLog(null); api.dataLog(project.projectId, from.toISOString(), to.toISOString()).then(setLog, setError)
  }, [project.projectId, days])
  const ok = log && log.clickHouseError === null && log.clickHouseRows === log.postgresAccepted
  return (
    <>
      <div className="toolbar"><div className="lang" role="group">{RANGES.map(([label, d]) => <button key={label} type="button" className={d === days ? 'on' : ''} onClick={() => setDays(d)}>{label}</button>)}</div></div>
      <ErrorBox error={error} />
      {!log ? (!error && <p className="muted">{t('loading')}</p>) : <>
        <section className="card">
          <h4>{t('reconciliation')}</h4>
          <p>PostgreSQL ({t('accepted')}): <b>{log.postgresAccepted}</b> · ClickHouse: <b>{log.clickHouseRows ?? '—'}</b>{' '}
            {ok ? <span className="tag ok">{t('matched')}</span> : <span className="tag off">{log.clickHouseError ? t('notReconciled') : t('mismatch')}</span>}</p>
          {log.clickHouseError && <p className="muted small">{log.clickHouseError}</p>}
          <p className="muted small">{t('reconcileNote')}</p>
        </section>
        <section className="card spaced"><h4>{t('quarantinedSamples')} ({log.quarantined.length})</h4>
          {log.quarantined.length === 0 ? <p className="muted">{t('none')}</p> : <div className="scroll"><table className="grid">
            <thead><tr><th>{t('measuredAt')}</th><th>{t('measurement')}</th><th>{t('reason')}</th><th>{t('receivedAt')}</th></tr></thead>
            <tbody>{log.quarantined.map((q, i) => <tr key={i}><td className="mono">{fmt(q.measuredAt, tz)}</td><td className="mono">{q.measurementCode}</td><td>{q.reasonCode}</td><td className="mono small muted">{fmt(q.serverReceivedAt, tz)}</td></tr>)}</tbody>
          </table></div>}
        </section>
        <section className="card spaced"><h4>{t('batches')} ({log.batches.length})</h4>
          {log.batches.length === 0 ? <p className="muted">{t('none')}</p> : <div className="scroll"><table className="grid">
            <thead><tr><th>{t('receivedAt')}</th><th>{t('collector')}</th><th className="right">{t('samples')}</th><th>{t('status')}</th></tr></thead>
            <tbody>{log.batches.map(b => <tr key={b.batchId}><td className="mono">{fmt(b.acceptedAt, tz)}</td><td>{b.sourceName}</td><td className="right">{b.sampleCount}</td><td>{b.status}</td></tr>)}</tbody>
          </table></div>}
        </section>
        <section className="card spaced"><h4>{t('rawArtifacts')} ({log.artifacts.length})</h4>
          {log.artifacts.length === 0 ? <p className="muted">{t('none')}</p> : <div className="scroll"><table className="grid">
            <thead><tr><th>{t('receivedAt')}</th><th>Adapter</th><th>{t('serial')}</th><th>{t('status')}</th><th>{t('qualityNote')}</th><th></th></tr></thead>
            <tbody>{log.artifacts.map(a => <tr key={a.artifactId}><td className="mono">{fmt(a.receivedAt, tz)}</td><td className="small">{a.adapter}</td><td className="mono">{a.deviceSerial ?? ''}</td>
              <td><span className={'tag ' + (a.parseStatus === 'PARSED' ? 'ok' : 'off')}>{a.parseStatus}</span></td><td className="small">{a.parseNote ?? ''}</td>
              <td><a className="small" href={api.rawArtifactUrl(a.artifactId)}>{a.sizeBytes} B ↓</a></td></tr>)}</tbody>
          </table></div>}
        </section>
      </>}
    </>
  )
}

/** Số điểm không vẽ (lỗi đo / không tính được) – để khoảng hở trên biểu đồ, không thay bằng 0. */
function GapNote({ n }: { n: number }) {
  const t = useT()
  return n === 0 ? null : <p className="muted small">{t('chartGaps').replace('{n}', String(n))}</p>
}
