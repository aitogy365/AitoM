import { lazy, Suspense, useEffect, useMemo, useState } from 'react'
import type { ASeries } from '../AnalysisChart'
import { SheetGrid } from './SheetGrid'
import { toNum, type ColSpec } from './sheet'
import { isoVn, parseWith, resolveOrder, type DateMode, type DateOrder } from '../ngay'
import { DatePick } from './DatePick'

const AnalysisChart = lazy(() => import('../AnalysisChart').then(m => ({ default: m.AnalysisChart })))

/**
 * 5 module phân tích – dự báo trong Tools (chủ dự án 28/11/2026: "để HẾT ở ngoài Tools", tự đủ: dán số liệu → tính → báo cáo; máy chủ không lưu).
 * fc-dam (chuyển vị đập), fc-seepage (thấm – áp lực nước lỗ rỗng), fc-embankment (lún nền đắp), fc-structure (lún công trình), fc-excavation (lún quanh hố đào).
 * Thuật toán: đường cong tiệm cận, HST/HTT/HST động, ARX, Kalman, GPR, Gradient Boosting, LSTM, GRU, Transformer, vật lý, lai. Từ điển vi/en riêng (CO_TU_DIEN_RIENG).
 */
export type FcId = 'fc-dam' | 'fc-seepage' | 'fc-embankment' | 'fc-structure' | 'fc-excavation'
export const FC_IDS: FcId[] = ['fc-dam', 'fc-seepage', 'fc-embankment', 'fc-structure', 'fc-excavation']
const MODULE: Record<FcId, string> = { 'fc-dam': 'DAM_DISPLACEMENT', 'fc-seepage': 'DAM_SEEPAGE', 'fc-embankment': 'SETTLEMENT_EMBANKMENT', 'fc-structure': 'SETTLEMENT_STRUCTURE', 'fc-excavation': 'SETTLEMENT_EXCAVATION' }

const FC = {
  vi: {
    names: { 'fc-dam': 'Dự báo chuyển vị đập', 'fc-seepage': 'Áp lực nước lỗ rỗng', 'fc-embankment': 'Dự báo lún nền đắp', 'fc-structure': 'Dự báo lún công trình', 'fc-excavation': 'Lún quanh hố đào' } as Record<FcId, string>,
    fields: { 'fc-dam': 'Đập – hồ chứa', 'fc-seepage': 'Đập – thấm', 'fc-embankment': 'Địa kỹ thuật – nền đất yếu', 'fc-structure': 'Kết cấu – lún', 'fc-excavation': 'Địa kỹ thuật – hố đào' } as Record<FcId, string>,
    sums: {
      'fc-dam': 'HST · HTT · HST động · ARX · Kalman · GPR · XGBoost · LSTM · GRU · Transformer · dầm công-xôn · lai: dự báo theo kịch bản mực nước, kiểm định cuộn, so sánh đối chứng.',
      'fc-seepage': 'Áp lực/cột nước theo mực nước hồ, lượng mưa: ARX · Kalman · HST · học máy · thấm khuếch tán 1D · lai; tương quan trễ, gradient thấm giữa hai điểm.',
      'fc-embankment': 'Hyperbol · hàm mũ · Gompertz · ARX · Kalman · học máy · cố kết Terzaghi theo lịch đắp tải · lai; kiểm định cuộn và khoảng dự báo hiệu chỉnh.',
      'fc-structure': 'Mốc lún có tọa độ: lún theo kỳ gốc, tốc độ, lún lệch từng cặp, mặt phẳng nghiêng; dự báo lún từng mốc bằng các mô hình chung.',
      'fc-excavation': 'Mốc theo khoảng cách tới mép hố đào: mặt cắt lún, Peck · Clough & O\'Rourke · Hsieh & Ou; dự báo lún theo độ sâu đào.',
    } as Record<FcId, string>,
    project: 'Tên đối tượng (in trên báo cáo)', series: 'Chuỗi số liệu', date: 'Ngày đo', value: 'Giá trị',
    yName: { 'fc-dam': 'Chuyển vị (mm)', 'fc-seepage': 'Cột nước / áp lực', 'fc-embankment': 'Độ lún (mm)', 'fc-structure': 'Độ lún (mm)', 'fc-excavation': 'Độ lún (mm)' } as Record<FcId, string>,
    drv: { H: 'Mực nước hồ H (m)', T: 'Nhiệt độ (°C)', RAIN: 'Lượng mưa (mm)', LOAD: 'Tải / chiều cao đắp', D: 'Độ sâu đào (m)', B: 'Cột nước điểm B (m)' } as Record<string, string>,
    opt: '(tùy chọn)', algo: 'Thuật toán', fam: { CURVE: 'Đường cong', STAT: 'Thống kê', DYN: 'Động lực', ML: 'Học máy', PHYS: 'Vật lý – lai' } as Record<string, string>,
    needs: (d: string) => `cần ${d}`, horizon: 'Thời hạn dự báo (ngày)', vh: 'Thời hạn kiểm định (ngày)', compare: 'So sánh với các mô hình khác (kiểm định cuộn)',
    scen: 'Kịch bản điều khiển', hold: 'Giữ giá trị cuối', linear: 'Tuyến tính tới', clim: 'Trung bình nhiều năm', target: 'giá trị cuối kỳ',
    hd: 'Bậc đa thức H', harm: 'Cặp điều hòa mùa', damH: 'Chiều cao đập Hd (m)', baseEl: 'Cao trình đáy (m)', sensorH: 'Điểm đo cách đáy z (m)',
    len: { 'fc-seepage': 'Chiều dài thấm L (m) – để quy ra D', 'fc-embankment': 'Đường thấm H_dr (m) – để quy ra c_v' } as Record<string, string>,
    crit: 'Tiêu chí chấp nhận (tùy chọn)', maxRmse: 'RMSE tối đa', minCov: 'Độ phủ 90 % tối thiểu (%)',
    solve: 'Lập mô hình và dự báo', solving: 'Đang tính… (học máy có thể mất 10–40 giây)', none: 'Chưa có số liệu.',
    status: 'Trạng thái', origin: 'Gốc dự báo', n: 'Số mẫu', sigma: 'σ', coef: 'Tham số mô hình', valid: 'Kiểm định cuộn', bucket: 'Thời hạn (ngày)', base: 'RMSE đối chứng',
    cov: 'Độ phủ 90 %', cmp: 'So sánh mô hình', model: 'Mô hình', fcTab: 'Giá trị dự báo', lo: 'Cận dưới', hi: 'Cận trên', note: 'Ghi chú', outV: 'ngoài thời hạn kiểm định', outD: 'ngoại suy',
    meas: 'Số đo', fcs: 'Dự báo', band: 'Khoảng 90 %', notes: 'Nhận xét', assume: 'Giả định kịch bản',
    lag: 'Tương quan trễ với mực nước', lagRun: 'Tính tương quan trễ', best: 'Trễ tương quan mạnh nhất', days: 'ngày',
    grad: 'Gradient thấm A→B', gradL: 'Khoảng cách A–B L (m)', gradRun: 'Tính gradient', gradLast: 'Gradient gần nhất',
    marks: 'Mốc', reads: 'Số đo mốc', epochs: 'Ngày đo từng kỳ (tiêu đề cột của bảng)', epoch1: 'Ngày đo (trống = hôm nay)', sCol: 'Độ lún (mm)', zCol: 'Cao độ (m)', oneEpoch: 'Một kỳ đo: tính lún lệch, mặt phẳng lún. Muốn dự báo theo thời gian, bấm "+ Thêm kỳ" và nhập độ lún các kỳ.', epoch: 'Kỳ', addEp: '+ Thêm kỳ', delEp: '− Bớt kỳ cuối', wideHint: 'Mỗi dòng một mốc: Mốc | tọa độ | độ lún. Nhiều kỳ: mỗi kỳ thêm một cột độ lún (ngày đo ở tiêu đề). Dán từ Excel có dòng tiêu đề là các ngày đo → tự nhận các kỳ.', badEp: 'Ngày kỳ chưa đọc được', mark: 'Mốc', x: 'x (m)', y: 'y (m)', off: 'Cách mép hố (m)', kind: 'Số đo là', elev: 'Cao độ (m) – lún = Z gốc − Z', settle: 'Độ lún (mm, xuống là dương)',
    he: 'Chiều sâu đào He (m)', dvm: 'δvm cố định (mm, trống = khớp theo số đo)', depthTab: 'Độ sâu đào theo ngày (tùy chọn)', spatial: 'Phân tích không gian', spRun: 'Phân tích lún theo mốc',
    rows: 'Lún theo mốc', rate: 'Tốc độ (mm/ngày)', at: 'Ngày', plane: 'Mặt phẳng lún', conclT: 'Kết quả dự báo – tóm tắt dễ hiểu', eqT: 'Phương trình mô hình (hệ số đã khớp):', tilt: 'Độ nghiêng', dir: 'Hướng lún nhiều hơn', eqUnits: 's: độ lún (mm); x, y: tọa độ mốc (m) – x hướng Đông, y hướng Bắc', compass: ['Bắc', 'Đông Bắc', 'Đông', 'Đông Nam', 'Nam', 'Tây Nam', 'Tây', 'Tây Bắc'], perM: 'mm mỗi mét', alongX: 'Theo trục x (Đông)', alongY: 'Theo trục y (Bắc)', diff: 'Lún lệch lớn nhất (độ dốc dây cung)',
    a: 'Mốc A', b: 'Mốc B', l: 'L (m)', dd: 'Lún lệch (mm)', slope: 'Độ dốc', emp: 'Đường lún kinh nghiệm', method: 'Phương pháp', env: 'Giới hạn tham khảo (mm)',
    empNote: 'Hệ số mặc định theo dạng phổ biến – kỹ sư PHẢI đối chiếu bản gốc Peck (1969), Clough & O\'Rourke (1990), Hsieh & Ou (1998) và miền áp dụng theo loại đất.',
    fcMark: 'Dự báo cho mốc', pick: 'Chọn mốc', sample: 'Số liệu mẫu', clear: 'Xóa', export: 'Xuất báo cáo', locked: 'Để lại email (miễn phí) để xuất Word/Excel',
    caution: 'Kết quả là ước lượng thống kê/cơ học đơn giản từ số liệu bạn nhập – không phải kết luận an toàn; cần kỹ sư có thẩm quyền đánh giá.',
    kMarks: 'Số mốc', kMax: 'Lún lớn nhất', kMean: 'Lún trung bình', kDiffMax: 'Độ dốc lún lệch lớn nhất', kBest: 'Đường kinh nghiệm khớp nhất', hist: 'Lún theo thời gian (6 mốc đầu)',
    sigmaK: 'Độ lệch chuẩn phần dư σ', rmseK: 'RMSE kiểm định ngoài mẫu', maxV: 'Đã kiểm định tới', comp: 'Thành phần', term: 'Số hạng', val: 'Giá trị',
    groups: { C: 'Hằng số', H: 'Thủy tĩnh', S: 'Mùa', R: 'Nhiệt độ', T: 'Thời gian', M: 'Tham số mô hình', D: 'Miền / độ trễ' } as Record<string, string>,
    validHint: 'Dòng tô vàng: mô hình kém hơn đối chứng (giữ giá trị cuối) ở thời hạn đó. q90 = sai số tuyệt đối 90 % dùng cho khoảng dự báo.',
    ratio: 'RMSE / đối chứng', ratioHint: 'Xếp theo RMSE kiểm định ngoài mẫu (nhỏ là tốt). Tỉ số < 1: tốt hơn đối chứng giữ giá trị cuối.', bestM: 'tốt nhất',
    badDate: 'Ngày không đọc được', badNum: 'Không phải số', profile: 'Mặt cắt lún và đường kinh nghiệm',
  },
  en: {
    names: { 'fc-dam': 'Dam displacement forecast', 'fc-seepage': 'Seepage Analysis and Prediction', 'fc-embankment': 'Embankment settlement forecast', 'fc-structure': 'Structure Settlement', 'fc-excavation': 'Deep excavation settlement' } as Record<FcId, string>,
    fields: { 'fc-dam': 'Dams – reservoirs', 'fc-seepage': 'Dams – seepage', 'fc-embankment': 'Geotechnics – soft ground', 'fc-structure': 'Structures – settlement', 'fc-excavation': 'Geotechnics – excavation' } as Record<FcId, string>,
    sums: {
      'fc-dam': 'HST · HTT · dynamic HST · ARX · Kalman · GPR · XGBoost · LSTM · GRU · Transformer · cantilever · hybrid: water-level scenario forecast, rolling validation, baseline comparison.',
      'fc-seepage': 'Pressure/head versus Reservoir Water Level, Rainfall: ARX · Kalman · HST · ML · 1D diffusion seepage · hybrid; lag correlation, hydraulic gradient between two points.',
      'fc-embankment': 'Hyperbolic · exponential · Gompertz · ARX · Kalman · ML · Terzaghi consolidation with load history · hybrid; rolling validation and calibrated intervals.',
      'fc-structure': 'Settlement marks with coordinates: settlement since base epoch, rate, pairwise differential, tilt plane; per-mark forecast with the shared models.',
      'fc-excavation': 'Marks by distance to the excavation edge: settlement profile, Peck · Clough & O\'Rourke · Hsieh & Ou; settlement forecast against excavation depth.',
    } as Record<FcId, string>,
    project: 'Object name (printed on the report)', series: 'Data series', date: 'Date', value: 'Value',
    yName: { 'fc-dam': 'Displacement (mm)', 'fc-seepage': 'Head / pressure', 'fc-embankment': 'Settlement (mm)', 'fc-structure': 'Settlement (mm)', 'fc-excavation': 'Settlement (mm)' } as Record<FcId, string>,
    drv: { H: 'Reservoir Water Level H (m)', T: 'Temperature (°C)', RAIN: 'Rainfall (mm)', LOAD: 'Load / fill height', D: 'Excavation depth (m)', B: 'Head at point B (m)' } as Record<string, string>,
    opt: '(optional)', algo: 'Algorithm', fam: { CURVE: 'Curves', STAT: 'Statistical', DYN: 'Dynamic', ML: 'Machine learning', PHYS: 'Physics – hybrid' } as Record<string, string>,
    needs: (d: string) => `needs ${d}`, horizon: 'Forecast horizon (days)', vh: 'Validation horizon (days)', compare: 'Compare with other models (rolling validation)',
    scen: 'Driver scenario', hold: 'Hold last value', linear: 'Linear to', clim: 'Multi-year mean', target: 'end value',
    hd: 'H polynomial degree', harm: 'Seasonal harmonics', damH: 'Dam height Hd (m)', baseEl: 'Base elevation (m)', sensorH: 'Sensor height z (m)',
    len: { 'fc-seepage': 'Seepage length L (m) – to derive D', 'fc-embankment': 'Drainage path H_dr (m) – to derive c_v' } as Record<string, string>,
    crit: 'Acceptance criteria (optional)', maxRmse: 'Max RMSE', minCov: 'Min 90 % coverage (%)',
    solve: 'Build model and forecast', solving: 'Computing… (ML may take 10–40 s)', none: 'No data yet.',
    status: 'Status', origin: 'Forecast origin', n: 'Samples', sigma: 'σ', coef: 'Model parameters', valid: 'Rolling validation', bucket: 'Horizon (days)', base: 'Baseline RMSE',
    cov: 'Coverage 90 %', cmp: 'Model comparison', model: 'Model', fcTab: 'Forecast values', lo: 'Lower', hi: 'Upper', note: 'Note', outV: 'beyond validated horizon', outD: 'extrapolation',
    meas: 'Measured', fcs: 'Forecast', band: '90 % band', notes: 'Notes', assume: 'Scenario assumptions',
    lag: 'Lag correlation with water level', lagRun: 'Compute lag correlation', best: 'Strongest lag', days: 'days',
    grad: 'Hydraulic gradient A→B', gradL: 'Distance A–B L (m)', gradRun: 'Compute gradient', gradLast: 'Latest gradient',
    marks: 'Marks', reads: 'Mark readings', epochs: 'Survey date of each epoch (column headers)', epoch1: 'Survey date (empty = today)', sCol: 'Settlement (mm)', zCol: 'Elevation (m)', oneEpoch: 'One epoch: differential settlement and settlement plane. To forecast over time, click "+ Add epoch" and enter each epoch.', epoch: 'Epoch', addEp: '+ Add epoch', delEp: '− Remove last epoch', wideHint: 'One row per mark: Mark | coordinates | settlement. Several epochs: one settlement column per epoch (survey date in the header). Paste from Excel with a header row of survey dates → epochs are detected automatically.', badEp: 'Epoch date not readable', mark: 'Mark', x: 'x (m)', y: 'y (m)', off: 'Offset from edge (m)', kind: 'Readings are', elev: 'Elevation (m) – settlement = Z base − Z', settle: 'Settlement (mm, down positive)',
    he: 'Excavation depth He (m)', dvm: 'Fixed δvm (mm, empty = fit to data)', depthTab: 'Excavation depth by date (optional)', spatial: 'Spatial analysis', spRun: 'Analyse settlement by mark',
    rows: 'Settlement by mark', rate: 'Rate (mm/day)', at: 'Date', plane: 'Settlement plane', conclT: 'Forecast result – plain summary', eqT: 'Model equation (fitted coefficients):', tilt: 'Tilt', dir: 'Direction of greater settlement', eqUnits: 's: settlement (mm); x, y: mark coordinates (m) – x East, y North', compass: ['North', 'North-East', 'East', 'South-East', 'South', 'South-West', 'West', 'North-West'], perM: 'mm per metre', alongX: 'Along x (East)', alongY: 'Along y (North)', diff: 'Largest differential settlement (chord slope)',
    a: 'Mark A', b: 'Mark B', l: 'L (m)', dd: 'Differential (mm)', slope: 'Slope', emp: 'Empirical profiles', method: 'Method', env: 'Reference envelope (mm)',
    empNote: 'Default coefficients in their common form – the engineer MUST check against Peck (1969), Clough & O\'Rourke (1990), Hsieh & Ou (1998) and the soil-type scope.',
    fcMark: 'Forecast for mark', pick: 'Pick a mark', sample: 'Sample data', clear: 'Clear', export: 'Export report', locked: 'Leave an email (free) to export Word/Excel',
    caution: 'Statistical/simplified-mechanics estimates from your data – not a safety conclusion; must be reviewed by an authorised engineer.',
    kMarks: 'Marks', kMax: 'Max settlement', kMean: 'Mean settlement', kDiffMax: 'Largest differential slope', kBest: 'Best-fitting empirical profile', hist: 'Settlement history (first 6 marks)',
    sigmaK: 'Residual standard deviation σ', rmseK: 'Out-of-sample RMSE', maxV: 'Validated up to', comp: 'Component', term: 'Term', val: 'Value',
    groups: { C: 'Constant', H: 'Hydrostatic', S: 'Seasonal', R: 'Temperature', T: 'Time', M: 'Model parameters', D: 'Domain / lag' } as Record<string, string>,
    validHint: 'Yellow rows: the model is worse than the baseline (hold last value) at that horizon. q90 = 90 % absolute error used for the forecast band.',
    ratio: 'RMSE / baseline', ratioHint: 'Ranked by out-of-sample RMSE (smaller is better). Ratio < 1: better than the hold-last-value baseline.', bestM: 'best',
    badDate: 'Unreadable date', badNum: 'Not a number', profile: 'Settlement profile and empirical curves',
  },
}
type FcDict = typeof FC.vi
type FcApi = { post: <T>(path: string, body: unknown) => Promise<T>; download: (tool: string, fmt: string, body: unknown) => Promise<void> }
type Algo = { code: string; name: string; family: string; requires: string[] }
type Mod = { code: string; name: string; algorithms: Algo[] }
type Pt = { t: string; v: number }
// eslint-disable-next-line @typescript-eslint/no-explicit-any
type Any = any

/** Ngày theo thứ tự đã chọn / tự nhận (ngay.ts) → ISO giờ Việt Nam (+07:00). */
function isoT(s: string, order: DateOrder): string | null { const p = parseWith(s ?? '', order); return p ? isoVn(p) : null }
const n3 = (v: number | null | undefined, dp = 3) => v == null || !Number.isFinite(v) ? '—' : v.toLocaleString(undefined, { minimumFractionDigits: dp, maximumFractionDigits: dp })
const dmy = (t: string) => new Date(t).toLocaleDateString('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh' })
/** Số có nghĩa (khoa học): 5 chữ số có nghĩa; |v| < 1e-3 hoặc ≥ 1e6 → dạng lũy thừa 1,2345·10⁻⁷. */
function sig(v: number | null | undefined, digits = 5): string {
  if (v == null || !Number.isFinite(v)) return '—'
  if (v === 0) return '0'
  const a = Math.abs(v)
  if (a < 1e-3 || a >= 1e6) {
    const e = Math.floor(Math.log10(a)); const m = v / Math.pow(10, e)
    const sup = String(e).replace(/-/g, '⁻').replace(/\d/g, d => '⁰¹²³⁴⁵⁶⁷⁸⁹'[+d])
    return `${m.toLocaleString(undefined, { minimumFractionDigits: digits - 1, maximumFractionDigits: digits - 1 })}·10${sup}`
  }
  const dp = Math.max(0, Math.min(6, digits - 1 - Math.floor(Math.log10(a))))
  return v.toLocaleString(undefined, { minimumFractionDigits: dp, maximumFractionDigits: dp })
}
function Kp({ k, v, sub, cls }: { k: string; v: string; sub?: string; cls?: string }) {
  return <div className={'tl-kpi ' + (cls ?? '')}><span>{k}</span><b>{v}</b>{sub && <i className="fc-sub">{sub}</i>}</div>
}
/** Nhóm hệ số theo thành phần của mô hình (hằng số, thủy tĩnh, mùa, nhiệt độ, thời gian, tham số, miền/độ trễ). */
function groupCoef(list: { name: string; value: number }[], t: FcDict): { label: string; items: { name: string; value: number }[] }[] {
  const key = (n: string) => /^a0/.test(n) ? 'C' : /z\^/.test(n) ? 'H' : /sin|cos/.test(n) ? 'S' : /^d1/.test(n) ? 'R' : /θ/.test(n) ? 'T' : /^(Hmin|Hmax|τ)$/.test(n) ? 'D' : 'M'
  return ['C', 'H', 'S', 'R', 'T', 'M', 'D'].map(k => ({ label: t.groups[k], items: list.filter(c => key(c.name) === k) })).filter(g => g.items.length > 0)
}
/** Xếp hạng so sánh theo RMSE kiểm định tăng dần; mô hình không áp dụng được xuống cuối. */
function rankCompare(list: Any[]): Any[] { return [...list].sort((a, b) => (a.rmse ?? Infinity) - (b.rmse ?? Infinity)) }
const EMP: Record<'vi' | 'en', Record<string, string>> = {
  vi: { CLOUGH_SAND: "Clough & O'Rourke – cát", CLOUGH_STIFF_CLAY: "Clough & O'Rourke – sét cứng", CLOUGH_SOFT_CLAY: "Clough & O'Rourke – sét mềm", HSIEH_OU_CONCAVE: 'Hsieh & Ou – dạng lõm',
    HSIEH_OU_SPANDREL: 'Hsieh & Ou – dạng tam giác', PECK_I: 'Peck – vùng I', PECK_II: 'Peck – vùng II', PECK_III: 'Peck – vùng III' },
  en: { CLOUGH_SAND: "Clough & O'Rourke – sand", CLOUGH_STIFF_CLAY: "Clough & O'Rourke – stiff clay", CLOUGH_SOFT_CLAY: "Clough & O'Rourke – soft clay", HSIEH_OU_CONCAVE: 'Hsieh & Ou – concave',
    HSIEH_OU_SPANDREL: 'Hsieh & Ou – spandrel', PECK_I: 'Peck – zone I', PECK_II: 'Peck – zone II', PECK_III: 'Peck – zone III' },
}
const sp = (label: string, unit: string, pts: { t: string; v: number | null }[], dashed = false): ASeries =>
  ({ label, unit, points: pts.map(p => ({ t: p.t, v: p.v, q: 'OK', flags: [], inc: true })), gaps: [], dashed })

/** Các cột chuỗi điều khiển theo module (H, T, RAIN, LOAD, D) + cột phụ B (gradient). */
const DRIVERS: Record<FcId, string[]> = { 'fc-dam': ['H', 'T'], 'fc-seepage': ['H', 'RAIN', 'B'], 'fc-embankment': ['LOAD'], 'fc-structure': [], 'fc-excavation': [] }

// ---------------------------------------------------------------- số liệu mẫu (tổng hợp, có nhiễu – chỉ để dùng thử)
function rng(seed: number) { let s = seed; return () => { s = (s * 1103515245 + 12345) % 2147483648; return s / 2147483648 } }
function g(r: () => number) { return Math.sqrt(-2 * Math.log(r() + 1e-12)) * Math.cos(2 * Math.PI * r()) }
const day = (i: number) => { const d = new Date(Date.UTC(2023, 0, 1) + i * 86400000); return `${String(d.getUTCDate()).padStart(2, '0')}/${String(d.getUTCMonth() + 1).padStart(2, '0')}/${d.getUTCFullYear()}` }
function sampleSeries(id: FcId): string[][] {
  const r = rng(11); const out: string[][] = []
  if (id === 'fc-dam') for (let i = 0; i < 900; i += 3) { const h = 150 + 12 * Math.sin(2 * Math.PI * (i - 60) / 365); const T = 25 + 7 * Math.sin(2 * Math.PI * (i - 100) / 365)
    out.push([day(i), (2 + 0.0008 * Math.pow(h - 135, 2.2) + 0.25 * Math.sin(2 * Math.PI * (i - 30) / 365) + 0.002 * i + 0.15 * g(r)).toFixed(2), h.toFixed(2), T.toFixed(1)]) }
  if (id === 'fc-seepage') { let u = 20; for (let i = 0; i < 720; i += 2) { const h = 150 + 12 * Math.sin(2 * Math.PI * (i - 60) / 365); u = 0.9 * u + 0.1 * (0.6 * (h - 120)); out.push([day(i), (u + 0.08 * g(r)).toFixed(2), h.toFixed(2), Math.max(0, 30 * g(r)).toFixed(0), (u - 3 + 0.05 * g(r)).toFixed(2)]) } }
  if (id === 'fc-embankment') for (let i = 0; i <= 420; i += 5) { const load = i < 30 ? 2 * i / 30 : i < 90 ? 2 : i < 120 ? 2 + 2 * (i - 90) / 30 : 4
    const U = (tv: number) => tv <= 0 ? 0 : tv < 0.2 ? Math.sqrt(4 * tv / Math.PI) : 1 - 8 / (Math.PI * Math.PI) * Math.exp(-Math.PI * Math.PI * tv / 4)
    const s = 60 * (i > 15 ? 2 * U((i - 15) / 220) : 0) + 60 * (i > 105 ? 2 * U((i - 105) / 220) : 0); out.push([day(i), (s + 0.8 * g(r)).toFixed(1), load.toFixed(2)]) }
  return out
}
/** Mẫu dạng sổ đo lún: mỗi dòng một mốc (mã + tọa độ / khoảng cách), mỗi cột một kỳ đo (ngày ở tiêu đề). */
function sampleMarks(id: FcId): { wide: string[][]; epochs: string[]; depth: string[][] } {
  const r = rng(5); const wide: string[][] = []; const depth: string[][] = []
  if (id === 'fc-structure') {
    const epochs = Array.from({ length: 17 }, (_, k) => day(k * 30))
    const pts = [['M1', 0, 0], ['M2', 30, 0], ['M3', 60, 0], ['M4', 0, 20], ['M5', 30, 20], ['M6', 60, 20]] as [string, number, number][]
    for (const [c, x, y] of pts) wide.push([c, String(x), String(y), ...epochs.map((_, k) => { const s = (25 + 0.4 * x + 0.3 * y) * (1 - Math.exp(-k * 30 / 180)); return (12.5 - s / 1000 + 0.0005 * g(r)).toFixed(4) })])
    return { wide, epochs, depth }
  }
  const epochs = Array.from({ length: 21 }, (_, k) => day(k * 10))
  const offs = [1, 3, 6, 9, 12, 16, 22, 30, 40]
  offs.forEach((o, j) => wide.push([`L${j + 1}`, String(o), ...epochs.map((_, k) => { const he = Math.min(15, k * 1.2); const x = o / 15; const ratio = x <= 0.5 ? 1.6 * x + 0.2 : x <= 2 ? -0.6 * x + 1.3 : x <= 4 ? -0.05 * x + 0.2 : 0
    return (40 * he / 15 * ratio + 0.4 * g(r)).toFixed(1) })]))
  for (let k = 0; k <= 20; k++) depth.push([day(k * 10), Math.min(15, k * 1.2).toFixed(1)])
  return { wide, epochs, depth }
}

// ---------------------------------------------------------------- vẽ mặt cắt (SVG, không dùng thuộc tính style – CSP)
function ProfilePlot({ prof, emp, t, lang }: { prof: { d: number; s: number }[]; emp: Any[]; t: FcDict; lang: string }) {
  const curves = emp.slice(0, 3)
  const xs = [...prof.map(p => p.d), ...curves.flatMap((e: Any) => e.curve.map((c: Any) => c.d))]
  const ys = [0, ...prof.map(p => p.s), ...curves.flatMap((e: Any) => e.curve.map((c: Any) => c.s))]
  const W = 640, H = 260, P = 40; const xmax = Math.max(1, ...xs), ymax = Math.max(1, ...ys) * 1.1
  const X = (d: number) => P + (W - 2 * P) * d / xmax, Y = (s: number) => P / 2 + (H - P * 1.5) * s / ymax
  const cls = ['fc-c1', 'fc-c2', 'fc-c3']
  return <figure className="fc-prof"><figcaption>{t.profile}</figcaption>
    <svg viewBox={`0 0 ${W} ${H}`} role="img" aria-label={t.profile}>
      <line x1={P} y1={Y(0)} x2={W - P} y2={Y(0)} className="fc-axis" /><line x1={P} y1={Y(0)} x2={P} y2={H - P} className="fc-axis" />
      <text x={W - P} y={Y(0) - 4} className="fc-tick" textAnchor="end">{n3(xmax, 0)} m</text><text x={P + 4} y={H - P} className="fc-tick">{n3(ymax, 0)} mm</text>
      {curves.map((e: Any, i: number) => <polyline key={e.method} className={'fc-curve ' + cls[i]} points={e.curve.map((c: Any) => `${X(c.d)},${Y(c.s)}`).join(' ')} />)}
      {prof.map((p, i) => <circle key={i} cx={X(p.d)} cy={Y(p.s)} r={4} className="fc-dot" />)}
    </svg>
    <div className="fc-legend">{curves.map((e: Any, i: number) => <span key={e.method} className={cls[i]}>– – {EMP[lang === 'en' ? 'en' : 'vi'][e.method] ?? e.method}</span>)}<span className="fc-dotl">● {t.meas}</span></div>
  </figure>
}

// ---------------------------------------------------------------- công cụ
export function FcTool({ id, office, onUnlock, lang, api, tx }: { id: FcId; office: boolean; onUnlock: () => void; lang: string; api: FcApi; tx: { step3: string; export: string; locked: string; expert: string } }) {
  const t: FcDict = lang === 'en' ? FC.en : FC.vi
  const cmp = (deg: number | null | undefined) => deg == null || !Number.isFinite(deg) ? '—' : t.compass[Math.round((((deg % 360) + 360) % 360) / 45) % 8]
  const spatial = id === 'fc-structure' || id === 'fc-excavation'
  const drvKeys = DRIVERS[id]
  const [cat, setCat] = useState<Mod[]>([])
  const [name, setName] = useState('')
  const [rows, setRows] = useState<string[][]>([])
  const [wide, setWide] = useState<string[][]>([]); const [epochs, setEpochs] = useState<string[]>(['']); const [depth, setDepth] = useState<string[][]>([])
  const [kind, setKind] = useState('SETTLEMENT')
  const [dateMode, setDateMode] = useState<DateMode>('auto')
  const dateCells = useMemo(() => spatial ? epochs : rows.map(r => r[0] ?? ''), [spatial, epochs, rows])
  const det = useMemo(() => resolveOrder(dateMode, dateCells), [dateMode, dateCells])
  const depthOrder = useMemo(() => resolveOrder(dateMode, depth.map(r => r[0] ?? '')).order, [dateMode, depth])
  const [he, setHe] = useState(''); const [dvm, setDvm] = useState(''); const [mark, setMark] = useState('')
  const [algo, setAlgo] = useState(''); const [horizon, setHorizon] = useState('90'); const [vh, setVh] = useState('30'); const [compare, setCompare] = useState(true)
  const [scen, setScen] = useState<Record<string, { kind: string; value: string }>>({})
  const [hd, setHd] = useState('3'); const [harm, setHarm] = useState('2'); const [damH, setDamH] = useState(''); const [baseEl, setBaseEl] = useState(''); const [sensorH, setSensorH] = useState(''); const [len, setLen] = useState('')
  const [maxRmse, setMaxRmse] = useState(''); const [minCov, setMinCov] = useState('')
  const [gradL, setGradL] = useState('')
  const [busy, setBusy] = useState(false); const [err, setErr] = useState<string | null>(null)
  const [res, setRes] = useState<Any>(null); const [spRes, setSpRes] = useState<Any>(null); const [lagRes, setLagRes] = useState<Any>(null); const [gradRes, setGradRes] = useState<Any>(null)
  const [lastBody, setLastBody] = useState<unknown>(null); const [lastSp, setLastSp] = useState<unknown>(null)

  useEffect(() => {
    void (async () => { try { const r = await fetch('/api/v1/tools/fc/catalog', { credentials: 'same-origin', headers: { 'Accept-Language': lang } }); if (r.ok) setCat(await r.json() as Mod[]) } catch { /* bỏ qua */ } })()
  }, [lang])
  const mod = cat.find(m => m.code === MODULE[id])

  const seriesCols: ColSpec[] = useMemo(() => [
    { key: 'd', label: t.date, kind: 'text', aliases: /ngay|date|thoi gian|time/ },
    { key: 'y', label: t.yName[id], kind: 'num' },
    ...drvKeys.map(k => ({ key: k, label: `${t.drv[k]} ${t.opt}`, kind: 'num' as const, optional: true })),
  ], [t, id, drvKeys])
  const markCols: ColSpec[] = id === 'fc-structure'
    ? [{ key: 'c', label: t.mark, kind: 'text' }, { key: 'x', label: t.x, kind: 'num' }, { key: 'y', label: t.y, kind: 'num' }]
    : [{ key: 'c', label: t.mark, kind: 'text' }, { key: 'o', label: t.off, kind: 'num' }]
  const fixedN = markCols.length
  const wideCols: ColSpec[] = useMemo(() => [...markCols, ...epochs.map((d, i) => ({ key: 'e' + i, label: `${kind === 'ELEVATION' ? t.zCol : t.sCol}${d.trim() ? ' ' + d.trim() : epochs.length > 1 ? ` – ${t.epoch} ${i + 1}` : ''}`, kind: 'num' as const }))],
    [epochs, id, t, kind]) // eslint-disable-line react-hooks/exhaustive-deps
  /** Dán / nhập tệp bảng gộp: dòng tiêu đề có ngày → tự đặt các kỳ; bỏ cột STT thừa; trả dữ liệu theo vị trí cột. */
  const wideCells = (cells: string[][]): string[][] | null => {
    if (cells.length === 0) return null
    const isD = (x: string) => !!x && (parseWith(x, 'dmy') ?? parseWith(x, 'ymd') ?? parseWith(x, 'mdy')) != null && !Number.isFinite(toNum(x))
    const hi = cells.slice(0, 3).findIndex(r => r.filter(isD).length >= 1)
    const body = hi >= 0 ? cells.slice(hi + 1) : cells
    const stt = body.length > 1 && body.slice(0, 20).every((r, i, a) => /^\d+$/.test(r[0] ?? '') && (i === 0 || Number(r[0]) === Number(a[i - 1][0]) + 1))
    let off = 0
    if (hi >= 0) {
      const head = cells[hi]; const first = head.findIndex(isD)
      off = Math.max(0, first - fixedN) // cột thừa (STT…) đứng trước các cột cố định
      setEpochs(head.slice(first).map(x => x.trim()).filter((x, k, a) => x !== '' || k < a.length - 1))
    } else {
      if (stt && (body[0]?.length ?? 0) > fixedN + epochs.length) off = 1
      const w = Math.max(...body.map(r => r.length)) - off - fixedN
      if (w > epochs.length) setEpochs(e => [...e, ...Array.from({ length: w - e.length }, () => '')])
    }
    return body.map(r => r.slice(off)).filter(r => r.some(x => (x ?? '').trim() !== ''))
  }
  const depthCols: ColSpec[] = [{ key: 'd', label: t.date, kind: 'text' }, { key: 'D', label: t.drv.D, kind: 'num' }]

  // ---- đọc bảng → chuỗi
  const parsed = useMemo(() => {
    const issues = new Map<string, string>(); const ser: Record<string, Pt[]> = { y: [] }
    drvKeys.forEach(k => { ser[k] = [] })
    rows.forEach((r, i) => {
      if (!r.some(c => (c ?? '').trim())) return
      const tt = isoT(r[0], det.order); if (!tt) { issues.set(`${i}-0`, t.badDate); return }
      const y = toNum(r[1] ?? ''); if (Number.isFinite(y)) ser.y.push({ t: tt, v: y }); else if ((r[1] ?? '').trim()) issues.set(`${i}-1`, t.badNum)
      drvKeys.forEach((k, j) => { const raw = r[2 + j] ?? ''; const v = toNum(raw); if (Number.isFinite(v)) ser[k].push({ t: tt, v }); else if (raw.trim()) issues.set(`${i}-${2 + j}`, t.badNum) })
    })
    return { issues, ser }
  }, [rows, drvKeys, t, det.order])
  const spParsed = useMemo(() => {
    const issues = new Map<string, string>(); const rd: { code: string; t: string; v: number }[] = []
    const today = (() => { const n = new Date(); const p2 = (x: number) => String(x).padStart(2, '0'); return `${n.getFullYear()}-${p2(n.getMonth() + 1)}-${p2(n.getDate())}T00:00:00+07:00` })()
    const et = epochs.map(d => d.trim() ? isoT(d, det.order) : epochs.length === 1 ? today : null)
    const badEpochs = epochs.map((d, j) => d.trim() && !et[j] ? j : -1).filter(j => j >= 0)
    wide.forEach((r, i) => {
      const code = (r[0] ?? '').trim(); if (!code) return
      for (let c = 1; c < fixedN; c++) if ((r[c] ?? '').trim() && !Number.isFinite(toNum(r[c]))) issues.set(`${i}-${c}`, t.badNum)
      et.forEach((tt, j) => {
        const raw = (r[fixedN + j] ?? '').trim(); if (!raw) return
        const v = toNum(raw)
        if (!Number.isFinite(v)) issues.set(`${i}-${fixedN + j}`, t.badNum)
        else if (!tt) issues.set(`${i}-${fixedN + j}`, t.badEp)
        else rd.push({ code, t: tt, v })
      })
    })
    const mk = wide.filter(r => (r[0] ?? '').trim()).map(r => id === 'fc-structure' ? { code: r[0].trim(), x: toNum(r[1] ?? ''), y: toNum(r[2] ?? '') } : { code: r[0].trim(), offset: toNum(r[1] ?? '') })
      .map(m => Object.fromEntries(Object.entries(m).map(([k, v]) => [k, typeof v === 'number' && !Number.isFinite(v) ? null : v])))
    const dp = depth.map(r => ({ t: isoT(r[0], depthOrder), v: toNum(r[1] ?? '') })).filter(p => p.t && Number.isFinite(p.v)) as Pt[]
    const codes = [...new Set(rd.map(x => x.code))]
    return { issues, rd, mk, dp, codes, badEpochs }
  }, [wide, epochs, depth, id, t, det.order, depthOrder, fixedN])

  // ---- chuỗi mục tiêu + điều khiển cho mô hình
  const modelSeries = (): { series: { name: string; points: Pt[] }[]; drivers: Record<string, string> } => {
    if (!spatial) {
      const series = [{ name: 'Y', points: parsed.ser.y }, ...drvKeys.filter(k => k !== 'B' && parsed.ser[k].length > 0).map(k => ({ name: k, points: parsed.ser[k] }))]
      return { series, drivers: Object.fromEntries(series.filter(s => s.name !== 'Y').map(s => [s.name, s.name])) }
    }
    const code = mark || spParsed.codes[0]
    let pts = spParsed.rd.filter(x => x.code === code).sort((a, b) => a.t.localeCompare(b.t)).map(x => ({ t: x.t, v: x.v }))
    if (kind === 'ELEVATION' && pts.length) { const z0 = pts[0].v; pts = pts.map(p => ({ t: p.t, v: 1000 * (z0 - p.v) })) }
    const series = [{ name: 'Y', points: pts }]
    if (id === 'fc-excavation' && spParsed.dp.length) series.push({ name: 'D', points: spParsed.dp })
    return { series, drivers: series.length > 1 ? { D: 'D' } : {} }
  }
  const present = (): string[] => { const s = modelSeries(); return Object.keys(s.drivers) }
  const algos = (mod?.algorithms ?? [])
  const avail = (a: Algo) => a.requires.every(k => present().includes(k))
  useEffect(() => { if (!algo && algos.length) setAlgo(algos[0].code) }, [algos, algo])

  const num = (s: string) => { const v = toNum(s); return Number.isFinite(v) ? v : undefined }
  const body = () => {
    const { series, drivers } = modelSeries()
    const scenario = Object.fromEntries(Object.keys(drivers).map(k => { const s = scen[k] ?? { kind: 'HOLD', value: '' }; return [k, { kind: s.kind, value: num(s.value) }] }))
    const acc = num(maxRmse) != null || num(minCov) != null ? { maxRmseMm: num(maxRmse), minCoverage90: num(minCov) != null ? num(minCov)! / 100 : undefined } : undefined
    return { module: MODULE[id], algorithm: algo, target: 'Y', series, drivers, validationHorizonDays: num(vh) ?? 30, horizonDays: num(horizon) ?? 90, compare,
      hDegree: num(hd) ?? 3, harmonics: num(harm) ?? 2, lengthM: num(len), damHeight: num(damH), baseElevation: num(baseEl), sensorHeight: num(sensorH),
      acceptance: acc, scenario, name: name || undefined, unit: t.yName[id] }
  }
  const run = async () => {
    setBusy(true); setErr(null); setRes(null)
    try { const b = body(); const r = await api.post<Any>('/fc/model', b); setRes(r); setLastBody(b) } catch (e) { setErr(e instanceof Error ? e.message : String(e)) } finally { setBusy(false) }
  }
  const runSpatial = async () => {
    setBusy(true); setErr(null); setSpRes(null)
    try {
      const b = { marks: spParsed.mk, readings: spParsed.rd, kind, he: num(he), deltaVm: num(dvm), name: name || undefined }
      setSpRes(await api.post<Any>('/fc/spatial', b)); setLastSp(b)
    } catch (e) { setErr(e instanceof Error ? e.message : String(e)) } finally { setBusy(false) }
  }
  const runLag = async () => {
    setBusy(true); setErr(null)
    try { setLagRes(await api.post<Any>('/fc/lag', { y: { name: 'Y', points: parsed.ser.y }, x: { name: 'H', points: parsed.ser.H }, maxLagDays: 30 })) } catch (e) { setErr(e instanceof Error ? e.message : String(e)) } finally { setBusy(false) }
  }
  const runGrad = async () => {
    setBusy(true); setErr(null)
    try { setGradRes(await api.post<Any>('/fc/gradient', { a: { name: 'A', points: parsed.ser.y }, b: { name: 'B', points: parsed.ser.B }, l: num(gradL) ?? 0 })) } catch (e) { setErr(e instanceof Error ? e.message : String(e)) } finally { setBusy(false) }
  }
  const exp = async (path: string, fmt: string, b: unknown) => {
    if (fmt !== 'pdf' && !office) { onUnlock(); return }
    setBusy(true); setErr(null)
    try { await api.download(path, fmt, b) } catch (e) { setErr(e instanceof Error ? e.message : String(e)) } finally { setBusy(false) }
  }
  const sample = () => {
    setRes(null); setSpRes(null); setLagRes(null); setGradRes(null)
    if (spatial) { const s = sampleMarks(id); setWide(s.wide); setEpochs(s.epochs); setDepth(s.depth); setKind(id === 'fc-structure' ? 'ELEVATION' : 'SETTLEMENT'); if (id === 'fc-excavation') setHe('15') }
    else { setRows(sampleSeries(id)); if (id === 'fc-dam') { setDamH('60'); setBaseEl('100'); setSensorH('50') } if (id === 'fc-seepage') setGradL('5'); if (id === 'fc-embankment') setLen('5') }
  }
  const clear = () => { setRows([]); setWide([]); setEpochs(['']); setKind('SETTLEMENT'); setDepth([]); setRes(null); setSpRes(null); setLagRes(null); setGradRes(null) }
  const ExportBar = ({ path, b }: { path: string; b: unknown }) => <>
    <span className="grow" /><span className="muted small">{tx.export}</span>
    {['pdf', 'docx', 'xlsx'].map(f => <button key={f} type="button" className={f === 'pdf' ? 'primary small' : 'small'} disabled={busy} onClick={() => void exp(path, f, b)}
      title={f !== 'pdf' && !office ? tx.locked : undefined}>{f !== 'pdf' && !office ? '🔒 ' : '↓ '}{f === 'pdf' ? 'PDF' : f === 'docx' ? 'Word' : 'Excel'}</button>)}
  </>
  const hasData = spatial ? spParsed.rd.length > 0 : parsed.ser.y.length > 0
  const drvNow = present()

  return <div className="fc-tool">
    <div className="tl-panel">
      <div className="tl-ph"><h3>1. {t.series}</h3><span className="grow" /><button type="button" className="small" onClick={sample}>{t.sample}</button><button type="button" className="small" onClick={clear}>{t.clear}</button></div>
      <label className="fc-name">{t.project}<input value={name} onChange={e => setName(e.target.value)} /></label>
      <DatePick mode={dateMode} setMode={m => { setDateMode(m); setRes(null) }} det={det} cells={dateCells} />
      {!spatial && <SheetGrid id={id} lang={lang} cols={seriesCols} rows={rows} setRows={r => { setRows(r); setRes(null) }} issues={parsed.issues} />}
      {spatial && <>
        <h4>{t.reads}</h4>
        <p className="muted small">{t.wideHint}</p>
        <label className="fc-inline">{t.kind}<select value={kind} onChange={e => setKind(e.target.value)}><option value="ELEVATION">{t.elev}</option><option value="SETTLEMENT">{t.settle}</option></select></label>
        <fieldset className="fc-epochs"><legend>{t.epochs}</legend>
          {epochs.map((d, j) => <label key={j} className={spParsed.badEpochs.includes(j) ? 'bad' : ''}>{epochs.length === 1 ? t.epoch1 : `${t.epoch} ${j + 1}`}
            <input value={d} placeholder="dd/mm/yyyy" onChange={e => { const v = e.target.value; setEpochs(x => x.map((y, k) => k === j ? v : y)); setSpRes(null); setRes(null) }} /></label>)}
          <button type="button" className="small" onClick={() => setEpochs(x => [...x, ''])}>{t.addEp}</button>
          <button type="button" className="small" disabled={epochs.length <= 1} onClick={() => { setEpochs(x => x.slice(0, -1)); setWide(w => w.map(r => r.slice(0, fixedN + epochs.length - 1))) }}>{t.delEp}</button>
        </fieldset>
        {epochs.length === 1 && <p className="muted small">{t.oneEpoch}</p>}
        <SheetGrid id={id + '-w'} lang={lang} cols={wideCols} rows={wide} setRows={r => { setWide(r); setSpRes(null); setRes(null) }} issues={spParsed.issues} minRows={10} onCells={wideCells} />
        {id === 'fc-excavation' && <div className="fc-grid2">
          <div className="fc-params"><label>{t.he}<input value={he} onChange={e => setHe(e.target.value)} inputMode="decimal" /></label><label>{t.dvm}<input value={dvm} onChange={e => setDvm(e.target.value)} inputMode="decimal" /></label></div>
          <div><h4>{t.depthTab}</h4><SheetGrid id={id + '-d'} lang={lang} cols={depthCols} rows={depth} setRows={r => { setDepth(r); setRes(null) }} minRows={6} /></div>
        </div>}
        <div className="tl-solve"><button type="button" className="primary" disabled={busy || !hasData} onClick={() => void runSpatial()}>{busy ? t.solving : t.spRun}</button></div>
      </>}
    </div>

    {spRes && <div className="tl-panel">
      <div className="tl-ph"><h3>{t.spatial}</h3><ExportBar path="fc/spatial" b={lastSp} /></div>
      <div className="tl-kpis">
        <Kp k={t.kMarks} v={String(spRes.summary.count)} />
        <Kp k={t.kMax} v={spRes.summary.max ? `${n3(spRes.summary.max.value, 1)} mm` : '—'} sub={spRes.summary.max?.code} cls="warn" />
        <Kp k={t.kMean} v={spRes.summary.mean != null ? `${n3(spRes.summary.mean, 1)} mm` : '—'} />
        {spRes.plane && <Kp k={t.tilt} v={`1/${n3(1 / Math.max(1e-12, Math.abs(spRes.plane.tiltRatio)), 0)}`} sub={`${t.dir}: ${cmp(spRes.plane.directionDeg)} (${n3(spRes.plane.directionDeg, 0)}°)`} />}
        {spRes.differential[0] && <Kp k={t.kDiffMax} v={`1/${n3(1 / Math.max(1e-12, Math.abs(spRes.differential[0].slope)), 0)}`} sub={`${spRes.differential[0].a} – ${spRes.differential[0].b}`} />}
        {spRes.empirical?.[0] && <Kp k={t.kBest} v={EMP[lang === 'en' ? 'en' : 'vi'][spRes.empirical[0].method] ?? spRes.empirical[0].method} sub={`δvm ${n3(spRes.empirical[0].deltaVm, 1)} mm`} />}
      </div>
      <div className="fc-res">
        <section><h4>{t.rows}</h4><div className="scroll-y"><table className="grid small"><thead><tr><th>{t.mark}</th>{id === 'fc-structure' ? <><th className="num">{t.x}</th><th className="num">{t.y}</th></> : <th className="num">{t.off}</th>}
          <th>{t.at}</th><th className="num">{t.settle}</th><th className="num">{t.rate}</th></tr></thead>
          <tbody>{spRes.rows.map((r: Any) => <tr key={r.code}><td className="mono">{r.code}</td>{id === 'fc-structure' ? <><td className="num">{n3(r.x, 2)}</td><td className="num">{n3(r.y, 2)}</td></> : <td className="num">{n3(r.offset, 1)}</td>}
            <td className="mono">{r.at ? dmy(r.at) : '—'}</td><td className="num">{n3(r.value, 1)}</td><td className="num">{n3(r.ratePerDay, 3)}</td></tr>)}</tbody></table></div></section>
        {spRes.differential.length > 0 && <section><h4>{t.diff}</h4><div className="scroll-y"><table className="grid small"><thead><tr><th>{t.a}</th><th>{t.b}</th><th className="num">{t.l}</th><th className="num">{t.dd}</th><th className="num">{t.slope}</th></tr></thead>
          <tbody>{spRes.differential.slice(0, 15).map((d: Any, i: number) => <tr key={i}><td className="mono">{d.a}</td><td className="mono">{d.b}</td><td className="num">{n3(d.l, 2)}</td><td className="num">{n3(d.delta, 1)}</td>
            <td className="num">1/{n3(1 / Math.max(1e-12, Math.abs(d.slope)), 0)}</td></tr>)}</tbody></table></div></section>}
      </div>
      {spRes.plane && <table className="grid small fc-plane"><thead><tr><th colSpan={2}>{t.plane}</th></tr></thead><tbody>
        <tr><td colSpan={2}><b className="mono">s = {n3(spRes.plane.a, 3)} {spRes.plane.b < 0 ? '−' : '+'} {n3(Math.abs(spRes.plane.b), 4)}·x {spRes.plane.c < 0 ? '−' : '+'} {n3(Math.abs(spRes.plane.c), 4)}·y</b>
          <div className="muted small">{t.eqUnits}</div></td></tr>
        <tr><td>{t.alongX}</td><td className="num">{spRes.plane.b >= 0 ? '+' : '−'}{n3(Math.abs(spRes.plane.b), 3)} {t.perM}</td></tr>
        <tr><td>{t.alongY}</td><td className="num">{spRes.plane.c >= 0 ? '+' : '−'}{n3(Math.abs(spRes.plane.c), 3)} {t.perM}</td></tr>
        <tr><td>{t.tilt}</td><td className="num">1/{n3(1 / Math.max(1e-12, Math.abs(spRes.plane.tiltRatio)), 0)} · {n3(spRes.plane.tiltDeg, 4)}°</td></tr>
        <tr><td>{t.dir}</td><td className="num">{cmp(spRes.plane.directionDeg)} · {n3(spRes.plane.directionDeg, 1)}°</td></tr>{spRes.plane.sigma != null && <tr><td>σ (mm)</td><td className="num">{sig(spRes.plane.sigma)}</td></tr>}</tbody></table>}
      {spRes.empirical && <div className="fc-res">
        <section><ProfilePlot prof={spRes.profile} emp={spRes.empirical} t={t} lang={lang} /></section>
        <section><h4>{t.emp}</h4><table className="grid small"><thead><tr><th>{t.method}</th><th className="num">δvm (mm)</th><th className="num">RMSE (mm)</th><th className="num">{t.env}</th></tr></thead>
          <tbody>{spRes.empirical.map((e: Any, i: number) => <tr key={e.method} className={i === 0 ? 'sel' : ''}><td>{EMP[lang === 'en' ? 'en' : 'vi'][e.method] ?? e.method}</td><td className="num">{n3(e.deltaVm, 1)}</td><td className="num">{n3(e.rmse, 2)}</td><td className="num">{n3(e.envelopeMm, 0)}</td></tr>)}</tbody></table>
          <p className="alert warn small">{t.empNote}</p></section>
      </div>}
      <h4>{t.hist}</h4>
      <Suspense fallback={<div className="chart" />}><AnalysisChart tz="Asia/Ho_Chi_Minh" yNames={{ mm: t.settle }} series={spRes.history.slice(0, 6).map((h: Any) => sp(h.code, 'mm', h.points))} /></Suspense>
      <div className="tl-notes"><h4>{t.notes}</h4><ul>{[...spRes.notes, spRes.caution].map((n: string, i: number) => <li key={i}>{n}</li>)}</ul><p className="tl-expert">▲ {tx.expert}</p></div>
    </div>}
    <div className="tl-panel">
      <div className="tl-ph"><h3>2. {t.algo}</h3></div>
      {spatial && <label className="fc-inline">{t.fcMark}<select value={mark || spParsed.codes[0] || ''} onChange={e => { setMark(e.target.value); setRes(null) }}>
        {spParsed.codes.length === 0 && <option value="">{t.pick}</option>}{spParsed.codes.map(c => <option key={c} value={c}>{c}</option>)}</select></label>}
      <div className="fc-algos">{Object.entries(t.fam).map(([f, fl]) => {
        const list = algos.filter(a => a.family === f); if (list.length === 0) return null
        return <fieldset key={f}><legend>{fl}</legend>{list.map(a => <label key={a.code} className={avail(a) ? '' : 'muted'}>
          <input type="radio" name={'algo-' + id} checked={algo === a.code} disabled={!avail(a)} onChange={() => { setAlgo(a.code); setRes(null) }} />{a.name}
          {!avail(a) && <span className="small"> ({t.needs(a.requires.map(k => t.drv[k] ?? k).join(', '))})</span>}</label>)}</fieldset>
      })}</div>
      <div className="fc-params">
        <label>{t.horizon}<input value={horizon} onChange={e => setHorizon(e.target.value)} inputMode="numeric" /></label>
        <label>{t.vh}<input value={vh} onChange={e => setVh(e.target.value)} inputMode="numeric" /></label>
        {(algo.startsWith('HST') || algo === 'HTT') && <><label>{t.hd}<input value={hd} onChange={e => setHd(e.target.value)} inputMode="numeric" /></label><label>{t.harm}<input value={harm} onChange={e => setHarm(e.target.value)} inputMode="numeric" /></label></>}
        {id === 'fc-dam' && (algo === 'PHYSICS_CANTILEVER' || algo === 'HYBRID') && <>
          <label>{t.damH}<input value={damH} onChange={e => setDamH(e.target.value)} inputMode="decimal" /></label><label>{t.baseEl}<input value={baseEl} onChange={e => setBaseEl(e.target.value)} inputMode="decimal" /></label>
          <label>{t.sensorH}<input value={sensorH} onChange={e => setSensorH(e.target.value)} inputMode="decimal" /></label></>}
        {t.len[id] && (algo.startsWith('PHYSICS') || algo === 'HYBRID') && <label>{t.len[id]}<input value={len} onChange={e => setLen(e.target.value)} inputMode="decimal" /></label>}
        <label>{t.maxRmse}<input value={maxRmse} onChange={e => setMaxRmse(e.target.value)} inputMode="decimal" placeholder={t.crit} /></label>
        <label>{t.minCov}<input value={minCov} onChange={e => setMinCov(e.target.value)} inputMode="decimal" /></label>
      </div>
      {drvNow.length > 0 && <div className="fc-scen"><h4>{t.scen}</h4>{drvNow.map(k => {
        const s = scen[k] ?? { kind: 'HOLD', value: '' }
        return <div key={k} className="fc-inline"><b>{t.drv[k] ?? k}</b>
          <select value={s.kind} onChange={e => setScen({ ...scen, [k]: { ...s, kind: e.target.value } })}><option value="HOLD">{t.hold}</option><option value="LINEAR">{t.linear}</option><option value="CLIMATOLOGY">{t.clim}</option></select>
          {s.kind === 'LINEAR' && <input value={s.value} onChange={e => setScen({ ...scen, [k]: { ...s, value: e.target.value } })} placeholder={t.target} inputMode="decimal" />}</div>
      })}</div>}
      <label className="tl-check"><input type="checkbox" checked={compare} onChange={e => setCompare(e.target.checked)} />{t.compare}</label>
      <div className="tl-solve"><button type="button" className="primary" disabled={busy || !hasData || !algo} onClick={() => void run()}>{busy ? t.solving : t.solve}</button>
        {id === 'fc-seepage' && <>
          <button type="button" disabled={busy || !parsed.ser.y.length || !parsed.ser.H.length} onClick={() => void runLag()}>{t.lagRun}</button>
          <label className="fc-inline">{t.gradL}<input value={gradL} onChange={e => setGradL(e.target.value)} inputMode="decimal" /></label>
          <button type="button" disabled={busy || !parsed.ser.B.length} onClick={() => void runGrad()}>{t.gradRun}</button></>}
      </div>
      {!hasData && <p className="muted small">{t.none}</p>}
      {err && <div className="alert err">{err}</div>}
    </div>

    {(lagRes || gradRes) && <div className="tl-panel">
      {lagRes && <><h4>{t.lag}</h4><p>{t.best}: <b>{lagRes.best ? `${lagRes.best.lagDays} ${t.days} (r = ${n3(lagRes.best.r, 3)}, n = ${lagRes.best.n})` : '—'}</b></p>
        <div className="fc-bars">{lagRes.lags.map((l: Any) => <progress key={l.lagDays} max={1} value={Math.abs(l.r ?? 0)} title={`${l.lagDays}: ${n3(l.r, 3)}`} />)}</div><p className="muted small">{lagRes.caution}</p></>}
      {gradRes && <><h4>{t.grad}</h4><p>{t.gradLast}: <b>{n3(gradRes.series.at(-1)?.i, 4)}</b></p>
        <Suspense fallback={<div className="chart" />}><AnalysisChart tz="Asia/Ho_Chi_Minh" series={[sp('i', '', gradRes.series.map((p: Any) => ({ t: p.t, v: p.i })))]} /></Suspense><p className="muted small">{gradRes.caution}</p></>}
    </div>}

    {res && <div className="tl-panel">
      <div className="tl-ph"><h3>{tx.step3} – {res.algorithmName}</h3><ExportBar path="fc/model" b={lastBody} /></div>
      <div className="tl-kpis">
        <Kp k={t.status} v={res.statusLabel} cls={/VALID/.test(res.status) && !/INVALID/.test(res.status) ? 'ok' : /INVALID|FAILED|NOT_APPLICABLE/.test(res.status) ? 'err' : 'warn'} />
        <Kp k={t.origin} v={sig(res.fit.originValue)} sub={dmy(res.fit.origin)} />
        <Kp k={t.n} v={String(res.fit.n)} />
        <Kp k={t.sigmaK} v={sig(res.fit.sigma)} sub={res.fit.r2 != null ? `R² = ${n3(res.fit.r2, 4)}` : undefined} />
        <Kp k={t.rmseK} v={sig(res.validation.rmse)} sub={`${t.base}: ${sig(res.validation.baselineRmse)}`}
          cls={res.validation.rmse != null && res.validation.baselineRmse != null ? (res.validation.rmse < res.validation.baselineRmse ? 'ok' : 'err') : ''} />
        <Kp k={t.cov} v={res.validation.coverage90 != null ? `${n3(res.validation.coverage90 * 100, 1)} %` : '—'} sub={`${t.maxV}: ${n3(res.validation.maxValidatedDays, 0)} ${t.days}`} />
      </div>
      {(res.equation || res.summary?.length > 0) && <section className="fc-concl">
        <h4>{t.conclT}</h4>
        {res.equation && <p className="fc-eq"><span className="muted small">{t.eqT}</span><br /><b className="mono">{res.equation}</b></p>}
        {res.equationDefs?.length > 0 && <ul className="small muted">{res.equationDefs.map((d: string, i: number) => <li key={i}>{d}</li>)}</ul>}
        {res.summary?.length > 0 && <ol className="fc-sum">{res.summary.map((d: string, i: number) => <li key={i}>{d}</li>)}</ol>}
      </section>}
      {res.warnings.map((w: string, i: number) => <div key={i} className="alert warn small">{w}</div>)}
      {res.reasons?.length > 0 && <ul className="fc-notes">{res.reasons.map((w: string, i: number) => <li key={i}>{w}</li>)}</ul>}
      <h4>{t.meas} · {t.fcs}</h4>
      <Suspense fallback={<div className="chart" />}><AnalysisChart tz="Asia/Ho_Chi_Minh" yNames={{ [t.yName[id]]: t.yName[id] }} series={[
        sp(t.meas, '', res.measured), sp(t.fcs, '', res.forecast.map((p: Any) => ({ t: p.t, v: p.value })), true),
        ...(res.forecast.some((p: Any) => p.lower != null) ? [sp(t.band + ' −', '', res.forecast.map((p: Any) => ({ t: p.t, v: p.lower })), true), sp(t.band + ' +', '', res.forecast.map((p: Any) => ({ t: p.t, v: p.upper })), true)] : []),
      ]} /></Suspense>
      <div className="fc-res">
        <section><h4>{t.coef}</h4><table className="grid small"><thead><tr><th>{t.comp}</th><th>{t.term}</th><th className="num">{t.val}</th></tr></thead>
          <tbody>{groupCoef(res.fit.coefficients, t).map((g, gi) => g.items.map((c, i) => <tr key={gi + '-' + i} className={i === 0 && gi > 0 ? 'fc-gsep' : ''}>
            {i === 0 && <td rowSpan={g.items.length} className="fc-grp">{g.label}</td>}<td className="mono">{c.name}</td><td className="num mono">{sig(c.value)}</td></tr>))}</tbody></table></section>
        <section><h4>{t.valid}</h4><table className="grid small"><thead><tr><th className="num">{t.bucket}</th><th className="num">n</th><th className="num">MAE</th><th className="num">RMSE</th><th className="num">{t.base}</th><th className="num">q90</th></tr></thead>
          <tbody>{res.validation.buckets.map((b: Any) => <tr key={b.horizonDays} className={b.rmse > b.baselineRmse ? 'warn' : ''}><td className="num">{n3(b.horizonDays, 0)}</td><td className="num">{b.n}</td>
            <td className="num">{sig(b.mae)}</td><td className="num">{sig(b.rmse)}</td><td className="num">{sig(b.baselineRmse)}</td><td className="num">{sig(b.q90)}</td></tr>)}</tbody></table>
          <p className="muted small">{t.validHint}</p></section>
      </div>
      {res.compare && <><h4>{t.cmp}</h4><div className="scroll-x"><table className="grid small"><thead><tr><th className="num">#</th><th>{t.model}</th><th className="num">RMSE</th><th className="num">MAE</th><th className="num">{t.base}</th><th className="num">{t.ratio}</th><th className="num">{t.cov}</th><th>{t.note}</th></tr></thead>
        <tbody>{rankCompare(res.compare).map((c: Any, i: number) => <tr key={c.algorithm} className={c.algorithm === res.algorithm ? 'sel' : ''}>
          <td className="num">{c.rmse != null ? i + 1 : '—'}</td><td>{c.name}{i === 0 && c.rmse != null && <span className="tag ok fc-best">{t.bestM}</span>}</td>
          <td className="num">{sig(c.rmse)}</td><td className="num">{sig(c.mae)}</td><td className="num">{sig(c.baselineRmse)}</td>
          <td className="num">{c.rmse != null && c.baselineRmse ? n3(c.rmse / c.baselineRmse, 2) : '—'}</td><td className="num">{c.coverage90 != null ? n3(c.coverage90 * 100, 1) + ' %' : '—'}</td><td className="small">{c.error ?? ''}</td></tr>)}</tbody></table></div>
        <p className="muted small">{t.ratioHint}</p></>}
      <details className="fc-det"><summary>{t.fcTab} ({res.forecast.length})</summary><div className="scroll-y">
        <table className="grid small"><thead><tr><th>{t.at}</th><th className="num">{t.fcs}</th><th className="num">{t.lo}</th><th className="num">{t.hi}</th><th>{t.note}</th></tr></thead>
          <tbody>{res.forecast.map((p: Any) => <tr key={p.t} className={p.outOfScope || p.outOfDomain ? 'warn' : ''}><td className="mono">{dmy(p.t)}</td><td className="num">{sig(p.value)}</td><td className="num">{sig(p.lower)}</td><td className="num">{sig(p.upper)}</td>
            <td className="small">{[p.outOfScope ? t.outV : '', p.outOfDomain ? t.outD : ''].filter(Boolean).join('; ')}</td></tr>)}</tbody></table></div></details>
      <div className="tl-notes"><h4>{t.notes}</h4><ul>{[...res.fit.notes, ...res.assumptions.map((a: string) => `${t.assume}: ${a}`), res.caution].map((n: string, i: number) => <li key={i}>{n}</li>)}</ul>
        <p className="tl-expert">▲ {tx.expert}</p></div>
    </div>}
  </div>
}

export const FC_TEXT = FC
