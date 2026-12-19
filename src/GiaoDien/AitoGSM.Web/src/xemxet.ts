// GD-5 (hồ sơ giao diện v3 – 3.2): «Xem xét từng số» – Chấp nhận / Loại / Ghi chú một lần đo. Số gốc giữ nguyên (C1).
// Quy tắc khớp máy chủ (AitoGSM.Domain/DataReview/ReadingReviewRules.cs).
import { tx } from './lang/tx'

export type QuyetDinh = 'ACCEPTED' | 'REJECTED' | 'NOTE'

export function chatLuongSau(quality: string, decision: QuyetDinh | null | undefined): string {
  if (decision === 'REJECTED') return 'REJECTED'
  if (decision === 'ACCEPTED' && quality === 'SUSPECT') return 'VALID'
  return quality
}

export function kiemTraXemXet(decision: QuyetDinh, note: string): string | null {
  if (note.length > 1000) return tx('Ghi chú tối đa 1000 ký tự.')
  if (decision === 'REJECTED' && !note.trim()) return tx('Loại số đo phải ghi lý do.')
  if (decision === 'NOTE' && !note.trim()) return tx('Ghi chú không được để trống.')
  return null
}

/** Dòng «có vấn đề»: có ô không hợp lệ / nghi vấn / đã loại, hoặc có ghi chú xem xét. */
export function coVanDe(cells: readonly ({ quality?: string | null; review?: string | null } | null | undefined)[]): boolean {
  return cells.some(c => !!c && ((c.quality != null && c.quality !== 'VALID') || c.review === 'NOTE' || c.review === 'REJECTED'))
}
