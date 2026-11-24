import { lazy, Suspense, useEffect, useState } from 'react'
import { api, type AnalysisRunData, type AnomalyCaseItem, type MeasurementDef, type Project } from '../api'
import type { ASeries } from '../AnalysisChart'
import { ErrorBox, Modal } from '../ui'

const AnalysisChart = lazy(() => import('../AnalysisChart').then(m => ({ default: m.AnalysisChart })))
const PROJECT_KEY = 'aito.project'
const RANGES: [string, number][] = [['24 giờ', 1], ['7 ngày', 7], ['30 ngày', 30], ['90 ngày', 90], ['1 năm', 365]]
const KIND: Record<string, string> = { OUTLIER: 'Điểm lệch', CHANGE: 'Bước nhảy', STUCK: 'Kẹt số', GAP: 'Khoảng thiếu' }
const CLS: Record<string, string> = {
  CAN_XAC_MINH: 'Cần xác minh', LOI_THIET_BI: 'Lỗi thiết bị/hệ thống', DAO_DONG_BINH_THUONG: 'Nhiễu/dao động bình thường',
  UNG_XU_THAT_GIAI_THICH_DUOC: 'Ứng xử thật – giải thích được', UNG_XU_THAT_CHUA_GIAI_THICH_DUOC: 'Ứng xử thật – chưa giải thích được',
}
const n4 = (v: number | null | undefined) => v == null ? '—' : v.toLocaleString(undefined, { maximumFractionDigits: 4 })

/**
 * Phân tích (ANA-R01): hai thẻ dùng CHUNG một lựa chọn (dự án, cảm biến, khoảng thời gian) – ANA-SRS-051.
 * Kết quả là chứng cứ tham khảo; mọi nghi vấn mặc định "Cần xác minh", không phải cảnh báo an toàn.
 */
export function AnalysisPage({ admin }: { admin: boolean }) {
  const [projects, setProjects] = useState<Project[] | null>(null)
  const [project, setProject] = useState(() => { try { return localStorage.getItem(PROJECT_KEY) ?? '' } catch { return '' } })
  const [meas, setMeas] = useState<MeasurementDef[]>([])
  const [a, setA] = useState('')
  const [b, setB] = useState('')
  const [days, setDays] = useState(7)
  const [tab, setTab] = useState<'bd' | 'xt'>('bd')
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { api.projects().then(p => { setProjects(p); if (!p.some(x => x.projectId === project) && p[0]) setProject(p[0].projectId) }, setError) }, []) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => {
    if (!project) return
    try { localStorage.setItem(PROJECT_KEY, project) } catch { /* bỏ qua */ }
    api.measurements(project).then(m => { setMeas(m); setA(m[0]?.measurementId ?? ''); setB('') }, setError)
  }, [project])
  const to = new Date(); to.setSeconds(0, 0)
  const from = new Date(to.getTime() - days * 86400000)
  const tz = projects?.find(p => p.projectId === project)?.timezone ?? 'Asia/Ho_Chi_Minh'
  return (
    <>
      <div className="toolbar">
        {projects && projects.length > 1 && <label className="inline">Dự án<select value={project} onChange={e => setProject(e.target.value)}>
          {projects.map(p => <option key={p.projectId} value={p.projectId}>{p.code} – {p.name}</option>)}</select></label>}
        <label className="inline">Cảm biến<select value={a} onChange={e => setA(e.target.value)}>{meas.map(m => <option key={m.measurementId} value={m.measurementId}>{m.code}</option>)}</select></label>
        <label className="inline">Khoảng<select value={days} onChange={e => setDays(Number(e.target.value))}>{RANGES.map(([l, d]) => <option key={d} value={d}>{l}</option>)}</select></label>
      </div>
      <div className="tabs">
        <button type="button" className={tab === 'bd' ? 'on' : ''} onClick={() => setTab('bd')}>Biểu đồ & So sánh</button>
        <button type="button" className={tab === 'xt' ? 'on' : ''} onClick={() => setTab('xt')}>Xu thế & Bất thường</button>
      </div>
      <ErrorBox error={error} />
      {meas.length === 0 && <section className="card"><p className="muted">Dự án chưa có cảm biến.</p></section>}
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
        if (s0) setInfo(`${s0.points.length} số đo · ${s0.gaps.length} khoảng thiếu · ${s0.points.filter(p => !p.inc).length} điểm không đưa vào phân tích (nghi vấn/không hợp lệ/trùng/xung đột)${s0.truncated ? ' · đã cắt ở 20.000 điểm' : ''}`)
      }, setError)
  }, [key]) // eslint-disable-line react-hooks/exhaustive-deps
  return (
    <section className="card">
      <div className="toolbar"><label className="inline">So sánh với<select value={b} onChange={e => setB(e.target.value)}>
        <option value="">— không —</option>{meas.filter(m => m.measurementId !== a).map(m => <option key={m.measurementId} value={m.measurementId}>{m.code}</option>)}</select></label>
        <span className="muted small grow">{info}</span></div>
      <ErrorBox error={error} />
      {!series ? !error && <p className="muted">Đang tải…</p>
        : series.every(s => s.points.length === 0) ? <p className="muted">Không có số đo trong khoảng này.</p>
        : <Suspense fallback={<div className="chart" />}><AnalysisChart series={series} tz={tz} /></Suspense>}
      <p className="muted small">Nền xám = khoảng thiếu số liệu (không vẽ thành 0). ◆ đỏ = điểm lệch/xung đột/không hợp lệ; ▲ vàng = nghi vấn. Kéo/cuộn để phóng to.</p>
    </section>
  )
}

function TrendTab({ project, m, code, from, to, admin }: { project: string; m: string; code: string; from: Date; to: Date; admin: boolean }) {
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
          <button className="primary" disabled={busy} onClick={() => void go()}>{busy ? 'Đang phân tích…' : `Phân tích ${code}`}</button>
          <details className="grow"><summary className="small">Tham số (nâng cao)</summary><div className="grid2">
            <label>Cửa sổ điểm lệch (số lẻ)<input type="number" min={3} step={2} value={win} onChange={e => setWin(e.target.value)} /></label>
            <label>Độ nhạy k (lớn hơn = ít báo hơn)<input type="number" step="0.5" min={0.5} value={k} onChange={e => setK(e.target.value)} /></label>
            <label>Báo kẹt số khi ≥ N giá trị bằng nhau (trống = tắt)<input type="number" min={2} value={stuck} onChange={e => setStuck(e.target.value)} /></label>
            <label>Độ lặp lại thiết bị (cùng đơn vị, trống = chưa biết)<input type="number" step="any" min={0} value={rep} onChange={e => setRep(e.target.value)} /></label>
          </div></details>
        </div>
        <ErrorBox error={error} />
        {!r && !busy && <p className="muted small">Phân tích chạy trên số liệu đã lưu, không sửa dữ liệu. Cùng số liệu + tham số cho cùng kết quả (lưu phiên để đối chiếu, báo cáo).</p>}
        {r && <>
          <div className="tiles">
            <div className="tile"><b>{r.pointCount}</b><span>số đo ({r.includedCount} đưa vào phân tích)</span></div>
            <div className={'tile ' + (r.completeness != null && r.completeness < 0.95 ? 'bad' : 'good')}><b>{r.completeness == null ? '—' : `${(r.completeness * 100).toFixed(1)}%`}</b><span>đầy đủ theo chu kỳ {r.expectedSeconds} s</span></div>
            <div className={'tile ' + (r.gaps.length ? 'bad' : '')}><b>{r.gaps.length}</b><span>khoảng thiếu số liệu</span></div>
            <div className={'tile ' + (run.cases.length ? 'bad' : '')}><b>{run.cases.filter(c => c.classification === 'CAN_XAC_MINH').length}</b><span>mục cần xác minh</span></div>
          </div>
          {r.segments.map((s, i) => <div key={i} className="subcard">
            <h4>{r.segments.length > 1 ? `Đoạn ${i + 1} (tách tại thay đổi hiệu chuẩn/zero/ánh xạ) · ` : ''}{new Date(s.startUtc).toLocaleString()} → {new Date(s.endUtc).toLocaleString()}</h4>
            {s.trend && 'slopePerDay' in s.trend && <p><b>Xu thế: {n4(s.trend.slopePerDay)} {s.trend.unit}</b> <span className="muted small">(Theil–Sen, {s.trend.pairs} cặp, {s.trend.spanDays.toFixed(1)} ngày)</span>
              {s.trend.label && <span className="tag warn small">{s.trend.label}</span>}
              {s.trend.exceedsRepeatability === false && <span className="tag small">Thay đổi chưa vượt độ lặp lại – chưa đủ căn cứ là xu thế</span>}</p>}
            {s.stats && <p className="small">Trung vị {n4(s.stats.median)} · MAD {n4(s.stats.mad)} · IQR {n4(s.stats.iqr)} · nhỏ nhất {n4(s.stats.min)} · lớn nhất {n4(s.stats.max)} {r.unit}</p>}
            {s.mannKendall && <p className="muted small">Kiểm định xu thế Mann–Kendall: {s.mannKendall.status === 'EVALUATED' ? `Z = ${n4(s.mannKendall.z)}, p = ${n4(s.mannKendall.pValue)} (${s.mannKendall.reason})` : `chưa đánh giá – ${s.mannKendall.reason}`}</p>}
          </div>)}
          <p className="muted small">{r.note} Phiên {run.runId.slice(0, 8)} · số liệu tới {new Date(run.dataCutoff).toLocaleString()} · {run.methodVersion}</p>
        </>}
      </section>
      {run && run.cases.length > 0 && <section className="card">
        <h3>Mục cần xem xét</h3>
        <table className="grid small"><thead><tr><th>Loại</th><th>Thời điểm</th><th>Mức thay đổi</th><th>Phương pháp</th><th>Kết luận</th><th></th></tr></thead>
          <tbody>{run.cases.map(c => <tr key={c.caseId}><td>{KIND[c.kind] ?? c.kind}</td><td>{new Date(c.onsetAt).toLocaleString()}{c.endAt && ` → ${new Date(c.endAt).toLocaleString()}`}</td>
            <td className="mono">{n4(c.magnitude)}</td><td className="muted">{c.method}</td>
            <td><span className={'tag ' + (c.classification === 'CAN_XAC_MINH' ? 'warn' : '')}>{CLS[c.classification] ?? c.classification}</span></td>
            <td>{admin && <button className="small" onClick={() => setReview(c)}>Kết luận</button>}</td></tr>)}</tbody></table>
      </section>}
      {review && <ReviewForm c={review} onClose={() => setReview(null)} onDone={go} />}
    </>
  )
}

/** Kết luận nghi vấn theo bằng chứng (ALG-15): người dùng tích bằng chứng đã có; phân loại do hệ thống tính – không chọn tay nhãn "ứng xử thật". */
function ReviewForm({ c, onClose, onDone }: { c: AnomalyCaseItem; onClose: () => void; onDone: () => Promise<void> }) {
  const [e, setE] = useState({ qaChecked: false, crossChecked: false, instrumentFaultVerified: false, normalEnvelopeVerified: false, physicalResponseVerified: false, causeDocumented: false, causeResearched: false })
  const [reason, setReason] = useState('')
  const [error, setError] = useState<unknown>(null)
  const items: [keyof typeof e, string][] = [
    ['qaChecked', 'Đã kiểm tra chất lượng số liệu (QA)'], ['crossChecked', 'Đã đối chiếu độc lập (cảm biến lân cận / đo tay / nhật ký)'],
    ['instrumentFaultVerified', 'Xác nhận lỗi thiết bị/hệ thống'], ['normalEnvelopeVerified', 'Xác nhận nằm trong dao động bình thường'],
    ['physicalResponseVerified', 'Xác nhận là ứng xử thật của công trình'], ['causeDocumented', 'Nguyên nhân đã có tài liệu'], ['causeResearched', 'Nguyên nhân đang nghiên cứu'],
  ]
  return (
    <Modal title={`Kết luận – ${KIND[c.kind] ?? c.kind} ${new Date(c.onsetAt).toLocaleString()}`} onClose={onClose}>
      <form onSubmit={async ev => { ev.preventDefault(); try { await api.reviewCase(c.caseId, e, reason.trim()); onClose(); await onDone() } catch (err) { setError(err) } }}>
        <p className="muted small">Tích các bằng chứng đã có. Hệ thống tự xếp loại; thiếu kiểm tra QA hoặc đối chiếu độc lập thì vẫn là "Cần xác minh".</p>
        {items.map(([k, l]) => <label key={k} className="check"><input type="checkbox" checked={e[k]} onChange={x => setE({ ...e, [k]: x.target.checked })} /> {l}</label>)}
        <label>Căn cứ (bắt buộc)<input required maxLength={500} value={reason} onChange={x => setReason(x.target.value)} /></label>
        <ErrorBox error={error} />
        <div className="actions"><button type="button" onClick={onClose}>Hủy</button><button type="submit" className="primary">Lưu kết luận</button></div>
      </form>
    </Modal>
  )
}
