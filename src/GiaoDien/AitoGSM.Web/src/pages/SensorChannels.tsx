import { useCallback, useEffect, useMemo, useState } from 'react'
import { api, type InstallBody, type PlanBody, type PreviewRow, type SetupChange, type SetupDatalogger, type SetupLibraryData } from '../api'
import { askConfirm, notify } from '../actions'
import type { SortState } from '../bang'
import { Icon } from '../icons'
import { anBot, coHeSoDaNhap, docSo, gioNgan, kenhChoDuyet, khoaKenh, locKenh, maGoiY, maTrung, nhanKenh, sapKenh, thieuDeGui, tinHieuGanNhat, trangThaiKenh, TRANG_THAI_KENH,
  type TrangThaiKenh } from '../kenh'
import { msg, tx, type MsgRef } from '../lang/tx'
import { clearNav, readNav, useSharedProject } from '../nav'
import { soDo } from '../so'
import { ErrorBox, SortTh } from '../ui'
import { fieldsOf, loadPlanState, methodsFor, modelOf, newSensor, OTHER, planBodyOf, PREFIX, sensorBody, typesFor, typesForLogger, type PlanState, type WLogger, type WSensor } from './ProjectSetup'

/**
 * GD-v3 5.2 – Cài đặt › Cảm biến & kênh (hồ sơ giao diện v3, trang 48–50): chọn datalogger → bảng kênh K1…Kn (tín hiệu thô gần nhất, cảm biến, trạng thái)
 * → «Gán» kênh có số liệu → ngăn phải «Gán cảm biến cho kênh Kn» → «Lưu và gửi duyệt» (luồng setup_change sẵn có: POST /project-plan/submit) → kênh «Chờ duyệt».
 * Công thức, hệ số, tính thử dùng chung thư viện + máy chủ (không viết lại công thức).
 */
const ROUTE = 'cai-dat/cam-bien'
const ST: Record<TrangThaiKenh, [string, MsgRef]> = {
  CHO_GAN: ['info', msg('Chờ gán')], TRONG: ['', msg('Trống')], CHO_DUYET: ['warn', msg('Chờ duyệt')], DANG_DUNG: ['ok', msg('Đang dùng')],
}
const CH_KIND: Record<string, MsgRef> = { AI: msg('kênh analog 4–20 mA'), VW: msg('kênh dây rung') }
const MISS: Record<string, MsgRef> = { CODE: msg('mã cảm biến'), R0: msg('R₀') }
interface Pending { change: SetupChange; plan: PlanBody | null; keys: Set<string> }

export function SensorChannels() {
  const [nav] = useState(() => readNav(ROUTE))
  const [project] = useSharedProject(nav?.p)
  const [gan] = useState(() => nav?.gan?.split('|') ?? null) // «Gán ngay» từ Kết nối thiết bị: <datalogger>|<kênh>
  useEffect(() => { if (nav) clearNav(ROUTE) }, [nav])
  const [lib, setLib] = useState<SetupLibraryData | null>(null)
  const [st, setSt] = useState<PlanState | null>(null)
  const [pend, setPend] = useState<Pending | null>(null)
  const [logId, setLogId] = useState(gan?.[0] ?? '')
  const [sort, setSort] = useState<SortState>(null)
  const [filter, setFilter] = useState<TrangThaiKenh | ''>('')
  const [all, setAll] = useState(false)
  const [edit, setEdit] = useState<string | null>(gan?.[1] ?? null)
  const [error, setError] = useState<unknown>(null)

  useEffect(() => { api.setupLibrary().then(setLib, setError) }, [])
  const load = useCallback(async () => {
    if (!project || !lib) return
    try {
      const ms = await api.collectorMachines(project).catch(() => [])
      const [s, changes] = await Promise.all([loadPlanState(project, lib, ms), api.setupChanges(project).catch(() => [] as SetupChange[])])
      const pc = changes.find(c => c.status === 'PENDING')
      const plan = pc ? await api.setupChangePlan(pc.changeId).catch(() => null) : null
      setSt(s); setPend(pc ? { change: pc, plan, keys: kenhChoDuyet(plan, s.setup) } : null); setError(null)
    } catch (e) { setError(e) }
  }, [project, lib])
  useEffect(() => { setSt(null); void load() }, [load])

  const logger: SetupDatalogger | undefined = st ? st.setup.find(d => d.dataloggerId === logId)
    ?? st.setup.find(d => d.channels.some(c => c.raw.some(r => r.value != null) && !c.pointId)) ?? st.setup[0] : undefined
  const rows = useMemo(() => !logger ? [] : logger.channels.filter(c => !c.legacy).map(c => {
    const pending = pend?.keys.has(khoaKenh(logger.dataloggerId, c.code)) ?? false
    const sensor = logger.sensors.find(s => s.pointId === c.pointId)?.name
      ?? (pending ? pend?.plan?.dataloggers.find(d => d.dataloggerId === logger.dataloggerId)?.sensors.find(s => s.signals.some(g => g.channel === c.code))?.name : undefined)
    return { code: c.code, ch: c, sensor: sensor ?? null, trangThai: trangThaiKenh(c, pending) }
  }), [logger, pend])
  const view = sapKenh(locKenh(rows, filter), sort)
  const folded = all || filter || sort ? { shown: view, hidden: null } : anBot(view)
  const withData = rows.filter(r => r.ch.raw.some(x => x.value != null)).length
  const tz = st?.p.timezone ?? 'Asia/Ho_Chi_Minh'
  const editRow = edit ? rows.find(r => r.code === edit && r.trangThai === 'CHO_GAN') : undefined
  const wl = logger && st?.loggers.find(x => x.dataloggerId === logger.dataloggerId)

  if (!project) return <section className="card"><p className="muted">{tx('Chọn dự án ở ô «Dự án» trên thanh trái.')}</p></section>
  if (!st || !lib) return <section className="card"><ErrorBox error={error} /><p className="muted">…</p></section>
  const gwName = (d: SetupDatalogger) => {
    const id = d.connection?.gatewayId
    const g = id ? st.gwRows.find(x => x.gatewayId === id) : undefined
    return g ? tx('qua {a}', { a: g.model }) : d.connection ? tx('qua máy thu thập') : tx('chưa nối')
  }
  const kind = logger?.channels.find(c => c.kind)?.kind ?? ''
  return <div className="sc">
    <ErrorBox error={error} />
    {pend && <div className="alert warn" role="status">{tx('Đang có bản thiết lập chờ duyệt: {a} · gửi bởi {b}. Duyệt ở Cài đặt › Dự án.', { a: pend.change.summary, b: pend.change.createdByName ?? '—' })}</div>}
    {st.setup.length === 0 ? <section className="card"><p className="muted">{tx('Dự án chưa có datalogger – thêm ở Cài đặt › Dự án hoặc Kết nối thiết bị.')}</p></section> : <div className="sc-grid">
      <section className="sc-main">
        <div className="sc-pick">
          <label className="sc-lbl" htmlFor="sc-logger">{tx('Datalogger')}</label>
          <select id="sc-logger" value={logger?.dataloggerId ?? ''} onChange={e => { setLogId(e.target.value); setEdit(null); setFilter(''); setAll(false) }}>
            {st.setup.map(d => <option key={d.dataloggerId} value={d.dataloggerId}>{`${d.manufacturer} ${d.model} · ${d.serial} · ${gwName(d)}`}</option>)}
          </select>
          {logger && <span className="muted">{tx('{a} {b} · {c} có số liệu', { a: rows.length, b: CH_KIND[kind] ? tx(CH_KIND[kind]) : tx('kênh'), c: withData })}</span>}
        </div>
        <div className="card sc-table"><table className="grid">
          <thead><tr>
            <SortTh k="kenh" s={sort} onSort={setSort}>{tx('Kênh')}</SortTh>
            <th>{tx('Tín hiệu')}</th><th>{tx('Cảm biến')}</th>
            <th><select className="sc-filter" value={filter} onChange={e => setFilter(e.target.value as TrangThaiKenh | '')} aria-label={tx('Lọc theo trạng thái')} title={tx('Lọc theo trạng thái')}>
              <option value="">{tx('Trạng thái')}</option>{TRANG_THAI_KENH.map(k => <option key={k} value={k}>{tx(ST[k][1])}</option>)}</select></th>
            <th>{tx('Lệnh')}</th>
          </tr></thead>
          <tbody>{folded.shown.map(r => { const sig = tinHieuGanNhat(r.ch); const [cls, lbl] = ST[r.trangThai]
            return <tr key={r.code} className={edit === r.code ? 'on' : ''}>
              <td><b>{nhanKenh(r.code)}</b></td>
              <td>{sig ? <><span className="mono">{soDo(sig.main.value, sig.main.unit)} {sig.main.unit ?? ''}</span>{sig.temp && <span className="muted"> · {soDo(sig.temp.value, sig.temp.unit)} {sig.temp.unit ?? ''}</span>}
                <div className="muted small">{gioNgan(sig.main.at, tz)}</div></> : <span className="muted">{tx('Không tín hiệu')}</span>}</td>
              <td>{r.sensor ?? '—'}</td>
              <td>{cls ? <span className={'tag ' + cls}>{tx(lbl)}</span> : <span className="muted">{tx(lbl)}</span>}</td>
              <td>{r.trangThai === 'CHO_GAN' && <button type="button" className="small primary" onClick={() => setEdit(r.code)}><Icon name="Link2" size={14} />{tx('Gán')}</button>}</td>
            </tr> })}
            {folded.shown.length === 0 && <tr><td colSpan={5} className="muted">{tx('Không có kênh ở trạng thái này.')}</td></tr>}</tbody>
        </table></div>
        {folded.hidden && <p className="muted small sc-fold">{tx('{a} – {b}: trống, ẩn bớt.', { a: nhanKenh(folded.hidden.from), b: nhanKenh(folded.hidden.to) })}{' '}
          <button type="button" className="link" onClick={() => setAll(true)}>{tx('Hiện tất cả')}</button></p>}
      </section>
      {editRow && logger && wl && <AssignPanel key={logger.dataloggerId + editRow.code} lib={lib} st={st} project={project} logger={logger} wl={wl} code={editRow.code}
        channelId={editRow.ch.channelId} pend={pend} onCancel={() => setEdit(null)} onDone={async () => { setEdit(null); await load() }} />}
    </div>}
  </div>
}

/** Ngăn phải «Gán cảm biến cho kênh Kn». */
function AssignPanel({ lib, st, project, logger, wl, code, channelId, pend, onCancel, onDone }: { lib: SetupLibraryData; st: PlanState; project: string; logger: SetupDatalogger
  wl: WLogger; code: string; channelId: string; pend: Pending | null; onCancel: () => void; onDone: () => Promise<void> }) {
  const names = useMemo(() => st.loggers.flatMap(l => l.sensors.map(s => s.name)), [st])
  const types = useMemo(() => typesForLogger(lib, wl).filter(t => t.signals.length === 1), [lib, wl])
  const combos = (type: string) => [
    ...lib.brands.flatMap(b => b.models.filter(m => typesFor(lib, b.code, m.code, types).some(t => t.code === type)).map(m => ({ brand: b.code, model: m.code, label: `${b.nameVi} · ${m.nameVi}` }))),
    { brand: OTHER, model: '', label: tx('Khác (công thức chung)') },
  ]
  const make = (type: string, brand?: string, model?: string, keep?: Partial<WSensor>): WSensor | null => {
    const c = brand !== undefined ? { brand, model: model ?? '' } : combos(type)[0]
    const s = newSensor(lib, wl, c.brand, c.model, type, keep?.name ?? maGoiY(PREFIX[type] ?? '', names), [code])
    return s && keep ? { ...s, name: keep.name ?? s.name, serial: keep.serial ?? s.serial, elev: keep.elev ?? s.elev } : s
  }
  const [s, setS] = useState<WSensor | null>(() => make(types.find(t => t.code === 'VW_PIEZOMETER')?.code ?? types[0]?.code ?? ''))
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [prev, setPrev] = useState<PreviewRow | null>(null)
  const t = s ? lib.sensorTypes.find(x => x.code === s.type) : undefined
  const q = t && s ? t.quantities.find(x => x.code === s.quantity) ?? t.quantities[0] : undefined
  const methods = t && s ? (() => { const ms = methodsFor(lib, s.brand, s.model, t); return ms.length ? ms : t.methods })() : []
  const m = t && s ? t.methods.find(x => x.code === s.method) ?? methods[0] : undefined
  const fields = t && q && m ? fieldsOf(t, q.code, m) : []
  const hField = fields.some(f => f.name === 'H') // «Cao độ đầu đo» = hệ số H của đại lượng mực nước (dùng tính cột nước)
  const g = s?.sigs[0]
  const miss = s && g && m ? thieuDeGui({ name: s.name, fields, coef: g.coef, requiresZero: m.requiresZero, r0: g.r0 }) : ['CODE']
  const dup = !!s && maTrung(s.name, names)
  const setSig = (x: Partial<WSensor['sigs'][number]>) => s && setS({ ...s, sigs: s.sigs.map((y, i) => i === 0 ? { ...y, ...x } : y) })
  /** Đổi loại / hãng / công thức → hệ số đã nhập bị xóa: hỏi lại nếu đã nhập. */
  const change = async (next: WSensor | null) => {
    if (!next || !s || !g) return
    if (coHeSoDaNhap(g.coef, g.r0, g.t0) && !await askConfirm(tx('Đổi công thức sẽ xóa các hệ số đã nhập. Tiếp tục?'), { okLabel: tx('Đổi công thức'), danger: true })) return
    setS(next)
  }

  // Tính thử với số đọc mới nhất của kênh – máy chủ tính bằng đúng công thức của thư viện, chạy ngay khi đủ hệ số
  const body: InstallBody | null = s && g && m && miss.length === 0 ? {
    name: s.name.trim(), sensorType: s.type, quantity: s.quantity, unit: s.unit, method: s.method, serial: s.serial.trim(), rangeMin: docSo(s.lo), rangeMax: docSo(s.hi),
    lat: null, lon: null, elevation: hField ? null : docSo(s.elev),
    signals: [{ code: g.code, channelId, coefficients: Object.fromEntries(fields.filter(f => (g.coef[f.name] ?? '').trim()).map(f => [f.name, docSo(g.coef[f.name]) ?? NaN]).filter(([, v]) => Number.isFinite(v as number))),
      zeroR0: m.requiresZero ? docSo(g.r0) : null, zeroT0: m.requiresZero ? docSo(g.t0) : null }],
  } : null
  const bodyKey = body ? JSON.stringify(body) : ''
  useEffect(() => {
    if (!bodyKey) { setPrev(null); return }
    let alive = true
    const h = window.setTimeout(() => { api.previewSensor(project, JSON.parse(bodyKey) as InstallBody).then(r => { if (alive) setPrev(r[0] ?? null) }, () => { if (alive) setPrev(null) }) }, 400)
    return () => { alive = false; window.clearTimeout(h) }
  }, [bodyKey, project])

  const submit = async () => {
    if (!s || miss.length > 0 || dup) return
    setBusy(true); setError(null)
    try {
      if (pend) {
        // Dự án chỉ có MỘT bản chờ duyệt: gộp kênh này vào bản đang chờ rồi gửi lại (hỏi trước)
        if (!pend.plan) throw new Error(tx('Dự án đang có bản thiết lập chờ duyệt – duyệt hoặc hủy ở Cài đặt › Dự án trước.'))
        if (!await askConfirm(tx('Dự án đang có bản chờ duyệt ({a}, gửi bởi {b}). Gộp kênh {c} vào bản đó và gửi lại?', { a: pend.change.summary, b: pend.change.createdByName ?? '—', c: nhanKenh(code) }),
          { okLabel: tx('Gộp và gửi lại') })) return
        const merged: PlanBody = { ...pend.plan, dataloggers: pend.plan.dataloggers.map(d => d.dataloggerId === logger.dataloggerId ? { ...d, sensors: [...d.sensors, sensorBody(lib, s)] } : d) }
        if (!merged.dataloggers.some(d => d.dataloggerId === logger.dataloggerId)) throw new Error(tx('Bản chờ duyệt không có datalogger này – duyệt hoặc hủy ở Cài đặt › Dự án trước.'))
        await api.withdrawSetupChange(pend.change.changeId)
        await api.submitPlan(merged)
      } else {
        const loggers = st.loggers.map(l => l.dataloggerId === logger.dataloggerId ? { ...l, sensors: [...l.sensors, s] } : l)
        await api.submitPlan(planBodyOf(lib, st.p, st.tr, st.gws, loggers))
      }
      notify(tx('Đã gửi duyệt – kênh {a} chuyển «Chờ duyệt».', { a: nhanKenh(code) }))
      await onDone()
    } catch (e) { setError(e) } finally { setBusy(false) }
  }

  if (!s || !t || !q || !m || !g) return <aside className="card sc-panel"><h3>{tx('Gán cảm biến cho kênh {a}', { a: nhanKenh(code) })}</h3>
    <p className="muted">{tx('Datalogger này chưa có loại cảm biến phù hợp trong thư viện.')}</p><div className="actions"><button type="button" onClick={onCancel}>{tx('Hủy')}</button></div></aside>
  const md = modelOf(lib, s.brand, s.model)
  const unitOf = (u: string) => u.replace('{u}', s.unit).split(' – ')[0].replace(/\s*\(.*\)\s*$/, '')
  const coefFields = fields.filter(f => f.name !== 'H')
  const why = [...miss.map(k => MISS[k] ? tx(MISS[k]) : k), ...(dup ? [tx('mã trùng')] : [])]
  return <aside className="card sc-panel" aria-label={tx('Gán cảm biến cho kênh {a}', { a: nhanKenh(code) })}>
    <h3>{tx('Gán cảm biến cho kênh {a}', { a: nhanKenh(code) })}</h3>
    <label>{tx('Loại cảm biến')}<select value={s.type} onChange={e => void change(make(e.target.value, undefined, undefined, s))}>
      {types.map(x => <option key={x.code} value={x.code}>{x.nameVi}</option>)}</select></label>
    <label>{tx('Mã cảm biến')}<input value={s.name} maxLength={40} onChange={e => setS({ ...s, name: e.target.value })} aria-invalid={dup || !s.name.trim() || undefined} />
      {dup && <small className="err-text">{tx('Mã {a} đã có trong dự án.', { a: s.name.trim() })}</small>}</label>
    <label>{tx('Hãng · Model')}<select value={`${s.brand}|${s.model}`} onChange={e => { const [b, mo] = e.target.value.split('|'); void change(make(s.type, b, mo, s)) }}>
      {combos(s.type).map(c => <option key={c.brand + c.model} value={`${c.brand}|${c.model}`}>{c.label}</option>)}</select></label>
    <label>{tx('Công thức (theo phiếu hiệu chuẩn)')}<select value={m.code} onChange={e => void change({ ...s, method: e.target.value, sigs: s.sigs.map(y => ({ ...y, coef: {}, r0: '', t0: '' })) })}>
      {methods.map(x => <option key={x.code} value={x.code}>{x.name}: {x.formula}</option>)}</select></label>
    <label>{tx('Đơn vị')}<select value={s.unit} onChange={e => setS({ ...s, unit: e.target.value })}>{q.units.map(u => <option key={u}>{u}</option>)}</select></label>
    {md?.noteVi && <p className="hint small">{md.noteVi}</p>}
    <div className="sc-coef">
      {coefFields.map(f => f.name === 'PU_KPA'
        ? <label key={f.name}>{tx('Đơn vị áp lực theo phiếu')}<select value={g.coef.PU_KPA ?? ''} onChange={e => setSig({ coef: { ...g.coef, PU_KPA: e.target.value } })}>
          <option value="">{tx('Chọn…')}</option>{lib.pressureUnits.map(u => <option key={u.unit} value={String(u.kpa)}>{u.unit}</option>)}</select></label>
        : <label key={f.name}>{f.name} ({unitOf(f.unit)}){f.required && <span className="req">*</span>}
          <input className="num" inputMode="decimal" value={g.coef[f.name] ?? ''} onChange={e => setSig({ coef: { ...g.coef, [f.name]: e.target.value } })} />
          {f.name === 'G' && s.brand === 'GEOKON' && <small className="muted">{tx('Theo phiếu Geokon, G thường mang dấu âm.')}</small>}</label>)}
      {m.requiresZero && <>
        <label>{tx('R₀ (digit)')}<span className="req">*</span><input className="num" inputMode="decimal" value={g.r0} onChange={e => setSig({ r0: e.target.value })} /></label>
        <label>{tx('T₀ (°C)')}<input className="num" inputMode="decimal" value={g.t0} onChange={e => setSig({ t0: e.target.value })} /></label></>}
    </div>
    <div className="sc-coef">
      <label>{tx('Số seri')}<input value={s.serial} maxLength={64} onChange={e => setS({ ...s, serial: e.target.value })} /></label>
      <label title={tx('Dùng tính cột nước')}>{tx('Cao độ đầu đo (m)')}<input className="num" inputMode="decimal" value={hField ? g.coef.H ?? '' : s.elev}
        onChange={e => hField ? setSig({ coef: { ...g.coef, H: e.target.value } }) : setS({ ...s, elev: e.target.value })} /></label>
      <label title={tx('Ngoài dải → gắn «nghi vấn»')}>{tx('Dải đo ({a})', { a: s.unit })}<input className="num" inputMode="decimal" value={s.hi} onChange={e => setS({ ...s, hi: e.target.value })} /></label>
    </div>
    <div className="sc-try" aria-live="polite">
      {prev && prev.value != null ? <><b>{tx('Tính thử')}</b> {tx('với số đọc mới nhất của {a}:', { a: nhanKenh(code) })}{' '}
        <b className="mono">{soDo(prev.value, prev.unit)} {prev.unit}</b>
        {prev.raw != null && <span className="muted"> ← {soDo(prev.raw, prev.rawUnit)} {prev.rawUnit ?? ''}{prev.temperature != null ? ` · ${soDo(prev.temperature, '°C')} °C` : ''}</span>}
        {prev.inRange === false && <div className="err-text small">{tx('Ngoài dải đo – số liệu sẽ bị gắn «nghi vấn».')}</div>}</>
        : prev ? <><b>{tx('Tính thử')}</b>: <span className="muted">{prev.reason ?? '—'}</span></>
        : <><b>{tx('Tính thử')}</b> {tx('với số đọc mới nhất của {a} – hiện kết quả ngay khi nhập đủ hệ số. Dải đo dùng để gắn «nghi vấn» cho số ngoài dải.', { a: nhanKenh(code) })}</>}
    </div>
    <ErrorBox error={error} />
    <div className="actions">
      <button type="button" onClick={onCancel}>{tx('Hủy')}</button>
      <button type="button" className="primary" disabled={busy || why.length > 0} title={why.length ? tx('Còn thiếu: {a}', { a: why.join(', ') }) : undefined} onClick={() => void submit()}>
        <Icon name="Send" />{busy ? tx('Đang gửi…') : tx('Lưu và gửi duyệt')}</button>
    </div>
    {why.length > 0 && <p className="muted small">{tx('Còn thiếu: {a}', { a: why.join(', ') })}</p>}
  </aside>
}
