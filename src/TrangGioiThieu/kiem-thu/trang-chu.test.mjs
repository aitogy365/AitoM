// WEB-02 (AITOGY-GSM-WEB-R01 mục 3 + 5.1): trang chủ «/».
import { test } from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync, mkdtempSync } from 'node:fs'
import { join } from 'node:path'
import { tmpdir } from 'node:os'
import { xayDung } from '../xay-dung.mjs'
import { TRANG_CHU, CHAN_TRANG } from '../noi-dung.mjs'

const OUT = mkdtempSync(join(tmpdir(), 'trang-tc-'))
xayDung(OUT)
const H = readFileSync(join(OUT, 'index.html'), 'utf8')
const main = H.slice(H.indexOf('<main'), H.indexOf('</main>'))
const viTri = s => { const i = main.indexOf(s); assert.ok(i >= 0, `thiếu: ${s}`); return i }

test('bố cục đúng thứ tự: hero → 4 khối lợi ích → dải thiết bị → Tools → AITOGY', () => {
  const thuTu = [TRANG_CHU.cauChinh, TRANG_CHU.khoi[0].tieuDe, TRANG_CHU.khoi[3].tieuDe, 'href="/thiet-bi"', '>Dùng thử Tools</a>', TRANG_CHU.aitogy[0]].map(viTri)
  assert.deepEqual([...thuTu].sort((a, b) => a - b), thuTu)
})

test('hero: câu chính là h1, câu phụ, 3 nút CTA đúng nhãn và đích', () => {
  assert.match(main, new RegExp(`<h1[^>]*>${TRANG_CHU.cauChinh.replace(/\./g, '\\.')}</h1>`))
  viTri(TRANG_CHU.cauPhu)
  const [tools, trinhDien, thietBi] = TRANG_CHU.cta
  assert.match(main, new RegExp(`<a class="nut chinh" href="/app/#/tools"[^>]*>${tools}</a>`))
  assert.match(main, new RegExp(`<a class="nut" href="/lien-he\\?loai=trinh-dien"[^>]*>${trinhDien}</a>`))
  assert.match(main, new RegExp(`<a class="nut" href="/lien-he\\?loai=thiet-bi"[^>]*>${thietBi}</a>`))
})

test('4 khối lợi ích: tiêu đề h3 + 2 câu + 1 ảnh màn hình kèm nhãn «Dữ liệu thử»', () => {
  assert.equal(TRANG_CHU.khoi.length, 4)
  for (const k of TRANG_CHU.khoi) {
    assert.match(main, new RegExp(`<h3>${k.tieuDe}</h3>`))
    assert.equal(k.cau.length, 2)
    k.cau.forEach(viTri)
  }
  // hero + 4 khối = 5 ảnh, mỗi ảnh đều mang nhãn «Dữ liệu thử» (ảnh chụp từ dự án giả lập)
  assert.equal((main.match(/<figure class="anh-man-hinh/g) ?? []).length, 5)
  assert.equal((main.match(/<span class="nhan-du-lieu-thu">Dữ liệu thử<\/span>/g) ?? []).length, 5)
})

test('dải «Thiết bị tương thích» rút gọn: 4 dòng máy, liên kết /thiet-bi', () => {
  for (const m of ['ACE ADL-200A', 'Huasi DCT20S', 'Geositer VW-RTU', 'Seneca Z-8AI']) assert.match(main, new RegExp(`<li>${m}</li>`))
})

test('khối Tools: nút «Dùng thử Tools» trỏ /app/#/tools', () => {
  assert.match(main, /<a class="nut chinh" href="\/app\/#\/tools"[^>]*>Dùng thử Tools<\/a>/)
})

test('chân trang: hotline (tel:), email, địa chỉ, liên kết pháp lý, ©', () => {
  const chan = H.slice(H.indexOf('<footer'), H.indexOf('</footer>'))
  assert.match(chan, /<a href="tel:\+84867751331"[^>]*>Hotline \+84 867 751 331<\/a>/)
  assert.ok(chan.includes(`mailto:${CHAN_TRANG.email}`))
  assert.ok(chan.includes(CHAN_TRANG.diaChi))
  assert.match(chan, /<a href="\/dieu-khoan">Điều khoản sử dụng<\/a>/)
  assert.match(chan, /<a href="\/bao-mat">Bảo mật dữ liệu<\/a>/)
  assert.ok(chan.includes('© 2026 Aitogy Co., Ltd'))
})

test('màn 375 px: CSS không đặt bề rộng cố định lớn hơn màn hình, ảnh co theo khung', () => {
  const css = readFileSync(join(OUT, 'css/trang.css'), 'utf8')
  assert.doesNotMatch(css.replace(/max-width:\s*\d+px/g, ''), /(^|[^-])width:\s*(3[8-9]\d|[4-9]\d\d|\d{4,})px/)
  assert.match(css, /img\s*\{[^}]*max-width:\s*100%/)
  assert.match(css, /overflow-wrap:\s*anywhere|overflow-wrap:\s*break-word/)
})
