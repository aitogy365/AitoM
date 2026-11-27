import { lazy, Suspense, useCallback, useContext, useEffect, useMemo, useState } from 'react'
import type { ASeries } from '../AnalysisChart'
import { LangContext } from '../i18n'

const AnalysisChart = lazy(() => import('../AnalysisChart').then(m => ({ default: m.AnalysisChart })))

/**
 * Menu Tools – công cụ tính toán quan trắc MIỄN PHÍ (chủ dự án 27/11/2026). Dùng được không cần đăng nhập (#/tools) và trong ứng dụng (menu 04).
 * Người dùng dán số liệu (Excel) → máy chủ giải → kết quả + báo cáo PDF/Word/Excel. Máy chủ KHÔNG lưu số liệu.
 * 3 bậc: khách vãng lai · để lại email (mã lưu trong trình duyệt) · khách hàng AitoMonitoring (đăng nhập).
 * Tệp có từ điển vi/en riêng (khai trong scripts/kiem-chuyen-ngu.mjs như MapPage).
 */
export type ToolId = 'hst' | 'leveling' | 'stability' | 'settlement'
const IDS: ToolId[] = ['hst', 'leveling', 'stability', 'settlement']
const KEY = 'aito.tools.key'

const L = {
  vi: {
    title: 'Công cụ tính toán quan trắc', free: 'Miễn phí', intro: 'Dán số liệu từ Excel, hệ thống giải bài toán và xuất báo cáo chuẩn. Số liệu của bạn không được lưu trên máy chủ.',
    tier: { VANG_LAI: 'Khách vãng lai', EMAIL: 'Đã mở khóa bằng email', KHACH_HANG: 'Khách hàng AitoMonitoring' } as Record<string, string>,
    limits: (r: number, h: number) => `tối đa ${r.toLocaleString()} dòng · ${h} lượt/giờ`,
    unlock: 'Mở khóa miễn phí', unlockHint: 'Để lại email để xuất Word/Excel, tính số liệu lớn hơn và bỏ dòng giới thiệu trên báo cáo.',
    open: 'Mở công cụ →', back: '← Tất cả công cụ',
    names: { hst: 'Mô hình HST số liệu đập', leveling: 'Bình sai lưới thủy chuẩn', stability: 'Kiểm định ổn định mốc', settlement: 'Dự báo lún cố kết' } as Record<ToolId, string>,
    fields: { hst: 'Đập – hồ chứa', leveling: 'Trắc địa – lún', stability: 'Trắc địa – lún', settlement: 'Địa kỹ thuật – nền đất yếu' } as Record<ToolId, string>,
    sums: {
      hst: 'Hồi quy bội tách ảnh hưởng mực nước, mùa và thời gian; kiểm định thống kê; phát hiện lần đo bất thường.',
      leveling: 'Bình phương nhỏ nhất có trọng số, lưới có gốc hoặc tự do; sai số trung phương, kiểm định χ², phát hiện sai số thô (Baarda).',
      stability: 'So hai chu kỳ đo: phép thử đồng dạng F, tìm mốc gốc dịch chuyển, chuyển dịch có ý nghĩa của từng điểm.',
      settlement: 'Hyperbol · Asaoka · khớp Terzaghi: độ lún cuối cùng, độ cố kết hiện tại, hệ số Cv, thời điểm đạt U = 90 %.',
    } as Record<ToolId, string>,
    step1: '1. Nhập số liệu', step2: '2. Tham số', step3: '3. Kết quả', sample: 'Dùng số liệu mẫu', clear: 'Xóa', solve: 'Tính toán', solving: 'Đang tính…',
    pasteHint: 'Dán trực tiếp từ Excel (mỗi dòng một bản ghi, các cột cách nhau bằng tab, chấm phẩy hoặc khoảng trắng). Dòng tiêu đề được bỏ qua.',
    cols: {
      hst: 'Ngày | Mực nước hồ H (m) | Giá trị quan trắc', leveling: 'Từ điểm | Đến điểm | Chênh cao (m) | Chiều dài tuyến (km)', settlement: 'Ngày | Độ lún (mm, lún xuống là dương)',
    } as Record<string, string>,
    name: 'Tên đối tượng (in trên báo cáo)', unit: 'Đơn vị giá trị quan trắc', hdeg: 'Bậc đa thức mực nước', harm: 'Số cặp điều hòa mùa', tlin: 'Thời gian tuyến tính θ', tlog: 'Thời gian logarit ln θ',
    fixed: 'Điểm gốc cố định (mỗi dòng: tên  độ cao m) – để trống = lưới tự do', sigma: 'Sai số trung phương / 1 km (mm/√km)', approx: 'Độ cao gần đúng (lưới tự do, m)',
    e1: 'Chu kỳ 1', e2: 'Chu kỳ 2', refs: 'Mốc gốc cần kiểm tra (cách nhau dấu phẩy; trống = mọi điểm chung)',
    start: 'Ngày bắt đầu cố kết (kết thúc gia tải; trống = lần đo đầu)', hdr: 'Chiều dài đường thấm H (m) – cần cho Cv và Terzaghi', step: 'Bước Δt Asaoka (ngày, 0 = tự chọn)',
    rows: (n: number) => `${n} dòng hợp lệ`, export: 'Xuất báo cáo', locked: 'Cần mở khóa (miễn phí)',
    r2: 'R²', sigmaRes: 'σ phần dư', dw: 'Durbin–Watson', trend: 'Xu thế thời gian / năm', anomalies: 'Lần đo bất thường', share: 'Tỷ trọng biến thiên',
    hydro: 'Thủy tĩnh', season: 'Mùa', time: 'Thời gian', measured: 'Đo', model: 'Mô hình HST', residual: 'Phần dư', value: 'Giá trị', component: 'Thành phần',
    coef: 'Hệ số hồi quy', term: 'Hệ số', group: 'Thành phần', val: 'Giá trị', se: 'Sai số', sig: 'Có ý nghĩa', yes: 'Có', no: 'Không', notes: 'Nhận xét',
    date: 'Ngày', fit: 'Mô hình', flag: 'Đánh giá', s0: 's0 hậu nghiệm', chi2: 'Kiểm định χ²', pass: 'ĐẠT', fail: 'KHÔNG ĐẠT', maxw: '|w| lớn nhất',
    heights: 'Độ cao sau bình sai', point: 'Điểm', height: 'Độ cao (m)', sd: 'σ (mm)', obs: 'Trị đo & phép thử sai số thô', from: 'Từ', to: 'Đến', dh: 'Chênh cao (m)', len: 'L (km)',
    v: 'v (mm)', r: 'r', w: 'w', suspect: 'Nghi sai số thô', spill: 'Vượt tới hạn – có thể do ảnh hưởng lan', fixedPt: 'Gốc', dof: 'Bậc tự do',
    datum: 'Mốc ổn định', unstable: 'Mốc gốc bị loại', steps: 'Các bước kiểm định', disp: 'Chuyển dịch (mm)', test: 'T', crit: 'F tới hạn', status: 'Kết luận', none: 'Không',
    method: 'Phương pháp', ult: 'Độ lún cuối (mm)', degree: 'Cố kết hiện tại', cv: 'Cv (m²/năm)', t90: 'Đạt U = 90 %', rmse: 'RMSE (mm)', settle: 'Độ lún', mean: 'Độ lún cuối trung bình', spread: 'Chênh lệch giữa phương pháp',
    over100: '> 100 năm', expert: 'Kết quả là tính toán từ số liệu bạn nhập – cần kỹ sư chuyên ngành đánh giá trước khi dùng cho quyết định kỹ thuật.',
    email: 'Email', fullName: 'Họ tên', org: 'Đơn vị / công ty', phone: 'Điện thoại', consent: 'Tôi đồng ý để Aitogy Co.,Ltd liên hệ qua thông tin này. Số liệu tính toán không được lưu.',
    send: 'Mở khóa', cancel: 'Đóng', unlocked: 'Đã mở khóa – bạn có thể xuất Word/Excel và tính số liệu lớn hơn.', forget: 'Đăng xuất email',
    login: 'Đăng nhập', tryPlatform: 'Dùng nền tảng quan trắc AitoMonitoring', hero: 'Công cụ tính toán quan trắc miễn phí', heroSub: 'Các bài toán chuyên sâu cho đập, nền đất yếu và lưới trắc địa – giải ngay trên trình duyệt, xuất báo cáo PDF / Word / Excel chuẩn.',
    noStore: 'Không lưu số liệu', instant: 'Kết quả tức thì', standard: 'Báo cáo chuẩn', dev: 'Phát triển bởi',
    parseErr: (l: number, m: string) => `Dòng ${l}: ${m}`, badNum: 'số không hợp lệ', badDate: 'ngày không hợp lệ', fewCols: 'thiếu cột',
  },
  en: {
    title: 'Monitoring calculation tools', free: 'Free', intro: 'Paste data from Excel; the platform solves the problem and exports a standard report. Your data is not stored on the server.',
    tier: { VANG_LAI: 'Guest', EMAIL: 'Unlocked with email', KHACH_HANG: 'AitoMonitoring customer' } as Record<string, string>,
    limits: (r: number, h: number) => `up to ${r.toLocaleString()} rows · ${h} runs/hour`,
    unlock: 'Unlock for free', unlockHint: 'Leave your email to export Word/Excel, process larger data and remove the promo line from reports.',
    open: 'Open tool →', back: '← All tools',
    names: { hst: 'HST model for dam data', leveling: 'Levelling network adjustment', stability: 'Benchmark stability test', settlement: 'Consolidation settlement forecast' } as Record<ToolId, string>,
    fields: { hst: 'Dams – reservoirs', leveling: 'Surveying – settlement', stability: 'Surveying – settlement', settlement: 'Geotechnics – soft ground' } as Record<ToolId, string>,
    sums: {
      hst: 'Multiple regression separating water level, seasonal and time effects; statistical tests; outlier detection.',
      leveling: 'Weighted least squares, fixed or free network; standard deviations, χ² test, blunder detection (Baarda).',
      stability: 'Two epochs: F congruence test, locating moved reference benchmarks, significant displacement of each point.',
      settlement: 'Hyperbolic · Asaoka · Terzaghi fit: final settlement, current degree of consolidation, Cv, time to U = 90 %.',
    } as Record<ToolId, string>,
    step1: '1. Input data', step2: '2. Parameters', step3: '3. Results', sample: 'Use sample data', clear: 'Clear', solve: 'Calculate', solving: 'Calculating…',
    pasteHint: 'Paste straight from Excel (one record per line, columns separated by tab, semicolon or spaces). A header line is skipped.',
    cols: {
      hst: 'Date | Reservoir level H (m) | Measured value', leveling: 'From | To | Height difference (m) | Line length (km)', settlement: 'Date | Settlement (mm, downward positive)',
    } as Record<string, string>,
    name: 'Object name (printed on the report)', unit: 'Unit of the measured value', hdeg: 'Water level polynomial degree', harm: 'Seasonal harmonic pairs', tlin: 'Linear time θ', tlog: 'Log time ln θ',
    fixed: 'Fixed benchmarks (one per line: name  height m) – empty = free network', sigma: 'Std. dev. per km (mm/√km)', approx: 'Approximate height (free network, m)',
    e1: 'Epoch 1', e2: 'Epoch 2', refs: 'Reference benchmarks to test (comma separated; empty = all common points)',
    start: 'Consolidation start date (end of loading; empty = first reading)', hdr: 'Drainage path length H (m) – needed for Cv and Terzaghi', step: 'Asaoka time step Δt (days, 0 = auto)',
    rows: (n: number) => `${n} valid rows`, export: 'Export report', locked: 'Unlock required (free)',
    r2: 'R²', sigmaRes: 'Residual σ', dw: 'Durbin–Watson', trend: 'Time trend / year', anomalies: 'Outlying readings', share: 'Variance share',
    hydro: 'Hydrostatic', season: 'Seasonal', time: 'Time', measured: 'Measured', model: 'HST model', residual: 'Residual', value: 'Value', component: 'Component',
    coef: 'Regression coefficients', term: 'Term', group: 'Component', val: 'Value', se: 'Std. error', sig: 'Significant', yes: 'Yes', no: 'No', notes: 'Notes',
    date: 'Date', fit: 'Model', flag: 'Assessment', s0: 'A-posteriori s0', chi2: 'χ² test', pass: 'PASSED', fail: 'FAILED', maxw: 'Max |w|',
    heights: 'Adjusted heights', point: 'Point', height: 'Height (m)', sd: 'σ (mm)', obs: 'Observations & blunder test', from: 'From', to: 'To', dh: 'Δh (m)', len: 'L (km)',
    v: 'v (mm)', r: 'r', w: 'w', suspect: 'Suspected blunder', spill: 'Over critical – may be spill-over', fixedPt: 'Fixed', dof: 'Degrees of freedom',
    datum: 'Stable benchmarks', unstable: 'Excluded benchmarks', steps: 'Test steps', disp: 'Displacement (mm)', test: 'T', crit: 'Critical F', status: 'Conclusion', none: 'None',
    method: 'Method', ult: 'Final settlement (mm)', degree: 'Current consolidation', cv: 'Cv (m²/year)', t90: 'U = 90 % at', rmse: 'RMSE (mm)', settle: 'Settlement', mean: 'Mean final settlement', spread: 'Spread between methods',
    over100: '> 100 years', expert: 'Results are computed from the data you entered – have them reviewed by a qualified engineer before technical decisions.',
    email: 'Email', fullName: 'Full name', org: 'Organisation / company', phone: 'Phone', consent: 'I agree that Aitogy Co.,Ltd may contact me with these details. Calculation data is not stored.',
    send: 'Unlock', cancel: 'Close', unlocked: 'Unlocked – you can export Word/Excel and process larger data.', forget: 'Forget email',
    login: 'Sign in', tryPlatform: 'Use the AitoMonitoring monitoring platform', hero: 'Free monitoring calculation tools', heroSub: 'In-depth problems for dams, soft ground and survey networks – solved in your browser, with standard PDF / Word / Excel reports.',
    noStore: 'No data stored', instant: 'Instant results', standard: 'Standard reports', dev: 'Developed by',
    parseErr: (l: number, m: string) => `Line ${l}: ${m}`, badNum: 'invalid number', badDate: 'invalid date', fewCols: 'missing columns',
  },
}
type Dict = typeof L.vi
const useL = (): Dict => L[useContext(LangContext) === 'en' ? 'en' : 'vi']

interface Limits { tier: string; label: string; hstRows: number; levelObs: number; settleRows: number; perHour: number; office: boolean; promo: boolean }
interface Catalog { tier: Limits; email: string | null }

const getKey = () => { try { return localStorage.getItem(KEY) } catch { return null } }
const setKey = (k: string | null) => { try { if (k) localStorage.setItem(KEY, k); else localStorage.removeItem(KEY) } catch { /* bỏ qua */ } }
function headers(json = true): Record<string, string> {
  const h: Record<string, string> = { 'X-Aito-Csrf': '1' }
  if (json) h['Content-Type'] = 'application/json'
  const k = getKey(); if (k) h['X-Tools-Key'] = k
  return h
}
async function problem(res: Response): Promise<Error> {
  try { const j = await res.json() as { detail?: string; title?: string }; return new Error(j.detail ?? j.title ?? `HTTP ${res.status}`) } catch { return new Error(`HTTP ${res.status}`) }
}
async function post<T>(path: string, body: unknown): Promise<T> {
  const res = await fetch('/api/v1/tools' + path, { method: 'POST', credentials: 'same-origin', headers: headers(), body: JSON.stringify(body) })
  if (!res.ok) throw await problem(res)
  return await res.json() as T
}
async function download(tool: ToolId, fmt: string, body: unknown) {
  const res = await fetch(`/api/v1/tools/${tool}/report?format=${fmt}`, { method: 'POST', credentials: 'same-origin', headers: headers(), body: JSON.stringify(body) })
  if (!res.ok) throw await problem(res)
  const blob = await res.blob()
  const name = /filename\*?=(?:UTF-8'')?"?([^";]+)/i.exec(res.headers.get('Content-Disposition') ?? '')?.[1] ?? `AitoMonitoring-Tools-${tool}.${fmt}`
  const url = URL.createObjectURL(blob); const a = document.createElement('a'); a.href = url; a.download = decodeURIComponent(name); a.click(); setTimeout(() => URL.revokeObjectURL(url), 1000)
}

// ---------------------------------------------------------------- đọc số liệu dán từ Excel
function num(s: string): number {
  let t = s.trim().replace(/\s/g, '')
  if (t.includes(',') && t.includes('.')) t = t.lastIndexOf(',') > t.lastIndexOf('.') ? t.replace(/\./g, '').replace(',', '.') : t.replace(/,/g, '')
  else if (t.includes(',')) t = t.replace(',', '.')
  return t === '' ? NaN : Number(t)
}
function isoDate(s: string): string | null {
  const t = s.trim().split(/[ T]/)[0]
  let m = /^(\d{4})[-/.](\d{1,2})[-/.](\d{1,2})$/.exec(t)
  let y: number, mo: number, d: number
  if (m) { y = +m[1]; mo = +m[2]; d = +m[3] } else if ((m = /^(\d{1,2})[-/.](\d{1,2})[-/.](\d{4})$/.exec(t))) { d = +m[1]; mo = +m[2]; y = +m[3] } else return null
  const dt = new Date(Date.UTC(y, mo - 1, d))
  if (dt.getUTCFullYear() !== y || dt.getUTCMonth() !== mo - 1 || dt.getUTCDate() !== d) return null
  return `${y}-${String(mo).padStart(2, '0')}-${String(d).padStart(2, '0')}`
}
function cells(text: string): { line: number; c: string[] }[] {
  return text.split(/\r?\n/).map((l, i) => ({ line: i + 1, l: l.trim() })).filter(x => x.l.length > 0)
    .map(x => ({ line: x.line, c: x.l.includes('\t') ? x.l.split('\t') : x.l.includes(';') ? x.l.split(';') : x.l.split(/\s+/) }))
}
/** Kiểu cột: d = ngày, n = số, s = chữ. Dòng đầu không đọc được → coi là tiêu đề, bỏ qua. */
function parse(text: string, kinds: string, t: Dict): { rows: (string | number)[][]; errors: string[] } {
  const rows: (string | number)[][] = []; const errors: string[] = []
  cells(text).forEach((r, idx) => {
    if (r.c.length < kinds.length) { if (idx > 0) errors.push(t.parseErr(r.line, t.fewCols)); return }
    const out: (string | number)[] = []; let err: string | null = null
    for (let i = 0; i < kinds.length; i++) {
      const v = r.c[i].trim()
      if (kinds[i] === 'd') { const d = isoDate(v); if (!d) { err = t.badDate; break } out.push(d) }
      else if (kinds[i] === 'n') { const n = num(v); if (!Number.isFinite(n)) { err = t.badNum; break } out.push(n) }
      else out.push(v)
    }
    if (err) { if (idx > 0) errors.push(t.parseErr(r.line, err)) } else rows.push(out)
  })
  return { rows, errors }
}

// ---------------------------------------------------------------- số liệu mẫu (tổng hợp, có quy luật biết trước)
function rng(seed: number) { let s = seed >>> 0; return () => { s = (1664525 * s + 1013904223) >>> 0; return (s + 0.5) / 4294967296 } }
function gauss(r: () => number, sd: number) { return sd * Math.sqrt(-2 * Math.log(r())) * Math.cos(2 * Math.PI * r()) }
const fmtD = (d: Date) => `${String(d.getUTCDate()).padStart(2, '0')}/${String(d.getUTCMonth() + 1).padStart(2, '0')}/${d.getUTCFullYear()}`
function sampleHst(): string {
  const r = rng(7); const t0 = Date.UTC(2021, 0, 1); const lines = ['Ngày\tH (m)\tChuyển vị (mm)']
  for (let d = 0; d < 4 * 365; d += 7) {
    const dt = new Date(t0 + d * 86400000); const h = 300 + 12 * Math.sin(2 * Math.PI * d / 365.25 - 1) + 3 * Math.sin(d / 40)
    const z = (315 - h) / 30; const doy = (dt.getTime() - Date.UTC(dt.getUTCFullYear(), 0, 0)) / 86400000; const s = 2 * Math.PI * doy / 365.25; const th = (d + 1) / 100
    const y = 5 + 8 * z - 3 * z * z + 1.5 * Math.sin(s) + 0.8 * Math.cos(s) + 0.6 * th + 0.4 * Math.log(th) + gauss(r, 0.08) + (d === 707 ? 1.2 : 0)
    lines.push(`${fmtD(dt)}\t${h.toFixed(2)}\t${y.toFixed(3)}`)
  }
  return lines.join('\n')
}
const TRUTH: Record<string, number> = { R1: 10, R2: 12.345, R3: 9.876, R4: 11.111, P1: 10.5, P2: 11.8, P3: 10.95 }
const LINES: [string, string, number][] = [['R1', 'R2', 0.8], ['R2', 'R3', 1.1], ['R3', 'R4', 0.9], ['R4', 'R1', 1.0], ['R1', 'P1', 0.5], ['P1', 'P2', 0.6], ['P2', 'R2', 0.7],
  ['P2', 'P3', 0.4], ['P3', 'R3', 0.6], ['P3', 'R4', 0.8], ['P1', 'R4', 0.9], ['R1', 'R3', 1.3]]
function sampleLevel(h: Record<string, number>, seed: number): string {
  const r = rng(seed)
  return ['Từ\tĐến\tChênh cao (m)\tL (km)', ...LINES.map(([a, b, l]) => `${a}\t${b}\t${(h[b] - h[a] + gauss(r, 0.7 * Math.sqrt(l)) / 1000).toFixed(5)}\t${l}`)].join('\n')
}
function sampleSettle(): string {
  const r = rng(5); const t0 = Date.UTC(2025, 0, 1); const lines = ['Ngày\tĐộ lún (mm)']
  const U = (tv: number) => { if (tv < 0.05) return Math.sqrt(4 * tv / Math.PI); let s = 0; for (let m = 0; m < 100; m++) { const M = Math.PI * (2 * m + 1) / 2; s += 2 / (M * M) * Math.exp(-M * M * tv) } return 1 - s }
  for (let i = 0; i <= 60; i++) lines.push(`${fmtD(new Date(t0 + i * 10 * 86400000))}\t${(300 * U(10 / 365.25 * i * 10 / 25) + gauss(r, 0.6)).toFixed(1)}`)
  return lines.join('\n')
}

// ---------------------------------------------------------------- hiển thị
const n3 = (v: number | null | undefined, dp = 3) => v == null || !Number.isFinite(v) ? '—' : v.toLocaleString(undefined, { minimumFractionDigits: dp, maximumFractionDigits: dp })
const dmy = (iso: string | null | undefined) => iso ? iso.split('-').reverse().join('/') : '—'
function Chart({ series, yNames }: { series: ASeries[]; yNames?: Record<string, string> }) {
  return <Suspense fallback={<div className="chart" />}><AnalysisChart series={series} tz="Asia/Ho_Chi_Minh" yNames={yNames} /></Suspense>
}
const pts = (list: { date: string; v: number }[]) => list.map(p => ({ t: p.date + 'T00:00:00+07:00', v: p.v, q: 'VALID', flags: [], inc: true }))
function Kpis({ items }: { items: [string, string, string?][] }) {
  return <div className="tl-kpis">{items.map(([k, v, cls]) => <div key={k} className={'tl-kpi ' + (cls ?? '')}><span>{k}</span><b>{v}</b></div>)}</div>
}
function Notes({ notes, t }: { notes: string[]; t: Dict }) {
  return <div className="tl-notes"><h4>{t.notes}</h4><ul>{notes.map(n => <li key={n}>{n}</li>)}</ul><p className="tl-expert">▲ {t.expert}</p></div>
}

/* eslint-disable @typescript-eslint/no-explicit-any -- kết quả máy chủ hiển thị trực tiếp */
function HstView({ r, unit, t }: { r: any; unit: string; t: Dict }) {
  const p = r.points as any[]
  const series = (key: string, label: string, dashed = false): ASeries => ({ label, unit, gaps: [], dashed, points: pts(p.map(x => ({ date: x.date, v: x[key] }))) })
  const bad = p.filter(x => x.flag)
  return <>
    <Kpis items={[[t.r2, n3(r.r2, 4), r.r2 > 0.9 ? 'ok' : 'warn'], [t.sigmaRes, `${n3(r.sigma, 4)} ${unit}`], [t.dw, n3(r.durbinWatson, 2), r.durbinWatson < 1.2 ? 'warn' : ''],
      [t.trend, `${n3(r.timeTrendPerYear)} ${unit}`], [t.anomalies, String(p.filter(x => String(x.flag).startsWith('Bất')).length), p.some(x => String(x.flag).startsWith('Bất')) ? 'err' : 'ok'],
      [t.share, `${Math.round(r.shareHydro * 100)} / ${Math.round(r.shareSeason * 100)} / ${Math.round(r.shareTime * 100)} %`]]} />
    <h4>{t.measured} · {t.model}</h4>
    <Chart series={[series('y', t.measured), series('fit', t.model, true)]} yNames={{ [unit]: t.value }} />
    <h4>{t.hydro} · {t.season} · {t.time}</h4>
    <Chart series={[series('hydro', t.hydro), series('season', t.season), series('time', t.time)]} yNames={{ [unit]: t.component }} />
    <h4>{t.residual}</h4>
    <Chart series={[series('residual', t.residual)]} yNames={{ [unit]: t.residual }} />
    <h4>{t.coef}</h4>
    <div className="scroll"><table className="grid small"><thead><tr><th>{t.term}</th><th>{t.group}</th><th className="num">{t.val}</th><th className="num">{t.se}</th><th className="num">t</th><th className="num">p</th><th>{t.sig}</th></tr></thead>
      <tbody>{(r.terms as any[]).map(x => <tr key={x.name}><td className="mono">{x.name}</td><td>{x.group}</td><td className="num">{n3(x.value, 4)}</td><td className="num">{n3(x.stdError, 4)}</td>
        <td className="num">{n3(x.t, 2)}</td><td className="num">{x.pValue < 0.001 ? '< 0,001' : n3(x.pValue, 3)}</td><td>{x.significant ? <span className="tag ok">{t.yes}</span> : <span className="tag none">{t.no}</span>}</td></tr>)}</tbody></table></div>
    {bad.length > 0 && <><h4>{t.anomalies}</h4><div className="scroll"><table className="grid small"><thead><tr><th>{t.date}</th><th className="num">H</th><th className="num">{t.measured}</th><th className="num">{t.fit}</th><th className="num">{t.residual}</th><th>{t.flag}</th></tr></thead>
      <tbody>{bad.map(x => <tr key={x.date}><td className="mono">{dmy(x.date)}</td><td className="num">{n3(x.h, 2)}</td><td className="num">{n3(x.y)}</td><td className="num">{n3(x.fit)}</td><td className="num">{n3(x.residual)}</td>
        <td><span className={'tag ' + (String(x.flag).startsWith('Bất') ? 'err' : 'warn')}>{x.flag}</span></td></tr>)}</tbody></table></div></>}
    <Notes notes={r.notes} t={t} />
  </>
}

function LevelTables({ r, t }: { r: any; t: Dict }) {
  const maxW = Math.max(0, ...(r.residuals as any[]).map(x => Math.abs(x.w)))
  return <>
    <Kpis items={[[t.s0, n3(r.s0, 3)], [t.chi2, `${n3(r.chi2, 2)} → ${r.globalTestPassed ? t.pass : t.fail}`, r.globalTestPassed ? 'ok' : 'err'],
      [t.maxw, n3(maxW, 2), maxW > r.wCritical ? 'err' : 'ok'], [t.dof, String(r.dof)]]} />
    <h4>{t.heights}</h4>
    <div className="scroll"><table className="grid small"><thead><tr><th>{t.point}</th><th className="num">{t.height}</th><th className="num">{t.sd}</th><th /></tr></thead>
      <tbody>{(r.points as any[]).map(x => <tr key={x.point}><td className="mono">{x.point}</td><td className="num mono">{x.height.toFixed(5)}</td><td className="num">{x.fixed ? '—' : n3(x.sigmaMm, 2)}</td>
        <td>{x.fixed && <span className="tag">{t.fixedPt}</span>}</td></tr>)}</tbody></table></div>
    <h4>{t.obs}</h4>
    <div className="scroll"><table className="grid small"><thead><tr><th>#</th><th>{t.from}</th><th>{t.to}</th><th className="num">{t.dh}</th><th className="num">{t.len}</th><th className="num">{t.v}</th>
      <th className="num">{t.r}</th><th className="num">{t.w}</th><th /></tr></thead>
      <tbody>{(r.residuals as any[]).map(x => <tr key={x.index} className={x.suspect ? 'tl-bad' : ''}><td>{x.index}</td><td className="mono">{x.from}</td><td className="mono">{x.to}</td>
        <td className="num mono">{x.dh.toFixed(5)}</td><td className="num">{n3(x.lengthKm, 2)}</td><td className="num">{n3(x.vMm, 2)}</td><td className="num">{n3(x.redundancy, 2)}</td>
        <td className="num">{n3(x.w, 2)}</td><td>{x.suspect ? <span className="tag err">{t.suspect}</span> : x.overCritical ? <span className="tag warn">{t.spill}</span> : null}</td></tr>)}</tbody></table></div>
  </>
}

function StabilityView({ r, t }: { r: any; t: Dict }) {
  return <>
    <Kpis items={[[t.datum, (r.datum as string[]).join(', '), 'ok'], [t.unstable, (r.unstable as string[]).length ? (r.unstable as string[]).join(', ') : t.none, (r.unstable as string[]).length ? 'err' : 'ok'],
      [t.s0, n3(r.s0Pooled, 3)], [t.dof, String(r.dofPooled)]]} />
    <h4>{t.steps}</h4><ol className="tl-steps">{(r.steps as string[]).map(s => <li key={s}>{s}</li>)}</ol>
    <div className="scroll"><table className="grid small"><thead><tr><th>{t.point}</th><th className="num">{t.disp}</th><th className="num">{t.sd}</th><th className="num">{t.test}</th><th className="num">{t.crit}</th><th>{t.status}</th></tr></thead>
      <tbody>{(r.points as any[]).map(x => <tr key={x.point}><td className="mono">{x.point}</td><td className="num"><b>{n3(x.displacementMm, 2)}</b></td><td className="num">{n3(x.sigmaMm, 2)}</td>
        <td className="num">{n3(x.testValue, 2)}</td><td className="num">{n3(x.critical, 2)}</td>
        <td><span className={'tag ' + (String(x.status).startsWith('Mốc ổn') ? 'ok' : String(x.status).includes('có ý nghĩa') ? 'err' : 'none')}>{x.status}</span></td></tr>)}</tbody></table></div>
    <Notes notes={r.notes} t={t} />
  </>
}

function SettleView({ r, rows, t }: { r: any; rows: (string | number)[][]; t: Dict }) {
  const ok = (r.methods as any[]).filter(m => m.ok && m.curve.length)
  const series: ASeries[] = [{ label: t.measured, unit: 'mm', gaps: [], points: pts(rows.map(x => ({ date: String(x[0]), v: Number(x[1]) }))) },
    ...ok.map(m => ({ label: m.method, unit: 'mm', gaps: [], dashed: true, points: pts((m.curve as any[]).map(c => ({ date: c.date, v: c.s }))) }))]
  return <>
    <Kpis items={[[t.mean, r.ultimateMean == null ? '—' : `${n3(r.ultimateMean, 1)} mm`, 'ok'], [t.spread, r.spreadPct == null ? '—' : `${n3(r.spreadPct, 1)} %`, r.spreadPct > 15 ? 'warn' : ''],
      ['S₀', `${n3(r.s0, 1)} mm · ${dmy(r.start)}`], [t.measured, `${n3(r.sLast, 1)} mm · ${dmy(r.last)}`]]} />
    <Chart series={series} yNames={{ mm: t.settle }} />
    <div className="scroll"><table className="grid small"><thead><tr><th>{t.method}</th><th className="num">{t.ult}</th><th className="num">{t.degree}</th><th className="num">{t.cv}</th><th>{t.t90}</th><th className="num">R²</th><th className="num">{t.rmse}</th></tr></thead>
      <tbody>{(r.methods as any[]).map(m => <tr key={m.method}><td><b>{m.method}</b><div className="muted small">{m.detail}</div></td>
        <td className="num">{m.ultimate == null ? '—' : n3(m.ultimate, 1)}</td><td className="num">{m.degreeNow == null ? '—' : `${n3(m.degreeNow * 100, 1)} %`}</td>
        <td className="num">{m.cvM2PerYear == null ? '—' : n3(m.cvM2PerYear, 3)}</td><td className="mono">{m.t90 ? dmy(m.t90) : m.ok && m.ultimate != null ? t.over100 : '—'}</td>
        <td className="num">{m.r2 == null ? '—' : n3(m.r2, 3)}</td><td className="num">{m.rmseMm == null ? '—' : n3(m.rmseMm, 2)}</td></tr>)}</tbody></table></div>
    <Notes notes={r.notes} t={t} />
  </>
}
/* eslint-enable @typescript-eslint/no-explicit-any */

// ---------------------------------------------------------------- một công cụ
function ToolView({ id, cat, onUnlock, t }: { id: ToolId; cat: Catalog | null; onUnlock: () => void; t: Dict }) {
  const [text, setText] = useState(''); const [text2, setText2] = useState(''); const [fixedTxt, setFixedTxt] = useState('')
  const [name, setName] = useState(''); const [unit, setUnit] = useState('mm')
  const [hdeg, setHdeg] = useState(4); const [harm, setHarm] = useState(2); const [tlin, setTlin] = useState(true); const [tlog, setTlog] = useState(true)
  const [sigma, setSigma] = useState('1'); const [approx, setApprox] = useState('0'); const [refs, setRefs] = useState('')
  const [start, setStart] = useState(''); const [hdr, setHdr] = useState(''); const [step, setStep] = useState('0')
  const [busy, setBusy] = useState(false); const [err, setErr] = useState<string | null>(null)
  const [res, setRes] = useState<unknown>(null); const [usedRows, setUsedRows] = useState<(string | number)[][]>([])
  const kinds = id === 'hst' ? 'dnn' : id === 'settlement' ? 'dn' : 'ssnn'
  const p1 = useMemo(() => parse(text, kinds, t), [text, kinds, t])
  const p2 = useMemo(() => parse(text2, kinds, t), [text2, kinds, t])
  const sample = () => {
    setRes(null); setErr(null)
    if (id === 'hst') { setText(sampleHst()); setName('Con lắc thuận P1 – đập bê tông (mẫu)'); setUnit('mm'); setHdeg(2); setHarm(1) }
    if (id === 'leveling') { setText(sampleLevel(TRUTH, 11)); setFixedTxt('R1 10.000'); setSigma('1'); setName('Lưới khống chế độ cao (mẫu)') }
    if (id === 'stability') { setText(sampleLevel(TRUTH, 21)); setText2(sampleLevel({ ...TRUTH, R3: TRUTH.R3 - 0.012, P2: TRUTH.P2 - 0.008 }, 99)); setRefs('R1, R2, R3, R4'); setName('Lưới quan trắc lún (mẫu)') }
    if (id === 'settlement') { setText(sampleSettle()); setHdr('5'); setStart(''); setName('Mốc lún ML-01 – nền đất yếu (mẫu)') }
  }
  const obs = (rows: (string | number)[][]) => rows.map(r => ({ from: String(r[0]), to: String(r[1]), dh: Number(r[2]), lengthKm: Number(r[3]) }))
  const body = (): unknown => {
    if (id === 'hst') return { name, unit, hDegree: hdeg, harmonics: harm, timeLinear: tlin, timeLog: tlog, rows: p1.rows.map(r => ({ date: r[0], h: r[1], y: r[2] })) }
    if (id === 'leveling') return { name, sigmaKmMm: num(sigma), approxHeight: num(approx) || 0, observations: obs(p1.rows),
      fixed: fixedTxt.split(/\r?\n/).map(l => l.trim().split(/[\s;\t=]+/)).filter(x => x.length >= 2 && x[0]).map(x => ({ point: x[0], height: num(x[1]) })) }
    if (id === 'stability') return { name, sigmaKmMm: num(sigma), epoch1: obs(p1.rows), epoch2: obs(p2.rows), reference: refs.split(/[,;\s]+/).filter(Boolean) }
    return { name, start: start ? isoDate(start) : null, drainageM: hdr ? num(hdr) : null, asaokaStepDays: Math.round(num(step) || 0), rows: p1.rows.map(r => ({ date: r[0], s: r[1] })) }
  }
  const solve = async () => {
    setBusy(true); setErr(null)
    try { const b = body(); setRes(await post(`/${id}`, b)); setUsedRows(p1.rows) } catch (e) { setRes(null); setErr(e instanceof Error ? e.message : String(e)) } finally { setBusy(false) }
  }
  const exp = async (fmt: string) => {
    if (fmt !== 'pdf' && !cat?.tier.office) { onUnlock(); return }
    setBusy(true); setErr(null)
    try { await download(id, fmt, body()) } catch (e) { setErr(e instanceof Error ? e.message : String(e)) } finally { setBusy(false) }
  }
  const errs = [...p1.errors, ...p2.errors]
  const ta = (v: string, set: (s: string) => void, label: string, parsed: { rows: unknown[] }) => <label className="tl-ta">{label}
    <textarea value={v} onChange={e => setText_(set, e.target.value)} spellCheck={false} rows={10} placeholder={t.cols[id === 'stability' ? 'leveling' : id]} />
    <span className="muted small">{t.rows(parsed.rows.length)}</span></label>
  function setText_(set: (s: string) => void, s: string) { set(s); setRes(null) }
  return <div className="tl-tool">
    <div className="tl-panel">
      <div className="tl-ph"><h3>{t.step1}</h3><span className="grow" /><button type="button" onClick={sample}>{t.sample}</button>
        <button type="button" className="small" onClick={() => { setText(''); setText2(''); setFixedTxt(''); setRes(null) }}>{t.clear}</button></div>
      <p className="muted small">{t.pasteHint} <b>{t.cols[id === 'stability' ? 'leveling' : id]}</b></p>
      {id === 'stability' ? <div className="tl-two">{ta(text, setText, t.e1, p1)}{ta(text2, setText2, t.e2, p2)}</div> : ta(text, setText, '', p1)}
      {errs.length > 0 && <ul className="tl-perr">{errs.slice(0, 6).map(e => <li key={e}>{e}</li>)}{errs.length > 6 && <li>…</li>}</ul>}
      <h3>{t.step2}</h3>
      <div className="tl-params">
        <label>{t.name}<input value={name} onChange={e => setName(e.target.value)} maxLength={120} /></label>
        {id === 'hst' && <>
          <label>{t.unit}<input value={unit} onChange={e => setUnit(e.target.value)} maxLength={20} /></label>
          <label>{t.hdeg}<select value={hdeg} onChange={e => setHdeg(+e.target.value)}>{[1, 2, 3, 4].map(x => <option key={x}>{x}</option>)}</select></label>
          <label>{t.harm}<select value={harm} onChange={e => setHarm(+e.target.value)}>{[0, 1, 2].map(x => <option key={x}>{x}</option>)}</select></label>
          <label className="check"><input type="checkbox" checked={tlin} onChange={e => setTlin(e.target.checked)} />{t.tlin}</label>
          <label className="check"><input type="checkbox" checked={tlog} onChange={e => setTlog(e.target.checked)} />{t.tlog}</label>
        </>}
        {(id === 'leveling' || id === 'stability') && <label>{t.sigma}<input value={sigma} onChange={e => setSigma(e.target.value)} inputMode="decimal" /></label>}
        {id === 'leveling' && <>
          <label className="tl-wide">{t.fixed}<textarea rows={2} value={fixedTxt} onChange={e => setFixedTxt(e.target.value)} spellCheck={false} placeholder="R1 10.000" /></label>
          <label>{t.approx}<input value={approx} onChange={e => setApprox(e.target.value)} inputMode="decimal" /></label>
        </>}
        {id === 'stability' && <label className="tl-wide">{t.refs}<input value={refs} onChange={e => setRefs(e.target.value)} placeholder="R1, R2, R3, R4" /></label>}
        {id === 'settlement' && <>
          <label>{t.start}<input value={start} onChange={e => setStart(e.target.value)} placeholder="dd/mm/yyyy" /></label>
          <label>{t.hdr}<input value={hdr} onChange={e => setHdr(e.target.value)} inputMode="decimal" /></label>
          <label>{t.step}<input value={step} onChange={e => setStep(e.target.value)} inputMode="numeric" /></label>
        </>}
      </div>
      <div className="tl-solve"><button type="button" className="primary" disabled={busy || p1.rows.length === 0} onClick={() => void solve()}>{busy ? t.solving : t.solve}</button></div>
      {err && <div className="alert err">{err}</div>}
    </div>
    {res != null && <div className="tl-panel">
      <div className="tl-ph"><h3>{t.step3}</h3><span className="grow" /><span className="muted small">{t.export}</span>
        {['pdf', 'docx', 'xlsx'].map(f => <button key={f} type="button" className={f === 'pdf' ? 'primary small' : 'small'} disabled={busy} onClick={() => void exp(f)}
          title={f !== 'pdf' && !cat?.tier.office ? t.locked : undefined}>{f !== 'pdf' && !cat?.tier.office ? '🔒 ' : '↓ '}{f === 'pdf' ? 'PDF' : f === 'docx' ? 'Word' : 'Excel'}</button>)}</div>
      {id === 'hst' && <HstView r={res} unit={unit || '—'} t={t} />}
      {id === 'leveling' && <><LevelTables r={res} t={t} /><Notes notes={(res as { notes: string[] }).notes} t={t} /></>}
      {id === 'stability' && <StabilityView r={res} t={t} />}
      {id === 'settlement' && <SettleView r={res} rows={usedRows} t={t} />}
    </div>}
  </div>
}

// ---------------------------------------------------------------- mở khóa bằng email
function Unlock({ t, onClose, onDone, tool }: { t: Dict; onClose: () => void; onDone: () => void; tool: string }) {
  const [f, setF] = useState({ email: '', name: '', organization: '', phone: '', consent: false })
  const [err, setErr] = useState<string | null>(null); const [busy, setBusy] = useState(false)
  return <div className="tl-modal" role="dialog" aria-modal="true" aria-label={t.unlock} onClick={e => { if (e.target === e.currentTarget) onClose() }}>
    <form className="tl-modal-box" onSubmit={async e => {
      e.preventDefault(); setBusy(true); setErr(null)
      try { const r = await post<{ key: string }>('/register', { ...f, tool }); setKey(r.key); onDone() } catch (x) { setErr(x instanceof Error ? x.message : String(x)) } finally { setBusy(false) }
    }}>
      <h3>🔓 {t.unlock}</h3><p className="muted small">{t.unlockHint}</p>
      <label>{t.email}<input type="email" required value={f.email} onChange={e => setF({ ...f, email: e.target.value })} autoFocus /></label>
      <div className="grid2"><label>{t.fullName}<input value={f.name} onChange={e => setF({ ...f, name: e.target.value })} /></label>
        <label>{t.phone}<input value={f.phone} onChange={e => setF({ ...f, phone: e.target.value })} inputMode="tel" /></label></div>
      <label>{t.org}<input value={f.organization} onChange={e => setF({ ...f, organization: e.target.value })} /></label>
      <label className="check"><input type="checkbox" checked={f.consent} onChange={e => setF({ ...f, consent: e.target.checked })} required />{t.consent}</label>
      {err && <div className="alert err">{err}</div>}
      <div className="actions"><button type="button" onClick={onClose}>{t.cancel}</button><button type="submit" className="primary" disabled={busy}>{t.send}</button></div>
    </form>
  </div>
}

// ---------------------------------------------------------------- trang Tools (trong ứng dụng và công khai)
export function ToolsPage({ tool, go }: { tool?: string; go: (id: ToolId | null) => void }) {
  const t = useL()
  const [cat, setCat] = useState<Catalog | null>(null)
  const [unlock, setUnlock] = useState(false); const [flash, setFlash] = useState(false)
  const load = useCallback(async () => {
    try { const r = await fetch('/api/v1/tools/catalog', { credentials: 'same-origin', headers: headers(false) }); if (r.ok) setCat(await r.json() as Catalog) } catch { /* bỏ qua */ }
  }, [])
  useEffect(() => { void load() }, [load])
  const id = IDS.includes(tool as ToolId) ? tool as ToolId : null
  const lim = cat?.tier
  return <div className="tl">
    <div className="tl-bar">
      <span className="tl-free">{t.free}</span>
      {lim && <span className="tl-tier"><b>{t.tier[lim.tier] ?? lim.label}</b>{cat?.email ? ` · ${cat.email}` : ''} · <span className="muted">{t.limits(lim.hstRows, lim.perHour)}</span></span>}
      <span className="grow" />
      {lim?.tier === 'VANG_LAI' && <button type="button" className="primary" onClick={() => setUnlock(true)}>🔓 {t.unlock}</button>}
      {lim?.tier === 'EMAIL' && <button type="button" className="small" onClick={() => { setKey(null); void load() }}>{t.forget}</button>}
    </div>
    {flash && <div className="alert ok">{t.unlocked}</div>}
    {id === null ? <>
      <p className="tl-intro">{t.intro}</p>
      <div className="tl-cards">{IDS.map(x => <button key={x} type="button" className="tl-card" onClick={() => go(x)}>
        <span className="tl-field">{t.fields[x]}</span><b>{t.names[x]}</b><span className="tl-sum">{t.sums[x]}</span><span className="tl-go">{t.open}</span></button>)}</div>
    </> : <>
      <div className="tl-head"><button type="button" className="small" onClick={() => go(null)}>{t.back}</button><h2>{t.names[id]}</h2><span className="tl-field">{t.fields[id]}</span></div>
      <p className="muted">{t.sums[id]}</p>
      <ToolView key={id} id={id} cat={cat} onUnlock={() => setUnlock(true)} t={t} />
    </>}
    {unlock && <Unlock t={t} tool={id ?? ''} onClose={() => setUnlock(false)} onDone={() => { setUnlock(false); setFlash(true); void load() }} />}
  </div>
}

/** Trang công khai #/tools – không cần đăng nhập (giới thiệu + công cụ + đơn vị phát triển). */
export function PublicTools({ lang, setLang, onLogin }: { lang: 'vi' | 'en'; setLang: (l: 'vi' | 'en') => void; onLogin: () => void }) {
  const t = L[lang]
  const [route, setRoute] = useState(() => location.hash.replace(/^#\/?/, ''))
  useEffect(() => { const on = () => setRoute(location.hash.replace(/^#\/?/, '')); window.addEventListener('hashchange', on); return () => window.removeEventListener('hashchange', on) }, [])
  const sub = route.split('?')[0].split('/')[1]
  return <div className="tl-public">
    <header className="tl-top">
      <a href="#/tools" className="tl-brand"><img src="/favicon.svg" alt="" width={34} height={34} /><span><b>AitoMonitoring</b> Tools</span></a>
      <span className="grow" />
      <img className="tl-maker" src="/aitogy-logo.png" alt="AITOGY Co.,Ltd – Trust & Quality" width={92} height={35} />
      <div className="lang" role="group" aria-label="language">{(['vi', 'en'] as const).map(l => <button key={l} type="button" className={l === lang ? 'on' : ''} onClick={() => setLang(l)}>{l.toUpperCase()}</button>)}</div>
      <button type="button" className="primary" onClick={onLogin}>{t.login}</button>
    </header>
    {!sub && <section className="tl-hero">
      <h1>{t.hero}</h1><p>{t.heroSub}</p>
      <div className="tl-badges"><span>🔒 {t.noStore}</span><span>⚡ {t.instant}</span><span>📄 {t.standard}</span></div>
    </section>}
    <main className="tl-main"><ToolsPage tool={sub} go={id => { location.hash = id ? `#/tools/${id}` : '#/tools' }} /></main>
    <footer className="tl-foot">
      <span>{t.dev} <b>Aitogy Co.,Ltd</b> · <a href="tel:+84867751331">+84 867 751 331</a></span>
      <span className="grow" />
      <button type="button" className="small" onClick={onLogin}>{t.tryPlatform} →</button>
    </footer>
  </div>
}
