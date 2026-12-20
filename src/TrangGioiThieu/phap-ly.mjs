// WEB-06 – Trang khung «Điều khoản sử dụng» /dieu-khoan và «Bảo mật dữ liệu» /bao-mat (AITOGY-GSM-WEB-R01 mục 3).
// Đầu trang luôn ghi «Bản thảo — đang được rà soát pháp lý» cho đến khi luật sư duyệt. Nội dung điều khoản theo mục 5.5 – tài liệu v1.0
// CHƯA CÓ mục 5.5 → không tự soạn điều khoản (CHỜ CHỦ DỰ ÁN cấp bản đã qua luật sư).
import { e } from './khung.mjs'
import { NHAN_MUC_3 } from './noi-dung.mjs'

export function trangPhapLy(tieuDe) {
  return `<section class="khoi dau-trang-con"><div class="bao">
<p class="ban-thao" role="note">${e(NHAN_MUC_3.banThao)}</p>
<h1>${e(tieuDe)}</h1>
</div></section>
<section class="khoi trang"><div class="bao khoi-cuoi noi-dung-phap-ly"></div></section>`
}
