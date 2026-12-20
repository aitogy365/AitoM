import { useCallback, useEffect, useMemo, useState } from 'react'
import { api, type AlarmDetailData, type AlarmItem, type Project } from '../api'
import { useSharedProject, usePreferAlarmProject, openDataPage, openOnMap, readNav, currentRoute } from '../nav'
import { ErrorBox, Modal, SortTh } from '../ui'
import { Icon } from '../icons'
import { notify } from '../actions'
import { sortRows, type SortState } from '../bang'
import { chuXuLy, demChip, dienBien, locCanhBao, locLichSu, ngayGio, quaHan, tenMuc, thoiLuong, type Chip } from '../canhbao'
import { MECH_LABEL } from '../damsafe'
import { msg, tx, type MsgRef, txOr } from '../lang/tx'
import { soDo } from '../so'
import { PointCameras } from './camera/CameraPanel'
import { FieldCheckDialog } from './FieldCheckForm'

const FRESH: Record<string, [MsgRef, string]> = { FRESH: [msg('Đúng hạn'), 'ok-text'], STALE: [msg('Số liệu cũ'), 'err-text'], NO_DATA: [msg('Chưa có số liệu'), 'err-text'] }
const num = (v: number | null | undefined, unit?: string | null) => soDo(v, unit) // GD-1: độ phân giải theo đơn vị
export const LV_CLS: Record<string, string> = { RED: 'lv-red', ORANGE: 'lv-orange', YELLOW: 'lv-yellow' }
/** Nhãn mức có dấu tam giác (4.1 «▲ Đỏ» · «▲ Vàng») – tam giác vẽ bằng CSS, không dùng emoji. */
export const LevelTag = ({ code, label }: { code: string; label?: string | null }) => <span className={'lv-tag ' + (LV_CLS[code] ?? 'lv-yellow')}>{label || tenMuc(code)}</span>

export function useProject() {
  const [projects, setProjects] = useState<Project[] | null>(null)
  const [project, setProject] = useSharedProject()
  usePreferAlarmProject(project, setProject, api.overviewHealth) // B5 (R04)
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { api.projects().then(p => { setProjects(p); if (!p.some(x => x.projectId === project) && p[0]) setProject(p[0].projectId) }, setError) }, []) // eslint-disable-line react-hooks/exhaustive-deps
  return { projects, project, setProject, error }
}

/** «Tất cả dự án» (thẻ Đang vượt): mở từ Tổng quan với ?tatca=1, hoặc ô chọn dự án ở khung báo «Tất cả» (sự kiện aito-project rỗng). */
function useAllProjects() {
  const [all, setAll] = useState(() => new URLSearchParams(currentRoute().split('?')[1] ?? '').get('tatca') === '1')
  useEffect(() => {
    const on = (e: Event) => setAll((e as CustomEvent<string>).detail === '')
    window.addEventListener('aito-project', on)
    return () => window.removeEventListener('aito-project', on)
  }, [])
  return [all, setAll] as const
}

/**
 * Cảnh báo – Đang vượt / Lịch sử (hồ sơ giao diện v3 – 4.1). Chip Tất cả · Đỏ · (Cam) · Vàng · Quá hạn, «Chỉ chưa tiếp nhận», tiêu đề cột sắp xếp;
 * dòng Đỏ nền hồng; bấm dòng → ngăn Hồ sơ cảnh báo bên phải. Lịch sử: hồ sơ đã đóng, lọc theo ngày / cảm biến / mức.
 * Tiếp nhận / Đóng KHÔNG đổi cấp kỹ thuật; số liệu đo gốc giữ nguyên.
 */
export function AlarmsPage({ admin, mode = 'open' }: { admin: boolean; go?: (r: string) => void; mode?: 'open' | 'history' }) {
  const { projects, project, error: pe } = useProject()
  const [allMode, setAllMode] = useAllProjects()
  const all = allMode && mode === 'open'
  const [chip, setChip] = useState<Chip>('all')
  const [unacked, setUnacked] = useState(false)
  const [sort, setSort] = useState<SortState>(null)
  const [rows, setRows] = useState<AlarmItem[] | null>(null)
  const [sel, setSel] = useState<string | null>(() => readNav('canh-bao')?.o ?? null)
  const [error, setError] = useState<unknown>(null)
  const [now, setNow] = useState(Date.now())
  // Lịch sử: lọc ngày / cảm biến / mức
  const [hFrom, setHFrom] = useState(''), [hTo, setHTo] = useState(''), [hSensor, setHSensor] = useState(''), [hLevel, setHLevel] = useState('')
  const load = useCallback(async () => {
    if (!all && !project) return
    try {
      const list = all ? await api.openAlarms() : await api.alarms(project, '', false)
      setRows(list.filter(a => mode === 'open' ? !a.closedAt : !!a.closedAt)); setNow(Date.now()); setError(null)
    } catch (e) { setError(e) }
  }, [project, mode, all])
  useEffect(() => { setRows(null); void load(); const t = setInterval(() => void load(), 30000); return () => clearInterval(t) }, [load])
  const tzOf = useCallback((pid: string) => projects?.find(p => p.projectId === pid)?.timezone ?? 'Asia/Ho_Chi_Minh', [projects])
  const counts = rows ? demChip(rows, now) : null
  const filtered = rows ? mode === 'history'
    ? locLichSu(rows, { from: hFrom ? new Date(hFrom + 'T00:00:00').getTime() : null, to: hTo ? new Date(hTo + 'T23:59:59').getTime() : null, sensor: hSensor, level: hLevel })
    : locCanhBao(rows, chip, unacked, now) : null
  const shown = filtered ? sortRows(filtered, sort, {
    muc: a => a.levelRank, cb: a => a.measurementCode, bd: a => a.levelSince ?? a.openedAt,
    xl: a => a.closedAt ? new Date(a.closedAt).getTime() : a.awaitingAck && a.ackDueAt ? new Date(a.ackDueAt).getTime() : Number.MAX_SAFE_INTEGER - 1,
  }) : null
  const cur = rows?.find(a => a.episodeId === sel) ?? null
  const CHIPS: [Chip, string][] = [['all', tx('Tất cả')], ['RED', tx('Đỏ')], ['ORANGE', tx('Cam')], ['YELLOW', tx('Vàng')], ['overdue', tx('Quá hạn')]]
  const sensors = useMemo(() => [...new Map((rows ?? []).map(a => [a.measurementId, a.measurementCode])).entries()].sort((a, b) => a[1].localeCompare(b[1])), [rows])
  return (
    <>
      {mode === 'open' ? <div className="toolbar alarm-bar">
        {/* GD-3: dự án chọn ở khung (khung 01) – trang không còn ô chọn riêng */}
        {counts && <div className="chips" role="group">{CHIPS.filter(([k]) => k !== 'ORANGE' || counts.ORANGE > 0).map(([k, l]) =>
          <button key={k} type="button" className={'chip' + (chip === k ? ' on' : '')} onClick={() => setChip(k)}>{l} {counts[k]}</button>)}</div>}
        {all && <span className="tag">{tx('Tất cả dự án')} <button type="button" className="link small" onClick={() => setAllMode(false)}>{tx('Chỉ dự án đang chọn')}</button></span>}
        <span className="grow" />
        <label className="inline check"><input type="checkbox" checked={unacked} onChange={e => setUnacked(e.target.checked)} /> {tx('Chỉ chưa tiếp nhận')}</label>
      </div> : <div className="toolbar alarm-bar">
        <label className="inline">{tx('Từ')} <input type="date" value={hFrom} onChange={e => setHFrom(e.target.value)} /></label>
        <label className="inline">{tx('Đến')} <input type="date" value={hTo} onChange={e => setHTo(e.target.value)} /></label>
        <label className="inline">{tx('Cảm biến')} <select value={hSensor} onChange={e => setHSensor(e.target.value)}><option value="">{tx('Tất cả')}</option>
          {sensors.map(([id, code]) => <option key={id} value={id}>{code}</option>)}</select></label>
        <label className="inline">{tx('Mức')} <select value={hLevel} onChange={e => setHLevel(e.target.value)}><option value="">{tx('Tất cả')}</option>
          <option value="RED">{tx('Đỏ')}</option><option value="ORANGE">{tx('Cam')}</option><option value="YELLOW">{tx('Vàng')}</option></select></label>
        {shown && <span className="muted small">{tx('{a} hồ sơ', { a: shown.length })}</span>}
      </div>}
      <ErrorBox error={pe ?? error} />
      {shown && shown.length === 0 && <section className="card"><p>{mode === 'open' ? tx('Không có hồ sơ cảnh báo nào cần xử lý.') : tx('Chưa có hồ sơ đã đóng.')}</p>
        <p className="muted small">{tx('Cảm biến chưa cấu hình ngưỡng sẽ không bao giờ báo vượt ngưỡng – xem cột "Cảnh báo" ở Tổng quan.')}</p></section>}
      {shown && shown.length > 0 && <div className={'alarm-layout' + (cur ? ' with-panel' : '')}>
        <div className="alarm-main">
          <section className="card alarm-card">
            <table className="grid alarm-table"><thead><tr>
              <SortTh k="muc" s={sort} onSort={setSort}>{tx('Mức')}</SortTh><SortTh k="cb" s={sort} onSort={setSort}>{tx('Cảm biến')}</SortTh>
              {all && <th>{tx('Dự án')}</th>}
              <th>{tx('Giá trị / ngưỡng')}</th><SortTh k="bd" s={sort} onSort={setSort}>{tx('Bắt đầu')}</SortTh><th>{tx('Đỉnh')}</th><th>{tx('Số liệu')}</th>
              <SortTh k="xl" s={sort} onSort={setSort}>{tx('Xử lý')}</SortTh></tr></thead>
              <tbody>{shown.map(a => {
                const tz = tzOf(a.projectId); const x = chuXuLy(a, now); const f = FRESH[a.freshness]
                return <tr key={a.episodeId} className={(a.episodeId === sel ? 'on ' : '') + (a.level === 'RED' ? 'lv-row-red ' : '') + (a.read ? '' : 'unread')} onClick={() => setSel(a.episodeId)} style={{ cursor: 'pointer' }}>
                  <td className="nowrap"><LevelTag code={a.level} label={tenMuc(a.level) || a.levelLabel} /></td>
                  <td className="mono nowrap"><b>{a.measurementCode}</b></td>
                  {all && <td className="small">{a.projectName ?? '—'}</td>}
                  <td className="mono nowrap">{num(a.value, a.unit)} / {num(a.limit, a.unit)} {a.unit}</td>
                  <td className="nowrap">{ngayGio(a.levelSince ?? a.openedAt, tz)}</td>
                  <td className="mono nowrap">{num(a.peak, a.unit)}</td>
                  <td className="nowrap"><span className={f?.[1] ?? ''}>{txOr(f?.[0], a.freshness)}</span></td>
                  <td>{mode === 'history' ? <span className="muted">{tx('Đã đóng {a}', { a: ngayGio(a.closedAt, tz) })}</span>
                    : <span className={x.tone === 'err' ? 'err-text strong' : x.tone === 'ok' ? 'ok-text' : x.tone === 'muted' ? 'muted' : ''}>{x.text}</span>}</td></tr>
              })}</tbody></table>
          </section>
          <div className="alert info alarm-info">{tx('Mỗi cảm biến một hồ sơ cảnh báo cho tới khi đóng. Lần vượt lặp lại trong lúc hồ sơ còn mở được ghi vào chính hồ sơ đó, không tạo cảnh báo mới. "Không vượt ngưỡng" không đồng nghĩa công trình an toàn.')}</div>
        </div>
        {cur && <AlarmPanel key={cur.episodeId} a={cur} tz={tzOf(cur.projectId)} admin={admin} now={now} onClose={() => setSel(null)} onChanged={load} />}
      </div>}
    </>
  )
}

/** Ngăn Hồ sơ cảnh báo (4.1): «<mã> · Đỏ» + thẻ Quá hạn; Hạn tiếp nhận · Thời hạn cấp · Cơ chế liên quan · Lần vượt lặp lại; Diễn biến; Tiếp nhận · Ghi kiểm tra hiện trường · Đóng… */
function AlarmPanel({ a, tz, admin, now, onClose, onChanged }: { a: AlarmItem; tz: string; admin: boolean; now: number; onClose: () => void; onChanged: () => Promise<void> }) {
  const [d, setD] = useState<AlarmDetailData | null>(null)
  const [error, setError] = useState<unknown>(null)
  const [busy, setBusy] = useState(false)
  const [dlg, setDlg] = useState<'check' | 'close' | null>(null)
  const project = a.projectId
  const reload = useCallback(async () => { try { setD(await api.alarm(a.episodeId)) } catch (e) { setError(e) } }, [a.episodeId])
  useEffect(() => { void reload(); if (!a.read) void api.markAlarmRead(a.episodeId).catch(() => undefined) }, [reload]) // eslint-disable-line react-hooks/exhaustive-deps
  const ack = async () => {
    setBusy(true)
    try { await api.ackAlarm(a.episodeId); notify(tx('Đã tiếp nhận hồ sơ {a}.', { a: a.measurementCode })); await onChanged(); await reload() } catch (e) { setError(e) } finally { setBusy(false) }
  }
  const lv = d?.rule.levels.find(l => l.code === a.level)
  const repeat = a.repeatCount ?? 0
  const timeline = d ? dienBien({
    transitions: d.transitions, levelSince: a.levelSince, ackDueAt: a.ackDueAt, ackedAt: a.ackedAt, ackedBy: a.ackedBy, closedAt: a.closedAt, closeResult: a.closeResult,
    fieldChecks: d.fieldChecks, escalation: d.rule.escalation ?? null, fmt: v => `${num(v, a.unit)} ${a.unit}`,
  }, now) : []
  return (
    <aside className="card alarm-panel">
      <header className="ap-head">
        <div><span className="muted small">{tx('Hồ sơ cảnh báo')}</span>
          <h3 className="ap-title"><span className="mono">{a.measurementCode}</span> · {tenMuc(a.level) || a.levelLabel}</h3></div>
        <span className="grow" />
        {quaHan(a, now) && <span className="tag solid-err">{tx('Quá hạn')}</span>}
        {a.closedAt && <span className="tag">{tx('Đã đóng')}</span>}
        <button type="button" className="icon" aria-label={tx('Đóng ngăn')} onClick={onClose}><Icon name="X" /></button>
      </header>
      <ErrorBox error={error} />
      <div className="ap-grid">
        <div><span>{tx('Hạn tiếp nhận')}</span><b>{a.ackDueAt ? ngayGio(a.ackDueAt, tz) : '—'}</b></div>
        <div><span>{tx('Thời hạn cấp {a}', { a: tenMuc(a.level) || a.levelLabel })}</span><b>{thoiLuong(lv?.ackMinutes)}</b></div>
        <div><span>{tx('Cơ chế liên quan')}</span><b>{d?.mechanism ? txOr(MECH_LABEL[d.mechanism], d.mechanism) : '—'}</b></div>
        <div><span>{tx('Lần vượt lặp lại')}</span><b>{repeat === 0 && a.status === 'ACTIVE' ? tx('0 · liên tục trên ngưỡng') : String(repeat)}</b></div>
      </div>
      {a.closedAt && <p className="small">{tx('Đóng lúc {a} · {b}', { a: ngayGio(a.closedAt, tz), b: a.closedBy ?? '—' })}<br />{tx('Kết quả: {a}', { a: a.closeResult ?? '' })} · {tx('Nguyên nhân: {a}', { a: a.closeCause ?? '' })}</p>}
      <h4 className="ap-sub">{tx('Diễn biến')}</h4>
      {d ? <ul className="ap-timeline">{timeline.map((m, i) => <li key={i} className={'t-' + m.tone}><b>{ngayGio(new Date(m.at).toISOString(), tz)} · {m.title}</b>{m.sub && <span>{m.sub}</span>}</li>)}</ul>
        : <p className="muted small">…</p>}
      {d && (d.photos?.length ?? 0) > 0 && <div className="fc-thumbs">{d.photos!.map(p =>
        <a key={p.attachmentId} href={api.alarmPhotoUrl(a.episodeId, p.attachmentId)} target="_blank" rel="noreferrer" title={`${p.fileName} · ${ngayGio(p.at, tz)}`}>
          <img src={api.alarmPhotoUrl(a.episodeId, p.attachmentId)} alt={p.fileName} loading="lazy" /></a>)}</div>}
      {!a.closedAt && <div className="ap-actions">
        {a.awaitingAck && <button type="button" className="primary block" disabled={busy} onClick={() => void ack()}><Icon name="CheckCheck" />{tx('Tiếp nhận')}</button>}
        {admin && <div className="ap-row">
          <button type="button" onClick={() => setDlg('check')}><Icon name="ClipboardPenLine" />{tx('Ghi kiểm tra hiện trường')}</button>
          <button type="button" onClick={() => setDlg('close')}><Icon name="Archive" />{tx('Đóng…')}</button>
        </div>}
      </div>}
      <div className="ap-links">
        <button type="button" className="link small" onClick={() => openDataPage(project, { measurement: a.measurementId })}><Icon name="ChartLine" size={14} />{tx('Xem đồ thị')}</button>
        {a.pointId && <button type="button" className="link small" onClick={() => openOnMap(project, a.pointId)}><Icon name="MapPin" size={14} />{tx('Xem trên bản đồ')}</button>}
      </div>
      {d && a.pointId && <PointCameras projectId={project} pointId={a.pointId} admin={admin} episodeId={a.episodeId} />}
      {dlg === 'check' && <FieldCheckDialog title={tx('Ghi kiểm tra hiện trường · {a}', { a: a.measurementCode })} unit={a.unit} onClose={() => setDlg(null)}
        onSave={async f => { await saveAlarmFieldCheck(a, f); setDlg(null); await onChanged(); await reload() }} />}
      {dlg === 'close' && <CloseDialog a={a} tz={tz} onClose={() => setDlg(null)} onDone={async () => { setDlg(null); await onChanged(); onClose() }} />}
    </aside>
  )
}

/** Lưu phiếu kiểm tra hiện trường vào hồ sơ cảnh báo: số đọc + ghi chú rồi tải từng ảnh (dùng chung với Dam Safe 4.3). */
export async function saveAlarmFieldCheck(a: { episodeId: string; unit: string | null }, f: { value: number | null; note: string; files: File[] }) {
  const note = f.note || (f.files.length ? tx('Ảnh hiện trường') : '')
  const r = await api.alarmFieldCheck(a.episodeId, { checkedAt: null, value: f.value, unit: a.unit, note })
  for (const file of f.files) await api.alarmFieldCheckPhoto(a.episodeId, r.checkId, file)
  notify(f.files.length ? tx('Đã lưu kiểm tra hiện trường kèm {a} ảnh.', { a: f.files.length }) : tx('Đã lưu kiểm tra hiện trường.'))
}

/** 4.1 (35): Đóng hồ sơ – bắt buộc kết quả xử lý + nguyên nhân; chưa hồi phục thì phải ghi rõ lý do. */
function CloseDialog({ a, tz, onClose, onDone }: { a: AlarmItem; tz: string; onClose: () => void; onDone: () => Promise<void> }) {
  const [result, setResult] = useState(''), [cause, setCause] = useState(''), [why, setWhy] = useState('')
  const [error, setError] = useState<unknown>(null), [busy, setBusy] = useState(false)
  const recovered = a.status === 'CLEARED'
  const ok = result.trim() !== '' && cause.trim() !== '' && (recovered || why.trim() !== '')
  return <Modal title={tx('Đóng hồ sơ · {a}', { a: a.measurementCode })} onClose={onClose} dirty={result !== '' || cause !== '' || why !== ''}>
    <form onSubmit={async e => {
      e.preventDefault(); setBusy(true); setError(null)
      try { await api.closeAlarm(a.episodeId, { result: result.trim(), cause: cause.trim(), overrideReason: why.trim() || null }); notify(tx('Đã đóng hồ sơ {a}.', { a: a.measurementCode })); await onDone() }
      catch (x) { setError(x) } finally { setBusy(false) }
    }}>
      <div className={'alert ' + (recovered ? 'ok' : 'warn')}>{recovered ? tx('Số liệu đã hồi phục lúc {a}.', { a: ngayGio(a.clearedAt, tz) }) : tx('Số liệu CHƯA hồi phục dưới ngưỡng hết vượt – chỉ đóng được khi ghi rõ lý do.')}</div>
      <label>{tx('Kết quả xử lý (bắt buộc)')}<textarea rows={2} required value={result} onChange={e => setResult(e.target.value)} /></label>
      <label>{tx('Nguyên nhân (bắt buộc)')}<textarea rows={2} required value={cause} onChange={e => setCause(e.target.value)} /></label>
      {!recovered && <label>{tx('Lý do đóng khi chưa hồi phục (bắt buộc)')}<textarea rows={2} required value={why} onChange={e => setWhy(e.target.value)} /></label>}
      <p className="muted small">{tx('Đóng hồ sơ không xóa số liệu đo gốc và lịch sử. Nếu cảm biến lại lên cấp, hồ sơ tự mở lại.')}</p>
      <ErrorBox error={error} />
      <div className="actions"><button type="button" onClick={onClose}>{tx('Hủy')}</button><button type="submit" className="danger" disabled={busy || !ok}>{tx('Đóng hồ sơ')}</button></div>
    </form>
  </Modal>
}
