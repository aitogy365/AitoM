import { lazy, Suspense, useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { api, type AlarmRule, type AlarmStateItem, type DataMeasurement, type Me, type OverviewData, type Project, type SeriesPage, type SeriesRes,
  type SeriesSummary } from '../api'
import { useSharedProject, readNav, navPush, navReplace, routeOf, currentRoute, type NavParams } from '../nav'
import type { DSeries } from '../DataChart'
import { ChartSettings, loadSettings, type DSettings } from '../DataChartSettings'
import { DrawMore } from './DataDrawMore'
import { msg, tx, txLang, type MsgRef } from '../lang/tx'
import { ErrorBox } from '../ui'
import { TrendTab } from './Analysis'
import { PageActions } from '../khungui'
import { ReportsPage } from './Reports'
import { soDo } from '../so'
import { Icon } from '../icons'
import { notify } from '../actions'
import { useLive } from '../live'
import {
  KHOANG_GIO, chonCamBien, xemRieng, chuThichBieuDo, docKhoang, docKhoangNav, duongNguong, ghiDienSanBaoCao, docDienSanBaoCao, giaTriMacDinh, khoangMat, khopTim, kiemTraKhoang,
  luuKhoang, mauHopLe, TOI_DA_CHUOI, type DuongNguong, type Khoang,
} from '../dulieu'
import { bangTra, khoaBieuDo } from '../dulieu-hieunang'
import { DataTable, RangeInputs } from './DataTable'
import { ExportPanel } from './DataExport'

const DataChart = lazy(() => import('../DataChart').then(m => ({ default: m.DataChart })))
const SEL_KEY = 'aito.du-lieu.chon'
/** GL-HN: danh sách phép đo + quy tắc cảnh báo tải lại tối đa 5 phút một lần (mỗi lần có số mới chỉ tải tổng quan, trạng thái cảnh báo, biểu đồ). */
const HEAVY_MS = 5 * 60_000
/** Hồ sơ giao diện v3 – 3.1 (mục 27): tối đa 6 chuỗi – chuỗi thứ 7 bị chặn kèm lời nhắc. Máy chủ nhận ≤ 12 chuỗi mỗi lần (+ đại lượng vẽ thêm). */
const MAX_API = 12
const MAX_EXTRA = 2
const CHART_POINTS = 10000
/** Đại lượng "Mực nước hồ" / "Lượng mưa" theo bảng thuật ngữ – vẽ thêm trên trục phải (3.1 – 43). */
const RESERVOIR_TERM = 'RESERVOIR_WATER_LEVEL'
const RAIN_TERM = 'RAINFALL'
const PRESETS: [Exclude<Khoang, 'custom'>, MsgRef][] = [['24h', msg('24 giờ')], ['7d', msg('7 ngày')], ['30d', msg('30 ngày')], ['1y', msg('1 năm')]]
type View = 'bieu-do' | 'bang' | 'xu-the' | 'bao-cao'
const VIEWS: [View, MsgRef][] = [['bieu-do', msg('Biểu đồ')], ['bang', msg('Bảng số liệu')], ['xu-the', msg('Phân tích')], ['bao-cao', msg('Báo cáo')]]
/** Tên loại cảm biến theo thứ nguyên của đại lượng; chưa có tên → mã đại lượng. */
const DIM: Record<string, MsgRef> = {
  PRESSURE: msg('Áp lực'), TEMPERATURE: msg('Nhiệt độ'), STRAIN: msg('Biến dạng'), DISPLACEMENT: msg('Chuyển vị'), LENGTH: msg('Chuyển vị'), FORCE: msg('Lực'),
  ANGLE: msg('Nghiêng'), WATER_LEVEL: msg('Mực nước'), FREQUENCY: msg('Tần số'), CURRENT: msg('Dòng điện'), VOLTAGE: msg('Điện áp'), FLOW: msg('Lưu lượng'),
}
/** Thứ nguyên chuẩn hóa: CSDL lưu chữ thường; mực nước (m) cũng là «length» nên tách riêng theo mã đại lượng. */
const dimOf = (m: DataMeasurement) => m.quantityCode === 'WATER_LEVEL_M' ? 'WATER_LEVEL' : (m.dimension ?? '').toUpperCase()
const dimName = (m: DataMeasurement) => DIM[dimOf(m)] ? tx(DIM[dimOf(m)]) : m.quantityCode
/** Tên loại: đại lượng theo bảng thuật ngữ đã duyệt khi cảm biến đã có; chưa có → theo thứ nguyên. */
const typeName = (m: DataMeasurement) => m.quantityTermVi ? (txLang() === 'en' ? m.quantityTermEn ?? m.quantityTermVi : m.quantityTermVi) : dimName(m)
/** Tên một chuỗi khi hiện cạnh chuỗi chính của CÙNG điểm đo: số đọc đầu vào hoặc khác thứ nguyên → gọi theo thứ nguyên của chính nó. */
const qtyName = (m: DataMeasurement, main?: DataMeasurement) => m.role === 'INPUT' || (main && dimOf(m) !== dimOf(main)) ? dimName(m) : typeName(m)
const AUX_DIM = new Set(['TEMPERATURE', 'FREQUENCY', 'CURRENT', 'VOLTAGE'])
const groupName = (m: DataMeasurement) => AUX_DIM.has(dimOf(m)) && m.quantityTermVi ? `${dimName(m)} – ${typeName(m)}` : typeName(m)
const groupKey = (m: DataMeasurement) => m.quantityTerm ? `${m.quantityTerm}|${m.canonicalUnit}` : m.quantityCode
const asView = (v: string | null | undefined): View => VIEWS.some(([k]) => k === v) ? v as View : 'bieu-do'
/** Tham số `khoang` trên đường dẫn (vd. Bản đồ › Xem dữ liệu → '30d'). */
const navKhoang = () => docKhoangNav(new URLSearchParams(currentRoute().split('?')[1] ?? '').get('khoang'))

/**
 * Màn hình Dữ liệu – hồ sơ giao diện v3 (3.1 Biểu đồ, 3.2 Bảng số liệu; trang 24–31):
 *  - Đầu trang: hai nút phải «Xuất dữ liệu» (download) và «Lập báo cáo» (file-pen-line, nút chính – điền sẵn cảm biến + khoảng sang thẻ Báo cáo).
 *  - Bốn thẻ Biểu đồ · Bảng số liệu · Phân tích · Báo cáo (giữ cảm biến đang chọn). Bỏ hàng 3 ô trên và cột phải «Trạng thái dự án» (04/12/2026).
 *  - Biểu đồ: trái danh sách cảm biến (tìm mã/loại, chip Tất cả · Cảnh báo · Mất dữ liệu, nhóm theo đại lượng + đơn vị), phải thanh thời gian,
 *    5 ô thống kê và biểu đồ (ngưỡng nét đứt, số nghi vấn vòng cam, khoảng mất để trống, chú thích dưới biểu đồ).
 */
export function DataHub({ me, tab, go }: { me: Me; tab?: string; go: (r: string) => void }) {
  void go
  const admin = me.role === 'AITOGY_ADMIN'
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

  if (projects?.length === 0) return <section className="card"><p className="muted">{tx('Chưa có dự án')}</p></section>
  // đường dẫn cũ #/du-lieu/bao-cao, #/du-lieu/phan-tich → mở đúng thẻ
  const initial: View = tab === 'bao-cao' ? 'bao-cao' : tab === 'phan-tich' ? 'xu-the' : asView(nav?.v)
  return (
    <>
      <ErrorBox error={error} />
      {p && <Workspace key={p.projectId} project={p} me={me} admin={admin} initial={initial} want={!nav?.p || nav.p === p.projectId ? nav : null} />}
    </>
  )
}

function Workspace({ project, me, admin, initial, want }: { project: Project; me: Me; admin: boolean; initial: View; want: NavParams | null }) {
  const wantRef = useRef(want) // chỉ áp dụng lần tải đầu
  const tz = project.timezone
  const [list, setList] = useState<DataMeasurement[] | null>(null)
  const [full, setFull] = useState<DataMeasurement[]>([]) // cả số đọc đầu vào (Hz, nhiệt độ) – để chọn «Vẽ thêm đại lượng»
  const [ov, setOv] = useState<OverviewData | null>(null)
  const [al, setAl] = useState<Record<string, AlarmStateItem>>({})
  const [rules, setRules] = useState<AlarmRule[]>([])
  const [sel, setSel] = useState<string[]>([])
  const [extras, setExtras] = useState<string[]>([])
  const [q, setQ] = useState('')
  // khoảng thời gian: tham số nav `khoang` → khoảng đã nhớ của người dùng → 30 ngày (3.1 – 37…41)
  const [khoang, setKhoang] = useState(() => { const n = navKhoang(); return n ? { preset: n as Khoang } : docKhoang(me.accountId) })
  const preset = khoang.preset
  useEffect(() => { luuKhoang(me.accountId, khoang) }, [khoang, me.accountId])
  const [resPick, setResPick] = useState<SeriesRes>(() => giaTriMacDinh(preset))
  const [view, setView] = useState<View>(initial)
  const [chartSet, setChartSet] = useState<DSettings>(() => loadSettings())
  const [chartSetOpen, setChartSetOpen] = useState(false)
  const [zoom, setZoom] = useState(false)
  const [exportOpen, setExportOpen] = useState(false)
  const [tableId, setTableId] = useState<string | null>(null)
  const pngRef = useRef<(() => string) | null>(null)
  const [pngReady, setPngReady] = useState(false)
  const onPng = useCallback((f: (() => string) | null) => { pngRef.current = f; setPngReady(!!f) }, [])
  const [tick, setTick] = useState(0) // tự cập nhật: khoảng "đến bây giờ" trượt theo
  const [autoOk, setAutoOk] = useState(true)
  const [error, setError] = useState<unknown>(null)
  const first = useRef(true)
  const listRef = useRef<DataMeasurement[] | null>(null)
  const selRef = useRef(sel); selRef.current = sel
  const viewRef = useRef(view); viewRef.current = view
  /** Ghi màn hình đang xem lên đường dẫn: push = thêm bước lịch sử (đổi thẻ), không thì thay bước hiện tại. */
  const sync = (s: string[], v: View, push: boolean) => {
    const r = routeOf('du-lieu', { p: project.projectId, m: s.join(','), v: v === 'bieu-do' ? null : v })
    if (push) navPush(r); else navReplace(r)
  }

  // GL-HN (20/12/2026): danh sách phép đo + quy tắc cảnh báo (nặng, ít đổi) chỉ tải lại khi đổi dự án hoặc sau HEAVY_MS; mỗi lần có số mới chỉ tải phần nhẹ
  const heavyAt = useRef({ p: '', t: 0 })
  useEffect(() => {
    const heavy = heavyAt.current.p !== project.projectId || Date.now() - heavyAt.current.t > HEAVY_MS || !listRef.current
    Promise.all([heavy ? api.dataMeasurements(project.projectId) : Promise.resolve(null), api.overview(project.projectId).catch(() => null),
      api.alarmStates(project.projectId).catch(() => [] as AlarmStateItem[]),
      heavy ? api.alarmRules(project.projectId).catch(() => [] as AlarmRule[]) : Promise.resolve(null)])
      .then(([l0, o, a, r]) => {
        if (l0) {
          heavyAt.current = { p: project.projectId, t: Date.now() }
          const l1 = l0.filter(m => m.role !== 'INPUT') // theo cảm biến: số đọc thô đầu vào của công thức ẩn phía sau
          setList(l1); setFull(l0); listRef.current = l1
        }
        if (r) setRules(r)
        setOv(o); setAl(Object.fromEntries(a.map(x => [x.measurementId, x])))
        const l = listRef.current ?? []
        const lIds = new Set(l.map(m => m.measurementId)) // QM-06: tra bằng Set thay vì l.some cho từng id
        let saved: string[] = []
        try { saved = JSON.parse(localStorage.getItem(SEL_KEY) ?? '[]') as string[] } catch { /* bỏ qua */ }
        if (!first.current) return // tự cập nhật: giữ nguyên lựa chọn
        first.current = false
        const w = wantRef.current; wantRef.current = null
        const wantM = (w?.m ?? '').split(',').filter(id => lIds.has(id)).slice(0, TOI_DA_CHUOI)
        if (wantM.length) saved = wantM
        else if (w?.pt) { const ofPoint = l.filter(m => m.pointId === w.pt).slice(0, TOI_DA_CHUOI).map(m => m.measurementId); if (ofPoint.length) saved = ofPoint }
        // GL-DT: mở trang = XEM RIÊNG một cảm biến (cảm biến đã xem lần trước, hoặc cảm biến đầu tiên có số) – không khôi phục lựa chọn so sánh nhiều cảm biến;
        // đường dẫn ghi rõ nhiều cảm biến (bấm Back / liên kết so sánh) thì giữ nguyên
        const first0 = wantM.length ? null : saved.find(id => lIds.has(id)) ?? l.find(m => m.acceptedSamples > 0)?.measurementId
        const s = wantM.length ? wantM : first0 ? xemRieng(l, first0) : []
        setSel(s)
        sync(s, viewRef.current, false)
      }, setError)
  }, [project.projectId, tick]) // eslint-disable-line react-hooks/exhaustive-deps
  // Back / Forward: đường dẫn đổi → hiện lại đúng cảm biến + thẻ của bước đó
  useEffect(() => {
    const on = () => {
      const n = readNav('du-lieu')
      if (n?.p && n.p !== project.projectId) return
      const ids = (n?.m ?? '').split(',').filter(id => listRef.current?.some(m => m.measurementId === id))
      if (!ids.length) { sync(selRef.current, viewRef.current, false); return }
      setSel(cur => cur.join(',') === ids.join(',') ? cur : ids)
      setView(asView(n?.v))
    }
    window.addEventListener('hashchange', on)
    return () => window.removeEventListener('hashchange', on)
  }, [project.projectId]) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { try { localStorage.setItem(SEL_KEY, JSON.stringify(sel)) } catch { /* bỏ qua */ } }, [sel])
  useEffect(() => {
    const t = window.setInterval(() => { if (document.visibilityState === 'visible') setAutoOk(true) }, 60000)
    return () => window.clearInterval(t)
  }, [])

  const range = useMemo(() => {
    if (preset === 'custom') {
      const f = new Date(khoang.from ?? ''), t = new Date(khoang.to ?? '')
      return { from: f, to: t, err: kiemTraKhoang(f, t) }
    }
    const to = new Date(); to.setSeconds(0, 0); to.setMinutes(to.getMinutes() + 1)
    return { from: new Date(to.getTime() - KHOANG_GIO[preset] * 3600000), to, err: null as string | null }
  }, [preset, khoang.from, khoang.to, tick]) // eslint-disable-line react-hooks/exhaustive-deps
  const pickPreset = (k: Khoang) => {
    if (k === 'custom') setKhoang({ preset: 'custom', from: range.err ? new Date(Date.now() - 30 * 86400000).toISOString() : range.from.toISOString(), to: range.err ? new Date().toISOString() : range.to.toISOString() })
    else setKhoang({ preset: k })
    setResPick(giaTriMacDinh(k)) // 1 năm → trung bình ngày; còn lại Từng lần đo
  }
  const setCustom = (from: string, to: string) => setKhoang({ preset: 'custom', from, to })

  useLive(project.projectId, () => setAutoOk(true)) // có số mới → biểu đồ tự cập nhật
  useEffect(() => {
    if (!autoOk) return
    setAutoOk(false)
    if (preset !== 'custom' && view === 'bieu-do' && list) setTick(t => t + 1)
  }, [autoOk]) // eslint-disable-line react-hooks/exhaustive-deps

  // QM-06: bảng tra theo measurementId (1000 cảm biến – không find từng dòng / chip / bộ lọc)
  const fullMap = useMemo(() => bangTra(full, x => x.measurementId), [full])
  const listMap = useMemo(() => bangTra(list, x => x.measurementId), [list])
  const ovMap = useMemo(() => bangTra(ov?.sensors, x => x.measurementId), [ov])
  const byId = (id: string) => fullMap.get(id)
  /** GL-DT: bấm tên cảm biến = xem riêng cảm biến đó (1 đường; cảm biến nhiều trục → các trục của nó), bỏ đại lượng vẽ thêm. */
  const pickOnly = (id: string) => {
    const s = xemRieng(list ?? [], id)
    if (!s.length) return
    setSel(s); setExtras([]); sync(s, view, false)
  }
  // 3.1 – 27: tối đa 6 chuỗi; khác đơn vị → trục phải, không xóa lựa chọn
  const toggle = (id: string) => {
    const r = chonCamBien(sel, id, x => byId(x)?.canonicalUnit)
    if (r.loi) { notify(r.loi); return }
    setSel(r.sel); sync(r.sel, view, false)
  }
  const pickView = (v: View) => { if (v === view) return; setView(v); sync(sel, v, true) }
  const [chip, setChip] = useState<'all' | 'alarm' | 'lost'>('all')
  const isAlarm = (id: string) => al[id]?.state === 'ACTIVE'
  const isLost = (id: string) => ovMap.get(id)?.status === 'TRE'
  const shown = useMemo(() => (list ?? [])
    .filter(m => khopTim(q, m.code, m.pointCode, m.pointName, typeName(m), groupName(m)))
    .filter(m => chip === 'all' || (chip === 'alarm' ? isAlarm(m.measurementId) : isLost(m.measurementId)))
    .sort((x, y) => (x.pointCode ?? x.code).localeCompare(y.pointCode ?? y.code, undefined, { numeric: true })),
  [list, q, chip, al, ovMap]) // eslint-disable-line react-hooks/exhaustive-deps
  const latest = (id: string) => ovMap.get(id)
  const label = (id: string) => { const m = byId(id); return m ? (m.pointCode ?? m.code) : id }
  const primary = sel[0] ? listMap.get(sel[0]) : undefined
  const from = range.from.toISOString(), to = range.err ? from : range.to.toISOString()
  const args = { project: project.projectId, ids: sel, from, to, res: resPick, tz }
  // QM-06: khóa theo danh tính lựa chọn – khoảng có sẵn trượt theo số mới (from/to đổi) KHÔNG dựng lại biểu đồ / ô thống kê, chỉ tải lại im lặng
  const chartKey = khoaBieuDo({ ...args, preset, extras })

  // «Vẽ thêm đại lượng» (3.1 – 43): đại lượng khác của điểm đo (khi xem một cảm biến) + mực nước hồ + lượng mưa của dự án; tối đa 2
  const extraOptions = useMemo(() => {
    const point = sel.length !== 1 || !primary?.pointId ? []
      : full.filter(m => m.pointId === primary.pointId && m.measurementId !== primary.measurementId && m.quantityTerm !== RESERVOIR_TERM && m.quantityTerm !== RAIN_TERM)
    const ref = full.filter(m => (m.quantityTerm === RESERVOIR_TERM || m.quantityTerm === RAIN_TERM) && m.role !== 'INPUT' && !sel.includes(m.measurementId))
    return [...point.map(m => ({ m, group: '' })), ...ref.map(m => ({ m, group: tx('Tham chiếu') }))]
  }, [full, sel, primary])
  useEffect(() => { setExtras(e => e.filter(id => extraOptions.some(o => o.m.measurementId === id))) }, [extraOptions])
  const reservoirIds = useMemo(() => new Set(full.filter(m => m.quantityTerm === RESERVOIR_TERM).map(m => m.measurementId)), [full])
  const thresholds = useMemo(() => primary ? duongNguong(rules, primary.measurementId) : [], [rules, primary])

  const groups = useMemo(() => {
    const g = new Map<string, { key: string; name: string; unit: string; items: DataMeasurement[] }>()
    for (const m of shown) {
      const k = groupKey(m)
      if (!g.has(k)) g.set(k, { key: k, name: groupName(m), unit: m.canonicalUnit, items: [] })
      g.get(k)!.items.push(m)
    }
    return [...g.values()].sort((x, y) => x.name.localeCompare(y.name) || x.unit.localeCompare(y.unit))
  }, [shown])

  // «Lập báo cáo» (3.1 – 18): sang thẻ Báo cáo, điền sẵn cảm biến + khoảng đang xem
  const lapBaoCao = () => { ghiDienSanBaoCao({ projectId: project.projectId, ids: sel, from, to }); pickView('bao-cao') }
  // «Lập báo cáo» (3.1-18): thẻ Báo cáo đọc cảm biến + khoảng đang xem (đọc không xóa – giữ khi chuyển thẻ qua lại)
  const dienSan = useMemo(() => {
    if (view !== 'bao-cao') return {}
    const d = docDienSanBaoCao(project.projectId, false)
    return d ? { presetMeasurements: d.ids, presetFrom: d.from, presetTo: d.to } : {}
  }, [view, project.projectId])
  const tableSensor = tableId && listMap.has(tableId) ? tableId : sel[0] ?? null
  const exportIds = view === 'bang' ? (tableSensor ? [tableSensor] : []) : sel

  return (
    <div className="dh3">
      {/* 3.1-17/18: hai nút ở góc phải đầu trang (vùng nút chung của khung) */}
      <PageActions>
        {view === 'bang'
          ? <button type="button" className="primary" onClick={() => setExportOpen(true)} disabled={exportIds.length === 0}><Icon name="Download" />{tx('Xuất dữ liệu')}</button>
          : <>
            <button type="button" onClick={() => setExportOpen(true)} disabled={exportIds.length === 0}><Icon name="Download" />{tx('Xuất dữ liệu')}</button>
            <button type="button" className="primary" onClick={lapBaoCao}><Icon name="FilePenLine" />{tx('Lập báo cáo')}</button>
          </>}
      </PageActions>
      <div className="dh3-tabs" role="tablist">{VIEWS.map(([k, l]) =>
        <button key={k} type="button" role="tab" aria-selected={view === k} className={view === k ? 'on' : ''} onClick={() => pickView(k)}>{tx(l)}</button>)}</div>
      <ErrorBox error={error} />

      <div className={'dh3-body' + (exportOpen ? ' with-export' : '') + (view === 'bieu-do' ? ' with-list' : '')}>
        {view === 'bieu-do' && <aside className="card dh3-list">
          <label className="dh3-search"><Icon name="Search" />
            <input type="search" placeholder={tx('Tìm mã hoặc loại cảm biến')} value={q} onChange={e => setQ(e.target.value)} aria-label={tx('Tìm mã hoặc loại cảm biến')} /></label>
          {list && list.length > 0 && <div className="dh3-chips">{([['all', tx('Tất cả'), list.length], ['alarm', tx('Cảnh báo'), list.filter(m => isAlarm(m.measurementId)).length],
            ['lost', tx('Mất dữ liệu'), list.filter(m => isLost(m.measurementId)).length]] as const).map(([k, l, n]) =>
            <button key={k} type="button" className={'chip' + (chip === k ? ' on' : '')} aria-pressed={chip === k} onClick={() => setChip(k)}>{l} {n}</button>)}</div>}
          {list && list.length > 0 && shown.length === 0 && <p className="muted small">{chip === 'alarm' ? tx('Không có cảm biến nào đang vượt ngưỡng.')
            : chip === 'lost' ? tx('Không có cảm biến nào mất dữ liệu.') : tx('Không có cảm biến khớp tìm kiếm.')}</p>}
          {list?.length === 0 && <p className="muted">{tx('Dự án chưa có cảm biến.')}</p>}
          <div className="dh3-items">{groups.map(g => <div key={g.key} className="dh3-group">
            <div className="dh3-gh"><span>{g.name}</span><span className="muted">{g.unit}</span></div>
            {g.items.map(m => {
              const s = latest(m.measurementId); const on = sel.includes(m.measurementId); const a = al[m.measurementId]
              const dot = a?.state === 'ACTIVE' ? (a.level === 'RED' ? 'err' : 'warn') : s?.status === 'OK' ? 'ok' : s?.status === 'TRE' ? 'off' : ''
              // GL-DT: bấm dòng = xem riêng; ô đánh dấu = thêm / bỏ để SO SÁNH nhiều cảm biến
              return <div key={m.measurementId} className={'dh3-sensor' + (on ? ' on' : '')} title={m.pointName ?? m.code} role="button" tabIndex={0}
                onClick={() => pickOnly(m.measurementId)} onKeyDown={e => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); pickOnly(m.measurementId) } }}>
                <input type="checkbox" checked={on} aria-label={tx('So sánh')} title={tx('Đánh dấu để so sánh với cảm biến đang xem')}
                  onClick={e => e.stopPropagation()} onChange={() => toggle(m.measurementId)} />
                <span className={'dot ' + dot} />
                <span className="dh3-code mono">{m.pointCode ?? m.code}</span>
                <span className="dh3-val num">{s?.value == null ? '—' : soDo(s.value, s.unit)}</span>
              </div>
            })}
          </div>)}</div>
          <p className="muted small dh3-foot">{tx('Bấm tên cảm biến để xem riêng; đánh dấu ô để so sánh tối đa {a} cảm biến.', { a: TOI_DA_CHUOI })}</p>
        </aside>}

        {view === 'bieu-do' && <section className="dh3-main">
          <div className="dh3-bar">
            <div className="seg" role="group" aria-label={tx('Thời gian')}>{PRESETS.map(([k, l]) =>
              <button key={k} type="button" className={preset === k ? 'on' : ''} onClick={() => pickPreset(k)}>{tx(l)}</button>)}
              <button type="button" className={preset === 'custom' ? 'on' : ''} onClick={() => pickPreset('custom')}><Icon name="CalendarRange" />{tx('Tùy chọn…')}</button></div>
            <label className="inline dh3-res">{tx('Giá trị')}<select value={resPick} onChange={e => setResPick(e.target.value as SeriesRes)}>
              <option value="RAW">{tx('Từng lần đo')}</option><option value="HOUR">{tx('Trung bình giờ')}</option><option value="DAY">{tx('Trung bình ngày')}</option></select></label>
            <DrawMore max={MAX_EXTRA} items={extraOptions.map(({ m, group }) => ({ id: m.measurementId, group: group || undefined, on: extras.includes(m.measurementId),
              label: group ? `${typeName(m)} – ${m.pointCode ?? m.code} (${m.canonicalUnit})` : `${qtyName(m, primary)} (${m.canonicalUnit})` }))}
              note={sel.length > 1 ? tx('Đang so sánh {a} cảm biến – đại lượng khác của điểm đo chỉ vẽ khi xem một cảm biến.', { a: sel.length }) : null}
              onToggle={id => setExtras(e => e.includes(id) ? e.filter(x => x !== id) : e.length >= MAX_EXTRA ? e : [...e, id])} />
          </div>
          {preset === 'custom' && <RangeInputs from={khoang.from ?? ''} to={khoang.to ?? ''} tz={tz} onChange={setCustom} />}
          {range.err && <p className="alert warn">{range.err}</p>}
          <div className="dh3-tools">
            <button type="button" className={'dh3-iconbtn' + (zoom ? ' on' : '')} aria-pressed={zoom} onClick={() => setZoom(z => !z)}
              title={tx('Phóng vùng chọn – kéo vùng trên biểu đồ; nháy đúp về toàn khoảng')} aria-label={tx('Phóng vùng chọn')}><Icon name="ZoomIn" size={18} /></button>
            <ChartSettings value={chartSet} onChange={setChartSet} open={chartSetOpen} onOpenChange={setChartSetOpen} />
          </div>
          {sel.length === 0 ? <p className="muted card">{tx('Đánh dấu cảm biến ở danh sách bên trái để vẽ biểu đồ.')}</p> : !range.err && <>
            {primary && <StatTiles key={'s' + khoaBieuDo({ ...args, preset, extras: [] })} {...args} id={primary.measurementId} code={label(primary.measurementId)}
              now={latest(primary.measurementId)} alarm={isAlarm(primary.measurementId)} />}
            <ChartView key={chartKey} {...args} extras={extras} reservoirIds={reservoirIds} thresholds={thresholds}
              meta={id => { const m = byId(id); return m ? { name: qtyName(m, primary), code: m.pointCode ?? m.code } : { name: '', code: id } }}
              settings={chartSet} zoom={zoom} onPng={onPng} />
          </>}
        </section>}

        {view === 'bang' && <section className="dh3-main">
          {tableSensor ? <DataTable key={tableSensor + from + to} project={project.projectId} id={tableSensor} from={from} to={to} tz={tz} admin={admin}
            rangeErr={range.err} sensors={(list ?? []).map(m => ({ id: m.measurementId, label: `${m.pointCode ?? m.code} · ${typeName(m)}` }))}
            onPick={id => { setTableId(id); if (!sel.includes(id)) pickOnly(id) }}
            onRange={(f, t) => setCustom(f, t)} customFrom={preset === 'custom' ? khoang.from ?? '' : from} customTo={preset === 'custom' ? khoang.to ?? '' : to} />
            : <p className="muted card">{tx('Dự án chưa có cảm biến.')}</p>}
        </section>}

        {view === 'xu-the' && <section className="card dh3-main">
          {primary && !range.err ? <>
            <TrendTab project={project.projectId} m={primary.measurementId} code={primary.pointCode ?? primary.code} from={range.from} to={range.to} admin={admin} tz={tz} />
            {admin && <p className="muted small">{tx('Kết luận các mục cần xem xét ở')} <a href="#/canh-bao/bat-thuong">{tx('Cảnh báo › Duyệt bất thường')}</a>.</p>}
          </> : <p className="muted">{range.err ?? tx('Đánh dấu cảm biến ở thẻ Biểu đồ để phân tích.')}</p>}
        </section>}

        {view === 'bao-cao' && <section className="dh3-main"><ReportsPage admin={admin} {...dienSan} /></section>}

        {exportOpen && <ExportPanel project={project.projectId} projectCode={project.code} ids={exportIds} from={from} to={to} tz={tz} res={view === 'bang' ? 'RAW' : resPick}
          label={label} png={view === 'bieu-do' && pngReady ? () => pngRef.current?.() ?? '' : null} disabled={!!range.err} onClose={() => setExportOpen(false)} onError={setError} />}
      </div>
    </div>
  )
}

interface ViewArgs { project: string; ids: string[]; from: string; to: string; res: SeriesRes; tz: string }

// ======================================================================= 5 ô thống kê (3.1)
function StatTiles({ project, id, from, to, code, now, alarm }: ViewArgs & { id: string; code: string; now?: OverviewData['sensors'][number]; alarm: boolean }) {
  const [s, setS] = useState<SeriesSummary | null>(null)
  const [error, setError] = useState<unknown>(null)
  // QM-06: khóa (danh tính) đổi → thành phần dựng mới; khoảng có sẵn trượt (from/to đổi) → tải lại im lặng, giữ số cũ tới khi có số mới
  useEffect(() => {
    let live = true
    api.dataSummary(project, [id], from, to).then(r => { if (live) { setS(r[0] ?? null); setError(null) } }, e => { if (live) setError(e) })
    return () => { live = false }
  }, [from, to]) // eslint-disable-line react-hooks/exhaustive-deps
  const unit = s?.unit ?? now?.unit ?? ''
  const m = s ? mauHopLe(s) : null
  return <div className="dh3-stats">
    <div className="card dh3-stat"><span>{tx('Hiện tại · {a}', { a: code })}</span>
      <b className={'num' + (alarm ? ' err-text' : '')}>{now?.value == null ? '—' : soDo(now.value, now.unit)}{now?.value != null && <small> {now.unit}</small>}</b></div>
    <div className="card dh3-stat"><span>{tx('Nhỏ nhất')}</span><b className="num">{s && s.n ? soDo(s.min, unit) : '—'}</b></div>
    <div className="card dh3-stat"><span>{tx('Lớn nhất')}</span><b className="num">{s && s.n ? soDo(s.max, unit) : '—'}</b></div>
    <div className="card dh3-stat"><span>{tx('Trung bình')}</span><b className="num">{s && s.n ? soDo(s.avg, unit) : '—'}</b></div>
    <div className="card dh3-stat"><span>{tx('Mẫu hợp lệ')}</span>
      <b className="num">{m ? m.x.toLocaleString('vi-VN') : '—'}{m && <small> / {m.y.toLocaleString('vi-VN')}</small>}</b>
      {m && <i className="muted small">{tx('{a} thiếu · {b} nghi vấn', { a: m.thieu, b: m.nghiVan })}</i>}
      {error ? <i className="err-text small">{tx('Không đọc được thống kê.')}</i> : null}</div>
  </div>
}

// ======================================================================= Biểu đồ
function ChartView({ project, ids, from, to, res, tz, extras, reservoirIds, thresholds, meta, settings, zoom, onPng }: ViewArgs & {
  extras: string[]; reservoirIds: Set<string>; thresholds: DuongNguong[]; meta: (id: string) => { name: string; code: string }; settings: DSettings; zoom: boolean
  onPng: (f: (() => string) | null) => void }) {
  const [page, setPage] = useState<SeriesPage | null>(null)
  const [error, setError] = useState<unknown>(null)
  const all = [...ids, ...extras].slice(0, MAX_API)
  // QM-06: lần đầu hiện «Đang tải…»; khoảng có sẵn trượt theo số mới (from/to đổi) → tải lại im lặng, biểu đồ cập nhật tại chỗ (giữ mức phóng)
  const [shown, setShown] = useState({ from, to })
  useEffect(() => {
    let live = true
    api.dataSeries(project, all, from, to, res, null, CHART_POINTS).then(p => { if (live) { setPage(p); setShown({ from, to }); setError(null) } }, e => { if (live) setError(e) })
    return () => { live = false }
  }, [from, to]) // eslint-disable-line react-hooks/exhaustive-deps
  const rangeObj = useMemo(() => ({ from: shown.from, to: shown.to }), [shown])
  const series = useMemo<DSeries[]>(() => {
    if (!page) return []
    const asc = [...page.rows].reverse()
    return page.columns.map((c, i) => {
      const role: DSeries['role'] = reservoirIds.has(c.measurementId) && !ids.includes(c.measurementId) ? 'reservoir' : extras.includes(c.measurementId) ? 'extra' : 'main'
      const points = asc.filter(r => r.cells[i] != null).map(r => { const x = r.cells[i]!; return { t: r.t, v: x.avg, q: x.quality ?? (x.n === 0 ? 'INVALID' : 'VALID') } })
      const m = meta(c.measurementId)
      const base = role === 'main' ? c.label : `${m.code} ${m.name}`.trim()
      const cycle = res === 'RAW' ? c.cycleSeconds ?? null : res === 'HOUR' ? 3600 : res === 'DAY' ? 86400 : 604800
      return { key: c.measurementId, role, unit: c.unit, axisName: m.name || tx('Giá trị'), label: res === 'RAW' ? base : `${base} (${tx('TB')})`, points,
        gaps: khoangMat(points.filter(p => p.v != null).map(p => p.t), cycle) }
    })
  }, [page]) // eslint-disable-line react-hooks/exhaustive-deps
  if (error) return <ErrorBox error={error} />
  if (!page) return <div className="card dh3-chartcard"><div className="chart dh-chart dh-loading"><span className="muted">{tx('Đang tải…')}</span></div></div>
  if (series.filter(s => s.role === 'main').every(s => s.points.length === 0)) return <p className="muted card">{tx('Không có số đo trong khoảng này.')}</p>
  const mainS = series.filter(s => s.role === 'main')
  const caption = chuThichBieuDo({ smooth: settings.smooth, gaps: mainS[0]?.gaps ?? [], suspect: mainS.reduce((n, s) => n + s.points.filter(p => p.q === 'SUSPECT').length, 0), avg: res !== 'RAW' }, tz)
  return <section className="card dh3-chartcard">
    <Suspense fallback={<div className="chart dh-chart" />}><DataChart series={series} tz={tz} settings={settings} range={rangeObj} thresholds={thresholds} zoom={zoom} onReady={onPng} /></Suspense>
    <p className="muted small dh3-caption">{caption}</p>
    {page.nextBefore && <p className="muted small">{tx('Đang vẽ {a} mốc gần nhất. Chọn Trung bình giờ / ngày để thấy trọn khoảng.', { a: page.rows.length })}</p>}
  </section>
}
