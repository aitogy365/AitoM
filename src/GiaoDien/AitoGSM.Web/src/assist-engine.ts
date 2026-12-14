// Bộ hiểu câu hỏi ngoại tuyến của Trợ lý (tách riêng để kiểm thử bằng Node – scripts/build-kb.mjs chạy bộ câu hỏi kiểm tra mỗi lần build).
// Chuẩn hóa tiếng Việt (bỏ dấu), mở rộng đồng nghĩa chuyên ngành, chấm điểm mục tri thức.
export type L = { vi: string; en: string }
export interface TourStep { route?: string; text?: string; selector?: string; say: L }
/** Câu hỏi lại của mục tư vấn (advisor) và luật chọn mục khuyến nghị. */
export interface AskStep { id: string; q: L; opts: { v: string; l: L }[] }
export interface AdvisorRule { when: Record<string, string>; go: string; why: L }
export interface KbItem {
  id: string; kind: 'screen' | 'task' | 'flow' | 'trouble' | 'term' | 'concept' | 'tool' | 'model' | 'advisor' | 'ui' | 'note'
  route?: string; role: 'all' | 'admin'; title: L; keys: string[]; answer: L; steps: L[]; tour?: TourStep[]; related?: string[]
  ask?: AskStep[]; rules?: AdvisorRule[]
  /** Trọng số mục (mặc định 1). Mục kiến thức chuyên môn < 1 để câu hỏi về CÔNG CỤ / thao tác trong phần mềm vẫn ra mục hướng dẫn tương ứng. */
  weight?: number
}
export interface Kb { version: string; synonyms?: Record<string, string[]>; items: KbItem[] }

/** Chuẩn hóa tiếng Việt: chữ thường, bỏ dấu, đ → d, bỏ ký tự lạ. */
export function norm(s: string): string {
  return s.toLowerCase().normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/đ/g, 'd').replace(/[^a-z0-9\s]/g, ' ').replace(/\s+/g, ' ').trim()
}
const STOP = new Set(['la', 'cua', 'va', 'cho', 'toi', 'minh', 'em', 'anh', 'chi', 'the', 'nao', 'lam', 'sao', 'o', 'dau', 'gi', 'co', 'khong', 'duoc', 'can', 'muon',
  'de', 'mot', 'cac', 'nhung', 'nay', 'do', 'thi', 'ma', 'voi', 'trong', 'tren', 'bi', 'hay', 'nen', 'ra', 'vao', 'giup', 'xin', 'hoi', 've', 'nhu', 'khi', 'neu',
  'how', 'i', 'a', 'an', 'to', 'is', 'are', 'what', 'where', 'my', 'of', 'in', 'on', 'the', 'do', 'does', 'can', 'for', 'and', 'with', 'should', 'which'])
const toks = (s: string) => norm(s).split(' ').filter(w => w.length > 1 && !STOP.has(w))

// ---- đồng nghĩa: biến thể → cụm chuẩn (cụm chuẩn được thêm vào câu hỏi trước khi chấm điểm)
let SYN: [string, string][] = []
export function setSynonyms(map: Record<string, string[]> | undefined) {
  SYN = []
  for (const [canon, vars] of Object.entries(map ?? {})) for (const v of vars) SYN.push([` ${norm(v)} `, norm(canon)])
  SYN.sort((a, b) => b[0].length - a[0].length)
}
export function expand(q: string): string {
  let nq = ` ${norm(q)} `
  const add: string[] = []
  for (const [v, c] of SYN) if (nq.includes(v)) add.push(c)
  if (add.length) nq += add.join(' ') + ' '
  return nq
}

const cache = new WeakMap<KbItem, { title: Set<string>; keys: Set<string>; body: Set<string>; nkeys: string[] }>()
function prep(it: KbItem) {
  let c = cache.get(it)
  if (!c) {
    c = {
      title: new Set(toks(it.title.vi + ' ' + it.title.en)), keys: new Set(it.keys.flatMap(toks)),
      body: new Set(toks(it.answer.vi + ' ' + it.steps.map(x => x.vi).join(' '))), nkeys: it.keys.map(norm).filter(Boolean),
    }
    cache.set(it, c)
  }
  return c
}

export interface Match { item: KbItem; score: number }
/** Chấm điểm: cụm từ khóa trùng nguyên (mạnh, cụm dài hơn mạnh hơn) + từ trùng tiêu đề/từ khóa/nội dung + ưu tiên màn hình đang mở. */
export function search(kb: Kb, q: string, route: string, admin: boolean): Match[] {
  if (kb.synonyms && !SYN.length) setSynonyms(kb.synonyms)
  const nq = expand(q), qt = [...new Set(toks(nq))]
  if (!qt.length && nq.trim().length < 2) return []
  const out: Match[] = []
  const why = /\b(sao|tai sao|loi|khong (co|len|chay|duoc|thay|ket noi|doc)|why|error|not|fail|failed|missing)\b/.test(nq)
  const where = /\b(o dau|cho nao|nut|o nhap|bam vao|nam o|where|button|field)\b/.test(nq)
  const qn = norm(q)
  for (const it of kb.items) {
    if (it.role === 'admin' && !admin) continue
    const p = prep(it)
    if (it.kind === 'ui') {
      // nhãn giao diện: khớp khi câu hỏi chứa nguyên nhãn, hoặc một đoạn liền ≥ 3 từ chiếm ≥ 60 % nhãn; hỏi "ở đâu / nút" thì ưu tiên hẳn
      let s = 0, full = false
      for (const nk of p.nkeys) {
        if (nk.length <= 3) continue
        const lw = nk.split(' ')
        if (nq.includes(` ${nk} `)) { full = true; s = Math.max(s, (qn === nk ? 10 : 5) + lw.length * 1.5); continue }
        if (lw.length >= 4) for (let n = lw.length - 1; n >= Math.max(3, Math.ceil(lw.length * 0.6)); n--) {
          let hit = false
          for (let i = 0; i + n <= lw.length; i++) if (nq.includes(` ${lw.slice(i, i + n).join(' ')} `)) { hit = true; break }
          if (hit) { s = Math.max(s, 3 + n * 1.2); break }
        }
      }
      // nhãn thuộc màn hình đang mở được ưu tiên (04/12/2026: hỏi "nút Xuất báo cáo" ở Báo cáo thì chỉ đúng nút của Báo cáo)
      const here = it.route && (route === it.route || route.startsWith(it.route + '/')) ? 5 : 0
      if (s > 0) out.push({ item: it, score: (where ? s + (full ? 26 : 20) : s * 0.8) + here, len: 0 } as Match)
      continue
    }
    if (it.kind === 'note') { let s = 0; for (const w of qt) if (p.body.has(w)) s += 0.35; if (s >= 2) out.push({ item: it, score: Math.min(s, 3.5) }); continue }
    let s = 0, kh = 0
    let len = 0
    for (const nk of p.nkeys) {
      if (nq.includes(` ${nk} `)) { const w = nk.split(' ').length; s += 6 + w * 2; kh++; len = Math.max(len, w) }
      else if (nk.length > 4 && nq.includes(nk)) s += 2.5
    }
    if (kh > 1) s += (kh - 1) * 1.5
    for (const w of qt) { if (p.title.has(w)) s += 2.5; if (p.keys.has(w)) s += 2; else if (p.body.has(w)) s += 0.5 }
    if (it.route && (route === it.route || route.startsWith(it.route + '/'))) s += 0.8
    if (why && it.kind === 'trouble') s += 2
    if (!why && it.kind === 'trouble') s -= 1
    if (s > 0) out.push({ item: it, score: s * (it.weight ?? 1), len } as Match)
  }
  // cụm từ khóa dài nhất (cụ thể nhất) khớp trong câu hỏi thắng: +4 cho các mục có cụm dài nhất (≥ 3 từ)
  const top = Math.max(0, ...out.map(m => (m as Match & { len: number }).len ?? 0))
  if (top >= 3) for (const m of out) if ((m as Match & { len: number }).len === top) m.score += 4
  return out.sort((a, b) => b.score - a.score).slice(0, 4)
}

/** Mục tư vấn: chọn luật đầu tiên khớp mọi câu trả lời đã có. */
export function advise(it: KbItem, answers: Record<string, string>): AdvisorRule | null {
  return it.rules?.find(r => Object.entries(r.when).every(([k, v]) => v === '*' || answers[k] === v)) ?? null
}
