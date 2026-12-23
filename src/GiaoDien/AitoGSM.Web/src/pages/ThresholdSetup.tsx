import { useCallback, useEffect, useState } from 'react'
import { api, type AlarmItem, type AlarmRule, type EscalationPolicy, type MeasurementDef, type ThresholdLevelDef } from '../api'
import { readNav } from '../nav'
import { ErrorBox, Ico, Modal } from '../ui'
import { Icon } from '../icons'
import { askConfirm, askText, notify } from '../actions'
import { chuoiSoSanh, dieuKienGui, ghepHan, moPhongHoSo, tachHan, type Diem, type LoaiNguong } from '../nguong'
import { tenKenh, tenMuc } from '../canhbao'
import { ds } from '../damsafe'
import { msg, tx, type MsgRef, txOr } from '../lang/tx'
import { soDo } from '../so'
import { taiToanBo } from '../dulieu'
import { LevelTag, LV_CLS, useProject } from './Alarms'

// ------------------------------------------------------------------ Cài ngưỡng (hồ sơ giao diện v3 – 4.2): soạn ngay trên trang; Lưu nháp · Gửi phê duyệt · người duyệt khác người lập
interface LvRow { on: boolean; code: 'YELLOW' | 'ORANGE' | 'RED'; label: MsgRef; over: string; clear: string; n: string; immediate: boolean; ackN: string; ackU: 'h' | 'm' }
interface Form { kind: LoaiNguong; dir: 'up' | 'down'; levels: LvRow[]; curve: { level: string; value: string }[]; resMid: string; source: string; from: string
  esc: { recipients: string; channels: string[] }[]; repeatHours: string; repeatMax: string }
const LV_DEF: [LvRow['code'], MsgRef][] = [['YELLOW', msg('Vàng')], ['ORANGE', msg('Cam')], ['RED', msg('Đỏ')]]
const CHANNELS = ['TELEGRAM', 'EMAIL', 'CALL', 'SMS', 'IN_APP']
const TIER_TITLE: MsgRef[] = [msg('Bậc 1 · ngay khi mở'), msg('Bậc 2 · quá hạn'), msg('Bậc 3 · quá hạn + 1 giờ')]
const STATUS_TAG: Record<string, MsgRef> = { DRAFT: msg('Bản nháp'), PENDING: msg('Chờ duyệt'), ACTIVE: msg('Hiệu lực') }
const toN = (s: string) => s.trim() === '' ? null : Number(s.replace(',', '.'))
const localInput = (d: Date) => new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 16)

/** Bộ ngưỡng (đang hiệu lực / bản nháp) → biểu mẫu; chưa có → 3 cấp bật, trống số (hệ thống không có số ngưỡng mặc định). */
function toForm(rule: AlarmRule | undefined, damReservoir: string): Form {
  const first = rule?.levels[0]
  const dir: 'up' | 'down' = rule && rule.levels.some(l => l.conditions.some(c => c.comparator.startsWith('<'))) && !rule.levels.some(l => l.conditions.some(c => c.comparator.startsWith('>'))) ? 'down' : 'up'
  const levels = LV_DEF.map(([code, label]): LvRow => {
    const l = rule?.levels.find(x => x.code === code)
    const c = l?.conditions.find(x => dir === 'up' ? x.comparator.startsWith('>') : x.comparator.startsWith('<'))
    const h = tachHan(l?.ackMinutes ?? null)
    return { on: !rule || !!l, code, label, over: c ? String(c.limit) : '', clear: l?.clear ? String(l.clear.limit) : '', n: l ? String(l.consecutiveValidCount) : code === 'RED' ? '1' : '2',
      immediate: l ? l.immediate : code === 'RED', ackN: h.n, ackU: h.unit }
  })
  const esc = rule?.escalation
  return {
    kind: first?.kind === 'RATE' ? 'RATE' : first?.kind === 'RESERVOIR' ? 'RESERVOIR' : 'ABSOLUTE', dir, levels,
    curve: (first?.reservoirCurve ?? []).map(p => ({ level: String(p.level), value: String(p.value) })).concat(first?.reservoirCurve?.length ? [] : [{ level: '', value: '' }, { level: '', value: '' }]),
    resMid: first?.reservoirMeasurementId ?? damReservoir, source: rule?.sourceDocument ?? '', from: localInput(new Date(Date.now() + 60000)),
    esc: [1, 2, 3].map(t => { const x = esc?.tiers.find(y => y.tier === t); return { recipients: x?.recipients ?? '', channels: x?.channels ?? ['IN_APP'] } }),
    repeatHours: String(esc?.repeatHours ?? 24), repeatMax: String(esc?.repeatMax ?? 7),
  }
}

export function ThresholdSetup() {
  const { project, error: pe } = useProject()
  const [meas, setMeas] = useState<MeasurementDef[]>([])
  const [rules, setRules] = useState<AlarmRule[]>([])
  const [openAlarms, setOpenAlarms] = useState<AlarmItem[]>([])
  const [damReservoir, setDamReservoir] = useState('')
  const [mid, setMid] = useState<string>(() => readNav('canh-bao/cai-nguong')?.m ?? '')
  const [form, setForm] = useState<Form | null>(null)
  const [base, setBase] = useState('')
  const [revoke, setRevoke] = useState<AlarmRule | null>(null)
  const [error, setError] = useState<unknown>(null)
  const [busy, setBusy] = useState(false)
  const [pickMore, setPickMore] = useState(false)
  const [more, setMore] = useState<string[]>([])
  const load = useCallback(async () => {
    if (!project) return
    try {
      const [m, r, al] = await Promise.all([api.measurements(project), api.alarmRules(project), api.alarms(project, '', false)])
      setMeas(m); setRules(r); setOpenAlarms(al.filter(x => !x.closedAt)); setError(null)
      setMid(x => m.some(y => y.measurementId === x) ? x : m[0]?.measurementId ?? '')
    } catch (e) { setError(e) }
    ds.dams(project).then(d => setDamReservoir(d.flatMap(x => x.sensors).find(s => s.role === 'RESERVOIR_UP')?.measurementId ?? ''), () => setDamReservoir(''))
  }, [project])
  useEffect(() => { void load() }, [load])
  const m = meas.find(x => x.measurementId === mid)
  const mine = rules.filter(r => r.measurementId === mid).sort((a, b) => b.revision - a.revision)
  const active = mine.find(r => r.status === 'ACTIVE')
  const waiting = mine.find(r => r.status === 'DRAFT' || r.status === 'PENDING')
  const src = waiting ?? active
  // nạp biểu mẫu khi đổi cảm biến / sau khi lưu
  useEffect(() => { if (!m) { setForm(null); return } const f = toForm(src, damReservoir); setForm(f); setBase(JSON.stringify(f)); setMore([]); setPickMore(false) }, [mid, src?.ruleId, damReservoir]) // eslint-disable-line react-hooks/exhaustive-deps
  const dirty = form != null && JSON.stringify(form) !== base
  const pickSensor = async (id: string) => {
    if (id === mid) return
    if (dirty && !await askConfirm(tx('Có thay đổi chưa lưu ở cảm biến {a}. Bỏ thay đổi và chuyển cảm biến?', { a: m?.code ?? '' }), { okLabel: tx('Bỏ thay đổi') })) return
    setMid(id)
  }
  const act = async (f: () => Promise<void>, ok: string) => { try { await f(); notify(ok); await load() } catch (e) { setError(e) } }
  const maxRev = mine[0]?.revision ?? 0
  // «Bản nháp · phiên bản n»: đang soạn (chưa lưu) → phiên bản kế tiếp; không đổi gì → trạng thái của bản đang hiện
  const badge = !src || dirty ? tx('Bản nháp · phiên bản {a}', { a: maxRev + 1 })
    : tx('{a} · phiên bản {b}', { a: txOr(STATUS_TAG[src.status], src.status), b: src.revision })
  const pending = rules.filter(r => r.status === 'DRAFT' || r.status === 'PENDING')
  return (
    <>
      <ErrorBox error={pe ?? error} />
      {meas.length === 0 ? <section className="card"><p className="muted">{tx('Dự án chưa có cảm biến.')}</p></section> : <div className="th-layout">
        <div className="th-main">
          <div className="toolbar th-bar">
            <label className="inline">{tx('Cảm biến')} <select value={mid} onChange={e => void pickSensor(e.target.value)}>
              {meas.map(x => <option key={x.measurementId} value={x.measurementId}>{x.code} ({x.canonicalUnit})</option>)}</select></label>
            {form && <label className="inline">{tx('Loại ngưỡng')} <select value={form.kind} onChange={e => setForm({ ...form, kind: e.target.value as LoaiNguong })}>
              <option value="ABSOLUTE">{tx('Giá trị tuyệt đối')}</option><option value="RATE">{tx('Tốc độ thay đổi')}</option><option value="RESERVOIR">{tx('Theo mực nước hồ')}</option></select></label>}
            {form && <label className="inline">{tx('Chiều')} <select value={form.dir} onChange={e => setForm({ ...form, dir: e.target.value as 'up' | 'down' })}>
              <option value="up">{tx('Vượt khi lớn hơn')}</option><option value="down">{tx('Vượt khi nhỏ hơn')}</option></select></label>}
            <span className="grow" />
            {form && <span className="tag th-badge">{badge}</span>}
          </div>
          {form && m && <ThresholdForm m={m} form={form} setForm={setForm} meas={meas} />}
          {form && m && <>
            <div className="form-grid th-basis">
              <label className="span2">{tx('Căn cứ (bắt buộc)')}<input required maxLength={300} value={form.source} onChange={e => setForm({ ...form, source: e.target.value })} placeholder={tx('Văn bản, điều, bảng')} /></label>
              <label className="span2">{tx('Hiệu lực từ')}<input type="datetime-local" value={form.from} onChange={e => setForm({ ...form, from: e.target.value })} /></label>
            </div>
            {pickMore && <MoreSensors m={m} meas={meas} more={more} setMore={setMore} />}
            <SaveBar project={project} m={m} form={form} more={more} busy={busy} setBusy={setBusy} setError={setError} onMore={() => setPickMore(v => !v)}
              canMore={meas.some(x => x.measurementId !== m.measurementId && x.quantityCode === m.quantityCode && x.canonicalUnit === m.canonicalUnit)}
              onSaved={async () => { setBase(JSON.stringify(form)); await load() }} />
            {active && <p className="muted small">{tx('Đang hiệu lực: phiên bản {a} từ {b}.', { a: active.revision, b: new Date(active.effectiveFrom).toLocaleString() })}
              {' '}<button type="button" className="link danger small" onClick={() => setRevoke(active)}>{tx('Bỏ ngưỡng')}</button></p>}
          </>}
          {pending.length > 0 && <section className="card th-pending">
            <h4>{tx('Bản chờ duyệt')}</h4>
            <p className="muted small">{tx('Ngưỡng mới chỉ có hiệu lực khi được phê duyệt; người duyệt phải khác người lập.')}</p>
            <table className="grid small"><tbody>{pending.map(w => <tr key={w.ruleId}>
              <td className="mono">{w.measurementCode}</td><td><span className={'tag ' + (w.status === 'PENDING' ? 'warn' : 'off')}>{txOr(STATUS_TAG[w.status], w.status)} · {tx('phiên bản {a}', { a: w.revision })}</span>
                {w.revokedReason && <span className="muted small"> {w.revokedReason}</span>}</td>
              <td className="nowrap">
                {w.status === 'DRAFT' && <button className="small" onClick={() => void act(() => api.submitAlarmRule(w.ruleId), tx('Đã gửi phê duyệt.'))}><Icon name="Send" size={14} />{tx('Gửi phê duyệt')}</button>}
                {w.status === 'PENDING' && <><button className="small primary" onClick={() => void act(() => api.approveAlarmRule(w.ruleId), tx('Đã phê duyệt – ngưỡng có hiệu lực từ {a}.', { a: new Date(w.effectiveFrom).toLocaleString() }))}>{tx('Duyệt')}</button>
                  <button className="small" onClick={async () => { const why = await askText(tx('Lý do trả lại'), { okLabel: tx('Trả lại') }); if (why?.trim()) await act(() => api.rejectAlarmRule(w.ruleId, why.trim()), tx('Đã trả lại bản nháp.')) }}>{tx('Trả lại')}</button></>}
              </td></tr>)}</tbody></table>
          </section>}
        </div>
        {form && m && <aside className="th-side">
          <PreviewPanel project={project} m={m} form={form} open={openAlarms.find(x => x.measurementId === m.measurementId) ?? null} />
          <CheckBox form={form} />
        </aside>}
      </div>}
      {revoke && <RevokeForm rule={revoke} onClose={() => setRevoke(null)} onDone={load} />}
    </>
  )
}

/** Bảng Cấp | Vượt khi | Hồi phục khi | Số lần đo xác nhận | Báo ngay | Hạn tiếp nhận + bảng mực nước hồ + khung Leo thang. */
function ThresholdForm({ m, form, setForm, meas }: { m: MeasurementDef; form: Form; setForm: (f: Form) => void; meas: MeasurementDef[] }) {
  const unit = form.kind === 'RATE' ? `${m.canonicalUnit}/${tx('giờ')}` : m.canonicalUnit
  const gt = form.dir === 'up' ? '>' : '<', lt = form.dir === 'up' ? '<' : '>'
  const setL = (i: number, p: Partial<LvRow>) => setForm({ ...form, levels: form.levels.map((l, j) => j === i ? { ...l, ...p } : l) })
  const setE = (i: number, p: Partial<Form['esc'][number]>) => setForm({ ...form, esc: form.esc.map((e, j) => j === i ? { ...e, ...p } : e) })
  return <>
    {form.kind === 'RESERVOIR' && <section className="card th-curve">
      <h4>{tx('Giá trị chuẩn theo mực nước hồ')}</h4>
      <p className="muted small">{tx('Ngưỡng là độ chênh của số đo so với giá trị chuẩn nội suy tuyến tính theo mực nước hồ lúc đo; ngoài bảng lấy giá trị ở đầu bảng gần nhất. Thiếu số đo mực nước hồ trong 24 giờ trước → không kết luận.')}</p>
      <label className="inline">{tx('Cảm biến mực nước hồ')} <select value={form.resMid} onChange={e => setForm({ ...form, resMid: e.target.value })}>
        <option value="">{tx('Mực nước thượng lưu (cấu hình đập)')}</option>
        {meas.filter(x => x.canonicalUnit === 'm').map(x => <option key={x.measurementId} value={x.measurementId}>{x.code}</option>)}</select></label>
      <table className="grid small th-curve-table"><thead><tr><th>{tx('Mực nước hồ (m)')}</th><th>{tx('Giá trị chuẩn ({a})', { a: m.canonicalUnit })}</th><th /></tr></thead>
        <tbody>{form.curve.map((c, i) => <tr key={i}>
          <td><input inputMode="decimal" value={c.level} onChange={e => setForm({ ...form, curve: form.curve.map((x, j) => j === i ? { ...x, level: e.target.value } : x) })} /></td>
          <td><input inputMode="decimal" value={c.value} onChange={e => setForm({ ...form, curve: form.curve.map((x, j) => j === i ? { ...x, value: e.target.value } : x) })} /></td>
          <td><button type="button" className="icon" aria-label={tx('Xóa dòng')} disabled={form.curve.length <= 2} onClick={() => setForm({ ...form, curve: form.curve.filter((_, j) => j !== i) })}><Icon name="X" size={14} /></button></td></tr>)}</tbody></table>
      <button type="button" className="link small" onClick={() => setForm({ ...form, curve: [...form.curve, { level: '', value: '' }] })}><Icon name="Plus" size={14} />{tx('Thêm dòng')}</button>
    </section>}
    <section className="card th-table-card">
      <table className="grid th-table"><thead><tr>
        <th>{tx('Cấp')}</th><th>{form.kind === 'RESERVOIR' ? tx('Vượt khi chênh ({a})', { a: unit }) : tx('Vượt khi ({a})', { a: unit })}</th><th>{tx('Hồi phục khi ({a})', { a: unit })}</th>
        <th>{tx('Số lần đo xác nhận')}</th><th>{tx('Báo ngay')}</th><th>{tx('Hạn tiếp nhận')}</th></tr></thead>
        <tbody>{form.levels.map((l, i) => <tr key={l.code} className={l.on ? '' : 'off'}>
          <td className="nowrap"><label className="check"><input type="checkbox" checked={l.on} onChange={e => setL(i, { on: e.target.checked })} aria-label={tx('Dùng cấp {a}', { a: tx(l.label) })} /> <LevelTag code={l.code} label={tx(l.label)} /></label></td>
          <td className="nowrap"><span className="th-op">{gt}</span><input className="num" inputMode="decimal" disabled={!l.on} value={l.over} onChange={e => setL(i, { over: e.target.value })} /></td>
          <td className="nowrap"><span className="th-op">{lt}</span><input className="num" inputMode="decimal" disabled={!l.on} value={l.clear} onChange={e => setL(i, { clear: e.target.value })} /></td>
          <td><input className="num th-n" inputMode="numeric" disabled={!l.on} value={l.n} onChange={e => setL(i, { n: e.target.value })} /></td>
          <td><input type="checkbox" disabled={!l.on} checked={l.immediate} onChange={e => setL(i, { immediate: e.target.checked, n: e.target.checked ? '1' : l.n === '1' ? '2' : l.n })} aria-label={tx('Báo ngay')} /></td>
          <td className="nowrap th-ack"><input className="num" inputMode="decimal" disabled={!l.on} value={l.ackN} onChange={e => setL(i, { ackN: e.target.value })} />
            <select disabled={!l.on} value={l.ackU} onChange={e => setL(i, { ackU: e.target.value as 'h' | 'm' })}><option value="h">{tx('giờ')}</option><option value="m">{tx('phút')}</option></select></td>
        </tr>)}</tbody></table>
    </section>
    <section className="card th-esc">
      <h4>{tx('Leo thang khi quá hạn')}</h4>
      <div className="th-tiers">{form.esc.map((e, i) => <div key={i} className="th-tier">
        <b>{tx(TIER_TITLE[i])}</b>
        <input value={e.recipients} maxLength={200} onChange={ev => setE(i, { recipients: ev.target.value })} placeholder={tx('Người nhận, vd. Kỹ sư trực ca')} aria-label={tx('Người nhận bậc {a}', { a: i + 1 })} />
        <div className="th-ch">{CHANNELS.map(c => <label key={c} className="check small"><input type="checkbox" checked={e.channels.includes(c)}
          onChange={ev => setE(i, { channels: ev.target.checked ? [...e.channels, c] : e.channels.filter(x => x !== c) })} /> {tenKenh(c)}</label>)}</div>
      </div>)}</div>
      <p className="muted small th-repeat">{tx('Sau bậc 3: nhắc lại mỗi')} <input className="num th-n" inputMode="numeric" value={form.repeatHours} onChange={e => setForm({ ...form, repeatHours: e.target.value })} aria-label={tx('Nhắc lại mỗi (giờ)')} /> {tx('giờ, tối đa')}
        {' '}<input className="num th-n" inputMode="numeric" value={form.repeatMax} onChange={e => setForm({ ...form, repeatMax: e.target.value })} aria-label={tx('Số lần nhắc tối đa')} /> {tx('lần. Hạn không tự lùi.')}</p>
    </section>
  </>
}

/** Biểu mẫu → bộ cấp gửi máy chủ (chỉ cấp đang bật; rank theo thứ tự Vàng < Cam < Đỏ). */
function toLevels(form: Form): ThresholdLevelDef[] {
  const curve = form.kind === 'RESERVOIR' ? form.curve.map(c => ({ level: toN(c.level), value: toN(c.value) })).filter((c): c is { level: number; value: number } => c.level != null && c.value != null) : null
  return form.levels.filter(l => l.on).map((l, i) => {
    const over = toN(l.over), clear = toN(l.clear)
    return { code: l.code, rank: i + 1, labelVi: tx(l.label), kind: form.kind, conditions: over == null ? [] : [{ comparator: form.dir === 'up' ? '>' : '<', limit: over }],
      consecutiveValidCount: Math.max(1, Math.round(Number(l.n) || 1)), immediate: l.immediate, clear: clear == null ? null : { comparator: form.dir === 'up' ? '<' : '>', limit: clear },
      consecutiveClearCount: 1, ackMinutes: ghepHan(l.ackN, l.ackU), reservoirCurve: curve, reservoirMeasurementId: form.kind === 'RESERVOIR' && form.resMid ? form.resMid : null }
  })
}
function toEscalation(form: Form): EscalationPolicy {
  return { tiers: form.esc.map((e, i) => ({ tier: i + 1, recipients: e.recipients.trim() || null, channels: e.channels })),
    repeatHours: Math.round(Number(form.repeatHours) || 24), repeatMax: Math.max(0, Math.round(Number(form.repeatMax) || 0)) }
}
const checkInput = (form: Form) => form.levels.filter(l => l.on).map(l => {
  const over = toN(l.over)
  return { code: l.code, upper: form.dir === 'up' ? over : null, lower: form.dir === 'down' ? over : null, clear: toN(l.clear), n: Number(l.n) || 1, immediate: l.immediate }
})
const curveInput = (form: Form) => form.curve.filter(c => c.level.trim() !== '' || c.value.trim() !== '').map(c => ({ level: toN(c.level) ?? NaN, value: toN(c.value) ?? NaN }))

/** Khung vàng «Kiểm tra trước khi gửi» – luôn hiện, mỗi điều kiện đạt / chưa. */
function CheckBox({ form }: { form: Form }) {
  const list = dieuKienGui(checkInput(form), form.source, new Date(form.from).getTime(), Date.now(), { kind: form.kind, curve: curveInput(form) })
  return <section className="th-check">
    <b>{tx('Kiểm tra trước khi gửi')}</b>
    <ul>{list.map(c => <li key={c.label} className={c.ok ? 'ok' : 'no'}><Icon name={c.ok ? 'CircleCheck' : 'Circle'} size={14} /> {c.label}</li>)}</ul>
  </section>
}

function SaveBar({ project, m, form, more, busy, setBusy, setError, onMore, canMore, onSaved }: { project: string; m: MeasurementDef; form: Form; more: string[]; busy: boolean
  setBusy: (b: boolean) => void; setError: (e: unknown) => void; onMore: () => void; canMore: boolean; onSaved: () => Promise<void> }) {
  const fromMs = new Date(form.from).getTime()
  const allOk = dieuKienGui(checkInput(form), form.source, fromMs, Date.now(), { kind: form.kind, curve: curveInput(form) }).every(c => c.ok)
  const save = async (mode: 'DRAFT' | 'SUBMIT') => {
    setError(null)
    const levels = toLevels(form)
    if (levels.length === 0 || levels.some(l => l.conditions.length === 0)) { setError(tx('Mỗi cấp đang bật cần ngưỡng vượt.')); return }
    setBusy(true)
    try {
      // 4.2 (46): áp cùng bộ ngưỡng cho các cảm biến cùng loại, cùng đơn vị đã chọn (mỗi cảm biến một bản)
      for (const id of [m.measurementId, ...more])
        await api.createAlarmRule(project, { measurementId: id, levels, effectiveFrom: new Date(fromMs).toISOString(), phase: null, sourceDocument: form.source.trim(), note: null, mode, escalation: toEscalation(form) })
      notify(mode === 'DRAFT' ? tx('Đã lưu nháp – chưa có hiệu lực.') : tx('Đã gửi phê duyệt {a} cảm biến.', { a: 1 + more.length }))
      await onSaved()
    } catch (err) { setError(err) } finally { setBusy(false) }
  }
  return <div className="actions th-actions">
    <button type="button" disabled={!canMore} onClick={onMore}><Icon name="ListPlus" />{tx('Áp cho nhiều cảm biến…')}{more.length > 0 ? ` (${more.length})` : ''}</button>
    <button type="button" disabled={busy || !form.source.trim()} onClick={() => void save('DRAFT')}><Icon name="Save" />{tx('Lưu nháp')}</button>
    <button type="button" className="primary" disabled={busy || !allOk} onClick={() => void save('SUBMIT')}><Icon name="Send" />{tx('Gửi phê duyệt')}</button>
  </div>
}

/** 4.2 (46): chọn thêm cảm biến CÙNG LOẠI, CÙNG ĐƠN VỊ – danh sách xem trước trước khi áp. */
function MoreSensors({ m, meas, more, setMore }: { m: MeasurementDef; meas: MeasurementDef[]; more: string[]; setMore: (v: string[]) => void }) {
  const same = meas.filter(x => x.measurementId !== m.measurementId && x.quantityCode === m.quantityCode && x.canonicalUnit === m.canonicalUnit)
  return <section className="card th-more">
    <p className="small">{tx('Cảm biến cùng loại, cùng đơn vị ({a}):', { a: m.canonicalUnit })}</p>
    <div className="pick-more">{same.map(x => <label key={x.measurementId} className="check"><input type="checkbox" checked={more.includes(x.measurementId)}
      onChange={e => setMore(e.target.checked ? [...more, x.measurementId] : more.filter(y => y !== x.measurementId))} /> <span className="mono">{x.code}</span></label>)}</div>
    {more.length > 0 && <p className="muted small">{tx('Sẽ áp cho: {a}', { a: [m.code, ...same.filter(x => more.includes(x.measurementId)).map(x => x.code)].join(', ') })}</p>}
  </section>
}

/** 4.2 «Xem trước trên 30 ngày số liệu»: đồ thị chuỗi so sánh + đường ngưỡng (nét đứt) + câu kết quả. Chỉ tham khảo – không tạo cảnh báo. */
function PreviewPanel({ project, m, form, open }: { project: string; m: MeasurementDef; form: Form; open: AlarmItem | null }) {
  const [hist, setHist] = useState<Diem[] | null>(null)
  const [res, setRes] = useState<Diem[]>([])
  const resMid = form.kind === 'RESERVOIR' ? form.resMid : ''
  useEffect(() => {
    setHist(null)
    const to = new Date(); const fromD = new Date(to.getTime() - 30 * 86400000)
    // TR-05: đọc hết 30 ngày theo trang (trước chỉ 5 000 số mới nhất – chu kỳ 5 phút chỉ còn ~17 ngày)
    const pull = (id: string) => taiToanBo(before => api.dataSeries(project, [id], fromD.toISOString(), to.toISOString(), 'RAW', before, 10000))
      .then(rows => rows.flatMap(r => { const c = r.cells[0]; return c?.avg != null && (c.quality == null || c.quality === 'VALID') ? [{ t: new Date(r.t).getTime(), v: c.avg }] : [] }))
    pull(m.measurementId).then(setHist, () => setHist([]))
    if (resMid) pull(resMid).then(setRes, () => setRes([])); else setRes([])
  }, [project, m.measurementId, resMid])
  const unit = form.kind === 'RATE' ? `${m.canonicalUnit}/${tx('giờ')}` : m.canonicalUnit
  const lv = checkInput(form).map((l, i) => ({ ...l, label: tx(form.levels.filter(x => x.on)[i].label) }))
  const vals = hist ? chuoiSoSanh(hist, form.kind, { reservoir: res, curve: curveInput(form).filter(c => Number.isFinite(c.level) && Number.isFinite(c.value)) }) : null
  const openRank = open ? Math.max(0, lv.findIndex(l => l.code === open.level) + 1) : 0
  const sim = vals ? moPhongHoSo(vals, lv, openRank) : null
  const fmt = (v: number | null) => v == null ? '—' : `${soDo(v, m.canonicalUnit)} ${unit}`
  let sentence = ''
  if (sim && vals && vals.length > 0) {
    sentence = tx('Với cài đặt này, 30 ngày qua: {a} hồ sơ mới', { a: sim.moi })
    const ol = open ? lv[openRank - 1] : null
    if (open && ol) sentence += !sim.duoiHoiPhuc && ol.clear != null
      ? tx(' – hồ sơ {a} mở từ {b} vẫn tiếp tục vì số liệu không xuống dưới {c}', { a: tenMuc(open.level), b: new Date(open.openedAt).toLocaleDateString(), c: fmt(ol.clear) })
      : tx(' – hồ sơ {a} mở từ {b} vẫn tiếp tục; {c} lần vượt lặp lại ghi vào hồ sơ đó', { a: tenMuc(open.level), b: new Date(open.openedAt).toLocaleDateString(), c: sim.lapLai })
    else if (sim.lapLai > 0) sentence += tx(', {a} lần vượt lặp lại ghi vào hồ sơ đó', { a: sim.lapLai })
    sentence += form.dir === 'up' ? tx(' (thấp nhất {a}).', { a: fmt(sim.thapNhat) }) : tx(' (cao nhất {a}).', { a: fmt(sim.caoNhat) })
  }
  return <section className="card th-preview">
    <h4>{tx('Xem trước trên 30 ngày số liệu')}</h4>
    {vals == null ? <p className="muted small">{tx('Đang tải số liệu…')}</p>
      : vals.length === 0 ? <p className="muted small">{form.kind === 'RESERVOIR' ? tx('Chưa có số liệu (hoặc chưa có mực nước hồ) 30 ngày qua để áp thử.') : tx('Chưa có số liệu 30 ngày qua để áp thử.')}</p>
      : <><PreviewChart vals={vals} levels={lv} dir={form.dir} unit={m.canonicalUnit} /><p className="small">{sentence}</p></>}
  </section>
}

function PreviewChart({ vals, levels, dir, unit }: { vals: Diem[]; levels: { code: string; upper: number | null; lower: number | null; clear: number | null; label: string }[]; dir: 'up' | 'down'; unit: string }) {
  const W = 340, H = 170, P = 4
  const lines = levels.map(l => ({ ...l, y: dir === 'up' ? l.upper : l.lower })).filter((l): l is typeof l & { y: number } => l.y != null)
  const ys = [...vals.map(v => v.v), ...lines.map(l => l.y)]
  let lo = Math.min(...ys), hi = Math.max(...ys); if (hi === lo) { hi += 1; lo -= 1 }
  const pad = (hi - lo) * 0.08; lo -= pad; hi += pad
  const t0 = vals[0].t, t1 = vals[vals.length - 1].t || t0 + 1
  const px = (t: number) => P + (t1 === t0 ? 0 : (t - t0) / (t1 - t0)) * (W - 2 * P)
  const py = (v: number) => P + (hi - v) / (hi - lo) * (H - 2 * P)
  const top = lines.length ? lines[lines.length - 1] : null
  const path = vals.map((p, i) => `${i ? 'L' : 'M'}${px(p.t).toFixed(1)},${py(p.v).toFixed(1)}`).join('')
  return <svg className="th-chart" viewBox={`0 0 ${W} ${H}`} role="img" aria-label={tx('Đồ thị 30 ngày và các đường ngưỡng')}>
    {top && <rect x={P} width={W - 2 * P} y={dir === 'up' ? P : py(top.y)} height={dir === 'up' ? Math.max(0, py(top.y) - P) : Math.max(0, H - P - py(top.y))} className="th-band" />}
    {lines.map(l => <g key={l.code} className={'th-lim ' + (LV_CLS[l.code] ?? '')}>
      <line x1={P} x2={W - P} y1={py(l.y)} y2={py(l.y)} />
      <text x={W - P - 2} y={py(l.y) + (dir === 'up' ? 11 : -3)} textAnchor="end">{l.label} {soDo(l.y, unit)}{l.code === 'RED' && l.clear != null ? ` · ${tx('hồi phục {a}', { a: soDo(l.clear, unit) })}` : ''}</text></g>)}
    <path d={path} className="th-series" />
  </svg>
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
