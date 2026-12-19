import { useEffect, useRef } from 'react'
import { LineChart, ScatterChart } from 'echarts/charts'
import { DataZoomComponent, GridComponent, LegendComponent, MarkAreaComponent, TooltipComponent } from 'echarts/components'
import * as echarts from 'echarts/core'
import { CanvasRenderer } from 'echarts/renderers'
import { tx } from './lang/tx'
import { soDo } from './so'
const fv = (u: string) => (v: unknown) => typeof v === 'number' ? soDo(v, u) : String(v ?? '—') // GD-1: số theo độ phân giải đơn vị của chuỗi
import { DARK as PD, LIGHT as PL, useDarkScheme } from './palette'

echarts.use([LineChart, ScatterChart, GridComponent, TooltipComponent, DataZoomComponent, LegendComponent, MarkAreaComponent, CanvasRenderer])

export interface APoint { t: string; v: number | null; q: string; flags: string[]; inc: boolean }
export interface ASeries { label: string; unit: string; points: APoint[]; gaps: { from: string; to: string; missing: number }[]; dashed?: boolean }

// Bảng màu đã kiểm (dataviz): chuỗi 1 xanh, chuỗi 2 cam; điểm nghi vấn/loại dùng hình + màu trung tính đỏ – không phải mức an toàn.
const LIGHT = { s: PL.series, flag: PL.err, susp: '#8a6d00', grid: PL.grid, axis: PL.muted, text: PL.text, gap: 'rgba(120,130,140,0.15)', major: 'rgba(29,39,51,0.10)', minor: 'rgba(29,39,51,0.045)', frame: '#c9d2da' }
const DARK = { s: PD.series, flag: PD.err, susp: '#d4b000', grid: PD.grid, axis: PD.muted, text: PD.text, gap: 'rgba(160,170,180,0.18)', major: 'rgba(227,233,238,0.12)', minor: 'rgba(227,233,238,0.05)', frame: '#3a4650' }

/**
 * Biểu đồ phân tích (menu Phân tích): một hoặc hai chuỗi, KHOẢNG THIẾU tô nền (không nối thành số 0), điểm bị loại/nghi vấn/điểm lệch đánh dấu riêng,
 * không che dữ liệu (ANA-SRS-052). Hai đơn vị khác nhau → trục Y thứ hai.
 * Chủ dự án 27/11/2026: trục Y ghi rõ TÊN + ĐƠN VỊ ("Áp lực (kPa)"; chưa biết tên → "Giá trị (đơn vị)"), trục X ghi "Thời gian";
 * nền lưới ô vuông nhỏ, mờ (lưới chính + lưới phụ ở cả hai trục), khung viền quanh vùng vẽ.
 */
export function AnalysisChart({ series, tz, yNames }: { series: ASeries[]; tz: string; yNames?: Record<string, string> }) {
  const el = useRef<HTMLDivElement>(null)
  const dark = useDarkScheme()
  useEffect(() => {
    if (!el.current) return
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
      out.push({ name: s.label, type: 'line', yAxisIndex, tooltip: { valueFormatter: fv(s.unit) }, showSymbol: false, connectNulls: false, lineStyle: { width: 2, color: c.s[i % c.s.length], type: s.dashed ? 'dashed' : 'solid' }, itemStyle: { color: c.s[i % c.s.length] }, data: line,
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
      grid: { left: 78, right: units.length > 1 ? 78 : 24, top: 40, bottom: 76, show: true, borderColor: c.frame, borderWidth: 1 },
      legend: { top: 0, textStyle: { color: c.text } },
      tooltip: { trigger: 'axis', axisPointer: { type: 'line' }, valueFormatter: fv(units[0] ?? '') },
      xAxis: { type: 'time', name: tx('Thời gian'), nameLocation: 'middle', nameGap: 28, nameTextStyle: { color: c.axis, fontWeight: 600 },
        axisLabel: { color: c.axis, formatter: (v: number) => fmt(v), hideOverlap: true }, axisLine: { lineStyle: { color: c.frame } },
        splitLine: { show: true, lineStyle: { color: c.major, width: 1 } }, minorTick: { show: true, splitNumber: 5 },
        minorSplitLine: { show: true, lineStyle: { color: c.minor, width: 1 } } },
      yAxis: units.map((u, i) => ({ type: 'value', scale: true, position: i === 0 ? 'left' : 'right',
        name: `${yNames?.[u] ?? tx('Giá trị')} (${u})`, nameLocation: 'middle', nameRotate: i === 0 ? 90 : -90, nameGap: 56,
        nameTextStyle: { color: c.text, fontWeight: 600, fontSize: 12 },
        axisLabel: { color: c.axis, formatter: (v: number) => v.toLocaleString(undefined, { maximumFractionDigits: 3 }) }, axisLine: { show: true, lineStyle: { color: c.frame } },
        splitLine: { show: i === 0, lineStyle: { color: c.major, width: 1 } }, minorTick: { show: i === 0, splitNumber: 5 },
        minorSplitLine: { show: i === 0, lineStyle: { color: c.minor, width: 1 } } })),
      dataZoom: [{ type: 'inside' }, { type: 'slider', height: 16, bottom: 6 }],
      series: out,
    })
    const ro = new ResizeObserver(() => chart.resize())
    ro.observe(el.current)
    return () => { ro.disconnect(); chart.dispose() }
  }, [series, tz, dark])
  return <div ref={el} className="chart" role="img" aria-label={series.map(s => s.label).join(', ')} />
}
