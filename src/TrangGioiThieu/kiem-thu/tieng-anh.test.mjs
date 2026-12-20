// WEB-12 (AITOGY-GSM-WEB-R01 mục 0 + 2): bản tiếng Anh các trang công khai – lời EN DO CHỦ DỰ ÁN CẤP (noi-dung.en.mjs).
// Chưa đủ lời EN → không sinh trang /en/ nào, không hiện nút chuyển ngôn ngữ (không tự dịch). Đủ lời → sinh /en/…, lang="en", hreflang hai chiều.
import { test } from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync, existsSync, mkdtempSync } from 'node:fs'
import { join } from 'node:path'
import { tmpdir } from 'node:os'
import { xayDung, TRANG, tepCua } from '../xay-dung.mjs'
import { EN, enDayDu, khuonRong, choThieu } from '../ngon-ngu.mjs'
import * as VI from '../noi-dung.mjs'
import { NHAN } from '../nhan-giao-dien.mjs'

const CONG_KHAI = TRANG.filter(t => t.chiMuc).map(t => t.duong)

test('khuôn EN có ĐÚNG các khóa của bản VI (để chủ dự án điền), hiện chưa có lời → chưa đủ', () => {
  const vi = { ...Object.fromEntries(Object.entries(VI)), NHAN }
  assert.deepEqual(khuonRong(EN), khuonRong(vi))
  assert.equal(enDayDu(EN), false)
  assert.ok(choThieu(EN).length > 20)
})

test('chưa đủ lời EN: không sinh /en/, không có nút chuyển ngôn ngữ, không có hreflang', () => {
  const out = mkdtempSync(join(tmpdir(), 'trang-en0-'))
  xayDung(out)
  assert.equal(existsSync(join(out, 'en')), false)
  const h = readFileSync(join(out, 'index.html'), 'utf8')
  assert.doesNotMatch(h, /hreflang|lang-switch|href="\/en\//)
})

/** Bộ lời EN GIẢ chỉ để kiểm cơ chế (mỗi chuỗi = «EN:» + khóa) – không phải bản dịch, không phát hành. */
function enGia(mau, duong = '') {
  if (typeof mau === 'string') return `EN:${duong}`
  if (Array.isArray(mau)) return mau.map((x, i) => enGia(x, `${duong}[${i}]`))
  return Object.fromEntries(Object.entries(mau).map(([k, v]) => [k, k.startsWith('_') ? v : enGia(v, duong ? `${duong}.${k}` : k)]))
}

test('đủ lời EN: sinh đủ trang /en/…, lang="en", hreflang vi/en hai chiều, canonical riêng, sitemap có cả /en/', () => {
  const vi = { ...Object.fromEntries(Object.entries(VI)), NHAN }
  const out = mkdtempSync(join(tmpdir(), 'trang-en1-'))
  xayDung(out, { en: enGia(vi) })
  for (const d of CONG_KHAI) {
    const fEn = join(out, 'en', tepCua(d))
    assert.ok(existsSync(fEn), `thiếu /en${d}`)
    const en = readFileSync(fEn, 'utf8'), vih = readFileSync(join(out, tepCua(d)), 'utf8')
    assert.match(en, /<html lang="en">/)
    assert.match(en, /EN:META/)
    const urlVi = `https://monitoring.aitogy.vn${d === '/' ? '/' : d + '/'}`, urlEn = `https://monitoring.aitogy.vn/en${d === '/' ? '/' : d + '/'}`
    for (const h of [en, vih]) {
      assert.ok(h.includes(`<link rel="alternate" hreflang="vi" href="${urlVi}">`), d)
      assert.ok(h.includes(`<link rel="alternate" hreflang="en" href="${urlEn}">`), d)
    }
    assert.ok(en.includes(`<link rel="canonical" href="${urlEn}">`))
    assert.match(vih, /<a class="lang-switch" href="\/en\/[^"]*" hreflang="en" lang="en">EN<\/a>/)
    assert.doesNotMatch(en.replace(/<script[\s\S]*?<\/script>/g, ''), /Biết sớm|Đăng nhập|Thiết bị tương thích</) // không lẫn chữ VI
  }
  const sm = readFileSync(join(out, 'sitemap.xml'), 'utf8')
  assert.ok(sm.includes('<loc>https://monitoring.aitogy.vn/en/</loc>'))
})
