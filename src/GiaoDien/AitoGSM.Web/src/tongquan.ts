// GD-6 (hồ sơ giao diện v3 – 2.1): chip lọc thẻ dự án. Trạng thái do máy chủ tính (B3) – không tự suy ra «Bình thường».
export interface DuAnTT { projectId: string; status: string }
export type ChipDuAn = 'all' | 'action' | 'config'

const ACTION = new Set(['ALARM', 'OFFLINE', 'STALE'])
const CONFIG = new Set(['AWAITING_ASSIGNMENT', 'NO_DATA', 'NOT_CONFIGURED'])

export const locDuAn = <T extends DuAnTT>(rows: readonly T[], chip: ChipDuAn): T[] =>
  rows.filter(p => chip === 'all' || (chip === 'action' ? ACTION.has(p.status) : CONFIG.has(p.status)))
export const demDuAn = (rows: readonly DuAnTT[]): Record<ChipDuAn, number> =>
  ({ all: rows.length, action: rows.filter(p => ACTION.has(p.status)).length, config: rows.filter(p => CONFIG.has(p.status)).length })
