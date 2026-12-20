import { createContext, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { txLang } from './lang/tx'
import { Ico, NavButton, type Tip } from './ui'
import { Icon } from './icons'
import { navPush, openDataPage, openOnMap, readProject } from './nav'
import { advise, norm, search } from './assist-engine'

/**
 * TRỢ LÝ AitoGSM – bản 3 (chủ dự án 29/11/2026: "trợ lý chạy theo con trỏ làm rối mắt; cần trợ lý thông minh hiểu mọi ngóc ngách,
 * luồng công việc, hiểu ý người dùng, điều hướng và hướng dẫn thao tác").
 * · Nút cố định gọn góc phải dưới (không chạy theo chuột, không bong bóng tự hiện). Ctrl + / mở nhanh.
 * · Khung hỏi–đáp: gõ câu tự nhiên (có dấu hay không dấu) → câu trả lời + các bước + nút "Mở màn hình" và "Chỉ cho tôi" (chỉ tay từng bước trên giao diện).
 * · Bộ tri thức chung /assist-kb.json (mọi màn hình, quy trình, sự cố, thuật ngữ) – cùng nguồn với chế độ AI trên máy chủ.
 * · Chế độ AI (Claude) cho khách hàng đã đăng ký (trả phí); không có AI → chế độ ngoại tuyến, miễn phí. AI lỗi → tự về ngoại tuyến.
 * · Nhận mã cảm biến (vd. PZ101) → tìm trong dự án đang chọn → mở số liệu / vị trí trên bản đồ.
 */
import type { Kb, KbItem, L, TourStep } from './assist-engine'
import { coSo } from './coso'
const lang = () => (txLang() === 'en' ? 'en' : 'vi') as 'vi' | 'en'
const t2 = (l: L | undefined) => (l ? l[lang()] || l.vi : '')
const T = (vi: string, en: string) => (lang() === 'en' ? en : vi)

// ======================================================================= ngữ cảnh: trang gửi "việc cần làm" + vị trí chi tiết
interface AssistState { tips: Tip[]; where: string[] }
const Ctx = createContext<{ set: (k: string, v: AssistState | null) => void } | null>(null)
const StateCtx = createContext<Record<string, AssistState>>({})

export function AssistProvider({ children }: { children: ReactNode }) {
  const [items, setItems] = useState<Record<string, AssistState>>({})
  const api = useMemo(() => ({ set: (k: string, v: AssistState | null) => setItems(cur => {
    if (v === null) { if (!(k in cur)) return cur; const n = { ...cur }; delete n[k]; return n }
    if (JSON.stringify(cur[k]) === JSON.stringify(v)) return cur
    return { ...cur, [k]: v }
  }) }), [])
  return <Ctx.Provider value={api}><StateCtx.Provider value={items}>{children}</StateCtx.Provider></Ctx.Provider>
}

/** Trang/hộp thoại gửi việc cần làm và vị trí chi tiết cho Trợ lý (gỡ khi đóng). */
export function useAssist(tips: Tip[], where: string[] = []) {
  const c = useContext(Ctx)
  const key = useRef(`a${Math.random()}`).current
  const v = JSON.stringify({ tips, where })
  useEffect(() => { c?.set(key, { tips, where }) }, [v]) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => () => c?.set(key, null), []) // eslint-disable-line react-hooks/exhaustive-deps
}

const CODE_RX = /\b([A-Za-z]{1,5}[-_.]?\d{1,4}[A-Za-z]?)\b/

let kbCache: Promise<Kb> | null = null
const loadKb = () => (kbCache ??= fetch(coSo('assist-kb.json'), { cache: 'no-cache' }).then(r => r.json() as Promise<Kb>).catch(() => ({ version: '', items: [] })))

// ======================================================================= chỉ tay trên giao diện
/** Tìm phần tử cần chỉ: theo selector hoặc theo nhãn hiển thị (menu, thẻ, nút, tiêu đề khối). */
function findTarget(step: TourStep): HTMLElement | null {
  if (step.selector) return document.querySelector<HTMLElement>(step.selector)
  if (!step.text) return null
  const want = norm(step.text)
  const cands = Array.from(document.querySelectorAll<HTMLElement>('nav a, .tabs button, [role=tab], button, a.btn, legend, h2, h3, h4, summary, .field-label, label'))
    .filter(e => !e.closest('.assist-panel, .assist-spot') && e.offsetParent !== null)
  return cands.find(e => norm(e.textContent ?? '') === want) ?? cands.find(e => norm(e.textContent ?? '').startsWith(want)) ?? cands.find(e => norm(e.textContent ?? '').includes(want)) ?? null
}

function Spotlight({ steps, onClose }: { steps: TourStep[]; onClose: () => void }) {
  const [i, setI] = useState(0)
  const [rect, setRect] = useState<DOMRect | null>(null)
  const [missing, setMissing] = useState(false)
  const st = steps[i]
  useEffect(() => {
    let alive = true, tries = 0
    if (st.route) navPush(st.route)
    const look = () => {
      if (!alive) return
      const el = findTarget(st)
      if (el) { el.scrollIntoView({ block: 'center', behavior: 'smooth' }); setTimeout(() => alive && setRect(el.getBoundingClientRect()), 250); setMissing(false) }
      else if (++tries < 12) setTimeout(look, 250)
      else { setRect(null); setMissing(true) }
    }
    setRect(null); setTimeout(look, st.route ? 350 : 50)
    const re = () => { const el = findTarget(st); if (el) setRect(el.getBoundingClientRect()) }
    window.addEventListener('resize', re); window.addEventListener('scroll', re, true)
    return () => { alive = false; window.removeEventListener('resize', re); window.removeEventListener('scroll', re, true) }
  }, [i]) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { const k = (e: KeyboardEvent) => { if (e.key === 'Escape') onClose() }; document.addEventListener('keydown', k); return () => document.removeEventListener('keydown', k) }, [onClose])
  const pad = 6
  const box = rect ? { left: rect.left - pad, top: rect.top - pad, width: rect.width + 2 * pad, height: rect.height + 2 * pad } : null
  const below = box ? box.top + box.height + 140 < window.innerHeight : true
  const tipStyle = box ? { left: Math.min(Math.max(8, box.left), window.innerWidth - 300), top: below ? box.top + box.height + 10 : Math.max(8, box.top - 120) } : { left: window.innerWidth / 2 - 150, top: 120 }
  return <div className="assist-spot" role="dialog" aria-label={T('Hướng dẫn từng bước', 'Step-by-step guide')}>
    {box && <div className="assist-ring" style={box} />}
    <div className="assist-tip" style={tipStyle}>
      <b>{T('Bước', 'Step')} {i + 1}/{steps.length}</b>
      <p>{t2(st.say)}</p>
      {missing && <p className="small muted">{T('Chưa thấy mục này trên màn hình – có thể cần chọn dự án trước hoặc tài khoản không có quyền.', 'Not visible yet – you may need to pick a project first or lack permission.')}</p>}
      <div className="assist-tip-act">
        <button type="button" className="small" onClick={onClose}>{T('Đóng', 'Close')}</button>
        {i > 0 && <NavButton kind="back" small onClick={() => setI(i - 1)}>{T('Trước', 'Back')}</NavButton>}
        {i < steps.length - 1 ? <NavButton kind="next" small onClick={() => setI(i + 1)}>{T('Tiếp', 'Next')}</NavButton>
          : <button type="button" className="small primary" onClick={onClose}>{T('Xong', 'Done')}</button>}
      </div>
    </div>
  </div>
}

// ======================================================================= khung Trợ lý
interface Action { label: string; run: () => void }
interface Msg { from: 'me' | 'bot'; text: string; title?: string; steps?: string[]; actions?: Action[]; chips?: KbItem[]; ai?: boolean
  /** câu hỏi gốc + mục đã trả lời → cho phép đánh giá 👍/👎 (vòng học) */
  q?: string; matched?: string; score?: number; fb?: boolean }

const CSRF = { 'X-Aito-Csrf': '1', 'Content-Type': 'application/json', Accept: 'application/json' }

export function Assistant({ route, crumbs, admin }: { route: string; crumbs: string[]; admin: boolean }) {
  const items = useContext(StateCtx)
  const live = Object.values(items)
  const tips = live.flatMap(x => x.tips)
  const where = [...crumbs, ...(live.map(x => x.where).sort((a, b) => b.length - a.length)[0] ?? [])]
  const todo = tips.filter(t => t.kind === 'todo' || t.kind === 'err').length
  const [open, setOpen] = useState(false)
  // Khung Trợ lý mở ở GIỮA màn hình, kéo thanh tiêu đề để di chuyển tùy ý (chủ dự án 04/12/2026); mở lại → về giữa
  const [pos, setPos] = useState<{ x: number; y: number } | null>(null)
  const drag = useRef<{ dx: number; dy: number } | null>(null)
  useEffect(() => { if (open) setPos(null) }, [open])
  const startDrag = (e: React.PointerEvent<HTMLElement>) => {
    if ((e.target as HTMLElement).closest('button, a, input, select')) return
    const box = (e.currentTarget.parentElement as HTMLElement).getBoundingClientRect()
    drag.current = { dx: e.clientX - box.left, dy: e.clientY - box.top }
    setPos({ x: box.left, y: box.top })
    e.currentTarget.setPointerCapture(e.pointerId)
  }
  const moveDrag = (e: React.PointerEvent<HTMLElement>) => {
    if (!drag.current) return
    const w = (e.currentTarget.parentElement as HTMLElement).offsetWidth
    setPos({ x: Math.min(Math.max(e.clientX - drag.current.dx, 80 - w), window.innerWidth - 80), y: Math.min(Math.max(e.clientY - drag.current.dy, 0), window.innerHeight - 48) })
  }
  const endDrag = () => { drag.current = null }
  const [kb, setKb] = useState<Kb | null>(null)
  const [msgs, setMsgs] = useState<Msg[]>([])
  const [q, setQ] = useState('')
  const [busy, setBusy] = useState(false)
  const [ai, setAi] = useState<{ ai: boolean; reason?: string } | null>(null)
  const [tour, setTour] = useState<TourStep[] | null>(null)
  const listRef = useRef<HTMLDivElement>(null)
  const inputRef = useRef<HTMLInputElement>(null)
  const path = route.split('?')[0]

  useEffect(() => { if (open && !kb) void loadKb().then(setKb) }, [open, kb])
  useEffect(() => { if (open && !ai) void fetch('/api/v1/assistant/status', { credentials: 'same-origin' }).then(r => r.ok ? r.json() : { ai: false }).then(setAi).catch(() => setAi({ ai: false })) }, [open, ai])
  useEffect(() => {
    const k = (e: KeyboardEvent) => {
      if ((e.ctrlKey || e.metaKey) && e.key === '/') { e.preventDefault(); setOpen(o => !o) }
      else if (e.key === 'Escape' && open && !tour) setOpen(false)
    }
    document.addEventListener('keydown', k); return () => document.removeEventListener('keydown', k)
  }, [open, tour])
  useEffect(() => { if (open) setTimeout(() => inputRef.current?.focus(), 50) }, [open])
  // nút Trợ lý lớn ở menu trái (trên Hotline – 04/12/2026) mở / đóng cùng khung này
  useEffect(() => { const on = () => setOpen(o => !o); window.addEventListener('aito-assist', on); return () => window.removeEventListener('aito-assist', on) }, [])
  useEffect(() => { listRef.current?.scrollTo({ top: listRef.current.scrollHeight, behavior: 'smooth' }) }, [msgs, busy])

  /** Mục tri thức của màn hình đang mở (gợi ý khi chưa hỏi). */
  const here = useMemo(() => !kb ? [] : kb.items.filter(it => (admin || it.role === 'all') && it.route && (path === it.route || path.startsWith(it.route + '/') || it.route.startsWith(path + '/') || it.route === path.split('/')[0])).slice(0, 5), [kb, path, admin])

  function answerOf(it: KbItem): Msg {
    if (it.kind === 'advisor') return advMsg(it, {})
    const acts: Action[] = []
    if (it.route && it.route !== path) acts.push({ label: T('Mở màn hình', 'Open screen'), run: () => navPush(it.route!) })
    if (it.tour?.length) acts.push({ label: T('Chỉ cho tôi', 'Show me'), run: () => { setTour(it.tour!); setOpen(false) } })
    return { from: 'bot', title: t2(it.title), text: t2(it.answer), steps: it.steps.map(t2), actions: acts }
  }

  /** Tư vấn có hỏi lại: hỏi lần lượt từng câu (nút chọn), đủ thì chọn mục khuyến nghị theo luật và giải thích vì sao. */
  function advMsg(it: KbItem, answers: Record<string, string>): Msg {
    const next = it.ask?.find(a => !(a.id in answers))
    if (next) return { from: 'bot', title: t2(it.title), text: (Object.keys(answers).length ? '' : t2(it.answer) + ' ') + t2(next.q),
      actions: next.opts.map(o => ({ label: t2(o.l), run: () => setMsgs(m => [...m, { from: 'me', text: t2(o.l) }, advMsg(it, { ...answers, [next.id]: o.v })]) })) }
    const rule = advise(it, answers)
    const target = rule && kb?.items.find(x => x.id === rule.go)
    if (!target) return { from: 'bot', text: T('Chưa có khuyến nghị cho lựa chọn này – gọi hỗ trợ +84 867 751 331.', 'No recommendation yet – call +84 867 751 331.') }
    const a = answerOf(target)
    return { ...a, title: `${T('Khuyến nghị', 'Recommendation')}: ${t2(target.title)}`, text: `${t2(rule!.why) || ''} ${a.text}`.trim(), q: t2(it.title), matched: it.id }
  }

  const feedback = (q: string, matched: string | null, score: number | null, helpful: boolean | null, mode: 'offline' | 'ai') => {
    void fetch('/api/v1/assistant/feedback', { method: 'POST', credentials: 'same-origin', headers: CSRF, body: JSON.stringify({ question: q, route: path, matched, score, helpful, mode }) }).catch(() => { /* bỏ qua */ })
  }
  const rate = (i: number, helpful: boolean) => setMsgs(ms => ms.map((m, j) => {
    if (j !== i || m.fb !== undefined || !m.q) return m
    feedback(m.q, m.matched ?? null, m.score ?? null, helpful, m.ai ? 'ai' : 'offline')
    return { ...m, fb: helpful }
  }))

  const show = (it: KbItem) => setMsgs(m => [...m, { from: 'me', text: t2(it.title) }, { ...answerOf(it), q: t2(it.title), matched: it.id }])

  const ask = async (text: string) => {
    const qq = text.trim(); if (!qq || busy) return
    setQ(''); setMsgs(m => [...m, { from: 'me', text: qq }]); setBusy(true)
    try {
      const k = kb ?? await loadKb(); if (!kb) setKb(k)
      const extra: Msg[] = []
      // 1) mã cảm biến/điểm đo → tìm trong dự án đang chọn
      const code = qq.match(CODE_RX)?.[1]
      const project = readProject()
      if (code && project && /\d/.test(code)) {
        try {
          const r = await fetch(`/api/v1/projects/${project}/map/search?q=${encodeURIComponent(code)}`, { credentials: 'same-origin' })
          const found = r.ok ? await r.json() as { objectKind: string; objectId: string; code: string; name: string; located: boolean }[] : []
          const pts = found.filter(f => f.objectKind === 'POINT').slice(0, 3)
          if (pts.length) extra.push({ from: 'bot', title: T(`Tìm thấy ${pts.map(p => p.code).join(', ')}`, `Found ${pts.map(p => p.code).join(', ')}`), text: T('Mở số liệu hoặc vị trí của điểm đo:', 'Open the point’s data or location:'),
            actions: pts.flatMap(p => [{ label: T(`Số liệu ${p.code}`, `${p.code} data`), run: () => openDataPage(project, { point: p.objectId }) },
              ...(p.located ? [{ label: T(`${p.code} trên bản đồ`, `${p.code} on map`), run: () => openOnMap(project, p.objectId) }] : [])]) })
          else if (r.ok) extra.push({ from: 'bot', text: T(`Không thấy "${code}" trong dự án đang chọn. Kiểm tra mã hoặc chọn đúng dự án ở màn Dữ liệu/Bản đồ.`, `"${code}" not found in the current project.`) })
        } catch { /* bỏ qua */ }
      }
      // 2) AI (khách hàng đã đăng ký) – lỗi thì về ngoại tuyến
      if (ai?.ai) {
        try {
          const r = await fetch('/api/v1/assistant/ask', { method: 'POST', credentials: 'same-origin', headers: CSRF,
            body: JSON.stringify({ question: qq, route: path, where, tips: tips.map(t => t.text), lang: lang(), history: msgs.slice(-6).map(m => ({ from: m.from, text: m.title ? `${m.title}: ${m.text}` : m.text })) }) })
          if (r.ok) {
            const a = await r.json() as { answer: string; steps?: string[]; actions?: { label: string; route?: string; kb?: string }[] }
            const acts: Action[] = (a.actions ?? []).flatMap(x => {
              const it = x.kb ? k.items.find(i => i.id === x.kb) : undefined
              if (x.route) return [{ label: x.label, run: () => navPush(x.route!) }]
              if (it?.tour) return [{ label: x.label, run: () => { setTour(it.tour!); setOpen(false) } }]
              return []
            })
            setMsgs(m => [...m, ...extra, { from: 'bot', text: a.answer, steps: a.steps, actions: acts, ai: true, q: qq, matched: 'ai' }])
            return
          }
          if (r.status === 402 || r.status === 403) setAi({ ai: false, reason: (await r.json().catch(() => null))?.detail })
        } catch { /* về ngoại tuyến */ }
      }
      // 3) ngoại tuyến
      const hits = search(k, qq, path, admin)
      if (hits.length && hits[0].score >= 3) {
        const main = { ...answerOf(hits[0].item), q: qq, matched: hits[0].item.id, score: Math.round(hits[0].score * 10) / 10 }
        main.chips = hits.slice(1).filter(h => h.score >= 2).map(h => h.item)
        setMsgs(m => [...m, ...extra, main])
      } else if (extra.length) setMsgs(m => [...m, ...extra])
      else { feedback(qq, null, hits[0]?.score ?? null, null, 'offline'); setMsgs(m => [...m, { from: 'bot', text: T('Tôi chưa hiểu rõ câu hỏi. Thử diễn đạt khác (vd. "thêm cảm biến", "đặt ngưỡng", "xuất báo cáo", "cảm biến không có số"), chọn một gợi ý bên dưới, hoặc gọi hỗ trợ +84 867 751 331.',
        'I did not quite get that. Try other words (e.g. "add sensor", "set thresholds", "export report"), pick a suggestion, or call +84 867 751 331.'), chips: hits.map(h => h.item).concat(here).slice(0, 4) }]) }
    } finally { setBusy(false) }
  }

  const quick = kb ? kb.items.filter(it => ['luong-du-an-moi', 'su-co-khong-co-so', 'xuat-excel', 'dat-nguong', 'geoconvert', 'doi-mat-khau'].includes(it.id) && (admin || it.role === 'all')) : []
  return <>
    <button type="button" className={'assist-fab2' + (open ? ' on' : '')} onClick={() => setOpen(o => !o)} aria-expanded={open}
      title={T('Trợ lý – hỏi bất cứ điều gì (Ctrl + /)', 'Assistant – ask anything (Ctrl + /)')} aria-label={T('Trợ lý', 'Assistant')}>
      {/* GD-v3 1.x (khung 10): biểu tượng message-circle-question thay ảnh – nút nổi chỉ hiện khi menu trái thu gọn / màn hình hẹp */}
      <Icon name="MessageCircleQuestion" size={22} />{todo > 0 && !open && <b>{todo}</b>}
    </button>
    {open && <aside className={'assist-panel' + (pos ? ' moved' : '')} role="complementary" aria-label={T('Trợ lý', 'Assistant')}
      style={pos ? { left: pos.x, top: pos.y } : undefined}>
      <header onPointerDown={startDrag} onPointerMove={moveDrag} onPointerUp={endDrag} onPointerCancel={endDrag}
        title={T('Kéo để di chuyển khung Trợ lý', 'Drag to move the Assistant')}>
        <Icon name="MessageCircleQuestion" size={18} /><b>{T('Trợ lý AitoGSM', 'AitoGSM Assistant')}</b>
        <span className={'assist-mode' + (ai?.ai ? ' ai' : '')} title={ai?.ai ? T('Trả lời bằng AI (Claude)', 'Answers by AI (Claude)') : (ai?.reason ?? T('Bộ tri thức ngoại tuyến – miễn phí', 'Offline knowledge base – free'))}>{ai?.ai ? 'AI' : T('Ngoại tuyến', 'Offline')}</span>
        <button type="button" className="icon" aria-label={T('Đóng', 'Close')} onClick={() => setOpen(false)}>×</button>
      </header>
      <div className="assist-ctx">
        <div className="assist-where">{where.map((w, i) => <span key={i}>{w}</span>)}</div>
        {tips.length > 0 && <ul className="assist">{tips.slice(0, 5).map((t, i) => <li key={i} className={t.kind}>{t.text}</li>)}</ul>}
      </div>
      <div className="assist-chat" ref={listRef}>
        {msgs.length === 0 && <div className="assist-hello">
          <p>{T('Xin chào! Hãy hỏi tôi bằng câu bình thường, ví dụ "làm sao thêm cảm biến", "PZ101 sao không có số", "xuất báo cáo tháng". Tôi sẽ giải thích, mở đúng màn hình và chỉ từng bước.',
            'Hi! Ask in plain words, e.g. "how to add a sensor", "why does PZ101 have no data", "monthly report". I will explain, open the right screen and point the way.')}</p>
          {here.length > 0 && <><h4>{T('Ở màn hình này', 'On this screen')}</h4><div className="assist-chips">{here.map(it => <button key={it.id} type="button" onClick={() => show(it)}>{t2(it.title)}</button>)}</div></>}
          {quick.length > 0 && <><h4>{T('Hay hỏi', 'Popular')}</h4><div className="assist-chips">{quick.map(it => <button key={it.id} type="button" onClick={() => show(it)}>{t2(it.title)}</button>)}</div></>}
        </div>}
        {msgs.map((m, i) => m.from === 'me'
          ? <div key={i} className="assist-me">{m.text}</div>
          : <div key={i} className="assist-bot">
            {m.title && <b>{m.title}</b>}
            <p>{m.text}</p>
            {m.steps && m.steps.length > 0 && <ol className="assist-steps">{m.steps.map((s, j) => <li key={j}>{s}</li>)}</ol>}
            {m.actions && m.actions.length > 0 && <div className="assist-acts">{m.actions.map((a, j) => <button key={j} type="button" className={j === 0 ? 'small primary' : 'small'} onClick={a.run}>{a.label}</button>)}</div>}
            {m.chips && m.chips.length > 0 && <div className="assist-chips"><span className="small muted">{T('Liên quan:', 'Related:')}</span>{m.chips.map(it => <button key={it.id} type="button" onClick={() => show(it)}>{t2(it.title)}</button>)}</div>}
            {m.ai && <span className="assist-ai-tag">AI</span>}
            {m.q && <div className="assist-fb">{m.fb === undefined
              ? <><span>{T('Trả lời này có đúng ý bạn?', 'Was this helpful?')}</span><button type="button" onClick={() => rate(i, true)} aria-label="👍">👍</button><button type="button" onClick={() => rate(i, false)} aria-label="👎">👎</button></>
              : <span>{m.fb ? T('Cảm ơn bạn!', 'Thanks!') : T('Đã ghi nhận – AITOGY sẽ bổ sung hướng dẫn.', 'Noted – we will improve this answer.')}</span>}</div>}
          </div>)}
        {busy && <div className="assist-bot assist-typing"><span /><span /><span /></div>}
      </div>
      <form className="assist-input" onSubmit={e => { e.preventDefault(); void ask(q) }}>
        <input ref={inputRef} value={q} onChange={e => setQ(e.target.value)} placeholder={T('Hỏi bất cứ điều gì…', 'Ask anything…')} aria-label={T('Câu hỏi', 'Question')} />
        <button type="submit" className="primary" disabled={!q.trim() || busy}>{T('Gửi', 'Send')}</button>
      </form>
      <footer><a href="tel:+84867751331"><Ico name="phone" size={14} />{T('Hỗ trợ trực tiếp', 'Hotline')}: +84 867 751 331</a></footer>
    </aside>}
    {tour && <Spotlight steps={tour} onClose={() => { setTour(null) }} />}
  </>
}

/** "Bạn đang ở" ngay trong màn hình + danh sách việc cần làm; đồng thời gửi cho nút Trợ lý chung. */
export function Where({ path, tips }: { path: string[]; tips?: Tip[] }) {
  useAssist(tips ?? [], path)
  const en = txLang() === 'en'
  return <div className="where">
    <nav className="crumbs" aria-label={en ? 'You are here' : 'Bạn đang ở'}><span className="crumb-k">{en ? 'You are here' : 'Bạn đang ở'}</span>
      {path.map((p, i) => <span key={i} className={i === path.length - 1 ? 'crumb on' : 'crumb'}>{p}</span>)}</nav>
    {tips && tips.length > 0 && <ul className="assist">{tips.map((t, i) => <li key={i} className={t.kind}>{t.text}</li>)}</ul>}
  </div>
}
