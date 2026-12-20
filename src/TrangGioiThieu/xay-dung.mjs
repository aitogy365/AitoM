// Build trang giới thiệu tĩnh (AITOGY-GSM-WEB-R01 – WEB-01): node xay-dung.mjs [thư-mục-ra]  (mặc định dist/)
// Đầu ra được Dockerfile chép vào wwwroot/ của API (gốc «/»); SPA nằm ở wwwroot/app/.
// WEB-12: bản EN (/en/…) chỉ sinh khi noi-dung.en.mjs đã có ĐỦ lời do chủ dự án cấp.
import { cpSync, mkdirSync, rmSync, writeFileSync } from 'node:fs'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath, pathToFileURL } from 'node:url'
import { LOGO, TEN_MIEN } from './cau-hinh.mjs'
import { duongTheo, trangHtml } from './khung.mjs'
import { EN, VI, choThieu, enDayDu, voiNgonNgu } from './ngon-ngu.mjs'
import { TRANG, tieuDeCua } from './trang.mjs'

export { TRANG }
const DAY = dirname(fileURLToPath(import.meta.url))

/** Đường dẫn công khai → tệp trong thư mục ra («/» → index.html, «/thiet-bi» → thiet-bi/index.html). */
export const tepCua = duong => duong === '/' ? 'index.html' : join(duong.replace(/^\/|\/$/g, ''), 'index.html')

/**
 * @param {string} out thư mục ra
 * @param {{ en?: object }} [tuy] en: bộ chữ EN thay cho noi-dung.en.mjs (chỉ dùng trong kiểm thử)
 */
export function xayDung(out = join(DAY, 'dist'), tuy = {}) {
  out = resolve(out)
  rmSync(out, { recursive: true, force: true })
  mkdirSync(out, { recursive: true })
  cpSync(join(DAY, 'tai-nguyen'), out, { recursive: true })
  mkdirSync(join(out, 'anh'), { recursive: true })
  cpSync(join(DAY, LOGO.nguon), join(out, 'anh', LOGO.ten))

  const boEn = tuy.en ?? EN
  const coEn = enDayDu(boEn)
  const ngonNgu = [['vi', VI, ''], ...(coEn ? [['en', boEn, 'en']] : [])]
  for (const [ma, B, thuMuc] of ngonNgu) voiNgonNgu(ma, B, () => {
    for (const t of TRANG) {
      const f = join(out, thuMuc, tepCua(t.duong))
      mkdirSync(dirname(f), { recursive: true })
      writeFileSync(f, trangHtml({ ...t, ...tieuDeCua(t), coEn, chuyenHuong: t.chuyenHuong && ma === 'vi', than: t.than() }))
    }
  })
  // WEB-07: sitemap.xml (chỉ trang được lập chỉ mục) + robots.txt (/app/ và /api/ không lập chỉ mục)
  const urls = ngonNgu.flatMap(([ma]) => TRANG.filter(t => t.chiMuc).map(t => TEN_MIEN + duongTheo(ma, t.duong)))
  writeFileSync(join(out, 'sitemap.xml'), '<?xml version="1.0" encoding="UTF-8"?>\n<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">\n'
    + urls.map(u => `  <url><loc>${u}</loc></url>`).join('\n') + '\n</urlset>\n')
  writeFileSync(join(out, 'robots.txt'), `User-agent: *\nAllow: /\nDisallow: /app/\nDisallow: /api/\n\nSitemap: ${TEN_MIEN}/sitemap.xml\n`)
  return { out, coEn, thieuEn: coEn ? 0 : choThieu(boEn).length }
}

if (process.argv[1] && import.meta.url === pathToFileURL(resolve(process.argv[1])).href) {
  const { out, coEn, thieuEn } = xayDung(process.argv[2])
  console.log(`Trang giới thiệu: ${TRANG.length} trang → ${out}` + (coEn ? ' (+ bản EN /en/)' : ` – bản EN chưa sinh (còn thiếu ${thieuEn} chuỗi trong noi-dung.en.mjs)`))
}
