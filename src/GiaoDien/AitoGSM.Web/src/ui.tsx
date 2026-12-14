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

export function Modal({ title, onClose, children, wide, dirty, footer }: { title: string; onClose: () => void; children: ReactNode; wide?: boolean; dirty?: boolean
  /** Chân cố định của chuẩn biểu mẫu (29/11/2026): ghi chú trái – nút phải; nút gửi dùng thuộc tính form="…" */
  footer?: ReactNode }) {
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
      {footer && <footer className="modal-foot">{footer}</footer>}
    </dialog>
  )
}

// ======================================================================= Chuẩn biểu mẫu (29/11/2026)
const ICONS: Record<string, string> = {
  sensor: 'M12 2a3 3 0 0 1 3 3v7.1a5 5 0 1 1-6 0V5a3 3 0 0 1 3-3zm0 2a1 1 0 0 0-1 1v8.2l-.5.3a3 3 0 1 0 3 0l-.5-.3V5a1 1 0 0 0-1-1z',
  formula: 'M5 4h14v2H8.4l5 6-5 6H19v2H5v-1.6L10.8 12 5 5.6z',
  coef: 'M4 5h16v2H4zm0 6h10v2H4zm0 6h16v2H4zm13-7l3 2-3 2z',
  zero: 'M12 3a9 9 0 1 1 0 18 9 9 0 0 1 0-18zm0 2a7 7 0 1 0 0 14 7 7 0 0 0 0-14zm-1 3h2v5h4v2h-6z',
  alarm: 'M12 2l10 18H2zm0 4.2L5.4 18h13.2zM11 10h2v4h-2zm0 5h2v2h-2z',
  pin: 'M12 2a7 7 0 0 1 7 7c0 5-7 13-7 13S5 14 5 9a7 7 0 0 1 7-7zm0 4a3 3 0 1 0 0 6 3 3 0 0 0 0-6z',
  fetch: 'M12 3v9.6l3.3-3.3 1.4 1.4L11 16.4 5.3 10.7l1.4-1.4L10 12.6V3zM4 18h14v2H4z',
  info: 'M12 2a10 10 0 1 1 0 20 10 10 0 0 1 0-20zm-1 8v7h2v-7zm0-4v2h2V6z',
  logger: 'M4 5h16v14H4zm2 2v10h12V7zm2 2h3v2H8zm0 4h8v2H8z',
  link: 'M10.6 13.4a1 1 0 0 0 1.4 1.4l4.6-4.6a3 3 0 0 0-4.2-4.2L10 8.4l1.4 1.4 2.4-2.4a1 1 0 0 1 1.4 1.4zm2.8-2.8a1 1 0 0 0-1.4-1.4L7.4 13.8a3 3 0 0 0 4.2 4.2l2.4-2.4-1.4-1.4-2.4 2.4a1 1 0 0 1-1.4-1.4z',
  project: 'M3 6h7l2 2h9v11H3zm2 4v7h14v-7z',
  assist: 'M12 2a8 8 0 0 1 8 8c0 3-1.6 5.2-4 6.5V20l-4-2h-.1A8 8 0 1 1 12 2zm-1 4v2h2V6zm0 4v6h2v-6z',
  back: 'M15.4 7.4 14 6l-6 6 6 6 1.4-1.4-4.6-4.6z',
  next: 'M8.6 16.6 10 18l6-6-6-6-1.4 1.4 4.6 4.6z',
  close: 'M18.3 5.7 16.9 4.3 12 9.2 7.1 4.3 5.7 5.7l4.9 4.9-4.9 4.9 1.4 1.4 4.9-4.9 4.9 4.9 1.4-1.4-4.9-4.9z',
  phone: 'M6.6 10.8a15.1 15.1 0 0 0 6.6 6.6l2.2-2.2a1 1 0 0 1 1-.25 11.4 11.4 0 0 0 3.6.57 1 1 0 0 1 1 1V20a1 1 0 0 1-1 1A17 17 0 0 1 3 4a1 1 0 0 1 1-1h3.5a1 1 0 0 1 1 1c0 1.25.2 2.45.57 3.57a1 1 0 0 1-.25 1z',
}
/** Biểu tượng nét đơn của chuẩn biểu mẫu (SVG nội bộ, theo màu chữ). */
export function Ico({ name, size = 16 }: { name: keyof typeof ICONS | string; size?: number }) {
  return <svg className="ico" width={size} height={size} viewBox="0 0 24 24" aria-hidden="true"><path d={ICONS[name] ?? ICONS.info} fill="currentColor" fillRule="evenodd" /></svg>
}

/**
 * Nút điều hướng CHUẨN toàn dự án (chủ dự án 29/11/2026: "Tiếp, Quay lại, Đóng thiết kế chuẩn màu, mũi tên và nút cân đối"):
 * cùng chiều cao/độ rộng tối thiểu, mũi tên là biểu tượng (không phải ký tự), Tiếp = nút chính (mũi tên bên phải), Quay lại/Đóng = nút phụ (biểu tượng bên trái).
 */
export function NavButton({ kind, onClick, children, disabled, primary, small }: { kind: 'back' | 'next' | 'close'; onClick: () => void; children: ReactNode; disabled?: boolean
  primary?: boolean; small?: boolean }) {
  return <button type="button" className={'btn-nav btn-' + kind + (primary ?? kind === 'next' ? ' primary' : '') + (small ? ' small' : '')} disabled={disabled} onClick={onClick}>
    {kind !== 'next' && <Ico name={kind} size={18} />}<span>{children}</span>{kind === 'next' && <Ico name="next" size={18} />}</button>
}

/** Ô số thông minh: đơn vị nằm trong ô; nhận dấu phẩy thập phân; không phải số → viền đỏ + gợi ý. */
export function NumField({ label, unit, value, onChange, required, hint, className, title, placeholder }: { label: ReactNode; unit?: string; value: string
  onChange: (v: string) => void; required?: boolean; hint?: ReactNode; className?: string; title?: string; placeholder?: string }) {
  const v = value.trim()
  const bad = v !== '' && !Number.isFinite(Number(v.replace(',', '.')))
  return <label className={'field' + (className ? ' ' + className : '')} title={title}>
    <span className="field-label">{label}{required && <span className="req">*</span>}</span>
    <span className={'input-unit' + (bad ? ' bad' : '')}>
      <input className="num" inputMode="decimal" value={value} placeholder={placeholder} aria-invalid={bad || undefined}
        onChange={e => onChange(e.target.value)} onBlur={e => { const t = e.target.value.trim(); if (/^-?\d+,\d+$/.test(t)) onChange(t.replace(',', '.')) }} />
      {unit && <em>{unit}</em>}
    </span>
    {bad ? <span className="hint err-text">{tx('Nhập số (vd. 0.1345 hoặc -1.2E-6).')}</span> : hint && <span className="hint">{hint}</span>}
  </label>
}

export interface Tip { kind: 'todo' | 'err' | 'info' | 'ok'; text: string }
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
