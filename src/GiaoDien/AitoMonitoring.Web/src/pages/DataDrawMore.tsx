import { useEffect, useRef, useState } from 'react'
import { tx } from '../lang/tx'

export interface DrawItem { id: string; label: string; on: boolean; group?: string }

/**
 * «Vẽ thêm» dạng CHECK LIST (chủ dự án 04/12/2026, check.docx): một nút mở danh sách đánh dấu – đại lượng khác của điểm đo đang xem
 * (nhiệt độ, tần số Hz…) và đường tham chiếu (mực nước hồ); tích / bỏ tích thì đồ thị cập nhật ngay. Thay hàng nút rời rạc trước đây.
 */
export function DrawMore({ items, note, onToggle }: { items: DrawItem[]; note?: string | null; onToggle: (id: string) => void }) {
  const [open, setOpen] = useState(false)
  const box = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (!open) return
    const off = (e: MouseEvent) => { if (box.current && !box.current.contains(e.target as Node)) setOpen(false) }
    document.addEventListener('mousedown', off); return () => document.removeEventListener('mousedown', off)
  }, [open])
  const on = items.filter(x => x.on)
  const groups = [...new Set(items.map(x => x.group ?? ''))]
  return <div className="dh-draw" ref={box}>
    <button type="button" className={'dh-draw-btn' + (on.length ? ' on' : '')} aria-expanded={open} onClick={() => setOpen(o => !o)}>
      {tx('Vẽ thêm')}{on.length > 0 && <span className="dh-draw-n">{on.length}</span>} <span aria-hidden="true">▾</span></button>
    {on.length > 0 && <span className="dh-draw-sel muted small">{on.map(x => x.label).join(' · ')}</span>}
    {open && <div className="dh-draw-pop" role="dialog" aria-label={tx('Vẽ thêm')}>
      {items.length === 0 ? <p className="muted small">{note ?? tx('Điểm đo không có đại lượng khác để vẽ thêm.')}</p> : <>
        {groups.map(g => <div key={g} className="dh-draw-group">
          {g && <div className="dh-draw-gh">{g}</div>}
          {items.filter(x => (x.group ?? '') === g).map(x => <label key={x.id} className="dh-set-row">
            <input type="checkbox" checked={x.on} onChange={() => onToggle(x.id)} /> {x.label}</label>)}
        </div>)}
        {note && <p className="muted small">{note}</p>}
      </>}
    </div>}
  </div>
}
