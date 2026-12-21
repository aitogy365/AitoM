// WEB-02 – Trang chủ «/» (AITOGY-GSM-WEB-R01 mục 3 + 5.1); WEB-15 (21/12/2026) – làm lại giao diện theo SUA-GIAO-DIEN-2112.md:
// hero + khung tài khoản demo (khi chưa có ảnh thật), 4 khối lợi ích dạng thẻ có biểu tượng (chưa có ảnh) hoặc xen kẽ ảnh (có ảnh – WEB-17),
// dải tương thích Dây rung / Analog, dải Tools, khối AITOGY CO.,LTD. Chữ lấy từ bộ chữ của ngôn ngữ đang dựng.
import { ANH, DEMO_URL, DUONG_APP, HO_SO_NANG_LUC } from './cau-hinh.mjs'
import { BT_KHOI, bieuTuong } from './bieu-tuong.mjs'
import { anhManHinh, e } from './khung.mjs'
import { lk, nd } from './ngon-ngu.mjs'

/** Khung tài khoản demo (WEB-16) – nút mở trang Đăng nhập với tài khoản demo điền sẵn. */
function khungDemo(lop) {
  const N = nd().NHAN
  return `<div class="${lop}">
${bieuTuong('phat', 'bt bt-lon')}
<h2 class="demo-tieu-de">${e(N.demoTieuDe)}</h2>
<p>${e(N.demoMoTa)}</p>
<p class="nhom-nut"><a class="nut chinh" href="${DEMO_URL}" data-su-kien="bam_demo">${bieuTuong('mui-ten', 'bt bt-nho')} ${e(N.demoNut)}</a></p>
</div>`
}

/** Một khối lợi ích: có ảnh thật → hàng xen kẽ chữ | ảnh; chưa có → thẻ có biểu tượng (không hiện ô sọc giữ chỗ). */
function khoiLoiIch(k, i) {
  const chu = `<h3>${e(k.tieuDe)}</h3>${k.cau.map(c => `<p>${e(c)}</p>`).join('')}`
  if (ANH[k._anh]?.co) return `<article class="loi-ich${i % 2 ? ' dao' : ''}">
<div class="loi-ich-chu">${bieuTuong(BT_KHOI[k._anh], 'bt bt-o')}${chu}</div>
${anhManHinh(k._anh)}
</article>`
  return `<article class="the-loi-ich">
${bieuTuong(BT_KHOI[k._anh], 'bt bt-o')}
${chu}
</article>`
}

export function trangChu() {
  const T = nd().TRANG_CHU, N = nd().NHAN
  const [ctaTools, ctaTrinhDien, ctaThietBi] = T.cta
  const coAnhKhoi = T.khoi.some(k => ANH[k._anh]?.co)
  const khoi = T.khoi.map(khoiLoiIch).join('\n')
  const bieuTuongLoai = ['day-rung', 'dong-ho']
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
${ANH.hero.co ? anhManHinh('hero') : khungDemo('hero-demo')}
</div></section>
<section class="khoi"><div class="bao">
<div class="${coAnhKhoi ? 'ds-loi-ich' : 'luoi-loi-ich'}">
${khoi}
</div>
</div></section>
<section class="khoi trang"><div class="bao dai-tuong-thich">
<h2>${e(T.tuongThich.tieuDe)}</h2>
<ul class="loai-tin-hieu">${T.tuongThich.loai.map((l, i) => `<li>${bieuTuong(bieuTuongLoai[i] ?? 'tin-hieu', 'bt bt-o')}<h3>${e(l)}</h3></li>`).join('')}</ul>
<p><a class="lien-ket-mui-ten" href="${lk('/thiet-bi')}">${e(N.thietBi)} ${bieuTuong('mui-ten', 'bt bt-nho')}</a></p>
</div></section>
<section class="khoi"><div class="bao">
<div class="dai-tools">
${bieuTuong('may-tinh-tay', 'bt bt-lon')}
<h2>${e(N.toolsMienPhi)}</h2>
<p class="nhom-nut"><a class="nut chinh" href="${DUONG_APP}#/tools" data-su-kien="bam_dung_thu_tools">${e(N.dungThuTools)}</a></p>
</div>
</div></section>
<section class="khoi trang"><div class="bao khoi-aitogy">
${bieuTuong('nguoi', 'bt bt-o')}
<div>
<h2>${e(T.aitogyTieuDe)}</h2>
${T.aitogy.map(c => `<p>${e(c)}</p>`).join('\n')}
${HO_SO_NANG_LUC ? `<p><a href="${e(HO_SO_NANG_LUC)}">${e(N.hoSoNangLuc)}</a></p>` : ''}
</div>
</div></section>`
}
