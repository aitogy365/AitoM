// WEB-05 (AITOGY-GSM-WEB-R01): biểu mẫu /lien-he – fetch tối thiểu, không framework. Không có JS thì biểu mẫu HTML vẫn gửi được (API trả 303).
// Hàm thuần đưa ra window.AitoLienHe để kiểm thử (kiem-thu/lien-he.test.mjs chạy đúng tệp này).
(function (w) {
  var KHOA_UTM = 'aito.utm'
  var TEN_UTM = ['utm_source', 'utm_medium', 'utm_campaign', 'utm_content']

  function thamSo(search) {
    var o = {}
    String(search || '').replace(/^\?/, '').split('&').forEach(function (p) {
      if (!p) return
      var i = p.indexOf('='), k = i < 0 ? p : p.slice(0, i), v = i < 0 ? '' : p.slice(i + 1)
      try { o[decodeURIComponent(k)] = decodeURIComponent(v.replace(/\+/g, ' ')) } catch (_) { /* bỏ qua tham số hỏng */ }
    })
    return o
  }

  /** ?loai=thiet-bi | bao-gia (| trinh-dien) → nhu cầu của biểu mẫu B; lạ → bao-gia. */
  function nhuCauTheoLoai(search) {
    var l = thamSo(search).loai
    return l === 'thiet-bi' ? 'thiet-bi' : 'bao-gia'
  }

  /** UTM: ưu tiên địa chỉ trang hiện tại; thiếu thì đọc bản đã lưu (localStorage, WEB-08 ghi khi khách vào bất kỳ trang công khai nào). */
  function docUtm(search) {
    var q = thamSo(search), luu = {}
    try { luu = JSON.parse(w.localStorage.getItem(KHOA_UTM) || '{}') || {} } catch (_) { luu = {} }
    var coTrenTrang = TEN_UTM.some(function (k) { return q[k] })
    var nguon = coTrenTrang ? q : luu, kq = {}
    TEN_UTM.forEach(function (k) { kq[k] = typeof nguon[k] === 'string' ? nguon[k].slice(0, 200) : '' })
    return kq
  }

  function tepQuaCo(kichThuoc, toiDa) { return kichThuoc > toiDa }

  w.AitoLienHe = { nhuCauTheoLoai: nhuCauTheoLoai, docUtm: docUtm, tepQuaCo: tepQuaCo }

  var d = w.document
  if (!d) return
  function khoiDong() {
    var loc = w.location, utm = docUtm(loc.search), q = thamSo(loc.search)
    var tb = d.querySelector('.thong-bao-gui'), mau = d.querySelector('form.bieu-mau')
    if (tb && mau && (q.gui === 'ok' || q.gui === 'loi')) { tb.textContent = mau.getAttribute(q.gui === 'ok' ? 'data-ok' : 'data-loi'); tb.hidden = false }
    var nc = d.querySelector('input[data-theo-loai]')
    if (nc) nc.value = nhuCauTheoLoai(loc.search)
    if (q.loai) { var dich = d.getElementById(q.loai === 'trinh-dien' ? 'trinh-dien' : 'bao-gia'); if (dich && dich.scrollIntoView) dich.scrollIntoView() }

    Array.prototype.forEach.call(d.querySelectorAll('form.bieu-mau'), function (f) {
      TEN_UTM.forEach(function (k) { if (f.elements[k]) f.elements[k].value = utm[k] })
      if (f.elements.trang_nguon) f.elements.trang_nguon.value = loc.pathname
      f.addEventListener('submit', function (ev) {
        if (!w.fetch || !w.FormData) return // trình duyệt cũ: để biểu mẫu HTML tự gửi
        ev.preventDefault()
        var kq = f.querySelector('.ket-qua'), nut = f.querySelector('button[type=submit]')
        var tep = f.elements.tep
        if (tep && tep.files && tep.files[0] && tepQuaCo(tep.files[0].size, Number(tep.getAttribute('data-toi-da')))) {
          kq.textContent = f.getAttribute('data-loi'); tep.focus(); return
        }
        nut.disabled = true
        w.fetch(f.action, { method: 'POST', body: new w.FormData(f), headers: { Accept: 'application/json' } })
          .then(function (r) {
            var ok = r.status === 201
            kq.textContent = f.getAttribute(ok ? 'data-ok' : 'data-loi')
            if (ok) { f.reset(); if (w.aitoTheoDoi) w.aitoTheoDoi(f.id === 'form-trinh-dien' ? 'gui_form_trinh_dien' : 'gui_form_bao_gia') }
          })
          .catch(function () { kq.textContent = f.getAttribute('data-loi') })
          .then(function () { nut.disabled = false })
      })
    })
  }
  if (d.readyState === 'loading') d.addEventListener('DOMContentLoaded', khoiDong); else khoiDong()
})(window)
