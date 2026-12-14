import { EN, type Msg } from './en'

/**
 * Chuyển ngữ kiểu "câu gốc làm khóa" (gettext): viết câu tiếng Việt trong mã, bản tiếng Anh nằm DUY NHẤT trong lang/en.ts.
 *  - tx('Câu tiếng Việt')                  → chữ theo ngôn ngữ hiện hành
 *  - tx('{n} phút trước', { n: 5 })         → câu có chỗ trống (không ghép mảnh câu)
 *  - msg('…') cho danh mục khai báo ở mức tệp; khi hiển thị phải gọi tx(msg) – quên gọi → lỗi biên dịch (MsgRef không phải ReactNode).
 * Câu chưa có trong en.ts → lỗi biên dịch (kiểu Msg), nên không thể lọt chữ chưa dịch ra web.
 * Ngôn ngữ đặt bởi App (setTxLang) và toàn bộ giao diện vẽ lại khi đổi (Shell key = lang).
 */
export type { Msg }
export interface MsgRef { readonly vi: Msg }
type Vars = Record<string, string | number | null | undefined>

let current: 'vi' | 'en' = 'vi'
export function setTxLang(lang: 'vi' | 'en') { current = lang }
export function txLang() { return current }

export function msg(vi: Msg): MsgRef { return { vi } }

export function tx(key: Msg | MsgRef, vars?: Vars): string {
  const k = typeof key === 'string' ? key : key.vi
  const s: string = current === 'en' ? EN[k] : k
  return vars ? s.replace(/\{(\w+)\}/g, (m, n: string) => (n in vars ? String(vars[n] ?? '') : m)) : s
}

/** Dịch mục danh mục (msg) nếu có, không có thì hiện giá trị gốc (mã trạng thái lạ từ máy chủ). */
export function txOr(ref: MsgRef | undefined, fallback: string): string { return ref ? tx(ref) : fallback }
