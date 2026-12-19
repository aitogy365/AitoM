import { useEffect, useRef } from 'react'
import { LineChart } from 'echarts/charts'
import { DataZoomComponent, GridComponent, TooltipComponent } from 'echarts/components'
import * as echarts from 'echarts/core'
import { CanvasRenderer } from 'echarts/renderers'
import { soDo } from './so'
import { DARK as PD, LIGHT as PL, useDarkScheme } from './palette'

echarts.use([LineChart, GridComponent, TooltipComponent, DataZoomComponent, CanvasRenderer])

/** Một điểm: v = null khi không có số (lỗi đo "M", không tính được) – vẽ thành KHOẢNG HỞ, không bao giờ thành 0. */
export interface ChartPoint { t: string; v: number | null }

// Bảng màu tham chiếu (dataviz, ô 1 xanh) – đã kiểm bằng validate_palette.js cho nền sáng và nền tối.
const LIGHT = { line: PL.brand, grid: PL.grid, axis: PL.muted, text: PL.text, surface: PL.surface }
const DARK = { line: PD.brand, grid: PD.grid, axis: PD.muted, text: PD.text, surface: PD.surface }

function fmtTime(ms: number, tz: string, withDate: boolean) {
  try {
    return new Intl.DateTimeFormat('sv-SE', withDate
      ? { timeZone: tz, month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit' }
      : { timeZone: tz, hour: '2-digit', minute: '2-digit' }).format(new Date(ms))
  } catch { return new Date(ms).toISOString() }
}

/**
 * Biểu đồ đường một chuỗi theo thời gian (Menu 07). Đường 2px, lưới mảnh, đường dóng + chú thích khi di chuột,
 * phóng to bằng con lăn/kéo. Giờ theo múi giờ dự án. Tooltip vẽ trên canvas (richText) – hợp CSP không inline style.
 */
export function TimeChart({ points, unit, tz, label }: { points: ChartPoint[]; unit: string; tz: string; label: string }) {
  const el = useRef<HTMLDivElement>(null)
  const dark = useDarkScheme()
  useEffect(() => {
    if (!el.current) return
    const c = dark ? DARK : LIGHT
    const chart = echarts.init(el.current, undefined, { renderer: 'canvas' })
    const data = [...points].sort((a, b) => a.t.localeCompare(b.t)).map(p => [new Date(p.t).getTime(), p.v] as [number, number | null])
    const spanDays = data.length > 1 ? (data[data.length - 1][0] - data[0][0]) / 86400000 : 0
    chart.setOption({
      animation: false,
      backgroundColor: 'transparent',
      grid: { left: 64, right: 24, top: 32, bottom: 56 },
      xAxis: {
        type: 'time',
        axisLine: { lineStyle: { color: c.grid } }, axisTick: { show: false },
        axisLabel: { color: c.axis, hideOverlap: true, formatter: (v: number) => fmtTime(v, tz, spanDays > 1) },
        splitLine: { show: false },
      },
      yAxis: {
        type: 'value', scale: true, name: unit, nameTextStyle: { color: c.axis, align: 'right' },
        axisLine: { show: false }, axisTick: { show: false },
        // Không dùng dấu phẩy nghìn (người Việt đọc "1,715" thành 1,7) – in số nguyên văn.
        axisLabel: { color: c.axis, formatter: (v: number) => String(Number(v.toPrecision(10))) },
        splitLine: { lineStyle: { color: c.grid, width: 1, type: 'solid' } },
      },
      tooltip: {
        trigger: 'axis', renderMode: 'richText', backgroundColor: c.surface, borderColor: c.grid, textStyle: { color: c.text },
        axisPointer: { type: 'line', lineStyle: { color: c.axis, width: 1 } },
        formatter: (ps: { value: [number, number | null] }[]) => {
          const p = ps[0]
          if (!p) return ''
          const [t, v] = p.value
          return `${soDo(v, unit)} ${unit}\n${fmtTime(t, tz, true)}`
        },
      },
      dataZoom: [{ type: 'inside', throttle: 50 }],
      series: [{
        name: label, type: 'line', data, connectNulls: false, showSymbol: data.length <= 60, symbol: 'circle', symbolSize: 8,
        lineStyle: { width: 2, color: c.line, cap: 'round', join: 'round' }, itemStyle: { color: c.line, borderColor: c.surface, borderWidth: 2 },
        emphasis: { disabled: true },
      }],
    })
    const ro = new ResizeObserver(() => chart.resize())
    ro.observe(el.current)
    return () => { ro.disconnect(); chart.dispose() }
  }, [points, unit, tz, label, dark])
  return <div ref={el} className="chart" role="img" aria-label={`${label} (${unit})`} />
}
