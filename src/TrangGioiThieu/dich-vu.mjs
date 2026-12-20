// WEB-04 – Trang «Dịch vụ và chi phí» /dich-vu (AITOGY-GSM-WEB-R01 mục 3 + 5.3). Không có con số tiền nào trên trang.
import { CAM_KET_PHAN_HOI } from './cau-hinh.mjs'
import { e } from './khung.mjs'
import { lk, nd } from './ngon-ngu.mjs'

export function trangDichVu() {
  const T = nd().DICH_VU, N = nd().NHAN
  return `<section class="khoi dau-trang-con"><div class="bao">
<h1>${e(N.dichVu)}</h1>
<p class="mo-trang">${e(T.moTrang)}</p>
</div></section>
<section class="khoi trang"><div class="bao hai-cot">
${T.truongHop.map(th => `<article class="the">
<h2>${e(th.ten)}</h2>
${th.cau.map(c => `<p>${e(c)}</p>`).join('\n')}
</article>`).join('\n')}
</div></section>
<section class="khoi"><div class="bao">
<h2>${e(N.quyTrinh)}</h2>
<ol class="quy-trinh">
${T.quyTrinh.map(b => `<li>${e(b)}</li>`).join('\n')}
</ol>
</div></section>
<section class="khoi trang"><div class="bao khoi-cuoi">
<h2>${e(N.gia)}</h2>
<p>${e(T.gia)}</p>
<p class="nhom-nut"><a class="nut chinh" href="${lk('/lien-he')}?loai=bao-gia">${e(T.nutBaoGia)}</a></p>
${CAM_KET_PHAN_HOI ? `<p class="cam-ket">${e(CAM_KET_PHAN_HOI)}</p>` : ''}
</div></section>`
}
