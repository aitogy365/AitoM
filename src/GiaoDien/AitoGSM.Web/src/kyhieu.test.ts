// Thư viện ký hiệu cảm biến theo TCVN 8215:2009 – Phụ lục B (chủ dự án 19/12/2026: «tạo 1 thư viện ký hiệu theo mẫu cho các cảm biến»).
import { describe, expect, it } from 'vitest'
import { TCVN8215_SYMBOLS } from './kyhieu-tcvn8215'
import { kyHieuCho, kyHieuTheoMa } from './kyhieu'

describe('Bộ ký hiệu TCVN 8215:2009 Phụ lục B', () => {
  it('đủ 16 ký hiệu, đúng mã và thứ tự tiêu chuẩn', () => expect(TCVN8215_SYMBOLS.map(s => s.code)).toEqual(
    ['M.M', 'M.S', 'M.N', 'Hn', 'Kh', 'BH', 'AKT', 'AKĐ', 'AKRO', 'AKCT', 'NKB', 'AKB1', 'AKB2', 'AKB3', 'AKĐO', 'AKR']))
  it('mỗi ký hiệu có đủ 3 hình chiếu (mặt đứng, mặt bằng, mặt cạnh), nét nằm trong khung 48 × 48', () => {
    for (const s of TCVN8215_SYMBOLS) for (const v of [s.elev, s.plan, s.side]) {
      expect(v.d.length + v.fill.length).toBeGreaterThan(10)
      const nums = (v.d + v.fill).match(/-?\d+(\.\d+)?/g)!.map(Number)
      expect(Math.min(...nums)).toBeGreaterThanOrEqual(0); expect(Math.max(...nums)).toBeLessThanOrEqual(48)
    }
  })
  it('tên tiếng Việt đúng tiêu chuẩn', () => expect(kyHieuTheoMa('AKRO')!.vi).toBe('Áp kế đo áp lực kẽ rỗng'))
})

describe('kyHieuCho – gán ký hiệu theo loại cảm biến / đại lượng', () => {
  it.each([
    [{ quantityTerm: 'PORE_WATER_PRESSURE' }, 'AKRO'], [{ pointType: 'VW_PIEZOMETER' }, 'AKRO'],
    [{ quantityTerm: 'UPLIFT_PRESSURE' }, 'AKT'], [{ quantityTerm: 'FOUNDATION_SEEPAGE' }, 'AKT'],
    [{ quantityTerm: 'PHREATIC_LINE' }, 'BH'], [{ quantityTerm: 'JOINT_DISPLACEMENT' }, 'Kh'], [{ pointType: 'VW_CRACKMETER' }, 'Kh'],
    [{ quantityTerm: 'EARTH_PRESSURE' }, 'AKĐ'], [{ quantityTerm: 'REINFORCEMENT_STRESS' }, 'AKCT'], [{ pointType: 'VW_REBAR' }, 'AKCT'],
    [{ quantityTerm: 'CONCRETE_TEMPERATURE' }, 'NKB'], [{ quantityTerm: 'CONCRETE_STRESS' }, 'AKB1'], [{ pointType: 'VW_CONCRETE_STRAIN' }, 'AKB1'],
    [{ quantityTerm: 'HYDRODYNAMIC_PRESSURE' }, 'AKĐO'], [{ quantityTerm: 'SETTLEMENT' }, 'M.S'], [{ quantityTerm: 'DAM_DISPLACEMENT' }, 'M.N'],
    [{ quantityTerm: 'GNSS' }, 'M.N'], [{ quantityTerm: 'DEFLECTION' }, 'Hn'],
  ] as const)('%o → %s', (x, code) => expect(kyHieuCho(x)?.code).toBe(code))
  it('đại lượng ưu tiên hơn loại thiết bị (cùng piezometer dây rung đo áp lực đẩy nổi → AKT)', () =>
    expect(kyHieuCho({ pointType: 'VW_PIEZOMETER', quantityTerm: 'UPLIFT_PRESSURE' })?.code).toBe('AKT'))
  it('không có trong tiêu chuẩn (mưa, mực nước hồ…) → null – vẽ chấm tròn mặc định', () => {
    expect(kyHieuCho({ quantityTerm: 'RAINFALL' })).toBeNull()
    expect(kyHieuCho({})).toBeNull()
  })
})
