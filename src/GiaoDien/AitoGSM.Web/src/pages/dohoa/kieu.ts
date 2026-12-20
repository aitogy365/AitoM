// GD-v3 7.x: kiểu dữ liệu dùng chung của màn hình Đồ họa (API /drawings…).
import type { Georef } from '../../bobanve'

export type Group = 'TMB' | 'MCD' | 'MCN'
export interface Vec { layers: { n: string; c?: number | null; k: number }[]; items: { k: 'L' | 'G' | 'P' | 'T'; l: number; c?: number; p: number[]; t?: string }[]; bbox: number[] }
export interface Mark { k: 'L' | 'G' | 'T'; p: number[]; c: string; t?: string }
export interface MetaIn {
  name?: string | null; kind?: string | null; crsId?: string | null; clearCrs?: boolean; group?: string | null; code?: string | null; lineId?: string | null; clearLine?: boolean
  chainage?: string | null; block?: string | null; viewDir?: string | null; scaleH?: number | null; scaleV?: number | null; xOriginM?: number | null; sortOrder?: number | null
}
export interface Sheet {
  drawingId: string; name: string; kind: 'PLAN' | 'SECTION'; sourceType: 'CAD' | 'IMAGE'; fileName?: string; crsId: string | null; unitToMetre?: number; bbox: number[]; itemCount: number
  sha256: string; createdAt?: string; georef: Georef | null; markup: Mark[] | null
  group?: Group; code?: string | null; lineId?: string | null; chainageM?: number | null; chainage?: string | null; block?: string | null; viewDir?: string | null
  scaleH?: number | null; scaleV?: number | null; xOriginM?: number | null; sortOrder?: number | null
  sensorCount?: number; pointIds?: string[]; alarmRed?: number; alarmOrange?: number; alarmYellow?: number
  metaStatus?: string | null; pendingMeta?: MetaIn | null; metaSubmittedBy?: string | null; metaSubmittedAt?: string | null; metaRejectReason?: string | null; canApproveMeta?: boolean
}
export interface SPoint { quantityTerm?: string | null; pointId: string; code: string; name: string; pointType: string; x: number; y: number; source?: string; elevation?: number | null; measurementIds: string[] }
export interface Live { measurementId: string; value: number | null; unit: string | null; measuredAtUtc: string; alarm: { level: string; label: string; rank: number } | null }
export interface MLine { lineId: string; code: string; name: string; description?: string | null; geometry: number[][] | null; chainageOrigin: number; sectionHalfWidth: number; planDrawingId?: string | null }
export interface SecLine { drawingId: string; code: string; chainage: string; block?: string | null; lineCode?: string; a: number[]; b: number[]; center: number[] }
export interface Summary { sensors: number; withCoords: number; drawings: number }

export const groupOf = (x: Pick<Sheet, 'group' | 'kind'>): Group => x.group ?? (x.kind === 'SECTION' ? 'MCN' : 'TMB')
export const extOf = (x: Pick<Sheet, 'fileName' | 'sourceType'>) => (x.fileName?.split('.').pop() ?? (x.sourceType === 'IMAGE' ? 'img' : 'dwg')).toUpperCase()
