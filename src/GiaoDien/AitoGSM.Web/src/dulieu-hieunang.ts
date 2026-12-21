// QM-06: trang Dữ liệu chạy mượt với 1000 cảm biến – logic thuần về hiệu năng (không đổi nhãn, bố cục, hành vi đã duyệt).

/** Danh tính một biểu đồ: cảm biến + khoảng có sẵn (hoặc Từ/Đến của khoảng tùy chọn) + Giá trị + đại lượng vẽ thêm.
 *  Khoảng có sẵn (24 giờ, 7 ngày…) trượt theo mỗi lần có số mới → from/to KHÔNG vào khóa, để biểu đồ cập nhật tại chỗ thay vì dựng lại. */
export function khoaBieuDo(o: { project: string; ids: readonly string[]; res: string; tz: string; preset: string; from: string; to: string; extras: readonly string[] }): string {
  const custom = o.preset === 'custom'
  return JSON.stringify([o.project, o.ids, o.res, o.tz, o.preset, custom ? o.from : null, custom ? o.to : null, o.extras])
}

/** Bảng tra theo khóa (thay cho Array.find trong vòng lặp render). Trùng khóa → giữ phần tử đầu (như find). */
export function bangTra<T, K>(items: readonly T[] | null | undefined, key: (x: T) => K): Map<K, T> {
  const m = new Map<K, T>()
  for (const x of items ?? []) { const k = key(x); if (!m.has(k)) m.set(k, x) }
  return m
}

const FMT = new Map<string, Intl.DateTimeFormat>()
/** Bộ định dạng ngày giờ theo múi giờ – tạo một lần cho mỗi múi giờ rồi dùng lại (tạo Intl.DateTimeFormat rất tốn). */
export function dinhDangGio(tz: string): Intl.DateTimeFormat {
  let f = FMT.get(tz)
  if (!f) {
    f = new Intl.DateTimeFormat('en-GB', { timeZone: tz, year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', second: '2-digit', hourCycle: 'h23' })
    FMT.set(tz, f)
  }
  return f
}

/** Điểm theo thời gian tăng dần. Đã đúng thứ tự (trường hợp thường gặp) → trả lại chính mảng đó; không thì sắp theo số epoch (không so chuỗi ISO). */
export function sapTangDan<T extends { t: string }>(pts: readonly T[]): readonly T[] {
  let prev = -Infinity
  for (const p of pts) {
    const t = Date.parse(p.t)
    if (t < prev) return pts.map(p => ({ p, t: Date.parse(p.t) })).sort((a, b) => a.t - b.t).map(x => x.p)
    prev = t
  }
  return pts
}

/** Đang phóng (start > 0 hoặc end < 100, phần trăm của khoảng cũ) → mốc thời gian tương ứng để giữ vùng đang xem khi khoảng trượt; chưa phóng → null. */
export function giuVungPhong(prev: { from: number; to: number }, start: number | undefined, end: number | undefined): { startValue: number; endValue: number } | null {
  const s = start ?? 0, e = end ?? 100
  if (s <= 0 && e >= 100) return null
  const span = prev.to - prev.from
  return { startValue: prev.from + span * s / 100, endValue: prev.from + span * e / 100 }
}
