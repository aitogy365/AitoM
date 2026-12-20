import { useCallback, useContext, useEffect, useMemo, useRef, useState } from 'react'
import { askConfirm, askText, notify } from '../actions'
import { Icon } from '../icons'
import { soDo } from '../so'
import { headOf } from '../dohoa'
import { kyHieuCho, veKyHieu } from '../kyhieu'
import { batDiem, taoChiMuc, type NetVe } from '../batdiem'
import { api, type AlarmItem, type AlarmRule, type Me, type Project } from '../api'
import { LangContext } from '../i18n'
import { openDataPage, openOnMap, useSharedProject } from '../nav'
import { useLive } from '../live'
import {
  buocLuoi, buocMoc, demChan, do2Diem, docLop, doDaiTuyen, ganKe, gioPhut, khoaLop, khungIn, locCay, lyTrinh, mocLyTrinh, mucCua, nhomLoai, phongDung, phuongVi,
  sim, soNhom, thuocTyLe, timCamBien, tronTyLe, tyLeChuan, tyLeMan, type Georef, type LopNho,
} from '../bobanve'
import { tuDien } from './dohoa/tudien'
import { groupOf, type Live, type Mark, type MetaIn, type MLine, type SecLine, type Sheet, type SPoint, type Summary, type Vec } from './dohoa/kieu'
import { DhCay, DhChuaDat } from './dohoa/DhCay'
import { DhProjectStats, DhSensorProps, DhSheetEdit, DhSheetProps, type EditForm } from './dohoa/DhThuocTinh'
import { AddDialog, CoordDialog, GeorefDialog, geomText, LinesDialog, PrintDialog, type AddForm, type LineDraft, type PrintOpts } from './dohoa/DhHop'

/**
 * Đồ họa – bộ bản vẽ kiểu AutoCAD (hồ sơ giao diện v3 «Đồ họa» 16/12/2026, mục 7.1–7.6; trước đó DH-1…3).
 * Bố cục: dải thẻ Bản đồ · Đồ họa · 3D – thanh lệnh 5 nhóm (Xem · Công cụ · Duyệt bộ · Xuất · Biên tập) – cây bộ bản vẽ (trái) – khung vẽ có thanh đầu
 * «‹ trước | mã · tên | sau ›» + huy hiệu – thẻ bản vẽ đang mở + thanh trạng thái (tọa độ, tỷ lệ, Bắt điểm · Lưới · Nhãn, giờ số đo) – ngăn Thuộc tính (phải).
 * Nền: DWG/DXF (vector) hoặc ảnh nắn 2 điểm. Mặt bằng (X Đông, Y Bắc) / mặt cắt (X lý trình hoặc khoảng cách, Y cao độ – tỷ lệ ngang / đứng riêng).
 * Từ điển vi/en riêng: dohoa/tudien.ts (CO_TU_DIEN_RIENG).
 */
const ACI: Record<number, string> = { 1: '#e53935', 2: '#f9a825', 3: '#2e7d32', 4: '#00838f', 5: '#1565c0', 6: '#8e24aa', 8: '#808080', 9: '#b0b0b0' }
const COLORS = ['#d32f2f', '#1565c0', '#2e7d32', '#ef6c00', '#6a1b9a', '#000000']
type Mode = '' | 'measure' | 'place' | 'draw' | 'zoom' | 'line'
const DEF_LOP: LopNho = { cad: [], sensors: true, markup: true, sections: true }
interface PaintOpts { fg: string; bg: string; dpr: number; print?: boolean; values?: boolean; decor?: boolean }
interface PrintPage { drawingId: string; scale: string; image: string; measuredAt: string | null; sensors: { code: string; value: string | null; level: string | null }[] | null }

export function DrawingView({ me, go }: { me: Me; go: (route: string) => void }) {
  const lang = useContext(LangContext)
  const L = tuDien(lang)
  const admin = me.role === 'AITOGY_ADMIN'
  const [project] = useSharedProject()
  const [projList, setProjList] = useState<Project[]>([])
  useEffect(() => { api.projects().then(setProjList, () => undefined) }, [])
  const proj = projList.find(p => p.projectId === project)
  const tz = proj?.timezone || 'Asia/Ho_Chi_Minh'

  const [sheets, setSheets] = useState<Sheet[]>([])
  const [loadedList, setLoadedList] = useState(false)
  const [sel, setSel] = useState('')
  const sheet = sheets.find(s => s.drawingId === sel) ?? null
  const grp = sheet ? groupOf(sheet) : 'TMB'
  const isSection = sheet?.kind === 'SECTION'
  const ex = sheet ? phongDung(sheet) : 1
  const xo = sheet?.xOriginM ?? 0
  const [tabs, setTabs] = useState<string[]>([])
  const [q, setQ] = useState('')
  const [alarmOnly, setAlarmOnly] = useState(false)
  const [snapOn, setSnapOn] = useState(true)
  const [gridOn, setGridOn] = useState(true)
  const [labelsOn, setLabelsOn] = useState(true)
  const [cursor, setCursor] = useState<[number, number] | null>(null)
  const [vec, setVec] = useState<Vec | null>(null)
  const [img, setImg] = useState<HTMLImageElement | null>(null)
  const [lop, setLop] = useState<LopNho>(DEF_LOP)
  const hidden = useMemo(() => new Set(lop.cad), [lop.cad])
  const [pts, setPts] = useState<SPoint[]>([])
  const [unplaced, setUnplaced] = useState<SPoint[]>([])
  const [codes, setCodes] = useState<{ pointId: string; code: string }[]>([])
  const [live, setLive] = useState<Map<string, Live>>(new Map())
  const [note, setNote] = useState<string | null>(null)
  const [info, setInfo] = useState<string | null>(null)
  const [err, setErr] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [lines, setLines] = useState<MLine[]>([])
  const [secData, setSecData] = useState<{ lines: MLine[]; sections: SecLine[] }>({ lines: [], sections: [] })
  const [miniSec, setMiniSec] = useState<{ lines: MLine[]; sections: SecLine[] } | null>(null)
  const [summary, setSummary] = useState<Summary | null>(null)
  const [crsList, setCrsList] = useState<{ id: string; name: string }[]>([])
  const [alarms, setAlarms] = useState<AlarmItem[]>([])
  const [rules, setRules] = useState<AlarmRule[] | null>(null)
  const [mode, setMode] = useState<Mode>('')
  const [mpts, setMpts] = useState<[number, number][]>([])
  const [marks, setMarks] = useState<Mark[]>([])
  const [pen, setPen] = useState<{ k: 'L' | 'G' | 'T'; c: string; p: number[] }>({ k: 'L', c: COLORS[0], p: [] })
  const [hover, setHover] = useState<SPoint | null>(null)
  const [hoverSec, setHoverSec] = useState<{ sl: SecLine; x: number; y: number } | null>(null)
  const [selPoint, setSelPoint] = useState<string | null>(null) // 7.1: chọn đồng bộ giữa các bản vẽ
  const [picked, setPicked] = useState<SPoint | null>(null)    // 7.4: thẻ nổi cảm biến đã đặt
  const [writeSurvey, setWriteSurvey] = useState(false)
  const [dragPoint, setDragPoint] = useState<SPoint | null>(null)
  const [dragTip, setDragTip] = useState<{ sx: number; sy: number; wx: number; wy: number; kind: string | null; tag?: number } | null>(null)
  const [layersOpen, setLayersOpen] = useState(false)
  const [addOpen, setAddOpen] = useState(false)
  const [grOpen, setGrOpen] = useState(false)
  const [coordOpen, setCoordOpen] = useState(false)
  const [printOpen, setPrintOpen] = useState(false)
  const [preview, setPreview] = useState<string | null>(null)
  const [linesOpen, setLinesOpen] = useState(false)
  const [lineDraft, setLineDraft] = useState<LineDraft | null>(null)
  const [linePts, setLinePts] = useState<number[][]>([])
  const [form, setForm] = useState<EditForm | null>(null)
  const pendingFocus = useRef<string | null>(null)
  const pendingGeoref = useRef<string | null>(null)
  const keepView = useRef(false)
  const loaded = useRef('')
  const cv = useRef<HTMLCanvasElement>(null)
  const view = useRef({ cx: 0, cy: 0, s: 1 })
  const ringHits = useRef<{ id: string; sx: number; sy: number }[]>([])
  const [tick, setTick] = useState(0)
  const redraw = () => setTick(t => t + 1)

  const j = async <R,>(url: string, init?: RequestInit): Promise<R> => {
    const r = await fetch(url, { credentials: 'same-origin', ...init, headers: { 'X-Aito-Csrf': '1', ...(init?.headers ?? {}) } })
    const body = r.status === 204 ? null : await r.json().catch(() => null)
    if (!r.ok) throw new Error((body as { detail?: string; title?: string } | null)?.detail ?? (body as { title?: string } | null)?.title ?? `HTTP ${r.status}`)
    return body as R
  }
  const jsonInit = (method: string, body: unknown): RequestInit => ({ method, headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) })
  const crsName = (id: string | null) => id ? crsList.find(c => c.id === id)?.name ?? id : null

  // ---- tải bộ bản vẽ, tuyến, thống kê, hồ sơ cảnh báo
  const loadSheets = useCallback(async () => {
    if (!project) return
    try {
      const list = await j<Sheet[]>(`/api/v1/projects/${project}/drawings`)
      setSheets(list); setLoadedList(true)
      setSel(s => list.some(x => x.drawingId === s) ? s : list[0]?.drawingId ?? '')
    } catch (e) { setErr((e as Error).message); setLoadedList(true) }
  }, [project]) // eslint-disable-line react-hooks/exhaustive-deps
  const loadLines = useCallback(async () => { if (project) try { setLines(await j<MLine[]>(`/api/v1/projects/${project}/monitoring-lines`)) } catch { setLines([]) } }, [project]) // eslint-disable-line react-hooks/exhaustive-deps
  const loadAlarms = useCallback(() => { api.openAlarms().then(a => setAlarms(a.filter(x => x.projectId === project)), () => undefined) }, [project])
  useEffect(() => {
    setVec(null); setImg(null); setPts([]); setTabs([]); setSheets([]); setLoadedList(false); setSelPoint(null); setRules(null); setMode('')
    void loadSheets(); void loadLines(); loadAlarms()
    if (project) j<Summary>(`/api/v1/projects/${project}/drawings/summary`).then(setSummary, () => setSummary(null))
  }, [loadSheets, loadLines, loadAlarms]) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { j<{ crs: { id: string; name: string }[] }>('/api/v1/geoconvert/crs').then(r => setCrsList(r.crs.map(c => ({ id: c.id, name: c.name }))), () => undefined) }, []) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { if (sel && !tabs.includes(sel)) setTabs(t => t.includes(sel) ? t : [...t, sel]) }, [sel, tabs])
  const open = (id: string) => { setTabs(t => t.includes(id) ? t : [...t, id]); setSel(id); setHoverSec(null); setPicked(null) }

  // ---- lớp: nhớ theo người dùng + bản vẽ (localStorage – lỗi thì dùng mặc định)
  useEffect(() => {
    if (!sel) return
    let v: LopNho | null = null
    try { v = docLop(localStorage.getItem(khoaLop(me.accountId, sel))) } catch { v = null }
    setLop(v ?? DEF_LOP)
  }, [sel, me.accountId])
  const saveLop = (v: LopNho) => { setLop(v); try { localStorage.setItem(khoaLop(me.accountId, sel), JSON.stringify(v)) } catch { /* bỏ qua */ } }

  // ---- đường cắt + tuyến trên TMB; sơ đồ vị trí thu nhỏ trên MCN
  const tmbId = sheets.find(s => groupOf(s) === 'TMB')?.drawingId ?? null
  const secKey = sheets.map(s => `${s.drawingId}:${s.lineId ?? ''}:${s.chainageM ?? ''}:${s.viewDir ?? ''}`).join('|') // đường cắt đồng bộ khi thêm / xóa / sửa mặt cắt
  useEffect(() => {
    setSecData({ lines: [], sections: [] })
    if (!project || !sel || !sheet || grp !== 'TMB') return
    j<{ lines: MLine[]; sections: SecLine[] }>(`/api/v1/projects/${project}/drawings/${sel}/section-lines`).then(setSecData, () => undefined)
  }, [project, sel, grp, lines, secKey]) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => {
    setMiniSec(null)
    if (!project || !tmbId || grp !== 'MCN') return
    j<{ lines: MLine[]; sections: SecLine[] }>(`/api/v1/projects/${project}/drawings/${tmbId}/section-lines`).then(setMiniSec, () => undefined)
  }, [project, tmbId, grp, lines, secKey]) // eslint-disable-line react-hooks/exhaustive-deps

  /** PgUp / PgDn / ↑ ↓: bản vẽ trước / sau theo thứ tự cây; giữa hai mặt cắt ngang giữ tỷ lệ và vị trí xem để so sánh. */
  const step = (d: number) => {
    if (!sheet) return
    const nb = ganKe(sheets, sheet.drawingId); const n = d < 0 ? nb.prev : nb.next
    if (!n) return
    keepView.current = groupOf(sheet) === 'MCN' && groupOf(n) === 'MCN'
    open(n.drawingId)
  }

  const fit = useCallback((b: number[], e = ex) => {
    const c = cv.current; if (!c) return
    const w = c.clientWidth, h = c.clientHeight
    view.current = { cx: (b[0] + b[2]) / 2, cy: (b[1] + b[3]) / 2, s: Math.max(1e-6, 0.9 * Math.min(w / Math.max(1e-6, b[2] - b[0]), h / Math.max(1e-6, (b[3] - b[1]) * e))) }
    redraw()
  }, [ex])

  const loadSensors = useCallback(async () => {
    if (!project || !sel) return
    const s = await j<{ note: string | null; points: SPoint[]; unplaced: SPoint[] }>(`/api/v1/projects/${project}/drawings/${sel}/sensors`)
    setPts(s.points); setUnplaced(s.unplaced); setNote(s.note)
    setCodes([...s.points, ...s.unplaced].map(p => ({ pointId: p.pointId, code: p.code })))
  }, [project, sel]) // eslint-disable-line react-hooks/exhaustive-deps

  // ---- tải nền (vector / ảnh) + cảm biến của bản vẽ đang chọn
  useEffect(() => {
    if (!project || !sel || !sheet) return
    let off = false
    setBusy(true); setErr(null); setVec(null); setImg(null); setMarks(sheet.markup ?? []); setMpts([])
    if (mode !== 'place') setMode('')
    const url = `/api/v1/projects/${project}/drawings/${sel}/vector`
    const bg = sheet.sourceType === 'IMAGE'
      ? new Promise<void>((res, rej) => { const im = new Image(); im.onload = () => { if (!off) setImg(im); res() }; im.onerror = () => rej(new Error('image')); im.src = url })
      : j<Vec>(url).then(v => { if (!off) setVec(v) })
    Promise.all([bg, loadSensors()]).then(() => {
      if (off) return
      loaded.current = sel
      if (keepView.current) { keepView.current = false; redraw() } else fit(sheet.bbox, phongDung(sheet))
      if (pendingGeoref.current === sel) { pendingGeoref.current = null; setGrOpen(true) }
    }, e => !off && setErr((e as Error).message)).finally(() => !off && setBusy(false))
    return () => { off = true }
  }, [project, sel, sheet?.sha256, sheet?.georef?.x1, sheet?.scaleH, sheet?.scaleV, loadSensors]) // eslint-disable-line react-hooks/exhaustive-deps

  // tìm cảm biến → mở bản vẽ có nó + phóng tới (sau khi tải xong)
  useEffect(() => {
    const id = pendingFocus.current
    if (!id || busy) return
    const p = pts.find(x => x.pointId === id)
    if (!p) return
    pendingFocus.current = null
    view.current = { cx: p.x, cy: p.y, s: Math.max(view.current.s, view.current.s * 2) }
    setSelPoint(p.pointId); redraw()
  }, [pts, busy])

  const loadLive = useCallback(async () => {
    if (!project) return
    try { const r = await j<{ values: Live[] }>(`/api/v1/projects/${project}/latest`); setLive(new Map(r.values.map(v => [v.measurementId, v]))) } catch { /* giữ số cũ */ }
  }, [project]) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { void loadLive() }, [loadLive])
  useLive(project, k => { void loadLive(); if (k === 'alarm') { loadAlarms(); void loadSheets() } })

  // mực nước: MNTL / MNHL từ vai trò chuỗi số (RESERVOIR_UP / RESERVOIR_DOWN); mực áp tại áp kế = cao độ đầu đo (hồ sơ vị trí) + cột nước
  const [roles, setRoles] = useState<{ measurementId: string; role: string }[]>([])
  useEffect(() => { if (!project) return; j<{ measurementId: string; role: string }[]>(`/api/v1/projects/${project}/series-roles`).then(setRoles, () => setRoles([])) }, [project]) // eslint-disable-line react-hooks/exhaustive-deps
  const level = useCallback((role: string) => roles.filter(r => r.role === role).map(r => live.get(r.measurementId)?.value).find((v): v is number => v != null) ?? null, [roles, live])
  const water = useMemo(() => {
    if (!isSection || !sheet) return null
    const piezo = pts.filter(p => nhomLoai(p) === 'PIEZO').map(p => {
      const h = p.measurementIds.map(m => headOf(live.get(m), p.elevation ?? p.y)).find(v => v != null)
      return h == null ? null : [p.x, h] as [number, number]
    }).filter((x): x is [number, number] => !!x).sort((a, b) => a[0] - b[0])
    return { piezo, up: level('RESERVOIR_UP'), down: level('RESERVOIR_DOWN') }
  }, [isSection, sheet, pts, live, level])

  /** Màu mức dùng chung (biến CSS --lv-*, --ok, --st-off). */
  const levelColors = () => {
    const css = cv.current ? getComputedStyle(cv.current) : null
    const v = (n: string, d: string) => css?.getPropertyValue(n).trim() || d
    return { red: v('--lv-red', '#c64040'), orange: v('--lv-orange', '#e08a00'), yellow: v('--lv-yellow', '#d4b000'), ok: v('--ok', '#159447'), none: v('--st-off', '#8a97a3'), brand: v('--brand', '#1667D9') }
  }
  const rings = useMemo(() => !sheet || grp !== 'MCD' ? [] : sheets.filter(s => groupOf(s) === 'MCN' && s.lineId && s.lineId === sheet.lineId && s.chainageM != null)
    .map(s => ({ id: s.drawingId, x: s.chainageM! - xo, n: (s.code ?? '').replace(/^\D+-?/, '') || '•', on: s.drawingId === sel })), [sheet, grp, sheets, xo, sel])
  const lastSection = useRef<string | null>(null)
  useEffect(() => { if (sheet && grp === 'MCN') lastSection.current = sheet.drawingId }, [sheet, grp])

  /** Vẽ toàn bộ lên một ngữ cảnh 2D theo khung nhìn (dùng chung màn hình + bản in). */
  const paint = useCallback((g: CanvasRenderingContext2D, w: number, h: number, v: { cx: number; cy: number; s: number }, o: PaintOpts) => {
    const S = (x: number, y: number) => [w / 2 + (x - v.cx) * v.s, h / 2 - (y - v.cy) * v.s * ex] as const
    const C = levelColors()
    const k = o.print ? 2 : 1 // bản in 150 dpi: chữ / nét to gấp đôi
    g.fillStyle = o.bg; g.fillRect(0, 0, w, h)
    if (img && sheet?.georef) {
      const { ar, ai, br, bi } = sim(sheet.georef)
      g.save()
      g.setTransform(o.dpr * v.s * ar, -o.dpr * v.s * ex * ai, o.dpr * v.s * ai, o.dpr * v.s * ex * ar, o.dpr * (w / 2 + (br - v.cx) * v.s), o.dpr * (h / 2 - (bi - v.cy) * v.s * ex))
      g.drawImage(img, 0, 0); g.restore()
    }
    const x0 = v.cx - w / 2 / v.s, x1 = v.cx + w / 2 / v.s, y0 = v.cy - h / 2 / (v.s * ex), y1 = v.cy + h / 2 / (v.s * ex)
    // lưới + nhãn trục: mặt cắt dọc «0+024», mặt cắt ngang khoảng cách (m), mặt bằng E / N
    if (gridOn) {
      const sx = buocLuoi(v.s, 60 * k), sy = buocLuoi(v.s * ex, 40 * k)
      g.strokeStyle = o.fg + '1f'; g.fillStyle = o.fg + '99'; g.font = `${10 * k}px ${isSection ? 'monospace' : 'sans-serif'}`; g.lineWidth = 1
      for (let x = Math.ceil(x0 / sx) * sx; x <= x1; x += sx) {
        const [px] = S(x, 0); g.beginPath(); g.moveTo(px, 0); g.lineTo(px, h); g.stroke()
        if (grp === 'MCD' && x + xo < -1e-9) continue
        g.fillText(grp === 'MCD' ? lyTrinh(x + xo, 0) : isSection ? soNhom(x, sx < 1 ? 1 : 0) : `E ${soNhom(x, 0)}`, px + 2, h - 4 * k)
      }
      for (let y = Math.ceil(y0 / sy) * sy; y <= y1; y += sy) {
        const [, py] = S(0, y); g.beginPath(); g.moveTo(0, py); g.lineTo(w, py); g.stroke()
        g.fillText(isSection ? soNhom(y, sy < 1 ? 1 : 0) : `N ${soNhom(y, 0)}`, 2, py - 2)
      }
      if (grp === 'MCN') { g.font = `${10 * k}px sans-serif`; g.fillText(L.elevAxis, 4, 12 * k); const t = L.xAxisTL; g.fillText(t, w - g.measureText(t).width - 6, h - 16 * k) }
    }
    const col = (aci?: number | null) => aci == null || aci === 7 ? o.fg : ACI[aci] ?? o.fg
    if (vec) for (const it of vec.items) {
      if (hidden.has(it.l)) continue
      const color = col(it.c ?? vec.layers[it.l]?.c); const p = it.p
      if (it.k === 'T') { if (v.s < 0.5 && !o.print) continue; const [sx, sy] = S(p[0], p[1]); g.fillStyle = color; g.font = `${11 * k}px sans-serif`; g.fillText(it.t ?? '', sx, sy); continue }
      if (it.k === 'P' && p.length === 2) { const [sx, sy] = S(p[0], p[1]); g.fillStyle = color; g.fillRect(sx - 1.5, sy - 1.5, 3, 3); continue }
      g.strokeStyle = color; g.lineWidth = k; g.beginPath()
      for (let i = 0; i < p.length; i += 2) { const [sx, sy] = S(p[i], p[i + 1]); if (i === 0) g.moveTo(sx, sy); else g.lineTo(sx, sy) }
      if (it.k === 'G') g.closePath(); g.stroke()
    }
    // 7.1: tuyến quan trắc (nét đứt xanh lá, nhãn, mốc lý trình) + đường cắt tự sinh (mũi tên hướng nhìn, tô mặt cắt đang chọn)
    if (lop.sections && grp === 'TMB') {
      for (const ln of secData.lines) {
        const gm = ln.geometry ?? []; if (gm.length < 2) continue
        g.strokeStyle = C.ok; g.lineWidth = 1.6 * k; g.setLineDash([7 * k, 4 * k]); g.beginPath()
        gm.forEach((p, i) => { const [sx, sy] = S(p[0], p[1]); if (i === 0) g.moveTo(sx, sy); else g.lineTo(sx, sy) }); g.stroke(); g.setLineDash([])
        const [lx, ly] = S(gm[0][0], gm[0][1])
        g.font = `bold ${11 * k}px sans-serif`; const tw = g.measureText(ln.code).width + 12 * k
        g.fillStyle = o.bg; g.strokeStyle = C.ok; g.lineWidth = k; g.beginPath(); g.roundRect(lx - tw - 4 * k, ly - 9 * k, tw, 18 * k, 9 * k); g.fill(); g.stroke()
        g.fillStyle = C.ok; g.fillText(ln.code, lx - tw + 2 * k, ly + 4 * k)
        const len = doDaiTuyen(gm)
        for (const m of mocLyTrinh(gm, ln.chainageOrigin, buocMoc(len))) {
          const [mx, my] = S(m.x, m.y); g.fillStyle = C.ok; g.fillRect(mx - 1.5 * k, my - 4 * k, 3 * k, 8 * k)
          g.fillStyle = o.fg + 'aa'; g.font = `${10 * k}px monospace`; g.fillText(lyTrinh(m.m, 0), mx + 3 * k, my - 6 * k)
        }
      }
      for (const sl of secData.sections) {
        const on = sl.drawingId === lastSection.current || sl.drawingId === hoverSec?.sl.drawingId
        const [ax, ay] = S(sl.a[0], sl.a[1]); const [bx, by] = S(sl.b[0], sl.b[1])
        g.strokeStyle = on ? C.brand : o.fg + '99'; g.fillStyle = g.strokeStyle; g.lineWidth = (on ? 2 : 1.2) * k; g.setLineDash([10 * k, 4 * k, 2 * k, 4 * k])
        g.beginPath(); g.moveTo(ax, ay); g.lineTo(bx, by); g.stroke(); g.setLineDash([])
        // mũi tên hướng nhìn: dọc tuyến (vuông góc đường cắt) – nhìn về hạ lưu / trái: ngược chiều tuyến
        const len = Math.hypot(ax - bx, ay - by) || 1, ux = (ax - bx) / len, uy = (ay - by) / len
        const sgn = (sheets.find(s => s.drawingId === sl.drawingId)?.viewDir ?? 'DOWNSTREAM') === 'UPSTREAM' || sheets.find(s => s.drawingId === sl.drawingId)?.viewDir === 'RIGHT' ? 1 : -1
        const tx2 = -uy * sgn, ty2 = ux * sgn
        for (const [x, y] of [[ax, ay], [bx, by]]) {
          g.beginPath(); g.moveTo(x, y); g.lineTo(x + tx2 * 22 * k, y + ty2 * 22 * k); g.stroke()
          const hx = x + tx2 * 22 * k, hy = y + ty2 * 22 * k
          g.beginPath(); g.moveTo(hx + tx2 * 6 * k, hy + ty2 * 6 * k); g.lineTo(hx - ty2 * 4 * k, hy + tx2 * 4 * k); g.lineTo(hx + ty2 * 4 * k, hy - tx2 * 4 * k); g.closePath(); g.fill()
          g.fillStyle = o.bg; g.beginPath(); g.arc(x, y, 9 * k, 0, Math.PI * 2); g.fill(); g.stroke()
          g.fillStyle = g.strokeStyle; g.font = `bold ${10 * k}px sans-serif`; const t = sl.code.replace(/^\D+-?/, ''); g.fillText(t, x - g.measureText(t).width / 2, y + 3.5 * k)
        }
        g.fillStyle = o.fg + 'aa'; g.font = `${10 * k}px monospace`; g.fillText(sl.chainage, (ax + bx) / 2 + 6 * k, Math.min(ay, by) - 14 * k)
      }
      g.lineWidth = 1
    }
    // vòng số mặt cắt ngang trên mặt cắt dọc (bấm được)
    if (rings.length > 0 && sheet && lop.sections) {
      const top = S(0, sheet.bbox[3])[1] - 26 * k
      const hits: { id: string; sx: number; sy: number }[] = []
      for (const r of rings) {
        const [rx] = S(r.x, 0); const ry = Math.max(14 * k, top)
        g.strokeStyle = r.on ? C.brand : o.fg + '88'; g.lineWidth = k; g.setLineDash([8 * k, 3 * k, 2 * k, 3 * k]); g.beginPath(); g.moveTo(rx, ry + 10 * k); g.lineTo(rx, S(0, sheet.bbox[1])[1]); g.stroke(); g.setLineDash([])
        g.fillStyle = o.bg; g.beginPath(); g.arc(rx, ry, 10 * k, 0, Math.PI * 2); g.fill(); g.stroke()
        g.fillStyle = g.strokeStyle; g.font = `bold ${11 * k}px sans-serif`; g.fillText(r.n, rx - g.measureText(r.n).width / 2, ry + 4 * k)
        hits.push({ id: r.id, sx: rx, sy: ry })
      }
      if (!o.print) ringHits.current = hits
    } else if (!o.print) ringHits.current = []
    // vẽ thêm
    if (lop.markup) {
      const strokes = mode === 'draw' && pen.p.length > 0 ? [...marks, { k: pen.k, p: pen.p, c: pen.c } as Mark] : marks
      for (const m of strokes) {
        g.strokeStyle = m.c; g.fillStyle = m.c; g.lineWidth = 2 * k
        if (m.k === 'T') { const [sx, sy] = S(m.p[0], m.p[1]); g.font = `bold ${13 * k}px sans-serif`; g.fillText(m.t ?? '', sx, sy); continue }
        g.beginPath(); for (let i = 0; i < m.p.length; i += 2) { const [sx, sy] = S(m.p[i], m.p[i + 1]); if (i === 0) g.moveTo(sx, sy); else g.lineTo(sx, sy) }
        if (m.k === 'G') { g.closePath(); g.globalAlpha = 0.15; g.fill(); g.globalAlpha = 1 }
        g.stroke(); g.lineWidth = 1
      }
    }
    // tuyến đang vẽ
    if (mode === 'line' && linePts.length > 0 && !o.print) {
      g.strokeStyle = C.ok; g.lineWidth = 2; g.setLineDash([7, 4]); g.beginPath()
      linePts.forEach((p, i) => { const [sx, sy] = S(p[0], p[1]); if (i === 0) g.moveTo(sx, sy); else g.lineTo(sx, sy) }); g.stroke(); g.setLineDash([])
    }
    // mực nước trên mặt cắt: MNTL / MNHL là đường ngang có nhãn; mặt cắt dọc: MNTL «phía sau», không chèn vào đầu đường mực áp
    if (water && lop.sensors && sheet) {
      const [bx0, bx1] = [sheet.bbox[0], sheet.bbox[2]]
      const blue = '#1e88e5'
      const hline = (y: number, xa: number, xb: number, text: string, dashed: boolean) => {
        const [ax, ay] = S(xa, y); const [bx] = S(xb, y)
        g.strokeStyle = blue; g.lineWidth = 1.5 * k; g.setLineDash(dashed ? [6 * k, 4 * k] : []); g.beginPath(); g.moveTo(ax, ay); g.lineTo(bx, ay); g.stroke(); g.setLineDash([])
        g.fillStyle = blue; g.beginPath(); g.moveTo(ax + 10 * k, ay - 9 * k); g.lineTo(ax + 20 * k, ay - 9 * k); g.lineTo(ax + 15 * k, ay - 1); g.fill()
        g.font = `${11 * k}px sans-serif`; g.fillText(text, ax + 24 * k, ay - 4 * k)
      }
      const pz = water.piezo
      if (grp === 'MCD') {
        if (water.up != null) hline(water.up, bx0, bx1, `${L.mntl} ${soNhom(water.up, 2)} (${L.behind})`, true)
      } else {
        const xu = bx0 <= 0 && bx1 >= 0 ? 0 : (pz[0]?.[0] ?? bx0)
        const lastX = pz.length ? pz[pz.length - 1][0] : xu
        const xd = lastX + (bx1 - lastX) * 0.35
        if (water.up != null) hline(water.up, bx0, xu, `${L.mntl} ${soNhom(water.up, 2)}`, false)
        if (water.down != null) hline(water.down, xd, bx1, `${L.mnhl} ${soNhom(water.down, 2)}`, false)
        const chain = [...(water.up != null ? [[xu, water.up] as [number, number]] : []), ...pz, ...(water.down != null ? [[xd, water.down] as [number, number]] : [])]
        if (chain.length >= 2) {
          g.strokeStyle = blue; g.lineWidth = 2 * k; g.setLineDash([8 * k, 4 * k]); g.beginPath()
          chain.forEach(([x, y], i) => { const [sx, sy] = S(x, y); if (i === 0) g.moveTo(sx, sy); else g.lineTo(sx, sy) }); g.stroke(); g.setLineDash([])
        }
      }
      if (grp === 'MCD' && pz.length >= 2) {
        g.strokeStyle = blue; g.lineWidth = 2 * k; g.setLineDash([8 * k, 4 * k]); g.beginPath()
        pz.forEach(([x, y], i) => { const [sx, sy] = S(x, y); if (i === 0) g.moveTo(sx, sy); else g.lineTo(sx, sy) }); g.stroke(); g.setLineDash([])
      }
      for (const [x, y] of pz) {
        const [sx, sy] = S(x, y); g.fillStyle = blue; g.beginPath(); g.moveTo(sx - 5 * k, sy - 9 * k); g.lineTo(sx + 5 * k, sy - 9 * k); g.lineTo(sx, sy - 1); g.fill()
        g.font = `${10 * k}px monospace`; g.fillText(soNhom(y, 2), sx + 7 * k, sy - 4 * k)
      }
      g.lineWidth = 1
    }
    // cảm biến: ký hiệu TCVN 8215 màu mức; chỉ Đỏ có quầng (không chớp); nhãn 2 dòng (mã / giá trị màu mức); vòng chọn đồng bộ giữa các bản vẽ
    if (lop.sensors) for (const sp of pts) {
      const vals = sp.measurementIds.map(m => live.get(m)).filter((x): x is Live => !!x)
      const rank = vals.reduce((a, b) => Math.max(a, b.alarm?.rank ?? 0), 0)
      const muc = mucCua(rank, vals.some(x => x.value != null))
      const fill = C[muc]
      const [sx, sy] = S(sp.x, sp.y)
      if (muc === 'red') { g.beginPath(); g.arc(sx, sy, 16 * k, 0, Math.PI * 2); g.fillStyle = fill + '40'; g.fill() }
      if (sp.pointId === selPoint && !o.print) { g.beginPath(); g.arc(sx, sy, 14, 0, Math.PI * 2); g.strokeStyle = C.brand; g.lineWidth = 2.5; g.stroke(); g.lineWidth = 1 }
      const sym = kyHieuCho(sp)
      if (sym) { g.beginPath(); g.arc(sx, sy, 11 * k, 0, Math.PI * 2); g.fillStyle = o.bg; g.fill(); veKyHieu(g, sym, isSection ? 'elev' : 'plan', sx, sy, 20 * k, fill) }
      else { g.beginPath(); g.arc(sx, sy, 6 * k, 0, Math.PI * 2); g.fillStyle = fill; g.fill(); g.strokeStyle = o.bg; g.lineWidth = 2; g.stroke(); g.lineWidth = 1 }
      if (labelsOn || o.print) {
        const main = vals.find(x => x.value != null)
        const l2 = main && o.values !== false ? `${soDo(main.value, main.unit)} ${main.unit ?? ''}`.trim() : ''
        g.font = `bold ${11 * k}px monospace`; const w1 = g.measureText(sp.code).width
        g.font = `${11 * k}px monospace`; const w2 = l2 ? g.measureText(l2).width : 0
        const bw = Math.max(w1, w2) + 8 * k, bh = (l2 ? 28 : 16) * k, lx = sx + 10 * k, ly = sy - bh - 2 * k
        g.fillStyle = o.bg + 'e6'; g.fillRect(lx, ly, bw, bh)
        g.fillStyle = o.fg; g.font = `bold ${11 * k}px monospace`; g.fillText(sp.code, lx + 4 * k, ly + 12 * k)
        if (l2) { g.fillStyle = muc === 'red' || muc === 'orange' || muc === 'yellow' ? fill : o.fg; g.font = `${11 * k}px monospace`; g.fillText(l2, lx + 4 * k, ly + 25 * k) }
      }
    }
    // đo
    if (mpts.length > 0 && !o.print) {
      g.strokeStyle = C.brand; g.lineWidth = 2; g.beginPath()
      mpts.forEach(([x, y], i) => { const [sx, sy] = S(x, y); if (i === 0) g.moveTo(sx, sy); else g.lineTo(sx, sy) }); g.stroke(); g.lineWidth = 1
      for (const [x, y] of mpts) { const [sx, sy] = S(x, y); g.fillStyle = C.brand; g.fillRect(sx - 3, sy - 3, 6, 6) }
    }
    // mũi tên Bắc (mặt bằng) + thước tỷ lệ – trên màn hình và bản in
    if (o.decor !== false) {
      g.fillStyle = o.fg; g.strokeStyle = o.fg
      if (!isSection) {
        const nx = w - 30 * k, ny = 22 * k
        g.beginPath(); g.moveTo(nx, ny); g.lineTo(nx - 8 * k, ny + 22 * k); g.lineTo(nx, ny + 16 * k); g.lineTo(nx + 8 * k, ny + 22 * k); g.closePath(); g.fill()
        g.font = `bold ${11 * k}px sans-serif`; g.fillText(L.north, nx - 4 * k, ny - 4 * k)
      }
      const m = thuocTyLe(v.s, 100 * k), bw = m * v.s, bx = w - bw - 24 * k, by = h - 26 * k
      g.fillStyle = o.bg + 'cc'; g.fillRect(bx - 6 * k, by - 16 * k, bw + 40 * k, 26 * k)
      g.fillStyle = o.fg; g.fillRect(bx, by, bw / 2, 4 * k); g.strokeRect(bx, by, bw, 4 * k)
      g.font = `${10 * k}px sans-serif`; g.fillText('0', bx - 3 * k, by - 4 * k); const t = `${soNhom(m, m < 1 ? 1 : 0)} m`; g.fillText(t, bx + bw - g.measureText(t).width / 2, by - 4 * k)
    }
  }, [img, sheet, isSection, grp, ex, xo, vec, hidden, lop, marks, mode, pen, water, pts, live, mpts, secData, hoverSec, rings, selPoint, labelsOn, gridOn, linePts, sheets, L]) // eslint-disable-line react-hooks/exhaustive-deps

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

  const S = (x: number, y: number) => { const c = cv.current!; const v = view.current; return [c.clientWidth / 2 + (x - v.cx) * v.s, c.clientHeight / 2 - (y - v.cy) * v.s * ex] as const }
  const W = (sx: number, sy: number) => { const c = cv.current!; const v = view.current; return [v.cx + (sx - c.clientWidth / 2) / v.s, v.cy - (sy - c.clientHeight / 2) / (v.s * ex)] as const }
  // bắt điểm kiểu CAD: nét CAD (theo lớp đang bật) + tuyến quan trắc (nhãn 1 → «giao tuyến / trên tuyến»)
  const snapIx = useMemo(() => {
    const items: NetVe[] = vec ? vec.items.filter(it => !hidden.has(it.l)) : []
    if (grp === 'TMB') for (const ln of secData.lines) if ((ln.geometry?.length ?? 0) >= 2) items.push({ k: 'L', l: -1, p: ln.geometry!.flat(), tag: 1 })
    return items.length ? taoChiMuc(items, new Set()) : null
  }, [vec, hidden, secData, grp])
  const snapHit = (wx: number, wy: number) => snapIx && snapOn ? batDiem(snapIx, wx, wy, 8 / view.current.s) : null
  const snap = (wx: number, wy: number): [number, number] => { const h = snapHit(wx, wy); return h ? [h.x, h.y] : [wx, wy] }
  const snapLabel = (kind: string | null, tag?: number) => kind ? (tag === 1 ? L.snapLine[kind] : L.snapKind[kind]) : null
  const [snapMark, setSnapMark] = useState<{ sx: number; sy: number; kind: 'END' | 'INT' | 'NEAR'; tag?: number } | null>(null)
  const [zoomBox, setZoomBox] = useState<{ x0: number; y0: number; x1: number; y1: number } | null>(null)
  const hitPoint = (sx: number, sy: number) => !lop.sensors ? null : pts.find(p => { const [px, py] = S(p.x, p.y); return Math.hypot(px - sx, py - sy) < 10 }) ?? null
  const hitSection = (sx: number, sy: number) => {
    if (grp !== 'TMB' || !lop.sections) return null
    for (const sl of secData.sections) {
      const [ax, ay] = S(sl.a[0], sl.a[1]); const [bx, by] = S(sl.b[0], sl.b[1])
      const L2 = (bx - ax) ** 2 + (by - ay) ** 2; const t = L2 ? Math.max(0, Math.min(1, ((sx - ax) * (bx - ax) + (sy - ay) * (by - ay)) / L2)) : 0
      if (Math.hypot(sx - (ax + t * (bx - ax)), sy - (ay + t * (by - ay))) < 8) return sl
    }
    return null
  }
  const hitLine = (sx: number, sy: number) => {
    if (grp !== 'TMB' || !lop.sections) return null
    for (const ln of secData.lines) {
      const gm = ln.geometry ?? []
      for (let i = 1; i < gm.length; i++) {
        const [ax, ay] = S(gm[i - 1][0], gm[i - 1][1]); const [bx, by] = S(gm[i][0], gm[i][1])
        const L2 = (bx - ax) ** 2 + (by - ay) ** 2; const t = L2 ? Math.max(0, Math.min(1, ((sx - ax) * (bx - ax) + (sy - ay) * (by - ay)) / L2)) : 0
        if (Math.hypot(sx - (ax + t * (bx - ax)), sy - (ay + t * (by - ay))) < 6) return ln
      }
    }
    return null
  }
  const hitRing = (sx: number, sy: number) => ringHits.current.find(r => Math.hypot(r.sx - sx, r.sy - sy) < 12) ?? null

  // ---- đặt cảm biến (lưu ngay từng lần đặt; ô «Ghi vị trí…» cho cả phiên)
  const savePlacement = async (p: SPoint, x: number, y: number) => {
    if (!project || !sel || !sheet) return
    try {
      await j(`/api/v1/projects/${project}/drawings/${sel}/placements/${p.pointId}`, jsonInit('PUT', { x, y }))
      await loadSensors(); void loadSheets()
      if (sheet.kind === 'PLAN' && sheet.crsId && writeSurvey) {
        const now = new Date().toISOString()
        await j(`/api/v1/projects/${project}/geometries`, jsonInit('POST', {
          objectKind: 'POINT', objectId: p.pointId, kind: 'DESIGN', sourceCrs: sheet.crsId, east: x, north: y, elevation: p.elevation ?? null, elevationType: null, verticalDatum: null,
          accuracyM: null, method: 'DESIGN_DRAWING', sourceDoc: `Bản vẽ ${sheet.code ?? sheet.name}`, sourceDate: now, effectiveFrom: now, note: 'Đặt trên màn hình Đồ họa' })) // i18n-bo-qua: ghi chú hồ sơ
        setInfo(L.surveyPending)
      }
    } catch (e) { setErr((e as Error).message) }
  }
  const removePlacement = async (p: SPoint) => {
    if (!project || !sel) return
    const old = { x: p.x, y: p.y }, sid = sel
    try {
      await j(`/api/v1/projects/${project}/drawings/${sid}/placements/${p.pointId}`, { method: 'DELETE' }); await loadSensors(); setPicked(null); void loadSheets()
      notify(L.removedCode(p.code), async () => { await j(`/api/v1/projects/${project}/drawings/${sid}/placements/${p.pointId}`, jsonInit('PUT', old)); await loadSensors(); void loadSheets() })
    } catch (e) { setErr((e as Error).message) }
  }

  // ---- chuột: trái = chọn / kéo; giữa = dời (nháy đúp nút giữa = Vừa khung); lăn = phóng quanh con trỏ
  const drag = useRef<{ x: number; y: number; moved: boolean; point: SPoint | null; mid: boolean } | null>(null)
  const lastMid = useRef(0)
  const zPressed = useRef(0)
  const onDown = (e: React.PointerEvent) => {
    const r = cv.current!.getBoundingClientRect()
    if (e.button === 1) {
      e.preventDefault()
      const now = Date.now()
      if (now - lastMid.current < 350) { lastMid.current = 0; if (sheet) fit(sheet.bbox); return }
      lastMid.current = now
      drag.current = { x: e.clientX, y: e.clientY, moved: false, point: null, mid: true }; (e.target as Element).setPointerCapture(e.pointerId); return
    }
    if (e.button !== 0) return
    if (mode === 'zoom') { const sx = e.clientX - r.left, sy = e.clientY - r.top; setZoomBox({ x0: sx, y0: sy, x1: sx, y1: sy }); (e.target as Element).setPointerCapture(e.pointerId); return }
    drag.current = { x: e.clientX, y: e.clientY, moved: false, point: mode === 'place' && admin ? hitPoint(e.clientX - r.left, e.clientY - r.top) : null, mid: false }
    ;(e.target as Element).setPointerCapture(e.pointerId)
  }
  const onMove = (e: React.PointerEvent) => {
    const r = cv.current!.getBoundingClientRect(); const sx = e.clientX - r.left, sy = e.clientY - r.top
    if (mode === 'zoom') { if (zoomBox) setZoomBox({ ...zoomBox, x1: sx, y1: sy }); return }
    const d = drag.current
    if ((mode === 'measure' || mode === 'draw' || mode === 'line' || (mode === 'place' && d?.point)) && (!d || d.point)) {
      const [wx, wy] = W(sx, sy); const h = snapHit(wx, wy); setSnapMark(h ? { sx: S(h.x, h.y)[0], sy: S(h.x, h.y)[1], kind: h.kind, tag: h.tag } : null)
    }
    if (d) {
      const dx = e.clientX - d.x, dy = e.clientY - d.y
      if (Math.abs(dx) + Math.abs(dy) > 2) d.moved = true
      if (!d.moved) return
      if (d.point) { const [wx, wy] = snap(...W(sx, sy)); setPts(ps => ps.map(p => p.pointId === d.point!.pointId ? { ...p, x: wx, y: wy } : p)); setCursor([wx, wy]); redraw(); return }
      view.current.cx -= dx / view.current.s; view.current.cy += dy / (view.current.s * ex); d.x = e.clientX; d.y = e.clientY; redraw(); return
    }
    const hit = hitPoint(sx, sy); if (hit?.pointId !== hover?.pointId) setHover(hit)
    const hs = !hit && !mode ? hitSection(sx, sy) : null
    if (hs?.drawingId !== hoverSec?.sl.drawingId) setHoverSec(hs ? { sl: hs, x: sx, y: sy } : null)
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
    if (d?.mid) return
    const [wx, wy] = W(sx, sy)
    if (d?.moved) { if (d.point) { const [x, y] = snap(wx, wy); setSnapMark(null); await savePlacement(d.point, x, y) } return }
    if (mode === 'measure') { const p = snap(wx, wy); setMpts(m => m.length >= 2 ? [p] : [...m, p]); return }
    if (mode === 'line') { const p = snap(wx, wy); setLinePts(l => [...l, [p[0], p[1]]]); return }
    if (mode === 'draw') {
      if (pen.k === 'T') { const t = await askText(L.textAsk); if (t) await saveMarks([...marks, { k: 'T', p: [wx, wy], c: pen.c, t }]); return }
      const p = snap(wx, wy); setPen({ ...pen, p: [...pen.p, p[0], p[1]] }); return
    }
    if (mode === 'place' && admin) { setPicked(hover); return }
    const ring = hitRing(sx, sy); if (ring) { open(ring.id); return }
    if (hover) { setSelPoint(hover.pointId); return }
    const hs = hitSection(sx, sy); if (hs) { open(hs.drawingId); return } // bấm đường cắt → mở mặt cắt (như siêu liên kết AutoCAD)
    const hl = hitLine(sx, sy); if (hl) { const mcd = sheets.find(s => groupOf(s) === 'MCD' && s.lineId === hl.lineId); if (mcd) open(mcd.drawingId); return }
    setSelPoint(null)
  }
  const onWheel = (e: React.WheelEvent) => {
    const r = cv.current!.getBoundingClientRect(); const sx = e.clientX - r.left, sy = e.clientY - r.top
    const [wx, wy] = W(sx, sy); const v = view.current; v.s *= Math.exp(-e.deltaY * 0.0015); v.cx = wx - (sx - r.width / 2) / v.s; v.cy = wy + (sy - r.height / 2) / (v.s * ex); redraw()
  }
  const dropPoint = (e: React.DragEvent) => {
    const r = cv.current!.getBoundingClientRect(); const [wx, wy] = W(e.clientX - r.left, e.clientY - r.top); const h = snapHit(wx, wy)
    return { sx: e.clientX - r.left, sy: e.clientY - r.top, wx: h ? h.x : wx, wy: h ? h.y : wy, kind: h?.kind ?? null, tag: h?.tag }
  }
  const onDragOver = (e: React.DragEvent) => { if (mode !== 'place') return; e.preventDefault(); setDragTip(dropPoint(e)) }
  const onDrop = (e: React.DragEvent) => {
    e.preventDefault(); const id = e.dataTransfer.getData('text/aito-point'); const p = unplaced.find(u => u.pointId === id) ?? pts.find(u => u.pointId === id)
    const t = dropPoint(e); setDragTip(null); setDragPoint(null); if (!p) return
    void savePlacement(p, t.wx, t.wy)
  }

  // ---- vẽ thêm
  const saveMarks = async (m: Mark[]) => {
    if (!project || !sel) return
    try { await j(`/api/v1/projects/${project}/drawings/${sel}/markup`, jsonInit('PUT', m)); setMarks(m); setPen(p => ({ ...p, p: [] })) }
    catch (e) { setErr((e as Error).message) }
  }
  const finishStroke = () => { if (pen.p.length >= 4 && pen.k !== 'T') void saveMarks([...marks, { k: pen.k, p: pen.p, c: pen.c }]); else setPen(p => ({ ...p, p: [] })) }
  const finishLine = () => {
    if (lineDraft && linePts.length >= 2) setLineDraft({ ...lineDraft, geom: geomText(linePts) })
    setLinePts([]); setMode(''); setLinesOpen(true)
  }
  const resetMode = () => { setMpts([]); setPen(p => ({ ...p, p: [] })); setZoomBox(null); setSnapMark(null); setPicked(null); setDragTip(null) }
  useEffect(() => {
    const on = (e: KeyboardEvent) => {
      if (document.querySelector('dialog[open]')) return
      if (e.key === 'Escape') { if (mode === 'line') { setLinePts([]); setMode(''); setLinesOpen(true); return } setMode(''); resetMode(); setLayersOpen(false) }
      if (e.key === 'Enter' && mode === 'draw') finishStroke()
      if (e.key === 'Enter' && mode === 'line') finishLine()
      if ((e.target as HTMLElement)?.closest?.('input, textarea, select')) return
      if (e.key === 'PageUp' || e.key === 'ArrowUp') { e.preventDefault(); step(-1) }
      if (e.key === 'PageDown' || e.key === 'ArrowDown') { e.preventDefault(); step(1) }
      if (e.key.toLowerCase() === 'e' && zPressed.current && Date.now() - zPressed.current < 1500 && sheet) { fit(sheet.bbox); zPressed.current = 0 }
      zPressed.current = e.key.toLowerCase() === 'z' ? Date.now() : 0
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'p' && sheet) { e.preventDefault(); openPrint() }
    }
    window.addEventListener('keydown', on); return () => window.removeEventListener('keydown', on)
  }) // eslint-disable-line react-hooks/exhaustive-deps

  // ---- biên tập thuộc tính (7.4) – Lưu và gửi duyệt
  const formOf = (s: Sheet): EditForm => ({ group: groupOf(s), code: s.code ?? '', name: s.name, crs: s.crsId ?? '', unit: String(s.unitToMetre ?? 1), order: s.sortOrder != null ? String(s.sortOrder) : '',
    line: s.lineId ?? '', chainage: s.chainage ?? '', block: s.block ?? '', view: s.viewDir ?? '', sh: s.scaleH != null ? String(s.scaleH) : '', sv: s.scaleV != null ? String(s.scaleV) : '' })
  useEffect(() => { if (mode === 'place' && sheet) setForm(formOf(sheet)) }, [mode, sheet?.drawingId, sheet?.metaStatus]) // eslint-disable-line react-hooks/exhaustive-deps
  const submitMeta = async () => {
    if (!form || !project || !sel) return
    const num = (x: string) => x.trim() === '' ? null : Number(x.replace(',', '.'))
    const body: MetaIn = { name: form.name, group: form.group, code: form.code, sortOrder: num(form.order),
      ...(form.group === 'TMB' ? (form.crs ? { crsId: form.crs } : { clearCrs: true }) : { ...(form.line ? { lineId: form.line } : { clearLine: true }), chainage: form.group === 'MCN' ? form.chainage : '',
        block: form.block, viewDir: form.view || null, scaleH: num(form.sh), scaleV: num(form.sv) }) }
    setBusy(true)
    try { await j(`/api/v1/projects/${project}/drawings/${sel}/meta`, jsonInit('POST', body)); await loadSheets(); setInfo(L.submitted) }
    catch (e) { setErr((e as Error).message) } finally { setBusy(false) }
  }
  const approveMeta = async () => {
    if (!project || !sel) return
    try { await j(`/api/v1/projects/${project}/drawings/${sel}/meta/approve`, { method: 'POST' }); await loadSheets(); setInfo(L.approvedMsg) } catch (e) { setErr((e as Error).message) }
  }
  const rejectMeta = async () => {
    if (!project || !sel) return
    const reason = await askText(L.rejectAsk); if (!reason?.trim()) return
    try { await j(`/api/v1/projects/${project}/drawings/${sel}/meta/reject`, jsonInit('POST', { reason })); await loadSheets() } catch (e) { setErr((e as Error).message) }
  }

  // ---- tệp: thêm / thay / xóa / nắn ảnh
  const fileForm = async (f: File) => {
    const fd = new FormData()
    if (/\.(png|jpe?g|webp)$/i.test(f.name)) {
      const dim = await new Promise<[number, number]>((res, rej) => { const im = new Image(); im.onload = () => res([im.naturalWidth, im.naturalHeight]); im.onerror = rej; im.src = URL.createObjectURL(f) })
      fd.append('file', f, f.name); fd.append('width', String(dim[0])); fd.append('height', String(dim[1]))
    } else {
      let blob: Blob = f
      if (typeof CompressionStream !== 'undefined') try { blob = await new Response(f.stream().pipeThrough(new CompressionStream('gzip'))).blob() } catch { blob = f }
      fd.append('file', blob, f.name)
    }
    return fd
  }
  const replaceFile = async (f: File) => {
    if (!project || !sel || !sheet) return
    setBusy(true); setErr(null)
    try {
      const fd = await fileForm(f)
      if (sheet.sourceType === 'CAD' && form?.unit) fd.append('unitToMetre', form.unit)
      const r = await j<{ warning: string | null }>(`/api/v1/projects/${project}/drawings/${sel}/replace`, { method: 'POST', body: fd })
      await loadSheets()
      if (r.warning) setErr(r.warning); else setInfo(L.replaced)
    } catch (e) { setErr((e as Error).message) } finally { setBusy(false) }
  }
  const sendAdd = async (a: AddForm) => {
    if (!a.file || !project) return
    setBusy(true); setErr(null)
    try {
      const fd = await fileForm(a.file)
      fd.append('group', a.group)
      if (a.code.trim()) fd.append('code', a.code.trim())
      if (a.name.trim()) fd.append('name', a.name.trim())
      if (a.unit) fd.append('unitToMetre', a.unit)
      if (a.group === 'TMB') { if (a.crs) fd.append('crsId', a.crs) }
      else {
        if (a.line) fd.append('lineId', a.line)
        if (a.group === 'MCN' && a.chainage.trim()) fd.append('chainage', a.chainage.trim())
        if (a.block.trim()) fd.append('block', a.block.trim())
        if (a.view) fd.append('viewDir', a.view)
        if (a.sh.trim()) fd.append('scaleH', a.sh.trim().replace(',', '.'))
        if (a.sv.trim()) fd.append('scaleV', a.sv.trim().replace(',', '.'))
      }
      const res = await j<{ drawingId: string; sourceType: string }>(`/api/v1/projects/${project}/drawings`, { method: 'POST', body: fd })
      setAddOpen(false); await loadSheets(); open(res.drawingId)
      if (res.sourceType === 'IMAGE') pendingGeoref.current = res.drawingId // ảnh → tự mở bước nắn ảnh
      j<Summary>(`/api/v1/projects/${project}/drawings/summary`).then(setSummary, () => undefined)
    } catch (e) { setErr((e as Error).message) } finally { setBusy(false) }
  }
  const applyGeoref = async (g: Georef) => {
    if (!project || !sel) return
    try { await j(`/api/v1/projects/${project}/drawings/${sel}`, jsonInit('PUT', { georef: g })); setGrOpen(false); await loadSheets(); setInfo(L.grSaved) } catch (e) { setErr((e as Error).message) }
  }
  const del = async () => {
    if (!project || !sel || !sheet) return
    const code = sheet.code ?? sheet.name
    const typed = await askText(L.confirmDelCode(code), { okLabel: L.del, danger: true, mustEqual: code })
    if (typed?.trim() !== code) return
    try {
      const r = await j<{ trashId: string }>(`/api/v1/projects/${project}/drawings/${sel}`, { method: 'DELETE' })
      setMode(''); await loadSheets()
      notify(L.deleted(code), async () => { await j(`/api/v1/trash/${r.trashId}/restore`, { method: 'POST' }); await loadSheets() })
    } catch (e) { setErr((e as Error).message) }
  }

  // ---- tuyến quan trắc
  const saveLine = async (d: LineDraft, geometry: number[][]) => {
    if (!project) return
    const body = { code: d.code.trim(), name: d.name.trim() || d.code.trim(), description: d.description.trim() || null, geometry, chainageOrigin: Number(d.origin.replace(',', '.')) || 0,
      sectionHalfWidth: Number(d.halfW.replace(',', '.')) || 30, planDrawingId: grp === 'TMB' ? sel : tmbId }
    try {
      if (d.lineId) await j(`/api/v1/projects/${project}/monitoring-lines/${d.lineId}`, jsonInit('PUT', body))
      else await j(`/api/v1/projects/${project}/monitoring-lines`, jsonInit('POST', body))
      setLineDraft(null); await loadLines(); setInfo(L.lineSaved)
    } catch (e) { setErr((e as Error).message) }
  }
  const deleteLine = async (l: MLine) => {
    if (!project || !await askConfirm(L.confirmDelLine(l.code), { danger: true, okLabel: L.delL })) return
    try { await j(`/api/v1/projects/${project}/monitoring-lines/${l.lineId}`, { method: 'DELETE' }); await loadLines(); await loadSheets() } catch (e) { setErr((e as Error).message) }
  }
  const sectionsOf = (lineId: string) => sheets.filter(s => groupOf(s) === 'MCN' && s.lineId === lineId).length

  // ---- In · xuất PDF (7.5 – hộp 3; Xuất PDF nhanh – 28)
  const measuredOf = (list: SPoint[]) => list.flatMap(p => p.measurementIds.map(m => live.get(m)?.measuredAtUtc)).filter((x): x is string => !!x).sort().pop() ?? null
  const pageFor = (s: Sheet, o: PrintOpts, center: { cx: number; cy: number } | null): PrintPage => {
    const rows = o.table ? pts.map(p => {
      const vals = p.measurementIds.map(m => live.get(m)).filter((x): x is Live => !!x); const main = vals.find(x => x.value != null)
      const rk = vals.reduce((a, b) => Math.max(a, b.alarm?.rank ?? 0), 0)
      return { code: p.code, value: main && o.values ? `${soDo(main.value, main.unit)} ${main.unit ?? ''}`.trim() : null, level: rk > 0 ? L.levels[mucCua(rk, true)] : null }
    }) : null
    const { w: wMm, h: hMm } = khungIn(o.paper, rows?.length ?? 0)
    const pxPerMm = 150 / 25.4, w = Math.round(wMm * pxPerMm), h = Math.round(hMm * pxPerMm)
    const e = phongDung(s), b = s.bbox
    let sc = pxPerMm * 1000 / o.scale, label = `1:${soNhom(o.scale)}`, c = center
    if (!c) {
      c = { cx: (b[0] + b[2]) / 2, cy: (b[1] + b[3]) / 2 }
      if ((b[2] - b[0]) * sc > w || (b[3] - b[1]) * sc * e > h) { sc = 0.95 * Math.min(w / Math.max(1e-6, b[2] - b[0]), h / Math.max(1e-6, (b[3] - b[1]) * e)); label = `≈1:${soNhom(tronTyLe(pxPerMm * 1000 / sc))}` }
    }
    const cvs = document.createElement('canvas'); cvs.width = w; cvs.height = h
    paint(cvs.getContext('2d')!, w, h, { cx: c.cx, cy: c.cy, s: sc }, { fg: '#000000', bg: '#ffffff', dpr: 1, print: true, values: o.values, decor: o.frame })
    return { drawingId: s.drawingId, scale: label, image: cvs.toDataURL('image/jpeg', 0.88), measuredAt: o.values ? measuredOf(pts) : null, sensors: rows }
  }
  const [batch, setBatch] = useState<{ ids: string[]; i: number; pages: PrintPage[]; back: string; o: PrintOpts } | null>(null)
  const sendPdf = async (pages: PrintPage[], o: PrintOpts) => {
    try {
      const res = await fetch(`/api/v1/projects/${project}/drawings/print-pdf`, { method: 'POST', credentials: 'same-origin', headers: { 'Content-Type': 'application/json', 'X-Aito-Csrf': '1' },
        body: JSON.stringify({ paper: o.paper, titleBlock: o.frame, pages }) })
      if (!res.ok) { const d = await res.json().catch(() => null); throw new Error(d?.detail ?? `HTTP ${res.status}`) }
      const blob = await res.blob()
      const name = /filename\*?=(?:UTF-8'')?"?([^";]+)/.exec(res.headers.get('Content-Disposition') ?? '')?.[1]
      const a = document.createElement('a'); a.href = URL.createObjectURL(blob); a.download = name ? decodeURIComponent(name) : 'bo-ban-ve.pdf'
      document.body.appendChild(a); a.click(); a.remove(); setTimeout(() => URL.revokeObjectURL(a.href), 5000)
    } catch (e) { setErr((e as Error).message) }
  }
  const exportPdf = (o: PrintOpts) => {
    if (!sheet) return
    if (o.scope === 'cur') { setPrintOpen(false); void sendPdf([pageFor(sheet, o, { cx: view.current.cx, cy: view.current.cy })], o); return }
    const ids = o.scope === 'all' ? sheets.map(s => s.drawingId) : sheets.filter(s => o.picked.includes(s.drawingId)).map(s => s.drawingId)
    if (!ids.length) { setErr(L.pickNone); return }
    if (ids[0] !== sel) loaded.current = ''
    setErr(null); setBatch({ ids, i: 0, pages: [], back: sel, o }); setSel(ids[0])
  }
  useEffect(() => { if (batch && err) { setSel(batch.back); setBatch(null) } }, [err]) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => {
    if (!batch || busy || sel !== batch.ids[batch.i] || loaded.current !== sel || !sheet) return
    const pages = [...batch.pages, pageFor(sheet, batch.o, null)]
    if (batch.i + 1 < batch.ids.length) { loaded.current = ''; setBatch({ ...batch, i: batch.i + 1, pages }); setSel(batch.ids[batch.i + 1]); return }
    const o = batch.o, back = batch.back
    setBatch(null); setSel(back); setPrintOpen(false)
    void sendPdf(pages, o)
  }, [batch, busy, sel, tick]) // eslint-disable-line react-hooks/exhaustive-deps
  const curScale = () => tyLeChuan(tyLeMan(view.current.s))
  const openPrint = () => {
    if (!sheet || !cv.current) return
    const w = 480, h = 300, c = document.createElement('canvas'); c.width = w; c.height = h
    const b = sheet.bbox, e = phongDung(sheet), s = 0.92 * Math.min(w / Math.max(1e-6, b[2] - b[0]), h / Math.max(1e-6, (b[3] - b[1]) * e))
    paint(c.getContext('2d')!, w, h, { cx: (b[0] + b[2]) / 2, cy: (b[1] + b[3]) / 2, s }, { fg: '#000000', bg: '#ffffff', dpr: 1, print: false, decor: false })
    setPreview(c.toDataURL('image/png')); setPrintOpen(true)
  }
  const quickPdf = () => { if (sheet) void sendPdf([pageFor(sheet, { scope: 'cur', picked: [], scale: curScale(), paper: 'A3', frame: true, values: true, table: false }, { cx: view.current.cx, cy: view.current.cy })],
    { scope: 'cur', picked: [], scale: curScale(), paper: 'A3', frame: true, values: true, table: false }) }

  // ---- dẫn xuất cho giao diện
  const codeOf = useMemo(() => { const m = new Map(codes.map(c => [c.pointId, c.code])); return (id: string) => m.get(id) }, [codes])
  const treeShown = useMemo(() => locCay(sheets, q, alarmOnly, codeOf), [sheets, q, alarmOnly, codeOf])
  const foot = useMemo(() => summary || codes.length ? demChan(sheets, Math.max(summary?.sensors ?? 0, codes.length)) : null, [sheets, summary, codes])
  const onSearchEnter = () => {
    const hit = timCamBien(sheets, q, codes)
    if (hit) { pendingFocus.current = hit.pointId; if (hit.drawingId === sel) { const p = pts.find(x => x.pointId === hit.pointId); if (p) { view.current = { ...view.current, cx: p.x, cy: p.y }; setSelPoint(p.pointId); pendingFocus.current = null; redraw() } } else open(hit.drawingId); return }
    const f = treeShown[0]; if (f) open(f.drawingId); else setInfo(L.notFound)
  }
  const zoomTo = (p: SPoint) => { view.current = { cx: p.x, cy: p.y, s: view.current.s * 1.5 }; setSelPoint(p.pointId); redraw() }
  const nb = sheet ? ganKe(sheets, sheet.drawingId) : { prev: null, next: null }
  const nbLabel = (s: Sheet | null) => s ? [s.code ?? s.name, groupOf(s) === 'MCN' ? s.chainage : null].filter(Boolean).join(' · ') : ''
  const title = sheet ? [sheet.code, sheet.name, grp === 'MCN' ? sheet.block : null,
    grp === 'MCD' ? `${lyTrinh(sheet.bbox[0] + xo, 0)} – ${lyTrinh(sheet.bbox[2] + xo, 0)}` : null].filter(Boolean).join(' · ') : ''
  const allPiezo = pts.length > 0 && pts.every(p => nhomLoai(p) === 'PIEZO')
  const liveAt = measuredOf(pts)
  const selP = selPoint ? pts.find(p => p.pointId === selPoint) ?? null : null
  const selAlarm = selP ? alarms.filter(a => selP.measurementIds.includes(a.measurementId) && !a.closedAt).sort((a, b) => b.levelRank - a.levelRank)[0] : undefined
  useEffect(() => { if (selP && rules === null && project) api.alarmRules(project).then(setRules, () => setRules([])) }, [selP, rules, project])
  const selRule = selP && rules ? rules.find(r => selP.measurementIds.includes(r.measurementId) && r.status === 'ACTIVE') : undefined
  const md = mpts.length === 2 ? do2Diem(mpts[0], mpts[1]) : null
  const toggle = (m: Mode) => { setMode(mode === m ? '' : m); resetMode() }
  const hint = mode === 'zoom' ? L.zoomHint : mode === 'measure' ? L.measuring : mode === 'draw' ? L.drawHint : mode === 'line' ? L.lineDrawHint : null
  const H = sheet ? tyLeMan(view.current.s) : 0, V = sheet ? tyLeMan(view.current.s * ex) : 0
  const statusPos = !cursor || !sheet ? '–' : grp === 'MCD' ? `${L.chainage} ${lyTrinh(cursor[0] + xo, 1)} ${L.elev} ${soNhom(cursor[1], 2)} · 1:${soNhom(H)}${ex !== 1 ? ` / 1:${soNhom(V)}` : ''}`
    : grp === 'MCN' ? `x ${soNhom(cursor[0], 2)} m ${L.elev} ${soNhom(cursor[1], 2)} m · 1:${soNhom(H)}${ex !== 1 ? ` / 1:${soNhom(V)}` : ''}`
      : `E ${soNhom(cursor[0], 2)} N ${soNhom(cursor[1], 2)} · 1:${soNhom(H)}`
  const empty = loadedList && sheets.length === 0
  const projName = proj?.name ?? ''
  const pickedPos = picked && cv.current ? S(picked.x, picked.y) : null

  // ---- giao diện
  const tool = (icon: string, label: string, on: boolean, onClick: () => void, o: { disabled?: boolean; title?: string; iconOnly?: boolean } = {}) =>
    <button type="button" className={'dv-tool' + (on ? ' on' : '')} aria-pressed={on || undefined} disabled={o.disabled} title={o.title ?? label} aria-label={o.iconOnly ? label : undefined} onClick={onClick}>
      <Icon name={icon} size={16} />{!o.iconOnly && <span>{label}</span>}</button>
  return <div className="dv">
    <div className="tabs dv-maptabs" role="tablist">
      <button type="button" role="tab" aria-selected={false} onClick={() => openOnMap(project, selPoint)}>{L.tMap}</button>
      <button type="button" role="tab" aria-selected className="on">{L.tDrawing}</button>
      <button type="button" role="tab" aria-selected={false} onClick={() => go('ban-do/3d')}>{L.t3d}</button>
    </div>
    <div className="dv-bar">
      {!empty && <>
        <div className="dv-tg"><div className="dv-tgb">
          {tool('Scan', L.fit, false, () => sheet && fit(sheet.bbox), { disabled: !sheet, title: L.fitTip })}
          {tool('ZoomIn', L.zoomWin, mode === 'zoom', () => toggle('zoom'), { disabled: !sheet, iconOnly: true })}
          {tool('Layers', L.layers, layersOpen, () => setLayersOpen(v => !v), { disabled: !sheet })}
        </div><span className="dv-tgl">{L.gView}</span></div>
        <div className="dv-tg"><div className="dv-tgb">
          {tool('Ruler', L.measure, mode === 'measure', () => toggle('measure'), { disabled: !sheet })}
          {tool('Magnet', L.snap, snapOn, () => setSnapOn(v => !v))}
        </div><span className="dv-tgl">{L.gTools}</span></div>
        <div className="dv-tg"><div className="dv-tgb">
          {tool('ChevronLeft', L.prev, false, () => step(-1), { disabled: !nb.prev, iconOnly: true })}
          {tool('ChevronRight', L.next, false, () => step(1), { disabled: !nb.next, iconOnly: true })}
        </div><span className="dv-tgl">{L.gSet}</span></div>
        <div className="dv-tg"><div className="dv-tgb">
          {tool('Printer', batch ? L.printing(batch.i + 1, batch.ids.length) : L.print, false, openPrint, { disabled: !sheet || !!batch })}
          {tool('Download', L.pdf, false, quickPdf, { disabled: !sheet || !!batch, title: L.pdfTip })}
        </div><span className="dv-tgl">{L.gExport}</span></div>
      </>}
      {admin && <div className="dv-tg"><div className="dv-tgb">
        {!empty && tool('MapPinPlus', L.place, mode === 'place', () => toggle('place'), { disabled: !sheet })}
        {!empty && tool('Pencil', L.draw, mode === 'draw', () => toggle('draw'), { disabled: !sheet })}
        {tool('FilePlus', L.add, false, () => setAddOpen(true))}
      </div><span className="dv-tgl">{L.gEdit}</span></div>}
      {empty && <span className="muted small dv-emptytools">{L.emptyTools}</span>}
    </div>
    {err && <div className="alert err" role="alert" onClick={() => setErr(null)}>{err}</div>}
    {info && <div className="alert ok small" onClick={() => setInfo(null)}>{info}</div>}
    {mode === 'draw' && <div className="dv-sub small">
      {(['L', 'G', 'T'] as const).map(k => <button key={k} type="button" className={'small' + (pen.k === k ? ' primary' : '')} onClick={() => setPen({ ...pen, k, p: [] })}>{k === 'L' ? L.lineK : k === 'G' ? L.poly : L.text}</button>)}
      <span>{L.color}:</span>{COLORS.map(c => <button key={c} type="button" className={'dv-swatch' + (pen.c === c ? ' on' : '')} style={{ background: c }} onClick={() => setPen({ ...pen, c })} aria-label={c} />)}
      <button type="button" className="small" onClick={finishStroke} disabled={pen.p.length < 4}>{L.finish}</button>
      <button type="button" className="small" onClick={() => void saveMarks(marks.slice(0, -1))} disabled={marks.length === 0}>{L.undo}</button>
      <button type="button" className="small danger" onClick={() => void saveMarks([])} disabled={marks.length === 0}>{L.clear}</button>
    </div>}
    <div className="dv-body">
      {mode === 'place' && admin && sheet
        ? <DhChuaDat L={L} code={sheet.code ?? sheet.name} unplaced={unplaced} dragging={dragPoint?.code ?? null} onDrag={setDragPoint} />
        : <DhCay L={L} projectName={projName} all={sheets} shown={treeShown} sel={sel} onOpen={open} q={q} setQ={setQ} alarmOnly={alarmOnly} setAlarmOnly={setAlarmOnly}
          onEnter={onSearchEnter} foot={foot} lines={lines} crsName={crsName} />}
      <div className="dv-center">
        {sheet && <div className="dv-head">
          {nb.prev && <button type="button" className="link small dv-nb" onClick={() => step(-1)}><Icon name="ChevronLeft" size={14} /> {nbLabel(nb.prev)}</button>}
          <b className="dv-title">{title}</b>
          {nb.next && <button type="button" className="link small dv-nb" onClick={() => step(1)}>{nbLabel(nb.next)} <Icon name="ChevronRight" size={14} /></button>}
          <span className="grow" />
          {mode === 'place' ? <span className="dv-badge edit">{L.editBadge}</span> : <>
            {(sheet.alarmRed ?? 0) > 0 && <span className="dv-badge r">{L.badge.red(sheet.alarmRed!)}</span>}
            {(sheet.alarmOrange ?? 0) > 0 && <span className="dv-badge o">{L.badge.orange(sheet.alarmOrange!)}</span>}
            {(sheet.alarmYellow ?? 0) > 0 && <span className="dv-badge y">{L.badge.yellow(sheet.alarmYellow!)}</span>}
            <span className="dv-badge">{grp === 'MCN' && allPiezo ? L.nPiezo(pts.length) : L.nSensors(pts.length)}</span></>}
        </div>}
        <div className="dv-main">
          {empty ? <div className="dv-empty">
            <div className="dv-empty-ic"><Icon name="Layers" size={22} /></div>
            <h3>{L.emptyTitle}</h3><p className="muted">{L.emptyText}</p>
            <div className="actions">{admin && <button type="button" className="primary" onClick={() => setAddOpen(true)}><Icon name="FilePlus" size={16} /> {L.add}</button>}
              <button type="button" onClick={() => openOnMap(project)}><Icon name="Map" size={16} /> {L.toMapBtn}</button></div>
            {!admin && <p className="muted small">{L.emptyCustomer}</p>}
          </div> : <>
            {mode === 'place' && admin && <div className="dv-band">
              <Icon name="MapPinPlus" size={16} /><b>{L.placeTitle}</b><span className="muted">{L.placeHint}</span><span className="grow" />
              <label className="check small" title={!sheet?.crsId || sheet.kind !== 'PLAN' ? L.writeSurveyOff : undefined}>
                <input type="checkbox" checked={writeSurvey} disabled={!sheet?.crsId || sheet.kind !== 'PLAN'} onChange={e => setWriteSurvey(e.target.checked)} /> {L.writeSurvey}</label>
              <button type="button" className="small" onClick={() => { setMode(''); resetMode() }}><Icon name="X" size={14} /> {L.done}</button>
            </div>}
            {hint && <div className="dv-band muted small">{hint}</div>}
            <canvas ref={cv} className={'dv-canvas' + (mode ? ' measuring' : hover || hoverSec ? ' hovering' : '')} onPointerDown={onDown} onPointerMove={onMove} onPointerUp={e => void onUp(e)}
              onWheel={onWheel} onAuxClick={e => e.preventDefault()} onDoubleClick={() => { if (mode === 'draw') finishStroke(); else if (mode === 'line') finishLine(); else if (hover && project) openDataPage(project, { point: hover.pointId, measurement: hover.measurementIds[0] ?? null }) }}
              onDragOver={onDragOver} onDragLeave={() => setDragTip(null)} onDrop={onDrop}
              title={hover && !mode ? `${hover.code} – ${hover.name}` : undefined} onPointerLeave={() => { setSnapMark(null); setHoverSec(null) }} />
            {zoomBox && <div className="dv-zoombox" style={{ left: Math.min(zoomBox.x0, zoomBox.x1), top: Math.min(zoomBox.y0, zoomBox.y1), width: Math.abs(zoomBox.x1 - zoomBox.x0), height: Math.abs(zoomBox.y1 - zoomBox.y0) }} />}
            {snapMark && mode && <div className={'dv-snap ' + snapMark.kind.toLowerCase()} style={{ left: snapMark.sx, top: snapMark.sy }} title={snapLabel(snapMark.kind, snapMark.tag) ?? undefined} />}
            {dragTip && dragPoint && <>
              {dragTip.kind && <div className={'dv-snap ' + dragTip.kind.toLowerCase()} style={{ left: S(dragTip.wx, dragTip.wy)[0], top: S(dragTip.wx, dragTip.wy)[1] }} />}
              <div className="dv-tip mono" style={{ left: dragTip.sx + 14, top: dragTip.sy + 14 }}>{dragPoint.code}{dragTip.kind ? ` · ${L.snapPrefix}: ${snapLabel(dragTip.kind, dragTip.tag)}` : ''}<br />
                {isSection ? `${L.chainage} ${grp === 'MCD' ? lyTrinh(dragTip.wx + xo, 1) : soNhom(dragTip.wx, 2)} · ${L.elev} ${soNhom(dragTip.wy, 2)}` : `E ${soNhom(dragTip.wx, 2)} · N ${soNhom(dragTip.wy, 2)}`}</div></>}
            {hoverSec && !mode && (() => { const s2 = sheets.find(s => s.drawingId === hoverSec.sl.drawingId); return <div className="dv-card" style={{ left: hoverSec.x + 14, top: hoverSec.y + 10 }}>
              <div><b>{[hoverSec.sl.code, s2?.name ?? `${L.chainage} ${hoverSec.sl.chainage}`].join(' · ')}</b>
                {(s2?.alarmRed ?? 0) > 0 && <span className="dv-badge r">{L.badge.red(s2!.alarmRed!)}</span>}
                {!(s2?.alarmRed) && (s2?.alarmYellow ?? 0) > 0 && <span className="dv-badge y">{L.badge.yellow(s2!.alarmYellow!)}</span>}</div>
              <div className="muted small">{L.secCard(s2?.block ?? hoverSec.sl.block ?? '', s2?.sensorCount ?? 0, s2?.viewDir ? L.viewsShort[s2.viewDir] ?? '' : '')}</div>
              <div className="small dv-card-link"><Icon name="Rows3" size={14} /> {L.clickSection}</div></div> })()}
            {picked && pickedPos && mode === 'place' && <div className="dv-card" style={{ left: pickedPos[0] + 16, top: pickedPos[1] + 8 }}>
              <div><b className="mono">{picked.code}</b> · {L.placed}</div>
              <div className="muted small mono">{isSection ? `${L.chainage} ${grp === 'MCD' ? lyTrinh(picked.x + xo, 1) : soNhom(picked.x, 2)} · ${L.elev} ${soNhom(picked.y, 2)}` : `E ${soNhom(picked.x, 2)} · N ${soNhom(picked.y, 2)}`} · {L.sourceL}: {L.src[picked.source ?? 'MANUAL'] ?? picked.source}</div>
              <div className="actions"><button type="button" className="small" onClick={() => setCoordOpen(true)}><Icon name="Crosshair" size={14} /> {L.enterCoord}</button>
                {picked.source === 'MANUAL' ? <button type="button" className="small" onClick={() => void removePlacement(picked)}><Icon name="Trash2" size={14} /> {L.remove}</button>
                  : <span className="muted small">{L.removeNote}</span>}</div></div>}
            {layersOpen && sheet && <div className="dv-layers">
              <b>{L.layers}</b>
              <label className="check small"><input type="checkbox" checked={lop.sensors} onChange={e => saveLop({ ...lop, sensors: e.target.checked })} /> {L.lSensors}</label>
              <label className="check small"><input type="checkbox" checked={lop.markup} onChange={e => saveLop({ ...lop, markup: e.target.checked })} /> {L.lMarkup}</label>
              <label className="check small"><input type="checkbox" checked={lop.sections} onChange={e => saveLop({ ...lop, sections: e.target.checked })} /> {L.lSections}</label>
              {isSection && <div className="small"><span className="dv-water" /> {L.water}</div>}
              <b>{L.lCad}</b>
              {vec ? <>{vec.layers.map((l, i) => <label key={l.n + i} className="check small">
                <input type="checkbox" checked={!hidden.has(i)} onChange={() => { const s = new Set(hidden); if (s.has(i)) s.delete(i); else s.add(i); saveLop({ ...lop, cad: [...s] }) }} />
                <i style={{ background: l.c == null || l.c === 7 ? 'var(--text)' : ACI[l.c] ?? 'var(--text)' }} /> {l.n} <span className="muted">({l.k})</span></label>)}
                {hidden.size > 0 && <button type="button" className="small link" onClick={() => saveLop({ ...lop, cad: [] })}>{L.allOn}</button>}</> : <p className="muted small">{L.noCad}</p>}
              <p className="muted small">{L.remembered}</p>
            </div>}
            {sheet && isSection && (() => {
              const hv = sheet.scaleH && sheet.scaleV ? L.titleHV(soNhom(sheet.scaleH), soNhom(sheet.scaleV)) : null
              const sub = grp === 'MCN' ? L.titleView(sheet.viewDir ? (L.viewsShort[sheet.viewDir] ?? '') : '', soNhom(sheet.scaleV ?? sheet.scaleH ?? H)) : hv ?? L.titleView('', soNhom(H))
              return <div className={'dv-tblock' + (grp === 'MCN' ? ' top' : '')}><b>{[sheet.code, sheet.name, grp === 'MCN' ? sheet.block : null].filter(Boolean).join(' · ')}</b><span>{sub.replace(/^ · /, '')}</span>
                {grp === 'MCN' && miniSec && miniSec.sections.length > 0 && <MiniMap L={L} data={miniSec} sel={sel} onOpen={open} />}</div>
            })()}
            {busy && <div className="dv-busy muted">{addOpen ? L.sending : L.loading}</div>}
          </>}
        </div>
        {md && mode === 'measure' && <div className="dv-measure small mono">
          {isSection ? <>{L.distH} <b>{soNhom(Math.abs(md.dx), 2)} m</b> · {L.dh} <b>{soNhom(md.dh, 2)} m</b> · {L.slope} <b>{md.slope != null ? `${soNhom(md.slope, 2)} %` : '—'}</b> · {L.dist} {soNhom(md.d, 2)} m</>
            : <>{L.dist} <b>{soNhom(md.d, 2)} m</b> · {L.az} <b>{phuongVi(md.az)}</b></>}</div>}
        {!empty && <div className="dv-tabs">{tabs.map(id => { const x = sheets.find(s => s.drawingId === id); if (!x) return null
          return <span key={id} className={'dv-tab' + (id === sel ? ' on' : '')}><button type="button" onClick={() => setSel(id)}>{x.code ?? x.name}</button>
            <button type="button" className="icon" aria-label={L.close} onClick={() => { setTabs(t => t.filter(z => z !== id)); if (id === sel) { const rest = tabs.filter(z => z !== id); setSel(rest[rest.length - 1] ?? sel) } }}><Icon name="X" size={12} /></button></span> })}
          {admin && <button type="button" className="icon dv-tabadd" aria-label={L.add} title={L.add} onClick={() => setAddOpen(true)}><Icon name="Plus" size={14} /></button>}</div>}
        <div className="dv-status small">
          <span className="mono">{empty ? '–' : statusPos}{mode === 'place' && dragTip?.kind ? ` · ${snapLabel(dragTip.kind, dragTip.tag)}` : ''}</span>
          <span className="grow" />
          <button type="button" className={'dv-chip-st' + (snapOn ? ' on' : '')} aria-pressed={snapOn} onClick={() => setSnapOn(v => !v)}>{L.snap}</button>
          <button type="button" className={'dv-chip-st' + (gridOn ? ' on' : '')} aria-pressed={gridOn} onClick={() => setGridOn(v => !v)}>{L.grid}</button>
          <button type="button" className={'dv-chip-st' + (labelsOn ? ' on' : '')} aria-pressed={labelsOn} onClick={() => setLabelsOn(v => !v)}>{L.labels}</button>
          <span className="dv-live"><i />{empty ? L.noSheetStatus : mode === 'place' ? L.editing : liveAt ? L.live(gioPhut(liveAt, tz)) : '—'}</span>
        </div>
      </div>
      <aside className="dv-props">
        {empty ? <DhProjectStats L={L} name={projName} sum={summary} />
          : mode === 'place' && admin && sheet && form ? <DhSheetEdit L={L} sheet={sheet} form={form} setForm={setForm} crsList={crsList} lines={lines} busy={busy} onSubmit={() => void submitMeta()}
            onReplace={f => void replaceFile(f)} onDelete={() => void del()} onGeoref={() => setGrOpen(true)} onApprove={() => void approveMeta()} onReject={() => void rejectMeta()}
            onManageLines={() => setLinesOpen(true)} />
            : selP && sheet ? <DhSensorProps L={L} lang={lang} project={project} p={selP} sheet={sheet} live={live} alarm={selAlarm} rule={selRule} tz={tz}
              onAck={async id => { try { await api.ackAlarm(id); notify(L.ackDone); loadAlarms() } catch (e) { setErr((e as Error).message) } }}
              onOpenData={() => openDataPage(project, { point: selP.pointId, measurement: selP.measurementIds[0] ?? null })} onClose={() => setSelPoint(null)} />
              : sheet ? <DhSheetProps L={L} sheet={sheet} pts={pts} live={live} lines={lines} crsName={crsName} sectionsOnLine={sectionsOf} onZoom={zoomTo}
                onManageLines={() => setLinesOpen(true)} admin={admin} layerCount={vec?.layers.length ?? null} /> : null}
        {note && sheet && !isSection && mode === 'place' && <p className="muted small">{note}</p>}
      </aside>
    </div>

    {addOpen && <AddDialog L={L} crsList={crsList} lines={lines} sheets={sheets} busy={busy} onCancel={() => setAddOpen(false)} onSubmit={f => void sendAdd(f)} />}
    {grOpen && sheet?.sourceType === 'IMAGE' && <GeorefDialog L={L} url={`/api/v1/projects/${project}/drawings/${sel}/vector`} initial={null} onCancel={() => setGrOpen(false)} onApply={g => void applyGeoref(g)} />}
    {printOpen && sheet && <PrintDialog L={L} sheets={sheets} current={sheet} preview={preview} defScale={curScale()} busy={batch ? L.printing(batch.i + 1, batch.ids.length) : null}
      onCancel={() => setPrintOpen(false)} onExport={exportPdf} />}
    {coordOpen && picked && <CoordDialog L={L} code={picked.code} section={isSection} x0={isSection && grp === 'MCD' ? lyTrinh(picked.x + xo, 3) : String(Math.round(picked.x * 1000) / 1000)}
      y0={String(Math.round(picked.y * 1000) / 1000)} note={writeSurvey} onCancel={() => setCoordOpen(false)} onError={setErr}
      onSave={(x, y) => { void savePlacement(picked, isSection && grp === 'MCD' ? x - xo : x, y); setCoordOpen(false); setPicked(null) }} />}
    {linesOpen && <LinesDialog L={L} lines={lines} sectionsOf={sectionsOf} draft={lineDraft} setDraft={setLineDraft} canDraw={grp === 'TMB' && !!sheet}
      onClose={() => { setLinesOpen(false); setLineDraft(null) }} onSave={saveLine} onDelete={l => void deleteLine(l)}
      onDraw={d => { setLineDraft(d); setLinesOpen(false); setLinePts([]); setMode('line') }} />}
  </div>
}

/** 7.3: sơ đồ vị trí thu nhỏ – tuyến + đường cắt trên tổng mặt bằng; mặt cắt đang xem tô đậm; bấm đường cắt khác để chuyển. */
function MiniMap({ L, data, sel, onOpen }: { L: ReturnType<typeof tuDien>; data: { lines: MLine[]; sections: SecLine[] }; sel: string; onOpen: (id: string) => void }) {
  const pts = [...data.lines.flatMap(l => l.geometry ?? []), ...data.sections.flatMap(s => [s.a, s.b])]
  if (pts.length < 2) return null
  const xs = pts.map(p => p[0]), ys = pts.map(p => p[1])
  const x0 = Math.min(...xs), x1 = Math.max(...xs), y0 = Math.min(...ys), y1 = Math.max(...ys)
  const W = 200, H = 64, k = Math.min((W - 16) / Math.max(1e-6, x1 - x0), (H - 20) / Math.max(1e-6, y1 - y0))
  const X = (x: number) => 8 + (x - x0) * k, Y = (y: number) => 6 + (y1 - y) * k
  return <div className="dv-mini" title={L.miniMap}><span className="muted">{L.miniMap}</span>
    <svg width={W} height={H} viewBox={`0 0 ${W} ${H}`} role="img" aria-label={L.miniMap}>
      <rect x={4} y={2} width={W - 8} height={H - 14} className="dv-mini-bg" />
      {data.lines.map(l => <polyline key={l.lineId} points={(l.geometry ?? []).map(p => `${X(p[0])},${Y(p[1])}`).join(' ')} className="dv-mini-line" />)}
      {data.sections.map(s => <g key={s.drawingId} className={'dv-mini-sec' + (s.drawingId === sel ? ' on' : '')} onClick={() => onOpen(s.drawingId)}>
        <line x1={X(s.a[0])} y1={Y(s.a[1])} x2={X(s.b[0])} y2={Y(s.b[1])} />
        <text x={X(s.center[0])} y={H - 3} textAnchor="middle">{s.code}</text></g>)}
    </svg></div>
}
