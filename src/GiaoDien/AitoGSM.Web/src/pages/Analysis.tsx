import { lazy, Suspense, useEffect, useState } from 'react'
import { api, type AnalysisRunData, type AnomalyCaseItem, type MeasurementDef, type Project } from '../api'
import { useSharedProject } from '../nav'
import type { ASeries } from '../AnalysisChart'
import { ErrorBox, Ico, Modal, NumField } from '../ui'
import { DeleteButton, notify } from '../actions'
import { msg, tx, type MsgRef, txOr } from '../lang/tx'
import { soDo } from '../so'
import { Icon } from '../icons'
import { gioNgan, ketLuan, nhanKhoang, PHAN_LOAI, PHAN_LOAI_NHAN, theGai, theKet, theMat, theXuThe, tomTat, type PhanLoai } from '../phantich'
import { ReportPanel, type ReportPreset } from './Reports'

const AnalysisChart = lazy(() => import('../AnalysisChart').then(m => ({ default: m.AnalysisChart })))
const RANGES: [MsgRef, number][] = [[msg('24 giờ'), 1], [msg('7 ngày'), 7], [msg('30 ngày'), 30], [msg('90 ngày'), 90], [msg('1 năm'), 365]]
export const KIND: Record<string, MsgRef> = { OUTLIER: msg('Điểm lệch'), CHANGE: msg('Bước nhảy'), STUCK: msg('Kẹt số'), GAP: msg('Khoảng thiếu') }
export const CLS: Record<string, MsgRef> = {
  CAN_XAC_MINH: msg('Cần xác minh'), LOI_THIET_BI: msg('Lỗi thiết bị/hệ thống'), DAO_DONG_BINH_THUONG: msg('Nhiễu/dao động bình thường'),
  UNG_XU_THAT_GIAI_THICH_DUOC: msg('Ứng xử thật – giải thích được'), UNG_XU_THAT_CHUA_GIAI_THICH_DUOC: msg('Ứng xử thật – chưa giải thích được'),
}
/** Thống kê không có đơn vị đo (Z, p, độ lớn mục xem xét): 3 số lẻ. Giá trị có đơn vị: soDo (GD-1). */
export const n4 = (v: number | null | undefined) => soDo(v)

/**
 * Phân tích (ANA-R01): hai thẻ dùng CHUNG một lựa chọn (dự án, cảm biến, khoảng thời gian) – ANA-SRS-051.
 * Kết quả là chứng cứ tham khảo; mọi nghi vấn mặc định "Cần xác minh", không phải cảnh báo an toàn.
 */
export function AnalysisPage({ admin }: { admin: boolean }) {
  const [projects, setProjects] = useState<Project[] | null>(null)
  const [project, setProject] = useSharedProject()
  const [meas, setMeas] = useState<MeasurementDef[]>([])
  const [a, setA] = useState('')
  const [b, setB] = useState('')
  const [days, setDays] = useState(7)
  const [tab, setTab] = useState<'bd' | 'xt'>('bd')
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { api.projects().then(p => { setProjects(p); if (!p.some(x => x.projectId === project) && p[0]) setProject(p[0].projectId) }, setError) }, []) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => {
    if (!project) return
    api.measurements(project).then(m => { setMeas(m); setA(m[0]?.measurementId ?? ''); setB('') }, setError)
  }, [project])
  const to = new Date(); to.setSeconds(0, 0)
  const from = new Date(to.getTime() - days * 86400000)
  const tz = projects?.find(p => p.projectId === project)?.timezone ?? 'Asia/Ho_Chi_Minh'
  return (
    <>
      <div className="toolbar">
        {/* GD-3 (hồ sơ v3 – khung 01): dự án chọn ở thanh trên cùng, dùng chung mọi trang */}
        <label className="inline">{tx('Cảm biến')}<select value={a} onChange={e => setA(e.target.value)}>{meas.map(m => <option key={m.measurementId} value={m.measurementId}>{m.code}</option>)}</select></label>
        <label className="inline">{tx('Khoảng')}<select value={days} onChange={e => setDays(Number(e.target.value))}>{RANGES.map(([l, d]) => <option key={d} value={d}>{tx(l)}</option>)}</select></label>
      </div>
      <div className="tabs">
        <button type="button" className={tab === 'bd' ? 'on' : ''} onClick={() => setTab('bd')}>{tx('Biểu đồ & So sánh')}</button>
        <button type="button" className={tab === 'xt' ? 'on' : ''} onClick={() => setTab('xt')}>{tx('Xu thế & Bất thường')}</button>
      </div>
      <ErrorBox error={error} />
      {meas.length === 0 && <section className="card"><p className="muted">{tx('Dự án chưa có cảm biến.')}</p></section>}
      {a && tab === 'bd' && <ChartTab project={project} a={a} b={b} setB={setB} meas={meas} from={from} to={to} tz={tz} />}
      {a && tab === 'xt' && <TrendTab project={project} m={a} code={meas.find(x => x.measurementId === a)?.code ?? ''} from={from} to={to} admin={admin} tz={tz} />}
    </>
  )
}

function ChartTab({ project, a, b, setB, meas, from, to, tz }: { project: string; a: string; b: string; setB: (v: string) => void; meas: MeasurementDef[]; from: Date; to: Date; tz: string }) {
  const [series, setSeries] = useState<ASeries[] | null>(null)
  const [info, setInfo] = useState<string>('')
  const [error, setError] = useState<unknown>(null)
  const key = `${a}|${b}|${from.toISOString()}`
  useEffect(() => {
    setSeries(null); setError(null)
    Promise.all([a, b].filter(Boolean).map(id => api.analyticsSeries(project, id, from.toISOString(), to.toISOString()).then(s => ({ id, s }))))
      .then(list => {
        setSeries(list.map(({ id, s }) => ({ label: meas.find(m => m.measurementId === id)?.code ?? id, unit: s.unit, points: s.points, gaps: s.gaps })))
        const s0 = list[0]?.s
        if (s0) setInfo(tx('{a} số đo · {b} khoảng thiếu · {c} điểm không đưa vào phân tích (nghi vấn/không hợp lệ/trùng/xung đột){d}', { a: s0.points.length, b: s0.gaps.length, c: s0.points.filter(p => !p.inc).length, d: s0.truncated ? tx(' · chuỗi rất dài – đang dùng phần số liệu mới nhất (trần an toàn bộ nhớ, cấu hình được)') : '' }))
      }, setError)
  }, [key]) // eslint-disable-line react-hooks/exhaustive-deps
  return (
    <section className="card">
      <div className="toolbar"><label className="inline">{tx('So sánh với')}<select value={b} onChange={e => setB(e.target.value)}>
        <option value="">{tx('— không —')}</option>{meas.filter(m => m.measurementId !== a).map(m => <option key={m.measurementId} value={m.measurementId}>{m.code}</option>)}</select></label>
        <span className="muted small grow">{info}</span></div>
      <ErrorBox error={error} />
      {!series ? !error && <p className="muted">{tx('Đang tải…')}</p>
        : series.every(s => s.points.length === 0) ? <p className="muted">{tx('Không có số đo trong khoảng này.')}</p>
        : <Suspense fallback={<div className="chart" />}><AnalysisChart series={series} tz={tz} /></Suspense>}
      <p className="muted small">{tx('Nền xám = khoảng thiếu số liệu (không vẽ thành 0). ◆ đỏ = điểm lệch/xung đột/không hợp lệ; ▲ vàng = nghi vấn. Kéo/cuộn để phóng to.')}</p>
    </section>
  )
}

/**
 * GD-v3 3.3 (hồ sơ giao diện v3 trang 32–34): thẻ Phân tích – tiêu đề «Phân tích <mã> · <khoảng>», ô Phương pháp (Kiểm tra chất lượng + xu thế / HST → Dam Safe),
 * «Chạy phân tích», 4 thẻ kết quả (Xu thế Theil–Sen + Mann–Kendall · Khoảng mất dữ liệu · Gai / bước nhảy · Kẹt số), «Kết luận đề xuất (chưa duyệt)» bằng lời,
 * 4 nút phân loại kỹ sư CHỌN TAY 1/4 (QĐ chủ dự án 20/12/2026 – lưu người chọn + thời điểm); ngăn «Lập báo cáo» bên phải (report = false để ẩn).
 * Props cũ giữ nguyên (DataHub): project, m, code, from, to, admin. Kết luận từng nghi vấn theo bằng chứng (ALG-15) giữ ở «Chi tiết nghi vấn» làm căn cứ.
 */
export function TrendTab({ project, m, code, from, to, admin, tz = 'Asia/Ho_Chi_Minh', report = true, reportPreset }: {
  project: string; m: string; code: string; from: Date; to: Date; admin: boolean
  /** Múi giờ dự án (giờ hiển thị «16/12 02:00»); mặc định UTC+7. */ tz?: string
  /** Hiện ngăn «Lập báo cáo» bên phải (mặc định có – đúng mockup). */ report?: boolean
  /** Điền sẵn cho ngăn Lập báo cáo (cảm biến + khoảng) – không có thì mẫu tháng, tháng trước đủ tháng. */ reportPreset?: ReportPreset
}) {
  const [method, setMethod] = useState<'QA' | 'HST'>('QA')
  const [win, setWin] = useState('7')
  const [k, setK] = useState('3')
  const [stuck, setStuck] = useState('12')
  const [rep, setRep] = useState('')
  const [run, setRun] = useState<AnalysisRunData | null>(null)
  const [busy, setBusy] = useState(false)
  const [review, setReview] = useState<AnomalyCaseItem | null>(null)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [used, setUsed] = useState({ k: 3, stuck: true })
  useEffect(() => { setRun(null) }, [m, from.toISOString()]) // eslint-disable-line react-hooks/exhaustive-deps
  const go = async () => {
    setBusy(true); setError(null)
    try {
      const kk = Number(k), st = stuck ? Number(stuck) : null
      setRun(await api.runAnalysis(project, { measurementId: m, from: from.toISOString(), to: to.toISOString(), hampelWindow: Number(win), hampelK: kk,
        stuckMinRun: st, includeSuspect: false, expectedSeconds: null, repeatability: rep ? Number(rep) : null }))
      setUsed({ k: kk, stuck: st != null && st >= 2 })
    } catch (e) { setError(e) } finally { setBusy(false) }
  }
  const khoang = nhanKhoang(from, to, tz)
  const r = run?.result
  const kq = run ? tomTat(run, used.k, used.stuck) : null
  const text = kq ? ketLuan(kq, code, khoang, tz) : ''
  const chosen = run?.conclusion?.classification as PhanLoai | undefined
  const pick = async (c: PhanLoai) => {
    if (!run || saving || c === chosen) return
    setSaving(true); setError(null)
    try {
      const res = await api.setConclusion(run.runId, c, text)
      setRun({ ...run, conclusion: res })
      notify(tx('Đã lưu phân loại: {a}.', { a: tx(PHAN_LOAI_NHAN[c]) }))
    } catch (e) { setError(e) } finally { setSaving(false) }
  }
  const cards = kq ? [
    { h: tx('Xu thế (Theil–Sen)'), ...theXuThe(kq.xuThe) }, { h: tx('Khoảng mất dữ liệu'), ...theMat(kq.mat, tz) },
    { h: tx('Gai / bước nhảy'), ...theGai(kq.gai, kq.unit, tz) }, { h: tx('Kẹt số'), ...theKet(kq.ket, kq.unit, tz) },
  ] : [tx('Xu thế (Theil–Sen)'), tx('Khoảng mất dữ liệu'), tx('Gai / bước nhảy'), tx('Kẹt số')].map(h => ({ h, giaTri: '—', moTa: '' }))
  const review4 = run?.cases.filter(c => c.kind !== 'GAP') ?? []

  const main = <div className="pt3-main">
    <div className="pt3-head">
      <h3>{tx('Phân tích {a} · {b}', { a: code, b: khoang })}</h3>
      <span className="grow" />
      <label className="inline">{tx('Phương pháp')}<select value={method} onChange={e => setMethod(e.target.value as 'QA' | 'HST')}>
        <option value="QA">{tx('Kiểm tra chất lượng + xu thế')}</option><option value="HST">{tx('HST (chuyển sang Dam Safe – Phân tích)')}</option></select></label>
      <button type="button" className="primary" disabled={busy || method !== 'QA'} onClick={() => void go()}><Icon name="Play" />{busy ? tx('Đang phân tích…') : tx('Chạy phân tích')}</button>
    </div>
    {method === 'HST' && <p className="alert info small">{tx('Mô hình HST (thủy tĩnh – mùa – thời gian) chạy ở Dam Safe › Phân tích.')} <a href="#/dam-safe/phan-tich">{tx('Mở Dam Safe – Phân tích')}</a></p>}
    <details className="pt3-opt"><summary className="small">{tx('Tùy chỉnh')}</summary>
      <fieldset><legend><Ico name="coef" />{tx('Tham số phân tích')}</legend><div className="form-grid">
        <NumField label={tx('Cửa sổ điểm lệch (số lẻ)')} unit={tx('điểm')} value={win} onChange={setWin} />
        <NumField label={tx('Độ nhạy k (lớn hơn = ít báo hơn)')} value={k} onChange={setK} />
        <NumField label={tx('Báo kẹt số khi ≥ N giá trị bằng nhau (trống = tắt)')} unit={tx('giá trị')} value={stuck} onChange={setStuck} />
        <NumField label={tx('Độ lặp lại thiết bị (cùng đơn vị, trống = chưa biết)')} unit={r?.unit} value={rep} onChange={setRep} />
      </div></fieldset></details>
    <ErrorBox error={error} />
    <div className="pt3-cards">{cards.map(c => <div key={c.h} className="pt3-card">
      <span className="pt3-cap">{c.h}</span><b className="pt3-val">{c.giaTri}</b>{c.moTa && <p className="small">{c.moTa}</p>}</div>)}</div>
    {!run && !busy && <p className="muted small">{tx('Bấm «Chạy phân tích». Phân tích chạy trên số liệu đã lưu, không sửa dữ liệu; cùng số liệu + tham số cho cùng kết quả.')}</p>}
    {run && kq && <section className="pt3-concl">
      <h4>{tx('Kết luận đề xuất (chưa duyệt)')}</h4>
      <p>{text}</p>
      <div className="pt3-cls" role="group" aria-label={tx('Phân loại')}>{PHAN_LOAI.map(c => <button key={c} type="button" className={chosen === c ? 'on' : ''} aria-pressed={chosen === c}
        disabled={!admin || saving} title={!admin ? tx('Chỉ kỹ sư AITOGY phân loại kết luận.') : undefined} onClick={() => void pick(c)}>{tx(PHAN_LOAI_NHAN[c])}</button>)}</div>
      <p className="muted small">{run.conclusion
        ? tx('Đã phân loại: {a} · {b} · {c}', { a: tx(PHAN_LOAI_NHAN[run.conclusion.classification as PhanLoai] ?? msg('Cần xác minh')), b: run.conclusion.chosenByName ?? run.conclusion.chosenBy.slice(0, 8), c: gioNgan(run.conclusion.chosenAt, tz) })
        : tx('Kỹ sư chọn một trong 4 loại; hệ thống chỉ đề xuất.')}</p>
    </section>}
    {run && review4.length > 0 && <details className="pt3-detail"><summary className="small">{tx('Chi tiết nghi vấn ({n})', { n: review4.length })}</summary>
      <table className="grid small"><thead><tr><th>{tx('Loại')}</th><th>{tx('Thời điểm')}</th><th>{tx('Mức thay đổi')}</th><th>{tx('Phương pháp')}</th><th>{tx('Kết luận')}</th><th></th></tr></thead>
        <tbody>{review4.map(c => <tr key={c.caseId}><td>{txOr(KIND[c.kind], c.kind)}</td><td>{gioNgan(c.onsetAt, tz)}{c.endAt && ` → ${gioNgan(c.endAt, tz)}`}</td>
          <td className="mono">{soDo(c.magnitude, r?.unit)}</td><td className="muted">{c.method}</td>
          <td><span className={'tag ' + (c.classification === 'CAN_XAC_MINH' ? 'warn' : '')}>{txOr(CLS[c.classification], c.classification)}</span></td>
          <td>{admin && <button className="small" onClick={() => setReview(c)}>{tx('Bằng chứng')}</button>}</td></tr>)}</tbody></table>
    </details>}
    {run && r && <p className="muted small">{tx('{a} Phiên {b} · số liệu tới {c} · {d}', { a: r.note, b: run.runId.slice(0, 8), c: gioNgan(run.dataCutoff, tz), d: run.methodVersion })}
      {admin && <> <DeleteButton kind="ANALYSIS_RUN" id={run.runId} label={tx('Phiên phân tích {a}', { a: run.runId.slice(0, 8) })} after={() => setRun(null)} onError={setError} /></>}</p>}
    {review && <ReviewForm c={review} onClose={() => setReview(null)} onDone={go} />}
  </div>

  if (!report) return <section className="card pt3 pt3-solo">{main}</section>
  return <div className="pt3-wrap"><div className="pt3">
    <section className="card">{main}</section>
    <ReportPanel project={project} tz={tz} {...reportPreset} />
  </div></div>
}

/** Kết luận nghi vấn theo bằng chứng (ALG-15): người dùng tích bằng chứng đã có; phân loại do hệ thống tính – không chọn tay nhãn "ứng xử thật". */
export function ReviewForm({ c, onClose, onDone }: { c: AnomalyCaseItem; onClose: () => void; onDone: () => Promise<void> }) {
  const [e, setE] = useState({ qaChecked: false, crossChecked: false, instrumentFaultVerified: false, normalEnvelopeVerified: false, physicalResponseVerified: false, causeDocumented: false, causeResearched: false })
  const [reason, setReason] = useState('')
  const [error, setError] = useState<unknown>(null)
  const items: [keyof typeof e, string][] = [
    ['qaChecked', tx('Đã kiểm tra chất lượng số liệu (QA)')], ['crossChecked', tx('Đã đối chiếu độc lập (cảm biến lân cận / đo tay / nhật ký)')],
    ['instrumentFaultVerified', tx('Xác nhận lỗi thiết bị/hệ thống')], ['normalEnvelopeVerified', tx('Xác nhận nằm trong dao động bình thường')],
    ['physicalResponseVerified', tx('Xác nhận là ứng xử thật của công trình')], ['causeDocumented', tx('Nguyên nhân đã có tài liệu')], ['causeResearched', tx('Nguyên nhân đang nghiên cứu')],
  ]
  return (
    <Modal title={tx('Kết luận – {a} {b}', { a: txOr(KIND[c.kind], c.kind), b: new Date(c.onsetAt).toLocaleString() })} onClose={onClose}
      footer={<><span className="foot-note">{tx('Tích các bằng chứng đã có. Hệ thống tự xếp loại; thiếu kiểm tra QA hoặc đối chiếu độc lập thì vẫn là "Cần xác minh".')}</span>
        <div className="actions"><button type="button" onClick={onClose}>{tx('Hủy')}</button><button type="submit" form="review-form" className="primary">{tx('Lưu kết luận')}</button></div></>}>
      <form id="review-form" className="modal-form" onSubmit={async ev => { ev.preventDefault(); try { await api.reviewCase(c.caseId, e, reason.trim()); onClose(); await onDone() } catch (err) { setError(err) } }}>
        <fieldset><legend><Ico name="info" />{tx('Bằng chứng đã có')}</legend>
          <div className="form-grid">{items.map(([k, l]) => <label key={k} className="check span2"><input type="checkbox" checked={e[k]} onChange={x => setE({ ...e, [k]: x.target.checked })} /> {l}</label>)}</div>
        </fieldset>
        <fieldset><legend><Ico name="formula" />{tx('Căn cứ')}</legend>
          <div className="form-grid"><label className="span4">{tx('Căn cứ (bắt buộc)')}<input required maxLength={500} value={reason} onChange={x => setReason(x.target.value)} /></label></div>
        </fieldset>
        <ErrorBox error={error} />
      </form>
    </Modal>
  )
}
