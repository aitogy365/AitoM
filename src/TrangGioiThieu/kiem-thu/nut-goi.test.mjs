// WEB-13 (AITOGY-GSM-WEB-R01 mục 3): nút gọi hotline + Zalo cố định góc phải dưới trên di động, không che nội dung, có aria-label.
import { test } from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync, mkdtempSync } from 'node:fs'
import { join } from 'node:path'
import { tmpdir } from 'node:os'
import { xayDung, TRANG, tepCua } from '../xay-dung.mjs'
import { ZALO } from '../cau-hinh.mjs'

const OUT = mkdtempSync(join(tmpdir(), 'trang-ng-'))
xayDung(OUT)
const css = readFileSync(join(OUT, 'css/trang.css'), 'utf8')

test('mọi trang có khối nút nổi: tel:+84867751331 và Zalo (W-QĐ-05), có aria-label, gắn sự kiện đo lường', () => {
  for (const t of TRANG) {
    const h = readFileSync(join(OUT, tepCua(t.duong)), 'utf8')
    const k = h.slice(h.indexOf('<div class="nut-noi"'), h.indexOf('</div>', h.indexOf('<div class="nut-noi"')))
    assert.ok(k.length > 20, `${t.duong}: thiếu nút nổi`)
    assert.match(k, /<a class="nut-tron goi" href="tel:\+84867751331" aria-label="[^"]+" data-su-kien="bam_hotline">/)
    assert.match(k, new RegExp(`<a class="nut-tron zalo" href="${ZALO.replace(/[.]/g, '\\.')}" aria-label="[^"]+" data-su-kien="bam_zalo" target="_blank" rel="noopener">`))
  }
  assert.equal(ZALO, 'https://zaloapp.com/qr/p/1m2vbpaybygyn') // WEB-14: W-QĐ-05 chốt Zalo cá nhân – cùng danh thiếp với mã QR
})

test('CSS: chỉ hiện trên di động, cố định góc phải dưới, chừa chỗ để không che nội dung', () => {
  assert.match(css, /\.nut-noi\s*\{[^}]*display:\s*none/)
  const mob = css.slice(css.lastIndexOf('@media (max-width: 640px)'))
  assert.match(mob, /\.nut-noi\s*\{[^}]*display:\s*flex[^}]*position:\s*fixed[^}]*right:[^}]*bottom:/)
  assert.match(mob, /body\s*\{[^}]*padding-bottom:\s*\d+px/)
  assert.match(css, /\.nut-tron\s*\{[^}]*width:\s*(4[4-9]|5\d)px[^}]*height:\s*(4[4-9]|5\d)px/) // vùng chạm ≥ 44 px
})
