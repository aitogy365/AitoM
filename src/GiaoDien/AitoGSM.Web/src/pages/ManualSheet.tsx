import { useCallback, useContext, useEffect, useMemo, useRef, useState } from 'react'
import { api, ApiError, type ManualItem, type ManualSheet as Sheet, type ManualSheetSaved, type Project } from '../api'
import { LangContext } from '../i18n'
import { useSharedProject } from '../nav'
import { Modal } from '../ui'

/**
 * Nhập tay ĐỢT ĐO (chủ dự án 15/12/2026: "làm lại nhập tay" – giao diện cũ bị gỡ 28/11 khi chuyển dự báo sang Tools).
 * Một bảng duy nhất như sổ đo: chọn ngày giờ đợt đo → gõ hoặc dán từ Excel giá trị từng điểm → «Kiểm tra & Lưu».
 * Thông minh: hiện số lần trước + chênh lệch; tự đánh dấu chênh lệch KHÁC THƯỜNG so với các điểm cùng đại lượng (trung vị ± 5·MAD);
 * mở lại đợt cũ để xem / sửa (sửa bắt buộc lý do, giữ bản cũ); dán 1 cột (điền xuống) hoặc 2 cột «Mã điểm | Giá trị».
 * Thêm điểm đo tay ngay tại chỗ (một hoặc nhiều mã cùng lúc). Từ điển vi/en riêng (CO_TU_DIEN_RIENG).
 */
const ROLES: Record<string, { vi: string; en: string; unit: string }> = {
  MARK_ELEVATION: { vi: 'Cao độ mốc', en: 'Mark elevation', unit: 'm' },
  SETTLEMENT: { vi: 'Độ lún', en: 'Settlement', unit: 'mm' },
  DISP_X: { vi: 'Chuyển vị X', en: 'Displacement X', unit: 'mm' },
  DISP_Y: { vi: 'Chuyển vị Y', en: 'Displacement Y', unit: 'mm' },
  DISP_Z: { vi: 'Chuyển vị Z', en: 'Displacement Z', unit: 'mm' },
  WALL_DISP: { vi: 'Chuyển vị tường', en: 'Wall displacement', unit: 'mm' },
  GROUNDWATER: { vi: 'Mực nước ngầm', en: 'Groundwater level', unit: 'm' },
  HEAD: { vi: 'Cột nước', en: 'Head', unit: 'm' },
  RESERVOIR_UP: { vi: 'Mực nước thượng lưu', en: 'Upstream water level', unit: 'm' },
  RESERVOIR_DOWN: { vi: 'Mực nước hạ lưu', en: 'Downstream water level', unit: 'm' },
  EMBANKMENT_HEIGHT: { vi: 'Chiều cao đắp', en: 'Fill height', unit: 'm' },
  EXCAVATION_DEPTH: { vi: 'Chiều sâu đào', en: 'Excavation depth', unit: 'm' },
  RAIN: { vi: 'Lượng mưa', en: 'Rainfall', unit: 'mm' },
  PORE_PRESSURE: { vi: 'Áp lực nước lỗ rỗng', en: 'Pore pressure', unit: 'kPa' },
  AIR_TEMP: { vi: 'Nhiệt độ không khí', en: 'Air temperature', unit: '°C' },
  CONCRETE_TEMP: { vi: 'Nhiệt độ bê tông', en: 'Concrete temperature', unit: '°C' },
  LOAD: { vi: 'Tải trọng', en: 'Load', unit: 'kPa' },
  BAROMETRIC: { vi: 'Áp suất khí quyển', en: 'Barometric pressure', unit: 'kPa' },
}
const TYPES: Record<string, { vi: string; en: string; roles: string[]; icon: string }> = {
  SURVEY_MARK: { vi: 'Mốc quan trắc (lún / chuyển dịch)', en: 'Survey mark (settlement / movement)', roles: ['MARK_ELEVATION'], icon: '📍' },
  SETTLEMENT_PLATE: { vi: 'Bàn đo lún', en: 'Settlement plate', roles: ['SETTLEMENT'], icon: '⬇' },
  PLUMB: { vi: 'Quả dọi', en: 'Plumb line', roles: ['DISP_X', 'DISP_Y'], icon: '⟂' },
  WATER_GAUGE: { vi: 'Thước đo nước / giếng', en: 'Water gauge / well', roles: ['GROUNDWATER'], icon: '💧' },
  OTHER: { vi: 'Khác', en: 'Other', roles: [], icon: '•' },
}

const T = {
  vi: {
    lead: 'Như sổ đo: chọn ngày giờ đợt đo, gõ hoặc dán từ Excel giá trị từng điểm, rồi bấm «Kiểm tra & Lưu».',
    project: 'Dự án', when: 'Ngày giờ đợt đo', now: 'Bây giờ', epochs: 'Đợt đã nhập', newEpoch: '+ Đợt mới', search: 'Tìm điểm…',
    point: 'Điểm', qty: 'Đại lượng', prev: 'Lần trước', value: 'Giá trị đợt này', delta: 'Chênh lệch', state: '',
    st: { NEW: 'Mới', HAS: 'Đã có', CHANGE: 'Sẽ sửa' } as Record<string, string>,
    odd: 'Khác thường so với các điểm cùng đại lượng – kiểm tra lại', bad: 'Không phải số', ambiguous: 'Số có cả dấu chấm và dấu phẩy',
    filled: (n: number, t: number) => `Đã điền ${n}/${t}`, check: 'Kiểm tra & Lưu', clear: 'Xóa ô đã gõ',
    paste: 'Dán từ Excel: 1 cột (điền xuống từ ô đang chọn) hoặc 2 cột «Mã điểm | Giá trị».',
    empty: 'Dự án chưa có điểm đo tay. Bấm «Thêm điểm đo tay» để tạo (mốc lún, bàn đo lún, quả dọi, giếng nước…).',
    add: '+ Thêm điểm đo tay', addTitle: 'Thêm điểm đo tay', codes: 'Mã điểm', codesHint: 'Mỗi dòng một mã – dán cả cột từ Excel để tạo nhiều điểm cùng lúc.',
    name: 'Tên (tùy chọn, chỉ khi tạo 1 điểm)', type: 'Loại điểm', roles: 'Đo đại lượng nào', create: (n: number) => n > 1 ? `Tạo ${n} điểm` : 'Tạo điểm', created: (n: number) => `Đã tạo ${n} điểm.`,
    exists: (c: string) => `${c}: đã có`, needRole: 'Chọn ít nhất một đại lượng.', needCode: 'Nhập mã điểm.',
    sumTitle: 'Kiểm tra đợt đo', sumAdd: 'Thêm mới', sumChange: 'Sửa số cũ', sumSame: 'Không đổi', oddCount: (n: number) => `${n} giá trị khác thường – nên xem lại trước khi lưu.`,
    reason: 'Lý do sửa (bắt buộc khi sửa số cũ)', save: 'Lưu đợt đo', cancel: 'Quay lại sửa', saved: (a: number, c: number) => `Đã lưu: ${a} giá trị mới${c ? `, sửa ${c}` : ''}. Giá trị kỹ thuật, biểu đồ, cảnh báo tự cập nhật sau vài giây.`,
    nothing: 'Chưa gõ giá trị nào.', future: 'Ngày giờ đợt đo đang ở tương lai.', oldDate: (d: string) => `Đang xem đợt ${d} – sửa ô nào thì ô đó được ghi là SỬA (giữ bản cũ).`,
    tz: (z: string) => `Giờ theo múi giờ dự án (${z}).`, unitNote: 'Đơn vị cố định theo đại lượng – không cần quy đổi.',
  },
  en: {
    lead: 'Like a field book: pick the survey date and time, type or paste values from Excel for each point, then press “Check & Save”.',
    project: 'Project', when: 'Survey date & time', now: 'Now', epochs: 'Entered surveys', newEpoch: '+ New survey', search: 'Find point…',
    point: 'Point', qty: 'Quantity', prev: 'Previous', value: 'This survey', delta: 'Change', state: '',
    st: { NEW: 'New', HAS: 'Exists', CHANGE: 'Will correct' } as Record<string, string>,
    odd: 'Unusual compared with other points of the same quantity – please re-check', bad: 'Not a number', ambiguous: 'Number has both dot and comma',
    filled: (n: number, t: number) => `Filled ${n}/${t}`, check: 'Check & Save', clear: 'Clear typed cells',
    paste: 'Paste from Excel: 1 column (fills down from the selected cell) or 2 columns “Point code | Value”.',
    empty: 'This project has no manual points yet. Press “Add manual points” (survey marks, settlement plates, plumb lines, wells…).',
    add: '+ Add manual points', addTitle: 'Add manual points', codes: 'Point codes', codesHint: 'One code per line – paste a whole Excel column to create many points at once.',
    name: 'Name (optional, single point only)', type: 'Point type', roles: 'Quantities measured', create: (n: number) => n > 1 ? `Create ${n} points` : 'Create point', created: (n: number) => `${n} point(s) created.`,
    exists: (c: string) => `${c}: already exists`, needRole: 'Choose at least one quantity.', needCode: 'Enter a point code.',
    sumTitle: 'Survey check', sumAdd: 'New values', sumChange: 'Corrections', sumSame: 'Unchanged', oddCount: (n: number) => `${n} unusual value(s) – review before saving.`,
    reason: 'Reason for correction (required when changing old values)', save: 'Save survey', cancel: 'Back to editing', saved: (a: number, c: number) => `Saved: ${a} new value(s)${c ? `, ${c} corrected` : ''}. Engineering values, charts and alarms update in a few seconds.`,
    nothing: 'No value typed yet.', future: 'The survey time is in the future.', oldDate: (d: string) => `Viewing survey ${d} – any cell you change is recorded as a CORRECTION (old value kept).`,
    tz: (z: string) => `Times in the project time zone (${z}).`, unitNote: 'Units are fixed per quantity – no conversion needed.',
  },
}

/** Một ô số: chấp nhận dấu phẩy hoặc dấu chấm thập phân (không cả hai). */
function num(s: string): number | 'bad' | 'ambiguous' | null {
  const t = s.trim().replace(/\s/g, '').replace('−', '-')
  if (!t) return null
  if (t.includes('.') && t.includes(',')) return 'ambiguous'
  const v = Number(t.replace(',', '.'))
  return Number.isFinite(v) ? v : 'bad'
}
const fmt = (v: number, unit: string) => v.toFixed(unit === 'm' ? 3 : unit === 'mm' ? 1 : 2)
const median = (a: number[]) => { const s = [...a].sort((x, y) => x - y); const n = s.length; return n % 2 ? s[(n - 1) / 2] : (s[n / 2 - 1] + s[n / 2]) / 2 }

export function ManualSheet() {
  const lang = useContext(LangContext)
  const L = lang === 'en' ? T.en : T.vi
  const lbl = (r: string) => ROLES[r]?.[lang === 'en' ? 'en' : 'vi'] ?? r
  const [projects, setProjects] = useState<Project[]>([])
  const [project, setProject] = useSharedProject()
  const [sheet, setSheet] = useState<Sheet | null>(null)
  const [when, setWhen] = useState('')
  const [have, setHave] = useState<Record<string, number>>({})
  const [prev, setPrev] = useState<Record<string, { value: number; local: string }>>({})
  const [vals, setVals] = useState<Record<string, string>>({})
  const [q, setQ] = useState('')
  const [err, setErr] = useState<string | null>(null)
  const [ok, setOk] = useState<string | null>(null)
  const [check, setCheck] = useState<ManualSheetSaved | null>(null)
  const [reason, setReason] = useState('')
  const [busy, setBusy] = useState(false)
  const [adding, setAdding] = useState(false)
  const inputs = useRef<Record<string, HTMLInputElement | null>>({})

  useEffect(() => { api.projects().then(ps => { setProjects(ps); if (!project && ps[0]) setProject(ps[0].projectId) }, e => setErr((e as Error).message)) }, []) // eslint-disable-line react-hooks/exhaustive-deps
  const load = useCallback(async (keepWhen = false) => {
    if (!project) return
    try { const s = await api.manualSheet(project); setSheet(s); if (!keepWhen) setWhen(s.nowLocal); setErr(null) } catch (e) { setErr((e as Error).message) }
  }, [project])
  useEffect(() => { setVals({}); setOk(null); void load() }, [load])
  // giá trị đã có tại đợt đang chọn + đợt trước (để tính chênh lệch đúng cả khi mở lại đợt cũ)
  const loadAt = useCallback(async () => {
    if (!project || !/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}$/.test(when)) return
    try {
      const a = await api.manualSheetAt(project, when)
      setHave(Object.fromEntries(a.values.map(v => [v.measurementId, v.value])))
      setPrev(Object.fromEntries(a.previous.map(v => [v.measurementId, { value: v.value, local: v.local }])))
    } catch { setHave({}); setPrev({}) }
  }, [project, when])
  useEffect(() => { const t = window.setTimeout(() => void loadAt(), 300); return () => window.clearTimeout(t) }, [loadAt])

  const items = sheet?.items ?? []
  const shown = useMemo(() => { const k = q.trim().toLowerCase(); return k ? items.filter(i => `${i.pointCode} ${i.pointName} ${i.code} ${lbl(i.role)}`.toLowerCase().includes(k)) : items }, [items, q, lang]) // eslint-disable-line react-hooks/exhaustive-deps
  const isOld = Object.keys(have).length > 0
  // giá trị hiển thị trong ô: số đã gõ, nếu chưa gõ thì số đã có của đợt (khi mở lại đợt cũ)
  const cell = (i: ManualItem) => vals[i.measurementId] ?? (have[i.measurementId] !== undefined ? String(have[i.measurementId]) : '')
  const parsed = useMemo(() => Object.fromEntries(items.map(i => [i.measurementId, num(vals[i.measurementId] ?? '')])), [items, vals])
  const base = (i: ManualItem) => prev[i.measurementId]?.value ?? (isOld ? undefined : i.last?.value)
  const deltas = useMemo(() => {
    const d: Record<string, number> = {}
    for (const i of items) { const v = parsed[i.measurementId] ?? (have[i.measurementId] ?? null); const b = base(i); if (typeof v === 'number' && b !== undefined) d[i.measurementId] = v - b }
    return d
  }, [items, parsed, have, prev]) // eslint-disable-line react-hooks/exhaustive-deps
  // chênh lệch khác thường: so với các điểm cùng đại lượng (trung vị ± 5·MAD, cần ≥ 4 điểm)
  const odd = useMemo(() => {
    const out = new Set<string>()
    const byRole = new Map<string, string[]>()
    for (const i of items) if (deltas[i.measurementId] !== undefined) byRole.set(i.role, [...(byRole.get(i.role) ?? []), i.measurementId])
    for (const ids of byRole.values()) {
      if (ids.length < 4) continue
      const ds = ids.map(id => deltas[id]); const m = median(ds); const mad = median(ds.map(x => Math.abs(x - m)))
      const lim = Math.max(5 * 1.4826 * mad, 1e-9)
      for (const id of ids) if (Math.abs(deltas[id] - m) > lim && vals[id] !== undefined) out.add(id)
    }
    return out
  }, [items, deltas, vals])
  const typed = items.filter(i => typeof parsed[i.measurementId] === 'number')
  const invalid = items.filter(i => parsed[i.measurementId] === 'bad' || parsed[i.measurementId] === 'ambiguous')

  const onPaste = (start: ManualItem, e: React.ClipboardEvent<HTMLInputElement>) => {
    const text = e.clipboardData.getData('text')
    if (!/[\r\n\t]/.test(text.trim())) return
    e.preventDefault()
    const lines = text.replace(/\r/g, '').split('\n').filter(l => l.trim() !== '')
    const next = { ...vals }
    if (lines.every(l => l.split('\t').length >= 2)) {
      for (const l of lines) {
        const [c, v] = l.split('\t'); const code = c.trim().toLowerCase()
        const hit = items.filter(i => i.pointCode.toLowerCase() === code || i.code.toLowerCase() === code)
        if (hit.length >= 1) next[hit[0].measurementId] = v.trim()
      }
    } else {
      const from = shown.findIndex(i => i.measurementId === start.measurementId)
      lines.forEach((l, k) => { const it = shown[from + k]; if (it) next[it.measurementId] = l.split('\t')[0].trim() })
    }
    setVals(next)
  }
  const keyNav = (i: ManualItem, e: React.KeyboardEvent<HTMLInputElement>) => {
    if (e.key !== 'Enter' && e.key !== 'ArrowDown' && e.key !== 'ArrowUp') return
    e.preventDefault()
    const k = shown.findIndex(x => x.measurementId === i.measurementId) + (e.key === 'ArrowUp' ? -1 : 1)
    const n = shown[k]; if (n) inputs.current[n.measurementId]?.focus()
  }

  const payload = () => typed.map(i => ({ measurementId: i.measurementId, value: parsed[i.measurementId] as number }))
  const doCheck = async () => {
    setErr(null); setOk(null)
    if (invalid.length) { inputs.current[invalid[0].measurementId]?.focus(); setErr(`${invalid[0].pointCode}: ${parsed[invalid[0].measurementId] === 'ambiguous' ? L.ambiguous : L.bad}`); return }
    if (!typed.length) { setErr(L.nothing); return }
    setBusy(true)
    try { setCheck(await api.manualSheetSave(project, { local: when, values: payload(), dryRun: true })); setReason('') }
    catch (e) { setErr(e instanceof ApiError ? e.message : (e as Error).message) } finally { setBusy(false) }
  }
  const doSave = async () => {
    if (!check) return
    setBusy(true)
    try {
      const r = await api.manualSheetSave(project, { local: when, values: payload(), reason: reason.trim() || undefined })
      setCheck(null); setVals({}); setOk(L.saved(r.added, r.changed) + (r.problems?.length ? ` ⚠ ${r.problems.join('; ')}` : ''))
      window.setTimeout(() => { void load(true); void loadAt() }, 2500)
    } catch (e) { setErr((e as Error).message) } finally { setBusy(false) }
  }

  const status = (i: ManualItem) => {
    const v = parsed[i.measurementId]
    if (have[i.measurementId] !== undefined) return typeof v === 'number' && Math.abs(v - have[i.measurementId]) > 1e-9 ? 'CHANGE' : 'HAS'
    return typeof v === 'number' ? 'NEW' : ''
  }
  const oddIn = check?.rows?.filter(r => odd.has(r.measurementId)).length ?? 0

  return <section className="card ms">
    <p className="muted small">{L.lead}</p>
    <div className="ms-head">
      <label className="field">{L.project}
        {/* GD-3: dự án theo ô chọn ở thanh trên cùng – phiếu chỉ ghi tên */}<input readOnly value={(p => p ? `${p.code} – ${p.name}` : '')(projects.find(p => p.projectId === project))} /></label>
      <label className="field">{L.when}
        <span className="ms-when"><input type="datetime-local" value={when} max={sheet?.nowLocal} onChange={e => { setWhen(e.target.value); setVals({}) }} />
          <button type="button" className="small" onClick={() => { if (sheet) { setWhen(sheet.nowLocal); setVals({}) } }}>{L.now}</button></span></label>
      <span className="grow" />
      <button type="button" onClick={() => setAdding(true)}>{L.add}</button>
    </div>
    {sheet && <p className="muted small">{L.tz(sheet.timezone)} {L.unitNote}</p>}
    {sheet && sheet.epochs.length > 0 && <div className="ms-epochs"><span className="muted small">{L.epochs}:</span>
      {sheet.epochs.slice(0, 12).map(e => <button key={e.atUtc} type="button" className={'chip' + (e.local === when ? ' on' : '')} onClick={() => { setWhen(e.local); setVals({}) }}>
        {e.local.replace('T', ' ')} <small>({e.count})</small></button>)}</div>}
    {isOld && <div className="alert warn small">{L.oldDate(when.replace('T', ' '))}</div>}
    {err && <div className="alert err">{err}</div>}
    {ok && <div className="alert ok" role="status">{ok}</div>}

    {sheet && items.length === 0 && <p className="ms-empty">{L.empty}</p>}
    {items.length > 0 && <>
      <div className="ms-tools"><input type="search" placeholder={L.search} value={q} onChange={e => setQ(e.target.value)} /><span className="muted small">💡 {L.paste}</span></div>
      <div className="scroll ms-table"><table className="grid small">
        <thead><tr><th>{L.point}</th><th>{L.qty}</th><th className="num">{L.prev}</th><th className="num">{L.value}</th><th className="num">{L.delta}</th><th /></tr></thead>
        <tbody>{shown.map(i => {
          const p = parsed[i.measurementId]; const d = deltas[i.measurementId]; const st = status(i)
          const pv = prev[i.measurementId] ?? (!isOld && i.last ? { value: i.last.value, local: i.last.local } : undefined)
          return <tr key={i.measurementId} className={odd.has(i.measurementId) ? 'ms-odd' : ''}>
            <td><b className="mono">{i.pointCode}</b>{i.pointName !== i.pointCode && <div className="muted">{i.pointName}</div>}</td>
            <td>{lbl(i.role)} <span className="muted">({i.unit})</span></td>
            <td className="num mono">{pv ? <>{fmt(pv.value, i.unit)}<div className="muted">{pv.local.replace('T', ' ')}</div></> : '—'}</td>
            <td className="num"><input ref={el => { inputs.current[i.measurementId] = el }} className={'num ms-in' + (p === 'bad' || p === 'ambiguous' ? ' invalid' : '')} inputMode="decimal"
              value={cell(i)} onChange={e => setVals({ ...vals, [i.measurementId]: e.target.value })} onPaste={e => onPaste(i, e)} onKeyDown={e => keyNav(i, e)}
              aria-label={`${i.pointCode} ${lbl(i.role)}`} title={p === 'bad' ? L.bad : p === 'ambiguous' ? L.ambiguous : undefined} /></td>
            <td className={'num mono' + (d === undefined ? '' : d > 0 ? ' ms-up' : d < 0 ? ' ms-down' : '')}>
              {d === undefined ? '' : `${d > 0 ? '+' : ''}${fmt(d, i.unit)}`}{odd.has(i.measurementId) && <span title={L.odd}> ⚠</span>}</td>
            <td>{st && <span className={'tag ' + (st === 'NEW' ? 'ok' : st === 'CHANGE' ? 'warn' : '')}>{L.st[st]}</span>}</td>
          </tr>
        })}</tbody></table></div>
      <div className="ms-foot">
        <span className="muted">{L.filled(typed.length, items.length)}</span>
        {odd.size > 0 && <span className="err-text small">⚠ {L.oddCount(odd.size)}</span>}
        <span className="grow" />
        {Object.keys(vals).length > 0 && <button type="button" onClick={() => setVals({})}>{L.clear}</button>}
        <button type="button" className="primary" disabled={busy || typed.length === 0} onClick={() => void doCheck()}>✓ {L.check}</button>
      </div>
    </>}

    {check && <Modal title={`${L.sumTitle} · ${when.replace('T', ' ')}`} onClose={() => setCheck(null)} footer={<div className="actions">
      <button type="button" onClick={() => setCheck(null)}>{L.cancel}</button>
      <button type="button" className="primary" disabled={busy || (check.changed > 0 && !reason.trim()) || check.added + check.changed === 0} onClick={() => void doSave()}>{L.save}</button></div>}>
      <div className="tl-kpis">
        <div className="tl-kpi ok"><span>{L.sumAdd}</span><b>{check.added}</b></div>
        <div className={'tl-kpi ' + (check.changed ? 'warn' : '')}><span>{L.sumChange}</span><b>{check.changed}</b></div>
        <div className="tl-kpi"><span>{L.sumSame}</span><b>{check.unchanged}</b></div>
      </div>
      {oddIn > 0 && <div className="alert warn small">⚠ {L.oddCount(oddIn)}</div>}
      {check.changed > 0 && <>
        <table className="grid small"><tbody>{check.rows!.filter(r => r.status === 'CHANGE').map(r => { const it = items.find(i => i.measurementId === r.measurementId)!; return <tr key={r.measurementId}>
          <td className="mono">{it.pointCode}</td><td>{lbl(it.role)}</td><td className="num mono">{r.old == null ? '—' : fmt(r.old, it.unit)} → <b>{fmt(r.value, it.unit)}</b> {it.unit}</td></tr> })}</tbody></table>
        <label className="field">{L.reason}<textarea rows={2} value={reason} onChange={e => setReason(e.target.value)} autoFocus /></label>
      </>}
    </Modal>}
    {adding && project && <AddPoints project={project} L={L} lang={lang} lbl={lbl} existing={new Set(items.map(i => i.pointCode.toLowerCase()))}
      onClose={() => setAdding(false)} onDone={n => { setAdding(false); setOk(L.created(n)); void load(true) }} />}
  </section>
}

function AddPoints({ project, L, lang, lbl, existing, onClose, onDone }: { project: string; L: typeof T.vi; lang: string; lbl: (r: string) => string; existing: Set<string>
  onClose: () => void; onDone: (n: number) => void }) {
  const [codes, setCodes] = useState('')
  const [name, setName] = useState('')
  const [type, setType] = useState('SURVEY_MARK')
  const [roles, setRoles] = useState<string[]>(TYPES.SURVEY_MARK.roles)
  const [err, setErr] = useState<string[]>([])
  const [busy, setBusy] = useState(false)
  const list = [...new Set(codes.split(/[\r\n\t;,]+/).map(s => s.trim()).filter(Boolean))]
  const dup = list.filter(c => existing.has(c.toLowerCase()))
  const go = async () => {
    if (!list.length) { setErr([L.needCode]); return }
    if (!roles.length) { setErr([L.needRole]); return }
    setBusy(true); const bad: string[] = []; let n = 0
    for (const c of list.filter(x => !existing.has(x.toLowerCase()))) {
      try { await api.createManualPoint(project, { code: c, name: list.length === 1 && name.trim() ? name.trim() : null, pointType: type, roles: roles.map(r => ({ role: r })) }); n++ }
      catch (e) { bad.push(`${c}: ${(e as Error).message}`) }
    }
    setBusy(false)
    if (bad.length) { setErr(bad); if (n) onDone(n) } else onDone(n)
  }
  const k = lang === 'en' ? 'en' : 'vi'
  return <Modal title={L.addTitle} onClose={onClose} wide footer={<div className="actions"><button type="button" onClick={onClose}>{L.cancel}</button>
    <button type="button" className="primary" disabled={busy || list.length - dup.length === 0 || roles.length === 0} onClick={() => void go()}>{L.create(list.length - dup.length)}</button></div>}>
    <div className="ms-types">{Object.entries(TYPES).map(([id, t]) => <button key={id} type="button" className={'tm-card' + (id === type ? ' on' : '')}
      onClick={() => { setType(id); if (t.roles.length) setRoles(t.roles) }}><span className="ms-ico">{t.icon}</span>{t[k]}</button>)}</div>
    <label className="field">{L.codes}<textarea rows={4} value={codes} onChange={e => setCodes(e.target.value)} placeholder={'M1\nM2\nM3'} autoFocus /></label>
    <p className="muted small">{L.codesHint}{list.length > 0 && ` → ${list.length}`}</p>
    {dup.length > 0 && <p className="err-text small">{dup.map(L.exists).join(' · ')}</p>}
    {list.length === 1 && <label className="field">{L.name}<input value={name} onChange={e => setName(e.target.value)} /></label>}
    <fieldset><legend>{L.roles}</legend><div className="ms-roles">{Object.keys(ROLES).map(r => <label key={r} className={'chip' + (roles.includes(r) ? ' on' : '')}>
      <input type="checkbox" checked={roles.includes(r)} onChange={e => setRoles(e.target.checked ? [...roles, r] : roles.filter(x => x !== r))} /> {lbl(r)} ({ROLES[r].unit})</label>)}</div></fieldset>
    {err.length > 0 && <div className="alert err small">{err.map(x => <div key={x}>{x}</div>)}</div>}
  </Modal>
}
