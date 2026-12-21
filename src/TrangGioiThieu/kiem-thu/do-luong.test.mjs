// WEB-08 (AITOGY-GSM-WEB-R01 mục 3): đo lường – sự kiện đúng tên, lưu UTM, không chặn trang khi script đo lường lỗi.
import { test } from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync, mkdtempSync } from 'node:fs'
import { join } from 'node:path'
import { tmpdir } from 'node:os'
import vm from 'node:vm'
import { xayDung, TRANG, tepCua } from '../xay-dung.mjs'

const OUT = mkdtempSync(join(tmpdir(), 'trang-dl-'))
xayDung(OUT)
const doc = p => readFileSync(join(OUT, p), 'utf8')
const SU_KIEN = ['xem_trang', 'bam_dung_thu_tools', 'bam_dat_lich', 'gui_form_trinh_dien', 'gui_form_bao_gia', 'bam_hotline', 'bam_zalo', 'mo_khoa_tools', 'bam_demo'] // WEB-16: nút «Vào xem demo»

/** Chạy đúng tệp js/do-luong.js phát hành với window giả. */
function chay({ search = '', store = {}, umami } = {}) {
  const nghe = {}
  const window = {
    location: { search, pathname: '/' },
    localStorage: { getItem: k => store[k] ?? null, setItem: (k, v) => { store[k] = String(v) } },
    document: { readyState: 'complete', addEventListener: (t, f) => { nghe[t] = f } },
    umami,
  }
  vm.runInNewContext(doc('js/do-luong.js'), { window })
  return { window, store, nghe }
}

test('danh mục sự kiện tối thiểu đúng tên mục 3', () => {
  const { window } = chay()
  assert.deepEqual([...window.AitoDoLuong.SU_KIEN], SU_KIEN)
})

test('mở trang bắn «xem_trang»; gọi umami.track đúng tên khi có Umami', () => {
  const da = []
  const { window } = chay({ umami: { track: (ten, d) => da.push([ten, d]) } })
  assert.equal(da[0][0], 'xem_trang')
  window.aitoTheoDoi('bam_hotline')
  assert.deepEqual(da.map(x => x[0]), ['xem_trang', 'bam_hotline'])
  assert.deepEqual([...window.aitoSuKien].map(x => x.ten), ['xem_trang', 'bam_hotline']) // ghi lại để kiểm trong môi trường dev
})

test('tên sự kiện lạ bị bỏ qua (không gửi)', () => {
  const da = []
  const { window } = chay({ umami: { track: t => da.push(t) } })
  window.aitoTheoDoi('ten_la')
  assert.deepEqual(da, ['xem_trang'])
})

test('không chặn trang: không có Umami hoặc Umami ném lỗi → không ném ra ngoài', () => {
  assert.doesNotThrow(() => chay())
  const { window } = chay({ umami: { track: () => { throw new Error('hỏng') } } })
  assert.doesNotThrow(() => window.aitoTheoDoi('bam_zalo'))
  assert.doesNotThrow(() => chay({ store: null }))
})

test('lưu UTM vào localStorage «aito.utm» khi địa chỉ có utm_*; không ghi đè khi không có', () => {
  const { store } = chay({ search: '?utm_source=zalo&utm_medium=video&utm_campaign=aitogsm-r01&utm_content=VID-05' })
  assert.deepEqual(JSON.parse(store['aito.utm']), { utm_source: 'zalo', utm_medium: 'video', utm_campaign: 'aitogsm-r01', utm_content: 'VID-05' })
  const cu = { 'aito.utm': '{"utm_source":"youtube"}' }
  chay({ search: '?x=1', store: cu })
  assert.equal(cu['aito.utm'], '{"utm_source":"youtube"}')
})

test('mọi trang nạp js/do-luong.js (defer); nút CTA gắn data-su-kien đúng tên', () => {
  for (const t of TRANG) assert.match(doc(tepCua(t.duong)), /<script src="\/js\/do-luong\.js" defer><\/script>/, t.duong)
  const h = doc('index.html')
  assert.match(h, /<a class="nut chinh" href="\/app\/#\/tools" data-su-kien="bam_dung_thu_tools">/)
  assert.match(h, /<a class="nut" href="\/lien-he\?loai=trinh-dien" data-su-kien="bam_dat_lich">/)
  assert.match(h, /<a href="tel:\+84867751331" data-su-kien="bam_hotline">/)
  for (const m of h.matchAll(/data-su-kien="([^"]+)"/g)) assert.ok(SU_KIEN.includes(m[1]), m[1])
})

test('script Umami chỉ chèn khi cấu hình (W-QĐ-02 – chưa chốt: mặc định không chèn), cùng tên miền (CSP script-src self)', () => {
  assert.doesNotMatch(doc('index.html'), /data-website-id/)
  const OUT2 = mkdtempSync(join(tmpdir(), 'trang-dl2-'))
  process.env.AITO_UMAMI_SRC = '/thong-ke/script.js'; process.env.AITO_UMAMI_ID = '00000000-0000-0000-0000-000000000000'
  try { xayDung(OUT2) } finally { delete process.env.AITO_UMAMI_SRC; delete process.env.AITO_UMAMI_ID }
  assert.match(readFileSync(join(OUT2, 'index.html'), 'utf8'), /<script defer src="\/thong-ke\/script\.js" data-website-id="00000000-0000-0000-0000-000000000000"><\/script>/)
  process.env.AITO_UMAMI_SRC = 'https://ngoai.example/script.js'; process.env.AITO_UMAMI_ID = 'x'
  try { assert.throws(() => xayDung(mkdtempSync(join(tmpdir(), 'trang-dl3-'))), /cùng tên miền/) } finally { delete process.env.AITO_UMAMI_SRC; delete process.env.AITO_UMAMI_ID }
})
