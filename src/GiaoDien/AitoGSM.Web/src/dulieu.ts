// GD-v3 3.1 / 3.2 (hồ sơ giao diện v3, trang 24–31): logic thuần của màn hình Dữ liệu – khoảng thời gian, chọn cảm biến, thống kê, bảng số liệu, xuất.
import { tx } from './lang/tx'
import { soDo } from './so'
import { dinhDangGio } from './dulieu-hieunang'

// ------------------------------------------------------------------ khoảng thời gian (3.1 – 37…41)
export type Khoang = '24h' | '7d' | '30d' | '1y' | 'custom'
export const KHOANG_GIO: Record<Exclude<Khoang, 'custom'>, number> = { '24h': 24, '7d': 168, '30d': 720, '1y': 8760 }
export const KHOANG_MAC_DINH: Khoang = '30d'

/** Tham số `khoang` trên đường dẫn (vd. Bản đồ › Xem dữ liệu truyền '30d'). Giá trị lạ → null. */
export function docKhoangNav(v: string | null | undefined): Khoang | null {
  const k = (v ?? '').trim().toLowerCase()
  return k === '24h' || k === '7d' || k === '30d' || k === '1y' ? k : null
}

export interface KhoangLuu { preset: Khoang; from?: string; to?: string }
const KEY = (account: string) => `aito.du-lieu.khoang.${account}`
/** Nhớ khoảng theo NGƯỜI DÙNG (localStorage; trình duyệt chặn → mặc định 30 ngày, không lỗi). */
export function docKhoang(account: string, store: Pick<Storage, 'getItem'> | null = safeStore()): KhoangLuu {
  try {
    const v = JSON.parse(store?.getItem(KEY(account)) ?? 'null') as KhoangLuu | null
    if (v && (v.preset === 'custom' ? typeof v.from === 'string' && typeof v.to === 'string' : docKhoangNav(v.preset))) return v
  } catch { /* hỏng → mặc định */ }
  return { preset: KHOANG_MAC_DINH }
}
export function luuKhoang(account: string, v: KhoangLuu, store: Pick<Storage, 'setItem'> | null = safeStore()) {
  try { store?.setItem(KEY(account), JSON.stringify(v)) } catch { /* trình duyệt chặn lưu */ }
}
function safeStore(): Storage | null { try { return typeof localStorage === 'undefined' ? null : localStorage } catch { return null } }

/** Kiểm khoảng: Đến > Từ (TR-05 23/12/2026: bỏ trần 10 năm – máy chủ đọc/ghi theo lô). null = đạt. */
export function kiemTraKhoang(from: Date, to: Date): string | null {
  if (!Number.isFinite(from.getTime()) || !Number.isFinite(to.getTime())) return tx('Chọn thời điểm Từ và Đến.')
  if (to.getTime() <= from.getTime()) return tx('Thời điểm "Từ" phải trước "Đến".')
  return null
}

/** «Giá trị» mặc định Từng lần đo; 1 năm tự chuyển sang Trung bình ngày (3.1 – 40). */
export function giaTriMacDinh(k: Khoang): 'RAW' | 'DAY' { return k === '1y' ? 'DAY' : 'RAW' }

// ------------------------------------------------------------------ giờ theo múi giờ dự án
function parts(ms: number, tz: string) {
  const f = dinhDangGio(tz) // QM-06: dùng lại bộ định dạng theo múi giờ
  const o: Record<string, string> = {}
  for (const p of f.formatToParts(new Date(ms))) o[p.type] = p.value
  return { y: o.year, mo: o.month, d: o.day, h: o.hour === '24' ? '00' : o.hour, mi: o.minute, s: o.second }
}
function offsetMs(ms: number, tz: string) {
  const p = parts(ms, tz)
  return Date.UTC(+p.y, +p.mo - 1, +p.d, +p.h, +p.mi, +p.s) - Math.floor(ms / 1000) * 1000
}
/** ISO (UTC) → giá trị ô datetime-local theo múi giờ dự án ('2026-12-15T22:00'). */
export function isoSangONhap(iso: string | Date, tz: string): string {
  const p = parts(new Date(iso).getTime(), tz)
  return `${p.y}-${p.mo}-${p.d}T${p.h}:${p.mi}`
}
/** Ô datetime-local (giờ dự án) → ISO UTC. Ô trống/sai → ''. */
export function oNhapSangIso(s: string, tz: string): string {
  const m = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})/.exec(s)
  if (!m) return ''
  const guess = Date.UTC(+m[1], +m[2] - 1, +m[3], +m[4], +m[5])
  let t = guess - offsetMs(guess, tz)
  t = guess - offsetMs(t, tz)
  return new Date(t).toISOString()
}
/** «16/12 07:00» theo múi giờ dự án (hồ sơ v3 – dạng ngày giờ chung). */
export function ngayGio(iso: string | Date | null | undefined, tz: string): string {
  if (iso == null) return '—'
  const ms = new Date(iso).getTime()
  if (!Number.isFinite(ms)) return '—'
  const p = parts(ms, tz)
  return `${p.d}/${p.mo} ${p.h}:${p.mi}`
}
/** «16/11 08:00» khi cùng năm hiện tại, «16/11/2025 08:00» khi khác năm. */
export function ngayGioDu(iso: string | Date, tz: string, now = Date.now()): string {
  const ms = new Date(iso).getTime(), p = parts(ms, tz)
  return p.y === parts(now, tz).y ? `${p.d}/${p.mo} ${p.h}:${p.mi}` : `${p.d}/${p.mo}/${p.y} ${p.h}:${p.mi}`
}

/** TR-05: đọc HẾT các trang theo con trỏ nextBefore (trước: chỉ trang đầu – thiếu số liệu cũ mà không báo). */
export async function taiToanBo<T>(page: (before: string | null) => Promise<{ rows: T[]; nextBefore: string | null }>): Promise<T[]> {
  const out: T[] = []
  let before: string | null = null
  for (;;) {
    const p = await page(before)
    out.push(...p.rows)
    if (!p.nextBefore || p.nextBefore === before) return out
    before = p.nextBefore
  }
}

// ------------------------------------------------------------------ chọn cảm biến (3.1 – 27…36)
export const TOI_DA_CHUOI = 6
/** Đánh dấu / bỏ đánh dấu một cảm biến. Tối đa 6 chuỗi; khác đơn vị → trục phải (không xóa lựa chọn) – tối đa 2 đơn vị (trục trái + phải). */
export function chonCamBien(sel: readonly string[], id: string, unitOf: (id: string) => string | undefined, max = TOI_DA_CHUOI): { sel: string[]; loi: string | null } {
  if (sel.includes(id)) return { sel: sel.filter(x => x !== id), loi: null }
  if (sel.length >= max) return { sel: [...sel], loi: tx('Biểu đồ đã có {n} chuỗi (tối đa) – bỏ đánh dấu một chuỗi trước khi thêm.', { n: max }) }
  const units = new Set(sel.map(unitOf))
  const u = unitOf(id)
  if (!units.has(u) && units.size >= 2) return { sel: [...sel], loi: tx('Biểu đồ chỉ có hai trục (trái, phải) – đã có hai đơn vị {a}.', { a: [...units].join(', ') }) }
  return { sel: [...sel, id], loi: null }
}

/**
 * GL-DT (chủ dự án 20/12/2026): XEM RIÊNG một cảm biến – mặc định 1 đường của đại lượng đo chính. Cảm biến đo nhiều đại lượng (nghiêng 2 trục, chuỗi nghiêng
 * nhiều đoạn, extensometer nhiều điểm – nhiều kết quả trên CÙNG một điểm đo) → các trục của chính cảm biến đó (tối đa 6). Nhiệt độ / đại lượng khác chỉ khi bật «Vẽ thêm».
 */
export function xemRieng(list: readonly { measurementId: string; pointId?: string | null }[], id: string, max = TOI_DA_CHUOI): string[] {
  const m = list.find(x => x.measurementId === id)
  if (!m) return []
  if (!m.pointId) return [id]
  const g = list.filter(x => x.pointId === m.pointId).map(x => x.measurementId)
  if (g.length <= max) return g
  const i = g.indexOf(id)
  const start = Math.min(Math.max(0, i - Math.floor(max / 2)), g.length - max)
  return g.slice(start, start + max)
}

/** Lọc danh sách theo mã hoặc loại cảm biến (3.1 – 23). */
export function khopTim(q: string, ...fields: (string | null | undefined)[]): boolean {
  const k = q.trim().toLocaleLowerCase()
  return !k || fields.some(f => (f ?? '').toLocaleLowerCase().includes(k))
}

// ------------------------------------------------------------------ thống kê (3.1 – 5 ô)
export interface TomTatSo { n: number; bad: number; suspect?: number; expected?: number; missing?: number }
/** «Mẫu hợp lệ 718 / 720 – 1 thiếu · 1 nghi vấn»: y = số mốc theo lịch đo (thiếu lịch → số đã nhận). */
export function mauHopLe(s: TomTatSo): { x: number; y: number; thieu: number; nghiVan: number } {
  const nghiVan = s.suspect ?? 0
  const nhan = s.n + s.bad + nghiVan
  const y = s.expected && s.expected > 0 ? Math.max(s.expected, s.n) : nhan
  return { x: s.n, y, thieu: s.missing ?? Math.max(0, y - nhan), nghiVan }
}

// ------------------------------------------------------------------ ngưỡng trên biểu đồ (3.1 – đường nét đứt)
export interface QuyTacNguong { measurementId: string; status: string; levels: { code: string; labelVi: string; kind: string; conditions: { comparator: string; limit: number }[] }[] }
export interface DuongNguong { code: string; label: string; value: number }
const XEP: Record<string, number> = { YELLOW: 1, ORANGE: 2, RED: 3 }
/** Đường ngưỡng của bộ ngưỡng đang hiệu lực (ACTIVE) – chỉ ngưỡng giá trị tuyệt đối; mỗi giới hạn một đường. */
export function duongNguong(rules: readonly QuyTacNguong[], measurementId: string): DuongNguong[] {
  const r = rules.find(x => x.measurementId === measurementId && x.status === 'ACTIVE')
  if (!r) return []
  return r.levels.filter(l => l.kind !== 'RATE')
    .flatMap(l => l.conditions.filter(c => Number.isFinite(c.limit)).map(c => ({ code: l.code, label: l.labelVi, value: c.limit })))
    .sort((a, b) => (XEP[a.code] ?? 0) - (XEP[b.code] ?? 0) || a.value - b.value)
}

// ------------------------------------------------------------------ bảng số liệu (3.2)
export interface DongBang<C> { t: string; cell: C | null; thieu?: boolean }
/**
 * Sinh dòng «Thiếu số liệu» theo chu kỳ đo (3.2): giữa hai lần đo liền kề cách > 1,5 chu kỳ, chèn các mốc thiếu (cách đều chu kỳ);
 * đầu/cuối khoảng cũng xét (tới min(Đến, bây giờ)). rows: mới nhất trước. Tối đa `cap` dòng thiếu.
 */
export function chenDongThieu<C>(rows: readonly DongBang<C>[], cycleSec: number | null | undefined, from: string, to: string, now = Date.now(), cap = 5000): DongBang<C>[] {
  if (!cycleSec || cycleSec <= 0 || rows.length === 0) return [...rows]
  const step = cycleSec * 1000
  const out: DongBang<C>[] = []
  let added = 0
  const push = (ms: number) => { if (added < cap) { out.push({ t: new Date(ms).toISOString(), cell: null, thieu: true }); added++ } }
  const end = Math.min(new Date(to).getTime(), now), start = new Date(from).getTime()
  const ts = rows.map(r => new Date(r.t).getTime())
  // đầu bảng (mới nhất): từ lần đo mới nhất tới bây giờ / Đến
  if (end - ts[0] > 1.5 * step) for (let m = ts[0] + Math.floor((end - ts[0]) / step) * step; m > ts[0] + step / 2; m -= step) push(m)
  for (let j = 0; j < rows.length; j++) {
    out.push(rows[j])
    const a = ts[j], b = j + 1 < rows.length ? ts[j + 1] : null
    if (b != null && a - b > 1.5 * step) for (let m = a - step; m > b + step / 2; m -= step) push(m)
    if (b == null && a - start > 1.5 * step) for (let m = a - step; m >= start; m -= step) push(m)
  }
  return out
}

/** Dòng có vấn đề: thiếu số liệu, nghi vấn / không hợp lệ / đã loại, hoặc có ghi chú xem xét. */
export function dongCoVanDe(r: DongBang<{ quality?: string | null; review?: string | null }>): boolean {
  if (r.thieu) return true
  const c = r.cell
  return !!c && ((c.quality != null && c.quality !== 'VALID') || c.review === 'NOTE' || c.review === 'REJECTED')
}
export type ChatLuong = 'VALID' | 'SUSPECT' | 'MISSING'
/** Nhóm chất lượng để lọc từ tiêu đề cột (Hợp lệ / Nghi vấn / Thiếu). Không hợp lệ / đã loại xếp vào Nghi vấn (có vấn đề). */
export function nhomChatLuong(r: DongBang<{ quality?: string | null }>): ChatLuong {
  if (r.thieu || !r.cell) return 'MISSING'
  return r.cell.quality == null || r.cell.quality === 'VALID' ? 'VALID' : 'SUSPECT'
}
export function demBang(rows: readonly DongBang<{ quality?: string | null }>[]): { thieu: number; nghiVan: number } {
  let thieu = 0, nghiVan = 0
  for (const r of rows) { const g = nhomChatLuong(r); if (g === 'MISSING') thieu++; else if (g === 'SUSPECT') nghiVan++ }
  return { thieu, nghiVan }
}
export type CotSap = 't' | 'v'
/** Sắp trên trang đang xem (3.2 – 27, 28): tăng → giảm → mặc định (null). Dòng thiếu (không giá trị) luôn cuối khi sắp theo giá trị. */
export function sapTrang<C extends { avg: number | null }>(rows: readonly DongBang<C>[], key: CotSap | null, dir: 'asc' | 'desc'): DongBang<C>[] {
  if (!key) return [...rows]
  const s = dir === 'asc' ? 1 : -1
  return [...rows].sort((a, b) => {
    if (key === 't') return s * a.t.localeCompare(b.t)
    const x = a.cell?.avg, y = b.cell?.avg
    if (x == null && y == null) return 0
    if (x == null) return 1
    if (y == null) return -1
    return s * (x - y)
  })
}
/** Vòng sắp: mặc định → tăng → giảm → mặc định. */
export function sapKe(cur: { key: CotSap | null; dir: 'asc' | 'desc' }, key: CotSap): { key: CotSap | null; dir: 'asc' | 'desc' } {
  if (cur.key !== key) return { key, dir: 'asc' }
  return cur.dir === 'asc' ? { key, dir: 'desc' } : { key: null, dir: 'asc' }
}
/** «Dòng 1–10 / 10 · 1 thiếu · 1 nghi vấn». */
export function dongDem(page: number, size: number, total: number, thieu: number, nghiVan: number): string {
  const a = total === 0 ? 0 : page * size + 1, b = Math.min(total, (page + 1) * size)
  return tx('Dòng {a}–{b} / {n} · {x} thiếu · {y} nghi vấn', { a, b, n: total, x: thieu, y: nghiVan })
}

// ------------------------------------------------------------------ xuất (3.2 – 37…47)
/** Tên tệp theo giờ dự án: MA_20261215-2200_20261216-0700.xlsx */
export function tenTep(code: string, from: string, to: string, tz: string, ext: string): string {
  const f = (iso: string) => { const p = parts(new Date(iso).getTime(), tz); return `${p.y}${p.mo}${p.d}-${p.h}${p.mi}` }
  return `${code}_${f(from)}_${f(to)}.${ext}`.replace(/[\s/\\:]+/g, '_')
}
/** «1 cảm biến · 10 dòng · 15/12 22:00 – 16/12 07:00» (giờ dự án). */
export function tomTatXuat(nSensors: number, nRows: number | null, from: string, to: string, tz: string): string {
  const k = `${ngayGio(from, tz)} – ${ngayGio(to, tz)}`
  return nRows == null ? tx('{a} cảm biến · {k}', { a: nSensors, k }) : tx('{a} cảm biến · {b} dòng · {k}', { a: nSensors, b: nRows.toLocaleString('vi-VN'), k })
}

// ------------------------------------------------------------------ câu chú thích dưới biểu đồ (3.1)
export function chuThichBieuDo(o: { smooth: boolean; gaps: readonly { from: string; to: string }[]; suspect: number; avg: boolean }, tz: string): string {
  const a = o.smooth ? tx('Đường nối đã làm trơn (chỉ để xem xu thế).') : tx('Đường nối thẳng giữa các lần đo – không làm trơn.')
  const g = o.gaps.length === 0 ? tx('Không có khoảng mất dữ liệu.')
    : o.gaps.length === 1 ? tx('Khoảng mất dữ liệu ({a}) để trống, không nối qua.', { a: ngayGio(o.gaps[0].from, tz) })
      : tx('{n} khoảng mất dữ liệu để trống, không nối qua.', { n: o.gaps.length })
  const s = o.suspect > 0 ? tx('Số nghi vấn chỉ đánh dấu, không tính vào thống kê.') : ''
  const v = o.avg ? tx('Giá trị trung bình mỗi khoảng, không tính số nghi vấn.') : ''
  return [a, g, s, v].filter(Boolean).join(' ')
}
/** Nhãn số nghi vấn trên biểu đồ: «nghi vấn 396,7 – không vẽ nối». */
export function nhanNghiVan(v: number, unit: string): string { return tx('nghi vấn {a} – không vẽ nối', { a: soDo(v, unit) }) }
// ------------------------------------------------------------------ «Lập báo cáo» điền sẵn (3.1 – 18)
/** Cảm biến + khoảng đang xem chuyển sang thẻ Báo cáo (sessionStorage – thẻ Báo cáo đọc bằng docDienSanBaoCao rồi xóa). */
export interface DienSanBaoCao { projectId: string; ids: string[]; from: string; to: string }
const DS_KEY = 'aito.bao-cao.dien-san'
export function ghiDienSanBaoCao(v: DienSanBaoCao) { try { sessionStorage.setItem(DS_KEY, JSON.stringify(v)) } catch { /* trình duyệt chặn lưu */ } }
export function docDienSanBaoCao(projectId: string, xoa = true): DienSanBaoCao | null {
  try {
    const v = JSON.parse(sessionStorage.getItem(DS_KEY) ?? 'null') as DienSanBaoCao | null
    if (xoa) sessionStorage.removeItem(DS_KEY)
    return v && v.projectId === projectId && Array.isArray(v.ids) ? v : null
  } catch { return null }
}

/** Khoảng mất dữ liệu theo chu kỳ đo (ưu tiên) hoặc trung vị khoảng cách: hai mốc liền nhau cách > 1,5 bước. ts tăng dần. */
export function khoangMat(ts: readonly string[], cycleSec?: number | null): { from: string; to: string }[] {
  if (ts.length < 2) return []
  const ms = ts.map(t => new Date(t).getTime())
  let step = cycleSec && cycleSec > 0 ? cycleSec * 1000 : 0
  if (!step) {
    if (ts.length < 3) return []
    const d = ms.slice(1).map((x, i) => x - ms[i]).sort((a, b) => a - b)
    step = d[Math.floor(d.length / 2)]
  }
  if (!(step > 0)) return []
  const out: { from: string; to: string }[] = []
  for (let i = 1; i < ms.length; i++) if (ms[i] - ms[i - 1] > 1.5 * step) out.push({ from: new Date(ms[i - 1] + step).toISOString(), to: ts[i] })
  return out
}
