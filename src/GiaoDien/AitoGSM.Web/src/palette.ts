import { useEffect, useState } from 'react'
/**
 * Bảng màu chung cho bản đồ (MapLibre) và biểu đồ vẽ canvas – nơi không dùng được biến CSS.
 * GIÁ TRỊ PHẢI TRÙNG với token trong styles.css (:root, chuẩn AitoGrout V3 – chủ dự án 27/11/2026; thống nhất 29/11/2026).
 * Không viết mã màu rời trong trang/biểu đồ: thêm vào đây (và token CSS tương ứng) rồi dùng.
 */
export interface Palette {
  brand: string; brandDark: string; text: string; muted: string; grid: string; surface: string; halo: string
  ok: string; warn: string; err: string
  /** Mức cảnh báo Vàng / Cam / Đỏ */
  lvYellow: string; lvOrange: string; lvRed: string
  /** Không có số liệu / mất kết nối */
  off: string
  point: string; station: string; cluster: string; selected: string; draft: string; area: string
  noValue: string; multi: string; mapBg: string
  /** 5 chuỗi số liệu so sánh (biểu đồ phân tích) */
  series: string[]
}

export const LIGHT: Palette = {
  brand: '#1667D9', brandDark: '#0F4FA8', text: '#243246', muted: '#64748b', grid: '#e3eaf2', surface: '#ffffff', halo: '#ffffff',
  ok: '#159447', warn: '#c38321', err: '#c64040',
  lvYellow: '#d4b000', lvOrange: '#e08a00', lvRed: '#c64040',
  off: '#8a97a3',
  point: '#1667D9', station: '#7a3fb0', cluster: '#0F4FA8', selected: '#e08a00', draft: '#d9480f', area: '#d62839',
  noValue: '#c3cad1', multi: '#4a5560', mapBg: '#eef1f3',
  series: ['#1667D9', '#c38321', '#159447', '#7a3fb0', '#c64040'],
}

export const DARK: Palette = {
  brand: '#4ba3f0', brandDark: '#2e95f0', text: '#e3eaf2', muted: '#93a3b4', grid: '#2a3a4a', surface: '#17212b', halo: '#10171e',
  ok: '#4cc27a', warn: '#f0b860', err: '#ff8a80',
  lvYellow: '#f0c93a', lvOrange: '#f0a040', lvRed: '#ff8a80',
  off: '#7d8996',
  point: '#4ba3f0', station: '#b48ae0', cluster: '#2e95f0', selected: '#f0a040', draft: '#ff8a50', area: '#e2475a',
  noValue: '#4a5866', multi: '#93a3b4', mapBg: '#1b252c',
  series: ['#4ba3f0', '#f0b860', '#4cc27a', '#b48ae0', '#ff8a80'],
}

export const isDark = () => typeof window !== 'undefined' && !!window.matchMedia?.('(prefers-color-scheme: dark)').matches
export const pal = (): Palette => (isDark() ? DARK : LIGHT)

/** Dải màu tuần tự cividis (dễ đọc với người mù màu) cho bản đồ giá trị – cố ý khác bảng màu giao diện. */
export const RAMP = ['#00224e', '#35456c', '#666970', '#948e77', '#c8b866', '#fee838']

/** Theo dõi chế độ sáng/tối của hệ điều hành – biểu đồ canvas vẽ lại khi người dùng đổi chế độ giữa chừng. */
export function useDarkScheme(): boolean {
  const [d, setD] = useState(isDark)
  useEffect(() => {
    const m = window.matchMedia?.('(prefers-color-scheme: dark)'); if (!m) return
    const on = () => setD(m.matches); m.addEventListener('change', on); return () => m.removeEventListener('change', on)
  }, [])
  return d
}
