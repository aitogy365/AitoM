import { useCallback, useEffect, useState } from 'react'
import { api, type AlarmItem, type AlarmRule, type MeasurementDef, type Project, type ThresholdLevelDef } from '../api'
import { ErrorBox, Modal } from '../ui'

const PROJECT_KEY = 'aito.project'
const FRESH: Record<string, string> = { FRESH: 'Mới', STALE: 'Số liệu cũ', NO_DATA: 'Chưa có số liệu' }

function fmt(iso: string | null | undefined) { return iso ? new Date(iso).toLocaleString() : '—' }
function num(v: number | null | undefined) { return v == null ? '—' : v.toLocaleString(undefined, { maximumFractionDigits: 4 }) }
function levelClass(level: string) { return level === 'RED' ? 'tag err' : 'tag warn' }

function useProject() {
  const [projects, setProjects] = useState<Project[] | null>(null)
  const [project, setProject] = useState(() => { try { return localStorage.getItem(PROJECT_KEY) ?? '' } catch { return '' } })
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { api.projects().then(p => { setProjects(p); if (!p.some(x => x.projectId === project) && p[0]) setProject(p[0].projectId) }, setError) }, []) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { try { if (project) localStorage.setItem(PROJECT_KEY, project) } catch { /* bỏ qua */ } }, [project])
  return { projects, project, setProject, error }
}

function ProjectPick({ projects, project, setProject }: { projects: Project[] | null; project: string; setProject: (p: string) => void }) {
  if (!projects || projects.length < 2) return projects?.[0] ? <h3>{projects[0].code} – {projects[0].name}</h3> : null
  return <label className="inline">Dự án<select value={project} onChange={e => setProject(e.target.value)}>
    {projects.map(p => <option key={p.projectId} value={p.projectId}>{p.code} – {p.name}</option>)}</select></label>
}

/**
 * Cảnh báo vượt ngưỡng (ALM-R01): chỉ thông tin vượt ngưỡng + liên kết số liệu/bản đồ.
 * KHÔNG có kế hoạch ứng phó, phân công, thời hạn xử lý (ALM-SRS-01/08, ALM-TC-056). "Đã xem" không hạ cấp kỹ thuật.
 */
export function AlarmsPage({ admin, go }: { admin: boolean; go: (r: string) => void }) {
  const { projects, project, setProject, error: pe } = useProject()
  const [status, setStatus] = useState<'ACTIVE' | ''>('ACTIVE')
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
        <div className="tabs inline-tabs">
          <button type="button" className={status === 'ACTIVE' ? 'on' : ''} onClick={() => setStatus('ACTIVE')}>Đang vượt ngưỡng</button>
          <button type="button" className={status === '' ? 'on' : ''} onClick={() => setStatus('')}>Tất cả (lịch sử)</button>
        </div>
        <label className="inline check"><input type="checkbox" checked={unread} onChange={e => setUnread(e.target.checked)} /> Chỉ chưa xem</label>
        <span className="grow" />
        {admin && <button onClick={() => go('cai-dat/nguong')}>Cài đặt ngưỡng</button>}
      </div>
      <ErrorBox error={pe ?? error} />
      {rows && rows.length === 0 && <section className="card"><p>{status === 'ACTIVE' ? 'Không có cảm biến nào đang vượt ngưỡng.' : 'Chưa có sự kiện vượt ngưỡng.'}</p>
        <p className="muted small">Cảm biến chưa cấu hình ngưỡng sẽ không bao giờ báo vượt ngưỡng – xem cột "Cảnh báo" ở Tổng quan.</p></section>}
      {rows && rows.length > 0 && <section className="card">
        <table className="grid"><thead><tr><th>Mức</th><th>Cảm biến</th><th>Vị trí</th><th>Giá trị / ngưỡng</th><th>Đo lúc</th><th>Số liệu</th><th>Trạng thái</th><th></th></tr></thead>
          <tbody>{rows.map(a => <tr key={a.episodeId} className={a.read ? undefined : 'unread'}>
            <td><span className={levelClass(a.level)}>{a.levelLabel}</span></td>
            <td className="mono">{a.measurementCode}</td>
            <td>{a.pointCode ? <a href="#/ban-do">{a.pointCode}</a> : '—'}</td>
            <td className="mono">{num(a.value)} / {num(a.limit)} {a.unit}</td>
            <td>{fmt(a.lastMeasuredAt)}</td>
            <td><span className={'tag ' + (a.freshness === 'FRESH' ? 'ok' : 'off')}>{FRESH[a.freshness] ?? a.freshness}</span></td>
            <td>{a.status === 'ACTIVE' ? 'Đang vượt' : `Hết vượt ${fmt(a.clearedAt)}`}{!a.read && <span className="tag warn small"> mới</span>}</td>
            <td><button className="small" onClick={() => setOpen(a.episodeId)}>Chi tiết</button></td></tr>)}</tbody></table>
        <p className="muted small">Thông tin vượt ngưỡng tự động từ số đo hợp lệ. "Không vượt ngưỡng" không đồng nghĩa công trình an toàn. Số liệu cũ/mất kết nối không tự đóng cảnh báo.</p>
      </section>}
      {open && <AlarmDetail id={open} onClose={() => setOpen(null)} onRead={load} go={go} />}
    </>
  )
}

function AlarmDetail({ id, onClose, onRead, go }: { id: string; onClose: () => void; onRead: () => Promise<void>; go: (r: string) => void }) {
  const [d, setD] = useState<Awaited<ReturnType<typeof api.alarm>> | null>(null)
  const [error, setError] = useState<unknown>(null)
  useEffect(() => {
    api.alarm(id).then(async x => { setD(x); if (!x.alarm.read) { await api.markAlarmRead(id).catch(() => undefined); await onRead() } }, setError)
  }, [id]) // eslint-disable-line react-hooks/exhaustive-deps
  const a = d?.alarm
  return (
    <Modal title={a ? `${a.measurementCode} – ${a.levelLabel}` : 'Cảnh báo'} onClose={onClose}>
      <ErrorBox error={error} />
      {a && d && <>
        <dl>
          <dt>Trạng thái</dt><dd>{a.status === 'ACTIVE' ? <span className={levelClass(a.level)}>Đang vượt {a.levelLabel}</span> : `Đã hết vượt lúc ${fmt(a.clearedAt)}`}</dd>
          <dt>Giá trị mới nhất</dt><dd className="mono">{num(a.value)} {a.unit} (ngưỡng {num(a.limit)} {a.unit}) · lớn nhất {num(a.peak)}</dd>
          <dt>Bắt đầu vượt</dt><dd>{fmt(a.openedAt)} <span className="muted small">(hệ thống phát hiện {fmt(a.detectedAt)})</span></dd>
          <dt>Đo / nhận gần nhất</dt><dd>{fmt(a.lastMeasuredAt)} / {fmt(a.lastReceivedAt)}</dd>
          <dt>Vị trí</dt><dd>{a.pointCode ? `${a.pointCode} – ${a.pointName ?? ''}` : '—'}</dd>
          <dt>Quy tắc</dt><dd>Phiên bản {d.rule.revision} · {d.rule.levels.map(l => `${l.labelVi}: ${l.conditions.map(c => `${c.comparator} ${c.limit}`).join(' hoặc ')} ${d.rule.unit}`).join(' · ')}</dd>
        </dl>
        <h4>Diễn biến</h4>
        <table className="grid small"><thead><tr><th>#</th><th>Từ</th><th>Sang</th><th>Đo lúc</th><th>Giá trị</th></tr></thead>
          <tbody>{d.transitions.map(t => <tr key={t.seq}><td>{t.seq}</td><td>{t.fromLevel ?? 'Bình thường'}</td><td>{t.toLevel ?? 'Hết vượt'}</td><td>{fmt(t.changedAt)}</td><td className="mono">{num(t.value)}</td></tr>)}</tbody></table>
        <h4>Số đo đã đánh giá</h4>
        <div className="scroll-y"><table className="grid small"><thead><tr><th>Đo lúc</th><th>Giá trị</th><th>Chất lượng</th><th>Kết quả</th></tr></thead>
          <tbody>{d.evaluations.slice(0, 60).map((e, i) => <tr key={i} className={e.historicalOnly ? 'muted' : undefined}><td>{fmt(e.measuredAt)}</td><td className="mono">{num(e.value)} {e.unit}</td>
            <td>{e.quality}</td><td>{e.state === 'ACTIVE' ? e.level : e.state === 'NORMAL' ? 'Không vượt' : 'Chưa đủ căn cứ'}{e.historicalOnly && ' (gửi bù – chỉ lưu lịch sử)'}</td></tr>)}</tbody></table></div>
        <div className="actions"><button onClick={() => go('du-lieu')}>Xem đồ thị</button>{a.pointCode && <button onClick={() => go('ban-do')}>Xem trên bản đồ</button>}<button className="primary" onClick={onClose}>Đóng</button></div>
      </>}
    </Modal>
  )
}

// ------------------------------------------------------------------ Cài đặt ngưỡng (Cài đặt › Ngưỡng cảnh báo)
interface LevelForm { on: boolean; code: string; label: string; upper: string; lower: string; n: string; immediate: boolean; clear: string }
const blank = (code: string, label: string, on: boolean): LevelForm => ({ on, code, label, upper: '', lower: '', n: '1', immediate: false, clear: '' })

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
        <p className="muted small">Ngưỡng do kỹ sư dự án quyết định – hệ thống không có số ngưỡng mặc định. Cảm biến chưa đặt ngưỡng hiện "Chưa cấu hình ngưỡng", không hiện "Bình thường".</p>
        <table className="grid"><thead><tr><th>Cảm biến</th><th>Đơn vị</th><th>Ngưỡng hiện hành</th><th></th></tr></thead>
          <tbody>{meas.map(m => {
            const r = current(m.measurementId)
            return <tr key={m.measurementId}><td className="mono">{m.code}</td><td>{m.canonicalUnit}</td>
              <td>{r ? r.levels.map(l => <span key={l.code} className={levelClass(l.code) + ' small'}>{l.labelVi} {l.conditions.map(c => `${c.comparator} ${c.limit}`).join(' / ')}</span>) : <span className="muted">Chưa cấu hình</span>}
                {r && <span className="muted small"> · phiên bản {r.revision} từ {fmt(r.effectiveFrom)}</span>}</td>
              <td><button className="small" onClick={() => setEdit(m)}>{r ? 'Sửa' : 'Đặt ngưỡng'}</button>{r && <button className="small" onClick={() => setRevoke(r)}>Bỏ ngưỡng</button>}</td></tr>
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
      n: String(l.consecutiveValidCount), immediate: l.immediate, clear: l.clear ? String(l.clear.limit) : '' }
  }
  const [levels, setLevels] = useState<LevelForm[]>([init('YELLOW', 'Vàng', 1), init('RED', 'Đỏ', 2)])
  const [source, setSource] = useState(current?.sourceDocument ?? '')
  const [error, setError] = useState<unknown>(null)
  const set = (i: number, p: Partial<LevelForm>) => setLevels(ls => ls.map((l, j) => j === i ? { ...l, ...p } : l))
  return (
    <Modal title={`Ngưỡng cảnh báo – ${m.code} (${m.canonicalUnit})`} onClose={onClose}>
      <form onSubmit={async e => {
        e.preventDefault(); setError(null)
        const body: ThresholdLevelDef[] = levels.filter(l => l.on).map((l, i) => {
          const conds = [...(l.upper.trim() ? [{ comparator: '>', limit: Number(l.upper) }] : []), ...(l.lower.trim() ? [{ comparator: '<', limit: Number(l.lower) }] : [])]
          const up = l.upper.trim() !== ''
          return { code: l.code, rank: i + 1, labelVi: l.label, kind: 'ABSOLUTE', conditions: conds, consecutiveValidCount: Number(l.n) || 1, immediate: l.immediate,
            clear: l.clear.trim() ? { comparator: up ? '<' : '>', limit: Number(l.clear) } : null, consecutiveClearCount: 1 }
        })
        if (body.some(b => b.conditions.length === 0)) { setError('Mỗi mức đang bật cần ít nhất ngưỡng trên hoặc ngưỡng dưới.'); return }
        try { await api.createAlarmRule(project, { measurementId: m.measurementId, levels: body, effectiveFrom: null, phase: null, sourceDocument: source.trim() || null, note: null }); onClose(); await onDone() }
        catch (err) { setError(err) }
      }}>
        <p className="muted small">Vượt khi giá trị <b>lớn hơn ngưỡng trên</b> hoặc <b>nhỏ hơn ngưỡng dưới</b> (điền một hoặc cả hai). Mức Đỏ phải xa hơn mức Vàng.</p>
        {levels.map((l, i) => <div key={l.code} className="subcard">
          <label className="check"><input type="checkbox" checked={l.on} disabled={i === 0} onChange={e => set(i, { on: e.target.checked })} /> <b>Mức {l.label}</b></label>
          {l.on && <div className="grid2">
            <label>Ngưỡng trên (vượt khi &gt;)<input type="number" step="any" value={l.upper} onChange={e => set(i, { upper: e.target.value })} /></label>
            <label>Ngưỡng dưới (vượt khi &lt;)<input type="number" step="any" value={l.lower} onChange={e => set(i, { lower: e.target.value })} /></label>
            <label>Số lần đọc liên tiếp để xác nhận<input type="number" min={1} value={l.n} onChange={e => set(i, { n: e.target.value })} /></label>
            <label>Hết vượt khi trở lại (tùy chọn, chống nhấp nháy)<input type="number" step="any" value={l.clear} onChange={e => set(i, { clear: e.target.value })} /></label>
            <label className="check"><input type="checkbox" checked={l.immediate} onChange={e => set(i, { immediate: e.target.checked })} /> Báo ngay ở lần vượt đầu tiên</label>
          </div>}
        </div>)}
        <label>Căn cứ ngưỡng (tài liệu thiết kế, văn bản…)<input maxLength={300} value={source} onChange={e => setSource(e.target.value)} /></label>
        {current && <p className="muted small">Lưu sẽ tạo phiên bản {current.revision + 1}; phiên bản cũ kết thúc từ bây giờ, cảnh báo đã có giữ nguyên lịch sử.</p>}
        <ErrorBox error={error} />
        <div className="actions"><button type="button" onClick={onClose}>Hủy</button><button type="submit" className="primary">Lưu ngưỡng</button></div>
      </form>
    </Modal>
  )
}

function RevokeForm({ rule, onClose, onDone }: { rule: AlarmRule; onClose: () => void; onDone: () => Promise<void> }) {
  const [reason, setReason] = useState('')
  const [error, setError] = useState<unknown>(null)
  return (
    <Modal title={`Bỏ ngưỡng – ${rule.measurementCode}`} onClose={onClose}>
      <form onSubmit={async e => { e.preventDefault(); try { await api.revokeAlarmRule(rule.ruleId, reason.trim()); onClose(); await onDone() } catch (err) { setError(err) } }}>
        <p>Cảm biến sẽ chuyển về "Chưa cấu hình ngưỡng". Cảnh báo đang mở không tự đóng.</p>
        <label>Lý do (bắt buộc – thay đổi cách cảnh báo)<input required maxLength={500} value={reason} onChange={e => setReason(e.target.value)} /></label>
        <ErrorBox error={error} />
        <div className="actions"><button type="button" onClick={onClose}>Hủy</button><button type="submit" className="primary">Bỏ ngưỡng</button></div>
      </form>
    </Modal>
  )
}
