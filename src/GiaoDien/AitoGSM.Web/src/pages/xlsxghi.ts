// GD-v3 6.2 – «Mở tệp mẫu» tải tệp Excel (.xlsx) thật, không cần thư viện (dự án không có gói xlsx): ZIP kiểu «stored» (không nén) + CRC-32,
// ô chuỗi viết trực tiếp (inlineStr), ô số giữ nguyên. Đọc lại được bằng readXlsx (sheet.ts) và mở được bằng Excel / LibreOffice.

export type O = string | number
export type TrangTinh = { name: string; rows: readonly (readonly O[])[] }

const CRC = (() => { const t = new Uint32Array(256); for (let n = 0; n < 256; n++) { let c = n; for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1; t[n] = c >>> 0 } return t })()
export function crc32(b: Uint8Array): number { let c = 0xffffffff; for (let i = 0; i < b.length; i++) c = CRC[(c ^ b[i]) & 0xff] ^ (c >>> 8); return (c ^ 0xffffffff) >>> 0 }

/** ZIP không nén (method 0) – đủ cho tệp mẫu vài KB. */
export function zipStored(files: readonly { name: string; data: Uint8Array }[]): Uint8Array {
  const enc = new TextEncoder(); const parts: Uint8Array[] = []; const central: Uint8Array[] = []; let off = 0
  for (const f of files) {
    const nm = enc.encode(f.name); const crc = crc32(f.data)
    const lh = new DataView(new ArrayBuffer(30))
    lh.setUint32(0, 0x04034b50, true); lh.setUint16(4, 20, true); lh.setUint16(6, 0x0800, true); lh.setUint16(8, 0, true)
    lh.setUint16(10, 0, true); lh.setUint16(12, 0x21, true); lh.setUint32(14, crc, true); lh.setUint32(18, f.data.length, true); lh.setUint32(22, f.data.length, true)
    lh.setUint16(26, nm.length, true); lh.setUint16(28, 0, true)
    parts.push(new Uint8Array(lh.buffer), nm, f.data)
    const ch = new DataView(new ArrayBuffer(46))
    ch.setUint32(0, 0x02014b50, true); ch.setUint16(4, 20, true); ch.setUint16(6, 20, true); ch.setUint16(8, 0x0800, true); ch.setUint16(10, 0, true)
    ch.setUint16(12, 0, true); ch.setUint16(14, 0x21, true); ch.setUint32(16, crc, true); ch.setUint32(20, f.data.length, true); ch.setUint32(24, f.data.length, true)
    ch.setUint16(28, nm.length, true); ch.setUint32(42, off, true)
    central.push(new Uint8Array(ch.buffer), nm)
    off += 30 + nm.length + f.data.length
  }
  const cdSize = central.reduce((s, x) => s + x.length, 0)
  const end = new DataView(new ArrayBuffer(22))
  end.setUint32(0, 0x06054b50, true); end.setUint16(8, files.length, true); end.setUint16(10, files.length, true); end.setUint32(12, cdSize, true); end.setUint32(16, off, true)
  const all = [...parts, ...central, new Uint8Array(end.buffer)]
  const out = new Uint8Array(all.reduce((s, x) => s + x.length, 0)); let p = 0
  for (const a of all) { out.set(a, p); p += a.length }
  return out
}

const esc = (s: string) => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;')
export const tenCot = (c: number) => { let s = ''; let n = c + 1; while (n > 0) { const m = (n - 1) % 26; s = String.fromCharCode(65 + m) + s; n = Math.floor((n - 1) / 26) } return s }

function sheetXml(rows: readonly (readonly O[])[]): string {
  const body = rows.map((r, i) => `<row r="${i + 1}">${r.map((v, j) => {
    const ref = `${tenCot(j)}${i + 1}`
    return typeof v === 'number' && Number.isFinite(v) ? `<c r="${ref}"><v>${v}</v></c>` : `<c r="${ref}" t="inlineStr"><is><t xml:space="preserve">${esc(String(v))}</t></is></c>`
  }).join('')}</row>`).join('')
  return `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>${body}</sheetData></worksheet>`
}

/** Tệp .xlsx nhiều trang tính (tên trang ≤ 31 ký tự, bỏ ký tự cấm). */
export function taoXlsx(sheets: readonly TrangTinh[]): Uint8Array {
  const enc = new TextEncoder()
  const nm = (s: string) => esc(s.replace(/[\\/?*[\]:]/g, ' ').slice(0, 31))
  const ct = `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>${sheets.map((_, i) => `<Override PartName="/xl/worksheets/sheet${i + 1}.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>`).join('')}</Types>`
  const rels = `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>`
  const wb = `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets>${sheets.map((s, i) => `<sheet name="${nm(s.name)}" sheetId="${i + 1}" r:id="rId${i + 1}"/>`).join('')}</sheets></workbook>`
  const wbRels = `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">${sheets.map((_, i) => `<Relationship Id="rId${i + 1}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet${i + 1}.xml"/>`).join('')}</Relationships>`
  return zipStored([
    { name: '[Content_Types].xml', data: enc.encode(ct) }, { name: '_rels/.rels', data: enc.encode(rels) },
    { name: 'xl/workbook.xml', data: enc.encode(wb) }, { name: 'xl/_rels/workbook.xml.rels', data: enc.encode(wbRels) },
    ...sheets.map((s, i) => ({ name: `xl/worksheets/sheet${i + 1}.xml`, data: enc.encode(sheetXml(s.rows)) })),
  ])
}

/**
 * Tệp mẫu bình sai lưới độ cao: trang «Chênh cao đo» (Từ · Đến · Δh (m) · L (km) hoặc số trạm) và trang «Điểm gốc» (Điểm · H (m)).
 * Tên trang khớp bộ nhận trang khi nhập lại tệp (onWorkbook: /chenh cao/, /diem goc/). Số liệu minh họa = bộ kiểm tra số học 16/12 (hồ sơ v3 trang 56).
 */
export function mauLuoiDoCao(lang: 'vi' | 'en'): TrangTinh[] {
  const en = lang === 'en'
  const obs: [string, string, number, number][] = [['A', 'P1', 0.5135, 1.2], ['P1', 'P2', 0.7298, 0.8], ['P2', 'D', 0.7585, 1.5], ['A', 'P2', 1.2422, 2.0],
    ['P1', 'D', 1.4893, 1.7], ['P2', 'P3', -0.412, 0.9], ['P3', 'D', 1.1702, 1.1]]
  return [
    { name: en ? 'Height differences' : 'Chênh cao đo', rows: [[en ? 'From' : 'Từ', en ? 'To' : 'Đến', 'Δh (m)', en ? 'L (km) or stations' : 'L (km) hoặc số trạm'], ...obs] },
    { name: en ? 'Reference points' : 'Điểm gốc', rows: [[en ? 'Point' : 'Điểm', 'H (m)'], ['A', 100], ['D', 102]] },
  ]
}
