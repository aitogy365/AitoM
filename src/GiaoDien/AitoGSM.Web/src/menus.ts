import type { Role } from './api'
import type { Key } from './i18n'
import { msg, type MsgRef } from './lang/tx'

// QĐ đơn giản hóa 24/11/2026 (thay REQ-ARC-001/002): menu theo công việc. Mục chưa làm thì không hiện.
// Các màn chi tiết cũ (điểm, trạm/kênh, hồ sơ thiết bị, hệ số & công thức, khách hàng/dự án) nằm trong "Cài đặt".
export interface MenuItem { id: string; label: Key; ready: boolean }

// QĐ chủ dự án 26/11/2026: CHỈ 3 mục – Bản đồ (cột phải = Tổng quan), Dữ liệu, Cài đặt. Truyền dữ liệu về cơ quan đã gộp vào Cài đặt › Dự án.
// Dữ liệu = Số liệu · Phân tích · Báo cáo; Cài đặt gồm Dự án, Cảnh báo, Bảo trì, Tài khoản… Khách hàng: Bản đồ + Dữ liệu (không có Cài đặt).
// Giai đoạn C (chủ dự án 15/12/2026): Tổng quan nhẹ làm trang đầu (Bản đồ 1,2 MB tải khi bấm) + Kết nối (AITOGY) – "AitoGSM là máy chủ".
const all: MenuItem[] = [
  { id: 'tong-quan', label: 'mOverview', ready: true },
  { id: 'ban-do', label: 'm02', ready: true },
  { id: 'du-lieu', label: 'm07', ready: true },
  { id: 'canh-bao', label: 'mAlarms', ready: true }, // GD-2 (hồ sơ giao diện v3 – khung 05): menu cấp 1 cho mọi vai trò
  { id: 'dam-safe', label: 'mDamSafe', ready: true }, // AitoDam Safety (chủ dự án 30/11/2026, QĐ Q4) – khách hàng xem đầy đủ (Q2)
  { id: 'ket-noi', label: 'mConnect', ready: true },
  { id: 'cai-dat', label: 'mSetup', ready: true },
  { id: 'tools', label: 'mTools', ready: true }, // Tools công khai miễn phí (chủ dự án 27/11/2026)
]
const viewerOrder = ['tong-quan', 'ban-do', 'du-lieu', 'canh-bao', 'dam-safe', 'tools']

export function menusFor(role: Role): MenuItem[] {
  return role === 'AITOGY_ADMIN' ? all : viewerOrder.map(id => all.find(m => m.id === id)!)
}

// GD-v3 1.x (hồ sơ v3 – 1.2 «Menu theo nhóm»): 4 nhóm có tiêu đề GIÁM SÁT · AN TOÀN ĐẬP · HỆ THỐNG · CÔNG CỤ; khách hàng không thấy nhóm Hệ thống.
export type MenuGroupId = 'giam-sat' | 'an-toan-dap' | 'he-thong' | 'cong-cu'
export const MENU_GROUPS: { id: MenuGroupId; label: MsgRef; items: string[] }[] = [
  { id: 'giam-sat', label: msg('Giám sát'), items: ['tong-quan', 'ban-do', 'du-lieu', 'canh-bao'] },
  { id: 'an-toan-dap', label: msg('An toàn đập'), items: ['dam-safe'] },
  { id: 'he-thong', label: msg('Hệ thống'), items: ['ket-noi', 'cai-dat'] },
  { id: 'cong-cu', label: msg('Công cụ'), items: ['tools'] },
]
/** Nhóm của một mục menu (đường dẫn «Nhóm › Dự án» ở đầu trang). */
export const groupOf = (menuId: string) => MENU_GROUPS.find(g => g.items.includes(menuId)) ?? MENU_GROUPS[0]
/** Chia các mục menu (đã lọc theo vai trò / dự án) thành nhóm; nhóm rỗng bị bỏ. */
export function groupMenus<T extends { id: string }>(items: readonly T[]): { id: MenuGroupId; label: MsgRef; items: T[] }[] {
  return MENU_GROUPS.map(g => ({ id: g.id, label: g.label, items: g.items.map(id => items.find(m => m.id === id)).filter((m): m is T => !!m) }))
    .filter(g => g.items.length > 0)
}

/** Tên thẻ con trên đường dẫn (#/menu/the-con) – nút "← Quay lại" ghi đúng tên màn hình trước. */
export const SUB_LABELS: Record<string, MsgRef> = {
  'bao-cao': msg('Báo cáo'), 'canh-bao': msg('Cảnh báo'), 'lich-su-canh-bao': msg('Lịch sử cảnh báo'), 'bat-thuong': msg('Duyệt bất thường'), 'lich-su': msg('Lịch sử'), 'cai-nguong': msg('Cài ngưỡng'),
  'bao-tri': msg('Bảo trì'), 'nhap-so-lieu': msg('Nhập số liệu'), 'do-hoa': msg('Đồ họa'), '3d': msg('3D'), 'thu-vien': msg('Thư viện thiết bị'), 'cam-bien': msg('Cảm biến & kênh'), 'tai-khoan': msg('Tài khoản'), 'nhat-ky': msg('Nhật ký tiếp nhận'), 'thu-den': msg('Thư đến'), 'thung-rac': msg('Thùng rác'), 'tro-ly-ai': msg('Trợ lý AI'),
  'tong-quan': msg('Tổng quan'), 'su-kien': msg('Cảnh báo & sự kiện'), 'so-do': msg('Sơ đồ'), 'phan-tich': msg('Phân tích'), 'hien-truong': msg('Hiện trường & ca trực'),
  'cau-hinh': msg('Cấu hình đập'), 'thong-bao': msg('Kênh thông báo'),
}

/** Đường dẫn cũ (đã lưu dấu trang) → vị trí mới. */
export const LEGACY: Record<string, string> = {
  'truyen-du-lieu': 'cai-dat',
  'tram-thiet-bi': 'cai-dat', 'diem-quan-trac': 'cai-dat', 'khach-hang-du-an': 'cai-dat', 'cai-dat/du-an': 'cai-dat', 'cai-dat/nang-cao': 'cai-dat',
  'ho-so-thiet-bi': 'cai-dat/thu-vien', 'ky-thuat': 'cai-dat/he-so',
  'phan-tich': 'du-lieu/phan-tich', 'bao-cao': 'du-lieu/bao-cao', 'he-thong': 'cai-dat/tai-khoan',
  'bao-tri': 'cai-dat/bao-tri',
  // GD-2: Cảnh báo rời khỏi Cài đặt
  'cai-dat/canh-bao': 'canh-bao', 'cai-dat/lich-su-canh-bao': 'canh-bao/lich-su', 'cai-dat/bat-thuong': 'canh-bao/bat-thuong', 'cai-dat/cai-nguong': 'canh-bao/cai-nguong',
  'tools/hst': 'tools/ds-hst', 'tools/fc-dam': 'tools/ds-hst', // 30/11/2026: HST có lại trong Tools (lõi HST-2 của Dam Safe, nhập tay)
}
