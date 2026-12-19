// GD-6 (hồ sơ giao diện v3 – 6.1/6.2): «Chép kết quả» dùng chung cho mọi thẻ Tools – chỉ số (KPI) + các bảng kết quả → văn bản Tab, dán thẳng vào Excel.
const cell = (s: string) => s.replace(/[\t\r\n]+/g, ' ').trim()

export function ketQuaSangTsv(title: string, kpis: readonly (readonly string[])[], tables: readonly (readonly (readonly string[])[])[]): string {
  const parts: string[] = []
  const head = [title.trim(), ...kpis.map(k => k.map(cell).join('\t'))].filter(Boolean)
  if (head.length) parts.push(head.join('\n'))
  for (const t of tables) if (t.length) parts.push(t.map(r => r.map(cell).join('\t')).join('\n'))
  return parts.join('\n\n')
}

/** Đọc khung kết quả trên trang (tiêu đề h3, ô chỉ số .kpi, mọi bảng) rồi chép vào bộ nhớ tạm. */
export async function chepKhungKetQua(panel: Element): Promise<boolean> {
  const title = panel.querySelector('h3')?.textContent ?? ''
  const kpis = [...panel.querySelectorAll('.tl-kpi, .kpi')].map(k => [...k.children].map(c => c.textContent ?? '').filter(Boolean))
  const tables = [...panel.querySelectorAll('table')].map(t => [...t.querySelectorAll('tr')].map(r => [...r.querySelectorAll('th,td')].map(c => c.textContent ?? '')))
  const text = ketQuaSangTsv(title, kpis, tables)
  if (!text) return false
  try { await navigator.clipboard.writeText(text); return true } catch { return false }
}
