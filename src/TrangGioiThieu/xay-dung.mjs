// Build trang giới thiệu tĩnh (AITOGY-GSM-WEB-R01 – WEB-01): node xay-dung.mjs [thư-mục-ra]  (mặc định dist/)
// Đầu ra được Dockerfile chép vào wwwroot/ của API (gốc «/»); SPA nằm ở wwwroot/app/.
import { cpSync, mkdirSync, rmSync, writeFileSync } from 'node:fs'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath, pathToFileURL } from 'node:url'
import { LOGO } from './cau-hinh.mjs'
import { trangHtml } from './khung.mjs'
import { TRANG } from './trang.mjs'

export { TRANG }
const DAY = dirname(fileURLToPath(import.meta.url))

/** Đường dẫn công khai → tệp trong thư mục ra («/» → index.html, «/thiet-bi» → thiet-bi/index.html). */
export const tepCua = duong => duong === '/' ? 'index.html' : join(duong.replace(/^\/|\/$/g, ''), 'index.html')

export function xayDung(out = join(DAY, 'dist')) {
  out = resolve(out)
  rmSync(out, { recursive: true, force: true })
  mkdirSync(out, { recursive: true })
  cpSync(join(DAY, 'tai-nguyen'), out, { recursive: true })
  mkdirSync(join(out, 'anh'), { recursive: true })
  cpSync(join(DAY, LOGO.nguon), join(out, 'anh', LOGO.ten))
  for (const t of TRANG) {
    const f = join(out, tepCua(t.duong))
    mkdirSync(dirname(f), { recursive: true })
    writeFileSync(f, trangHtml({ ...t, than: t.than() }))
  }
  return out
}

if (process.argv[1] && import.meta.url === pathToFileURL(resolve(process.argv[1])).href) {
  const out = xayDung(process.argv[2])
  console.log(`Trang giới thiệu: ${TRANG.length} trang → ${out}`)
}
