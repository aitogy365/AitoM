import { useCallback, useContext, useEffect, useState } from 'react'
import { api, http, type MeasurementDef, type Project } from '../api'
import { LangContext } from '../i18n'
import { useSharedProject } from '../nav'
import { ErrorBox } from '../ui'

// Nền phân tích – dự báo (FC_001; G1-DOT1/03 §4): Cài đặt › Dự án › "Phân tích – dự báo". Chỉ AITOGY dùng (máy chủ kiểm quyền).
// Hồ sơ công trình · Vai trò chuỗi · Nhật ký tải – thi công · Điểm đo định kỳ · Nhập số liệu định kỳ (mẫu Excel VN) · Kỳ đo trắc địa.
const T = {
  vi: {
    project: 'Dự án', tStruct: 'Công trình', tRole: 'Vai trò chuỗi', tLoad: 'Nhật ký tải – thi công', tPoint: 'Điểm đo định kỳ', tEntry: 'Nhập số liệu định kỳ', tEpoch: 'Kỳ đo trắc địa',
    intro: 'Khai báo một lần cho các bài toán phân tích – dự báo (lún nền đắp/Asaoka, lún công trình, hố đào, đập). Không sửa số liệu gốc; mọi thay đổi có lịch sử.',
    kind: 'Loại công trình', name: 'Tên', datum: 'Hệ cao độ (vd. Hòn Dấu – VN-2000)', crs: 'Hệ tọa độ (EPSG…)', add: 'Thêm', save: 'Lưu', rev: 'phiên bản', edit: 'Sửa (phiên bản mới)',
    none: 'Chưa có.', meas: 'Phép đo', role: 'Vai trò', sign: 'Dấu', group: 'Nhóm / mặt cắt', baseline: 'Mốc tham chiếu (đã duyệt)', noBase: '— không —', remove: 'Bỏ',
    signHelp: '+1: giữ nguyên dấu; −1: đổi dấu về quy ước Platform (lún + xuống).', evKind: 'Loại sự kiện', start: 'Bắt đầu', end: 'Kết thúc', value: 'Giá trị', unit: 'Đơn vị', note: 'Ghi chú',
    code: 'Mã điểm', ptype: 'Loại điểm', roles: 'Đại lượng đo', created: 'Đã tạo điểm', dec: 'Dấu thập phân', comma: 'Dấu phẩy (12,5)', dot: 'Dấu chấm (12.5)', dfmt: 'Kiểu ngày',
    paste: 'Dán từ Excel theo mẫu: Ngày đo | Mã điểm | Cao độ (m) | Độ lún tích lũy (mm) | Chiều cao đắp (m) | Giai đoạn | Ghi chú (bỏ dòng tiêu đề, cột STT có thể giữ hoặc bỏ).',
    preview: 'Xem trước', commit: 'Ghi vào dự án', row: 'Dòng', field: 'Cột', msg: 'Lỗi', at: 'Thời điểm', exists: 'đã có', errors: (n: number) => `${n} lỗi – sửa rồi xem trước lại`,
    ok: (n: number, e: number) => `${n} giá trị hợp lệ${e ? `, ${e} giá trị đã có (ghi lại = bỏ qua nếu trùng)` : ''}.`, done: (a: number, r: number) => `Đã ghi ${a} giá trị${r ? `, ${r} bị từ chối` : ''}.`,
    stages: 'Cột "Giai đoạn" chỉ để tham khảo – khai báo giai đoạn tải ở thẻ Nhật ký tải.', method: 'Phương pháp đo', src: 'Nguồn bình sai', software: 'Phần mềm',
    epPaste: 'Dán: Mã điểm | Cao độ H (m) | σH (mm) – cao độ đã bình sai của kỳ đo.', epAt: 'Thời điểm kỳ đo', points: 'Số điểm',
    tAttr: 'Thuộc tính điểm', attrHelp: 'Tọa độ phẳng x/y (m, cùng hệ tọa độ), cao độ z (m), mặt cắt, khoảng cách tới mép hố đào / trục đập (m), lý trình, vùng (thân/nền/vai) – dùng cho lún lệch, mặt phẳng nghiêng, mặt cắt, gradient thấm.',
    section: 'Mặt cắt', offsetM: 'Khoảng cách (m)', chainage: 'Lý trình', zone: 'Vùng', mode: 'Mẫu bảng', modeSettle: 'Mẫu lún (Ngày | Mã điểm | Cao độ | Lún | Chiều cao đắp | Giai đoạn | Ghi chú)',
    modeGeneric: 'Mẫu chung (Ngày | Mã điểm | Vai trò | Giá trị) – mực nước, chuyển vị, áp lực, nhiệt độ, mưa…', saved: 'Đã lưu',
    kinds: { DAM_GRAVITY: 'Đập bê tông trọng lực', DAM_RCC: 'Đập RCC', DAM_ARCH: 'Đập vòm', DAM_EARTH: 'Đập đất', DAM_ROCKFILL: 'Đập đá đổ', DAM_CFRD: 'Đập CFRD', EXCAVATION: 'Hố đào sâu',
      EMBANKMENT_SOFT_GROUND: 'Nền đắp trên đất yếu', BUILDING: 'Nhà cao tầng', INDUSTRIAL: 'Nhà máy / nhà công nghiệp', EQUIPMENT_FOUNDATION: 'Móng thiết bị', TANK: 'Bồn bể', SILO: 'Silo' } as Record<string, string>,
    roleNames: { SETTLEMENT: 'Lún (mm, + xuống)', MARK_ELEVATION: 'Cao độ mốc (m)', EMBANKMENT_HEIGHT: 'Chiều cao đắp (m)', EXCAVATION_DEPTH: 'Chiều sâu đào (m)', LOAD: 'Tải trọng',
      RESERVOIR_UP: 'Mực nước thượng lưu', RESERVOIR_DOWN: 'Mực nước hạ lưu', GROUNDWATER: 'Nước ngầm', PORE_PRESSURE: 'Áp lực nước lỗ rỗng', HEAD: 'Cao độ cột nước',
      AIR_TEMP: 'Nhiệt độ không khí', CONCRETE_TEMP: 'Nhiệt độ bê tông', RAIN: 'Mưa', BAROMETRIC: 'Khí áp', DISP_X: 'Chuyển vị X', DISP_Y: 'Chuyển vị Y', DISP_Z: 'Chuyển vị Z', WALL_DISP: 'Chuyển vị tường' } as Record<string, string>,
    evKinds: { FILL: 'Đắp', HOLD: 'Giữ tải', UNLOAD: 'Dỡ tải', EXCAVATE: 'Đào', SUPPORT: 'Lắp chống / neo', DEWATER: 'Hạ nước', LOAD: 'Tải trọng' } as Record<string, string>,
    ptypes: { SURVEY_MARK: 'Mốc trắc địa', SETTLEMENT_PLATE: 'Bàn đo lún', PLUMB: 'Quả dọi', WATER_GAUGE: 'Thước nước', OTHER: 'Khác' } as Record<string, string>,
  },
  en: {
    project: 'Project', tStruct: 'Structure', tRole: 'Series roles', tLoad: 'Load / construction log', tPoint: 'Periodic survey points', tEntry: 'Periodic data entry', tEpoch: 'Survey epochs',
    intro: 'Declared once for all analysis and forecasting problems (embankment/Asaoka, structure settlement, excavation, dam). Original data is never changed; every change keeps history.',
    kind: 'Structure type', name: 'Name', datum: 'Height datum (e.g. Hon Dau – VN-2000)', crs: 'Coordinate system (EPSG…)', add: 'Add', save: 'Save', rev: 'revision', edit: 'Edit (new revision)',
    none: 'None yet.', meas: 'Measurement', role: 'Role', sign: 'Sign', group: 'Group / section', baseline: 'Reference (approved)', noBase: '— none —', remove: 'Remove',
    signHelp: '+1: keep sign; −1: flip to the Platform convention (settlement + downward).', evKind: 'Event type', start: 'Start', end: 'End', value: 'Value', unit: 'Unit', note: 'Note',
    code: 'Point code', ptype: 'Point type', roles: 'Measured quantities', created: 'Point created', dec: 'Decimal separator', comma: 'Comma (12,5)', dot: 'Dot (12.5)', dfmt: 'Date format',
    paste: 'Paste from Excel using the template: Date | Point code | Elevation (m) | Cumulative settlement (mm) | Fill height (m) | Stage | Note (no header row; an index column may be kept or removed).',
    preview: 'Preview', commit: 'Write to project', row: 'Row', field: 'Column', msg: 'Error', at: 'Time', exists: 'exists', errors: (n: number) => `${n} errors – fix and preview again`,
    ok: (n: number, e: number) => `${n} valid values${e ? `, ${e} already stored (re-writing identical values is skipped)` : ''}.`, done: (a: number, r: number) => `${a} values written${r ? `, ${r} rejected` : ''}.`,
    stages: 'The "Stage" column is for reference only – declare load stages in the load log tab.', method: 'Survey method', src: 'Adjustment source', software: 'Software',
    epPaste: 'Paste: Point code | Height H (m) | σH (mm) – adjusted heights of the epoch.', epAt: 'Epoch time', points: 'Points',
    tAttr: 'Point attributes', attrHelp: 'Plane coordinates x/y (m, same CRS), elevation z (m), section, distance to the excavation edge / dam axis (m), chainage, zone (body/foundation/abutment) – used for differential settlement, tilt plane, profile, seepage gradient.',
    section: 'Section', offsetM: 'Distance (m)', chainage: 'Chainage', zone: 'Zone', mode: 'Table template', modeSettle: 'Settlement template (Date | Point | Elevation | Settlement | Fill height | Stage | Note)',
    modeGeneric: 'Generic template (Date | Point | Role | Value) – water level, displacement, pressure, temperature, rain…', saved: 'Saved',
    kinds: { DAM_GRAVITY: 'Concrete gravity dam', DAM_RCC: 'RCC dam', DAM_ARCH: 'Arch dam', DAM_EARTH: 'Earth dam', DAM_ROCKFILL: 'Rockfill dam', DAM_CFRD: 'CFRD', EXCAVATION: 'Deep excavation',
      EMBANKMENT_SOFT_GROUND: 'Embankment on soft ground', BUILDING: 'High-rise building', INDUSTRIAL: 'Factory / industrial building', EQUIPMENT_FOUNDATION: 'Equipment foundation', TANK: 'Tank', SILO: 'Silo' } as Record<string, string>,
    roleNames: { SETTLEMENT: 'Settlement (mm, + down)', MARK_ELEVATION: 'Mark elevation (m)', EMBANKMENT_HEIGHT: 'Fill height (m)', EXCAVATION_DEPTH: 'Excavation depth (m)', LOAD: 'Load',
      RESERVOIR_UP: 'Upstream water level', RESERVOIR_DOWN: 'Downstream water level', GROUNDWATER: 'Groundwater', PORE_PRESSURE: 'Pore water pressure', HEAD: 'Piezometric head',
      AIR_TEMP: 'Air temperature', CONCRETE_TEMP: 'Concrete temperature', RAIN: 'Rainfall', BAROMETRIC: 'Barometric pressure', DISP_X: 'Displacement X', DISP_Y: 'Displacement Y', DISP_Z: 'Displacement Z', WALL_DISP: 'Wall displacement' } as Record<string, string>,
    evKinds: { FILL: 'Fill', HOLD: 'Hold load', UNLOAD: 'Unload', EXCAVATE: 'Excavate', SUPPORT: 'Strut / anchor', DEWATER: 'Dewatering', LOAD: 'Load' } as Record<string, string>,
    ptypes: { SURVEY_MARK: 'Survey mark', SETTLEMENT_PLATE: 'Settlement plate', PLUMB: 'Plumb line', WATER_GAUGE: 'Water gauge', OTHER: 'Other' } as Record<string, string>,
  },
}
type L = typeof T.vi
interface Structure { structureId: string; kind: string; name: string; verticalDatum: string | null; crsCode: string | null; revision: number; recordedAt: string }
interface RoleRow { roleId: string; measurementId: string; measurementCode: string; pointCode: string | null; unit: string; role: string; sign: number; baselineId: string | null; baselineValue: number | null; groupCode: string | null }
interface LoadEv { eventId: string; kind: string; startAt: string; endAt: string | null; value: number | null; unit: string | null; note: string | null }
interface Parsed { row: number; pointCode: string; role: string; measuredAt: string; value: number; unit: string; exists: boolean }
interface Preview { readings: Parsed[]; errors: { row: number; field: string; message: string }[]; stages: string[]; existing: number }
interface Baseline { baselineId: string; value: number; unit: string; status: string }
const SUBS = ['cong-trinh', 'vai-tro', 'nhat-ky-tai', 'diem', 'thuoc-tinh', 'nhap', 'ky-do'] as const
type Sub = typeof SUBS[number]
const dt = (s: string | null) => s ? new Date(s).toLocaleString() : '—'
const isoLocal = (v: string) => v ? new Date(v).toISOString() : null

export function ForecastSetup({ projects }: { projects: Project[] }) {
  const lang = useContext(LangContext)
  const L = T[lang]
  const [project, setProject] = useSharedProject(projects[0]?.projectId)
  const [sub, setSub] = useState<Sub>('cong-trinh')
  const p = projects.find(x => x.projectId === project)?.projectId ?? projects[0]?.projectId
  if (!p) return <p className="muted">{L.none}</p>
  const names: Record<Sub, string> = { 'cong-trinh': L.tStruct, 'vai-tro': L.tRole, 'nhat-ky-tai': L.tLoad, diem: L.tPoint, 'thuoc-tinh': L.tAttr, nhap: L.tEntry, 'ky-do': L.tEpoch }
  return <section className="card fc-setup">
    <div className="toolbar">
      {projects.length > 1 && <label className="inline">{L.project}<select value={p} onChange={e => setProject(e.target.value)}>
        {projects.map(x => <option key={x.projectId} value={x.projectId}>{x.code} – {x.name}</option>)}</select></label>}
      <span className="muted small">{L.intro}</span>
    </div>
    <div className="tabs subtabs">{SUBS.map(s => <button key={s} type="button" className={sub === s ? 'on' : ''} onClick={() => setSub(s)}>{names[s]}</button>)}</div>
    {sub === 'cong-trinh' && <Structures p={p} L={L} />}
    {sub === 'vai-tro' && <Roles p={p} L={L} />}
    {sub === 'nhat-ky-tai' && <Loads p={p} L={L} />}
    {sub === 'diem' && <Points p={p} L={L} />}
    {sub === 'thuoc-tinh' && <Attrs p={p} L={L} />}
    {sub === 'nhap' && <Entry p={p} L={L} />}
    {sub === 'ky-do' && <Epochs p={p} L={L} />}
  </section>
}

function useList<X>(url: string) {
  const [rows, setRows] = useState<X[] | null>(null); const [err, setErr] = useState<unknown>(null)
  const load = useCallback(async () => { try { setRows(await http.get<X[]>(url)); setErr(null) } catch (e) { setErr(e) } }, [url])
  useEffect(() => { void load() }, [load])
  return { rows, err, load, setErr }
}

function Structures({ p, L }: { p: string; L: L }) {
  const { rows, err, load, setErr } = useList<Structure>(`/api/v1/projects/${p}/structures`)
  const [f, setF] = useState({ kind: 'EMBANKMENT_SOFT_GROUND', name: '', verticalDatum: '', crsCode: '' }); const [edit, setEdit] = useState<string | null>(null)
  const save = async () => {
    try {
      const body = { kind: f.kind, name: f.name, verticalDatum: f.verticalDatum || null, crsCode: f.crsCode || null, params: {} }
      if (edit) await http.post(`/api/v1/structures/${edit}/versions`, body); else await http.post(`/api/v1/projects/${p}/structures`, body)
      setF({ kind: f.kind, name: '', verticalDatum: '', crsCode: '' }); setEdit(null); await load()
    } catch (e) { setErr(e) }
  }
  return <>
    <ErrorBox error={err} />
    <div className="inline-form">
      <label>{L.kind}<select value={f.kind} onChange={e => setF({ ...f, kind: e.target.value })}>{Object.entries(L.kinds).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></label>
      <label>{L.name}<input value={f.name} onChange={e => setF({ ...f, name: e.target.value })} /></label>
      <label>{L.datum}<input value={f.verticalDatum} onChange={e => setF({ ...f, verticalDatum: e.target.value })} /></label>
      <label>{L.crs}<input value={f.crsCode} onChange={e => setF({ ...f, crsCode: e.target.value })} /></label>
      <button className="primary" disabled={!f.name.trim()} onClick={() => void save()}>{edit ? L.save : L.add}</button>
    </div>
    {rows && rows.length === 0 ? <p className="muted">{L.none}</p> : <table className="grid small"><thead><tr><th>{L.name}</th><th>{L.kind}</th><th>{L.datum}</th><th>{L.crs}</th><th>{L.rev}</th><th></th></tr></thead>
      <tbody>{rows?.map(s => <tr key={s.structureId}><td>{s.name}</td><td>{L.kinds[s.kind] ?? s.kind}</td><td>{s.verticalDatum ?? '—'}</td><td>{s.crsCode ?? '—'}</td><td className="num">{s.revision}</td>
        <td><button className="small" onClick={() => { setEdit(s.structureId); setF({ kind: s.kind, name: s.name, verticalDatum: s.verticalDatum ?? '', crsCode: s.crsCode ?? '' }) }}>{L.edit}</button></td></tr>)}</tbody></table>}
  </>
}

function Roles({ p, L }: { p: string; L: L }) {
  const { rows, err, load, setErr } = useList<RoleRow>(`/api/v1/projects/${p}/series-roles`)
  const [meas, setMeas] = useState<MeasurementDef[]>([]); const [bases, setBases] = useState<Baseline[]>([])
  const [f, setF] = useState({ measurementId: '', role: 'SETTLEMENT', sign: 1, groupCode: '', baselineId: '' })
  useEffect(() => { void api.measurements(p).then(setMeas).catch(setErr) }, [p, setErr])
  useEffect(() => {
    if (!f.measurementId) { setBases([]); return }
    void http.get<Baseline[]>(`/api/v1/measurements/${f.measurementId}/baselines`).then(b => setBases(b.filter(x => x.status === 'APPROVED'))).catch(() => setBases([]))
  }, [f.measurementId])
  const save = async () => {
    try {
      await http.post(`/api/v1/projects/${p}/series-roles`, { measurementId: f.measurementId, role: f.role, sign: f.sign, groupCode: f.groupCode || null, baselineId: f.baselineId || null })
      await load()
    } catch (e) { setErr(e) }
  }
  return <>
    <ErrorBox error={err} />
    <div className="inline-form">
      <label>{L.meas}<select value={f.measurementId} onChange={e => setF({ ...f, measurementId: e.target.value, baselineId: '' })}><option value="">—</option>
        {meas.map(m => <option key={m.measurementId} value={m.measurementId}>{m.code} ({m.canonicalUnit})</option>)}</select></label>
      <label>{L.role}<select value={f.role} onChange={e => setF({ ...f, role: e.target.value })}>{Object.entries(L.roleNames).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></label>
      <label title={L.signHelp}>{L.sign}<select value={f.sign} onChange={e => setF({ ...f, sign: Number(e.target.value) })}><option value={1}>+1</option><option value={-1}>−1</option></select></label>
      <label>{L.group}<input value={f.groupCode} onChange={e => setF({ ...f, groupCode: e.target.value })} /></label>
      <label>{L.baseline}<select value={f.baselineId} onChange={e => setF({ ...f, baselineId: e.target.value })}><option value="">{L.noBase}</option>
        {bases.map(b => <option key={b.baselineId} value={b.baselineId}>{b.value} {b.unit}</option>)}</select></label>
      <button className="primary" disabled={!f.measurementId} onClick={() => void save()}>{L.save}</button>
    </div>
    {rows && rows.length === 0 ? <p className="muted">{L.none}</p> : <table className="grid small"><thead><tr><th>{L.meas}</th><th>{L.role}</th><th>{L.unit}</th><th>{L.sign}</th><th>{L.group}</th><th>{L.baseline}</th><th></th></tr></thead>
      <tbody>{rows?.map(r => <tr key={r.roleId}><td className="mono">{r.measurementCode}</td><td>{L.roleNames[r.role] ?? r.role}</td><td>{r.unit}</td><td>{r.sign > 0 ? '+1' : '−1'}</td>
        <td>{r.groupCode ?? '—'}</td><td>{r.baselineValue ?? '—'}</td>
        <td><button className="small" onClick={async () => { try { await http.post(`/api/v1/series-roles/${r.roleId}/remove`, { reason: null }); await load() } catch (e) { setErr(e) } }}>{L.remove}</button></td></tr>)}</tbody></table>}
  </>
}

function Loads({ p, L }: { p: string; L: L }) {
  const { rows, err, load, setErr } = useList<LoadEv>(`/api/v1/projects/${p}/load-events`)
  const [f, setF] = useState({ kind: 'HOLD', start: '', end: '', value: '', unit: 'm', note: '' })
  const save = async () => {
    try {
      await http.post(`/api/v1/projects/${p}/load-events`, { kind: f.kind, startAt: isoLocal(f.start), endAt: isoLocal(f.end), value: f.value ? Number(f.value.replace(',', '.')) : null,
        unit: f.value ? f.unit : null, pointIds: null, structureId: null, note: f.note || null, reason: null })
      setF({ ...f, start: '', end: '', value: '', note: '' }); await load()
    } catch (e) { setErr(e) }
  }
  return <>
    <ErrorBox error={err} />
    <div className="inline-form">
      <label>{L.evKind}<select value={f.kind} onChange={e => setF({ ...f, kind: e.target.value })}>{Object.entries(L.evKinds).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></label>
      <label>{L.start}<input type="datetime-local" value={f.start} onChange={e => setF({ ...f, start: e.target.value })} /></label>
      <label>{L.end}<input type="datetime-local" value={f.end} onChange={e => setF({ ...f, end: e.target.value })} /></label>
      <label>{L.value}<input value={f.value} onChange={e => setF({ ...f, value: e.target.value })} inputMode="decimal" /></label>
      <label>{L.unit}<select value={f.unit} onChange={e => setF({ ...f, unit: e.target.value })}>{['m', 'kPa', 'kN'].map(u => <option key={u}>{u}</option>)}</select></label>
      <label>{L.note}<input value={f.note} onChange={e => setF({ ...f, note: e.target.value })} /></label>
      <button className="primary" disabled={!f.start} onClick={() => void save()}>{L.add}</button>
    </div>
    {rows && rows.length === 0 ? <p className="muted">{L.none}</p> : <table className="grid small"><thead><tr><th>{L.evKind}</th><th>{L.start}</th><th>{L.end}</th><th>{L.value}</th><th>{L.note}</th><th></th></tr></thead>
      <tbody>{rows?.map(r => <tr key={r.eventId}><td>{L.evKinds[r.kind] ?? r.kind}</td><td>{dt(r.startAt)}</td><td>{dt(r.endAt)}</td><td className="num">{r.value == null ? '—' : `${r.value} ${r.unit ?? ''}`}</td><td>{r.note ?? ''}</td>
        <td><button className="small" onClick={async () => { try { await http.post(`/api/v1/load-events/${r.eventId}/remove`, { reason: null }); await load() } catch (e) { setErr(e) } }}>{L.remove}</button></td></tr>)}</tbody></table>}
  </>
}

function Points({ p, L }: { p: string; L: L }) {
  const [f, setF] = useState({ code: '', name: '', pointType: 'SETTLEMENT_PLATE', groupCode: '' }); const [roles, setRoles] = useState<string[]>(['MARK_ELEVATION', 'SETTLEMENT'])
  const [err, setErr] = useState<unknown>(null); const [okMsg, setOk] = useState('')
  const opts = ['MARK_ELEVATION', 'SETTLEMENT', 'EMBANKMENT_HEIGHT', 'EXCAVATION_DEPTH', 'DISP_X', 'DISP_Y', 'DISP_Z', 'WALL_DISP', 'GROUNDWATER', 'HEAD', 'RESERVOIR_UP', 'RESERVOIR_DOWN', 'RAIN']
  const save = async () => {
    try {
      await http.post(`/api/v1/projects/${p}/manual-points`, { code: f.code, name: f.name || null, pointType: f.pointType, roles: roles.map(r => ({ role: r })), groupCode: f.groupCode || null })
      setOk(`${L.created}: ${f.code}`); setErr(null); setF({ ...f, code: '', name: '' })
    } catch (e) { setErr(e); setOk('') }
  }
  return <>
    <ErrorBox error={err} />{okMsg && <p className="alert ok">{okMsg}</p>}
    <div className="inline-form">
      <label>{L.code}<input value={f.code} onChange={e => setF({ ...f, code: e.target.value })} /></label>
      <label>{L.name}<input value={f.name} onChange={e => setF({ ...f, name: e.target.value })} /></label>
      <label>{L.ptype}<select value={f.pointType} onChange={e => setF({ ...f, pointType: e.target.value })}>{Object.entries(L.ptypes).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></label>
      <label>{L.group}<input value={f.groupCode} onChange={e => setF({ ...f, groupCode: e.target.value })} /></label>
    </div>
    <fieldset className="fc-roles"><legend>{L.roles}</legend>{opts.map(o => <label key={o} className="tl-check"><input type="checkbox" checked={roles.includes(o)}
      onChange={e => setRoles(e.target.checked ? [...roles, o] : roles.filter(x => x !== o))} />{L.roleNames[o]}</label>)}</fieldset>
    <button className="primary" disabled={!f.code.trim() || roles.length === 0} onClick={() => void save()}>{L.add}</button>
  </>
}

/** Tách dòng dán từ Excel: tab (hoặc ;) – bỏ cột STT nếu cột đầu là số nguyên và cột 2 là ngày. */
function rowsOf(text: string, generic: boolean) {
  if (generic) return text.split(/\r?\n/).map(l => l.split(l.includes('\t') ? '\t' : ';').map(c => c.trim())).filter(c => c.some(x => x)).map(c => {
    const d = /^\d+$/.test(c[0] ?? '') && /\d[/.-]\d/.test(c[1] ?? '') ? c.slice(1) : c
    return { date: d[0] ?? '', pointCode: d[1] ?? '', role: d[2] ?? '', value: d[3] ?? '', elevation: null, settlement: null, fillHeight: null, stage: null, note: d[4] || null }
  })
  return text.split(/\r?\n/).map(l => l.split(l.includes('\t') ? '\t' : ';').map(c => c.trim())).filter(c => c.some(x => x)).map(c => {
    const d = /^\d+$/.test(c[0] ?? '') && /\d[/.-]\d/.test(c[1] ?? '') ? c.slice(1) : c
    return { date: d[0] ?? '', pointCode: d[1] ?? '', elevation: d[2] || null, settlement: d[3] || null, fillHeight: d[4] || null, stage: d[5] || null, note: d[6] || null }
  })
}

function Entry({ p, L }: { p: string; L: L }) {
  const [text, setText] = useState(''); const [dec, setDec] = useState(','); const [fmt, setFmt] = useState('DMY'); const [generic, setGeneric] = useState(false)
  const [pv, setPv] = useState<Preview | null>(null); const [err, setErr] = useState<unknown>(null); const [done, setDone] = useState('')
  const body = () => ({ dateFormat: fmt, decimal: dec, rows: rowsOf(text, generic) })
  const preview = async () => { try { setDone(''); setPv(await http.post<Preview>(`/api/v1/projects/${p}/manual-entry/preview`, body())); setErr(null) } catch (e) { setErr(e) } }
  const commit = async () => {
    try { const r = await http.post<{ accepted: number; rejected: number }>(`/api/v1/projects/${p}/manual-entry/commit`, body()); setDone(L.done(r.accepted, r.rejected)); setPv(null) } catch (e) { setErr(e) }
  }
  return <>
    <ErrorBox error={err} />{done && <p className="alert ok">{done}</p>}
    <div className="inline-form"><label>{L.mode}<select value={generic ? 'g' : 's'} onChange={e => { setGeneric(e.target.value === 'g'); setPv(null) }}>
      <option value="s">{L.modeSettle}</option><option value="g">{L.modeGeneric}</option></select></label></div>
    <p className="muted small">{generic ? L.modeGeneric : L.paste}</p>
    <div className="inline-form">
      <label>{L.dec}<select value={dec} onChange={e => { setDec(e.target.value); setPv(null) }}><option value=",">{L.comma}</option><option value=".">{L.dot}</option></select></label>
      <label>{L.dfmt}<select value={fmt} onChange={e => { setFmt(e.target.value); setPv(null) }}><option value="DMY">dd/MM/yyyy [HH:mm]</option><option value="ISO">yyyy-MM-dd [HH:mm]</option></select></label>
    </div>
    <textarea className="fc-paste" rows={10} value={text} onChange={e => { setText(e.target.value); setPv(null) }} spellCheck={false} />
    <div className="toolbar"><button onClick={() => void preview()} disabled={!text.trim()}>{L.preview}</button>
      <button className="primary" disabled={!pv || pv.errors.length > 0 || pv.readings.length === 0} onClick={() => void commit()}>{L.commit}</button></div>
    {pv && <>
      {pv.errors.length > 0 ? <p className="alert err">{L.errors(pv.errors.length)}</p> : <p className="alert ok">{L.ok(pv.readings.length, pv.existing)}</p>}
      {pv.stages.length > 0 && <p className="muted small">{L.stages}</p>}
      {pv.errors.length > 0 && <table className="grid small"><thead><tr><th>{L.row}</th><th>{L.field}</th><th>{L.msg}</th></tr></thead>
        <tbody>{pv.errors.map((e, i) => <tr key={i}><td className="num">{e.row}</td><td>{e.field}</td><td>{e.message}</td></tr>)}</tbody></table>}
      {pv.readings.length > 0 && <div className="scroll table-scroll"><table className="grid small sticky-head"><thead><tr><th>{L.row}</th><th>{L.code}</th><th>{L.role}</th><th>{L.at}</th><th className="num">{L.value}</th><th>{L.unit}</th><th></th></tr></thead>
        <tbody>{pv.readings.map((r, i) => <tr key={i}><td className="num">{r.row}</td><td className="mono">{r.pointCode}</td><td>{L.roleNames[r.role] ?? r.role}</td><td>{dt(r.measuredAt)}</td>
          <td className="num mono">{r.value}</td><td>{r.unit}</td><td>{r.exists ? <span className="tag">{L.exists}</span> : null}</td></tr>)}</tbody></table></div>}
    </>}
  </>
}

function Epochs({ p, L }: { p: string; L: L }) {
  const { rows, err, load, setErr } = useList<{ epochId: string; epochAt: string; method: string; adjustmentSource: string; software: string | null; points: unknown[] }>(`/api/v1/projects/${p}/survey-epochs`)
  const [f, setF] = useState({ at: '', method: 'LEVELING', src: 'EXTERNAL', software: '', text: '', dec: ',' })
  const save = async () => {
    try {
      const num = (s: string) => s ? Number(f.dec === ',' ? s.replace(',', '.') : s) : null
      const points = f.text.split(/\r?\n/).map(l => l.split(l.includes('\t') ? '\t' : ';').map(c => c.trim())).filter(c => c[0])
        .map(c => ({ pointCode: c[0], h: num(c[1] ?? ''), sigmaHMm: num(c[2] ?? ''), x: null, y: null, sigmaXyMm: null, stable: null }))
      await http.post(`/api/v1/projects/${p}/survey-epochs`, { epochAt: isoLocal(f.at), method: f.method, adjustmentSource: f.src, software: f.software || null, reportSha256: null, stats: {}, points, note: null })
      setF({ ...f, text: '' }); await load()
    } catch (e) { setErr(e) }
  }
  return <>
    <ErrorBox error={err} />
    <div className="inline-form">
      <label>{L.epAt}<input type="datetime-local" value={f.at} onChange={e => setF({ ...f, at: e.target.value })} /></label>
      <label>{L.method}<select value={f.method} onChange={e => setF({ ...f, method: e.target.value })}>{['LEVELING', 'TOTAL_STATION', 'GNSS', 'PLUMB', 'MANUAL'].map(x => <option key={x}>{x}</option>)}</select></label>
      <label>{L.src}<select value={f.src} onChange={e => setF({ ...f, src: e.target.value })}>{['EXTERNAL', 'AITO_LEVELNET', 'AITO_PLANNET', 'NONE'].map(x => <option key={x}>{x}</option>)}</select></label>
      <label>{L.software}<input value={f.software} onChange={e => setF({ ...f, software: e.target.value })} /></label>
      <label>{L.dec}<select value={f.dec} onChange={e => setF({ ...f, dec: e.target.value })}><option value=",">{L.comma}</option><option value=".">{L.dot}</option></select></label>
    </div>
    <p className="muted small">{L.epPaste}</p>
    <textarea className="fc-paste" rows={6} value={f.text} onChange={e => setF({ ...f, text: e.target.value })} spellCheck={false} />
    <div className="toolbar"><button className="primary" disabled={!f.at || !f.text.trim()} onClick={() => void save()}>{L.add}</button></div>
    {rows && rows.length === 0 ? <p className="muted">{L.none}</p> : <table className="grid small"><thead><tr><th>{L.epAt}</th><th>{L.method}</th><th>{L.src}</th><th>{L.software}</th><th className="num">{L.points}</th></tr></thead>
      <tbody>{rows?.map(r => <tr key={r.epochId}><td>{dt(r.epochAt)}</td><td>{r.method}</td><td>{r.adjustmentSource}</td><td>{r.software ?? '—'}</td><td className="num">{r.points.length}</td></tr>)}</tbody></table>}
  </>
}

interface AttrRow { pointId: string; code: string; name: string; x: number | null; y: number | null; z: number | null; crsCode: string | null; sectionCode: string | null; offsetM: number | null; chainage: string | null; zone: string | null }

function Attrs({ p, L }: { p: string; L: L }) {
  const { rows, err, load, setErr } = useList<AttrRow>(`/api/v1/projects/${p}/point-attrs`)
  const [edit, setEdit] = useState<Record<string, Record<string, string>>>({}); const [ok, setOk] = useState('')
  const val = (r: AttrRow, k: keyof AttrRow) => edit[r.pointId]?.[k] ?? (r[k] == null ? '' : String(r[k]))
  const set = (r: AttrRow, k: string, v: string) => setEdit({ ...edit, [r.pointId]: { ...edit[r.pointId], [k]: v } })
  const num = (s: string) => s.trim() ? Number(s.replace(',', '.')) : null
  const save = async (r: AttrRow) => {
    try {
      await http.post(`/api/v1/projects/${p}/point-attrs`, { pointId: r.pointId, x: num(val(r, 'x')), y: num(val(r, 'y')), z: num(val(r, 'z')), crsCode: val(r, 'crsCode') || null,
        sectionCode: val(r, 'sectionCode') || null, offsetM: num(val(r, 'offsetM')), chainage: val(r, 'chainage') || null, zone: val(r, 'zone') || null, reason: null })
      setOk(`${L.saved}: ${r.code}`); setEdit(e => { const n = { ...e }; delete n[r.pointId]; return n }); await load()
    } catch (e) { setErr(e) }
  }
  const cols: [keyof AttrRow, string][] = [['x', 'x (m)'], ['y', 'y (m)'], ['z', 'z (m)'], ['crsCode', L.crs], ['sectionCode', L.section], ['offsetM', L.offsetM], ['chainage', L.chainage], ['zone', L.zone]]
  return <>
    <ErrorBox error={err} />{ok && <p className="alert ok">{ok}</p>}
    <p className="muted small">{L.attrHelp}</p>
    {rows && rows.length === 0 ? <p className="muted">{L.none}</p> : <div className="scroll table-scroll"><table className="grid small sticky-head fc-attrs"><thead><tr><th>{L.code}</th>{cols.map(([k, t]) => <th key={k}>{t}</th>)}<th></th></tr></thead>
      <tbody>{rows?.map(r => <tr key={r.pointId}><td className="mono">{r.code}</td>
        {cols.map(([k]) => <td key={k}><input value={val(r, k)} onChange={e => set(r, k, e.target.value)} /></td>)}
        <td><button className="small" disabled={!edit[r.pointId]} onClick={() => void save(r)}>{L.save}</button></td></tr>)}</tbody></table></div>}
  </>
}
