import { useEffect, useRef } from 'react'
import { LineChart, ScatterChart } from 'echarts/charts'
import { DataZoomComponent, GridComponent, LegendComponent, MarkAreaComponent, TooltipComponent } from 'echarts/components'
import * as echarts from 'echarts/core'
import { CanvasRenderer } from 'echarts/renderers'
import { tx } from './lang/tx'
import { so3 } from './so'

echarts.use([LineChart, ScatterChart, GridComponent, TooltipComponent, DataZoomComponent, LegendComponent, MarkAreaComponent, CanvasRenderer])

export interface APoint { t: string; v: number | null; q: string; flags: string[]; inc: boolean }
export interface ASeries { label: string; unit: string; points: APoint[]; gaps: { from: string; to: string; missing: number }[] }

// Bảng màu đã kiểm (dataviz): chuỗi 1 xanh, chuỗi 2 cam; điểm nghi vấn/loại dùng hình + màu trung tính đỏ – không phải mức an toàn.
const LIGHT = { s: ['#2a78d6', '#c2620a'], flag: '#c62828', susp: '#8a6d00', grid: '#e8ebee', axis: '#667585', text: '#1d2733', gap: 'rgba(120,130,140,0.15)' }
const DARK = { s: ['#3987e5', '#e08a3a'], flag: '#ef5350', susp: '#d4b000', grid: '#2a363e', axis: '#93a3b0', text: '#e3e9ee', gap: 'rgba(160,170,180,0.18)' }

/**
 * Biểu đồ phân tích (menu Phân tích): một hoặc hai chuỗi, KHOẢNG THIẾU tô nền (không nối thành số 0), điểm bị loại/nghi vấn/điểm lệch đánh dấu riêng,
 * không che dữ liệu (ANA-SRS-052). Hai đơn vị khác nhau → trục Y thứ hai.
 */
export function AnalysisChart({ series, tz }: { series: ASeries[]; tz: string }) {
  const el = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (!el.current) return
    const dark = window.matchMedia?.('(prefers-color-scheme: dark)').matches ?? false
    const c = dark ? DARK : LIGHT
    const chart = echarts.init(el.current, undefined, { renderer: 'canvas' })
    const units = [...new Set(series.map(s => s.unit))]
    const fmt = (ms: number) => { try { return new Intl.DateTimeFormat('sv-SE', { timeZone: tz, month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit' }).format(new Date(ms)) } catch { return '' } }
    const out: object[] = []
    series.forEach((s, i) => {
      const yAxisIndex = units.indexOf(s.unit)
      const pts = [...s.points].sort((a, b) => a.t.localeCompare(b.t))
      // Đường: chỉ điểm đưa vào phân tích; khoảng thiếu chèn null để đứt nét
      const line: [number, number | null][] = []
      const gapStarts = new Set(s.gaps.map(g => new Date(g.from).getTime()))
      for (const p of pts) {
        if (!p.inc) continue
        const t = new Date(p.t).getTime()
        line.push([t, p.v])
        if (gapStarts.has(t)) line.push([t + 1, null])
      }
      out.push({ name: s.label, type: 'line', yAxisIndex, showSymbol: false, connectNulls: false, lineStyle: { width: 2, color: c.s[i % 2] }, itemStyle: { color: c.s[i % 2] }, data: line,
        markArea: { silent: true, itemStyle: { color: c.gap }, data: s.gaps.map(g => [{ xAxis: new Date(g.from).getTime() }, { xAxis: new Date(g.to).getTime() }]) } })
      const flagged = pts.filter(p => p.v != null && (p.flags.includes('OUTLIER_CANDIDATE') || p.flags.includes('CONFLICT') || p.q === 'INVALID'))
      if (flagged.length) out.push({ name: tx('{a} – điểm lệch/xung đột/không hợp lệ', { a: s.label }), type: 'scatter', yAxisIndex, symbol: 'diamond', symbolSize: 9, itemStyle: { color: c.flag },
        data: flagged.map(p => [new Date(p.t).getTime(), p.v]) })
      const susp = pts.filter(p => p.v != null && p.q === 'SUSPECT')
      if (susp.length) out.push({ name: tx('{a} – nghi vấn (SUSPECT)', { a: s.label }), type: 'scatter', yAxisIndex, symbol: 'triangle', symbolSize: 7, itemStyle: { color: c.susp },
        data: susp.map(p => [new Date(p.t).getTime(), p.v]) })
    })
    chart.setOption({
      animation: false, backgroundColor: 'transparent',
      grid: { left: 64, right: units.length > 1 ? 64 : 24, top: 40, bottom: 56 },
      legend: { top: 0, textStyle: { color: c.text } },
      tooltip: { trigger: 'axis', axisPointer: { type: 'line' }, valueFormatter: (v: unknown) => typeof v === 'number' ? so3(v) : String(v ?? '—') },
      xAxis: { type: 'time', axisLabel: { color: c.axis, formatter: (v: number) => fmt(v) }, axisLine: { lineStyle: { color: c.grid } }, splitLine: { show: false } },
      yAxis: units.map((u, i) => ({ type: 'value', scale: true, name: u, position: i === 0 ? 'left' : 'right', nameTextStyle: { color: c.axis },
        axisLabel: { color: c.axis }, splitLine: { show: i === 0, lineStyle: { color: c.grid } } })),
      dataZoom: [{ type: 'inside' }, { type: 'slider', height: 18, bottom: 8 }],
      series: out,
    })
    const ro = new ResizeObserver(() => chart.resize())
    ro.observe(el.current)
    return () => { ro.disconnect(); chart.dispose() }
  }, [series, tz])
  return <div ref={el} className="chart" role="img" aria-label={series.map(s => s.label).join(', ')} />
}
