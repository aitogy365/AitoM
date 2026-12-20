// WEB-03 – Trang «Thiết bị tương thích» /thiet-bi (AITOGY-GSM-WEB-R01 mục 3 + 5.2). Chữ từ noi-dung.mjs.
import { e } from './khung.mjs'
import { THIET_BI as T } from './noi-dung.mjs'

export function trangThietBi() {
  const k = T.daKetNoi
  return `<section class="khoi dau-trang-con"><div class="bao">
<h1>Thiết bị tương thích</h1>
${T.moTrang.map(c => `<p class="mo-trang">${e(c)}</p>`).join('\n')}
</div></section>
<section class="khoi trang"><div class="bao">
<table class="bang">
<caption>Đã kết nối và kiểm chứng</caption>
<tbody>
<tr><td colspan="2">${e(k.thietBi)}</td></tr>
<tr><th scope="row">${e(k.camBienNhan)}</th><td>${e(k.camBien)}</td></tr>
</tbody>
</table>
</div></section>
<section class="khoi"><div class="bao">
<h2>2 đường truyền dữ liệu</h2>
<ol class="duong-truyen">
${T.duongTruyen.map(d => `<li><h3>${e(d.ten)}</h3><p>${e(d.mo)}</p></li>`).join('\n')}
</ol>
</div></section>
<section class="khoi trang"><div class="bao khoi-cuoi">
<h2>${e(T.ngoaiDanhSach[0])}</h2>
<p>${e(T.ngoaiDanhSach[1])}</p>
<p class="nhom-nut"><a class="nut chinh" href="/lien-he?loai=thiet-bi">${e(T.nutGui)}</a></p>
</div></section>`
}
