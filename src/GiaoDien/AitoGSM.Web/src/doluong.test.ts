// WEB-08 (AITOGY-GSM-WEB-R01): sự kiện «mo_khoa_tools» khi mở khóa Tools bằng email; không chặn ứng dụng khi script đo lường lỗi/không có.
import { afterEach, describe, expect, it } from 'vitest'
import { theoDoi } from './doluong'

const w = globalThis as unknown as { umami?: { track: (t: string) => void } }
afterEach(() => { delete w.umami })

describe('WEB-08 – đo lường phía ứng dụng', () => {
  it('gọi umami.track đúng tên khi có Umami', () => {
    const da: string[] = []
    w.umami = { track: t => { da.push(t) } }
    theoDoi('mo_khoa_tools')
    expect(da).toEqual(['mo_khoa_tools'])
  })
  it('không có Umami hoặc Umami ném lỗi → không ném ra ngoài', () => {
    expect(() => theoDoi('mo_khoa_tools')).not.toThrow()
    w.umami = { track: () => { throw new Error('hỏng') } }
    expect(() => theoDoi('mo_khoa_tools')).not.toThrow()
  })
  it('màn Tools gọi theoDoi("mo_khoa_tools") sau khi mở khóa thành công', async () => {
    const fs = await import(/* @vite-ignore */ 'node:' + 'fs') as { readFileSync: (u: URL, e: string) => string }
    const src = fs.readFileSync(new URL('./pages/Tools.tsx', import.meta.url), 'utf8')
    expect(src).toMatch(/setKey\(r\.key\); theoDoi\('mo_khoa_tools'\); onDone\(\)/)
  })
})

describe('WEB-08 – nạp Umami phía ứng dụng', () => {
  it('chưa cấu hình hoặc khác tên miền → không nạp', async () => {
    const { napUmami } = await import('./doluong')
    expect(napUmami(undefined, undefined)).toBe(false)
    expect(napUmami('https://ngoai.example/script.js', 'x')).toBe(false)
    expect(napUmami('//ngoai.example/script.js', 'x')).toBe(false)
  })
})
