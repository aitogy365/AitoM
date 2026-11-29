// Bộ hiểu câu hỏi ngoại tuyến của Trợ lý (tách riêng để kiểm thử bằng Node): chuẩn hóa tiếng Việt + chấm điểm bộ tri thức.
export type L = { vi: string; en: string }
export interface TourStep { route?: string; text?: string; selector?: string; say: L }
export interface KbItem { id: string; kind: 'screen' | 'task' | 'flow' | 'trouble' | 'term'; route?: string; role: 'all' | 'admin'; title: L; keys: string[]; answer: L; steps: L[]; tour?: TourStep[] }
export interface Kb { version: string; items: KbItem[] }

/** Chuẩn hóa tiếng Việt: chữ thường, bỏ dấu, đ → d, bỏ ký tự lạ. */
export function norm(s: string): string {
  return s.toLowerCase().normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/đ/g, 'd').replace(/[^a-z0-9\s]/g, ' ').replace(/\s+/g, ' ').trim()
}
const STOP = new Set(['la', 'cua', 'va', 'cho', 'toi', 'minh', 'em', 'anh', 'chi', 'the', 'nao', 'lam', 'sao', 'o', 'dau', 'gi', 'co', 'khong', 'duoc', 'can', 'muon', 'de', 'mot', 'cac', 'nhung', 'nay', 'do', 'thi', 'ma', 'voi', 'trong', 'tren', 'how', 'i', 'a', 'to', 'is', 'what', 'where', 'my', 'of', 'in', 'on'])
const toks = (s: string) => norm(s).split(' ').filter(w => w.length > 1 && !STOP.has(w))

export interface Match { item: KbItem; score: number }
/** Chấm điểm mục tri thức: cụm từ khóa trùng nguyên (mạnh) + từ trùng tiêu đề/từ khóa/nội dung + ưu tiên màn hình đang mở. */
export function search(kb: Kb, q: string, route: string, admin: boolean): Match[] {
  const nq = ` ${norm(q)} `, qt = toks(q)
  if (!qt.length && nq.trim().length < 2) return []
  const out: Match[] = []
  for (const it of kb.items) {
    if (it.role === 'admin' && !admin) continue
    let s = 0
    for (const k of it.keys) { const nk = norm(k); if (nk && nq.includes(` ${nk} `)) s += 6 + nk.split(' ').length * 2; else if (nk.length > 3 && nq.includes(nk)) s += 3 }
    const title = new Set(toks(it.title.vi + ' ' + it.title.en)), keys = new Set(it.keys.flatMap(toks)), body = new Set(toks(it.answer.vi + ' ' + it.steps.map(x => x.vi).join(' ')))
    for (const w of qt) { if (title.has(w)) s += 2.5; if (keys.has(w)) s += 2; else if (body.has(w)) s += 0.6 }
    if (it.route && (route === it.route || route.startsWith(it.route + '/'))) s += 0.8
    if (it.kind === 'trouble' && /(sao|khong|loi|tai sao|why|error|not)/.test(nq)) s += 1
    if (s > 0) out.push({ item: it, score: s })
  }
  return out.sort((a, b) => b.score - a.score).slice(0, 4)
}

