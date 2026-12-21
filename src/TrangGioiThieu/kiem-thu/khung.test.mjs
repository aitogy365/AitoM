// WEB-01 (AITOGY-GSM-WEB-R01 mục 3): khung trang tĩnh, chuyển SPA về /app/, chuyển hướng hash cũ.
// Chạy: node --test "kiem-thu/*.test.mjs"   (không cần thư viện ngoài)
import { test } from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync, readdirSync, existsSync, statSync, mkdtempSync } from 'node:fs'
import { join } from 'node:path'
import { tmpdir } from 'node:os'
import vm from 'node:vm'
import { xayDung, TRANG } from '../xay-dung.mjs'

const OUT = mkdtempSync(join(tmpdir(), 'trang-gt-'))
xayDung(OUT)
const doc = p => readFileSync(join(OUT, p), 'utf8')
const tepTrang = duong => duong === '/' ? 'index.html' : join(duong.replace(/^\/|\/$/g, ''), 'index.html')

/** Chạy đúng tệp js/chuyen-huong.js sẽ phát hành, với window giả lập. */
function chayChuyenHuong(hash, search = '') {
  const da = []
  const location = { hash, search, replace: u => da.push(u) }
  vm.runInNewContext(doc('js/chuyen-huong.js'), { window: { location }, location })
  return da
}

test('liên kết cũ /#/tools → /app/#/tools (giữ nguyên hash)', () => {
  assert.deepEqual(chayChuyenHuong('#/tools'), ['/app/#/tools'])
  assert.deepEqual(chayChuyenHuong('#/du-lieu/bieu-do?p=1'), ['/app/#/du-lieu/bieu-do?p=1'])
})
test('giữ cả chuỗi truy vấn khi chuyển', () => {
  assert.deepEqual(chayChuyenHuong('#/tools', '?utm_source=zalo'), ['/app/?utm_source=zalo#/tools'])
})
test('không chuyển khi không có hash route (#/…)', () => {
  assert.deepEqual(chayChuyenHuong(''), [])
  assert.deepEqual(chayChuyenHuong('#lien-he'), [])
  assert.deepEqual(chayChuyenHuong('#'), [])
})

test('mỗi route tĩnh có index.html', () => {
  assert.ok(TRANG.length >= 1)
  for (const t of TRANG) assert.ok(existsSync(join(OUT, tepTrang(t.duong))), t.duong)
})

test('trang gốc nạp script chuyển hướng trong <head> trước CSS, không dùng script nội tuyến (CSP script-src self)', () => {
  const h = doc('index.html')
  const head = h.slice(0, h.indexOf('</head>'))
  const iJs = head.indexOf('<script src="/js/chuyen-huong.js"></script>')
  assert.ok(iJs > 0, 'thiếu script chuyển hướng')
  assert.ok(iJs < head.indexOf('<link rel="stylesheet"'), 'script chuyển hướng phải đứng trước CSS')
  for (const t of TRANG) assert.doesNotMatch(doc(tepTrang(t.duong)), /<script(?![^>]*\bsrc=)[^>]*>/, `${t.duong}: có script nội tuyến`)
})

test('nút «Đăng nhập» trỏ /app/; một tệp CSS chung', () => {
  for (const t of TRANG) {
    const h = doc(tepTrang(t.duong))
    assert.match(h, /<a [^>]*href="\/app\/"[^>]*>Đăng nhập<\/a>/, t.duong)
    assert.equal((h.match(/<link rel="stylesheet"/g) ?? []).length, 1, t.duong)
    assert.match(h, /<link rel="stylesheet" href="\/css\/trang\.css">/, t.duong)
  }
  assert.ok(existsSync(join(OUT, 'css/trang.css')))
})

test('mỗi trang < 300 KB chưa nén (HTML + CSS + JS, không tính ảnh)', () => {
  const css = statSync(join(OUT, 'css/trang.css')).size
  for (const t of TRANG) {
    const h = doc(tepTrang(t.duong))
    const js = [...h.matchAll(/<script src="([^"]+)"/g)].reduce((s, m) => s + statSync(join(OUT, m[1])).size, 0)
    const tong = Buffer.byteLength(h) + css + js
    assert.ok(tong < 300 * 1024, `${t.duong}: ${tong} B`)
  }
})

test('logo là một tệp dễ thay (đường dẫn khai báo một chỗ trong cau-hinh.mjs) và có kích thước khai báo', () => {
  const h = doc('index.html')
  const m = h.match(/<img class="logo" src="([^"]+)"[^>]*>/)
  assert.ok(m, 'thiếu logo')
  assert.match(m[0], /width="\d+" height="\d+"/)
  assert.ok(existsSync(join(OUT, m[1])), m[1])
})

test('màu theo bảng v3', () => {
  const css = doc('css/trang.css')
  for (const c of ['#0C1E33', '#1667D9', '#14C4B4', '#F3F5F8', '#DCE3EC']) assert.ok(css.includes(c), c)
})

const DOCKERFILE = join(import.meta.dirname, '..', '..', '..', 'trien-khai', 'docker', 'api.Dockerfile')
// Bên trong image (bước build) không có Dockerfile → bỏ qua; vẫn chạy ở CI / máy phát triển.
test('Dockerfile chép đủ tệp kiểm thử cần, ĐÚNG bố cục kho (lỗi build 20/12/2026: thiếu tai-lieu/ và index.html của SPA)', { skip: !existsSync(DOCKERFILE) && 'không có Dockerfile (đang build trong image)' }, () => {
  const df = readFileSync(DOCKERFILE, 'utf8')
  const web = df.slice(0, df.indexOf('AS build'))
  for (const [nguon, dich] of [['src/TrangGioiThieu/', 'src/TrangGioiThieu/'], ['src/GiaoDien/AitoGSM.Web/public/', 'src/GiaoDien/AitoGSM.Web/public/'],
    ['src/GiaoDien/AitoGSM.Web/index.html', 'src/GiaoDien/AitoGSM.Web/index.html'], ['tai-lieu/website/*.md', 'tai-lieu/website/']])
    assert.match(web, new RegExp(`COPY ${nguon.replace(/[.*]/g, '\\$&')} /trang/${dich.replace(/[.*]/g, '\\$&')}\n`), nguon)
  assert.match(web, /RUN cd \/trang\/src\/TrangGioiThieu && node --test "kiem-thu\/\*\.test\.mjs" && node xay-dung\.mjs \/trang\/dist/)
  // Build 21/12/2026 hỏng vì test đọc tài liệu mới (SUA-GIAO-DIEN-2112.md) chưa được chép: mọi tài liệu test đọc phải là tai-lieu/website/*.md
  const docTaiLieu = readdirSync(import.meta.dirname).filter(f => f.endsWith('.test.mjs'))
    .flatMap(f => [...readFileSync(join(import.meta.dirname, f), 'utf8').matchAll(/'tai-lieu', ('[^)]+)\)/g)].map(m => m[1]))
  assert.ok(docTaiLieu.length >= 2)
  for (const d of docTaiLieu) assert.match(d, /^'website', '[^'\/]+\.md'$/, d)
})
