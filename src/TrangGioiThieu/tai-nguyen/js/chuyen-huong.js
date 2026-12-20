// WEB-01 (AITOGY-GSM-WEB-R01): giữ tương thích liên kết cũ – SPA trước đây chạy ở gốc với hash route (/#/tools).
// Nếu location.hash bắt đầu bằng «#/» thì chuyển sang /app/ kèm nguyên chuỗi truy vấn + hash. Tệp ngoài (CSP script-src 'self').
(function (w) {
  var l = w.location
  if (l && typeof l.hash === 'string' && l.hash.indexOf('#/') === 0) l.replace('/app/' + (l.search || '') + l.hash)
})(window)
