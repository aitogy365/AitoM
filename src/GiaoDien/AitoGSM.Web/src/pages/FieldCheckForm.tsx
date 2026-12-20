import { useEffect, useState } from 'react'
import { ErrorBox, Modal, NumField } from '../ui'
import { Icon } from '../icons'
import { tx } from '../lang/tx'
import { api } from '../api'
import { notify } from '../actions'

export interface FieldCheckData { value: number | null; note: string; files: File[] }

/**
 * Phiếu «Ghi kiểm tra hiện trường» DÙNG CHUNG (hồ sơ giao diện v3 – 4.1 (34) và 4.3 (30) «cùng tên, cùng phiếu»): ảnh hiện trường, số đọc cầm tay, ghi chú.
 * Nơi gọi quyết định lưu vào đâu (hồ sơ cảnh báo hay sự kiện an toàn đập) qua onSave. Ảnh: tối đa 10 tệp, mỗi tệp ≤ 8 MB.
 */
export function FieldCheckDialog({ title, unit, onClose, onSave }: { title: string; unit?: string | null; onClose: () => void; onSave: (d: FieldCheckData) => Promise<void> }) {
  const [value, setValue] = useState(''), [note, setNote] = useState('')
  const [files, setFiles] = useState<File[]>([])
  const [urls, setUrls] = useState<string[]>([])
  const [error, setError] = useState<unknown>(null), [busy, setBusy] = useState(false)
  useEffect(() => {
    const u = files.map(f => URL.createObjectURL(f)); setUrls(u)
    return () => u.forEach(x => URL.revokeObjectURL(x))
  }, [files])
  const v = value.trim() === '' ? null : Number(value.replace(',', '.'))
  const tooBig = files.some(f => f.size > 8 * 1024 * 1024)
  const ok = !busy && !tooBig && files.length <= 10 && (v == null || Number.isFinite(v)) && (v != null || note.trim() !== '' || files.length > 0)
  return <Modal title={title} onClose={onClose} dirty={value !== '' || note !== '' || files.length > 0}>
    <form className="fc-form" onSubmit={async e => {
      e.preventDefault(); if (!ok) return
      setBusy(true); setError(null)
      try { await onSave({ value: v, note: note.trim(), files }) } catch (x) { setError(x) } finally { setBusy(false) }
    }}>
      <div className="field">
        <span className="field-label">{tx('Ảnh hiện trường')}</span>
        <div className="fc-photos">
          {urls.map((u, i) => <figure key={u} className="fc-photo"><img src={u} alt={files[i]?.name ?? ''} />
            <button type="button" className="icon" aria-label={tx('Bỏ ảnh')} onClick={() => setFiles(fs => fs.filter((_, j) => j !== i))}><Icon name="X" size={14} /></button></figure>)}
          {files.length < 10 && <label className="fc-add"><Icon name="Plus" />{tx('Thêm ảnh')}
            <input type="file" accept="image/*" capture="environment" multiple onChange={e => { const l = Array.from(e.target.files ?? []); e.target.value = ''; setFiles(fs => [...fs, ...l].slice(0, 10)) }} /></label>}
        </div>
        {tooBig && <span className="err-text small">{tx('Mỗi ảnh tối đa 8 MB.')}</span>}
      </div>
      <NumField label={tx('Số đọc cầm tay')} unit={unit ?? undefined} value={value} onChange={setValue} />
      <label>{tx('Ghi chú')}<textarea rows={3} value={note} maxLength={2000} onChange={e => setNote(e.target.value)} placeholder={tx('Tình trạng đầu đo, hiện trường, ảnh đã chụp…')} /></label>
      <ErrorBox error={error} />
      <div className="actions"><button type="button" onClick={onClose}>{tx('Hủy')}</button>
        <button type="submit" className="primary" disabled={!ok}><Icon name="Save" />{tx('Lưu')}</button></div>
    </form>
  </Modal>
}

/** Lưu phiếu kiểm tra hiện trường vào hồ sơ cảnh báo: số đọc + ghi chú rồi tải từng ảnh (dùng chung với Dam Safe 4.3). */
export async function saveAlarmFieldCheck(a: { episodeId: string; unit: string | null }, f: { value: number | null; note: string; files: File[] }) {
  const note = f.note || (f.files.length ? tx('Ảnh hiện trường') : '')
  const r = await api.alarmFieldCheck(a.episodeId, { checkedAt: null, value: f.value, unit: a.unit, note })
  for (const file of f.files) await api.alarmFieldCheckPhoto(a.episodeId, r.checkId, file)
  notify(f.files.length ? tx('Đã lưu kiểm tra hiện trường kèm {a} ảnh.', { a: f.files.length }) : tx('Đã lưu kiểm tra hiện trường.'))
}
