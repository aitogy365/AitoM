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
}
