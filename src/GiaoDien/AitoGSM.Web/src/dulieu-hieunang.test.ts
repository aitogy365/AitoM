// QM-06: trang Dữ liệu chạy mượt với 1000 cảm biến – logic thuần (khóa biểu đồ, bảng tra, bộ định dạng giờ dùng lại, thứ tự điểm, giữ vùng phóng).
import { describe, expect, it, vi } from 'vitest'
import { bangTra, dinhDangGio, giuVungPhong, khoaBieuDo, sapTangDan } from './dulieu-hieunang'
import { ngayGio, ngayGioDu } from './dulieu'

const TZ = 'Asia/Ho_Chi_Minh'
const base = { project: 'p1', ids: ['a', 'b'], res: 'RAW', tz: TZ, extras: [] as string[] }

describe('khoaBieuDo – biểu đồ không dựng lại khi chỉ có số mới', () => {
  it('khoảng có sẵn (24 giờ…): from/to trượt theo tick → khóa KHÔNG đổi', () => {
    const k1 = khoaBieuDo({ ...base, preset: '30d', from: '2026-11-21T00:01:00.000Z', to: '2026-12-21T00:01:00.000Z' })
    const k2 = khoaBieuDo({ ...base, preset: '30d', from: '2026-11-21T00:02:00.000Z', to: '2026-12-21T00:02:00.000Z' })
    expect(k2).toBe(k1)
  })
  it('đổi cảm biến / khoảng có sẵn / giá trị / đại lượng vẽ thêm / dự án → khóa đổi', () => {
    const k = khoaBieuDo({ ...base, preset: '30d', from: 'x', to: 'y' })
    expect(khoaBieuDo({ ...base, ids: ['a'], preset: '30d', from: 'x', to: 'y' })).not.toBe(k)
    expect(khoaBieuDo({ ...base, preset: '7d', from: 'x', to: 'y' })).not.toBe(k)
    expect(khoaBieuDo({ ...base, res: 'DAY', preset: '30d', from: 'x', to: 'y' })).not.toBe(k)
    expect(khoaBieuDo({ ...base, extras: ['t'], preset: '30d', from: 'x', to: 'y' })).not.toBe(k)
    expect(khoaBieuDo({ ...base, project: 'p2', preset: '30d', from: 'x', to: 'y' })).not.toBe(k)
  })
  it('khoảng tùy chọn: đổi Từ/Đến → khóa đổi', () => {
    const k = khoaBieuDo({ ...base, preset: 'custom', from: '2026-12-01T00:00:00Z', to: '2026-12-02T00:00:00Z' })
    expect(khoaBieuDo({ ...base, preset: 'custom', from: '2026-12-01T00:00:00Z', to: '2026-12-03T00:00:00Z' })).not.toBe(k)
    expect(khoaBieuDo({ ...base, preset: 'custom', from: '2026-12-01T00:00:00Z', to: '2026-12-02T00:00:00Z' })).toBe(k)
  })
})

describe('bangTra – tra theo id bằng Map (không find từng dòng)', () => {
  it('trả về Map; trùng id → giữ phần tử đầu như Array.find', () => {
    const items = [{ id: 'a', v: 1 }, { id: 'b', v: 2 }, { id: 'a', v: 3 }]
    const m = bangTra(items, x => x.id)
    expect(m).toBeInstanceOf(Map)
    expect(m.get('a')?.v).toBe(1)
    expect(m.get('b')?.v).toBe(2)
    expect(m.get('z')).toBeUndefined()
    expect(bangTra(null, (x: { id: string }) => x.id).size).toBe(0)
  })
  it('1000 cảm biến: dựng một lần, mỗi lần tra không duyệt mảng', () => {
    const list = Array.from({ length: 1000 }, (_, i) => ({ measurementId: `m${i}`, status: i % 7 === 0 ? 'TRE' : 'OK' }))
    const spy = vi.spyOn(list, 'find')
    const m = bangTra(list, x => x.measurementId)
    let lost = 0
    for (const x of list) if (m.get(x.measurementId)?.status === 'TRE') lost++
    expect(lost).toBe(143)
    expect(spy).not.toHaveBeenCalled()
  })
})

describe('dinhDangGio – dùng lại bộ định dạng theo múi giờ', () => {
  it('cùng múi giờ → cùng một đối tượng; khác múi giờ → đối tượng khác', () => {
    const a = dinhDangGio(TZ), b = dinhDangGio(TZ)
    expect(a).toBe(b)
    expect(a).toBeInstanceOf(Intl.DateTimeFormat)
    expect(dinhDangGio('UTC')).not.toBe(a)
  })
  it('ngayGio / ngayGioDu gọi nhiều lần không tạo Intl.DateTimeFormat mới', () => {
    ngayGio('2026-12-16T00:00:00Z', TZ) // làm nóng bộ nhớ đệm
    const Orig = Intl.DateTimeFormat
    let made = 0
    const Spy = function (...a: ConstructorParameters<typeof Intl.DateTimeFormat>) { made++; return new Orig(...a) } as unknown as typeof Intl.DateTimeFormat
    Intl.DateTimeFormat = Spy
    try {
      for (let i = 0; i < 500; i++) { ngayGio(new Date(Date.UTC(2026, 11, 16, 0, i)), TZ); ngayGioDu(new Date(Date.UTC(2025, 0, 1, 0, i)), TZ) }
    } finally { Intl.DateTimeFormat = Orig }
    expect(made).toBe(0)
    expect(ngayGio('2026-12-16T00:00:00Z', TZ)).toBe('16/12 07:00')
    expect(ngayGioDu('2025-01-01T00:00:00Z', TZ, Date.UTC(2026, 11, 21))).toBe('01/01/2025 07:00')
  })
})

describe('sapTangDan – thứ tự điểm theo thời gian (số epoch, không so chuỗi)', () => {
  it('đã tăng dần → trả lại chính mảng đó (không sao chép, không sắp)', () => {
    const p = [{ t: '2026-12-16T00:00:00Z' }, { t: '2026-12-16T00:10:00Z' }, { t: '2026-12-16T00:20:00Z' }]
    expect(sapTangDan(p)).toBe(p)
  })
  it('lộn xộn hoặc khác dạng chuỗi → sắp theo epoch, không đổi mảng gốc', () => {
    const p = [{ t: '2026-12-16T07:20:00+07:00' }, { t: '2026-12-16T00:10:00Z' }, { t: '2026-12-16T00:00:00.000Z' }]
    const r = sapTangDan(p)
    expect(r.map(x => x.t)).toEqual(['2026-12-16T00:00:00.000Z', '2026-12-16T00:10:00Z', '2026-12-16T07:20:00+07:00'])
    expect(p[0].t).toBe('2026-12-16T07:20:00+07:00')
  })
})

describe('giuVungPhong – giữ mức phóng khi số mới đến', () => {
  const prev = { from: 0, to: 1000 }
  it('chưa phóng → null (để nguyên toàn khoảng)', () => expect(giuVungPhong(prev, 0, 100)).toBeNull())
  it('đang phóng → đổi phần trăm sang mốc thời gian của khoảng cũ', () => {
    expect(giuVungPhong(prev, 25, 50)).toEqual({ startValue: 250, endValue: 500 })
    expect(giuVungPhong(prev, undefined, 80)).toEqual({ startValue: 0, endValue: 800 })
  })
})
