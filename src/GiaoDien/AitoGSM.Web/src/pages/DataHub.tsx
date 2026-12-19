import { lazy, Suspense, useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { api, type AlarmStateItem, type DataMeasurement, type Me, type OverviewData, type Project, type SeriesCell, type SeriesColumn, type SeriesPage, type SeriesRes,
  type SeriesSummary } from '../api'
import { useSharedProject, readNav, navPush, navReplace, routeOf, type NavParams } from '../nav'
import type { DSeries } from '../DataChart'
import { ChartSettings, loadSettings, loadShowReservoir, saveShowReservoir, type DSettings } from '../DataChartSettings'
import { DrawMore } from './DataDrawMore'
import { msg, tx, txLang, type MsgRef } from '../lang/tx'
import { ErrorBox, Modal } from '../ui'
import { TrendTab } from './Analysis'
import { ReportsPage } from './Reports'
import { soDo, tzNhan } from '../so'
import { TimezoneSelect } from '../muiGio'
import { Icon } from '../icons'
import { notify } from '../actions'
import { cycleText } from './cycle'
import { coVanDe, kiemTraXemXet, type QuyetDinh } from '../xemxet'
import { useLive } from '../live'

const DataChart = lazy(() => import('../DataChart').then(m => ({ default: m.DataChart })))
const SEL_KEY = 'aito.du-lieu.chon'
/** So sánh tối đa 10 cảm biến cùng loại trên một đồ thị (chủ dự án 04/12/2026; trước đó 4). Máy chủ nhận ≤ 12 chuỗi mỗi lần (+ đại lượng thêm + mực nước hồ). */
// Hồ sơ giao diện 16/12/2026 mục 3.1 (chủ dự án duyệt): tối đa 6 chuỗi – chuỗi thứ 7 bị chặn kèm lời nhắc (không tự bỏ chuỗi cũ)
const MAX_SERIES = 6
const MAX_API = 12
const PAGE = 200
const CHART_POINTS = 2000
/** Đại lượng "Mực nước hồ" theo bảng thuật ngữ – cảm biến này của dự án được gắn vào trục phải của mọi biểu đồ. */
const RESERVOIR_TERM = 'RESERVOIR_WATER_LEVEL'
const QUALITY: Record<string, MsgRef> = { VALID: msg('Hợp lệ'), SUSPECT: msg('Nghi vấn'), INVALID: msg('Không hợp lệ'), REJECTED: msg('Đã loại'), OTHER: msg('Khác') }
const REVIEW: Record<string, MsgRef> = { ACCEPTED: msg('Đã chấp nhận'), REJECTED: msg('Đã loại'), NOTE: msg('Có ghi chú') }
const STATUS: Record<string, [string, MsgRef]> = {
  OK: ['ok', msg('Bình thường')], TRE: ['warn', msg('Trễ số liệu')], CHUA_CO_SO_LIEU: ['', msg('Chưa có số liệu')], CHUA_NOI: ['', msg('Chưa nối thiết bị')],
}
type Preset = '1h' | '24h' | '7d' | '30d' | '1y' | 'custom'
const PRESETS: [Preset, MsgRef, number][] = [['1h', msg('1 giờ'), 1], ['24h', msg('24 giờ'), 24], ['7d', msg('7 ngày'), 168], ['30d', msg('30 ngày'), 720], ['1y', msg('1 năm'), 8760]] // GD-5 (3.1 – 40): 1 năm, tự chuyển sang trung bình ngày
const RES: [SeriesRes, MsgRef][] = [['RAW', msg('Từng lần đo')], ['HOUR', msg('Giờ')], ['DAY', msg('Ngày')], ['WEEK', msg('Tuần')]]
type View = 'bieu-do' | 'bang' | 'xu-the'
const VIEWS: [View, MsgRef][] = [['bieu-do', msg('Biểu đồ')], ['bang', msg('Bảng số liệu')], ['xu-the', msg('Phân tích')]]
/** Tên loại cảm biến theo thứ nguyên của đại lượng (nhóm cột trái – bản mẫu chủ dự án 27/11/2026); chưa có tên → mã đại lượng. */
const DIM: Record<string, MsgRef> = {
  PRESSURE: msg('Áp lực'), TEMPERATURE: msg('Nhiệt độ'), STRAIN: msg('Biến dạng'), DISPLACEMENT: msg('Chuyển vị'), LENGTH: msg('Chuyển vị'), FORCE: msg('Lực'),
  ANGLE: msg('Nghiêng'), WATER_LEVEL: msg('Mực nước'), FREQUENCY: msg('Tần số'), CURRENT: msg('Dòng điện'), VOLTAGE: msg('Điện áp'), FLOW: msg('Lưu lượng'),
}
/** Thứ nguyên chuẩn hóa: CSDL lưu chữ thường (temperature, frequency, length…) – trước tra bằng chữ hoa nên hiện mã thô FREQUENCY_HZ / TEMPERATURE_C (ảnh check.docx 04/12/2026);
 *  mực nước (m) cũng là «length» nên tách riêng theo mã đại lượng. */
const dimOf = (m: DataMeasurement) => m.quantityCode === 'WATER_LEVEL_M' ? 'WATER_LEVEL' : (m.dimension ?? '').toUpperCase()
const dimName = (m: DataMeasurement) => DIM[dimOf(m)] ? tx(DIM[dimOf(m)]) : m.quantityCode
/** Tên nhóm: đại lượng theo bảng thuật ngữ đã duyệt (tn.docx 04/12/2026) khi cảm biến đã có; chưa có → theo thứ nguyên như cũ. */
const typeName = (m: DataMeasurement) => m.quantityTermVi ? (txLang() === 'en' ? m.quantityTermEn ?? m.quantityTermVi : m.quantityTermVi)
  : dimName(m)
/** Tên một chuỗi khi hiện cạnh chuỗi chính của CÙNG điểm đo: đại lượng (quantityTerm) gán theo ĐIỂM nên mọi chuỗi của điểm mang chung một tên –
 *  số đọc đầu vào (nhiệt độ, tần số Hz, dòng mA) hoặc khác thứ nguyên với chuỗi chính thì gọi theo thứ nguyên của chính nó (lỗi tìm thấy 04/12/2026). */
const qtyName = (m: DataMeasurement, main?: DataMeasurement) => m.role === 'INPUT' || (main && dimOf(m) !== dimOf(main))
  ? dimName(m) : typeName(m)
/** Thứ nguyên phụ (không phải đại lượng chính của điểm đo) – nhóm theo thứ nguyên, ghi kèm đại lượng của điểm để phân biệt. */
const AUX_DIM = new Set(['TEMPERATURE', 'FREQUENCY', 'CURRENT', 'VOLTAGE'])
/** Tên nhóm cột «Dữ liệu đo» (căn chỉnh theo ảnh chủ dự án 04/12/2026 – trước hiện «Áp lực nước lỗ rỗng · °C» cho chuỗi nhiệt độ). */
const groupName = (m: DataMeasurement) => AUX_DIM.has(dimOf(m)) && m.quantityTermVi ? `${dimName(m)} – ${typeName(m)}` : typeName(m)
const groupKey = (m: DataMeasurement) => m.quantityTerm ? `${m.quantityTerm}|${m.canonicalUnit}` : m.quantityCode
const DEV: Record<string, [string, MsgRef]> = {
  OK: ['ok', msg('Thiết bị đang kết nối')], MAT_LIEN_LAC: ['warn', msg('Thiết bị mất liên lạc')], LOI: ['err', msg('Thiết bị báo lỗi')], CHUA_KET_NOI: ['', msg('Thiết bị chưa kết nối')],
}

// GD-1 (hồ sơ v3 – 1.1): số đo theo độ phân giải của đơn vị (kPa 0,1 · m 0,01 · Hz 0,1 …), không còn 3 số lẻ cố định
const num = (v: number | null | undefined, unit?: string | null) => soDo(v, unit)
/** Độ phân giải gợi ý theo độ dài khoảng (chủ dự án 25/11): ≤ 1 ngày từng lần đo, ≤ 14 ngày theo giờ, ≤ 120 ngày theo ngày, còn lại theo tuần. */
function autoRes(ms: number): SeriesRes { const h = ms / 3600000; return h <= 24 ? 'RAW' : h <= 24 * 14 ? 'HOUR' : h <= 24 * 400 ? 'DAY' : 'WEEK' } // GD-5 (3.1 – 40): 1 năm → trung bình ngày
function fmtT(iso: string | null | undefined, tz: string, res: SeriesRes = 'RAW') {
  if (!iso) return '—'
  const o: Intl.DateTimeFormatOptions = res === 'RAW' ? { year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', second: '2-digit' }
    : res === 'HOUR' ? { year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit' } : { year: 'numeric', month: '2-digit', day: '2-digit' }
  try { const s = new Intl.DateTimeFormat('sv-SE', { timeZone: tz, ...o }).format(new Date(iso)); return res === 'WEEK' ? tx('Tuần từ {a}', { a: s }) : s } catch { return iso }
}
const localInput = (d: Date) => new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 16)
/** Số đo gốc đi kèm giá trị kỹ thuật: tần số (Hz) và nhiệt độ (°C) – nhận theo đơn vị. */
const isHz = (u: string) => /^hz$/i.test(u.trim())
const isTemp = (u: string) => /°\s*c|^deg\s*c$|^c$/i.test(u.trim())
const inputOf = (x: SeriesCell | null | undefined, f: (u: string) => boolean) => x?.inputs?.find(v => f(v.unit))?.value ?? null
/** Ghi chú một dòng: chất lượng khác "Hợp lệ" (nghi vấn / không hợp lệ). */
const noteOf = (x: SeriesCell | null | undefined) => x && x.quality && x.quality !== 'VALID' ? tx(QUALITY[x.quality] ?? QUALITY.OTHER) : ''

/**
 * Màn hình Dữ liệu – tái cấu trúc theo chủ dự án 04/12/2026 (giữ nguyên chức năng, chia lại bố cục):
 *  - Hàng trên 3 ô tách bạch: Chọn dự án · Giá trị hiện tại của cảm biến được chọn · Lập báo cáo.
 *  - Cột trái «Dữ liệu đo»: tên nhóm in đậm, mở/đóng xem chi tiết như cũ; cột phải «Trạng thái dự án» như cũ; hai cột kéo hết chân màn hình.
 *  - Giữa: thanh thời gian + MỘT nút «Xuất dữ liệu»; thẻ Biểu đồ (chấm + đường trơn, cài đặt, xuất ảnh, đại lượng thêm của điểm đo,
 *    ≤ 10 cảm biến cùng loại, mực nước hồ ở trục phải) · Bảng số liệu (Thời gian | Giá trị | Số đo Hz | Nhiệt độ | Ghi chú) · Phân tích (giữ như cũ).
 * Trước đó: bản mẫu 27/11/2026 (Downloads/Mockup.html) – ba cột; Dữ liệu tái cấu trúc 25/11/2026.
 */
export function DataHub({ me, tab, go }: { me: Me; tab?: string; go: (r: string) => void }) {
  const admin = me.role === 'AITOGY_ADMIN'
  // Dự án · cảm biến đang chọn · khung xem nằm trên đường dẫn (#/du-lieu?p=&m=&v=) → nút Quay lại / Back lùi đúng màn hình trước (Sửa lỗi đợt 1, 27/11/2026)
  const [nav, setNav] = useState(() => readNav('du-lieu'))
  useEffect(() => {
    const on = () => setNav(readNav('du-lieu'))
    window.addEventListener('hashchange', on)
    return () => window.removeEventListener('hashchange', on)
  }, [])
  const [projects, setProjects] = useState<Project[] | null>(null)
  const [project, setProject] = useSharedProject(nav?.p)
  useEffect(() => { if (nav?.p && nav.p !== project) setProject(nav.p) }, [nav?.p]) // eslint-disable-line react-hooks/exhaustive-deps
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { api.projects().then(p => { setProjects(p); if (!p.some(x => x.projectId === project) && p[0]) setProject(p[0].projectId) }, setError) }, []) // eslint-disable-line react-hooks/exhaustive-deps
  const p = projects?.find(x => x.projectId === project)

  if (tab === 'bao-cao') return <ReportsPage admin={me.role === 'AITOGY_ADMIN'} /> // quay lại: nút "← Dữ liệu" chung trên thanh trên cùng
  if (projects?.length === 0) return <section className="card"><p className="muted">{tx('Chưa có dự án')}</p></section>
  return (
    <>
      <ErrorBox error={error} />
      {p && <Workspace key={p.projectId} project={p} projects={projects ?? []} admin={admin} go={go} want={!nav?.p || nav.p === p.projectId ? nav : null}
        setProject={id => { setProject(id); navPush(routeOf('du-lieu', { p: id })) }} />}
    </>
  )
}

const asView = (v: string | null | undefined): View => VIEWS.some(([k]) => k === v) ? v as View : 'bieu-do'

function Workspace({ project, projects, setProject, admin, go, want }: { project: Project; projects: Project[]; setProject: (p: string) => void; admin: boolean
  go: (r: string) => void; want: NavParams | null }) {
  const wantRef = useRef(want) // chỉ áp dụng lần tải đầu
  const tz = project.timezone
  const [list, setList] = useState<DataMeasurement[] | null>(null)
  const [full, setFull] = useState<DataMeasurement[]>([]) // cả số đọc đầu vào (Hz, nhiệt độ) – để chọn «đại lượng thêm» trên biểu đồ
  const [ov, setOv] = useState<OverviewData | null>(null)
  const [al, setAl] = useState<Record<string, AlarmStateItem>>({})
  const [sel, setSel] = useState<string[]>([])
  const [extras, setExtras] = useState<string[]>([])
  const [q, setQ] = useState('')
  const [preset, setPreset] = useState<Preset>('24h')
  const [custom, setCustom] = useState(() => ({ from: localInput(new Date(Date.now() - 86400000)), to: localInput(new Date()) }))
  const [view, setView] = useState<View>(() => asView(want?.v))
  const [allRaw, setAllRaw] = useState(false) // «Hiện cả số đo gốc» – bảng và Xuất dữ liệu dùng chung
  const [chartSet, setChartSet] = useState<DSettings>(() => loadSettings())
  const [showRes, setShowRes] = useState(loadShowReservoir)
  const [chartSetOpen, setChartSetOpen] = useState(false)
  // Dự án đang cảnh báo (mọi dự án được xem) – đánh dấu ⚠ trong ô Chọn dự án (check.docx 04/12/2026: quản trị / khách nhiều dự án phải thấy ngay)
  const [alarmP, setAlarmP] = useState<Map<string, number>>(new Map())
  useEffect(() => {
    if (projects.length < 2) return
    let off = false
    const load = () => api.overviewSummary().then(r => { if (!off) setAlarmP(new Map(r.alarmProjects.map(a => [a.projectId, a.active]))) }, () => { /* giữ số cũ */ })
    void load(); const t = window.setInterval(load, 60000)
    return () => { off = true; window.clearInterval(t) }
  }, [projects.length])
  const [tick, setTick] = useState(0) // tự cập nhật: khoảng "đến bây giờ" trượt theo
  const [autoOk, setAutoOk] = useState(true)
  const [error, setError] = useState<unknown>(null)
  const first = useRef(true)
  const listRef = useRef<DataMeasurement[] | null>(null)
  const selRef = useRef(sel); selRef.current = sel
  const viewRef = useRef(view); viewRef.current = view
  /** Ghi màn hình đang xem lên đường dẫn: push = thêm bước lịch sử (đổi cảm biến / khung xem), không thì thay bước hiện tại. */
  const sync = (s: string[], v: View, push: boolean) => {
    const r = routeOf('du-lieu', { p: project.projectId, m: s.join(','), v: v === 'bieu-do' ? null : v })
    if (push) navPush(r); else navReplace(r)
  }

  useEffect(() => {
    Promise.all([api.dataMeasurements(project.projectId), api.overview(project.projectId).catch(() => null), api.alarmStates(project.projectId).catch(() => [] as AlarmStateItem[])])
      .then(([l0, o, a]) => {
        const l = l0.filter(m => m.role !== 'INPUT') // theo cảm biến: số đọc thô đầu vào của công thức ẩn phía sau
        setList(l); setFull(l0); setOv(o); setAl(Object.fromEntries(a.map(x => [x.measurementId, x])))
        let saved: string[] = []
        try { saved = JSON.parse(localStorage.getItem(SEL_KEY) ?? '[]') as string[] } catch { /* bỏ qua */ }
        listRef.current = l
        if (!first.current) return // tự cập nhật 60 s: giữ nguyên lựa chọn
        first.current = false
        const w = wantRef.current; wantRef.current = null
        const wantM = (w?.m ?? '').split(',').filter(id => l.some(m => m.measurementId === id)).slice(0, MAX_SERIES)
        if (wantM.length) saved = wantM
        else if (w?.pt) { const ofPoint = l.filter(m => m.pointId === w.pt).slice(0, MAX_SERIES).map(m => m.measurementId); if (ofPoint.length) saved = ofPoint }
        const ok = saved.filter(id => l.some(m => m.measurementId === id)).slice(0, MAX_SERIES)
        const s = ok.length ? ok : l.filter(m => m.acceptedSamples > 0).slice(0, 1).map(m => m.measurementId)
        setSel(s)
        sync(s, viewRef.current, false) // bước lịch sử hiện tại ghi đúng màn hình đang xem
      }, setError)
  }, [project.projectId, tick]) // eslint-disable-line react-hooks/exhaustive-deps
  // Back / Forward / "← Quay lại": đường dẫn đổi → hiện lại đúng cảm biến + khung xem của bước đó
  useEffect(() => {
    const on = () => {
      const n = readNav('du-lieu')
      if (n?.p && n.p !== project.projectId) return
      const ids = (n?.m ?? '').split(',').filter(id => listRef.current?.some(m => m.measurementId === id))
      if (!ids.length) { sync(selRef.current, viewRef.current, false); return } // bấm menu "Dữ liệu" khi đang ở đây: giữ nguyên
      setSel(cur => cur.join(',') === ids.join(',') ? cur : ids)
      setView(asView(n?.v))
    }
    window.addEventListener('hashchange', on)
    return () => window.removeEventListener('hashchange', on)
  }, [project.projectId]) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { try { localStorage.setItem(SEL_KEY, JSON.stringify(sel)) } catch { /* bỏ qua */ } }, [sel])
  // D1 (26/11/2026): không có nút Làm mới – tự cập nhật mỗi 60 giây khi khoảng tính đến hiện tại và đang xem Biểu đồ
  useEffect(() => {
    const t = window.setInterval(() => { if (document.visibilityState === 'visible') setAutoOk(true) }, 60000)
    return () => window.clearInterval(t)
  }, [])

  const range = useMemo(() => {
    if (preset === 'custom') { const f = new Date(custom.from), t = new Date(custom.to); return { from: f, to: t, ok: f < t } }
    const to = new Date(); to.setSeconds(0, 0); to.setMinutes(to.getMinutes() + 1)
    const h = PRESETS.find(x => x[0] === preset)![2]
    return { from: new Date(to.getTime() - h * 3600000), to, ok: true }
  }, [preset, custom, tick]) // eslint-disable-line react-hooks/exhaustive-deps
  // D2 (26/11/2026): tự chọn theo khoảng; GD-5 (3.1 – 42): người dùng chọn Từng lần đo / TB giờ / TB ngày (trung bình không tính số nghi vấn)
  const [resPick, setResPick] = useState<'AUTO' | SeriesRes>('AUTO')
  const effRes = resPick === 'AUTO' ? autoRes(range.to.getTime() - range.from.getTime()) : resPick

  useLive(project.projectId, () => setAutoOk(true)) // Kiến trúc R01 tầng ④: có số mới → biểu đồ tự cập nhật ngay
  useEffect(() => {
    if (!autoOk) return
    setAutoOk(false)
    if (preset !== 'custom' && view === 'bieu-do' && list) setTick(t => t + 1)
  }, [autoOk]) // eslint-disable-line react-hooks/exhaustive-deps
  const qOf = (id: string) => { const m = list?.find(x => x.measurementId === id); return m ? groupKey(m) : undefined } // cùng nhóm đại lượng + đơn vị
  // So sánh chỉ trong CÙNG loại: tích cảm biến khác loại → bắt đầu lựa chọn mới với cảm biến đó
  const toggle = (id: string) => {
    if (!sel.includes(id) && sel.length >= MAX_SERIES && (!sel.length || qOf(sel[0]) === qOf(id))) {
      notify(tx('Biểu đồ đã có {n} chuỗi (tối đa) – bỏ đánh dấu một chuỗi trước khi thêm.', { n: MAX_SERIES })); return
    }
    const s = sel.includes(id) ? (sel.length > 1 ? sel.filter(x => x !== id) : sel)
      : sel.length && qOf(sel[0]) !== qOf(id) ? [id] : [...sel, id]
    setSel(s); sync(s, view, false)
  }
  const only = (id: string) => { if (sel.length === 1 && sel[0] === id) return; setSel([id]); sync([id], view, true) }
  const pickView = (v: View) => { if (v === view) return; setView(v); sync(sel, v, true) }
  const shownView: View = view === 'xu-the' && sel.length > 1 ? 'bieu-do' : view
  // GD-5 (hồ sơ v3 – 3.1, 24–26): chip Tất cả · Cảnh báo · Mất dữ liệu (bằng 0 vẫn bấm được, danh sách trống có lời giải thích)
  const [chip, setChip] = useState<'all' | 'alarm' | 'lost'>('all')
  const isAlarm = (id: string) => al[id]?.state === 'ACTIVE'
  const isLost = (id: string) => ov?.sensors.find(x => x.measurementId === id)?.status === 'TRE'
  const shown = useMemo(() => {
    const k = q.trim().toLowerCase()
    return (list ?? []).filter(m => !k || m.code.toLowerCase().includes(k) || (m.pointCode ?? '').toLowerCase().includes(k) || (m.pointName ?? '').toLowerCase().includes(k))
      .filter(m => chip === 'all' || (chip === 'alarm' ? isAlarm(m.measurementId) : isLost(m.measurementId)))
      .sort((x, y) => (x.pointCode ?? x.code).localeCompare(y.pointCode ?? y.code, undefined, { numeric: true }))
  }, [list, q, chip, al, ov]) // eslint-disable-line react-hooks/exhaustive-deps
  const latest = (id: string) => ov?.sensors.find(s => s.measurementId === id)
  const label = (id: string) => { const m = full.find(x => x.measurementId === id); return m ? (m.pointCode ?? m.code) : id }
  const primary = list?.find(m => m.measurementId === sel[0])
  const args = { project: project.projectId, ids: sel, from: range.from.toISOString(), to: range.to.toISOString(), res: effRes, tz }

  // Đại lượng thêm của điểm đo đang chọn (chỉ khi xem một cảm biến): các chuỗi khác cùng điểm – nhiệt độ, mực nước, tần số…
  const extraOptions = useMemo(() => sel.length !== 1 || !primary?.pointId ? []
    : full.filter(m => m.pointId === primary.pointId && m.measurementId !== primary.measurementId && m.quantityTerm !== RESERVOIR_TERM), [full, sel, primary])
  useEffect(() => { setExtras(e => e.filter(id => extraOptions.some(m => m.measurementId === id))) }, [extraOptions])
  // Mực nước hồ: điểm đo được CHỌN đại lượng «Mực nước hồ» khi thiết lập (loại mực nước không tự gán) – lấy chuỗi kỹ thuật (bỏ số đọc đầu vào mA), ưu tiên đơn vị m
  const reservoir = useMemo(() => {
    const c = full.filter(m => m.quantityTerm === RESERVOIR_TERM && m.role !== 'INPUT')
    return c.find(m => m.canonicalUnit === 'm') ?? c.find(m => m.role === 'OUTPUT') ?? c[0] ?? null
  }, [full])

  const ago = (iso: string | null | undefined) => {
    if (!iso) return tx('Chưa có số liệu')
    const m = Math.round((Date.now() - new Date(iso).getTime()) / 60000)
    return m < 1 ? tx('vừa xong') : m < 60 ? tx('{a} phút trước', { a: m }) : m < 1440 ? tx('{a} giờ trước', { a: Math.round(m / 60) }) : fmtT(iso, tz)
  }

  const groups = useMemo(() => {
    const g = new Map<string, { key: string; name: string; unit: string; items: DataMeasurement[]; total: number }>()
    for (const m of list ?? []) {
      const k = groupKey(m)
      if (!g.has(k)) g.set(k, { key: k, name: groupName(m), unit: m.canonicalUnit, items: [], total: 0 })
      g.get(k)!.total++
    }
    for (const m of shown) g.get(groupKey(m))?.items.push(m)
    return [...g.values()].sort((x, y) => x.name.localeCompare(y.name) || x.unit.localeCompare(y.unit))
  }, [list, shown])
  const [open, setOpen] = useState<Set<string>>(new Set())
  const pk = primary ? groupKey(primary) : undefined
  useEffect(() => { if (pk) setOpen(o => o.has(pk) ? o : new Set([...o, pk])) }, [pk])
  const devOf = (id: string) => { const d = latest(id)?.device; return d ? ov?.devices.find(x => x.serial === d) : undefined }

  // ---- ô «Giá trị hiện tại»
  const nowBox = (() => {
    if (sel.length === 0) return <p className="muted small">{tx('Chọn một cảm biến ở cột «Dữ liệu đo».')}</p>
    const id = sel[0]; const s = latest(id); const st = s ? STATUS[s.status] : undefined; const a = al[id]; const dv = devOf(id); const dvs = dv ? DEV[dv.status] : undefined
    const bad = a?.state === 'ACTIVE' ? (a.level === 'RED' ? 'err' : 'warn') : st?.[0] === 'warn' ? 'warn' : st?.[0] === 'ok' ? 'ok' : ''
    const alarmText = a?.state === 'ACTIVE' ? tx('Vượt {a}', { a: a.levelLabel }) : null // chỉ báo khi đang vượt (ảnh căn chỉnh 04/12/2026)
    if (sel.length > 1) return <>
      <div className="dh-eyebrow">{tx('So sánh {a} cảm biến', { a: sel.length })}</div>
      <div className="dh-cmp">{sel.map(x => { const v = latest(x)
        return <div key={x} className="dh-cmp-card"><span className="muted small">{label(x)}</span>
          <span><b className="num">{v?.value == null ? '—' : num(v.value, v.unit)}</b>{v?.value != null && <span className="dh-unit">{v.unit}</span>}</span></div> })}</div>
    </>
    return <div className="dh-now2">
      <div className="dh-who">
        <h2>{label(id)}{primary?.pointName && primary.pointName !== primary.pointCode ? <span className="muted"> · {primary.pointName}</span> : null}</h2>
        <p className="muted small">{tx('Số đo mới nhất: {a}', { a: s?.measuredAt ? fmtT(s.measuredAt, tz) : tx('chưa có') })}{dvs ? ' · ' + tx(dvs[1]) : ''}</p>
      </div>
      <div className="dh-live">
        <span><strong className="num">{s?.value == null ? '—' : num(s.value, s.unit)}</strong>{s?.value != null && <small>{s.unit}</small>}</span>
        <span className={'dh-badge ' + bad}>{[st ? tx(st[1]) : null, alarmText].filter(Boolean).join(' · ')}</span>
      </div>
    </div>
  })()

  return (
    <div className="dh">
      {/* ---- hàng trên: 3 ô tách bạch */}
      <div className="dh-top3">
        <section className="card dh-box">
          <h3 className="dh-boxh">{tx('Chọn dự án')}</h3>
          {projects.length > 1 ? <select className="dh-project" value={project.projectId} onChange={e => setProject(e.target.value)} aria-label={tx('Dự án')}>
            {projects.map(x => <option key={x.projectId} value={x.projectId}>{alarmP.has(x.projectId) ? `⚠ (${alarmP.get(x.projectId)}) ` : ''}{x.code} · {x.name}</option>)}</select>
            : <b className="dh-projname">{project.code} · {project.name}</b>}
        </section>
        <section className="card dh-box dh-box-now">
          <h3 className="dh-boxh">{primary ? tx('Giá trị hiện tại · {a}', { a: typeName(primary) }) : tx('Giá trị hiện tại của cảm biến được chọn')}</h3>
          {nowBox}
        </section>
        <section className="card dh-box dh-box-report">
          <h3 className="dh-boxh">{tx('Lập báo cáo')}</h3>
          <button type="button" className="primary" onClick={() => go('du-lieu/bao-cao')}>{tx('Lập báo cáo')}</button>
        </section>
      </div>

      <div className="dh-work">
        {/* ---- cột trái: Dữ liệu đo */}
        <aside className="card dh-list">
          <h3 className="dh-title">{tx('Dữ liệu đo')}</h3>
          <input type="search" placeholder={tx('Tìm loại hoặc mã điểm đo…')} value={q} onChange={e => setQ(e.target.value)} aria-label={tx('Tìm loại hoặc mã điểm đo…')} />
          {list && list.length > 0 && <div className="chips dh-chips">{([['all', tx('Tất cả'), list.length], ['alarm', tx('Cảnh báo'), list.filter(m => isAlarm(m.measurementId)).length],
            ['lost', tx('Mất dữ liệu'), list.filter(m => isLost(m.measurementId)).length]] as const).map(([k, l, n]) =>
            <button key={k} type="button" className={'chip' + (chip === k ? ' on' : '')} onClick={() => setChip(k)}>{l} <b>{n}</b></button>)}</div>}
          {list && list.length > 0 && shown.length === 0 && chip !== 'all' && <p className="muted small">{chip === 'alarm' ? tx('Không có cảm biến nào đang vượt ngưỡng.') : tx('Không có cảm biến nào mất dữ liệu.')}</p>}
          {list?.length === 0 && <p className="muted">{tx('Dự án chưa có cảm biến.')}</p>}
          <div className="dh-items">{groups.filter(g => g.items.length > 0).map(g => {
            const isOpen = q.trim() !== '' || open.has(g.key)
            return <div key={g.key} className={'dh-group' + (isOpen ? '' : ' closed')}>
              <button type="button" className="dh-group-title" aria-expanded={isOpen} title={`${g.name} · ${g.unit}`}
                onClick={() => setOpen(o => { const n = new Set(o); if (n.has(g.key)) n.delete(g.key); else n.add(g.key); return n })}>
                <span className="chev">{isOpen ? '▾' : '▸'}</span><span className="grow dh-gname">{g.name} <span className="muted">· {g.unit}</span></span><span className="count">{g.total}</span>
              </button>
              {isOpen && <div className="dh-children">{g.items.map(m => {
                const s = latest(m.measurementId); const st = s ? STATUS[s.status] : undefined; const on = sel.includes(m.measurementId)
                const a = al[m.measurementId]
                return <div key={m.measurementId} className={'dh-sensor' + (on ? ' on' : '')} onClick={() => only(m.measurementId)} role="button" tabIndex={0}
                  onKeyDown={e => { if (e.key === 'Enter') only(m.measurementId) }} title={`${m.pointName ?? m.code} · ${ago(s?.measuredAt)}${st ? ' · ' + tx(st[1]) : ''}`}>
                  <input type="checkbox" checked={on} onClick={e => e.stopPropagation()} onChange={() => toggle(m.measurementId)} aria-label={tx('So sánh')} title={tx('Tích để so sánh cùng loại (tối đa {a})', { a: MAX_SERIES })} />
                  <span className={'dot ' + (a?.state === 'ACTIVE' ? (a.level === 'RED' ? 'err' : 'warn') : st?.[0] ?? '')} />
                  <span className="dh-name">{m.pointCode ?? m.code}</span>
                  <span className="dh-val num">{s?.value == null ? '—' : num(s.value, s.unit)}{s?.value != null && <small>{s.unit}</small>}</span>
                </div>
              })}</div>}
            </div>
          })}</div>
        </aside>

        {/* ---- giữa: thời gian + xuất dữ liệu + 3 thẻ */}
        <section className="card dh-panel">
          {sel.length === 0 ? <p className="muted">{tx('Chọn một cảm biến ở cột «Dữ liệu đo».')}</p> : <>
            <div className="dh-bar">
              <div className="seg" role="group" aria-label={tx('Thời gian')}>{PRESETS.map(([k, l]) => <button key={k} type="button" className={preset === k ? 'on' : ''} onClick={() => setPreset(k)}>{tx(l)}</button>)}
                <button type="button" className={preset === 'custom' ? 'on' : ''} onClick={() => setPreset('custom')}>{tx('Tùy chọn')}</button></div>
              {preset === 'custom' && <div className="dh-ctl">
                <input type="datetime-local" value={custom.from} onChange={e => setCustom(c => ({ ...c, from: e.target.value }))} aria-label={tx('Từ')} />
                <span>→</span>
                <input type="datetime-local" value={custom.to} onChange={e => setCustom(c => ({ ...c, to: e.target.value }))} aria-label={tx('Đến')} /></div>}
              <span className="grow" />
              <label className="inline small">{tx('Giá trị')}<select value={resPick} onChange={e => setResPick(e.target.value as 'AUTO' | SeriesRes)}>
                <option value="AUTO">{tx('Tự chọn ({a})', { a: tx(RES.find(r => r[0] === autoRes(range.to.getTime() - range.from.getTime()))![1]) })}</option>
                <option value="RAW">{tx('Từng lần đo')}</option><option value="HOUR">{tx('Trung bình giờ')}</option><option value="DAY">{tx('Trung bình ngày')}</option></select></label>
              <ExportButton {...args} all={allRaw} projectCode={project.code} disabled={!range.ok} onError={setError} />
            </div>
            <div className="dh-tabs" role="tablist">{VIEWS.map(([k, l]) => <button key={k} type="button" role="tab" aria-selected={shownView === k} className={shownView === k ? 'on' : ''}
              onClick={() => pickView(k)} disabled={k === 'xu-the' && sel.length > 1} title={k === 'xu-the' && sel.length > 1 ? tx('Phân tích từng cảm biến – bỏ bớt lựa chọn so sánh') : undefined}>{tx(l)}</button>)}</div>

            <ErrorBox error={error} />
            {!range.ok ? <p className="alert warn">{tx('Thời điểm "Từ" phải trước "Đến".')}</p> : <div className="dh-view">
              {(sel.length === 1 || shownView === 'bang') && <SummaryView key={'s' + JSON.stringify(args)} {...args} />}
              {shownView === 'bieu-do' && <>
                <div className="dh-charttools">
                  <DrawMore items={[
                    ...extraOptions.map(m => ({ id: m.measurementId, label: `${qtyName(m, primary)} (${m.canonicalUnit})`, on: extras.includes(m.measurementId) })),
                    ...(reservoir && !sel.includes(reservoir.measurementId) ? [{ id: '__ho__', label: `${tx('Mực nước hồ')} – ${reservoir.pointCode ?? reservoir.code} (${reservoir.canonicalUnit})`, on: showRes, group: tx('Tham chiếu') }] : []),
                  ]} note={sel.length > 1 ? tx('Đang so sánh {a} cảm biến – đại lượng thêm chỉ vẽ khi xem một cảm biến.', { a: sel.length }) : null}
                    onToggle={id => {
                      if (id === '__ho__') { setShowRes(v => { saveShowReservoir(!v); return !v }); return }
                      setExtras(e => e.includes(id) ? e.filter(x => x !== id) : [...e, id].slice(0, MAX_API - sel.length - 1))
                    }} />
                  {chartSetOpen && <ChartSettings value={chartSet} onChange={setChartSet} open={chartSetOpen} onOpenChange={setChartSetOpen} />}
                </div>
                <ChartView key={JSON.stringify(args) + extras.join(',') + (reservoir?.measurementId ?? '')} {...args} extras={extras} onSettings={() => setChartSetOpen(true)}
                  reservoir={showRes && reservoir && !sel.includes(reservoir.measurementId) ? reservoir.measurementId : null}
                  meta={id => { const m = full.find(x => x.measurementId === id); return m ? { name: qtyName(m, primary), code: m.pointCode ?? m.code } : { name: '', code: id } }}
                  settings={chartSet} fileName={`${project.code}-${sel.map(label).join('-')}`.slice(0, 80)} />
              </>}
              {shownView === 'bang' && <TableList key={JSON.stringify(args) + allRaw} {...args} all={allRaw} setAll={setAllRaw} admin={admin} />}
              {shownView === 'xu-the' && primary && <>
                <p className="alert info small">{tx('Các mô hình tính toán và dự báo sẽ được bổ sung vào mục Phân tích ở giai đoạn sau. Hiện có phân tích xu thế và bất thường như dưới đây.')}</p>
                <TrendTab project={project.projectId} m={primary.measurementId} code={primary.pointCode ?? primary.code} from={range.from} to={range.to} admin={false} />
                {admin && <p className="muted small">{tx('Kết luận các mục cần xem xét ở')} <a href="#/canh-bao/bat-thuong">{tx('Cảnh báo › Duyệt bất thường')}</a>.</p>}
              </>}
            </div>}
          </>}
        </section>

        {/* ---- cột phải: Trạng thái dự án */}
        <ProjectStatus ov={ov} al={al} />
      </div>
    </div>
  )
}

/** Cột phải – Trạng thái dự án (độc lập với cảm biến đang chọn). Mọi con số lấy từ hệ thống, không có số minh họa. */
function ProjectStatus({ ov, al }: { ov: OverviewData | null; al: Record<string, AlarmStateItem> }) {
  if (!ov) return <aside className="card dh-right"><h3 className="dh-title">{tx('Trạng thái dự án')}</h3><p className="muted small">{tx('Đang tải…')}</p></aside>
  const total = ov.sensors.length
  const n = (f: (s: OverviewData['sensors'][number]) => boolean) => ov.sensors.filter(f).length
  const ok = n(s => s.status === 'OK'), late = n(s => s.status === 'TRE'), none = total - ok - late
  const ids = new Set(ov.sensors.map(s => s.measurementId))
  const states = Object.values(al).filter(a => ids.has(a.measurementId))
  const cnt = (st: string) => states.filter(a => a.state === st).length
  const smp = ov.samples24h
  const short = smp ? Math.max(0, smp.expected - smp.received) : 0
  const missing = smp ? short + smp.quarantined : 0
  const row = (k: string, v: number | string, c?: string, t?: string) => <div className="dh-row" title={t}><span>{k}</span><b className={c}>{v}</b></div>
  return <aside className="card dh-right">
    <h3 className="dh-title">{tx('Trạng thái dự án')}</h3>
    <div className="dh-summary"><small>{tx('Điểm đo đang hoạt động')}</small><b className="num">{ok} / {total}</b>
      <div className="dh-progress"><span style={{ width: total ? `${Math.round(ok * 100 / total)}%` : '0%' }} /></div></div>
    <h4>{tx('Kết nối')}</h4>
    {row(tx('Đang truyền dữ liệu'), ok, 'ok-text', tx('Có số đo trong 3 chu kỳ đo gần nhất'))}
    {row(tx('Trễ / mất kết nối'), late, late ? 'warn-text' : 'muted', tx('Quá 3 chu kỳ đo chưa có số mới'))}
    {row(tx('Chưa có số liệu'), none, 'muted')}
    <h4>{tx('Cảnh báo')}</h4>
    {row(tx('Vượt ngưỡng'), cnt('ACTIVE'), cnt('ACTIVE') ? 'err-text' : 'muted')}
    {row(tx('Cần kiểm tra dữ liệu'), cnt('INSUFFICIENT_DATA'), cnt('INSUFFICIENT_DATA') ? 'warn-text' : 'muted', tx('Có ngưỡng nhưng chưa đủ số liệu hợp lệ / mới để kết luận'))}
    {row(tx('Bình thường'), cnt('NORMAL'), 'ok-text')}
    {row(tx('Chưa đặt ngưỡng'), cnt('NOT_CONFIGURED'), 'muted')}
    <h4>{tx('Dữ liệu trong 24 giờ')}</h4>
    {smp ? <>
      {row(tx('Mẫu nhận được'), smp.received.toLocaleString(), undefined, tx('Theo lịch đo: {a} mẫu', { a: smp.expected.toLocaleString() }))}
      {row(tx('Mẫu hợp lệ'), smp.accepted.toLocaleString(), 'ok-text')}
      {row(tx('Mẫu thiếu / bị loại'), missing.toLocaleString(), missing ? 'warn-text' : 'muted',
        tx('Thiếu so với lịch đo {a} · bị loại (cách ly) {b}', { a: short.toLocaleString(), b: smp.quarantined.toLocaleString() }))}
    </> : <p className="muted small">—</p>}
  </aside>
}

interface ViewArgs { project: string; ids: string[]; from: string; to: string; res: SeriesRes; tz: string }

/**
 * GD-5 (hồ sơ giao diện v3 – 3.2, 37–47): nút «Xuất dữ liệu» mở ngăn Xuất – Excel (mỗi cảm biến một trang) hoặc CSV (dấu chấm thập phân, cho phần mềm khác).
 * Giá trị kỹ thuật bắt buộc; tùy chọn số đọc gốc, cột chất lượng, gồm số bị loại (mặc định tắt); chọn múi giờ (ghi rõ ở trang đầu tệp). Máy chủ ghi nhật ký người xuất.
 * Ảnh biểu đồ (PNG): dùng nút ảnh ở góc biểu đồ.
 */
function ExportButton({ project, ids, from, to, res, tz, projectCode, disabled, onError }: ViewArgs & { all: boolean; projectCode: string; disabled: boolean; onError: (e: unknown) => void }) {
  const [open, setOpen] = useState(false)
  const [fmt, setFmt] = useState<'xlsx' | 'csv'>('xlsx')
  const [raw, setRaw] = useState(true), [quality, setQuality] = useState(true), [rejected, setRejected] = useState(false)
  const [zone, setZone] = useState(tz)
  const [busy, setBusy] = useState(false)
  const run = async () => {
    setBusy(true)
    try {
      const q = new URLSearchParams({ ids: ids.join(','), from, to, res, format: fmt, raw: String(raw), quality: String(quality), rejected: String(rejected), tz: zone })
      const r = await fetch(`/api/v1/projects/${project}/data/export?${q}`, { credentials: 'same-origin' })
      if (!r.ok) throw new Error((await r.json().catch(() => null))?.detail ?? `HTTP ${r.status}`)
      const url = URL.createObjectURL(await r.blob())
      const el = document.createElement('a'); el.href = url; el.download = `${projectCode}_${from.slice(0, 10)}_${to.slice(0, 10)}.${fmt}`; el.click()
      setTimeout(() => URL.revokeObjectURL(url), 5000)
      setOpen(false)
    } catch (e) { onError(e) } finally { setBusy(false) }
  }
  return <>
    <button type="button" className="dh-export" disabled={disabled} onClick={() => setOpen(true)}><Icon name="Download" />{tx('Xuất dữ liệu')}</button>
    {open && <Modal title={tx('Xuất dữ liệu')} onClose={() => setOpen(false)} footer={<>
      <span className="foot-note">{tx('{a} cảm biến · {b}', { a: ids.length, b: `${from.slice(0, 16).replace('T', ' ')} – ${to.slice(0, 16).replace('T', ' ')}` })}</span>
      <div className="actions"><button type="button" onClick={() => setOpen(false)}>{tx('Hủy')}</button>
        <button type="button" className="primary" disabled={busy || ids.length === 0} onClick={() => void run()}><Icon name="Download" />{busy ? tx('Đang xuất…') : tx('Tải xuống')}</button></div></>}>
      <fieldset><legend>{tx('Định dạng')}</legend>
        <label className="check"><input type="radio" name="xfmt" checked={fmt === 'xlsx'} onChange={() => setFmt('xlsx')} /> {tx('Excel (.xlsx) – mỗi cảm biến một trang')}</label>
        <label className="check"><input type="radio" name="xfmt" checked={fmt === 'csv'} onChange={() => setFmt('csv')} /> {tx('CSV – dấu chấm thập phân, cho phần mềm khác')}</label>
        <p className="muted small">{tx('Ảnh biểu đồ (PNG): dùng nút ảnh ở góc phải biểu đồ.')}</p></fieldset>
      <fieldset><legend>{tx('Nội dung')}</legend>
        <label className="check"><input type="checkbox" checked disabled /> {tx('Giá trị kỹ thuật')}</label>
        <label className="check"><input type="checkbox" checked={raw} onChange={e => setRaw(e.target.checked)} /> {tx('Số đọc gốc (Hz, °C)')}</label>
        <label className="check"><input type="checkbox" checked={quality} onChange={e => setQuality(e.target.checked)} /> {tx('Cột chất lượng')}</label>
        <label className="check"><input type="checkbox" checked={rejected} onChange={e => setRejected(e.target.checked)} /> {tx('Gồm số liệu bị loại')}</label></fieldset>
      <label>{tx('Múi giờ')}<TimezoneSelect value={zone} required onChange={setZone} /></label>
    </Modal>}
  </>
}

// ======================================================================= Tóm tắt
function SummaryView({ project, ids, from, to, tz }: ViewArgs) {
  const [rows, setRows] = useState<SeriesSummary[] | null>(null)
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { api.dataSummary(project, ids, from, to).then(setRows, setError) }, []) // eslint-disable-line react-hooks/exhaustive-deps
  if (error) return <ErrorBox error={error} />
  if (!rows) return <p className="muted">{tx('Đang tải…')}</p>
  // nhiều cảm biến (so sánh ≤ 10): một bảng gọn, mỗi cảm biến một dòng – không đẩy biểu đồ xuống cuối trang
  if (rows.length > 1) return <div className="scroll"><table className="grid small dh-sumtable">
    <thead><tr><th>{tx('Điểm đo')}</th><th className="right">{tx('Nhỏ nhất')}</th><th className="right">{tx('Lớn nhất')}</th><th className="right">{tx('Trung bình')}</th>
      <th className="right">{tx('Biên độ')}</th><th className="right">{tx('Mẫu hợp lệ')}</th><th>{tx('Đơn vị')}</th></tr></thead>
    <tbody>{rows.map(s => <tr key={s.measurementId}><td><b>{s.label}</b></td>
      {s.n === 0 ? <td colSpan={6} className="muted">{tx('Không có số đo hợp lệ trong khoảng này.')}</td> : <>
        <td className="mono right">{num(s.min, s.unit)}</td><td className="mono right">{num(s.max, s.unit)}</td><td className="mono right">{num(s.avg, s.unit)}</td>
        <td className="mono right">{s.min != null && s.max != null ? num(s.max - s.min, s.unit) : '—'}</td>
        <td className={'mono right' + (s.bad > 0 ? ' warn-text' : '')}>{(s.n - s.bad).toLocaleString()} / {s.n.toLocaleString()}</td><td className="muted">{s.unit}</td></>}</tr>)}</tbody>
  </table></div>
  return <>
    {rows.map(s => <div key={s.measurementId} className="dh-sum">
      {rows.length > 1 && <div className="dh-sum-head small"><b>{s.label}</b>{s.engineering && <span className="muted"> · {tx('đã quy đổi')}</span>}</div>}
      {s.n === 0 ? <p className="muted">{tx('Không có số đo hợp lệ trong khoảng này.')}</p> : <div className="kpis">
        <div className="kpi"><span>{tx('Nhỏ nhất')}</span><b className="num">{num(s.min, s.unit)}</b><i>{s.unit}</i></div>
        <div className="kpi"><span>{tx('Lớn nhất')}</span><b className="num">{num(s.max, s.unit)}</b><i>{s.unit}</i></div>
        <div className="kpi"><span>{tx('Trung bình')}</span><b className="num">{num(s.avg, s.unit)}</b><i>{s.unit}</i></div>
        <div className="kpi"><span>{tx('Biên độ')}</span><b className="num">{s.min != null && s.max != null ? num(s.max - s.min, s.unit) : '—'}</b><i>{s.unit}</i></div>
        <div className="kpi"><span>{tx('Mẫu hợp lệ')}</span><b className="num">{(s.n - s.bad).toLocaleString()} / {s.n.toLocaleString()}</b>
          <i>{s.bad > 0 ? <span className="warn-text">{tx('{a} không hợp lệ', { a: s.bad })}</span> : tx('đến {a}', { a: fmtT(s.lastAt, tz, 'HOUR') })}</i></div>
      </div>}
    </div>)}
  </>
}

/**
 * Khoảng thiếu số liệu ("khoảng thiếu phải ngắt nét"): hai mốc liền nhau cách quá 1,5 lần khoảng cách thường gặp (trung vị)
 * → ngắt đường + tô nền. Không suy ra lịch đo từ cấu hình – chỉ từ chính chuỗi số đang vẽ.
 */
function gapsOf(ts: string[]): DSeries['gaps'] {
  if (ts.length < 3) return []
  const ms = ts.map(t => new Date(t).getTime())
  const d = ms.slice(1).map((x, i) => x - ms[i]).sort((a, b) => a - b)
  const step = d[Math.floor(d.length / 2)]
  if (!(step > 0)) return []
  const out: DSeries['gaps'] = []
  for (let i = 1; i < ms.length; i++) if (ms[i] - ms[i - 1] > 1.5 * step) out.push({ from: ts[i - 1], to: ts[i] })
  return out
}

// ======================================================================= Biểu đồ
function ChartView({ project, ids, from, to, res, tz, extras, reservoir, meta, settings, fileName, onSettings }: ViewArgs & {
  extras: string[]; reservoir: string | null; meta: (id: string) => { name: string; code: string }; settings: DSettings; fileName: string; onSettings?: () => void }) {
  const [page, setPage] = useState<SeriesPage | null>(null)
  const [error, setError] = useState<unknown>(null)
  const all = [...ids, ...extras, ...(reservoir ? [reservoir] : [])].slice(0, MAX_API)
  useEffect(() => { api.dataSeries(project, all, from, to, res, null, CHART_POINTS).then(setPage, setError) }, []) // eslint-disable-line react-hooks/exhaustive-deps
  if (error) return <ErrorBox error={error} />
  if (!page) return <div className="chart dh-chart dh-loading"><span className="muted">{tx('Đang tải…')}</span></div>
  const asc = [...page.rows].reverse()
  const series: DSeries[] = page.columns.map((c, i) => {
    const role: DSeries['role'] = c.measurementId === reservoir ? 'reservoir' : extras.includes(c.measurementId) ? 'extra' : 'main'
    const points = asc.filter(r => r.cells[i] != null).map(r => { const x = r.cells[i]!; return { t: r.t, v: x.avg, q: x.quality ?? (x.n === 0 ? 'INVALID' : 'VALID') } })
    const m = meta(c.measurementId)
    const base = role === 'extra' ? `${m.code} – ${m.name}` : role === 'reservoir' ? `${tx('Mực nước hồ')} (${m.code})` : c.label
    return { key: c.measurementId, role, unit: c.unit, axisName: m.name || tx('Giá trị'), label: res === 'RAW' ? base : `${base} (${tx('TB')})`, points, gaps: gapsOf(points.map(p => p.t)) }
  })
  if (series.filter(s => s.role === 'main').every(s => s.points.length === 0)) return <p className="muted">{tx('Không có số đo trong khoảng này.')}</p>
  return <>
    <Suspense fallback={<div className="chart dh-chart" />}><DataChart series={series} tz={tz} settings={settings} fileName={fileName} onSettings={onSettings} /></Suspense>
    {page.nextBefore && <p className="muted small">{tx('Đang vẽ {a} mốc gần nhất. Chọn xem theo Giờ/Ngày/Tuần để thấy trọn khoảng.', { a: page.rows.length })}</p>}
    {res !== 'RAW' && <p className="muted small">{tx('Đường vẽ là giá trị trung bình mỗi khoảng; nhỏ nhất/lớn nhất xem ở Bảng.')}</p>}
  </>
}

// ======================================================================= Bảng – mới nhất ở trên, cuộn tự tải tiếp
function TableList({ project, ids, from, to, res, tz, all, setAll, admin }: ViewArgs & { all: boolean; setAll: (v: boolean) => void; admin: boolean }) {
  const [cols, setCols] = useState<SeriesColumn[]>([])
  const [onlyIssues, setOnlyIssues] = useState(false) // 3.2: «chỉ dòng có vấn đề»
  const [rv, setRv] = useState<{ t: string; i: number } | null>(null) // 3.2: ô đang xem xét
  const [rows, setRows] = useState<SeriesPage['rows']>([])
  const [next, setNext] = useState<string | null | undefined>(undefined) // undefined = chưa tải trang đầu; null = hết
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const box = useRef<HTMLDivElement>(null)
  const end = useRef<HTMLDivElement>(null)

  // Khóa bằng ref (không bằng state): lần tải đầu và ô "cuộn tới cuối" gọi gần như cùng lúc → trước 27/11/2026 bảng hiện mỗi mốc hai dòng.
  const inFlight = useRef(false)
  const more = useCallback(async () => {
    if (inFlight.current || next === null) return
    inFlight.current = true; setBusy(true)
    try {
      const p = await api.dataSeries(project, ids, from, to, res, next ?? null, PAGE, all)
      setCols(p.columns); setRows(r => { const seen = new Set(r.map(x => x.t)); return [...r, ...p.rows.filter(x => !seen.has(x.t))] }); setNext(p.nextBefore)
    } catch (e) { setError(e) } finally { inFlight.current = false; setBusy(false) }
  }, [next, project, ids, from, to, res, all])
  useEffect(() => { void more() }, []) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => {
    const el = end.current; if (!el || !box.current) return
    const o = new IntersectionObserver(es => { if (es.some(x => x.isIntersecting)) void more() }, { root: box.current, rootMargin: '200px' })
    o.observe(el); return () => o.disconnect()
  }, [more])

  const mark = cols.find(c => c.atMarkSeconds)?.atMarkSeconds
  const raw = res === 'RAW'
  const shown = onlyIssues ? rows.filter(r => coVanDe(r.cells)) : rows
  // sau khi lưu: đọc lại đúng dòng đó từ máy chủ (chất lượng sau xem xét do máy chủ tính)
  const refreshRow = async (t: string) => {
    try {
      const p = await api.dataSeries(project, ids, from, to, res, new Date(new Date(t).getTime() + 1).toISOString(), 1, all)
      const fresh = p.rows.find(x => x.t === t)
      if (fresh) setRows(rs => rs.map(r => r.t === t ? fresh : r))
    } catch (e) { setError(e) }
  }
  const rvCell = rv ? rows.find(r => r.t === rv.t)?.cells[rv.i] ?? null : null
  return <>
    <div className="toolbar"><span className="muted small grow">{tx('Mới nhất ở trên – cuộn xuống để xem tiếp. Đã tải {a} dòng.', { a: rows.length })}
      {mark ? ' ' + tx('Giá trị tại mốc: mỗi mốc {a} một số đo gần mốc nhất.', { a: cycleText(mark) }) : ''}</span>
      {raw && (mark || all) && <label className="inline" style={{ margin: 0 }}><input type="checkbox" checked={all} onChange={e => setAll(e.target.checked)} /> {tx('Hiện cả số đo gốc')}</label>}
      {raw && <label className="inline" style={{ margin: 0 }}><input type="checkbox" checked={onlyIssues} onChange={e => setOnlyIssues(e.target.checked)} /> {tx('Chỉ dòng có vấn đề')}</label>}</div>
    {rv && rvCell && <ReviewDialog project={project} col={cols[rv.i]} t={rv.t} tz={tz} cell={rvCell} onClose={() => setRv(null)}
      onDone={() => { const t = rv.t; setRv(null); void refreshRow(t) }} />}
    <ErrorBox error={error} />
    <div className="scroll table-scroll dh-table" ref={box}>
      <table className="grid small sticky-head">
        <thead>
          {cols.length > 1 && <tr><th />{cols.map(c => <th key={c.measurementId} colSpan={raw ? 4 : 5} className="ta-c dh-colgroup">{c.label}</th>)}</tr>}
          <tr><th>{raw ? tx('Thời gian') : tx('Khoảng')} {tzNhan(tz)}</th>{cols.map(c => raw
            ? <Frag key={c.measurementId}><th className="right">{tx('Giá trị ({a})', { a: c.unit })}</th><th className="right">{tx('Số đo Hz')}</th><th className="right">{tx('Nhiệt độ (°C)')}</th><th>{tx('Ghi chú')}</th></Frag>
            : <Frag key={c.measurementId}><th className="right">{tx('TB ({a})', { a: c.unit })}</th><th className="right">{tx('Nhỏ nhất')}</th><th className="right">{tx('Lớn nhất')}</th><th className="right">{tx('Số mẫu')}</th><th>{tx('Ghi chú')}</th></Frag>)}</tr>
        </thead>
        <tbody>{shown.map(r => <tr key={r.t} className={r.cells.some(c => c?.quality === 'REJECTED') ? 'row-rejected' : undefined}>
          <td className="mono nowrap">{fmtT(r.t, tz, res)}</td>
          {r.cells.map((x, i) => raw
            ? <Frag key={i}><td className="mono right">{x ? num(x.avg, cols[i]?.unit) : ''}</td><td className="mono right">{num(inputOf(x, isHz), 'Hz')}</td><td className="mono right">{num(inputOf(x, isTemp), '°C')}</td>
                <td className="nowrap">{noteOf(x) && <span className={'tag ' + (x?.quality === 'SUSPECT' ? 'warn' : 'off')}>{noteOf(x)}</span>}
                  {x?.review && x.review !== 'REJECTED' && <span className={'tag ' + (x.review === 'ACCEPTED' ? 'ok' : '')} title={x.reviewNote ?? ''}>{tx(REVIEW[x.review] ?? REVIEW.NOTE)}</span>}
                  {x?.reviewNote && <span className="muted small" title={x.reviewNote}> {x.reviewNote.length > 40 ? x.reviewNote.slice(0, 40) + '…' : x.reviewNote}</span>}
                  {admin && x && x.avg != null && <button className="small link" title={tx('Xem xét số đo này')} onClick={() => setRv({ t: r.t, i })}><Icon name="ClipboardPenLine" size={14} /></button>}</td></Frag>
            : <Frag key={i}><td className="mono right">{x ? num(x.avg, cols[i]?.unit) : ''}</td><td className="mono right">{x ? num(x.min, cols[i]?.unit) : ''}</td><td className="mono right">{x ? num(x.max, cols[i]?.unit) : ''}</td>
                <td className="mono right">{x ? x.n : ''}</td><td>{x && x.bad > 0 && <span className="tag warn">{tx('{a} không hợp lệ', { a: x.bad })}</span>}</td></Frag>)}
        </tr>)}</tbody>
      </table>
      <div ref={end} className="muted small ta-c">{busy ? tx('Đang tải…') : next === null ? (rows.length === 0 ? tx('Không có số đo trong khoảng này.') : tx('Hết dữ liệu trong khoảng.')) : ''}</div>
    </div>
  </>
}

function Frag({ children }: { children: React.ReactNode }) { return <>{children}</> }

/** GD-5 (3.2) «Xem xét từng số»: Chấp nhận / Loại (bắt buộc lý do) / Ghi chú. Số gốc giữ nguyên; mọi thay đổi ghi nhật ký. */
function ReviewDialog({ project, col, t, tz, cell, onClose, onDone }: { project: string; col: SeriesColumn; t: string; tz: string; cell: SeriesCell
  onClose: () => void; onDone: () => void }) {
  const [d, setD] = useState<QuyetDinh>((cell.review as QuyetDinh) ?? (cell.quality === 'SUSPECT' ? 'ACCEPTED' : 'NOTE'))
  const [note, setNote] = useState(cell.reviewNote ?? '')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const problem = kiemTraXemXet(d, note)
  const save = async () => {
    setBusy(true); setError(null)
    try { await api.reviewReading(project, { measurementId: col.measurementId, measuredAt: t, decision: d, note: note.trim() || null }); notify(tx('Đã lưu xem xét – số gốc giữ nguyên.')); onDone() }
    catch (e) { setError(e) } finally { setBusy(false) }
  }
  const clear = async () => {
    setBusy(true); setError(null)
    try { await api.clearReadingReview(project, col.measurementId, t); notify(tx('Đã bỏ quyết định xem xét.')); onDone() }
    catch (e) { setError(e) } finally { setBusy(false) }
  }
  return <Modal title={tx('Xem xét số đo – {a}', { a: col.label })} onClose={onClose} footer={<>
    <span className="foot-note">{problem && <span className="err-text">{problem}</span>}</span>
    <div className="actions">{cell.review && <button type="button" disabled={busy} onClick={() => void clear()}>{tx('Bỏ quyết định')}</button>}
      <button type="button" onClick={onClose}>{tx('Hủy')}</button>
      <button type="button" className="primary" disabled={busy || !!problem} onClick={() => void save()}><Icon name="Save" />{tx('Lưu')}</button></div></>}>
    <div className="modal-form">
      <p><span className="mono">{fmtT(t, tz)}</span> · <b className="mono">{num(cell.avg, col.unit)}</b> {col.unit} · {tx(QUALITY[cell.quality ?? 'VALID'] ?? QUALITY.OTHER)}</p>
      <div className="seg">{(['ACCEPTED', 'REJECTED', 'NOTE'] as const).map(k => <label key={k} className="check"><input type="radio" name="rv" checked={d === k} onChange={() => setD(k)} />
        {' '}{k === 'ACCEPTED' ? tx('Chấp nhận') : k === 'REJECTED' ? tx('Loại') : tx('Chỉ ghi chú')}</label>)}</div>
      <p className="muted small">{d === 'REJECTED' ? tx('Số bị loại không vẽ, không vào thống kê và mặc định không xuất; số gốc vẫn lưu nguyên.')
        : d === 'ACCEPTED' ? tx('Số nghi vấn được chấp nhận sẽ tính như số hợp lệ.') : tx('Chỉ lưu ghi chú, không đổi chất lượng.')}</p>
      <label>{d === 'REJECTED' ? tx('Lý do (bắt buộc)') : tx('Ghi chú')}<textarea rows={3} maxLength={1000} value={note} onChange={e => setNote(e.target.value)} /></label>
      <ErrorBox error={error} />
    </div>
  </Modal>
}
