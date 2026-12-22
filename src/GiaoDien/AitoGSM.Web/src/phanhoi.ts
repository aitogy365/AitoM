// RS-18 (rà soát 22/12/2026): đọc phản hồi API an toàn – Nginx trả 413 / 502 / 504 dạng trang HTML, không phải JSON.

/** Thân phản hồi → JSON; rỗng / HTML / hỏng → undefined (không ném SyntaxError). */
export function docJson(text: string): unknown {
  if (!text) return undefined
  try { return JSON.parse(text) } catch { return undefined }
}

export interface LoiPhanHoi { status: number; code: string; detail: string; violations: string[]; correlationId?: string }

/** Thông tin lỗi từ phản hồi không thành công: ưu tiên nội dung JSON của API, nếu không có (trang lỗi HTML) thì HTTP_<mã>. */
export function loiTuPhanHoi(status: number, statusText: string, data: unknown): LoiPhanHoi {
  const d = (data && typeof data === 'object' ? data : {}) as { code?: string; detail?: string; violations?: string[]; correlationId?: string }
  return {
    status, code: d.code ?? `HTTP_${status}`, detail: d.detail ?? (statusText || `HTTP ${status}`),
    violations: d.violations ?? [], correlationId: d.correlationId,
  }
}
