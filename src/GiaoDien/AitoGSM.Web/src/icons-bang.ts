// GD-1 – bảng D của hồ sơ giao diện v3: tên lệnh → biểu tượng Lucide (khóa là tên lệnh tiếng Việt để đối chiếu hồ sơ, không hiển thị).
import type * as L from 'lucide-react'

/** Tên lệnh trên giao diện → tên biểu tượng Lucide (đúng bảng D). */
export const COMMAND_ICONS = {
  'Tổng quan': 'LayoutDashboard', 'Bản đồ': 'Map', 'Dữ liệu': 'ChartLine', 'Cảnh báo': 'Siren', 'Dam Safe': 'ShieldCheck',
  'Kết nối thiết bị': 'Router', 'Cài đặt': 'Settings', 'Tools kỹ thuật': 'Calculator',
  'Đóng…': 'Archive', 'Mở trang Cảnh báo': 'ArrowUpRight', 'Tùy chọn…': 'CalendarRange', 'Camera': 'Cctv',
  'Xem dữ liệu': 'ChartLine', 'Tiếp nhận': 'CheckCheck', 'Tiếp nhận cảnh báo': 'CheckCheck', 'Trang trước': 'ChevronLeft', 'Trang sau': 'ChevronRight',
  'đã kiểm': 'CircleCheck', 'Thông số cho kỹ thuật viên': 'ClipboardList', 'Dán từ Excel': 'ClipboardPaste',
  'Ghi kiểm tra hiện trường': 'ClipboardPenLine', 'Chép cả phiếu': 'Copy', 'Chép': 'Copy', 'Chép kết quả': 'Copy',
  'Xuất bản tin trạng thái': 'Download', 'Xuất dữ liệu': 'Download', 'Tải xuống': 'Download', 'Xuất báo cáo Word': 'Download', 'PDF': 'Download',
  'Xem': 'Eye', 'Lập báo cáo': 'FilePenLine', 'Tạo bản nháp': 'FilePenLine', 'Mở tệp mẫu': 'FileSpreadsheet', 'Về công trình': 'Focus',
  'Đo ngay': 'Gauge', 'Nền bản đồ': 'Layers', 'Gán ngay': 'Link2', 'Gán': 'Link2', 'Áp cho nhiều cảm biến…': 'ListPlus',
  'Điểm đo': 'MapPin', 'Toàn màn hình': 'Maximize', 'Thu nhỏ': 'Minus', 'Bản vẽ': 'PencilRuler', 'Chạy phân tích': 'Play', 'Bình sai': 'Play',
  'Vẽ thêm đại lượng': 'Plus', 'Thêm thiết bị': 'Plus', 'Thêm điểm gốc': 'Plus', 'Phóng to': 'Plus', 'In phiếu (PDF)': 'Printer',
  'Dò datalogger': 'Radar', 'Thiết bị': 'Router', 'Đo khoảng cách': 'Ruler', 'Lưu nháp': 'Save', 'Xem xét': 'ScanSearch', 'Tìm': 'Search',
  'Gửi phê duyệt': 'Send', 'Lưu và gửi duyệt': 'Send', 'Cài đặt biểu đồ': 'SlidersHorizontal', 'Xóa…': 'Trash2', 'Đường đồng mức lún': 'Waves',
  'Đóng': 'X', 'Phóng vùng chọn': 'ZoomIn',
  // khung chung (01–16) và lệnh dùng chung khác
  'Thông báo': 'Bell', 'Hotline': 'Phone', 'Trợ lý': 'MessageCircleQuestion', 'Quay lại': 'ArrowLeft', 'Tiếp': 'ArrowRight',
  'Tài khoản': 'CircleUser', 'Xác thực hai lớp': 'ShieldUser', 'Chọn dự án': 'ChevronsUpDown', 'Đăng xuất': 'LogOut', 'Bảo mật': 'KeyRound', 'Mở rộng': 'PanelLeftOpen', 'Thu gọn': 'PanelLeftClose', 'Menu': 'Menu',
} as const satisfies Record<string, keyof typeof L>

export type CommandName = keyof typeof COMMAND_ICONS

/** Menu trái (khung chung 02–09). */
export const MENU_ICONS: Record<string, keyof typeof L> = {
  'tong-quan': 'LayoutDashboard', 'ban-do': 'Map', 'du-lieu': 'ChartLine', 'canh-bao': 'Siren', 'dam-safe': 'ShieldCheck',
  'ket-noi': 'Router', 'cai-dat': 'Settings', 'tools': 'Calculator',
}

