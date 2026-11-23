import { createContext, useContext } from 'react'
import type { Lang } from './api'

// Giao diện song ngữ Việt/Anh (PDP §7; REQ-SYS-016). Chỉ dịch nhãn giao diện – không dịch dữ liệu gốc.
const vi = {
  appName: 'AitoMonitoring',
  login: 'Đăng nhập', email: 'Email', password: 'Mật khẩu', signIn: 'Đăng nhập', signingIn: 'Đang đăng nhập…',
  loginFailed: 'Email hoặc mật khẩu không đúng, hoặc tài khoản đang bị khóa tạm thời.',
  logout: 'Đăng xuất', changePassword: 'Đổi mật khẩu', currentPassword: 'Mật khẩu hiện tại', newPassword: 'Mật khẩu mới',
  confirmPassword: 'Nhập lại mật khẩu mới', passwordMismatch: 'Mật khẩu nhập lại không khớp.', passwordChanged: 'Đã đổi mật khẩu.',
  passwordRule: 'Tối thiểu 12 ký tự.',
  save: 'Lưu', cancel: 'Hủy', close: 'Đóng', create: 'Tạo', loading: 'Đang tải…', none: 'Chưa có dữ liệu.',
  networkError: 'Không kết nối được máy chủ.', serverError: 'Lỗi máy chủ', errorRef: 'Mã tra cứu',
  roleAdmin: 'AITOGY', roleViewer: 'Khách hàng',
  notYet: 'Chức năng này chưa được triển khai.',
  notYetDetail: 'Theo lệnh giao, menu này được xây dựng ở các giai đoạn G2–G5. Mục đặt sẵn để giữ đúng cấu trúc 17/7 menu.',
  // Menu
  m01: 'Tổng quan', m02: 'Bản đồ', m03: 'Điểm quan trắc', m04: 'Khách hàng & Dự án', m05: 'Trạm & Thiết bị', m06: 'Hồ sơ thiết bị',
  m07: 'Dữ liệu', m08: 'Kỹ thuật', m09: 'Phân tích', m10: 'Mô hình số', m11: 'Trợ lý AI', m12: 'Báo cáo', m13: 'Bảo trì',
  m14: 'Hiện trường', m15: 'Cảnh báo', m16: 'Vận hành', m17: 'Hệ thống',
  // Tổng quan
  yourProjects: 'Dự án', overviewNote: 'Bảng tổng quan đầy đủ (trạng thái, cảnh báo, dữ liệu mới nhất) thuộc giai đoạn G4.',
  code: 'Mã', name: 'Tên', timezone: 'Múi giờ', customer: 'Khách hàng', projects: 'Dự án', status: 'Trạng thái',
  // Menu 04
  tabCustomers: 'Khách hàng', tabProjects: 'Dự án', newCustomer: 'Thêm khách hàng', newProject: 'Thêm dự án',
  selectItem: 'Chọn một mục ở danh sách bên trái để xem chi tiết.', projectCount: 'Số dự án',
  customerId: 'ID khách hàng', projectId: 'ID dự án', viewersWithAccess: 'Tài khoản khách hàng được xem',
  grantsManagedIn: 'Cấp/thu hồi quyền thực hiện tại Hệ thống › Tài khoản & Quyền (REQ-ORG-009).',
  timezoneHint: 'Mã IANA, ví dụ Asia/Ho_Chi_Minh. Múi giờ quyết định kỳ báo cáo và hiển thị của dự án.',
  search: 'Tìm…', active: 'Hoạt động', disabled: 'Đã khóa',
  // Menu 17
  tabSettings: 'Thiết lập', tabAccounts: 'Tài khoản & Quyền', tabAudit: 'Nhật ký & Bảo mật',
  newAccount: 'Thêm tài khoản', displayName: 'Tên hiển thị', role: 'Vai trò', language: 'Ngôn ngữ',
  roleHelp: 'Chỉ có hai vai trò: AITOGY (toàn quyền) và Khách hàng (xem + tải dự án được cấp của chính khách hàng đó).',
  grantedProjects: 'Dự án được cấp', grantProject: 'Cấp quyền xem dự án', revoke: 'Thu hồi', grant: 'Cấp quyền',
  reason: 'Lý do', reasonRequired: 'Cần nhập lý do.', resetPassword: 'Đặt lại mật khẩu', disable: 'Khóa', enable: 'Mở khóa',
  fullAccess: 'Toàn quyền mọi dự án', tempPasswordTitle: 'Mật khẩu tạm', copy: 'Sao chép', copied: 'Đã sao chép',
  tempPasswordWarn: 'Mật khẩu chỉ hiển thị MỘT lần. Gửi cho người dùng qua kênh riêng và yêu cầu đổi sau lần đăng nhập đầu.',
  confirmReset: 'Đặt lại mật khẩu sẽ đăng xuất mọi phiên của tài khoản này. Tiếp tục?',
  noProjectsForCustomer: 'Khách hàng này chưa có dự án nào để cấp.', you: 'bạn',
  // Menu 07
  tabObservations: 'Quan trắc', tabQualityLog: 'Chất lượng & Nhật ký', samples: 'mẫu', quarantinedShort: 'cách ly',
  exportCsv: 'Xuất CSV', rawNote: 'Giá trị gốc từ thiết bị (lớp RAW), chưa qua tính toán kỹ thuật. Giờ theo múi giờ dự án.',
  shown: 'Đang hiển thị', truncated: 'Bị cắt – thu hẹp khoảng thời gian', noData: 'Không có số liệu trong khoảng này.',
  measuredAt: 'Thời điểm đo', value: 'Giá trị', timeSource: 'Nguồn giờ', qualityNote: 'Ghi chú chất lượng', receivedAt: 'Máy chủ nhận',
  clockDevice: 'Đồng hồ thiết bị', clockCollector: 'Giờ collector', reconciliation: 'Đối soát PostgreSQL ↔ ClickHouse', accepted: 'đã nhận',
  matched: 'Khớp', mismatch: 'Lệch – đang chờ đồng bộ hoặc cần kiểm tra', notReconciled: 'Chưa đối soát được',
  reconcileNote: 'Số mẫu đã nhận (PostgreSQL) so với số mẫu đã lưu vào kho chuỗi thời gian (ClickHouse) trong khoảng đã chọn.',
  quarantinedSamples: 'Mẫu bị cách ly', batches: 'Lô đã nhận', rawArtifacts: 'Bản tin gốc thiết bị',
  // Menu 05
  project: 'Dự án', selectProject: 'Chọn dự án', tabStations: 'Trạm', tabDevices: 'Thiết bị', tabSignals: 'Kênh & Tín hiệu',
  newStation: 'Thêm trạm', newDevice: 'Khai báo thiết bị', assignDevice: 'Gán vào trạm', devicesInStation: 'Thiết bị tại trạm',
  manufacturer: 'Hãng', model: 'Model', serial: 'Số serial', firmware: 'Firmware', profile: 'Hồ sơ thiết bị', transport: 'Tuyến truyền',
  clockTimezone: 'Múi giờ đồng hồ thiết bị', clockTzHint: 'Chỉ điền khi đã xác minh tại thiết bị. Để trống: dữ liệu theo giờ thiết bị sẽ chờ, không tự đoán.',
  connection: 'Kết nối', connectionHint: 'Chỉ điền giá trị đã xác minh tại hiện trường. Không nhập mật khẩu ở đây.',
  channels: 'Kênh', addChannel: 'Thêm kênh', channelCode: 'Mã kênh', signalKind: 'Loại tín hiệu', unassigned: 'Chưa gán trạm',
  collectors: 'Collector (danh tính máy)', issueToken: 'Cấp token collector', revokeToken: 'Thu hồi', tokenTitle: 'Token collector',
  tokenWarn: 'Token chỉ hiển thị MỘT lần. Lưu vào tệp token của collector (chỉ tài khoản chạy dịch vụ đọc được); không gửi qua chat/email.',
  lastHeartbeat: 'Heartbeat gần nhất', health: 'Sức khỏe', diagnostics: 'Chẩn đoán gần đây', unregisteredDevices: 'Thiết bị gửi tới nhưng chưa đăng ký',
  approval: 'Phê duyệt', approved: 'Đã duyệt', blocked: 'Khóa – chờ tài liệu hãng',
  linkChannel: 'Nối kênh → phép đo', measurement: 'Phép đo', newMeasurement: 'Phép đo mới', quantity: 'Đại lượng', newQuantity: 'Đại lượng mới',
  dimension: 'Thứ nguyên', unit: 'Đơn vị gốc', effectiveFrom: 'Hiệu lực từ', effectiveTo: 'Đến', revision: 'Phiên bản', collector: 'Collector', channel: 'Kênh', device: 'Thiết bị',
  signalsHint: 'Một kênh có thể có nhiều nguồn (vd. dây rung: tần số Hz và nhiệt độ °C); mỗi nguồn nối một phép đo theo thời gian hiệu lực.',
  noProject: 'Chưa có dự án. Tạo dự án ở Menu 04 trước.', mustSelect: 'Chọn đủ các mục.', none2: '—',
} as const

export type Key = keyof typeof vi
type Dict = Record<Key, string>

const en: Dict = {
  appName: 'AitoMonitoring',
  login: 'Sign in', email: 'Email', password: 'Password', signIn: 'Sign in', signingIn: 'Signing in…',
  loginFailed: 'Incorrect email or password, or the account is temporarily locked.',
  logout: 'Sign out', changePassword: 'Change password', currentPassword: 'Current password', newPassword: 'New password',
  confirmPassword: 'Repeat new password', passwordMismatch: 'Passwords do not match.', passwordChanged: 'Password changed.',
  passwordRule: 'At least 12 characters.',
  save: 'Save', cancel: 'Cancel', close: 'Close', create: 'Create', loading: 'Loading…', none: 'No data yet.',
  networkError: 'Cannot reach the server.', serverError: 'Server error', errorRef: 'Reference',
  roleAdmin: 'AITOGY', roleViewer: 'Customer',
  notYet: 'This function is not implemented yet.',
  notYetDetail: 'Per the work order this menu is built in stages G2–G5. The entry is reserved to keep the 17/7 menu structure.',
  m01: 'Overview', m02: 'Map', m03: 'Monitoring points', m04: 'Customers & Projects', m05: 'Stations & Devices', m06: 'Device records',
  m07: 'Data', m08: 'Engineering', m09: 'Analysis', m10: 'Digital model', m11: 'AI assistant', m12: 'Reports', m13: 'Maintenance',
  m14: 'Field', m15: 'Alarms', m16: 'Operations', m17: 'System',
  yourProjects: 'Projects', overviewNote: 'The full overview (status, alarms, latest data) is part of stage G4.',
  code: 'Code', name: 'Name', timezone: 'Time zone', customer: 'Customer', projects: 'Projects', status: 'Status',
  tabCustomers: 'Customers', tabProjects: 'Projects', newCustomer: 'Add customer', newProject: 'Add project',
  selectItem: 'Select an item on the left to see details.', projectCount: 'Projects',
  customerId: 'Customer ID', projectId: 'Project ID', viewersWithAccess: 'Customer accounts with access',
  grantsManagedIn: 'Grants are managed in System › Accounts & Access (REQ-ORG-009).',
  timezoneHint: 'IANA code, e.g. Asia/Ho_Chi_Minh. The time zone drives the project reporting periods and display.',
  search: 'Search…', active: 'Active', disabled: 'Disabled',
  tabSettings: 'Settings', tabAccounts: 'Accounts & Access', tabAudit: 'Audit & Security',
  newAccount: 'Add account', displayName: 'Display name', role: 'Role', language: 'Language',
  roleHelp: 'There are only two roles: AITOGY (full access) and Customer (view + download granted projects of their own customer).',
  grantedProjects: 'Granted projects', grantProject: 'Grant project access', revoke: 'Revoke', grant: 'Grant',
  reason: 'Reason', reasonRequired: 'A reason is required.', resetPassword: 'Reset password', disable: 'Disable', enable: 'Enable',
  fullAccess: 'Full access to all projects', tempPasswordTitle: 'Temporary password', copy: 'Copy', copied: 'Copied',
  tempPasswordWarn: 'This password is shown ONCE. Send it to the user over a private channel and ask them to change it after first sign-in.',
  confirmReset: 'Resetting the password signs out every session of this account. Continue?',
  noProjectsForCustomer: 'This customer has no projects to grant yet.', you: 'you',
  tabObservations: 'Observations', tabQualityLog: 'Quality & Log', samples: 'samples', quarantinedShort: 'quarantined',
  exportCsv: 'Export CSV', rawNote: 'Source values from the device (RAW layer), not yet engineering-processed. Times in project time zone.',
  shown: 'Showing', truncated: 'Truncated – narrow the time range', noData: 'No data in this range.',
  measuredAt: 'Measured at', value: 'Value', timeSource: 'Time source', qualityNote: 'Quality note', receivedAt: 'Server received',
  clockDevice: 'Device clock', clockCollector: 'Collector time', reconciliation: 'PostgreSQL ↔ ClickHouse reconciliation', accepted: 'accepted',
  matched: 'Matched', mismatch: 'Mismatch – pending sync or needs checking', notReconciled: 'Could not reconcile',
  reconcileNote: 'Samples accepted (PostgreSQL) versus samples stored in the time-series store (ClickHouse) for the selected range.',
  quarantinedSamples: 'Quarantined samples', batches: 'Received batches', rawArtifacts: 'Raw device messages',
  project: 'Project', selectProject: 'Select project', tabStations: 'Stations', tabDevices: 'Devices', tabSignals: 'Channels & Signals',
  newStation: 'Add station', newDevice: 'Register device', assignDevice: 'Assign to station', devicesInStation: 'Devices at station',
  manufacturer: 'Manufacturer', model: 'Model', serial: 'Serial number', firmware: 'Firmware', profile: 'Device profile', transport: 'Transport',
  clockTimezone: 'Device clock time zone', clockTzHint: 'Fill in only after verifying on the device. Empty: device-clock data waits, never guessed.',
  connection: 'Connection', connectionHint: 'Enter only values verified on site. Do not enter passwords here.',
  channels: 'Channels', addChannel: 'Add channel', channelCode: 'Channel code', signalKind: 'Signal kind', unassigned: 'Not assigned to a station',
  collectors: 'Collectors (machine identities)', issueToken: 'Issue collector token', revokeToken: 'Revoke', tokenTitle: 'Collector token',
  tokenWarn: 'The token is shown ONCE. Store it in the collector token file (readable only by the service account); never send by chat/email.',
  lastHeartbeat: 'Last heartbeat', health: 'Health', diagnostics: 'Recent diagnostics', unregisteredDevices: 'Devices sending but not registered',
  approval: 'Approval', approved: 'Approved', blocked: 'Blocked – awaiting vendor docs',
  linkChannel: 'Link channel → measurement', measurement: 'Measurement', newMeasurement: 'New measurement', quantity: 'Quantity', newQuantity: 'New quantity',
  dimension: 'Dimension', unit: 'Canonical unit', effectiveFrom: 'Effective from', effectiveTo: 'To', revision: 'Revision', collector: 'Collector', channel: 'Channel', device: 'Device',
  signalsHint: 'A channel may carry several sources (e.g. vibrating wire: frequency Hz and temperature °C); each source links one measurement over time.',
  noProject: 'No projects yet. Create one in menu 04 first.', mustSelect: 'Select all fields.', none2: '—',
}

const dicts: Record<Lang, Dict> = { vi, en }

export const LangContext = createContext<Lang>('vi')
export function useT() {
  const lang = useContext(LangContext)
  return (k: Key) => dicts[lang][k]
}
