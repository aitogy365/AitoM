// GD-6 (hồ sơ giao diện v3 – 2.1, 28–30): chip lọc thẻ dự án – Tất cả 4 · Cần xử lý 3 · Chờ cấu hình 1.
import { describe, expect, it } from 'vitest'
import { demDuAn, locDuAn, type DuAnTT } from './tongquan'

// Bộ mẫu của hồ sơ: Thác Bạc (Đỏ – vượt ngưỡng), demo6 (chờ gán cảm biến), GIẢ LẬP (mất dữ liệu), DEMO4 (mất dữ liệu)
const P: DuAnTT[] = [
  { projectId: 'tb', status: 'ALARM' }, { projectId: 'd6', status: 'AWAITING_ASSIGNMENT' },
  { projectId: 'gl', status: 'STALE' }, { projectId: 'd4', status: 'OFFLINE' },
]
describe('chip dự án', () => {
  it('đếm 4 / 3 / 1 (không còn «Ổn định» sai nghĩa)', () => expect(demDuAn(P)).toEqual({ all: 4, action: 3, config: 1 }))
  it('Cần xử lý = có cảnh báo hoặc mất dữ liệu / mất kết nối', () => expect(locDuAn(P, 'action').map(x => x.projectId)).toEqual(['tb', 'gl', 'd4']))
  it('Chờ cấu hình = chờ gán cảm biến / chưa có số liệu', () => expect(locDuAn([...P, { projectId: 'n', status: 'NO_DATA' }], 'config').map(x => x.projectId)).toEqual(['d6', 'n']))
  it('Bình thường không thuộc nhóm nào ngoài Tất cả', () => expect(demDuAn([{ projectId: 'x', status: 'NORMAL' }])).toEqual({ all: 1, action: 0, config: 0 }))
})
