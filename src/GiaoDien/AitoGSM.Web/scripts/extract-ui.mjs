// Trích TỰ ĐỘNG mọi nhãn giao diện (nút, ô nhập, thẻ, cột, thông báo, gợi ý) của phiên bản hiện tại → kb/90-giao-dien.json.
// Mỗi nhãn điều khiển (≤ 7 từ) thành một mục "ui": ở màn hình nào, đường dẫn, chỉ tay được (Chỉ cho tôi). Câu dài (ghi chú/giải thích)
// gom thành mục "note" theo màn hình. Chạy trong scripts/build-kb.mjs trước mỗi lần build → tri thức luôn khớp mã đang phát hành.
import { readFileSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'

const SRC = 'src'
/** Tệp → màn hình (đường dẫn #/…, tên hiển thị vi/en, vai trò). */
const SCREENS = {
  'App.tsx': ['', 'Khung chung (menu, thanh trên cùng)', 'App shell (menu, top bar)', 'all'],
  'pages/ProjectSetup.tsx': ['cai-dat', 'Cài đặt › Thiết lập dự án', 'Settings › Project setup', 'admin'],
  'pages/Maintenance.tsx': ['cai-dat/bao-tri', 'Cài đặt › Bảo trì', 'Settings › Maintenance', 'admin'],
  'pages/DataHub.tsx': ['du-lieu', 'Dữ liệu', 'Data', 'all'],
  'pages/DataTable.tsx': ['du-lieu', 'Dữ liệu › Bảng số liệu', 'Data › Data table', 'all'], // GD-v3 3.2
  'pages/DataExport.tsx': ['du-lieu', 'Dữ liệu › Xuất dữ liệu', 'Data › Export data', 'all'], // GD-v3 3.2
  'pages/Alarms.tsx': ['canh-bao', 'Cảnh báo', 'Alarms', 'all'], // GD-2: menu cấp 1 cho mọi vai trò
  'pages/AlarmCenter.tsx': ['canh-bao', 'Cảnh báo', 'Alarms', 'all'],
  'pages/ThresholdSetup.tsx': ['canh-bao/cai-nguong', 'Cảnh báo › Cài ngưỡng', 'Alarms › Thresholds', 'admin'], // GD-v3 4.2: tách khỏi Alarms.tsx
  'pages/Analysis.tsx': ['du-lieu/phan-tich', 'Dữ liệu › Phân tích', 'Data › Analysis', 'all'],
  'pages/Reports.tsx': ['du-lieu/bao-cao', 'Dữ liệu › Báo cáo', 'Data › Reports', 'all'],
  'pages/TrashPage.tsx': ['cai-dat/thung-rac', 'Cài đặt › Hệ thống › Thùng rác', 'Settings › System › Trash', 'admin'],
  'pages/SetupLibraryView.tsx': ['cai-dat/thu-vien', 'Cài đặt › Thư viện thiết bị', 'Settings › Device library', 'admin'], // GD-v3 5.2: 7 thẻ Cài đặt
  'pages/SensorChannels.tsx': ['cai-dat/cam-bien', 'Cài đặt › Cảm biến & kênh', 'Settings › Sensors & channels', 'admin'],
  'pages/ConnectPage.tsx': ['ket-noi', 'Kết nối thiết bị', 'Device connection', 'admin'],
  'pages/AnomalyReview.tsx': ['canh-bao/bat-thuong', 'Cảnh báo › Duyệt bất thường', 'Alarms › Anomaly review', 'admin'],
  'pages/SystemPage.tsx': ['cai-dat/tai-khoan', 'Cài đặt › Tài khoản', 'Settings › Accounts', 'admin'],
  'pages/IngestLog.tsx': ['cai-dat/nhat-ky', 'Cài đặt › Hệ thống › Nhật ký tiếp nhận', 'Settings › System › Ingestion log', 'admin'],
  'pages/MapPage.tsx': ['ban-do', 'Bản đồ', 'Map', 'all'],
  'pages/MapAdmin.tsx': ['ban-do', 'Bản đồ › khai báo vị trí', 'Map › locations', 'admin'],
  'pages/MapAnalysis.tsx': ['ban-do', 'Bản đồ › phân tích không gian', 'Map › spatial analysis', 'all'],
  'pages/Tools.tsx': ['tools', 'Tools kỹ thuật', 'Engineering tools', 'all'],
  'pages/FcTool.tsx': ['tools', 'Tools kỹ thuật › phân tích – dự báo', 'Engineering tools › analysis & forecast', 'all'],
  'pages/PlanNetTool.tsx': ['tools/plan-fixed', 'Tools kỹ thuật › Bình sai lưới mặt bằng', 'Engineering tools › Horizontal network', 'all'],
  'pages/Tank653Tool.tsx': ['tools/tank-653', 'Tools kỹ thuật › Bồn chứa API 653', 'Engineering tools › API 653 tank', 'all'],
  'pages/GeoConvertTool.tsx': ['tools/geoconvert', 'Tools kỹ thuật › AitoGeoConvert', 'Engineering tools › AitoGeoConvert', 'all'],
  'pages/SheetGrid.tsx': ['tools', 'Tools kỹ thuật › bảng nhập số liệu', 'Engineering tools › data grid', 'all'],
  'pages/AssistantAdmin.tsx': ['cai-dat/tro-ly-ai', 'Cài đặt › Hệ thống › Trợ lý AI', 'Settings › System › AI Assistant', 'admin'],
  'pages/Mfa.tsx': ['', 'Hộp Bảo mật (xác thực 2 bước)', 'Security dialog (2-step)', 'all'],
}
const VI = /[àáảãạăằắẳẵặâầấẩẫậèéẻẽẹêềếểễệìíỉĩịòóỏõọôồốổỗộơờớởỡợùúủũụưừứửữựỳýỷỹỵđ]/i
const unq = s => s.replace(/\\'/g, "'").replace(/\\"/g, '"')

// ---- bản dịch tx('…') ở lang/en.ts
const EN = new Map()
for (const m of readFileSync(join(SRC, 'lang', 'en.ts'), 'utf8').matchAll(/^\s*'((?:[^'\\]|\\.)*)':\s*'((?:[^'\\]|\\.)*)',?\s*$/gm)) EN.set(unq(m[1]), unq(m[2]))

/** Cặp khóa → chuỗi trong khối vi: { … } / en: { … } của tệp có từ điển riêng (ghép theo tên khóa + thứ tự xuất hiện). */
function dictPairs(text) {
  const out = []
  const viRx = /\n {2}vi: \{/g
  let m
  while ((m = viRx.exec(text))) {
    const enAt = text.indexOf('\n  en: {', m.index)
    if (enAt < 0) break
    const viBlock = text.slice(m.index, enAt)
    const enEnd = (() => { const a = text.indexOf('\n  vi: {', enAt + 5); const b = text.indexOf('\n}', enAt); return a > 0 && a < b ? a : b })()
    const enBlock = text.slice(enAt, enEnd)
    const kv = blk => {
      const r = [], seen = new Map()
      for (const x of blk.matchAll(/(?:^|[\s{,])('?[\w-]+'?|"[\w-]+"):\s*(['"])((?:(?!\2)[^\\]|\\.)*)\2/g)) {
        const k = x[1].replace(/['"]/g, ''); const n = (seen.get(k) ?? 0) + 1; seen.set(k, n); r.push([`${k}#${n}`, unq(x[3])])
      }
      return new Map(r)
    }
    const v = kv(viBlock), e = kv(enBlock)
    for (const [k, s] of v) out.push([s, e.get(k) ?? s])
  }
  return out
}

// ---- i18n.ts (t('khóa'))
const i18n = readFileSync(join(SRC, 'i18n.ts'), 'utf8')
const blockOf = (name) => { const a = i18n.indexOf(`const ${name} = {`); const b = i18n.indexOf('\n}', a); return i18n.slice(a, b) }
const kvOf = blk => new Map([...blk.matchAll(/(\w+):\s*'((?:[^'\\]|\\.)*)'/g)].map(x => [x[1], unq(x[2])]))
const I18N_VI = kvOf(blockOf('vi')), I18N_EN = kvOf(blockOf('en'))

const labels = new Map() // vi → { en, files:Set }
for (const [file] of Object.entries(SCREENS)) {
  const text = readFileSync(join(SRC, file), 'utf8')
  const add = (vi, en) => {
    vi = vi.trim(); if (!vi || !VI.test(vi) || vi.length > 220) return
    const o = labels.get(vi) ?? { en: en ?? EN.get(vi) ?? vi, files: new Set() }
    o.files.add(file); labels.set(vi, o)
  }
  for (const m of text.matchAll(/\b(?:tx|msg)\('((?:[^'\\]|\\.)*)'/g)) add(unq(m[1]))
  for (const m of text.matchAll(/\bt\('(\w+)'\)/g)) if (I18N_VI.has(m[1])) add(I18N_VI.get(m[1]), I18N_EN.get(m[1]))
  for (const [vi, en] of dictPairs(text)) add(vi, en)
}

const GENERIC = new Set(['lưu', 'hủy', 'đóng', 'xóa', 'dự án', 'trạng thái', 'loại', 'quay lại', 'tiếp theo', 'tiếp', 'xong', 'đang tải…', 'chi tiết', 'cảm biến', 'thời gian',
  'giá trị', 'đơn vị', 'ghi chú', 'tên', 'mã', 'ngày', 'đến', 'từ', 'tùy chọn', 'tất cả', 'không', 'có', 'sửa', 'thêm', 'tìm', 'chọn', 'kết quả', 'số liệu', 'bình thường'])
const slug = s => s.toLowerCase().normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/đ/g, 'd').replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '').slice(0, 50)
const items = [], notes = new Map(), used = new Set()
for (const [vi, o] of labels) {
  const clean = vi.replace(/\{[a-z]\}/g, '').replace(/\s+/g, ' ').trim().replace(/[:：…]+$/, '')
  if (clean.length < 3 || GENERIC.has(clean.toLowerCase())) continue
  const words = clean.split(' ').length
  for (const file of o.files) {
    const [route, sv, se, role] = SCREENS[file]
    if (words > 7 || /[.!?]$/.test(clean)) { if (!notes.has(file)) notes.set(file, []); notes.get(file).push([vi.replace(/\{[a-z]\}/g, '…'), o.en.replace(/\{[a-z]\}/g, '…')]); continue }
    if (o.files.size >= 4) continue // nhãn dùng ở khắp nơi – không giúp định vị
    if (words === 1 && clean.length < 8) continue
    let id = `ui-${slug(clean)}-${slug(route || 'app')}`.slice(0, 80)
    if (used.has(id)) continue
    used.add(id)
    const en = o.en.replace(/\{[a-z]\}/g, '').trim()
    items.push({
      id, kind: 'ui', route: route || undefined, role,
      title: { vi: clean, en },
      keys: [clean, en].filter((x, i, a) => a.indexOf(x) === i),
      answer: { vi: `«${clean}» nằm ở ${sv}.`, en: `"${en}" is on ${se}.` },
      steps: [],
      tour: [{ route: route || undefined, text: clean, say: { vi: `Đây là «${clean}» (${sv}).`, en: `This is "${en}" (${se}).` } }],
    })
  }
}
for (const [file, list] of notes) {
  const [route, sv, se, role] = SCREENS[file]
  items.push({
    id: `ghi-chu-${slug(file.replace('pages/', '').replace('.tsx', ''))}`, kind: 'note', route: route || undefined, role,
    title: { vi: `Giải thích trên màn hình ${sv}`, en: `Explanations on ${se}` },
    keys: [`giai thich ${slug(sv).replace(/-/g, ' ')}`, `chu thich ${slug(sv).replace(/-/g, ' ')}`],
    answer: { vi: `Các giải thích và thông báo hiển thị trên ${sv}:`, en: `Explanations and messages shown on ${se}:` },
    steps: list.slice(0, 80).map(([vi, en]) => ({ vi, en })),
  })
}
writeFileSync(join('kb', '90-giao-dien.json'), JSON.stringify({ module: '90-giao-dien (TỰ ĐỘNG – không sửa tay)', items }, null, 1))
console.log(`Trích giao diện: ${items.filter(i => i.kind === 'ui').length} nút/ô/thẻ, ${notes.size} màn hình có ghi chú, ${labels.size} nhãn gốc`)
