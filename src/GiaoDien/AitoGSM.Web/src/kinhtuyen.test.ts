import { describe, expect, it } from 'vitest'
import { apDungTinh, conKhopTinh, nhanTinh, sapXepTinh, type BangKinhTuyen, type KinhTuyenTinh } from './kinhtuyen'

const r = (no: number, province: string, degrees: number, minutes: number): KinhTuyenTinh =>
  ({ no, province, degrees, minutes, centralMeridian: degrees + minutes / 60, dms: `${degrees}°${String(minutes).padStart(2, '0')}′` })
const bang: BangKinhTuyen = {
  source: 'Thông tư 973/2001/TT-TCĐC', scaleFactor: 0.9999, falseEasting: 500000, falseNorthing: 0,
  rows: [r(21, 'Hà Tĩnh', 105, 30), r(1, 'Lai Châu', 103, 0), r(58, 'Đắc Lắc', 108, 30), r(42, 'Bắc Kạn', 106, 30)],
}

describe('kinhtuyen – bảng kinh tuyến trục theo tỉnh (TL-24)', () => {
  it('nhãn tỉnh ghi tên + độ phút', () => {
    expect(nhanTinh(bang.rows[0])).toBe('Hà Tĩnh – 105°30′')
  })
  it('sắp xếp theo tên tiếng Việt', () => {
    expect(sapXepTinh(bang.rows).map(x => x.province)).toEqual(['Bắc Kạn', 'Đắc Lắc', 'Hà Tĩnh', 'Lai Châu'])
  })
  it('chọn tỉnh điền L0, k0, FE, FN, datum VN-2000', () => {
    const v = apDungTinh({ base: 'WGS84', cm: '105.5', k0: '0.9996', fe: '0', fn: '1', prov: '' }, bang, 'Hà Tĩnh')
    expect(v).toEqual({ base: 'VN-2000', cm: '105.5', k0: '0.9999', fe: '500000', fn: '0', prov: 'Hà Tĩnh' })
    const l = apDungTinh(v, bang, 'Lai Châu')
    expect(l.cm).toBe('103')
  })
  it('bỏ chọn / tỉnh không có trong bảng → giữ số đang nhập, xóa tỉnh', () => {
    const v = { base: 'VN-2000', cm: '107.75', k0: '0.9999', fe: '500000', fn: '0', prov: 'Hà Tĩnh' }
    expect(apDungTinh(v, bang, '')).toEqual({ ...v, prov: '' })
    expect(apDungTinh(v, bang, 'Hà Tây mới')).toEqual({ ...v, prov: '' })
  })
  it('sửa tay khác bảng → không còn khớp tỉnh', () => {
    const v = apDungTinh({ base: 'VN-2000', cm: '', k0: '0.9999', fe: '500000', fn: '0', prov: '' }, bang, 'Đắc Lắc')
    expect(conKhopTinh(v, bang)).toBe(true)
    expect(conKhopTinh({ ...v, cm: '108,5' }, bang)).toBe(true)
    expect(conKhopTinh({ ...v, cm: '108.25' }, bang)).toBe(false)
    expect(conKhopTinh({ ...v, k0: '0.9996' }, bang)).toBe(false)
    expect(conKhopTinh({ ...v, fe: '0' }, bang)).toBe(false)
    expect(conKhopTinh({ ...v, base: 'WGS84' }, bang)).toBe(false)
    expect(conKhopTinh({ ...v, prov: '' }, bang)).toBe(false)
    expect(conKhopTinh(v, null)).toBe(false)
  })
})
