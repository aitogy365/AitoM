// TL-01 (22/12/2026): lưới FEM 2D tô màu theo ứng suất. Máy chủ gửi ứng suất THEO PHẦN TỬ (CST – hằng trong tam giác): value.length = tri.length.
// Bản cũ coi value là giá trị tại nút (value[đỉnh]) → màu xáo trộn. Vẫn nhận mảng theo nút (độ dài khác số tam giác) – lấy trung bình 3 đỉnh.

/** Giá trị dùng để tô tam giác thứ i. */
export function giaTriTamGiac(value: readonly number[], tri: readonly (readonly number[])[], i: number): number {
  if (value.length === tri.length) return value[i]
  const e = tri[i]
  return (value[e[0]] + value[e[1]] + value[e[2]]) / 3
}
