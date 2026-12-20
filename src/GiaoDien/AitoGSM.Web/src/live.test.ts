import { describe, expect, it } from 'vitest'
import { LIVE_ALARM_GAP_MS, LIVE_VALUE_GAP_MS, liveDelay } from './live'

// GL-HN (20/12/2026): gom sự kiện «có số mới» – trang không tải lại dồn dập (website đơ ở dự án 150 cảm biến); cảnh báo vẫn hiện nhanh.
describe('liveDelay', () => {
  it('số mới: tối đa 15 s một lần', () => {
    expect(LIVE_VALUE_GAP_MS).toBe(15000)
    expect(liveDelay('value', 0)).toBe(15000)
    expect(liveDelay('value', 10000)).toBe(5000)
    expect(liveDelay('value', 20000)).toBe(0)
  })
  it('cảnh báo: tối đa 2 s – không chờ khoảng 15 s của số mới', () => {
    expect(liveDelay('alarm', 0)).toBe(LIVE_ALARM_GAP_MS)
    expect(liveDelay('alarm', 1500)).toBe(500)
    expect(liveDelay('alarm', 0, 1000)).toBe(1000)   // trang tự đặt khoảng ngắn hơn thì theo trang
  })
})
