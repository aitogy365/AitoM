// GD-6 (hồ sơ giao diện v3 – 2.2, 22): ô tìm trên Bản đồ nhận mã điểm HOẶC tọa độ (VN-2000 / WGS84); sai định dạng báo ngay dưới ô.
import { describe, expect, it } from 'vitest'
import { docToaDo, khoangCachM } from './toado'

describe('docToaDo', () => {
  it('WGS84 vĩ độ, kinh độ (dấu phẩy, chấm phẩy hoặc dấu cách)', () => {
    expect(docToaDo('21.0285, 105.8542')).toEqual({ kind: 'WGS84', lat: 21.0285, lon: 105.8542 })
    expect(docToaDo('21.0285 105.8542')).toEqual({ kind: 'WGS84', lat: 21.0285, lon: 105.8542 })
    expect(docToaDo('21,0285; 105,8542')).toEqual({ kind: 'WGS84', lat: 21.0285, lon: 105.8542 }) // dấu phẩy thập phân kiểu Việt
  })
  it('kinh độ trước vĩ độ → tự đổi', () => expect(docToaDo('105.8542, 21.0285')).toEqual({ kind: 'WGS84', lat: 21.0285, lon: 105.8542 }))
  it('VN-2000 E, N (mét) – bộ bản vẽ: E 553 352,80 · N 2 345 205,40', () => {
    expect(docToaDo('553352.80, 2345205.40')).toEqual({ kind: 'PROJ', east: 553352.8, north: 2345205.4 })
    expect(docToaDo('2345205.40 553352.80')).toEqual({ kind: 'PROJ', east: 553352.8, north: 2345205.4 }) // N trước E → tự đổi
    expect(docToaDo('E 553352.8 N 2345205.4')).toEqual({ kind: 'PROJ', east: 553352.8, north: 2345205.4 })
  })
  it('mã điểm, chữ thường → không phải tọa độ (tìm theo mã)', () => {
    expect(docToaDo('PZ-B3')).toBeNull()
    expect(docToaDo('MC 2')).toBeNull()
  })
  it('hai số nhưng sai miền → lỗi định dạng', () => expect(docToaDo('500, 700')).toEqual({ kind: 'ERROR' }))
})

describe('khoangCachM – thước đo trên bản đồ', () => {
  it('1° kinh tuyến ở xích đạo ≈ 111,2 km', () => expect(khoangCachM([[0, 0], [1, 0]]) / 1000).toBeCloseTo(111.19, 1))
  it('cộng dồn nhiều đoạn', () => expect(khoangCachM([[105, 21], [105, 21.001], [105.001, 21.001]])).toBeCloseTo(111.19 + 103.8, -1))
})
