// GD-6 (hồ sơ giao diện v3 – 5.1): «Gán ngay» – từ ADL dò thấy trên trang Kết nối mở thẳng datalogger tương ứng trong trình thiết lập.
export type KetQuaGan = { kind: 'existing'; index: number } | { kind: 'new' } | { kind: 'none' }

export function ganNgay(loggers: readonly { gatewayKey: string; port: string; slaveId: string; serial: string }[], gatewayKey: string, port: string, id: number, serial: string | null): KetQuaGan {
  if (!gatewayKey) return { kind: 'none' }
  const sn = serial?.trim()
  let i = sn ? loggers.findIndex(l => l.serial.trim() === sn) : -1
  if (i < 0) i = loggers.findIndex(l => l.gatewayKey === gatewayKey && l.port === port && Number(l.slaveId) === id)
  return i >= 0 ? { kind: 'existing', index: i } : { kind: 'new' }
}
