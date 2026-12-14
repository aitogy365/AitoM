import { useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react'
import { api, http, type CrsInfo, type GeometryV, type ImportBatch, type Me, type NewGeometry, type PointSummary, type Station } from '../api'
import { LangContext } from '../i18n'
import { ErrorBox, Ico, NavButton } from '../ui'
import { tx } from '../lang/tx'

/**
 * Quản lý vị trí (chỉ AITOGY) – GIS-R01 SRS-007…016, GIS-R03 SRS-017…027, QĐ-GIS-02/03.
 * Mọi vị trí vào ở dạng NHÁP; chỉ bản ĐÃ DUYỆT mới lên bản đồ. Xem trước trên bản đồ trước khi duyệt để bắt lỗi đảo trục / nhầm CRS.
 * Không đặt sẵn hệ tọa độ (không đoán CRS). Người duyệt ≠ người nhập khi có ≥ 2 tài khoản AITOGY (máy chủ kiểm).
 */
export interface PreviewPoint { lon: number; lat: number; label: string }
export type ManageTab = 'duyet' | 'tay' | 'lo' | 'sau' | 'chua' | 'viec'

const T = {
  vi: {
    secObj: 'Đối tượng và hệ tọa độ', secCoord: 'Tọa độ', secElev: 'Độ cao và độ chính xác', secMeta: 'Nguồn và hiệu lực', secFile: 'Tệp vị trí',
    title: 'Quản lý vị trí', pending: 'Chờ duyệt', manual: 'Nhập tay', batch: 'Nhập lô', close: 'Đóng',
    none: 'Không có vị trí nào đang chờ duyệt.', show: 'Xem trên bản đồ', approve: 'Duyệt', reject: 'Từ chối', reason: 'Lý do từ chối',
    notTransformable: 'Không chuyển được sang WGS84 – nếu duyệt sẽ nằm ở danh sách chưa định vị', byYou: 'bạn nhập',
    object: 'Đối tượng', point: 'Điểm', station: 'Trạm', choose: '— chọn —', kind: 'Loại vị trí', design: 'Thiết kế', asBuilt: 'Hoàn công',
    crs: 'Hệ tọa độ nguồn', crsHint: 'Chọn đúng hệ ghi trên hồ sơ. Hệ không chuyển được vẫn lưu nhưng không lên bản đồ.', crsBad: 'không chuyển được',
    east: 'Đông (E) / kinh độ', north: 'Bắc (N) / vĩ độ', lon: 'Kinh độ (°)', lat: 'Vĩ độ (°)', eM: 'Đông E (m)', nM: 'Bắc N (m)',
    looksDeg: 'Hệ đã chọn đo bằng MÉT nhưng số nhập trông như ĐỘ kinh/vĩ. Nếu số là độ, chọn EPSG:4326 – WGS 84.',
    looksM: 'Hệ đã chọn đo bằng ĐỘ nhưng số nhập quá lớn – có vẻ là tọa độ mét. Chọn đúng hệ phẳng (UTM/VN-2000) theo hồ sơ.',
    looksSwap: 'Kinh độ VN–Lào khoảng 97–118°, vĩ độ khoảng 6–24°. Có thể đã đảo trục Đông/Bắc.', axisHint: 'Hồ sơ trắc địa VN thường ghi X = Bắc, Y = Đông. Nhập theo Đông/Bắc để không đảo trục. Hệ địa lý: Đông = kinh độ, Bắc = vĩ độ.',
    elev: 'Cao độ (m)', elevType: 'Loại cao độ', elevNone: '— không có —', eng: 'Kỹ thuật (theo mốc)', ell: 'Ellipsoid', datum: 'Mốc cao độ (vd. Hòn Dấu)',
    acc: 'Độ chính xác (m)', method: 'Phương pháp', doc: 'Tài liệu chứng cứ (số hồ sơ, biên bản…)', docDate: 'Ngày hồ sơ (bắt buộc với hoàn công)',
    from: 'Hiệu lực từ', note: 'Ghi chú', save: 'Lưu bản nháp', saved: 'Đã lưu bản nháp – cần duyệt ở tab "Chờ duyệt".',
    result: 'Kết quả chuyển', file: 'Tệp CSV hoặc GeoJSON (≤ 5 MB, UTF-8)', template: 'Tải tệp CSV mẫu', check: 'Kiểm tra tệp',
    csvHint: 'CSV: cột bắt buộc code, east, north; tùy chọn object_kind (POINT/STATION), elevation, elevation_type, vertical_datum, accuracy_m. Dấu chấm thập phân. Không dùng cột X/Y. GeoJSON: luôn WGS84 [kinh độ, vĩ độ].',
    rows: 'dòng', errors: 'lỗi', line: 'Dòng', code: 'Mã', status: 'Kết quả', confirm: 'Xác nhận tạo nháp cho các dòng OK', discard: 'Hủy lô',
    depth: 'Chiều sâu', depthPending: 'Vị trí chiều sâu chờ duyệt', depthNew: 'Thêm vị trí chiều sâu', sensor: 'Cảm biến đang lắp tại điểm',
    md: 'Chiều sâu dọc lỗ khoan MD (m)', tipElev: 'Cao độ đầu đo (m)', inclined: 'Lỗ khoan xiên (MD không phải độ sâu đứng)', noSensor: 'Điểm chưa có cảm biến đang lắp.',
    depthHint: 'Sơ đồ theo cao độ chỉ vẽ khi MỌI đầu đo của điểm có cao độ + mốc cao độ đã duyệt (R02-07).',
    confirmed: 'Đã tạo bản nháp', showAll: 'Xem các dòng OK trên bản đồ', sod: 'Khi có từ 2 tài khoản AITOGY, người duyệt phải khác người nhập.',
  },
  en: {
    secObj: 'Object and coordinate reference system', secCoord: 'Coordinates', secElev: 'Elevation and accuracy', secMeta: 'Source and validity', secFile: 'Location file',
    title: 'Location management', pending: 'Pending', manual: 'Manual entry', batch: 'Batch import', close: 'Close',
    none: 'No locations awaiting approval.', show: 'Show on map', approve: 'Approve', reject: 'Reject', reason: 'Rejection reason',
    notTransformable: 'Cannot transform to WGS84 – if approved it stays in the not-located list', byYou: 'entered by you',
    object: 'Object', point: 'Point', station: 'Station', choose: '— choose —', kind: 'Location type', design: 'Design', asBuilt: 'As-built',
    crs: 'Source CRS', crsHint: 'Choose the CRS stated on the record. Non-transformable CRSs are stored but not mapped.', crsBad: 'not transformable',
    east: 'East (E) / longitude', north: 'North (N) / latitude', lon: 'Longitude (°)', lat: 'Latitude (°)', eM: 'East E (m)', nM: 'North N (m)',
    looksDeg: 'The chosen CRS is in METRES but the values look like DEGREES. If they are degrees, choose EPSG:4326 – WGS 84.',
    looksM: 'The chosen CRS is in DEGREES but the values are too large – they look like metres. Choose the projected CRS (UTM/VN-2000) of the record.',
    looksSwap: 'Longitude in VN–Laos is about 97–118°, latitude about 6–24°. East/North may be swapped.', axisHint: 'Vietnamese survey records often write X = North, Y = East. Enter East/North to avoid swapped axes. Geographic CRS: East = longitude, North = latitude.',
    elev: 'Elevation (m)', elevType: 'Elevation type', elevNone: '— none —', eng: 'Engineering (datum)', ell: 'Ellipsoidal', datum: 'Vertical datum (e.g. Hon Dau)',
    acc: 'Accuracy (m)', method: 'Method', doc: 'Evidence document (record no., minutes…)', docDate: 'Record date (required for as-built)',
    from: 'Effective from', note: 'Note', save: 'Save draft', saved: 'Draft saved – approve it in the "Pending" tab.',
    result: 'Transformation result', file: 'CSV or GeoJSON file (≤ 5 MB, UTF-8)', template: 'Download CSV template', check: 'Check file',
    csvHint: 'CSV: required columns code, east, north; optional object_kind (POINT/STATION), elevation, elevation_type, vertical_datum, accuracy_m. Decimal point. No X/Y columns. GeoJSON: always WGS84 [lon, lat].',
    rows: 'rows', errors: 'errors', line: 'Line', code: 'Code', status: 'Result', confirm: 'Confirm – create drafts for OK rows', discard: 'Discard batch',
    depth: 'Depth', depthPending: 'Depth positions pending', depthNew: 'Add depth position', sensor: 'Sensor installed at point',
    md: 'Measured depth along hole MD (m)', tipElev: 'Tip elevation (m)', inclined: 'Inclined hole (MD is not vertical depth)', noSensor: 'No sensor currently installed at this point.',
    depthHint: 'The elevation view is drawn only when EVERY tip at the point has an approved elevation + vertical datum (R02-07).',
    confirmed: 'Drafts created', showAll: 'Show OK rows on map', sod: 'With 2 or more AITOGY accounts, the approver must differ from the creator.',
  },
}
type D = typeof T.vi

const METHODS = ['GNSS_RTK', 'GNSS_STATIC', 'TOAN_DAC', 'HO_SO_HOAN_CONG', 'BAN_VE_THIET_KE', 'KHAC']
const nowLocal = () => { const d = new Date(); d.setSeconds(0, 0); return new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 16) }
const toIso = (local: string) => new Date(local).toISOString()
const num = (s: string) => s.trim() === '' ? null : Number(s.trim())

interface Obj { kind: 'POINT' | 'STATION'; id: string; code: string; name: string }

export function LocationManager({ me, projectId, tab, setTab, preselect, onPreview, onChanged, onClose, unlocated, unlocatedCount, recs }: {
  me: Me; projectId: string; tab: ManageTab; setTab: (t: ManageTab) => void; preselect: string | null
  unlocated: ReactNode; unlocatedCount: number; recs: ReactNode
  onPreview: (pts: PreviewPoint[]) => void; onChanged: () => void; onClose: () => void
}) {
  const lang = useContext(LangContext)
  const d = T[lang]
  const [objs, setObjs] = useState<Obj[]>([])
  const [crs, setCrs] = useState<CrsInfo[]>([])
  const [error, setError] = useState<unknown>(null)
  useEffect(() => {
    Promise.all([api.pointSummary(projectId), api.stations(projectId), api.geoCrs(projectId)]).then(([p, s, c]: [PointSummary[], Station[], CrsInfo[]]) => {
      setObjs([...p.map(x => ({ kind: 'POINT' as const, id: x.pointId, code: x.code, name: x.name })), ...s.map(x => ({ kind: 'STATION' as const, id: x.stationId, code: x.code, name: x.name }))])
      setCrs(c)
    }, setError)
  }, [projectId])
  useEffect(() => () => onPreview([]), []) // eslint-disable-line react-hooks/exhaustive-deps

  return (
    <>
      <header className="panel-head"><h3>{d.title}</h3><button type="button" className="icon" aria-label={d.close} onClick={onClose}>×</button></header>
      <div className="tabs">
        {(['duyet', 'tay', 'lo', 'sau', 'chua', 'viec'] as const).map(k => <button key={k} type="button" className={tab === k ? 'on' : ''} onClick={() => { onPreview([]); setTab(k) }}>
          {k === 'duyet' ? d.pending : k === 'tay' ? d.manual : k === 'lo' ? d.batch : k === 'sau' ? d.depth
            : k === 'chua' ? tx('Chưa định vị ({a})', { a: unlocatedCount }) : tx('Việc cần xem xét')}</button>)}
      </div>
      <ErrorBox error={error} />
      {tab === 'duyet' && <Pending d={d} me={me} projectId={projectId} objs={objs} onPreview={onPreview} onChanged={onChanged} />}
      {tab === 'tay' && <Manual d={d} projectId={projectId} objs={objs} crs={crs} preselect={preselect} onPreview={onPreview} onSaved={() => { onChanged(); setTab('duyet') }} />}
      {tab === 'sau' && <Depths d={d} me={me} projectId={projectId} objs={objs} preselect={preselect} onChanged={onChanged} />}
      {tab === 'chua' && unlocated}
      {tab === 'viec' && recs}
      {tab === 'lo' && <Batch d={d} projectId={projectId} crs={crs} onPreview={onPreview} onDone={() => { onChanged(); setTab('duyet') }} />}
    </>
  )
}

function label(objs: Obj[], g: { objectId: string }) {
  const o = objs.find(x => x.id === g.objectId)
  return o ? `${o.code} – ${o.name}` : g.objectId.slice(0, 8)
}

function Pending({ d, me, projectId, objs, onPreview, onChanged }: { d: D; me: Me; projectId: string; objs: Obj[]; onPreview: (p: PreviewPoint[]) => void; onChanged: () => void }) {
  const [list, setList] = useState<GeometryV[] | null>(null)
  const [error, setError] = useState<unknown>(null)
  const [rejecting, setRejecting] = useState<string | null>(null)
  const [reason, setReason] = useState('')
  const [busy, setBusy] = useState(false)
  const load = useCallback(() => api.geometries(projectId).then(g => setList(g.filter(x => x.status === 'DRAFT')), setError), [projectId])
  useEffect(() => { void load() }, [load])
  const act = async (id: string, approve: boolean) => {
    setBusy(true); setError(null)
    try { await api.decideGeometry(id, approve, approve ? undefined : reason.trim()); setRejecting(null); setReason(''); onPreview([]); await load(); onChanged() }
    catch (e) { setError(e) } finally { setBusy(false) }
  }
  if (!list) return <p className="muted">…</p>
  return (
    <>
      <ErrorBox error={error} />
      {list.length === 0 ? <p className="muted">{d.none}</p> : <ul className="items geo-list">
        {list.map(g => <li key={g.geometryId} className="static">
          <span><b>{label(objs, g)}</b> <span className="tag">{g.geometryStatus === 'AS_BUILT' ? d.asBuilt : d.design}</span> <span className="muted small">r{g.revision}</span></span>
          <span className="small mono">{g.sourceCrs} · E {g.sourceEast} · N {g.sourceNorth}{g.elevation != null && ` · H ${g.elevation}`}</span>
          {g.lon != null ? <span className="small mono">WGS84 {g.lon.toFixed(7)}, {g.lat?.toFixed(7)}</span> : <span className="small alert warn">{d.notTransformable}</span>}
          <span className="small muted">{g.surveyMethod} · {g.evidenceId}{g.accuracyM != null && ` · ±${g.accuracyM} m`}{g.createdBy === me.accountId && ` · ${d.byYou}`}</span>
          {g.transformNote && <span className="small muted">{g.transformNote}</span>}
          <div className="actions left">
            {g.lon != null && <button type="button" className="small" onClick={() => onPreview([{ lon: g.lon!, lat: g.lat!, label: label(objs, g).split(' – ')[0] }])}>{d.show}</button>}
            <button type="button" className="small primary" disabled={busy} onClick={() => act(g.geometryId, true)}>{d.approve}</button>
            <button type="button" className="small danger" disabled={busy} onClick={() => { setRejecting(g.geometryId); setReason('') }}>{d.reject}</button>
          </div>
          {rejecting === g.geometryId && <form className="inline-form" onSubmit={e => { e.preventDefault(); if (reason.trim()) void act(g.geometryId, false) }}>
            <input autoFocus placeholder={d.reason} value={reason} maxLength={500} onChange={e => setReason(e.target.value)} />
            <button type="submit" className="small danger" disabled={busy || !reason.trim()}>{d.reject}</button>
          </form>}
        </li>)}
      </ul>}
      <p className="small muted">{d.sod}</p>
    </>
  )
}

function CrsSelect({ d, crs, value, onChange }: { d: D; crs: CrsInfo[]; value: string; onChange: (v: string) => void }) {
  return (
    <label className="span2">{d.crs}
      <select required value={value} onChange={e => onChange(e.target.value)}>
        <option value="">{d.choose}</option>
        {crs.map(c => <option key={c.code} value={c.code}>{c.code} – {c.name}{c.transformable ? '' : ` (${d.crsBad})`}</option>)}
      </select>
      <span className="hint">{crs.find(c => c.code === value)?.reason ?? d.crsHint}</span>
    </label>
  )
}

function MetaFields({ d, m, set }: { d: D; m: Meta; set: (m: Meta) => void }) {
  return (
    <fieldset><legend><Ico name="info" />{d.secMeta}</legend>
      <div className="form-grid">
        <label>{d.kind}<select value={m.kind} onChange={e => set({ ...m, kind: e.target.value as Meta['kind'] })}>
          <option value="DESIGN">{d.design}</option><option value="AS_BUILT">{d.asBuilt}</option></select></label>
        <label>{d.method}<input required list="geo-methods" maxLength={64} value={m.method} onChange={e => set({ ...m, method: e.target.value })} />
          <datalist id="geo-methods">{METHODS.map(x => <option key={x} value={x} />)}</datalist></label>
        <label>{d.docDate}<input type="date" required={m.kind === 'AS_BUILT'} value={m.docDate} onChange={e => set({ ...m, docDate: e.target.value })} /></label>
        <label>{d.from}<input type="datetime-local" required value={m.from} onChange={e => set({ ...m, from: e.target.value })} /></label>
        <label className="span4">{d.doc}<input required maxLength={500} value={m.doc} onChange={e => set({ ...m, doc: e.target.value })} /></label>
      </div>
    </fieldset>
  )
}
interface Meta { kind: 'DESIGN' | 'AS_BUILT'; method: string; doc: string; docDate: string; from: string }
const newMeta = (): Meta => ({ kind: 'DESIGN', method: '', doc: '', docDate: '', from: nowLocal() })

function Manual({ d, projectId, objs, crs, preselect, onPreview, onSaved }: { d: D; projectId: string; objs: Obj[]; crs: CrsInfo[]; preselect: string | null; onPreview: (p: PreviewPoint[]) => void; onSaved: () => void }) {
  const [obj, setObj] = useState(preselect ?? '')
  const [src, setSrc] = useState('')
  const [e, setE] = useState(''), [n, setN] = useState('')
  const [el, setEl] = useState(''), [elType, setElType] = useState(''), [datum, setDatum] = useState(''), [acc, setAcc] = useState('')
  const [note, setNote] = useState('')
  const [m, setM] = useState<Meta>(newMeta)
  const [error, setError] = useState<unknown>(null)
  const [busy, setBusy] = useState(false)
  const [saved, setSaved] = useState<GeometryV | null>(null)
  useEffect(() => { if (preselect) setObj(preselect) }, [preselect])
  const o = objs.find(x => x.id === obj)
  const c = crs.find(x => x.code === src)
  const ev2 = Number(e), nv = Number(n)
  const filled = e.trim() !== '' && n.trim() !== '' && Number.isFinite(ev2) && Number.isFinite(nv)
  // Gợi ý tức thời (máy chủ vẫn là nơi kiểm cuối – OUTSIDE_VALID_REGION)
  const warn = !c || !filled ? null
    : !c.geographic && Math.abs(ev2) <= 180 && Math.abs(nv) <= 90 ? d.looksDeg
    : c.geographic && (Math.abs(ev2) > 180 || Math.abs(nv) > 90) ? d.looksM
    : c.geographic && (ev2 < 97 || ev2 > 118 || nv < 6 || nv > 24) ? d.looksSwap : null
  return (
    <form onSubmit={async ev => {
      ev.preventDefault(); if (!o) return
      setBusy(true); setError(null); setSaved(null)
      const body: NewGeometry = {
        objectKind: o.kind, objectId: o.id, kind: m.kind, sourceCrs: src, east: Number(e), north: Number(n), elevation: num(el), elevationType: elType || null,
        verticalDatum: datum.trim() || null, accuracyM: num(acc), method: m.method.trim(), sourceDoc: m.doc.trim(),
        sourceDate: m.docDate ? new Date(m.docDate + 'T00:00:00Z').toISOString() : null, effectiveFrom: toIso(m.from), note: note.trim() || null,
      }
      try {
        const g = await api.createGeometry(projectId, body)
        setSaved(g)
        if (g.lon != null) onPreview([{ lon: g.lon, lat: g.lat!, label: o.code }])
      } catch (err) { setError(err) } finally { setBusy(false) }
    }}>
      <fieldset><legend><Ico name="pin" />{d.secObj}</legend><div className="form-grid">
      <label className="span2">{d.object}<select required value={obj} onChange={ev => setObj(ev.target.value)}>
        <option value="">{d.choose}</option>
        <optgroup label={d.point}>{objs.filter(x => x.kind === 'POINT').map(x => <option key={x.id} value={x.id}>{x.code} – {x.name}</option>)}</optgroup>
        <optgroup label={d.station}>{objs.filter(x => x.kind === 'STATION').map(x => <option key={x.id} value={x.id}>{x.code} – {x.name}</option>)}</optgroup>
      </select></label>
      <CrsSelect d={d} crs={crs} value={src} onChange={setSrc} />
      </div></fieldset>
      <fieldset><legend><Ico name="pin" />{d.secCoord}</legend>
      <p className="small alert warn">{d.axisHint}</p>
      <div className="form-grid">
        <label className="span2">{!c ? d.east : c.geographic ? d.lon : d.eM}<input required inputMode="decimal" pattern="-?[0-9]+(\.[0-9]+)?" value={e} onChange={ev => setE(ev.target.value)} /></label>
        <label className="span2">{!c ? d.north : c.geographic ? d.lat : d.nM}<input required inputMode="decimal" pattern="-?[0-9]+(\.[0-9]+)?" value={n} onChange={ev => setN(ev.target.value)} /></label>
      </div>
      {warn && <p className="small alert err">{warn}</p>}
      </fieldset>
      <fieldset><legend><Ico name="zero" />{d.secElev}</legend>
      <div className="form-grid">
        <label>{d.elev}<input inputMode="decimal" pattern="-?[0-9]+(\.[0-9]+)?" value={el} onChange={ev => setEl(ev.target.value)} /></label>
        <label>{d.elevType}<select value={elType} onChange={ev => setElType(ev.target.value)} required={el.trim() !== ''}>
          <option value="">{d.elevNone}</option><option value="ENGINEERING">{d.eng}</option><option value="ELLIPSOIDAL">{d.ell}</option></select></label>
        <label>{d.datum}<input maxLength={100} required={elType === 'ENGINEERING'} value={datum} onChange={ev => setDatum(ev.target.value)} /></label>
        <label>{d.acc}<input inputMode="decimal" pattern="[0-9]+(\.[0-9]+)?" value={acc} onChange={ev => setAcc(ev.target.value)} /></label>
      </div>
      </fieldset>
      <MetaFields d={d} m={m} set={setM} />
      <fieldset><legend><Ico name="info" />{d.note}</legend><div className="form-grid">
        <label className="span4">{d.note}<input maxLength={500} value={note} onChange={ev => setNote(ev.target.value)} /></label></div></fieldset>
      <ErrorBox error={error} />
      {saved && <div className="alert ok small">{d.saved}<div className="mono">{saved.lon != null ? `WGS84 ${saved.lon.toFixed(7)}, ${saved.lat?.toFixed(7)}` : d.notTransformable}</div>
        {saved.transformNote && <div className="muted">{saved.transformNote}</div>}</div>}
      <div className="actions">
        {saved && <NavButton kind="next" primary={false} onClick={onSaved}>{d.pending}</NavButton>}
        <button type="submit" className="primary" disabled={busy}>{d.save}</button>
      </div>
    </form>
  )
}

const TEMPLATE = 'code,object_kind,east,north,elevation,elevation_type,vertical_datum,accuracy_m\n' +
  'PZ-01,POINT,0.000,0.000,,,,0.05\n'

function Batch({ d, projectId, crs, onPreview, onDone }: { d: D; projectId: string; crs: CrsInfo[]; onPreview: (p: PreviewPoint[]) => void; onDone: () => void }) {
  const [file, setFile] = useState<File | null>(null)
  const [src, setSrc] = useState('')
  const [m, setM] = useState<Meta>(newMeta)
  const [batch, setBatch] = useState<ImportBatch | null>(null)
  const [result, setResult] = useState<{ created: number; errors: string[] } | null>(null)
  const [error, setError] = useState<unknown>(null)
  const [busy, setBusy] = useState(false)
  const isGeo = !!file && /\.(geo)?json$/i.test(file.name)
  const okRows = useMemo(() => batch?.preview.rows.filter(r => r.status === 'OK' && r.lon != null) ?? [], [batch])
  const download = () => {
    const url = URL.createObjectURL(new Blob(['﻿' + TEMPLATE], { type: 'text/csv;charset=utf-8' }))
    const a = document.createElement('a'); a.href = url; a.download = 'mau-vi-tri.csv'; a.click()
    window.setTimeout(() => URL.revokeObjectURL(url), 1000)
  }
  return (
    <>
      <p className="small muted">{d.csvHint}</p>
      <div className="actions left"><button type="button" className="small" onClick={download}>{d.template}</button></div>
      {!batch && <form onSubmit={async ev => {
        ev.preventDefault(); if (!file) return
        setBusy(true); setError(null)
        try {
          const buf = new Uint8Array(await file.arrayBuffer())
          let bin = ''
          for (let i = 0; i < buf.length; i += 0x8000) bin += String.fromCharCode(...buf.subarray(i, i + 0x8000))
          const b = await api.geoImport(projectId, {
            format: isGeo ? 'GEOJSON' : 'CSV', fileName: file.name, contentBase64: btoa(bin), sourceCrs: isGeo ? null : src, kind: m.kind,
            method: m.method.trim(), sourceDoc: m.doc.trim(), sourceDate: m.docDate ? new Date(m.docDate + 'T00:00:00Z').toISOString() : null, effectiveFrom: toIso(m.from),
          })
          setBatch(b)
          onPreview(b.preview.rows.filter(r => r.status === 'OK' && r.lon != null).map(r => ({ lon: r.lon!, lat: r.lat!, label: r.code ?? '' })))
        } catch (err) { setError(err) } finally { setBusy(false) }
      }}>
        <fieldset><legend><Ico name="fetch" />{d.secFile}</legend><div className="form-grid">
        <label className="span2">{d.file}<input type="file" required accept=".csv,.geojson,.json,text/csv,application/geo+json" onChange={ev => setFile(ev.target.files?.[0] ?? null)} /></label>
        {!isGeo && <CrsSelect d={d} crs={crs} value={src} onChange={setSrc} />}
        </div></fieldset>
        <MetaFields d={d} m={m} set={setM} />
        <ErrorBox error={error} />
        <div className="actions"><button type="submit" className="primary" disabled={busy || !file}>{d.check}</button></div>
      </form>}
      {batch && <>
        <p><b>{batch.fileName}</b> · {batch.rowCount} {d.rows} · <span className={batch.errorCount ? 'tag off' : 'tag ok'}>{batch.errorCount} {d.errors}</span></p>
        <div className="scroll"><table className="grid small"><thead><tr><th>{d.line}</th><th>{d.code}</th><th>E / N</th><th>WGS84</th><th>{d.status}</th></tr></thead><tbody>
          {batch.preview.rows.map(r => <tr key={r.line}>
            <td>{r.line}</td><td className="mono">{r.code}</td><td className="mono">{r.east}<br />{r.north}</td>
            <td className="mono">{r.lon != null ? <>{r.lon.toFixed(6)}<br />{r.lat?.toFixed(6)}</> : '—'}</td>
            <td>{r.status === 'OK' ? <span className="tag ok">OK</span> : <span className="tag off">{r.errors.join('; ')}</span>}</td>
          </tr>)}
        </tbody></table></div>
        <ErrorBox error={error} />
        {result ? <div className="alert ok small">{d.confirmed}: {result.created}{result.errors.length > 0 && <ul>{result.errors.map(x => <li key={x}>{x}</li>)}</ul>}</div> : null}
        <div className="actions">
          {okRows.length > 0 && !result && <button type="button" onClick={() => onPreview(okRows.map(r => ({ lon: r.lon!, lat: r.lat!, label: r.code ?? '' })))}>{d.showAll}</button>}
          {!result && <button type="button" className="danger" disabled={busy} onClick={async () => {
            setBusy(true); try { await api.geoImportDiscard(projectId, batch.batchId); setBatch(null); onPreview([]) } catch (e) { setError(e) } finally { setBusy(false) }
          }}>{d.discard}</button>}
          {!result && batch.rowCount > batch.errorCount && <button type="button" className="primary" disabled={busy} onClick={async () => {
            setBusy(true); try { setResult(await api.geoImportConfirm(projectId, batch.batchId)) } catch (e) { setError(e) } finally { setBusy(false) }
          }}>{d.confirm}</button>}
          {result && <NavButton kind="next" onClick={onDone}>{d.pending}</NavButton>}
        </div>
      </>}
    </>
  )
}

// ------------------------------------------------------------------ vị trí chiều sâu (GIS-R03 SRS-028…033, R02-07)
interface DepthRow { depthId: string; pointId: string; sensorId: string; elementId: string | null; measuredDepthM: number; tipElevationM: number | null; verticalDatum: string | null
  inclined: boolean; sourceDoc: string; effectiveFrom: string; status: string; createdBy: string; note: string | null }

function Depths({ d, me, projectId, objs, preselect, onChanged }: { d: D; me: Me; projectId: string; objs: Obj[]; preselect: string | null; onChanged: () => void }) {
  const [rows, setRows] = useState<DepthRow[] | null>(null)
  const [point, setPoint] = useState(preselect && objs.some(o => o.id === preselect && o.kind === 'POINT') ? preselect : '')
  const [sensors, setSensors] = useState<{ sensorId: string; label: string; elementId: string | null }[] | null>(null)
  const [sensor, setSensor] = useState('')
  const [md, setMd] = useState(''), [tip, setTip] = useState(''), [datum, setDatum] = useState(''), [incl, setIncl] = useState(false), [doc, setDoc] = useState(''), [note, setNote] = useState('')
  const [from, setFrom] = useState(nowLocal)
  const [rejecting, setRejecting] = useState<string | null>(null), [reason, setReason] = useState('')
  const [error, setError] = useState<unknown>(null), [busy, setBusy] = useState(false), [saved, setSaved] = useState(false)
  const load = useCallback(() => http.get<DepthRow[]>(`/api/v1/projects/${projectId}/depths`).then(setRows, setError), [projectId])
  useEffect(() => { void load() }, [load])
  useEffect(() => {
    setSensors(null); setSensor('')
    if (!point) return
    api.point(point).then(pd => setSensors(pd.installations.filter(i => i.current).map(i => ({
      sensorId: i.sensorId, elementId: i.elementId, label: `${i.sensorSerial} · ${i.sensorModel}${i.elementCode ? ' · ' + i.elementCode : ''}` }))), setError)
  }, [point])
  const code = (id: string) => objs.find(o => o.id === id)?.code ?? id.slice(0, 8)
  const pending = rows?.filter(r => r.status === 'DRAFT') ?? []
  const act = async (id: string, approve: boolean) => {
    setBusy(true); setError(null)
    try { await http.post(`/api/v1/depths/${id}/${approve ? 'approve' : 'reject'}`, approve ? undefined : { reason: reason.trim() }); setRejecting(null); setReason(''); await load(); onChanged() }
    catch (e) { setError(e) } finally { setBusy(false) }
  }
  return (
    <>
      <ErrorBox error={error} />
      <h4>{d.depthPending}</h4>
      {!rows ? <p className="muted">…</p> : pending.length === 0 ? <p className="muted small">{d.none}</p> : <ul className="items geo-list">
        {pending.map(r => <li key={r.depthId} className="static">
          <span><b className="mono">{code(r.pointId)}</b> · MD {r.measuredDepthM} m{r.tipElevationM != null && ` · ${r.tipElevationM} m (${r.verticalDatum})`}{r.inclined && ' · xiên'}</span>
          <span className="small muted">{r.sourceDoc}{r.createdBy === me.accountId && ` · ${d.byYou}`}</span>
          <div className="actions left">
            <button type="button" className="small primary" disabled={busy} onClick={() => act(r.depthId, true)}>{d.approve}</button>
            <button type="button" className="small danger" disabled={busy} onClick={() => { setRejecting(r.depthId); setReason('') }}>{d.reject}</button>
          </div>
          {rejecting === r.depthId && <form className="inline-form" onSubmit={e => { e.preventDefault(); if (reason.trim()) void act(r.depthId, false) }}>
            <input autoFocus placeholder={d.reason} value={reason} maxLength={500} onChange={e => setReason(e.target.value)} />
            <button type="submit" className="small danger" disabled={busy || !reason.trim()}>{d.reject}</button>
          </form>}
        </li>)}
      </ul>}
      <h4>{d.depthNew}</h4>
      <p className="small muted">{d.depthHint}</p>
      <form onSubmit={async e => {
        e.preventDefault(); const s = sensors?.find(x => x.sensorId === sensor); if (!s) return
        setBusy(true); setError(null); setSaved(false)
        try {
          await http.post(`/api/v1/projects/${projectId}/depths`, {
            pointId: point, sensorId: s.sensorId, elementId: s.elementId, measuredDepthM: Number(md), tipElevationM: num(tip), verticalDatum: datum.trim() || null,
            inclined: incl, sourceDoc: doc.trim(), effectiveFrom: toIso(from), note: note.trim() || null,
          })
          setSaved(true); setMd(''); setTip(''); await load(); onChanged()
        } catch (err) { setError(err) } finally { setBusy(false) }
      }}>
        <label>{d.point}<select required value={point} onChange={e => setPoint(e.target.value)}>
          <option value="">{d.choose}</option>{objs.filter(o => o.kind === 'POINT').map(o => <option key={o.id} value={o.id}>{o.code} – {o.name}</option>)}</select></label>
        {point && sensors?.length === 0 && <p className="small alert warn">{d.noSensor}</p>}
        {sensors && sensors.length > 0 && <label>{d.sensor}<select required value={sensor} onChange={e => setSensor(e.target.value)}>
          <option value="">{d.choose}</option>{sensors.map(x => <option key={x.sensorId} value={x.sensorId}>{x.label}</option>)}</select></label>}
        <div className="grid2">
          <label>{d.md}<input required inputMode="decimal" pattern="[0-9]+(\.[0-9]+)?" value={md} onChange={e => setMd(e.target.value)} /></label>
          <label>{d.tipElev}<input inputMode="decimal" pattern="-?[0-9]+(\.[0-9]+)?" value={tip} onChange={e => setTip(e.target.value)} /></label>
        </div>
        <label>{d.datum}<input maxLength={100} required={tip.trim() !== ''} value={datum} onChange={e => setDatum(e.target.value)} /></label>
        <label className="check"><input type="checkbox" checked={incl} onChange={e => setIncl(e.target.checked)} />{d.inclined}</label>
        <label>{d.doc}<input required maxLength={500} value={doc} onChange={e => setDoc(e.target.value)} /></label>
        <div className="grid2">
          <label>{d.from}<input type="datetime-local" required value={from} onChange={e => setFrom(e.target.value)} /></label>
          <label>{d.note}<input maxLength={500} value={note} onChange={e => setNote(e.target.value)} /></label>
        </div>
        {saved && <div className="alert ok small">{d.saved}</div>}
        <div className="actions"><button type="submit" className="primary" disabled={busy || !sensor}>{d.save}</button></div>
      </form>
    </>
  )
}
