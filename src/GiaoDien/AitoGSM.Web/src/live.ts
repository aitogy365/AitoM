import { useEffect, useRef } from 'react'

/**
 * Cập nhật trực tiếp (Kiến trúc tổng thể R01 tầng ④ – SSE, chủ dự án 15/12/2026: "khách hàng xem vẫn phải hiển thị liên tục").
 * Mở luồng /api/v1/projects/{id}/stream; máy chủ báo "value" (giá trị hiện thời đổi) / "alarm" (cảnh báo đổi) → gọi onChange để trang tự tải lại
 * phần cần thiết. Gom sự kiện dồn dập (≥ 1 s một lần), tab ẩn thì đóng luồng và khi hiện lại thì tải ngay + mở lại. EventSource tự nối lại khi rớt mạng.
 * Vòng tải lại định kỳ cũ của từng trang vẫn giữ làm lưới an toàn.
 */
export function useLive(projectId: string | null | undefined, onChange: (kind: 'value' | 'alarm') => void, minGapMs = 1000) {
  useLiveUrl(projectId ? `/api/v1/projects/${projectId}/stream` : null, onChange, minGapMs)
}

/** Tổng quan (15/12/2026): một luồng cho MỌI dự án người xem được đọc (/api/v1/stream). */
export function useLiveAll(onChange: (kind: 'value' | 'alarm') => void, minGapMs = 1500) {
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
      pending = pending === 'alarm' ? 'alarm' : kind
      if (timer !== null) return
      timer = window.setTimeout(fire, Math.max(0, minGapMs - (Date.now() - last)))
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
