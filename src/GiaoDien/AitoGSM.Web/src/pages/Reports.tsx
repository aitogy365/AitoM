import { lazy, Suspense, useEffect, useMemo, useState } from 'react'
import { Icon } from '../icons'
import { api, ApiError, type Project, type ReportDoc, type ReportTemplate } from '../api'
import { useSharedProject } from '../nav'
import { ErrorBox, Ico } from '../ui'
import { msg, tx, type MsgRef } from '../lang/tx'
import { so3 } from '../so'

const TimeChart = lazy(() => import('../TimeChart').then(m => ({ default: m.TimeChart })))
const STEPS = [msg('Chọn mẫu'), msg('Chọn khoảng thời gian'), msg('Chọn nội dung'), msg('Xem trước'), msg('Xuất báo cáo')]
const PERIODS: [string, MsgRef][] = [['DAY', msg('Ngày')], ['WEEK', msg('Tuần')], ['MONTH', msg('Tháng')], ['QUARTER', msg('Quý')], ['YEAR', msg('Năm')], ['CUSTOM', msg('Tùy chọn')]]
const LEVELS: [string, MsgRef][] = [['BRIEF', msg('Ngắn gọn')], ['STANDARD', msg('Tiêu chuẩn')], ['FULL', msg('Đầy đủ')]]
const STATUS: Record<string, MsgRef> = { KHONG_CO_DU_LIEU: msg('Không có dữ liệu (đã kiểm tra)'), KHONG_DAY_DU: msg('Dữ liệu không đầy đủ'), KHONG_TRUY_CAP: msg('Không truy cập được nguồn dữ liệu') }

function today() { const d = new Date(); return new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 10) }
const cell = (v: unknown) => v == null ? '' : typeof v === 'number' ? so3(v) : String(v)

/**
 * Báo cáo (Reporting R01) – đúng quy trình 5 bước đã duyệt: Chọn mẫu → Chọn khoảng thời gian → Chọn nội dung → Xem trước → Xuất báo cáo.
 * Xem trước và tệp xuất dùng CÙNG nội dung và CÙNG thời điểm chốt dữ liệu. Không có bước phê duyệt/phiên bản riêng.
 */
export function ReportsPage() {
  const [projects, setProjects] = useState<Project[] | null>(null)
  const [project, setProject] = useSharedProject()
  const [templates, setTemplates] = useState<ReportTemplate[]>([])
  const [step, setStep] = useState(0)
  const [template, setTemplate] = useState('')
  const [ptype, setPtype] = useState('MONTH')
  const [anchor, setAnchor] = useState(today())
  const [to, setTo] = useState(today())
  const [compare, setCompare] = useState(false)
  const [scopeAll, setScopeAll] = useState(true)
  const [points, setPoints] = useState<{ pointId: string; code: string; name: string }[]>([])
  const [picked, setPicked] = useState<string[]>([])
  const [sections, setSections] = useState<string[]>([])
  const [level, setLevel] = useState('STANDARD')
  const [doc, setDoc] = useState<ReportDoc | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [format, setFormat] = useState('PDF')
  const [fileName, setFileName] = useState('')
  const [a3, setA3] = useState(false)
  const [toc, setToc] = useState(true)
  const [pageNo, setPageNo] = useState(true)
  const [done, setDone] = useState<string | null>(null)

  useEffect(() => { api.projects().then(p => { setProjects(p); if (!p.some(x => x.projectId === project) && p[0]) setProject(p[0].projectId) }, setError) }, []) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => {
    api.reportTemplates().then(t => { setTemplates(t); if (t[0]) { setTemplate(t[0].code); setSections(t[0].sections.filter(s => s.default).map(s => s.id)) } }, setError)
  }, [])
  useEffect(() => {
    if (!project) return
    api.pointSummary(project).then(p => setPoints(p.map(x => ({ pointId: x.pointId, code: x.code, name: x.name }))), () => setPoints([]))
    setDoc(null)
  }, [project])
  // Đổi lựa chọn sau khi xem trước → bản xem trước cũ không còn đúng (RP-STALE-PREVIEW)
  const config = JSON.stringify([project, template, ptype, anchor, to, compare, scopeAll, picked, sections, level])
  useEffect(() => { setDoc(null); setDone(null) }, [config])

  const tpl = templates.find(t => t.code === template)
  const request = useMemo(() => ({
    template, periodType: ptype, anchor: ptype === 'CUSTOM' ? anchor : anchor, to: ptype === 'CUSTOM' ? to : null,
    pointIds: scopeAll ? null : picked, sections, level, comparePrevious: compare, cutoff: doc?.dataAsOf ?? null,
  }), [template, ptype, anchor, to, scopeAll, picked, sections, level, compare, doc])
  const canNext = [!!template, ptype !== 'CUSTOM' || anchor <= to, sections.some(s => s !== 'THONG_TIN_CHUNG') && (scopeAll || picked.length > 0), !!doc, true][step]

  const preview = async () => {
    setBusy(true); setError(null)
    try { const d = await api.reportPreview(project, { ...request, cutoff: null }); setDoc(d); setFileName(`AitoGSM_${d.projectCode}_BaoCaoTongHop_${d.period.startLocal.slice(0, 7)}`) }
    catch (e) { setError(e) } finally { setBusy(false) }
  }
  useEffect(() => { if (step === 3 && !doc && !busy) void preview() }, [step, doc]) // eslint-disable-line react-hooks/exhaustive-deps

  const exportFile = async (draft = false) => {
    setBusy(true); setError(null); setDone(null)
    try {
      const res = await fetch(`/api/v1/projects/${project}/reports/export`, {
        method: 'POST', credentials: 'same-origin', headers: { 'Content-Type': 'application/json', 'X-Aito-Csrf': '1' },
        body: JSON.stringify({ request, format, fileName, a3, toc, pageNumbers: pageNo, draft }),
      })
      if (!res.ok) { const d = await res.json().catch(() => ({})); throw new ApiError(res.status, d?.code ?? `HTTP_${res.status}`, d?.detail ?? tx('Tạo tệp không thành công')) }
      const blob = await res.blob()
      if (blob.size === 0) throw new ApiError(500, 'RP-GENERATION', tx('Tệp rỗng'))
      const name = /filename\*?=(?:UTF-8'')?"?([^";]+)/.exec(res.headers.get('Content-Disposition') ?? '')?.[1]
      const a = document.createElement('a')
      a.href = URL.createObjectURL(blob); a.download = name ? decodeURIComponent(name) : `${fileName}.${format.toLowerCase()}`
      document.body.appendChild(a); a.click(); a.remove(); setTimeout(() => URL.revokeObjectURL(a.href), 5000)
      setDone(tx('Đã tạo {a} ({b} KB).', { a: a.download, b: (blob.size / 1024).toFixed(0) }))
    } catch (e) { setError(e) } finally { setBusy(false) }
  }

  return (
    <>
      <div className="toolbar">
        {projects && projects.length > 1 && <label className="inline">{tx('Dự án')}<select value={project} onChange={e => setProject(e.target.value)}>
          {projects.map(p => <option key={p.projectId} value={p.projectId}>{p.code} – {p.name}</option>)}</select></label>}
      </div>
      <ol className="steps">{STEPS.map((s, i) => <li key={i} className={i === step ? 'on' : i < step ? 'done' : ''}>
        <button type="button" disabled={i > step && !(i === step + 1 && canNext)} onClick={() => setStep(i)}>{i + 1}. {tx(s)}</button></li>)}</ol>
      <ErrorBox error={error} />

      {step === 0 && <section className="card"><fieldset><legend><Ico name="formula" />{tx('Mẫu báo cáo')}</legend>
        {templates.map(t => <label key={t.code} className="check big"><input type="radio" checked={template === t.code} onChange={() => setTemplate(t.code)} /> <b>{t.title}</b>
          <span className="muted small"> {tx('· xuất {a}', { a: t.formats.join(', ') })}</span></label>)}
      </fieldset></section>}

      {step === 1 && <section className="card"><fieldset><legend><Ico name="zero" />{tx('Kỳ báo cáo')}</legend>
        <div className="toolbar">{PERIODS.map(([v, l]) => <label key={v} className="inline check"><input type="radio" checked={ptype === v} onChange={() => setPtype(v)} /> {tx(l)}</label>)}</div>
        <div className="form-grid">
          <label>{ptype === 'CUSTOM' ? tx('Từ ngày') : tx('Ngày bất kỳ trong kỳ')}<input type="date" value={anchor} onChange={e => setAnchor(e.target.value)} /></label>
          {ptype === 'CUSTOM' && <label>{tx('Đến ngày (bao gồm)')}<input type="date" value={to} min={anchor} onChange={e => setTo(e.target.value)} /></label>}
        </div>
        {ptype === 'CUSTOM' && anchor > to && <div className="alert err">{tx('Từ ngày không được sau Đến ngày.')}</div>}
        <label className="check"><input type="checkbox" checked={compare} onChange={e => setCompare(e.target.checked)} /> {tx('So sánh với kỳ liền trước')}</label>
        <p className="hint">{tx('Tuần bắt đầu Thứ Hai. Kỳ tính theo múi giờ dự án; kỳ chưa kết thúc chỉ tổng hợp đến thời điểm chốt dữ liệu.')}</p>
      </fieldset></section>}

      {step === 2 && <section className="card">
        <fieldset><legend><Ico name="pin" />{tx('Phạm vi')}</legend>
        <label className="check"><input type="radio" checked={scopeAll} onChange={() => setScopeAll(true)} /> {tx('Toàn bộ điểm quan trắc của dự án')}</label>
        <label className="check"><input type="radio" checked={!scopeAll} onChange={() => setScopeAll(false)} /> {tx('Chọn điểm')}</label>
        {!scopeAll && <div className="toolbar wrap">{points.map(p => <label key={p.pointId} className="inline check"><input type="checkbox" checked={picked.includes(p.pointId)}
          onChange={e => setPicked(e.target.checked ? [...picked, p.pointId] : picked.filter(x => x !== p.pointId))} /> {p.code}</label>)}
          {points.length === 0 && <span className="muted">{tx('Dự án chưa có điểm quan trắc.')}</span>}</div>}
        </fieldset>
        <fieldset><legend><Ico name="coef" />{tx('Nội dung')}</legend>
        {tpl?.sections.map(s => <label key={s.id} className="check"><input type="checkbox" disabled={s.required} checked={s.required || sections.includes(s.id)}
          onChange={e => setSections(e.target.checked ? [...sections, s.id] : sections.filter(x => x !== s.id))} /> {s.title}{s.required && <span className="muted small"> {tx('(bắt buộc)')}</span>}{!s.default && <span className="muted small"> {tx('(tùy chọn)')}</span>}</label>)}
        {!sections.some(s => s !== 'THONG_TIN_CHUNG') && <div className="alert warn">{tx('Chọn ít nhất một nội dung ngoài Thông tin chung.')}</div>}
        </fieldset>
        <fieldset><legend><Ico name="info" />{tx('Mức trình bày')}</legend>
        <div className="toolbar">{LEVELS.map(([v, l]) => <label key={v} className="inline check"><input type="radio" checked={level === v} onChange={() => setLevel(v)} /> {tx(l)}</label>)}</div>
        </fieldset>
      </section>}

      {step === 3 && <section className="card report-preview">
        {busy && !doc && <p className="muted">{tx('Đang lập bản xem trước…')}</p>}
        {doc && <>
          <div className="toolbar"><span className="muted small grow">{tx('Số liệu đến')} {new Date(doc.period.cutoffUtc).toLocaleString()}{doc.period.complete ? tx(' (hết kỳ)') : tx(' · kỳ chưa kết thúc')} {tx('· chốt dữ liệu lúc')} {new Date(doc.dataAsOf).toLocaleString()}</span>
            <button type="button" className="small" disabled={busy} onClick={() => { setDoc(null) }}>{tx('Làm mới dữ liệu')}</button></div>
          <nav className="toc small">{doc.sections.map((s, i) => <a key={s.id} href={`#bc-${s.id}`} onClick={e => { e.preventDefault(); document.getElementById(`bc-${s.id}`)?.scrollIntoView() }}>{i + 1}. {s.title}</a>)}</nav>
          <article className="page">
            <h2>{doc.templateTitle}</h2>
            <p><b>{doc.projectCode} – {doc.projectName}</b>{doc.customerName && <> · {doc.customerName}</>}</p>
            <p>{doc.period.label}</p>
            {doc.warnings.map(w => <div key={w} className="alert warn">{w}</div>)}
            {doc.sections.map((s, i) => <section key={s.id} id={`bc-${s.id}`}>
              <h3>{i + 1}. {s.title}</h3>
              {STATUS[s.status] && <p className="muted small"><i>{tx(STATUS[s.status])}</i></p>}
              {s.blocks.map((b, j) => <Block key={j} b={b} tz={doc.period.timeZone} />)}
            </section>)}
          </article>
        </>}
      </section>}

      {step === 4 && <section className="card">
        <div className="toolbar">{['PDF', 'DOCX', 'XLSX'].filter(f => tpl?.formats.includes(f)).map(f => <label key={f} className="inline check">
          <input type="radio" checked={format === f} onChange={() => setFormat(f)} /> {f === 'DOCX' ? 'Word' : f === 'XLSX' ? 'Excel' : 'PDF'}</label>)}</div>
        <label>{tx('Tên tệp')}<input value={fileName} maxLength={120} onChange={e => setFileName(e.target.value)} /></label>
        {format !== 'XLSX' && <details><summary className="small">{tx('Tùy chọn trình bày')}</summary>
          <div className="toolbar"><label className="inline check"><input type="checkbox" checked={a3} onChange={e => setA3(e.target.checked)} /> {tx('Khổ A3')}</label>
            <label className="inline check"><input type="checkbox" checked={toc} onChange={e => setToc(e.target.checked)} /> {tx('Mục lục')}</label>
            {format === 'PDF' && <label className="inline check"><input type="checkbox" checked={pageNo} onChange={e => setPageNo(e.target.checked)} /> {tx('Số trang')}</label>}</div></details>}
        {!doc && <div className="alert warn">{tx('Lựa chọn đã thay đổi – quay lại bước Xem trước để chốt dữ liệu trước khi xuất.')}</div>}
        {done && <div className="alert ok">✓ {done}</div>}
        {/* GD-4 (hồ sơ v3 – 3.3, 37): «Tạo bản nháp» là nút chính – tệp có dấu BẢN NHÁP; xuất bản chính thức là lệnh phụ */}
        <div className="actions left"><button className="primary" disabled={busy || !doc || !fileName.trim()} onClick={() => void exportFile(true)}><Icon name="FilePenLine" />{busy ? tx('Đang tạo tệp…') : tx('Tạo bản nháp')}</button>
          <button type="button" disabled={busy || !doc || !fileName.trim()} onClick={() => void exportFile(false)}>{tx('Xuất báo cáo')}</button></div>
      </section>}

      <div className="actions">
        {step > 0 && <button type="button" onClick={() => setStep(step - 1)}>{tx('Quay lại')}</button>}
        {step < 4 && <button type="button" className="primary" disabled={!canNext} onClick={() => setStep(step + 1)}>{tx('Tiếp theo')}</button>}
      </div>
    </>
  )
}

function Block({ b, tz }: { b: ReportDoc['sections'][number]['blocks'][number]; tz: string }) {
  switch (b.type) {
    case 'p': return <p className={b.kind === 'normal' ? undefined : b.kind === 'expert' ? 'alert warn' : 'muted'}>{b.kind === 'expert' && '▲ '}{b.text}</p>
    case 'kv': return <dl>{b.rows.map(r => <div key={r.key} className="kv"><dt>{r.key}</dt><dd>{r.value}</dd></div>)}</dl>
    case 'table': return <>
      {b.title && <h4>{b.title}</h4>}
      <div className="scroll-x"><table className="grid small"><thead><tr>{b.columns.map((c, i) => <th key={i} className={b.numeric.includes(i) ? 'num' : undefined}>{c}</th>)}</tr></thead>
        <tbody>{b.rows.map((r, i) => <tr key={i}>{r.map((v, j) => <td key={j} className={b.numeric.includes(j) ? 'num mono' : undefined}>{cell(v)}</td>)}</tr>)}</tbody></table></div>
      {b.note && <p className="muted small">{b.note}</p>}
    </>
    case 'chart': return <>
      <h4>{b.title} ({b.unit})</h4>
      <Suspense fallback={<div className="chart" />}><TimeChart points={b.points.map(p => ({ t: p.t, v: p.v }))} unit={b.unit} tz={tz} label={b.seriesLabel} /></Suspense>
      {b.note && <p className="muted small">{b.note}</p>}
    </>
  }
}
