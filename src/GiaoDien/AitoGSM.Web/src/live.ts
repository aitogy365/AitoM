import { useEffect, useRef } from 'react'

/**
 * Cập nhật trực tiếp (Kiến trúc tổng thể R01 tầng ④ – SSE, chủ dự án 15/12/2026: "khách hàng xem vẫn phải hiển thị liên tục").
 * Mở luồng /api/v1/projects/{id}/stream; máy chủ báo "value" (giá trị hiện thời đổi) / "alarm" (cảnh báo đổi) → gọi onChange để trang tự tải lại
 * phần cần thiết. Gom sự kiện dồn dập, tab ẩn thì đóng luồng và khi hiện lại thì tải ngay + mở lại. EventSource tự nối lại khi rớt mạng.
 * Vòng tải lại định kỳ cũ của từng trang vẫn giữ làm lưới an toàn.
 * GL-HN (20/12/2026 – website đơ ở dự án 150 cảm biến 5 phút): «value» tối đa 15 s một lần (số đo về 5 phút/lần, 11 datalogger + lõi tính phát rất nhiều
 * sự kiện – gom 1 s làm mọi trang tải lại liên tục); «alarm» vẫn nhanh (≤ 2 s) và chen trước «value» đang chờ.
 */
export const LIVE_VALUE_GAP_MS = 15000
export const LIVE_ALARM_GAP_MS = 2000

/** Thời gian chờ trước khi gọi lại trang (ms) – sinceLastMs: đã bao lâu kể từ lần gọi trước. */
export function liveDelay(kind: 'value' | 'alarm', sinceLastMs: number, minGapMs = LIVE_VALUE_GAP_MS): number {
  const gap = kind === 'alarm' ? Math.min(minGapMs, LIVE_ALARM_GAP_MS) : minGapMs
  return Math.max(0, gap - sinceLastMs)
}
export function useLive(projectId: string | null | undefined, onChange: (kind: 'value' | 'alarm') => void, minGapMs = LIVE_VALUE_GAP_MS) {
  useLiveUrl(projectId ? `/api/v1/projects/${projectId}/stream` : null, onChange, minGapMs)
}

/** Tổng quan (15/12/2026): một luồng cho MỌI dự án người xem được đọc (/api/v1/stream). */
export function useLiveAll(onChange: (kind: 'value' | 'alarm') => void, minGapMs = LIVE_VALUE_GAP_MS) {
  useLiveUrl('/api/v1/stream', onChange, minGapMs)
}

function useLiveUrl(url: string | null, onChange: (kind: 'value' | 'alarm') => void, minGapMs: number) {
  const cb = useRef(onChange)
  useEffect(() => { cb.current = onChange }, [onChange])
  useEffect(() => {
    if (!url || typeof EventSource === 'undefined') return
    let es: EventSource | null = null
    let timer: number | null = null
    let last = 0
    let pending: 'value' | 'alarm' | null = null
    const fire = () => { timer = null; last = Date.now(); const k = pending ?? 'value'; pending = null; cb.current(k) }
    const on = (kind: 'value' | 'alarm') => () => {
      const wasAlarm = pending === 'alarm'
      pending = wasAlarm ? 'alarm' : kind
      if (timer !== null) {
        if (kind !== 'alarm' || wasAlarm) return
        window.clearTimeout(timer) // cảnh báo chen trước lần tải lại «value» đang chờ
      }
      timer = window.setTimeout(fire, liveDelay(pending, Date.now() - last, minGapMs))
    }
    const open = () => {
      if (es) return
      es = new EventSource(url, { withCredentials: true })
      es.addEventListener('value', on('value'))
      es.addEventListener('alarm', on('alarm'))
    }
    const close = () => { es?.close(); es = null }
    const vis = () => {
      if (document.visibilityState === 'visible') { open(); cb.current('value') } else close()
    }
    if (document.visibilityState === 'visible') open()
    document.addEventListener('visibilitychange', vis)
    return () => { document.removeEventListener('visibilitychange', vis); close(); if (timer !== null) window.clearTimeout(timer) }
  }, [url, minGapMs])
}
