import { CalSheet, emptySheet, sheetOk, sheetStatus, STATUS_TAG, type SheetState } from './CalSheet'
import { sheetOf } from '../sheets'
import { lazy, Suspense, useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { api, type ConnCheck, type ConnSensor, type TransferLogRow, type TransferRow, type CollectorMachine, type Customer, type Discovery, type GatewayRow, type LibMethod, type LibMethodField, type LibSensorType, type PlanBody, type PlanSensorBody, type Project,
  type ConnDatalogger, type PlanSheetCheck, type SetupDatalogger, type StoredSheetCheck, type SetupLibraryData, type SetupSensor, type TransferLibrary } from '../api'
import { msg, tx, txLang, type MsgRef } from '../lang/tx'
import { ErrorBox, Ico, Modal, NavButton, NumField, type Tip } from '../ui'
import { Where } from '../assist'
import { Icon } from '../icons'
import { ganNgay } from '../ganngay'
import { askConfirm, askText, notify, trashWithUndo } from '../actions'
import { TimezoneSelect } from '../muiGio'
import { INTERVALS, cycleText } from './cycle'
import { soDo } from '../so'
import { leaveTo, navPush, navReplace, readNav, routeOf } from '../nav'
import { PointCameras } from './camera/CameraPanel'

const PickMap = lazy(() => import('../PickMap').then(m => ({ default: m.PickMap })))

/**
 * Cài đặt › Dự án (QĐ chủ dự án 26/11/2026): MỘT luồng cho mọi thiết lập – Dự án → Datalogger → Truyền tin → Cảm biến → Xem lại & Lưu.
 * Chỉ hỏi thứ thực sự cần; hệ số, zero, ngưỡng, serial cảm biến, tọa độ không bắt buộc (bổ sung lúc nào cũng được bằng cách mở lại dự án).
 * Một lần Lưu = một giao dịch ở máy chủ. Trạm không còn trên giao diện (máy chủ tự gắn). Mật khẩu luôn hiện cho AITOGY.
 */
export function ProjectSetup() {
  const [projects, setProjects] = useState<Project[] | null>(null)
  const [customers, setCustomers] = useState<Customer[]>([])
  // false = danh sách, null = dự án mới, id = sửa. Nằm trên đường dẫn (#/cai-dat?da=<id|moi>) → nút Quay lại / Back về danh sách (Sửa lỗi đợt 1, 27/11/2026)
  const readOpen = (): string | null | false => { const da = readNav('cai-dat')?.da; return !da ? false : da === 'moi' ? null : da }
  const [open, setOpenState] = useState(readOpen)
  useEffect(() => {
    const on = () => setOpenState(readOpen())
    window.addEventListener('hashchange', on)
    return () => window.removeEventListener('hashchange', on)
  }, [])
  const setOpen = (v: string | null) => { setOpenState(v); navPush(routeOf('cai-dat', { da: v ?? 'moi' })) }
  const [error, setError] = useState<unknown>(null)
  const load = useCallback(async () => {
    try { const [p, c] = await Promise.all([api.projects(), api.customers()]); setProjects(p); setCustomers(c); setError(null) } catch (e) { setError(e) }
  }, [])
  useEffect(() => { void load() }, [load])
  useEffect(() => { if (open === false) void load() }, [open]) // eslint-disable-line react-hooks/exhaustive-deps -- về danh sách (kể cả bằng Back) → tải lại
  if (open !== false) return <Wizard projectId={open} customers={customers} onClose={async () => { leaveTo('cai-dat') }}
    onSaved={async id => { await load(); setOpenState(id); navReplace(routeOf('cai-dat', { da: id })) }} />
  const cust = new Map(customers.map(c => [c.customerId, c.name]))
  return <section className="card">
    <div className="toolbar"><h3 className="grow">{tx('Dự án')}</h3><button type="button" className="primary" onClick={() => setOpen(null)}>{tx('+ Tạo dự án')}</button></div>
    <ErrorBox error={error} />
    {projects?.length === 0 && <p className="muted">{tx('Chưa có dự án. Bấm "+ Tạo dự án" và làm theo từng bước.')}</p>}
    {projects && projects.length > 0 && <table className="grid">
      <thead><tr><th>{tx('Dự án')}</th><th>{tx('Khách hàng')}</th><th>{tx('Tần suất quan trắc')}</th><th></th></tr></thead>
      <tbody>{projects.map(p => <tr key={p.projectId} className="link" onClick={() => setOpen(p.projectId)}>
        <td><b>{p.name}</b> <span className="muted mono small">{p.code}</span>{p.address && <div className="muted small">{p.address}</div>}</td>
        <td>{cust.get(p.customerId) ?? ''}</td>
        <td>{p.measureIntervalSeconds ? cycleText(p.measureIntervalSeconds) : <span className="muted">{tx('Chưa đặt')}</span>}</td>
        <td className="actions" onClick={e => e.stopPropagation()}>
          <button type="button" className="small danger" onClick={async () => { try { await trashWithUndo('PROJECT', p.projectId, `${p.code} – ${p.name}`, load, p.code) } catch (e) { setError(e) } }}>{tx('Xóa')}</button>
        </td></tr>)}</tbody></table>}
  </section>
}

// ======================================================================= trạng thái của trình hướng dẫn
const ACE = 'ACE_ADL200A_R01'
const Z8 = 'SENECA_Z8AI_R02'
/** Datalogger USR-M300 đọc được qua RS-485 (Node-RED – QĐ 26/11/2026). */
const VIA_M300 = [ACE, Z8]
const NIL = '00000000-0000-0000-0000-000000000000'
/** Thiết bị tự gửi qua mạng TCP tới máy thu thập (B2): cổng nhận mặc định + múi giờ đồng hồ mặc định (Geositer: giờ Bắc Kinh UTC+8 cố định). */
const PUSH: Record<string, { port: number; tz: string }> = { GEOSITER_VWRTU_R03: { port: 5020, tz: 'Asia/Shanghai' }, HUASI_DCT20S_R02: { port: 5021, tz: '' } }
export const OTHER = 'OTHER'
/** Tiền tố tên gợi ý theo loại cảm biến. */
export const PREFIX: Record<string, string> = { VW_PIEZOMETER: 'PZ-', VW_EARTH_PRESSURE: 'EP-', VW_STRAIN: 'SG-', VW_CRACKMETER: 'JM-', VW_SETTLEMENT: 'SC-', VW_SETTLEMENT_REF: 'SC-',
  VW_LOAD_CELL: 'LC-', VW_REBAR: 'RB-', VW_TILTMETER: 'TM-', VW_INCLINOMETER: 'IPI-', VW_TEMPERATURE: 'TE-', MA_WATER_LEVEL: 'WL-', VW_EXTENSOMETER: 'EX-' }
/** ETHERNET: Z-8AI qua bộ chuyển Z-KEY (Modbus TCP) – máy thu thập đọc qua mạng (26/11/2026). */
type ConnKind = 'USR_M300' | 'USR_M100' | 'COLLECTOR' | 'ETHERNET'
/** Nối qua gateway USR (M300 Node-RED hoặc M100 – máy chủ hỏi qua MQTT, khôi phục 15/12/2026). */
const isGw = (k: ConnKind) => k === 'USR_M300' || k === 'USR_M100'
const M100 = 'USR-M100'
/** locked: đang nối qua gateway WECON (gác lại 26/11) – luồng này giữ nguyên kết nối, không sửa. */
interface WConn { kind: ConnKind; gatewayKey: string; port: string; slaveId: string; baud: string; parity: string; stopBits: string; machineId: string; locked?: string
  listenPort: string; clockTz: string; host: string; tcpPort: string }
export interface WSig { code: string; label: string; role: string; kind: string; channel: string; coef: Record<string, string>; r0: string; t0: string; dir: string; y: string; o: string; r: string
  /** Tờ phiếu + bảng Check (29/11/2026). */
  chk?: SheetState }
export interface WSensor { key: string; pointId: string | null; name: string; serial: string; brand: string; model: string; type: string; quantity: string; unit: string; method: string
  lo: string; hi: string; lat: string; lon: string; elev: string; tp: string; sigs: WSig[]; value?: string; reason?: string | null
  /** Đại lượng quan trắc theo bảng thuật ngữ (tn.docx 04/12/2026) – '' = chưa chọn. */
  term: string }
export interface WLogger { key: string; dataloggerId: string | null; profileCode: string; serial: string; conn: WConn; channels: { code: string; kind: string; channelId?: string }[]; sensors: WSensor[] }
export interface WGateway { key: string; gatewayId: string | null; name: string; model: string; row?: GatewayRow }
export interface WTransfer { protocol: string; agency: string; format: string; provinceCode: string; facilityCode: string; stationCode: string; host: string; port: string; remotePath: string
  url: string; authMode: string; username: string; secret: string; emailTo: string; separator: string }
export interface WProject { projectId: string | null; customerId: string; newCustomer: string; name: string; code: string; timezone: string; description: string; address: string
  lat: string; lon: string; interval: number; effectiveFrom: string }

let seq = 0
const key = () => `k${++seq}`
const s2 = (v: number | null | undefined) => v == null ? '' : String(v)
/** Số kiểu Việt Nam (dấu phẩy thập phân); ô trống = null. */
const num = (s: string): number | null => { const t = s.trim().replace(',', '.'); if (!t) return null; const v = Number(t); return Number.isFinite(v) ? v : NaN }
const chNum = (c: string) => { const n = Number(c); return Number.isFinite(n) ? n : 9999 }
const nextName = (s: string) => s.replace(/(\d+)(?!.*\d)/, d => String(Number(d) + 1).padStart(d.length, '0'))
/** Tín hiệu cắm được vào kênh – khớp máy chủ (SignalKinds.Fits): ADL-200A đọc thêm điện áp ở cổng C/D (cách B, 26/11/2026). */
const fits = (sig: string, ch: string, profile: string) => ((sig === 'VW' || sig === 'TH') && ch === 'VW') || ((sig === 'MA' || sig === 'V') && ch === 'AI')
  || (sig === 'V' && ch === 'VW' && profile === ACE)
const emptyTransfer: WTransfer = { protocol: '', agency: '', format: '', provinceCode: '', facilityCode: '', stationCode: '', host: '', port: '', remotePath: '', url: '', authMode: 'NONE',
  username: '', secret: '', emailTo: '', separator: 'TAB' }
const defaultConn = (profile: string): WConn => ({ kind: profile === ACE ? 'USR_M100' : 'COLLECTOR', gatewayKey: '', port: '', slaveId: '1', baud: '38400', parity: 'NONE', stopBits: '1', machineId: '',
  listenPort: PUSH[profile] ? String(PUSH[profile].port) : '', clockTz: PUSH[profile]?.tz ?? '', host: '', tcpPort: '502' })

// ---- Hãng → Model → Công thức (thư viện)
export const modelOf = (lib: SetupLibraryData, brand: string, model: string) => lib.brands.find(b => b.code === brand)?.models.find(m => m.code === model)
export function typesFor(lib: SetupLibraryData, brand: string, model: string, allowed: LibSensorType[]): LibSensorType[] {
  if (brand === OTHER || !brand) return allowed
  const m = modelOf(lib, brand, model)
  return m ? allowed.filter(t => m.sensorTypes.includes(t.code)) : []
}
export function methodsFor(lib: SetupLibraryData, brand: string, model: string, t: LibSensorType): LibMethod[] {
  if (brand === OTHER || !brand) return t.methods.filter(m => !m.brand)
  const md = modelOf(lib, brand, model)
  return md ? md.methods.map(c => t.methods.find(m => m.code === c)).filter((m): m is LibMethod => !!m) : []
}
export function fieldsOf(t: LibSensorType, quantity: string, method: LibMethod): LibMethodField[] {
  const q = t.quantities.find(x => x.code === quantity)
  return [...method.fields, ...(q?.extraFields && !(q.nativeMethods ?? []).includes(method.code) ? q.extraFields : [])]
}
/** Loại cảm biến lắp được vào datalogger (theo loại kênh của nó). */
export const typesForLogger = (lib: SetupLibraryData, l: WLogger) => lib.sensorTypes.filter(t => t.signals.every(s => l.channels.some(c => fits(s.kind, c.kind, l.profileCode))))
/** Suy hãng/model từ loại + công thức (cảm biến đang có). */
function brandOf(lib: SetupLibraryData, type: string, method: string): { brand: string; model: string } {
  for (const b of lib.brands) for (const m of b.models) if (m.sensorTypes.includes(type) && m.methods.includes(method)) return { brand: b.code, model: m.code }
  return { brand: OTHER, model: '' }
}

export function newSensor(lib: SetupLibraryData, l: WLogger, brand: string, model: string, typeCode: string, name: string, channels: string[]): WSensor | null {
  const allowed = typesForLogger(lib, l)
  const t = allowed.find(x => x.code === typeCode) ?? typesFor(lib, brand, model, allowed)[0]
  if (!t) return null
  const q = t.quantities[0]
  const md = modelOf(lib, brand, model)
  const ms = methodsFor(lib, brand, model, t)
  return {
    key: key(), pointId: null, name, serial: '', brand, model, type: t.code, quantity: q.code, unit: md && q.units.includes(md.defaultUnit) ? md.defaultUnit : q.units[0],
    method: (ms[0] ?? t.methods[0]).code, lo: s2(q.ranges[0]?.[0]), hi: s2(q.ranges[0]?.[1]), lat: '', lon: '', elev: '', tp: '', term: t.defaultTerm ?? '',
    sigs: t.signals.map((s, i) => ({ code: s.code, label: s.labelVi, role: s.role ?? '', kind: s.kind, channel: channels[i] ?? '', coef: {}, r0: '', t0: '', dir: '>', y: '', o: '', r: '' })),
  }
}

function fromExisting(lib: SetupLibraryData, s: SetupSensor, tp: string): WSensor {
  const t = lib.sensorTypes.find(x => x.code === s.type)
  const b = brandOf(lib, s.type, s.method)
  return {
    key: key(), pointId: s.pointId, name: s.name, serial: s.serial.startsWith('CHUA-CO-') ? '' : s.serial, ...b, type: s.type, quantity: s.quantity, unit: s.unit, method: s.method,
    lo: s2(s.rangeMin), hi: s2(s.rangeMax), lat: s2(s.lat), lon: s2(s.lon), elev: s2(s.elevation), tp, term: s.quantityTerm ?? '',
    value: s.signals[0]?.value != null ? `${soDo(s.signals[0].value, s.signals[0].unit)} ${s.signals[0].unit}` : undefined, reason: s.signals[0]?.value == null ? s.signals[0]?.reason : null,
    sigs: s.signals.map(g => {
      const sd = t?.signals.find(x => x.code === g.code)
      return { code: g.code, label: g.label, role: sd?.role ?? '', kind: sd?.kind ?? 'VW', channel: g.channelCode, coef: Object.fromEntries(Object.entries(g.coefficients).map(([k, v]) => [k, String(v)])),
        r0: s2(g.zeroR0), t0: s2(g.zeroT0), dir: g.direction ?? '>', y: s2(g.yellow), o: s2(g.orange), r: s2(g.red) }
    }),
  }
}

/** Gắn bảng Check đã lưu (lần gần nhất của từng tín hiệu) vào cảm biến đang có. */
function withChecks(s: WSensor, checks: StoredSheetCheck[]): WSensor {
  return { ...s, sigs: s.sigs.map(g => {
    const c = checks.find(x => x.pointId === s.pointId && x.signalCode === g.code)
    if (!c) return g
    const unit = (['HZ', 'DIGIT', 'PERIOD'].includes(c.readingUnit) ? c.readingUnit : 'DIGIT') as SheetState['unit']
    const so = Object.fromEntries(Object.entries(c.coefficients).filter(([k]) => !(k in g.coef)).map(([k, v]) => [k, String(v)]))
    return { ...g, chk: { unit, basis: c.basis === 'APPLIED' ? 'APPLIED' : 'CALCULATED', zero: c.factoryZero != null ? String(c.factoryZero) : '',
      rows: c.rows.length ? c.rows.map(x => ({ e: String(x.expected), r: String(x.reading) })) : [{ e: '', r: '' }, { e: '', r: '' }],
      skipOn: !!c.skipReason, skip: c.skipReason ?? '', sheetOnly: so, stored: { verdict: c.verdict, at: c.at } } }
  }) }
}

/** Cảm biến chưa đủ hệ số / zero → hiện "Chờ hệ số" (vẫn thu số gốc, chưa tính kỹ thuật). */
function waiting(lib: SetupLibraryData, s: WSensor): boolean {
  const t = lib.sensorTypes.find(x => x.code === s.type); if (!t) return false
  const m = t.methods.find(x => x.code === s.method); if (!m) return false
  const f = fieldsOf(t, s.quantity, m)
  return s.sigs.some(g => g.role !== 'AUX' && (f.some(x => x.required && !(g.coef[x.name] ?? '').trim()) || (m.requiresZero && !g.r0.trim())))
}


/** Trạng thái thiết lập đang chạy của một dự án (dùng chung: trình thiết lập + Cài đặt › Cảm biến & kênh, GD-v3 5.2). */
export interface PlanState { p: WProject; tr: WTransfer; gws: WGateway[]; loggers: WLogger[]; setup: SetupDatalogger[]; gwRows: GatewayRow[] }
export async function loadPlanState(projectId: string, lib: SetupLibraryData, ms: CollectorMachine[]): Promise<PlanState> {
  const [projects, setup, gwRows, transfers, checks] = await Promise.all([api.projects(), api.setup(projectId), api.gateways(projectId), api.transfers(projectId),
    api.calibrationChecks(projectId).catch(() => [] as StoredSheetCheck[])])
  const pr = projects.find(x => x.projectId === projectId)
  const p: WProject = pr ? { projectId, customerId: pr.customerId, newCustomer: '', name: pr.name, code: pr.code, timezone: pr.timezone, description: pr.description ?? '', address: pr.address ?? '',
    lat: s2(pr.latitude), lon: s2(pr.longitude), effectiveFrom: '', interval: pr.measureIntervalSeconds ?? Math.max(...setup.map(x => Number(x.connection?.pollSeconds ?? 0)), 300) }
    : { projectId, customerId: '', newCustomer: '', name: '', code: '', timezone: 'Asia/Ho_Chi_Minh', description: '', address: '', lat: '', lon: '', interval: 3600, effectiveFrom: '' }
  const m300 = gwRows.filter(g => g.model === 'USR-M300' || g.model === M100).map((g): WGateway => ({ key: key(), gatewayId: g.gatewayId, name: g.name, model: g.model, row: g }))
  const dest = transfers[0]
  const tpOf = new Map((dest?.enabled ? dest.items : []).map(i => [i.sensor, i.parameterCode]))
  const tr: WTransfer = !dest?.enabled ? emptyTransfer : { protocol: dest.protocol, agency: dest.agency, format: dest.format, provinceCode: dest.provinceCode, facilityCode: dest.facilityCode,
    stationCode: dest.items[0]?.stationCode ?? '', host: dest.host ?? '', port: s2(dest.port), remotePath: dest.remotePath ?? '', url: dest.url ?? '', authMode: dest.authMode ?? 'NONE',
    username: dest.username ?? '', secret: dest.secret ?? '', emailTo: dest.emailTo ?? '', separator: dest.separator }
  const loggers = setup.map((x: SetupDatalogger): WLogger => {
    const c = x.connection ?? {}
    const gw = m300.find(g => g.gatewayId === c.gatewayId)
    const wecon = !gw && c.via === 'WECON' ? gwRows.find(g => g.gatewayId === c.gatewayId) : undefined
    const conn: WConn = wecon ? { ...defaultConn(x.profileCode ?? ''), locked: `WECON ${wecon.code} · ${String(c.port ?? '')}` } : PUSH[x.profileCode ?? '']
      ? { ...defaultConn(x.profileCode ?? ''), listenPort: c.listenPort != null ? String(c.listenPort) : String(PUSH[x.profileCode ?? ''].port), clockTz: x.clockTimezone ?? '' }
      : c.via === 'COLLECTOR' && c.host ? { ...defaultConn(''), kind: 'ETHERNET', host: String(c.host), tcpPort: String(c.tcpPort ?? 502), slaveId: String(c.unitId ?? 1) }
      : c.via === 'COLLECTOR'
      ? { ...defaultConn(''), port: String(c.port ?? ''), slaveId: String(c.unitId ?? 1), baud: String(c.baudRate ?? 38400),
        parity: String(c.parity ?? 'None').toUpperCase(), stopBits: String(c.stopBits ?? 1) } : gw ? { ...defaultConn(ACE), kind: gw.model === M100 ? 'USR_M100' : 'USR_M300', gatewayKey: gw.key, port: String(c.port ?? 'COM1'), slaveId: String(c.slaveId ?? 1), baud: String(c.baudRate ?? 38400) }
      : { ...defaultConn(x.profileCode ?? ''), port: String(c.port ?? ''), slaveId: String(c.unitId ?? 1), baud: String(c.baudRate ?? 38400),
        parity: String(c.parity ?? 'None').toUpperCase(), stopBits: String(c.stopBits ?? 1) }
    // datalogger đã lưu: hiện đúng máy thu thập đang gán (theo danh tính trong cấu hình kết nối)
    const sid = typeof c.sourceIdentityId === 'string' ? c.sourceIdentityId : ''
    const owner = sid && !conn.locked && !isGw(conn.kind) ? ms.find(m => m.identities?.includes(sid)) : undefined
    if (owner) conn.machineId = owner.machineId
    return { key: key(), dataloggerId: x.dataloggerId, profileCode: x.profileCode ?? '', serial: x.serial?.startsWith('CHUA-CO-') ? '' : x.serial, conn, // mã tạm = chưa có serial (BUG-2)
      channels: x.channels.filter(ch => !ch.legacy).map(ch => ({ code: ch.code, kind: ch.kind ?? '', channelId: ch.channelId })).sort((a, b) => chNum(a.code) - chNum(b.code)),
      sensors: x.sensors.map(s => withChecks(fromExisting(lib, s, tpOf.get(s.name) ?? ''), checks)) }
  })
  return { p, tr, gws: m300, loggers, setup, gwRows }
}


/** Bản thiết lập gửi máy chủ (Lưu / Lưu và gửi duyệt) – dùng chung trình thiết lập và Cảm biến & kênh (GD-v3 5.2). */
export function planBodyOf(lib: SetupLibraryData, p: WProject, tr: WTransfer, gws: WGateway[], loggers: WLogger[]): PlanBody {
  const transferOn = tr.protocol !== ''
  return {
    project: { projectId: p.projectId, customerId: p.customerId === 'NEW' ? null : p.customerId || null, newCustomerName: p.customerId === 'NEW' ? p.newCustomer.trim() : null,
      name: p.name.trim(), code: p.code.trim() || null, timezone: p.timezone, description: p.description.trim() || null, address: p.address.trim() || null,
      latitude: num(p.lat), longitude: num(p.lon), measureIntervalSeconds: p.interval,
      effectiveFrom: !p.projectId && p.effectiveFrom ? new Date(p.effectiveFrom + 'T00:00:00').toISOString() : null },
    transfer: transferOn ? { agency: tr.agency.trim(), protocol: tr.protocol, format: tr.format, provinceCode: tr.provinceCode.trim(), facilityCode: tr.facilityCode.trim(),
      stationCode: tr.stationCode.trim(), host: tr.host.trim() || null, port: num(tr.port), remotePath: tr.remotePath.trim() || null, url: tr.url.trim() || null, authMode: tr.authMode,
      username: tr.username.trim() || null, secret: tr.secret || null, emailTo: tr.emailTo.trim() || null, separator: tr.separator } : null,
    gateways: gws.map(g => ({ key: g.key, gatewayId: g.gatewayId, name: g.name.trim(), model: g.model })),
    dataloggers: loggers.map(l => ({
      dataloggerId: l.dataloggerId, profileCode: l.profileCode, serial: l.serial.trim(),
      connection: l.conn.locked ? null : isGw(l.conn.kind) ? (l.conn.gatewayKey ? { kind: l.conn.kind === 'USR_M100' ? 'USR_M100' : 'USR_M300', gatewayKey: l.conn.gatewayKey, port: l.conn.port, slaveId: num(l.conn.slaveId), baudRate: num(l.conn.baud),
        parity: l.conn.parity, stopBits: num(l.conn.stopBits), machineId: null } : null)
        : l.conn.kind === 'ETHERNET' ? { kind: 'COLLECTOR', gatewayKey: null, port: null, slaveId: num(l.conn.slaveId), baudRate: null, parity: null, stopBits: null,
          machineId: l.conn.machineId || null, host: l.conn.host.trim() || null, tcpPort: num(l.conn.tcpPort) }
        : PUSH[l.profileCode] ? { kind: 'COLLECTOR', gatewayKey: null, port: null, slaveId: null, baudRate: null, parity: null, stopBits: null, machineId: l.conn.machineId || null,
          listenPort: num(l.conn.listenPort), clockTimezone: l.conn.clockTz }
        : { kind: 'COLLECTOR', gatewayKey: null, port: l.conn.port.trim() || null, slaveId: num(l.conn.slaveId), baudRate: num(l.conn.baud), parity: l.conn.parity,
          stopBits: num(l.conn.stopBits), machineId: l.conn.machineId || null },
      sensors: l.sensors.map(s => sensorBody(lib, s)),
    })),
  }
}

// ======================================================================= trình hướng dẫn
const STEPS = [msg('Dự án'), msg('Datalogger'), msg('Truyền tin'), msg('Cảm biến'), msg('Xem lại & Lưu')]

function Wizard({ projectId, customers, onClose, onSaved }: { projectId: string | null; customers: Customer[]; onClose: () => Promise<void>; onSaved: (id: string) => Promise<void> }) {
  const [lib, setLib] = useState<SetupLibraryData | null>(null)
  const [tlib, setTlib] = useState<TransferLibrary | null>(null)
  const [step, setStep] = useState(0)
  const [p, setP] = useState<WProject>({ projectId, customerId: customers[0]?.customerId ?? '', newCustomer: '', name: '', code: '', timezone: 'Asia/Ho_Chi_Minh', description: '',
    address: '', lat: '', lon: '', interval: 3600, effectiveFrom: '' })
  const [tr, setTr] = useState<WTransfer>(emptyTransfer)
  const [gws, setGws] = useState<WGateway[]>([])
  const [loggers, setLoggers] = useState<WLogger[]>([])
  const [disc, setDisc] = useState<Discovery[]>([])
  const [machines, setMachines] = useState<CollectorMachine[]>([])
  const [ready, setReady] = useState(projectId === null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)
  // Kiểm tra kết nối (chủ dự án 27/11/2026): dự án đã lưu → hỏi máy chủ mỗi 10 giây, bấm Lưu → hỏi lại ngay
  const [conn, setConn] = useState<ConnCheck | null>(null)
  const [connTick, setConnTick] = useState(0)
  useEffect(() => {
    if (!projectId) { setConn(null); return }
    let stop = false
    const run = () => api.setupConnection(projectId).then(c => { if (!stop) setConn(c) }, () => { /* tạm lỗi mạng: giữ kết quả trước */ })
    void run()
    const t = window.setInterval(() => { if (document.visibilityState === 'visible') void run() }, 10000)
    return () => { stop = true; window.clearInterval(t) }
  }, [projectId, connTick])

  const load = useCallback(async () => {
    try {
      const [l, t] = await Promise.all([api.setupLibrary(), api.transferLibrary()])
      setLib(l); setTlib(t)
      const ms = await api.collectorMachines(projectId ?? NIL).catch(() => [] as CollectorMachine[])
      setMachines(ms)
      if (!projectId) { setReady(true); return }
      const [st, d] = await Promise.all([loadPlanState(projectId, l, ms), api.discoveries(projectId).catch(() => [] as Discovery[])])
      setP(st.p); setGws(st.gws); setTr(st.tr); setLoggers(st.loggers)
      const m300 = st.gws
      setDisc(d)
      // GD-6 (5.1) «Gán ngay» từ trang Kết nối: gateway|cổng|ID|serial → mở bước Datalogger, chọn hoặc thêm đúng datalogger
      const gan = readNav('cai-dat')?.gan
      if (gan) {
        const [gwId, port, id, sn] = gan.split('|')
        const gw = m300.find(g => g.gatewayId === gwId)
        const ace = l.dataloggerTypes.find(t => t.profileCode === ACE)
        setLoggers(cur => {
          const r = ganNgay(cur.map(x => ({ gatewayKey: x.conn.gatewayKey, port: x.conn.port, slaveId: x.conn.slaveId, serial: x.serial })), gw?.key ?? '', port, Number(id), sn || null)
          if (r.kind !== 'new' || !gw || !ace) return cur
          return [...cur, { key: key(), dataloggerId: null, profileCode: ACE, serial: sn ?? '', sensors: [],
            conn: { ...defaultConn(ACE), kind: gw.model === M100 ? 'USR_M100' : 'USR_M300', gatewayKey: gw.key, port, slaveId: id },
            channels: Array.from({ length: ace.defaultChannels }, (_, j) => ({ code: String(j + 1), kind: ace.channelKind })) }]
        })
        setStep(1)
        navReplace(routeOf('cai-dat', { da: projectId }))
      }
      setReady(true)
    } catch (e) { setError(e) }
  }, [projectId])
  useEffect(() => { void load() }, [load])

  const hasAce = loggers.some(l => l.profileCode === ACE)
  const intervals = INTERVALS.filter(s => !hasAce || s >= 300)
  const transferOn = tr.protocol !== ''

  const [pendingTick, setPendingTick] = useState(0)
  const save = async (stay = false, submit = false) => {
    setBusy(true); setError(null)
    try {
      const body = planBodyOf(lib!, p, tr, gws, loggers)
      if (submit) { // GD-4 (5.2): «Lưu và gửi duyệt» – chưa áp vào dự án
        await api.submitPlan(body); notify(tx('Đã gửi duyệt – thiết lập ở trạng thái «Chờ duyệt», chưa áp vào dự án.')); setPendingTick(t => t + 1); return
      }
      const r = await api.projectPlan(body)
      notify(tx('Đã lưu dự án {a}.', { a: p.name.trim() }))
      if (r.mqttNotes.length > 0) setError(new Error(r.mqttNotes.join(' · ')))
      await onSaved(r.projectId)
      setConnTick(t => t + 1)
      if (!stay) setStep(STEPS.length - 1) // sang "Xem lại & Lưu" – nơi có khung Kiểm tra kết nối
    } catch (e) { setError(e) } finally { setBusy(false) }
  }

  if (!lib || !tlib || !ready) return <section className="card"><ErrorBox error={error} /><p className="muted">…</p></section>
  const props = { lib, p, setP, tr, setTr, tlib, gws, setGws, loggers, setLoggers, disc, machines, projectId, setError, intervals, transferOn, reload: load, conn,
    saveStay: async () => { await save(true) }, busy }
  return <section className="card wizard">
    <div className="wizard-head"><Ico name="project" size={20} /><h3>{projectId ? tx('Dự án {a}', { a: p.name }) : tx('Tạo dự án mới')}</h3>
      <NavButton kind="close" onClick={() => void onClose()}>{tx('Đóng')}</NavButton></div>
    <ol className="steps">{STEPS.map((s, i) => <li key={s.vi} className={i === step ? 'on' : i < step ? 'done' : ''}>
      <button type="button" onClick={() => setStep(i)} aria-current={i === step ? 'step' : undefined}><span className="n">{i < step ? "✓" : i + 1}</span><span className="lbl">{tx(s)}</span></button></li>)}</ol>
    <Where path={[tx('Thiết lập dự án'), p.name || tx('Dự án mới'), `${tx('Bước')} ${step + 1}/${STEPS.length} · ${tx(STEPS[step])}`]}
      tips={wizardTips(step, p, loggers, lib, !!projectId)} />
    {step === 0 && <StepProject {...props} customers={customers} />}
    {step === 1 && <StepLoggers {...props} />}
    {step === 2 && <StepTransport {...props} />}
    {step === 3 && <StepSensors {...props} />}
    {step === 4 && <StepReview {...props} customers={customers} />}
    {projectId && <PendingSetup key={pendingTick} projectId={projectId} onApplied={async () => { await load(); setConnTick(t => t + 1) }} />}
    <ErrorBox error={error} />
    <div className="wizard-foot">
      {step > 0 ? <NavButton kind="back" onClick={() => setStep(step - 1)}>{tx('Quay lại')}</NavButton> : <span className="btn-nav-gap" />}
      <span className="grow wizard-count">{tx('Bước')} {step + 1}/{STEPS.length}</span>
      {(step === STEPS.length - 1 || projectId) && <button type="button" className={step === STEPS.length - 1 ? 'primary' : ''} disabled={busy} onClick={() => void save()}>{busy ? tx('Đang lưu…') : tx('Lưu')}</button>}
      {projectId && <button type="button" disabled={busy} title={tx('Thay đổi chỉ có hiệu lực khi một quản trị khác duyệt')} onClick={() => void save(false, true)}><Icon name="Send" />{tx('Lưu và gửi duyệt')}</button>}
      {step < STEPS.length - 1 && <NavButton kind="next" onClick={() => setStep(step + 1)}>{tx('Tiếp')}</NavButton>}
    </div>
  </section>
}

const SETUP_STATUS: Record<string, [string, MsgRef]> = { PENDING: ['warn', msg('Chờ duyệt')], APPROVED: ['ok', msg('Đã duyệt')], REJECTED: ['err', msg('Bị trả lại')] }

/** GD-4 (hồ sơ giao diện v3 – 5.2): bản thiết lập «Chờ duyệt» – quản trị khác người lập Duyệt (áp đúng bản đã gửi) / Trả lại (bắt buộc lý do); người gửi Hủy được. */
function PendingSetup({ projectId, onApplied }: { projectId: string; onApplied: () => Promise<void> }) {
  const [rows, setRows] = useState<import('../api').SetupChange[]>([])
  const [error, setError] = useState<unknown>(null)
  const [busy, setBusy] = useState(false)
  const load = useCallback(async () => { try { setRows(await api.setupChanges(projectId)) } catch (e) { setError(e) } }, [projectId])
  useEffect(() => { void load() }, [load])
  const act = async (f: () => Promise<unknown>, ok: string, applied = false) => {
    setBusy(true); setError(null)
    try { await f(); notify(ok); await load(); if (applied) await onApplied() } catch (e) { setError(e) } finally { setBusy(false) }
  }
  const recent = rows.filter((r, i) => r.status === 'PENDING' || i < 3)
  if (recent.length === 0) return error ? <ErrorBox error={error} /> : null
  const fmt = (s: string | null) => s ? new Date(s).toLocaleString() : ''
  return <div className={'alert ' + (rows.some(r => r.status === 'PENDING') ? 'warn' : '')}>
    <b>{tx('Thiết lập chờ duyệt')}</b>
    <table className="grid small"><tbody>{recent.map(r => { const st = SETUP_STATUS[r.status] ?? ['', msg('Chờ duyệt')]
      return <tr key={r.changeId}>
        <td><span className={'tag ' + st[0]}>{tx(st[1])}</span></td><td>{r.summary}</td>
        <td>{tx('Gửi: {a}', { a: `${r.createdByName ?? '—'} · ${fmt(r.createdAt)}` })}{r.decidedByName && <div className="muted small">{tx('Quyết định: {a}', { a: `${r.decidedByName} · ${fmt(r.decidedAt)}` })}</div>}
          {r.rejectReason && <div className="muted small">{tx('Lý do: {a}', { a: r.rejectReason })}</div>}</td>
        <td className="nowrap">{r.status === 'PENDING' && <>
          {r.canApprove && <button className="small primary" disabled={busy} onClick={() => void act(() => api.approveSetupChange(r.changeId), tx('Đã duyệt – thiết lập đã áp vào dự án.'), true)}>{tx('Duyệt')}</button>}
          <button className="small" disabled={busy} onClick={async () => { const why = await askText(tx('Lý do trả lại'), { okLabel: tx('Trả lại') }); if (why?.trim()) await act(() => api.rejectSetupChange(r.changeId, why.trim()), tx('Đã trả lại bản nháp.')) }}>{tx('Trả lại')}</button>
          {!r.canApprove && <button className="small" disabled={busy} onClick={() => void act(() => api.withdrawSetupChange(r.changeId), tx('Đã hủy bản chờ duyệt.'))}>{tx('Hủy gửi')}</button>}</>}</td>
      </tr> })}</tbody></table>
    {rows.some(r => r.status === 'PENDING' && !r.canApprove) && <p className="muted small">{tx('Người duyệt phải khác người lập. Trong lúc chờ duyệt không lưu thẳng được thay đổi khác.')}</p>}
    <ErrorBox error={error} />
  </div>
}

/** Trợ lý của trình thiết lập: việc còn thiếu ở bước đang đứng, tính từ dữ liệu đang nhập (chủ dự án 29/11/2026). */
function wizardTips(step: number, p: WProject, loggers: WLogger[], lib: SetupLibraryData, saved: boolean): Tip[] {
  const out: Tip[] = []
  const sensors = loggers.flatMap(l => l.sensors)
  if (step === 0) {
    if (!p.name.trim()) out.push({ kind: 'todo', text: tx('Nhập tên dự án.') })
    if (p.customerId === 'NEW' && !p.newCustomer.trim()) out.push({ kind: 'todo', text: tx('Nhập tên khách hàng mới.') })
    if (!p.lat.trim() || !p.lon.trim()) out.push({ kind: 'info', text: tx('Chưa có tọa độ dự án – bấm lên bản đồ để chọn vị trí.') })
  } else if (step === 1) {
    if (loggers.length === 0) out.push({ kind: 'todo', text: tx('Bấm vào thẻ datalogger để thêm vào dự án.') })
    const noSerial = loggers.filter(l => !l.serial.trim()).length
    if (noSerial) out.push({ kind: 'info', text: tx('{a} datalogger chưa có serial – vẫn lưu được, bổ sung sau (ghi trên tem thiết bị).', { a: noSerial }) })
  } else if (step === 2) {
    const todo = loggers.filter(l => !l.conn.locked && !connReady(l)).map(l => `${loggerShort(lib, l.profileCode)}${l.serial ? ' ' + l.serial : ''}`)
    if (todo.length) out.push({ kind: 'todo', text: tx('Cài phương pháp truyền dữ liệu cho: {a}.', { a: todo.join(', ') }) })
  } else if (step === 3) {
    const empty = loggers.filter(l => l.sensors.length === 0)
    if (empty.length) out.push({ kind: 'todo', text: tx('Gắn cảm biến cho: {a}.', { a: empty.map(l => l.serial || l.profileCode).join(', ') }) })
    const wait = sensors.filter(s => waiting(lib, s)).map(s => s.name)
    if (wait.length) out.push({ kind: 'todo', text: tx('Bổ sung hệ số / số đọc ban đầu: {a} (bấm tên cảm biến để mở).', { a: wait.slice(0, 8).join(', ') + (wait.length > 8 ? '…' : '') }) })
  } else {
    out.push({ kind: saved ? 'info' : 'todo', text: saved ? tx('Sửa xong ở bước nào cũng bấm Lưu; khung Kiểm tra kết nối cập nhật mỗi 10 giây.') : tx('Kiểm tra lại rồi bấm Lưu để tạo dự án.') })
  }
  if (out.length === 0) out.push({ kind: 'ok', text: step < STEPS.length - 1 ? tx('Bước này đã đủ – bấm "Tiếp".') : tx('Đã đủ thông tin.') })
  return out
}

export function sensorBody(lib: SetupLibraryData, s: WSensor): PlanSensorBody {
  const t = lib.sensorTypes.find(x => x.code === s.type)!
  const m = t.methods.find(x => x.code === s.method) ?? t.methods[0]
  const f = fieldsOf(t, s.quantity, m)
  return {
    pointId: s.pointId, name: s.name.trim(), serial: s.serial.trim() || null, sensorType: s.type, quantity: s.quantity, unit: s.unit, method: s.method,
    rangeMin: num(s.lo), rangeMax: num(s.hi), lat: num(s.lat), lon: num(s.lon), elevation: num(s.elev), transferParameter: s.tp.trim() || null, quantityTerm: s.term || null,
    signals: s.sigs.map(g => {
      const aux = g.role === 'AUX'
      return { code: g.code, channel: g.channel || null,
        coefficients: aux ? {} : Object.fromEntries(f.filter(x => (g.coef[x.name] ?? '').trim() !== '').map(x => [x.name, num(g.coef[x.name]) ?? NaN])),
        zeroR0: m.requiresZero && !aux ? num(g.r0) : null, zeroT0: m.requiresZero && !aux ? num(g.t0) : null,
        direction: g.dir, yellow: num(g.y), orange: num(g.o), red: num(g.r), check: aux ? null : checkBody(g.chk) }
    }),
  }
}

/** Bảng Check gửi kèm khi Lưu – máy chủ tính lại và lưu làm bằng chứng (chỉ khi đã điền dòng hoặc ghi lý do bỏ qua). */
function checkBody(c: SheetState | undefined): PlanSheetCheck | null {
  if (!c) return null
  const rows = c.rows.map(x => ({ expected: num(x.e), reading: num(x.r) })).filter((x): x is { expected: number; reading: number } => x.expected != null && x.reading != null
    && Number.isFinite(x.expected) && Number.isFinite(x.reading))
  const skip = c.skipOn && c.skip.trim() ? c.skip.trim() : null
  if (!skip && rows.length < 2) return null
  const so = Object.fromEntries(Object.entries(c.sheetOnly).map(([k, v]) => [k, num(v)]).filter(([, v]) => v != null && Number.isFinite(v))) as Record<string, number>
  return { readingUnit: c.unit, basis: c.basis, factoryZero: num(c.zero), rows: skip ? [] : rows, skipReason: skip, sheetOnly: so }
}

interface StepProps {
  lib: SetupLibraryData; p: WProject; setP: (p: WProject) => void; tr: WTransfer; setTr: (t: WTransfer) => void; tlib: TransferLibrary
  gws: WGateway[]; setGws: (g: WGateway[]) => void; loggers: WLogger[]; setLoggers: (l: WLogger[]) => void; disc: Discovery[]; machines: CollectorMachine[]
  projectId: string | null
  setError: (e: unknown) => void; intervals: number[]; transferOn: boolean; reload: () => Promise<void>; conn: ConnCheck | null
  /** Lưu dự án nhưng ở lại bước đang đứng (Truyền tin: "Lưu & kiểm tra kết nối"). */
  saveStay: () => Promise<void>; busy: boolean
}

// ======================================================================= Bước 1 – Dự án
const FORMAT_LABEL: Record<string, MsgRef> = {
  TT17_FTP_03: msg('TT17 – FTP_03 (một tệp, nhiều trạm)'), TT17_FTP_02: msg('TT17 – FTP_02 (mỗi trạm một tệp)'), TT17_FTP_01: msg('TT17 – FTP_01 (mỗi thông số một tệp)'),
  TT17_JSON: msg('Web Service JSON'), CSV: msg('CSV'),
}
const formatLabel = (f: string) => FORMAT_LABEL[f] ? tx(FORMAT_LABEL[f]) : f
const fmtTime = (iso: string | null | undefined) => iso ? new Date(iso).toLocaleString() : '—'

function StepProject({ p, setP, tr, setTr, tlib, intervals, customers, loggers, projectId, setError }: StepProps & { customers: Customer[] }) {
  const set = (x: Partial<WProject>) => setP({ ...p, ...x })
  const st = (x: Partial<WTransfer>) => setTr({ ...tr, ...x })
  return <>
    <fieldset><legend>{tx('Thông tin dự án')}</legend><div className="grid3">
      <label>{tx('Tên dự án')} *<input value={p.name} onChange={e => set({ name: e.target.value })} required maxLength={256} /></label>
      <label>{tx('Khách hàng')} *<select value={p.customerId} onChange={e => set({ customerId: e.target.value })}>
        {customers.map(c => <option key={c.customerId} value={c.customerId}>{c.name}</option>)}
        <option value="NEW">{tx('+ Khách hàng mới…')}</option></select></label>
      {(p.customerId === 'NEW' || customers.length === 0) && <label>{tx('Tên khách hàng mới')} *<input value={p.newCustomer} onChange={e => set({ newCustomer: e.target.value, customerId: 'NEW' })} maxLength={256} /></label>}
      <label>{tx('Mã dự án (để trống = tự đặt)')}<input value={p.code} onChange={e => set({ code: e.target.value })} maxLength={64} disabled={!!p.projectId} /></label>
      <label>{tx('Múi giờ')}<TimezoneSelect required value={p.timezone} onChange={v => set({ timezone: v })} /></label>
      <label>{tx('Tần suất quan trắc')} *<select value={p.interval} onChange={e => set({ interval: Number(e.target.value) })}>
        {(intervals.includes(p.interval) ? intervals : [...intervals, p.interval].sort((a, b) => a - b)).map(s => <option key={s} value={s}>{cycleText(s)}</option>)}</select></label>
      {!p.projectId && <label title={tx('Chỉ khi tạo dự án: datalogger đã ghi số liệu từ trước – mọi thiết lập có hiệu lực từ ngày này để nhận số liệu cũ (lùi tối đa 13 tháng). Để trống = từ lúc lưu.')}>
        {tx('Hiệu lực từ ngày (số liệu cũ)')}<input type="date" value={p.effectiveFrom} onChange={e => set({ effectiveFrom: e.target.value })}
          max={new Date().toISOString().slice(0, 10)} /></label>}
      <label className="span3">{tx('Thông tin dự án')}<textarea rows={2} value={p.description} onChange={e => set({ description: e.target.value })} /></label>
    </div>
      {loggers.some(l => l.profileCode === ACE) && <p className="hint">{tx('Có ACE ADL-200A: tần suất ít nhất 5 phút.')}</p>}
    </fieldset>
    <fieldset><legend>{tx('Vị trí')}</legend><div className="grid3">
      <label className="span3">{tx('Địa chỉ')}<input value={p.address} onChange={e => set({ address: e.target.value })} /></label>
      <label>{tx('Vĩ độ')}<input className="num" value={p.lat} onChange={e => set({ lat: e.target.value })} placeholder={tx('bấm lên bản đồ')} /></label>
      <label>{tx('Kinh độ')}<input className="num" value={p.lon} onChange={e => set({ lon: e.target.value })} placeholder={tx('bấm lên bản đồ')} /></label>
    </div>
      <Suspense fallback={<div className="pick-map" />}><PickMap lat={num(p.lat)} lon={num(p.lon)} others={[]} onPick={(la, lo) => set({ lat: String(la), lon: String(lo) })} /></Suspense>
    </fieldset>
    <fieldset><legend>{tx('Truyền dữ liệu về cơ quan quản lý')}</legend>
      <div className="grid3">
        <label>{tx('Phương pháp truyền dữ liệu')}<select value={tr.protocol} onChange={e => st({ protocol: e.target.value, format: tr.format || tlib.formats[0] || '' })}>
          <option value="">{tx('Không truyền')}</option>{tlib.protocols.map(x => <option key={x} value={x}>{x}</option>)}</select></label>
        {tr.protocol && <>
          <label>{tx('Cơ quan tiếp nhận')} *<input value={tr.agency} onChange={e => st({ agency: e.target.value })} maxLength={160} /></label>
          <label>{tx('Định dạng')}<select value={tr.format} onChange={e => st({ format: e.target.value })}>{tlib.formats.map(x => <option key={x} value={x}>{formatLabel(x)}</option>)}</select></label>
          <label>{tx('Tỉnh (MaTinh)')} *<select value={tr.provinceCode} onChange={e => st({ provinceCode: e.target.value })}>
            <option value="">{tx('Chọn…')}</option>{tlib.provinces.map(x => <option key={x.code} value={x.code}>{x.name} ({x.code})</option>)}</select></label>
          <label>{tx('Ký hiệu công trình')} *<input value={tr.facilityCode} onChange={e => st({ facilityCode: e.target.value })} maxLength={16} /></label>
          <label>{tx('Ký hiệu trạm')} *<input value={tr.stationCode} onChange={e => st({ stationCode: e.target.value })} maxLength={16} /></label>
          {['FTP', 'FTPS', 'SFTP'].includes(tr.protocol) && <>
            <label>{tx('Máy chủ')} *<input value={tr.host} onChange={e => st({ host: e.target.value })} /></label>
            <label>{tx('Cổng')}<input className="num" value={tr.port} onChange={e => st({ port: e.target.value })} placeholder={tr.protocol === 'SFTP' ? '22' : '21'} /></label>
            <label>{tx('Thư mục')}<input value={tr.remotePath} onChange={e => st({ remotePath: e.target.value })} /></label>
            <label>{tx('Tên đăng nhập')} *<input value={tr.username} onChange={e => st({ username: e.target.value })} /></label>
            <label>{tx('Mật khẩu')}<input value={tr.secret} onChange={e => st({ secret: e.target.value })} /></label></>}
          {tr.protocol === 'HTTPS' && <>
            <label className="span3">{tx('Địa chỉ dịch vụ HTTPS')} *<input value={tr.url} onChange={e => st({ url: e.target.value })} /></label>
            <label>{tx('Xác thực')}<select value={tr.authMode} onChange={e => st({ authMode: e.target.value })}><option>NONE</option><option>BEARER</option><option>BASIC</option></select></label>
            {tr.authMode === 'BASIC' && <label>{tx('Tên đăng nhập')}<input value={tr.username} onChange={e => st({ username: e.target.value })} /></label>}
            {tr.authMode !== 'NONE' && <label>{tx('Mật khẩu / khóa')}<input value={tr.secret} onChange={e => st({ secret: e.target.value })} /></label>}</>}
          {tr.protocol === 'EMAIL' && <label className="span3">{tx('Email nhận (cách nhau bằng dấu phẩy)')} *<input value={tr.emailTo} onChange={e => st({ emailTo: e.target.value })} /></label>}
        </>}
      </div>
      {tr.protocol && <p className="hint">{tx('Chọn cảm biến gửi đi ở bước Cảm biến (cột "Gửi cơ quan" – nhập ký hiệu thông số, vd. MUCNUOC). Đo xong là gửi.')}</p>}
      {projectId && <TransferOps project={projectId} setError={setError} />}
    </fieldset>
  </>
}

// ======================================================================= Bước 2 – Datalogger
/** Tên gọn datalogger (chủ dự án 29/11/2026 – đúng tên hãng in trên thiết bị). Loại không có trong danh sách này không hiện. */
export const LOGGER_SHORT: Record<string, string> = { SENECA_Z8AI_R02: 'Seneca', GEOSITER_VWRTU_R03: 'Geositer', HUASI_DCT20S_R02: 'DCT20S', HUASI_C2000_R02: 'C2000',
  ACE_ADL200A_R01: 'ADL-200A' }
const CH_KIND: Record<string, MsgRef> = { AI: msg('kênh analog 4–20 mA'), VW: msg('kênh dây rung') }
export const loggerShort = (lib: SetupLibraryData, profile: string) => LOGGER_SHORT[profile] ?? lib.dataloggerTypes.find(t => t.profileCode === profile)?.model ?? profile
const loggerModel = (lib: SetupLibraryData, profile: string) => { const t = lib.dataloggerTypes.find(x => x.profileCode === profile); return t ? `${t.manufacturer} ${t.model}` : profile }

function StepLoggers({ lib, loggers, setLoggers, projectId, setError }: StepProps) {
  const order = Object.keys(LOGGER_SHORT) // đúng thứ tự chủ dự án liệt kê
  const cards = lib.dataloggerTypes.filter(t => LOGGER_SHORT[t.profileCode]).sort((x, y) => order.indexOf(x.profileCode) - order.indexOf(y.profileCode))
  const [adding, setAdding] = useState<SetupLibraryData['dataloggerTypes'][number] | null>(null)
  const set = (k: string, x: Partial<WLogger>) => setLoggers(loggers.map(l => l.key === k ? { ...l, ...x } : l))
  const add = (t: SetupLibraryData['dataloggerTypes'][number], serials: string[]) => {
    const list = [...loggers]
    for (const sn of serials)
      list.push({ key: key(), dataloggerId: null, profileCode: t.profileCode, serial: sn.trim(), conn: defaultConn(t.profileCode), sensors: [],
        channels: Array.from({ length: t.defaultChannels }, (_, j) => ({ code: String(j + 1), kind: t.channelKind })) })
    setLoggers(autoAssign(list))
  }
  return <>
    <fieldset><legend><Ico name="logger" />{tx('Chọn datalogger')}<span className="legend-note">{tx('bấm vào thẻ để thêm')}</span></legend>
      <div className="dl-cards">{cards.map(t => {
        const n = loggers.filter(l => l.profileCode === t.profileCode).length
        return <button key={t.profileCode} type="button" className={'dl-card' + (t.ready ? '' : ' locked') + (n ? ' has' : '')} disabled={!t.ready}
          title={t.ready ? undefined : t.notReadyReason ?? undefined} onClick={() => setAdding(t)}>
          <span className="dl-name">{LOGGER_SHORT[t.profileCode]}</span>
          <span className="dl-model">{t.manufacturer} {t.model}</span>
          <span className="dl-spec">{t.defaultChannels} {tx(CH_KIND[t.channelKind] ?? CH_KIND.VW)}</span>
          {!t.ready ? <span className="tag dl-badge">{tx('Sắp hỗ trợ')}</span> : n > 0 && <span className="tag ok dl-badge">{tx('{a} đã thêm', { a: n })}</span>}
        </button>
      })}</div>
    </fieldset>
    {loggers.length > 0 && <fieldset><legend><Ico name="logger" />{tx('Datalogger của dự án')}<span className="legend-note">{loggers.length}</span></legend>
      <div className="dl-list">{loggers.map((l, i) => <div key={l.key} className="dl-item">
        <span className="dl-no">{i + 1}</span>
        <div className="dl-id"><b>{loggerShort(lib, l.profileCode)}</b><span className="muted small">{loggerModel(lib, l.profileCode)}</span></div>
        <label className="dl-serial"><span className="field-label">{tx('Serial')}</span>
          <input value={l.serial} onChange={e => set(l.key, { serial: e.target.value })} maxLength={64} placeholder={tx('ghi trên tem thiết bị')} /></label>
        <div className="dl-stat"><b>{l.channels.length}</b><span>{tx('kênh')}</span></div>
        <div className="dl-stat"><b>{l.sensors.length}</b><span>{tx('cảm biến')}</span></div>
        <button type="button" className="small danger" onClick={async () => {
          if (!l.dataloggerId) { setLoggers(loggers.filter(x => x.key !== l.key)); return }
          try { await trashWithUndo('DATALOGGER', l.dataloggerId, `${l.serial}`, () => { setLoggers(loggers.filter(x => x.key !== l.key)) }) } catch (e) { setError(e) }
        }}>{tx('Xóa')}</button>
      </div>)}</div>
      {projectId && <p className="hint">{tx('Xóa datalogger đã lưu: vào Thùng rác ngay (hoàn tác được).')}</p>}
    </fieldset>}
    {adding && <AddLogger t={adding} onClose={() => setAdding(null)} onAdd={sn => { add(adding, sn); setAdding(null) }} />}
  </>
}

/** Thêm datalogger: số lượng + serial từng thiết bị; số kênh theo thiết bị; cảm biến gắn ở bước 4. */
function AddLogger({ t, onClose, onAdd }: { t: SetupLibraryData['dataloggerTypes'][number]; onClose: () => void; onAdd: (serials: string[]) => void }) {
  const [count, setCount] = useState('1')
  const [serials, setSerials] = useState<string[]>([''])
  const n = Math.max(1, Math.min(20, Math.round(Number(count.replace(',', '.'))) || 1))
  const list = Array.from({ length: n }, (_, i) => serials[i] ?? '')
  return <Modal title={tx('Thêm datalogger {a}', { a: LOGGER_SHORT[t.profileCode] ?? t.model })} onClose={onClose} wide
    footer={<div className="actions"><button type="button" onClick={onClose}>{tx('Hủy')}</button>
      <button type="button" className="primary" onClick={() => onAdd(list)}>{tx('Thêm {a} datalogger', { a: n })}</button></div>}>
    <fieldset><legend><Ico name="logger" />{t.manufacturer} {t.model}</legend><div className="form-grid">
      <NumField label={tx('Số lượng')} unit={tx('thiết bị')} value={count} onChange={setCount} />
      <div className="field"><span className="field-label">{tx('Số kênh mỗi thiết bị')}</span><div className="dl-fixed">{t.defaultChannels} {tx(CH_KIND[t.channelKind] ?? CH_KIND.VW)}</div></div>
      <div className="field span2"><span className="field-label">{tx('Cảm biến')}</span><div className="dl-fixed muted">{tx('gắn ở bước 4 · Cảm biến')}</div></div>
      {list.map((v, i) => <label key={i} className="span2"><span className="field-label">{tx('Serial thiết bị {a}', { a: i + 1 })}</span>
        <input value={v} maxLength={64} placeholder={tx('ghi trên tem thiết bị – để trống = bổ sung sau')}
          onChange={e => setSerials(list.map((x, j) => j === i ? e.target.value : x))} /></label>)}
    </div></fieldset>
  </Modal>
}

/** Tự chia ADL-200A vào gateway USR (M100/M300): lần lượt COM1, COM2, mỗi cổng tối đa 7 logger, ID 1–7. */
function autoAssign(list: WLogger[], gwKey?: string): WLogger[] {
  const used = new Map<string, Set<number>>()
  for (const l of list) if (isGw(l.conn.kind) && l.conn.gatewayKey) {
    const k = `${l.conn.gatewayKey}|${l.conn.port}`; if (!used.has(k)) used.set(k, new Set()); used.get(k)!.add(Number(l.conn.slaveId))
  }
  return list.map(l => {
    if (l.profileCode !== ACE || !isGw(l.conn.kind) || (l.conn.gatewayKey && l.conn.port)) return l
    const g = l.conn.gatewayKey || gwKey
    if (!g) return l
    for (const port of ['COM1', 'COM2']) {
      const k = `${g}|${port}`; const s = used.get(k) ?? new Set<number>()
      if (s.size >= 7) continue
      let id = 1; while (s.has(id)) id++
      s.add(id); used.set(k, s)
      return { ...l, conn: { ...l.conn, gatewayKey: g, port, slaveId: String(id), baud: '38400' } }
    }
    return l
  })
}

// ======================================================================= Bước 3 – Truyền tin
/** Máy thu thập còn liên lạc trong 10 phút gần đây. */
const machineOnline = (m: CollectorMachine) => Date.now() - new Date(m.lastSeenAt).getTime() < 10 * 60_000
/** Phần mềm thu thập 1.1.0 trở lên mới phục vụ được nhiều dự án cùng lúc. */
const multiProjectReady = (v: string | null) => { const [a, b] = (v ?? '0.0').split('.').map(Number); return a > 1 || (a === 1 && b >= 1) }
function machineLabel(m: CollectorMachine, me: string | undefined) {
  const others = (m.projects ?? []).filter(c => c !== me)
  return `${m.hostname} · ${machineOnline(m) ? tx('đang chạy') : tx('đang tắt')}${others.length ? ' · ' + tx('đang phục vụ: {a}', { a: others.join(', ') }) : ''}`
}

/** Phương pháp truyền dữ liệu áp dụng được cho từng loại datalogger (chủ dự án 29/11/2026: liệt kê phương pháp, chọn → hộp cài đặt riêng). */
type TMethod = 'USR_M100' | 'USR_M300' | 'COLLECTOR' | 'ETHERNET' | 'PUSH'
const methodsOf = (profile: string): TMethod[] => profile === Z8 ? ['USR_M300', 'COLLECTOR', 'ETHERNET'] : profile === ACE ? ['USR_M100', 'USR_M300', 'COLLECTOR']
  : VIA_M300.includes(profile) ? ['USR_M300', 'COLLECTOR']
  : PUSH[profile] ? ['PUSH'] : ['COLLECTOR']
const methodOf = (l: WLogger): TMethod => l.conn.kind === 'USR_M300' ? 'USR_M300' : l.conn.kind === 'USR_M100' ? 'USR_M100' : l.conn.kind === 'ETHERNET' ? 'ETHERNET' : PUSH[l.profileCode] ? 'PUSH' : 'COLLECTOR'
const T_METHOD: Record<TMethod, { title: MsgRef; sub: MsgRef; icon: string }> = {
  USR_M100: { title: msg('Bộ truyền tin USR-M100'), sub: msg('4G · MQTT · máy chủ hỏi ADL-200A qua COM1/COM2'), icon: 'link' },
  USR_M300: { title: msg('Gateway USR-M300'), sub: msg('Ethernet + 4G · RS-485 cổng COM1/COM2'), icon: 'link' },
  COLLECTOR: { title: msg('Máy thu thập – RS-485'), sub: msg('PC tại công trường đọc trực tiếp cổng COM'), icon: 'logger' },
  ETHERNET: { title: msg('Máy thu thập – Ethernet'), sub: msg('Qua bộ chuyển Z-KEY (Modbus TCP)'), icon: 'link' },
  PUSH: { title: msg('Máy thu thập – nhận qua mạng'), sub: msg('Datalogger tự gửi số liệu (TCP) về PC'), icon: 'fetch' },
}
const COLLECTOR_URL = '/tai-ve/aito-collector.exe'

/** Đã điền đủ cài đặt tối thiểu của phương pháp đang chọn chưa (chưa tính kết nối thật). */
function connReady(l: WLogger): boolean {
  if (l.conn.locked) return true
  const m = methodOf(l)
  return m === 'USR_M300' || m === 'USR_M100' ? !!(l.conn.gatewayKey && l.conn.port) : m === 'ETHERNET' ? !!(l.conn.machineId && l.conn.host.trim())
    : m === 'PUSH' ? !!(l.conn.machineId && l.conn.listenPort) : !!(l.conn.machineId && l.conn.port.trim())
}

function StepTransport({ lib, loggers, setLoggers, gws, setGws, disc, machines, projectId, setError, reload, p, conn, saveStay, busy }: StepProps) {
  const set = (k: string, c: Partial<WConn>) => setLoggers(loggers.map(l => l.key === k ? { ...l, conn: { ...l.conn, ...c } } : l))
  // Chọn datalogger là gán máy ngay (27/11/2026): chỉ có MỘT máy thu thập đang chạy → tự chọn sẵn (mỗi datalogger một lần)
  const autoDone = useRef(new Set<string>())
  useEffect(() => {
    const on = machines.filter(machineOnline)
    if (on.length !== 1) return
    const need = loggers.filter(l => !l.conn.locked && !isGw(l.conn.kind) && !l.conn.machineId && !autoDone.current.has(l.key))
    if (need.length === 0) return
    need.forEach(l => autoDone.current.add(l.key))
    setLoggers(loggers.map(l => need.includes(l) ? { ...l, conn: { ...l.conn, machineId: on[0].machineId } } : l))
  }, [machines, loggers, setLoggers])
  // chọn theo THỨ TỰ (sau khi Lưu danh sách được nạp lại – khóa đổi, thứ tự giữ nguyên)
  const [selIdx, setSelIdx] = useState(0)
  const [dlg, setDlg] = useState<TMethod | null>(null)
  const [cfg, setCfg] = useState<{ title: string; text: string } | null>(null)
  const [copied, setCopied] = useState(false)
  if (loggers.length === 0) return <p className="muted">{tx('Chưa có datalogger – quay lại bước Datalogger.')}</p>
  const l = loggers[Math.min(selIdx, loggers.length - 1)]
  const cur = methodOf(l)
  const live = (x: WLogger) => conn?.dataloggers.find(d => d.dataloggerId === x.dataloggerId)
  const choose = (m: TMethod) => {
    if (m !== cur) {
      const k: ConnKind = m === 'USR_M300' ? 'USR_M300' : m === 'USR_M100' ? 'USR_M100' : m === 'ETHERNET' ? 'ETHERNET' : 'COLLECTOR'
      const g0 = gws.find(g => g.model === (k === 'USR_M100' ? M100 : 'USR-M300'))?.key
      setLoggers(autoAssign(loggers.map(x => x.key === l.key ? { ...x, conn: { ...defaultConn(l.profileCode), kind: k, machineId: isGw(k) ? '' : x.conn.machineId,
        gatewayKey: isGw(k) ? g0 ?? '' : '' } } : x), g0))
    }
    setDlg(m)
  }
  const url = typeof window !== 'undefined' ? new URL(COLLECTOR_URL, window.location.origin).href : COLLECTOR_URL
  return <>
    <fieldset><legend><Ico name="logger" />{tx('Datalogger')}<span className="legend-note">{tx('chọn datalogger để cài phương pháp truyền')}</span></legend>
      <div className="dl-list">{loggers.map((x, i) => {
        const lv = live(x)
        const st = x.conn.locked ? null : lv ? DL_STATE[lv.state] : connReady(x) ? ['ok', msg('Đã cài đặt')] as [string, MsgRef] : ['warn', msg('Chưa cài đặt')] as [string, MsgRef]
        return <button key={x.key} type="button" className={'dl-item dl-pick' + (x === l ? ' on' : '')} onClick={() => setSelIdx(i)} aria-pressed={x === l}>
          <span className="dl-no">{i + 1}</span>
          <span className="dl-id"><b>{loggerShort(lib, x.profileCode)}</b><span className="muted small">{x.serial || tx('chưa có serial')}</span></span>
          <span className="dl-method">{x.conn.locked ? 'WECON' : tx(T_METHOD[methodOf(x)].title)}</span>
          <span>{st && <span className={'tag ' + st[0]} title={lv?.reason}>{tx(st[1])}</span>}</span>
        </button>
      })}</div>
    </fieldset>

    {!l.conn.locked ? <fieldset><legend><Ico name="link" />{tx('Phương pháp truyền dữ liệu')}<span className="legend-note">{loggerShort(lib, l.profileCode)} · {l.serial || '—'}</span></legend>
      <div className="tm-cards">{methodsOf(l.profileCode).map(m => <button key={m} type="button" className={'tm-card' + (m === cur ? ' on' : '')} onClick={() => choose(m)}>
        <Ico name={T_METHOD[m].icon} size={22} />
        <span className="tm-title">{tx(T_METHOD[m].title)}</span>
        <span className="tm-sub">{tx(T_METHOD[m].sub)}</span>
        {m === cur && <span className={'tag ' + (connReady(l) ? 'ok' : 'warn')}>{connReady(l) ? tx('Đang dùng · đã cài đặt') : tx('Đang dùng · cần cài đặt')}</span>}
      </button>)}</div>
    </fieldset> : <p className="muted">{l.conn.locked}</p>}
    {/* Giai đoạn C (15/12/2026): trạng thái thật, dò ADL-200A, «Đo ngay» – ở trang Kết nối */}
    <p className="hint">🔌 {tx('Trạng thái thật của mọi gateway / máy thu thập, dò ADL-200A và «Đo ngay»: trang Kết nối.')} <a className="button small" href="#/ket-noi">{tx('Mở trang Kết nối')}</a></p>

    {loggers.some(x => !isGw(x.conn.kind)) && <fieldset><legend><Ico name="fetch" />{tx('Máy thu thập (PC tại công trường)')}</legend>
      <div className="dl-download">
        <a className="button primary" href={COLLECTOR_URL} download><Ico name="fetch" />{tx('Tải bộ cài máy thu thập (Windows)')}</a>
        <code className="dl-url">{url}</code>
        <button type="button" className="small" onClick={async () => { try { await navigator.clipboard.writeText(url); setCopied(true); window.setTimeout(() => setCopied(false), 1500) } catch { /* bỏ qua */ } }}>
          {copied ? tx('Đã chép') : tx('Chép đường link')}</button>
      </div>
      <p className="hint">{tx('Mở tệp trên PC công trường, bấm Yes: chương trình tự cài thành dịch vụ, tự chạy khi bật máy và tự hiện trong danh sách máy thu thập.')}</p>
    </fieldset>}

    {dlg && <Modal title={`${tx(T_METHOD[dlg].title)} – ${loggerShort(lib, l.profileCode)} ${l.serial || ''}`} onClose={() => setDlg(null)} wide
      footer={<>
        <span className="foot-note">{(() => {
          const lv = live(l)
          if (!connReady(l)) return <span className="err-text">{tx('Điền đủ các ô bắt buộc rồi kiểm tra kết nối.')}</span>
          if (!lv) return ''
          return <span><span className={'tag ' + DL_STATE[lv.state][0]}>{tx(DL_STATE[lv.state][1])}</span> {lv.reason}</span>
        })()}</span>
        <div className="actions"><button type="button" onClick={() => setDlg(null)}>{tx('Xong')}</button>
          <button type="button" className="primary" disabled={busy || !connReady(l)} onClick={() => void saveStay()}>{busy ? tx('Đang lưu…') : tx('Lưu & kiểm tra kết nối')}</button></div>
      </>}>
      <TransportForm m={dlg} l={l} set={c => set(l.key, c)} gws={gws} setGws={setGws} loggers={loggers} setLoggers={setLoggers} machines={machines} disc={disc}
        projectId={projectId} p={p} setError={setError} reload={reload} setCfg={setCfg} live={live(l) ?? null} />
    </Modal>}
    {cfg && <Modal title={tx('Thông số cài đặt {a}', { a: cfg.title })} onClose={() => setCfg(null)} wide><pre className="small">{cfg.text}</pre></Modal>}
  </>
}

/** Ô cài đặt của MỘT phương pháp truyền (nội dung hộp thoại). */
function TransportForm({ m, l, set, gws, setGws, loggers, setLoggers, machines, disc, projectId, p, setError, reload, setCfg, live }: {
  m: TMethod; l: WLogger; set: (c: Partial<WConn>) => void; gws: WGateway[]; setGws: (g: WGateway[]) => void; loggers: WLogger[]; setLoggers: (l: WLogger[]) => void
  machines: CollectorMachine[]; disc: Discovery[]; projectId: string | null; p: WProject; setError: (e: unknown) => void; reload: () => Promise<void>
  setCfg: (c: { title: string; text: string } | null) => void; live: ConnDatalogger | null
}) {
  const ace = l.profileCode === ACE
  const gwModel = m === 'USR_M100' ? M100 : 'USR-M300'
  const mine = gws.filter(g => g.model === gwModel)
  const addGw = () => {
    const g: WGateway = { key: key(), gatewayId: null, name: `${gwModel} ${mine.length + 1}`, model: gwModel }
    setGws([...gws, g])
    setLoggers(autoAssign(loggers.map(x => x.key === l.key ? { ...x, conn: { ...x.conn, gatewayKey: g.key } } : x), g.key))
  }
  const machine = <label className="span2"><span className="field-label">{tx('Máy thu thập')}<span className="req">*</span></span>
    <select value={l.conn.machineId} onChange={e => set({ machineId: e.target.value })} aria-label={tx('Máy thu thập')}>
      <option value="">{tx('Chọn máy thu thập…')}</option>{machines.map(x => <option key={x.machineId} value={x.machineId}>{machineLabel(x, p.code)}</option>)}</select>
    {(() => {
      const mm = machines.find(x => x.machineId === l.conn.machineId)
      if (!mm || mm.assigned) return machines.length === 0 ? <span className="hint">{tx('Chưa có máy thu thập nào – cài chương trình trên PC công trường, máy tự hiện ở đây.')}</span> : null
      const others = (mm.projects ?? []).filter(c => c !== p.code)
      return others.length > 0 && <span className={'hint ' + (multiProjectReady(mm.collectorVersion) ? '' : 'err-text')}>
        {multiProjectReady(mm.collectorVersion) ? tx('Máy phục vụ thêm dự án này; {a} vẫn chạy bình thường.', { a: others.join(', ') })
          : tx('Máy đang chạy phần mềm thu thập {a} – cài bản 1.1.0 trở lên để máy đọc được cả dự án này ({b} vẫn chạy).', { a: mm.collectorVersion ?? '?', b: others.join(', ') })}</span>
    })()}</label>
  const serialFields = <>
    <label><span className="field-label">{ace ? tx('ID') : tx('Slave')}</span><input className="num" type="number" min={1} max={ace ? 7 : 247} value={l.conn.slaveId} onChange={e => set({ slaveId: e.target.value })} /></label>
    {!ace && <label><span className="field-label">{tx('Tốc độ baud')}</span><select value={l.conn.baud} onChange={e => set({ baud: e.target.value })}>
      {[9600, 19200, 38400, 57600, 115200].map(b => <option key={b} value={b}>{b}</option>)}</select></label>}
  </>
  return <>
    {(m === 'USR_M300' || m === 'USR_M100') && <>
      <fieldset><legend><Ico name="link" />{tx(T_METHOD[m].title)}</legend>
        {mine.length > 0 && <div className="table-wrap"><table className="grid small"><tbody>{mine.map(g => {
          const pw = g.row?.config && (g.row.config as unknown as Record<string, unknown>).mqttPassword as string | undefined
          return <tr key={g.key}>
            <td><input value={g.name} aria-label={tx('Tên')} onChange={e => setGws(gws.map(x => x.key === g.key ? { ...x, name: e.target.value } : x))} maxLength={80} /></td>
            <td className="mono">{g.row ? g.row.code : tx('(mã tự cấp khi lưu)')}</td>
            <td className="mono">{g.row ? <>{tx('Tài khoản MQTT')}: {g.row.mqttUser}<br />{tx('Mật khẩu')}: {pw ?? <span className="muted">{tx('chưa lưu – bấm Cấp lại')}</span>}</> : ''}</td>
            <td className="actions">{g.row && projectId && <>
              {g.model === M100
                ? <button type="button" className="button small" onClick={async () => { try { setCfg({ title: g.row!.code, text: await api.gatewayConfigText(projectId, g.row!.gatewayId) }) } catch (e) { setError(e) } }}>{tx('Thông số cài đặt')}</button>
                : <a className="button small" href={`/api/v1/projects/${projectId}/gateways/${g.row!.gatewayId}/node-red-flow`} download>{tx('Tải chương trình Node-RED')}</a>}
              <details className="more"><summary className="button small" aria-label={tx('Khác')} title={tx('Khác')}>⋯</summary><div className="more-menu">
                <button type="button" className="small" onClick={async () => { try { setCfg({ title: g.row!.code, text: await api.gatewayConfigText(projectId, g.row!.gatewayId) }) } catch (e) { setError(e) } }}>{tx('Thông số cài đặt')}</button>
                <button type="button" className="small" onClick={async () => {
                  if (!await askConfirm(g.model === M100
                    ? tx('Cấp mật khẩu MQTT mới cho {a}? Mật khẩu cũ hết hiệu lực ngay; phải nhập mật khẩu mới vào trang cấu hình của USR-M100.', { a: g.row!.code })
                    : tx('Cấp mật khẩu MQTT mới cho {a}? Mật khẩu cũ hết hiệu lực ngay; USR-M300 tự tải mật khẩu mới qua HTTPS trong vòng 10 phút.', { a: g.row!.code }), { okLabel: tx('Cấp lại mật khẩu') })) return
                  try { await api.resetGatewayMqtt(projectId, g.row!.gatewayId); await reload() } catch (e) { setError(e) }
                }}>{tx('Cấp lại mật khẩu')}</button></div></details></>}
              {!g.gatewayId && <button type="button" className="small danger" onClick={() => {
                setGws(gws.filter(x => x.key !== g.key))
                setLoggers(loggers.map(x => x.conn.gatewayKey === g.key ? { ...x, conn: { ...x.conn, gatewayKey: '', port: '' } } : x))
              }}>{tx('Xóa')}</button>}
              {g.gatewayId && projectId && <button type="button" className="small danger" onClick={async () => {
                try { await trashWithUndo('GATEWAY', g.gatewayId!, g.name, reload) } catch (e) { setError(e) } }}>{tx('Xóa')}</button>}
            </td></tr>
        })}</tbody></table></div>}
        <p><button type="button" className="small" onClick={addGw}>{m === 'USR_M100' ? tx('+ Thêm USR-M100') : tx('+ Thêm USR-M300')}</button></p>
        {mine.length > 0 && <p className="hint">{m === 'USR_M100'
          ? tx('Cài trên M100: bấm «Thông số cài đặt» rồi nhập đúng các ô vào trang cấu hình của M100 (MQTT TLS, tài khoản, topic từng cổng, truyền trong suốt). Gateway mới: Lưu dự án trước để có tài khoản MQTT.')
          : tx('Cài trên M300: bật chế độ Node-RED, Import tệp chương trình đã tải, kéo các nút serial của M300 vào theo ghi chú trong chương trình, rồi Deploy. Gateway mới: Lưu dự án trước, sau đó mới tải được chương trình.')}</p>}
      </fieldset>
      <fieldset><legend><Ico name="logger" />{tx('Nối datalogger vào gateway')}</legend><div className="form-grid">
        <label><span className="field-label">{gwModel}<span className="req">*</span></span><select value={l.conn.gatewayKey} onChange={e => set({ gatewayKey: e.target.value })}>
          <option value="">{m === 'USR_M100' ? tx('Chọn USR-M100…') : tx('Chọn USR-M300…')}</option>{mine.map(g => <option key={g.key} value={g.key}>{g.name}</option>)}</select></label>
        <label><span className="field-label">{tx('Cổng')}<span className="req">*</span></span><select value={l.conn.port} onChange={e => set({ port: e.target.value })}>
          <option value="">{tx('Chọn…')}</option><option value="COM1">COM1</option><option value="COM2">COM2</option></select></label>
        {serialFields}
      </div></fieldset>
    </>}
    {m !== 'USR_M300' && m !== 'USR_M100' && <fieldset><legend><Ico name="logger" />{tx(T_METHOD[m].title)}</legend><div className="form-grid">
      {machine}
      {m === 'ETHERNET' && <>
        <label><span className="field-label">{tx('Địa chỉ IP bộ chuyển')}<span className="req">*</span></span>
          <input value={l.conn.host} onChange={e => set({ host: e.target.value })} placeholder="192.168.1.50" maxLength={253} /></label>
        <label><span className="field-label">{tx('Cổng TCP')}</span><input className="num" type="number" min={1} max={65535} value={l.conn.tcpPort} onChange={e => set({ tcpPort: e.target.value })} /></label>
        <label><span className="field-label">{tx('Slave')}</span><input className="num" type="number" min={1} max={247} value={l.conn.slaveId} onChange={e => set({ slaveId: e.target.value })} /></label>
      </>}
      {m === 'PUSH' && <>
        <label><span className="field-label">{tx('Cổng nhận')}<span className="req">*</span></span>
          <input className="num" type="number" min={1024} max={65535} value={l.conn.listenPort} onChange={e => set({ listenPort: e.target.value })} /></label>
        <label><span className="field-label">{tx('Múi giờ đồng hồ thiết bị')}</span><select value={l.conn.clockTz} onChange={e => set({ clockTz: e.target.value })}>
          <option value="">{tx('Chưa xác minh')}</option>
          <option value="Asia/Shanghai">{tx('Giờ Bắc Kinh (UTC+8)')}</option><option value="Asia/Ho_Chi_Minh">{tx('Giờ Việt Nam (UTC+7)')}</option><option value="Etc/UTC">UTC</option></select></label>
        <p className="hint span4">{tx('Đặt datalogger gửi tới địa chỉ IP của máy thu thập, cổng {a}.', { a: l.conn.listenPort || '—' })}</p>
      </>}
      {m === 'COLLECTOR' && <>
        <label><span className="field-label">{tx('Cổng COM')}<span className="req">*</span></span>
          <input value={l.conn.port} onChange={e => set({ port: e.target.value })} placeholder="COM3" maxLength={40} /></label>
        {serialFields}
        {!ace && <label><span className="field-label">Parity</span><select value={l.conn.parity} onChange={e => set({ parity: e.target.value })}><option>NONE</option><option>EVEN</option><option>ODD</option></select></label>}
        {!ace && disc.length > 0 && <label className="span2"><span className="field-label">{tx('Lấy từ thiết bị đã phát hiện')}</span><select value="" onChange={e => {
          const d = disc[Number(e.target.value)]
          if (d) set({ machineId: d.machineId, port: d.port, slaveId: String(d.unitId), baud: String(d.baudRate), parity: d.parity.toUpperCase(), stopBits: String(d.stopBits) })
        }}><option value="">{tx('Chọn…')}</option>{disc.map((d, i) => <option key={i} value={i}>{d.collectorName} · {d.port} · slave {d.unitId}</option>)}</select></label>}
      </>}
    </div></fieldset>}
    <fieldset><legend><Ico name="zero" />{tx('Kiểm tra kết nối')}</legend>
      {live ? <div className="conn-chain-mini">
        <div><span className="muted small">{tx('Đường truyền')}</span><span className={'tag ' + LINK_STATE[live.link.state][0]}>{tx(LINK_STATE[live.link.state][1])}</span><span className="small">{live.link.reason}</span></div>
        <div><span className="muted small">{tx('Datalogger')}</span><span className={'tag ' + DL_STATE[live.state][0]}>{tx(DL_STATE[live.state][1])}</span><span className="small">{live.reason}</span></div>
      </div> : <p className="muted small">{projectId ? tx('Chưa có kết quả – bấm "Lưu & kiểm tra kết nối"; kết quả tự cập nhật mỗi 10 giây.') : tx('Dự án chưa lưu – bấm "Lưu & kiểm tra kết nối" để tạo dự án, rồi xem kết quả tại đây.')}</p>}
    </fieldset>
  </>
}


/** Đại lượng «Mực nước hồ» (bảng thuật ngữ) – cảm biến mang đại lượng này là mực nước hồ tham chiếu của dự án. */
const RESERVOIR_TERM = 'RESERVOIR_WATER_LEVEL'
// ======================================================================= Bước 4 – Cảm biến
function StepSensors({ lib, loggers, setLoggers, transferOn, setError, conn, projectId }: StepProps) {
  const [edit, setEdit] = useState<{ lk: string; s: WSensor } | null>(null)
  const setL = (k: string, x: Partial<WLogger>) => setLoggers(loggers.map(l => l.key === k ? { ...l, ...x } : l))
  const all = loggers.flatMap(l => l.sensors)
  if (loggers.length === 0) return <p className="muted">{tx('Chưa có datalogger – quay lại bước Datalogger.')}</p>
  // 💧 Cảm biến Mực nước hồ của dự án (chủ dự án 04/12/2026): MỘT cảm biến trong danh mục làm tham chiếu – mọi biểu đồ màn Dữ liệu vẽ mực nước hồ ở trục phải.
  // Chọn = đặt đại lượng «Mực nước hồ» cho cảm biến đó; cảm biến mực nước hồ cũ (nếu có) trả về đại lượng gợi ý đầu tiên khác của loại nó.
  const resKey = all.find(x => x.term === RESERVOIR_TERM)?.key ?? ''
  const pickReservoir = (key: string) => setLoggers(loggers.map(l => ({ ...l, sensors: l.sensors.map(x => {
    if (x.key === key) return { ...x, term: RESERVOIR_TERM }
    if (x.term !== RESERVOIR_TERM) return x
    const t = lib.sensorTypes.find(y => y.code === x.type)
    const back = [t?.defaultTerm, ...(t?.suggestTerms ?? [])].find(c => c && c !== RESERVOIR_TERM) ?? ''
    return { ...x, term: back }
  }) })))
  return <>
    {conn && <ConnBanner conn={conn} />}
    <fieldset className="res-pick"><legend>💧 {tx('Cảm biến Mực nước hồ của dự án')}</legend>
      <div className="toolbar">
        <label>{tx('Chọn trong danh mục cảm biến')}<select value={resKey} onChange={e => pickReservoir(e.target.value)} aria-label={tx('Cảm biến Mực nước hồ của dự án')}>
          <option value="">{tx('— Chưa chọn —')}</option>
          {all.map(x => <option key={x.key} value={x.key}>{x.name} · {modelOf(lib, x.brand, x.model)?.nameVi ?? lib.sensorTypes.find(y => y.code === x.type)?.nameVi ?? x.type}</option>)}</select></label>
        <span className="muted small grow">{tx('Cảm biến này là mực nước hồ tham chiếu: màn Dữ liệu vẽ mực nước hồ ở trục phải của mọi biểu đồ. Bấm «Lưu» ở bước cuối để ghi.')}</span>
      </div>
    </fieldset>
    {loggers.map(l => <LoggerSensors key={l.key} lib={lib} l={l} all={all} transferOn={transferOn} onChange={x => setL(l.key, x)} onEdit={s => setEdit({ lk: l.key, s })} setError={setError}
      onAdded={(list, first) => { setL(l.key, { sensors: list }); setEdit({ lk: l.key, s: first }) }}
      conn={conn?.dataloggers.find(d => d.dataloggerId === l.dataloggerId) ?? null} />)}
    {edit && <SensorEditor lib={lib} projectId={projectId} l={loggers.find(x => x.key === edit.lk)!} s={edit.s} transferOn={transferOn} names={all.filter(x => x.key !== edit.s.key).map(x => x.name)}
      onClose={() => setEdit(null)}
      onDone={(s, next) => {
        const l = loggers.find(x => x.key === edit.lk)!
        const list = l.sensors.map(x => x.key === s.key ? s : x)
        setL(l.key, { sensors: list })
        // "Xong → cảm biến kế tiếp": mở cảm biến sau theo thứ tự kênh (cùng datalogger)
        const order = [...list].sort((a, b) => chNum(a.sigs[0]?.channel ?? '') - chNum(b.sigs[0]?.channel ?? ''))
        const nx = next ? order[order.findIndex(x => x.key === s.key) + 1] : undefined
        setEdit(nx ? { lk: l.key, s: nx } : null)
      }} />}
  </>
}

function LoggerSensors({ lib, l, all, transferOn, onChange, onEdit, onAdded, setError, conn }: { conn: ConnCheck['dataloggers'][number] | null; lib: SetupLibraryData; l: WLogger; all: WSensor[]; transferOn: boolean
  onChange: (x: Partial<WLogger>) => void; onEdit: (s: WSensor) => void; onAdded: (list: WSensor[], first: WSensor) => void; setError: (e: unknown) => void }) {
  // Chủ dự án 04/12/2026: chọn «DỮ LIỆU ĐO» trước (đầu mục hiển thị ở menu Dữ liệu – thuật ngữ đại lượng đã duyệt) → LOẠI cảm biến đo được dữ liệu đó → HÃNG → MODEL;
  // thêm xong mở ngay tờ phiếu hiệu chuẩn của cảm biến đầu tiên (29/11/2026). Cảm biến thêm vào mang sẵn «Dữ liệu đo» đã chọn.
  const allowed = useMemo(() => typesForLogger(lib, l), [lib, l])
  const terms = useMemo(() => (lib.quantityTerms ?? []).filter(q => allowed.some(t => t.suggestTerms?.includes(q.code))), [lib, allowed])
  const typesForTerm = (q: string) => { const m = allowed.filter(t => t.suggestTerms?.includes(q)); return m.length ? m : allowed }
  const [term, setTerm] = useState(terms.find(q => q.code === 'PORE_WATER_PRESSURE')?.code ?? terms[0]?.code ?? '')
  const tTypes = typesForTerm(term)
  const [type, setType] = useState(tTypes.find(x => x.code === 'VW_PIEZOMETER')?.code ?? tTypes[0]?.code ?? '')
  const brandsFor = (tp: string) => lib.brands.filter(b => b.models.some(m => m.sensorTypes.includes(tp)))
  const modelsFor = (b: string, tp: string) => lib.brands.find(x => x.code === b)?.models.filter(m => m.sensorTypes.includes(tp)) ?? []
  const brands = brandsFor(type)
  const [brand, setBrand] = useState(brands[0]?.code ?? OTHER)
  const models = modelsFor(brand, type)
  const [model, setModel] = useState(models[0]?.code ?? '')
  const [count, setCount] = useState('1')
  const [prefix, setPrefix] = useState('PZ-')
  const t = tTypes.find(x => x.code === type)
  const pickTerm = (q: string) => { setTerm(q); const ts = typesForTerm(q); if (!ts.some(x => x.code === type)) pickType(ts[0]?.code ?? '') }
  const termName = (q: { vi: string; en: string }) => txLang() === 'en' ? q.en : q.vi
  const pickType = (tp: string) => {
    setType(tp)
    const b = brandsFor(tp)[0]?.code ?? OTHER; setBrand(b); setModel(modelsFor(b, tp)[0]?.code ?? '')
    setPrefix(PREFIX[tp] ?? PREFIX[tp.replace(/_\d+$/, '')] ?? 'CB-')
  }
  const used = new Set(l.sensors.flatMap(s => s.sigs.map(g => g.channel)).filter(Boolean))
  const free = (kind: string) => l.channels.filter(c => !used.has(c.code) && fits(kind, c.kind, l.profileCode)).map(c => c.code)

  const add = () => {
    if (!t) return
    const n = Math.max(1, Math.min(64, Number(count) || 1))
    const names = new Set(all.map(s => s.name))
    let name = `${prefix}${String(1).padStart(2, '0')}`
    const list = [...l.sensors]
    const taken = new Set(used)
    for (let i = 0; i < n; i++) {
      while (names.has(name)) name = nextName(name)
      const chans: string[] = []
      for (const sg of t.signals) { const c = l.channels.find(ch => !taken.has(ch.code) && fits(sg.kind, ch.kind, l.profileCode)); if (c) { chans.push(c.code); taken.add(c.code) } }
      if (chans.length < t.signals.length) { setError(new Error(tx('Datalogger {a} hết kênh trống phù hợp.', { a: l.serial || '' }))); break }
      const s0 = newSensor(lib, l, brand, brand === OTHER ? '' : model, t.code, name, chans)
      const s = s0 && term ? { ...s0, term } : s0
      if (s) { list.push(s); names.add(name); name = nextName(name) }
    }
    const first = list[l.sensors.length]
    if (first) onAdded(list, first); else onChange({ sensors: list })
  }
  const dt = lib.dataloggerTypes.find(x => x.profileCode === l.profileCode)
  return <fieldset><legend>{dt?.model ?? l.profileCode} · {l.serial || '—'} <span className="muted small">({tx('{a}/{b} kênh đã dùng', { a: used.size, b: l.channels.length })})</span>
      {conn && <span className={'tag ' + DL_STATE[conn.state][0]} title={conn.reason}> {tx(DL_STATE[conn.state][1])}</span>}</legend>
    <div className="toolbar">
      <label className="add-term">{tx('1 · Dữ liệu đo')}<select value={term} onChange={e => pickTerm(e.target.value)} aria-label={tx('Dữ liệu đo')}
          title={tx('Đầu mục hiển thị ở cột «Dữ liệu đo» của menu Dữ liệu')}>
        {terms.map(q => <option key={q.code} value={q.code}>{termName(q)}</option>)}</select></label>
      <label>{tx('2 · Loại cảm biến')}<select value={type} onChange={e => pickType(e.target.value)}>
        {tTypes.map(x => <option key={x.code} value={x.code}>{x.nameVi}</option>)}</select></label>
      <label>{tx('3 · Hãng')}<select value={brand} onChange={e => { const b = e.target.value; setBrand(b); setModel(modelsFor(b, type)[0]?.code ?? '') }}>
        {brands.map(b => <option key={b.code} value={b.code}>{b.nameVi}</option>)}<option value={OTHER}>{tx('Khác (công thức chung)')}</option></select></label>
      {brand !== OTHER && <label>{tx('4 · Model')}<select value={model} onChange={e => setModel(e.target.value)}>
        {models.map(m => <option key={m.code} value={m.code}>{m.nameVi}</option>)}</select></label>}
      <label>{tx('Số lượng')}<input className="num" type="number" min={1} max={64} value={count} onChange={e => setCount(e.target.value)} /></label>
      <label>{tx('Tiền tố tên')}<input value={prefix} onChange={e => setPrefix(e.target.value)} maxLength={20} style={{ width: 90 }} /></label>
      <button type="button" className="primary" disabled={!t} onClick={add}>{tx('+ Thêm cảm biến')}</button>
    </div>
    {l.sensors.length > 0 && <table className="grid small">
      <thead><tr><th>{tx('Kênh')}</th><th>{tx('Tên')}</th><th>{tx('Dữ liệu đo')}</th><th>{tx('Loại')}</th><th>{tx('Serial')}</th><th>{tx('Phiếu hiệu chuẩn')}</th><th>{tx('Trạng thái')}</th>{transferOn && <th>{tx('Gửi cơ quan')}</th>}<th></th></tr></thead>
      <tbody>{[...l.sensors].sort((a, b) => chNum(a.sigs[0]?.channel ?? '') - chNum(b.sigs[0]?.channel ?? '')).map(s => <tr key={s.key} className="link" title={tx('Bấm để xem hệ số & chi tiết')}
        onClick={e => { if (!(e.target as HTMLElement).closest('input,select,button,a')) onEdit(s) }}>
        <td>{s.sigs.map(g => <select key={g.code} value={g.channel} aria-label={tx('Kênh')} onChange={e => onChange({ sensors: l.sensors.map(x => x.key === s.key
          ? { ...x, sigs: x.sigs.map(y => y.code === g.code ? { ...y, channel: e.target.value } : y) } : x) })}>
          <option value="">—</option>{[g.channel, ...free(g.kind)].filter(Boolean).sort((a, b) => chNum(a) - chNum(b)).map(c => <option key={c} value={c}>{c}</option>)}</select>)}</td>
        <td><input value={s.name} onChange={e => onChange({ sensors: l.sensors.map(x => x.key === s.key ? { ...x, name: e.target.value } : x) })} maxLength={40} style={{ width: 90 }} />
          {s.term === RESERVOIR_TERM && <span className="tag info" title={tx('Cảm biến Mực nước hồ của dự án')}> 💧 {tx('Mực nước hồ')}</span>}</td>
        <td>{(() => { const q = (lib.quantityTerms ?? []).find(x => x.code === s.term); return q ? <b>{termName(q)}</b> : <span className="tag warn">{tx('Chưa chọn')}</span> })()}</td>
        <td>{modelOf(lib, s.brand, s.model)?.nameVi ?? lib.sensorTypes.find(x => x.code === s.type)?.nameVi}</td>
        <td><input value={s.serial} onChange={e => onChange({ sensors: l.sensors.map(x => x.key === s.key ? { ...x, serial: e.target.value } : x) })} maxLength={64} style={{ width: 110 }} /></td>
        <td>{sheetOf(s.type, s.brand, s.brand === OTHER ? '' : s.model) ? (() => { const g = s.sigs.find(x => x.role !== 'AUX'); const st = g ? sheetStatus(s.method, g.coef, g.chk) : 'none'
          return <span className={'tag ' + STATUS_TAG[st][0]}>{tx(STATUS_TAG[st][1])}</span> })() : <span className="muted small">—</span>}</td>
        <td>{(() => { const c = conn?.sensors.find(x => x.pointId === s.pointId); return c ? <SensorConn c={c} /> : null })() ?? (s.value ? <span className="mono">{s.value}</span> : waiting(lib, s) ? <span className="tag warn">{tx('Chờ hệ số')}</span>
          : s.pointId ? <span className="muted small">{s.reason ?? tx('Chưa có số đo')}</span> : <span className="tag">{tx('Mới')}</span>)}</td>
        {transferOn && <td><input value={s.tp} onChange={e => onChange({ sensors: l.sensors.map(x => x.key === s.key ? { ...x, tp: e.target.value } : x) })} placeholder="MUCNUOC" maxLength={32} style={{ width: 100 }} /></td>}
        <td className="actions"><button type="button" className="small danger" aria-label={tx('Xóa')} title={tx('Xóa')} onClick={async () => {
            if (!s.pointId) { onChange({ sensors: l.sensors.filter(x => x.key !== s.key) }); return }
            try { await trashWithUndo('SENSOR', s.pointId, s.name, () => onChange({ sensors: l.sensors.filter(x => x.key !== s.key) })) } catch (e) { setError(e) }
          }}>✕</button></td>
      </tr>)}</tbody></table>}
  </fieldset>
}

/** Hệ số & chi tiết một cảm biến – sửa trong bản thiết lập (chưa ghi máy chủ cho tới khi Lưu ở bước cuối). Mọi ô đều không bắt buộc. */
function SensorEditor({ lib, projectId, l, s: init, transferOn, names, onClose, onDone }: { lib: SetupLibraryData; projectId: string | null; l: WLogger; s: WSensor
  transferOn: boolean; names: string[]; onClose: () => void; onDone: (s: WSensor, next?: boolean) => void }) {
  const [s, setS] = useState(init)
  // Lấy số đọc ban đầu (chủ dự án 29/11/2026): số đọc gốc mới nhất của kênh → R₀ (10³Hz² = digit) + nhiệt độ ban đầu; chỉ điền ô, bấm Xong/Lưu mới ghi
  const [take, setTake] = useState<Record<number, { busy?: boolean; note?: string; ok?: boolean }>>({})
  const set = (x: Partial<WSensor>) => setS({ ...s, ...x })
  const setSig = (i: number, x: Partial<WSig>) => setS({ ...s, sigs: s.sigs.map((g, j) => j === i ? { ...g, ...x } : g) })
  const allowed = typesForLogger(lib, l)
  const t = lib.sensorTypes.find(x => x.code === s.type)!
  const q = t.quantities.find(x => x.code === s.quantity) ?? t.quantities[0]
  const methods = (() => { const ms = methodsFor(lib, s.brand, s.model, t); return ms.length ? ms : t.methods })()
  const m = t.methods.find(x => x.code === s.method) ?? methods[0]
  const md = modelOf(lib, s.brand, s.model)
  const fields = fieldsOf(t, q.code, m)
  const dup = names.includes(s.name.trim())
  const ace = m.brand === 'ACE'
  const aceAbc = ace && m.fields.some(x => x.name === 'C')
  const takeInitial = async (i: number) => {
    const g = s.sigs[i]
    const ch = l.channels.find(c => c.code === g.channel)?.channelId
    if (!projectId || !ch) { setTake({ ...take, [i]: { note: tx('Chọn kênh và Lưu dự án trước – kênh chưa có trên máy chủ.') } }); return }
    setTake({ ...take, [i]: { busy: true } })
    try {
      const r = await api.channelLatest(projectId, ch)
      const at = r.readings.find(x => x.dimension === 'frequency')?.at
      if (r.digit == null) { setTake({ ...take, [i]: { note: tx('Kênh {a} chưa có số đọc.', { a: g.channel }) } }); return }
      setSig(i, { r0: r.digit.toFixed(2), t0: r.temperature != null ? r.temperature.toFixed(1) : g.t0 })
      setTake({ ...take, [i]: { ok: true, note: tx('Đã điền số đọc lúc {a} – kiểm tra rồi bấm Xong, Lưu.', { a: at ? new Date(at).toLocaleString() : '—' }) } })
    } catch (e) { setTake({ ...take, [i]: { note: e instanceof Error ? e.message : String(e) } }) }
  }
  // Tờ phiếu hiệu chuẩn theo hãng (SHEET_TYPES trong sheets.ts)
  const sheet = sheetOf(s.type, s.brand, s.brand === OTHER ? '' : s.model)
  const sheetFormulas = sheet ? sheet.formulas.filter(f => methods.some(x => x.code === f.method)) : []
  const formula = sheetFormulas.find(f => f.method === m.code)
  const useSheet = !!sheet && !!formula
  const sheetFieldNames = new Set([...(formula?.fields ?? []), ...(formula?.sheetOnly ?? [])].map(f => f.name))
  const otherFields = useSheet ? fields.filter(x => !sheetFieldNames.has(x.name)) : fields
  const statuses = useSheet ? s.sigs.filter(g => g.role !== 'AUX').map(g => sheetStatus(m.code, g.coef, g.chk)) : []
  const canDone = statuses.every(sheetOk)
  const zeroLabel = aceAbc ? tx('Số đọc ban đầu') : ace ? tx('Zero Reading') : tx('Số đọc zero R₀')
  const tLabel = ace ? tx('Nhiệt độ ban đầu Ti') : tx('Nhiệt độ lúc zero T₀')
  const foot = <>
    <span className="foot-note">{dup ? <span className="err-text">{tx('Tên {a} đã có trong dự án.', { a: s.name })}</span>
      : !canDone ? <span className="err-text">{tx('Hệ số chưa khớp phiếu: sửa theo bảng Check, hoặc ghi lý do bỏ qua Check.')}</span>
      : tx('Ô trống bổ sung sau được: vẫn thu số gốc (Hz, °C, mA…); đủ hệ số thì hệ thống tự tính lại toàn bộ. Chưa nhập ngưỡng: chưa cảnh báo.')}</span>
    <div className="actions"><button type="button" onClick={onClose}>{tx('Hủy')}</button>
      <NavButton kind="next" primary={false} disabled={dup || !canDone} onClick={() => { if (!dup && canDone) onDone(s, true) }}>{tx('Xong, sang cảm biến kế tiếp')}</NavButton>
      <button className="primary" form="sensor-form" disabled={dup || !canDone}>{tx('Xong')}</button></div></>
  return <Modal title={tx('Cảm biến {a}', { a: s.name })} onClose={onClose} wide dirty={JSON.stringify(s) !== JSON.stringify(init)} footer={foot}>
    <Where path={[tx('Thiết lập dự án'), tx('Bước 4 · Cảm biến'), `${l.serial || '—'} · ${tx('kênh')} ${s.sigs.map(g => g.channel || '—').join(', ')}`, s.name]}
      tips={sensorTips(s, m, fields, dup)} />
    <form id="sensor-form" className="sensor-form" onSubmit={e => { e.preventDefault(); if (!dup && canDone) onDone(s) }}>
      <fieldset><legend><Ico name="sensor" />{tx('Thông tin cảm biến')}</legend><div className="form-grid">
        <label className="span2"><span className="field-label">{tx('Dữ liệu đo')}<span className="req">*</span> <span className="muted small">{tx('– đầu mục hiển thị ở menu Dữ liệu')}</span></span>
          <select value={s.term} onChange={e => set({ term: e.target.value })} aria-invalid={!s.term || undefined}>
            <option value="">{tx('Chọn theo bảng thuật ngữ…')}</option>
            {(() => {
              const all = lib.quantityTerms ?? []; const sug = (t.suggestTerms ?? []).map(c => all.find(x => x.code === c)).filter(x => !!x) as typeof all
              const name = (x: typeof all[number]) => txLang() === 'en' ? x.en : x.vi
              return <>{sug.length > 0 && <optgroup label={tx('Gợi ý cho loại cảm biến này')}>{sug.map(x => <option key={x.code} value={x.code}>{name(x)}</option>)}</optgroup>}
                <optgroup label={tx('Tất cả thuật ngữ')}>{all.filter(x => !sug.includes(x)).map(x => <option key={x.code} value={x.code}>{name(x)}</option>)}</optgroup></>
            })()}</select></label>
        <label><span className="field-label">{tx('Tên')}<span className="req">*</span></span>
          <input value={s.name} onChange={e => set({ name: e.target.value })} required maxLength={40} aria-invalid={dup || undefined} /></label>
        <label><span className="field-label">{tx('Serial')}</span><input value={s.serial} onChange={e => set({ serial: e.target.value })} maxLength={64} placeholder={tx('để trống = bổ sung sau')} /></label>
        <label><span className="field-label">{tx('Hãng')}</span><select value={s.brand} onChange={e => {
          const b = e.target.value
          const mm = lib.brands.find(x => x.code === b)?.models.find(x => typesFor(lib, b, x.code, allowed).some(y => y.signals.length === t.signals.length))?.code ?? ''
          const tt = typesFor(lib, b, mm, allowed).find(y => y.signals.length === t.signals.length) ?? t
          const ms = methodsFor(lib, b, mm, tt)
          set({ brand: b, model: mm, type: tt.code, quantity: tt.quantities[0].code, unit: tt.quantities[0].units[0], method: (ms[0] ?? tt.methods[0]).code })
        }}>{lib.brands.map(b => <option key={b.code} value={b.code}>{b.nameVi}</option>)}<option value={OTHER}>{tx('Khác (công thức chung)')}</option></select></label>
        {s.brand !== OTHER ? <label><span className="field-label">{tx('Model')}</span><select value={s.model} onChange={e => {
          const tt = typesFor(lib, s.brand, e.target.value, allowed).find(y => y.signals.length === t.signals.length) ?? t
          const ms = methodsFor(lib, s.brand, e.target.value, tt); const mdd = modelOf(lib, s.brand, e.target.value)
          const qq = tt.quantities[0]
          set({ model: e.target.value, type: tt.code, quantity: qq.code, unit: mdd && qq.units.includes(mdd.defaultUnit) ? mdd.defaultUnit : qq.units[0], method: (ms[0] ?? tt.methods[0]).code })
        }}>{(lib.brands.find(b => b.code === s.brand)?.models ?? []).filter(x => typesFor(lib, s.brand, x.code, allowed).length > 0)
          .map(x => <option key={x.code} value={x.code}>{x.nameVi}</option>)}</select></label> : <span />}
        <label><span className="field-label">{tx('Giá trị tính ra')}</span><select value={s.quantity} disabled={t.quantities.length < 2}
          onChange={e => { const qq = t.quantities.find(x => x.code === e.target.value)!; set({ quantity: qq.code, unit: qq.units[0] }) }}>
          {t.quantities.map(x => <option key={x.code} value={x.code}>{x.labelVi}</option>)}</select></label>
        <label><span className="field-label">{tx('Đơn vị')}</span><select value={s.unit} onChange={e => set({ unit: e.target.value })}>{q.units.map(u => <option key={u}>{u}</option>)}</select></label>
        <div className="field span2"><span className="field-label">{tx('Dải đo')} <span className="unit">({s.unit})</span></span>
          <div className="range-pair"><input className="num" value={s.lo} onChange={e => set({ lo: e.target.value })} aria-label={tx('Nhỏ nhất')} placeholder={tx('Nhỏ nhất')} />
            <span>→</span><input className="num" value={s.hi} onChange={e => set({ hi: e.target.value })} aria-label={tx('Lớn nhất')} placeholder={tx('Lớn nhất')} /></div></div>
        {transferOn && <label className="span2"><span className="field-label">{tx('Gửi cơ quan – ký hiệu thông số')}</span>
          <input value={s.tp} onChange={e => set({ tp: e.target.value })} placeholder="MUCNUOC" maxLength={32} /></label>}
      </div></fieldset>

      {!useSheet && <fieldset><legend><Ico name="formula" />{tx('Công thức tính')}{m.brand && <span className="legend-note">{tx('theo phiếu hiệu chuẩn của hãng')}</span>}</legend><div className="form-grid">
        <label className="span3"><span className="field-label">{tx('Công thức')}</span>
          <select value={m.code} onChange={e => set({ method: e.target.value })}>{methods.map(x => <option key={x.code} value={x.code}>{x.name}</option>)}</select></label>
        {md && md.presets.length > 0 && <label className="span2"><span className="field-label">{tx('Bộ hệ số theo dải đo của hãng')}</span><select value="" onChange={e => {
          const pr = md.presets[Number(e.target.value)]
          if (pr) setS({ ...s, sigs: s.sigs.map(g => g.role === 'AUX' ? g : { ...g, coef: { ...g.coef, ...Object.fromEntries(Object.entries(pr.coefficients).map(([k, v]) => [k, String(v)])) } }) })
        }}><option value="">{tx('Chọn để điền sẵn…')}</option>{md.presets.map((pr, i) => <option key={pr.labelVi} value={i}>{pr.labelVi}</option>)}</select></label>}
      </div>
        <div className="formula">{m.formula}</div>
        {m.brand && <p className="formula-note">{tx('Nhập hệ số ĐÚNG như phiếu hiệu chuẩn của hãng (cùng ký hiệu, cùng dấu).')}</p>}
        {md?.noteVi && <p className="hint">{md.noteVi}</p>}</fieldset>}

      {s.sigs.map((g, i) => <div key={g.code}>
        {g.role !== 'AUX' && useSheet && sheet && formula && <CalSheet sheet={sheet} formulas={sheetFormulas} formula={formula} fields={fields} unit={s.unit} coef={g.coef}
          onMethod={code => {
            const f2 = sheetFormulas.find(f => f.method === code)!
            setS({ ...s, method: code, sigs: s.sigs.map(y => y.role === 'AUX' ? y : { ...y, chk: { ...(y.chk ?? emptySheet(f2)), unit: f2.reading, res: null, resKey: undefined } }) })
          }}
          setCoef={(name, v) => setSig(i, { coef: { ...g.coef, [name]: v } })} st={g.chk ?? emptySheet(formula)} setSt={st => setSig(i, { chk: st })} />}
        {g.role !== 'AUX' && otherFields.length > 0 && <fieldset><legend><Ico name="coef" />{useSheet ? tx('Quy đổi ra mực nước') : tx('Hệ số hiệu chuẩn')}{s.sigs.length > 1 && <span className="legend-note">{g.label}</span>}</legend>
          <div className="form-grid">{otherFields.map(x => {
            if (x.name === 'PU_KPA') return <label key={x.name}><span className="field-label">{tx('Đơn vị áp lực theo phiếu')}</span>
              <select value={g.coef.PU_KPA ?? ''} onChange={e => setSig(i, { coef: { ...g.coef, PU_KPA: e.target.value } })}>
                <option value="">{tx('Chọn…')}</option>{lib.pressureUnits.map(u => <option key={u.unit} value={String(u.kpa)}>{u.unit}</option>)}</select></label>
            const full = x.unit.replace('{u}', s.unit)
            const unit = full.split(' – ')[0].replace(/\s*\(.*\)\s*$/, '')
            return <NumField key={x.name} label={x.name} unit={unit} title={full} required={x.required} value={g.coef[x.name] ?? ''}
              onChange={v => setSig(i, { coef: { ...g.coef, [x.name]: v } })} />
          })}</div></fieldset>}
        {g.role !== 'AUX' && m.requiresZero && <fieldset><legend><Ico name="zero" />{tx('Số đọc ban đầu')}{s.sigs.length > 1 && <span className="legend-note">{g.label}</span>}</legend>
          <div className="form-grid">
            <NumField label={zeroLabel} unit="10³Hz²" value={g.r0} onChange={v => setSig(i, { r0: v })} />
            <NumField label={tLabel} unit="°C" value={g.t0} onChange={v => setSig(i, { t0: v })} />
            <div className="field-action span2"><button type="button" disabled={take[i]?.busy} onClick={() => void takeInitial(i)}>
              <Ico name="fetch" />{take[i]?.busy ? tx('Đang lấy…') : tx('Lấy số đọc hiện tại của kênh {a}', { a: g.channel || '—' })}</button></div>
            {take[i]?.note && <p className={'take-note' + (take[i].ok ? ' ok' : '')}>{take[i].note}</p>}
          </div></fieldset>}
        {g.role === '' && <fieldset><legend><Ico name="alarm" />{tx('Ngưỡng cảnh báo')}{s.sigs.length > 1 && <span className="legend-note">{g.label}</span>}</legend>
          <div className="form-grid">
            <label><span className="field-label">{tx('Cảnh báo khi giá trị')}</span><select value={g.dir} onChange={e => setSig(i, { dir: e.target.value })}>
              <option value=">">{tx('lớn hơn ngưỡng')}</option><option value="<">{tx('nhỏ hơn ngưỡng')}</option></select></label>
            <NumField className="lv-y" label={tx('Vàng')} unit={s.unit} value={g.y} onChange={v => setSig(i, { y: v })} />
            <NumField className="lv-o" label={tx('Cam')} unit={s.unit} value={g.o} onChange={v => setSig(i, { o: v })} />
            <NumField className="lv-r" label={tx('Đỏ')} unit={s.unit} value={g.r} onChange={v => setSig(i, { r: v })} />
          </div></fieldset>}
      </div>)}

      <fieldset><legend><Ico name="pin" />{tx('Vị trí')}<span className="legend-note">{tx('để trống = vị trí dự án')}</span></legend><div className="form-grid">
        <NumField label={tx('Vĩ độ')} unit="°" value={s.lat} onChange={v => set({ lat: v })} placeholder={tx('bấm lên bản đồ')} />
        <NumField label={tx('Kinh độ')} unit="°" value={s.lon} onChange={v => set({ lon: v })} placeholder={tx('bấm lên bản đồ')} />
        <NumField label={tx('Cao độ')} unit="m" value={s.elev} onChange={v => set({ elev: v })} />
      </div></fieldset>
    </form>
    {/* AitoCamera R04: mục Camera TÙY CHỌN, thu gọn mặc định – không đổi cách lưu cảm biến (AT-01). Cảm biến mới: lưu trước rồi gắn Camera. */}
    {projectId && s.pointId && <PointCameras projectId={projectId} pointId={s.pointId} admin />}
  </Modal>
}

/** Trợ lý: việc cần làm tiếp theo của hộp Cảm biến, tính từ chính dữ liệu đang nhập (chủ dự án 29/11/2026). */
function sensorTips(s: WSensor, m: LibMethod, fields: LibMethodField[], dup: boolean): Tip[] {
  const out: Tip[] = []
  if (dup) out.push({ kind: 'err', text: tx('Đổi tên: tên {a} đã có trong dự án.', { a: s.name }) })
  if (!s.term) out.push({ kind: 'todo', text: tx('Chọn Đại lượng quan trắc theo bảng thuật ngữ – menu Dữ liệu nhóm và thống kê theo tên này.') })
  if (!s.serial.trim()) out.push({ kind: 'todo', text: tx('Nhập Serial ghi trên tem cảm biến (để đối chiếu phiếu hiệu chuẩn).') })
  const main = s.sigs.filter(g => g.role !== 'AUX')
  const miss = fields.filter(x => x.required && main.some(g => !(g.coef[x.name] ?? '').trim())).map(x => x.name)
  if (miss.length) out.push({ kind: 'todo', text: tx('Nhập hệ số {a} theo phiếu hiệu chuẩn – chưa đủ thì chỉ thu số gốc, chưa tính giá trị.', { a: miss.join(', ') }) })
  if (m.requiresZero && main.some(g => !g.r0.trim())) out.push({ kind: 'todo', text: tx('Lấy số đọc ban đầu: bấm "Lấy số đọc hiện tại" khi cảm biến đã ổn định tại vị trí lắp.') })
  if (main.some(g => g.role === '' && !g.y.trim() && !g.o.trim() && !g.r.trim())) out.push({ kind: 'info', text: tx('Chưa có ngưỡng cảnh báo – hệ thống chưa cảnh báo cho cảm biến này.') })
  if (!s.lat.trim() || !s.lon.trim()) out.push({ kind: 'info', text: tx('Chưa có tọa độ – cảm biến hiện ở vị trí dự án trên bản đồ.') })
  if (out.length === 0) out.push({ kind: 'ok', text: tx('Đã đủ thông tin. Bấm Xong, rồi Lưu ở cuối trình thiết lập.') })
  return out
}

// ======================================================================= Bước 5 – Xem lại & Lưu
// ======================================================================= Kiểm tra kết nối (chủ dự án 27/11/2026)
const CONN_STATE: Record<ConnCheck['state'], [string, MsgRef]> = { OK: ['ok', msg('Đã kết nối')], WAITING: ['warn', msg('Đang chờ số đo')], PROBLEM: ['err', msg('Cần xử lý')] }
const LINK_STATE: Record<string, [string, MsgRef]> = { ONLINE: ['ok', msg('Đang chạy')], OFFLINE: ['err', msg('Mất liên lạc')], NONE: ['err', msg('Chưa gán')] }
const DL_STATE: Record<string, [string, MsgRef]> = { ONLINE: ['ok', msg('Đã đọc được')], WAITING: ['warn', msg('Đang chờ lượt đọc')], ERROR: ['err', msg('Lỗi đọc')], OFFLINE: ['err', msg('Mất liên lạc')] }
const SENSOR_STATE: Record<string, [string, MsgRef]> = {
  OK: ['ok', msg('Có số đo')], LATE: ['warn', msg('Trễ số đo')], SUSPECT: ['warn', msg('Nghi vấn')], RAW_ONLY: ['warn', msg('Chỉ có số gốc')], NO_DATA: ['none', msg('Chưa có số đo')],
}
const clock = (iso: string | null | undefined) => iso ? new Date(iso).toLocaleTimeString() : '—'

/** Ô trạng thái một cảm biến (bước 4 + khung kiểm tra): nhãn + giá trị + giờ đo; lý do khi rê chuột. */
function SensorConn({ c, brief }: { c: ConnSensor; brief?: boolean }) {
  const [cls, label] = SENSOR_STATE[c.state] ?? ['none', msg('Chưa có số đo')]
  return <span className="conn-sensor" title={c.reason}><span className={'tag ' + cls}>{tx(label)}</span>
    {c.value != null && <span className="mono"> {soDo(c.value, c.unit)} {c.unit}</span>}
    {c.at && <span className="muted small"> · {clock(c.at)}</span>}
    {!brief && c.state !== 'OK' && c.state !== 'NO_DATA' && <span className="muted small"> · {c.reason}</span>}</span>
}

function ConnBanner({ conn }: { conn: ConnCheck }) {
  const [cls, label] = CONN_STATE[conn.state]
  return <div className={'conn-banner ' + cls} role="status"><span className="conn-dot" /><b>{tx('Kết nối')}: {tx(label)}</b><span className="grow">{conn.summary}</span>
    <span className="muted small">{tx('Tự cập nhật 10 giây · lúc {a}', { a: clock(conn.at) })}</span></div>
}

/**
 * Sau khi khai báo, AitoGSM đã kết nối được với datalogger và cảm biến chưa – ba tầng theo đúng đường đi của số liệu:
 * máy thu thập / USR-M300 → datalogger → từng cảm biến. Mỗi tầng một nhãn màu và lý do kèm việc cần làm.
 */
function ConnectionPanel({ conn }: { conn: ConnCheck | null }) {
  if (!conn) return <p className="muted">{tx('Đang kiểm tra kết nối…')}</p>
  return <section className="conn-check" aria-label={tx('Kiểm tra kết nối')}>
    <ConnBanner conn={conn} />
    {conn.dataloggers.map(d => {
      const ok = d.sensors.filter(s => s.state === 'OK').length
      const ls = LINK_STATE[d.link.state] ?? LINK_STATE.NONE, ds = DL_STATE[d.state] ?? DL_STATE.WAITING
      const ss: [string, MsgRef] = d.sensors.length > 0 && ok === d.sensors.length ? ['ok', msg('Đủ số đo')] : ok > 0 ? ['warn', msg('Thiếu số đo')] : ['none', msg('Chưa có số đo')]
      return <div key={d.dataloggerId} className="conn-logger">
        <ol className="conn-chain">
          <li className={ls[0]}><small>{d.link.kind === 'GATEWAY' ? 'USR-M300 / gateway' : tx('Máy thu thập')}</small>
            <b>{d.link.name ?? '—'}</b>{d.link.model && d.link.name && !d.link.name.includes(d.link.model) && <span className="muted small"> · {d.link.model}</span>}<span className={'tag ' + ls[0]}>{tx(ls[1])}</span><p>{d.link.reason}</p></li>
          <li className={ds[0]}><small>{tx('Datalogger')}</small><b>{d.model} · {d.serial.startsWith('CHUA-CO-') ? <span className="tag warn">{tx('Chưa có serial')}</span> : <span className="mono">{d.serial}</span>}</b>
            <span className={'tag ' + ds[0]}>{tx(ds[1])}</span><p>{d.reason}</p></li>
          <li className={ss[0]}><small>{tx('Cảm biến')}</small><b>{tx('{a}/{b} có số đo', { a: ok, b: d.sensors.length })}</b>
            <span className={'tag ' + ss[0]}>{tx(ss[1])}</span><p>{tx('Đo mỗi {a}', { a: cycleText(d.pollSeconds) })}</p></li>
        </ol>
        {d.sensors.length > 0 && <details open={d.sensors.length <= 16}><summary className="small">{tx('Từng cảm biến ({a})', { a: d.sensors.length })}</summary>
          <table className="grid small"><thead><tr><th>{tx('Cảm biến')}</th><th>{tx('Trạng thái')}</th><th>{tx('Ghi chú')}</th></tr></thead>
            <tbody>{d.sensors.map(s => <tr key={s.pointId}><td className="mono">{s.name}</td><td><SensorConn c={s} brief /></td>
              <td className="muted small">{s.state === 'OK' || s.state === 'NO_DATA' && s.reason === tx('Chưa có số đo') ? '' : s.reason}</td></tr>)}</tbody></table></details>}
      </div>
    })}
  </section>
}

function StepReview({ lib, p, tr, gws, loggers, transferOn, customers, projectId, conn }: StepProps & { customers: Customer[] }) {
  const all = loggers.flatMap(l => l.sensors)
  const warn: string[] = []
  if (!p.name.trim()) warn.push(tx('Chưa nhập tên dự án.'))
  if (p.customerId === 'NEW' && !p.newCustomer.trim()) warn.push(tx('Chưa nhập tên khách hàng mới.'))
  for (const l of loggers) {
    if (!l.serial.trim()) warn.push(tx('Datalogger {a} chưa có serial – lưu được, nhớ bổ sung serial ghi trên tem thiết bị.', { a: loggerShort(lib, l.profileCode) }))
    if (!l.conn.locked && isGw(l.conn.kind) && (!l.conn.gatewayKey || !l.conn.port)) warn.push(tx('{a} chưa chọn USR-M300 / cổng.', { a: l.serial }))
  }
  const names = all.map(s => s.name.trim())
  if (new Set(names).size !== names.length) warn.push(tx('Có hai cảm biến trùng tên.'))
  const nWait = all.filter(s => waiting(lib, s)).length
  const cust = p.customerId === 'NEW' ? p.newCustomer : customers.find(c => c.customerId === p.customerId)?.name
  return <>
    {projectId ? <ConnectionPanel conn={conn} /> : <p className="alert">{tx('Sau khi bấm Lưu, khung "Kiểm tra kết nối" hiện ở đây: máy thu thập → datalogger → từng cảm biến, tự cập nhật 10 giây.')}</p>}
    <dl>
      <dt>{tx('Dự án')}</dt><dd><b>{p.name}</b>{p.address ? ` · ${p.address}` : ''}</dd>
      <dt>{tx('Khách hàng')}</dt><dd>{cust}</dd>
      <dt>{tx('Tần suất quan trắc')}</dt><dd>{cycleText(p.interval)} · {tx('đo xong gửi luôn')}</dd>
      <dt>{tx('Truyền về cơ quan')}</dt><dd>{transferOn ? `${tr.protocol} · ${tr.agency} · ${tx('{a} cảm biến', { a: all.filter(s => s.tp.trim()).length })}` : tx('Không truyền')}</dd>
      <dt>USR-M300</dt><dd>{gws.length === 0 ? '—' : gws.map(g => g.name).join(', ')}</dd>
    </dl>
    <table className="grid">
      <thead><tr><th>{tx('Datalogger')}</th><th>{tx('Truyền tin')}</th><th>{tx('Cảm biến')}</th></tr></thead>
      <tbody>{loggers.map(l => <tr key={l.key}>
        <td>{lib.dataloggerTypes.find(t => t.profileCode === l.profileCode)?.model} · <span className="mono">{l.serial || '—'}</span>{!l.dataloggerId && <span className="tag"> {tx('Mới')}</span>}</td>
        <td>{l.conn.locked ? l.conn.locked : isGw(l.conn.kind) ? `${gws.find(g => g.key === l.conn.gatewayKey)?.name ?? '—'} · ${l.conn.port || '—'} · ${l.profileCode === ACE ? 'ID' : 'slave'} ${l.conn.slaveId}`
          : `${tx('Máy thu thập')} · ${l.conn.kind === 'ETHERNET' ? `${l.conn.host || '—'}:${l.conn.tcpPort || '—'} · slave ${l.conn.slaveId}` : PUSH[l.profileCode] ? `TCP ${l.conn.listenPort || '—'}` : l.conn.port || tx('gán sau')}`}</td>
        <td>{l.sensors.map(s => s.name).join(', ') || '—'}</td>
      </tr>)}</tbody></table>
    {nWait > 0 && <p className="small"><span className="tag warn">{tx('Chờ hệ số')}</span> {tx('{a} cảm biến chưa đủ hệ số/zero – vẫn thu số gốc, bổ sung sau bằng cách mở lại dự án.', { a: nWait })}</p>}
    {warn.length > 0 && <ul className="error">{[...new Set(warn)].map(w => <li key={w}>{w}</li>)}</ul>}
    <p className="muted small">{tx('Bấm Lưu: hệ thống ghi tất cả trong một lần – có lỗi thì không ghi gì và báo lỗi để sửa.')}</p>
  </>
}

// ======================================================================= Truyền dữ liệu về cơ quan – vận hành (QĐ chủ dự án 26/11/2026: mọi thao tác trong dự án)
/**
 * Trạng thái và thao tác của nơi nhận đã LƯU (TT 17/2021 Phụ lục III; TT 64/2025): đang tự gửi / tạm dừng, gián đoạn > 12 giờ phải báo cơ quan,
 * lỗi gần nhất, đã gửi đến, kiểm tra kết nối (không gửi số liệu), xem trước tệp, gửi lại khoảng, nhật ký. Cấu hình sửa ở các ô phía trên rồi Lưu dự án.
 */
function TransferOps({ project, setError }: { project: string; setError: (e: unknown) => void }) {
  const [r, setR] = useState<TransferRow | null | undefined>(undefined)
  const [preview, setPreview] = useState<{ records: number; files: { fileName: string; text: string }[] } | null>(null)
  const [logs, setLogs] = useState<TransferLogRow[] | null>(null)
  const [resend, setResend] = useState(false)
  const load = useCallback(async () => {
    try { setR((await api.transfers(project)).find(x => x.enabled) ?? null) } catch (e) { setError(e) }
  }, [project, setError])
  useEffect(() => { void load(); const t = window.setInterval(() => void load(), 30000); return () => window.clearInterval(t) }, [load])
  if (!r) return null
  return <div className="spaced">
    <div className="toolbar"><b className="grow">{tx('Vận hành truyền dữ liệu')}</b>
      {r.enabled ? <span className="tag ok">{tx('Đang tự gửi')}</span> : <span className="tag off">{tx('Tạm dừng')}</span>}</div>
    {r.gap12h && <div className="alert err">⚠ {tx('Gián đoạn quá 12 giờ chưa gửi được – theo Phụ lục III phải thông báo ngay cho cơ quan tiếp nhận bằng văn bản hoặc email (nguyên nhân, biện pháp khắc phục).')}</div>}
    {r.lastError && <div className="alert warn small">{tx('Lỗi lần gửi gần nhất: {a}', { a: r.lastError })}</div>}
    <dl className="kv-grid small">
      <dt>{tx('Ký hiệu')}</dt><dd className="mono">{r.provinceCode}_{r.facilityCode}</dd>
      <dt>{tx('Đã gửi số liệu đến')}</dt><dd>{fmtTime(r.sentUntil)}</dd>
      <dt>{tx('Gửi thành công gần nhất')}</dt><dd>{fmtTime(r.lastSuccessAt)}</dd>
      <dt>{tx('Cảm biến')}</dt><dd className="mono">{r.items.map(i => `${i.sensor} → ${i.stationCode}/${i.parameterCode}`).join(' · ') || '—'}</dd>
    </dl>
    <div className="actions left">
      <button type="button" className="small" onClick={async () => { try { const x = await api.testTransfer(project, r.destinationId); notify((x.ok ? '✓ ' : '✗ ') + x.message) } catch (e) { setError(e) } }}>{tx('Kiểm tra kết nối')}</button>
      <button type="button" className="small" onClick={async () => { try { setLogs(await api.transferLogs(project, r.destinationId)) } catch (e) { setError(e) } }}>{tx('Nhật ký')}</button>
      <details className="more"><summary className="button small" aria-label={tx('Khác')} title={tx('Khác')}>⋯</summary><div className="more-menu">
      <button type="button" className="small" onClick={async () => { try { setPreview(await api.previewTransfer(project, r.destinationId, 1)) } catch (e) { setError(e) } }}>{tx('Xem trước tệp')}</button>
      <button type="button" className="small" onClick={() => setResend(true)}>{tx('Gửi lại khoảng…')}</button></div></details>
    </div>
    {preview && <Modal title={tx('Xem trước – {a}', { a: r.name })} onClose={() => setPreview(null)} wide>
      <p className="muted small">{tx('Số liệu 1 giờ gần nhất: {a} bản ghi. Chỉ xem, KHÔNG gửi.', { a: preview.records })}</p>
      {preview.files.length === 0 ? <p className="muted">{tx('Chưa có số liệu trong 1 giờ qua.')}</p>
        : preview.files.map(f => <div key={f.fileName}><b className="mono small">{f.fileName}</b><pre className="code-box">{f.text}</pre></div>)}
    </Modal>}
    {logs && <Modal title={tx('Nhật ký truyền – {a}', { a: r.name })} onClose={() => setLogs(null)} wide>
      {logs.length === 0 ? <p className="muted">{tx('Chưa có lần gửi nào có số liệu.')}</p> : <div className="scroll"><table className="grid small">
        <thead><tr><th>{tx('Lúc')}</th><th>{tx('Loại')}</th><th>{tx('Kết quả')}</th><th className="right">{tx('Bản ghi')}</th><th>{tx('Khoảng số liệu')}</th><th>{tx('Tệp / lỗi')}</th></tr></thead>
        <tbody>{logs.map((l, i) => <tr key={i}>
          <td className="nowrap">{fmtTime(l.startedAt)}</td><td>{l.kind === 'AUTO' ? tx('Tự động') : l.kind === 'RESEND' ? tx('Gửi lại') : l.kind}</td>
          <td><span className={'tag ' + (l.status === 'OK' ? 'ok' : l.status === 'FAILED' ? 'err' : 'off')}>{l.status === 'OK' ? tx('Thành công') : l.status === 'FAILED' ? tx('Lỗi') : tx('Không có số liệu')}</span></td>
          <td className="right">{l.records}</td><td className="small nowrap">{fmtTime(l.periodFrom)} → {fmtTime(l.periodTo)}</td>
          <td className="mono small">{l.error ?? l.files}</td></tr>)}</tbody></table></div>}
    </Modal>}
    {resend && <ResendTransfer project={project} r={r} onClose={() => setResend(false)} onDone={load} />}
  </div>
}

function ResendTransfer({ project, r, onClose, onDone }: { project: string; r: TransferRow; onClose: () => void; onDone: () => Promise<void> }) {
  const local = (d: Date) => new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 16)
  const [from, setFrom] = useState(local(new Date(Date.now() - 3600000)))
  const [to, setTo] = useState(local(new Date()))
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)
  return <Modal title={tx('Gửi lại khoảng – {a}', { a: r.name })} onClose={onClose}>
    <form onSubmit={async e => {
      e.preventDefault(); setBusy(true); setError(null)
      try {
        const x = await api.resendTransfer(project, r.destinationId, new Date(from).toISOString(), new Date(to).toISOString())
        await onDone(); onClose()
        notify(x.status === 'OK' ? tx('Đã gửi lại {a} bản ghi.', { a: x.records }) : x.status === 'EMPTY' ? tx('Không có số liệu trong khoảng này.') : tx('Gửi lại lỗi: {a}', { a: x.error ?? '' }))
      } catch (x) { setError(x) } finally { setBusy(false) }
    }}>
      <p className="alert warn small">{tx('Chỉ dùng khi cơ quan yêu cầu gửi lại. Phụ lục III cấm truyền trùng – số liệu trong khoảng này có thể đã được gửi tự động.')}</p>
      <div className="grid2">
        <label>{tx('Từ')}<input type="datetime-local" value={from} onChange={e => setFrom(e.target.value)} required /></label>
        <label>{tx('Đến')}<input type="datetime-local" value={to} onChange={e => setTo(e.target.value)} required /></label>
      </div>
      <ErrorBox error={error} />
      <div className="actions"><button type="button" onClick={onClose}>{tx('Hủy')}</button><button className="primary" disabled={busy}>{tx('Gửi lại')}</button></div>
    </form>
  </Modal>
}
