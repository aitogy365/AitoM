import { describe, expect, it } from 'vitest'
import { chiaNhom, CONG_THUC, dongGioiHan, khopThe, MO_TA, NGAY_KIEM, NHOM_THE, soNghin, TEP_KIEM, tongCa } from './toolsdanhmuc'

// Mã nguồn giao diện Tools công khai đọc qua Vite (?raw)
const RAW = import.meta.glob(['./Tools.tsx', './DsTools.tsx', './toolsdanhmuc.ts', '../ModuleArt.tsx'], { query: '?raw', import: 'default', eager: true }) as Record<string, string>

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
  it('WEB-09: không còn ghi chú nội bộ «Lưu ý T01/T02/T03» trên giao diện Tools công khai – chỉ giữ nhãn «Đã kiểm số học 16/12/2026»', () => {
    expect(Object.keys(RAW).length).toBe(4)
    for (const [f, src] of Object.entries(RAW)) {
      expect(src, f).not.toMatch(/Lưu ý T0[123]|Note T0[123]|LUU_Y/)
      expect(src, f).not.toContain('hợp lực ra ngoài đáy móng vẫn báo')
      expect(src, f).not.toContain('9,81 và 9,80665')
      expect(src, f).not.toContain('sai số rời rạc ~3 %')
    }
    expect(NGAY_KIEM).toBe('16/12/2026')
  })
  it('WEB-10: đã sửa T01 → gỡ dòng cảnh báo trung tính của Ổn định đập trọng lực (cùng PR)', () => {
    for (const [f, src] of Object.entries(RAW)) {
      expect(src, f).not.toContain('Phiên bản đang hoàn thiện kiểm tra trường hợp hợp lực ngoài đáy móng')
      expect(src, f).not.toContain('CANH_BAO_TAM')
    }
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
    // TR-02: 0 = không giới hạn số dòng (bỏ trần số liệu theo bậc 23/12/2026)
    expect(dongGioiHan({ hstRows: 0, perHour: 120 }, 'vi')).toBe('Miễn phí · không giới hạn số dòng · 120 lượt/giờ')
    // TR-07: khách chưa đăng nhập – tối đa 2 phút mỗi lần tính; khách có tài khoản (0) – không ghi
    expect(dongGioiHan({ hstRows: 0, perHour: 120, maxSeconds: 120 }, 'vi')).toBe('Miễn phí · không giới hạn số dòng · 120 lượt/giờ · tối đa 2 phút/lần tính')
    expect(dongGioiHan({ hstRows: 0, perHour: 600, maxSeconds: 120 }, 'en')).toBe('Free · no row limit · 600 runs/hour · up to 2 min per run')
    expect(dongGioiHan({ hstRows: 0, perHour: 3000 }, 'en')).toBe('Free · no row limit · 3 000 runs/hour')
  })
})
