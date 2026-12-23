import { useEffect, useMemo, useRef, useState } from 'react'
import { api, type SeriesCell, type SeriesColumn } from '../api'
import { msg, tx, type MsgRef } from '../lang/tx'
import { ErrorBox, Modal } from '../ui'
import { soDo, tzNhan } from '../so'
import { Icon } from '../icons'
import { notify } from '../actions'
import { kiemTraXemXet, type QuyetDinh } from '../xemxet'
import {
  chenDongThieu, demBang, dongCoVanDe, dongDem, isoSangONhap, ngayGioDu, nhomChatLuong, oNhapSangIso, sapKe, sapTrang, type ChatLuong, type CotSap, type DongBang,
} from '../dulieu'

const PAGE_SIZE = 50
const FETCH = 5000
/** Số dòng tối đa tải về một lần (mới nhất trước) – khoảng dài hơn thì thu hẹp khoảng hoặc dùng Xuất dữ liệu. */
const MAX_ROWS = 20000
const QUALITY: Record<string, MsgRef> = { VALID: msg('Hợp lệ'), SUSPECT: msg('Nghi vấn'), INVALID: msg('Không hợp lệ'), REJECTED: msg('Đã loại'), OTHER: msg('Khác') }
const REVIEW: Record<string, MsgRef> = { ACCEPTED: msg('Đã chấp nhận'), REJECTED: msg('Đã loại'), NOTE: msg('Có ghi chú') }
const FILTERS: [ChatLuong | 'all', MsgRef][] = [['all', msg('Tất cả')], ['VALID', msg('Hợp lệ')], ['SUSPECT', msg('Nghi vấn')], ['MISSING', msg('Thiếu số liệu')]]
const isHz = (u: string) => /^hz$/i.test(u.trim())
const isTemp = (u: string) => /°\s*c|^deg\s*c$|^c$/i.test(u.trim())
const inputOf = (x: SeriesCell | null | undefined, f: (u: string) => boolean) => x?.inputs?.find(v => f(v.unit))?.value ?? null
const SHOW_RAW_KEY = 'aito.du-lieu.so-doc-goc'
const loadShowRaw = () => { try { return localStorage.getItem(SHOW_RAW_KEY) !== '0' } catch { return true } }

/** Ô Từ / Đến theo múi giờ dự án (ô datetime-local hiển thị giờ dự án, lưu ISO UTC). */
export function RangeInputs({ from, to, tz, onChange }: { from: string; to: string; tz: string; onChange: (from: string, to: string) => void }) {
  return <div className="dh3-range">
    <label className="inline">{tx('Từ')}<input type="datetime-local" value={from ? isoSangONhap(from, tz) : ''}
      onChange={e => { const v = oNhapSangIso(e.target.value, tz); if (v) onChange(v, to) }} aria-label={tx('Từ')} /></label>
    <label className="inline">{tx('Đến')}<input type="datetime-local" value={to ? isoSangONhap(to, tz) : ''}
      onChange={e => { const v = oNhapSangIso(e.target.value, tz); if (v) onChange(from, v) }} aria-label={tx('Đến')} /></label>
    <span className="muted small">{tzNhan(tz)}</span>
  </div>
}

/**
 * Thẻ «Bảng số liệu» – hồ sơ giao diện v3 (3.2, trang 28–31): ô chọn Cảm biến ▸, Từ / Đến luôn hiện theo múi giờ dự án,
 * «Hiện số đọc gốc (Hz, °C)» (mặc định bật), «Chỉ dòng có vấn đề» (gồm dòng thiếu); cột Thời điểm | Giá trị | Tần số | Nhiệt độ | Chất lượng | Nguồn | Lệnh;
 * dòng «Thiếu số liệu» sinh theo chu kỳ đo; sắp Thời điểm / Giá trị trên trang đang xem; lọc Chất lượng từ tiêu đề; «Xem xét» số nghi vấn;
 * phân trang Trang trước / Trang sau + dòng đếm.
 */
export function DataTable({ project, id, from, to, tz, admin, rangeErr, sensors, onPick, onRange, customFrom, customTo }: {
  project: string; id: string; from: string; to: string; tz: string; admin: boolean; rangeErr: string | null
  sensors: { id: string; label: string }[]; onPick: (id: string) => void; onRange: (from: string, to: string) => void; customFrom: string; customTo: string }) {
  const [col, setCol] = useState<SeriesColumn | null>(null)
  const [rows, setRows] = useState<DongBang<SeriesCell>[] | null>(null)
  const [truncated, setTruncated] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [showRaw, setShowRaw] = useState(loadShowRaw)
  useEffect(() => { try { localStorage.setItem(SHOW_RAW_KEY, showRaw ? '1' : '0') } catch { /* bỏ qua */ } }, [showRaw])
  const [onlyIssues, setOnlyIssues] = useState(false)
  const [qf, setQf] = useState<ChatLuong | 'all'>('all')
  const [qfOpen, setQfOpen] = useState(false)
  const [sort, setSort] = useState<{ key: CotSap | null; dir: 'asc' | 'desc' }>({ key: null, dir: 'asc' })
  const [page, setPage] = useState(0)
  const [rv, setRv] = useState<string | null>(null) // mốc đang xem xét
  const qfBox = useRef<HTMLDivElement>(null)

  // TR-05: tải từng đợt MAX_ROWS dòng; còn nữa → nút «Tải thêm» (trước dừng hẳn ở 20 000 dòng)
  const [cursor, setCursor] = useState<string | null>(null)
  const load = async (append = false) => {
    if (rangeErr) return
    setError(null)
    try {
      const out: DongBang<SeriesCell>[] = append ? [...(rows ?? [])] : []
      let before: string | null = append ? cursor : null, c: SeriesColumn | null = append ? col : null, more = true
      const stop = out.length + MAX_ROWS
      while (more && out.length < stop) {
        const p = await api.dataSeries(project, [id], from, to, 'RAW', before, FETCH)
        c = p.columns[0] ?? c
        for (const r of p.rows) out.push({ t: r.t, cell: r.cells[0] ?? null })
        before = p.nextBefore; more = !!p.nextBefore
      }
      setCol(c); setRows(out); setTruncated(more); setCursor(before)
    } catch (e) { setError(e) }
  }
  useEffect(() => { void load() }, []) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => {
    if (!qfOpen) return
    const off = (e: MouseEvent) => { if (qfBox.current && !qfBox.current.contains(e.target as Node)) setQfOpen(false) }
    document.addEventListener('mousedown', off); return () => document.removeEventListener('mousedown', off)
  }, [qfOpen])

  const all = useMemo(() => rows ? chenDongThieu(rows, col?.cycleSeconds, from, to) : [], [rows, col, from, to])
  const filtered = useMemo(() => all.filter(r => (!onlyIssues || dongCoVanDe(r)) && (qf === 'all' || nhomChatLuong(r) === qf)), [all, onlyIssues, qf])
  const pages = Math.max(1, Math.ceil(filtered.length / PAGE_SIZE))
  const pg = Math.min(page, pages - 1)
  const shown = sapTrang(filtered.slice(pg * PAGE_SIZE, (pg + 1) * PAGE_SIZE), sort.key, sort.dir)
  const cnt = demBang(filtered)
  const unit = col?.unit ?? ''
  const arrow = (k: CotSap) => sort.key === k ? (sort.dir === 'asc' ? ' ↑' : ' ↓') : ''
  const rvCell = rv ? rows?.find(r => r.t === rv)?.cell ?? null : null
  const refreshRow = async (t: string) => {
    try {
      const p = await api.dataSeries(project, [id], from, to, 'RAW', new Date(new Date(t).getTime() + 1).toISOString(), 1)
      const fresh = p.rows.find(x => x.t === t)
      if (fresh) setRows(rs => rs?.map(r => r.t === t ? { t, cell: fresh.cells[0] ?? null } : r) ?? rs)
    } catch (e) { setError(e) }
  }

  const qualityCell = (r: DongBang<SeriesCell>) => {
    const x = r.cell
    if (r.thieu || !x) return <span className="tag off">{tx('Thiếu số liệu')}</span>
    const q = x.quality ?? 'VALID'
    return <>
      {q === 'VALID' ? <span className="ok-text">{tx('Hợp lệ')}</span>
        : <span className={'tag ' + (q === 'SUSPECT' ? 'warn' : q === 'INVALID' ? 'err' : 'off')}>{tx(QUALITY[q] ?? QUALITY.OTHER)}{q === 'SUSPECT' && x.reason ? ` · ${x.reason}` : ''}</span>}
      {x.review && x.review !== 'REJECTED' && <span className={'tag ' + (x.review === 'ACCEPTED' ? 'ok' : '')} title={x.reviewNote ?? ''}>{tx(REVIEW[x.review] ?? REVIEW.NOTE)}</span>}
    </>
  }

  return <div className="dh3-table card">
    <div className="dh3-tbar">
      <label className="inline">{tx('Cảm biến')}<select value={id} onChange={e => onPick(e.target.value)}>
        {sensors.map(s => <option key={s.id} value={s.id}>{s.label}</option>)}</select></label>
      <RangeInputs from={customFrom} to={customTo} tz={tz} onChange={onRange} />
    </div>
    <div className="dh3-tbar">
      <label className="check"><input type="checkbox" checked={showRaw} onChange={e => setShowRaw(e.target.checked)} /> {tx('Hiện số đọc gốc (Hz, °C)')}</label>
      <label className="check"><input type="checkbox" checked={onlyIssues} onChange={e => { setOnlyIssues(e.target.checked); setPage(0) }} /> {tx('Chỉ dòng có vấn đề')}</label>
    </div>
    {rangeErr && <p className="alert warn">{rangeErr}</p>}
    <ErrorBox error={error} />
    {rv && rvCell && col && <ReviewDialog project={project} col={col} t={rv} tz={tz} cell={rvCell} onClose={() => setRv(null)}
      onDone={() => { const t = rv; setRv(null); void refreshRow(t) }} />}
    {!rangeErr && <>
      <div className="scroll">
        <table className="grid dh3-grid">
          <thead><tr>
            <th aria-sort={sort.key === 't' ? (sort.dir === 'asc' ? 'ascending' : 'descending') : 'none'}>
              <button type="button" className="link th-btn" onClick={() => setSort(s => sapKe(s, 't'))}>{tx('Thời điểm')} {tzNhan(tz)}{arrow('t')}</button></th>
            <th className="right" aria-sort={sort.key === 'v' ? (sort.dir === 'asc' ? 'ascending' : 'descending') : 'none'}>
              <button type="button" className="link th-btn" onClick={() => setSort(s => sapKe(s, 'v'))}>{tx('Giá trị ({a})', { a: unit })}{arrow('v')}</button></th>
            {showRaw && <><th className="right">{tx('Tần số (Hz)')}</th><th className="right">{tx('Nhiệt độ (°C)')}</th></>}
            <th><div className="dh3-qf" ref={qfBox}>
              <button type="button" className="link th-btn" aria-expanded={qfOpen} onClick={() => setQfOpen(o => !o)}>{tx('Chất lượng')}{qf !== 'all' ? ` · ${tx(FILTERS.find(f => f[0] === qf)![1])}` : ''} ▾</button>
              {qfOpen && <div className="dh-set-pop" role="dialog" aria-label={tx('Lọc theo chất lượng')}>{FILTERS.map(([k, l]) =>
                <label key={k} className="dh-set-row"><input type="radio" name="dh3-qf" checked={qf === k} onChange={() => { setQf(k); setPage(0); setQfOpen(false) }} /> {tx(l)}</label>)}</div>}
            </div></th>
            <th>{tx('Nguồn')}</th>
            <th>{tx('Lệnh')}</th>
          </tr></thead>
          <tbody>{rows == null ? <tr><td colSpan={showRaw ? 7 : 5} className="muted">{tx('Đang tải…')}</td></tr>
            : shown.length === 0 ? <tr><td colSpan={showRaw ? 7 : 5} className="muted">{tx('Không có số đo trong khoảng này.')}</td></tr>
              : shown.map(r => {
                const x = r.cell
                const issue = !r.thieu && x && ((x.quality != null && x.quality !== 'VALID') || !!x.review)
                return <tr key={r.t} className={r.thieu ? 'row-missing' : x?.quality === 'REJECTED' ? 'row-rejected' : undefined}>
                  <td className="mono nowrap"><b>{ngayGioDu(r.t, tz)}</b></td>
                  <td className="mono right">{x ? soDo(x.avg, unit) : '—'}</td>
                  {showRaw && <><td className="mono right">{x ? soDo(inputOf(x, isHz), 'Hz') : '—'}</td><td className="mono right">{x ? soDo(inputOf(x, isTemp), '°C') : '—'}</td></>}
                  <td className="nowrap">{qualityCell(r)}</td>
                  <td className="muted nowrap">{r.thieu ? '—' : col?.source ?? '—'}</td>
                  <td>{admin && issue && <button type="button" className="small" onClick={() => setRv(r.t)}><Icon name="ScanSearch" size={14} />{tx('Xem xét')}</button>}</td>
                </tr>
              })}</tbody>
        </table>
      </div>
      <div className="dh3-pager">
        <span className="muted small grow">{dongDem(pg, PAGE_SIZE, filtered.length, cnt.thieu, cnt.nghiVan)}
          {truncated ? ' · ' + tx('Đã tải {a} dòng mới nhất.', { a: (rows?.length ?? 0).toLocaleString('vi-VN') }) : ''}</span>
        {truncated && <button type="button" onClick={() => void load(true)}>{tx('Tải thêm')}</button>}
        <button type="button" disabled={pg === 0} onClick={() => setPage(pg - 1)}><Icon name="ChevronLeft" />{tx('Trang trước')}</button>
        <button type="button" disabled={pg >= pages - 1} onClick={() => setPage(pg + 1)}>{tx('Trang sau')}<Icon name="ChevronRight" /></button>
      </div>
    </>}
  </div>
}

/** 3.2 – 34 «Xem xét»: Chấp nhận · Loại khỏi đánh giá ngưỡng · Ghi chú. Lưu người duyệt và giờ; không xóa số gốc (C1). */
function ReviewDialog({ project, col, t, tz, cell, onClose, onDone }: { project: string; col: SeriesColumn; t: string; tz: string; cell: SeriesCell
  onClose: () => void; onDone: () => void }) {
  const [d, setD] = useState<QuyetDinh>((cell.review as QuyetDinh) ?? (cell.quality === 'SUSPECT' ? 'ACCEPTED' : 'NOTE'))
  const [note, setNote] = useState(cell.reviewNote ?? '')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const problem = kiemTraXemXet(d, note)
  const save = async () => {
    setBusy(true); setError(null)
    try { await api.reviewReading(project, { measurementId: col.measurementId, measuredAt: t, decision: d, note: note.trim() || null }); notify(tx('Đã lưu xem xét – số gốc giữ nguyên.')); onDone() }
    catch (e) { setError(e) } finally { setBusy(false) }
  }
  const clear = async () => {
    setBusy(true); setError(null)
    try { await api.clearReadingReview(project, col.measurementId, t); notify(tx('Đã bỏ quyết định xem xét.')); onDone() }
    catch (e) { setError(e) } finally { setBusy(false) }
  }
  return <Modal title={tx('Xem xét số đo – {a}', { a: col.label })} onClose={onClose} footer={<>
    <span className="foot-note">{problem && <span className="err-text">{problem}</span>}</span>
    <div className="actions">{cell.review && <button type="button" disabled={busy} onClick={() => void clear()}>{tx('Bỏ quyết định')}</button>}
      <button type="button" onClick={onClose}>{tx('Hủy')}</button>
      <button type="button" className="primary" disabled={busy || !!problem} onClick={() => void save()}><Icon name="Save" />{tx('Lưu')}</button></div></>}>
    <div className="modal-form">
      <p><span className="mono">{ngayGioDu(t, tz)}</span> · <b className="mono">{soDo(cell.avg, col.unit)}</b> {col.unit} · {tx(QUALITY[cell.quality ?? 'VALID'] ?? QUALITY.OTHER)}{cell.reason ? ` · ${cell.reason}` : ''}</p>
      <div className="seg">{(['ACCEPTED', 'REJECTED', 'NOTE'] as const).map(k => <label key={k} className="check"><input type="radio" name="rv" checked={d === k} onChange={() => setD(k)} />
        {' '}{k === 'ACCEPTED' ? tx('Chấp nhận') : k === 'REJECTED' ? tx('Loại khỏi đánh giá ngưỡng') : tx('Ghi chú')}</label>)}</div>
      <p className="muted small">{d === 'REJECTED' ? tx('Số bị loại không vẽ, không vào thống kê và đánh giá ngưỡng, mặc định không xuất; số gốc vẫn lưu nguyên.')
        : d === 'ACCEPTED' ? tx('Số nghi vấn được chấp nhận sẽ tính như số hợp lệ.') : tx('Chỉ lưu ghi chú, không đổi chất lượng.')}</p>
      <label>{d === 'REJECTED' ? tx('Lý do (bắt buộc)') : tx('Ghi chú')}<textarea rows={3} maxLength={1000} value={note} onChange={e => setNote(e.target.value)} /></label>
      <p className="muted small">{tx('Lưu người duyệt và giờ duyệt; không xóa số gốc.')}</p>
      <ErrorBox error={error} />
    </div>
  </Modal>
}
