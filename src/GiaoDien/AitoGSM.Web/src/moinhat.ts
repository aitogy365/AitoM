// RS-19 (rà soát 22/12/2026): chỉ áp phản hồi của yêu cầu MỚI NHẤT – đổi dự án nhanh / tải lại chồng nhau thì phản hồi cũ về sau không ghi đè màn hình.

export interface BoYeuCau {
  /** Bắt đầu một yêu cầu; hàm trả về cho biết yêu cầu này còn là mới nhất (được phép áp kết quả) hay không. */
  bat: () => () => boolean
  /** Bỏ mọi yêu cầu đang chạy (rời trang / đổi dự án). */
  huy: () => void
}

export function boYeuCau(): BoYeuCau {
  let n = 0
  return {
    bat: () => { const my = ++n; return () => my === n },
    huy: () => { n++ },
  }
}
