import { Component, type ErrorInfo, type ReactNode } from 'react'
import { tx } from './lang/tx'

/**
 * RS-18 (rà soát 22/12/2026): khung bắt lỗi hiển thị cho MỘT trang. Trước đây không có ErrorBoundary nào – một lỗi khi vẽ (vd. đọc thuộc tính của
 * dữ liệu lỗi) gỡ CẢ ứng dụng khỏi trang, chỉ còn trang trắng. Nay chỉ vùng trang bị thay bằng thông báo; menu, chọn dự án, trang khác vẫn dùng được.
 * App gắn key theo đường dẫn → đổi trang là thử vẽ lại.
 */
export class KhungLoi extends Component<{ children: ReactNode }, { loi: unknown }> {
  state: { loi: unknown } = { loi: null }

  static getDerivedStateFromError(loi: unknown) { return { loi } }

  componentDidCatch(loi: unknown, info: ErrorInfo) {
    console.error('[AitoGSM] page render error', loi, info.componentStack)
  }

  render() {
    if (this.state.loi == null) return this.props.children
    return <div className="alert err" role="alert">
      <strong>{tx('Trang này gặp lỗi hiển thị.')}</strong>
      <p>{tx('Các trang khác vẫn dùng được. Tải lại trang để thử lại; nếu vẫn lỗi, báo AITOGY kèm thời điểm xảy ra.')}</p>
      <button type="button" className="button" onClick={() => window.location.reload()}>{tx('Tải lại')}</button>
    </div>
  }
}
