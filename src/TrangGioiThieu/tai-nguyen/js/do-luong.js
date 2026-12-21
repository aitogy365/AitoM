// WEB-08 (AITOGY-GSM-WEB-R01): đo lường phía trang công khai – lớp sự kiện trung lập (W-QĐ-02 chưa chốt; mặc định đề xuất Umami tự cài).
// Có window.umami (script Umami cùng tên miền) → umami.track(tên); không có → chỉ ghi vào window.aitoSuKien để kiểm trong môi trường dev.
// Mọi lời gọi bọc try/catch: script đo lường lỗi KHÔNG chặn hiển thị trang. Lưu UTM vào localStorage «aito.utm» để biểu mẫu Liên hệ đọc lại.
(function (w) {
  var SU_KIEN = ['xem_trang', 'bam_dung_thu_tools', 'bam_dat_lich', 'gui_form_trinh_dien', 'gui_form_bao_gia', 'bam_hotline', 'bam_zalo', 'mo_khoa_tools', 'bam_demo']
  var TEN_UTM = ['utm_source', 'utm_medium', 'utm_campaign', 'utm_content']
  w.aitoSuKien = w.aitoSuKien || []

  function theoDoi(ten, duLieu) {
    try {
      if (SU_KIEN.indexOf(ten) < 0) return
      w.aitoSuKien.push({ ten: ten, luc: Date.now() })
      if (w.umami && typeof w.umami.track === 'function') w.umami.track(ten, duLieu)
    } catch (_) { /* đo lường lỗi không ảnh hưởng trang */ }
  }

  function luuUtm(search) {
    try {
      var q = {}, co = false
      String(search || '').replace(/^\?/, '').split('&').forEach(function (p) {
        var i = p.indexOf('='); if (i < 0) return
        var k = decodeURIComponent(p.slice(0, i))
        if (TEN_UTM.indexOf(k) >= 0) { q[k] = decodeURIComponent(p.slice(i + 1).replace(/\+/g, ' ')).slice(0, 200); co = true }
      })
      if (!co) return
      TEN_UTM.forEach(function (k) { if (!q[k]) q[k] = '' })
      w.localStorage.setItem('aito.utm', JSON.stringify(q))
    } catch (_) { /* trình duyệt chặn lưu trữ – bỏ qua */ }
  }

  w.aitoTheoDoi = theoDoi
  w.AitoDoLuong = { SU_KIEN: SU_KIEN, theoDoi: theoDoi, luuUtm: luuUtm }

  try {
    luuUtm(w.location && w.location.search)
    theoDoi('xem_trang')
    var d = w.document
    if (d && d.addEventListener) d.addEventListener('click', function (ev) {
      var el = ev.target
      while (el && el.getAttribute && !el.getAttribute('data-su-kien')) el = el.parentNode
      if (el && el.getAttribute) theoDoi(el.getAttribute('data-su-kien'))
    }, true)
  } catch (_) { /* không chặn trang */ }
})(window)
