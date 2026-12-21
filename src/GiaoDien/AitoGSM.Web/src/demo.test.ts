// WEB-16 (21/12/2026): trang Đăng nhập điền sẵn tài khoản demo khi mở từ nút «Vào xem demo» (/app/?demo=1).
import { describe, expect, it } from 'vitest'
import { coYeuCauDemo, docTaiKhoanDemo } from './demo'

describe('coYeuCauDemo', () => {
  it('nhận ?demo=1 (kể cả có tham số khác), bỏ qua giá trị khác', () => {
    expect(coYeuCauDemo('?demo=1')).toBe(true)
    expect(coYeuCauDemo('?utm_source=zalo&demo=1')).toBe(true)
    expect(coYeuCauDemo('')).toBe(false)
    expect(coYeuCauDemo('?demo=0')).toBe(false)
    expect(coYeuCauDemo('?demox=1')).toBe(false)
  })
})

describe('docTaiKhoanDemo', () => {
  it('chỉ nhận đủ email + mật khẩu dạng chuỗi', () => {
    expect(docTaiKhoanDemo({ email: 'demo@aitogy.vn', password: 'Demo-2026' })).toEqual({ email: 'demo@aitogy.vn', password: 'Demo-2026' })
    expect(docTaiKhoanDemo({ email: 'demo@aitogy.vn' })).toBeNull()
    expect(docTaiKhoanDemo(null)).toBeNull()
    expect(docTaiKhoanDemo({ email: '', password: 'x' })).toBeNull()
  })
})
