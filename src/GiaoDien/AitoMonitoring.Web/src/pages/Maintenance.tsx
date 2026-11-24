import { useCallback, useEffect, useState } from 'react'
import { api, type MntTarget, type MntWorkOrder, type Project } from '../api'
import { ErrorBox, Modal } from '../ui'

const PROJECT_KEY = 'aito.project'
export const MNT_CAT: Record<string, string> = {
  KIEM_TRA: 'Kiểm tra', BAO_DUONG: 'Bảo dưỡng', XAC_MINH_LOI: 'Xác minh lỗi', SUA_CHUA: 'Sửa chữa', XAC_NHAN_HIEU_CHUAN: 'Xác nhận hiệu chuẩn',
  HIEU_CHUAN_LAI: 'Hiệu chuẩn lại', THAY_THE: 'Thay thế', CAP_NHAT_FIRMWARE: 'Cập nhật firmware', PHUC_HOI: 'Phục hồi',
}
const ST: Record<string, [string, string]> = { CAN_THUC_HIEN: ['', 'Cần thực hiện'], DANG_THUC_HIEN: ['warn', 'Đang thực hiện'], HOAN_THANH: ['ok', 'Hoàn thành'], DA_HUY: ['off', 'Đã hủy'] }
const PRI: Record<string, string> = { THAP: 'Thấp', TRUNG_BINH: 'Trung bình', CAO: 'Cao' }
const RTS: Record<string, [string, string]> = { DU_DIEU_KIEN: ['ok', 'Đủ điều kiện'], CO_HAN_CHE: ['warn', 'Có hạn chế'], CHUA_DU: ['err', 'Chưa đủ'] }
const fmt = (s: string | null | undefined) => s ? new Date(s).toLocaleString() : '—'
const localInput = (s: string | null | undefined) => s ? new Date(new Date(s).getTime() - new Date().getTimezoneOffset() * 60000).toISOString().slice(0, 16) : ''

/** Bảo trì (Menu 13 R01): chỉ hai thẻ Công việc / Lịch sử. Lưu phiếu không thay đổi cấu hình, hệ số, cảnh báo hay số liệu. */
export function MaintenancePage() {
  const [projects, setProjects] = useState<Project[] | null>(null)
  const [project, setProject] = useState(() => { try { return localStorage.getItem(PROJECT_KEY) ?? '' } catch { return '' } })
  const [tab, setTab] = useState<'cv' | 'ls'>('cv')
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { api.projects().then(p => { setProjects(p); if (!p.some(x => x.projectId === project) && p[0]) setProject(p[0].projectId) }, setError) }, []) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { try { if (project) localStorage.setItem(PROJECT_KEY, project) } catch { /* bỏ qua */ } }, [project])
  return (
    <>
      <div className="toolbar">
        {projects && projects.length > 1 && <label className="inline">Dự án<select value={project} onChange={e => setProject(e.target.value)}>
          {projects.map(p => <option key={p.projectId} value={p.projectId}>{p.code} – {p.name}</option>)}</select></label>}
      </div>
      <div className="tabs"><button type="button" className={tab === 'cv' ? 'on' : ''} onClick={() => setTab('cv')}>Công việc</button>
        <button type="button" className={tab === 'ls' ? 'on' : ''} onClick={() => setTab('ls')}>Lịch sử</button></div>
      <ErrorBox error={error} />
      {project && tab === 'cv' && <Jobs project={project} />}
      {project && tab === 'ls' && <History project={project} />}
    </>
  )
}

function Jobs({ project }: { project: string }) {
  const [data, setData] = useState<Awaited<ReturnType<typeof api.workOrders>> | null>(null)
  const [status, setStatus] = useState(''); const [cat, setCat] = useState(''); const [due, setDue] = useState(''); const [q, setQ] = useState('')
  const [open, setOpen] = useState<string | null>(null)
  const [creating, setCreating] = useState(false)
  const [plans, setPlans] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const load = useCallback(async () => { try { setData(await api.workOrders(project, { status, category: cat, due, q })); setError(null) } catch (e) { setError(e) } }, [project, status, cat, due, q])
  useEffect(() => { void load() }, [load])
  const s = data?.stats
  return (
    <>
      {s && <div className="tiles">
        <div className="tile" role="link" onClick={() => { setStatus('CAN_THUC_HIEN'); setDue('') }}><b>{s.todo}</b><span>cần thực hiện</span></div>
        <div className="tile" role="link" onClick={() => { setStatus('DANG_THUC_HIEN'); setDue('') }}><b>{s.doing}</b><span>đang thực hiện</span></div>
        <div className={'tile ' + (s.overdue ? 'bad' : '')} role="link" onClick={() => { setStatus(''); setDue('overdue') }}><b>{s.overdue}</b><span>quá hạn</span></div>
        <div className={'tile ' + (s.awaitingRts ? 'bad' : '')}><b>{s.awaitingRts}</b><span>chờ kiểm tra trở lại vận hành</span></div>
      </div>}
      <div className="toolbar">
        <input placeholder="Tìm mã phiếu, thiết bị, serial…" value={q} onChange={e => setQ(e.target.value)} />
        <select value={status} onChange={e => setStatus(e.target.value)}><option value="">Việc còn mở</option>{Object.entries(ST).map(([k, [, l]]) => <option key={k} value={k}>{l}</option>)}</select>
        <select value={cat} onChange={e => setCat(e.target.value)}><option value="">Mọi loại</option>{Object.entries(MNT_CAT).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select>
        <select value={due} onChange={e => setDue(e.target.value)}><option value="">Mọi hạn</option><option value="overdue">Quá hạn</option><option value="soon">Đến hạn trong 14 ngày</option></select>
        <span className="grow" />
        <button type="button" onClick={() => setPlans(true)}>Kế hoạch định kỳ</button>
        <button className="primary" onClick={() => setCreating(true)}>+ Tạo công việc</button>
      </div>
      <ErrorBox error={error} />
      <section className="card">
        {data && data.items.length === 0 ? <p className="muted">Không có công việc phù hợp bộ lọc.</p> :
          <table className="grid"><thead><tr><th>Mã</th><th>Thiết bị / đối tượng</th><th>Loại</th><th>Hạn</th><th>Ưu tiên</th><th>Trạng thái</th><th>Phụ trách</th><th></th></tr></thead>
            <tbody>{data?.items.map(w => <tr key={w.workOrderId}><td className="mono">{w.code}</td><td>{w.targetLabel}{w.sourceKind === 'ALARM' && <span className="tag warn small"> từ cảnh báo</span>}</td>
              <td>{MNT_CAT[w.category] ?? w.category}</td><td>{fmt(w.dueAt)}{w.overdue && <span className="tag err small"> quá hạn</span>}</td><td>{PRI[w.priority]}</td>
              <td><span className={'tag ' + ST[w.status][0]}>{ST[w.status][1]}</span></td><td>{w.assignee ?? '—'}</td>
              <td><button className="small" onClick={() => setOpen(w.workOrderId)}>Mở</button></td></tr>)}</tbody></table>}
        {data && data.total > data.items.length && <p className="muted small">Hiển thị {data.items.length}/{data.total} – lọc để thu hẹp.</p>}
        <p className="muted small">Quá hạn là thuộc tính của công việc – không làm số liệu thành không hợp lệ và không đóng cảnh báo.</p>
      </section>
      {creating && <CreateJob project={project} onClose={() => setCreating(false)} onDone={async id => { setCreating(false); await load(); setOpen(id) }} />}
      {open && <JobDetail id={open} onClose={() => setOpen(null)} onChanged={load} />}
      {plans && <Plans project={project} onClose={() => setPlans(false)} onChanged={load} />}
    </>
  )
}

export function CreateJob({ project, onClose, onDone, source }: { project: string; onClose: () => void; onDone: (id: string) => Promise<void>
  source?: { kind: string; id: string; reason: string; targetHint?: string } }) {
  const [targets, setTargets] = useState<MntTarget[]>([])
  const [target, setTarget] = useState('')
  const [other, setOther] = useState('')
  const [cat, setCat] = useState(source ? 'XAC_MINH_LOI' : 'KIEM_TRA')
  const [pri, setPri] = useState(source ? 'CAO' : 'TRUNG_BINH')
  const [reason, setReason] = useState(source?.reason ?? '')
  const [dueAt, setDueAt] = useState('')
  const [assignee, setAssignee] = useState('')
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { api.mntTargets(project).then(t => { setTargets(t); setTarget(t.find(x => source?.targetHint && x.serial === source.targetHint)?.id ?? t[0]?.id ?? 'OTHER') }, setError) }, [project]) // eslint-disable-line react-hooks/exhaustive-deps
  const t = targets.find(x => x.id === target)
  return (
    <Modal title="Tạo công việc bảo trì" onClose={onClose}>
      <form onSubmit={async e => {
        e.preventDefault(); setError(null)
        try {
          const w = await api.createWorkOrder(project, { targetKind: t?.kind ?? 'OTHER', targetId: t?.id ?? null, targetLabel: t ? null : other, category: cat, priority: pri, reason,
            dueAt: dueAt ? new Date(dueAt).toISOString() : null, assignee: assignee || null, sourceKind: source?.kind ?? null, sourceId: source?.id ?? null, idempotencyKey: null })
          await onDone(w.workOrderId)
        } catch (err) { setError(err) }
      }}>
        <label>Thiết bị / đối tượng<select value={target} onChange={e => setTarget(e.target.value)}>
          {targets.map(x => <option key={x.id} value={x.id}>{x.kind === 'SENSOR' ? 'Cảm biến' : x.kind === 'DATALOGGER' ? 'Bộ ghi' : 'Trạm'}: {x.label}{x.serial ? ` – ${x.serial}` : ''}{x.point ? ` (${x.point})` : ''}</option>)}
          <option value="OTHER">Khác (modem, nguồn, cáp, tủ…)</option></select></label>
        {target === 'OTHER' && <label>Tên đối tượng<input required value={other} onChange={e => setOther(e.target.value)} /></label>}
        <div className="grid2">
          <label>Loại công việc<select value={cat} onChange={e => setCat(e.target.value)}>{Object.entries(MNT_CAT).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select></label>
          <label>Ưu tiên<select value={pri} onChange={e => setPri(e.target.value)}>{Object.entries(PRI).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select></label>
          <label>Hạn<input type="datetime-local" value={dueAt} onChange={e => setDueAt(e.target.value)} /></label>
          <label>Người phụ trách<input value={assignee} onChange={e => setAssignee(e.target.value)} /></label>
        </div>
        <label>Mục tiêu / lý do<input required value={reason} onChange={e => setReason(e.target.value)} /></label>
        <ErrorBox error={error} />
        <div className="actions"><button type="button" onClick={onClose}>Hủy</button><button type="submit" className="primary">Tạo</button></div>
      </form>
    </Modal>
  )
}

function JobDetail({ id, onClose, onChanged }: { id: string; onClose: () => void; onChanged: () => Promise<void> }) {
  const [d, setD] = useState<Awaited<ReturnType<typeof api.workOrder>> | null>(null)
  const [w, setW] = useState<MntWorkOrder | null>(null)
  const [editReason, setEditReason] = useState('')
  const [cancel, setCancel] = useState<string | null>(null)
  const [error, setError] = useState<unknown>(null)
  const [saved, setSaved] = useState(false)
  const load = useCallback(async () => { try { const x = await api.workOrder(id); setD(x); setW(x.workOrder) } catch (e) { setError(e) } }, [id])
  useEffect(() => { void load() }, [load])
  if (!w || !d) return <Modal title="Phiếu bảo trì" onClose={onClose}><ErrorBox error={error} />{!error && <p className="muted">Đang tải…</p>}</Modal>
  const ro = w.status === 'DA_HUY'
  const set = (p: Partial<MntWorkOrder>) => setW({ ...w, ...p })
  const save = async () => {
    setError(null); setSaved(false)
    try {
      const x = await api.updateWorkOrder(id, { expectedVersion: w.version, assignee: w.assignee, actualFrom: w.actualFrom, actualTo: w.actualTo, actions: w.actions, result: w.result,
        before: w.before, after: w.after, checklist: w.checklist, impact: w.impact, returnToService: w.returnToService, firmwareBefore: w.firmwareBefore, firmwareAfter: w.firmwareAfter,
        editReason: editReason || null })
      setW(x); setSaved(true); await onChanged(); await load()
    } catch (e) { setError(e) } // giữ nguyên nội dung đã nhập khi lỗi (TC-MNT-43)
  }
  const go = async (to: string, reason?: string) => { setError(null); try { await api.transitionWorkOrder(id, w.version, to, reason ?? null); await load(); await onChanged() } catch (e) { setError(e) } }
  const meas = (k: 'before' | 'after') => w[k] ?? []
  const setMeas = (k: 'before' | 'after', i: number, p: Partial<NonNullable<MntWorkOrder['before']>[number]>) => set({ [k]: meas(k).map((m, j) => j === i ? { ...m, ...p } : m) } as Partial<MntWorkOrder>)
  return (
    <Modal title={`${w.code} – ${MNT_CAT[w.category] ?? w.category}`} onClose={onClose}>
      <p><b>{w.targetLabel}</b> · <span className={'tag ' + ST[w.status][0]}>{ST[w.status][1]}</span> · ưu tiên {PRI[w.priority]} · hạn {fmt(w.dueAt)}</p>
      <p className="muted small">{w.reason}{w.sourceKind === 'ALARM' && ' · tạo từ cảnh báo (cảnh báo giữ nguyên)'}{w.cancelReason && ` · Lý do hủy: ${w.cancelReason}`}</p>
      {!ro && <div className="actions left">
        {w.status === 'CAN_THUC_HIEN' && <button onClick={() => void go('DANG_THUC_HIEN')}>Bắt đầu</button>}
        {w.status !== 'HOAN_THANH' && <button onClick={() => void go('HOAN_THANH')}>Hoàn thành</button>}
        {w.status !== 'HOAN_THANH' && <button onClick={() => setCancel('')}>Hủy phiếu</button>}
      </div>}
      {cancel !== null && <div className="subcard"><label>Lý do hủy<input value={cancel} onChange={e => setCancel(e.target.value)} /></label>
        <button disabled={!cancel.trim()} onClick={() => void go('DA_HUY', cancel)}>Xác nhận hủy</button></div>}

      <details open><summary><b>1. Thông tin thực hiện</b></summary><div className="grid2">
        <label>Người thực hiện<input disabled={ro} value={w.assignee ?? ''} onChange={e => set({ assignee: e.target.value })} /></label>
        <span />
        <label>Bắt đầu thực tế<input disabled={ro} type="datetime-local" value={localInput(w.actualFrom)} onChange={e => set({ actualFrom: e.target.value ? new Date(e.target.value).toISOString() : null })} /></label>
        <label>Kết thúc thực tế<input disabled={ro} type="datetime-local" value={localInput(w.actualTo)} onChange={e => set({ actualTo: e.target.value ? new Date(e.target.value).toISOString() : null })} /></label>
      </div>
        <label>Thao tác đã làm<textarea disabled={ro} rows={2} value={w.actions ?? ''} onChange={e => set({ actions: e.target.value })} /></label></details>

      <details><summary><b>2. Kiểm tra trước – sau và danh mục</b></summary>
        {(['before', 'after'] as const).map(k => <div key={k} className="subcard"><h4>{k === 'before' ? 'Đo / kiểm tra trước can thiệp' : 'Đo / xác minh sau can thiệp'}</h4>
          {meas(k).map((m, i) => <div key={i} className="grid2">
            <label>Hạng mục<input disabled={ro} value={m.item} onChange={e => setMeas(k, i, { item: e.target.value })} /></label>
            <label>Giá trị (để trống nếu không đo được)<input disabled={ro} type="number" step="any" value={m.value ?? ''} onChange={e => setMeas(k, i, { value: e.target.value === '' ? null : Number(e.target.value) })} /></label>
            <label>Đơn vị<input disabled={ro} value={m.unit ?? ''} onChange={e => setMeas(k, i, { unit: e.target.value })} /></label>
            <label>Nguồn / dụng cụ<input disabled={ro} value={m.source ?? ''} onChange={e => setMeas(k, i, { source: e.target.value })} /></label>
          </div>)}
          {!ro && <button type="button" className="small" onClick={() => set({ [k]: [...meas(k), { at: new Date().toISOString(), item: '', value: null, unit: null, source: null, quality: null, note: null }] } as Partial<MntWorkOrder>)}>+ Thêm số đo</button>}
        </div>)}
        <table className="grid small"><thead><tr><th>Mục kiểm tra</th><th>Kết quả</th><th>Ghi chú</th></tr></thead>
          <tbody>{(w.checklist ?? []).map((c, i) => <tr key={c.code}><td>{c.label}</td>
            <td><select disabled={ro} value={c.response ?? ''} onChange={e => set({ checklist: w.checklist!.map((x, j) => j === i ? { ...x, response: e.target.value || null } : x) })}>
              <option value="">—</option><option value="DAT">Đạt</option><option value="KHONG_DAT">Không đạt</option><option value="KHONG_AP_DUNG">Không áp dụng</option></select></td>
            <td><input disabled={ro} value={c.remarks ?? ''} onChange={e => set({ checklist: w.checklist!.map((x, j) => j === i ? { ...x, remarks: e.target.value } : x) })} /></td></tr>)}</tbody></table>
        {w.category === 'CAP_NHAT_FIRMWARE' && <div className="grid2"><label>Firmware trước<input disabled={ro} value={w.firmwareBefore ?? ''} onChange={e => set({ firmwareBefore: e.target.value })} /></label>
          <label>Firmware sau<input disabled={ro} value={w.firmwareAfter ?? ''} onChange={e => set({ firmwareAfter: e.target.value })} /></label></div>}
      </details>

      <details><summary><b>3. Ảnh hưởng, kết quả và trở lại vận hành</b></summary>
        <div className="grid2">
          <label>Số liệu nghi vấn từ<input disabled={ro} type="datetime-local" value={localInput(w.impact?.suspectFrom)} onChange={e => set({ impact: { ...(w.impact ?? Imp()), suspectFrom: e.target.value ? new Date(e.target.value).toISOString() : null } })} /></label>
          <label>đến<input disabled={ro} type="datetime-local" value={localInput(w.impact?.suspectTo)} onChange={e => set({ impact: { ...(w.impact ?? Imp()), suspectTo: e.target.value ? new Date(e.target.value).toISOString() : null } })} /></label>
          <label>Mất giám sát từ<input disabled={ro} type="datetime-local" value={localInput(w.impact?.downtimeFrom)} onChange={e => set({ impact: { ...(w.impact ?? Imp()), downtimeFrom: e.target.value ? new Date(e.target.value).toISOString() : null } })} /></label>
          <label>đến<input disabled={ro} type="datetime-local" value={localInput(w.impact?.downtimeTo)} onChange={e => set({ impact: { ...(w.impact ?? Imp()), downtimeTo: e.target.value ? new Date(e.target.value).toISOString() : null } })} /></label>
        </div>
        <label>Ảnh hưởng zero / baseline / hiệu chuẩn<input disabled={ro} value={w.impact?.zeroBaselineCalibration ?? ''} onChange={e => set({ impact: { ...(w.impact ?? Imp()), zeroBaselineCalibration: e.target.value } })} /></label>
        <label className="check"><input disabled={ro} type="checkbox" checked={w.impact?.needRecalculation ?? false} onChange={e => set({ impact: { ...(w.impact ?? Imp()), needRecalculation: e.target.checked } })} /> Cần tính lại kết quả kỹ thuật (thực hiện tại Hệ số & công thức)</label>
        <label>Kết quả công việc<textarea disabled={ro} rows={2} value={w.result ?? ''} onChange={e => set({ result: e.target.value })} /></label>
        <div className="subcard"><h4>Trở lại vận hành (đánh giá riêng, không tự đạt khi phiếu hoàn thành)</h4>
          <div className="toolbar">{Object.entries(RTS).map(([k, [, l]]) => <label key={k} className="inline check"><input disabled={ro} type="radio" checked={w.returnToService?.outcome === k}
            onChange={() => set({ returnToService: { outcome: k, restrictions: w.returnToService?.restrictions ?? null, checks: w.returnToService?.checks ?? [], assessor: w.returnToService?.assessor ?? null, assessedAt: null } })} /> {l}</label>)}</div>
          {w.returnToService?.outcome === 'CO_HAN_CHE' && <label>Hạn chế còn lại<input disabled={ro} value={w.returnToService.restrictions ?? ''} onChange={e => set({ returnToService: { ...w.returnToService!, restrictions: e.target.value } })} /></label>}
          {w.returnToService && <div className="toolbar wrap">{['Nguồn đo', 'Đơn vị', 'Cấu hình', 'Baseline', 'Cảnh báo', 'Chuỗi số liệu sau can thiệp'].map(c => <label key={c} className="inline check">
            <input disabled={ro} type="checkbox" checked={w.returnToService!.checks.includes(c)} onChange={e => set({ returnToService: { ...w.returnToService!, checks: e.target.checked ? [...w.returnToService!.checks, c] : w.returnToService!.checks.filter(x => x !== c) } })} /> {c}</label>)}</div>}
        </div>
      </details>

      <details><summary><b>Bằng chứng ({d.evidence.length})</b></summary>
        <ul className="plain">{d.evidence.map(e => <li key={e.evidenceId}><a href={`/api/v1/maintenance/evidence/${e.evidenceId}`}>{e.fileName}</a> <span className="muted small">{e.kind} · {(e.size / 1024).toFixed(0)} KB · {fmt(e.uploadedAt)}</span></li>)}</ul>
        {!ro && <Upload id={id} onDone={load} />}
      </details>
      <details><summary className="small">Nhật ký ({d.audit.length})</summary>
        <ul className="plain small">{d.audit.map((a, i) => <li key={i}>{fmt(a.at)} · {a.action}</li>)}</ul></details>
      {w.status === 'HOAN_THANH' && <label>Lý do sửa phiếu đã hoàn thành<input value={editReason} onChange={e => setEditReason(e.target.value)} /></label>}
      <ErrorBox error={error} />
      {saved && <div className="alert ok">✓ Đã lưu</div>}
      <div className="actions"><button onClick={onClose}>Đóng</button>{!ro && <button className="primary" onClick={() => void save()}>Lưu phiếu</button>}</div>
    </Modal>
  )
}
const Imp = () => ({ suspectFrom: null, suspectTo: null, downtimeFrom: null, downtimeTo: null, scope: null, zeroBaselineCalibration: null, needRecalculation: false, notes: null })

function Upload({ id, onDone }: { id: string; onDone: () => Promise<void> }) {
  const [file, setFile] = useState<File | null>(null)
  const [kind, setKind] = useState('ANH')
  const [error, setError] = useState<unknown>(null)
  return <div className="toolbar">
    <select value={kind} onChange={e => setKind(e.target.value)}><option value="ANH">Ảnh</option><option value="BIEN_BAN">Biên bản</option><option value="NHAT_KY">Nhật ký</option><option value="CHUNG_CHI">Chứng chỉ</option><option value="DU_LIEU">Dữ liệu</option></select>
    <input type="file" accept=".jpg,.jpeg,.png,.pdf,.txt,.csv,.xlsx,.docx" onChange={e => setFile(e.target.files?.[0] ?? null)} />
    <button disabled={!file} onClick={async () => { setError(null); try { await api.uploadEvidence(id, file!, kind); setFile(null); await onDone() } catch (e) { setError(e) } }}>Tải lên</button>
    <ErrorBox error={error} /><span className="muted small">≤ 10 MB</span></div>
}

function Plans({ project, onClose, onChanged }: { project: string; onClose: () => void; onChanged: () => Promise<void> }) {
  const [plans, setPlans] = useState<Awaited<ReturnType<typeof api.mntPlans>>>([])
  const [targets, setTargets] = useState<MntTarget[]>([])
  const [f, setF] = useState({ target: '', other: '', cat: 'KIEM_TRA', days: '', source: '', start: new Date().toISOString().slice(0, 10) })
  const [msg, setMsg] = useState<string | null>(null)
  const [error, setError] = useState<unknown>(null)
  const load = useCallback(async () => { try { setPlans(await api.mntPlans(project)) } catch (e) { setError(e) } }, [project])
  useEffect(() => { void load(); api.mntTargets(project).then(setTargets, setError) }, [load, project])
  const t = targets.find(x => x.id === f.target)
  return (
    <Modal title="Kế hoạch bảo trì định kỳ" onClose={onClose}>
      <table className="grid small"><thead><tr><th>Đối tượng</th><th>Loại</th><th>Chu kỳ</th><th>Nguồn chu kỳ</th><th>Hạn tiếp theo</th></tr></thead>
        <tbody>{plans.map(p => <tr key={p.planId}><td>{p.targetLabel}</td><td>{MNT_CAT[p.category]}</td><td>{p.intervalDays} ngày</td><td>{p.intervalSource}</td>
          <td>{p.nextDue}{p.overdue && <span className="tag err small"> quá hạn</span>}<div className="muted small">{p.dueRule}</div></td></tr>)}</tbody></table>
      <div className="actions left"><button onClick={async () => { try { const r = await api.generateFromPlans(project, 14); setMsg(`Đã tạo ${r.created} công việc đến hạn trong 14 ngày (không tạo trùng).`); await onChanged() } catch (e) { setError(e) } }}>Tạo công việc cho kế hoạch đến hạn (14 ngày)</button></div>
      {msg && <div className="alert ok">{msg}</div>}
      <form className="subcard" onSubmit={async e => {
        e.preventDefault(); setError(null)
        try { await api.createPlan(project, { targetKind: t?.kind ?? 'OTHER', targetId: t?.id ?? null, targetLabel: t ? null : f.other, category: f.cat, intervalDays: Number(f.days), intervalSource: f.source, startDate: f.start, lastCompleted: null, assignee: null, enabled: true, expectedVersion: null }); await load() }
        catch (err) { setError(err) }
      }}>
        <h4>Thêm kế hoạch</h4>
        <div className="grid2">
          <label>Đối tượng<select value={f.target} onChange={e => setF({ ...f, target: e.target.value })}><option value="">Khác…</option>{targets.map(x => <option key={x.id} value={x.id}>{x.label}{x.serial ? ` – ${x.serial}` : ''}</option>)}</select></label>
          {!f.target && <label>Tên đối tượng<input required value={f.other} onChange={e => setF({ ...f, other: e.target.value })} /></label>}
          <label>Loại công việc<select value={f.cat} onChange={e => setF({ ...f, cat: e.target.value })}>{Object.entries(MNT_CAT).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select></label>
          <label>Chu kỳ (ngày)<input required type="number" min={1} value={f.days} onChange={e => setF({ ...f, days: e.target.value })} /></label>
          <label>Ngày bắt đầu<input type="date" value={f.start} onChange={e => setF({ ...f, start: e.target.value })} /></label>
        </div>
        <label>Nguồn của chu kỳ (hướng dẫn hãng, tiêu chuẩn, yêu cầu dự án…)<input required value={f.source} onChange={e => setF({ ...f, source: e.target.value })} /></label>
        <ErrorBox error={error} />
        <div className="actions"><button type="submit" className="primary">Thêm kế hoạch</button></div>
      </form>
    </Modal>
  )
}

function History({ project }: { project: string }) {
  const [q, setQ] = useState('')
  const [rows, setRows] = useState<Awaited<ReturnType<typeof api.mntHistory>> | null>(null)
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { const t = setTimeout(() => { api.mntHistory(project, q).then(setRows, setError) }, 250); return () => clearTimeout(t) }, [project, q])
  return (
    <section className="card">
      <div className="toolbar"><input placeholder="Tìm theo serial, thiết bị, điểm, mã phiếu…" value={q} onChange={e => setQ(e.target.value)} /></div>
      <ErrorBox error={error} />
      {rows?.length === 0 && <p className="muted">Chưa có lịch sử.</p>}
      <ul className="timeline">{rows?.map((r, i) => <li key={i}>
        <span className="mono small">{fmt(r.at)}</span>{' '}
        {r.kind === 'WORK_ORDER' ? <><b>{r.code}</b> {MNT_CAT[r.category!] ?? r.category} – {r.targetLabel} <span className={'tag small ' + ST[r.status!][0]}>{ST[r.status!][1]}</span>
          {r.rts && <span className={'tag small ' + RTS[r.rts][0]}>{RTS[r.rts][1]}</span>}<div className="muted small">{r.cancel ? `Lý do hủy: ${r.cancel}` : r.text}</div></>
          : <><b>{r.kind === 'INSTALL' ? 'Lắp' : 'Tháo'}</b> cảm biến {r.modelCode} <span className="mono">{r.serial}</span> tại điểm {r.point}</>}
      </li>)}</ul>
    </section>
  )
}
