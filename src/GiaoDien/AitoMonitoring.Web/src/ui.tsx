import { useEffect, useRef, useState, type ReactNode } from 'react'
import { ApiError } from './api'
import { useT } from './i18n'
import { tx } from './lang/tx'

// Thành phần dùng chung (REQ-ARC-007): hộp lỗi, hộp thoại, nhãn trạng thái.

export function ErrorBox({ error }: { error: unknown }) {
  const t = useT()
  if (!error) return null
  if (error instanceof ApiError) {
    if (error.status === 0) return <div className="alert err">{t('networkError')}</div>
    return (
      <div className="alert err" role="alert">
        <div>{error.message}</div>
        {error.violations.length > 0 && <ul>{error.violations.map(v => <li key={v}>{v}</li>)}</ul>}
        {error.status >= 500 && error.correlationId && <div className="muted small">{t('errorRef')}: {error.correlationId}</div>}
      </div>
    )
  }
  return <div className="alert err">{String(error)}</div>
}

/**
 * Hộp thoại dùng chung. QĐ 24/11/2026: nút Back của trình duyệt đóng hộp thoại (mở = thêm một bước lịch sử), Esc đóng,
 * đang nhập dở (dirty) thì hỏi trước khi bỏ.
 */
/** Bước lùi lịch sử của hộp thoại vừa đóng – đã xong khi resolve. */
let pendingBack: Promise<void> = Promise.resolve()

export function Modal({ title, onClose, children, wide, dirty }: { title: string; onClose: () => void; children: ReactNode; wide?: boolean; dirty?: boolean }) {
  const ref = useRef<HTMLDialogElement>(null)
  const dirtyRef = useRef(dirty); dirtyRef.current = dirty
  const closeRef = useRef(onClose); closeRef.current = onClose
  useEffect(() => {
    ref.current?.showModal()
    const mark = `m${Date.now()}${Math.random()}`
    let open = true, listening = false
    const onPop = () => {
      if (!open) return
      if (dirtyRef.current && !window.confirm(tx('Bỏ các thay đổi chưa lưu?'))) { history.pushState({ ...(history.state ?? {}), aitoModal: mark }, ''); return }
      open = false; closeRef.current()
    }
    // Hộp thoại trước vừa đóng (history.back() chạy KHÔNG đồng bộ) → chờ bước lùi đó xong mới thêm bước lịch sử và nghe Back.
    // Trước 25/11: sự kiện lùi của hộp trước đóng nhầm hộp mới ngay khi vừa mở (vd. tạo tài khoản → "Mật khẩu tạm" hiện rồi tắt).
    void pendingBack.then(() => {
      if (!open) return
      history.pushState({ ...(history.state ?? {}), aitoModal: mark }, '')
      window.addEventListener('popstate', onPop); listening = true
    })
    return () => {
      if (listening) window.removeEventListener('popstate', onPop)
      // đóng bằng nút/lưu → bỏ bước lịch sử đã thêm (chỉ khi vẫn đang ở đúng bước đó, không quay ngược điều hướng khác)
      if (open && listening && history.state?.aitoModal === mark)
        pendingBack = new Promise<void>(res => {
          const done = () => { window.removeEventListener('popstate', done); clearTimeout(timer); res() }
          const timer = setTimeout(done, 500)
          window.addEventListener('popstate', done)
          history.back()
        })
      open = false
    }
  }, [])
  const tryClose = () => { if (dirtyRef.current && !window.confirm(tx('Bỏ các thay đổi chưa lưu?'))) return; closeRef.current() }
  return (
    <dialog ref={ref} className={'modal' + (wide ? ' wide' : '')} onCancel={e => { e.preventDefault(); tryClose() }}>
      <header><h3>{title}</h3><button type="button" className="icon" aria-label={tx('Đóng')} onClick={tryClose}>×</button></header>
      <div className="modal-body">{children}</div>
    </dialog>
  )
}

export function StatusTag({ status }: { status: string }) {
  const t = useT()
  return status === 'active'
    ? <span className="tag ok">{t('active')}</span>
    : <span className="tag off">{status === 'disabled' ? t('disabled') : status}</span>
}

/** Hiển thị mật khẩu tạm một lần, có nút sao chép. */
export function OneTimeSecret({ email, secret, onClose, title, warn }: { email: string; secret: string; onClose: () => void; title?: string; warn?: string }) {
  const t = useT()
  const [copied, setCopied] = useState(false)
  return (
    <Modal title={title ?? t('tempPasswordTitle')} onClose={onClose}>
      <p className="muted">{email}</p>
      <div className="secret"><code>{secret}</code>
        <button type="button" onClick={() => { void navigator.clipboard?.writeText(secret).then(() => setCopied(true)) }}>
          {copied ? t('copied') : t('copy')}
        </button>
      </div>
      <div className="alert warn">{warn ?? t('tempPasswordWarn')}</div>
      <div className="actions"><button type="button" className="primary" onClick={onClose}>{t('close')}</button></div>
    </Modal>
  )
}

/** Hỏi lý do (bắt buộc) trước thao tác có audit. */
export function ReasonDialog({ title, onSubmit, onClose, children }: { title: string; onSubmit: (reason: string) => Promise<void>; onClose: () => void; children?: ReactNode }) {
  const t = useT()
  const [reason, setReason] = useState('')
  const [error, setError] = useState<unknown>(null)
  const [busy, setBusy] = useState(false)
  return (
    <Modal title={title} onClose={onClose}>
      <form onSubmit={async e => {
        e.preventDefault()
        if (!reason.trim()) { setError(t('reasonRequired')); return }
        setBusy(true); setError(null)
        try { await onSubmit(reason.trim()); onClose() } catch (err) { setError(err) } finally { setBusy(false) }
      }}>
        {children}
        <label>{t('reason')}<input autoFocus value={reason} maxLength={500} onChange={e => setReason(e.target.value)} /></label>
        <ErrorBox error={error} />
        <div className="actions">
          <button type="button" onClick={onClose}>{t('cancel')}</button>
          <button type="submit" className="primary" disabled={busy}>{t('save')}</button>
        </div>
      </form>
    </Modal>
  )
}
