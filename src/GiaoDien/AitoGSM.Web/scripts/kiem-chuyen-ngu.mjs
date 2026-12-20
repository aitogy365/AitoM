// Chốt chặn chuyển ngữ: mọi chữ tiếng Việt hiển thị trong .tsx phải đi qua tx('…')/msg('…') (bản dịch ở src/lang/en.ts)
// hoặc bộ khóa i18n.ts. Tệp có từ điển vi/en riêng được liệt kê ở CO_TU_DIEN_RIENG. Chạy trước mỗi lần build.
import { readdirSync, readFileSync, statSync } from 'node:fs'
import { join } from 'node:path'

const VI = /[àáảãạăằắẳẵặâầấẩẫậèéẻẽẹêềếểễệìíỉĩịòóỏõọôồốổỗộơờớởỡợùúủũụưừứửữựỳýỷỹỵđÀÁẢÃẠĂẰẮẲẴẶÂẦẤẨẪẬÈÉẺẼẸÊỀẾỂỄỆÌÍỈĨỊÒÓỎÕỌÔỒỐỔỖỘƠỜỚỞỠỢÙÚỦŨỤƯỪỨỬỮỰỲÝỶỸỴĐ]/
const CO_TU_DIEN_RIENG = new Set(['MapPage.tsx', 'MapAdmin.tsx', 'MapAnalysis.tsx', 'Tools.tsx', 'SheetGrid.tsx', 'PlanNetTool.tsx', 'Tank653Tool.tsx', 'FcTool.tsx', 'DsTools.tsx', 'LevelDiagram.tsx', 'NetCheck.tsx', 'NetTests.tsx', 'CsvImport.tsx', 'ManualSheet.tsx', 'DataImport.tsx', 'Overview.tsx', 'ConnectPage.tsx', 'DrawingView.tsx', 'DhCay.tsx', 'DhThuocTinh.tsx', 'DhHop.tsx', 'Scene3D.tsx', 'ModuleArt.tsx', 'assist.tsx', 'GeoConvertTool.tsx', 'AssistantAdmin.tsx', 'assist-engine.ts'])
const MSG = /\b(?:tx|msg)\('(?:[^'\\]|\\.)*'/g
const files = []
const walk = d => { for (const f of readdirSync(d)) { const p = join(d, f); if (statSync(p).isDirectory()) walk(p); else if (p.endsWith('.tsx')) files.push(p) } }
walk('src')
let bad = 0
for (const f of files) {
  if (CO_TU_DIEN_RIENG.has(f.split(/[\\/]/).pop())) continue
  let s = readFileSync(f, 'utf8')
  s = s.replace(/\/\*[\s\S]*?\*\//g, m => m.replace(/[^\n]/g, ' ')).replace(/\/\/.*$/gm, '')
  s = s.replace(MSG, 'X(')
  const raw = readFileSync(f, 'utf8').split('\n')
  // Dòng có "i18n-bo-qua" (kèm lý do) là dữ liệu gửi máy chủ, không phải chữ hiển thị
  s.split('\n').forEach((l, i) => { if (VI.test(l) && !raw[i].includes('i18n-bo-qua')) { bad++; console.error(`${f}:${i + 1}: chữ tiếng Việt chưa qua tx()/msg(): ${l.trim().slice(0, 120)}`) } })
}
if (bad) { console.error(`\n${bad} dòng chưa chuyển ngữ – bọc bằng tx('…') (hoặc msg('…') ở mức tệp) và thêm bản dịch vào src/lang/en.ts.`); process.exit(1) }
console.log('Chuyển ngữ: đạt')
