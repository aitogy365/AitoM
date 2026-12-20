import { describe, expect, it } from 'vitest'

// nạp động để tsc của giao diện không cần kiểu node (như giaodien-v3.test.ts)
const fs = await import(/* @vite-ignore */ 'node:' + 'fs') as { readFileSync: (u: URL, e: string) => string }

// Hồ sơ duyệt giao diện v3, mục 1.1 «Logo và nhận diện»: nền mực #0C1E33, tam giác lưới khống chế, đường tín hiệu, chấm xanh ngọc #14C4B4;
// favicon nhỏ bỏ tam giác; chữ «Aito» + «GSM» (Aito Blue).
const doc = (p: string) => fs.readFileSync(new URL(p, import.meta.url), 'utf8')

describe('logo AitoGSM theo hồ sơ v3 mục 1.1', () => {
  it('logo đầy đủ: nền mực, tam giác, chấm xanh ngọc, đường tín hiệu trắng', () => {
    for (const f of ['../public/logo-aitogsm.svg', '../public/logo-aitogsm-toi.svg']) {
      const s = doc(f)
      expect(s).toMatch(/Z"[^>]*stroke=/) // tam giác khép kín
      expect(s).toContain('#14C4B4')
      expect(s).toContain('stroke="#fff"')
    }
    expect(doc('../public/logo-aitogsm.svg')).toContain('#0C1E33')
  })
  it('favicon bỏ tam giác và chấm, giữ nền mực + đường tín hiệu; không còn logo chữ «AM» cũ', () => {
    const s = doc('../public/favicon.svg')
    expect(s).toContain('#0C1E33')
    expect(s).not.toContain('#14C4B4')
    expect(s).not.toContain('Z"')
    expect(s).not.toContain('#0b3d6e')
    expect(doc('../index.html')).toContain('href="/favicon.svg"')
  })
  it('menu trái dùng logo nền tối, đăng nhập dùng logo đầy đủ, chữ «GSM» tô màu riêng', () => {
    const app = doc('./App.tsx')
    expect(app).toContain("coSo('logo-aitogsm-toi.svg')") // WEB-01: theo gốc ứng dụng /app/
    expect(app).toContain("coSo('logo-aitogsm.svg')")
    expect(app.match(/Aito<span className="wm-gsm">GSM<\/span>/g)?.length).toBe(2)
  })
})
