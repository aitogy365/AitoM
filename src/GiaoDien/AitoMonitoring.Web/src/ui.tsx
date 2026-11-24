import { useEffect, useRef, useState, type ReactNode } from 'react'
import { ApiError } from './api'
import { useT } from './i18n'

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

export function Modal({ title, onClose, children, wide }: { title: string; onClose: () => void; children: ReactNode; wide?: boolean }) {
  const ref = useRef<HTMLDialogElement>(null)
  useEffect(() => { ref.current?.showModal() }, [])
  return (
    <dialog ref={ref} className={'modal' + (wide ? ' wide' : '')} onClose={onClose} onCancel={onClose}>
      <header><h3>{title}</h3><button type="button" className="icon" aria-label="close" onClick={onClose}>×</button></header>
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
