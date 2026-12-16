import { useCallback, useEffect, useState } from 'react'
import { api, type Account, type AuditPage, type Customer, type IssuedPassword, type Lang, type Me, type Project, type Role } from '../api'
import { useT } from '../i18n'
import { ErrorBox, Ico, Modal, OneTimeSecret, ReasonDialog, StatusTag } from '../ui'
import { tx } from '../lang/tx'
import { DeleteButton, EditDialog } from '../actions'

/** Menu 17 – Hệ thống: 3 tab (REQ-SYS-002). Hiện triển khai tab Tài khoản & Quyền (REQ-SYS-005/006/007). */
export function SystemPage({ me }: { me: Me }) {
  const t = useT()
  const [tab, setTab] = useState<'tl' | 'tk' | 'nk'>('tk')
  return (
    <>
      <div className="tabs">
        <button className={tab === 'tl' ? 'on' : ''} onClick={() => setTab('tl')}>{t('tabSettings')}</button>
        <button className={tab === 'tk' ? 'on' : ''} onClick={() => setTab('tk')}>{t('tabAccounts')}</button>
        <button className={tab === 'nk' ? 'on' : ''} onClick={() => setTab('nk')}>{t('tabAudit')}</button>
      </div>
      {tab === 'tk' ? <Accounts me={me} /> : tab === 'nk' ? <AuditLog /> : <SystemInfo />}
    </>
  )
}

type Pending =
  | { kind: 'create' }
  | { kind: 'grant'; account: Account }
  | { kind: 'revoke'; account: Account; projectId: string; label: string }
  | { kind: 'disable' | 'enable'; account: Account }
  | { kind: 'mfa'; account: Account }
  | { kind: 'reset'; account: Account }

function Accounts({ me }: { me: Me }) {
  const t = useT()
  const [accounts, setAccounts] = useState<Account[]>([])
  const [customers, setCustomers] = useState<Customer[]>([])
  const [projects, setProjects] = useState<Project[]>([])
  const [error, setError] = useState<unknown>(null)
  const [selected, setSelected] = useState<string | null>(null)
  const [pending, setPending] = useState<Pending | null>(null)
  const [secret, setSecret] = useState<IssuedPassword | null>(null)
  const [editing, setEditing] = useState(false)

  const load = useCallback(async () => {
    try {
      const [a, c, p] = await Promise.all([api.accounts(), api.customers(), api.projects()])
      setAccounts(a); setCustomers(c); setProjects(p); setError(null)
    } catch (e) { setError(e) }
  }, [])
  useEffect(() => { void load() }, [load])

  const sel = accounts.find(a => a.accountId === selected)

  return (
    <>
      <ErrorBox error={error} />
      <div className="split">
        <section className="card list">
          <div className="toolbar"><span className="muted small">{t('roleHelp')}</span>
            <button className="primary" onClick={() => setPending({ kind: 'create' })}>{t('newAccount')}</button></div>
          <ul className="items">
            {accounts.map(a => (
              <li key={a.accountId} className={selected === a.accountId ? 'on' : ''} onClick={() => setSelected(a.accountId)}>
                <span>{a.displayName}{a.accountId === me.accountId && <span className="muted"> ({t('you')})</span>}</span>
                <span className="muted small">{a.email}</span>
                <span className="small">{a.role === 'AITOGY_ADMIN' ? <span className="tag admin">{t('roleAdmin')}</span> : <span className="tag">{a.customerName}</span>}
                  {a.status !== 'active' && <> <StatusTag status={a.status} /></>}</span>
              </li>))}
          </ul>
        </section>

        <section className="card detail">
          {!sel ? <p className="muted">{t('selectItem')}</p> : <>
            <h3>{sel.displayName}</h3>
            <div className="row-actions"><button type="button" className="small" onClick={() => setEditing(true)}>{tx('Sửa')}</button>
              {sel.accountId !== me.accountId && <DeleteButton kind="ACCOUNT" id={sel.accountId} label={`${sel.displayName} (${sel.email})`}
                after={async () => { setSelected(null); await load() }} onError={setError} />}</div>
            {editing && <EditDialog title={tx('Sửa tài khoản')} onClose={() => setEditing(false)} fields={[{ key: 'n', label: tx('Tên hiển thị'), value: sel.displayName }]}
              onSave={async v => { await api.updateAccount(sel.accountId, { displayName: v.n.trim() }); await load() }} />}
            <dl>
              <dt>{t('email')}</dt><dd>{sel.email}</dd>
              <dt>{t('role')}</dt><dd>{sel.role === 'AITOGY_ADMIN' ? t('roleAdmin') : `${t('roleViewer')} – ${sel.customerName}`}</dd>
              <dt>{t('language')}</dt><dd>{sel.preferredLanguage === 'en' ? 'EN' : 'VI'}</dd>
              <dt>{t('status')}</dt><dd><StatusTag status={sel.status} /></dd>
              <dt>{t('mfaTitle')}</dt><dd><span className={'tag ' + (sel.mfaEnabled ? 'ok' : 'off')}>{sel.mfaEnabled ? t('mfaOn') : t('mfaOff')}</span></dd>
            </dl>
            <div className="actions left">
              <button onClick={() => { setError(null); setPending({ kind: 'reset', account: sel }) }}>{t('resetPassword')}</button>
              {sel.accountId !== me.accountId && sel.mfaEnabled && <button title={t('mfaResetHint')} onClick={() => setPending({ kind: 'mfa', account: sel })}>{t('mfaReset')}</button>}
              {sel.accountId !== me.accountId && (sel.status === 'active'
                ? <button className="danger" onClick={() => setPending({ kind: 'disable', account: sel })}>{t('disable')}</button>
                : <button onClick={() => setPending({ kind: 'enable', account: sel })}>{t('enable')}</button>)}
            </div>

            <h4>{t('grantedProjects')}</h4>
            {sel.role === 'AITOGY_ADMIN' ? <p className="muted">{t('fullAccess')}</p> : <>
              {sel.grants.length === 0 ? <p className="muted">{t('none')}</p> :
                <table className="grid"><thead><tr><th>{t('code')}</th><th>{t('name')}</th><th></th></tr></thead>
                  <tbody>{sel.grants.map(g => <tr key={g.projectId}><td className="mono">{g.projectCode}</td><td>{g.projectName}</td>
                    <td className="right"><button className="small danger" onClick={() => setPending({ kind: 'revoke', account: sel, projectId: g.projectId, label: g.projectCode })}>{t('revoke')}</button></td></tr>)}</tbody></table>}
              {sel.status === 'active' && <button onClick={() => setPending({ kind: 'grant', account: sel })}>{t('grantProject')}</button>}
            </>}
          </>}
        </section>
      </div>

      {pending?.kind === 'create' && <CreateAccount customers={customers} onClose={() => setPending(null)}
        onCreated={async issued => { setSecret(issued); await load(); setSelected(issued.accountId) }} />}
      {pending?.kind === 'grant' && <GrantDialog account={pending.account} projects={projects} onClose={() => setPending(null)} onDone={load} />}
      {pending?.kind === 'revoke' && <ReasonDialog title={`${t('revoke')}: ${pending.label}`} onClose={() => setPending(null)}
        onSubmit={async r => { await api.revoke(pending.account.accountId, pending.projectId, r); await load() }} />}
      {(pending?.kind === 'disable' || pending?.kind === 'enable') && <ReasonDialog
        title={`${t(pending.kind)}: ${pending.account.email}`} onClose={() => setPending(null)}
        onSubmit={async r => { await (pending.kind === 'disable' ? api.disable : api.enable)(pending.account.accountId, r); await load() }} />}
      {pending?.kind === 'mfa' && <ReasonDialog title={`${t('mfaReset')}: ${pending.account.email}`} onClose={() => setPending(null)}
        onSubmit={async r => { await api.mfaReset(pending.account.accountId, r); await load() }} />}
      {pending?.kind === 'reset' && <ResetPassword account={pending.account} onClose={() => setPending(null)} onIssued={setSecret} />}
      {secret && <OneTimeSecret email={secret.email} secret={secret.temporaryPassword} onClose={() => setSecret(null)} />}
    </>
  )
}

/**
 * Đặt lại mật khẩu: hỏi xác nhận NGAY TRONG trang (không dùng hộp confirm của trình duyệt – trình duyệt có thể chặn im lặng),
 * lỗi hiện ngay trong hộp. Thành công → đóng hộp, hiện "Mật khẩu tạm" (hộp mới chờ bước lùi của hộp này xong mới mở – xem Modal).
 */
function ResetPassword({ account, onClose, onIssued }: { account: Account; onClose: () => void; onIssued: (p: IssuedPassword) => void }) {
  const t = useT()
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)
  return (
    <Modal title={`${t('resetPassword')}: ${account.email}`} onClose={onClose}
      footer={<div className="actions">
        <button type="button" onClick={onClose}>{tx('Hủy')}</button>
        <button type="button" className="primary" disabled={busy} onClick={async () => {
          setBusy(true); setError(null)
          try { const issued = await api.resetPassword(account.accountId); onClose(); onIssued(issued) }
          catch (e) { setError(e); setBusy(false) }
        }}>{t('resetPassword')}</button>
      </div>}>
      <fieldset><legend><Ico name="info" />{t('resetPassword')}</legend><p>{t('confirmReset')}</p></fieldset>
      <ErrorBox error={error} />
    </Modal>
  )
}

function CreateAccount({ customers, onClose, onCreated }: { customers: Customer[]; onClose: () => void; onCreated: (p: IssuedPassword) => Promise<void> }) {
  const t = useT()
  const [email, setEmail] = useState(''), [name, setName] = useState('')
  const [role, setRole] = useState<Role>('CUSTOMER_VIEWER')
  const [customerId, setCustomerId] = useState(customers[0]?.customerId ?? '')
  const [lang, setLang] = useState<Lang>('vi')
  const [error, setError] = useState<unknown>(null)
  return (
    <Modal title={t('newAccount')} onClose={onClose} wide
      footer={<><span className="foot-note">{t('roleHelp')}</span>
        <div className="actions"><button type="button" onClick={onClose}>{t('cancel')}</button><button type="submit" form="account-form" className="primary">{t('create')}</button></div></>}>
      <form id="account-form" className="modal-form" onSubmit={async e => {
        e.preventDefault(); setError(null)
        try {
          const issued = await api.createAccount(email, name, role, role === 'CUSTOMER_VIEWER' ? customerId : null, lang)
          onClose(); await onCreated(issued)
        } catch (err) { setError(err) }
      }}>
        <fieldset><legend><Ico name="project" />{tx('Tài khoản')}</legend><div className="form-grid">
        <label className="span2">{t('email')}<input type="email" required maxLength={254} value={email} onChange={e => setEmail(e.target.value)} /></label>
        <label className="span2">{t('displayName')}<input required maxLength={128} value={name} onChange={e => setName(e.target.value)} /></label>
        <label>{t('role')}
          <select value={role} onChange={e => setRole(e.target.value as Role)}>
            <option value="CUSTOMER_VIEWER">{t('roleViewer')}</option>
            <option value="AITOGY_ADMIN">{t('roleAdmin')}</option>
          </select>
        </label>
        {role === 'CUSTOMER_VIEWER' && <label className="span2">{t('customer')}
          <select required value={customerId} onChange={e => setCustomerId(e.target.value)}>
            {customers.map(c => <option key={c.customerId} value={c.customerId}>{c.code} – {c.name}</option>)}
          </select></label>}
        <label>{t('language')}
          <select value={lang} onChange={e => setLang(e.target.value as Lang)}><option value="vi">{tx('Tiếng Việt')}</option><option value="en">English</option></select>
        </label>
        </div></fieldset>
        <ErrorBox error={error} />
      </form>
    </Modal>
  )
}

function GrantDialog({ account, projects, onClose, onDone }: { account: Account; projects: Project[]; onClose: () => void; onDone: () => Promise<void> }) {
  const t = useT()
  // Chỉ dự án của chính khách hàng của tài khoản, chưa được cấp (server cũng kiểm tra).
  const options = projects.filter(p => p.customerId === account.customerId && !account.grants.some(g => g.projectId === p.projectId))
  const [projectId, setProjectId] = useState(options[0]?.projectId ?? '')
  const [reason, setReason] = useState('')
  const [error, setError] = useState<unknown>(null)
  return (
    <Modal title={`${t('grantProject')}: ${account.email}`} onClose={onClose}
      footer={options.length === 0 ? <div className="actions"><button type="button" onClick={onClose}>{t('close')}</button></div>
        : <div className="actions"><button type="button" onClick={onClose}>{t('cancel')}</button><button type="submit" form="grant-form" className="primary">{t('grant')}</button></div>}>
      {options.length === 0 ? <p className="muted">{t('noProjectsForCustomer')}</p> :
        <form id="grant-form" className="modal-form" onSubmit={async e => {
          e.preventDefault(); setError(null)
          if (!reason.trim()) { setError(t('reasonRequired')); return }
          try { await api.grant(account.accountId, projectId, reason.trim()); onClose(); await onDone() } catch (err) { setError(err) }
        }}>
          <fieldset><legend><Ico name="project" />{t('grantProject')}</legend><div className="form-grid">
          <label className="span4">{t('projects')}
            <select value={projectId} onChange={e => setProjectId(e.target.value)}>
              {options.map(p => <option key={p.projectId} value={p.projectId}>{p.code} – {p.name}</option>)}
            </select></label>
          <label className="span4">{t('reason')}<input required maxLength={500} value={reason} onChange={e => setReason(e.target.value)} /></label>
          </div></fieldset>
          <ErrorBox error={error} />
        </form>}
    </Modal>
  )
}

/** A1 (R04): Cài đặt › Hệ thống › Thiết lập – mã commit đang chạy (đối chiếu với commit có CI xanh). */
function SystemInfo() {
  const [v, setV] = useState<{ commit: string; serverTimeUtc: string } | null>(null)
  const [err, setErr] = useState<unknown>(null)
  useEffect(() => { api.systemVersion().then(setV, setErr) }, [])
  return <section className="card">
    <h3>{tx('Bản đang chạy')}</h3>
    {err ? <ErrorBox error={err} /> : <table className="grid small"><tbody>
      <tr><th>{tx('Mã commit')}</th><td className="mono">{v?.commit ?? '…'}</td></tr>
      <tr><th>{tx('Giờ máy chủ')}</th><td>{v ? new Date(v.serverTimeUtc).toLocaleString('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh' }) + ' (UTC+7)' : '…'}</td></tr>
    </tbody></table>}
    <p className="muted small">{tx('Chỉ triển khai commit có CI xanh (kiểm tra ở bước triển khai).')}</p>
  </section>
}

/** C1 (R04, phần 1): màn hình nhật ký thao tác – chỉ đọc, lọc theo dự án / người / thao tác / thời gian. */
function AuditLog() {
  const [projects, setProjects] = useState<Project[]>([])
  const [f, setF] = useState({ projectId: '', actor: '', action: '', from: '', to: '' })
  const [page, setPage] = useState(1)
  const [data, setData] = useState<AuditPage | null>(null)
  const [err, setErr] = useState<unknown>(null)
  const [applied, setApplied] = useState(f)
  useEffect(() => { api.projects().then(setProjects, () => undefined) }, [])
  useEffect(() => {
    const iso = (s: string) => (s ? new Date(s).toISOString() : '')
    api.auditLog({ ...applied, from: iso(applied.from), to: iso(applied.to), page }).then(d => { setData(d); setErr(null) }, setErr)
  }, [applied, page])
  const pages = data ? Math.max(1, Math.ceil(data.total / data.pageSize)) : 1
  return <section className="card">
    <p className="muted">{tx('Nhật ký thao tác (chỉ đọc). Mỗi dòng: ai, lúc nào, thao tác gì, trên đối tượng nào, chi tiết trước/sau.')}</p>
    <form className="row wrap" onSubmit={e => { e.preventDefault(); setPage(1); setApplied(f) }}>
      <select value={f.projectId} onChange={e => setF({ ...f, projectId: e.target.value })}>
        <option value="">{tx('Tất cả dự án')}</option>
        {projects.map(p => <option key={p.projectId} value={p.projectId}>{p.code}</option>)}
      </select>
      <input placeholder={tx('Người thao tác (mã tài khoản)')} value={f.actor} onChange={e => setF({ ...f, actor: e.target.value })} />
      <input placeholder={tx('Thao tác (bắt đầu bằng)')} value={f.action} onChange={e => setF({ ...f, action: e.target.value })} />
      <label>{tx('Từ')} <input type="datetime-local" value={f.from} onChange={e => setF({ ...f, from: e.target.value })} /></label>
      <label>{tx('Đến')} <input type="datetime-local" value={f.to} onChange={e => setF({ ...f, to: e.target.value })} /></label>
      <button type="submit">{tx('Lọc')}</button>
    </form>
    {err ? <ErrorBox error={err} /> : null}
    {data && data.rows.length === 0 && <p className="muted">{tx('Không có dòng nào.')}</p>}
    {data && data.rows.length > 0 && <div className="scroll"><table className="grid small">
      <thead><tr><th>{tx('Thời điểm (UTC+7)')}</th><th>{tx('Người')}</th><th>{tx('Thao tác')}</th><th>{tx('Dự án')}</th><th>{tx('Đối tượng')}</th><th>{tx('Chi tiết')}</th></tr></thead>
      <tbody>{data.rows.map(r => <tr key={r.auditId}>
        <td className="mono">{new Date(r.at).toLocaleString('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh' })}</td>
        <td title={r.actor}>{r.actorName ?? r.actor}</td>
        <td className="mono">{r.action}</td>
        <td className="mono">{r.projectCode ?? ''}</td>
        <td className="mono" title={r.targetId ?? ''}>{r.targetKind}</td>
        <td className="mono small">{r.detail == null ? '' : JSON.stringify(r.detail)}</td>
      </tr>)}</tbody></table></div>}
    {data && <div className="row">
      <button type="button" disabled={page <= 1} onClick={() => setPage(page - 1)}>{tx('Trang trước')}</button>
      <span className="muted small">{tx('Trang {p}/{n} · {t} dòng', { p: page, n: pages, t: data.total })}</span>
      <button type="button" disabled={page >= pages} onClick={() => setPage(page + 1)}>{tx('Trang sau')}</button>
    </div>}
  </section>
}
