// Lớp gọi API AitoGSM. Cookie phiên HttpOnly do trình duyệt tự gửi (same-origin);
// mọi thao tác ghi gắn header chống CSRF X-Aito-Csrf: 1 (ICD-06 §6). Quyền thực thi ở server – giao diện chỉ hỗ trợ.

import { docJson, loiTuPhanHoi } from './phanhoi'

export type Role = 'AITOGY_ADMIN' | 'CUSTOMER_VIEWER'
export type Lang = 'vi' | 'en'

export interface Project { projectId: string; customerId: string; code: string; name: string; timezone: string; capabilities: string[]
  description?: string | null; address?: string | null; latitude?: number | null; longitude?: number | null
  /** Tần suất quan trắc của cả dự án (giây) – QĐ 26/11/2026; null = dự án cũ chưa đặt. */
  measureIntervalSeconds?: number | null }
export interface Me { accountId: string; email: string; displayName: string; role: Role; customerId: string | null; preferredLanguage: Lang; projects: Project[]; mfaEnabled: boolean; mfaEnrollmentRequired: boolean; mfaRecoveryCodesLeft: number }
export interface Customer { customerId: string; code: string; name: string; status: string; projectCount: number }
export interface Grant { projectId: string; projectCode: string; projectName: string; effectiveFrom: string }
export interface Account {
  accountId: string; email: string; displayName: string; role: Role; customerId: string | null; customerName: string | null
  preferredLanguage: Lang; status: string; createdAt: string; grants: Grant[]; mfaEnabled: boolean
}
export interface Station { stationId: string; projectId: string; code: string; name: string; status: string }
export interface Channel { channelId: string; channelCode: string; signalKind: string | null }
export type Json = { [k: string]: string | number | boolean | null }
export interface Datalogger {
  dataloggerId: string; manufacturer: string; modelCode: string; serialNumber: string; firmwareVersion: string | null; status: string
  profileCode: string | null; transport: string | null; connectionConfig: Json | null; clockTimezone: string | null
  stationId: string | null; stationCode: string | null; projectId: string | null; channels: Channel[]
}
export interface DeviceProfile { code: string; manufacturer: string; modelCode: string; interfaceType: string; specVersion: string; clockPolicy: string; minCycleSeconds: number | null; approvalStatus: string; sourceDoc: string; notes: string | null }
export interface SourceIdentity { sourceIdentityId: string; displayName: string; status: string; revokedAt: string | null; lastHeartbeatAt: string | null }
export interface IssuedCredential { sourceIdentityId: string; token: string; note: string }
export interface Quantity { quantityId: string; code: string; dimension: string; canonicalUnit: string }
export interface UnitDef { code: string; dimension: string; nameVi: string; nameEn: string }
export interface MeasurementDef { measurementId: string; code: string; quantityCode: string; dimension: string; canonicalUnit: string; pointId: string | null }
export interface OverviewData { projectId: string; projectCode: string; projectName: string; timezone: string; at: string
  devicesOk: number; devicesProblem: number; sensorsOk: number; sensorsLate: number; sensorsNoData: number
  devices: { dataloggerId: string; serial: string; model: string; station: string | null; status: string; detail: string | null; lastHeartbeat: string | null; responseMs: number | null; channels: unknown }[]
  sensors: { measurementId: string; code: string; point: string | null; unit: string; device: string | null; channel: string | null; value: number | null; measuredAt: string | null; status: string }[]
  samples24h?: { received: number; accepted: number; quarantined: number; expected: number } | null }
export interface ThresholdLevelDef { code: string; rank: number; labelVi: string; kind: string; conditions: { comparator: string; limit: number }[]; consecutiveValidCount: number; immediate: boolean; clear: { comparator: string; limit: number } | null; consecutiveClearCount: number; ackMinutes?: number | null
  /** TT1 (R04): N trong M mẫu, thời gian vượt tối thiểu (phút), RATE theo cửa sổ (giờ, số mẫu tối thiểu). */
  windowCount?: number | null; minDurationMinutes?: number | null; rateWindowHours?: number | null; rateMinSamples?: number | null
  /** GD-v3 4.2 – loại RESERVOIR «Theo mực nước hồ»: bảng mực nước hồ (m) → giá trị chuẩn; phép đo mực nước (null = «Mực nước thượng lưu» của đập). */
  reservoirCurve?: { level: number; value: number }[] | null; reservoirMeasurementId?: string | null }
/** GD-v3 4.2 «Leo thang khi quá hạn»: bậc 1 ngay khi mở · bậc 2 quá hạn · bậc 3 quá hạn + 1 giờ; nhắc lại mỗi repeatHours giờ, tối đa repeatMax lần. */
export interface EscalationTier { tier: number; recipients: string | null; channels: string[] }
export interface EscalationPolicy { tiers: EscalationTier[]; repeatHours: number; repeatMax: number }
export interface AlarmRule { ruleId: string; ruleKey: string; revision: number; measurementId: string; measurementCode: string; unit: string; phase: string | null; levels: ThresholdLevelDef[]; status: string; effectiveFrom: string; effectiveTo: string | null; createdBy: string; createdAt: string; sourceDocument: string | null; note: string | null; revokedReason: string | null; approvedBy?: string | null; approvedAt?: string | null; escalation?: EscalationPolicy | null }
export interface AlarmItem { episodeId: string; measurementId: string; measurementCode: string; pointCode: string | null; pointName: string | null; pointId: string | null; status: string; levelRank: number; level: string; levelLabel: string; value: number | null; limit: number | null; unit: string; peak: number | null; openedAt: string; detectedAt: string; lastMeasuredAt: string; lastReceivedAt: string; clearedAt: string | null; read: boolean; freshness: string
  // GD-2 (hồ sơ giao diện v3 – 2.1, 4.1): xử lý hồ sơ
  projectId: string; projectName: string | null; levelSince: string | null; ackDueAt: string | null; awaitingAck: boolean; tier: number; ackedAt: string | null; ackedBy: string | null
  closedAt: string | null; closedBy: string | null; closeResult: string | null; closeCause: string | null; closeOverride: string | null; fieldCheckCount: number
  /** GD-v3 4.1: số lần vượt lặp lại trong hồ sơ */ repeatCount?: number }
export interface AlarmStateItem { measurementId: string; measurementCode: string; pointId: string | null; state: string; level: string | null; levelLabel: string | null; episodeId: string | null; lastMeasuredAt: string | null; freshness: string; reason: string | null; rank: number }
export interface AlarmDetailData { alarm: AlarmItem; rule: { ruleId: string; revision: number; unit: string; levels: ThresholdLevelDef[]; effectiveFrom: string; effectiveTo: string | null; status: string; sourceDocument: string | null
    escalation?: EscalationPolicy | null }
  /** GD-v3 4.1: cơ chế an toàn đập liên quan (mã) */ mechanism?: string | null
  photos?: { attachmentId: string; checkId: string; fileName: string; contentType: string; at: string }[]
  transitions: { seq: number; fromLevel: string | null; toLevel: string | null; changedAt: string; detectedAt: string; value: number | null; limit: number | null; ruleRevision: number }[]
  evaluations: { measuredAt: string; receivedAt: string; value: number | null; unit: string | null; quality: string; state: string; level: string | null; limit: number | null; historicalOnly: boolean; ruleRevision: number; reason: string }[]
  fieldChecks: { checkId: string; checkedAt: string; handheldValue: number | null; unit: string | null; note: string; createdBy: string | null; createdAt: string }[] }
export interface AnalysisSegment { segmentId: string; startUtc: string; endUtc: string; count: number; included: number; excluded: number
  stats: { n: number; median: number; mad: number; q1: number; q3: number; iqr: number; min: number; max: number } | null
  trend: { slopePerDay: number; unit: string; pairs: number; spanDays: number; exceedsRepeatability: boolean | null; label: string | null } | { error: string } | null
  mannKendall: { status: string; s: number | null; z: number | null; pValue: number | null; reason: string } | null }
export interface AnomalyCaseItem { caseId: string; runId: string; measurementId: string; kind: string; onsetAt: string; endAt: string | null; magnitude: number | null; method: string; confidence: string; classification: string; reviewReason: string | null; reviewedAt: string | null }
export interface AnalysisRunData { runId: string; measurementId: string; measurementCode: string; from: string; to: string; dataCutoff: string; methodVersion: string; status: string; createdAt: string; inputFingerprint: string
  result: { source: string; unit: string; truncated: boolean; expectedSeconds: number; pointCount: number; includedCount: number; completeness: number | null; expectedCount: number
    qualityCounts: Record<string, number>; flagCounts: Record<string, number>; segments: AnalysisSegment[]; gaps: { from: string; to: string; missing: number }[]; caseCount: number; note: string }
  cases: AnomalyCaseItem[]
  /** GD-v3 3.3: phân loại kỹ sư đã chọn tay cho phiên (null = chưa chọn). classification: LOI_THIET_BI | DAO_DONG_BINH_THUONG | CAN_XAC_MINH | UNG_XU_THAT */
  conclusion?: AnalysisConclusion | null }
export interface AnalysisConclusion { classification: string; chosenBy: string; chosenByName: string | null; chosenAt: string; note: string | null; suggestedText: string | null }
export interface ReportTemplate { code: string; title: string; titleEn?: string; periodType?: string; formats: string[]; sections: { id: string; title: string; titleEn?: string; required: boolean; default: boolean }[] }
export type ReportBlock =
  | { type: 'p'; text: string; kind: string }
  | { type: 'kv'; rows: { key: string; value: string }[] }
  | { type: 'table'; title: string | null; columns: string[]; rows: (string | number | null)[][]; numeric: number[]; note: string | null }
  | { type: 'chart'; title: string; unit: string; seriesLabel: string; points: { t: string; v: number | null }[]; note: string | null; extra?: { label: string; points: { t: string; v: number | null }[]; dashed: boolean }[] }
export interface ReportDoc { template: string; templateTitle: string; projectCode: string; projectName: string; customerName: string | null
  period: { type: string; startLocal: string; endLocalExclusive: string; startUtc: string; endUtc: string; cutoffUtc: string; complete: boolean; label: string; timeZone: string }
  dataAsOf: string; generatedAt: string; level: string; sections: { id: string; title: string; status: string; blocks: ReportBlock[] }[]; warnings: string[] }
export interface MntTarget { kind: string; id: string; label: string; serial: string | null; point: string | null }
export interface MntMeasure { at: string | null; item: string; value: number | null; unit: string | null; source: string | null; quality: string | null; note: string | null }
export interface MntWorkOrder { workOrderId: string; projectId: string; code: string; targetKind: string; targetId: string | null; targetLabel: string; targetSerial: string | null
  sourceKind: string | null; sourceId: string | null; planId: string | null; category: string; priority: string; reason: string; dueAt: string | null; actualFrom: string | null; actualTo: string | null
  status: string; assignee: string | null; actions: string | null; result: string | null; cancelReason: string | null; firmwareBefore: string | null; firmwareAfter: string | null; version: number
  createdAt: string; updatedAt: string; before: MntMeasure[] | null; after: MntMeasure[] | null; checklist: { code: string; label: string; response: string | null; remarks: string | null }[] | null
  impact: { suspectFrom: string | null; suspectTo: string | null; downtimeFrom: string | null; downtimeTo: string | null; scope: string | null; zeroBaselineCalibration: string | null; needRecalculation: boolean; notes: string | null } | null
  returnToService: { outcome: string; restrictions: string | null; checks: string[]; assessor: string | null; assessedAt: string | null } | null }
export interface QuickZ8AiResult { dataloggerId: string; stationId: string; stationCode: string; sourceIdentityId: string; newToken: string | null; channels: { channel: number; measurementCode: string; status: string }[]; steps: string[] }
export interface SignalLink { signalSourceId: string; sourceIdentityId: string; kind: string; measurementId: string | null; measurementCode: string | null; channelId: string | null; channelCode: string | null; dataloggerSerial: string | null; effectiveFrom: string | null; effectiveTo: string | null; revision: number | null }
export interface CollectorHealth { sourceIdentityId: string; reportedAt: string | null; receivedAt: string | null; collectorVersion: string | null; snapshot: Record<string, unknown> | null; recentDiagnostics: { occurredAt: string; code: string; deviceSerial: string | null }[]; unregisteredDevices: { manufacturer: string; serialNumber: string; lastSeenAt: string; seenCount: number }[]; clock?: ClockStatus }
/** Đồng hồ (QĐ 25/11): skew = giờ trên heartbeat − giờ máy chủ nhận; pcOffset = máy tính bộ thu lệch (đã tự hiệu chỉnh khi corrected). */
export interface ClockStatus { state: 'OK' | 'WARN' | 'BAD' | 'UNKNOWN'; timestampSkewMs: number | null; pcOffsetMs: number | null; corrected: boolean }
export interface DataMeasurement { measurementId: string; code: string; quantityCode: string; dimension: string; canonicalUnit: string; pointId: string | null; pointCode: string | null; pointName: string | null; acceptedSamples: number; quarantinedSamples: number; lastMeasuredAt: string | null; role?: 'OUTPUT' | 'INPUT' | 'RAW' 
  /** Đại lượng theo bảng thuật ngữ (đã chọn hoặc tự gán theo loại). */ quantityTerm?: string | null; quantityTermVi?: string | null; quantityTermEn?: string | null }
export interface Reading { sampleId: string; sourceSampleId: string; measuredAt: string; serverReceivedAt: string; kind: string; number: number | null; text: string | null; boolean: boolean | null; unit: string; timestampQuality: string; qualitySource: string | null; mappingRevision: number | null }
export interface Readings { measurementId: string; timezone: string; resolution: string; from: string; to: string; total: number; truncated: boolean; rows: Reading[] }
export interface DataLog { from: string; to: string; postgresAccepted: number; clickHouseRows: number | null; clickHouseError: string | null
  batches: { batchId: string; sourceName: string; acceptedAt: string; sampleCount: number; status: string }[]
  quarantined: { measuredAt: string; serverReceivedAt: string; measurementCode: string; sourceSampleId: string; reasonCode: string | null }[]
  artifacts: { artifactId: string; receivedAt: string; adapter: string; deviceSerial: string | null; sizeBytes: number; parseStatus: string; parseNote: string | null }[] }
export interface MethodInfo { code: string; sensorGroup: string; description: string; requiredCoefficients: string[]; optionalCoefficients: string[]; outputs: string[]; source: string
  version: string; formulaIds: string[] | null; inputKind: 'FREQUENCY' | 'CURRENT' | 'VOLTAGE' | 'RESISTANCE'; requiresZero: boolean; coefficientDimensions: Record<string, string> | null
  aliasOf: string | null; supportsBarometric: boolean; supportsZeroPolicy: boolean; temperatureCoefficient: string }
export interface SensorProfile { code: string; manufacturer: string; modelCode: string; sensorGroup: string; allowedMethods: string[]; sourceDoc: string; verificationLevel: number; status: string; notes: string | null }
export interface Sensor { sensorId: string; manufacturer: string; modelCode: string; serialNumber: string; status: string; sensorProfileCode: string | null; pointId: string | null; pointCode: string | null; projectId: string | null }
export interface Approvable { status: string; createdBy: string; approvedBy: string | null; note: string | null; effectiveFrom: string; effectiveTo: string | null }
export interface CalibrationV extends Approvable { calibrationId: string; sensorId: string; certificateNo: string; coefficients: Record<string, number>; outputUnit: string; approvedAt: string | null; certificateFileName: string | null; certificateSha256: string | null; coefficientUnits?: Record<string, string> | null }
export interface ZeroV extends Approvable { zeroId: string; sensorId: string; r0Digit: number; t0Celsius: number | null; readAt: string; method: string; approvedAt: string | null
  zeroKind: string; barometerAtZero: number | null; barometerUnit: string | null }
export interface BaselineV extends Approvable { baselineId: string; measurementId: string; value: number; unit: string; periodFrom: string; periodTo: string; method: string }
export interface FormulaParams { output: string; temperatureCorrection: boolean; waterFactorMPerKPa?: number | null; sensorElevationM?: number | null; relativeLevel?: boolean
  digitScale?: number | null; zeroPolicy?: string | null; barometricMode?: string | null; barometerFactor?: number | null; barometerMeasurementId?: string | null
  waterDensityKgM3?: number | null; gravityMS2?: number | null; elevationSource?: string | null; loopFaultLowMa?: number | null; loopFaultHighMa?: number | null }
export interface FormulaV extends Approvable { formulaId: string; outputMeasurementId: string; outputCode: string; sensorId: string; sensorSerial: string; method: string; frequencyMeasurementId: string; temperatureMeasurementId: string | null; parameters: FormulaParams; revision: number; approvedAt: string | null }
export interface CalcRun { runId: string; formulaId: string; kind: string; fromTime: string | null; toTime: string | null; startedAt: string; finishedAt: string | null; status: string; inputCount: number; resultCount: number; unavailableCount: number; engineVersion: string; requestedBy: string | null; reason: string | null; error: string | null }
export interface EngReading { measuredAt: string; value: number | null; unit: string; quality: string; reason: string | null; runId: string; method: string; computedAt: string; versions: number
  /** Số đo gốc đầu vào (mA, Hz, °C…) của kết quả này. */
  inputs?: { value: number | null; unit: string }[] }
export interface EngReadings { measurementId: string; timezone: string; from: string; to: string; rows: EngReading[] }
export interface PointSummary { pointId: string; code: string; name: string; pointType: string; structureElement: string | null; status: string; currentSensors: number; measurements: number; lastMeasuredAt: string | null }
export interface InstallationRow { installationVersionId: string; sensorId: string; sensorSerial: string; sensorModel: string; sensorProfileCode: string | null; elementId: string | null; elementCode: string | null; effectiveFrom: string; effectiveTo: string | null; changeReason: string; current: boolean; certificateNo: string | null }
export interface PointMeasurement { measurementId: string; code: string; quantityCode: string; dimension: string; unit: string; acceptedSamples: number; lastMeasuredAt: string | null; hasApprovedFormula: boolean }
export interface PointDetail { point: PointSummary; installations: InstallationRow[]; measurements: PointMeasurement[] }
export interface IssuedPassword { accountId: string; email: string; temporaryPassword: string; note: string }

export class ApiError extends Error {
  readonly status: number
  readonly code: string
  readonly violations: string[]
  readonly correlationId?: string
  constructor(status: number, code: string, message: string, violations: string[] = [], correlationId?: string) {
    super(message)
    this.status = status; this.code = code; this.violations = violations; this.correlationId = correlationId
  }
}

async function call<T>(method: string, url: string, body?: unknown): Promise<T> {
  const headers: Record<string, string> = { Accept: 'application/json' }
  if (method !== 'GET') headers['X-Aito-Csrf'] = '1'
  if (body !== undefined) headers['Content-Type'] = 'application/json'
  let res: Response
  try {
    res = await fetch(url, { method, headers, credentials: 'same-origin', body: body === undefined ? undefined : JSON.stringify(body) })
  } catch {
    throw new ApiError(0, 'NETWORK', 'network')
  }
  if (res.status === 204) return undefined as T
  const text = await res.text()
  const data = docJson(text) // RS-18: trang lỗi HTML của Nginx (413/502/504) không làm ném SyntaxError
  if (!res.ok) throw apiErrorOf(res, data)
  if (text && data === undefined) throw new ApiError(res.status, 'BAD_RESPONSE', 'Phản hồi không phải JSON') // i18n-bo-qua: thông điệp kỹ thuật
  return data as T
}

function apiErrorOf(res: Response, data: unknown): ApiError {
  const l = loiTuPhanHoi(res.status, res.statusText, data)
  return new ApiError(l.status, l.code, l.detail, l.violations, l.correlationId)
}

// GIS – quản lý vị trí (AITOGY). Dữ liệu trả về theo API GIS-W1 (BanDo/GisEndpoints.cs).
export interface CrsInfo { code: string; name: string; datum: string | null; geographic: boolean; transformable: boolean; reason: string | null; kind: string }
export interface GeometryV {
  geometryId: string; objectKind: 'POINT' | 'STATION'; objectId: string; geometryStatus: 'DESIGN' | 'AS_BUILT'; sourceCrs: string; sourceEast: number; sourceNorth: number
  elevation: number | null; elevationType: string | null; verticalDatum: string | null; accuracyM: number | null; surveyMethod: string; evidenceId: string
  sourceDate: string | null; horizontalDatum: string | null; lon: number | null; lat: number | null; transformNote: string | null; transformRevision: string | null
  effectiveFrom: string; effectiveTo: string | null; recordedAt: string; revision: number; status: 'DRAFT' | 'APPROVED' | 'REJECTED'
  createdBy: string; approvedBy: string | null; approvedAt: string | null; note: string | null; importBatchId: string | null
}
export interface NewGeometry {
  objectKind: 'POINT' | 'STATION'; objectId: string; kind: 'DESIGN' | 'AS_BUILT'; sourceCrs: string; east: number; north: number; elevation: number | null
  elevationType: string | null; verticalDatum: string | null; accuracyM: number | null; method: string; sourceDoc: string; sourceDate: string | null; effectiveFrom: string; note: string | null
}
export interface ImportRow { line: number; code: string | null; objectKind: string; objectId: string | null; east: number; north: number; elevation: number | null; accuracyM: number | null; lon: number | null; lat: number | null; transformNote: string | null; status: 'OK' | 'ERROR'; errors: string[] }
export interface ImportBatch { batchId: string; format: string; fileName: string; sha256: string; status: string; rowCount: number; errorCount: number; preview: { rows: ImportRow[] } }

/** Gọi API tổng quát (GET/POST) cho các màn hình có kiểu dữ liệu riêng (GIS phân tích). */
export const http = {
  get: <T,>(url: string) => call<T>('GET', url),
  post: <T,>(url: string, body?: unknown) => call<T>('POST', url, body),
  put: <T,>(url: string, body?: unknown) => call<T>('PUT', url, body),
  patch: <T,>(url: string, body?: unknown) => call<T>('PATCH', url, body),
  del: <T,>(url: string) => call<T>('DELETE', url),
  /** Tải tệp multipart (ảnh / PDF) – trả JSON. */
  upload: async <T,>(url: string, file: File): Promise<T> => {
    const form = new FormData(); form.append('file', file)
    const res = await fetch(url, { method: 'POST', credentials: 'same-origin', headers: { 'X-Aito-Csrf': '1' }, body: form })
    const d = await res.json().catch(() => ({}))
    if (!res.ok) throw new ApiError(res.status, d?.code ?? `HTTP_${res.status}`, d?.detail ?? res.statusText, d?.violations ?? [])
    return d as T
  },
}


// ---------- Thiết lập theo cảm biến (QĐ 24/11/2026)
export interface LibMethodField { name: string; required: boolean; unit: string }
export interface LibMethod { code: string; name: string; formula: string; requiresZero: boolean; temperatureCoefficient: string; fields: LibMethodField[]
  /** Hãng của công thức (GEOKON/ACE/GEOSITER/GINTEC) – null: công thức chung (nhóm "Khác"). */
  brand?: string | null }
/** Hãng → Model (QĐ 25/11/2026): loại cảm biến dùng được, công thức của hãng, đơn vị mặc định theo phiếu, bộ hệ số theo dải đo. */
export interface LibBrandModel { code: string; nameVi: string; sensorTypes: string[]; methods: string[]; defaultUnit: string; noteVi?: string | null
  presets: { labelVi: string; coefficients: Record<string, number> }[] }
export interface LibBrand { code: string; nameVi: string; models: LibBrandModel[] }
export interface LibSensorType { code: string; nameVi: string; group: string; extras?: string | null; signals: { code: string; labelVi: string; kind: string; withTemperature: boolean; role?: string }[]
  /** extraFields: ô thêm của đại lượng mực nước (PU_KPA đơn vị áp lực theo phiếu, H cao độ đặt đầu đo) – trừ công thức nativeMethods (GINTEC XTP). */
  quantities: { code: string; labelVi: string; units: string[]; ranges: number[][]; onlyMethods?: string[] | null; nativeMethods?: string[] | null
    extraFields?: LibMethodField[] | null }[]; methods: LibMethod[]
  /** Thuật ngữ đại lượng gợi ý theo loại + tự gán (tn.docx 04/12/2026). */
  suggestTerms?: string[]; defaultTerm?: string | null }
export interface LibDataloggerType { profileCode: string; nameVi: string; manufacturer: string; model: string; defaultChannels: number; channelKind: string; ready: boolean; notReadyReason: string | null }
export interface SetupLibraryData { sensorTypes: LibSensorType[]; dataloggerTypes: LibDataloggerType[]; brands: LibBrand[]
  /** Đơn vị áp lực theo phiếu → kPa (ô PU_KPA). */
  pressureUnits: { unit: string; kpa: number }[]
  /** Bộ thuật ngữ đại lượng đã duyệt (27 cặp vi/en). */
  quantityTerms?: { code: string; vi: string; en: string }[] }
export interface SetupChannelRaw { measurementId: string; code: string; dimension: string; value: number | null; unit: string | null; at: string | null; sensorId: string | null }
export interface SetupChannel { channelId: string; code: string; kind: string | null; raw: SetupChannelRaw[]; pointId: string | null; signalCode: string | null; legacy: boolean }
export interface SetupSignal { code: string; label: string; channelId: string; channelCode: string; outputMeasurementId: string; outputCode: string; value: number | null; unit: string
  quality: string | null; reason: string | null; at: string | null; raw: number | null; rawUnit: string | null; temperature: number | null
  coefficients: Record<string, number>; zeroR0: number | null; zeroT0: number | null; direction: string | null; yellow: number | null; orange: number | null; red: number | null }
export interface SetupSensor { pointId: string; sensorId: string; name: string; type: string; typeName: string; serial: string; quantity: string; method: string
  rangeMin: number | null; rangeMax: number | null; unit: string; lat: number | null; lon: number | null; elevation: number | null; quantityTerm?: string | null; signals: SetupSignal[] }
export interface SetupDatalogger { dataloggerId: string; profileCode: string | null; typeName: string; manufacturer: string; model: string; serial: string; station: string | null
  ready: boolean; channels: SetupChannel[]; sensors: SetupSensor[]; transport?: string | null; connection?: Record<string, unknown> | null; clockTimezone?: string | null }
export interface SignalInputBody { code: string; channelId?: string | null; coefficients?: Record<string, number>; zeroR0?: number | null; zeroT0?: number | null
  direction?: string; yellow?: number | null; orange?: number | null; red?: number | null }
export interface InstallBody { name: string; sensorType: string; quantity: string; unit: string; method: string; serial: string; rangeMin: number | null; rangeMax: number | null
  lat: number | null; lon: number | null; elevation: number | null; signals: SignalInputBody[] }
export interface PreviewRow { code: string; raw: number | null; rawUnit: string | null; temperature: number | null; digit: number | null; value: number | null; unit: string
  quality: string; reason: string | null; inRange: boolean | null; at: string | null }


// ---------- Thùng rác & sửa (QĐ 24/11/2026)
export type TrashKind = 'CUSTOMER' | 'PROJECT' | 'ACCOUNT' | 'DATALOGGER' | 'SENSOR' | 'CHANNEL' | 'GATEWAY' | 'WORK_ORDER' | 'MAINTENANCE_PLAN' | 'ANALYSIS_RUN' | 'DRAWING'
export interface TrashEntry { trashId: string; projectId: string | null; kind: TrashKind; objectId: string; label: string; deletedAt: string; deletedBy: string; purgeAfter: string; children: number }
export interface HistoryEntry { at: string; actor: string; action: string; detail: Record<string, unknown> | null }


// ---------- Gateway WECON H-AG (R03)
export interface GwProfile { id: string; network: string; protocol: string; priority: number; enabled: boolean }
/** USR-M300: không có danh sách đường truyền (thiết bị tự chuyển Ethernet ↔ 4G), đo xong gửi luôn. */
export interface GatewayConfigView { pollSeconds: number; publishSeconds: number; heartbeatSeconds: number; profiles: GwProfile[]; aceMeasureTimeoutMs?: number; aceGapMs?: number }
export interface GatewayRow { gatewayId: string; code: string; name: string; model: string; stationCode: string; status: string; configVersion: number
  lastSeenAt: string | null; lastNetwork: string | null; lastTransport: string | null; config: GatewayConfigView
  devices: { dataloggerId: string; serialNumber: string; connection: Record<string, unknown> | null }[]; health: Record<string, unknown> | null; mqttUser: string }
export interface ConnectionBody { via: 'COLLECTOR' | 'WECON'; gatewayId?: string | null; port?: string; slaveId?: number; baudRate?: number; parity?: string; stopBits?: number
  sourceIdentityId?: string | null; machineId?: string | null
  /** Đại lượng lấy về (datalogger dây rung): mặc định chỉ frequency + temperature. */
  dimensions?: string[] | null
  /** Chu kỳ đo (giây) – đo đúng mốc tròn theo giờ dự án (QĐ 25/11). Bỏ trống = giữ như cũ (mặc định 60). */
  pollSeconds?: number | null }
/**
 * Thiết bị máy thu thập tự dò thấy (QĐ 24/11 điểm 4; QĐ 25/11 bỏ mã kết nối). machineId = máy tự đăng ký; projectCode = dự án máy đang thuộc (null = chưa gán).
 * lost = datalogger của dự án đang xem chưa có cổng (NO_PORT) hoặc đang mất cổng trên máy này → gợi ý "Gán vào …".
 */
export interface Discovery { machineId: string; collectorName: string; projectCode: string | null; port: string; baudRate: number; parity: string; stopBits: number; unitId: number
  kind: string; profileCode: string | null; machineIdRegister: number; firmware: number | null; seenAt: string | null; reportedAt: string
  lost: { dataloggerId: string; serial: string; port: string | null; code: string | null }[] }

// Truyền dữ liệu về cơ quan quản lý (TT 17/2021 Phụ lục III; TT 64/2025) – chỉ AITOGY
export interface TransferItemBody { measurementId: string; stationCode: string; parameterCode: string; unit: string }
export interface TransferBody { name: string; agency: string; protocol: string; format: string; provinceCode: string; facilityCode: string
  host: string | null; port: number | null; remotePath: string | null; url: string | null; authMode: string | null; username: string | null
  secret: string | null; emailTo: string | null; separator: string; intervalMinutes: number; enabled: boolean; items: TransferItemBody[] }
export interface TransferRow extends Omit<TransferBody, 'secret' | 'items'> { destinationId: string; hasSecret: boolean; secret: string | null; sentUntil: string
  lastRunAt: string | null; lastSuccessAt: string | null; lastError: string | null; gap12h: boolean; items: (TransferItemBody & { sensor: string })[] }
// Thiết lập dự án một luồng (QĐ 26/11/2026): Dự án → Datalogger → Truyền tin → Cảm biến → Xem lại & Lưu (một giao dịch)
export interface PlanSignalBody { code: string; channel: string | null; coefficients: Record<string, number> | null; zeroR0: number | null; zeroT0: number | null
  direction: string | null; yellow: number | null; orange: number | null; red: number | null; check?: PlanSheetCheck | null }
/** Bảng Check theo phiếu hiệu chuẩn (29/11/2026). Rows: giá trị trên phiếu + số đọc; máy chủ tự tính lại khi lưu. */
export interface PlanSheetCheck { readingUnit: string; basis: string; factoryZero: number | null; rows: { expected: number; reading: number }[]; skipReason: string | null
  /** Hệ số in trên phiếu chỉ dùng để Check (vd. C của đa thức). */
  sheetOnly?: Record<string, number> | null }
export interface SheetRowResult { expected: number; reading: number; readingHz: number; computed: number | null; diffPctFs: number | null; verdict: string }
export interface SheetCheckResult { verdict: 'PASS' | 'WARN' | 'FAIL'; maxDiffPctFs: number | null; diagnosis: string | null; rows: SheetRowResult[]; factoryZeroDigit: number | null
  basis: string; passPct: number; warnPct: number }
export interface StoredSheetCheck { pointId: string; signalCode: string; method: string; verdict: string; maxDiffPctFs: number | null; diagnosis: string | null; skipReason: string | null
  readingUnit: string; basis: string; factoryZero: number | null; at: string; coefficients: Record<string, number>; rows: SheetRowResult[] }
export interface PlanSensorBody { pointId: string | null; name: string; serial: string | null; sensorType: string; quantity: string; unit: string; method: string
  rangeMin: number | null; rangeMax: number | null; lat: number | null; lon: number | null; elevation: number | null; signals: PlanSignalBody[]; transferParameter: string | null
  quantityTerm?: string | null }
export interface PlanConnectionBody { kind: 'USR_M300' | 'USR_M100' | 'COLLECTOR'; gatewayKey: string | null; port: string | null; slaveId: number | null; baudRate: number | null
  parity: string | null; stopBits: number | null; machineId: string | null
  /** Z-8AI qua Ethernet (Z-KEY / bộ chuyển Modbus TCP): địa chỉ + cổng TCP. */
  host?: string | null; tcpPort?: number | null
  /** Thiết bị tự gửi TCP (VW-RTU, DCT20S): cổng nhận trên máy thu thập + múi giờ đồng hồ thiết bị. */
  listenPort?: number | null; clockTimezone?: string | null }
/** Máy thu thập đã tự đăng ký (chưa gán hoặc thuộc dự án). */
export interface ConnLink { kind: string; name: string | null; state: 'ONLINE' | 'OFFLINE' | 'NONE'; reason: string; lastSeenAt: string | null; model?: string | null }
export interface ConnSensor { pointId: string; name: string; state: 'OK' | 'LATE' | 'SUSPECT' | 'RAW_ONLY' | 'NO_DATA'; reason: string; value: number | null; unit: string | null; at: string | null }
export interface ConnDatalogger { dataloggerId: string; model: string; serial: string; link: ConnLink; state: 'ONLINE' | 'WAITING' | 'ERROR' | 'OFFLINE'; reason: string
  heartbeatAt: string | null; pollSeconds: number; sensors: ConnSensor[] }
export interface ConnCheck { at: string; state: 'OK' | 'WAITING' | 'PROBLEM'; summary: string; dataloggers: ConnDatalogger[] }
/** Máy thu thập (một máy – nhiều dự án, 28/11/2026): assigned = đã phục vụ dự án này; projects = mọi dự án máy đang phục vụ. */
export interface CollectorMachine { machineId: string; hostname: string; lastSeenAt: string; collectorVersion: string | null; assigned: boolean; projects?: string[]; identities?: string[] }
export interface PlanBody {
  project: { projectId: string | null; customerId: string | null; newCustomerName: string | null; name: string; code: string | null; timezone: string; description: string | null
    address: string | null; latitude: number | null; longitude: number | null; measureIntervalSeconds: number
    /** Chỉ dự án mới: mọi thiết lập hiệu lực từ ngày này (nhập số liệu cũ, lùi ≤ 13 tháng) – QĐ 27/11/2026. */
    effectiveFrom?: string | null }
  transfer: { agency: string; protocol: string; format: string; provinceCode: string; facilityCode: string; stationCode: string; host: string | null; port: number | null
    remotePath: string | null; url: string | null; authMode: string | null; username: string | null; secret: string | null; emailTo: string | null; separator: string | null } | null
  gateways: { key: string; gatewayId: string | null; name: string; model?: string }[]
  dataloggers: { dataloggerId: string | null; profileCode: string; serial: string; connection: PlanConnectionBody | null; sensors: PlanSensorBody[] }[]
}
/** Tổng quan mọi dự án được xem (cột phải của Bản đồ – QĐ 26/11/2026). */
export interface OverviewSummary { at: string; projects: number; sensors: number; sensorsAlarm: number; projectsAlarm: number
  alarmProjects: { projectId: string; code: string; name: string; active: number; levelRank: number; level: string; levelLabel: string }[]
  alarmSensors: { projectId: string; projectCode: string; measurementId: string; code: string; pointId: string | null; pointCode: string | null; levelRank: number
    level: string; levelLabel: string; value: number | null; unit: string; lastMeasuredAt: string; read: boolean }[] }
/** Tổng quan nhẹ (giai đoạn C, 15/12/2026) – đọc bảng giá trị hiện thời. */
/** Trạng thái dự án tính ở máy chủ (B3, R04): ALARM > OFFLINE > STALE > NO_DATA > NORMAL. */
export type ProjectStatusCode = 'ALARM' | 'OFFLINE' | 'STALE' | 'AWAITING_ASSIGNMENT' | 'NOT_CONFIGURED' | 'NO_DATA' | 'NORMAL'
export interface OverviewHealth { serverTimeUtc: string; projects: { projectId: string; code: string; name: string; intervalSeconds: number | null; sensors: number; fresh: number; stale: number
  status: ProjectStatusCode; unassignedChannels?: number; statusLabel: string; statusLabelEn: string; statusOrder: number; alarmLevel: string | null; alarmRank: number | null
  lastMeasuredAtUtc: string | null; gateways: number; gatewaysOffline: number; collectors: number; collectorsOffline: number
  /** GD-v3 2.1 */ timezone?: string; alarmSensors?: number; sensorsWithRule?: number; gatewayModels?: string[] }[] }
export interface ManualItem { measurementId: string; code: string; pointId: string; pointCode: string; pointName: string; pointType: string; role: string; unit: string
  last: { atUtc: string; local: string; value: number } | null }
export interface ManualSheet { timezone: string; nowLocal: string; items: ManualItem[]; epochs: { atUtc: string; local: string; count: number }[] }
export interface ManualSheetAt { atUtc: string; values: { measurementId: string; value: number }[]; previous: { measurementId: string; value: number; atUtc: string; local: string }[] }
export interface ManualSheetSaved { atUtc: string; rows?: { measurementId: string; status: 'NEW' | 'SAME' | 'CHANGE'; old: number | null; value: number }[]
  added: number; changed: number; unchanged: number; problems?: string[] }
export interface ConnectInfo { baseUrl: string; mqtt: { url: string; host: string | null; port: number | null; tls: string; topicRoot: string }
  endpoints: { name: string; method: string; path: string; auth: string }[] }
export interface ConnectDevice { kind: 'GATEWAY' | 'COLLECTOR'; id: string; code: string; name: string; model: string; projectId: string | null; projects: string[]
  lastSeenAtUtc: string | null; online: boolean; loggerAnswering?: boolean; mqttOnline?: boolean; mqttConnectedAtUtc?: string | null; mqttDisconnectedAtUtc?: string | null
  network: string | null; transport: string | null; dataloggers: number | null; version: string | null
  discovery?: { at: string; error?: string; found?: { port: string; id: number; declared: boolean; serial: string | null; deviceTime: string | null }[]; missing?: { port: string; id: number; serial: string }[] } | null }
export interface TransferLibrary { provinces: { name: string; code: string }[]; stations: { station: string; parameter: string; label: string }[]; formats: string[]; protocols: string[] }
export interface TransferCandidate { measurementId: string; sensor: string; pointName: string | null; dimension: string; unit: string }
export interface TransferLogRow { startedAt: string; kind: string; status: string; records: number; periodFrom: string | null; periodTo: string | null; files: string | null; error: string | null }

// Trang Dữ liệu (tái cấu trúc 25/11): chuỗi mới nhất trước, gộp Giờ/Ngày/Tuần, so sánh ≤ 4 cảm biến
export type SeriesRes = 'RAW' | 'HOUR' | 'DAY' | 'WEEK'
export interface SeriesColumn { measurementId: string; label: string; unit: string; engineering: boolean; atMarkSeconds?: number | null
  /** GD-v3 3.2: chu kỳ đo theo lịch (giây) – sinh dòng «Thiếu số liệu»; nguồn «model · kênh» */ cycleSeconds?: number | null; source?: string | null }
export interface SeriesCell { avg: number | null; min: number | null; max: number | null; n: number; bad: number; quality: string | null; inputs: { value: number | null; unit: string }[] | null
  /** GD-5 (3.2) «Xem xét từng số»: ACCEPTED | REJECTED | NOTE */ review?: string | null; reviewNote?: string | null
  /** GD-v3 3.2: lý do nghi vấn */ reason?: string | null }
export interface SeriesPage { timezone: string; resolution: SeriesRes; columns: SeriesColumn[]; rows: { t: string; cells: (SeriesCell | null)[] }[]; nextBefore: string | null }
export interface SeriesSummary { measurementId: string; label: string; unit: string; engineering: boolean; n: number; bad: number; min: number | null; max: number | null
  avg: number | null; first: number | null; firstAt: string | null; last: number | null; lastAt: string | null
  /** GD-v3 3.1: nghi vấn · số mốc theo lịch đo · mốc thiếu · chu kỳ đo (giây) */ suspect?: number; expected?: number; missing?: number; cycleSeconds?: number | null }

/** GD-4 (5.2): bản thiết lập chờ duyệt. status: PENDING | APPROVED | REJECTED */
export interface SetupChange { changeId: string; summary: string; status: string; createdBy: string; createdByName: string | null; createdAt: string
  decidedBy: string | null; decidedByName: string | null; decidedAt: string | null; rejectReason: string | null; canApprove: boolean }
/** GD-v3 3.3: bản nháp báo cáo – trình tự ký Lập › Kiểm tra › Phê duyệt. status: DRAFT (Lập) | PENDING (chờ kiểm tra) | CHECKED (chờ phê duyệt) | APPROVED | REJECTED */
export interface ReportDraft { draftId: string; title: string; periodLabel: string; format: string; status: string; createdBy: string; createdByName: string | null; createdAt: string
  approvedBy: string | null; approvedByName: string | null; approvedAt: string | null; rejectReason: string | null; canApprove: boolean
  checkedBy?: string | null; checkedByName?: string | null; checkedAt?: string | null; canSubmit?: boolean; canCheck?: boolean; canReject?: boolean; step?: number }

/** WEB-06: thư đến từ hộp Gmail (chỉ đọc). */
export interface ThuDenItem { thuDenId: string; receivedAt: string; fromName: string | null; fromAddress: string; subject: string; hasAttachments: boolean; snippet: string | null }

export const api = {
  gateways: (p: string) => call<GatewayRow[]>('GET', `/api/v1/projects/${p}/gateways`),
  /** model: WECON-H-AG (mặc định) | USR-M300 – mật khẩu MQTT lưu, luôn xem được với AITOGY. */
  createGateway: (p: string, body: { code: string; name: string; stationCode: string; model?: string }) =>
    call<{ gatewayId: string; model: string; mqttUser: string; mqttNote: string | null; mqttPassword: string | null }>('POST', `/api/v1/projects/${p}/gateways`, body),
  resetGatewayMqtt: (p: string, id: string) => call<{ mqttUser: string; mqttPassword: string }>('POST', `/api/v1/projects/${p}/gateways/${id}/mqtt-password`, {}),
  /** Xem mật khẩu MQTT hiện hành – máy chủ ghi nhật ký mỗi lần xem (B1, 16/12/2026). */
  viewGatewayMqtt: (p: string, id: string) => call<{ mqttUser: string; mqttPassword: string | null; showSeconds: number }>('GET', `/api/v1/projects/${p}/gateways/${id}/mqtt-password`),
  updateGateway: (p: string, id: string, body: { name?: string | null; pollSeconds?: number | null; publishSeconds?: number | null; heartbeatSeconds?: number | null
    profiles?: { id: string; enabled: boolean; priority: number }[] | null; status?: string | null; aceMeasureTimeoutMs?: number | null; aceGapMs?: number | null }) => call<{ configVersion: number }>('PUT', `/api/v1/projects/${p}/gateways/${id}`, body),
  // RS-18: trước không kiểm res.ok → thân lỗi (401/403/404) bị coi là cấu hình → trang Kết nối đọc cfg.ports của lỗi → trắng toàn ứng dụng
  gatewayConfigText: async (p: string, id: string) => {
    const res = await fetch(`/api/v1/projects/${p}/gateways/${id}/config`, { credentials: 'same-origin' })
    const text = await res.text()
    if (!res.ok) throw apiErrorOf(res, docJson(text))
    return text
  },
  gatewayEvents: (p: string, id: string) => call<{ occurredAt: string; code: string; deviceSerial: string | null; detail: unknown }[]>('GET', `/api/v1/projects/${p}/gateways/${id}/events`),
  trash: (kind: TrashKind, id: string) => call<{ trashId: string; label: string; purgeAfter: string }>('POST', '/api/v1/trash', { kind, id }),
  trashList: (projectId?: string) => call<TrashEntry[]>('GET', `/api/v1/trash${projectId ? `?projectId=${projectId}` : ''}`),
  restore: (trashId: string) => call<{ warnings: string[] }>('POST', `/api/v1/trash/${trashId}/restore`),
  /** C1 phần 2: lần 1 → { status: 'PURGE_REQUESTED' } (chờ quản trị khác duyệt); lần 2 (người khác) → { backupFile }. */
  purge: (trashId: string, confirm: string) => call<{ backupFile?: string; status?: string }>('POST', `/api/v1/trash/${trashId}/purge`, { confirm }),
  updateDatalogger: (p: string, d: string, body: { serial: string | null; stationName: string | null; channels: number | null; connection?: ConnectionBody | null }) =>
    call<void>('PUT', `/api/v1/projects/${p}/setup/dataloggers/${d}`, body),
  sensorHistory: (p: string, pt: string) => call<HistoryEntry[]>('GET', `/api/v1/projects/${p}/setup/sensors/${pt}/history`),
  deleteChannel: (p: string, ch: string) => call<{ code: string }>('DELETE', `/api/v1/projects/${p}/setup/channels/${ch}`),
  addChannel: (p: string, d: string, code: string) => call<{ channelId: string }>('POST', `/api/v1/projects/${p}/setup/dataloggers/${d}/channels`, { code }),
  unmountSensor: (p: string, pt: string) => call<void>('POST', `/api/v1/projects/${p}/setup/sensors/${pt}/remove`),
  updateCustomer: (id: string, body: { code: string; name: string }) => call<void>('PUT', `/api/v1/customers/${id}`, body),
  updateProject: (id: string, body: { code: string; name: string; timezone: string }) => call<void>('PUT', `/api/v1/projects/${id}`, body),
  updateAccount: (id: string, body: { displayName: string }) => call<void>('PUT', `/api/v1/accounts/${id}`, body),
  setupLibrary: () => call<SetupLibraryData>('GET', '/api/v1/setup/library'),
  calibrationCheck: (b: { method: string; coefficients: Record<string, number>; readingUnit: string; rows: { expected: number; reading: number }[]; factoryZero: number | null; unit: string; basis: string }) =>
    call<SheetCheckResult>('POST', '/api/v1/setup/calibration-check', b),
  calibrationChecks: (p: string) => call<StoredSheetCheck[]>('GET', `/api/v1/projects/${p}/calibration-checks`),
  setupConnection: (p: string) => call<ConnCheck>('GET', `/api/v1/projects/${p}/setup/connection`),
  collectorMachines: (p: string) => call<CollectorMachine[]>('GET', `/api/v1/projects/${p}/collector-machines`),
  overviewSummary: () => call<OverviewSummary>('GET', '/api/v1/overview/summary'),
  /** GD-v3 2.1: projectId = dự án đang chọn ('' / không có = mọi dự án được xem). */
  overviewHealth: (projectId?: string) => call<OverviewHealth>('GET', '/api/v1/overview/health' + (projectId ? `?projectId=${projectId}` : '')),
  /** GD-v3 2.1 (17): bản tin trạng thái PDF 1 trang – tải trực tiếp. */
  overviewBulletinUrl: (projectId: string, lang: Lang) => `/api/v1/overview/bulletin.pdf?${projectId ? `projectId=${projectId}&` : ''}lang=${lang}`,
  // Nhập tay đợt đo (15/12/2026)
  manualSheet: (p: string) => call<ManualSheet>('GET', `/api/v1/projects/${p}/manual-sheet`),
  manualSheetAt: (p: string, local: string) => call<ManualSheetAt>('GET', `/api/v1/projects/${p}/manual-sheet/at?local=${encodeURIComponent(local)}`),
  manualSheetSave: (p: string, body: { local: string; values: { measurementId: string; value: number }[]; reason?: string; dryRun?: boolean }) =>
    call<ManualSheetSaved>('POST', `/api/v1/projects/${p}/manual-sheet`, body),
  createManualPoint: (p: string, body: { code: string; name?: string | null; pointType: string; roles: { role: string; unit?: string }[] }) =>
    call<{ pointId: string; measurements: { measurementId: string; code: string; role: string; unit: string }[] }>('POST', `/api/v1/projects/${p}/manual-points`, body),
  connectInfo: () => call<ConnectInfo>('GET', '/api/v1/connect/info'),
  discoverAdl: (gatewayId: string) => call<{ started: boolean; seconds: number }>('POST', `/api/v1/connect/gateways/${gatewayId}/discover`),
  measureNow: (gatewayId: string) => call<{ started: boolean }>('POST', `/api/v1/connect/gateways/${gatewayId}/measure-now`),
  connectDevices: () => call<{ serverTimeUtc: string; devices: ConnectDevice[] }>('GET', '/api/v1/connect/devices'),
  projectPlan: (b: PlanBody) => call<{ projectId: string; mqttNotes: string[]; recalculated: boolean }>('POST', '/api/v1/project-plan', b),
  // GD-4 (5.2) «Lưu và gửi duyệt» thiết lập – Chờ duyệt, chưa áp
  submitPlan: (b: PlanBody) => call<{ changeId: string }>('POST', '/api/v1/project-plan/submit', b),
  setupChanges: (p: string) => call<SetupChange[]>('GET', `/api/v1/projects/${p}/setup/changes`),
  approveSetupChange: (id: string) => call<{ projectId: string; mqttNotes: string[]; recalculated: boolean }>('POST', `/api/v1/setup-changes/${id}/approve`),
  rejectSetupChange: (id: string, reason: string) => call<void>('POST', `/api/v1/setup-changes/${id}/reject`, { reason }),
  withdrawSetupChange: (id: string) => call<void>('DELETE', `/api/v1/setup-changes/${id}`),
  /** GD-v3 5.2: bản thiết lập đã gửi (kênh «Chờ duyệt»). */
  setupChangePlan: (id: string) => call<PlanBody>('GET', `/api/v1/setup-changes/${id}/plan`),
  setup: (p: string) => call<SetupDatalogger[]>('GET', `/api/v1/projects/${p}/setup`),
  transferLibrary: () => call<TransferLibrary>('GET', '/api/v1/transfer/library'),
  transfers: (p: string) => call<TransferRow[]>('GET', `/api/v1/projects/${p}/transfers`),
  transferCandidates: (p: string) => call<TransferCandidate[]>('GET', `/api/v1/projects/${p}/transfer-candidates`),
  createTransfer: (p: string, b: TransferBody) => call<{ destinationId: string }>('POST', `/api/v1/projects/${p}/transfers`, b),
  updateTransfer: (p: string, id: string, b: TransferBody) => call<void>('PUT', `/api/v1/projects/${p}/transfers/${id}`, b),
  deleteTransfer: (p: string, id: string) => call<void>('DELETE', `/api/v1/projects/${p}/transfers/${id}`),
  restoreTransfer: (p: string, id: string) => call<void>('POST', `/api/v1/projects/${p}/transfers/${id}/restore`),
  testTransfer: (p: string, id: string) => call<{ ok: boolean; message: string }>('POST', `/api/v1/projects/${p}/transfers/${id}/test`),
  previewTransfer: (p: string, id: string, hours: number) => call<{ records: number; files: { fileName: string; contentType: string; text: string }[] }>('GET', `/api/v1/projects/${p}/transfers/${id}/preview?hours=${hours}`),
  resendTransfer: (p: string, id: string, from: string, to: string) => call<{ status: string; records: number; files: string[]; error: string | null }>('POST', `/api/v1/projects/${p}/transfers/${id}/resend`, { from, to }),
  transferLogs: (p: string, id: string) => call<TransferLogRow[]>('GET', `/api/v1/projects/${p}/transfers/${id}/logs`),
  discoveries: (p: string) => call<Discovery[]>('GET', `/api/v1/projects/${p}/setup/discoveries`),
  addDatalogger: (p: string, body: { profileCode: string; serial: string; stationName: string; channels: number | null; connection?: ConnectionBody | null }) =>
    call<{ dataloggerId: string; station: string; channels: number }>('POST', `/api/v1/projects/${p}/setup/dataloggers`, body),
  installSensor: (p: string, d: string, body: InstallBody) => call<{ pointId: string }>('POST', `/api/v1/projects/${p}/setup/dataloggers/${d}/sensors`, body),
  previewSensor: (p: string, body: InstallBody) => call<PreviewRow[]>('POST', `/api/v1/projects/${p}/setup/preview`, body),
  channelLatest: (p: string, ch: string) => call<{ readings: { dimension: string; value: number | null; at: string | null }[]; digit: number | null; temperature: number | null }>(
    'GET', `/api/v1/projects/${p}/setup/channels/${ch}/latest`),
  updateSensor: (p: string, pt: string, body: { lat: number | null; lon: number | null; elevation: number | null; signals: SignalInputBody[]; name?: string | null; serial?: string | null
    sensorType?: string | null; quantity?: string | null; unit?: string | null; method?: string | null; rangeMin?: number | null; rangeMax?: number | null }) =>
    call<{ saved: boolean; recalculated: boolean }>('PUT', `/api/v1/projects/${p}/setup/sensors/${pt}`, body),
  replaceSensor: (p: string, pt: string, body: { serial: string; signals: SignalInputBody[] }) => call<void>('POST', `/api/v1/projects/${p}/setup/sensors/${pt}/replace`, body),
  moveSensor: (p: string, pt: string, body: { signals: SignalInputBody[] }) => call<void>('POST', `/api/v1/projects/${p}/setup/sensors/${pt}/move`, body),
  geoCrs: (p: string) => call<CrsInfo[]>('GET', `/api/v1/projects/${p}/map/crs`),
  geometries: (p: string) => call<GeometryV[]>('GET', `/api/v1/projects/${p}/geometries`),
  createGeometry: (p: string, body: NewGeometry) => call<GeometryV>('POST', `/api/v1/projects/${p}/geometries`, body),
  decideGeometry: (id: string, approve: boolean, reason?: string) =>
    call<void>('POST', `/api/v1/geometries/${id}/${approve ? 'approve' : 'reject'}`, approve ? undefined : { reason }),
  geoImport: (p: string, body: { format: 'CSV' | 'GEOJSON'; fileName: string; contentBase64: string; sourceCrs: string | null; kind: string; method: string; sourceDoc: string; sourceDate: string | null; effectiveFrom: string }) =>
    call<ImportBatch>('POST', `/api/v1/projects/${p}/map/imports`, body),
  geoImportConfirm: (p: string, b: string) => call<{ batchId: string; created: number; errors: string[] }>('POST', `/api/v1/projects/${p}/map/imports/${b}/confirm`),
  geoImportDiscard: (p: string, b: string) => call<void>('POST', `/api/v1/projects/${p}/map/imports/${b}/discard`),
  login: (email: string, password: string, code?: string, trustDevice = false) => call<void>('POST', '/api/v1/auth/login', { email, password, code: code || null, trustDevice }),
  /** WEB-16: tài khoản demo công khai (404 khi máy chủ tắt demo). */
  demoAccount: () => call<unknown>('GET', '/api/v1/auth/demo'),
  forgetDevice: () => call<void>('POST', '/api/v1/auth/trusted-device/forget'),
  mfaSetup: () => call<{ secretBase32: string; otpAuthUri: string; issuer: string }>('POST', '/api/v1/me/mfa/setup'),
  mfaEnable: (code: string) => call<{ recoveryCodes: string[]; note: string }>('POST', '/api/v1/me/mfa/enable', { code }),
  mfaRecovery: (code: string) => call<{ recoveryCodes: string[]; note: string }>('POST', '/api/v1/me/mfa/recovery-codes', { code }),
  mfaDisable: (password: string, code: string) => call<void>('POST', '/api/v1/me/mfa/disable', { password, code }),
  mfaReset: (accountId: string, reason: string) => call<void>('POST', `/api/v1/accounts/${accountId}/mfa/reset`, { reason }),
  logout: () => call<void>('POST', '/api/v1/auth/logout'),
  me: () => call<Me>('GET', '/api/v1/me'),
  projects: () => call<Project[]>('GET', '/api/v1/projects'),
  // WEB-06: thư đến hộp Gmail (quản trị AITOGY)
  thuDen: (take = 50) => call<ThuDenItem[]>('GET', `/api/v1/thu-den?take=${take}`),
  // GD-3 (khung 12): Tìm nhanh – chỉ dữ liệu được phép xem
  search: (q: string) => call<import('./timnhanh').KetQua>('GET', `/api/v1/search?q=${encodeURIComponent(q)}`),
  /** C1 (R04): nhật ký thao tác – chỉ quản trị AITOGY; A1: mã commit đang chạy. */
  auditLog: (q: { projectId?: string; actor?: string; action?: string; from?: string; to?: string; page?: number }) =>
    call<AuditPage>('GET', '/api/v1/system/audit?' + new URLSearchParams(Object.entries(q).filter(([, v]) => v != null && v !== '').map(([k, v]) => [k, String(v)])).toString()),
  systemVersion: () => call<{ commit: string; serverTimeUtc: string }>('GET', '/api/v1/system/version'),
  customers: () => call<Customer[]>('GET', '/api/v1/customers'),
  createCustomer: (code: string, name: string) => call<Customer>('POST', '/api/v1/customers', { code, name }),
  createProject: (customerId: string, code: string, name: string, timezone: string) =>
    call<Project>('POST', '/api/v1/projects', { customerId, code, name, timezone }),
  accounts: () => call<Account[]>('GET', '/api/v1/accounts'),
  createAccount: (email: string, displayName: string, role: Role, customerId: string | null, preferredLanguage: Lang) =>
    call<IssuedPassword>('POST', '/api/v1/accounts', { email, displayName, role, customerId, preferredLanguage }),
  resetPassword: (id: string) => call<IssuedPassword>('POST', `/api/v1/accounts/${id}/reset-password`),
  disable: (id: string, reason: string) => call<void>('POST', `/api/v1/accounts/${id}/disable`, { reason }),
  enable: (id: string, reason: string) => call<void>('POST', `/api/v1/accounts/${id}/enable`, { reason }),
  grant: (accountId: string, projectId: string, reason: string) => call<unknown>('POST', '/api/v1/project-grants', { accountId, projectId, reason }),
  revoke: (accountId: string, projectId: string, reason: string) => call<void>('POST', '/api/v1/project-grants/revoke', { accountId, projectId, reason }),
  changePassword: (currentPassword: string, newPassword: string) => call<void>('POST', '/api/v1/me/password', { currentPassword, newPassword }),
  setLanguage: (language: Lang) => call<void>('PUT', '/api/v1/me/language', { language }),
  // Menu 03
  pointSummary: (p: string) => call<PointSummary[]>('GET', `/api/v1/projects/${p}/points/summary`),
  point: (id: string) => call<PointDetail>('GET', `/api/v1/points/${id}`),
  createPoint: (p: string, code: string, name: string, pointType: string, structureElement: string | null) =>
    call<{ pointId: string }>('POST', `/api/v1/projects/${p}/points`, { code, name, pointType, structureElement }),
  updatePoint: (id: string, body: { name: string; pointType: string; structureElement: string | null; status: string; reason: string }) => call<void>('PUT', `/api/v1/points/${id}`, body),
  install: (sensorId: string, pointId: string, effectiveFrom: string, reason: string) =>
    call<{ id: string }>('POST', `/api/v1/sensors/${sensorId}/installations`, { pointId, elementId: null, effectiveFrom, reason }),
  endInstallation: (id: string, effectiveTo: string, reason: string) => call<void>('POST', `/api/v1/installations/${id}/end`, { effectiveTo, reason }),
  setMeasurementPoint: (measurementId: string, pointId: string | null, reason: string) => call<void>('PUT', `/api/v1/measurements/${measurementId}/point`, { pointId, reason }),
  // G3 – Menu 06 / 08
  methods: () => call<MethodInfo[]>('GET', '/api/v1/methods'),
  sensorProfiles: () => call<SensorProfile[]>('GET', '/api/v1/sensor-profiles'),
  sensors: () => call<Sensor[]>('GET', '/api/v1/sensors'),
  createSensor: (manufacturer: string, modelCode: string, serialNumber: string) => call<{ id: string }>('POST', '/api/v1/sensors', { manufacturer, modelCode, serialNumber }),
  setSensorProfile: (id: string, profileCode: string | null, reason: string) => call<void>('PUT', `/api/v1/sensors/${id}/profile`, { profileCode, reason }),
  calibrations: (sensorId: string) => call<CalibrationV[]>('GET', `/api/v1/sensors/${sensorId}/calibrations`),
  createCalibration: (sensorId: string, body: { certificateNo: string; coefficients: Record<string, number>; outputUnit: string; effectiveFrom: string; note: string | null; certificateBase64: string | null; certificateFileName: string | null; coefficientUnits?: Record<string, string> | null }) =>
    call<CalibrationV>('POST', `/api/v1/sensors/${sensorId}/calibrations`, body),
  certificateUrl: (id: string) => `/api/v1/calibrations/${id}/certificate`,
  zeros: (sensorId: string) => call<ZeroV[]>('GET', `/api/v1/sensors/${sensorId}/zeros`),
  createZero: (sensorId: string, body: { r0Digit: number; t0Celsius: number | null; readAt: string; method: string; effectiveFrom: string; note: string | null; zeroKind?: string; barometerAtZero?: number | null; barometerUnit?: string | null }) =>
    call<ZeroV>('POST', `/api/v1/sensors/${sensorId}/zeros`, body),
  baselines: (measurementId: string) => call<BaselineV[]>('GET', `/api/v1/measurements/${measurementId}/baselines`),
  createBaseline: (measurementId: string, body: { value: number; unit: string; periodFrom: string; periodTo: string; method: string; effectiveFrom: string; note: string | null }) =>
    call<BaselineV>('POST', `/api/v1/measurements/${measurementId}/baselines`, body),
  decide: (kind: 'calibrations' | 'zeros' | 'baselines' | 'formulas', id: string, approve: boolean, reason?: string) =>
    call<void>('POST', `/api/v1/${kind}/${id}/${approve ? 'approve' : 'reject'}`, approve ? undefined : { reason }),
  formulas: (p: string) => call<FormulaV[]>('GET', `/api/v1/projects/${p}/formulas`),
  createFormula: (p: string, body: { outputMeasurementId: string; sensorId: string; method: string; frequencyMeasurementId: string; temperatureMeasurementId: string | null; parameters: FormulaParams; effectiveFrom: string; note: string | null }) =>
    call<{ formulaId: string }>('POST', `/api/v1/projects/${p}/formulas`, body),
  recalculate: (id: string, from: string, to: string, reason: string) => call<CalcRun>('POST', `/api/v1/formulas/${id}/recalculate`, { from, to, reason }),
  runs: (p: string) => call<CalcRun[]>('GET', `/api/v1/projects/${p}/calculation-runs`),
  engineering: (p: string, m: string, from: string, to: string) =>
    call<EngReadings>('GET', `/api/v1/projects/${p}/data/engineering?measurementId=${m}&from=${encodeURIComponent(from)}&to=${encodeURIComponent(to)}&limit=2000`),
  // Menu 07
  dataMeasurements: (p: string) => call<DataMeasurement[]>('GET', `/api/v1/projects/${p}/data/measurements`),
  dataSeries: (p: string, ids: string[], from: string, to: string, res: SeriesRes, before: string | null, limit: number, all = false) =>
    call<SeriesPage>('GET', `/api/v1/projects/${p}/data/series?ids=${ids.join(',')}&from=${encodeURIComponent(from)}&to=${encodeURIComponent(to)}&res=${res}&limit=${limit}${before ? `&before=${encodeURIComponent(before)}` : ''}${all ? '&all=true' : ''}`),
  // GD-5 (3.2) «Xem xét từng số» – số gốc giữ nguyên, chỉ lưu quyết định
  reviewReading: (p: string, body: { measurementId: string; measuredAt: string; decision: 'ACCEPTED' | 'REJECTED' | 'NOTE'; note: string | null }) =>
    call<unknown>('PUT', `/api/v1/projects/${p}/data/reviews`, body),
  clearReadingReview: (p: string, m: string, at: string) =>
    call<void>('DELETE', `/api/v1/projects/${p}/data/reviews?measurementId=${m}&measuredAt=${encodeURIComponent(at)}`),
  dataSummary: (p: string, ids: string[], from: string, to: string) =>
    call<SeriesSummary[]>('GET', `/api/v1/projects/${p}/data/summary?ids=${ids.join(',')}&from=${encodeURIComponent(from)}&to=${encodeURIComponent(to)}`),
  readings: (p: string, m: string, from: string, to: string) =>
    call<Readings>('GET', `/api/v1/projects/${p}/data/readings?measurementId=${m}&from=${encodeURIComponent(from)}&to=${encodeURIComponent(to)}&limit=2000`),
  readingsCsvUrl: (p: string, m: string, from: string, to: string) =>
    `/api/v1/projects/${p}/data/readings.csv?measurementId=${m}&from=${encodeURIComponent(from)}&to=${encodeURIComponent(to)}`,
  dataLog: (p: string, from: string, to: string) => call<DataLog>('GET', `/api/v1/projects/${p}/data/log?from=${encodeURIComponent(from)}&to=${encodeURIComponent(to)}`),
  rawArtifactUrl: (id: string) => `/api/v1/raw-artifacts/${id}`,
  // Menu 05
  stations: (p: string) => call<Station[]>('GET', `/api/v1/projects/${p}/stations`),
  createStation: (p: string, code: string, name: string) => call<Station>('POST', `/api/v1/projects/${p}/stations`, { code, name }),
  dataloggers: () => call<Datalogger[]>('GET', '/api/v1/dataloggers'),
  createDatalogger: (manufacturer: string, modelCode: string, serialNumber: string, firmwareVersion: string | null) =>
    call<{ id: string }>('POST', '/api/v1/dataloggers', { manufacturer, modelCode, serialNumber, firmwareVersion }),
  assignDevice: (stationId: string, deviceId: string, effectiveFrom: string, reason: string) =>
    call<{ id: string }>('POST', `/api/v1/stations/${stationId}/device-assignments`, { deviceKind: 'DATALOGGER', deviceId, effectiveFrom, reason }),
  createChannel: (dataloggerId: string, channelCode: string, signalKind: string | null) =>
    call<{ id: string }>('POST', `/api/v1/dataloggers/${dataloggerId}/channels`, { channelCode, signalKind }),
  setConnection: (dataloggerId: string, body: { profileCode: string | null; transport: string | null; connectionConfig: Json | null; clockTimezone: string | null; reason: string }) =>
    call<void>('PUT', `/api/v1/dataloggers/${dataloggerId}/connection`, body),
  deviceProfiles: () => call<DeviceProfile[]>('GET', '/api/v1/device-profiles'),
  sourceIdentities: (p: string) => call<SourceIdentity[]>('GET', `/api/v1/projects/${p}/source-identities`),
  issueCredential: (p: string, displayName: string) => call<IssuedCredential>('POST', `/api/v1/projects/${p}/source-identities`, { displayName }),
  revokeCredential: (id: string, reason: string) => call<void>('POST', `/api/v1/source-identities/${id}/revoke`, { reason }),
  collectorHealth: (id: string) => call<CollectorHealth>('GET', `/api/v1/collectors/${id}/health`),
  quantities: () => call<Quantity[]>('GET', '/api/v1/quantities'),
  units: () => call<UnitDef[]>('GET', '/api/v1/units'),
  createQuantity: (code: string, dimension: string, canonicalUnit: string) => call<Quantity>('POST', '/api/v1/quantities', { code, dimension, canonicalUnit }),
  measurements: (p: string) => call<MeasurementDef[]>('GET', `/api/v1/projects/${p}/measurements`),
  createMeasurement: (p: string, code: string, quantityCode: string) => call<{ id: string }>('POST', `/api/v1/projects/${p}/measurements`, { code, quantityCode, pointId: null }),
  signalLinks: (p: string) => call<SignalLink[]>('GET', `/api/v1/projects/${p}/signal-links`),
  remapSignal: (sourceId: string, body: { measurementId: string; channelId: string | null; sensorId: null; effectiveFrom: string; reason: string }) =>
    call<{ id: string }>('POST', `/api/v1/signal-sources/${sourceId}/mappings`, body),
  alarms: (p: string, status: string, unread: boolean) => call<AlarmItem[]>('GET', `/api/v1/projects/${p}/alarms?${status ? `status=${status}&` : ''}${unread ? 'unread=true' : ''}`),
  alarm: (id: string) => call<AlarmDetailData>('GET', `/api/v1/alarms/${id}`),
  markAlarmRead: (id: string) => call<void>('POST', `/api/v1/alarms/${id}/read`),
  alarmUnread: () => call<{ count: number }>('GET', '/api/v1/alarms/unread-count'),
  // GD-2: hồ sơ cần xử lý (mọi dự án được xem), Tiếp nhận, Ghi kiểm tra hiện trường, Đóng
  openAlarms: (projectId?: string) => call<AlarmItem[]>('GET', '/api/v1/alarms/open' + (projectId ? `?projectId=${projectId}` : '')),
  ackAlarm: (id: string) => call<void>('POST', `/api/v1/alarms/${id}/ack`),
  alarmFieldCheck: (id: string, b: { checkedAt: string | null; value: number | null; unit: string | null; note: string }) => call<{ checkId: string }>('POST', `/api/v1/alarms/${id}/field-checks`, b),
  closeAlarm: (id: string, b: { result: string; cause: string; overrideReason: string | null }) => call<void>('POST', `/api/v1/alarms/${id}/close`, b),
  alarmStates: (p: string) => call<AlarmStateItem[]>('GET', `/api/v1/projects/${p}/alarm-states`),
  alarmRules: (p: string) => call<AlarmRule[]>('GET', `/api/v1/projects/${p}/alarm-rules`),
  alarmFieldCheckPhoto: (id: string, checkId: string, file: File) => http.upload<{ attachmentId: string }>(`/api/v1/alarms/${id}/field-checks/${checkId}/photos`, file),
  alarmPhotoUrl: (id: string, photoId: string) => `/api/v1/alarms/${id}/photos/${photoId}`,
  createAlarmRule: (p: string, body: { measurementId: string; levels: ThresholdLevelDef[]; effectiveFrom: string | null; phase: string | null; sourceDocument: string | null; note: string | null; mode?: 'DRAFT' | 'SUBMIT'
    escalation?: EscalationPolicy | null }) =>
    call<AlarmRule>('POST', `/api/v1/projects/${p}/alarm-rules`, body),
  revokeAlarmRule: (id: string, reason: string) => call<void>('POST', `/api/v1/alarm-rules/${id}/revoke`, { reason }),
  // GD-4 (4.2): gửi phê duyệt · duyệt (người khác người lập) · trả lại
  submitAlarmRule: (id: string) => call<void>('POST', `/api/v1/alarm-rules/${id}/submit`),
  approveAlarmRule: (id: string) => call<void>('POST', `/api/v1/alarm-rules/${id}/approve`),
  rejectAlarmRule: (id: string, reason: string) => call<void>('POST', `/api/v1/alarm-rules/${id}/reject`, { reason }),
  analyticsSeries: (p: string, m: string, from: string, to: string) => call<{ unit: string; source: string; expectedSeconds: number; truncated: boolean
    points: { t: string; r: string; v: number | null; q: string; seg: string; flags: string[]; inc: boolean }[]; gaps: { from: string; to: string; missing: number }[] }>(
    'GET', `/api/v1/projects/${p}/analytics/series?measurementId=${m}&from=${encodeURIComponent(from)}&to=${encodeURIComponent(to)}`),
  runAnalysis: (p: string, body: { measurementId: string; from: string; to: string; hampelWindow: number; hampelK: number; stuckMinRun: number | null; includeSuspect: boolean; expectedSeconds: number | null; repeatability: number | null }) =>
    call<AnalysisRunData>('POST', `/api/v1/projects/${p}/analytics/runs`, body),
  anomalyCases: (p: string, open: boolean) => call<AnomalyCaseItem[]>('GET', `/api/v1/projects/${p}/analytics/cases${open ? '?open=true' : ''}`),
  reviewCase: (id: string, evidence: Record<string, boolean>, reason: string) => call<{ classification: string }>('POST', `/api/v1/analytics/cases/${id}/review`, { evidence, reason }),
  /** GD-v3 3.3: kỹ sư chọn 1/4 loại kết luận của phiên phân tích (lưu người chọn + thời điểm + kết luận đề xuất làm căn cứ). */
  setConclusion: (runId: string, classification: string, suggestedText: string | null, note: string | null = null) =>
    call<AnalysisConclusion>('POST', `/api/v1/analytics/runs/${runId}/conclusion`, { classification, suggestedText, note }),
  reportTemplates: () => call<ReportTemplate[]>('GET', '/api/v1/reports/templates'),
  // GD-4 (3.3) phê duyệt bản nháp báo cáo
  reportDrafts: (p: string) => call<ReportDraft[]>('GET', `/api/v1/projects/${p}/reports/drafts`),
  /** GD-v3 3.3: «Tạo bản nháp» → trạng thái Lập (DRAFT); submit = true tạo và gửi kiểm tra luôn. */
  submitReportDraft: (p: string, body: object, submit = false) => call<{ draftId: string; status?: string }>('POST', `/api/v1/projects/${p}/reports/drafts${submit ? '?submit=true' : ''}`, body),
  sendReportDraft: (id: string) => call<void>('POST', `/api/v1/report-drafts/${id}/submit`),
  checkReportDraft: (id: string) => call<void>('POST', `/api/v1/report-drafts/${id}/check`),
  approveReportDraft: (id: string) => call<void>('POST', `/api/v1/report-drafts/${id}/approve`),
  rejectReportDraft: (id: string, reason: string) => call<void>('POST', `/api/v1/report-drafts/${id}/reject`, { reason }),
  resubmitReportDraft: (id: string) => call<void>('POST', `/api/v1/report-drafts/${id}/resubmit`),
  reportPreview: (p: string, body: object) => call<ReportDoc>('POST', `/api/v1/projects/${p}/reports/preview`, body),
  mntTargets: (p: string) => call<MntTarget[]>('GET', `/api/v1/projects/${p}/maintenance/targets`),
  workOrders: (p: string, f: { status: string; category: string; due: string; q: string }) => call<{ stats: { todo: number; doing: number; overdue: number; awaitingRts: number }; total: number
    items: { workOrderId: string; code: string; targetKind: string; targetLabel: string; targetSerial: string | null; category: string; priority: string; dueAt: string | null; status: string; assignee: string | null; sourceKind: string | null; version: number; overdue: boolean }[] }>(
    'GET', `/api/v1/projects/${p}/maintenance/work-orders?status=${f.status}&category=${f.category}&due=${f.due}&q=${encodeURIComponent(f.q)}`),
  workOrder: (id: string) => call<{ workOrder: MntWorkOrder; evidence: { evidenceId: string; kind: string; fileName: string; size: number; uploadedAt: string }[]; audit: { at: string; action: string }[] }>('GET', `/api/v1/maintenance/work-orders/${id}`),
  createWorkOrder: (p: string, body: object) => call<MntWorkOrder>('POST', `/api/v1/projects/${p}/maintenance/work-orders`, body),
  updateWorkOrder: (id: string, body: object) => call<MntWorkOrder>('PUT', `/api/v1/maintenance/work-orders/${id}`, body),
  transitionWorkOrder: (id: string, expectedVersion: number, to: string, reason: string | null) => call<MntWorkOrder>('POST', `/api/v1/maintenance/work-orders/${id}/transition`, { expectedVersion, to, reason }),
  uploadEvidence: async (id: string, file: File, kind: string) => {
    const form = new FormData(); form.append('file', file); form.append('kind', kind)
    const res = await fetch(`/api/v1/maintenance/work-orders/${id}/evidence`, { method: 'POST', credentials: 'same-origin', headers: { 'X-Aito-Csrf': '1' }, body: form })
    if (!res.ok) { const d = await res.json().catch(() => ({})); throw new ApiError(res.status, d?.code ?? `HTTP_${res.status}`, d?.detail ?? res.statusText, d?.violations ?? []) }
  },
  mntPlans: (p: string) => call<{ planId: string; targetLabel: string; category: string; intervalDays: number; intervalSource: string; nextDue: string; dueRule: string; overdue: boolean }[]>('GET', `/api/v1/projects/${p}/maintenance/plans`),
  createPlan: (p: string, body: object) => call<{ planId: string }>('POST', `/api/v1/projects/${p}/maintenance/plans`, body),
  generateFromPlans: (p: string, days: number) => call<{ created: number }>('POST', `/api/v1/projects/${p}/maintenance/plans/generate?days=${days}`),
  mntHistory: (p: string, q: string) => call<{ at: string; kind: string; code?: string; category?: string; status?: string; targetLabel?: string; rts?: string | null; text?: string; cancel?: string | null; serial?: string; modelCode?: string; point?: string }[]>(
    'GET', `/api/v1/projects/${p}/maintenance/history?q=${encodeURIComponent(q)}`),
  overview: (p: string) => call<OverviewData>('GET', `/api/v1/projects/${p}/overview`),
  quickZ8Ai: (p: string, body: { serialNumber: string; channels: number[]; port: string; baudRate: number; parity: string; stopBits: number; unitId: number; pollSeconds: number; reason: string | null }) =>
    call<QuickZ8AiResult>('POST', `/api/v1/projects/${p}/quick-setup/z8ai`, body),
  createSignalLink: (p: string, body: { sourceIdentityId: string; channelId: string; measurementId: string; effectiveFrom: string; reason: string }) =>
    call<{ id: string }>('POST', `/api/v1/projects/${p}/signal-links`, body),
}

export interface AuditRow { auditId: string; at: string; actor: string; actorName: string | null; action: string; targetKind: string; targetId: string | null
  projectId: string | null; projectCode: string | null; correlationId: string; detail: unknown }
export interface AuditPage { total: number; page: number; pageSize: number; rows: AuditRow[] }
