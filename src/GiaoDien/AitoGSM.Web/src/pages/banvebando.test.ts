import { describe, expect, it } from 'vitest'
import { banVeGeoJson, mauAci } from './banvebando'

describe('GL-BD – mặt bằng CAD (đã đổi kinh/vĩ ở máy chủ) → GeoJSON cho Bản đồ 2D', () => {
  const v = {
    layers: [{ c: 1 }, { c: null }, { c: 252 }],
    items: [
      { k: 'L', l: 0, c: null, p: [105, 20, 105.001, 20], t: null },
      { k: 'G', l: 1, c: 5, p: [105, 20, 105.001, 20, 105.001, 20.001], t: null },
      { k: 'T', l: 2, c: null, p: [105.0005, 20.0005], t: 'ĐẬP CHÍNH' },
      { k: 'P', l: 1, c: null, p: [105, 20], t: null }, // một đỉnh: không vẽ được → bỏ
      { k: 'T', l: 1, c: null, p: [105, 20], t: '' },    // chữ rỗng → bỏ
    ],
  }

  it('nét hở → LineString, nét kín → khép lại điểm đầu, chữ → Point kèm nội dung', () => {
    const g = banVeGeoJson(v)
    expect(g.type).toBe('FeatureCollection')
    expect(g.features).toHaveLength(3)
    expect(g.features[0].geometry).toEqual({ type: 'LineString', coordinates: [[105, 20], [105.001, 20]] })
    const kin = g.features[1].geometry as { type: string; coordinates: number[][] }
    expect(kin.coordinates).toHaveLength(4)
    expect(kin.coordinates[3]).toEqual([105, 20])
    expect(g.features[2].geometry).toEqual({ type: 'Point', coordinates: [105.0005, 20.0005] })
    expect(g.features[2].properties).toMatchObject({ t: 'ĐẬP CHÍNH' })
  })

  it('màu theo nét, không có thì theo lớp; màu 7 / lạ → màu chữ mặc định', () => {
    const g = banVeGeoJson(v)
    expect(g.features[0].properties.color).toBe(mauAci(1))
    expect(g.features[1].properties.color).toBe(mauAci(5))
    expect(g.features[2].properties.color).toBe(mauAci(252))
    expect(mauAci(7)).toBe(mauAci(null))
    expect(mauAci(252)).toBe(mauAci(null))
    expect(mauAci(1)).not.toBe(mauAci(null))
  })
})
