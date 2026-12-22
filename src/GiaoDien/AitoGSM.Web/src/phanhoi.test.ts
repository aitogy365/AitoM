import { describe, expect, it } from 'vitest'
import { docJson, loiTuPhanHoi } from './phanhoi'

// RS-18 (rà soát 22/12/2026): Nginx trả 413 / 502 / 504 dạng trang HTML (lúc đổi thẻ triển khai, tệp quá lớn…) → trước: JSON.parse ném
// «Unexpected token '<'» (SyntaxError) thay vì ApiError, các nhánh xử lý theo status không chạy; thẻ M100 trang Kết nối còn đọc thân lỗi như cấu hình → trắng trang.
describe('RS-18 – đọc phản hồi API', () => {
  it('JSON hợp lệ → đối tượng; rỗng / HTML / hỏng → undefined (không ném)', () => {
    expect(docJson('{"code":"X"}')).toEqual({ code: 'X' })
    expect(docJson('')).toBeUndefined()
    expect(docJson('<html><body>413 Request Entity Too Large</body></html>')).toBeUndefined()
    expect(docJson('{"a":')).toBeUndefined()
  })
  it('lỗi JSON của API → mã + nội dung của API', () => {
    expect(loiTuPhanHoi(403, 'Forbidden', { code: 'DEMO_READONLY', detail: 'Chỉ xem', violations: ['a'], correlationId: 'c1' }))
      .toEqual({ status: 403, code: 'DEMO_READONLY', detail: 'Chỉ xem', violations: ['a'], correlationId: 'c1' })
  })
  it('trang lỗi HTML của Nginx → HTTP_<mã> + statusText (vẫn là lỗi API có status)', () => {
    expect(loiTuPhanHoi(413, 'Request Entity Too Large', undefined))
      .toEqual({ status: 413, code: 'HTTP_413', detail: 'Request Entity Too Large', violations: [], correlationId: undefined })
    expect(loiTuPhanHoi(502, '', undefined).detail).toBe('HTTP 502')
  })
})
