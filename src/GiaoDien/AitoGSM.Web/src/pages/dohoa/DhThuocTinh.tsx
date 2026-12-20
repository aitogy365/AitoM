// GD-v3 7.1–7.4 / 7.6: ngăn Thuộc tính bên phải màn hình Đồ họa – thuộc tính bản vẽ (xem / biên tập + gửi duyệt), cảm biến đang chọn (giá trị, ngưỡng, hồ sơ,
// Tiếp nhận, Mở dữ liệu, đồ thị 7 ngày có vạch ngưỡng, cao độ đầu đo / cột nước / mực áp trên mặt cắt), thống kê dự án khi chưa có bản vẽ.
import { useEffect, useState } from 'react'
import { api, type AlarmItem, type AlarmRule } from '../../api'
import { Icon } from '../../icons'
import { soDo } from '../../so'
import { headOf } from '../../dohoa'
import { GAMMA_W } from '../../hangso'
import { conLai, quaHan } from '../../canhbao'
import { gioPhut, lyTrinh, mucCua, phutTruoc, soNhom, type Muc } from '../../bobanve'
import type { Dict } from './tudien'
import { extOf, groupOf, type Live, type MLine, type Sheet, type SPoint, type Summary } from './kieu'

const KPA: Record<string, number> = { kpa: 1, mpa: 1000, bar: 100, 'kg/cm²': 98.0665, 'kg/cm2': 98.0665 }
export const mucRank = (m: Muc) => m === 'red' ? 3 : m === 'orange' ? 2 : m === 'yellow' ? 1 : 0

function Row({ k, v, mono }: { k: string; v: React.ReactNode; mono?: boolean }) {
  return <div className="dv-row"><span>{k}</span><b className={mono ? 'mono' : undefined}>{v}</b></div>
}

/** Thuộc tính bản vẽ (xem) + danh sách «Đang có cảnh báo». */
export function DhSheetProps({ L, sheet, pts, live, lines, crsName, sectionsOnLine, onZoom, onManageLines, admin, layerCount }: {
  L: Dict; sheet: Sheet; layerCount: number | null; pts: SPoint[]; live: Map<string, Live>; lines: MLine[]; crsName: (id: string | null) => string | null; sectionsOnLine: (lineId: string) => number
  onZoom: (p: SPoint) => void; onManageLines: () => void; admin: boolean
}) {
  const g = groupOf(sheet)
  const line = lines.find(l => l.lineId === sheet.lineId)
  const tmbLine = g === 'TMB' ? lines.find(l => l.planDrawingId === sheet.drawingId) ?? lines[0] : undefined
  const al = pts.map(p => ({ p, v: p.measurementIds.map(m => live.get(m)).filter((x): x is Live => !!x?.alarm).sort((a, b) => (b.alarm!.rank) - (a.alarm!.rank))[0] }))
    .filter(x => x.v).sort((a, b) => b.v!.alarm!.rank - a.v!.alarm!.rank)
  return <>
    <div className="dv-ph">{L.props}</div>
    <h4 className="dv-pt">{[sheet.code, sheet.name].filter(Boolean).join(' · ')}</h4>
    <div className="dv-rows">
      <Row k={L.kindL} v={g === 'TMB' ? L.plan : g === 'MCD' ? L.gMCD : L.section} />
      {g === 'TMB' && <Row k={L.crsL} v={crsName(sheet.crsId) ?? '—'} />}
      <Row k={L.unitL} v={sheet.unitToMetre === 0.001 ? 'mm' : sheet.unitToMetre === 0.01 ? 'cm' : 'm'} />
      <Row k={L.srcFile} v={[extOf(sheet), layerCount ? L.nLayers(layerCount) : null].filter(Boolean).join(' · ')} />
      {sheet.createdAt && <Row k={L.updated} v={new Date(sheet.createdAt).toLocaleDateString('vi-VN', { day: '2-digit', month: '2-digit', year: 'numeric' })} />}
      <Row k={L.sensorsOn} v={pts.length} />
      {g === 'TMB' && tmbLine && <Row k={L.lineL} v={L.lineSummary(tmbLine.code, sectionsOnLine(tmbLine.lineId))} />}
      {g !== 'TMB' && line && <Row k={L.lineL} v={line.code} />}
      {g === 'MCN' && sheet.chainage && <Row k={L.chainage} v={sheet.chainage} mono />}
      {g !== 'TMB' && sheet.block && <Row k={L.blockW} v={sheet.block} />}
      {g !== 'TMB' && sheet.viewDir && <Row k={L.viewL} v={L.views[sheet.viewDir] ?? sheet.viewDir} />}
      {g !== 'TMB' && (sheet.scaleH || sheet.scaleV) && <Row k={sheet.scaleH && sheet.scaleV ? L.scaleHV : L.scaleL} v={[sheet.scaleH, sheet.scaleV].filter((x): x is number => !!x).map(x => `1:${soNhom(x)}`).join(' / ')} />}
    </div>
    {g === 'TMB' && admin && <button type="button" className="small dv-pbtn" onClick={onManageLines}>{L.manageLines}</button>}
    <div className="dv-ph">{L.alarming}</div>
    {al.length === 0 ? <p className="muted small">{L.noAlarm}</p> : <>
      {al.map(({ p, v }) => <button key={p.pointId} type="button" className="dv-al" onClick={() => onZoom(p)}>
        <i className={'dv-dot ' + ((v!.alarm!.rank) >= 3 ? 'r' : v!.alarm!.rank === 2 ? 'o' : 'y')} /><b className="mono">{p.code}</b>
        <span className="mono dv-alv">{soDo(v!.value, v!.unit)} {v!.unit}</span><Icon name="LocateFixed" size={14} /></button>)}
      <p className="muted small">{L.zoomTo}</p></>}
  </>
}

/** Cảm biến đang chọn (7.2, 7.3). */
export function DhSensorProps({ L, lang, project, p, sheet, live, alarm, rule, tz, onAck, onOpenData, onClose }: {
  L: Dict; lang: string; project: string; p: SPoint; sheet: Sheet; live: Map<string, Live>; alarm: AlarmItem | undefined; rule: AlarmRule | undefined; tz: string
  onAck: (episodeId: string) => Promise<void>; onOpenData: () => void; onClose: () => void
}) {
  const g = groupOf(sheet)
  const vals = p.measurementIds.map(m => live.get(m)).filter((x): x is Live => !!x)
  const main = vals.find(v => v.value != null) ?? vals[0]
  const rank = vals.reduce((a, b) => Math.max(a, b.alarm?.rank ?? 0), 0)
  const muc = mucCua(rank, vals.some(v => v.value != null))
  const now = Date.now()
  const over = alarm ? quaHan(alarm, now) : false
  const lvl = rule ? (alarm ? rule.levels.find(l => l.rank === alarm.levelRank) : [...rule.levels].sort((a, b) => a.rank - b.rank)[0]) : undefined
  const lvlName = (rk: number) => L.levels[mucCua(rk, true)]
  const limit = lvl?.conditions[0]?.limit
  const unit = main?.unit ?? null
  const kpa = main?.value != null && unit ? (KPA[unit.toLowerCase()] != null ? main.value * KPA[unit.toLowerCase()] : null) : null
  const tip = p.elevation ?? (g !== 'TMB' ? p.y : null)
  const head = main && tip != null ? headOf(main, tip) : null
  const [spark, setSpark] = useState<number[] | null>(null)
  const mid = main?.measurementId ?? p.measurementIds[0]
  useEffect(() => {
    setSpark(null)
    if (!mid) return
    let off = false
    const to = new Date(), from = new Date(to.getTime() - 7 * 86400000)
    api.dataSeries(project, [mid], from.toISOString(), to.toISOString(), 'HOUR', null, 400)
      .then(r => { if (!off) setSpark(r.rows.map(x => x.cells[0]?.avg).filter((v): v is number => v != null && Number.isFinite(v)).reverse()) }, () => !off && setSpark([]))
    return () => { off = true }
  }, [project, mid])
  const [busy, setBusy] = useState(false)
  return <>
    <div className="dv-ph">{L.props}<button type="button" className="icon dv-px" aria-label={L.close} title={L.close} onClick={onClose}><Icon name="X" size={14} /></button></div>
    <h4 className="dv-pt"><span className="mono">{p.code}</span> <span className={'dv-lv ' + muc}>{L.levels[muc]}{over ? ` · ${L.overdueTag}` : ''}</span></h4>
    <p className="muted small dv-pdesc">{p.name}</p>
    <div className="dv-rows">
      <Row k={L.value} v={main ? <span className={'dv-v ' + muc}>{soDo(main.value, unit)} {unit ?? ''}</span> : '—'} mono />
      <Row k={L.at} v={main ? `${gioPhut(main.measuredAtUtc, tz)} · ${phutTruoc(main.measuredAtUtc, now, lang === 'en' ? 'en' : 'vi')}` : '—'} />
      {g === 'MCN' && tip != null && <Row k={L.headElev} v={`${soNhom(tip, 2)} m`} mono />}
      {g === 'MCN' && kpa != null && <Row k={L.column} v={`${soNhom(kpa / GAMMA_W, 2)} m`} mono />}
      {g === 'MCN' && head != null && <Row k={L.piezo} v={`${soNhom(head, 2)} m`} mono />}
      {lvl && limit != null && <Row k={L.thr(lvlName(lvl.rank))} v={`${soDo(limit, rule?.unit ?? unit)} ${rule?.unit ?? unit ?? ''}`} mono />}
      {g === 'MCD' && <Row k={L.chainage} v={lyTrinh(p.x + (sheet.xOriginM ?? 0), 0)} mono />}
      {g === 'MCN' && <Row k={L.offsetTL} v={`${soNhom(p.x, 1)} m`} mono />}
      {g !== 'MCN' && <Row k={L.record} v={alarm ? (alarm.awaitingAck ? (over ? L.overdue : L.notAcked(conLai(alarm.ackDueAt, now))) : L.acked) : L.noRecord} />}
    </div>
    {g === 'MCN' && <><div className="dv-ph">{L.days7}</div><Spark data={spark} limit={limit ?? null} /></>}
    <button type="button" className="primary dv-pbtn" disabled={!alarm?.awaitingAck || busy} onClick={async () => { if (!alarm) return; setBusy(true); try { await onAck(alarm.episodeId) } finally { setBusy(false) } }}>
      <Icon name="CheckCheck" size={16} /> {L.ack}</button>
    <button type="button" className="dv-pbtn" onClick={onOpenData}><Icon name="ChartLine" size={16} /> {L.openData}</button>
    {g === 'MCD' && <p className="muted small">{L.noteMcd}{sheet.scaleH && sheet.scaleV && sheet.scaleH !== sheet.scaleV ? ' ' + L.noteExag(soNhom(sheet.scaleH / sheet.scaleV, 0)) : ''}</p>}
  </>
}

/** Đồ thị nhỏ 7 ngày + vạch ngưỡng nét đứt. */
function Spark({ data, limit }: { data: number[] | null; limit: number | null }) {
  const W = 240, H = 56
  if (!data) return <div className="dv-spark muted small">…</div>
  if (data.length < 2) return <div className="dv-spark muted small">—</div>
  const all = limit != null ? [...data, limit] : data
  const lo = Math.min(...all), hi = Math.max(...all), span = hi - lo || 1
  const y = (v: number) => H - 4 - (v - lo) / span * (H - 8)
  const pts = data.map((v, i) => `${(i / (data.length - 1) * W).toFixed(1)},${y(v).toFixed(1)}`).join(' ')
  return <svg className="dv-spark" viewBox={`0 0 ${W} ${H}`} preserveAspectRatio="none" role="img" aria-hidden="true">
    {limit != null && <line x1={0} x2={W} y1={y(limit)} y2={y(limit)} className="dv-spark-thr" />}
    <polyline points={pts} className="dv-spark-line" />
  </svg>
}

export interface EditForm { group: string; code: string; name: string; crs: string; unit: string; order: string; line: string; chainage: string; block: string; view: string; sh: string; sv: string }

/** 7.4: thuộc tính bản vẽ khi biên tập – Lưu và gửi duyệt (người thứ hai duyệt), Thay tệp, Xóa…; bản chờ duyệt: Duyệt / Trả lại (người khác người gửi). */
export function DhSheetEdit({ L, sheet, form, setForm, crsList, lines, busy, onSubmit, onReplace, onDelete, onGeoref, onApprove, onReject, onManageLines }: {
  L: Dict; sheet: Sheet; form: EditForm; setForm: (f: EditForm) => void; crsList: { id: string; name: string }[]; lines: MLine[]; busy: boolean
  onSubmit: () => void; onReplace: (f: File) => void; onDelete: () => void; onGeoref: () => void; onApprove: () => void; onReject: () => void; onManageLines: () => void
}) {
  const g = form.group
  const set = (k: keyof EditForm) => (e: React.ChangeEvent<HTMLInputElement | HTMLSelectElement>) => setForm({ ...form, [k]: e.target.value })
  const pending = sheet.metaStatus === 'PENDING'
  const pm = sheet.pendingMeta
  return <>
    <div className="dv-ph">{L.props}</div>
    <h4 className="dv-pt">{L.sheetProps(sheet.code ?? sheet.name)}</h4>
    <div className="dv-form">
      <label><span>{L.group}</span><select value={g} onChange={set('group')}><option value="TMB">{L.gTMB}</option><option value="MCD">{L.gMCD}</option><option value="MCN">{L.gMCN}</option></select></label>
      <label><span>{L.code}</span><input value={form.code} maxLength={40} onChange={set('code')} /></label>
      <label><span>{L.name}</span><input value={form.name} maxLength={120} onChange={set('name')} /></label>
      {g === 'TMB' && <label><span>{L.crsL}</span><select value={form.crs} onChange={set('crs')}><option value="">{L.crsNone}</option>
        {crsList.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}</select></label>}
      {g !== 'TMB' && <>
        <label><span>{L.line}</span><select value={form.line} onChange={set('line')}><option value="">—</option>{lines.map(l => <option key={l.lineId} value={l.lineId}>{l.code} · {l.name}</option>)}</select></label>
        {g === 'MCN' && <label><span>{L.chainage}</span><input className="mono" value={form.chainage} placeholder="0+072" onChange={set('chainage')} /></label>}
        <label><span>{L.blockW}</span><input value={form.block} maxLength={60} onChange={set('block')} /></label>
        <label><span>{L.viewL}</span><select value={form.view} onChange={set('view')}><option value="">—</option>
          {['DOWNSTREAM', 'UPSTREAM', 'LEFT', 'RIGHT'].map(v => <option key={v} value={v}>{L.views[v]}</option>)}</select></label>
        <label><span>{L.scaleH}</span><input className="num" value={form.sh} placeholder="1000" onChange={set('sh')} /></label>
        <label><span>{L.scaleV}</span><input className="num" value={form.sv} placeholder="500" onChange={set('sv')} /></label>
      </>}
      <label><span>{L.unitL}</span><select value={form.unit} onChange={set('unit')}><option value="1">m</option><option value="0.01">cm</option><option value="0.001">mm</option></select></label>
      <label><span>{L.order}</span><input className="num" value={form.order} onChange={set('order')} /></label>
    </div>
    {sheet.sourceType === 'CAD' && Number(form.unit) !== (sheet.unitToMetre ?? 1) && <p className="muted small">{L.unitReplaceNote}</p>}
    {pending && <div className="dv-pending"><b>{L.pending}</b> · {pm ? L.pendingWhat([pm.code, pm.name, pm.group, pm.chainage, pm.block].filter(Boolean).join(' · ')) : ''}
      {sheet.canApproveMeta ? <div className="actions"><button type="button" className="small primary" onClick={onApprove}>{L.approve}</button>
        <button type="button" className="small" onClick={onReject}>{L.reject}</button></div> : <p className="muted small">{L.pendingNote}</p>}</div>}
    {sheet.metaStatus === 'REJECTED' && sheet.metaRejectReason && <p className="dv-rejected small">{L.rejected(sheet.metaRejectReason)}</p>}
    <button type="button" className="primary dv-pbtn" disabled={busy} onClick={onSubmit}><Icon name="Send" size={16} /> {L.saveSubmit}</button>
    <label className="button dv-pbtn" title={L.replaceTip}><Icon name="FilePlus" size={16} /> {L.replace}
      <input type="file" hidden accept={sheet.sourceType === 'IMAGE' ? '.png,.jpg,.jpeg,.webp' : '.dwg,.dxf'} onChange={e => { const f = e.target.files?.[0]; e.target.value = ''; if (f) onReplace(f) }} /></label>
    {sheet.sourceType === 'IMAGE' && <button type="button" className="dv-pbtn" onClick={onGeoref}><Icon name="Crosshair" size={16} /> {L.georef}</button>}
    {g === 'TMB' && <button type="button" className="dv-pbtn" onClick={onManageLines}><Icon name="Spline" size={16} /> {L.manageLines}</button>}
    <button type="button" className="danger dv-pbtn" onClick={onDelete}><Icon name="Trash2" size={16} /> {L.del}</button>
    <p className="muted small">{L.editNote}</p>
  </>
}

/** 7.6: thống kê dự án khi chưa có bản vẽ. */
export function DhProjectStats({ L, name, sum }: { L: Dict; name: string; sum: Summary | null }) {
  return <>
    <div className="dv-ph">{L.props}</div>
    <h4 className="dv-pt">{L.projTitle(name)}</h4>
    <div className="dv-rows">
      <Row k={L.sheetsN} v={sum?.drawings ?? 0} />
      <Row k={L.sensorsN} v={sum?.sensors ?? '—'} />
      <Row k={L.withCoords} v={sum ? `${sum.withCoords} / ${sum.sensors}` : '—'} />
    </div>
    <p className="muted small">{L.statsNote}</p>
  </>
}

export { mucCua }
