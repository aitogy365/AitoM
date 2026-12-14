// Định dạng số đo thống nhất toàn hệ thống (chủ dự án 25/11): giá trị kỹ thuật và giá trị đo luôn 3 chữ số sau dấu phẩy.
// Không dùng cho tọa độ, khoảng cách, diện tích, phần trăm, số đếm.

/** Giá trị hiển thị: 3 chữ số thập phân theo ngôn ngữ trình duyệt (vd. 4,003 · 350,000); null → "—". */
export const so3 = (v: number | null | undefined): string =>
  v == null || !Number.isFinite(v) ? '—' : v.toLocaleString(undefined, { minimumFractionDigits: 3, maximumFractionDigits: 3 })

/** Giá trị cho tệp CSV (máy đọc): dấu chấm thập phân, 3 chữ số, không phân tách hàng nghìn. */
export const so3Csv = (v: number | null | undefined): string => v == null || !Number.isFinite(v) ? '' : v.toFixed(3)
