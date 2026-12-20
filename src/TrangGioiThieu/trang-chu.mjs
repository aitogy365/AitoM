// WEB-02 – Trang chủ «/» (AITOGY-GSM-WEB-R01 mục 3 + 5.1). Chữ lấy từ noi-dung.mjs (nguyên văn mục 5.1).
import { DUONG_APP, HO_SO_NANG_LUC } from './cau-hinh.mjs'
import { anhManHinh, e } from './khung.mjs'
import { TRANG_CHU as T } from './noi-dung.mjs'

export function trangChu() {
  const [ctaTools, ctaTrinhDien, ctaThietBi] = T.cta
  const khoi = T.khoi.map((k, i) => `<article class="loi-ich${i % 2 ? ' dao' : ''}">
<div class="loi-ich-chu"><h3>${e(k.tieuDe)}</h3>${k.cau.map(c => `<p>${e(c)}</p>`).join('')}</div>
${anhManHinh(k._anh)}
</article>`).join('\n')
  return `<section class="hero"><div class="bao hero-luoi">
<div class="hero-chu">
<h1>${e(T.cauChinh)}</h1>
<p class="cau-phu">${e(T.cauPhu)}</p>
<p class="nhom-nut">
<a class="nut chinh" href="${DUONG_APP}#/tools" data-su-kien="bam_dung_thu_tools">${e(ctaTools)}</a>
<a class="nut" href="/lien-he?loai=trinh-dien" data-su-kien="bam_dat_lich">${e(ctaTrinhDien)}</a>
<a class="nut" href="/lien-he?loai=thiet-bi">${e(ctaThietBi)}</a>
</p>
</div>
${anhManHinh('hero')}
</div></section>
<section class="khoi"><div class="bao">
${khoi}
</div></section>
<section class="khoi trang"><div class="bao dai-thiet-bi">
<h2><a href="/thiet-bi">Thiết bị tương thích</a></h2>
<ul class="dong-may">${T.dongMay.map(m => `<li>${e(m)}</li>`).join('')}</ul>
</div></section>
<section class="khoi"><div class="bao khoi-tools">
<h2>Tools miễn phí</h2>
<p class="nhom-nut"><a class="nut chinh" href="${DUONG_APP}#/tools" data-su-kien="bam_dung_thu_tools">Dùng thử Tools</a></p>
</div></section>
<section class="khoi trang"><div class="bao khoi-aitogy">
<h2>AITOGY</h2>
${T.aitogy.map(c => `<p>${e(c)}</p>`).join('\n')}
${HO_SO_NANG_LUC ? `<p><a href="${e(HO_SO_NANG_LUC)}">Hồ sơ năng lực</a></p>` : ''}
</div></section>`
}
