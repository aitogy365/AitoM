// WEB-06 (AITOGY-GSM-WEB-R01 mục 3): «Điều khoản sử dụng» /dieu-khoan và «Bảo mật dữ liệu» /bao-mat – trang khung, nhãn bản thảo.
import { test } from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync, readdirSync, statSync, mkdtempSync } from 'node:fs'
import { join, relative } from 'node:path'
import { tmpdir } from 'node:os'
import { xayDung } from '../xay-dung.mjs'
import { NHAN_MUC_3 } from '../noi-dung.mjs'

const OUT = mkdtempSync(join(tmpdir(), 'trang-pl-'))
xayDung(OUT)
const doc = p => readFileSync(join(OUT, p), 'utf8')

for (const [duong, ten] of [['dieu-khoan', 'Điều khoản sử dụng'], ['bao-mat', 'Bảo mật dữ liệu']]) {
  test(`/${duong}: h1 «${ten}», đầu trang ghi «Bản thảo — đang được rà soát pháp lý»`, () => {
    const h = doc(`${duong}/index.html`)
    const main = h.slice(h.indexOf('<main'), h.indexOf('</main>'))
    assert.match(main, new RegExp(`<h1>${ten}</h1>`))
    const iBan = main.indexOf(`<p class="ban-thao" role="note">${NHAN_MUC_3.banThao}</p>`)
    assert.ok(iBan > 0, 'thiếu nhãn bản thảo')
    assert.ok(iBan < main.indexOf('<h1>') + 200, 'nhãn bản thảo phải ở đầu trang')
    assert.match(h, new RegExp(`<title>${ten} — AitoGSM</title>`))
  })
}

test('mọi biểu mẫu trên mọi trang đều liên kết đến /bao-mat (bản EN: /en/bao-mat)', () => {
  const html = d => readdirSync(d).flatMap(f => { const p = join(d, f); return statSync(p).isDirectory() ? html(p) : f.endsWith('.html') ? [p] : [] })
  let soForm = 0
  for (const p of html(OUT)) {
    const h = readFileSync(p, 'utf8')
    for (const m of h.matchAll(/<form[\s\S]*?<\/form>/g)) { soForm++; assert.match(m[0], /^en[\\/]/.test(relative(OUT, p)) ? /<a href="\/en\/bao-mat">/ : /<a href="\/bao-mat">/, p) }
  }
  assert.ok(soForm >= 2)
})

test('chân trang liên kết tới cả hai trang pháp lý', () => {
  const h = doc('index.html')
  assert.match(h, /<a href="\/dieu-khoan">/); assert.match(h, /<a href="\/bao-mat">/)
})
