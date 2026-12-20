// WEB-04 (AITOGY-GSM-WEB-R01 mục 3 + 5.3): trang «Dịch vụ và chi phí» /dich-vu.
import { test } from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync, mkdtempSync } from 'node:fs'
import { join } from 'node:path'
import { tmpdir } from 'node:os'
import { xayDung } from '../xay-dung.mjs'
import { DICH_VU as T } from '../noi-dung.mjs'

const OUT = mkdtempSync(join(tmpdir(), 'trang-dv-'))
xayDung(OUT)
const H = readFileSync(join(OUT, 'dich-vu', 'index.html'), 'utf8')
const main = H.slice(H.indexOf('<main'), H.indexOf('</main>'))

test('trang /dich-vu có tiêu đề theo 5.6 và mục menu', () => {
  assert.match(H, /<title>Dịch vụ và chi phí — AitoGSM<\/title>/)
  assert.match(H, /<a href="\/dich-vu" aria-current="page">Dịch vụ và chi phí<\/a>/)
})

test('hai trường hợp chi phí, đúng nguyên văn', () => {
  assert.ok(main.includes(T.moTrang))
  assert.equal(T.truongHop.length, 2)
  for (const th of T.truongHop) {
    assert.match(main, new RegExp(`<h2>${th.ten}</h2>`))
    th.cau.forEach(c => assert.ok(main.includes(c), c))
  }
})

test('quy trình dịch vụ 5 bước theo thứ tự', () => {
  const ol = main.slice(main.indexOf('<ol class="quy-trinh">'), main.indexOf('</ol>', main.indexOf('<ol class="quy-trinh">')))
  const li = [...ol.matchAll(/<li>([^<]+)<\/li>/g)].map(m => m[1])
  assert.deepEqual(li, T.quyTrinh)
  assert.equal(li.length, 5)
})

test('giá theo liên hệ + nút «Nhận báo giá dịch vụ» → /lien-he?loai=bao-gia', () => {
  assert.ok(main.includes(T.gia))
  assert.match(main, new RegExp(`<a class="nut chinh" href="/lien-he\\?loai=bao-gia"[^>]*>${T.nutBaoGia}</a>`))
})

test('không xuất hiện bất kỳ con số tiền nào trên trang', () => {
  const chu = H.replace(/<[^>]+>/g, ' ')
  assert.doesNotMatch(chu, /₫|\bđ\b|\bđồng\b|VND|VNĐ|USD|\$|triệu|tỷ|nghìn|\b\d{1,3}([.,]\d{3})+\b|\d+\s*(k|K)\b/)
})
