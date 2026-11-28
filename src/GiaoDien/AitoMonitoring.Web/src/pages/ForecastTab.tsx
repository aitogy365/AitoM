import { lazy, Suspense, useCallback, useContext, useEffect, useMemo, useState } from 'react'
import { http } from '../api'
import type { ASeries } from '../AnalysisChart'
import { LangContext } from '../i18n'
import { ErrorBox } from '../ui'

const AnalysisChart = lazy(() => import('../AnalysisChart').then(m => ({ default: m.AnalysisChart })))

// Dữ liệu › thẻ "Dự báo" (Đợt 1: Asaoka R02 – nền đắp trên đất yếu; G1-DOT1/03 §4). Khách hàng chỉ thấy dự báo vận hành của mô hình đã duyệt (Q-08).
const T = {
  vi: {
    title: 'Dự báo lún – Asaoka (nền đắp trên đất yếu)', runs: 'Các lần dự báo đã phát hành', noRuns: 'Chưa có lần dự báo nào cho cảm biến này.',
    notSafety: 'Kết quả là ước lượng thống kê từ số liệu quan trắc – không phải kết luận an toàn, không phải tiêu chí dỡ tải hay nghiệm thu nền.',
    stage: 'Giai đoạn giữ tải', noStage: '— chọn —', check: 'Kiểm tra dữ liệu', step: 'Bước Δt (ngày)', tol: 'Dung sai ghép τ (ngày)', minPairs: 'Số cặp tối thiểu',
    resample: 'Cho phép nội suy nút thiếu (có cờ)', maxH: 'Số bước kiểm định H', crit: 'Tiêu chí chấp nhận (kỹ sư nhập – để trống = chưa kiểm định)',
    maxRmse: 'RMSE tối đa (mm)', maxMae: 'MAE tối đa (mm)', minSamples: 'Số mẫu ngoài mẫu tối thiểu', minCov: 'Độ phủ 90 % tối thiểu (0–1)', analyze: 'Phân tích',
    points: 'Số đo dùng được', suggest: 'Gợi ý Δt', pairs: 'cặp đo thật', expert: 'Chuyên sâu', status: 'Trạng thái', approval: 'Phê duyệt',
    sn: 'Lún hiện tại S_n', sinf: 'Lún cuối ước tính S∞', remain: 'Lún còn lại', ratio: 'Tỷ lệ theo mô hình S_n/S∞', t90: 'Đạt 90 % (theo mô hình)', beta: 'β1 (khoảng tin cậy 95 %)',
    approve: 'Duyệt mô hình', reject: 'Từ chối', reason: 'Lý do từ chối', horizon: 'Thời hạn dự báo (ngày)', makeRun: 'Tạo lần dự báo', models: 'Mô hình đã lập',
    asaTitle: 'Đồ thị Asaoka S(k) theo S(k−1)', line45: 'Đường 45°', reg: 'Hồi quy', measured: 'Lún đo (mm)', forecast: 'Dự báo (mm)', lower: 'Cận dưới 90 %', upper: 'Cận trên 90 %',
    pairTable: 'Bảng kiểm toán cặp', valTable: 'Kiểm định cuốn chiếu (ngoài mẫu)', h: 'h (bước)', n: 'n', mae: 'MAE', rmse: 'RMSE', bias: 'Bias', base: 'RMSE đối chứng',
    interp: 'nội suy', warn: 'Cảnh báo', origin: 'Gốc dự báo', target: 'Đích', change: 'Thay đổi', at: 'Lập lúc', approved: 'Đã duyệt', draft: 'Chưa duyệt', rejected: 'Từ chối',
    outScope: 'ngoài thời hạn đã kiểm định', settlementAxis: 'Độ lún', none: '—', show: 'Xem',
  },
  en: {
    title: 'Settlement forecast – Asaoka (embankment on soft ground)', runs: 'Published forecasts', noRuns: 'No forecast for this sensor yet.',
    notSafety: 'Results are statistical estimates from monitoring data – not a safety conclusion, not an unloading or acceptance criterion.',
    stage: 'Load-holding stage', noStage: '— choose —', check: 'Check data', step: 'Step Δt (days)', tol: 'Matching tolerance τ (days)', minPairs: 'Minimum pairs',
    resample: 'Allow interpolation at missing nodes (flagged)', maxH: 'Validation steps H', crit: 'Acceptance criteria (engineer – empty = not validated)',
    maxRmse: 'Max RMSE (mm)', maxMae: 'Max MAE (mm)', minSamples: 'Min out-of-sample count', minCov: 'Min 90 % coverage (0–1)', analyze: 'Analyze',
    points: 'Usable readings', suggest: 'Suggested Δt', pairs: 'real pairs', expert: 'Advanced', status: 'Status', approval: 'Approval',
    sn: 'Current settlement S_n', sinf: 'Estimated final S∞', remain: 'Remaining settlement', ratio: 'Model ratio S_n/S∞', t90: '90 % reached (model)', beta: 'β1 (95 % confidence)',
    approve: 'Approve model', reject: 'Reject', reason: 'Rejection reason', horizon: 'Forecast horizon (days)', makeRun: 'Create forecast', models: 'Models',
    asaTitle: 'Asaoka plot S(k) versus S(k−1)', line45: '45° line', reg: 'Regression', measured: 'Measured settlement (mm)', forecast: 'Forecast (mm)', lower: 'Lower 90 %', upper: 'Upper 90 %',
    pairTable: 'Pair audit table', valTable: 'Rolling-origin validation (out of sample)', h: 'h (steps)', n: 'n', mae: 'MAE', rmse: 'RMSE', bias: 'Bias', base: 'Baseline RMSE',
    interp: 'interpolated', warn: 'Warnings', origin: 'Origin', target: 'Target', change: 'Change', at: 'Created', approved: 'Approved', draft: 'Not approved', rejected: 'Rejected',
    outScope: 'outside the validated horizon', settlementAxis: 'Settlement', none: '—', show: 'Show',
  },
}
type L = typeof T.vi
interface Warn { code: string; message: string }
interface Pair { k: number; tPrev: string; t: string; sPrev: number; s: number; resampled: boolean; fit: number; residual: number; stdResidual: number }
interface Node { k: number; t: string; s: number | null; resampled: boolean }
interface Fit { status: string; beta0: number | null; beta1: number | null; beta1Lo: number | null; beta1Hi: number | null; sInf: number | null; sInfSigma: number | null
  tn: string | null; sn: number | null; remaining: number | null; ratio: number | null; r2: number | null; resampledCount: number; pairs: Pair[]; nodes: Node[] }
interface HM { h: number; n: number; mae: number; rmse: number; bias: number; baselineRmse: number }
interface Model { modelId: string; measurementId: string; validStatus: string; validLabel: string; approvalStatus: string; createdAt: string; windowFrom: string; windowTo: string
  params: { stepDays: number }; result: { fit: Fit; validation: { byHorizon: HM[]; rmse: number | null; baselineRmse: number | null; samples: number; maxValidatedH: number }
    warnings: Warn[]; acceptanceReasons: string[]; timeTo90: string | null } }
interface FPoint { t: string; value: number; lower: number | null; upper: number | null; stepsAhead: number; outOfScope: boolean }
interface Run { runId: string; modelId: string; originAt: string; horizonDays: number; status: string; statusLabel: string; series: FPoint[]; createdAt: string; measurementCode: string | null
  outputs: { originSettlementMm: number; predictedSettlementMm: number; predictedChangeMm: number; targetAt: string; sInfMm: number; remainingMm: number; modelRatio: number }; warnings: Warn[] }
interface Check { status: string; warnings: Warn[]; points: number; steps: { stepDays: number; realPairs: number }[]; holdStages: { eventId: string; startAt: string; endAt: string | null; note: string | null }[] }
const n2 = (v: number | null | undefined, d = 1) => v == null || !Number.isFinite(v) ? '—' : v.toFixed(d)
const dd = (s: string | null | undefined) => s ? new Date(s).toLocaleDateString() : '—'
const pt = (t: string, v: number | null) => ({ t, v, q: 'VALID', flags: [] as string[], inc: true })

export function ForecastTab({ project, measurementId, code, admin, tz }: { project: string; measurementId: string; code: string; admin: boolean; tz: string }) {
  const lang = useContext(LangContext)
  const L = T[lang]
  const [runs, setRuns] = useState<Run[] | null>(null); const [err, setErr] = useState<unknown>(null)
  const [models, setModels] = useState<Model[]>([]); const [cur, setCur] = useState<Model | null>(null); const [run, setRun] = useState<Run | null>(null)
  const load = useCallback(async () => {
    try {
      const all = await http.get<Run[]>(`/api/v1/projects/${project}/forecast/runs`)
      setRuns(all.filter(r => r.measurementCode === code))
      if (admin) setModels((await http.get<Model[]>(`/api/v1/projects/${project}/forecast/models`)).filter(m => m.measurementId === measurementId))
    } catch (e) { setErr(e) }
  }, [project, code, admin, measurementId])
  useEffect(() => { void load() }, [load])
  return <div className="fc-tab">
    <h3>{L.title}</h3>
    <p className="alert warn small">{L.notSafety}</p>
    <ErrorBox error={err} />
    {admin && <Designer project={project} measurementId={measurementId} L={L} onModel={m => { setCur(m); setRun(null); void load() }} onError={setErr} />}
    {admin && models.length > 0 && <><h4>{L.models}</h4>
      <table className="grid small"><thead><tr><th>{L.at}</th><th>Δt</th><th>{L.status}</th><th>{L.approval}</th><th>S∞ (mm)</th><th></th></tr></thead>
        <tbody>{models.map(m => <tr key={m.modelId} className={cur?.modelId === m.modelId ? 'sel' : ''}><td>{new Date(m.createdAt).toLocaleString()}</td><td className="num">{m.params.stepDays}</td>
          <td>{m.validLabel}</td><td>{m.approvalStatus === 'APPROVED' ? L.approved : m.approvalStatus === 'REJECTED' ? L.rejected : L.draft}</td><td className="num">{n2(m.result.fit.sInf)}</td>
          <td><button className="small" onClick={() => { setCur(m); setRun(null) }}>{L.show}</button></td></tr>)}</tbody></table></>}
    {cur && <ModelView m={cur} run={run} L={L} tz={tz} admin={admin} onRun={r => { setRun(r); void load() }} onModel={m => { setCur(m); void load() }} onError={setErr} />}
    <h4>{L.runs}</h4>
    {runs && runs.length === 0 ? <p className="muted">{L.noRuns}</p> :
      <table className="grid small"><thead><tr><th>{L.at}</th><th>{L.status}</th><th>{L.origin}</th><th className="num">S_n</th><th>{L.target}</th><th className="num">{L.forecast}</th><th className="num">{L.change}</th><th></th></tr></thead>
        <tbody>{runs?.map(r => <tr key={r.runId}><td>{new Date(r.createdAt).toLocaleString()}</td><td><span className={'tag ' + (r.status === 'VALIDATED_FORECAST' ? 'ok' : 'warn')}>{r.statusLabel}</span></td>
          <td>{dd(r.originAt)}</td><td className="num">{n2(r.outputs.originSettlementMm)}</td><td>{dd(r.outputs.targetAt)}</td><td className="num">{n2(r.outputs.predictedSettlementMm)}</td>
          <td className="num">{n2(r.outputs.predictedChangeMm)}</td><td className="nowrap"><button className="small" onClick={() => setRun(r)}>{L.show}</button>
            {(['pdf', 'docx', 'xlsx'] as const).map(fm => <a key={fm} className="small fc-dl" href={`/api/v1/forecast/runs/${r.runId}/report?format=${fm}&lang=${lang}`}>{fm.toUpperCase()}</a>)}</td></tr>)}</tbody></table>}
    {run && !cur && <RunChart run={run} nodes={[]} L={L} tz={tz} />}
  </div>
}

function Designer({ project, measurementId, L, onModel, onError }: { project: string; measurementId: string; L: L; onModel: (m: Model) => void; onError: (e: unknown) => void }) {
  const [chk, setChk] = useState<Check | null>(null); const [stage, setStage] = useState(''); const [busy, setBusy] = useState(false)
  const [holds, setHolds] = useState<{ eventId: string; kind: string; startAt: string; endAt: string | null; note: string | null }[]>([])
  const [f, setF] = useState({ step: '', tol: '0.5', minPairs: '5', resample: false, maxH: '5', maxRmse: '', maxMae: '', minSamples: '', minCov: '' })
  const num = (s: string) => s.trim() ? Number(s.replace(',', '.')) : null
  const req = () => ({ measurementId, loadEventId: stage || null, from: null, to: null, stepDays: num(f.step) ?? 10, toleranceDays: num(f.tol) ?? 0.5, minPairs: num(f.minPairs) ?? 5,
    resample: f.resample, alpha: 0.05, maxH: num(f.maxH) ?? 5,
    acceptance: [f.maxRmse, f.maxMae, f.minCov].some(x => x.trim()) ? { maxMaeMm: num(f.maxMae), maxRmseMm: num(f.maxRmse), minCoverage90: num(f.minCov), minCoverage95: null,
      minSamples: num(f.minSamples) ?? 0, mustBeatBaseline: true } : null })
  useEffect(() => {
    void http.get<{ eventId: string; kind: string; startAt: string; endAt: string | null; note: string | null }[]>(`/api/v1/projects/${project}/load-events`)
      .then(r => setHolds(r.filter(x => x.kind === 'HOLD'))).catch(onError)
  }, [project, onError])
  const check = async () => {
    try { setBusy(true); const c = await http.post<Check>(`/api/v1/projects/${project}/forecast/asaoka/check`, req()); setChk(c); if (!f.step && c.steps[0]) setF(x => ({ ...x, step: String(c.steps[0].stepDays) })) }
    catch (e) { onError(e) } finally { setBusy(false) }
  }
  const analyze = async () => {
    try { setBusy(true); onModel(await http.post<Model>(`/api/v1/projects/${project}/forecast/asaoka/models`, req())); onError(null) } catch (e) { onError(e) } finally { setBusy(false) }
  }
  return <div className="fc-design">
    <div className="inline-form">
      <label>{L.stage}<select value={stage} onChange={e => setStage(e.target.value)}><option value="">{L.noStage}</option>
        {holds.map(h => <option key={h.eventId} value={h.eventId}>{dd(h.startAt)} → {dd(h.endAt)}{h.note ? ` · ${h.note}` : ''}</option>)}</select></label>
      <button onClick={() => void check()} disabled={!stage || busy}>{L.check}</button>
      <label>{L.step}<input value={f.step} onChange={e => setF({ ...f, step: e.target.value })} inputMode="decimal" /></label>
      <button className="primary" disabled={!stage || !f.step || busy} onClick={() => void analyze()}>{L.analyze}</button>
    </div>
    {chk && stage && <p className="small">{L.points}: <b>{chk.points}</b>{chk.steps.length > 0 && <> · {L.suggest}: {chk.steps.slice(0, 4).map(s =>
      <button key={s.stepDays} className="linklike" onClick={() => setF({ ...f, step: String(s.stepDays) })}>{s.stepDays} ({s.realPairs} {L.pairs})</button>)}</>}</p>}
    {chk && stage && chk.warnings.length > 0 && <ul className="small fc-warn">{chk.warnings.map((w, i) => <li key={i}>{w.message}</li>)}</ul>}
    <details><summary>{L.expert}</summary>
      <div className="inline-form">
        <label>{L.tol}<input value={f.tol} onChange={e => setF({ ...f, tol: e.target.value })} /></label>
        <label>{L.minPairs}<input value={f.minPairs} onChange={e => setF({ ...f, minPairs: e.target.value })} /></label>
        <label>{L.maxH}<input value={f.maxH} onChange={e => setF({ ...f, maxH: e.target.value })} /></label>
        <label className="tl-check"><input type="checkbox" checked={f.resample} onChange={e => setF({ ...f, resample: e.target.checked })} />{L.resample}</label>
      </div>
      <p className="muted small">{L.crit}</p>
      <div className="inline-form">
        <label>{L.maxRmse}<input value={f.maxRmse} onChange={e => setF({ ...f, maxRmse: e.target.value })} /></label>
        <label>{L.maxMae}<input value={f.maxMae} onChange={e => setF({ ...f, maxMae: e.target.value })} /></label>
        <label>{L.minSamples}<input value={f.minSamples} onChange={e => setF({ ...f, minSamples: e.target.value })} /></label>
        <label>{L.minCov}<input value={f.minCov} onChange={e => setF({ ...f, minCov: e.target.value })} /></label>
      </div>
    </details>
  </div>
}

function ModelView({ m, run, L, tz, admin, onRun, onModel, onError }: { m: Model; run: Run | null; L: L; tz: string; admin: boolean; onRun: (r: Run) => void; onModel: (m: Model) => void; onError: (e: unknown) => void }) {
  const f = m.result.fit; const v = m.result.validation
  const [horizon, setHorizon] = useState('90'); const [reason, setReason] = useState('')
  const decide = async (ok: boolean) => {
    try { onModel(await http.post<Model>(`/api/v1/forecast/models/${m.modelId}/${ok ? 'approve' : 'reject'}`, { note: ok ? null : reason })); onError(null) } catch (e) { onError(e) }
  }
  const mkRun = async () => { try { onRun(await http.post<Run>(`/api/v1/forecast/models/${m.modelId}/runs`, { horizonDays: Number(horizon) })); onError(null) } catch (e) { onError(e) } }
  const warns = [...m.result.warnings, ...m.result.acceptanceReasons.map(r => ({ code: 'ACCEPTANCE', message: r }))]
  return <div className="fc-model">
    <div className="kpis">
      <div className="kpi"><span>{L.status}</span><b>{m.validLabel}</b></div>
      <div className="kpi"><span>{L.sn}</span><b>{n2(f.sn)} mm</b><small>{dd(f.tn)}</small></div>
      <div className="kpi"><span>{L.sinf}</span><b>{f.sInf == null ? '—' : `${n2(f.sInf)} ± ${n2(f.sInfSigma)} mm`}</b></div>
      <div className="kpi"><span>{L.remain}</span><b>{n2(f.remaining)} mm</b></div>
      <div className="kpi"><span>{L.ratio}</span><b>{f.ratio == null ? '—' : `${n2(f.ratio * 100)} %`}</b></div>
      <div className="kpi"><span>{L.beta}</span><b>{n2(f.beta1, 4)}</b><small>[{n2(f.beta1Lo, 4)}; {n2(f.beta1Hi, 4)}]</small></div>
      <div className="kpi"><span>{L.t90}</span><b>{dd(m.result.timeTo90)}</b></div>
    </div>
    {warns.length > 0 && <><h4>{L.warn}</h4><ul className="small fc-warn">{warns.map((w, i) => <li key={i}>{w.message}</li>)}</ul></>}
    {f.beta0 != null && f.beta1 != null && f.pairs.length > 0 && <AsaokaSvg f={f} step={m.params.stepDays} L={L} />}
    <RunChart run={run} nodes={f.nodes} L={L} tz={tz} />
    {admin && <div className="toolbar">
      {m.approvalStatus === 'DRAFT' && <><button className="primary" onClick={() => void decide(true)}>{L.approve}</button>
        <input placeholder={L.reason} value={reason} onChange={e => setReason(e.target.value)} /><button onClick={() => void decide(false)} disabled={!reason.trim()}>{L.reject}</button></>}
      <span className="grow" />
      <label className="inline">{L.horizon}<input value={horizon} onChange={e => setHorizon(e.target.value)} inputMode="numeric" /></label>
      <button onClick={() => void mkRun()} disabled={f.sInf == null}>{L.makeRun}</button>
    </div>}
    <h4>{L.valTable}</h4>
    <table className="grid small"><thead><tr><th>{L.h}</th><th className="num">{L.n}</th><th className="num">{L.mae}</th><th className="num">{L.rmse}</th><th className="num">{L.bias}</th><th className="num">{L.base}</th></tr></thead>
      <tbody>{v.byHorizon.map(h => <tr key={h.h}><td>{h.h}</td><td className="num">{h.n}</td><td className="num">{n2(h.mae, 2)}</td><td className="num">{n2(h.rmse, 2)}</td><td className="num">{n2(h.bias, 2)}</td><td className="num">{n2(h.baselineRmse, 2)}</td></tr>)}</tbody></table>
    <details><summary>{L.pairTable} ({f.pairs.length})</summary>
      <div className="scroll table-scroll"><table className="grid small sticky-head"><thead><tr><th>k</th><th>t(k−1)</th><th>t(k)</th><th className="num">S(k−1)</th><th className="num">S(k)</th><th className="num">Ŝ(k)</th><th className="num">e</th><th className="num">r</th><th></th></tr></thead>
        <tbody>{f.pairs.map(p => <tr key={p.k}><td>{p.k}</td><td>{dd(p.tPrev)}</td><td>{dd(p.t)}</td><td className="num">{n2(p.sPrev, 2)}</td><td className="num">{n2(p.s, 2)}</td><td className="num">{n2(p.fit, 2)}</td>
          <td className="num">{n2(p.residual, 3)}</td><td className="num">{n2(p.stdResidual, 2)}</td><td>{p.resampled ? <span className="tag warn">{L.interp}</span> : null}</td></tr>)}</tbody></table></div>
    </details>
  </div>
}

function RunChart({ run, nodes, L, tz }: { run: Run | null; nodes: Node[]; L: L; tz: string }) {
  const series = useMemo<ASeries[]>(() => {
    const s: ASeries[] = [{ label: L.measured, unit: 'mm', gaps: [], points: nodes.filter(n => n.s != null && !n.resampled).map(n => pt(n.t, n.s)) }]
    if (run) {
      const origin = pt(run.originAt, run.outputs.originSettlementMm)
      s.push({ label: L.forecast, unit: 'mm', gaps: [], dashed: true, points: [origin, ...run.series.map(p => pt(p.t, p.value))] })
      if (run.series.some(p => p.lower != null)) {
        s.push({ label: L.lower, unit: 'mm', gaps: [], dashed: true, points: run.series.map(p => pt(p.t, p.lower)) })
        s.push({ label: L.upper, unit: 'mm', gaps: [], dashed: true, points: run.series.map(p => pt(p.t, p.upper)) })
      }
    }
    return s
  }, [run, nodes, L])
  if (series.every(x => x.points.length === 0)) return null
  return <Suspense fallback={null}><AnalysisChart series={series} tz={tz} yNames={{ mm: L.settlementAxis }} />
    {run?.warnings.length ? <ul className="small fc-warn">{run.warnings.map((w, i) => <li key={i}>{w.message}</li>)}</ul> : null}</Suspense>
}

function AsaokaSvg({ f, step, L }: { f: Fit; step: number; L: L }) {
  const b0 = f.beta0!, b1 = f.beta1!
  const vals = f.pairs.flatMap(p => [p.sPrev, p.s]); let lo = Math.min(...vals), hi = Math.max(...vals)
  if (f.sInf != null && f.sInf > hi && f.sInf < hi + 3 * (hi - lo + 1)) hi = f.sInf
  const pad = (hi - lo) * 0.05 || 1; lo -= pad; hi += pad
  const W = 520, H = 340, Lm = 56, B = 40, R = 12, Tm = 12
  const X = (v: number) => Lm + (v - lo) / (hi - lo) * (W - Lm - R), Y = (v: number) => H - B - (v - lo) / (hi - lo) * (H - B - Tm)
  const ticks = Array.from({ length: 6 }, (_, i) => lo + (hi - lo) * i / 5)
  return <figure className="tl-asaoka">
    <figcaption><b>{L.asaTitle}</b> · S(k) = {n2(b0, 3)} + {n2(b1, 5)}·S(k−1){f.sInf != null && <> · S∞ = {n2(f.sInf)} mm</>} · Δt = {step} · {f.pairs.length} {L.pairs}</figcaption>
    <svg viewBox={`0 0 ${W} ${H}`} className="tk-chart" role="img" aria-label={L.asaTitle}>
      {ticks.map((v, i) => <g key={i}><line className="tk-grid" x1={X(v)} x2={X(v)} y1={Tm} y2={H - B} /><line className="tk-grid" x1={Lm} x2={W - R} y1={Y(v)} y2={Y(v)} />
        <text className="tk-ax" x={X(v)} y={H - B + 14} textAnchor="middle">{v.toFixed(0)}</text><text className="tk-ax" x={Lm - 6} y={Y(v) + 4} textAnchor="end">{v.toFixed(0)}</text></g>)}
      <text className="tk-ax" x={(Lm + W - R) / 2} y={H - 6} textAnchor="middle">S(k−1) (mm)</text>
      <text className="tk-ax" x={14} y={(Tm + H - B) / 2} textAnchor="middle" transform={`rotate(-90 14 ${(Tm + H - B) / 2})`}>S(k) (mm)</text>
      <line className="tk-lim" x1={X(lo)} y1={Y(lo)} x2={X(hi)} y2={Y(hi)} />
      <line className="tk-cos" x1={X(lo)} y1={Y(b0 + b1 * lo)} x2={X(hi)} y2={Y(b0 + b1 * hi)} />
      {f.pairs.map((p, i) => <circle key={i} className={'tk-pt' + (p.resampled ? ' tk-x' : '')} cx={X(p.sPrev)} cy={Y(p.s)} r={3} />)}
      {f.sInf != null && <circle cx={X(f.sInf)} cy={Y(f.sInf)} r={5} className="tk-pt bad" />}
      <g className="tk-leg" transform={`translate(${Lm + 10},${Tm + 10})`}><line x1={0} x2={22} y1={0} y2={0} className="tk-cos" /><text x={26} y={4}>{L.reg}</text>
        <line x1={90} x2={112} y1={0} y2={0} className="tk-lim" /><text x={116} y={4}>{L.line45}</text></g>
    </svg>
  </figure>
}
