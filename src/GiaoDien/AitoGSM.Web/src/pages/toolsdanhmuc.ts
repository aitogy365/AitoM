// GD-v3 6.1 – Danh mục Tools (hồ sơ giao diện v3, trang 51–53). WEB-09: bỏ ghi chú nội bộ trên thẻ.
// Logic thuần (không React): 3 nhóm theo lĩnh vực đúng thứ tự mockup, chip công thức, mô tả ngắn, tóm tắt bộ kiểm thử, lọc theo tên / công thức,
// dòng giới hạn «Miễn phí · tối đa … dòng · … lượt/giờ» lấy từ giới hạn thật máy chủ trả về (/api/v1/tools/catalog → ToolLimits).
import { boDau } from '../timnhanh'

type Song = { vi: string; en: string }

export type NhomThe = 'dam' | 'geo' | 'other'
/** Nhóm thẻ và thứ tự thẻ trong nhóm – đúng ảnh v3-51. */
export const NHOM_THE: readonly { key: NhomThe; ten: Song; ids: readonly string[] }[] = [
  { key: 'dam', ten: { vi: 'Đập – hồ chứa', en: 'Dams – reservoirs' }, ids: ['ds-hst', 'ds-seepage', 'ds-stability', 'ds-thermal', 'ds-fem'] },
  { key: 'geo', ten: { vi: 'Trắc địa', en: 'Surveying' }, ids: ['level-fixed', 'level-free', 'plan-fixed', 'plan-free', 'geoconvert'] },
  { key: 'other', ten: { vi: 'Địa kỹ thuật · Kết cấu · Bồn chứa', en: 'Geotechnics · Structures · Tanks' }, ids: ['settlement', 'fc-structure', 'tank-653'] },
]

/** Chip công thức nền đen trên thẻ (cũng là khóa tìm kiếm). */
export const CONG_THUC: Record<string, string> = {
  'ds-hst': 'δ = f(H,S,θ)', 'ds-seepage': 'h = z + u/γw', 'ds-stability': 'FS = R/T', 'ds-thermal': 'w = a + b·T', 'ds-fem': '[K]{u} = {F}',
  'level-fixed': 'Δh = a − b', 'level-free': 'Σ δH = 0', 'plan-fixed': 'β · S · α', 'plan-free': 'Δs ≤ ε', geoconvert: 'φ,λ → X,Y',
  settlement: 'Sₙ = β₀ + β₁Sₙ₋₁', 'fc-structure': 's = a + bx + cy', 'tank-653': 'API 653',
}

/** Mô tả ngắn dưới tên thẻ (ảnh v3-51). */
export const MO_TA: Record<string, Song> = {
  'ds-hst': { vi: 'Tách thủy tĩnh – mùa – thời gian', en: 'Hydrostatic – seasonal – time separation' },
  'ds-seepage': { vi: 'Đẩy nổi thiết kế / thực đo, hàng thoát nước', en: 'Design / measured uplift, drain line' },
  'ds-stability': { vi: 'Trượt, lật, nứt đáy, động đất giả tĩnh', en: 'Sliding, overturning, base cracking, pseudo-static seismic' },
  'ds-thermal': { vi: 'Tách nhiệt – cơ, ứng suất bê tông', en: 'Thermal – mechanical split, concrete stress' },
  'ds-fem': { vi: 'Trường nhiệt, ứng suất, chuyển vị', en: 'Temperature field, stress, displacement' },
  'level-fixed': { vi: 'Phụ thuộc – theo trạm hoặc chiều dài', en: 'Dependent – by stations or length' },
  'level-free': { vi: 'Đánh giá ổn định mốc chuẩn', en: 'Benchmark stability assessment' },
  'plan-fixed': { vi: 'Góc, cạnh, phương vị; phép chiếu VN-2000', en: 'Angles, distances, azimuths; VN-2000 projection' },
  'plan-free': { vi: 'Ổn định mốc theo Ds', en: 'Benchmark stability by Ds' },
  geoconvert: { vi: 'VN-2000, UTM, WGS84 – trùng PROJ', en: 'VN-2000, UTM, WGS84 – matches PROJ' },
  settlement: { vi: 'Asaoka, Hyperbol, Terzaghi', en: 'Asaoka, hyperbolic, Terzaghi' },
  'fc-structure': { vi: 'Mặt phẳng lún, nghiêng, lún lệch', en: 'Settlement plane, tilt, differential settlement' },
  'tank-653': { vi: 'Lún thành, độ nghiêng, lồi lõm', en: 'Shell settlement, tilt, bulges' },
}

/**
 * WEB-09 (AITOGY-GSM-WEB-R01): ghi chú nội bộ T01/T02/T03 của phụ lục kiểm tra đã chuyển khỏi giao diện công khai sang
 * tai-lieu/website/GHI-CHU-NOI-BO-TOOLS-T01-T03.md. Trang công khai chỉ giữ nhãn «Đã kiểm số học 16/12/2026».
 * WEB-10: đã sửa T01 (hợp lực ngoài đáy móng → KHÔNG HỢP LỆ) → gỡ dòng cảnh báo tạm của Ổn định đập trọng lực.
 */

/** Ngày kiểm tra số học in trên nhãn thẻ. */
export const NGAY_KIEM = '16/12/2026'
/**
 * Tóm tắt phụ lục kiểm tra số học. Kho mã chưa có tệp phụ lục → hiện hộp tóm tắt tĩnh:
 * – tổng: theo hồ sơ giao diện v3 (20/12/2026) trang 53, mục «6.1 – từng con số»: «13 công cụ · 111/111 – Phụ lục kiểm tra số học 16/12 – Khớp»;
 * – từng thẻ: các tệp kiểm thử đơn vị tự động trong kho (kiem-thu/AitoGSM.UnitTests), số phương thức [Fact]/[Theory] đếm ngày 20/12/2026.
 */
export const KIEM_TRA_TONG = { congCu: 13, dat: 111, tong: 111 }
export const NGUON_TONG: Song = {
  vi: 'Hồ sơ giao diện v3 (20/12/2026), trang 53 – Phụ lục kiểm tra số học 16/12/2026',
  en: 'UI dossier v3 (20/12/2026), page 53 – arithmetic check appendix 16/12/2026',
}
export const NGUON_TEP: Song = {
  vi: 'Kiểm thử đơn vị tự động trong kho mã (kiem-thu/AitoGSM.UnitTests), số phương thức đếm ngày 20/12/2026; chạy lại ở mỗi lần CI',
  en: 'Automated unit tests in the repository (kiem-thu/AitoGSM.UnitTests), methods counted on 20/12/2026; re-run on every CI build',
}
export type TepKiem = { tep: string; ca: number; chung?: boolean }
export const TEP_KIEM: Record<string, readonly TepKiem[]> = {
  'ds-hst': [{ tep: 'DamSafe/DamHstEvidenceTests.cs', ca: 11 }, { tep: 'DamSafe/HstOneCoreTests.cs', ca: 1 }, { tep: 'DamSafe/ResidualBandTests.cs', ca: 3 }],
  'ds-seepage': [{ tep: 'DamSafe/SeepageStabilityTests.cs', ca: 18, chung: true }],
  'ds-stability': [{ tep: 'DamSafe/SeepageStabilityTests.cs', ca: 18, chung: true }],
  'ds-thermal': [{ tep: 'Setup/GiaLapMauTests.cs (Khe_JM4_MoDan_JM1_DaoDongNhiet)', ca: 1 }],
  'ds-fem': [{ tep: 'DamSafe/FemTests.cs', ca: 9 }],
  'level-fixed': [{ tep: 'Tools/LevelNetHhmapsTests.cs', ca: 3, chung: true }, { tep: 'Tools/LevelNetLargeTests.cs', ca: 3, chung: true }, { tep: 'Tools/ToolsMathTests.cs', ca: 11, chung: true }, { tep: 'Tools/LevelDiagramTests.cs', ca: 18 }],
  'level-free': [{ tep: 'Tools/LevelNetHhmapsTests.cs', ca: 3, chung: true }, { tep: 'Tools/LevelNetLargeTests.cs', ca: 3, chung: true }, { tep: 'Tools/ToolsMathTests.cs', ca: 11, chung: true }],
  'plan-fixed': [{ tep: 'Tools/PlanNetHhmapsTests.cs', ca: 10, chung: true }, { tep: 'Tools/PlanNetChuanTests.cs', ca: 3 }, { tep: 'Tools/PlanNetJsonTests.cs', ca: 2 }],
  'plan-free': [{ tep: 'Tools/PlanNetHhmapsTests.cs', ca: 10, chung: true }],
  geoconvert: [{ tep: 'GeoConvert/GeodesyTests.cs', ca: 13 }, { tep: 'GeoConvert/CadTransformTests.cs', ca: 7 }, { tep: 'GeoConvert/GcProcessorTests.cs', ca: 9 },
    { tep: 'GeoConvert/DrawingGeorefTests.cs', ca: 3 }, { tep: 'GeoConvert/DrawingConverterTests.cs', ca: 2 }],
  settlement: [{ tep: 'Forecast/AsaokaR02Tests.cs', ca: 21 }, { tep: 'Tools/SettlementAsaokaR02Tests.cs', ca: 4 }, { tep: 'Tools/SettlementNoMeanTests.cs', ca: 1 }, { tep: 'Tools/SettlementReportTests.cs', ca: 2 }],
  'fc-structure': [{ tep: 'Forecast/ModelsTests.cs', ca: 9, chung: true }, { tep: 'Tools/PlaneReportTests.cs', ca: 1 }],
  'tank-653': [{ tep: 'Tools/Tank653Tests.cs', ca: 7 }, { tep: 'Tools/TankTiltTests.cs', ca: 8 }, { tep: 'Tools/TankReportTests.cs', ca: 2 }],
}
export const tongCa = (id: string) => (TEP_KIEM[id] ?? []).reduce((s, x) => s + x.ca, 0)

/** Thẻ hiển thị được chia nhóm; thẻ không thuộc nhóm nào (nếu có) vào nhóm cuối để không bị mất. */
export function chiaNhom(cards: readonly string[]): { key: NhomThe; ten: Song; ids: string[] }[] {
  const have = new Set(cards); const used = new Set<string>()
  const out = NHOM_THE.map(g => ({ key: g.key, ten: g.ten, ids: g.ids.filter(x => have.has(x) && !used.has(x) && (used.add(x), true)) }))
  const rest = cards.filter(x => !used.has(x)); if (rest.length) out[out.length - 1].ids.push(...rest)
  return out
}

/** Lọc thẻ theo tên / công thức / mô tả (không dấu, không phân biệt hoa thường; công thức so khớp cả khi bỏ khoảng trắng). */
export function khopThe(q: string, id: string, ten: string, lang: 'vi' | 'en'): boolean {
  const k = boDau(q); if (!k) return true
  const f = CONG_THUC[id] ?? ''
  const hay = boDau(`${ten} ${f} ${MO_TA[id]?.[lang] ?? ''} ${MO_TA[id]?.vi ?? ''}`)
  if (hay.includes(k)) return true
  const nos = (s: string) => boDau(s).replace(/\s+/g, '')
  return nos(f).includes(k.replace(/\s+/g, ''))
}

/** Số nhóm nghìn kiểu hồ sơ («20 000»): khoảng trắng hẹp không ngắt – cả VI và EN. */
export const soNghin = (n: number) => Math.round(n).toString().replace(/\B(?=(\d{3})+(?!\d))/g, ' ')
/** «Miễn phí · tối đa 20 000 dòng · 1 000 lượt/giờ» theo giới hạn thật của bậc hiện tại. */
export function dongGioiHan(lim: { hstRows: number; perHour: number; maxSeconds?: number } | null | undefined, lang: 'vi' | 'en'): string {
  const free = lang === 'en' ? 'Free' : 'Miễn phí'
  if (!lim) return free
  // TR-02: hstRows = 0 → không giới hạn số dòng
  const rows = lim.hstRows > 0
    ? (lang === 'en' ? `up to ${soNghin(lim.hstRows)} rows` : `tối đa ${soNghin(lim.hstRows)} dòng`)
    : (lang === 'en' ? 'no row limit' : 'không giới hạn số dòng')
  // TR-07: khách chưa đăng nhập – thời gian tối đa mỗi lần tính
  const sec = lim.maxSeconds && lim.maxSeconds > 0 ? Math.round(lim.maxSeconds / 60) : 0
  const time = sec > 0 ? (lang === 'en' ? ` · up to ${sec} min per run` : ` · tối đa ${sec} phút/lần tính`) : ''
  return (lang === 'en' ? `${free} · ${rows} · ${soNghin(lim.perHour)} runs/hour` : `${free} · ${rows} · ${soNghin(lim.perHour)} lượt/giờ`) + time
}
