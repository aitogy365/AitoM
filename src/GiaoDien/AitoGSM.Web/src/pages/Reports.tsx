import { lazy, Suspense, useEffect, useMemo, useState } from 'react'
import { Icon } from '../icons'
import { api, ApiError, type Project, type ReportDoc, type ReportDraft, type ReportTemplate } from '../api'
import { askText, notify } from '../actions'
import { useSharedProject } from '../nav'
import { ErrorBox } from '../ui'
import { msg, tx, txLang, type MsgRef } from '../lang/tx'
import { so3 } from '../so'
import { BUOC_KY, buocKy, CACH_IN, DINH_DANG, khoangMacDinh, loiKhoang, loiSoDongIn, MAU_THANG, MAU_V3, mucMacDinh, MUC_V3, ngayTheoMui, NGON_NGU, SO_DONG_IN_MAC_DINH, TRANG_THAI, yeuCau } from '../baocao'

const TimeChart = lazy(() => import('../TimeChart').then(m => ({ default: m.TimeChart })))
const AnalysisChart = lazy(() => import('../AnalysisChart').then(m => ({ default: m.AnalysisChart })))
const STATUS: Record<string, MsgRef> = { KHONG_CO_DU_LIEU: msg('Không có dữ liệu (đã kiểm tra)'), KHONG_DAY_DU: msg('Dữ liệu không đầy đủ'), KHONG_TRUY_CAP: msg('Không truy cập được nguồn dữ liệu') }
/** Mẫu dự phòng khi máy chủ chưa có mẫu v3 (bản cũ) – tên theo hồ sơ. */
const MAU_NHAN: Record<string, MsgRef> = { DINH_KY_THANG: msg('Báo cáo quan trắc định kỳ (tháng)'), DINH_KY_QUY: msg('Báo cáo quan trắc định kỳ (quý)'), SU_KIEN: msg('Báo cáo sự kiện') }

const cell = (v: unknown) => v == null ? '' : typeof v === 'number' ? so3(v) : String(v)

/** Tải tệp từ API (POST hoặc GET) – lấy tên tệp theo Content-Disposition. Trả tên tệp + cỡ. */
async function download(url: string, init: RequestInit, fallback: string): Promise<{ name: string; size: number }> {
  const res = await fetch(url, { credentials: 'same-origin', ...init, headers: { 'Content-Type': 'application/json', 'X-Aito-Csrf': '1', ...(init.headers ?? {}) } })
  if (!res.ok) { const d = await res.json().catch(() => ({})); throw new ApiError(res.status, d?.code ?? `HTTP_${res.status}`, d?.detail ?? tx('Tạo tệp không thành công')) }
  const blob = await res.blob()
  if (blob.size === 0) throw new ApiError(500, 'RP-GENERATION', tx('Tệp rỗng'))
  const name = /filename\*?=(?:UTF-8'')?"?([^";]+)/.exec(res.headers.get('Content-Disposition') ?? '')?.[1]
  const a = document.createElement('a')
  a.href = URL.createObjectURL(blob); a.download = name ? decodeURIComponent(name) : fallback
  document.body.appendChild(a); a.click(); a.remove(); setTimeout(() => URL.revokeObjectURL(a.href), 5000)
  return { name: a.download, size: blob.size }
}
const downloadDraft = (r: { draftId: string; title: string; format: string }) =>
  download(`/api/v1/report-drafts/${r.draftId}/file`, { method: 'GET' }, `${r.title}.${r.format.toLowerCase()}`)

export interface ReportPreset {
  /** Cảm biến điền sẵn (vd. từ «Lập báo cáo» ở màn hình Dữ liệu) – báo cáo gồm các điểm đo của chúng (có ô bỏ chọn để lập cho toàn dự án). */
  presetMeasurements?: string[]
  /** Khoảng điền sẵn (ISO hoặc Date) – đổi sang ngày lịch theo múi giờ dự án; không có → kỳ trước đủ kỳ theo mẫu. */
  presetFrom?: string | Date
  presetTo?: string | Date
}

/**
 * GD-v3 3.3 (hồ sơ giao diện v3 trang 32–34): ngăn «Lập báo cáo» MỘT màn hình – Mẫu (tháng / quý / sự kiện) · Từ/Đến (mặc định kỳ trước đủ kỳ) ·
 * 5 mục nội dung · Ngôn ngữ · Định dạng (Word mặc định) · Trình tự ký Lập › Kiểm tra › Phê duyệt · «Tạo bản nháp» (bản ghi trạng thái Lập, tệp có dấu BẢN NHÁP).
 * Sau đó Gửi kiểm tra → Kiểm tra → Phê duyệt ở danh sách «Bản nháp và phê duyệt» (trang Báo cáo). onPreview: có thì hiện nút Xem trước.
 */
export function ReportPanel({ project, tz = 'Asia/Ho_Chi_Minh', presetMeasurements, presetFrom, presetTo, onCreated, onPreview }: ReportPreset & {
  project: string; tz?: string; onCreated?: (id: string) => void; onPreview?: (request: ReturnType<typeof yeuCau>) => void
}) {
  const [templates, setTemplates] = useState<ReportTemplate[] | null>(null)
  const [mau, setMau] = useState(MAU_THANG)
  const init = () => presetFrom && presetTo ? { from: ngayTheoMui(presetFrom, tz), to: ngayTheoMui(presetTo, tz) } : khoangMacDinh(MAU_THANG, new Date())
  const [range, setRange] = useState(init)
  const [muc, setMuc] = useState<string[]>(mucMacDinh)
  // TR-06: người lập tự chọn số dòng in + cách in của phụ lục số liệu gốc
  const [soDong, setSoDong] = useState(String(SO_DONG_IN_MAC_DINH))
  const [cachIn, setCachIn] = useState('DAU_KY')
  const [lang, setLang] = useState(txLang() === 'en' ? 'EN' : 'VI')
  const [fmt, setFmt] = useState('DOCX')
  const [onlyPreset, setOnlyPreset] = useState(!!presetMeasurements?.length)
  const [pointIds, setPointIds] = useState<string[] | null>(null)
  const [codes, setCodes] = useState<string[]>([])
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [made, setMade] = useState<ReportDraft | null>(null)

  useEffect(() => { api.reportTemplates().then(setTemplates, () => setTemplates([])) }, [])
  const key = (presetMeasurements ?? []).join(',')
  useEffect(() => {
    if (!presetMeasurements?.length) { setPointIds(null); return }
    api.dataMeasurements(project).then(ms => {
      const pick = ms.filter(m => presetMeasurements.includes(m.measurementId))
      setPointIds([...new Set(pick.map(m => m.pointId).filter((x): x is string => !!x))]); setCodes(pick.map(m => m.pointCode ?? m.code))
    }, () => setPointIds(null))
  }, [project, key]) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { setMade(null) }, [project])

  const list = useMemo(() => {
    const v3 = (templates ?? []).filter(t => MAU_V3.includes(t.code))
    return v3.length ? v3.map(t => ({ code: t.code, title: txLang() === 'en' && t.titleEn ? t.titleEn : t.title }))
      : MAU_V3.map(c => ({ code: c, title: tx(MAU_NHAN[c]) })) // máy chủ cũ – vẫn hiện đủ 3 mẫu theo hồ sơ
  }, [templates])
  const pickMau = (c: string) => { setMau(c); if (!(presetFrom && presetTo)) setRange(khoangMacDinh(c, new Date())) }
  const bad = loiKhoang(range.from, range.to)
  const soDongLoi = muc.includes('PHU_LUC') && cachIn !== 'TAT_CA' ? loiSoDongIn(soDong) : null
  const request = yeuCau({ mau, from: range.from, to: range.to, muc, lang, pointIds: onlyPreset ? pointIds : null, inChiTiet: { rows: Number(soDong), mode: cachIn } })
  const canMake = !bad && !soDongLoi && muc.length > 0 && !busy && !!project && !(onlyPreset && pointIds === null) // chờ tra điểm đo của cảm biến điền sẵn

  const create = async () => {
    setBusy(true); setError(null)
    try {
      const r = await api.submitReportDraft(project, { request, format: fmt, fileName: null, a3: false, toc: true, pageNumbers: true })
      const rows = await api.reportDrafts(project).catch(() => [] as ReportDraft[])
      setMade(rows.find(x => x.draftId === r.draftId) ?? null)
      notify(tx('Đã tạo bản nháp – trạng thái «Lập». Gửi kiểm tra khi xong.'))
      onCreated?.(r.draftId)
    } catch (e) { setError(e) } finally { setBusy(false) }
  }
  const send = async () => {
    if (!made) return
    try {
      await api.sendReportDraft(made.draftId)
      const rows = await api.reportDrafts(project); setMade(rows.find(x => x.draftId === made.draftId) ?? null)
      notify(tx('Đã gửi kiểm tra.')); onCreated?.(made.draftId)
    } catch (e) { setError(e) }
  }
  const step = buocKy(made?.status)

  return <section className="card rp3">
    <h3>{tx('Lập báo cáo')}</h3>
    <label>{tx('Mẫu báo cáo')}<select value={mau} onChange={e => pickMau(e.target.value)}>{list.map(t => <option key={t.code} value={t.code}>{t.title}</option>)}</select></label>
    <div className="rp3-2">
      <label>{tx('Từ ngày')}<input type="date" value={range.from} max={range.to || undefined} onChange={e => setRange(r => ({ ...r, from: e.target.value }))} /></label>
      <label>{tx('Đến ngày')}<input type="date" value={range.to} min={range.from || undefined} onChange={e => setRange(r => ({ ...r, to: e.target.value }))} /></label>
    </div>
    {bad && <p className="alert warn small">{tx(bad)}</p>}
    {!!presetMeasurements?.length && <label className="check small"><input type="checkbox" checked={onlyPreset} onChange={e => setOnlyPreset(e.target.checked)} />
      {' '}{tx('Chỉ cảm biến đã chọn ({a})', { a: codes.join(', ') || presetMeasurements.length })}</label>}
    <fieldset className="rp3-muc"><legend>{tx('Nội dung')}</legend>
      {MUC_V3.map(m => <label key={m.id} className="check"><input type="checkbox" checked={muc.includes(m.id)}
        onChange={e => setMuc(e.target.checked ? MUC_V3.filter(x => x.id === m.id || muc.includes(x.id)).map(x => x.id) : muc.filter(x => x !== m.id))} /> {tx(m.nhan)}</label>)}
      {muc.length === 0 && <p className="alert warn small">{tx('Chọn ít nhất một nội dung.')}</p>}
    </fieldset>
    {muc.includes('PHU_LUC') && <div className="rp3-2">
      <label>{tx('Cách in số liệu gốc')}<select value={cachIn} onChange={e => setCachIn(e.target.value)}>{CACH_IN.map(([v, l]) => <option key={v} value={v}>{tx(l)}</option>)}</select></label>
      <label>{tx('Số dòng in mỗi cảm biến')}<input type="number" min={1} step={1} value={soDong} disabled={cachIn === 'TAT_CA'} onChange={e => setSoDong(e.target.value)} /></label>
    </div>}
    {soDongLoi && <p className="alert warn small">{tx(soDongLoi)}</p>}
    <div className="rp3-2">
      <label>{tx('Ngôn ngữ')}<select value={lang} onChange={e => setLang(e.target.value)}>{NGON_NGU.map(([v, l]) => <option key={v} value={v}>{tx(l)}</option>)}</select></label>
      <label>{tx('Định dạng')}<select value={fmt} onChange={e => setFmt(e.target.value)}>{DINH_DANG.map(([v, l]) => <option key={v} value={v}>{tx(l)}</option>)}</select></label>
    </div>
    <div className="rp3-sign">
      <div className="rp3-signh">{tx('Trình tự ký')}</div>
      <ol className="rp3-steps">{BUOC_KY.map((b, i) => <li key={i} className={i === step ? 'on' : i < step ? 'done' : ''}>{tx(b)}</li>)}</ol>
      <p className="muted small">{tx('Bản xuất trước khi phê duyệt mang dấu “BẢN NHÁP”.')}</p>
    </div>
    <ErrorBox error={error} />
    <button type="button" className="primary rp3-make" disabled={!canMake} onClick={() => void create()}><Icon name="FilePenLine" />{busy ? tx('Đang tạo…') : tx('Tạo bản nháp')}</button>
    {onPreview && <button type="button" className="rp3-make" disabled={!canMake} onClick={() => onPreview(request)}><Icon name="Eye" />{tx('Xem trước')}</button>}
    {made && <div className="rp3-made small">
      <span className={'tag ' + (TRANG_THAI[made.status]?.[0] ?? '')}>{tx(TRANG_THAI[made.status]?.[1] ?? msg('Lập'))}</span> {made.title} · {made.periodLabel}
      <div className="actions left">
        <button type="button" className="small" onClick={() => void downloadDraft(made).catch(setError)}><Icon name="Download" size={14} />{tx('Tải bản nháp')}</button>
        {made.canSubmit && <button type="button" className="small" onClick={() => void send()}><Icon name="Send" size={14} />{tx('Gửi kiểm tra')}</button>}
      </div>
    </div>}
  </section>
}

/**
 * Báo cáo (trang riêng du-lieu/bao-cao – vẫn hoạt động): GD-v3 3.3 một màn hình – ngăn «Lập báo cáo» bên phải; bên trái xem trước + danh sách
 * «Bản nháp và phê duyệt» (Gửi kiểm tra · Kiểm tra · Phê duyệt · Trả lại · Tải). Thay quy trình 5 bước cũ (cùng máy chủ, cùng mốc chốt số liệu).
 */
export function ReportsPage({ admin = false, presetMeasurements, presetFrom, presetTo }: { admin?: boolean } & ReportPreset) {
  const [projects, setProjects] = useState<Project[] | null>(null)
  const [project, setProject] = useSharedProject()
  const [doc, setDoc] = useState<ReportDoc | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [ver, setVer] = useState(0)
  useEffect(() => { api.projects().then(p => { setProjects(p); if (!p.some(x => x.projectId === project) && p[0]) setProject(p[0].projectId) }, setError) }, []) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { setDoc(null) }, [project])
  const tz = projects?.find(p => p.projectId === project)?.timezone ?? 'Asia/Ho_Chi_Minh'
  const preview = async (request: ReturnType<typeof yeuCau>) => {
    setBusy(true); setError(null)
    try { setDoc(await api.reportPreview(project, request)) } catch (e) { setError(e) } finally { setBusy(false) }
  }
  if (!project) return <ErrorBox error={error} />
  return <div className="rp3-page">
    <div className="rp3-left">
      <ErrorBox error={error} />
      <DraftList key={project + ver} project={project} admin={admin} />
      {busy && !doc && <section className="card"><p className="muted">{tx('Đang lập bản xem trước…')}</p></section>}
      {doc && <Preview doc={doc} />}
      {!doc && !busy && <section className="card"><p className="muted small">{tx('Chọn mẫu, khoảng thời gian và nội dung ở ngăn «Lập báo cáo», rồi bấm «Tạo bản nháp». Bấm «Xem trước» để xem nội dung trước khi tạo.')}</p></section>}
    </div>
    <ReportPanel key={project} project={project} tz={tz} presetMeasurements={presetMeasurements} presetFrom={presetFrom} presetTo={presetTo}
      onCreated={() => setVer(v => v + 1)} onPreview={r => void preview(r)} />
  </div>
}

function Preview({ doc }: { doc: ReportDoc }) {
  return <section className="card report-preview">
    <div className="toolbar"><span className="muted small grow">{tx('Số liệu đến')} {new Date(doc.period.cutoffUtc).toLocaleString()}{doc.period.complete ? tx(' (hết kỳ)') : tx(' · kỳ chưa kết thúc')} {tx('· chốt dữ liệu lúc')} {new Date(doc.dataAsOf).toLocaleString()}</span></div>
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
  </section>
}

/** GD-v3 3.3: danh sách bản nháp – trình tự ký Lập › Kiểm tra › Phê duyệt. Lệnh hiện theo quyền máy chủ trả về (canSubmit / canCheck / canApprove / canReject). */
function DraftList({ project, admin }: { project: string; admin: boolean }) {
  const [rows, setRows] = useState<ReportDraft[] | null>(null)
  const [error, setError] = useState<unknown>(null)
  const load = async () => { try { setRows(await api.reportDrafts(project)) } catch (e) { setError(e) } }
  useEffect(() => { void load() }, []) // eslint-disable-line react-hooks/exhaustive-deps
  const act = async (f: () => Promise<unknown>, ok: string) => { try { await f(); notify(ok); await load() } catch (e) { setError(e) } }
  if (!rows || rows.length === 0) return error ? <ErrorBox error={error} /> : null
  const fmt = (s: string | null | undefined) => s ? new Date(s).toLocaleString() : ''
  return <section className="card">
    <h3><Icon name="ClipboardList" />{tx('Bản nháp và phê duyệt')}</h3>
    <ErrorBox error={error} />
    <div className="scroll"><table className="grid small">
      <thead><tr><th>{tx('Báo cáo')}</th><th>{tx('Kỳ')}</th><th>{tx('Người lập')}</th><th>{tx('Trạng thái')}</th><th>{tx('Người kiểm tra')}</th><th>{tx('Người duyệt')}</th><th /></tr></thead>
      <tbody>{rows.map(r => { const st = TRANG_THAI[r.status] ?? ['', msg('Lập')]
        return <tr key={r.draftId}>
          <td>{r.title} <span className="muted">({r.format})</span></td><td>{r.periodLabel}</td>
          <td>{r.createdByName ?? '—'}<div className="muted small">{fmt(r.createdAt)}</div></td>
          <td><span className={'tag ' + st[0]}>{tx(st[1])}</span>{r.rejectReason && <div className="muted small">{tx('Lý do: {a}', { a: r.rejectReason })}</div>}</td>
          <td>{r.checkedByName ?? ''}<div className="muted small">{fmt(r.checkedAt)}</div></td>
          <td>{r.approvedByName ?? ''}<div className="muted small">{fmt(r.approvedAt)}</div></td>
          <td className="nowrap">
            <button className="small" onClick={() => void downloadDraft(r).catch(setError)}><Icon name="Download" size={14} />{tx('Tải')}</button>
            {r.canSubmit && <button className="small" onClick={() => void act(() => api.sendReportDraft(r.draftId), tx('Đã gửi kiểm tra.'))}><Icon name="Send" size={14} />{r.status === 'REJECTED' ? tx('Gửi lại') : tx('Gửi kiểm tra')}</button>}
            {r.canCheck && <button className="small primary" onClick={() => void act(() => api.checkReportDraft(r.draftId), tx('Đã kiểm tra – chờ phê duyệt.'))}><Icon name="CheckCheck" size={14} />{tx('Kiểm tra')}</button>}
            {r.canApprove && <button className="small primary" onClick={() => void act(() => api.approveReportDraft(r.draftId), tx('Đã phê duyệt báo cáo.'))}>{tx('Phê duyệt')}</button>}
            {(r.canReject ?? (admin && (r.status === 'PENDING' || r.status === 'CHECKED'))) && <button className="small" onClick={async () => { const why = await askText(tx('Lý do trả lại'), { okLabel: tx('Trả lại') }); if (why?.trim()) await act(() => api.rejectReportDraft(r.draftId, why.trim()), tx('Đã trả lại bản nháp.')) }}>{tx('Trả lại')}</button>}
          </td></tr> })}</tbody>
    </table></div>
    {admin && <p className="muted small">{tx('Người kiểm tra và người duyệt phải khác người lập.')}</p>}
  </section>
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
    case 'chart': {
      const extra = b.extra ?? []
      const pts = (p: { t: string; v: number | null }[]) => p.map(x => ({ t: x.t, v: x.v, q: 'GOOD', flags: [], inc: true }))
      return <>
        <h4>{b.title} ({b.unit})</h4>
        {/* GD-v3 3.3 «Biểu đồ theo nhóm»: nhiều chuỗi cùng nhóm đại lượng trên một biểu đồ */}
        <Suspense fallback={<div className="chart" />}>{extra.length === 0
          ? <TimeChart points={b.points.map(p => ({ t: p.t, v: p.v }))} unit={b.unit} tz={tz} label={b.seriesLabel} />
          : <AnalysisChart tz={tz} series={[{ label: b.seriesLabel, unit: b.unit, points: pts(b.points), gaps: [] }, ...extra.map(e => ({ label: e.label, unit: b.unit, points: pts(e.points), gaps: [], dashed: e.dashed }))]} />}
        </Suspense>
        {b.note && <p className="muted small">{b.note}</p>}
      </>
    }
  }
}
