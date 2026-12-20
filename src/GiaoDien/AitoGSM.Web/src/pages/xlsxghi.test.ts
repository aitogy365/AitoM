import { describe, expect, it } from 'vitest'
import { crc32, mauLuoiDoCao, taoXlsx, tenCot } from './xlsxghi'

/** Đọc mục lục ZIP (stored) → tên tệp → nội dung, kiểm CRC từng tệp. */
function docZip(u8: Uint8Array): Map<string, string> {
  const v = new DataView(u8.buffer, u8.byteOffset, u8.byteLength); const out = new Map<string, string>(); const dec = new TextDecoder()
  let eocd = -1; for (let i = u8.length - 22; i >= 0; i--) if (v.getUint32(i, true) === 0x06054b50) { eocd = i; break }
  expect(eocd).toBeGreaterThan(0)
  const count = v.getUint16(eocd + 10, true); let p = v.getUint32(eocd + 16, true)
  for (let k = 0; k < count; k++) {
    expect(v.getUint32(p, true)).toBe(0x02014b50)
    const method = v.getUint16(p + 10, true), crc = v.getUint32(p + 16, true), size = v.getUint32(p + 20, true), nlen = v.getUint16(p + 28, true), off = v.getUint32(p + 42, true)
    const name = dec.decode(u8.subarray(p + 46, p + 46 + nlen)); p += 46 + nlen
    expect(method).toBe(0); expect(v.getUint32(off, true)).toBe(0x04034b50)
    const data = u8.subarray(off + 30 + v.getUint16(off + 26, true), off + 30 + v.getUint16(off + 26, true) + size)
    expect(crc32(data)).toBe(crc)
    out.set(name, dec.decode(data))
  }
  return out
}

describe('GD-v3 6.2 – «Mở tệp mẫu» tải .xlsx thật', () => {
  it('CRC-32 chuẩn', () => { expect(crc32(new TextEncoder().encode('123456789'))).toBe(0xcbf43926) })
  it('tên cột Excel', () => { expect([0, 25, 26, 27, 701].map(tenCot)).toEqual(['A', 'Z', 'AA', 'AB', 'ZZ']) })
  it('tệp mẫu: đủ phần của gói xlsx, hai trang Chênh cao đo + Điểm gốc, đúng cột Từ · Đến · Δh · L', () => {
    const z = docZip(taoXlsx(mauLuoiDoCao('vi')))
    expect([...z.keys()]).toEqual(['[Content_Types].xml', '_rels/.rels', 'xl/workbook.xml', 'xl/_rels/workbook.xml.rels', 'xl/worksheets/sheet1.xml', 'xl/worksheets/sheet2.xml'])
    expect(z.get('xl/workbook.xml')).toContain('name="Chênh cao đo"'); expect(z.get('xl/workbook.xml')).toContain('name="Điểm gốc"')
    const s1 = z.get('xl/worksheets/sheet1.xml')!
    for (const h of ['Từ', 'Đến', 'Δh (m)', 'L (km) hoặc số trạm']) expect(s1).toContain(`<t xml:space="preserve">${h}</t>`)
    expect(s1).toContain('<c r="C2"><v>0.5135</v></c>'); expect(s1).toContain('<c r="C7"><v>-0.412</v></c>')
    expect((s1.match(/<row /g) ?? []).length).toBe(8)
    expect(z.get('xl/worksheets/sheet2.xml')).toContain('<c r="B2"><v>100</v></c>')
  })
  it('ký tự đặc biệt được thoát trong XML', () => {
    const z = docZip(taoXlsx([{ name: 'a/b', rows: [['<x & "y">']] }]))
    expect(z.get('xl/worksheets/sheet1.xml')).toContain('&lt;x &amp; &quot;y&quot;&gt;')
    expect(z.get('xl/workbook.xml')).toContain('name="a b"')
  })
})
