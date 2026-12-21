import { useCallback, useEffect, useState } from 'react'
import { api, type ThuDenItem } from '../api'
import { tx } from '../lang/tx'
import { ErrorBox } from '../ui'

const fmt = (iso: string) => new Date(iso).toLocaleString()

/**
 * Cài đặt › Thư đến (WEB-06): thư khách gửi vào hộp Gmail của hệ thống. Chỉ đọc – không đánh dấu đã đọc, không xóa, không trả lời trên Gmail.
 * Chỉ quản trị AITOGY xem được (máy chủ kiểm tra quyền).
 */
export function ThuDenPage() {
  const [items, setItems] = useState<ThuDenItem[] | null>(null)
  const [error, setError] = useState<unknown>(null)
  const load = useCallback(async () => { try { setItems(await api.thuDen()); setError(null) } catch (e) { setError(e) } }, [])
  useEffect(() => { void load() }, [load])
  return <>
    <p className="muted small">{tx('Thư gửi tới hộp Gmail của hệ thống (chỉ đọc). Hệ thống không đánh dấu đã đọc, không xóa và không trả lời thư trên Gmail.')} <button className="small" onClick={() => void load()}>{tx('Tải lại')}</button></p>
    <ErrorBox error={error} />
    <section className="card">
      {items?.length === 0 && <p className="muted">{tx('Chưa có thư nào.')}</p>}
      {items && items.length > 0 && <div className="scroll"><table className="grid">
        <thead><tr><th>{tx('Nhận lúc')}</th><th>{tx('Người gửi')}</th><th>{tx('Tiêu đề')}</th><th>{tx('Nội dung')}</th><th>{tx('Đính kèm')}</th></tr></thead>
        <tbody>{items.map(t => <tr key={t.thuDenId}>
          <td className="small nowrap">{fmt(t.receivedAt)}</td>
          <td><b>{t.fromName ?? t.fromAddress}</b>{t.fromName && <div className="muted small">{t.fromAddress}</div>}</td>
          <td>{t.subject}</td>
          <td className="small muted">{t.snippet ?? ''}</td>
          <td>{t.hasAttachments ? tx('Có') : tx('Không')}</td>
        </tr>)}</tbody></table></div>}
    </section>
  </>
}
