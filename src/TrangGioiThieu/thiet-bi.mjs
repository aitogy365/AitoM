// WEB-03 – Trang «Thiết bị tương thích» /thiet-bi (AITOGY-GSM-WEB-R01 mục 3 + 5.2); WEB-15 (21/12/2026): bỏ bảng (hàng đầu thiếu cột nhãn),
// thay bằng thẻ «Đã kết nối và kiểm chứng»; 2 đường truyền dạng thẻ có biểu tượng (Gateway 4G không có dòng mô tả – quyết định 3).
import { bieuTuong } from './bieu-tuong.mjs'
import { e } from './khung.mjs'
import { lk, nd } from './ngon-ngu.mjs'

export function trangThietBi() {
  const T = nd().THIET_BI, N = nd().NHAN
  return `<section class="khoi dau-trang-con"><div class="bao">
<h1>${e(N.thietBi)}</h1>
${T.moTrang.map(c => `<p class="mo-trang">${e(c)}</p>`).join('\n')}
</div></section>
<section class="khoi trang"><div class="bao">
<div class="the-kiem-chung">
${bieuTuong('dat', 'bt bt-o')}
<div><h2>${e(N.daKetNoi)}</h2><p>${e(T.daKetNoi.thietBi)}</p></div>
</div>
</div></section>
<section class="khoi"><div class="bao">
<h2>${e(N.haiDuongTruyen)}</h2>
<ol class="duong-truyen">
${T.duongTruyen.map(d => `<li>${bieuTuong(d._icon, 'bt bt-o')}<h3>${e(d.ten)}</h3>${d.mo ? `<p>${e(d.mo)}</p>` : ''}</li>`).join('\n')}
</ol>
</div></section>
<section class="khoi trang"><div class="bao khoi-cuoi dai-cta">
<h2>${e(T.ngoaiDanhSach[0])}</h2>
<p>${e(T.ngoaiDanhSach[1])}</p>
<p class="nhom-nut"><a class="nut chinh" href="${lk('/lien-he')}?loai=thiet-bi">${e(T.nutGui)}</a></p>
</div></section>`
}
