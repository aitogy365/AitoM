import { useCallback, useContext, useEffect, useMemo, useRef, useState } from 'react'
import { askText, notify } from '../actions'
import { Icon } from '../icons'
import { soDo } from '../so'
import { headOf } from '../dohoa'
import { kyHieuCho, veKyHieu } from '../kyhieu'
import { batDiem, taoChiMuc } from '../batdiem'
import { api, type Me, type Project } from '../api'
import { LangContext } from '../i18n'
import { openDataPage, useSharedProject } from '../nav'
import { useLive } from '../live'
import { Modal } from '../ui'

/**
 * Đồ họa kiểu CAD chạy song song Bản đồ (giai đoạn D, chủ dự án 15/12/2026: "làm hoàn thiện đồ họa").
 * Nền: bản vẽ DWG/DXF (vector) hoặc ảnh PNG/JPG (trang PDF xuất ra ảnh) nắn 2 điểm. Loại: MẶT BẰNG (X Đông, Y Bắc – hệ tọa độ VN-2000…) hoặc
 * MẶT CẮT (X lý trình, Y cao độ – lưới + đường mực nước nối các áp kế). Thao tác CAD: lăn chuột phóng quanh con trỏ, kéo, Vừa khung, lớp, đo + bắt điểm.
 * Cảm biến: đúng tọa độ / vị trí kéo thả, màu theo ngưỡng, nhấp nháy khi vượt, số tự cập nhật (SSE), bấm → Dữ liệu.
 * AITOGY: tải / sửa / xóa bản vẽ, nắn ảnh 2 điểm, kéo thả đặt cảm biến (mặt bằng có hệ tọa độ: ghi luôn vào hồ sơ vị trí), vẽ thêm đường / vùng / chữ.
 * Mọi người: in theo tỷ lệ (1:100 … 1:10 000, A4/A3 ngang, khung tên, thước tỷ lệ, mũi tên Bắc). Từ điển vi/en riêng (CO_TU_DIEN_RIENG).
 */
const T = {
  vi: {
    toMap: '⇄ Bản đồ', drawing: 'Bản vẽ', none: 'Chưa có bản vẽ nào.', upload: '+ Bản vẽ', name: 'Tên bản vẽ', kind: 'Loại', plan: 'Mặt bằng', section: 'Mặt cắt',
    crs: 'Hệ tọa độ (mặt bằng)', crsNone: 'Chưa rõ – đặt cảm biến bằng kéo thả', unit: 'Đơn vị bản vẽ', unitAuto: 'Theo bản vẽ', send: 'Tải lên', sending: 'Đang chuyển bản vẽ…',
    file: 'Tệp (.dwg .dxf .png .jpg – trang PDF hãy xuất ra ảnh)', del: 'Xóa bản vẽ', confirmDel: 'Xóa bản vẽ này?', fit: 'Vừa khung', settings: 'Thông tin', save: 'Lưu',
    layers: 'Lớp', zoomWin: 'Phóng vùng', zoomHint: 'Kéo một khung chữ nhật để phóng tới vùng đó (Esc để thôi)', snapEnd: 'đầu mút', snapInt: 'giao điểm', snapNear: 'trên nét', measure: 'Đo', measuring: 'Bấm 2 điểm để đo (Esc thoát)', dist: 'Khoảng cách', az: 'Phương vị', slope: 'Độ dốc',
    sensors: (n: number) => `${n} cảm biến trên bản vẽ`, open: 'Mở dữ liệu', loading: 'Đang tải bản vẽ…',
    place: 'Đặt cảm biến', placeHint: 'Kéo cảm biến từ danh sách vào bản vẽ; kéo cảm biến trên bản vẽ để dời. Bấm chuột phải lên cảm biến để gỡ.', unplaced: 'Chưa đặt',
    toSurvey: (c: string) => `Ghi vị trí này vào hồ sơ tọa độ của ${c} (Bản đồ cập nhật theo)?`, surveyOk: 'Đã ghi vào hồ sơ vị trí.', surveyPending: 'Đã tạo hồ sơ vị trí – chờ một tài khoản AITOGY khác duyệt.',
    georef: 'Nắn ảnh', grHint: (n: number) => `Nắn ảnh: bấm điểm ${n} trên ảnh rồi nhập tọa độ thật của điểm đó.`, grX: (n: number) => `Điểm ${n} – X (Đông / lý trình), m`, grY: (n: number) => `Điểm ${n} – Y (Bắc / cao độ), m`,
    draw: 'Vẽ thêm', line: 'Đường', poly: 'Vùng', text: 'Chữ', color: 'Màu', finish: 'Xong nét (Enter)', undo: 'Bỏ nét cuối', clear: 'Xóa hết', drawHint: 'Bấm các điểm; Enter / bấm đúp để kết thúc nét.', textAsk: 'Nội dung chữ:',
    print: 'In', printSet: 'In cả bộ (PDF)', printingSet: (i: number, n: number) => `Đang in tờ ${i}/${n}…`, printSetHint: 'Mỗi tờ một trang A3 có khung tên, theo thứ tự cây bản vẽ', scale: 'Tỷ lệ', paper: 'Khổ giấy', doPrint: 'In / lưu PDF', chainage: 'Lý trình (m)', elevation: 'Cao độ (m)', water: 'Đường mực nước (từ áp kế)', north: 'B',
    project: 'Dự án', removed: 'Đã gỡ khỏi bản vẽ.',
    replace: 'Thay tệp…', replaceHint: 'Tải tệp mới thay tệp cũ – giữ vị trí cảm biến và vẽ thêm', replaced: 'Đã thay tệp bản vẽ – vị trí cảm biến và vẽ thêm giữ nguyên.',
    writeSurvey: 'Ghi vị trí vào hồ sơ tọa độ (người thứ hai duyệt)', writeSurveyNote: 'Vị trí sẽ ghi vào hồ sơ tọa độ ở trạng thái nháp – một quản trị khác duyệt mới có hiệu lực.',
    enterCoord: 'Nhập tọa độ', remove: 'Gỡ', done: 'Xong (Esc)', removedCode: (c: string) => `Đã gỡ ${c} khỏi bản vẽ (cảm biến giữ nguyên).`, badCoord: 'Tọa độ không hợp lệ.',
    confirmDelCode: (c: string) => `Gõ lại mã «${c}» để xóa bản vẽ. Bản vẽ vào Thùng rác 30 ngày (khôi phục được cùng vị trí cảm biến).`, deleted: (c: string) => `Đã xóa ${c} – vào Thùng rác.`,
    // DH-2 (bộ bản vẽ 7.1–7.6): cây · thẻ · trạng thái · thuộc tính
    setTitle: 'Bộ bản vẽ', search: 'Tìm bản vẽ, lý trình, mã cảm biến', alarmOnly: 'Chỉ bản vẽ có cảnh báo', gTMB: 'Tổng mặt bằng', gMCD: 'Mặt cắt dọc', gMCN: 'Mặt cắt ngang · theo tuyến',
    prev: 'Bản vẽ trước (PgUp)', next: 'Bản vẽ sau (PgDn)', snap: 'Bắt điểm', props: 'Thuộc tính', group: 'Nhóm', code: 'Mã', block: 'Khối', crsL: 'Hệ tọa độ', alarming: 'Đang có cảnh báo',
    noAlarm: 'Không có cảm biến đang vượt ngưỡng.', clickSection: 'Bấm đường cắt để mở mặt cắt', treeFoot: (n: number, s: number) => `${n} bản vẽ · ${s} cảm biến đã đặt · PgUp / PgDn: sang bản vẽ trước / sau`,
    emptyTitle: 'Dự án chưa có bản vẽ', emptyText: 'Thêm Tổng mặt bằng (DWG / DXF / ảnh) rồi các mặt cắt dọc, mặt cắt ngang theo tuyến.', toMapBtn: 'Xem trên Bản đồ', scaleL: 'Tỷ lệ',
    lineL: 'Tuyến', viewL: 'Hướng nhìn', zoomTo: 'Bấm dòng: phóng tới cảm biến trên bản vẽ.',
  },
  en: {
    toMap: '⇄ Map', drawing: 'Drawing', none: 'No drawing yet.', upload: '+ Drawing', name: 'Drawing name', kind: 'Type', plan: 'Plan', section: 'Section',
    crs: 'Coordinate system (plan)', crsNone: 'Unknown – place sensors by drag & drop', unit: 'Drawing unit', unitAuto: 'From drawing', send: 'Upload', sending: 'Converting drawing…',
    file: 'File (.dwg .dxf .png .jpg – export PDF pages to images)', del: 'Delete drawing', confirmDel: 'Delete this drawing?', fit: 'Fit', settings: 'Properties', save: 'Save',
    layers: 'Layers', zoomWin: 'Zoom window', zoomHint: 'Drag a rectangle to zoom to that area (Esc to cancel)', snapEnd: 'endpoint', snapInt: 'intersection', snapNear: 'on line', measure: 'Measure', measuring: 'Click 2 points to measure (Esc to quit)', dist: 'Distance', az: 'Azimuth', slope: 'Slope',
    sensors: (n: number) => `${n} sensors on the drawing`, open: 'Open data', loading: 'Loading drawing…',
    place: 'Place sensors', placeHint: 'Drag a sensor from the list onto the drawing; drag a placed sensor to move it. Right-click a sensor to remove it.', unplaced: 'Not placed',
    toSurvey: (c: string) => `Write this position into the survey record of ${c} (the map follows)?`, surveyOk: 'Written to the survey record.', surveyPending: 'Survey record created – awaiting approval by another AITOGY account.',
    georef: 'Georeference', grHint: (n: number) => `Georeference: click point ${n} on the image, then enter its real coordinates.`, grX: (n: number) => `Point ${n} – X (East / chainage), m`, grY: (n: number) => `Point ${n} – Y (North / elevation), m`,
    draw: 'Markup', line: 'Line', poly: 'Area', text: 'Text', color: 'Colour', finish: 'Finish (Enter)', undo: 'Undo last', clear: 'Clear all', drawHint: 'Click points; Enter / double-click finishes the stroke.', textAsk: 'Text:',
    print: 'Print', printSet: 'Print whole set (PDF)', printingSet: (i: number, n: number) => `Printing sheet ${i}/${n}…`, printSetHint: 'One A3 page per sheet with a title block, in drawing-tree order', scale: 'Scale', paper: 'Paper', doPrint: 'Print / save PDF', chainage: 'Chainage (m)', elevation: 'Elevation (m)', water: 'Water line (piezometers)', north: 'N',
    project: 'Project', removed: 'Removed from the drawing.',
    replace: 'Replace file…', replaceHint: 'Upload a new file to replace the old one – sensor positions and markup are kept', replaced: 'Drawing file replaced – sensor positions and markup kept.',
    writeSurvey: 'Write position to the survey record (second-person approval)', writeSurveyNote: 'The position is written to the survey record as a draft – another admin must approve it.',
    enterCoord: 'Enter coordinates', remove: 'Remove', done: 'Done (Esc)', removedCode: (c: string) => `${c} removed from the drawing (sensor kept).`, badCoord: 'Invalid coordinates.',
    confirmDelCode: (c: string) => `Type «${c}» to delete the drawing. It goes to the Trash for 30 days (restorable with sensor positions).`, deleted: (c: string) => `${c} deleted – moved to Trash.`,
    setTitle: 'Drawing set', search: 'Search drawing, chainage, sensor code', alarmOnly: 'Drawings with alarms only', gTMB: 'Site plan', gMCD: 'Longitudinal sections', gMCN: 'Cross sections · by line',
    prev: 'Previous drawing (PgUp)', next: 'Next drawing (PgDn)', snap: 'Snap', props: 'Properties', group: 'Group', code: 'Code', block: 'Block', crsL: 'Coordinate system', alarming: 'In alarm',
    noAlarm: 'No sensor exceeds a threshold.', clickSection: 'Click the section line to open the section', treeFoot: (n: number, s: number) => `${n} drawings · ${s} sensors placed · PgUp / PgDn: previous / next drawing`,
    emptyTitle: 'This project has no drawings yet', emptyText: 'Add the site plan (DWG / DXF / image), then longitudinal and cross sections along the lines.', toMapBtn: 'View on map', scaleL: 'Scale',
    lineL: 'Line', viewL: 'View', zoomTo: 'Click a row to zoom to the sensor on the drawing.',
  },
}

interface Vec { layers: { n: string; c?: number | null; k: number }[]; items: { k: 'L' | 'G' | 'P' | 'T'; l: number; c?: number; p: number[]; t?: string }[]; bbox: number[] }
interface Georef { px1: number; py1: number; x1: number; y1: number; px2: number; py2: number; x2: number; y2: number }
interface Mark { k: 'L' | 'G' | 'T'; p: number[]; c: string; t?: string }
interface Sheet { scaleH?: number | null; scaleV?: number | null; group?: 'TMB' | 'MCD' | 'MCN'; code?: string | null; chainage?: string | null; chainageM?: number | null; block?: string | null; sensorCount?: number; lineId?: string | null; viewDir?: string | null
  drawingId: string; name: string; kind: 'PLAN' | 'SECTION'; sourceType: 'CAD' | 'IMAGE'; crsId: string | null; bbox: number[]; itemCount: number; sha256: string
  georef: Georef | null; markup: Mark[] | null }
interface SPoint { quantityTerm?: string | null; pointId: string; code: string; name: string; pointType: string; x: number; y: number; source?: string; elevation?: number | null; measurementIds: string[] }
interface Live { measurementId: string; value: number | null; unit: string | null; measuredAtUtc: string; alarm: { level: string; label: string; rank: number } | null }

const ACI: Record<number, string> = { 1: '#e53935', 2: '#f9a825', 3: '#2e7d32', 4: '#00838f', 5: '#1565c0', 6: '#8e24aa', 8: '#808080', 9: '#b0b0b0' }
const COLORS = ['#d32f2f', '#1565c0', '#2e7d32', '#ef6c00', '#6a1b9a', '#000000']
const SCALES = [100, 200, 500, 1000, 2000, 5000, 10000]
const PAPERS: Record<string, [number, number]> = { A4: [297, 210], A3: [420, 297] } // ngang, mm

/** Phép đồng dạng nắn ảnh: điểm ảnh → mét (trùng máy chủ DrawingGeoref.Apply) – trả hệ số a, b của w = a·z + b, z = (px, −py). */
function sim(g: Georef) {
  const z1r = g.px1, z1i = -g.py1, dzr = g.px2 - g.px1, dzi = -(g.py2 - g.py1), dwr = g.x2 - g.x1, dwi = g.y2 - g.y1
  const den = dzr * dzr + dzi * dzi
  const ar = (dwr * dzr + dwi * dzi) / den, ai = (dwi * dzr - dwr * dzi) / den
  return { ar, ai, br: g.x1 - (ar * z1r - ai * z1i), bi: g.y1 - (ar * z1i + ai * z1r) }
}
function pixelOf(g: Georef, x: number, y: number): [number, number] {
  const { ar, ai, br, bi } = sim(g); const wr = x - br, wi = y - bi; const den = ar * ar + ai * ai
  const zr = (wr * ar + wi * ai) / den, zi = (wi * ar - wr * ai) / den
  return [zr, -zi]
}
/** Mực nước từ giá trị hiện thời của áp kế: đơn vị m → cao độ mực nước; kPa / kg/cm² / bar / MPa → cao độ đặt áp kế + cột nước. */

export function DrawingView({ me, go }: { me: Me; go: (route: string) => void }) {
  const lang = useContext(LangContext)
  const L = lang === 'en' ? T.en : T.vi
  const admin = me.role === 'AITOGY_ADMIN'
  const [project, setProject] = useSharedProject()
  const [sheets, setSheets] = useState<Sheet[]>([])
  const [sel, setSel] = useState<string>('')
  const sheet = sheets.find(s => s.drawingId === sel) ?? null
  const [tabs, setTabs] = useState<string[]>([])
  const [q, setQ] = useState('')
  const [snapOn, setSnapOn] = useState(true)
  const [cursor, setCursor] = useState<[number, number] | null>(null)
  const [secLines, setSecLines] = useState<{ drawingId: string; code: string; chainage: string; a: number[]; b: number[]; center: number[] }[]>([])
  const keepView = useRef(false)
  const loaded = useRef('') // bản vẽ đã tải xong nền + cảm biến (in cả bộ chờ cờ này)
  const [writeSurvey, setWriteSurvey] = useState(false) // DH-3 (7.4 – 33): ghi vị trí vào hồ sơ tọa độ cho CẢ phiên đặt
  const [picked, setPicked] = useState<SPoint | null>(null)
  const [coordDlg, setCoordDlg] = useState<{ x: string; y: string } | null>(null)
  const open = (id: string) => { setTabs(t => t.includes(id) ? t : [...t, id]); setSel(id) }
  const groupOf = (x: Sheet) => x.group ?? (x.kind === 'SECTION' ? 'MCN' : 'TMB')
  const [vec, setVec] = useState<Vec | null>(null)
  const [img, setImg] = useState<HTMLImageElement | null>(null)
  const [hidden, setHidden] = useState<Set<number>>(new Set())
  const [pts, setPts] = useState<SPoint[]>([])
  const [unplaced, setUnplaced] = useState<SPoint[]>([])
  const [live, setLive] = useState<Map<string, Live>>(new Map())
  const [note, setNote] = useState<string | null>(null)
  const [info, setInfo] = useState<string | null>(null)
  const [err, setErr] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [up, setUp] = useState<{ file: File | null; name: string; kind: 'PLAN' | 'SECTION'; crs: string; unit: string } | null>(null)
  const [meta, setMeta] = useState<{ name: string; kind: 'PLAN' | 'SECTION'; crs: string; group: string; code: string; line: string; chainage: string; block: string; view: string; sh: string; sv: string } | null>(null)
  const [lines, setLines] = useState<{ lineId: string; code: string; name: string }[]>([])
  const [crsList, setCrsList] = useState<{ id: string; name: string }[]>([])
  type Mode = '' | 'measure' | 'place' | 'georef' | 'draw' | 'zoom'
  const [mode, setMode] = useState<Mode>('')
  const [mpts, setMpts] = useState<[number, number][]>([])
  const [gr, setGr] = useState<{ px: number; py: number; x: number; y: number }[]>([])
  const [marks, setMarks] = useState<Mark[]>([])
  const [pen, setPen] = useState<{ k: 'L' | 'G' | 'T'; c: string; p: number[] }>({ k: 'L', c: COLORS[0], p: [] })
  const [hover, setHover] = useState<SPoint | null>(null)
  const [printDlg, setPrintDlg] = useState<{ scale: number; paper: string } | null>(null)
  const cv = useRef<HTMLCanvasElement>(null)
  const view = useRef({ cx: 0, cy: 0, s: 1 })
  const [tick, setTick] = useState(0)
  const redraw = () => setTick(t => t + 1)

  // DH-2: dự án chọn ở khung (khung 01) – màn hình không còn ô chọn dự án riêng
  const [projList, setProjList] = useState<Project[]>([]) // tên dự án cho khung tên bản in
  useEffect(() => { api.projects().then(ps => { setProjList(ps); if (!project && ps[0]) setProject(ps[0].projectId) }, e => setErr((e as Error).message)) }, []) // eslint-disable-line react-hooks/exhaustive-deps
  const j = async <R,>(url: string, init?: RequestInit): Promise<R> => {
    const r = await fetch(url, { credentials: 'same-origin', ...init, headers: { 'X-Aito-Csrf': '1', ...(init?.headers ?? {}) } })
    const body = r.status === 204 ? null : await r.json().catch(() => null)
    if (!r.ok) throw new Error((body as { detail?: string; title?: string } | null)?.detail ?? (body as { title?: string } | null)?.title ?? `HTTP ${r.status}`)
    return body as R
  }
  const loadSheets = useCallback(async () => {
    if (!project) return
    try { const list = await j<Sheet[]>(`/api/v1/projects/${project}/drawings`); setSheets(list); setSel(s => list.some(x => x.drawingId === s) ? s : list[0]?.drawingId ?? '') }
    catch (e) { setErr((e as Error).message) }
  }, [project]) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { setVec(null); setImg(null); setPts([]); setTabs([]); void loadSheets() }, [loadSheets])
  useEffect(() => { if (sel) setTabs(t => t.includes(sel) ? t : [...t, sel]) }, [sel])
  // DH-1/2: đường cắt tự sinh trên Tổng mặt bằng
  useEffect(() => {
    setSecLines([])
    if (!project || !sel || !sheet || groupOf(sheet) !== 'TMB') return
    j<{ sections: { drawingId: string; code: string; chainage: string; a: number[]; b: number[]; center: number[] }[] }>(`/api/v1/projects/${project}/drawings/${sel}/section-lines`)
      .then(r => setSecLines(r.sections), () => undefined)
  }, [project, sel, sheet?.group]) // eslint-disable-line react-hooks/exhaustive-deps
  /** PgUp / PgDn: bản vẽ trước / sau theo thứ tự cây; giữa hai mặt cắt ngang giữ tỷ lệ và vị trí xem để so sánh. */
  const step = (d: number) => {
    if (!sheet) return
    const i = sheets.findIndex(x => x.drawingId === sheet.drawingId); const n = sheets[i + d]
    if (!n) return
    keepView.current = groupOf(sheet) === 'MCN' && groupOf(n) === 'MCN'
    open(n.drawingId)
  }

  const fit = useCallback((b: number[]) => {
    const c = cv.current; if (!c) return
    const w = c.clientWidth, h = c.clientHeight
    view.current = { cx: (b[0] + b[2]) / 2, cy: (b[1] + b[3]) / 2, s: Math.max(1e-6, 0.9 * Math.min(w / Math.max(1e-6, b[2] - b[0]), h / Math.max(1e-6, b[3] - b[1]))) }
    redraw()
  }, [])

  const loadSensors = useCallback(async () => {
    if (!project || !sel) return
    const s = await j<{ note: string | null; points: SPoint[]; unplaced: SPoint[] }>(`/api/v1/projects/${project}/drawings/${sel}/sensors`)
    setPts(s.points); setUnplaced(s.unplaced); setNote(s.note)
  }, [project, sel]) // eslint-disable-line react-hooks/exhaustive-deps

  // tải nền (vector / ảnh) + cảm biến của bản vẽ đang chọn
  useEffect(() => {
    if (!project || !sel || !sheet) return
    let off = false
    setBusy(true); setErr(null); setVec(null); setImg(null); setMode(''); setMarks(sheet.markup ?? [])
    const url = `/api/v1/projects/${project}/drawings/${sel}/vector`
    const bg = sheet.sourceType === 'IMAGE'
      ? new Promise<void>((res, rej) => { const im = new Image(); im.onload = () => { if (!off) setImg(im); res() }; im.onerror = () => rej(new Error('image')); im.src = url })
      : j<Vec>(url).then(v => { if (!off) { setVec(v); setHidden(new Set()) } })
    Promise.all([bg, loadSensors()]).then(() => { if (off) return; loaded.current = sel; if (keepView.current) { keepView.current = false; redraw() } else fit(sheet.bbox) }, e => !off && setErr((e as Error).message)).finally(() => !off && setBusy(false))
    return () => { off = true }
  }, [project, sel, sheet?.sha256, sheet?.georef?.x1, fit, loadSensors]) // eslint-disable-line react-hooks/exhaustive-deps

  const loadLive = useCallback(async () => {
    if (!project) return
    try { const r = await j<{ values: Live[] }>(`/api/v1/projects/${project}/latest`); setLive(new Map(r.values.map(v => [v.measurementId, v]))) } catch { /* giữ số cũ */ }
  }, [project]) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { void loadLive() }, [loadLive])
  useLive(project, () => { void loadLive() })

  const anyAlarm = useMemo(() => pts.some(p => p.measurementIds.some(m => (live.get(m)?.alarm?.rank ?? 0) >= 3)), [pts, live]) // DH-2: không nhấp nháy mặc định – chỉ Đỏ
  useEffect(() => { if (!anyAlarm) return; const h = window.setInterval(redraw, 600); return () => window.clearInterval(h) }, [anyAlarm])

  const isSection = sheet?.kind === 'SECTION'
  // DH-3 (bộ bản vẽ trang 23): mực nước trên mặt cắt nối MNTL → các áp kế → MNHL; cao độ đầu đo lấy từ HỒ SƠ VỊ TRÍ (y trên bản vẽ chỉ khi chưa có)
  const [roles, setRoles] = useState<{ measurementId: string; role: string }[]>([])
  useEffect(() => { if (!project) return; j<{ measurementId: string; role: string }[]>(`/api/v1/projects/${project}/series-roles`).then(setRoles, () => setRoles([])) }, [project]) // eslint-disable-line react-hooks/exhaustive-deps
  const waterLine = useMemo(() => {
    if (!isSection || !sheet) return [] as [number, number][]
    const piezo = pts.filter(p => p.pointType === 'VW_PIEZOMETER' || /PZ|piezo/i.test(p.code)).map(p => {
      const h = p.measurementIds.map(m => headOf(live.get(m), p.elevation ?? p.y)).find(v => v != null)
      return h == null ? null : [p.x, h] as [number, number]
    }).filter((x): x is [number, number] => !!x).sort((a, b) => a[0] - b[0])
    const level = (role: string) => roles.filter(r => r.role === role).map(r => live.get(r.measurementId)?.value).find((v): v is number => v != null)
    const up = level('RESERVOIR_UP'), down = level('RESERVOIR_DOWN')
    const downstreamRight = sheet.viewDir !== 'UPSTREAM' // nhìn về hạ lưu: thượng lưu bên trái
    const [x0, x1] = [sheet.bbox[0], sheet.bbox[2]]
    const start = up == null ? [] : [[downstreamRight ? x0 : x1, up] as [number, number]]
    const end = down == null ? [] : [[downstreamRight ? x1 : x0, down] as [number, number]]
    const line = [...start, ...piezo, ...end]
    return downstreamRight ? line : line.reverse()
  }, [isSection, sheet, pts, live, roles])

  /** Vẽ toàn bộ lên một ngữ cảnh 2D theo khung nhìn (dùng chung màn hình + bản in). */
  const paint = useCallback((g: CanvasRenderingContext2D, w: number, h: number, v: { cx: number; cy: number; s: number }, o: { fg: string; bg: string; dpr: number; print?: boolean }) => {
    const S = (x: number, y: number) => [w / 2 + (x - v.cx) * v.s, h / 2 - (y - v.cy) * v.s] as const
    g.fillStyle = o.bg; g.fillRect(0, 0, w, h)
    if (img && sheet?.georef) {
      const { ar, ai, br, bi } = sim(sheet.georef)
      g.save()
      g.setTransform(o.dpr * v.s * ar, -o.dpr * v.s * ai, o.dpr * v.s * ai, o.dpr * v.s * ar, o.dpr * (w / 2 + (br - v.cx) * v.s), o.dpr * (h / 2 - (bi - v.cy) * v.s))
      g.drawImage(img, 0, 0); g.restore()
    }
    // lưới mặt cắt: lý trình / cao độ
    if (isSection) {
      const step = [1, 2, 5, 10, 20, 50, 100, 200, 500].find(s => s * v.s >= 60) ?? 1000
      g.strokeStyle = o.fg + '22'; g.fillStyle = o.fg + 'aa'; g.font = '10px sans-serif'; g.lineWidth = 1
      const x0 = v.cx - w / 2 / v.s, x1 = v.cx + w / 2 / v.s, y0 = v.cy - h / 2 / v.s, y1 = v.cy + h / 2 / v.s
      for (let x = Math.ceil(x0 / step) * step; x <= x1; x += step) { const [sx] = S(x, 0); g.beginPath(); g.moveTo(sx, 0); g.lineTo(sx, h); g.stroke(); g.fillText(String(Math.round(x * 100) / 100), sx + 2, h - 4) }
      for (let y = Math.ceil(y0 / step) * step; y <= y1; y += step) { const [, sy] = S(0, y); g.beginPath(); g.moveTo(0, sy); g.lineTo(w, sy); g.stroke(); g.fillText(String(Math.round(y * 100) / 100), 2, sy - 2) }
    }
    const col = (aci?: number | null) => aci == null || aci === 7 ? o.fg : ACI[aci] ?? o.fg
    if (vec) for (const it of vec.items) {
      if (hidden.has(it.l)) continue
      const color = col(it.c ?? vec.layers[it.l]?.c); const p = it.p
      if (it.k === 'T') { if (v.s < 0.5 && !o.print) continue; const [sx, sy] = S(p[0], p[1]); g.fillStyle = color; g.font = '11px sans-serif'; g.fillText(it.t ?? '', sx, sy); continue }
      if (it.k === 'P') { const [sx, sy] = S(p[0], p[1]); g.fillStyle = color; g.fillRect(sx - 1.5, sy - 1.5, 3, 3); continue }
      g.strokeStyle = color; g.lineWidth = 1; g.beginPath()
      for (let i = 0; i < p.length; i += 2) { const [sx, sy] = S(p[i], p[i + 1]); if (i === 0) g.moveTo(sx, sy); else g.lineTo(sx, sy) }
      if (it.k === 'G') g.closePath(); g.stroke()
    }
    // DH-1/2: đường cắt tự sinh (bấm được → mở mặt cắt)
    if (secLines.length > 0) {
      g.strokeStyle = '#1667D9'; g.fillStyle = '#1667D9'; g.lineWidth = 1.5; g.setLineDash([10, 4, 2, 4]); g.font = 'bold 11px sans-serif'
      for (const sl of secLines) {
        const [ax, ay] = S(sl.a[0], sl.a[1]); const [bx, by] = S(sl.b[0], sl.b[1])
        g.beginPath(); g.moveTo(ax, ay); g.lineTo(bx, by); g.stroke()
        for (const [x, y] of [[ax, ay], [bx, by]]) { g.setLineDash([]); g.beginPath(); g.arc(x, y, 9, 0, Math.PI * 2); g.stroke(); g.fillText(sl.code.replace(/^MC-?/i, ''), x - 4, y + 4); g.setLineDash([10, 4, 2, 4]) }
        g.fillText(sl.chainage, ax + 12, ay - 6)
      }
      g.setLineDash([]); g.lineWidth = 1
    }
    // vẽ thêm
    const strokes = mode === 'draw' && pen.p.length > 0 ? [...marks, { k: pen.k, p: pen.p, c: pen.c } as Mark] : marks
    for (const m of strokes) {
      g.strokeStyle = m.c; g.fillStyle = m.c; g.lineWidth = 2
      if (m.k === 'T') { const [sx, sy] = S(m.p[0], m.p[1]); g.font = 'bold 13px sans-serif'; g.fillText(m.t ?? '', sx, sy); continue }
      g.beginPath(); for (let i = 0; i < m.p.length; i += 2) { const [sx, sy] = S(m.p[i], m.p[i + 1]); if (i === 0) g.moveTo(sx, sy); else g.lineTo(sx, sy) }
      if (m.k === 'G') { g.closePath(); g.globalAlpha = 0.15; g.fill(); g.globalAlpha = 1 }
      g.stroke(); g.lineWidth = 1
    }
    // đường mực nước (mặt cắt)
    if (waterLine.length >= 1) {
      g.strokeStyle = '#1e88e5'; g.lineWidth = 2.5; g.setLineDash([8, 4]); g.beginPath()
      waterLine.forEach(([x, y], i) => { const [sx, sy] = S(x, y); if (i === 0) g.moveTo(sx, sy); else g.lineTo(sx, sy) })
      g.stroke(); g.setLineDash([]); g.lineWidth = 1
      for (const [x, y] of waterLine) { const [sx, sy] = S(x, y); g.fillStyle = '#1e88e5'; g.beginPath(); g.moveTo(sx - 6, sy - 9); g.lineTo(sx + 6, sy - 9); g.lineTo(sx, sy - 1); g.fill(); g.font = '10px sans-serif'; g.fillText(y.toFixed(2), sx + 7, sy - 4) }
    }
    // cảm biến
    const blink = o.print ? false : Math.floor(Date.now() / 600) % 2 === 0
    for (const sp of pts) {
      const vals = sp.measurementIds.map(m => live.get(m)).filter((x): x is Live => !!x)
      const rank = vals.reduce((a, b) => Math.max(a, b.alarm?.rank ?? 0), 0)
      const fill = rank >= 3 ? '#d32f2f' : rank === 2 ? '#ef6c00' : rank === 1 ? '#f9a825' : vals.length ? '#2e7d32' : '#9e9e9e'
      const [sx, sy] = S(sp.x, sp.y)
      if (rank >= 3 && blink) { g.beginPath(); g.arc(sx, sy, 15, 0, Math.PI * 2); g.fillStyle = fill + '55'; g.fill() } // DH-2: chỉ Đỏ có quầng
      // Thư viện ký hiệu TCVN 8215:2009 (Phụ lục B): mặt bằng trên bản vẽ mặt bằng, mặt đứng trên mặt cắt; màu theo trạng thái. Không có ký hiệu → chấm tròn.
      const sym = kyHieuCho(sp)
      if (sym) {
        g.beginPath(); g.arc(sx, sy, 11, 0, Math.PI * 2); g.fillStyle = o.bg; g.fill()
        veKyHieu(g, sym, isSection ? 'elev' : 'plan', sx, sy, 20, fill)
      } else { g.beginPath(); g.arc(sx, sy, 6, 0, Math.PI * 2); g.fillStyle = fill; g.fill(); g.strokeStyle = o.bg; g.lineWidth = 2; g.stroke(); g.lineWidth = 1 }
      const main = vals.find(x => x.value != null)
      g.fillStyle = o.fg; g.font = 'bold 12px sans-serif'
      g.fillText(`${sp.code}${main ? `  ${soDo(main.value, main.unit)} ${main.unit ?? ''}` : ''}`, sx + 9, sy - 8) // DH-2: độ phân giải theo đại lượng
    }
    // đo
    if (mpts.length > 0 && !o.print) {
      g.strokeStyle = '#1565c0'; g.lineWidth = 2; g.beginPath()
      mpts.forEach(([x, y], i) => { const [sx, sy] = S(x, y); if (i === 0) g.moveTo(sx, sy); else g.lineTo(sx, sy) }); g.stroke(); g.lineWidth = 1
    }
  }, [img, sheet, isSection, vec, hidden, marks, mode, pen, waterLine, pts, live, mpts, secLines])

  // vẽ màn hình
  useEffect(() => {
    const c = cv.current; if (!c) return
    const dpr = window.devicePixelRatio || 1, w = c.clientWidth, h = c.clientHeight
    if (c.width !== Math.round(w * dpr) || c.height !== Math.round(h * dpr)) { c.width = Math.round(w * dpr); c.height = Math.round(h * dpr) }
    const g = c.getContext('2d')!; g.setTransform(dpr, 0, 0, dpr, 0, 0)
    const css = getComputedStyle(c)
    paint(g, w, h, view.current, { fg: css.getPropertyValue('--text').trim() || '#222', bg: css.getPropertyValue('--surface').trim() || '#fff', dpr })
  }, [paint, tick])

  useEffect(() => { const on = () => redraw(); window.addEventListener('resize', on); return () => window.removeEventListener('resize', on) }, [])

  const S = (x: number, y: number) => { const c = cv.current!; const v = view.current; return [c.clientWidth / 2 + (x - v.cx) * v.s, c.clientHeight / 2 - (y - v.cy) * v.s] as const }
  const W = (sx: number, sy: number) => { const c = cv.current!; const v = view.current; return [v.cx + (sx - c.clientWidth / 2) / v.s, v.cy - (sy - c.clientHeight / 2) / v.s] as const }
  // DH-3 (7.4): bắt điểm kiểu CAD – đầu mút → giao điểm → trên nét; chỉ mục lưới (không duyệt toàn bộ nét mỗi lần di chuột)
  const snapIx = useMemo(() => vec ? taoChiMuc(vec.items, hidden) : null, [vec, hidden])
  const snapHit = (wx: number, wy: number) => snapIx && snapOn ? batDiem(snapIx, wx, wy, 8 / view.current.s) : null
  const snap = (wx: number, wy: number): [number, number] => { const h = snapHit(wx, wy); return h ? [h.x, h.y] : [wx, wy] }
  const [snapMark, setSnapMark] = useState<{ sx: number; sy: number; kind: 'END' | 'INT' | 'NEAR' } | null>(null)
  const [zoomBox, setZoomBox] = useState<{ x0: number; y0: number; x1: number; y1: number } | null>(null)
  const hitPoint = (sx: number, sy: number) => pts.find(p => { const [px, py] = S(p.x, p.y); return Math.hypot(px - sx, py - sy) < 9 }) ?? null

  // ---- đặt cảm biến
  const savePlacement = async (p: SPoint, x: number, y: number) => {
    if (!project || !sel || !sheet) return
    try {
      await j(`/api/v1/projects/${project}/drawings/${sel}/placements/${p.pointId}`, { method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ x, y }) })
      await loadSensors()
      if (sheet.kind === 'PLAN' && sheet.crsId && writeSurvey) {
        const now = new Date().toISOString()
        const gv = await j<{ geometryId: string }>(`/api/v1/projects/${project}/geometries`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({
          objectKind: 'POINT', objectId: p.pointId, kind: 'DESIGN', sourceCrs: sheet.crsId, east: x, north: y, elevation: p.elevation ?? null, elevationType: null, verticalDatum: null,
          accuracyM: null, method: 'DESIGN_DRAWING', sourceDoc: `Bản vẽ ${sheet.name}`, sourceDate: now, effectiveFrom: now, note: 'Đặt bằng kéo thả trên màn hình Đồ họa' }) })
        // DH-3: bản ghi tọa độ ở trạng thái NHÁP – người thứ hai duyệt ở Bản đồ › hồ sơ tọa độ (trước đây tự duyệt, sai quy tắc hai người)
        void gv; setInfo(L.surveyPending)
      }
    } catch (e) { setErr((e as Error).message) }
  }
  const removePlacement = async (p: SPoint) => {
    if (!project || !sel) return
    const old = { x: p.x, y: p.y }
    try {
      await j(`/api/v1/projects/${project}/drawings/${sel}/placements/${p.pointId}`, { method: 'DELETE' }); await loadSensors(); setPicked(null)
      // DH-3 (7.4 – 36): gỡ khỏi bản vẽ (không xóa cảm biến) – hoàn tác trong ~10 giây
      notify(L.removedCode(p.code), async () => {
        await j(`/api/v1/projects/${project}/drawings/${sel}/placements/${p.pointId}`, { method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(old) })
        await loadSensors()
      })
    } catch (e) { setErr((e as Error).message) }
  }

  // ---- chuột
  const drag = useRef<{ x: number; y: number; moved: boolean; point: SPoint | null } | null>(null)
  const zPressed = useRef(0)
  const onDown = (e: React.PointerEvent) => {
    if (e.button !== 0) return
    const r = cv.current!.getBoundingClientRect()
    if (mode === 'zoom') { const sx = e.clientX - r.left, sy = e.clientY - r.top; setZoomBox({ x0: sx, y0: sy, x1: sx, y1: sy }); (e.target as Element).setPointerCapture(e.pointerId); return }
    drag.current = { x: e.clientX, y: e.clientY, moved: false, point: mode === 'place' && admin ? hitPoint(e.clientX - r.left, e.clientY - r.top) : null }
    ;(e.target as Element).setPointerCapture(e.pointerId)
  }
  const onMove = (e: React.PointerEvent) => {
    const r = cv.current!.getBoundingClientRect(); const sx = e.clientX - r.left, sy = e.clientY - r.top
    if (mode === 'zoom') { if (zoomBox) setZoomBox({ ...zoomBox, x1: sx, y1: sy }); return }
    if ((mode === 'measure' || mode === 'draw') && !drag.current) { const [wx, wy] = W(sx, sy); const h = snapHit(wx, wy); setSnapMark(h ? { sx: S(h.x, h.y)[0], sy: S(h.x, h.y)[1], kind: h.kind } : null) }
    const d = drag.current
    if (d) {
      const dx = e.clientX - d.x, dy = e.clientY - d.y
      if (Math.abs(dx) + Math.abs(dy) > 2) d.moved = true
      if (!d.moved) return
      if (d.point) { const [wx, wy] = W(sx, sy); setPts(ps => ps.map(p => p.pointId === d.point!.pointId ? { ...p, x: wx, y: wy } : p)); redraw(); return }
      view.current.cx -= dx / view.current.s; view.current.cy += dy / view.current.s; d.x = e.clientX; d.y = e.clientY; redraw(); return
    }
    const hit = hitPoint(sx, sy); if (hit?.pointId !== hover?.pointId) setHover(hit)
    setCursor(W(sx, sy) as [number, number])
  }
  const onUp = async (e: React.PointerEvent) => {
    const r = cv.current!.getBoundingClientRect(); const sx = e.clientX - r.left, sy = e.clientY - r.top
    if (mode === 'zoom' && zoomBox) { // phóng vùng: khung đủ lớn → vừa khung; bấm một điểm → phóng ×2 tại đó
      const b = zoomBox; setZoomBox(null)
      if (Math.abs(b.x1 - b.x0) > 6 && Math.abs(b.y1 - b.y0) > 6) { const [ax, ay] = W(Math.min(b.x0, b.x1), Math.max(b.y0, b.y1)); const [bx, by] = W(Math.max(b.x0, b.x1), Math.min(b.y0, b.y1)); fit([ax, ay, bx, by]) }
      else { const [wx, wy] = W(sx, sy); view.current = { cx: wx, cy: wy, s: view.current.s * 2 }; redraw() }
      return
    }
    const d = drag.current; drag.current = null
    const [wx, wy] = W(sx, sy)
    if (d?.moved) { if (d.point) await savePlacement(d.point, wx, wy); return }
    if (mode === 'measure') { const p = snap(wx, wy); setMpts(m => m.length >= 2 ? [p] : [...m, p]); return }
    if (mode === 'draw') {
      if (pen.k === 'T') { const t = await askText(L.textAsk); if (t) await saveMarks([...marks, { k: 'T', p: [wx, wy], c: pen.c, t }]); return }
      const p = snap(wx, wy); setPen({ ...pen, p: [...pen.p, p[0], p[1]] }); return
    }
    if (mode === 'georef' && sheet?.georef && gr.length < 2) {
      const [px, py] = pixelOf(sheet.georef, wx, wy)
      const n = gr.length + 1
      const xs = await askText(L.grX(n)); if (xs == null) return
      const ys = await askText(L.grY(n)); if (ys == null) return
      const x = Number(xs.replace(',', '.')), y = Number(ys.replace(',', '.'))
      if (!Number.isFinite(x) || !Number.isFinite(y)) return
      const next = [...gr, { px, py, x, y }]; setGr(next)
      if (next.length === 2 && project && sel) {
        try {
          await j(`/api/v1/projects/${project}/drawings/${sel}`, { method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ georef: {
            px1: next[0].px, py1: next[0].py, x1: next[0].x, y1: next[0].y, px2: next[1].px, py2: next[1].py, x2: next[1].x, y2: next[1].y } }) })
          setGr([]); setMode(''); await loadSheets()
        } catch (er) { setErr((er as Error).message); setGr([]) }
      }
      return
    }
    if (hover && mode === 'place' && admin) { setPicked(hover); return }
    if (hover && project) { openDataPage(project, { point: hover.pointId, measurement: hover.measurementIds[0] ?? null }); return }
    // DH-2: bấm đường cắt trên Tổng mặt bằng → mở mặt cắt đó (như siêu liên kết trong AutoCAD)
    const sx0 = e.clientX - r.left, sy0 = e.clientY - r.top
    for (const sl of secLines) {
      const [ax, ay] = S(sl.a[0], sl.a[1]); const [bx, by] = S(sl.b[0], sl.b[1])
      const L2 = (bx - ax) ** 2 + (by - ay) ** 2; const t = L2 ? Math.max(0, Math.min(1, ((sx0 - ax) * (bx - ax) + (sy0 - ay) * (by - ay)) / L2)) : 0
      if (Math.hypot(sx0 - (ax + t * (bx - ax)), sy0 - (ay + t * (by - ay))) < 8) { open(sl.drawingId); return }
    }
  }
  const onContext = (e: React.MouseEvent) => {
    if (mode !== 'place' || !admin) return
    e.preventDefault(); const r = cv.current!.getBoundingClientRect(); const p = hitPoint(e.clientX - r.left, e.clientY - r.top)
    if (p && p.source === 'MANUAL') void removePlacement(p)
  }
  const onWheel = (e: React.WheelEvent) => {
    const r = cv.current!.getBoundingClientRect(); const sx = e.clientX - r.left, sy = e.clientY - r.top
    const [wx, wy] = W(sx, sy); const v = view.current; v.s *= Math.exp(-e.deltaY * 0.0015); v.cx = wx - (sx - r.width / 2) / v.s; v.cy = wy + (sy - r.height / 2) / v.s; redraw()
  }
  const onDrop = (e: React.DragEvent) => {
    e.preventDefault(); const id = e.dataTransfer.getData('text/aito-point'); const p = unplaced.find(u => u.pointId === id) ?? pts.find(u => u.pointId === id); if (!p) return
    const r = cv.current!.getBoundingClientRect(); const [wx, wy] = W(e.clientX - r.left, e.clientY - r.top); void savePlacement(p, wx, wy)
  }

  // ---- vẽ thêm
  const saveMarks = async (m: Mark[]) => {
    if (!project || !sel) return
    try { await j(`/api/v1/projects/${project}/drawings/${sel}/markup`, { method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(m) }); setMarks(m); setPen(p => ({ ...p, p: [] })) }
    catch (e) { setErr((e as Error).message) }
  }
  const finishStroke = () => { if (pen.p.length >= 4 && pen.k !== 'T') void saveMarks([...marks, { k: pen.k, p: pen.p, c: pen.c }]); else setPen(p => ({ ...p, p: [] })) }
  useEffect(() => {
    const on = (e: KeyboardEvent) => {
      if (e.key === 'Escape') { setMode(''); setMpts([]); setGr([]); setPen(p => ({ ...p, p: [] })); setZoomBox(null) }
      if (e.key === 'Enter' && mode === 'draw') finishStroke()
      if ((e.target as HTMLElement)?.closest?.('input, textarea, select')) return
      if (e.key === 'PageUp') { e.preventDefault(); step(-1) }
      if (e.key === 'PageDown') { e.preventDefault(); step(1) }
      if (e.key.toLowerCase() === 'e' && zPressed.current && Date.now() - zPressed.current < 1500 && sheet) { fit(sheet.bbox); zPressed.current = 0 }
      zPressed.current = e.key.toLowerCase() === 'z' ? Date.now() : 0
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'p' && sheet) { e.preventDefault(); setPrintDlg({ scale: 500, paper: 'A3' }) }
    }
    window.addEventListener('keydown', on); return () => window.removeEventListener('keydown', on)
  }) // eslint-disable-line react-hooks/exhaustive-deps

  // ---- tải lên / thông tin
  const needCrs = async () => { if (crsList.length) return; try { const r = await j<{ crs: { id: string; name: string }[] }>('/api/v1/geoconvert/crs'); setCrsList(r.crs.map(c => ({ id: c.id, name: c.name }))) } catch { /* trống */ } }
  /** DH-3 (7.4 – 38): thay tệp bản vẽ – giữ vị trí cảm biến, vẽ thêm; máy chủ báo nếu khung lệch. */
  const replaceFile = async (f: File) => {
    if (!project || !sel || !sheet) return
    setBusy(true); setErr(null)
    try {
      const fd = new FormData()
      if (/\.(png|jpe?g|webp)$/i.test(f.name)) {
        const dim = await new Promise<[number, number]>((res, rej) => { const im = new Image(); im.onload = () => res([im.naturalWidth, im.naturalHeight]); im.onerror = rej; im.src = URL.createObjectURL(f) })
        fd.append('file', f, f.name); fd.append('width', String(dim[0])); fd.append('height', String(dim[1]))
      } else {
        let blob: Blob = f
        if (typeof CompressionStream !== 'undefined') try { blob = await new Response(f.stream().pipeThrough(new CompressionStream('gzip'))).blob() } catch { blob = f }
        fd.append('file', blob, f.name)
      }
      const r = await j<{ warning: string | null }>(`/api/v1/projects/${project}/drawings/${sel}/replace`, { method: 'POST', body: fd })
      await loadSheets()
      if (r.warning) setErr(r.warning); else setInfo(L.replaced)
    } catch (e) { setErr((e as Error).message) } finally { setBusy(false) }
  }
  const sendUpload = async () => {
    if (!up?.file || !project) return
    setBusy(true); setErr(null)
    try {
      const f = up.file; const isImg = /\.(png|jpe?g|webp)$/i.test(f.name)
      const fd = new FormData()
      if (isImg) {
        const dim = await new Promise<[number, number]>((res, rej) => { const im = new Image(); im.onload = () => res([im.naturalWidth, im.naturalHeight]); im.onerror = rej; im.src = URL.createObjectURL(f) })
        fd.append('file', f, f.name); fd.append('width', String(dim[0])); fd.append('height', String(dim[1]))
      } else {
        let blob: Blob = f
        if (typeof CompressionStream !== 'undefined') try { blob = await new Response(f.stream().pipeThrough(new CompressionStream('gzip'))).blob() } catch { blob = f }
        fd.append('file', blob, f.name)
      }
      fd.append('kind', up.kind); if (up.name.trim()) fd.append('name', up.name.trim()); if (up.crs && up.kind === 'PLAN') fd.append('crsId', up.crs); if (up.unit) fd.append('unitToMetre', up.unit)
      const res = await j<{ drawingId: string; sourceType: string }>(`/api/v1/projects/${project}/drawings`, { method: 'POST', body: fd })
      setUp(null); await loadSheets(); setSel(res.drawingId)
      if (res.sourceType === 'IMAGE') { setMode('georef'); setGr([]) }
    } catch (e) { setErr((e as Error).message) } finally { setBusy(false) }
  }
  const saveMeta = async () => {
    if (!meta || !project || !sel) return
    try {
      const num = (x: string) => x.trim() === '' ? null : Number(x.replace(',', '.'))
      await j(`/api/v1/projects/${project}/drawings/${sel}`, { method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ name: meta.name, kind: meta.kind, crsId: meta.crs || null, clearCrs: !meta.crs,
        // DH-2 (7.4): thuộc tính trong bộ bản vẽ
        group: meta.group, code: meta.code, lineId: meta.line || null, clearLine: !meta.line, chainage: meta.chainage, block: meta.block, viewDir: meta.view || null, scaleH: num(meta.sh), scaleV: num(meta.sv) }) })
      setMeta(null); await loadSheets(); await loadSensors()
    } catch (e) { setErr((e as Error).message) }
  }
  // DH-3 (7.4 – 39): xóa vào Thùng rác 30 ngày – gõ đúng mã bản vẽ để xác nhận; báo kèm Hoàn tác (khôi phục)
  const del = async () => {
    if (!project || !sel || !sheet) return
    const code = sheet.code ?? sheet.name
    const typed = await askText(L.confirmDelCode(code), { okLabel: L.del, danger: true, mustEqual: code })
    if (typed?.trim() !== code) return
    try {
      const r = await j<{ trashId: string }>(`/api/v1/projects/${project}/drawings/${sel}`, { method: 'DELETE' })
      await loadSheets()
      notify(L.deleted(code), async () => { await j(`/api/v1/trash/${r.trashId}/restore`, { method: 'POST' }); await loadSheets() })
    } catch (e) { setErr((e as Error).message) }
  }

  // ---- DH-3 (7.5): in PDF CẢ BỘ – mở lần lượt từng tờ theo thứ tự cây, vẽ như bản in (nền trắng, nét đen, vừa khung), máy chủ ghép PDF + khung tên
  const [batch, setBatch] = useState<{ ids: string[]; i: number; pages: { drawingId: string; scale: string; image: string }[]; back: string } | null>(null)
  const printSet = () => {
    if (sheets.length === 0) return
    if (sheets[0].drawingId !== sel) loaded.current = '' // tờ đầu đang mở sẵn thì dùng luôn
    setErr(null); setBatch({ ids: sheets.map(x => x.drawingId), i: 0, pages: [], back: sel }); setSel(sheets[0].drawingId)
  }
  useEffect(() => { if (batch && err) { setSel(batch.back); setBatch(null) } }, [err]) // eslint-disable-line react-hooks/exhaustive-deps -- tờ nào lỗi tải thì dừng, báo lỗi
  useEffect(() => {
    if (!batch || busy || sel !== batch.ids[batch.i] || loaded.current !== sel || !sheet) return
    const dpi = 150, pxPerMm = dpi / 25.4
    const w = Math.round(400 * pxPerMm), h = Math.round((297 - 20 - 18) * pxPerMm) // A3 ngang: lề 10 mm, khung tên 18 mm (như máy chủ)
    const c = document.createElement('canvas'); c.width = w; c.height = h
    const g = c.getContext('2d')!
    const b = sheet.bbox
    const sc = Math.max(1e-6, 0.95 * Math.min(w / Math.max(1e-6, b[2] - b[0]), h / Math.max(1e-6, b[3] - b[1]))) // px / m
    paint(g, w, h, { cx: (b[0] + b[2]) / 2, cy: (b[1] + b[3]) / 2, s: sc }, { fg: '#000000', bg: '#ffffff', dpr: 1, print: true })
    const n = Math.round(1000 * pxPerMm / sc)
    const nice = [10, 20, 25, 50, 100, 200, 250, 500, 1000, 2000, 2500, 5000, 10000, 20000, 50000].find(x => x >= n * 0.98) ?? n
    const pages = [...batch.pages, { drawingId: sel, scale: sheet.sourceType === 'IMAGE' ? '' : `≈1:${nice}`, image: c.toDataURL('image/jpeg', 0.88) }]
    if (batch.i + 1 < batch.ids.length) { loaded.current = ''; setBatch({ ...batch, i: batch.i + 1, pages }); setSel(batch.ids[batch.i + 1]); return }
    const back = batch.back
    setBatch(null); setSel(back)
    void (async () => {
      try {
        const res = await fetch(`/api/v1/projects/${project}/drawings/print-pdf`, { method: 'POST', credentials: 'same-origin',
          headers: { 'Content-Type': 'application/json', 'X-Aito-Csrf': '1' }, body: JSON.stringify({ paper: 'A3', pages }) })
        if (!res.ok) { const d = await res.json().catch(() => null); throw new Error(d?.detail ?? `HTTP ${res.status}`) }
        const blob = await res.blob()
        const name = /filename\*?=(?:UTF-8'')?"?([^";]+)/.exec(res.headers.get('Content-Disposition') ?? '')?.[1]
        const a = document.createElement('a'); a.href = URL.createObjectURL(blob); a.download = name ? decodeURIComponent(name) : 'bo-ban-ve.pdf'
        document.body.appendChild(a); a.click(); a.remove(); setTimeout(() => URL.revokeObjectURL(a.href), 5000)
      } catch (e) { setErr((e as Error).message) }
    })()
  }, [batch, busy, sel, tick]) // eslint-disable-line react-hooks/exhaustive-deps

  // ---- in theo tỷ lệ
  const doPrint = () => {
    if (!printDlg || !sheet) return
    const [pw, ph] = PAPERS[printDlg.paper]; const dpi = 150; const pxPerMm = dpi / 25.4
    const w = Math.round((pw - 20) * pxPerMm), h = Math.round((ph - 34) * pxPerMm) // lề 10 mm, khung tên 24 mm
    const c = document.createElement('canvas'); c.width = w; c.height = h
    const g = c.getContext('2d')!
    const v = { cx: view.current.cx, cy: view.current.cy, s: pxPerMm * 1000 / printDlg.scale } // px / m
    paint(g, w, h, v, { fg: '#000000', bg: '#ffffff', dpr: 1, print: true })
    // thước tỷ lệ + mũi tên Bắc
    const barM = [1, 2, 5, 10, 20, 50, 100, 200, 500, 1000].find(m => m * v.s >= 120) ?? 1000
    g.fillStyle = '#000'; g.fillRect(20, h - 30, barM * v.s, 6); g.font = '22px sans-serif'; g.fillText(`${barM} m`, 20, h - 40)
    if (!isSection) { g.beginPath(); g.moveTo(w - 40, 30); g.lineTo(w - 52, 70); g.lineTo(w - 28, 70); g.closePath(); g.fill(); g.fillText(L.north, w - 47, 95) }
    const pr = projList.find(p => p.projectId === project)
    const win = window.open('', '_blank'); if (!win) return
    win.document.write(`<!doctype html><html><head><meta charset="utf-8"><title>${sheet.name}</title><style>@page{size:${printDlg.paper} landscape;margin:10mm}
      body{margin:0;font-family:sans-serif}img{width:${pw - 20}mm;height:${ph - 34}mm;display:block;border:0.3mm solid #000}
      .tb{display:flex;justify-content:space-between;border:0.3mm solid #000;border-top:0;padding:2mm 3mm;font-size:9pt;height:20mm;box-sizing:border-box}
      .tb b{font-size:11pt}</style></head><body><img src="${c.toDataURL('image/png')}"><div class="tb"><div><b>${sheet.name}</b><br>${pr ? `${pr.code} – ${pr.name}` : ''}</div>
      <div>${L.scale} 1:${printDlg.scale} · ${printDlg.paper}<br>${sheet.kind === 'SECTION' ? L.section : L.plan}${sheet.crsId ? ` · ${sheet.crsId}` : ''}</div>
      <div>AitoGSM<br>${new Date().toLocaleString(lang === 'en' ? 'en-GB' : 'vi-VN')}</div></div><script>window.onload=()=>setTimeout(()=>window.print(),300)</script></body></html>`)
    win.document.close(); setPrintDlg(null)
  }

  const treeShown = (() => {
    const k = q.trim().toLowerCase()
    if (!k) return sheets
    return sheets.filter(x => [x.code, x.name, x.chainage, x.block].some(v => v?.toLowerCase().includes(k))
      || (x.drawingId === sel && pts.some(p => p.code.toLowerCase().includes(k))))
  })()
  const md = mpts.length === 2 ? (() => {
    const dx = mpts[1][0] - mpts[0][0], dy = mpts[1][1] - mpts[0][1]
    return { d: Math.hypot(dx, dy), az: ((Math.atan2(dx, dy) * 180 / Math.PI) + 360) % 360, slope: dx !== 0 ? dy / Math.abs(dx) * 100 : null }
  })() : null
  const azTxt = (a: number) => { const d = Math.floor(a), m = Math.floor((a - d) * 60), s = Math.round(((a - d) * 60 - m) * 60); return `${d}°${String(m).padStart(2, '0')}′${String(s).padStart(2, '0')}″` }
  const toggle = (m: Mode) => { setMode(mode === m ? '' : m); setMpts([]); setGr([]); setPen(p => ({ ...p, p: [] })); setZoomBox(null); setSnapMark(null) }
  const hint = mode === 'zoom' ? L.zoomHint : mode === 'measure' ? L.measuring : mode === 'place' ? L.placeHint : mode === 'georef' ? L.grHint(gr.length + 1) : mode === 'draw' ? L.drawHint : null

  return <div className="dv">
    <div className="dv-bar">
      <button type="button" className="small" onClick={() => go('ban-do')}>{L.toMap}</button>
      <button type="button" className="small" onClick={() => go('ban-do/3d')}>⇄ 3D</button>
      <button type="button" className="small" title={L.prev} aria-label={L.prev} disabled={!sheet} onClick={() => step(-1)}><Icon name="ChevronLeft" size={14} /></button>
      <button type="button" className="small" title={L.next} aria-label={L.next} disabled={!sheet} onClick={() => step(1)}><Icon name="ChevronRight" size={14} /></button>
      <button type="button" className={'small' + (snapOn ? ' primary' : '')} onClick={() => setSnapOn(v => !v)}>{L.snap}</button>
      <button type="button" className="small" onClick={() => sheet && fit(sheet.bbox)} disabled={!sheet}>⤢ {L.fit}</button>
      <button type="button" className={'small' + (mode === 'zoom' ? ' primary' : '')} onClick={() => toggle('zoom')} disabled={!sheet} title={L.zoomHint}>⬚ {L.zoomWin}</button>
      <button type="button" className={'small' + (mode === 'measure' ? ' primary' : '')} onClick={() => toggle('measure')} disabled={!sheet}>📏 {L.measure}</button>
      <button type="button" className="small" onClick={() => setPrintDlg({ scale: 500, paper: 'A3' })} disabled={!sheet}>🖨 {L.print}</button>
      <button type="button" className="small" onClick={printSet} disabled={sheets.length === 0 || !!batch} title={L.printSetHint}>{batch ? L.printingSet(batch.i + 1, batch.ids.length) : '🖨 ' + L.printSet}</button>
      {admin && <>
        <button type="button" className={'small' + (mode === 'place' ? ' primary' : '')} onClick={() => toggle('place')} disabled={!sheet}>📍 {L.place}</button>
        <button type="button" className={'small' + (mode === 'draw' ? ' primary' : '')} onClick={() => toggle('draw')} disabled={!sheet}>✏ {L.draw}</button>
        {sheet?.sourceType === 'IMAGE' && <button type="button" className={'small' + (mode === 'georef' ? ' primary' : '')} onClick={() => toggle('georef')}>⊕ {L.georef}</button>}
        <button type="button" className="small" onClick={() => { void needCrs(); setUp({ file: null, name: '', kind: 'PLAN', crs: '', unit: '' }) }}>{L.upload}</button>
        {sheet && <button type="button" className="small" onClick={() => { void needCrs(); void j<{ lineId: string; code: string; name: string }[]>(`/api/v1/projects/${project}/monitoring-lines`).then(setLines, () => undefined)
          setMeta({ name: sheet.name, kind: sheet.kind, crs: sheet.crsId ?? '', group: groupOf(sheet), code: sheet.code ?? '', line: sheet.lineId ?? '', chainage: sheet.chainage ?? '', block: sheet.block ?? '', view: sheet.viewDir ?? '',
            sh: sheet.scaleH != null ? String(sheet.scaleH) : '', sv: sheet.scaleV != null ? String(sheet.scaleV) : '' }) }}>⚙ {L.settings}</button>}
        {sheet && <label className="button small" title={L.replaceHint}>{L.replace}<input type="file" hidden accept={sheet.sourceType === 'IMAGE' ? '.png,.jpg,.jpeg,.webp' : '.dwg,.dxf'}
          onChange={e => { const f = e.target.files?.[0]; e.target.value = ''; if (f) void replaceFile(f) }} /></label>}
        {sheet && <button type="button" className="small danger" onClick={() => void del()}>{L.del}</button>}
      </>}
      <span className="grow" />
      {pts.length > 0 && <span className="muted small">{L.sensors(pts.length)}</span>}
    </div>
    {err && <div className="alert err" onClick={() => setErr(null)}>{err}</div>}
    {info && <div className="alert ok small" onClick={() => setInfo(null)}>{info}</div>}
    {note && !hint && <div className="alert warn small">{note}</div>}
    {hint && <div className="muted small">{hint}{mode === 'measure' && md && <> · <b>{L.dist}: {md.d.toFixed(3)} m</b> · {L.az}: {azTxt(md.az)}{isSection && md.slope != null ? ` · ${L.slope}: ${md.slope.toFixed(2)} %` : ''}</>}</div>}
    {mode === 'draw' && <div className="dv-bar small">
      {(['L', 'G', 'T'] as const).map(k => <button key={k} type="button" className={'small' + (pen.k === k ? ' primary' : '')} onClick={() => setPen({ ...pen, k, p: [] })}>{k === 'L' ? L.line : k === 'G' ? L.poly : L.text}</button>)}
      <span>{L.color}:</span>{COLORS.map(c => <button key={c} type="button" className={'dv-swatch' + (pen.c === c ? ' on' : '')} style={{ background: c }} onClick={() => setPen({ ...pen, c })} aria-label={c} />)}
      <button type="button" className="small" onClick={finishStroke} disabled={pen.p.length < 4}>{L.finish}</button>
      <button type="button" className="small" onClick={() => void saveMarks(marks.slice(0, -1))} disabled={marks.length === 0}>{L.undo}</button>
      <button type="button" className="small danger" onClick={() => void saveMarks([])} disabled={marks.length === 0}>{L.clear}</button>
    </div>}
    {sheets.length === 0 && !busy && <section className="card dv-empty"><h3>{L.emptyTitle}</h3><p className="muted">{L.emptyText}</p>
      <div className="actions">{admin && <button type="button" className="primary" onClick={() => { void needCrs(); setUp({ file: null, name: '', kind: 'PLAN', crs: '', unit: '' }) }}>{L.upload}</button>}
        <button type="button" onClick={() => go('ban-do')}>{L.toMapBtn}</button></div></section>}
    <div className={'dv-body' + (sheets.length === 0 ? ' dv-hide' : '')}>
    <aside className="dv-tree">
      <b>{L.setTitle}</b>
      <input type="search" value={q} placeholder={L.search} aria-label={L.search} onChange={e => setQ(e.target.value)}
        onKeyDown={e => { if (e.key === 'Enter') { const f = treeShown[0]; if (f) open(f.drawingId) } }} />
      {(['TMB', 'MCD', 'MCN'] as const).map(gk => {
        const list = treeShown.filter(x => groupOf(x) === gk)
        return list.length === 0 ? null : <div key={gk} className="dv-group"><div className="dv-gh">{gk === 'TMB' ? L.gTMB : gk === 'MCD' ? L.gMCD : L.gMCN} <span className="muted">{list.length}</span></div>
          {list.map(x => <button key={x.drawingId} type="button" className={'dv-node' + (x.drawingId === sel ? ' on' : '')} onClick={() => open(x.drawingId)}>
            <span className="dv-nt"><b>{x.code ?? x.name}</b>{x.chainage ? ` · ${x.chainage}` : ''}<small className="muted">{[x.block, x.sourceType === 'IMAGE' ? 'IMG' : 'DWG/DXF'].filter(Boolean).join(' · ')}</small></span>
            <span className="dv-nc">{x.sensorCount ?? 0}</span></button>)}</div>
      })}
      <p className="muted small">{L.treeFoot(sheets.length, sheets.reduce((n, x) => n + (x.sensorCount ?? 0), 0))}</p>
    </aside>
    <div className="dv-center">
    <div className="dv-main">
      <canvas ref={cv} className={'dv-canvas' + (mode ? ' measuring' : hover ? ' hovering' : '')} onPointerDown={onDown} onPointerMove={onMove} onPointerUp={e => void onUp(e)}
        onWheel={onWheel} onContextMenu={onContext} onDoubleClick={() => mode === 'draw' && finishStroke()} onDragOver={e => mode === 'place' && e.preventDefault()} onDrop={onDrop}
        title={hover ? `${hover.code} – ${hover.name}${mode ? '' : ` · ${L.open}`}` : undefined} onPointerLeave={() => setSnapMark(null)} />
      {zoomBox && <div className="dv-zoombox" style={{ left: Math.min(zoomBox.x0, zoomBox.x1), top: Math.min(zoomBox.y0, zoomBox.y1), width: Math.abs(zoomBox.x1 - zoomBox.x0), height: Math.abs(zoomBox.y1 - zoomBox.y0) }} />}
      {snapMark && (mode === 'measure' || mode === 'draw') && <div className={'dv-snap ' + snapMark.kind.toLowerCase()} style={{ left: snapMark.sx, top: snapMark.sy }}
        title={snapMark.kind === 'END' ? L.snapEnd : snapMark.kind === 'INT' ? L.snapInt : L.snapNear} />}
      <div className="dv-layers">
        {mode === 'place' && admin && <>
          <label className="check small"><input type="checkbox" checked={writeSurvey} disabled={!sheet?.crsId || sheet.kind !== 'PLAN'} onChange={e => setWriteSurvey(e.target.checked)} /> {L.writeSurvey}</label>
          {picked && <div className="dv-picked"><b className="mono">{picked.code}</b>
            <button type="button" className="small" onClick={() => setCoordDlg({ x: picked.x.toFixed(3), y: picked.y.toFixed(3) })}>{L.enterCoord}</button>
            {picked.source === 'MANUAL' && <button type="button" className="small danger" onClick={() => void removePlacement(picked)}>{L.remove}</button>}</div>}
          <button type="button" className="small" onClick={() => { setMode(''); setPicked(null) }}>{L.done}</button>
          <b>{L.unplaced} ({unplaced.length})</b>
          {unplaced.map(u => <div key={u.pointId} className="dv-chip" draggable onDragStart={e => e.dataTransfer.setData('text/aito-point', u.pointId)} title={u.name}>📍 {u.code}</div>)}
          <hr /></>}
        {isSection && waterLine.length > 0 && <div className="small"><span className="dv-water" /> {L.water}</div>}
        {vec && <><b>{L.layers}</b>{vec.layers.map((l, i) => <label key={l.n} className="small">
          <input type="checkbox" checked={!hidden.has(i)} onChange={() => { const s = new Set(hidden); if (s.has(i)) s.delete(i); else s.add(i); setHidden(s) }} />
          <i style={{ background: l.c == null || l.c === 7 ? 'var(--text)' : ACI[l.c] ?? 'var(--text)' }} /> {l.n} <span className="muted">({l.k})</span></label>)}</>}
      </div>
      {busy && <div className="dv-busy muted">{up ? L.sending : L.loading}</div>}
    </div>
    <div className="dv-tabs">{tabs.map(id => { const x = sheets.find(s => s.drawingId === id); if (!x) return null
      return <span key={id} className={'dv-tab' + (id === sel ? ' on' : '')}><button type="button" onClick={() => setSel(id)}>{x.code ?? x.name}</button>
        <button type="button" className="icon" aria-label="×" onClick={() => { setTabs(t => t.filter(z => z !== id)); if (id === sel) { const rest = tabs.filter(z => z !== id); setSel(rest[rest.length - 1] ?? sel) } }}>×</button></span> })}</div>
    <div className="dv-status small">
      <span className="mono">{cursor ? (isSection ? `${L.chainage}: ${cursor[0].toFixed(2)} · ${L.elevation}: ${cursor[1].toFixed(2)}` : `E ${cursor[0].toFixed(2)} · N ${cursor[1].toFixed(2)}`) : '—'}</span>
      <span>{L.scaleL} 1:{Math.max(1, Math.round(1 / (view.current.s * 0.0002645833))).toLocaleString()}</span>
      <span className={'tag ' + (snapOn ? 'ok' : 'off')}>{L.snap}</span>
      {secLines.length > 0 && <span className="muted">{L.clickSection}</span>}
    </div>
    </div>
    <aside className="dv-props">
      <b>{L.props}</b>
      {sheet && <dl className="small"><dt>{L.code}</dt><dd>{sheet.code ?? sheet.name}</dd><dt>{L.group}</dt><dd>{groupOf(sheet) === 'TMB' ? L.gTMB : groupOf(sheet) === 'MCD' ? L.gMCD : L.gMCN}</dd>
        {sheet.chainage && <><dt>{L.chainage}</dt><dd className="mono">{sheet.chainage}</dd></>}{sheet.block && <><dt>{L.block}</dt><dd>{sheet.block}</dd></>}
        {sheet.crsId && <><dt>{L.crsL}</dt><dd>{sheet.crsId}</dd></>}<dt>{L.sensors(pts.length)}</dt><dd /></dl>}
      <b>{L.alarming}</b>
      {(() => { const al = pts.map(p => ({ p, v: p.measurementIds.map(m => live.get(m)).find(x => x?.alarm) })).filter(x => x.v)
        return al.length === 0 ? <p className="muted small">{L.noAlarm}</p> : <>{al.map(({ p, v }) => <button key={p.pointId} type="button" className="dv-al" onClick={() => { view.current.cx = p.x; view.current.cy = p.y; redraw() }}>
          <i className={'dv-dot ' + ((v!.alarm!.rank ?? 0) >= 3 ? 'r' : 'y')} /><b className="mono">{p.code}</b> <span className="mono">{soDo(v!.value, v!.unit)} {v!.unit}</span></button>)}<p className="muted small">{L.zoomTo}</p></> })()}
    
    </aside>
    </div>

    {up && <Modal title={L.upload} onClose={() => setUp(null)} footer={<div className="actions"><button type="button" onClick={() => setUp(null)}>✕</button>
      <button type="button" className="primary" disabled={!up.file || busy} onClick={() => void sendUpload()}>{busy ? L.sending : L.send}</button></div>}>
      <div className="form-grid">
        <label className="span2"><span className="field-label">{L.file}</span><input type="file" accept=".dwg,.dxf,.png,.jpg,.jpeg,.webp" onChange={e => setUp({ ...up, file: e.target.files?.[0] ?? null })} /></label>
        <label><span className="field-label">{L.name}</span><input value={up.name} maxLength={120} onChange={e => setUp({ ...up, name: e.target.value })} /></label>
        <label><span className="field-label">{L.kind}</span><select value={up.kind} onChange={e => setUp({ ...up, kind: e.target.value as 'PLAN' | 'SECTION' })}>
          <option value="PLAN">{L.plan}</option><option value="SECTION">{L.section}</option></select></label>
        {up.kind === 'PLAN' && <label className="span2"><span className="field-label">{L.crs}</span><select value={up.crs} onChange={e => setUp({ ...up, crs: e.target.value })}>
          <option value="">{L.crsNone}</option>{crsList.map(c => <option key={c.id} value={c.id}>{c.id} – {c.name}</option>)}</select></label>}
        <label><span className="field-label">{L.unit}</span><select value={up.unit} onChange={e => setUp({ ...up, unit: e.target.value })}>
          <option value="">{L.unitAuto}</option><option value="1">m</option><option value="0.001">mm</option><option value="0.01">cm</option></select></label>
      </div>
    </Modal>}

    {meta && <Modal title={L.settings} onClose={() => setMeta(null)} footer={<div className="actions"><button type="button" className="primary" onClick={() => void saveMeta()}>{L.save}</button></div>}>
      <div className="form-grid">
        <label><span className="field-label">{L.name}</span><input value={meta.name} maxLength={120} onChange={e => setMeta({ ...meta, name: e.target.value })} /></label>
        <label><span className="field-label">{L.kind}</span><select value={meta.kind} onChange={e => setMeta({ ...meta, kind: e.target.value as 'PLAN' | 'SECTION' })}>
          <option value="PLAN">{L.plan}</option><option value="SECTION">{L.section}</option></select></label>
        {meta.kind === 'PLAN' && <label className="span2"><span className="field-label">{L.crs}</span><select value={meta.crs} onChange={e => setMeta({ ...meta, crs: e.target.value })}>
          <option value="">{L.crsNone}</option>{crsList.map(c => <option key={c.id} value={c.id}>{c.id} – {c.name}</option>)}</select></label>}
        <label><span className="field-label">{L.group}</span><select value={meta.group} onChange={e => setMeta({ ...meta, group: e.target.value })}>
          <option value="TMB">{L.gTMB}</option><option value="MCD">{L.gMCD}</option><option value="MCN">{L.gMCN}</option></select></label>
        <label><span className="field-label">{L.code}</span><input value={meta.code} maxLength={40} placeholder="MC-2" onChange={e => setMeta({ ...meta, code: e.target.value })} /></label>
        {meta.group !== 'TMB' && <label><span className="field-label">{L.lineL}</span><select value={meta.line} onChange={e => setMeta({ ...meta, line: e.target.value })}>
          <option value="">—</option>{lines.map(l => <option key={l.lineId} value={l.lineId}>{l.code} – {l.name}</option>)}</select></label>}
        {meta.group === 'MCN' && <label><span className="field-label">{L.chainage}</span><input value={meta.chainage} placeholder="0+072" onChange={e => setMeta({ ...meta, chainage: e.target.value })} /></label>}
        {meta.group !== 'TMB' && <label><span className="field-label">{L.block}</span><input value={meta.block} maxLength={60} onChange={e => setMeta({ ...meta, block: e.target.value })} /></label>}
        {meta.group !== 'TMB' && <label><span className="field-label">{L.viewL}</span><select value={meta.view} onChange={e => setMeta({ ...meta, view: e.target.value })}>
          <option value="">—</option><option value="DOWNSTREAM">↓ DOWNSTREAM</option><option value="UPSTREAM">↑ UPSTREAM</option><option value="LEFT">← LEFT</option><option value="RIGHT">→ RIGHT</option></select></label>}
        {meta.group !== 'TMB' && <label><span className="field-label">{L.scaleL} H (1:…)</span><input className="num" value={meta.sh} placeholder="1000" onChange={e => setMeta({ ...meta, sh: e.target.value })} /></label>}
        {meta.group !== 'TMB' && <label><span className="field-label">{L.scaleL} V (1:…)</span><input className="num" value={meta.sv} placeholder="500" onChange={e => setMeta({ ...meta, sv: e.target.value })} /></label>}
      </div>
    </Modal>}

    {coordDlg && picked && <Modal title={`${L.enterCoord} · ${picked.code}`} onClose={() => setCoordDlg(null)} footer={<div className="actions">
      <button type="button" onClick={() => setCoordDlg(null)}>✕</button>
      <button type="button" className="primary" onClick={() => {
        const chain = /\+/.test(coordDlg.x) ? (() => { const m = coordDlg.x.trim().match(/^(\d+)\s*\+\s*(\d+(?:[.,]\d+)?)$/); return m ? Number(m[1]) * 1000 + Number(m[2].replace(',', '.')) : NaN })() : Number(coordDlg.x.replace(',', '.'))
        const yv = Number(coordDlg.y.replace(',', '.'))
        if (!Number.isFinite(chain) || !Number.isFinite(yv)) { setErr(L.badCoord); return }
        void savePlacement(picked, chain, yv); setCoordDlg(null)
      }}>{L.save}</button></div>}>
      <div className="form-grid">
        <label><span className="field-label">{isSection ? `${L.chainage} (0+072)` : 'E (X)'}</span><input className="num" value={coordDlg.x} onChange={e => setCoordDlg({ ...coordDlg, x: e.target.value })} /></label>
        <label><span className="field-label">{isSection ? L.elevation : 'N (Y)'}</span><input className="num" value={coordDlg.y} onChange={e => setCoordDlg({ ...coordDlg, y: e.target.value })} /></label>
      </div>
      {writeSurvey && !isSection && <p className="muted small">{L.writeSurveyNote}</p>}
    </Modal>}

    {printDlg && <Modal title={L.print} onClose={() => setPrintDlg(null)} footer={<div className="actions"><button type="button" className="primary" onClick={doPrint}>🖨 {L.doPrint}</button></div>}>
      <div className="form-grid">
        <label><span className="field-label">{L.scale}</span><select value={printDlg.scale} onChange={e => setPrintDlg({ ...printDlg, scale: Number(e.target.value) })}>
          {SCALES.map(s => <option key={s} value={s}>1:{s.toLocaleString()}</option>)}</select></label>
        <label><span className="field-label">{L.paper}</span><select value={printDlg.paper} onChange={e => setPrintDlg({ ...printDlg, paper: e.target.value })}>
          {Object.keys(PAPERS).map(p => <option key={p} value={p}>{p}</option>)}</select></label>
      </div>
    </Modal>}
  </div>
}
