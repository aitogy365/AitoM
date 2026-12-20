// Khung HTML chung của trang giới thiệu (AITOGY-GSM-WEB-R01 – WEB-01): đầu trang, chân trang, vỏ tài liệu.
// HTML thuần sinh lúc build – không framework, không script nội tuyến (CSP của Nginx: script-src 'self').
import { DUONG_APP, LOGO } from './cau-hinh.mjs'

/** Thoát ký tự HTML cho chữ và giá trị thuộc tính. */
export const e = s => String(s ?? '').replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;')

/** Liên kết trên thanh menu (thêm dần theo từng mã WEB-xx). */
export const MENU = []

function dauTrang(duong) {
  const menu = MENU.map(m => `<a href="${m.duong}"${m.duong === duong ? ' aria-current="page"' : ''}>${e(m.nhan)}</a>`).join('')
  return `<header class="dau"><div class="bao">
<a class="thuong-hieu" href="/"><img class="logo" src="/anh/${LOGO.ten}" alt="" width="${LOGO.rong}" height="${LOGO.cao}"><span>Aito<b>GSM</b></span></a>
<nav class="menu" aria-label="Menu chính">${menu}<a class="nut dang-nhap" href="${DUONG_APP}">Đăng nhập</a></nav>
</div></header>`
}

function chanTrang() {
  return `<footer class="chan"><div class="bao"><div class="dong"><span>© 2026 Aitogy Co., Ltd</span></div></div></footer>`
}

/**
 * Vỏ một trang.
 * @param {{ duong: string, tieuDe: string, moTa?: string, than: string, dauThem?: string, chuyenHuong?: boolean, script?: string[] }} t
 */
export function trangHtml(t) {
  const js = (t.script ?? []).map(s => `<script src="${s}" defer></script>`).join('\n')
  return `<!doctype html>
<html lang="vi">
<head>
<meta charset="utf-8">
${t.chuyenHuong ? '<script src="/js/chuyen-huong.js"></script>\n' : ''}<meta name="viewport" content="width=device-width, initial-scale=1">
<title>${e(t.tieuDe)}</title>
${t.moTa ? `<meta name="description" content="${e(t.moTa)}">\n` : ''}<meta name="robots" content="noindex">
<link rel="icon" type="image/svg+xml" href="/anh/${LOGO.ten}">
<link rel="stylesheet" href="/css/trang.css">
${t.dauThem ?? ''}${js}
</head>
<body>
${dauTrang(t.duong)}
<main id="noi-dung">
${t.than}
</main>
${chanTrang()}
</body>
</html>
`
}
