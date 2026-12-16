import { useEffect, useRef, useState } from 'react'
import { tx } from './lang/tx'

// Cài đặt biểu đồ màn hình Dữ liệu – tách khỏi DataChart (ECharts) để thẻ Bảng / Phân tích không phải tải thư viện biểu đồ.
export interface DSettings { smooth: boolean; dots: boolean; area: boolean; zero: boolean; width: number }
// C3 (BC 16/12/2026): làm trơn (spline) vẽ ra giá trị không đo được và có thể vượt cực trị thật → mặc định TẮT
export const DEFAULT_SETTINGS: DSettings = { smooth: false, dots: true, area: false, zero: false, width: 2 }
const KEY = 'aito.du-lieu.bieu-do.v2' // v2 (16/12/2026): đặt lại mặc định làm trơn = tắt cho mọi người dùng (C3)
export function loadSettings(): DSettings {
  try { const { smooth, dots, area, zero, width } = { ...DEFAULT_SETTINGS, ...(JSON.parse(localStorage.getItem(KEY) ?? '{}') as Partial<DSettings>) }; return { smooth, dots, area, zero, width } }
  catch { return DEFAULT_SETTINGS }
}
/** Hiện/ẩn đường mực nước hồ (chủ dự án 04/12/2026: mặc định ẨN – bật bằng nút 💧 trên dòng «Vẽ thêm»); nhớ riêng, không theo cài đặt cũ đã lưu. */
const RES_KEY = 'aito.du-lieu.muc-nuoc-ho'
export function loadShowReservoir(): boolean { try { return localStorage.getItem(RES_KEY) === '1' } catch { return false } }
export function saveShowReservoir(on: boolean) { try { localStorage.setItem(RES_KEY, on ? '1' : '0') } catch { /* trình duyệt chặn lưu */ } }
export function saveSettings(s: DSettings) { try { localStorage.setItem(KEY, JSON.stringify(s)) } catch { /* trình duyệt chặn lưu */ } }

// Bảng màu đã kiểm (dataviz) cho tới 10 chuỗi chính; mực nước hồ luôn một màu xanh nước nhạt riêng, không trùng chuỗi chính.
/** Bảng cài đặt biểu đồ (mở bằng nút ⚙): mỗi thay đổi áp dụng ngay và nhớ cho lần sau. */
export function ChartSettings({ value, onChange, open: openP, onOpenChange }: { value: DSettings; onChange: (s: DSettings) => void
  /** Điều khiển từ ngoài (mở bằng biểu tượng ⚙ trong nhóm công cụ của biểu đồ) – khi đó không vẽ nút riêng. */ open?: boolean; onOpenChange?: (o: boolean) => void }) {
  const [openS, setOpenS] = useState(false)
  const controlled = openP !== undefined
  const open = controlled ? openP : openS
  const setOpen = (o: boolean | ((x: boolean) => boolean)) => { const v = typeof o === 'function' ? o(open) : o; if (controlled) onOpenChange?.(v); else setOpenS(v) }
  const box = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (!open) return
    const off = (e: MouseEvent) => { if (box.current && !box.current.contains(e.target as Node)) setOpen(false) }
    document.addEventListener('mousedown', off); return () => document.removeEventListener('mousedown', off)
  }, [open])
  const set = (p: Partial<DSettings>) => { const n = { ...value, ...p }; onChange(n); saveSettings(n) }
  const chk = (k: keyof DSettings, label: string) => <label className="dh-set-row"><input type="checkbox" checked={!!value[k]}
    onChange={e => set({ [k]: e.target.checked } as Partial<DSettings>)} /> {label}</label>
  return <div className={'dh-set' + (controlled ? ' dh-set-float' : '')} ref={box}>
    {!controlled && <button type="button" className="small" aria-expanded={open} onClick={() => setOpen(o => !o)} title={tx('Cài đặt biểu đồ')} aria-label={tx('Cài đặt biểu đồ')}>⚙</button>}
    {open && <div className="dh-set-pop" role="dialog" aria-label={tx('Cài đặt biểu đồ')}>
      {chk('smooth', tx('Đường nối làm trơn'))}
      {chk('dots', tx('Hiện chấm điểm đo'))}
      {chk('area', tx('Tô nền dưới đường (một cảm biến)'))}
      {chk('zero', tx('Trục giá trị bắt đầu từ 0'))}
      <label className="dh-set-row">{tx('Độ dày nét')}
        <input type="range" min={1} max={4} step={0.5} value={value.width} onChange={e => set({ width: Number(e.target.value) })} aria-label={tx('Độ dày nét')} /></label>
      <button type="button" className="small" onClick={() => set(DEFAULT_SETTINGS)}>{tx('Mặc định')}</button>
    </div>}
  </div>
}
