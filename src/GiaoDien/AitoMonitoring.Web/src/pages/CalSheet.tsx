import { useEffect, useRef } from 'react'
import { api, type LibMethodField, type SheetCheckResult } from '../api'
import { msg, tx, type MsgRef } from '../lang/tx'
import { READING_LABEL, type ReadingUnit, type SheetFormula, type SheetTemplate } from '../sheets'
import { Ico, NumField } from '../ui'

/**
 * Tờ phiếu hiệu chuẩn + bảng Check (chủ dự án 29/11/2026): chọn Loại → Hãng → Model là hiện bảng tham số đúng mẫu của hãng; điền xong có bảng Check
 * tính lại bảng số trên phiếu bằng lõi tính thật của máy chủ, báo khớp/lệch và nguyên nhân trước khi sang cảm biến khác.
 */
export interface SheetState {
  unit: ReadingUnit
  basis: 'CALCULATED' | 'APPLIED'
  zero: string
  rows: { e: string; r: string }[]
  skipOn: boolean
  skip: string
  sheetOnly: Record<string, string>
  res?: SheetCheckResult | null
  /** Dấu vân tay của dữ liệu đã Check – khác dữ liệu hiện tại = kết quả cũ, phải Check lại. */
  resKey?: string
  err?: string
  /** Kết quả đã lưu trên máy chủ (hiện ở danh sách trước khi mở lại). */
  stored?: { verdict: string; at: string } | null
}
export const emptySheet = (f: SheetFormula): SheetState => ({ unit: f.reading, basis: 'CALCULATED', zero: '', rows: [{ e: '', r: '' }, { e: '', r: '' }, { e: '', r: '' }],
  skipOn: false, skip: '', sheetOnly: {} })

/** Chữ in trên phiếu giữ nguyên; chữ hệ thống (MsgRef) theo ngôn ngữ đang chọn. */
const t2 = (x: string | MsgRef | undefined) => x == null ? '' : typeof x === 'string' ? x : tx(x)
const num = (s: string): number | null => { const t = s.trim().replace(',', '.'); if (!t) return null; const v = Number(t); return Number.isFinite(v) ? v : null }
const numMap = (m: Record<string, string>) => Object.fromEntries(Object.entries(m).map(([k, v]) => [k, num(v)]).filter(([, v]) => v != null)) as Record<string, number>
export const filledRows = (st: SheetState) => st.rows.map(x => ({ expected: num(x.e), reading: num(x.r) }))
  .filter((x): x is { expected: number; reading: number } => x.expected != null && x.reading != null)
export const sheetKey = (method: string, coef: Record<string, string>, st: SheetState) =>
  JSON.stringify([method, numMap(coef), numMap(st.sheetOnly), st.unit, st.basis, num(st.zero), filledRows(st)])

/** Trạng thái Check của một tín hiệu: chưa điền hệ số = 'none' (khai sau được); có hệ số thì phải Check đạt hoặc ghi lý do bỏ qua. */
export type SheetStatus = 'none' | 'todo' | 'pass' | 'warn' | 'fail' | 'skip' | 'stale'
export function sheetStatus(method: string, coef: Record<string, string>, st: SheetState | undefined): SheetStatus {
  if (Object.values(coef).every(v => !v.trim())) return 'none'
  if (!st) return 'todo'
  if (st.skipOn && st.skip.trim()) return 'skip'
  if (!st.res) return st.stored ? (st.stored.verdict === 'PASS' ? 'pass' : st.stored.verdict === 'WARN' ? 'warn' : st.stored.verdict === 'SKIPPED' ? 'skip' : 'fail') : 'todo'
  if (st.resKey !== sheetKey(method, coef, st)) return 'stale'
  return st.res.verdict === 'PASS' ? 'pass' : st.res.verdict === 'WARN' ? 'warn' : 'fail'
}
export const STATUS_TAG: Record<SheetStatus, [string, MsgRef]> = {
  none: ['', msg('Chưa điền')], todo: ['warn', msg('Chưa Check')], pass: ['ok', msg('✓ Khớp phiếu')], warn: ['warn', msg('⚠ Lệch nhỏ')], fail: ['err', msg('✗ Chưa khớp')],
  skip: ['warn', msg('Bỏ qua Check')], stale: ['warn', msg('Check lại')],
}
/** Cho phép bấm Xong: chưa có hệ số, hoặc Check khớp/lệch nhỏ, hoặc đã ghi lý do bỏ qua. */
export const sheetOk = (s: SheetStatus) => s === 'none' || s === 'pass' || s === 'warn' || s === 'skip'

export function CalSheet({ sheet, formulas, formula, onMethod, fields, coef, setCoef, unit, st, setSt }: {
  sheet: SheetTemplate; formulas: SheetFormula[]; formula: SheetFormula; onMethod: (code: string) => void; fields: LibMethodField[]
  coef: Record<string, string>; setCoef: (name: string, v: string) => void; unit: string; st: SheetState; setSt: (s: SheetState) => void
}) {
  const unitOf = (name: string) => {
    const f = fields.find(x => x.name === name); if (!f) return unit
    return f.unit.replace('{u}', unit).split(' – ')[0].replace(/\s*\(.*\)\s*$/, '')
  }
  // Check tự chạy (0,4 s sau lần gõ cuối) khi có ≥ 2 dòng – luôn bằng lõi tính của máy chủ
  const key = sheetKey(formula.method, coef, st)
  const stRef = useRef(st); stRef.current = st
  useEffect(() => {
    const rows = filledRows(st)
    if (rows.length < 2 || st.skipOn) return
    if (st.resKey === key) return
    const h = window.setTimeout(async () => {
      try {
        const res = await api.calibrationCheck({ method: formula.method, coefficients: { ...numMap(coef), ...numMap(st.sheetOnly) }, readingUnit: st.unit, rows,
          factoryZero: num(st.zero), unit, basis: st.basis })
        setSt({ ...stRef.current, res, resKey: key, err: undefined })
      } catch (e) { setSt({ ...stRef.current, err: e instanceof Error ? e.message : String(e) }) }
    }, 400)
    return () => window.clearTimeout(h)
  }, [key]) // eslint-disable-line react-hooks/exhaustive-deps

  const status = sheetStatus(formula.method, coef, st)
  const res = st.resKey === key ? st.res : null
  const setRow = (i: number, x: Partial<{ e: string; r: string }>) => setSt({ ...st, rows: st.rows.map((r, j) => j === i ? { ...r, ...x } : r) })
  const colExpected = t2(st.basis === 'CALCULATED' ? formula.calcColumn : sheet.appliedColumn)
  const fmt = (v: number | null | undefined, d = 3) => v == null ? '—' : v.toFixed(d).replace('.', ',')

  return <>
    <fieldset className="cal-sheet">
      <legend><Ico name="formula" />{tx('Phiếu hiệu chuẩn')}<span className="legend-note">{t2(sheet.title)}</span></legend>
      {sheet.hint && <p className="hint">{t2(sheet.hint)}</p>}
      {formulas.length > 1 && <p className="sub-head">{tx('Chọn khối hệ số theo phiếu')}</p>}
      <div className="sheet-formulas" role="radiogroup" aria-label={tx('Công thức')}>
        {formulas.map(f => <label key={f.method} className={'sheet-formula' + (f.method === formula.method ? ' on' : '')}>
          <input type="radio" name="sheet-formula" checked={f.method === formula.method} onChange={() => onMethod(f.method)} />
          <span><b>{t2(f.section)}</b><code>{f.printed}</code></span></label>)}
      </div>
      <div className="form-grid">
        {formula.fields.map(f => <NumField key={f.name} label={t2(f.label)} unit={unitOf(f.name)} required={fields.find(x => x.name === f.name)?.required}
          value={coef[f.name] ?? ''} onChange={v => setCoef(f.name, v)} />)}
        {(formula.sheetOnly ?? []).map(f => <NumField key={f.name} className="sheet-only" label={<>{t2(f.label)} <span className="unit">{tx('chỉ để Check')}</span></>} unit={unit}
          value={st.sheetOnly[f.name] ?? ''} onChange={v => setSt({ ...st, sheetOnly: { ...st.sheetOnly, [f.name]: v } })} />)}
      </div>
      {formula.note && <p className="hint">{t2(formula.note)}</p>}
    </fieldset>

    <fieldset className="cal-check">
      <legend><Ico name="zero" />{tx('Check theo bảng trên phiếu')}<span className={'tag ' + STATUS_TAG[status][0]}>{tx(STATUS_TAG[status][1])}</span></legend>
      <div className="form-grid">
        <label><span className="field-label">{tx('So với cột của phiếu')}</span><select value={st.basis} onChange={e => setSt({ ...st, basis: e.target.value as SheetState['basis'] })}>
          <option value="CALCULATED">{t2(formula.calcColumn)}</option><option value="APPLIED">{t2(sheet.appliedColumn)}</option></select></label>
        <label><span className="field-label">{tx('Số đọc của bảng theo')}</span><select value={st.unit} onChange={e => setSt({ ...st, unit: e.target.value as ReadingUnit })}>
          {(['HZ', 'DIGIT', 'PERIOD'] as ReadingUnit[]).map(u => <option key={u} value={u}>{t2(READING_LABEL[u])}</option>)}</select></label>
        {sheet.factoryZero && <NumField label={<>{t2(sheet.factoryZero)} <span className="unit">{tx('nếu phiếu có')}</span></>} unit={t2(READING_LABEL[st.unit]).split(' ')[0]}
          value={st.zero} onChange={v => setSt({ ...st, zero: v })} />}
      </div>
      <p className="hint">{st.basis === 'CALCULATED'
        ? tx('Cột "{a}" là giá trị hãng tính bằng chính hệ số trên phiếu → phải khớp gần tuyệt đối (≤ 0,05 % toàn thang); bắt được lỗi chép sai chữ số.', { a: t2(formula.calcColumn) })
        : tx('Cột "{a}" là giá trị chuẩn đặt khi hiệu chuẩn → cho phép lệch theo độ tuyến tính của cảm biến (≤ 0,5 % toàn thang).', { a: t2(sheet.appliedColumn) })}</p>
      <div className="table-wrap"><table className="grid small sheet-table">
        <thead><tr><th>#</th><th>{colExpected} <span className="muted">({unit})</span></th><th>{t2(sheet.readingColumn)} <span className="muted">({t2(READING_LABEL[st.unit])})</span></th>
          <th className="num">{tx('Hệ thống tính')}</th><th className="num">{tx('Lệch % FS')}</th><th /></tr></thead>
        <tbody>{st.rows.map((r, i) => {
          const rr = res?.rows.find(x => num(r.e) === x.expected && num(r.r) === x.reading)
          return <tr key={i} className={rr ? 'chk-' + rr.verdict.toLowerCase() : ''}>
            <td>{i + 1}</td>
            <td><input className="num" inputMode="decimal" value={r.e} aria-label={colExpected} onChange={e => setRow(i, { e: e.target.value })} /></td>
            <td><input className="num" inputMode="decimal" value={r.r} aria-label={t2(sheet.readingColumn)} onChange={e => setRow(i, { r: e.target.value })} /></td>
            <td className="num mono">{fmt(rr?.computed)}</td>
            <td className="num mono">{rr?.diffPctFs != null ? fmt(rr.diffPctFs, 3) : '—'}</td>
            <td>{rr ? (rr.verdict === 'PASS' ? '✓' : rr.verdict === 'WARN' ? '⚠' : '✗') : ''}
              {st.rows.length > 2 && <button type="button" className="small icon" aria-label={tx('Xóa dòng')} onClick={() => setSt({ ...st, rows: st.rows.filter((_, j) => j !== i) })}>×</button>}</td>
          </tr>
        })}</tbody></table></div>
      <p><button type="button" className="small" onClick={() => setSt({ ...st, rows: [...st.rows, { e: '', r: '' }] })}>{tx('+ Thêm dòng')}</button>
        <span className="muted small"> {tx('Chép 2–6 dòng của bảng trên phiếu (nên có dòng 0 và dòng lớn nhất).')}</span></p>
      {st.err && <div className="alert err">{st.err}</div>}
      {res && !st.skipOn && <div className={'alert ' + (res.verdict === 'PASS' ? 'ok' : res.verdict === 'WARN' ? 'warn' : 'err')}>
        {res.verdict === 'PASS' ? tx('✓ Khai báo khớp phiếu – lệch lớn nhất {a} % toàn thang (ngưỡng ≤ {b} %).', { a: fmt(res.maxDiffPctFs, 3), b: fmt(res.passPct, 2) })
          : res.verdict === 'WARN' ? tx('⚠ Lệch nhỏ {a} % toàn thang.', { a: fmt(res.maxDiffPctFs, 3) }) : tx('✗ Chưa khớp phiếu.')}
        {res.diagnosis && <div className="small">{res.diagnosis}</div>}</div>}
      <label className="check"><input type="checkbox" checked={st.skipOn} onChange={e => setSt({ ...st, skipOn: e.target.checked })} /> {tx('Phiếu không có bảng số – bỏ qua Check')}</label>
      {st.skipOn && <label>{tx('Lý do bỏ qua (lưu làm bằng chứng)')}<input value={st.skip} maxLength={300} onChange={e => setSt({ ...st, skip: e.target.value })} /></label>}
    </fieldset>
  </>
}
