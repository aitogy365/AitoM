import type { Role } from './api'
import type { Key } from './i18n'

// QĐ đơn giản hóa 24/11/2026 (thay REQ-ARC-001/002): menu theo công việc. Mục chưa làm thì không hiện.
// Các màn chi tiết cũ (điểm, trạm/kênh, hồ sơ thiết bị, hệ số & công thức, khách hàng/dự án) nằm trong "Cài đặt".
export interface MenuItem { id: string; label: Key; ready: boolean }

const all: MenuItem[] = [
  { id: 'tong-quan', label: 'm01', ready: true },
  { id: 'ban-do', label: 'm02', ready: true },
  { id: 'canh-bao', label: 'm15', ready: true },
  { id: 'du-lieu', label: 'm07', ready: true },
  { id: 'phan-tich', label: 'm09', ready: true },
  { id: 'bao-cao', label: 'm12', ready: true },
  { id: 'bao-tri', label: 'm13', ready: true },
  { id: 'cai-dat', label: 'mSetup', ready: true },
  { id: 'he-thong', label: 'm17', ready: true },
]
const viewerOrder = ['tong-quan', 'ban-do', 'canh-bao', 'du-lieu', 'phan-tich', 'bao-cao']

export function menusFor(role: Role): MenuItem[] {
  return role === 'AITOGY_ADMIN' ? all : viewerOrder.map(id => all.find(m => m.id === id)!)
}

/** Đường dẫn cũ (đã lưu dấu trang) → vị trí mới. */
export const LEGACY: Record<string, string> = {
  'tram-thiet-bi': 'cai-dat/nang-cao', 'diem-quan-trac': 'cai-dat/diem', 'khach-hang-du-an': 'cai-dat/du-an',
  'ho-so-thiet-bi': 'cai-dat/thu-vien', 'ky-thuat': 'cai-dat/he-so',
}
