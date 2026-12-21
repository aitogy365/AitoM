// WEB-16 (21/12/2026): tài khoản demo công khai (chủ dự án chốt công khai email + mật khẩu) – trang Đăng nhập hiện ô demo
// và điền sẵn khi mở từ nút «Vào xem demo» của trang giới thiệu (/app/?demo=1). Máy chủ cấp qua GET /api/v1/auth/demo (404 = tắt demo).
export type TaiKhoanDemo = { email: string; password: string }

/** Địa chỉ có ?demo=1 (mở từ nút «Vào xem demo»). */
export function coYeuCauDemo(search: string): boolean {
  return new URLSearchParams(search).get('demo') === '1'
}

/** Đọc phản hồi /api/v1/auth/demo – chỉ nhận đủ email + mật khẩu. */
export function docTaiKhoanDemo(x: unknown): TaiKhoanDemo | null {
  if (!x || typeof x !== 'object') return null
  const { email, password } = x as Record<string, unknown>
  return typeof email === 'string' && email && typeof password === 'string' && password ? { email, password } : null
}
