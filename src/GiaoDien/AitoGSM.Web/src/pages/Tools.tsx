import { lazy, Suspense, useCallback, useContext, useEffect, useMemo, useRef, useState, type ComponentProps, type ComponentType } from 'react'
import type { ASeries } from '../AnalysisChart'
import { LangContext } from '../i18n'
import { PageTitle } from '../khungui'
import { CopyResult, SheetGrid } from './SheetGrid'
import { ToolCard } from '../ModuleArt'
import { Icon } from '../icons'
import { CONG_THUC, KIEM_TRA_TONG, MO_TA, NGAY_KIEM, NGUON_TEP, NGUON_TONG, TEP_KIEM, chiaNhom, dongGioiHan, khopThe, tongCa } from './toolsdanhmuc'
import { SO_DO_TOI_DA, boTriSoDo, docDiemGoc, docSaiSoTruoc, giaThietS0, tTrenF, donViMo, ketLuanTuyen, ketQuaTsv, soTheo, triDoLienQuan, vTheoDong, type SoHieuChinh } from './luoidocao'
import { mauLuoiDoCao, taoXlsx } from './xlsxghi'
import { FcTool, FC_IDS, FC_TEXT, type FcId } from './FcTool'
import { DsTool, DS_IDS, DS_TEXT, type DsId } from './DsTools'
import { Modal, NavButton } from '../ui'
import type { LdEdgeIn, LdPointIn } from './LevelDiagram'
// 04/12/2026 tối ưu tải trang: công cụ nặng là gói riêng, chỉ tải khi mở thẻ đó
// eslint-disable-next-line @typescript-eslint/no-explicit-any
function lazyNamed<C extends ComponentType<any>>(load: () => Promise<C>) {
  const L = lazy(() => load().then(c => ({ default: c })))
  return (p: ComponentProps<C>) => <Suspense fallback={<div className="muted">…</div>}><L {...p} /></Suspense>
}
const PlanNetTool = lazyNamed(() => import('./PlanNetTool').then(m => m.PlanNetTool))
const Tank653Tool = lazyNamed(() => import('./Tank653Tool').then(m => m.Tank653Tool))
const GeoConvertTool = lazyNamed(() => import('./GeoConvertTool').then(m => m.GeoConvertTool))
const LevelDiagram = lazyNamed(() => import('./LevelDiagram').then(m => m.LevelDiagram))
import { NetCheck, issueCells, type NetRef, type NetScreen } from './NetCheck'

import { fold, mapCells, readTextFile, readXlsx, smartPaste, toNum, type ColSpec, type SheetData } from './sheet'
import { detect, isoDay, parseWith, resolveOrder, type DateMode, type DateOrder } from '../ngay'
import { DatePick } from './DatePick'
import { NetTests, testIndex, vClass } from './NetTests'
import { trangThaiTongHop, trongSoTongHop } from './luntonghop'
import { coSo } from '../coso'
import { theoDoi } from '../doluong'

const AnalysisChart = lazy(() => import('../AnalysisChart').then(m => ({ default: m.AnalysisChart })))

/**
 * Menu Tools – công cụ tính toán quan trắc MIỄN PHÍ (chủ dự án 27/11/2026). Dùng được không cần đăng nhập (#/tools) và trong ứng dụng (menu 04).
 * Người dùng dán số liệu (Excel) → máy chủ giải → kết quả + báo cáo PDF/Word/Excel. Máy chủ KHÔNG lưu số liệu.
 * 3 bậc: khách vãng lai · để lại email (mã lưu trong trình duyệt) · khách hàng AitoGSM (đăng nhập).
 * Tệp có từ điển vi/en riêng (khai trong scripts/kiem-chuyen-ngu.mjs như MapPage).
 */
export type ToolId = 'hst' | 'level-fixed' | 'level-free' | 'plan-fixed' | 'plan-free' | 'horizontal' | 'hstability' | 'settlement' | 'tank-653' | 'geoconvert' | FcId | DsId
/** 28/11/2026: lưới mặt bằng kiểu HHMaps (plan-fixed, plan-free) thay 2 thẻ 2D cũ; liên kết cũ #/tools/horizontal, hstability chuyển sang thẻ mới. */
/** 28/11/2026: 5 module phân tích – dự báo đưa ra ngoài Tools (thẻ ngay trang đầu, tự đủ). */
/** 30/11/2026 (chủ dự án Q5): HST – chuyển vị đập chuyển sang menu Dam Safe (lõi HST-2 dùng chung), bỏ khỏi Tools. */
// 30/11/2026: nhóm "Đập – hồ chứa" dùng lõi Dam Safe (nhập tay) – mỗi lõi một thẻ, HST đưa lại với lõi HST-2
// 03/12/2026: nhóm "Hố đào – tầng hầm" (6 thẻ ex-*) – bài toán của tài liệu tl1 (luận án TS Trần Ngọc Đông 2014) chưa có trong AitoGSM
const IDS: ToolId[] = [...DS_IDS, 'level-fixed', 'level-free', 'plan-fixed', 'plan-free', 'settlement', 'tank-653', 'geoconvert', ...FC_IDS.filter(x => x !== 'fc-dam')]
/** 28/11/2026 (chủ dự án: "mục nào trùng thì gộp"): HST ↔ dự báo chuyển vị đập, dự báo lún cố kết ↔ dự báo lún nền đắp = MỘT thẻ, hai thẻ con. */
// 03/12/2026 (chủ dự án: "Thấm và áp lực đẩy nổi" trùng "Áp lực nước lỗ rỗng", ưu tiên giữ Dam Safe): fc-seepage thành thẻ con của ds-seepage
const MERGED: Partial<Record<ToolId, ToolId>> = { 'fc-dam': 'hst', 'fc-embankment': 'settlement', 'fc-seepage': 'ds-seepage' }
const PAIR: Partial<Record<ToolId, [ToolId, ToolId]>> = { hst: ['hst', 'fc-dam'], 'fc-dam': ['hst', 'fc-dam'], settlement: ['settlement', 'fc-embankment'], 'fc-embankment': ['settlement', 'fc-embankment'],
  'ds-seepage': ['ds-seepage', 'fc-seepage'], 'fc-seepage': ['ds-seepage', 'fc-seepage'], 'level-fixed': ['level-fixed', 'level-free'], 'level-free': ['level-fixed', 'level-free'] }
const CARDS = IDS.filter(x => !MERGED[x])
const isFc = (id: ToolId): id is FcId => (FC_IDS as string[]).includes(id)
const isDs = (id: ToolId): id is DsId => (DS_IDS as readonly string[]).includes(id)
// GD-v3 6.2: hai thẻ độ cao = MỘT trang hai thẻ con (Phụ thuộc / Tự do – đánh giá ổn định); #/tools/level-fixed, level-free giữ nguyên, #/tools/level chuyển tiếp
const LEGACY: Record<string, ToolId> = { horizontal: 'plan-fixed', hstability: 'plan-free', level: 'level-fixed', leveling: 'level-fixed' }
/** Ngôn ngữ gửi máy chủ (thông báo lỗi, nhận xét, báo cáo theo VI/EN – 28/11/2026); cập nhật mỗi lần ToolsPage vẽ. */
let LANG: 'vi' | 'en' = 'vi'
const KEY = 'aito.tools.key'

const L = {
  vi: {
    title: 'Công cụ tính toán quan trắc', free: 'Miễn phí', intro: 'Dán số liệu từ Excel → hệ thống giải → xuất báo cáo Word/PDF. Số liệu của bạn không lưu trên máy chủ.', search: 'Tìm công cụ', checked: 'Đã kiểm số học', noTool: 'Không có công cụ khớp.',
    tier: { VANG_LAI: 'Khách vãng lai', EMAIL: 'Đã mở khóa bằng email', KHACH_HANG: 'Khách hàng AitoGSM' } as Record<string, string>,
    limits: (r: number, h: number, s?: number) => `${r > 0 ? `tối đa ${r.toLocaleString()} dòng` : 'không giới hạn số dòng'} · ${h} lượt/giờ${s ? ` · tối đa ${Math.round(s / 60)} phút/lần tính` : ''}`,
    unlock: 'Mở khóa miễn phí', unlockHint: 'Để lại email để có thêm lượt tính mỗi giờ và bỏ dòng giới thiệu trên báo cáo.',
    open: 'Mở công cụ →', back: '← Tất cả công cụ',
    sub: { hst: 'Phân tích HST – kiểm định, bất thường', 'fc-dam': 'Dự báo theo kịch bản – nhiều mô hình', settlement: 'Asaoka · Hyperbol · Terzaghi', 'fc-embankment': 'Dự báo nâng cao – nhiều mô hình',
      'ds-seepage': 'Phân tích thấm – lõi Dam Safe', 'fc-seepage': 'Dự báo áp lực nước lỗ rỗng – nhiều mô hình', 'level-fixed': 'Phụ thuộc', 'level-free': 'Tự do – đánh giá ổn định' } as Record<string, string>,
    names: { hst: 'Chuyển vị đập (HST)', 'level-fixed': 'Bình sai lưới độ cao', 'level-free': 'Bình sai tự do lưới độ cao', 'plan-fixed': 'Bình sai lưới mặt bằng',
      'plan-free': 'Bình sai tự do lưới mặt bằng', horizontal: 'Bình sai lưới mặt bằng (2D)',
      hstability: 'Kiểm định ổn định mốc mặt bằng', settlement: 'Dự báo lún cố kết', 'tank-653': 'Bồn chứa API 653', geoconvert: 'Chuyển đổi tọa độ · DWG–KMZ' } as Record<ToolId, string>,
    fields: { hst: 'Đập – hồ chứa', 'level-fixed': 'Trắc địa – lún', 'level-free': 'Trắc địa – lún', 'plan-fixed': 'Trắc địa – chuyển dịch', 'plan-free': 'Trắc địa – chuyển dịch', horizontal: 'Trắc địa – chuyển dịch', hstability: 'Trắc địa – chuyển dịch',
      settlement: 'Địa kỹ thuật – nền đất yếu', 'tank-653': 'Bồn chứa – dầu khí', geoconvert: 'Trắc địa – hệ tọa độ' } as Record<ToolId, string>,
    sums: {
      hst: 'Phân tích HST: tách ảnh hưởng mực nước, mùa, thời gian, kiểm định thống kê, lần đo bất thường. Dự báo: HTT, HST động, ARX, Kalman, học máy, dầm công-xôn theo kịch bản mực nước.',
      'level-fixed': 'Bình sai chặt chẽ theo điểm gốc, trọng số theo số trạm hoặc chiều dài; độ cao, sai số trung phương, kiểm tra sai số khép tuyến; sơ đồ lưới, kiểm tra lưới hở trước bình sai, báo cáo Word/PDF.',
      'level-free': 'Lưới tự do định vị theo các mốc chuẩn ổn định; đánh giá ổn định mốc (ổn định / lún / trồi) theo TCVN 9360:2024, độ cao, sai số, sai số khép.',
      'plan-fixed': 'Góc, cạnh, phương vị theo điểm gốc; đơn vị góc tự nhận (đpg, D.MMSS, độ phút giây, gon); cải chính cạnh UTM/Gauss; tọa độ, Mx/My/Mp, tương hỗ vị trí điểm, sai số khép.',
      'plan-free': 'Lưới tự do định vị theo các mốc chuẩn, tự loại dần mốc không ổn định; đánh giá Dx/Dy/Ds theo TCVN 9399:2012, tọa độ, sai số, sai số khép góc cố định và tam giác.',
      horizontal: 'Hướng, góc, cạnh; lưới có gốc hoặc tự do, bình phương nhỏ nhất lặp; elip sai số, kiểm định χ², phát hiện sai số thô; tự tính tọa độ gần đúng.',
      hstability: 'Hai chu kỳ đo lưới mặt bằng: phép thử đồng dạng khử tịnh tiến và xoay, tìm mốc gốc dịch chuyển, véc-tơ chuyển dịch ngang từng điểm.',
      settlement: 'Hyperbol · Asaoka (cặp đo thật, neo lần đo cuối) · Terzaghi: độ lún cuối cùng, Cv, thời điểm đạt 90 %. Dự báo nâng cao: Gompertz, ARX, Kalman, học máy, cố kết theo lịch đắp tải.',
      'tank-653': 'Hai thẻ: dự đoán lún đáy bồn bằng đường cosin tối ưu từ số liệu lún quanh bồn (Si/Smax); độ nghiêng bồn bể / tháp và độ lồi lõm vỏ từ tọa độ các vòng – vòng tròn tối ưu (Kåsa, Pratt, Taubin, Hyper, bình phương nhỏ nhất hình học, bền vững).',
      geoconvert: 'DWG → DWG giữa hai hệ tọa độ, DWG ↔ KML/KMZ, DWG → bảng điểm, Excel/CSV → KML/DWG. VN-2000 ↔ WGS 84, UTM, múi 3°/6°, kinh tuyến trục tùy chỉnh; dời – xoay theo cặp điểm có điểm kiểm tra độc lập; giữ lớp, khối, chữ, góc xoay; xác minh đọc lại và đối chứng PROJ.',
    } as Record<ToolId, string>,
    step1: '1. Nhập số liệu', step2: '2. Tham số', step3: '3. Kết quả', sample: 'Dùng số liệu mẫu', clear: 'Xóa', solve: 'Tính toán', solving: 'Đang tính…',
    pasteHint: 'Dán trực tiếp từ Excel (mỗi dòng một bản ghi, các cột cách nhau bằng tab, chấm phẩy hoặc khoảng trắng). Dòng tiêu đề được bỏ qua.',
    cols: {
      hst: 'Ngày | Mực nước hồ H (m) | Giá trị quan trắc', leveling: 'Từ điểm | Đến điểm | Chênh cao (m) | Chiều dài tuyến (km)', settlement: 'Ngày | Độ lún (mm, lún xuống là dương)',
    } as Record<string, string>,
    name: 'Tên đối tượng (in trên báo cáo)', unit: 'Đơn vị giá trị quan trắc', hdeg: 'Bậc đa thức mực nước', harm: 'Số cặp điều hòa mùa', tlin: 'Thời gian tuyến tính θ', tlog: 'Thời gian logarit ln θ',
    fixed: 'Điểm gốc cố định (mỗi dòng: tên  độ cao m) – để trống = lưới tự do', sigma: 'Sai số trung phương / 1 km (mm/√km)', approx: 'Độ cao gần đúng (lưới tự do, m)',
    e1: 'Chu kỳ 1', e2: 'Chu kỳ 2', refs: 'Mốc gốc cần kiểm tra (cách nhau dấu phẩy; trống = mọi điểm chung)',
    start: 'Ngày bắt đầu cố kết (kết thúc gia tải; trống = lần đo đầu)', hdr: 'Chiều dài đường thấm H (m) – cần cho Cv và Terzaghi', step: 'Bước Δt Asaoka (ngày, 0 = tự chọn)',
    rows: (n: number) => `${n} dòng hợp lệ`, export: 'Xuất báo cáo', locked: 'Cần mở khóa (miễn phí)',
    r2: 'R²', sigmaRes: 'σ phần dư', dw: 'Durbin–Watson', trend: 'Xu thế thời gian / năm', anomalies: 'Lần đo bất thường', share: 'Tỷ trọng biến thiên',
    hydro: 'Thủy tĩnh', season: 'Mùa', time: 'Thời gian', measured: 'Đo', model: 'Mô hình HST', residual: 'Phần dư', value: 'Giá trị', component: 'Thành phần',
    coef: 'Hệ số hồi quy', term: 'Hệ số', group: 'Thành phần', val: 'Giá trị', se: 'Sai số', sig: 'Có ý nghĩa', yes: 'Có', no: 'Không', notes: 'Nhận xét',
    date: 'Ngày', fit: 'Mô hình', flag: 'Đánh giá', s0: 's0 hậu nghiệm', chi2: 'Kiểm định χ²', pass: 'ĐẠT', fail: 'KHÔNG ĐẠT', maxw: '|w| lớn nhất',
    heights: 'Độ cao sau bình sai', point: 'Điểm', height: 'Độ cao (m)', sd: 'σ (mm)', obs: 'Trị đo & phép thử sai số thô', from: 'Từ', to: 'Đến', dh: 'Chênh cao (m)', len: 'L (km)',
    v: 'v (mm)', r: 'r', w: 'w', suspect: 'Nghi sai số thô', spill: 'Vượt tới hạn – có thể do ảnh hưởng lan', fixedPt: 'Gốc', dof: 'Bậc tự do',
    datum: 'Mốc ổn định', unstable: 'Mốc gốc bị loại', steps: 'Các bước kiểm định', disp: 'Chuyển dịch (mm)', test: 'T', crit: 'F tới hạn', status: 'Kết luận', none: 'Không',
    method: 'Phương pháp', ult: 'Độ lún cuối (mm)', degree: 'Cố kết / tỷ lệ', cv: 'Cv (m²/năm)', t90: 'Đạt 90 % (theo mô hình)', reached: 'Đã đạt', asaFrom: 'Đầu cửa sổ Asaoka (giai đoạn giữ tải; trống = giữa chuỗi số liệu)', hypFrom: 'Hyperbol: đầu đoạn thẳng (trống = tự dò U 60–90 %)', hypTo: 'Hyperbol: cuối đoạn thẳng (trống = tự dò)', resample: 'Asaoka: cho phép nội suy nút thiếu (có cờ – không phải số đo gốc)', asaTitle: 'Đồ thị 3 – Asaoka: S(k) theo S(k−1)', line45: 'Đường 45°', reg: 'Hồi quy', pairsL: 'Cặp đo', interp: 'nút nội suy', rmse: 'RMSE (mm)', settle: 'Độ lún', mean: 'Độ lún cuối trung bình', spread: 'Chênh lệch giữa phương pháp',
    over100: '> 100 năm', expert: 'Kết quả là tính toán từ số liệu bạn nhập – cần kỹ sư chuyên ngành đánh giá trước khi dùng cho quyết định kỹ thuật.',
    email: 'Email', fullName: 'Họ tên', org: 'Đơn vị / công ty', phone: 'Điện thoại', consent: 'Tôi đồng ý để Aitogy Co.,Ltd liên hệ qua thông tin này. Số liệu tính toán không được lưu.',
    send: 'Mở khóa', cancel: 'Đóng', unlocked: 'Đã ghi nhận email – bạn có thêm lượt tính mỗi giờ và báo cáo không còn dòng giới thiệu.', forget: 'Đăng xuất email',
    login: 'Đăng nhập', tryPlatform: 'Dùng nền tảng quan trắc AitoGSM', hero: 'Công cụ tính toán quan trắc miễn phí', heroSub: 'Các bài toán chuyên sâu cho đập, nền đất yếu và lưới trắc địa – giải ngay trên trình duyệt, xuất báo cáo PDF / Word / Excel chuẩn.',
    noStore: 'Không lưu số liệu', instant: 'Kết quả tức thì', standard: 'Báo cáo chuẩn', dev: 'Phát triển bởi',
    parseErr: (l: number, m: string) => `Dòng ${l}: ${m}`, badNum: 'số không hợp lệ', badDate: 'ngày không hợp lệ', fewCols: 'thiếu cột',
    hzPts: 'Điểm và tọa độ', hzPtsCols: 'Tên | E/Y (m) | N/X (m) | Gốc (1 = điểm gốc). Điểm cần xác định có thể bỏ trống tọa độ – hệ thống tự tính.',
    hzObsDir: 'Trạm | Điểm ngắm | Hướng | Cạnh ngang (m) – để trống hướng hoặc cạnh nếu không đo', hzObsAng: 'Trạm | Ngắm sau | Ngắm trước | Góc | Cạnh tới ngắm trước (m, có thể trống)',
    hzMode: 'Kiểu sổ đo', modeDir: 'Hướng (mỗi trạm một ẩn định hướng)', modeAng: 'Góc bằng (ngắm sau → ngắm trước)', angUnit: 'Đơn vị góc',
    uDms: 'Độ-phút-giây (DDD.MMSS hoặc 123°45′12″)', uDeg: 'Độ thập phân', uGon: 'Grad (gon)',
    sigDir: 'σ hướng (″) – góc = √2·σ', sigA: 'σ cạnh a (mm)', sigB: 'σ cạnh b (ppm)', badAng: 'góc không hợp lệ', nothing: 'không có hướng/cạnh',
    coords: 'Tọa độ sau bình sai và elip sai số', ellA: 'A (mm)', ellB: 'B (mm)', ellAz: 'φA (°)', mp: 'mP (mm)', newPt: 'Mới', approxPt: 'tọa độ gần đúng tự tính',
    kind: 'Loại', station: 'Trạm', backsight: 'Ngắm sau', obsV: 'Trị đo', vU: 'v (″ / mm)', kDir: 'Hướng', kAng: 'Góc', kDist: 'Cạnh', iters: 'Số lần lặp',
    plot: 'Sơ đồ lưới', ellScale: (k: string) => `Elip sai số phóng đại ×${k}`, vecScale: (k: string) => `Véc-tơ chuyển dịch phóng đại ×${k}`, de: 'ΔE (mm)', dn: 'ΔN (mm)', az: 'Phương vị (°)',
  },
  en: {
    title: 'Monitoring calculation tools', free: 'Free', intro: 'Paste data from Excel → the platform solves it → export a Word/PDF report. Your data is not stored on the server.', search: 'Search tools', checked: 'Arithmetic checked', noTool: 'No matching tool.',
    tier: { VANG_LAI: 'Guest', EMAIL: 'Unlocked with email', KHACH_HANG: 'AitoGSM customer' } as Record<string, string>,
    limits: (r: number, h: number, s?: number) => `${r > 0 ? `up to ${r.toLocaleString()} rows` : 'no row limit'} · ${h} runs/hour${s ? ` · up to ${Math.round(s / 60)} min per run` : ''}`,
    unlock: 'Unlock for free', unlockHint: 'Leave your email for more runs per hour and to remove the promo line from reports.',
    open: 'Open tool →', back: '← All tools',
    sub: { hst: 'HST analysis – tests, outliers', 'fc-dam': 'Scenario forecast – multiple models', settlement: 'Asaoka · hyperbolic · Terzaghi', 'fc-embankment': 'Advanced forecast – multiple models',
      'ds-seepage': 'Seepage analysis – Dam Safe core', 'fc-seepage': 'Pore pressure forecast – multiple models', 'level-fixed': 'Dependent', 'level-free': 'Free – stability assessment' } as Record<string, string>,
    names: { hst: 'Hydrostatic Seasonal Time (HST)', 'level-fixed': 'Leveling Network Adjustment', 'level-free': 'Free Leveling Network Adjustment', 'plan-fixed': 'Geodetic Network Adjustment',
      'plan-free': 'Free Geodetic Network Adjustment', horizontal: 'Horizontal network adjustment (2D)',
      hstability: '2D benchmark stability test', settlement: 'Consolidation Settlement Forecast', 'tank-653': 'API 653 Tank', geoconvert: 'Coordinate Conversion · DWG–KMZ' } as Record<ToolId, string>,
    fields: { hst: 'Dams – reservoirs', 'level-fixed': 'Surveying – settlement', 'level-free': 'Surveying – settlement', 'plan-fixed': 'Surveying – displacement', 'plan-free': 'Surveying – displacement', horizontal: 'Surveying – displacement', hstability: 'Surveying – displacement',
      settlement: 'Geotechnics – soft ground', 'tank-653': 'Tanks – oil & gas', geoconvert: 'Surveying – coordinate systems' } as Record<ToolId, string>,
    sums: {
      hst: 'HST analysis: water level, seasonal and time effects, statistical tests, outliers. Forecast: HTT, dynamic HST, ARX, Kalman, ML, cantilever under a water level scenario.',
      'level-fixed': 'Rigorous adjustment on fixed points, weights by stations or length; heights, standard errors, closure checks; network diagram, open-network check before adjustment, Word/PDF report.',
      'level-free': 'Free network positioned on the stable benchmarks; benchmark stability (stable / subsidence / uplift) per TCVN 9360:2024, heights, errors, closures.',
      'plan-fixed': 'Angles, distances, azimuths on fixed points; angle unit detected automatically (packed DMS, D.MMSS, D M S, gon); UTM/Gauss reduction; coordinates, Mx/My/Mp, relative positions, closures.',
      'plan-free': 'Free network positioned on the benchmarks, unstable ones removed step by step; Dx/Dy/Ds stability per TCVN 9399:2012, coordinates, errors, fixed-angle and triangle closures.',
      horizontal: 'Directions, angles, distances; fixed or free network, iterative least squares; error ellipses, χ² test, blunder detection; approximate coordinates computed automatically.',
      hstability: 'Two epochs of a horizontal network: congruence test removing translation and rotation, locating moved references, horizontal displacement vector of each point.',
      settlement: 'Hyperbolic · Asaoka (real reading pairs, anchored at the last reading) · Terzaghi: final settlement, Cv, time to 90 %. Advanced forecast: Gompertz, ARX, Kalman, ML, consolidation with load history.',
      'tank-653': 'Two tabs: tank bottom settlement by the optimum cosine curve from settlement around the shell (Si vs Smax); tank / tower tilt and shell bulges from ring coordinates – best-fit circles (Kåsa, Pratt, Taubin, Hyper, geometric and robust least squares).',
      geoconvert: 'DWG → DWG between two CRSs, DWG ↔ KML/KMZ, DWG → point table, Excel/CSV → KML/DWG. VN-2000 ↔ WGS 84, UTM, 3°/6° zones, custom central meridian; move–rotate from point pairs with independent check points; layers, blocks, text and rotations preserved; verified by re-reading and a PROJ cross-check.',
    } as Record<ToolId, string>,
    step1: '1. Input data', step2: '2. Parameters', step3: '3. Results', sample: 'Use sample data', clear: 'Clear', solve: 'Calculate', solving: 'Calculating…',
    pasteHint: 'Paste straight from Excel (one record per line, columns separated by tab, semicolon or spaces). A header line is skipped.',
    cols: {
      hst: 'Date | Reservoir Water Level H (m) | Measured value', leveling: 'From | To | Height difference (m) | Line length (km)', settlement: 'Date | Settlement (mm, downward positive)',
    } as Record<string, string>,
    name: 'Object name (printed on the report)', unit: 'Unit of the measured value', hdeg: 'Water level polynomial degree', harm: 'Seasonal harmonic pairs', tlin: 'Linear time θ', tlog: 'Log time ln θ',
    fixed: 'Fixed benchmarks (one per line: name  height m) – empty = free network', sigma: 'Std. dev. per km (mm/√km)', approx: 'Approximate height (free network, m)',
    e1: 'Epoch 1', e2: 'Epoch 2', refs: 'Reference benchmarks to test (comma separated; empty = all common points)',
    start: 'Consolidation start date (end of loading; empty = first reading)', hdr: 'Drainage path length H (m) – needed for Cv and Terzaghi', step: 'Asaoka time step Δt (days, 0 = auto)',
    rows: (n: number) => `${n} valid rows`, export: 'Export report', locked: 'Unlock required (free)',
    r2: 'R²', sigmaRes: 'Residual σ', dw: 'Durbin–Watson', trend: 'Time trend / year', anomalies: 'Outlying readings', share: 'Variance share',
    hydro: 'Hydrostatic', season: 'Seasonal', time: 'Time', measured: 'Measured', model: 'HST model', residual: 'Residual', value: 'Value', component: 'Component',
    coef: 'Regression coefficients', term: 'Term', group: 'Component', val: 'Value', se: 'Std. error', sig: 'Significant', yes: 'Yes', no: 'No', notes: 'Notes',
    date: 'Date', fit: 'Model', flag: 'Assessment', s0: 'A-posteriori s0', chi2: 'χ² test', pass: 'PASSED', fail: 'FAILED', maxw: 'Max |w|',
    heights: 'Adjusted heights', point: 'Point', height: 'Height (m)', sd: 'σ (mm)', obs: 'Observations & blunder test', from: 'From', to: 'To', dh: 'Δh (m)', len: 'L (km)',
    v: 'v (mm)', r: 'r', w: 'w', suspect: 'Suspected blunder', spill: 'Over critical – may be spill-over', fixedPt: 'Fixed', dof: 'Degrees of freedom',
    datum: 'Stable benchmarks', unstable: 'Excluded benchmarks', steps: 'Test steps', disp: 'Displacement (mm)', test: 'T', crit: 'Critical F', status: 'Conclusion', none: 'None',
    method: 'Method', ult: 'Final settlement (mm)', degree: 'Consolidation / ratio', cv: 'Cv (m²/year)', t90: '90 % reached (model)', reached: 'Reached', asaFrom: 'Asaoka window start (load-holding stage; empty = middle of the record)', hypFrom: 'Hyperbolic: straight segment start (empty = auto U 60–90 %)', hypTo: 'Hyperbolic: straight segment end (empty = auto)', resample: 'Asaoka: allow interpolation at missing nodes (flagged – not original readings)', asaTitle: 'Chart 3 – Asaoka: S(k) versus S(k−1)', line45: '45° line', reg: 'Regression', pairsL: 'Pairs', interp: 'interpolated nodes', rmse: 'RMSE (mm)', settle: 'Settlement', mean: 'Mean final settlement', spread: 'Spread between methods',
    over100: '> 100 years', expert: 'Results are computed from the data you entered – have them reviewed by a qualified engineer before technical decisions.',
    email: 'Email', fullName: 'Full name', org: 'Organisation / company', phone: 'Phone', consent: 'I agree that Aitogy Co.,Ltd may contact me with these details. Calculation data is not stored.',
    send: 'Unlock', cancel: 'Close', unlocked: 'Email saved – you get more runs per hour and reports without the promo line.', forget: 'Forget email',
    login: 'Sign in', tryPlatform: 'Use the AitoGSM monitoring platform', hero: 'Free monitoring calculation tools', heroSub: 'In-depth problems for dams, soft ground and survey networks – solved in your browser, with standard PDF / Word / Excel reports.',
    noStore: 'No data stored', instant: 'Instant results', standard: 'Standard reports', dev: 'Developed by',
    parseErr: (l: number, m: string) => `Line ${l}: ${m}`, badNum: 'invalid number', badDate: 'invalid date', fewCols: 'missing columns',
    hzPts: 'Points and coordinates', hzPtsCols: 'Name | E/Y (m) | N/X (m) | Fixed (1 = fixed point). Coordinates of unknown points may be left empty – they are computed automatically.',
    hzObsDir: 'Station | Target | Direction | Horizontal distance (m) – leave direction or distance empty if not measured', hzObsAng: 'Station | Backsight | Foresight | Angle | Distance to foresight (m, optional)',
    hzMode: 'Field book type', modeDir: 'Directions (one orientation unknown per station)', modeAng: 'Horizontal angles (backsight → foresight)', angUnit: 'Angle unit',
    uDms: 'Degrees-minutes-seconds (DDD.MMSS or 123°45′12″)', uDeg: 'Decimal degrees', uGon: 'Gon',
    sigDir: 'σ direction (″) – angle = √2·σ', sigA: 'σ distance a (mm)', sigB: 'σ distance b (ppm)', badAng: 'invalid angle', nothing: 'no direction/distance',
    coords: 'Adjusted coordinates and error ellipses', ellA: 'A (mm)', ellB: 'B (mm)', ellAz: 'φA (°)', mp: 'mP (mm)', newPt: 'New', approxPt: 'approximate coordinates computed',
    kind: 'Kind', station: 'Station', backsight: 'Backsight', obsV: 'Observed', vU: 'v (″ / mm)', kDir: 'Direction', kAng: 'Angle', kDist: 'Distance', iters: 'Iterations',
    plot: 'Network diagram', ellScale: (k: string) => `Error ellipses magnified ×${k}`, vecScale: (k: string) => `Displacement vectors magnified ×${k}`, de: 'ΔE (mm)', dn: 'ΔN (mm)', az: 'Azimuth (°)',
  },
}
type Dict = typeof L.vi
const useL = (): Dict => L[useContext(LangContext) === 'en' ? 'en' : 'vi']

interface Limits { tier: string; label: string; hstRows: number; levelObs: number; settleRows: number; perHour: number; office: boolean; promo: boolean; hzObs: number; maxSeconds?: number }
interface Catalog { tier: Limits; email: string | null }

const getKey = () => { try { return localStorage.getItem(KEY) } catch { return null } }
const setKey = (k: string | null) => { try { if (k) localStorage.setItem(KEY, k); else localStorage.removeItem(KEY) } catch { /* bỏ qua */ } }
function headers(json = true): Record<string, string> {
  const h: Record<string, string> = { 'X-Aito-Csrf': '1', 'Accept-Language': LANG }
  if (json) h['Content-Type'] = 'application/json'
  const k = getKey(); if (k) h['X-Tools-Key'] = k
  return h
}
async function problem(res: Response): Promise<Error> {
  // 409 NET_NEEDS_CONFIRM: kèm kết quả kiểm tra trước bình sai (vị trí cần sửa) – 03/12/2026
  try { const j = await res.json() as { detail?: string; title?: string; screen?: NetScreen }; const e = new Error(j.detail ?? j.title ?? `HTTP ${res.status}`) as Error & { screen?: NetScreen }; e.screen = j.screen; return e } catch { return new Error(`HTTP ${res.status}`) }
}
async function post<T>(path: string, body: unknown): Promise<T> {
  const res = await fetch('/api/v1/tools' + path, { method: 'POST', credentials: 'same-origin', headers: headers(), body: JSON.stringify(body) })
  if (!res.ok) throw await problem(res)
  return await res.json() as T
}
async function download(tool: ToolId, fmt: string, body: unknown) {
  const res = await fetch(`/api/v1/tools/${tool}/report?format=${fmt}&lang=${LANG}`, { method: 'POST', credentials: 'same-origin', headers: headers(), body: JSON.stringify(body) })
  if (!res.ok) throw await problem(res)
  const blob = await res.blob()
  const name = /filename\*?=(?:UTF-8'')?"?([^";]+)/i.exec(res.headers.get('Content-Disposition') ?? '')?.[1] ?? `AitoGSM-Tools-${tool}.${fmt}`
  const url = URL.createObjectURL(blob); const a = document.createElement('a'); a.href = url; a.download = decodeURIComponent(name); a.click(); setTimeout(() => URL.revokeObjectURL(url), 1000)
}

// ---------------------------------------------------------------- đọc số liệu dán từ Excel
function num(s: string): number {
  let t = s.trim().replace(/\s/g, '')
  if (t.includes(',') && t.includes('.')) t = t.lastIndexOf(',') > t.lastIndexOf('.') ? t.replace(/\./g, '').replace(',', '.') : t.replace(/,/g, '')
  else if (t.includes(',')) t = t.replace(',', '.')
  return t === '' ? NaN : Number(t)
}
/** Ngày theo thứ tự đã chọn / tự nhận (ngay.ts) → yyyy-mm-dd; ô lẻ (ngày bắt đầu…) không đọc được theo thứ tự cột thì tự nhận riêng. */
function isoDate(s: string, order: DateOrder = 'dmy'): string | null {
  const p = parseWith(s, order) ?? parseWith(s, detect([s]).order)
  return p ? isoDay(p) : null
}
// ---------------------------------------------------------------- số liệu mẫu (tổng hợp, có quy luật biết trước)
function rng(seed: number) { let s = seed >>> 0; return () => { s = (1664525 * s + 1013904223) >>> 0; return (s + 0.5) / 4294967296 } }
function gauss(r: () => number, sd: number) { return sd * Math.sqrt(-2 * Math.log(r())) * Math.cos(2 * Math.PI * r()) }
const fmtD = (d: Date) => `${String(d.getUTCDate()).padStart(2, '0')}/${String(d.getUTCMonth() + 1).padStart(2, '0')}/${d.getUTCFullYear()}`
function sampleHst(): string {
  const r = rng(7); const t0 = Date.UTC(2021, 0, 1); const lines = ['Ngày\tH (m)\tChuyển vị (mm)']
  for (let d = 0; d < 4 * 365; d += 7) {
    const dt = new Date(t0 + d * 86400000); const h = 300 + 12 * Math.sin(2 * Math.PI * d / 365.25 - 1) + 3 * Math.sin(d / 40)
    const z = (315 - h) / 30; const doy = (dt.getTime() - Date.UTC(dt.getUTCFullYear(), 0, 0)) / 86400000; const s = 2 * Math.PI * doy / 365.25; const th = (d + 1) / 100
    const y = 5 + 8 * z - 3 * z * z + 1.5 * Math.sin(s) + 0.8 * Math.cos(s) + 0.6 * th + 0.4 * Math.log(th) + gauss(r, 0.08) + (d === 707 ? 1.2 : 0)
    lines.push(`${fmtD(dt)}\t${h.toFixed(2)}\t${y.toFixed(3)}`)
  }
  return lines.join('\n')
}
function sampleSettle(): string {
  const r = rng(5); const t0 = Date.UTC(2025, 0, 1); const lines = ['Ngày\tĐộ lún (mm)']
  const U = (tv: number) => { if (tv < 0.05) return Math.sqrt(4 * tv / Math.PI); let s = 0; for (let m = 0; m < 100; m++) { const M = Math.PI * (2 * m + 1) / 2; s += 2 / (M * M) * Math.exp(-M * M * tv) } return 1 - s }
  for (let i = 0; i <= 60; i++) lines.push(`${fmtD(new Date(t0 + i * 10 * 86400000))}\t${(300 * U(10 / 365.25 * i * 10 / 25) + gauss(r, 0.6)).toFixed(1)}`)
  return lines.join('\n')
}

// ---------------------------------------------------------------- hiển thị
const n3 = (v: number | null | undefined, dp = 3) => v == null || !Number.isFinite(v) ? '—' : v.toLocaleString(undefined, { minimumFractionDigits: dp, maximumFractionDigits: dp })
const dmy = (iso: string | null | undefined) => iso ? iso.split('-').reverse().join('/') : '—'
function Chart({ series, yNames }: { series: ASeries[]; yNames?: Record<string, string> }) {
  return <Suspense fallback={<div className="chart" />}><AnalysisChart series={series} tz="Asia/Ho_Chi_Minh" yNames={yNames} /></Suspense>
}
const pts = (list: { date: string; v: number }[]) => list.map(p => ({ t: p.date + 'T00:00:00+07:00', v: p.v, q: 'VALID', flags: [], inc: true }))
function Kpis({ items }: { items: [string, string, string?][] }) {
  return <div className="tl-kpis">{items.map(([k, v, cls]) => <div key={k} className={'tl-kpi ' + (cls ?? '')}><span>{k}</span><b>{v}</b></div>)}</div>
}
function Notes({ notes, t }: { notes: string[]; t: Dict }) {
  return <div className="tl-notes"><h4>{t.notes}</h4><ul>{notes.map(n => <li key={n}>{n}</li>)}</ul><p className="tl-expert">▲ {t.expert}</p></div>
}

/* eslint-disable @typescript-eslint/no-explicit-any -- kết quả máy chủ hiển thị trực tiếp */
function HstView({ r, unit, t }: { r: any; unit: string; t: Dict }) {
  const p = r.points as any[]
  const series = (key: string, label: string, dashed = false): ASeries => ({ label, unit, gaps: [], dashed, points: pts(p.map(x => ({ date: x.date, v: x[key] }))) })
  const bad = p.filter(x => x.flag)
  return <>
    <Kpis items={[[t.r2, n3(r.r2, 4), r.r2 > 0.9 ? 'ok' : 'warn'], [t.sigmaRes, `${n3(r.sigma, 4)} ${unit}`], [t.dw, n3(r.durbinWatson, 2), r.durbinWatson < 1.2 ? 'warn' : ''],
      [t.trend, `${n3(r.timeTrendPerYear)} ${unit}`], [t.anomalies, String(p.filter(x => x.level === 3).length), p.some(x => x.level === 3) ? 'err' : 'ok'],
      [t.share, `${Math.round(r.shareHydro * 100)} / ${Math.round(r.shareSeason * 100)} / ${Math.round(r.shareTime * 100)} %`]]} />
    <h4>{t.measured} · {t.model}</h4>
    <Chart series={[series('y', t.measured), series('fit', t.model, true)]} yNames={{ [unit]: t.value }} />
    <div className="fc-res">
      <section><h4>{t.hydro} · {t.season} · {t.time}</h4>
        <Chart series={[series('hydro', t.hydro), series('season', t.season), series('time', t.time)]} yNames={{ [unit]: t.component }} /></section>
      <section><h4>{t.residual}</h4>
        <Chart series={[series('residual', t.residual)]} yNames={{ [unit]: t.residual }} /></section>
    </div>
    <div className="fc-res">
    <section><h4>{t.coef}</h4>
    <div className="scroll"><table className="grid small"><thead><tr><th>{t.term}</th><th>{t.group}</th><th className="num">{t.val}</th><th className="num">{t.se}</th><th className="num">t</th><th className="num">p</th><th>{t.sig}</th></tr></thead>
      <tbody>{(r.terms as any[]).map(x => <tr key={x.name}><td className="mono">{x.name}</td><td>{x.group}</td><td className="num">{n3(x.value, 4)}</td><td className="num">{n3(x.stdError, 4)}</td>
        <td className="num">{n3(x.t, 2)}</td><td className="num">{x.pValue < 0.001 ? '< 0,001' : n3(x.pValue, 3)}</td><td>{x.significant ? <span className="tag ok">{t.yes}</span> : <span className="tag none">{t.no}</span>}</td></tr>)}</tbody></table></div></section>
    {bad.length > 0 && <section><h4>{t.anomalies}</h4><div className="scroll"><table className="grid small"><thead><tr><th>{t.date}</th><th className="num">H</th><th className="num">{t.measured}</th><th className="num">{t.fit}</th><th className="num">{t.residual}</th><th>{t.flag}</th></tr></thead>
      <tbody>{bad.map(x => <tr key={x.date}><td className="mono">{dmy(x.date)}</td><td className="num">{n3(x.h, 2)}</td><td className="num">{n3(x.y)}</td><td className="num">{n3(x.fit)}</td><td className="num">{n3(x.residual)}</td>
        <td><span className={'tag ' + (x.level === 3 ? 'err' : 'warn')}>{x.flag}</span></td></tr>)}</tbody></table></div></section>}
    </div>
    <Notes notes={r.notes} t={t} />
  </>
}

interface NetPt { name: string; e: number; n: number; fixed?: boolean }
const nice = (k: number) => { const p = Math.pow(10, Math.floor(Math.log10(k))); const m = k / p; return (m >= 5 ? 5 : m >= 2 ? 2 : 1) * p }
/** Sơ đồ lưới (Bắc hướng lên): tuyến đo, điểm gốc ▲, elip sai số (lớn nhất ≈ 8 % kích thước lưới) hoặc véc-tơ chuyển dịch (≈ 16 %) phóng đại. */
function NetPlot({ pts, links, ell, vec, t }: { pts: NetPt[]; links: [string, string][]; ell?: Record<string, { a: number; b: number; az: number }>;
  vec?: Record<string, { de: number; dn: number; code: string }>; t: Dict }) {
  if (pts.length === 0) return null
  const es = pts.map(p => p.e), ns = pts.map(p => p.n)
  const minE = Math.min(...es), maxE = Math.max(...es), minN = Math.min(...ns), maxN = Math.max(...ns)
  const span = Math.max(maxE - minE, maxN - minN, 1); const pad = span * 0.14
  const W = maxE - minE + 2 * pad, H = maxN - minN + 2 * pad
  const X = (e: number) => e - minE + pad, Y = (n: number) => maxN - n + pad
  const by = new Map(pts.map(p => [p.name, p]))
  const sizes = [...Object.values(ell ?? {}).map(x => x.a), ...Object.values(vec ?? {}).map(x => Math.hypot(x.de, x.dn))].filter(x => x > 0)
  const mag = nice(span * (vec ? 0.16 : 0.08) / (Math.max(1e-6, ...sizes) / 1000)); const k = mag / 1000
  const fs = span * 0.032; const rr = span * 0.009
  return <figure className="tl-net">
    <svg viewBox={`0 0 ${W.toFixed(3)} ${H.toFixed(3)}`} role="img" aria-label={t.plot}>
      <defs><marker id="tl-arr" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="4" markerHeight="4" orient="auto-start-reverse"><path d="M0,0L10,5L0,10z" fill="context-stroke" /></marker></defs>
      {links.map(([a, b]) => { const p = by.get(a), q = by.get(b); return p && q ? <line key={a + '|' + b} x1={X(p.e)} y1={Y(p.n)} x2={X(q.e)} y2={Y(q.n)} className="tl-net-link" /> : null })}
      {ell && pts.map(p => { const x = ell[p.name]; return x && x.a > 0 ? <ellipse key={'e' + p.name} cx={X(p.e)} cy={Y(p.n)} rx={x.a * k} ry={Math.max(x.b * k, span * 0.0005)}
        transform={`rotate(${(x.az - 90).toFixed(2)} ${X(p.e)} ${Y(p.n)})`} className="tl-net-ell" /> : null })}
      {vec && pts.map(p => { const v = vec[p.name]; return v && Math.hypot(v.de, v.dn) > 0 ? <line key={'v' + p.name} x1={X(p.e)} y1={Y(p.n)} x2={X(p.e) + v.de * k} y2={Y(p.n) - v.dn * k}
        className={'tl-net-vec ' + tagOf(v.code)} markerEnd="url(#tl-arr)" /> : null })}
      {pts.map(p => p.fixed
        ? <polygon key={'p' + p.name} points={`${X(p.e)},${Y(p.n) - rr * 1.6} ${X(p.e) - rr * 1.4},${Y(p.n) + rr} ${X(p.e) + rr * 1.4},${Y(p.n) + rr}`} className="tl-net-fix" />
        : <circle key={'p' + p.name} cx={X(p.e)} cy={Y(p.n)} r={rr} className="tl-net-pt" />)}
      {pts.map(p => <text key={'t' + p.name} x={X(p.e) + rr * 1.8} y={Y(p.n) - rr * 1.8} fontSize={fs} className="tl-net-lbl">{p.name}</text>)}
      <g transform={`translate(${W - pad * 0.45} ${pad * 0.9})`}><line x1={0} y1={0} x2={0} y2={-pad * 0.6} className="tl-net-north" markerEnd="url(#tl-arr)" />
        <text x={0} y={fs * 1.1} fontSize={fs} textAnchor="middle" className="tl-net-lbl">N</text></g>
    </svg>
    <figcaption className="muted small">{ell ? t.ellScale(mag.toLocaleString()) : t.vecScale(mag.toLocaleString())}</figcaption>
  </figure>
}
const tagOf = (code: string) => code === 'STABLE' ? 'ok' : code === 'MOVED' || code === 'REF_MOVED' ? 'err' : code === 'REF_SMALL' ? 'warn' : 'none'

const SL = {
  vi: {
    kU: 'Tỷ lệ ΔS/ΔS∞ hiện tại (Hyperbol, theo mô hình)', kLast: 'Lần đo cuối', ch1: 'Đồ thị 1 – Độ lún theo thời gian', ch2: 'Đồ thị 2 – Hyperbol: t/ΔS theo t', ch3: 'Đồ thị 3 – Asaoka: S(k) theo S(k−1)',
    ch4: 'Đồ thị 4 – Độ cố kết U theo thời gian', coef: 'Hệ số và hàm số nội suy', ttu: 'Thời điểm đạt các mức cố kết', fc: 'Dự báo theo mốc thời gian', calc: 'Bảng số liệu nhập và bảng tính',
    pairs: 'Bảng cặp Asaoka', milestone: 'Mốc', date: 'Ngày', fn: 'Hàm số', na: 'Không áp dụng', points: 'Điểm đo', line: 'Hồi quy', days: 'ngày', ratio: 'S/S∞',
    note: 'Ghi chú', interp: 'nội suy', res: 'Phần dư', fit: 'S(k) tính', basis: 'Cơ sở: Hyperbol t/ΔS = α + β·t trên đoạn thẳng (U ≈ 60–90 %), ΔS∞ = 0,82/β (Tan & Chew 1996); Asaoka S(k) = β₀ + β₁·S(k−1) ⇔ S(t) = S∞ − A·e^(−λt), β₁ = e^(−λΔt) – khớp hàm mũ trên thời điểm đo thật, khoảng tin cậy hồ sơ; Terzaghi S = S₀ + A·U(Tv), Tv = Cv·t/H². U = (S − S₀)/(S∞ − S₀); Asaoka dùng tỷ lệ S/S∞ theo mô hình.',
    summary: 'Số liệu', readings: 'lần đo', span: 'ngày', maxS: 'S lớn nhất', cvU: 'm²/năm', classic: 'Hồi quy cặp cổ điển (đối chiếu)', seg: 'Đoạn thẳng', segAuto: 'tự dò U 60–90 %', segManual: 'chọn tay', corr: 'hệ số hiệu chỉnh Tan & Chew', raw: 'chưa hiệu chỉnh', eqB1: 'β₁ tương đương', profile: 'hợp lý hồ sơ',
    cbT: 'Giá trị tổng hợp có trọng số (1/σ²)', cbK: 'S∞ tổng hợp (trọng số 1/σ²)', cbCi: 'Khoảng tin cậy 95 %', cbW: 'Trọng số', cbIn: 'Phương pháp tham gia',
    cbChi: 'Kiểm định χ² độ phù hợp giữa các phương pháp', cbDof: 'bậc tự do', cbOk: 'Phù hợp – các phương pháp thống nhất trong phạm vi sai số của chính chúng', cbBad: 'KHÔNG phù hợp',
    cbOne: 'Chỉ một phương pháp áp dụng được – không kiểm định', cbNone: 'Không tính được giá trị tổng hợp có trọng số (không phương pháp nào áp dụng được hoặc thiếu sai số chuẩn của S∞).',
    cbWarn: 'Cảnh báo: các phương pháp cho độ lún cuối cùng mâu thuẫn nhau vượt quá sai số thống kê của chính chúng – không nên dựa vào giá trị tổng hợp; đọc riêng từng phương pháp theo điều kiện áp dụng.',
    cbBasis: 'S∞ = Σw·S∞ᵢ/Σw, w = 1/σᵢ², σ(S∞) = 1/√Σw – chỉ gồm các phương pháp áp dụng được; không phải trung bình cộng. Kết quả từng phương pháp vẫn ở bảng trên.',
  },
  en: {
    kU: 'Current ratio ΔS/ΔS∞ (hyperbolic, model)', kLast: 'Last reading', ch1: 'Chart 1 – Settlement versus time', ch2: 'Chart 2 – Hyperbolic: t/ΔS versus t', ch3: 'Chart 3 – Asaoka: S(k) versus S(k−1)',
    ch4: 'Chart 4 – Degree of consolidation U versus time', coef: 'Coefficients and fitted functions', ttu: 'Time to reach degrees of consolidation', fc: 'Forecast at milestones', calc: 'Input data and calculation table',
    pairs: 'Asaoka pairs', milestone: 'Milestone', date: 'Date', fn: 'Function', na: 'Not applicable', points: 'Readings', line: 'Regression', days: 'days', ratio: 'S/S∞',
    note: 'Note', interp: 'interpolated', res: 'Residual', fit: 'S(k) fitted', basis: 'Basis: hyperbolic t/ΔS = α + β·t on the straight segment (U ≈ 60–90 %), ΔS∞ = 0.82/β (Tan & Chew 1996); Asaoka S(k) = β₀ + β₁·S(k−1) ⇔ S(t) = S∞ − A·e^(−λt), β₁ = e^(−λΔt) – exponential fitted on the real reading times, profile confidence interval; Terzaghi S = S₀ + A·U(Tv), Tv = Cv·t/H². U = (S − S₀)/(S∞ − S₀); Asaoka uses the model ratio S/S∞.',
    summary: 'Data', readings: 'readings', span: 'days', maxS: 'max S', cvU: 'm²/year', classic: 'Classic pair regression (comparison)', seg: 'Straight segment', segAuto: 'auto U 60–90 %', segManual: 'manual', corr: 'Tan & Chew correction factor', raw: 'uncorrected', eqB1: 'Equivalent β₁', profile: 'profile likelihood',
    cbT: 'Weighted combined value (1/σ²)', cbK: 'Combined S∞ (1/σ² weights)', cbCi: '95 % confidence interval', cbW: 'Weight', cbIn: 'Methods included',
    cbChi: 'χ² consistency test between methods', cbDof: 'degrees of freedom', cbOk: 'Consistent – the methods agree within their own errors', cbBad: 'NOT consistent',
    cbOne: 'Only one applicable method – no test', cbNone: 'The weighted combined value cannot be computed (no applicable method or a missing standard error of S∞).',
    cbWarn: 'Warning: the methods give final settlements that disagree by more than their own statistical errors – do not rely on the combined value; read each method under its conditions of use.',
    cbBasis: 'S∞ = Σw·S∞ᵢ/Σw, w = 1/σᵢ², σ(S∞) = 1/√Σw – applicable methods only; not an arithmetic mean. The result of each method remains in the table above.',
  },
}
const pc = (v: number | null | undefined) => v == null ? '—' : `${n3(v * 100, 1)} %`
function SettleView({ r, rows, t }: { r: any; rows: (string | number)[][]; t: Dict }) {
  const s = t === L.vi ? SL.vi : SL.en
  const ok = (r.methods as any[]).filter(m => m.ok && m.curve.length)
  const M = (code: string) => (r.methods as any[]).find(m => m.code === code)
  const hyp = M('HYPERBOLIC'), asa = M('ASAOKA'), ter = M('TERZAGHI')
  const terz = r.terzCv != null
  const dd = (d: string | null, m: any) => d ? dmy(d) : m?.ok && m?.degreeNow != null && m.degreeNow >= 0.9 ? t.reached : m?.ok ? t.over100 : '—'
  const series: ASeries[] = [{ label: t.measured, unit: 'mm', gaps: [], points: pts(rows.map(x => ({ date: String(x[0]), v: Number(x[1]) }))) },
    ...ok.map(m => ({ label: m.method, unit: 'mm', gaps: [], dashed: true, points: pts((m.curve as any[]).map(c => ({ date: c.date, v: c.s }))) }))]
  const cb = r.combined; const cbs = trangThaiTongHop(cb); const cbw = trongSoTongHop(cb)
  const useries: ASeries[] = ok.filter(m => m.ultimate != null).map(m => {
    const su = m.ultimate as number; const a = m.code === 'ASAOKA'
    return { label: a ? `${m.method} (${s.ratio})` : m.method, unit: '%', gaps: [], dashed: a,
      points: pts((m.curve as any[]).map(c => ({ date: c.date, v: a ? c.s / su * 100 : (c.s - r.s0) / (su - r.s0) * 100 }))) }
  })
  return <>
    {/* E1 (R04, 16/12/2026: không hiện giá trị tổng hợp) ĐÃ ĐƯỢC THAY 22/12/2026 theo quyết định chủ dự án (TL-23): hiện S∞ tổng hợp có trọng số 1/σ²
        kèm σ, khoảng 95 %, trọng số, kiểm định χ² (không phù hợp ⇒ cảnh báo); từng phương pháp vẫn hiện riêng */}
    <Kpis items={[[s.cbK, cbs === 'none' ? '—' : `${n3(cb.ultimate, 1)} ± ${n3(cb.sigma, 1)} mm`, cbs === 'warn' ? 'warn' : cbs === 'none' ? '' : 'ok'], [t.spread, r.spreadPct == null ? '—' : `${n3(r.spreadPct, 1)} %`, r.spreadPct > 15 ? 'warn' : ''],
      [s.kU, pc(hyp?.degreeNow), ''], ['S₀', `${n3(r.s0, 1)} mm · ${dmy(r.start)}`], [s.kLast, `${n3(r.sLast, 1)} mm · ${dmy(r.last)}`]]} />
    <p className="muted small">{s.basis}</p>
    <h4>{s.ch1}</h4>
    <Chart series={series} yNames={{ mm: t.settle }} />
    <div className="fc-res">
      {r.hyperPoints?.length > 0 && r.hyperAlpha != null && <section><HyperPlot r={r} s={s} /></section>}
      {r.asaokaPairs?.length > 0 && r.asaokaB0 != null && r.asaokaB1 != null && <section><AsaokaPlot r={r} t={t} /></section>}
    </div>
    {useries.length > 0 && <><h4>{s.ch4}</h4><Chart series={useries} yNames={{ '%': 'U' }} /></>}

    <h4>{s.coef}</h4>
    <div className="fc-res">
      <section><h5>{hyp?.method}</h5>{hyp?.ok && r.hyperAlpha != null ? <table className="grid small"><tbody>
        <tr><th>{s.fn}</th><td className="mono">t/ΔS = {n3(r.hyperAlpha, 4)} + {n3(r.hyperBeta, 6)}·t</td></tr>
        <tr><th>α · β</th><td className="mono">{n3(r.hyperAlpha, 5)} {s.days}/mm · {n3(r.hyperBeta, 7)} 1/mm</td></tr>
        <tr><th>R² (t/ΔS) · R² (S) · RMSE</th><td className="mono">{n3(r.hyperR2Lin, 4)} · {n3(hyp.r2, 4)} · {n3(hyp.rmseMm, 2)} mm</td></tr>
        <tr><th>{s.seg}</th><td className="mono">{r.hyperSegmentFrom ? dmy(r.hyperSegmentFrom) : '—'} → {r.hyperSegmentTo ? dmy(r.hyperSegmentTo) : '—'} · {r.hyperSegmentCount} · {r.hyperSegmentAuto ? s.segAuto : s.segManual}</td></tr>
        <tr><th>ΔS∞ = R_f/β · S∞</th><td className="mono">R_f = {n3(r.hyperCorrection, 2)} ({s.corr}) · {n3(r.hyperCorrection / r.hyperBeta, 1)} · {n3(hyp.ultimate, 1)} mm · 1/β = {n3(1 / r.hyperBeta, 1)} ({s.raw})</td></tr>
        <tr><th>U · t₉₀</th><td className="mono">{pc(hyp.degreeNow)} · {dd(hyp.t90, hyp)}</td></tr></tbody></table> : <p className="muted small">{hyp?.detail}</p>}</section>
      <section><h5>Asaoka</h5>{asa?.ok && r.asaokaLambda != null ? <table className="grid small"><tbody>
        <tr><th>{s.fn}</th><td className="mono">S(t) = {n3(asa.ultimate, 1)} − {n3(r.asaokaAmplitude, 2)}·e^(−{n3(r.asaokaLambda, 6)}·(t − t_a)){r.asaokaOrigin ? <>, t_a = {dmy(r.asaokaOrigin)}</> : null}</td></tr>
        <tr><th>S∞ (95 %, {s.profile})</th><td className="mono">{n3(asa.ultimate, 1)} [{n3(r.asaokaSInfLo, 1)}; {n3(r.asaokaSInfHi, 1)}] mm</td></tr>
        <tr><th>{s.eqB1} (Δt = {r.asaokaStep} {s.days})</th><td className="mono">{n3(Math.exp(-r.asaokaLambda * r.asaokaStep), 5)}</td></tr>
        <tr><th>R² · RMSE · σ</th><td className="mono">{n3(asa.r2, 4)} · {n3(asa.rmseMm, 2)} mm · {n3(r.asaokaExpSigma, 2)} mm</td></tr>
        <tr><th>{s.classic}</th><td className="mono">{r.asaokaB0 != null && r.asaokaB1 != null ? <>S(k) = {n3(r.asaokaB0, 3)} + {n3(r.asaokaB1, 5)}·S(k−1) · β₁ [{n3(r.asaokaB1Lo, 5)}; {n3(r.asaokaB1Hi, 5)}] · S∞ = {r.asaokaClassicSInf == null ? '—' : n3(r.asaokaClassicSInf, 1)} · DW {n3(r.asaokaDurbinWatson, 2)}</> : '—'}</td></tr>
        <tr><th>{s.ratio} · 90 % · Cv</th><td className="mono">{pc(asa.degreeNow)} · {dd(asa.t90, asa)} · {asa.cvM2PerYear == null ? '—' : `${n3(asa.cvM2PerYear, 3)} ${s.cvU}`}</td></tr></tbody></table> : <p className="muted small">{asa?.detail}</p>}</section>
      <section><h5>{ter?.method}</h5>{terz ? <table className="grid small"><tbody>
        <tr><th>{s.fn}</th><td className="mono">S = {n3(r.s0, 1)} + {n3(r.terzAmplitude, 2)}·U(Tv), Tv = Cv·t/H²</td></tr>
        <tr><th>Cv (95 %) · H</th><td className="mono">{n3(r.terzCv, 4)} [{n3(r.terzCvLo, 4)}; {n3(r.terzCvHi, 4)}] {s.cvU} · {n3(r.drainageM, 2)} m</td></tr>
        <tr><th>S∞ (95 %, {s.profile})</th><td className="mono">{n3(ter.ultimate, 1)} [{n3(r.terzSInfLo, 1)}; {n3(r.terzSInfHi, 1)}] mm</td></tr>
        <tr><th>R² · RMSE</th><td className="mono">{n3(ter.r2, 4)} · {n3(ter.rmseMm, 2)} mm</td></tr>
        <tr><th>U · t₉₀</th><td className="mono">{pc(ter.degreeNow)} · {dd(ter.t90, ter)}</td></tr></tbody></table> : <p className="muted small">{ter?.detail}</p>}</section>
    </div>

    <section><h4>{t.method}</h4><div className="scroll"><table className="grid small"><thead><tr><th>{t.method}</th><th className="num">{t.ult}</th><th className="num">{t.degree}</th><th className="num">{t.cv}</th><th>{t.t90}</th><th className="num">R²</th><th className="num">{t.rmse}</th></tr></thead>
      <tbody>{(r.methods as any[]).map(m => <tr key={m.code || m.method}><td><b>{m.method}</b>{!m.ok && <div className="muted small">{s.na}</div>}</td>
        <td className="num">{m.ultimate == null ? '—' : n3(m.ultimate, 1)}</td><td className="num">{pc(m.degreeNow)}</td>
        <td className="num">{m.cvM2PerYear == null ? '—' : n3(m.cvM2PerYear, 3)}</td><td className="mono">{m.ok ? dd(m.t90, m) : '—'}</td>
        <td className="num">{m.r2 == null ? '—' : n3(m.r2, 3)}</td><td className="num">{m.rmseMm == null ? '—' : n3(m.rmseMm, 2)}</td></tr>)}</tbody></table></div></section>

    <section className="tl-combined"><h4>{s.cbT}</h4>
      {cbs === 'none' ? <p className="muted small">{s.cbNone}</p> : <>
        <table className="grid small"><tbody>
          <tr><th>{s.cbK}</th><td className="mono"><b>{n3(cb.ultimate, 1)} ± {n3(cb.sigma, 1)} mm</b></td></tr>
          <tr><th>{s.cbCi}</th><td className="mono">[{n3(cb.lo, 1)}; {n3(cb.hi, 1)}] mm</td></tr>
          <tr><th>{s.cbChi}</th><td>{cbs === 'single' ? s.cbOne : <span className="mono">χ² = {n3(cb.chi2, 2)} {cbs === 'ok' ? '≤' : '>'} χ²₀,₉₅ = {n3(cb.chi2Crit, 2)} ({cb.dof} {s.cbDof}) – </span>}
            {cbs === 'ok' && <><Icon name="CircleCheck" size={14} />{s.cbOk}</>}{cbs === 'warn' && <b><Icon name="TriangleAlert" size={14} />{s.cbBad}</b>}</td></tr>
        </tbody></table>
        <table className="grid small"><thead><tr><th>{s.cbIn}</th><th className="num">{t.ult}</th><th className="num">σ (mm)</th><th className="num">{s.cbW} (%)</th></tr></thead>
          <tbody>{cbw.map(m => <tr key={m.code}><td>{m.method}</td><td className="num">{n3(m.ultimate, 1)}</td><td className="num">{n3(m.sigma, 1)}</td><td className="num">{n3(m.pct, 1)}</td></tr>)}</tbody></table>
        {cbs === 'warn' && <p className="tl-expert" role="alert"><Icon name="TriangleAlert" size={14} />{s.cbWarn}</p>}
        <p className="muted small">{s.cbBasis}</p>
      </>}
    </section>

    <div className="fc-res">
      <section><h4>{s.ttu}</h4><table className="grid small"><thead><tr><th>U</th><th>Hyperbol</th><th>Asaoka ({s.ratio})</th><th>Terzaghi</th></tr></thead>
        <tbody>{(r.timeToU as any[] ?? []).map(x => <tr key={x.u}><td className="num">{n3(x.u * 100, 0)} %</td><td className="mono">{dd(x.hyp, hyp)}</td><td className="mono">{dd(x.asa, asa)}</td><td className="mono">{terz ? dd(x.terz, ter) : '—'}</td></tr>)}</tbody></table></section>
      <section><h4>{s.fc}</h4><div className="scroll"><table className="grid small"><thead><tr><th>{s.milestone}</th><th>{s.date}</th><th className="num">S Hyp</th><th className="num">U Hyp</th><th className="num">S Asaoka</th><th className="num">{s.ratio}</th>
        {terz && <><th className="num">S Terz</th><th className="num">U Terz</th></>}</tr></thead>
        <tbody>{(r.milestones as any[] ?? []).map(x => <tr key={x.label}><td>{x.label}</td><td className="mono">{dmy(x.date)}</td><td className="num">{x.sHyp == null ? '—' : n3(x.sHyp, 1)}</td><td className="num">{pc(x.uHyp)}</td>
          <td className="num">{x.sAsa == null ? '—' : n3(x.sAsa, 1)}</td><td className="num">{pc(x.rAsa)}</td>
          {terz && <><td className="num">{x.sTerz == null ? '—' : n3(x.sTerz, 1)}</td><td className="num">{pc(x.uTerz)}</td></>}</tr>)}</tbody></table></div></section>
    </div>

    <details><summary><b>{s.calc}</b> ({(r.table as any[] ?? []).length})</summary><div className="scroll tall"><table className="grid small"><thead><tr><th>#</th><th>{s.date}</th><th className="num">t ({s.days})</th><th className="num">S (mm)</th><th className="num">ΔS (mm)</th><th className="num">t/ΔS</th>
      <th className="num">S Hyp</th><th className="num">U Hyp</th>{terz && <><th className="num">S Terz</th><th className="num">U Terz</th></>}</tr></thead>
      <tbody>{(r.table as any[] ?? []).map((x, i) => <tr key={i} className={x.t < 0 ? 'muted' : ''}><td>{i + 1}</td><td className="mono">{dmy(x.date)}</td><td className="num">{n3(x.t, 0)}</td><td className="num">{n3(x.s, 1)}</td><td className="num">{n3(x.ds, 1)}</td>
        <td className="num">{x.tOverDs == null ? '—' : n3(x.tOverDs, 4)}</td><td className="num">{x.sHyp == null ? '—' : n3(x.sHyp, 1)}</td><td className="num">{pc(x.uHyp)}</td>
        {terz && <><td className="num">{x.sTerz == null ? '—' : n3(x.sTerz, 1)}</td><td className="num">{pc(x.uTerz)}</td></>}</tr>)}</tbody></table></div></details>
    {(r.asaokaRows as any[] ?? []).length > 0 && <details><summary><b>{s.pairs}</b> ({r.asaokaRows.length})</summary><div className="scroll tall"><table className="grid small"><thead><tr><th>k</th><th>S(k−1)</th><th>S(k)</th><th className="num">S(k−1) (mm)</th><th className="num">S(k) (mm)</th><th className="num">{s.fit}</th><th className="num">{s.res}</th><th>{s.note}</th></tr></thead>
      <tbody>{(r.asaokaRows as any[]).map(q => <tr key={q.k}><td>{q.k}</td><td className="mono">{dmy(q.dPrev)}</td><td className="mono">{dmy(q.d)}</td><td className="num">{n3(q.sPrev, 1)}</td><td className="num">{n3(q.s, 1)}</td>
        <td className="num">{n3(q.fit, 1)}</td><td className="num">{n3(q.residual, 2)}</td><td>{q.resampled ? s.interp : ''}</td></tr>)}</tbody></table></div></details>}
    <Notes notes={r.notes} t={t} />
  </>
}
/** Đồ thị 2 – Hyperbol: điểm (t, t/ΔS) và đường hồi quy t/ΔS = α + β·t (SVG nhẹ). */
function HyperPlot({ r, s }: { r: any; s: typeof SL.vi }) {
  const p = r.hyperPoints as { x: number; y: number }[]; const a = r.hyperAlpha as number, b = r.hyperBeta as number
  const x1 = Math.max(...p.map(q => q.x)); const ys = [...p.map(q => q.y), a, a + b * x1]; let ylo = Math.min(...ys), yhi = Math.max(...ys)
  const pad = (yhi - ylo) * 0.06 || 1; ylo -= pad; yhi += pad
  const W = 520, H = 360, Lm = 56, B = 40, R = 12, T = 12
  const X = (v: number) => Lm + v / x1 * (W - Lm - R), Y = (v: number) => H - B - (v - ylo) / (yhi - ylo) * (H - B - T)
  const tx = Array.from({ length: 6 }, (_, i) => x1 * i / 5), ty = Array.from({ length: 6 }, (_, i) => ylo + (yhi - ylo) * i / 5)
  return <figure className="tl-asaoka">
    <figcaption><b>{s.ch2}</b> · t/ΔS = {n3(a, 4)} + {n3(b, 6)}·t · R² = {n3(r.hyperR2Lin, 4)}</figcaption>
    <svg viewBox={`0 0 ${W} ${H}`} className="tk-chart" role="img" aria-label={s.ch2}>
      {tx.map((v, i) => <g key={'x' + i}><line className="tk-grid" x1={X(v)} x2={X(v)} y1={T} y2={H - B} /><text className="tk-ax" x={X(v)} y={H - B + 14} textAnchor="middle">{n3(v, 0)}</text></g>)}
      {ty.map((v, i) => <g key={'y' + i}><line className="tk-grid" x1={Lm} x2={W - R} y1={Y(v)} y2={Y(v)} /><text className="tk-ax" x={Lm - 6} y={Y(v) + 4} textAnchor="end">{n3(v, 2)}</text></g>)}
      <text className="tk-ax" x={(Lm + W - R) / 2} y={H - 6} textAnchor="middle">t ({s.days})</text>
      <text className="tk-ax" x={14} y={(T + H - B) / 2} textAnchor="middle" transform={`rotate(-90 14 ${(T + H - B) / 2})`}>t/ΔS ({s.days}/mm)</text>
      <line className="tk-cos" x1={X(0)} y1={Y(a)} x2={X(x1)} y2={Y(a + b * x1)} />
      {p.map((q, i) => <circle key={i} className="tk-pt" cx={X(q.x)} cy={Y(q.y)} r={3} />)}
      <g className="tk-leg" transform={`translate(${Lm + 10},${T + 10})`}><circle r={3} cx={4} cy={0} className="tk-pt" /><text x={12} y={4}>{s.points}</text>
        <line x1={80} x2={102} y1={0} y2={0} className="tk-cos" /><text x={106} y={4}>{s.line}</text></g>
    </svg>
  </figure>
}
/** Đồ thị Asaoka (R02 §5): cặp đo, đường hồi quy, đường 45°, giao điểm S∞ – SVG nhẹ, không cần thư viện. */
function AsaokaPlot({ r, t }: { r: any; t: Dict }) {
  const pr = r.asaokaPairs as { x: number; y: number }[]; const b0 = r.asaokaB0 as number, b1 = r.asaokaB1 as number
  const sinf = b1 > 0 && b1 < 1 ? b0 / (1 - b1) : null
  const vals = pr.flatMap(p => [p.x, p.y]); let lo = Math.min(...vals), hi = Math.max(...vals)
  if (sinf != null && sinf > hi && sinf < hi + 3 * (hi - lo + 1)) hi = sinf
  const pad = (hi - lo) * 0.05 || 1; lo -= pad; hi += pad
  const W = 520, H = 360, L = 56, B = 40, R = 12, T = 12
  const X = (v: number) => L + (v - lo) / (hi - lo) * (W - L - R), Y = (v: number) => H - B - (v - lo) / (hi - lo) * (H - B - T)
  const ticks = Array.from({ length: 6 }, (_, i) => lo + (hi - lo) * i / 5)
  return <figure className="tl-asaoka">
    <figcaption><b>{t.asaTitle}</b> · S(k) = {n3(b0, 3)} + {n3(b1, 5)}·S(k−1){sinf != null && <> · S∞ = {n3(sinf, 1)} mm</>} · Δt = {r.asaokaStep} · {pr.length} {t.pairsL}{r.asaokaResampled > 0 && <> · <b className="warn">{r.asaokaResampled} {t.interp}</b></>}</figcaption>
    <svg viewBox={`0 0 ${W} ${H}`} className="tk-chart" role="img" aria-label={t.asaTitle}>
      {ticks.map((v, i) => <g key={i}><line className="tk-grid" x1={X(v)} x2={X(v)} y1={T} y2={H - B} /><line className="tk-grid" x1={L} x2={W - R} y1={Y(v)} y2={Y(v)} />
        <text className="tk-ax" x={X(v)} y={H - B + 14} textAnchor="middle">{n3(v, 0)}</text><text className="tk-ax" x={L - 6} y={Y(v) + 4} textAnchor="end">{n3(v, 0)}</text></g>)}
      <text className="tk-ax" x={(L + W - R) / 2} y={H - 6} textAnchor="middle">S(k−1) (mm)</text>
      <text className="tk-ax" x={14} y={(T + H - B) / 2} textAnchor="middle" transform={`rotate(-90 14 ${(T + H - B) / 2})`}>S(k) (mm)</text>
      <line className="tk-lim" x1={X(lo)} y1={Y(lo)} x2={X(hi)} y2={Y(hi)} />
      <line className="tk-cos" x1={X(lo)} y1={Y(b0 + b1 * lo)} x2={X(hi)} y2={Y(b0 + b1 * hi)} />
      {pr.map((p, i) => <circle key={i} className="tk-pt" cx={X(p.x)} cy={Y(p.y)} r={3} />)}
      {sinf != null && <circle cx={X(sinf)} cy={Y(sinf)} r={5} className="tk-pt bad" />}
      <g className="tk-leg" transform={`translate(${L + 10},${T + 10})`}><circle r={3} cx={4} cy={0} className="tk-pt" /><text x={12} y={4}>{t.pairsL}</text>
        <line x1={70} x2={92} y1={0} y2={0} className="tk-cos" /><text x={96} y={4}>{t.reg}</text>
        <line x1={160} x2={182} y1={0} y2={0} className="tk-lim" /><text x={186} y={4}>{t.line45}</text></g>
    </svg>
  </figure>
}
/* eslint-enable @typescript-eslint/no-explicit-any */

// ---------------------------------------------------------------- lưới độ cao (lõi theo mẫu đối chiếu 28/11/2026; bố cục GD-v3 6.2 – 20/12/2026)
const isLn = (id: ToolId) => id === 'level-fixed' || id === 'level-free'
const LNL = {
  vi: {
    grade: 'Cấp lưới', closure: 'Chỉ tiêu sai số khép', perSt: 'mm/√trạm', perKm: 'mm/√km', project: 'Tên công trình', projectPh: 'LƯỚI KHỐNG CHẾ ĐỘ CAO',
    custom: 'Tùy chọn', g1: 'Độ cao hạng I', g2: 'Độ cao hạng II', g3: 'Độ cao hạng III', g4: 'Độ cao hạng IV', s1: 'Đo lún hạng 1', s2: 'Đo lún hạng 2', s3: 'Đo lún hạng 3',
    terrain: 'Địa hình', flat: 'Bằng phẳng (< 15 trạm/km)', mount: 'Dốc núi (> 15 trạm/km)',
    method: 'Phương pháp', dep: 'Phụ thuộc', free: 'Tự do', autoDatum: 'Tự động định vị theo ổn định', stab: 'Tiêu chuẩn độ ổn định S', fromClass: 'Theo cấp đo lún',
    cls: (c: number, s: string) => `Cấp ${c} (ms = ${c} mm) → S = ${s} mm`, ss: 'SS trung phương theo', station: 'Trạm đo', length: 'Chiều dài',
    inUnits: 'Số liệu nhập', hIn: 'Độ cao', dhIn: 'Chênh cao', outFmt: 'Định dạng kết quả', hOut: 'Đơn vị độ cao', dhOut: 'Đơn vị chênh cao', errOut: 'Đơn vị sai số',
    chkInvalid: 'Kiểm tra chênh cao không hợp lệ, điểm treo', autoRoutes: 'Tạo và tính khép, ưu tiên trị đo thuận', sortName: 'Sắp xếp lại thứ tự theo tên điểm',
    maxPts: 'Số điểm tuyến khép ≤', tabBench: 'Độ cao gốc', tabObs: 'Chênh cao đo', checkPending: (n: number) => `${n} vấn đề kiểm tra trước bình sai – ô cần xem được tô đỏ.`, checkOpen: 'Xem danh sách', tabDiagram: 'Sơ đồ lưới', diagramTitle: 'SƠ ĐỒ LƯỚI ĐỘ CAO', diagramHint: 'Sơ đồ dựng tự động từ hai bảng trên – toàn lưới trên một tờ (tự tăng khổ A4 → A0), xuất PDF véc-tơ một trang.', tabRoutes: 'Tuyến kiểm tra khép',
    stt: 'STT', pt: 'Tên điểm', h: 'Độ cao H', note: 'Ghi chú', from: 'Tên điểm trước', to: 'Tên điểm sau', dh: 'Chênh cao', nSt: 'Số trạm đo (N)', lenKm: 'Chiều dài (km)',
    route: 'Tuyến', ptk: (k: number) => `Điểm ${k}`, addRows: '+ 20 dòng', clearTab: 'Xóa bảng', pasteTip: 'Dán thẳng từ Excel vào ô bất kỳ (nhiều dòng, nhiều cột). Enter: xuống dòng.',
    benchHintDep: 'Điểm gốc cố định (độ cao đã biết).', benchHintFree: 'Mốc chuẩn và độ cao chu kỳ trước (chu kỳ đầu) – dùng để đánh giá ổn định và định vị lưới.',
    routesHint: 'Mỗi dòng một tuyến: điểm đầu → … → điểm cuối (khép kín: điểm cuối = điểm đầu). Để trống và bật "Tạo và tính khép" để hệ thống tự tạo tuyến.',
    solve: 'Bình sai', solving: 'Đang bình sai…', sample: 'Số liệu mẫu', bad: (tab: string, row: number, msg: string) => `${tab} – dòng ${row}: ${msg}`,
    badNum: 'số không hợp lệ', noObs: 'Chưa có chênh cao đo.', noBench: 'Chưa có độ cao gốc.',
    mo: 'Mo – SSTP trọng số đơn vị', maxH: 'SSTP độ cao lớn nhất', minH: 'SSTP độ cao nhỏ nhất', stable: 'Mốc ổn định / không ổn định', routesOk: 'Tuyến khép đạt',
    stabT: 'Bảng phân tích độ ổn định mốc cơ sở', dev: 'Độ lệch (mm)', sigma: 'Sai số (mm)', result: 'Kết quả phân tích', smax: (s: string) => `Tiêu chuẩn đánh giá độ ổn định: Smax = ${s} (mm)`,
    sigDev: 'σ độ lệch (mm)', tf: 'T / F tới hạn', fTest: 'Kiểm định F', moved: 'Dịch chuyển có ý nghĩa', notMoved: 'Chưa đủ căn cứ', prevSig: 'SSTP độ cao chu kỳ trước', prevSigPh: 'như chu kỳ này',
    prevSigTip: 'Sai số trung phương độ cao mốc chuẩn ở chu kỳ trước (mm). Để trống: coi chu kỳ trước đo cùng độ chính xác chu kỳ này. Nhập 0: coi độ cao chu kỳ trước không sai số.',
    fNote: 'Kết quả phân tích theo tiêu chuẩn S (TCVN 9360:2024). Kiểm định F: T = δ²/σδ² so với F tới hạn (α = 0,05), σδ gồm sai số chu kỳ này và chu kỳ trước; các bước kiểm định đồng dạng ở danh sách dưới.',
    heightsT: 'Bảng thành quả độ cao sau bình sai', sigmaTp: 'Sai số TP (mm)', obsT: 'Bảng trị đo, số hiệu chỉnh, trị bình sai chênh cao', p1: 'Điểm đầu', p2: 'Điểm cuối',
    obsV: 'Trị đo', shc: 'SHC', adj: 'Trị BS', sstp: 'SSTP (mm)', routesT: 'Kết quả kiểm tra sai số khép', segs: 'N', sumW: '[N]', sumL: '[L] km', wh: 'Wh (mm)', whgh: 'Wh(gh) (mm)',
    ok: 'Đạt', over: 'Vượt hạn', cmp: 'So sánh chu kỳ', cmpTip: 'Tuyến nối hai mốc chuẩn: W là chênh lệch so với độ cao chu kỳ trước (gồm cả chuyển dịch của mốc) – không đánh giá đạt / không đạt.', check: 'Kiểm tra', warnT: 'Lưu ý về số liệu', generated: 'Tuyến do hệ thống tự tạo', steps: 'Định vị lưới',
    iName: 'Thiếu tên điểm', iNum: 'Không phải số', iDup: 'Trùng tên với dòng khác', iNotObs: 'Điểm này không có trong chênh cao đo', iSame: 'Điểm trước và điểm sau trùng nhau',
    iW: 'Phải là số dương', iWInt: 'Số trạm máy thường là số nguyên – kiểm tra lại (hoặc chọn "Chiều dài")', iNoNet: 'Điểm không có trong chênh cao đo',
    iNoLink: (a: string, b: string) => `Không có chênh cao đo giữa ${a} và ${b}`, iDupObs: 'Đoạn đo lặp lại (cùng hai điểm) – vẫn dùng cả hai',
    sumPts: (n: number) => `${n} điểm`, sumBench: (n: number) => `${n} mốc gốc`, sumObs: (n: number) => `${n} chênh cao`, sumNew: (n: number) => `${n} điểm cần xác định`,
    sumRed: (n: number) => `số trị đo thừa ${n}`, connOk: 'lưới liên thông', connBad: (k: number) => `lưới hở ${k} phần – phần không nối / không có gốc sẽ không tính`, hang: (s: string) => `điểm treo: ${s}`,
    benchMissing: (s: string) => `mốc gốc chưa có trong chênh cao đo: ${s}`, errCells: (n: number) => `${n} ô cần sửa`,
    hintMm: 'Chênh cao có vẻ tính bằng mm (giá trị lớn).', toMm: 'Đổi sang mm', hintM: 'Chênh cao có vẻ tính bằng m (giá trị rất nhỏ).', toM: 'Đổi sang m',
    hintLen: 'Cột trọng số có số lẻ – có thể là chiều dài tuyến (km).', toLen: 'Tính theo chiều dài', hintSt: 'Cột trọng số toàn số nguyên nhỏ – có thể là số trạm máy.', toSt: 'Tính theo trạm đo',
    draft: 'Số liệu tự lưu nháp trong trình duyệt này (không gửi lên máy chủ).', wb: (n: number) => `Đã nhập ${n} trang tính vào các thẻ tương ứng.`,
    // GD-v3 6.2 (hồ sơ v3 trang 54–56)
    obsTitle: 'Chênh cao đo', pasteXl: 'Dán từ Excel', tplOpen: 'Mở tệp mẫu', colFrom: 'Từ', colTo: 'Đến', colN: 'n (trạm)', colV: 'v (mm)',
    benchTitle: 'Điểm gốc', benchTitleFree: 'Mốc chuẩn – độ cao chu kỳ trước', addBench: 'Thêm điểm gốc', addBenchFree: 'Thêm mốc chuẩn', benchName: 'Tên điểm', add: 'Thêm', cancel: 'Hủy',
    removeBench: 'Bỏ điểm này', badBench: 'Cần tên điểm và độ cao là số.', weight: 'Trọng số', wLen: 'Theo chiều dài (p = 1/L)', wSt: 'Theo số trạm (p = 1/n)', tol: 'Hạn sai khép',
    moK: (u: string) => `Mo (${u})`, dofK: 'Bậc tự do', loopK: 'Tuyến khép', passK: 'Đạt', failK: 'Không đạt', loopsOf: (a: number, b: number) => `${a}/${b} tuyến đạt`, chi2: 'Kiểm định χ²',
    ptCol: 'Điểm', hAdj: 'H bình sai (m)', hAdjMm: 'H bình sai (mm)', mH: 'mH (mm)', resEmpty: 'Bấm «Bình sai» để có độ cao sau bình sai.',
    word: 'Xuất báo cáo Word', copy: 'Chép kết quả', copied: 'Đã chép', copyFail: 'Chưa chép được',
    noNet: 'Sơ đồ lưới hiện khi bảng có chênh cao đo.', bigNet: (n: number) => `Lưới ${n} điểm – xem «Sơ đồ lưới (PDF)» trong Tùy chọn nâng cao.`, diagramPick: 'Bấm một điểm để tô sáng các trị đo liên quan.',
    adv: 'Tùy chọn nâng cao – cấp lưới, đơn vị, tuyến kiểm tra khép, sơ đồ lưới PDF', detail: 'Chi tiết bình sai – trị đo, kiểm định, tuyến khép', importFile: 'Nhập tệp Excel / CSV…', tabDiagramPdf: 'Sơ đồ lưới (PDF)',
    pasted: (n: number, skip: number) => `Đã dán ${n} dòng${skip ? ` · bỏ ${skip} dòng tiêu đề / trống` : ''}. Ô sai được tô đỏ.`, pasteNone: 'Bộ nhớ tạm không có bảng số liệu.',
    clipErr: 'Trình duyệt chưa cho đọc bộ nhớ tạm – bấm vào một ô của bảng rồi nhấn Ctrl+V.', fileErr: 'Không đọc được tệp – dùng .xlsx, .csv hoặc .txt.',
    badRows: (s: string) => `Dòng cần sửa: ${s}`,
  },
  en: {
    grade: 'Network grade', closure: 'Closure tolerance', perSt: 'mm/√station', perKm: 'mm/√km', project: 'Project name', projectPh: 'HEIGHT CONTROL NETWORK',
    custom: 'Custom', g1: 'Levelling order I', g2: 'Levelling order II', g3: 'Levelling order III', g4: 'Levelling order IV', s1: 'Settlement class 1', s2: 'Settlement class 2', s3: 'Settlement class 3',
    terrain: 'Terrain', flat: 'Flat (< 15 stations/km)', mount: 'Hilly (> 15 stations/km)',
    method: 'Method', dep: 'Dependent', free: 'Free', autoDatum: 'Position automatically on stable benchmarks', stab: 'Stability criterion S', fromClass: 'From settlement class',
    cls: (c: number, s: string) => `Class ${c} (ms = ${c} mm) → S = ${s} mm`, ss: 'Weights by', station: 'Stations', length: 'Length',
    inUnits: 'Input data', hIn: 'Heights', dhIn: 'Height differences', outFmt: 'Result format', hOut: 'Height unit', dhOut: 'Height-difference unit', errOut: 'Error unit',
    chkInvalid: 'Check invalid height differences, hanging points', autoRoutes: 'Generate and check loops, prefer forward observations', sortName: 'Sort by point name',
    maxPts: 'Points per check route ≤', tabBench: 'Reference heights', tabObs: 'Height differences', checkPending: (n: number) => `${n} pre-adjustment issues – cells to check are highlighted.`, checkOpen: 'Show list', tabDiagram: 'Diagram', diagramTitle: 'LEVELLING NETWORK DIAGRAM', diagramHint: 'Built automatically from the two tables – the whole network on one sheet (auto A4 → A0), exported as a one-page vector PDF.', tabRoutes: 'Closure check routes',
    stt: 'No.', pt: 'Point', h: 'Height H', note: 'Note', from: 'From point', to: 'To point', dh: 'Height difference', nSt: 'Stations (N)', lenKm: 'Length (km)',
    route: 'Route', ptk: (k: number) => `Point ${k}`, addRows: '+ 20 rows', clearTab: 'Clear table', pasteTip: 'Paste straight from Excel into any cell (multiple rows and columns). Enter: next row.',
    benchHintDep: 'Fixed reference points (known heights).', benchHintFree: 'Benchmarks with previous-epoch (first-epoch) heights – used for the stability test and network positioning.',
    routesHint: 'One route per row: first point → … → last point (closed loop: last = first). Leave empty and tick "Generate and check loops" to generate routes automatically.',
    solve: 'Adjust', solving: 'Adjusting…', sample: 'Sample data', bad: (tab: string, row: number, msg: string) => `${tab} – row ${row}: ${msg}`,
    badNum: 'invalid number', noObs: 'No height differences entered.', noBench: 'No reference heights entered.',
    mo: 'Mo – std. error of unit weight', maxH: 'Largest height std. error', minH: 'Smallest height std. error', stable: 'Stable / unstable benchmarks', routesOk: 'Routes within tolerance',
    stabT: 'Benchmark stability analysis', dev: 'Deviation (mm)', sigma: 'Std. error (mm)', result: 'Result', smax: (s: string) => `Stability criterion: Smax = ${s} (mm)`,
    sigDev: 'σ deviation (mm)', tf: 'T / critical F', fTest: 'F test', moved: 'Significant movement', notMoved: 'Not significant', prevSig: 'Previous-epoch height std. error', prevSigPh: 'same as this epoch',
    prevSigTip: 'Standard error of the benchmark heights in the previous epoch (mm). Empty: the previous epoch is assumed as precise as this one. Enter 0: previous-epoch heights are treated as error-free.',
    fNote: 'Result by the S criterion (TCVN 9360:2024). F test: T = δ²/σδ² against critical F (α = 0.05), σδ includes this and the previous epoch\'s errors; the congruence test steps are listed below.',
    heightsT: 'Adjusted heights', sigmaTp: 'Std. error (mm)', obsT: 'Observations, corrections and adjusted height differences', p1: 'From', p2: 'To',
    obsV: 'Observed', shc: 'Corr.', adj: 'Adjusted', sstp: 'Std. err. (mm)', routesT: 'Closure checks', segs: 'N', sumW: '[N]', sumL: '[L] km', wh: 'Wh (mm)', whgh: 'Wh(gh) (mm)',
    ok: 'Passed', over: 'Exceeded', cmp: 'Epoch comparison', cmpTip: 'Route between two benchmarks: W is the difference from the previous-epoch heights (includes benchmark movement) – no pass / fail.', check: 'Check', warnT: 'Data notes', generated: 'Routes generated automatically', steps: 'Network positioning',
    iName: 'Missing point name', iNum: 'Not a number', iDup: 'Duplicate name', iNotObs: 'This point is not in the height differences', iSame: 'From and to point are the same',
    iW: 'Must be a positive number', iWInt: 'Station counts are usually integers – check (or choose "Length")', iNoNet: 'Point not in the height differences',
    iNoLink: (a: string, b: string) => `No measured height difference between ${a} and ${b}`, iDupObs: 'Repeated segment (same two points) – both are used',
    sumPts: (n: number) => `${n} points`, sumBench: (n: number) => `${n} reference points`, sumObs: (n: number) => `${n} height differences`, sumNew: (n: number) => `${n} unknown points`,
    sumRed: (n: number) => `redundancy ${n}`, connOk: 'network connected', connBad: (k: number) => `open network, ${k} parts – parts not linked / without fixed points are skipped`, hang: (s: string) => `hanging points: ${s}`,
    benchMissing: (s: string) => `reference points not in the observations: ${s}`, errCells: (n: number) => `${n} cells to fix`,
    hintMm: 'Height differences look like millimetres (large values).', toMm: 'Switch to mm', hintM: 'Height differences look like metres (very small values).', toM: 'Switch to m',
    hintLen: 'The weight column has decimals – it may be line length (km).', toLen: 'Weight by length', hintSt: 'The weight column holds small integers – it may be station counts.', toSt: 'Weight by stations',
    draft: 'Data is saved as a draft in this browser only (never sent to the server).', wb: (n: number) => `Imported ${n} sheets into the matching tabs.`,
    // GD-v3 6.2 (UI dossier v3 pages 54–56)
    obsTitle: 'Height differences', pasteXl: 'Paste from Excel', tplOpen: 'Open template', colFrom: 'From', colTo: 'To', colN: 'n (stations)', colV: 'v (mm)',
    benchTitle: 'Reference points', benchTitleFree: 'Benchmarks – previous-epoch heights', addBench: 'Add reference point', addBenchFree: 'Add benchmark', benchName: 'Point name', add: 'Add', cancel: 'Cancel',
    removeBench: 'Remove this point', badBench: 'Enter a point name and a numeric height.', weight: 'Weights', wLen: 'By length (p = 1/L)', wSt: 'By stations (p = 1/n)', tol: 'Closure tolerance',
    moK: (u: string) => `Mo (${u})`, dofK: 'Degrees of freedom', loopK: 'Loop closure', passK: 'Passed', failK: 'Failed', loopsOf: (a: number, b: number) => `${a}/${b} routes passed`, chi2: 'χ² test',
    ptCol: 'Point', hAdj: 'Adjusted H (m)', hAdjMm: 'Adjusted H (mm)', mH: 'mH (mm)', resEmpty: 'Click «Adjust» to get the adjusted heights.',
    word: 'Export Word report', copy: 'Copy results', copied: 'Copied', copyFail: 'Copy failed',
    noNet: 'The network diagram appears once height differences are entered.', bigNet: (n: number) => `Network of ${n} points – see «Network diagram (PDF)» in Advanced options.`, diagramPick: 'Click a point to highlight its observations.',
    adv: 'Advanced options – network grade, units, closure check routes, PDF network diagram', detail: 'Adjustment details – observations, tests, closure routes', importFile: 'Import Excel / CSV file…', tabDiagramPdf: 'Network diagram (PDF)',
    pasted: (n: number, skip: number) => `Pasted ${n} rows${skip ? ` · skipped ${skip} header / empty rows` : ''}. Invalid cells are highlighted in red.`, pasteNone: 'The clipboard holds no data table.',
    clipErr: 'The browser does not allow reading the clipboard – click a table cell and press Ctrl+V.', fileErr: 'Cannot read the file – use .xlsx, .csv or .txt.',
    badRows: (s: string) => `Rows to fix: ${s}`,
  },
}
type LnDict = typeof LNL.vi
/** Cấp lưới (tài liệu "Chỉ tiêu độ chính xác lưới độ cao"): hạn sai khép c·√n mm theo số trạm máy. */
// Chỉ tiêu sai số khép (chủ dự án 03/12/2026, tệp chenhcao): theo chiều dài – QCVN 11:2008/BTNMT mục 1.12 Bảng 2, C_L·√L (L km):
// bằng phẳng (< 15 trạm/km) / dốc núi (> 15 trạm/km); theo trạm – TCVN 9364:2012 Bảng 3, C_n·√n; đo lún công trình – TCVN 9364:2012 Bảng 15 (chỉ theo trạm).
// Đổi Trạm đo ⇄ Chiều dài hoặc địa hình thì hệ số tự đổi, cấp lưới giữ nguyên.
type GradeKey = 'g1' | 'g2' | 'g3' | 'g4' | 's1' | 's2' | 's3'
const GRADES: { key: GradeKey; st: number; flat?: number; mount?: number }[] = [
  { key: 'g1', st: 1, flat: 2, mount: 3 }, { key: 'g2', st: 1.5, flat: 4, mount: 5 }, { key: 'g3', st: 6, flat: 10, mount: 12 }, { key: 'g4', st: 10, flat: 20, mount: 25 },
  { key: 's1', st: 0.2 }, { key: 's2', st: 0.5 }, { key: 's3', st: 1.5 }]
const gradeCoef = (g: string, byStation: boolean, mount: boolean) => { const x = GRADES.find(y => y.key === g); const c = !x ? undefined : byStation ? x.st : mount ? x.mount : x.flat; return c == null ? null : String(c) }
/** TCVN 9360:2024 (15): S = t·ms/√(1+k²), t = k = 2. */
const sOfClass = (ms: number) => 2 * ms / Math.sqrt(5)

/** Lưới mẫu tổng hợp (không phải số liệu khách hàng): 4 mốc chuẩn + 10 điểm, đo theo trạm; tự do: MC4 lún 2,4 mm. */
function sampleLn(free: boolean) {
  const r = rng(free ? 41 : 17)
  const H: Record<string, number> = { MC1: 5.0, MC2: 5.16158, MC3: 4.87284, MC4: 4.99466, N01: 5.7746, N02: 5.7278, N03: 6.2204, N04: 6.2344, N05: 6.2427, N06: 6.1335,
    N07: 6.2347, N08: 6.294, N09: 6.3472, N10: 6.2488 }
  const now = { ...H }; if (free) { now.MC4 -= 0.0024; now.N05 -= 0.0031; now.N08 -= 0.0018 }
  const E: [string, string, number][] = [['MC1', 'N01', 3], ['N01', 'N02', 1], ['N02', 'N06', 1], ['N06', 'N05', 1], ['N05', 'N01', 1], ['N05', 'N04', 2], ['N04', 'N03', 1],
    ['N03', 'N09', 1], ['N09', 'N10', 1], ['N10', 'N04', 1], ['N10', 'MC2', 2], ['MC2', 'N07', 2], ['N07', 'N08', 1], ['N08', 'N03', 2], ['N08', 'MC3', 3], ['MC3', 'N09', 2],
    ['N06', 'MC4', 2], ['MC4', 'N02', 2], ['MC2', 'N01', 4], ['N07', 'N06', 2]]
  const obs = E.map(([a, b, n]) => [a, b, (now[b] - now[a] + gauss(r, 0.12 * Math.sqrt(n)) / 1000).toFixed(5), String(n), ''])
  const bench = ['MC1', 'MC2', 'MC3', 'MC4'].map(p => [p, H[p].toFixed(5), ''])
  return { bench, obs }
}

/** GD-v3 6.2 – sơ đồ lưới (ảnh v3-54): bố trí tất định (luoidocao.ts), điểm gốc ▲, bấm điểm → tô sáng trị đo liên quan. */
function LvDiagram({ names, obs, fixed, pick, onPick, hl, L2 }: { names: string[]; obs: { i: number; f: string; to: string }[]; fixed: Set<string>; pick: string | null
  onPick: (p: string | null) => void; hl: Set<number>; L2: LnDict }) {
  const key = names.join('|') + '#' + obs.map(o => o.f + '>' + o.to).join('|') + '#' + [...fixed].join('|')
  const pos = useMemo(() => names.length > SO_DO_TOI_DA ? [] : boTriSoDo(names, obs.map(o => [o.f, o.to] as [string, string]), fixed), [key]) // eslint-disable-line react-hooks/exhaustive-deps
  if (names.length === 0) return <p className="muted small lv-empty">{L2.noNet}</p>
  if (names.length > SO_DO_TOI_DA) return <p className="muted small lv-empty">{L2.bigNet(names.length)}</p>
  const W = 600, H = 300, P = 36
  const at = new Map(pos.map(p => [p.name, { x: P + p.x * (W - 2 * P), y: P + p.y * (H - 2 * P), fixed: p.fixed }]))
  return <figure className="lv-net">
    <svg viewBox={`0 0 ${W} ${H}`} role="img" aria-label={L2.tabDiagram}>
      {obs.map(o => { const a = at.get(o.f), b = at.get(o.to); return a && b ? <line key={o.i} x1={a.x} y1={a.y} x2={b.x} y2={b.y} className={'lv-e' + (hl.has(o.i) ? ' on' : '')} /> : null })}
      {[...at.entries()].map(([n, p]) => <g key={n} className={'lv-p' + (pick === n ? ' on' : '')} onClick={() => onPick(pick === n ? null : n)} role="button" tabIndex={0}
        onKeyDown={e => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); onPick(pick === n ? null : n) } }} aria-label={n} aria-pressed={pick === n}>
        <circle cx={p.x} cy={p.y} r={14} className="lv-hit" />
        {p.fixed ? <polygon points={`${p.x},${p.y - 10} ${p.x - 9},${p.y + 6} ${p.x + 9},${p.y + 6}`} className="lv-fix" /> : <circle cx={p.x} cy={p.y} r={6} className="lv-pt" />}
        <text x={p.x + 10} y={p.y - 10} className="lv-lbl">{n}</text></g>)}
    </svg>
    <figcaption className="muted small">{L2.diagramPick}</figcaption>
  </figure>
}

function LevelNetTool({ id, cat, onUnlock, t, lang }: { id: ToolId; cat: Catalog | null; onUnlock: () => void; t: Dict; lang: string }) {
  const L2: LnDict = lang === 'en' ? LNL.en : LNL.vi
  const lg: 'vi' | 'en' = lang === 'en' ? 'en' : 'vi'
  const free = id === 'level-free'
  // bản nháp trong trình duyệt (chỉ người dùng này thấy; không lưu máy chủ) – mở lại trang không mất số liệu đang nhập
  const DRAFT = `aito.tools.${id}.draft`
  const draft0 = useMemo(() => { try { return JSON.parse(localStorage.getItem(DRAFT) ?? 'null') as { bench: string[][]; obs: string[][]; routes: string[][] } | null } catch { return null } }, [DRAFT])
  const [bench, setBench] = useState<string[][]>(draft0?.bench ?? []); const [obsRows, setObsRows] = useState<string[][]>(draft0?.obs ?? []); const [routes, setRoutes] = useState<string[][]>(draft0?.routes ?? [])
  useEffect(() => {
    const h = window.setTimeout(() => { try { localStorage.setItem(DRAFT, JSON.stringify({ bench, obs: obsRows, routes })) } catch { /* trình duyệt chặn lưu – bỏ qua */ } }, 400)
    return () => window.clearTimeout(h)
  }, [DRAFT, bench, obsRows, routes])
  const [info, setInfo] = useState('')
  // GD-v3 6.2: mặc định theo mockup – phụ thuộc: trọng số theo chiều dài, hạn sai 20·√L (độ cao hạng IV, bằng phẳng); tự do giữ theo trạm, đo lún cấp 1
  const [name, setName] = useState(''); const [grade, setGrade] = useState(free ? 's1' : 'g4'); const [coef, setCoef] = useState(gradeCoef(free ? 's1' : 'g4', free, false)!); const [mount, setMount] = useState(false)
  const [byStation, setByStation] = useState(free); const [stab, setStab] = useState('0.9'); const [autoDatum, setAutoDatum] = useState(true); const [prevSig, setPrevSig] = useState('')
  const [hIn, setHIn] = useState<'m' | 'mm'>('m'); const [dhIn, setDhIn] = useState<'m' | 'mm'>('m')
  const [hOut, setHOut] = useState<'m' | 'mm'>('m'); const [hDec, setHDec] = useState(4); const [dhOut, setDhOut] = useState<'m' | 'mm'>('m'); const [dhDec, setDhDec] = useState(4); const [errDec, setErrDec] = useState(2)
  const [chk, setChk] = useState(true); const [autoRoutes, setAutoRoutes] = useState(true); const [sortName, setSortName] = useState(true); const [maxPts, setMaxPts] = useState('30')
  const [busy, setBusy] = useState(false); const [err, setErr] = useState<string | null>(null); const [res, setRes] = useState<any>(null) // eslint-disable-line @typescript-eslint/no-explicit-any
  const [adv, setAdv] = useState(false); const [advTab, setAdvTab] = useState<'routes' | 'diagram'>('routes')
  const [pick, setPick] = useState<string | null>(null)
  const [addOpen, setAddOpen] = useState(false); const [addP, setAddP] = useState(''); const [addH, setAddH] = useState(''); const [addErr, setAddErr] = useState('')
  const [flashBench, setFlashBench] = useState<number | null>(null)
  const [copied, setCopied] = useState<boolean | null>(null)
  const fileRef = useRef<HTMLInputElement>(null)
  const routeCols = Math.max(10, ...routes.map(r => r.length + 1))
  const pickGrade = (g: string) => { setGrade(g); const c = gradeCoef(g, byStation, mount); if (c) setCoef(c) }
  // cấp đo lún chỉ có hệ số theo trạm – sang Chiều dài thì về Tùy chọn (giữ số đang có)
  const setMode = (st: boolean) => { setByStation(st); const c = gradeCoef(grade, st, mount); if (c) setCoef(c); else if (grade !== 'custom') setGrade('custom') }
  const setTerrain = (m: boolean) => { setMount(m); const c = gradeCoef(grade, byStation, m); if (c) setCoef(c) }
  const sample = () => {
    const s = sampleLn(free)
    setBench(s.bench); setObsRows(s.obs.map(r => r.slice(0, 4))); setRoutes([]); setMode(true); setHIn('m'); setDhIn('m'); setRes(null); setErr(null)
    setName(free ? 'LƯỚI QUAN TRẮC LÚN – CHU KỲ 2 (MẪU)' : 'LƯỚI KHỐNG CHẾ ĐỘ CAO (MẪU)')
    // mẫu = lưới trong báo cáo đối chiếu (chỉ tiêu khép 0,3√n / 2√n của báo cáo) – giữ đúng số của mẫu nên để Tùy chọn
    if (free) { setGrade('custom'); setCoef('0.3'); setStab('0.9') } else { setGrade('custom'); setCoef('2') }
  }
  /** Kiểm tra ngay khi nhập: lỗi theo ô (tô đỏ + lý do) và tóm tắt lưới (liên thông, điểm treo, số trị đo thừa). */
  const parsed = useMemo(() => {
    const ib = new Map<string, string>(), io = new Map<string, string>(), ir = new Map<string, string>()
    const filled = (r: string[]) => r.some(v => (v ?? '').trim() !== '')
    const o = obsRows.map((r, i) => ({ i, f: (r[0] ?? '').trim(), to: (r[1] ?? '').trim(), dh: toNum(r[2] ?? ''), w: toNum(r[3] ?? ''), raw: r.slice(0, 4) })).filter(x => filled(x.raw))
    const names = new Set<string>(); const deg = new Map<string, number>(); const pairs = new Map<string, number>()
    for (const x of o) {
      if (!x.f) io.set(`${x.i}-0`, L2.iName)
      if (!x.to) io.set(`${x.i}-1`, L2.iName)
      if (x.f && x.f === x.to) io.set(`${x.i}-1`, L2.iSame)
      if (!Number.isFinite(x.dh)) io.set(`${x.i}-2`, L2.iNum)
      if (!(x.w > 0)) io.set(`${x.i}-3`, L2.iW)
      else if (byStation && !Number.isInteger(x.w)) io.set(`${x.i}-3`, L2.iWInt)
      if (x.f && x.to && x.f !== x.to) {
        names.add(x.f); names.add(x.to); deg.set(x.f, (deg.get(x.f) ?? 0) + 1); deg.set(x.to, (deg.get(x.to) ?? 0) + 1)
        const k = x.f < x.to ? x.f + '|' + x.to : x.to + '|' + x.f
        if (pairs.has(k)) io.set(`${x.i}-0`, io.get(`${x.i}-0`) ?? L2.iDupObs); else pairs.set(k, x.i)
      }
    }
    const b = bench.map((r, i) => ({ i, p: (r[0] ?? '').trim(), h: toNum(r[1] ?? ''), raw: r })).filter(x => filled(x.raw))
    const seen = new Set<string>()
    for (const x of b) {
      if (!x.p) ib.set(`${x.i}-0`, L2.iName)
      else if (seen.has(x.p)) ib.set(`${x.i}-0`, L2.iDup)
      else if (names.size > 0 && !names.has(x.p)) ib.set(`${x.i}-0`, L2.iNotObs)
      if (x.p) seen.add(x.p)
      if (!Number.isFinite(x.h)) ib.set(`${x.i}-1`, L2.iNum)
    }
    routes.forEach((r, i) => r.forEach((v, j) => {
      const p = (v ?? '').trim(); if (!p) return
      if (names.size > 0 && !names.has(p)) { ir.set(`${i}-${j}`, L2.iNoNet); return }
      const prev = (r[j - 1] ?? '').trim()
      if (j > 0 && prev && names.has(prev) && !pairs.has(prev < p ? prev + '|' + p : p + '|' + prev)) ir.set(`${i}-${j}`, L2.iNoLink(prev, p))
    }))
    // liên thông (hợp nhất – tìm)
    const parent = new Map<string, string>(); const find = (x: string): string => { const p = parent.get(x) ?? x; if (p === x) return x; const r = find(p); parent.set(x, r); return r }
    for (const k of pairs.keys()) { const [a, c] = k.split('|'); parent.set(find(a), find(c)) }
    const comps = new Set([...names].map(find)).size
    const benchNames = new Set(b.filter(x => x.p).map(x => x.p))
    const hanging = [...deg.entries()].filter(([n, d]) => d === 1 && !benchNames.has(n)).map(([n]) => n).sort()
    const unknown = free ? Math.max(0, names.size - 1) : [...names].filter(n => !benchNames.has(n)).length
    const okObs = o.filter(x => x.f && x.to && x.f !== x.to && Number.isFinite(x.dh) && x.w > 0)
    const okBench = b.filter(x => x.p && Number.isFinite(x.h))
    const dhs = okObs.map(x => Math.abs(x.dh)).sort((p, q) => p - q); const med = dhs.length ? dhs[Math.floor(dhs.length / 2)] : 0
    const ws = okObs.map(x => x.w)
    const badRows = [...new Set([...io.keys()].map(k => Number(k.split('-')[0]) + 1))].sort((p, q) => p - q)
    return {
      ib, io, ir, names: [...names].sort(), comps, hanging, unknown, redundancy: okObs.length - unknown, badRows,
      benchMissing: [...benchNames].filter(n => names.size > 0 && !names.has(n)),
      bench: okBench, obs: okObs, errorCount: ib.size + io.size + [...ir.values()].length,
      hintDh: dhs.length >= 3 ? (dhIn === 'm' && med > 20 ? 'mm' : dhIn === 'mm' && med < 0.05 ? 'm' : '') : '',
      hintW: ws.length >= 3 ? (byStation && ws.some(w => !Number.isInteger(w)) ? 'len' : !byStation && ws.every(w => Number.isInteger(w) && w <= 50) ? 'st' : '') : '',
    }
  }, [bench, obsRows, routes, L2, byStation, dhIn, free])
  const benchCols: ColSpec[] = [
    { key: 'p', label: L2.pt, kind: 'text', aliases: /(ten )?diem|^moc|point|^name|^ma /}, { key: 'h', label: `${L2.h} (${hIn})`, kind: 'num', aliases: /do cao|^h\b|^h ?\(|height|cao do|^h$/ },
    { key: 'n', label: L2.note, kind: 'text', aliases: /ghi chu|note/ }]
  // GD-v3 6.2: bảng «Chênh cao đo» đúng cột mockup # · Từ · Đến · Δh (m) · L (km) · v (mm) – v là cột chỉ đọc điền sau khi bình sai
  const obsCols: ColSpec[] = [
    { key: 'f', label: L2.colFrom, kind: 'text', aliases: /diem (dau|truoc)|^tu\b|from|^diem 1$|start/ }, { key: 't', label: L2.colTo, kind: 'text', aliases: /diem (cuoi|sau)|^den\b|^to\b|^diem 2$|end/ },
    { key: 'dh', label: `Δh (${dhIn})`, kind: 'num', aliases: /tri do|chenh cao|^dh|^δh|delta|observed|height diff/ },
    { key: 'w', label: byStation ? L2.colN : 'L (km)', kind: 'num', aliases: /tram|chieu dai|^n\b|\(n\)|length|^l\b|^l ?\(|km|station|dist/ }]
  const routeColsSpec: ColSpec[] = Array.from({ length: routeCols }, (_, k) => ({ key: 'p' + k, label: L2.ptk(k + 1), kind: 'text' as const }))
  /** Tệp Excel nhiều trang: trang có tên giống bảng nào thì vào bảng đó (tệp mẫu: «Chênh cao đo» + «Điểm gốc»). */
  const onWorkbook = (sheets: SheetData[]) => {
    const put = (re: RegExp) => sheets.find(x => re.test(fold(x.name)))
    const sb = put(/do cao goc|diem goc|moc|bench|reference/), so = put(/chenh cao|so lieu do|tri do|observ|height diff/), sr = put(/tuyen|route|khep/)
    if (!sb && !so && !sr) return false
    let n = 0
    const toRows = (cells: string[][], cs: ColSpec[], auto = false) => { n++; return auto ? cells : mapCells(cells, cs).rows }
    if (sb) setBench(toRows(sb.cells, benchCols)); if (so) setObsRows(toRows(so.cells, obsCols)); if (sr) setRoutes(toRows(sr.cells, routeColsSpec, true))
    setInfo(L2.wb(n)); setRes(null)
    return true
  }
  /** «Dán từ Excel» (19): đọc bộ nhớ tạm → nhận cột theo tiêu đề / vị trí → thay bảng; ô sai tô đỏ, dòng lỗi liệt kê dưới bảng. */
  const pasteText = (text: string) => {
    const r = smartPaste(text, obsCols)
    if (r.rows.length === 0) { setInfo(L2.pasteNone); return }
    setObsRows(r.rows); setRes(null); setInfo(L2.pasted(r.rows.length, r.skipped))
  }
  const pasteXl = async () => { try { pasteText(await navigator.clipboard.readText()) } catch { setInfo(L2.clipErr) } }
  const importFile = async (f: File) => {
    try {
      if (/\.xlsx$/i.test(f.name)) {
        const sheets = (await readXlsx(f)).filter(s => s.cells.length > 0)
        if (sheets.length === 0) throw new Error('empty')
        if (sheets.length > 1 && onWorkbook(sheets)) return
        const pickS = sheets.find(s => /chenh cao|so lieu do|tri do|observ/.test(fold(s.name))) ?? sheets[0]
        const rows = mapCells(pickS.cells, obsCols).rows; setObsRows(rows); setRes(null); setInfo(L2.pasted(rows.length, 0))
      } else pasteText(await readTextFile(f))
    } catch { setInfo(L2.fileErr) }
  }
  /** «Mở tệp mẫu» (20): tệp .xlsx thật, hai trang (Chênh cao đo · Điểm gốc) – nhập lại được bằng kéo thả / Nhập tệp. */
  const openTpl = () => {
    const blob = new Blob([taoXlsx(mauLuoiDoCao(lg)) as BlobPart], { type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' })
    const u = URL.createObjectURL(blob); const a = document.createElement('a'); a.href = u; a.download = lg === 'en' ? 'levelling-network-template.xlsx' : 'mau-binh-sai-luoi-do-cao.xlsx'; a.click(); setTimeout(() => URL.revokeObjectURL(u), 3000)
  }
  /** «Thêm điểm gốc» (27): tên + H; chip có nút bỏ. */
  const addBench = () => {
    const d = docDiemGoc(addP, addH)
    if (!d) { setAddErr(L2.badBench); return }
    setBench([...bench.filter(r => (r[0] ?? '').trim() !== '' || (r[1] ?? '').trim() !== ''), [d.p, String(d.h), '']]); setRes(null)
    setAddP(''); setAddH(''); setAddErr(''); setAddOpen(false)
  }
  const removeBench = (i: number) => { setBench(bench.filter((_, k) => k !== i)); setRes(null) }
  // dữ liệu sơ đồ lưới PDF (Tùy chọn nâng cao): lấy thẳng từ hai bảng hiện có (không nhập lại)
  const ldPoints = useMemo<LdPointIn[]>(() => parsed.bench.map(x => ({ id: x.p, code: x.p, fixed: true, h: hIn === 'mm' ? x.h / 1000 : x.h })), [parsed.bench, hIn])
  const ldEdges = useMemo<LdEdgeIn[]>(() => parsed.obs.map((x, i) => ({ id: `d${i + 1}`, from: x.f, to: x.to, deltaH: dhIn === 'mm' ? x.dh / 1000 : x.dh,
    stations: byStation ? x.w : null, lengthM: byStation ? null : x.w * 1000 })), [parsed.obs, dhIn, byStation])
  const body = (accept = accepted) => ({
    acceptPartial: accept, name, grade: GRADES.some(g => g.key === grade) ? `${L2[grade as GradeKey]} (${byStation ? 'TCVN 9364:2012' : `QCVN 11:2008/BTNMT, ${(mount ? L2.mount : L2.flat).toLowerCase()}`})` : null, byStation, closureCoef: num(coef), stabilityMm: num(stab), autoDatum, autoRoutes, maxRoutePoints: Math.round(num(maxPts) || 30),
    prevSigmaMm: free ? docSaiSoTruoc(prevSig) : null, // TL-13
    checkInvalid: chk, preferForward: true, hUnit: hIn, dhUnit: dhIn, resHUnit: hOut, resHDec: hDec, resDhUnit: dhOut, resDhDec: dhDec, resErrDec: errDec,
    benchmarks: parsed.bench.map(x => ({ point: x.p, h: x.h })), observations: parsed.obs.map(x => ({ from: x.f, to: x.to, dh: x.dh, ...(byStation ? { stations: x.w } : { lengthKm: x.w }) })), // KT3
    routes: routes.map(r => r.map(x => x.trim()).filter(Boolean)).filter(r => r.length >= 2),
  })
  // ---- kiểm tra trước bình sai (03/12/2026, quy tắc «lưới hở vẫn bình sai»): máy chủ trả phần không đạt + vị trí → hỏi người dùng bình sai phần đạt hay quay lại sửa
  const [screen, setScreen] = useState<NetScreen | null>(null); const [showCheck, setShowCheck] = useState(false)
  const [accepted, setAccepted] = useState(false)
  const [jump, setJump] = useState<{ tab: string; r: number; c: number; n: number } | null>(null)
  useEffect(() => { setAccepted(false); setScreen(null); setShowCheck(false) }, [bench, obsRows])
  const rowOf = (ref: NetRef) => ref.table === 'obs' ? (parsed.obs[ref.row] ? { tab: 'obs', label: L2.tabObs, row: parsed.obs[ref.row].i } : null)
    : ref.table === 'bench' ? (parsed.bench[ref.row] ? { tab: 'bench', label: L2.tabBench, row: parsed.bench[ref.row].i } : null) : null
  const marks = useMemo(() => issueCells(screen, rowOf), [screen]) // eslint-disable-line react-hooks/exhaustive-deps
  const merge = (a: Map<string, string>, b?: Map<string, string>) => b ? new Map([...b, ...a]) : a
  const goto = (tb: string, r: number) => {
    if (tb === 'bench') { setFlashBench(r); window.setTimeout(() => setFlashBench(null), 2500); return }
    setJump({ tab: tb, r, c: 0, n: Date.now() })
  }
  const solve = async (accept = accepted) => {
    if (parsed.obs.length === 0) { setErr(L2.noObs); return }
    if (parsed.bench.length === 0) { setErr(L2.noBench); setAddOpen(true); return }
    setBusy(true); setErr(null)
    try { setRes(await post(`/${id}`, body(accept))); setShowCheck(false) }
    catch (e) {
      setRes(null)
      const sc = (e as Error & { screen?: NetScreen }).screen
      if (sc) { setScreen(sc); setShowCheck(true) } else setErr(e instanceof Error ? e.message : String(e))
    } finally { setBusy(false) }
  }
  const exp = async (fmt: string) => {
    if (fmt !== 'pdf' && !cat?.tier.office) { onUnlock(); return }
    setBusy(true); setErr(null)
    try { await download(id, fmt, body()) } catch (e) { setErr(e instanceof Error ? e.message : String(e)) } finally { setBusy(false) }
  }
  const first = useRef(true)
  useEffect(() => { if (first.current) { first.current = false; return } if (res != null) void solve() }, [lang]) // eslint-disable-line react-hooks/exhaustive-deps
  const fmtH = (m: number) => hOut === 'mm' ? soTheo(m * 1000, hDec, lg) : soTheo(m, hDec, lg)
  const fmtD = (m: number) => dhOut === 'mm' ? soTheo(m * 1000, dhDec, lg) : soTheo(m, dhDec, lg)
  const e2 = (v: number) => soTheo(v, errDec, lg)
  const radio = <T extends string>(v: T, cur: T, set: (x: T) => void, label: string) =>
    <label className="ln-radio"><input type="radio" checked={v === cur} onChange={() => set(v)} />{label}</label>
  /* eslint-disable @typescript-eslint/no-explicit-any -- kết quả máy chủ hiển thị trực tiếp */
  const tix = testIndex(res?.tests)   // kiểm định Baarda theo dòng – tô đỏ số hiệu chỉnh
  const pts = res ? (sortName ? [...res.points] : res.points).filter((p: any) => !p.benchmark) : []
  const vMap = useMemo(() => vTheoDong(res?.residuals as SoHieuChinh[] | undefined, parsed.obs), [res, parsed.obs])
  const hl = useMemo(() => triDoLienQuan(pick, parsed.obs), [pick, parsed.obs])
  const loop = ketLuanTuyen(res?.routes)
  const locked = !cat?.tier.office
  const fixedSet = useMemo(() => new Set(parsed.bench.map(x => x.p)), [parsed.bench])
  const copyRes = async () => {
    try { await navigator.clipboard.writeText(ketQuaTsv(pts, [L2.ptCol, L2.hAdj, L2.mH], hDec, errDec)); setCopied(true) } catch { setCopied(false) }
    window.setTimeout(() => setCopied(null), 2000)
  }
  const benchList = bench.map((r, i) => ({ i, p: (r[0] ?? '').trim(), h: toNum(r[1] ?? '') })).filter(x => x.p !== '' || Number.isFinite(x.h))
  return <div className="tl-tool lv">
    <div className="lv-grid">
      <section className="lv-left">
        <div className="tl-panel lv-card">
          <div className="lv-head"><h3>{L2.obsTitle}</h3><span className="grow" />
            <button type="button" onClick={() => void pasteXl()}><Icon name="ClipboardPaste" />{L2.pasteXl}</button>
            <button type="button" onClick={openTpl}><Icon name="FileSpreadsheet" />{L2.tplOpen}</button></div>
          {(parsed.hintDh || parsed.hintW) && <div className="ln-hints">
            {parsed.hintDh === 'mm' && <span><Icon name="Info" size={14} />{L2.hintMm} <button type="button" className="small" onClick={() => setDhIn('mm')}>{L2.toMm}</button></span>}
            {parsed.hintDh === 'm' && <span><Icon name="Info" size={14} />{L2.hintM} <button type="button" className="small" onClick={() => setDhIn('m')}>{L2.toM}</button></span>}
            {parsed.hintW === 'len' && <span><Icon name="Info" size={14} />{L2.hintLen} <button type="button" className="small" onClick={() => setMode(false)}>{L2.toLen}</button></span>}
            {parsed.hintW === 'st' && <span><Icon name="Info" size={14} />{L2.hintSt} <button type="button" className="small" onClick={() => setMode(true)}>{L2.toSt}</button></span>}
          </div>}
          {info && <div className="sg-info" role="status">{info}</div>}
          <SheetGrid id="o" bar={false} lang={lang} cols={obsCols} rows={obsRows} setRows={r => { setObsRows(r); setRes(null) }} issues={merge(parsed.io, marks.get('obs'))} suggest={parsed.names} minRows={8}
            jumpTo={jump?.tab === 'obs' ? jump : undefined} hlRows={hl} preview={{ label: L2.colV, value: r => vMap.has(r) ? soTheo(vMap.get(r)!, 1, lg) : '' }}
            example={[['A', 'P1', '0.5135', '1.2'], ['P1', 'P2', '0.7298', '0.8']]} sheetHint={/chenh cao|so lieu do|tri do|observ/} onWorkbook={onWorkbook} />
          {parsed.names.length > 0 && <div className="ln-summary">
            <span>{L2.sumPts(parsed.names.length)}</span><span>{L2.sumObs(parsed.obs.length)}</span><span>{L2.sumNew(parsed.unknown)}</span>
            <span className={parsed.redundancy > 0 ? '' : 'bad'}>{L2.sumRed(parsed.redundancy)}</span>
            <span className={parsed.comps <= 1 ? 'ok' : 'warn'}>{parsed.comps <= 1 ? L2.connOk : L2.connBad(parsed.comps)}</span>
            {parsed.hanging.length > 0 && <span className="warn">{L2.hang(parsed.hanging.slice(0, 8).join(', ') + (parsed.hanging.length > 8 ? '…' : ''))}</span>}
            {parsed.benchMissing.length > 0 && <span className="bad">{L2.benchMissing(parsed.benchMissing.join(', '))}</span>}
            {parsed.badRows.length > 0 && <span className="bad">{L2.badRows(parsed.badRows.slice(0, 12).join(', ') + (parsed.badRows.length > 12 ? '…' : ''))}</span>}
          </div>}
        </div>
        <div className="lv-params">
          <h3>{free ? L2.benchTitleFree : L2.benchTitle}</h3>
          <div className="lv-chips">
            {benchList.map(x => { const bad = parsed.ib.get(`${x.i}-0`) ?? parsed.ib.get(`${x.i}-1`) ?? marks.get('bench')?.get(`${x.i}-0`)
              return <span key={x.i} className={'lv-chip' + (bad ? ' bad' : '') + (flashBench === x.i ? ' flash' : '')} title={bad}>
                <b>{x.p || '?'}</b> · {Number.isFinite(x.h) ? (hIn === 'mm' ? `${soTheo(x.h, 1, lg)} mm` : `${soTheo(x.h, 4, lg)} m`) : '?'}
                <button type="button" className="lv-chip-x" aria-label={L2.removeBench} title={L2.removeBench} onClick={() => removeBench(x.i)}><Icon name="X" size={14} /></button></span> })}
            {!addOpen ? <button type="button" className="lv-add" onClick={() => setAddOpen(true)}><Icon name="Plus" />{free ? L2.addBenchFree : L2.addBench}</button>
              : <form className="lv-addform" onSubmit={e => { e.preventDefault(); addBench() }}>
                <input value={addP} onChange={e => setAddP(e.target.value)} placeholder={L2.benchName} aria-label={L2.benchName} list="dl-o" autoFocus />
                <input className="num" value={addH} onChange={e => setAddH(e.target.value)} placeholder={`H (${hIn})`} aria-label={`H (${hIn})`} inputMode="decimal" />
                <button type="submit" className="primary">{L2.add}</button><button type="button" onClick={() => { setAddOpen(false); setAddErr('') }}>{L2.cancel}</button>
                {addErr && <span className="err-text small">{addErr}</span>}</form>}
          </div>
          <div className="lv-row2">
            <label>{L2.weight}<select value={byStation ? 'n' : 'l'} onChange={e => setMode(e.target.value === 'n')}><option value="l">{L2.wLen}</option><option value="n">{L2.wSt}</option></select></label>
            <label>{L2.tol}<span className="lv-unit"><input className="num" value={coef} onChange={e => { setCoef(e.target.value); setGrade('custom') }} inputMode="decimal" aria-label={L2.tol} />{byStation ? '·√n mm' : '·√L mm'}</span></label>
            {free && <label>{L2.stab}<span className="lv-unit"><input className="num" value={stab} onChange={e => setStab(e.target.value)} inputMode="decimal" aria-label={L2.stab} />mm</span></label>}
            {free && <label title={L2.prevSigTip}>{L2.prevSig}<span className="lv-unit"><input className="num" value={prevSig} onChange={e => { setPrevSig(e.target.value); setRes(null) }} inputMode="decimal" aria-label={L2.prevSig} placeholder={L2.prevSigPh} />mm</span></label>}
          </div>
          {free && <div className="lv-row2 lv-free">
            <label className="check"><input type="checkbox" checked={autoDatum} onChange={e => setAutoDatum(e.target.checked)} />{L2.autoDatum}</label>
            <select value="" onChange={e => { if (e.target.value) setStab(sOfClass(+e.target.value).toFixed(1)) }} aria-label={L2.fromClass}>
              <option value="">{L2.fromClass}…</option>{[1, 2, 3].map(c => <option key={c} value={c}>{L2.cls(c, sOfClass(c).toFixed(1))}</option>)}</select>
          </div>}
          <div className="lv-solve"><button type="button" className="primary" disabled={busy || parsed.obs.length === 0} onClick={() => void solve()}><Icon name="Play" />{busy ? L2.solving : L2.solve}</button>
            <span className="muted small">{t.rows(parsed.obs.length)}</span></div>
          {screen && showCheck && <NetCheck lang={lang} screen={screen} rowOf={rowOf} busy={busy} onGoto={goto}
            onAccept={() => { setAccepted(true); void solve(true) }} onBack={() => { setShowCheck(false); const f = screen.issues[0]?.refs.map(rowOf).find(Boolean); if (f) goto(f.tab, f.row) }} />}
          {screen && !showCheck && !res && <div className="alert warn">{L2.checkPending(screen.issues.length)} <button type="button" className="small" onClick={() => setShowCheck(true)}>{L2.checkOpen}</button></div>}
          {err && <div className="alert err">{err}</div>}
          <details className="lv-adv" open={adv} onToggle={e => setAdv((e.currentTarget as HTMLDetailsElement).open)}>
            <summary>{L2.adv}</summary>
            {adv && <div className="lv-adv-body">
              <div className="lv-row2">
                <label>{L2.grade}<select value={grade} onChange={e => pickGrade(e.target.value)}>{GRADES.map(g => <option key={g.key} value={g.key} disabled={!byStation && g.flat == null}>{L2[g.key]}</option>)}<option value="custom">{L2.custom}</option></select></label>
                {!byStation && <label>{L2.terrain}<select value={mount ? 'm' : 'f'} onChange={e => setTerrain(e.target.value === 'm')}><option value="f">{L2.flat}</option><option value="m">{L2.mount}</option></select></label>}
                <label className="lv-wide">{L2.project}<input value={name} onChange={e => setName(e.target.value)} placeholder={L2.projectPh} maxLength={120} /></label>
              </div>
              <div className="lv-row2 ln-side">
                <fieldset><legend>{L2.inUnits}</legend>
                  <div className="ln-row"><span>{L2.hIn}</span>{radio('m', hIn, setHIn, 'm')}{radio('mm', hIn, setHIn, 'mm')}</div>
                  <div className="ln-row"><span>{L2.dhIn}</span>{radio('m', dhIn, setDhIn, 'm')}{radio('mm', dhIn, setDhIn, 'mm')}</div></fieldset>
                <fieldset><legend>{L2.outFmt}</legend>
                  <div className="ln-row"><span>{L2.hOut}</span>{radio('m', hOut, setHOut, 'm')}{radio('mm', hOut, setHOut, 'mm')}<select value={hDec} onChange={e => setHDec(+e.target.value)} aria-label={L2.hOut}>{[2, 3, 4, 5].map(d => <option key={d} value={d}>{(0).toFixed(d)}</option>)}</select></div>
                  <div className="ln-row"><span>{L2.dhOut}</span>{radio('m', dhOut, setDhOut, 'm')}{radio('mm', dhOut, setDhOut, 'mm')}<select value={dhDec} onChange={e => setDhDec(+e.target.value)} aria-label={L2.dhOut}>{[2, 3, 4, 5].map(d => <option key={d} value={d}>{(0).toFixed(d)}</option>)}</select></div>
                  <div className="ln-row"><span>{L2.errOut}</span><b>mm</b><select value={errDec} onChange={e => setErrDec(+e.target.value)} aria-label={L2.errOut}>{[1, 2, 3].map(d => <option key={d} value={d}>{(0).toFixed(d)}</option>)}</select></div></fieldset>
                <div className="lv-checks">
                  <label className="check"><input type="checkbox" checked={chk} onChange={e => setChk(e.target.checked)} />{L2.chkInvalid}</label>
                  <label className="check"><input type="checkbox" checked={autoRoutes} onChange={e => setAutoRoutes(e.target.checked)} />{L2.autoRoutes}</label>
                  <label className="check"><input type="checkbox" checked={sortName} onChange={e => setSortName(e.target.checked)} />{L2.sortName}</label>
                  <label className="ln-inline">{L2.maxPts}<input className="num" value={maxPts} onChange={e => setMaxPts(e.target.value)} inputMode="numeric" /></label>
                </div>
              </div>
              <div className="lv-row2">
                <button type="button" onClick={() => fileRef.current?.click()}><Icon name="Folder" />{L2.importFile}</button>
                <input ref={fileRef} type="file" accept=".xlsx,.csv,.txt,.tsv" hidden onChange={e => { const f = e.target.files?.[0]; if (f) void importFile(f); e.target.value = '' }} />
                <button type="button" onClick={sample}>{L2.sample}</button>
              </div>
              <div className="ln-tabs" role="tablist">{([['routes', L2.tabRoutes], ['diagram', L2.tabDiagramPdf]] as const).map(([k, label]) =>
                <button key={k} type="button" role="tab" aria-selected={advTab === k} className={advTab === k ? 'on' : ''} onClick={() => setAdvTab(k)}>{label}
                  {k === 'routes' && parsed.ir.size > 0 && <span className="ln-bad" title={L2.errCells(parsed.ir.size)}>!</span>}</button>)}</div>
              <p className="muted small">{advTab === 'routes' ? L2.routesHint : L2.diagramHint}</p>
              {advTab === 'routes' && <SheetGrid id="r" lang={lang} cols={routeColsSpec} rows={routes} setRows={r => { setRoutes(r); setRes(null) }} issues={parsed.ir} suggest={parsed.names} autoWidth minRows={5}
                example={[['A', 'P1', 'P2', 'A'], ['A', 'P1', 'D']]} sheetHint={/tuyen|route|khep/} onWorkbook={onWorkbook} />}
              {advTab === 'diagram' && <LevelDiagram lang={lg} title={name.trim() ? name.trim() : L2.diagramTitle} points={ldPoints} edges={ldEdges} byStation={byStation} />}
            </div>}
          </details>
          <p className="muted small">{L2.draft}</p>
        </div>
      </section>
      <section className="lv-right">
        <div className="lv-kpis">
          <div className="lv-kpi"><span>{L2.moK(donViMo(res ? res.byStation : byStation, lg))}</span><b>{res ? e2(res.mo) : '—'}</b></div>
          <div className="lv-kpi"><span>{L2.dofK}</span><b>{res ? String(res.dof) : '—'}</b></div>
          <div className={'lv-kpi' + (loop ? (loop.ok ? ' ok' : ' err') : '')}><span>{L2.loopK}</span><b>{loop ? (loop.ok ? L2.passK : L2.failK) : '—'}</b>
            {loop && <small>{L2.loopsOf(loop.dat, loop.tong)}</small>}</div>
        </div>
        <div className="tl-panel lv-diagram"><LvDiagram names={parsed.names} obs={parsed.obs} fixed={fixedSet} pick={pick} onPick={setPick} hl={hl} L2={L2} /></div>
        <div className="tl-panel lv-res">
          <table className="grid small"><thead><tr><th>{L2.ptCol}</th><th className="num">{hOut === 'mm' ? L2.hAdjMm : L2.hAdj}</th><th className="num">{L2.mH}</th></tr></thead>
            <tbody>{pts.length === 0 ? <tr><td colSpan={3} className="muted">{L2.resEmpty}</td></tr>
              : pts.map((p: any) => <tr key={p.point} className={pick === p.point ? 'on' : ''} onClick={() => setPick(pick === p.point ? null : p.point)}><td className="mono"><b>{p.point}</b></td><td className="num mono">{fmtH(p.hm)}</td><td className="num">{e2(p.sigmaMm)}</td></tr>)}</tbody></table>
        </div>
        <div className="lv-actions">
          <button type="button" className="primary" disabled={busy || !res} onClick={() => void exp('docx')} title={locked ? t.locked : undefined}><Icon name="Download" />{L2.word}</button>
          <button type="button" disabled={busy || !res} onClick={() => void exp('pdf')}><Icon name="Download" />PDF</button>
          <button type="button" disabled={!res || pts.length === 0} onClick={() => void copyRes()}><Icon name="Copy" />{copied === true ? L2.copied : copied === false ? L2.copyFail : L2.copy}</button>
        </div>
        {res?.free && <div className="tl-panel"><h4>{L2.stabT}</h4>
          <div className="scroll"><table className="grid small"><thead><tr><th>{L2.stt}</th><th>{L2.pt}</th><th className="num">{L2.h} ({hOut})</th><th className="num">{L2.dev}</th><th className="num">{L2.sigma}</th><th>{L2.result}</th>
              <th className="num">{L2.sigDev}</th><th className="num">{L2.tf}</th><th>{L2.fTest}</th></tr></thead>
            <tbody>{res.stability.map((s: any, i: number) => <tr key={s.point}><td>{i + 1}</td><td className="mono">{s.point}</td><td className="num mono">{fmtH(s.hm)}</td>
              <td className="num"><b>{soTheo(s.devMm, 2, lg)}</b></td><td className="num">{e2(s.sigmaMm)}</td>
              <td><span className={'tag ' + (s.code === 'STABLE' ? 'ok' : s.code === 'UNRESOLVED' ? 'warn' : 'err')}>{s.status}</span></td>
              <td className="num">{s.sigmaDevMm == null ? '—' : e2(s.sigmaDevMm)}</td><td className="num">{tTrenF(s.t, s.fCrit, lg)}</td>
              <td>{s.moved == null ? '—' : <span className={'tag ' + (s.moved ? 'err' : 'ok')}>{s.moved ? L2.moved : L2.notMoved}</span>}</td></tr>)}</tbody></table></div>
          <p className="muted small">{L2.smax(soTheo(res.stabilityMm, 2, lg))}</p>
          <p className="muted small">{L2.fNote}</p>
          {res.steps.length > 0 && <ol className="tl-steps">{res.steps.map((s: string) => <li key={s}>{s}</li>)}</ol>}</div>}
        {res && <details className="tl-panel lv-detail"><summary>{L2.detail}</summary>
          <div className="lv-detail-bar"><span className="muted small">{t.export}</span>
            <button type="button" className="small" disabled={busy} onClick={() => void exp('xlsx')} title={locked ? t.locked : undefined}><Icon name="Download" size={14} />Excel</button></div>
          <div className="tl-kpis">
            {res.maxH && <div className="tl-kpi"><span>{L2.maxH}</span><b>{e2(res.maxH.sigmaMm)} mm · {res.maxH.point}</b></div>}
            {res.minH && <div className="tl-kpi"><span>{L2.minH}</span><b>{e2(res.minH.sigmaMm)} mm · {res.minH.point}</b></div>}
            {res.free && <div className={'tl-kpi ' + (res.unstable > 0 ? 'err' : 'ok')}><span>{L2.stable}</span><b>{res.stable} / {res.unstable}</b></div>}
            {res.global && <div className={'tl-kpi ' + (res.global.ok ? 'ok' : 'err')}><span>{L2.chi2}</span><b>{res.global.ok ? L2.passK : L2.failK}</b></div>}
          </div>
          <h4>{L2.obsT}</h4>
          <div className="scroll"><table className="grid small"><thead><tr><th>{L2.stt}</th><th>{L2.p1}</th><th>{L2.p2}</th><th className="num">{L2.obsV} ({dhOut})</th><th className="num">{L2.shc} ({dhOut})</th>
            <th className="num">{L2.adj} ({dhOut})</th><th className="num">{L2.sstp}</th><th className="num">{res.byStation ? L2.nSt : L2.lenKm}</th></tr></thead>
            <tbody>{res.residuals.map((x: any) => <tr key={x.index}><td>{x.index}</td><td className="mono">{x.from}</td><td className="mono">{x.to}</td><td className="num mono">{fmtD(x.dhM)}</td>
              <td className={vClass(tix.get(`DH:${x.index}`))}>{fmtD(x.vm)}</td><td className="num mono">{fmtD(x.adjM)}</td><td className="num">{e2(x.sigmaMm)}</td><td className="num">{x.weight}</td></tr>)}</tbody></table></div>
          <NetTests lang={lang} global={res.global} tests={res.tests} dof={res.dof} />
          {giaThietS0(res.sigmaPrioriMm, res.byStation, lg) && <p className="muted small">{giaThietS0(res.sigmaPrioriMm, res.byStation, lg)}</p>}
          {res.routes.length > 0 && <><h4>{L2.routesT}{res.routesGenerated ? ` · ${L2.generated}` : ''}</h4>
            <div className="scroll"><table className="grid small"><thead><tr><th>{L2.route}</th><th /><th className="num">{L2.segs}</th><th className="num">{res.byStation ? L2.sumW : L2.sumL}</th>
              <th className="num">{L2.wh}</th><th className="num">{L2.whgh}</th><th /></tr></thead>
              <tbody>{res.routes.map((x: any) => <tr key={x.index} className={x.ok ? '' : 'tl-bad'}><td>{x.index}</td><td className="mono small ln-route">{x.points.join(' → ')}
                {x.suspects.length > 0 && <div className="err-text">{L2.check}: {x.suspects.join('; ')}</div>}{x.note && <div className="muted">{x.note}</div>}</td>
                <td className="num">{x.segments}</td><td className="num">{res.byStation ? Math.round(x.sumWeight) : soTheo(x.sumWeight, 3, lg)}</td>
                <td className="num"><b>{x.whMm == null ? '—' : soTheo(x.whMm, 2, lg)}</b></td><td className="num">{x.kind === 'COMPARE' ? '—' : `±${soTheo(x.limitMm, 2, lg)}`}</td>
                <td>{x.whMm == null ? null : x.kind === 'COMPARE' ? <span className="tag" title={L2.cmpTip}>{L2.cmp}</span>
                  : <span className={'tag ' + (x.ok ? 'ok' : 'err')}>{x.ok ? L2.ok : L2.over}</span>}</td></tr>)}</tbody></table></div></>}
          {res.warnings.length > 0 && <div className="tl-notes"><h4>{L2.warnT}</h4><ul>{res.warnings.map((w: string) => <li key={w}>{w}</li>)}</ul></div>}
        </details>}
        <p className="tl-expert"><Icon name="TriangleAlert" size={14} />{t.expert}</p>
      </section>
    </div>
  </div>
  /* eslint-enable @typescript-eslint/no-explicit-any */
}

// ---------------------------------------------------------------- một công cụ
/** HST và lún nền đắp (Asaoka): cùng giao diện với các module khác (29/11/2026) – bảng nhập kiểu Excel, bảng tham số, kết quả hai cột. */
function ToolView({ id, cat, onUnlock, t, lang }: { id: ToolId; cat: Catalog | null; onUnlock: () => void; t: Dict; lang: string }) {
  const [rows, setRows] = useState<string[][]>([])
  const [name, setName] = useState(''); const [unit, setUnit] = useState('mm')
  const [hdeg, setHdeg] = useState(4); const [harm, setHarm] = useState(2); const [tlin, setTlin] = useState(true); const [tlog, setTlog] = useState(true)
  const [start, setStart] = useState(''); const [hdr, setHdr] = useState(''); const [step, setStep] = useState('0'); const [asaFrom, setAsaFrom] = useState(''); const [hypFrom, setHypFrom] = useState(''); const [hypTo, setHypTo] = useState(''); const [resample, setResample] = useState(false)
  const [busy, setBusy] = useState(false); const [err, setErr] = useState<string | null>(null)
  const [res, setRes] = useState<unknown>(null); const [usedRows, setUsedRows] = useState<(string | number)[][]>([])
  const [dateMode, setDateMode] = useState<DateMode>('auto')
  const dateCells = useMemo(() => rows.map(r => r[0] ?? ''), [rows])
  const det = useMemo(() => resolveOrder(dateMode, dateCells), [dateMode, dateCells])
  const cols: ColSpec[] = useMemo(() => {
    const heads = (t.cols[id] ?? '').split(' | ')
    return id === 'hst'
      ? [{ key: 'd', label: heads[0] ?? t.date, kind: 'text', aliases: /ngay|date|thoi gian|time/ }, { key: 'h', label: heads[1] ?? 'H', kind: 'num', aliases: /muc nuoc|water|level|^h\b/ },
        { key: 'y', label: heads[2] ?? t.value, kind: 'num' }]
      : [{ key: 'd', label: heads[0] ?? t.date, kind: 'text', aliases: /ngay|date|thoi gian|time/ }, { key: 's', label: heads[1] ?? t.settle, kind: 'num', aliases: /lun|settle/ }]
  }, [id, t])
  // bảng → dòng hợp lệ (ngày ISO + số); ô sai tô đỏ kèm lý do
  const parsed = useMemo(() => {
    const issues = new Map<string, string>(); const ok: (string | number)[][] = []
    rows.forEach((r, i) => {
      if (!r.some(c => (c ?? '').trim())) return
      const p = parseWith(r[0] ?? '', det.order); if (!p) { issues.set(`${i}-0`, t.badDate); return }
      const d = isoDay(p)
      const out: (string | number)[] = [d]; let bad = false
      for (let c = 1; c < cols.length; c++) { const v = num(r[c] ?? ''); if (!Number.isFinite(v)) { issues.set(`${i}-${c}`, t.badNum); bad = true } else out.push(v) }
      if (!bad) ok.push(out)
    })
    return { rows: ok, issues }
  }, [rows, cols, t, det.order])
  const fromText = (text: string) => text.split(/\r?\n/).slice(1).filter(l => l.trim()).map(l => l.split('\t'))
  const sample = () => {
    setRes(null); setErr(null)
    if (id === 'hst') { setRows(fromText(sampleHst())); setName('Con lắc thuận P1 – đập bê tông (mẫu)'); setUnit('mm'); setHdeg(2); setHarm(1) }
    if (id === 'settlement') { setRows(fromText(sampleSettle())); setHdr('5'); setStart(''); setName('Mốc lún ML-01 – nền đất yếu (mẫu)') }
  }
  const clear = () => { setRows([]); setRes(null); setErr(null) }
  const body = (): unknown => {
    if (id === 'hst') return { name, unit, hDegree: hdeg, harmonics: harm, timeLinear: tlin, timeLog: tlog, rows: parsed.rows.map(r => ({ date: r[0], h: r[1], y: r[2] })) }
    return { name, start: start ? isoDate(start, det.order) : null, drainageM: hdr ? num(hdr) : null, asaokaStepDays: num(step) || 0, asaokaFrom: asaFrom ? isoDate(asaFrom, det.order) : null, asaokaResample: resample, hyperFrom: hypFrom ? isoDate(hypFrom, det.order) : null, hyperTo: hypTo ? isoDate(hypTo, det.order) : null, rows: parsed.rows.map(r => ({ date: r[0], s: r[1] })) }
  }
  const solve = async () => {
    setBusy(true); setErr(null)
    try { const b = body(); setRes(await post(`/${id}`, b)); setUsedRows(parsed.rows) } catch (e) { setRes(null); setErr(e instanceof Error ? e.message : String(e)) } finally { setBusy(false) }
  }
  const exp = async (fmt: string) => {
    if (fmt !== 'pdf' && !cat?.tier.office) { onUnlock(); return }
    setBusy(true); setErr(null)
    try { await download(id, fmt, body()) } catch (e) { setErr(e instanceof Error ? e.message : String(e)) } finally { setBusy(false) }
  }
  // đổi ngôn ngữ → tính lại để nhận xét, thông báo theo ngôn ngữ mới
  const first = useRef(true)
  useEffect(() => {
    if (first.current) { first.current = false; return }
    if (res != null) void solve()
  }, [lang]) // eslint-disable-line react-hooks/exhaustive-deps
  const n = parsed.rows.length
  return <div className="fc-tool">
    <div className="tl-panel">
      <div className="tl-ph"><h3>{t.step1}</h3><span className="grow" /><button type="button" className="small" onClick={sample}>{t.sample}</button>
        <button type="button" className="small" onClick={clear}>{t.clear}</button></div>
      <label className="fc-name">{t.name}<input value={name} onChange={e => setName(e.target.value)} maxLength={120} /></label>
      <DatePick mode={dateMode} setMode={m => { setDateMode(m); setRes(null) }} det={det} cells={dateCells} />
      <SheetGrid id={id} lang={lang} cols={cols} rows={rows} setRows={r => { setRows(r); setRes(null) }} issues={parsed.issues} />
      <p className="muted small">{t.rows(n)}{id === 'settlement' && n > 1 && (() => {
        const ds = parsed.rows.map(r => String(r[0])).sort(); const sv = parsed.rows.map(r => Number(r[1])); const sl = SL[lang === 'en' ? 'en' : 'vi']
        const days = Math.round((Date.parse(ds[ds.length - 1]) - Date.parse(ds[0])) / 86400000)
        return ` · ${sl.summary}: ${dmy(ds[0])} → ${dmy(ds[ds.length - 1])} (${days} ${sl.span}) · ${sl.maxS} = ${n3(Math.max(...sv), 1)} mm`
      })()}</p>
    </div>
    <div className="tl-panel">
      <div className="tl-ph"><h3>{t.step2}</h3></div>
      <div className="fc-params">
        {id === 'hst' && <>
          <label>{t.unit}<input value={unit} onChange={e => setUnit(e.target.value)} maxLength={20} /></label>
          <label>{t.hdeg}<select value={hdeg} onChange={e => setHdeg(+e.target.value)}>{[1, 2, 3, 4].map(x => <option key={x}>{x}</option>)}</select></label>
          <label>{t.harm}<select value={harm} onChange={e => setHarm(+e.target.value)}>{[0, 1, 2].map(x => <option key={x}>{x}</option>)}</select></label>
        </>}
        {id === 'settlement' && <>
          <label>{t.start}<input value={start} onChange={e => setStart(e.target.value)} placeholder="dd/mm/yyyy" /></label>
          <label>{t.hdr}<input value={hdr} onChange={e => setHdr(e.target.value)} inputMode="decimal" /></label>
          <label>{t.step}<input value={step} onChange={e => setStep(e.target.value)} inputMode="decimal" /></label>
          <label>{t.asaFrom}<input value={asaFrom} onChange={e => setAsaFrom(e.target.value)} placeholder="dd/mm/yyyy" /></label>
          <label>{t.hypFrom}<input value={hypFrom} onChange={e => setHypFrom(e.target.value)} placeholder="dd/mm/yyyy" /></label>
          <label>{t.hypTo}<input value={hypTo} onChange={e => setHypTo(e.target.value)} placeholder="dd/mm/yyyy" /></label>
        </>}
      </div>
      {id === 'hst' && <>
        <label className="tl-check"><input type="checkbox" checked={tlin} onChange={e => setTlin(e.target.checked)} />{t.tlin}</label>
        <label className="tl-check"><input type="checkbox" checked={tlog} onChange={e => setTlog(e.target.checked)} />{t.tlog}</label>
      </>}
      {id === 'settlement' && <label className="tl-check"><input type="checkbox" checked={resample} onChange={e => setResample(e.target.checked)} />{t.resample}</label>}
      <div className="tl-solve"><button type="button" className="primary" disabled={busy || n === 0} onClick={() => void solve()}>{busy ? t.solving : t.solve}</button></div>
      {err && <div className="alert err">{err}</div>}
    </div>
    {res != null && <div className="tl-panel">
      <div className="tl-ph"><h3>{t.step3}</h3><span className="grow" /><CopyResult lang={lang} /><span className="muted small">{t.export}</span>
        {['pdf', 'docx', 'xlsx'].map(f => <button key={f} type="button" className={f === 'pdf' ? 'primary small' : 'small'} disabled={busy} onClick={() => void exp(f)}
          title={f !== 'pdf' && !cat?.tier.office ? t.locked : undefined}><Icon name="Download" size={14} />{f === 'pdf' ? 'PDF' : f === 'docx' ? 'Word' : 'Excel'}</button>)}</div>
      {id === 'hst' && <HstView r={res} unit={unit || '—'} t={t} />}
      {id === 'settlement' && <SettleView r={res} rows={usedRows} t={t} />}
    </div>}
  </div>
}

// ---------------------------------------------------------------- mở khóa bằng email
function Unlock({ t, onClose, onDone, tool }: { t: Dict; onClose: () => void; onDone: () => void; tool: string }) {
  const [f, setF] = useState({ email: '', name: '', organization: '', phone: '', consent: false })
  const [err, setErr] = useState<string | null>(null); const [busy, setBusy] = useState(false)
  return <div className="tl-modal" role="dialog" aria-modal="true" aria-label={t.unlock} onClick={e => { if (e.target === e.currentTarget) onClose() }}>
    <form className="tl-modal-box" onSubmit={async e => {
      e.preventDefault(); setBusy(true); setErr(null)
      try { const r = await post<{ key: string }>('/register', { ...f, tool }); setKey(r.key); theoDoi('mo_khoa_tools'); onDone() } catch (x) { setErr(x instanceof Error ? x.message : String(x)) } finally { setBusy(false) }
    }}>
      <h3>{t.unlock}</h3><p className="muted small">{t.unlockHint}</p>
      <label>{t.email}<input type="email" required value={f.email} onChange={e => setF({ ...f, email: e.target.value })} autoFocus /></label>
      <div className="grid2"><label>{t.fullName}<input value={f.name} onChange={e => setF({ ...f, name: e.target.value })} /></label>
        <label>{t.phone}<input value={f.phone} onChange={e => setF({ ...f, phone: e.target.value })} inputMode="tel" /></label></div>
      <label>{t.org}<input value={f.organization} onChange={e => setF({ ...f, organization: e.target.value })} /></label>
      <label className="check"><input type="checkbox" checked={f.consent} onChange={e => setF({ ...f, consent: e.target.checked })} required />{t.consent}</label>
      {err && <div className="alert err">{err}</div>}
      <div className="actions"><button type="button" onClick={onClose}>{t.cancel}</button><button type="submit" className="primary" disabled={busy}>{t.send}</button></div>
    </form>
  </div>
}

/** GD-v3 6.1 – hộp «phụ lục kiểm tra» khi bấm nhãn «Đã kiểm số học» trên thẻ: kho chưa có tệp phụ lục → tóm tắt tĩnh có ghi nguồn (toolsdanhmuc.ts). */
function CheckAppendix({ id, name, lang, onClose }: { id: string; name: string; lang: 'vi' | 'en'; onClose: () => void }) {
  const en = lang === 'en'
  const files = TEP_KIEM[id] ?? []
  return <Modal title={`${en ? 'Arithmetic check' : 'Kiểm tra số học'} ${NGAY_KIEM} – ${name}`} onClose={onClose}>
    <div className="tl-apx">
      <p><Icon name="CircleCheck" size={16} className="tl-apx-ok" />{en
        ? <><b>{KIEM_TRA_TONG.congCu} tools · {KIEM_TRA_TONG.dat}/{KIEM_TRA_TONG.tong} items passed</b> in the arithmetic check appendix (results compared with independent calculations).</>
        : <><b>{KIEM_TRA_TONG.congCu} công cụ · {KIEM_TRA_TONG.dat}/{KIEM_TRA_TONG.tong} mục đạt</b> trong phụ lục kiểm tra số học (đối chiếu với lời giải độc lập).</>}</p>
      <p className="muted small">{en ? 'Source' : 'Nguồn'}: {NGUON_TONG[lang]}</p>
      <h4>{en ? 'Automated test suite of this tool' : 'Bộ kiểm thử tự động của công cụ này'}</h4>
      {files.length === 0 ? <p className="muted">{en ? 'No dedicated test file in the repository yet.' : 'Kho mã chưa có tệp kiểm thử riêng.'}</p>
        : <table className="grid small"><thead><tr><th>{en ? 'Test file' : 'Tệp kiểm thử'}</th><th className="num">{en ? 'Test methods' : 'Số phương thức'}</th><th /></tr></thead>
          <tbody>{files.map(f => <tr key={f.tep}><td className="mono">{f.tep}</td><td className="num">{f.ca}</td><td className="muted">{f.chung ? (en ? 'shared with a related tool' : 'dùng chung với công cụ cùng lõi') : ''}</td></tr>)}
            <tr><td><b>{en ? 'Total' : 'Cộng'}</b></td><td className="num"><b>{tongCa(id)}</b></td><td /></tr></tbody></table>}
      <p className="muted small">{en ? 'Source' : 'Nguồn'}: {NGUON_TEP[lang]}</p>
    </div>
  </Modal>
}

// ---------------------------------------------------------------- trang Tools (trong ứng dụng và công khai)
export function ToolsPage({ tool, go }: { tool?: string; go: (id: ToolId | null) => void }) {
  const t = useL()
  const lang = useContext(LangContext) === 'en' ? 'en' : 'vi'
  LANG = lang
  const [cat, setCat] = useState<Catalog | null>(null)
  const [unlock, setUnlock] = useState(false); const [flash, setFlash] = useState(false)
  const [q, setQ] = useState('') // GD-v3 6.1 (17): lọc thẻ theo tên / công thức khi gõ
  const [apx, setApx] = useState<ToolId | null>(null)
  const load = useCallback(async () => {
    try { const r = await fetch('/api/v1/tools/catalog', { credentials: 'same-origin', headers: headers(false) }); if (r.ok) setCat(await r.json() as Catalog) } catch { /* bỏ qua */ }
  }, [])
  useEffect(() => { void load() }, [load])
  const id = IDS.includes(tool as ToolId) ? tool as ToolId : LEGACY[tool ?? ''] ?? null
  const lim = cat?.tier
  const fcT = FC_TEXT[lang]
  const dsT = lang === 'en' ? DS_TEXT.en : DS_TEXT.vi
  const nm = (x: ToolId) => isDs(x) ? dsT.names[x] : isFc(x) ? fcT.names[x] : t.names[x], fl = (x: ToolId) => isDs(x) ? dsT.fields[x] : isFc(x) ? fcT.fields[x] : t.fields[x], su = (x: ToolId) => isDs(x) ? dsT.sums[x] : isFc(x) ? fcT.sums[x] : t.sums[x]
  /** Bậc dùng + mở khóa (không emoji – GD-v3 6.1). */
  const tierBox = lim && <span className="tl-tier"><b>{t.tier[lim.tier] ?? lim.label}</b>{cat?.email ? ` · ${cat.email}` : ''}
    {lim.tier === 'VANG_LAI' && <> · <button type="button" className="link" onClick={() => setUnlock(true)}>{t.unlock}</button></>}
    {lim.tier === 'EMAIL' && <> · <button type="button" className="link" onClick={() => { setKey(null); void load() }}>{t.forget}</button></>}</span>
  // GD-v3 6.2: hai thẻ độ cao cùng MỘT trang «Bình sai lưới độ cao»
  const head = id && isLn(id) ? 'level-fixed' : id ? MERGED[id] ?? id : null
  return <div className="tl">
    {/* Đầu trang: tên công cụ đang mở thay cho mã đường dẫn (vd. «level-fixed») */}
    {head && <PageTitle title={isLn(head as ToolId) ? (lang === 'en' ? 'Levelling network adjustment' : 'Bình sai lưới độ cao') : nm(head as ToolId)} />}
    {id !== null && id !== 'geoconvert' && <div className="tl-bar">
      <span className="tl-free">{t.free}</span>{lim && <span className="muted small">{t.limits(lim.hstRows, lim.perHour, lim.maxSeconds)}</span>}
      <span className="grow" />{tierBox}
    </div>}
    {flash && <div className="alert ok">{t.unlocked}</div>}
    {id === null ? <>
      {/* GD-v3 6.1 – khung giới thiệu gộp: câu giới thiệu + giới hạn thật của bậc + ô tìm (ảnh v3-51) */}
      <section className="tl-introbox">
        <div className="tl-introrow"><p className="tl-intro">{t.intro}</p><span className="tl-limit">{dongGioiHan(lim, lang)}</span></div>
        <div className="tl-introrow">
          <label className="tl-find"><Icon name="Search" size={16} /><input type="search" value={q} placeholder={t.search} aria-label={t.search} onChange={e => setQ(e.target.value)} /></label>
          <span className="grow" />{tierBox}
        </div>
      </section>
      {(() => {
        const groups = chiaNhom(CARDS).map(g => ({ ...g, ids: g.ids.filter(x => khopThe(q, x, nm(x as ToolId), lang)) })).filter(g => g.ids.length > 0)
        return groups.length === 0 ? <p className="muted">{t.noTool}</p> : groups.map(g => <section key={g.key} className="tl-group">
          <h3>{g.ten[lang]}</h3>
          <div className="tl-cards">{g.ids.map(x => <ToolCard key={x} id={x} formula={CONG_THUC[x] ?? '∑'} title={nm(x as ToolId)} desc={MO_TA[x]?.[lang] ?? fl(x as ToolId)}
            checked={`${t.checked} ${NGAY_KIEM}`} onOpen={() => go(x as ToolId)} onChecked={() => setApx(x as ToolId)} />)}</div>
        </section>)
      })()}
    </> : <>
      <div className="tl-head"><button type="button" className="small" onClick={() => go(null)}><Icon name="ArrowLeft" size={14} />{t.back.replace(/^←\s*/, '')}</button><h2>{nm(head!)}</h2>{id !== 'geoconvert' && <span className="tl-field">{fl(head!)}</span>}</div>
      {id !== 'geoconvert' && !isLn(id) && <p className="muted">{su(head!)}</p>}
      {PAIR[id] && <div className="tabs subtabs" role="tablist">{PAIR[id]!.map(x => <button key={x} type="button" role="tab" aria-selected={x === id} className={x === id ? 'on' : ''} onClick={() => go(x)}>{t.sub[x]}</button>)}</div>}
      {isLn(id) ? <LevelNetTool key={id} id={id} cat={cat} onUnlock={() => setUnlock(true)} t={t} lang={lang} />
        : id === 'plan-fixed' || id === 'plan-free' ? <PlanNetTool key={id} id={id} office={!!cat?.tier.office} onUnlock={() => setUnlock(true)} lang={lang}
          api={{ post: (path, body) => post(path, body), download: (tool, fmt, body) => download(tool as ToolId, fmt, body) }}
          tx={{ step3: t.step3, export: t.export, locked: t.locked, expert: t.expert, rows: n => t.rows(n) }}
          plot={(pts, links, vec) => <NetPlot pts={pts} links={links} vec={vec} t={t} />} />
        : isFc(id) ? <FcTool key={id} id={id} office={!!cat?.tier.office} onUnlock={() => setUnlock(true)} lang={lang}
          api={{ post: (path, body) => post(path, body), download: (tool, fmt, body) => download(tool as ToolId, fmt, body) }}
          tx={{ step3: t.step3, export: t.export, locked: t.locked, expert: t.expert }} />
        : isDs(id) ? <DsTool key={id} id={id} office={!!cat?.tier.office} onUnlock={() => setUnlock(true)} lang={lang}
          api={{ post: (path, body) => post(path, body), download: (tool, fmt, body) => download(tool as ToolId, fmt, body) }} />
        : id === 'geoconvert' ? <GeoConvertTool lang={lang} />
        : id === 'tank-653' ? <Tank653Tool office={!!cat?.tier.office} onUnlock={() => setUnlock(true)} lang={lang}
          api={{ post: (path, body) => post(path, body), download: (tool, fmt, body) => download(tool as ToolId, fmt, body) }}
          tx={{ step3: t.step3, export: t.export, locked: t.locked, expert: t.expert, rows: n => t.rows(n) }} />
        : <ToolView key={id} id={id} cat={cat} onUnlock={() => setUnlock(true)} t={t} lang={lang} />}
    </>}
    {apx && <CheckAppendix id={apx} name={nm(apx)} lang={lang} onClose={() => setApx(null)} />}
    {unlock && <Unlock t={t} tool={id ?? ''} onClose={() => setUnlock(false)} onDone={() => { setUnlock(false); setFlash(true); void load() }} />}
  </div>
}

/** Trang công khai #/tools – không cần đăng nhập (giới thiệu + công cụ + đơn vị phát triển). */
export function PublicTools({ lang, setLang, onLogin }: { lang: 'vi' | 'en'; setLang: (l: 'vi' | 'en') => void; onLogin: () => void }) {
  const t = L[lang]
  const [route, setRoute] = useState(() => location.hash.replace(/^#\/?/, ''))
  useEffect(() => { const on = () => setRoute(location.hash.replace(/^#\/?/, '')); window.addEventListener('hashchange', on); return () => window.removeEventListener('hashchange', on) }, [])
  const sub = route.split('?')[0].split('/')[1]
  return <div className="tl-public">
    <header className="tl-top">
      <a href="#/tools" className="tl-brand"><img src={coSo('logo-aitogsm.svg')} alt="" width={34} height={34} /><span><b className="wordmark">Aito<span className="wm-gsm">GSM</span></b> Tools</span></a>
      <span className="grow" />
      <img className="tl-maker" src={coSo('aitogy-logo.png')} alt="AITOGY Co.,Ltd – Trust & Quality" width={92} height={35} />
      <div className="lang" role="group" aria-label="language">{(['vi', 'en'] as const).map(l => <button key={l} type="button" className={l === lang ? 'on' : ''} onClick={() => setLang(l)}>{l === 'vi' ? 'VI' : 'EN'}</button>)}</div>
      <button type="button" className="primary" onClick={onLogin}>{t.login}</button>
    </header>
    {!sub && <section className="tl-hero">
      <h1>{t.hero}</h1><p>{t.heroSub}</p>
      <div className="tl-badges"><span><Icon name="ShieldCheck" size={16} />{t.noStore}</span><span><Icon name="Gauge" size={16} />{t.instant}</span><span><Icon name="Download" size={16} />{t.standard}</span></div>
    </section>}
    <main className="tl-main"><ToolsPage tool={sub} go={id => { location.hash = id ? `#/tools/${id}` : '#/tools' }} /></main>
    <footer className="tl-foot">
      <span>{t.dev} <b>Aitogy Co.,Ltd</b> · <a href="tel:+84867751331">+84 867 751 331</a></span>
      <span className="grow" />
      <NavButton kind="next" small primary={false} onClick={onLogin}>{t.tryPlatform}</NavButton>
    </footer>
  </div>
}
