// GD-v3 7.5: hộp «Thêm bản vẽ vào bộ», «Nắn ảnh theo 2 điểm», «In · xuất PDF»; hộp «Nhập tọa độ» (7.4 – 35) và quản lý tuyến quan trắc (7.4).
import { useEffect, useMemo, useRef, useState } from 'react'
import { Modal } from '../../ui'
import { Icon } from '../../icons'
import { docHinhHoc, docLyTrinh, docSo, goiYMa, nanAnh, sim, SCALES, soNhom, type Georef } from '../../bobanve'
import type { Dict } from './tudien'
import type { Group, MLine, Sheet } from './kieu'

// ---------------------------------------------------------------- 7.5 – hộp 1: Thêm bản vẽ vào bộ
export interface AddForm { file: File | null; group: Group; line: string; chainage: string; block: string; view: string; unit: string; crs: string; code: string; name: string; sh: string; sv: string }

export function AddDialog({ L, crsList, lines, sheets, busy, onCancel, onSubmit }: {
  L: Dict; crsList: { id: string; name: string }[]; lines: MLine[]; sheets: Sheet[]; busy: boolean; onCancel: () => void; onSubmit: (f: AddForm) => void
}) {
  const [f, setF] = useState<AddForm>({ file: null, group: sheets.some(s => (s.group ?? 'TMB') === 'TMB') ? 'MCN' : 'TMB', line: lines[0]?.lineId ?? '', chainage: '', block: '', view: 'DOWNSTREAM', unit: '', crs: '', code: '', name: '', sh: '', sv: '' })
  const [touched, setTouched] = useState(false) // người dùng đã sửa mã / tên → thôi gợi ý
  const [over, setOver] = useState(false)
  const lineCode = lines.find(l => l.lineId === f.line)?.code
  const sug = useMemo(() => goiYMa(f.group, sheets.map(s => s.code), { chainage: f.chainage, lineCode }), [f.group, f.chainage, lineCode, sheets])
  useEffect(() => { if (!touched) setF(x => ({ ...x, code: sug.code, name: sug.name })) }, [sug, touched])
  const set = (k: keyof AddForm) => (e: React.ChangeEvent<HTMLInputElement | HTMLSelectElement>) => setF({ ...f, [k]: e.target.value })
  const chainOk = f.group !== 'MCN' || docLyTrinh(f.chainage) != null && /\+/.test(f.chainage)
  const lineOk = f.group === 'TMB' || lines.length === 0 || !!f.line
  const ok = !!f.file && chainOk && lineOk && !busy
  const pick = (file: File | undefined) => {
    if (!file) return
    const base = file.name.replace(/\.(gz)$/i, '').replace(/\.[^.]+$/, '')
    const m = /(\d+\+\d+(?:[.,]\d+)?)/.exec(base)
    setF(x => ({ ...x, file, chainage: x.chainage || (m ? m[1] : '') }))
  }
  return <Modal title={L.addTitle} onClose={onCancel} footer={<div className="actions">
    <button type="button" onClick={onCancel}>{L.cancel}</button>
    <button type="button" className="primary" disabled={!ok} onClick={() => onSubmit(f)}><Icon name="FilePlus" size={16} /> {busy ? L.sending : L.addBtn}</button></div>}>
    <div className="dv-dlg">
      <label className={'dv-drop' + (over ? ' over' : '')} onDragOver={e => { e.preventDefault(); setOver(true) }} onDragLeave={() => setOver(false)}
        onDrop={e => { e.preventDefault(); setOver(false); pick(e.dataTransfer.files?.[0]) }}>
        <Icon name="FileUp" size={22} />
        {f.file ? <b>{f.file.name}</b> : null}
        <span className="muted small">{L.drop}<br />{L.dropNote}</span>
        <input type="file" hidden accept=".dwg,.dxf,.png,.jpg,.jpeg,.webp,.gz" onChange={e => pick(e.target.files?.[0])} />
      </label>
      <span className="field-label">{L.group}</span>
      <div className="dv-seg" role="radiogroup" aria-label={L.group}>
        {(['TMB', 'MCD', 'MCN'] as const).map(g => <button key={g} type="button" role="radio" aria-checked={f.group === g} className={f.group === g ? 'on' : ''} onClick={() => setF({ ...f, group: g })}>
          {g === 'TMB' ? L.gTMB : g === 'MCD' ? L.gMCD : L.gMCN.split(' · ')[0]}</button>)}
      </div>
      {f.group === 'TMB'
        ? <label><span className="field-label">{L.crsL}</span><select value={f.crs} onChange={set('crs')}><option value="">{L.crsNone}</option>{crsList.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}</select></label>
        : <div className="dv-grid2">
          <label><span className="field-label">{L.line}</span><select value={f.line} onChange={set('line')}><option value="">—</option>{lines.map(l => <option key={l.lineId} value={l.lineId}>{l.code} · {l.description || l.name}</option>)}</select></label>
          {f.group === 'MCN' && <label><span className="field-label">{L.chainage}</span><input className="mono" value={f.chainage} placeholder="0+232" onChange={set('chainage')} /></label>}
        </div>}
      {f.group !== 'TMB' && lines.length === 0 && <p className="muted small">{L.noLinesYet}</p>}
      <div className="dv-grid3">
        {f.group !== 'TMB' && <label><span className="field-label">{L.blockW}</span><input value={f.block} maxLength={60} onChange={set('block')} /></label>}
        {f.group !== 'TMB' && <label><span className="field-label">{L.viewL}</span><select value={f.view} onChange={set('view')}>{['DOWNSTREAM', 'UPSTREAM', 'LEFT', 'RIGHT'].map(v => <option key={v} value={v}>{L.views[v]}</option>)}</select></label>}
        <label><span className="field-label">{L.unit}</span><select value={f.unit} onChange={set('unit')}><option value="">{L.unitAuto}</option><option value="1">m</option><option value="0.01">cm</option><option value="0.001">mm</option></select></label>
      </div>
      {f.group !== 'TMB' && <div className="dv-grid2">
        <label><span className="field-label">{L.scaleH}</span><input className="num" value={f.sh} placeholder="1000" onChange={set('sh')} /></label>
        <label><span className="field-label">{L.scaleV}</span><input className="num" value={f.sv} placeholder="500" onChange={set('sv')} /></label>
      </div>}
      <span className="field-label">{L.codeNameAuto}</span>
      <div className="dv-grid2">
        <input value={f.code} maxLength={40} aria-label={L.code} onChange={e => { setTouched(true); setF({ ...f, code: e.target.value }) }} />
        <input value={f.name} maxLength={120} aria-label={L.name} onChange={e => { setTouched(true); setF({ ...f, name: e.target.value }) }} />
      </div>
      {!chainOk && (f.file || f.chainage) && <p className="dv-rejected small">{L.needChainage}</p>}
      {!lineOk && f.file && <p className="dv-rejected small">{L.needLine}</p>}
      <p className="muted small">{L.addNote}</p>
    </div>
  </Modal>
}

// ---------------------------------------------------------------- 7.5 – hộp 2: Nắn ảnh theo 2 điểm
interface GrRow { px: number | null; py: number | null; x: string; y: string }
export function GeorefDialog({ L, url, initial, onCancel, onApply }: { L: Dict; url: string; initial: Georef | null; onCancel: () => void; onApply: (g: Georef) => void }) {
  const [img, setImg] = useState<HTMLImageElement | null>(null)
  useEffect(() => { const im = new Image(); im.onload = () => setImg(im); im.src = url }, [url])
  const [rows, setRows] = useState<GrRow[]>(() => [
    { px: null, py: null, x: initial ? String(initial.x1) : '', y: initial ? String(initial.y1) : '' },
    { px: null, py: null, x: initial ? String(initial.x2) : '', y: initial ? String(initial.y2) : '' },
    { px: null, py: null, x: '', y: '' },
  ])
  const [act, setAct] = useState(0)
  const cv = useRef<HTMLCanvasElement>(null)
  const W = 340, H = 190
  const k = img ? Math.min(W / img.naturalWidth, H / img.naturalHeight) : 1
  useEffect(() => {
    const c = cv.current; if (!c || !img) return
    const g = c.getContext('2d')!; c.width = W; c.height = H
    g.fillStyle = '#f3f0e6'; g.fillRect(0, 0, W, H)
    g.drawImage(img, 0, 0, img.naturalWidth * k, img.naturalHeight * k)
    rows.forEach((r, i) => {
      if (r.px == null || r.py == null) return
      const x = r.px * k, y = r.py * k
      g.strokeStyle = i === 2 ? '#14C4B4' : '#1667D9'; g.lineWidth = 2; g.beginPath(); g.arc(x, y, 6, 0, Math.PI * 2); g.stroke()
      g.fillStyle = g.strokeStyle; g.font = 'bold 12px sans-serif'; g.fillText(String(i + 1), x + 8, y - 6)
    })
  }, [img, rows, k])
  const gr: Partial<Georef> = { px1: rows[0].px ?? undefined, py1: rows[0].py ?? undefined, x1: docSo(rows[0].x) ?? undefined, y1: docSo(rows[0].y) ?? undefined,
    px2: rows[1].px ?? undefined, py2: rows[1].py ?? undefined, x2: docSo(rows[1].x) ?? undefined, y2: docSo(rows[1].y) ?? undefined }
  const r = nanAnh(gr)
  const dev = (() => {
    const c = rows[2]; const cx = docSo(c.x), cy = docSo(c.y)
    if (!r || c.px == null || c.py == null || cx == null || cy == null) return null
    const { ar, ai, br, bi } = sim(gr as Georef)
    const wx = ar * c.px - ai * -c.py + br, wy = ar * -c.py + ai * c.px + bi
    return Math.hypot(wx - cx, wy - cy)
  })()
  const setRow = (i: number, p: Partial<GrRow>) => setRows(rs => rs.map((x, j) => j === i ? { ...x, ...p } : x))
  return <Modal title={L.grTitle} onClose={onCancel} footer={<div className="actions">
    <button type="button" onClick={onCancel}>{L.cancel}</button>
    <button type="button" className="primary" disabled={!r} onClick={() => r && onApply(gr as Georef)}><Icon name="CircleCheck" size={16} /> {L.apply}</button></div>}>
    <div className="dv-dlg">
      <canvas ref={cv} className="dv-grcv" width={W} height={H} aria-label={L.pickOn}
        onClick={e => { if (!img) return; const b = e.currentTarget.getBoundingClientRect(); setRow(act, { px: Math.round((e.clientX - b.left) / k), py: Math.round((e.clientY - b.top) / k) }); setAct(a => Math.min(2, a + 1)) }} />
      <p className="muted small">{L.grHelp}</p>
      <table className="dv-grt"><thead><tr><th>{L.point}</th><th>{L.onImage}</th><th>{L.xm}</th><th>{L.ym}</th></tr></thead><tbody>
        {rows.map((x, i) => <tr key={i} className={act === i ? 'on' : ''} onClick={() => setAct(i)}>
          <td>{i < 2 ? i + 1 : L.check3}</td>
          <td className="mono small">{x.px != null ? `${soNhom(x.px)} ; ${soNhom(x.py ?? 0)}` : <span className="muted">{L.pickOn}</span>}</td>
          <td><input className="num" value={x.x} onChange={e => setRow(i, { x: e.target.value })} aria-label={`${L.xm} ${i + 1}`} /></td>
          <td><input className="num" value={x.y} onChange={e => setRow(i, { y: e.target.value })} aria-label={`${L.ym} ${i + 1}`} /></td></tr>)}
      </tbody></table>
      <p className="small">{L.ratio} <b>{r ? soNhom(r.mPerPx, 5) : '—'} m/px</b> · {L.rot} <b>{r ? `${soNhom(r.rotDeg, 2)}°` : '—'}</b></p>
      {dev != null ? <p className="small"><b>{L.dev(soNhom(dev, 3))}</b></p> : <p className="muted small">{L.grNote}</p>}
    </div>
  </Modal>
}

// ---------------------------------------------------------------- 7.5 – hộp 3: In · xuất PDF
export interface PrintOpts { scope: 'cur' | 'all' | 'pick'; picked: string[]; scale: number; paper: string; frame: boolean; values: boolean; table: boolean }
export function PrintDialog({ L, sheets, current, preview, defScale, busy, onCancel, onExport }: {
  L: Dict; sheets: Sheet[]; current: Sheet; preview: string | null; defScale: number; busy: string | null; onCancel: () => void; onExport: (o: PrintOpts) => void
}) {
  const [o, setO] = useState<PrintOpts>({ scope: 'cur', picked: [current.drawingId], scale: defScale, paper: 'A3', frame: true, values: true, table: false })
  const code = current.code ?? current.name
  const ok = o.scope !== 'pick' || o.picked.length > 0
  return <Modal title={L.printTitle} onClose={onCancel} footer={<div className="actions">
    <button type="button" onClick={onCancel}>{L.cancel}</button>
    <button type="button" className="primary" disabled={!ok || !!busy} onClick={() => onExport(o)}><Icon name="Download" size={16} /> {busy ?? L.pdf}</button></div>}>
    <div className="dv-dlg">
      <span className="field-label">{L.scope}</span>
      <div className="dv-radios">
        <label><input type="radio" checked={o.scope === 'cur'} onChange={() => setO({ ...o, scope: 'cur' })} /> {L.scopeCur(code)}</label>
        <label><input type="radio" checked={o.scope === 'all'} onChange={() => setO({ ...o, scope: 'all' })} /> {L.scopeAll(sheets.length)}</label>
        <label><input type="radio" checked={o.scope === 'pick'} onChange={() => setO({ ...o, scope: 'pick' })} /> {L.scopePick}</label>
      </div>
      {o.scope === 'pick' && <div className="dv-picklist">{sheets.map(s => <label key={s.drawingId} className="check small">
        <input type="checkbox" checked={o.picked.includes(s.drawingId)} onChange={e => setO({ ...o, picked: e.target.checked ? [...o.picked, s.drawingId] : o.picked.filter(x => x !== s.drawingId) })} />
        {[s.code, s.name].filter(Boolean).join(' · ')}</label>)}</div>}
      <div className="dv-grid2">
        <label><span className="field-label">{L.scaleL}</span><select value={o.scale} onChange={e => setO({ ...o, scale: Number(e.target.value) })}>
          {SCALES.map(s => <option key={s} value={s}>1:{soNhom(s)}</option>)}</select></label>
        <label><span className="field-label">{L.paper}</span><select value={o.paper} onChange={e => setO({ ...o, paper: e.target.value })}>
          {['A3', 'A4', 'A2', 'A1'].map(p => <option key={p} value={p}>{L.paperL(p)}</option>)}</select></label>
      </div>
      <label className="check small"><input type="checkbox" checked={o.frame} onChange={e => setO({ ...o, frame: e.target.checked })} /> {L.optFrame}</label>
      <label className="check small"><input type="checkbox" checked={o.values} onChange={e => setO({ ...o, values: e.target.checked })} /> {L.optValues}</label>
      <label className="check small"><input type="checkbox" checked={o.table} onChange={e => setO({ ...o, table: e.target.checked })} /> {L.optTable}</label>
      <div className="dv-preview">
        {preview ? <img src={preview} alt="" /> : <div className="muted small">…</div>}
        {o.frame && <div className="dv-preview-tb"><b>{[current.code, current.name, current.block].filter(Boolean).join(' · ')}</b><span>1:{soNhom(o.scale)} · {o.paper}</span></div>}
      </div>
      {o.scope !== 'cur' && <p className="muted small">{L.fitNote}</p>}
    </div>
  </Modal>
}

// ---------------------------------------------------------------- 7.4 – 35: Nhập tọa độ
export function CoordDialog({ L, code, section, x0, y0, note, onCancel, onSave, onError }: {
  L: Dict; code: string; section: boolean; x0: string; y0: string; note: boolean; onCancel: () => void; onSave: (x: number, y: number) => void; onError: (m: string) => void
}) {
  const [x, setX] = useState(x0), [y, setY] = useState(y0)
  return <Modal title={`${L.enterCoord} · ${code}`} onClose={onCancel} footer={<div className="actions">
    <button type="button" onClick={onCancel}>{L.cancel}</button>
    <button type="button" className="primary" onClick={() => {
      const xv = section ? docLyTrinh(x) : docSo(x), yv = docSo(y)
      if (xv == null || yv == null) { onError(L.badCoord); return }
      onSave(xv, yv)
    }}>{L.save}</button></div>}>
    <div className="dv-dlg dv-grid2">
      <label><span className="field-label">{section ? L.chainageIn : L.eX}</span><input className="num" value={x} onChange={e => setX(e.target.value)} /></label>
      <label><span className="field-label">{section ? L.elevIn : L.nY}</span><input className="num" value={y} onChange={e => setY(e.target.value)} /></label>
    </div>
    {note && !section && <p className="muted small">{L.writeSurveyNote}</p>}
  </Modal>
}

// ---------------------------------------------------------------- 7.4: quản lý tuyến quan trắc
export interface LineDraft { lineId: string | null; code: string; name: string; description: string; geom: string; origin: string; halfW: string }
export const geomText = (g: number[][] | null | undefined) => (g ?? []).map(p => `${p[0]}; ${p[1]}`).join('\n')

export function LinesDialog({ L, lines, sectionsOf, draft, setDraft, canDraw, onClose, onSave, onDelete, onDraw }: {
  L: Dict; lines: MLine[]; sectionsOf: (lineId: string) => number; draft: LineDraft | null; setDraft: (d: LineDraft | null) => void; canDraw: boolean
  onClose: () => void; onSave: (d: LineDraft, geometry: number[][]) => Promise<void>; onDelete: (l: MLine) => void; onDraw: (d: LineDraft) => void
}) {
  const [err, setErr] = useState<string | null>(null)
  const geom = draft ? docHinhHoc(draft.geom) : null
  return <Modal title={L.linesTitle} wide onClose={onClose} footer={draft ? <div className="actions">
    <button type="button" onClick={() => setDraft(null)}>{L.cancel}</button>
    <button type="button" className="primary" onClick={async () => { if (!geom) { setErr(L.badGeom); return } setErr(null); await onSave(draft, geom) }}><Icon name="Save" size={16} /> {L.save}</button></div>
    : <div className="actions"><button type="button" onClick={onClose}>{L.close}</button>
      <button type="button" className="primary" onClick={() => setDraft({ lineId: null, code: '', name: '', description: '', geom: '', origin: '0', halfW: '30' })}><Icon name="Plus" size={16} /> {L.newLine}</button></div>}>
    {!draft ? <div className="dv-dlg">
      {lines.length === 0 ? <p className="muted">{L.noLines}</p> : <table className="dv-lines"><thead><tr><th>{L.code}</th><th>{L.name}</th><th>{L.lineDesc}</th><th /><th /></tr></thead><tbody>
        {lines.map(l => <tr key={l.lineId}><td className="mono">{l.code}</td><td>{l.name}</td><td className="muted small">{l.description ?? ''}</td>
          <td className="small">{L.ptsN(l.geometry?.length ?? 0)} · {L.nSections(sectionsOf(l.lineId))}</td>
          <td className="actions"><button type="button" className="small link" onClick={() => setDraft({ lineId: l.lineId, code: l.code, name: l.name, description: l.description ?? '', geom: geomText(l.geometry),
            origin: String(l.chainageOrigin), halfW: String(l.sectionHalfWidth) })}>{L.editL}</button>
            <button type="button" className="small danger" onClick={() => onDelete(l)}>{L.delL}</button></td></tr>)}
      </tbody></table>}
    </div> : <div className="dv-dlg">
      <div className="dv-grid3">
        <label><span className="field-label">{L.code}</span><input value={draft.code} maxLength={40} placeholder="T1" onChange={e => setDraft({ ...draft, code: e.target.value })} /></label>
        <label><span className="field-label">{L.name}</span><input value={draft.name} maxLength={120} onChange={e => setDraft({ ...draft, name: e.target.value })} /></label>
        <label><span className="field-label">{L.lineDesc}</span><input value={draft.description} maxLength={500} onChange={e => setDraft({ ...draft, description: e.target.value })} /></label>
      </div>
      <label><span className="field-label">{L.lineGeom}</span><textarea rows={5} className="mono" value={draft.geom} onChange={e => setDraft({ ...draft, geom: e.target.value })} /></label>
      <div className="actions"><button type="button" className="small" disabled={!canDraw} title={canDraw ? undefined : L.needPlan} onClick={() => onDraw(draft)}><Icon name="Pencil" size={14} /> {L.drawOnPlan}</button>
        <span className="muted small">{geom ? L.ptsN(geom.length) : ''}</span></div>
      <div className="dv-grid2">
        <label><span className="field-label">{L.origin}</span><input className="num" value={draft.origin} onChange={e => setDraft({ ...draft, origin: e.target.value })} /></label>
        <label><span className="field-label">{L.halfW}</span><input className="num" value={draft.halfW} onChange={e => setDraft({ ...draft, halfW: e.target.value })} /></label>
      </div>
      {err && <p className="dv-rejected small">{err}</p>}
    </div>}
  </Modal>
}
