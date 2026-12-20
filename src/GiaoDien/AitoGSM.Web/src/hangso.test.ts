// WEB-11 (AITOGY-GSM-WEB-R01) – lỗi T03: γw thống nhất một hằng số cho mọi mô-đun Dam Safe phía giao diện (đẩy nổi, đường đo áp trên Đồ họa).
import { describe, expect, it } from 'vitest'
import { GAMMA_W } from './hangso'
import { apLuc, GAMMA_W as GW_DAY_NOI } from './daynoi'
import { headOf } from './dohoa'

const RAW = import.meta.glob(['./daynoi.ts', './dohoa.ts', './pages/dohoa/DhThuocTinh.tsx'], { query: '?raw', import: 'default', eager: true }) as Record<string, string>

describe('WEB-11 – hằng số γw dùng chung', () => {
  it('giá trị theo W-QĐ-03 = 9,81 kN/m³; đẩy nổi dùng đúng hằng số chung', () => {
    expect(GAMMA_W).toBe(9.81)
    expect(GW_DAY_NOI).toBe(GAMMA_W)
  })
  it('hai mô-đun từng lệch nhau (Đồ họa: áp lực → mực nước; Đẩy nổi: mực nước → áp lực) khứ hồi cùng kết quả', () => {
    const kpa = 196.2, caoDo = 100
    const muc = headOf({ value: kpa, unit: 'kPa' }, caoDo)!
    expect(muc - caoDo).toBeCloseTo(20, 9) // 196,2 / 9,81 = 20 m (với 9,80665 ra 20,0068 m)
    expect(apLuc(muc, caoDo)).toBeCloseTo(kpa, 9)
  })
  it('không còn số γw gõ cứng (9.81 / 9.80665) trong các mô-đun này', () => {
    expect(Object.keys(RAW).length).toBe(3)
    for (const [f, src] of Object.entries(RAW)) expect(src, f).not.toMatch(/(?<![\w.])(9\.81|9\.80665)(?!\w)/)
  })
})
