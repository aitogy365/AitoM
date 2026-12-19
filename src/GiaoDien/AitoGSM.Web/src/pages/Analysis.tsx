import { lazy, Suspense, useEffect, useState } from 'react'
import { api, type AnalysisRunData, type AnomalyCaseItem, type MeasurementDef, type Project } from '../api'
import { useSharedProject } from '../nav'
import type { ASeries } from '../AnalysisChart'
import { ErrorBox, Ico, Modal, NumField } from '../ui'
import { DeleteButton } from '../actions'
import { msg, tx, type MsgRef, txOr } from '../lang/tx'
import { soDo } from '../so'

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
        {projects && projects.length > 1 && <label className="inline">{tx('Dự án')}<select value={project} onChange={e => setProject(e.target.value)}>
          {projects.map(p => <option key={p.projectId} value={p.projectId}>{p.code} – {p.name}</option>)}</select></label>}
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
      {a && tab === 'xt' && <TrendTab project={project} m={a} code={meas.find(x => x.measurementId === a)?.code ?? ''} from={from} to={to} admin={admin} />}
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
        if (s0) setInfo(tx('{a} số đo · {b} khoảng thiếu · {c} điểm không đưa vào phân tích (nghi vấn/không hợp lệ/trùng/xung đột){d}', { a: s0.points.length, b: s0.gaps.length, c: s0.points.filter(p => !p.inc).length, d: s0.truncated ? tx(' · đã cắt ở 20.000 điểm') : '' }))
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

export function TrendTab({ project, m, code, from, to, admin }: { project: string; m: string; code: string; from: Date; to: Date; admin: boolean }) {
  const [win, setWin] = useState('7')
  const [k, setK] = useState('3')
  const [stuck, setStuck] = useState('')
  const [rep, setRep] = useState('')
  const [run, setRun] = useState<AnalysisRunData | null>(null)
  const [busy, setBusy] = useState(false)
  const [review, setReview] = useState<AnomalyCaseItem | null>(null)
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { setRun(null) }, [m, from.toISOString()]) // eslint-disable-line react-hooks/exhaustive-deps
  const go = async () => {
    setBusy(true); setError(null)
    try {
      setRun(await api.runAnalysis(project, { measurementId: m, from: from.toISOString(), to: to.toISOString(), hampelWindow: Number(win), hampelK: Number(k),
        stuckMinRun: stuck ? Number(stuck) : null, includeSuspect: false, expectedSeconds: null, repeatability: rep ? Number(rep) : null }))
    } catch (e) { setError(e) } finally { setBusy(false) }
  }
  const r = run?.result
  return (
    <>
      <section className="card">
        <div className="toolbar">
          <button className="primary" disabled={busy} onClick={() => void go()}>{busy ? tx('Đang phân tích…') : tx('Phân tích {a}', { a: code })}</button>
          <details className="grow"><summary className="small">{tx('Tùy chỉnh')}</summary>
            <fieldset><legend><Ico name="coef" />{tx('Tham số phân tích')}</legend><div className="form-grid">
              <NumField label={tx('Cửa sổ điểm lệch (số lẻ)')} unit={tx('điểm')} value={win} onChange={setWin} />
              <NumField label={tx('Độ nhạy k (lớn hơn = ít báo hơn)')} value={k} onChange={setK} />
              <NumField label={tx('Báo kẹt số khi ≥ N giá trị bằng nhau (trống = tắt)')} unit={tx('giá trị')} value={stuck} onChange={setStuck} />
              <NumField label={tx('Độ lặp lại thiết bị (cùng đơn vị, trống = chưa biết)')} unit={r?.unit} value={rep} onChange={setRep} />
            </div></fieldset></details>
        </div>
        <ErrorBox error={error} />
        {!r && !busy && <p className="muted small">{tx('Phân tích chạy trên số liệu đã lưu, không sửa dữ liệu. Cùng số liệu + tham số cho cùng kết quả (lưu phiên để đối chiếu, báo cáo).')}</p>}
        {r && <>
          <div className="tiles">
            <div className="tile"><b>{r.pointCount}</b><span>{tx('số đo ({a} đưa vào phân tích)', { a: r.includedCount })}</span></div>
            <div className={'tile ' + (r.completeness != null && r.completeness < 0.95 ? 'bad' : 'good')}><b>{r.completeness == null ? '—' : `${(r.completeness * 100).toFixed(1)}%`}</b><span>{tx('đầy đủ theo chu kỳ {a} s', { a: r.expectedSeconds })}</span></div>
            <div className={'tile ' + (r.gaps.length ? 'bad' : '')}><b>{r.gaps.length}</b><span>{tx('khoảng thiếu số liệu')}</span></div>
            <div className={'tile ' + (run.cases.length ? 'bad' : '')}><b>{run.cases.filter(c => c.classification === 'CAN_XAC_MINH').length}</b><span>{tx('mục cần xác minh')}</span></div>
          </div>
          {r.segments.map((s, i) => <div key={i} className="subcard">
            <h4>{r.segments.length > 1 ? tx('Đoạn {a} (tách tại thay đổi hiệu chuẩn/zero/ánh xạ) · ', { a: i + 1 }) : ''}{new Date(s.startUtc).toLocaleString()} → {new Date(s.endUtc).toLocaleString()}</h4>
            {s.trend && 'slopePerDay' in s.trend && <p><b>{tx('Xu thế: {a} {b}', { a: soDo(s.trend.slopePerDay, s.trend.unit?.split('/')[0]), b: s.trend.unit })}</b> <span className="muted small">{tx('(Theil–Sen, {a} cặp, {b} ngày)', { a: s.trend.pairs, b: s.trend.spanDays.toFixed(1) })}</span>
              {s.trend.label && <span className="tag warn small">{s.trend.label}</span>}
              {s.trend.exceedsRepeatability === false && <span className="tag small">{tx('Thay đổi chưa vượt độ lặp lại – chưa đủ căn cứ là xu thế')}</span>}</p>}
            {s.stats && <p className="small">{tx('Trung vị {a} · MAD {b} · IQR {c} · nhỏ nhất {d} · lớn nhất {e} {f}', { a: soDo(s.stats.median, r.unit), b: soDo(s.stats.mad, r.unit), c: soDo(s.stats.iqr, r.unit), d: soDo(s.stats.min, r.unit), e: soDo(s.stats.max, r.unit), f: r.unit })}</p>}
            {s.mannKendall && <p className="muted small">{tx('Kiểm định xu thế Mann–Kendall:')} {s.mannKendall.status === 'EVALUATED' ? `Z = ${n4(s.mannKendall.z)}, p = ${n4(s.mannKendall.pValue)} (${s.mannKendall.reason})` : tx('chưa đánh giá – {a}', { a: s.mannKendall.reason })}</p>}
          </div>)}
          <p className="muted small">{tx('{a} Phiên {b} · số liệu tới {c} · {d}', { a: r.note, b: run.runId.slice(0, 8), c: new Date(run.dataCutoff).toLocaleString(), d: run.methodVersion })}
            {admin && <> <DeleteButton kind="ANALYSIS_RUN" id={run.runId} label={tx('Phiên phân tích {a}', { a: run.runId.slice(0, 8) })} after={() => setRun(null)} onError={setError} /></>}</p>
        </>}
      </section>
      {run && run.cases.length > 0 && <section className="card">
        <h3>{tx('Mục cần xem xét')}</h3>
        <table className="grid small"><thead><tr><th>{tx('Loại')}</th><th>{tx('Thời điểm')}</th><th>{tx('Mức thay đổi')}</th><th>{tx('Phương pháp')}</th><th>{tx('Kết luận')}</th><th></th></tr></thead>
          <tbody>{run.cases.map(c => <tr key={c.caseId}><td>{txOr(KIND[c.kind], c.kind)}</td><td>{new Date(c.onsetAt).toLocaleString()}{c.endAt && ` → ${new Date(c.endAt).toLocaleString()}`}</td>
            <td className="mono">{soDo(c.magnitude, r?.unit)}</td><td className="muted">{c.method}</td>
            <td><span className={'tag ' + (c.classification === 'CAN_XAC_MINH' ? 'warn' : '')}>{txOr(CLS[c.classification], c.classification)}</span></td>
            <td>{admin && <button className="small" onClick={() => setReview(c)}>{tx('Kết luận')}</button>}</td></tr>)}</tbody></table>
      </section>}
      {review && <ReviewForm c={review} onClose={() => setReview(null)} onDone={go} />}
    </>
  )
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
