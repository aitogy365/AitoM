import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { Ico, NumField, type Tip } from '../ui'
import { Where } from '../assist'
import { sha256File, Sha256 } from './sha256'
import { pal } from '../palette'

/**
 * AitoGeoConvert R02 (chủ dự án 29/11/2026 – "lập trình module mới và để vào phần Tools").
 * MỘT màn hình (UX-001): 1 Chọn tệp → 2 Hệ tọa độ → 3 Hình học & cao độ → 4 Xem trước → 5 Chuyển đổi → 6 Tải xuống.
 * Không tự đoán hệ tọa độ (FR-004); mục chưa chắc chắn phải xác nhận trước khi chạy. Dùng tài khoản AitoMonitoring (FR-001), không đăng nhập riêng.
 * Tệp có từ điển vi/en riêng (khai trong scripts/kiem-chuyen-ngu.mjs).
 */
type Lang = 'vi' | 'en'
const L = {
  vi: {
    login: 'Đăng nhập AitoMonitoring để dùng AitoGeoConvert – tệp được lưu tạm theo dự án và tự xóa sau thời hạn.', loginBtn: 'Đăng nhập',
    project: 'Dự án', s1: 'Chọn tệp', s2: 'Hệ tọa độ', s3: 'Hình học & cao độ', s4: 'Xem trước', s5: 'Chuyển đổi', s6: 'Tải xuống',
    drop: 'Kéo thả tệp vào đây hoặc', pick: 'Chọn tệp', pickDir: 'Chọn cả thư mục', accept: 'DWG · DXF · KML · KMZ · Excel (XLSX) · CSV · TXT – tối đa',
    name: 'Tệp', dir: 'Thư mục', fmt: 'Định dạng', size: 'Dung lượng', state: 'Trạng thái', remove: 'Bỏ', resume: 'Tải tiếp',
    hashing: 'Đang tính SHA-256', uploading: 'Đang tải lên', inspecting: 'Đang kiểm tra', ready: 'Đã kiểm tra', rejected: 'Bị từ chối', failed: 'Lỗi',
    mode: 'Cách chuyển', mRigid: 'Dời – xoay', mRigidSub: 'Phép cứng: giữ nguyên khoảng cách và góc (hệ giả định → hệ công trình…)',
    mSim: 'Dời – xoay – tỷ lệ', mSimSub: 'Phép đồng dạng: thêm hệ số tỷ lệ đồng nhất', mCrs: 'Chuyển hệ tọa độ', mCrsSub: 'VN-2000 ↔ WGS 84, UTM, múi 3°/6°, kinh tuyến trục tùy chỉnh',
    src: 'Hệ tọa độ nguồn', dst: 'Hệ tọa độ đích', choose: '— chọn theo hồ sơ —', custom: 'Tùy chỉnh kinh tuyến trục…', base: 'Datum', cm: 'Kinh tuyến trục L0', k0: 'Hệ số k0', fe: 'False Easting', fn: 'False Northing',
    tm3: 'TM-3 (k0 = 0,9999)', tm6: 'TM-6 / UTM (k0 = 0,9996)', datumOp: 'Phép chuyển datum', resultCrs: 'Hệ của tọa độ kết quả (để xuất KML / kinh-vĩ độ)', none: 'Không xác định',
    params: 'Nhập tham số', fit: 'Tính từ cặp điểm', ox: 'Tâm quay E', oy: 'Tâm quay N', tx: 'Dời ΔE', ty: 'Dời ΔN', rot: 'Góc quay', ccw: 'Ngược chiều kim đồng hồ (+)', cw: 'Theo chiều kim đồng hồ (+)', scale: 'Tỷ lệ',
    ctrl: 'Điểm khống chế (xác định tham số)', chk: 'Điểm kiểm tra ĐỘC LẬP (không tham gia xác định)', pasteHint: 'Dán từ Excel: Tên · E · N · E mới · N mới (mỗi dòng một điểm)',
    fitRes: 'Kết quả tính thử', rmsC: 'Sai số khống chế (RMS)', rmsK: 'Sai số điểm kiểm tra (RMS)', theta: 'Góc', unitDrawing: 'đơn vị bản vẽ',
    crsInfo: 'Định nghĩa đầy đủ', datum: 'Datum', ellps: 'Ellipsoid', proj: 'Phép chiếu', srcParam: 'Nguồn tham số', verified: 'Kiểm chứng',
    du: 'Đơn vị bản vẽ nguồn', duAuto: 'Theo bản vẽ (INSUNITS)', tol: 'Dung sai hình học', pol: 'Đối tượng không chuyển được', polBlock: 'Dừng tác vụ (mặc định – không bỏ âm thầm)', polSkip: 'Bỏ qua và liệt kê trong báo cáo', polApprox: 'Xấp xỉ và liệt kê trong báo cáo',
    elev: 'Cao độ Z', elevKeep: 'Giữ nguyên Z (không đổi cao độ)', elevDrop: 'Bỏ Z ở đầu ra KML/bảng', alt: 'KML altitudeMode', altClamp: 'clampToGround (bám mặt đất)', altAbs: 'absolute (cao độ tuyệt đối)', vdatum: 'Hệ cao độ',
    labels: 'Ghi nhãn tên điểm khi tạo DWG', texts: 'Xuất chữ (TEXT/MTEXT) thành điểm', blocks: 'Xuất khối (INSERT) thành điểm kèm thuộc tính', lonlat: 'Thêm cột kinh độ/vĩ độ WGS 84', tdu: 'Đơn vị DWG tạo mới',
    tbl: 'Đọc bảng', sheet: 'Trang tính', hdr: 'Dòng tiêu đề', delim: 'Dấu phân cách', dec: 'Dấu thập phân', enc: 'Mã chữ', colId: 'Cột tên điểm', colE: 'Cột Đông (E – hồ sơ VN gọi là Y)', colN: 'Cột Bắc (N – hồ sơ VN gọi là X)', colZ: 'Cột cao độ', reread: 'Đọc lại bảng',
    prevFile: 'Tệp xem trước', layers: 'Lớp', inv: 'Kiểm kê', hints: 'Gợi ý (không tự gán)', warns: 'Cảnh báo khi đọc', before: 'Trước', after: 'Sau', overlay: 'Chồng trước/sau',
    outs: 'Định dạng đầu ra', run: 'Kiểm tra & chuyển đổi', rerun: 'Chạy lại với thiết lập mới', confirmT: 'Cần bạn xác nhận trước khi chạy', mustFix: 'Phải sửa', iConfirm: 'Tôi xác nhận', confirmRun: 'Xác nhận và chạy',
    cancel: 'Hủy tác vụ', stages: ['Đọc', 'Biến đổi', 'Ghi', 'Xác minh', 'Đóng gói'], job: 'Tác vụ',
    assets: 'Kết quả', dl: 'Tải', report: 'Xem báo cáo', verifyT: 'Kiểm chứng', projChk: 'Đối chứng PROJ', pts: 'điểm', maxErr: 'Sai lệch vị trí lớn nhất', reopened: 'DWG mở lại được',
    issues: 'Lỗi và cảnh báo', code: 'Mã', level: 'Mức', where: 'Đối tượng', fix: 'Khắc phục', history: 'Tác vụ gần đây', expires: 'Tự xóa lúc',
    tips: { file: 'Chọn tệp cần chuyển (kéo thả được cả thư mục).', wait: 'Chờ tải lên và kiểm tra tệp xong.', src: 'Chọn hệ tọa độ NGUỒN theo hồ sơ – hệ thống không tự đoán.', dst: 'Chọn hệ tọa độ ĐÍCH.',
      out: 'Chọn định dạng đầu ra.', fitPts: 'Nhập ít nhất 2 điểm khống chế và 1 điểm kiểm tra độc lập.', go: 'Đủ thông tin – bấm “Kiểm tra & chuyển đổi”.', confirm: 'Đọc và xác nhận các mục cảnh báo.', done: 'Xong – tải kết quả và báo cáo ở bước 6.' },
    noPreview: 'Chưa có dữ liệu xem trước.', truncated: 'Đã lược bớt để xem nhanh – tệp kết quả đầy đủ.', limitNote: 'Giới hạn hiện tại do hạ tầng VPS kiểm thử; mục tiêu 1–5 GB của đặc tả chưa được đo kiểm chứng.',
  },
  en: {
    login: 'Sign in to AitoMonitoring to use AitoGeoConvert – files are stored temporarily per project and deleted automatically.', loginBtn: 'Sign in',
    project: 'Project', s1: 'Choose files', s2: 'Coordinate systems', s3: 'Geometry & height', s4: 'Preview', s5: 'Convert', s6: 'Download',
    drop: 'Drop files here or', pick: 'Choose files', pickDir: 'Choose a folder', accept: 'DWG · DXF · KML · KMZ · Excel (XLSX) · CSV · TXT – up to',
    name: 'File', dir: 'Folder', fmt: 'Format', size: 'Size', state: 'Status', remove: 'Remove', resume: 'Resume',
    hashing: 'Computing SHA-256', uploading: 'Uploading', inspecting: 'Inspecting', ready: 'Inspected', rejected: 'Rejected', failed: 'Error',
    mode: 'Method', mRigid: 'Move – rotate', mRigidSub: 'Rigid: distances and angles preserved (local grid → site grid…)',
    mSim: 'Move – rotate – scale', mSimSub: 'Similarity: adds a uniform scale', mCrs: 'Change CRS', mCrsSub: 'VN-2000 ↔ WGS 84, UTM, 3°/6° zones, custom central meridian',
    src: 'Source CRS', dst: 'Target CRS', choose: '— choose from the record —', custom: 'Custom central meridian…', base: 'Datum', cm: 'Central meridian L0', k0: 'Scale k0', fe: 'False Easting', fn: 'False Northing',
    tm3: 'TM-3 (k0 = 0.9999)', tm6: 'TM-6 / UTM (k0 = 0.9996)', datumOp: 'Datum transformation', resultCrs: 'CRS of the result (for KML / lon-lat)', none: 'Undefined',
    params: 'Enter parameters', fit: 'Compute from point pairs', ox: 'Pivot E', oy: 'Pivot N', tx: 'Shift ΔE', ty: 'Shift ΔN', rot: 'Rotation', ccw: 'Counter-clockwise (+)', cw: 'Clockwise (+)', scale: 'Scale',
    ctrl: 'Control points (determine parameters)', chk: 'INDEPENDENT check points (not used to determine)', pasteHint: 'Paste from Excel: Name · E · N · new E · new N (one point per line)',
    fitRes: 'Trial result', rmsC: 'Control residual (RMS)', rmsK: 'Check-point residual (RMS)', theta: 'Angle', unitDrawing: 'drawing units',
    crsInfo: 'Full definition', datum: 'Datum', ellps: 'Ellipsoid', proj: 'Projection', srcParam: 'Parameter source', verified: 'Verification',
    du: 'Source drawing unit', duAuto: 'From drawing (INSUNITS)', tol: 'Geometry tolerance', pol: 'Objects that cannot be converted', polBlock: 'Stop the job (default – never silently drop)', polSkip: 'Skip and list in the report', polApprox: 'Approximate and list in the report',
    elev: 'Height Z', elevKeep: 'Keep Z unchanged (no height change)', elevDrop: 'Drop Z in KML/table outputs', alt: 'KML altitudeMode', altClamp: 'clampToGround', altAbs: 'absolute', vdatum: 'Vertical datum',
    labels: 'Label point names when creating DWG', texts: 'Export TEXT/MTEXT as points', blocks: 'Export blocks (INSERT) as points with attributes', lonlat: 'Add WGS 84 lon/lat columns', tdu: 'Unit of new DWG',
    tbl: 'Table reading', sheet: 'Sheet', hdr: 'Header row', delim: 'Delimiter', dec: 'Decimal mark', enc: 'Encoding', colId: 'Point name column', colE: 'Easting column (E)', colN: 'Northing column (N)', colZ: 'Height column', reread: 'Re-read table',
    prevFile: 'Preview file', layers: 'Layers', inv: 'Inventory', hints: 'Hints (never auto-assigned)', warns: 'Read warnings', before: 'Before', after: 'After', overlay: 'Overlay before/after',
    outs: 'Output formats', run: 'Check & convert', rerun: 'Run again with new settings', confirmT: 'Please confirm before running', mustFix: 'Must fix', iConfirm: 'I confirm', confirmRun: 'Confirm and run',
    cancel: 'Cancel job', stages: ['Read', 'Transform', 'Write', 'Verify', 'Package'], job: 'Job',
    assets: 'Results', dl: 'Download', report: 'View report', verifyT: 'Verification', projChk: 'PROJ cross-check', pts: 'points', maxErr: 'Max position error', reopened: 'DWG reopens',
    issues: 'Errors and warnings', code: 'Code', level: 'Level', where: 'Object', fix: 'Fix', history: 'Recent jobs', expires: 'Deleted at',
    tips: { file: 'Choose files to convert (folders can be dropped).', wait: 'Wait for upload and inspection to finish.', src: 'Choose the SOURCE CRS from the record – never guessed.', dst: 'Choose the TARGET CRS.',
      out: 'Choose output formats.', fitPts: 'Enter at least 2 control points and 1 independent check point.', go: 'All set – press “Check & convert”.', confirm: 'Read and confirm the warnings.', done: 'Done – download results and the report in step 6.' },
    noPreview: 'No preview yet.', truncated: 'Simplified for quick view – result files are complete.', limitNote: 'Current limit set by the test VPS; the 1–5 GB target of the spec has not been measured.',
  },
}
type T = typeof L.vi

// ---------------------------------------------------------------- kiểu dữ liệu API
interface Crs { id: string; name: string; datum: string; projection: string; centralMeridian: number | null; scaleFactor: number | null; falseEasting: number | null; falseNorthing: number | null
  axisOrder: string; linearUnit: string; parameterSource: string; verifiedStatus: string; supported: boolean; reason: string | null; proj4: string | null }
interface DatumOp { id: string; name: string; datum: string; default: boolean; accuracyM: number; areaOfUse: string; note: string }
interface Catalog { crs: Crs[]; datumOperations: DatumOp[]; datumSource: string }
interface FileRow { key: string; file?: File; name: string; dir: string | null; size: number; format: string; fileId?: string; state: 'hash' | 'up' | 'inspect' | 'ready' | 'rejected' | 'failed'
  progress: number; error?: string; meta?: Record<string, unknown> }
interface Check { code: string; message: string; blocking: boolean; fileId?: string | null; fix?: string | null }
interface Job { jobId: string; status: string; stage: string | null; progress: number; progressNote: string | null; confirmations: { checks: Check[]; confirmed: string[] } | null
  errors: { code: string; messageVi: string; file?: string }[] | null; warnings: { code: string; severity: string; message: string; handle?: string; entityType?: string; layer?: string; fix?: string }[] | null
  verification: { file: string; verification: Record<string, unknown> }[] | null; counts: Record<string, number> | null; createdAt: string; expiresAt: string; fileIds: string[]; cancelRequested: boolean }
interface Asset { assetId: string; name: string; format: string; size: number; sha256: string; kind: string; downloadUrl: string }
interface Preview { ready: boolean; space?: string; bbox?: number[]; layers?: string[]; features?: { l: number; k: string; c: number[]; n?: string }[]; truncated?: boolean; dropped?: number }

const H = { Accept: 'application/json', 'X-Aito-Csrf': '1' }
async function j<R>(method: string, url: string, body?: unknown): Promise<R> {
  const r = await fetch(url, { method, credentials: 'same-origin', headers: body === undefined ? H : { ...H, 'Content-Type': 'application/json' }, body: body === undefined ? undefined : JSON.stringify(body) })
  const text = await r.text(); const data = text ? JSON.parse(text) : undefined
  if (!r.ok) { const e = new Error(data?.messageVi ?? data?.detail ?? r.statusText) as Error & { status: number; code: string; details: unknown }; e.status = r.status; e.code = data?.code ?? ''; e.details = data?.details; throw e }
  return data as R
}
const INPUTS = ['dwg', 'dxf', 'kml', 'kmz', 'csv', 'txt', 'xlsx']
const fmtOf = (n: string) => { const e = n.split('.').pop()?.toLowerCase() ?? ''; return INPUTS.includes(e) ? e : '' }
const allowed = (f: string) => f === 'dwg' || f === 'dxf' ? ['dwg', 'dxf', 'kml', 'kmz', 'csv', 'xlsx'] : f === 'kml' || f === 'kmz' ? ['dwg', 'dxf', 'csv', 'xlsx'] : ['csv', 'xlsx', 'kml', 'kmz', 'dwg', 'dxf']
const mb = (b: number) => b >= 1048576 ? `${(b / 1048576).toFixed(1)} MB` : `${Math.max(1, Math.round(b / 1024))} KB`
const n = (s: string) => { const v = Number(s.replace(',', '.')); return Number.isFinite(v) ? v : 0 }
interface Pair { id: string; x: number; y: number; xt: number; yt: number }
const parsePairs = (s: string): Pair[] => s.split(/\r?\n/).map(l => l.trim().split(/[\t;,]+|\s{2,}|\s(?=-?\d)/)).filter(p => p.length >= 5)
  .map(p => ({ id: p[0], x: n(p[1]), y: n(p[2]), xt: n(p[3]), yt: n(p[4]) })).filter(p => p.x || p.y)

/** Tính thử tham số (cùng công thức máy chủ – Procrustes); máy chủ vẫn là nơi quyết định. */
function fitPreview(ctrl: Pair[], chk: Pair[], sim: boolean) {
  if (ctrl.length < 2) return null
  const cx = ctrl.reduce((a, p) => a + p.x, 0) / ctrl.length, cy = ctrl.reduce((a, p) => a + p.y, 0) / ctrl.length
  const tx = ctrl.reduce((a, p) => a + p.xt, 0) / ctrl.length, ty = ctrl.reduce((a, p) => a + p.yt, 0) / ctrl.length
  let sxx = 0, sxy = 0, ss = 0
  for (const p of ctrl) { const ax = p.x - cx, ay = p.y - cy, bx = p.xt - tx, by = p.yt - ty; sxx += ax * bx + ay * by; sxy += ax * by - ay * bx; ss += ax * ax + ay * ay }
  if (ss < 1e-12) return null
  const th = Math.atan2(sxy, sxx), s = sim ? Math.hypot(sxx, sxy) / ss : 1, c = Math.cos(th) * s, si = Math.sin(th) * s
  const res = (p: Pair) => { const qx = tx + c * (p.x - cx) - si * (p.y - cy), qy = ty + si * (p.x - cx) + c * (p.y - cy); return Math.hypot(p.xt - qx, p.yt - qy) }
  const red = 2 * ctrl.length - (sim ? 4 : 3)
  const rc = red > 0 ? Math.sqrt(ctrl.reduce((a, p) => a + res(p) ** 2, 0) / red) : 0
  const rk = chk.length ? Math.sqrt(chk.reduce((a, p) => a + res(p) ** 2, 0) / chk.length) : null
  return { theta: th * 180 / Math.PI, scale: s, rmsC: rc, rmsK: rk, ctrl: ctrl.map(p => ({ id: p.id, d: res(p) })), chk: chk.map(p => ({ id: p.id, d: res(p) })) }
}

// ---------------------------------------------------------------- vẽ xem trước (canvas, kéo/cuộn để xem)
function PreviewCanvas({ data, other, overlay, hidden }: { data: Preview | null; other?: Preview | null; overlay?: boolean; hidden: Set<number> }) {
  const ref = useRef<HTMLCanvasElement>(null)
  const [view, setView] = useState<{ cx: number; cy: number; k: number } | null>(null)
  const drag = useRef<{ x: number; y: number } | null>(null)
  const sets = useMemo(() => [data, overlay ? other : null].filter((x): x is Preview => !!x?.ready && !!x.bbox), [data, other, overlay])
  useEffect(() => { setView(null) }, [data])
  useEffect(() => {
    const cv = ref.current; if (!cv) return
    const w = cv.clientWidth, h = cv.clientHeight, dpr = window.devicePixelRatio || 1
    cv.width = w * dpr; cv.height = h * dpr
    const g = cv.getContext('2d')!; g.setTransform(dpr, 0, 0, dpr, 0, 0); g.clearRect(0, 0, w, h)
    if (!sets.length) return
    const bb = sets.reduce((a, s) => [Math.min(a[0], s.bbox![0]), Math.min(a[1], s.bbox![1]), Math.max(a[2], s.bbox![2]), Math.max(a[3], s.bbox![3])], [Infinity, Infinity, -Infinity, -Infinity])
    const geo = sets[0].space === 'lonlat'
    const kx = geo ? Math.cos(((bb[1] + bb[3]) / 2) * Math.PI / 180) : 1
    const v = view ?? { cx: (bb[0] + bb[2]) / 2, cy: (bb[1] + bb[3]) / 2, k: 0.92 * Math.min(w / Math.max(1e-9, (bb[2] - bb[0]) * kx), h / Math.max(1e-9, bb[3] - bb[1])) }
    const X = (x: number) => w / 2 + (x - v.cx) * v.k * kx, Y = (y: number) => h / 2 - (y - v.cy) * v.k
    sets.forEach((s, si) => {
      const col = si === 0 && overlay ? pal().draft : pal().cluster
      g.strokeStyle = col; g.fillStyle = col; g.lineWidth = 1
      for (const f of s.features ?? []) {
        if (si === 0 && hidden.has(f.l)) continue
        const c = f.c
        if (f.k === 'P') { g.fillRect(X(c[0]) - 1.5, Y(c[1]) - 1.5, 3, 3); continue }
        g.beginPath(); g.moveTo(X(c[0]), Y(c[1]))
        for (let i = 2; i + 1 < c.length; i += 2) g.lineTo(X(c[i]), Y(c[i + 1]))
        g.stroke()
      }
    })
  }, [sets, view, hidden, overlay])
  const zoom = (e: React.WheelEvent) => {
    if (!sets.length) return
    const bb = sets[0].bbox!, cv = ref.current!, w = cv.clientWidth, h = cv.clientHeight
    const v = view ?? { cx: (bb[0] + bb[2]) / 2, cy: (bb[1] + bb[3]) / 2, k: 0.92 * Math.min(w / Math.max(1e-9, bb[2] - bb[0]), h / Math.max(1e-9, bb[3] - bb[1])) }
    setView({ ...v, k: v.k * (e.deltaY < 0 ? 1.25 : 0.8) })
  }
  return <canvas ref={ref} className="gc-canvas" onWheel={zoom}
    onMouseDown={e => { drag.current = { x: e.clientX, y: e.clientY } }} onMouseUp={() => { drag.current = null }} onMouseLeave={() => { drag.current = null }}
    onMouseMove={e => {
      if (!drag.current || !view) { if (drag.current && sets.length) { const bb = sets[0].bbox!, cv = ref.current!; setView({ cx: (bb[0] + bb[2]) / 2, cy: (bb[1] + bb[3]) / 2, k: 0.92 * Math.min(cv.clientWidth / Math.max(1e-9, bb[2] - bb[0]), cv.clientHeight / Math.max(1e-9, bb[3] - bb[1])) }) } return }
      const dx = e.clientX - drag.current.x, dy = e.clientY - drag.current.y; drag.current = { x: e.clientX, y: e.clientY }
      setView({ ...view, cx: view.cx - dx / view.k, cy: view.cy + dy / view.k })
    }} onDoubleClick={() => setView(null)} />
}

// ---------------------------------------------------------------- màn hình chính
export function GeoConvertTool({ lang }: { lang: Lang }) {
  const t = L[lang]
  const [projects, setProjects] = useState<{ projectId: string; code: string; name: string }[] | null | 'anon'>(null)
  const [pid, setPid] = useState('')
  const [cat, setCat] = useState<Catalog | null>(null)
  const [health, setHealth] = useState<{ maxFileMb: number; retentionHours: number } | null>(null)
  const [rows, setRows] = useState<FileRow[]>([])
  const [sel, setSel] = useState(0)
  const [mode, setMode] = useState<'RIGID_2D' | 'SIMILARITY_2D' | 'CRS_OPERATION'>('CRS_OPERATION')
  const [srcCrs, setSrcCrs] = useState(''); const [dstCrs, setDstCrs] = useState('')
  const [cs, setCs] = useState({ base: 'VN-2000', cm: '105.5', k0: '0.9999', fe: '500000', fn: '0' })
  const [cd, setCd] = useState({ base: 'VN-2000', cm: '105.5', k0: '0.9999', fe: '500000', fn: '0' })
  const [datumOp, setDatumOp] = useState('')
  const [fit, setFit] = useState(false)
  const [p, setP] = useState({ ox: '0', oy: '0', tx: '0', ty: '0', rot: '0', conv: 'CCW', scale: '1' })
  const [ctrlTxt, setCtrlTxt] = useState(''); const [chkTxt, setChkTxt] = useState('')
  const [resultCrs, setResultCrs] = useState('')
  const [o, setO] = useState({ du: 'auto', tol: '0.001', pol: 'BLOCK_JOB', elev: 'KEEP', alt: 'clampToGround', vdatum: '', labels: true, texts: true, blocks: true, lonlat: false, tdu: 'm' })
  const [tb, setTb] = useState({ sheet: '', hdr: '0', delim: 'auto', dec: '.', enc: 'auto', id: '0', x: '1', y: '2', z: '' })
  const [outs, setOuts] = useState<string[]>([])
  const [job, setJob] = useState<Job | null>(null)
  const [confirmed, setConfirmed] = useState<string[]>([])
  const [assets, setAssets] = useState<Asset[]>([])
  const [err, setErr] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [prev, setPrev] = useState<Preview | null>(null); const [after, setAfter] = useState<Preview | null>(null)
  const [hidden, setHidden] = useState<Set<number>>(new Set()); const [overlay, setOverlay] = useState(false)
  const [history, setHistory] = useState<Job[]>([])
  const fileInput = useRef<HTMLInputElement>(null); const dirInput = useRef<HTMLInputElement>(null)
  const rowsRef = useRef(rows); rowsRef.current = rows
  const base = pid ? `/api/v1/projects/${pid}/geoconvert` : ''

  // ---- phiên + danh mục
  useEffect(() => {
    void (async () => {
      try {
        const me = await j<{ projects: { projectId: string; code: string; name: string }[] }>('GET', '/api/v1/me')
        setProjects(me.projects); if (me.projects.length) setPid(me.projects[0].projectId)
        setCat(await j<Catalog>('GET', '/api/v1/geoconvert/crs'))
        setHealth(await j('GET', '/api/v1/geoconvert/health'))
      } catch (e) { if ((e as { status?: number }).status === 401) setProjects('anon'); else setErr((e as Error).message) }
    })()
  }, [])
  const loadHistory = useCallback(async () => { if (base) try { setHistory(await j<Job[]>('GET', `${base}/jobs`)) } catch { /* bỏ qua */ } }, [base])
  useEffect(() => { void loadHistory() }, [loadHistory])

  const patch = (key: string, f: Partial<FileRow>) => setRows(rs => rs.map(r => r.key === key ? { ...r, ...f } : r))

  // ---- tải lên nhiều phần (SHA-256 toàn tệp + từng phần; thử lại 3 lần; tải tiếp phần còn thiếu)
  const upload = useCallback(async (r: FileRow) => {
    if (!r.file || !base) return
    try {
      patch(r.key, { state: 'hash', progress: 0, error: undefined })
      const sha = await sha256File(r.file, f => patch(r.key, { progress: f }))
      const resumeKey = `aito.gc.up.${pid}.${r.name}.${r.size}.${sha}`
      let init: { uploadId: string; chunkSize: number; partCount: number } | null = null
      try { const saved = localStorage.getItem(resumeKey); if (saved) init = JSON.parse(saved) } catch { /* bỏ qua */ }
      let have: number[] = []
      if (init) { try { const st = await j<{ status: string; received: number[] }>('GET', `${base}/uploads/${init.uploadId}`); if (st.status === 'UPLOADING') have = st.received; else init = null } catch { init = null } }
      if (!init) { init = await j('POST', `${base}/uploads/initiate`, { fileName: r.name, size: r.size, sha256: sha, relativeDir: r.dir }); try { localStorage.setItem(resumeKey, JSON.stringify(init)) } catch { /* bỏ qua */ } }
      const { uploadId, chunkSize, partCount } = init!
      patch(r.key, { state: 'up', fileId: uploadId, progress: have.length / partCount })
      for (let i = 1; i <= partCount; i++) {
        if (have.includes(i)) continue
        const blob = r.file.slice((i - 1) * chunkSize, Math.min(r.size, i * chunkSize))
        const buf = new Uint8Array(await blob.arrayBuffer())
        const ph = new Sha256().update(buf).digestHex()
        for (let a = 1; ; a++) {
          const res = await fetch(`${base}/uploads/${uploadId}/parts/${i}`, { method: 'PUT', credentials: 'same-origin', headers: { 'X-Aito-Csrf': '1', 'X-Part-Sha256': ph, 'Content-Type': 'application/octet-stream' }, body: buf }).catch(() => null)
          if (res?.ok) break
          if (a >= 3 || (res && res.status < 500 && res.status !== 429)) { const d = res ? await res.json().catch(() => null) : null; throw new Error(d?.messageVi ?? d?.detail ?? 'Mất kết nối khi tải – bấm “Tải tiếp”.') }
          await new Promise(ok => setTimeout(ok, 800 * a))
        }
        patch(r.key, { progress: i / partCount })
      }
      const done = await j<{ fileId: string; metadata: Record<string, unknown> }>('POST', `${base}/uploads/${uploadId}/complete`)
      try { localStorage.removeItem(resumeKey) } catch { /* bỏ qua */ }
      patch(r.key, { state: 'inspect', progress: 1, meta: done.metadata })
    } catch (e) {
      const code = (e as { code?: string }).code
      patch(r.key, { state: code === 'SECURITY_REJECTED' || code === 'CHECKSUM_MISMATCH' ? 'rejected' : 'failed', error: (e as Error).message })
    }
  }, [base, pid])

  const addFiles = (list: FileList | File[]) => {
    const add: FileRow[] = []
    for (const f of Array.from(list)) {
      const format = fmtOf(f.name); if (!format) continue
      const rel = (f as File & { webkitRelativePath?: string }).webkitRelativePath
      const dir = rel && rel.includes('/') ? rel.split('/').slice(0, -1).join('/') : null
      add.push({ key: `${Date.now()}-${Math.random()}`, file: f, name: f.name, dir, size: f.size, format, state: 'hash', progress: 0 })
    }
    setRows(rs => [...rs, ...add])
    setOuts(cur => cur.length ? cur : add.some(a => a.format === 'kml' || a.format === 'kmz') ? ['dwg'] : add.some(a => a.format === 'dwg' || a.format === 'dxf') ? ['dwg'] : ['xlsx'])
    void (async () => { for (const r of add) await upload(r) })()
  }

  // ---- theo dõi kiểm tra tệp
  useEffect(() => {
    const waiting = rows.filter(r => r.state === 'inspect' && r.fileId)
    if (!waiting.length || !base) return
    const tm = setInterval(async () => {
      for (const r of waiting) {
        try {
          const f = await j<{ metadata: Record<string, unknown> | null; uploadStatus: string }>('GET', `${base}/files/${r.fileId}`)
          const st = f.metadata?.inspect
          if (st === 'DONE') patch(r.key, { state: 'ready', meta: f.metadata! })
          else if (st === 'FAILED') patch(r.key, { state: 'failed', meta: f.metadata!, error: String(f.metadata?.error ?? '') })
        } catch { /* thử lại */ }
      }
    }, 1500)
    return () => clearInterval(tm)
  }, [rows, base])

  // ---- xem trước tệp đang chọn
  const cur = rows[sel]
  useEffect(() => {
    setPrev(null); setHidden(new Set())
    if (cur?.state === 'ready' && cur.fileId && base) void j<Preview>('GET', `${base}/files/${cur.fileId}/preview?limit=40000`).then(setPrev).catch(() => setPrev(null))
  }, [cur?.state, cur?.fileId, base])

  // ---- đặc tả
  const ctrl = useMemo(() => parsePairs(ctrlTxt), [ctrlTxt]); const chk = useMemo(() => parsePairs(chkTxt), [chkTxt])
  const fitRes = useMemo(() => fit && mode !== 'CRS_OPERATION' ? fitPreview(ctrl, chk, mode === 'SIMILARITY_2D') : null, [fit, mode, ctrl, chk])
  const formats = [...new Set(rows.map(r => r.format))]
  const outOptions = formats.length ? ['dwg', 'dxf', 'kml', 'kmz', 'csv', 'xlsx'].filter(x => formats.every(f => allowed(f).includes(x))) : []
  const hasTable = formats.some(f => f === 'csv' || f === 'txt' || f === 'xlsx'), hasCad = formats.some(f => f === 'dwg' || f === 'dxf'), hasKml = formats.some(f => f === 'kml' || f === 'kmz')
  const customOf = (c: typeof cs) => ({ base: c.base, centralMeridian: n(c.cm), scaleFactor: n(c.k0), falseEasting: n(c.fe), falseNorthing: n(c.fn), latitudeOrigin: 0 })
  const crsById = (id: string) => cat?.crs.find(c => c.id === id)
  const involvesVn = [srcCrs, dstCrs].some(id => id === 'CUSTOM' ? (id === srcCrs ? cs.base : cd.base) === 'VN-2000' : crsById(id)?.datum === 'VN-2000')
  const spec = () => ({
    mode, sourceCrs: mode === 'CRS_OPERATION' ? (hasKml ? 'EPSG:4326' : srcCrs || null) : null,
    targetCrs: mode === 'CRS_OPERATION' ? dstCrs || null : resultCrs || null,
    customSource: srcCrs === 'CUSTOM' ? customOf(cs) : null, customTarget: (mode === 'CRS_OPERATION' ? dstCrs : resultCrs) === 'CUSTOM' ? customOf(cd) : null,
    datumOperation: involvesVn && datumOp ? datumOp : null,
    originX: n(p.ox), originY: n(p.oy), translateX: n(p.tx), translateY: n(p.ty), rotationDegrees: n(p.rot), rotationConvention: p.conv, scale: mode === 'SIMILARITY_2D' ? n(p.scale) : 1,
    fitFromPoints: fit && mode !== 'CRS_OPERATION', controlPoints: fit ? ctrl : null, checkPoints: chk.length ? chk : null,
    elevationPolicy: o.elev, kmlAltitudeMode: o.alt, verticalDatum: o.vdatum || null, geometryToleranceM: n(o.tol), unsupportedPolicy: o.pol, outputs: outs,
    drawingUnit: o.du, targetDrawingUnit: o.tdu, labels: o.labels, includeTexts: o.texts, includeBlocks: o.blocks, addLonLat: o.lonlat,
    table: hasTable ? { sheet: tb.sheet || null, headerRow: Number(tb.hdr) || 0, delimiter: tb.delim, encoding: tb.enc, decimal: tb.dec, idCol: Number(tb.id), xCol: Number(tb.x), yCol: Number(tb.y), zCol: tb.z === '' ? null : Number(tb.z) } : null,
    confirmed,
  })

  // ---- chạy
  const poll = useRef<number | null>(null)
  const watch = useCallback((jobId: string) => {
    if (poll.current) clearInterval(poll.current)
    poll.current = window.setInterval(async () => {
      try {
        const jb = await j<Job>('GET', `${base}/jobs/${jobId}`); setJob(jb)
        if (['COMPLETED', 'COMPLETED_WITH_WARNINGS', 'FAILED', 'CANCELLED', 'NEEDS_CONFIRMATION', 'READY'].includes(jb.status)) {
          clearInterval(poll.current!); poll.current = null
          if (jb.status.startsWith('COMPLETED') || jb.status === 'FAILED') {
            try { setAssets((await j<{ assets: Asset[] }>('GET', `${base}/jobs/${jobId}/results`)).assets) } catch { setAssets([]) }
            try { setAfter(await j<Preview>('GET', `${base}/jobs/${jobId}/preview?file=${Math.max(0, jb.fileIds.indexOf(rowsRef.current[sel]?.fileId ?? ''))}&limit=40000`)) } catch { setAfter(null) }
            void loadHistory()
          }
        }
      } catch { /* thử lại */ }
    }, 1200)
  }, [base, loadHistory, sel])
  useEffect(() => () => { if (poll.current) clearInterval(poll.current) }, [])

  const run = async () => {
    setErr(null); setBusy(true); setAssets([]); setAfter(null)
    try {
      const body = { fileIds: rows.filter(r => r.fileId && r.state === 'ready').map(r => r.fileId), spec: spec(), idempotencyKey: crypto.randomUUID(), start: true, requestId: crypto.randomUUID(), schemaVersion: '1' }
      const jb = await j<Job>('POST', `${base}/jobs`, body)
      setJob(jb); watch(jb.jobId)
    } catch (e) { setErr((e as Error).message) } finally { setBusy(false) }
  }
  const confirmRun = async () => {
    if (!job) return
    setBusy(true); setErr(null)
    try { const jb = await j<Job>('PATCH', `${base}/jobs/${job.jobId}`, { spec: { ...spec(), confirmed }, start: true }); setJob(jb); watch(jb.jobId) }
    catch (e) { setErr((e as Error).message) } finally { setBusy(false) }
  }
  const cancel = async () => { if (job) try { await j('POST', `${base}/jobs/${job.jobId}/cancel`) } catch (e) { setErr((e as Error).message) } }

  // ---- trợ lý
  const anyBusy = rows.some(r => ['hash', 'up', 'inspect'].includes(r.state))
  const ready = rows.filter(r => r.state === 'ready').length
  const tips: Tip[] = []
  if (!rows.length) tips.push({ kind: 'todo', text: t.tips.file })
  else if (anyBusy) tips.push({ kind: 'info', text: t.tips.wait })
  if (mode === 'CRS_OPERATION' && !hasKml && !srcCrs) tips.push({ kind: 'todo', text: t.tips.src })
  if (mode === 'CRS_OPERATION' && !dstCrs) tips.push({ kind: 'todo', text: t.tips.dst })
  if (fit && mode !== 'CRS_OPERATION' && (ctrl.length < 2 || chk.length < 1)) tips.push({ kind: 'todo', text: t.tips.fitPts })
  if (!outs.length && rows.length) tips.push({ kind: 'todo', text: t.tips.out })
  if (job?.status === 'NEEDS_CONFIRMATION') tips.push({ kind: 'err', text: t.tips.confirm })
  if (job?.status?.startsWith('COMPLETED')) tips.push({ kind: 'ok', text: t.tips.done })
  else if (!tips.some(x => x.kind === 'todo') && ready && !anyBusy && !job) tips.push({ kind: 'ok', text: t.tips.go })
  const canRun = ready > 0 && !anyBusy && outs.length > 0 && !(mode === 'CRS_OPERATION' && ((!hasKml && !srcCrs) || !dstCrs)) && !busy
    && !(job && ['QUEUED', 'RUNNING', 'VERIFYING', 'INSPECTING'].includes(job.status))

  if (projects === 'anon') return <div className="card gc"><p>{t.login}</p><a className="btn primary" href="#/">{t.loginBtn}</a></div>
  if (projects === null) return <div className="card gc muted">…</div>

  const crsOptions = (geoOnly?: boolean) => <>
    <option value="">{t.choose}</option>
    {cat?.crs.filter(c => c.supported && (!geoOnly || true)).map(c => <option key={c.id} value={c.id} title={c.reason ?? ''}>{c.id} · {c.name}</option>)}
    <option value="CUSTOM">{t.custom}</option>
  </>
  const CustomCrs = ({ v, set }: { v: typeof cs; set: (x: typeof cs) => void }) => <div className="form-grid gc-custom">
    <label className="field"><span className="field-label">{t.base}</span><select value={v.base} onChange={e => set({ ...v, base: e.target.value })}><option value="VN-2000">VN-2000</option><option value="WGS84">WGS 84</option></select></label>
    <NumField label={t.cm} unit="°" value={v.cm} onChange={x => set({ ...v, cm: x })} required />
    <label className="field"><span className="field-label">{t.k0}</span><select value={v.k0} onChange={e => set({ ...v, k0: e.target.value })}><option value="0.9999">{t.tm3}</option><option value="0.9996">{t.tm6}</option></select></label>
    <NumField label={t.fe} unit="m" value={v.fe} onChange={x => set({ ...v, fe: x })} />
    <NumField label={t.fn} unit="m" value={v.fn} onChange={x => set({ ...v, fn: x })} />
  </div>
  const CrsCard = ({ id }: { id: string }) => {
    const c = crsById(id); if (!c) return null
    return <dl className="gc-crs"><dt>{t.datum}</dt><dd>{c.datum}</dd><dt>{t.proj}</dt><dd>{c.projection === 'longlat' ? 'Lon/Lat (°)' : `TM · L0 ${c.centralMeridian}° · k0 ${c.scaleFactor} · FE ${c.falseEasting} · FN ${c.falseNorthing}`}</dd>
      <dt>{t.srcParam}</dt><dd>{c.parameterSource}</dd><dt>{t.verified}</dt><dd>{c.verifiedStatus}</dd>{c.reason && <><dt>!</dt><dd className="err-text">{c.reason}</dd></>}<dt>PROJ</dt><dd className="mono small">{c.proj4}</dd></dl>
  }
  const inv = cur?.meta?.inventory as { EntityTypeCounts?: Record<string, number>; LayerTotal?: number; BlockCount?: number; Version?: string; Units?: string; UnsupportedEntities?: Record<string, number>; XrefList?: string[] } | undefined
  const stageIdx = job?.stage ? ['READ', 'TRANSFORM', 'WRITE', 'VERIFY', 'PACKAGE'].indexOf(job.stage) : -1
  const checks = job?.confirmations?.checks ?? []
  const vrf = job?.verification ?? []

  return <div className="gc">
    <Where path={['Tools', 'AitoGeoConvert', ...(job ? [`${t.job} · ${job.status}`] : [])]} tips={tips} />
    {projects.length > 1 && <label className="field gc-proj"><span className="field-label"><Ico name="project" /> {t.project}</span>
      <select value={pid} onChange={e => { setPid(e.target.value); setRows([]); setJob(null) }}>{projects.map(x => <option key={x.projectId} value={x.projectId}>{x.code} · {x.name}</option>)}</select></label>}
    {err && <div className="alert err" role="alert">{err}</div>}

    {/* 1 ------------------------------------------------------------ */}
    <fieldset className="card"><legend><span className="gc-n">1</span>{t.s1}</legend>
      <div className="gc-drop" onDragOver={e => e.preventDefault()} onDrop={e => { e.preventDefault(); addFiles(e.dataTransfer.files) }}>
        <Ico name="fetch" size={22} /> {t.drop} <button type="button" onClick={() => fileInput.current?.click()}>{t.pick}</button>
        <button type="button" onClick={() => dirInput.current?.click()}>{t.pickDir}</button>
        <span className="muted small">{t.accept} {health?.maxFileMb ?? 200} MB · {t.expires} {health?.retentionHours ?? 24} h</span>
        <input ref={fileInput} type="file" multiple hidden accept=".dwg,.dxf,.kml,.kmz,.csv,.txt,.xlsx" onChange={e => { if (e.target.files) addFiles(e.target.files); e.target.value = '' }} />
        <input ref={dirInput} type="file" multiple hidden {...{ webkitdirectory: '' }} onChange={e => { if (e.target.files) addFiles(e.target.files); e.target.value = '' }} />
      </div>
      {rows.length > 0 && <div className="table-wrap"><table className="gc-files"><thead><tr><th>{t.name}</th><th>{t.dir}</th><th>{t.fmt}</th><th className="num">{t.size}</th><th>{t.state}</th><th /></tr></thead>
        <tbody>{rows.map((r, i) => <tr key={r.key} className={i === sel ? 'on' : ''} onClick={() => setSel(i)}>
          <td>{r.name}</td><td className="muted">{r.dir ?? ''}</td><td>{r.format.toUpperCase()}</td><td className="num">{mb(r.size)}</td>
          <td>{r.state === 'ready' ? <span className="tag ok">{t.ready}</span> : r.state === 'rejected' ? <span className="tag err" title={r.error}>{t.rejected}</span> : r.state === 'failed' ? <span className="tag err" title={r.error}>{t.failed}</span>
            : <span className="gc-bar"><i style={{ width: `${Math.round(r.progress * 100)}%` }} />{r.state === 'hash' ? t.hashing : r.state === 'up' ? t.uploading : t.inspecting} {r.state !== 'inspect' ? `${Math.round(r.progress * 100)}%` : ''}</span>}
            {r.error && <div className="hint err-text">{r.error}</div>}</td>
          <td className="gc-act">{r.state === 'failed' && r.file && <button type="button" className="small" onClick={e => { e.stopPropagation(); void upload(r) }}>{t.resume}</button>}
            <button type="button" className="small" onClick={e => { e.stopPropagation(); setRows(rs => rs.filter(x => x.key !== r.key)) }}>{t.remove}</button></td></tr>)}</tbody></table></div>}
    </fieldset>

    {/* 2 ------------------------------------------------------------ */}
    <fieldset className="card"><legend><span className="gc-n">2</span>{t.s2}</legend>
      <div className="gc-modes" role="radiogroup">{([['RIGID_2D', t.mRigid, t.mRigidSub], ['SIMILARITY_2D', t.mSim, t.mSimSub], ['CRS_OPERATION', t.mCrs, t.mCrsSub]] as const).map(([k, a, b]) =>
        <button key={k} type="button" role="radio" aria-checked={mode === k} className={'gc-mode' + (mode === k ? ' on' : '')} onClick={() => setMode(k)}><b>{a}</b><span>{b}</span></button>)}</div>
      {mode === 'CRS_OPERATION' ? <>
        <div className="form-grid">
          <label className="field"><span className="field-label">{t.src}<span className="req">*</span></span>
            {hasKml ? <input value="EPSG:4326 · WGS 84 (KML)" disabled /> : <select value={srcCrs} onChange={e => setSrcCrs(e.target.value)}>{crsOptions()}</select>}</label>
          <label className="field"><span className="field-label">{t.dst}<span className="req">*</span></span><select value={dstCrs} onChange={e => setDstCrs(e.target.value)}>{crsOptions()}</select></label>
          {involvesVn && <label className="field"><span className="field-label">{t.datumOp}</span>
            <select value={datumOp} onChange={e => setDatumOp(e.target.value)}>{cat?.datumOperations.filter(d => d.datum === 'VN-2000').map(d => <option key={d.id} value={d.default ? '' : d.id}>{d.id} · {d.name} (±{d.accuracyM} m)</option>)}</select>
            <span className="hint">{cat?.datumOperations.find(d => d.id === (datumOp || 'EPSG:6960'))?.note}</span></label>}
        </div>
        {srcCrs === 'CUSTOM' && !hasKml && <><h4 className="gc-sub">{t.src}</h4><CustomCrs v={cs} set={setCs} /></>}
        {dstCrs === 'CUSTOM' && <><h4 className="gc-sub">{t.dst}</h4><CustomCrs v={cd} set={setCd} /></>}
        <details className="gc-details"><summary>{t.crsInfo}</summary><div className="gc-two">{!hasKml && <CrsCard id={srcCrs} />}<CrsCard id={dstCrs} /></div><p className="muted small">{cat?.datumSource}</p></details>
      </> : <>
        <div className="tabs subtabs" role="tablist">{[[false, t.params], [true, t.fit]].map(([k, l]) => <button key={String(k)} type="button" role="tab" aria-selected={fit === k} className={fit === k ? 'on' : ''} onClick={() => setFit(k as boolean)}>{l as string}</button>)}</div>
        {!fit ? <div className="form-grid">
          <NumField label={t.ox} unit={t.unitDrawing} value={p.ox} onChange={x => setP({ ...p, ox: x })} />
          <NumField label={t.oy} unit={t.unitDrawing} value={p.oy} onChange={x => setP({ ...p, oy: x })} />
          <NumField label={t.tx} unit={t.unitDrawing} value={p.tx} onChange={x => setP({ ...p, tx: x })} />
          <NumField label={t.ty} unit={t.unitDrawing} value={p.ty} onChange={x => setP({ ...p, ty: x })} />
          <NumField label={t.rot} unit="°" value={p.rot} onChange={x => setP({ ...p, rot: x })} hint="p' = o + t + R(θ)(p − o)" />
          <label className="field"><span className="field-label">&nbsp;</span><select value={p.conv} onChange={e => setP({ ...p, conv: e.target.value })}><option value="CCW">{t.ccw}</option><option value="CW">{t.cw}</option></select></label>
          {mode === 'SIMILARITY_2D' && <NumField label={t.scale} value={p.scale} onChange={x => setP({ ...p, scale: x })} />}
        </div> : <div className="gc-two">
          <label className="field"><span className="field-label">{t.ctrl} ({ctrl.length})</span><textarea rows={6} value={ctrlTxt} onChange={e => setCtrlTxt(e.target.value)} placeholder={t.pasteHint} className="mono" /></label>
          <label className="field"><span className="field-label">{t.chk} ({chk.length})</span><textarea rows={6} value={chkTxt} onChange={e => setChkTxt(e.target.value)} placeholder={t.pasteHint} className="mono" /></label>
          {fitRes && <div className="gc-fit"><b>{t.fitRes}</b>: {t.theta} {fitRes.theta.toFixed(8)}° · {t.scale} {fitRes.scale.toFixed(10)} · {t.rmsC} {fitRes.rmsC.toFixed(4)} · {t.rmsK} {fitRes.rmsK?.toFixed(4) ?? '—'}
            <div className="small muted">{[...fitRes.ctrl.map(r => `${r.id}: ${r.d.toFixed(4)}`), ...fitRes.chk.map(r => `${r.id} (KT): ${r.d.toFixed(4)}`)].join(' · ')}</div></div>}
        </div>}
        <div className="form-grid"><label className="field"><span className="field-label">{t.resultCrs}</span><select value={resultCrs} onChange={e => setResultCrs(e.target.value)}><option value="">{t.none}</option>{cat?.crs.filter(c => c.supported).map(c => <option key={c.id} value={c.id}>{c.id} · {c.name}</option>)}<option value="CUSTOM">{t.custom}</option></select></label></div>
        {resultCrs === 'CUSTOM' && <CustomCrs v={cd} set={setCd} />}
      </>}
    </fieldset>

    {/* 3 ------------------------------------------------------------ */}
    <fieldset className="card"><legend><span className="gc-n">3</span>{t.s3}</legend>
      <div className="form-grid">
        {hasCad && <label className="field"><span className="field-label">{t.du}</span><select value={o.du} onChange={e => setO({ ...o, du: e.target.value })}>
          <option value="auto">{t.duAuto}{inv?.Units ? ` – ${inv.Units}` : ''}</option>{['m', 'mm', 'cm', 'dm', 'km', 'ft'].map(u => <option key={u} value={u}>{u}</option>)}</select></label>}
        <NumField label={t.tol} unit="m" value={o.tol} onChange={x => setO({ ...o, tol: x })} hint="CAD-006" />
        {hasCad && <label className="field"><span className="field-label">{t.pol}</span><select value={o.pol} onChange={e => setO({ ...o, pol: e.target.value })}>
          <option value="BLOCK_JOB">{t.polBlock}</option><option value="SKIP_WITH_REPORT">{t.polSkip}</option><option value="APPROXIMATE_WITH_REPORT">{t.polApprox}</option></select></label>}
        <label className="field"><span className="field-label">{t.elev}</span><select value={o.elev} onChange={e => setO({ ...o, elev: e.target.value })}><option value="KEEP">{t.elevKeep}</option><option value="DROP">{t.elevDrop}</option></select></label>
        {outs.some(x => x === 'kml' || x === 'kmz') && <label className="field"><span className="field-label">{t.alt}</span><select value={o.alt} onChange={e => setO({ ...o, alt: e.target.value })}><option value="clampToGround">{t.altClamp}</option><option value="absolute">{t.altAbs}</option></select></label>}
        {o.alt === 'absolute' && <label className="field"><span className="field-label">{t.vdatum}<span className="req">*</span></span><input value={o.vdatum} onChange={e => setO({ ...o, vdatum: e.target.value })} placeholder="Hòn Dấu – VN-2000" /></label>}
        {(hasKml || hasTable) && outs.some(x => x === 'dwg' || x === 'dxf') && <label className="field"><span className="field-label">{t.tdu}</span><select value={o.tdu} onChange={e => setO({ ...o, tdu: e.target.value })}><option value="m">m</option><option value="mm">mm</option></select></label>}
      </div>
      <div className="gc-checks">
        {(hasKml || hasTable) && <label><input type="checkbox" checked={o.labels} onChange={e => setO({ ...o, labels: e.target.checked })} /> {t.labels}</label>}
        {hasCad && <label><input type="checkbox" checked={o.texts} onChange={e => setO({ ...o, texts: e.target.checked })} /> {t.texts}</label>}
        {hasCad && <label><input type="checkbox" checked={o.blocks} onChange={e => setO({ ...o, blocks: e.target.checked })} /> {t.blocks}</label>}
        <label><input type="checkbox" checked={o.lonlat} onChange={e => setO({ ...o, lonlat: e.target.checked })} /> {t.lonlat}</label>
      </div>
      {hasTable && <><h4 className="gc-sub">{t.tbl}</h4><div className="form-grid">
        {(((rows.find(r => r.format === 'xlsx')?.meta?.table as { sheets?: string[] } | undefined)?.sheets?.length ?? 0) > 0) && <label className="field"><span className="field-label">{t.sheet}</span>
          <select value={tb.sheet} onChange={e => setTb({ ...tb, sheet: e.target.value })}><option value="">—</option>{(rows.find(r => r.format === 'xlsx')!.meta!.table as { sheets: string[] }).sheets.map(s => <option key={s}>{s}</option>)}</select></label>}
        <NumField label={t.hdr} value={tb.hdr} onChange={x => setTb({ ...tb, hdr: x })} hint="0 = dòng 1" />
        <label className="field"><span className="field-label">{t.delim}</span><select value={tb.delim} onChange={e => setTb({ ...tb, delim: e.target.value })}>{[['auto', 'Tự nhận'], [',', ','], [';', ';'], ['\\t', 'Tab'], ['space', '␣'], ['|', '|']].map(([v, l]) => <option key={v} value={v}>{l}</option>)}</select></label>
        <label className="field"><span className="field-label">{t.dec}</span><select value={tb.dec} onChange={e => setTb({ ...tb, dec: e.target.value })}><option value=".">. (1234.56)</option><option value=",">, (1234,56)</option></select></label>
        <label className="field"><span className="field-label">{t.enc}</span><select value={tb.enc} onChange={e => setTb({ ...tb, enc: e.target.value })}>{['auto', 'utf-8', 'windows-1258', 'utf-16'].map(v => <option key={v}>{v}</option>)}</select></label>
        {(['id', 'x', 'y', 'z'] as const).map(k => { const hdr = ((rows.find(r => r.meta?.table)?.meta?.table as { header?: string[] } | undefined)?.header) ?? []
          return <label key={k} className="field"><span className="field-label">{k === 'id' ? t.colId : k === 'x' ? t.colE : k === 'y' ? t.colN : t.colZ}</span>
            <select value={tb[k]} onChange={e => setTb({ ...tb, [k]: e.target.value })}>{k === 'z' && <option value="">—</option>}{(hdr.length ? hdr : ['1', '2', '3', '4', '5']).map((h, i) => <option key={i} value={String(i)}>{i + 1}. {h}</option>)}</select></label> })}
      </div>
        <button type="button" className="small" onClick={async () => { for (const r of rows.filter(x => x.fileId && ['csv', 'txt', 'xlsx'].includes(x.format))) { patch(r.key, { state: 'inspect' }); await j('POST', `${base}/files/${r.fileId}/inspect`, { table: spec().table }) } }}>{t.reread}</button></>}
    </fieldset>

    {/* 4 ------------------------------------------------------------ */}
    <fieldset className="card"><legend><span className="gc-n">4</span>{t.s4}</legend>
      {rows.length > 1 && <label className="field gc-proj"><span className="field-label">{t.prevFile}</span><select value={sel} onChange={e => setSel(Number(e.target.value))}>{rows.map((r, i) => <option key={r.key} value={i}>{r.name}</option>)}</select></label>}
      <div className={'gc-prev' + (after?.ready ? ' two' : '')}>
        <div><div className="gc-cap">{t.before}{prev?.truncated || prev?.dropped ? <span className="muted small"> · {t.truncated}</span> : null}</div>
          {prev?.ready ? <PreviewCanvas data={prev} hidden={hidden} /> : <div className="empty">{t.noPreview}</div>}</div>
        {after?.ready && <div><div className="gc-cap">{t.after} <label className="small"><input type="checkbox" checked={overlay} onChange={e => setOverlay(e.target.checked)} /> {t.overlay}</label></div>
          <PreviewCanvas data={after} other={prev} overlay={overlay && after.space === prev?.space} hidden={new Set()} /></div>}
      </div>
      {prev?.layers && prev.layers.length > 1 && <details className="gc-details"><summary>{t.layers} ({prev.layers.length})</summary><div className="gc-layers">{prev.layers.map((l, i) =>
        <label key={i}><input type="checkbox" checked={!hidden.has(i)} onChange={() => setHidden(h => { const x = new Set(h); if (x.has(i)) x.delete(i); else x.add(i); return x })} /> {l}</label>)}</div></details>}
      {cur?.meta && <div className="gc-two">
        {inv && <div><h4 className="gc-sub">{t.inv}</h4><table className="gc-inv"><tbody>
          <tr><td>DWG</td><td>{inv.Version} · {inv.Units}</td></tr>
          {Object.entries(inv.EntityTypeCounts ?? {}).sort((a, b) => b[1] - a[1]).map(([k, v]) => <tr key={k}><td>{k}</td><td className="num">{v.toLocaleString()}</td></tr>)}
          <tr><td>{t.layers}</td><td className="num">{inv.LayerTotal}</td></tr><tr><td>BLOCK</td><td className="num">{inv.BlockCount}</td></tr>
          {Object.entries(inv.UnsupportedEntities ?? {}).map(([k, v]) => <tr key={k} className="err-text"><td>{k}</td><td className="num">{v}</td></tr>)}</tbody></table></div>}
        <div>
          {Array.isArray(cur.meta.crsHints) && <><h4 className="gc-sub">{t.hints}</h4><ul className="assist">{(cur.meta.crsHints as string[]).map((h, i) => <li key={i} className="info">{h}</li>)}</ul></>}
          {Array.isArray(cur.meta.warnings) && (cur.meta.warnings as string[]).length > 0 && <><h4 className="gc-sub">{t.warns}</h4><ul className="assist">{(cur.meta.warnings as string[]).map((h, i) => <li key={i} className="err">{h}</li>)}</ul></>}
          {Array.isArray(cur.meta.bbox) && <p className="small mono">bbox: {(cur.meta.bbox as number[]).map(v => v.toFixed(3)).join(', ')}</p>}
        </div></div>}
    </fieldset>

    {/* 5 ------------------------------------------------------------ */}
    <fieldset className="card"><legend><span className="gc-n">5</span>{t.s5}</legend>
      <div className="gc-checks"><b>{t.outs}:</b>{outOptions.map(x => <label key={x}><input type="checkbox" checked={outs.includes(x)} onChange={e => setOuts(cur => e.target.checked ? [...cur, x] : cur.filter(y => y !== x))} /> {x.toUpperCase()}</label>)}</div>
      <div className="gc-run">
        <button type="button" className="primary" disabled={!canRun} onClick={() => void run()}><Ico name="formula" /> {job && GcDone(job.status) ? t.rerun : t.run}</button>
        {job && ['QUEUED', 'RUNNING', 'VERIFYING', 'INSPECTING'].includes(job.status) && <button type="button" onClick={() => void cancel()} disabled={job.cancelRequested}>{t.cancel}</button>}
        <span className="muted small">{t.limitNote}</span>
      </div>
      {job && <div className="gc-job">
        <ol className="gc-stages">{t.stages.map((s, i) => <li key={s} className={i < stageIdx || GcDone(job.status) && job.status !== 'FAILED' ? 'done' : i === stageIdx ? 'on' : ''}>{s}</li>)}</ol>
        <div className="gc-bar big"><i style={{ width: `${Math.round(job.progress * 100)}%` }} />{job.status} · {Math.round(job.progress * 100)}%{job.progressNote ? ` · ${job.progressNote}` : ''}</div>
        {job.status === 'NEEDS_CONFIRMATION' && <div className="gc-confirm"><h4>{t.confirmT}</h4>
          {checks.map((c, i) => <div key={i} className={'gc-check' + (c.blocking ? ' block' : '')}>
            {c.blocking ? <span className="tag err">{t.mustFix}</span> : <label><input type="checkbox" checked={confirmed.includes(c.code)} onChange={e => setConfirmed(cur => e.target.checked ? [...new Set([...cur, c.code])] : cur.filter(x => x !== c.code))} /> {t.iConfirm}</label>}
            <span className="mono small">{c.code}</span><span>{c.message}</span>{c.fix && <span className="hint">→ {c.fix}</span>}</div>)}
          <button type="button" className="primary" disabled={busy || checks.some(c => c.blocking) || checks.some(c => !c.blocking && !confirmed.includes(c.code))} onClick={() => void confirmRun()}>{t.confirmRun}</button>
          {checks.some(c => c.blocking) && <button type="button" onClick={() => void confirmRun()}>{t.rerun}</button>}
        </div>}
        {job.errors && job.errors.length > 0 && <ul className="assist">{job.errors.map((e, i) => <li key={i} className="err"><b className="mono">{e.code}</b> {e.file ? `${e.file}: ` : ''}{e.messageVi}</li>)}</ul>}
      </div>}
    </fieldset>

    {/* 6 ------------------------------------------------------------ */}
    <fieldset className="card"><legend><span className="gc-n">6</span>{t.s6}</legend>
      {assets.length > 0 ? <div className="table-wrap"><table><thead><tr><th>{t.assets}</th><th>{t.fmt}</th><th className="num">{t.size}</th><th>SHA-256</th><th /></tr></thead>
        <tbody>{assets.map(a => <tr key={a.assetId} className={a.kind === 'package' ? 'gc-pkg' : ''}><td>{a.name}</td><td>{a.format.toUpperCase()}</td><td className="num">{mb(a.size)}</td><td className="mono small" title={a.sha256}>{a.sha256.slice(0, 16)}…</td>
          <td><a className="btn small" href={a.downloadUrl}>{t.dl}</a>{a.format === 'html' && <a className="btn small" href={`${base}/jobs/${job?.jobId}/report?format=html`} target="_blank" rel="noreferrer">{t.report}</a>}</td></tr>)}</tbody></table></div>
        : <div className="empty">—</div>}
      {vrf.length > 0 && <><h4 className="gc-sub">{t.verifyT}</h4><table className="gc-inv"><tbody>{vrf.map((v, i) => {
        const x = v.verification as Record<string, Record<string, unknown> | string>
        const proj = x?.projIndependent as { points?: number; maxM?: number; engine?: string; error?: string } | undefined
        const dwg = (x?.dwg ?? x?.dxf) as { reopened?: boolean; maxPointErrorM?: number; pointsChecked?: number; problems?: string[] } | undefined
        return <tr key={i}><td>{v.file}</td><td><span className={'tag ' + (x?.status === 'VERIFIED' ? 'ok' : 'warn')}>{String(x?.status ?? '')}</span>
          {proj && !proj.error && <span className="small"> · {t.projChk}: {proj.points} {t.pts}, max {((proj.maxM ?? 0) * 1000).toFixed(3)} mm ({proj.engine})</span>}
          {dwg && <span className="small"> · {t.reopened}: {dwg.reopened ? '✓' : '✗'} · {t.maxErr} {((dwg.maxPointErrorM ?? 0) * 1000).toFixed(4)} mm / {dwg.pointsChecked} {t.pts}</span>}</td></tr>
      })}</tbody></table></>}
      {job?.warnings && job.warnings.length > 0 && <details className="gc-details" open={job.warnings.some(w => w.severity === 'error')}><summary>{t.issues} ({job.warnings.length})</summary>
        <div className="table-wrap"><table><thead><tr><th>{t.code}</th><th>{t.level}</th><th>{t.issues}</th><th>{t.where}</th><th>{t.fix}</th></tr></thead>
          <tbody>{job.warnings.slice(0, 300).map((w, i) => <tr key={i}><td className="mono small">{w.code}</td><td>{w.severity}</td><td>{w.message}</td><td className="small">{[w.entityType, w.handle, w.layer].filter(Boolean).join(' · ')}</td><td className="small">{w.fix}</td></tr>)}</tbody></table></div></details>}
      {history.length > 0 && <details className="gc-details"><summary>{t.history}</summary><table className="gc-inv"><tbody>{history.slice(0, 10).map(h =>
        <tr key={h.jobId}><td className="small">{new Date(h.createdAt).toLocaleString()}</td><td><span className={'tag ' + (h.status.startsWith('COMPLETED') ? 'ok' : h.status === 'FAILED' ? 'err' : 'off')}>{h.status}</span></td>
          <td className="small">{h.counts ? `${h.counts.succeeded ?? 0}/${h.counts.files ?? 0}` : ''}</td>
          <td><button type="button" className="small" onClick={() => { setJob(h); watch(h.jobId) }}>↻</button></td></tr>)}</tbody></table></details>}
    </fieldset>
  </div>
}

const GcDone = (s: string) => ['COMPLETED', 'COMPLETED_WITH_WARNINGS', 'FAILED', 'CANCELLED'].includes(s)
export type { T as GeoConvertText }
