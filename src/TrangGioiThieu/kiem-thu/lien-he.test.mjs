// WEB-05 (AITOGY-GSM-WEB-R01 mục 3 + 5.4): trang «Liên hệ» /lien-he – 2 biểu mẫu, HTML form + fetch tối thiểu (không framework).
import { test } from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync, mkdtempSync } from 'node:fs'
import { join } from 'node:path'
import { tmpdir } from 'node:os'
import vm from 'node:vm'
import { xayDung } from '../xay-dung.mjs'
import { LIEN_HE as T, NHAN_MUC_3 } from '../noi-dung.mjs'

const OUT = mkdtempSync(join(tmpdir(), 'trang-lh-'))
xayDung(OUT)
const H = readFileSync(join(OUT, 'lien-he', 'index.html'), 'utf8')
const main = H.slice(H.indexOf('<main'), H.indexOf('</main>'))
const formCua = id => { const i = main.indexOf(`<form id="${id}"`); assert.ok(i >= 0, id); return main.slice(i, main.indexOf('</form>', i)) }

test('trang /lien-he: tiêu đề theo 5.6, mục menu, script lien-he.js (defer), không script nội tuyến', () => {
  assert.match(H, /<title>Liên hệ AITOGY — Đặt lịch trình diễn AitoGSM<\/title>/)
  assert.match(H, /<a href="\/lien-he" aria-current="page">Liên hệ<\/a>/)
  assert.match(H, /<script src="\/js\/lien-he\.js" defer><\/script>/)
})

test('2 biểu mẫu POST multipart tới API công khai, không cần JS vẫn gửi được', () => {
  for (const id of ['form-trinh-dien', 'form-bao-gia']) {
    const f = formCua(id)
    assert.match(f, /^<form id="[^"]+" class="bieu-mau" method="post" action="\/api\/v1\/cong-khai\/lien-he" enctype="multipart\/form-data"/)
  }
  assert.match(formCua('form-trinh-dien'), new RegExp(`<h2[^>]*>${T.formA.tieuDe}</h2>`))
  assert.match(formCua('form-bao-gia'), new RegExp(`<h2[^>]*>${T.formB.tieuDe.replace('/', '\\/')}</h2>`))
})

test('Form A: đúng nhãn 5.4, Họ tên* + Số điện thoại* bắt buộc, công trình 4 lựa chọn, nhu_cau = trinh-dien', () => {
  const f = formCua('form-trinh-dien')
  for (const n of T.formA.nhan) assert.ok(f.includes(`>${n}`), n)
  assert.match(f, /name="ho_ten"[^>]*required/); assert.match(f, /name="so_dien_thoai"[^>]*required/)
  assert.doesNotMatch(f, /name="email"[^>]*required/)
  for (const c of T.formA.congTrinh) assert.match(f, new RegExp(`<option value="${c._v}">${c.nhan}</option>`))
  assert.match(f, /<input type="hidden" name="nhu_cau" value="trinh-dien">/)
  assert.doesNotMatch(f, /type="file"/)
})

test('Form B: đúng nhãn 5.4, tệp Excel/PDF/ảnh tối đa 5 MB (.xlsx .pdf .png .jpg)', () => {
  const f = formCua('form-bao-gia')
  for (const n of T.formB.nhan) assert.ok(f.includes(`>${n}`), n)
  assert.match(f, /<input type="file" id="[^"]+" name="tep" accept="\.xlsx,\.pdf,\.png,\.jpg,\.jpeg" data-toi-da="5242880">/)
  assert.match(f, /<input type="hidden" name="nhu_cau" value="bao-gia" data-theo-loai>/)
})

test('dưới cả hai form: ô đồng ý BẮT BUỘC + câu cam kết + liên kết /bao-mat; trường bẫy ẩn; UTM ẩn', () => {
  for (const id of ['form-trinh-dien', 'form-bao-gia']) {
    const f = formCua(id)
    assert.match(f, new RegExp(`<input type="checkbox" name="dong_y" value="1" required[^>]*>\\s*<span>${NHAN_MUC_3.dongY}</span>`))
    assert.ok(f.includes(T.camKet))
    assert.match(f, /<a href="\/bao-mat">/)
    assert.match(f, /<div class="bay" aria-hidden="true"><label>[^<]*<input type="text" name="website" tabindex="-1" autocomplete="off"><\/label><\/div>/)
    for (const u of ['utm_source', 'utm_medium', 'utm_campaign', 'utm_content', 'trang_nguon']) assert.match(f, new RegExp(`<input type="hidden" name="${u}"`))
  }
})

/** Chạy đúng tệp js/lien-he.js phát hành với window giả (không DOM) để kiểm các hàm thuần. */
function nap(store = {}) {
  const window = { localStorage: { getItem: k => store[k] ?? null, setItem: (k, v) => { store[k] = String(v) } } }
  vm.runInNewContext(readFileSync(join(OUT, 'js', 'lien-he.js'), 'utf8'), { window })
  return window.AitoLienHe
}

test('lien-he.js: nhu cầu theo ?loai= (thiet-bi | bao-gia | trinh-dien), lạ → bao-gia', () => {
  const L = nap()
  assert.equal(L.nhuCauTheoLoai('?loai=thiet-bi'), 'thiet-bi')
  assert.equal(L.nhuCauTheoLoai('?loai=bao-gia'), 'bao-gia')
  assert.equal(L.nhuCauTheoLoai('?loai=xyz'), 'bao-gia')
  assert.equal(L.nhuCauTheoLoai(''), 'bao-gia')
})

test('lien-he.js: UTM lấy từ địa chỉ trang, thiếu thì đọc bản đã lưu (localStorage aito.utm)', () => {
  const L = nap({ 'aito.utm': JSON.stringify({ utm_source: 'youtube', utm_content: 'VID-02' }) })
  assert.deepEqual({ ...L.docUtm('?utm_source=zalo&utm_content=VID-07') }, { utm_source: 'zalo', utm_medium: '', utm_campaign: '', utm_content: 'VID-07' })
  assert.deepEqual({ ...L.docUtm('') }, { utm_source: 'youtube', utm_medium: '', utm_campaign: '', utm_content: 'VID-02' })
  const hong = nap({ 'aito.utm': '{hỏng' })
  assert.deepEqual({ ...hong.docUtm('') }, { utm_source: '', utm_medium: '', utm_campaign: '', utm_content: '' })
})

test('lien-he.js: chặn tệp quá 5 MB trước khi gửi', () => {
  const L = nap()
  assert.equal(L.tepQuaCo(5 * 1024 * 1024, 5242880), false)
  assert.equal(L.tepQuaCo(5 * 1024 * 1024 + 1, 5242880), true)
})
