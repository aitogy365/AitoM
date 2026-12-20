// GD-v3 1.x/2.1: khung ứng dụng (hồ sơ v3 – 1.1, 1.2, khung 01–16) + dòng thẻ dự án Tổng quan.
import { describe, expect, it } from 'vitest'
import { chuaXem, chuKy, dauTrang, dongThietBi, gioMuiGio, hinhTrangThai, lanDoCuoi, locDuAn } from './khung'
import { groupMenus, groupOf, MENU_GROUPS, menusFor } from './menus'
import { pickDataMemory, putDataMemory } from './nav'

describe('khung 04 – Dữ liệu nhớ cảm biến + khoảng thời gian (theo người dùng, dự án)', () => {
  it('ghi rồi đọc lại đúng người dùng – dự án', () => {
    let s = putDataMemory(null, 'u1', 'p1', { sensors: ['m1', 'm2'], range: '7d' }, 1)
    s = putDataMemory(s, 'u2', 'p1', { range: '30d' }, 2)
    expect(pickDataMemory(s, 'u1', 'p1')).toEqual({ sensors: ['m1', 'm2'], range: '7d' })
    expect(pickDataMemory(s, 'u2', 'p1')).toEqual({ range: '30d' })
    expect(pickDataMemory(s, 'u1', 'p2')).toBeNull()
    expect(pickDataMemory('{x', 'u1', 'p1')).toBeNull()
  })
  it('giữ tối đa 50 mục gần nhất', () => {
    let s: string | null = null
    for (let i = 0; i < 55; i++) s = putDataMemory(s, 'u', `p${i}`, { range: '24h' }, i)
    expect(pickDataMemory(s, 'u', 'p0')).toBeNull()
    expect(pickDataMemory(s, 'u', 'p54')).toEqual({ range: '24h' })
  })
})

describe('menu 4 nhóm (1.2)', () => {
  it('quản trị: Giám sát (4) · An toàn đập · Hệ thống · Công cụ – đúng thứ tự mockup', () => {
    const g = groupMenus(menusFor('AITOGY_ADMIN'))
    expect(g.map(x => x.label.vi)).toEqual(['Giám sát', 'An toàn đập', 'Hệ thống', 'Công cụ'])
    expect(g[0].items.map(m => m.id)).toEqual(['tong-quan', 'ban-do', 'du-lieu', 'canh-bao'])
    expect(g[2].items.map(m => m.id)).toEqual(['ket-noi', 'cai-dat'])
  })
  it('khách hàng không thấy nhóm Hệ thống', () => {
    expect(groupMenus(menusFor('CUSTOMER_VIEWER')).map(x => x.id)).toEqual(['giam-sat', 'an-toan-dap', 'cong-cu'])
  })
  it('mọi mục menu thuộc đúng một nhóm', () => {
    for (const m of menusFor('AITOGY_ADMIN')) expect(MENU_GROUPS.filter(g => g.items.includes(m.id))).toHaveLength(1)
    expect(groupOf('tools').id).toBe('cong-cu')
  })
})

describe('nhãn trạng thái kèm biểu tượng (1.1)', () => {
  it('cấp cảnh báo → tam giác Đỏ/Cam/Vàng', () => {
    expect(hinhTrangThai('ALARM', 'RED')).toBe('do')
    expect(hinhTrangThai('ALARM', 'ORANGE')).toBe('cam')
    expect(hinhTrangThai('YELLOW')).toBe('vang')
  })
  it('mất kết nối / trễ → Mất dữ liệu; chờ gán; chưa cấu hình ngưỡng; không vượt', () => {
    expect(hinhTrangThai('OFFLINE')).toBe('mat-du-lieu')
    expect(hinhTrangThai('STALE')).toBe('mat-du-lieu')
    expect(hinhTrangThai('AWAITING_ASSIGNMENT')).toBe('cho-gan')
    expect(hinhTrangThai('NOT_CONFIGURED')).toBe('chua-nguong')
    expect(hinhTrangThai('NORMAL')).toBe('khong-vuot')
    expect(hinhTrangThai('NO_DATA')).toBe('chua-co')
  })
})

describe('khung 01 – ô chọn dự án tìm theo tên/mã', () => {
  const P = [{ name: 'Đập Thác Bạc', code: 'MAU-DAP-THAC-BAC' }, { name: 'demo6', code: 'DEMO6' }, { name: 'GIẢ LẬP – Z-8AI', code: 'GIALAP-Z8AI' }]
  it('gõ không dấu vẫn tìm được', () => expect(locDuAn(P, 'thac bac').map(p => p.code)).toEqual(['MAU-DAP-THAC-BAC']))
  it('tìm theo mã', () => expect(locDuAn(P, 'z8ai').map(p => p.name)).toEqual(['GIẢ LẬP – Z-8AI']))
  it('ô trống → cả danh sách', () => expect(locDuAn(P, '  ')).toHaveLength(3))
})

describe('thanh trên', () => {
  it('ô trực tuyến «07:27 (UTC+7)»', () => expect(gioMuiGio(new Date('2026-12-16T00:27:00Z'), 'Asia/Ho_Chi_Minh')).toBe('07:27 (UTC+7)'))
  it('chuông lọc theo dự án đang chọn; «Tất cả» = mọi dự án', () => {
    const A = [{ projectId: 'a', read: false, closedAt: null }, { projectId: 'b', read: false, closedAt: null }, { projectId: 'a', read: true, closedAt: null },
      { projectId: 'a', read: false, closedAt: '2026-12-16' }]
    expect(chuaXem(A, 'a')).toHaveLength(1)
    expect(chuaXem(A, '')).toHaveLength(2)
  })
  it('đầu trang «Giám sát › Tất cả dự án» + Tổng quan; thẻ con thêm tên menu', () => {
    expect(dauTrang('Giám sát', 'Tất cả dự án', 'Tổng quan')).toEqual({ crumbs: ['Giám sát', 'Tất cả dự án'], title: 'Tổng quan' })
    expect(dauTrang('Giám sát', 'Đập Thác Bạc', 'Cảnh báo', 'Lịch sử')).toEqual({ crumbs: ['Giám sát', 'Đập Thác Bạc', 'Cảnh báo'], title: 'Lịch sử' })
    expect(dauTrang('Công cụ', null, 'Tools kỹ thuật')).toEqual({ crumbs: ['Công cụ'], title: 'Tools kỹ thuật' })
  })
})

describe('thẻ dự án 2.1', () => {
  it('«1 gateway USR-M100 · trực tuyến», bỏ số 0', () => {
    expect(dongThietBi({ gateways: 1, gatewaysOffline: 0, collectors: 0, collectorsOffline: 0, gatewayModels: ['USR-M100'], intervalSeconds: 600 }, false))
      .toEqual([{ text: '1 gateway USR-M100 · trực tuyến', off: false }])
  })
  it('«1 máy thu thập · chu kỳ 1 giờ» / «· mất kết nối»', () => {
    expect(dongThietBi({ gateways: 0, gatewaysOffline: 0, collectors: 1, collectorsOffline: 0, intervalSeconds: 3600 }, false)[0].text).toBe('1 máy thu thập · chu kỳ 1 giờ')
    expect(dongThietBi({ gateways: 0, gatewaysOffline: 0, collectors: 1, collectorsOffline: 1, intervalSeconds: 3600 }, false)[0]).toEqual({ text: '1 máy thu thập · mất kết nối', off: true })
    expect(dongThietBi({ gateways: 0, gatewaysOffline: 0, collectors: 0, collectorsOffline: 0, intervalSeconds: null }, false)).toEqual([])
  })
  it('chu kỳ', () => { expect(chuKy(3600, false)).toBe('1 giờ'); expect(chuKy(600, true)).toBe('10 min'); expect(chuKy(null, false)).toBeNull() })
  it('«Lần đo cuối 27 phút» trong ngày, «27/11» từ 1 ngày', () => {
    const now = new Date('2026-12-16T00:27:00Z').getTime()
    expect(lanDoCuoi('2026-12-16T00:00:00Z', now, 'Asia/Ho_Chi_Minh', false)).toBe('27 phút')
    expect(lanDoCuoi('2026-11-27T00:00:00Z', now, 'Asia/Ho_Chi_Minh', false)).toBe('27/11')
    expect(lanDoCuoi(null, now, null, false)).toBe('chưa có số')
  })
})
