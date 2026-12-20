import { useMemo, useState } from 'react'
import { CopyResult, SheetGrid } from './SheetGrid'
import { toNum, type ColSpec } from './sheet'
import { isoVn, parseWith, resolveOrder } from '../ngay'
import { CANH_BAO_TAM } from './toolsdanhmuc'

/**
 * Tools – nhóm "Đập – hồ chứa" dùng LÕI Dam Safe với số liệu nhập tay (chủ dự án 30/11/2026: mỗi lõi một thẻ, đưa lại HST với lõi HST-2).
 * Mỗi thẻ có ô nhập riêng; kết quả theo khuôn chung (chỉ số → phương trình → kết luận bằng lời → bảng → đồ thị → ghi chú) – giống hệt báo cáo PDF/Word/Excel.
 * Số liệu không lưu trên máy chủ. Từ điển vi/en riêng (CO_TU_DIEN_RIENG).
 */
export const DS_IDS = ['ds-hst', 'ds-seepage', 'ds-stability', 'ds-thermal', 'ds-fem'] as const
export type DsId = typeof DS_IDS[number]

export const DS_TEXT = {
  vi: {
    names: { 'ds-hst': 'Chuyển vị đập (HST)', 'ds-seepage': 'Thấm và áp lực đẩy nổi', 'ds-stability': 'Ổn định đập trọng lực', 'ds-thermal': 'Khe và biến dạng nhiệt', 'ds-fem': 'FEM mặt cắt 2D / vòm 3D' } as Record<DsId, string>,
    fields: { 'ds-hst': 'Đập – hồ chứa', 'ds-seepage': 'Đập – hồ chứa', 'ds-stability': 'Đập – hồ chứa', 'ds-thermal': 'Đập – hồ chứa', 'ds-fem': 'Đập – hồ chứa' } as Record<DsId, string>,
    sums: {
      'ds-hst': 'Lõi HST-2 của Dam Safe: tách thành phần thủy tĩnh – mùa – thời gian, tự chọn mô hình theo sai số ngoài mẫu (18 ứng viên), khoảng dự kiến, lần đo bất thường, dự báo theo kịch bản mực nước.',
      'ds-seepage': 'Cột nước từ piezometer, gradient thủy lực, đẩy nổi đáy thực đo so với thiết kế, lưu lượng thấm chuẩn hóa Q = C·ΔHⁿ, hiệu quả hàng thoát nước, sàng lọc dấu hiệu xói ngầm. Thẻ con Dự báo: áp lực nước lỗ rỗng theo mực hồ, mưa (ARX · Kalman · học máy · thấm 1D), tương quan trễ.',
      'ds-stability': 'Mặt cắt đa giác + tổ hợp tải (MNDBT, lũ, động đất, mất thoát nước): hệ số trượt, lật, ứng suất đáy, đáy nứt; khối nêm vai đập (Hoek – Bray).',
      'ds-thermal': 'Tách ảnh hưởng nhiệt khỏi độ mở khe; tách biến dạng nhiệt / cơ học, ứng suất bê tông và cốt thép; phát hiện lần đo bất thường, đứng số, bước nhảy.',
      'ds-fem': 'Ứng suất – chuyển vị mặt cắt đập 2D (biến dạng phẳng, nhiệt nội suy từ nhiệt kế) và đập vòm 3D (phần tử khối) – có lực đẩy vòm lên vai.',
    } as Record<DsId, string>,
    project: 'Tên đối tượng (in trên báo cáo)', sample: 'Số liệu mẫu', clear: 'Xóa', solve: 'Tính', solving: 'Đang tính…', export: 'Xuất báo cáo', locked: 'Mở khóa miễn phí để xuất Word/Excel',
    step1: '1. Số liệu', step2: '2. Thông số', step3: '3. Kết quả', concl: 'Kết quả – tóm tắt dễ hiểu', eq: 'Phương trình / hàm số (hệ số đã tính):', inputs: 'Thông số nhập', notes: 'Ghi chú',
    expert: 'Kết quả là tính toán từ số liệu bạn nhập bằng lõi Dam Safe – cần kỹ sư chuyên ngành đánh giá trước khi dùng cho quyết định kỹ thuật.',
    date: 'Ngày đo', h: 'Mực nước hồ H (m)', y: 'Giá trị chuyển vị', unit: 'Đơn vị chuyển vị', horizon: 'Thời hạn dự báo (ngày)', scen: 'Kịch bản mực nước', repeat: 'Lặp lại năm trước', hold: 'Giữ mực nước', holdL: 'Mực nước giữ (m)',
    piezo: 'Đầu đo áp lực (piezometer)', code: 'Mã', p: 'Áp lực (kPa)', z: 'Cao độ đầu đo z (m)', zone: 'Vùng thủy lực', xb: 'Vị trí trên đáy x (m, tùy chọn)', abs: 'Áp suất tuyệt đối (có/không)', atm: 'P khí quyển (kPa)',
    pairs: 'Cặp đầu đo tính gradient', a: 'Đầu đo 1', b: 'Đầu đo 2', l: 'Chiều dài đường thấm L (m)',
    uplift: 'Đẩy nổi đáy', B: 'Bề rộng đáy B (m)', h1: 'Độ sâu nước thượng lưu H₁ (m)', h2: 'Độ sâu nước hạ lưu H₂ (m)', dx: 'Vị trí hàng thoát nước x_d (m)', e: 'Hiệu quả thoát nước E (%)', fromPz: 'Lấy áp lực các đầu đo có vị trí x làm điểm đo đẩy nổi',
    upTab: 'Điểm áp lực đẩy nổi đo thêm (tùy chọn)', x: 'x (m)', u: 'u (kPa)',
    flow: 'Lưu lượng thấm', q: 'Lưu lượng Q', dh: 'Chênh cột nước ΔH (m)', drain: 'Hàng thoát nước (giếng giảm áp)', hup: 'Mực nước TL (m)', hdr: 'Cột nước tại giếng (m)', hdn: 'Mực nước HL (m)',
    erosion: 'Sàng lọc xói ngầm', fr: 'Lưu lượng tăng ở cùng cột nước', gr: 'Gradient thấm tăng', de: 'Biến dạng bất thường lân cận', turbid: 'Hiện trường: nước đục / vật liệu cuốn theo', sink: 'Hiện trường: hố sụt / vùng ẩm mới',
    yes: 'Có', no: 'Không', unk: 'Chưa biết',
    section: 'Mặt cắt đập (đỉnh đa giác, ngược chiều kim đồng hồ, đáy y = 0, gót thượng lưu x = 0)', gc: 'Trọng lượng riêng bê tông (kN/m³)', c: 'Lực dính c (kPa)', phi: 'Góc ma sát φ (°)',
    cases: 'Tổ hợp tải', cname: 'Tên tổ hợp', kh: 'Hệ số động đất kh', silt: 'Chiều cao bùn (m)', siltG: 'γ bùn tương đương (kN/m³)', fs: 'FS trượt yêu cầu', ecase: 'E riêng (%)', meas: 'Dùng đẩy nổi thực đo (có/không)',
    measUp: 'Đẩy nổi thực đo trên đáy (tùy chọn)', wedge: 'Khối nêm vai đập (tùy chọn)', wF: 'Lực tác dụng F (kN): Fx; Fy; Fz', wN1: 'Pháp tuyến mặt 1: nx; ny; nz', wN2: 'Pháp tuyến mặt 2: nx; ny; nz',
    wA: 'Diện tích mặt 1; 2 (m²)', wC: 'c₁; φ₁; c₂; φ₂ (kPa, °)', wFs: 'FS yêu cầu', preview: 'Xem trước mặt cắt',
    joint: 'Khe – độ mở và nhiệt độ', w: 'Độ mở (mm)', temp: 'Nhiệt độ (°C)', mat: 'Vật liệu bê tông / cốt thép', E: 'E bê tông (GPa)', nu: 'Hệ số Poisson ν', alpha: 'Hệ số giãn nở α (1/°C)', creep: 'Hệ số từ biến φ', es: 'Es cốt thép (GPa)', fy: 'Giới hạn chảy fy (MPa)',
    strain: 'Biến dạng (strain gauge)', eps: 'ε tổng (με)', dT: 'ΔT (°C)', ns: 'ε no-stress (με, tùy chọn)', series: 'Chuỗi kiểm tra bất thường (một cảm biến)', v: 'Giá trị',
    mode: 'Bài toán', modeS: 'Mặt cắt 2D (biến dạng phẳng)', modeA: 'Đập vòm 3D', mesh: 'Bước lưới (m, 0 = tự chọn)', g: 'Trọng lượng riêng (kN/m³)', wu: 'Độ sâu nước TL (m)', wd: 'Độ sâu nước HL (m)', grav: 'Tính trọng lượng bản thân',
    temps: 'Nhiệt kế trong thân đập (tùy chọn)', tref: 'Nhiệt độ tham chiếu (°C)', R: 'Bán kính mặt thượng lưu R (m)', half: 'Nửa góc ở tâm (°)', H: 'Chiều cao vòm (m)', tb: 'Bề dày chân (m)', tc: 'Bề dày đỉnh (m)', wl: 'Độ sâu nước (m)', dTa: 'Thay đổi nhiệt độ ΔT (°C)',
    meshT: 'Ứng suất kéo chính σ₁ trên lưới (MPa)', minL: 'nhỏ nhất', maxL: 'lớn nhất', badNum: 'Không phải số', badDate: 'Ngày không đọc được',
  },
  en: {
    names: { 'ds-hst': 'Dam displacement (HST)', 'ds-seepage': 'Seepage and uplift', 'ds-stability': 'Gravity dam stability', 'ds-thermal': 'Joints and thermal strain', 'ds-fem': 'FEM 2D section / 3D arch' } as Record<DsId, string>,
    fields: { 'ds-hst': 'Dams – reservoirs', 'ds-seepage': 'Dams – reservoirs', 'ds-stability': 'Dams – reservoirs', 'ds-thermal': 'Dams – reservoirs', 'ds-fem': 'Dams – reservoirs' } as Record<DsId, string>,
    sums: {
      'ds-hst': 'Dam Safe HST-2 core: hydrostatic – seasonal – time separation, model chosen by out-of-sample error (18 candidates), expected band, anomalous readings, forecast under a level scenario.',
      'ds-seepage': 'Piezometric head, hydraulic gradient, measured vs design base uplift, normalised seepage flow Q = C·ΔHⁿ, drain effectiveness, internal erosion screening. Forecast sub-tab: pore pressure versus reservoir level and rainfall (ARX · Kalman · ML · 1D seepage), lag correlation.',
      'ds-stability': 'Polygon section + load cases (normal, flood, earthquake, drains lost): sliding FS, overturning, base stresses, cracked base; abutment wedge (Hoek – Bray).',
      'ds-thermal': 'Remove temperature from joint opening; split thermal / mechanical strain, concrete and rebar stress; detect anomalous, stuck and step-changed readings.',
      'ds-fem': 'Stress – displacement of a 2D dam section (plane strain, temperature interpolated from thermometers) and a 3D arch dam (solid elements) with abutment thrust.',
    } as Record<DsId, string>,
    project: 'Object name (printed on the report)', sample: 'Sample data', clear: 'Clear', solve: 'Compute', solving: 'Computing…', export: 'Export report', locked: 'Unlock for free to export Word/Excel',
    step1: '1. Data', step2: '2. Parameters', step3: '3. Results', concl: 'Results – plain summary', eq: 'Equation / function (computed coefficients):', inputs: 'Input data', notes: 'Notes',
    expert: 'Results are computed from your data with the Dam Safe cores – they must be reviewed by a qualified engineer before technical decisions.',
    date: 'Date', h: 'Reservoir level H (m)', y: 'Displacement value', unit: 'Displacement unit', horizon: 'Forecast horizon (days)', scen: 'Level scenario', repeat: "Repeat last year", hold: 'Hold level', holdL: 'Held level (m)',
    piezo: 'Piezometers', code: 'Code', p: 'Pressure (kPa)', z: 'Tip elevation z (m)', zone: 'Hydraulic zone', xb: 'Position on base x (m, optional)', abs: 'Absolute sensor (yes/no)', atm: 'Atmospheric P (kPa)',
    pairs: 'Piezometer pairs for gradient', a: 'Piezometer 1', b: 'Piezometer 2', l: 'Seepage path length L (m)',
    uplift: 'Base uplift', B: 'Base width B (m)', h1: 'Upstream water depth H₁ (m)', h2: 'Downstream water depth H₂ (m)', dx: 'Drain line position x_d (m)', e: 'Drain efficiency E (%)', fromPz: 'Use piezometers with a position x as uplift points',
    upTab: 'Additional measured uplift points (optional)', x: 'x (m)', u: 'u (kPa)',
    flow: 'Seepage flow', q: 'Flow Q', dh: 'Head difference ΔH (m)', drain: 'Drain line (relief wells)', hup: 'Upstream level (m)', hdr: 'Head at the drain (m)', hdn: 'Downstream level (m)',
    erosion: 'Internal erosion screening', fr: 'Flow rising at the same head', gr: 'Gradient rising', de: 'Abnormal deformation nearby', turbid: 'Field: turbid water / transported material', sink: 'Field: sinkhole / new wet area',
    yes: 'Yes', no: 'No', unk: 'Unknown',
    section: 'Dam section (polygon vertices, counter-clockwise, base y = 0, heel x = 0)', gc: 'Concrete unit weight (kN/m³)', c: 'Cohesion c (kPa)', phi: 'Friction angle φ (°)',
    cases: 'Load cases', cname: 'Case name', kh: 'Seismic coefficient kh', silt: 'Silt height (m)', siltG: 'Silt equivalent γ (kN/m³)', fs: 'Required sliding FS', ecase: 'Case E (%)', meas: 'Use measured uplift (yes/no)',
    measUp: 'Measured base uplift (optional)', wedge: 'Abutment wedge (optional)', wF: 'Applied force F (kN): Fx; Fy; Fz', wN1: 'Plane 1 normal: nx; ny; nz', wN2: 'Plane 2 normal: nx; ny; nz',
    wA: 'Areas of planes 1; 2 (m²)', wC: 'c₁; φ₁; c₂; φ₂ (kPa, °)', wFs: 'Required FS', preview: 'Section preview',
    joint: 'Joint – opening and temperature', w: 'Opening (mm)', temp: 'Temperature (°C)', mat: 'Concrete / rebar material', E: 'Concrete E (GPa)', nu: "Poisson's ratio ν", alpha: 'Thermal expansion α (1/°C)', creep: 'Creep coefficient φ', es: 'Rebar Es (GPa)', fy: 'Yield fy (MPa)',
    strain: 'Strain gauges', eps: 'Total ε (με)', dT: 'ΔT (°C)', ns: 'No-stress ε (με, optional)', series: 'Anomaly check series (one sensor)', v: 'Value',
    mode: 'Problem', modeS: '2D section (plane strain)', modeA: '3D arch dam', mesh: 'Mesh size (m, 0 = auto)', g: 'Unit weight (kN/m³)', wu: 'Upstream water depth (m)', wd: 'Downstream water depth (m)', grav: 'Include self-weight',
    temps: 'Thermometers in the dam body (optional)', tref: 'Reference temperature (°C)', R: 'Extrados radius R (m)', half: 'Half central angle (°)', H: 'Arch height (m)', tb: 'Base thickness (m)', tc: 'Crest thickness (m)', wl: 'Water depth (m)', dTa: 'Temperature change ΔT (°C)',
    meshT: 'Principal tension σ₁ on the mesh (MPa)', minL: 'min', maxL: 'max', badNum: 'Not a number', badDate: 'Unreadable date',
  },
}
type Dict = typeof DS_TEXT.vi
/** Khóa chữ khung kết quả chung. */
export type ResT = Pick<Dict, 'step3' | 'export' | 'locked' | 'concl' | 'eq' | 'inputs' | 'notes' | 'expert' | 'meshT' | 'minL' | 'maxL'>
// eslint-disable-next-line @typescript-eslint/no-explicit-any
type Any = any

export interface DsApi { post: <T>(path: string, body: unknown) => Promise<T>; download: (tool: string, fmt: string, body: unknown) => Promise<void> }

// ---------------------------------------------------------------- tiện ích
const n = (s: string | undefined) => { const v = toNum(s ?? ''); return Number.isFinite(v) ? v : undefined }
const yes = (s: string | undefined) => /^(c|co|có|y|yes|x|1|true|đúng)$/i.test((s ?? '').trim())
const day = (k: number) => { const d = new Date(Date.UTC(2024, 0, 1) + k * 86400000); return `${String(d.getUTCDate()).padStart(2, '0')}/${String(d.getUTCMonth() + 1).padStart(2, '0')}/${d.getUTCFullYear()}` }
/** Đọc cột ngày theo kiểu tự nhận trên cả cột (ngay.ts). */
function dates(cells: string[]): (string | null)[] { const o = resolveOrder('auto', cells).order; return cells.map(c => { const p = parseWith(c ?? '', o); return p ? isoVn(p) : null }) }
const filled = (rows: string[][]) => rows.filter(r => r.some(c => (c ?? '').trim() !== ''))
function rng(seed: number) { let s = seed >>> 0; return () => { s = (1664525 * s + 1013904223) >>> 0; return (s + 0.5) / 4294967296 } }
const fmt = (v: unknown) => typeof v === 'number' ? (Math.abs(v) >= 1e5 || (Math.abs(v) < 1e-3 && v !== 0) ? v.toExponential(3) : v.toLocaleString(undefined, { maximumFractionDigits: 4 })) : v == null ? '—' : String(v)

function F({ label, value, set, ph }: { label: string; value: string; set: (v: string) => void; ph?: string }) {
  return <label>{label}<input value={value} onChange={e => set(e.target.value)} inputMode="decimal" placeholder={ph} /></label>
}

// ---------------------------------------------------------------- thẻ
export function DsTool({ id, office, onUnlock, lang, api }: { id: DsId; office: boolean; onUnlock: () => void; lang: string; api: DsApi }) {
  const t: Dict = lang === 'en' ? DS_TEXT.en : DS_TEXT.vi
  const [name, setName] = useState('')
  const [res, setRes] = useState<Any>(null); const [err, setErr] = useState<string | null>(null); const [busy, setBusy] = useState(false); const [last, setLast] = useState<unknown>(null)
  const path = id.replace('ds-', 'ds/')
  const run = async (body: unknown) => {
    setBusy(true); setErr(null)
    try { const r = await api.post<Any>('/' + path, body); setRes(r); setLast(body) } catch (e) { setRes(null); setErr(e instanceof Error ? e.message : String(e)) } finally { setBusy(false) }
  }
  const exp = async (f: string) => {
    if (f !== 'pdf' && !office) { onUnlock(); return }
    setBusy(true); setErr(null)
    try { await api.download(path, f, last) } catch (e) { setErr(e instanceof Error ? e.message : String(e)) } finally { setBusy(false) }
  }
  const props = { t, lang, name, busy, run: (b: Record<string, unknown>) => run({ name: name || undefined, ...b }), clear: () => setRes(null) }
  return <div className="fc-tool ds-tool">
    <div className="tl-panel">
      <label className="fc-name">{t.project}<input value={name} onChange={e => setName(e.target.value)} maxLength={120} /></label>
      {id === 'ds-hst' && <HstForm {...props} />}
      {id === 'ds-seepage' && <SeepForm {...props} />}
      {id === 'ds-stability' && <StabForm {...props} />}
      {id === 'ds-thermal' && <ThermForm {...props} />}
      {id === 'ds-fem' && <FemForm {...props} />}
      {err && <div className="alert err">{err}</div>}
    </div>
    {res && <DsResult r={res} t={t} busy={busy} office={office} onExport={exp} lang={lang} />}
  </div>
}
type FormProps = { t: Dict; lang: string; name: string; busy: boolean; run: (b: Record<string, unknown>) => void; clear: () => void }

function SolveBar({ t, busy, onSolve, onSample, onClear }: { t: Dict; busy: boolean; onSolve: () => void; onSample: () => void; onClear: () => void }) {
  return <div className="tl-solve ds-bar"><button type="button" className="small" onClick={onSample}>{t.sample}</button><button type="button" className="small" onClick={onClear}>{t.clear}</button>
    <span className="grow" /><button type="button" className="primary" disabled={busy} onClick={onSolve}>{busy ? t.solving : t.solve}</button></div>
}

// ---------------------------------------------------------------- 1. HST
function HstForm({ t, lang, busy, run, clear }: FormProps) {
  const [rows, setRows] = useState<string[][]>([]); const [unit, setUnit] = useState('mm'); const [hz, setHz] = useState('365'); const [sc, setSc] = useState('REPEAT_YEAR'); const [hold, setHold] = useState('')
  const cols: ColSpec[] = [{ key: 'd', label: t.date, kind: 'text', aliases: /ngay|date|thoi gian/ }, { key: 'h', label: t.h, kind: 'num', aliases: /muc nuoc|^h\b|level/ }, { key: 'y', label: t.y, kind: 'num', aliases: /chuyen vi|gia tri|displac|value/ }]
  const parsed = useMemo(() => {
    const f = filled(rows); const ds = dates(f.map(r => r[0])); const issues = new Map<string, string>(); const out: { t: string; h: number; y: number }[] = []
    f.forEach((r, i) => { const h = n(r[1]), y = n(r[2]); if (!ds[i]) issues.set(`${i}-0`, t.badDate); else if (h == null) issues.set(`${i}-1`, t.badNum); else if (y == null) issues.set(`${i}-2`, t.badNum); else out.push({ t: ds[i]!, h, y }) })
    return { out, issues }
  }, [rows, t])
  const sample = () => {
    const r = rng(3); const out: string[][] = []
    for (let i = 0; i < 244; i++) { const d = 3 * i; const h = 150 + 8 * Math.sin(2 * Math.PI * (d - 60) / 365.25); const z = (158 - h) / 16
      out.push([day(d), h.toFixed(2), (3 + 6 * z + 1.2 * Math.sin(2 * Math.PI * d / 365.25) + 0.004 * d + 0.08 * (r() - 0.5)).toFixed(2)]) }
    setRows(out); clear()
  }
  return <>
    <h3>{t.step1}</h3>
    <SheetGrid id="ds-hst" lang={lang} cols={cols} rows={rows} setRows={r => { setRows(r); clear() }} issues={parsed.issues} />
    <h3>{t.step2}</h3>
    <div className="fc-params"><label>{t.unit}<input value={unit} onChange={e => setUnit(e.target.value)} maxLength={12} /></label><F label={t.horizon} value={hz} set={setHz} />
      <label>{t.scen}<select value={sc} onChange={e => setSc(e.target.value)}><option value="REPEAT_YEAR">{t.repeat}</option><option value="HOLD">{t.hold}</option></select></label>
      {sc === 'HOLD' && <F label={t.holdL} value={hold} set={setHold} />}</div>
    <SolveBar t={t} busy={busy} onSample={sample} onClear={() => { setRows([]); clear() }} onSolve={() => run({ unit, horizonDays: n(hz) ?? 365, scenario: sc, holdLevel: n(hold), rows: parsed.out })} />
  </>
}

// ---------------------------------------------------------------- 2. Thấm & đẩy nổi
function SeepForm({ t, lang, busy, run, clear }: FormProps) {
  const [pz, setPz] = useState<string[][]>([]); const [pairs, setPairs] = useState<string[][]>([]); const [up, setUp] = useState<string[][]>([])
  const [flow, setFlow] = useState<string[][]>([]); const [drain, setDrain] = useState<string[][]>([])
  const [B, setB] = useState(''); const [h1, setH1] = useState(''); const [h2, setH2] = useState(''); const [dx, setDx] = useState(''); const [e, setE] = useState(''); const [fromPz, setFromPz] = useState(true)
  const [er, setEr] = useState({ fr: '', gr: '', de: '', turbid: false, sink: false })
  const pzCols: ColSpec[] = [{ key: 'c', label: t.code, kind: 'text' }, { key: 'p', label: t.p, kind: 'num' }, { key: 'z', label: t.z, kind: 'num' }, { key: 'zn', label: t.zone, kind: 'text' },
    { key: 'x', label: t.xb, kind: 'num', optional: true }, { key: 'a', label: t.abs, kind: 'text', optional: true }, { key: 'at', label: t.atm, kind: 'num', optional: true }]
  const prCols: ColSpec[] = [{ key: 'a', label: t.a, kind: 'text' }, { key: 'b', label: t.b, kind: 'text' }, { key: 'l', label: t.l, kind: 'num' }]
  const upCols: ColSpec[] = [{ key: 'x', label: t.x, kind: 'num' }, { key: 'u', label: t.u, kind: 'num' }]
  const flCols: ColSpec[] = [{ key: 'd', label: t.date, kind: 'text' }, { key: 'q', label: t.q, kind: 'num' }, { key: 'h', label: t.dh, kind: 'num' }]
  const drCols: ColSpec[] = [{ key: 'd', label: t.date, kind: 'text' }, { key: 'u', label: t.hup, kind: 'num' }, { key: 'r', label: t.hdr, kind: 'num' }, { key: 'w', label: t.hdn, kind: 'num' }]
  const tri = (v: string) => v === '' ? null : v === 'true'
  const body = () => {
    const fd = dates(filled(flow).map(r => r[0])); const dd = dates(filled(drain).map(r => r[0]))
    return {
      piezos: filled(pz).filter(r => r[0]?.trim() && n(r[1]) != null).map(r => ({ code: r[0].trim(), pressureKpa: n(r[1]), tipElevation: n(r[2]) ?? null, zone: r[3]?.trim() || null, x: n(r[4]) ?? null, absolute: yes(r[5]), atmKpa: n(r[6]) ?? null })),
      pairs: filled(pairs).filter(r => r[0]?.trim() && r[1]?.trim() && n(r[2]) != null).map(r => ({ a: r[0].trim(), b: r[1].trim(), lengthM: n(r[2]) })),
      uplift: n(B) != null ? { baseLength: n(B), hUp: n(h1) ?? 0, hDown: n(h2) ?? 0, drainX: n(dx) ?? null, drainEfficiency: n(e) != null ? n(e)! / 100 : null, fromPiezos: fromPz,
        points: filled(up).filter(r => n(r[0]) != null && n(r[1]) != null).map(r => ({ x: n(r[0]), u: n(r[1]) })) } : null,
      flow: filled(flow).map((r, i) => ({ t: fd[i], q: n(r[1]), deltaH: n(r[2]) })).filter(x => x.t && x.q != null && x.deltaH != null),
      drain: filled(drain).map((r, i) => ({ t: dd[i], hUp: n(r[1]), hDrain: n(r[2]), hDown: n(r[3]) })).filter(x => x.t && x.hUp != null && x.hDrain != null && x.hDown != null),
      erosion: er.fr || er.gr || er.de || er.turbid || er.sink ? { flowRising: tri(er.fr), gradientRising: tri(er.gr), deformation: tri(er.de), turbid: er.turbid, sinkhole: er.sink } : null,
    }
  }
  const sample = () => {
    setPz([['PZ-1', '310', '100', 'NEN', '6', '', ''], ['PZ-2', '245', '100', 'NEN', '14', '', ''], ['PZ-3', '160', '100', 'NEN', '24', '', ''], ['PZ-4', '95', '100', 'NEN', '34', '', '']])
    setPairs([['PZ-1', 'PZ-2', '8'], ['PZ-2', 'PZ-3', '10'], ['PZ-3', 'PZ-4', '10']])
    setB('40'); setH1('50'); setH2('5'); setDx('8'); setE('60'); setFromPz(true); setUp([])
    const r = rng(7)
    setFlow(Array.from({ length: 60 }, (_, i) => { const dh = 45 + 5 * Math.sin(i / 5); return [day(10 * i), (2 * Math.pow(dh, 1.2) * (1 + 0.0006 * 10 * i) * (1 + 0.01 * (r() - 0.5))).toFixed(2), dh.toFixed(2)] }))
    setDrain(Array.from({ length: 60 }, (_, i) => [day(10 * i), (150 + (i % 2)).toFixed(2), (110 + (i > 40 ? 0.4 * (i - 40) : 0) + 0.2 * (r() - 0.5)).toFixed(2), '105.00']))
    setEr({ fr: 'true', gr: '', de: 'false', turbid: false, sink: false }); clear()
  }
  const triSel = (label: string, v: string, set: (x: string) => void) => <label>{label}<select value={v} onChange={x => set(x.target.value)}><option value="">{t.unk}</option><option value="true">{t.yes}</option><option value="false">{t.no}</option></select></label>
  return <>
    <h3>{t.step1}</h3>
    <h4>{t.piezo}</h4><SheetGrid id="ds-pz" lang={lang} cols={pzCols} rows={pz} setRows={r => { setPz(r); clear() }} minRows={6} />
    <h4>{t.pairs}</h4><SheetGrid id="ds-pr" lang={lang} cols={prCols} rows={pairs} setRows={r => { setPairs(r); clear() }} minRows={4} />
    <fieldset className="ds-fs"><legend>{t.uplift}</legend><div className="fc-params"><F label={t.B} value={B} set={setB} /><F label={t.h1} value={h1} set={setH1} /><F label={t.h2} value={h2} set={setH2} /><F label={t.dx} value={dx} set={setDx} /><F label={t.e} value={e} set={setE} /></div>
      <label className="tl-check"><input type="checkbox" checked={fromPz} onChange={x => setFromPz(x.target.checked)} />{t.fromPz}</label>
      <details><summary>{t.upTab}</summary><SheetGrid id="ds-up" lang={lang} cols={upCols} rows={up} setRows={r => { setUp(r); clear() }} minRows={4} /></details></fieldset>
    <div className="fc-grid2"><div><h4>{t.flow}</h4><SheetGrid id="ds-fl" lang={lang} cols={flCols} rows={flow} setRows={r => { setFlow(r); clear() }} minRows={8} /></div>
      <div><h4>{t.drain}</h4><SheetGrid id="ds-dr" lang={lang} cols={drCols} rows={drain} setRows={r => { setDrain(r); clear() }} minRows={8} /></div></div>
    <fieldset className="ds-fs"><legend>{t.erosion}</legend><div className="fc-params">{triSel(t.fr, er.fr, v => setEr({ ...er, fr: v }))}{triSel(t.gr, er.gr, v => setEr({ ...er, gr: v }))}{triSel(t.de, er.de, v => setEr({ ...er, de: v }))}</div>
      <label className="tl-check"><input type="checkbox" checked={er.turbid} onChange={x => setEr({ ...er, turbid: x.target.checked })} />{t.turbid}</label>
      <label className="tl-check"><input type="checkbox" checked={er.sink} onChange={x => setEr({ ...er, sink: x.target.checked })} />{t.sink}</label></fieldset>
    <SolveBar t={t} busy={busy} onSample={sample} onClear={() => { setPz([]); setPairs([]); setUp([]); setFlow([]); setDrain([]); setB(''); setH1(''); setH2(''); setDx(''); setE(''); setEr({ fr: '', gr: '', de: '', turbid: false, sink: false }); clear() }}
      onSolve={() => run(body())} />
  </>
}

// ---------------------------------------------------------------- 3. Ổn định
function StabForm({ t, lang, busy, run, clear }: FormProps) {
  const [poly, setPoly] = useState<string[][]>([]); const [cases, setCases] = useState<string[][]>([]); const [mu, setMu] = useState<string[][]>([])
  const [gc, setGc] = useState('24'); const [c, setC] = useState(''); const [phi, setPhi] = useState(''); const [dx, setDx] = useState(''); const [e, setE] = useState('')
  const [wd, setWd] = useState({ on: false, f: '', n1: '', n2: '', a: '', cphi: '', fs: '' })
  const xyCols: ColSpec[] = [{ key: 'x', label: 'x (m)', kind: 'num' }, { key: 'y', label: 'y (m)', kind: 'num' }]
  const csCols: ColSpec[] = [{ key: 'c', label: t.code, kind: 'text' }, { key: 'n', label: t.cname, kind: 'text' }, { key: 'h1', label: t.h1, kind: 'num' }, { key: 'h2', label: t.h2, kind: 'num' },
    { key: 'kh', label: t.kh, kind: 'num', optional: true }, { key: 's', label: t.silt, kind: 'num', optional: true }, { key: 'sg', label: t.siltG, kind: 'num', optional: true },
    { key: 'fs', label: t.fs, kind: 'num', optional: true }, { key: 'e', label: t.ecase, kind: 'num', optional: true }, { key: 'm', label: t.meas, kind: 'text', optional: true }]
  const upCols: ColSpec[] = [{ key: 'x', label: t.x, kind: 'num' }, { key: 'u', label: t.u, kind: 'num' }]
  const pts = filled(poly).map(r => ({ x: n(r[0]), y: n(r[1]) })).filter(p => p.x != null && p.y != null) as { x: number; y: number }[]
  const v3 = (s: string) => { const a = s.split(/[;\s]+/).map(x => n(x)).filter(x => x != null) as number[]; return a.length === 3 ? a : null }
  const body = () => {
    const nums = (x: string) => x.split(/[;\s]+/).map(q => n(q)).filter(q => q != null) as number[]
    const a = nums(wd.a); const cp = nums(wd.cphi)
    return {
      polygon: pts, unitWeight: n(gc) ?? 24, cohesionKpa: n(c) ?? 0, frictionDeg: n(phi) ?? 0, drainX: n(dx) ?? null, drainEfficiency: n(e) != null ? n(e)! / 100 : null,
      cases: filled(cases).filter(r => r[0]?.trim()).map(r => ({ code: r[0].trim(), name: r[1]?.trim() || r[0].trim(), hUp: n(r[2]) ?? 0, hDown: n(r[3]) ?? 0, kh: n(r[4]) ?? 0, siltHeight: n(r[5]) ?? 0, siltFluid: n(r[6]) ?? 0,
        requiredFs: n(r[7]) ?? null, drainEfficiency: n(r[8]) != null ? n(r[8])! / 100 : null, useMeasuredUplift: yes(r[9]) })),
      measuredUplift: filled(mu).filter(r => n(r[0]) != null && n(r[1]) != null).map(r => ({ x: n(r[0]), u: n(r[1]) })),
      wedge: wd.on && v3(wd.f) && v3(wd.n1) && v3(wd.n2) && a.length >= 2 && cp.length >= 4 ? { f: v3(wd.f), n1: v3(wd.n1), n2: v3(wd.n2), a1: a[0], a2: a[1], c1: cp[0], phi1: cp[1], c2: cp[2], phi2: cp[3], requiredFs: n(wd.fs) ?? null } : null,
    }
  }
  const sample = () => {
    setPoly([['0', '0'], ['40', '0'], ['5', '50'], ['0', '50']]); setGc('24'); setC('300'); setPhi('45'); setDx('8'); setE('60')
    setCases([['MNDBT', 'Mực nước dâng bình thường', '45', '5', '0', '5', '9', '3', '', ''], ['LU', 'Lũ kiểm tra', '49', '8', '0', '5', '9', '2', '', ''], ['MATTN', 'Mất thoát nước (E = 0)', '45', '5', '0', '5', '9', '2', '0', ''],
      ['DD', 'Động đất kh = 0,1', '45', '5', '0.1', '5', '9', '1.3', '', '']]); setMu([])
    setWd({ on: true, f: '1000; 200; -3000', n1: '0.5; 0; 0.866', n2: '-0.3; 0.6; 0.74', a: '100; 80', cphi: '50; 40; 50; 40', fs: '1.5' }); clear()
  }
  return <>
    {/* WEB-09: cảnh báo trung tính – gỡ cùng PR với WEB-10 (sửa T01) */}
    <p className="tl-card-note" role="note">{CANH_BAO_TAM['ds-stability'][lang === 'en' ? 'en' : 'vi']}</p>
    <h3>{t.step1}</h3>
    <div className="fc-grid2"><div><h4>{t.section}</h4><SheetGrid id="ds-poly" lang={lang} cols={xyCols} rows={poly} setRows={r => { setPoly(r); clear() }} minRows={6} /></div>
      <div><h4>{t.preview}</h4>{pts.length >= 3 ? <SvgChart c={{ title: '', kind: 'xy', xName: 'x (m)', yName: 'y (m)', unit: 'm', equal: true, series: [{ label: t.section, points: [...pts, pts[0]].map(p => [p.x, p.y]) }] }} /> : <p className="muted small">—</p>}</div></div>
    <h4>{t.cases}</h4><SheetGrid id="ds-cases" lang={lang} cols={csCols} rows={cases} setRows={r => { setCases(r); clear() }} minRows={4} />
    <details><summary>{t.measUp}</summary><SheetGrid id="ds-mu" lang={lang} cols={upCols} rows={mu} setRows={r => { setMu(r); clear() }} minRows={4} /></details>
    <h3>{t.step2}</h3>
    <div className="fc-params"><F label={t.gc} value={gc} set={setGc} /><F label={t.c} value={c} set={setC} /><F label={t.phi} value={phi} set={setPhi} /><F label={t.dx} value={dx} set={setDx} /><F label={t.e} value={e} set={setE} /></div>
    <fieldset className="ds-fs"><legend><label className="tl-check"><input type="checkbox" checked={wd.on} onChange={x => setWd({ ...wd, on: x.target.checked })} />{t.wedge}</label></legend>
      {wd.on && <div className="fc-params"><F label={t.wF} value={wd.f} set={v => setWd({ ...wd, f: v })} ph="1000; 200; -3000" /><F label={t.wN1} value={wd.n1} set={v => setWd({ ...wd, n1: v })} ph="0.5; 0; 0.866" />
        <F label={t.wN2} value={wd.n2} set={v => setWd({ ...wd, n2: v })} /><F label={t.wA} value={wd.a} set={v => setWd({ ...wd, a: v })} ph="100; 80" /><F label={t.wC} value={wd.cphi} set={v => setWd({ ...wd, cphi: v })} ph="50; 40; 50; 40" />
        <F label={t.wFs} value={wd.fs} set={v => setWd({ ...wd, fs: v })} /></div>}</fieldset>
    <SolveBar t={t} busy={busy} onSample={sample} onClear={() => { setPoly([]); setCases([]); setMu([]); clear() }} onSolve={() => run(body())} />
  </>
}

// ---------------------------------------------------------------- 4. Khe & biến dạng nhiệt
function ThermForm({ t, lang, busy, run, clear }: FormProps) {
  const [jt, setJt] = useState<string[][]>([]); const [st, setSt] = useState<string[][]>([]); const [se, setSe] = useState<string[][]>([])
  const [m, setM] = useState({ e: '', nu: '', a: '', cr: '', es: '', fy: '' })
  const jCols: ColSpec[] = [{ key: 'd', label: t.date, kind: 'text' }, { key: 'w', label: t.w, kind: 'num' }, { key: 't', label: t.temp, kind: 'num' }]
  const sCols: ColSpec[] = [{ key: 'c', label: t.code, kind: 'text' }, { key: 'e', label: t.eps, kind: 'num' }, { key: 't', label: t.dT, kind: 'num' }, { key: 'n', label: t.ns, kind: 'num', optional: true }]
  const vCols: ColSpec[] = [{ key: 'd', label: t.date, kind: 'text' }, { key: 'v', label: t.v, kind: 'num' }]
  const body = () => {
    const jd = dates(filled(jt).map(r => r[0])); const sd = dates(filled(se).map(r => r[0]))
    return {
      joint: filled(jt).map((r, i) => ({ t: jd[i], w: n(r[1]), temp: n(r[2]) })).filter(x => x.t && x.w != null && x.temp != null),
      strains: filled(st).filter(r => r[0]?.trim() && n(r[1]) != null).map(r => ({ code: r[0].trim(), totalMicro: n(r[1]), deltaT: n(r[2]) ?? 0, noStressMicro: n(r[3]) ?? null })),
      series: filled(se).map((r, i) => ({ t: sd[i], v: n(r[1]) })).filter(x => x.t && x.v != null),
      eGpa: n(m.e) ?? null, poisson: n(m.nu) ?? null, alphaPerC: n(m.a) ?? null, creep: n(m.cr) ?? null, rebarEsGpa: n(m.es) ?? null, rebarFyMpa: n(m.fy) ?? null,
    }
  }
  const sample = () => {
    const r = rng(11)
    setJt(Array.from({ length: 120 }, (_, i) => { const temp = 22 + 8 * Math.sin(2 * Math.PI * 5 * i / 365.25); return [day(5 * i), (1 - 0.05 * temp + 0.6 * 5 * i / 365.25 + 0.01 * (r() - 0.5)).toFixed(3), temp.toFixed(1)] }))
    setSt([['SG-1', '120', '8', '85'], ['SG-2', '-60', '-4', ''], ['SG-3', '40', '6', '58']])
    setSe(Array.from({ length: 90 }, (_, i) => [day(i), (10 + 0.01 * i + (i === 50 ? 3 : 0) + 0.05 * (r() - 0.5)).toFixed(3)]))
    setM({ e: '25', nu: '0.2', a: '0.00001', cr: '1.5', es: '200', fy: '400' }); clear()
  }
  return <>
    <h3>{t.step1}</h3>
    <div className="fc-grid2"><div><h4>{t.joint}</h4><SheetGrid id="ds-jt" lang={lang} cols={jCols} rows={jt} setRows={r => { setJt(r); clear() }} minRows={8} /></div>
      <div><h4>{t.series}</h4><SheetGrid id="ds-se" lang={lang} cols={vCols} rows={se} setRows={r => { setSe(r); clear() }} minRows={8} /></div></div>
    <h4>{t.strain}</h4><SheetGrid id="ds-st" lang={lang} cols={sCols} rows={st} setRows={r => { setSt(r); clear() }} minRows={4} />
    <h3>{t.step2}</h3>
    <fieldset className="ds-fs"><legend>{t.mat}</legend><div className="fc-params"><F label={t.E} value={m.e} set={v => setM({ ...m, e: v })} /><F label={t.nu} value={m.nu} set={v => setM({ ...m, nu: v })} />
      <F label={t.alpha} value={m.a} set={v => setM({ ...m, a: v })} ph="0.00001" /><F label={t.creep} value={m.cr} set={v => setM({ ...m, cr: v })} /><F label={t.es} value={m.es} set={v => setM({ ...m, es: v })} /><F label={t.fy} value={m.fy} set={v => setM({ ...m, fy: v })} /></div></fieldset>
    <SolveBar t={t} busy={busy} onSample={sample} onClear={() => { setJt([]); setSt([]); setSe([]); clear() }} onSolve={() => run(body())} />
  </>
}

// ---------------------------------------------------------------- 5. FEM
function FemForm({ t, lang, busy, run, clear }: FormProps) {
  const [mode, setMode] = useState('SECTION'); const [poly, setPoly] = useState<string[][]>([]); const [temps, setTemps] = useState<string[][]>([])
  const [p, setP] = useState({ mesh: '0', e: '25', nu: '0.2', a: '0.00001', g: '24', wu: '', wd: '', tref: '', R: '', half: '', H: '', tb: '', tc: '', wl: '', dT: '0' })
  const [grav, setGrav] = useState(true)
  const xyCols: ColSpec[] = [{ key: 'x', label: 'x (m)', kind: 'num' }, { key: 'y', label: 'y (m)', kind: 'num' }]
  const tCols: ColSpec[] = [{ key: 'x', label: 'x (m)', kind: 'num' }, { key: 'y', label: 'y (m)', kind: 'num' }, { key: 't', label: t.temp, kind: 'num' }]
  const set = (k: keyof typeof p) => (v: string) => setP({ ...p, [k]: v })
  const body = () => ({
    mode, polygon: filled(poly).map(r => ({ x: n(r[0]), y: n(r[1]) })).filter(q => q.x != null && q.y != null), meshSize: n(p.mesh) ?? 0, eGpa: n(p.e) ?? 0, poisson: n(p.nu) ?? 0, alphaPerC: n(p.a) ?? 0,
    unitWeight: n(p.g) ?? 24, waterUp: n(p.wu) ?? null, waterDown: n(p.wd) ?? null, gravity: grav, temps: filled(temps).map(r => ({ x: n(r[0]), y: n(r[1]), t: n(r[2]) })).filter(q => q.x != null && q.y != null && q.t != null),
    tRef: n(p.tref) ?? null, extradosRadius: n(p.R) ?? 0, halfAngleDeg: n(p.half) ?? 0, height: n(p.H) ?? 0, thicknessBase: n(p.tb) ?? 0, thicknessCrest: n(p.tc) ?? 0, waterDepth: n(p.wl) ?? 0, deltaT: n(p.dT) ?? 0, selfWeight: grav,
  })
  const sample = () => {
    if (mode === 'SECTION') { setPoly([['0', '0'], ['40', '0'], ['5', '50'], ['0', '50']]); setTemps([['5', '10', '28'], ['20', '10', '30'], ['3', '35', '26']]); setP({ ...p, mesh: '2', wu: '45', wd: '5', tref: '21' }) }
    else setP({ ...p, R: '100', half: '50', H: '60', tb: '10', tc: '4', wl: '55', dT: '0' })
    clear()
  }
  return <>
    <div className="fc-params"><label>{t.mode}<select value={mode} onChange={e => { setMode(e.target.value); clear() }}><option value="SECTION">{t.modeS}</option><option value="ARCH">{t.modeA}</option></select></label></div>
    <h3>{t.step1}</h3>
    {mode === 'SECTION' ? <div className="fc-grid2"><div><h4>{t.section}</h4><SheetGrid id="ds-fpoly" lang={lang} cols={xyCols} rows={poly} setRows={r => { setPoly(r); clear() }} minRows={6} /></div>
      <div><h4>{t.temps}</h4><SheetGrid id="ds-ftemp" lang={lang} cols={tCols} rows={temps} setRows={r => { setTemps(r); clear() }} minRows={6} /></div></div>
      : <div className="fc-params"><F label={t.R} value={p.R} set={set('R')} /><F label={t.half} value={p.half} set={set('half')} /><F label={t.H} value={p.H} set={set('H')} /><F label={t.tb} value={p.tb} set={set('tb')} /><F label={t.tc} value={p.tc} set={set('tc')} /></div>}
    <h3>{t.step2}</h3>
    <div className="fc-params"><F label={t.E} value={p.e} set={set('e')} /><F label={t.nu} value={p.nu} set={set('nu')} /><F label={t.alpha} value={p.a} set={set('a')} /><F label={t.g} value={p.g} set={set('g')} />
      {mode === 'SECTION' ? <><F label={t.mesh} value={p.mesh} set={set('mesh')} /><F label={t.wu} value={p.wu} set={set('wu')} /><F label={t.wd} value={p.wd} set={set('wd')} /><F label={t.tref} value={p.tref} set={set('tref')} /></>
        : <><F label={t.wl} value={p.wl} set={set('wl')} /><F label={t.dTa} value={p.dT} set={set('dT')} /></>}</div>
    <label className="tl-check"><input type="checkbox" checked={grav} onChange={e => setGrav(e.target.checked)} />{t.grav}</label>
    <SolveBar t={t} busy={busy} onSample={sample} onClear={() => { setPoly([]); setTemps([]); clear() }} onSolve={() => run(body())} />
  </>
}

// ---------------------------------------------------------------- khung kết quả chung (= báo cáo)
export function DsResult({ r, t, busy, office, onExport, lang = 'vi' }: { r: Any; t: ResT; busy: boolean; office: boolean; onExport: (f: string) => void; lang?: string }) {
  return <div className="tl-panel">
    <div className="tl-ph"><h3>{t.step3} – {r.title}</h3><span className="grow" /><CopyResult lang={lang} /><span className="muted small">{t.export}</span>
      {['pdf', 'docx', 'xlsx'].map(f => <button key={f} type="button" className={f === 'pdf' ? 'primary small' : 'small'} disabled={busy} onClick={() => onExport(f)}
        title={f !== 'pdf' && !office ? t.locked : undefined}>{f !== 'pdf' && !office ? '🔒 ' : '↓ '}{f === 'pdf' ? 'PDF' : f === 'docx' ? 'Word' : 'Excel'}</button>)}</div>
    <div className="tl-kpis"><div className={'tl-kpi ' + (r.status === 'VALID' ? 'ok' : /INVALID|FAILED|INSUFFICIENT/.test(r.status) ? 'err' : 'warn')}><span>{t.step3}</span><b>{r.statusLabel}</b></div>
      {(r.kpis as Any[]).map((k, i) => <div key={i} className={'tl-kpi ' + (k.cls ?? '')}><span>{k.label}</span><b>{k.value}</b></div>)}</div>
    <section className="fc-concl"><h4>{t.concl}</h4>
      {r.equation && <p className="fc-eq"><span className="muted small">{t.eq}</span><br /><b className="mono">{r.equation}</b></p>}
      {r.defs?.length > 0 && <ul className="small muted">{(r.defs as string[]).map((d, i) => <li key={i}>{d}</li>)}</ul>}
      <ol className="fc-sum">{(r.summary as string[]).map((d, i) => <li key={i}>{d}</li>)}</ol></section>
    {r.mesh && <MeshPlot m={r.mesh} t={t} />}
    {(r.charts as Any[]).map((c, i) => <figure key={i} className="ds-fig"><figcaption><b>{c.title}</b>{c.note && <span className="muted small"> · {c.note}</span>}</figcaption><SvgChart c={c} /></figure>)}
    {(r.tables as Any[]).map((tb, i) => <details key={i} open={i < 2}><summary><b>{tb.title}</b> ({tb.rows.length})</summary>
      <div className="scroll tall"><table className="grid small"><thead><tr>{(tb.columns as string[]).map((c, j) => <th key={j} className={tb.numeric.includes(j) ? 'num' : ''}>{c}</th>)}</tr></thead>
        <tbody>{(tb.rows as unknown[][]).map((row, k) => <tr key={k}>{row.map((v, j) => <td key={j} className={tb.numeric.includes(j) ? 'num' : ''}>{fmt(v)}</td>)}</tr>)}</tbody></table></div>
      {tb.note && <p className="muted small">{tb.note}</p>}</details>)}
    <details open><summary><b>{t.inputs}</b></summary><table className="grid small"><tbody>{(r.inputs as string[][]).map((x, i) => <tr key={i}><th>{x[0]}</th><td>{x[1]}</td></tr>)}</tbody></table></details>
    <div className="tl-notes"><h4>{t.notes}</h4><ul>{(r.notes as string[]).map((x, i) => <li key={i}>{x}</li>)}</ul><p className="tl-expert">▲ {t.expert}</p></div>
  </div>
}

const PAL = ['#1f6fd1', '#d14f1f', '#2a9d4b', '#8a4fd1', '#c9a20f', '#0f9bb3', '#b3245c']
/** Đồ thị SVG gọn: trục thời gian hoặc số, nhiều chuỗi, nét đứt / chấm, trục cùng tỉ lệ cho mặt cắt. */
export function SvgChart({ c }: { c: { title: string; kind: string; xName: string; yName: string; unit: string; series: { label: string; points: number[][]; dashed?: boolean; markers?: boolean }[]; equal?: boolean } }) {
  const all = c.series.flatMap(s => s.points)
  if (all.length === 0) return null
  let x0 = Math.min(...all.map(p => p[0])), x1 = Math.max(...all.map(p => p[0])), y0 = Math.min(...all.map(p => p[1])), y1 = Math.max(...all.map(p => p[1]))
  if (x1 === x0) { x0 -= 1; x1 += 1 } if (y1 === y0) { y0 -= 1; y1 += 1 }
  const py = (y1 - y0) * 0.06; y0 -= py; y1 += py
  const W = 760, H = c.equal ? Math.min(520, Math.max(220, 680 * (y1 - y0) / (x1 - x0))) : 300, L = 62, R = 14, T = 12, B = 42
  if (c.equal) { const sx = (W - L - R) / (x1 - x0), sy = (H - T - B) / (y1 - y0); if (sx > sy) { const m = (x0 + x1) / 2, w = (W - L - R) / sy; x0 = m - w / 2; x1 = m + w / 2 } else { const m = (y0 + y1) / 2, h = (H - T - B) / sx; y0 = m - h / 2; y1 = m + h / 2 } }
  const X = (v: number) => L + (v - x0) / (x1 - x0) * (W - L - R), Y = (v: number) => H - B - (v - y0) / (y1 - y0) * (H - T - B)
  const tx = Array.from({ length: 6 }, (_, i) => x0 + (x1 - x0) * i / 5), ty = Array.from({ length: 6 }, (_, i) => y0 + (y1 - y0) * i / 5)
  const lx = (v: number) => c.kind === 'time' ? new Date(v).toLocaleDateString(undefined, { day: '2-digit', month: '2-digit', year: '2-digit' }) : fmt(Number(v.toPrecision(4)))
  return <div className="ds-chart"><svg viewBox={`0 0 ${W} ${H}`} className="tk-chart" role="img" aria-label={c.title}>
    {tx.map((v, i) => <g key={'x' + i}><line className="tk-grid" x1={X(v)} x2={X(v)} y1={T} y2={H - B} /><text className="tk-ax" x={X(v)} y={H - B + 14} textAnchor="middle">{lx(v)}</text></g>)}
    {ty.map((v, i) => <g key={'y' + i}><line className="tk-grid" x1={L} x2={W - R} y1={Y(v)} y2={Y(v)} /><text className="tk-ax" x={L - 6} y={Y(v) + 4} textAnchor="end">{fmt(Number(v.toPrecision(4)))}</text></g>)}
    {c.xName && <text className="tk-ax" x={(L + W - R) / 2} y={H - 6} textAnchor="middle">{c.xName}</text>}
    <text className="tk-ax" x={12} y={(T + H - B) / 2} textAnchor="middle" transform={`rotate(-90 12 ${(T + H - B) / 2})`}>{c.yName}{c.unit ? ` (${c.unit})` : ''}</text>
    {c.series.map((s, k) => s.markers ? s.points.map((p, i) => <circle key={k + '-' + i} cx={X(p[0])} cy={Y(p[1])} r={2.6} fill={PAL[k % PAL.length]} />)
      : <polyline key={k} fill="none" stroke={PAL[k % PAL.length]} strokeWidth={1.8} strokeDasharray={s.dashed ? '6 4' : undefined} points={s.points.map(p => `${X(p[0])},${Y(p[1])}`).join(' ')} />)}
  </svg>
    <div className="ds-leg">{c.series.map((s, k) => <span key={k}><i style={{ background: PAL[k % PAL.length] }} className={s.dashed ? 'dash' : s.markers ? 'dot' : ''} />{s.label}</span>)}</div></div>
}

/** Mặt cắt FEM tô màu theo ứng suất (xanh = nén, đỏ = kéo). */
function MeshPlot({ m, t }: { m: Any; t: ResT }) {
  const X = m.x as number[], Yv = m.y as number[], tri = m.tri as number[][], v = m.value as number[]
  const x0 = Math.min(...X), x1 = Math.max(...X), y0 = Math.min(...Yv), y1 = Math.max(...Yv)
  const W = 760, s = Math.min((W - 20) / (x1 - x0), 460 / (y1 - y0)), H = (y1 - y0) * s + 20
  const lo = Math.min(...v), hi = Math.max(...v), a = Math.max(Math.abs(lo), Math.abs(hi), 1e-9)
  const col = (x: number) => { const k = Math.max(-1, Math.min(1, x / a)); const r = k > 0 ? 255 : Math.round(255 * (1 + k)), b = k < 0 ? 255 : Math.round(255 * (1 - k)), g = Math.round(255 * (1 - Math.abs(k))); return `rgb(${r},${g},${b})` }
  return <figure className="ds-fig"><figcaption><b>{t.meshT}</b> · {t.minL} {fmt(lo)} · {t.maxL} {fmt(hi)}</figcaption>
    <svg viewBox={`0 0 ${W} ${H}`} className="tk-chart" role="img" aria-label={t.meshT}>
      {tri.map((e, i) => <polygon key={i} points={e.map(j => `${10 + (X[j] - x0) * s},${H - 10 - (Yv[j] - y0) * s}`).join(' ')} fill={col((v[e[0]] + v[e[1]] + v[e[2]]) / 3)} stroke="rgba(0,0,0,.12)" strokeWidth={0.4} />)}
    </svg>
    <div className="ds-scale"><span>{fmt(-a)}</span><i /><span>0</span><i className="hot" /><span>{fmt(a)} {m.unit}</span></div></figure>
}
