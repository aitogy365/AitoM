import { useCallback, useEffect, useMemo, useState } from 'react'
import { Icon } from '../../icons'
import { api, type Me, type Project } from '../../api'
import { ds, MECH_LABEL, MECHANISMS, newKey, ROLES, type ChannelRow, type DamSummary, type EventDetail, type FieldLogRow, type ReportRow, type SafetyEvent } from '../../damsafe'
import { msg, tx, type MsgRef } from '../../lang/tx'
import { useSharedProject, usePreferAlarmProject } from '../../nav'
import { ErrorBox, Ico, Modal } from '../../ui'
import { gioGanNhat } from '../../daynoi'
import { FieldCheckDialog, saveAlarmFieldCheck, type FieldCheckData } from '../FieldCheckForm'
import { DsUplift } from './DsUplift'
import { DsAnalysis, DsDiagram } from './DsAnalysis'
import { DsConfigPanel } from './DsConfig'

/**
 * Menu "Dam Safe" – AitoDam Safety (R09; QĐ chủ dự án 30/11/2026). Ba lớp hiển thị CÙNG nguồn sự kiện và bằng chứng:
 * Công nhân (hiện tượng – vị trí – thời điểm – mức – việc cần làm – người nhận), Kỹ sư (dữ liệu, mô hình, sai số, phiên bản), Quản lý (cơ chế, việc cần quyết).
 * Khách hàng chỉ xem nhưng được cung cấp ĐẦY ĐỦ cả ba lớp và báo cáo (Q2); thao tác xử lý, cấu hình, thông báo: AITOGY.
 * Không bao giờ hiển thị "an toàn"; thiếu dữ liệu hiển thị riêng (R07.6).
 */
export type Layer = 'WORKER' | 'ENGINEER' | 'MANAGER'
const LAYERS: [Layer, MsgRef][] = [['WORKER', msg('Công nhân')], ['ENGINEER', msg('Kỹ sư')], ['MANAGER', msg('Quản lý')]]
const TABS: [string, MsgRef, boolean][] = [
  ['tong-quan', msg('Tổng quan'), false], ['su-kien', msg('Sự kiện'), false], ['so-do', msg('Sơ đồ'), false], ['phan-tich', msg('Phân tích'), false],
  ['hien-truong', msg('Hiện trường & ca trực'), false], ['bao-cao', msg('Báo cáo'), false], ['cau-hinh', msg('Cấu hình đập'), true], ['thong-bao', msg('Kênh thông báo'), true],
]
export const ROLE_LABEL: Record<string, MsgRef> = {
  RESERVOIR_UP: msg('Mực nước thượng lưu'), RESERVOIR_DOWN: msg('Mực nước hạ lưu'), AIR_TEMP: msg('Nhiệt độ không khí'), WATER_TEMP: msg('Nhiệt độ nước'),
  BAROMETRIC: msg('Khí áp'), DISPLACEMENT: msg('Chuyển vị'), PIEZOMETER: msg('Áp lực nước lỗ rỗng / đẩy nổi'), DRAIN_PIEZOMETER: msg('Áp lực hàng thoát nước'),
  SEEPAGE_FLOW: msg('Lưu lượng thấm'), STRAIN: msg('Biến dạng'), NO_STRESS: msg('Biến dạng không ứng suất'), REBAR: msg('Ứng suất cốt thép'), JOINT: msg('Khe / vết nứt'),
  CONCRETE_TEMP: msg('Nhiệt độ bê tông'),
}
export { MECH_LABEL } // GD-v3 4.1: danh mục cơ chế chuyển sang damsafe.ts (dùng chung với Cảnh báo)
export const STATUS_LABEL: Record<string, MsgRef> = {
  NEW: msg('Mới'), ACKNOWLEDGED: msg('Đã tiếp nhận'), INVESTIGATING: msg('Đang xác minh'), ACTION_PENDING: msg('Đang xử lý'), RESOLVED: msg('Đã xử lý'), CLOSED: msg('Đã đóng'),
  REOPENED: msg('Mở lại'), DUPLICATE_LINKED: msg('Trùng – đã gộp'), CANNOT_VERIFY: msg('Không xác minh được'),
}
export const lbl = (m: Record<string, MsgRef>, k: string) => m[k] ? tx(m[k]) : k

export function fmtT(t: string | null | undefined, tz: string) {
  if (!t) return '—'
  try { return new Intl.DateTimeFormat('vi-VN', { timeZone: tz, day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' }).format(new Date(t)) } catch { return t }
}
export const num = (v: number | null | undefined, d = 2) => v == null || !Number.isFinite(v) ? '—' : v.toLocaleString('vi-VN', { maximumFractionDigits: d, minimumFractionDigits: 0 })

/** Mức cảnh báo: luôn có NHÃN + biểu tượng (không chỉ dùng màu – R07.6). */
export function LevelTag({ e }: { e: Pick<SafetyEvent, 'levelRank' | 'levelLabel' | 'source'> }) {
  const cls = e.levelRank >= 3 ? 'err' : e.levelRank >= 1 ? 'warn' : ''
  return <span className={'tag ' + cls}><Ico name={e.levelRank > 0 ? 'alarm' : 'info'} size={12} /> {e.levelLabel ?? (e.levelRank > 0 ? tx('Cấp {a}', { a: e.levelRank }) : tx('Cần xác minh'))}</span>
}

export function DamSafePage({ me, tab, go }: { me: Me; tab?: string; go: (r: string) => void }) {
  const admin = me.role === 'AITOGY_ADMIN'
  const [projects, setProjects] = useState<Project[] | null>(null)
  const [project, setProject] = useSharedProject()
  usePreferAlarmProject(project, setProject, api.overviewHealth) // B5 (R04)
  const [dams, setDams] = useState<DamSummary[] | null>(null)
  const [dam, setDam] = useState<string>('')
  const [layer, setLayer] = useState<Layer>(() => { try { return (localStorage.getItem('aito.ds.layer') as Layer) || 'WORKER' } catch { return 'WORKER' } })
  const [error, setError] = useState<unknown>(null)
  const [tick, setTick] = useState(0)
  useEffect(() => { try { localStorage.setItem('aito.ds.layer', layer) } catch { /* bỏ qua */ } }, [layer])
  useEffect(() => { api.projects().then(p => { setProjects(p); if (!p.some(x => x.projectId === project) && p[0]) setProject(p[0].projectId) }, setError) }, []) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => {
    if (!project) return
    setDams(null)
    ds.dams(project).then(d => { setDams(d); setDam(x => d.some(y => y.damId === x) ? x : d[0]?.damId ?? '') }, setError)
  }, [project, tick])
  // tự làm mới tổng quan mỗi 60 s (luồng cảnh báo khẩn chạy ở máy chủ 15 s)
  useEffect(() => { const h = window.setInterval(() => setTick(t => t + 1), 60000); return () => window.clearInterval(h) }, [])
  const p = projects?.find(x => x.projectId === project)
  const d = dams?.find(x => x.damId === dam)
  const cur = TABS.find(t => t[0] === tab && (!t[2] || admin))?.[0] ?? 'tong-quan'
  const tz = p?.timezone ?? 'Asia/Ho_Chi_Minh'
  const refresh = useCallback(() => setTick(t => t + 1), [])

  return <div className="ds-page">
    <ErrorBox error={error} />
    <div className="ds-head card">
      <div className="ds-pick">
        {/* GD-3 (hồ sơ v3 – khung 01): dự án chọn ở thanh trên cùng, dùng chung mọi trang */}
        {dams && dams.length > 0 && <label><span className="field-label">{tx('Đập')}</span>
          <select value={dam} onChange={e => setDam(e.target.value)}>{dams.map(x => <option key={x.damId} value={x.damId}>{x.name}</option>)}</select></label>}
      </div>
      <div className="seg" role="radiogroup" aria-label={tx('Lớp hiển thị')}>
        {LAYERS.map(([k, l]) => <button key={k} type="button" role="radio" aria-checked={layer === k} className={layer === k ? 'on' : ''} onClick={() => setLayer(k)}>{tx(l)}</button>)}
      </div>
    </div>
    {dams && dams.length === 0 && p && <NoDam project={p} admin={admin} onCreated={refresh} />}
    {d && p && <>
      <nav className="tabs" aria-label={tx('Dam Safe')}>
        {TABS.filter(t => !t[2] || admin).map(([id, l]) => <button key={id} type="button" className={cur === id ? 'on' : ''} onClick={() => go(`dam-safe/${id}`)}>{tx(l)}</button>)}
      </nav>
      {cur === 'tong-quan' && <Overview p={p} d={d} layer={layer} tz={tz} go={go} admin={admin} />}
      {cur === 'su-kien' && <Events p={p} d={d} layer={layer} tz={tz} admin={admin} onChange={refresh} />}
      {cur === 'so-do' && <DsDiagram p={p} d={d} tz={tz} />}
      {cur === 'phan-tich' && <DsAnalysis p={p} d={d} layer={layer} tz={tz} admin={admin} />}
      {cur === 'hien-truong' && <Field p={p} d={d} tz={tz} admin={admin} />}
      {cur === 'bao-cao' && <Reports p={p} d={d} tz={tz} />}
      {cur === 'cau-hinh' && admin && <DsConfigPanel p={p} d={d} onSaved={refresh} />}
      {cur === 'thong-bao' && admin && <Channels p={p} d={d} tz={tz} />}
    </>}
  </div>
}

function NoDam({ project, admin, onCreated }: { project: Project; admin: boolean; onCreated: () => void }) {
  const [name, setName] = useState(''); const [kind, setKind] = useState('DAM_GRAVITY'); const [datum, setDatum] = useState(''); const [err, setErr] = useState<unknown>(null)
  return <section className="card">
    <h2><Ico name="project" /> {tx('Dự án {a} chưa có hồ sơ đập', { a: project.code })}</h2>
    <p className="muted">{tx('Dam Safe áp dụng cho đập bê tông trọng lực, RCC và đập vòm. Tạo hồ sơ đập rồi khai báo cấu hình (cảm biến, mặt cắt, thông số) theo hồ sơ thiết kế của chính đập.')}</p>
    {admin && <div className="form-grid">
      <label><span className="field-label">{tx('Tên đập')}</span><input value={name} onChange={e => setName(e.target.value)} maxLength={120} /></label>
      <label><span className="field-label">{tx('Loại đập')}</span><select value={kind} onChange={e => setKind(e.target.value)}>
        <option value="DAM_GRAVITY">{tx('Bê tông trọng lực')}</option><option value="DAM_RCC">{tx('Bê tông đầm lăn (RCC)')}</option><option value="DAM_ARCH">{tx('Vòm')}</option></select></label>
      <label><span className="field-label">{tx('Hệ cao độ')}</span><input value={datum} onChange={e => setDatum(e.target.value)} placeholder={tx('vd. Hòn Dấu – VN-2000')} /></label>
      <div className="actions"><button className="primary" disabled={!name.trim()} onClick={async () => {
        try { await ds.createDam(project.projectId, { kind, name: name.trim(), verticalDatum: datum.trim() || null }); onCreated() } catch (e) { setErr(e) }
      }}>{tx('Tạo hồ sơ đập')}</button></div>
    </div>}
    <ErrorBox error={err} />
  </section>
}

// ============================================================ OC-01 tổng quan (hồ sơ giao diện v3 – 4.3)
const LV_OF = (e: Pick<SafetyEvent, 'levelRank' | 'levelCode'>) => e.levelCode === 'RED' || (!e.levelCode && e.levelRank >= 3) ? 'lv-red'
  : e.levelCode === 'ORANGE' || (!e.levelCode && e.levelRank === 2) ? 'lv-orange' : e.levelRank > 0 ? 'lv-yellow' : 'lv-none'

/**
 * Lưu phiếu «Ghi kiểm tra hiện trường» DÙNG CHUNG với Cảnh báo 4.1: sự kiện từ hồ sơ vượt ngưỡng → lưu vào hồ sơ cảnh báo (kèm ảnh) và ghi một dòng
 * FIELD_CHECK vào dòng thời gian sự kiện; sự kiện khác → FIELD_CHECK + ảnh đính kèm sự kiện.
 */
export async function saveDsFieldCheck(pj: string, e: Pick<SafetyEvent, 'eventId' | 'alarmEpisodeId'>, unit: string | null, f: FieldCheckData, flags?: { turbidOrMaterial: boolean; sinkholeOrWetSpot: boolean }) {
  if (e.alarmEpisodeId) await saveAlarmFieldCheck({ episodeId: e.alarmEpisodeId, unit }, f)
  const note = [f.value != null ? tx('Số đọc cầm tay: {a} {b}', { a: f.value, b: unit ?? '' }) : '', f.note,
    f.files.length ? (e.alarmEpisodeId ? tx('{a} ảnh lưu trong hồ sơ cảnh báo', { a: f.files.length }) : tx('{a} ảnh đính kèm', { a: f.files.length })) : ''].filter(Boolean).join(' · ')
  await ds.act(pj, e.eventId, { type: 'FIELD_CHECK', idempotencyKey: newKey(), note: note || tx('Ghi kiểm tra hiện trường'), ...flags })
  if (!e.alarmEpisodeId) for (const file of f.files) await ds.upload(pj, file, e.eventId)
}

function Overview({ p, d, layer, tz, go, admin }: { p: Project; d: DamSummary; layer: Layer; tz: string; go: (r: string) => void; admin: boolean }) {
  const [evs, setEvs] = useState<SafetyEvent[] | null>(null)
  const [check, setCheck] = useState<SafetyEvent | null>(null) // 4.3 (30): cùng tên, cùng phiếu với 4.1
  const [busy, setBusy] = useState<string | null>(null)
  const [err, setErr] = useState<unknown>(null)
  const reloadEvs = useCallback(() => ds.events(p.projectId, { damId: d.damId, status: 'OPEN' }).then(r => setEvs(r.rows), () => setEvs([])), [p.projectId, d.damId])
  useEffect(() => { void reloadEvs() }, [reloadEvs, d.openEvents])
  // 4.3 (29): Tiếp nhận ngay từ Tổng quan (như Cảnh báo)
  const ack = async (e: SafetyEvent) => { setBusy(e.eventId); try { await ds.act(p.projectId, e.eventId, { type: 'ACKNOWLEDGE', idempotencyKey: newKey(), note: null }); await reloadEvs() } catch (x) { setErr(x) } finally { setBusy(null) } }
  const unitOf = (e: SafetyEvent) => d.sensors.find(s => s.pointId != null && s.pointId === e.pointId)?.unit ?? null
  return <>
    <div className="ds-kpi5">
      <div className={'ds-kpi' + (d.openEvents > 0 ? ' hot' : '')}><span>{tx('Sự kiện đang mở')}</span><b className={d.openEvents ? 'err-text' : ''}>{d.openEvents}</b></div>
      <div className="ds-kpi"><span>{tx('Quá hạn tiếp nhận')}</span><b className={d.overdue ? 'err-text' : ''}>{d.overdue}</b></div>
      <div className="ds-kpi"><span>{tx('Điều kiện còn vượt')}</span><b>{d.activeConditions}</b></div>
      <div className="ds-kpi"><span>{tx('Cảm biến mất / cũ số liệu')}</span><b className={d.dataMissing ? 'err-text' : ''}>{d.dataMissing} / {d.sensors.length}</b></div>
      <div className="ds-kpi"><span>{tx('Phân tích gần nhất')}</span><b>{gioGanNhat(d.lastAnalysis, tz, Date.now(), tx('hôm nay'))}</b></div>
    </div>
    <ErrorBox error={err} />
    {d.openEvents === 0 && <div className="alert warn small"><Ico name="info" /> {tx('Không có cảnh báo đang mở. Điều này KHÔNG có nghĩa là đập an toàn – xem tình trạng dữ liệu cảm biến bên dưới.')}</div>}
    {!d.configured && <div className="alert warn"><Ico name="info" /> {tx('Đập chưa được cấu hình: chưa gán cảm biến, mặt cắt và thông số – chưa phân tích được.')}</div>}
    <div className={'ds-ov' + (layer === 'WORKER' ? ' worker' : '')}>
      {layer !== 'WORKER' && <section className="card ds-up-card"><DsUplift p={p} d={d} evs={evs ?? []} /></section>}
      <section className="card ds-todo-card">
        <h3>{tx('Việc cần làm ngay')}</h3>
        {evs === null ? <p className="muted">…</p> : evs.length === 0 ? <p className="muted">{tx('Không có sự kiện đang mở.')}</p> :
          <ul className="ds-jobs">{evs.slice(0, 8).map((e, i) => <li key={e.eventId} className={'ds-job ' + LV_OF(e)}>
            <div className="ds-job-head"><span className={'ds-job-tag ' + LV_OF(e)}>{e.levelLabel ?? (e.levelRank > 0 ? tx('Cấp {a}', { a: e.levelRank }) : tx('Cần xác minh'))}{e.overdue ? ` · ${tx('quá hạn')}` : ''}</span>
              <b className="mono">{e.location}</b></div>
            <p>{e.actionVi ?? e.titleVi}</p>
            <p className="muted small">{tx('Người nhận: {a}', { a: e.responsible ?? '—' })} · {tx('Cơ chế: {a}', { a: lbl(MECH_LABEL, e.mechanism) })}
              {(e.repeats ?? 0) > 0 && <> · {tx('{a} lần vượt lặp lại gộp trong hồ sơ này', { a: e.repeats ?? 0 })}</>}</p>
            {admin && <div className="actions ds-job-act">
              {(e.status === 'NEW' || e.status === 'REOPENED') && <button type="button" className={'small' + (i === 0 ? ' primary' : '')} disabled={busy === e.eventId} onClick={() => void ack(e)}><Icon name="CheckCheck" size={14} />{tx('Tiếp nhận')}</button>}
              <button type="button" className="small" onClick={() => setCheck(e)}><Icon name="ClipboardPenLine" size={14} />{tx('Ghi kiểm tra hiện trường')}</button>
            </div>}</li>)}</ul>}
        {evs && evs.length > 0 && <button className="link" onClick={() => go('dam-safe/su-kien')}>{tx('Xem tất cả sự kiện')} <Ico name="next" size={12} /></button>}
      </section>
    </div>
    {check && <FieldCheckDialog title={tx('Ghi kiểm tra hiện trường · {a}', { a: check.location })} unit={unitOf(check)} onClose={() => setCheck(null)}
      onSave={async f => { await saveDsFieldCheck(p.projectId, check, unitOf(check), f); setCheck(null); await reloadEvs() }} />}
  </>
}
export const EVIDENCE_LABEL: Record<string, MsgRef> = { SUPPORTED: msg('Có bằng chứng'), INCONCLUSIVE: msg('Chưa đủ kết luận'), EVIDENCE_GAP: msg('Thiếu bằng chứng'), REFUTED: msg('Không ủng hộ') }

// ============================================================ OC-03 sự kiện
function Events({ p, d, layer, tz, admin, onChange }: { p: Project; d: DamSummary; layer: Layer; tz: string; admin: boolean; onChange: () => void }) {
  const [status, setStatus] = useState('OPEN'); const [mech, setMech] = useState('')
  const [rows, setRows] = useState<SafetyEvent[] | null>(null); const [open, setOpen] = useState<string | null>(null); const [err, setErr] = useState<unknown>(null)
  const load = useCallback(() => { ds.events(p.projectId, { damId: d.damId, status, mechanism: mech }).then(r => setRows(r.rows), setErr) }, [p.projectId, d.damId, status, mech])
  useEffect(load, [load])
  return <section className="card">
    <div className="toolbar">
      <label><span className="field-label">{tx('Trạng thái')}</span><select value={status} onChange={e => setStatus(e.target.value)}>
        <option value="OPEN">{tx('Đang mở')}</option><option value="">{tx('Tất cả')}</option>{Object.keys(STATUS_LABEL).map(s => <option key={s} value={s}>{lbl(STATUS_LABEL, s)}</option>)}</select></label>
      <label><span className="field-label">{tx('Cơ chế')}</span><select value={mech} onChange={e => setMech(e.target.value)}>
        <option value="">{tx('Tất cả')}</option>{MECHANISMS.map(m => <option key={m} value={m}>{lbl(MECH_LABEL, m)}</option>)}</select></label>
    </div>
    <ErrorBox error={err} />
    {rows === null ? <p className="muted">…</p> : rows.length === 0 ? <p className="muted">{tx('Không có sự kiện.')}</p> :
      <div className="table-wrap"><table className="grid ds-events"><thead><tr><th>{tx('Mức')}</th><th>{tx('Hiện tượng')}</th><th>{tx('Vị trí')}</th><th>{tx('Thời điểm')}</th><th>{tx('Xử lý')}</th><th>{tx('Điều kiện')}</th></tr></thead>
        <tbody>{rows.map(e => <tr key={e.eventId} className="clickable" onClick={() => setOpen(e.eventId)}>
          <td><LevelTag e={e} />{e.escalationLevel > 0 && <span className="tag err">{tx('chuyển cấp {a}', { a: e.escalationLevel })}</span>}</td>
          <td>{e.titleVi}{layer !== 'WORKER' && <div className="muted small">{lbl(MECH_LABEL, e.mechanism)} · {e.source}{e.ruleRevision ? ` · ${tx('quy tắc r{a}', { a: e.ruleRevision })}` : ''}</div>}</td>
          <td>{e.location}</td><td>{fmtT(e.createdAt, tz)}</td><td>{lbl(STATUS_LABEL, e.status)}</td>
          <td>{e.conditionActive ? <span className="tag warn">{tx('còn tồn tại')}</span> : <span className="muted small">{tx('đã hết')}</span>}</td></tr>)}</tbody></table></div>}
    {open && <EventModal p={p} id={open} layer={layer} tz={tz} admin={admin} onClose={() => setOpen(null)} onChanged={() => { load(); onChange() }} />}
  </section>
}

function EventModal({ p, id, layer, tz, admin, onClose, onChanged }: { p: Project; id: string; layer: Layer; tz: string; admin: boolean; onClose: () => void; onChanged: () => void }) {
  const [x, setX] = useState<EventDetail | null>(null); const [err, setErr] = useState<unknown>(null)
  const [note, setNote] = useState(''); const [to, setTo] = useState(''); const [turbid, setTurbid] = useState(false); const [sink, setSink] = useState(false); const [busy, setBusy] = useState(false)
  const [fc, setFc] = useState(false) // GD-v3 4.3: phiếu Ghi kiểm tra hiện trường dùng chung với Cảnh báo 4.1
  const load = useCallback(() => { ds.event(p.projectId, id).then(setX, setErr) }, [p.projectId, id])
  useEffect(load, [load])
  const act = async (type: string, extra: object = {}) => {
    setBusy(true); setErr(null)
    try { await ds.act(p.projectId, id, { type, idempotencyKey: newKey(), note: note || null, ...extra }); setNote(''); load(); onChanged() } catch (e) { setErr(e) } finally { setBusy(false) }
  }
  const e = x?.evt
  return <Modal title={e ? e.titleVi : tx('Sự kiện')} onClose={onClose} wide>
    <ErrorBox error={err} />
    {!e ? <p className="muted">…</p> : <>
      <div className="ds-msg"><LevelTag e={e} /> <span className="tag">{lbl(STATUS_LABEL, e.status)}</span>
        {e.conditionActive ? <span className="tag warn">{tx('Điều kiện vượt ngưỡng còn tồn tại')}</span> : null}
        <pre className="ds-worker">{e.messageVi}</pre></div>
      {layer !== 'WORKER' && <details open={layer === 'ENGINEER'}><summary>{tx('Bằng chứng và truy nguyên')}</summary>
        <div className="kv small"><div><span>{tx('Cơ chế')}</span><b>{lbl(MECH_LABEL, e.mechanism)}</b></div><div><span>{tx('Nguồn')}</span><b>{e.source}</b></div>
          <div><span>{tx('Chất lượng dữ liệu')}</span><b>{e.dataQuality}</b></div><div><span>{tx('Đánh giá')}</span><b>{e.assessment}</b></div>
          {e.ruleId && <div><span>{tx('Quy tắc ngưỡng')}</span><b className="mono">{e.ruleId.slice(0, 8)} r{e.ruleRevision}</b></div>}</div>
        <pre className="ds-json">{JSON.stringify(e.evidence, null, 2)}</pre></details>}
      <h4>{tx('Dòng thời gian xử lý')}</h4>
      <ul className="ds-timeline">{x!.actions.map(a => <li key={a.actionId}><span className="muted small">{fmtT(a.at, tz)}</span> <b>{a.actionType}</b> · {a.actor}
        {a.fromStatus !== a.toStatus && <> · {lbl(STATUS_LABEL, a.fromStatus ?? '')} → {lbl(STATUS_LABEL, a.toStatus ?? '')}</>}{a.note && <div className="small">{a.note}</div>}</li>)}</ul>
      {x!.deliveries.length > 0 && <><h4>{tx('Thông báo đã gửi')}</h4><ul className="small">{x!.deliveries.map((v, i) =>
        <li key={i}>{fmtT(v.at, tz)} · {v.kind} · {v.reason} · <span className={'tag ' + (v.status === 'SENT' ? 'ok' : 'err')}>{v.status}</span> {v.error && <span className="muted">{v.error}</span>}</li>)}</ul></>}
      {x!.attachments.length > 0 && <><h4>{tx('Ảnh / tệp hiện trường')}</h4><ul className="small">{x!.attachments.map(a =>
        <li key={a.attachmentId}><a href={ds.attachmentUrl(p.projectId, a.attachmentId)} target="_blank" rel="noreferrer">{a.fileName}</a> · {a.uploadedBy} · {fmtT(a.at, tz)}</li>)}</ul></>}
      {admin ? <fieldset className="ds-act"><legend>{tx('Xử lý sự kiện')}</legend>
        <label>{tx('Ghi chú / kết quả kiểm tra')}<textarea value={note} onChange={ev => setNote(ev.target.value)} rows={3} maxLength={2000} /></label>
        <div className="form-grid">
          <label className="check"><input type="checkbox" checked={turbid} onChange={ev => setTurbid(ev.target.checked)} /> {tx('Nước thấm đục / mang vật liệu')}</label>
          <label className="check"><input type="checkbox" checked={sink} onChange={ev => setSink(ev.target.checked)} /> {tx('Hố sụt / vùng ẩm mới')}</label>
        </div>
        <div className="actions">
          {x!.next.includes('ACKNOWLEDGED') && <button className="primary" disabled={busy} onClick={() => act('ACKNOWLEDGE')}>{tx('Đã nhận – tiếp nhận')}</button>}
          <button disabled={busy} onClick={() => setFc(true)}><Icon name="ClipboardPenLine" />{tx('Ghi kiểm tra hiện trường')}</button>
          <button disabled={busy || !note.trim()} onClick={() => act('NOTE')}>{tx('Ghi chú')}</button>
          <button disabled={busy} onClick={() => act('ESCALATE')}>{tx('Chuyển cấp thông báo')}</button>
          <label className="file-btn">{tx('Tải ảnh / PDF')}<input type="file" accept="image/*,application/pdf" onChange={async ev => {
            const f = ev.target.files?.[0]; if (!f) return
            try { await ds.upload(p.projectId, f, id); load() } catch (er) { setErr(er) }
          }} /></label>
        </div>
        <div className="form-grid">
          <label><span className="field-label">{tx('Chuyển trạng thái')}</span><select value={to} onChange={ev => setTo(ev.target.value)}><option value="">—</option>
            {x!.next.filter(s => s !== 'ACKNOWLEDGED').map(s => <option key={s} value={s}>{lbl(STATUS_LABEL, s)}</option>)}</select></label>
          <div className="actions"><button disabled={busy || !to} onClick={() => act('STATUS', { toStatus: to })}>{tx('Cập nhật trạng thái')}</button></div>
        </div>
        <p className="muted small">{tx('Tiếp nhận KHÔNG hạ cấp cảnh báo. Đóng sự kiện không xóa điều kiện vượt ngưỡng nếu số đo vẫn vượt. Không phát lệnh vận hành – làm theo kế hoạch ứng phó đã duyệt.')}</p>
      </fieldset> : <p className="muted small">{tx('Tài khoản xem: thao tác xử lý do AITOGY thực hiện.')}</p>}
      {fc && <FieldCheckDialog title={tx('Ghi kiểm tra hiện trường · {a}', { a: e.location })} onClose={() => setFc(false)}
        onSave={async f => { await saveDsFieldCheck(p.projectId, e, null, f, { turbidOrMaterial: turbid, sinkholeOrWetSpot: sink }); setFc(false); load(); onChanged() }} />}
    </>}
  </Modal>
}

// ============================================================ hiện trường + ca trực
const CHECKLIST: MsgRef[] = [msg('Hành lang thoát nước'), msg('Vị trí thấm hạ lưu'), msg('Khe / vết nứt nhìn thấy'), msg('Vai đập'), msg('Thiết bị quan trắc và cáp'), msg('Mực nước thượng / hạ lưu')]
function Field({ p, d, tz, admin }: { p: Project; d: DamSummary; tz: string; admin: boolean }) {
  const [rows, setRows] = useState<FieldLogRow[] | null>(null); const [err, setErr] = useState<unknown>(null)
  const [kind, setKind] = useState<'SHIFT' | 'FIELD_CHECK'>('SHIFT'); const [text, setText] = useState(''); const [turbid, setTurbid] = useState(false); const [sink, setSink] = useState(false)
  const [check, setCheck] = useState<Record<string, string>>({})
  const load = useCallback(() => { ds.fieldLogs(p.projectId, d.damId).then(setRows, setErr) }, [p.projectId, d.damId])
  useEffect(load, [load])
  return <>
    {admin && <section className="card">
      <h3><Ico name="pin" /> {tx('Ghi nhật ký')}</h3>
      <div className="seg"><button className={kind === 'SHIFT' ? 'on' : ''} onClick={() => setKind('SHIFT')}>{tx('Nhật ký ca trực')}</button>
        <button className={kind === 'FIELD_CHECK' ? 'on' : ''} onClick={() => setKind('FIELD_CHECK')}>{tx('Phiếu kiểm tra hiện trường')}</button></div>
      {kind === 'FIELD_CHECK' && <div className="table-wrap"><table className="grid small"><tbody>{CHECKLIST.map(c => { const k = tx(c); return <tr key={k}><td>{k}</td><td>
        <select value={check[k] ?? ''} onChange={e => setCheck({ ...check, [k]: e.target.value })}><option value="">—</option>
          <option value={tx('Bình thường')}>{tx('Bình thường')}</option><option value={tx('Có dấu hiệu lạ')}>{tx('Có dấu hiệu lạ')}</option><option value={tx('Không kiểm tra được')}>{tx('Không kiểm tra được')}</option></select></td></tr> })}</tbody></table></div>}
      <label>{tx('Nội dung')}<textarea value={text} onChange={e => setText(e.target.value)} rows={3} maxLength={4000} /></label>
      <div className="form-grid">
        <label className="check"><input type="checkbox" checked={turbid} onChange={e => setTurbid(e.target.checked)} /> {tx('Nước thấm đục / mang vật liệu')}</label>
        <label className="check"><input type="checkbox" checked={sink} onChange={e => setSink(e.target.checked)} /> {tx('Hố sụt / vùng ẩm mới')}</label>
      </div>
      {(turbid || sink) && <div className="alert err small">{tx('Ghi nhận này sẽ tạo sự kiện XÁC MINH KHẨN ở lần phân tích kế tiếp và gửi thông báo. Báo ngay người phụ trách, giữ khoảng cách an toàn.')}</div>}
      <div className="actions"><button className="primary" disabled={!text.trim()} onClick={async () => {
        try { await ds.addFieldLog(p.projectId, d.damId, { kind, text: text.trim(), checklist: kind === 'FIELD_CHECK' ? check : null, turbidOrMaterial: turbid, sinkholeOrWetSpot: sink })
          setText(''); setTurbid(false); setSink(false); setCheck({}); load()
          if (turbid || sink) await ds.run(p.projectId, d.damId, ['SEEPAGE', 'EVIDENCE'])
        } catch (e) { setErr(e) }
      }}>{tx('Lưu')}</button></div>
    </section>}
    <ErrorBox error={err} />
    <section className="card spaced">
      <h3>{tx('Nhật ký')}</h3>
      {rows === null ? <p className="muted">…</p> : rows.length === 0 ? <p className="muted">{tx('Chưa có ghi nhận.')}</p> :
        <ul className="ds-timeline">{rows.map(r => <li key={r.entryId}><span className="muted small">{fmtT(r.at, tz)}</span> <b>{r.kind === 'SHIFT' ? tx('Ca trực') : tx('Kiểm tra hiện trường')}</b> · {r.author}
          {(r.turbidOrMaterial || r.sinkholeOrWetSpot) && <span className="tag err">{tx('dấu hiệu cần xác minh khẩn')}</span>}
          <div>{r.text}</div>{r.checklist && <div className="small muted">{Object.entries(r.checklist).map(([k, v]) => `${k}: ${v}`).join(' · ')}</div>}</li>)}</ul>}
    </section>
  </>
}

// ============================================================ OC-05 báo cáo
function Reports({ p, d, tz }: { p: Project; d: DamSummary; tz: string }) {
  const [scope, setScope] = useState('DAY'); const [layer, setLayer] = useState('WORKER'); const [date, setDate] = useState(() => new Date().toISOString().slice(0, 10))
  const [fmt, setFmt] = useState('PDF'); const [shift, setShift] = useState(6); const [rows, setRows] = useState<ReportRow[] | null>(null); const [err, setErr] = useState<unknown>(null); const [busy, setBusy] = useState(false)
  const load = useCallback(() => { ds.reports(p.projectId, d.damId).then(setRows, setErr) }, [p.projectId, d.damId])
  useEffect(load, [load])
  const scopeL: Record<string, MsgRef> = { SHIFT: msg('Ca trực'), DAY: msg('Ngày'), MONTH: msg('Tháng'), EVENT: msg('Sự kiện') }
  const layerL: Record<string, MsgRef> = { WORKER: msg('Công nhân'), ENGINEER: msg('Kỹ sư'), MANAGER: msg('Quản lý') }
  return <>
    <section className="card">
      <h3><Ico name="fetch" /> {tx('Lập báo cáo')}</h3>
      <div className="form-grid">
        <label><span className="field-label">{tx('Kỳ')}</span><select value={scope} onChange={e => setScope(e.target.value)}>{['SHIFT', 'DAY', 'MONTH'].map(s => <option key={s} value={s}>{lbl(scopeL, s)}</option>)}</select></label>
        <label><span className="field-label">{tx('Lớp')}</span><select value={layer} onChange={e => setLayer(e.target.value)}>{Object.keys(layerL).map(s => <option key={s} value={s}>{lbl(layerL, s)}</option>)}</select></label>
        <label><span className="field-label">{tx('Ngày')}</span><input type="date" value={date} onChange={e => setDate(e.target.value)} /></label>
        {scope === 'SHIFT' && <label><span className="field-label">{tx('Ca bắt đầu (giờ)')}</span><select value={shift} onChange={e => setShift(Number(e.target.value))}>{[6, 14, 22].map(h => <option key={h} value={h}>{h}:00 – {(h + 8) % 24}:00</option>)}</select></label>}
        <label><span className="field-label">{tx('Định dạng')}</span><select value={fmt} onChange={e => setFmt(e.target.value)}><option>PDF</option><option>DOCX</option></select></label>
        <div className="actions"><button className="primary" disabled={busy} onClick={async () => {
          setBusy(true); setErr(null)
          try { const r = await ds.report(p.projectId, { damId: d.damId, scope, layer, date, shiftStartHour: shift, shiftHours: 8, format: fmt }); load(); window.open(ds.reportUrl(p.projectId, r.reportId), '_blank') }
          catch (e) { setErr(e) } finally { setBusy(false) }
        }}>{tx('Lập và tải')}</button></div>
      </div>
      <p className="muted small">{tx('Mỗi lần lập là một phiên bản mới (số liệu bổ sung muộn → phiên bản sau); báo cáo ghi phiên bản quy tắc và mô hình tại thời điểm sự kiện.')}</p>
      <ErrorBox error={err} />
    </section>
    <section className="card spaced">
      <h3>{tx('Báo cáo đã lập')}</h3>
      {rows === null ? <p className="muted">…</p> : rows.length === 0 ? <p className="muted">{tx('Chưa có báo cáo.')}</p> :
        <div className="table-wrap"><table className="grid small"><thead><tr><th>{tx('Kỳ')}</th><th>{tx('Lớp')}</th><th>{tx('Bắt đầu')}</th><th>{tx('Phiên bản')}</th><th>{tx('Lập lúc')}</th><th>{tx('Người lập')}</th><th /></tr></thead>
          <tbody>{rows.map(r => <tr key={r.reportId}><td>{lbl(scopeL, r.scope)}</td><td>{lbl(layerL, r.layer)}</td><td>{fmtT(r.periodStart, tz)}</td><td>v{r.version}</td><td>{fmtT(r.generatedAt, tz)}</td><td>{r.generatedBy}</td>
            <td><a href={ds.reportUrl(p.projectId, r.reportId)} target="_blank" rel="noreferrer">{r.format}</a></td></tr>)}</tbody></table></div>}
    </section>
  </>
}

// ============================================================ kênh thông báo (Q6)
function Channels({ p, d, tz }: { p: Project; d: DamSummary; tz: string }) {
  const [rows, setRows] = useState<ChannelRow[] | null>(null); const [err, setErr] = useState<unknown>(null)
  const [kind, setKind] = useState<'EMAIL' | 'TELEGRAM'>('EMAIL'); const [target, setTarget] = useState(''); const [label, setLabel] = useState(''); const [rank, setRank] = useState(1); const [backup, setBackup] = useState(false)
  const [test, setTest] = useState<string | null>(null)
  const load = useCallback(() => { ds.channels(p.projectId).then(setRows, setErr) }, [p.projectId])
  useEffect(load, [load])
  return <section className="card">
    <h3><Ico name="phone" /> {tx('Kênh thông báo cảnh báo')}</h3>
    <p className="muted small">{tx('Kênh chính gửi trước; mọi kênh chính thất bại thì gửi kênh dự phòng; chuyển cấp gửi cả kênh dự phòng. Telegram: nhập chat id của nhóm (bot của máy chủ phải được thêm vào nhóm).')}</p>
    <div className="form-grid">
      <label><span className="field-label">{tx('Loại')}</span><select value={kind} onChange={e => setKind(e.target.value as 'EMAIL' | 'TELEGRAM')}><option value="EMAIL">Email</option><option value="TELEGRAM">Telegram</option></select></label>
      <label><span className="field-label">{kind === 'EMAIL' ? tx('Địa chỉ email') : tx('Chat id')}</span><input value={target} onChange={e => setTarget(e.target.value)} /></label>
      <label><span className="field-label">{tx('Tên kênh')}</span><input value={label} onChange={e => setLabel(e.target.value)} placeholder={tx('vd. Kỹ sư trực')} /></label>
      <label><span className="field-label">{tx('Gửi từ cấp')}</span><input type="number" min={0} value={rank} onChange={e => setRank(Number(e.target.value))} /></label>
      <label className="check"><input type="checkbox" checked={backup} onChange={e => setBackup(e.target.checked)} /> {tx('Kênh dự phòng')}</label>
      <div className="actions"><button className="primary" disabled={!target.trim() || !label.trim()} onClick={async () => {
        try { await ds.addChannel(p.projectId, { kind, target: target.trim(), label: label.trim(), minRank: rank, isBackup: backup }); setTarget(''); setLabel(''); load() } catch (e) { setErr(e) }
      }}>{tx('Thêm kênh')}</button></div>
    </div>
    <ErrorBox error={err} />
    {rows && rows.length > 0 && <div className="table-wrap"><table className="grid small"><thead><tr><th>{tx('Tên kênh')}</th><th>{tx('Loại')}</th><th>{tx('Nhận')}</th><th>{tx('Từ cấp')}</th><th>{tx('Vai trò')}</th><th>{tx('Tạo lúc')}</th><th /></tr></thead>
      <tbody>{rows.map(c => <tr key={c.channelId}><td>{c.label}</td><td>{c.kind}</td><td className="mono">{c.target}</td><td>{c.minRank}</td><td>{c.isBackup ? tx('Dự phòng') : tx('Chính')}</td><td>{fmtT(c.createdAt, tz)}</td>
        <td><button className="small danger" onClick={async () => { try { await ds.delChannel(p.projectId, c.channelId); load() } catch (e) { setErr(e) } }}>✕</button></td></tr>)}</tbody></table></div>}
    <div className="actions"><button onClick={async () => {
      setTest('…')
      try { const r = await ds.testChannels(p.projectId, d.damId); setTest(tx('Đã gửi {a} kênh. ', { a: r.sent }) + r.deliveries.map(x => `${x.kind}: ${x.status}${x.error ? ' – ' + x.error : ''}`).join(' · ')) }
      catch (e) { setTest(e instanceof Error ? e.message : String(e)) }
    }}>{tx('Gửi tin thử')}</button>{test && <span className="small">{test}</span>}</div>
  </section>
}

export const roleOptions = () => ROLES.map(r => ({ value: r, label: lbl(ROLE_LABEL, r) }))
export const useOnce = <T,>(f: () => T) => useMemo(f, []) // eslint-disable-line react-hooks/exhaustive-deps
