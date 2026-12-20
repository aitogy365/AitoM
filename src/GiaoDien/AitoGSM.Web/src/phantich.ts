// GD-v3 3.3 (hồ sơ giao diện v3 trang 32–34): thẻ Phân tích – 4 thẻ kết quả + «Kết luận đề xuất (chưa duyệt)» + 4 loại phân loại kỹ sư chọn tay.
// Logic thuần (không React) để kiểm thử: đọc phiên phân tích (ANA-R01) đã lưu, KHÔNG tính lại số liệu, không nội suy, không tạo số 0.
import type { AnalysisRunData } from './api'
import { msg, tx, type MsgRef } from './lang/tx'
import { soDo, soLe, soLocale } from './so'

/** Bốn loại kết luận – đúng thứ tự 4 nút trên màn hình (QĐ chủ dự án 20/12/2026: kỹ sư chọn tay 1/4, lưu người chọn + thời điểm). */
export const PHAN_LOAI = ['LOI_THIET_BI', 'DAO_DONG_BINH_THUONG', 'CAN_XAC_MINH', 'UNG_XU_THAT'] as const
export type PhanLoai = typeof PHAN_LOAI[number]
export const PHAN_LOAI_NHAN: Record<PhanLoai, MsgRef> = {
  LOI_THIET_BI: msg('Lỗi thiết bị'), DAO_DONG_BINH_THUONG: msg('Dao động bình thường'), CAN_XAC_MINH: msg('Cần xác minh'), UNG_XU_THAT: msg('Ứng xử thật'),
}
/** Mức ý nghĩa của kiểm định Mann–Kendall dùng để nói «có xu thế đơn điệu». */
export const MUC_Y_NGHIA = 0.05

export type XuTheLoai = 'TANG' | 'GIAM' | 'KHONG' | 'CHUA_DANH_GIA'
export interface XuThe { slopePerDay: number; unit: string; p: number | null; loai: XuTheLoai; pairs: number; spanDays: number; tamThoi: boolean; soDoan: number; lyDo: string | null }
export interface KhoangMat { lan: number; gio: number; dau: { from: string; to: string } | null }
export interface Gai { n: number; buocNhay: number; k: number; dau: { t: string; v: number | null } | null }
export interface KetSo { n: number; bat: boolean; dau: { from: string; to: string | null; v: number | null; count: number | null } | null }
export interface KetQuaPT { unit: string; xuThe: XuThe | null; mat: KhoangMat; gai: Gai; ket: KetSo; min: number | null; max: number | null; soDo: number }

/** Giờ ngắn kiểu hồ sơ «16/12 02:00» theo múi giờ dự án. */
export function gioNgan(iso: string | null | undefined, tz: string): string {
  if (!iso) return '—'
  try {
    const p = new Intl.DateTimeFormat('en-GB', { timeZone: tz, day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit', hourCycle: 'h23' }).formatToParts(new Date(iso))
    const g = (t: string) => p.find(x => x.type === t)?.value ?? ''
    return `${g('day')}/${g('month')} ${g('hour')}:${g('minute')}`
  } catch { return iso }
}

/** Nhãn khoảng thời gian cho tiêu đề «Phân tích PZ-B3 · 30 ngày»: tròn giờ/ngày → «24 giờ», «30 ngày», «1 năm»; không tròn → «01/11 – 30/11». */
export function nhanKhoang(from: Date, to: Date, tz: string): string {
  const min = Math.round((to.getTime() - from.getTime()) / 60000)
  if (min > 0 && min % 60 === 0 && min <= 1440) return tx('{n} giờ', { n: min / 60 })
  if (min > 0 && min % 1440 === 0) { const d = min / 1440; return d === 365 ? tx('1 năm') : tx('{n} ngày', { n: d }) }
  return `${gioNgan(from.toISOString(), tz).slice(0, 5)} – ${gioNgan(to.toISOString(), tz).slice(0, 5)}`
}

/** Số giờ (theo ngôn ngữ, tối đa 1 số lẻ): 1 → «1», 2.5 → «2,5». */
const soGio = (h: number) => (Math.round(h * 10) / 10).toLocaleString(soLocale(), { maximumFractionDigits: 1 })

/** Tóm tắt phiên phân tích thành dữ liệu cho 4 thẻ. k = hệ số Hampel đã dùng; stuckOn = có bật dò kẹt số. */
export function tomTat(run: AnalysisRunData, k: number, stuckOn: boolean): KetQuaPT {
  const r = run.result
  // Xu thế: đoạn có nhiều số đo đưa vào phân tích nhất (đoạn tách tại thay đổi hiệu chuẩn/zero – không nối xu thế xuyên mốc)
  const segs = r.segments.filter(s => s.trend && 'slopePerDay' in s.trend)
  const seg = [...segs].sort((a, b) => b.included - a.included)[0]
  let xuThe: XuThe | null = null
  if (seg && seg.trend && 'slopePerDay' in seg.trend) {
    const t = seg.trend; const mk = seg.mannKendall
    const p = mk?.status === 'EVALUATED' ? mk.pValue : null
    const loai: XuTheLoai = p == null ? 'CHUA_DANH_GIA' : p < MUC_Y_NGHIA ? (t.slopePerDay >= 0 ? 'TANG' : 'GIAM') : 'KHONG'
    xuThe = { slopePerDay: t.slopePerDay, unit: r.unit, p, loai, pairs: t.pairs, spanDays: t.spanDays, tamThoi: t.label != null, soDoan: r.segments.length,
      lyDo: mk && mk.status !== 'EVALUATED' ? mk.reason : null }
  }
  const sec = Math.max(r.expectedSeconds || 0, 60)
  const gaps = [...r.gaps].sort((a, b) => a.from.localeCompare(b.from))
  const mat: KhoangMat = { lan: gaps.length, gio: gaps.reduce((s, g) => s + g.missing * sec, 0) / 3600, dau: gaps[0] ? { from: gaps[0].from, to: gaps[0].to } : null }
  const out = run.cases.filter(c => c.kind === 'OUTLIER').sort((a, b) => a.onsetAt.localeCompare(b.onsetAt))
  const chg = run.cases.filter(c => c.kind === 'CHANGE')
  const gai: Gai = { n: out.length, buocNhay: chg.length, k, dau: out[0] ? { t: out[0].onsetAt, v: out[0].magnitude } : null }
  const st = run.cases.filter(c => c.kind === 'STUCK').sort((a, b) => a.onsetAt.localeCompare(b.onsetAt))
  const ket: KetSo = { n: st.length, bat: stuckOn, dau: st[0] ? { from: st[0].onsetAt, to: st[0].endAt, v: st[0].magnitude, count: null } : null }
  const stats = r.segments.map(s => s.stats).filter((s): s is NonNullable<typeof s> => s != null)
  return { unit: r.unit, xuThe, mat, gai, ket, min: stats.length ? Math.min(...stats.map(s => s.min)) : null, max: stats.length ? Math.max(...stats.map(s => s.max)) : null, soDo: r.pointCount }
}

/** Đơn vị xu thế từ máy chủ có dạng «kPa/ngày» – lấy phần đại lượng để định dạng theo độ phân giải. */
const donVi = (u: string) => u.split('/')[0]

/** Độ dốc xu thế: độ phân giải của đơn vị, thêm số lẻ (tối đa 4) cho tới khi hiện được ít nhất 1 chữ số có nghĩa – −0,02 kPa/ngày không thành «−0,0». Dấu trừ «−». */
export function soDoc(v: number, unit: string): string {
  let d = soLe(unit)
  while (d < 4 && v !== 0 && Math.abs(v) < 10 ** -d) d++
  return (v > 0 ? '+' : '') + v.toLocaleString(soLocale(), { minimumFractionDigits: d, maximumFractionDigits: d }).replace('-', '−')
}

export function theXuThe(x: XuThe | null): { giaTri: string; moTa: string } {
  if (!x) return { giaTri: '—', moTa: tx('Chưa đủ số đo hợp lệ để tính xu thế (cần ≥ 3 thời điểm).') }
  const giaTri = tx('{a} {b}/ngày', { a: soDoc(x.slopePerDay, donVi(x.unit)), b: donVi(x.unit) })
  const p = x.p == null ? '' : x.p.toLocaleString(soLocale(), { minimumFractionDigits: 2, maximumFractionDigits: 2 })
  const moTa = x.loai === 'CHUA_DANH_GIA' ? tx('Mann–Kendall chưa đánh giá ({a}).', { a: x.lyDo ?? '—' })
    : x.loai === 'KHONG' ? tx('Không có xu thế đơn điệu (Mann–Kendall, p = {p}).', { p })
    : x.loai === 'TANG' ? tx('Có xu thế tăng đơn điệu (Mann–Kendall, p = {p}).', { p }) : tx('Có xu thế giảm đơn điệu (Mann–Kendall, p = {p}).', { p })
  return { giaTri, moTa: moTa + (x.tamThoi ? ' ' + tx('Chuỗi ngắn – kết quả tạm thời.') : '') + (x.soDoan > 1 ? ' ' + tx('Đã tách {n} đoạn tại thay đổi hiệu chuẩn/zero.', { n: x.soDoan }) : '') }
}

export function theMat(m: KhoangMat, tz: string): { giaTri: string; moTa: string } {
  if (m.lan === 0) return { giaTri: tx('Không'), moTa: tx('Không có khoảng mất dữ liệu theo chu kỳ đo.') }
  return { giaTri: tx('{n} lần · {h} giờ', { n: m.lan, h: soGio(m.gio) }),
    moTa: tx('{t} – không nội suy, không tạo số 0.', { t: m.lan === 1 ? gioNgan(m.dau!.from, tz) : tx('Lần đầu {a}', { a: gioNgan(m.dau!.from, tz) }) }) }
}

export function theGai(g: Gai, unit: string, tz: string): { giaTri: string; moTa: string } {
  if (g.n === 0 && g.buocNhay === 0) return { giaTri: tx('Không'), moTa: tx('Không có gai hay bước nhảy (Hampel, k = {k}).', { k: g.k }) }
  const giaTri = g.n > 0 ? tx('{n} nghi vấn', { n: g.n }) : tx('{n} bước nhảy', { n: g.buocNhay })
  const dau = g.dau ? tx('{t}: {v} {u} (Hampel, k = {k}).', { t: gioNgan(g.dau.t, tz), v: soDo(g.dau.v, unit), u: unit, k: g.k }) + ' ' : ''
  const them = g.n > 0 && g.buocNhay > 0 ? tx('Thêm {n} bước nhảy.', { n: g.buocNhay }) + ' ' : ''
  return { giaTri, moTa: dau + them + tx('Chờ kỹ sư xem xét.') }
}

export function theKet(k: KetSo, unit: string, tz: string): { giaTri: string; moTa: string } {
  if (!k.bat) return { giaTri: '—', moTa: tx('Chưa bật dò kẹt số (Tùy chỉnh).') }
  if (k.n === 0) return { giaTri: tx('Không'), moTa: tx('Không có chuỗi giá trị lặp lại bất thường.') }
  return { giaTri: tx('{n} chuỗi', { n: k.n }), moTa: tx('Từ {t}: giá trị {v} {u} lặp lại. Chờ kỹ sư xem xét.', { t: gioNgan(k.dau!.from, tz), v: soDo(k.dau!.v, unit), u: unit }) }
}

/** Phân loại hệ thống ĐỀ XUẤT (kỹ sư quyết định): có nghi vấn (gai, kẹt, mất dữ liệu) hoặc xu thế đơn điệu → «Cần xác minh»; không có gì → «Dao động bình thường». Không bao giờ tự đề xuất «Ứng xử thật» / «Lỗi thiết bị». */
export function deXuat(k: KetQuaPT): PhanLoai {
  if (k.gai.n > 0 || k.gai.buocNhay > 0 || k.ket.n > 0 || k.mat.lan > 0) return 'CAN_XAC_MINH'
  if (!k.xuThe || k.xuThe.loai === 'TANG' || k.xuThe.loai === 'GIAM' || k.xuThe.loai === 'CHUA_DANH_GIA') return 'CAN_XAC_MINH'
  return 'DAO_DONG_BINH_THUONG'
}

/** «Kết luận đề xuất (chưa duyệt)» bằng lời – chỉ mô tả số liệu đã đo, không kết luận an toàn. */
export function ketLuan(k: KetQuaPT, code: string, khoang: string, tz: string): string {
  const u = k.unit
  const parts: string[] = []
  if (!k.xuThe) parts.push(tx('{c} chưa đủ số đo hợp lệ để đánh giá xu thế trong {k}', { c: code, k: khoang }))
  else {
    const s = theXuThe(k.xuThe).giaTri
    const p = k.xuThe.p == null ? '—' : k.xuThe.p.toLocaleString(soLocale(), { minimumFractionDigits: 2, maximumFractionDigits: 2 })
    parts.push(k.xuThe.loai === 'KHONG' ? tx('{c} không có xu thế tăng/giảm đơn điệu trong {k} (Theil–Sen {s}; Mann–Kendall p = {p})', { c: code, k: khoang, s, p })
      : k.xuThe.loai === 'TANG' ? tx('{c} có xu thế tăng đơn điệu trong {k} (Theil–Sen {s}; Mann–Kendall p = {p})', { c: code, k: khoang, s, p })
      : k.xuThe.loai === 'GIAM' ? tx('{c} có xu thế giảm đơn điệu trong {k} (Theil–Sen {s}; Mann–Kendall p = {p})', { c: code, k: khoang, s, p })
      : tx('{c} có độ dốc Theil–Sen {s} trong {k}; Mann–Kendall chưa đánh giá', { c: code, k: khoang, s }))
  }
  if (k.min != null && k.max != null) parts.push(tx('giá trị trong khoảng {a}–{b} {u}', { a: soDo(k.min, u), b: soDo(k.max, u), u }))
  let text = parts.join('; ') + '.'
  if (k.mat.lan > 0) text += ' ' + tx('Mất dữ liệu {n} lần, tổng {h} giờ – không nội suy.', { n: k.mat.lan, h: soGio(k.mat.gio) })
  if (k.gai.n > 0) text += ' ' + tx('{n} số đo nghi vấn (gai), lần đầu {t}, chờ kỹ sư xem xét.', { n: k.gai.n, t: gioNgan(k.gai.dau?.t, tz) })
  if (k.gai.buocNhay > 0) text += ' ' + tx('{n} bước nhảy cần xem xét.', { n: k.gai.buocNhay })
  if (k.ket.n > 0) text += ' ' + tx('{n} chuỗi kẹt số cần xem xét.', { n: k.ket.n })
  return text + ' ' + tx('Phân loại đề xuất: {a}.', { a: tx(PHAN_LOAI_NHAN[deXuat(k)]) })
}
