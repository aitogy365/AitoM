import { useEffect, useState, type FormEvent } from 'react'
import { api, type TrashKind } from './api'
import { tx } from './lang/tx'
import { ErrorBox, Modal } from './ui'
import { TimezoneSelect } from './muiGio'

/**
 * Thao tác chung toàn dự án (QĐ 24/11/2026): thông báo kèm "Hoàn tác" sau mỗi thao tác, nút Xóa (vào Thùng rác), hộp sửa nhanh.
 */
interface Note { id: number; text: string; undo?: () => Promise<void>; error?: boolean }
let seq = 0
const listeners = new Set<(n: Note) => void>()

/** Hiện thông báo dưới đáy màn hình; có undo → nút "Hoàn tác" (khoảng 12 giây). */
export function notify(text: string, undo?: () => Promise<void>) {
  const n: Note = { id: ++seq, text, undo }
  listeners.forEach(l => l(n))
}

export function UndoHost() {
  const [notes, setNotes] = useState<Note[]>([])
  useEffect(() => {
    const on = (n: Note) => {
      setNotes(x => [...x.slice(-2), n])
      setTimeout(() => setNotes(x => x.filter(y => y.id !== n.id)), n.undo ? 12000 : 5000)
    }
    listeners.add(on)
    return () => { listeners.delete(on) }
  }, [])
  if (notes.length === 0) return null
  return <div className="toasts" role="status">{notes.map(n => <div key={n.id} className={'toast' + (n.error ? ' err' : '')}>
    <span>{n.text}</span>
    {n.undo && <button type="button" className="small" onClick={async () => {
      setNotes(x => x.filter(y => y.id !== n.id))
      try { await n.undo!(); notify(tx('Đã hoàn tác.')) } catch (e) { setNotes(x => [...x, { id: ++seq, text: e instanceof Error ? e.message : String(e), error: true }]) }
    }}>{tx('Hoàn tác')}</button>}
    <button type="button" className="icon" aria-label={tx('Đóng')} onClick={() => setNotes(x => x.filter(y => y.id !== n.id))}>×</button>
  </div>)}</div>
}

/** Xóa vào Thùng rác (có hỏi xác nhận) rồi báo kèm Hoàn tác (khôi phục). */
export async function trashWithUndo(kind: TrashKind, id: string, label: string, after: () => Promise<void> | void, requireCode?: string): Promise<boolean> {
  if (requireCode) {
    // C7 (BC 16/12): đối tượng lớn (dự án) – phải gõ lại đúng mã mới xóa, tránh xóa nhầm vì nút sát dòng khác
    const typed = window.prompt(tx('Gõ lại mã "{a}" để xác nhận xóa. Đối tượng vào Thùng rác và khôi phục được; số liệu đo gốc không bị xóa.', { a: requireCode }))
    if (typed == null) return false
    if (typed.trim() !== requireCode) { notify(tx('Mã không khớp – chưa xóa.')); return false }
  } else if (!window.confirm(tx('Xóa "{a}"? Đối tượng vào Thùng rác và khôi phục được. Số liệu đo gốc không bị xóa.', { a: label }))) return false
  const r = await api.trash(kind, id)
  await after()
  notify(tx('Đã xóa "{a}" – vào Thùng rác.', { a: label }), async () => { await api.restore(r.trashId); await after() })
  return true
}

export function DeleteButton({ kind, id, label, after, onError }: { kind: TrashKind; id: string; label: string; after: () => Promise<void> | void; onError: (e: unknown) => void }) {
  return <button type="button" className="small danger" onClick={async e => {
    e.stopPropagation()
    try { await trashWithUndo(kind, id, label, after) } catch (x) { onError(x) }
  }}>{tx('Xóa')}</button>
}

/** Hộp sửa nhanh các trường văn bản (khách hàng, dự án, tài khoản…). Lưu xong báo kèm Hoàn tác (ghi lại giá trị cũ). */
export function EditDialog({ title, fields, onSave, onClose }: { title: string; fields: { key: string; label: string; value: string; required?: boolean; timezone?: boolean }[]
  onSave: (v: Record<string, string>) => Promise<void>; onClose: () => void }) {
  const init = Object.fromEntries(fields.map(f => [f.key, f.value]))
  const [v, setV] = useState<Record<string, string>>(init)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const dirty = fields.some(f => v[f.key] !== f.value)
  return <Modal title={title} onClose={onClose} dirty={dirty}>
    <form onSubmit={async (e: FormEvent) => {
      e.preventDefault(); setBusy(true); setError(null)
      try {
        await onSave(v); onClose()
        notify(tx('Đã lưu.'), async () => { await onSave(init) })
      } catch (x) { setError(x) } finally { setBusy(false) }
    }}>
      {fields.map(f => <label key={f.key}>{f.label}{f.timezone
        ? <TimezoneSelect value={v[f.key]} required={f.required ?? true} onChange={x => setV({ ...v, [f.key]: x })} />
        : <input value={v[f.key]} required={f.required ?? true} onChange={e => setV({ ...v, [f.key]: e.target.value })} />}</label>)}
      <ErrorBox error={error} />
      <div className="actions"><button type="button" onClick={onClose}>{tx('Hủy')}</button><button className="primary" disabled={busy || !dirty}>{tx('Lưu')}</button></div>
    </form>
  </Modal>
}

// ======================================================================= Menu chuột phải (QĐ 24/11/2026: chọn dòng hoặc chuột phải → thao tác)
export interface MenuItem { label: string; onClick: () => void | Promise<void>; danger?: boolean; hidden?: boolean }
let openMenu: ((m: { x: number; y: number; items: MenuItem[] } | null) => void) | null = null

/** Mở menu thao tác tại vị trí chuột (chuột phải) hoặc dưới phần tử (nút ⋯). */
export function showMenu(x: number, y: number, items: MenuItem[]) { openMenu?.({ x, y, items: items.filter(i => !i.hidden) }) }

export function ContextMenuHost() {
  const [m, setM] = useState<{ x: number; y: number; items: MenuItem[] } | null>(null)
  useEffect(() => {
    openMenu = setM
    const close = () => setM(null)
    const key = (e: KeyboardEvent) => { if (e.key === 'Escape') close() }
    window.addEventListener('mousedown', close); window.addEventListener('scroll', close, true); window.addEventListener('resize', close); window.addEventListener('keydown', key)
    return () => { openMenu = null; window.removeEventListener('mousedown', close); window.removeEventListener('scroll', close, true); window.removeEventListener('resize', close); window.removeEventListener('keydown', key) }
  }, [])
  if (!m) return null
  const left = Math.min(m.x, window.innerWidth - 220), top = Math.min(m.y, window.innerHeight - m.items.length * 36 - 16)
  return <div className="ctx-menu" role="menu" style={{ left, top }} onMouseDown={e => e.stopPropagation()}>
    {m.items.map((i, k) => <button key={k} type="button" role="menuitem" className={i.danger ? 'danger' : ''} onClick={() => { setM(null); void i.onClick() }}>{i.label}</button>)}
  </div>
}
