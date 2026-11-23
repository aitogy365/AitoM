// Lớp gọi API AitoMonitoring. Cookie phiên HttpOnly do trình duyệt tự gửi (same-origin);
// mọi thao tác ghi gắn header chống CSRF X-Aito-Csrf: 1 (ICD-06 §6). Quyền thực thi ở server – giao diện chỉ hỗ trợ.

export type Role = 'AITOGY_ADMIN' | 'CUSTOMER_VIEWER'
export type Lang = 'vi' | 'en'

export interface Project { projectId: string; customerId: string; code: string; name: string; timezone: string; capabilities: string[] }
export interface Me { accountId: string; email: string; displayName: string; role: Role; customerId: string | null; preferredLanguage: Lang; projects: Project[] }
export interface Customer { customerId: string; code: string; name: string; status: string; projectCount: number }
export interface Grant { projectId: string; projectCode: string; projectName: string; effectiveFrom: string }
export interface Account {
  accountId: string; email: string; displayName: string; role: Role; customerId: string | null; customerName: string | null
  preferredLanguage: Lang; status: string; createdAt: string; grants: Grant[]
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
export interface SignalLink { signalSourceId: string; sourceIdentityId: string; kind: string; measurementId: string | null; measurementCode: string | null; channelId: string | null; channelCode: string | null; dataloggerSerial: string | null; effectiveFrom: string | null; effectiveTo: string | null; revision: number | null }
export interface CollectorHealth { sourceIdentityId: string; reportedAt: string | null; receivedAt: string | null; collectorVersion: string | null; snapshot: Record<string, unknown> | null; recentDiagnostics: { occurredAt: string; code: string; deviceSerial: string | null }[]; unregisteredDevices: { manufacturer: string; serialNumber: string; lastSeenAt: string; seenCount: number }[] }
export interface DataMeasurement { measurementId: string; code: string; quantityCode: string; dimension: string; canonicalUnit: string; pointId: string | null; pointCode: string | null; pointName: string | null; acceptedSamples: number; quarantinedSamples: number; lastMeasuredAt: string | null }
export interface Reading { sampleId: string; sourceSampleId: string; measuredAt: string; serverReceivedAt: string; kind: string; number: number | null; text: string | null; boolean: boolean | null; unit: string; timestampQuality: string; qualitySource: string | null; mappingRevision: number | null }
export interface Readings { measurementId: string; timezone: string; resolution: string; from: string; to: string; total: number; truncated: boolean; rows: Reading[] }
export interface DataLog { from: string; to: string; postgresAccepted: number; clickHouseRows: number | null; clickHouseError: string | null
  batches: { batchId: string; sourceName: string; acceptedAt: string; sampleCount: number; status: string }[]
  quarantined: { measuredAt: string; serverReceivedAt: string; measurementCode: string; sourceSampleId: string; reasonCode: string | null }[]
  artifacts: { artifactId: string; receivedAt: string; adapter: string; deviceSerial: string | null; sizeBytes: number; parseStatus: string; parseNote: string | null }[] }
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
  const data = text ? JSON.parse(text) : undefined
  if (!res.ok) {
    throw new ApiError(res.status, data?.code ?? `HTTP_${res.status}`, data?.detail ?? res.statusText, data?.violations ?? [], data?.correlationId)
  }
  return data as T
}

export const api = {
  login: (email: string, password: string) => call<void>('POST', '/api/v1/auth/login', { email, password }),
  logout: () => call<void>('POST', '/api/v1/auth/logout'),
  me: () => call<Me>('GET', '/api/v1/me'),
  projects: () => call<Project[]>('GET', '/api/v1/projects'),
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
  // Menu 07
  dataMeasurements: (p: string) => call<DataMeasurement[]>('GET', `/api/v1/projects/${p}/data/measurements`),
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
  createSignalLink: (p: string, body: { sourceIdentityId: string; channelId: string; measurementId: string; effectiveFrom: string; reason: string }) =>
    call<{ id: string }>('POST', `/api/v1/projects/${p}/signal-links`, body),
}
