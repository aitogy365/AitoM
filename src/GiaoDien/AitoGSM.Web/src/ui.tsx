import { useEffect, useRef, useState, type ReactNode } from 'react'
import { Icon } from './icons'
import { nextSort, sortArrow, type SortState } from './bang'
import { askConfirm } from './actions'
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
      if (dirtyRef.current) {
        // GD-1: hỏi bằng hộp trong trang – giữ lại bước lịch sử trong lúc hỏi; đồng ý thì đóng như bấm nút (bỏ bước đó)
        history.pushState({ ...(history.state ?? {}), aitoModal: mark }, '')
        void askConfirm(tx('Bỏ các thay đổi chưa lưu?'), { okLabel: tx('Bỏ thay đổi'), danger: true }).then(y => { if (y) closeRef.current() })
        return
      }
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
  const tryClose = async () => { if (dirtyRef.current && !await askConfirm(tx('Bỏ các thay đổi chưa lưu?'), { okLabel: tx('Bỏ thay đổi'), danger: true })) return; closeRef.current() }
  return (
    <dialog ref={ref} className={'modal' + (wide ? ' wide' : '')} onCancel={e => { e.preventDefault(); void tryClose() }}>
      <header><h3>{title}</h3><button type="button" className="icon" aria-label={tx('Đóng')} onClick={() => void tryClose()}>×</button></header>
      <div className="modal-body">{children}</div>
      {footer && <footer className="modal-foot">{footer}</footer>}
    </dialog>
  )
}

// ======================================================================= Chuẩn biểu mẫu (29/11/2026)
// GD-1 (hồ sơ giao diện v3 – 1.3): biểu tượng vẽ tay cũ thay bằng bộ Lucide nét 1,75 (icons.tsx); giữ tên cũ để các trang không phải sửa.
const ICONS: Record<string, string> = {
  sensor: 'Thermometer', formula: 'Sigma', coef: 'SlidersHorizontal', zero: 'Crosshair', alarm: 'TriangleAlert', pin: 'MapPin', fetch: 'Download',
  info: 'Info', logger: 'Cpu', link: 'Link2', project: 'Folder', assist: 'MessageCircleQuestion', back: 'ArrowLeft', next: 'ArrowRight', close: 'X', phone: 'Phone',
}
/** Biểu tượng của chuẩn biểu mẫu (Lucide, theo màu chữ). Tên lạ → coi là tên Lucide. */
export function Ico({ name, size = 16 }: { name: keyof typeof ICONS | string; size?: number }) {
  return <Icon name={ICONS[name] ?? name} size={size} />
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

/** GD-1 – tiêu đề cột bấm được: tăng → giảm → mặc định; mũi tên chỉ chiều đang sắp (bang.ts). */
export function SortTh({ k, s, onSort, children, className }: { k: string; s: SortState; onSort: (s: SortState) => void; children: ReactNode; className?: string }) {
  const on = s?.key === k
  return <th className={'sortable' + (className ? ' ' + className : '')} aria-sort={on ? (s!.dir === 'asc' ? 'ascending' : 'descending') : 'none'}
    onClick={() => onSort(nextSort(s, k))} title={tx('Bấm để sắp xếp')}>{children}{on && <span className="sort-arrow">{sortArrow(s, k)}</span>}</th>
}
