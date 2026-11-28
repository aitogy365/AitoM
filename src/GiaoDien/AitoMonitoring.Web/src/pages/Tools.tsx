import { lazy, Suspense, useCallback, useContext, useEffect, useMemo, useRef, useState } from 'react'
import type { ASeries } from '../AnalysisChart'
import { LangContext } from '../i18n'

const AnalysisChart = lazy(() => import('../AnalysisChart').then(m => ({ default: m.AnalysisChart })))

/**
 * Menu Tools – công cụ tính toán quan trắc MIỄN PHÍ (chủ dự án 27/11/2026). Dùng được không cần đăng nhập (#/tools) và trong ứng dụng (menu 04).
 * Người dùng dán số liệu (Excel) → máy chủ giải → kết quả + báo cáo PDF/Word/Excel. Máy chủ KHÔNG lưu số liệu.
 * 3 bậc: khách vãng lai · để lại email (mã lưu trong trình duyệt) · khách hàng AitoMonitoring (đăng nhập).
 * Tệp có từ điển vi/en riêng (khai trong scripts/kiem-chuyen-ngu.mjs như MapPage).
 */
export type ToolId = 'hst' | 'leveling' | 'stability' | 'horizontal' | 'hstability' | 'settlement'
const IDS: ToolId[] = ['hst', 'leveling', 'stability', 'horizontal', 'hstability', 'settlement']
const isHz = (id: ToolId) => id === 'horizontal' || id === 'hstability'
/** Ngôn ngữ gửi máy chủ (thông báo lỗi, nhận xét, báo cáo theo VI/EN – 28/11/2026); cập nhật mỗi lần ToolsPage vẽ. */
let LANG: 'vi' | 'en' = 'vi'
const KEY = 'aito.tools.key'

const L = {
  vi: {
    title: 'Công cụ tính toán quan trắc', free: 'Miễn phí', intro: 'Dán số liệu từ Excel, hệ thống giải bài toán và xuất báo cáo chuẩn. Số liệu của bạn không được lưu trên máy chủ.',
    tier: { VANG_LAI: 'Khách vãng lai', EMAIL: 'Đã mở khóa bằng email', KHACH_HANG: 'Khách hàng AitoMonitoring' } as Record<string, string>,
    limits: (r: number, h: number) => `tối đa ${r.toLocaleString()} dòng · ${h} lượt/giờ`,
    unlock: 'Mở khóa miễn phí', unlockHint: 'Để lại email để xuất Word/Excel, tính số liệu lớn hơn và bỏ dòng giới thiệu trên báo cáo.',
    open: 'Mở công cụ →', back: '← Tất cả công cụ',
    names: { hst: 'Mô hình HST số liệu đập', leveling: 'Bình sai lưới thủy chuẩn', stability: 'Kiểm định ổn định mốc', horizontal: 'Bình sai lưới mặt bằng (2D)',
      hstability: 'Kiểm định ổn định mốc mặt bằng', settlement: 'Dự báo lún cố kết' } as Record<ToolId, string>,
    fields: { hst: 'Đập – hồ chứa', leveling: 'Trắc địa – lún', stability: 'Trắc địa – lún', horizontal: 'Trắc địa – chuyển dịch', hstability: 'Trắc địa – chuyển dịch',
      settlement: 'Địa kỹ thuật – nền đất yếu' } as Record<ToolId, string>,
    sums: {
      hst: 'Hồi quy bội tách ảnh hưởng mực nước, mùa và thời gian; kiểm định thống kê; phát hiện lần đo bất thường.',
      leveling: 'Bình phương nhỏ nhất có trọng số, lưới có gốc hoặc tự do; sai số trung phương, kiểm định χ², phát hiện sai số thô (Baarda).',
      stability: 'So hai chu kỳ đo: phép thử đồng dạng F, tìm mốc gốc dịch chuyển, chuyển dịch có ý nghĩa của từng điểm.',
      horizontal: 'Hướng, góc, cạnh; lưới có gốc hoặc tự do, bình phương nhỏ nhất lặp; elip sai số, kiểm định χ², phát hiện sai số thô; tự tính tọa độ gần đúng.',
      hstability: 'Hai chu kỳ đo lưới mặt bằng: phép thử đồng dạng khử tịnh tiến và xoay, tìm mốc gốc dịch chuyển, véc-tơ chuyển dịch ngang từng điểm.',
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
    hzPts: 'Điểm và tọa độ', hzPtsCols: 'Tên | E/Y (m) | N/X (m) | Gốc (1 = điểm gốc). Điểm cần xác định có thể bỏ trống tọa độ – hệ thống tự tính.',
    hzObsDir: 'Trạm | Điểm ngắm | Hướng | Cạnh ngang (m) – để trống hướng hoặc cạnh nếu không đo', hzObsAng: 'Trạm | Ngắm sau | Ngắm trước | Góc | Cạnh tới ngắm trước (m, có thể trống)',
    hzMode: 'Kiểu sổ đo', modeDir: 'Hướng (mỗi trạm một ẩn định hướng)', modeAng: 'Góc bằng (ngắm sau → ngắm trước)', angUnit: 'Đơn vị góc',
    uDms: 'Độ-phút-giây (DDD.MMSS hoặc 123°45′12″)', uDeg: 'Độ thập phân', uGon: 'Grad (gon)',
    sigDir: 'σ hướng (″) – góc = √2·σ', sigA: 'σ cạnh a (mm)', sigB: 'σ cạnh b (ppm)', badAng: 'góc không hợp lệ', nothing: 'không có hướng/cạnh',
    coords: 'Tọa độ sau bình sai và elip sai số', ellA: 'A (mm)', ellB: 'B (mm)', ellAz: 'φA (°)', mp: 'mP (mm)', newPt: 'Mới', approxPt: 'tọa độ gần đúng tự tính',
    kind: 'Loại', station: 'Trạm', backsight: 'Ngắm sau', obsV: 'Trị đo', vU: 'v (″ / mm)', kDir: 'Hướng', kAng: 'Góc', kDist: 'Cạnh', iters: 'Số lần lặp',
    plot: 'Sơ đồ lưới', ellScale: (k: string) => `Elip sai số phóng đại ×${k}`, vecScale: (k: string) => `Véc-tơ chuyển dịch phóng đại ×${k}`, de: 'ΔE (mm)', dn: 'ΔN (mm)', az: 'Phương vị (°)',
  },
  en: {
    title: 'Monitoring calculation tools', free: 'Free', intro: 'Paste data from Excel; the platform solves the problem and exports a standard report. Your data is not stored on the server.',
    tier: { VANG_LAI: 'Guest', EMAIL: 'Unlocked with email', KHACH_HANG: 'AitoMonitoring customer' } as Record<string, string>,
    limits: (r: number, h: number) => `up to ${r.toLocaleString()} rows · ${h} runs/hour`,
    unlock: 'Unlock for free', unlockHint: 'Leave your email to export Word/Excel, process larger data and remove the promo line from reports.',
    open: 'Open tool →', back: '← All tools',
    names: { hst: 'HST model for dam data', leveling: 'Levelling network adjustment', stability: 'Benchmark stability test', horizontal: 'Horizontal network adjustment (2D)',
      hstability: '2D benchmark stability test', settlement: 'Consolidation settlement forecast' } as Record<ToolId, string>,
    fields: { hst: 'Dams – reservoirs', leveling: 'Surveying – settlement', stability: 'Surveying – settlement', horizontal: 'Surveying – displacement', hstability: 'Surveying – displacement',
      settlement: 'Geotechnics – soft ground' } as Record<ToolId, string>,
    sums: {
      hst: 'Multiple regression separating water level, seasonal and time effects; statistical tests; outlier detection.',
      leveling: 'Weighted least squares, fixed or free network; standard deviations, χ² test, blunder detection (Baarda).',
      stability: 'Two epochs: F congruence test, locating moved reference benchmarks, significant displacement of each point.',
      horizontal: 'Directions, angles, distances; fixed or free network, iterative least squares; error ellipses, χ² test, blunder detection; approximate coordinates computed automatically.',
      hstability: 'Two epochs of a horizontal network: congruence test removing translation and rotation, locating moved references, horizontal displacement vector of each point.',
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
    hzPts: 'Points and coordinates', hzPtsCols: 'Name | E/Y (m) | N/X (m) | Fixed (1 = fixed point). Coordinates of unknown points may be left empty – they are computed automatically.',
    hzObsDir: 'Station | Target | Direction | Horizontal distance (m) – leave direction or distance empty if not measured', hzObsAng: 'Station | Backsight | Foresight | Angle | Distance to foresight (m, optional)',
    hzMode: 'Field book type', modeDir: 'Directions (one orientation unknown per station)', modeAng: 'Horizontal angles (backsight → foresight)', angUnit: 'Angle unit',
    uDms: 'Degrees-minutes-seconds (DDD.MMSS or 123°45′12″)', uDeg: 'Decimal degrees', uGon: 'Gon',
    sigDir: 'σ direction (″) – angle = √2·σ', sigA: 'σ distance a (mm)', sigB: 'σ distance b (ppm)', badAng: 'invalid angle', nothing: 'no direction/distance',
    coords: 'Adjusted coordinates and error ellipses', ellA: 'A (mm)', ellB: 'B (mm)', ellAz: 'φA (°)', mp: 'mP (mm)', newPt: 'New', approxPt: 'approximate coordinates computed',
    kind: 'Kind', station: 'Station', backsight: 'Backsight', obsV: 'Observed', vU: 'v (″ / mm)', kDir: 'Direction', kAng: 'Angle', kDist: 'Distance', iters: 'Iterations',
    plot: 'Network diagram', ellScale: (k: string) => `Error ellipses magnified ×${k}`, vecScale: (k: string) => `Displacement vectors magnified ×${k}`, de: 'ΔE (mm)', dn: 'ΔN (mm)', az: 'Azimuth (°)',
  },
}
type Dict = typeof L.vi
const useL = (): Dict => L[useContext(LangContext) === 'en' ? 'en' : 'vi']

interface Limits { tier: string; label: string; hstRows: number; levelObs: number; settleRows: number; perHour: number; office: boolean; promo: boolean; hzObs: number }
interface Catalog { tier: Limits; email: string | null }

const getKey = () => { try { return localStorage.getItem(KEY) } catch { return null } }
const setKey = (k: string | null) => { try { if (k) localStorage.setItem(KEY, k); else localStorage.removeItem(KEY) } catch { /* bỏ qua */ } }
function headers(json = true): Record<string, string> {
  const h: Record<string, string> = { 'X-Aito-Csrf': '1', 'Accept-Language': LANG }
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
  const res = await fetch(`/api/v1/tools/${tool}/report?format=${fmt}&lang=${LANG}`, { method: 'POST', credentials: 'same-origin', headers: headers(), body: JSON.stringify(body) })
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

// ---------------------------------------------------------------- sổ đo lưới mặt bằng
type HzUnit = 'dms' | 'deg' | 'gon'
type HzMode = 'dir' | 'ang'
interface HzObsIn { kind: 'DIR' | 'ANGLE' | 'DIST'; at: string; to: string; value: number; from?: string }
interface HzPtIn { name: string; e: number | null; n: number | null; fixed: boolean }
const blank = (v: string | undefined) => v == null || /^\s*[-—–]?\s*$/.test(v)
/** Góc → độ thập phân. Có ký hiệu (123°45′12.3″, 123-45-12.3, 123:45:12.3) hoặc theo đơn vị chọn: DDD.MMSSs · độ thập phân · grad. */
function angleDeg(raw: string, u: HzUnit): number {
  const v = raw.trim().replace(/[′’]/g, "'").replace(/[″”]/g, '"').replace(/''/g, '"')
  if (/\d\s*[°:'"-]/.test(v)) {
    const p = v.split(/[°:'"\-\s]+/).filter(Boolean).map(num)
    if (p.length === 0 || p.length > 3 || p.some(x => !Number.isFinite(x)) || (p[1] ?? 0) >= 60 || (p[2] ?? 0) >= 60) return NaN
    return p[0] + (p[1] ?? 0) / 60 + (p[2] ?? 0) / 3600
  }
  const n = num(v)
  if (!Number.isFinite(n)) return NaN
  if (u === 'deg') return n
  if (u === 'gon') return n * 0.9
  const [ip, fp = ''] = v.replace(',', '.').split('.')
  const f = fp.padEnd(4, '0'); const mm = Number(f.slice(0, 2)); const ss = Number(f.slice(2, 4) + '.' + (f.slice(4) || '0'))
  if (!(mm < 60 && ss < 60)) return NaN
  return Number(ip) + mm / 60 + ss / 3600
}
function parseHzPoints(text: string, t: Dict): { rows: HzPtIn[]; errors: string[] } {
  const rows: HzPtIn[] = []; const errors: string[] = []
  cells(text).forEach((r, idx) => {
    const c = r.c.map(x => x.trim()); const name = c[0]
    const e = blank(c[1]) ? null : num(c[1]); const n = blank(c[2]) ? null : num(c[2])
    if ((e != null && !Number.isFinite(e)) || (n != null && !Number.isFinite(n)) || (e == null) !== (n == null)) { if (idx > 0) errors.push(t.parseErr(r.line, t.badNum)); return }
    rows.push({ name, e, n, fixed: /^(1|x|\*|g|gốc|goc|fixed|f|true|y|yes|có)$/i.test(c[3] ?? '') })
  })
  return { rows, errors }
}
function parseHzObs(text: string, mode: HzMode, u: HzUnit, t: Dict): { rows: HzObsIn[]; errors: string[] } {
  const rows: HzObsIn[] = []; const errors: string[] = []
  cells(text).forEach((r, idx) => {
    const c = r.c.map(x => x.trim()); const need = mode === 'dir' ? 3 : 4
    const fail = (m: string) => { if (idx > 0) errors.push(t.parseErr(r.line, m)) }
    if (c.length < need - 1 || !c[0] || !c[1]) return fail(t.fewCols)
    const out: HzObsIn[] = []
    if (mode === 'dir') {
      if (!blank(c[2])) { const a = angleDeg(c[2], u); if (!Number.isFinite(a)) return fail(t.badAng); out.push({ kind: 'DIR', at: c[0], to: c[1], value: a }) }
      if (!blank(c[3])) { const d = num(c[3]); if (!(d > 0)) return fail(t.badNum); out.push({ kind: 'DIST', at: c[0], to: c[1], value: d }) }
    } else {
      if (!c[2]) return fail(t.fewCols)
      const a = angleDeg(c[3] ?? '', u); if (!Number.isFinite(a)) return fail(t.badAng)
      out.push({ kind: 'ANGLE', at: c[0], from: c[1], to: c[2], value: a })
      if (!blank(c[4])) { const d = num(c[4]); if (!(d > 0)) return fail(t.badNum); out.push({ kind: 'DIST', at: c[0], to: c[2], value: d }) }
    }
    if (out.length === 0) return fail(t.nothing)
    rows.push(...out)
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
const HZ: Record<string, [number, number]> = { A: [1000, 1000], B: [1600, 1050], C: [1580, 1560], D: [1040, 1610], M1: [1310, 1290], M2: [1850, 1330] }
const azDeg = (a: [number, number], b: [number, number]) => { const x = Math.atan2(b[0] - a[0], b[1] - a[1]) * 180 / Math.PI; return x < 0 ? x + 360 : x }
function dmsTxt(deg: number): string {
  let t = Math.round((((deg % 360) + 360) % 360) * 36000) / 36000; let d = Math.floor(t); t = (t - d) * 60; let m = Math.floor(t + 1e-9); let sec = (t - m) * 60
  if (sec >= 59.95) { sec = 0; m++ } if (m >= 60) { m = 0; d = (d + 1) % 360 }
  return `${d}°${String(m).padStart(2, '0')}'${sec.toFixed(1).padStart(4, '0')}"`
}
function sampleHzPoints(fixed: boolean): string {
  return ['Điểm\tE (m)\tN (m)\tGốc', ...Object.entries(HZ).map(([k, [e, n]]) => fixed ? (k === 'A' || k === 'B' ? `${k}\t${e.toFixed(3)}\t${n.toFixed(3)}\t1` : `${k}\t\t\t`)
    : `${k}\t${Math.round(e)}\t${Math.round(n)}\t`)].join('\n')
}
function sampleHzObs(seed: number, moved: Record<string, [number, number]> = {}, blunder = false): string {
  const r = rng(seed); const c = { ...HZ, ...moved }; const names = Object.keys(c); const lines = ['Trạm\tNgắm\tHướng\tCạnh (m)']
  names.forEach((st, i) => names.filter(x => x !== st).forEach(to => {
    const dir = azDeg(c[st], c[to]) - 41.7 * i + gauss(r, 1.5) / 3600 + (blunder && st === 'B' && to === 'M2' ? 12 / 3600 : 0)
    const d = names.indexOf(to) > i ? (Math.hypot(c[to][0] - c[st][0], c[to][1] - c[st][1]) + gauss(r, 1.5) / 1000).toFixed(4) : ''
    lines.push(`${st}\t${to}\t${dmsTxt(dir)}\t${d}`)
  }))
  return lines.join('\n')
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
      [t.trend, `${n3(r.timeTrendPerYear)} ${unit}`], [t.anomalies, String(p.filter(x => x.level === 3).length), p.some(x => x.level === 3) ? 'err' : 'ok'],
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
        <td><span className={'tag ' + (x.level === 3 ? 'err' : 'warn')}>{x.flag}</span></td></tr>)}</tbody></table></div></>}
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

interface NetPt { name: string; e: number; n: number; fixed?: boolean }
const nice = (k: number) => { const p = Math.pow(10, Math.floor(Math.log10(k))); const m = k / p; return (m >= 5 ? 5 : m >= 2 ? 2 : 1) * p }
/** Sơ đồ lưới (Bắc hướng lên): tuyến đo, điểm gốc ▲, elip sai số (lớn nhất ≈ 8 % kích thước lưới) hoặc véc-tơ chuyển dịch (≈ 16 %) phóng đại. */
function NetPlot({ pts, links, ell, vec, t }: { pts: NetPt[]; links: [string, string][]; ell?: Record<string, { a: number; b: number; az: number }>;
  vec?: Record<string, { de: number; dn: number; code: string }>; t: Dict }) {
  if (pts.length === 0) return null
  const es = pts.map(p => p.e), ns = pts.map(p => p.n)
  const minE = Math.min(...es), maxE = Math.max(...es), minN = Math.min(...ns), maxN = Math.max(...ns)
  const span = Math.max(maxE - minE, maxN - minN, 1); const pad = span * 0.14
  const W = maxE - minE + 2 * pad, H = maxN - minN + 2 * pad
  const X = (e: number) => e - minE + pad, Y = (n: number) => maxN - n + pad
  const by = new Map(pts.map(p => [p.name, p]))
  const sizes = [...Object.values(ell ?? {}).map(x => x.a), ...Object.values(vec ?? {}).map(x => Math.hypot(x.de, x.dn))].filter(x => x > 0)
  const mag = nice(span * (vec ? 0.16 : 0.08) / (Math.max(1e-6, ...sizes) / 1000)); const k = mag / 1000
  const fs = span * 0.032; const rr = span * 0.009
  return <figure className="tl-net">
    <svg viewBox={`0 0 ${W.toFixed(3)} ${H.toFixed(3)}`} role="img" aria-label={t.plot}>
      <defs><marker id="tl-arr" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="4" markerHeight="4" orient="auto-start-reverse"><path d="M0,0L10,5L0,10z" fill="context-stroke" /></marker></defs>
      {links.map(([a, b]) => { const p = by.get(a), q = by.get(b); return p && q ? <line key={a + '|' + b} x1={X(p.e)} y1={Y(p.n)} x2={X(q.e)} y2={Y(q.n)} className="tl-net-link" /> : null })}
      {ell && pts.map(p => { const x = ell[p.name]; return x && x.a > 0 ? <ellipse key={'e' + p.name} cx={X(p.e)} cy={Y(p.n)} rx={x.a * k} ry={Math.max(x.b * k, span * 0.0005)}
        transform={`rotate(${(x.az - 90).toFixed(2)} ${X(p.e)} ${Y(p.n)})`} className="tl-net-ell" /> : null })}
      {vec && pts.map(p => { const v = vec[p.name]; return v && Math.hypot(v.de, v.dn) > 0 ? <line key={'v' + p.name} x1={X(p.e)} y1={Y(p.n)} x2={X(p.e) + v.de * k} y2={Y(p.n) - v.dn * k}
        className={'tl-net-vec ' + tagOf(v.code)} markerEnd="url(#tl-arr)" /> : null })}
      {pts.map(p => p.fixed
        ? <polygon key={'p' + p.name} points={`${X(p.e)},${Y(p.n) - rr * 1.6} ${X(p.e) - rr * 1.4},${Y(p.n) + rr} ${X(p.e) + rr * 1.4},${Y(p.n) + rr}`} className="tl-net-fix" />
        : <circle key={'p' + p.name} cx={X(p.e)} cy={Y(p.n)} r={rr} className="tl-net-pt" />)}
      {pts.map(p => <text key={'t' + p.name} x={X(p.e) + rr * 1.8} y={Y(p.n) - rr * 1.8} fontSize={fs} className="tl-net-lbl">{p.name}</text>)}
      <g transform={`translate(${W - pad * 0.45} ${pad * 0.9})`}><line x1={0} y1={0} x2={0} y2={-pad * 0.6} className="tl-net-north" markerEnd="url(#tl-arr)" />
        <text x={0} y={fs * 1.1} fontSize={fs} textAnchor="middle" className="tl-net-lbl">N</text></g>
    </svg>
    <figcaption className="muted small">{ell ? t.ellScale(mag.toLocaleString()) : t.vecScale(mag.toLocaleString())}</figcaption>
  </figure>
}
const hzLinks = (res: any[]): [string, string][] => {
  const seen = new Set<string>(); const out: [string, string][] = []
  const add = (a: string, b: string) => { const key = a < b ? a + '|' + b : b + '|' + a; if (!seen.has(key)) { seen.add(key); out.push([a, b]) } }
  res.forEach(x => { add(x.at, x.to); if (x.from) add(x.at, x.from) })
  return out
}
const kindTxt = (k: string, t: Dict) => k === 'DIR' ? t.kDir : k === 'ANGLE' ? t.kAng : t.kDist
function dmsShow(v: number) { return dmsTxt(v).replace("'", '′').replace('"', '″') }

function HzTables({ r, t }: { r: any; t: Dict }) {
  const maxW = Math.max(0, ...(r.residuals as any[]).map(x => Math.abs(x.w)))
  return <>
    <Kpis items={[[t.s0, n3(r.s0, 3)], [t.chi2, `${n3(r.chi2, 2)} → ${r.globalTestPassed ? t.pass : t.fail}`, r.globalTestPassed ? 'ok' : 'err'],
      [t.maxw, n3(maxW, 2), maxW > r.wCritical ? 'err' : 'ok'], [t.dof, String(r.dof)], [t.iters, String(r.iterations)]]} />
    <h4>{t.plot}</h4>
    <NetPlot t={t} pts={(r.points as any[]).map(p => ({ name: p.point, e: p.e, n: p.n, fixed: p.fixed }))} links={hzLinks(r.residuals)}
      ell={Object.fromEntries((r.points as any[]).filter(p => !p.fixed).map(p => [p.point, { a: p.ellAMm, b: p.ellBMm, az: p.ellAzDeg }]))} />
    <h4>{t.coords}</h4>
    <div className="scroll"><table className="grid small"><thead><tr><th>{t.point}</th><th className="num">E / Y (m)</th><th className="num">N / X (m)</th><th className="num">{t.mp}</th>
      <th className="num">{t.ellA}</th><th className="num">{t.ellB}</th><th className="num">{t.ellAz}</th><th /></tr></thead>
      <tbody>{(r.points as any[]).map(x => <tr key={x.point}><td className="mono">{x.point}</td><td className="num mono">{x.e.toFixed(4)}</td><td className="num mono">{x.n.toFixed(4)}</td>
        <td className="num">{x.fixed ? '—' : n3(x.sigmaPMm, 2)}</td><td className="num">{x.fixed ? '—' : n3(x.ellAMm, 2)}</td><td className="num">{x.fixed ? '—' : n3(x.ellBMm, 2)}</td>
        <td className="num">{x.fixed ? '—' : n3(x.ellAzDeg, 1)}</td>
        <td>{x.fixed ? <span className="tag">{t.fixedPt}</span> : x.provisional ? <span className="tag none" title={t.approxPt}>{t.newPt} *</span> : <span className="tag none">{t.newPt}</span>}</td></tr>)}</tbody></table></div>
    <h4>{t.obs}</h4>
    <div className="scroll"><table className="grid small"><thead><tr><th>#</th><th>{t.kind}</th><th>{t.station}</th><th>{t.backsight}</th><th>{t.to}</th><th className="num">{t.obsV}</th>
      <th className="num">{t.vU}</th><th className="num">{t.r}</th><th className="num">{t.w}</th><th /></tr></thead>
      <tbody>{(r.residuals as any[]).map(x => <tr key={x.index} className={x.suspect ? 'tl-bad' : ''}><td>{x.index}</td><td>{kindTxt(x.kind, t)}</td><td className="mono">{x.at}</td>
        <td className="mono">{x.from ?? ''}</td><td className="mono">{x.to}</td><td className="num mono">{x.kind === 'DIST' ? x.observed.toFixed(4) : dmsShow(x.observed)}</td>
        <td className="num">{n3(x.v, 2)}</td><td className="num">{n3(x.redundancy, 2)}</td><td className="num">{n3(x.w, 2)}</td>
        <td>{x.suspect ? <span className="tag err">{t.suspect}</span> : x.overCritical ? <span className="tag warn">{t.spill}</span> : null}</td></tr>)}</tbody></table></div>
  </>
}

function HzStabilityView({ r, t }: { r: any; t: Dict }) {
  const e1 = r.epoch1
  return <>
    <Kpis items={[[t.datum, (r.datum as string[]).join(', '), 'ok'], [t.unstable, (r.unstable as string[]).length ? (r.unstable as string[]).join(', ') : t.none, (r.unstable as string[]).length ? 'err' : 'ok'],
      [t.s0, n3(r.s0Pooled, 3)], [t.dof, String(r.dofPooled)]]} />
    <h4>{t.steps}</h4><ol className="tl-steps">{(r.steps as string[]).map(s => <li key={s}>{s}</li>)}</ol>
    <h4>{t.plot}</h4>
    <NetPlot t={t} pts={(e1.points as any[]).map(p => ({ name: p.point, e: p.e, n: p.n, fixed: (r.datum as string[]).includes(p.point) }))} links={hzLinks(e1.residuals)}
      vec={Object.fromEntries((r.points as any[]).map(p => [p.point, { de: p.deMm, dn: p.dnMm, code: p.code }]))} />
    <div className="scroll"><table className="grid small"><thead><tr><th>{t.point}</th><th className="num">{t.de}</th><th className="num">{t.dn}</th><th className="num">{t.disp}</th><th className="num">{t.az}</th>
      <th className="num">{t.sd}</th><th className="num">{t.test}</th><th className="num">{t.crit}</th><th>{t.status}</th></tr></thead>
      <tbody>{(r.points as any[]).map(x => <tr key={x.point}><td className="mono">{x.point}</td><td className="num">{n3(x.deMm, 2)}</td><td className="num">{n3(x.dnMm, 2)}</td>
        <td className="num"><b>{n3(x.displacementMm, 2)}</b></td><td className="num">{n3(x.azimuthDeg, 1)}</td><td className="num">{n3(x.sigmaMm, 2)}</td>
        <td className="num">{n3(x.testValue, 2)}</td><td className="num">{n3(x.critical, 2)}</td><td><StatusTag code={x.code} text={x.status} /></td></tr>)}</tbody></table></div>
    <Notes notes={r.notes} t={t} />
  </>
}

const tagOf = (code: string) => code === 'STABLE' ? 'ok' : code === 'MOVED' || code === 'REF_MOVED' ? 'err' : code === 'REF_SMALL' ? 'warn' : 'none'
function StatusTag({ code, text }: { code: string; text: string }) { return <span className={'tag ' + tagOf(code)}>{text}</span> }

function StabilityView({ r, t }: { r: any; t: Dict }) {
  return <>
    <Kpis items={[[t.datum, (r.datum as string[]).join(', '), 'ok'], [t.unstable, (r.unstable as string[]).length ? (r.unstable as string[]).join(', ') : t.none, (r.unstable as string[]).length ? 'err' : 'ok'],
      [t.s0, n3(r.s0Pooled, 3)], [t.dof, String(r.dofPooled)]]} />
    <h4>{t.steps}</h4><ol className="tl-steps">{(r.steps as string[]).map(s => <li key={s}>{s}</li>)}</ol>
    <div className="scroll"><table className="grid small"><thead><tr><th>{t.point}</th><th className="num">{t.disp}</th><th className="num">{t.sd}</th><th className="num">{t.test}</th><th className="num">{t.crit}</th><th>{t.status}</th></tr></thead>
      <tbody>{(r.points as any[]).map(x => <tr key={x.point}><td className="mono">{x.point}</td><td className="num"><b>{n3(x.displacementMm, 2)}</b></td><td className="num">{n3(x.sigmaMm, 2)}</td>
        <td className="num">{n3(x.testValue, 2)}</td><td className="num">{n3(x.critical, 2)}</td>
        <td><StatusTag code={x.code} text={x.status} /></td></tr>)}</tbody></table></div>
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
      <tbody>{(r.methods as any[]).map(m => <tr key={m.code || m.method}><td><b>{m.method}</b><div className="muted small">{m.detail}</div></td>
        <td className="num">{m.ultimate == null ? '—' : n3(m.ultimate, 1)}</td><td className="num">{m.degreeNow == null ? '—' : `${n3(m.degreeNow * 100, 1)} %`}</td>
        <td className="num">{m.cvM2PerYear == null ? '—' : n3(m.cvM2PerYear, 3)}</td><td className="mono">{m.t90 ? dmy(m.t90) : m.ok && m.ultimate != null ? t.over100 : '—'}</td>
        <td className="num">{m.r2 == null ? '—' : n3(m.r2, 3)}</td><td className="num">{m.rmseMm == null ? '—' : n3(m.rmseMm, 2)}</td></tr>)}</tbody></table></div>
    <Notes notes={r.notes} t={t} />
  </>
}
/* eslint-enable @typescript-eslint/no-explicit-any */

// ---------------------------------------------------------------- một công cụ
function ToolView({ id, cat, onUnlock, t, lang }: { id: ToolId; cat: Catalog | null; onUnlock: () => void; t: Dict; lang: string }) {
  const [text, setText] = useState(''); const [text2, setText2] = useState(''); const [fixedTxt, setFixedTxt] = useState('')
  const [name, setName] = useState(''); const [unit, setUnit] = useState('mm')
  const [hdeg, setHdeg] = useState(4); const [harm, setHarm] = useState(2); const [tlin, setTlin] = useState(true); const [tlog, setTlog] = useState(true)
  const [sigma, setSigma] = useState('1'); const [approx, setApprox] = useState('0'); const [refs, setRefs] = useState('')
  const [start, setStart] = useState(''); const [hdr, setHdr] = useState(''); const [step, setStep] = useState('0')
  const [busy, setBusy] = useState(false); const [err, setErr] = useState<string | null>(null)
  const [res, setRes] = useState<unknown>(null); const [usedRows, setUsedRows] = useState<(string | number)[][]>([])
  const [ptsTxt, setPtsTxt] = useState(''); const [mode, setMode] = useState<HzMode>('dir'); const [aUnit, setAUnit] = useState<HzUnit>('dms')
  const [sigDir, setSigDir] = useState('2'); const [sigA, setSigA] = useState('2'); const [sigB, setSigB] = useState('2')
  const hz = isHz(id)
  const kinds = id === 'hst' ? 'dnn' : id === 'settlement' ? 'dn' : 'ssnn'
  const p1 = useMemo(() => parse(text, kinds, t), [text, kinds, t])
  const p2 = useMemo(() => parse(text2, kinds, t), [text2, kinds, t])
  const h1 = useMemo(() => parseHzObs(text, mode, aUnit, t), [text, mode, aUnit, t])
  const h2 = useMemo(() => parseHzObs(text2, mode, aUnit, t), [text2, mode, aUnit, t])
  const hp = useMemo(() => parseHzPoints(ptsTxt, t), [ptsTxt, t])
  const c1 = hz ? h1 : p1; const c2 = hz ? h2 : p2
  const sample = () => {
    setRes(null); setErr(null)
    if (id === 'hst') { setText(sampleHst()); setName('Con lắc thuận P1 – đập bê tông (mẫu)'); setUnit('mm'); setHdeg(2); setHarm(1) }
    if (id === 'leveling') { setText(sampleLevel(TRUTH, 11)); setFixedTxt('R1 10.000'); setSigma('1'); setName('Lưới khống chế độ cao (mẫu)') }
    if (id === 'stability') { setText(sampleLevel(TRUTH, 21)); setText2(sampleLevel({ ...TRUTH, R3: TRUTH.R3 - 0.012, P2: TRUTH.P2 - 0.008 }, 99)); setRefs('R1, R2, R3, R4'); setName('Lưới quan trắc lún (mẫu)') }
    if (id === 'settlement') { setText(sampleSettle()); setHdr('5'); setStart(''); setName('Mốc lún ML-01 – nền đất yếu (mẫu)') }
    if (id === 'horizontal') { setPtsTxt(sampleHzPoints(true)); setText(sampleHzObs(5, {}, true)); setMode('dir'); setAUnit('dms'); setSigDir('1.5'); setSigA('1.5'); setSigB('1'); setName('Lưới khống chế mặt bằng đập (mẫu)') }
    if (id === 'hstability') {
      setPtsTxt(sampleHzPoints(false)); setText(sampleHzObs(7)); setText2(sampleHzObs(8, { D: [HZ.D[0] + 0.011, HZ.D[1] - 0.009], M1: [HZ.M1[0] - 0.006, HZ.M1[1] + 0.008] }))
      setMode('dir'); setAUnit('dms'); setSigDir('1.5'); setSigA('1.5'); setSigB('1'); setRefs('A, B, C, D'); setName('Lưới quan trắc chuyển dịch ngang (mẫu)')
    }
  }
  const obs = (rows: (string | number)[][]) => rows.map(r => ({ from: String(r[0]), to: String(r[1]), dh: Number(r[2]), lengthKm: Number(r[3]) }))
  const body = (): unknown => {
    if (id === 'hst') return { name, unit, hDegree: hdeg, harmonics: harm, timeLinear: tlin, timeLog: tlog, rows: p1.rows.map(r => ({ date: r[0], h: r[1], y: r[2] })) }
    if (id === 'leveling') return { name, sigmaKmMm: num(sigma), approxHeight: num(approx) || 0, observations: obs(p1.rows),
      fixed: fixedTxt.split(/\r?\n/).map(l => l.trim().split(/[\s;\t=]+/)).filter(x => x.length >= 2 && x[0]).map(x => ({ point: x[0], height: num(x[1]) })) }
    if (id === 'stability') return { name, sigmaKmMm: num(sigma), epoch1: obs(p1.rows), epoch2: obs(p2.rows), reference: refs.split(/[,;\s]+/).filter(Boolean) }
    const sig = { sigmaDirSec: num(sigDir), sigmaDistMm: num(sigA), sigmaDistPpm: num(sigB) || 0 }
    if (id === 'horizontal') return { name, ...sig, points: hp.rows, observations: h1.rows }
    if (id === 'hstability') return { name, ...sig, points: hp.rows, epoch1: h1.rows, epoch2: h2.rows, reference: refs.split(/[,;\s]+/).filter(Boolean) }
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
  // đổi ngôn ngữ → tính lại để nhận xét, thông báo theo ngôn ngữ mới
  const first = useRef(true)
  useEffect(() => {
    if (first.current) { first.current = false; return }
    if (res != null) void solve()
  }, [lang]) // eslint-disable-line react-hooks/exhaustive-deps
  const errs = [...c1.errors, ...c2.errors, ...(hz ? hp.errors : [])]
  const colsTxt = hz ? (mode === 'dir' ? t.hzObsDir : t.hzObsAng) : t.cols[id === 'stability' ? 'leveling' : id]
  const ta = (v: string, set: (s: string) => void, label: string, parsed: { rows: unknown[] }) => <label className="tl-ta">{label}
    <textarea value={v} onChange={e => setText_(set, e.target.value)} spellCheck={false} rows={10} placeholder={colsTxt} />
    <span className="muted small">{t.rows(parsed.rows.length)}</span></label>
  function setText_(set: (s: string) => void, s: string) { set(s); setRes(null) }
  return <div className="tl-tool">
    <div className="tl-panel">
      <div className="tl-ph"><h3>{t.step1}</h3><span className="grow" /><button type="button" onClick={sample}>{t.sample}</button>
        <button type="button" className="small" onClick={() => { setText(''); setText2(''); setFixedTxt(''); setPtsTxt(''); setRes(null) }}>{t.clear}</button></div>
      <p className="muted small">{t.pasteHint} <b>{colsTxt}</b></p>
      {hz && <label className="tl-ta">{t.hzPts}<textarea value={ptsTxt} onChange={e => setText_(setPtsTxt, e.target.value)} spellCheck={false} rows={5} placeholder={t.hzPtsCols} />
        <span className="muted small">{t.hzPtsCols} · {t.rows(hp.rows.length)}</span></label>}
      {id === 'stability' || id === 'hstability' ? <div className="tl-two">{ta(text, setText, t.e1, c1)}{ta(text2, setText2, t.e2, c2)}</div> : ta(text, setText, '', c1)}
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
        {hz && <>
          <label>{t.hzMode}<select value={mode} onChange={e => { setMode(e.target.value as HzMode); setRes(null) }}><option value="dir">{t.modeDir}</option><option value="ang">{t.modeAng}</option></select></label>
          <label>{t.angUnit}<select value={aUnit} onChange={e => { setAUnit(e.target.value as HzUnit); setRes(null) }}><option value="dms">{t.uDms}</option><option value="deg">{t.uDeg}</option><option value="gon">{t.uGon}</option></select></label>
          <label>{t.sigDir}<input value={sigDir} onChange={e => setSigDir(e.target.value)} inputMode="decimal" /></label>
          <label>{t.sigA}<input value={sigA} onChange={e => setSigA(e.target.value)} inputMode="decimal" /></label>
          <label>{t.sigB}<input value={sigB} onChange={e => setSigB(e.target.value)} inputMode="decimal" /></label>
        </>}
        {(id === 'stability' || id === 'hstability') && <label className="tl-wide">{t.refs}<input value={refs} onChange={e => setRefs(e.target.value)} placeholder={id === 'stability' ? 'R1, R2, R3, R4' : 'A, B, C, D'} /></label>}
        {id === 'settlement' && <>
          <label>{t.start}<input value={start} onChange={e => setStart(e.target.value)} placeholder="dd/mm/yyyy" /></label>
          <label>{t.hdr}<input value={hdr} onChange={e => setHdr(e.target.value)} inputMode="decimal" /></label>
          <label>{t.step}<input value={step} onChange={e => setStep(e.target.value)} inputMode="numeric" /></label>
        </>}
      </div>
      <div className="tl-solve"><button type="button" className="primary" disabled={busy || c1.rows.length === 0} onClick={() => void solve()}>{busy ? t.solving : t.solve}</button></div>
      {err && <div className="alert err">{err}</div>}
    </div>
    {res != null && <div className="tl-panel">
      <div className="tl-ph"><h3>{t.step3}</h3><span className="grow" /><span className="muted small">{t.export}</span>
        {['pdf', 'docx', 'xlsx'].map(f => <button key={f} type="button" className={f === 'pdf' ? 'primary small' : 'small'} disabled={busy} onClick={() => void exp(f)}
          title={f !== 'pdf' && !cat?.tier.office ? t.locked : undefined}>{f !== 'pdf' && !cat?.tier.office ? '🔒 ' : '↓ '}{f === 'pdf' ? 'PDF' : f === 'docx' ? 'Word' : 'Excel'}</button>)}</div>
      {id === 'hst' && <HstView r={res} unit={unit || '—'} t={t} />}
      {id === 'leveling' && <><LevelTables r={res} t={t} /><Notes notes={(res as { notes: string[] }).notes} t={t} /></>}
      {id === 'stability' && <StabilityView r={res} t={t} />}
      {id === 'horizontal' && <><HzTables r={res} t={t} /><Notes notes={(res as { notes: string[] }).notes} t={t} /></>}
      {id === 'hstability' && <HzStabilityView r={res} t={t} />}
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
  const lang = useContext(LangContext) === 'en' ? 'en' : 'vi'
  LANG = lang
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
      <ToolView key={id} id={id} cat={cat} onUnlock={() => setUnlock(true)} t={t} lang={lang} />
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
