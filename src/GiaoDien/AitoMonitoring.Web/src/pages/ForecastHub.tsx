import { lazy, Suspense, useCallback, useContext, useEffect, useMemo, useState } from 'react'
import { api, http, type Me, type Project } from '../api'
import type { ASeries } from '../AnalysisChart'
import { LangContext } from '../i18n'
import { useSharedProject } from '../nav'
import { ErrorBox } from '../ui'
import { ForecastTab } from './ForecastTab'
import { ArtCard, type ArtKind } from '../ModuleArt'

const AnalysisChart = lazy(() => import('../AnalysisChart').then(m => ({ default: m.AnalysisChart })))

// Dữ liệu › "Phân tích – dự báo" (28/11/2026): 5 bài toán (G0-TONG/02 §3) trên một trang. Lún: nền đắp (Asaoka…), công trình, hố đào; Đập: chuyển vị, thấm.
const T = {
  vi: {
    title: 'Phân tích – dự báo', project: 'Dự án', gLun: 'Lún', gDap: 'Đập',
    notSafety: 'Kết quả là ước lượng thống kê từ số liệu quan trắc – không phải kết luận an toàn công trình/đập; cần kỹ sư có thẩm quyền đánh giá.',
    tForecast: 'Dự báo', tSpace: 'Không gian (lún, lún lệch, nghiêng, mặt cắt)', tGrad: 'Gradient thấm', tLag: 'Tương quan – độ trễ',
    target: 'Chuỗi mục tiêu', noTarget: 'Chưa có chuỗi mục tiêu – gắn vai trò ở Cài đặt › Dự án › Phân tích – dự báo.', algo: 'Thuật toán', off: 'chưa kích hoạt',
    from: 'Từ', to: 'Đến', vh: 'Thời hạn kiểm định (ngày)', hdeg: 'Bậc mực nước', harm: 'Cặp điều hòa mùa', trend: 'Có xu thế (Kalman)', drivers: 'Chuỗi điều khiển',
    auto: '— tự chọn —', crit: 'Tiêu chí chấp nhận (kỹ sư nhập; trống = chưa kiểm định)', maxRmse: 'RMSE tối đa', maxMae: 'MAE tối đa', minN: 'Số mẫu tối thiểu', minCov: 'Độ phủ 90 % tối thiểu (0–1)',
    build: 'Lập mô hình', status: 'Trạng thái', approve: 'Duyệt mô hình', reject: 'Từ chối', reason: 'Lý do từ chối', coef: 'Hệ số', value: 'Giá trị', notes: 'Ghi chú mô hình',
    val: 'Kiểm định cuốn chiếu (ngoài mẫu)', hz: 'Thời hạn ≤ (ngày)', base: 'RMSE đối chứng', cov: 'Độ phủ 90 %', scen: 'Kịch bản điều khiển', hold: 'Giữ nguyên giá trị cuối',
    linear: 'Tuyến tính tới giá trị', series: 'Chuỗi kịch bản (ngày;giá trị mỗi dòng)', clim: 'Trung bình nhiều năm (nhiệt độ, mưa)', horizon: 'Thời hạn dự báo (ngày)', step: 'Bước (ngày)',
    run: 'Dự báo', runs: 'Các lần dự báo', models: 'Mô hình đã lập', at: 'Lập lúc', show: 'Xem', measured: 'Thực đo', forecast: 'Dự báo', lower: 'Cận dưới 90 %', upper: 'Cận trên 90 %',
    origin: 'Gốc', target2: 'Đích', change: 'Thay đổi', assumptions: 'Giả định kịch bản', warn: 'Cảnh báo', none: '—', noRuns: 'Chưa có lần dự báo.',
    approved: 'Đã duyệt', draft: 'Chưa duyệt', rejected: 'Từ chối', viewerNote: 'Khách hàng chỉ xem các lần dự báo vận hành của mô hình đã được kỹ sư AITOGY duyệt.',
    atTime: 'Thời điểm', group: 'Nhóm / mặt cắt (trống = tất cả)', rateDays: 'Tốc độ trong (ngày)', analyze: 'Phân tích', mark: 'Mốc', settle: 'Lún (mm)', rate: 'Tốc độ (mm/ngày)',
    offset: 'Khoảng cách (m)', plane: 'Mặt phẳng lún', tilt: 'Góc nghiêng', dir: 'Hướng lún nhiều hơn (phương vị)', slope: 'Độ dốc dây cung', pairs: 'Lún lệch theo cặp (20 cặp dốc nhất)',
    profile: 'Mặt cắt lún theo khoảng cách (chỉ điểm đo, không nội suy)', maxS: 'Lún lớn nhất', meanS: 'Lún trung bình (không đại diện toàn công trình)', count: 'Số mốc',
    a: 'Điểm A (cột nước cao)', b: 'Điểm B', i: 'Gradient i', len: 'Khoảng cách L', y: 'Chuỗi phụ thuộc', x: 'Chuỗi ảnh hưởng', maxLag: 'Độ trễ tối đa (ngày)', lag: 'Độ trễ (ngày)', r: 'Hệ số tương quan r',
    best: 'Tương quan mạnh nhất', disabledNote: 'Các mô hình "chưa kích hoạt" theo quyết định Q-09/Q-10/Q-12 – xem lý do khi rê chuột.',
  },
  en: {
    title: 'Analysis & forecasting', project: 'Project', gLun: 'Settlement', gDap: 'Dam',
    notSafety: 'Results are statistical estimates from monitoring data – not a safety conclusion; they must be reviewed by an authorised engineer.',
    tForecast: 'Forecast', tSpace: 'Spatial (settlement, differential, tilt, profile)', tGrad: 'Seepage gradient', tLag: 'Correlation – lag',
    target: 'Target series', noTarget: 'No target series – assign roles in Settings › Project › Analysis & forecasting.', algo: 'Algorithm', off: 'not enabled',
    from: 'From', to: 'To', vh: 'Validation horizon (days)', hdeg: 'Level degree', harm: 'Seasonal pairs', trend: 'With trend (Kalman)', drivers: 'Driver series',
    auto: '— automatic —', crit: 'Acceptance criteria (engineer; empty = not validated)', maxRmse: 'Max RMSE', maxMae: 'Max MAE', minN: 'Min samples', minCov: 'Min 90 % coverage (0–1)',
    build: 'Build model', status: 'Status', approve: 'Approve model', reject: 'Reject', reason: 'Rejection reason', coef: 'Coefficient', value: 'Value', notes: 'Model notes',
    val: 'Rolling-origin validation (out of sample)', hz: 'Horizon ≤ (days)', base: 'Baseline RMSE', cov: '90 % coverage', scen: 'Driver scenario', hold: 'Hold the last value',
    linear: 'Linear to value', series: 'Scenario series (date;value per line)', clim: 'Climatology (temperature, rain)', horizon: 'Forecast horizon (days)', step: 'Step (days)',
    run: 'Forecast', runs: 'Forecast runs', models: 'Models', at: 'Created', show: 'Show', measured: 'Measured', forecast: 'Forecast', lower: 'Lower 90 %', upper: 'Upper 90 %',
    origin: 'Origin', target2: 'Target', change: 'Change', assumptions: 'Scenario assumptions', warn: 'Warnings', none: '—', noRuns: 'No forecast yet.',
    approved: 'Approved', draft: 'Not approved', rejected: 'Rejected', viewerNote: 'Customers only see operational forecasts of models approved by AITOGY engineers.',
    atTime: 'Time', group: 'Group / section (empty = all)', rateDays: 'Rate over (days)', analyze: 'Analyze', mark: 'Mark', settle: 'Settlement (mm)', rate: 'Rate (mm/day)',
    offset: 'Distance (m)', plane: 'Settlement plane', tilt: 'Tilt angle', dir: 'Direction of larger settlement (azimuth)', slope: 'Chord slope', pairs: 'Differential settlement (20 steepest pairs)',
    profile: 'Settlement profile by distance (readings only, no interpolation)', maxS: 'Maximum settlement', meanS: 'Mean settlement (not representative of the whole structure)', count: 'Marks',
    a: 'Point A (higher head)', b: 'Point B', i: 'Gradient i', len: 'Distance L', y: 'Dependent series', x: 'Influencing series', maxLag: 'Max lag (days)', lag: 'Lag (days)', r: 'Correlation r',
    best: 'Strongest correlation', disabledNote: 'Models "not enabled" per decisions Q-09/Q-10/Q-12 – hover for the reason.',
  },
}
type L = typeof T.vi
interface Algo { code: string; name: string; enabled: boolean; reason: string | null; drivers: string[] }
interface Problem { code: string; name: string; group: string; targets: string[]; drivers: string[]; algorithms: Algo[]; analyses: string[] }
interface Role { measurementId: string; measurementCode: string; pointCode: string | null; role: string; unit: string; groupCode: string | null }
interface Bucket { horizonDays: number; n: number; mae: number; rmse: number; bias: number; baselineRmse: number; q90: number | null; coverage90: number | null }
interface GModel { modelId: string; problem: string; algorithm: string; measurementId: string; validStatus: string; validLabel: string; approvalStatus: string; createdAt: string
  result: { fit?: { coefficients?: { name: string; value: number }[]; sigma?: number; r2?: number | null; n?: number; notes?: string[]; drivers?: string[]; sInf?: number | null }
    validation: { buckets?: Bucket[]; rmse?: number | null; baselineRmse?: number | null; coverage90?: number | null; note?: string; samples?: number }
    acceptanceReasons?: string[]; target?: { unit: string; points: { t: string; v: number }[] } } }
interface GRun { runId: string; modelId: string; originAt: string; status: string; statusLabel: string; createdAt: string; measurementCode: string | null
  series: { t: string; value: number; lower: number | null; upper: number | null; outOfScope?: boolean; outOfDomain?: boolean }[]
  outputs: { originValue?: number; originSettlementMm?: number; predictedValue?: number; predictedSettlementMm?: number; predictedChange?: number; predictedChangeMm?: number; targetAt: string; unit?: string; assumptions?: string[] }
  warnings: { code: string; message: string }[] }
const n3 = (v: number | null | undefined, d = 3) => v == null || !Number.isFinite(v) ? '—' : v.toFixed(d)
const dd = (s: string | null | undefined) => s ? new Date(s).toLocaleDateString() : '—'
const P = (t: string, v: number | null) => ({ t, v, q: 'VALID', flags: [] as string[], inc: true })
const iso = (v: string) => v ? new Date(v).toISOString() : null

/** Đường dẫn #/du-bao/<slug> ↔ bài toán + hình minh họa. */
const MODS: { slug: string; code: string; art: ArtKind }[] = [
  { slug: 'nen-dap', code: 'SETTLEMENT_EMBANKMENT', art: 'asaoka' }, { slug: 'cong-trinh', code: 'SETTLEMENT_STRUCTURE', art: 'structure' },
  { slug: 'ho-dao', code: 'SETTLEMENT_EXCAVATION', art: 'excavation' }, { slug: 'chuyen-vi-dap', code: 'DAM_DISPLACEMENT', art: 'hst' }, { slug: 'tham', code: 'DAM_SEEPAGE', art: 'seepage' },
]

export function ForecastHub({ me, sub, go }: { me: Me; sub?: string; go: (r: string) => void }) {
  const lang = useContext(LangContext); const L = T[lang]
  const admin = me.role === 'AITOGY_ADMIN'
  const projects: Project[] = me.projects
  const [project, setProject] = useSharedProject(projects[0]?.projectId)
  const p = projects.find(x => x.projectId === project) ?? projects[0]
  const [cat, setCat] = useState<Problem[]>([]); const [err, setErr] = useState<unknown>(null)
  const mod = MODS.find(m => m.slug === sub); const prob = mod?.code ?? ''; const [tab, setTab] = useState<'fc' | 'sp' | 'gr' | 'lag'>('fc')
  useEffect(() => setTab('fc'), [prob])
  const [roles, setRoles] = useState<Role[]>([])
  useEffect(() => { void http.get<Problem[]>('/api/v1/forecast/catalog').then(setCat).catch(setErr) }, [])
  useEffect(() => { if (p) void http.get<Role[]>(`/api/v1/projects/${p.projectId}/series-roles`).then(setRoles).catch(setErr) }, [p])
  const pr = cat.find(x => x.code === prob)
  if (!p) return <section className="card"><p className="muted">{L.none}</p></section>
  return <section className="card fc-hub">
    <div className="toolbar">
      <h2 className="page-title">{L.title}</h2>
      {projects.length > 1 && <label className="inline">{L.project}<select value={p.projectId} onChange={e => setProject(e.target.value)}>
        {projects.map(x => <option key={x.projectId} value={x.projectId}>{x.code} – {x.name}</option>)}</select></label>}
    </div>
    <p className="alert warn small">{L.notSafety}</p>
    <ErrorBox error={err} />
    {!mod ? <>{(['LUN', 'DAP'] as const).map(g => <div key={g} className="fc-pgroup"><h3>{g === 'LUN' ? L.gLun : L.gDap}</h3>
      <div className="art-cards">{MODS.filter(m => cat.find(x => x.code === m.code)?.group === g).map(m => { const x = cat.find(c => c.code === m.code)!
        return <ArtCard key={m.slug} kind={m.art} title={x.name} sub={x.algorithms.filter(a => a.enabled).map(a => a.name).join(' · ')} onClick={() => go(`du-bao/${m.slug}`)} /> })}</div></div>)}</>
      : <div className="tl-head"><button type="button" className="small" onClick={() => go('du-bao')}>← {L.title}</button><h2>{pr?.name}</h2></div>}
    {pr && <>
      <div className="tabs subtabs">
        <button type="button" className={tab === 'fc' ? 'on' : ''} onClick={() => setTab('fc')}>{L.tForecast}</button>
        {pr.analyses.includes('SNAPSHOT') && <button type="button" className={tab === 'sp' ? 'on' : ''} onClick={() => setTab('sp')}>{L.tSpace}</button>}
        {pr.analyses.includes('GRADIENT') && <button type="button" className={tab === 'gr' ? 'on' : ''} onClick={() => setTab('gr')}>{L.tGrad}</button>}
        <button type="button" className={tab === 'lag' ? 'on' : ''} onClick={() => setTab('lag')}>{L.tLag}</button>
      </div>
      {tab === 'fc' && <ForecastPane key={p.projectId + pr.code} p={p} pr={pr} roles={roles} admin={admin} L={L} onError={setErr} />}
      {tab === 'sp' && <SpacePane p={p} roles={roles} L={L} onError={setErr} />}
      {tab === 'gr' && <GradPane p={p} roles={roles} L={L} onError={setErr} />}
      {tab === 'lag' && <LagPane p={p} roles={roles} L={L} onError={setErr} />}
    </>}
  </section>
}

function label(r: Role) { return `${r.pointCode ?? r.measurementCode} · ${r.role} (${r.unit})` }

function ForecastPane({ p, pr, roles, admin, L, onError }: { p: Project; pr: Problem; roles: Role[]; admin: boolean; L: L; onError: (e: unknown) => void }) {
  const targets = roles.filter(r => pr.targets.includes(r.role))
  const [target, setTarget] = useState(''); const [algo, setAlgo] = useState(pr.algorithms.find(a => a.enabled)?.code ?? '')
  const tgt = targets.find(t => t.measurementId === target) ?? targets[0]
  const a = pr.algorithms.find(x => x.code === algo)
  if (targets.length === 0) return <p className="muted">{L.noTarget}</p>
  return <div className="fc-pane">
    <div className="inline-form">
      <label>{L.target}<select value={tgt?.measurementId ?? ''} onChange={e => setTarget(e.target.value)}>{targets.map(t => <option key={t.measurementId} value={t.measurementId}>{label(t)}</option>)}</select></label>
      <label>{L.algo}<select value={algo} onChange={e => setAlgo(e.target.value)}>
        {pr.algorithms.map(x => <option key={x.code} value={x.code} disabled={!x.enabled} title={x.reason ?? ''}>{x.name}{x.enabled ? '' : ` (${L.off})`}</option>)}</select></label>
    </div>
    <p className="muted small">{L.disabledNote}</p>
    <ul className="small fc-off">{pr.algorithms.filter(x => !x.enabled).map(x => <li key={x.code}><b>{x.name}</b>: {x.reason}</li>)}</ul>
    {tgt && a && (a.code === 'ASAOKA'
      ? <ForecastTab project={p.projectId} measurementId={tgt.measurementId} code={tgt.measurementCode} admin={admin} tz={p.timezone} />
      : <Generic key={tgt.measurementId + a.code} p={p} pr={pr} a={a} tgt={tgt} roles={roles} admin={admin} L={L} onError={onError} />)}
  </div>
}

function Generic({ p, pr, a, tgt, roles, admin, L, onError }: { p: Project; pr: Problem; a: Algo; tgt: Role; roles: Role[]; admin: boolean; L: L; onError: (e: unknown) => void }) {
  const [f, setF] = useState({ from: '', to: '', vh: '30', hdeg: '3', harm: '2', trend: true, maxRmse: '', maxMae: '', minN: '', minCov: '' })
  const [drv, setDrv] = useState<Record<string, string>>({})
  const [models, setModels] = useState<GModel[]>([]); const [cur, setCur] = useState<GModel | null>(null)
  const [runs, setRuns] = useState<GRun[]>([]); const [run, setRun] = useState<GRun | null>(null); const [busy, setBusy] = useState(false)
  const driverRoles = useMemo(() => [...new Set(a.drivers.flatMap(d => d.split('|').slice(0, 1)).concat(pr.drivers.filter(d => !a.drivers.some(x => x.split('|').includes(d)) && a.code === 'ARX')))], [a, pr])
  const load = useCallback(async () => {
    try {
      const rs = await http.get<GRun[]>(`/api/v1/projects/${p.projectId}/forecast/runs`); setRuns(rs.filter(r => r.measurementCode === tgt.measurementCode))
      if (admin) setModels((await http.get<GModel[]>(`/api/v1/projects/${p.projectId}/forecast/models`)).filter(m => m.measurementId === tgt.measurementId && m.problem === pr.code))
    } catch (e) { onError(e) }
  }, [p.projectId, tgt, admin, pr.code, onError])
  useEffect(() => { void load() }, [load])
  const num = (s: string) => s.trim() ? Number(s.replace(',', '.')) : null
  const build = async () => {
    try {
      setBusy(true)
      const drivers = Object.fromEntries(Object.entries(drv).filter(([, v]) => v))
      const acceptance = [f.maxRmse, f.maxMae, f.minCov].some(x => x.trim()) ? { maxMaeMm: num(f.maxMae), maxRmseMm: num(f.maxRmse), minCoverage90: num(f.minCov), minCoverage95: null, minSamples: num(f.minN) ?? 0, mustBeatBaseline: true } : null
      const r = await http.post<{ modelId: string }>(`/api/v1/projects/${p.projectId}/forecast/models`, { problem: pr.code, algorithm: a.code, targetMeasurementId: tgt.measurementId,
        drivers: Object.keys(drivers).length ? drivers : null, from: iso(f.from), to: iso(f.to), validationHorizonDays: num(f.vh) ?? 30, hDegree: num(f.hdeg) ?? 3, harmonics: num(f.harm) ?? 2,
        trend: f.trend, acceptance, toleranceDays: 1 })
      setCur(await http.get<GModel>(`/api/v1/forecast/models/${r.modelId}`)); setRun(null); onError(null); await load()
    } catch (e) { onError(e) } finally { setBusy(false) }
  }
  return <>
    {admin && <div className="fc-design">
      <div className="inline-form">
        <label>{L.from}<input type="date" value={f.from} onChange={e => setF({ ...f, from: e.target.value })} /></label>
        <label>{L.to}<input type="date" value={f.to} onChange={e => setF({ ...f, to: e.target.value })} /></label>
        <label>{L.vh}<input value={f.vh} onChange={e => setF({ ...f, vh: e.target.value })} inputMode="numeric" /></label>
        {['HST', 'HTT', 'HST_DYNAMIC'].includes(a.code) && <><label>{L.hdeg}<input value={f.hdeg} onChange={e => setF({ ...f, hdeg: e.target.value })} /></label>
          {a.code !== 'HTT' && <label>{L.harm}<input value={f.harm} onChange={e => setF({ ...f, harm: e.target.value })} /></label>}</>}
        {a.code === 'KALMAN' && <label className="tl-check"><input type="checkbox" checked={f.trend} onChange={e => setF({ ...f, trend: e.target.checked })} />{L.trend}</label>}
      </div>
      {driverRoles.length > 0 && <div className="inline-form"><span className="muted small">{L.drivers}:</span>
        {driverRoles.map(d => { const alts = (a.drivers.find(x => x.split('|').includes(d)) ?? d).split('|'); const opts = roles.filter(r => alts.includes(r.role))
          return <label key={d}>{d}<select value={drv[d] ?? ''} onChange={e => setDrv({ ...drv, [d]: e.target.value })}><option value="">{L.auto}</option>
            {opts.map(o => <option key={o.measurementId} value={o.measurementId}>{label(o)}</option>)}</select></label> })}</div>}
      <details><summary>{L.crit}</summary><div className="inline-form">
        <label>{L.maxRmse} ({tgt.unit})<input value={f.maxRmse} onChange={e => setF({ ...f, maxRmse: e.target.value })} /></label>
        <label>{L.maxMae} ({tgt.unit})<input value={f.maxMae} onChange={e => setF({ ...f, maxMae: e.target.value })} /></label>
        <label>{L.minN}<input value={f.minN} onChange={e => setF({ ...f, minN: e.target.value })} /></label>
        <label>{L.minCov}<input value={f.minCov} onChange={e => setF({ ...f, minCov: e.target.value })} /></label></div></details>
      <div className="toolbar"><button className="primary" disabled={busy} onClick={() => void build()}>{L.build}</button></div>
    </div>}
    {admin && models.length > 0 && <><h4>{L.models}</h4>
      <table className="grid small"><thead><tr><th>{L.at}</th><th>{L.algo}</th><th>{L.status}</th><th></th><th></th></tr></thead>
        <tbody>{models.map(m => <tr key={m.modelId} className={cur?.modelId === m.modelId ? 'sel' : ''}><td>{new Date(m.createdAt).toLocaleString()}</td><td>{m.algorithm}</td><td>{m.validLabel}</td>
          <td>{m.approvalStatus === 'APPROVED' ? L.approved : m.approvalStatus === 'REJECTED' ? L.rejected : L.draft}</td>
          <td><button className="small" onClick={async () => { setCur(await http.get<GModel>(`/api/v1/forecast/models/${m.modelId}`)); setRun(null) }}>{L.show}</button></td></tr>)}</tbody></table></>}
    {cur && cur.algorithm !== 'ASAOKA' && <ModelPane m={cur} unit={tgt.unit} tz={p.timezone} admin={admin} run={run} L={L} onRun={r => { setRun(r); void load() }}
      onModel={m => { setCur(m); void load() }} onError={onError} />}
    <h4>{L.runs}</h4>
    {runs.length === 0 ? <p className="muted">{L.noRuns}</p> :
      <table className="grid small"><thead><tr><th>{L.at}</th><th>{L.status}</th><th>{L.origin}</th><th className="num">{L.value}</th><th>{L.target2}</th><th className="num">{L.forecast}</th><th className="num">{L.change}</th><th></th></tr></thead>
        <tbody>{runs.map(r => <tr key={r.runId}><td>{new Date(r.createdAt).toLocaleString()}</td><td><span className={'tag ' + (r.status === 'VALIDATED_FORECAST' ? 'ok' : 'warn')}>{r.statusLabel}</span></td>
          <td>{dd(r.originAt)}</td><td className="num">{n3(r.outputs.originValue ?? r.outputs.originSettlementMm, 2)}</td><td>{dd(r.outputs.targetAt)}</td>
          <td className="num">{n3(r.outputs.predictedValue ?? r.outputs.predictedSettlementMm, 2)}</td><td className="num">{n3(r.outputs.predictedChange ?? r.outputs.predictedChangeMm, 2)}</td>
          <td className="nowrap"><button className="small" onClick={() => setRun(r)}>{L.show}</button>{(['pdf', 'docx', 'xlsx'] as const).map(fm =>
            <a key={fm} className="small fc-dl" href={`/api/v1/forecast/runs/${r.runId}/report?format=${fm}&lang=${useLangCode()}`}>{fm.toUpperCase()}</a>)}</td></tr>)}</tbody></table>}
    {run && !cur && <RunView run={run} points={[]} unit={tgt.unit} tz={p.timezone} L={L} />}
    {!admin && <p className="muted small">{L.viewerNote}</p>}
  </>
}

function useLangCode() { return document.documentElement.lang === 'en' ? 'en' : 'vi' }

function ModelPane({ m, unit, tz, admin, run, L, onRun, onModel, onError }: { m: GModel; unit: string; tz: string; admin: boolean; run: GRun | null; L: L
  onRun: (r: GRun) => void; onModel: (m: GModel) => void; onError: (e: unknown) => void }) {
  const fit = m.result.fit ?? {}; const v = m.result.validation
  const drivers = fit.drivers ?? []
  const [sc, setSc] = useState<Record<string, { kind: string; value: string; text: string }>>({})
  const [hz, setHz] = useState('90'); const [step, setStep] = useState(''); const [reason, setReason] = useState('')
  const decide = async (ok: boolean) => { try { await http.post(`/api/v1/forecast/models/${m.modelId}/${ok ? 'approve' : 'reject'}`, { note: ok ? null : reason }); onModel(await http.get<GModel>(`/api/v1/forecast/models/${m.modelId}`)) } catch (e) { onError(e) } }
  const doRun = async () => {
    try {
      const d: Record<string, unknown> = {}
      for (const k of drivers) {
        const s = sc[k] ?? { kind: 'HOLD', value: '', text: '' }
        d[k] = s.kind === 'LINEAR' ? { kind: 'LINEAR', value: Number(s.value.replace(',', '.')) } : s.kind === 'SERIES'
          ? { kind: 'SERIES', points: s.text.split(/\r?\n/).map(l => l.split(/[;\t]/)).filter(x => x.length >= 2 && x[0].trim()).map(x => ({ t: new Date(x[0].trim()).toISOString(), v: Number(x[1].replace(',', '.')) })) }
          : { kind: s.kind }
      }
      onRun(await http.post<GRun>(`/api/v1/forecast/models/${m.modelId}/runs`, { horizonDays: Number(hz), stepDays: step ? Number(step) : null, drivers: d })); onError(null)
    } catch (e) { onError(e) }
  }
  const reasons = [...(m.result.acceptanceReasons ?? [])]
  return <div className="fc-model">
    <div className="kpis">
      <div className="kpi"><span>{L.status}</span><b>{m.validLabel}</b></div>
      <div className="kpi"><span>σ · R²</span><b>{n3(fit.sigma)} {unit} · {n3(fit.r2, 4)}</b></div>
      <div className="kpi"><span>RMSE / {L.base}</span><b>{n3(v.rmse)} / {n3(v.baselineRmse)}</b></div>
      <div className="kpi"><span>{L.cov}</span><b>{v.coverage90 == null ? '—' : `${n3(v.coverage90 * 100, 0)} %`}</b></div>
    </div>
    {reasons.length > 0 && <ul className="small fc-warn">{reasons.map((r, i) => <li key={i}>{r}</li>)}</ul>}
    <div className="split">
      <table className="grid small"><thead><tr><th>{L.coef}</th><th className="num">{L.value}</th></tr></thead>
        <tbody>{(fit.coefficients ?? []).map(c => <tr key={c.name}><td className="mono">{c.name}</td><td className="num mono">{n3(c.value, 6)}</td></tr>)}</tbody></table>
      <div><h4>{L.notes}</h4><ul className="small">{(fit.notes ?? []).map((n, i) => <li key={i}>{n}</li>)}</ul></div>
    </div>
    <h4>{L.val}</h4>
    <table className="grid small"><thead><tr><th>{L.hz}</th><th className="num">n</th><th className="num">MAE</th><th className="num">RMSE</th><th className="num">Bias</th><th className="num">{L.base}</th><th className="num">q90</th><th className="num">{L.cov}</th></tr></thead>
      <tbody>{(v.buckets ?? []).map(b => <tr key={b.horizonDays}><td>{n3(b.horizonDays, 0)}</td><td className="num">{b.n}</td><td className="num">{n3(b.mae)}</td><td className="num">{n3(b.rmse)}</td><td className="num">{n3(b.bias)}</td>
        <td className="num">{n3(b.baselineRmse)}</td><td className="num">{n3(b.q90)}</td><td className="num">{b.coverage90 == null ? '—' : `${n3(b.coverage90 * 100, 0)} %`}</td></tr>)}</tbody></table>
    {v.note && <p className="muted small">{v.note}</p>}
    {admin && <>
      {m.approvalStatus === 'DRAFT' && <div className="toolbar"><button className="primary" onClick={() => void decide(true)}>{L.approve}</button>
        <input placeholder={L.reason} value={reason} onChange={e => setReason(e.target.value)} /><button onClick={() => void decide(false)} disabled={!reason.trim()}>{L.reject}</button></div>}
      <h4>{L.scen}</h4>
      {drivers.map(k => { const s = sc[k] ?? { kind: 'HOLD', value: '', text: '' }
        return <div key={k} className="inline-form"><b className="mono">{k}</b>
          <select value={s.kind} onChange={e => setSc({ ...sc, [k]: { ...s, kind: e.target.value } })}><option value="HOLD">{L.hold}</option><option value="LINEAR">{L.linear}</option>
            <option value="SERIES">{L.series}</option><option value="CLIMATOLOGY">{L.clim}</option></select>
          {s.kind === 'LINEAR' && <input value={s.value} onChange={e => setSc({ ...sc, [k]: { ...s, value: e.target.value } })} inputMode="decimal" />}
          {s.kind === 'SERIES' && <textarea className="fc-paste" rows={4} value={s.text} onChange={e => setSc({ ...sc, [k]: { ...s, text: e.target.value } })} placeholder="2027-01-15;104.5" />}</div> })}
      <div className="toolbar"><label className="inline">{L.horizon}<input value={hz} onChange={e => setHz(e.target.value)} inputMode="numeric" /></label>
        <label className="inline">{L.step}<input value={step} onChange={e => setStep(e.target.value)} inputMode="numeric" /></label>
        <button className="primary" onClick={() => void doRun()}>{L.run}</button></div>
    </>}
    <RunView run={run} points={m.result.target?.points ?? []} unit={unit} tz={tz} L={L} />
  </div>
}

function RunView({ run, points, unit, tz, L }: { run: GRun | null; points: { t: string; v: number }[]; unit: string; tz: string; L: L }) {
  const series = useMemo<ASeries[]>(() => {
    const s: ASeries[] = [{ label: L.measured, unit, gaps: [], points: points.map(q => P(q.t, q.v)) }]
    if (run) {
      const o = run.outputs.originValue ?? run.outputs.originSettlementMm ?? null
      s.push({ label: L.forecast, unit, gaps: [], dashed: true, points: [P(run.originAt, o), ...run.series.map(q => P(q.t, q.value))] })
      if (run.series.some(q => q.lower != null)) {
        s.push({ label: L.lower, unit, gaps: [], dashed: true, points: run.series.map(q => P(q.t, q.lower)) })
        s.push({ label: L.upper, unit, gaps: [], dashed: true, points: run.series.map(q => P(q.t, q.upper)) })
      }
    }
    return s
  }, [run, points, unit, L])
  if (series.every(x => x.points.length === 0)) return null
  return <>
    <Suspense fallback={null}><AnalysisChart series={series} tz={tz} yNames={{ [unit]: L.value }} /></Suspense>
    {run && <>{(run.outputs.assumptions?.length ?? 0) > 0 && <><h4>{L.assumptions}</h4><ul className="small">{run.outputs.assumptions!.map((x, i) => <li key={i}>{x}</li>)}</ul></>}
      {run.warnings.length > 0 && <><h4>{L.warn}</h4><ul className="small fc-warn">{run.warnings.map((w, i) => <li key={i}>{w.message}</li>)}</ul></>}</>}
  </>
}

interface Snap { rows: { measurementId: string; code: string; point: string | null; offset: number | null; at: string | null; value: number | null; ratePerDay: number | null }[]; notes: string[]
  plane: { n: number; tiltDeg: number; tiltRatio: number; directionDeg: number; sigma: number | null; maxValue: number; maxPoint: string; notes: string[] } | null
  differential: { a: string; b: string; delta: number; l: number; slope: number }[]; profile: { point: string; offset: number; value: number }[]
  summary: { count: number; mean: number | null; max: { point: string | null; code: string; value: number } | null }; caution: string }

function SpacePane({ p, roles, L, onError }: { p: Project; roles: Role[]; L: L; onError: (e: unknown) => void }) {
  const groups = [...new Set(roles.filter(r => r.role === 'SETTLEMENT' || r.role === 'MARK_ELEVATION').map(r => r.groupCode).filter(Boolean))] as string[]
  const [at, setAt] = useState(''); const [g, setG] = useState(''); const [rd, setRd] = useState('30'); const [s, setS] = useState<Snap | null>(null)
  const go = async () => {
    try { const q = new URLSearchParams(); if (at) q.set('at', new Date(at).toISOString()); if (g) q.set('groupCode', g); q.set('rateDays', rd)
      setS(await http.get<Snap>(`/api/v1/projects/${p.projectId}/analysis/snapshot?${q}`)); onError(null) } catch (e) { onError(e) }
  }
  return <div>
    <div className="inline-form">
      <label>{L.atTime}<input type="datetime-local" value={at} onChange={e => setAt(e.target.value)} /></label>
      <label>{L.group}<select value={g} onChange={e => setG(e.target.value)}><option value="">—</option>{groups.map(x => <option key={x}>{x}</option>)}</select></label>
      <label>{L.rateDays}<input value={rd} onChange={e => setRd(e.target.value)} inputMode="numeric" /></label>
      <button className="primary" onClick={() => void go()}>{L.analyze}</button>
    </div>
    {s && <>
      <div className="kpis">
        <div className="kpi"><span>{L.count}</span><b>{s.summary.count}</b></div>
        <div className="kpi"><span>{L.maxS}</span><b>{s.summary.max ? `${n3(s.summary.max.value, 2)} mm · ${s.summary.max.point ?? s.summary.max.code}` : '—'}</b></div>
        <div className="kpi"><span>{L.meanS}</span><b>{n3(s.summary.mean, 2)} mm</b></div>
        {s.plane && <div className="kpi"><span>{L.tilt}</span><b>{n3(s.plane.tiltDeg, 5)}° (1/{s.plane.tiltRatio > 0 ? Math.round(1 / s.plane.tiltRatio) : '∞'})</b>
          <small>{L.dir}: {Number.isFinite(s.plane.directionDeg) ? `${n3(s.plane.directionDeg, 1)}°` : '—'}</small></div>}
      </div>
      {s.notes.length > 0 && <ul className="small fc-warn">{s.notes.map((n, i) => <li key={i}>{n}</li>)}</ul>}
      <p className="muted small">{s.caution}</p>
      <table className="grid small"><thead><tr><th>{L.mark}</th><th>{L.atTime}</th><th className="num">{L.settle}</th><th className="num">{L.rate}</th><th className="num">{L.offset}</th></tr></thead>
        <tbody>{s.rows.map(r => <tr key={r.measurementId}><td className="mono">{r.point ?? r.code}</td><td>{dd(r.at)}</td><td className="num">{n3(r.value, 2)}</td><td className="num">{n3(r.ratePerDay, 3)}</td><td className="num">{n3(r.offset, 1)}</td></tr>)}</tbody></table>
      {s.differential.length > 0 && <><h4>{L.pairs}</h4><table className="grid small"><thead><tr><th>A</th><th>B</th><th className="num">Δs (mm)</th><th className="num">L (m)</th><th className="num">{L.slope}</th></tr></thead>
        <tbody>{s.differential.slice(0, 20).map((d, i) => <tr key={i}><td>{d.a}</td><td>{d.b}</td><td className="num">{n3(d.delta, 2)}</td><td className="num">{n3(d.l, 2)}</td><td className="num">1/{d.slope ? Math.round(1 / Math.abs(d.slope)) : '∞'}</td></tr>)}</tbody></table></>}
      {s.profile.length > 1 && <><h4>{L.profile}</h4><Profile pts={s.profile} L={L} /></>}
    </>}
  </div>
}

function Profile({ pts, L }: { pts: { point: string; offset: number; value: number }[]; L: L }) {
  const W = 560, H = 240, Lm = 50, B = 34, R = 12, Tm = 10
  const xs = pts.map(p => p.offset), ys = pts.map(p => p.value)
  const x0 = Math.min(...xs), x1 = Math.max(...xs) || 1, y0 = Math.min(0, ...ys), y1 = Math.max(...ys) || 1
  const X = (v: number) => Lm + (v - x0) / (x1 - x0 || 1) * (W - Lm - R), Y = (v: number) => Tm + (v - y0) / (y1 - y0 || 1) * (H - B - Tm) // lún + xuống dưới
  return <svg viewBox={`0 0 ${W} ${H}`} className="tk-chart" role="img" aria-label={L.profile}>
    {[0, 0.25, 0.5, 0.75, 1].map(k => <g key={k}><line className="tk-grid" x1={Lm} x2={W - R} y1={Tm + k * (H - B - Tm)} y2={Tm + k * (H - B - Tm)} />
      <text className="tk-ax" x={Lm - 6} y={Tm + k * (H - B - Tm) + 4} textAnchor="end">{(y0 + k * (y1 - y0)).toFixed(1)}</text></g>)}
    <text className="tk-ax" x={(Lm + W) / 2} y={H - 6} textAnchor="middle">{L.offset}</text>
    {pts.map(p => <g key={p.point}><circle className="tk-pt" cx={X(p.offset)} cy={Y(p.value)} r={4} /><text className="tk-ax" x={X(p.offset)} y={Y(p.value) - 7} textAnchor="middle">{p.point}</text></g>)}
  </svg>
}

function GradPane({ p, roles, L, onError }: { p: Project; roles: Role[]; L: L; onError: (e: unknown) => void }) {
  const heads = roles.filter(r => r.role === 'HEAD')
  const [a, setA] = useState(''); const [b, setB] = useState(''); const [f, setF] = useState(''); const [t, setT] = useState('')
  const [res, setRes] = useState<{ l: number; series: { t: string; i: number }[]; caution: string } | null>(null)
  const go = async () => {
    try { const q = new URLSearchParams({ a, b, from: new Date(f || '2000-01-01').toISOString(), to: new Date(t || Date.now()).toISOString() })
      setRes(await http.get(`/api/v1/projects/${p.projectId}/analysis/gradient?${q}`)); onError(null) } catch (e) { onError(e) }
  }
  return <div>
    <div className="inline-form">
      <label>{L.a}<select value={a} onChange={e => setA(e.target.value)}><option value="">—</option>{heads.map(h => <option key={h.measurementId} value={h.measurementId}>{label(h)}</option>)}</select></label>
      <label>{L.b}<select value={b} onChange={e => setB(e.target.value)}><option value="">—</option>{heads.map(h => <option key={h.measurementId} value={h.measurementId}>{label(h)}</option>)}</select></label>
      <label>{L.from}<input type="date" value={f} onChange={e => setF(e.target.value)} /></label><label>{L.to}<input type="date" value={t} onChange={e => setT(e.target.value)} /></label>
      <button className="primary" disabled={!a || !b || a === b} onClick={() => void go()}>{L.analyze}</button>
    </div>
    {res && <><p className="small">{L.len}: <b>{n3(res.l, 2)} m</b></p><p className="muted small">{res.caution}</p>
      <Suspense fallback={null}><AnalysisChart series={[{ label: L.i, unit: '1', gaps: [], points: res.series.map(q => P(q.t, q.i)) }]} tz={p.timezone} yNames={{ '1': L.i }} /></Suspense></>}
  </div>
}

function LagPane({ p, roles, L, onError }: { p: Project; roles: Role[]; L: L; onError: (e: unknown) => void }) {
  const [y, setY] = useState(''); const [x, setX] = useState(''); const [ml, setMl] = useState('30'); const [f, setF] = useState(''); const [t, setT] = useState('')
  const [res, setRes] = useState<{ lags: { lagDays: number; r: number | null; n: number }[]; best: { lagDays: number; r: number } | null; caution: string } | null>(null)
  const go = async () => {
    try { const q = new URLSearchParams({ target: y, driver: x, maxLagDays: ml, from: new Date(f || '2000-01-01').toISOString(), to: new Date(t || Date.now()).toISOString() })
      setRes(await http.get(`/api/v1/projects/${p.projectId}/analysis/lag?${q}`)); onError(null) } catch (e) { onError(e) }
  }
  return <div>
    <div className="inline-form">
      <label>{L.y}<select value={y} onChange={e => setY(e.target.value)}><option value="">—</option>{roles.map(r => <option key={r.measurementId} value={r.measurementId}>{label(r)}</option>)}</select></label>
      <label>{L.x}<select value={x} onChange={e => setX(e.target.value)}><option value="">—</option>{roles.map(r => <option key={r.measurementId} value={r.measurementId}>{label(r)}</option>)}</select></label>
      <label>{L.maxLag}<input value={ml} onChange={e => setMl(e.target.value)} /></label>
      <label>{L.from}<input type="date" value={f} onChange={e => setF(e.target.value)} /></label><label>{L.to}<input type="date" value={t} onChange={e => setT(e.target.value)} /></label>
      <button className="primary" disabled={!y || !x} onClick={() => void go()}>{L.analyze}</button>
    </div>
    {res && <><p className="small">{L.best}: {res.best ? `${res.best.lagDays} ngày, r = ${n3(res.best.r, 3)}` : '—'}</p><p className="muted small">{res.caution}</p>
      <table className="grid small"><thead><tr><th>{L.lag}</th><th className="num">{L.r}</th><th className="num">n</th><th></th></tr></thead>
        <tbody>{res.lags.map(q => <tr key={q.lagDays}><td>{q.lagDays}</td><td className="num">{n3(q.r, 3)}</td><td className="num">{q.n}</td>
          <td><progress className="fc-bar" max={1} value={Math.abs(q.r ?? 0)} /></td></tr>)}</tbody></table></>}
  </div>
}

export const _unused = api
