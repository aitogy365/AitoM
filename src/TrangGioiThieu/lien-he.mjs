// WEB-05 – Trang «Liên hệ» /lien-he (AITOGY-GSM-WEB-R01 mục 3 + 5.4): 2 biểu mẫu HTML gửi thẳng API công khai POST /api/v1/cong-khai/lien-he.
// Không JS vẫn gửi được (API trả 303 về /lien-he/?gui=ok|loi); có JS (js/lien-he.js) thì gửi bằng fetch, giữ người dùng trên trang.
import { e } from './khung.mjs'
import { lk, nd } from './ngon-ngu.mjs'
import { ZALO_QR } from './cau-hinh.mjs'

const API = '/api/v1/cong-khai/lien-he'
const TOI_DA = 5 * 1024 * 1024

/** Ô bắt buộc theo API (họ tên, số điện thoại) – không suy từ nhãn để bản EN không lệch. */
const BAT_BUOC = new Set(['ho_ten', 'so_dien_thoai'])

/** Ô nhập: name, nhãn, kiểu. */
function o(id, name, nhan, kieu = 'text', them = '') {
  const req = BAT_BUOC.has(name) ? ' required' : ''
  const ctl = kieu === 'textarea'
    ? `<textarea id="${id}" name="${name}" rows="4" maxlength="2000"${req}></textarea>`
    : `<input type="${kieu}" id="${id}" name="${name}"${req}${them}>`
  return `<p class="o"><label for="${id}">${e(nhan)}</label>${ctl}</p>`
}

function chanForm(form) {
  const T = nd().LIEN_HE
  return `<div class="bay" aria-hidden="true"><label>Website<input type="text" name="website" tabindex="-1" autocomplete="off"></label></div>
${['utm_source', 'utm_medium', 'utm_campaign', 'utm_content', 'trang_nguon'].map(u => `<input type="hidden" name="${u}" value="">`).join('\n')}
<p class="dong-y"><label><input type="checkbox" name="dong_y" value="1" required> <span>${e(nd().NHAN_MUC_3.dongY)}</span></label></p>
<p class="cam-ket-bm">${e(T.camKet)} <a href="${lk('/bao-mat')}">${e(nd().CHAN_TRANG.baoMat)}</a></p>
<p class="nhom-nut"><button class="nut chinh" type="submit">${e(form.nutGui)}</button></p>
<p class="ket-qua" role="status" aria-live="polite"></p>`
}

export function trangLienHe() {
  const T = nd().LIEN_HE, N = nd().NHAN
  const A = T.formA, B = T.formB
  const [hoTen, sdt, email, donVi, congTrinh, thoiGian, loiNhan] = A.nhan
  const [bHoTen, bSdt, bEmail, bDonVi, bTep, bLoiNhan] = B.nhan
  const attrs = `class="bieu-mau" method="post" action="${API}" enctype="multipart/form-data" data-ok="${e(N.guiOk)}" data-loi="${e(N.guiLoi)}"`
  return `<section class="khoi dau-trang-con"><div class="bao">
<h1>${e(N.lienHe)}</h1>
<p class="thong-bao-gui" role="status" aria-live="polite" hidden></p>
</div></section>
<section class="khoi"><div class="bao hai-cot">
<form id="form-trinh-dien" ${attrs}>
<h2 id="trinh-dien">${e(A.tieuDe)}</h2>
<input type="hidden" name="nhu_cau" value="trinh-dien">
${o('a-ho-ten', 'ho_ten', hoTen, 'text', ' maxlength="120" autocomplete="name"')}
${o('a-sdt', 'so_dien_thoai', sdt, 'tel', ' maxlength="20" autocomplete="tel"')}
${o('a-email', 'email', email, 'email', ' maxlength="200" autocomplete="email"')}
${o('a-don-vi', 'don_vi', donVi, 'text', ' maxlength="200" autocomplete="organization"')}
<p class="o"><label for="a-cong-trinh">${e(congTrinh)}</label><select id="a-cong-trinh" name="cong_trinh"><option value=""></option>${A.congTrinh.map(c => `<option value="${c._v}">${e(c.nhan)}</option>`).join('')}</select></p>
${o('a-thoi-gian', 'thoi_gian_mong_muon', thoiGian, 'text', ' maxlength="100"')}
${o('a-loi-nhan', 'loi_nhan', loiNhan, 'textarea')}
${chanForm(A)}
</form>
<form id="form-bao-gia" ${attrs}>
<h2 id="bao-gia">${e(B.tieuDe)}</h2>
<input type="hidden" name="nhu_cau" value="bao-gia" data-theo-loai>
${o('b-ho-ten', 'ho_ten', bHoTen, 'text', ' maxlength="120" autocomplete="name"')}
${o('b-sdt', 'so_dien_thoai', bSdt, 'tel', ' maxlength="20" autocomplete="tel"')}
${o('b-email', 'email', bEmail, 'email', ' maxlength="200" autocomplete="email"')}
${o('b-don-vi', 'don_vi', bDonVi, 'text', ' maxlength="200" autocomplete="organization"')}
<p class="o"><label for="b-tep">${e(bTep)}</label><input type="file" id="b-tep" name="tep" accept=".xlsx,.pdf,.png,.jpg,.jpeg" data-toi-da="${TOI_DA}"></p>
${o('b-loi-nhan', 'loi_nhan', bLoiNhan, 'textarea')}
${chanForm(B)}
</form>
</div></section>
<section class="khoi khoi-zalo"><div class="bao">
<div class="the zalo-lien-he">
<h2>${e(N.zaloMo)}</h2>
<img src="/anh/${ZALO_QR.tep}" width="${ZALO_QR.canh / 2}" height="${ZALO_QR.canh / 2}" alt="${e(N.zaloAnh)}" loading="lazy" decoding="async">
<p>${e(N.zaloQr)}</p>
<p class="nhom-nut"><a class="nut" href="${e(ZALO_QR.url)}" data-su-kien="bam_zalo" target="_blank" rel="noopener">${e(N.zaloMo)}</a></p>
</div>
</div></section>`
}
