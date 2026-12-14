import { lazy, Suspense, useCallback, useEffect, useMemo, useState, type ComponentProps } from 'react'
import type { Project } from '../../api'
import type { APoint } from '../../AnalysisChart'
// ECharts là gói riêng (04/12/2026) – trước đây import tĩnh ở đây kéo cả thư viện biểu đồ vào gói đầu
const Chart = lazy(() => import('../../AnalysisChart').then(m => ({ default: m.AnalysisChart })))
const AnalysisChart = (p: ComponentProps<typeof Chart>) => <Suspense fallback={<div className="chart" />}><Chart {...p} /></Suspense>
import { ds, type Any, type DamSummary, type RunDetail, type RunRow } from '../../damsafe'
import { msg, tx, type MsgRef } from '../../lang/tx'
import { ErrorBox, Ico } from '../../ui'
import { EVIDENCE_LABEL, fmtT, lbl, MECH_LABEL, num, ROLE_LABEL, type Layer } from './DamSafe'

const MODULE_LABEL: Record<string, MsgRef> = {
  HST: msg('Chuyển vị đập (HST)'), SEEPAGE: msg('Áp lực nước – cột nước, gradient'), UPLIFT: msg('Áp lực đẩy nổi'), FLOW: msg('Lưu lượng thấm'), DRAIN: msg('Hiệu quả thoát nước'),
  EROSION: msg('Sàng lọc xói ngầm'), JOINT: msg('Khe / vết nứt'), THERMAL: msg('Nhiệt độ – biến dạng – ứng suất'), STABILITY: msg('Ổn định trượt / lật'),
  SECTION_FEM: msg('FEM mặt cắt (nhiệt – đàn hồi)'), ARCH3D: msg('Đập vòm 3D'), WEDGE: msg('Khối nêm vai đập'), EVIDENCE: msg('Bằng chứng theo cơ chế'),
}
const ST_CLS: Record<string, string> = { VALID: 'ok', PROVISIONAL: 'warn', REVIEW_REQUIRED: 'warn', INSUFFICIENT_DATA: 'warn', OUT_OF_DOMAIN: 'warn', NOT_APPLICABLE: '', MODEL_INVALID: 'err', CALCULATION_FAILED: 'err' }
const ST_LABEL: Record<string, MsgRef> = {
  VALID: msg('Hợp lệ'), PROVISIONAL: msg('Tạm thời'), REVIEW_REQUIRED: msg('Cần rà soát'), INSUFFICIENT_DATA: msg('Chưa đủ dữ liệu'), OUT_OF_DOMAIN: msg('Ngoài miền kiểm định'),
  NOT_APPLICABLE: msg('Không áp dụng'), MODEL_INVALID: msg('Mô hình không hợp lệ'), CALCULATION_FAILED: msg('Lỗi tính'),
}
const StTag = ({ s }: { s: string }) => <span className={'tag ' + (ST_CLS[s] ?? '')}>{lbl(ST_LABEL, s)}</span>
const ap = (t: string, v: number | null): APoint => ({ t, v, q: 'GOOD', flags: [], inc: true })

export function DsAnalysis({ p, d, layer, tz, admin }: { p: Project; d: DamSummary; layer: Layer; tz: string; admin: boolean }) {
  const [rows, setRows] = useState<RunRow[] | null>(null); const [sel, setSel] = useState<string | null>(null); const [run, setRun] = useState<RunDetail | null>(null)
  const [err, setErr] = useState<unknown>(null); const [job, setJob] = useState<string | null>(null)
  const load = useCallback(() => { ds.runs(p.projectId, d.damId).then(r => { setRows(r); setSel(s => s ?? r.find(x => x.module === 'HST')?.runId ?? r[0]?.runId ?? null) }, setErr) }, [p.projectId, d.damId])
  useEffect(load, [load])
  useEffect(() => { if (sel) ds.runDetail(p.projectId, sel).then(setRun, setErr); else setRun(null) }, [p.projectId, sel])
  useEffect(() => {
    if (!job) return
    const h = window.setInterval(async () => {
      try { const j = await ds.job(p.projectId, job); if (j.status === 'DONE' || j.status === 'FAILED') { window.clearInterval(h); setJob(null); if (j.error) setErr(new Error(j.error)); load() } }
      catch (e) { window.clearInterval(h); setJob(null); setErr(e) }
    }, 3000)
    return () => window.clearInterval(h)
  }, [job, p.projectId, load])
  const groups = useMemo(() => { const m = new Map<string, RunRow[]>(); for (const r of rows ?? []) m.set(r.module, [...(m.get(r.module) ?? []), r]); return [...m.entries()] }, [rows])
  return <div className="ds-analysis">
    <aside className="card ds-runs">
      {admin && <div className="actions"><button className="primary" disabled={!!job} onClick={async () => { try { const r = await ds.run(p.projectId, d.damId); setJob(r.jobId) } catch (e) { setErr(e) } }}>
        {job ? tx('Đang phân tích…') : tx('Chạy phân tích ngay')}</button></div>}
      <p className="muted small">{tx('Phân tích tự chạy định kỳ trên máy chủ (tiến trình riêng); kết quả lưu bất biến theo phiên bản.')}</p>
      {rows === null ? <p className="muted">…</p> : rows.length === 0 ? <p className="muted">{tx('Chưa có kết quả phân tích.')}</p> :
        groups.map(([m, rs]) => <div key={m} className="ds-group"><h4>{lbl(MODULE_LABEL, m)}</h4>
          {rs.map(r => <button key={r.runId} className={'ds-run' + (sel === r.runId ? ' on' : '')} onClick={() => setSel(r.runId)}>
            <span>{r.subject === '*' ? tx('Toàn đập') : r.subject}</span><StTag s={r.status} /><small className="muted">{r.summary}</small></button>)}</div>)}
    </aside>
    <section className="card ds-run-view">
      <ErrorBox error={err} />
      {!run ? <p className="muted">{tx('Chọn một kết quả.')}</p> : <>
        <h3>{lbl(MODULE_LABEL, run.module)} – {run.subject === '*' ? tx('Toàn đập') : run.subject} <StTag s={run.status} /></h3>
        {layer !== 'WORKER' && <p className="muted small">{tx('Phiên bản thuật toán {a} · cấu hình r{b} · tính lúc {c} · dữ liệu {d}', { a: run.algorithmVersion, b: run.configRevision, c: fmtT(run.calculatedAt, tz), d: run.inputFingerprint.slice(0, 12) })}</p>}
        <RunView r={run} layer={layer} tz={tz} />
        {layer === 'ENGINEER' && <details><summary>{tx('Dữ liệu kết quả đầy đủ (JSON)')}</summary><pre className="ds-json">{JSON.stringify(run.result, null, 2).slice(0, 200000)}</pre></details>}
      </>}
    </section>
  </div>
}

function RunView({ r, layer, tz }: { r: RunDetail; layer: Layer; tz: string }) {
  const x: Any = r.result
  if (x?.reason && typeof x.reason === 'string' && !x.result) return <div className="alert warn">{x.reason}</div>
  switch (r.module) {
    case 'HST': return <HstView x={x} layer={layer} tz={tz} />
    case 'STABILITY': return <StabilityView x={x} layer={layer} />
    case 'UPLIFT': return <UpliftView x={x} />
    case 'SEEPAGE': return <SeepageView x={x} tz={tz} />
    case 'FLOW': return x.series ? <><Kv rows={[[tx('Quan hệ'), `Q ≈ ${num(x.c, 4)}·ΔH^${num(x.n, 3)}`], [tx('R²'), num(x.r2, 3)], [tx('Xu thế phần dư'), `${num((x.trendPerYear ?? 0) * 100, 1)} %/${tx('năm')}`]]} />
      <AnalysisChart tz={tz} series={[{ label: tx('Phần dư log Q (lệch so với quan hệ)'), unit: '', points: x.series.map((s: Any) => ap(s.t, s.res)), gaps: [] }]} />
      <p className="muted small">{tx('Q tăng cùng cột nước là bình thường; chỉ lưu lượng tăng ở CÙNG cột nước mới là dấu hiệu cần xem xét.')}</p></> : null
    case 'DRAIN': return <Kv rows={[[tx('Chỉ số giảm cột nước – ban đầu'), num(x.di?.baseline, 3)], [tx('Gần đây (cùng mực nước hồ)'), num(x.di?.recent, 3)], [tx('Thay đổi'), num(x.di?.change, 3)], [tx('Ghi chú'), x.di?.reason ?? '—']]} />
    case 'EROSION': return <><Kv rows={[[tx('Bằng chứng'), lbl(EVIDENCE_LABEL, x.evidence)], [tx('Xác minh khẩn'), x.urgentVerification ? tx('CÓ') : tx('không')]]} />
      <List title={tx('Ủng hộ')} items={x.supporting} /><List title={tx('Phản bác')} items={x.against} /><List title={tx('Thiếu bằng chứng')} items={x.gaps} /></>
    case 'JOINT': return x.fit ? <><Kv rows={[[tx('Phân loại'), jointCls(x.fit.classification)], [tx('Hệ số nhiệt b'), `${num(x.fit.bTemp, 4)} ${x.unit}/°C`],
      [tx('Xu thế không hồi phục c'), `${num(x.fit.cTimePerYear, 4)} ${x.unit}/${tx('năm')}`], [tx('Độ lệch chuẩn phần dư'), num(x.fit.sigma, 4)], [tx('Biên độ do nhiệt'), num(x.fit.thermalAmplitude, 3)]]} />
      {x.series && <AnalysisChart tz={tz} series={[{ label: tx('Độ mở khe'), unit: x.unit, points: x.series.map((s: Any) => ap(s.t, s.w)), gaps: [] },
        { label: tx('Nhiệt độ'), unit: '°C', points: x.series.map((s: Any) => ap(s.t, s.temp)), gaps: [], dashed: true }]} />}</> : <div className="alert warn">{x.reason}</div>
    case 'THERMAL': return x.rows ? <div className="table-wrap"><table className="grid small"><thead><tr><th>{tx('Vị trí')}</th><th>{tx('Vai trò')}</th><th className="num">ε {tx('tổng')}</th><th className="num">ε {tx('cơ học')}</th><th className="num">σ (MPa)</th><th>{tx('Trạng thái')}</th><th>{tx('Ghi chú')}</th></tr></thead>
      <tbody>{x.rows.map((q: Any, i: number) => <tr key={i}><td>{q.point}</td><td>{lbl(ROLE_LABEL, q.role ?? '')}</td><td className="num">{num(q.total ?? q.strain, 1)}</td><td className="num">{num(q.mechanical, 1)}</td><td className="num">{num(q.stressMpa, 2)}</td>
        <td><StTag s={q.status} /></td><td className="small">{q.note ?? q.reason ?? ''}</td></tr>)}</tbody></table></div>
      : x.sensors ? <><p className="muted small">{x.note}</p><Kv rows={x.sensors.map((s: Any) => [s.name, `${num(s.t, 1)} °C (x ${num(s.x, 1)}, y ${num(s.y, 1)} m)`])} /></> : null
    case 'SECTION_FEM': return <FemView x={x} />
    case 'ARCH3D': return <><Kv rows={[[tx('Độ sâu nước'), `${num(x.waterDepth, 2)} m`], [tx('Chuyển vị hướng tâm giữa đỉnh vòm'), `${num(x.crownRadialMm, 2)} mm`], [tx('Chuyển vị hướng tâm đỉnh đập'), `${num(x.crownTopRadialMm, 2)} mm`],
      [tx('Ứng suất vòng nén lớn nhất'), `${num(x.hoopCompressionMPa, 2)} MPa`], [tx('Ứng suất vòng kéo lớn nhất'), `${num(x.hoopTensionMPa, 2)} MPa`], [tx('Ứng suất đứng kéo lớn nhất'), `${num(x.verticalTensionMPa, 2)} MPa`],
      [tx('Lực đẩy vai trái (kN)'), (x.leftThrustKN ?? []).map((v: number) => num(v, 0)).join(' / ')], [tx('Lực đẩy vai phải (kN)'), (x.rightThrustKN ?? []).map((v: number) => num(v, 0)).join(' / ')]]} />
      <p className="muted small">{x.reason} {x.note}</p></>
    case 'WEDGE': return <Kv rows={[[tx('Hệ số an toàn'), num(x.result?.fs, 2)], [tx('Yêu cầu của dự án'), num(x.wedge?.requiredFs, 2)], [tx('Đạt yêu cầu'), x.meets == null ? '—' : x.meets ? tx('đạt') : tx('KHÔNG đạt')],
      [tx('Lực pháp tuyến N1 / N2 (kN)'), `${num(x.result?.n1, 0)} / ${num(x.result?.n2, 0)}`], [tx('Ghi chú'), x.result?.reason ?? '—']]} />
    case 'EVIDENCE': return <EvidenceView x={x} />
    default: return null
  }
}

const jointCls = (c: string) => ({ MO_DAN: tx('Mở dần (sau khi tách nhiệt)'), DONG_DAN: tx('Đóng dần'), KHE_NHIET_CHU_KY: tx('Khe nhiệt chu kỳ'), ON_DINH: tx('Ổn định'), CHUA_DU_CHU_KY: tx('Chưa đủ một chu kỳ năm') } as Record<string, string>)[c] ?? c
function Kv({ rows }: { rows: [string, string][] }) { return <div className="kv">{rows.map(([k, v], i) => <div key={i}><span>{k}</span><b>{v}</b></div>)}</div> }
function List({ title, items }: { title: string; items?: string[] }) { return items && items.length > 0 ? <><h4>{title}</h4><ul className="small">{items.map((s, i) => <li key={i}>{s}</li>)}</ul></> : null }

function HstView({ x, layer, tz }: { x: Any; layer: Layer; tz: string }) {
  const r = x.result
  if (!r?.selected) return <div className="alert warn">{r?.reason ?? x.reason}</div>
  const pts: Any[] = r.points
  const flagged = pts.filter(q => q.flag)
  return <>
    {layer === 'WORKER' ? <div className={'alert ' + (flagged.length ? 'warn' : 'ok')}>{flagged.length
      ? tx('{a} lần đo nằm ngoài khoảng dự kiến – CẦN XÁC MINH (thiết bị / hiện trường). Không tự kết luận mất an toàn.', { a: flagged.length })
      : tx('Chuyển vị nằm trong khoảng dự kiến của mô hình HST.')}</div> : null}
    <AnalysisChart tz={tz} series={[{ label: tx('Đo'), unit: x.unit, points: pts.map(q => ({ t: q.t, v: q.observed, q: q.flag ? 'SUSPECT' : 'GOOD', flags: q.flag ? ['OUTSIDE'] : [], inc: true })), gaps: [] },
      { label: tx('Mô hình HST'), unit: x.unit, points: pts.map(q => ap(q.t, q.predicted)), gaps: [], dashed: true }]} />
    {layer !== 'WORKER' && <>
      <Kv rows={[[tx('Mô hình chọn'), `p = ${r.selected.hDegree}, m = ${r.selected.harmonics}, ${r.selected.timeLog ? 'τ + log(1+τ/τref)' : 'τ'}`],
        [tx('RMSE ngoài mẫu / đối chứng'), `${num(r.selected.rmse, 3)} / ${num(r.selected.baselineRmse, 3)} ${x.unit}`], [tx('Độ phủ khoảng 90 %'), r.selected.coverage90 == null ? '—' : `${num(r.selected.coverage90 * 100, 0)} %`],
        [tx('Miền mực nước huấn luyện'), `${num(r.hMin, 2)} – ${num(r.hMax, 2)} m`], [tx('Xu thế thời gian hiện tại'), `${num(r.trendPerYear, 3)} ${x.unit}/${tx('năm')}`],
        [tx('Durbin–Watson'), num(r.durbinWatson, 2)], [tx('Số lần đo'), String(r.n)]]} />
      <AnalysisChart tz={tz} series={[{ label: tx('Thủy tĩnh H'), unit: x.unit, points: pts.map(q => ap(q.t, q.hydro)), gaps: [] },
        { label: tx('Mùa S'), unit: x.unit, points: pts.map(q => ap(q.t, q.season)), gaps: [], dashed: true }]} />
      <h4>{tx('Ứng viên (chọn theo sai số ngoài mẫu, ưu tiên đơn giản – không theo R²)')}</h4>
      <div className="table-wrap"><table className="grid small"><thead><tr><th>p</th><th>m</th><th>log</th><th className="num">RMSE</th><th className="num">{tx('Đối chứng')}</th><th className="num">VIF max</th><th>{tx('Loại vì')}</th></tr></thead>
        <tbody>{r.candidates.map((c: Any, i: number) => <tr key={i} className={c.hDegree === r.selected.hDegree && c.harmonics === r.selected.harmonics && c.timeLog === r.selected.timeLog ? 'on' : ''}>
          <td>{c.hDegree}</td><td>{c.harmonics}</td><td>{c.timeLog ? '✓' : ''}</td><td className="num">{num(c.rmse, 3)}</td><td className="num">{num(c.baselineRmse, 3)}</td><td className="num">{num(c.maxVif, 1)}</td><td className="small">{c.rejected ?? ''}</td></tr>)}</tbody></table></div>
    </>}
    <List title={tx('Ghi chú')} items={r.warnings} />
  </>
}

function StabilityView({ x, layer }: { x: Any; layer: Layer }) {
  const r = x.result
  if (!r || r.status !== 'VALID') return <div className="alert warn">{r?.reason ?? x.reason}</div>
  return <>
    <div className={'alert ' + (r.meetsRequirement === false ? 'err' : r.meetsRequirement ? 'ok' : 'warn')}>
      {r.meetsRequirement == null ? tx('Hệ số trượt {a} – dự án chưa nhập hệ số yêu cầu cho tổ hợp này.', { a: num(r.slidingFs, 2) })
        : r.meetsRequirement ? tx('Hệ số trượt {a} ≥ yêu cầu {b} của dự án (tổ hợp {c}).', { a: num(r.slidingFs, 2), b: num(r.requiredSlidingFs, 2), c: x.loadCase.name })
          : tx('Hệ số trượt {a} < yêu cầu {b} của dự án (tổ hợp {c}) – cần kỹ sư xem xét.', { a: num(r.slidingFs, 2), b: num(r.requiredSlidingFs, 2), c: x.loadCase.name })}</div>
    <Kv rows={[[tx('Mực nước thượng / hạ lưu trên đáy'), `${num(x.headUp, 2)} / ${num(x.headDown, 2)} m`], [tx('Đẩy nổi'), `${num(r.uplift, 0)} kN/m (${x.upliftSource === 'MEASURED' ? tx('thực đo') : tx('thiết kế')})`],
      [tx('Lực pháp tuyến hữu hiệu N'), `${num(r.nEffective, 0)} kN/m`], [tx('Tổng lực ngang'), `${num(r.sumH, 0)} kN/m`], [tx('Hợp lực cách mũi'), `${num(r.resultantFromToe, 2)} m (${r.inMiddleThird ? tx('trong lõi') : tx('ngoài lõi')})`],
      [tx('Ứng suất nền gót / mũi'), `${num(r.sigmaHeel, 0)} / ${num(r.sigmaToe, 0)} kPa`], [tx('Chiều dài nứt đáy'), `${num(r.crackLength, 2)} m`], [tx('Tỷ số chống lật'), num(r.overturningRatio, 2)],
      [tx('Sức kháng (c, φ) – nguồn'), x.strengthSource ?? tx('chưa ghi nguồn')]]} />
    {layer !== 'WORKER' && <div className="table-wrap"><table className="grid small"><thead><tr><th>{tx('Lực')}</th><th className="num">Fx (kN/m)</th><th className="num">Fy (kN/m)</th><th className="num">x (m)</th><th className="num">y (m)</th></tr></thead>
      <tbody>{r.forces.map((f: Any, i: number) => <tr key={i}><td>{f.name}</td><td className="num">{num(f.fx, 1)}</td><td className="num">{num(f.fy, 1)}</td><td className="num">{num(f.x, 2)}</td><td className="num">{num(f.y, 2)}</td></tr>)}</tbody></table></div>}
    <List title={tx('Ghi chú')} items={r.notes} />
  </>
}

/** Biểu đồ phân bố áp lực đẩy nổi dưới đáy: thiết kế (nét đứt) và thực đo nội suy (liền) – SVG tự vẽ (trục x là chiều dài đáy). */
function UpliftView({ x }: { x: Any }) {
  if (!x.design) return <div className="alert warn">{x.reason ?? x.note}</div>
  const B = x.baseLength as number
  const des: [number, number][] = x.design.points.map((q: Any) => [q.item1, q.item2]); const mea: [number, number][] | null = x.measured ? x.measured.points.map((q: Any) => [q.item1, q.item2]) : null
  const umax = Math.max(...des.map(q => q[1]), ...(mea ?? []).map(q => q[1]), 1)
  const W = 640, H = 220, pad = 40, sx = (v: number) => pad + (v / B) * (W - 2 * pad), sy = (u: number) => 20 + (u / umax) * (H - 60)
  const path = (pts: [number, number][]) => pts.map((q, i) => `${i ? 'L' : 'M'}${sx(q[0]).toFixed(1)},${sy(q[1]).toFixed(1)}`).join(' ')
  return <>
    <svg className="ds-svg" viewBox={`0 0 ${W} ${H}`} role="img" aria-label={tx('Phân bố áp lực đẩy nổi dưới đáy')}>
      <line x1={pad} y1={20} x2={W - pad} y2={20} className="ds-axis" />
      <text x={pad} y={14} className="ds-lbl">{tx('Gót thượng lưu')}</text><text x={W - pad} y={14} textAnchor="end" className="ds-lbl">{tx('Mũi hạ lưu')} ({num(B, 1)} m)</text>
      <path d={path(des)} className="ds-line dash" /><text x={W - pad} y={H - 8} textAnchor="end" className="ds-lbl">{tx('nét đứt: thiết kế · nét liền: thực đo nội suy')} · max {num(umax, 0)} kPa</text>
      {mea && <path d={path(mea)} className="ds-line" />}
      {mea && mea.map((q, i) => <circle key={i} cx={sx(q[0])} cy={sy(q[1])} r={3} className="ds-dot" />)}
    </svg>
    <Kv rows={[[tx('Tổng đẩy nổi thiết kế'), `${num(x.design.u, 0)} kN/m`], [tx('Tổng đẩy nổi thực đo'), x.measured ? `${num(x.measured.u, 0)} kN/m` : '—'],
      [tx('Tỷ số thực đo / thiết kế'), x.ratio == null ? '—' : `${num(x.ratio * 100, 0)} %`], [tx('Vị trí hợp lực thực đo từ gót'), x.measured ? `${num(x.measured.xu, 2)} m` : '—']]} />
    <p className="muted small">{x.note}</p>
  </>
}

function SeepageView({ x, tz }: { x: Any; tz: string }) {
  return <>
    <div className="table-wrap"><table className="grid small"><thead><tr><th>{tx('Đầu đo')}</th><th>{tx('Vai trò')}</th><th>{tx('Mặt cắt')}</th><th>{tx('Vùng thủy lực')}</th><th className="num">{tx('Cao độ đầu đo')}</th><th className="num">{tx('Cột nước tổng H (m)')}</th><th>{tx('Lúc')}</th><th>{tx('Trạng thái')}</th></tr></thead>
      <tbody>{x.heads.map((h: Any, i: number) => <tr key={i}><td>{h.point}</td><td>{lbl(ROLE_LABEL, h.role)}</td><td>{h.section ?? '—'}</td><td>{h.zone ?? '—'}</td><td className="num">{num(h.tip, 2)}</td>
        <td className="num">{num(h.head, 3)}</td><td>{fmtT(h.last, tz)}</td><td><StTag s={h.status} />{h.reason && <div className="muted small">{h.reason}</div>}</td></tr>)}</tbody></table></div>
    {x.gradients?.length > 0 && <><h4>{tx('Gradient thấm (chỉ trong cùng vùng thủy lực)')}</h4><div className="table-wrap"><table className="grid small"><thead><tr><th>{tx('Từ')}</th><th>{tx('Đến')}</th><th>{tx('Vùng')}</th><th className="num">i</th><th>{tx('Trạng thái')}</th></tr></thead>
      <tbody>{x.gradients.map((g: Any, i: number) => <tr key={i}><td>{g.from}</td><td>{g.to}</td><td>{g.zone}</td><td className="num">{num(g.gradient, 4)}</td><td><StTag s={g.status} /></td></tr>)}</tbody></table></div></>}
  </>
}

/** Lưới FEM tô theo ứng suất chính σ1 (kéo dương) – thang màu tuần tự một chiều + chú thích số (không dùng màu làm tín hiệu duy nhất). */
function FemView({ x }: { x: Any }) {
  if (!x.mesh) return <div className="alert warn">{x.reason}</div>
  const X: number[] = x.mesh.x, Y: number[] = x.mesh.y, T: number[][] = x.mesh.tri, S: number[] = x.s1
  const minX = Math.min(...X), maxX = Math.max(...X), minY = Math.min(...Y), maxY = Math.max(...Y)
  const W = 560, H = Math.max(200, Math.min(520, W * (maxY - minY) / Math.max(1e-9, maxX - minX))), pad = 10
  const k = Math.min((W - 2 * pad) / Math.max(1e-9, maxX - minX), (H - 2 * pad) / Math.max(1e-9, maxY - minY))
  const lo = Math.min(...S), hi = Math.max(...S)
  const col = (v: number) => { const t = hi > lo ? (v - lo) / (hi - lo) : 0; const l = 92 - t * 55; return `hsl(${210 - t * 200} 70% ${l}%)` }
  return <>
    <svg className="ds-svg" viewBox={`0 0 ${W} ${H}`} role="img" aria-label={tx('Ứng suất chính σ1 trên mặt cắt')}>
      {T.map((t, i) => <polygon key={i} points={t.map(n => `${(pad + (X[n] - minX) * k).toFixed(1)},${(H - pad - (Y[n] - minY) * k).toFixed(1)}`).join(' ')} fill={col(S[i])} className="ds-tri" />)}
    </svg>
    <Kv rows={[[tx('σ1 (kéo) lớn nhất'), `${num(x.maxPrincipalTensionMPa, 2)} MPa`], [tx('σ3 (nén) lớn nhất'), `${num(x.maxPrincipalCompressionMPa, 2)} MPa`], [tx('Thang màu'), `${num(lo, 2)} → ${num(hi, 2)} MPa`],
      [tx('Lưới'), tx('{a} nút, {b} phần tử', { a: x.nodes, b: x.elements })], [tx('Nhiệt'), x.thermal], [tx('Bộ giải'), `${x.solver?.iterations} ${tx('vòng')}, ${x.solver?.converged ? tx('hội tụ') : tx('KHÔNG hội tụ')}`]]} />
    <p className="muted small">{x.note}</p>
  </>
}

function EvidenceView({ x }: { x: Any }) {
  const a: Any[] = x.assessments ?? []
  return a.length === 0 ? <p className="muted">{tx('Không có phát hiện.')}</p> : <div className="table-wrap"><table className="grid small"><thead><tr><th>{tx('Cơ chế')}</th><th>{tx('Vị trí')}</th><th>{tx('Bằng chứng')}</th><th>{tx('Ủng hộ')}</th><th>{tx('Phản bác')}</th><th>{tx('Diễn giải khả dĩ')}</th></tr></thead>
    <tbody>{a.map((m, i) => <tr key={i}><td>{lbl(MECH_LABEL, m.mechanism)}</td><td>{m.location}</td><td>{lbl(EVIDENCE_LABEL, m.status)}{m.conflict && <span className="tag warn">{tx('mâu thuẫn')}</span>}</td>
      <td className="small">{m.supporting.map((f: Any) => f.description).join('; ')}</td><td className="small">{m.refuting.map((f: Any) => f.description).join('; ')}</td>
      <td className="small">{m.interpretations.join(' / ')}{m.gaps.length > 0 && <div className="muted">{m.gaps.join('; ')}</div>}</td></tr>)}</tbody></table></div>
}

// ============================================================ OC-02 sơ đồ mặt cắt
export function DsDiagram({ p, d, tz }: { p: Project; d: DamSummary; tz: string }) {
  const [sec, setSec] = useState(d.sections[0]?.code ?? ''); const [pick, setPick] = useState<string | null>(null); const [err] = useState<unknown>(null)
  const s = d.sections.find(x => x.code === sec)
  const onSection = d.sensors.filter(q => q.section === sec && q.x != null && q.y != null)
  const noPos = d.sensors.filter(q => q.x == null || q.y == null || !q.section)
  const level = d.sensors.find(q => q.role === 'RESERVOIR_UP')?.value; const tail = d.sensors.find(q => q.role === 'RESERVOIR_DOWN')?.value
  void p
  if (!s) return <section className="card"><p className="muted">{tx('Chưa khai báo mặt cắt – vào Cấu hình đập để thêm hình học mặt cắt.')}</p></section>
  const xs = s.polygon.map(q => q[0]), ys = s.polygon.map(q => q[1])
  const minX = Math.min(...xs) - 10, maxX = Math.max(...xs) + 10, minY = Math.min(0, ...ys), maxY = Math.max(...ys) + 5
  const W = 720, H = 380, k = Math.min(W / (maxX - minX), H / (maxY - minY))
  const px = (x: number) => (x - minX) * k, py = (y: number) => H - (y - minY) * k
  const qc = (q: string) => q === 'ACCEPTED' ? 'ok' : q === 'REVIEW_REQUIRED' ? 'warn' : 'err'
  const sel = d.sensors.find(q => q.measurementId === pick)
  return <section className="card">
    <ErrorBox error={err} />
    {d.sections.length > 1 && <div className="seg">{d.sections.map(x => <button key={x.code} className={x.code === sec ? 'on' : ''} onClick={() => setSec(x.code)}>{x.code}</button>)}</div>}
    <svg className="ds-svg ds-section" viewBox={`0 0 ${W} ${H}`} role="img" aria-label={tx('Sơ đồ mặt cắt {a}', { a: s.name })}>
      {level != null && <rect x={0} y={py(level - s.baseElevation)} width={px(0)} height={H - py(level - s.baseElevation)} className="ds-water" />}
      {tail != null && <rect x={px(Math.max(...xs))} y={py(tail - s.baseElevation)} width={W - px(Math.max(...xs))} height={H - py(tail - s.baseElevation)} className="ds-water" />}
      <polygon points={s.polygon.map(q => `${px(q[0]).toFixed(1)},${py(q[1]).toFixed(1)}`).join(' ')} className="ds-concrete" />
      {onSection.map(q => <g key={q.measurementId + q.role} className={'ds-pt ' + qc(q.quality)} onClick={() => setPick(q.measurementId)} tabIndex={0} role="button" aria-label={q.point}>
        <circle cx={px(q.x!)} cy={py(q.y!)} r={6} /><text x={px(q.x!) + 8} y={py(q.y!) - 6} className="ds-lbl">{q.point}</text></g>)}
    </svg>
    <p className="muted small">{tx('Chấm tròn: cảm biến (xanh: có số liệu · vàng: cần kiểm tra · đỏ: mất / cũ dữ liệu) – có nhãn tên. Vùng xanh nhạt: nước thượng / hạ lưu theo số đo mới nhất.')}</p>
    {sel && <div className="kv"><div><span>{tx('Vị trí')}</span><b>{sel.point}</b></div><div><span>{tx('Vai trò')}</span><b>{lbl(ROLE_LABEL, sel.role)}</b></div>
      <div><span>{tx('Giá trị mới nhất')}</span><b>{num(sel.value, 3)} {sel.unit}</b></div><div><span>{tx('Lúc')}</span><b>{fmtT(sel.last, tz)}</b></div></div>}
    {noPos.length > 0 && <div className="alert warn small"><Ico name="pin" /> {tx('Chưa xác định vị trí trên sơ đồ')}: {noPos.map(q => q.point).join(', ')}</div>}
  </section>
}
