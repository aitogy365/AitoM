import { useEffect, useRef } from 'react'
import type { DSettings } from './DataChartSettings'
import { LineChart, ScatterChart } from 'echarts/charts'
import { DataZoomComponent, GridComponent, LegendComponent, MarkAreaComponent, ToolboxComponent, TooltipComponent } from 'echarts/components'
import * as echarts from 'echarts/core'
import { CanvasRenderer } from 'echarts/renderers'
import { tx } from './lang/tx'
import { soDo, tzNhan } from './so'
const fv = (u: string) => (v: unknown) => typeof v === 'number' ? soDo(v, u) : String(v ?? '—') // GD-1: số theo độ phân giải đơn vị của chuỗi
import { DARK as PD, LIGHT as PL, useDarkScheme } from './palette'

echarts.use([LineChart, ScatterChart, GridComponent, TooltipComponent, DataZoomComponent, LegendComponent, MarkAreaComponent, ToolboxComponent, CanvasRenderer])

/** Một chuỗi của biểu đồ Dữ liệu. role: main – cảm biến đang chọn / so sánh; extra – đại lượng thêm của điểm đo (nhiệt độ, mực nước…); reservoir – mực nước hồ (trục phải). */
export interface DPoint { t: string; v: number | null; q: string }
export interface DSeries { key: string; label: string; unit: string; axisName: string; role: 'main' | 'extra' | 'reservoir'; points: DPoint[]; gaps: { from: string; to: string }[] }
// 10 màu chuỗi chính: 5 màu của bảng chung + 5 màu bổ sung phân biệt rõ trên nền sáng/tối (so sánh tới 10 cảm biến cùng loại)
const MORE_L = ['#d9467a', '#6b7d12', '#8c5a2b', '#4a5bd4', '#0f9bb3'], MORE_D = ['#f07aa6', '#a8bf3a', '#c99260', '#8b97f0', '#4fc3d9']
const LIGHT = { s: [...PL.series, ...MORE_L], water: '#0f8a7e', flag: PL.err, susp: '#8a6d00', axis: PL.muted, text: PL.text,
  gap: 'rgba(120,130,140,0.13)', major: 'rgba(29,39,51,0.09)', minor: 'rgba(29,39,51,0.04)', frame: '#c9d2da', bg: '#ffffff' }
const DARK = { s: [...PD.series, ...MORE_D], water: '#3cc4b4', flag: PD.err, susp: '#d4b000', axis: PD.muted, text: PD.text,
  gap: 'rgba(160,170,180,0.16)', major: 'rgba(227,233,238,0.11)', minor: 'rgba(227,233,238,0.05)', frame: '#3a4650', bg: '#1b232b' }
const EXTRA_COLORS = ['#7a5af8', '#0e9f6e', '#d97706', '#db2777']

/**
 * Biểu đồ màn hình Dữ liệu (chủ dự án 04/12/2026): điểm đo dạng chấm, đường nối làm trơn; nhiều cảm biến cùng loại trên một đồ thị (≤ 10);
 * đại lượng thêm của điểm đo (nhiệt độ, mực nước…) mỗi đơn vị một trục; MỰC NƯỚC HỒ của dự án ở trục phải, cùng trục thời gian nên phóng to/thu nhỏ đồng bộ;
 * cài đặt (trơn/gấp khúc, chấm, tô nền, trục từ 0, mực nước hồ, độ dày nét) lưu trong trình duyệt; xuất ảnh PNG; khoảng thiếu số liệu tô nền, không nối.
 */
export function DataChart({ series, tz, settings, fileName, onSettings }: { series: DSeries[]; tz: string; settings: DSettings; fileName: string; onSettings?: () => void }) {
  const el = useRef<HTMLDivElement>(null)
  const onSet = useRef(onSettings); onSet.current = onSettings
  const dark = useDarkScheme()
  useEffect(() => {
    if (!el.current) return
    const c = dark ? DARK : LIGHT
    const chart = echarts.init(el.current, undefined, { renderer: 'canvas' })
    const shown = series
    // trục: đơn vị chuỗi chính (trái) → đơn vị đại lượng thêm (xen kẽ phải/trái, lệch dần) → mực nước hồ (phải ngoài cùng)
    const axes: { key: string; name: string; unit: string; reservoir: boolean }[] = []
    const axisOf = (s: DSeries) => {
      const k = s.role === 'reservoir' ? '__ho__' : s.unit
      let i = axes.findIndex(a => a.key === k)
      if (i < 0) { axes.push({ key: k, name: s.axisName, unit: s.unit, reservoir: s.role === 'reservoir' }); i = axes.length - 1 }
      return i
    }
    for (const s of shown.filter(x => x.role === 'main')) axisOf(s)
    for (const s of shown.filter(x => x.role === 'extra')) axisOf(s)
    for (const s of shown.filter(x => x.role === 'reservoir')) axisOf(s)
    let left = 0, right = 0
    const place = axes.map((a, i) => {
      if (i === 0) return { position: 'left', offset: 0 }
      const onRight = a.reservoir || right <= left
      const offset = (onRight ? right++ : ++left) * 62
      return { position: onRight ? 'right' : 'left', offset }
    })
    const fmt = (ms: number) => { try { return new Intl.DateTimeFormat('sv-SE', { timeZone: tz, month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit' }).format(new Date(ms)) } catch { return '' } }
    const out: object[] = []
    let mi = 0, ei = 0
    for (const s of shown) {
      const yAxisIndex = axisOf(s)
      const color = s.role === 'reservoir' ? c.water : s.role === 'extra' ? EXTRA_COLORS[ei++ % EXTRA_COLORS.length] : c.s[mi++ % c.s.length]
      const pts = [...s.points].sort((a, b) => a.t.localeCompare(b.t))
      const gapStarts = new Set(s.gaps.map(g => new Date(g.from).getTime()))
      const line: [number, number | null][] = []
      for (const p of pts) {
        if (p.q === 'INVALID') continue
        const t = new Date(p.t).getTime()
        line.push([t, p.v])
        if (gapStarts.has(t)) line.push([t + 1, null])
      }
      const many = line.length > 150 // nhiều điểm: chấm nhỏ hơn để không che đường
      out.push({ tooltip: { valueFormatter: fv(s.unit) },
        // C3 (BC 16/12): đường gấp khúc qua đúng các điểm đo; làm trơn chỉ khi người dùng bật và có nhãn «đã làm trơn»
        name: settings.smooth && s.role !== 'reservoir' ? `${s.label} (${tx('đã làm trơn')})` : s.label, type: 'line', yAxisIndex, smooth: settings.smooth && s.role !== 'reservoir' ? 0.35 : false, connectNulls: false,
        // D4 (R04): chuỗi chỉ 1 điểm vẫn phải hiện (luôn vẽ chấm khi ≤ 1 điểm)
        showSymbol: (s.role !== 'reservoir' && settings.dots) || line.filter(x => x[1] != null).length <= 1, symbol: 'circle', symbolSize: many ? 3 : 5,
        lineStyle: { width: s.role === 'reservoir' ? 1.2 : settings.width, color, opacity: s.role === 'reservoir' ? 0.75 : 1, type: s.role === 'extra' ? 'dashed' : s.role === 'reservoir' ? [6, 3] : 'solid' },
        itemStyle: { color, borderColor: color }, emphasis: { focus: 'series' },
        areaStyle: settings.area && shown.filter(x => x.role === 'main').length === 1 && s.role === 'main' ? { opacity: 0.12, color } : undefined,
        z: s.role === 'reservoir' ? 1 : 3, data: line,
        // khoảng thiếu tô nền một lần (chuỗi chính đầu tiên) – nhiều chuỗi cùng tô sẽ chồng màu đậm dần
        markArea: s.role !== 'main' || mi !== 1 ? undefined : { silent: true, itemStyle: { color: c.gap }, data: s.gaps.map(g => [{ xAxis: new Date(g.from).getTime() }, { xAxis: new Date(g.to).getTime() }]) },
      })
      const bad = pts.filter(p => p.v != null && p.q === 'INVALID')
      if (bad.length) out.push({ name: tx('{a} – không hợp lệ', { a: s.label }), type: 'scatter', yAxisIndex, tooltip: { valueFormatter: fv(s.unit) }, symbol: 'diamond', symbolSize: 9, itemStyle: { color: c.flag }, data: bad.map(p => [new Date(p.t).getTime(), p.v]) })
      const susp = pts.filter(p => p.v != null && p.q === 'SUSPECT')
      if (susp.length) out.push({ name: tx('{a} – nghi vấn', { a: s.label }), type: 'scatter', yAxisIndex, tooltip: { valueFormatter: fv(s.unit) }, symbol: 'triangle', symbolSize: 8, itemStyle: { color: c.susp }, data: susp.map(p => [new Date(p.t).getTime(), p.v]) })
    }
    const rightW = 30 + place.filter(p => p.position === 'right').reduce((m, p) => Math.max(m, p.offset + 62), 0)
    const leftW = 30 + place.filter(p => p.position === 'left').reduce((m, p) => Math.max(m, p.offset + 62), 0)
    chart.setOption({
      animation: false, backgroundColor: 'transparent',
      grid: { left: Math.max(78, leftW), right: axes.length > 1 ? Math.max(78, rightW) : 28, top: 52, bottom: 78, show: true, borderColor: c.frame, borderWidth: 1 },
      legend: { type: 'scroll', top: 6, left: 8, right: 120, textStyle: { color: c.text }, itemWidth: 18, itemHeight: 10 },
      toolbox: { right: 8, top: 4, itemSize: 15, iconStyle: { borderColor: c.axis },
        feature: {
          dataZoom: { yAxisIndex: 'none', title: { zoom: tx('Phóng to vùng'), back: tx('Trở lại') } },
          restore: { title: tx('Khôi phục') },
          saveAsImage: { title: tx('Xuất ảnh PNG'), name: fileName, pixelRatio: 2, backgroundColor: c.bg },
          // cài đặt biểu đồ nằm CÙNG nhóm biểu tượng góc phải (ảnh check.docx 04/12/2026 – bỏ nút ⚙ rời phía trên)
          mySettings: { show: !!onSet.current, title: tx('Cài đặt biểu đồ'), onclick: () => onSet.current?.(),
            icon: 'path://M19.4 13a7.5 7.5 0 0 0 0-2l2.1-1.6-2-3.5-2.5 1a7.5 7.5 0 0 0-1.7-1L15 3.2h-4l-.3 2.7a7.5 7.5 0 0 0-1.7 1l-2.5-1-2 3.5L6.6 11a7.5 7.5 0 0 0 0 2l-2.1 1.6 2 3.5 2.5-1a7.5 7.5 0 0 0 1.7 1l.3 2.7h4l.3-2.7a7.5 7.5 0 0 0 1.7-1l2.5 1 2-3.5zM13 15.5a3.5 3.5 0 1 1 0-7 3.5 3.5 0 0 1 0 7z' },
        } },
      tooltip: { trigger: 'axis', axisPointer: { type: 'cross', label: { formatter: (p: { axisDimension: string; value: number }) => p.axisDimension === 'x' ? fmt(p.value) : soDo(p.value, axes[0]?.unit) } },
        valueFormatter: fv(axes[0]?.unit ?? '') },
      xAxis: { type: 'time', name: `${tx('Thời gian')} ${tzNhan(tz)}`, // C8: ghi múi giờ nameLocation: 'middle', nameGap: 28, nameTextStyle: { color: c.axis, fontWeight: 600 },
        axisLabel: { color: c.axis, formatter: (v: number) => fmt(v), hideOverlap: true }, axisLine: { lineStyle: { color: c.frame } },
        splitLine: { show: true, lineStyle: { color: c.major } }, minorTick: { show: true, splitNumber: 5 }, minorSplitLine: { show: true, lineStyle: { color: c.minor } } },
      yAxis: axes.map((a, i) => ({
        type: 'value', scale: !(settings.zero && i === 0), position: place[i].position, offset: place[i].offset,
        name: a.reservoir ? `${tx('Mực nước hồ')} (${a.unit})` : `${a.name} (${a.unit})`, nameLocation: 'middle', nameRotate: place[i].position === 'left' ? 90 : -90, nameGap: 50,
        nameTextStyle: { color: a.reservoir ? c.water : c.text, fontWeight: 600, fontSize: 12 },
        axisLabel: { color: a.reservoir ? c.water : c.axis, formatter: (v: number) => v.toLocaleString(undefined, { maximumFractionDigits: 3 }) },
        axisLine: { show: true, lineStyle: { color: a.reservoir ? c.water : c.frame } },
        splitLine: { show: i === 0, lineStyle: { color: c.major } }, minorTick: { show: i === 0, splitNumber: 5 }, minorSplitLine: { show: i === 0, lineStyle: { color: c.minor } } })),
      dataZoom: [{ type: 'inside', filterMode: 'none' }, { type: 'slider', height: 16, bottom: 6, filterMode: 'none' }],
      series: out,
    })
    const ro = new ResizeObserver(() => chart.resize())
    ro.observe(el.current)
    return () => { ro.disconnect(); chart.dispose() }
  }, [series, tz, dark, settings, fileName])
  return <div ref={el} className="chart dh-chart" role="img" aria-label={series.map(s => s.label).join(', ')} />
}
