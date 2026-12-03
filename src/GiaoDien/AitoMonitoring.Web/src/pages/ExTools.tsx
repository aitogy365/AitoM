import { useMemo, useState } from 'react'
import { SheetGrid } from './SheetGrid'
import { toNum, type ColSpec } from './sheet'
import { isoVn, parseWith, resolveOrder } from '../ngay'
import { DsResult, type DsApi } from './DsTools'

/**
 * Tools – nhóm "Hố đào – tầng hầm" (chủ dự án 03/12/2026: bổ sung các bài toán của tài liệu "tl1" – luận án TS Trần Ngọc Đông 2014 – chưa có trong AitoMonitoring).
 * 6 thẻ: thiết kế quan trắc hố đào · lún theo lớp (đĩa từ + thủy chuẩn) · Inclinometer + trắc địa miệng ống · chuyển dịch ngang tường vây · mô hình biến dạng · hư hại công trình lân cận.
 * Kết quả theo khuôn chung DsResult (= báo cáo PDF/Word/Excel). Số liệu không lưu trên máy chủ. Từ điển vi/en riêng (CO_TU_DIEN_RIENG).
 */
export const EX_IDS = ['ex-design', 'ex-magnet', 'ex-incl', 'ex-wall', 'ex-model', 'ex-damage'] as const
export type ExId = typeof EX_IDS[number]

export const EX_TEXT = {
  vi: {
    names: { 'ex-design': 'Thiết kế quan trắc hố đào', 'ex-magnet': 'Lún theo lớp – đĩa từ', 'ex-incl': 'Inclinometer + trắc địa', 'ex-wall': 'Chuyển dịch ngang tường vây', 'ex-model': 'Mô hình biến dạng', 'ex-damage': 'Hư hại công trình lân cận' } as Record<ExId, string>,
    fields: { 'ex-design': 'Hố đào – tầng hầm', 'ex-magnet': 'Hố đào – tầng hầm', 'ex-incl': 'Hố đào – tầng hầm', 'ex-wall': 'Hố đào – tầng hầm', 'ex-model': 'Hố đào – tầng hầm', 'ex-damage': 'Hố đào – tầng hầm' } as Record<ExId, string>,
    sums: {
      'ex-design': 'Vùng ảnh hưởng lún quanh hố đào (B₀, D_i, S_max), yêu cầu độ chính xác đo lún / chuyển dịch và các bậc lưới, so số đo với trị giám sát – trị thiết kế hố đào.',
      'ex-magnet': 'Lún các lớp đất bằng đĩa từ: đáy ống ổn định (hiệu chỉnh sai số khép bằng thủy chuẩn đỉnh ống) hoặc không ổn định (lấy đỉnh ống làm chuẩn).',
      'ex-incl': 'Chuyển dịch tường theo chiều sâu từ số đọc A₀/A₁₈₀/B₀/B₁₈₀ hoặc chuyển dịch đã tính; hiệu chỉnh bằng chuyển dịch miệng ống đo trắc địa.',
      'ex-wall': 'Chuyển dịch vuông góc / dọc tường, mô hình chuyển dịch chung (tịnh tiến, xoay, tỉ lệ), đường thẳng theo cạnh, mặt phẳng đứng, kiểm định biến dạng; hợp nhiều trạm toàn đạc tự động.',
      'ex-model': 'Mô hình lún trong không gian (mặt phẳng, đường thẳng, parabol), theo thời gian (đa thức chọn bậc + hàm mũ, dự báo có sai số), tương quan mực nước ngầm – lún.',
      'ex-damage': 'Độ dốc, độ nghiêng, biến dạng góc, biến dạng ngang của nhà lân cận hố đào; phân cấp hư hại theo biến dạng góc, lún lệch và bề rộng vết nứt.',
    } as Record<ExId, string>,
    project: 'Tên đối tượng (in trên báo cáo)', sample: 'Số liệu mẫu', clear: 'Xóa', solve: 'Tính', solving: 'Đang tính…', export: 'Xuất báo cáo', locked: 'Mở khóa miễn phí để xuất Word/Excel',
    step1: '1. Số liệu', step2: '2. Thông số', step3: '3. Kết quả', concl: 'Kết quả – tóm tắt dễ hiểu', eq: 'Phương trình / hàm số (hệ số đã tính):', inputs: 'Thông số nhập', notes: 'Ghi chú',
    expert: 'Kết quả là tính toán từ số liệu bạn nhập – cần kỹ sư chuyên ngành đánh giá trước khi dùng cho quyết định kỹ thuật.', meshT: '', minL: '', maxL: '',
    badNum: 'Không phải số', badDate: 'Ngày không đọc được', yes: 'có', no: 'không', date: 'Ngày đo', code: 'Mã', point: 'Điểm', inModel: 'Tham gia mô hình (có/không)',
    // thiết kế
    zone: 'Vùng ảnh hưởng quanh hố đào', H: 'Độ sâu tường chắn H (m)', phi: 'Góc ma sát trong φ (°)', h0: 'Độ sâu hố đào h₀ (m)', bj: 'Bề rộng hố móng B_j (m)', sw1: 'Tổn thất đất do thân tường S_w1 (m³/m)', sw2: 'Trồi đáy S_w2 (m³/m, trống = tính)',
    acc: 'Yêu cầu độ chính xác', ps: 'Độ lún dự báo giữa 2 chu kỳ (mm)', pq: 'Chuyển dịch ngang dự báo giữa 2 chu kỳ (mm)', eps: 'Hệ số tin cậy ε', k: 'Hệ số giảm độ chính xác giữa 2 bậc lưới k',
    ctl: 'Kiểm soát theo Bảng 4.2', grade: 'Cấp công trình hố đào', g1: 'Cấp 1', g2: 'Cấp 2', mt: 'Chuyển dịch đỉnh tường đo được (mm)', mb: 'Chuyển dịch lớn nhất thân tường (mm)', mg: 'Lún lớn nhất mặt đất (mm)',
    // đĩa từ
    mode: 'Trường hợp', stable: 'Đáy ống neo vào lớp ổn định (có mốc chuẩn đáy)', unstable: 'Đáy ống không ổn định – lấy đỉnh ống làm chuẩn', h0m: 'Độ cao mốc chuẩn đáy H₀ (m)', ref: 'Mã mốc chuẩn đáy',
    magReads: 'Số đọc đĩa từ – khoảng cách từ đỉnh ống (m)', dist: 'Đỉnh ống → nam châm (m)', topLev: 'Độ cao đỉnh ống đo thủy chuẩn (m)', hTop: 'H đỉnh ống (m)',
    magHint: 'Mỗi dòng: ngày – mã nam châm – khoảng cách đỉnh ống → nam châm. Mốc chuẩn đáy ghi đúng mã ở ô "Mã mốc chuẩn đáy".',
    // inclinometer
    input: 'Dạng số liệu', raw: 'Số đọc thô A₀, A₁₈₀, B₀, B₁₈₀', dev: 'Độ lệch từng đoạn (mm)', disp: 'Chuyển dịch đã tính so với kỳ gốc (mm)', interval: 'Khoảng đo L (m)', ic: 'Hằng số đầu đo IC (số đọc = IC·sinθ)',
    alpha: 'Góc xoay α: trục X trắc địa → trục A₀ (°)', bottom: 'Đáy ống', bStable: 'Ổn định (ngàm đá gốc / cuội sỏi)', bUnstable: 'Không ổn định – lấy miệng ống làm chuẩn',
    depth: 'Độ sâu (m)', geo: 'Chuyển dịch tâm miệng ống đo trắc địa so với kỳ gốc', qx: 'q_X (mm)', qy: 'q_Y (mm)', iclReads: 'Số liệu Inclinometer theo độ sâu',
    // tường vây
    wallPts: 'Điểm đỉnh tường – chuyển dịch giữa 2 chu kỳ', mqx: 'm_qX (mm)', mqy: 'm_qY (mm)', normal: 'φ pháp tuyến tường (°)', edge: 'Một cạnh tường (mô hình đường thẳng – tùy chọn)', xEdge: 'x dọc cạnh (m)', q: 'q vuông góc tường (mm)', mq: 'm_q (mm)',
    vert: 'Điểm theo chiều sâu (mô hình mặt phẳng đứng – tùy chọn)', hEl: 'Độ cao H (m)', ats: 'Quan trắc tự động nhiều trạm (tùy chọn)', st: 'Trạm', xs: 'X trạm (m)', ys: 'Y trạm (m)', xo: 'X đo (m)', yo: 'Y đo (m)', ms: 'm_S (mm)', mbeta: 'm_β (″)',
    // mô hình
    mMode: 'Bài toán', space: 'Không gian – độ lún các mốc', time: 'Thời gian – dự báo', corr: 'Tương quan hai đại lượng', kind: 'Mô hình', plane: 'Mặt phẳng (móng cứng)', line: 'Đường thẳng (theo trục, dùng x)', parab: 'Parabol bậc hai (phễu lún nền)',
    spPts: 'Mốc – tọa độ và độ lún', s: 'S (mm)', mS: 'm_S (mm)', ser: 'Chuỗi theo thời gian (cột t: số – tháng/ngày…, hoặc ngày đo)', t: 't hoặc ngày đo', unit: 'Đơn vị t (khi nhập số)', deg: 'Bậc đa thức (trống = tự chọn)',
    fc: 'Thời điểm dự báo (cách nhau bởi dấu ;)', pairs: 'Cặp số liệu X – Y', xName: 'Tên X (nhân tố)', yName: 'Tên Y (chuyển dịch)',
    // hư hại
    spans: 'Các nhịp nhà lân cận', span: 'Nhịp', L: 'L (m)', Hh: 'H (m)', av: 'Lún A_v (mm)', bv: 'Lún B_v (mm)', al: 'Ngang A_l (mm)', bl: 'Ngang B_l (mm)', cl: 'Ngang C_l (mm)', dl: 'Ngang D_l (mm)', crack: 'Vết nứt rộng nhất (mm)',
    dmgHint: 'A, B: chân tường hai đầu nhịp; C, D: đỉnh tường phía trên A, B. Lún dương = đi xuống. Cột chuyển dịch ngang và vết nứt có thể để trống.',
  },
  en: {
    names: { 'ex-design': 'Excavation monitoring design', 'ex-magnet': 'Layer settlement – magnets', 'ex-incl': 'Inclinometer + geodetic', 'ex-wall': 'Diaphragm wall displacement', 'ex-model': 'Deformation models', 'ex-damage': 'Adjacent building damage' } as Record<ExId, string>,
    fields: { 'ex-design': 'Excavation – basement', 'ex-magnet': 'Excavation – basement', 'ex-incl': 'Excavation – basement', 'ex-wall': 'Excavation – basement', 'ex-model': 'Excavation – basement', 'ex-damage': 'Excavation – basement' } as Record<ExId, string>,
    sums: {
      'ex-design': 'Settlement influence zone around the excavation (B₀, D_i, S_max), required settlement / displacement accuracy and network levels, measurements versus monitoring and design values.',
      'ex-magnet': 'Layer settlement by magnet extensometer: stable bottom (closure corrected by levelling the casing top) or unstable bottom (casing top as reference).',
      'ex-incl': 'Wall displacement with depth from A0/A180/B0/B180 readings or computed displacements, corrected with the geodetic casing-top displacement.',
      'ex-wall': 'Normal / tangential wall displacement, common movement model (shift, rotation, scale), edge line, vertical plane, deformation test; multi-station robotic total station fusion.',
      'ex-model': 'Spatial settlement models (plane, line, paraboloid), time models (polynomial degree selection + exponential, forecast with error), groundwater – settlement correlation.',
      'ex-damage': 'Slope, tilt, angular distortion and lateral strain of buildings next to the excavation; damage class by angular distortion, differential settlement and crack width.',
    } as Record<ExId, string>,
    project: 'Object name (printed on the report)', sample: 'Sample data', clear: 'Clear', solve: 'Compute', solving: 'Computing…', export: 'Export report', locked: 'Unlock for free to export Word/Excel',
    step1: '1. Data', step2: '2. Parameters', step3: '3. Results', concl: 'Results – plain summary', eq: 'Equation / function (computed coefficients):', inputs: 'Input data', notes: 'Notes',
    expert: 'Results are computed from your data – they must be reviewed by a qualified engineer before technical decisions.', meshT: '', minL: '', maxL: '',
    badNum: 'Not a number', badDate: 'Unreadable date', yes: 'yes', no: 'no', date: 'Date', code: 'Code', point: 'Point', inModel: 'In model (yes/no)',
    zone: 'Influence zone around the excavation', H: 'Retaining wall depth H (m)', phi: 'Friction angle φ (°)', h0: 'Excavation depth h₀ (m)', bj: 'Excavation width B_j (m)', sw1: 'Soil loss from wall S_w1 (m³/m)', sw2: 'Base heave S_w2 (m³/m, blank = computed)',
    acc: 'Accuracy requirements', ps: 'Predicted settlement between epochs (mm)', pq: 'Predicted horizontal displacement between epochs (mm)', eps: 'Confidence factor ε', k: 'Accuracy reduction factor between network levels k',
    ctl: 'Control per Table 4.2', grade: 'Excavation grade', g1: 'Grade 1', g2: 'Grade 2', mt: 'Measured wall top displacement (mm)', mb: 'Max wall body displacement (mm)', mg: 'Max ground settlement (mm)',
    mode: 'Case', stable: 'Casing bottom anchored in a stable stratum (bottom reference)', unstable: 'Unstable bottom – casing top as reference', h0m: 'Bottom reference height H₀ (m)', ref: 'Bottom reference code',
    magReads: 'Magnet readings – distance from the casing top (m)', dist: 'Top → magnet (m)', topLev: 'Levelled casing-top height (m)', hTop: 'Top H (m)',
    magHint: 'One row per reading: date – magnet code – top-to-magnet distance. Write the bottom reference with the code given in "Bottom reference code".',
    input: 'Input', raw: 'Raw readings A0, A180, B0, B180', dev: 'Segment deviation (mm)', disp: 'Displacement since baseline (mm)', interval: 'Reading interval L (m)', ic: 'Probe constant IC (reading = IC·sinθ)',
    alpha: 'Rotation α: geodetic X → axis A0 (°)', bottom: 'Casing bottom', bStable: 'Stable (socketed in rock / gravel)', bUnstable: 'Unstable – casing top as reference',
    depth: 'Depth (m)', geo: 'Geodetic casing-top displacement since baseline', qx: 'q_X (mm)', qy: 'q_Y (mm)', iclReads: 'Inclinometer data by depth',
    wallPts: 'Wall-top points – displacement between two epochs', mqx: 'm_qX (mm)', mqy: 'm_qY (mm)', normal: 'Wall normal φ (°)', edge: 'One wall edge (straight-line model – optional)', xEdge: 'x along edge (m)', q: 'q normal to wall (mm)', mq: 'm_q (mm)',
    vert: 'Points with depth (vertical-plane model – optional)', hEl: 'Elevation H (m)', ats: 'Multi-station automatic monitoring (optional)', st: 'Station', xs: 'Station X (m)', ys: 'Station Y (m)', xo: 'Measured X (m)', yo: 'Measured Y (m)', ms: 'm_S (mm)', mbeta: 'm_β (″)',
    mMode: 'Problem', space: 'Spatial – settlement of marks', time: 'Time – forecast', corr: 'Correlation of two variables', kind: 'Model', plane: 'Plane (rigid foundation)', line: 'Straight line (along an axis, uses x)', parab: 'Second-order paraboloid (trough)',
    spPts: 'Marks – coordinates and settlement', s: 'S (mm)', mS: 'm_S (mm)', ser: 'Time series (t column: number – months/days…, or a date)', t: 't or date', unit: 'Unit of t (when numeric)', deg: 'Polynomial degree (blank = automatic)',
    fc: 'Forecast times (separated by ;)', pairs: 'X – Y pairs', xName: 'X name (factor)', yName: 'Y name (displacement)',
    spans: 'Spans of the adjacent building', span: 'Span', L: 'L (m)', Hh: 'H (m)', av: 'Settlement A_v (mm)', bv: 'Settlement B_v (mm)', al: 'Lateral A_l (mm)', bl: 'Lateral B_l (mm)', cl: 'Lateral C_l (mm)', dl: 'Lateral D_l (mm)', crack: 'Widest crack (mm)',
    dmgHint: 'A, B: wall feet at the span ends; C, D: wall tops above A, B. Positive settlement = downward. Lateral and crack columns may be left blank.',
  },
}
type Dict = typeof EX_TEXT.vi
// eslint-disable-next-line @typescript-eslint/no-explicit-any
type Any = any

const n = (s: string | undefined) => { const v = toNum(s ?? ''); return Number.isFinite(v) ? v : undefined }
const yes = (s: string | undefined) => !/^(k|khong|không|n|no|0|false|sai)$/i.test((s ?? '').trim())
const filled = (rows: string[][]) => rows.filter(r => r.some(c => (c ?? '').trim() !== ''))
function dates(cells: string[]): (string | null)[] { const o = resolveOrder('auto', cells).order; return cells.map(c => { const p = parseWith(c ?? '', o); return p ? isoVn(p) : null }) }
const looksDate = (s: string) => /[/.-]\d/.test(s) && !/^-?\d+([.,]\d+)?$/.test(s.trim())

function F({ label, value, set, ph }: { label: string; value: string; set: (v: string) => void; ph?: string }) {
  return <label>{label}<input value={value} onChange={e => set(e.target.value)} inputMode="decimal" placeholder={ph} /></label>
}
function SolveBar({ t, busy, onSolve, onSample, onClear }: { t: Dict; busy: boolean; onSolve: () => void; onSample: () => void; onClear: () => void }) {
  return <div className="tl-solve ds-bar"><button type="button" className="small" onClick={onSample}>{t.sample}</button><button type="button" className="small" onClick={onClear}>{t.clear}</button>
    <span className="grow" /><button type="button" className="primary" disabled={busy} onClick={onSolve}>{busy ? t.solving : t.solve}</button></div>
}
type FormProps = { t: Dict; lang: string; busy: boolean; run: (b: Record<string, unknown>) => void; clear: () => void }

// ---------------------------------------------------------------- thẻ
export function ExTool({ id, office, onUnlock, lang, api }: { id: ExId; office: boolean; onUnlock: () => void; lang: string; api: DsApi }) {
  const t: Dict = lang === 'en' ? EX_TEXT.en : EX_TEXT.vi
  const [name, setName] = useState('')
  const [res, setRes] = useState<Any>(null); const [err, setErr] = useState<string | null>(null); const [busy, setBusy] = useState(false); const [last, setLast] = useState<unknown>(null)
  const path = id.replace('ex-', 'ex/')
  const run = async (body: unknown) => {
    setBusy(true); setErr(null)
    try { const r = await api.post<Any>('/' + path, body); setRes(r); setLast(body) } catch (e) { setRes(null); setErr(e instanceof Error ? e.message : String(e)) } finally { setBusy(false) }
  }
  const exp = async (f: string) => {
    if (f !== 'pdf' && !office) { onUnlock(); return }
    setBusy(true); setErr(null)
    try { await api.download(path, f, last) } catch (e) { setErr(e instanceof Error ? e.message : String(e)) } finally { setBusy(false) }
  }
  const props: FormProps = { t, lang, busy, run: (b: Record<string, unknown>) => run({ name: name || undefined, ...b }), clear: () => setRes(null) }
  return <div className="fc-tool ds-tool">
    <div className="tl-panel">
      <label className="fc-name">{t.project}<input value={name} onChange={e => setName(e.target.value)} maxLength={120} /></label>
      {id === 'ex-design' && <DesignForm {...props} />}
      {id === 'ex-magnet' && <MagnetForm {...props} />}
      {id === 'ex-incl' && <InclForm {...props} />}
      {id === 'ex-wall' && <WallForm {...props} />}
      {id === 'ex-model' && <ModelForm {...props} />}
      {id === 'ex-damage' && <DamageForm {...props} />}
      {err && <div className="alert err">{err}</div>}
    </div>
    {res && <DsResult r={res} t={t} busy={busy} office={office} onExport={exp} />}
  </div>
}

// ---------------------------------------------------------------- 1. Thiết kế quan trắc hố đào
function DesignForm({ t, busy, run, clear }: FormProps) {
  const init = { H: '', phi: '', h0: '', bj: '', sw1: '', sw2: '', ps: '', pq: '', eps: '3', k: '2', grade: '1', mt: '', mb: '', mg: '' }
  const [p, setP] = useState(init)
  const set = (k: keyof typeof p) => (v: string) => { setP({ ...p, [k]: v }); clear() }
  const sample = () => { setP({ H: '24', phi: '28', h0: '12', bj: '40', sw1: '0.6', sw2: '', ps: '6', pq: '15', eps: '3', k: '2', grade: '1', mt: '35', mb: '42', mg: '18' }); clear() }
  return <>
    <h3>{t.step2}</h3>
    <fieldset className="ds-fs"><legend>{t.zone}</legend><div className="fc-params"><F label={t.H} value={p.H} set={set('H')} /><F label={t.phi} value={p.phi} set={set('phi')} /><F label={t.h0} value={p.h0} set={set('h0')} />
      <F label={t.bj} value={p.bj} set={set('bj')} /><F label={t.sw1} value={p.sw1} set={set('sw1')} /><F label={t.sw2} value={p.sw2} set={set('sw2')} /></div></fieldset>
    <fieldset className="ds-fs"><legend>{t.acc}</legend><div className="fc-params"><F label={t.ps} value={p.ps} set={set('ps')} /><F label={t.pq} value={p.pq} set={set('pq')} /><F label={t.eps} value={p.eps} set={set('eps')} /><F label={t.k} value={p.k} set={set('k')} /></div></fieldset>
    <fieldset className="ds-fs"><legend>{t.ctl}</legend><div className="fc-params">
      <label>{t.grade}<select value={p.grade} onChange={e => set('grade')(e.target.value)}><option value="1">{t.g1}</option><option value="2">{t.g2}</option></select></label>
      <F label={t.mt} value={p.mt} set={set('mt')} /><F label={t.mb} value={p.mb} set={set('mb')} /><F label={t.mg} value={p.mg} set={set('mg')} /></div></fieldset>
    <SolveBar t={t} busy={busy} onSample={sample} onClear={() => { setP(init); clear() }} onSolve={() => run({
      wallDepth: n(p.H) ?? 0, phi: n(p.phi) ?? 0, excDepth: n(p.h0) ?? 0, width: n(p.bj) ?? null, sw1: n(p.sw1) ?? null, sw2: n(p.sw2) ?? null, predSettle: n(p.ps) ?? null, predDisp: n(p.pq) ?? null,
      eps: n(p.eps) ?? 3, k: n(p.k) ?? 2, grade: p.grade === '2' ? 2 : 1, measTop: n(p.mt) ?? null, measBody: n(p.mb) ?? null, measGround: n(p.mg) ?? null,
    })} />
  </>
}

// ---------------------------------------------------------------- 2. Lún theo lớp – đĩa từ
function MagnetForm({ t, lang, busy, run, clear }: FormProps) {
  const [mode, setMode] = useState('STABLE'); const [h0, setH0] = useState('0'); const [ref, setRef] = useState('REF')
  const [rd, setRd] = useState<string[][]>([]); const [top, setTop] = useState<string[][]>([])
  const rCols: ColSpec[] = [{ key: 'd', label: t.date, kind: 'text', aliases: /ngay|date/ }, { key: 'p', label: t.code, kind: 'text', aliases: /ma|ban|nam cham|magnet|plate|code/ }, { key: 'l', label: t.dist, kind: 'num', aliases: /khoang cach|chieu dai|dist|length/ }]
  const tCols: ColSpec[] = [{ key: 'd', label: t.date, kind: 'text', aliases: /ngay|date/ }, { key: 'h', label: t.hTop, kind: 'num', aliases: /do cao|height|^h\b/ }]
  const body = () => {
    const f = filled(rd); const ds = dates(f.map(r => r[0])); const ft = filled(top); const dt = dates(ft.map(r => r[0]))
    return { mode, h0: n(h0) ?? 0, refCode: ref.trim() || 'REF',
      reads: f.map((r, i) => ({ t: ds[i], point: (r[1] ?? '').trim(), dist: n(r[2]) })).filter(x => x.t && x.point && x.dist != null),
      top: ft.map((r, i) => ({ t: dt[i], h: n(r[1]) })).filter(x => x.t && x.h != null) }
  }
  const sample = () => {
    setMode('STABLE'); setH0('0'); setRef('REF')
    setRd([['01/05/2012', 'REF', '20.126'], ['01/05/2012', 'BAN-1', '15.400'], ['01/05/2012', 'BAN-2', '10.121'], ['01/05/2012', 'BAN-3', '7.012'],
      ['08/05/2012', 'REF', '20.126'], ['08/05/2012', 'BAN-1', '15.414'], ['08/05/2012', 'BAN-2', '10.140'], ['08/05/2012', 'BAN-3', '7.042'],
      ['15/05/2012', 'REF', '20.126'], ['15/05/2012', 'BAN-1', '15.425'], ['15/05/2012', 'BAN-2', '10.150'], ['15/05/2012', 'BAN-3', '7.066']])
    setTop([['01/05/2012', '20.126'], ['08/05/2012', '20.123'], ['15/05/2012', '20.121']]); clear()
  }
  return <>
    <h3>{t.step2}</h3>
    <div className="fc-params"><label>{t.mode}<select value={mode} onChange={e => { setMode(e.target.value); clear() }}><option value="STABLE">{t.stable}</option><option value="UNSTABLE">{t.unstable}</option></select></label>
      {mode === 'STABLE' && <><F label={t.h0m} value={h0} set={setH0} /><label>{t.ref}<input value={ref} onChange={e => setRef(e.target.value)} maxLength={20} /></label></>}</div>
    <h3>{t.step1}</h3>
    <p className="muted small">{t.magHint}</p>
    <div className="fc-grid2"><div><h4>{t.magReads}</h4><SheetGrid id="ex-mag" lang={lang} cols={rCols} rows={rd} setRows={r => { setRd(r); clear() }} minRows={10} /></div>
      <div><h4>{t.topLev}</h4><SheetGrid id="ex-magtop" lang={lang} cols={tCols} rows={top} setRows={r => { setTop(r); clear() }} minRows={6} /></div></div>
    <SolveBar t={t} busy={busy} onSample={sample} onClear={() => { setRd([]); setTop([]); clear() }} onSolve={() => run(body())} />
  </>
}

// ---------------------------------------------------------------- 3. Inclinometer + trắc địa
function InclForm({ t, lang, busy, run, clear }: FormProps) {
  const [input, setInput] = useState('RAW'); const [L, setL] = useState('0.5'); const [ic, setIc] = useState('25000'); const [alpha, setAlpha] = useState('0'); const [bs, setBs] = useState(true)
  const [rd, setRd] = useState<string[][]>([]); const [geo, setGeo] = useState<string[][]>([])
  const raw = input === 'RAW'
  const rCols: ColSpec[] = raw
    ? [{ key: 'd', label: t.date, kind: 'text', aliases: /ngay|date/ }, { key: 'z', label: t.depth, kind: 'num', aliases: /do sau|depth/ }, { key: 'a0', label: 'A₀', kind: 'num', aliases: /^a ?0|a\+/ }, { key: 'a1', label: 'A₁₈₀', kind: 'num', aliases: /a ?180|a-/ },
      { key: 'b0', label: 'B₀', kind: 'num', aliases: /^b ?0|b\+/, optional: true }, { key: 'b1', label: 'B₁₈₀', kind: 'num', aliases: /b ?180|b-/, optional: true }]
    : [{ key: 'd', label: t.date, kind: 'text', aliases: /ngay|date/ }, { key: 'z', label: t.depth, kind: 'num', aliases: /do sau|depth/ }, { key: 'a', label: 'A (mm)', kind: 'num', aliases: /^a\b|truc a|axis a/ }, { key: 'b', label: 'B (mm)', kind: 'num', aliases: /^b\b|truc b|axis b/, optional: true }]
  const gCols: ColSpec[] = [{ key: 'd', label: t.date, kind: 'text', aliases: /ngay|date/ }, { key: 'x', label: t.qx, kind: 'num', aliases: /q ?x|dx/ }, { key: 'y', label: t.qy, kind: 'num', aliases: /q ?y|dy/ }]
  const body = () => {
    const f = filled(rd); const ds = dates(f.map(r => r[0])); const fg = filled(geo); const dg = dates(fg.map(r => r[0]))
    return { input, interval: n(L) ?? 0.5, ic: n(ic) ?? 0, alpha: n(alpha) ?? 0, bottomStable: bs,
      reads: f.map((r, i) => raw ? { t: ds[i], depth: n(r[1]), a0: n(r[2]) ?? null, a180: n(r[3]) ?? null, b0: n(r[4]) ?? null, b180: n(r[5]) ?? null } : { t: ds[i], depth: n(r[1]), a: n(r[2]) ?? null, b: n(r[3]) ?? null })
        .filter(x => x.t && x.depth != null),
      geo: fg.map((r, i) => ({ t: dg[i], qx: n(r[1]), qy: n(r[2]) })).filter(x => x.t && x.qx != null && x.qy != null) }
  }
  const sample = () => {
    // Tường sâu 20 m, khoảng đo 0,5 m, IC = 25 000; kỳ 2, 3 tường cong vào hố đào (tối đa ở 6 m); miệng ống đo toàn đạc
    const out: string[][] = []
    const ep: [string, number][] = [['01/03/2024', 0], ['01/04/2024', 1], ['01/05/2024', 1.8]]
    for (const [d, k] of ep) for (let z = 0.5; z <= 20.0001; z += 0.5) {
      const bend = k * 1.2 * Math.exp(-((z - 6) ** 2) / 18) * 0.5 * 25000 / 0.5 / 1000
      const a = 150 + 4 * Math.sin(z) + bend, b = -40 + 2 * Math.cos(z) + 0.2 * bend
      out.push([d, z.toFixed(1), (a + 3).toFixed(0), (-a + 3).toFixed(0), (b + 2).toFixed(0), (-b + 2).toFixed(0)])
    }
    setInput('RAW'); setL('0.5'); setIc('25000'); setAlpha('90'); setBs(true); setRd(out)
    setGeo([['01/04/2024', '-1.5', '9.8'], ['01/05/2024', '-2.6', '17.9']]); clear()
  }
  return <>
    <h3>{t.step2}</h3>
    <div className="fc-params"><label>{t.input}<select value={input} onChange={e => { setInput(e.target.value); setRd([]); clear() }}><option value="RAW">{t.raw}</option><option value="DEV">{t.dev}</option><option value="DISP">{t.disp}</option></select></label>
      {raw && <><F label={t.interval} value={L} set={setL} /><F label={t.ic} value={ic} set={setIc} /></>}<F label={t.alpha} value={alpha} set={setAlpha} />
      <label>{t.bottom}<select value={bs ? '1' : '0'} onChange={e => { setBs(e.target.value === '1'); clear() }}><option value="1">{t.bStable}</option><option value="0">{t.bUnstable}</option></select></label></div>
    <h3>{t.step1}</h3>
    <div className="fc-grid2"><div><h4>{t.iclReads}</h4><SheetGrid id={'ex-icl-' + input} lang={lang} cols={rCols} rows={rd} setRows={r => { setRd(r); clear() }} minRows={12} /></div>
      <div><h4>{t.geo}</h4><SheetGrid id="ex-iclgeo" lang={lang} cols={gCols} rows={geo} setRows={r => { setGeo(r); clear() }} minRows={6} /></div></div>
    <SolveBar t={t} busy={busy} onSample={sample} onClear={() => { setRd([]); setGeo([]); clear() }} onSolve={() => run(body())} />
  </>
}

// ---------------------------------------------------------------- 4. Chuyển dịch ngang tường vây
function WallForm({ t, lang, busy, run, clear }: FormProps) {
  const [pts, setPts] = useState<string[][]>([]); const [edge, setEdge] = useState<string[][]>([]); const [vert, setVert] = useState<string[][]>([]); const [ats, setAts] = useState<string[][]>([])
  const pCols: ColSpec[] = [{ key: 'c', label: t.point, kind: 'text', aliases: /diem|moc|point|ten/ }, { key: 'x', label: 'X (m)', kind: 'num', aliases: /^x\b/ }, { key: 'y', label: 'Y (m)', kind: 'num', aliases: /^y\b/ },
    { key: 'qx', label: t.qx, kind: 'num', aliases: /q ?x/ }, { key: 'qy', label: t.qy, kind: 'num', aliases: /q ?y/ }, { key: 'mx', label: t.mqx, kind: 'num', aliases: /m ?q ?x/, optional: true }, { key: 'my', label: t.mqy, kind: 'num', aliases: /m ?q ?y/, optional: true },
    { key: 'f', label: t.normal, kind: 'num', aliases: /phap tuyen|normal|phi/, optional: true }, { key: 'm', label: t.inModel, kind: 'text', optional: true }]
  const eCols: ColSpec[] = [{ key: 'c', label: t.point, kind: 'text' }, { key: 'x', label: t.xEdge, kind: 'num' }, { key: 'q', label: t.q, kind: 'num' }, { key: 'm', label: t.mq, kind: 'num', optional: true }, { key: 'i', label: t.inModel, kind: 'text', optional: true }]
  const vCols: ColSpec[] = [{ key: 'c', label: t.point, kind: 'text' }, { key: 'x', label: 'X (m)', kind: 'num' }, { key: 'h', label: t.hEl, kind: 'num' }, { key: 'q', label: t.q, kind: 'num' }, { key: 'm', label: t.mq, kind: 'num', optional: true }, { key: 'i', label: t.inModel, kind: 'text', optional: true }]
  const aCols: ColSpec[] = [{ key: 'p', label: t.point, kind: 'text' }, { key: 's', label: t.st, kind: 'text' }, { key: 'xs', label: t.xs, kind: 'num' }, { key: 'ys', label: t.ys, kind: 'num' }, { key: 'x', label: t.xo, kind: 'num' }, { key: 'y', label: t.yo, kind: 'num' },
    { key: 'ms', label: t.ms, kind: 'num' }, { key: 'mb', label: t.mbeta, kind: 'num' }]
  const body = () => ({
    points: filled(pts).filter(r => r[0]?.trim() && n(r[1]) != null && n(r[2]) != null && n(r[3]) != null && n(r[4]) != null)
      .map(r => ({ code: r[0].trim(), x: n(r[1]), y: n(r[2]), qx: n(r[3]), qy: n(r[4]), mqx: n(r[5]) ?? null, mqy: n(r[6]) ?? null, normal: n(r[7]) ?? null, inModel: yes(r[8]) })),
    edge: filled(edge).filter(r => r[0]?.trim() && n(r[1]) != null && n(r[2]) != null).map(r => ({ code: r[0].trim(), x: n(r[1]), q: n(r[2]), mq: n(r[3]) ?? null, inModel: yes(r[4]) })),
    vertical: filled(vert).filter(r => r[0]?.trim() && n(r[1]) != null && n(r[2]) != null && n(r[3]) != null).map(r => ({ code: r[0].trim(), x: n(r[1]), h: n(r[2]), q: n(r[3]), mq: n(r[4]) ?? null, inModel: yes(r[5]) })),
    stations: filled(ats).filter(r => r[0]?.trim() && r[1]?.trim() && [2, 3, 4, 5, 6, 7].every(i => n(r[i]) != null))
      .map(r => ({ point: r[0].trim(), station: r[1].trim(), xs: n(r[2]), ys: n(r[3]), x: n(r[4]), y: n(r[5]), ms: n(r[6]), mb: n(r[7]) })),
  })
  const sample = () => {
    // Golden Palace – luận án Bảng 5.11 (10 điểm lập mô hình + 5 điểm kiểm tra), 5.13, 5.14
    const g: string[][] = [['QT1', '39.752', '51.483', '-2.7', '3.5', '2.4', '1.6', '0'], ['QT2', '64.716', '7.950', '-2.1', '3.7', '2.1', '1.9', '90'], ['QT4', '85.778', '-15.849', '-0.4', '2.9', '1.5', '1.9', '90'],
      ['QT6', '45.192', '-51.068', '1.2', '3.1', '2.0', '0.8', '180'], ['QT7', '3.210', '-50.952', '0.7', '1.7', '0.6', '0.7', '180'], ['QT8', '-51.441', '-50.956', '-1.7', '-0.9', '1.4', '0.9', '180'],
      ['QT9', '-71.572', '-30.997', '-0.2', '-5.2', '1.4', '0.7', '270'], ['QT11', '-71.445', '20.863', '-2.7', '-2.1', '1.7', '2.0', '270'], ['QT13', '-37.928', '59.749', '1.0', '2.4', '2.6', '1.5', '0'],
      ['QT14', '-6.261', '59.776', '-2.9', '3.1', '2.9', '1.4', '0'], ['QT3', '86.203', '0.252', '-3.8', '3.3', '1.6', '2.0', '90'], ['QT5', '70.126', '-43.504', '1.1', '1.7', '1.4', '0.7', '135'],
      ['QT10', '-71.638', '-2.677', '-3.0', '-0.7', '1.5', '1.9', '270'], ['QT12', '-60.749', '53.079', '-1.0', '1.2', '2.1', '1.7', '315'], ['QT15', '16.865', '59.674', '-4.0', '5.0', '3.1', '1.4', '0']]
    setPts(g.map((r, i) => [...r, i < 10 ? t.yes : t.no]))
    setEdge([['QT6', '46.205', '3.1', '0.8', ''], ['QT7', '4.223', '1.7', '0.7', ''], ['QT8', '-50.428', '-0.9', '0.9', '']])
    setVert([['DT13', '-61.764', '2.340', '0.2', '0.9', ''], ['DT14', '-27.986', '2.340', '1.1', '0.7', ''], ['DT16', '40.027', '2.340', '-2.5', '1.4', ''], ['DT15GM', '10.765', '-3.510', '3.3', '1.6', ''],
      ['DT16GM', '38.957', '-3.510', '-3.3', '1.6', ''], ['DT15', '6.014', '2.340', '1.5', '0.9', t.no], ['DT14G', '-27.968', '-3.510', '2.0', '1.5', t.no]])
    setAts([['QT2', 'TM1', '0.000', '0.000', '64.7178', '7.9536', '1', '1'], ['QT2', 'TM2', '120.000', '40.000', '64.7151', '7.9549', '1', '1'], ['QT6', 'TM1', '0.000', '0.000', '45.1932', '-51.0662', '1', '1'], ['QT6', 'TM2', '120.000', '40.000', '45.1911', '-51.0655', '1', '1']])
    clear()
  }
  return <>
    <h3>{t.step1}</h3>
    <h4>{t.wallPts}</h4><SheetGrid id="ex-wall" lang={lang} cols={pCols} rows={pts} setRows={r => { setPts(r); clear() }} minRows={10} />
    <div className="fc-grid2"><div><h4>{t.edge}</h4><SheetGrid id="ex-edge" lang={lang} cols={eCols} rows={edge} setRows={r => { setEdge(r); clear() }} minRows={5} /></div>
      <div><h4>{t.vert}</h4><SheetGrid id="ex-vert" lang={lang} cols={vCols} rows={vert} setRows={r => { setVert(r); clear() }} minRows={5} /></div></div>
    <details><summary>{t.ats}</summary><SheetGrid id="ex-ats" lang={lang} cols={aCols} rows={ats} setRows={r => { setAts(r); clear() }} minRows={4} /></details>
    <SolveBar t={t} busy={busy} onSample={sample} onClear={() => { setPts([]); setEdge([]); setVert([]); setAts([]); clear() }} onSolve={() => run(body())} />
  </>
}

// ---------------------------------------------------------------- 5. Mô hình biến dạng
function ModelForm({ t, lang, busy, run, clear }: FormProps) {
  const [mode, setMode] = useState('SPACE'); const [kind, setKind] = useState('PLANE')
  const [sp, setSp] = useState<string[][]>([]); const [ser, setSer] = useState<string[][]>([]); const [pr, setPr] = useState<string[][]>([])
  const [unit, setUnit] = useState(''); const [deg, setDeg] = useState(''); const [fc, setFc] = useState(''); const [xn, setXn] = useState(''); const [yn, setYn] = useState('')
  const sCols: ColSpec[] = [{ key: 'c', label: t.code, kind: 'text', aliases: /moc|diem|ten|point/ }, { key: 'x', label: 'x (m)', kind: 'num', aliases: /^x\b/ }, { key: 'y', label: 'y (m)', kind: 'num', aliases: /^y\b/, optional: kind === 'LINE' },
    { key: 's', label: t.s, kind: 'num', aliases: /lun|^s\b|settle/ }, { key: 'm', label: t.mS, kind: 'num', aliases: /sai so|^m/, optional: true }, { key: 'i', label: t.inModel, kind: 'text', optional: true }]
  const tCols: ColSpec[] = [{ key: 't', label: t.t, kind: 'text', aliases: /thoi gian|ngay|^t\b|time|date/ }, { key: 's', label: t.s, kind: 'num', aliases: /lun|^s\b/ }, { key: 'm', label: t.mS, kind: 'num', optional: true }]
  const xCols: ColSpec[] = [{ key: 'x', label: xn || 'X', kind: 'num' }, { key: 'y', label: yn || 'Y', kind: 'num' }]
  const timeBody = useMemo(() => {
    const f = filled(ser); const isDate = f.length > 0 && f.every(r => looksDate(r[0] ?? '')); const ds = isDate ? dates(f.map(r => r[0])) : []
    return f.map((r, i) => isDate ? { date: ds[i], t: null, s: n(r[1]), ms: n(r[2]) ?? null } : { t: n(r[0]) ?? null, date: null, s: n(r[1]), ms: n(r[2]) ?? null }).filter(x => x.s != null && (x.t != null || x.date))
  }, [ser])
  const body = () => mode === 'SPACE'
    ? { mode, kind, points: filled(sp).filter(r => r[0]?.trim() && n(r[1]) != null && n(r[3]) != null).map(r => ({ code: r[0].trim(), x: n(r[1]), y: n(r[2]) ?? 0, s: n(r[3]), ms: n(r[4]) ?? null, inModel: yes(r[5]) })) }
    : mode === 'TIME'
      ? { mode, series: timeBody, timeUnit: unit || null, degree: n(deg) != null ? Math.round(n(deg)!) : null, forecast: fc.split(/[;\s]+/).map(x => n(x)).filter(x => x != null) }
      : { mode, xName: xn || null, yName: yn || null, pairs: filled(pr).map(r => ({ x: n(r[0]), y: n(r[1]) })).filter(x => x.x != null && x.y != null) }
  const sample = () => {
    if (mode === 'SPACE') {
      if (kind === 'PARABOLA') setSp([['N1', '17.040', '1.484', '-26.72', '0.27', ''], ['N2', '12.515', '3.673', '-22.09', '0.29', ''], ['N4', '-0.634', '-5.864', '-34.16', '0.25', ''], ['N5', '-0.395', '2.582', '-23.84', '0.26', ''],
        ['N6', '12.243', '-7.032', '-33.31', '0.26', ''], ['N7', '-13.473', '-5.164', '-37.44', '0.24', ''], ['N8', '-5.721', '4.350', '-23.11', '0.27', ''], ['N10', '-21.574', '5.970', '-29.09', '0.22', ''],
        ['N3', '9.613', '2.463', '-23.85', '0.29', t.no], ['N9', '-11.776', '3.505', '-27.79', '0.30', t.no]])
      else if (kind === 'LINE') setSp([['M1', '-8.547', '', '-8.05', '0.46', ''], ['M6', '-1.762', '', '-8.02', '0.46', ''], ['M11', '10.309', '', '-7.77', '0.44', ''], ['M7', '5.452', '', '-7.96', '0.46', t.no]])
      else setSp([['M1', '-3.995', '-10.505', '-8.05', '0.46', ''], ['M2', '-0.710', '-10.601', '-7.71', '0.45', ''], ['M3', '4.075', '-10.609', '-8.03', '0.45', ''], ['M4', '3.990', '-3.591', '-8.10', '0.45', ''],
        ['M6', '-3.989', '-3.720', '-8.02', '0.46', ''], ['M7', '-3.981', '3.494', '-7.96', '0.46', ''], ['M8', '-0.871', '3.524', '-7.92', '0.45', ''], ['M11', '-3.951', '8.351', '-7.77', '0.44', ''],
        ['M12', '0.074', '8.630', '-7.96', '0.41', ''], ['M13', '4.662', '6.615', '-7.78', '0.42', ''], ['M14', '4.701', '8.408', '-7.85', '0.42', ''],
        ['M5', '-0.879', '-3.690', '-7.85', '0.46', t.no], ['M9', '3.998', '3.619', '-8.09', '0.45', t.no], ['M10', '0.258', '6.583', '-7.41', '0.45', t.no]])
    } else if (mode === 'TIME') {
      setSer([['1.06', '-4.59', '0.30'], ['2.06', '-9.00', '0.26'], ['3.13', '-13.13', '0.24'], ['4.16', '-16.40', '0.25'], ['5.23', '-20.16', '0.29'], ['6.23', '-23.41', '0.28'], ['7.23', '-27.52', '0.24']])
      setUnit(lang === 'en' ? 'months' : 'tháng'); setDeg(''); setFc('8.50; 9.43; 10.46; 11.50')
    } else {
      const h = [-9.03, -8.99, -9.04, -9.05, -9.16, -9.12, -9.10, -9.13, -9.19, -9.21, -9.21, -9.22, -9.23, -9.19, -9.14, -9.15, -9.10, -8.99, -8.93, -8.88, -8.73, -8.71, -8.63, -8.62, -8.53, -8.49, -8.48, -8.53, -8.51, -8.53, -8.49, -8.53, -8.51, -8.51, -8.53, -8.49, -8.53]
      const s = [-0.05, -0.32, -0.16, -0.41, -0.55, -6.42, -17.06, -20.20, -22.14, -22.89, -22.93, -25.13, -24.93, -30.62, -37.21, -37.94, -38.30, -38.95, -39.08, -39.60, -39.25, -39.84, -39.83, -39.99, -40.63, -41.41, -41.23, -41.81, -42.23, -43.18, -43.46, -44.26, -44.68, -44.80, -44.73, -44.27, -44.59]
      setPr(h.map((x, i) => [x.toFixed(2), s[i].toFixed(2)])); setXn(lang === 'en' ? 'Groundwater H (m)' : 'Mực nước ngầm H (m)'); setYn(lang === 'en' ? 'Settlement S (mm)' : 'Độ lún S (mm)')
    }
    clear()
  }
  return <>
    <h3>{t.step2}</h3>
    <div className="fc-params"><label>{t.mMode}<select value={mode} onChange={e => { setMode(e.target.value); clear() }}><option value="SPACE">{t.space}</option><option value="TIME">{t.time}</option><option value="CORR">{t.corr}</option></select></label>
      {mode === 'SPACE' && <label>{t.kind}<select value={kind} onChange={e => { setKind(e.target.value); clear() }}><option value="PLANE">{t.plane}</option><option value="LINE">{t.line}</option><option value="PARABOLA">{t.parab}</option></select></label>}
      {mode === 'TIME' && <><label>{t.unit}<input value={unit} onChange={e => setUnit(e.target.value)} maxLength={16} /></label><F label={t.deg} value={deg} set={setDeg} /><F label={t.fc} value={fc} set={setFc} ph="8.5; 9.5" /></>}
      {mode === 'CORR' && <><label>{t.xName}<input value={xn} onChange={e => setXn(e.target.value)} maxLength={40} /></label><label>{t.yName}<input value={yn} onChange={e => setYn(e.target.value)} maxLength={40} /></label></>}</div>
    <h3>{t.step1}</h3>
    {mode === 'SPACE' && <><h4>{t.spPts}</h4><SheetGrid id="ex-sp" lang={lang} cols={sCols} rows={sp} setRows={r => { setSp(r); clear() }} minRows={10} /></>}
    {mode === 'TIME' && <><h4>{t.ser}</h4><SheetGrid id="ex-ser" lang={lang} cols={tCols} rows={ser} setRows={r => { setSer(r); clear() }} minRows={10} /></>}
    {mode === 'CORR' && <><h4>{t.pairs}</h4><SheetGrid id="ex-corr" lang={lang} cols={xCols} rows={pr} setRows={r => { setPr(r); clear() }} minRows={10} /></>}
    <SolveBar t={t} busy={busy} onSample={sample} onClear={() => { setSp([]); setSer([]); setPr([]); clear() }} onSolve={() => run(body())} />
  </>
}

// ---------------------------------------------------------------- 6. Hư hại công trình lân cận
function DamageForm({ t, lang, busy, run, clear }: FormProps) {
  const [sp, setSp] = useState<string[][]>([])
  const cols: ColSpec[] = [{ key: 'n', label: t.span, kind: 'text', aliases: /nhip|span/ }, { key: 'l', label: t.L, kind: 'num', aliases: /^l\b|chieu dai|length/ }, { key: 'h', label: t.Hh, kind: 'num', aliases: /^h\b|chieu cao|height/, optional: true },
    { key: 'av', label: t.av, kind: 'num' }, { key: 'bv', label: t.bv, kind: 'num' }, { key: 'al', label: t.al, kind: 'num', optional: true }, { key: 'bl', label: t.bl, kind: 'num', optional: true },
    { key: 'cl', label: t.cl, kind: 'num', optional: true }, { key: 'dl', label: t.dl, kind: 'num', optional: true }, { key: 'w', label: t.crack, kind: 'num', optional: true }]
  const body = () => ({ spans: filled(sp).filter(r => r[0]?.trim() && n(r[1]) != null && n(r[3]) != null && n(r[4]) != null)
    .map(r => ({ name: r[0].trim(), l: n(r[1]), h: n(r[2]) ?? null, av: n(r[3]), bv: n(r[4]), al: n(r[5]) ?? null, bl: n(r[6]) ?? null, cl: n(r[7]) ?? null, dl: n(r[8]) ?? null, crack: n(r[9]) ?? null })) })
  const sample = () => {
    // Hình 4.5 (Cording et al. 2001 qua Moorak Son 2003): ba nhịp nhà khung gạch cạnh hố đào
    setSp([['1', '6.1', '5.1', '38.77', '16.54', '8.92', '4.83', '30.90', '14.73', '3'], ['2', '6.1', '5.1', '16.54', '6.12', '4.83', '4.83', '14.73', '14.48', '0.5'], ['3', '6.1', '5.1', '6.12', '-3.40', '4.83', '4.83', '14.48', '14.48', '']]); clear()
  }
  return <>
    <h3>{t.step1}</h3>
    <p className="muted small">{t.dmgHint}</p>
    <SheetGrid id="ex-dmg" lang={lang} cols={cols} rows={sp} setRows={r => { setSp(r); clear() }} minRows={6} />
    <SolveBar t={t} busy={busy} onSample={sample} onClear={() => { setSp([]); clear() }} onSolve={() => run(body())} />
  </>
}
