import { useCallback, useEffect, useState } from 'react'
import { api, type TrashEntry, type TrashKind } from '../api'
import { notify } from '../actions'
import { msg, tx, type MsgRef } from '../lang/tx'
import { ErrorBox, Modal } from '../ui'

const KIND: Record<TrashKind, MsgRef> = {
  CUSTOMER: msg('Khách hàng'), PROJECT: msg('Dự án'), ACCOUNT: msg('Tài khoản'), DATALOGGER: msg('Datalogger'), SENSOR: msg('Cảm biến'),
  CHANNEL: msg('Số liệu trên kênh'), GATEWAY: msg('Gateway'), WORK_ORDER: msg('Phiếu bảo trì'), MAINTENANCE_PLAN: msg('Kế hoạch bảo trì'), ANALYSIS_RUN: msg('Phiên phân tích'), DRAWING: msg('Bản vẽ'),
}
const fmt = (iso: string) => new Date(iso).toLocaleString()

/**
 * Cài đặt › Thùng rác (QĐ 24/11/2026): đối tượng đã xóa nằm đây 30 ngày – Khôi phục về đúng trạng thái cũ, hoặc Xóa vĩnh viễn
 * (gõ đúng tên để xác nhận; tự sao lưu trước). C1 (R04, 16/12/2026): KHÔNG xóa số liệu đo gốc; không còn tự xóa sau 30 ngày.
 */
export function TrashPage() {
  const [items, setItems] = useState<TrashEntry[] | null>(null)
  const [purge, setPurge] = useState<TrashEntry | null>(null)
  const [error, setError] = useState<unknown>(null)
  const load = useCallback(async () => { try { setItems(await api.trashList()); setError(null) } catch (e) { setError(e) } }, [])
  useEffect(() => { void load() }, [load])
  return <>
    <p className="muted small">{tx('Đối tượng đã xóa nằm ở đây cho tới khi quản trị xóa vĩnh viễn, khôi phục được về đúng trạng thái cũ. Xóa vĩnh viễn chỉ xóa cấu hình (có sao lưu); số liệu đo gốc luôn được giữ lại. Hệ thống không tự xóa.')}</p>
    <ErrorBox error={error} />
    <section className="card">
      {items?.length === 0 && <p className="muted">{tx('Thùng rác trống.')}</p>}
      {items && items.length > 0 && <div className="scroll"><table className="grid">
        <thead><tr><th>{tx('Loại')}</th><th>{tx('Đối tượng')}</th><th>{tx('Xóa lúc')}</th><th></th></tr></thead>
        <tbody>{items.map(t => <tr key={t.trashId}>
          <td>{tx(KIND[t.kind])}</td>
          <td><b>{t.label}</b>{t.children > 0 && <div className="muted small">{tx('kèm {a} đối tượng con', { a: t.children })}</div>}</td>
          <td className="small">{fmt(t.deletedAt)}</td>
          <td className="nowrap">
            <button className="small primary" onClick={async () => {
              try {
                const r = await api.restore(t.trashId); await load()
                notify(r.warnings.length ? r.warnings.join(' ') : tx('Đã khôi phục "{a}".', { a: t.label }))
              } catch (e) { setError(e) }
            }}>{tx('Khôi phục')}</button>{' '}
            <button className="small danger" onClick={() => setPurge(t)}>{tx('Xóa vĩnh viễn')}</button>
          </td>
        </tr>)}</tbody></table></div>}
    </section>
    {purge && <PurgeDialog t={purge} onClose={() => setPurge(null)} onDone={async f => { setPurge(null); await load(); notify(f ? tx('Đã xóa vĩnh viễn. Bản sao lưu: {a}', { a: f }) : tx('Đã ghi đề nghị xóa vĩnh viễn – cần một quản trị khác vào Thùng rác và xác nhận lại.')) }} />}
  </>
}

function PurgeDialog({ t, onClose, onDone }: { t: TrashEntry; onClose: () => void; onDone: (file: string | null) => Promise<void> }) {
  const [confirm, setConfirm] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)
  return <Modal title={tx('Xóa vĩnh viễn')} onClose={onClose}>
    <form onSubmit={async e => {
      e.preventDefault(); setBusy(true); setError(null)
      try { const r = await api.purge(t.trashId, confirm); await onDone(r.backupFile ?? null) /* C1 phần 2: lần đầu chỉ ghi đề nghị */ } catch (x) { setError(x) } finally { setBusy(false) }
    }}>
      <p>{tx('Xóa HẲN "{a}" cùng mọi số liệu đo của nó. Không khôi phục lại được trên hệ thống (chỉ còn tệp sao lưu).', { a: t.label })}</p>
      {t.children > 0 && <p className="warn-text">{tx('Kèm {a} đối tượng con cũng bị xóa hẳn.', { a: t.children })}</p>}
      <label>{tx('Gõ đúng tên để xác nhận:')} <b className="mono">{t.label}</b><input value={confirm} onChange={e => setConfirm(e.target.value)} autoFocus /></label>
      <ErrorBox error={error} />
      <div className="actions"><button type="button" onClick={onClose}>{tx('Hủy')}</button>
        <button className="danger" disabled={busy || confirm.trim() !== t.label}>{tx('Xóa vĩnh viễn')}</button></div>
    </form>
  </Modal>
}
