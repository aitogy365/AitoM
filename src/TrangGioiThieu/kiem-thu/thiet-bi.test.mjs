// WEB-03 (AITOGY-GSM-WEB-R01 mục 3 + 5.2): trang «Thiết bị tương thích» /thiet-bi.
import { test } from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync, mkdtempSync } from 'node:fs'
import { join } from 'node:path'
import { tmpdir } from 'node:os'
import { xayDung } from '../xay-dung.mjs'
import { THIET_BI as T } from '../noi-dung.mjs'

const OUT = mkdtempSync(join(tmpdir(), 'trang-tb-'))
xayDung(OUT)
const H = readFileSync(join(OUT, 'thiet-bi', 'index.html'), 'utf8')
const main = H.slice(H.indexOf('<main'), H.indexOf('</main>'))

test('trang /thiet-bi tồn tại, có mục trên menu', () => {
  assert.match(H, /<title>Thiết bị tương thích AitoGSM<\/title>/)
  assert.match(H, /<a href="\/thiet-bi" aria-current="page">Thiết bị tương thích<\/a>/)
  assert.match(readFileSync(join(OUT, 'index.html'), 'utf8'), /<nav[^>]*>[\s\S]*<a href="\/thiet-bi">Thiết bị tương thích<\/a>/)
})

test('mở trang: 2 câu nguyên văn', () => {
  for (const c of T.moTrang) assert.ok(main.includes(c), c)
})

test('bảng «Đã kết nối và kiểm chứng» đúng nguyên văn', () => {
  const bang = main.slice(main.indexOf('<table'), main.indexOf('</table>'))
  assert.match(bang, /<caption>Đã kết nối và kiểm chứng<\/caption>/)
  assert.ok(bang.includes(T.daKetNoi.thietBi))
  assert.match(bang, new RegExp(`<th scope="row">${T.daKetNoi.camBienNhan}</th><td>${T.daKetNoi.camBien}</td>`))
})

test('khối «2 đường truyền dữ liệu»: (1) máy thu thập RS-485, (2) gateway 4G MQTT', () => {
  assert.match(main, /<h2>2 đường truyền dữ liệu<\/h2>/)
  const ol = main.slice(main.indexOf('<ol class="duong-truyen">'), main.indexOf('</ol>'))
  assert.equal((ol.match(/<li>/g) ?? []).length, 2)
  for (const d of T.duongTruyen) assert.ok(ol.includes(d.ten) && ol.includes(d.mo), d.ten)
})

test('khối «Thiết bị ngoài danh sách» + nút gửi tài liệu trỏ /lien-he?loai=thiet-bi', () => {
  for (const c of T.ngoaiDanhSach) assert.ok(main.includes(c), c)
  assert.match(main, new RegExp(`<a class="nut chinh" href="/lien-he\\?loai=thiet-bi"[^>]*>${T.nutGui}</a>`))
})

test('không có chữ hứa «mọi hãng, mọi cảm biến» (chuỗi cấm mục 4)', () => {
  assert.doesNotMatch(H, /mọi hãng|mọi cảm biến/i)
})
