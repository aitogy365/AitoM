import { useEffect, useRef } from 'react'
import { tx } from './lang/tx'
import { Icon } from './icons'

// Cài đặt biểu đồ màn hình Dữ liệu – tách khỏi DataChart (ECharts) để thẻ Bảng / Phân tích không phải tải thư viện biểu đồ.
// GD-v3 3.1 (mục 45): hiện ngưỡng · hiện điểm đo · làm trơn (mặc định TẮT, khi bật có nhãn «đã làm trơn»).
export interface DSettings { thresholds: boolean; smooth: boolean; dots: boolean; area: boolean; zero: boolean; width: number }
// C3 (BC 16/12/2026): làm trơn (spline) vẽ ra giá trị không đo được và có thể vượt cực trị thật → mặc định TẮT
export const DEFAULT_SETTINGS: DSettings = { thresholds: true, smooth: false, dots: true, area: false, zero: false, width: 2 }
const KEY = 'aito.du-lieu.bieu-do.v2' // v2 (16/12/2026): đặt lại mặc định làm trơn = tắt cho mọi người dùng (C3)
export function loadSettings(): DSettings {
  try {
    const { thresholds, smooth, dots, area, zero, width } = { ...DEFAULT_SETTINGS, ...(JSON.parse(localStorage.getItem(KEY) ?? '{}') as Partial<DSettings>) }
    return { thresholds, smooth, dots, area, zero, width }
  } catch { return DEFAULT_SETTINGS }
}
export function saveSettings(s: DSettings) { try { localStorage.setItem(KEY, JSON.stringify(s)) } catch { /* trình duyệt chặn lưu */ } }

/** Nút «Cài đặt biểu đồ» (sliders-horizontal) + bảng cài đặt: mỗi thay đổi áp dụng ngay và nhớ cho lần sau. */
export function ChartSettings({ value, onChange, open, onOpenChange }: { value: DSettings; onChange: (s: DSettings) => void; open: boolean; onOpenChange: (o: boolean) => void }) {
  const box = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (!open) return
    const off = (e: MouseEvent) => { if (box.current && !box.current.contains(e.target as Node)) onOpenChange(false) }
    document.addEventListener('mousedown', off); return () => document.removeEventListener('mousedown', off)
  }, [open, onOpenChange])
  const set = (p: Partial<DSettings>) => { const n = { ...value, ...p }; onChange(n); saveSettings(n) }
  const chk = (k: keyof DSettings, label: string) => <label className="dh-set-row"><input type="checkbox" checked={!!value[k]}
    onChange={e => set({ [k]: e.target.checked } as Partial<DSettings>)} /> {label}</label>
  return <div className="dh-set" ref={box}>
    <button type="button" className={'dh3-iconbtn' + (open ? ' on' : '')} aria-expanded={open} onClick={() => onOpenChange(!open)} title={tx('Cài đặt biểu đồ')} aria-label={tx('Cài đặt biểu đồ')}>
      <Icon name="SlidersHorizontal" size={18} /></button>
    {open && <div className="dh-set-pop" role="dialog" aria-label={tx('Cài đặt biểu đồ')}>
      {chk('thresholds', tx('Hiện ngưỡng'))}
      {chk('dots', tx('Hiện điểm đo'))}
      {chk('smooth', tx('Làm trơn'))}
      {chk('area', tx('Tô nền dưới đường (một cảm biến)'))}
      {chk('zero', tx('Trục giá trị bắt đầu từ 0'))}
      <label className="dh-set-row">{tx('Độ dày nét')}
        <input type="range" min={1} max={4} step={0.5} value={value.width} onChange={e => set({ width: Number(e.target.value) })} aria-label={tx('Độ dày nét')} /></label>
      <button type="button" className="small" onClick={() => set(DEFAULT_SETTINGS)}>{tx('Mặc định')}</button>
    </div>}
  </div>
}
