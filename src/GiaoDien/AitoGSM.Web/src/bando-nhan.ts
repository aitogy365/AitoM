// WEB-17 (2/3) – nhãn tên điểm đo trên Bản đồ (chủ dự án 21/12/2026: nhãn chồng chéo khi điểm dày, dự án giả lập 150 VW).
// Trước đây nhãn đặt text-allow-overlap + text-ignore-placement = true → mọi nhãn vẽ đè nhau (cả nhãn gộp «· 2 cảm biến» lặp ở cùng vị trí).
// Nay: bản đồ tự ẩn nhãn va chạm (hiện lại khi phóng to), nhãn chọn chỗ trống quanh điểm, ưu tiên điểm đang cảnh báo.
import type { SymbolLayerSpecification } from 'maplibre-gl'

/** Khóa ưu tiên đặt nhãn theo mức điểm (thuộc tính `muc` – bando.ts mucDiem): số nhỏ được đặt trước. */
export const UU_TIEN_NHAN = ['match', ['get', 'muc'], 'do', 0, 'cam', 1, 'vang', 2, 'mat', 3, 'ok', 4, 'chua', 5, 6] as const

export const NHAN_DIEM_LAYOUT = {
  'text-field': ['case', ['has', 'vlabel'], ['concat', ['get', 'code'], '\n', ['get', 'vlabel']], ['has', 'stackLabel'], ['get', 'stackLabel'], ['get', 'code']],
  'text-font': ['Noto Sans Medium'],
  'text-size': 11,
  'text-variable-anchor': ['top', 'bottom', 'left', 'right'],
  'text-radial-offset': 0.9,
  'text-justify': 'auto',
  'text-allow-overlap': false,
  'text-ignore-placement': false,
  'text-optional': true,
  'symbol-sort-key': UU_TIEN_NHAN,
  'text-padding': 2,
} as unknown as NonNullable<SymbolLayerSpecification['layout']> & Record<string, unknown>
