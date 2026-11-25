import { useContext, useEffect, useMemo, useState } from 'react'
import { http } from '../api'
import { LangContext } from '../i18n'
import { ErrorBox } from '../ui'
import { so3 } from '../so'

/**
 * GIS-W3 – phân tích không gian trong Menu 02 (GIS-R04, QĐ-GIS04-01…06).
 * Ba chế độ Điểm đo / Theo thời gian / So sánh (QĐ-GIS04-02); không heatmap/nội suy mặc định (QĐ-GIS04-01/03);
 * asOf theo thời điểm đo (QĐ-GIS04-04); gợi ý chỉ là hỗ trợ (QĐ-GIS04-05); thang màu khóa được khi so các thời điểm (QĐ-GIS04-06).
 * Màu giá trị là thang số liệu, KHÔNG phải mức cảnh báo.
 */

export type Mode = 'diem' | 'thoigian' | 'sosanh'

export interface QuantityInfo { code: string; dimension: string; unit: string; points: number; locatedPoints: number; measurements: number; pointCodes?: string[] }
/** Nhãn chọn đại lượng theo TÊN ĐIỂM ĐO (CV1, WTL1…) thay mã đại lượng – chủ dự án 25/11. */
const pointsLabel = (q: QuantityInfo) => { const c = q.pointCodes ?? []; return c.length === 0 ? q.code : c.length <= 4 ? c.join(', ') : `${c.slice(0, 4).join(', ')} +${c.length - 4}` }
export interface SnapReading {
  measurementId: string; measurementCode: string; quantityCode: string; source: 'MEASURED' | 'DERIVED'; value: number | null; unit: string
  measuredAtUtc: string | null; receivedAtUtc: string | null; computedAtUtc: string | null; dataQuality: string; status: string; reason: string | null
  sampleId: string | null; calculationRunId: string | null; calibrationId: string | null; method: string | null; eligible: boolean
}
export interface SnapPoint {
  pointId: string; code: string; name: string; pointType: string; geometryId: string; geometryRevision: number; locationStatus: string; coordinates: [number, number]
  value: number | null; unit: string; valueStatus: string; measuredAtUtc: string | null; readings: SnapReading[]
  alarm: string; dataQuality: string; connectivity: string; freshness: string; ageSeconds: number | null
}
export interface Snapshot {
  snapshotId: string; requestFingerprint: string; asOfUtc: string; dataCutoffUtc: string; quantity: { code: string; dimension: string; unit: string }
  qualityPolicy: string; truncated: boolean; points: SnapPoint[]
  summary: { distinctPoints: number; withValue: number; noData: number; multipleElements: number; excluded: number; noMeasurement: number; unlocatedInProject: number }
  legend: { mode: string; unit: string; min: number | null; max: number | null; fixedScale: boolean; scaleNote: string }
  provenance: { methodId: string; methodVersion: string; estimated: boolean; inputCount: number; excludedCount: number; freshnessPolicy: string; qaNote: string }
}
export interface Scale { min: number; max: number; locked: boolean }

const T = {
  vi: {
    modes: { diem: 'Điểm đo', thoigian: 'Theo thời gian', sosanh: 'So sánh' } as Record<Mode, string>,
    quantity: 'Đại lượng', onlyLocation: '— chỉ vị trí —', now: 'Bây giờ', asOf: 'Thời điểm xem', window: 'Khoảng', lock: 'Khóa thang màu',
    policy: 'Hiện cả số bị gắn cờ', loading: 'Đang tải…', valueLegend: 'Thang giá trị (không phải mức cảnh báo)', noValue: 'Chưa có số / bị loại', multi: 'Nhiều phần tử',
    summary: (s: Snapshot['summary']) => `${s.withValue}/${s.distinctPoints} điểm có số · ${s.noData} chưa có số · ${s.multipleElements} nhiều phần tử · ${s.excluded} bị loại · ${s.unlocatedInProject} chưa định vị`,
    pickA: 'Chọn điểm A trên bản đồ', pickB: 'Chọn điểm B trên bản đồ', compare: 'So sánh hai điểm', clear: 'Chọn lại', close: 'Đóng',
    comparable: 'So sánh được', notComparable: 'Không so sánh được', delta: 'Chênh lệch A − B', skew: 'Lệch thời điểm đo', distance: 'Khoảng cách',
    maxSkew: 'Lệch tối đa cho phép (giây)', chooseElement: 'Chọn phép đo', limitations: 'Giới hạn',
    area: 'Thống kê vùng', drawHint: 'Bấm lên bản đồ để đặt các đỉnh vùng (≥ 3), rồi bấm "Xong".', done: 'Xong', cancel: 'Hủy', redraw: 'Vẽ lại',
    vertices: 'đỉnh', areaM2: 'Diện tích', points: 'Điểm trong vùng', stations: 'Trạm', sensors: 'Cảm biến đang lắp', unlocatedNote: 'Điểm chưa định vị không xét được trong vùng',
    kind: 'Loại vị trí', all: 'Tất cả', design: 'Thiết kế', asBuilt: 'Hoàn công', mixed: 'Bối cảnh lẫn – không tổng hợp', stats: 'Thống kê (chỉ số hợp lệ)',
    recs: 'Việc cần xem xét', recsNote: 'Hỗ trợ xem xét theo quy tắc – không phải kết luận an toàn.', open: 'Mở',
    nearby: 'Điểm lân cận', radius: 'Bán kính', find: 'Tìm', none: 'Không có.', m: 'm',
    analysis: 'Phân tích', density: 'Mật độ điểm (không phải giá trị đo)', interp: 'Nội suy không gian – khóa (cần điều kiện kỹ thuật được kỹ sư duyệt, QĐ-GIS04-03)',
    reading: 'Giá trị tại thời điểm xem', measured: 'Đo', derived: 'Tính từ công thức', received: 'nhận', computed: 'tính', run: 'lần tính',
    status: { OK: 'Hợp lệ', NO_DATA: 'Chưa có số', NOT_NUMERIC: 'Không phải số (lỗi đo)', UNIT_MISMATCH: 'Sai đơn vị', FLAGGED_SOURCE: 'Nguồn gắn cờ', NOT_COMPUTED: 'Không tính được', FLAGGED_SUSPECT: 'Nghi ngờ', FLAGGED_INVALID: 'Không hợp lệ', MULTIPLE_ELEMENTS: 'Nhiều phần tử – chọn ở chi tiết', EXCLUDED: 'Bị loại', NO_MEASUREMENT: 'Không có phép đo' } as Record<string, string>,
    reason: { A_NO_MEASUREMENT: 'A không có phép đo', B_NO_MEASUREMENT: 'B không có phép đo', A_NEED_ELEMENT_SELECTION: 'A có nhiều phép đo – chọn một', B_NEED_ELEMENT_SELECTION: 'B có nhiều phép đo – chọn một', QUANTITY_MISMATCH: 'Khác đại lượng', UNIT_MISMATCH: 'Khác đơn vị', TIME_SKEW_EXCEEDED: 'Lệch thời điểm đo vượt mức cho phép', NOT_BOTH_LOCATED: 'Chưa đủ vị trí để tính khoảng cách' } as Record<string, string>,
  },
  en: {
    modes: { diem: 'Points', thoigian: 'Over time', sosanh: 'Compare' } as Record<Mode, string>,
    quantity: 'Quantity', onlyLocation: '— location only —', now: 'Now', asOf: 'View time', window: 'Range', lock: 'Lock colour scale',
    policy: 'Show flagged values', loading: 'Loading…', valueLegend: 'Value scale (not an alarm level)', noValue: 'No value / excluded', multi: 'Multiple elements',
    summary: (s: Snapshot['summary']) => `${s.withValue}/${s.distinctPoints} points with value · ${s.noData} no data · ${s.multipleElements} multi-element · ${s.excluded} excluded · ${s.unlocatedInProject} not located`,
    pickA: 'Pick point A on the map', pickB: 'Pick point B on the map', compare: 'Compare two points', clear: 'Reset', close: 'Close',
    comparable: 'Comparable', notComparable: 'Not comparable', delta: 'Difference A − B', skew: 'Measured-time skew', distance: 'Distance',
    maxSkew: 'Max allowed skew (s)', chooseElement: 'Choose measurement', limitations: 'Limitations',
    area: 'Area statistics', drawHint: 'Click the map to place polygon vertices (≥ 3), then click "Done".', done: 'Done', cancel: 'Cancel', redraw: 'Redraw',
    vertices: 'vertices', areaM2: 'Area', points: 'Points in area', stations: 'Stations', sensors: 'Installed sensors', unlocatedNote: 'Unlocated points cannot be tested against the area',
    kind: 'Location type', all: 'All', design: 'Design', asBuilt: 'As-built', mixed: 'Mixed context – not aggregated', stats: 'Statistics (valid values only)',
    recs: 'Items to review', recsNote: 'Rule-based review aid – not a safety conclusion.', open: 'Open',
    nearby: 'Nearby points', radius: 'Radius', find: 'Find', none: 'None.', m: 'm',
    analysis: 'Analysis', density: 'Point density (not measured values)', interp: 'Spatial interpolation – locked (requires engineer-approved conditions, QĐ-GIS04-03)',
    reading: 'Value at view time', measured: 'Measured', derived: 'Derived (formula)', received: 'received', computed: 'computed', run: 'run',
    status: { OK: 'Valid', NO_DATA: 'No data', NOT_NUMERIC: 'Not numeric (acquisition error)', UNIT_MISMATCH: 'Unit mismatch', FLAGGED_SOURCE: 'Flagged by source', NOT_COMPUTED: 'Not computable', FLAGGED_SUSPECT: 'Suspect', FLAGGED_INVALID: 'Invalid', MULTIPLE_ELEMENTS: 'Multiple elements – choose in details', EXCLUDED: 'Excluded', NO_MEASUREMENT: 'No measurement' } as Record<string, string>,
    reason: { A_NO_MEASUREMENT: 'A has no measurement', B_NO_MEASUREMENT: 'B has no measurement', A_NEED_ELEMENT_SELECTION: 'A has several measurements – choose one', B_NEED_ELEMENT_SELECTION: 'B has several measurements – choose one', QUANTITY_MISMATCH: 'Different quantity', UNIT_MISMATCH: 'Different unit', TIME_SKEW_EXCEEDED: 'Measured-time skew exceeds limit', NOT_BOTH_LOCATED: 'Not both located – no distance' } as Record<string, string>,
  },
}
export type AD = typeof T.vi
export function useAD(): AD { return T[useContext(LangContext)] }

// Thang màu tuần tự trung tính (cividis) – không dùng xanh/đỏ để tránh hiểu nhầm thành an toàn/cảnh báo (SRS-020/048).
const RAMP = ['#00224e', '#35456c', '#666970', '#948e77', '#c8b866', '#fee838']
export const NO_VALUE_COLOR = '#c3cad1'
export const MULTI_COLOR = '#4a5560'
export function colorFor(v: number, s: Scale) {
  const t = s.max > s.min ? Math.min(1, Math.max(0, (v - s.min) / (s.max - s.min))) : 0.5
  const x = t * (RAMP.length - 1), i = Math.min(RAMP.length - 2, Math.floor(x)), f = x - i
  const h = (c: string, k: number) => parseInt(c.slice(1 + 2 * k, 3 + 2 * k), 16)
  return '#' + [0, 1, 2].map(k => Math.round(h(RAMP[i], k) + (h(RAMP[i + 1], k) - h(RAMP[i], k)) * f).toString(16).padStart(2, '0')).join('')
}
export const fmtNum = (v: number) => so3(v) // 3 chữ số thập phân toàn hệ thống

export function fmtTime(iso: string | null | undefined, tz: string) {
  if (!iso) return '—'
  try { return new Intl.DateTimeFormat('sv-SE', { timeZone: tz, year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', second: '2-digit' }).format(new Date(iso)) } catch { return iso }
}
function tzOffset(tz: string) {
  try { return new Intl.DateTimeFormat('en-US', { timeZone: tz, timeZoneName: 'shortOffset' }).formatToParts(new Date()).find(p => p.type === 'timeZoneName')?.value ?? '' } catch { return '' }
}

// ------------------------------------------------------------------ thanh chế độ (dưới bản đồ)
const WINDOWS = [
  { key: '1d', label: '24h', steps: 24, ms: 3600_000 }, { key: '7d', label: '7d', steps: 168, ms: 3600_000 },
  { key: '30d', label: '30d', steps: 120, ms: 6 * 3600_000 }, { key: '90d', label: '90d', steps: 90, ms: 86400_000 }, { key: '365d', label: '1y', steps: 365, ms: 86400_000 },
]

export function AnalysisBar({ mode, setMode, quantities, quantity, setQuantity, asOf, setAsOf, tz, scale, setLocked, flags, setFlags, loading }: {
  mode: Mode; setMode: (m: Mode) => void; quantities: QuantityInfo[]; quantity: string; setQuantity: (q: string) => void
  asOf: string | null; setAsOf: (v: string | null) => void; tz: string; scale: Scale | null; setLocked: (b: boolean) => void
  flags: boolean; setFlags: (b: boolean) => void; loading: boolean
}) {
  const d = useAD()
  const [win, setWin] = useState(WINDOWS[1])
  const [end] = useState(() => Date.now())
  const pos = asOf ? Math.max(0, Math.min(win.steps, win.steps - Math.round((end - Date.parse(asOf)) / win.ms))) : win.steps
  const toLocalInput = (iso: string | null) => {
    const t = iso ? new Date(iso) : new Date()
    return new Date(t.getTime() - t.getTimezoneOffset() * 60000).toISOString().slice(0, 16)
  }
  return (
    <div className="map-modebar" role="toolbar" aria-label={d.analysis}>
      <div className="seg" role="group">
        {(['diem', 'thoigian', 'sosanh'] as const).map(m => <button key={m} type="button" className={mode === m ? 'on' : ''} aria-pressed={mode === m} onClick={() => setMode(m)}>{d.modes[m]}</button>)}
      </div>
      <select aria-label={d.quantity} value={quantity} onChange={e => setQuantity(e.target.value)}>
        <option value="">{d.onlyLocation}</option>
        {quantities.map(q => <option key={q.code} value={q.code} disabled={q.locatedPoints === 0}>{pointsLabel(q)} ({q.unit})</option>)}
      </select>
      {mode === 'thoigian' && <div className="timebar">
        <select aria-label={d.window} value={win.key} onChange={e => setWin(WINDOWS.find(w => w.key === e.target.value)!)}>
          {WINDOWS.map(w => <option key={w.key} value={w.key}>{w.label}</option>)}
        </select>
        <button type="button" className="small" aria-label="-" onClick={() => setAsOf(new Date(end - (win.steps - Math.max(0, pos - 1)) * win.ms).toISOString())}>◀</button>
        <input type="range" min={0} max={win.steps} value={pos} aria-label={d.asOf}
          onChange={e => { const v = Number(e.target.value); setAsOf(v >= win.steps ? null : new Date(end - (win.steps - v) * win.ms).toISOString()) }} />
        <button type="button" className="small" aria-label="+" onClick={() => setAsOf(pos + 1 >= win.steps ? null : new Date(end - (win.steps - pos - 1) * win.ms).toISOString())}>▶</button>
        <button type="button" className="small" onClick={() => setAsOf(null)}>{d.now}</button>
      </div>}
      {mode !== 'sosanh' && <input type="datetime-local" aria-label={d.asOf} value={toLocalInput(asOf)} max={toLocalInput(null)}
        onChange={e => { if (e.target.value) setAsOf(new Date(e.target.value).toISOString()) }} />}
      <span className="small muted nowrap">{asOf ? fmtTime(asOf, tz) : d.now} {tzOffset(tz)}</span>
      {quantity && mode !== 'sosanh' && <>
        <label className="check small"><input type="checkbox" checked={scale?.locked ?? false} onChange={e => setLocked(e.target.checked)} />{d.lock}</label>
        <label className="check small"><input type="checkbox" checked={flags} onChange={e => setFlags(e.target.checked)} />{d.policy}</label>
      </>}
      {loading && <span className="small muted">{d.loading}</span>}
    </div>
  )
}

export function ValueLegend({ snap, scale }: { snap: Snapshot; scale: Scale }) {
  const d = useAD()
  return (
    <div className="value-legend small">
      <div><b>{snap.quantity.code}</b> ({snap.legend.unit}) – {d.valueLegend}</div>
      <svg className="ramp" viewBox="0 0 200 10" preserveAspectRatio="none" aria-hidden="true">
        <defs><linearGradient id="vramp">{RAMP.map((c, i) => <stop key={c} offset={i / (RAMP.length - 1)} stopColor={c} />)}</linearGradient></defs>
        <rect width="200" height="10" fill="url(#vramp)" />
      </svg>
      <div className="ramp-ends"><span>{fmtNum(scale.min)}</span><span>{scale.locked ? '🔒' : ''}</span><span>{fmtNum(scale.max)}</span></div>
      <div><i className="dot nv" />{d.noValue} <i className="dot multi" />{d.multi}</div>
      <div className="muted">{d.summary(snap.summary)}</div>
      <div className="muted">{snap.provenance.methodId} · {snap.provenance.methodVersion} · n={snap.provenance.inputCount}, loại={snap.provenance.excludedCount}</div>
    </div>
  )
}

// ------------------------------------------------------------------ giá trị tại asOf trong panel điểm
export function SnapshotReadings({ point, tz }: { point: SnapPoint; tz: string }) {
  const d = useAD()
  return (
    <>
      <h4>{d.reading}</h4>
      <table className="grid small"><tbody>
        {point.readings.map(r => <tr key={r.measurementId}>
          <td><span className="mono">{r.measurementCode}</span><div className="muted">{r.source === 'DERIVED' ? d.derived : d.measured}</div></td>
          <td>{r.value != null ? <b>{fmtNum(r.value)} {r.unit}</b> : '—'}<div className="muted">{d.status[r.status] ?? r.status}{r.reason ? ` · ${r.reason}` : ''}</div></td>
          <td>{fmtTime(r.measuredAtUtc, tz)}<div className="muted">{r.receivedAtUtc ? `${d.received} ${fmtTime(r.receivedAtUtc, tz)}` : r.computedAtUtc ? `${d.computed} ${fmtTime(r.computedAtUtc, tz)}` : ''}</div>
            {r.calculationRunId && <div className="muted mono">{d.run} {r.calculationRunId.slice(0, 8)}</div>}</td>
        </tr>)}
      </tbody></table>
    </>
  )
}

// ------------------------------------------------------------------ lân cận
export function NearbyBlock({ projectId, pointId, onPick }: { projectId: string; pointId: string; onPick: (id: string) => void }) {
  const d = useAD()
  const [r, setR] = useState(500)
  const [items, setItems] = useState<{ pointId: string; code: string; name: string; distanceMeters: number }[] | null>(null)
  const [error, setError] = useState<unknown>(null)
  return (
    <>
      <h4>{d.nearby}</h4>
      <div className="inline-form">
        <select aria-label={d.radius} value={r} onChange={e => setR(Number(e.target.value))}>
          {[100, 250, 500, 1000, 2500, 5000, 10000].map(x => <option key={x} value={x}>{x >= 1000 ? `${x / 1000} km` : `${x} m`}</option>)}
        </select>
        <button type="button" className="small" onClick={async () => {
          setError(null)
          try { setItems((await http.get<{ items: typeof items }>(`/api/v1/projects/${projectId}/map/analysis/nearby?pointId=${pointId}&radiusMeters=${r}`)).items) } catch (e) { setError(e) }
        }}>{d.find}</button>
      </div>
      <ErrorBox error={error} />
      {items && (items.length === 0 ? <p className="small muted">{d.none}</p> :
        <ul className="plain small">{items.map(x => <li key={x.pointId}><button type="button" className="linklike" onClick={() => onPick(x.pointId)}>
          <span className="mono">{x.code}</span> {x.name}</button> – {x.distanceMeters.toFixed(1)} {d.m}</li>)}</ul>)}
    </>
  )
}

// ------------------------------------------------------------------ so sánh
interface CmpSide { point: { pointId: string; code: string; name: string }; reading: SnapReading | null; options: SnapReading[] }
interface CmpResult { comparable: boolean; reasons: string[]; delta: number | null; unit: string | null; timestampSkewSeconds: number | null; maxSkewSeconds: number; distanceMeters: number | null; a: CmpSide; b: CmpSide; limitations: string[] }

export function ComparePanel({ projectId, a, b, quantity, asOf, tz, onReset, onClose }: { projectId: string; a: string | null; b: string | null; quantity: string; asOf: string | null; tz: string; onReset: () => void; onClose: () => void }) {
  const d = useAD()
  const [ma, setMa] = useState<string>(''), [mb, setMb] = useState<string>('')
  const [skew, setSkew] = useState(600)
  const [res, setRes] = useState<CmpResult | null>(null)
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { setMa(''); setMb('') }, [a, b])
  useEffect(() => {
    if (!a || !b) { setRes(null); return }
    setError(null)
    http.post<CmpResult>(`/api/v1/projects/${projectId}/map/analysis/compare`, {
      pointIdA: a, pointIdB: b, measurementIdA: ma || null, measurementIdB: mb || null, quantityCode: quantity || null, asOfUtc: asOf, maxSkewSeconds: skew,
    }).then(setRes, setError)
  }, [projectId, a, b, ma, mb, quantity, asOf, skew])
  const Side = ({ s, label, val, set }: { s: CmpSide; label: string; val: string; set: (v: string) => void }) => (
    <div className="subcard">
      <b>{label}: <span className="mono">{s.point.code}</span></b> {s.point.name}
      {s.options.length > 1 && <label className="small">{d.chooseElement}<select value={val} onChange={e => set(e.target.value)}>
        <option value="">—</option>{s.options.map(o => <option key={o.measurementId} value={o.measurementId}>{o.measurementCode} ({o.quantityCode}, {o.unit})</option>)}</select></label>}
      {s.reading && <div className="small">{s.reading.value != null ? <b>{fmtNum(s.reading.value)} {s.reading.unit}</b> : '—'} · {d.status[s.reading.status] ?? s.reading.status}
        <div className="muted">{fmtTime(s.reading.measuredAtUtc, tz)} · {s.reading.source === 'DERIVED' ? d.derived : d.measured}</div></div>}
    </div>
  )
  return (
    <>
      <header className="panel-head"><h3>{d.compare}</h3><button type="button" className="icon" aria-label={d.close} onClick={onClose}>×</button></header>
      {!a ? <p className="alert">{d.pickA}</p> : !b ? <p className="alert">{d.pickB}</p> : null}
      <ErrorBox error={error} />
      {res && <>
        <Side s={res.a} label="A" val={ma} set={setMa} />
        <Side s={res.b} label="B" val={mb} set={setMb} />
        <div className={'alert ' + (res.comparable ? 'ok' : 'warn')}>
          <b>{res.comparable ? d.comparable : d.notComparable}</b>
          {res.reasons.length > 0 && <ul>{res.reasons.map(x => <li key={x}>{d.reason[x] ?? x}</li>)}</ul>}
        </div>
        <dl>
          {res.delta != null && <><dt>{d.delta}</dt><dd><b>{fmtNum(res.delta)} {res.unit}</b></dd></>}
          {res.timestampSkewSeconds != null && <><dt>{d.skew}</dt><dd>{res.timestampSkewSeconds} s</dd></>}
          {res.distanceMeters != null && <><dt>{d.distance}</dt><dd>{res.distanceMeters.toFixed(1)} {d.m}</dd></>}
        </dl>
        <label className="small">{d.maxSkew}<input type="number" min={0} max={604800} value={skew} onChange={e => setSkew(Number(e.target.value) || 0)} /></label>
        <details><summary className="small">{d.limitations}</summary><ul className="plain small">{res.limitations.map(x => <li key={x}>{x}</li>)}</ul></details>
      </>}
      <div className="actions left"><button type="button" onClick={onReset}>{d.clear}</button></div>
    </>
  )
}

// ------------------------------------------------------------------ thống kê vùng
interface AreaResult {
  areaSquareMeters: number; distinctPoints: number; stations: number; sensorsInstalled: number; unlocatedInProject: number; geometryKind: string
  points: { pointId: string; code: string; name: string }[]; note: string
  quantity: null | { code: string; unit: string; pointsWithMeasurement: number; measurements: number; validReadings: number; noData: number; excluded: number; mixedContext: boolean; mixedReasons: string[]; stats: null | { n: number; min: number; max: number; median: number; mean: number } }
}

export function AreaPanel({ projectId, drawing, vertices, quantity, asOf, onDone, onRedraw, onClose }: {
  projectId: string; drawing: boolean; vertices: [number, number][]; quantity: string; asOf: string | null; onDone: () => void; onRedraw: () => void; onClose: () => void
}) {
  const d = useAD()
  const [kind, setKind] = useState('ALL')
  const [res, setRes] = useState<AreaResult | null>(null)
  const [error, setError] = useState<unknown>(null)
  const ring = useMemo(() => drawing || vertices.length < 3 ? null : [...vertices, vertices[0]], [drawing, vertices])
  useEffect(() => {
    if (!ring) { setRes(null); return }
    setError(null)
    http.post<AreaResult>(`/api/v1/projects/${projectId}/map/analysis/areas/summary`, { polygon: ring, asOfUtc: asOf, quantityCode: quantity || null, geometryKind: kind }).then(setRes, setError)
  }, [projectId, ring, quantity, asOf, kind])
  return (
    <>
      <header className="panel-head"><h3>{d.area}</h3><button type="button" className="icon" aria-label={d.close} onClick={onClose}>×</button></header>
      {drawing && <>
        <p className="alert">{d.drawHint}</p>
        <p className="small">{vertices.length} {d.vertices}</p>
        <div className="actions left"><button type="button" className="primary" disabled={vertices.length < 3} onClick={onDone}>{d.done}</button><button type="button" onClick={onClose}>{d.cancel}</button></div>
      </>}
      <ErrorBox error={error} />
      {!drawing && <label className="inline">{d.kind}<select value={kind} onChange={e => setKind(e.target.value)}>
        <option value="ALL">{d.all}</option><option value="DESIGN">{d.design}</option><option value="AS_BUILT">{d.asBuilt}</option></select></label>}
      {res && !drawing && <>
        <dl>
          <dt>{d.areaM2}</dt><dd>{res.areaSquareMeters >= 1e6 ? `${(res.areaSquareMeters / 1e6).toFixed(3)} km²` : `${res.areaSquareMeters.toFixed(0)} m²`}</dd>
          <dt>{d.points}</dt><dd><b>{res.distinctPoints}</b></dd>
          <dt>{d.stations}</dt><dd>{res.stations}</dd>
          <dt>{d.sensors}</dt><dd>{res.sensorsInstalled}</dd>
        </dl>
        <p className="small muted">{d.unlocatedNote}: {res.unlocatedInProject}. {res.note}</p>
        {res.quantity && <div className="subcard small">
          <b>{res.quantity.code}</b> ({res.quantity.unit}) · {res.quantity.validReadings}/{res.quantity.measurements} hợp lệ · {res.quantity.noData} chưa có số · {res.quantity.excluded} bị loại
          {res.quantity.mixedContext ? <div className="alert warn">{d.mixed}<ul>{res.quantity.mixedReasons.map(x => <li key={x}>{x}</li>)}</ul></div>
            : res.quantity.stats && <dl><dt>{d.stats}</dt><dd>n = {res.quantity.stats.n}</dd>
              <dt>min / max</dt><dd>{fmtNum(res.quantity.stats.min)} / {fmtNum(res.quantity.stats.max)}</dd>
              <dt>median / mean</dt><dd>{fmtNum(res.quantity.stats.median)} / {fmtNum(res.quantity.stats.mean)}</dd></dl>}
        </div>}
        {res.points.length > 0 && <details><summary className="small">{d.points} ({res.points.length})</summary>
          <ul className="plain small">{res.points.map(p => <li key={p.pointId}><span className="mono">{p.code}</span> {p.name}</li>)}</ul></details>}
        <div className="actions left"><button type="button" onClick={onRedraw}>{d.redraw}</button></div>
      </>}
    </>
  )
}

// ------------------------------------------------------------------ việc cần xem xét
export interface RecItem { actionKey: string; reasonCode: string; objectKind: string; objectId: string; code: string; name: string; targetMenu: string; action: string; evidenceRefs: string[] }

export function RecsPanel({ projectId, rev, onAction, onClose }: { projectId: string; rev: number; onAction: (r: RecItem) => void; onClose: () => void }) {
  const d = useAD()
  const [items, setItems] = useState<RecItem[] | null>(null)
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { http.get<{ items: RecItem[] }>(`/api/v1/projects/${projectId}/map/analysis/recommendations`).then(r => setItems(r.items), setError) }, [projectId, rev])
  const groups = useMemo(() => {
    const m = new Map<string, RecItem[]>()
    for (const x of items ?? []) m.set(x.reasonCode, [...(m.get(x.reasonCode) ?? []), x])
    return [...m.entries()]
  }, [items])
  return (
    <>
      <header className="panel-head"><h3>{d.recs}{items ? ` (${items.length})` : ''}</h3><button type="button" className="icon" aria-label={d.close} onClick={onClose}>×</button></header>
      <p className="small muted">{d.recsNote}</p>
      <ErrorBox error={error} />
      {items?.length === 0 && <p className="muted">{d.none}</p>}
      {groups.map(([code, xs]) => <details key={code} open={xs.length <= 5}>
        <summary><b>{xs[0].action}</b> <span className="tag">{xs.length}</span> <span className="small muted mono">{code}</span></summary>
        <ul className="items">{xs.map(x => <li key={x.actionKey} onClick={() => onAction(x)}>
          <span><span className="mono">{x.code}</span> {x.name} <span className="small muted">→ M{x.targetMenu}</span></span>
        </li>)}</ul>
      </details>)}
    </>
  )
}
