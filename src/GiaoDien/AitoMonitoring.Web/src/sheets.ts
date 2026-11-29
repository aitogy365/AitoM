/**
 * Mẫu "tờ phiếu hiệu chuẩn" theo hãng – model (chủ dự án 29/11/2026: chọn Loại → Hãng → Model là hiện ngay bảng tham số ĐÚNG mẫu của hãng, điền vào,
 * có bảng Check trước khi sang cảm biến khác). Đợt 1: Piezometer; đợt 2 (30/11/2026): Pressure Cell, Displacement Transducer / Extensometer, Tiltmeter,
 * Strain Gauge, Stressmeter.
 *
 * Mỗi mẫu ghi đúng chữ in trên phiếu: tên khối hệ số, ký hiệu ô, công thức nguyên văn, tên cột bảng hiệu chuẩn, đơn vị số đọc của bảng.
 * Ô "chỉ để Check" (sheetOnly): hệ số in trên phiếu nhưng hệ thống không dùng khi tính tại công trường (vd. C của đa thức Geokon/Geositer – tính lại
 * từ số đọc ban đầu hiện trường), chỉ dùng để tính lại bảng của phiếu.
 *
 * Nguồn: Geositer GS-P01 – phiếu thật số 22035230710011 (tài liệu GS-P01 VW Piezometer, Bảng 2.1). Các model khác – ký hiệu theo sổ tay/phiếu đã dùng
 * khi lập thư viện công thức (25/11/2026, SetupLibrary.Brands); bố cục chỉnh lại khi có ảnh phiếu thật của từng model. Model có công thức đặc thù
 * (Geokon 4400/4430 tra M, B, L; 4200; 4911; 4900; 6300; GINTEC XTS; OG-YB01) chưa có mẫu → khai theo form công thức.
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

/** Geokon – bảng phiếu (Linear Gage Factor G + Polynomial A, B, C + Thermal Factor K) dùng chung cho 4500 / 4800 / 4450. */
function geokon(title: string, quantity: string, linearNote?: MsgRef): SheetTemplate {
  return {
    title, appliedColumn: `Applied ${quantity}`, readingColumn: 'Average Gage Reading (digits)', factoryZero: 'Factory Zero Reading',
    formulas: [
      { method: 'GEOKON_LINEAR', section: 'Linear Gage Factor', printed: 'Linear  V = G(R₁ − R₀) + K(T₁ − T₀)', reading: 'DIGIT', calcColumn: `Calculated ${quantity} – Linear`,
        fields: [{ name: 'G', label: 'Linear Gage Factor G' }, { name: 'K', label: 'Thermal Factor K' }], note: linearNote },
      { method: 'GEOKON_POLY', section: 'Polynomial Gage Factors', printed: 'Polynomial  V = AR₁² + BR₁ + C + K(T₁ − T₀)', reading: 'DIGIT', calcColumn: `Calculated ${quantity} – Polynomial`,
        fields: [{ name: 'A', label: 'A' }, { name: 'B', label: 'B' }, { name: 'K', label: 'Thermal Factor K' }], sheetOnly: [{ name: 'C', label: 'C' }],
        note: msg('C trên phiếu chỉ dùng để Check. Tại công trường C tính lại từ số đọc ban đầu (Geokon 4500 §5).') },
    ],
  }
}

/** ACE – khối "ABC Factor (Measuring: Hz)" và (nếu phiếu có) "Gage Factor" theo 10³Hz². */
function ace(title: string, quantity: string, opts: { gf?: boolean; tct?: boolean; note?: MsgRef; gfNote?: MsgRef } = {}): SheetTemplate {
  const { gf = true, tct = true, note, gfNote = msg('Số đọc ACE theo 10³Hz² (= digit).') } = opts
  const tail = tct ? ' − Tct × (Tc − Ti)' : ''
  const tctField: SheetField[] = tct ? [{ name: 'Tct', label: 'Tct' }] : []
  const formulas: SheetFormula[] = [
    { method: 'ACE_POLY_HZ', section: 'ABC Factor (Measuring: Hz)', printed: `${quantity} = A × Hz² + B × Hz + C${tail}`, reading: 'HZ', calcColumn: 'Calculated (ABC)',
      fields: [{ name: 'A', label: 'A Factor' }, { name: 'B', label: 'B Factor' }, { name: 'C', label: 'C Factor' }, ...tctField], note },
  ]
  if (gf) formulas.push({ method: 'ACE_LINEAR', section: 'Gage Factor', printed: `${quantity} = G.F × (Current Reading − Zero Reading)${tail}`, reading: 'DIGIT',
    calcColumn: 'Calculated (G.F)', fields: [{ name: 'GF', label: 'Gage Factor (G.F)' }, ...tctField], note: gfNote })
  return { title, appliedColumn: quantity, readingColumn: 'Reading', factoryZero: 'Zero Reading', formulas }
}

/** Geositer – khối hệ số tuyến tính V = G(R₁ − R₀) + K(T₁ − T₀), R = Hz²/1000. */
function geositerLinear(title: string, applied: string, symbol: string, calcColumn: string): SheetTemplate {
  return {
    title, appliedColumn: applied, readingColumn: 'Mean (B)',
    formulas: [{ method: 'GEOSITER_LINEAR', section: 'Linear coefficient', printed: `${symbol} = G(R₁ − R₀) + K(T₁ − T₀)`, reading: 'DIGIT', calcColumn,
      fields: [{ name: 'G', label: 'G' }, { name: 'K', label: 'Temperature coefficient K' }] }],
    hint: OG801,
  }
}

/** GINTEC – chiều thuận V = k(F − F₀) + b(T − T₀), F = Hz² × 10⁻³ (XTE / XTR / XTD). */
function gintec(title: string, applied: string, symbol: string, note?: MsgRef): SheetTemplate {
  return {
    title, appliedColumn: applied, readingColumn: 'F (Hz² × 10⁻³)', factoryZero: 'F₀',
    formulas: [{ method: 'GINTEC_LINEAR', section: 'Calibration coefficients', printed: `${symbol} = k × (F − F₀) + b × (T − T₀)`, reading: 'DIGIT', calcColumn: `Calculated ${symbol}`,
      fields: [{ name: 'k', label: 'k (sensitivity)' }, { name: 'b', label: 'b (temperature)' }], note }],
  }
}
const OG801 = msg('Đọc bằng máy OG-801 ở thang "B" (digit = Hz²/1000).')
const GINTEC_SELF_COMP = msg('Tài liệu GINTEC: đầu đo đã tự bù nhiệt – b để trống nếu phiếu không ghi.')

/** Khóa "HÃNG:MODEL" – dùng cho mọi loại cảm biến của model (sheetOf tra "HÃNG:MODEL:LOẠI" trước nếu cần mẫu riêng theo loại). */
export const SHEETS: Record<string, SheetTemplate> = {
  // ---- Piezometer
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
    hint: OG801,
  },
  'GEOKON:4500': geokon('Geokon Model 4500 – Vibrating Wire Pressure Transducer Calibration Report', 'Pressure', BARO_NOTE),
  'ACE:1510': ace('ACE Instrument – Calibration Sheet, VW Piezometer Model 1510 / 1560', 'Pressure',
    { note: msg('Bcb (Baro. Coefficient): chưa áp dụng – piezometer 1510/1560 thông hơi (vented).'),
      gfNote: msg('Số đọc ACE theo 10³Hz² (= digit). Bcb: chưa áp dụng – piezometer thông hơi.') }),
  'GINTEC:XTP': {
    title: 'GINTEC XTP – Vibrating Wire Piezometer, calibration data',
    appliedColumn: 'Pressure (kPa)', readingColumn: 'F (Hz² × 10⁻³)', factoryZero: 'F₀',
    formulas: [
      { method: 'GINTEC_XTP', section: 'Calibration coefficients', printed: 'Pm = k × (F₀ − F) + b × (T − T₀)', reading: 'DIGIT', calcColumn: 'Calculated Pm',
        fields: [{ name: 'k', label: 'k (sensitivity)' }, { name: 'b', label: 'b (temperature)' }],
        note: msg('Chiều số đọc NGƯỢC: áp lực tăng thì F giảm – nhập k đúng như phiếu (thường dương).') },
    ],
  },
  // ---- Pressure Cell
  'GEOKON:4800': geokon('Geokon Model 4800 – Vibrating Wire Earth Pressure Cell Calibration Report', 'Pressure'),
  'ACE:1910': ace('ACE Instrument – Calibration Sheet, VW Earth Pressure Cell Model 1910', 'Pressure'),
  'GEOSITER:GS-PC01': geositerLinear('GS-PC01 Vibrating Wire Earth Pressure Cell – Calibration table', 'Standard pressure', 'P', 'Calculate the pressure line'),
  'GINTEC:XTE': gintec('GINTEC XTE – Soil Pressure Gauge, calibration data', 'Pressure', 'Pm'),
  // ---- Displacement Transducer / Extensometer / Tiltmeter
  'GEOKON:4450': geokon('Geokon Model 4450 – Vibrating Wire Displacement Transducer Calibration Report', 'Displacement'),
  'GEOKON:6350': geokon('Geokon Model 6350 – Vibrating Wire Tiltmeter Calibration Report', 'Tilt'),
  'ACE:1310': ace('ACE Instrument – Calibration Sheet, VW Jointmeter Model 1310 / 1320', 'Displacement'),
  'GEOSITER:CRACK': geositerLinear('Vibrating Wire Crack Meter – Calibration table', 'Standard displacement', 'L', 'Calculate the displacement line'),
  'GINTEC:XTD': gintec('GINTEC XTD – Joint / Seam Gauge, calibration data', 'Displacement', 'Jm', GINTEC_SELF_COMP),
  // ---- Strain Gauge / Stressmeter
  'ACE:1240': ace('ACE Instrument – Calibration Sheet, VW Embedment Strain Gage Model 1240', 'Microstrain', { gf: false, tct: false }),
  'ACE:1265': ace('ACE Instrument – Calibration Sheet, VW Rebar Stressmeter Model 1265', 'Microstrain', { gf: false, tct: false }),
  // ---- Rebar – chiều thuận/ngược do người dùng tự chốt theo phiếu (chủ dự án 30/11/2026)
  'GEOSITER:GS-RSM01': {
    title: 'GS-RSM01 Vibrating Wire Rebar Strain Meter – Calibration table', appliedColumn: 'Standard force', readingColumn: 'Mean (B)',
    formulas: [
      { method: 'GEOSITER_LINEAR', section: msg('Chiều thuận – số đọc tăng khi kéo'), printed: 'F = G(R₁ − R₀) + K(T₁ − T₀)', reading: 'DIGIT', calcColumn: 'Calculate the force line',
        fields: [{ name: 'G', label: 'G' }, { name: 'K', label: 'Temperature coefficient K' }] },
      { method: 'VW_LINEAR_KB_REVERSED', section: msg('Chiều ngược – số đọc giảm khi kéo'), printed: 'N = K(F₀ − Fᵢ) + b(Tᵢ − T₀)', reading: 'DIGIT', calcColumn: 'Calculate the force line',
        fields: [{ name: 'K', label: 'K' }, { name: 'b', label: 'b' }] },
    ],
    hint: msg('Chiều thuận hay ngược do người dùng tự chốt theo phiếu hiệu chuẩn của cảm biến. Chọn sai chiều thì bảng Check báo "ngược dấu".'),
  },
  'GINTEC:XTR': gintec('GINTEC XTR – Steel Bar Gauge, calibration data', 'Stress', 'σm', GINTEC_SELF_COMP),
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

/** Loại cảm biến có tờ phiếu. Công thức không có khối trên tờ phiếu thì hộp cảm biến tự quay về form công thức (ProjectSetup). */
export const SHEET_TYPES = ['VW_PIEZOMETER', 'VW_EARTH_PRESSURE', 'VW_CRACKMETER', 'VW_STRAIN', 'VW_STRESSMETER', 'VW_REBAR', 'VW_TILTMETER_1', 'VW_TILTMETER_2',
  ...[1, 2, 3, 4, 5, 6].map(n => `VW_EXTENSOMETER_${n}`)]

export const READING_LABEL: Record<ReadingUnit, string | MsgRef> = { HZ: 'Hz', DIGIT: 'digit (Hz²/1000)', PERIOD: msg('chu kỳ × 10⁷') }

/** Mẫu của cảm biến (null = loại / model chưa có tờ phiếu). Hãng "Khác" (model = '') → mẫu chung theo công thức. */
export function sheetOf(type: string, brand: string, model: string): SheetTemplate | null {
  if (!SHEET_TYPES.includes(type)) return null
  if (model) return SHEETS[`${brand}:${model}:${type}`] ?? SHEETS[`${brand}:${model}`] ?? null
  return {
    title: msg('Phiếu hiệu chuẩn (hãng khác)'), appliedColumn: msg('Giá trị chuẩn'), readingColumn: msg('Số đọc'), factoryZero: msg('Số đọc zero trên phiếu'),
    formulas: Object.values(GENERIC),
    hint: msg('Chọn khối công thức GIỐNG phiếu: hệ số nhân hiệu số đọc, hay đa thức A·R² + B·R + C; số đọc theo Hz, digit hay chu kỳ; hệ số nhiệt đứng sau dấu + hay −.'),
  }
}
