import { boYeuCau } from '../moinhat'
import { soDo } from '../so'
import { docToaDo, khoangCachM } from '../toado'
import { NHAN_DIEM_LAYOUT } from '../bando-nhan'
import { banVeGeoJson, type BanVeWgs } from './banvebando'
import { useCallback, useContext, useEffect, useMemo, useRef, useState } from 'react'
import * as maplibregl from 'maplibre-gl'
import type { GeoJSONSource, LayerSpecification, Map as MlMap, MapLayerMouseEvent, StyleSpecification } from 'maplibre-gl'
import 'maplibre-gl/dist/maplibre-gl.css'
import { Protocol } from 'pmtiles'
import { layers as basemapLayers, namedFlavor } from '@protomaps/basemaps'
// Worker MapLibre đóng gói thành tệp cùng tên miền → không cần nới CSP cho blob: (G0-GIS-X04).
import workerUrl from 'maplibre-gl/dist/maplibre-gl-worker.mjs?worker&url'
import { api, ApiError, http, type Lang, type Me, type Project } from '../api'
import { useSharedProject, readNav, clearNav, navReplace, navPush, routeOf, openDataPage, saveProject } from '../nav'
import { LangContext } from '../i18n'
import { ErrorBox } from '../ui'
import { Icon } from '../icons'
import { LocationManager, type ManageTab, type PreviewPoint } from './MapAdmin'
import { CameraPanel, PointCameras } from './camera/CameraPanel'
import { camApi, type Cam } from '../camera'
import { AnalysisBar, AreaPanel, colorFor, ComparePanel, fmtNum, MULTI_COLOR, NearbyBlock, NO_VALUE_COLOR, RecsPanel, SnapshotReadings, useAD, ValueLegend,
  type Mode, type QuantityInfo, type RecItem, type Scale, type Snapshot, type SnapPoint } from './MapAnalysis'
import { DARK, LIGHT, pal } from '../palette'
import { useLive } from '../live'
import { dongMuc, luoiIdw, mucDongMuc } from '../dongmuc'
import { cotNuoc, daiLuongLun, duMocLun, duongNho, gioPhut, mucDiem, ngayGio, phutTruoc, thangNguong, thuocTyLe, type MucDiem, type Vach } from '../bando'

/** QĐ-GIS04-03: nội suy không gian (đồng mức) KHÓA cho tới khi kỹ sư duyệt điều kiện kỹ thuật (mật độ mốc, phương pháp, phạm vi). Duyệt xong → đổi thành true. */
const NOI_SUY_DA_DUYET: boolean = false

/**
 * Menu 02 – Bản đồ (GIS-R02 R02-01…08, UID-R01 §5.02, GIS-R03 L01/L06/L07/L09; hồ sơ giao diện v3 2.2 – trang 21–23).
 * Chỉ đối tượng có vị trí ĐÃ DUYỆT, hiệu lực hiện tại, chuyển được sang WGS84 mới thành điểm (R02-04); mọi trường hợp khác ở danh sách "Chưa định vị" kèm lý do.
 * GD-v3 2.2: màu điểm theo MỨC (Đỏ / Cam / Vàng / Không vượt ngưỡng / Mất dữ liệu; chưa cấu hình ngưỡng → không tô xanh giả); cột phải dành cho điểm đang chọn;
 * hàng nút lớp đầu trang; cột nút biểu tượng góc trên phải bản đồ; nhãn mã điểm luôn hiện; nhãn hồ theo số đo mực nước hồ.
 */

maplibregl.setWorkerUrl(workerUrl)
let protocolAdded = false
export function ensureProtocol() {
  if (protocolAdded) return
  maplibregl.addProtocol('pmtiles', new Protocol().tile)
  protocolAdded = true
}


// ------------------------------------------------------------------ kiểu dữ liệu API GIS-W1/W2
export interface Basemap { available: boolean; tilesUrl: string | null; glyphsUrl: string | null; spriteUrl: string | null; attribution: string; note: string | null; sizeBytes: number | null; updatedAt: string | null
  /** GD-v3 2.2: ảnh vệ tinh tự lưu (PMTiles raster) – chỉ khi máy chủ có tệp được phép dùng */ satelliteUrl?: string | null; satelliteAttribution?: string | null }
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
/** GD-v3 2.2 – ngăn chi tiết điểm (GET /map/points/{id}/card). */
interface PointCardData {
  point: { pointId: string; code: string; name: string; pointType: string; structureElement: string | null; quantityTerm: string | null }
  measurement: { measurementId: string; code: string; quantity: string; unit: string } | null
  value: number | null; unit: string | null; quality: string | null; measuredAt: string | null
  alarm: { state: string; level: string | null; levelLabel: string | null; levelRank: number; since: string | null; openedAt: string | null; episodeId: string | null; awaitingAck: boolean; ackedAt: string | null }
  thresholdUnit: string | null; thresholds: Vach[]; series: { t: string; v: number }[]
  tipElevationM: number | null; tipElevationSource: string | null; verticalDatum: string | null
  device: { model: string; serial: string; channel: string } | null
  freshness: { state: string; reason: string; ageSeconds: number | null }
}
interface Reservoir { pointId: string; code: string; measurementId: string; value: number | null; unit: string; measuredAt: string | null; coordinates: [number, number] | null }
/** IMAGE: ảnh mặt bằng đã nắn (4 góc kinh/vĩ); VECTOR (GL-BD): mặt bằng CAD có hệ tọa độ – nét đã đổi kinh/vĩ lấy ở url. */
interface DrawingOverlay { drawingId: string; name: string; code: string | null; type?: 'IMAGE' | 'VECTOR'; url: string; coordinates: [[number, number], [number, number], [number, number], [number, number]] | null }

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
    // v3 Bản đồ 2.2 (hồ sơ giao diện v3 trang 21–23)
    layerGroup: 'Lớp hiển thị', lyPoints: 'Điểm đo', lyDevices: 'Thiết bị', lyCamera: 'Camera', lyDrawing: 'Bản vẽ', lyContour: 'Đường đồng mức lún',
    opacity: 'Độ mờ', noOverlay: 'Chưa có bản vẽ mặt bằng có hệ tọa độ (DWG/DXF khai hệ tọa độ, hoặc ảnh đã nắn ở Đồ họa).',
    contourLocked: 'Nội suy không gian đang khóa – cần kỹ sư duyệt điều kiện kỹ thuật (QĐ-GIS04-03).', contourNeed: 'Đường đồng mức lún cần ≥ 4 mốc lún có số mới.', interp: 'nội suy',
    searchPh: 'Tìm điểm, đi tới tọa độ…', zoomIn: 'Phóng to', zoomOut: 'Thu nhỏ', bmSat: 'Ảnh vệ tinh', bmSatNone: 'Máy chủ chưa có nguồn ảnh vệ tinh được phép dùng (cần tệp ảnh có giấy phép).',
    legendL: 'Chú giải', lgRed: 'Đỏ', lgOrange: 'Cam', lgYellow: 'Vàng', lgOk: 'Không vượt ngưỡng', lgLost: 'Mất dữ liệu', lgNone: 'Chưa cấu hình ngưỡng', lgCluster: 'Cụm điểm',
    since: 'vượt từ', last7: '7 ngày qua', scaleL: 'Thang ngưỡng', tip: 'Cao độ đầu đo', head: 'Cột nước', device: 'Thiết bị', channel: 'kênh', dataSt: 'Số liệu',
    onTime: 'Đúng hạn', late: 'Trễ hạn', noDataYet: 'Chưa có số liệu', ack: 'Tiếp nhận cảnh báo', acked: 'Đã tiếp nhận', justNow: 'vừa xong', more: 'Chi tiết kỹ thuật',
    lake: 'Hồ chứa', lakeLevel: 'mực nước', drawingView: 'Đồ họa', drawingTitle: 'Màn hình Đồ họa (bản vẽ)', view3d: '3D bản sao số', cameraAdmin: 'Quản lý camera',
    noSeries: 'Chưa có số liệu trong 7 ngày qua.', cleared: 'Đã hồi phục – chờ đóng hồ sơ', noValueYet: 'Chưa có số đo', valuesOverTime: 'Giá trị theo thời gian', unlocatedN: '{a} điểm chưa có vị trí',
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
    // v3 Bản đồ 2.2
    layerGroup: 'Layers', lyPoints: 'Points', lyDevices: 'Devices', lyCamera: 'Camera', lyDrawing: 'Drawing', lyContour: 'Settlement contours',
    opacity: 'Opacity', noOverlay: 'No plan drawing with a coordinate system yet (DWG/DXF with a declared CRS, or an image georeferenced in Drawings).',
    contourLocked: 'Spatial interpolation is locked – requires engineer-approved technical conditions (QĐ-GIS04-03).', contourNeed: 'Settlement contours need ≥ 4 settlement points with recent data.', interp: 'interpolated',
    searchPh: 'Find a point, go to coordinates…', zoomIn: 'Zoom in', zoomOut: 'Zoom out', bmSat: 'Satellite', bmSatNone: 'No licensed satellite imagery installed on the server.',
    legendL: 'Legend', lgRed: 'Red', lgOrange: 'Orange', lgYellow: 'Yellow', lgOk: 'Within thresholds', lgLost: 'Data lost', lgNone: 'No threshold configured', lgCluster: 'Cluster',
    since: 'since', last7: 'Last 7 days', scaleL: 'Threshold scale', tip: 'Tip elevation', head: 'Water head', device: 'Device', channel: 'channel', dataSt: 'Data',
    onTime: 'On time', late: 'Late', noDataYet: 'No data yet', ack: 'Acknowledge alarm', acked: 'Acknowledged', justNow: 'just now', more: 'Technical details',
    lake: 'Reservoir', lakeLevel: 'water level', drawingView: 'Drawings', drawingTitle: 'CAD drawing view', view3d: '3D digital twin', cameraAdmin: 'Manage cameras',
    noSeries: 'No data in the last 7 days.', cleared: 'Recovered – awaiting closure', noValueYet: 'No reading yet', valuesOverTime: 'Values over time', unlocatedN: '{a} points without location',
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


/** GD-v3 2.2: màu điểm theo mức (palette.ts = token CSS chung). «chua» (chưa cấu hình ngưỡng / chưa đủ căn cứ): nền trắng viền xám – không tô xanh giả. */
const MUC_MAU: Record<MucDiem, string> = { do: P.lvRed, cam: P.lvOrange, vang: P.lvYellow, ok: P.ok, mat: P.off, chua: P.surface }
type NenBanDo = 'ban-do' | 've-tinh' | 'trang'

export function MapPage({ me }: { me: Me }) {
  const lang = useContext(LangContext)
  const d = L[lang]
  const [projects, setProjects] = useState<Project[] | null>(null)
  const [nav] = useState(() => readNav('ban-do'))
  useEffect(() => { if (nav) clearNav('ban-do') }, [nav])
  const [project, setProject] = useSharedProject(nav?.p)
  const [basemap, setBasemap] = useState<Basemap | null>(null)
  const [layerList, setLayerList] = useState<Layer[]>([])
  /** Hàng nút lớp (hồ sơ 2.2 – 17…21): Điểm đo (L06) · Thiết bị (L07) · Camera · Bản vẽ · Đường đồng mức lún – bật độc lập. */
  const [show, setShow] = useState({ L01: true, L06: true, L07: false, cam: true, ve: false })
  const [veOpacity, setVeOpacity] = useState(0.6)
  const [overlays, setOverlays] = useState<DrawingOverlay[]>([])
  const [reservoir, setReservoir] = useState<Reservoir | null>(null)
  const [fc, setFc] = useState<FeatureCollection>(EMPTY)
  const [unlocated, setUnlocated] = useState<Unlocated[] | null>(null)
  /** Điểm đang chọn – cột phải hiện ngăn chi tiết (hồ sơ 2.2: bấm điểm mở thẳng ngăn chi tiết). */
  const [sel, setSel] = useState<Feature | null>(null)
  /** Các cảm biến trùng / gần trùng vị trí tại chỗ vừa bấm (chủ dự án 04/12/2026 – lỗ khoan nhiều đầu đo ở các độ sâu khác nhau). */
  const [stack, setStack] = useState<Feature[] | null>(null)
  const [panel, setPanel] = useState<'unlocated' | 'manage' | 'compare' | 'area' | 'recs' | 'camera' | null>(null)
  const [camFocus, setCamFocus] = useState<string | null>(null)
  const [cams, setCams] = useState<Cam[]>([])
  /** B5: thanh giá trị theo thời gian ẩn mặc định – mở ở Phân tích › Giá trị theo thời gian. */
  const [valuesBar, setValuesBar] = useState(false)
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
  const [contour, setContour] = useState(false) // 2.2 – 21: đường đồng mức lún – khóa theo QĐ-GIS04-03
  const modeRef = useRef(mode); modeRef.current = mode
  const drawRef = useRef(drawing); drawRef.current = drawing
  const cmpRef = useRef<[string | null, string | null]>([cmpA, cmpB]); cmpRef.current = [cmpA, cmpB]
  const [manageTab, setManageTab] = useState<ManageTab>('duyet')
  const [preselect, setPreselect] = useState<string | null>(null)
  const [rev, setRev] = useState(0)
  const admin = me.role === 'AITOGY_ADMIN'
  const [pop, setPop] = useState<'nen' | 'analysis' | 've' | null>(null)
  const [q, setQ] = useState('')
  const [hits, setHits] = useState<SearchHit[] | null>(null)
  const [coordErr, setCoordErr] = useState<string | null>(null)
  const [ruler, setRuler] = useState<[number, number][] | null>(null) // 2.2 – 26: thước đo – null = tắt
  const [nen, setNen] = useState<NenBanDo>('ban-do') // 2.2 – 27: bản đồ / ảnh vệ tinh / trắng
  const [scaleBar, setScaleBar] = useState<{ px: number; nhan: string } | null>(null)
  const [error, setError] = useState<unknown>(null)
  const [ready, setReady] = useState(false)
  const wrapRef = useRef<HTMLDivElement>(null)
  const mapEl = useRef<HTMLDivElement>(null)
  const mapRef = useRef<MlMap | null>(null)
  const lakeRef = useRef<maplibregl.Marker | null>(null)
  const fcRef = useRef(fc)
  fcRef.current = fc
  const dark = useMemo(() => window.matchMedia?.('(prefers-color-scheme: dark)').matches ?? false, [])
  const p = projects?.find(x => x.projectId === project)

  useEffect(() => {
    api.projects().then(ps => { setProjects(ps); if (!ps.some(x => x.projectId === project) && ps[0]) setProject(ps[0].projectId) }, setError)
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
    // 2.2: phóng / thu / thước / nền / toàn màn hình ở cột nút biểu tượng góc trên phải (không dùng nút mặc định của MapLibre); thước tỷ lệ trong chú giải
    const onMove = () => { const c = map.getCenter(); const t = thuocTyLe(c.lat, map.getZoom(), 90); setScaleBar({ px: t.px, nhan: t.nhan }) }
    map.on('move', onMove)
    map.on('load', () => {
      onMove()
      // Ảnh vệ tinh tự lưu (nếu máy chủ có) – dưới mọi lớp, ẩn mặc định
      if (basemap.satelliteUrl) {
        map.addSource('ve-tinh', { type: 'raster', url: 'pmtiles://' + window.location.origin + basemap.satelliteUrl, tileSize: 256, attribution: basemap.satelliteAttribution ?? '' })
        const first = map.getStyle().layers?.find(l => l.type !== 'background')?.id
        map.addLayer({ id: 've-tinh', type: 'raster', source: 've-tinh', layout: { visibility: 'none' } }, first)
      }
      // Quầng nhấp nháy dưới điểm đang vượt ngưỡng (30/11/2026) – nguồn riêng KHÔNG gom cụm: điểm nằm trong cụm khi thu nhỏ vẫn nhấp nháy
      map.addSource('canh-bao', { type: 'geojson', data: EMPTY as unknown as SourceData })
      map.addLayer({ id: 'canh-bao-nhay', type: 'circle', source: 'canh-bao',
        paint: { 'circle-color': ['case', ['==', ['get', 'muc'], 'do'], P.lvRed, ['==', ['get', 'muc'], 'cam'], P.lvOrange, P.lvYellow],
          'circle-radius': 24, 'circle-opacity': 0.5, 'circle-blur': 0.5, 'circle-pitch-alignment': 'map' } })
      map.addSource('doi-tuong', { type: 'geojson', data: EMPTY as unknown as SourceData, cluster: true, clusterRadius: 42, clusterMaxZoom: 15 })
      map.addLayer({ id: 'cum', type: 'circle', source: 'doi-tuong', filter: ['has', 'point_count'],
        paint: { 'circle-color': P.brand, 'circle-opacity': 1, 'circle-stroke-color': '#ffffff', 'circle-stroke-width': 3,
          'circle-radius': ['step', ['get', 'point_count'], 15, 20, 18, 100, 24, 1000, 30] } })
      map.addLayer({ id: 'diem', type: 'circle', source: 'doi-tuong', filter: ['!', ['has', 'point_count']],
        paint: {
          // Màu theo MỨC (GD-v3 2.2); chế độ giá trị: thang giá trị (vcolor); trạm/thiết bị: màu riêng
          'circle-color': ['case', ['has', 'vcolor'], ['get', 'vcolor'], ['==', ['get', 'objectKind'], 'STATION'], P.station,
            ['match', ['get', 'muc'], 'do', MUC_MAU.do, 'cam', MUC_MAU.cam, 'vang', MUC_MAU.vang, 'ok', MUC_MAU.ok, 'mat', MUC_MAU.mat, MUC_MAU.chua]],
          'circle-radius': ['interpolate', ['linear'], ['zoom'], 5, 5, 14, 8],
          'circle-stroke-color': ['case', ['==', ['get', 'muc'], 'chua'], P.off, '#ffffff'],
          'circle-stroke-width': 2,
        } })
      map.addLayer({ id: 'chon', type: 'circle', source: 'doi-tuong', filter: ['==', ['get', 'fid'], ''],
        paint: { 'circle-color': 'rgba(0,0,0,0)', 'circle-radius': 14, 'circle-stroke-color': P.selected, 'circle-stroke-width': 3, 'circle-stroke-opacity': 0.85 } })
      // Vòng sóng lan tỏa TRÊN cùng (không bị cụm điểm che) – viền màu theo cấp cảnh báo
      map.addLayer({ id: 'canh-bao-vong', type: 'circle', source: 'canh-bao',
        paint: { 'circle-color': 'rgba(0,0,0,0)', 'circle-radius': 20, 'circle-stroke-width': 4, 'circle-stroke-opacity': 0.9, 'circle-pitch-alignment': 'map',
          'circle-stroke-color': ['case', ['==', ['get', 'muc'], 'do'], P.lvRed, ['==', ['get', 'muc'], 'cam'], P.lvOrange, P.lvYellow] } })
      // Thống kê vùng (đa giác người dùng vẽ) và mật độ điểm (tắt mặc định – QĐ-GIS04-01)
      map.addSource('vung', { type: 'geojson', data: EMPTY as unknown as SourceData })
      map.addLayer({ id: 'vung-nen', type: 'fill', source: 'vung', filter: ['==', ['geometry-type'], 'Polygon'], paint: { 'fill-color': P.selected, 'fill-opacity': 0.12 } })
      map.addLayer({ id: 'vung-vien', type: 'line', source: 'vung', paint: { 'line-color': P.selected, 'line-width': 2, 'line-dasharray': [2, 1] } })
      map.addLayer({ id: 'vung-dinh', type: 'circle', source: 'vung', filter: ['==', ['geometry-type'], 'Point'], paint: { 'circle-radius': 4, 'circle-color': P.selected } })
      // Vùng bán kính 500 m quanh dự án (dự án chưa có điểm định vị)
      map.addSource('vung-du-an', { type: 'geojson', data: EMPTY as unknown as SourceData })
      map.addLayer({ id: 'vung-du-an-nen', type: 'fill', source: 'vung-du-an', paint: { 'fill-color': P.area, 'fill-opacity': 0.08 } })
      map.addLayer({ id: 'vung-du-an-vien', type: 'line', source: 'vung-du-an', paint: { 'line-color': P.area, 'line-width': 2, 'line-dasharray': [3, 2] } })
      map.addSource('dong-muc', { type: 'geojson', data: EMPTY as unknown as SourceData })
      map.addLayer({ id: 'dong-muc', type: 'line', source: 'dong-muc', paint: { 'line-color': P.brand, 'line-width': 1.4, 'line-opacity': 0.85 } })
      if (basemap.glyphsUrl) map.addLayer({ id: 'dong-muc-nhan', type: 'symbol', source: 'dong-muc', layout: { 'symbol-placement': 'line', 'text-field': ['get', 'label'], 'text-font': ['Noto Sans Medium'], 'text-size': 11 },
        paint: { 'text-color': P.brand, 'text-halo-color': '#ffffff', 'text-halo-width': 1.5 } })
      map.addSource('mat-do', { type: 'geojson', data: EMPTY as unknown as SourceData })
      map.addLayer({ id: 'mat-do', type: 'heatmap', source: 'mat-do', layout: { visibility: 'none' },
        paint: { 'heatmap-radius': ['interpolate', ['linear'], ['zoom'], 5, 12, 15, 40], 'heatmap-opacity': 0.65 } }, 'cum')
      // Xem trước bản NHÁP (chưa duyệt) – chỉ AITOGY, không phải vị trí chính thức
      map.addSource('xem-truoc', { type: 'geojson', data: EMPTY as unknown as SourceData })
      map.addLayer({ id: 'nhap', type: 'circle', source: 'xem-truoc',
        paint: { 'circle-color': '#ffffff', 'circle-radius': 7, 'circle-stroke-color': P.draft, 'circle-stroke-width': 3 } })
      if (basemap.glyphsUrl) {
        map.addLayer({ id: 'nhap-nhan', type: 'symbol', source: 'xem-truoc',
          layout: { 'text-field': ['concat', 'NHÁP ', ['get', 'label']], 'text-font': ['Noto Sans Medium'], 'text-size': 11, 'text-offset': [0, 1.4], 'text-anchor': 'top', 'text-allow-overlap': true },
          paint: { 'text-color': P.draft, 'text-halo-color': '#ffffff', 'text-halo-width': 1.5 } })
        map.addLayer({ id: 'cum-so', type: 'symbol', source: 'doi-tuong', filter: ['has', 'point_count'],
          layout: { 'text-field': ['get', 'point_count_abbreviated'], 'text-font': ['Noto Sans Medium'], 'text-size': 12, 'text-allow-overlap': true }, paint: { 'text-color': '#ffffff' } })
        // 2.2: mã điểm LUÔN hiện đầy đủ (mọi mức phóng, cho phép chồng nhãn)
        map.addLayer({ id: 'diem-ma', type: 'symbol', source: 'doi-tuong', filter: ['!', ['has', 'point_count']],
          layout: NHAN_DIEM_LAYOUT, // WEB-17: chống nhãn đè nhau, ưu tiên điểm cảnh báo (bando-nhan.ts)
          paint: { 'text-color': P.text, 'text-halo-color': P.halo, 'text-halo-width': 2 } })
      }
      // AitoCamera R04: lớp Camera (vị trí riêng hoặc theo điểm đo liên kết) – bấm để xem ảnh mới nhất
      map.addSource('camera', { type: 'geojson', data: EMPTY as unknown as SourceData })
      map.addLayer({ id: 'camera-diem', type: 'circle', source: 'camera', paint: { 'circle-radius': 7, 'circle-color': P.text, 'circle-stroke-color': '#ffffff', 'circle-stroke-width': 2,
        'circle-opacity': ['case', ['get', 'ok'], 1, 0.45] } })
      if (basemap.glyphsUrl) map.addLayer({ id: 'camera-nhan', type: 'symbol', source: 'camera', minzoom: 13,
        layout: { 'text-field': ['get', 'name'], 'text-font': ['Noto Sans Medium'], 'text-size': 11, 'text-offset': [0, -1.4], 'text-anchor': 'bottom', 'text-optional': true },
        paint: { 'text-color': P.text, 'text-halo-color': P.halo, 'text-halo-width': 1.4 } })
      map.on('click', 'camera-diem', (e: MapLayerMouseEvent) => {
        const id = e.features?.[0]?.properties?.id as string | undefined
        if (id) { setCamFocus(id); setPanel('camera') }
      })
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
        if (list.length > 1) { setStack(sortStack(list)); setSel(null); return }
        const hit = fcRef.current.features.find(x => x.id === fid)
        if (hit) { setStack(null); setSel(hit) } // bấm điểm → mở thẳng ngăn chi tiết ở cột phải
      })
      map.on('click', (e: maplibregl.MapMouseEvent) => {
        if (drawRef.current) { setVerts(v => [...v, [Number(e.lngLat.lng.toFixed(7)), Number(e.lngLat.lat.toFixed(7))]]); return }
      })
      for (const id of ['diem', 'cum', 'camera-diem']) {
        map.on('mouseenter', id, () => { map.getCanvas().classList.add('pointer') })
        map.on('mouseleave', id, () => { map.getCanvas().classList.remove('pointer') })
      }
      setReady(true)
    })
    mapRef.current = map
    return () => { map.remove(); mapRef.current = null; setReady(false) }
  }, [basemap]) // eslint-disable-line react-hooks/exhaustive-deps

  // ---------------------------------------------------------------- lớp Camera (AitoCamera R04) – nút «Camera» chỉ khi dự án có camera
  useEffect(() => {
    if (!project) { setCams([]); return }
    let alive = true // RS-19: phản hồi của dự án cũ về sau không ghi đè
    camApi.list(project).then(c => { if (alive) setCams(c) }, () => { if (alive) setCams([]) })
    return () => { alive = false }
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
  useEffect(() => {
    const map = mapRef.current; if (!map || !ready) return
    for (const id of ['camera-diem', 'camera-nhan']) if (map.getLayer(id)) map.setLayoutProperty(id, 'visibility', show.cam ? 'visible' : 'none')
  }, [show.cam, ready])

  // ---------------------------------------------------------------- tải dữ liệu dự án
  const featReqs = useRef(boYeuCau()) // RS-19: chỉ áp lần tải điểm MỚI NHẤT (đổi dự án / bật-tắt lớp / số mới chồng nhau)
  const loadFeatures = useCallback(async (bbox?: string) => {
    if (!project) return
    const conMoi = featReqs.current.bat()
    const layers = ['L06', 'L07'].filter(l => show[l as 'L06' | 'L07']).join(',')
    if (!layers) { setFc(EMPTY); setFcFor(project); return EMPTY }
    try {
      const r = await get<FeatureCollection>(`/api/v1/projects/${project}/map/features?layers=${layers}&limit=5000${bbox ? '&bbox=' + bbox : ''}`)
      if (!conMoi()) return // dự án / lớp đã đổi – không vẽ điểm cũ, không căn khung theo dự án cũ
      setFc(r); setFcFor(project)
      return r
    } catch (e) { if (conMoi()) setError(e) }
  }, [project, show.L06, show.L07]) // eslint-disable-line react-hooks/exhaustive-deps
  // Kiến trúc R01 tầng ④: có số mới / cảnh báo đổi → tải lại lớp điểm (màu, giá trị) ngay, không chờ F5
  useLive(project, () => { void loadFeatures(); if (project) get<{ reservoir: Reservoir | null }>(`/api/v1/projects/${project}/map/reservoir`).then(r => setReservoir(r.reservoir), () => undefined) })

  const fitAll = useCallback((features: Feature[]) => {
    const map = mapRef.current
    if (!map || features.length === 0) return
    const b = new maplibregl.LngLatBounds()
    features.forEach(f => b.extend(f.geometry.coordinates))
    map.fitBounds(b, { padding: 60, maxZoom: 16, duration: 600 })
  }, [])

  useEffect(() => {
    if (!project) return
    setSel(null); setStack(null); setPanel(null); setHits(null); setUnlocated(null); setError(null); setReservoir(null); setOverlays([])
    let alive = true // RS-19: đổi dự án nhanh – phản hồi của dự án cũ không ghi đè
    const neu = <T,>(f: (v: T) => void) => (v: T) => { if (alive) f(v) }
    get<{ layers: Layer[] }>(`/api/v1/projects/${project}/map/layers`).then(neu(r => setLayerList(r.layers)), neu(setError))
    get<{ items: Unlocated[] }>(`/api/v1/projects/${project}/map/unlocated`).then(neu(r => setUnlocated(r.items)), neu(setError))
    get<{ reservoir: Reservoir | null }>(`/api/v1/projects/${project}/map/reservoir`).then(neu(r => setReservoir(r.reservoir)), neu(() => setReservoir(null)))
    get<{ items: DrawingOverlay[] }>(`/api/v1/projects/${project}/map/drawing-overlays`).then(neu(r => {
      setOverlays(r.items)
      // GL-BD: có mặt bằng CAD (thân đập, tràn, cống…) → bật sẵn lớp bản vẽ để bản đồ thấy ngay hình công trình
      if (r.items.some(o => o.type === 'VECTOR')) setShow(s => ({ ...s, ve: true }))
    }), neu(() => setOverlays([])))
    return () => { alive = false }
  }, [project])

  // ---------------------------------------------------------------- GIS-W3: đại lượng + ảnh chụp theo asOf
  useEffect(() => {
    if (!project) return
    setQuantity(''); setSnap(null); setScale(null); setCmpA(null); setCmpB(null); setVerts([]); setDrawing(false); setContour(false)
  }, [project])
  useEffect(() => {
    if (!project) return
    let alive = true // RS-19
    get<QuantityInfo[]>(`/api/v1/projects/${project}/map/analysis/quantities`).then(q => { if (alive) setQuantities(q) }, () => { if (alive) setQuantities([]) })
    return () => { alive = false }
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

  // Sau khi nhập/duyệt vị trí: tải lại lớp, danh sách chưa định vị và điểm (không đóng panel).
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

  const fittedFor = useRef('')
  useEffect(() => {
    if (!ready) return
    void loadFeatures().then(r => { if (r && project && fittedFor.current !== project) { fittedFor.current = project; fitAll(r.features) } })
  }, [ready, loadFeatures, fitAll]) // eslint-disable-line react-hooks/exhaustive-deps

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

  // Nhấp nháy trên bản đồ khi có cảm biến vượt ngưỡng; giảm chuyển động → quầng tĩnh
  useEffect(() => {
    const map = mapRef.current
    const src = map?.getSource('canh-bao') as GeoJSONSource | undefined
    if (!map || !src) return
    const hot = show.L06 ? fc.features.filter(f => f.properties.alarmState === 'ACTIVE') : []
    src.setData({ type: 'FeatureCollection', features: hot.map(f => ({ type: 'Feature', geometry: f.geometry, properties: { muc: mucDiem(f.properties) } })) } as unknown as SourceData)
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
  }, [fc, ready, show.L06])

  // Đổ dữ liệu vào nguồn bản đồ (mức của từng điểm → màu)
  useEffect(() => {
    const src = mapRef.current?.getSource('doi-tuong') as GeoJSONSource | undefined
    if (!src) return
    let feats: { type: string; geometry: unknown; properties: Record<string, unknown> }[]
    const base = (f: Feature) => ({ type: 'Feature', geometry: f.geometry, properties: { ...f.properties, fid: f.id, muc: mucDiem(f.properties) } as Record<string, unknown> })
    if (snap && mode !== 'sosanh') {
      // Chế độ giá trị: dùng vị trí HIỆU LỰC TẠI asOf của ảnh chụp (SRS-016); trạm giữ từ lớp vị trí hiện tại.
      const sc = scale ?? { min: 0, max: 1, locked: false }
      const pts = snap.points.map(x => ({ type: 'Feature', geometry: { type: 'Point', coordinates: x.coordinates }, properties: {
        fid: x.pointId, objectKind: 'POINT', code: x.code, freshness: x.freshness,
        vcolor: x.value != null ? colorFor(x.value, sc) : x.valueStatus === 'MULTIPLE_ELEMENTS' ? MULTI_COLOR : NO_VALUE_COLOR,
        vlabel: x.value != null ? `${fmtNum(x.value, x.unit)} ${x.unit}` : x.valueStatus === 'MULTIPLE_ELEMENTS' ? `${x.readings.length} ×` : '—',
      } as Record<string, unknown> }))
      feats = [...pts, ...fc.features.filter(f => f.properties.objectKind === 'STATION').map(base)]
    } else feats = fc.features.map(base)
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
  }, [fc, ready, snap, scale, mode, d])

  useEffect(() => {
    const map = mapRef.current
    if (!map || !ready) return
    map.setLayoutProperty('mat-do', 'visibility', density ? 'visible' : 'none')
  }, [density, ready])

  // 2.2 – 21: đường đồng mức lún – IDW trên hệ mét cục bộ, marching squares; chỉ khi đã mở khóa nội suy (QĐ-GIS04-03) và có ≥ 4 mốc lún có số
  const lunVals = (snap?.points ?? []).filter(x => x.value != null && Number.isFinite(x.value))
  const contourReady = NOI_SUY_DA_DUYET && contour && duMocLun(lunVals.map(x => x.value))
  useEffect(() => {
    const src = mapRef.current?.getSource('dong-muc') as GeoJSONSource | undefined
    if (!src) return
    const vals = (snap?.points ?? []).filter(x => x.value != null && Number.isFinite(x.value))
    if (!NOI_SUY_DA_DUYET || !contour || !duMocLun(vals.map(x => x.value))) { src.setData(EMPTY as unknown as SourceData); return }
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
  const toggleContour = () => {
    if (!NOI_SUY_DA_DUYET) return
    const on = !contour
    setContour(on)
    // bật → xem giá trị lún (ảnh chụp đại lượng lún) để nội suy
    if (on && !quantity) { const c = daiLuongLun(quantities.map(x => x.code)); if (c) setQuantity(c) }
  }

  // 2.2 – 20: lớp bản vẽ nền (ảnh mặt bằng đã nắn; GL-BD: + mặt bằng CAD dạng nét) + độ mờ
  const veCache = useRef(new Map<string, ReturnType<typeof banVeGeoJson>>())
  useEffect(() => {
    const map = mapRef.current; if (!map || !ready) return
    const go = () => {
      const ids = (map.getStyle().layers ?? []).filter(l => l.id.startsWith('ban-ve-')).map(l => l.id)
      for (const id of ids) map.removeLayer(id)
      for (const id of Object.keys(map.getStyle().sources ?? {})) if (id.startsWith('ban-ve-')) map.removeSource(id)
    }
    go()
    if (!show.ve) return
    let alive = true
    const before = map.getLayer('canh-bao-nhay') ? 'canh-bao-nhay' : undefined
    overlays.forEach((o, i) => {
      const id = `ban-ve-${i}`
      if (o.type === 'VECTOR') {
        const add = (g: ReturnType<typeof banVeGeoJson>) => {
          if (!alive || map.getSource(id)) return
          map.addSource(id, { type: 'geojson', data: g as unknown as SourceData })
          map.addLayer({ id, type: 'line', source: id, filter: ['==', ['geometry-type'], 'LineString'],
            paint: { 'line-color': ['get', 'color'], 'line-width': 1.4, 'line-opacity': veOpacity } }, before)
          if (basemap?.glyphsUrl) map.addLayer({ id: `${id}-chu`, type: 'symbol', source: id, filter: ['==', ['geometry-type'], 'Point'], minzoom: 15,
            layout: { 'text-field': ['get', 't'], 'text-font': ['Noto Sans Medium'], 'text-size': 11 },
            paint: { 'text-color': ['get', 'color'], 'text-halo-color': '#ffffff', 'text-halo-width': 1.2, 'text-opacity': veOpacity } }, before)
        }
        const c = veCache.current.get(o.url)
        if (c) add(c)
        else get<BanVeWgs>(o.url).then(v => { const g = banVeGeoJson(v); veCache.current.set(o.url, g); add(g) }, () => { /* bản vẽ lỗi: bỏ qua, lớp khác vẫn hiện */ })
        return
      }
      if (!o.coordinates) return
      map.addSource(id, { type: 'image', url: window.location.origin + o.url, coordinates: o.coordinates })
      map.addLayer({ id, type: 'raster', source: id, paint: { 'raster-opacity': veOpacity, 'raster-fade-duration': 0 } }, before)
    })
    return () => { alive = false }
  }, [show.ve, overlays, ready]) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => {
    const map = mapRef.current; if (!map || !ready) return
    for (const l of map.getStyle().layers ?? []) if (l.id.startsWith('ban-ve-'))
      map.setPaintProperty(l.id, l.type === 'raster' ? 'raster-opacity' : l.type === 'line' ? 'line-opacity' : 'text-opacity', veOpacity)
  }, [veOpacity, ready])

  // Nhãn hồ «Hồ chứa · mực nước 158,34 m (07:00)» – đặt tại điểm đo mực nước hồ nếu đã định vị (không cần phông bản đồ)
  const lakeText = reservoir && reservoir.value != null && p
    ? `${d.lake} · ${d.lakeLevel} ${soDo(reservoir.value, reservoir.unit)} ${reservoir.unit} (${gioPhut(reservoir.measuredAt, p.timezone)})` : null
  useEffect(() => {
    lakeRef.current?.remove(); lakeRef.current = null
    const map = mapRef.current
    if (!map || !ready || !lakeText || !reservoir?.coordinates) return
    const el = document.createElement('div'); el.className = 'map-lake'; el.textContent = lakeText
    lakeRef.current = new maplibregl.Marker({ element: el, anchor: 'bottom', offset: [0, -14] }).setLngLat(reservoir.coordinates).addTo(map)
    return () => { lakeRef.current?.remove(); lakeRef.current = null }
  }, [lakeText, reservoir, ready])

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

  // 2.2 – 27: nền bản đồ / ảnh vệ tinh / trắng
  useEffect(() => {
    const map = mapRef.current
    if (!map || !ready) return
    for (const l of map.getStyle().layers ?? []) {
      if ('source' in l && l.source === 'nen') map.setLayoutProperty(l.id, 'visibility', nen === 'ban-do' && show.L01 ? 'visible' : 'none')
    }
    if (map.getLayer('ve-tinh')) map.setLayoutProperty('ve-tinh', 'visibility', nen === 've-tinh' ? 'visible' : 'none')
  }, [nen, show.L01, ready])

  useEffect(() => {
    const on = () => { window.setTimeout(() => mapRef.current?.resize(), 50) }
    document.addEventListener('fullscreenchange', on)
    return () => document.removeEventListener('fullscreenchange', on)
  }, [])
  const sideOpen = !!(sel || stack)
  useEffect(() => { window.setTimeout(() => mapRef.current?.resize(), 0) }, [panel, sideOpen])
  useEffect(() => { // Esc đóng ngăn chi tiết điểm (bản đồ mở rộng)
    if (!sideOpen || ruler) return
    const on = (e: KeyboardEvent) => { if (e.key === 'Escape' && !document.querySelector('dialog[open]')) { setSel(null); setStack(null) } }
    window.addEventListener('keydown', on)
    return () => window.removeEventListener('keydown', on)
  }, [sideOpen, ruler])

  // 2.2 – 26: thước đo – bấm các điểm, hiện chiều dài (m); Esc thoát
  useEffect(() => {
    const map = mapRef.current; if (!map || !ruler) return
    const src = () => map.getSource('thuoc') as GeoJSONSource | undefined
    if (!src()) {
      map.addSource('thuoc', { type: 'geojson', data: EMPTY as unknown as SourceData })
      map.addLayer({ id: 'thuoc-duong', type: 'line', source: 'thuoc', paint: { 'line-color': P.brand, 'line-width': 2, 'line-dasharray': [2, 1] } })
      map.addLayer({ id: 'thuoc-diem', type: 'circle', source: 'thuoc', paint: { 'circle-radius': 4, 'circle-color': P.brand } })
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

  const selectFeature = (f: Feature, fly = true) => {
    if (fly) mapRef.current?.flyTo({ center: f.geometry.coordinates, zoom: Math.max(mapRef.current.getZoom(), 16) })
    setStack(null); setSel(f)
  }
  const doSearch = async () => {
    const term = q.trim()
    setCoordErr(null)
    if (!term || !project) { setHits(null); return }
    // 2.2 – 22: gõ tọa độ → bay tới; sai định dạng báo ngay dưới ô
    const c = docToaDo(term)
    if (c?.kind === 'ERROR') { setCoordErr(d.badCoord); setHits(null); return }
    if (c?.kind === 'WGS84') { setHits(null); mapRef.current?.flyTo({ center: [c.lon, c.lat], zoom: Math.max(mapRef.current.getZoom(), 16) }); return }
    if (c?.kind === 'PROJ') {
      try { const r = await get<{ lon: number; lat: number }>(`/api/v1/projects/${project}/map/locate?east=${c.east}&north=${c.north}`); setHits(null); mapRef.current?.flyTo({ center: [r.lon, r.lat], zoom: Math.max(mapRef.current.getZoom(), 16) }) }
      catch (e) { setCoordErr(e instanceof Error ? e.message : d.badCoord) }
      return
    }
    try {
      const r = await get<SearchHit[]>(`/api/v1/projects/${project}/map/search?q=${encodeURIComponent(term)}`)
      // đúng một kết quả đã định vị → mở luôn
      if (r.length === 1 && r[0].located) { pickHit(r[0]); return }
      setHits(r)
    } catch (e) { setError(e) }
  }
  const pickHit = (h: SearchHit) => {
    setHits(null)
    if (!h.located || !h.coordinates) { setPanel('unlocated'); setSel(null); return }
    const f = fcRef.current.features.find(x => x.id === h.objectId)
    if (f) selectFeature(f)
    else mapRef.current?.flyTo({ center: h.coordinates, zoom: Math.max(mapRef.current.getZoom(), 16) })
  }
  const toggleFull = () => {
    if (document.fullscreenElement) void document.exitFullscreen()
    else void wrapRef.current?.requestFullscreen?.()
  }
  /** Trước khi sang trang Dữ liệu: ghi điểm đang xem vào bước lịch sử của Bản đồ → "← Bản đồ" / Back mở lại đúng chỗ (Sửa lỗi đợt 1, 27/11/2026). */
  const rememberMap = () => { if (project) navReplace(routeOf('ban-do', { p: project, pt: sel?.id ?? null, o: sel ? '1' : null })) }
  const openData = (measurementId: string) => { rememberMap(); openDataPage(project, { measurement: measurementId }) }
  const openPointData = (pointId: string) => { rememberMap(); openDataPage(project, { point: pointId }) }
  /** 2.2 – 31: «Xem dữ liệu» → Dữ liệu (Biểu đồ) với điểm này, 30 ngày. Tham số khoang=30d (trang Dữ liệu đọc). */
  const openData30 = (pointId: string, measurementId: string | null) => {
    rememberMap(); saveProject(project)
    navPush(routeOf('du-lieu', { p: project, pt: pointId, m: measurementId, khoang: '30d' }))
  }

  const unlocatedList = <>
        <p className="small muted">{lang === 'vi' ? 'Không dựng điểm cho các đối tượng này (R02-04). Lý do:' : 'No marker is drawn for these objects (R02-04). Reason:'}</p>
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
  // Mở từ trang khác (#/ban-do?p=&pt=&o=1): chờ điểm của dự án tải xong rồi chọn đúng điểm, hoặc vùng 500 m quanh dự án
  useEffect(() => {
    if (!pending || fcFor !== pending.project || !ready) return
    const f = pending.point ? fc.features.find(x => x.id === pending.point) : undefined
    if (f) selectFeature(f)
    else focusArea(pending.project)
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
  /** «Về công trình»: khung vừa mọi điểm; chưa có điểm định vị → vùng quanh dự án. */
  const goHome = () => { if (fc.features.length > 0) fitAll(fc.features); else if (project) focusArea(project) }
  const selectPointById = (id: string) => { const f = fc.features.find(x => x.id === id); if (f) selectFeature(f) }
  const snapPoint = (id: string): SnapPoint | undefined => snap?.points.find(x => x.pointId === id)

  if (projects?.length === 0) return <section className="card"><p className="muted">{lang === 'vi' ? 'Chưa có dự án nào được cấp quyền.' : 'No projects granted.'}</p></section>
  const lay = (id: string) => layerList.find(l => l.layerId === id)
  const located = fc.features.length
  const mucs = new Set(show.L06 ? fc.features.filter(f => f.properties.objectKind === 'POINT').map(f => mucDiem(f.properties)) : [])
  const hasCams = cams.length > 0
  const lyBtn = (on: boolean, icon: string, label: string, onClick: () => void, opts?: { disabled?: boolean; title?: string; lock?: boolean }) =>
    <button type="button" className={'map-ly' + (on ? ' on' : '')} aria-pressed={on} disabled={opts?.disabled} title={opts?.title} onClick={onClick}>
      <Icon name={icon} size={16} />{label}{opts?.lock && <Icon name="Lock" size={14} className="map-ly-lock" />}</button>

  return (
    <div className="map-page">
      {/* Hàng nút lớp góc phải đầu trang (hồ sơ 2.2 – 17…21): bật/tắt độc lập, nhiều lớp cùng lúc */}
      <div className="map-head" role="toolbar" aria-label={d.layerGroup}>
        {lyBtn(show.L06, 'MapPin', d.lyPoints, () => setShow(s => ({ ...s, L06: !s.L06 })))}
        {lyBtn(show.L07, 'Router', d.lyDevices, () => setShow(s => ({ ...s, L07: !s.L07 })), { disabled: lay('L07')?.available === false })}
        {hasCams && lyBtn(show.cam, 'Cctv', d.lyCamera, () => setShow(s => ({ ...s, cam: !s.cam })))}
        <span className="map-ly-wrap">
          {lyBtn(show.ve, 'PencilRuler', d.lyDrawing, () => { setShow(s => ({ ...s, ve: !s.ve })); setPop(x => !show.ve ? 've' : x === 've' ? null : x) },
            { disabled: overlays.length === 0, title: overlays.length === 0 ? d.noOverlay : undefined })}
          {show.ve && pop === 've' && <div className="map-pop map-ve-pop" role="dialog" aria-label={d.lyDrawing}>
            <label className="small">{d.opacity} · {Math.round(veOpacity * 100)} %
              <input type="range" min={0.1} max={1} step={0.05} value={veOpacity} onChange={e => setVeOpacity(Number(e.target.value))} /></label>
            <ul className="plain small">{overlays.map(o => <li key={o.drawingId}>{o.code ? <span className="mono">{o.code}</span> : null} {o.name}</li>)}</ul>
          </div>}
        </span>
        {lyBtn(contourReady, 'Waves', d.lyContour, toggleContour, { disabled: !NOI_SUY_DA_DUYET, lock: !NOI_SUY_DA_DUYET,
          title: !NOI_SUY_DA_DUYET ? d.contourLocked : contour && !duMocLun(lunVals.map(x => x.value)) ? d.contourNeed : undefined })}
      </div>

      <div className={'map-body' + (sideOpen ? ' side-open' : '')}>
      <div className="map-wrap" ref={wrapRef}>
        <div className="map-canvas" ref={mapEl} aria-label={d.layers} />

        {/* Ô tìm + Về công trình (2.2 – 22, 23) + lệnh phụ */}
        <div className="map-bar">
          <form className="map-search" role="search" onSubmit={e => { e.preventDefault(); void doSearch() }}>
            <Icon name="Search" size={16} className="map-search-ico" />
            <input type="search" placeholder={d.searchPh} aria-label={d.searchPh} value={q} onChange={e => { setQ(e.target.value); setCoordErr(null); if (!e.target.value) setHits(null) }} />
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
            <button type="button" className="map-chip" onClick={goHome}><Icon name="Focus" size={16} />{d.fit}</button>
            {project && <button type="button" className="map-chip" onClick={() => navPush('ban-do/do-hoa')} title={d.drawingTitle}>{d.drawingView}</button>}
            {project && <button type="button" className="map-chip" onClick={() => navPush('ban-do/3d')} title={d.view3d}>3D</button>}
            <button type="button" className={'map-chip' + (density || valuesBar || panel === 'area' ? ' on' : '')} aria-expanded={pop === 'analysis'} onClick={() => setPop(x => x === 'analysis' ? null : 'analysis')}>{ad.analysis}</button>
            {admin && <button type="button" className={'map-chip' + (panel === 'manage' ? ' on' : '')} onClick={() => { setPreselect(null); setPanel(x => x === 'manage' ? null : 'manage') }}>{d.manage}</button>}
            {admin && project && <button type="button" className={'map-chip' + (panel === 'camera' ? ' on' : '')} onClick={() => { setCamFocus(null); setPanel(x => x === 'camera' ? null : 'camera') }}>{d.cameraAdmin}</button>}
          </div>
          {pop === 'analysis' && <div className="map-pop map-pop-left" role="dialog" aria-label={ad.analysis}>
            <button type="button" className="menu-item" onClick={() => { setPop(null); setSel(null); setVerts([]); setDrawing(true); setPanel('area') }}>{ad.area}</button>
            <label className="check"><input type="checkbox" checked={valuesBar} onChange={e => { setValuesBar(e.target.checked); if (!e.target.checked) { setQuantity(''); setMode('diem'); setAsOf(null) } }} />{d.valuesOverTime}</label>
            <label className="check"><input type="checkbox" checked={density} onChange={e => setDensity(e.target.checked)} />{ad.density}</label>
          </div>}
        </div>

        {/* Cột 5 nút chỉ biểu tượng góc trên phải bản đồ (2.2 – 24…28) */}
        <div className="map-ctrl" role="toolbar" aria-label={d.basemapL}>
          <button type="button" className="icon" aria-label={d.zoomIn} title={d.zoomIn} onClick={() => mapRef.current?.zoomIn()}><Icon name="Plus" size={18} /></button>
          <button type="button" className="icon" aria-label={d.zoomOut} title={d.zoomOut} onClick={() => mapRef.current?.zoomOut()}><Icon name="Minus" size={18} /></button>
          <button type="button" className={'icon' + (ruler ? ' on' : '')} aria-pressed={!!ruler} aria-label={d.ruler} title={d.rulerHint} onClick={() => setRuler(r => r ? null : [])}><Icon name="Ruler" size={18} /></button>
          <button type="button" className={'icon' + (pop === 'nen' ? ' on' : '')} aria-expanded={pop === 'nen'} aria-label={d.basemapL} title={d.basemapL} onClick={() => setPop(x => x === 'nen' ? null : 'nen')}><Icon name="Layers" size={18} /></button>
          <button type="button" className="icon" aria-label={d.fullscreen} title={d.fullscreen} onClick={toggleFull}><Icon name="Maximize" size={18} /></button>
          {pop === 'nen' && <div className="map-pop map-nen-pop" role="dialog" aria-label={d.basemapL}>
            {([['ban-do', d.bmMap, !basemap?.available], ['ve-tinh', d.bmSat, !basemap?.satelliteUrl], ['trang', d.bmWhite, false]] as [NenBanDo, string, boolean][]).map(([k, label, off]) =>
              <label key={k} className={'check' + (off ? ' muted' : '')} title={k === 've-tinh' && off ? d.bmSatNone : k === 'ban-do' && off ? d.noBasemap : undefined}>
                <input type="radio" name="nen-ban-do" checked={nen === k} disabled={off} onChange={() => { setNen(k); setPop(null) }} />{label}</label>)}
            {!basemap?.satelliteUrl && <p className="small muted">{d.bmSatNone}</p>}
          </div>}
        </div>
        {ruler && <div className="map-ruler small">{d.rulerHint}{ruler.length > 1 && <> · <b>{soDo(khoangCachM(ruler), 'm')} m</b></>}</div>}

        {/* Nhãn hồ khi điểm mực nước hồ chưa định vị: hiện cố định góc trên bản đồ */}
        {lakeText && !reservoir?.coordinates && <div className="map-lake fixed">{lakeText}</div>}

        <div className="map-notes">
          <ErrorBox error={error} />
          {basemap && !basemap.available && nen === 'ban-do' && <div className="alert warn small">{d.noBasemap}</div>}
          {fc.truncated && <div className="alert warn small">{d.truncated}</div>}
          {(unlocated?.length ?? 0) > 0 && panel !== 'unlocated' && !admin && <button type="button" className="map-note-link small" onClick={() => setPanel('unlocated')}>
            {d.unlocatedN.replace('{a}', String(unlocated!.length))}</button>}
          {ready && lay('L06') && located === 0 && (unlocated?.length ?? 0) > 0 && <div className="alert small">{d.noLocated}</div>}
          {contour && NOI_SUY_DA_DUYET && !duMocLun(lunVals.map(x => x.value)) && <div className="alert warn small">{d.contourNeed}</div>}
        </div>

        {p && (valuesBar || mode === 'sosanh') && <AnalysisBar mode={mode} setMode={setMode} quantities={quantities} quantity={quantity} setQuantity={setQuantity} asOf={asOf} setAsOf={setAsOf} tz={p.timezone}
          scale={scale} setLocked={b => setScale(sc => sc ? { ...sc, locked: b } : sc)} flags={flags} setFlags={setFlags} loading={snapLoading} />}
        {snap && scale && mode !== 'sosanh' && <ValueLegend snap={snap} scale={scale} />}
        {density && <div className="map-density-note small">{ad.density}</div>}

        {/* Chú giải 5 mục + thước tỷ lệ (Cam / Chưa cấu hình ngưỡng / Thiết bị chỉ hiện khi có) */}
        <div className="map-legend v3 small" aria-label={d.legendL}>
          <span><i className="lg do" />{d.lgRed}</span>
          {mucs.has('cam') && <span><i className="lg cam" />{d.lgOrange}</span>}
          <span><i className="lg vang" />{d.lgYellow}</span>
          <span><i className="lg ok" />{d.lgOk}</span>
          <span><i className="lg mat" />{d.lgLost}</span>
          {mucs.has('chua') && <span><i className="lg chua" />{d.lgNone}</span>}
          <span><i className="lg cum" />{d.lgCluster}</span>
          {show.L07 && <span><i className="lg tb" />{d.stations}</span>}
          {contourReady && <span>{d.lyContour} ({d.interp})</span>}
          {scaleBar && <span className="lg-scale"><span>0</span><i style={{ width: Math.round(scaleBar.px) }} /><span>{scaleBar.nhan}</span></span>}
        </div>

        {panel === 'compare' && project && p && <aside className="map-panel" aria-label={ad.compare}>
          <ComparePanel projectId={project} a={cmpA} b={cmpB} quantity={quantity} asOf={asOf} tz={p.timezone}
            onReset={() => { setCmpA(null); setCmpB(null) }} onClose={() => { setMode('diem'); setPanel(null) }} />
        </aside>}
        {panel === 'area' && project && <aside className="map-panel" aria-label={ad.area}>
          <AreaPanel projectId={project} drawing={drawing} vertices={verts} quantity={quantity} asOf={asOf}
            onDone={() => setDrawing(false)} onRedraw={() => { setVerts([]); setDrawing(true) }} onClose={() => { setDrawing(false); setVerts([]); setPanel(null) }} />
        </aside>}

        {panel === 'unlocated' && !admin && <aside className="map-panel" aria-label={d.unlocated}>
          <header className="panel-head"><h3>{d.unlocated}</h3><button type="button" className="icon" aria-label={d.close} onClick={() => setPanel(null)}><Icon name="X" size={18} /></button></header>
          {unlocatedList}
        </aside>}

        {panel === 'camera' && project && <CameraPanel projectId={project} admin={admin} focus={camFocus} onClose={() => { setPanel(null); setCamFocus(null) }} onChanged={setCams} />}

        {panel === 'manage' && admin && project && <aside className="map-panel wide" aria-label={d.manage}>
          <LocationManager me={me} projectId={project} tab={manageTab} setTab={setManageTab} preselect={preselect}
            unlocatedCount={unlocated?.length ?? 0} unlocated={unlocatedList} recs={<RecsPanel projectId={project} rev={rev} onAction={onRec} onClose={() => setPanel(null)} embedded />}
            onPreview={showPreview} onChanged={() => setRev(r => r + 1)} onClose={() => { setPanel(null); showPreview([]) }} />
        </aside>}
      </div>

      {/* Cột phải dành cho điểm đang chọn (hồ sơ 2.2): ngăn chi tiết; nhiều cảm biến cùng vị trí → chọn một */}
      {sideOpen && p && project && <aside className="map-side" aria-label={d.details}>
        {stack && !sel ? <StackList list={stack} d={d} onPick={f => selectFeature(f, false)} onClose={() => setStack(null)} />
          : sel && sel.properties.objectKind === 'POINT'
            ? <PointDetail key={sel.id} f={sel} project={p} d={d} admin={admin} onClose={() => { setSel(null); setStack(null) }}
                onBack={stack ? () => setSel(null) : undefined} onData30={openData30} onOpenPoint={openPointData} onOpenData={openData}
                snapPoint={snapPoint(sel.id)} onPick={selectPointById}
                onCompare={() => { const id = sel.id; setMode('sosanh'); window.setTimeout(() => { setCmpA(id); setCmpB(null); setPanel('compare') }, 0) }} />
            : sel ? <StationPanel f={sel} d={d} tz={p.timezone} onClose={() => setSel(null)} /> : null}
      </aside>}
      </div>
    </div>
  )
}

/** Tên mức theo ngôn ngữ giao diện (nhãn cấp lưu trong quy tắc là tiếng Việt). */
function mucNhan(m: MucDiem, d: Dict): string | null {
  return m === 'do' ? d.lgRed : m === 'cam' ? d.lgOrange : m === 'vang' ? d.lgYellow : null
}

/** Danh sách cảm biến cùng vị trí (lỗ khoan nhiều đầu đo) – xếp nông → sâu; bấm một dòng mở ngăn chi tiết. */
function StackList({ list, d, onPick, onClose }: { list: Feature[]; d: Dict; onPick: (f: Feature) => void; onClose: () => void }) {
  const elev = (v: number | null) => v == null ? '—' : `${v.toLocaleString(isVi(d) ? 'vi-VN' : 'en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 })} m`
  return (
    <div className="md">
      <header className="md-head"><div><div className="md-kind">{d.stackHint}</div>
        <h3 className="md-code">{stackName(list.map(f => f.properties.code))} · {list.length} {d.stackTitle}</h3></div>
        <button type="button" className="icon md-x" aria-label={d.close} title={d.close} onClick={onClose}><Icon name="X" size={18} /></button></header>
      <table className="grid stack-list"><thead><tr><th>{d.code}</th><th className="num">{d.elevation}</th><th>{d.level}</th></tr></thead>
        <tbody>{list.map(f => { const m = mucDiem(f.properties)
          return <tr key={f.id} className="pick" tabIndex={0} onClick={() => onPick(f)} onKeyDown={e => { if (e.key === 'Enter') onPick(f) }}>
            <td className="mono"><i className={'lg ' + m} /> <b>{f.properties.code}</b></td><td className="num">{elev(f.properties.elevation)}</td>
            <td className="small">{f.properties.alarmState === 'ACTIVE' ? f.properties.alarmLabel ?? f.properties.alarmLevel : d.state[f.properties.alarmState ?? 'NOT_CONFIGURED'] ?? ''}</td></tr> })}</tbody></table>
      <p className="small muted">{d.pickHint}</p>
    </div>
  )
}

/**
 * Ngăn chi tiết điểm (hồ sơ giao diện v3 2.2 – trang 21–23): Loại · vị trí, mã lớn, huy hiệu mức «vượt từ …», giá trị lớn + «hh:mm · n phút trước»,
 * thang ngưỡng có vạch Vàng / Cam / Đỏ, đồ thị nhỏ 7 ngày có đường ngưỡng, 4 ô (Cao độ đầu đo · Cột nước = kPa / 9,80665 · Thiết bị · kênh · Số liệu),
 * «Tiếp nhận cảnh báo» khi có hồ sơ chờ tiếp nhận, «Xem dữ liệu» (30 ngày). Phần kỹ thuật cũ (phép đo, vị trí, chiều sâu, camera) ở «Chi tiết kỹ thuật».
 */
function PointDetail({ f, project, d, admin, onClose, onBack, onData30, onOpenPoint, onOpenData, snapPoint, onPick, onCompare }: { f: Feature; project: Project; d: Dict; admin: boolean
  onClose: () => void; onBack?: () => void; onData30: (pointId: string, measurementId: string | null) => void; onOpenPoint: (id: string) => void; onOpenData: (id: string) => void
  snapPoint?: SnapPoint; onPick: (id: string) => void; onCompare: () => void }) {
  const [card, setCard] = useState<PointCardData | null>(null)
  const [error, setError] = useState<unknown>(null)
  const [acking, setAcking] = useState(false)
  const [more, setMore] = useState(false)
  const [now, setNow] = useState(() => Date.now())
  const tz = project.timezone
  const pid = f.properties.pointId!
  const load = useCallback(() => get<PointCardData>(`/api/v1/projects/${project.projectId}/map/points/${pid}/card`).then(c => { setCard(c); setError(null) }, setError), [project.projectId, pid])
  useEffect(() => { void load() }, [load])
  useLive(project.projectId, () => { void load() })
  useEffect(() => { const t = window.setInterval(() => setNow(Date.now()), 30000); return () => window.clearInterval(t) }, [])
  const x = f.properties
  const kind = kindOf(card?.point.pointType ?? '', d)
  const where = card?.point.structureElement || (card && card.point.name !== card.point.code ? card.point.name : '') || ''
  const a = card?.alarm
  const muc: MucDiem = a?.state === 'ACTIVE' ? mucDiem({ alarmState: 'ACTIVE', alarmLevel: a.level }) : mucDiem({ alarmState: a?.state, freshness: card?.freshness.state })
  const unit = card?.unit ?? card?.measurement?.unit ?? ''
  const ago = phutTruoc(card?.measuredAt, now)
  const agoText = ago == null ? '' : ago.don === 'vuaxong' ? d.justNow : `${ago.n} ${ago.don === 'phut' ? d.min : ago.don === 'gio' ? d.hour : d.day} ${d.ago}`
  // Ngưỡng cùng đơn vị với giá trị mới vẽ thang / đường ngưỡng
  const vach = card && (!card.thresholdUnit || card.thresholdUnit === unit) ? card.thresholds : []
  const thang = thangNguong(vach, card?.value)
  const W = 300, H = 72
  const spark = card ? duongNho(card.series, vach, W, H, now - 7 * 86400000, now) : null
  const head = cotNuoc(card?.value, unit)
  const chan = card?.device ? (/^(?:CH|K|KENH|KÊNH)?\s*0*(\d+)$/i.exec(card.device.channel)?.[1] ?? card.device.channel) : null
  const fr = card?.freshness.state
  const ack = async () => {
    if (!a?.episodeId) return
    setAcking(true)
    try { await api.ackAlarm(a.episodeId); await load() } catch (e) { setError(e) } finally { setAcking(false) }
  }
  /** Nhãn vạch thang: số tròn không ghi phần lẻ («Vàng 260»), còn lại theo độ phân giải của đơn vị. */
  const tick = (v: number) => Number.isInteger(v) ? v.toLocaleString(isVi(d) ? 'vi-VN' : 'en-US') : soDo(v, unit)
  const nf = (v: number) => v.toLocaleString(isVi(d) ? 'vi-VN' : 'en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 })
  return (
    <div className="md">
      <header className="md-head">
        <div>
          <div className="md-kind">{kind}{where && <> · {where}</>}</div>
          <h3 className="md-code">{x.code}</h3>
        </div>
        <button type="button" className="icon md-x" aria-label={d.close} title={d.close} onClick={onClose}><Icon name="X" size={18} /></button>
      </header>
      {onBack && <button type="button" className="link small" onClick={onBack}>‹ {d.stackTitle}</button>}
      <ErrorBox error={error} />
      {!card ? <p className="muted">…</p> : <>
        {a?.state === 'ACTIVE'
          ? <span className={'md-badge ' + muc}><Icon name="TriangleAlert" size={14} />{mucNhan(muc, d) ?? a.levelLabel ?? a.level} · {d.since} {ngayGio(a.since, tz)}</span>
          : a?.state === 'CLEARED' ? <span className="md-badge cleared">{d.cleared}</span>
          : <span className={'md-badge ' + muc}>{muc === 'ok' ? d.lgOk : muc === 'mat' ? d.lgLost : d.state[a?.state ?? 'NOT_CONFIGURED'] ?? d.lgNone}</span>}

        <div className="md-val">
          {card.value != null ? <><b>{soDo(card.value, unit)}</b><span className="md-unit">{unit}</span></> : <span className="muted">{d.noValueYet}</span>}
          {card.measuredAt && <span className="md-time">{gioPhut(card.measuredAt, tz)}{agoText && <> · {agoText}</>}</span>}
        </div>

        {thang && <div className="md-scale" aria-label={d.scaleL}>
          <div className="md-bar">
            {thang.segs.map((s, i) => <i key={i} className={'seg ' + s.muc} style={{ left: `${s.x0 * 100}%`, width: `${(s.x1 - s.x0) * 100}%` }} />)}
            {thang.value != null && <b className="md-needle" style={{ left: `${thang.value * 100}%` }} />}
          </div>
          <div className="md-ticks">
            <span style={{ left: '0%' }}>{tick(thang.lo)}</span>
            {thang.marks.map((m, i) => <span key={i} style={{ left: `${m.x * 100}%` }}>{mucNhan(m.muc, d) ?? m.label} {tick(m.limit)}</span>)}
            <span style={{ left: '100%' }}>{tick(thang.hi)}</span>
          </div>
        </div>}

        <div className="md-cap">{d.last7}</div>
        {spark ? <svg className="md-spark" viewBox={`0 0 ${W} ${H}`} preserveAspectRatio="none" role="img" aria-label={d.last7}>
          {spark.lines.map((l, i) => <g key={i}><line x1={0} x2={W} y1={l.y} y2={l.y} className={'thr ' + l.muc} /><text x={W - 2} y={l.y - 3} textAnchor="end" className={'thr-t ' + l.muc}>{mucNhan(l.muc, d) ?? l.label} {tick(l.limit)}</text></g>)}
          <path d={spark.d} className="ln" />
          {spark.last && <circle cx={spark.last.x} cy={spark.last.y} r={2.5} className="dot" />}
        </svg> : <p className="small muted md-nospark">{d.noSeries}</p>}

        <dl className="md-grid">
          <div><dt>{d.tip}</dt><dd>{card.tipElevationM != null ? `${nf(card.tipElevationM)} m` : '—'}</dd></div>
          {head != null && <div><dt>{d.head}</dt><dd>{nf(head)} m</dd></div>}
          <div><dt>{d.device}</dt><dd>{card.device ? `${card.device.model} · ${d.channel} ${chan}` : '—'}</dd></div>
          <div><dt>{d.dataSt}</dt><dd className={fr === 'FRESH' ? 'ok' : fr === 'STALE' ? 'warn' : 'muted'} title={card.freshness.reason}>
            {fr === 'FRESH' ? d.onTime : fr === 'STALE' ? d.late : d.noDataYet}</dd></div>
        </dl>

        <div className="md-actions">
          {a?.episodeId && a.awaitingAck && <button type="button" className="primary" disabled={acking} onClick={() => void ack()}><Icon name="CheckCheck" size={16} />{d.ack}</button>}
          <button type="button" onClick={() => onData30(pid, card.measurement?.measurementId ?? null)}><Icon name="ChartLine" size={16} />{d.openData}</button>
        </div>
        {a?.episodeId && !a.awaitingAck && a.ackedAt && <p className="small muted">{d.acked} · {ngayGio(a.ackedAt, tz)}</p>}
      </>}
      <details className="md-more" onToggle={e => setMore((e.target as HTMLDetailsElement).open)}>
        <summary className="small">{d.more}</summary>
        {more && <PointPanel f={f} project={project} d={d} admin={admin} onOpenPoint={onOpenPoint} onOpenData={onOpenData} snapPoint={snapPoint} onPick={onPick} onCompare={onCompare} />}
      </details>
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

/** Chi tiết kỹ thuật của điểm (phép đo, vị trí, chiều sâu, điểm lân cận, camera) – trong «Chi tiết kỹ thuật» của ngăn chi tiết. */
function PointPanel({ f, project, d, admin, onOpenPoint, onOpenData, snapPoint, onPick, onCompare }: { f: Feature; project: Project; d: Dict; admin: boolean; onOpenPoint: (id: string) => void; onOpenData: (id: string) => void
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
      <header className="md-head"><div><div className="md-kind">{d.stations}</div><h3 className="md-code">{x.code}</h3></div>
        <button type="button" className="icon md-x" aria-label={d.close} title={d.close} onClick={onClose}><Icon name="X" size={18} /></button></header>
      <p className="small muted">{x.name} · {d.stations} · {isVi(d) ? 'mạng logic, không phải tuyến cáp thực' : 'logical network, not actual cable route'}</p>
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
