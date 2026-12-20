// AitoDam Safety – lớp gọi API /damsafe (R09; QĐ chủ dự án 30/11/2026). Máy chủ trả { schemaVersion, generatedAt, data } – ở đây bóc data.
import { http } from './api'
import { msg, type MsgRef } from './lang/tx'

type Wrap<T> = { schemaVersion: string; generatedAt: string; data: T }
const g = async <T,>(u: string) => (await http.get<Wrap<T>>(u)).data
const p = async <T,>(u: string, b?: unknown) => (await http.post<Wrap<T>>(u, b)).data

export interface SensorState { measurementId: string; role: string; section: string | null; point: string; pointId: string | null; unit: string; last: string | null
  value: number | null; quality: 'ACCEPTED' | 'MISSING' | 'STALE' | 'REVIEW_REQUIRED'; x: number | null; y: number | null }
export interface DamSummary { damId: string; name: string; kind: string; configRevision: number; configured: boolean; openEvents: number; maxLevel: number | null
  maxLevelLabel: string | null; activeConditions: number; awaitingVerification: number; overdue: number; dataMissing: number; sensors: SensorState[]
  lastAnalysis: string | null; sections: { code: string; name: string; polygon: number[][]; baseElevation: number; drainX?: number | null; drainEfficiency?: number | null }[]; arch: boolean }
export interface SafetyEvent { eventId: string; damId: string; source: string; mechanism: string; location: string; pointId: string | null; levelRank: number
  levelLabel: string | null; status: string; dataQuality: string; assessment: string; conditionActive: boolean; titleVi: string; messageVi: string
  actionVi: string | null; responsible: string | null; observedAt: string; createdAt: string; updatedAt: string; dueAt: string | null; escalationLevel: number; ruleRevision: number | null
  /** GD-v3 4.3 */ alarmEpisodeId?: string | null; levelCode?: string | null; repeats?: number; overdue?: boolean; tier?: number }
export interface EventDetail { evt: SafetyEvent & { evidence: unknown; alarmEpisodeId: string | null; ruleId: string | null; levelCode: string | null }
  actions: { actionId: string; actionType: string; actor: string; fromStatus: string | null; toStatus: string | null; note: string | null; data: unknown; at: string }[]
  deliveries: { kind: string; reason: string; status: string; error: string | null; at: string; attempt: number }[]
  attachments: { attachmentId: string; fileName: string; contentType: string; at: string; uploadedBy: string }[]; next: string[] }
export interface RunRow { runId: string; module: string; subject: string; status: string; algorithmVersion: string; configRevision: number; calculatedAt: string
  dataFrom: string | null; dataTo: string | null; summary: string; createdBy: string }
// eslint-disable-next-line @typescript-eslint/no-explicit-any
export type Any = any
export interface RunDetail extends RunRow { inputFingerprint: string; result: Any; history: { runId: string; status: string; calculatedAt: string; algorithmVersion: string; configRevision: number }[] }
export interface FieldLogRow { entryId: string; eventId: string | null; kind: 'SHIFT' | 'FIELD_CHECK'; author: string; text: string; checklist: Record<string, string> | null
  turbidOrMaterial: boolean; sinkholeOrWetSpot: boolean; at: string }
export interface ChannelRow { channelId: string; kind: 'EMAIL' | 'TELEGRAM'; target: string; label: string; minRank: number; isBackup: boolean; enabled: boolean; createdAt: string }
export interface ReportRow { reportId: string; scope: string; layer: string; format: string; periodStart: string; periodEnd: string; eventId: string | null; version: number
  generatedAt: string; generatedBy: string; sha256: string }
export interface MeasurementRow { measurementId: string; code: string; unit: string; dimension: string; point: string | null; pointCode: string | null; term: string | null }

export interface InstrumentBinding { measurementId: string; role: string; section?: string | null; zone?: string | null; tipElevation?: number | null; absolutePressure?: boolean
  x?: number | null; y?: number | null; component?: string | null; pairedMeasurementId?: string | null; independenceKey?: string | null; label?: string | null }
export interface LoadCase { code: string; name: string; kind: string; headUp: number | null; headDown: number | null; useCurrentLevels: boolean; drainEfficiencyOverride: number | null
  kh: number; siltHeight: number; requiredSlidingFs: number | null; source: string | null }
export interface DamSection { code: string; name: string; polygon: number[][]; baseElevation: number; concreteUnitWeight: number; cohesionKpa: number | null; frictionDeg: number | null
  strengthSource: string | null; drainX: number | null; drainEfficiency: number | null; siltEquivalentFluid: number; loadCases: LoadCase[]
  conductivity: number | null; heatCapacity: number | null; eGpa: number | null; poisson: number | null; alphaPerC: number | null; waterHtc: number | null; airHtc: number | null
  foundationTemp: number | null; meshSize: number }
export interface Wedge { name: string; n1: number[]; n2: number[]; a1: number; a2: number; c1: number; phi1: number; c2: number; phi2: number; weightKn: number; side: 'LEFT' | 'RIGHT'
  requiredFs: number | null; source: string | null }
export interface ArchConfig { extradosRadius: number; halfAngleDeg: number; height: number; thicknessBase: number; thicknessCrest: number; eGpa: number; poisson: number
  unitWeight: number; alphaPerC: number; baseElevation: number; wedges: Wedge[] }
export interface MaterialZone { zone: string; eGpa: number; poisson: number; alphaPerC: number; creepCoefficient: number | null; yieldMpa: number | null; steelEGpa: number | null; source: string | null }
export interface ResponseRule { mechanism: string; actionVi: string; responsible: string; dueMinutes: number }
export interface DamConfig { damType: string; crestElevation: number | null; normalWaterLevel: number | null; instruments: InstrumentBinding[]; sections: DamSection[]
  arch: ArchConfig | null; materials: MaterialZone[]; responses: ResponseRule[]; staleHours: number; analysisEveryHours: number; defaultDueMinutes: number
  defaultResponsible: string | null; standardReferences: string[] }
export interface ConfigView { dam: { structureId: string; name: string; kind: string; verticalDatum: string | null }; revision: number; config: DamConfig
  history: { revision: number; recordedAt: string; createdBy: string; changeReason: string }[]; roles: string[]; modules: string[] }

const base = (pj: string) => `/api/v1/projects/${pj}/damsafe`
export const ds = {
  dams: (pj: string) => g<DamSummary[]>(`${base(pj)}/dams`),
  config: (pj: string, dam: string) => g<ConfigView>(`${base(pj)}/dams/${dam}/config`),
  saveConfig: async (pj: string, dam: string, config: DamConfig, reason: string) => (await http.put<Wrap<{ revision: number }>>(`${base(pj)}/dams/${dam}/config`, { config, reason })).data,
  measurements: (pj: string) => g<MeasurementRow[]>(`${base(pj)}/measurements`),
  run: (pj: string, dam: string, modules?: string[]) => p<{ jobId: string; status: string }>(`${base(pj)}/dams/${dam}/run`, { modules: modules ?? null }),
  job: (pj: string, id: string) => g<{ jobId: string; status: string; error: string | null; finishedAt: string | null }>(`${base(pj)}/jobs/${id}`),
  runs: (pj: string, dam: string) => g<RunRow[]>(`${base(pj)}/dams/${dam}/runs`),
  runDetail: (pj: string, id: string) => g<RunDetail>(`${base(pj)}/runs/${id}`),
  events: (pj: string, q: { damId?: string; status?: string; mechanism?: string; page?: number }) =>
    g<{ total: number; page: number; rows: SafetyEvent[] }>(`${base(pj)}/events?${new URLSearchParams(Object.entries(q).filter(([, v]) => v != null && v !== '').map(([k, v]) => [k, String(v)])).toString()}`),
  event: (pj: string, id: string) => g<EventDetail>(`${base(pj)}/events/${id}`),
  act: (pj: string, id: string, b: { type: string; idempotencyKey: string; toStatus?: string | null; note?: string | null; data?: unknown; turbidOrMaterial?: boolean; sinkholeOrWetSpot?: boolean }) =>
    p<{ eventId: string; status: string }>(`${base(pj)}/events/${id}/actions`, b),
  fieldLogs: (pj: string, dam: string) => g<FieldLogRow[]>(`${base(pj)}/dams/${dam}/fieldlogs`),
  addFieldLog: (pj: string, dam: string, b: { kind: string; text: string; checklist?: Record<string, string> | null; turbidOrMaterial: boolean; sinkholeOrWetSpot: boolean; eventId?: string | null }) =>
    p<{ entryId: string }>(`${base(pj)}/dams/${dam}/fieldlogs`, b),
  upload: async (pj: string, file: File, eventId?: string) => (await http.upload<Wrap<{ attachmentId: string }>>(`${base(pj)}/attachments${eventId ? `?eventId=${eventId}` : ''}`, file)).data,
  attachmentUrl: (pj: string, id: string) => `${base(pj)}/attachments/${id}`,
  channels: (pj: string) => g<ChannelRow[]>(`${base(pj)}/channels`),
  addChannel: (pj: string, b: { kind: string; target: string; label: string; minRank: number; isBackup: boolean }) => p<ChannelRow>(`${base(pj)}/channels`, b),
  delChannel: async (pj: string, id: string) => (await http.del<Wrap<unknown>>(`${base(pj)}/channels/${id}`)).data,
  testChannels: (pj: string, dam: string) => p<{ sent: number; deliveries: { kind: string; status: string; error: string | null }[] }>(`${base(pj)}/channels/test?damId=${dam}`),
  report: (pj: string, b: { damId: string; scope: string; layer: string; date: string | null; shiftStartHour?: number; shiftHours?: number; eventId?: string | null; format: string }) =>
    p<{ reportId: string; version: number }>(`${base(pj)}/reports`, b),
  reports: (pj: string, dam: string) => g<ReportRow[]>(`${base(pj)}/dams/${dam}/reports`),
  reportUrl: (pj: string, id: string) => `${base(pj)}/reports/${id}/file`,
  createDam: (pj: string, b: { kind: string; name: string; verticalDatum: string | null }) =>
    http.post<{ structureId: string }>(`/api/v1/projects/${pj}/structures`, { ...b, crsCode: null, params: {}, reason: 'Tạo hồ sơ đập – Dam Safe' }),
}

export const ROLES = ['RESERVOIR_UP', 'RESERVOIR_DOWN', 'AIR_TEMP', 'WATER_TEMP', 'BAROMETRIC', 'DISPLACEMENT', 'PIEZOMETER', 'DRAIN_PIEZOMETER', 'SEEPAGE_FLOW', 'STRAIN', 'NO_STRESS', 'REBAR', 'JOINT', 'CONCRETE_TEMP'] as const
export const MECHANISMS = ['SLIDING', 'BASE_CONTACT_LOSS', 'ABNORMAL_SEEPAGE', 'DRAINAGE_DEGRADATION', 'INTERNAL_EROSION', 'THERMAL_CRACKING', 'ABUTMENT_INSTABILITY', 'ABNORMAL_DISPLACEMENT', 'INSTRUMENT_FAULT', 'THRESHOLD'] as const
export const newKey = () => (crypto.randomUUID?.() ?? `${Date.now()}-${Math.random()}`)

/** Cơ chế an toàn đập (hiển thị) – dùng chung Dam Safe và Cảnh báo 4.1 «Cơ chế liên quan». */
export const MECH_LABEL: Record<string, MsgRef> = {
  SLIDING: msg('Trượt thân đập'), BASE_CONTACT_LOSS: msg('Mất tiếp xúc đáy đập'), ABNORMAL_SEEPAGE: msg('Thấm bất thường'), DRAINAGE_DEGRADATION: msg('Suy giảm thoát nước'),
  INTERNAL_EROSION: msg('Xói ngầm'), THERMAL_CRACKING: msg('Nứt / biến dạng nhiệt'), ABUTMENT_INSTABILITY: msg('Mất ổn định vai đập'), ABNORMAL_DISPLACEMENT: msg('Chuyển vị bất thường'),
  INSTRUMENT_FAULT: msg('Lỗi thiết bị / mất dữ liệu'), THRESHOLD: msg('Vượt ngưỡng'),
}
