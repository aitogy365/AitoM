import { tx } from '../lang/tx'
import { parseWith, showVn, type DateMode, type Detected } from '../ngay'

/** Chọn kiểu ngày cho cột ngày của bảng nhập: Tự nhận (hiện đang hiểu ra sao) hoặc người dùng chốt thứ tự. */
export function DatePick({ mode, setMode, det, cells }: { mode: DateMode; setMode: (m: DateMode) => void; det: Detected; cells: string[] }) {
  const first = cells.map(c => (c ?? '').trim()).find(Boolean)
  const p = first ? parseWith(first, det.order) : null
  const name = (o: string) => o === 'dmy' ? tx('Ngày/Tháng/Năm') : o === 'mdy' ? tx('Tháng/Ngày/Năm') : o === 'ymd' ? tx('Năm/Tháng/Ngày') : tx('Số ngày Excel')
  return <div className="date-pick">
    <label>{tx('Kiểu ngày')}
      <select value={mode} onChange={e => setMode(e.target.value as DateMode)}>
        <option value="auto">{tx('Tự nhận')}{mode === 'auto' && det.total > 0 ? ` (${name(det.order)})` : ''}</option>
        <option value="dmy">{tx('Ngày/Tháng/Năm')} – 23/09/2011, 23-Sep-11</option>
        <option value="mdy">{tx('Tháng/Ngày/Năm')} – 09/23/2011, Sep 23, 2011</option>
        <option value="ymd">{tx('Năm/Tháng/Ngày')} – 2011-09-23</option>
        <option value="serial">{tx('Số ngày Excel')} – 40809</option>
      </select>
    </label>
    {first && <span className="muted small">{tx('Đang hiểu')}: <span className="mono">{first}</span> → <b className="mono">{p ? showVn(p) : '—'}</b></span>}
    {det.total > 0 && det.ok < det.total && <span className="tag err">{tx('{a}/{b} ô ngày đọc được', { a: det.ok, b: det.total })}</span>}
    {mode === 'auto' && det.ambiguous && <span className="tag warn">{tx('Có thể nhầm ngày ↔ tháng – hãy chọn đúng kiểu ngày')}</span>}
  </div>
}
