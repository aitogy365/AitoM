import { useCallback, useEffect, useMemo, useState } from 'react'
import { api, type QuickZ8AiResult, type ClockStatus, type CollectorHealth, type Datalogger, type DeviceProfile, type Json, type MeasurementDef,
  type Project, type Quantity, type SignalLink, type SourceIdentity, type Station, type UnitDef } from '../api'
import { useT } from '../i18n'
import { ErrorBox, Modal, ReasonDialog, StatusTag } from '../ui'
import { msg, tx, type MsgRef, txOr } from '../lang/tx'
import { so3 } from '../so'
import { TimezoneSelect } from '../muiGio'
import { ClockBadge, cycleText } from './GatewayPanel'

/**
 * Menu 05 – Trạm & Thiết bị (SRS Ch.04): 3 tab Trạm / Thiết bị / Kênh & Tín hiệu (SRS-16). Chỉ AITOGY.
 * Kết nối thiết bị: chỉ giá trị đã xác minh tại hiện trường; không có giá trị mặc định cho baud/parity/slave/host (ICD-03 §4).
 */
const PROJECT_KEY = 'aito.project' // một dự án đang chọn dùng chung mọi trang
const nowLocal = () => { const d = new Date(); d.setSeconds(0, 0); return new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 16) }
const toIso = (local: string) => new Date(local).toISOString()

export function StationsDevices() {
  const t = useT()
  const [projects, setProjects] = useState<Project[] | null>(null)
  const [project, setProject] = useState<string>(() => { try { return localStorage.getItem(PROJECT_KEY) ?? '' } catch { return '' } })
  const [tab, setTab] = useState<'tr' | 'tb' | 'kt'>('tr')
  const [quick, setQuick] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [data, setData] = useState<{ stations: Station[]; loggers: Datalogger[]; profiles: DeviceProfile[]; identities: SourceIdentity[]; links: SignalLink[]; measurements: MeasurementDef[] } | null>(null)

  useEffect(() => { api.projects().then(p => { setProjects(p); if (!p.some(x => x.projectId === project) && p[0]) setProject(p[0].projectId) }, setError) }, []) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { try { if (project) localStorage.setItem(PROJECT_KEY, project) } catch { /* bỏ qua */ } }, [project])

  const load = useCallback(async () => {
    if (!project) return
    try {
      const [stations, loggers, profiles, identities, links, measurements] = await Promise.all([api.stations(project), api.dataloggers(), api.deviceProfiles(),
        api.sourceIdentities(project), api.signalLinks(project), api.measurements(project)])
      setData({ stations, loggers, profiles, identities, links, measurements }); setError(null)
    } catch (e) { setError(e) }
  }, [project])
  useEffect(() => { setData(null); void load() }, [load])

  if (projects?.length === 0) return <section className="card"><p className="muted">{t('noProject')}</p></section>
  return (
    <>
      <div className="toolbar">
        <label className="inline">{t('project')}
          <select value={project} onChange={e => setProject(e.target.value)}>
            {projects?.map(p => <option key={p.projectId} value={p.projectId}>{p.code} – {p.name}</option>)}
          </select></label>
        <span className="grow" />
        {project && <button className="primary" onClick={() => setQuick(true)}>{tx('+ Thêm Z-8AI nhanh')}</button>}
      </div>
      {quick && project && <QuickZ8Ai project={project} projectName={projects?.find(p => p.projectId === project)?.code ?? ''} onClose={() => setQuick(false)} onDone={load} />}
      <div className="tabs">
        <button className={tab === 'tr' ? 'on' : ''} onClick={() => setTab('tr')}>{t('tabStations')}</button>
        <button className={tab === 'tb' ? 'on' : ''} onClick={() => setTab('tb')}>{t('tabDevices')}</button>
        <button className={tab === 'kt' ? 'on' : ''} onClick={() => setTab('kt')}>{t('tabSignals')}</button>
      </div>
      <ErrorBox error={error} />
      {!data ? (!error && <p className="muted">{t('loading')}</p>) :
        tab === 'tr' ? <StationsTab project={project} d={data} reload={load} /> :
        tab === 'tb' ? <DevicesTab project={project} d={data} reload={load} /> :
        <SignalsTab project={project} d={data} reload={load} />}
    </>
  )
}

type D = { stations: Station[]; loggers: Datalogger[]; profiles: DeviceProfile[]; identities: SourceIdentity[]; links: SignalLink[]; measurements: MeasurementDef[] }

// ------------------------------------------------------------------ Trạm
function StationsTab({ project, d, reload }: { project: string; d: D; reload: () => Promise<void> }) {
  const t = useT()
  const [sel, setSel] = useState<string | null>(d.stations[0]?.stationId ?? null)
  const [dialog, setDialog] = useState<'new' | 'assign' | null>(null)
  const st = d.stations.find(s => s.stationId === sel)
  return (
    <div className="split">
      <section className="card list">
        <div className="toolbar"><span /><button className="primary" onClick={() => setDialog('new')}>{t('newStation')}</button></div>
        <ul className="items">
          {d.stations.length === 0 && <li className="muted">{t('none')}</li>}
          {d.stations.map(s => <li key={s.stationId} className={sel === s.stationId ? 'on' : ''} onClick={() => setSel(s.stationId)}>
            <span className="mono">{s.code}</span><span>{s.name}</span>
            <span className="muted small">{d.loggers.filter(l => l.stationId === s.stationId).length} {t('device').toLowerCase()}</span></li>)}
        </ul>
      </section>
      <section className="card detail">
        {!st ? <p className="muted">{t('selectItem')}</p> : <>
          <h3>{st.name}</h3>
          <dl><dt>{t('code')}</dt><dd className="mono">{st.code}</dd><dt>{t('status')}</dt><dd><StatusTag status={st.status} /></dd></dl>
          <h4>{t('devicesInStation')}</h4>
          <table className="grid"><thead><tr><th>{t('manufacturer')}</th><th>{t('model')}</th><th>{t('serial')}</th><th>{t('transport')}</th></tr></thead>
            <tbody>{d.loggers.filter(l => l.stationId === st.stationId).map(l => <tr key={l.dataloggerId}><td>{l.manufacturer}</td><td>{l.modelCode}</td><td className="mono">{l.serialNumber}</td><td>{l.transport ?? t('none2')}</td></tr>)}</tbody></table>
          <button onClick={() => setDialog('assign')}>{t('assignDevice')}</button>
        </>}
      </section>
      {dialog === 'new' && <SimpleForm title={t('newStation')} fields={[['code', t('code')], ['name', t('name')]]} onClose={() => setDialog(null)}
        onSubmit={async v => { const s = await api.createStation(project, v.code, v.name); await reload(); setSel(s.stationId) }} />}
      {dialog === 'assign' && st && <AssignDialog station={st} loggers={d.loggers} onClose={() => setDialog(null)} onDone={reload} />}
    </div>
  )
}

function AssignDialog({ station, loggers, onClose, onDone }: { station: Station; loggers: Datalogger[]; onClose: () => void; onDone: () => Promise<void> }) {
  const t = useT()
  const options = loggers.filter(l => l.stationId !== station.stationId)
  const [id, setId] = useState(options[0]?.dataloggerId ?? '')
  const [from, setFrom] = useState(nowLocal())
  const [reason, setReason] = useState('')
  const [error, setError] = useState<unknown>(null)
  return (
    <Modal title={`${t('assignDevice')}: ${station.code}`} onClose={onClose}>
      <form onSubmit={async e => {
        e.preventDefault(); setError(null)
        if (!id) { setError(t('mustSelect')); return }
        try { await api.assignDevice(station.stationId, id, toIso(from), reason.trim()); onClose(); await onDone() } catch (err) { setError(err) }
      }}>
        <label>{t('device')}<select value={id} onChange={e => setId(e.target.value)}>
          {options.map(l => <option key={l.dataloggerId} value={l.dataloggerId}>{l.manufacturer} {l.modelCode} – {l.serialNumber}{l.stationCode ? ` (${l.stationCode})` : ''}</option>)}
        </select></label>
        <label>{t('effectiveFrom')}<input type="datetime-local" required value={from} onChange={e => setFrom(e.target.value)} /></label>
        <label>{t('reasonOpt')}<input maxLength={500} value={reason} onChange={e => setReason(e.target.value)} /></label>
        <ErrorBox error={error} />
        <div className="actions"><button type="button" onClick={onClose}>{t('cancel')}</button><button type="submit" className="primary">{t('save')}</button></div>
      </form>
    </Modal>
  )
}

// ------------------------------------------------------------------ Thiết bị
function DevicesTab({ project, d, reload }: { project: string; d: D; reload: () => Promise<void> }) {
  const t = useT()
  const mine = d.loggers.filter(l => l.projectId === project)
  const free = d.loggers.filter(l => !l.stationId)
  const [sel, setSel] = useState<string | null>(mine[0]?.dataloggerId ?? free[0]?.dataloggerId ?? null)
  const [dialog, setDialog] = useState<'new' | 'channel' | null>(null)
  const l = d.loggers.find(x => x.dataloggerId === sel)
  const item = (x: Datalogger) => <li key={x.dataloggerId} className={sel === x.dataloggerId ? 'on' : ''} onClick={() => setSel(x.dataloggerId)}>
    <span className="mono">{x.serialNumber}</span><span>{x.manufacturer} {x.modelCode}</span><span className="muted small">{x.stationCode ?? t('unassigned')}</span></li>
  return (
    <>
      <div className="split">
        <section className="card list">
          <div className="toolbar"><span /><button className="primary" onClick={() => setDialog('new')}>{t('newDevice')}</button></div>
          <ul className="items">
            {mine.length + free.length === 0 && <li className="muted">{t('none')}</li>}
            {mine.map(item)}
            {free.length > 0 && <li className="muted small sep">{t('unassigned')}</li>}
            {free.map(item)}
          </ul>
        </section>
        <section className="card detail">
          {!l ? <p className="muted">{t('selectItem')}</p> : <>
            <h3>{l.manufacturer} {l.modelCode} <span className="mono">{l.serialNumber}</span></h3>
            <dl><dt>{t('tabStations')}</dt><dd>{l.stationCode ?? t('unassigned')}</dd><dt>{t('firmware')}</dt><dd>{l.firmwareVersion ?? t('none2')}</dd></dl>
            <ConnectionForm key={l.dataloggerId} logger={l} profiles={d.profiles} onSaved={reload} />
            <h4>{t('channels')}</h4>
            {l.channels.length === 0 ? <p className="muted">{t('none')}</p> :
              <table className="grid"><thead><tr><th>{t('channelCode')}</th><th>{t('signalKind')}</th></tr></thead>
                <tbody>{l.channels.map(c => <tr key={c.channelId}><td className="mono">{c.channelCode}</td><td>{c.signalKind ?? t('none2')}</td></tr>)}</tbody></table>}
            <button onClick={() => setDialog('channel')}>{t('addChannel')}</button>
          </>}
        </section>
      </div>
      <Collectors identities={d.identities} reload={reload} />
      {dialog === 'new' && <NewDevice profiles={d.profiles} onClose={() => setDialog(null)} onCreated={async id => { await reload(); setSel(id) }} />}
      {dialog === 'channel' && l && <SimpleForm title={`${t('addChannel')}: ${l.serialNumber}`} fields={[['code', t('channelCode')], ['kind', t('signalKind'), true]]}
        onClose={() => setDialog(null)} onSubmit={async v => { await api.createChannel(l.dataloggerId, v.code, v.kind || null); await reload() }} />}
    </>
  )
}

function NewDevice({ profiles, onClose, onCreated }: { profiles: DeviceProfile[]; onClose: () => void; onCreated: (id: string) => Promise<void> }) {
  const t = useT()
  const [profile, setProfile] = useState(profiles[0]?.code ?? '')
  const p = profiles.find(x => x.code === profile)
  const [serial, setSerial] = useState(''), [fw, setFw] = useState('')
  const [error, setError] = useState<unknown>(null)
  return (
    <Modal title={t('newDevice')} onClose={onClose}>
      <form onSubmit={async e => {
        e.preventDefault(); setError(null)
        if (!p) return
        try { const r = await api.createDatalogger(p.manufacturer, p.modelCode, serial.trim(), fw.trim() || null); onClose(); await onCreated(r.id) } catch (err) { setError(err) }
      }}>
        <label>{t('profile')}<select value={profile} onChange={e => setProfile(e.target.value)}>
          {profiles.map(x => <option key={x.code} value={x.code}>{x.manufacturer} {x.modelCode} ({x.specVersion}){x.approvalStatus !== 'APPROVED' ? ' – ' + t('blocked') : ''}</option>)}
        </select></label>
        {p?.notes && <p className="muted small">{p.notes}</p>}
        <label>{t('serial')}<input required maxLength={64} value={serial} onChange={e => setSerial(e.target.value)} /></label>
        <label>{t('firmware')}<input maxLength={64} value={fw} onChange={e => setFw(e.target.value)} /></label>
        <ErrorBox error={error} />
        <div className="actions"><button type="button" onClick={onClose}>{t('cancel')}</button><button type="submit" className="primary">{t('create')}</button></div>
      </form>
    </Modal>
  )
}

/**
 * Trường kết nối theo tuyến truyền – đúng các tham số adapter cần (không giá trị mặc định cho cổng/baud/parity/stop/slave).
 * RS485 (COMM-RS485-R01): tầng cổng nối tiếp (COM, baud, data bits, parity, stop bits) tách với giao thức (Modbus RTU: địa chỉ slave).
 * Data bits của Modbus RTU cố định 8 theo chuẩn Modbus over Serial Line.
 */
type FieldDef = [key: string, type: 'text' | 'number' | 'select', options?: string[], fixed?: string]
const FIELDS: Record<string, FieldDef[]> = {
  RS485: [['port', 'text'], ['baudRate', 'select', ['1200', '2400', '4800', '9600', '14400', '19200', '38400', '57600', '115200']], ['dataBits', 'number', undefined, '8'],
    ['parity', 'select', ['None', 'Even', 'Odd']], ['stopBits', 'select', ['1', '2']], ['unitId', 'number'], ['pollSeconds', 'number'], ['timeoutMs', 'number']],
  MODBUS_TCP: [['host', 'text'], ['tcpPort', 'number'], ['unitId', 'number'], ['pollSeconds', 'number'], ['timeoutMs', 'number']],
  // thiết bị tự đẩy (Geositer, DCT20S) – QĐ 25/11: chu kỳ đo gửi xuống thiết bị + tự chỉnh giờ (để trống = giữ như thiết bị đang đặt)
  TCP_PUSH: [['pollSeconds', 'select', ['60', '300', '600', '900', '1800', '3600', '21600', '86400']], ['clockSync', 'select', ['true', 'false']]],
}
const OPTIONAL = new Set(['TCP_PUSH.pollSeconds', 'TCP_PUSH.clockSync'])
const FIELD_LABEL: Record<string, MsgRef> = {
  port: msg('Cổng COM (vd. COM4)'), baudRate: msg('Baud rate'), dataBits: msg('Data bits'), parity: msg('Parity'), stopBits: msg('Stop bits'), unitId: msg('Địa chỉ thiết bị (slave ID)'),
  pollSeconds: msg('Chu kỳ đo (giây)'), clockSync: msg('Tự chỉnh giờ thiết bị (true/false)'), timeoutMs: msg('Thời gian chờ phản hồi (ms)'), host: msg('Địa chỉ Z-KEY (LAN/VPN)'), tcpPort: msg('Cổng TCP'),
}
const TRANSPORTS: Record<string, string[]> = { MODBUS_RTU: ['RS485', 'MODBUS_TCP'], TCP_PUSH: ['TCP_PUSH'], SFTP_FILE: ['SFTP_FILE'], HTTP_PUSH: ['HTTP_PUSH'], MQTT: ['MQTT'] }

function ConnectionForm({ logger, profiles, onSaved }: { logger: Datalogger; profiles: DeviceProfile[]; onSaved: () => Promise<void> }) {
  const t = useT()
  const matching = profiles.filter(p => p.manufacturer.toLowerCase() === logger.manufacturer.toLowerCase() && p.modelCode.toLowerCase() === logger.modelCode.toLowerCase())
  const [profile, setProfile] = useState(logger.profileCode ?? matching[0]?.code ?? '')
  const p = profiles.find(x => x.code === profile)
  const transports = p ? TRANSPORTS[p.interfaceType] ?? [] : []
  const [transport, setTransport] = useState(logger.transport ?? transports[0] ?? '')
  const [tz, setTz] = useState(logger.clockTimezone ?? '')
  const [conn, setConn] = useState<Record<string, string>>(() => Object.fromEntries(Object.entries(logger.connectionConfig ?? {}).map(([k, v]) => [k, String(v ?? '')])))
  const [reason, setReason] = useState('')
  const [error, setError] = useState<unknown>(null)
  const [saved, setSaved] = useState(false)
  const fields = FIELDS[transport] ?? []
  return (
    <form className="subcard" onSubmit={async e => {
      e.preventDefault(); setError(null); setSaved(false)
      const cfg: Json = {}
      for (const [k, type, opts, fixed] of fields) {
        const v = (fixed ?? conn[k] ?? '').trim()
        if (v !== '') cfg[k] = type === 'number' || (type === 'select' && opts?.every(o => /^\d+$/.test(o))) ? Number(v) : v
      }
      try {
        await api.setConnection(logger.dataloggerId, { profileCode: profile || null, transport: transport || null, connectionConfig: fields.length ? cfg : null, clockTimezone: tz.trim() || null, reason: reason.trim() })
        setSaved(true); setReason(''); await onSaved()
      } catch (err) { setError(err) }
    }}>
      <h4>{t('connection')}</h4>
      <div className="grid2">
        <label>{t('profile')}<select value={profile} onChange={e => setProfile(e.target.value)}>
          <option value="">{t('none2')}</option>
          {matching.map(x => <option key={x.code} value={x.code}>{x.code}</option>)}
        </select></label>
        <label>{t('transport')}<select value={transport} onChange={e => setTransport(e.target.value)}>
          <option value="">{t('none2')}</option>{transports.map(x => <option key={x}>{x}</option>)}</select></label>
      </div>
      {p && <p className="small"><span className={'tag ' + (p.approvalStatus === 'APPROVED' ? 'ok' : 'off')}>{p.approvalStatus === 'APPROVED' ? t('approved') : t('blocked')}</span>
        {p.minCycleSeconds ? <span className="muted"> · min {p.minCycleSeconds} s</span> : null} <span className="muted"> · {p.sourceDoc}</span></p>}
      {fields.length > 0 && <div className="grid2">{fields.map(([k, type, opts, fixed]) =>
        <label key={k}>{txOr(FIELD_LABEL[k], k)}{fixed ? <input value={fixed} disabled />
          : type === 'select' ? <select required={!OPTIONAL.has(`${transport}.${k}`)} value={conn[k] ?? ''} onChange={e => setConn({ ...conn, [k]: e.target.value })}><option value="">—</option>{opts!.map(o => <option key={o}>{o}</option>)}</select>
          : <input type={type} value={conn[k] ?? ''} onChange={e => setConn({ ...conn, [k]: e.target.value })} />}</label>)}</div>}
      {transport === 'RS485' && <p className="muted small">{tx('Thông số phải đúng với thiết bị thật – dò bằng')} <span className="mono">aito-collector quet-rs485 --port COMx</span> {tx('trên máy trạm. Hệ thống chỉ ĐỌC (FC03), không ghi cấu hình vào thiết bị.')}</p>}
      {logger.transport && <CommStatus logger={logger} />}
      {p?.clockPolicy === 'SOURCE_CLOCK' && <label>{t('clockTimezone')}<TimezoneSelect allowEmpty value={tz} onChange={setTz} /></label>}
      {p?.clockPolicy === 'SOURCE_CLOCK' && <p className="muted small">{t('clockTzHint')}</p>}
      {transport === 'TCP_PUSH' && <p className="muted small">{tx('Khi đã khai múi giờ: máy thu thập đo lệch giờ thiết bị, lệch quá 5 giây thì tự gửi lệnh chỉnh giờ (tối đa 1 lần/giờ) và gửi chu kỳ đo xuống thiết bị (Geositer: 60–59 940 giây; DCT20S: chưa gửi – chờ hãng xác nhận định dạng lệnh). Mọi lệnh và phản hồi được lưu nguyên.')}</p>}
      <p className="muted small">{t('connectionHint')}</p>
      <label>{t('reasonOpt')}<input maxLength={500} value={reason} onChange={e => setReason(e.target.value)} /></label>
      <ErrorBox error={error} />
      {saved && <div className="alert ok">✓</div>}
      <div className="actions left"><button type="submit" className="primary">{t('save')}</button></div>
    </form>
  )
}

function Collectors({ identities, reload }: { identities: SourceIdentity[]; reload: () => Promise<void> }) {
  const t = useT()
  const [dialog, setDialog] = useState<{ revoke: SourceIdentity } | null>(null)
  const [health, setHealth] = useState<CollectorHealth | null>(null)
  const [error, setError] = useState<unknown>(null)
  return (
    <section className="card spaced">
      <div className="toolbar"><h4 className="grow">{t('collectors')}</h4></div>
      <p className="muted small">{tx('Máy thu thập tự đăng ký khi chạy lần đầu – gán ở Cài đặt › Thiết lập › Phát hiện thiết bị (không còn mã kết nối).')}</p>
      <ErrorBox error={error} />
      {identities.length === 0 ? <p className="muted">{t('none')}</p> :
        <table className="grid"><thead><tr><th>{t('name')}</th><th>{t('status')}</th><th>{t('lastHeartbeat')}</th><th></th></tr></thead>
          <tbody>{identities.map(i => <tr key={i.sourceIdentityId}>
            <td>{i.displayName}<div className="mono small muted">{i.sourceIdentityId}</div></td>
            <td><StatusTag status={i.status} /></td>
            <td>{i.lastHeartbeatAt ? new Date(i.lastHeartbeatAt).toLocaleString() : t('none2')}</td>
            <td className="right">
              <button className="small" onClick={async () => { try { setHealth(await api.collectorHealth(i.sourceIdentityId)) } catch (e) { setError(e) } }}>{t('health')}</button>{' '}
              {i.status === 'active' && <button className="small danger" onClick={() => setDialog({ revoke: i })}>{t('revokeToken')}</button>}
            </td></tr>)}</tbody></table>}
      {dialog && <ReasonDialog title={`${t('revokeToken')}: ${dialog.revoke.displayName}`} onClose={() => setDialog(null)}
        onSubmit={async r => { await api.revokeCredential(dialog.revoke.sourceIdentityId, r); await reload() }} />}
      {health && <Modal title={t('health')} onClose={() => setHealth(null)}>
        <dl><dt>{tx('Đồng hồ')}</dt><dd><ClockBadge c={health.clock} /></dd><dt>{t('lastHeartbeat')}</dt><dd>{health.receivedAt ? new Date(health.receivedAt).toLocaleString() : t('none2')}</dd><dt>Version</dt><dd>{health.collectorVersion ?? t('none2')}</dd></dl>
        {health.snapshot && <pre className="pre">{JSON.stringify(health.snapshot, null, 2)}</pre>}
        <h4>{t('unregisteredDevices')}</h4>
        {health.unregisteredDevices.length === 0 ? <p className="muted">{t('none')}</p> : <ul className="plain">{health.unregisteredDevices.map(u => <li key={u.manufacturer + u.serialNumber}>{u.manufacturer} <span className="mono">{u.serialNumber}</span> ×{u.seenCount}</li>)}</ul>}
        <h4>{t('diagnostics')}</h4>
        {health.recentDiagnostics.length === 0 ? <p className="muted">{t('none')}</p> : <ul className="plain">{health.recentDiagnostics.slice(0, 20).map((x, i) => <li key={i}><span className="mono small">{new Date(x.occurredAt).toLocaleString()}</span> {x.code} {x.deviceSerial ?? ''}</li>)}</ul>}
      </Modal>}
    </section>
  )
}

// ------------------------------------------------------------------ Kênh & Tín hiệu
function SignalsTab({ project, d, reload }: { project: string; d: D; reload: () => Promise<void> }) {
  const t = useT()
  const [open, setOpen] = useState(false)
  const [remap, setRemap] = useState<SignalLink | null>(null)
  const idName = useMemo(() => new Map(d.identities.map(i => [i.sourceIdentityId, i.displayName])), [d.identities])
  // Một phép đo đang nhận từ nhiều kênh cùng lúc → cảnh báo (số liệu các cảm biến bị trộn vào một chuỗi)
  const shared = useMemo(() => {
    const n = new Map<string, number>()
    for (const l of d.links) if (l.measurementId && !l.effectiveTo) n.set(l.measurementId, (n.get(l.measurementId) ?? 0) + 1)
    return new Set([...n].filter(([, c]) => c > 1).map(([m]) => m))
  }, [d.links])
  return (
    <section className="card">
      <div className="toolbar"><span className="muted small grow">{t('signalsHint')}</span><button className="primary" onClick={() => setOpen(true)}>{t('linkChannel')}</button></div>
      {d.links.length === 0 ? <p className="muted">{t('none')}</p> :
        <table className="grid"><thead><tr><th>{t('device')}</th><th>{t('channel')}</th><th>{t('measurement')}</th><th>{t('collector')}</th><th>{t('effectiveFrom')}</th><th>{t('effectiveTo')}</th><th>{t('revision')}</th><th></th></tr></thead>
          <tbody>{d.links.map((l, i) => <tr key={l.signalSourceId + i} className={l.measurementId && shared.has(l.measurementId) && !l.effectiveTo ? 'warn' : undefined}>
            <td className="mono">{l.dataloggerSerial ?? t('none2')}</td><td className="mono">{l.channelCode ?? t('none2')}</td><td className="mono">{l.measurementCode ?? t('none2')}</td>
            <td>{idName.get(l.sourceIdentityId) ?? l.sourceIdentityId}</td>
            <td>{l.effectiveFrom ? new Date(l.effectiveFrom).toLocaleString() : t('none2')}</td><td>{l.effectiveTo ? new Date(l.effectiveTo).toLocaleString() : ''}</td><td>{l.revision ?? ''}</td>
            <td>{!l.effectiveTo && <button className="small" onClick={() => setRemap(l)}>{tx('Đổi phép đo')}</button>}</td>
          </tr>)}</tbody></table>}
      {shared.size > 0 && <div className="alert warn">{tx('Có phép đo đang nhận số liệu từ nhiều kênh cùng lúc (dòng tô màu). Mỗi cảm biến cần một phép đo riêng – bấm "Đổi phép đo" để tách.')}</div>}
      {open && <LinkDialog project={project} d={d} onClose={() => setOpen(false)} onDone={reload} />}
      {remap && <RemapDialog project={project} link={remap} measurements={d.measurements} onClose={() => setRemap(null)} onDone={reload} />}
    </section>
  )
}

function LinkDialog({ project, d, onClose, onDone }: { project: string; d: D; onClose: () => void; onDone: () => Promise<void> }) {
  const t = useT()
  const loggers = d.loggers.filter(l => l.projectId === project && l.channels.length > 0)
  const ids = d.identities.filter(i => i.status === 'active')
  const [identity, setIdentity] = useState(ids[0]?.sourceIdentityId ?? '')
  const [logger, setLogger] = useState(loggers[0]?.dataloggerId ?? '')
  const channels = loggers.find(l => l.dataloggerId === logger)?.channels ?? []
  const [channel, setChannel] = useState(channels[0]?.channelId ?? '')
  const [measurements, setMeasurements] = useState(d.measurements)
  const [measurement, setMeasurement] = useState(d.measurements[0]?.measurementId ?? '')
  const [newMeas, setNewMeas] = useState<null | { code: string; quantity: string }>(null)
  const [quantities, setQuantities] = useState<Quantity[]>([])
  const [units, setUnits] = useState<UnitDef[]>([])
  const [newQty, setNewQty] = useState<null | { code: string; unit: string }>(null)
  const [from, setFrom] = useState(nowLocal())
  const [reason, setReason] = useState('')
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { Promise.all([api.quantities(), api.units()]).then(([q, u]) => { setQuantities(q); setUnits(u) }, setError) }, [])
  useEffect(() => { setChannel(channels[0]?.channelId ?? '') }, [logger]) // eslint-disable-line react-hooks/exhaustive-deps

  return (
    <Modal title={t('linkChannel')} onClose={onClose}>
      <form onSubmit={async e => {
        e.preventDefault(); setError(null)
        try {
          let mId = measurement
          if (newMeas) {
            let qCode = newMeas.quantity
            if (newQty) {
              const u = units.find(x => x.code === newQty.unit)
              if (!u) throw new Error(t('mustSelect'))
              qCode = (await api.createQuantity(newQty.code.trim(), u.dimension, u.code)).code
            }
            mId = (await api.createMeasurement(project, newMeas.code.trim(), qCode)).id
            setMeasurements([...measurements]) // làm mới sau khi đóng
          }
          if (!identity || !channel || !mId) { setError(t('mustSelect')); return }
          await api.createSignalLink(project, { sourceIdentityId: identity, channelId: channel, measurementId: mId, effectiveFrom: toIso(from), reason: reason.trim() })
          onClose(); await onDone()
        } catch (err) { setError(err) }
      }}>
        <label>{t('collector')}<select value={identity} onChange={e => setIdentity(e.target.value)}>{ids.map(i => <option key={i.sourceIdentityId} value={i.sourceIdentityId}>{i.displayName}</option>)}</select></label>
        <div className="grid2">
          <label>{t('device')}<select value={logger} onChange={e => setLogger(e.target.value)}>{loggers.map(l => <option key={l.dataloggerId} value={l.dataloggerId}>{l.serialNumber} ({l.modelCode})</option>)}</select></label>
          <label>{t('channel')}<select value={channel} onChange={e => setChannel(e.target.value)}>{channels.map(c => <option key={c.channelId} value={c.channelId}>{c.channelCode}</option>)}</select></label>
        </div>
        {!newMeas ? <>
          <label>{t('measurement')}<select value={measurement} onChange={e => setMeasurement(e.target.value)}>
            {measurements.map(m => <option key={m.measurementId} value={m.measurementId}>{m.code} [{m.dimension}, {m.canonicalUnit}]</option>)}</select></label>
          <button type="button" className="small" onClick={() => setNewMeas({ code: '', quantity: quantities[0]?.code ?? '' })}>+ {t('newMeasurement')}</button>
        </> : <div className="subcard">
          <label>{t('newMeasurement')} – {t('code')}<input required maxLength={128} value={newMeas.code} onChange={e => setNewMeas({ ...newMeas, code: e.target.value })} /></label>
          {!newQty ? <>
            <label>{t('quantity')}<select value={newMeas.quantity} onChange={e => setNewMeas({ ...newMeas, quantity: e.target.value })}>
              {quantities.map(q => <option key={q.code} value={q.code}>{q.code} [{q.dimension}, {q.canonicalUnit}]</option>)}</select></label>
            <button type="button" className="small" onClick={() => setNewQty({ code: '', unit: units[0]?.code ?? '' })}>+ {t('newQuantity')}</button>
          </> : <div className="grid2">
            <label>{t('newQuantity')} – {t('code')}<input required maxLength={64} value={newQty.code} onChange={e => setNewQty({ ...newQty, code: e.target.value })} /></label>
            <label>{t('unit')}<select value={newQty.unit} onChange={e => setNewQty({ ...newQty, unit: e.target.value })}>
              {units.map(u => <option key={u.code} value={u.code}>{u.code} ({u.dimension})</option>)}</select></label>
          </div>}
        </div>}
        <label>{t('effectiveFrom')}<input type="datetime-local" required value={from} onChange={e => setFrom(e.target.value)} /></label>
        <label>{t('reasonOpt')}<input maxLength={500} value={reason} onChange={e => setReason(e.target.value)} /></label>
        <ErrorBox error={error} />
        <div className="actions"><button type="button" onClick={onClose}>{t('cancel')}</button><button type="submit" className="primary">{t('save')}</button></div>
      </form>
    </Modal>
  )
}

// ------------------------------------------------------------------ tiện ích
function SimpleForm({ title, fields, onClose, onSubmit }: { title: string; fields: [string, string, boolean?][]; onClose: () => void; onSubmit: (v: Record<string, string>) => Promise<void> }) {
  const t = useT()
  const [v, setV] = useState<Record<string, string>>({})
  const [error, setError] = useState<unknown>(null)
  return (
    <Modal title={title} onClose={onClose}>
      <form onSubmit={async e => {
        e.preventDefault(); setError(null)
        try { await onSubmit(Object.fromEntries(fields.map(([k]) => [k, (v[k] ?? '').trim()]))); onClose() } catch (err) { setError(err) }
      }}>
        {fields.map(([k, label, optional]) => <label key={k}>{label}<input required={!optional} maxLength={256} value={v[k] ?? ''} onChange={e => setV({ ...v, [k]: e.target.value })} /></label>)}
        <ErrorBox error={error} />
        <div className="actions"><button type="button" onClick={onClose}>{t('cancel')}</button><button type="submit" className="primary">{t('save')}</button></div>
      </form>
    </Modal>
  )
}

// ------------------------------------------------------------------ trạng thái kết nối thiết bị (heartbeat collector)
const COMM_VI: Record<string, MsgRef> = {
  PORT_NOT_FOUND: msg('Không có cổng COM trên máy trạm'), PORT_IN_USE: msg('Cổng đang bị phần mềm khác giữ'), PORT_DISCONNECTED: msg('Mất kết nối cổng (rút USB?)'),
  RECONNECT_WAIT: msg('Đang chờ thử mở lại cổng'), SETTINGS_CONFLICT: msg('Xung đột tham số cổng (hai thiết bị cùng bus khác baud/parity)'),
  TIMEOUT: msg('Thiết bị không phản hồi – kiểm baud/parity/slave/dây A-B/nguồn'), PARTIAL_FRAME: msg('Phản hồi thiếu byte (nhiễu/dây)'), CRC_ERROR: msg('Sai CRC (nhiễu/sai parity)'),
  WRONG_SLAVE: msg('Sai địa chỉ slave'), BAD_FRAME: msg('Khung trả lời sai'), MODBUS_EXCEPTION: msg('Thiết bị báo lỗi Modbus'), IO_ERROR: msg('Lỗi I/O cổng'), CONFIG_INVALID: msg('Cấu hình kết nối chưa đủ/sai'),
}
const CH_VI: Record<string, MsgRef> = {
  OK: msg('Đang dùng – hợp lệ'), DISABLED_IN_DEVICE: msg('Tắt trong thiết bị'), NOT_USED: msg('Chưa sử dụng (chưa gán cảm biến)'), INVALID_SCALE: msg('Thang đo không hợp lệ'),
  OUT_OF_RANGE: msg('Vượt dải đo'), SIGNAL_LOSS: msg('MẤT TÍN HIỆU'), UNKNOWN_MAPPING: msg('Chưa rõ'),
}
/** Loại số đo trong dòng MES của ACE ADL-200A (tài liệu Command Protocol). */
const ACE_TYPE: Record<number, MsgRef> = { 1: msg('Dây rung (Hz)'), 2: msg('Điện áp (mV)'), 3: msg('Cầu (µV)'), 4: msg('MPI'), 5: msg('Điện trở → °C'), 6: msg('Điện trở → °C'), 7: msg('Điện trở → °C') }
interface ChState { channel: number; state: string; type: string | number; n?: number; electrical?: number | null; unit: string | null; raw?: number; value?: number | null; deviceTime?: string }

function CommStatus({ logger }: { logger: Datalogger }) {
  const [snap, setSnap] = useState<Record<string, unknown> | null>(null)
  const [at, setAt] = useState<string | null>(null)
  const [clock, setClock] = useState<ClockStatus | null>(null)
  const [error, setError] = useState<unknown>(null)
  const [busy, setBusy] = useState(false)
  const check = async () => {
    if (!logger.projectId) return
    setBusy(true); setError(null)
    try {
      const ids = (await api.sourceIdentities(logger.projectId)).filter(i => !i.revokedAt)
      const hs = await Promise.all(ids.map(i => api.collectorHealth(i.sourceIdentityId).catch(() => null)))
      const h = hs.find(x => x?.snapshot && Object.keys(x.snapshot).some(k => k.includes(`.${logger.serialNumber}.`)))
      setSnap(h?.snapshot as Record<string, unknown> ?? {}); setAt(h?.receivedAt ?? null); setClock(h?.clock ?? null)
    } catch (e) { setError(e) } finally { setBusy(false) }
  }
  useEffect(() => { void check() }, [logger.dataloggerId]) // eslint-disable-line react-hooks/exhaustive-deps
  const key = Object.keys(snap ?? {}).find(k => k.endsWith(`.${logger.serialNumber}.comm`))?.replace(/\.comm$/, '')
  const get = (k: string) => key ? (snap as Record<string, unknown>)[`${key}.${k}`] : undefined
  const comm = get('comm') as { settings?: string; unitId?: number; code?: string | null; error?: string | null; elapsedMs?: number | null
    port?: string; logger?: number; measureMs?: number | null; lines?: number; readings?: number } | undefined
  const chs = (get('channels') as ChState[] | undefined) ?? []
  const lastPoll = get('lastPollAt') as string | undefined, lastSample = get('lastSampleAt') as string | undefined
  return (
    <div className="subcard">
      <div className="toolbar"><h4 className="grow">{tx('Trạng thái kết nối')}</h4>
        <button type="button" className="small" disabled={busy} onClick={() => void check()}>{busy ? '…' : tx('Kiểm tra kết nối')}</button></div>
      <ErrorBox error={error} />
      {snap && !key && <p className="muted small">{tx('Chưa có heartbeat của collector cho thiết bị này. Kiểm tra collector đang chạy trên máy trạm và token còn hiệu lực.')}</p>}
      {comm && <dl>
        <dt>{tx('Trạng thái')}</dt><dd>{comm.code ? <span className="tag off">{txOr(COMM_VI[comm.code], comm.code)}</span> : <span className="tag ok">{tx('Kết nối được')}</span>}</dd>
        {comm.logger != null
          ? <><dt>{tx('Tham số')}</dt><dd className="mono">{comm.port} · {tx('ID logger {a}', { a: comm.logger })}</dd>
              <dt>{tx('Thời gian đo')}</dt><dd>{comm.measureMs != null ? tx('{a} giây', { a: (comm.measureMs / 1000).toFixed(1) }) : '—'} · {tx('{a} dòng, {b} số đo', { a: comm.lines ?? 0, b: comm.readings ?? 0 })}</dd></>
          : <><dt>{tx('Tham số')}</dt><dd className="mono">{comm.settings} · slave {comm.unitId}</dd></>}
        {comm.error && <><dt>{tx('Chi tiết')}</dt><dd className="small">{comm.error}</dd></>}
        <dt>{tx('Đọc lần cuối')}</dt><dd>{lastPoll ? new Date(lastPoll).toLocaleString() : '—'}{comm.elapsedMs != null && ` · ${comm.elapsedMs} ms`}</dd>
        <dt>{tx('Mẫu tốt cuối')}</dt><dd>{lastSample ? new Date(lastSample).toLocaleString() : '—'}</dd>
        <dt>Heartbeat</dt><dd>{at ? new Date(at).toLocaleString() : '—'}</dd>
        <dt>{tx('Chu kỳ đo')}</dt><dd>{typeof get('pollSeconds') === 'number' ? cycleText(get('pollSeconds') as number) : '—'}
          {typeof get('nextPollAt') === 'string' && <span className="muted small"> · {tx('lần đo kế tiếp {a}', { a: new Date(get('nextPollAt') as string).toLocaleTimeString() })}</span>}</dd>
        <dt>{tx('Đồng hồ')}</dt><dd><ClockBadge c={clock} /></dd>
      </dl>}
      {chs.length > 0 && <table className="grid small"><thead><tr><th>{tx('Kênh')}</th><th>{tx('Loại')}</th><th>{tx('N (gốc)')}</th><th>{tx('Giá trị điện')}</th><th>{tx('Tình trạng')}</th></tr></thead><tbody>
        {chs.map((c, i) => <tr key={`${c.channel}-${i}`}><td>{c.channel}</td>
          <td>{typeof c.type === 'number' ? tx(ACE_TYPE[c.type] ?? msg('Loại {a}'), { a: c.type }) : c.type === 'current' ? tx('Dòng') : tx('Áp')}</td>
          <td className="mono">{c.raw ?? c.n}</td>
          <td className="mono">{c.raw !== undefined ? (c.value == null ? '—' : `${so3(c.value)} ${c.unit ?? ''}`) : c.electrical == null ? '—' : `${so3(c.electrical)} ${c.unit}`}</td>
          <td><span className={'tag ' + (c.state === 'OK' ? 'ok' : c.state === 'NOT_USED' || c.state === 'DISABLED_IN_DEVICE' ? '' : 'off')}>{txOr(CH_VI[c.state], c.state)}</span></td></tr>)}
      </tbody></table>}
      <p className="muted small">{tx('Kiểm tra trực tiếp tại máy trạm (không cần máy chủ):')} <span className="mono">aito-collector kiem-tra-rs485 --port {String(logger.connectionConfig?.port ?? 'COMx')} --baud {String(logger.connectionConfig?.baudRate ?? '…')} --parity {String(logger.connectionConfig?.parity ?? '…')} --stop {String(logger.connectionConfig?.stopBits ?? '…')} --unit {String(logger.connectionConfig?.unitId ?? '…')}</span>{tx('. Lịch sử và đồ thị: Menu 07.')}</p>
    </div>
  )
}

/** Đổi phép đo của một nguồn tín hiệu: đóng ánh xạ cũ tại "Hiệu lực từ", mở ánh xạ mới (lịch sử giữ nguyên, có lý do). */
function RemapDialog({ project, link, measurements, onClose, onDone }: { project: string; link: SignalLink; measurements: MeasurementDef[]; onClose: () => void; onDone: () => Promise<void> }) {
  const t = useT()
  const others = measurements.filter(m => m.measurementId !== link.measurementId)
  const cur = measurements.find(m => m.measurementId === link.measurementId)
  const [measurement, setMeasurement] = useState(others[0]?.measurementId ?? '')
  const [newCode, setNewCode] = useState<string | null>(others.length === 0 ? '' : null)
  const [from, setFrom] = useState(nowLocal())
  const [reason, setReason] = useState('')
  const [error, setError] = useState<unknown>(null)
  return (
    <Modal title={tx('Đổi phép đo – kênh {a} ({b})', { a: link.channelCode ?? '', b: link.dataloggerSerial ?? '' })} onClose={onClose}>
      <form onSubmit={async e => {
        e.preventDefault(); setError(null)
        try {
          let mId = measurement
          if (newCode !== null) {
            if (!cur) throw new Error(t('mustSelect'))
            mId = (await api.createMeasurement(project, newCode.trim(), cur.quantityCode)).id
          }
          if (!mId || !reason.trim()) { setError(t('mustSelect')); return }
          await api.remapSignal(link.signalSourceId, { measurementId: mId, channelId: link.channelId, sensorId: null, effectiveFrom: toIso(from), reason: reason.trim() })
          onClose(); await onDone()
        } catch (err) { setError(err) }
      }}>
        <p className="muted small">{tx('Hiện tại:')} <span className="mono">{link.measurementCode}</span>{tx('. Ánh xạ cũ được đóng tại thời điểm "Hiệu lực từ"; số liệu trước đó giữ nguyên.')}</p>
        {newCode === null ? <>
          <label>{t('measurement')}<select value={measurement} onChange={e => setMeasurement(e.target.value)}>
            {others.map(m => <option key={m.measurementId} value={m.measurementId}>{m.code} [{m.dimension}, {m.canonicalUnit}]</option>)}</select></label>
          <button type="button" className="small" onClick={() => setNewCode('')}>+ {t('newMeasurement')}</button>
        </> : <label>{t('newMeasurement')} – {t('code')} <span className="muted small">{tx('(cùng đại lượng')} {cur?.quantityCode})</span>
          <input required maxLength={128} value={newCode} onChange={e => setNewCode(e.target.value)} /></label>}
        <label>{t('effectiveFrom')}<input type="datetime-local" required value={from} onChange={e => setFrom(e.target.value)} /></label>
        <label>{tx('Lý do đổi (bắt buộc – thay đổi số liệu)')}<input required maxLength={500} value={reason} onChange={e => setReason(e.target.value)} /></label>
        <ErrorBox error={error} />
        <div className="actions"><button type="button" onClick={onClose}>{t('cancel')}</button><button type="submit" className="primary">{t('save')}</button></div>
      </form>
    </Modal>
  )
}

// ------------------------------------------------------------------ Thiết lập nhanh Z-8AI: người dùng chỉ nhập phần bên ngoài
const BAUDS = ['1200', '2400', '4800', '9600', '14400', '19200', '38400', '57600', '115200']
export function QuickZ8Ai({ project, projectName, onClose, onDone }: { project: string; projectName: string; onClose: () => void; onDone: () => Promise<void> }) {
  const [serial, setSerial] = useState('')
  const [chs, setChs] = useState<number[]>([])
  const [port, setPort] = useState('COM4')
  const [baud, setBaud] = useState('38400')
  const [parity, setParity] = useState('None')
  const [stop, setStop] = useState('1')
  const [unit, setUnit] = useState('1')
  const [poll, setPoll] = useState('60')
  const [more, setMore] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [done, setDone] = useState<QuickZ8AiResult | null>(null)
  const toggle = (n: number) => setChs(c => c.includes(n) ? c.filter(x => x !== n) : [...c, n].sort())

  if (done) return (
    <Modal title={tx('Đã thiết lập Z-8AI')} onClose={onClose}>
      <ul className="plain">{done.steps.map(s => <li key={s}>✓ {s}</li>)}</ul>
      <table className="grid small"><thead><tr><th>{tx('Kênh')}</th><th>{tx('Phép đo')}</th><th></th></tr></thead>
        <tbody>{done.channels.map(c => <tr key={c.channel}><td>{c.channel}</td><td className="mono">{c.measurementCode}</td><td className="muted">{c.status}</td></tr>)}</tbody></table>
      <p className="muted small">{tx('Máy thu thập tại trạm tự đăng ký khi chạy – gán ở Cài đặt › Thiết lập › Phát hiện thiết bị.')}</p>
      <div className="actions"><button className="primary" onClick={async () => { onClose(); await onDone() }}>Xong</button></div>
    </Modal>
  )

  return (
    <Modal title={tx('Thêm Seneca Z-8AI – dự án {a}', { a: projectName })} onClose={onClose}>
      <form onSubmit={async e => {
        e.preventDefault(); setError(null); setBusy(true)
        try {
          setDone(await api.quickZ8Ai(project, { serialNumber: serial.trim(), channels: chs, port: port.trim(), baudRate: Number(baud), parity, stopBits: Number(stop),
            unitId: Number(unit), pollSeconds: Number(poll), reason: null }))
        } catch (err) { setError(err) } finally { setBusy(false) }
      }}>
        <label>{tx('Số serial (trên tem thiết bị)')}<input required autoFocus maxLength={64} value={serial} onChange={e => setSerial(e.target.value)} /></label>
        <label>{tx('Kênh có cảm biến')}</label>
        <div className="toolbar">{[1, 2, 3, 4, 5, 6, 7, 8].map(n =>
          <label key={n} className="inline"><input type="checkbox" checked={chs.includes(n)} onChange={() => toggle(n)} /> {n}</label>)}</div>
        <p className="muted small">{tx('Kênh không tích = chưa sử dụng (không báo lỗi).')}</p>
        <div className="grid2">
          <label>{tx('Cổng COM')}<input required value={port} onChange={e => setPort(e.target.value)} /></label>
          <label>{tx('Địa chỉ slave')}<input type="number" min={1} max={247} required value={unit} onChange={e => setUnit(e.target.value)} /></label>
        </div>
        {!more ? <p className="small"><span className="muted">{tx('Truyền thông: {a} baud, 8{b}{c}, đọc mỗi {d} giây.', { a: baud, b: parity[0], c: stop, d: poll })} </span>
          <button type="button" className="small" onClick={() => setMore(true)}>{tx('Đổi')}</button></p>
          : <div className="grid2">
            <label>Baud rate<select value={baud} onChange={e => setBaud(e.target.value)}>{BAUDS.map(b => <option key={b}>{b}</option>)}</select></label>
            <label>Parity<select value={parity} onChange={e => setParity(e.target.value)}>{['None', 'Even', 'Odd'].map(b => <option key={b}>{b}</option>)}</select></label>
            <label>Stop bits<select value={stop} onChange={e => setStop(e.target.value)}><option>1</option><option>2</option></select></label>
            <label>{tx('Chu kỳ đọc (giây)')}<input type="number" min={1} value={poll} onChange={e => setPoll(e.target.value)} /></label>
          </div>}
        <p className="muted small">{tx('Thông số khác mặc định? Dò tại máy trạm:')} <span className="mono">aito-collector quet-rs485 --port {port || 'COMx'}</span></p>
        <ErrorBox error={error} />
        <div className="actions"><button type="button" onClick={onClose}>{tx('Hủy')}</button>
          <button type="submit" className="primary" disabled={busy || chs.length === 0}>{busy ? '…' : tx('Thiết lập')}</button></div>
      </form>
    </Modal>
  )
}
