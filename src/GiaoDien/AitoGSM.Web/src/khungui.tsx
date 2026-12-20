// GD-v3 1.x – thành phần dùng chung của khung (hồ sơ v3 – 1.1, 1.2):
//  · Đầu trang: đường dẫn «Nhóm › Dự án» + tiêu đề trang (do khung vẽ) + vùng nút lệnh bên phải. Trang nào muốn đặt nút lệnh ở đầu trang:
//      <PageActions><button className="primary">…</button></PageActions>
//    (trang chưa dùng thì vùng nút để trống – tương thích ngược). Đổi tiêu đề riêng: <PageTitle title="…" />.
//  · Nhãn trạng thái kèm biểu tượng: <TrangThai status="ALARM" level="RED">Đỏ · 3 vượt ngưỡng</TrangThai>.
import { createContext, useContext, useEffect, useState, type ReactNode } from 'react'
import { createPortal } from 'react-dom'
import { hinhTrangThai } from './khung'

interface PageHeadCtx { actionsEl: HTMLElement | null; setTitle: (t: string | null) => void }
const Ctx = createContext<PageHeadCtx>({ actionsEl: null, setTitle: () => undefined })
export const PageHeadContext = Ctx

/** Khung cung cấp: phần tử vùng nút đầu trang + hàm đổi tiêu đề. */
export function PageHeadProvider({ actionsEl, setTitle, children }: { actionsEl: HTMLElement | null; setTitle: (t: string | null) => void; children: ReactNode }) {
  return <Ctx.Provider value={{ actionsEl, setTitle }}>{children}</Ctx.Provider>
}

/** Nút lệnh ở bên phải đầu trang (mỗi vùng tối đa một nút chính – hồ sơ 1.1). Ngoài khung (vd. trang công khai) thì vẽ tại chỗ. */
export function PageActions({ children }: { children: ReactNode }) {
  const { actionsEl } = useContext(Ctx)
  return actionsEl ? createPortal(children, actionsEl) : <div className="page-actions-inline">{children}</div>
}

/** Đổi tiêu đề đầu trang khi trang đang mở (vd. tên cảm biến); rời trang → trả về tiêu đề mặc định. */
export function PageTitle({ title }: { title: string }) {
  const { setTitle } = useContext(Ctx)
  useEffect(() => { setTitle(title); return () => setTitle(null) }, [title, setTitle])
  return null
}

/** Hook tiện dùng trong khung: phần tử vùng nút (ref callback) – đặt state để portal vẽ lại khi phần tử gắn vào DOM. */
export function useActionsSlot(): [HTMLElement | null, (el: HTMLElement | null) => void] {
  const [el, setEl] = useState<HTMLElement | null>(null)
  return [el, setEl]
}

/**
 * Nhãn trạng thái dùng chung (hồ sơ 1.1 – «luôn kèm nhãn và biểu tượng, không chỉ màu»): ▲ Đỏ/Cam/Vàng · ● Không vượt ngưỡng ·
 * vòng nét đứt Mất dữ liệu · viền nét đứt Chưa cấu hình ngưỡng · Chờ gán cảm biến (nền xanh). Chữ do nơi gọi truyền vào (đã chuyển ngữ).
 */
export function TrangThai({ status, level, children, title }: { status: string; level?: string | null; children: ReactNode; title?: string }) {
  return <span className={'st st-' + hinhTrangThai(status, level)} title={title}><i className="st-ico" aria-hidden="true" />{children}</span>
}
