import { describe, expect, it } from 'vitest'
import { chiaNhom, CONG_THUC, dongGioiHan, khopThe, LUU_Y, MO_TA, NHOM_THE, soNghin, TEP_KIEM, tongCa } from './toolsdanhmuc'

// 13 thẻ hiện trên danh mục (CARDS của Tools.tsx sau khi gộp)
const CARDS = ['ds-hst', 'ds-seepage', 'ds-stability', 'ds-thermal', 'ds-fem', 'level-fixed', 'level-free', 'plan-fixed', 'plan-free', 'settlement', 'tank-653', 'geoconvert', 'fc-structure']

describe('GD-v3 6.1 – danh mục Tools theo hồ sơ v3 trang 51–53', () => {
  it('3 nhóm có tiêu đề, đúng thứ tự mockup', () => {
    expect(NHOM_THE.map(g => g.ten.vi)).toEqual(['Đập – hồ chứa', 'Trắc địa', 'Địa kỹ thuật · Kết cấu · Bồn chứa'])
    const g = chiaNhom(CARDS)
    expect(g[0].ids).toEqual(['ds-hst', 'ds-seepage', 'ds-stability', 'ds-thermal', 'ds-fem'])
    expect(g[1].ids).toEqual(['level-fixed', 'level-free', 'plan-fixed', 'plan-free', 'geoconvert'])
    expect(g[2].ids).toEqual(['settlement', 'fc-structure', 'tank-653'])
  })
  it('mỗi thẻ đúng một nhóm, không mất thẻ; thẻ lạ vào nhóm cuối', () => {
    const all = chiaNhom(CARDS).flatMap(g => g.ids)
    expect(all.sort()).toEqual([...CARDS].sort())
    expect(chiaNhom([...CARDS, 'the-moi'])[2].ids).toContain('the-moi')
  })
  it('mọi thẻ có chip công thức, mô tả ngắn vi/en và tóm tắt bộ kiểm thử', () => {
    for (const id of CARDS) {
      expect(CONG_THUC[id], id).toBeTruthy()
      expect(MO_TA[id]?.vi, id).toBeTruthy(); expect(MO_TA[id]?.en, id).toBeTruthy()
      expect(TEP_KIEM[id], id).toBeDefined()
      expect(tongCa(id), id).toBeGreaterThan(0)
    }
    expect(CONG_THUC['ds-stability']).toBe('FS = R/T'); expect(CONG_THUC['tank-653']).toBe('API 653')
  })
  it('lưu ý T01 (Ổn định) · T02 (FEM) · T03 (Thấm) nằm đúng thẻ, đúng nội dung hồ sơ', () => {
    expect(LUU_Y['ds-stability'].ma).toBe('T01'); expect(LUU_Y['ds-stability'].vi).toContain('hợp lực ra ngoài đáy móng')
    expect(LUU_Y['ds-fem'].ma).toBe('T02'); expect(LUU_Y['ds-fem'].vi).toContain('vòm 3D sai số rời rạc ~3 %')
    expect(LUU_Y['ds-seepage'].ma).toBe('T03'); expect(LUU_Y['ds-seepage'].vi).toContain('9,81 và 9,80665')
    expect(Object.keys(LUU_Y).sort()).toEqual(['ds-fem', 'ds-seepage', 'ds-stability'])
  })
  it('tìm theo tên (không dấu) và theo công thức', () => {
    expect(khopThe('binh sai', 'level-fixed', 'Bình sai lưới độ cao', 'vi')).toBe(true)
    expect(khopThe('FS', 'ds-stability', 'Ổn định đập trọng lực', 'vi')).toBe(true)
    expect(khopThe('fs=r/t', 'ds-stability', 'Ổn định đập trọng lực', 'vi')).toBe(true)
    expect(khopThe('api 653', 'tank-653', 'Bồn chứa API 653', 'vi')).toBe(true)
    expect(khopThe('asaoka', 'settlement', 'Dự báo lún cố kết', 'vi')).toBe(true)
    expect(khopThe('FS', 'level-fixed', 'Bình sai lưới độ cao', 'vi')).toBe(false)
    expect(khopThe('', 'level-fixed', 'x', 'vi')).toBe(true)
  })
  it('dòng giới hạn lấy từ giới hạn thật của bậc (không gõ cứng)', () => {
    expect(soNghin(20000)).toBe('20 000')
    expect(dongGioiHan({ hstRows: 20000, perHour: 1000 }, 'vi')).toBe('Miễn phí · tối đa 20 000 dòng · 1 000 lượt/giờ')
    expect(dongGioiHan({ hstRows: 500, perHour: 30 }, 'vi')).toBe('Miễn phí · tối đa 500 dòng · 30 lượt/giờ')
    expect(dongGioiHan({ hstRows: 5000, perHour: 200 }, 'en')).toBe('Free · up to 5 000 rows · 200 runs/hour')
    expect(dongGioiHan(null, 'vi')).toBe('Miễn phí')
  })
})
