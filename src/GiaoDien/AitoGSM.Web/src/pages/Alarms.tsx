import { useCallback, useEffect, useState } from 'react'
import { api, type AlarmItem, type AlarmRule, type MeasurementDef, type Project, type ThresholdLevelDef } from '../api'
import { useSharedProject, usePreferAlarmProject, openDataPage, openOnMap } from '../nav'
import { ErrorBox, Ico, Modal, NumField } from '../ui'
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

function ProjectPick({ projects, project, setProject }: { projects: Project[] | null; project: string; setProject: (p: string) => void }) {
  if (!projects || projects.length < 2) return projects?.[0] ? <h3>{projects[0].code} – {projects[0].name}</h3> : null
  return <label className="inline">{tx('Dự án')}<select value={project} onChange={e => setProject(e.target.value)}>
    {projects.map(p => <option key={p.projectId} value={p.projectId}>{p.code} – {p.name}</option>)}</select></label>
}

/**
 * Cảnh báo vượt ngưỡng (ALM-R01): chỉ thông tin vượt ngưỡng + liên kết số liệu/bản đồ.
 * KHÔNG có kế hoạch ứng phó, phân công, thời hạn xử lý (ALM-SRS-01/08, ALM-TC-056). "Đã xem" không hạ cấp kỹ thuật.
 */
export function AlarmsPage({ admin, go, status: fixed }: { admin: boolean; go: (r: string) => void; status?: 'ACTIVE' | '' }) {
  const { projects, project, setProject, error: pe } = useProject()
  const [status, setStatus] = useState<'ACTIVE' | ''>(fixed ?? 'ACTIVE')
  const [unread, setUnread] = useState(false)
  const [rows, setRows] = useState<AlarmItem[] | null>(null)
  const [open, setOpen] = useState<string | null>(null)
  const [error, setError] = useState<unknown>(null)
  const load = useCallback(async () => {
    if (!project) return
    try { setRows(await api.alarms(project, status, unread)); setError(null) } catch (e) { setError(e) }
  }, [project, status, unread])
  useEffect(() => { setRows(null); void load(); const t = setInterval(() => void load(), 30000); return () => clearInterval(t) }, [load])

  return (
    <>
      <div className="toolbar">
        <ProjectPick projects={projects} project={project} setProject={setProject} />
        {fixed === undefined && <div className="tabs inline-tabs">
          <button type="button" className={status === 'ACTIVE' ? 'on' : ''} onClick={() => setStatus('ACTIVE')}>{tx('Đang vượt ngưỡng')}</button>
          <button type="button" className={status === '' ? 'on' : ''} onClick={() => setStatus('')}>{tx('Tất cả (lịch sử)')}</button>
        </div>}
        <label className="inline check"><input type="checkbox" checked={unread} onChange={e => setUnread(e.target.checked)} /> {tx('Chỉ chưa xem')}</label>
        <span className="grow" />
        {admin && <button onClick={() => go('cai-dat/cai-nguong')}>{tx('Cài đặt ngưỡng')}</button>} {/* C7: đến thẳng màn hình ngưỡng của dự án đang chọn */}
      </div>
      <ErrorBox error={pe ?? error} />
      {rows && rows.length === 0 && <section className="card"><p>{status === 'ACTIVE' ? tx('Không có cảm biến nào đang vượt ngưỡng.') : tx('Chưa có sự kiện vượt ngưỡng.')}</p>
        <p className="muted small">{tx('Cảm biến chưa cấu hình ngưỡng sẽ không bao giờ báo vượt ngưỡng – xem cột "Cảnh báo" ở Tổng quan.')}</p></section>}
      {rows && rows.length > 0 && <section className="card">
        <table className="grid"><thead><tr><th>{tx('Mức')}</th><th>{tx('Cảm biến')}</th><th>{tx('Vị trí')}</th><th>{tx('Giá trị / ngưỡng')}</th><th>{tx('Đo lúc')}</th><th>{tx('Số liệu')}</th><th>{tx('Trạng thái')}</th><th></th></tr></thead>
          <tbody>{rows.map(a => <tr key={a.episodeId} className={a.read ? undefined : 'unread'}>
            <td><span className={levelClass(a.level)}>{a.levelLabel}</span></td>
            <td className="mono">{a.measurementCode}</td>
            <td>{a.pointCode ? <button type="button" className="link" onClick={() => openOnMap(project, a.pointId)}>{a.pointCode}</button> : '—'}</td>
            <td className="mono">{num(a.value, a.unit)} / {num(a.limit, a.unit)} {a.unit}</td>
            <td>{fmt(a.lastMeasuredAt)}</td>
            <td><span className={'tag ' + (a.freshness === 'FRESH' ? 'ok' : 'off')}>{txOr(FRESH[a.freshness], a.freshness)}</span></td>
            <td>{a.status === 'ACTIVE' ? tx('Đang vượt') : tx('Hết vượt {a}', { a: fmt(a.clearedAt) })}{!a.read && <span className="tag warn small"> {tx('mới')}</span>}</td>
            <td><button className="small" onClick={() => setOpen(a.episodeId)}>{tx('Chi tiết')}</button></td></tr>)}</tbody></table>
        <p className="muted small">{tx('Thông tin vượt ngưỡng tự động từ số đo hợp lệ. "Không vượt ngưỡng" không đồng nghĩa công trình an toàn. Số liệu cũ/mất kết nối không tự đóng cảnh báo.')}</p>
      </section>}
      {open && <AlarmDetail id={open} project={project} admin={admin} onClose={() => setOpen(null)} onRead={load} />}
    </>
  )
}

function AlarmDetail({ id, project, admin, onClose, onRead }: { id: string; project: string; admin: boolean; onClose: () => void; onRead: () => Promise<void> }) {
  const [d, setD] = useState<Awaited<ReturnType<typeof api.alarm>> | null>(null)
  const [error, setError] = useState<unknown>(null)
  useEffect(() => {
    api.alarm(id).then(async x => { setD(x); if (!x.alarm.read) { await api.markAlarmRead(id).catch(() => undefined); await onRead() } }, setError)
  }, [id]) // eslint-disable-line react-hooks/exhaustive-deps
  const a = d?.alarm
  return (
    <Modal title={a ? `${a.measurementCode} – ${a.levelLabel}` : tx('Cảnh báo')} onClose={onClose} wide
      footer={a && <div className="actions"><button type="button" onClick={() => openDataPage(project, { measurement: a.measurementId })}>{tx('Xem đồ thị')}</button>{a.pointId && <button type="button" onClick={() => openOnMap(project, a.pointId)}>{tx('Xem trên bản đồ')}</button>}<button type="button" className="primary" onClick={onClose}>{tx('Đóng')}</button></div>}>
      <ErrorBox error={error} />
      {a && d && <>
        <dl>
          <dt>{tx('Trạng thái')}</dt><dd>{a.status === 'ACTIVE' ? <span className={levelClass(a.level)}>{tx('Đang vượt {a}', { a: a.levelLabel })}</span> : tx('Đã hết vượt lúc {a}', { a: fmt(a.clearedAt) })}</dd>
          <dt>{tx('Giá trị mới nhất')}</dt><dd className="mono">{tx('{a} {b} (ngưỡng {c} {d}) · lớn nhất {e}', { a: num(a.value, a.unit), b: a.unit, c: num(a.limit, a.unit), d: a.unit, e: num(a.peak, a.unit) })}</dd>
          <dt>{tx('Bắt đầu vượt')}</dt><dd>{fmt(a.openedAt)} <span className="muted small">{tx('(hệ thống phát hiện {a})', { a: fmt(a.detectedAt) })}</span></dd>
          <dt>{tx('Đo / nhận gần nhất')}</dt><dd>{fmt(a.lastMeasuredAt)} / {fmt(a.lastReceivedAt)}</dd>
          <dt>{tx('Vị trí')}</dt><dd>{a.pointCode ? `${a.pointCode} – ${a.pointName ?? ''}` : '—'}</dd>
          <dt>{tx('Quy tắc')}</dt><dd>{tx('Phiên bản {a}', { a: d.rule.revision })} · {d.rule.levels.map(l => `${l.labelVi}: ${l.conditions.map(c => `${c.comparator} ${c.limit}`).join(` ${tx('hoặc')} `)} ${d.rule.unit}`).join(' · ')}</dd>
        </dl>
        {a.pointId && <PointCameras projectId={project} pointId={a.pointId} admin={admin} episodeId={id} />}
        <h4>{tx('Diễn biến')}</h4>
        <table className="grid small"><thead><tr><th>#</th><th>{tx('Từ')}</th><th>{tx('Sang')}</th><th>{tx('Đo lúc')}</th><th>{tx('Giá trị')}</th></tr></thead>
          <tbody>{d.transitions.map(t => <tr key={t.seq}><td>{t.seq}</td><td>{t.fromLevel ?? tx('Bình thường')}</td><td>{t.toLevel ?? tx('Hết vượt')}</td><td>{fmt(t.changedAt)}</td><td className="mono">{num(t.value, a.unit)}</td></tr>)}</tbody></table>
        <h4>{tx('Số đo đã đánh giá')}</h4>
        <div className="scroll-y"><table className="grid small"><thead><tr><th>{tx('Đo lúc')}</th><th>{tx('Giá trị')}</th><th>{tx('Chất lượng')}</th><th>{tx('Kết quả')}</th></tr></thead>
          <tbody>{d.evaluations.slice(0, 60).map((e, i) => <tr key={i} className={e.historicalOnly ? 'muted' : undefined}><td>{fmt(e.measuredAt)}</td><td className="mono">{num(e.value, e.unit)} {e.unit}</td>
            <td>{e.quality}</td><td>{e.state === 'ACTIVE' ? e.level : e.state === 'NORMAL' ? tx('Không vượt') : tx('Chưa đủ căn cứ')}{e.historicalOnly && tx(' (gửi bù – chỉ lưu lịch sử)')}</td></tr>)}</tbody></table></div>
        </>}
    </Modal>
  )
}

// ------------------------------------------------------------------ Cài đặt ngưỡng (Cài đặt › Ngưỡng cảnh báo)
interface LevelForm { on: boolean; code: string; label: string; upper: string; lower: string; n: string; immediate: boolean; clear: string; ack: string; m: string; dur: string }
const blank = (code: string, label: string, on: boolean): LevelForm => ({ on, code, label, upper: '', lower: '', n: '1', immediate: false, clear: '', ack: '', m: '', dur: '' })

export function ThresholdSetup() {
  const { projects, project, setProject, error: pe } = useProject()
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
  return (
    <>
      <div className="toolbar"><ProjectPick projects={projects} project={project} setProject={setProject} /></div>
      <ErrorBox error={pe ?? error} />
      <section className="card">
        <p className="muted small">{tx('Ngưỡng do kỹ sư dự án quyết định – hệ thống không có số ngưỡng mặc định. Cảm biến chưa đặt ngưỡng hiện "Chưa cấu hình ngưỡng", không hiện "Bình thường".')}</p>
        <table className="grid"><thead><tr><th>{tx('Cảm biến')}</th><th>{tx('Đơn vị')}</th><th>{tx('Ngưỡng hiện hành')}</th><th></th></tr></thead>
          <tbody>{meas.map(m => {
            const r = current(m.measurementId)
            return <tr key={m.measurementId}><td className="mono">{m.code}</td><td>{m.canonicalUnit}</td>
              <td>{r ? r.levels.map(l => <span key={l.code} className={levelClass(l.code) + ' small'}>{l.labelVi} {l.conditions.map(c => `${c.comparator} ${c.limit}`).join(' / ')}</span>) : <span className="muted">{tx('Chưa cấu hình')}</span>}
                {r && <span className="muted small"> {tx('· phiên bản {a} từ {b}', { a: r.revision, b: fmt(r.effectiveFrom) })}</span>}</td>
              <td><button className="small" onClick={() => setEdit(m)}>{r ? tx('Sửa') : tx('Đặt ngưỡng')}</button>{r && <button className="small" onClick={() => setRevoke(r)}>{tx('Bỏ ngưỡng')}</button>}</td></tr>
          })}</tbody></table>
      </section>
      {edit && <RuleForm project={project} m={edit} current={current(edit.measurementId)} onClose={() => setEdit(null)} onDone={load} />}
      {revoke && <RevokeForm rule={revoke} onClose={() => setRevoke(null)} onDone={load} />}
    </>
  )
}

function RuleForm({ project, m, current, onClose, onDone }: { project: string; m: MeasurementDef; current?: AlarmRule; onClose: () => void; onDone: () => Promise<void> }) {
  const init = (code: string, label: string, rank: number): LevelForm => {
    const l = current?.levels.find(x => x.rank === rank)
    if (!l) return blank(code, label, rank === 1 || !current)
    return { on: true, code: l.code, label: l.labelVi, upper: String(l.conditions.find(c => c.comparator.startsWith('>'))?.limit ?? ''), lower: String(l.conditions.find(c => c.comparator.startsWith('<'))?.limit ?? ''),
      n: String(l.consecutiveValidCount), immediate: l.immediate, clear: l.clear ? String(l.clear.limit) : '', ack: l.ackMinutes != null ? String(l.ackMinutes) : '',
      m: l.windowCount != null ? String(l.windowCount) : '', dur: l.minDurationMinutes != null ? String(l.minDurationMinutes) : '' }
  }
  const [levels, setLevels] = useState<LevelForm[]>([init('YELLOW', tx('Vàng'), 1), init('RED', tx('Đỏ'), 2)])
  const [source, setSource] = useState(current?.sourceDocument ?? '')
  const [error, setError] = useState<unknown>(null)
  const set = (i: number, p: Partial<LevelForm>) => setLevels(ls => ls.map((l, j) => j === i ? { ...l, ...p } : l))
  const save = async () => {
    setError(null)
    const body: ThresholdLevelDef[] = levels.filter(l => l.on).map((l, i) => {
      const conds = [...(l.upper.trim() ? [{ comparator: '>', limit: Number(l.upper) }] : []), ...(l.lower.trim() ? [{ comparator: '<', limit: Number(l.lower) }] : [])]
      const up = l.upper.trim() !== ''
      return { code: l.code, rank: i + 1, labelVi: l.label, kind: 'ABSOLUTE', conditions: conds, consecutiveValidCount: Number(l.n) || 1, immediate: l.immediate,
        clear: l.clear.trim() ? { comparator: up ? '<' : '>', limit: Number(l.clear) } : null, consecutiveClearCount: 1,
        ackMinutes: l.ack.trim() ? Number(l.ack) : null,
        windowCount: l.m.trim() ? Number(l.m) : null, minDurationMinutes: l.dur.trim() ? Number(l.dur) : null }
    })
    if (body.some(b => b.conditions.length === 0)) { setError(tx('Mỗi mức đang bật cần ít nhất ngưỡng trên hoặc ngưỡng dưới.')); return }
    try { await api.createAlarmRule(project, { measurementId: m.measurementId, levels: body, effectiveFrom: null, phase: null, sourceDocument: source.trim() || null, note: null }); onClose(); await onDone() }
    catch (err) { setError(err) }
  }
  const foot = <>
    <span className="foot-note">{current ? tx('Lưu sẽ tạo phiên bản {a}; phiên bản cũ kết thúc từ bây giờ, cảnh báo đã có giữ nguyên lịch sử.', { a: current.revision + 1 }) : ''}</span>
    <div className="actions"><button type="button" onClick={onClose}>{tx('Hủy')}</button><button type="submit" form="rule-form" className="primary">{tx('Lưu ngưỡng')}</button></div>
  </>
  return (
    <Modal title={tx('Ngưỡng cảnh báo – {a} ({b})', { a: m.code, b: m.canonicalUnit })} onClose={onClose} wide footer={foot}>
      <form id="rule-form" className="modal-form" onSubmit={e => { e.preventDefault(); void save() }}>
        <p className="muted small">{tx('Vượt khi giá trị')} <b>{tx('lớn hơn ngưỡng trên')}</b> {tx('hoặc')} <b>{tx('nhỏ hơn ngưỡng dưới')}</b> {tx('(điền một hoặc cả hai). Mức Đỏ phải xa hơn mức Vàng.')}</p>
        {levels.map((l, i) => <fieldset key={l.code} className={l.code === 'RED' ? 'lv-r' : 'lv-y'}>
          <legend><Ico name="alarm" />{tx('Mức {a}', { a: l.label })}
            {i > 0 && <label className="legend-note check"><input type="checkbox" checked={l.on} onChange={e => set(i, { on: e.target.checked })} /> {tx('Dùng mức này')}</label>}</legend>
          {l.on && <div className="form-grid">
            <NumField label={tx('Ngưỡng trên (vượt khi >)')} unit={m.canonicalUnit} value={l.upper} onChange={v => set(i, { upper: v })} />
            <NumField label={tx('Ngưỡng dưới (vượt khi <)')} unit={m.canonicalUnit} value={l.lower} onChange={v => set(i, { lower: v })} />
            <NumField label={tx('Số lần đọc liên tiếp để xác nhận')} unit={tx('lần')} value={l.n} onChange={v => set(i, { n: v })} />
            <NumField label={tx('Hết vượt khi trở lại (tùy chọn, chống nhấp nháy)')} unit={m.canonicalUnit} value={l.clear} onChange={v => set(i, { clear: v })} />
            <NumField label={tx('Hạn tiếp nhận')} unit={tx('phút')} value={l.ack} onChange={v => set(i, { ack: v })} />
            {/* TT1 (R04): N trong M mẫu + thời gian vượt liên tục tối thiểu – để trống = như cũ (N lần liên tiếp) */}
            <NumField label={tx('Trong M lần đo gần nhất (N trong M, tùy chọn)')} unit={tx('lần')} value={l.m} onChange={v => set(i, { m: v })} />
            <NumField label={tx('Vượt liên tục tối thiểu (tùy chọn)')} unit={tx('phút')} value={l.dur} onChange={v => set(i, { dur: v })} />
            <label className="check span4"><input type="checkbox" checked={l.immediate} onChange={e => set(i, { immediate: e.target.checked })} /> {tx('Báo ngay ở lần vượt đầu tiên')}</label>
            {/* TT1/B2 (R04): nhắc – không chặn – khi mức thiếu dải trễ hoặc chỉ cần 1 lần đo (dễ bật/tắt liên tục khi số đo dao động quanh ngưỡng) */}
            {(!l.clear.trim() || (!l.immediate && (Number(l.n) || 1) < 2)) && <p className="span4 warn-text small">{tx('Lưu ý: mức này chưa có ngưỡng hết vượt và/hoặc chỉ cần 1 lần đo để mở – số đo dao động quanh ngưỡng sẽ làm cảnh báo bật tắt liên tục. Nên đặt ngưỡng hết vượt và ≥ 2 lần đo xác nhận.')}</p>}
          </div>}
        </fieldset>)}
        <fieldset>
          <legend><Ico name="info" />{tx('Căn cứ ngưỡng')}</legend>
          <div className="form-grid">
            <label className="span4">{tx('Căn cứ ngưỡng (tài liệu thiết kế, văn bản…)')}<input maxLength={300} value={source} onChange={e => setSource(e.target.value)} /></label>
          </div>
        </fieldset>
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
