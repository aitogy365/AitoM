// KT2 (R04, 16/12/2026): ngân sách dung lượng JS – CI đỏ nếu trang đầu (index + Overview) phình hoặc kéo theo thư viện bản đồ.
// Chạy sau `vite build`: node scripts/kiem-ngan-sach.mjs
import { readdirSync, statSync, readFileSync } from 'node:fs'
import { join } from 'node:path'
const dir = 'dist/assets'
const files = readdirSync(dir).filter(f => f.endsWith('.js'))
const kb = f => statSync(join(dir, f)).size / 1024
const BUDGET = { index: 400, Overview: 40, MapPage: 1500 } // KB chưa nén
const errs = []
for (const [name, max] of Object.entries(BUDGET)) {
  for (const f of files.filter(x => x.startsWith(name + '-'))) {
    const s = kb(f)
    console.log(`${f}: ${s.toFixed(0)} KB (ngân sách ${max} KB)`)
    if (s > max) errs.push(`${f} ${s.toFixed(0)} KB > ${max} KB`)
  }
}
// Trang đầu không được chứa MapLibre / Cesium (phải tải riêng khi mở Bản đồ / 3D)
for (const f of files.filter(x => x.startsWith('index-') || x.startsWith('Overview-'))) {
  const t = readFileSync(join(dir, f), 'utf8')
  if (/maplibregl|Cesium\.Viewer/.test(t)) errs.push(`${f} chứa thư viện bản đồ`)
}
if (errs.length) { console.error('VƯỢT NGÂN SÁCH:\n' + errs.join('\n')); process.exit(1) }
console.log('Ngân sách JS: đạt')
