// GD-6 (hồ sơ giao diện v3 – 5.1): «Gán ngay» – ADL dò thấy trên M100 → mở đúng datalogger (đã khai: tìm theo gateway + cổng + ID; chưa khai: thêm mới điền sẵn).
import { describe, expect, it } from 'vitest'
import { ganNgay } from './ganngay'

const L = (gatewayKey: string, port: string, slaveId: string, serial = '') => ({ gatewayKey, port, slaveId, serial })

describe('ganNgay', () => {
  it('đã khai đúng gateway + cổng + ID → trả vị trí datalogger đó', () =>
    expect(ganNgay([L('g1', 'COM1', '1'), L('g1', 'COM2', '3')], 'g1', 'COM2', 3, null)).toEqual({ kind: 'existing', index: 1 }))
  it('khớp theo serial khi đã khai serial (cổng/ID khác)', () =>
    expect(ganNgay([L('g1', 'COM1', '1', 'ADL123')], 'g1', 'COM2', 2, 'ADL123')).toEqual({ kind: 'existing', index: 0 }))
  it('chưa khai → thêm mới', () => expect(ganNgay([L('g1', 'COM1', '1')], 'g1', 'COM1', 2, null)).toEqual({ kind: 'new' }))
  it('gateway khác không tính', () => expect(ganNgay([L('g2', 'COM1', '1')], 'g1', 'COM1', 1, null)).toEqual({ kind: 'new' }))
  it('không tìm thấy gateway trong dự án → không làm gì', () => expect(ganNgay([], '', 'COM1', 1, null)).toEqual({ kind: 'none' }))
})
