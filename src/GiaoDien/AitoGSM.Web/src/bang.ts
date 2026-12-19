// GD-1 – Bảng dùng chung (hồ sơ giao diện v3: 2.1, 3.2, 4.1, 5.2): bấm tiêu đề cột → sắp xếp tăng → giảm → mặc định; mũi tên chỉ chiều đang sắp.
// Chỉ sắp trên trang đang xem; giữ bộ lọc (trang gọi sortRows SAU khi lọc).
export type SortState = { key: string; dir: 'asc' | 'desc' } | null

/** Lần bấm tiếp theo trên cột `key`. */
export function nextSort(cur: SortState, key: string): SortState {
  if (!cur || cur.key !== key) return { key, dir: 'asc' }
  return cur.dir === 'asc' ? { key, dir: 'desc' } : null
}

const coll = new Intl.Collator('vi', { numeric: true, sensitivity: 'base' })

/** Sắp ổn định; ô trống (null/undefined/'') luôn ở cuối bất kể chiều; chưa chọn cột → giữ thứ tự gốc. */
export function sortRows<T>(rows: readonly T[], s: SortState, keys: Record<string, (r: T) => string | number | null | undefined>): T[] {
  const get = s ? keys[s.key] : undefined
  if (!s || !get) return [...rows]
  const sign = s.dir === 'asc' ? 1 : -1
  return rows.map((r, i) => ({ r, i, v: get(r) })).sort((a, b) => {
    const ae = a.v == null || a.v === '', be = b.v == null || b.v === ''
    if (ae || be) return ae === be ? a.i - b.i : ae ? 1 : -1
    const c = typeof a.v === 'number' && typeof b.v === 'number' ? a.v - b.v : coll.compare(String(a.v), String(b.v))
    return c !== 0 ? sign * c : a.i - b.i
  }).map(x => x.r)
}

/** Mũi tên cho tiêu đề cột đang sắp. */
export const sortArrow = (s: SortState, key: string): string => !s || s.key !== key ? '' : s.dir === 'asc' ? '▲' : '▼'
