// WEB-01 (AITOGY-GSM-WEB-R01): SPA chuyển về đường dẫn /app/ – trang giới thiệu tĩnh chiếm gốc «/».
// Mọi tệp tĩnh của SPA (logo, bộ tri thức Trợ lý, Cesium) phải đi theo import.meta.env.BASE_URL, không gõ cứng «/tên-tệp».
import { describe, expect, it } from 'vitest'
import { coSo } from './coso'

// Mã nguồn đọc qua Vite (?raw) – không cần node:fs (như giaodien-v3.test.ts)
const RAW = import.meta.glob(['./**/*.{ts,tsx}', '!./**/*.test.ts'], { query: '?raw', import: 'default', eager: true }) as Record<string, string>
const fs = await import(/* @vite-ignore */ 'node:' + 'fs') as { readFileSync: (u: URL, e: string) => string; readdirSync: (u: URL) => string[] }

describe('WEB-01 – SPA chạy dưới /app/', () => {
  it('vite build với base = /app/', () => {
    expect(fs.readFileSync(new URL('../vite.config.ts', import.meta.url), 'utf8')).toMatch(/base:\s*'\/app\/'/)
  })
  it('không gõ cứng đường dẫn tuyệt đối tới tệp trong public/ (logo, assist-kb.json, cesium)', () => {
    const tenPublic = fs.readdirSync(new URL('../public/', import.meta.url)).filter(f => !f.startsWith('.'))
    const loi: string[] = []
    for (const [f, t] of Object.entries(RAW))
      for (const ten of [...tenPublic, 'cesium/']) if (t.includes(`'/${ten}`) || t.includes(`"/${ten}`) || t.includes('`/' + ten)) loi.push(`${f} → /${ten}`)
    expect(Object.keys(RAW).length).toBeGreaterThan(50)
    expect(loi).toEqual([])
  })
  it('coSo() ghép đúng tiền tố gốc của ứng dụng', () => {
    expect(coSo('logo-aitogsm.svg')).toBe(import.meta.env.BASE_URL + 'logo-aitogsm.svg')
    expect(coSo('/cesium/')).toBe(import.meta.env.BASE_URL + 'cesium/')
  })
})
