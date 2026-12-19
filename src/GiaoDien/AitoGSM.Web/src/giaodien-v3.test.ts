// GD-1 (hồ sơ giao diện v3, 16/12/2026 – mục 1.1, 1.3, D): nền tảng chung cho mọi màn hình.
// Tiêu chí nghiệm thu: mã màu + cỡ chữ đúng hồ sơ; một nghĩa – một biểu tượng Lucide nét 1,75; số đo theo độ phân giải từng đơn vị;
// tiêu đề cột sắp xếp tăng → giảm → mặc định; không còn hộp confirm/prompt của trình duyệt (hộp hỏi trong trang).
import * as lucide from 'lucide-react'
import { describe, expect, it } from 'vitest'
import { COMMAND_ICONS, ICON_SET, ICON_STROKE, MENU_ICONS } from './icons'
import { nextSort, sortRows, type SortState } from './bang'

// Mã nguồn đọc qua Vite (?raw) – không cần node:fs (tsc của giao diện chỉ có kiểu vite/client)
const RAW = import.meta.glob(['./**/*.{ts,tsx}', '!./**/*.test.ts'], { query: '?raw', import: 'default', eager: true }) as Record<string, string>
// Vitest không nạp nội dung .css qua ?raw (trả chuỗi rỗng) → đọc tệp CSS bằng fs (nạp động để tsc của giao diện không cần kiểu node)
const fs = await import(/* @vite-ignore */ 'node:' + 'fs') as { readFileSync: (u: URL, e: string) => string }
const CSS = fs.readFileSync(new URL('./styles.css', import.meta.url), 'utf8')
const read = (p: string) => p === 'styles.css' ? CSS : RAW['./' + p] ?? ''
const tsxFiles = (_dir: string): string[] => Object.keys(RAW).filter(f => /\.tsx?$/.test(f)).map(f => f.slice(2))

describe('1.1 – mã màu và cỡ chữ', () => {
  const root = read('styles.css').split('@media')[0]
  it.each([
    ['--side', '#0C1E33'], ['--brand', '#1667D9'], ['--accent', '#14C4B4'], ['--bg', '#F3F5F8'], ['--line', '#DCE3EC'],
  ])('%s = %s', (k, v) => expect(root.toLowerCase()).toContain(`${k}: ${v}`.toLowerCase()))
  it('cỡ chữ 28 (tiêu đề) / 16 (nhóm) / 14 (nội dung) / 32 (chỉ số)', () => {
    for (const [k, v] of [['--fs-title', '28px'], ['--fs-group', '16px'], ['--fs-body', '14px'], ['--fs-metric', '32px']]) expect(root).toContain(`${k}: ${v}`)
  })
  it('không còn mã màu cũ của bộ màu trước (#1684e8, #1f3a52, #d3e3f2, #f5f7fa) trong phần sáng', () => {
    for (const old of ['#1684e8', '#1f3a52', '#d3e3f2', '#f5f7fa']) expect(root.toLowerCase()).not.toContain(old)
  })
})

describe('1.3 / D – bộ biểu tượng Lucide', () => {
  it('nét 1,75', () => expect(ICON_STROKE).toBe(1.75))
  it('mọi biểu tượng bảng D và menu đều có trong gói (không rơi về Info)', () => {
    const names = [...Object.values(COMMAND_ICONS), ...Object.values(MENU_ICONS)]
    expect(names.filter(n => !(n in ICON_SET))).toEqual([])
  })
  it('gói giao diện không «import *» toàn bộ lucide-react (gói đầu nhẹ)', () => expect(read('icons.tsx')).not.toMatch(/import \* as \w+ from 'lucide-react'/))
  it('mọi lệnh ở bảng D đều có biểu tượng có thật trong lucide-react', () => {
    const missing = Object.entries(COMMAND_ICONS).filter(([, n]) => !(n in lucide)).map(([k]) => k)
    expect(missing).toEqual([])
    expect(Object.keys(COMMAND_ICONS).length).toBeGreaterThanOrEqual(56)
  })
  it('một nghĩa – một biểu tượng: các lệnh cùng nghĩa dùng chung biểu tượng (bảng D)', () => {
    expect(COMMAND_ICONS['Tiếp nhận']).toBe(COMMAND_ICONS['Tiếp nhận cảnh báo'])
    expect(COMMAND_ICONS['Xuất dữ liệu']).toBe('Download')
    expect(COMMAND_ICONS['Ghi kiểm tra hiện trường']).toBe('ClipboardPenLine')
    expect(COMMAND_ICONS['Dò datalogger']).toBe('Radar')
  })
  it('menu trái: 8 mục, đúng biểu tượng bảng D', () => {
    expect(MENU_ICONS).toEqual({
      'tong-quan': 'LayoutDashboard', 'ban-do': 'Map', 'du-lieu': 'ChartLine', 'canh-bao': 'Siren', 'dam-safe': 'ShieldCheck',
      'ket-noi': 'Router', 'cai-dat': 'Settings', 'tools': 'Calculator',
    })
  })
  it('không còn biểu tượng vẽ tay (đường path tô kín) trong ui.tsx', () => expect(read('ui.tsx')).not.toContain("fillRule=\"evenodd\""))
  it('menu trái không còn đánh số 01, 02… thay biểu tượng', () => expect(read('App.tsx')).not.toMatch(/padStart\(2, '0'\)/))
})

describe('1.1 – độ phân giải số theo đơn vị', () => {
  // So3 (3 số lẻ cố định) chỉ còn được dùng ở bảng báo cáo chung (không biết đơn vị từng ô) – mọi chỗ hiện giá trị đo khác dùng soDo(v, đơn vị).
  const ALLOWED = new Set(['pages/Reports.tsx'])
  it('không trang nào còn hiện giá trị đo bằng so3', () => {
    const bad = tsxFiles('.').map(f => f.replace(/\\/g, '/').replace(/^\.\//, ''))
      .filter(f => f !== 'so.ts' && !ALLOWED.has(f) && /\bso3\(|= so3\b/.test(read(f)))
    expect(bad).toEqual([])
  })
})

describe('Bảng dùng chung – tiêu đề cột sắp xếp', () => {
  it('bấm lần lượt: tăng → giảm → mặc định', () => {
    let s: SortState = null
    s = nextSort(s, 'muc'); expect(s).toEqual({ key: 'muc', dir: 'asc' })
    s = nextSort(s, 'muc'); expect(s).toEqual({ key: 'muc', dir: 'desc' })
    s = nextSort(s, 'muc'); expect(s).toBeNull()
  })
  it('đổi cột thì bắt đầu lại từ tăng', () => expect(nextSort({ key: 'a', dir: 'desc' }, 'b')).toEqual({ key: 'b', dir: 'asc' }))
  it('sắp xếp ổn định, mặc định giữ thứ tự gốc, số và chữ tiếng Việt', () => {
    const rows = [{ m: 'PZ-B3', v: 362.3 }, { m: 'DT-2', v: 22.15 }, { m: 'JM-4', v: null }, { m: 'Đ-1', v: 3.3 }]
    expect(sortRows(rows, null, {}).map(r => r.m)).toEqual(['PZ-B3', 'DT-2', 'JM-4', 'Đ-1'])
    expect(sortRows(rows, { key: 'v', dir: 'asc' }, { v: r => r.v }).map(r => r.m)).toEqual(['Đ-1', 'DT-2', 'PZ-B3', 'JM-4']) // trống luôn cuối
    expect(sortRows(rows, { key: 'v', dir: 'desc' }, { v: r => r.v }).map(r => r.m)).toEqual(['PZ-B3', 'DT-2', 'Đ-1', 'JM-4'])
    expect(sortRows(rows, { key: 'm', dir: 'asc' }, { m: r => r.m }).map(r => r.m)).toEqual(['DT-2', 'Đ-1', 'JM-4', 'PZ-B3'])
  })
})

describe('1.1 – xóa luôn hỏi lại bằng hộp trong trang', () => {
  it('không còn window.confirm / window.prompt', () => {
    const bad = tsxFiles('.').filter(f => /window\.(confirm|prompt)\(/.test(read(f)))
    expect(bad).toEqual([])
  })
})

describe('GD-3 (khung 01) – một ô chọn dự án dùng chung ở thanh trên cùng', () => {
  it('không trang nào còn ô chọn dự án riêng (chỉ App.tsx)', () => {
    const own = Object.entries(RAW).filter(([f, s]) => f !== './App.tsx' && /onChange=\{e => setProject\(e\.target\.value\)\}/.test(s)).map(([f]) => f)
    expect(own).toEqual([])
  })
})
