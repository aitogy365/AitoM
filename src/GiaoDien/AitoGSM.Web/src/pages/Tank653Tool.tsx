import { useEffect, useMemo, useRef, useState } from 'react'
import { CopyResult, SheetGrid } from './SheetGrid'
import { toNum, type ColSpec } from './sheet'

/**
 * Bồn chứa API 653 – 2 thẻ (chủ dự án 04/12/2026: "chỉ làm 2 tab", bỏ Lún mép, Lún cục bộ đáy, Thẳng đứng & độ tròn):
 * 1) Dự đoán lún đáy bồn bằng đường cosin tối ưu từ số liệu đo lún quanh bồn (như Leica Cyclone 3DR "Differential Settlements");
 * 2) Độ nghiêng bồn bể / tháp từ tọa độ các vòng: vòng tròn tối ưu (Kåsa, Pratt, Taubin, Hyper, bình phương nhỏ nhất hình học, bền vững),
 *    tâm và bán kính từng vòng, độ nghiêng trục, độ lồi lõm quanh vỏ. Từ điển vi/en riêng (CO_TU_DIEN_RIENG).
 */
const TK = {
  vi: {
    project: 'Tên bồn / công trình', projectPh: 'BỒN T-101 – KHO XĂNG DẦU', sample: 'Số liệu mẫu',
    tabSettle: 'Lún đáy bồn (đường cosin tối ưu)', tabTilt: 'Độ nghiêng & lồi lõm (tọa độ các vòng)',
    tank: 'Thông số bồn', d: 'Đường kính D (m)', h: 'Chiều cao thành H (m)', mat: 'Thép thành bồn', y: 'Giới hạn chảy Y (MPa)', e: 'Mô-đun E (MPa)',
    mats: { unknown: 'Không rõ (30 ksi – API 653 4.3.3)', a283c: 'A283 Gr C (30 ksi)', a36: 'A36 (36 ksi)', a516_70: 'A516 Gr 70 (38 ksi)', a573_70: 'A573 Gr 70 (42 ksi)', custom: 'Tự nhập' } as Record<string, string>,
    plan: 'Kế hoạch điểm đo (API 653 12.5.2)', planShell: (n: number, s: string) => `Tối thiểu ${n} điểm quanh chân thành, cách ${s} m (≤ 32 ft = 9,75 m)`,
    nPts: 'Số điểm', start: 'Góc điểm đầu (°)', cw: 'Thuận chiều kim đồng hồ', ccw: 'Ngược chiều',
    gen: (n: number) => `↻ Tạo bảng ${n} điểm chia đều`, genHint: 'Điền tên S1…SN và góc chia đều; cao độ đã nhập được giữ nguyên.',
    opt: 'Tùy chọn', worst: 'Cho bỏ tối đa 2 điểm xấu nhất khi R² < 0,9 (như Leica)', unit: 'Đơn vị cao độ',
    hintSettle: 'Cao độ chân thành (hình chiếu điểm trên tấm đáy nhô ra) theo vòng chu vi. Góc trống = chia đều. Có cao độ ban đầu cho mọi điểm → đánh giá theo độ lún.',
    hintTilt: 'Tọa độ các điểm đo trên vỏ theo từng vòng (máy toàn đạc không gương, quét 3D…). Mỗi vòng ≥ 3 điểm trải quanh chu vi, nên ≥ 8. Cột Vòng để trống cho mọi điểm → tự gộp vòng theo cao độ Z (chênh ≤ 0,3 m).',
    pt: 'Điểm', ang: 'Góc (°)', elev: 'Cao độ', elev0: 'Cao độ ban đầu', note: 'Ghi chú', ring: 'Vòng',
    iNum: 'Không phải số', iName: 'Trùng tên điểm', iAng: 'Góc phải trong [0, 360)', iMix: 'Nhập góc cho mọi điểm hoặc để trống tất cả', iRing: 'Nhập tên vòng cho mọi điểm hoặc để trống tất cả',
    draft: 'Số liệu tự lưu nháp trong trình duyệt này (không gửi lên máy chủ).',
    solve: 'Tính', solving: 'Đang tính…', noData: 'Chưa có số liệu.', needTank: 'Nhập đường kính D và chiều cao thành H.',
    kVerdict: 'Kết luận', kR2: 'R² đường cosin', kSi: 'Lớn nhất |Si| / Smax', kTilt: 'Nghiêng phẳng',
    verdict: { PASS: 'ĐẠT', FAIL: 'KHÔNG ĐẠT', REVIEW: 'CẦN XEM XÉT' } as Record<string, string>,
    chart: 'Cao độ đo và mặt nghiêng (đường cosin tối ưu)', chartSi: 'Lún lệch Si và giới hạn ±Smax',
    legM: 'Đo', legC: 'Mặt nghiêng (cosin)', legU: 'Ui', legX: 'Điểm bỏ khỏi khớp',
    tShell: 'Kết quả lún lệch từng điểm', tilt: 'Mặt nghiêng', ok: 'Đạt', over: 'Vượt', removed: 'bỏ khỏi khớp',
    concl: 'Đánh giá', settle: 'Độ lún (mm)',
    cos: (a0: string, amp: string, dir: string, t: string) => `Lún đều ${a0} · nghiêng biên độ ${amp} mm, điểm thấp ở ${dir}°, độ nghiêng ${t}`,
    // thẻ 2
    tower: 'Thân bồn / tháp', dNom: 'Đường kính danh định (m)', hTower: 'Chiều cao thân H (m)', baseZ: 'Cao độ chân Z₀ (m)', auto: 'tự động',
    axes: 'Hệ tọa độ', xn: 'X Bắc – Y Đông (VN-2000)', xe: 'X Đông – Y Bắc (E, N)',
    crit: 'Tiêu chí độ nghiêng', c653: 'API 653 – đang vận hành (H/100, ≤ 5 in)', c650: 'API 650 – mới/xây lại (H/200)', cCustom: 'Tự nhập H/N', customN: 'N',
    method: 'Phương pháp chính',
    methods: { KASA: 'Kåsa (đại số)', PRATT: 'Pratt (đại số)', TAUBIN: 'Taubin (đại số)', HYPER: 'Hyper – Al-Sharadqah & Chernov', LSQ: 'Bình phương nhỏ nhất hình học', ROBUST: 'Bình phương nhỏ nhất bền vững (Tukey)',
      RINGS: 'Tâm các vòng – BPNN có trọng số', JOINT: 'Bình sai đồng thời mọi điểm', TOP_BOTTOM: 'Tâm vòng đỉnh – vòng chân' } as Record<string, string>,
    methodHint: 'Cả 6 phương pháp đều được tính để so sánh; phương pháp chính dùng cho tâm, độ nghiêng và lồi lõm.',
    kAxis: 'Độ nghiêng trục', kTop: 'Đỉnh lệch / giới hạn', kBow: 'Độ cong trục', kBulge: 'Lồi / lõm lớn nhất', kOval: 'Ô-van lớn nhất', kFlag: 'Điểm cần kiểm tra', kRings: 'Vòng vượt dung sai',
    axisTxt: (r: string, d: string, o: string, lim: string) => `Trục nghiêng ${r} về phương vị ${d}° – đỉnh lệch ${o} mm so với chân (giới hạn ${lim} mm).`,
    tAxis: 'Độ nghiêng trục theo các phương pháp', tRings: 'Tâm và bán kính các vòng tròn nội suy', data: 'Số liệu', ratio: 'Độ nghiêng', azim: 'Phương vị (°)', top: 'Đỉnh lệch (mm)', chi: 'χ² 95 %',
    sigYes: 'có ý nghĩa', sigNo: 'không ý nghĩa', nRings: (n: number) => `${n} vòng`, nPoints: (n: number) => `${n} điểm`,
    cOff: 'Lệch tâm (mm)', offAxis: 'Lệch trục (mm)', oval: 'Ô-van (mm)', bulge: 'Lồi (mm)', dent: 'Lõm (mm)', tol: 'Dung sai (mm)',
    chartPlan: 'Quỹ đạo tâm các vòng (mặt bằng)', planHint: 'Tâm vòng so với tâm vòng thấp nhất (mm), 0° Bắc ở trên; vòng tròn nét đứt = giới hạn đỉnh lệch.',
    chartRing: 'Hình dạng các vòng (lồi lõm phóng đại)', ringHint: 'Vòng tròn mờ: vòng tròn khớp; đường màu: độ lệch hướng kính từng điểm (+ lồi ra, − lõm vào), phóng đại.',
    chartMap: 'Bản đồ lồi lõm vỏ trải phẳng (mm)', mapHint: 'Hàng trên là vòng cao nhất; cột theo phương vị. Cam: lồi ra ngoài, xanh lam: lõm vào trong, đậm dần tới dung sai, đỏ: vượt dung sai bán kính.',
    detail: 'Chi tiết vòng', tMethods: 'So sánh các phương pháp ước lượng vòng tròn', rms: 'Trung phương (mm)', dC: 'Tâm lệch BPNN (mm)', dR: 'R lệch BPNN (mm)',
    tPts: 'Lồi lõm từng điểm', dev: 'Lồi/lõm (mm)', devNom: 'So danh định (mm)', local: 'Cục bộ (mm)', std: 'Phần dư chuẩn hóa', w: 'Trọng số Tukey', recheck: 'kiểm tra lại',
    warn: 'Lưu ý',
  },
  en: {
    project: 'Tank / project name', projectPh: 'TANK T-101 – OIL TERMINAL', sample: 'Sample data',
    tabSettle: 'Bottom settlement (optimum cosine)', tabTilt: 'Tilt & bulges (ring coordinates)',
    tank: 'Tank data', d: 'Diameter D (m)', h: 'Shell height H (m)', mat: 'Shell steel', y: 'Yield strength Y (MPa)', e: 'Modulus E (MPa)',
    mats: { unknown: 'Unknown (30 ksi – API 653 4.3.3)', a283c: 'A283 Gr C (30 ksi)', a36: 'A36 (36 ksi)', a516_70: 'A516 Gr 70 (38 ksi)', a573_70: 'A573 Gr 70 (42 ksi)', custom: 'Custom' } as Record<string, string>,
    plan: 'Survey point plan (API 653 12.5.2)', planShell: (n: number, s: string) => `At least ${n} points around the shell base, ${s} m apart (≤ 32 ft = 9.75 m)`,
    nPts: 'Points', start: 'First point angle (°)', cw: 'Clockwise', ccw: 'Counter-clockwise',
    gen: (n: number) => `↻ Create ${n} equally spaced points`, genHint: 'Fills names S1…SN and equal angles; entered elevations are kept.',
    opt: 'Options', worst: 'Allow removing up to 2 worst points when R² < 0.9 (as Leica)', unit: 'Elevation unit',
    hintSettle: 'Shell base elevations (bottom plate projection) around the circumference. Empty angle = equal spacing. Initial elevations for all points → evaluate settlement.',
    hintTilt: 'Coordinates of points on the shell, ring by ring (reflectorless total station, 3D scan…). Each ring ≥ 3 points around the circumference, ≥ 8 recommended. Ring column empty for all points → rings grouped by Z (within 0.3 m).',
    pt: 'Point', ang: 'Angle (°)', elev: 'Elevation', elev0: 'Initial elevation', note: 'Note', ring: 'Ring',
    iNum: 'Not a number', iName: 'Duplicate point name', iAng: 'Angle must be in [0, 360)', iMix: 'Enter angles for all points or leave all empty', iRing: 'Name the ring of every point or leave all empty',
    draft: 'Data is saved as a draft in this browser only (never sent to the server).',
    solve: 'Compute', solving: 'Computing…', noData: 'No data entered.', needTank: 'Enter diameter D and shell height H.',
    kVerdict: 'Conclusion', kR2: 'Cosine R²', kSi: 'Largest |Si| / Smax', kTilt: 'Planar tilt',
    verdict: { PASS: 'ACCEPTABLE', FAIL: 'NOT ACCEPTABLE', REVIEW: 'FURTHER REVIEW' } as Record<string, string>,
    chart: 'Measured values and tilt plane (optimum cosine curve)', chartSi: 'Out-of-plane settlement Si and ±Smax limits',
    legM: 'Measured', legC: 'Tilt plane (cosine)', legU: 'Ui', legX: 'Removed from fit',
    tShell: 'Differential settlement per point', tilt: 'Tilt plane', ok: 'OK', over: 'Exceeds', removed: 'removed from fit',
    concl: 'Evaluation', settle: 'Settlement (mm)',
    cos: (a0: string, amp: string, dir: string, t: string) => `Uniform ${a0} · tilt amplitude ${amp} mm, lowest at ${dir}°, tilt ${t}`,
    tower: 'Tank / tower', dNom: 'Nominal diameter (m)', hTower: 'Height H (m)', baseZ: 'Base level Z₀ (m)', auto: 'auto',
    axes: 'Coordinates', xn: 'X north – Y east (VN-2000)', xe: 'X east – Y north (E, N)',
    crit: 'Tilt criterion', c653: 'API 653 – in service (H/100, ≤ 5 in)', c650: 'API 650 – new/reconstructed (H/200)', cCustom: 'Custom H/N', customN: 'N',
    method: 'Main method',
    methods: { KASA: 'Kåsa (algebraic)', PRATT: 'Pratt (algebraic)', TAUBIN: 'Taubin (algebraic)', HYPER: 'Hyper – Al-Sharadqah & Chernov', LSQ: 'Geometric least squares', ROBUST: 'Robust least squares (Tukey)',
      RINGS: 'Ring centres – weighted LSQ', JOINT: 'Joint adjustment of all points', TOP_BOTTOM: 'Top ring – bottom ring centre' } as Record<string, string>,
    methodHint: 'All 6 methods are computed for comparison; the main method drives centres, tilt and bulges.',
    kAxis: 'Axis tilt', kTop: 'Top offset / limit', kBow: 'Axis straightness', kBulge: 'Largest bulge / dent', kOval: 'Largest ovality', kFlag: 'Points to re-check', kRings: 'Rings beyond tolerance',
    axisTxt: (r: string, d: string, o: string, lim: string) => `The axis tilts ${r} towards azimuth ${d}° – top offset ${o} mm from the base (limit ${lim} mm).`,
    tAxis: 'Axis tilt by method', tRings: 'Centres and radii of the fitted circles', data: 'Data', ratio: 'Tilt', azim: 'Azimuth (°)', top: 'Top offset (mm)', chi: 'χ² 95 %',
    sigYes: 'significant', sigNo: 'not significant', nRings: (n: number) => `${n} rings`, nPoints: (n: number) => `${n} points`,
    cOff: 'Offset (mm)', offAxis: 'Off axis (mm)', oval: 'Ovality (mm)', bulge: 'Bulge (mm)', dent: 'Dent (mm)', tol: 'Tolerance (mm)',
    chartPlan: 'Ring centre track (plan)', planHint: 'Ring centres relative to the lowest ring centre (mm), 0° north at the top; dashed circle = top offset limit.',
    chartRing: 'Ring shapes (bulges exaggerated)', ringHint: 'Faint circle: fitted circle; coloured lines: radial deviation per point (+ outward, − inward), exaggerated.',
    chartMap: 'Unrolled shell bulge/dent map (mm)', mapHint: 'Top row is the highest ring; columns by azimuth. Orange: outward, blue: inward, darker towards the tolerance, red: beyond the radius tolerance.',
    detail: 'Ring detail', tMethods: 'Comparison of circle-fitting methods', rms: 'RMS (mm)', dC: 'Centre vs LSQ (mm)', dR: 'R vs LSQ (mm)',
    tPts: 'Bulge/dent per point', dev: 'Bulge/dent (mm)', devNom: 'vs nominal (mm)', local: 'Local (mm)', std: 'Std. residual', w: 'Tukey weight', recheck: 're-check',
    warn: 'Notes',
  },
}
type TkDict = typeof TK.vi
const FT = 0.3048
const MATS: Record<string, number> = { unknown: 206.8, a283c: 206.8, a36: 248.2, a516_70: 262.0, a573_70: 289.6 }
const METHODS = ['LSQ', 'ROBUST', 'HYPER', 'TAUBIN', 'PRATT', 'KASA']

/** Số điểm đo tối thiểu quanh chân thành – giống máy chủ (Tank653.Plan). */
export function tankPlan(d: number) {
  const maxSp = 32 * FT
  const n = Math.max(8, Math.ceil(d / FT / 10 - 1e-9), Math.ceil(Math.PI * d / maxSp - 1e-9))
  return { n, spacing: Math.PI * d / n }
}

export interface TkApi { post: (path: string, body: unknown) => Promise<unknown>; download: (tool: string, fmt: string, body: unknown) => Promise<void> }
export interface TkCommon { step3: string; export: string; locked: string; expert: string; rows: (n: number) => string }

/* eslint-disable @typescript-eslint/no-explicit-any -- kết quả máy chủ hiển thị trực tiếp */
export function Tank653Tool({ office, onUnlock, lang, api, tx }: { office: boolean; onUnlock: () => void; lang: string; api: TkApi; tx: TkCommon }) {
  const L: TkDict = lang === 'en' ? TK.en : TK.vi
  const DRAFT = 'aito.tools.tank-653.draft'
  type Draft = { shell?: string[][]; coords?: string[][]; d?: string; h?: string; mat?: string; y?: string; tD?: string; tH?: string; tab?: 'settle' | 'tilt' }
  const d0 = useMemo(() => { try { return JSON.parse(localStorage.getItem(DRAFT) ?? 'null') as Draft | null } catch { return null } }, [])
  const [tab, setTab] = useState<'settle' | 'tilt'>(d0?.tab ?? 'settle')
  const [name, setName] = useState('')
  // thẻ 1
  const [shell, setShell] = useState<string[][]>(d0?.shell ?? [])
  const [d, setD] = useState(d0?.d ?? ''); const [h, setH] = useState(d0?.h ?? ''); const [mat, setMat] = useState(d0?.mat ?? 'unknown'); const [y, setY] = useState(d0?.y ?? '206.8')
  const [e, setE] = useState('199948'); const [unit, setUnit] = useState<'m' | 'mm'>('m'); const [worst, setWorst] = useState(true)
  const [nPts, setNPts] = useState(''); const [start, setStart] = useState('0'); const [cw, setCw] = useState(true)
  // thẻ 2
  const [coords, setCoords] = useState<string[][]>(d0?.coords ?? [])
  const [tD, setTD] = useState(d0?.tD ?? ''); const [tH, setTH] = useState(d0?.tH ?? ''); const [baseZ, setBaseZ] = useState('')
  const [crit, setCrit] = useState('API653'); const [customN, setCustomN] = useState('1000'); const [method, setMethod] = useState('LSQ'); const [xNorth, setXNorth] = useState(true)
  const [busy, setBusy] = useState(false); const [err, setErr] = useState<string | null>(null)
  const [resS, setResS] = useState<any>(null); const [resT, setResT] = useState<any>(null)
  useEffect(() => {
    const t = window.setTimeout(() => { try { localStorage.setItem(DRAFT, JSON.stringify({ shell, coords, d, h, mat, y, tD, tH, tab })) } catch { /* trình duyệt chặn lưu */ } }, 400)
    return () => window.clearTimeout(t)
  }, [shell, coords, d, h, mat, y, tD, tH, tab])

  const D = toNum(d), H = toNum(h)
  const plan = D > 0 ? tankPlan(D) : null
  const nGen = Math.max(4, Math.round(toNum(nPts)) || plan?.n || 8)
  const pickMat = (k: string) => { setMat(k); if (MATS[k]) setY(String(MATS[k])); setResS(null) }
  const generate = () => {
    const a0 = toNum(start) || 0
    setShell(Array.from({ length: nGen }, (_, i) => {
      const old = shell[i] ?? []
      const a = ((a0 + (cw ? 1 : -1) * 360 * i / nGen) % 360 + 360) % 360
      return [`S${i + 1}`, String(Math.round(a * 1000) / 1000), old[2] ?? '', old[3] ?? '', old[4] ?? '']
    }))
    setResS(null)
  }
  const sample = () => {
    setName(lang === 'en' ? 'TANK T-101 – OIL TERMINAL (SAMPLE)' : 'BỒN T-101 – KHO XĂNG DẦU (MẪU)'); setErr(null)
    if (tab === 'settle') {
      const noise = [0.4, -0.3, 0.8, -0.5, 0.2, 1.1, -1.6, 1.4, 0, -1.2, 1.9, 0.3, -0.7, -0.6]
      setShell(Array.from({ length: 14 }, (_, i) => {
        const a = i * 360 / 14
        const s = -0.025 - 0.018 * Math.cos((a - 200) * Math.PI / 180) + noise[i] / 1000 - (i === 8 ? 0.022 : 0)
        return [`S${i + 1}`, a.toFixed(2), (12 + s).toFixed(4), '12.0000', '']
      }))
      setD('36.58'); setH('14.63'); setMat('unknown'); setY('206.8'); setUnit('m'); setResS(null)
    } else {
      // bồn D = 36,58 m nghiêng 1/400 về phương vị 120°; vòng 5 ô-van 24 mm; vòng 3 điểm P7 lõm 28 mm; nhiễu ±1,5 mm
      const rows: string[][] = []; const hs = [0.5, 3.0, 5.5, 8.0, 10.5, 13.0]; let k = 0
      hs.forEach((hh, j) => {
        const ex = hh / 400, cx = 2345678.123 + ex * Math.cos(120 * Math.PI / 180), cy = 567890.456 + ex * Math.sin(120 * Math.PI / 180)
        for (let i = 0; i < 16; i++) {
          const th = 22.5 * i + 4, t = th * Math.PI / 180
          const r = 18.29 + (j === 4 ? 0.006 * Math.cos(2 * (th - 40) * Math.PI / 180) : 0) - (j === 2 && i === 6 ? 0.028 : 0) + 0.0015 * Math.sin(k++ * 2.399)
          rows.push([`V${j + 1}`, `P${i + 1}`, (cx + r * Math.cos(t)).toFixed(4), (cy + r * Math.sin(t)).toFixed(4), (12 + hh + 0.002 * Math.cos(k)).toFixed(3)])
        }
      })
      setCoords(rows); setTD('36.58'); setTH('14.63'); setBaseZ('12.000'); setXNorth(true); setCrit('API653'); setResT(null)
    }
  }

  const parsed = useMemo(() => {
    const filled = (r: string[]) => r.some(v => (v ?? '').trim() !== '')
    const is = new Map<string, string>(), ic = new Map<string, string>()
    const num = (raw: string | undefined, key: string, m: Map<string, string>, opt = false) => {
      const s = (raw ?? '').trim(); if (!s) { if (!opt) m.set(key, L.iNum); return null }
      const v = toNum(s); if (!Number.isFinite(v)) { m.set(key, L.iNum); return null } return v
    }
    const seen = new Set<string>()
    const pts = shell.map((r, i) => ({ i, r })).filter(x => filled(x.r)).map(({ i, r }) => {
      const p = (r[0] ?? '').trim() || String(i + 1)
      if (seen.has(p)) is.set(`${i}-0`, L.iName); seen.add(p)
      const a = num(r[1], `${i}-1`, is, true)
      if (a != null && !(a >= 0 && a < 360)) is.set(`${i}-1`, L.iAng)
      return { i, p, a, el: num(r[2], `${i}-2`, is), e0: num(r[3], `${i}-3`, is, true) }
    })
    const withA = pts.filter(x => x.a != null).length
    if (withA > 0 && withA < pts.length) pts.filter(x => x.a == null).forEach(x => is.set(`${x.i}-1`, L.iMix))
    const seenC = new Set<string>()
    const cs = coords.map((r, i) => ({ i, r })).filter(x => filled(x.r)).map(({ i, r }) => {
      const ring = (r[0] ?? '').trim(), p = (r[1] ?? '').trim() || String(i + 1)
      const key = ring.toLowerCase() + '|' + p.toLowerCase()
      if (ring && seenC.has(key)) ic.set(`${i}-1`, L.iName); seenC.add(key)
      return { i, ring, p, x: num(r[2], `${i}-2`, ic), y: num(r[3], `${i}-3`, ic), z: num(r[4], `${i}-4`, ic) }
    })
    const named = cs.filter(x => x.ring).length
    if (named > 0 && named < cs.length) cs.filter(x => !x.ring).forEach(x => ic.set(`${x.i}-0`, L.iRing))
    return { is, ic, pts, cs }
  }, [shell, coords, L])

  const shellCols: ColSpec[] = [
    { key: 'p', label: L.pt, kind: 'text', aliases: /diem|point|^name|^ma |^stt/ }, { key: 'a', label: L.ang, kind: 'num', optional: true, aliases: /goc|angle|azim|huong/ },
    { key: 'z', label: `${L.elev} (${unit})`, kind: 'num', aliases: /cao do( do)?$|elev|^z$|^h$|altitude|do cao/ },
    { key: 'z0', label: `${L.elev0} (${unit})`, kind: 'num', optional: true, aliases: /ban dau|initial|lan dau|goc|^z0|^h0/ }, { key: 'n', label: L.note, kind: 'text', aliases: /ghi chu|note/ }]
  const coordCols: ColSpec[] = [
    { key: 'v', label: L.ring, kind: 'text', aliases: /vong|ring|mat cat|section|level|tang/ }, { key: 'p', label: L.pt, kind: 'text', aliases: /diem|point|^ten|name|^stt/ },
    { key: 'x', label: xNorth ? 'X – Bắc/N (m)' : 'X – Đông/E (m)', kind: 'num', aliases: /^x\b|north|bac|^n$/ },
    { key: 'y', label: xNorth ? 'Y – Đông/E (m)' : 'Y – Bắc/N (m)', kind: 'num', aliases: /^y\b|east|dong|^e$/ },
    { key: 'z', label: 'Z (m)', kind: 'num', aliases: /^z\b|^h\b|cao do|elev|height/ }]

  const bodySettle = () => ({
    name, diameterM: D, heightM: H, yieldMPa: toNum(y), eMPa: toNum(e) || 199948, removeWorst: worst, elevUnit: unit, startAngleDeg: toNum(start) || 0, clockwise: cw,
    points: parsed.pts.filter(p => p.el != null).map(p => ({ point: p.p, angleDeg: p.a, elevM: p.el as number, initialM: p.e0 })),
  })
  const bodyTilt = () => ({
    name, diameterM: toNum(tD) > 0 ? toNum(tD) : 0, heightM: toNum(tH) > 0 ? toNum(tH) : 0, baseZ: Number.isFinite(toNum(baseZ)) ? toNum(baseZ) : null,
    criterion: crit, customN: toNum(customN) > 0 ? toNum(customN) : null, method, xNorth,
    coords: parsed.cs.filter(c => c.x != null && c.y != null && c.z != null).map(c => ({ ring: c.ring || null, point: c.p, x: c.x, y: c.y, z: c.z })),
  })
  const nData = tab === 'settle' ? parsed.pts.length : parsed.cs.length
  const nBad = tab === 'settle' ? parsed.is.size : parsed.ic.size
  const solve = async () => {
    if (tab === 'settle' && (!(D > 0) || !(H > 0))) { setErr(L.needTank); return }
    if (nData === 0) { setErr(L.noData); return }
    setBusy(true); setErr(null)
    try {
      const r: any = await api.post('/tank-653', tab === 'settle' ? bodySettle() : bodyTilt())
      if (tab === 'settle') setResS(r.settle); else setResT(r.tilt)
    } catch (x) { if (tab === 'settle') setResS(null); else setResT(null); setErr(x instanceof Error ? x.message : String(x)) } finally { setBusy(false) }
  }
  const exp = async (fmt: string) => {
    if (fmt !== 'pdf' && !office) { onUnlock(); return }
    setBusy(true); setErr(null)
    try { await api.download('tank-653', fmt, tab === 'settle' ? bodySettle() : bodyTilt()) } catch (x) { setErr(x instanceof Error ? x.message : String(x)) } finally { setBusy(false) }
  }
  const first = useRef(true)
  useEffect(() => { if (first.current) { first.current = false; return } if ((tab === 'settle' ? resS : resT) != null) void solve() }, [lang]) // eslint-disable-line react-hooks/exhaustive-deps

  const res = tab === 'settle' ? resS : resT
  return <div className="tl-tool">
    <div className="tl-panel ln-panel">
      <div className="ln-top">
        <label className="ln-name">{L.project}<input value={name} onChange={x => setName(x.target.value)} placeholder={L.projectPh} maxLength={120} /></label>
        <span className="grow" /><button type="button" onClick={sample}>{L.sample}</button>
      </div>
      <div className="ln-tabs" role="tablist">{([['settle', '◯ ' + L.tabSettle, parsed.pts.length, parsed.is.size], ['tilt', '⟂ ' + L.tabTilt, parsed.cs.length, parsed.ic.size]] as const).map(([t, label, cnt, bad]) =>
        <button key={t} type="button" role="tab" aria-selected={tab === t} className={tab === t ? 'on' : ''} onClick={() => { setTab(t); setErr(null) }}>{label}
          {cnt > 0 && <span className="ln-count">{cnt}</span>}{bad > 0 && <span className="ln-bad">!</span>}</button>)}</div>
      <div className="ln-body">
        {tab === 'settle' ? <aside className="ln-side tk-side">
          <fieldset><legend>{L.tank}</legend>
            <label className="ln-inline">{L.d}<input className="num" value={d} onChange={x => { setD(x.target.value); setResS(null) }} inputMode="decimal" /></label>
            <label className="ln-inline">{L.h}<input className="num" value={h} onChange={x => { setH(x.target.value); setResS(null) }} inputMode="decimal" /></label>
            <label>{L.mat}<select value={mat} onChange={x => pickMat(x.target.value)}>{Object.keys(L.mats).map(m => <option key={m} value={m}>{L.mats[m]}</option>)}</select></label>
            <label className="ln-inline">{L.y}<input className="num" value={y} onChange={x => { setY(x.target.value); setMat('custom'); setResS(null) }} inputMode="decimal" /></label>
            <label className="ln-inline">{L.e}<input className="num" value={e} onChange={x => { setE(x.target.value); setResS(null) }} inputMode="decimal" /></label>
          </fieldset>
          <fieldset className="tk-plan"><legend>{L.plan}</legend>
            {plan ? <small>{L.planShell(plan.n, plan.spacing.toFixed(2))}</small> : <small className="muted">{L.needTank}</small>}
            <label className="ln-inline">{L.nPts}<input className="num" value={nPts} placeholder={String(plan?.n ?? 8)} onChange={x => setNPts(x.target.value)} inputMode="numeric" /></label>
            <label className="ln-inline">{L.start}<input className="num" value={start} onChange={x => setStart(x.target.value)} inputMode="decimal" /></label>
            <label className="ln-radio"><input type="radio" checked={cw} onChange={() => setCw(true)} />{L.cw}</label>
            <label className="ln-radio"><input type="radio" checked={!cw} onChange={() => setCw(false)} />{L.ccw}</label>
            <button type="button" className="small" onClick={generate}>{L.gen(nGen)}</button>
            <small className="muted">{L.genHint}</small>
          </fieldset>
          <fieldset><legend>{L.opt}</legend>
            <div className="ln-row"><span>{L.unit}</span><select value={unit} onChange={x => { setUnit(x.target.value as 'm' | 'mm'); setResS(null) }} aria-label={L.unit}><option value="m">m</option><option value="mm">mm</option></select></div>
            <label className="check"><input type="checkbox" checked={worst} onChange={x => { setWorst(x.target.checked); setResS(null) }} />{L.worst}</label>
          </fieldset>
        </aside> : <aside className="ln-side tk-side">
          <fieldset><legend>{L.tower}</legend>
            <label className="ln-inline">{L.dNom}<input className="num" value={tD} placeholder={L.auto} onChange={x => { setTD(x.target.value); setResT(null) }} inputMode="decimal" /></label>
            <label className="ln-inline">{L.hTower}<input className="num" value={tH} placeholder={L.auto} onChange={x => { setTH(x.target.value); setResT(null) }} inputMode="decimal" /></label>
            <label className="ln-inline">{L.baseZ}<input className="num" value={baseZ} placeholder={L.auto} onChange={x => { setBaseZ(x.target.value); setResT(null) }} inputMode="decimal" /></label>
          </fieldset>
          <fieldset><legend>{L.axes}</legend>
            <label className="ln-radio"><input type="radio" checked={xNorth} onChange={() => { setXNorth(true); setResT(null) }} />{L.xn}</label>
            <label className="ln-radio"><input type="radio" checked={!xNorth} onChange={() => { setXNorth(false); setResT(null) }} />{L.xe}</label>
          </fieldset>
          <fieldset><legend>{L.crit}</legend>
            {([['API653', L.c653], ['API650', L.c650], ['CUSTOM', L.cCustom]] as const).map(([k, l]) =>
              <label key={k} className="ln-radio"><input type="radio" checked={crit === k} onChange={() => { setCrit(k); setResT(null) }} />{l}</label>)}
            {crit === 'CUSTOM' && <label className="ln-inline">{L.customN}<input className="num" value={customN} onChange={x => { setCustomN(x.target.value); setResT(null) }} inputMode="numeric" /></label>}
          </fieldset>
          <fieldset><legend>{L.method}</legend>
            <select value={method} onChange={x => { setMethod(x.target.value); setResT(null) }} aria-label={L.method}>{METHODS.map(m => <option key={m} value={m}>{L.methods[m]}</option>)}</select>
            <small className="muted">{L.methodHint}</small>
          </fieldset>
        </aside>}
        <section className="ln-main">
          <p className="muted small">{tab === 'settle' ? L.hintSettle : L.hintTilt}</p>
          {tab === 'settle'
            ? <SheetGrid id="tks" lang={lang} cols={shellCols} rows={shell} setRows={r => { setShell(r); setResS(null) }} issues={parsed.is} minRows={16}
              example={[['S1', '0', '12.0012', '12.0000', ''], ['S2', '25.71', '11.9987', '12.0000', '']]} sheetHint={/lun|thanh|shell|diem/} />
            : <SheetGrid id="tkc" lang={lang} cols={coordCols} rows={coords} setRows={r => { setCoords(r); setResT(null) }} issues={parsed.ic} minRows={16}
              example={[['V1', 'P1', '2345678.1230', '567890.4560', '12.500'], ['V1', 'P2', '2345695.0210', '567897.4552', '12.501']]} sheetHint={/toa do|vong|coord|ring|nghieng/} />}
          <p className="muted small">💾 {L.draft}</p>
          <div className="tl-solve"><span className="muted small">{tx.rows(nData)}</span><button type="button" className="primary" disabled={busy || nData === 0 || nBad > 0} onClick={() => void solve()}>{busy ? L.solving : L.solve}</button></div>
          {err && <div className="alert err">{err}</div>}
        </section>
      </div>
    </div>
    {res && <div className="tl-panel">
      <div className="tl-ph"><h3>{tx.step3}</h3><span className="grow" /><CopyResult lang={lang} /><span className="muted small">{tx.export}</span>
        {['pdf', 'docx', 'xlsx'].map(f => <button key={f} type="button" className={f === 'pdf' ? 'primary small' : 'small'} disabled={busy} onClick={() => void exp(f)}
          title={f !== 'pdf' && !office ? tx.locked : undefined}>{f !== 'pdf' && !office ? '🔒 ' : '↓ '}{f === 'pdf' ? 'PDF' : f === 'docx' ? 'Word' : 'Excel'}</button>)}</div>
      {tab === 'settle' ? <SettleResult res={res} L={L} /> : <TiltResult res={res} L={L} />}
      <h4>{L.concl}</h4>
      <ul className="tl-notes">{res.conclusions.map((s: string) => <li key={s}>{s}</li>)}</ul>
      {res.warnings.length > 0 && <div className="ln-hints">{res.warnings.map((w: string) => <span key={w}>⚠ {w}</span>)}</div>}
      <p className="muted small">※ {tx.expert}</p>
    </div>}
  </div>
}

const f1 = (v: number | null | undefined) => v == null ? '—' : v.toFixed(1)
const rt = (v: number) => v > 1e-12 ? '1/' + Math.round(1 / v).toLocaleString() : '0'
const pm = (v: number, s: number | null | undefined, dp = 1) => s == null ? v.toFixed(dp) : `${v.toFixed(dp)} ± ${s.toFixed(dp)}`

function SettleResult({ res, L }: { res: any; L: TkDict }) {
  const mmRes = res.bySettlement
  const V = (m: number) => mmRes ? (m * 1000).toFixed(1) : m.toFixed(4)
  const c = res.cosine
  return <>
    <div className="tl-kpis">{([
      [L.kVerdict, L.verdict[res.verdict] ?? res.verdict, res.verdict === 'PASS' ? 'ok' : res.verdict === 'FAIL' ? 'err' : 'warn'],
      [L.kR2, c.removed.length ? `${c.r2All.toFixed(3)} → ${c.r2.toFixed(3)}` : c.r2.toFixed(3), c.valid ? 'ok' : 'warn'],
      [L.kSi, `${f1(res.maxAbsSiMm)} / ${f1(Math.min(...res.points.map((p: any) => p.smaxMm)))} mm`, res.shellOver ? 'err' : 'ok'],
      [L.kTilt, `${pm(c.ampM * 1000, c.sigmaAmpM == null ? null : c.sigmaAmpM * 1000)} mm · ${rt(c.tilt)} · ${c.lowDirDeg.toFixed(0)}°`, ''],
    ] as [string, string, string][]).map(([kk, v, cl]) => <div key={kk} className={'tl-kpi ' + cl}><span>{kk}</span><b>{v}</b></div>)}</div>
    <p className="small">{L.cos(mmRes ? `${(c.a0M * 1000).toFixed(1)} mm` : `${c.a0M.toFixed(4)} m`, (c.ampM * 1000).toFixed(1), c.lowDirDeg.toFixed(1), rt(c.tilt))}</p>
    <h4>{L.chart}</h4>
    <TankChart pts={res.points.map((p: any) => ({ a: p.angleDeg, v: mmRes ? p.valueM * 1000 : p.valueM, t: mmRes ? p.tiltM * 1000 : p.tiltM, x: p.removed, n: p.point }))}
      curve={(a: number) => { const v = c.a0M + c.bm * Math.cos(a * Math.PI / 180) + c.cm * Math.sin(a * Math.PI / 180); return mmRes ? v * 1000 : v }}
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
  </>
}

function TiltResult({ res, L }: { res: any; L: TkDict }) {
  const [sel, setSel] = useState(0)
  const ring = res.rings[Math.min(sel, res.rings.length - 1)]
  const ax = res.axis
  const sig = (b: boolean | null) => b == null ? '—' : b ? L.sigYes : L.sigNo
  return <>
    <div className="tl-kpis">{([
      [L.kVerdict, L.verdict[res.verdict] ?? res.verdict, res.verdict === 'PASS' ? 'ok' : res.verdict === 'FAIL' ? 'err' : 'warn'],
      ...(ax ? [[L.kAxis, `${rt(ax.ratio)} · ${ax.dirDeg.toFixed(0)}°`, ''], [L.kTop, `${f1(ax.topOffsetMm)} / ${f1(res.limitMm)} mm`, ax.ok ? 'ok' : 'err']] : []),
      ...(res.maxLineResMm != null ? [[L.kBow, `${f1(res.maxLineResMm)} mm`, '']] : []),
      [L.kBulge, `+${f1(res.maxOutMm)} / ${f1(res.maxInMm)} mm`, res.ringOver ? 'err' : 'ok'],
      ...(res.maxOvalMm != null ? [[L.kOval, `${f1(res.maxOvalMm)} mm`, '']] : []),
      [L.kFlag, String(res.flagged), res.flagged ? 'warn' : 'ok'],
    ] as [string, string, string][]).map(([kk, v, cl]) => <div key={kk} className={'tl-kpi ' + cl}><span>{kk}</span><b>{v}</b></div>)}</div>
    {ax && <p className="small">{L.axisTxt(rt(ax.ratio), pm(ax.dirDeg, ax.sigmaDirDeg, 1), pm(ax.topOffsetMm, ax.sigmaTopMm, 1), f1(res.limitMm))}</p>}
    {res.axisMethods.length > 0 && <><h4>{L.tAxis}</h4>
      <div className="scroll"><table className="grid small"><thead><tr><th>{L.method}</th><th>{L.data}</th><th className="num">{L.ratio}</th><th className="num">mm/m</th><th className="num">{L.azim}</th>
        <th className="num">{L.top}</th><th>{L.chi}</th><th /></tr></thead>
        <tbody>{res.axisMethods.map((a: any) => <tr key={a.method}><td>{L.methods[a.method] ?? a.method}</td><td>{a.method === 'JOINT' ? L.nPoints(a.n) : L.nRings(a.n)}</td>
          <td className="num mono">{rt(a.ratio)}</td><td className="num mono">{pm(a.ratio * 1000, a.sigmaRatio == null ? null : a.sigmaRatio * 1000, 3)}</td>
          <td className="num mono">{pm(a.dirDeg, a.sigmaDirDeg, 1)}</td><td className="num mono">{pm(a.topOffsetMm, a.sigmaTopMm, 1)}</td><td>{sig(a.significant)}</td>
          <td><span className={'tag ' + (a.ok ? 'ok' : 'err')}>{a.ok ? L.ok : L.over}</span></td></tr>)}</tbody></table></div></>}
    <h4>{L.tRings}</h4>
    <div className="scroll"><table className="grid small"><thead><tr><th>{L.ring}</th><th className="num">Z (m)</th><th className="num">n</th><th className="num">Xc (m)</th><th className="num">Yc (m)</th>
      <th className="num">R (m)</th><th className="num">σXc/σYc/σR (mm)</th><th className="num">{L.cOff}</th><th className="num">{L.azim}</th><th className="num">{L.offAxis}</th>
      <th className="num">{L.oval}</th><th className="num">{L.bulge}</th><th className="num">{L.dent}</th><th className="num">{L.tol}</th><th /></tr></thead>
      <tbody>{res.rings.map((r: any, i: number) => <tr key={r.index} className={i === sel ? 'sel' : ''} onClick={() => setSel(i)} style={{ cursor: 'pointer' }}>
        <td className="mono">{r.name}</td><td className="num mono">{r.zm.toFixed(3)}</td><td className="num mono">{r.n}</td><td className="num mono">{r.xcM.toFixed(4)}</td><td className="num mono">{r.ycM.toFixed(4)}</td>
        <td className="num mono">{r.rm.toFixed(4)}</td><td className="num mono">{r.sigmaXcMm == null ? '—' : `${f1(r.sigmaXcMm)}/${f1(r.sigmaYcMm)}/${f1(r.sigmaRMm)}`}</td>
        <td className="num mono">{f1(r.offMm)}</td><td className="num mono">{r.offMm > 0.05 ? r.offDirDeg.toFixed(0) : '—'}</td><td className="num mono">{f1(r.lineResMm)}</td>
        <td className="num mono">{f1(r.ovalMm)}</td><td className="num mono">+{f1(r.maxOutMm)}</td><td className="num mono">{f1(r.maxInMm)}</td><td className="num mono">±{r.tolMm}</td>
        <td><span className={'tag ' + (r.ok ? 'ok' : 'err')}>{r.ok ? L.ok : L.over}</span></td></tr>)}</tbody></table></div>
    <div className="tk-two">
      <div><h4>{L.chartPlan}</h4><CentreTrack rings={res.rings} limit={res.limitMm} /><p className="muted small">{L.planHint}</p></div>
      <div><h4>{L.chartRing}</h4><RingPlan rings={res.rings} /><p className="muted small">{L.ringHint}</p></div>
    </div>
    <h4>{L.chartMap}</h4><DevMap rings={res.rings} /><p className="muted small">{L.mapHint}</p>
    <h4>{L.detail}: <select value={sel} onChange={x => setSel(Number(x.target.value))} aria-label={L.detail}>{res.rings.map((r: any, i: number) => <option key={r.index} value={i}>{`${r.name} · Z ${r.zm.toFixed(2)} m`}</option>)}</select></h4>
    <p className="small muted">{L.tMethods}</p>
    <div className="scroll"><table className="grid small"><thead><tr><th>{L.method}</th><th className="num">Xc (m)</th><th className="num">Yc (m)</th><th className="num">R (m)</th><th className="num">{L.rms}</th>
      <th className="num">{L.dC}</th><th className="num">{L.dR}</th></tr></thead>
      <tbody>{ring.methods.map((m: any) => <tr key={m.method} className={m.method === res.method ? 'sel' : ''}><td>{L.methods[m.method] ?? m.method}{m.method === res.method ? ' ★' : ''}</td>
        <td className="num mono">{m.xcM.toFixed(4)}</td><td className="num mono">{m.ycM.toFixed(4)}</td><td className="num mono">{m.rm.toFixed(4)}</td><td className="num mono">{m.rmsMm.toFixed(2)}</td>
        <td className="num mono">{m.dCenterMm.toFixed(2)}</td><td className="num mono">{m.drMm.toFixed(2)}</td></tr>)}</tbody></table></div>
    <p className="small muted">{L.tPts}</p>
    <div className="scroll"><table className="grid small"><thead><tr><th>{L.pt}</th><th className="num">{L.azim}</th><th className="num">ρ (m)</th><th className="num">{L.dev}</th><th className="num">{L.devNom}</th>
      <th className="num">{L.local}</th><th className="num">{L.std}</th><th className="num">{L.w}</th><th /></tr></thead>
      <tbody>{[...ring.points].sort((a: any, b: any) => a.azDeg - b.azDeg).map((p: any) => <tr key={p.point}><td className="mono">{p.point}</td><td className="num mono">{p.azDeg.toFixed(1)}</td>
        <td className="num mono">{p.radiusM.toFixed(4)}</td><td className={'num mono' + (p.ok ? '' : ' err-text')}><b>{p.devMm.toFixed(1)}</b></td><td className="num mono">{f1(p.devNomMm)}</td>
        <td className="num mono">{f1(p.localMm)}</td><td className="num mono">{p.stdRes == null ? '—' : p.stdRes.toFixed(2)}</td><td className="num mono">{p.weight == null ? '—' : p.weight.toFixed(2)}</td>
        <td>{p.flag ? <span className="tag warn">{L.recheck}</span> : <span className={'tag ' + (p.ok ? 'ok' : 'err')}>{p.ok ? L.ok : L.over}</span>}</td></tr>)}</tbody></table></div>
  </>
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

const RING_COL = ['#1f6fd1', '#d14f1f', '#2a9d4b', '#8a4fd1', '#c9a20f', '#0f9bb3', '#b0306a', '#556b2f']
/** Phương vị (0° Bắc ở trên, theo chiều kim đồng hồ) → tọa độ màn hình. */
const polar = (cx: number, cy: number, a: number, rr: number) => { const t = a * Math.PI / 180; return [cx + rr * Math.sin(t), cy - rr * Math.cos(t)] }

/** Mặt bằng tâm các vòng so với tâm vòng thấp nhất (mm): đường nối từ chân lên đỉnh, vòng giới hạn đỉnh lệch. */
function CentreTrack({ rings, limit }: { rings: any[]; limit: number }) {
  const S = 300, c = S / 2
  const off = rings.map(r => ({ n: r.name, a: r.offDirDeg, d: r.offMm }))
  const mx = Math.max(limit, ...off.map(o => o.d), 1) * 1.15
  const k = (S * 0.42) / mx
  const pts = off.map(o => polar(c, c, o.a, o.d * k))
  return <div className="ds-chart"><svg viewBox={`0 0 ${S} ${S}`} className="tk-chart" style={{ maxWidth: 360 }} role="img">
    <circle cx={c} cy={c} r={limit * k} fill="none" className="tk-lim" />
    <line x1={c} x2={c} y1={8} y2={S - 8} className="tk-grid" /><line y1={c} y2={c} x1={8} x2={S - 8} className="tk-grid" />
    {[0, 90, 180, 270].map(a => { const [x, y] = polar(c, c, a, S * 0.47); return <text key={a} x={x} y={y + 4} textAnchor="middle" className="tk-ax">{a}°</text> })}
    <polyline points={pts.map(p => p.join(',')).join(' ')} fill="none" stroke="#1d4f91" strokeWidth={1.6} />
    {pts.map((p, i) => <g key={off[i].n}><circle cx={p[0]} cy={p[1]} r={3.2} fill={RING_COL[i % RING_COL.length]}><title>{`${off[i].n}: ${off[i].d.toFixed(1)} mm · ${off[i].a.toFixed(0)}°`}</title></circle>
      <text x={p[0] + 5} y={p[1] - 4} className="tk-ax">{off[i].n}</text></g>)}
    <text x={S - 8} y={S - 8} textAnchor="end" className="tk-ax">{`${Math.round(mx)} mm`}</text>
  </svg></div>
}

/** Mặt bằng hình dạng các vòng: độ lệch hướng kính (so với vòng tròn khớp) phóng đại sao cho lớn nhất ≈ 12 % bán kính vẽ. */
function RingPlan({ rings }: { rings: any[] }) {
  const S = 300, c = S / 2, R0 = S * 0.34
  const mx = Math.max(1, ...rings.flatMap(r => r.points.map((p: any) => Math.abs(p.devMm))))
  const k = R0 * 0.14 / mx
  const P = (a: number, d: number) => polar(c, c, a, R0 + d * k)
  return <div className="ds-chart"><svg viewBox={`0 0 ${S} ${S}`} className="tk-chart" style={{ maxWidth: 360 }} role="img">
    <circle cx={c} cy={c} r={R0} fill="none" className="tk-grid" />
    {[0, 90, 180, 270].map(a => { const [x, y] = polar(c, c, a, S * 0.47); return <text key={a} x={x} y={y + 4} textAnchor="middle" className="tk-ax">{a}°</text> })}
    {rings.map((r, i) => { const pts = [...r.points].sort((p: any, q: any) => p.azDeg - q.azDeg); const xy = [...pts, pts[0]].map((p: any) => P(p.azDeg, p.devMm).join(',')).join(' ')
      return <g key={r.index}><polyline points={xy} fill="none" stroke={RING_COL[i % RING_COL.length]} strokeWidth={1.5} />
        {pts.map((p: any) => { const [x, y] = P(p.azDeg, p.devMm); return <circle key={p.point} cx={x} cy={y} r={p.flag ? 3.6 : 2.2} fill={p.flag ? '#d0312d' : RING_COL[i % RING_COL.length]}><title>{`${r.name}/${p.point}: ${p.azDeg.toFixed(1)}° · ${p.devMm.toFixed(1)} mm`}</title></circle> })}</g> })}
  </svg>
    <div className="ds-leg">{rings.map((r, i) => <span key={r.index}><i style={{ background: RING_COL[i % RING_COL.length] }} />{`${r.name} · ${r.zm.toFixed(2)} m`}</span>)}<span className="muted">× {k.toFixed(0)}</span></div></div>
}

/** Bản đồ lồi lõm trải phẳng: hàng = vòng (cao nhất ở trên), cột = cung phương vị; màu phân kỳ theo tỉ lệ độ lệch / dung sai. */
function DevMap({ rings }: { rings: any[] }) {
  const counts = rings.map(r => r.n).sort((a, b) => a - b)
  const ns = Math.min(36, Math.max(8, counts[Math.floor(counts.length / 2)] ?? 8)), step = 360 / ns
  const da = (a: number, b: number) => Math.abs(((a - b) % 360 + 540) % 360 - 180)
  const col = (v: number, tol: number) => {
    const x = Math.abs(v) / tol; if (x > 1) return '#f2a39a'
    const neg = ['#f3f7fd', '#dce8f8', '#bfd5f2', '#9dbfea'], pos = ['#fdf6ee', '#fbe5cc', '#f8d1a6', '#f4ba7c']
    const i = Math.min(3, Math.floor(x * 4)); return v < 0 ? neg[i] : pos[i]
  }
  const desc = [...rings].sort((a, b) => b.zm - a.zm)
  const cw = 46, ch = 26, lw = 92, W = lw + ns * cw, Hh = 20 + desc.length * ch
  return <div className="scroll"><svg viewBox={`0 0 ${W} ${Hh}`} style={{ minWidth: Math.min(W, 900), width: '100%' }} role="img">
    {Array.from({ length: ns }, (_, j) => <text key={j} x={lw + j * cw + cw / 2} y={13} textAnchor="middle" className="tk-ax">{Math.round(j * step)}°</text>)}
    {desc.map((r, i) => <g key={r.index}>
      <text x={lw - 6} y={20 + i * ch + ch / 2 + 4} textAnchor="end" className="tk-ax">{`${r.name} · ${r.zm.toFixed(1)}`}</text>
      {Array.from({ length: ns }, (_, j) => {
        const mid = j * step
        const p = r.points.filter((q: any) => da(q.azDeg, mid) <= step / 2).sort((a: any, b: any) => da(a.azDeg, mid) - da(b.azDeg, mid))[0]
        return <g key={j}><rect x={lw + j * cw} y={20 + i * ch} width={cw - 1} height={ch - 1} fill={p ? col(p.devMm, p.tolMm) : 'transparent'} stroke="var(--line, #ddd)" strokeWidth={0.5} />
          {p && <text x={lw + j * cw + cw / 2} y={20 + i * ch + ch / 2 + 4} textAnchor="middle" className="tk-ax" style={{ fontWeight: p.flag ? 700 : 400 }}>{p.devMm.toFixed(1)}<title>{`${r.name}/${p.point}: ${p.azDeg.toFixed(1)}°`}</title></text>}</g>
      })}</g>)}
  </svg></div>
}
