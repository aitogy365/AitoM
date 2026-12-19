import { AssistProvider, Assistant } from './assist'
import { Fragment as Frag, lazy, Suspense, useCallback, useEffect, useRef, useState, type ReactNode } from 'react'
import { api, ApiError, type Lang, type Me } from './api'
import { LangContext, useT } from './i18n'
import { LEGACY, menusFor, SUB_LABELS } from './menus'
import { currentRoute, navPush, navReplace, previousRoute, readProject, saveProject, trackRoute } from './nav'
import { huyHieu } from './canhbao'
import { danhSachPhang, duTimKiem, khopLenh, type KetQua, type MucTim } from './timnhanh'
import { ds as dsApi } from './damsafe'
import { notify } from './actions'
import type { AlarmItem, Project } from './api'
import { setTxLang, tx } from './lang/tx'
import { AskHost, ContextMenuHost, UndoHost } from './actions'
import { Icon, MENU_ICONS } from './icons'
import { ErrorBox, Ico, Modal } from './ui'
import { MfaRequiredScreen, SecurityDialog } from './pages/Mfa'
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
  return (
    <div className="lang" role="group" aria-label="language">
      {(['vi', 'en'] as const).map(l => (
        <button key={l} type="button" className={l === lang ? 'on' : ''} onClick={() => setLang(l)}>{l === 'vi' ? 'VI' : 'EN'}</button>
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
        <div className="brand-row"><img src="/logo-aitogsm.svg" alt="" width={40} height={40} /><h1 className="wordmark">Aito<span className="wm-gsm">GSM</span></h1><LangSwitch lang={lang} setLang={setLang} /></div>
        <label>{t('email')}<input type="email" autoComplete="username" required value={email} onChange={e => setEmail(e.target.value)} /></label>
        <label>{t('password')}<input type="password" autoComplete="current-password" required value={password} onChange={e => setPassword(e.target.value)} /></label>
        {needCode && <label>{t('mfaCode')}<input autoFocus required inputMode="numeric" autoComplete="one-time-code" maxLength={11} value={code} onChange={e => setCode(e.target.value)} />
          <span className="muted small">{t('mfaCodeHint')}</span></label>}
        {needCode && <label className="check"><input type="checkbox" checked={trust} onChange={e => setTrust(e.target.checked)} />{t('trustDevice')}</label>}
        {needCode && trust && <p className="muted small">{t('trustDeviceHint')}</p>}
        <ErrorBox error={error} />
        <button type="submit" className="primary wide" disabled={busy}>{busy ? t('signingIn') : t('signIn')}</button>
        <a className="login-tools" href="#/tools">{tx('Dùng thử công cụ tính toán quan trắc miễn phí')} →</a>
        <Producer login />
      </form>
    </div>
  )
}

/**
 * Đơn vị phát triển (chủ dự án 27/11/2026 – "thật đẹp, chuyên nghiệp, thu hút"): nhãn PHÁT TRIỂN BỞI, thẻ trắng chứa logo AITOGY chuẩn
 * (Trust & Quality), nút đường dây nóng gọi được, dòng bản quyền. Chân menu trái (ẩn khi thu gọn) + dưới trang đăng nhập.
 */
function Producer({ login }: { login?: boolean }) {
  return <div className={login ? 'producer login-producer' : 'producer'}>
    {/* Chân menu trái chỉ còn Hotline + bản quyền (chủ dự án 27/11/2026); logo AITOGY đã ở thanh trên cùng */}
    {/* 29/11/2026 chủ dự án: trang đăng nhập bỏ logo ("cầu kỳ quá") – chỉ còn hotline + bản quyền, nền phẳng */}
    {/* 04/12/2026 chủ dự án: Trợ lý đặt TO, rõ ngay trên Hotline để người dùng nhớ (thay nút tròn góc dưới phải khi menu trái mở) */}
    {!login && <button type="button" className="assist-side" onClick={() => window.dispatchEvent(new Event('aito-assist'))}
      title={tx('Trợ lý – hỏi bất cứ điều gì (Ctrl + /)')}>
      <span className="assist-side-ico"><img src="/tro-ly-64.png" alt="" width={44} height={44} /></span>
      <span className="assist-side-t"><b>{tx('Trợ lý')}</b><small>{tx('Hỏi bất cứ điều gì')}</small></span>
    </button>}
    <a className="producer-tel" href="tel:+84867751331" title={tx('Gọi đường dây nóng hỗ trợ')} onClick={e => {
      // Khung 11: trên máy tính không gọi được – chép số vào bộ nhớ tạm
      if (!window.matchMedia('(pointer: coarse)').matches) { e.preventDefault(); void navigator.clipboard?.writeText('+84867751331').then(() => notify(tx('Đã chép số hotline +84 867 751 331.')), () => undefined) }
    }}>
      <span className="producer-ico" aria-hidden="true"><svg viewBox="0 0 24 24" width="15" height="15"><path fill="currentColor"
        d="M6.6 10.8a15.1 15.1 0 0 0 6.6 6.6l2.2-2.2a1 1 0 0 1 1-.25 11.4 11.4 0 0 0 3.6.57 1 1 0 0 1 1 1V20a1 1 0 0 1-1 1A17 17 0 0 1 3 4a1 1 0 0 1 1-1h3.5a1 1 0 0 1 1 1c0 1.25.2 2.45.57 3.57a1 1 0 0 1-.25 1z"/></svg></span>
      <span className="producer-tel-t"><small>{tx('Hotline hỗ trợ')}</small><b>+84 867 751 331</b></span>
    </a>
    <span className="producer-copy">© {new Date().getFullYear()} Aitogy Co.,Ltd · AitoGSM</span>
  </div>
}

/**
 * Khu vực tài khoản gọn (chủ dự án 27/11/2026): một nút (vòng chữ tắt + tên) → menu Bảo mật · Đổi mật khẩu · Đăng xuất.
 * Chưa bật xác thực 2 bước → chấm đỏ trên vòng chữ tắt và dòng Bảo mật. Esc / bấm ra ngoài → đóng.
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
    <button type="button" className="acct-btn" aria-haspopup="menu" aria-expanded={open} onClick={() => setOpen(o => !o)} title={`${me.displayName} · ${role}`}>
      <span className="acct-av">{initials}{!me.mfaEnabled && <i className="acct-dot" />}</span>
      <span className="acct-name">{me.displayName}</span><span className="acct-caret"><Icon name="ChevronDown" size={14} /></span>
    </button>
    {open && <div className="acct-menu" role="menu">
      <div className="acct-head"><b>{me.displayName}</b><span>{role}</span><span className="mono">{me.email}</span></div>
      <button type="button" role="menuitem" onClick={pick(() => setProfile(true))}><Icon name="User" size={14} />{tx('Hồ sơ')}</button>
      <button type="button" role="menuitem" onClick={pick(onSecurity)}>{t('security')}{!me.mfaEnabled && <span className="tag err">{tx('Chưa bật 2 bước')}</span>}</button>
      <button type="button" role="menuitem" onClick={pick(onPassword)}>{t('changePassword')}</button>
      <button type="button" role="menuitem" className="acct-out" onClick={pick(onLogout)}>{t('logout')}</button>
    </div>}
    {profile && <Modal title={tx('Hồ sơ')} onClose={() => setProfile(false)}>
      <dl><dt>{tx('Tên')}</dt><dd>{me.displayName}</dd><dt>Email</dt><dd className="mono">{me.email}</dd><dt>{tx('Vai trò')}</dt><dd>{role}</dd>
        <dt>{tx('Xác thực hai lớp')}</dt><dd>{me.mfaEnabled ? tx('Đã bật') : tx('Chưa bật')}</dd></dl>
      <div className="actions"><button type="button" className="primary" onClick={() => setProfile(false)}>{tx('Đóng')}</button></div></Modal>}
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
 * Khung 01 – chọn dự án: cả ứng dụng chuyển sang dự án đó, giữ nguyên màn hình đang mở. Chỉ liệt kê dự án tài khoản được xem;
 * «Tất cả dự án» chỉ có ở Tổng quan. Tìm theo tên / mã khi có nhiều dự án.
 */
function ProjectSwitcher({ projects, allowAll }: { projects: Project[] | null; allowAll: boolean }) {
  const [cur, setCur] = useState(readProject())
  useEffect(() => { const on = (e: Event) => setCur((e as CustomEvent<string>).detail); window.addEventListener('aito-project', on); return () => window.removeEventListener('aito-project', on) }, [])
  useEffect(() => { if (projects?.length && !allowAll && !projects.some(p => p.projectId === cur)) saveProject(projects[0].projectId) }, [projects, allowAll, cur])
  if (!projects || projects.length === 0) return null
  const value = allowAll && !projects.some(p => p.projectId === cur) ? '' : cur
  return <label className="proj-switch" title={tx('Dự án')}>
    <span className="lbl small">{tx('Dự án')}</span>
    <select value={value} onChange={e => saveProject(e.target.value)} aria-label={tx('Dự án')}>
      {allowAll && <option value="">{tx('Tất cả dự án ({a})', { a: projects.length })}</option>}
      {projects.map(p => <option key={p.projectId} value={p.projectId}>{p.name}</option>)}
    </select>
  </label>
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

/** GD-2: hồ sơ cảnh báo chưa đóng của mọi dự án được xem – làm mới mỗi phút (số đỏ trên menu, chuông). */
function useOpenAlarms(): AlarmItem[] {
  const [open, setOpen] = useState<AlarmItem[]>([])
  useEffect(() => {
    let alive = true
    const load = () => api.openAlarms().then(x => { if (alive) setOpen(x) }, () => undefined)
    void load(); const t = setInterval(load, 60000)
    return () => { alive = false; clearInterval(t) }
  }, [])
  return open
}

/** Khung 13 – chuông: số = hồ sơ chưa xem; mở ngăn danh sách, bấm một mục → đúng hồ sơ ở trang Cảnh báo (đổi luôn dự án đang chọn). */
function Bell({ open, go }: { open: AlarmItem[]; go: (r: string) => void }) {
  const [show, setShow] = useState(false)
  const box = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (!show) return
    const down = (e: MouseEvent) => { if (!box.current?.contains(e.target as Node)) setShow(false) }
    const key = (e: KeyboardEvent) => { if (e.key === 'Escape') setShow(false) }
    document.addEventListener('mousedown', down); document.addEventListener('keydown', key)
    return () => { document.removeEventListener('mousedown', down); document.removeEventListener('keydown', key) }
  }, [show])
  const unread = open.filter(a => !a.read)
  return <div className="bell" ref={box}>
    <button type="button" className="icon bell-btn" aria-haspopup="menu" aria-expanded={show} onClick={() => setShow(v => !v)}
      title={unread.length ? tx('Thông báo cảnh báo – {a} chưa xem', { a: unread.length }) : tx('Thông báo cảnh báo')}>
      <Icon name="Bell" size={18} />{unread.length > 0 && <span className="nav-badge">{unread.length}</span>}</button>
    {show && <div className="acct-menu bell-menu" role="menu">
      <div className="acct-head"><b>{tx('Cảnh báo chưa xem')}</b></div>
      {unread.length === 0 && <p className="muted small" style={{ padding: '8px 12px' }}>{tx('Không có cảnh báo mới.')}</p>}
      {unread.slice(0, 12).map(a => <button key={a.episodeId} type="button" role="menuitem" onClick={() => { setShow(false); saveProject(a.projectId); go(`canh-bao?o=${a.episodeId}`) }}>
        <span className={a.level === 'RED' ? 'tag err' : 'tag warn'}>{a.levelLabel}</span> <b className="mono">{a.measurementCode}</b> <span className="muted small">{a.projectName ?? ''}</span></button>)}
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
  /** Thu gọn thanh menu trái (chỉ còn số thứ tự); màn hình hẹp tự thu gọn lần đầu, sau đó nhớ lựa chọn. */
  const [mini, setMini] = useState(() => { try { const v = localStorage.getItem('aito.nav.mini'); return v === null ? window.innerWidth < 1280 : v === '1' } catch { return false } })
  useEffect(() => { try { localStorage.setItem('aito.nav.mini', mini ? '1' : '0') } catch { /* bỏ qua */ } }, [mini])
  // GD-2 (hồ sơ giao diện v3 – khung 05, 13; thay quyết định 27/11): số đỏ trên mục Cảnh báo = hồ sơ đang mở của dự án đang chọn (0 → ẩn); chuông = hồ sơ chưa xem.
  const open = useOpenAlarms()
  const badge = huyHieu(open, readProject())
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
  if (current.id === 'tong-quan') page = <Lazy><Overview go={go} userName={me.displayName} /></Lazy>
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

  const subLabel = sub && SUB_LABELS[sub] ? tx(SUB_LABELS[sub]) : sub && current.id === 'tools' ? sub : ''
  const crumbs = [t(current.label), ...(subLabel ? [subLabel] : [])]
  return (
    <AssistProvider>
    <div className={'shell' + (navOpen ? ' nav-open' : '') + (mini ? ' nav-mini' : '')}>
      <aside className="sidebar">
        <div className="brand"><img src="/logo-aitogsm-toi.svg" alt="" width={30} height={30} /><span className="lbl wordmark">Aito<span className="wm-gsm">GSM</span></span></div>
        <ProjectSwitcher projects={projects} allowAll={current.id === 'tong-quan'} />
        <nav>
          {menus.map(m => (
            <a key={m.id} href={'#/' + m.id} className={(m.id === current.id ? 'on ' : '') + (m.ready ? '' : 'pending')}
              onClick={() => setNavOpen(false)} aria-current={m.id === current.id ? 'page' : undefined} title={t(m.label)}>
              <span className="num"><Icon name={MENU_ICONS[m.id] ?? 'Circle'} size={18} /></span><span className="lbl">{t(m.label)}</span>
              {m.id === 'canh-bao' && badge > 0 && <span className="nav-badge" aria-label={tx('{a} hồ sơ đang mở', { a: badge })}>{badge}</span>}
            </a>
          ))}
        </nav>
        <Producer />
        <button type="button" className="nav-mini-btn" onClick={() => setMini(v => !v)} title={mini ? tx('Mở rộng') : tx('Thu gọn')} aria-label={mini ? tx('Mở rộng') : tx('Thu gọn')}>
          <Icon name={mini ? 'PanelLeftOpen' : 'PanelLeftClose'} size={18} /></button>
      </aside>
      <div className="main">
        <header className="topbar">
          <button type="button" className="icon burger" aria-label="menu" onClick={() => setNavOpen(o => !o)}><Icon name="Menu" size={18} /></button>
          {backTo && <button type="button" className="back-btn" onClick={() => { if (prev) window.history.back(); else navPush(parent!) }}
            title={tx('Quay lại {a}', { a: backLabel })} aria-label={tx('Quay lại {a}', { a: backLabel })}><Ico name="back" size={16} />{backLabel}</button>}
          <h2 className="page-title">{t(current.label)}{subLabel && <span className="page-sub">› {subLabel}</span>}</h2>
          <div className="spacer" />
          <QuickSearch menus={menus.map(m => ({ id: m.id, label: t(m.label) }))} go={go} />
          {/* Logo đơn vị phát triển luôn hiện trên thanh trên cùng (chủ dự án 27/11/2026) */}
          <span className="topbar-maker" title={tx('Phát triển bởi Aitogy Co.,Ltd · +84 867 751 331')}>
            <img src="/aitogy-logo.png" alt="AITOGY Co.,Ltd – Trust & Quality" width={96} height={36} /></span>
          <Bell open={open} go={go} />
          <LangSwitch lang={lang} setLang={setLang} />
          <AccountMenu me={me} onSecurity={() => setSecOpen(true)} onPassword={() => setPwOpen(true)}
            onLogout={async () => { await api.logout().catch(() => undefined); onLogout(); go('tong-quan') }} />
        </header>
        <main className={'content' + (current.id === 'ban-do' ? ' content-map' : '')}>{page}</main>
      </div>
      {pwOpen && <ChangePassword onClose={() => setPwOpen(false)} />}
      {secOpen && <SecurityDialog me={me} onClose={() => setSecOpen(false)} onChanged={onRefresh} />}
      <Assistant route={path} crumbs={crumbs} admin={me.role === 'AITOGY_ADMIN'} />
    </div>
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
