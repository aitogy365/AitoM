import { describe, expect, it } from 'vitest'
import { boYeuCau } from './moinhat'

// RS-19 (rà soát 22/12/2026): đổi dự án nhanh – phản hồi của dự án CŨ về SAU phản hồi của dự án mới từng ghi đè màn hình
// (Cảnh báo: danh sách của dự án A dưới tiêu đề dự án B tới 30 s; Bản đồ: điểm + quầng cảnh báo + khung nhìn của dự án cũ).
describe('RS-19 – chỉ áp phản hồi của yêu cầu mới nhất', () => {
  it('yêu cầu cũ về sau yêu cầu mới → bị bỏ', async () => {
    const b = boYeuCau()
    const shown: string[] = []
    const goi = async (du: string, ms: number) => { const con = b.bat(); await new Promise(r => setTimeout(r, ms)); if (con()) shown.push(du) }
    await Promise.all([goi('A', 30), goi('B', 5)]) // A gửi trước nhưng về sau
    expect(shown).toEqual(['B'])
  })
  it('không chồng nhau → đều được áp', async () => {
    const b = boYeuCau()
    const c1 = b.bat(); expect(c1()).toBe(true)
    const c2 = b.bat(); expect(c1()).toBe(false); expect(c2()).toBe(true)
  })
  it('huy(): rời trang / đổi dự án → mọi yêu cầu đang chạy đều bị bỏ', () => {
    const b = boYeuCau()
    const c = b.bat(); b.huy(); expect(c()).toBe(false)
  })
})
