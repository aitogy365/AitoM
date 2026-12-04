// Gộp bộ tri thức Trợ lý (kb/*.json) → public/assist-kb.json, kiểm tra cấu trúc và chạy bộ câu hỏi kiểm tra (kb/tests/*.json).
// Chạy trước mỗi lần build (npm run build). Không đạt ngưỡng → dừng build (không phát hành Trợ lý kém hơn).
// Ngưỡng giai đoạn 1 (29/11/2026): đúng ngay câu đầu ≥ 95 %, có trong 3 gợi ý đầu = 100 %.
import { readdirSync, readFileSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { search, setSynonyms } from '../src/assist-engine.ts'
import './extract-ui.mjs' // trích nhãn giao diện trước (ghi kb/90-giao-dien.json)

const DIR = 'kb', TESTS = join('kb', 'tests'), OUT = join('public', 'assist-kb.json')
const TOP1 = 0.95, TOP3 = 1.0
const KINDS = new Set(['screen', 'task', 'flow', 'trouble', 'term', 'concept', 'tool', 'model', 'advisor', 'ui', 'note'])
const fail = []
const items = [], seen = new Set()
let synonyms = {}
for (const f of readdirSync(DIR).filter(f => f.endsWith('.json')).sort()) {
  const d = JSON.parse(readFileSync(join(DIR, f), 'utf8'))
  if (f === 'dong-nghia.json') { synonyms = d.synonyms; continue }
  for (const it of d.items) {
    const at = `${f}#${it.id}`
    if (!it.id || seen.has(it.id)) fail.push(`${at}: id trống hoặc trùng`)
    seen.add(it.id)
    if (!KINDS.has(it.kind)) fail.push(`${at}: kind '${it.kind}' không hợp lệ`)
    if (!it.title?.vi || !it.title?.en) fail.push(`${at}: thiếu title vi/en`)
    if (!it.answer?.vi || !it.answer?.en) fail.push(`${at}: thiếu answer vi/en`)
    if (!Array.isArray(it.keys) || it.keys.length < (it.kind === 'ui' ? 1 : 2)) fail.push(`${at}: thiếu từ khóa`)
    if (!['all', 'admin'].includes(it.role)) fail.push(`${at}: role phải là all|admin`)
    it.steps ??= []
    if (it.kind === 'advisor') {
      if (!it.ask?.length || !it.rules?.length) fail.push(`${at}: advisor cần ask và rules`)
    }
    items.push(it)
  }
}
const ids = new Set(items.map(i => i.id))
// 04/12/2026: đường dẫn tools/<id> phải là công cụ còn trên danh sách Tools (sau các lần gỡ module) – đọc danh sách từ mã giao diện
const src = f => readFileSync(join('src', 'pages', f), 'utf8')
const q = s => [...s.matchAll(/'([a-z0-9-]+)'/g)].map(m => m[1])
const dsIds = q(src('DsTools.tsx').match(/export const DS_IDS = \[([^\]]*)\]/)[1])
const fcIds = q(src('FcTool.tsx').match(/export const FC_IDS: FcId\[\] = \[([^\]]*)\]/)[1])
const idsLine = src('Tools.tsx').match(/const IDS: ToolId\[\] = \[(.*)\]/)[1]
const fcOut = q((idsLine.match(/FC_IDS\.filter\(([^)]*)\)/) ?? ['', ''])[1])
const toolIds = new Set([...dsIds, ...q(idsLine.replace(/\.\.\.FC_IDS\.filter\([^)]*\)/, '')), ...fcIds.filter(x => !fcOut.includes(x))])
for (const it of items) for (const r of [it.route, ...(it.tour ?? []).map(t => t.route)].filter(Boolean))
  if (r.startsWith('tools/') && !toolIds.has(r.split('/')[1])) fail.push(`${it.id}: route '${r}' – công cụ không còn trên danh sách Tools`)
for (const it of items) {
  for (const r of it.related ?? []) if (!ids.has(r)) fail.push(`${it.id}: related '${r}' không tồn tại`)
  for (const r of it.rules ?? []) if (!ids.has(r.go)) fail.push(`${it.id}: rule.go '${r.go}' không tồn tại`)
}
const kb = { version: new Date().toISOString().slice(0, 10), synonyms, items }
setSynonyms(synonyms)

// ---- bộ câu hỏi kiểm tra
let n = 0, top1 = 0, top3 = 0
const miss = []
for (const f of readdirSync(TESTS).filter(f => f.endsWith('.json')).sort()) {
  for (const t of JSON.parse(readFileSync(join(TESTS, f), 'utf8')).tests) {
    if (!ids.has(t.want)) { fail.push(`tests/${f}: '${t.want}' không tồn tại`); continue }
    n++
    const r = search(kb, t.q, t.route ?? 'ban-do', t.role !== 'viewer')
    const ok1 = r[0]?.item.id === t.want && r[0].score >= 3
    const ok3 = r.slice(0, 3).some(x => x.item.id === t.want)
    if (ok1) top1++
    if (ok3) top3++
    if (!ok1) miss.push(`  ${ok3 ? '~' : '✗'} "${t.q}" → cần ${t.want}; được ${r.slice(0, 3).map(x => `${x.item.id}:${x.score.toFixed(1)}`).join(' ')}`)
  }
}
if (fail.length) { console.error('Bộ tri thức có lỗi:\n' + fail.join('\n')); process.exit(1) }
writeFileSync(OUT, JSON.stringify(kb))
const p1 = n ? top1 / n : 1, p3 = n ? top3 / n : 1
console.log(`Bộ tri thức: ${items.length} mục · kiểm tra ${n} câu · đúng câu đầu ${(p1 * 100).toFixed(1)} % · trong 3 gợi ý ${(p3 * 100).toFixed(1)} %`)
if (miss.length && (process.env.KB_VERBOSE || p1 < TOP1 || p3 < TOP3)) console.log(miss.join('\n'))
if (p1 < TOP1 || p3 < TOP3) { console.error(`Chưa đạt ngưỡng (≥ ${TOP1 * 100} % câu đầu, ${TOP3 * 100} % trong 3 gợi ý) – bổ sung từ khóa/mục rồi build lại.`); process.exit(1) }
