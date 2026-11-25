import { lazy, Suspense, useCallback, useEffect, useMemo, useState } from 'react'
import { api, type InstallBody, type LibMethod, type LibMethodField, type LibSensorType, type PreviewRow, type Project, type SetupChannel, type SetupDatalogger, type SetupLibraryData,
  type SetupSensor, type SignalInputBody, type HistoryEntry, type ConnectionBody, type Discovery } from '../api'
import { msg, tx, type MsgRef } from '../lang/tx'
import { ErrorBox, Modal } from '../ui'
import { notify, showMenu, trashWithUndo, type MenuItem } from '../actions'
import { ConnectionFields, GatewayPanel } from './GatewayPanel'
import { so3 } from '../so'

const PickMap = lazy(() => import('../PickMap').then(m => ({ default: m.PickMap })))
const PROJECT_KEY = 'aito.project'

/** Số nhập kiểu Việt Nam: chấp nhận dấu phẩy thập phân; ô trống = null. */
const num = (s: string): number | null => { const t = s.trim().replace(',', '.'); if (!t) return null; const v = Number(t); return Number.isFinite(v) ? v : NaN }
const fmt = (v: number | null | undefined) => so3(v) // 3 chữ số thập phân toàn hệ thống
const chNum = (c: string) => { const n = Number(c); return Number.isFinite(n) ? n : 9999 }
/** Tên kế tiếp: PZ-01 → PZ-02 (giữ số chữ số). */
const nextName = (s: string) => s.replace(/(\d+)(?!.*\d)/, d => String(Number(d) + 1).padStart(d.length, '0'))

const KIND: Record<string, MsgRef> = { VW: msg('kênh dây rung'), AI: msg('kênh analog') }
/** Nhóm loại cảm biến (danh mục cấu trúc lại 25/11): A dây rung · B analog. */
const GROUPS: [string, MsgRef][] = [['VW', msg('A. Cảm biến dây rung')], ['ANALOG', msg('B. Cảm biến analog (4–20 mA, 0–10 V)')]]
const DIM_LABEL: Record<string, MsgRef> = { frequency: msg('Tần số'), temperature: msg('Nhiệt độ'), current: msg('Dòng'), voltage: msg('Điện áp') }

/**
 * Cài đặt › Thiết lập (QĐ 24/11/2026): Datalogger → kênh → Lắp cảm biến. Mỗi kênh khai báo HOÀN TẤT một lần Lưu
 * (loại, serial, dải đo, hệ số theo tờ Calibration, zero, tọa độ, đủ 3 ngưỡng). Kênh trống là bình thường – không báo.
 */
export function SensorSetup({ go }: { go: (r: string) => void }) {
  const [projects, setProjects] = useState<Project[] | null>(null)
  const [project, setProject] = useState(() => { try { return localStorage.getItem(PROJECT_KEY) ?? '' } catch { return '' } })
  const [lib, setLib] = useState<SetupLibraryData | null>(null)
  const [data, setData] = useState<SetupDatalogger[] | null>(null)
  const [open, setOpen] = useState<string | null>(null)
  const [addLogger, setAddLogger] = useState<Preset | null | false>(false)
  const [form, setForm] = useState<FormState | null>(null)
  const [editLogger, setEditLogger] = useState<SetupDatalogger | null>(null)
  const [history, setHistory] = useState<{ s: SetupSensor; d: SetupDatalogger } | null>(null)
  const [error, setError] = useState<unknown>(null)

  useEffect(() => {
    api.projects().then(p => { setProjects(p); if (!p.some(x => x.projectId === project) && p[0]) setProject(p[0].projectId) }, setError)
    api.setupLibrary().then(setLib, setError)
  }, []) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { try { if (project) localStorage.setItem(PROJECT_KEY, project) } catch { /* bỏ qua */ } }, [project])
  const load = useCallback(async () => {
    if (!project) return
    try { const d = await api.setup(project); setData(d); setError(null); setOpen(o => o && d.some(x => x.dataloggerId === o) ? o : d[0]?.dataloggerId ?? null) } catch (e) { setError(e) }
  }, [project])
  useEffect(() => { setData(null); void load() }, [load])

  const all = useMemo(() => (data ?? []).flatMap(d => d.sensors), [data])
  if (projects?.length === 0) return <section className="card">
    <h3>{tx('Bước 1 – Tạo dự án')}</h3><p>{tx('Chưa có dự án nào.')}</p><button className="primary" onClick={() => go('cai-dat/du-an')}>{tx('Tạo dự án')}</button></section>

  return (
    <>
      <div className="toolbar">
        {projects && projects.length > 1 && <select value={project} onChange={e => setProject(e.target.value)} aria-label={tx('Dự án')}>
          {projects.map(x => <option key={x.projectId} value={x.projectId}>{x.code} – {x.name}</option>)}</select>}
        <button type="button" className="small" onClick={() => go('cai-dat/du-an')}>{tx('+ Dự án mới')}</button>
        <span className="grow" />
        {project && lib && <button className="primary" onClick={() => setAddLogger(null)}>{tx('+ Thêm datalogger')}</button>}
      </div>
      <ErrorBox error={error} />
      {project && lib && <DiscoveryPanel project={project} lib={lib} refresh={data} onAdd={setAddLogger} onChanged={load} />}
      {project && <GatewayPanel project={project} onChanged={load} />}
      {data?.length === 0 && <section className="card">
        <h3>{tx('Bắt đầu thiết lập dự án')}</h3>
        <ol>
          <li><b>{tx('+ Thêm datalogger')}</b> {tx('– chọn loại, nhập serial và tên; hệ thống tự tạo đủ kênh.')}</li>
          <li>{tx('Bấm')} <b>{tx('Lắp cảm biến')}</b> {tx('ở từng kênh có cảm biến – điền một biểu mẫu, Lưu là xong kênh đó.')}</li>
          <li>{tx('Xong datalogger này thì thêm datalogger tiếp theo.')}</li>
        </ol>
      </section>}
      {data?.map((d, i) => <LoggerCard key={d.dataloggerId} d={d} index={i + 1} open={open === d.dataloggerId} onToggle={() => setOpen(open === d.dataloggerId ? null : d.dataloggerId)}
        onInstall={ch => lib && setForm(newForm('install', lib, d, ch))}
        onEdit={(s, mode) => setForm(editForm(mode, d, s))}
        onUnmount={async s => {
          if (!window.confirm(tx('Gỡ cảm biến {a} khỏi kênh? Kênh thành Trống, lịch sử số liệu giữ nguyên.', { a: s.name }))) return
          try { await api.unmountSensor(project, s.pointId); await load(); notify(tx('Đã gỡ {a} khỏi kênh.', { a: s.name })) } catch (e) { setError(e) }
        }}
        onDelete={async s => { try { await trashWithUndo('SENSOR', s.pointId, s.name, load) } catch (e) { setError(e) } }}
        onHistory={s => setHistory({ s, d })}
        onDeleteChannel={async ch => {
          if (!window.confirm(tx('Xóa kênh {a} khỏi datalogger?', { a: ch.code }))) return
          try {
            await api.deleteChannel(project, ch.channelId); await load()
            notify(tx('Đã xóa kênh {a}.', { a: ch.code }), async () => { await api.addChannel(project, d.dataloggerId, ch.code); await load() })
          } catch (e) { setError(e) }
        }}
        onAddChannel={async () => {
          const code = window.prompt(tx('Mã kênh mới (vd. 4):'))?.trim()
          if (!code) return
          try { await api.addChannel(project, d.dataloggerId, code); await load(); notify(tx('Đã thêm kênh {a}.', { a: code })) } catch (e) { setError(e) }
        }}
        onClearChannel={async ch => { try { await trashWithUndo('CHANNEL', ch.channelId, tx('{a} · kênh {b}', { a: `${d.model} ${d.serial}`, b: ch.code }), load) } catch (e) { setError(e) } }}
        onEditLogger={() => setEditLogger(d)}
        onDeleteLogger={async () => { try { await trashWithUndo('DATALOGGER', d.dataloggerId, `${d.model} · ${d.serial}`, load) } catch (e) { setError(e) } }} />)}
      {editLogger && <EditLogger d={editLogger} project={project} onClose={() => setEditLogger(null)} onDone={load} />}
      {history && lib && <HistoryDialog project={project} s={history.s} onClose={() => setHistory(null)}
        onRevert={det => { const f0 = editForm('edit', history.d, history.s); setHistory(null); setForm(applyDetail(f0, det, lib)) }} />}
      {addLogger !== false && lib && <AddLogger lib={lib} project={project} preset={addLogger} onClose={() => setAddLogger(false)}
        onDone={async (id, label) => {
          setAddLogger(false); await load(); setOpen(id)
          notify(tx('Đã thêm datalogger {a}.', { a: label }), async () => { const t = await api.trash('DATALOGGER', id); await api.purge(t.trashId, t.label); await load() })
        }} />}
      {form && lib && <SensorForm key={form.key} lib={lib} project={project} f={form} all={all} logger={data?.find(x => x.dataloggerId === form.logger) ?? null}
        onClose={() => setForm(null)}
        onSaved={async next => { await load(); setForm(next) }} />}
    </>
  )
}

// ======================================================================= Datalogger và bảng kênh
interface RowOps { onEdit: (s: SetupSensor, mode: Mode) => void; onUnmount: (s: SetupSensor) => void; onDelete: (s: SetupSensor) => void; onHistory: (s: SetupSensor) => void
  onClearChannel: (ch: SetupChannel) => void; onDeleteChannel: (ch: SetupChannel) => void; onAddChannel: () => void }
type Row = { k: 'sensor'; key: string; s: SetupSensor; first: number } | { k: 'free'; key: string; ch: SetupChannel; first: number }

/**
 * Bảng kênh của một datalogger. QĐ 24/11/2026: bấm chọn dòng → thanh thao tác hiện ngay trên bảng; chuột phải (hoặc nút ⋯) → menu;
 * phím Delete xóa dòng đang chọn, Enter mở Sửa / Lắp. Xóa kênh = dọn thứ đang có trên kênh (cảm biến hoặc số đọc thô) vào Thùng rác.
 */
function LoggerCard({ d, index, open, onToggle, onInstall, onEditLogger, onDeleteLogger, ...ops }: { d: SetupDatalogger; index: number; open: boolean; onToggle: () => void
  onInstall: (ch: SetupChannel) => void; onEditLogger: () => void; onDeleteLogger: () => void } & RowOps) {
  const [sel, setSel] = useState<string | null>(null)
  const rows = useMemo(() => {
    const out: Row[] = []
    for (const s of d.sensors) out.push({ k: 'sensor', key: s.pointId, s, first: Math.min(...s.signals.map(g => chNum(g.channelCode))) })
    for (const ch of d.channels) if (!ch.pointId) out.push({ k: 'free', key: ch.channelId, ch, first: chNum(ch.code) })
    return out.sort((a, b) => a.first - b.first)
  }, [d])
  const items = (r: Row): MenuItem[] => r.k === 'sensor'
    ? [{ label: tx('Sửa'), onClick: () => ops.onEdit(r.s, 'edit') }, { label: tx('Lịch sử thay đổi'), onClick: () => ops.onHistory(r.s) },
       { label: tx('Thay cảm biến'), onClick: () => ops.onEdit(r.s, 'replace') }, { label: tx('Chuyển kênh'), onClick: () => ops.onEdit(r.s, 'move') },
       { label: tx('Gỡ khỏi kênh'), onClick: () => ops.onUnmount(r.s) }, { label: tx('Xóa cảm biến'), danger: true, onClick: () => ops.onDelete(r.s) }]
    : [{ label: tx('Lắp cảm biến'), hidden: r.ch.legacy, onClick: () => onInstall(r.ch) },
       { label: tx('Xóa số liệu trên kênh'), danger: true, hidden: r.ch.raw.length === 0, onClick: () => ops.onClearChannel(r.ch) },
       { label: tx('Xóa kênh'), danger: true, onClick: () => ops.onDeleteChannel(r.ch) }]
  const primary = (r: Row) => r.k === 'sensor' ? ops.onEdit(r.s, 'edit') : !r.ch.legacy && onInstall(r.ch)
  const remove = (r: Row) => r.k === 'sensor' ? ops.onDelete(r.s) : r.ch.raw.length > 0 ? ops.onClearChannel(r.ch) : ops.onDeleteChannel(r.ch)
  const selRow = rows.find(r => r.key === sel)
  const headMenu = (x: number, y: number) => showMenu(x, y, [{ label: tx('Sửa datalogger'), onClick: onEditLogger }, { label: tx('Thêm kênh'), onClick: ops.onAddChannel },
    { label: tx('Xóa datalogger'), danger: true, onClick: onDeleteLogger }])
  return (
    <section className="card spaced">
      <div className="toolbar logger-head" role="button" tabIndex={0} onClick={onToggle} onKeyDown={e => e.key === 'Enter' && onToggle()}
        onContextMenu={e => { e.preventDefault(); headMenu(e.clientX, e.clientY) }}>
        <h3 className="grow">{open ? '▾' : '▸'} {tx('Datalogger {a}', { a: index })} · {d.typeName} · <span className="mono">{d.serial}</span>{d.station ? ` · ${d.station}` : ''}</h3>
        <span className="muted small">{tx('{a} kênh · {b} cảm biến', { a: d.channels.length, b: d.sensors.length })}</span>
        {!d.ready && <span className="tag warn small">{tx('Loại này chưa đọc được số liệu')}</span>}
        <button type="button" className="small" aria-label={tx('Thao tác')} onClick={e => { e.stopPropagation(); const b = e.currentTarget.getBoundingClientRect(); headMenu(b.left, b.bottom) }}>⋯</button>
      </div>
      {open && <>
        <div className="sel-bar">{selRow
          ? <><b>{selRow.k === 'sensor' ? `${selRow.s.name} (${tx('kênh')} ${selRow.s.signals.map(g => g.channelCode).join(', ')})` : tx('Kênh {a}', { a: selRow.ch.code })}</b>
            {items(selRow).filter(i => !i.hidden).map((i, k) => <button key={k} type="button" className={'small' + (i.danger ? ' danger' : '')} onClick={() => void i.onClick()}>{i.label}</button>)}</>
          : <span className="muted small">{tx('Bấm chọn một dòng (hoặc chuột phải) để thao tác: lắp, sửa, chuyển, gỡ, xóa. Phím Delete xóa dòng đang chọn.')}</span>}</div>
        <div className="scroll"><table className="grid setup-grid">
          <thead><tr><th>{tx('Kênh')}</th><th>{tx('Cảm biến')}</th><th>{tx('Loại · Serial')}</th><th className="right">{tx('Số đọc thô')}</th><th className="right">{tx('Giá trị')}</th><th></th></tr></thead>
          <tbody>{rows.map(r => <tr key={r.key} tabIndex={0} className={(sel === r.key ? 'sel ' : '') + (r.k === 'free' ? 'free' : '')}
            onClick={() => setSel(r.key)} onDoubleClick={() => primary(r)}
            onContextMenu={e => { e.preventDefault(); setSel(r.key); showMenu(e.clientX, e.clientY, items(r)) }}
            onKeyDown={e => {
              if (e.key === 'Delete') { e.preventDefault(); setSel(r.key); remove(r) }
              else if (e.key === 'Enter') { e.preventDefault(); primary(r) }
              else if (e.key === 'ArrowDown' || e.key === 'ArrowUp') { e.preventDefault(); const tr = (e.key === 'ArrowDown' ? e.currentTarget.nextElementSibling : e.currentTarget.previousElementSibling) as HTMLElement | null; tr?.focus(); tr?.click() }
            }}>
            {r.k === 'sensor' ? <SensorCells s={r.s} /> : <FreeCells ch={r.ch} />}
            <td className="nowrap" onClick={e => e.stopPropagation()}>
              {r.k === 'free' && !r.ch.legacy && <button className="small primary" onClick={() => onInstall(r.ch)}>{tx('Lắp cảm biến')}</button>}{' '}
              <button type="button" className="small" aria-label={tx('Thao tác')} onClick={e => { setSel(r.key); const b = e.currentTarget.getBoundingClientRect(); showMenu(b.left, b.bottom, items(r)) }}>⋯</button>
            </td>
          </tr>)}</tbody>
        </table></div>
      </>}
    </section>
  )
}

function SensorCells({ s }: { s: SetupSensor }) {
  const multi = s.signals.length > 1
  return <>
    <td className="mono">{s.signals.map(g => g.channelCode).join(', ')}</td>
    <td><b>{s.name}</b></td>
    <td>{s.typeName} · <span className="mono">{s.serial}</span><div className="muted small">{tx('Dải đo')} {fmt(s.rangeMin)}…{fmt(s.rangeMax)} {s.unit}</div></td>
    <td className="right mono small">{s.signals.map(g => <div key={g.code}>{multi ? `${g.label}: ` : ''}{fmt(g.raw)} {g.rawUnit ?? ''}{g.temperature != null ? ` · ${fmt(g.temperature)} °C` : ''}</div>)}</td>
    <td className="right mono">{s.signals.map(g => <div key={g.code} title={g.reason ?? ''}>{multi ? `${g.label}: ` : ''}<b>{fmt(g.value)}</b> {g.unit}
      {g.quality && g.quality !== 'VALID' && <span className="tag warn small"> {g.quality}</span>}</div>)}</td>
  </>
}

function FreeCells({ ch }: { ch: SetupChannel }) {
  const raw = ch.raw.filter(r => r.value != null)
  return <>
    <td className="mono">{ch.code}</td>
    <td className="muted">{ch.legacy ? tx('Đang dùng (khai báo cũ)') : ch.raw.length > 0 ? tx('Chưa lắp cảm biến – có số đọc thô') : tx('Trống')}</td>
    <td className="muted small">{tx(KIND[ch.kind ?? ''] ?? msg('Trống'))}</td>
    <td className="right mono small muted">{raw.map(r => <div key={r.measurementId}>{tx(DIM_LABEL[r.dimension] ?? msg('Khác'))}: {fmt(r.value)} {r.unit}</div>)}</td>
    <td />
  </>
}

// ======================================================================= Phát hiện thiết bị (máy thu thập tự dò – QĐ 24/11 điểm 4)
/** Điền sẵn hộp "Thêm datalogger" từ thiết bị vừa phát hiện. */
interface Preset { profileCode: string; conn: ConnectionBody; note: string }
const DISMISS_KEY = 'aito.setup.discovery.dismissed'
const discKey = (x: Discovery) => `${x.machineId}|${x.port}|${x.unitId}|${x.baudRate}|${x.parity}`
const hex4 = (n: number) => `0x${n.toString(16).toUpperCase().padStart(4, '0')}`
const commOf = (x: Discovery): ConnectionBody => ({ via: 'COLLECTOR', port: x.port, slaveId: x.unitId, baudRate: x.baudRate, parity: x.parity.toUpperCase(), stopBits: x.stopBits,
  machineId: x.machineId })
const commText = (x: Discovery) => `${x.port} · ${x.baudRate} 8${x.parity[0]}${x.stopBits} · slave ${x.unitId}`

/**
 * Máy thu thập tự dò cổng COM (chỉ đọc) và báo thiết bị chưa khai → "Thêm" mở hộp Thêm datalogger đã điền sẵn loại + cổng/baud/slave.
 * Datalogger chưa có cổng hoặc đang mất cổng → "Gán vào …" (máy thu thập tự đăng ký, không cần mã – QĐ 25/11). "Bỏ qua" chỉ ẩn trên trình duyệt này.
 */
function DiscoveryPanel({ project, lib, refresh, onAdd, onChanged }: { project: string; lib: SetupLibraryData; refresh: unknown; onAdd: (p: Preset) => void; onChanged: () => Promise<void> }) {
  const [list, setList] = useState<Discovery[]>([])
  const [hidden, setHidden] = useState<string[]>(() => { try { return JSON.parse(localStorage.getItem(DISMISS_KEY) ?? '[]') as string[] } catch { return [] } })
  const [error, setError] = useState<unknown>(null)
  const fetchList = useCallback(() => { api.discoveries(project).then(setList, () => setList([])) }, [project])
  useEffect(() => { fetchList(); const t = window.setInterval(fetchList, 30000); return () => window.clearInterval(t) }, [fetchList, refresh])
  const hide = (k: string) => { const h = [...hidden, k].slice(-200); setHidden(h); try { localStorage.setItem(DISMISS_KEY, JSON.stringify(h)) } catch { /* bỏ qua */ } }
  const show = list.filter(x => !hidden.includes(discKey(x)))
  if (show.length === 0) return null
  return <section className="card">
    <h3>{tx('Phát hiện thiết bị')}</h3>
    <p className="muted small">{tx('Máy thu thập tự dò các cổng COM (chỉ đọc, không ghi vào thiết bị). Bấm Gán hoặc Thêm là máy đó bắt đầu đọc thiết bị cho dự án – không cần mã kết nối.')}</p>
    <ErrorBox error={error} />
    <table><tbody>
      {show.map(x => {
        const type = x.profileCode ? lib.dataloggerTypes.find(t => t.profileCode === x.profileCode) : undefined
        return <tr key={discKey(x)}>
          <td><b>{type?.nameVi ?? tx('Thiết bị Modbus chưa nhận dạng')}</b>
            <div className="muted small">{commText(x)} · {tx('máy thu thập {a}', { a: x.collectorName })}{x.projectCode ? ` (${tx('đang thuộc dự án {a}', { a: x.projectCode })})` : ` (${tx('chưa gán')})`} · MachineID {hex4(x.machineIdRegister)}{x.firmware != null ? ` · FW ${hex4(x.firmware)}` : ''}</div>
            {x.lost.map(l => <div key={l.dataloggerId} className="small">{l.code === 'NO_PORT'
              ? tx('Datalogger {a} chưa có cổng – có thể chính là thiết bị này.', { a: l.serial })
              : tx('Có thể là datalogger {a} đang mất kết nối ở {b}.', { a: l.serial, b: l.port ?? '—' })}</div>)}</td>
          <td className="actions">
            {x.lost.map(l => <button key={l.dataloggerId} className="primary" onClick={async () => {
              try {
                await api.updateDatalogger(project, l.dataloggerId, { serial: null, stationName: null, channels: null, connection: commOf(x) })
                await onChanged(); fetchList(); notify(tx('Đã gán {a} vào datalogger {b} – số liệu về trong khoảng 1 phút.', { a: x.port, b: l.serial }))
              } catch (e) { setError(e) }
            }}>{tx('Gán vào {a}', { a: l.serial })}</button>)}
            {type?.ready && <button className={x.lost.length ? '' : 'primary'} onClick={() => onAdd({ profileCode: type.profileCode, conn: commOf(x),
              note: tx('Phát hiện tại {a} (máy thu thập {b}). Nhập serial ghi trên tem thiết bị.', { a: commText(x), b: x.collectorName }) })}>{tx('Thêm')}</button>}
            {!type && <span className="muted small">{tx('Chưa có trong thư viện')}</span>}
            <button type="button" onClick={() => hide(discKey(x))}>{tx('Bỏ qua')}</button>
          </td>
        </tr>
      })}
    </tbody></table>
  </section>
}

/** Gửi phương thức kết nối khi có nội dung: gateway, hoặc máy thu thập có nhập cổng COM. Bỏ trống cổng = không đổi. */
function connToSend(type: string | null, c: ConnectionBody): ConnectionBody | null {
  if (type === ACE) return c.via === 'WECON' && c.gatewayId ? { ...c, slaveId: c.slaveId ?? 1, baudRate: c.baudRate ?? 38400, parity: c.parity ?? 'NONE', stopBits: c.stopBits ?? 1,
    dimensions: c.dimensions ?? ['frequency', 'temperature'] } : null
  if (type !== 'SENECA_Z8AI_R02') return null
  if (c.via === 'WECON') return c
  const port = c.port?.trim()
  return port ? { ...c, port, slaveId: c.slaveId ?? 1, baudRate: c.baudRate ?? 38400, parity: c.parity ?? 'NONE', stopBits: c.stopBits ?? 1 } : null
}

const ACE = 'ACE_ADL200A_R01'

// ======================================================================= Thêm datalogger
function AddLogger({ lib, project, preset, onClose, onDone }: { lib: SetupLibraryData; project: string; preset: Preset | null; onClose: () => void
  onDone: (id: string, label: string) => Promise<void> }) {
  const ready = lib.dataloggerTypes.filter(t => t.ready)
  const [type, setType] = useState(preset?.profileCode ?? ready[0]?.profileCode ?? '')
  const t = lib.dataloggerTypes.find(x => x.profileCode === type)
  const [serial, setSerial] = useState('')
  const [name, setName] = useState('')
  const [channels, setChannels] = useState(String(t?.defaultChannels ?? 8))
  const [conn, setConn] = useState<ConnectionBody>(preset?.conn ?? { via: 'COLLECTOR' })
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)
  return <Modal title={tx('Thêm datalogger')} onClose={onClose}>
    <form onSubmit={async e => {
      e.preventDefault(); setBusy(true); setError(null)
      try { const r = await api.addDatalogger(project, { profileCode: type, serial: serial.trim(), stationName: name.trim(), channels: num(channels), connection: connToSend(type, conn) }); await onDone(r.dataloggerId, `${t?.model ?? ''} · ${serial.trim()}`) }
      catch (x) { setError(x) } finally { setBusy(false) }
    }}>
      {preset && <p className="small">{preset.note}</p>}
      <label>{tx('Loại datalogger')}<select value={type} onChange={e => { setType(e.target.value); setChannels(String(lib.dataloggerTypes.find(x => x.profileCode === e.target.value)?.defaultChannels ?? 8)) }}>
        {lib.dataloggerTypes.map(x => <option key={x.profileCode} value={x.profileCode} disabled={!x.ready}>{x.nameVi}{x.ready ? '' : ` – ${tx('chưa sẵn sàng')}`}</option>)}</select></label>
      <label>{tx('Serial (ghi trên tem thiết bị)')}<input value={serial} onChange={e => setSerial(e.target.value)} required maxLength={64} /></label>
      <label>{tx('Tên / trạm (vd. Trạm đập chính)')}<input value={name} onChange={e => setName(e.target.value)} required maxLength={80} /></label>
      <label>{tx('Số kênh')}<input type="number" min={1} max={64} value={channels} onChange={e => setChannels(e.target.value)} required /></label>
      {(type === 'SENECA_Z8AI_R02' || type === ACE) && <ConnectionFields project={project} value={conn} onChange={setConn} ace={type === ACE} />}
      {t?.channelKind === 'VW' && type !== ACE && <p className="small"><b>{tx('Số liệu lấy về')}:</b> {tx('Tần số dây rung (Hz) + nhiệt độ (°C) – mặc định.')}</p>}
      <p className="muted small">{tx('Hệ thống tự tạo đủ kênh. Kênh không lắp cảm biến để Trống – bình thường.')}</p>
      <ErrorBox error={error} />
      <div className="actions"><button type="button" onClick={onClose}>{tx('Hủy')}</button><button className="primary" disabled={busy || !t?.ready}>{tx('Thêm')}</button></div>
    </form>
  </Modal>
}

// ======================================================================= Biểu mẫu cảm biến (lắp / sửa / thay / chuyển)
type Mode = 'install' | 'edit' | 'replace' | 'move'
/** r0 luôn là digit (gửi máy chủ); r0In/r0Unit chỉ để nhập: theo digit hoặc theo Hz (tự đổi digit = Hz²/1000). */
interface SigForm { code: string; label: string; role?: string; r0In?: string; r0Unit?: 'digit' | 'Hz'; channelId: string; coef: Record<string, string>; r0: string; t0: string; dir: string; y: string; o: string; r: string }
/** brand/model: bộ chọn Hãng → Model → Công thức (QĐ 25/11/2026); brand '' = chưa xác định (tự suy từ công thức), OTHER = "Khác" (công thức chung). */
interface FormState { key: number; mode: Mode; logger: string; pointId: string | null; brand: string; model: string; name: string; type: string; quantity: string; unit: string; method: string; serial: string
  lo: string; hi: string; lat: string; lon: string; elev: string; sigs: SigForm[] }

let formKey = 0
const s2 = (v: number | null | undefined) => v == null ? '' : String(v)
const PU = 'PU_KPA'
/** Ô hệ số của công thức + ô thêm của đại lượng (mực nước: đơn vị áp lực theo phiếu, cao độ đặt đầu đo) – QĐ 26/11/2026 Q1a. */
function fieldsOf(t: LibSensorType, quantity: string, method: LibMethod): LibMethodField[] {
  const q = t.quantities.find(x => x.code === quantity)
  return [...method.fields, ...(q?.extraFields && !(q.nativeMethods ?? []).includes(method.code) ? q.extraFields : [])]
}
/** Ô PU_KPA mặc định theo đơn vị phiếu của model (vd. ACE kg/cm²), không có → kPa. */
function defaultPu(lib: SetupLibraryData, unit: string | undefined): string {
  const p = lib.pressureUnits.find(x => x.unit === unit) ?? lib.pressureUnits.find(x => x.unit === 'kPa')
  return p ? String(p.kpa) : '1'
}

// ---- Hãng → Model → Công thức
const OTHER = 'OTHER'
const modelOf = (lib: SetupLibraryData, brand: string, model: string) => lib.brands.find(b => b.code === brand)?.models.find(m => m.code === model)
/** Loại cảm biến chọn được: theo model của hãng, hoặc mọi loại (Khác). */
function typesFor(lib: SetupLibraryData, brand: string, model: string, allowed: LibSensorType[]): LibSensorType[] {
  if (brand === OTHER || !brand) return allowed
  const m = modelOf(lib, brand, model)
  return m ? allowed.filter(t => m.sensorTypes.includes(t.code)) : []
}
/** Công thức chọn được: của model (đúng thứ tự model) hoặc công thức chung không thuộc hãng nào (Khác). */
function methodsFor(lib: SetupLibraryData, brand: string, model: string, t: LibSensorType): LibMethod[] {
  if (brand === OTHER || !brand) return t.methods.filter(m => !m.brand)
  const md = modelOf(lib, brand, model)
  return md ? md.methods.map(c => t.methods.find(m => m.code === c)).filter((m): m is LibMethod => !!m) : []
}
/** Suy hãng/model từ loại + công thức đang lưu (Sửa, khôi phục lịch sử); không khớp model nào → Khác. */
function withBrand(f: FormState, lib: SetupLibraryData): FormState {
  if (f.brand) return f
  for (const b of lib.brands) for (const m of b.models)
    if (m.sensorTypes.includes(f.type) && m.methods.includes(f.method)) return { ...f, brand: b.code, model: m.code }
  return { ...f, brand: OTHER, model: '' }
}
/** Chọn model: loại đầu tiên dùng được, công thức đầu tiên của model, đơn vị mặc định theo phiếu hãng. */
function pickModel(lib: SetupLibraryData, f: FormState, brand: string, model: string, allowed: LibSensorType[], logger: SetupDatalogger | null): Partial<FormState> {
  const ts = typesFor(lib, brand, model, allowed)
  const t = ts.find(x => x.code === f.type) ?? ts[0]
  if (!t) return { brand, model }
  const md = modelOf(lib, brand, model)
  const q = t.quantities.find(x => x.code === f.quantity) ?? t.quantities[0]
  const ms = methodsFor(lib, brand, model, t)
  const unit = md && q.units.includes(md.defaultUnit) ? md.defaultUnit : q.units.includes(f.unit) ? f.unit : q.units[0]
  return { brand, model, type: t.code, quantity: q.code, unit, method: ms[0]?.code ?? t.methods[0].code,
    ...(t.code !== f.type ? { lo: s2(q.ranges[0]?.[0]), hi: s2(q.ranges[0]?.[1]),
      sigs: logger ? blankSigs(t, logger, logger.channels.find(c => c.channelId === f.sigs[0]?.channelId) ?? null) : f.sigs } : {}) }
}

function blankSigs(t: LibSensorType, d: SetupDatalogger, start: SetupChannel | null): SigForm[] {
  const free = d.channels.filter(c => !c.pointId && !c.legacy).sort((a, b) => chNum(a.code) - chNum(b.code))
  const from = start ? free.findIndex(c => c.channelId === start.channelId) : 0
  const pickFrom = [...free.slice(Math.max(0, from)), ...free.slice(0, Math.max(0, from))]
  return t.signals.map((s, i) => ({ code: s.code, label: s.labelVi, role: s.role ?? '', channelId: pickFrom[i]?.channelId ?? '', coef: {}, r0: '', t0: '', dir: '>', y: '', o: '', r: '' }))
}

function newForm(mode: Mode, lib: SetupLibraryData, d: SetupDatalogger, ch: SetupChannel, prev?: FormState): FormState {
  const fit = lib.sensorTypes.filter(t => t.signals.every(s => s.kind === 'VW' ? ch.kind === 'VW' : ch.kind === 'AI'))
  // Kênh dây rung: chọn Hãng → Model trước (mặc định theo cảm biến vừa lắp, hoặc hãng đầu tiên); kênh analog: nhóm Khác (theo dải đo)
  const brand = ch.kind !== 'VW' ? OTHER : prev?.brand || lib.brands[0]?.code || OTHER
  const model = brand === OTHER ? '' : prev?.brand === brand && prev.model ? prev.model
    : lib.brands.find(b => b.code === brand)?.models.find(m => m.sensorTypes.some(c => fit.some(t => t.code === c)))?.code ?? ''
  const ts = typesFor(lib, brand, model, fit)
  const t = (prev && ts.find(x => x.code === prev.type)) ?? ts[0] ?? fit[0] ?? lib.sensorTypes[0]
  const q = (prev && t.quantities.find(x => x.code === prev.quantity)) ?? t.quantities[0]
  const ms = methodsFor(lib, brand, model, t)
  const md = modelOf(lib, brand, model)
  const unit = prev?.unit && q.units.includes(prev.unit) ? prev.unit : md && q.units.includes(md.defaultUnit) ? md.defaultUnit : q.units[0]
  return {
    key: ++formKey, mode, logger: d.dataloggerId, pointId: null, brand, model, name: prev ? nextName(prev.name) : '', type: t.code, quantity: q.code, unit,
    method: prev?.method && ms.some(m => m.code === prev.method) ? prev.method : (ms[0] ?? t.methods[0]).code, serial: '', lo: prev?.lo ?? s2(q.ranges[0]?.[0]), hi: prev?.hi ?? s2(q.ranges[0]?.[1]),
    lat: prev?.lat ?? '', lon: prev?.lon ?? '', elev: '',
    sigs: blankSigs(t, d, ch).map((g, i) => prev ? { ...g, dir: prev.sigs[i]?.dir ?? '>', y: prev.sigs[i]?.y ?? '', o: prev.sigs[i]?.o ?? '', r: prev.sigs[i]?.r ?? '' } : g),
  }
}

function editForm(mode: Mode, d: SetupDatalogger, s: SetupSensor): FormState {
  return {
    key: ++formKey, mode, logger: d.dataloggerId, pointId: s.pointId, brand: '', model: '', name: s.name, type: s.type, quantity: s.quantity, unit: s.unit, method: s.method,
    serial: mode === 'replace' ? '' : s.serial, lo: s2(s.rangeMin), hi: s2(s.rangeMax), lat: s2(s.lat), lon: s2(s.lon), elev: s2(s.elevation),
    sigs: s.signals.map(g => ({
      code: g.code, label: g.label, channelId: g.channelId, coef: mode === 'replace' ? {} : Object.fromEntries(Object.entries(g.coefficients).map(([k, v]) => [k, String(v)])),
      r0: mode === 'replace' ? '' : s2(g.zeroR0), t0: mode === 'replace' ? '' : s2(g.zeroT0), dir: g.direction ?? '>', y: s2(g.yellow), o: s2(g.orange), r: s2(g.red),
    })),
  }
}

function SensorForm({ lib, project, f: init, all, logger, onClose, onSaved }: { lib: SetupLibraryData; project: string; f: FormState; all: SetupSensor[]; logger: SetupDatalogger | null
  onClose: () => void; onSaved: (next: FormState | null) => Promise<void> }) {
  const [f, setF] = useState(() => withBrand(init, lib))
  const [preview, setPreview] = useState<PreviewRow[] | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const set = (p: Partial<FormState>) => { setF(x => ({ ...x, ...p })); setPreview(null) }
  const setSig = (i: number, p: Partial<SigForm>) => { setF(x => ({ ...x, sigs: x.sigs.map((g, j) => j === i ? { ...g, ...p } : g) })); setPreview(null) }
  const type = lib.sensorTypes.find(t => t.code === f.type)!
  const q = type.quantities.find(x => x.code === f.quantity) ?? type.quantities[0]
  const method: LibMethod = type.methods.find(m => m.code === f.method) ?? type.methods[0]
  const md = modelOf(lib, f.brand, f.model)
  const methodChoices = (() => { const ms = methodsFor(lib, f.brand, f.model, type); return ms.some(m => m.code === method.code) ? ms : [method, ...ms] })()
  const fixed = f.mode === 'replace' || f.mode === 'move'   // QĐ 24/11/2026: Sửa được mọi trường; đổi loại chỉ trong cùng cấu trúc tín hiệu
  const showCoef = f.mode !== 'move'
  const showThreshold = f.mode === 'install' || f.mode === 'edit'
  const showLocation = f.mode === 'install' || f.mode === 'edit'
  const allTypesForChannel = useMemo(() => {
    const sig = (t: LibSensorType) => t.signals.map(x => `${x.code}:${x.kind}`).join('|')
    if (f.mode === 'edit') return lib.sensorTypes.filter(t => sig(t) === sig(init.mode === 'edit' ? lib.sensorTypes.find(x => x.code === init.type)! : t))
    if (!logger || f.mode !== 'install') return lib.sensorTypes
    return lib.sensorTypes.filter(t => t.signals.every(s => s.kind === 'VW' ? logger.channels.some(c => c.kind === 'VW') : logger.channels.some(c => c.kind === 'AI')))
  }, [lib, logger, f.mode])
  const freeChannels = (kind: string, own: string) => (logger?.channels ?? []).filter(c => (c.channelId === own || (!c.pointId && !c.legacy) || (f.pointId && c.pointId === f.pointId))
    && (kind === 'VW' ? c.kind === 'VW' : c.kind === 'AI')).sort((a, b) => chNum(a.code) - chNum(b.code))

  const vwAllowed = allTypesForChannel.some(t => t.group === 'VW')
  const typeChoices = (() => { const ts = typesFor(lib, f.brand, f.model, allTypesForChannel); return ts.some(t => t.code === type.code) ? ts : [type, ...ts] })()
  const method0 = type.methods.find(m => m.code === init.method) ?? method
  const fields = fieldsOf(type, q.code, method)
  const body = (): InstallBody => bodyOf(f, method, fields)

  const save = async (andNext: boolean) => {
    setBusy(true); setError(null)
    try {
      const b = body()
      if (f.mode === 'install') {
        const r = await api.installSensor(project, f.logger, b)
        notify(tx('Đã lắp {a}.', { a: b.name }), async () => { const t = await api.trash('SENSOR', r.pointId); await api.purge(t.trashId, t.label); await onSaved(null) })
      }
      else if (f.mode === 'edit') {
        await api.updateSensor(project, f.pointId!, { lat: b.lat, lon: b.lon, elevation: b.elevation, signals: b.signals, name: b.name, serial: b.serial, sensorType: b.sensorType,
          quantity: b.quantity, unit: b.unit, method: b.method, rangeMin: b.rangeMin, rangeMax: b.rangeMax })
        const prev = bodyOf(init, method0, fieldsOf(lib.sensorTypes.find(t => t.code === init.type) ?? type, init.quantity, method0))
        notify(tx('Đã lưu {a}.', { a: f.name }), async () => {
          await api.updateSensor(project, f.pointId!, { lat: prev.lat, lon: prev.lon, elevation: prev.elevation, signals: prev.signals, name: prev.name, serial: prev.serial,
            sensorType: prev.sensorType, quantity: prev.quantity, unit: prev.unit, method: prev.method, rangeMin: prev.rangeMin, rangeMax: prev.rangeMax })
          await onSaved(null)
        })
      }
      else if (f.mode === 'replace') await api.replaceSensor(project, f.pointId!, { serial: b.serial, signals: b.signals })
      else {
        await api.moveSensor(project, f.pointId!, { signals: b.signals.map(s => ({ code: s.code, channelId: s.channelId })) })
        notify(tx('Đã chuyển kênh {a}.', { a: f.name }), async () => {
          await api.moveSensor(project, f.pointId!, { signals: init.sigs.map(s => ({ code: s.code, channelId: s.channelId })) }); await onSaved(null) })
      }
      let next: FormState | null = null
      if (andNext && logger) {
        const used = new Set(f.sigs.map(g => g.channelId))
        const nextCh = logger.channels.filter(c => !c.pointId && !c.legacy && !used.has(c.channelId) && chNum(c.code) > Math.max(...f.sigs.map(g => chNum(logger.channels.find(x => x.channelId === g.channelId)?.code ?? '0'))))
          .sort((a, b) => chNum(a.code) - chNum(b.code))[0]
        if (nextCh) next = newForm('install', lib, { ...logger, channels: logger.channels.map(c => used.has(c.channelId) ? { ...c, pointId: 'x' } : c) }, nextCh, f)
      }
      await onSaved(next)
    } catch (e) { setError(e) } finally { setBusy(false) }
  }

  const title = f.mode === 'install' ? tx('Lắp cảm biến') : f.mode === 'edit' ? tx('Sửa cảm biến {a}', { a: f.name }) : f.mode === 'replace' ? tx('Thay cảm biến {a}', { a: f.name }) : tx('Chuyển kênh – {a}', { a: f.name })
  const others = all.filter(s => s.pointId !== f.pointId && s.lat != null && s.lon != null).map(s => ({ name: s.name, lat: s.lat!, lon: s.lon! }))
  /** Đơn vị hệ số: mực nước tính từ áp lực phiếu → hệ số theo đơn vị áp lực của phiếu (ô PU_KPA), còn lại theo đơn vị kỹ thuật. */
  const unitOf = (u: string, g?: SigForm) => u.replace('{u}', fields.some(x => x.name === PU) && g
    ? lib.pressureUnits.find(p => String(p.kpa) === g.coef[PU])?.unit ?? '?' : f.unit)

  return <Modal title={title} onClose={onClose} wide>
    <form className="sensor-form" onSubmit={e => { e.preventDefault(); void save(false) }}>
      {f.mode !== 'move' && <fieldset><legend>{tx('Cảm biến')}</legend><div className="grid3">
        {f.mode === 'install' && <label>{tx('Tên cảm biến')}<input value={f.name} onChange={e => set({ name: e.target.value })} required maxLength={40} placeholder="PZ-01" /></label>}
        {vwAllowed && <label>{tx('Hãng')}<select value={f.brand} disabled={fixed} onChange={e => {
          const b = e.target.value
          const m = b === OTHER ? '' : lib.brands.find(x => x.code === b)?.models.find(x => typesFor(lib, b, x.code, allTypesForChannel).length > 0)?.code ?? ''
          set(pickModel(lib, f, b, m, allTypesForChannel, logger))
        }}>{lib.brands.map(b => <option key={b.code} value={b.code}>{b.nameVi}</option>)}<option value={OTHER}>{tx('Khác (công thức chung)')}</option></select></label>}
        {vwAllowed && f.brand !== OTHER && <label>{tx('Model')}<select value={f.model} disabled={fixed} required onChange={e => set(pickModel(lib, f, f.brand, e.target.value, allTypesForChannel, logger))}>
          {!md && <option value="">{tx('Chọn…')}</option>}
          {(lib.brands.find(b => b.code === f.brand)?.models ?? []).filter(m => typesFor(lib, f.brand, m.code, allTypesForChannel).length > 0)
            .map(m => <option key={m.code} value={m.code}>{m.nameVi}</option>)}</select></label>}
        <label>{tx('Loại cảm biến')}<select value={f.type} disabled={fixed} onChange={e => {
          const t = lib.sensorTypes.find(x => x.code === e.target.value)!; const qq = t.quantities[0]
          const ms = methodsFor(lib, f.brand, f.model, t)
          set({ type: t.code, quantity: qq.code, unit: md && qq.units.includes(md.defaultUnit) ? md.defaultUnit : qq.units[0], method: (ms[0] ?? t.methods[0]).code,
            lo: s2(qq.ranges[0]?.[0]), hi: s2(qq.ranges[0]?.[1]),
            sigs: logger ? blankSigs(t, logger, logger.channels.find(c => c.channelId === f.sigs[0]?.channelId) ?? null) : f.sigs })
        }}>{GROUPS.map(([g, label]) => typeChoices.some(t => t.group === g) &&
          <optgroup key={g} label={tx(label)}>{typeChoices.filter(t => t.group === g).map(t => <option key={t.code} value={t.code}>{t.nameVi}</option>)}</optgroup>)}
          {typeChoices.filter(t => !GROUPS.some(([g]) => g === t.group)).map(t => <option key={t.code} value={t.code}>{t.nameVi}</option>)}</select></label>
        {(f.mode === 'install' || f.mode === 'replace') && <label>{f.mode === 'replace' ? tx('Serial cảm biến MỚI') : tx('Serial')}
          <input value={f.serial} onChange={e => set({ serial: e.target.value })} required maxLength={64} /></label>}
        {f.mode === 'edit' && <label>{tx('Tên cảm biến')}<input value={f.name} onChange={e => set({ name: e.target.value })} required maxLength={40} /></label>}
        {f.mode === 'edit' && <label>{tx('Serial (sửa nếu nhập nhầm)')}<input value={f.serial} onChange={e => set({ serial: e.target.value })} required maxLength={64} /></label>}
        {type.quantities.length > 1 && <label>{tx('Đại lượng')}<select value={f.quantity} disabled={fixed} onChange={e => {
          const qq = type.quantities.find(x => x.code === e.target.value)!
          const pu = qq.extraFields?.some(x => x.name === PU) ? defaultPu(lib, md?.defaultUnit) : null
          set({ quantity: qq.code, unit: qq.units[0], lo: s2(qq.ranges[0]?.[0]), hi: s2(qq.ranges[0]?.[1]),
            ...(pu ? { sigs: f.sigs.map(g => g.role === 'AUX' || g.coef[PU] ? g : { ...g, coef: { ...g.coef, [PU]: pu } }) } : {}) })
        }}>{type.quantities.filter(x => !x.onlyMethods || x.code === f.quantity || methodChoices.some(m => x.onlyMethods!.includes(m.code)))
          .map(x => <option key={x.code} value={x.code}>{x.labelVi}</option>)}</select></label>}
        <label>{tx('Đơn vị kỹ thuật')}<select value={f.unit} disabled={fixed} onChange={e => set({ unit: e.target.value })}>{q.units.map(u => <option key={u}>{u}</option>)}</select></label>
        <label>{tx('Dải đo')}<span className="row-line">
          <select value="" disabled={fixed} onChange={e => { const r = q.ranges[Number(e.target.value)]; if (r) set({ lo: s2(r[0]), hi: s2(r[1]) }) }} aria-label={tx('Dải đo có sẵn')}>
            <option value="">{tx('Chọn…')}</option>{q.ranges.map((r, i) => <option key={i} value={i}>{r[0]}…{r[1]} {f.unit}</option>)}</select>
          <input className="num" value={f.lo} disabled={fixed} onChange={e => set({ lo: e.target.value })} required aria-label={tx('Nhỏ nhất')} />…
          <input className="num" value={f.hi} disabled={fixed} onChange={e => set({ hi: e.target.value })} required aria-label={tx('Lớn nhất')} /></span></label>
        <label>{tx('Công thức quy đổi')}<select value={f.method} disabled={fixed} onChange={e => set({ method: e.target.value })}>
          {methodChoices.map(m => <option key={m.code} value={m.code}>{m.name}</option>)}</select></label>
        {md && md.presets.length > 0 && !fixed && <label>{tx('Dải đo của đầu đo (điền hệ số theo bảng hãng)')}<select value="" onChange={e => {
          const p = md.presets[Number(e.target.value)]
          if (p) set({ sigs: f.sigs.map(g => g.role === 'AUX' ? g : { ...g, coef: { ...g.coef, ...Object.fromEntries(Object.entries(p.coefficients).map(([k, v]) => [k, String(v)])) } }) })
        }}><option value="">{tx('Chọn…')}</option>{md.presets.map((p, i) => <option key={p.labelVi} value={i}>{p.labelVi}</option>)}</select></label>}
      </div><p className="muted small mono">{method.formula}</p>
      {method.brand && <p className="small">{tx('Nhập hệ số ĐÚNG như phiếu hiệu chuẩn của hãng (cùng ký hiệu, cùng dấu) – hệ thống tự áp chiều tính và dấu của hãng.')}</p>}
      {md?.noteVi && <p className="muted small">{md.noteVi}</p>}</fieldset>}

      {f.sigs.map((g, i) => {
        const sd = type.signals.find(s => s.code === g.code)
        const kind = sd?.kind ?? 'AI'
        const role = sd?.role ?? ''
        const coefHere = showCoef && role !== 'AUX', thrHere = showThreshold && role === ''
        return <fieldset key={g.code}><legend>{type.signals.length > 1 ? g.label : tx('Đấu nối, hệ số, ngưỡng')}</legend><div className="grid3">
          {role === 'AUX' && <p className="muted small span3">{tx('Dây phụ: chỉ chọn kênh – số đọc được lấy trung bình cùng dây 1 (hệ số, zero, ngưỡng nhập ở dây 1).')}</p>}
          {role === 'AUX_CAL' && <p className="muted small span3">{tx('Cảm biến chuẩn đặt ở điểm ổn định: nhập hệ số và zero riêng; kết quả lún = cảm biến đo − cảm biến chuẩn.')}</p>}
          {type.extras === 'BELOW' && i > 0 && <p className="muted small span3">{tx('Kết quả đoạn này = chuyển vị cộng dồn từ đoạn 1 (dưới cùng) tới đoạn này.')}</p>}
          {(f.mode === 'install' || f.mode === 'move') && <label>{tx('Kênh')}<select value={g.channelId} onChange={e => setSig(i, { channelId: e.target.value })} required>
            <option value="">{tx('Chọn kênh…')}</option>
            {freeChannels(kind, g.channelId).map(c => <option key={c.channelId} value={c.channelId}>{tx('Kênh {a}', { a: c.code })}</option>)}</select></label>}
          {coefHere && fields.map(x => x.name === PU
            ? <label key={x.name}>{tx('Đơn vị áp lực theo phiếu')} *<select value={g.coef[PU] ?? ''} required onChange={e => setSig(i, { coef: { ...g.coef, [PU]: e.target.value } })}>
                <option value="">{tx('Chọn…')}</option>{lib.pressureUnits.map(p => <option key={p.unit} value={String(p.kpa)}>{p.unit}</option>)}</select></label>
            : <label key={x.name}>{x.name}{x.required ? ' *' : ''} <span className="muted small">{unitOf(x.unit, g)}</span>
            <input className="num" value={g.coef[x.name] ?? ''} onChange={e => setSig(i, { coef: { ...g.coef, [x.name]: e.target.value } })} required={x.required} /></label>)}
          {coefHere && fields.some(x => x.name === PU) && <p className="muted small span3">{tx('Mực nước = áp lực đổi ra kPa × 0,10197 (m/kPa) + H. H là cao độ đặt đầu đo (m); để trống H thì kết quả là cột nước trên đầu đo.')}</p>}
          {kind === 'VW' && role !== 'AUX' && <p className="muted small span3">{tx('Datalogger gửi lên tần số dây rung (Hz) và nhiệt độ (°C). Tờ hiệu chuẩn của hãng tính theo digit = Hz² ÷ 1000 (ví dụ 2 500 Hz = 6 250 digit) – hệ thống tự đổi.')}</p>}
          {kind === 'AI' && <p className="muted small span3">{tx('Datalogger gửi lên dòng điện (mA) hoặc điện áp (V); hệ thống đổi theo dải đo của cảm biến.')}</p>}
          {kind === 'TH' && <p className="muted small span3">{tx('Datalogger gửi lên nhiệt độ (°C) đọc từ nhiệt điện trở của kênh dây rung.')}</p>}
          {coefHere && method.requiresZero && (method.code === 'VW_PERIOD_K'
            ? <label>{tx('Số đọc zero P₀ (chu kỳ × 10⁷)')} *<input className="num" value={g.r0} onChange={e => setSig(i, { r0: e.target.value })} required /></label>
            : <label>{tx('Số đọc zero R₀')} *
              <span className="row-inline">
                <input className="num" value={g.r0In ?? g.r0} required onChange={e => {
                  const v = e.target.value, n = num(v)
                  setSig(i, { r0In: v, r0: (g.r0Unit ?? 'digit') === 'Hz' ? (n == null ? '' : String(Math.round(n * n / 1000 * 1000) / 1000)) : v })
                }} />
                <select value={g.r0Unit ?? 'digit'} aria-label={tx('Đơn vị số đọc zero')} onChange={e => {
                  const u = e.target.value as 'digit' | 'Hz', d = num(g.r0)
                  setSig(i, { r0Unit: u, r0In: d == null ? '' : u === 'Hz' ? String(Math.round(Math.sqrt(d * 1000) * 100) / 100) : g.r0 })
                }}><option value="digit">digit</option><option value="Hz">Hz</option></select>
              </span>
              <span className="muted small">{num(g.r0) == null ? '' : (g.r0Unit ?? 'digit') === 'Hz'
                ? tx('= {a} digit', { a: g.r0 }) : tx('≈ {a} Hz', { a: (Math.round(Math.sqrt(num(g.r0)! * 1000) * 100) / 100).toLocaleString() })}</span></label>)}
          {coefHere && method.requiresZero && <>
            <label>{tx('Nhiệt độ lúc zero T₀ (°C)')}<input className="num" value={g.t0} onChange={e => setSig(i, { t0: e.target.value })} /></label>
            <label>&nbsp;<button type="button" className="small" disabled={!g.channelId} onClick={async () => {
              try { const x = await api.channelLatest(project, g.channelId); if (x.digit == null) { setError(tx('Kênh chưa có số đọc.')); return }
                const d = String(Math.round(x.digit * 1000) / 1000)
                setSig(i, { r0: d, r0In: (g.r0Unit ?? 'digit') === 'Hz' ? String(Math.round(Math.sqrt(x.digit * 1000) * 100) / 100) : d,
                  t0: x.temperature == null ? g.t0 : String(Math.round(x.temperature * 100) / 100) }) } catch (e) { setError(e) }
            }}>{tx('Lấy số đọc hiện tại')}</button></label></>}
          {thrHere && <>
            <label>{tx('Cảnh báo khi giá trị')}<select value={g.dir} onChange={e => setSig(i, { dir: e.target.value })}>
              <option value=">">{tx('lớn hơn ngưỡng')}</option><option value="<">{tx('nhỏ hơn ngưỡng')}</option></select></label>
            <label className="lv-y">{tx('Vàng')} *<input className="num" value={g.y} onChange={e => setSig(i, { y: e.target.value })} required /></label>
            <label className="lv-o">{tx('Cam')} *<input className="num" value={g.o} onChange={e => setSig(i, { o: e.target.value })} required /></label>
            <label className="lv-r">{tx('Đỏ')} *<input className="num" value={g.r} onChange={e => setSig(i, { r: e.target.value })} required /></label></>}
        </div></fieldset>
      })}

      {showLocation && <fieldset><legend>{tx('Vị trí')}</legend><div className="grid3">
        <label>{tx('Vĩ độ')} *<input className="num" value={f.lat} onChange={e => set({ lat: e.target.value })} required placeholder="21.0285" /></label>
        <label>{tx('Kinh độ')} *<input className="num" value={f.lon} onChange={e => set({ lon: e.target.value })} required placeholder="105.8542" /></label>
        <label>{tx('Cao độ (m)')}<input className="num" value={f.elev} onChange={e => set({ elev: e.target.value })} /></label>
      </div>
        <Suspense fallback={<div className="pick-map" />}><PickMap lat={num(f.lat)} lon={num(f.lon)} others={others}
          onPick={(la, lo) => set({ lat: String(la), lon: String(lo) })} /></Suspense></fieldset>}

      {(f.mode === 'install' || f.mode === 'edit' || f.mode === 'replace') && <fieldset><legend>{tx('Kiểm tra')}</legend>
        <button type="button" className="small" disabled={busy} onClick={async () => {
          setError(null); try { setPreview(await api.previewSensor(project, body())) } catch (e) { setError(e) } }}>{tx('Tính thử với số đọc hiện tại')}</button>
        {preview && <table className="grid small"><tbody>{preview.map(p => <tr key={p.code}>
          {type.signals.length > 1 && <td>{type.signals.find(s => s.code === p.code)?.labelVi}</td>}
          <td className="mono">{p.raw == null ? tx('Chưa có số đọc') : `${fmt(p.raw)} ${p.rawUnit ?? ''}${p.digit != null ? ` (${fmt(p.digit)} digit)` : ''}${p.temperature != null ? ` · ${fmt(p.temperature)} °C` : ''}`}</td>
          <td>→</td>
          <td className="mono"><b>{fmt(p.value)}</b> {p.unit}</td>
          <td>{p.value == null ? <span className="muted small">{p.reason}</span>
            : p.inRange === false ? <span className="tag warn">{tx('Ngoài dải đo – kiểm tra hệ số / zero')}</span> : <span className="tag ok">{tx('Trong dải đo')}</span>}</td>
        </tr>)}</tbody></table>}
      </fieldset>}

      <ErrorBox error={error} />
      <div className="actions">
        <button type="button" onClick={onClose}>{tx('Hủy')}</button>
        {f.mode === 'install' && <button type="button" disabled={busy} onClick={() => void save(true)}>{tx('Lưu và sang kênh tiếp →')}</button>}
        <button className="primary" disabled={busy}>{f.mode === 'move' ? tx('Chuyển') : f.mode === 'replace' ? tx('Thay') : tx('Lưu')}</button>
      </div>
    </form>
  </Modal>
}

// ======================================================================= Thư viện (chỉ xem – lập sẵn bằng lập trình)
export function SetupLibraryView() {
  const [lib, setLib] = useState<SetupLibraryData | null>(null)
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { api.setupLibrary().then(setLib, setError) }, [])
  return <>
    <ErrorBox error={error} />
    <p className="muted small">{tx('Thư viện do AITOGY lập sẵn bằng lập trình. Khi thiết lập chỉ cần chọn đúng loại; cần thêm loại mới thì báo bộ phận kỹ thuật.')}</p>
    {lib && <>
      <section className="card"><h3>{tx('Loại datalogger')}</h3><table className="grid small">
        <thead><tr><th>{tx('Loại')}</th><th>{tx('Số kênh')}</th><th>{tx('Loại kênh')}</th><th>{tx('Trạng thái')}</th></tr></thead>
        <tbody>{lib.dataloggerTypes.map(d => <tr key={d.profileCode}><td>{d.nameVi}</td><td>{d.defaultChannels}</td><td>{tx(KIND[d.channelKind] ?? msg('Khác'))}</td>
          <td>{d.ready ? <span className="tag ok">{tx('Sẵn sàng')}</span> : <span className="tag warn">{d.notReadyReason}</span>}</td></tr>)}</tbody></table></section>
      <section className="card spaced"><h3>{tx('Loại cảm biến')}</h3><table className="grid small">
        <thead><tr><th>{tx('Loại')}</th><th>{tx('Tín hiệu')}</th><th>{tx('Đại lượng · đơn vị')}</th><th>{tx('Công thức')}</th></tr></thead>
        <tbody>{GROUPS.flatMap(([g, label]) => [<tr key={'g-' + g}><th colSpan={4} style={{ textAlign: 'left' }}>{tx(label)}</th></tr>,
          ...lib.sensorTypes.filter(t => t.group === g).map(t => <tr key={t.code}><td>{t.nameVi}</td><td>{t.signals.map(s => s.labelVi).join(', ')}</td>
          <td>{t.quantities.map(q => `${q.labelVi} (${q.units.join(', ')})`).join('; ')}</td>
          <td>{t.methods.map(m => <div key={m.code}>{m.name}<div className="muted mono small">{m.formula}</div></div>)}</td></tr>)])}</tbody></table></section>
    </>}
  </>
}

/** Thân yêu cầu từ trạng thái biểu mẫu (dùng cho Lưu và cho Hoàn tác = gửi lại bản trước). */
function bodyOf(f: FormState, method: LibMethod, fields: LibMethodField[]): InstallBody {
  return {
    name: f.name.trim(), sensorType: f.type, quantity: f.quantity, unit: f.unit, method: f.method, serial: f.serial.trim(), rangeMin: num(f.lo), rangeMax: num(f.hi),
    lat: num(f.lat), lon: num(f.lon), elevation: num(f.elev),
    signals: f.sigs.map((g): SignalInputBody => {
      const aux = g.role === 'AUX'
      return {
        code: g.code, channelId: g.channelId || null,
        coefficients: aux ? {} : Object.fromEntries(fields.filter(x => (g.coef[x.name] ?? '').trim() !== '').map(x => [x.name, num(g.coef[x.name]) ?? NaN])),
        zeroR0: method.requiresZero && !aux ? num(g.r0) : null, zeroT0: method.requiresZero && !aux ? num(g.t0) : null,
        direction: g.dir, yellow: num(g.y), orange: num(g.o), red: num(g.r),
      }
    }),
  }
}

function EditLogger({ d, project, onClose, onDone }: { d: SetupDatalogger; project: string; onClose: () => void; onDone: () => Promise<void> }) {
  const init = { serial: d.serial, station: d.station ?? '', channels: String(d.channels.length) }
  const conn0: ConnectionBody = d.transport === 'WECON' && d.connection
    ? { via: 'WECON', gatewayId: String(d.connection.gatewayId ?? ''), port: String(d.connection.port ?? 'COM2'), slaveId: Number(d.connection.slaveId ?? 1),
        baudRate: Number(d.connection.baudRate ?? 9600), parity: String(d.connection.parity ?? 'NONE'), stopBits: Number(d.connection.stopBits ?? 1),
        ...(Array.isArray(d.connection.dimensions) ? { dimensions: d.connection.dimensions as string[] } : {}) }
    : d.connection?.port
      ? { via: 'COLLECTOR', port: String(d.connection.port), slaveId: Number(d.connection.unitId ?? 1), baudRate: Number(d.connection.baudRate ?? 38400),
          parity: String(d.connection.parity ?? 'None').toUpperCase(), stopBits: Number(d.connection.stopBits ?? 1),
          sourceIdentityId: typeof d.connection.sourceIdentityId === 'string' ? d.connection.sourceIdentityId : null,
          pollSeconds: Number(d.connection.pollSeconds ?? 60) }
      : { via: 'COLLECTOR' }
  const [conn, setConn] = useState<ConnectionBody>(conn0)
  const [v, setV] = useState(init)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const dirty = v.serial !== init.serial || v.station !== init.station || v.channels !== init.channels || JSON.stringify(conn) !== JSON.stringify(conn0)
  const send = (x: typeof init, c: ConnectionBody) => api.updateDatalogger(project, d.dataloggerId, { serial: x.serial.trim(), stationName: x.station.trim(), channels: num(x.channels),
    connection: (d.profileCode === 'SENECA_Z8AI_R02' || d.profileCode === ACE) && JSON.stringify(c) !== JSON.stringify(conn0) ? (connToSend(d.profileCode, c) ?? { via: c.via }) : null })
  return <Modal title={tx('Sửa datalogger')} onClose={onClose} dirty={dirty}>
    <form onSubmit={async e => {
      e.preventDefault(); setBusy(true); setError(null)
      try { await send(v, conn); await onDone(); onClose(); notify(tx('Đã lưu datalogger.'), async () => { await send(init, conn0); await onDone() }) }
      catch (x) { setError(x) } finally { setBusy(false) }
    }}>
      <label>{tx('Serial (sửa nếu nhập nhầm)')}<input value={v.serial} onChange={e => setV({ ...v, serial: e.target.value })} required maxLength={64} /></label>
      <label>{tx('Tên / trạm (vd. Trạm đập chính)')}<input value={v.station} onChange={e => setV({ ...v, station: e.target.value })} required maxLength={80} /></label>
      <label>{tx('Số kênh')}<input type="number" min={1} max={64} value={v.channels} onChange={e => setV({ ...v, channels: e.target.value })} required /></label>
      <p className="muted small">{tx('Bớt kênh chỉ được với kênh chưa từng nối cảm biến/số liệu.')}</p>
      {(d.profileCode === 'SENECA_Z8AI_R02' || d.profileCode === ACE) && <ConnectionFields project={project} value={conn} onChange={setConn} ace={d.profileCode === ACE} />}
      <ErrorBox error={error} />
      <div className="actions"><button type="button" onClick={onClose}>{tx('Hủy')}</button><button className="primary" disabled={busy || !dirty}>{tx('Lưu')}</button></div>
    </form>
  </Modal>
}

const ACTION: Record<string, MsgRef> = {
  'setup.sensor.install': msg('Lắp cảm biến'), 'setup.sensor.update': msg('Sửa'), 'setup.sensor.replace': msg('Thay cảm biến'),
  'setup.sensor.move': msg('Chuyển kênh'), 'setup.sensor.remove': msg('Gỡ khỏi kênh'), 'trash.delete': msg('Xóa'), 'trash.restore': msg('Khôi phục'),
}
type Detail = Record<string, unknown>
/** Đọc trường của nhật ký không phân biệt hoa/thường (nhật ký cũ ghi PascalCase, mới ghi camelCase). */
const pick = (o: Detail | null | undefined, k: string): unknown => o ? Object.entries(o).find(([x]) => x.toLowerCase() === k.toLowerCase())?.[1] : undefined
const str = (v: unknown) => v == null ? '' : String(v)

function HistoryDialog({ project, s, onClose, onRevert }: { project: string; s: SetupSensor; onClose: () => void; onRevert: (d: Detail) => void }) {
  const [rows, setRows] = useState<HistoryEntry[] | null>(null)
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { api.sensorHistory(project, s.pointId).then(setRows, setError) }, [project, s.pointId])
  return <Modal title={tx('Lịch sử thay đổi – {a}', { a: s.name })} onClose={onClose} wide>
    <ErrorBox error={error} />
    {rows?.length === 0 && <p className="muted">{tx('Chưa có thay đổi nào.')}</p>}
    {rows && rows.length > 0 && <table className="grid small"><thead><tr><th>{tx('Lúc')}</th><th>{tx('Người')}</th><th>{tx('Thao tác')}</th><th>{tx('Nội dung')}</th><th></th></tr></thead>
      <tbody>{rows.map((r, i) => {
        const d = r.detail
        const sig = (pick(d, 'signals') as Detail[] | undefined) ?? []
        const parts = [str(pick(d, 'name')), str(pick(d, 'serial')), pick(d, 'unit') ? `${str(pick(d, 'rangeMin'))}…${str(pick(d, 'rangeMax'))} ${str(pick(d, 'unit'))}` : '',
          ...sig.map(g => [pick(g, 'code') ? `${str(pick(g, 'code'))}:` : '', pick(g, 'coefficients') ? JSON.stringify(pick(g, 'coefficients')) : '',
            pick(g, 'red') != null ? tx('ngưỡng {a}/{b}/{c}', { a: str(pick(g, 'yellow')), b: str(pick(g, 'orange')), c: str(pick(g, 'red')) }) : ''].filter(Boolean).join(' '))]
          .filter(Boolean)
        return <tr key={i}><td className="nowrap">{new Date(r.at).toLocaleString()}</td><td>{r.actor}</td><td>{ACTION[r.action] ? tx(ACTION[r.action]) : r.action}</td>
          <td className="mono small">{parts.join(' · ')}</td>
          <td>{(r.action === 'setup.sensor.install' || r.action === 'setup.sensor.update') && d && i > 0
            && <button type="button" className="small" onClick={() => onRevert(d)}>{tx('Quay về bản này')}</button>}</td></tr>
      })}</tbody></table>}
    <p className="muted small">{tx('"Quay về bản này" mở biểu mẫu Sửa với các giá trị của bản đó – kiểm tra rồi bấm Lưu.')}</p>
  </Modal>
}

/** Điền biểu mẫu Sửa từ một bản trong lịch sử (chỉ những gì bản đó ghi). */
function applyDetail(f: FormState, d: Detail, lib: SetupLibraryData): FormState {
  const t = str(pick(d, 'type')); const type = lib.sensorTypes.find(x => x.code === t)
  const sig = (pick(d, 'signals') as Detail[] | undefined) ?? []
  const n = (k: string) => pick(d, k) == null ? undefined : str(pick(d, k))
  return {
    ...f, key: ++formKey, name: n('name') ?? f.name, serial: n('serial') ?? f.serial, type: type ? t : f.type, quantity: n('quantity') ?? f.quantity, unit: n('unit') ?? f.unit,
    method: n('method') ?? f.method, lo: n('rangeMin') ?? f.lo, hi: n('rangeMax') ?? f.hi, lat: n('lat') ?? f.lat, lon: n('lon') ?? f.lon, elev: n('elevation') ?? f.elev,
    sigs: f.sigs.map(g => {
      const h = sig.find(x => str(pick(x, 'code')) === g.code)
      if (!h) return g
      const coef = (pick(h, 'coefficients') as Record<string, number> | undefined) ?? {}
      return { ...g, coef: Object.fromEntries(Object.entries(coef).map(([k, v]) => [k, String(v)])), r0: str(pick(h, 'zeroR0')), t0: str(pick(h, 'zeroT0')),
        dir: str(pick(h, 'direction')) || g.dir, y: str(pick(h, 'yellow')), o: str(pick(h, 'orange')), r: str(pick(h, 'red')) }
    }),
  }
}
