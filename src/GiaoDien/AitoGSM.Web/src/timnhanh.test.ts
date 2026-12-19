// GD-3 (hồ sơ giao diện v3 – khung 12): Tìm nhanh – gõ ≥ 2 ký tự, gợi ý theo nhóm Cảm biến · Điểm đo · Dự án · Lệnh; Enter mở mục đầu.
import { describe, expect, it } from 'vitest'
import { boDau, danhSachPhang, khopLenh, duTimKiem, type KetQua } from './timnhanh'

const LENH = [{ id: 'tong-quan', label: 'Tổng quan' }, { id: 'canh-bao', label: 'Cảnh báo' }, { id: 'du-lieu', label: 'Dữ liệu' }, { id: 'ket-noi', label: 'Kết nối thiết bị' }]

describe('Tìm nhanh', () => {
  it('bỏ dấu tiếng Việt để khớp không dấu', () => expect(boDau('Cảnh báo Đập')).toBe('canh bao dap'))
  it('≥ 2 ký tự mới tìm', () => { expect(duTimKiem('c')).toBe(false); expect(duTimKiem(' ca ')).toBe(true) })
  it('lệnh khớp không dấu, đầu từ trước', () => {
    expect(khopLenh('canh', LENH).map(x => x.id)).toEqual(['canh-bao'])
    expect(khopLenh('thiet bi', LENH).map(x => x.id)).toEqual(['ket-noi'])
    expect(khopLenh('du', LENH).map(x => x.id)).toEqual(['du-lieu'])
  })
  it('thứ tự nhóm: Cảm biến · Điểm đo · Dự án · Lệnh; Enter = mục đầu', () => {
    const r: KetQua = {
      sensors: [{ measurementId: 'm1', projectId: 'p', pointId: 'pt', code: 'PZ-B3.p', projectCode: 'TB' }],
      points: [{ pointId: 'pt', projectId: 'p', code: 'PZ-B3', name: 'Áp kế B3', projectCode: 'TB' }],
      projects: [{ projectId: 'p', code: 'TB', name: 'Đập Thác Bạc' }],
    }
    const flat = danhSachPhang(r, [{ id: 'canh-bao', label: 'Cảnh báo' }])
    expect(flat.map(x => x.kind)).toEqual(['sensor', 'point', 'project', 'command'])
    expect(flat[0].route).toBe('du-lieu?p=p&m=m1')
    expect(flat[1].route).toBe('ban-do?p=p&pt=pt')
    expect(flat[2].route).toBe('tong-quan?p=p')
    expect(flat[3].route).toBe('canh-bao')
  })
})
