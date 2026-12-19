import { useCallback, useEffect, useState, type ReactNode } from 'react'
import { api, type AlarmItem, type AlarmRule, type MeasurementDef, type Project, type ThresholdLevelDef } from '../api'
import { useSharedProject, usePreferAlarmProject, openDataPage, openOnMap, readNav } from '../nav'
import { ErrorBox, Ico, Modal, NumField, SortTh } from '../ui'
import { Icon } from '../icons'
import { askText, notify } from '../actions'
import { kiemTraNguong, xemTruocNguong } from '../nguong'
import { sortRows, type SortState } from '../bang'
import { conLai, demChip, locCanhBao, type Chip } from '../canhbao'
import { msg, tx, type MsgRef, txOr } from '../lang/tx'
import { soDo } from '../so'
import { PointCameras } from './camera/CameraPanel'

const FRESH: Record<string, MsgRef> = { FRESH: msg('Mới'), STALE: msg('Số liệu cũ'), NO_DATA: msg('Chưa có số liệu') }

function fmt(iso: string | null | undefined) { return iso ? new Date(iso).toLocaleString() : '—' }
const num = (v: number | null | undefined, unit?: string | null) => soDo(v, unit) // GD-1: độ phân giải theo đơn vị
function levelClass(level: string) { return level === 'RED' ? 'tag err' : 'tag warn' }

function useProject() {
  const [projects, setProjects] = useState<Project[] | null>(null)
  const [project, setProject] = useSharedProject()
  usePreferAlarmProject(project, setProject, api.overviewHealth) // B5 (R04)
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { api.projects().then(p => { setProjects(p); if (!p.some(x => x.projectId === project) && p[0]) setProject(p[0].projectId) }, setError) }, []) // eslint-disable-line react-hooks/exhaustive-deps
  return { projects, project, setProject, error }
}


/**
 * Cảnh báo – Đang vượt / Lịch sử (hồ sơ giao diện v3 – 4.1, GD-2). Danh sách hồ sơ chưa đóng (hoặc đã đóng ở Lịch sử), chip Tất cả · Đỏ · Cam · Vàng · Quá hạn,
 * «Chỉ chưa tiếp nhận», tiêu đề cột sắp xếp; bấm dòng → ngăn Hồ sơ bên phải: Tiếp nhận (nút chính) · Ghi kiểm tra hiện trường · Đóng… (AITOGY).
 * Tiếp nhận / Đóng KHÔNG đổi cấp kỹ thuật; số liệu đo gốc giữ nguyên. "Không vượt ngưỡng" không đồng nghĩa công trình an toàn.
 */
export function AlarmsPage({ admin, go, mode = 'open' }: { admin: boolean; go: (r: string) => void; mode?: 'open' | 'history' }) {
  const { project, error: pe } = useProject()
  const [chip, setChip] = useState<Chip>('all')
  const [unacked, setUnacked] = useState(false)
  const [sort, setSort] = useState<SortState>(null)
  const [rows, setRows] = useState<AlarmItem[] | null>(null)
  const [sel, setSel] = useState<string | null>(() => readNav('canh-bao')?.o ?? null)
  const [error, setError] = useState<unknown>(null)
  const [now, setNow] = useState(Date.now())
  const load = useCallback(async () => {
    if (!project) return
    try {
      const all = await api.alarms(project, '', false)
      setRows(all.filter(a => mode === 'open' ? !a.closedAt : !!a.closedAt)); setNow(Date.now()); setError(null)
    } catch (e) { setError(e) }
  }, [project, mode])
  useEffect(() => { setRows(null); void load(); const t = setInterval(() => void load(), 30000); return () => clearInterval(t) }, [load])
  const counts = rows ? demChip(rows, now) : null
  const shown = rows ? sortRows(locCanhBao(rows, chip, unacked, now), sort, {
    muc: a => a.levelRank, cb: a => a.measurementCode, bd: a => a.levelSince ?? a.openedAt,
    xl: a => a.closedAt ? Number.MAX_SAFE_INTEGER : a.awaitingAck && a.ackDueAt ? new Date(a.ackDueAt).getTime() : Number.MAX_SAFE_INTEGER - 1,
  }) : null
  const cur = rows?.find(a => a.episodeId === sel) ?? null
  const CHIPS: [Chip, string][] = [['all', tx('Tất cả')], ['RED', tx('Đỏ')], ['ORANGE', tx('Cam')], ['YELLOW', tx('Vàng')], ['overdue', tx('Quá hạn')]]
  return (
    <>
      <div className="toolbar">
        {/* GD-3: dự án chọn ở khung (khung 01) – trang không còn ô chọn riêng */}
        {counts && <div className="chips" role="group">{CHIPS.filter(([k]) => k !== 'ORANGE' || counts.ORANGE > 0).map(([k, l]) =>
          <button key={k} type="button" className={'chip' + (chip === k ? ' on' : '')} onClick={() => setChip(k)}>{l} <b>{counts[k]}</b></button>)}</div>}
        {mode === 'open' && <label className="inline check"><input type="checkbox" checked={unacked} onChange={e => setUnacked(e.target.checked)} /> {tx('Chỉ chưa tiếp nhận')}</label>}
        <span className="grow" />
        {admin && <button type="button" onClick={() => go('canh-bao/cai-nguong')}>{tx('Cài ngưỡng')}</button>}
      </div>
      <ErrorBox error={pe ?? error} />
      {shown && shown.length === 0 && <section className="card"><p>{mode === 'open' ? tx('Không có hồ sơ cảnh báo nào cần xử lý.') : tx('Chưa có hồ sơ đã đóng.')}</p>
        <p className="muted small">{tx('Cảm biến chưa cấu hình ngưỡng sẽ không bao giờ báo vượt ngưỡng – xem cột "Cảnh báo" ở Tổng quan.')}</p></section>}
      {shown && shown.length > 0 && <div className={'alarm-layout' + (cur ? ' with-panel' : '')}>
        <section className="card">
          <table className="grid alarm-table"><thead><tr>
            <SortTh k="muc" s={sort} onSort={setSort}>{tx('Mức')}</SortTh><SortTh k="cb" s={sort} onSort={setSort}>{tx('Cảm biến')}</SortTh>
            <th>{tx('Giá trị / ngưỡng')}</th><SortTh k="bd" s={sort} onSort={setSort}>{tx('Bắt đầu')}</SortTh><th>{tx('Đỉnh')}</th><th>{tx('Số liệu')}</th>
            <SortTh k="xl" s={sort} onSort={setSort}>{tx('Xử lý')}</SortTh></tr></thead>
            <tbody>{shown.map(a => <tr key={a.episodeId} className={(a.episodeId === sel ? 'on ' : '') + (a.read ? '' : 'unread')} onClick={() => setSel(a.episodeId)} style={{ cursor: 'pointer' }}>
              <td className="nowrap"><span className={levelClass(a.level)}>{a.levelLabel}</span></td>
              <td className="mono nowrap">{a.measurementCode}</td>
              <td className="mono nowrap">{num(a.value, a.unit)} / {num(a.limit, a.unit)} {a.unit}</td>
              <td className="nowrap">{fmt(a.levelSince ?? a.openedAt)}</td>
              <td className="mono nowrap">{num(a.peak, a.unit)}</td>
              <td><span className={'tag ' + (a.freshness === 'FRESH' ? 'ok' : 'off')}>{txOr(FRESH[a.freshness], a.freshness)}</span></td>
              <td className="nowrap">{handlingText(a, now)}</td></tr>)}</tbody></table>
          <p className="muted small">{tx('Thông tin vượt ngưỡng tự động từ số đo hợp lệ. "Không vượt ngưỡng" không đồng nghĩa công trình an toàn. Số liệu cũ/mất kết nối không tự đóng cảnh báo.')}</p>
        </section>
        {cur && <AlarmPanel key={cur.episodeId} a={cur} project={project} admin={admin} onClose={() => setSel(null)} onChanged={load} />}
      </div>}
    </>
  )
}

/** Cột «Xử lý»: «Quá hạn 31 ngày · bậc 3» (4.1 – rút gọn) · «Trong hạn · còn 1 giờ 33 phút» · «Đã tiếp nhận» · «Đã đóng». */
function handlingText(a: AlarmItem, now: number): ReactNode {
  if (a.closedAt) return <span className="muted">{tx('Đã đóng {a}', { a: fmt(a.closedAt) })}</span>
  if (!a.awaitingAck) return <span className="ok-text">{tx('Đã tiếp nhận')}{a.ackedBy ? ` · ${a.ackedBy}` : ''}</span>
  const t = conLai(a.ackDueAt, now)
  if (!t) return <span className="err-text">{tx('Chưa tiếp nhận')}</span>
  return a.tier >= 2 ? <span className="err-text">{t} · {tx('bậc {a}', { a: a.tier })}</span> : <span>{tx('Trong hạn')} · {t}</span>
}

/** Ngăn Hồ sơ cảnh báo (bên phải): chi tiết + Tiếp nhận / Ghi kiểm tra hiện trường / Đóng… */
function AlarmPanel({ a, project, admin, onClose, onChanged }: { a: AlarmItem; project: string; admin: boolean; onClose: () => void; onChanged: () => Promise<void> }) {
  const [d, setD] = useState<Awaited<ReturnType<typeof api.alarm>> | null>(null)
  const [error, setError] = useState<unknown>(null)
  const [busy, setBusy] = useState(false)
  const [dlg, setDlg] = useState<'check' | 'close' | null>(null)
  const reload = useCallback(async () => { try { setD(await api.alarm(a.episodeId)) } catch (e) { setError(e) } }, [a.episodeId])
  useEffect(() => { void reload(); if (!a.read) void api.markAlarmRead(a.episodeId).catch(() => undefined) }, [reload]) // eslint-disable-line react-hooks/exhaustive-deps
  const ack = async () => {
    setBusy(true)
    try { await api.ackAlarm(a.episodeId); notify(tx('Đã tiếp nhận hồ sơ {a}.', { a: a.measurementCode })); await onChanged(); await reload() } catch (e) { setError(e) } finally { setBusy(false) }
  }
  return (
    <aside className="card alarm-panel">
      <header className="panel-head"><h3>{tx('Hồ sơ cảnh báo')} · <span className="mono">{a.measurementCode}</span></h3>
        <button type="button" className="icon" aria-label={tx('Đóng')} onClick={onClose}><Icon name="X" /></button></header>
      <ErrorBox error={error} />
      <dl>
        <dt>{tx('Mức')}</dt><dd><span className={levelClass(a.level)}>{a.levelLabel}</span> {a.status === 'ACTIVE' ? tx('đang vượt') : tx('đã hết vượt lúc {a}', { a: fmt(a.clearedAt) })}</dd>
        <dt>{tx('Giá trị mới nhất')}</dt><dd className="mono">{tx('{a} {b} (ngưỡng {c} {d}) · lớn nhất {e}', { a: num(a.value, a.unit), b: a.unit, c: num(a.limit, a.unit), d: a.unit, e: num(a.peak, a.unit) })}</dd>
        <dt>{tx('Bắt đầu')}</dt><dd>{fmt(a.levelSince ?? a.openedAt)}{a.ackDueAt && <> · {tx('hạn tiếp nhận {a}', { a: fmt(a.ackDueAt) })}</>}</dd>
        <dt>{tx('Tiếp nhận')}</dt><dd>{a.ackedAt ? tx('{a} lúc {b}', { a: a.ackedBy ?? '—', b: fmt(a.ackedAt) }) : <span className="err-text">{tx('Chưa tiếp nhận')}</span>}{a.awaitingAck && a.ackedAt && <> · {tx('lên cấp sau khi tiếp nhận – cần tiếp nhận lại')}</>}</dd>
        {a.closedAt && <><dt>{tx('Đã đóng')}</dt><dd>{tx('{a} lúc {b}', { a: a.closedBy ?? '—', b: fmt(a.closedAt) })}<br />{tx('Kết quả: {a}', { a: a.closeResult ?? '' })}<br />{tx('Nguyên nhân: {a}', { a: a.closeCause ?? '' })}{a.closeOverride && <><br />{tx('Lý do đóng khi chưa hồi phục: {a}', { a: a.closeOverride })}</>}</dd></>}
        <dt>{tx('Vị trí')}</dt><dd>{a.pointCode ? `${a.pointCode} – ${a.pointName ?? ''}` : '—'}</dd>
      </dl>
      {!a.closedAt && <div className="actions panel-actions">
        {a.awaitingAck && <button type="button" className="primary" disabled={busy} onClick={() => void ack()}><Icon name="CheckCheck" />{tx('Tiếp nhận')}</button>}
        {admin && <button type="button" onClick={() => setDlg('check')}><Icon name="ClipboardPenLine" />{tx('Ghi kiểm tra hiện trường')}</button>}
        {admin && <button type="button" className="danger" onClick={() => setDlg('close')}><Icon name="Archive" />{tx('Đóng…')}</button>}
      </div>}
      <div className="actions">
        <button type="button" className="small" onClick={() => openDataPage(project, { measurement: a.measurementId })}><Icon name="ChartLine" size={14} />{tx('Xem đồ thị')}</button>
        {a.pointId && <button type="button" className="small" onClick={() => openOnMap(project, a.pointId)}><Icon name="MapPin" size={14} />{tx('Xem trên bản đồ')}</button>}
      </div>
      {d && <>
        {a.pointId && <PointCameras projectId={project} pointId={a.pointId} admin={admin} episodeId={a.episodeId} />}
        {d.fieldChecks.length > 0 && <><h4>{tx('Kiểm tra hiện trường')}</h4>
          <table className="grid small"><thead><tr><th>{tx('Lúc')}</th><th>{tx('Số đọc cầm tay')}</th><th>{tx('Ghi chú')}</th><th>{tx('Người ghi')}</th></tr></thead>
            <tbody>{d.fieldChecks.map(f => <tr key={f.checkId}><td className="nowrap">{fmt(f.checkedAt)}</td><td className="mono">{f.handheldValue == null ? '—' : `${num(f.handheldValue, f.unit)} ${f.unit ?? ''}`}</td><td>{f.note}</td><td>{f.createdBy ?? '—'}</td></tr>)}</tbody></table></>}
        <h4>{tx('Diễn biến')}</h4>
        <table className="grid small"><thead><tr><th>#</th><th>{tx('Từ')}</th><th>{tx('Sang')}</th><th>{tx('Đo lúc')}</th><th>{tx('Giá trị')}</th></tr></thead>
          <tbody>{d.transitions.map(t => <tr key={t.seq}><td>{t.seq}</td><td>{t.fromLevel ?? tx('Bình thường')}</td><td>{t.toLevel ?? tx('Hết vượt')}</td><td>{fmt(t.changedAt)}</td><td className="mono">{num(t.value, a.unit)}</td></tr>)}</tbody></table>
        <p className="muted small">{tx('Quy tắc')}: {tx('Phiên bản {a}', { a: d.rule.revision })} · {d.rule.levels.map(l => `${l.labelVi}: ${l.conditions.map(c => `${c.comparator} ${c.limit}`).join(` ${tx('hoặc')} `)} ${d.rule.unit}`).join(' · ')}</p>
      </>}
      {dlg === 'check' && <FieldCheckDialog a={a} onClose={() => setDlg(null)} onDone={async () => { setDlg(null); await onChanged(); await reload() }} />}
      {dlg === 'close' && <CloseDialog a={a} onClose={() => setDlg(null)} onDone={async () => { setDlg(null); await onChanged(); onClose() }} />}
    </aside>
  )
}

/** 4.1 (34): phiếu kiểm tra hiện trường – số đọc cầm tay + ghi chú; lưu vào diễn biến hồ sơ. */
function FieldCheckDialog({ a, onClose, onDone }: { a: AlarmItem; onClose: () => void; onDone: () => Promise<void> }) {
  const [value, setValue] = useState(''), [note, setNote] = useState('')
  const [error, setError] = useState<unknown>(null), [busy, setBusy] = useState(false)
  const v = value.trim() === '' ? null : Number(value.replace(',', '.'))
  return <Modal title={tx('Ghi kiểm tra hiện trường · {a}', { a: a.measurementCode })} onClose={onClose} dirty={value !== '' || note !== ''}>
    <form onSubmit={async e => {
      e.preventDefault(); setBusy(true); setError(null)
      try { await api.alarmFieldCheck(a.episodeId, { checkedAt: null, value: v, unit: a.unit, note: note.trim() }); notify(tx('Đã lưu kiểm tra hiện trường.')); await onDone() }
      catch (x) { setError(x) } finally { setBusy(false) }
    }}>
      <NumField label={tx('Số đọc cầm tay')} unit={a.unit} value={value} onChange={setValue} />
      <label>{tx('Ghi chú')}<textarea rows={3} value={note} onChange={e => setNote(e.target.value)} placeholder={tx('Tình trạng đầu đo, hiện trường, ảnh đã chụp…')} /></label>
      <ErrorBox error={error} />
      <div className="actions"><button type="button" onClick={onClose}>{tx('Hủy')}</button>
        <button type="submit" className="primary" disabled={busy || (v == null && !note.trim()) || (v != null && !Number.isFinite(v))}>{tx('Lưu')}</button></div>
    </form>
  </Modal>
}

/** 4.1 (35): Đóng hồ sơ – bắt buộc kết quả xử lý + nguyên nhân; chưa hồi phục thì phải ghi rõ lý do. */
function CloseDialog({ a, onClose, onDone }: { a: AlarmItem; onClose: () => void; onDone: () => Promise<void> }) {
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
      <div className={'alert ' + (recovered ? 'ok' : 'warn')}>{recovered ? tx('Số liệu đã hồi phục lúc {a}.', { a: fmt(a.clearedAt) }) : tx('Số liệu CHƯA hồi phục dưới ngưỡng hết vượt – chỉ đóng được khi ghi rõ lý do.')}</div>
      <label>{tx('Kết quả xử lý (bắt buộc)')}<textarea rows={2} required value={result} onChange={e => setResult(e.target.value)} /></label>
      <label>{tx('Nguyên nhân (bắt buộc)')}<textarea rows={2} required value={cause} onChange={e => setCause(e.target.value)} /></label>
      {!recovered && <label>{tx('Lý do đóng khi chưa hồi phục (bắt buộc)')}<textarea rows={2} required value={why} onChange={e => setWhy(e.target.value)} /></label>}
      <p className="muted small">{tx('Đóng hồ sơ không xóa số liệu đo gốc và lịch sử. Nếu cảm biến lại lên cấp, hồ sơ tự mở lại.')}</p>
      <ErrorBox error={error} />
      <div className="actions"><button type="button" onClick={onClose}>{tx('Hủy')}</button><button type="submit" className="danger" disabled={busy || !ok}>{tx('Đóng hồ sơ')}</button></div>
    </form>
  </Modal>
}

// ------------------------------------------------------------------ Cài ngưỡng (hồ sơ giao diện v3 – 4.2; GD-4: Lưu nháp · Gửi phê duyệt · người duyệt khác người lập)
interface LevelForm { on: boolean; code: string; label: string; upper: string; lower: string; n: string; immediate: boolean; clear: string; ack: string; m: string; dur: string }
const blank = (code: string, label: string, on: boolean): LevelForm => ({ on, code, label, upper: '', lower: '', n: '2', immediate: false, clear: '', ack: '', m: '', dur: '' })
const STATUS_TAG: Record<string, [MsgRef, string]> = { DRAFT: [msg('Nháp'), 'off'], PENDING: [msg('Chờ duyệt'), 'warn'], ACTIVE: [msg('Hiệu lực'), 'ok'] }
const nOrNull = (s: string) => s.trim() === '' ? null : Number(s.replace(',', '.'))
const localInput = (d: Date) => new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 16)

export function ThresholdSetup() {
  const { project, error: pe } = useProject()
  const [meas, setMeas] = useState<MeasurementDef[]>([])
  const [rules, setRules] = useState<AlarmRule[]>([])
  const [edit, setEdit] = useState<MeasurementDef | null>(null)
  const [revoke, setRevoke] = useState<AlarmRule | null>(null)
  const [error, setError] = useState<unknown>(null)
  const load = useCallback(async () => {
    if (!project) return
    try { const [m, r] = await Promise.all([api.measurements(project), api.alarmRules(project)]); setMeas(m); setRules(r); setError(null) } catch (e) { setError(e) }
  }, [project])
  useEffect(() => { void load() }, [load])
  const current = (m: string) => rules.find(r => r.measurementId === m && r.status === 'ACTIVE')
  const waiting = (m: string) => rules.filter(r => r.measurementId === m && (r.status === 'DRAFT' || r.status === 'PENDING'))
  const act = async (f: () => Promise<void>, ok: string) => { try { await f(); notify(ok); await load() } catch (e) { setError(e) } }
  return (
    <>
      <ErrorBox error={pe ?? error} />
      <section className="card">
        <p className="muted small">{tx('Ngưỡng do kỹ sư dự án quyết định – hệ thống không có số ngưỡng mặc định. Cảm biến chưa đặt ngưỡng hiện "Chưa cấu hình ngưỡng", không hiện "Bình thường".')}
          {' '}{tx('Ngưỡng mới chỉ có hiệu lực khi được phê duyệt; người duyệt phải khác người lập.')}</p>
        <table className="grid"><thead><tr><th>{tx('Cảm biến')}</th><th>{tx('Đơn vị')}</th><th>{tx('Ngưỡng hiện hành')}</th><th>{tx('Bản chờ')}</th><th></th></tr></thead>
          <tbody>{meas.map(m => {
            const r = current(m.measurementId)
            return <tr key={m.measurementId}><td className="mono">{m.code}</td><td>{m.canonicalUnit}</td>
              <td>{r ? r.levels.map(l => <span key={l.code} className={levelClass(l.code) + ' small'}>{l.labelVi} {l.conditions.map(c => `${c.comparator} ${c.limit}`).join(' / ')}</span>) : <span className="muted">{tx('Chưa cấu hình')}</span>}
                {r && <span className="muted small"> {tx('· phiên bản {a} từ {b}', { a: r.revision, b: fmt(r.effectiveFrom) })}</span>}</td>
              <td>{waiting(m.measurementId).map(w => <div key={w.ruleId} className="nowrap">
                <span className={'tag small ' + (STATUS_TAG[w.status]?.[1] ?? '')}>{txOr(STATUS_TAG[w.status]?.[0], w.status)} · {tx('phiên bản {a}', { a: w.revision })}</span>
                {w.revokedReason && <span className="muted small"> {w.revokedReason}</span>}
                {w.status === 'DRAFT' && <button className="small" onClick={() => void act(() => api.submitAlarmRule(w.ruleId), tx('Đã gửi phê duyệt.'))}><Icon name="Send" size={14} />{tx('Gửi phê duyệt')}</button>}
                {w.status === 'PENDING' && <><button className="small primary" onClick={() => void act(() => api.approveAlarmRule(w.ruleId), tx('Đã phê duyệt – ngưỡng có hiệu lực từ {a}.', { a: fmt(w.effectiveFrom) }))}>{tx('Duyệt')}</button>
                  <button className="small" onClick={async () => { const why = await askText(tx('Lý do trả lại'), { okLabel: tx('Trả lại') }); if (why?.trim()) await act(() => api.rejectAlarmRule(w.ruleId, why.trim()), tx('Đã trả lại bản nháp.')) }}>{tx('Trả lại')}</button></>}
              </div>)}</td>
              <td className="nowrap"><button className="small" onClick={() => setEdit(m)}>{r ? tx('Sửa') : tx('Đặt ngưỡng')}</button>{r && <button className="small" onClick={() => setRevoke(r)}>{tx('Bỏ ngưỡng')}</button>}</td></tr>
          })}</tbody></table>
      </section>
      {edit && <RuleForm project={project} m={edit} all={meas} current={current(edit.measurementId)} onClose={() => setEdit(null)} onDone={load} />}
      {revoke && <RevokeForm rule={revoke} onClose={() => setRevoke(null)} onDone={load} />}
    </>
  )
}

function RuleForm({ project, m, all, current, onClose, onDone }: { project: string; m: MeasurementDef; all: MeasurementDef[]; current?: AlarmRule; onClose: () => void; onDone: () => Promise<void> }) {
  const init = (code: string, label: string, rank: number): LevelForm => {
    const l = current?.levels.find(x => x.code === code) ?? current?.levels.find(x => x.rank === rank && rank !== 2)
    if (!l) return blank(code, label, code === 'YELLOW' || (code === 'RED' && !current))
    return { on: true, code, label, upper: String(l.conditions.find(c => c.comparator.startsWith('>'))?.limit ?? ''), lower: String(l.conditions.find(c => c.comparator.startsWith('<'))?.limit ?? ''),
      n: String(l.consecutiveValidCount), immediate: l.immediate, clear: l.clear ? String(l.clear.limit) : '', ack: l.ackMinutes != null ? String(l.ackMinutes) : '',
      m: l.windowCount != null ? String(l.windowCount) : '', dur: l.minDurationMinutes != null ? String(l.minDurationMinutes) : '' }
  }
  // 4.2: ba cấp Vàng · Cam · Đỏ (Cam tùy chọn)
  const [levels, setLevels] = useState<LevelForm[]>([init('YELLOW', tx('Vàng'), 1), init('ORANGE', tx('Cam'), 2), init('RED', tx('Đỏ'), 3)])
  const [kind, setKind] = useState<'ABSOLUTE' | 'RATE'>(current?.levels[0]?.kind === 'RATE' ? 'RATE' : 'ABSOLUTE')
  const [source, setSource] = useState(current?.sourceDocument ?? '')
  const [from, setFrom] = useState(() => localInput(new Date(Date.now() + 60000)))
  const [more, setMore] = useState<string[]>([])
  const [pickMore, setPickMore] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const set = (i: number, p: Partial<LevelForm>) => setLevels(ls => ls.map((l, j) => j === i ? { ...l, ...p } : l))
  const on = levels.filter(l => l.on)
  const fromMs = new Date(from).getTime()
  const problems = kiemTraNguong(on.map(l => ({ code: l.code, upper: nOrNull(l.upper), lower: nOrNull(l.lower), clear: nOrNull(l.clear), n: Number(l.n) || 1, immediate: l.immediate })),
    source, fromMs, Date.now())
  const sameUnit = all.filter(x => x.measurementId !== m.measurementId && x.canonicalUnit === m.canonicalUnit)
  // 4.2 «Xem trước 30 ngày»: áp thử bộ ngưỡng đang soạn lên số liệu 30 ngày qua của cảm biến này (không ghi gì).
  const [hist, setHist] = useState<{ t: number; v: number }[] | null>(null)
  useEffect(() => {
    const to = new Date(); const fromD = new Date(to.getTime() - 30 * 86400000)
    api.dataSeries(project, [m.measurementId], fromD.toISOString(), to.toISOString(), 'RAW', null, 5000)
      .then(pg => setHist(pg.rows.flatMap(r => { const c = r.cells[0]; return c?.avg != null && (c.quality == null || c.quality === 'VALID') ? [{ t: new Date(r.t).getTime(), v: c.avg }] : [] })))
      .catch(() => setHist([]))
  }, [project, m.measurementId])
  const preview = hist ? xemTruocNguong(hist, on.map(l => ({ code: l.code, upper: nOrNull(l.upper), lower: nOrNull(l.lower), n: Number(l.n) || 1, immediate: l.immediate })), kind) : null
  const save = async (mode: 'DRAFT' | 'SUBMIT') => {
    setError(null)
    const body: ThresholdLevelDef[] = on.map((l, i) => {
      const conds = [...(l.upper.trim() ? [{ comparator: '>', limit: Number(l.upper.replace(',', '.')) }] : []), ...(l.lower.trim() ? [{ comparator: '<', limit: Number(l.lower.replace(',', '.')) }] : [])]
      const up = l.upper.trim() !== ''
      return { code: l.code, rank: i + 1, labelVi: l.label, kind, conditions: conds, consecutiveValidCount: Number(l.n) || 1, immediate: l.immediate,
        clear: l.clear.trim() ? { comparator: up ? '<' : '>', limit: Number(l.clear.replace(',', '.')) } : null, consecutiveClearCount: 1,
        ackMinutes: l.ack.trim() ? Number(l.ack) : null, windowCount: l.m.trim() ? Number(l.m) : null, minDurationMinutes: l.dur.trim() ? Number(l.dur) : null }
    })
    if (body.some(b => b.conditions.length === 0)) { setError(tx('Mỗi mức đang bật cần ít nhất ngưỡng trên hoặc ngưỡng dưới.')); return }
    setBusy(true)
    try {
      // 4.2 (46): áp cùng bộ ngưỡng cho các cảm biến cùng loại, cùng đơn vị đã chọn (mỗi cảm biến một bản)
      for (const id of [m.measurementId, ...more])
        await api.createAlarmRule(project, { measurementId: id, levels: body, effectiveFrom: new Date(fromMs).toISOString(), phase: null, sourceDocument: source.trim(), note: null, mode })
      notify(mode === 'DRAFT' ? tx('Đã lưu nháp – chưa có hiệu lực.') : tx('Đã gửi phê duyệt {a} cảm biến.', { a: 1 + more.length }))
      onClose(); await onDone()
    } catch (err) { setError(err) } finally { setBusy(false) }
  }
  const foot = <>
    <span className="foot-note">{problems.length ? <span className="err-text">{problems[0]}</span> : current ? tx('Khi được duyệt sẽ thành phiên bản mới; phiên bản {a} kết thúc tại thời điểm hiệu lực, lịch sử cảnh báo giữ nguyên.', { a: current.revision }) : ''}</span>
    <div className="actions"><button type="button" onClick={onClose}>{tx('Hủy')}</button>
      <button type="button" disabled={busy || !source.trim()} onClick={() => void save('DRAFT')}><Icon name="Save" />{tx('Lưu nháp')}</button>
      <button type="button" className="primary" disabled={busy || problems.length > 0} onClick={() => void save('SUBMIT')}><Icon name="Send" />{tx('Gửi phê duyệt')}</button></div>
  </>
  return (
    <Modal title={tx('Ngưỡng cảnh báo – {a} ({b})', { a: m.code, b: m.canonicalUnit })} onClose={onClose} wide footer={foot}>
      <form id="rule-form" className="modal-form" onSubmit={e => e.preventDefault()}>
        <div className="form-grid">
          <label className="span2">{tx('Loại ngưỡng')}<select value={kind} onChange={e => setKind(e.target.value as 'ABSOLUTE' | 'RATE')}>
            <option value="ABSOLUTE">{tx('Giá trị tuyệt đối')}</option><option value="RATE">{tx('Tốc độ thay đổi')}</option></select></label>
          <label className="span2">{tx('Hiệu lực từ')}<input type="datetime-local" value={from} onChange={e => setFrom(e.target.value)} /></label>
        </div>
        <p className="muted small">{tx('Vượt khi giá trị')} <b>{tx('lớn hơn ngưỡng trên')}</b> {tx('hoặc')} <b>{tx('nhỏ hơn ngưỡng dưới')}</b> {tx('(điền một hoặc cả hai). Vàng < Cam < Đỏ; ngưỡng hồi phục thấp hơn ngưỡng vượt.')}</p>
        {levels.map((l, i) => <fieldset key={l.code} className={l.code === 'RED' ? 'lv-r' : 'lv-y'}>
          <legend><Ico name="alarm" />{tx('Mức {a}', { a: l.label })}
            {l.code !== 'YELLOW' && <label className="legend-note check"><input type="checkbox" checked={l.on} onChange={e => set(i, { on: e.target.checked })} /> {tx('Dùng mức này')}</label>}</legend>
          {l.on && <div className="form-grid">
            <NumField label={tx('Ngưỡng trên (vượt khi >)')} unit={kind === 'RATE' ? `${m.canonicalUnit}/${tx('ngày')}` : m.canonicalUnit} value={l.upper} onChange={v => set(i, { upper: v })} />
            <NumField label={tx('Ngưỡng dưới (vượt khi <)')} unit={kind === 'RATE' ? `${m.canonicalUnit}/${tx('ngày')}` : m.canonicalUnit} value={l.lower} onChange={v => set(i, { lower: v })} />
            <NumField label={tx('Hồi phục khi')} unit={m.canonicalUnit} value={l.clear} onChange={v => set(i, { clear: v })} />
            <NumField label={tx('Số lần đo xác nhận')} unit={tx('lần')} value={l.n} onChange={v => set(i, { n: v })} />
            <NumField label={tx('Hạn tiếp nhận')} unit={tx('phút')} value={l.ack} onChange={v => set(i, { ack: v })} />
            <NumField label={tx('Trong M lần đo gần nhất (N trong M, tùy chọn)')} unit={tx('lần')} value={l.m} onChange={v => set(i, { m: v })} />
            <NumField label={tx('Vượt liên tục tối thiểu (tùy chọn)')} unit={tx('phút')} value={l.dur} onChange={v => set(i, { dur: v })} />
            <label className="check span4"><input type="checkbox" checked={l.immediate} onChange={e => set(i, { immediate: e.target.checked })} /> {tx('Báo ngay ở lần vượt đầu tiên')}</label>
          </div>}
        </fieldset>)}
        <fieldset>
          <legend><Ico name="info" />{tx('Căn cứ và phạm vi')}</legend>
          <div className="form-grid">
            <label className="span4">{tx('Căn cứ (bắt buộc – văn bản, điều, bảng)')}<input required maxLength={300} value={source} onChange={e => setSource(e.target.value)} /></label>
            <div className="span4">
              <button type="button" className="small" disabled={sameUnit.length === 0} onClick={() => setPickMore(v => !v)}><Icon name="ListPlus" size={14} />{tx('Áp cho nhiều cảm biến…')}</button>
              {more.length > 0 && <span className="muted small"> {tx('Sẽ áp cho: {a}', { a: [m.code, ...sameUnit.filter(x => more.includes(x.measurementId)).map(x => x.code)].join(', ') })}</span>}
              {pickMore && <div className="pick-more">{sameUnit.map(x => <label key={x.measurementId} className="check"><input type="checkbox" checked={more.includes(x.measurementId)}
                onChange={e => setMore(v => e.target.checked ? [...v, x.measurementId] : v.filter(y => y !== x.measurementId))} /> <span className="mono">{x.code}</span></label>)}</div>}
            </div>
          </div>
        </fieldset>
        <fieldset>
          <legend><Icon name="CalendarRange" size={14} />{tx('Xem trước 30 ngày')}</legend>
          {preview == null ? <p className="muted small">{tx('Đang tải số liệu…')}</p>
            : hist!.length === 0 ? <p className="muted small">{tx('Chưa có số liệu 30 ngày qua để áp thử.')}</p>
            : <><table className="grid small"><thead><tr><th>{tx('Mức')}</th><th>{tx('Số lần đo vượt')}</th><th>{tx('Số lần sẽ báo')}</th><th>{tx('Lần báo đầu tiên')}</th></tr></thead>
              <tbody>{preview.map((r, i) => <tr key={r.code}><td>{on[i].label}</td><td className="num">{r.points}</td><td className="num"><b>{r.episodes}</b></td><td>{r.firstAt ? new Date(r.firstAt).toLocaleString() : '—'}</td></tr>)}</tbody></table>
              <p className="muted small">{tx('Áp thử bộ ngưỡng đang soạn lên {a} lần đo trong 30 ngày qua (bỏ số nghi vấn). Chỉ để tham khảo – không tạo cảnh báo.', { a: hist!.length })}</p></>}
        </fieldset>
        {problems.length > 1 && <ul className="err-text small">{problems.map(p => <li key={p}>{p}</li>)}</ul>}
        <ErrorBox error={error} />
      </form>
    </Modal>
  )
}

function RevokeForm({ rule, onClose, onDone }: { rule: AlarmRule; onClose: () => void; onDone: () => Promise<void> }) {
  const [reason, setReason] = useState('')
  const [error, setError] = useState<unknown>(null)
  return (
    <Modal title={tx('Bỏ ngưỡng – {a}', { a: rule.measurementCode })} onClose={onClose}
      footer={<><span className="foot-note">{tx('Cảm biến sẽ chuyển về "Chưa cấu hình ngưỡng". Cảnh báo đang mở không tự đóng.')}</span>
        <div className="actions"><button type="button" onClick={onClose}>{tx('Hủy')}</button><button type="submit" form="revoke-form" className="primary danger">{tx('Bỏ ngưỡng')}</button></div></>}>
      <form id="revoke-form" className="modal-form" onSubmit={async e => { e.preventDefault(); try { await api.revokeAlarmRule(rule.ruleId, reason.trim()); onClose(); await onDone() } catch (err) { setError(err) } }}>
        <fieldset>
          <legend><Ico name="alarm" />{tx('Lý do')}</legend>
          <div className="form-grid"><label className="span4">{tx('Lý do (bắt buộc – thay đổi cách cảnh báo)')}<input required maxLength={500} value={reason} onChange={e => setReason(e.target.value)} /></label></div>
        </fieldset>
        <ErrorBox error={error} />
      </form>
    </Modal>
  )
}
