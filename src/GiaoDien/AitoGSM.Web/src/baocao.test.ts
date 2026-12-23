// GD-v3 3.3 (hồ sơ v3 trang 34): ngăn «Lập báo cáo» – kỳ mặc định tháng trước đủ tháng (01/11–30/11 khi hôm nay 20/12), 5 mục → mục máy chủ,
// Phụ lục số liệu gốc mặc định tắt, trình tự ký Lập › Kiểm tra › Phê duyệt.
import { describe, expect, it } from 'vitest'
import { bayNgay, buocKy, CACH_IN, khoangMacDinh, kyBaoCao, loiKhoang, loiSoDongIn, mucMacDinh, mucMayChu, ngayTheoMui, quyTruoc, thangTruoc, yeuCau, MAU_QUY, MAU_SU_KIEN, MAU_THANG } from './baocao'

const d = (y: number, m: number, day: number) => new Date(y, m - 1, day, 10, 0)

describe('kỳ mặc định', () => {
  it('tháng trước đủ tháng: 20/12/2026 → 01/11–30/11 (khớp hồ sơ)', () => expect(thangTruoc(d(2026, 12, 20))).toEqual({ from: '2026-11-01', to: '2026-11-30' }))
  it('tháng 1 → tháng 12 năm trước', () => expect(thangTruoc(d(2027, 1, 5))).toEqual({ from: '2026-12-01', to: '2026-12-31' }))
  it('tháng 3 → tháng 2 (năm nhuận 2028 có 29 ngày)', () => expect(thangTruoc(d(2028, 3, 1))).toEqual({ from: '2028-02-01', to: '2028-02-29' }))
  it('quý trước đủ quý', () => {
    expect(quyTruoc(d(2026, 12, 20))).toEqual({ from: '2026-07-01', to: '2026-09-30' })
    expect(quyTruoc(d(2026, 2, 15))).toEqual({ from: '2025-10-01', to: '2025-12-31' })
  })
  it('sự kiện: 7 ngày gần nhất', () => expect(bayNgay(d(2026, 12, 20))).toEqual({ from: '2026-12-14', to: '2026-12-20' }))
  it('theo mẫu', () => {
    expect(khoangMacDinh(MAU_THANG, d(2026, 12, 20)).from).toBe('2026-11-01')
    expect(khoangMacDinh(MAU_QUY, d(2026, 12, 20)).from).toBe('2026-07-01')
    expect(khoangMacDinh(MAU_SU_KIEN, d(2026, 12, 20)).to).toBe('2026-12-20')
  })
  it('ngày theo múi giờ dự án (17:30 UTC = 00:30 hôm sau ở UTC+7)', () => expect(ngayTheoMui('2026-11-30T17:30:00Z', 'Asia/Ho_Chi_Minh')).toBe('2026-12-01'))
})

describe('kỳ gửi máy chủ', () => {
  it('đủ tháng → MONTH', () => expect(kyBaoCao('2026-11-01', '2026-11-30')).toEqual({ periodType: 'MONTH', anchor: '2026-11-01', to: null }))
  it('đủ quý → QUARTER', () => expect(kyBaoCao('2026-07-01', '2026-09-30')).toEqual({ periodType: 'QUARTER', anchor: '2026-07-01', to: null }))
  it('ba tháng không trùng quý → CUSTOM', () => expect(kyBaoCao('2026-08-01', '2026-10-31').periodType).toBe('CUSTOM'))
  it('khoảng bất kỳ → CUSTOM (Đến bao gồm)', () => expect(kyBaoCao('2026-12-14', '2026-12-20')).toEqual({ periodType: 'CUSTOM', anchor: '2026-12-14', to: '2026-12-20' }))
  it('Từ sau Đến → lỗi', () => { expect(loiKhoang('2026-12-20', '2026-12-01')).not.toBeNull(); expect(loiKhoang('2026-12-01', '2026-12-20')).toBeNull() })
})

describe('5 mục nội dung', () => {
  it('mặc định 4 mục, Phụ lục số liệu gốc tắt', () => expect(mucMacDinh()).toEqual(['TOM_TAT', 'BANG', 'BIEU_DO', 'SU_KIEN']))
  it('ánh xạ sang mục máy chủ theo thứ tự hồ sơ, luôn có Thông tin chung', () => {
    expect(mucMayChu(mucMacDinh())).toEqual(['THONG_TIN_CHUNG', 'NHAN_XET', 'TONG_HOP', 'BIEU_DO', 'CANH_BAO'])
    expect(mucMayChu(['PHU_LUC'])).toEqual(['THONG_TIN_CHUNG', 'SO_LIEU_CHI_TIET', 'PHU_LUC'])
  })
  it('yêu cầu đầy đủ', () => expect(yeuCau({ mau: MAU_THANG, from: '2026-11-01', to: '2026-11-30', muc: ['BANG'], lang: 'BI', pointIds: [] })).toEqual({
    template: MAU_THANG, periodType: 'MONTH', anchor: '2026-11-01', to: null, pointIds: null, sections: ['THONG_TIN_CHUNG', 'TONG_HOP'], level: 'STANDARD',
    comparePrevious: false, cutoff: null, language: 'BI', detailRows: null, detailMode: null }))
  // TR-06: người lập tự chọn số dòng in + cách in mục «Phụ lục số liệu gốc»
  it('số dòng in và cách in do người lập chọn', () => {
    const r = yeuCau({ mau: MAU_THANG, from: '2026-11-01', to: '2026-11-30', muc: ['PHU_LUC'], lang: 'VI', pointIds: null, inChiTiet: { rows: 250, mode: 'TRAI_DEU' } })
    expect([r.detailRows, r.detailMode]).toEqual([250, 'TRAI_DEU'])
    expect(yeuCau({ mau: MAU_THANG, from: '2026-11-01', to: '2026-11-30', muc: ['PHU_LUC'], lang: 'VI', pointIds: null, inChiTiet: { rows: 9, mode: 'TAT_CA' } }).detailRows).toBeNull()
    expect(loiSoDongIn('0')).not.toBeNull(); expect(loiSoDongIn('abc')).not.toBeNull(); expect(loiSoDongIn('1')).toBeNull(); expect(loiSoDongIn('500000')).toBeNull()
    expect(CACH_IN.map(([v]) => v)).toEqual(['DAU_KY', 'CUOI_KY', 'TRAI_DEU', 'TB_NGAY', 'TAT_CA'])
  })
})

describe('trình tự ký Lập › Kiểm tra › Phê duyệt', () => {
  it('bước theo trạng thái', () => expect(['DRAFT', 'PENDING', 'CHECKED', 'APPROVED', 'REJECTED', undefined].map(buocKy)).toEqual([0, 1, 2, 3, 0, 0]))
})
