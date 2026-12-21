// WEB-15 (yêu cầu 21/12/2026 – tai-lieu/website/SUA-GIAO-DIEN-2112.md): nội dung đã sửa + giao diện mới «đúng – đẹp – chuyên nghiệp».
import { test } from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync, readdirSync, statSync, mkdtempSync } from 'node:fs'
import { join } from 'node:path'
import { tmpdir } from 'node:os'
import { xayDung } from '../xay-dung.mjs'
import { TRANG_CHU, THIET_BI, DICH_VU } from '../noi-dung.mjs'
import { ANH, DEMO_URL } from '../cau-hinh.mjs'
import { NHAN } from '../nhan-giao-dien.mjs'

const OUT = mkdtempSync(join(tmpdir(), 'trang-2112-'))
xayDung(OUT)
const doc = p => readFileSync(join(OUT, p), 'utf8')
const mainOf = h => h.slice(h.indexOf('<main'), h.indexOf('</main>'))
const HOME = doc('index.html'), MAIN = mainOf(HOME)
const html = d => readdirSync(d).flatMap(f => { const p = join(d, f); return statSync(p).isDirectory() ? html(p) : f.endsWith('.html') ? [p] : [] })

test('Màn hình 1: câu chính, câu phụ đúng nguyên văn yêu cầu 21/12', () => {
  assert.equal(TRANG_CHU.cauChinh, 'Biết sớm, Quyết định đúng và Vận hành an toàn')
  assert.equal(TRANG_CHU.cauPhu, 'AitoGSM - Nền tảng quan trắc công trình trên website của Aitogy Co.,Ltd')
  assert.match(MAIN, /<h1>Biết sớm, Quyết định đúng và Vận hành an toàn<\/h1>/)
})

test('Màn hình 2–4: câu đã sửa; cảnh báo ghi Email và Telegram (chưa có còi – quyết định 1)', () => {
  assert.equal(TRANG_CHU.khoi[0].cau[0], 'Tổng quan và Bản đồ từng điểm đo theo mức cảnh báo.')
  assert.match(TRANG_CHU.khoi[0].cau[1], /không có số liệu được đánh dấu/)
  assert.equal(TRANG_CHU.khoi[1].cau[1], 'Sự kiện an toàn đập gửi qua Email và Telegram.')
  assert.equal(TRANG_CHU.khoi[2].tieuDe, 'Giữ thiết bị đã mua, bỏ việc đo ghi thủ công.')
  assert.doesNotMatch(HOME, /còi|ACE ADL-200A|Huasi|Geositer|Seneca|chép tay|Excel/)
})

test('chưa có ảnh thật → KHÔNG còn ô sọc giữ chỗ; mỗi khối lợi ích có biểu tượng thay ảnh', () => {
  const coAnh = Object.values(ANH).filter(a => a.co).length
  assert.equal((MAIN.match(/class="anh-cho"/g) ?? []).length, 0)
  assert.equal((MAIN.match(/<figure class="anh-man-hinh/g) ?? []).length, coAnh)
  for (const k of TRANG_CHU.khoi) {
    const i = MAIN.indexOf(`<h3>${k.tieuDe}</h3>`)
    assert.ok(i > 0, k.tieuDe)
    if (!ANH[k._anh].co) assert.match(MAIN.slice(Math.max(0, i - 600), i), /<svg class="bt/, `${k.tieuDe}: thiếu biểu tượng`)
  }
})

test('hero chưa có ảnh → khung tài khoản demo (nút vào demo, trỏ trang Đăng nhập điền sẵn)', () => {
  const hero = MAIN.slice(0, MAIN.indexOf('</section>'))
  assert.ok(hero.includes(NHAN.demoTieuDe) && hero.includes(NHAN.demoMoTa))
  assert.match(hero, new RegExp(`<a class="nut chinh" href="${DEMO_URL.replace(/[?.]/g, '\\$&')}" data-su-kien="bam_demo">[\\s\\S]*${NHAN.demoNut}</a>`))
  assert.equal(DEMO_URL, '/app/?demo=1')
})

test('Màn hình 6: dải tương thích – tiêu đề mới + 2 loại tín hiệu Dây rung / Analog, liên kết /thiet-bi', () => {
  const i = MAIN.indexOf(TRANG_CHU.tuongThich.tieuDe)
  assert.ok(i > 0)
  const dai = MAIN.slice(i, MAIN.indexOf('</section>', i))
  for (const l of TRANG_CHU.tuongThich.loai) assert.match(dai, new RegExp(`<h3>${l}</h3>`))
  assert.match(MAIN, /href="\/thiet-bi"/)
})

test('Màn hình 7: tiêu đề «AITOGY CO.,LTD», chỉ Việt Nam, bỏ câu «Anh chị làm việc…»', () => {
  assert.match(MAIN, /<h2>AITOGY CO\.,LTD<\/h2>/)
  assert.doesNotMatch(HOME, /Lào|bằng tiếng Việt/)
})

test('cả site VI: xưng «quý khách», không còn «anh chị»', () => {
  for (const p of html(OUT).filter(p => !/[\\/]en[\\/]/.test(p.slice(OUT.length)))) assert.doesNotMatch(readFileSync(p, 'utf8'), /[Aa]nh chị/, p)
})

test('chân trang cân đối: 4 cột (thương hiệu · khám phá · liên hệ · Zalo) + dải dưới (© + pháp lý)', () => {
  const chan = HOME.slice(HOME.indexOf('<footer'), HOME.indexOf('</footer>'))
  assert.equal((chan.match(/<div class="chan-cot/g) ?? []).length, 4)
  for (const d of ['/thiet-bi', '/dich-vu', '/lien-he', '/app/#/tools']) assert.ok(chan.includes(`href="${d}"`), d)
  assert.ok(chan.includes(`<h2 class="chan-tieu-de">${NHAN.chanKhamPha}</h2>`))
  const duoi = chan.slice(chan.indexOf('class="chan-duoi"'))
  assert.ok(duoi.includes('© 2026 Aitogy Co., Ltd') && duoi.includes('href="/dieu-khoan"') && duoi.includes('href="/bao-mat"'))
})

test('trang Thiết bị: bỏ bảng lỗi, thẻ «Đã kết nối và kiểm chứng»; Gateway 4G không dòng mô tả; câu đã sửa', () => {
  const m = mainOf(doc('thiet-bi/index.html'))
  assert.doesNotMatch(m, /<table/)
  const kc = m.slice(m.indexOf('class="the-kiem-chung"'))
  assert.ok(kc.includes(NHAN.daKetNoi) && kc.includes(THIET_BI.daKetNoi.thietBi))
  const gw = m.slice(m.indexOf('<h3>Gateway 4G</h3>'), m.indexOf('</li>', m.indexOf('<h3>Gateway 4G</h3>')))
  assert.doesNotMatch(gw, /<p>/)
  assert.ok(m.includes('Gửi tài liệu để kỹ sư AITOGY đánh giá khả năng kết nối.'))
  assert.doesNotMatch(m, /giao thức|MQTT|Tất cả các hãng trên toàn cầu/)
})

test('trang Dịch vụ: «Cách 1/Cách 2», bỏ câu tính phí (quyết định 3), mỗi cách có biểu tượng', () => {
  const m = mainOf(doc('dich-vu/index.html'))
  assert.deepEqual(DICH_VU.truongHop.map(t => t.ten), ['Cách 1 — Thuê AITOGY trọn gói', 'Cách 2 — Quý khách tự lắp thiết bị'])
  assert.doesNotMatch(m, /tính phí sử dụng nền tảng|Trường hợp/)
  assert.equal((m.match(/<article class="the the-cach">\s*<svg class="bt/g) ?? []).length, 2)
})
