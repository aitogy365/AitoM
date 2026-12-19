// GD-6 (hồ sơ giao diện v3 – 6.1/6.2): «Chép kết quả» – mọi công cụ chép được chỉ số + bảng kết quả, dán thẳng vào Excel (cột cách bằng Tab).
import { describe, expect, it } from 'vitest'
import { ketQuaSangTsv } from './chepketqua'

describe('ketQuaSangTsv', () => {
  it('tiêu đề, chỉ số rồi từng bảng; ô cách Tab, dòng trống giữa các phần', () => expect(ketQuaSangTsv('Kết quả', [['m₀', '1,2 mm']],
    [[['Điểm', 'H (m)'], ['P1', '5,123']], [['A', 'B'], ['1', '2']]])).toBe('Kết quả\nm₀\t1,2 mm\n\nĐiểm\tH (m)\nP1\t5,123\n\nA\tB\n1\t2'))
  it('bỏ ký tự Tab / xuống dòng trong ô để không vỡ cột', () => expect(ketQuaSangTsv('', [], [[['a\tb', 'c\nd']]])).toBe('a b\tc d'))
  it('không có gì → chuỗi rỗng', () => expect(ketQuaSangTsv('', [], [])).toBe(''))
})
