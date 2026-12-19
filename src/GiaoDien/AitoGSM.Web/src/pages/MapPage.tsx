import { OverviewRail } from './OverviewRail'
import { soDo } from '../so'
import { docToaDo, khoangCachM } from '../toado'
import { useCallback, useContext, useEffect, useMemo, useRef, useState } from 'react'
import * as maplibregl from 'maplibre-gl'
import type { GeoJSONSource, LayerSpecification, Map as MlMap, MapLayerMouseEvent, StyleSpecification } from 'maplibre-gl'
import 'maplibre-gl/dist/maplibre-gl.css'
import { Protocol } from 'pmtiles'
import { layers as basemapLayers, namedFlavor } from '@protomaps/basemaps'
// Worker MapLibre đóng gói thành tệp cùng tên miền → không cần nới CSP cho blob: (G0-GIS-X04).
import workerUrl from 'maplibre-gl/dist/maplibre-gl-worker.mjs?worker&url'
import { api, ApiError, http, type Lang, type Me, type OverviewSummary, type Project } from '../api'
import { useSharedProject, openDataPage, readNav, clearNav, navReplace, navPush, routeOf } from '../nav'
import { LangContext } from '../i18n'
import { ErrorBox } from '../ui'
import { tx } from '../lang/tx'
import { LocationManager, type ManageTab, type PreviewPoint } from './MapAdmin'
import { CameraPanel, PointCameras } from './camera/CameraPanel'
import { camApi, type Cam } from '../camera'
import { AnalysisBar, AreaPanel, colorFor, ComparePanel, fmtNum, MULTI_COLOR, NearbyBlock, NO_VALUE_COLOR, RecsPanel, SnapshotReadings, useAD, ValueLegend,
  type Mode, type QuantityInfo, type RecItem, type Scale, type Snapshot, type SnapPoint } from './MapAnalysis'
import { DARK, LIGHT, pal } from '../palette'
import { useLive } from '../live'
import { dongMuc, luoiIdw, mucDongMuc } from '../dongmuc'

/** QĐ-GIS04-03: nội suy không gian (đồng mức) KHÓA cho tới khi kỹ sư duyệt điều kiện kỹ thuật (mật độ mốc, phương pháp, phạm vi). Duyệt xong → đổi thành true. */
const NOI_SUY_DA_DUYET: boolean = false

/**
 * Menu 02 – Bản đồ (GIS-R02 R02-01…08, UID-R01 §5.02, GIS-R03 L01/L06/L07/L09).
 * Chỉ đối tượng có vị trí ĐÃ DUYỆT, hiệu lực hiện tại, chuyển được sang WGS84 mới thành marker (R02-04);
 * mọi trường hợp khác nằm ở danh sách "Chưa định vị" kèm lý do. Bốn trục trạng thái tách riêng, không tô xanh giả (R02-08).
 * Màu marker chỉ phân biệt loại đối tượng / có số đo – KHÔNG phải mức an toàn công trình.
 */

maplibregl.setWorkerUrl(workerUrl)
let protocolAdded = false
export function ensureProtocol() {
  if (protocolAdded) return
  maplibregl.addProtocol('pmtiles', new Protocol().tile)
  protocolAdded = true
}


// ------------------------------------------------------------------ kiểu dữ liệu API GIS-W1/W2
export interface Basemap { available: boolean; tilesUrl: string | null; glyphsUrl: string | null; spriteUrl: string | null; attribution: string; note: string | null; sizeBytes: number | null; updatedAt: string | null }
interface Layer { layerId: string; group: string; name: string; available: boolean; defaultOn: boolean; note: string | null; extra: { total: number; located: number; unlocated: number } | null }
interface FeatureProps {
  objectKind: 'POINT' | 'STATION'; pointId: string | null; stationId: string | null; code: string; name: string
  geometryRevision: number; geometryStatus: string; sourceCrs: string; horizontalDatum: string | null; verticalDatum: string | null
  elevation: number | null; elevationType: string | null; evidenceId: string; surveyMethod: string; accuracyM: number | null
  sensorCount: number; measuredAt: string | null; receivedAt: string | null; freshness: string; ageSeconds: number | null
  alarmState?: string; alarmLevel?: string | null; alarmLabel?: string | null; dataQuality?: string; connectivity?: string
}
interface Feature { type: 'Feature'; id: string; geometry: { type: 'Point'; coordinates: [number, number] }; properties: FeatureProps }
interface FeatureCollection { type: 'FeatureCollection'; truncated: boolean; limit: number; features: Feature[] }
interface Unlocated { objectKind: string; objectId: string; code: string; name: string; reason: string; detail: string | null }
interface SearchHit { objectKind: string; objectId: string; code: string; name: string; located: boolean; coordinates: [number, number] | null }
interface Axis { state: string; reason: string; ageSeconds?: number | null }
interface GeometryV { geometryId: string; geometryStatus: string; sourceCrs: string; sourceEast: number; sourceNorth: number; elevation: number | null; elevationType: string | null; verticalDatum: string | null; accuracyM: number | null; surveyMethod: string; evidenceId: string; sourceDate: string | null; horizontalDatum: string | null; lon: number | null; lat: number | null; transformNote: string | null; effectiveFrom: string; effectiveTo: string | null; revision: number; status: string; approvedAt: string | null }
interface PointMap {
  point: { pointId: string; code: string; name: string; pointType: string; structureElement: string | null; status: string }
  location: { coordinates: [number, number] } | null; unlocatedReason: string | null; geometry: GeometryV | null; geometryHistory: GeometryV[]
  sensors: { sensorId: string; serialNo: string; modelCode: string; elementCode: string | null }[]
  measurements: { measurementId: string; code: string; quantity: string; unit: string; measuredAt: string | null; receivedAt: string | null; value?: number | null; valueUnit?: string | null; valueQuality?: string | null }[]
  status: { alarm: Axis; quality: Axis; connectivity: Axis; freshness: Axis }
}
interface DepthView { elevationVerified: boolean; items: { depthId: string; sensorId: string; serialNo: string; modelCode: string; elementCode: string | null; measuredDepthM: number; tipElevationM: number | null; verticalDatum: string | null; inclined: boolean; sourceDoc: string }[]; sensorsWithoutDepth: string[] }

async function get<T>(url: string): Promise<T> {
  const res = await fetch(url, { headers: { Accept: 'application/json' }, credentials: 'same-origin' }).catch(() => { throw new ApiError(0, 'NETWORK', 'network') })
  const text = await res.text()
  const data = text ? JSON.parse(text) : undefined
  if (!res.ok) throw new ApiError(res.status, data?.code ?? `HTTP_${res.status}`, data?.detail ?? res.statusText, data?.violations ?? [], data?.correlationId)
  return data as T
}

// ------------------------------------------------------------------ nhãn song ngữ (riêng Menu 02)
const L = {
  vi: {
    project: 'Dự án', search: 'Tìm mã điểm hoặc tọa độ (VN-2000 / WGS84)…', ruler: 'Đo khoảng cách', rulerHint: 'Bấm các điểm trên bản đồ – Esc để thoát', basemapL: 'Nền bản đồ', bmMap: 'Bản đồ', bmWhite: 'Nền trắng',
    badCoord: 'Sai định dạng tọa độ – vĩ độ, kinh độ (vd. 21.0285, 105.8542) hoặc E, N mét VN-2000.', coordHit: 'Tọa độ', layers: 'Lớp bản đồ', filter: 'Lọc', fit: 'Về công trình', fullscreen: 'Toàn màn hình',
    unlocated: 'Chưa định vị', all: 'Tất cả', withData: 'Có số đo', noData: 'Chưa có số đo', points: 'Điểm quan trắc', stations: 'Trạm/DAQ',
    details: 'Xem chi tiết', openData: 'Xem dữ liệu', close: 'Đóng', sensors: 'cảm biến',
    lastMeasured: 'Số đo gần nhất (thời điểm đo)', latestValue: 'Giá trị gần nhất', received: 'Máy chủ nhận', noMeasure: 'Chưa có số đo được chấp nhận',
    alarm: 'Cảnh báo', quality: 'Chất lượng', connectivity: 'Kết nối', freshness: 'Độ mới',
    location: 'Vị trí', design: 'Thiết kế', asBuilt: 'Hoàn công', sourceCrs: 'Hệ tọa độ nguồn', sourceXY: 'Tọa độ nguồn (Đông, Bắc)', wgs: 'WGS84 (kinh, vĩ)',
    elevation: 'Cao độ', accuracy: 'Độ chính xác', method: 'Phương pháp', evidence: 'Chứng cứ', revision: 'Phiên bản', approvedAt: 'Duyệt lúc', history: 'Lịch sử vị trí',
    measurements: 'Phép đo', depth: 'Theo chiều sâu', overview: 'Tổng quan', noDepth: 'Chưa có vị trí chiều sâu đã duyệt cho điểm này.',
    depthMd: 'Hiển thị theo chiều sâu dọc lỗ khoan (MD). Chưa đủ cao độ + mốc cao độ đã duyệt cho mọi đầu đo nên không vẽ theo cao độ (R02-07).',
    depthInclined: 'Lỗ khoan xiên: MD không phải độ sâu đứng.', depthElev: 'Vẽ theo cao độ đầu đo đã duyệt', withoutDepth: 'cảm biến đang lắp chưa có vị trí chiều sâu',
    noBasemap: 'Chưa cài bản đồ nền tự lưu – chỉ hiển thị điểm đã định vị trên nền trống.', truncated: 'Quá nhiều đối tượng – phóng to để xem đủ trong khung nhìn.',
    noLocated: 'Chưa có điểm nào có vị trí đã duyệt. Xem danh sách "Chưa định vị".', legend: 'Màu chỉ phân biệt loại đối tượng và có/chưa có số đo – không phải mức an toàn.',
    reason: { NO_GEOMETRY: 'Chưa có hồ sơ vị trí', PENDING_APPROVAL: 'Vị trí đang chờ duyệt', NOT_EFFECTIVE_AT_ASOF: 'Không có vị trí hiệu lực tại thời điểm xem', NOT_TRANSFORMABLE: 'Không chuyển được sang WGS84 (thiếu tham số datum / hệ địa phương chưa duyệt)' } as Record<string, string>,
    state: { ACTIVE: 'Đang vượt ngưỡng', NORMAL: 'Không vượt ngưỡng', NOT_CONFIGURED: 'Chưa cấu hình ngưỡng', INSUFFICIENT_DATA: 'Chưa đủ căn cứ', HISTORICAL_NOT_EVALUATED: 'Không đánh giá cho thời điểm quá khứ', NOT_AVAILABLE: 'Chưa có hệ cảnh báo', NOT_EVALUATED: 'Chưa đánh giá', UNKNOWN: 'Chưa rõ', NO_DATA: 'Chưa có số đo', POLICY_NOT_SET: 'Chưa đặt ngưỡng', FRESH: 'Mới', STALE: 'Trễ', ONLINE: 'Đang kết nối', OFFLINE: 'Mất liên lạc', DEVICE_ERROR: 'Lỗi đọc thiết bị', NOT_CONNECTED: 'Chưa kết nối', VALID: 'Hợp lệ', SUSPECT: 'Nghi vấn', INVALID: 'Không hợp lệ' } as Record<string, string>,
    ago: 'trước', min: 'phút', hour: 'giờ', day: 'ngày', none: 'Không có', unavailable: 'chưa có', results: 'Kết quả', notLocatedHit: 'chưa định vị',
    viewerHint: 'Vị trí do AITOGY nhập và duyệt từ hồ sơ có chứng cứ.', manage: 'Quản lý vị trí', addLoc: 'Bấm vào một mục để nhập vị trí.',
    stackTitle: 'cảm biến tại vị trí này', stackHint: 'cùng vị trí, khác độ sâu',
    code: 'Mã', type: 'Loại', value: 'Giá trị gần nhất', pickHint: 'Bấm một dòng để xem trạng thái cảm biến đó.',
    allProjects: 'Tất cả dự án', projAlarm: 'cảm biến đang vượt ngưỡng', projOk: 'Không có cảm biến vượt ngưỡng', openProject: 'Mở dự án trên bản đồ',
    level: 'Mức', noLatLon: 'dự án chưa có tọa độ', allHint: 'Bấm một dự án để xem cảnh báo của dự án đó.',
    kind: { PIEZO: 'Piezometer', EXT: 'Extensometer', TEMP: 'Nhiệt kế', SETTLE: 'Đo lún', CRACK: 'Đo khe', STRAIN: 'Strain gauge', TILT: 'Đo nghiêng', INCL: 'Inclinometer', WEIR: 'Đập tràn đo thấm', LEVEL: 'Mực nước', PRESS: 'Áp suất', FLOW: 'Lưu lượng', LOAD: 'Lực', EP: 'Áp lực đất' } as Record<string, string>,
  },
  en: {
    project: 'Project', search: 'Search point code or coordinates (VN-2000 / WGS84)…', ruler: 'Measure distance', rulerHint: 'Click points on the map – Esc to quit', basemapL: 'Basemap', bmMap: 'Map', bmWhite: 'Blank',
    badCoord: 'Invalid coordinates – latitude, longitude (e.g. 21.0285, 105.8542) or VN-2000 E, N in metres.', coordHit: 'Coordinates', layers: 'Map layers', filter: 'Filter', fit: 'Zoom to project', fullscreen: 'Full screen',
    unlocated: 'Not located', all: 'All', withData: 'Has data', noData: 'No data yet', points: 'Monitoring points', stations: 'Stations/DAQ',
    details: 'Details', openData: 'View data', close: 'Close', sensors: 'sensors',
    lastMeasured: 'Latest sample (measured at)', latestValue: 'Latest value', received: 'Server received', noMeasure: 'No accepted samples yet',
    alarm: 'Alarm', quality: 'Quality', connectivity: 'Connectivity', freshness: 'Freshness',
    location: 'Location', design: 'Design', asBuilt: 'As-built', sourceCrs: 'Source CRS', sourceXY: 'Source coordinates (E, N)', wgs: 'WGS84 (lon, lat)',
    elevation: 'Elevation', accuracy: 'Accuracy', method: 'Method', evidence: 'Evidence', revision: 'Revision', approvedAt: 'Approved at', history: 'Location history',
    measurements: 'Measurements', depth: 'Depth view', overview: 'Overview', noDepth: 'No approved depth positions for this point.',
    depthMd: 'Shown by measured depth along hole (MD). Not every tip has an approved elevation + vertical datum, so no elevation view (R02-07).',
    depthInclined: 'Inclined hole: MD is not vertical depth.', depthElev: 'Drawn by approved tip elevation', withoutDepth: 'installed sensors without a depth position',
    noBasemap: 'Self-hosted basemap not installed – located points shown on a blank background.', truncated: 'Too many objects – zoom in to see all in view.',
    noLocated: 'No point has an approved location yet. See the "Not located" list.', legend: 'Colour only distinguishes object type and data presence – not a safety level.',
    reason: { NO_GEOMETRY: 'No location record', PENDING_APPROVAL: 'Location awaiting approval', NOT_EFFECTIVE_AT_ASOF: 'No location effective at the viewed time', NOT_TRANSFORMABLE: 'Cannot transform to WGS84 (missing datum parameters / local CRS not approved)' } as Record<string, string>,
    state: { ACTIVE: 'Threshold exceeded', NORMAL: 'Within thresholds', NOT_CONFIGURED: 'No threshold configured', INSUFFICIENT_DATA: 'Insufficient evidence', HISTORICAL_NOT_EVALUATED: 'Not evaluated for past time', NOT_AVAILABLE: 'No alarm system yet', NOT_EVALUATED: 'Not evaluated', UNKNOWN: 'Unknown', NO_DATA: 'No data yet', POLICY_NOT_SET: 'No threshold set', FRESH: 'Fresh', STALE: 'Late', ONLINE: 'Online', OFFLINE: 'Offline', DEVICE_ERROR: 'Device read error', NOT_CONNECTED: 'Not connected', VALID: 'Valid', SUSPECT: 'Suspect', INVALID: 'Invalid' } as Record<string, string>,
    ago: 'ago', min: 'min', hour: 'h', day: 'd', none: 'None', unavailable: 'not available', results: 'Results', notLocatedHit: 'not located',
    viewerHint: 'Locations are entered and approved by AITOGY from evidenced records.', manage: 'Manage locations', addLoc: 'Click an item to enter its location.',
    stackTitle: 'sensors at this location', stackHint: 'same position, different depths',
    code: 'Code', type: 'Type', value: 'Latest value', pickHint: 'Click a row to see that sensor status.',
    allProjects: 'All projects', projAlarm: 'sensors over threshold', projOk: 'No sensor over threshold', openProject: 'Open project on map',
    level: 'Level', noLatLon: 'projects without coordinates', allHint: 'Click a project to see its alarms.',
    kind: { PIEZO: 'Piezometer', EXT: 'Extensometer', TEMP: 'Thermometer', SETTLE: 'Settlement', CRACK: 'Crack/joint meter', STRAIN: 'Strain gauge', TILT: 'Tilt', INCL: 'Inclinometer', WEIR: 'Seepage weir', LEVEL: 'Water level', PRESS: 'Pressure', FLOW: 'Flow', LOAD: 'Load', EP: 'Earth pressure' } as Record<string, string>,
  },
}
type Dict = typeof L.vi

const P = pal() // bảng màu chung (palette.ts = token CSS chuẩn AitoGrout)
const COLORS = { point: P.point, pointNoData: P.off, station: P.station, cluster: P.cluster, selected: P.selected, draft: P.draft }

function fmt(iso: string | null | undefined, tz: string) {
  if (!iso) return '—'
  try { return new Intl.DateTimeFormat('sv-SE', { timeZone: tz, year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', second: '2-digit' }).format(new Date(iso)) } catch { return iso }
}
function ageText(sec: number | null | undefined, d: Dict) {
  if (sec == null) return null
  const m = sec / 60
  return m < 60 ? `${Math.max(1, Math.round(m))} ${d.min} ${d.ago}` : m < 2880 ? `${Math.round(m / 60)} ${d.hour} ${d.ago}` : `${Math.round(m / 1440)} ${d.day} ${d.ago}`
}

export function buildStyle(b: Basemap | null, lang: Lang, dark: boolean): StyleSpecification {
  const origin = window.location.origin
  const bg: LayerSpecification = { id: 'nen-trong', type: 'background', paint: { 'background-color': (dark ? DARK : LIGHT).mapBg } }
  if (!b?.available || !b.tilesUrl) return { version: 8, sources: {}, layers: [bg], ...(b?.glyphsUrl ? { glyphs: origin + b.glyphsUrl } : {}) }
  const layers = (basemapLayers('nen', namedFlavor(dark ? 'dark' : 'light'), { lang }) as LayerSpecification[])
    .filter(l => (b.glyphsUrl || l.type !== 'symbol'))
    .filter(l => b.spriteUrl || !(l.type === 'symbol' && l.layout && 'icon-image' in l.layout))
  return {
    version: 8,
    ...(b.glyphsUrl ? { glyphs: origin + b.glyphsUrl } : {}),
    ...(b.spriteUrl ? { sprite: origin + b.spriteUrl } : {}),
    sources: { nen: { type: 'vector', url: 'pmtiles://' + origin + b.tilesUrl, attribution: b.attribution } },
    layers,
  }
}

type SourceData = Parameters<GeoJSONSource['setData']>[0]
const EMPTY: FeatureCollection = { type: 'FeatureCollection', truncated: false, limit: 0, features: [] }

/** Cột phải mặc định của Bản đồ = Tổng quan (QĐ chủ dự án 26/11/2026: chỉ còn 3 menu Bản đồ · Dữ liệu · Cài đặt). */
const OVERVIEW_KEY = 'aito.map.overview'

export function MapPage({ me }: { me: Me }) {
  const lang = useContext(LangContext)
  const d = L[lang]
  const [projects, setProjects] = useState<Project[] | null>(null)
  const [nav] = useState(() => readNav('ban-do'))
  useEffect(() => { if (nav) clearNav('ban-do') }, [nav])
  const [project, setProject] = useSharedProject(nav?.p)
  const [basemap, setBasemap] = useState<Basemap | null>(null)
  const [layerList, setLayerList] = useState<Layer[]>([])
  const [show, setShow] = useState({ L01: true, L06: true, L07: false })
  const [filter, setFilter] = useState<'all' | 'data' | 'nodata'>('all')
  const [fc, setFc] = useState<FeatureCollection>(EMPTY)
  const [unlocated, setUnlocated] = useState<Unlocated[] | null>(null)
  const [sel, setSel] = useState<Feature | null>(null)
  /** Các cảm biến trùng / gần trùng vị trí tại chỗ vừa bấm (chủ dự án 04/12/2026 – lỗ khoan nhiều đầu đo ở các độ sâu khác nhau). */
  const [stack, setStack] = useState<Feature[] | null>(null)
  /** «Tất cả dự án» (chủ dự án 04/12/2026): quản trị / khách nhiều dự án thấy MỌI dự án trên một bản đồ, dự án đang cảnh báo nhấp nháy theo cấp. */
  const [all, setAll] = useState(false)
  const allRef = useRef(all); allRef.current = all
  const [sum, setSum] = useState<OverviewSummary | null>(null)
  const [projSel, setProjSel] = useState<string | null>(null)
  const [panel, setPanel] = useState<'detail' | 'unlocated' | 'manage' | 'compare' | 'area' | 'recs' | 'camera' | null>(null)
  const [camFocus, setCamFocus] = useState<string | null>(null)
  const [cams, setCams] = useState<Cam[]>([])
  const [overview, setOverview] = useState(() => { try { const v = localStorage.getItem(OVERVIEW_KEY); return v === null ? window.innerWidth >= 1280 : v !== '0' } catch { return true } })
  /** B5: thanh giá trị theo thời gian ẩn mặc định – mở ở Phân tích › Giá trị theo thời gian. */
  const [valuesBar, setValuesBar] = useState(false)
  useEffect(() => { try { localStorage.setItem(OVERVIEW_KEY, overview ? '1' : '0') } catch { /* bỏ qua */ } }, [overview])
  /** Cột Tổng quan: bấm cảm biến / dự án (có thể thuộc dự án khác) → chờ điểm của dự án đó tải xong rồi tới đúng điểm, hoặc vùng 500 m quanh dự án. */
  const [pending, setPending] = useState<{ project: string; point: string | null; detail?: boolean } | null>(() => nav?.p ? { project: nav.p, point: nav.pt, detail: nav.o === '1' } : null)
  const [fcFor, setFcFor] = useState('')
  // GIS-W3 – phân tích
  const ad = useAD()
  const [mode, setMode] = useState<Mode>('diem')
  const [quantities, setQuantities] = useState<QuantityInfo[]>([])
  const [quantity, setQuantity] = useState('')
  const [asOf, setAsOf] = useState<string | null>(null)
  const [flags, setFlags] = useState(false)
  const [snap, setSnap] = useState<Snapshot | null>(null)
  const [snapLoading, setSnapLoading] = useState(false)
  const [scale, setScale] = useState<Scale | null>(null)
  const [cmpA, setCmpA] = useState<string | null>(null)
  const [cmpB, setCmpB] = useState<string | null>(null)
  const [drawing, setDrawing] = useState(false)
  const [verts, setVerts] = useState<[number, number][]>([])
  const [density, setDensity] = useState(false)
  const [contour, setContour] = useState(false) // GD-6 (2.2): đồng mức theo giá trị đang xem – khóa theo QĐ-GIS04-03
  const modeRef = useRef(mode); modeRef.current = mode
  const drawRef = useRef(drawing); drawRef.current = drawing
  const cmpRef = useRef<[string | null, string | null]>([cmpA, cmpB]); cmpRef.current = [cmpA, cmpB]
  const [manageTab, setManageTab] = useState<ManageTab>('duyet')
  const [preselect, setPreselect] = useState<string | null>(null)
  const [rev, setRev] = useState(0)
  const admin = me.role === 'AITOGY_ADMIN'
  const [pop, setPop] = useState<'layers' | 'filter' | 'analysis' | null>(null)
  const [q, setQ] = useState('')
  const [hits, setHits] = useState<SearchHit[] | null>(null)
  const [coordErr, setCoordErr] = useState<string | null>(null)
  const [ruler, setRuler] = useState<[number, number][] | null>(null) // GD-6 (2.2 – 26): thước đo – null = tắt
  const [blank, setBlank] = useState(false) // GD-6 (2.2 – 27): nền trắng (ảnh vệ tinh chờ chọn nguồn)
  const [error, setError] = useState<unknown>(null)
  const [ready, setReady] = useState(false)
  const wrapRef = useRef<HTMLDivElement>(null)
  const mapEl = useRef<HTMLDivElement>(null)
  const mapRef = useRef<MlMap | null>(null)
  const fcRef = useRef(fc)
  fcRef.current = fc
  const dark = useMemo(() => window.matchMedia?.('(prefers-color-scheme: dark)').matches ?? false, [])
  const p = projects?.find(x => x.projectId === project)

  useEffect(() => {
    api.projects().then(ps => {
      setProjects(ps); if (!ps.some(x => x.projectId === project) && ps[0]) setProject(ps[0].projectId)
      if (!nav?.p && ps.length > 1) setAll(true) // nhiều dự án: mở bản đồ ở chế độ Tất cả dự án
    }, setError)
    get<Basemap>('/api/v1/map/basemap').then(setBasemap, () => setBasemap({ available: false, tilesUrl: null, glyphsUrl: null, spriteUrl: null, attribution: '', note: null, sizeBytes: null, updatedAt: null }))
  }, []) // eslint-disable-line react-hooks/exhaustive-deps

  // ---------------------------------------------------------------- tạo bản đồ (một lần khi đã biết bản đồ nền)
  useEffect(() => {
    if (!basemap || !mapEl.current || mapRef.current) return
    ensureProtocol()
    const map = new maplibregl.Map({
      container: mapEl.current, style: buildStyle(basemap, lang, dark), center: [105.8, 17.5], zoom: 4.6, minZoom: 3, maxZoom: 20,
      attributionControl: { compact: true }, dragRotate: false, pitchWithRotate: false,
      // Giới hạn vùng nhìn quanh Việt Nam + Lào (khu vực đã xác nhận 23/11/2026)
      maxBounds: [[95, 4], [116, 26]],
    })
    map.touchZoomRotate.disableRotation()
    map.addControl(new maplibregl.NavigationControl({ showCompass: false }), 'bottom-right')
    map.addControl(new maplibregl.ScaleControl({ unit: 'metric' }), 'bottom-left')
    map.on('load', () => {
      // Quầng nhấp nháy dưới điểm đang vượt ngưỡng (30/11/2026) – nguồn riêng KHÔNG gom cụm: điểm nằm trong cụm khi thu nhỏ vẫn nhấp nháy
      map.addSource('canh-bao', { type: 'geojson', data: EMPTY as unknown as SourceData })
      map.addLayer({ id: 'canh-bao-nhay', type: 'circle', source: 'canh-bao',
        paint: { 'circle-color': ['case', ['==', ['get', 'alarmLevel'], 'RED'], P.lvRed, ['==', ['get', 'alarmLevel'], 'ORANGE'], P.lvOrange, P.lvYellow],
          'circle-radius': 24, 'circle-opacity': 0.5, 'circle-blur': 0.5, 'circle-pitch-alignment': 'map' } })
      map.addSource('doi-tuong', { type: 'geojson', data: EMPTY as unknown as SourceData, cluster: true, clusterRadius: 42, clusterMaxZoom: 15 })
      map.addLayer({ id: 'cum', type: 'circle', source: 'doi-tuong', filter: ['has', 'point_count'],
        paint: { 'circle-color': COLORS.cluster, 'circle-opacity': 0.85, 'circle-stroke-color': '#ffffff', 'circle-stroke-width': 2,
          'circle-radius': ['step', ['get', 'point_count'], 14, 20, 18, 100, 24, 1000, 30] } })
      map.addLayer({ id: 'diem', type: 'circle', source: 'doi-tuong', filter: ['!', ['has', 'point_count']],
        paint: {
          'circle-color': ['case', ['has', 'vcolor'], ['get', 'vcolor'], ['==', ['get', 'objectKind'], 'STATION'], COLORS.station, ['==', ['get', 'freshness'], 'NO_DATA'], COLORS.pointNoData, COLORS.point],
          'circle-radius': ['interpolate', ['linear'], ['zoom'], 5, 5, 14, 8],
          // Viền màu chỉ khi đang vượt ngưỡng THẬT (ALM-SRS-40); màu nền không phải mức an toàn
          'circle-stroke-color': ['case', ['!=', ['get', 'alarmState'], 'ACTIVE'], '#ffffff', ['==', ['get', 'alarmLevel'], 'RED'], P.lvRed, ['==', ['get', 'alarmLevel'], 'ORANGE'], P.lvOrange, P.lvYellow],
          'circle-stroke-width': ['case', ['==', ['get', 'alarmState'], 'ACTIVE'], 4, 1.5],
        } })
      map.addLayer({ id: 'chon', type: 'circle', source: 'doi-tuong', filter: ['==', ['get', 'fid'], ''],
        paint: { 'circle-color': 'rgba(0,0,0,0)', 'circle-radius': 13, 'circle-stroke-color': COLORS.selected, 'circle-stroke-width': 3 } })
      // Vòng sóng lan tỏa TRÊN cùng (không bị cụm điểm che) – viền màu theo cấp cảnh báo
      map.addLayer({ id: 'canh-bao-vong', type: 'circle', source: 'canh-bao',
        paint: { 'circle-color': 'rgba(0,0,0,0)', 'circle-radius': 20, 'circle-stroke-width': 4, 'circle-stroke-opacity': 0.9, 'circle-pitch-alignment': 'map',
          'circle-stroke-color': ['case', ['==', ['get', 'alarmLevel'], 'RED'], P.lvRed, ['==', ['get', 'alarmLevel'], 'ORANGE'], P.lvOrange, P.lvYellow] } })
      // Thống kê vùng (đa giác người dùng vẽ) và mật độ điểm (tắt mặc định – QĐ-GIS04-01)
      map.addSource('vung', { type: 'geojson', data: EMPTY as unknown as SourceData })
      map.addLayer({ id: 'vung-nen', type: 'fill', source: 'vung', filter: ['==', ['geometry-type'], 'Polygon'], paint: { 'fill-color': COLORS.selected, 'fill-opacity': 0.12 } })
      map.addLayer({ id: 'vung-vien', type: 'line', source: 'vung', paint: { 'line-color': COLORS.selected, 'line-width': 2, 'line-dasharray': [2, 1] } })
      map.addLayer({ id: 'vung-dinh', type: 'circle', source: 'vung', filter: ['==', ['geometry-type'], 'Point'], paint: { 'circle-radius': 4, 'circle-color': COLORS.selected } })
      // Vùng bán kính 500 m quanh dự án (bấm dự án / cảm biến chưa định vị ở cột Tổng quan)
      map.addSource('vung-du-an', { type: 'geojson', data: EMPTY as unknown as SourceData })
      map.addLayer({ id: 'vung-du-an-nen', type: 'fill', source: 'vung-du-an', paint: { 'fill-color': P.area, 'fill-opacity': 0.08 } })
      map.addLayer({ id: 'vung-du-an-vien', type: 'line', source: 'vung-du-an', paint: { 'line-color': P.area, 'line-width': 2, 'line-dasharray': [3, 2] } })
      map.addSource('dong-muc', { type: 'geojson', data: EMPTY as unknown as SourceData })
      map.addLayer({ id: 'dong-muc', type: 'line', source: 'dong-muc', paint: { 'line-color': '#1667D9', 'line-width': 1.4, 'line-opacity': 0.85 } })
      map.addLayer({ id: 'dong-muc-nhan', type: 'symbol', source: 'dong-muc', layout: { 'symbol-placement': 'line', 'text-field': ['get', 'label'], 'text-size': 11 },
        paint: { 'text-color': '#1667D9', 'text-halo-color': '#ffffff', 'text-halo-width': 1.5 } })
      map.addSource('mat-do', { type: 'geojson', data: EMPTY as unknown as SourceData })
      map.addLayer({ id: 'mat-do', type: 'heatmap', source: 'mat-do', layout: { visibility: 'none' },
        paint: { 'heatmap-radius': ['interpolate', ['linear'], ['zoom'], 5, 12, 15, 40], 'heatmap-opacity': 0.65 } }, 'cum')
      // Xem trước bản NHÁP (chưa duyệt) – chỉ AITOGY, không phải vị trí chính thức
      map.addSource('xem-truoc', { type: 'geojson', data: EMPTY as unknown as SourceData })
      map.addLayer({ id: 'nhap', type: 'circle', source: 'xem-truoc',
        paint: { 'circle-color': '#ffffff', 'circle-radius': 7, 'circle-stroke-color': COLORS.draft, 'circle-stroke-width': 3 } })
      if (basemap.glyphsUrl) {
        map.addLayer({ id: 'nhap-nhan', type: 'symbol', source: 'xem-truoc',
          layout: { 'text-field': ['concat', 'NHÁP ', ['get', 'label']], 'text-font': ['Noto Sans Medium'], 'text-size': 11, 'text-offset': [0, 1.4], 'text-anchor': 'top', 'text-allow-overlap': true },
          paint: { 'text-color': COLORS.draft, 'text-halo-color': '#ffffff', 'text-halo-width': 1.5 } })
        map.addLayer({ id: 'cum-so', type: 'symbol', source: 'doi-tuong', filter: ['has', 'point_count'],
          layout: { 'text-field': ['get', 'point_count_abbreviated'], 'text-font': ['Noto Sans Medium'], 'text-size': 12 }, paint: { 'text-color': '#ffffff' } })
        map.addLayer({ id: 'diem-ma', type: 'symbol', source: 'doi-tuong', filter: ['!', ['has', 'point_count']], minzoom: 12,
          layout: { 'text-field': ['case', ['has', 'vlabel'], ['concat', ['get', 'code'], '\n', ['get', 'vlabel']], ['has', 'stackLabel'], ['get', 'stackLabel'], ['get', 'code']], 'text-font': ['Noto Sans Medium'], 'text-size': 11, 'text-offset': [0, 1.3], 'text-anchor': 'top', 'text-optional': true },
          paint: { 'text-color': P.text, 'text-halo-color': P.halo, 'text-halo-width': 1.4 } })
      }
      // Tất cả dự án: mỗi dự án một chấm tại tọa độ dự án; màu theo cấp cảnh báo đang hoạt động (không phải mức an toàn khi không có cảnh báo)
      map.addSource('du-an', { type: 'geojson', data: EMPTY as unknown as SourceData })
      map.addLayer({ id: 'du-an-diem', type: 'circle', source: 'du-an', layout: { visibility: 'none' },
        paint: { 'circle-radius': 11, 'circle-stroke-color': '#ffffff', 'circle-stroke-width': 2.5,
          'circle-color': ['match', ['get', 'level'], 'RED', P.lvRed, 'ORANGE', P.lvOrange, 'YELLOW', P.lvYellow, COLORS.point] } })
      if (basemap.glyphsUrl) map.addLayer({ id: 'du-an-nhan', type: 'symbol', source: 'du-an', layout: { visibility: 'none',
        'text-field': ['get', 'label'], 'text-font': ['Noto Sans Medium'], 'text-size': 12, 'text-offset': [0, 1.5], 'text-anchor': 'top', 'text-optional': true },
        paint: { 'text-color': P.text, 'text-halo-color': P.halo, 'text-halo-width': 1.5 } })
      map.on('click', 'du-an-diem', (e: MapLayerMouseEvent) => { const id = e.features?.[0]?.properties?.id as string | undefined; if (id) setProjSel(id) })
      map.on('mouseenter', 'du-an-diem', () => { map.getCanvas().classList.add('pointer') })
      map.on('mouseleave', 'du-an-diem', () => { map.getCanvas().classList.remove('pointer') })
      // AitoCamera R04: lớp Camera (vị trí riêng hoặc theo điểm đo liên kết) – bấm để xem
      map.addSource('camera', { type: 'geojson', data: EMPTY as unknown as SourceData })
      map.addLayer({ id: 'camera-diem', type: 'circle', source: 'camera', paint: { 'circle-radius': 7, 'circle-color': P.selected, 'circle-stroke-color': '#ffffff', 'circle-stroke-width': 2,
        'circle-opacity': ['case', ['get', 'ok'], 1, 0.45] } })
      if (basemap.glyphsUrl) map.addLayer({ id: 'camera-nhan', type: 'symbol', source: 'camera', minzoom: 13,
        layout: { 'text-field': ['get', 'name'], 'text-font': ['Noto Sans Medium'], 'text-size': 11, 'text-offset': [0, -1.4], 'text-anchor': 'bottom', 'text-optional': true },
        paint: { 'text-color': P.text, 'text-halo-color': P.halo, 'text-halo-width': 1.4 } })
      map.on('click', 'camera-diem', (e: MapLayerMouseEvent) => {
        const id = e.features?.[0]?.properties?.id as string | undefined
        if (id) { setCamFocus(id); setPanel('camera') }
      })
      map.on('mouseenter', 'camera-diem', () => { map.getCanvas().classList.add('pointer') })
      map.on('mouseleave', 'camera-diem', () => { map.getCanvas().classList.remove('pointer') })
      map.on('click', 'cum', async (e: MapLayerMouseEvent) => {
        const f = e.features?.[0]
        if (!f) return
        const z = await (map.getSource('doi-tuong') as GeoJSONSource).getClusterExpansionZoom(f.properties.cluster_id as number)
        map.easeTo({ center: (f.geometry as unknown as { coordinates: [number, number] }).coordinates as [number, number], zoom: z })
      })
      map.on('click', 'diem', (e: MapLayerMouseEvent) => {
        if (drawRef.current) return
        const props = e.features?.[0]?.properties
        const fid = props?.fid as string | undefined
        if (!fid) return
        if (modeRef.current === 'sosanh' && props?.objectKind === 'POINT') {
          // So sánh: chọn A rồi B ngay trên bản đồ (SRS-047)
          const [a, b] = cmpRef.current
          if (!a || (a && b)) { setCmpA(fid); setCmpB(null) } else if (fid !== a) setCmpB(fid)
          setPanel('compare')
          return
        }
        // Nhiều điểm đo trùng / gần trùng vị trí (cách nhau ≤ 8 px trên màn hình) → danh sách để chọn đúng cảm biến
        const pad = 8
        const near = map.queryRenderedFeatures([[e.point.x - pad, e.point.y - pad], [e.point.x + pad, e.point.y + pad]], { layers: ['diem'] })
        const ids = [...new Set(near.map(x => x.properties?.fid as string | undefined).filter((x): x is string => !!x))]
        const list = ids.map(id => fcRef.current.features.find(x => x.id === id)).filter((x): x is Feature => !!x && x.properties.objectKind === 'POINT')
        if (list.length > 1) { setStack(sortStack(list)); setSel(null); setPanel(pp => pp === 'unlocated' || pp === 'recs' || pp === 'detail' ? null : pp); return }
        const hit = fcRef.current.features.find(x => x.id === fid)
        if (hit) { setStack(null); setSel(hit); setPanel(pp => pp === 'unlocated' || pp === 'recs' ? null : pp) }
      })
      map.on('click', (e: maplibregl.MapMouseEvent) => {
        if (drawRef.current) { setVerts(v => [...v, [Number(e.lngLat.lng.toFixed(7)), Number(e.lngLat.lat.toFixed(7))]]); return }
        if (allRef.current) { if (map.queryRenderedFeatures(e.point, { layers: ['du-an-diem'] }).length === 0) setProjSel(null); return }
        if (map.queryRenderedFeatures(e.point, { layers: ['diem', 'cum'] }).length === 0) { setSel(null); setStack(null); setPanel(pp => pp === 'detail' ? null : pp) }
      })
      for (const id of ['diem', 'cum']) {
        map.on('mouseenter', id, () => { map.getCanvas().classList.add('pointer') })
        map.on('mouseleave', id, () => { map.getCanvas().classList.remove('pointer') })
      }
      setReady(true)
    })
    mapRef.current = map
    return () => { map.remove(); mapRef.current = null; setReady(false) }
  }, [basemap]) // eslint-disable-line react-hooks/exhaustive-deps

  // ---------------------------------------------------------------- lớp Camera (AitoCamera R04)
  useEffect(() => {
    if (!project) { setCams([]); return }
    camApi.list(project).then(setCams, () => setCams([]))
  }, [project])
  useEffect(() => {
    const src = mapRef.current?.getSource('camera') as GeoJSONSource | undefined
    if (!src) return
    const pos = (c: Cam): [number, number] | null => c.longitude != null && c.latitude != null ? [c.longitude, c.latitude]
      : (() => { const pid = c.location?.pointId ?? c.links[0]?.pointId; const f = pid ? fc.features.find(x => x.properties.pointId === pid) : undefined; return f ? f.geometry.coordinates : null })()
    const feats = cams.map(c => ({ c, xy: pos(c) })).filter(x => x.xy).map(({ c, xy }) => ({ type: 'Feature', geometry: { type: 'Point', coordinates: xy },
      properties: { id: c.cameraId, name: c.displayName, ok: c.status === 'VERIFIED' } }))
    src.setData({ type: 'FeatureCollection', features: feats } as unknown as SourceData)
  }, [cams, fc, ready])

  // ---------------------------------------------------------------- tải dữ liệu dự án
  const loadFeatures = useCallback(async (bbox?: string) => {
    if (!project) return
    const layers = ['L06', 'L07'].filter(l => show[l as 'L06' | 'L07']).join(',')
    if (!layers) { setFc(EMPTY); return }
    try {
      const r = await get<FeatureCollection>(`/api/v1/projects/${project}/map/features?layers=${layers}&limit=5000${bbox ? '&bbox=' + bbox : ''}`)
      setFc(r); setFcFor(project)
      return r
    } catch (e) { setError(e) }
  }, [project, show])
  // Kiến trúc R01 tầng ④: có số mới / cảnh báo đổi → tải lại lớp điểm (màu, giá trị) ngay, không chờ F5
  useLive(project, () => { void loadFeatures() })

  const fitAll = useCallback((features: Feature[]) => {
    const map = mapRef.current
    if (!map || features.length === 0) return
    const b = new maplibregl.LngLatBounds()
    features.forEach(f => b.extend(f.geometry.coordinates))
    map.fitBounds(b, { padding: 60, maxZoom: 16, duration: 600 })
  }, [])

  useEffect(() => {
    if (!project) return
    setSel(null); setStack(null); setPanel(null); setHits(null); setUnlocated(null); setError(null)
    get<{ layers: Layer[] }>(`/api/v1/projects/${project}/map/layers`).then(r => setLayerList(r.layers), setError)
    get<{ items: Unlocated[] }>(`/api/v1/projects/${project}/map/unlocated`).then(r => setUnlocated(r.items), setError)
  }, [project])

  // ---------------------------------------------------------------- GIS-W3: đại lượng + ảnh chụp theo asOf
  useEffect(() => {
    if (!project) return
    setQuantity(''); setSnap(null); setScale(null); setCmpA(null); setCmpB(null); setVerts([]); setDrawing(false)
  }, [project])
  useEffect(() => {
    if (!project) return
    get<QuantityInfo[]>(`/api/v1/projects/${project}/map/analysis/quantities`).then(setQuantities, () => setQuantities([]))
  }, [project, rev])

  useEffect(() => {
    if (!project || !quantity || mode === 'sosanh') { setSnap(null); return }
    let alive = true
    const t = window.setTimeout(async () => {
      setSnapLoading(true)
      try {
        const s = await http.post<Snapshot>(`/api/v1/projects/${project}/map/analysis/snapshot`, { asOfUtc: asOf, quantityCode: quantity, qualityPolicy: flags ? 'SHOW_WITH_FLAGS' : 'VALID_ONLY' })
        if (!alive) return
        setSnap(s); setError(null)
        // Thang màu: khóa thì giữ nguyên để cùng giá trị → cùng màu giữa các thời điểm (QĐ-GIS04-06)
        setScale(sc => sc?.locked ? sc : s.legend.min != null && s.legend.max != null ? { min: s.legend.min, max: s.legend.max, locked: mode === 'thoigian' } : sc)
      } catch (e) { if (alive) setError(e) } finally { if (alive) setSnapLoading(false) }
    }, 300)
    return () => { alive = false; window.clearTimeout(t) }
  }, [project, quantity, asOf, flags, mode, rev])

  useEffect(() => { setScale(null) }, [quantity])
  useEffect(() => {
    if (mode !== 'sosanh') { setCmpA(null); setCmpB(null); setPanel(pp => pp === 'compare' ? null : pp) }
    else { setSel(null); setPanel('compare') }
  }, [mode])

  // Sau khi nhập/duyệt vị trí: tải lại lớp, danh sách chưa định vị và marker (không đóng panel).
  useEffect(() => {
    if (!project || rev === 0) return
    get<{ layers: Layer[] }>(`/api/v1/projects/${project}/map/layers`).then(r => setLayerList(r.layers), setError)
    get<{ items: Unlocated[] }>(`/api/v1/projects/${project}/map/unlocated`).then(r => setUnlocated(r.items), setError)
    void loadFeatures()
  }, [rev]) // eslint-disable-line react-hooks/exhaustive-deps

  const showPreview = useCallback((pts: PreviewPoint[]) => {
    const map = mapRef.current
    const src = map?.getSource('xem-truoc') as GeoJSONSource | undefined
    if (!map || !src) return
    src.setData({ type: 'FeatureCollection', features: pts.map(x => ({ type: 'Feature', geometry: { type: 'Point', coordinates: [x.lon, x.lat] }, properties: { label: x.label } })) } as unknown as SourceData)
    if (pts.length === 1) map.flyTo({ center: [pts[0].lon, pts[0].lat], zoom: Math.max(map.getZoom(), 15) })
    else if (pts.length > 1) {
      const b = new maplibregl.LngLatBounds()
      pts.forEach(x => b.extend([x.lon, x.lat]))
      map.fitBounds(b, { padding: 80, maxZoom: 16 })
    }
  }, [])

  useEffect(() => {
    if (!ready) return
    void loadFeatures().then(r => { if (r) fitAll(r.features) })
  }, [ready, loadFeatures, fitAll])

  // Khi kết quả bị cắt (quá giới hạn), tải lại theo khung nhìn sau mỗi lần di chuyển.
  useEffect(() => {
    const map = mapRef.current
    if (!map || !ready || !fc.truncated) return
    let timer = 0
    const on = () => {
      window.clearTimeout(timer)
      timer = window.setTimeout(() => {
        const b = map.getBounds()
        void loadFeatures([b.getWest(), b.getSouth(), b.getEast(), b.getNorth()].map(v => v.toFixed(6)).join(','))
      }, 350)
    }
    map.on('moveend', on)
    return () => { map.off('moveend', on); window.clearTimeout(timer) }
  }, [ready, fc.truncated, loadFeatures])

  // Nhấp nháy trên bản đồ khi có cảm biến vượt ngưỡng (cùng nhịp với cột thông tin bên phải); giảm chuyển động → quầng tĩnh
  useEffect(() => {
    const map = mapRef.current
    const src = map?.getSource('canh-bao') as GeoJSONSource | undefined
    if (!map || !src) return
    const hot = all
      ? (sum?.alarmProjects ?? []).map(a => ({ a, pr: projects?.find(x => x.projectId === a.projectId) })).filter(x => x.pr?.latitude != null && x.pr?.longitude != null)
        .map(({ a, pr }) => ({ geometry: { type: 'Point', coordinates: [pr!.longitude!, pr!.latitude!] }, level: a.level }))
      : fc.features.filter(f => f.properties.alarmState === 'ACTIVE').map(f => ({ geometry: f.geometry, level: f.properties.alarmLevel ?? 'YELLOW' }))
    src.setData({ type: 'FeatureCollection', features: hot.map(f => ({ type: 'Feature', geometry: f.geometry, properties: { alarmLevel: f.level } })) } as unknown as SourceData)
    if (hot.length === 0) return
    const still = window.matchMedia?.('(prefers-reduced-motion: reduce)').matches
    if (still) { map.setPaintProperty('canh-bao-nhay', 'circle-opacity', 0.5); map.setPaintProperty('canh-bao-vong', 'circle-radius', 22); return }
    let raf = 0; let last = 0
    const tick = (t: number) => {
      raf = requestAnimationFrame(tick)
      if (t - last < 60) return // ~16 khung/giây là đủ, không tốn CPU
      last = t
      const k = (Math.sin(t / 1000 * Math.PI * 2) + 1) / 2 // chu kỳ 1 s – vầng sáng
      const w = (t % 1000) / 1000 // sóng lan tỏa 0 → 1 mỗi giây
      if (!map.getLayer('canh-bao-nhay') || !map.getLayer('canh-bao-vong')) return
      map.setPaintProperty('canh-bao-nhay', 'circle-opacity', 0.2 + 0.55 * k)
      map.setPaintProperty('canh-bao-nhay', 'circle-radius', 18 + 24 * k)
      map.setPaintProperty('canh-bao-vong', 'circle-radius', 12 + 28 * w)
      map.setPaintProperty('canh-bao-vong', 'circle-stroke-opacity', 1 - w)
    }
    raf = requestAnimationFrame(tick)
    return () => cancelAnimationFrame(raf)
  }, [fc, ready, all, sum, projects])

  // ---------------------------------------------------------------- Tất cả dự án
  useEffect(() => {
    if (!all) return
    let off = false
    const load = () => api.overviewSummary().then(r => { if (!off) setSum(r) }, () => { /* giữ số cũ */ })
    void load(); const t = window.setInterval(load, 30000)
    return () => { off = true; window.clearInterval(t) }
  }, [all])
  useEffect(() => {
    const map = mapRef.current
    if (!map || !ready) return
    const vis = (id: string, on: boolean) => { if (map.getLayer(id)) map.setLayoutProperty(id, 'visibility', on ? 'visible' : 'none') }
    for (const id of ['cum', 'diem', 'chon', 'cum-so', 'diem-ma', 'camera-diem', 'camera-nhan', 'vung-du-an-nen', 'vung-du-an-vien']) vis(id, !all)
    for (const id of ['du-an-diem', 'du-an-nhan']) vis(id, all)
    if (!all) { setProjSel(null); return }
    setSel(null); setStack(null); setPanel(pp => pp === 'detail' || pp === 'compare' || pp === 'area' || pp === 'camera' ? null : pp)
    const src = map.getSource('du-an') as GeoJSONSource | undefined
    const pts = (projects ?? []).filter(x => x.latitude != null && x.longitude != null)
    src?.setData({ type: 'FeatureCollection', features: pts.map(x => {
      const a = sum?.alarmProjects.find(y => y.projectId === x.projectId)
      return { type: 'Feature', geometry: { type: 'Point', coordinates: [x.longitude!, x.latitude!] },
        properties: { id: x.projectId, level: a?.level ?? 'OK', label: a ? `${x.code} (${a.active})` : x.code } }
    }) } as unknown as SourceData)
  }, [all, sum, projects, ready])
  const fitProjects = useCallback(() => {
    const map = mapRef.current
    const pts = (projects ?? []).filter(x => x.latitude != null && x.longitude != null)
    if (!map || pts.length === 0) return
    if (pts.length === 1) { map.flyTo({ center: [pts[0].longitude!, pts[0].latitude!], zoom: 12 }); return }
    const b = new maplibregl.LngLatBounds(); pts.forEach(x => b.extend([x.longitude!, x.latitude!]))
    map.fitBounds(b, { padding: 90, maxZoom: 12, duration: 600 })
  }, [projects])
  useEffect(() => { if (all && ready) fitProjects() }, [all, ready, fitProjects])

  // Đổ dữ liệu + lọc vào nguồn bản đồ
  useEffect(() => {
    const src = mapRef.current?.getSource('doi-tuong') as GeoJSONSource | undefined
    if (!src) return
    const shown = fc.features.filter(f => filter === 'all' || f.properties.objectKind === 'STATION' || (filter === 'data') === (f.properties.freshness !== 'NO_DATA'))
    let feats: { type: string; geometry: unknown; properties: Record<string, unknown> }[]
    if (snap && mode !== 'sosanh') {
      // Chế độ giá trị: dùng vị trí HIỆU LỰC TẠI asOf của ảnh chụp (SRS-016); trạm giữ từ lớp vị trí hiện tại.
      const sc = scale ?? { min: 0, max: 1, locked: false }
      const pts = snap.points.map(x => ({ type: 'Feature', geometry: { type: 'Point', coordinates: x.coordinates }, properties: {
        fid: x.pointId, objectKind: 'POINT', code: x.code, freshness: x.freshness,
        vcolor: x.value != null ? colorFor(x.value, sc) : x.valueStatus === 'MULTIPLE_ELEMENTS' ? MULTI_COLOR : NO_VALUE_COLOR,
        vlabel: x.value != null ? `${fmtNum(x.value, x.unit)} ${x.unit}` : x.valueStatus === 'MULTIPLE_ELEMENTS' ? `${x.readings.length} ×` : '—',
      } as Record<string, unknown> }))
      feats = [...pts, ...shown.filter(f => f.properties.objectKind === 'STATION').map(f => ({ type: 'Feature', geometry: f.geometry, properties: { ...f.properties, fid: f.id } as Record<string, unknown> }))]
    } else feats = shown.map(f => ({ type: 'Feature', geometry: f.geometry, properties: { ...f.properties, fid: f.id } as Record<string, unknown> }))
    // Điểm đo trùng vị trí (~1 m): nhãn chung «LK1 · 5 cảm biến» thay vì chỉ hiện mã một điểm (chủ dự án 04/12/2026)
    const groups = new Map<string, typeof feats>()
    for (const f of feats) {
      if (f.properties.objectKind !== 'POINT') continue
      const [x, y] = (f.geometry as { coordinates: [number, number] }).coordinates
      const k = `${x.toFixed(5)},${y.toFixed(5)}`
      groups.set(k, [...(groups.get(k) ?? []), f])
    }
    for (const g of groups.values()) if (g.length > 1) {
      const label = `${stackName(g.map(f => String(f.properties.code)))} · ${g.length} ${d.sensors}`
      for (const f of g) f.properties.stackLabel = label
    }
    src.setData({ type: 'FeatureCollection', features: feats } as unknown as SourceData)
    const md = mapRef.current?.getSource('mat-do') as GeoJSONSource | undefined
    md?.setData({ type: 'FeatureCollection', features: feats.filter(f => f.properties.objectKind === 'POINT') } as unknown as SourceData)
    // Nhãn giá trị hiện từ mức phóng 10 khi đang xem giá trị
    if (mapRef.current?.getLayer('diem-ma')) mapRef.current.setLayerZoomRange('diem-ma', snap && mode !== 'sosanh' ? 10 : 12, 24)
  }, [fc, filter, ready, snap, scale, mode, d])

  useEffect(() => {
    const map = mapRef.current
    if (!map || !ready) return
    map.setLayoutProperty('mat-do', 'visibility', density ? 'visible' : 'none')
  }, [density, ready])

  // GD-6 (2.2): đồng mức của giá trị đang xem (vd. lún) – IDW trên hệ mét cục bộ, marching squares; chỉ khi đã mở khóa nội suy (QĐ-GIS04-03)
  useEffect(() => {
    const src = mapRef.current?.getSource('dong-muc') as GeoJSONSource | undefined
    if (!src) return
    const vals = (snap?.points ?? []).filter(x => x.value != null && Number.isFinite(x.value))
    if (!NOI_SUY_DA_DUYET || !contour || vals.length < 3) { src.setData(EMPTY as unknown as SourceData); return }
    const lat0 = vals.reduce((a, x) => a + x.coordinates[1], 0) / vals.length, lon0 = vals.reduce((a, x) => a + x.coordinates[0], 0) / vals.length
    const kx = 111320 * Math.cos(lat0 * Math.PI / 180), ky = 110540
    const pts = vals.map(x => ({ x: (x.coordinates[0] - lon0) * kx, y: (x.coordinates[1] - lat0) * ky, v: x.value! }))
    const xs = pts.map(q => q.x), ys = pts.map(q => q.y), pad = 0.05 * Math.max(Math.max(...xs) - Math.min(...xs), Math.max(...ys) - Math.min(...ys), 1)
    const g = luoiIdw(pts, [Math.min(...xs) - pad, Math.min(...ys) - pad, Math.max(...xs) + pad, Math.max(...ys) + pad], 60)
    const vs = pts.map(q => q.v)
    const unit = snap?.quantity.unit ?? ''
    const feats = dongMuc(g, mucDongMuc(Math.min(...vs), Math.max(...vs))).flatMap(l => l.segs.map(sg => ({ type: 'Feature', properties: { label: `${l.level} ${unit}` },
      geometry: { type: 'LineString', coordinates: sg.map(([x, y]) => [lon0 + x / kx, lat0 + y / ky]) } })))
    src.setData({ type: 'FeatureCollection', features: feats } as unknown as SourceData)
  }, [snap, contour, ready])

  // Vùng đang vẽ / đã vẽ
  useEffect(() => {
    const src = mapRef.current?.getSource('vung') as GeoJSONSource | undefined
    if (!src) return
    const f: object[] = verts.map(v => ({ type: 'Feature', geometry: { type: 'Point', coordinates: v }, properties: {} }))
    if (verts.length >= 3) f.push({ type: 'Feature', geometry: { type: 'Polygon', coordinates: [[...verts, verts[0]]] }, properties: {} })
    else if (verts.length === 2) f.push({ type: 'Feature', geometry: { type: 'LineString', coordinates: verts }, properties: {} })
    src.setData({ type: 'FeatureCollection', features: f } as unknown as SourceData)
  }, [verts, ready])
  useEffect(() => {
    const map = mapRef.current
    if (!map) return
    if (drawing) { map.doubleClickZoom.disable(); map.getCanvas().classList.add('crosshair') } else { map.doubleClickZoom.enable(); map.getCanvas().classList.remove('crosshair') }
  }, [drawing])

  useEffect(() => {
    const map = mapRef.current
    if (!map || !ready) return
    const ids = mode === 'sosanh' ? [cmpA, cmpB].filter(Boolean) as string[] : sel ? [sel.id] : []
    map.setFilter('chon', ['in', ['get', 'fid'], ['literal', ids]])
  }, [sel, ready, mode, cmpA, cmpB])

  // Bật/tắt nền L01
  useEffect(() => {
    const map = mapRef.current
    if (!map || !ready) return
    for (const l of map.getStyle().layers ?? []) {
      if ('source' in l && l.source === 'nen') map.setLayoutProperty(l.id, 'visibility', show.L01 ? 'visible' : 'none')
    }
  }, [show.L01, ready])

  useEffect(() => {
    const on = () => { window.setTimeout(() => mapRef.current?.resize(), 50) }
    document.addEventListener('fullscreenchange', on)
    return () => document.removeEventListener('fullscreenchange', on)
  }, [])
  useEffect(() => { window.setTimeout(() => mapRef.current?.resize(), 0) }, [panel])
  useEffect(() => { // Esc đóng khung chi tiết giữa bản đồ
    if (panel !== 'detail') return
    const on = (e: KeyboardEvent) => { if (e.key === 'Escape' && !document.querySelector('dialog[open]')) setPanel(null) }
    window.addEventListener('keydown', on)
    return () => window.removeEventListener('keydown', on)
  }, [panel])

  // GD-6 (2.2 – 26): thước đo – bấm các điểm, hiện chiều dài (m); Esc thoát
  useEffect(() => {
    const map = mapRef.current; if (!map || !ruler) return
    const src = () => map.getSource('thuoc') as GeoJSONSource | undefined
    if (!src()) {
      map.addSource('thuoc', { type: 'geojson', data: EMPTY as unknown as SourceData })
      map.addLayer({ id: 'thuoc-duong', type: 'line', source: 'thuoc', paint: { 'line-color': '#1667D9', 'line-width': 2, 'line-dasharray': [2, 1] } })
      map.addLayer({ id: 'thuoc-diem', type: 'circle', source: 'thuoc', paint: { 'circle-radius': 4, 'circle-color': '#1667D9' } })
    }
    src()?.setData({ type: 'FeatureCollection', features: [
      ...(ruler.length > 1 ? [{ type: 'Feature', properties: {}, geometry: { type: 'LineString', coordinates: ruler } }] : []),
      ...ruler.map(c => ({ type: 'Feature', properties: {}, geometry: { type: 'Point', coordinates: c } })),
    ] } as unknown as SourceData as never)
    const click = (e: maplibregl.MapMouseEvent) => setRuler(r => r ? [...r, [e.lngLat.lng, e.lngLat.lat]] : r)
    const key = (e: KeyboardEvent) => { if (e.key === 'Escape') setRuler(null) }
    map.on('click', click); window.addEventListener('keydown', key); map.getCanvas().style.cursor = 'crosshair'
    return () => { map.off('click', click); window.removeEventListener('keydown', key); map.getCanvas().style.cursor = '' }
  }, [ruler])
  useEffect(() => { // tắt thước → xóa nét
    const map = mapRef.current; if (!map || ruler) return
    ;(map.getSource('thuoc') as GeoJSONSource | undefined)?.setData(EMPTY as unknown as SourceData as never)
  }, [ruler])
  // GD-6 (2.2 – 27): nền trắng – ẩn các lớp nền (nguồn «nen»), giữ lớp điểm đo / thiết bị
  useEffect(() => {
    const map = mapRef.current; if (!map || !map.isStyleLoaded()) return
    for (const l of map.getStyle().layers ?? []) if ((l as { source?: string }).source === 'nen') map.setLayoutProperty(l.id, 'visibility', blank ? 'none' : 'visible')
  }, [blank])

  const doSearch = async () => {
    const term = q.trim()
    setCoordErr(null)
    if (!term || !project) { setHits(null); return }
    // GD-6 (2.2 – 22): gõ tọa độ → bay tới; sai định dạng báo ngay dưới ô
    const c = docToaDo(term)
    if (c?.kind === 'ERROR') { setCoordErr(d.badCoord); setHits(null); return }
    if (c?.kind === 'WGS84') { setHits(null); mapRef.current?.flyTo({ center: [c.lon, c.lat], zoom: Math.max(mapRef.current.getZoom(), 16) }); return }
    if (c?.kind === 'PROJ') {
      try { const r = await get<{ lon: number; lat: number }>(`/api/v1/projects/${project}/map/locate?east=${c.east}&north=${c.north}`); setHits(null); mapRef.current?.flyTo({ center: [r.lon, r.lat], zoom: Math.max(mapRef.current.getZoom(), 16) }) }
      catch (e) { setCoordErr(e instanceof Error ? e.message : d.badCoord) }
      return
    }
    try { setHits(await get<SearchHit[]>(`/api/v1/projects/${project}/map/search?q=${encodeURIComponent(term)}`)) } catch (e) { setError(e) }
  }
  const pickHit = (h: SearchHit) => {
    setHits(null)
    if (!h.located || !h.coordinates) { setPanel('unlocated'); setSel(null); return }
    mapRef.current?.flyTo({ center: h.coordinates, zoom: Math.max(mapRef.current.getZoom(), 16) })
    const f = fc.features.find(x => x.id === h.objectId)
    if (f) setSel(f)
  }
  const toggleFull = () => {
    if (document.fullscreenElement) void document.exitFullscreen()
    else void wrapRef.current?.requestFullscreen?.()
  }
  /** Trước khi sang trang Dữ liệu: ghi điểm đang xem (và chi tiết đang mở) vào bước lịch sử của Bản đồ → "← Bản đồ" / Back mở lại đúng chỗ (Sửa lỗi đợt 1, 27/11/2026). */
  const rememberMap = () => { if (project) navReplace(routeOf('ban-do', { p: project, pt: sel?.id ?? null, o: sel && panel === 'detail' ? '1' : null })) }
  const openData = (measurementId: string) => { rememberMap(); openDataPage(project, { measurement: measurementId }) }
  const openPointData = (pointId: string) => { rememberMap(); openDataPage(project, { point: pointId }) }

  const unlocatedList = <>
        <p className="small muted">{lang === 'vi' ? 'Không dựng marker cho các đối tượng này (R02-04). Lý do:' : 'No marker is drawn for these objects (R02-04). Reason:'}</p>
        {unlocated === null ? <p className="muted">…</p> : unlocated.length === 0 ? <p className="muted">{d.none}</p> :
          <ul className="items">{unlocated.map(u => <li key={u.objectId} className={admin || u.objectKind === 'POINT' ? '' : 'static'}
            onClick={() => { if (admin) { setPreselect(u.objectId); setManageTab(u.reason === 'PENDING_APPROVAL' ? 'duyet' : 'tay'); setPanel('manage') } else if (u.objectKind === 'POINT') openPointData(u.objectId) }}>
            <span><span className="mono">{u.code}</span> {u.name} <span className="muted small">· {u.objectKind === 'STATION' ? d.stations : d.points}</span></span>
            <span className="small">{d.reason[u.reason] ?? u.reason}</span>
            {u.detail && u.reason === 'NOT_TRANSFORMABLE' && <span className="small muted">{u.detail}</span>}
          </li>)}</ul>}
        <p className="small muted">{admin ? d.addLoc : d.viewerHint}</p>
  </>
  const onRec = (r: RecItem) => {
    if (r.targetMenu === '02') {
      if (admin && r.objectKind === 'POINT') { setPreselect(r.objectId); setManageTab(r.reasonCode === 'GEOMETRY_PENDING_APPROVAL' ? 'duyet' : 'tay'); setPanel('manage') }
      else if (admin && r.objectKind === 'DEPTH') { setManageTab('sau'); setPanel('manage') }
      else if (admin) setManageTab('chua')
      else setPanel('unlocated')
    }
    else if (r.targetMenu === '07') openData(r.objectId)
    else if (admin) window.location.hash = '/cai-dat' // lắp cảm biến / liên kết kênh / hệ số: Cài đặt › Dự án
  }
  useEffect(() => {
    if (!pending || fcFor !== pending.project || !ready) return
    if (pending.point && fc.features.some(x => x.id === pending.point)) selectPointById(pending.point, pending.detail ?? true)
    else focusArea(pending.project) // cảm biến chưa định vị / bấm dự án → vùng 500 m quanh dự án
    setPending(null)
  }, [fc, fcFor, pending, ready]) // eslint-disable-line react-hooks/exhaustive-deps

  /** Vùng bán kính 500 m quanh vị trí dự án (vẽ vòng tròn); dự án chưa có tọa độ → khung vừa các điểm của dự án. */
  const focusArea = (projectId: string) => {
    const map = mapRef.current
    if (!map) return
    const pr = projects?.find(x => x.projectId === projectId)
    const src = map.getSource('vung-du-an') as maplibregl.GeoJSONSource | undefined
    if (pr?.latitude == null || pr?.longitude == null) { src?.setData(EMPTY as unknown as SourceData); fitAll(fc.features); return }
    const lat = pr.latitude, lon = pr.longitude, r = 500
    const dLat = r / 111320, dLon = r / (111320 * Math.cos(lat * Math.PI / 180))
    const ring: [number, number][] = Array.from({ length: 65 }, (_, i) => { const t = (i % 64) / 64 * 2 * Math.PI; return [lon + dLon * Math.cos(t), lat + dLat * Math.sin(t)] })
    src?.setData({ type: 'FeatureCollection', features: [{ type: 'Feature', properties: {}, geometry: { type: 'Polygon', coordinates: [ring] } }] } as unknown as SourceData)
    map.fitBounds([[lon - dLon, lat - dLat], [lon + dLon, lat + dLat]], { padding: 40, duration: 800 })
  }
  const goSensor = (projectId: string, point: string | null) => {
    setPanel(null); setAll(false)
    if (projectId !== project) { setProject(projectId); setPending({ project: projectId, point }); return }
    if (point && fc.features.some(x => x.id === point)) selectPointById(point); else focusArea(projectId)
  }
  const goProject = (projectId: string) => {
    setAll(false); setProjSel(null)
    if (projectId !== project) { setProject(projectId); setPending({ project: projectId, point: null }) } else focusArea(projectId)
  }
  const goData = (projectId: string, measurementId: string) => { rememberMap(); openDataPage(projectId, { measurement: measurementId }) }
  const selectPointById = (id: string, detail = true) => {
    const f = fc.features.find(x => x.id === id)
    if (!f) return
    mapRef.current?.flyTo({ center: f.geometry.coordinates, zoom: Math.max(mapRef.current.getZoom(), 16) })
    setSel(f); setPanel(detail ? 'detail' : null)
  }
  const snapPoint = (id: string): SnapPoint | undefined => snap?.points.find(x => x.pointId === id)
  /** Các dòng của thẻ ngắn: nhóm trùng vị trí đang mở (nếu điểm chọn thuộc nhóm) hoặc chỉ điểm đang chọn. */
  const cardList = stack && (!sel || stack.some(x => x.id === sel.id)) ? stack : sel ? [sel] : null
  /** Cột Tổng quan luôn hiện cả khi đang xem chi tiết điểm (chi tiết nằm giữa bản đồ). */
  const railShown = (panel === null || panel === 'detail') && !drawing && mode !== 'sosanh'
  const noLatLon = (projects ?? []).filter(x => x.latitude == null || x.longitude == null).length

  if (projects?.length === 0) return <section className="card"><p className="muted">{lang === 'vi' ? 'Chưa có dự án nào được cấp quyền.' : 'No projects granted.'}</p></section>
  const lay = (id: string) => layerList.find(l => l.layerId === id)
  const located = fc.features.length

  return (
    <div className={'map-wrap' + (railShown ? (overview ? ' rail-full' : ' rail-mini') : '') + (panel === 'detail' ? ' detail-open' : '')} ref={wrapRef}>
      <div className="map-canvas" ref={mapEl} aria-label={d.layers} />

      {/* Thanh công cụ gọn (R02-03): dự án, tìm, lớp, lọc, về công trình, toàn màn hình */}
      <div className="map-bar">
        {/* Giai đoạn D (15/12/2026): chuyển sang Đồ họa kiểu CAD – giữ dự án đang chọn */}
        {!all && project && <button type="button" className="small" onClick={() => navPush('ban-do/do-hoa')} title={lang === 'en' ? 'CAD drawing view' : 'Màn hình Đồ họa (bản vẽ)'}>⇄ {lang === 'en' ? 'Drawing' : 'Đồ họa'}</button>}
        {!all && project && <button type="button" className="small" onClick={() => navPush('ban-do/3d')} title={lang === 'en' ? '3D digital twin' : '3D bản sao số'}>⇄ 3D</button>}
        <select className="auto" aria-label={d.project} value={all ? '*' : project} onChange={e => { if (e.target.value === '*') setAll(true); else { setAll(false); setProject(e.target.value) } }}>
          {(projects?.length ?? 0) > 1 && <option value="*">★ {d.allProjects} ({projects!.length}){sum?.projectsAlarm ? ` · ⚠ ${sum.projectsAlarm}` : ''}</option>}
          {projects?.map(x => { const a = sum?.alarmProjects.find(y => y.projectId === x.projectId)
            return <option key={x.projectId} value={x.projectId}>{a ? '⚠ ' : ''}{x.code} – {x.name}</option> })}
        </select>
        {all ? <div className="map-tools">
          <button type="button" onClick={fitProjects}>{d.fit}</button>
          {noLatLon > 0 && <span className="small muted">{noLatLon} {d.noLatLon}</span>}
          <button type="button" onClick={toggleFull} aria-label={d.fullscreen} title={d.fullscreen}>⛶</button>
        </div> : <>
        <form className="map-search" onSubmit={e => { e.preventDefault(); void doSearch() }}>
          <input type="search" placeholder={d.search} value={q} onChange={e => { setQ(e.target.value); setCoordErr(null); if (!e.target.value) setHits(null) }} />
          {coordErr && <div className="err-text small map-coord-err">{coordErr}</div>}
          {hits && <ul className="map-hits" role="listbox" aria-label={d.results}>
            {hits.length === 0 && <li className="muted">{d.none}</li>}
            {hits.map(h => <li key={h.objectId} role="option" aria-selected={false} tabIndex={0} onClick={() => pickHit(h)} onKeyDown={e => { if (e.key === 'Enter') pickHit(h) }}>
              <span className="mono">{h.code}</span> {h.name}
              <span className="muted small"> · {h.objectKind === 'STATION' ? d.stations : d.points}{!h.located && ` · ${d.notLocatedHit}`}</span>
            </li>)}
          </ul>}
        </form>
        <div className="map-tools">
          <button type="button" aria-expanded={pop === 'layers'} onClick={() => setPop(x => x === 'layers' ? null : 'layers')}>{d.layers}</button>
          <button type="button" aria-expanded={pop === 'filter'} className={filter !== 'all' ? 'on' : ''} onClick={() => setPop(x => x === 'filter' ? null : 'filter')}>{d.filter}</button>
          <button type="button" onClick={() => fitAll(fc.features)} disabled={located === 0}>{d.fit}</button>
          <button type="button" aria-expanded={pop === 'analysis'} className={density || valuesBar || panel === 'area' ? 'on' : ''} onClick={() => setPop(x => x === 'analysis' ? null : 'analysis')}>{ad.analysis}</button>
          {admin && <button type="button" className={panel === 'manage' ? 'on' : ''} onClick={() => { setPreselect(null); setPanel(x => x === 'manage' ? null : 'manage') }}>{d.manage}</button>}
          {project && <button type="button" className={panel === 'camera' ? 'on' : ''} onClick={() => { setCamFocus(null); setPanel(x => x === 'camera' ? null : 'camera') }}>{tx('Camera')}</button>}
          <button type="button" className={ruler ? 'on' : ''} onClick={() => setRuler(r => r ? null : [])} title={d.rulerHint}>{d.ruler}</button>
          <button type="button" className={blank ? 'on' : ''} onClick={() => setBlank(b => !b)} title={d.basemapL}>{blank ? d.bmMap : d.bmWhite}</button>
          <button type="button" onClick={toggleFull} aria-label={d.fullscreen} title={d.fullscreen}>⛶</button>
        </div></>}
        {ruler && <div className="map-ruler small">{d.rulerHint}{ruler.length > 1 && <> · <b>{soDo(khoangCachM(ruler), 'm')} m</b></>}</div>}
        {pop === 'layers' && <div className="map-pop" role="dialog" aria-label={d.layers}>
          {layerList.map(l => {
            const togg = l.layerId === 'L01' || l.layerId === 'L06' || l.layerId === 'L07'
            return <label key={l.layerId} className={'check' + (l.available ? '' : ' muted')}>
              <input type="checkbox" disabled={!l.available || !togg}
                checked={togg ? l.available && show[l.layerId as 'L01' | 'L06' | 'L07'] : l.available && l.defaultOn}
                onChange={e => setShow(s => ({ ...s, [l.layerId]: e.target.checked }))} />
              <span><b>{l.layerId}</b> {l.name}{l.extra && ` · ${l.extra.located}/${l.extra.total}`}
                {l.note && <span className="small muted block">{l.available ? l.note : `${d.unavailable}: ${l.note}`}</span>}</span>
            </label>
          })}
        </div>}
        {pop === 'analysis' && <div className="map-pop" role="dialog" aria-label={ad.analysis}>
          <button type="button" className="menu-item" onClick={() => { setPop(null); setSel(null); setVerts([]); setDrawing(true); setPanel('area') }}>{ad.area}</button>
          <label className="check"><input type="checkbox" checked={valuesBar} onChange={e => { setValuesBar(e.target.checked); if (!e.target.checked) { setQuantity(''); setMode('diem'); setAsOf(null) } }} />{tx('Giá trị theo thời gian')}</label>
          <label className="check"><input type="checkbox" checked={density} onChange={e => setDensity(e.target.checked)} />{ad.density}</label>
          <label className={'check' + (NOI_SUY_DA_DUYET ? '' : ' muted')} title={NOI_SUY_DA_DUYET ? undefined : ad.interp}>
            <input type="checkbox" checked={contour} disabled={!NOI_SUY_DA_DUYET || !snap} onChange={e => setContour(e.target.checked)} />{ad.contour}{!NOI_SUY_DA_DUYET && <span className="small"> 🔒</span>}</label>
          {!NOI_SUY_DA_DUYET && <div className="muted small">{ad.interp}</div>}
        </div>}
        {pop === 'filter' && <div className="map-pop" role="dialog" aria-label={d.filter}>
          {(['all', 'data', 'nodata'] as const).map(k => <label key={k} className="check">
            <input type="radio" name="loc" checked={filter === k} onChange={() => setFilter(k)} />{k === 'all' ? d.all : k === 'data' ? d.withData : d.noData}</label>)}
          <p className="small muted">{d.legend}</p>
        </div>}
      </div>

      <div className="map-notes">
        <ErrorBox error={error} />
        {basemap && !basemap.available && <div className="alert warn small">{d.noBasemap}</div>}
        {fc.truncated && <div className="alert warn small">{d.truncated}</div>}
        {!admin && (unlocated?.length ?? 0) > 0 && panel !== 'unlocated' && <button type="button" className="map-note-link small" onClick={() => setPanel('unlocated')}>
          {tx('{a} điểm chưa có vị trí', { a: unlocated!.length })}</button>}
        {ready && lay('L06') && located === 0 && (unlocated?.length ?? 0) > 0 && <div className="alert small">{d.noLocated}</div>}
      </div>

      {p && (valuesBar || mode === 'sosanh') && <AnalysisBar mode={mode} setMode={setMode} quantities={quantities} quantity={quantity} setQuantity={setQuantity} asOf={asOf} setAsOf={setAsOf} tz={p.timezone}
        scale={scale} setLocked={b => setScale(sc => sc ? { ...sc, locked: b } : sc)} flags={flags} setFlags={setFlags} loading={snapLoading} />}
      {snap && scale && mode !== 'sosanh' && <ValueLegend snap={snap} scale={scale} />}
      {density && <div className="map-density-note small">{ad.density}</div>}

      <div className="map-legend small" aria-hidden="true">
        <span><i className="dot pt" />{d.points}</span><span><i className="dot nd" />{d.noData}</span>{show.L07 && <span><i className="dot st" />{d.stations}</span>}
      </div>

      {/* Thẻ ngắn (R02-01) – MỘT kiểu thống nhất cho điểm đơn và nhóm trùng vị trí (chủ dự án 04/12/2026); chi tiết chỉ mở khi bấm */}
      {all && projSel && sum && <ProjectCard pr={projects?.find(x => x.projectId === projSel)} sum={sum} d={d} onClose={() => setProjSel(null)}
        onOpen={id => goProject(id)} onData={id => { rememberMap(); openDataPage(id, {}) }} onSensorData={(pid, mid) => goData(pid, mid)} />}
      {!all && cardList && panel !== 'detail' && mode !== 'sosanh' && !drawing && p && project && (cardList[0].properties.objectKind === 'STATION'
        ? <ShortCard f={cardList[0]} d={d} tz={p.timezone} onClose={() => { setSel(null); setStack(null) }} onDetail={() => setPanel('detail')} onOpenData={openPointData} admin={admin} />
        : <PointCard list={cardList} sel={sel} projectId={project} d={d} tz={p.timezone} admin={admin} onPick={f => setSel(f)}
            onDetail={() => setPanel('detail')} onOpenData={openPointData} onClose={() => { setSel(null); setStack(null) }} />)}

      {railShown && <OverviewRail collapsed={!overview} onToggle={() => setOverview(v => !v)}
        onProject={goProject} onSensor={goSensor} onData={goData} />}

      {/* Chi tiết điểm: khung nổi GIỮA bản đồ, không che cột trái/phải (Sửa lỗi đợt 1, 27/11/2026); Esc hoặc × để đóng */}
      {panel === 'detail' && sel && p && <aside className="map-panel mid" role="dialog" aria-label={d.details}>
        {sel.properties.objectKind === 'POINT'
          ? <PointPanel key={sel.id} f={sel} project={p} d={d} admin={me.role === 'AITOGY_ADMIN'} onClose={() => setPanel(null)} onOpenPoint={openPointData} onOpenData={openData}
              snapPoint={snapPoint(sel.id)} onPick={selectPointById}
              onCompare={() => { const id = sel.id; setMode('sosanh'); window.setTimeout(() => { setCmpA(id); setCmpB(null); setPanel('compare') }, 0) }} />
          : <StationPanel f={sel} d={d} tz={p.timezone} onClose={() => setPanel(null)} />}
      </aside>}

      {panel === 'compare' && project && p && <aside className="map-panel" aria-label={ad.compare}>
        <ComparePanel projectId={project} a={cmpA} b={cmpB} quantity={quantity} asOf={asOf} tz={p.timezone}
          onReset={() => { setCmpA(null); setCmpB(null) }} onClose={() => { setMode('diem'); setPanel(null) }} />
      </aside>}
      {panel === 'area' && project && <aside className="map-panel" aria-label={ad.area}>
        <AreaPanel projectId={project} drawing={drawing} vertices={verts} quantity={quantity} asOf={asOf}
          onDone={() => setDrawing(false)} onRedraw={() => { setVerts([]); setDrawing(true) }} onClose={() => { setDrawing(false); setVerts([]); setPanel(null) }} />
      </aside>}

      {panel === 'unlocated' && !admin && <aside className="map-panel" aria-label={d.unlocated}>
        <header className="panel-head"><h3>{d.unlocated}</h3><button type="button" className="icon" aria-label={d.close} onClick={() => setPanel(null)}>×</button></header>
        {unlocatedList}
      </aside>}

      {panel === 'camera' && project && <CameraPanel projectId={project} admin={admin} focus={camFocus} onClose={() => { setPanel(null); setCamFocus(null) }} onChanged={setCams} />}

      {panel === 'manage' && admin && project && <aside className="map-panel wide" aria-label={d.manage}>
        <LocationManager me={me} projectId={project} tab={manageTab} setTab={setManageTab} preselect={preselect}
          unlocatedCount={unlocated?.length ?? 0} unlocated={unlocatedList} recs={<RecsPanel projectId={project} rev={rev} onAction={onRec} onClose={() => setPanel(null)} embedded />}
          onPreview={showPreview} onChanged={() => setRev(r => r + 1)} onClose={() => { setPanel(null); showPreview([]) }} />
      </aside>}
    </div>
  )
}

function Axes({ d, alarm, quality, connectivity, freshness, ageSeconds }: { d: Dict; alarm: string; quality: string; connectivity: string; freshness: string; ageSeconds: number | null }) {
  const age = ageText(ageSeconds, d)
  return (
    <div className="axes">
      <span className="axis"><b>{d.alarm}</b>{d.state[alarm] ?? alarm}</span>
      <span className="axis"><b>{d.quality}</b>{d.state[quality] ?? quality}</span>
      <span className="axis"><b>{d.connectivity}</b>{d.state[connectivity] ?? connectivity}</span>
      <span className="axis"><b>{d.freshness}</b>{freshness === 'NO_DATA' ? d.state.NO_DATA : `${age ?? '—'} · ${d.state[freshness] ?? freshness}`}</span>
    </div>
  )
}

/** Thẻ dự án ở chế độ «Tất cả dự án» – cùng kiểu với thẻ điểm đo: tiêu đề, trạng thái, bảng cảm biến đang vượt ngưỡng, nút mở dự án / dữ liệu. */
function ProjectCard({ pr, sum, d, onClose, onOpen, onData, onSensorData }: { pr: Project | undefined; sum: OverviewSummary; d: Dict; onClose: () => void
  onOpen: (projectId: string) => void; onData: (projectId: string) => void; onSensorData: (projectId: string, measurementId: string) => void }) {
  if (!pr) return null
  const a = sum.alarmProjects.find(x => x.projectId === pr.projectId)
  const sensors = sum.alarmSensors.filter(x => x.projectId === pr.projectId)
  return (
    <div className="map-card card stack-card" role="dialog" aria-label={pr.code}>
      <header className="panel-head"><h3><span className="mono">{pr.code}</span> {pr.name}</h3><button type="button" className="icon" aria-label={d.close} onClick={onClose}>×</button></header>
      {a ? <div className={'alert ' + (a.level === 'RED' ? 'err' : 'warn')}>⚠ <b>{a.active}</b> {d.projAlarm} · {a.levelLabel}</div>
        : <div className="small muted">{d.projOk}</div>}
      {sensors.length > 0 && <table className="grid stack-list"><thead><tr><th>{d.code}</th><th className="num">{d.value}</th><th>{d.level}</th></tr></thead>
        <tbody>{sensors.map(x => <tr key={x.measurementId} className="pick alarm" onClick={() => onSensorData(x.projectId, x.measurementId)} tabIndex={0}
          onKeyDown={e => { if (e.key === 'Enter') onSensorData(x.projectId, x.measurementId) }}>
          <td className="mono"><b>{x.pointCode ?? x.code}</b></td><td className="num">{x.value == null ? '—' : `${fmtNum(x.value, x.unit)} ${x.unit}`}</td><td>{x.levelLabel}</td></tr>)}</tbody></table>}
      <div className="actions left stack-detail">
        <button type="button" className="primary" onClick={() => onOpen(pr.projectId)}>{d.openProject}</button>
        <button type="button" onClick={() => onData(pr.projectId)}>{d.openData}</button>
      </div>
    </div>
  )
}

/** Thẻ ngắn của TRẠM / DAQ (điểm đo dùng PointCard). */
function ShortCard({ f, d, tz, onClose, onDetail, onOpenData, admin: _admin }: { f: Feature; d: Dict; tz: string; onClose: () => void; onDetail: () => void; onOpenData: (pointId: string) => void
  admin: boolean }) {
  const x = f.properties
  return (
    <div className="map-card card" role="dialog" aria-label={x.code}>
      <header className="panel-head"><h3><span className="mono">{x.code}</span> {x.name}</h3><button type="button" className="icon" aria-label={d.close} onClick={onClose}>×</button></header>
      <div className="small muted">{x.objectKind === 'STATION' ? d.stations : `${x.sensorCount} ${d.sensors}`} · {x.geometryStatus === 'AS_BUILT' ? d.asBuilt : d.design} · {x.sourceCrs}</div>
      {x.objectKind === 'POINT' && <>
        <div className="small">{d.lastMeasured}: <b>{fmt(x.measuredAt, tz)}</b>{x.receivedAt && <span className="muted"> · {d.received} {fmt(x.receivedAt, tz)}</span>}</div>
        {x.alarmState === 'ACTIVE' && <div className={'alert ' + (x.alarmLevel === 'RED' ? 'err' : 'warn')}>⚠ {d.state.ACTIVE}: <b>{x.alarmLabel ?? x.alarmLevel}</b><> · <a href="#/canh-bao">{d.alarm}</a></></div>}
        <Axes d={d} alarm={x.alarmState ?? 'NOT_CONFIGURED'} quality={x.dataQuality ?? 'NOT_EVALUATED'} connectivity={x.connectivity ?? 'UNKNOWN'} freshness={x.freshness} ageSeconds={x.ageSeconds} />
      </>}
      <div className="actions left">
        <button type="button" className="primary" onClick={onDetail}>{d.details}</button>
        {x.pointId && <button type="button" onClick={() => onOpenData(x.pointId!)}>{d.openData}</button>}
      </div>
    </div>
  )
}

/** Tên chung của nhóm điểm trùng vị trí: phần mã trước «-» nếu mọi mã giống nhau (LK1-PZ08, LK1-LS30 → LK1), không thì mã đầu tiên. */
function stackName(codes: string[]) {
  const heads = new Set(codes.map(c => c.split('-')[0]))
  return heads.size === 1 && codes.every(c => c.includes('-')) ? [...heads][0] : codes[0]
}
/** Xếp từ trên xuống: cao độ lớn trước (đầu đo nông trước), chưa có cao độ để cuối, rồi theo mã. */
function sortStack(list: Feature[]) {
  return [...list].sort((a, b) => (b.properties.elevation ?? -1e9) - (a.properties.elevation ?? -1e9) || a.properties.code.localeCompare(b.properties.code))
}
function kindOf(pointType: string | undefined, d: Dict) {
  const t = (pointType ?? '').toUpperCase()
  const k = t.includes('PIEZO') ? 'PIEZO' : t.includes('EXTENSO') || t.includes('MPBX') ? 'EXT' : t.includes('TEMPERATURE') ? 'TEMP' : t.includes('SETTLEMENT') ? 'SETTLE'
    : t.includes('CRACK') || t.includes('JOINT') ? 'CRACK' : t.includes('STRAIN') || t.includes('REBAR') || t.includes('STRESS') ? 'STRAIN' : t.includes('IPI') || t.includes('INCLINO') ? 'INCL'
    : t.includes('TILT') ? 'TILT' : t.includes('WEIR') || t.includes('FLUME') ? 'WEIR' : t.includes('WATER_LEVEL') ? 'LEVEL' : t.includes('EARTH') ? 'EP' : t.includes('LOAD') ? 'LOAD'
    : t.includes('FLOW') ? 'FLOW' : t.includes('PRESSURE') ? 'PRESS' : ''
  return k ? d.kind[k] : pointType ?? '…'
}

/**
 * Thẻ ngắn THỐNG NHẤT cho điểm đo (chủ dự án 04/12/2026 – điểm đơn và lỗ khoan cùng một kiểu): bảng cảm biến (mã, loại, cao độ, giá trị gần nhất; nhóm trùng vị trí
 * xếp nông → sâu), dòng đang chọn tô sáng; bên dưới trong CÙNG thẻ: số đo gần nhất, cảnh báo, 4 trục trạng thái, «Xem chi tiết» / «Xem dữ liệu» của cảm biến đang chọn.
 */
function PointCard({ list, sel, projectId, d, tz, admin: _admin, onPick, onDetail, onOpenData, onClose }: { list: Feature[]; sel: Feature | null; projectId: string; d: Dict; tz: string
  admin: boolean; onPick: (f: Feature) => void; onDetail: () => void; onOpenData: (pointId: string) => void; onClose: () => void }) {
  const [info, setInfo] = useState<Record<string, PointMap>>({})
  useEffect(() => {
    let off = false
    void Promise.all(list.map(f => f.properties.pointId
      ? get<PointMap>(`/api/v1/projects/${projectId}/map/points/${f.properties.pointId}`).then(r => [f.id, r] as const).catch(() => null) : Promise.resolve(null)))
      .then(rs => { if (!off) setInfo(Object.fromEntries(rs.filter((x): x is readonly [string, PointMap] => !!x))) })
    return () => { off = true }
  }, [list, projectId])
  const value = (f: Feature) => {
    const m = info[f.id]?.measurements
    if (!m) return '…'
    const main = m.find(x => x.code === f.properties.code && x.value != null) ?? m.find(x => x.value != null && !/-(F|T)$/.test(x.code))
    return main?.value != null ? `${fmtNum(main.value, main.valueUnit ?? main.unit)} ${main.valueUnit ?? main.unit}` : '—'
  }
  const elev = (v: number | null) => v == null ? '—' : `${v.toLocaleString(isVi(d) ? 'vi-VN' : 'en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 })} m`
  const many = list.length > 1
  const x = sel?.properties
  const head = list[0].properties
  return (
    <div className="map-card card stack-card" role="dialog" aria-label={many ? `${list.length} ${d.stackTitle}` : head.code}>
      <header className="panel-head"><h3>{many ? <>{stackName(list.map(f => f.properties.code))} · {list.length} {d.stackTitle}</> : <><span className="mono">{head.code}</span> {head.name !== head.code && head.name}</>}</h3>
        <button type="button" className="icon" aria-label={d.close} onClick={onClose}>×</button></header>
      <div className="small muted">{(x ?? head).geometryStatus === 'AS_BUILT' ? d.asBuilt : d.design} · {(x ?? head).sourceCrs}{many && <> · {d.stackHint}</>}</div>
      <table className="grid stack-list"><thead><tr><th>{d.code}</th><th>{d.type}</th><th className="num">{d.elevation}</th><th className="num">{d.value}</th></tr></thead>
        <tbody>{list.map(f => {
          const y = f.properties; const al = y.alarmState === 'ACTIVE'
          return <tr key={f.id} className={'pick' + (al ? ' alarm' : '') + (sel?.id === f.id ? ' on' : '')} aria-selected={sel?.id === f.id}
            onClick={() => onPick(f)} tabIndex={0} onKeyDown={e => { if (e.key === 'Enter') onPick(f) }}>
            <td className="mono"><b>{y.code}</b>{al && <span className={'chip ' + (y.alarmLevel === 'RED' ? 'err' : 'warn')}> ⚠</span>}</td>
            <td>{kindOf(info[f.id]?.point.pointType, d)}</td>
            <td className="num">{elev(y.elevation)}</td>
            <td className="num">{y.freshness === 'NO_DATA' ? d.state.NO_DATA : value(f)}</td>
          </tr>
        })}</tbody></table>
      {x ? <div className="stack-detail">
        {many && <div className="small"><b className="mono">{x.code}</b></div>}
        <div className="small">{d.lastMeasured}: <b>{fmt(x.measuredAt, tz)}</b>{x.receivedAt && <span className="muted"> · {d.received} {fmt(x.receivedAt, tz)}</span>}</div>
        {x.alarmState === 'ACTIVE' && <div className={'alert ' + (x.alarmLevel === 'RED' ? 'err' : 'warn')}>⚠ {d.state.ACTIVE}: <b>{x.alarmLabel ?? x.alarmLevel}</b><> · <a href="#/canh-bao">{d.alarm}</a></></div>}
        <Axes d={d} alarm={x.alarmState ?? 'NOT_CONFIGURED'} quality={x.dataQuality ?? 'NOT_EVALUATED'} connectivity={x.connectivity ?? 'UNKNOWN'} freshness={x.freshness} ageSeconds={x.ageSeconds} />
        <div className="actions left">
          <button type="button" className="primary" onClick={onDetail}>{d.details}</button>
          {x.pointId && <button type="button" onClick={() => onOpenData(x.pointId!)}>{d.openData}</button>}
        </div>
      </div> : <p className="small muted stack-detail">{d.pickHint}</p>}
    </div>
  )
}

function GeometryBlock({ g, d, tz }: { g: GeometryV; d: Dict; tz: string }) {
  return (
    <dl>
      <dt>{d.location}</dt><dd>{g.geometryStatus === 'AS_BUILT' ? d.asBuilt : d.design}{g.sourceDate && ` · ${fmt(g.sourceDate, tz).slice(0, 10)}`}</dd>
      <dt>{d.sourceCrs}</dt><dd>{g.sourceCrs}{g.horizontalDatum && ` · ${g.horizontalDatum}`}</dd>
      <dt>{d.sourceXY}</dt><dd className="mono">{g.sourceEast}, {g.sourceNorth}</dd>
      {g.lon != null && <><dt>{d.wgs}</dt><dd className="mono">{g.lon.toFixed(7)}, {g.lat?.toFixed(7)}</dd></>}
      <dt>{d.elevation}</dt><dd>{g.elevation == null ? '—' : `${g.elevation} m · ${g.elevationType === 'ELLIPSOIDAL' ? 'ellipsoid' : g.verticalDatum ?? ''}`}</dd>
      <dt>{d.accuracy}</dt><dd>{g.accuracyM == null ? '—' : `± ${g.accuracyM} m`}</dd>
      <dt>{d.method}</dt><dd>{g.surveyMethod}</dd>
      <dt>{d.evidence}</dt><dd>{g.evidenceId}</dd>
      <dt>{d.revision}</dt><dd>{g.revision} · {g.status}{g.approvedAt && ` · ${d.approvedAt} ${fmt(g.approvedAt, tz)}`}</dd>
      {g.transformNote && <><dt>PROJ</dt><dd className="small muted">{g.transformNote}</dd></>}
    </dl>
  )
}

function PointPanel({ f, project, d, admin, onClose, onOpenPoint, onOpenData, snapPoint, onPick, onCompare }: { f: Feature; project: Project; d: Dict; admin: boolean; onClose: () => void; onOpenPoint: (id: string) => void; onOpenData: (id: string) => void
  snapPoint?: SnapPoint; onPick: (id: string) => void; onCompare: () => void }) {
  const [tab, setTab] = useState<'tq' | 'sd'>('tq')
  const [data, setData] = useState<PointMap | null>(null)
  const [depth, setDepth] = useState<DepthView | null>(null)
  const [error, setError] = useState<unknown>(null)
  const tz = project.timezone
  const pid = f.properties.pointId!
  useEffect(() => {
    get<PointMap>(`/api/v1/projects/${project.projectId}/map/points/${pid}`).then(setData, setError)
    get<DepthView>(`/api/v1/projects/${project.projectId}/map/points/${pid}/depth`).then(setDepth, setError)
  }, [project.projectId, pid])
  useLive(project.projectId, () => { get<PointMap>(`/api/v1/projects/${project.projectId}/map/points/${pid}`).then(setData, () => { /* giữ số cũ */ }) })
  const s = data?.status
  return (
    <>
      <header className="panel-head"><h3><span className="mono">{f.properties.code}</span> {f.properties.name}</h3>
        <button type="button" className="icon" aria-label={d.close} onClick={onClose}>×</button></header>
      <div className="tabs">
        <button type="button" className={tab === 'tq' ? 'on' : ''} onClick={() => setTab('tq')}>{d.overview}</button>
        <button type="button" className={tab === 'sd' ? 'on' : ''} onClick={() => setTab('sd')}>{d.depth}{depth && depth.items.length > 0 ? ` (${depth.items.length})` : ''}</button>
      </div>
      <ErrorBox error={error} />
      {!data ? <p className="muted">…</p> : tab === 'tq' ? <>
        <p className="small muted">{data.point.pointType}{data.point.structureElement && ` · ${data.point.structureElement}`} · {data.sensors.length} {d.sensors}</p>
        {s && <Axes d={d} alarm={s.alarm.state} quality={s.quality.state} connectivity={s.connectivity.state} freshness={s.freshness.state} ageSeconds={s.freshness.ageSeconds ?? null} />}
        {snapPoint && <SnapshotReadings point={snapPoint} tz={tz} />}
        <h4>{d.measurements}</h4>
        {data.measurements.length === 0 ? <p className="muted small">{d.none}</p> :
          <table className="grid"><thead><tr><th>{isVi(d) ? 'Mã' : 'Code'}</th><th className="num">{d.latestValue}</th><th>{d.lastMeasured}</th></tr></thead><tbody>
            {data.measurements.map(m => <tr key={m.measurementId} className="link" title={d.openData} onClick={() => onOpenData(m.measurementId)}>
              <td><span className="mono">{m.code}</span><div className="small muted">{m.quantity} · {m.unit}</div></td>
              <td className="num">{m.value != null ? <><b>{soDo(m.value, m.valueUnit ?? m.unit)}</b> <span className="small muted">{m.valueUnit ?? m.unit}</span></> : <span className="muted">—</span>}
                {m.valueQuality && m.valueQuality !== 'VALID' && <div className="small muted">{d.state[m.valueQuality] ?? m.valueQuality}</div>}</td>
              <td className="small">{m.measuredAt ? fmt(m.measuredAt, tz) : <span className="muted">{d.noMeasure}</span>}
                {m.receivedAt && <div className="muted">{d.received} {fmt(m.receivedAt, tz)}</div>}</td>
            </tr>)}
          </tbody></table>}
        <h4>{d.location}</h4>
        {data.geometry ? <GeometryBlock g={data.geometry} d={d} tz={tz} /> : <p className="muted small">{d.reason[data.unlocatedReason ?? ''] ?? data.unlocatedReason}</p>}
        {admin && data.geometryHistory.length > 1 && <details><summary className="small">{d.history} ({data.geometryHistory.length})</summary>
          <ul className="plain small">{data.geometryHistory.map(g => <li key={g.geometryId}>r{g.revision} · {g.status} · {g.geometryStatus} · {fmt(g.effectiveFrom, tz).slice(0, 10)}{g.effectiveTo && ` → ${fmt(g.effectiveTo, tz).slice(0, 10)}`}</li>)}</ul>
        </details>}
        <NearbyBlock projectId={project.projectId} pointId={pid} onPick={onPick} />
        <PointCameras projectId={project.projectId} pointId={pid} admin={admin} />
        <div className="actions left"><button type="button" className="primary" onClick={() => onOpenPoint(pid)}>{d.openData}</button>
          <button type="button" onClick={onCompare}>{isVi(d) ? 'So sánh' : 'Compare'}</button></div>
      </> : <DepthPanel depth={depth} d={d} />}
    </>
  )
}
const isVi = (d: Dict) => d === L.vi

function StationPanel({ f, d, tz, onClose }: { f: Feature; d: Dict; tz: string; onClose: () => void }) {
  const x = f.properties
  return (
    <>
      <header className="panel-head"><h3><span className="mono">{x.code}</span> {x.name}</h3><button type="button" className="icon" aria-label={d.close} onClick={onClose}>×</button></header>
      <p className="small muted">{d.stations} · {isVi(d) ? 'mạng logic, không phải tuyến cáp thực' : 'logical network, not actual cable route'}</p>
      <dl>
        <dt>{d.location}</dt><dd>{x.geometryStatus === 'AS_BUILT' ? d.asBuilt : d.design}</dd>
        <dt>{d.sourceCrs}</dt><dd>{x.sourceCrs}{x.horizontalDatum && ` · ${x.horizontalDatum}`}</dd>
        <dt>{d.wgs}</dt><dd className="mono">{f.geometry.coordinates[0].toFixed(7)}, {f.geometry.coordinates[1].toFixed(7)}</dd>
        <dt>{d.accuracy}</dt><dd>{x.accuracyM == null ? '—' : `± ${x.accuracyM} m`}</dd>
        <dt>{d.method}</dt><dd>{x.surveyMethod}</dd>
        <dt>{d.evidence}</dt><dd>{x.evidenceId}</dd>
        <dt>{d.revision}</dt><dd>{x.geometryRevision}</dd>
        <dt>{d.received}</dt><dd>{fmt(x.receivedAt, tz)}</dd>
      </dl>
    </>
  )
}

/** Depth View (R02-07): theo cao độ chỉ khi mọi đầu đo có cao độ + mốc đã duyệt; nếu không thì theo MD, có ghi chú. */
function DepthPanel({ depth, d }: { depth: DepthView | null; d: Dict }) {
  if (!depth) return <p className="muted">…</p>
  if (depth.items.length === 0) return <>
    <p className="muted">{d.noDepth}</p>
    {depth.sensorsWithoutDepth.length > 0 && <p className="small muted">{depth.sensorsWithoutDepth.length} {d.withoutDepth}</p>}
  </>
  const byElev = depth.elevationVerified
  const vals = depth.items.map(i => byElev ? i.tipElevationM! : i.measuredDepthM)
  const lo = Math.min(...vals), hi = Math.max(...vals)
  const span = Math.max(hi - lo, 1)
  const H = Math.max(180, depth.items.length * 34 + 40), top = 20, bottom = H - 20
  // MD: 0 ở trên, sâu dần xuống. Cao độ: cao ở trên.
  const y = (v: number) => byElev ? top + (hi - v) / span * (bottom - top) : top + (v - Math.min(0, lo)) / (hi - Math.min(0, lo) || 1) * (bottom - top)
  const inclined = depth.items.some(i => i.inclined)
  return (
    <>
      <p className="small">{byElev ? `${d.depthElev} (${depth.items[0].verticalDatum})` : d.depthMd}</p>
      {inclined && <p className="small alert warn">{d.depthInclined}</p>}
      <svg className="depth-svg" viewBox={`0 0 320 ${H}`} role="img" aria-label={d.depth}>
        <line x1={60} y1={top - 8} x2={60} y2={bottom + 8} stroke="currentColor" strokeOpacity={0.35} strokeWidth={8} strokeLinecap="round" />
        {depth.items.map(i => {
          const v = byElev ? i.tipElevationM! : i.measuredDepthM
          const yy = y(v)
          return <g key={i.depthId}>
            <circle cx={60} cy={yy} r={7} fill={COLORS.point} stroke="#ffffff" strokeWidth={1.5} />
            <text x={78} y={yy - 2} fontSize={12} fill="currentColor">{i.elementCode ?? i.serialNo}</text>
            <text x={78} y={yy + 12} fontSize={12} fill="currentColor" fillOpacity={0.65}>
              {byElev ? `${i.tipElevationM} m · MD ${i.measuredDepthM} m` : `MD ${i.measuredDepthM} m`} · {i.modelCode}</text>
          </g>
        })}
      </svg>
      <table className="grid small"><thead><tr><th>{isVi(d) ? 'Đầu đo' : 'Tip'}</th><th>MD (m)</th><th>{d.elevation}</th><th>{d.evidence}</th></tr></thead><tbody>
        {depth.items.map(i => <tr key={i.depthId}><td className="mono">{i.elementCode ?? i.serialNo}</td><td>{i.measuredDepthM}</td>
          <td>{i.tipElevationM == null ? '—' : `${i.tipElevationM} (${i.verticalDatum ?? '?'})`}</td><td>{i.sourceDoc}</td></tr>)}
      </tbody></table>
      {depth.sensorsWithoutDepth.length > 0 && <p className="small muted">{depth.sensorsWithoutDepth.length} {d.withoutDepth}</p>}
    </>
  )
}
