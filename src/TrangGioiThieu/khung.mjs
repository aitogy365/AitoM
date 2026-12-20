// Khung HTML chung của trang giới thiệu (AITOGY-GSM-WEB-R01 – WEB-01): đầu trang, chân trang, vỏ tài liệu.
// HTML thuần sinh lúc build – không framework, không script nội tuyến (CSP của Nginx: script-src 'self').
import { ANH, DUONG_APP, LOGO } from './cau-hinh.mjs'
import { CHAN_TRANG as C } from './noi-dung.mjs'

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
  const g = '<span aria-hidden="true">·</span>'
  return `<footer class="chan"><div class="bao"><p class="dong">
<a href="${C._tel}">${e(C.hotline)}</a>${g}
<a href="mailto:${e(C.email)}">${e(C.email)}</a>${g}
<span>${e(C.diaChi)}</span>${g}
<a href="/dieu-khoan">${e(C.dieuKhoan)}</a>${g}
<a href="/bao-mat">${e(C.baoMat)}</a>${g}
<span>${e(C.banQuyen)}</span>
</p></div></footer>`
}

/**
 * Ảnh màn hình THẬT của AitoGSM (mục 4: ảnh từ dự án giả lập luôn kèm nhãn «Dữ liệu thử»; không dùng cảnh AI).
 * Tệp WebP đặt ở tai-nguyen/anh/ và khai báo kích thước trong cau-hinh.mjs → ANH. Chưa có tệp → ô giữ chỗ cùng tỉ lệ (CHỜ CHỦ DỰ ÁN cấp ảnh).
 */
export function anhManHinh(khoa) {
  const a = ANH[khoa]
  if (!a) throw new Error(`Chưa khai báo ảnh «${khoa}» trong cau-hinh.mjs`)
  const nhan = '<span class="nhan-du-lieu-thu">Dữ liệu thử</span>'
  const hinh = a.co
    ? `<img src="/anh/${a.tep}" width="${a.rong}" height="${a.cao}" alt="${e(a.alt)}" loading="lazy" decoding="async">`
    : `<span class="anh-cho" role="img" aria-label="${e(a.alt)}"></span>`
  return `<figure class="anh-man-hinh${a.co ? '' : ' cho'}">${hinh}${nhan}</figure>`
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
