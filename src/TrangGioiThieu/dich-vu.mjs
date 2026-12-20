// WEB-04 – Trang «Dịch vụ và chi phí» /dich-vu (AITOGY-GSM-WEB-R01 mục 3 + 5.3). Không có con số tiền nào trên trang.
import { CAM_KET_PHAN_HOI } from './cau-hinh.mjs'
import { e } from './khung.mjs'
import { DICH_VU as T } from './noi-dung.mjs'

export function trangDichVu() {
  return `<section class="khoi dau-trang-con"><div class="bao">
<h1>Dịch vụ và chi phí</h1>
<p class="mo-trang">${e(T.moTrang)}</p>
</div></section>
<section class="khoi trang"><div class="bao hai-cot">
${T.truongHop.map(th => `<article class="the">
<h2>${e(th.ten)}</h2>
${th.cau.map(c => `<p>${e(c)}</p>`).join('\n')}
</article>`).join('\n')}
</div></section>
<section class="khoi"><div class="bao">
<h2>Quy trình dịch vụ</h2>
<ol class="quy-trinh">
${T.quyTrinh.map(b => `<li>${e(b)}</li>`).join('\n')}
</ol>
</div></section>
<section class="khoi trang"><div class="bao khoi-cuoi">
<h2>Giá</h2>
<p>${e(T.gia)}</p>
<p class="nhom-nut"><a class="nut chinh" href="/lien-he?loai=bao-gia">${e(T.nutBaoGia)}</a></p>
${CAM_KET_PHAN_HOI ? `<p class="cam-ket">${e(CAM_KET_PHAN_HOI)}</p>` : ''}
</div></section>`
}
