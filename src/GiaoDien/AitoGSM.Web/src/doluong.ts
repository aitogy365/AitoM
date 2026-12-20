// WEB-08 (AITOGY-GSM-WEB-R01): sự kiện đo lường phía ứng dụng (/app/). Có Umami (window.umami, script cùng tên miền) → gửi; không có → bỏ qua.
// Lỗi đo lường không bao giờ làm hỏng ứng dụng.
export type SuKienApp = 'mo_khoa_tools' | 'bam_dung_thu_tools'

export function theoDoi(ten: SuKienApp) {
  try {
    const u = (globalThis as unknown as { umami?: { track?: (t: string) => void } }).umami
    if (u && typeof u.track === 'function') u.track(ten)
  } catch { /* đo lường lỗi không ảnh hưởng ứng dụng */ }
}

/**
 * Nạp script Umami nếu build có VITE_UMAMI_SRC + VITE_UMAMI_ID (W-QĐ-02 – CHỜ CHỦ DỰ ÁN chốt). Chỉ nhận đường dẫn CÙNG tên miền
 * (bắt đầu bằng «/») vì CSP script-src 'self'. Không cấu hình → không làm gì.
 */
export function napUmami(src = import.meta.env.VITE_UMAMI_SRC as string | undefined, id = import.meta.env.VITE_UMAMI_ID as string | undefined) {
  try {
    if (!src || !id || !/^\/[^/]/.test(src) || typeof document === 'undefined') return false
    const s = document.createElement('script')
    s.defer = true; s.src = src; s.setAttribute('data-website-id', id)
    document.head.appendChild(s)
    return true
  } catch { return false }
}
