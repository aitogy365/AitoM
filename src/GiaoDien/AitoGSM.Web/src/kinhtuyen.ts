/**
 * TL-24 (22/12/2026): bảng kinh tuyến trục VN-2000 theo tỉnh – Thông tư 973/2001/TT-TCĐC, mục IV.1.c, Bảng 4 (múi 3°, k0 = 0,9999).
 * Số liệu do máy chủ cấp (GET /api/v1/tools/vn2000-meridians, kèm trong /api/v1/geoconvert/crs) – giao diện KHÔNG giữ bản sao số liệu.
 * Tên tỉnh giữ nguyên văn bản năm 2001 (chưa sắp xếp tỉnh 2025). Người dùng vẫn nhập tay được; sửa tay khác bảng thì bỏ gắn tỉnh.
 */
export interface KinhTuyenTinh { no: number; province: string; degrees: number; minutes: number; centralMeridian: number; dms: string }
export interface BangKinhTuyen { source: string; scaleFactor: number; falseEasting: number; falseNorthing: number; rows: KinhTuyenTinh[] }
/** Tham số hệ tùy chỉnh trên giao diện (chuỗi như ô nhập) + tỉnh đã chọn ('' = nhập tay). */
export interface ThamSoTm { base: string; cm: string; k0: string; fe: string; fn: string; prov: string }

const so = (s: string) => Number(String(s).trim().replace(',', '.'))

export const nhanTinh = (r: KinhTuyenTinh) => `${r.province} – ${r.dms}`

export const sapXepTinh = (rows: KinhTuyenTinh[]) => [...rows].sort((a, b) => a.province.localeCompare(b.province, 'vi'))

/** Chọn tỉnh: điền L0, k0 = 0,9999, FE 500 000, FN 0, datum VN-2000. Tỉnh trống / không có trong bảng → giữ số đang nhập, bỏ gắn tỉnh. */
export function apDungTinh(v: ThamSoTm, bang: BangKinhTuyen | null, province: string): ThamSoTm {
  const r = bang?.rows.find(x => x.province === province)
  if (!bang || !r) return { ...v, prov: '' }
  return { base: 'VN-2000', cm: String(r.centralMeridian), k0: String(bang.scaleFactor), fe: String(bang.falseEasting), fn: String(bang.falseNorthing), prov: r.province }
}

/** Tham số đang nhập còn đúng tỉnh đã chọn không (sửa tay khác bảng → false, phải bỏ gắn tỉnh). */
export function conKhopTinh(v: ThamSoTm, bang: BangKinhTuyen | null): boolean {
  const r = bang?.rows.find(x => x.province === v.prov)
  if (!bang || !r || v.base !== 'VN-2000') return false
  return Math.abs(so(v.cm) - r.centralMeridian) < 1e-9 && Math.abs(so(v.k0) - bang.scaleFactor) < 1e-12
    && so(v.fe) === bang.falseEasting && so(v.fn) === bang.falseNorthing
}
