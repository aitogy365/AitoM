import { useCallback, useEffect, useState } from 'react'
import { api, type Me, type MeasurementDef, type PointDetail, type PointSummary, type Project, type Sensor } from '../api'
import { useT } from '../i18n'
import { ErrorBox, Modal, ReasonDialog } from '../ui'
import { tx } from '../lang/tx'

/**
 * Menu 03 – Điểm quan trắc (SRS Ch.05): 4 tab Tổng quan / Cảm biến / Dữ liệu / Hồ sơ. Viewer chỉ xem; AITOGY sửa có lý do.
 * Tab Dữ liệu dẫn sang Menu 07 đúng phép đo (REQ-PNT-007, REQ-ARC-003) – không lưu chuỗi riêng tại điểm.
 */
const PROJECT_KEY = 'aito.project' // một dự án đang chọn dùng chung mọi trang
const nowLocal = () => { const d = new Date(); d.setSeconds(0, 0); return new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 16) }
const toIso = (local: string) => new Date(local).toISOString()

function fmt(iso: string | null | undefined, tz: string) {
  if (!iso) return '—'
  try { return new Intl.DateTimeFormat('sv-SE', { timeZone: tz, year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit' }).format(new Date(iso)) } catch { return iso }
}
function age(iso: string | null | undefined) {
  if (!iso) return null
  const h = (Date.now() - new Date(iso).getTime()) / 3600000
  return h < 1 ? tx('{a} phút', { a: Math.max(1, Math.round(h * 60)) }) : h < 48 ? tx('{a} giờ', { a: Math.round(h) }) : tx('{a} ngày', { a: Math.round(h / 24) })
}

export function PointsPage({ me }: { me: Me }) {
  const t = useT()
  const admin = me.role === 'AITOGY_ADMIN'
  const [projects, setProjects] = useState<Project[] | null>(null)
  const [project, setProject] = useState(() => { try { return localStorage.getItem(PROJECT_KEY) ?? '' } catch { return '' } })
  const [list, setList] = useState<PointSummary[] | null>(null)
  const [sel, setSel] = useState<string | null>(null)
  const [q, setQ] = useState('')
  const [creating, setCreating] = useState(false)
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { api.projects().then(p => { setProjects(p); if (!p.some(x => x.projectId === project) && p[0]) setProject(p[0].projectId) }, setError) }, []) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { try { if (project) localStorage.setItem(PROJECT_KEY, project) } catch { /* bỏ qua */ } }, [project])
  const load = useCallback(async () => {
    if (!project) return
    // Liên kết sâu từ Menu 02 (Bản đồ): điểm cần mở được gửi một lần qua localStorage.
    let wanted: string | null = null
    try { wanted = localStorage.getItem('aito.menu03.point'); localStorage.removeItem('aito.menu03.point') } catch { /* bỏ qua */ }
    try { const l = await api.pointSummary(project); setList(l); setSel(s => (wanted && l.some(x => x.pointId === wanted)) ? wanted : (s && l.some(x => x.pointId === s)) ? s : l[0]?.pointId ?? null) } catch (e) { setError(e) }
  }, [project])
  useEffect(() => { setList(null); void load() }, [load])
  const p = projects?.find(x => x.projectId === project)
  const shown = list?.filter(x => (x.code + ' ' + x.name + ' ' + (x.structureElement ?? '')).toLowerCase().includes(q.trim().toLowerCase()))

  if (projects?.length === 0) return <section className="card"><p className="muted">{t('none')}</p></section>
  return (
    <>
      <div className="toolbar"><label className="inline">{t('project')}<select value={project} onChange={e => setProject(e.target.value)}>
        {projects?.map(x => <option key={x.projectId} value={x.projectId}>{x.code} – {x.name}</option>)}</select></label></div>
      <ErrorBox error={error} />
      <div className="split">
        <section className="card list">
          <div className="toolbar"><input type="search" placeholder={t('search')} value={q} onChange={e => setQ(e.target.value)} />
            {admin && <button className="primary" onClick={() => setCreating(true)}>{t('newPoint')}</button>}</div>
          <ul className="items">
            {shown?.length === 0 && <li className="muted">{t('none')}</li>}
            {shown?.map(x => <li key={x.pointId} className={sel === x.pointId ? 'on' : ''} onClick={() => setSel(x.pointId)}>
              <span><span className="mono">{x.code}</span> {x.name}</span>
              <span className="muted small">{x.pointType}{x.structureElement ? ` · ${x.structureElement}` : ''}</span>
              <span className="small">{x.currentSensors} {t('sensorsShort')} · {x.measurements} {t('measurementsShort')}
                {x.lastMeasuredAt && <span className="muted"> · {t('lastData')} {age(x.lastMeasuredAt)}</span>}
                {x.status !== 'active' && <span className="tag off"> {x.status}</span>}</span>
            </li>)}
          </ul>
        </section>
        <section className="card detail">
          {sel && p ? <PointDetailView key={sel} id={sel} project={p} admin={admin} onChanged={load} /> : <p className="muted">{t('selectItem')}</p>}
        </section>
      </div>
      {creating && <NewPoint project={project} onClose={() => setCreating(false)} onDone={async id => { await load(); setSel(id) }} />}
    </>
  )
}

function PointDetailView({ id, project, admin, onChanged }: { id: string; project: Project; admin: boolean; onChanged: () => Promise<void> }) {
  const t = useT()
  const tz = project.timezone
  const [tab, setTab] = useState<'tq' | 'cb' | 'dl' | 'hs'>('tq')
  const [d, setD] = useState<PointDetail | null>(null)
  const [dialog, setDialog] = useState<'edit' | 'install' | 'attach' | { end: string } | null>(null)
  const [error, setError] = useState<unknown>(null)
  const load = useCallback(async () => { try { setD(await api.point(id)) } catch (e) { setError(e) } }, [id])
  useEffect(() => { void load() }, [load])
  const reload = async () => { await load(); await onChanged() }
  if (!d) return <ErrorBox error={error} />
  const pt = d.point
  const current = d.installations.filter(i => i.current)

  return (
    <>
      <h3><span className="mono">{pt.code}</span> {pt.name}</h3>
      <div className="tabs">
        <button className={tab === 'tq' ? 'on' : ''} onClick={() => setTab('tq')}>{t('tabOverview')}</button>
        <button className={tab === 'cb' ? 'on' : ''} onClick={() => setTab('cb')}>{t('tabSensors')}</button>
        <button className={tab === 'dl' ? 'on' : ''} onClick={() => setTab('dl')}>{t('tabPointData')}</button>
        <button className={tab === 'hs' ? 'on' : ''} onClick={() => setTab('hs')}>{t('tabRecords')}</button>
      </div>
      <ErrorBox error={error} />

      {tab === 'tq' && <>
        <dl>
          <dt>{t('code')}</dt><dd className="mono">{pt.code}</dd>
          <dt>{t('pointType')}</dt><dd>{pt.pointType}</dd>
          <dt>{t('structureElement')}</dt><dd>{pt.structureElement ?? '—'}</dd>
          <dt>{t('status')}</dt><dd>{pt.status}</dd>
          <dt>{t('currentSensors')}</dt><dd>{current.length === 0 ? '—' : current.map(i => <span key={i.installationVersionId} className="mono">{i.sensorSerial} </span>)}</dd>
          <dt>{t('lastData')}</dt><dd>{pt.lastMeasuredAt ? `${fmt(pt.lastMeasuredAt, tz)} (${age(pt.lastMeasuredAt)} ${t('ago')})` : '—'}</dd>
        </dl>
        <p className="muted small">{t('staleNote')}</p>
        {admin && <button onClick={() => setDialog('edit')}>{t('edit')}</button>}
      </>}

      {tab === 'cb' && <>
        <table className="grid"><thead><tr><th>{t('serial')}</th><th>{t('model')}</th><th>{t('installedFrom')}</th><th>{t('installedTo')}</th><th>{t('reason')}</th><th></th></tr></thead>
          <tbody>{d.installations.map(i => <tr key={i.installationVersionId} className={i.current ? '' : 'muted'}>
            <td className="mono">{i.sensorSerial}{i.elementCode && <span className="small"> / {i.elementCode}</span>}</td><td className="small">{i.sensorModel}</td>
            <td>{fmt(i.effectiveFrom, tz)}</td><td>{i.effectiveTo ? fmt(i.effectiveTo, tz) : <span className="tag ok">{t('current')}</span>}</td><td className="small">{i.changeReason}</td>
            <td className="right">{admin && !i.effectiveTo && <button className="small danger" onClick={() => setDialog({ end: i.installationVersionId })}>{t('uninstall')}</button>}</td></tr>)}</tbody></table>
        {d.installations.length === 0 && <p className="muted">{t('none')}</p>}
        <p className="muted small">{t('installHint')}</p>
        {admin && <button onClick={() => setDialog('install')}>{t('installSensor')}</button>}
      </>}

      {tab === 'dl' && <>
        {d.measurements.length === 0 ? <p className="muted">{t('none')}</p> :
          <table className="grid"><thead><tr><th>{t('measurement')}</th><th>{t('quantity')}</th><th className="right">{t('samples')}</th><th>{t('lastData')}</th><th>{t('layerEng')}</th><th></th></tr></thead>
            <tbody>{d.measurements.map(m => <tr key={m.measurementId}><td className="mono">{m.code}</td><td className="small">{m.quantityCode} [{m.unit}]</td><td className="right">{m.acceptedSamples}</td>
              <td>{m.lastMeasuredAt ? `${fmt(m.lastMeasuredAt, tz)}` : '—'}</td><td>{m.hasApprovedFormula ? <span className="tag ok">✓</span> : ''}</td>
              <td className="right"><button className="small" onClick={() => {
                try { localStorage.setItem('aito.menu07.project', project.projectId); localStorage.setItem('aito.menu07.measurement', m.measurementId) } catch { /* bỏ qua */ }
                window.location.hash = '/du-lieu'
              }}>{t('viewData')}</button></td></tr>)}</tbody></table>}
        {admin && <button onClick={() => setDialog('attach')}>{t('attachMeasurement')}</button>}
      </>}

      {tab === 'hs' && <>
        <p className="muted small">{t('recordsNote')}</p>
        <table className="grid"><thead><tr><th>{t('serial')}</th><th>{t('model')}</th><th>{t('profile')}</th>{admin && <th>{t('certificateNo')}</th>}</tr></thead>
          <tbody>{current.map(i => <tr key={i.installationVersionId}><td className="mono">{i.sensorSerial}</td><td className="small">{i.sensorModel}</td><td className="mono small">{i.sensorProfileCode ?? '—'}</td>
            {admin && <td>{i.certificateNo ?? <span className="tag off">{t('noCertificate')}</span>}</td>}</tr>)}</tbody></table>
        {admin && <p><a href="#/ho-so-thiet-bi">{t('m06')} →</a></p>}
      </>}

      {dialog === 'edit' && <EditPoint d={d} onClose={() => setDialog(null)} onDone={reload} />}
      {dialog === 'install' && <InstallSensor pointId={id} onClose={() => setDialog(null)} onDone={reload} />}
      {dialog === 'attach' && <AttachMeasurement project={project.projectId} pointId={id} onClose={() => setDialog(null)} onDone={reload} />}
      {dialog && typeof dialog === 'object' && <EndInstall id={dialog.end} onClose={() => setDialog(null)} onDone={reload} />}
    </>
  )
}

function NewPoint({ project, onClose, onDone }: { project: string; onClose: () => void; onDone: (id: string) => Promise<void> }) {
  const t = useT()
  const [code, setCode] = useState(''), [name, setName] = useState(''), [type, setType] = useState(''), [el, setEl] = useState('')
  const [error, setError] = useState<unknown>(null)
  return (
    <Modal title={t('newPoint')} onClose={onClose}>
      <form onSubmit={async e => { e.preventDefault(); setError(null); try { const r = await api.createPoint(project, code.trim(), name.trim(), type.trim(), el.trim() || null); onClose(); await onDone(r.pointId) } catch (err) { setError(err) } }}>
        <label>{t('code')}<input required maxLength={64} value={code} onChange={e => setCode(e.target.value)} /></label>
        <label>{t('name')}<input required maxLength={256} value={name} onChange={e => setName(e.target.value)} /></label>
        <label>{t('pointType')}<input required maxLength={64} placeholder="PIEZOMETER, CRACK, INCLINOMETER…" value={type} onChange={e => setType(e.target.value)} /></label>
        <label>{t('structureElement')}<input maxLength={256} value={el} onChange={e => setEl(e.target.value)} /></label>
        <ErrorBox error={error} />
        <div className="actions"><button type="button" onClick={onClose}>{t('cancel')}</button><button type="submit" className="primary">{t('create')}</button></div>
      </form>
    </Modal>
  )
}

function EditPoint({ d, onClose, onDone }: { d: PointDetail; onClose: () => void; onDone: () => Promise<void> }) {
  const t = useT()
  const [name, setName] = useState(d.point.name), [type, setType] = useState(d.point.pointType), [el, setEl] = useState(d.point.structureElement ?? '')
  const [status, setStatus] = useState(d.point.status), [reason, setReason] = useState('')
  const [error, setError] = useState<unknown>(null)
  return (
    <Modal title={`${t('edit')}: ${d.point.code}`} onClose={onClose}>
      <form onSubmit={async e => { e.preventDefault(); setError(null); try { await api.updatePoint(d.point.pointId, { name, pointType: type, structureElement: el || null, status, reason }); onClose(); await onDone() } catch (err) { setError(err) } }}>
        <label>{t('name')}<input required value={name} onChange={e => setName(e.target.value)} /></label>
        <label>{t('pointType')}<input required value={type} onChange={e => setType(e.target.value)} /></label>
        <label>{t('structureElement')}<input value={el} onChange={e => setEl(e.target.value)} /></label>
        <label>{t('status')}<select value={status} onChange={e => setStatus(e.target.value)}>{['active', 'inactive', 'retired'].map(s => <option key={s}>{s}</option>)}</select></label>
        <label>{t('reasonOpt')}<input maxLength={500} value={reason} onChange={e => setReason(e.target.value)} /></label>
        <ErrorBox error={error} />
        <div className="actions"><button type="button" onClick={onClose}>{t('cancel')}</button><button type="submit" className="primary">{t('save')}</button></div>
      </form>
    </Modal>
  )
}

function InstallSensor({ pointId, onClose, onDone }: { pointId: string; onClose: () => void; onDone: () => Promise<void> }) {
  const t = useT()
  const [sensors, setSensors] = useState<Sensor[]>([])
  const [sensor, setSensor] = useState(''), [from, setFrom] = useState(nowLocal()), [reason, setReason] = useState('')
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { api.sensors().then(s => { setSensors(s); setSensor(s.find(x => !x.pointId)?.sensorId ?? s[0]?.sensorId ?? '') }, setError) }, [])
  return (
    <Modal title={t('installSensor')} onClose={onClose}>
      <form onSubmit={async e => { e.preventDefault(); setError(null); try { await api.install(sensor, pointId, toIso(from), reason.trim()); onClose(); await onDone() } catch (err) { setError(err) } }}>
        <label>{t('selectSensor')}<select required value={sensor} onChange={e => setSensor(e.target.value)}>
          {sensors.map(s => <option key={s.sensorId} value={s.sensorId}>{s.serialNumber} – {s.manufacturer} {s.modelCode}{s.pointCode ? ` (${s.pointCode})` : ''}</option>)}</select></label>
        <label>{t('installedFrom')}<input type="datetime-local" required value={from} onChange={e => setFrom(e.target.value)} /></label>
        <label>{t('reasonOpt')}<input maxLength={500} value={reason} onChange={e => setReason(e.target.value)} /></label>
        <ErrorBox error={error} />
        <div className="actions"><button type="button" onClick={onClose}>{t('cancel')}</button><button type="submit" className="primary">{t('save')}</button></div>
      </form>
    </Modal>
  )
}

function EndInstall({ id, onClose, onDone }: { id: string; onClose: () => void; onDone: () => Promise<void> }) {
  const t = useT()
  const [to, setTo] = useState(nowLocal())
  return (
    <ReasonDialog title={`${t('uninstall')} – ${new Date(to).toLocaleString()}`} onClose={onClose}
      onSubmit={async r => { await api.endInstallation(id, toIso(to), r); await onDone() }}>
      <label>{t('installedTo')}<input type="datetime-local" required value={to} onChange={e => setTo(e.target.value)} /></label>
    </ReasonDialog>
  )
}

function AttachMeasurement({ project, pointId, onClose, onDone }: { project: string; pointId: string; onClose: () => void; onDone: () => Promise<void> }) {
  const t = useT()
  const [meas, setMeas] = useState<MeasurementDef[]>([])
  const [m, setM] = useState(''), [reason, setReason] = useState('')
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { api.measurements(project).then(l => { const free = l.filter(x => x.pointId !== pointId); setMeas(free); setM(free[0]?.measurementId ?? '') }, setError) }, [project, pointId])
  return (
    <Modal title={t('attachMeasurement')} onClose={onClose}>
      <form onSubmit={async e => { e.preventDefault(); setError(null); try { await api.setMeasurementPoint(m, pointId, reason.trim()); onClose(); await onDone() } catch (err) { setError(err) } }}>
        <label>{t('measurement')}<select required value={m} onChange={e => setM(e.target.value)}>
          {meas.map(x => <option key={x.measurementId} value={x.measurementId}>{x.code} [{x.dimension}, {x.canonicalUnit}]{x.pointId ? ' *' : ''}</option>)}</select></label>
        <p className="muted small">{t('attachHint')}</p>
        <label>{t('reasonOpt')}<input maxLength={500} value={reason} onChange={e => setReason(e.target.value)} /></label>
        <ErrorBox error={error} />
        <div className="actions"><button type="button" onClick={onClose}>{t('cancel')}</button><button type="submit" className="primary">{t('save')}</button></div>
      </form>
    </Modal>
  )
}
