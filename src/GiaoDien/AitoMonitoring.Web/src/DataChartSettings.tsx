import { useEffect, useRef, useState } from 'react'
import { tx } from './lang/tx'

// Cài đặt biểu đồ màn hình Dữ liệu – tách khỏi DataChart (ECharts) để thẻ Bảng / Phân tích không phải tải thư viện biểu đồ.
export interface DSettings { smooth: boolean; dots: boolean; area: boolean; zero: boolean; reservoir: boolean; width: number }
export const DEFAULT_SETTINGS: DSettings = { smooth: true, dots: true, area: false, zero: false, reservoir: true, width: 2 }
const KEY = 'aito.du-lieu.bieu-do'
export function loadSettings(): DSettings {
  try { return { ...DEFAULT_SETTINGS, ...(JSON.parse(localStorage.getItem(KEY) ?? '{}') as Partial<DSettings>) } } catch { return DEFAULT_SETTINGS }
}
export function saveSettings(s: DSettings) { try { localStorage.setItem(KEY, JSON.stringify(s)) } catch { /* trình duyệt chặn lưu */ } }

// Bảng màu đã kiểm (dataviz) cho tới 10 chuỗi chính; mực nước hồ luôn một màu xanh nước nhạt riêng, không trùng chuỗi chính.
/** Bảng cài đặt biểu đồ (mở bằng nút ⚙): mỗi thay đổi áp dụng ngay và nhớ cho lần sau. */
export function ChartSettings({ value, onChange, hasReservoir }: { value: DSettings; onChange: (s: DSettings) => void; hasReservoir: boolean }) {
  const [open, setOpen] = useState(false)
  const box = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (!open) return
    const off = (e: MouseEvent) => { if (box.current && !box.current.contains(e.target as Node)) setOpen(false) }
    document.addEventListener('mousedown', off); return () => document.removeEventListener('mousedown', off)
  }, [open])
  const set = (p: Partial<DSettings>) => { const n = { ...value, ...p }; onChange(n); saveSettings(n) }
  const chk = (k: keyof DSettings, label: string, disabled = false) => <label className="dh-set-row"><input type="checkbox" checked={!!value[k]} disabled={disabled}
    onChange={e => set({ [k]: e.target.checked } as Partial<DSettings>)} /> {label}</label>
  return <div className="dh-set" ref={box}>
    <button type="button" className="small" aria-expanded={open} onClick={() => setOpen(o => !o)} title={tx('Cài đặt biểu đồ')} aria-label={tx('Cài đặt biểu đồ')}>⚙</button>
    {open && <div className="dh-set-pop" role="dialog" aria-label={tx('Cài đặt biểu đồ')}>
      {chk('smooth', tx('Đường nối làm trơn'))}
      {chk('dots', tx('Hiện chấm điểm đo'))}
      {chk('area', tx('Tô nền dưới đường (một cảm biến)'))}
      {chk('zero', tx('Trục giá trị bắt đầu từ 0'))}
      {chk('reservoir', tx('Hiện mực nước hồ (trục phải)'), !hasReservoir)}
      <label className="dh-set-row">{tx('Độ dày nét')}
        <input type="range" min={1} max={4} step={0.5} value={value.width} onChange={e => set({ width: Number(e.target.value) })} aria-label={tx('Độ dày nét')} /></label>
      <button type="button" className="small" onClick={() => set(DEFAULT_SETTINGS)}>{tx('Mặc định')}</button>
    </div>}
  </div>
}
