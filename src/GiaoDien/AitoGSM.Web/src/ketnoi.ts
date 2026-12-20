// GD-v3 5.1 – Kết nối thiết bị: logic thuần (thanh 4 bước, phiếu chép / in không kèm mật khẩu, tóm tắt kênh cho «Tự kiểm tra») – test ketnoi.test.ts.
import { coSoLieu, khoaKenh, soKenh, type KenhVao } from './kenh'

/** Thanh 4 bước: Chọn thiết bị · Phiếu cài đặt · Tự kiểm tra · Gán cảm biến. */
export interface TinhTrangBuoc { done: [boolean, boolean, boolean, boolean]; hienTai: 1 | 2 | 3 | 4 }

/**
 * Bước 1 xong khi đã chọn thiết bị; bước 2 xong khi gateway đã nối máy chủ (phiếu đã cài đúng);
 * bước 3 xong khi thấy datalogger VÀ có số liệu; bước 4 xong khi không còn kênh có số liệu chưa gán (và đã có ít nhất một cảm biến).
 * Bước đang làm = bước đầu tiên chưa xong (xong hết → 4).
 */
export function buocKetNoi(x: { chon: boolean; gatewayOk: boolean; loggerOk: boolean; dataOk: boolean; chuaGan: number; daGan: number }): TinhTrangBuoc {
  const d1 = x.chon
  const d2 = d1 && x.gatewayOk
  const d3 = d2 && x.loggerOk && x.dataOk
  const d4 = d3 && x.chuaGan === 0 && x.daGan > 0
  const done: TinhTrangBuoc['done'] = [d1, d2, d3, d4]
  const i = done.indexOf(false)
  return { done, hienTai: (i < 0 ? 4 : i + 1) as TinhTrangBuoc['hienTai'] }
}

/** Một dòng phiếu: tên ô đúng như trên thiết bị · giá trị; secret = mật khẩu (không bao giờ vào bản chép / bản in). */
export interface DongPhieu { label: string; value: string; secret?: boolean; hint?: string; /** ô quan trọng nhất (★) */ star?: boolean }
export interface NhomPhieu { title: string; rows: readonly DongPhieu[] }

/** «Chép cả phiếu» dạng chữ (dán Telegram / Zalo) – KHÔNG kèm mật khẩu. */
export function phieuChu(title: string, groups: readonly NhomPhieu[]): string {
  const out = [title]
  for (const g of groups) {
    const rows = g.rows.filter(r => !r.secret)
    if (rows.length === 0) continue
    out.push('', g.title.toUpperCase(), ...rows.map(r => `${r.label}: ${r.value}`))
  }
  return out.join('\n')
}

const esc = (s: string) => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;')

/** Tờ in riêng (In phiếu / Thông số cho kỹ thuật viên): tài liệu HTML độc lập, chỉ có phiếu – KHÔNG kèm mật khẩu. */
export function phieuHtml(title: string, groups: readonly NhomPhieu[], foot?: string, lang = 'vi'): string {
  const body = groups.map(g => {
    const rows = g.rows.filter(r => !r.secret)
    if (rows.length === 0) return ''
    return `<h2>${esc(g.title)}</h2><table>${rows.map(r => `<tr><th>${esc(r.label)}</th><td><code>${esc(r.value)}</code>${r.hint ? `<div class="h">${esc(r.hint)}</div>` : ''}</td></tr>`).join('')}</table>`
  }).join('')
  const css = 'body{font:13px/1.45 system-ui,sans-serif;color:#0C1E33;margin:16mm}h1{font-size:18px;margin:0 0 10px}h2{font-size:12px;letter-spacing:.06em;text-transform:uppercase;margin:16px 0 4px;color:#4A5B70}'
    + 'table{border-collapse:collapse;width:100%}th,td{text-align:left;vertical-align:top;padding:5px 8px;border-bottom:1px solid #DCE3EC}th{width:38%;font-weight:600}code{font:12.5px ui-monospace,Consolas,monospace}.h{color:#4A5B70;font-size:11.5px}.f{margin-top:14px;color:#4A5B70;font-size:11.5px}'
  return `<!doctype html><html lang="${lang}"><head><meta charset="utf-8"><title>${esc(title)}</title><style>${css}</style></head><body><h1>${esc(title)}</h1>${body}${foot ? `<p class="f">${esc(foot)}</p>` : ''}</body></html>`
}

/** Tóm tắt kênh của các datalogger đi qua một thiết bị truyền tin – cho «Tự kiểm tra» (Có số liệu / Gán cảm biến) và «Gán ngay». */
export interface TomTatKenh { kenhCoSo: number; lanCuoi: string | null; kenhCuoi: string | null; daGan: number; chuaGan: { dataloggerId: string; code: string }[] }
export function tomTatKenh(loggers: readonly { dataloggerId: string; channels: readonly KenhVao[] }[], choDuyet: ReadonlySet<string> = new Set()): TomTatKenh {
  let kenhCoSo = 0, daGan = 0, lanCuoi: string | null = null, kenhCuoi: string | null = null
  const chuaGan: TomTatKenh['chuaGan'] = []
  for (const l of loggers) for (const ch of [...l.channels].sort((a, b) => soKenh(a.code) - soKenh(b.code))) {
    if (ch.pointId) daGan++
    if (!coSoLieu(ch)) continue
    kenhCoSo++
    if (!ch.pointId && !choDuyet.has(khoaKenh(l.dataloggerId, ch.code))) chuaGan.push({ dataloggerId: l.dataloggerId, code: ch.code })
    for (const r of ch.raw) if (r.value != null && r.at && (!lanCuoi || Date.parse(r.at) > Date.parse(lanCuoi))) { lanCuoi = r.at; kenhCuoi = ch.code }
  }
  return { kenhCoSo, lanCuoi, kenhCuoi, daGan, chuaGan }
}

/** Datalogger đi qua thiết bị: gateway → connection.gatewayId; máy thu thập → mọi datalogger không qua gateway của dự án. */
export function quaThietBi<T extends { connection?: Record<string, unknown> | null }>(loggers: readonly T[], kind: 'GATEWAY' | 'COLLECTOR', id: string): T[] {
  return loggers.filter(l => kind === 'GATEWAY' ? l.connection?.gatewayId === id : !l.connection?.gatewayId)
}
