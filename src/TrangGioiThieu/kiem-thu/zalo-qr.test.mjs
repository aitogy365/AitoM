// WEB-14 (21/12/2026, chủ dự án): tích hợp mã QR Zalo cá nhân (danh thiếp Zalo «Aitogy») vào trang công khai.
// - Chân trang mọi trang (VI + EN): QR nhỏ kèm câu «Quét mã…», chỉ hiện trên máy tính (di động đã có nút Zalo nổi).
// - Trang Liên hệ: khung «Nhắn Zalo» có QR lớn + nút mở Zalo (dùng được cả trên di động).
// - Nút Zalo nổi (WEB-13) mở cùng đường dẫn với QR (W-QĐ-05 chốt: Zalo cá nhân) – không phụ thuộc quyền «tìm bằng số điện thoại».
import { test } from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync, existsSync, mkdtempSync } from 'node:fs'
import { join } from 'node:path'
import { tmpdir } from 'node:os'
import { xayDung, TRANG, tepCua } from '../xay-dung.mjs'
import { ZALO, ZALO_QR } from '../cau-hinh.mjs'
import { NHAN } from '../nhan-giao-dien.mjs'
import { EN } from '../noi-dung.en.mjs'

const URL_QR = 'https://zaloapp.com/qr/p/1m2vbpaybygyn' // giải mã từ ảnh «QR zalo.jpg» chủ dự án gửi
const OUT = mkdtempSync(join(tmpdir(), 'trang-zl-'))
xayDung(OUT)
const doc = p => readFileSync(join(OUT, p), 'utf8')
const reUrl = URL_QR.replace(/[.]/g, '\\.')

test('cấu hình: QR Zalo cá nhân và nút Zalo nổi dùng CÙNG đường dẫn danh thiếp', () => {
  assert.equal(ZALO_QR.url, URL_QR)
  assert.equal(ZALO, URL_QR)
})

test('ảnh QR được chép vào /anh/, đúng PNG vuông theo kích thước khai báo', () => {
  const f = join(OUT, 'anh', ZALO_QR.tep)
  assert.ok(existsSync(f))
  const b = readFileSync(f)
  assert.equal(b.subarray(1, 4).toString(), 'PNG')
  assert.equal(b.readUInt32BE(16), ZALO_QR.canh)
  assert.equal(b.readUInt32BE(20), ZALO_QR.canh)
  assert.ok(b.length < 20000, 'ảnh QR phải nhẹ')
})

test('chân trang MỌI trang (VI + EN) có QR Zalo: liên kết danh thiếp, ảnh có alt, câu hướng dẫn đúng ngôn ngữ, sự kiện bam_zalo', () => {
  for (const [tien, N] of [['', NHAN], ['en', EN.NHAN]]) {
    for (const t of TRANG) {
      const h = doc(join(tien, tepCua(t.duong)))
      const chan = h.slice(h.indexOf('<footer'), h.indexOf('</footer>'))
      const re = new RegExp(`<a class="zalo-qr" href="${reUrl}" data-su-kien="bam_zalo" target="_blank" rel="noopener"><img src="/anh/${ZALO_QR.tep}" width="\\d+" height="\\d+" alt="${N.zaloAnh}" loading="lazy" decoding="async"><span>${N.zaloQr}</span></a>`)
      assert.match(chan, re, `${tien}${t.duong}`)
    }
  }
})

test('trang Liên hệ (VI + EN) có khung «Nhắn Zalo»: QR lớn + nút mở Zalo', () => {
  for (const [tien, N] of [['', NHAN], ['en', EN.NHAN]]) {
    const h = doc(join(tien, tepCua('/lien-he')))
    const i = h.indexOf('class="the zalo-lien-he"')
    assert.ok(i > 0, `${tien}/lien-he: thiếu khung Zalo`)
    const k = h.slice(i, h.indexOf('</div>', i))
    assert.match(k, new RegExp(`<h2>${N.zaloMo}</h2>`))
    assert.match(k, new RegExp(`<img src="/anh/${ZALO_QR.tep}" width="${ZALO_QR.canh / 2}" height="${ZALO_QR.canh / 2}" alt="${N.zaloAnh}"`))
    assert.match(k, new RegExp(`<a class="nut" href="${reUrl}" data-su-kien="bam_zalo" target="_blank" rel="noopener">${N.zaloMo}</a>`))
  }
})

test('chữ VI/EN của khung Zalo có đủ, khác nhau theo ngôn ngữ', () => {
  for (const k of ['zaloQr', 'zaloMo', 'zaloAnh']) {
    assert.ok(NHAN[k] && EN.NHAN[k], k)
    assert.notEqual(NHAN[k], EN.NHAN[k], k)
  }
})

test('CSS: QR ở chân trang ẩn trên di động (≤ 640 px)', () => {
  const css = doc('css/trang.css')
  const mob = css.slice(css.lastIndexOf('@media (max-width: 640px)'))
  assert.match(mob, /\.chan \.zalo-qr\s*\{[^}]*display:\s*none/)
})
