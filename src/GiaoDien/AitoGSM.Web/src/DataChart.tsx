import { useEffect, useRef } from 'react'
import type { DSettings } from './DataChartSettings'
import { LineChart, ScatterChart } from 'echarts/charts'
import { DataZoomComponent, GridComponent, LegendComponent, ToolboxComponent, TooltipComponent } from 'echarts/components'
import * as echarts from 'echarts/core'
import { CanvasRenderer } from 'echarts/renderers'
import { tx } from './lang/tx'
import { soDo, soLocale, tzNhan } from './so'
import { ngayGio, nhanNghiVan, type DuongNguong } from './dulieu'
import { giuVungPhong, sapTangDan } from './dulieu-hieunang'
import { DARK as PD, LIGHT as PL, useDarkScheme } from './palette'

const fv = (u: string) => (v: unknown) => typeof v === 'number' ? soDo(v, u) : String(v ?? '—') // GD-1: số theo độ phân giải đơn vị của chuỗi

echarts.use([LineChart, ScatterChart, GridComponent, TooltipComponent, DataZoomComponent, LegendComponent, ToolboxComponent, CanvasRenderer])

/** Một chuỗi của biểu đồ Dữ liệu. role: main – cảm biến đang chọn; extra – đại lượng vẽ thêm (nhiệt độ, mưa…); reservoir – mực nước hồ (trục phải). */
export interface DPoint { t: string; v: number | null; q: string }
export interface DSeries { key: string; label: string; unit: string; axisName: string; role: 'main' | 'extra' | 'reservoir'; points: DPoint[]; gaps: { from: string; to: string }[] }
// 10 màu chuỗi chính: 5 màu của bảng chung + 5 màu bổ sung phân biệt rõ trên nền sáng/tối
const MORE_L = ['#d9467a', '#6b7d12', '#8c5a2b', '#4a5bd4', '#0f9bb3'], MORE_D = ['#f07aa6', '#a8bf3a', '#c99260', '#8b97f0', '#4fc3d9']
const LIGHT = { s: [...PL.series, ...MORE_L], water: '#0f8a7e', susp: PL.lvOrange, axis: PL.muted, text: PL.text,
  major: 'rgba(29,39,51,0.09)', minor: 'rgba(29,39,51,0.04)', frame: '#c9d2da', bg: '#ffffff' }
const DARK = { s: [...PD.series, ...MORE_D], water: '#3cc4b4', susp: PD.lvOrange, axis: PD.muted, text: PD.text,
  major: 'rgba(227,233,238,0.11)', minor: 'rgba(227,233,238,0.05)', frame: '#3a4650', bg: '#1b232b' }
const EXTRA_COLORS = ['#7a5af8', '#0e9f6e', '#d97706', '#db2777']
const LEVEL = (p: typeof PL, code: string) => code === 'RED' ? p.lvRed : code === 'ORANGE' ? p.lvOrange : p.lvYellow

type ZoomEv = { start?: number; end?: number; startValue?: number | string; endValue?: number | string }

export interface DataChartProps {
  series: DSeries[]; tz: string; settings: DSettings; range: { from: string; to: string }
  /** Đường ngưỡng của cảm biến chính (trục trái) – nét đứt + chú giải (3.1). */
  thresholds?: DuongNguong[]
  /** Phóng vùng chọn (nút zoom-in): kéo vùng trên biểu đồ để phóng; nháy đúp về toàn khoảng. */
  zoom?: boolean
  /** Đăng ký hàm lấy ảnh PNG của biểu đồ đang xem (ngăn Xuất dữ liệu). */
  onReady?: (png: (() => string) | null) => void
}

/**
 * Biểu đồ màn hình Dữ liệu – hồ sơ giao diện v3 (3.1): đường nối thẳng giữa các lần đo (làm trơn chỉ khi bật, có nhãn «đã làm trơn»);
 * khác đơn vị → trục phải; chú giải «PZ-B3 (kPa, trục trái)»; đường ngưỡng nét đứt có trong chú giải; số nghi vấn vòng cam, không nối, có nhãn;
 * khoảng mất dữ liệu để trống (không nối qua); phóng vùng bằng nút ngoài + nháy đúp về toàn khoảng.
 */
export function DataChart({ series, tz, settings, range, thresholds = [], zoom = false, onReady }: DataChartProps) {
  const el = useRef<HTMLDivElement>(null)
  const chartRef = useRef<echarts.ECharts | null>(null)
  const ready = useRef(onReady); ready.current = onReady
  const dark = useDarkScheme()
  const bgRef = useRef(LIGHT.bg)
  /** Khoảng trục thời gian đang vẽ (ms) – để giữ vùng phóng khi khoảng trượt theo số mới. */
  const shownRef = useRef<{ from: number; to: number } | null>(null)
  /** Vùng phóng người dùng đang xem (theo sự kiện datazoom: phần trăm hoặc mốc thời gian). */
  const zoomRef = useRef<ZoomEv | null>(null)
  // QM-06: khởi tạo biểu đồ MỘT lần; dữ liệu / cài đặt / giao diện sáng-tối đổi → setOption tại chỗ (không dispose, không nháy, giữ mức phóng)
  useEffect(() => {
    if (!el.current) return
    const chart = echarts.init(el.current, undefined, { renderer: 'canvas' })
    chartRef.current = chart
    chart.on('datazoom', (e) => { const x = e as ZoomEv & { batch?: ZoomEv[] }; const b = x.batch?.[0] ?? x; zoomRef.current = { start: b.start, end: b.end, startValue: b.startValue, endValue: b.endValue } })
    // nháy đúp: về toàn khoảng (đặt lại vùng phóng – không dùng «restore» vì restore quay về option của lần vẽ đầu)
    chart.getZr().on('dblclick', () => chart.dispatchAction({ type: 'dataZoom', start: 0, end: 100 }))
    ready.current?.(() => chart.getDataURL({ type: 'png', pixelRatio: 2, backgroundColor: bgRef.current, excludeComponents: ['toolbox', 'dataZoom'] }))
    const ro = new ResizeObserver(() => chart.resize())
    ro.observe(el.current)
    return () => { ro.disconnect(); ready.current?.(null); chartRef.current = null; shownRef.current = null; zoomRef.current = null; chart.dispose() }
  }, [])
  useEffect(() => {
    const chart = chartRef.current
    if (!chart) return
    const c = dark ? DARK : LIGHT
    const pal = dark ? PD : PL
    bgRef.current = c.bg
    // trục: đơn vị chuỗi chính thứ nhất (trái) → đơn vị thứ hai (phải) → đại lượng vẽ thêm / mực nước hồ (phải, lệch dần)
    const axes: { key: string; name: string; unit: string; reservoir: boolean; right: boolean; offset: number }[] = []
    let rightN = 0
    const axisOf = (s: DSeries) => {
      const k = s.role === 'reservoir' ? '__ho__' : s.unit
      let i = axes.findIndex(a => a.key === k)
      if (i < 0) {
        const right = axes.length > 0
        axes.push({ key: k, name: s.axisName, unit: s.unit, reservoir: s.role === 'reservoir', right, offset: right ? (rightN++) * 62 : 0 })
        i = axes.length - 1
      }
      return i
    }
    for (const s of series.filter(x => x.role === 'main')) axisOf(s)
    for (const s of series.filter(x => x.role === 'extra')) axisOf(s)
    for (const s of series.filter(x => x.role === 'reservoir')) axisOf(s)
    const spanMs = new Date(range.to).getTime() - new Date(range.from).getTime()
    const fmtAxis = (ms: number) => {
      const s = ngayGio(new Date(ms), tz)
      return spanMs > 2 * 86400000 ? s.slice(0, 5) : s
    }
    const out: object[] = []
    const legend: string[] = []
    let mi = 0, ei = 0
    for (const s of series) {
      const yAxisIndex = axisOf(s)
      const side = axes[yAxisIndex].right ? tx('trục phải') : tx('trục trái')
      const color = s.role === 'reservoir' ? c.water : s.role === 'extra' ? EXTRA_COLORS[ei++ % EXTRA_COLORS.length] : c.s[mi++ % c.s.length]
      const pts = sapTangDan(s.points) // máy chủ đã trả đúng thứ tự → không sao chép / sắp lại; lệch → sắp theo epoch
      const gapEnds = new Set(s.gaps.map(g => new Date(g.to).getTime()))
      const line: [number, number | null][] = []
      for (const p of pts) {
        if (p.v == null || p.q === 'INVALID' || p.q === 'REJECTED' || p.q === 'SUSPECT') continue // số nghi vấn chỉ đánh dấu, không nối
        const t = new Date(p.t).getTime()
        if (gapEnds.has(t) && line.length) line.push([t - 1, null]) // khoảng mất dữ liệu: để trống, không nối qua
        line.push([t, p.v])
      }
      const smooth = settings.smooth && s.role !== 'reservoir'
      const name = `${s.label} (${s.unit}, ${side})${smooth ? ` – ${tx('đã làm trơn')}` : ''}`
      legend.push(name)
      const many = line.length > 150
      // QM-06: lttb – nhiều điểm hơn số điểm ảnh thì rút gọn khi vẽ (giữ đỉnh/đáy, khoảng trống null vẫn để trống)
      out.push({ tooltip: { valueFormatter: fv(s.unit) }, name, type: 'line', yAxisIndex, sampling: 'lttb', smooth: smooth ? 0.35 : false, connectNulls: false,
        showSymbol: (s.role !== 'reservoir' && settings.dots) || line.filter(x => x[1] != null).length <= 1, symbol: 'circle', symbolSize: many ? 3 : 5,
        lineStyle: { width: s.role === 'reservoir' ? 1.4 : settings.width, color, type: s.role === 'main' ? 'solid' : 'dashed' },
        itemStyle: { color, borderColor: color }, emphasis: { focus: 'series' },
        areaStyle: settings.area && series.filter(x => x.role === 'main').length === 1 && s.role === 'main' ? { opacity: 0.12, color } : undefined,
        z: s.role === 'reservoir' ? 1 : 3, data: line })
      const susp = pts.filter(p => p.v != null && p.q === 'SUSPECT')
      if (susp.length) out.push({ name: tx('{a} – nghi vấn', { a: s.label }), type: 'scatter', yAxisIndex, tooltip: { valueFormatter: fv(s.unit) },
        symbol: 'emptyCircle', symbolSize: 9, itemStyle: { color: c.susp, borderColor: c.susp, borderWidth: 2 }, z: 5,
        label: { show: susp.length <= 5, position: 'left', color: c.susp, fontSize: 11, formatter: (p: { value: [number, number] }) => nhanNghiVan(p.value[1], s.unit) },
        data: susp.map(p => [new Date(p.t).getTime(), p.v]) })
    }
    // đường ngưỡng (nét đứt) – một chuỗi 2 điểm đầu/cuối khoảng: có trong chú giải, bật/tắt bằng chú giải, trục giá trị bao cả ngưỡng
    const mainUnit = series.find(s => s.role === 'main')?.unit ?? ''
    if (settings.thresholds) for (const th of thresholds) {
      const name = tx('Ngưỡng {a} {b}', { a: th.label, b: soDo(th.value, mainUnit) })
      legend.push(name)
      out.push({ name, type: 'line', yAxisIndex: 0, showSymbol: false, silent: true, z: 2, tooltip: { show: false },
        lineStyle: { type: 'dashed', width: 1.5, color: LEVEL(pal, th.code) }, itemStyle: { color: LEVEL(pal, th.code) },
        data: [[new Date(range.from).getTime(), th.value], [new Date(range.to).getTime(), th.value]] })
    }
    const rightW = 30 + axes.filter(a => a.right).reduce((m, a) => Math.max(m, a.offset + 62), 0)
    const first = shownRef.current == null
    // đang phóng → nhớ vùng đang xem theo mốc thời gian của khoảng cũ (dataZoom lưu theo phần trăm, khoảng trượt sẽ làm lệch vùng)
    const z = first ? null : zoomRef.current
    const keep = !z ? null : z.startValue != null && z.endValue != null ? { startValue: +z.startValue, endValue: +z.endValue } : giuVungPhong(shownRef.current!, z.start, z.end)
    const xFrom = new Date(range.from).getTime(), xTo = new Date(range.to).getTime()
    shownRef.current = { from: xFrom, to: xTo }
    chart.setOption({
      animation: false, backgroundColor: 'transparent',
      grid: { left: 64, right: axes.some(a => a.right) ? Math.max(64, rightW) : 24, top: 44, bottom: 36, show: false },
      legend: { type: 'scroll', top: 4, left: 4, right: 4, data: legend, textStyle: { color: c.text }, itemWidth: 18, itemHeight: 10 },
      // phóng vùng chọn: dùng chức năng dataZoom của toolbox nhưng ẩn biểu tượng (nút phóng nằm ngoài biểu đồ – hồ sơ v3); chỉ đặt ở lần vẽ đầu (giữ vùng phóng)
      ...(first ? {
        toolbox: { show: true, left: -200, top: -200, itemSize: 0, showTitle: false, feature: { dataZoom: { yAxisIndex: 'none' } } },
        dataZoom: [{ type: 'inside', filterMode: 'none', zoomOnMouseWheel: 'ctrl', moveOnMouseWheel: false }],
      } : {}),
      tooltip: { trigger: 'axis', axisPointer: { type: 'cross', label: { formatter: (p: { axisDimension: string; value: number }) => p.axisDimension === 'x' ? ngayGio(new Date(p.value), tz) : soDo(p.value, axes[0]?.unit) } },
        valueFormatter: fv(axes[0]?.unit ?? '') },
      xAxis: { type: 'time', name: tzNhan(tz), nameLocation: 'end', nameTextStyle: { color: c.axis }, min: xFrom, max: xTo,
        axisLabel: { color: c.axis, formatter: (v: number) => fmtAxis(v), hideOverlap: true }, axisLine: { lineStyle: { color: c.frame } },
        splitLine: { show: true, lineStyle: { color: c.major } } },
      yAxis: axes.map((a, i) => ({
        type: 'value', scale: !(settings.zero && i === 0), position: a.right ? 'right' : 'left', offset: a.offset,
        axisLabel: { color: a.reservoir ? c.water : c.axis, formatter: (v: number) => v.toLocaleString(soLocale(), { maximumFractionDigits: 3 }) },
        axisLine: { show: true, lineStyle: { color: a.reservoir ? c.water : c.frame } },
        splitLine: { show: i === 0, lineStyle: { color: c.major } }, minorTick: { show: i === 0, splitNumber: 5 }, minorSplitLine: { show: i === 0, lineStyle: { color: c.minor } } })),
      series: out,
    }, { replaceMerge: ['series', 'yAxis'] }) // chuỗi / trục giá trị thay hẳn; chú giải (bật/tắt chuỗi) và vùng phóng giữ nguyên
    if (keep) chart.dispatchAction({ type: 'dataZoom', startValue: keep.startValue, endValue: keep.endValue })
  }, [series, tz, dark, settings, range, thresholds])
  // bật/tắt phóng vùng chọn (nút zoom-in ngoài biểu đồ) – không vẽ lại biểu đồ
  useEffect(() => {
    chartRef.current?.dispatchAction({ type: 'takeGlobalCursor', key: 'dataZoomSelect', dataZoomSelectActive: zoom })
  }, [zoom, series, settings, dark, range, thresholds])
  return <div ref={el} className={'chart dh-chart' + (zoom ? ' dh-zoom-on' : '')} role="img" aria-label={series.map(s => s.label).join(', ')} />
}
