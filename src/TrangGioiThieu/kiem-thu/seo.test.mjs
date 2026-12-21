// WEB-07 (AITOGY-GSM-WEB-R01 mục 3 + 5.6): SEO – đọc HTML build ra và xác nhận meta từng trang, sitemap.xml, robots.txt.
import { test } from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync, existsSync, mkdtempSync } from 'node:fs'
import { join, dirname } from 'node:path'
import { tmpdir } from 'node:os'
import { fileURLToPath } from 'node:url'
import { xayDung, tepCua } from '../xay-dung.mjs'
import { META } from '../noi-dung.mjs'
import { TEN_MIEN } from '../cau-hinh.mjs'

const DAY = dirname(fileURLToPath(import.meta.url))
const OUT = mkdtempSync(join(tmpdir(), 'trang-seo-'))
xayDung(OUT)
const doc = p => readFileSync(join(OUT, p), 'utf8')
const giai = s => s.replace(/&quot;/g, '"').replace(/&amp;/g, '&')
const meta = (h, attr, ten) => { const m = h.match(new RegExp(`<meta ${attr}="${ten}" content="([^"]*)">`)); return m ? giai(m[1]) : null }
const CONG_KHAI = ['/', '/thiet-bi', '/dich-vu', '/lien-he']
const url = d => TEN_MIEN + (d === '/' ? '/' : d + '/')

test('META đủ 4 trang công khai theo 5.6; title ≤ 60, description ≤ 160 ký tự', () => {
  assert.deepEqual(Object.keys(META).sort(), [...CONG_KHAI].sort())
  for (const [d, m] of Object.entries(META)) {
    assert.ok(m.title.length <= 60, `${d} title ${m.title.length}`)
    assert.ok(m.description.length <= 160, `${d} description ${m.description.length}`)
  }
})

for (const d of CONG_KHAI) {
  test(`${d}: bỏ noindex, title/description/canonical/OG đúng 5.6`, () => {
    const h = doc(tepCua(d))
    const head = h.slice(0, h.indexOf('</head>'))
    assert.doesNotMatch(head, /noindex/)
    assert.equal(giai(head.match(/<title>([^<]*)<\/title>/)[1]), META[d].title)
    assert.equal(meta(head, 'name', 'description'), META[d].description)
    assert.match(head, new RegExp(`<link rel="canonical" href="${url(d)}">`))
    assert.equal(meta(head, 'property', 'og:title'), META[d].title)
    assert.equal(meta(head, 'property', 'og:description'), META[d].description)
    assert.equal(meta(head, 'property', 'og:url'), url(d))
    assert.equal(meta(head, 'property', 'og:type'), 'website')
    assert.equal(meta(head, 'property', 'og:locale'), 'vi_VN')
    assert.match(head, /<link rel="icon" type="image\/svg\+xml" href="\/anh\/[^"]+\.svg">/)
  })
}

test('og:image chỉ khai báo khi có ảnh 1200×630 thật (không dùng cảnh AI) – kèm kích thước', () => {
  const h = doc('index.html')
  const img = meta(h, 'property', 'og:image')
  if (img) {
    assert.ok(img.startsWith(TEN_MIEN + '/anh/'))
    assert.equal(meta(h, 'property', 'og:image:width'), '1200'); assert.equal(meta(h, 'property', 'og:image:height'), '630')
    assert.ok(existsSync(join(OUT, img.slice(TEN_MIEN.length))))
  } else assert.doesNotMatch(h, /og:image/)
})

test('trang bản thảo pháp lý (chưa có nội dung/meta) giữ noindex và không vào sitemap', () => {
  for (const d of ['/dieu-khoan', '/bao-mat']) assert.match(doc(tepCua(d)), /<meta name="robots" content="noindex">/)
  assert.doesNotMatch(doc('sitemap.xml'), /dieu-khoan|bao-mat/)
})

test('sitemap.xml liệt kê đúng các trang công khai (URL tuyệt đối có gạch cuối)', () => {
  const s = doc('sitemap.xml')
  assert.match(s, /^<\?xml version="1.0" encoding="UTF-8"\?>\n<urlset xmlns="http:\/\/www.sitemaps.org\/schemas\/sitemap\/0.9">/)
  const locs = [...s.matchAll(/<loc>([^<]+)<\/loc>/g)].map(m => m[1])
  assert.deepEqual(locs, [...CONG_KHAI.map(url), ...CONG_KHAI.map(d => url('/en' + (d === '/' ? '' : d)))]) // WEB-12: kèm bản EN
})

test('robots.txt: cho phép trang công khai, Disallow /app/ và /api/, khai sitemap', () => {
  const r = doc('robots.txt')
  assert.match(r, /^User-agent: \*$/m)
  assert.match(r, /^Disallow: \/app\/$/m)
  assert.match(r, /^Disallow: \/api\/$/m)
  assert.match(r, new RegExp(`^Sitemap: ${TEN_MIEN}/sitemap.xml$`, 'm'))
})

test('/app/ (SPA) giữ noindex', () => {
  const spa = readFileSync(join(DAY, '..', '..', 'GiaoDien', 'AitoGSM.Web', 'index.html'), 'utf8')
  assert.match(spa, /<meta name="robots" content="noindex" \/>/)
})
