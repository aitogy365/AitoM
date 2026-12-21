// Khung HTML chung của trang giới thiệu (AITOGY-GSM-WEB-R01 – WEB-01): đầu trang, chân trang, vỏ tài liệu.
// HTML thuần sinh lúc build – không framework, không script nội tuyến (CSP của Nginx: script-src 'self').
// WEB-12: chữ lấy theo ngôn ngữ đang dựng (ngon-ngu.mjs) – bản VI là mặc định.
import { ANH, DUONG_APP, LOGO, OG_ANH, TEN_MIEN, ZALO, ZALO_QR } from './cau-hinh.mjs'
import { lk, nd, ngon } from './ngon-ngu.mjs'
import { bieuTuong } from './bieu-tuong.mjs'

/** Thoát ký tự HTML cho chữ và giá trị thuộc tính. */
export const e = s => String(s ?? '').replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;')

/** Liên kết trên thanh menu (thêm dần theo từng mã WEB-xx): { duong, khoa } – khoa = khóa nhãn trong NHAN. */
export const MENU = []

/** Đường dẫn có gạch cuối của một trang theo ngôn ngữ ('vi' | 'en'). */
export const duongTheo = (ma, duong) => (ma === 'en' ? '/en' : '') + (duong === '/' ? '/' : duong.replace(/\/?$/, '/'))

function dauTrang(duong, t) {
  const N = nd().NHAN
  const menu = MENU.map(m => `<a href="${lk(m.duong)}"${m.duong === duong ? ' aria-current="page"' : ''}>${e(N[m.khoa])}</a>`).join('')
  // WEB-12: nút chuyển ngôn ngữ – chỉ khi đã có đủ bản EN
  const doi = !t.coEn ? '' : ngon() === 'en'
    ? `<a class="lang-switch" href="${duongTheo('vi', duong)}" hreflang="vi" lang="vi">VI</a>`
    : `<a class="lang-switch" href="${duongTheo('en', duong)}" hreflang="en" lang="en">EN</a>`
  return `<header class="dau"><div class="bao">
<a class="thuong-hieu" href="${lk('/')}"><img class="logo" src="/anh/${LOGO.ten}" alt="" width="${LOGO.rong}" height="${LOGO.cao}"><span>Aito<b>GSM</b></span></a>
<nav class="menu" aria-label="${e(N.menuChinh)}">${menu}${doi}<a class="nut dang-nhap" href="${DUONG_APP}">${e(N.dangNhap)}</a></nav>
</div></header>`
}

/** WEB-13: nút gọi hotline + Zalo cố định góc phải dưới (chỉ hiện trên di động – CSS), có aria-label, không che nội dung (body chừa đáy). */
function nutNoi() {
  const C = nd().CHAN_TRANG
  return `<div class="nut-noi">
<a class="nut-tron goi" href="${C._tel}" aria-label="${e(C.hotline)}" data-su-kien="bam_hotline"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M22 16.9v3a2 2 0 0 1-2.2 2 19.8 19.8 0 0 1-8.6-3.1 19.5 19.5 0 0 1-6-6A19.8 19.8 0 0 1 2.1 4.2 2 2 0 0 1 4.1 2h3a2 2 0 0 1 2 1.7c.1 1 .4 1.9.7 2.8a2 2 0 0 1-.5 2.1L8 9.9a16 16 0 0 0 6 6l1.3-1.3a2 2 0 0 1 2.1-.4c.9.3 1.8.6 2.8.7a2 2 0 0 1 1.7 2z"/></svg></a>
<a class="nut-tron zalo" href="${e(ZALO)}" aria-label="Zalo" data-su-kien="bam_zalo" target="_blank" rel="noopener">Zalo</a>
</div>`
}

/** WEB-15 (21/12/2026 – «thiết kế chân trang lại cho cân đối, đẹp»): 4 cột thương hiệu · khám phá · liên hệ · Zalo + dải dưới © / pháp lý. */
function chanTrang() {
  const C = nd().CHAN_TRANG, N = nd().NHAN, T = nd().TRANG_CHU
  const kham = [[lk('/thiet-bi'), N.thietBi], [lk('/dich-vu'), N.dichVu], [lk('/lien-he'), N.lienHe], [`${DUONG_APP}#/tools`, N.toolsMienPhi], [DUONG_APP, N.dangNhap]]
  return `<footer class="chan"><div class="bao">
<div class="chan-luoi">
<div class="chan-cot chan-thuong-hieu">
<a class="thuong-hieu" href="${lk('/')}"><img class="logo" src="/anh/${LOGO.ten}" alt="" width="${LOGO.rong}" height="${LOGO.cao}" loading="lazy"><span>Aito<b>GSM</b></span></a>
<p>${e(T.cauPhu)}</p>
</div>
<div class="chan-cot">
<h2 class="chan-tieu-de">${e(N.chanKhamPha)}</h2>
<ul class="chan-ds">${kham.map(([h, t]) => `<li><a href="${h}">${e(t)}</a></li>`).join('')}</ul>
</div>
<div class="chan-cot">
<h2 class="chan-tieu-de">${e(N.lienHe)}</h2>
<ul class="chan-ds chan-lien-he">
<li>${bieuTuong('dien-thoai', 'bt bt-nho')}<a href="${C._tel}" data-su-kien="bam_hotline">${e(C.hotline)}</a></li>
<li>${bieuTuong('thu', 'bt bt-nho')}<a href="mailto:${e(C.email)}">${e(C.email)}</a></li>
<li>${bieuTuong('ghim', 'bt bt-nho')}<span>${e(C.diaChi)}</span></li>
</ul>
</div>
<div class="chan-cot chan-zalo">
${qrZalo(104)}
</div>
</div>
<div class="chan-duoi">
<span>${e(C.banQuyen)}</span>
<span class="chan-phap-ly"><a href="${lk('/dieu-khoan')}">${e(C.dieuKhoan)}</a><span aria-hidden="true">·</span><a href="${lk('/bao-mat')}">${e(C.baoMat)}</a></span>
</div>
</div></footer>`
}

/** WEB-14: mã QR Zalo cá nhân (bấm vào cũng mở danh thiếp). Ở chân trang chỉ hiện trên máy tính (CSS). */
export function qrZalo(canh, chu = true) {
  const N = nd().NHAN
  return `<a class="zalo-qr" href="${e(ZALO_QR.url)}" data-su-kien="bam_zalo" target="_blank" rel="noopener">`
    + `<img src="/anh/${ZALO_QR.tep}" width="${canh}" height="${canh}" alt="${e(N.zaloAnh)}" loading="lazy" decoding="async">`
    + (chu ? `<span>${e(N.zaloQr)}</span>` : '') + '</a>'
}

/**
 * Ảnh màn hình THẬT của AitoGSM (mục 4: ảnh từ dự án giả lập luôn kèm nhãn «Dữ liệu thử»; không dùng cảnh AI).
 * Tệp WebP đặt ở tai-nguyen/anh/ và khai báo kích thước trong cau-hinh.mjs → ANH. Chưa có tệp → ô giữ chỗ cùng tỉ lệ (CHỜ CHỦ DỰ ÁN cấp ảnh).
 */
export function anhManHinh(khoa) {
  const a = ANH[khoa]
  if (!a) throw new Error(`Chưa khai báo ảnh «${khoa}» trong cau-hinh.mjs`)
  const N = nd().NHAN
  const nhan = `<span class="nhan-du-lieu-thu">${e(N.duLieuThu)}</span>`
  const hinh = a.co
    ? `<img src="/anh/${a.tep}" width="${a.rong}" height="${a.cao}" alt="${e(N.anhManHinh)}" loading="lazy" decoding="async">`
    : `<span class="anh-cho" role="img" aria-label="${e(N.anhManHinh)}"></span>`
  return `<figure class="anh-man-hinh${a.co ? '' : ' cho'}">${hinh}${nhan}</figure>`
}

/** URL tuyệt đối chuẩn (canonical) bản VI của một đường dẫn công khai – luôn có gạch cuối như máy chủ trả về. */
export const urlChuan = duong => TEN_MIEN + duongTheo('vi', duong)

/** WEB-07: canonical + Open Graph cho trang được lập chỉ mục. og:image chỉ khi có ảnh thật 1200×630 (cau-hinh.mjs → OG_ANH). */
function theSeo(t) {
  const u = TEN_MIEN + duongTheo(ngon(), t.duong)
  const og = [['og:type', 'website'], ['og:locale', ngon() === 'en' ? 'en_US' : 'vi_VN'], ['og:site_name', 'AitoGSM'], ['og:title', t.tieuDe], ['og:description', t.moTa ?? ''], ['og:url', u]]
  if (OG_ANH) og.push(['og:image', `${TEN_MIEN}/anh/${OG_ANH.tep}`], ['og:image:width', '1200'], ['og:image:height', '630'])
  // WEB-12: hreflang hai chiều khi đã có bản EN
  const alt = !t.coEn ? '' : ['vi', 'en'].map(ma => `<link rel="alternate" hreflang="${ma}" href="${TEN_MIEN}${duongTheo(ma, t.duong)}">\n`).join('')
  return `<link rel="canonical" href="${u}">\n` + alt + og.map(([k, v]) => `<meta property="${k}" content="${e(v)}">`).join('\n')
    + `\n<meta name="twitter:card" content="${OG_ANH ? 'summary_large_image' : 'summary'}">`
}

/**
 * WEB-08: script Umami (W-QĐ-02 – mặc định đề xuất «Umami tự cài», CHỜ CHỦ DỰ ÁN chốt). Chỉ chèn khi build có AITO_UMAMI_SRC + AITO_UMAMI_ID.
 * Bắt buộc CÙNG tên miền (đường dẫn bắt đầu bằng «/», vd. /thong-ke/script.js qua Nginx) – CSP hiện tại script-src 'self', không cần banner cookie.
 */
function theUmami() {
  const src = process.env.AITO_UMAMI_SRC, id = process.env.AITO_UMAMI_ID
  if (!src || !id) return ''
  if (!/^\/[^/]/.test(src)) throw new Error('AITO_UMAMI_SRC phải là đường dẫn cùng tên miền (bắt đầu bằng «/») – CSP script-src self')
  return `\n<script defer src="${e(src)}" data-website-id="${e(id)}"></script>`
}

/**
 * Vỏ một trang. Mọi trang nạp js/do-luong.js (WEB-08) – defer, lỗi không chặn hiển thị.
 * @param {{ duong: string, tieuDe: string, moTa?: string, than: string, chiMuc?: boolean, coEn?: boolean, dauThem?: string, chuyenHuong?: boolean, script?: string[] }} t
 */
export function trangHtml(t) {
  const js = ['/js/do-luong.js', ...(t.script ?? [])].map(s => `<script src="${s}" defer></script>`).join('\n') + theUmami()
  return `<!doctype html>
<html lang="${ngon()}">
<head>
<meta charset="utf-8">
${t.chuyenHuong ? '<script src="/js/chuyen-huong.js"></script>\n' : ''}<meta name="viewport" content="width=device-width, initial-scale=1">
<title>${e(t.tieuDe)}</title>
${t.moTa ? `<meta name="description" content="${e(t.moTa)}">\n` : ''}${t.chiMuc ? theSeo(t) : '<meta name="robots" content="noindex">'}
<link rel="icon" type="image/svg+xml" href="/anh/${LOGO.ten}">
<link rel="stylesheet" href="/css/trang.css">
${t.dauThem ?? ''}${js}
</head>
<body>
${dauTrang(t.duong, t)}
<main id="noi-dung">
${t.than}
</main>
${chanTrang()}
${nutNoi()}
</body>
</html>
`
}
