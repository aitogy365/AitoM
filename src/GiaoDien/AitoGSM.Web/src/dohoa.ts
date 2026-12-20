// DH-3 (bộ bản vẽ 7.2/7.3): mực áp tại đầu đo = cao độ đầu đo + áp lực / γw (γw theo hằng số chung hangso.ts – WEB-11); số đo đã là cột nước (m) thì dùng thẳng.
import { GAMMA_W } from './hangso'
export interface LiveValue { value: number | null; unit: string | null }

export function headOf(v: LiveValue | undefined, y: number): number | null {
  if (!v || v.value == null) return null
  const u = (v.unit ?? '').toLowerCase()
  if (u === 'm') return v.value
  const kpa = u === 'kpa' ? v.value : u === 'kg/cm²' || u === 'kg/cm2' ? v.value * 98.0665 : u === 'bar' ? v.value * 100 : u === 'mpa' ? v.value * 1000 : null
  return kpa == null ? null : y + kpa / GAMMA_W
}
