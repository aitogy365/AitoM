import { useEffect, useMemo, useRef, useState } from 'react'
import { SheetGrid } from './SheetGrid'
import { toNum, type ColSpec } from './sheet'

/**
 * Lún bồn chứa theo API 653 Phụ lục B (chủ dự án 28/11/2026: "module về API 653 … mẫu báo cáo theo chuẩn của Leica").
 * Kết quả trình bày như Leica Cyclone 3DR "Differential Settlements": bảng Cao độ · Cao độ mặt nghiêng · Ui · Si, biểu đồ chấm đen (đo) +
 * đường cosin đỏ + đoạn Ui, điểm bỏ khỏi khớp tô vàng; bổ sung Smax, lún mép Be/Bew, lún cục bộ đáy, kế hoạch số điểm đo (12.5.2).
 * Từ điển vi/en riêng (CO_TU_DIEN_RIENG).
 */
const TK = {
  vi: {
    project: 'Tên bồn / công trình', projectPh: 'BỒN T-101 – KHO XĂNG DẦU', sample: 'Số liệu mẫu',
    tank: 'Thông số bồn', d: 'Đường kính D (m)', h: 'Chiều cao thành H (m)', mat: 'Thép thành bồn', y: 'Giới hạn chảy Y (MPa)', e: 'Mô-đun E (MPa)',
    mats: { unknown: 'Không rõ (30 ksi – API 653 4.3.3)', a283c: 'A283 Gr C (30 ksi)', a36: 'A36 (36 ksi)', a516_70: 'A516 Gr 70 (38 ksi)', a573_70: 'A573 Gr 70 (42 ksi)', custom: 'Tự nhập' } as Record<string, string>,
    plan: 'Kế hoạch điểm đo (API 653 12.5.2)', planShell: (n: number, s: string) => `Thành bồn: tối thiểu ${n} điểm, cách ${s} m (≤ 32 ft = 9,75 m)`,
    planBottom: (r: number, p: number, s: string, t: number) => `Đáy bồn: ${r} bán kính × ${p} điểm cách ${s} m (≤ 10 ft) → ${t} điểm`,
    nPts: 'Số điểm thành', start: 'Góc điểm đầu (°)', dir: 'Chiều đánh số', cw: 'Thuận chiều kim đồng hồ', ccw: 'Ngược chiều',
    gen: (n: number) => `↻ Tạo bảng ${n} điểm chia đều`, genHint: 'Điền tên S1…SN và góc chia đều; cao độ đã nhập được giữ nguyên.',
    opt: 'Tùy chọn', worst: 'Cho bỏ tối đa 2 điểm xấu nhất khi R² < 0,9 (như Leica)', unit: 'Đơn vị cao độ',
    tabShell: 'Thành bồn', tabEdge: 'Lún mép (Be/Bew)', tabBulge: 'Lún cục bộ đáy',
    hintShell: 'Cao độ chân thành (hình chiếu điểm trên tấm đáy nhô ra) theo vòng chu vi. Góc trống = chia đều. Có cao độ ban đầu cho mọi điểm → đánh giá theo độ lún.',
    hintEdge: 'Vùng lún mép: R – bề rộng từ thành tới điểm gãy (m), B – độ lún mép (mm). Mối hàn chồng gần song song (±20°) với thành → Bew (Hình B.11), ngược lại Be (Hình B.12). Giới hạn cho phép tra đồ thị rồi nhập.',
    hintBulge: 'Vùng lõm/phồng đáy xa thành: R – bán kính vòng tròn nội tiếp (m), B – độ lõm/phồng (mm). Giới hạn BB = 0,37·R (B in, R ft).',
    pt: 'Điểm', ang: 'Góc (°)', elev: 'Cao độ', elev0: 'Cao độ ban đầu', note: 'Ghi chú', area: 'Vùng', r: 'R (m)', b: 'B (mm)', weld: 'Mối hàn song song (có/không)', allow: 'Cho phép (mm)',
    iNum: 'Không phải số', iPos: 'Phải là số dương', iName: 'Trùng tên điểm', iAng: 'Góc phải trong [0, 360)', iMix: 'Nhập góc cho mọi điểm hoặc để trống tất cả',
    draft: 'Số liệu tự lưu nháp trong trình duyệt này (không gửi lên máy chủ).',
    solve: 'Đánh giá', solving: 'Đang tính…', noData: 'Chưa có số liệu đo lún.', needTank: 'Nhập đường kính D và chiều cao thành H.',
    kVerdict: 'Kết luận', kR2: 'R² đường cosin', kSi: 'Lớn nhất |Si| / Smax', kTilt: 'Nghiêng phẳng', kEdge: 'Lún mép đạt', kBulge: 'Lún đáy đạt',
    verdict: { PASS: 'ĐẠT', FAIL: 'KHÔNG ĐẠT', REVIEW: 'CẦN XEM XÉT' } as Record<string, string>,
    chart: 'Cao độ đo và mặt nghiêng (đường cosin tối ưu) – như Leica Cyclone 3DR', chartSi: 'Lún lệch Si và giới hạn ±Smax',
    legM: 'Đo', legC: 'Mặt nghiêng (cosin)', legU: 'Ui', legX: 'Điểm bỏ khỏi khớp',
    tShell: 'Kết quả lún lệch từng điểm (Differential Settlements)', tilt: 'Mặt nghiêng', ok: 'Đạt', over: 'Vượt', removed: 'bỏ khỏi khớp',
    tEdge: 'Lún mép', tBulge: 'Lún cục bộ đáy xa thành', kind: 'Loại', ratio: 'Tỉ lệ', allow037: 'Cho phép 0,37·R (mm)',
    concl: 'Đánh giá', warn: 'Lưu ý', unitMm: 'mm', unitM: 'm', settle: 'Độ lún (mm)',
    cos: (a0: string, amp: string, dir: string, t: string) => `Lún đều ${a0} · nghiêng biên độ ${amp} mm, điểm thấp ở ${dir}°, độ nghiêng ${t}`,
    tabShape: 'Thẳng đứng & độ tròn', st: 'Trạm', lvl: 'Độ cao h (m)', dist: 'Khoảng cách d (mm)', rref: 'R tham chiếu (m)',
    hintShape: 'Máy toàn đạc đặt sát thành tại mỗi trạm, đọc khoảng cách ngang d tới thành ở các độ cao (20–25 % và 80 % mỗi tầng, thêm mức chất lỏng thiết kế). R tham chiếu: bán kính đo từ tâm ở mức tham chiếu (một dòng mỗi trạm; trống = bán kính danh định).',
    std: 'Tiêu chí thẳng đứng', s653: 'API 653 – bồn đang vận hành (H/100, ≤ 5 in)', s650: 'API 650 – bồn mới/xây lại (H/200)', circ: 'Chu vi tham chiếu (m)',
    stations: (n: number) => `Thẳng đứng/độ tròn: tối thiểu ${n} trạm (ISO 7507-2 Bảng 1, ≤ 32 ft)`, genSt: (n: number) => `↻ Tạo ${n} trạm × 3 độ cao`,
    kPlumb: 'Nghiêng lớn nhất / giới hạn', kRound: 'Lệch bán kính lớn nhất', tShape: 'Độ thẳng đứng và độ tròn theo trạm', lean: 'Nghiêng (mm)', top: 'Đỉnh (m)', bottom: 'Chân (m)',
    plumbOk: 'Thẳng đứng', roundOk: 'Độ tròn', dr: '|ΔR| max (mm)',
    kAxis: 'Nghiêng thân bồn (đỉnh lệch / giới hạn)', kOval: 'Độ ô-van lớn nhất', kDist: 'Méo lớn nhất (đã loại lệch tâm)', tGeom: 'Độ nghiêng thân bồn và độ méo',
    axisTxt: (r: string, d: string, o: string, lim: string) => `Trục thân bồn nghiêng ${r} về hướng ${d}° – đỉnh lệch ${o} mm so với chân (giới hạn ${lim} mm).`,
    ring: 'Vòng', level: 'Cao độ (m)', nSt: 'Số trạm', rFit: 'R khớp (m)', cOff: 'Lệch tâm (mm)', cDir: 'Hướng (°)', oval: 'D_max − D_min (mm)', oAx: 'Trục lớn (°)', dev: 'Méo max (mm)', loc: 'Lồi/lõm (mm)', tol: 'Dung sai (mm)',
    mu: 'μ (mm)', sig: 'Ô-van có ý nghĩa', flag: 'Cần kiểm tra', kFlag: 'Số đọc cần kiểm tra lại', yes: 'có', no: 'không',
    flagHint: 'Phần dư chuẩn hóa > 2,5: có thể là số đọc thô hoặc lồi/lõm cục bộ thật – kiểm tra lại tại hiện trường (phần mềm không tự loại).',
    planT: 'Hình dạng các vòng (méo phóng đại)', planHint: 'Vòng tròn mờ: tròn lý tưởng; đường màu: hình dạng đo được sau khi loại lệch tâm, độ méo phóng đại để dễ thấy.',
  },
  en: {
    project: 'Tank / project name', projectPh: 'TANK T-101 – OIL TERMINAL', sample: 'Sample data',
    tank: 'Tank data', d: 'Diameter D (m)', h: 'Shell height H (m)', mat: 'Shell steel', y: 'Yield strength Y (MPa)', e: 'Modulus E (MPa)',
    mats: { unknown: 'Unknown (30 ksi – API 653 4.3.3)', a283c: 'A283 Gr C (30 ksi)', a36: 'A36 (36 ksi)', a516_70: 'A516 Gr 70 (38 ksi)', a573_70: 'A573 Gr 70 (42 ksi)', custom: 'Custom' } as Record<string, string>,
    plan: 'Survey point plan (API 653 12.5.2)', planShell: (n: number, s: string) => `Shell: at least ${n} points, ${s} m apart (≤ 32 ft = 9.75 m)`,
    planBottom: (r: number, p: number, s: string, t: number) => `Bottom: ${r} radii × ${p} points ${s} m apart (≤ 10 ft) → ${t} points`,
    nPts: 'Shell points', start: 'First point angle (°)', dir: 'Numbering direction', cw: 'Clockwise', ccw: 'Counter-clockwise',
    gen: (n: number) => `↻ Create ${n} equally spaced points`, genHint: 'Fills names S1…SN and equal angles; entered elevations are kept.',
    opt: 'Options', worst: 'Allow removing up to 2 worst points when R² < 0.9 (as Leica)', unit: 'Elevation unit',
    tabShell: 'Shell', tabEdge: 'Edge settlement (Be/Bew)', tabBulge: 'Localized bottom',
    hintShell: 'Shell base elevations (bottom plate projection) around the circumference. Empty angle = equal spacing. Initial elevations for all points → evaluate settlement.',
    hintEdge: 'Edge settlement areas: R – width from shell to breakover point (m), B – edge settlement (mm). Lap weld essentially parallel (±20°) to the shell → Bew (Figure B.11), otherwise Be (Figure B.12). Read the allowable from the figure and enter it.',
    hintBulge: 'Bottom depressions/bulges remote from the shell: R – inscribed circle radius (m), B – depth/height (mm). Limit BB = 0.37·R (B in, R ft).',
    pt: 'Point', ang: 'Angle (°)', elev: 'Elevation', elev0: 'Initial elevation', note: 'Note', area: 'Area', r: 'R (m)', b: 'B (mm)', weld: 'Parallel lap weld (yes/no)', allow: 'Allowable (mm)',
    iNum: 'Not a number', iPos: 'Must be positive', iName: 'Duplicate point name', iAng: 'Angle must be in [0, 360)', iMix: 'Enter angles for all points or leave all empty',
    draft: 'Data is saved as a draft in this browser only (never sent to the server).',
    solve: 'Evaluate', solving: 'Computing…', noData: 'No settlement data entered.', needTank: 'Enter diameter D and shell height H.',
    kVerdict: 'Conclusion', kR2: 'Cosine R²', kSi: 'Largest |Si| / Smax', kTilt: 'Planar tilt', kEdge: 'Edge settlement OK', kBulge: 'Bottom settlement OK',
    verdict: { PASS: 'ACCEPTABLE', FAIL: 'NOT ACCEPTABLE', REVIEW: 'FURTHER REVIEW' } as Record<string, string>,
    chart: 'Measured values and tilt plane (optimum cosine curve) – as Leica Cyclone 3DR', chartSi: 'Out-of-plane settlement Si and ±Smax limits',
    legM: 'Measured', legC: 'Tilt plane (cosine)', legU: 'Ui', legX: 'Removed from fit',
    tShell: 'Differential settlement per point', tilt: 'Tilt plane', ok: 'OK', over: 'Exceeds', removed: 'removed from fit',
    tEdge: 'Edge settlement', tBulge: 'Localized bottom settlement remote from the shell', kind: 'Type', ratio: 'Ratio', allow037: 'Allowable 0.37·R (mm)',
    concl: 'Evaluation', warn: 'Notes', unitMm: 'mm', unitM: 'm', settle: 'Settlement (mm)',
    cos: (a0: string, amp: string, dir: string, t: string) => `Uniform ${a0} · tilt amplitude ${amp} mm, lowest at ${dir}°, tilt ${t}`,
    tabShape: 'Plumbness & roundness', st: 'Station', lvl: 'Level h (m)', dist: 'Distance d (mm)', rref: 'Reference R (m)',
    hintShape: 'Total station set close to the shell at each station; read the horizontal distance d to the shell at several levels (20–25 % and 80 % of each course, plus the design liquid level). Reference R: radius measured from the centre at the reference level (one row per station; empty = nominal radius).',
    std: 'Plumbness criterion', s653: 'API 653 – in-service tank (H/100, ≤ 5 in)', s650: 'API 650 – new/reconstructed (H/200)', circ: 'Reference circumference (m)',
    stations: (n: number) => `Plumbness/roundness: at least ${n} stations (ISO 7507-2 Table 1, ≤ 32 ft)`, genSt: (n: number) => `↻ Create ${n} stations × 3 levels`,
    kPlumb: 'Largest lean / limit', kRound: 'Largest radius deviation', tShape: 'Plumbness and roundness per station', lean: 'Lean (mm)', top: 'Top (m)', bottom: 'Bottom (m)',
    plumbOk: 'Plumbness', roundOk: 'Roundness', dr: '|ΔR| max (mm)',
    kAxis: 'Shell tilt (top offset / limit)', kOval: 'Largest ovality', kDist: 'Largest distortion (offset removed)', tGeom: 'Shell tilt and distortion',
    axisTxt: (r: string, d: string, o: string, lim: string) => `The shell axis tilts ${r} towards ${d}° – top offset ${o} mm from the bottom (limit ${lim} mm).`,
    ring: 'Ring', level: 'Level (m)', nSt: 'Stations', rFit: 'Fitted R (m)', cOff: 'Centre offset (mm)', cDir: 'Direction (°)', oval: 'D_max − D_min (mm)', oAx: 'Major axis (°)', dev: 'Max distortion (mm)', loc: 'Bulge/dent (mm)', tol: 'Tolerance (mm)',
    mu: 'μ (mm)', sig: 'Ovality significant', flag: 'Re-check', kFlag: 'Readings to re-check', yes: 'yes', no: 'no',
    flagHint: 'Standardized residual > 2.5: a blunder or a real local bulge/dent – re-check in the field (not removed automatically).',
    planT: 'Ring shapes (distortion exaggerated)', planHint: 'Faint circle: ideal round; coloured lines: measured shape after removing the centre offset, distortion exaggerated for visibility.',
  },
}
type TkDict = typeof TK.vi
const FT = 0.3048
const MATS: Record<string, number> = { unknown: 206.8, a283c: 206.8, a36: 248.2, a516_70: 262.0, a573_70: 289.6 }

/** Số điểm đo tối thiểu – giống máy chủ (Tank653.Plan). */
export function tankPlan(d: number) {
  const maxSp = 32 * FT
  const n = Math.max(8, Math.ceil(d / FT / 10 - 1e-9), Math.ceil(Math.PI * d / maxSp - 1e-9))
  let radii = Math.max(8, Math.ceil(Math.PI * d / maxSp - 1e-9)); if (radii % 2) radii++
  const per = Math.max(1, Math.ceil(d / 2 / (10 * FT) - 1e-9))
  return { n, spacing: Math.PI * d / n, radii, per, radial: d / 2 / per, bottom: radii * per + 1 }
}
/** Số trạm đo thẳng đứng/độ tròn tối thiểu (ISO 7507-2 Bảng 1, khoảng cách ≤ 32 ft) – giống máy chủ. */
export function minStations(d: number) {
  const t: [number, number][] = [[15, 8], [30, 12], [50, 16], [70, 20], [85, 24], [100, 30], [120, 36]]
  const n = t.find(x => d <= x[0] + 1e-9)?.[1] ?? 36
  return Math.max(n, Math.ceil(Math.PI * d / (32 * FT) - 1e-9))
}
const yes = (s: string) => /^(c|co|có|y|yes|x|1|true|ss|song song|parallel|\/\/)$/i.test(s.trim())

export interface TkApi { post: (path: string, body: unknown) => Promise<unknown>; download: (tool: string, fmt: string, body: unknown) => Promise<void> }
export interface TkCommon { step3: string; export: string; locked: string; expert: string; rows: (n: number) => string }

export function Tank653Tool({ office, onUnlock, lang, api, tx }: { office: boolean; onUnlock: () => void; lang: string; api: TkApi; tx: TkCommon }) {
  const L: TkDict = lang === 'en' ? TK.en : TK.vi
  const DRAFT = 'aito.tools.tank-653.draft'
  type Draft = { shell: string[][]; edge: string[][]; bulge: string[][]; shape?: string[][]; d: string; h: string; mat: string; y: string }
  const d0 = useMemo(() => { try { return JSON.parse(localStorage.getItem(DRAFT) ?? 'null') as Draft | null } catch { return null } }, [])
  const [shell, setShell] = useState<string[][]>(d0?.shell ?? []); const [edge, setEdge] = useState<string[][]>(d0?.edge ?? []); const [bulge, setBulge] = useState<string[][]>(d0?.bulge ?? [])
  const [shape, setShape] = useState<string[][]>(d0?.shape ?? []); const [std650, setStd650] = useState(false); const [circ, setCirc] = useState('')
  const [d, setD] = useState(d0?.d ?? ''); const [h, setH] = useState(d0?.h ?? ''); const [mat, setMat] = useState(d0?.mat ?? 'unknown'); const [y, setY] = useState(d0?.y ?? '206.8')
  const [e, setE] = useState('199948'); const [unit, setUnit] = useState<'m' | 'mm'>('m'); const [worst, setWorst] = useState(true)
  const [nPts, setNPts] = useState(''); const [start, setStart] = useState('0'); const [cw, setCw] = useState(true)
  const [name, setName] = useState(''); const [tab, setTab] = useState<'shell' | 'edge' | 'bulge' | 'shape'>('shell')
  const [busy, setBusy] = useState(false); const [err, setErr] = useState<string | null>(null); const [res, setRes] = useState<any>(null) // eslint-disable-line @typescript-eslint/no-explicit-any
  useEffect(() => {
    const t = window.setTimeout(() => { try { localStorage.setItem(DRAFT, JSON.stringify({ shell, edge, bulge, shape, d, h, mat, y })) } catch { /* trình duyệt chặn lưu */ } }, 400)
    return () => window.clearTimeout(t)
  }, [shell, edge, bulge, shape, d, h, mat, y])

  const D = toNum(d), H = toNum(h)
  const plan = D > 0 ? tankPlan(D) : null
  const nGen = Math.max(4, Math.round(toNum(nPts)) || plan?.n || 8)
  const pickMat = (k: string) => { setMat(k); if (MATS[k]) setY(String(MATS[k])); setRes(null) }
  /** Tạo bảng N điểm chia đều – giữ cao độ đã nhập theo thứ tự dòng. */
  const generate = () => {
    const a0 = toNum(start) || 0
    setShell(Array.from({ length: nGen }, (_, i) => {
      const old = shell[i] ?? []
      const a = ((a0 + (cw ? 1 : -1) * 360 * i / nGen) % 360 + 360) % 360
      return [`S${i + 1}`, String(Math.round(a * 1000) / 1000), old[2] ?? '', old[3] ?? '', old[4] ?? '']
    }))
    setTab('shell'); setRes(null)
  }
  const nSt = D > 0 ? minStations(D) : 8
  const genStations = () => {
    const lv = H > 0 ? [0.3, H / 2, H - 0.3] : [0.3, 5, 10]
    setShape(Array.from({ length: nSt }, (_, i) => lv.map((l, j) => [`T${i + 1}`, String(Math.round(360 * i / nSt * 100) / 100), l.toFixed(2), '', j === 0 && D > 0 ? (D / 2).toFixed(3) : ''])).flat())
    setTab('shape'); setRes(null)
  }
  const sample = () => {
    const noise = [0.4, -0.3, 0.8, -0.5, 0.2, 1.1, -1.6, 1.4, 0, -1.2, 1.9, 0.3, -0.7, -0.6]
    setShell(Array.from({ length: 14 }, (_, i) => {
      const a = i * 360 / 14
      const s = -0.025 - 0.018 * Math.cos((a - 200) * Math.PI / 180) + noise[i] / 1000 - (i === 8 ? 0.022 : 0)
      return [`S${i + 1}`, a.toFixed(2), (12 + s).toFixed(4), '12.0000', '']
    }))
    setEdge([['E1 (S9)', '205.7', '1.5', '38', 'có', '70'], ['E2 (S3)', '51.4', '1.2', '22', 'không', '']])
    setBulge([['D1', '1.2', '25'], ['D2', '0.8', '31']])
    const lvs = [0.5, 5, 10, 14.3]
    setShape(Array.from({ length: 16 }, (_, k) => {
      const a = k * 22.5, lean = 35 * Math.cos((a - 120) * Math.PI / 180) + (k === 6 ? 25 : 0), r0 = 18.29 + (k === 11 ? 0.012 : 0.004 * Math.sin(2 * a * Math.PI / 180))
      return lvs.map((l, j) => [`T${k + 1}`, String(a), String(l), (600 + lean * (l - 0.5) / 13.8).toFixed(1), j === 0 ? r0.toFixed(4) : ''])
    }).flat())
    setD('36.58'); setH('14.63'); setMat('unknown'); setY('206.8'); setUnit('m'); setName(lang === 'en' ? 'TANK T-101 – OIL TERMINAL (SAMPLE)' : 'BỒN T-101 – KHO XĂNG DẦU (MẪU)'); setRes(null); setErr(null)
  }

  const parsed = useMemo(() => {
    const filled = (r: string[]) => r.some(v => (v ?? '').trim() !== '')
    const is = new Map<string, string>(), ie = new Map<string, string>(), ib = new Map<string, string>()
    const num = (raw: string | undefined, key: string, m: Map<string, string>, pos = false, opt = false) => {
      const s = (raw ?? '').trim(); if (!s) { if (!opt) m.set(key, L.iNum); return null }
      const v = toNum(s); if (!Number.isFinite(v)) { m.set(key, L.iNum); return null }
      if (pos && !(v > 0)) { m.set(key, L.iPos); return null } return v
    }
    const seen = new Set<string>()
    const pts = shell.map((r, i) => ({ i, r })).filter(x => filled(x.r)).map(({ i, r }) => {
      const p = (r[0] ?? '').trim() || String(i + 1)
      if (seen.has(p)) is.set(`${i}-0`, L.iName); seen.add(p)
      const a = num(r[1], `${i}-1`, is, false, true)
      if (a != null && !(a >= 0 && a < 360)) is.set(`${i}-1`, L.iAng)
      const el = num(r[2], `${i}-2`, is); const e0 = num(r[3], `${i}-3`, is, false, true)
      return { i, p, a, el, e0 }
    })
    const withA = pts.filter(x => x.a != null).length
    if (withA > 0 && withA < pts.length) pts.filter(x => x.a == null).forEach(x => is.set(`${x.i}-1`, L.iMix))
    const edges = edge.map((r, i) => ({ i, r })).filter(x => filled(x.r)).map(({ i, r }) => ({
      area: (r[0] ?? '').trim() || `E${i + 1}`, a: num(r[1], `${i}-1`, ie, false, true), rm: num(r[2], `${i}-2`, ie, true), bmm: num(r[3], `${i}-3`, ie),
      par: yes(r[4] ?? ''), allow: num(r[5], `${i}-5`, ie, true, true) }))
    const bulges = bulge.map((r, i) => ({ i, r })).filter(x => filled(x.r)).map(({ i, r }) => ({
      area: (r[0] ?? '').trim() || `B${i + 1}`, rm: num(r[1], `${i}-1`, ib, true), bmm: num(r[2], `${i}-2`, ib) }))
    const ih = new Map<string, string>()
    const shp = shape.map((r, i) => ({ i, r })).filter(x => filled(x.r)).map(({ i, r }) => ({
      st: (r[0] ?? '').trim(), a: num(r[1], `${i}-1`, ih, false, true), lv: num(r[2], `${i}-2`, ih), dist: num(r[3], `${i}-3`, ih), rref: num(r[4], `${i}-4`, ih, true, true) }))
    shape.forEach((r, i) => { if (filled(r) && !(r[0] ?? '').trim()) ih.set(`${i}-0`, L.iNum) })
    return { is, ie, ib, ih, pts, edges, bulges, shp, errors: is.size + ie.size + ib.size + ih.size }
  }, [shell, edge, bulge, shape, L])

  const shellCols: ColSpec[] = [
    { key: 'p', label: L.pt, kind: 'text', aliases: /diem|point|^name|^ma |^stt/ }, { key: 'a', label: L.ang, kind: 'num', optional: true, aliases: /goc|angle|azim|huong/ },
    { key: 'z', label: `${L.elev} (${unit})`, kind: 'num', aliases: /cao do( do)?$|elev|^z$|^h$|altitude|do cao/ },
    { key: 'z0', label: `${L.elev0} (${unit})`, kind: 'num', optional: true, aliases: /ban dau|initial|lan dau|goc|^z0|^h0/ }, { key: 'n', label: L.note, kind: 'text', aliases: /ghi chu|note/ }]
  const edgeCols: ColSpec[] = [
    { key: 'v', label: L.area, kind: 'text', aliases: /vung|area|vi tri/ }, { key: 'a', label: L.ang, kind: 'num', optional: true, aliases: /goc|angle/ },
    { key: 'r', label: L.r, kind: 'num', aliases: /^r\b|ban kinh|be rong|width/ }, { key: 'b', label: L.b, kind: 'num', aliases: /^b\b|do lun|settle/ },
    { key: 'w', label: L.weld, kind: 'text', aliases: /moi han|weld|song song|parallel/ }, { key: 'l', label: L.allow, kind: 'num', optional: true, aliases: /cho phep|allow|gioi han|limit/ }]
  const shapeCols: ColSpec[] = [
    { key: 's', label: L.st, kind: 'text', aliases: /tram|station|vi tri/ }, { key: 'a', label: L.ang, kind: 'num', optional: true, aliases: /goc|angle/ },
    { key: 'h', label: L.lvl, kind: 'num', aliases: /do cao|level|^h\b|height/ }, { key: 'd', label: L.dist, kind: 'num', aliases: /khoang cach|dist|^d\b|offset|reading|so doc/ },
    { key: 'r', label: L.rref, kind: 'num', optional: true, aliases: /tham chieu|ban kinh|radius|^r\b/ }]
  const bulgeCols: ColSpec[] = [
    { key: 'v', label: L.area, kind: 'text', aliases: /vung|area|vi tri/ }, { key: 'r', label: L.r, kind: 'num', aliases: /^r\b|ban kinh|radius/ },
    { key: 'b', label: L.b, kind: 'num', aliases: /^b\b|do lom|do phong|bulge|depress/ }]

  const body = () => ({
    name, diameterM: D, heightM: H, yieldMPa: toNum(y), eMPa: toNum(e) || 199948, removeWorst: worst, elevUnit: unit, startAngleDeg: toNum(start) || 0, clockwise: cw,
    points: parsed.pts.filter(p => p.el != null).map(p => ({ point: p.p, angleDeg: p.a, elevM: p.el as number, initialM: p.e0 })),
    edges: parsed.edges.filter(x => x.rm != null && x.bmm != null).map(x => ({ area: x.area, angleDeg: x.a, rm: x.rm, bMm: x.bmm, parallelWeld: x.par, allowMm: x.allow })),
    bulges: parsed.bulges.filter(x => x.rm != null && x.bmm != null).map(x => ({ area: x.area, rm: x.rm, bMm: x.bmm })),
    shape: parsed.shp.filter(x => x.st && x.lv != null && x.dist != null).map(x => ({ station: x.st, angleDeg: x.a, levelM: x.lv, distMm: x.dist, refRadiusM: x.rref })),
    newConstruction: std650, refCircumferenceM: toNum(circ) > 0 ? toNum(circ) : null,
  })
  const nData = parsed.pts.length + parsed.edges.length + parsed.bulges.length + parsed.shp.length
  const solve = async () => {
    if (!(D > 0) || !(H > 0)) { setErr(L.needTank); return }
    if (nData === 0) { setErr(L.noData); return }
    setBusy(true); setErr(null)
    try { setRes(await api.post('/tank-653', body())) } catch (x) { setRes(null); setErr(x instanceof Error ? x.message : String(x)) } finally { setBusy(false) }
  }
  const exp = async (fmt: string) => {
    if (fmt !== 'pdf' && !office) { onUnlock(); return }
    setBusy(true); setErr(null)
    try { await api.download('tank-653', fmt, body()) } catch (x) { setErr(x instanceof Error ? x.message : String(x)) } finally { setBusy(false) }
  }
  const first = useRef(true)
  useEffect(() => { if (first.current) { first.current = false; return } if (res != null) void solve() }, [lang]) // eslint-disable-line react-hooks/exhaustive-deps

  /* eslint-disable @typescript-eslint/no-explicit-any -- kết quả máy chủ hiển thị trực tiếp */
  const f1 = (v: number) => v.toFixed(1)
  const mmRes = res?.bySettlement
  const V = (m: number) => mmRes ? (m * 1000).toFixed(1) : m.toFixed(4)
  return <div className="tl-tool">
    <div className="tl-panel ln-panel">
      <div className="ln-top">
        <label className="ln-name">{L.project}<input value={name} onChange={x => setName(x.target.value)} placeholder={L.projectPh} maxLength={120} /></label>
        <span className="grow" /><button type="button" onClick={sample}>{L.sample}</button>
      </div>
      <div className="ln-body">
        <aside className="ln-side tk-side">
          <fieldset><legend>{L.tank}</legend>
            <label className="ln-inline">{L.d}<input className="num" value={d} onChange={x => { setD(x.target.value); setRes(null) }} inputMode="decimal" /></label>
            <label className="ln-inline">{L.h}<input className="num" value={h} onChange={x => { setH(x.target.value); setRes(null) }} inputMode="decimal" /></label>
            <label>{L.mat}<select value={mat} onChange={x => pickMat(x.target.value)}>{Object.keys(L.mats).map(m => <option key={m} value={m}>{L.mats[m]}</option>)}</select></label>
            <label className="ln-inline">{L.y}<input className="num" value={y} onChange={x => { setY(x.target.value); setMat('custom'); setRes(null) }} inputMode="decimal" /></label>
            <label className="ln-inline">{L.e}<input className="num" value={e} onChange={x => { setE(x.target.value); setRes(null) }} inputMode="decimal" /></label>
          </fieldset>
          <fieldset className="tk-plan"><legend>{L.plan}</legend>
            {plan ? <><small>{L.planShell(plan.n, plan.spacing.toFixed(2))}</small><small>{L.planBottom(plan.radii, plan.per, plan.radial.toFixed(2), plan.bottom)}</small></> : <small className="muted">{L.needTank}</small>}
            <label className="ln-inline">{L.nPts}<input className="num" value={nPts} placeholder={String(plan?.n ?? 8)} onChange={x => setNPts(x.target.value)} inputMode="numeric" /></label>
            <label className="ln-inline">{L.start}<input className="num" value={start} onChange={x => setStart(x.target.value)} inputMode="decimal" /></label>
            <label className="ln-radio"><input type="radio" checked={cw} onChange={() => setCw(true)} />{L.cw}</label>
            <label className="ln-radio"><input type="radio" checked={!cw} onChange={() => setCw(false)} />{L.ccw}</label>
            <button type="button" className="small" onClick={generate}>{L.gen(nGen)}</button>
            <small className="muted">{L.genHint}</small>
          </fieldset>
          <fieldset><legend>{L.tabShape}</legend>
            <small>{L.stations(nSt)}</small>
            <label className="ln-radio"><input type="radio" checked={!std650} onChange={() => { setStd650(false); setRes(null) }} />{L.s653}</label>
            <label className="ln-radio"><input type="radio" checked={std650} onChange={() => { setStd650(true); setRes(null) }} />{L.s650}</label>
            <label className="ln-inline">{L.circ}<input className="num" value={circ} onChange={x => { setCirc(x.target.value); setRes(null) }} inputMode="decimal" /></label>
            <button type="button" className="small" onClick={genStations}>{L.genSt(nSt)}</button>
          </fieldset>
          <fieldset><legend>{L.opt}</legend>
            <div className="ln-row"><span>{L.unit}</span><select value={unit} onChange={x => { setUnit(x.target.value as 'm' | 'mm'); setRes(null) }} aria-label={L.unit}><option value="m">m</option><option value="mm">mm</option></select></div>
            <label className="check"><input type="checkbox" checked={worst} onChange={x => { setWorst(x.target.checked); setRes(null) }} />{L.worst}</label>
          </fieldset>
        </aside>
        <section className="ln-main">
          <div className="ln-tabs" role="tablist">{([['shell', '◯ ' + L.tabShell, parsed.pts.length, parsed.is.size], ['edge', '◜ ' + L.tabEdge, parsed.edges.length, parsed.ie.size],
            ['bulge', '◡ ' + L.tabBulge, parsed.bulges.length, parsed.ib.size], ['shape', '⟂ ' + L.tabShape, parsed.shp.length, parsed.ih.size]] as const).map(([t, label, cnt, bad]) =>
            <button key={t} type="button" role="tab" aria-selected={tab === t} className={tab === t ? 'on' : ''} onClick={() => setTab(t)}>{label}
              {cnt > 0 && <span className="ln-count">{cnt}</span>}{bad > 0 && <span className="ln-bad">!</span>}</button>)}</div>
          <p className="muted small">{tab === 'shell' ? L.hintShell : tab === 'edge' ? L.hintEdge : tab === 'bulge' ? L.hintBulge : L.hintShape}</p>
          {tab === 'shell' && <SheetGrid id="tks" lang={lang} cols={shellCols} rows={shell} setRows={r => { setShell(r); setRes(null) }} issues={parsed.is} minRows={16}
            example={[['S1', '0', '12.0012', '12.0000', ''], ['S2', '25.71', '11.9987', '12.0000', '']]} sheetHint={/thanh|shell|diem/} />}
          {tab === 'edge' && <SheetGrid id="tke" lang={lang} cols={edgeCols} rows={edge} setRows={r => { setEdge(r); setRes(null) }} issues={parsed.ie} minRows={6}
            example={[['E1', '205.7', '1.5', '38', 'có', '70']]} sheetHint={/mep|edge/} />}
          {tab === 'bulge' && <SheetGrid id="tkb" lang={lang} cols={bulgeCols} rows={bulge} setRows={r => { setBulge(r); setRes(null) }} issues={parsed.ib} minRows={6}
            example={[['D1', '1.2', '25']]} sheetHint={/day|bottom|bulge/} />}
          {tab === 'shape' && <SheetGrid id="tkp" lang={lang} cols={shapeCols} rows={shape} setRows={r => { setShape(r); setRes(null) }} issues={parsed.ih} minRows={12}
            example={[['T1', '0', '0.3', '600.0', '18.290'], ['T1', '0', '14.3', '612.5', '']]} sheetHint={/thang dung|tron|plumb|round/} />}
          <p className="muted small">💾 {L.draft}</p>
          <div className="tl-solve"><span className="muted small">{tx.rows(nData)}</span><button type="button" className="primary" disabled={busy || nData === 0} onClick={() => void solve()}>{busy ? L.solving : L.solve}</button></div>
          {err && <div className="alert err">{err}</div>}
        </section>
      </div>
    </div>
    {res && <div className="tl-panel">
      <div className="tl-ph"><h3>{tx.step3}</h3><span className="grow" /><span className="muted small">{tx.export}</span>
        {['pdf', 'docx', 'xlsx'].map(f => <button key={f} type="button" className={f === 'pdf' ? 'primary small' : 'small'} disabled={busy} onClick={() => void exp(f)}
          title={f !== 'pdf' && !office ? tx.locked : undefined}>{f !== 'pdf' && !office ? '🔒 ' : '↓ '}{f === 'pdf' ? 'PDF' : f === 'docx' ? 'Word' : 'Excel'}</button>)}</div>
      <div className="tl-kpis">{([
        [L.kVerdict, L.verdict[res.verdict] ?? res.verdict, res.verdict === 'PASS' ? 'ok' : res.verdict === 'FAIL' ? 'err' : 'warn'],
        ...(res.cosine ? [[L.kR2, res.cosine.removed.length ? `${res.cosine.r2All.toFixed(3)} → ${res.cosine.r2.toFixed(3)}` : res.cosine.r2.toFixed(3), res.cosine.valid ? 'ok' : 'warn']] : []),
        ...(res.points.length ? [[L.kSi, `${f1(res.maxAbsSiMm)} / ${f1(Math.min(...res.points.map((p: any) => p.smaxMm)))} mm`, res.shellOver ? 'err' : 'ok']] : []),
        ...(res.cosine ? [[L.kTilt, `${(res.cosine.ampM * 1000).toFixed(1)} mm · ${res.cosine.tilt > 0 ? '1/' + Math.round(1 / res.cosine.tilt).toLocaleString() : '0'} · ${res.cosine.lowDirDeg.toFixed(0)}°`, '']] : []),
        ...(res.edges.length ? [[L.kEdge, `${res.edges.filter((x: any) => x.code === 'OK' || x.code === 'INSPECT').length} / ${res.edges.length}`, res.edges.some((x: any) => x.code === 'OVER') ? 'err' : res.edges.some((x: any) => x.code !== 'OK') ? 'warn' : 'ok']] : []),
        ...(res.shape ? [[L.kPlumb, `${f1(res.shape.maxPlumbMm)} / ${f1(res.shape.plumbLimitMm)} mm`, res.shape.plumbOver ? 'err' : 'ok'],
          [L.kRound, `${f1(res.shape.maxRoundMm)} mm (±${res.shape.tolMm} / ±${3 * res.shape.tolMm})`, res.shape.roundOver ? 'err' : 'ok']] : []),
        ...(res.geometry?.axis ? [[L.kAxis, `${f1(res.geometry.axis.topOffsetMm)} / ${f1(res.geometry.axis.limitMm)} mm · 1/${Math.round(1 / Math.max(res.geometry.axis.ratio, 1e-12)).toLocaleString()}`, res.geometry.axis.ok ? 'ok' : 'err']] : []),
        ...(res.geometry?.maxOvalMm != null ? [[L.kOval, `${f1(res.geometry.maxOvalMm)} mm`, '']] : []),
        ...(res.geometry?.rings?.length ? [[L.kFlag, String(res.geometry.flagged), res.geometry.flagged ? 'warn' : 'ok']] : []),
        ...(res.geometry?.rings?.length ? [[L.kDist, `${f1(res.geometry.maxDevMm)} mm`, res.geometry.ringOver ? 'err' : 'ok']] : []),
        ...(res.bulges.length ? [[L.kBulge, `${res.bulges.filter((x: any) => x.ok).length} / ${res.bulges.length}`, res.bulges.every((x: any) => x.ok) ? 'ok' : 'err']] : []),
      ] as [string, string, string][]).map(([kk, v, c]) => <div key={kk} className={'tl-kpi ' + c}><span>{kk}</span><b>{v}</b></div>)}</div>
      {res.cosine && <>
        <p className="small">{L.cos(mmRes ? `${(res.cosine.a0M * 1000).toFixed(1)} mm` : `${res.cosine.a0M.toFixed(4)} m`, (res.cosine.ampM * 1000).toFixed(1), res.cosine.lowDirDeg.toFixed(1),
          res.cosine.tilt > 0 ? '1/' + Math.round(1 / res.cosine.tilt).toLocaleString() : '0')}</p>
        <h4>{L.chart}</h4>
        <TankChart pts={res.points.map((p: any) => ({ a: p.angleDeg, v: mmRes ? p.valueM * 1000 : p.valueM, t: mmRes ? p.tiltM * 1000 : p.tiltM, x: p.removed, n: p.point }))}
          curve={(a: number) => { const c = res.cosine; const v = c.a0M + c.bM * Math.cos(a * Math.PI / 180) + c.cM * Math.sin(a * Math.PI / 180); return mmRes ? v * 1000 : v }}
          unit={mmRes ? 'mm' : 'm'} L={L} />
        <h4>{L.chartSi}</h4>
        <SiChart pts={res.points.map((p: any) => ({ a: p.angleDeg, si: p.siMm, smax: p.smaxMm, ok: p.ok }))} />
        <h4>{L.tShell}</h4>
        <div className="scroll"><table className="grid small"><thead><tr><th>#</th><th>{L.pt}</th><th className="num">{L.ang}</th><th className="num">{mmRes ? L.settle : `${L.elev} (m)`}</th><th className="num">{L.tilt}</th>
          <th className="num">Ui (mm)</th><th className="num">Si (mm)</th><th className="num">L (m)</th><th className="num">Smax (mm)</th><th /></tr></thead>
          <tbody>{res.points.map((p: any) => <tr key={p.point} className={p.removed ? 'tk-removed' : ''}><td>{p.index}</td><td className="mono">{p.point}{p.removed ? ' *' : ''}</td>
            <td className="num mono">{p.angleDeg.toFixed(1)}</td><td className="num mono">{V(p.valueM)}</td><td className="num mono">{V(p.tiltM)}</td><td className="num mono">{f1(p.uiMm)}</td>
            <td className={'num mono' + (p.ok ? '' : ' err-text')}><b>{f1(p.siMm)}</b></td><td className="num mono">{p.arcM.toFixed(2)}</td><td className="num mono">{f1(p.smaxMm)}</td>
            <td><span className={'tag ' + (p.ok ? 'ok' : 'err')}>{p.ok ? L.ok : L.over}</span>{p.removed && <small className="muted"> · {L.removed}</small>}</td></tr>)}</tbody></table></div>
      </>}
      {res.edges.length > 0 && <><h4>{L.tEdge}</h4>
        <div className="scroll"><table className="grid small"><thead><tr><th>#</th><th>{L.area}</th><th className="num">{L.ang}</th><th className="num">R (m)</th><th className="num">B (mm)</th><th>{L.kind}</th><th className="num">{L.allow}</th><th className="num">{L.ratio}</th><th /></tr></thead>
          <tbody>{res.edges.map((x: any) => <tr key={x.index}><td>{x.index}</td><td>{x.area}</td><td className="num mono">{x.angleDeg == null ? '—' : x.angleDeg.toFixed(1)}</td><td className="num mono">{x.rm.toFixed(2)}</td>
            <td className="num mono">{f1(x.bMm)}</td><td>{x.kind}</td><td className="num mono">{x.allowMm == null ? '—' : f1(x.allowMm)}</td><td className="num mono">{x.ratio == null ? '—' : Math.round(x.ratio * 100) + ' %'}</td>
            <td><span className={'tag ' + (x.code === 'OK' ? 'ok' : x.code === 'OVER' ? 'err' : 'warn')}>{x.status}</span></td></tr>)}</tbody></table></div></>}
      {res.bulges.length > 0 && <><h4>{L.tBulge}</h4>
        <div className="scroll"><table className="grid small"><thead><tr><th>#</th><th>{L.area}</th><th className="num">R (m)</th><th className="num">B (mm)</th><th className="num">{L.allow037}</th><th className="num">{L.ratio}</th><th /></tr></thead>
          <tbody>{res.bulges.map((x: any) => <tr key={x.index}><td>{x.index}</td><td>{x.area}</td><td className="num mono">{x.rm.toFixed(2)}</td><td className="num mono">{f1(x.bMm)}</td>
            <td className="num mono">{f1(x.allowMm)}</td><td className="num mono">{Math.round(x.ratio * 100)} %</td><td><span className={'tag ' + (x.ok ? 'ok' : 'err')}>{x.ok ? L.ok : L.over}</span></td></tr>)}</tbody></table></div></>}
      {res.shape && <><h4>{L.tShape}</h4>
        <div className="scroll"><table className="grid small"><thead><tr><th>#</th><th>{L.st}</th><th className="num">{L.ang}</th><th className="num">{L.bottom}</th><th className="num">{L.top}</th>
          <th className="num">{L.lean}</th><th>{L.plumbOk}</th><th className="num">{L.dr}</th><th>{L.roundOk}</th></tr></thead>
          <tbody>{res.shape.stations.map((x: any) => <tr key={x.station}><td>{x.index}</td><td className="mono">{x.station}</td><td className="num mono">{x.angleDeg.toFixed(1)}</td>
            <td className="num mono">{x.bottomM.toFixed(2)}</td><td className="num mono">{x.topM.toFixed(2)}</td><td className="num mono">{f1(x.plumbMm)}</td>
            <td><span className={'tag ' + (x.plumbOk ? 'ok' : 'err')}>{x.plumbOk ? L.ok : L.over}</span></td><td className="num mono">{f1(x.maxRoundMm)}</td>
            <td><span className={'tag ' + (x.roundOk ? 'ok' : 'err')}>{x.roundOk ? L.ok : L.over}</span></td></tr>)}</tbody></table></div></>}
      {res.geometry && (res.geometry.axis || res.geometry.rings.length > 0) && <><h4>{L.tGeom}</h4>
        {res.geometry.axis && <p className="small">{L.axisTxt('1/' + Math.round(1 / Math.max(res.geometry.axis.ratio, 1e-12)).toLocaleString(), res.geometry.axis.dirDeg.toFixed(0) + (res.geometry.axis.sigmaDirDeg != null ? ` ± ${res.geometry.axis.sigmaDirDeg.toFixed(0)}` : ''),
          f1(res.geometry.axis.topOffsetMm) + (res.geometry.axis.sigmaTopMm != null ? ` ± ${f1(res.geometry.axis.sigmaTopMm)}` : ''), f1(res.geometry.axis.limitMm))}
          {res.geometry.axis.agreement ? <><br /><span className="muted">{res.geometry.axis.agreement}</span></> : null}</p>}
        {res.geometry.rings.length > 0 && <>
          <div className="scroll"><table className="grid small"><thead><tr><th>{L.ring}</th><th className="num">{L.level}</th><th className="num">{L.nSt}</th><th className="num">{L.rFit}</th><th className="num">{L.cOff}</th><th className="num">{L.cDir}</th>
            <th className="num">{L.oval}</th><th className="num">{L.oAx}</th><th className="num">{L.dev}</th><th className="num">{L.loc}</th><th className="num">{L.tol}</th><th className="num">{L.mu}</th><th>{L.sig}</th><th className="num">{L.flag}</th><th /></tr></thead>
            <tbody>{res.geometry.rings.map((x: any) => <tr key={x.index}><td>{x.index}</td><td className="num mono">{x.levelM.toFixed(2)}</td><td className="num mono">{x.n}</td><td className="num mono">{x.rFitM.toFixed(4)}</td>
              <td className="num mono">{f1(x.centerMm)}</td><td className="num mono">{x.centerDirDeg.toFixed(0)}</td><td className="num mono">{x.ovalMm == null ? '—' : f1(x.ovalMm) + (x.sigmaOvalMm != null ? ` ± ${f1(x.sigmaOvalMm)}` : '')}</td><td className="num mono">{x.ovalAxisDeg == null ? '—' : x.ovalAxisDeg.toFixed(0)}</td>
              <td className="num mono">{f1(x.maxDevMm)}</td><td className="num mono">{x.maxLocalMm == null ? '—' : f1(x.maxLocalMm)}</td><td className="num mono">±{x.tolMm}</td><td className="num mono">{x.muMm == null ? '—' : x.muMm.toFixed(2)}</td>
              <td>{x.ovalSignificant == null ? '—' : x.ovalSignificant ? L.yes : L.no}</td><td className={'num mono' + (x.flagged ? ' err-text' : '')}>{x.flagged}</td>
              <td><span className={'tag ' + (x.ok ? 'ok' : 'err')}>{x.ok ? L.ok : L.over}</span></td></tr>)}</tbody></table></div>
          {res.geometry.flagged > 0 && <p className="small">⚠ {L.flagHint} {res.geometry.rings.flatMap((r: any) => r.points.filter((p: any) => p.flag).map((p: any) => `${p.station} @ ${p.levelM.toFixed(1)} m (${p.stdRes.toFixed(1)}σ)`)).join(', ')}</p>}
          <h4>{L.planT}</h4><RingPlan rings={res.geometry.rings} /><p className="muted small">{L.planHint}</p>
        </>}
      </>}
      <h4>{L.concl}</h4>
      <ul className="tl-notes">{res.conclusions.map((s: string) => <li key={s}>{s}</li>)}</ul>
      {res.warnings.length > 0 && <div className="ln-hints">{res.warnings.map((w: string) => <span key={w}>⚠ {w}</span>)}</div>}
      <p className="muted small">※ {tx.expert}</p>
    </div>}
  </div>
}

/** Biểu đồ kiểu Leica Cyclone 3DR: chấm đen = đo, đường đỏ = mặt nghiêng (cosin), đoạn dọc = Ui, chấm vàng = điểm bỏ khỏi khớp. */
function TankChart({ pts, curve, unit, L }: { pts: { a: number; v: number; t: number; x: boolean; n: string }[]; curve: (a: number) => number; unit: string; L: TkDict }) {
  const W = 760, Hh = 260, l = 58, r = 12, t = 12, b = 34
  const cv = Array.from({ length: 73 }, (_, i) => ({ a: i * 5, v: curve(i * 5) }))
  const all = [...pts.map(p => p.v), ...cv.map(p => p.v)]
  let lo = Math.min(...all), hi = Math.max(...all); if (hi - lo < 1e-9) { lo -= 1; hi += 1 }
  const pad = (hi - lo) * 0.08; lo -= pad; hi += pad
  const X = (a: number) => l + a / 360 * (W - l - r), Y = (v: number) => t + (hi - v) / (hi - lo) * (Hh - t - b)
  const ticks = Array.from({ length: 6 }, (_, i) => lo + (hi - lo) * i / 5)
  const dp = unit === 'mm' ? 1 : 3
  return <svg className="tk-chart" viewBox={`0 0 ${W} ${Hh}`} role="img" aria-label={L.chart}>
    {ticks.map(v => <g key={v}><line x1={l} x2={W - r} y1={Y(v)} y2={Y(v)} className="tk-grid" /><text x={l - 6} y={Y(v) + 4} textAnchor="end" className="tk-ax">{v.toFixed(dp)}</text></g>)}
    {[0, 60, 120, 180, 240, 300, 360].map(a => <g key={a}><line x1={X(a)} x2={X(a)} y1={t} y2={Hh - b} className="tk-grid" /><text x={X(a)} y={Hh - b + 14} textAnchor="middle" className="tk-ax">{a}°</text></g>)}
    <text x={12} y={(Hh - b) / 2} className="tk-ax" transform={`rotate(-90 12 ${(Hh - b) / 2})`} textAnchor="middle">{unit}</text>
    <polyline points={cv.map(p => `${X(p.a)},${Y(p.v)}`).join(' ')} className="tk-cos" />
    {pts.map(p => <line key={'u' + p.n} x1={X(p.a)} x2={X(p.a)} y1={Y(p.v)} y2={Y(p.t)} className="tk-ui" />)}
    {pts.map(p => <circle key={p.n} cx={X(p.a)} cy={Y(p.v)} r={p.x ? 5 : 3.5} className={p.x ? 'tk-pt tk-x' : 'tk-pt'}><title>{`${p.n}: ${p.a.toFixed(1)}° · ${p.v.toFixed(dp)} ${unit}`}</title></circle>)}
    <g className="tk-leg" transform={`translate(${l + 8}, ${Hh - 6})`}>
      <circle cx={4} cy={-4} r={3.5} className="tk-pt" /><text x={12} y={0}>{L.legM}</text>
      <line x1={70} x2={92} y1={-4} y2={-4} className="tk-cos" /><text x={96} y={0}>{L.legC}</text>
      <line x1={230} x2={230} y1={-10} y2={2} className="tk-ui" /><text x={236} y={0}>{L.legU}</text>
      <circle cx={272} cy={-4} r={5} className="tk-pt tk-x" /><text x={282} y={0}>{L.legX}</text>
    </g>
  </svg>
}

const RING_COL = ['#1f6fd1', '#d14f1f', '#2a9d4b', '#8a4fd1', '#c9a20f', '#0f9bb3']
/** Mặt bằng các vòng đo: méo (đã loại lệch tâm) phóng đại sao cho méo lớn nhất ≈ 12 % bán kính vẽ. */
function RingPlan({ rings }: { rings: { index: number; levelM: number; points: { angleDeg: number; devMm: number; station: string }[] }[] }) {
  const S = 340, c = S / 2, R0 = S * 0.36
  const mx = Math.max(1, ...rings.flatMap(r => r.points.map(p => Math.abs(p.devMm))))
  const k = R0 * 0.12 / mx
  const P = (a: number, d: number) => { const t = a * Math.PI / 180, rr = R0 + d * k; return [c + rr * Math.sin(t), c - rr * Math.cos(t)] }
  return <div className="ds-chart"><svg viewBox={`0 0 ${S} ${S}`} className="tk-chart" style={{ maxWidth: 420 }} role="img">
    <circle cx={c} cy={c} r={R0} fill="none" className="tk-grid" />
    {[0, 90, 180, 270].map(a => { const [x, y] = P(a, mx * 1.6); return <text key={a} x={x} y={y} textAnchor="middle" className="tk-ax">{a}°</text> })}
    {rings.map((r, i) => { const pts = [...r.points].sort((p, q) => p.angleDeg - q.angleDeg); const xy = [...pts, pts[0]].map(p => P(p.angleDeg, p.devMm).join(',')).join(' ')
      return <g key={r.index}><polyline points={xy} fill="none" stroke={RING_COL[i % RING_COL.length]} strokeWidth={1.6} />
        {pts.map(p => { const [x, y] = P(p.angleDeg, p.devMm); return <circle key={p.station} cx={x} cy={y} r={2.4} fill={RING_COL[i % RING_COL.length]}><title>{`${p.station}: ${p.angleDeg.toFixed(1)}° · ${p.devMm.toFixed(1)} mm`}</title></circle> })}</g> })}
  </svg>
    <div className="ds-leg">{rings.map((r, i) => <span key={r.index}><i style={{ background: RING_COL[i % RING_COL.length] }} />{`${r.index} · ${r.levelM.toFixed(2)} m`}</span>)}<span className="muted">× {k.toFixed(0)}</span></div></div>
}

function SiChart({ pts }: { pts: { a: number; si: number; smax: number; ok: boolean }[] }) {
  const W = 760, Hh = 200, l = 58, r = 12, t = 12, b = 24
  const m = Math.max(1, ...pts.map(p => Math.max(Math.abs(p.si), p.smax))) * 1.12
  const X = (a: number) => l + a / 360 * (W - l - r), Y = (v: number) => t + (m - v) / (2 * m) * (Hh - t - b)
  const sorted = [...pts].sort((p, q) => p.a - q.a)
  const lim = (s: number) => [...sorted, ...(sorted.length ? [{ ...sorted[0], a: sorted[0].a + 360 }] : [])].map(p => `${X(p.a)},${Y(s * p.smax)}`).join(' ')
  return <svg className="tk-chart" viewBox={`0 0 ${W} ${Hh}`} role="img" aria-label="Si">
    {[-m, -m / 2, 0, m / 2, m].map(v => <g key={v}><line x1={l} x2={W - r} y1={Y(v)} y2={Y(v)} className="tk-grid" /><text x={l - 6} y={Y(v) + 4} textAnchor="end" className="tk-ax">{v.toFixed(0)}</text></g>)}
    {[0, 60, 120, 180, 240, 300, 360].map(a => <text key={a} x={X(a)} y={Hh - 6} textAnchor="middle" className="tk-ax">{a}°</text>)}
    <polyline points={lim(1)} className="tk-lim" /><polyline points={lim(-1)} className="tk-lim" />
    {pts.map(p => <g key={p.a}><line x1={X(p.a)} x2={X(p.a)} y1={Y(0)} y2={Y(p.si)} className={p.ok ? 'tk-bar' : 'tk-bar bad'} /><circle cx={X(p.a)} cy={Y(p.si)} r={3} className={p.ok ? 'tk-pt' : 'tk-pt bad'} /></g>)}
  </svg>
}
