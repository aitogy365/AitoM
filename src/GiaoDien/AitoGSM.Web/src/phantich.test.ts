// GD-v3 3.3 (hồ sơ v3 trang 32–34): 4 thẻ kết quả + kết luận đề xuất. Bộ mẫu dựng theo con số của hồ sơ (minh họa – không phải số liệu hiện trường):
// Theil–Sen −0,02 kPa/ngày, Mann–Kendall p = 0,26 → «không có xu thế đơn điệu»; khoảng mất 1 lần · 1 giờ lúc 16/12 02:00; 1 nghi vấn 396,7 kPa lúc 16/12 04:00 (k = 3); không kẹt số.
import { describe, expect, it } from 'vitest'
import type { AnalysisRunData, AnomalyCaseItem } from './api'
import { deXuat, gioNgan, ketLuan, nhanKhoang, soDoc, theGai, theKet, theMat, theXuThe, tomTat, PHAN_LOAI } from './phantich'

const TZ = 'Asia/Ho_Chi_Minh'
const c = (kind: string, onsetAt: string, magnitude: number | null, endAt: string | null = null): AnomalyCaseItem => ({ caseId: kind + onsetAt, runId: 'r', measurementId: 'm', kind, onsetAt, endAt,
  magnitude, method: '', confidence: 'LOW', classification: 'CAN_XAC_MINH', reviewReason: null, reviewedAt: null })
const run = (over: Partial<AnalysisRunData['result']> = {}, cases: AnomalyCaseItem[] = []): AnalysisRunData => ({
  runId: 'r', measurementId: 'm', measurementCode: 'PZ-B3', from: '', to: '', dataCutoff: '', methodVersion: 'ANA-R01-1.0.0', status: 'COMPLETED', createdAt: '', inputFingerprint: '',
  result: { source: 'ENGINEERING', unit: 'kPa', truncated: false, expectedSeconds: 3600, pointCount: 718, includedCount: 717, completeness: 0.99, expectedCount: 720, qualityCounts: {}, flagCounts: {},
    segments: [{ segmentId: 's', startUtc: '', endUtc: '', count: 718, included: 717, excluded: 1,
      stats: { n: 717, median: 355, mad: 2, q1: 352, q3: 358, iqr: 6, min: 349.3, max: 362.8 },
      trend: { slopePerDay: -0.02, unit: 'kPa/ngày', pairs: 1000, spanDays: 30, exceedsRepeatability: null, label: null },
      mannKendall: { status: 'EVALUATED', s: -10, z: -1.13, pValue: 0.26, reason: '' } }],
    gaps: [{ from: '2026-12-15T19:00:00Z', to: '2026-12-15T21:00:00Z', missing: 1 }], caseCount: 2, note: '', ...over },
  cases: cases.length ? cases : [c('OUTLIER', '2026-12-15T21:00:00Z', 396.7), c('GAP', '2026-12-15T19:00:00Z', 1)],
})

describe('4 thẻ kết quả', () => {
  const k = tomTat(run(), 3, true)
  it('xu thế Theil–Sen + Mann–Kendall p', () => {
    expect(theXuThe(k.xuThe).giaTri).toBe('−0,02 kPa/ngày')
    expect(theXuThe(k.xuThe).moTa).toContain('Không có xu thế đơn điệu (Mann–Kendall, p = 0,26)')
  })
  it('khoảng mất dữ liệu «1 lần · 1 giờ» + thời điểm + không nội suy, không tạo số 0', () => {
    expect(theMat(k.mat, TZ)).toEqual({ giaTri: '1 lần · 1 giờ', moTa: '16/12 02:00 – không nội suy, không tạo số 0.' })
  })
  it('gai: thời điểm + giá trị + Hampel k + chờ kỹ sư', () => {
    expect(theGai(k.gai, k.unit, TZ)).toEqual({ giaTri: '1 nghi vấn', moTa: '16/12 04:00: 396,7 kPa (Hampel, k = 3). Chờ kỹ sư xem xét.' })
  })
  it('kẹt số: Không', () => expect(theKet(k.ket, k.unit, TZ)).toEqual({ giaTri: 'Không', moTa: 'Không có chuỗi giá trị lặp lại bất thường.' }))
  it('kẹt số tắt → —', () => expect(theKet(tomTat(run(), 3, false).ket, 'kPa', TZ).giaTri).toBe('—'))
  it('kẹt số có chuỗi', () => expect(theKet(tomTat(run({}, [c('STUCK', '2026-12-15T21:00:00Z', 350, '2026-12-16T09:00:00Z')]), 3, true).ket, 'kPa', TZ).giaTri).toBe('1 chuỗi'))
  it('xu thế có ý nghĩa (p < 0,05) → tăng đơn điệu', () => {
    const r = run(); const s = r.result.segments[0]
    s.trend = { slopePerDay: 0.23, unit: 'kPa/ngày', pairs: 10, spanDays: 30, exceedsRepeatability: null, label: null }; s.mannKendall = { status: 'EVALUATED', s: 1, z: 3, pValue: 0.001, reason: '' }
    expect(tomTat(r, 3, true).xuThe?.loai).toBe('TANG')
  })
  it('không có số đo → thẻ xu thế «—»', () => {
    const k0 = tomTat(run({ segments: [], gaps: [] }, [c('X', '2026-12-15T21:00:00Z', null)]), 3, true)
    expect(theXuThe(k0.xuThe).giaTri).toBe('—'); expect(theMat(k0.mat, TZ).giaTri).toBe('Không')
  })
})

describe('kết luận đề xuất (chưa duyệt)', () => {
  const k = tomTat(run(), 3, true)
  it('câu bằng lời đủ xu thế, khoảng giá trị, mất dữ liệu, nghi vấn, phân loại đề xuất', () => {
    const t = ketLuan(k, 'PZ-B3', '30 ngày', TZ)
    expect(t).toContain('PZ-B3 không có xu thế tăng/giảm đơn điệu trong 30 ngày (Theil–Sen −0,02 kPa/ngày; Mann–Kendall p = 0,26)')
    expect(t).toContain('349,3–362,8 kPa')
    expect(t).toContain('Mất dữ liệu 1 lần, tổng 1 giờ – không nội suy.')
    expect(t).toContain('lần đầu 16/12 04:00')
    expect(t).toMatch(/Phân loại đề xuất: Cần xác minh\.$/)
  })
  it('hệ thống chỉ đề xuất – không bao giờ tự đề xuất «Ứng xử thật» / «Lỗi thiết bị»', () => {
    expect(deXuat(k)).toBe('CAN_XAC_MINH')
    expect(deXuat(tomTat(run({ gaps: [] }, [c('X', '2026-12-15T21:00:00Z', null)]), 3, true))).toBe('DAO_DONG_BINH_THUONG')
  })
  it('4 loại theo đúng thứ tự nút', () => expect(PHAN_LOAI).toEqual(['LOI_THIET_BI', 'DAO_DONG_BINH_THUONG', 'CAN_XAC_MINH', 'UNG_XU_THAT']))
})

describe('định dạng', () => {
  it('giờ ngắn theo múi giờ dự án', () => expect(gioNgan('2026-12-15T19:00:00Z', TZ)).toBe('16/12 02:00'))
  it('nhãn khoảng', () => {
    const to = new Date('2026-12-16T00:00:00Z')
    expect(nhanKhoang(new Date(to.getTime() - 30 * 86400000), to, TZ)).toBe('30 ngày')
    expect(nhanKhoang(new Date(to.getTime() - 86400000), to, TZ)).toBe('24 giờ')
    expect(nhanKhoang(new Date(to.getTime() - 7 * 86400000), to, TZ)).toBe('7 ngày')
    expect(nhanKhoang(new Date(to.getTime() - 3600000), to, TZ)).toBe('1 giờ')
    expect(nhanKhoang(new Date(to.getTime() - 365 * 86400000), to, TZ)).toBe('1 năm')
  })
  it('độ dốc giữ chữ số có nghĩa', () => {
    expect(soDoc(-0.02, 'kPa')).toBe('−0,02'); expect(soDoc(0.23, 'kPa')).toBe('+0,2'); expect(soDoc(0, 'kPa')).toBe('0,0'); expect(soDoc(-0.00001, 'kPa')).toBe('−0,0000')
  })
})
