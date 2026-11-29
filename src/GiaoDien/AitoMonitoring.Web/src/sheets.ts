/**
 * Mẫu "tờ phiếu hiệu chuẩn" theo hãng – model (chủ dự án 29/11/2026: chọn Loại → Hãng → Model là hiện ngay bảng tham số ĐÚNG mẫu của hãng, điền vào,
 * có bảng Check trước khi sang cảm biến khác). Đợt 1: PIEZOMETER.
 *
 * Mỗi mẫu ghi đúng chữ in trên phiếu: tên khối hệ số, ký hiệu ô, công thức nguyên văn, tên cột bảng hiệu chuẩn, đơn vị số đọc của bảng.
 * Ô "chỉ để Check" (sheetOnly): hệ số in trên phiếu nhưng hệ thống không dùng khi tính tại công trường (vd. C của đa thức Geokon/Geositer – tính lại
 * từ số đọc ban đầu hiện trường), chỉ dùng để tính lại bảng của phiếu.
 *
 * Nguồn: Geositer GS-P01 – phiếu thật số 22035230710011 (tài liệu GS-P01 VW Piezometer, Bảng 2.1). Geokon 4500, ACE 1510/1560, GINTEC XTP – ký hiệu theo
 * sổ tay/phiếu đã dùng khi lập thư viện công thức (25/11/2026); bố cục chỉnh lại khi có ảnh phiếu thật của từng model.
 */
import { msg, type MsgRef } from './lang/tx'

export type ReadingUnit = 'HZ' | 'DIGIT' | 'PERIOD'
/** label: chữ in trên phiếu (giữ nguyên) hoặc chữ hệ thống (MsgRef – có bản tiếng Anh). */
export interface SheetField { name: string; label: string | MsgRef }
export interface SheetFormula {
  method: string
  /** Tên khối hệ số in trên phiếu. */
  section: string | MsgRef
  /** Công thức in nguyên văn trên phiếu. */
  printed: string
  fields: SheetField[]
  sheetOnly?: SheetField[]
  /** Đơn vị số đọc của bảng hiệu chuẩn. */
  reading: ReadingUnit
  /** Tên cột giá trị hãng tự tính bằng chính hệ số này. */
  calcColumn: string | MsgRef
  note?: MsgRef
}
export interface SheetTemplate {
  title: string | MsgRef
  /** Tên cột giá trị chuẩn và cột số đọc in trên phiếu. */
  appliedColumn: string | MsgRef
  readingColumn: string | MsgRef
  /** Số đọc zero nhà máy in trên phiếu (nếu phiếu có). */
  factoryZero?: string | MsgRef
  formulas: SheetFormula[]
  hint?: MsgRef
}

const BARO_NOTE = msg('Hệ số khí áp trên phiếu (S1 − S0)·F: chưa áp dụng – cảm biến thông hơi, hoặc dự án chưa có kênh khí áp kế.')

export const SHEETS: Record<string, SheetTemplate> = {
  'GEOSITER:GS-P01': {
    title: 'GS-P01 Vibrating Wire Piezometer – Calibration table',
    appliedColumn: 'Standard pressure (kPa)', readingColumn: 'Mean (B)',
    formulas: [
      { method: 'GEOSITER_LINEAR', section: 'Linear coefficient', printed: 'Line  P = G(R₁ − R₀) + K(T₁ − T₀)', reading: 'DIGIT', calcColumn: 'Calculate the pressure line',
        fields: [{ name: 'G', label: 'G' }, { name: 'K', label: 'Temperature coefficient K' }], note: BARO_NOTE },
      { method: 'GEOSITER_POLY', section: 'Polynomial coefficient', printed: 'Polynomial  P = AR₁² + BR₁ + C + K(T₁ − T₀)', reading: 'DIGIT', calcColumn: 'Calculating the pressure polynomial',
        fields: [{ name: 'A', label: 'A' }, { name: 'B', label: 'B' }, { name: 'K', label: 'Temperature coefficient K' }], sheetOnly: [{ name: 'C', label: 'C' }],
        note: msg('C trên phiếu chỉ dùng để Check. Tại công trường C tính lại từ số đọc ban đầu: C = −AR₀² − BR₀ (theo tài liệu GS-P01, mục 3).') },
    ],
    hint: msg('Đọc bằng máy OG-801 ở thang "B" (digit = Hz²/1000).'),
  },
  'GEOKON:4500': {
    title: 'Geokon Model 4500 – Vibrating Wire Pressure Transducer Calibration Report',
    appliedColumn: 'Applied Pressure', readingColumn: 'Average Gage Reading (digits)', factoryZero: 'Factory Zero Reading',
    formulas: [
      { method: 'GEOKON_LINEAR', section: 'Linear Gage Factor', printed: 'Linear  P = G(R₁ − R₀) + K(T₁ − T₀)', reading: 'DIGIT', calcColumn: 'Calculated Pressure – Linear',
        fields: [{ name: 'G', label: 'Linear Gage Factor G' }, { name: 'K', label: 'Thermal Factor K' }], note: BARO_NOTE },
      { method: 'GEOKON_POLY', section: 'Polynomial Gage Factors', printed: 'Polynomial  P = AR₁² + BR₁ + C + K(T₁ − T₀)', reading: 'DIGIT', calcColumn: 'Calculated Pressure – Polynomial',
        fields: [{ name: 'A', label: 'A' }, { name: 'B', label: 'B' }, { name: 'K', label: 'Thermal Factor K' }], sheetOnly: [{ name: 'C', label: 'C' }],
        note: msg('C trên phiếu chỉ dùng để Check. Tại công trường C tính lại từ số đọc ban đầu (Geokon 4500 §5).') },
    ],
  },
  'ACE:1510': {
    title: 'ACE Instrument – Calibration Sheet, VW Piezometer Model 1510 / 1560',
    appliedColumn: 'Pressure', readingColumn: 'Reading', factoryZero: 'Zero Reading',
    formulas: [
      { method: 'ACE_POLY_HZ', section: 'ABC Factor (Measuring: Hz)', printed: 'Pressure = A × Hz² + B × Hz + C − Tct × (Tc − Ti) − Bcb × (Bc − Bi)', reading: 'HZ',
        calcColumn: 'Calculated (ABC)', fields: [{ name: 'A', label: 'A Factor' }, { name: 'B', label: 'B Factor' }, { name: 'C', label: 'C Factor' }, { name: 'Tct', label: 'Tct' }],
        note: msg('Bcb (Baro. Coefficient): chưa áp dụng – piezometer 1510/1560 thông hơi (vented).') },
      { method: 'ACE_LINEAR', section: 'Gage Factor', printed: 'Pressure = G.F × (Current Reading − Zero Reading) − Tct × (Tc − Ti) − Bcb × (Bc − Bi)', reading: 'DIGIT',
        calcColumn: 'Calculated (G.F)', fields: [{ name: 'GF', label: 'Gage Factor (G.F)' }, { name: 'Tct', label: 'Tct' }],
        note: msg('Số đọc ACE theo 10³Hz² (= digit). Bcb: chưa áp dụng – piezometer thông hơi.') },
    ],
  },
  'GINTEC:XTP': {
    title: 'GINTEC XTP – Vibrating Wire Piezometer, calibration data',
    appliedColumn: 'Pressure (kPa)', readingColumn: 'F (Hz² × 10⁻³)', factoryZero: 'F₀',
    formulas: [
      { method: 'GINTEC_XTP', section: 'Calibration coefficients', printed: 'Pm = k × (F₀ − F) + b × (T − T₀)', reading: 'DIGIT', calcColumn: 'Calculated Pm',
        fields: [{ name: 'k', label: 'k (sensitivity)' }, { name: 'b', label: 'b (temperature)' }],
        note: msg('Chiều số đọc NGƯỢC: áp lực tăng thì F giảm – nhập k đúng như phiếu (thường dương).') },
    ],
  },
}

/** "Khác" – không có mẫu hãng: diễn đạt bằng lời theo dạng công thức trên phiếu. */
export const GENERIC: Record<string, SheetFormula> = {
  VW_LINEAR: { method: 'VW_LINEAR', section: msg('Hệ số × (Số đọc − Số đọc ban đầu)'), printed: 'V = G × (R₁ − R₀) + K × (T₁ − T₀)', reading: 'DIGIT', calcColumn: msg('Giá trị tính trên phiếu'),
    fields: [{ name: 'G', label: msg('G – hệ số') }, { name: 'K', label: msg('K – hệ số nhiệt (dấu như phiếu)') }] },
  VW_LINEAR_R0R1: { method: 'VW_LINEAR_R0R1', section: msg('Hệ số × (Số đọc ban đầu − Số đọc) – chiều ngược'), printed: 'V = G × (R₀ − R₁)', reading: 'DIGIT', calcColumn: msg('Giá trị tính trên phiếu'),
    fields: [{ name: 'G', label: msg('G – hệ số') }] },
  VW_POLY2: { method: 'VW_POLY2', section: msg('Đa thức A·R² + B·R + C'), printed: 'V = A × R₁² + B × R₁ + C + K × (T₁ − T₀)', reading: 'DIGIT', calcColumn: msg('Giá trị tính trên phiếu'),
    fields: [{ name: 'A', label: 'A' }, { name: 'B', label: 'B' }, { name: 'K', label: msg('K – hệ số nhiệt') }], sheetOnly: [{ name: 'C', label: 'C' }],
    note: msg('C trên phiếu chỉ dùng để Check; tại công trường C tính lại từ số đọc ban đầu (C = −A·R₀² − B·R₀).') },
  VW_PERIOD_K: { method: 'VW_PERIOD_K', section: msg('Theo chu kỳ (period units)'), printed: 'V = K × (10⁷/P₀² − 10⁷/P₁²)', reading: 'PERIOD', calcColumn: msg('Giá trị tính trên phiếu'),
    fields: [{ name: 'K', label: msg('K – hệ số') }] },
  VW_LINEAR_KB: { method: 'VW_LINEAR_KB', section: 'K × (F − F₀) + b × (T − T₀)', printed: 'V = K × (F − F₀) + b × (T − T₀)', reading: 'DIGIT', calcColumn: msg('Giá trị tính trên phiếu'),
    fields: [{ name: 'K', label: msg('K – hệ số') }, { name: 'b', label: msg('b – hệ số nhiệt') }] },
  VW_LINEAR_KB_REVERSED: { method: 'VW_LINEAR_KB_REVERSED', section: msg('K × (F₀ − F) + b × (T − T₀) – chiều ngược'), printed: 'V = K × (F₀ − F) + b × (T − T₀)', reading: 'DIGIT',
    calcColumn: msg('Giá trị tính trên phiếu'), fields: [{ name: 'K', label: msg('K – hệ số') }, { name: 'b', label: msg('b – hệ số nhiệt') }] },
}

/** Loại cảm biến đã có tờ phiếu (đợt 1: Piezometer). */
export const SHEET_TYPES = ['VW_PIEZOMETER']

export const READING_LABEL: Record<ReadingUnit, string | MsgRef> = { HZ: 'Hz', DIGIT: 'digit (Hz²/1000)', PERIOD: msg('chu kỳ × 10⁷') }

/** Mẫu của cảm biến (null = loại chưa có tờ phiếu). Hãng "Khác" → mẫu chung theo công thức. */
export function sheetOf(type: string, brand: string, model: string): SheetTemplate | null {
  if (!SHEET_TYPES.includes(type)) return null
  return SHEETS[`${brand}:${model}`] ?? {
    title: msg('Phiếu hiệu chuẩn (hãng khác)'), appliedColumn: msg('Giá trị chuẩn'), readingColumn: msg('Số đọc'), factoryZero: msg('Số đọc zero trên phiếu'),
    formulas: Object.values(GENERIC),
    hint: msg('Chọn khối công thức GIỐNG phiếu: hệ số nhân hiệu số đọc, hay đa thức A·R² + B·R + C; số đọc theo Hz, digit hay chu kỳ; hệ số nhiệt đứng sau dấu + hay −.'),
  }
}
