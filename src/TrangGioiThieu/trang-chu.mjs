// WEB-02 – Trang chủ «/» (AITOGY-GSM-WEB-R01 mục 3 + 5.1). Chữ lấy từ bộ chữ của ngôn ngữ đang dựng (VI: noi-dung.mjs – nguyên văn 5.1).
import { DUONG_APP, HO_SO_NANG_LUC } from './cau-hinh.mjs'
import { anhManHinh, e } from './khung.mjs'
import { lk, nd } from './ngon-ngu.mjs'

export function trangChu() {
  const T = nd().TRANG_CHU, N = nd().NHAN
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
<a class="nut" href="${lk('/lien-he')}?loai=trinh-dien" data-su-kien="bam_dat_lich">${e(ctaTrinhDien)}</a>
<a class="nut" href="${lk('/lien-he')}?loai=thiet-bi">${e(ctaThietBi)}</a>
</p>
</div>
${anhManHinh('hero')}
</div></section>
<section class="khoi"><div class="bao">
${khoi}
</div></section>
<section class="khoi trang"><div class="bao dai-thiet-bi">
<h2><a href="${lk('/thiet-bi')}">${e(N.thietBi)}</a></h2>
<ul class="dong-may">${T.dongMay.map(m => `<li>${e(m)}</li>`).join('')}</ul>
</div></section>
<section class="khoi"><div class="bao khoi-tools">
<h2>${e(N.toolsMienPhi)}</h2>
<p class="nhom-nut"><a class="nut chinh" href="${DUONG_APP}#/tools" data-su-kien="bam_dung_thu_tools">${e(N.dungThuTools)}</a></p>
</div></section>
<section class="khoi trang"><div class="bao khoi-aitogy">
<h2>${e(N.aitogy)}</h2>
${T.aitogy.map(c => `<p>${e(c)}</p>`).join('\n')}
${HO_SO_NANG_LUC ? `<p><a href="${e(HO_SO_NANG_LUC)}">${e(N.hoSoNangLuc)}</a></p>` : ''}
</div></section>`
}
