import { chepKhungKetQua } from '../chepketqua'
import { useCallback, useEffect, useRef, useState } from 'react'
import { Icon } from '../icons'
import { cleanNum, fold, readTextFile, readXlsx, smartPaste, splitCells, tidyRows, toCsv, toNum, toTsv, type ColSpec, type PasteResult, type SheetData } from './sheet'

/**
 * Bảng nhập kiểu Excel cho Tools (chủ dự án 28/11/2026): dán thông minh (nhận cột theo tiêu đề, bỏ STT/tiêu đề, chuẩn hóa số),
 * kéo thả / chọn tệp .xlsx .csv .txt, chọn nhiều ô (kéo chuột, Shift + mũi tên) để copy / cắt / xóa / điền, mũi tên – Enter – Tab như Excel,
 * chèn / xóa dòng, hoàn tác – làm lại (Ctrl+Z / Ctrl+Y), gợi ý tên điểm, tô đỏ ô sai kèm lý do. Từ điển vi/en riêng (CO_TU_DIEN_RIENG).
 */
const T = {
  vi: {
    paste: 'Dán', file: 'Nhập tệp', template: 'Tải mẫu', export: 'Xuất CSV', insert: 'Chèn dòng', del: 'Xóa dòng', undo: 'Hoàn tác', redo: 'Làm lại', clear: 'Xóa bảng',
    more: '+ 20 dòng', drop: 'Thả tệp Excel (.xlsx), .csv, .txt vào đây',
    pasted: (n: number, how: string, skip: number) => `Đã nhập ${n} dòng${how ? ' · nhận cột theo tiêu đề: ' + how : ''}${skip ? ` · bỏ ${skip} dòng tiêu đề / trống` : ''}.`,
    replaced: 'Đã thay toàn bộ bảng bằng số liệu vừa dán (Ctrl+Z để hoàn tác).',
    filled: (n: number) => `Đã điền ${n} ô.`, cleared: (n: number) => `Đã xóa ${n} ô.`, copied: (n: number) => `Đã copy ${n} ô (dán được vào Excel).`,
    fileErr: 'Không đọc được tệp – dùng .xlsx, .csv hoặc .txt.', clipErr: 'Trình duyệt chưa cho đọc clipboard – bấm vào một ô rồi nhấn Ctrl+V.',
    sheetUsed: (s: string) => `Trang tính "${s}"`, tips: 'Mẹo: Ctrl+V dán khối từ Excel/Word/PDF · kéo chuột hoặc Shift+mũi tên để chọn nhiều ô · Delete xóa · Ctrl+Z hoàn tác.',
  },
  en: {
    paste: 'Paste', file: 'Import file', template: 'Template', export: 'Export CSV', insert: 'Insert row', del: 'Delete rows', undo: 'Undo', redo: 'Redo', clear: 'Clear table',
    more: '+ 20 rows', drop: 'Drop an Excel (.xlsx), .csv or .txt file here',
    pasted: (n: number, how: string, skip: number) => `Imported ${n} rows${how ? ' · columns matched by header: ' + how : ''}${skip ? ` · skipped ${skip} header / empty rows` : ''}.`,
    replaced: 'The whole table was replaced by the pasted data (Ctrl+Z to undo).',
    filled: (n: number) => `Filled ${n} cells.`, cleared: (n: number) => `Cleared ${n} cells.`, copied: (n: number) => `Copied ${n} cells (paste into Excel).`,
    fileErr: 'Cannot read the file – use .xlsx, .csv or .txt.', clipErr: 'The browser does not allow reading the clipboard – click a cell and press Ctrl+V.',
    sheetUsed: (s: string) => `Sheet "${s}"`, tips: 'Tip: Ctrl+V pastes a block from Excel/Word/PDF · drag or Shift+arrows to select cells · Delete clears · Ctrl+Z undoes.',
  },
}

interface Pos { r: number; c: number }

export function SheetGrid({ id, cols, rows, setRows, lang, issues, suggest, minRows = 15, example, sheetHint, onWorkbook, autoWidth, preview, onCells, jumpTo, bar = true, hlRows }: {
  id: string; cols: ColSpec[]; rows: string[][]; setRows: (r: string[][]) => void; lang: string
  /** Lỗi theo ô: khóa "r-c" → lý do (tô đỏ + chú thích). */
  issues?: Map<string, string>
  /** Tên điểm đã có – gợi ý khi gõ ở cột chữ. */
  suggest?: string[]
  minRows?: number
  example?: string[][]
  /** Tên trang tính nên lấy khi nhập .xlsx nhiều trang. */
  sheetHint?: RegExp
  /** Tệp .xlsx nhiều trang: trả true nếu nơi gọi đã tự phân bổ các trang vào các bảng. */
  onWorkbook?: (sheets: SheetData[]) => boolean
  /** Bảng không cố định số cột (tuyến kiểm tra khép): dán bao nhiêu cột giữ bấy nhiêu; nơi gọi tự thêm cột hiển thị. */
  autoWidth?: boolean
  /** Cột chỉ đọc cuối bảng – giá trị hệ thống hiểu được từ dòng (vd. góc 51°52′07″ đọc từ "515207"). */
  preview?: { label: string; value: (r: number) => string | undefined }
  /** Bảng có tiêu đề động (vd. các kỳ đo theo ngày): nhận ô đã tách khi dán / nhập tệp, tự đọc dòng tiêu đề; trả các dòng dữ liệu theo vị trí cột, hoặc null để dán thông minh như thường. */
  onCells?: (cells: string[][]) => string[][] | null
  /** Nhảy tới ô (kiểm tra trước bình sai – 03/12/2026): đổi n để nhảy lại cùng ô. */
  jumpTo?: { r: number; c: number; n: number }
  /** GD-v3 6.2: false = ẩn thanh lệnh (nơi gọi tự đặt «Dán từ Excel» / «Mở tệp mẫu» trên tiêu đề khung); Ctrl+V, kéo thả tệp vẫn dùng được. */
  bar?: boolean
  /** GD-v3 6.2: dòng tô sáng (trị đo liên quan điểm đang chọn trên sơ đồ lưới). */
  hlRows?: ReadonlySet<number>
}) {
  const L = lang === 'en' ? T.en : T.vi
  const [extra, setExtra] = useState(0)
  const [anchor, setAnchorS] = useState<Pos | null>(null)
  const [focus, setFocusS] = useState<Pos | null>(null)
  // vị trí tức thời (sự kiện phím liên tiếp trong cùng một nhịp vẽ không được đọc trạng thái cũ)
  const aRef = useRef<Pos | null>(null), fRef = useRef<Pos | null>(null)
  const setAnchor = (p: Pos | null) => { aRef.current = p; setAnchorS(p) }
  const setFocus = (p: Pos | null) => { fRef.current = p; setFocusS(p) }
  const [info, setInfo] = useState<string>('')
  const wrapRef = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (!jumpTo) return
    setAnchor({ r: jumpTo.r, c: jumpTo.c }); setFocus({ r: jumpTo.r, c: jumpTo.c })
    const tr = wrapRef.current?.querySelectorAll('tbody tr')[jumpTo.r] as HTMLElement | undefined
    tr?.scrollIntoView({ block: 'center', behavior: 'smooth' })
  }, [jumpTo?.n]) // eslint-disable-line react-hooks/exhaustive-deps
  const [drag, setDrag] = useState(false)
  const past = useRef<string[][][]>([]); const future = useRef<string[][][]>([]); const lastCell = useRef('')
  const fileRef = useRef<HTMLInputElement>(null)
  const n = Math.max(minRows, rows.length + 5) + extra
  const width = cols.length

  const tidy = useCallback((r: string[][], wide?: boolean) =>
    autoWidth ? tidyRows(r.map(a => a.map(v => v ?? '')), 0, true) : tidyRows(r, cols.length, !!wide), [cols, autoWidth])
  const parse = (text: string, cs: ColSpec[]): PasteResult => {
    if (autoWidth) return { rows: splitCells(text).cells, mapped: [], skipped: 0, delimiter: '' }
    if (onCells && cs.length === cols.length) {
      const sp = splitCells(text); const got = onCells(sp.cells)
      // TR-04: trang có thể mở thêm cột (vd. kỳ đo) – cột vượt lưới hiện tại theo kiểu cột cuối, KHÔNG bị cắt (wide)
      const kindAt = (j: number) => (cols[j] ?? cols[cols.length - 1])?.kind
      if (got) return { rows: got.map(r => r.map((v, j) => kindAt(j) && kindAt(j) !== 'text' && kindAt(j) !== 'angle' && Number.isFinite(toNum(v)) ? cleanNum(v) : (v ?? '').trim())), mapped: [], skipped: sp.cells.length - got.length, delimiter: sp.delimiter, wide: true }
    }
    return smartPaste(text, cs)
  }
  /** Ghi thay đổi (lưu bản cũ để hoàn tác). coalesce: gõ liên tục trong cùng một ô = một bước hoàn tác. */
  const commit = useCallback((next: string[][], coalesce?: string, wide?: boolean) => {
    if (!coalesce || coalesce !== lastCell.current) { past.current.push(rows); if (past.current.length > 100) past.current.shift(); future.current = [] }
    lastCell.current = coalesce ?? ''
    setRows(tidy(next, wide))
  }, [rows, setRows, tidy])
  const undo = () => { const p = past.current.pop(); if (!p) return; future.current.push(rows); lastCell.current = ''; setRows(p) }
  const redo = () => { const f = future.current.pop(); if (!f) return; past.current.push(rows); lastCell.current = ''; setRows(f) }

  const copyRows = () => rows.map(a => [...a])
  const put = (base: string[][], r: number, c: number, v: string) => { while (base.length <= r) base.push(cols.map(() => '')); while (base[r].length <= c) base[r].push(''); base[r][c] = v }
  const sel = anchor && focus ? { r0: Math.min(anchor.r, focus.r), r1: Math.max(anchor.r, focus.r), c0: Math.min(anchor.c, focus.c), c1: Math.max(anchor.c, focus.c) } : null
  const selCount = sel ? (sel.r1 - sel.r0 + 1) * (sel.c1 - sel.c0 + 1) : 0
  const inSel = (r: number, c: number) => !!sel && r >= sel.r0 && r <= sel.r1 && c >= sel.c0 && c <= sel.c1

  const cell = (r: number, c: number) => document.querySelector(`[data-cell="${id}-${r}-${c}"]`) as HTMLInputElement | null
  /** Đang di chuyển bằng phím (Shift + mũi tên giữ điểm neo) – sự kiện focus của ô mới không được đặt lại vùng chọn. */
  const moving = useRef(false)
  const go = (r: number, c: number, extend = false) => {
    const rr = Math.max(0, Math.min(n - 1, r)), cc = Math.max(0, Math.min(width - 1, c))
    setFocus({ r: rr, c: cc }); if (!extend) setAnchor({ r: rr, c: cc })
    moving.current = true
    cell(rr, cc)?.focus()
    moving.current = false
  }

  /** Dán văn bản tại ô (r, c): khối nhiều ô → dán thông minh; một giá trị + vùng chọn nhiều ô → điền cả vùng. */
  const pasteText = (text: string, at: Pos) => {
    const single = !text.includes('\t') && !/\n./.test(text.trim())
    if (single && selCount > 1 && sel) {
      const next = copyRows()
      for (let r = sel.r0; r <= sel.r1; r++) for (let c = sel.c0; c <= sel.c1; c++) put(next, r, c, text.trim())
      commit(next); setInfo(L.filled(selCount)); return true
    }
    if (single) {
      // một ô số: chuẩn hóa như khi dán khối ("1.234,5" → 1234.5)
      const col = cols[at.c]; const v = text.trim()
      if (col && col.kind !== 'text' && col.kind !== 'angle' && Number.isFinite(toNum(v))) { const next = copyRows(); put(next, at.r, at.c, cleanNum(v)); commit(next); return true }
      return false
    }
    const res = parse(text, at.c === 0 ? cols : cols.slice(at.c))
    // dán cả bảng (nhiều dòng) vào ô đầu tiên → THAY toàn bộ bảng: không để sót dòng cũ ở dưới
    const whole = at.r === 0 && at.c === 0 && res.rows.length > 1
    const next = whole ? [] : copyRows()
    res.rows.forEach((row, i) => row.forEach((v, j) => { if (autoWidth || res.wide || at.c + j < width) put(next, at.r + i, at.c + j, v) }))
    commit(next, undefined, res.wide)
    setInfo(L.pasted(res.rows.length, res.mapped.join(', '), res.skipped) + (whole && rows.length > res.rows.length ? ' ' + L.replaced : ''))
    setAnchor({ r: at.r, c: at.c }); setFocus({ r: at.r + Math.max(0, res.rows.length - 1), c: Math.min(width - 1, at.c + Math.max(0, (res.rows[0]?.length ?? 1) - 1)) })
    return true
  }

  const loadCells = (cells: string[][], label: string) => {
    const res = parse(toTsv(cells), cols)
    commit(res.rows, undefined, res.wide)
    setInfo((label ? label + ' · ' : '') + L.pasted(res.rows.length, res.mapped.join(', '), res.skipped))
  }
  const importFile = async (f: File) => {
    try {
      if (/\.xlsx$/i.test(f.name)) {
        const sheets = (await readXlsx(f)).filter(s => s.cells.length > 0)
        if (sheets.length === 0) throw new Error('empty')
        if (sheets.length > 1 && onWorkbook?.(sheets)) return
        const pick = sheets.find(s => sheetHint?.test(fold(s.name))) ?? sheets[0]
        loadCells(pick.cells, sheets.length > 1 ? L.sheetUsed(pick.name) : '')
      } else {
        const text = await readTextFile(f)
        const res = parse(text, cols)
        commit(res.rows, undefined, res.wide)
        setInfo(L.pasted(res.rows.length, res.mapped.join(', '), res.skipped))
      }
    } catch { setInfo(L.fileErr) }
  }
  const download = (blob: Blob, name: string) => { const u = URL.createObjectURL(blob); const a = document.createElement('a'); a.href = u; a.download = name; a.click(); setTimeout(() => URL.revokeObjectURL(u), 1000) }

  const clearSel = () => {
    if (!sel) return
    const next = copyRows()
    for (let r = sel.r0; r <= Math.min(sel.r1, next.length - 1); r++) for (let c = sel.c0; c <= sel.c1; c++) next[r][c] = ''
    commit(next); setInfo(L.cleared(selCount))
  }
  const selText = () => {
    if (!sel) return ''
    const out: string[][] = []
    for (let r = sel.r0; r <= sel.r1; r++) { const row: string[] = []; for (let c = sel.c0; c <= sel.c1; c++) row.push(rows[r]?.[c] ?? ''); out.push(row) }
    return toTsv(out)
  }
  const insertRow = () => { const at = focus?.r ?? rows.length; const next = copyRows(); while (next.length < at) next.push(cols.map(() => '')); next.splice(at, 0, cols.map(() => '')); commit(next) }
  const deleteRows = () => { if (!sel) return; const next = copyRows(); next.splice(sel.r0, sel.r1 - sel.r0 + 1); commit(next); go(sel.r0, focus?.c ?? 0) }

  // chuột: kéo để chọn vùng
  const dragging = useRef(false)
  useEffect(() => { const up = () => { dragging.current = false }; window.addEventListener('mouseup', up); return () => window.removeEventListener('mouseup', up) }, [])

  const onKey = (r: number, c: number, e: React.KeyboardEvent<HTMLInputElement>) => {
    const t = e.currentTarget; const ctrl = e.ctrlKey || e.metaKey
    if (ctrl && (e.key === 'z' || e.key === 'Z') && !e.shiftKey) { e.preventDefault(); undo(); return }
    if (ctrl && (e.key === 'y' || ((e.key === 'z' || e.key === 'Z') && e.shiftKey))) { e.preventDefault(); redo(); return }
    if (ctrl && (e.key === 'a' || e.key === 'A') && selCount > 1) { e.preventDefault(); setAnchor({ r: 0, c: 0 }); setFocus({ r: Math.max(0, rows.length - 1), c: width - 1 }); return }
    if ((e.key === 'Delete' || e.key === 'Backspace') && selCount > 1) { e.preventDefault(); clearSel(); return }
    if (e.key === 'Escape') { setAnchor({ r, c }); setFocus({ r, c }); return }
    if (e.key === 'Enter') { e.preventDefault(); go(r + (e.shiftKey ? -1 : 1), c); return }
    if (e.key === 'Tab') { e.preventDefault(); if (e.shiftKey) { if (c > 0) go(r, c - 1); else go(r - 1, width - 1) } else if (c < width - 1) go(r, c + 1); else go(r + 1, 0); return }
    if (e.key === 'ArrowDown') { e.preventDefault(); go((e.shiftKey ? fRef.current?.r ?? r : r) + 1, e.shiftKey ? fRef.current?.c ?? c : c, e.shiftKey); return }
    if (e.key === 'ArrowUp') { e.preventDefault(); go((e.shiftKey ? fRef.current?.r ?? r : r) - 1, e.shiftKey ? fRef.current?.c ?? c : c, e.shiftKey); return }
    const atStart = t.selectionStart === 0 && t.selectionEnd === 0, atEnd = t.selectionStart === t.value.length && t.selectionEnd === t.value.length
    if (e.key === 'ArrowLeft' && (atStart || e.shiftKey)) { e.preventDefault(); go(e.shiftKey ? fRef.current?.r ?? r : r, (e.shiftKey ? fRef.current?.c ?? c : c) - 1, e.shiftKey); return }
    if (e.key === 'ArrowRight' && (atEnd || e.shiftKey)) { e.preventDefault(); go(e.shiftKey ? fRef.current?.r ?? r : r, (e.shiftKey ? fRef.current?.c ?? c : c) + 1, e.shiftKey); return }
  }

  const listId = `dl-${id}`
  return <div className={"sg" + (drag ? " sg-drag" : "")} data-drop={L.drop}
    onDragOver={e => { if (e.dataTransfer.types.includes('Files')) { e.preventDefault(); setDrag(true) } }} onDragLeave={() => setDrag(false)}
    onDrop={e => { e.preventDefault(); setDrag(false); const f = e.dataTransfer.files[0]; if (f) void importFile(f) }}
    onCopy={e => { if (selCount > 1) { e.preventDefault(); e.clipboardData.setData('text/plain', selText()); setInfo(L.copied(selCount)) } }}
    onCut={e => { if (selCount > 1) { e.preventDefault(); e.clipboardData.setData('text/plain', selText()); clearSel() } }}>
    {bar && <div className="sg-bar">
      <button type="button" className="small" onClick={async () => {
        try { const txt = await navigator.clipboard.readText(); if (!pasteText(txt, focus ?? { r: rows.length, c: 0 })) pasteText(txt + '\n', focus ?? { r: rows.length, c: 0 }) } catch { setInfo(L.clipErr) }
      }}><Icon name="ClipboardPaste" size={14} />{L.paste}</button>
      <button type="button" className="small" onClick={() => fileRef.current?.click()}><Icon name="Folder" size={14} />{L.file}</button>
      <input ref={fileRef} type="file" accept=".xlsx,.csv,.txt,.tsv" hidden onChange={e => { const f = e.target.files?.[0]; if (f) void importFile(f); e.target.value = '' }} />
      <button type="button" className="small" onClick={() => download(toCsv(cols.map(c => c.label), example ?? []), `mau-${id}.csv`)}><Icon name="FileSpreadsheet" size={14} />{L.template}</button>
      <button type="button" className="small" disabled={rows.length === 0} onClick={() => download(toCsv(cols.map(c => c.label), rows), `so-lieu-${id}.csv`)}><Icon name="Download" size={14} />{L.export}</button>
      <span className="sg-sep" />
      <button type="button" className="small" onClick={insertRow}>{L.insert}</button>
      <button type="button" className="small" disabled={!sel} onClick={deleteRows}>{L.del}</button>
      <button type="button" className="small" disabled={past.current.length === 0} onClick={undo} title="Ctrl+Z">{L.undo}</button>
      <button type="button" className="small" disabled={future.current.length === 0} onClick={redo} title="Ctrl+Y">{L.redo}</button>
      <span className="grow" />
      <button type="button" className="small danger" disabled={rows.length === 0} onClick={() => { commit([]); setInfo('') }}>{L.clear}</button>
    </div>}
    {info && <div className="sg-info" role="status">{info}</div>}
    {suggest && <datalist id={listId}>{suggest.slice(0, 2000).map(s => <option key={s} value={s} />)}</datalist>}
    <div className="sg-wrap" ref={wrapRef}>
      <table className="sg-table">
        <thead><tr><th className="sg-n">#</th>{cols.map((c, j) => <th key={c.key + j} className={c.kind !== 'text' ? 'num' : ''}>{c.label}</th>)}{preview && <th className="sg-pv">{preview.label}</th>}</tr></thead>
        <tbody>{Array.from({ length: n }, (_, r) => <tr key={r} className={(focus?.r === r ? 'sg-cur' : '') + (hlRows?.has(r) ? ' sg-hl' : '')}>
          <td className="sg-n" onMouseDown={e => { e.preventDefault(); setAnchor({ r, c: 0 }); setFocus({ r, c: width - 1 }) }}>{r + 1}</td>
          {cols.map((col, c) => {
            const bad = issues?.get(`${r}-${c}`)
            return <td key={c} className={(inSel(r, c) && selCount > 1 ? 'sg-sel ' : '') + (bad ? 'sg-bad' : '')} title={bad}
              onMouseDown={e => { if (e.shiftKey) { e.preventDefault(); setFocus({ r, c }) } else { dragging.current = true; setAnchor({ r, c }); setFocus({ r, c }) } }}
              onMouseEnter={() => { if (dragging.current) setFocus({ r, c }) }}>
              <input data-cell={`${id}-${r}-${c}`} className={col.kind !== 'text' ? 'num' : ''} value={rows[r]?.[c] ?? ''} spellCheck={false} autoComplete="off"
                list={col.kind === 'text' && suggest ? listId : undefined} inputMode={col.kind === 'text' || col.kind === 'angle' ? 'text' : 'decimal'} aria-invalid={!!bad}
                onFocus={() => { if (!moving.current && !dragging.current && !(fRef.current?.r === r && fRef.current?.c === c)) { setAnchor({ r, c }); setFocus({ r, c }) } }}
                onChange={e => { const next = copyRows(); put(next, r, c, e.target.value); commit(next, `${r}-${c}`) }}
                onPaste={e => { if (pasteText(e.clipboardData.getData('text'), { r, c })) e.preventDefault() }}
                onKeyDown={e => onKey(r, c, e)} />
            </td>
          })}{preview && <td className="sg-pv">{r < rows.length ? preview.value(r) ?? '' : ''}</td>}</tr>)}</tbody>
      </table>
      <button type="button" className="small sg-more" onClick={() => setExtra(extra + 20)}>{L.more}</button>
    </div>
    <p className="muted small sg-tips">{drag ? L.drop : L.tips}</p>
  </div>
}

/** GD-6 (hồ sơ giao diện v3 – 6.1/6.2): «Chép kết quả» dùng chung – chép tiêu đề, chỉ số và mọi bảng của khung kết quả (.tl-panel) để dán vào Excel. */
export function CopyResult({ lang }: { lang: string }) {
  const [ok, setOk] = useState<boolean | null>(null)
  const ref = useRef<HTMLButtonElement>(null)
  const en = lang === 'en'
  return <button ref={ref} type="button" className="small" onClick={async () => {
    const p = ref.current?.closest('.tl-panel'); const r = p ? await chepKhungKetQua(p) : false
    setOk(r); setTimeout(() => setOk(null), 2000)
  }}><Icon name="Copy" size={14} />{ok === true ? (en ? 'Copied' : 'Đã chép') : ok === false ? (en ? 'Copy failed' : 'Chưa chép được') : (en ? 'Copy results' : 'Chép kết quả')}</button>
}
