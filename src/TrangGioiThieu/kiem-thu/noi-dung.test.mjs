// AITOGY-GSM-WEB-R01 mục 6 (nghiệm thu tổng): soát chữ build ra so với mục 5 và soát danh sách CẤM NÓI (mục 4) bằng tìm chuỗi.
import { test } from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync, readdirSync, statSync, mkdtempSync } from 'node:fs'
import { join, dirname } from 'node:path'
import { tmpdir } from 'node:os'
import { fileURLToPath } from 'node:url'
import * as ND from '../noi-dung.mjs'
import { xayDung } from '../xay-dung.mjs'

const DAY = dirname(fileURLToPath(import.meta.url))
const YEU_CAU = readFileSync(join(DAY, '..', '..', '..', 'tai-lieu', 'website', 'AITOGY_GSM_WEB_R01_YeuCau_GiaoClaudeCode_v1_0.md'), 'utf8')
// WEB-15: chữ đã sửa theo yêu cầu 21/12/2026 lấy nguyên văn tai-lieu/website/SUA-GIAO-DIEN-2112.md (mục A + C)
const SUA_2112 = readFileSync(join(DAY, '..', '..', '..', 'tai-lieu', 'website', 'SUA-GIAO-DIEN-2112.md'), 'utf8')
const MUC5 = [YEU_CAU.slice(YEU_CAU.indexOf('## 5.'), YEU_CAU.indexOf('## 6.')),
  SUA_2112.slice(SUA_2112.indexOf('## A.'), SUA_2112.indexOf('## B.')), SUA_2112.slice(SUA_2112.indexOf('## C.'))].join('\n')
/** Chuỗi khác nguyên văn tài liệu THEO QUYẾT ĐỊNH CHỦ DỰ ÁN (ghi rõ từng chỗ). */
const QUYET_DINH = {
  'aitogycoltd@gmail.com': 'W-QĐ-04 – chủ dự án chốt 20/12/2026 (tài liệu ghi aitlgycoltd@gmail.com – gõ nhầm)',
}
const MUC3 = YEU_CAU.slice(YEU_CAU.indexOf('## 3.'), YEU_CAU.indexOf('## 4.'))

/** Mọi chuỗi chữ trong noi-dung.mjs (đệ quy), trừ khóa bắt đầu bằng «_» (siêu dữ liệu: đường dẫn, mã). */
function chuoi(v, out = []) {
  if (typeof v === 'string') out.push(v)
  else if (Array.isArray(v)) v.forEach(x => chuoi(x, out))
  else if (v && typeof v === 'object') for (const [k, x] of Object.entries(v)) if (!k.startsWith('_')) chuoi(x, out)
  return out
}
const TAT_CA = chuoi(Object.fromEntries(Object.entries(ND).filter(([k]) => k !== 'NHAN_MUC_3')))
const TU_MUC_3 = chuoi(ND.NHAN_MUC_3 ?? {})

/** Chữ hiển thị (bỏ thẻ, giải thực thể) của mọi tệp HTML build ra. */
const OUT = mkdtempSync(join(tmpdir(), 'trang-nd-'))
xayDung(OUT)
const html = d => readdirSync(d).flatMap(f => { const p = join(d, f); return statSync(p).isDirectory() ? html(p) : f.endsWith('.html') ? [p] : [] })
const giai = s => s.replace(/&quot;/g, '"').replace(/&lt;/g, '<').replace(/&gt;/g, '>').replace(/&amp;/g, '&')
const TRANG_HTML = Object.fromEntries(html(OUT).map(p => [p.slice(OUT.length + 1).replace(/\\/g, '/'), readFileSync(p, 'utf8')]))
const chuHien = h => giai(h.replace(/<script[\s\S]*?<\/script>/g, ' ').replace(/<[^>]+>/g, ' ')).replace(/\s+/g, ' ')

test('mọi chữ trong noi-dung.mjs là NGUYÊN VĂN mục 5 của R01 hoặc yêu cầu sửa 21/12/2026', () => {
  assert.ok(TAT_CA.length > 10)
  const thieu = TAT_CA.filter(s => !MUC5.includes(s) && !QUYET_DINH[s])
  assert.deepEqual(thieu, [])
  assert.equal(ND.CHAN_TRANG.email, 'aitogycoltd@gmail.com') // W-QĐ-04
})

test('nhãn lấy từ mục 3 (NHAN_MUC_3) là nguyên văn mục 3', () => {
  assert.deepEqual(TU_MUC_3.filter(s => !MUC3.includes(s)), [])
})

test('mọi chữ trong noi-dung.mjs có mặt trên trang build ra', () => {
  const toan = Object.values(TRANG_HTML).map(chuHien).join(' \n ') + Object.values(TRANG_HTML).map(giai).join(' ')
  const thieu = [...TAT_CA, ...TU_MUC_3].filter(s => !toan.includes(s))
  assert.deepEqual(thieu, [])
})

// Mục 6: «mọi hãng», «24/7», «SMS», «đảm bảo an toàn», số tiền «₫», «VND», «USD»; mục 4: các câu cấm khác.
const CAM = [/mọi hãng/i, /24\/7/, /\bSMS\b/i, /đảm bảo an toàn/i, /bảo đảm an toàn/i, /₫/, /\bVND\b/i, /\bUSD\b/i, /mọi cảm biến/i,
  /Nghị định/i, /đồng mức/i, /nhanh hơn/i, /rẻ hơn/i, /tuyệt đối/i, /giám sát 24/i]
test('không có chuỗi CẤM NÓI trên mọi trang (chữ, meta, alt, OG)', () => {
  const vi = []
  for (const [f, h] of Object.entries(TRANG_HTML)) for (const re of CAM) if (re.test(giai(h))) vi.push(`${f}: ${re}`)
  assert.deepEqual(vi, [])
})
