import { describe, expect, it } from 'vitest'
import { tidyRows } from './sheet'

// TR-04 (rà soát trần dữ liệu 23/12/2026): dán bảng nhiều kỳ đo vào thẻ «Lún theo mốc» (FcTool) – lưới đang có 1 kỳ → các cột kỳ 2, 3… bị cắt
// vì bảng được gọt theo số cột CŨ trước khi lưới kịp mở rộng. keepWide = true (dữ liệu từ onCells) → giữ đủ cột.
describe('tidyRows', () => {
  const r = [['M1', '0', '1', '2', '3'], ['M2', '5', '4', '', ''], ['', '', '', '', '']]
  it('lưới thường: gọt theo số cột, bỏ dòng trống cuối', () => {
    expect(tidyRows(r, 3, false)).toEqual([['M1', '0', '1'], ['M2', '5', '4']])
  })
  it('dữ liệu rộng hơn lưới (onCells): giữ đủ cột, bù ô thiếu', () => {
    expect(tidyRows(r, 3, true)).toEqual([['M1', '0', '1', '2', '3'], ['M2', '5', '4', '', '']])
    expect(tidyRows([['A', '1']], 3, true)).toEqual([['A', '1', '']])
  })
})
