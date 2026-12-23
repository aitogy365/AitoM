// GD-v3 3.3 (hồ sơ giao diện v3 trang 32–34): ngăn «Lập báo cáo» một màn hình – mẫu tháng / quý / sự kiện, Từ/Đến mặc định kỳ trước đủ kỳ,
// 5 mục nội dung (ánh xạ sang mục máy chủ), ngôn ngữ, định dạng, trình tự ký Lập › Kiểm tra › Phê duyệt. Logic thuần để kiểm thử.
import { msg, type MsgRef } from './lang/tx'

export const MAU_THANG = 'DINH_KY_THANG', MAU_QUY = 'DINH_KY_QUY', MAU_SU_KIEN = 'SU_KIEN'
/** Mẫu theo hồ sơ v3 (máy chủ còn mẫu «tổng hợp» cũ – không hiện ở ngăn này). */
export const MAU_V3 = [MAU_THANG, MAU_QUY, MAU_SU_KIEN]

/** 5 mục của hồ sơ → mục máy chủ (ReportSections). «Thông tin chung» luôn có. Phụ lục số liệu gốc mặc định tắt (tệp lớn). */
export interface MucV3 { id: string; nhan: MsgRef; mayChu: string[]; macDinh: boolean }
export const MUC_V3: MucV3[] = [
  { id: 'TOM_TAT', nhan: msg('Tóm tắt và kết luận'), mayChu: ['NHAN_XET'], macDinh: true },
  { id: 'BANG', nhan: msg('Bảng giá trị theo cảm biến'), mayChu: ['TONG_HOP'], macDinh: true },
  { id: 'BIEU_DO', nhan: msg('Biểu đồ theo nhóm'), mayChu: ['BIEU_DO'], macDinh: true },
  { id: 'SU_KIEN', nhan: msg('Sự kiện vượt ngưỡng và xử lý'), mayChu: ['CANH_BAO'], macDinh: true },
  { id: 'PHU_LUC', nhan: msg('Phụ lục số liệu gốc'), mayChu: ['SO_LIEU_CHI_TIET', 'PHU_LUC'], macDinh: false },
]
export const mucMacDinh = () => MUC_V3.filter(m => m.macDinh).map(m => m.id)
/** Mục gửi máy chủ: Thông tin chung + mục ánh xạ của các ô đã đánh dấu (theo thứ tự hồ sơ, không trùng). */
export function mucMayChu(chon: string[]): string[] {
  const out = ['THONG_TIN_CHUNG']
  for (const m of MUC_V3) if (chon.includes(m.id)) for (const s of m.mayChu) if (!out.includes(s)) out.push(s)
  return out
}

export const NGON_NGU: [string, MsgRef][] = [['VI', msg('Tiếng Việt')], ['EN', msg('English')], ['BI', msg('Song ngữ')]]
export const DINH_DANG: [string, MsgRef][] = [['DOCX', msg('Word (.docx)')], ['PDF', msg('PDF')]]

const p2 = (n: number) => String(n).padStart(2, '0')
const iso = (y: number, m: number, d: number) => `${y}-${p2(m)}-${p2(d)}` // m: 1–12
const cuoiThang = (y: number, m: number) => new Date(Date.UTC(y, m, 0)).getUTCDate()

/** Tháng trước đủ tháng (theo ngày lịch của «hôm nay»): 20/12/2026 → 01/11/2026 – 30/11/2026. */
export function thangTruoc(today: Date): { from: string; to: string } {
  let y = today.getFullYear(), m = today.getMonth() // tháng trước, 1–12
  if (m === 0) { y--; m = 12 }
  return { from: iso(y, m, 1), to: iso(y, m, cuoiThang(y, m)) }
}

/** Quý trước đủ quý: 20/12/2026 → 01/07/2026 – 30/09/2026; 15/02/2026 → 01/10/2025 – 31/12/2025. */
export function quyTruoc(today: Date): { from: string; to: string } {
  let q = Math.floor(today.getMonth() / 3) - 1, y = today.getFullYear()
  if (q < 0) { q = 3; y-- }
  const m1 = q * 3 + 1, m3 = m1 + 2
  return { from: iso(y, m1, 1), to: iso(y, m3, cuoiThang(y, m3)) }
}

/** 7 ngày gần nhất (đến hôm nay) – mặc định của mẫu sự kiện khi không có khoảng điền sẵn. */
export function bayNgay(today: Date): { from: string; to: string } {
  const t = new Date(today.getFullYear(), today.getMonth(), today.getDate())
  const f = new Date(t.getTime() - 6 * 86400000)
  return { from: iso(f.getFullYear(), f.getMonth() + 1, f.getDate()), to: iso(t.getFullYear(), t.getMonth() + 1, t.getDate()) }
}

/** Khoảng mặc định theo mẫu: tháng → tháng trước; quý → quý trước; sự kiện → 7 ngày gần nhất. */
export function khoangMacDinh(mau: string, today: Date): { from: string; to: string } {
  return mau === MAU_QUY ? quyTruoc(today) : mau === MAU_SU_KIEN ? bayNgay(today) : thangTruoc(today)
}

/** Ngày lịch (YYYY-MM-DD) của một thời điểm theo múi giờ dự án – khoảng điền sẵn từ màn hình Dữ liệu. */
export function ngayTheoMui(d: Date | string, tz: string): string {
  try {
    const p = new Intl.DateTimeFormat('en-CA', { timeZone: tz, year: 'numeric', month: '2-digit', day: '2-digit' }).formatToParts(new Date(d))
    const g = (t: string) => p.find(x => x.type === t)?.value ?? ''
    return `${g('year')}-${g('month')}-${g('day')}`
  } catch { return new Date(d).toISOString().slice(0, 10) }
}

/** Kỳ gửi máy chủ từ Từ/Đến (bao gồm): đủ một tháng → MONTH, đủ một quý → QUARTER (nhãn «Tháng 11/2026», «Quý IV/2026»), còn lại CUSTOM. */
export function kyBaoCao(from: string, to: string): { periodType: string; anchor: string; to: string | null } {
  const [y1, m1, d1] = from.split('-').map(Number), [y2, m2, d2] = to.split('-').map(Number)
  if (d1 === 1 && y1 === y2 && d2 === cuoiThang(y2, m2)) {
    if (m1 === m2) return { periodType: 'MONTH', anchor: from, to: null }
    if (m2 === m1 + 2 && (m1 - 1) % 3 === 0) return { periodType: 'QUARTER', anchor: from, to: null }
  }
  return { periodType: 'CUSTOM', anchor: from, to }
}

/** Lỗi nhập khoảng (null = hợp lệ). */
export function loiKhoang(from: string, to: string): MsgRef | null {
  if (!from || !to) return msg('Chọn đủ Từ ngày và Đến ngày.')
  if (from > to) return msg('Từ ngày không được sau Đến ngày.')
  return null
}

/** Trình tự ký: 0 = Lập, 1 = Kiểm tra, 2 = Phê duyệt, 3 = đã phê duyệt – theo trạng thái bản nháp. */
export const BUOC_KY: MsgRef[] = [msg('Lập'), msg('Kiểm tra'), msg('Phê duyệt')]
export function buocKy(status: string | null | undefined): number {
  return status === 'PENDING' ? 1 : status === 'CHECKED' ? 2 : status === 'APPROVED' ? 3 : 0
}

/** Trạng thái bản nháp → [lớp màu, nhãn]. */
export const TRANG_THAI: Record<string, [string, MsgRef]> = {
  DRAFT: ['', msg('Lập')], PENDING: ['warn', msg('Chờ kiểm tra')], CHECKED: ['warn', msg('Chờ phê duyệt')], APPROVED: ['ok', msg('Đã duyệt')], REJECTED: ['err', msg('Bị trả lại')],
}

/** TR-06 (chủ dự án 23/12/2026): cách in mục «Phụ lục số liệu gốc» – người lập tự chọn (khớp ReportDetail máy chủ). */
export const CACH_IN: [string, MsgRef][] = [
  ['DAU_KY', msg('Đầu kỳ')], ['CUOI_KY', msg('Cuối kỳ')], ['TRAI_DEU', msg('Trải đều cả kỳ')], ['TB_NGAY', msg('Trung bình ngày')], ['TAT_CA', msg('Tất cả số đo')],
]
export const SO_DONG_IN_MAC_DINH = 1000
/** Kiểm ô «Số dòng in mỗi cảm biến»: số nguyên ≥ 1, không trần. null = đạt. */
export function loiSoDongIn(v: string): MsgRef | null {
  const n = Number(v.trim())
  return Number.isInteger(n) && n >= 1 ? null : msg('Số dòng in phải là số nguyên từ 1 trở lên.')
}

/** Yêu cầu lập báo cáo gửi máy chủ (ReportRequest). inChiTiet: số dòng + cách in phụ lục số liệu (null → máy chủ mặc định 1 000 dòng đầu kỳ). */
export function yeuCau(o: { mau: string; from: string; to: string; muc: string[]; lang: string; pointIds: string[] | null; inChiTiet?: { rows: number; mode: string } | null }) {
  const k = kyBaoCao(o.from, o.to)
  const ct = o.inChiTiet && o.muc.includes('PHU_LUC') ? o.inChiTiet : null
  return { template: o.mau, periodType: k.periodType, anchor: k.anchor, to: k.to, pointIds: o.pointIds && o.pointIds.length ? o.pointIds : null,
    sections: mucMayChu(o.muc), level: 'STANDARD', comparePrevious: false, cutoff: null, language: o.lang,
    detailRows: ct && ct.mode !== 'TAT_CA' ? ct.rows : null, detailMode: ct ? ct.mode : null }
}
