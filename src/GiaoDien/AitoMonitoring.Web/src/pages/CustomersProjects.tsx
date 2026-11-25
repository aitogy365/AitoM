import { useCallback, useEffect, useMemo, useState } from 'react'
import { api, type Account, type Customer, type Project } from '../api'
import { useT } from '../i18n'
import { ErrorBox, Modal, StatusTag } from '../ui'
import { DeleteButton, EditDialog } from '../actions'
import { tx } from '../lang/tx'
import { TimezoneSelect } from '../muiGio'

/**
 * Menu 04 – Khách hàng & Dự án (REQ-ORG). Hai tab, danh sách trái / chi tiết phải.
 * Quyền xem dự án chỉ được THAM CHIẾU ở đây; cấp/thu hồi ở Menu 17 (REQ-ORG-009).
 */
export function CustomersProjects() {
  const t = useT()
  const [tab, setTab] = useState<'kh' | 'da'>('kh')
  const [customers, setCustomers] = useState<Customer[]>([])
  const [projects, setProjects] = useState<Project[]>([])
  const [accounts, setAccounts] = useState<Account[]>([])
  const [error, setError] = useState<unknown>(null)
  const [selected, setSelected] = useState<string | null>(null)
  const [q, setQ] = useState('')
  const [dialog, setDialog] = useState<'kh' | 'da' | null>(null)
  const [editing, setEditing] = useState<'kh' | 'da' | null>(null)

  const load = useCallback(async () => {
    try {
      const [c, p, a] = await Promise.all([api.customers(), api.projects(), api.accounts()])
      setCustomers(c); setProjects(p); setAccounts(a); setError(null)
    } catch (e) { setError(e) }
  }, [])
  useEffect(() => { void load() }, [load])

  const custName = useMemo(() => new Map(customers.map(c => [c.customerId, c])), [customers])
  const match = (s: string) => s.toLowerCase().includes(q.trim().toLowerCase())
  const listKh = customers.filter(c => match(c.code + ' ' + c.name))
  const listDa = projects.filter(p => match(p.code + ' ' + p.name + ' ' + (custName.get(p.customerId)?.name ?? '')))

  const selKh = tab === 'kh' ? customers.find(c => c.customerId === selected) : undefined
  const selDa = tab === 'da' ? projects.find(p => p.projectId === selected) : undefined

  return (
    <>
      <div className="tabs">
        <button className={tab === 'kh' ? 'on' : ''} onClick={() => { setTab('kh'); setSelected(null) }}>{t('tabCustomers')} ({customers.length})</button>
        <button className={tab === 'da' ? 'on' : ''} onClick={() => { setTab('da'); setSelected(null) }}>{t('tabProjects')} ({projects.length})</button>
      </div>
      <ErrorBox error={error} />
      <div className="split">
        <section className="card list">
          <div className="toolbar">
            <input type="search" placeholder={t('search')} value={q} onChange={e => setQ(e.target.value)} />
            <button className="primary" onClick={() => setDialog(tab)}>{tab === 'kh' ? t('newCustomer') : t('newProject')}</button>
          </div>
          <ul className="items">
            {(tab === 'kh' ? listKh : listDa).length === 0 && <li className="muted">{t('none')}</li>}
            {tab === 'kh' && listKh.map(c => (
              <li key={c.customerId} className={selected === c.customerId ? 'on' : ''} onClick={() => setSelected(c.customerId)}>
                <span className="mono">{c.code}</span><span>{c.name}</span><span className="muted small">{c.projectCount} {t('projects').toLowerCase()}</span>
              </li>))}
            {tab === 'da' && listDa.map(p => (
              <li key={p.projectId} className={selected === p.projectId ? 'on' : ''} onClick={() => setSelected(p.projectId)}>
                <span className="mono">{p.code}</span><span>{p.name}</span><span className="muted small">{custName.get(p.customerId)?.name}</span>
              </li>))}
          </ul>
        </section>

        <section className="card detail">
          {!selKh && !selDa && <p className="muted">{t('selectItem')}</p>}
          {selKh && <>
            <h3>{selKh.name}</h3>
            <div className="row-actions"><button type="button" className="small" onClick={() => setEditing('kh')}>{tx('Sửa')}</button>
              <DeleteButton kind="CUSTOMER" id={selKh.customerId} label={`${selKh.code} – ${selKh.name}`} after={async () => { setSelected(null); await load() }} onError={setError} /></div>
            <dl>
              <dt>{t('code')}</dt><dd className="mono">{selKh.code}</dd>
              <dt>{t('status')}</dt><dd><StatusTag status={selKh.status} /></dd>
              <dt>{t('customerId')}</dt><dd className="mono small">{selKh.customerId}</dd>
            </dl>
            <h4>{t('projects')}</h4>
            <table className="grid"><thead><tr><th>{t('code')}</th><th>{t('name')}</th><th>{t('timezone')}</th></tr></thead>
              <tbody>{projects.filter(p => p.customerId === selKh.customerId).map(p =>
                <tr key={p.projectId} className="link" onClick={() => { setTab('da'); setSelected(p.projectId) }}>
                  <td className="mono">{p.code}</td><td>{p.name}</td><td>{p.timezone}</td></tr>)}</tbody></table>
          </>}
          {selDa && <>
            <h3>{selDa.name}</h3>
            <div className="row-actions"><button type="button" className="small" onClick={() => setEditing('da')}>{tx('Sửa')}</button>
              <DeleteButton kind="PROJECT" id={selDa.projectId} label={`${selDa.code} – ${selDa.name}`} after={async () => { setSelected(null); await load() }} onError={setError} /></div>
            <dl>
              <dt>{t('code')}</dt><dd className="mono">{selDa.code}</dd>
              <dt>{t('customer')}</dt><dd>{custName.get(selDa.customerId)?.name}</dd>
              <dt>{t('timezone')}</dt><dd>{selDa.timezone}</dd>
              <dt>{t('projectId')}</dt><dd className="mono small">{selDa.projectId}</dd>
            </dl>
            <h4>{t('viewersWithAccess')}</h4>
            {(() => {
              const v = accounts.filter(a => a.grants.some(g => g.projectId === selDa.projectId))
              return v.length === 0 ? <p className="muted">{t('none')}</p> :
                <ul className="plain">{v.map(a => <li key={a.accountId}>{a.displayName} <span className="muted">({a.email})</span></li>)}</ul>
            })()}
            <p className="muted small">{t('grantsManagedIn')}</p>
          </>}
        </section>
      </div>

      {editing === 'kh' && selKh && <EditDialog title={tx('Sửa khách hàng')} onClose={() => setEditing(null)}
        fields={[{ key: 'code', label: tx('Mã'), value: selKh.code }, { key: 'name', label: tx('Tên'), value: selKh.name }]}
        onSave={async v => { await api.updateCustomer(selKh.customerId, { code: v.code.trim(), name: v.name.trim() }); await load() }} />}
      {editing === 'da' && selDa && <EditDialog title={tx('Sửa dự án')} onClose={() => setEditing(null)}
        fields={[{ key: 'code', label: tx('Mã'), value: selDa.code }, { key: 'name', label: tx('Tên'), value: selDa.name }, { key: 'tz', label: tx('Múi giờ (IANA)'), value: selDa.timezone, timezone: true }]}
        onSave={async v => { await api.updateProject(selDa.projectId, { code: v.code.trim(), name: v.name.trim(), timezone: v.tz.trim() }); await load() }} />}
      {dialog === 'kh' && <CreateCustomer onClose={() => setDialog(null)} onCreated={async c => { await load(); setTab('kh'); setSelected(c.customerId) }} />}
      {dialog === 'da' && <CreateProject customers={customers} onClose={() => setDialog(null)}
        onCreated={async p => { await load(); setTab('da'); setSelected(p.projectId) }} />}
    </>
  )
}

function CreateCustomer({ onClose, onCreated }: { onClose: () => void; onCreated: (c: Customer) => Promise<void> }) {
  const t = useT()
  const [code, setCode] = useState(''), [name, setName] = useState('')
  const [error, setError] = useState<unknown>(null)
  return (
    <Modal title={t('newCustomer')} onClose={onClose}>
      <form onSubmit={async e => {
        e.preventDefault(); setError(null)
        try { const c = await api.createCustomer(code, name); onClose(); await onCreated(c) } catch (err) { setError(err) }
      }}>
        <label>{t('code')}<input required maxLength={64} value={code} onChange={e => setCode(e.target.value)} /></label>
        <label>{t('name')}<input required maxLength={256} value={name} onChange={e => setName(e.target.value)} /></label>
        <ErrorBox error={error} />
        <div className="actions"><button type="button" onClick={onClose}>{t('cancel')}</button><button type="submit" className="primary">{t('create')}</button></div>
      </form>
    </Modal>
  )
}

function CreateProject({ customers, onClose, onCreated }: { customers: Customer[]; onClose: () => void; onCreated: (p: Project) => Promise<void> }) {
  const t = useT()
  const [customerId, setCustomerId] = useState(customers[0]?.customerId ?? '')
  const [code, setCode] = useState(''), [name, setName] = useState('')
  const [timezone, setTimezone] = useState('Asia/Ho_Chi_Minh')
  const [error, setError] = useState<unknown>(null)
  return (
    <Modal title={t('newProject')} onClose={onClose}>
      <form onSubmit={async e => {
        e.preventDefault(); setError(null)
        try { const p = await api.createProject(customerId, code, name, timezone); onClose(); await onCreated(p) } catch (err) { setError(err) }
      }}>
        <label>{t('customer')}
          <select required value={customerId} onChange={e => setCustomerId(e.target.value)}>
            {customers.map(c => <option key={c.customerId} value={c.customerId}>{c.code} – {c.name}</option>)}
          </select>
        </label>
        <label>{t('code')}<input required maxLength={64} value={code} onChange={e => setCode(e.target.value)} /></label>
        <label>{t('name')}<input required maxLength={256} value={name} onChange={e => setName(e.target.value)} /></label>
        <label>{t('timezone')}<TimezoneSelect required value={timezone} onChange={setTimezone} /></label>
        <p className="muted small">{t('timezoneHint')}</p>
        <ErrorBox error={error} />
        <div className="actions"><button type="button" onClick={onClose}>{t('cancel')}</button><button type="submit" className="primary" disabled={!customerId}>{t('create')}</button></div>
      </form>
    </Modal>
  )
}
