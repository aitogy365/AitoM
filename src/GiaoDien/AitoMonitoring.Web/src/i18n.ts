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
}

const dicts: Record<Lang, Dict> = { vi, en }

export const LangContext = createContext<Lang>('vi')
export function useT() {
  const lang = useContext(LangContext)
  return (k: Key) => dicts[lang][k]
}
