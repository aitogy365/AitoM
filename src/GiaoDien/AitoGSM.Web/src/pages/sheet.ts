/**
 * Bảng nhập thông minh (chủ dự án 28/11/2026: "nhập số liệu thật dễ dàng, thông minh, copy từ bên ngoài vào dễ dàng").
 * Hàm thuần – không phụ thuộc giao diện: tách cột khi dán (Excel, Word, PDF, Notepad, báo cáo HHMaps), nhận cột theo tiêu đề
 * (kể cả tiêu đề 2 dòng có ô gộp), bỏ dòng tiêu đề/STT, chuẩn hóa số; đọc tệp .xlsx (giải nén bằng DecompressionStream của trình duyệt), .csv, .txt.
 */

/** angle: góc – giữ nguyên chuỗi người dùng gõ (030814, 51°52′07″…), đọc theo đơn vị ở angle.ts. */
export type ColKind = 'text' | 'num' | 'int' | 'angle'
export interface ColSpec {
  key: string
  label: string
  kind: ColKind
  /** Tên tiêu đề có thể gặp (đã bỏ dấu, chữ thường) – nhận cột khi dán/nhập tệp có dòng tiêu đề. */
  aliases?: RegExp
  /** Cột thường để trống (sai số riêng, ghi chú số) – không tính khi nhận dòng tiêu đề. */
  optional?: boolean
}
export interface PasteResult { rows: string[][]; mapped: string[]; skipped: number; delimiter: string; wide?: boolean }

/** Chuẩn hóa bảng lưới: mỗi dòng đúng <width> cột (keepWide: giữ cột vượt – dữ liệu do trang tự xếp, vd. thêm kỳ đo – TR-04); bỏ dòng trống cuối. */
export function tidyRows(r: string[][], width: number, keepWide: boolean): string[][] {
  const x = r.map(a => Array.from({ length: keepWide ? Math.max(width, a.length) : width }, (_, j) => a[j] ?? ''))
  while (x.length && x[x.length - 1].every(v => !v.trim())) x.pop()
  return x
}

const TAB = '\t'
const NBSP = /[  ]/g

/** Bỏ dấu tiếng Việt + chữ thường – so tiêu đề. */
export const fold = (s: string) => s.normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/[đĐ]/g, 'd').toLowerCase().replace(/\s+/g, ' ').trim()

/**
 * Số từ chuỗi người dùng: "1,234" (thập phân kiểu Việt), "1.234,56", "1,234.56", "− 0.05", "12.5 mm", "(3)", khoảng trắng hẹp.
 * Trả NaN nếu không phải số.
 */
export function toNum(raw: string): number {
  let t = (raw ?? '').replace(/[−‒–—]/g, '-').replace(NBSP, '').replace(/[\s']/g, '')
  t = t.replace(/(mm|cm|km|m|tr|trạm|tram)$/i, '')
  if (/^\(.*\)$/.test(t)) t = '-' + t.slice(1, -1)
  if (t === '' || t === '-' || t === '+') return NaN
  const c = t.lastIndexOf(','), d = t.lastIndexOf('.')
  if (c >= 0 && d >= 0) t = c > d ? t.replace(/\./g, '').replace(',', '.') : t.replace(/,/g, '')
  else if (c >= 0) t = (t.match(/,/g)!.length > 1) ? t.replace(/,/g, '') : t.replace(',', '.')
  return /^[+-]?(\d+\.?\d*|\.\d+)(e[+-]?\d+)?$/i.test(t) ? Number(t) : NaN
}
/** Số dạng chuẩn để hiển thị lại trong ô (giữ nguyên độ chính xác người dùng nhập). */
export const cleanNum = (raw: string) => { const n = toNum(raw); return Number.isFinite(n) ? String(n) : raw.trim() }

const ARROW = /→|->|=>/

/** Tách các dòng văn bản thành ô: tab → chấm phẩy → dấu "|" (báo cáo dạng bảng) → nhiều khoảng trắng → dấu phẩy; danh sách tuyến "A → B → C". */
export function splitCells(text: string): { cells: string[][]; delimiter: string } {
  let lines = text.replace(/\r\n?/g, '\n').split('\n').map(l => l.replace(NBSP, ' ')).filter(l => l.trim().length > 0)
  if (lines.length === 0) return { cells: [], delimiter: '' }
  // danh sách tuyến "1. Tuyến: A → B → C" (báo cáo HHMaps) hoặc "A -> B -> C"
  if (lines.some(l => ARROW.test(l))) {
    lines = lines.filter(l => ARROW.test(l))
    return {
      cells: lines.map(l => l.replace(/^\s*\d+[.)]?\s*/, '').replace(/^[^:→]*:\s*/, '').split(/\s*(?:→|->|=>)\s*/).map(x => x.trim()).filter(Boolean)),
      delimiter: '→',
    }
  }
  const has = (ch: string) => lines.filter(l => l.includes(ch)).length >= Math.ceil(lines.length * 0.6)
  let delimiter = 'ws'
  if (lines.some(l => l.includes(TAB))) delimiter = TAB
  else if (has(';')) delimiter = ';'
  else if (has('|')) delimiter = '|'
  else if (lines.every(l => l.trim().split(/\s+/).length < 2) && has(',')) delimiter = ','
  // khoảng trắng: nếu mọi dòng tách được bằng ≥ 2 dấu cách (bảng căn cột từ Word/PDF/Notepad) thì tách theo đó – giữ "Mốc ML 01", "23/09/2011 07:30"
  const wide2 = delimiter === 'ws' && lines.every(l => l.trim().split(/\s{2,}/).length >= 2)
  const cells = lines.map(l => {
    const parts = delimiter === 'ws' ? (wide2 ? l.trim().split(/\s{2,}/) : joinDateTime(l.trim().split(/\s+/))) : l.split(delimiter)
    // ô "|TC2" khi bảng vừa có tab vừa có dấu | (báo cáo chuyển từ RTF/Word) → bỏ | thừa
    const c = parts.map(x => x.trim().replace(/^\|+\s*/, '').replace(/\s*\|+$/, '').trim())
    if (delimiter === '|') { while (c.length && c[0] === '') c.shift(); while (c.length && c[c.length - 1] === '') c.pop() }
    return c
  })
  return { cells, delimiter: delimiter === 'ws' ? ' ' : delimiter }
}

/** Ghép lại ngày + giờ (+ SA/CH, AM/PM) bị tách theo dấu cách: "23/09/2011" "07:30" → "23/09/2011 07:30". */
function joinDateTime(parts: string[]): string[] {
  const out: string[] = []
  const isDate = (x: string) => /^\d{1,4}[/.-]\d{1,2}[/.-]\d{1,4}$/.test(x) || /^\d{1,2}[/.-][A-Za-z]{3,9}[/.-]\d{2,4}$/.test(x)
  for (let i = 0; i < parts.length; i++) {
    let v = parts[i]
    if (isDate(v) && /^\d{1,2}:\d{2}(:\d{2})?$/.test(parts[i + 1] ?? '')) {
      v += ' ' + parts[++i]
      if (/^(am|pm|sa|ch)$/i.test(parts[i + 1] ?? '')) v += ' ' + parts[++i]
    }
    out.push(v)
  }
  return out
}

const isNumCol = (c: ColSpec) => c.kind !== 'text'
const looksNumeric = (s: string) => Number.isFinite(toNum(s))
/** Góc có ký hiệu: 51°52'07", 51-52-07.5 – coi như ô số khi nhận dòng tiêu đề. */
const looksDate = (s: string) => /^\s*(\d{1,4}[/.-]\d{1,2}[/.-]\d{1,4}|\d{1,2}[/.\- ][A-Za-zÀ-ỹ]{3,9}[/.\- ]\d{2,4})(\s|T|$)/.test(s)
const looksAngle = (s: string) =>/^\s*\d{1,3}\s*[°º:d-]\s*\d{1,2}/i.test(s)
/** "51" "52" "07.17" do khoảng trắng chia → một ô góc. */
const dmsTriple = (a?: string, b?: string, c?: string) => /^\d{1,3}$/.test(a ?? '') && /^\d{1,2}$/.test(b ?? '') && /^\d{1,2}([.,]\d+)?$/.test(c ?? '')
  && Number(a) < 360 && Number(b) < 60 && Number((c ?? '').replace(',', '.')) < 60

/**
 * Ánh xạ các ô đã tách vào cột của bảng.
 * (1) Có dòng tiêu đề (≤ 3 dòng đầu, ít ô số): ghép các dòng tiêu đề theo cột – dòng ngắn hơn dữ liệu (ô gộp như "Đoạn đo") canh phải –
 *     rồi nhận cột theo tên (bỏ cột thừa như SHC, Trị BS, SSTP). (2) Không có: theo vị trí, tự bỏ cột STT (1, 2, 3…) đứng đầu.
 */
export function mapCells(cells: string[][], cols: ColSpec[]): { rows: string[][]; mapped: string[]; skipped: number } {
  if (cells.length === 0) return { rows: [], mapped: [], skipped: 0 }
  // cột góc: gộp "51 52 07.17" bị tách theo khoảng trắng (cột góc đứng sau các cột tên điểm)
  const ai = cols.findIndex(c => c.kind === 'angle')
  if (ai >= 0) {
    const lead = cols.slice(0, ai).filter(c => c.kind === 'text').length
    cells = cells.map(r => {
      for (let i = lead; i + 2 < r.length + 0 && i <= lead + 1; i++)
        if (dmsTriple(r[i], r[i + 1], r[i + 2])) return [...r.slice(0, i), `${r[i]} ${r[i + 1]} ${r[i + 2]}`, ...r.slice(i + 3)]
      return r
    })
  }
  // ô ngày/giờ (01/03/2024, 2024-03-01 07:30, 15-Mar-24) là ô DỮ LIỆU – dòng có ngày không bao giờ là dòng tiêu đề
  // (lỗi 04/12/2026 thẻ Dự báo lún cố kết: dán riêng cột ngày → mất 3 dòng đầu vì bị coi là tiêu đề)
  const numericCount = (r: string[]) => r.filter(x => x !== '' && (looksNumeric(x) || looksAngle(x) || looksDate(x))).length
  let h = 0
  // dòng tiêu đề = dòng đầu có ít ô số hơn số cột số của bảng (bảng độ cao gốc chỉ 1 cột số; bảng chênh cao 2).
  // Chỉ tính các cột thực sự được dán (khối hẹp hơn bảng, vd. dán riêng cột ngày, không đòi ô số ở cột không có)
  const pastedW = Math.max(0, ...cells.map(r => r.length))
  const need = Math.min(2, cols.slice(0, pastedW).filter(c => isNumCol(c) && !c.optional).length)
  if (need > 0) while (h < Math.min(3, cells.length - 1) && numericCount(cells[h]) < need) h++
  else if (cols.some(c => c.aliases) && cells.length > 1 && cells[0].some(x => cols.some(c => c.aliases?.test(fold(x))))) h = 1
  const head = cells.slice(0, h).filter(r => r.filter(x => x.trim() !== '').length > 1)
  const body = cells.slice(h)
  const widths = body.map(r => r.length).sort((a, b) => a - b)
  const W = widths[Math.floor(widths.length / 2)] ?? 0
  let map: number[] | null = null; let mapped: string[] = []
  if (head.length > 0 && cols.some(c => c.aliases)) {
    const combo = Array.from({ length: Math.max(W, ...head.map(r => r.length)) }, () => '')
    for (const r of head) { const off = Math.max(0, W - r.length); r.forEach((x, i) => { combo[i + off] = (combo[i + off] + ' ' + fold(x)).trim() }) }
    const used = new Set<number>()
    const m = cols.map(c => {
      if (!c.aliases) return -1
      const i = combo.findIndex((x, k) => !used.has(k) && x.length > 0 && c.aliases!.test(x))
      if (i >= 0) used.add(i)
      return i
    })
    if (m.filter(x => x >= 0).length >= Math.min(2, cols.filter(c => c.aliases).length)) {
      // Cột không có aliases (vd. "Chuyển vị (mm)", "Nhiệt độ (°C)" ở thẻ Dự báo – lỗi 29/11/2026: bị bỏ trống khi dán có tiêu đề):
      // khớp theo tên cột (bỏ phần trong ngoặc), không khớp thì lấy cột cùng vị trí nếu chưa dùng.
      const key = (s: string) => fold(s).replace(/\([^)]*\)/g, ' ').replace(/\s+/g, ' ').trim()
      cols.forEach((c, j) => {
        if (m[j] >= 0) return
        const k = key(c.label)
        let i = k ? combo.findIndex((x, q) => !used.has(q) && x.length > 0 && (key(x) === k || key(x).startsWith(k) || k.startsWith(key(x)))) : -1
        if (i < 0 && j < combo.length && !used.has(j)) i = j
        if (i >= 0) { m[j] = i; used.add(i) }
      })
      map = m; mapped = cols.map((c, j) => m[j] >= 0 && c.aliases ? c.label : '').filter(Boolean)
    }
  }
  if (!map) {
    const stt = body.length > 1 && body.slice(0, Math.min(body.length, 20)).every((r, i, a) => /^\d+$/.test(r[0] ?? '') && (i === 0 || Number(r[0]) === Number(a[i - 1][0]) + 1))
    // chỉ bỏ cột STT khi bảng dán THỪA một cột – mốc đặt tên 1, 2, 3… không bị xóa nhầm
    const shift = stt && W > cols.length ? 1 : 0
    map = cols.map((_, j) => j + shift)
  }
  let skipped = h
  const rows: string[][] = []
  for (const r of body) {
    const out = cols.map((c, j) => { const v = map![j] >= 0 ? (r[map![j]] ?? '') : ''; return c.kind !== 'angle' && isNumCol(c) && looksNumeric(v) ? cleanNum(v) : v.trim() })
    if (out.every(v => v === '')) { skipped++; continue }
    rows.push(out)
  }
  return { rows, mapped, skipped }
}

/** Dán: tách + ánh xạ. */
export function smartPaste(text: string, cols: ColSpec[]): PasteResult {
  const { cells, delimiter } = splitCells(text)
  const r = mapCells(cells, cols)
  return { ...r, delimiter }
}

/** Ghép bảng thành văn bản tab (copy ra Excel). */
export const toTsv = (rows: string[][]) => rows.map(r => r.join(TAB)).join('\n')
/** CSV có BOM UTF-8 để Excel mở đúng tiếng Việt. */
export function toCsv(header: string[], rows: string[][]): Blob {
  const q = (s: string) => /[",;\n]/.test(s) ? `"${s.replace(/"/g, '""')}"` : s
  return new Blob(['﻿' + [header, ...rows].map(r => r.map(q).join(',')).join('\r\n')], { type: 'text/csv;charset=utf-8' })
}
/** CSV/TXT → văn bản (UTF-8, nếu hỏng thì Windows-1258/1252 – tệp Excel cũ ở Việt Nam). */
export async function readTextFile(f: File): Promise<string> {
  const buf = await f.arrayBuffer()
  const utf = new TextDecoder('utf-8', { fatal: false }).decode(buf)
  if (!utf.includes('�')) return utf.replace(/^﻿/, '')
  for (const enc of ['windows-1258', 'windows-1252']) { try { return new TextDecoder(enc).decode(buf) } catch { /* thử mã khác */ } }
  return utf
}

// ---------------------------------------------------------------- đọc .xlsx không cần thư viện
export interface SheetData { name: string; cells: string[][] }

async function inflate(data: Uint8Array): Promise<Uint8Array> {
  const ds = new DecompressionStream('deflate-raw')
  const stream = new Blob([data as BlobPart]).stream().pipeThrough(ds)
  return new Uint8Array(await new Response(stream).arrayBuffer())
}

/** Đọc mục lục ZIP (End of Central Directory) → tên tệp → nội dung đã giải nén. */
async function unzip(buf: ArrayBuffer, want: (name: string) => boolean): Promise<Map<string, string>> {
  const v = new DataView(buf); const u8 = new Uint8Array(buf); const out = new Map<string, string>()
  let eocd = -1
  for (let i = buf.byteLength - 22; i >= Math.max(0, buf.byteLength - 66000); i--) if (v.getUint32(i, true) === 0x06054b50) { eocd = i; break }
  if (eocd < 0) throw new Error('ZIP')
  const count = v.getUint16(eocd + 10, true); let p = v.getUint32(eocd + 16, true)
  const dec = new TextDecoder('utf-8')
  for (let k = 0; k < count; k++) {
    if (v.getUint32(p, true) !== 0x02014b50) break
    const method = v.getUint16(p + 10, true), csize = v.getUint32(p + 20, true)
    const nlen = v.getUint16(p + 28, true), elen = v.getUint16(p + 30, true), clen = v.getUint16(p + 32, true), off = v.getUint32(p + 42, true)
    const name = dec.decode(u8.subarray(p + 46, p + 46 + nlen))
    p += 46 + nlen + elen + clen
    if (!want(name)) continue
    const lnlen = v.getUint16(off + 26, true), lelen = v.getUint16(off + 28, true)
    const raw = u8.subarray(off + 30 + lnlen + lelen, off + 30 + lnlen + lelen + csize)
    out.set(name, dec.decode(method === 0 ? raw : await inflate(raw)))
  }
  return out
}

const colIndex = (ref: string) => { let n = 0; for (const ch of ref.replace(/\d+/g, '')) n = n * 26 + (ch.charCodeAt(0) - 64); return n - 1 }

/** Đọc mọi trang tính của tệp .xlsx (giá trị số giữ nguyên độ chính xác; chuỗi dùng chung; chuỗi trong ô). */
export async function readXlsx(f: File): Promise<SheetData[]> {
  const files = await unzip(await f.arrayBuffer(), n => n === 'xl/workbook.xml' || n === 'xl/sharedStrings.xml' || n === 'xl/_rels/workbook.xml.rels' || /^xl\/worksheets\/sheet\d+\.xml$/.test(n))
  const xml = (s: string | undefined) => s ? new DOMParser().parseFromString(s, 'application/xml') : null
  const shared = [...(xml(files.get('xl/sharedStrings.xml'))?.getElementsByTagName('si') ?? [])].map(si => [...si.getElementsByTagName('t')].map(t => t.textContent ?? '').join(''))
  const rels = new Map([...(xml(files.get('xl/_rels/workbook.xml.rels'))?.getElementsByTagName('Relationship') ?? [])].map(r => [r.getAttribute('Id') ?? '', r.getAttribute('Target') ?? '']))
  const sheets = [...(xml(files.get('xl/workbook.xml'))?.getElementsByTagName('sheet') ?? [])].map(s => ({
    name: s.getAttribute('name') ?? '', target: 'xl/' + (rels.get(s.getAttribute('r:id') ?? '') ?? '').replace(/^\/?xl\//, ''),
  }))
  const list = sheets.length ? sheets : [...files.keys()].filter(n => n.startsWith('xl/worksheets/')).map((n, i) => ({ name: `Sheet${i + 1}`, target: n }))
  return list.map(s => {
    const doc = xml(files.get(s.target))
    const cells: string[][] = []
    for (const row of [...(doc?.getElementsByTagName('row') ?? [])]) {
      const r: string[] = []
      for (const c of [...row.getElementsByTagName('c')]) {
        const idx = colIndex(c.getAttribute('r') ?? 'A'); const t = c.getAttribute('t')
        const vEl = c.getElementsByTagName('v')[0]
        const v = t === 's' ? shared[Number(vEl?.textContent ?? -1)] ?? '' : t === 'inlineStr' ? [...c.getElementsByTagName('t')].map(x => x.textContent ?? '').join('') : vEl?.textContent ?? ''
        while (r.length < idx) r.push('')
        r[idx] = v.trim()
      }
      if (r.some(x => x !== '')) cells.push(r)
    }
    return { name: s.name, cells }
  })
}
