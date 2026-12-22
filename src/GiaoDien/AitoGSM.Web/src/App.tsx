import { AssistProvider, Assistant } from './assist'
import { Fragment as Frag, lazy, Suspense, useCallback, useEffect, useRef, useState, type ReactNode } from 'react'
import { KhungLoi } from './khungloi'
import { api, ApiError, type Lang, type Me } from './api'
import { LangContext, useT } from './i18n'
import { groupMenus, groupOf, LEGACY, menusFor, SUB_LABELS } from './menus'
import { currentRoute, navPush, navReplace, previousRoute, readProject, saveProject, trackRoute } from './nav'
import { huyHieu } from './canhbao'
import { danhSachPhang, duTimKiem, khopLenh, type KetQua, type MucTim } from './timnhanh'
import { ds as dsApi } from './damsafe'
import { notify } from './actions'
import type { AlarmItem, Project } from './api'
import { setTxLang, tx } from './lang/tx'
import { AskHost, ContextMenuHost, UndoHost } from './actions'
import { Icon, MENU_ICONS } from './icons'
import { coYeuCauDemo, docTaiKhoanDemo, type TaiKhoanDemo } from './demo'
import { chuaXem, dauTrang, gioMuiGio, locDuAn as locDuAnTen } from './khung'
import { PageHeadProvider, TrangThai, useActionsSlot } from './khungui'
import { ErrorBox, Ico, Modal } from './ui'
import { MfaRequiredScreen, SecurityDialog } from './pages/Mfa'
import { coSo } from './coso'
// Menu 02 tải trễ: MapLibre ~1 MB chỉ tải khi mở Bản đồ.
const MapPage = lazy(() => import('./pages/MapPage').then(m => ({ default: m.MapPage })))
// 04/12/2026 tối ưu tải trang: mỗi trang lớn là một gói riêng, chỉ tải khi mở (gói đầu nhẹ hơn)
const Setup = lazy(() => import('./pages/Setup').then(m => ({ default: m.Setup })))
const DataHub = lazy(() => import('./pages/DataHub').then(m => ({ default: m.DataHub })))
const Overview = lazy(() => import('./pages/Overview').then(m => ({ default: m.Overview })))
const DrawingView = lazy(() => import('./pages/DrawingView').then(m => ({ default: m.DrawingView })))
const Scene3D = lazy(() => import('./pages/Scene3D').then(m => ({ default: m.Scene3D })))
const ConnectPage = lazy(() => import('./pages/ConnectPage').then(m => ({ default: m.ConnectPage })))
const AlarmCenter = lazy(() => import('./pages/AlarmCenter').then(m => ({ default: m.AlarmCenter })))
const DamSafePage = lazy(() => import('./pages/damsafe/DamSafe').then(m => ({ default: m.DamSafePage })))
const ToolsPage = lazy(() => import('./pages/Tools').then(m => ({ default: m.ToolsPage })))
const PublicTools = lazy(() => import('./pages/Tools').then(m => ({ default: m.PublicTools })))
const Lazy = ({ children }: { children: ReactNode }) => <Suspense fallback={<div className="muted">…</div>}>{children}</Suspense>

const LANG_KEY = 'aito.lang'
function storedLang(): Lang {
  try { return localStorage.getItem(LANG_KEY) === 'en' ? 'en' : 'vi' } catch { return 'vi' }
}

function useHashRoute(): [string, (r: string) => void, (r: string) => void] {
  const [route, setRoute] = useState(() => { trackRoute(); return currentRoute() })
  useEffect(() => {
    const on = () => { trackRoute(); setRoute(currentRoute()) }
    window.addEventListener('hashchange', on)
    return () => window.removeEventListener('hashchange', on)
  }, [])
  return [route, navPush, (r: string) => { navReplace(r); setRoute(currentRoute()) }]
}

/** Màn hình cha khi không có bước trước trong ứng dụng (mở thẳng đường dẫn): trang con → trang chính của menu. */
function parentRoute(route: string): string | null {
  const path = route.split('?')[0]
  return path.includes('/') ? path.split('/')[0] : null
}

export default function App() {
  const [me, setMe] = useState<Me | null | undefined>(undefined)
  const [lang, setLang] = useState<Lang>(storedLang)
  setTxLang(lang) // trước khi vẽ: mọi tx() trong lần vẽ này dùng đúng ngôn ngữ (Shell vẽ lại khi đổi – key = lang)
  const [error, setError] = useState<unknown>(null)
  // Tools công khai (#/tools): không đăng nhập vẫn dùng được (chủ dự án 27/11/2026)
  const [publicTools, setPublicTools] = useState(() => /^#\/?tools(\/|\?|$)/.test(location.hash))
  useEffect(() => { const on = () => setPublicTools(/^#\/?tools(\/|\?|$)/.test(location.hash)); window.addEventListener('hashchange', on); return () => window.removeEventListener('hashchange', on) }, [])

  const load = useCallback(async () => {
    try {
      const m = await api.me()
      setMe(m); setLang(m.preferredLanguage)
    } catch (e) {
      if (e instanceof ApiError && e.status === 401) setMe(null)
      else setError(e)
    }
  }, [])
  useEffect(() => { void load() }, [load])

  useEffect(() => {
    document.documentElement.lang = lang
    try { localStorage.setItem(LANG_KEY, lang) } catch { /* trình duyệt chặn lưu trữ – bỏ qua */ }
  }, [lang])

  return (
    <LangContext.Provider value={lang}>
      {me === undefined
        ? (error ? <div className="center"><ErrorBox error={error} /></div> : <div className="center muted">…</div>)
        : me === null
          ? publicTools ? <Lazy><PublicTools lang={lang} setLang={setLang} onLogin={() => { location.hash = '#/' }} /></Lazy> : <Login lang={lang} setLang={setLang} onDone={load} />
          : me.mfaEnrollmentRequired
            ? <MfaRequiredScreen me={me} onDone={() => { void load() }} onLogout={async () => { await api.logout().catch(() => undefined); setMe(null) }} />
            : <Shell key={lang} me={me} lang={lang} setLang={async l => { setLang(l); await api.setLanguage(l).catch(() => undefined) }} onLogout={() => setMe(null)} onRefresh={() => { void load() }} />}
      <UndoHost />
      <ContextMenuHost />
      <AskHost />
    </LangContext.Provider>
  )
}

function LangSwitch({ lang, setLang }: { lang: Lang; setLang: (l: Lang) => void }) {
  // Khung 14/15: nút đang chọn nền tối #0C1E33; tên đầy đủ cho trình đọc màn hình
  return (
    <div className="lang" role="group" aria-label={tx('Ngôn ngữ')}>
      {(['vi', 'en'] as const).map(l => (
        <button key={l} type="button" className={l === lang ? 'on' : ''} aria-pressed={l === lang} title={l === 'vi' ? 'Tiếng Việt' : 'English'} // i18n-bo-qua: tên ngôn ngữ viết theo chính ngôn ngữ đó
          onClick={() => setLang(l)}>{l === 'vi' ? 'VI' : 'EN'}</button>
      ))}
    </div>
  )
}

function Login({ lang, setLang, onDone }: { lang: Lang; setLang: (l: Lang) => void; onDone: () => Promise<void> }) {
  const t = useT()
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [needCode, setNeedCode] = useState(false)
  const [code, setCode] = useState('')
  const [trust, setTrust] = useState(false)
  // WEB-16: tài khoản demo công khai – hiện ô demo; mở từ nút «Vào xem demo» (?demo=1) thì điền sẵn
  const [demo, setDemo] = useState<TaiKhoanDemo | null>(null)
  useEffect(() => {
    let huy = false
    api.demoAccount().then(x => {
      const d = docTaiKhoanDemo(x)
      if (huy || !d) return
      setDemo(d)
      if (coYeuCauDemo(window.location.search)) { setEmail(d.email); setPassword(d.password) }
    }, () => undefined)
    return () => { huy = true }
  }, [])
  return (
    <div className="login-wrap">
      <form className="login card" onSubmit={async e => {
        e.preventDefault(); setBusy(true); setError(null)
        try { await api.login(email, password, needCode ? code.trim() : undefined, needCode && trust); setPassword(''); setCode(''); await onDone() }
        catch (err) {
          if (err instanceof ApiError && err.code === 'MFA_REQUIRED') { setNeedCode(true); setError(null) }
          else setError(err instanceof ApiError && (err.status === 401 || err.status === 429) ? t('loginFailed') : err)
        }
        finally { setBusy(false) }
      }}>
        <div className="brand-row"><img src={coSo('logo-aitogsm.svg')} alt="" width={40} height={40} /><h1 className="wordmark">Aito<span className="wm-gsm">GSM</span></h1><LangSwitch lang={lang} setLang={setLang} /></div>
        <label>{t('email')}<input type="email" autoComplete="username" required value={email} onChange={e => setEmail(e.target.value)} /></label>
        <label>{t('password')}<input type="password" autoComplete="current-password" required value={password} onChange={e => setPassword(e.target.value)} /></label>
        {needCode && <label>{t('mfaCode')}<input autoFocus required inputMode="numeric" autoComplete="one-time-code" maxLength={11} value={code} onChange={e => setCode(e.target.value)} />
          <span className="muted small">{t('mfaCodeHint')}</span></label>}
        {needCode && <label className="check"><input type="checkbox" checked={trust} onChange={e => setTrust(e.target.checked)} />{t('trustDevice')}</label>}
        {needCode && trust && <p className="muted small">{t('trustDeviceHint')}</p>}
        <ErrorBox error={error} />
        <button type="submit" className="primary wide" disabled={busy}>{busy ? t('signingIn') : t('signIn')}</button>
        {demo && <div className="login-demo">
          <b><Icon name="Play" size={16} />{tx('Tài khoản demo')}</b>
          <span className="muted small">{tx('Xem dự án giả lập: đập đất 150 cảm biến dây rung.')}</span>
          <span className="mono small">Email: {demo.email}</span>
          <span className="mono small">{t('password')}: {demo.password}</span>
          <button type="button" onClick={() => { setEmail(demo.email); setPassword(demo.password) }}>{tx('Điền tài khoản demo')}</button>
        </div>}
        <a className="login-tools" href="#/tools">{tx('Dùng thử công cụ tính toán quan trắc miễn phí')} →</a>
        <Producer login />
      </form>
    </div>
  )
}

/**
 * Chân menu trái (hồ sơ v3 – 1.2, khung 10–11): nút Trợ lý gọn (message-circle-question · «Trợ lý» · «Ctrl /») + Hotline (biểu tượng phone Lucide) + bản quyền.
 * Trang đăng nhập: chỉ Hotline + bản quyền (chủ dự án 29/11/2026).
 */
function Producer({ login }: { login?: boolean }) {
  return <div className={login ? 'producer login-producer' : 'producer'}>
    {!login && <button type="button" className="assist-side" onClick={() => window.dispatchEvent(new Event('aito-assist'))}
      title={tx('Trợ lý – hỏi bất cứ điều gì (Ctrl + /)')} aria-label={tx('Trợ lý – hỏi bất cứ điều gì (Ctrl + /)')}>
      <Icon name="MessageCircleQuestion" size={18} /><span className="assist-side-t">{tx('Trợ lý')}</span><kbd className="assist-side-k">Ctrl /</kbd>
    </button>}
    <a className="producer-tel" href="tel:+84867751331" title={tx('Gọi đường dây nóng hỗ trợ')} onClick={e => {
      // Khung 11: trên máy tính không gọi được – chép số vào bộ nhớ tạm
      if (!window.matchMedia('(pointer: coarse)').matches) { e.preventDefault(); void navigator.clipboard?.writeText('+84867751331').then(() => notify(tx('Đã chép số hotline +84 867 751 331.')), () => undefined) }
    }}>
      <span className="producer-ico" aria-hidden="true"><Icon name="Phone" size={18} /></span>
      <span className="producer-tel-t"><small>{tx('Hotline hỗ trợ')}</small><b>+84 867 751 331</b></span>
    </a>
    <span className="producer-copy">© {new Date().getFullYear()} Aitogy Co.,Ltd · AitoGSM</span>
  </div>
}

/**
 * Khung 16 – tài khoản (hồ sơ v3 – 1.2): vòng chữ tắt + tên (không mũi tên) → menu Hồ sơ (circle-user) · Xác thực hai lớp (shield-user) · Đăng xuất (log-out).
 * «Đổi mật khẩu» nằm trong hộp Hồ sơ. Chưa bật xác thực hai lớp → chấm đỏ trên vòng chữ tắt và nhãn ở dòng Xác thực hai lớp. Esc / bấm ra ngoài → đóng.
 */
function AccountMenu({ me, onSecurity, onPassword, onLogout }: { me: Me; onSecurity: () => void; onPassword: () => void; onLogout: () => void }) {
  const t = useT()
  const [open, setOpen] = useState(false)
  const box = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (!open) return
    const down = (e: MouseEvent) => { if (!box.current?.contains(e.target as Node)) setOpen(false) }
    const key = (e: KeyboardEvent) => { if (e.key === 'Escape') setOpen(false) }
    document.addEventListener('mousedown', down); document.addEventListener('keydown', key)
    return () => { document.removeEventListener('mousedown', down); document.removeEventListener('keydown', key) }
  }, [open])
  const words = me.displayName.trim().split(/\s+/)
  const initials = ((words[0]?.[0] ?? '') + (words.length > 1 ? words[words.length - 1][0] : '')).toUpperCase()
  const role = me.role === 'AITOGY_ADMIN' ? t('roleAdmin') : t('roleViewer')
  const pick = (f: () => void) => () => { setOpen(false); f() }
  const [profile, setProfile] = useState(false)
  return <div className="acct" ref={box}>
    <button type="button" className="acct-btn" aria-haspopup="menu" aria-expanded={open} onClick={() => setOpen(o => !o)}
      title={tx('Tài khoản – {a}', { a: `${me.displayName} · ${role}` })} aria-label={tx('Tài khoản – {a}', { a: me.displayName })}>
      <span className="acct-av">{initials || <Icon name="CircleUser" size={18} />}{!me.mfaEnabled && <i className="acct-dot" />}</span>
      <span className="acct-name">{me.displayName}</span>
    </button>
    {open && <div className="acct-menu" role="menu">
      <div className="acct-head"><b>{me.displayName}</b><span>{role}</span><span className="mono">{me.email}</span></div>
      <button type="button" role="menuitem" onClick={pick(() => setProfile(true))}><span className="acct-mi"><Icon name="CircleUser" size={16} />{tx('Hồ sơ')}</span></button>
      <button type="button" role="menuitem" onClick={pick(onSecurity)}><span className="acct-mi"><Icon name="ShieldUser" size={16} />{tx('Xác thực hai lớp')}</span>
        {!me.mfaEnabled && <span className="tag err">{tx('Chưa bật')}</span>}</button>
      <button type="button" role="menuitem" className="acct-out" onClick={pick(onLogout)}><span className="acct-mi"><Icon name="LogOut" size={16} />{t('logout')}</span></button>
    </div>}
    {profile && <Modal title={tx('Hồ sơ')} onClose={() => setProfile(false)}>
      <dl><dt>{tx('Tên')}</dt><dd>{me.displayName}</dd><dt>Email</dt><dd className="mono">{me.email}</dd><dt>{tx('Vai trò')}</dt><dd>{role}</dd>
        <dt>{tx('Xác thực hai lớp')}</dt><dd>{me.mfaEnabled ? tx('Đã bật') : tx('Chưa bật')}</dd></dl>
      <div className="actions">
        <button type="button" onClick={() => { setProfile(false); onPassword() }}><Icon name="KeyRound" size={16} />{t('changePassword')}</button>
        <button type="button" className="primary" onClick={() => setProfile(false)}>{tx('Đóng')}</button></div></Modal>}
  </div>
}

/** Khung 06: dự án đang chọn có cấu hình đập không (null = chưa biết / không tải được). */
function useHasDam(project: string): boolean | null {
  const [v, setV] = useState<boolean | null>(null)
  useEffect(() => {
    if (!project) { setV(null); return }
    let alive = true
    dsApi.dams(project).then(d => { if (alive) setV(d.length > 0) }, () => { if (alive) setV(null) })
    return () => { alive = false }
  }, [project])
  return v
}

/**
 * Khung 01 – chọn dự án (hồ sơ v3 – 1.2): ô «Dự án / tên» + ChevronsUpDown; bấm → danh sách tìm theo tên/mã (gõ không dấu được), Enter chọn mục đầu, Esc đóng.
 * Cả ứng dụng chuyển sang dự án đó, giữ nguyên màn hình đang mở. Chỉ liệt kê dự án tài khoản được xem; «Tất cả dự án» chỉ có ở Tổng quan.
 */
function ProjectSwitcher({ projects, allowAll }: { projects: Project[] | null; allowAll: boolean }) {
  const [cur, setCur] = useState(readProject())
  const [open, setOpen] = useState(false)
  const [q, setQ] = useState('')
  const [hi, setHi] = useState(0)
  const box = useRef<HTMLDivElement>(null)
  useEffect(() => { const on = (e: Event) => setCur((e as CustomEvent<string>).detail); window.addEventListener('aito-project', on); return () => window.removeEventListener('aito-project', on) }, [])
  useEffect(() => { if (projects?.length && !allowAll && !projects.some(p => p.projectId === cur)) saveProject(projects[0].projectId) }, [projects, allowAll, cur])
  useEffect(() => {
    if (!open) return
    const down = (e: MouseEvent) => { if (!box.current?.contains(e.target as Node)) setOpen(false) }
    document.addEventListener('mousedown', down); return () => document.removeEventListener('mousedown', down)
  }, [open])
  if (!projects || projects.length === 0) return null
  const selected = projects.find(p => p.projectId === cur)
  const isAll = allowAll && !selected
  const allLabel = tx('Tất cả dự án ({a})', { a: projects.length })
  const found = locDuAnTen(projects, q)
  const items: { id: string; name: string; code: string }[] = [...(allowAll && !q.trim() ? [{ id: '', name: allLabel, code: '' }] : []),
    ...found.map(p => ({ id: p.projectId, name: p.name, code: p.code }))]
  const pick = (id: string) => { saveProject(id); setOpen(false); setQ('') }
  return <div className="proj-switch" ref={box}>
    <button type="button" className="proj-btn" aria-haspopup="listbox" aria-expanded={open} onClick={() => { setOpen(o => !o); setHi(0) }}
      title={tx('Chọn dự án')} aria-label={tx('Chọn dự án – đang xem {a}', { a: isAll ? allLabel : selected?.name ?? '' })}>
      <span className="proj-btn-t"><small className="lbl">{tx('Dự án')}</small><b className="lbl">{isAll ? allLabel : selected?.name ?? '…'}</b></span>
      <Icon name="ChevronsUpDown" size={16} />
    </button>
    {open && <div className="proj-pop" role="dialog" aria-label={tx('Chọn dự án')}>
      <div className="proj-search"><Icon name="Search" size={14} />
        <input autoFocus value={q} placeholder={tx('Tìm theo tên hoặc mã…')} aria-label={tx('Tìm dự án theo tên hoặc mã')}
          onChange={e => { setQ(e.target.value); setHi(0) }}
          onKeyDown={e => {
            if (e.key === 'Escape') { setOpen(false); setQ('') }
            else if (e.key === 'ArrowDown') { e.preventDefault(); setHi(h => Math.min(items.length - 1, h + 1)) }
            else if (e.key === 'ArrowUp') { e.preventDefault(); setHi(h => Math.max(0, h - 1)) }
            else if (e.key === 'Enter' && items[hi]) { e.preventDefault(); pick(items[hi].id) }
          }} /></div>
      <ul role="listbox" aria-label={tx('Dự án')}>
        {items.length === 0 && <li className="muted small proj-none">{tx('Không tìm thấy.')}</li>}
        {items.map((p, i) => <li key={p.id || '*'} role="option" aria-selected={p.id === (isAll ? '' : cur)}>
          <button type="button" className={(i === hi ? 'hi ' : '') + (p.id === (isAll ? '' : cur) ? 'on' : '')} onMouseEnter={() => setHi(i)} onClick={() => pick(p.id)}>
            <b>{p.name}</b>{p.code && <span className="mono small muted">{p.code}</span>}</button></li>)}
      </ul>
    </div>}
  </div>
}

/** Khung 12 – Tìm nhanh: gõ ≥ 2 ký tự → gợi ý theo nhóm; Enter mở mục đầu; Esc đóng; Ctrl + K đưa con trỏ vào ô. */
function QuickSearch({ menus, go }: { menus: { id: string; label: string }[]; go: (r: string) => void }) {
  const [q, setQ] = useState('')
  const [res, setRes] = useState<KetQua | null>(null)
  const [show, setShow] = useState(false)
  const inp = useRef<HTMLInputElement>(null)
  useEffect(() => {
    const key = (e: KeyboardEvent) => { if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') { e.preventDefault(); inp.current?.focus(); setShow(true) } }
    window.addEventListener('keydown', key); return () => window.removeEventListener('keydown', key)
  }, [])
  useEffect(() => {
    if (!duTimKiem(q)) { setRes(null); return }
    let alive = true
    const t = setTimeout(() => { api.search(q.trim()).then(r => { if (alive) setRes(r) }, () => undefined) }, 200)
    return () => { alive = false; clearTimeout(t) }
  }, [q])
  const list: MucTim[] = duTimKiem(q) ? danhSachPhang(res ?? { sensors: [], points: [], projects: [] }, khopLenh(q, menus)) : []
  const open = (m: MucTim) => { if (m.projectId) saveProject(m.projectId); setShow(false); setQ(''); go(m.route) }
  const GROUP: Record<MucTim['kind'], string> = { sensor: tx('Cảm biến'), point: tx('Điểm đo'), project: tx('Dự án'), command: tx('Lệnh') }
  return <div className="qsearch" onBlur={e => { if (!e.currentTarget.contains(e.relatedTarget as Node)) setShow(false) }}>
    <Icon name="Search" size={16} className="qsearch-ico" />
    <input ref={inp} value={q} placeholder={tx('Tìm cảm biến, điểm, lệnh…')} aria-label={tx('Tìm nhanh')} onFocus={() => setShow(true)}
      onChange={e => { setQ(e.target.value); setShow(true) }}
      onKeyDown={e => { if (e.key === 'Escape') { setShow(false); inp.current?.blur() } else if (e.key === 'Enter' && list[0]) open(list[0]) }} />
    <kbd className="qsearch-kbd">Ctrl K</kbd>
    {show && duTimKiem(q) && <div className="acct-menu qsearch-menu" role="listbox">
      {list.length === 0 && <p className="muted small" style={{ padding: '8px 12px' }}>{res ? tx('Không tìm thấy.') : '…'}</p>}
      {list.map((m, i) => <Frag key={m.key}>{(i === 0 || list[i - 1].kind !== m.kind) && <div className="qsearch-group">{GROUP[m.kind]}</div>}
        <button type="button" role="option" onClick={() => open(m)}><b className={m.kind === 'command' ? '' : 'mono'}>{m.title}</b> <span className="muted small">{m.sub}</span></button></Frag>)}
    </div>}
  </div>
}

/** GD-2: hồ sơ cảnh báo chưa đóng của mọi dự án được xem – làm mới mỗi phút (số đỏ trên menu, chuông). GD-v3 1.2: kèm giờ cập nhật cuối + trạng thái máy chủ (ô «● Trực tuyến · hh:mm»). */
function useOpenAlarms(): { open: AlarmItem[]; at: Date | null; online: boolean } {
  const [s, setS] = useState<{ open: AlarmItem[]; at: Date | null; online: boolean }>({ open: [], at: null, online: true })
  useEffect(() => {
    let alive = true
    const load = () => api.openAlarms().then(x => { if (alive) setS({ open: x, at: new Date(), online: true }) },
      e => { if (alive) setS(p => ({ ...p, online: !(e instanceof ApiError && e.status === 0) })) })
    void load(); const t = setInterval(load, 60000)
    return () => { alive = false; clearInterval(t) }
  }, [])
  return s
}

/** Thanh trên (hồ sơ v3 – 1.2 «Trạng thái kết nối»): máy chủ trực tuyến và giờ cập nhật cuối theo múi giờ dự án – «● Trực tuyến · 07:27 (UTC+7)». */
function OnlinePill({ online, at, tz }: { online: boolean; at: Date | null; tz: string | null }) {
  const time = at ? gioMuiGio(at, tz) : '…'
  return <span className={'online-pill' + (online ? '' : ' off')} role="status" title={online ? tx('Máy chủ trực tuyến · cập nhật lúc {a}', { a: time }) : tx('Mất kết nối máy chủ – đang thử lại')}>
    <i aria-hidden="true" />{online ? tx('Trực tuyến') : tx('Mất kết nối')} · {time}
  </span>
}

/** Khung 13 – chuông: số = hồ sơ chưa xem CỦA DỰ ÁN ĐANG CHỌN («Tất cả dự án» → mọi dự án); bấm một mục → đúng hồ sơ ở trang Cảnh báo (đổi luôn dự án đang chọn). */
function Bell({ open, project, go }: { open: AlarmItem[]; project: string; go: (r: string) => void }) {
  const [show, setShow] = useState(false)
  const box = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (!show) return
    const down = (e: MouseEvent) => { if (!box.current?.contains(e.target as Node)) setShow(false) }
    const key = (e: KeyboardEvent) => { if (e.key === 'Escape') setShow(false) }
    document.addEventListener('mousedown', down); document.addEventListener('keydown', key)
    return () => { document.removeEventListener('mousedown', down); document.removeEventListener('keydown', key) }
  }, [show])
  const unread = chuaXem(open, project)
  const label = unread.length ? tx('Thông báo cảnh báo – {a} chưa xem', { a: unread.length }) : tx('Thông báo cảnh báo')
  return <div className="bell" ref={box}>
    <button type="button" className="icon bell-btn" aria-haspopup="menu" aria-expanded={show} onClick={() => setShow(v => !v)} title={label} aria-label={label}>
      <Icon name="Bell" size={18} />{unread.length > 0 && <span className="nav-badge">{unread.length}</span>}</button>
    {show && <div className="acct-menu bell-menu" role="menu">
      <div className="acct-head"><b>{tx('Cảnh báo chưa xem')}</b></div>
      {unread.length === 0 && <p className="muted small" style={{ padding: '8px 12px' }}>{tx('Không có cảnh báo mới.')}</p>}
      {unread.slice(0, 12).map(a => <button key={a.episodeId} type="button" role="menuitem" onClick={() => { setShow(false); saveProject(a.projectId); go(`canh-bao?o=${a.episodeId}`) }}>
        <TrangThai status={a.level}>{a.levelLabel}</TrangThai> <b className="mono">{a.pointCode ?? a.measurementCode}</b> <span className="muted small">{a.projectName ?? ''}</span></button>)}
      <button type="button" role="menuitem" onClick={() => { setShow(false); go('canh-bao') }}>{tx('Mở trang Cảnh báo')} <Icon name="ArrowUpRight" size={14} /></button>
    </div>}
  </div>
}

function Shell({ me, lang, setLang, onLogout, onRefresh }: { me: Me; lang: Lang; setLang: (l: Lang) => void; onLogout: () => void; onRefresh: () => void }) {
  const t = useT()
  const [projects, setProjects] = useState<Project[] | null>(null)
  useEffect(() => { api.projects().then(setProjects, () => setProjects([])) }, [])
  const [selProject, setSelProject] = useState(readProject())
  useEffect(() => { const on = (e: Event) => setSelProject((e as CustomEvent<string>).detail); window.addEventListener('aito-project', on); return () => window.removeEventListener('aito-project', on) }, [])
  const hasDam = useHasDam(selProject)
  // Khung 06: Dam Safe chỉ hiện với dự án có cấu hình đập (chưa biết → vẫn hiện, tránh nhấp nháy menu)
  const menus = menusFor(me.role).filter(m => m.id !== 'dam-safe' || hasDam !== false)
  const [route, go, replaceRoute] = useHashRoute()
  const [pwOpen, setPwOpen] = useState(false)
  const [secOpen, setSecOpen] = useState(false)
  const [navOpen, setNavOpen] = useState(false)
  /** Thu gọn thanh menu trái (chỉ còn biểu tượng); màn hình hẹp tự thu gọn lần đầu, sau đó nhớ lựa chọn. */
  const [mini, setMini] = useState(() => { try { const v = localStorage.getItem('aito.nav.mini'); return v === null ? window.innerWidth < 1280 : v === '1' } catch { return false } })
  useEffect(() => { try { localStorage.setItem('aito.nav.mini', mini ? '1' : '0') } catch { /* bỏ qua */ } }, [mini])
  // GD-2 (hồ sơ giao diện v3 – khung 05, 13; thay quyết định 27/11): số đỏ trên mục Cảnh báo = hồ sơ đang mở của dự án đang chọn (0 → ẩn); chuông = hồ sơ chưa xem của dự án đang chọn.
  const alarms = useOpenAlarms()
  const badge = huyHieu(alarms.open, selProject)
  const path = route.split('?')[0] // tham số chuyển trang (#/du-lieu?p=&m=) do trang đích tự đọc – nav.ts
  useEffect(() => { const to = LEGACY[path]; if (to) replaceRoute(to) }, [path]) // eslint-disable-line react-hooks/exhaustive-deps // đường dẫn cũ: thay tại chỗ, không chồng lịch sử
  const [top, sub] = path.split('/')
  const current = menus.find(m => m.id === top) ?? menus[0]
  // Nút "← Quay lại" dùng chung mọi màn hình: lùi đúng một bước của trình duyệt (cùng lịch sử với nút Back);
  // mở thẳng một trang con (không có bước trước) → về trang chính của menu đó.
  const prev = previousRoute()
  const parent = prev ? null : parentRoute(route)
  const backTo = prev ?? parent
  const backLabel = (() => {
    if (!backTo) return ''
    const [bp] = backTo.split('?')
    if (bp === path) return tx('Quay lại')
    const [bt, bs] = bp.split('/')
    const m = menus.find(x => x.id === bt)
    const subLabel = bs ? SUB_LABELS[bs] : undefined
    return m ? (subLabel ? `${t(m.label)} › ${tx(subLabel)}` : t(m.label)) : tx('Quay lại')
  })()

  let page
  if (current.id === 'tong-quan') page = <Lazy><Overview go={go} userName={me.displayName} project={selProject} /></Lazy>
  else if (current.id === 'ket-noi' && me.role === 'AITOGY_ADMIN') page = <Lazy><ConnectPage go={go} /></Lazy>
  else if (current.id === 'ban-do' && sub === '3d') page = <Lazy><Scene3D go={go} /></Lazy>
  else if (current.id === 'ban-do' && sub === 'do-hoa') page = <Lazy><DrawingView me={me} go={go} /></Lazy>
  else if (current.id === 'ban-do') page = <Suspense fallback={<div className="muted">…</div>}><MapPage me={me} /></Suspense>
  else if (current.id === 'cai-dat' && me.role === 'AITOGY_ADMIN') page = <Lazy><Setup me={me} tab={sub} go={go} /></Lazy>
  else if (current.id === 'du-lieu') page = <Lazy><DataHub me={me} tab={sub} go={go} /></Lazy>
  else if (current.id === 'canh-bao') page = <Lazy><AlarmCenter admin={me.role === 'AITOGY_ADMIN'} tab={sub} go={go} /></Lazy>
  else if (current.id === 'tools') page = <Lazy><ToolsPage tool={sub} go={id => go(id ? `tools/${id}` : 'tools')} /></Lazy>
  else if (current.id === 'dam-safe') page = <Lazy><DamSafePage me={me} tab={sub} go={go} /></Lazy>
  else page = <section className="card"><h2>{t(current.label)}</h2><p>{t('notYet')}</p><p className="muted">{t('notYetDetail')}</p></section>

  const subLabel = sub && SUB_LABELS[sub] ? tx(SUB_LABELS[sub]) : '' // Tools: tên công cụ do trang đặt qua PageTitle
  const crumbs = [t(current.label), ...(subLabel ? [subLabel] : [])]
  // Đầu trang (hồ sơ v3 – 1.2): «Nhóm › Dự án» + tiêu đề màu mực + vùng nút lệnh bên phải (PageActions). Tools không theo dự án.
  const proj = projects?.find(p => p.projectId === selProject) ?? null
  const projLabel = current.id === 'tools' ? null
    : proj ? proj.name : current.id === 'tong-quan' && projects?.length ? tx('Tất cả dự án') : null
  const head = dauTrang(tx(groupOf(current.id).label), projLabel, t(current.label), subLabel || null)
  const [titleOverride, setTitleOverride] = useState<string | null>(null)
  const [actionsEl, setActionsEl] = useActionsSlot()
  const groups = groupMenus(menus)
  return (
    <AssistProvider>
    <PageHeadProvider actionsEl={actionsEl} setTitle={setTitleOverride}>
    <div className={'shell' + (navOpen ? ' nav-open' : '') + (mini ? ' nav-mini' : '')}>
      <aside className="sidebar">
        <div className="brand"><img src={coSo('logo-aitogsm-toi.svg')} alt="" width={30} height={30} /><span className="lbl wordmark">Aito<span className="wm-gsm">GSM</span></span></div>
        <ProjectSwitcher projects={projects} allowAll={current.id === 'tong-quan'} />
        <nav aria-label={tx('Menu chính')}>
          {groups.map(g => <div key={g.id} className="nav-group" role="group" aria-label={tx(g.label)}>
            <div className="nav-group-t lbl">{tx(g.label)}</div>
            {g.items.map(m => (
              <a key={m.id} href={'#/' + m.id} className={(m.id === current.id ? 'on ' : '') + (m.ready ? '' : 'pending')}
                onClick={() => setNavOpen(false)} aria-current={m.id === current.id ? 'page' : undefined} title={t(m.label)}>
                <span className="num"><Icon name={MENU_ICONS[m.id] ?? 'Circle'} size={18} /></span><span className="lbl">{t(m.label)}</span>
                {m.id === 'canh-bao' && badge > 0 && <span className="nav-badge" aria-label={tx('{a} hồ sơ đang mở', { a: badge })}>{badge}</span>}
              </a>
            ))}
          </div>)}
        </nav>
        <Producer />
        <button type="button" className="nav-mini-btn" onClick={() => setMini(v => !v)} title={mini ? tx('Mở rộng') : tx('Thu gọn')} aria-label={mini ? tx('Mở rộng') : tx('Thu gọn')}>
          <Icon name={mini ? 'PanelLeftOpen' : 'PanelLeftClose'} size={18} /></button>
      </aside>
      <div className="main">
        {/* Thanh trên (hồ sơ v3 – 1.2): Tìm nhanh bên trái · Trực tuyến · chuông · VI/EN · tài khoản. Không còn logo AITOGY (QĐ chủ dự án 20/12/2026). */}
        <header className="topbar">
          <button type="button" className="icon burger" aria-label={tx('Mở menu')} title={tx('Mở menu')} onClick={() => setNavOpen(o => !o)}><Icon name="Menu" size={18} /></button>
          <QuickSearch menus={menus.map(m => ({ id: m.id, label: t(m.label) }))} go={go} />
          <div className="spacer" />
          <OnlinePill online={alarms.online} at={alarms.at} tz={proj?.timezone ?? null} />
          <Bell open={alarms.open} project={selProject} go={go} />
          <LangSwitch lang={lang} setLang={setLang} />
          <AccountMenu me={me} onSecurity={() => setSecOpen(true)} onPassword={() => setPwOpen(true)}
            onLogout={async () => { await api.logout().catch(() => undefined); onLogout(); go('tong-quan') }} />
        </header>
        <div className={'page-head' + (current.id === 'ban-do' ? ' page-head-map' : '')}>
          <div className="page-head-l">
            <div className="crumbs">
              {backTo && <button type="button" className="back-btn" onClick={() => { if (prev) window.history.back(); else navPush(parent!) }}
                title={tx('Quay lại {a}', { a: backLabel })} aria-label={tx('Quay lại {a}', { a: backLabel })}><Ico name="back" size={14} /></button>}
              {head.crumbs.map((c, i) => <Frag key={i}>{i > 0 && <span className="crumb-sep" aria-hidden="true">›</span>}<span>{c}</span></Frag>)}
            </div>
            <h1 className="page-title">{titleOverride ?? head.title}</h1>
          </div>
          <div className="page-head-actions" ref={setActionsEl} />
        </div>
        <main className={'content' + (current.id === 'ban-do' ? ' content-map' : '')}><KhungLoi key={current.id + '/' + (sub ?? '')}>{page}</KhungLoi></main>
      </div>
      {pwOpen && <ChangePassword onClose={() => setPwOpen(false)} />}
      {secOpen && <SecurityDialog me={me} onClose={() => setSecOpen(false)} onChanged={onRefresh} />}
      <Assistant route={path} crumbs={crumbs} admin={me.role === 'AITOGY_ADMIN'} />
    </div>
    </PageHeadProvider>
    </AssistProvider>
  )
}

function ChangePassword({ onClose }: { onClose: () => void }) {
  const t = useT()
  const [cur, setCur] = useState(''), [nw, setNw] = useState(''), [rep, setRep] = useState('')
  const [error, setError] = useState<unknown>(null)
  const [done, setDone] = useState(false)
  return (
    <Modal title={t('changePassword')} onClose={onClose}>
      {done ? <><div className="alert ok">{t('passwordChanged')}</div><div className="actions"><button className="primary" onClick={onClose}>{t('close')}</button></div></> :
        <form onSubmit={async e => {
          e.preventDefault(); setError(null)
          if (nw !== rep) { setError(t('passwordMismatch')); return }
          try { await api.changePassword(cur, nw); setDone(true) } catch (err) { setError(err) }
        }}>
          <label>{t('currentPassword')}<input type="password" autoComplete="current-password" required value={cur} onChange={e => setCur(e.target.value)} /></label>
          <label>{t('newPassword')}<input type="password" autoComplete="new-password" required minLength={12} maxLength={128} value={nw} onChange={e => setNw(e.target.value)} /></label>
          <label>{t('confirmPassword')}<input type="password" autoComplete="new-password" required value={rep} onChange={e => setRep(e.target.value)} /></label>
          <p className="muted small">{t('passwordRule')}</p>
          <ErrorBox error={error} />
          <div className="actions"><button type="button" onClick={onClose}>{t('cancel')}</button><button type="submit" className="primary">{t('save')}</button></div>
        </form>}
    </Modal>
  )
}
