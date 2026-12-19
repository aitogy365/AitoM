// GD-1 – Bộ biểu tượng (hồ sơ giao diện v3, trang 1.3 + mục D, chủ dự án chấp nhận 16/12/2026): Lucide, nét 1,75, MỘT NGHĨA – MỘT BIỂU TƯỢNG.
// Không gắn biểu tượng cho: thẻ (tab), chip lọc, nút khoảng thời gian, ô nhập số, nút Hủy, lựa chọn phân loại.
import * as L from 'lucide-react'
import type { LucideIcon } from 'lucide-react'

export const ICON_STROKE = 1.75

export { COMMAND_ICONS, MENU_ICONS, type CommandName } from './icons-bang'
import { COMMAND_ICONS, type CommandName } from './icons-bang'

const comp = (name: string): LucideIcon => ((L as unknown as Record<string, LucideIcon>)[name]) ?? L.Info

/** Biểu tượng theo tên Lucide; cỡ chuẩn 14 / 16 / 18 / 22 px, nét 1,75, theo màu chữ. */
export function Icon({ name, size = 16, className }: { name: keyof typeof L | string; size?: 14 | 16 | 18 | 22 | number; className?: string }) {
  const C = comp(name)
  return <C className={'ico' + (className ? ' ' + className : '')} size={size} strokeWidth={ICON_STROKE} aria-hidden="true" />
}

/** Biểu tượng theo TÊN LỆNH (bảng D) – dùng cho nút: <CmdIcon cmd="Tiếp nhận" />. */
export function CmdIcon({ cmd, size = 16 }: { cmd: CommandName; size?: number }) {
  return <Icon name={COMMAND_ICONS[cmd]} size={size} />
}
