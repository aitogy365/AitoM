import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { CopyResult, SheetGrid } from './SheetGrid'
import { fold, mapCells, toNum, type ColSpec, type SheetData } from './sheet'
import { detectAngleUnit, fmtDms, fmtDmsSp, needsUnitPick, parseAngle, type AngMode, type AngUnit } from './angle'
import { CLASSES, horizontalFromSlope, preClosures, samplePn } from './plannet'
import { NetCheck, issueCells, type NetRef, type NetScreen } from './NetCheck'
import { NetTests, testIndex, vClass } from './NetTests'
import { nhanTinh, sapXepTinh, type BangKinhTuyen } from '../kinhtuyen'

/**
 * Bình sai lưới mặt bằng kiểu HHMaps (chủ dự án 28/11/2026: "TRIỂN KHAI TIẾP LƯỚI MẶT BẰNG … BẢNG NHẬP LIỆU THÔNG MINH, CÁC CƠ CHẾ CHỌN ĐƠN VỊ ĐO GÓC THÔNG MINH").
 * 4 bảng nhập kiểu Excel (tọa độ gốc, góc, cạnh, phương vị); đơn vị góc tự nhận theo cột (đpg, D.MMSS, độ-phút-giây, độ, gon) kèm cột "giá trị hiểu được";
 * kiểm tra ngay khép vòng tại điểm và khép tam giác trước khi bình sai; tiêu chuẩn TCVN 9398:2012 (Bảng 2, mục 4.4, 4.5) và TCVN 9399:2012 (ổn định mốc).
 * Từ điển vi/en riêng (CO_TU_DIEN_RIENG).
 */
const PN = {
  vi: {
    project: 'Tên công trình', projectPh: 'LƯỚI KHỐNG CHẾ MẶT BẰNG', sample: 'Số liệu mẫu', cls: 'Cấp chính xác (TCVN 9398:2012 Bảng 2)', custom: 'Tùy chọn',
    c1: 'Cấp 1 – mβ 3″, cạnh 1/25 000', c2: 'Cấp 2 – mβ 5″, cạnh 1/10 000', c3: 'Cấp 3 – mβ 10″, cạnh 1/5 000', c4: 'Cấp 4 – mβ 30″, cạnh 1/2 000',
    method: 'Phương pháp', dep: 'Phụ thuộc', free: 'Tự do – định vị theo điểm gần đúng', acc: 'Độ chính xác đo', mb: 'SS góc mβ (″)', ma: 'SS cạnh a (mm)', mbppm: 'b (ppm)', maz: 'SS phương vị (″)', mr: 'SS hướng (″)', mrHint: 'Để trống = mβ/√2.',
    prov: 'Tỉnh – kinh tuyến trục (ghi vào báo cáo)', provNone: '— không ghi —', provHint: 'Tên tỉnh theo văn bản năm 2001 (trước sắp xếp tỉnh 2025). Chỉ ghi vào kết quả và báo cáo – cải chính cạnh tính theo khoảng cách tới kinh tuyến trục (Y − 500 000).', kProv: 'Kinh tuyến trục',
    red: 'Cải chính cạnh', rNone: 'Không hiệu chỉnh', rHn72: 'HN-72 (Gauss)', rUtm3: 'VN-2000 (UTM – 3°)', rUtm6: 'VN-2000 (UTM – 6°)',
    surf: 'Về mặt', sNone: 'Không hiệu chỉnh', sEll: 'Mặt ellipsoid', sH: 'Mặt có độ cao (m)', hMean: 'Độ cao TB khu đo (m)',
    geoidN: 'Dị thường độ cao N (m)', geoidHint: 'Độ cao trắc địa h = H + N, N lấy từ mô hình geoid tại khu đo. 0 = coi H là độ cao trên ellipsoid.',
    dForm: 'Dạng sai số cạnh', dLin: 'a + b·D', dQuad: '√(a² + (b·D)²)',
    azKind: 'Phương vị đo là', azGeo: 'Phương vị trắc địa (thiên văn, con quay, GNSS) – cộng góc hội tụ', azGrid: 'Phương vị tọa độ (lưới)',
    angIn: 'Đơn vị góc nhập', angAuto: 'Tự động', uDpg: 'đpg liền (DDDMMSS.ss)', uDmmss: 'D.MMSS (máy tính)', uDms: 'Độ phút giây tách', uDeg: 'Độ thập phân', uGon: 'Gon (grad)',
    forAng: 'Góc đo', forAz: 'Phương vị', got: (u: string) => `đã nhận: ${u}`, unsure: 'chưa chắc – chọn đơn vị ở ô bên trái trước khi bình sai', pickUnit: (s: string) => `Chưa chắc đơn vị góc của cột ${s} (số thập phân có thể là độ hoặc gon) – chọn đơn vị ở mục «Đơn vị góc nhập» rồi bình sai.`,
    why: { symbols: 'có ký hiệu ° ′ ″ hoặc khoảng trắng', packed: 'số liền ≥ 5 chữ số, phút giây < 60', calc: 'phần lẻ ≥ 4 chữ số, phút giây < 60', gon: 'có giá trị 360–400', decimal: 'số thập phân thường – có thể là độ hoặc gon', none: 'chưa có số liệu' } as Record<string, string>,
    outFmt: 'Định dạng kết quả', secDec: 'Giây lẻ', mDec: 'Mét lẻ', stab: 'Tiêu chuẩn ổn định Ds (mm)', stabHint: 'TCVN 9399:2012 PL C: mốc ổn định khi độ lệch ≤ t·M (t = 3). HHMaps mặc định 5 mm.',
    autoDatum: 'Tự loại dần mốc không ổn định khỏi định vị',
    prevSig: 'SS tọa độ chu kỳ trước (mm)', prevSigHint: 'Sai số trung phương mỗi thành phần X, Y của tọa độ chu kỳ trước; 0 = coi như không sai số.',
    sigDs: 'σDs (m)', tStat: 'T', fCrit: 'F (95 %)',
    stabTestHint: (f: number) => `Kiểm định thống kê: nhóm mốc định vị qua kiểm định tương thích toàn cục (Pelzer, loại dần mốc đóng góp lớn nhất); từng mốc T = dᵀQ⁻¹d / (2·Mo²) so với F(95 %; 2, ${f}) – T > F: dịch chuyển có ý nghĩa thống kê. Tiêu chuẩn Ds là tiêu chí phụ: mốc ổn định khi không có ý nghĩa thống kê VÀ Ds ≤ tiêu chuẩn.`,
    checkPending: (n: number) => `${n} vấn đề kiểm tra trước bình sai – ô cần xem được tô đỏ.`, checkOpen: 'Xem danh sách',
    projHint: (km: number) => `Tọa độ dạng VN-2000 cách kinh tuyến trục ≈ ${km} km – cạnh đo mặt đất cần cải chính về mặt chiếu, chọn`,
    tabXy: 'Tọa độ gốc', tabXyFree: 'Tọa độ gần đúng / chu kỳ trước', tabAng: 'Góc đo', tabDist: 'Cạnh đo', tabAz: 'Phương vị đo', tabDir: 'Hướng đo', forDir: 'Hướng',
    station: 'Trạm đo', target: 'Điểm ngắm', dirV: 'Hướng', dirSet: 'Vòng', sDir: 'Sai số riêng (″)', orient: 'Định hướng z', adjR: 'Hướng sau BS',
    dirT: 'Bảng trị đo, số hiệu chỉnh và trị bình sai hướng', sumDir: (n: number, k: number) => `${n} hướng (${k} vòng)`, iSet1: 'Vòng chỉ có 1 hướng – không dùng được',
    hintDir: 'Số đọc bàn độ ngang theo vòng đo: mỗi (trạm, vòng) có một ẩn định hướng – các góc suy từ cùng vòng không bị coi là độc lập. Vòng trống = 1; mỗi vòng ≥ 2 hướng.',
    pt: 'Tên điểm', x: 'Tọa độ X (m)', y: 'Tọa độ Y (m)', note: 'Ghi chú', left: 'Điểm trái', mid: 'Điểm giữa', right: 'Điểm phải', ang: 'Góc bằng', sAng: 'Sai số riêng (″)',
    from: 'Điểm đầu', to: 'Điểm cuối', dist: 'Cạnh đo (m)', sDist: 'Sai số riêng (mm)', az: 'Góc phương vị', sAz: 'Sai số riêng (″)', seen: 'Giá trị hiểu',
    hintXyDep: 'Điểm gốc cố định. X – hướng Bắc, Y – hướng Đông (VN-2000: X ≈ 1 000 000 – 2 600 000 m).',
    hintXyFree: 'Các mốc chuẩn với tọa độ chu kỳ trước (hoặc gần đúng) – dùng để định vị lưới tự do và đánh giá ổn định.',
    hintAng: 'Góc tại điểm giữa, đo từ hướng điểm trái quay thuận chiều kim đồng hồ tới điểm phải. Dán thẳng từ Excel / HHMaps.',
    hintDist: 'Cạnh nằm ngang đã đo (m). Sai số riêng để trống = a + b·ppm.', hintAz: 'Phương vị đo (vd. thiên văn, con quay, GNSS) – định hướng lưới khi chỉ có 1 điểm gốc.',
    iName: 'Thiếu tên điểm', iSame: 'Tên điểm trùng nhau trong cùng dòng', iNum: 'Không phải số', iPos: 'Phải là số dương', iDup: 'Trùng tên với dòng khác', iNotObs: 'Điểm không có trong trị đo',
    iAng: { empty: 'Thiếu góc', format: 'Không đọc được góc theo đơn vị đang chọn', min: 'Phút ≥ 60', sec: 'Giây ≥ 60', range: 'Góc phải trong [0°, 360°)' } as Record<string, string>,
    swapHint: 'Cột X và Y có vẻ bị đảo (VN-2000: X lớn hơn Y).', swap: 'Đổi X ↔ Y',
    sumPts: (n: number) => `${n} điểm`, sumKnown: (n: number) => `${n} điểm có tọa độ`, sumNew: (n: number) => `${n} điểm mới`, sumObs: (a: number, d: number, z: number) => `${a} góc · ${d} cạnh · ${z} phương vị`,
    sumRed: (n: number) => `số trị đo thừa ${n}`, connOk: 'lưới liên thông', connBad: (k: number) => `lưới hở ${k} phần – phần không nối / không có gốc sẽ không tính`, errCells: (n: number) => `${n} ô cần sửa`,
    needAz: 'Chỉ có 1 điểm gốc: cần thêm phương vị đo hoặc điểm gốc thứ hai.', needXy: 'Chưa có điểm gốc.', needXyFree: 'Cần ít nhất 2 mốc có tọa độ để định vị lưới tự do.', needDist: 'Cần ít nhất một cạnh đo (tỷ lệ lưới).',
    pre: 'Kiểm tra sơ bộ (trước bình sai)', preTri: (ok: number, n: number) => `Khép tam giác: ${ok}/${n} đạt`, preSt: (ok: number, n: number) => `Khép vòng tại điểm: ${ok}/${n} đạt`,
    preWorst: (s: string, w: string, l: string) => `lớn nhất ${s}: W = ${w}″ (giới hạn ±${l}″)`,
    draft: 'Số liệu tự lưu nháp trong trình duyệt này (không gửi lên máy chủ).', wb: (n: number) => `Đã nhập ${n} trang tính vào các thẻ tương ứng.`,
    solve: 'Bình sai', solving: 'Đang bình sai…', noObs: 'Chưa có trị đo.',
    kMo: 'Mo – SSTP trọng số đơn vị', kWeakP: 'Điểm yếu nhất (Mp)', kWeakS: 'Cạnh yếu nhất', kWeakA: 'Phương vị yếu nhất', kClos: 'Sai số khép đạt', kStab: 'Mốc ổn định / không ổn định',
    stabT: 'Bảng kết quả đánh giá độ ổn định của mốc cơ sở', result: 'Kết quả phân tích', inDatum: 'Định vị', stabCrit: (s: string) => `Tiêu chuẩn đánh giá ổn định Ds: ${s} (mm)`,
    coordT: 'Bảng thành quả tọa độ bình sai', relT: 'Bảng tương hỗ vị trí điểm', len: 'Chiều dài (m)', azim: 'Phương vị', angT: 'Bảng trị đo, số hiệu chỉnh và trị bình sai góc',
    obs: 'Góc đo', shc: 'SHC (″)', adjA: 'Góc sau BS', distT: 'Bảng trị đo, số hiệu chỉnh và trị bình sai cạnh', ell: 'Cải chính Elip', utm: 'Cải chính UTM', shcM: 'SHC (m)', adjD: 'Cạnh BS (m)',
    azT: 'Bảng trị đo, số hiệu chỉnh và trị bình sai phương vị', adjZ: 'PV sau BS', closT: 'Kết quả kiểm tra sai số khép', kind: { STATION: 'Khép vòng điểm', TRIANGLE: 'Tam giác', FIXED: 'Góc cố định' } as Record<string, string>,
    lim: 'Giới hạn (″)', ok: 'Đạt', over: 'Vượt hạn', fixedOk: 'Phù hợp', fixedBad: 'Lệch – xem ổn định mốc', warnT: 'Lưu ý về số liệu', steps: 'Định vị lưới',
    stable: 'Ổn định', unstable: 'Không ổn định', showAll: (n: number) => `Hiện cả ${n} dòng`, accT: 'Kết quả đánh giá độ chính xác lưới', dof: 'Bậc tự do',
    dKind: 'Loại cạnh đo', kH: 'Cạnh ngang', kS: 'Cạnh nghiêng (máy tự quy về ngang)', zen: 'Góc thiên đỉnh Z', dhL: 'Chênh cao Δh (m)', distS: 'Cạnh nghiêng (m)', hzPrev: 'Cạnh ngang (m)',
    kSHint: 'Mỗi cạnh nhập kèm góc thiên đỉnh Z (cùng đơn vị với góc đo) hoặc chênh cao Δh theo tia ngắm. Z: D = S·sinZ − (1 − k)/2·S²·sinZ·cosZ / R (độ cong Trái Đất và chiết quang, k mặc định 0,13); Δh: D = √(S² − Δh²).', refK: 'Hệ số chiết quang k',
    hintDistS: 'Cạnh nghiêng đã đo (m) kèm Z hoặc Δh – cột "Cạnh ngang" là giá trị máy sẽ dùng. Sai số riêng để trống = a + b·ppm.',
    iZdh: 'Cần góc thiên đỉnh Z hoặc chênh cao Δh', iZ: 'Z phải trong khoảng (0°, 180°)', iDh: 'Δh phải nhỏ hơn cạnh nghiêng', slopeC: 'Cải chính nghiêng',
    ellA: 'Elip a (m)', ellB: 'Elip b (m)', ellAz: 'PV trục lớn', ellHint: 'Elip sai số 1σ (a – bán trục lớn, b – bán trục nhỏ; a² + b² = Mp²). Elip 95 %: nhân a, b với 2,4477.',
    dirC: 'CC hướng (″)', conv: 'Hội tụ γ (″)', kChi: 'Kiểm định χ²', pass: 'Đạt', fail: 'Không đạt',
  },
  en: {
    project: 'Project name', projectPh: 'HORIZONTAL CONTROL NETWORK', sample: 'Sample data', cls: 'Accuracy class (TCVN 9398:2012 Table 2)', custom: 'Custom',
    c1: 'Class 1 – mβ 3″, distance 1/25,000', c2: 'Class 2 – mβ 5″, distance 1/10,000', c3: 'Class 3 – mβ 10″, distance 1/5,000', c4: 'Class 4 – mβ 30″, distance 1/2,000',
    method: 'Method', dep: 'Dependent', free: 'Free – positioned on approximate points', acc: 'Measurement accuracy', mb: 'Angle mβ (″)', ma: 'Distance a (mm)', mbppm: 'b (ppm)', maz: 'Azimuth (″)', mr: 'Direction (″)', mrHint: 'Empty = mβ/√2.',
    prov: 'Province – central meridian (shown in the report)', provNone: '— not stated —', provHint: 'Province names as in the 2001 circular (before the 2025 merger). Recorded in the result and report only – the reduction uses the distance to the central meridian (Y − 500,000).', kProv: 'Central meridian',
    red: 'Distance reduction', rNone: 'None', rHn72: 'HN-72 (Gauss)', rUtm3: 'VN-2000 (UTM – 3°)', rUtm6: 'VN-2000 (UTM – 6°)',
    surf: 'Reduce to', sNone: 'None', sEll: 'Ellipsoid', sH: 'Surface at height (m)', hMean: 'Mean site height (m)',
    geoidN: 'Geoid undulation N (m)', geoidHint: 'Ellipsoidal height h = H + N, N taken from a geoid model at the site. 0 = H is taken as the ellipsoidal height.',
    dForm: 'Distance error form', dLin: 'a + b·D', dQuad: '√(a² + (b·D)²)',
    azKind: 'Measured azimuths are', azGeo: 'Geodetic (astronomic, gyro, GNSS) – convergence applied', azGrid: 'Grid azimuths',
    angIn: 'Input angle unit', angAuto: 'Automatic', uDpg: 'packed DDDMMSS.ss', uDmmss: 'D.MMSS (calculator)', uDms: 'Separate D M S', uDeg: 'Decimal degrees', uGon: 'Gon (grad)',
    forAng: 'Angles', forAz: 'Azimuths', got: (u: string) => `detected: ${u}`, unsure: 'not certain – choose the unit on the left before adjusting', pickUnit: (s: string) => `The angle unit of the ${s} column is not certain (decimals may be degrees or gon) – choose the unit under «Input angle unit», then adjust.`,
    why: { symbols: 'has ° ′ ″ symbols or spaces', packed: 'packed numbers ≥ 5 digits, minutes/seconds < 60', calc: '≥ 4 decimals, minutes/seconds < 60', gon: 'values between 360 and 400', decimal: 'plain decimals – degrees or gon', none: 'no data yet' } as Record<string, string>,
    outFmt: 'Result format', secDec: 'Second decimals', mDec: 'Metre decimals', stab: 'Stability criterion Ds (mm)', stabHint: 'TCVN 9399:2012 App. C: stable when the deviation ≤ t·M (t = 3). HHMaps default 5 mm.',
    autoDatum: 'Remove unstable benchmarks from positioning step by step',
    prevSig: 'Previous-epoch coord. std. (mm)', prevSigHint: 'Standard deviation of each X, Y component of the previous-epoch coordinates; 0 = treated as error-free.',
    sigDs: 'σDs (m)', tStat: 'T', fCrit: 'F (95 %)',
    stabTestHint: (f: number) => `Statistical test: the positioning group passes the global congruence test (Pelzer, removing the largest contributor step by step); each benchmark T = dᵀQ⁻¹d / (2·Mo²) vs F(95 %; 2, ${f}) – T > F: significant movement. The Ds criterion is secondary: stable when not significant AND Ds ≤ criterion.`,
    checkPending: (n: number) => `${n} pre-adjustment issues – cells to check are highlighted.`, checkOpen: 'Show list',
    projHint: (km: number) => `VN-2000-like coordinates ≈ ${km} km from the central meridian – ground distances need reduction to the projection, choose`,
    tabXy: 'Fixed coordinates', tabXyFree: 'Approximate / previous coordinates', tabAng: 'Angles', tabDist: 'Distances', tabAz: 'Azimuths', tabDir: 'Directions', forDir: 'Directions',
    station: 'Station', target: 'Target', dirV: 'Direction', dirSet: 'Set', sDir: 'Own std. (″)', orient: 'Orientation z', adjR: 'Adjusted',
    dirT: 'Directions: observed, corrections, adjusted', sumDir: (n: number, k: number) => `${n} directions (${k} sets)`, iSet1: 'Set with a single direction – unusable',
    hintDir: 'Horizontal circle readings per set: each (station, set) has one orientation unknown – angles from the same set are not treated as independent. Empty set = 1; each set needs ≥ 2 directions.',
    pt: 'Point', x: 'X (m)', y: 'Y (m)', note: 'Note', left: 'Left point', mid: 'Middle point', right: 'Right point', ang: 'Horizontal angle', sAng: 'Own std. (″)',
    from: 'From', to: 'To', dist: 'Distance (m)', sDist: 'Own std. (mm)', az: 'Azimuth', sAz: 'Own std. (″)', seen: 'Read as',
    hintXyDep: 'Fixed points. X – North, Y – East (VN-2000: X ≈ 1,000,000 – 2,600,000 m).',
    hintXyFree: 'Benchmarks with previous-epoch (or approximate) coordinates – used to position the free network and assess stability.',
    hintAng: 'Angle at the middle point, clockwise from the left point to the right point. Paste straight from Excel / HHMaps.',
    hintDist: 'Measured horizontal distances (m). Own std. empty = a + b·ppm.', hintAz: 'Measured azimuths (astronomic, gyro, GNSS) – orient the network when there is only 1 fixed point.',
    iName: 'Missing point name', iSame: 'Repeated point name in the row', iNum: 'Not a number', iPos: 'Must be positive', iDup: 'Duplicate name', iNotObs: 'Point not in the observations',
    iAng: { empty: 'Missing angle', format: 'Cannot read the angle in the selected unit', min: 'Minutes ≥ 60', sec: 'Seconds ≥ 60', range: 'Angle must be in [0°, 360°)' } as Record<string, string>,
    swapHint: 'X and Y look swapped (VN-2000: X is larger than Y).', swap: 'Swap X ↔ Y',
    sumPts: (n: number) => `${n} points`, sumKnown: (n: number) => `${n} with coordinates`, sumNew: (n: number) => `${n} new points`, sumObs: (a: number, d: number, z: number) => `${a} angles · ${d} distances · ${z} azimuths`,
    sumRed: (n: number) => `redundancy ${n}`, connOk: 'network connected', connBad: (k: number) => `open network, ${k} parts – parts not linked / without fixed points are skipped`, errCells: (n: number) => `${n} cells to fix`,
    needAz: 'Only 1 fixed point: add a measured azimuth or a second fixed point.', needXy: 'No fixed point yet.', needXyFree: 'At least 2 benchmarks with coordinates are needed to position a free network.', needDist: 'At least one distance is needed (network scale).',
    pre: 'Pre-check (before adjustment)', preTri: (ok: number, n: number) => `Triangle closures: ${ok}/${n} passed`, preSt: (ok: number, n: number) => `Station closures: ${ok}/${n} passed`,
    preWorst: (s: string, w: string, l: string) => `largest ${s}: W = ${w}″ (limit ±${l}″)`,
    draft: 'Data is saved as a draft in this browser only (never sent to the server).', wb: (n: number) => `Imported ${n} sheets into the matching tabs.`,
    solve: 'Adjust', solving: 'Adjusting…', noObs: 'No observations entered.',
    kMo: 'Mo – std. error of unit weight', kWeakP: 'Weakest point (Mp)', kWeakS: 'Weakest side', kWeakA: 'Weakest azimuth', kClos: 'Closures passed', kStab: 'Stable / unstable benchmarks',
    stabT: 'Benchmark stability assessment', result: 'Result', inDatum: 'Positioning', stabCrit: (s: string) => `Stability criterion Ds: ${s} (mm)`,
    coordT: 'Adjusted coordinates', relT: 'Relative point positions', len: 'Length (m)', azim: 'Azimuth', angT: 'Angles: observed, corrections, adjusted',
    obs: 'Observed', shc: 'Corr. (″)', adjA: 'Adjusted', distT: 'Distances: observed, corrections, adjusted', ell: 'Ellipsoid corr.', utm: 'Projection corr.', shcM: 'Corr. (m)', adjD: 'Adjusted (m)',
    azT: 'Azimuths: observed, corrections, adjusted', adjZ: 'Adjusted', closT: 'Closure checks', kind: { STATION: 'Station closure', TRIANGLE: 'Triangle', FIXED: 'Fixed angle' } as Record<string, string>,
    lim: 'Limit (″)', ok: 'Passed', over: 'Exceeded', fixedOk: 'Consistent', fixedBad: 'Deviates – see stability', warnT: 'Data notes', steps: 'Network positioning',
    stable: 'Stable', unstable: 'Unstable', showAll: (n: number) => `Show all ${n} rows`, accT: 'Network accuracy assessment', dof: 'Degrees of freedom',
    dKind: 'Distance type', kH: 'Horizontal', kS: 'Slope (reduced to horizontal)', zen: 'Zenith angle Z', dhL: 'Height diff. Δh (m)', distS: 'Slope distance (m)', hzPrev: 'Horizontal (m)',
    kSHint: 'Enter each distance with its zenith angle Z (same unit as the angles) or the line-of-sight height difference Δh. Z: D = S·sinZ − (1 − k)/2·S²·sinZ·cosZ / R (earth curvature and refraction, k default 0.13); Δh: D = √(S² − Δh²).', refK: 'Refraction coefficient k',
    hintDistS: 'Measured slope distances (m) with Z or Δh – the "Horizontal" column is the value used. Own std. empty = a + b·ppm.',
    iZdh: 'A zenith angle Z or a height difference Δh is needed', iZ: 'Z must be within (0°, 180°)', iDh: 'Δh must be smaller than the slope distance', slopeC: 'Slope corr.',
    ellA: 'Ellipse a (m)', ellB: 'Ellipse b (m)', ellAz: 'Major axis az.', ellHint: '1σ error ellipse (a – semi-major, b – semi-minor axis; a² + b² = Mp²). 95 % ellipse: multiply a, b by 2.4477.',
    dirC: 'Arc-to-chord (″)', conv: 'Convergence γ (″)', kChi: 'χ² test', pass: 'Passed', fail: 'Failed',
  },
}
type PnDict = typeof PN.vi
const UNITS: AngUnit[] = ['dpg', 'dmmss', 'dms', 'deg', 'gon']
const uName = (u: AngUnit, L: PnDict) => ({ dpg: L.uDpg, dmmss: L.uDmmss, dms: L.uDms, deg: L.uDeg, gon: L.uGon })[u]

export interface PnApi { post: (path: string, body: unknown) => Promise<unknown>; download: (tool: string, fmt: string, body: unknown) => Promise<void> }
export interface PnCommon { step3: string; export: string; locked: string; expert: string; rows: (n: number) => string }
interface PlotPt { name: string; e: number; n: number; fixed?: boolean }

export function PlanNetTool({ id, office, onUnlock, lang, api, tx, plot }: {
  id: 'plan-fixed' | 'plan-free'; office: boolean; onUnlock: () => void; lang: string; api: PnApi; tx: PnCommon
  plot: (pts: PlotPt[], links: [string, string][], vec?: Record<string, { de: number; dn: number; code: string }>) => ReactNode
}) {
  const L: PnDict = lang === 'en' ? PN.en : PN.vi
  const free = id === 'plan-free'
  const [tab, setTab] = useState<'xy' | 'ang' | 'dist' | 'az' | 'dir'>('xy')
  const DRAFT = `aito.tools.${id}.draft`
  type Draft = { xy: string[][]; ang: string[][]; dist: string[][]; az: string[][]; dir?: string[][]; slope?: boolean; angMode?: AngMode; azMode?: AngMode; dirMode?: AngMode }
  const d0 = useMemo(() => { try { return JSON.parse(localStorage.getItem(DRAFT) ?? 'null') as Draft | null } catch { return null } }, [DRAFT])
  const [xy, setXy] = useState<string[][]>(d0?.xy ?? []); const [ang, setAng] = useState<string[][]>(d0?.ang ?? [])
  const [dist, setDist] = useState<string[][]>(d0?.dist ?? []); const [az, setAz] = useState<string[][]>(d0?.az ?? [])
  /** TL-19: hướng đo theo vòng (trạm, điểm ngắm, hướng, vòng, σ, ghi chú). */
  const [dir, setDir] = useState<string[][]>(d0?.dir ?? []); const [dirMode, setDirMode] = useState<AngMode>(d0?.dirMode ?? 'auto')
  /** Cạnh nghiêng: bảng cạnh thêm cột Z và Δh (đầu, cuối, S, Z, Δh, σ, ghi chú); cạnh ngang: (đầu, cuối, D, σ, ghi chú). */
  const [slope, setSlope] = useState<boolean>(d0?.slope ?? false)
  const [angMode, setAngMode] = useState<AngMode>(d0?.angMode ?? 'auto'); const [azMode, setAzMode] = useState<AngMode>(d0?.azMode ?? 'auto')
  useEffect(() => {
    const h = window.setTimeout(() => { try { localStorage.setItem(DRAFT, JSON.stringify({ xy, ang, dist, az, dir, slope, angMode, azMode, dirMode })) } catch { /* trình duyệt chặn lưu */ } }, 400)
    return () => window.clearTimeout(h)
  }, [DRAFT, xy, ang, dist, az, dir, slope, angMode, azMode, dirMode])
  const pickSlope = (v: boolean) => {
    if (v === slope) return
    // đổi bố cục cột nhưng giữ số liệu: ngang → nghiêng chèn 2 cột Z, Δh trống; nghiêng → ngang bỏ Z, Δh
    setDist(dist.map(r => v ? [r[0] ?? '', r[1] ?? '', r[2] ?? '', '', '', r[3] ?? '', r[4] ?? ''] : [r[0] ?? '', r[1] ?? '', r[2] ?? '', r[5] ?? '', r[6] ?? '']))
    setSlope(v); setRes(null)
  }
  const [name, setName] = useState(''); const [cls, setCls] = useState('c2')
  const [mb, setMb] = useState('5'); const [da, setDa] = useState('3'); const [db, setDb] = useState('2'); const [mz, setMz] = useState('1'); const [mr, setMr] = useState('')
  const [proj, setProj] = useState<'none' | 'hn72' | 'utm3' | 'utm6'>('none'); const [surf, setSurf] = useState<'none' | 'ellipsoid' | 'height'>('none')
  const [hMean, setHMean] = useState('0'); const [h0, setH0] = useState('0'); const [geoidN, setGeoidN] = useState('0'); const [dQuad, setDQuad] = useState(false)
  // TL-24: tỉnh theo bảng kinh tuyến trục VN-2000 (Thông tư 973/2001/TT-TCĐC) – số liệu lấy từ máy chủ khi chọn UTM 3°
  const [prov, setProv] = useState(''); const [bang, setBang] = useState<BangKinhTuyen | null>(null); const [resProv, setResProv] = useState('')
  useEffect(() => {
    if (proj !== 'utm3' || bang) return
    let off = false
    void fetch(`/api/v1/tools/vn2000-meridians?lang=${lang}`, { credentials: 'same-origin' }).then(r => r.ok ? r.json() as Promise<BangKinhTuyen> : null).then(b => { if (!off && b) setBang(b) }).catch(() => { /* bảng không tải được → vẫn bình sai bình thường */ })
    return () => { off = true }
  }, [proj, bang, lang])
  const provRow = proj === 'utm3' ? bang?.rows.find(r => r.province === prov) : undefined
  const [azKind, setAzKind] = useState<'geo' | 'grid'>('geo')   // 11/12/2026: phương vị trắc địa → lưới cần góc hội tụ kinh tuyến
  const [secDec, setSecDec] = useState(2); const [mDec, setMDec] = useState(3)
  const [stab, setStab] = useState('5'); const [autoDatum, setAutoDatum] = useState(true); const [prevSig, setPrevSig] = useState('0')
  const [wbInfo, setWbInfo] = useState(''); const [all, setAll] = useState(false)
  const [busy, setBusy] = useState(false); const [err, setErr] = useState<string | null>(null); const [res, setRes] = useState<any>(null) // eslint-disable-line @typescript-eslint/no-explicit-any
  const pickCls = (k: string) => { setCls(k); const c = CLASSES.find(x => x.key === k); if (c) setMb(String(c.mb)) }

  const sample = () => {
    const s = samplePn(free)
    setXy(s.xy); setAng(s.ang); setDist(s.dist); setAz(s.az); setDir([]); setSlope(false); setAngMode('auto'); setAzMode('auto'); setRes(null); setErr(null)
    setName(free ? 'LƯỚI CƠ SỞ QUAN TRẮC CHUYỂN DỊCH – CHU KỲ 2 (MẪU)' : 'LƯỚI KHỐNG CHẾ MẶT BẰNG THI CÔNG (MẪU)')
    pickCls('c1'); setDa('2'); setDb('2'); setProj('none'); setSurf('none'); setTab('ang')
  }

  /** Đơn vị góc: tự nhận theo cột hoặc người dùng ép. */
  const angDet = useMemo(() => detectAngleUnit(ang.map(r => r[3] ?? '')), [ang])
  const azDet = useMemo(() => detectAngleUnit(az.map(r => r[2] ?? '')), [az])
  const angUnit: AngUnit = angMode === 'auto' ? angDet.unit : angMode
  const azUnit: AngUnit = azMode === 'auto' ? azDet.unit : azMode
  const dirDet = useMemo(() => detectAngleUnit(dir.map(r => r[2] ?? '')), [dir])
  const dirUnit: AngUnit = dirMode === 'auto' ? dirDet.unit : dirMode
  // góc thiên đỉnh: cùng máy đo với góc bằng – tự nhận riêng nếu cột Z có số liệu, không thì theo đơn vị góc đo
  const zDet = useMemo(() => detectAngleUnit(slope ? dist.map(r => r[3] ?? '') : []), [dist, slope])
  const zUnit: AngUnit = angMode === 'auto' ? (zDet.why !== 'none' ? zDet.unit : angUnit) : angMode
  /** TL-17: cột góc máy chưa chắc đơn vị (vd. số thập phân – độ hay gon) → bắt chọn đơn vị trước khi bình sai. */
  const mustPick = [needsUnitPick(angMode, angDet) && L.forAng, needsUnitPick(azMode, azDet) && L.forAz, needsUnitPick(dirMode, dirDet) && L.forDir, slope && needsUnitPick(angMode, zDet) && L.zen]
    .filter((x): x is string => !!x)
  /** Hệ số chiết quang k (TL-18): gửi lên máy chủ và dùng cho cột xem trước "Cạnh ngang" – cùng công thức với máy chủ. */
  const [refK, setRefK] = useState('0.13')
  const kVal = (() => { const v = toNum(refK); return Number.isFinite(v) && v >= 0 && v <= 1 ? v : 0.13 })()

  const parsed = useMemo(() => {
    const filled = (r: string[]) => r.some(v => (v ?? '').trim() !== '')
    const ix = new Map<string, string>(), ia = new Map<string, string>(), id2 = new Map<string, string>(), iz = new Map<string, string>()
    const nm = (v: string | undefined) => (v ?? '').trim()
    const optS = (raw: string | undefined, key: string, m: Map<string, string>) => {
      const s = nm(raw); if (!s) return null
      const v = toNum(s); if (!(v > 0)) { m.set(key, L.iPos); return NaN } return v
    }
    const angles = ang.map((r, i) => ({ i, raw: r })).filter(x => filled(x.raw)).map(({ i, raw }) => {
      const l = nm(raw[0]), m = nm(raw[1]), rr = nm(raw[2]); const p = parseAngle(raw[3] ?? '', angUnit)
      if (!l) ia.set(`${i}-0`, L.iName); if (!m) ia.set(`${i}-1`, L.iName); if (!rr) ia.set(`${i}-2`, L.iName)
      if (l && m && rr && (l === m || m === rr || l === rr)) ia.set(`${i}-1`, L.iSame)
      if (p.err) ia.set(`${i}-3`, L.iAng[p.err])
      const s = optS(raw[4], `${i}-4`, ia)
      return { i, l, m, r: rr, v: p.deg, s, ok: !!(l && m && rr && l !== m && m !== rr && l !== rr && !p.err && s !== undefined && !Number.isNaN(s)) }
    })
    const dists = dist.map((r, i) => ({ i, raw: r })).filter(x => filled(x.raw)).map(({ i, raw }) => {
      const f = nm(raw[0]), t = nm(raw[1]); const v = toNum(raw[2] ?? '')
      if (!f) id2.set(`${i}-0`, L.iName); if (!t) id2.set(`${i}-1`, L.iName); if (f && f === t) id2.set(`${i}-1`, L.iSame)
      if (!(v > 0)) id2.set(`${i}-2`, Number.isFinite(v) ? L.iPos : L.iNum)
      let z: number | null = null, dh: number | null = null, zok = true
      if (slope) {
        const zr = nm(raw[3]), hr = nm(raw[4])
        if (zr) {
          const pz = parseAngle(zr, zUnit)
          if (pz.err) { id2.set(`${i}-3`, L.iAng[pz.err]); zok = false } else if (!(pz.deg > 0 && pz.deg < 180)) { id2.set(`${i}-3`, L.iZ); zok = false } else z = pz.deg
        }
        if (hr) {
          const h = toNum(hr)
          if (!Number.isFinite(h)) { id2.set(`${i}-4`, L.iNum); zok = false } else if (v > 0 && Math.abs(h) >= v) { id2.set(`${i}-4`, L.iDh); zok = false } else dh = h
        }
        if (!zr && !hr) { id2.set(`${i}-3`, L.iZdh); zok = false }
      }
      const s = optS(raw[slope ? 5 : 3], `${i}-${slope ? 5 : 3}`, id2)
      return { i, f, t, v, z, dh, s, ok: !!(f && t && f !== t && v > 0 && zok && !Number.isNaN(s)) }
    })
    const azs = az.map((r, i) => ({ i, raw: r })).filter(x => filled(x.raw)).map(({ i, raw }) => {
      const f = nm(raw[0]), t = nm(raw[1]); const p = parseAngle(raw[2] ?? '', azUnit)
      if (!f) iz.set(`${i}-0`, L.iName); if (!t) iz.set(`${i}-1`, L.iName); if (f && f === t) iz.set(`${i}-1`, L.iSame)
      if (p.err) iz.set(`${i}-2`, L.iAng[p.err])
      const s = optS(raw[3], `${i}-3`, iz)
      return { i, f, t, v: p.deg, s, ok: !!(f && t && f !== t && !p.err && !Number.isNaN(s)) }
    })
    const ir = new Map<string, string>()
    const dirs0 = dir.map((r, i) => ({ i, raw: r })).filter(x => filled(x.raw)).map(({ i, raw }) => {
      const st = nm(raw[0]), t = nm(raw[1]); const p = parseAngle(raw[2] ?? '', dirUnit); const set = nm(raw[3]) || '1'
      if (!st) ir.set(`${i}-0`, L.iName); if (!t) ir.set(`${i}-1`, L.iName); if (st && st === t) ir.set(`${i}-1`, L.iSame)
      if (p.err) ir.set(`${i}-2`, L.iAng[p.err])
      const s = optS(raw[4], `${i}-4`, ir)
      return { i, st, t, v: p.deg, set, s, ok: !!(st && t && st !== t && !p.err && !Number.isNaN(s)) }
    })
    const setCount = new Map<string, number>(); dirs0.filter(x => x.ok).forEach(x => setCount.set(x.st + '\u0000' + x.set, (setCount.get(x.st + '\u0000' + x.set) ?? 0) + 1))
    dirs0.forEach(x => { if (x.ok && (setCount.get(x.st + '\u0000' + x.set) ?? 0) < 2) ir.set(`${x.i}-3`, L.iSet1) })
    const okR = dirs0.filter(x => x.ok && (setCount.get(x.st + '\u0000' + x.set) ?? 0) >= 2)
    const nSets = new Set(okR.map(x => x.st + '\u0000' + x.set)).size
    const okA = angles.filter(x => x.ok), okD = dists.filter(x => x.ok), okZ = azs.filter(x => x.ok)
    const names = new Set<string>(); const links: [string, string][] = []
    okA.forEach(a => { names.add(a.l); names.add(a.m); names.add(a.r); links.push([a.m, a.l], [a.m, a.r]) })
    okD.forEach(d => { names.add(d.f); names.add(d.t); links.push([d.f, d.t]) })
    okZ.forEach(d => { names.add(d.f); names.add(d.t); links.push([d.f, d.t]) })
    okR.forEach(d => { names.add(d.st); names.add(d.t); links.push([d.st, d.t]) })
    const seen = new Set<string>()
    const pts = xy.map((r, i) => ({ i, raw: r })).filter(x => filled(x.raw)).map(({ i, raw }) => {
      const p = nm(raw[0]), X = toNum(raw[1] ?? ''), Y = toNum(raw[2] ?? '')
      if (!p) ix.set(`${i}-0`, L.iName)
      else if (seen.has(p)) ix.set(`${i}-0`, L.iDup)
      else if (names.size > 0 && !names.has(p)) ix.set(`${i}-0`, L.iNotObs)
      if (p) seen.add(p)
      if (!Number.isFinite(X)) ix.set(`${i}-1`, L.iNum); if (!Number.isFinite(Y)) ix.set(`${i}-2`, L.iNum)
      return { p, X, Y, ok: !!p && Number.isFinite(X) && Number.isFinite(Y) && (names.size === 0 || names.has(p)) }
    })
    const okP = pts.filter(x => x.ok)
    const swapped = okP.length >= 2 && okP.filter(p => p.Y > 1e6 && p.X < 1e6).length > okP.length / 2
    // liên thông
    const parent = new Map<string, string>(); const find = (x: string): string => { const q = parent.get(x) ?? x; if (q === x) return x; const r = find(q); parent.set(x, r); return r }
    links.forEach(([a, b]) => parent.set(find(a), find(b)))
    const comps = new Set([...names].map(find)).size
    const known = okP.length
    const newPts = [...names].filter(n => !okP.some(p => p.p === n)).length
    const unknown = free ? names.size : newPts
    const defect = free ? (okZ.length > 0 ? 2 : 3) : 0
    const redundancy = okA.length + okD.length + okZ.length + okR.length - nSets - 2 * unknown + defect
    const need: string[] = []
    if (!free && known === 0) need.push(L.needXy)
    if (!free && known === 1 && okZ.length === 0) need.push(L.needAz)
    if (free && known < 2) need.push(L.needXyFree)
    if ((free || known < 2) && okD.length === 0 && names.size > 0) need.push(L.needDist)
    const pre = okA.length > 0 ? preClosures(okA.map(a => ({ l: a.l, m: a.m, r: a.r, v: a.v, s: a.s ?? (toNum(mb) || 5) }))) : { station: [], tri: [] }
    return { ix, ia, id2, iz, ir, okA, okD, okZ, okR, nSets, okP, names: [...names].sort(), links, comps, known, newPts, redundancy, need, swapped, pre,
      errorCount: ix.size + ia.size + id2.size + iz.size + ir.size }
  }, [xy, ang, dist, az, dir, angUnit, azUnit, dirUnit, zUnit, slope, L, free, mb])

  const ptCols: ColSpec[] = [
    { key: 'p', label: L.pt, kind: 'text', aliases: /ten diem|^diem$|point|^name|^ma |^moc/ },
    { key: 'x', label: L.x, kind: 'num', aliases: /^x\b|toa do x|x ?\(m\)|north|^n\b|bac/ }, { key: 'y', label: L.y, kind: 'num', aliases: /^y\b|toa do y|y ?\(m\)|east|^e\b|dong/ },
    { key: 'n', label: L.note, kind: 'text', aliases: /ghi chu|note/ }]
  const angCols: ColSpec[] = [
    { key: 'l', label: L.left, kind: 'text', aliases: /(diem|dinh) trai|^trai|left|back/ }, { key: 'm', label: L.mid, kind: 'text', aliases: /(diem|dinh) giua|^giua|tram|station|middle|^at$/ },
    { key: 'r', label: L.right, kind: 'text', aliases: /(diem|dinh) phai|^phai|right|fore/ }, { key: 'v', label: `${L.ang} (${angUnit === 'dpg' ? 'đpg' : angUnit === 'gon' ? 'gon' : '°'})`, kind: 'angle', aliases: /goc( do| bang)?|angle|dpg|^gia tri/ },
    { key: 's', label: L.sAng, kind: 'num', optional: true, aliases: /sai so|sigma|std/ }, { key: 'n', label: L.note, kind: 'text', aliases: /ghi chu|note/ }]
  const distCols: ColSpec[] = [
    { key: 'f', label: L.from, kind: 'text', aliases: /diem dau|^dau|from|start/ }, { key: 't', label: L.to, kind: 'text', aliases: /diem cuoi|^cuoi|^to\b|end/ },
    { key: 'v', label: slope ? L.distS : L.dist, kind: 'num', aliases: slope ? /canh( nghieng| do)?|slope|^sd\b|dist|length|chieu dai|^s\b/ : /canh( do| ngang)?|dist|length|chieu dai|^s\b|^hd\b/ },
    ...(slope ? [{ key: 'z', label: `${L.zen} (${zUnit === 'dpg' ? 'đpg' : zUnit === 'gon' ? 'gon' : '°'})`, kind: 'angle' as const, optional: true, aliases: /thien dinh|zenith|goc dung|^z\b|^va?\b/ },
      { key: 'dh', label: L.dhL, kind: 'num' as const, optional: true, aliases: /chenh cao|^dh|delta ?h|height diff|^vd\b/ }] : []),
    { key: 's', label: L.sDist, kind: 'num', optional: true, aliases: /sai so|sigma|std|^ms/ },
    { key: 'n', label: L.note, kind: 'text', aliases: /ghi chu|note/ }]
  const azCols: ColSpec[] = [
    { key: 'f', label: L.from, kind: 'text', aliases: /diem dau|^dau|from|start/ }, { key: 't', label: L.to, kind: 'text', aliases: /diem cuoi|^cuoi|^to\b|end/ },
    { key: 'v', label: `${L.az} (${azUnit === 'dpg' ? 'đpg' : azUnit === 'gon' ? 'gon' : '°'})`, kind: 'angle', aliases: /phuong vi|pv|azimuth|bearing/ },
    { key: 's', label: L.sAz, kind: 'num', optional: true, aliases: /sai so|sigma|std/ }]

  const dirCols: ColSpec[] = [
    { key: 'st', label: L.station, kind: 'text', aliases: /tram( do| may)?|station|^at$|^st\b/ }, { key: 't', label: L.target, kind: 'text', aliases: /diem ngam|^ngam|target|^to\b|^bs\b|^fs\b/ },
    { key: 'v', label: `${L.dirV} (${dirUnit === 'dpg' ? 'đpg' : dirUnit === 'gon' ? 'gon' : '°'})`, kind: 'angle', aliases: /^huong|so doc|direction|reading|^hz\b/ },
    { key: 'k', label: L.dirSet, kind: 'text', optional: true, aliases: /^vong|^set\b|^lan do/ },
    { key: 's', label: L.sDir, kind: 'num', optional: true, aliases: /sai so|sigma|std/ }, { key: 'n', label: L.note, kind: 'text', aliases: /ghi chu|note/ }]
  const onWorkbook = (sheets: SheetData[]) => {
    const put = (re: RegExp) => sheets.find(x => re.test(fold(x.name)))
    const sx = put(/toa do|goc|xy|coord|point|diem/), sa = put(/goc do|angle|^goc/), sd = put(/canh|dist/), sz = put(/phuong vi|azim/), sr = put(/^huong|direction/)
    if (!sa && !sd && !sz && !sr) return false
    let n = 0
    const to = (cells: string[][], cs: ColSpec[]) => { n++; return mapCells(cells, cs).rows }
    if (sx && sx !== sa) setXy(to(sx.cells, ptCols)); if (sa) setAng(to(sa.cells, angCols)); if (sd) setDist(to(sd.cells, distCols)); if (sz) setAz(to(sz.cells, azCols)); if (sr) setDir(to(sr.cells, dirCols))
    setWbInfo(L.wb(n)); setRes(null)
    return true
  }

  const body = (accept = accepted) => ({
    acceptPartial: accept, name, grade: CLASSES.some(c => c.key === cls) ? L[cls as 'c1'] : null,
    sigmaAngleSec: toNum(mb), distAMm: toNum(da), distBPpm: toNum(db) || 0, sigmaAzSec: toNum(mz) || 1,
    projection: proj, surface: surf, azimuthGeodetic: azKind === 'geo', distQuadratic: dQuad, geoidN: surf === 'ellipsoid' ? toNum(geoidN) || 0 : 0, meanHeightM: toNum(hMean) || 0, surfaceHeightM: toNum(h0) || 0, stabilityMm: toNum(stab) || 5, autoDatum, prevSigmaMm: Math.max(0, toNum(prevSig) || 0), secDec, mDec,
    points: parsed.okP.map(p => ({ point: p.p, x: p.X, y: p.Y })),
    angles: parsed.okA.map(a => ({ left: a.l, mid: a.m, right: a.r, valueDeg: a.v, sigmaSec: a.s })),
    distances: parsed.okD.map(d => ({ from: d.f, to: d.t, valueM: d.v, sigmaMm: d.s, zenithDeg: slope ? d.z : null, dhM: slope ? d.dh : null })), slope, refractionK: kVal,
    azimuths: parsed.okZ.map(d => ({ from: d.f, to: d.t, valueDeg: d.v, sigmaSec: d.s })),
    directions: parsed.okR.map(d => ({ station: d.st, target: d.t, valueDeg: d.v, sigmaSec: d.s, set: d.set })), sigmaDirSec: toNum(mr) > 0 ? toNum(mr) : 0,
    province: provRow ? provRow.province : null,
  })
  const nObs = parsed.okA.length + parsed.okD.length + parsed.okZ.length + parsed.okR.length
  /** Tọa độ dạng VN-2000 (X 0,5–2,7 triệu, Y 50–950 nghìn): khoảng cách tới kinh tuyến trục (km) – xa thì cần cải chính cạnh. */
  const farCm = useMemo(() => {
    const ps = parsed.okP; if (ps.length === 0 || !ps.every(p => p.X > 5e5 && p.X < 2.7e6 && p.Y > 5e4 && p.Y < 9.5e5)) return 0
    return Math.abs(ps.reduce((a, p) => a + p.Y, 0) / ps.length - 5e5) / 1000
  }, [parsed.okP])
  // ---- kiểm tra trước bình sai (03/12/2026): phần không đạt + vị trí → hỏi bình sai phần đạt hay quay lại sửa
  const [screen, setScreen] = useState<NetScreen | null>(null); const [showCheck, setShowCheck] = useState(false)
  const [accepted, setAccepted] = useState(false)
  const [jump, setJump] = useState<{ tab: string; r: number; c: number; n: number } | null>(null)
  useEffect(() => { setAccepted(false); setScreen(null); setShowCheck(false) }, [xy, ang, dist, az, dir])
  const rowOf = (ref: NetRef) => {
    const m = { angle: ['ang', L.tabAng, parsed.okA], dist: ['dist', L.tabDist, parsed.okD], az: ['az', L.tabAz, parsed.okZ], dir: ['dir', L.tabDir, parsed.okR], coord: ['xy', free ? L.tabXyFree : L.tabXy, parsed.okP] } as const
    const t = m[ref.table as keyof typeof m]; if (!t) return null
    const it = (t[2] as readonly { i: number }[])[ref.row]
    return it ? { tab: t[0] as string, label: t[1] as string, row: it.i } : null
  }
  const marks = useMemo(() => issueCells(screen, rowOf), [screen]) // eslint-disable-line react-hooks/exhaustive-deps
  const merge = (a: Map<string, string>, b?: Map<string, string>) => b ? new Map([...b, ...a]) : a
  const goto = (t: string, r: number) => { setTab(t as typeof tab); setJump({ tab: t, r, c: 0, n: Date.now() }) }
  const solve = async (accept = accepted) => {
    if (nObs === 0) { setErr(L.noObs); setTab('ang'); return }
    if (mustPick.length > 0) { setErr(L.pickUnit(mustPick.join(', '))); return }
    setBusy(true); setErr(null)
    try { setRes(await api.post(`/${id}`, body(accept))); setResProv(provRow ? `${nhanTinh(provRow)} · ${bang?.source ?? ''}` : ''); setAll(false); setShowCheck(false) }
    catch (e) {
      setRes(null)
      const sc = (e as Error & { screen?: NetScreen }).screen
      if (sc) { setScreen(sc); setShowCheck(true) } else setErr(e instanceof Error ? e.message : String(e))
    } finally { setBusy(false) }
  }
  const exp = async (fmt: string) => {
    if (fmt !== 'pdf' && !office) { onUnlock(); return }
    setBusy(true); setErr(null)
    try { await api.download(id, fmt, body()) } catch (e) { setErr(e instanceof Error ? e.message : String(e)) } finally { setBusy(false) }
  }
  const first = useRef(true)
  useEffect(() => { if (first.current) { first.current = false; return } if (res != null) void solve() }, [lang]) // eslint-disable-line react-hooks/exhaustive-deps

  const radio = <T extends string>(v: T, cur: T, set: (x: T) => void, label: string) =>
    <label className="ln-radio"><input type="radio" checked={v === cur} onChange={() => { set(v); setRes(null) }} />{label}</label>
  const unitSel = (mode: AngMode, set: (m: AngMode) => void, det: ReturnType<typeof detectAngleUnit>, label: string) =>
    <div className="pn-unit"><span>{label}</span>
      <select value={mode} onChange={e => { set(e.target.value as AngMode); setRes(null) }} aria-label={label}>
        <option value="auto">{L.angAuto}</option>{UNITS.map(u => <option key={u} value={u}>{uName(u, L)}</option>)}</select>
      {mode === 'auto' && det.why !== 'none' && <small className={det.sure ? 'ok' : 'warn'} title={L.why[det.why]}>{det.sure ? '✓ ' : '⚠ '}{L.got(uName(det.unit, L))}{det.sure ? '' : ' – ' + L.unsure}</small>}
    </div>
  const S = (v: number) => (Math.abs(v) < 0.5 * Math.pow(10, -secDec) ? 0 : v).toFixed(secDec)
  const M = (v: number) => (Math.abs(v) < 0.5 * Math.pow(10, -mDec) ? 0 : v).toFixed(mDec)
  const angPrev = (r: number) => { const v = ang[r]?.[3]; if (!v?.trim()) return undefined; const p = parseAngle(v, angUnit); return p.err ? '✗' : fmtDms(p.deg, 2) }
  const hzPrev = (r: number) => {
    const row = dist[r]; if (!row) return undefined
    const S = toNum(row[2] ?? ''); if (!(S > 0)) return undefined
    const zr = (row[3] ?? '').trim(), hr = (row[4] ?? '').trim()
    let z: number | null = null, dh: number | null = null
    if (zr) { const pz = parseAngle(zr, zUnit); if (pz.err || !(pz.deg > 0 && pz.deg < 180)) return '✗'; z = pz.deg }
    else if (hr) { dh = toNum(hr); if (!Number.isFinite(dh) || Math.abs(dh) >= S) return '✗' } else return undefined
    return horizontalFromSlope(S, z, dh, kVal).toFixed(4)
  }
  const dirPrev = (r: number) => { const v = dir[r]?.[2]; if (!v?.trim()) return undefined; const p = parseAngle(v, dirUnit); return p.err ? '✗' : fmtDms(p.deg, 2) }
  const azPrev = (r: number) => { const v = az[r]?.[2]; if (!v?.trim()) return undefined; const p = parseAngle(v, azUnit); return p.err ? '✗' : fmtDms(p.deg, 2) }
  const pre = parsed.pre
  const worst = <T extends { w: number; lim: number }>(xs: T[]) => xs.reduce<T | null>((a, b) => !a || Math.abs(b.w) / b.lim > Math.abs(a.w) / a.lim ? b : a, null)
  const wt = worst(pre.tri), ws = worst(pre.station)

  /* eslint-disable @typescript-eslint/no-explicit-any -- kết quả máy chủ hiển thị trực tiếp */
  const rel = res ? (all ? res.relative : res.relative.slice(0, 40)) : []
  const closOk = res ? res.closures.filter((c: any) => c.kind !== 'FIXED' && c.ok).length : 0
  const closN = res ? res.closures.filter((c: any) => c.kind !== 'FIXED').length : 0
  const tix = testIndex(res?.tests)   // kiểm định Baarda theo dòng – tô đỏ số hiệu chỉnh
  const plotPts: PlotPt[] = res ? res.points.map((p: any) => ({ name: p.point, e: p.y, n: p.x, fixed: !free && p.known }))
    .concat(free ? [] : res.initial.map((p: any) => ({ name: p.point, e: p.y, n: p.x, fixed: true }))) : []
  const vec = res && free ? Object.fromEntries(res.stability.map((s: any) => [s.point, { de: s.dy * 1000, dn: s.dx * 1000, code: s.stable ? 'STABLE' : 'MOVED' }])) : undefined
  return <div className="tl-tool">
    <div className="tl-panel ln-panel">
      <div className="ln-top">
        <label>{L.cls}<select value={cls} onChange={e => pickCls(e.target.value)}>{CLASSES.map(c => <option key={c.key} value={c.key}>{L[c.key]}</option>)}<option value="custom">{L.custom}</option></select></label>
        <label className="ln-name">{L.project}<input value={name} onChange={e => setName(e.target.value)} placeholder={L.projectPh} maxLength={120} /></label>
        <span className="grow" /><button type="button" onClick={sample}>{L.sample}</button>
      </div>
      <div className="ln-body">
        <aside className="ln-side">
          <fieldset><legend>{L.method}</legend><b className="ln-mode">{free ? L.free : L.dep}</b>
            {free && <>
              <label className="check"><input type="checkbox" checked={autoDatum} onChange={e => setAutoDatum(e.target.checked)} />{L.autoDatum}</label>
              <label>{L.stab}<input className="num" value={stab} onChange={e => setStab(e.target.value)} inputMode="decimal" /></label>
              <small className="muted">{L.stabHint}</small>
              <label>{L.prevSig}<input className="num" value={prevSig} onChange={e => { setPrevSig(e.target.value); setRes(null) }} inputMode="decimal" /></label>
              <small className="muted">{L.prevSigHint}</small>
            </>}
          </fieldset>
          <fieldset><legend>{L.acc}</legend>
            <label className="ln-inline">{L.mb}<input className="num" value={mb} onChange={e => { setMb(e.target.value); setCls('custom') }} inputMode="decimal" /></label>
            <label className="ln-inline">{L.ma}<input className="num" value={da} onChange={e => setDa(e.target.value)} inputMode="decimal" /></label>
            <label className="ln-inline">{L.mbppm}<input className="num" value={db} onChange={e => setDb(e.target.value)} inputMode="decimal" /></label>
            <div className="ln-row"><span>{L.dForm}</span><select value={dQuad ? 'q' : 'l'} onChange={e => { setDQuad(e.target.value === 'q'); setRes(null) }} aria-label={L.dForm}><option value="l">{L.dLin}</option><option value="q">{L.dQuad}</option></select></div>
            <label className="ln-inline">{L.maz}<input className="num" value={mz} onChange={e => setMz(e.target.value)} inputMode="decimal" /></label>
            <label className="ln-inline" title={L.mrHint}>{L.mr}<input className="num" value={mr} onChange={e => { setMr(e.target.value); setRes(null) }} inputMode="decimal" placeholder={(toNum(mb) / Math.SQRT2 || 0).toFixed(2)} /></label>
          </fieldset>
          <fieldset><legend>{L.dKind}</legend>
            {radio<'h' | 's'>('h', slope ? 's' : 'h', v => pickSlope(v === 's'), L.kH)}{radio<'h' | 's'>('s', slope ? 's' : 'h', v => pickSlope(v === 's'), L.kS)}
            {slope && <><label className="ln-inline">{L.refK}<input className="num" value={refK} onChange={e => { setRefK(e.target.value); setRes(null) }} inputMode="decimal" /></label><small className="muted">{L.kSHint}</small></>}
          </fieldset>
          <fieldset><legend>{L.angIn}</legend>{unitSel(angMode, setAngMode, angDet, L.forAng)}{unitSel(azMode, setAzMode, azDet, L.forAz)}{unitSel(dirMode, setDirMode, dirDet, L.forDir)}</fieldset>
          <fieldset><legend>{L.red}</legend>
            {radio('none', proj, setProj, L.rNone)}{radio('hn72', proj, setProj, L.rHn72)}{radio('utm3', proj, setProj, L.rUtm3)}{radio('utm6', proj, setProj, L.rUtm6)}
            {proj === 'utm3' && bang && bang.rows.length > 0 && <label className="ln-inline" title={`${bang.source}. ${L.provHint}`}>{L.prov}<select value={prov} onChange={e => { setProv(e.target.value); setRes(null) }} aria-label={L.prov}>
              <option value="">{L.provNone}</option>{sapXepTinh(bang.rows).map(r => <option key={r.no} value={r.province}>{nhanTinh(r)}</option>)}</select></label>}
            {proj === 'none' && farCm > 20 && <div className="ln-hints"><span>💡 {L.projHint(Math.round(farCm))} <button type="button" className="small" onClick={() => setProj('utm3')}>{L.rUtm3}</button></span></div>}</fieldset>
          {proj !== 'none' && <fieldset><legend>{L.azKind}</legend>{radio('geo', azKind, setAzKind, L.azGeo)}{radio('grid', azKind, setAzKind, L.azGrid)}</fieldset>}
          <fieldset><legend>{L.surf}</legend>
            {radio('none', surf, setSurf, L.sNone)}{radio('ellipsoid', surf, setSurf, L.sEll)}{radio('height', surf, setSurf, L.sH)}
            {surf === 'height' && <input className="num" value={h0} onChange={e => setH0(e.target.value)} inputMode="decimal" aria-label={L.sH} />}
            {surf !== 'none' && <label className="ln-inline">{L.hMean}<input className="num" value={hMean} onChange={e => setHMean(e.target.value)} inputMode="decimal" /></label>}
            {surf === 'ellipsoid' && <><label className="ln-inline">{L.geoidN}<input className="num" value={geoidN} onChange={e => { setGeoidN(e.target.value); setRes(null) }} inputMode="decimal" /></label><small className="muted">{L.geoidHint}</small></>}
          </fieldset>
          <fieldset><legend>{L.outFmt}</legend>
            <div className="ln-row"><span>{L.secDec}</span><select value={secDec} onChange={e => setSecDec(+e.target.value)} aria-label={L.secDec}>{[1, 2, 3].map(d => <option key={d} value={d}>{(0).toFixed(d)}″</option>)}</select></div>
            <div className="ln-row"><span>{L.mDec}</span><select value={mDec} onChange={e => setMDec(+e.target.value)} aria-label={L.mDec}>{[3, 4].map(d => <option key={d} value={d}>{(0).toFixed(d)} m</option>)}</select></div>
          </fieldset>
        </aside>
        <section className="ln-main">
          <div className="ln-tabs" role="tablist">{([['xy', 'XY ' + (free ? L.tabXyFree : L.tabXy), parsed.okP.length, parsed.ix.size], ['ang', '∠ ' + L.tabAng, parsed.okA.length, parsed.ia.size],
            ['dist', '↔ ' + L.tabDist, parsed.okD.length, parsed.id2.size], ['az', '↗ ' + L.tabAz, parsed.okZ.length, parsed.iz.size], ['dir', '⊙ ' + L.tabDir, parsed.okR.length, parsed.ir.size]] as const).map(([k, label, cnt, bad]) =>
            <button key={k} type="button" role="tab" aria-selected={tab === k} className={tab === k ? 'on' : ''} onClick={() => setTab(k)}>{label}
              {cnt > 0 && <span className="ln-count">{cnt}</span>}{bad > 0 && <span className="ln-bad" title={L.errCells(bad)}>!</span>}</button>)}</div>
          <p className="muted small">{tab === 'xy' ? (free ? L.hintXyFree : L.hintXyDep) : tab === 'ang' ? L.hintAng : tab === 'dist' ? (slope ? L.hintDistS : L.hintDist) : tab === 'dir' ? L.hintDir : L.hintAz}</p>
          {parsed.swapped && tab === 'xy' && <div className="ln-hints"><span>💡 {L.swapHint} <button type="button" className="small" onClick={() => setXy(xy.map(r => [r[0], r[2], r[1], ...r.slice(3)]))}>{L.swap}</button></span></div>}
          {wbInfo && <div className="sg-info" role="status">{wbInfo}</div>}
          {tab === 'xy' && <SheetGrid id="x" lang={lang} cols={ptCols} rows={xy} setRows={r => { setXy(r); setRes(null) }} issues={merge(parsed.ix, marks.get('xy'))} suggest={parsed.names} jumpTo={jump?.tab === 'xy' ? jump : undefined}
            example={[['TC1', '1429644.546', '277440.123', ''], ['TC3', '1430047.671', '277817.577', '']]} sheetHint={/toa do|xy|coord/} onWorkbook={onWorkbook} />}
          {tab === 'ang' && <SheetGrid id="a" lang={lang} cols={angCols} rows={ang} setRows={r => { setAng(r); setRes(null) }} issues={merge(parsed.ia, marks.get('ang'))} suggest={parsed.names} minRows={25} jumpTo={jump?.tab === 'ang' ? jump : undefined}
            example={[['TC2', 'TC1', 'TC3', '515207.17', '', ''], ['TC3', 'TC1', 'TC4', '784041.46', '', '']]} sheetHint={/goc|angle/} onWorkbook={onWorkbook}
            preview={{ label: L.seen, value: angPrev }} />}
          {tab === 'dist' && <SheetGrid id={slope ? 'ds' : 'd'} lang={lang} cols={distCols} rows={dist} setRows={r => { setDist(r); setRes(null) }} issues={merge(parsed.id2, marks.get('dist'))} suggest={parsed.names} jumpTo={jump?.tab === 'dist' ? jump : undefined} minRows={20}
            example={slope ? [['TC1', 'TC2', '630.612', '884512', '', '', ''], ['TC1', 'TC3', '552.210', '', '-2.315', '', '']] : [['TC1', 'TC2', '630.578', '', ''], ['TC1', 'TC3', '552.205', '', '']]}
            sheetHint={/canh|dist/} onWorkbook={onWorkbook} preview={slope ? { label: L.hzPrev, value: hzPrev } : undefined} />}
          {tab === 'az' && <SheetGrid id="z" lang={lang} cols={azCols} rows={az} setRows={r => { setAz(r); setRes(null) }} issues={merge(parsed.iz, marks.get('az'))} suggest={parsed.names} minRows={8} jumpTo={jump?.tab === 'az' ? jump : undefined}
            example={[['TC1', 'TC3', '430659.00', '']]} sheetHint={/phuong vi|azim/} onWorkbook={onWorkbook} preview={{ label: L.seen, value: azPrev }} />}
          {tab === 'dir' && <SheetGrid id="r" lang={lang} cols={dirCols} rows={dir} setRows={r => { setDir(r); setRes(null) }} issues={merge(parsed.ir, marks.get('dir'))} suggest={parsed.names} minRows={20} jumpTo={jump?.tab === 'dir' ? jump : undefined}
            example={[['TC1', 'TC2', '0000000.00', '1', '', ''], ['TC1', 'TC3', '515207.17', '1', '', '']]} sheetHint={/huong|direction/} onWorkbook={onWorkbook} preview={{ label: L.seen, value: dirPrev }} />}
          {parsed.names.length > 0 && <div className="ln-summary">
            <span>{L.sumPts(parsed.names.length)}</span><span>{L.sumKnown(parsed.known)}</span><span>{L.sumNew(parsed.newPts)}</span>
            <span>{L.sumObs(parsed.okA.length, parsed.okD.length, parsed.okZ.length)}</span>
            {parsed.okR.length > 0 && <span>{L.sumDir(parsed.okR.length, parsed.nSets)}</span>}
            <span className={parsed.redundancy > 0 ? '' : 'bad'}>{L.sumRed(parsed.redundancy)}</span>
            <span className={parsed.comps <= 1 ? 'ok' : 'warn'}>{parsed.comps <= 1 ? '✓ ' + L.connOk : '⚠ ' + L.connBad(parsed.comps)}</span>
            {parsed.need.map(s => <span key={s} className="bad">{s}</span>)}
            {parsed.errorCount > 0 && <span className="bad">⚠ {L.errCells(parsed.errorCount)}</span>}
            {mustPick.length > 0 && <span className="bad">⚠ {L.pickUnit(mustPick.join(', '))}</span>}
          </div>}
          {(pre.tri.length > 0 || pre.station.length > 0) && <div className="ln-summary pn-pre"><b>{L.pre}:</b>
            {pre.tri.length > 0 && <span className={pre.tri.every(x => Math.abs(x.w) <= x.lim) ? 'ok' : 'bad'}>{L.preTri(pre.tri.filter(x => Math.abs(x.w) <= x.lim).length, pre.tri.length)}
              {wt && ` · ${L.preWorst(wt.p.join('-'), wt.w.toFixed(2), wt.lim.toFixed(2))}`}</span>}
            {pre.station.length > 0 && <span className={pre.station.every(x => Math.abs(x.w) <= x.lim) ? 'ok' : 'bad'}>{L.preSt(pre.station.filter(x => Math.abs(x.w) <= x.lim).length, pre.station.length)}
              {ws && ` · ${L.preWorst(ws.st, ws.w.toFixed(2), ws.lim.toFixed(2))}`}</span>}
          </div>}
          <p className="muted small">💾 {L.draft}</p>
          <div className="tl-solve"><span className="muted small">{tx.rows(nObs)}</span><button type="button" className="primary" disabled={busy || nObs === 0} onClick={() => void solve()}>{busy ? L.solving : L.solve}</button></div>
          {screen && showCheck && <NetCheck lang={lang} screen={screen} rowOf={rowOf} busy={busy} onGoto={goto}
            onAccept={() => { setAccepted(true); void solve(true) }} onBack={() => { setShowCheck(false); const f = screen.issues[0]?.refs.map(rowOf).find(Boolean); if (f) goto(f.tab, f.row) }} />}
          {screen && !showCheck && !res && <div className="alert warn">⚠ {L.checkPending(screen.issues.length)} <button type="button" className="small" onClick={() => setShowCheck(true)}>{L.checkOpen}</button></div>}
          {err && <div className="alert err">{err}</div>}
        </section>
      </div>
    </div>
    {res && <div className="tl-panel">
      <div className="tl-ph"><h3>{tx.step3}</h3><span className="grow" /><CopyResult lang={lang} /><span className="muted small">{tx.export}</span>
        {['pdf', 'docx', 'xlsx'].map(f => <button key={f} type="button" className={f === 'pdf' ? 'primary small' : 'small'} disabled={busy} onClick={() => void exp(f)}
          title={f !== 'pdf' && !office ? tx.locked : undefined}>{f !== 'pdf' && !office ? '🔒 ' : '↓ '}{f === 'pdf' ? 'PDF' : f === 'docx' ? 'Word' : 'Excel'}</button>)}</div>
      <div className="tl-kpis">{([
        [L.kMo, `${res.mo.toFixed(4)}`, ''],
        ...(resProv ? [[L.kProv, resProv, '']] : []),
        ...(res.weakPoint ? [[L.kWeakP, `${M(res.weakPoint.mp)} m · ${res.weakPoint.point}`, '']] : []),
        ...(res.weakSide ? [[L.kWeakS, `1/${Math.round(res.weakSide.relInv).toLocaleString()} · ${res.weakSide.from}–${res.weakSide.to}`, res.weakSide.relInv < 25000 ? 'warn' : '']] : []),
        ...(res.weakAz ? [[L.kWeakA, `${S(res.weakAz.maSec)}″ · ${res.weakAz.from}–${res.weakAz.to}`, '']] : []),
        ...(closN > 0 ? [[L.kClos, `${closOk} / ${closN}`, closOk < closN ? 'err' : 'ok']] : []),
        ...(free ? [[L.kStab, `${res.stable} / ${res.unstable}`, res.unstable > 0 ? 'err' : 'ok']] : []),
        ...(res.global ? [[L.kChi, res.global.ok ? L.pass : L.fail, res.global.ok ? 'ok' : 'err']] : []),
      ] as [string, string, string][]).map(([k, v, c]) => <div key={k} className={'tl-kpi ' + c}><span>{k}</span><b>{v}</b></div>)}</div>
      {plot(plotPts, parsed.links, vec)}
      {free && <><h4>{L.stabT}</h4>
        <div className="scroll"><table className="grid small"><thead><tr><th>#</th><th>{L.pt}</th><th className="num">Dx (m)</th><th className="num">Dy (m)</th><th className="num">Ds (m)</th>{res.congruence && <><th className="num">{L.sigDs}</th><th className="num">{L.tStat}</th><th className="num">{L.fCrit}</th></>}<th>{L.result}</th><th>{L.inDatum}</th></tr></thead>
          <tbody>{res.stability.map((s: any, i: number) => <tr key={s.point}><td>{i + 1}</td><td className="mono">{s.point}</td><td className="num mono">{M(s.dx)}</td><td className="num mono">{M(s.dy)}</td>
            <td className="num mono"><b>{M(s.ds)}</b></td>{res.congruence && <><td className="num mono">{M(s.sigmaDs)}</td><td className={'num mono' + (s.significant ? ' bad' : '')}>{s.tStat.toFixed(2)}</td><td className="num mono">{s.fCrit.toFixed(2)}</td></>}<td><span className={'tag ' + (s.stable ? 'ok' : 'err')}>{s.status}</span></td><td>{s.inDatum ? '✓' : '—'}</td></tr>)}</tbody></table></div>
        <p className="muted small">{L.stabCrit(res.stabilityMm.toFixed(1))}</p>
        {res.congruence && <p className="muted small">{L.stabTestHint(res.dof)}</p>}
        {res.steps.length > 0 && <ol className="tl-steps">{res.steps.map((s: string) => <li key={s}>{s}</li>)}</ol>}</>}
      <h4>{L.coordT}</h4>
      <div className="scroll"><table className="grid small"><thead><tr><th>#</th><th>{L.pt}</th><th className="num">X (m)</th><th className="num">Y (m)</th><th className="num">Mx (m)</th><th className="num">My (m)</th><th className="num">Mp (m)</th>
        {res.standard && <><th className="num">{L.ellA}</th><th className="num">{L.ellB}</th><th className="num">{L.ellAz}</th></>}</tr></thead>
        <tbody>{res.points.map((p: any, i: number) => <tr key={p.point}><td>{i + 1}</td><td className="mono">{p.point}</td><td className="num mono">{M(p.x)}</td><td className="num mono">{M(p.y)}</td>
          <td className="num mono">{M(p.mx)}</td><td className="num mono">{M(p.my)}</td><td className="num mono"><b>{M(p.mp)}</b></td>
          {res.standard && <>{p.known ? <td colSpan={3} className="muted">—</td> : <><td className="num mono">{M(p.ea)}</td><td className="num mono">{M(p.eb)}</td><td className="num mono">{fmtDmsSp(p.eaz, 0)}</td></>}</>}</tr>)}</tbody></table></div>
      {res.standard && <p className="muted small">{L.ellHint}</p>}
      <h4>{L.accT}</h4>
      <ul className="pn-acc">
        <li>Mo = <b>{res.mo.toFixed(4)}</b> · {L.dof} {res.dof}</li>
        {res.weakPoint && <li>{L.kWeakP}: ({res.weakPoint.point}) = {M(res.weakPoint.mp)} m · min ({res.bestPoint.point}) = {M(res.bestPoint.mp)} m</li>}
        {res.weakSide && <li>{L.kWeakS}: ({res.weakSide.from} – {res.weakSide.to}) = 1/{Math.round(res.weakSide.relInv).toLocaleString()} · min ({res.bestSide.from} – {res.bestSide.to}) = 1/{Math.round(res.bestSide.relInv).toLocaleString()}</li>}
        {res.weakAz && <li>{L.kWeakA}: ({res.weakAz.from} – {res.weakAz.to}) = {S(res.weakAz.maSec)}″ · min ({res.bestAz.from} – {res.bestAz.to}) = {S(res.bestAz.maSec)}″</li>}
      </ul>
      <h4>{L.relT}</h4>
      <div className="scroll"><table className="grid small"><thead><tr><th>{L.from}</th><th>{L.to}</th><th className="num">{L.len}</th><th className="num">ms (m)</th><th className="num">ms/S</th><th className="num">{L.azim}</th><th className="num">mα (″)</th></tr></thead>
        <tbody>{rel.map((x: any) => <tr key={x.from + '|' + x.to}><td className="mono">{x.from}</td><td className="mono">{x.to}</td><td className="num mono">{M(x.s)}</td><td className="num mono">{M(x.ms)}</td>
          <td className="num mono">1/{Math.round(x.relInv).toLocaleString()}</td><td className="num mono">{fmtDmsSp(x.azDeg, secDec)}</td><td className="num mono">{S(x.maSec)}</td></tr>)}</tbody></table></div>
      {!all && res.relative.length > 40 && <button type="button" className="small" onClick={() => setAll(true)}>{L.showAll(res.relative.length)}</button>}
      {res.angleRes.length > 0 && <><h4>{L.angT}</h4>
        <div className="scroll"><table className="grid small"><thead><tr><th>#</th><th>{L.left}</th><th>{L.mid}</th><th>{L.right}</th><th className="num">{L.obs}</th>{res.standard && <th className="num">{L.dirC}</th>}<th className="num">{L.shc}</th><th className="num">{L.adjA}</th></tr></thead>
          <tbody>{res.angleRes.map((x: any) => <tr key={x.index}><td>{x.index}</td><td className="mono">{x.left}</td><td className="mono">{x.mid}</td><td className="mono">{x.right}</td>
            <td className="num mono">{fmtDmsSp(x.obsDeg, secDec)}</td>{res.standard && <td className="num mono">{S(x.corrSec)}</td>}<td className={vClass(tix.get(`ANGLE:${x.index}`))}>{S(x.vSec)}</td><td className="num mono">{fmtDmsSp(x.adjDeg, secDec)}</td></tr>)}</tbody></table></div></>}
      {res.distRes.length > 0 && <><h4>{L.distT}</h4>
        <div className="scroll"><table className="grid small"><thead><tr><th>#</th><th>{L.from}</th><th>{L.to}</th><th className="num">{res.slope ? L.distS : L.dist}</th>{res.slope && <th className="num">{L.slopeC}</th>}<th className="num">{L.ell}</th><th className="num">{L.utm}</th><th className="num">{L.shcM}</th><th className="num">{L.adjD}</th></tr></thead>
          <tbody>{res.distRes.map((x: any) => <tr key={x.index}><td>{x.index}</td><td className="mono">{x.from}</td><td className="mono">{x.to}</td><td className="num mono">{M(x.obsM)}</td>
            {res.slope && <td className="num mono">{x.corrSlope == null ? '-----' : M(x.corrSlope)}</td>}<td className="num mono">{x.corrEll == null ? '-----' : M(x.corrEll)}</td><td className="num mono">{x.corrProj == null ? '-----' : M(x.corrProj)}</td>
            <td className={vClass(tix.get(`DIST:${x.index}`))}>{M(x.vm)}</td><td className="num mono">{M(x.adjM)}</td></tr>)}</tbody></table></div></>}
      {res.dirRes?.length > 0 && <><h4>{L.dirT}</h4>
        <div className="scroll"><table className="grid small"><thead><tr><th>#</th><th>{L.station}</th><th>{L.target}</th><th>{L.dirSet}</th><th className="num">{L.dirV}</th>{res.standard && <th className="num">{L.dirC}</th>}<th className="num">{L.shc}</th><th className="num">{L.adjR}</th><th className="num">{L.orient}</th></tr></thead>
          <tbody>{res.dirRes.map((x: any, i: number) => <tr key={i}><td>{x.index}</td><td className="mono">{x.station}</td><td className="mono">{x.target}</td><td className="mono">{x.set}</td><td className="num mono">{fmtDmsSp(x.obsDeg, secDec)}</td>
            {res.standard && <td className="num mono">{S(x.corrSec)}</td>}<td className={vClass(tix.get(`DIR:${i + 1}`))}>{S(x.vSec)}</td><td className="num mono">{fmtDmsSp(x.adjDeg, secDec)}</td><td className="num mono">{fmtDmsSp(x.orientDeg, secDec)}</td></tr>)}</tbody></table></div></>}
      {res.azimuthRes.length > 0 && <><h4>{L.azT}</h4>
        <div className="scroll"><table className="grid small"><thead><tr><th>#</th><th>{L.from}</th><th>{L.to}</th><th className="num">{L.az}</th>{res.standard && res.azimuthGeodetic && <><th className="num">{L.conv}</th><th className="num">{L.dirC}</th></>}<th className="num">{L.shc}</th><th className="num">{L.adjZ}</th></tr></thead>
          <tbody>{res.azimuthRes.map((x: any) => <tr key={x.index}><td>{x.index}</td><td className="mono">{x.from}</td><td className="mono">{x.to}</td><td className="num mono">{fmtDmsSp(x.obsDeg, secDec)}</td>
            {res.standard && res.azimuthGeodetic && <><td className="num mono">{S(x.convSec)}</td><td className="num mono">{S(x.corrSec)}</td></>}
            <td className={vClass(tix.get(`AZIMUTH:${x.index}`))}>{S(x.vSec)}</td><td className="num mono">{fmtDmsSp(x.adjDeg, secDec)}</td></tr>)}</tbody></table></div></>}
      {res.closures.length > 0 && <><h4>{L.closT}</h4>
        <div className="scroll"><table className="grid small"><thead><tr><th>#</th><th /><th /><th className="num">W (″)</th><th className="num">{L.lim}</th><th /></tr></thead>
          <tbody>{res.closures.map((c: any, i: number) => <tr key={i} className={c.ok || c.kind === 'FIXED' ? '' : 'tl-bad'}><td>{i + 1}</td><td>{L.kind[c.kind]}</td>
            <td className="mono">{c.kind === 'FIXED' ? c.points.join('_') : c.points.join(' – ')}</td><td className="num mono"><b>{S(c.wSec)}</b></td><td className="num mono">±{S(c.limitSec)}</td>
            <td><span className={'tag ' + (c.ok ? 'ok' : c.kind === 'FIXED' ? 'warn' : 'err')}>{c.kind === 'FIXED' ? (c.ok ? L.fixedOk : L.fixedBad) : c.ok ? L.ok : L.over}</span></td></tr>)}</tbody></table></div></>}
      <NetTests lang={lang} global={res.global} tests={res.tests} dof={res.dof} />
      {res.warnings.length > 0 && <div className="tl-notes"><h4>{L.warnT}</h4><ul>{res.warnings.map((w: string) => <li key={w}>{w}</li>)}</ul></div>}
      <p className="tl-expert">▲ {tx.expert}</p>
    </div>}
  </div>
  /* eslint-enable @typescript-eslint/no-explicit-any */
}
