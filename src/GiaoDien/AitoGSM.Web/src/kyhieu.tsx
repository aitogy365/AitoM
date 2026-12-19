// Thư viện ký hiệu cảm biến theo TCVN 8215:2009 – Phụ lục B (chủ dự án 19/12/2026). Nét vẽ: kyhieu-tcvn8215.ts (trích tự động từ tiêu chuẩn).
// Gán ký hiệu: thuật ngữ đại lượng đã duyệt (QuantityTerm) ưu tiên, rồi loại thiết bị (PointType). Không có trong tiêu chuẩn → null (chấm tròn mặc định).
import { TCVN8215_SYMBOLS, type InstrumentSymbol } from './kyhieu-tcvn8215'
import { txLang } from './lang/tx'

export type SymbolViewKind = 'elev' | 'plan' | 'side'

const BY_CODE = new Map(TCVN8215_SYMBOLS.map(s => [s.code, s]))
export const kyHieuTheoMa = (code: string): InstrumentSymbol | null => BY_CODE.get(code) ?? null

/** Thuật ngữ đại lượng (tn.docx, 28 cặp) → mã ký hiệu. */
const BY_TERM: Record<string, string> = {
  PORE_WATER_PRESSURE: 'AKRO', ABUTMENT_SEEPAGE: 'AKT', FOUNDATION_SEEPAGE: 'AKT', UPLIFT_PRESSURE: 'AKT',
  PHREATIC_LINE: 'BH', GROUNDWATER_LEVEL: 'BH', JOINT_DISPLACEMENT: 'Kh', EARTH_PRESSURE: 'AKĐ', // i18n-bo-qua: mã ký hiệu TCVN 8215
  REINFORCEMENT_STRESS: 'AKCT', CONCRETE_TEMPERATURE: 'NKB', CONCRETE_STRESS: 'AKB1', HYDRODYNAMIC_PRESSURE: 'AKĐO', // i18n-bo-qua: mã ký hiệu TCVN 8215
  SETTLEMENT: 'M.S', DAM_DISPLACEMENT: 'M.N', GNSS: 'M.N', TOTAL_STATION: 'M.N', DEFLECTION: 'Hn', VIBRATION: 'AKR',
}
/** Loại thiết bị (mã PointType) → mã ký hiệu, khớp theo từ khóa. */
const BY_TYPE: [RegExp, string][] = [
  [/PIEZO/, 'AKRO'], [/CRACK|JOINT/, 'Kh'], [/EARTH_PRESSURE|PRESSURE_CELL/, 'AKĐ'], [/REBAR/, 'AKCT'], [/TEMPERATURE|THERMIS/, 'NKB'], // i18n-bo-qua: mã ký hiệu TCVN 8215
  [/CONCRETE_STRAIN|STRESSMETER|STRAIN/, 'AKB1'], [/SETTLEMENT/, 'M.S'], [/PLUMB|PENDULUM/, 'Hn'], [/STANDPIPE|PHREATIC/, 'BH'], [/VIBRA|ACCEL/, 'AKR'],
  [/PRISM|GNSS|TARGET/, 'M.N'],
]

export function kyHieuCho(x: { pointType?: string | null; quantityTerm?: string | null }): InstrumentSymbol | null {
  const t = x.quantityTerm ? BY_TERM[x.quantityTerm] : undefined
  if (t) return kyHieuTheoMa(t)
  const p = (x.pointType ?? '').toUpperCase()
  const hit = p ? BY_TYPE.find(([rx]) => rx.test(p)) : undefined
  return hit ? kyHieuTheoMa(hit[1]) : null
}

/** Ký hiệu dạng SVG (theo màu chữ). */
export function KyHieu({ s, view = 'plan', size = 24, title }: { s: InstrumentSymbol; view?: SymbolViewKind; size?: number; title?: string }) {
  const v = s[view]
  const name = txLang() === 'en' ? s.en : s.vi
  return <svg className="ky-hieu" width={size} height={size} viewBox="0 0 48 48" role="img" aria-label={title || `${s.code} – ${name}`}>
    {title !== '' && <title>{title ?? `${s.code} – ${name}`}</title>}
    {v.d && <path d={v.d} fill="none" stroke="currentColor" strokeWidth={1.4} vectorEffect="non-scaling-stroke" />}
    {v.fill && <path d={v.fill} fill="currentColor" />}
  </svg>
}

/** Vẽ ký hiệu lên Canvas 2D (màn hình Đồ họa): tâm (cx, cy), cạnh `size` px. */
export function veKyHieu(g: CanvasRenderingContext2D, s: InstrumentSymbol, view: SymbolViewKind, cx: number, cy: number, size: number, color: string) {
  const v = s[view]; const k = size / 48
  g.save(); g.translate(cx - size / 2, cy - size / 2); g.scale(k, k)
  g.strokeStyle = color; g.fillStyle = color; g.lineWidth = 1.4 / k
  if (v.d) g.stroke(new Path2D(v.d))
  if (v.fill) g.fill(new Path2D(v.fill))
  g.restore()
}

export { TCVN8215_SYMBOLS }
