import { describe, expect, it } from 'vitest'
import { buocKetNoi, phieuChu, phieuHtml, quaThietBi, tomTatKenh, type NhomPhieu } from './ketnoi'
import { khoaKenh } from './kenh'
import { coSo } from './coso'

const fs = await import(/* @vite-ignore */ 'node:' + 'fs') as { readFileSync: (u: URL, e: string) => string } // như duongdan-app.test.ts

describe('5.1 – thanh 4 bước', () => {
  const base = { chon: true, gatewayOk: true, loggerOk: true, dataOk: true, chuaGan: 1, daGan: 0 }
  it('mockup: đã chọn + gateway nối + có số liệu, còn 1 kênh chưa gán → đang ở bước 4', () => {
    expect(buocKetNoi(base)).toEqual({ done: [true, true, true, false], hienTai: 4 })
  })
  it('gateway chưa nối → đang ở bước 2 (phiếu cài đặt)', () => {
    expect(buocKetNoi({ ...base, gatewayOk: false }).hienTai).toBe(2)
  })
  it('chưa thấy datalogger → bước 3; chưa chọn → bước 1; xong hết → 4', () => {
    expect(buocKetNoi({ ...base, loggerOk: false }).hienTai).toBe(3)
    expect(buocKetNoi({ ...base, chon: false }).hienTai).toBe(1)
    expect(buocKetNoi({ ...base, chuaGan: 0, daGan: 1 })).toEqual({ done: [true, true, true, true], hienTai: 4 })
  })
})

const groups: NhomPhieu[] = [
  { title: 'MQTT', rows: [{ label: 'Server : port', value: 'mqtt.aitogy.vn : 8883' }, { label: 'Password', value: 'bi-mat-123', secret: true }, { label: 'User name', value: 'gw-01' }] },
  { title: 'Topic', rows: [{ label: 'Publish', value: '…/com1/up', hint: 'a<b' }] },
]
describe('5.1 – Chép cả phiếu / In phiếu không kèm mật khẩu', () => {
  it('bản chữ có đủ dòng, không có mật khẩu', () => {
    const t = phieuChu('Phiếu cài đặt · M100-X', groups)
    expect(t).toContain('Server : port: mqtt.aitogy.vn : 8883')
    expect(t).toContain('User name: gw-01')
    expect(t).not.toContain('bi-mat-123')
    expect(t).not.toContain('Password')
  })
  it('tờ in là tài liệu riêng, thoát ký tự HTML, không có mật khẩu', () => {
    const h = phieuHtml('Phiếu <M100>', groups, 'Không kèm mật khẩu')
    expect(h.startsWith('<!doctype html>')).toBe(true)
    expect(h).toContain('Phiếu &lt;M100&gt;')
    expect(h).toContain('a&lt;b')
    expect(h).not.toContain('bi-mat-123')
  })
  // RS-21: iframe srcdoc kế thừa CSP của trang (style-src 'self', không 'unsafe-inline') → khối <style> nội tuyến bị chặn, phiếu in mất định dạng.
  it('RS-21: định dạng phiếu lấy từ tệp tĩnh cùng tên miền, không dùng <style> / style="" nội tuyến', () => {
    const h = phieuHtml('Phiếu', groups, 'chân')
    expect(h).not.toMatch(/<style|style=/i)
    expect(h).toContain(`<link rel="stylesheet" href="${coSo('phieu-in.css')}">`)
    const css = fs.readFileSync(new URL('../public/phieu-in.css', import.meta.url), 'utf8')
    for (const sel of ['body', 'h1', 'h2', 'table', 'th', 'code', '.h', '.f']) expect(css).toContain(sel + '{')
  })
})

describe('5.1 – Tự kiểm tra: Có số liệu / Gán cảm biến', () => {
  const loggers = [{ dataloggerId: 'd1', channels: [
    { code: '2', pointId: null, raw: [{ dimension: 'frequency', value: null, unit: 'Hz', at: null }] },
    { code: '1', pointId: null, raw: [{ dimension: 'frequency', value: 2800, unit: 'Hz', at: '2026-12-20T00:25:00Z' }, { dimension: 'temperature', value: 25, unit: '°C', at: '2026-12-20T00:24:00Z' }] },
    { code: '3', pointId: 'p3', raw: [{ dimension: 'frequency', value: 2700, unit: 'Hz', at: '2026-12-20T00:20:00Z' }] },
  ] }]
  it('đếm kênh có số liệu, lần cuối + kênh, kênh chưa gán', () => {
    const t = tomTatKenh(loggers)
    expect(t.kenhCoSo).toBe(2)
    expect(t.lanCuoi).toBe('2026-12-20T00:25:00Z')
    expect(t.kenhCuoi).toBe('1')
    expect(t.daGan).toBe(1)
    expect(t.chuaGan).toEqual([{ dataloggerId: 'd1', code: '1' }])
  })
  it('kênh đã gửi duyệt không còn tính là chưa gán', () => {
    expect(tomTatKenh(loggers, new Set([khoaKenh('d1', '1')])).chuaGan).toEqual([])
  })
  it('datalogger theo thiết bị truyền tin', () => {
    const ls = [{ id: 'a', connection: { gatewayId: 'g1' } }, { id: 'b', connection: { via: 'COLLECTOR' } }, { id: 'c', connection: null }]
    expect(quaThietBi(ls, 'GATEWAY', 'g1').map(x => x.id)).toEqual(['a'])
    expect(quaThietBi(ls, 'COLLECTOR', 'm1').map(x => x.id)).toEqual(['b', 'c'])
  })
})
