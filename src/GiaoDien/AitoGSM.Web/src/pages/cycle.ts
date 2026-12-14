import { tx } from '../lang/tx'

/** Tần suất quan trắc chọn sẵn (giây) – khớp máy chủ (ProjectPlanEndpoints.Intervals). Đo đúng mốc tròn theo giờ dự án, đo xong gửi luôn. */
export const INTERVALS = [60, 300, 600, 900, 1800, 3600, 7200, 10800, 21600, 43200, 86400]
export const cycleText = (s: number) => s < 60 ? tx('{a} giây', { a: s }) : s < 3600 ? tx('{a} phút', { a: s / 60 }) : s < 86400 ? tx('{a} giờ', { a: s / 3600 }) : tx('{a} ngày', { a: s / 86400 })
