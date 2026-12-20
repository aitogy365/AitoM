// WEB-03 – Trang «Thiết bị tương thích» /thiet-bi (AITOGY-GSM-WEB-R01 mục 3 + 5.2). Chữ từ bộ chữ của ngôn ngữ đang dựng.
import { e } from './khung.mjs'
import { lk, nd } from './ngon-ngu.mjs'

export function trangThietBi() {
  const T = nd().THIET_BI, N = nd().NHAN, k = T.daKetNoi
  return `<section class="khoi dau-trang-con"><div class="bao">
<h1>${e(N.thietBi)}</h1>
${T.moTrang.map(c => `<p class="mo-trang">${e(c)}</p>`).join('\n')}
</div></section>
<section class="khoi trang"><div class="bao">
<table class="bang">
<caption>${e(N.daKetNoi)}</caption>
<tbody>
<tr><td colspan="2">${e(k.thietBi)}</td></tr>
<tr><th scope="row">${e(k.camBienNhan)}</th><td>${e(k.camBien)}</td></tr>
</tbody>
</table>
</div></section>
<section class="khoi"><div class="bao">
<h2>${e(N.haiDuongTruyen)}</h2>
<ol class="duong-truyen">
${T.duongTruyen.map(d => `<li><h3>${e(d.ten)}</h3><p>${e(d.mo)}</p></li>`).join('\n')}
</ol>
</div></section>
<section class="khoi trang"><div class="bao khoi-cuoi">
<h2>${e(T.ngoaiDanhSach[0])}</h2>
<p>${e(T.ngoaiDanhSach[1])}</p>
<p class="nhom-nut"><a class="nut chinh" href="${lk('/lien-he')}?loai=thiet-bi">${e(T.nutGui)}</a></p>
</div></section>`
}
