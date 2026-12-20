import { useEffect, useRef, useState } from 'react'
import { tx } from '../lang/tx'
import { Icon } from '../icons'

export interface DrawItem { id: string; label: string; on: boolean; group?: string }

/**
 * «Vẽ thêm đại lượng» (hồ sơ v3 – 3.1, mục 43): nút plus trên thanh thời gian mở danh sách đánh dấu – mực nước hồ, nhiệt độ, mưa…
 * vẽ lên trục phải để đối chiếu; tối đa `max` đại lượng phụ (mặc định 2) – đủ thì các mục chưa chọn bị khóa.
 */
export function DrawMore({ items, note, onToggle, max = 2 }: { items: DrawItem[]; note?: string | null; onToggle: (id: string) => void; max?: number }) {
  const [open, setOpen] = useState(false)
  const box = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (!open) return
    const off = (e: MouseEvent) => { if (box.current && !box.current.contains(e.target as Node)) setOpen(false) }
    document.addEventListener('mousedown', off); return () => document.removeEventListener('mousedown', off)
  }, [open])
  const on = items.filter(x => x.on)
  const full = on.length >= max
  const groups = [...new Set(items.map(x => x.group ?? ''))]
  return <div className="dh-draw" ref={box}>
    <button type="button" className={'dh-draw-btn' + (on.length ? ' on' : '')} aria-expanded={open} onClick={() => setOpen(o => !o)}>
      <Icon name="Plus" />{tx('Vẽ thêm đại lượng')}{on.length > 0 && <span className="dh-draw-n">{on.length}</span>}</button>
    {open && <div className="dh-draw-pop" role="dialog" aria-label={tx('Vẽ thêm đại lượng')}>
      {items.length === 0 ? <p className="muted small">{note ?? tx('Không có đại lượng khác để vẽ thêm.')}</p> : <>
        {groups.map(g => <div key={g} className="dh-draw-group">
          {g && <div className="dh-draw-gh">{g}</div>}
          {items.filter(x => (x.group ?? '') === g).map(x => <label key={x.id} className="dh-set-row">
            <input type="checkbox" checked={x.on} disabled={!x.on && full} onChange={() => onToggle(x.id)} /> {x.label}</label>)}
        </div>)}
        <p className="muted small">{tx('Tối đa {a} đại lượng phụ, vẽ trên trục phải.', { a: max })}</p>
        {note && <p className="muted small">{note}</p>}
      </>}
    </div>}
  </div>
}
