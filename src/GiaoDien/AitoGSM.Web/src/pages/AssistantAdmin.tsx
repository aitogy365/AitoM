import { useCallback, useEffect, useState } from 'react'
import { txLang } from '../lang/tx'
import { ErrorBox } from '../ui'

/**
 * Cài đặt › Hệ thống › Trợ lý AI (chủ dự án 29/11/2026: "nếu khách hàng muốn AI phải trả phí").
 * Bật chế độ AI cho từng khách hàng đến một ngày; xem lượt hỏi + token tháng này / tháng trước để tính phí.
 * Tệp có từ điển vi/en riêng (khai trong scripts/kiem-chuyen-ngu.mjs).
 */
const L = {
  vi: { title: 'Trợ lý AI – dịch vụ trả phí', intro: 'Trợ lý ngoại tuyến miễn phí cho mọi người dùng. Chế độ AI (Claude) chỉ dành cho khách hàng đã đăng ký: chọn ngày hết hạn rồi Lưu. Lượt hỏi và token được đếm theo tháng để tính phí.',
    notCfg: 'Máy chủ chưa được cấu hình Trợ lý AI – mọi người đang dùng trợ lý ngoại tuyến. Liên hệ quản trị hệ thống Aitogy để bật.', cfg: 'Máy chủ đã cấu hình AI',
    model: 'Mô hình', limit: 'Giới hạn mỗi người/ngày', cust: 'Khách hàng', until: 'AI đến hết ngày', state: 'Trạng thái', on: 'Đang dùng AI', off: 'Ngoại tuyến',
    thisM: 'Tháng này', lastM: 'Tháng trước', q: 'lượt', tok: 'token vào/ra', save: 'Lưu', clear: 'Tắt AI', internal: 'Quản trị AITOGY (nội bộ)', saved: 'Đã lưu',
    qTitle: 'Câu hỏi Trợ lý chưa hiểu / bị chê (30 ngày)', qIntro: 'Dùng để bổ sung bộ tri thức (kb/*.json) mỗi tuần. Không lưu tên người hỏi.', qQ: 'Câu hỏi', qN: 'Số lần', qMiss: 'Chưa hiểu', qDown: '👎', qUp: '👍', qMatched: 'Trợ lý đã trả lời bằng', qWhere: 'Màn hình', qNone: 'Chưa có câu nào.' },
  en: { title: 'AI Assistant – paid service', intro: 'The offline assistant is free for everyone. AI mode (Claude) is for subscribed customers only: pick an end date and Save. Questions and tokens are counted per month for billing.',
    notCfg: 'The AI assistant is not configured on the server – everyone uses the offline assistant. Contact the Aitogy system administrator to enable it.', cfg: 'AI configured on the server',
    model: 'Model', limit: 'Limit per user/day', cust: 'Customer', until: 'AI until', state: 'Status', on: 'AI active', off: 'Offline',
    thisM: 'This month', lastM: 'Last month', q: 'questions', tok: 'tokens in/out', save: 'Save', clear: 'Turn off AI', internal: 'AITOGY admins (internal)', saved: 'Saved',
    qTitle: 'Assistant questions not understood / disliked (30 days)', qIntro: 'Use weekly to extend the knowledge base (kb/*.json). Askers are not stored.', qQ: 'Question', qN: 'Times', qMiss: 'Not understood', qDown: '👎', qUp: '👍', qMatched: 'Answered with', qWhere: 'Screen', qNone: 'Nothing yet.' },
}
interface Use { questions: number; inputTokens: number; outputTokens: number; cacheReadTokens: number }
interface Plan { customerId: string; code: string; name: string; aiAssistantUntil: string | null; active: boolean; thisMonth: Use; lastMonth: Use }
interface QRow { question: string; count: number; last: string; matched: string | null; unanswered: number; up: number; down: number; routes: string[] }
interface Plans { configured: boolean; model: string; dailyLimitPerUser: number; internalUsage: { thisMonth: Use; lastMonth: Use }; customers: Plan[] }
const H = { 'X-Aito-Csrf': '1', 'Content-Type': 'application/json' }
const fmtU = (u: Use, t: typeof L.vi) => `${u.questions} ${t.q} · ${(u.inputTokens / 1000).toFixed(1)}k/${(u.outputTokens / 1000).toFixed(1)}k ${t.tok}`

export function AssistantAdmin() {
  const t = L[txLang() === 'en' ? 'en' : 'vi']
  const [d, setD] = useState<Plans | null>(null)
  const [err, setErr] = useState<unknown>(null)
  const [edit, setEdit] = useState<Record<string, string>>({})
  const [ok, setOk] = useState<string | null>(null)
  const [qs, setQs] = useState<{ total: number; unanswered: number; down: number; up: number; items: QRow[] } | null>(null)
  const load = useCallback(async () => {
    try { const r = await fetch('/api/v1/assistant/plans', { credentials: 'same-origin' }); if (!r.ok) throw new Error(r.statusText); setD(await r.json()) } catch (e) { setErr(e) }
    try { const r = await fetch('/api/v1/assistant/questions?days=30', { credentials: 'same-origin' }); if (r.ok) setQs(await r.json()) } catch { /* bỏ qua */ }
  }, [])
  useEffect(() => { void load() }, [load])
  const save = async (id: string, until: string | null) => {
    setErr(null); setOk(null)
    try {
      const r = await fetch(`/api/v1/customers/${id}/assistant`, { method: 'PUT', credentials: 'same-origin', headers: H, body: JSON.stringify({ until: until ? new Date(until + 'T23:59:59').toISOString() : null }) })
      if (!r.ok) throw new Error((await r.json().catch(() => null))?.detail ?? r.statusText)
      setOk(t.saved); await load()
    } catch (e) { setErr(e) }
  }
  if (!d) return <div className="card"><ErrorBox error={err} />…</div>
  return <div className="card">
    <h2>{t.title}</h2>
    <p className="muted">{t.intro}</p>
    <div className={'alert ' + (d.configured ? 'ok' : 'warn')}>{d.configured ? `${t.cfg} · ${t.model}: ${d.model} · ${t.limit}: ${d.dailyLimitPerUser}` : t.notCfg}</div>
    <ErrorBox error={err} />{ok && <div className="alert ok">{ok}</div>}
    <div className="table-wrap"><table><thead><tr><th>{t.cust}</th><th>{t.until}</th><th>{t.state}</th><th>{t.thisM}</th><th>{t.lastM}</th><th /></tr></thead>
      <tbody>
        <tr><td><i>{t.internal}</i></td><td>—</td><td>{d.configured ? <span className="tag ok">{t.on}</span> : <span className="tag off">{t.off}</span>}</td>
          <td className="small">{fmtU(d.internalUsage.thisMonth, t)}</td><td className="small">{fmtU(d.internalUsage.lastMonth, t)}</td><td /></tr>
        {d.customers.map(c => {
          const v = edit[c.customerId] ?? (c.aiAssistantUntil ? c.aiAssistantUntil.slice(0, 10) : '')
          return <tr key={c.customerId}>
            <td><b>{c.code}</b> · {c.name}</td>
            <td><input type="date" value={v} onChange={e => setEdit({ ...edit, [c.customerId]: e.target.value })} /></td>
            <td>{c.active ? <span className="tag ok">{t.on}</span> : <span className="tag off">{t.off}</span>}</td>
            <td className="small">{fmtU(c.thisMonth, t)}</td><td className="small">{fmtU(c.lastMonth, t)}</td>
            <td className="gc-act"><button type="button" className="small primary" disabled={!v} onClick={() => void save(c.customerId, v)}>{t.save}</button>
              {c.aiAssistantUntil && <button type="button" className="small" onClick={() => void save(c.customerId, null)}>{t.clear}</button>}</td>
          </tr>
        })}
      </tbody></table></div>
    <h3>{t.qTitle}</h3>
    <p className="muted small">{t.qIntro}{qs ? ` · ${qs.total} · ${t.qMiss}: ${qs.unanswered} · 👎 ${qs.down} · 👍 ${qs.up}` : ''}</p>
    {qs && qs.items.length > 0 ? <div className="table-wrap"><table><thead><tr><th>{t.qQ}</th><th className="num">{t.qN}</th><th className="num">{t.qMiss}</th><th className="num">👎</th><th className="num">👍</th><th>{t.qMatched}</th><th>{t.qWhere}</th></tr></thead>
      <tbody>{qs.items.map((r, i) => <tr key={i}><td>{r.question}</td><td className="num">{r.count}</td><td className="num">{r.unanswered || ''}</td><td className="num">{r.down || ''}</td><td className="num">{r.up || ''}</td>
        <td className="mono small">{r.matched ?? '—'}</td><td className="small">{r.routes.join(', ')}</td></tr>)}</tbody></table></div>
      : <div className="empty">{t.qNone}</div>}
  </div>
}
