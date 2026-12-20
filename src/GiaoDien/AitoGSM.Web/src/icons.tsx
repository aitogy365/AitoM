// GD-1 – Bộ biểu tượng (hồ sơ giao diện v3, trang 1.3 + mục D, chủ dự án chấp nhận 16/12/2026): Lucide, nét 1,75, MỘT NGHĨA – MỘT BIỂU TƯỢNG.
// Không gắn biểu tượng cho: thẻ (tab), chip lọc, nút khoảng thời gian, ô nhập số, nút Hủy, lựa chọn phân loại.
// Nhập TỪNG biểu tượng (không «import *») để gói đầu chỉ chứa biểu tượng đang dùng – thêm biểu tượng mới: thêm vào ICON_SET.
import {
  Archive, ArrowLeft, ArrowRight, ArrowUpRight, Bell, Calculator, CalendarRange, Cctv, ChartLine, CheckCheck, ChevronDown, ChevronLeft, ChevronRight, Circle, CircleCheck,
  ClipboardList, ClipboardPaste, ClipboardPenLine, Copy, Cpu, Crosshair, Download, Eye, FilePenLine, FileSpreadsheet, Focus, Folder, Gauge, Info, KeyRound, Layers,
  LayoutDashboard, Link2, ListPlus, Lock, LogOut, Map, MapPin, Maximize, Menu, MessageCircleQuestion, Minus, PanelLeftClose, PanelLeftOpen, PencilRuler, Phone, Play, Plus,
  Printer, Radar, Router, Ruler, Save, ScanSearch, Search, Send, Settings, ShieldCheck, Sigma, Siren, SlidersHorizontal, Thermometer, Trash2, TriangleAlert, User, Waves,
  X, ZoomIn, type LucideIcon,
  // GD-v3 1.x – khung: ô chọn dự án, tài khoản, xác thực hai lớp
  ChevronsUpDown, CircleUser, ShieldUser,
  // GD-v3 7.x (Đồ họa – bộ bản vẽ): Vừa khung, Bắt điểm, Đặt cảm biến, Vẽ thêm, Thêm bản vẽ, tải tệp, mặt cắt ngang, tay kéo, phóng tới, tuyến
  Scan, Magnet, MapPinPlus, Pencil, FilePlus, FileUp, Rows3, GripVertical, LocateFixed, Spline,
} from 'lucide-react'

export const ICON_STROKE = 1.75

export { COMMAND_ICONS, MENU_ICONS, type CommandName } from './icons-bang'
import { COMMAND_ICONS, type CommandName } from './icons-bang'

/** Các biểu tượng có trong gói (tên Lucide → thành phần). */
export const ICON_SET: Record<string, LucideIcon> = {
  Archive, ArrowLeft, ArrowRight, ArrowUpRight, Bell, Calculator, CalendarRange, Cctv, ChartLine, CheckCheck, ChevronDown, ChevronLeft, ChevronRight, Circle, CircleCheck,
  ClipboardList, ClipboardPaste, ClipboardPenLine, Copy, Cpu, Crosshair, Download, Eye, FilePenLine, FileSpreadsheet, Focus, Folder, Gauge, Info, KeyRound, Layers,
  LayoutDashboard, Link2, ListPlus, Lock, LogOut, Map, MapPin, Maximize, Menu, MessageCircleQuestion, Minus, PanelLeftClose, PanelLeftOpen, PencilRuler, Phone, Play, Plus,
  Printer, Radar, Router, Ruler, Save, ScanSearch, Search, Send, Settings, ShieldCheck, Sigma, Siren, SlidersHorizontal, Thermometer, Trash2, TriangleAlert, User, Waves,
  X, ZoomIn,
  ChevronsUpDown, CircleUser, ShieldUser,
  Scan, Magnet, MapPinPlus, Pencil, FilePlus, FileUp, Rows3, GripVertical, LocateFixed, Spline, // GD-v3 7.x Đồ họa
}

/** Biểu tượng theo tên Lucide; cỡ chuẩn 14 / 16 / 18 / 22 px, nét 1,75, theo màu chữ. Tên chưa có trong ICON_SET → Info. */
export function Icon({ name, size = 16, className }: { name: string; size?: 14 | 16 | 18 | 22 | number; className?: string }) {
  const C = ICON_SET[name] ?? Info
  return <C className={'ico' + (className ? ' ' + className : '')} size={size} strokeWidth={ICON_STROKE} aria-hidden="true" />
}

/** Biểu tượng theo TÊN LỆNH (bảng D) – dùng cho nút: <CmdIcon cmd="Tiếp nhận" />. */
export function CmdIcon({ cmd, size = 16 }: { cmd: CommandName; size?: number }) {
  return <Icon name={COMMAND_ICONS[cmd]} size={size} />
}
