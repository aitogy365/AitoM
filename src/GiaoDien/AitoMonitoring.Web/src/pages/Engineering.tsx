import { useCallback, useEffect, useState } from 'react'
import { api, type BaselineV, type CalcRun, type CalibrationV, type DeviceProfile, type FormulaV, type MeasurementDef, type MethodInfo,
  type Project, type Sensor, type SensorProfile, type UnitDef, type ZeroV } from '../api'
import { useT } from '../i18n'
import { ErrorBox, Modal, ReasonDialog } from '../ui'

/**
 * Menu 06 – Hồ sơ thiết bị (Thư viện / Cảm biến & Chứng chỉ) và Menu 08 – Kỹ thuật (Công thức & Đại lượng / Hiệu chuẩn / Zero & Baseline).
 * SRS Ch.06–07; ICD-R01-05. Chỉ AITOGY. Không có biểu thức tự do: phương pháp chọn từ thư viện có nguồn; hệ số theo chứng chỉ serial; mọi bản cần duyệt.
 */
const nowLocal = () => { const d = new Date(); d.setSeconds(0, 0); return new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 16) }
const toIso = (local: string) => new Date(local).toISOString()
const dt = (iso: string | null | undefined) => (iso ? new Date(iso).toLocaleString() : '—')

function StatusChip({ s }: { s: string }) {
  const t = useT()
  const label = s === 'APPROVED' ? t('statusApproved') : s === 'REJECTED' ? t('statusRejected') : s === 'DRAFT' ? t('statusDraft') : s
  return <span className={'tag ' + (s === 'APPROVED' || s === 'VERIFIED' ? 'ok' : s === 'REJECTED' ? 'off' : '')}>{label}</span>
}

/** Nút Duyệt / Từ chối cho bản DRAFT (máy chủ kiểm tra tách nhiệm vụ). */
function Decision({ kind, id, status, onDone }: { kind: 'calibrations' | 'zeros' | 'baselines' | 'formulas'; id: string; status: string; onDone: () => Promise<void> }) {
  const t = useT()
  const [error, setError] = useState<unknown>(null)
  const [rejecting, setRejecting] = useState(false)
  if (status !== 'DRAFT') return null
  return (
    <span className="nowrap">
      <button className="small" onClick={async () => { setError(null); try { await api.decide(kind, id, true); await onDone() } catch (e) { setError(e) } }}>{t('approve')}</button>{' '}
      <button className="small danger" onClick={() => setRejecting(true)}>{t('reject')}</button>
      {error ? <ErrorBox error={error} /> : null}
      {rejecting && <ReasonDialog title={t('reject')} onClose={() => setRejecting(false)} onSubmit={async r => { await api.decide(kind, id, false, r); await onDone() }} />}
    </span>
  )
}

// =================================================================== Menu 06
export function DeviceLibrary() {
  const t = useT()
  const [tab, setTab] = useState<'tv' | 'cb'>('cb')
  return (
    <>
      <div className="tabs">
        <button className={tab === 'tv' ? 'on' : ''} onClick={() => setTab('tv')}>{t('tabLibrary')}</button>
        <button className={tab === 'cb' ? 'on' : ''} onClick={() => setTab('cb')}>{t('tabSensorsCerts')}</button>
      </div>
      {tab === 'tv' ? <Library /> : <SensorsCerts />}
    </>
  )
}

function Library() {
  const t = useT()
  const [d, setD] = useState<{ loggers: DeviceProfile[]; sensors: SensorProfile[]; methods: MethodInfo[] } | null>(null)
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { Promise.all([api.deviceProfiles(), api.sensorProfiles(), api.methods()]).then(([loggers, sensors, methods]) => setD({ loggers, sensors, methods }), setError) }, [])
  if (!d) return <ErrorBox error={error} />
  return (
    <>
      <section className="card"><h4>{t('sensorProfiles')}</h4>
        <div className="scroll"><table className="grid"><thead><tr><th>{t('code')}</th><th>{t('manufacturer')}</th><th>{t('model')}</th><th>{t('level')}</th><th>{t('methodsAllowed')}</th><th>{t('status')}</th><th>{t('sourceDoc')}</th></tr></thead>
          <tbody>{d.sensors.map(p => <tr key={p.code}><td className="mono">{p.code}</td><td>{p.manufacturer}</td><td>{p.modelCode}</td><td>{p.verificationLevel}/4</td>
            <td className="small">{p.allowedMethods.map(m => <div key={m} className="mono">{m}</div>)}</td><td><StatusChip s={p.status} /></td><td className="small">{p.sourceDoc}{p.notes && <div className="muted">{p.notes}</div>}</td></tr>)}</tbody></table></div>
      </section>
      <section className="card spaced"><h4>{t('methodsAllowed')}</h4>
        <table className="grid"><thead><tr><th>{t('code')}</th><th>{t('method')}</th><th>{t('coefficients')}</th><th>{t('sourceDoc')}</th></tr></thead>
          <tbody>{d.methods.map(m => <tr key={m.code}><td className="mono">{m.code}</td><td className="small">{m.description}</td>
            <td className="mono small">{m.requiredCoefficients.join(', ')}{m.optionalCoefficients.length ? ` (+${m.optionalCoefficients.join(', ')})` : ''}</td><td className="small">{m.source}</td></tr>)}</tbody></table>
      </section>
      <section className="card spaced"><h4>{t('loggerProfiles')}</h4>
        <table className="grid"><thead><tr><th>{t('code')}</th><th>{t('manufacturer')}</th><th>{t('model')}</th><th>{t('transport')}</th><th>{t('approval')}</th></tr></thead>
          <tbody>{d.loggers.map(p => <tr key={p.code}><td className="mono">{p.code}</td><td>{p.manufacturer}</td><td>{p.modelCode}</td><td>{p.interfaceType}</td>
            <td><span className={'tag ' + (p.approvalStatus === 'APPROVED' ? 'ok' : 'off')}>{p.approvalStatus === 'APPROVED' ? t('approved') : t('blocked')}</span></td></tr>)}</tbody></table>
      </section>
    </>
  )
}

function SensorsCerts() {
  const t = useT()
  const [sensors, setSensors] = useState<Sensor[] | null>(null)
  const [profiles, setProfiles] = useState<SensorProfile[]>([])
  const [sel, setSel] = useState<string | null>(null)
  const [dialog, setDialog] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const load = useCallback(async () => {
    try { const [s, p] = await Promise.all([api.sensors(), api.sensorProfiles()]); setSensors(s); setProfiles(p); setSel(x => x ?? s[0]?.sensorId ?? null) } catch (e) { setError(e) }
  }, [])
  useEffect(() => { void load() }, [load])
  const s = sensors?.find(x => x.sensorId === sel)
  return (
    <div className="split">
      <section className="card list">
        <div className="toolbar"><span /><button className="primary" onClick={() => setDialog(true)}>{t('newSensor')}</button></div>
        <ErrorBox error={error} />
        <ul className="items">
          {sensors?.length === 0 && <li className="muted">{t('none')}</li>}
          {sensors?.map(x => <li key={x.sensorId} className={sel === x.sensorId ? 'on' : ''} onClick={() => setSel(x.sensorId)}>
            <span className="mono">{x.serialNumber}</span><span>{x.manufacturer} {x.modelCode}</span>
            <span className="muted small">{x.sensorProfileCode ?? '—'}{x.pointCode ? ` · ${x.pointCode}` : ''}</span></li>)}
        </ul>
      </section>
      <section className="card detail">
        {!s ? <p className="muted">{t('selectItem')}</p> : <>
          <h3>{s.manufacturer} {s.modelCode} <span className="mono">{s.serialNumber}</span></h3>
          <SensorProfilePicker key={s.sensorId} sensor={s} profiles={profiles} onSaved={load} />
          <CalibrationPanel key={'c' + s.sensorId} sensor={s} profiles={profiles} />
        </>}
      </section>
      {dialog && <NewSensor profiles={profiles} onClose={() => setDialog(false)} onCreated={async id => { await load(); setSel(id) }} />}
    </div>
  )
}

function NewSensor({ profiles, onClose, onCreated }: { profiles: SensorProfile[]; onClose: () => void; onCreated: (id: string) => Promise<void> }) {
  const t = useT()
  const [profile, setProfile] = useState(profiles[0]?.code ?? '')
  const [serial, setSerial] = useState('')
  const [error, setError] = useState<unknown>(null)
  const p = profiles.find(x => x.code === profile)
  return (
    <Modal title={t('newSensor')} onClose={onClose}>
      <form onSubmit={async e => {
        e.preventDefault(); setError(null)
        if (!p) return
        try { const r = await api.createSensor(p.manufacturer, p.modelCode, serial.trim()); await api.setSensorProfile(r.id, p.code, 'Khai báo cảm biến'); onClose(); await onCreated(r.id) } catch (err) { setError(err) }
      }}>
        <label>{t('profile')}<select value={profile} onChange={e => setProfile(e.target.value)}>{profiles.map(x => <option key={x.code} value={x.code}>{x.manufacturer} {x.modelCode} ({x.sensorGroup})</option>)}</select></label>
        <label>{t('serial')}<input required maxLength={64} value={serial} onChange={e => setSerial(e.target.value)} /></label>
        <ErrorBox error={error} />
        <div className="actions"><button type="button" onClick={onClose}>{t('cancel')}</button><button type="submit" className="primary">{t('create')}</button></div>
      </form>
    </Modal>
  )
}

function SensorProfilePicker({ sensor, profiles, onSaved }: { sensor: Sensor; profiles: SensorProfile[]; onSaved: () => Promise<void> }) {
  const t = useT()
  const [code, setCode] = useState(sensor.sensorProfileCode ?? '')
  const [error, setError] = useState<unknown>(null)
  return (
    <div className="toolbar">
      <label className="inline">{t('profile')}<select value={code} onChange={e => setCode(e.target.value)}><option value="">—</option>{profiles.map(p => <option key={p.code}>{p.code}</option>)}</select></label>
      {code !== (sensor.sensorProfileCode ?? '') && <button className="small primary" onClick={async () => { try { await api.setSensorProfile(sensor.sensorId, code || null, 'Đổi hồ sơ cảm biến'); await onSaved() } catch (e) { setError(e) } }}>{t('save')}</button>}
      <ErrorBox error={error} />
    </div>
  )
}

/** Hiệu chuẩn theo serial – dùng ở Menu 06 (chứng chỉ) và Menu 08 (hiệu chuẩn). */
function CalibrationPanel({ sensor, profiles }: { sensor: Sensor; profiles: SensorProfile[] }) {
  const t = useT()
  const [list, setList] = useState<CalibrationV[] | null>(null)
  const [methods, setMethods] = useState<MethodInfo[]>([])
  const [units, setUnits] = useState<UnitDef[]>([])
  const [open, setOpen] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const load = useCallback(async () => { try { setList(await api.calibrations(sensor.sensorId)) } catch (e) { setError(e) } }, [sensor.sensorId])
  useEffect(() => { void load(); Promise.all([api.methods(), api.units()]).then(([m, u]) => { setMethods(m); setUnits(u) }, setError) }, [load])
  const prof = profiles.find(p => p.code === sensor.sensorProfileCode)
  const coefNames = Array.from(new Set(methods.filter(m => prof?.allowedMethods.includes(m.code)).flatMap(m => [...m.requiredCoefficients, ...m.optionalCoefficients])))
  return (
    <>
      <div className="toolbar"><h4 className="grow">{t('calibrations')}</h4><button className="primary" disabled={!prof} onClick={() => setOpen(true)}>{t('newCalibration')}</button></div>
      <ErrorBox error={error} />
      {list && (list.length === 0 ? <p className="muted">{t('none')}</p> :
        <div className="scroll"><table className="grid"><thead><tr><th>{t('certificateNo')}</th><th>{t('coefficients')}</th><th>{t('effectiveFrom')}</th><th>{t('effectiveTo')}</th><th>{t('status')}</th><th></th></tr></thead>
          <tbody>{list.map(c => <tr key={c.calibrationId}><td>{c.certificateNo}{c.certificateFileName && <div><a className="small" href={api.certificateUrl(c.calibrationId)}>{c.certificateFileName} ↓</a></div>}</td>
            <td className="mono small">{Object.entries(c.coefficients).map(([k, v]) => `${k}=${v}`).join(', ')} [{c.outputUnit}]</td>
            <td>{dt(c.effectiveFrom)}</td><td>{dt(c.effectiveTo)}</td><td><StatusChip s={c.status} />{c.note && <div className="muted small">{c.note}</div>}</td>
            <td className="right"><Decision kind="calibrations" id={c.calibrationId} status={c.status} onDone={load} /></td></tr>)}</tbody></table></div>)}
      {open && <NewCalibration sensor={sensor} coefNames={coefNames} units={units} onClose={() => setOpen(false)} onDone={load} />}
    </>
  )
}

function NewCalibration({ sensor, coefNames, units, onClose, onDone }: { sensor: Sensor; coefNames: string[]; units: UnitDef[]; onClose: () => void; onDone: () => Promise<void> }) {
  const t = useT()
  const [no, setNo] = useState(''), [unit, setUnit] = useState(''), [from, setFrom] = useState(nowLocal()), [note, setNote] = useState('')
  const [coef, setCoef] = useState<Record<string, string>>({})
  const [file, setFile] = useState<File | null>(null)
  const [error, setError] = useState<unknown>(null)
  return (
    <Modal title={`${t('newCalibration')}: ${sensor.serialNumber}`} onClose={onClose}>
      <form onSubmit={async e => {
        e.preventDefault(); setError(null)
        const coefficients: Record<string, number> = {}
        for (const [k, v] of Object.entries(coef)) if (v.trim() !== '') coefficients[k] = Number(v.replace(',', '.'))
        try {
          let b64: string | null = null
          if (file) { const buf = new Uint8Array(await file.arrayBuffer()); let bin = ''; buf.forEach(x => { bin += String.fromCharCode(x) }); b64 = btoa(bin) }
          await api.createCalibration(sensor.sensorId, { certificateNo: no.trim(), coefficients, outputUnit: unit, effectiveFrom: toIso(from), note: note.trim() || null, certificateBase64: b64, certificateFileName: file?.name ?? null })
          onClose(); await onDone()
        } catch (err) { setError(err) }
      }}>
        <p className="alert warn small">{t('calHint')}</p>
        <label>{t('certificateNo')}<input required maxLength={128} value={no} onChange={e => setNo(e.target.value)} /></label>
        <div className="grid2">{coefNames.map(k => <label key={k}>{k}<input inputMode="decimal" value={coef[k] ?? ''} onChange={e => setCoef({ ...coef, [k]: e.target.value })} /></label>)}</div>
        <label>{t('outputUnit')}<select required value={unit} onChange={e => setUnit(e.target.value)}><option value="">—</option>
          {units.filter(u => u.dimension === 'pressure' || u.dimension === 'length').map(u => <option key={u.code} value={u.code}>{u.code} ({u.dimension})</option>)}</select></label>
        <label>{t('effectiveFrom')}<input type="datetime-local" required value={from} onChange={e => setFrom(e.target.value)} /></label>
        <label>{t('certificateFile')}<input type="file" accept=".pdf,image/*" onChange={e => setFile(e.target.files?.[0] ?? null)} /></label>
        <label>{t('qualityNote')}<input maxLength={500} value={note} onChange={e => setNote(e.target.value)} /></label>
        <ErrorBox error={error} />
        <div className="actions"><button type="button" onClick={onClose}>{t('cancel')}</button><button type="submit" className="primary">{t('save')}</button></div>
      </form>
    </Modal>
  )
}

// =================================================================== Menu 08
const PROJECT_KEY = 'aito.menu08.project'

export function EngineeringPage() {
  const t = useT()
  const [projects, setProjects] = useState<Project[] | null>(null)
  const [project, setProject] = useState(() => { try { return localStorage.getItem(PROJECT_KEY) ?? '' } catch { return '' } })
  const [tab, setTab] = useState<'ct' | 'hc' | 'zb'>('ct')
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { api.projects().then(p => { setProjects(p); if (!p.some(x => x.projectId === project) && p[0]) setProject(p[0].projectId) }, setError) }, []) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { try { if (project) localStorage.setItem(PROJECT_KEY, project) } catch { /* bỏ qua */ } }, [project])
  if (projects?.length === 0) return <section className="card"><p className="muted">{t('noProject')}</p></section>
  return (
    <>
      <div className="toolbar"><label className="inline">{t('project')}<select value={project} onChange={e => setProject(e.target.value)}>
        {projects?.map(x => <option key={x.projectId} value={x.projectId}>{x.code} – {x.name}</option>)}</select></label></div>
      <div className="tabs">
        <button className={tab === 'ct' ? 'on' : ''} onClick={() => setTab('ct')}>{t('tabFormulas')}</button>
        <button className={tab === 'hc' ? 'on' : ''} onClick={() => setTab('hc')}>{t('tabCalibration')}</button>
        <button className={tab === 'zb' ? 'on' : ''} onClick={() => setTab('zb')}>{t('tabZeroBaseline')}</button>
      </div>
      <ErrorBox error={error} />
      {project && (tab === 'ct' ? <Formulas key={project} project={project} /> : tab === 'hc' ? <SensorPick render={(s, p) => <CalibrationPanel key={s.sensorId} sensor={s} profiles={p} />} />
        : <ZeroBaseline key={project} project={project} />)}
    </>
  )
}

function SensorPick({ render }: { render: (s: Sensor, profiles: SensorProfile[]) => React.ReactNode }) {
  const t = useT()
  const [sensors, setSensors] = useState<Sensor[]>([])
  const [profiles, setProfiles] = useState<SensorProfile[]>([])
  const [sel, setSel] = useState('')
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { Promise.all([api.sensors(), api.sensorProfiles()]).then(([s, p]) => { setSensors(s); setProfiles(p); setSel(s[0]?.sensorId ?? '') }, setError) }, [])
  const s = sensors.find(x => x.sensorId === sel)
  return (
    <section className="card">
      <ErrorBox error={error} />
      <label className="inline">{t('selectSensor')}<select value={sel} onChange={e => setSel(e.target.value)}>
        {sensors.map(x => <option key={x.sensorId} value={x.sensorId}>{x.serialNumber} – {x.manufacturer} {x.modelCode}</option>)}</select></label>
      {s ? render(s, profiles) : <p className="muted">{t('none')}</p>}
    </section>
  )
}

function Formulas({ project }: { project: string }) {
  const t = useT()
  const [list, setList] = useState<FormulaV[] | null>(null)
  const [runs, setRuns] = useState<CalcRun[]>([])
  const [dialog, setDialog] = useState<'new' | { recalc: FormulaV } | null>(null)
  const [error, setError] = useState<unknown>(null)
  const load = useCallback(async () => { try { const [f, r] = await Promise.all([api.formulas(project), api.runs(project)]); setList(f); setRuns(r) } catch (e) { setError(e) } }, [project])
  useEffect(() => { void load() }, [load])
  return (
    <>
      <section className="card">
        <div className="toolbar"><span className="grow" /><button className="primary" onClick={() => setDialog('new')}>{t('newFormula')}</button></div>
        <ErrorBox error={error} />
        {list && (list.length === 0 ? <p className="muted">{t('none')}</p> :
          <div className="scroll"><table className="grid"><thead><tr><th>{t('measurement')}</th><th>{t('method')}</th><th>{t('serial')}</th><th>{t('outputKind')}</th><th>{t('effectiveFrom')}</th><th>{t('effectiveTo')}</th><th>{t('status')}</th><th></th></tr></thead>
            <tbody>{list.map(f => <tr key={f.formulaId}><td className="mono">{f.outputCode} <span className="muted small">r{f.revision}</span></td><td className="mono small">{f.method}</td><td className="mono">{f.sensorSerial}</td>
              <td className="small">{f.parameters.output}{f.parameters.temperatureCorrection ? ' +T' : ''}{f.parameters.relativeLevel ? ' (rel)' : ''}</td>
              <td>{dt(f.effectiveFrom)}</td><td>{dt(f.effectiveTo)}</td><td><StatusChip s={f.status} /></td>
              <td className="right"><Decision kind="formulas" id={f.formulaId} status={f.status} onDone={load} />
                {f.status === 'APPROVED' && !f.effectiveTo && <button className="small" onClick={() => setDialog({ recalc: f })}>{t('recalc')}</button>}</td></tr>)}</tbody></table></div>)}
      </section>
      <section className="card spaced"><h4>{t('runs')}</h4>
        {runs.length === 0 ? <p className="muted">{t('none')}</p> : <div className="scroll"><table className="grid">
          <thead><tr><th>{t('receivedAt')}</th><th>Kind</th><th className="right">{t('samples')}</th><th className="right">{t('results')}</th><th className="right">{t('unavailable')}</th><th>{t('status')}</th><th>{t('reason')}</th></tr></thead>
          <tbody>{runs.slice(0, 50).map(r => <tr key={r.runId}><td className="mono small">{dt(r.startedAt)}</td><td>{r.kind}</td><td className="right">{r.inputCount}</td><td className="right">{r.resultCount}</td>
            <td className="right">{r.unavailableCount}</td><td>{r.status}</td><td className="small">{r.reason ?? ''}{r.error && <div className="muted">{r.error}</div>}</td></tr>)}</tbody></table></div>}
      </section>
      {dialog === 'new' && <NewFormula project={project} onClose={() => setDialog(null)} onDone={load} />}
      {dialog && typeof dialog === 'object' && <Recalc formula={dialog.recalc} onClose={() => setDialog(null)} onDone={load} />}
    </>
  )
}

function NewFormula({ project, onClose, onDone }: { project: string; onClose: () => void; onDone: () => Promise<void> }) {
  const t = useT()
  const [sensors, setSensors] = useState<Sensor[]>([]), [profiles, setProfiles] = useState<SensorProfile[]>([]), [methods, setMethods] = useState<MethodInfo[]>([])
  const [meas, setMeas] = useState<MeasurementDef[]>([])
  const [sensor, setSensor] = useState(''), [method, setMethod] = useState(''), [output, setOutput] = useState(''), [kind, setKind] = useState('')
  const [freq, setFreq] = useState(''), [temp, setTemp] = useState(''), [tc, setTc] = useState(false)
  const [f, setF] = useState(''), [elev, setElev] = useState(''), [rel, setRel] = useState(false), [from, setFrom] = useState(nowLocal())
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { Promise.all([api.sensors(), api.sensorProfiles(), api.methods(), api.measurements(project)]).then(([s, p, m, me]) => { setSensors(s.filter(x => x.sensorProfileCode)); setProfiles(p); setMethods(m); setMeas(me) }, setError) }, [project])
  const prof = profiles.find(p => p.code === sensors.find(s => s.sensorId === sensor)?.sensorProfileCode)
  const mInfo = methods.find(m => m.code === method)
  const outDim = kind === 'PRESSURE' ? 'pressure' : kind ? 'length' : ''
  return (
    <Modal title={t('newFormula')} onClose={onClose}>
      <form onSubmit={async e => {
        e.preventDefault(); setError(null)
        try {
          await api.createFormula(project, { outputMeasurementId: output, sensorId: sensor, method, frequencyMeasurementId: freq, temperatureMeasurementId: temp || null,
            parameters: { output: kind, temperatureCorrection: tc, waterFactorMPerKPa: f ? Number(f.replace(',', '.')) : null, sensorElevationM: elev ? Number(elev.replace(',', '.')) : null, relativeLevel: rel },
            effectiveFrom: toIso(from), note: null })
          onClose(); await onDone()
        } catch (err) { setError(err) }
      }}>
        <label>{t('selectSensor')}<select required value={sensor} onChange={e => { setSensor(e.target.value); setMethod(''); setKind('') }}><option value="">—</option>
          {sensors.map(s => <option key={s.sensorId} value={s.sensorId}>{s.serialNumber} ({s.sensorProfileCode})</option>)}</select></label>
        <div className="grid2">
          <label>{t('method')}<select required value={method} onChange={e => { setMethod(e.target.value); setKind('') }}><option value="">—</option>{prof?.allowedMethods.map(m => <option key={m}>{m}</option>)}</select></label>
          <label>{t('outputKind')}<select required value={kind} onChange={e => setKind(e.target.value)}><option value="">—</option>{mInfo?.outputs.map(o => <option key={o}>{o}</option>)}</select></label>
        </div>
        {mInfo && <p className="muted small mono">{mInfo.description}</p>}
        <label>{t('measurement')} ({outDim || '…'})<select required value={output} onChange={e => setOutput(e.target.value)}><option value="">—</option>
          {meas.filter(m => !outDim || m.dimension === outDim).map(m => <option key={m.measurementId} value={m.measurementId}>{m.code} [{m.canonicalUnit}]</option>)}</select></label>
        <div className="grid2">
          <label>{t('inputFrequency')}<select required value={freq} onChange={e => setFreq(e.target.value)}><option value="">—</option>
            {meas.filter(m => m.dimension === 'frequency').map(m => <option key={m.measurementId} value={m.measurementId}>{m.code}</option>)}</select></label>
          <label>{t('inputTemperature')}<select value={temp} onChange={e => setTemp(e.target.value)}><option value="">—</option>
            {meas.filter(m => m.dimension === 'temperature').map(m => <option key={m.measurementId} value={m.measurementId}>{m.code}</option>)}</select></label>
        </div>
        <label className="check"><input type="checkbox" checked={tc} onChange={e => setTc(e.target.checked)} /> {t('tempCorrection')}</label>
        {kind === 'WATER_LEVEL' && <div className="subcard">
          <label>{t('waterFactor')}<input required inputMode="decimal" value={f} onChange={e => setF(e.target.value)} /></label>
          <p className="muted small">{t('waterFactorHint')}</p>
          <label className="check"><input type="checkbox" checked={rel} onChange={e => setRel(e.target.checked)} /> {t('relativeLevel')}</label>
          {!rel && <label>{t('sensorElevation')}<input required inputMode="decimal" value={elev} onChange={e => setElev(e.target.value)} /></label>}
        </div>}
        <label>{t('effectiveFrom')}<input type="datetime-local" required value={from} onChange={e => setFrom(e.target.value)} /></label>
        <ErrorBox error={error} />
        <div className="actions"><button type="button" onClick={onClose}>{t('cancel')}</button><button type="submit" className="primary">{t('save')}</button></div>
      </form>
    </Modal>
  )
}

function Recalc({ formula, onClose, onDone }: { formula: FormulaV; onClose: () => void; onDone: () => Promise<void> }) {
  const t = useT()
  const [from, setFrom] = useState(formula.effectiveFrom.slice(0, 16)), [to, setTo] = useState(nowLocal()), [reason, setReason] = useState('')
  const [error, setError] = useState<unknown>(null), [busy, setBusy] = useState(false), [res, setRes] = useState<CalcRun | null>(null)
  return (
    <Modal title={`${t('recalc')}: ${formula.outputCode}`} onClose={onClose}>
      {res ? <><div className="alert ok">{res.resultCount} {t('results').toLowerCase()} · {res.unavailableCount} {t('unavailable').toLowerCase()}</div>
        <div className="actions"><button className="primary" onClick={async () => { onClose(); await onDone() }}>{t('close')}</button></div></> :
        <form onSubmit={async e => {
          e.preventDefault(); setError(null); setBusy(true)
          try { setRes(await api.recalculate(formula.formulaId, toIso(from), toIso(to), reason.trim())) } catch (err) { setError(err) } finally { setBusy(false) }
        }}>
          <p className="muted small">{t('recalcHint')}</p>
          <div className="grid2"><label>{t('periodFrom')}<input type="datetime-local" required value={from} onChange={e => setFrom(e.target.value)} /></label>
            <label>{t('periodTo')}<input type="datetime-local" required value={to} onChange={e => setTo(e.target.value)} /></label></div>
          <label>{t('reason')}<input required maxLength={500} value={reason} onChange={e => setReason(e.target.value)} /></label>
          <ErrorBox error={error} />
          <div className="actions"><button type="button" onClick={onClose}>{t('cancel')}</button><button type="submit" className="primary" disabled={busy}>{busy ? t('loading') : t('recalc')}</button></div>
        </form>}
    </Modal>
  )
}

function ZeroBaseline({ project }: { project: string }) {
  return (
    <>
      <SensorPick render={s => <ZeroPanel key={s.sensorId} sensor={s} />} />
      <BaselinePanel project={project} />
    </>
  )
}

function ZeroPanel({ sensor }: { sensor: Sensor }) {
  const t = useT()
  const [list, setList] = useState<ZeroV[] | null>(null)
  const [open, setOpen] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const load = useCallback(async () => { try { setList(await api.zeros(sensor.sensorId)) } catch (e) { setError(e) } }, [sensor.sensorId])
  useEffect(() => { void load() }, [load])
  return (
    <>
      <div className="toolbar"><h4 className="grow">{t('zeros')}</h4><button className="primary" onClick={() => setOpen(true)}>{t('newZero')}</button></div>
      <p className="muted small">{t('zeroHint')}</p>
      <ErrorBox error={error} />
      {list && (list.length === 0 ? <p className="muted">{t('none')}</p> :
        <table className="grid"><thead><tr><th>{t('r0')}</th><th>{t('t0')}</th><th>{t('readAt')}</th><th>{t('zeroMethod')}</th><th>{t('effectiveFrom')}</th><th>{t('effectiveTo')}</th><th>{t('status')}</th><th></th></tr></thead>
          <tbody>{list.map(z => <tr key={z.zeroId}><td className="mono">{z.r0Digit}</td><td className="mono">{z.t0Celsius ?? '—'}</td><td>{dt(z.readAt)}</td><td className="small">{z.method}</td>
            <td>{dt(z.effectiveFrom)}</td><td>{dt(z.effectiveTo)}</td><td><StatusChip s={z.status} /></td><td className="right"><Decision kind="zeros" id={z.zeroId} status={z.status} onDone={load} /></td></tr>)}</tbody></table>)}
      {open && <SimpleNumForm title={`${t('newZero')}: ${sensor.serialNumber}`} fields={[['r0', t('r0'), true], ['t0', t('t0'), false]]} textFields={[['method', t('zeroMethod')]]} dates={[['readAt', t('readAt')], ['from', t('effectiveFrom')]]}
        onClose={() => setOpen(false)} onSubmit={async v => { await api.createZero(sensor.sensorId, { r0Digit: v.n.r0!, t0Celsius: v.n.t0 ?? null, readAt: v.d.readAt, method: v.s.method, effectiveFrom: v.d.from, note: null }); await load() }} />}
    </>
  )
}

function BaselinePanel({ project }: { project: string }) {
  const t = useT()
  const [meas, setMeas] = useState<MeasurementDef[]>([])
  const [sel, setSel] = useState('')
  const [list, setList] = useState<BaselineV[] | null>(null)
  const [open, setOpen] = useState(false)
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { api.measurements(project).then(m => { setMeas(m); setSel(m[0]?.measurementId ?? '') }, setError) }, [project])
  const load = useCallback(async () => { if (!sel) return; try { setList(await api.baselines(sel)) } catch (e) { setError(e) } }, [sel])
  useEffect(() => { void load() }, [load])
  const m = meas.find(x => x.measurementId === sel)
  return (
    <section className="card spaced">
      <div className="toolbar"><h4 className="grow">{t('baselines')}</h4>
        <select value={sel} onChange={e => setSel(e.target.value)} className="auto">{meas.map(x => <option key={x.measurementId} value={x.measurementId}>{x.code}</option>)}</select>
        <button className="primary" disabled={!m} onClick={() => setOpen(true)}>{t('newBaseline')}</button></div>
      <ErrorBox error={error} />
      {list && (list.length === 0 ? <p className="muted">{t('none')}</p> :
        <table className="grid"><thead><tr><th>{t('value')}</th><th>{t('periodFrom')}</th><th>{t('periodTo')}</th><th>{t('zeroMethod')}</th><th>{t('effectiveFrom')}</th><th>{t('status')}</th><th></th></tr></thead>
          <tbody>{list.map(b => <tr key={b.baselineId}><td className="mono">{b.value} {b.unit}</td><td>{dt(b.periodFrom)}</td><td>{dt(b.periodTo)}</td><td className="small">{b.method}</td><td>{dt(b.effectiveFrom)}</td>
            <td><StatusChip s={b.status} /></td><td className="right"><Decision kind="baselines" id={b.baselineId} status={b.status} onDone={load} /></td></tr>)}</tbody></table>)}
      {open && m && <SimpleNumForm title={`${t('newBaseline')}: ${m.code}`} fields={[['v', `${t('value')} [${m.canonicalUnit}]`, true]]} textFields={[['method', t('zeroMethod')]]}
        dates={[['pf', t('periodFrom')], ['pt', t('periodTo')], ['from', t('effectiveFrom')]]} onClose={() => setOpen(false)}
        onSubmit={async v => { await api.createBaseline(m.measurementId, { value: v.n.v!, unit: m.canonicalUnit, periodFrom: v.d.pf, periodTo: v.d.pt, method: v.s.method, effectiveFrom: v.d.from, note: null }); await load() }} />}
    </section>
  )
}

type FormVals = { n: Record<string, number | undefined>; s: Record<string, string>; d: Record<string, string> }
function SimpleNumForm({ title, fields, textFields, dates, onClose, onSubmit }: { title: string; fields: [string, string, boolean][]; textFields: [string, string][]; dates: [string, string][];
  onClose: () => void; onSubmit: (v: FormVals) => Promise<void> }) {
  const t = useT()
  const [n, setN] = useState<Record<string, string>>({}), [s, setS] = useState<Record<string, string>>({})
  const [d, setD] = useState<Record<string, string>>(() => Object.fromEntries(dates.map(([k]) => [k, nowLocal()])))
  const [error, setError] = useState<unknown>(null)
  return (
    <Modal title={title} onClose={onClose}>
      <form onSubmit={async e => {
        e.preventDefault(); setError(null)
        try {
          await onSubmit({
            n: Object.fromEntries(fields.map(([k]) => [k, (n[k] ?? '').trim() === '' ? undefined : Number(n[k].replace(',', '.'))])),
            s: Object.fromEntries(textFields.map(([k]) => [k, (s[k] ?? '').trim()])), d: Object.fromEntries(dates.map(([k]) => [k, toIso(d[k])])),
          }); onClose()
        } catch (err) { setError(err) }
      }}>
        <div className="grid2">{fields.map(([k, label, req]) => <label key={k}>{label}<input required={req} inputMode="decimal" value={n[k] ?? ''} onChange={e => setN({ ...n, [k]: e.target.value })} /></label>)}</div>
        {textFields.map(([k, label]) => <label key={k}>{label}<input required maxLength={500} value={s[k] ?? ''} onChange={e => setS({ ...s, [k]: e.target.value })} /></label>)}
        <div className="grid2">{dates.map(([k, label]) => <label key={k}>{label}<input type="datetime-local" required value={d[k]} onChange={e => setD({ ...d, [k]: e.target.value })} /></label>)}</div>
        <ErrorBox error={error} />
        <div className="actions"><button type="button" onClick={onClose}>{t('cancel')}</button><button type="submit" className="primary">{t('save')}</button></div>
      </form>
    </Modal>
  )
}
