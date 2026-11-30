// AitoCamera R04 (30/11/2026) – lớp gọi API camera + nhãn trạng thái / lỗi theo MÃ (văn bản VI/EN qua tx(); không hiện IP/RTSP/ONVIF/cổng ở luồng cơ bản).
import { http } from './api'
import { msg, tx, type MsgRef } from './lang/tx'

export interface CamCaps { onvif: boolean; ptz: boolean; snapshot: boolean; playback: boolean; subStream: boolean; codec: string | null; channels: number }
export interface CamLink { pointId: string; code: string; name: string; relationKind: string }
export interface Cam {
  cameraId: string; displayName: string; brand: string; model: string | null; deviceKind: string; status: string; lastError: string | null; verifiedAt: string | null
  lastFrameAt: string | null; latitude: number | null; longitude: number | null; location: { pointId: string; code: string; name: string } | null; capabilities: CamCaps
  links: CamLink[]; transportKind: string | null; sourceKind: string | null; channel: number | null; lastSuccessAt: string | null; connectorOnline: boolean
  connector: string | null; maskedAddress: string | null
}
export interface CamConnector { machineId: string; hostname: string; version: string | null; online: boolean; cameraCapable: boolean; lastSeenAt: string; networkCount: number }
export interface CamCandidate { candidateId: string; brand: string; model: string | null; name: string | null; maskedAddress: string; registeredCameraId: string | null; capabilities: string[]; confidence: number }
export interface CamDiscovery { sessionId: string; status: 'DISCOVERING' | 'DONE' | 'FAILED'; errorCode: string | null; expiresAt: string; candidates: CamCandidate[] }
export interface CamPreview { kind: 'HLS' | 'CLOUD'; url: string; token: string | null }
export interface CamTest {
  testId: string; status: string; errorCode: string | null; expiresAt: string; frameConfirmed: boolean; brand: string | null; model: string | null; codec: string | null
  channel: number | null; channels: { number: number; codec: string | null; width: number; height: number; ptz: boolean }[] | null; needChannel: boolean | null
  maskedAddress: string | null; capabilities: CamCaps | null; registeredCameraId: string | null; kind: string | null; preview: CamPreview | null
}
export interface CamView { kind: 'HLS' | 'CLOUD'; token: string | null; expiresAt: string | null; sub: boolean; url: string }
export interface CamEpisodeImage { linkId: string; cameraId: string; displayName: string; eventTime: string; status: string; errorCode: string | null; hasImage: boolean }

const base = (p: string) => `/api/v1/projects/${p}/cameras`
export const camApi = {
  list: (p: string) => http.get<Cam[]>(base(p)),
  forPoint: (p: string, pointId: string) => http.get<Cam[]>(`/api/v1/projects/${p}/points/${pointId}/cameras`),
  connectors: (p: string) => http.get<CamConnector[]>(`${base(p)}/connectors`),
  discover: (p: string, machineId?: string | null) => http.post<{ sessionId: string; status: string }>(`${base(p)}/discovery`, { machineId: machineId ?? null }),
  discovery: (p: string, id: string) => http.get<CamDiscovery>(`${base(p)}/discovery/${id}`),
  test: (p: string, body: Record<string, unknown>) => http.post<CamTest>(`${base(p)}/tests`, body),
  confirm: (p: string, testId: string, width: number, height: number) => http.post<CamTest>(`${base(p)}/tests/${testId}/confirm`, { width, height, confirmed: true }),
  create: (p: string, body: Record<string, unknown>) => http.post<{ cameraId: string; status: string }>(base(p), body),
  update: (p: string, id: string, body: Record<string, unknown>) => http.patch<void>(`${base(p)}/${id}`, body),
  reconnect: (p: string, id: string, testId: string) => http.post<void>(`${base(p)}/${id}/reconnect`, { testId }),
  remove: (p: string, id: string) => http.del<void>(`${base(p)}/${id}`),
  link: (p: string, id: string, pointId: string) => http.post<void>(`${base(p)}/${id}/links`, { pointId, relationKind: 'VIEW_OF' }),
  unlink: (p: string, id: string, pointId: string) => http.del<void>(`${base(p)}/${id}/links/${pointId}`),
  view: (p: string, id: string, quality: 'sub' | 'main') => http.post<CamView>(`${base(p)}/${id}/view-sessions`, { quality }),
  keepalive: (token: string) => http.post<{ expiresAt: string }>(`/api/v1/view-sessions/${token}/keepalive`),
  close: (token: string) => http.del<void>(`/api/v1/view-sessions/${token}`),
  ptz: (p: string, id: string, pan: number, tilt: number, zoom: number) => http.post<void>(`${base(p)}/${id}/ptz`, { pan, tilt, zoom }),
  snapshotUrl: (p: string, id: string) => `${base(p)}/${id}/snapshot`,
  episode: (p: string, episodeId: string) => http.get<CamEpisodeImage[]>(`${base(p)}/episodes/${episodeId}`),
  eventImageUrl: (p: string, linkId: string) => `${base(p)}/event-images/${linkId}`,
  cloudAccounts: (p: string) => http.get<{ provider: string; appId: string; endpoint: string | null }[]>(`${base(p)}/cloud-accounts`),
  setCloud: (p: string, body: { provider: string; appId: string; appSecret: string; endpoint: string | null }) => http.put<void>(`${base(p)}/cloud-accounts`, body),
}

/** Trạng thái hiển thị (SRS-UX-10): Đã kết nối / Cần đăng nhập / Không tìm thấy / Không hỗ trợ / Mất kết nối … */
export const CAM_STATUS: Record<string, { label: MsgRef; cls: string }> = {
  VERIFIED: { label: msg('Đã kết nối'), cls: 'ok' },
  AUTH_REQUIRED: { label: msg('Cần đăng nhập'), cls: 'warn' },
  OFFLINE: { label: msg('Mất kết nối'), cls: 'err' },
  UNSUPPORTED: { label: msg('Không hỗ trợ'), cls: 'err' },
  UNVERIFIED: { label: msg('Chưa kiểm chứng'), cls: 'none' },
  FOUND: { label: msg('Đã tìm thấy'), cls: 'none' },
  TESTING: { label: msg('Đang kiểm tra'), cls: 'none' },
  DISCOVERING: { label: msg('Đang tìm'), cls: 'none' },
  FAILED: { label: msg('Không kết nối được'), cls: 'err' },
}
export const camStatus = (s: string) => CAM_STATUS[s] ? tx(CAM_STATUS[s].label) : s

/** Lỗi theo mã ổn định (ICD §4) → câu dễ hiểu + bước tiếp theo (không bí mật). */
const CAM_ERR: Record<string, MsgRef> = {
  DISCOVERY_CONNECTOR_MISSING: msg('Chưa có bộ kết nối tại công trường. Hệ thống không thể tự tìm Camera trong mạng nội bộ từ máy chủ đám mây. Hãy cài / cập nhật máy thu thập AitoMonitoring (bản 1.3 trở lên) tại công trường, hoặc chọn Kết nối bằng cách khác.'),
  DISCOVERY_SCOPE_DENIED: msg('Địa chỉ nằm ngoài mạng công trường được phép. Hãy bấm Tự tìm Camera trước, hoặc kiểm tra lại địa chỉ.'),
  DEVICE_NOT_FOUND: msg('Không tìm thấy Camera trong mạng công trường. Hãy kiểm tra nguồn điện và kết nối mạng, hoặc chọn Kết nối bằng cách khác.'),
  AUTH_FAILED: msg('Tên đăng nhập hoặc mật khẩu Camera không đúng. Hãy kiểm tra tài khoản được cấp cho Camera (không dùng mật khẩu mặc định).'),
  NETWORK_UNREACHABLE: msg('Không nối được tới Camera. Kiểm tra nguồn điện, dây mạng / Wi-Fi / sóng 4G của Camera.'),
  VIDEO_UNAVAILABLE: msg('Camera chưa cấp được hình ảnh. Thử lại hoặc chọn kênh / luồng khác.'),
  CODEC_UNSUPPORTED: msg('Camera đang dùng chuẩn nén trình duyệt không phát được. Hãy đặt luồng phụ của Camera sang H.264 rồi thử lại.'),
  CLOUD_AUTH_REQUIRED: msg('Cần cấp quyền nền tảng đám mây của hãng cho dự án (tài khoản nền tảng mở chính thức).'),
  CLOUD_PROVIDER_UNSUPPORTED: msg('Mẫu Camera / nền tảng này chưa được hỗ trợ kết nối chính thức. Hãy dùng kết nối trong mạng công trường nếu Camera cho phép.'),
  RATE_LIMITED: msg('Đường truyền đã đủ số luồng xem. Đóng bớt ô xem hoặc dùng chất lượng thấp.'),
  TIMEOUT: msg('Camera hoặc máy thu thập không trả lời kịp thời. Kiểm tra mạng rồi thử lại.'),
  INTERNAL_ERROR: msg('Lỗi hệ thống khi kết nối Camera. Thử lại sau.'),
  ALREADY_REGISTERED: msg('Camera này đã có trong dự án – hãy dùng Camera hiện có.'),
}
export const camError = (code: string | null | undefined) => code ? (CAM_ERR[code] ? tx(CAM_ERR[code]) : code) : ''

export const TRANSPORTS: { code: string; label: MsgRef }[] = [
  { code: 'FIXED_INTERNET', label: msg('Internet cố định') }, { code: 'FIBER', label: msg('Cáp quang') },
  { code: 'CELLULAR', label: msg('4G / 5G') }, { code: 'LAN', label: msg('Mạng nội bộ công trường') },
]
export const BRANDS = ['HIKVISION', 'DAHUA', 'KBVISION', 'IMOU', 'ONVIF']
export const brandName = (b: string) => b === 'ONVIF' ? tx('Hãng khác (ONVIF)') : b === 'HIKVISION' ? 'Hikvision' : b === 'DAHUA' ? 'Dahua' : b === 'KBVISION' ? 'KBVISION' : b === 'IMOU' ? 'Imou' : b
