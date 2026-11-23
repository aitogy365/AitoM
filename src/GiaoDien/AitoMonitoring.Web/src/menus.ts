import type { Role } from './api'
import type { Key } from './i18n'

// REQ-ARC-001: 17 mục cấp một cho AITOGY, đúng thứ tự. REQ-ARC-002: 7 mục cho khách hàng, không có cấu hình/quản trị.
export interface MenuItem { id: string; label: Key; ready: boolean }

const all: MenuItem[] = [
  { id: 'tong-quan', label: 'm01', ready: true },
  { id: 'ban-do', label: 'm02', ready: false },
  { id: 'diem-quan-trac', label: 'm03', ready: false },
  { id: 'khach-hang-du-an', label: 'm04', ready: true },
  { id: 'tram-thiet-bi', label: 'm05', ready: false },
  { id: 'ho-so-thiet-bi', label: 'm06', ready: false },
  { id: 'du-lieu', label: 'm07', ready: false },
  { id: 'ky-thuat', label: 'm08', ready: false },
  { id: 'phan-tich', label: 'm09', ready: false },
  { id: 'mo-hinh-so', label: 'm10', ready: false },
  { id: 'tro-ly-ai', label: 'm11', ready: false },
  { id: 'bao-cao', label: 'm12', ready: false },
  { id: 'bao-tri', label: 'm13', ready: false },
  { id: 'hien-truong', label: 'm14', ready: false },
  { id: 'canh-bao', label: 'm15', ready: false },
  { id: 'van-hanh', label: 'm16', ready: false },
  { id: 'he-thong', label: 'm17', ready: true },
]

const viewerOrder = ['tong-quan', 'ban-do', 'diem-quan-trac', 'du-lieu', 'phan-tich', 'canh-bao', 'bao-cao']

export function menusFor(role: Role): MenuItem[] {
  return role === 'AITOGY_ADMIN' ? all : viewerOrder.map(id => all.find(m => m.id === id)!)
}
