import { useEffect, useState } from 'react'
import { api, type SeriesRes } from '../api'
import { tx } from '../lang/tx'
import { TimezoneSelect } from '../muiGio'
import { Icon } from '../icons'
import { tenTep, tomTatXuat } from '../dulieu'

/**
 * Ngăn «Xuất dữ liệu» bên phải – hồ sơ giao diện v3 (3.2, mục 37–47; 3.1 mục 17 mở cùng ngăn):
 * Excel (mỗi cảm biến một trang, mặc định) · CSV (dấu chấm thập phân) · Ảnh biểu đồ (PNG – khóa các ô nội dung).
 * Nội dung: Giá trị kỹ thuật (bắt buộc) · Số đọc gốc và hệ số hiệu chuẩn · Cột chất lượng · Gồm số liệu bị loại (mặc định tắt). Múi giờ ghi ở trang đầu tệp.
 * Dòng tóm tắt «n cảm biến · n dòng · khoảng (giờ dự án)»; tên tệp theo giờ dự án; máy chủ ghi nhật ký người xuất.
 */
export function ExportPanel({ project, projectCode, ids, from, to, tz, res, label, png, disabled, onClose, onError }: {
  project: string; projectCode: string; ids: string[]; from: string; to: string; tz: string; res: SeriesRes; label: (id: string) => string
  /** Ảnh PNG của biểu đồ đang xem (null khi không ở thẻ Biểu đồ). */ png: (() => string) | null
  disabled: boolean; onClose: () => void; onError: (e: unknown) => void }) {
  const [fmt, setFmt] = useState<'xlsx' | 'csv' | 'png'>('xlsx')
  const [raw, setRaw] = useState(true), [quality, setQuality] = useState(true), [rejected, setRejected] = useState(false)
  const [zone, setZone] = useState(tz)
  const [busy, setBusy] = useState(false)
  const [sums, setSums] = useState<{ n: number; bad: number; suspect?: number }[] | null>(null)
  useEffect(() => {
    setSums(null)
    if (disabled || ids.length === 0) return
    let off = false
    api.dataSummary(project, ids, from, to).then(r => { if (!off) setSums(r) }, () => { if (!off) setSums(null) })
    return () => { off = true }
  }, [project, ids.join(','), from, to, disabled]) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { if (fmt === 'png' && !png) setFmt('xlsx') }, [png, fmt])
  const rows = sums ? sums.reduce((a, s) => a + s.n + (s.suspect ?? 0) + (rejected ? s.bad : 0), 0) : null
  const locked = fmt === 'png'

  const run = async () => {
    setBusy(true)
    try {
      if (fmt === 'png') {
        const url = png?.()
        if (!url) throw new Error(tx('Biểu đồ chưa sẵn sàng – mở thẻ Biểu đồ rồi thử lại.'))
        const el = document.createElement('a'); el.href = url; el.download = tenTep(`${projectCode}-${ids.map(label).join('-')}`.slice(0, 80), from, to, tz, 'png'); el.click()
      } else {
        const q = new URLSearchParams({ ids: ids.join(','), from, to, res, format: fmt, raw: String(raw), quality: String(quality), rejected: String(rejected), tz: zone })
        const r = await fetch(`/api/v1/projects/${project}/data/export?${q}`, { credentials: 'same-origin' })
        if (!r.ok) throw new Error((await r.json().catch(() => null))?.detail ?? `HTTP ${r.status}`)
        const url = URL.createObjectURL(await r.blob())
        const el = document.createElement('a'); el.href = url; el.download = tenTep(projectCode, from, to, tz, fmt); el.click()
        setTimeout(() => URL.revokeObjectURL(url), 5000)
      }
      onClose()
    } catch (e) { onError(e) } finally { setBusy(false) }
  }

  return <aside className="card dh3-export" aria-label={tx('Xuất dữ liệu')}>
    <div className="dh3-export-h"><h3>{tx('Xuất dữ liệu')}</h3>
      <button type="button" className="dh3-iconbtn" onClick={onClose} aria-label={tx('Đóng')} title={tx('Đóng')}><Icon name="X" size={18} /></button></div>
    <fieldset><legend>{tx('Định dạng')}</legend>
      <label className="check"><input type="radio" name="dh3-xfmt" checked={fmt === 'xlsx'} onChange={() => setFmt('xlsx')} /> {tx('Excel (.xlsx) – mỗi cảm biến một trang')}</label>
      <label className="check"><input type="radio" name="dh3-xfmt" checked={fmt === 'csv'} onChange={() => setFmt('csv')} /> {tx('CSV – dấu chấm thập phân, cho phần mềm khác')}</label>
      <label className="check" title={png ? undefined : tx('Mở thẻ Biểu đồ để xuất ảnh.')}><input type="radio" name="dh3-xfmt" checked={fmt === 'png'} disabled={!png} onChange={() => setFmt('png')} /> {tx('Ảnh biểu đồ (PNG)')}</label>
    </fieldset>
    <fieldset disabled={locked}><legend>{tx('Nội dung')}</legend>
      <label className="check"><input type="checkbox" checked disabled /> {tx('Giá trị kỹ thuật')}</label>
      <label className="check"><input type="checkbox" checked={raw} onChange={e => setRaw(e.target.checked)} /> {tx('Số đọc gốc và hệ số hiệu chuẩn')}</label>
      <label className="check"><input type="checkbox" checked={quality} onChange={e => setQuality(e.target.checked)} /> {tx('Cột chất lượng')}</label>
      <label className="check"><input type="checkbox" checked={rejected} onChange={e => setRejected(e.target.checked)} /> {tx('Gồm số liệu bị loại')}</label>
    </fieldset>
    <label className={locked ? 'muted' : undefined}>{tx('Múi giờ')}<TimezoneSelect value={zone} required onChange={setZone} /></label>
    <p className="dh3-export-sum small">{locked ? tx('Ảnh biểu đồ đang xem · {a}', { a: tomTatXuat(ids.length, null, from, to, tz) })
      : `${tomTatXuat(ids.length, rows, from, to, tz)}. ${tx('Tệp ghi đơn vị, múi giờ và người xuất ở trang đầu.')}`}</p>
    <div className="dh3-export-act">
      <button type="button" onClick={onClose}>{tx('Hủy')}</button>
      <button type="button" className="primary" disabled={busy || disabled || ids.length === 0} onClick={() => void run()}><Icon name="Download" />{busy ? tx('Đang xuất…') : tx('Tải xuống')}</button>
    </div>
  </aside>
}
