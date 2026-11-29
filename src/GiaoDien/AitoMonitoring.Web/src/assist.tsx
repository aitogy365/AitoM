import { createContext, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { txLang } from './lang/tx'
import { Ico, type Tip } from './ui'

/**
 * TRỢ LÝ AitoMonitoring (chủ dự án 29/11/2026: "một trợ lý thông minh cho toàn bộ phần mềm, luôn bên cạnh hỗ trợ mọi việc").
 * · Nút nổi góc phải dưới, có ở MỌI màn hình; số đỏ = việc còn thiếu trên màn hình đang mở.
 * · Khung trợ lý: Bạn đang ở · Màn hình này để làm gì · Việc cần làm ngay (tính từ dữ liệu đang nhập – trang tự gửi qua useAssist)
 *   · Các bước thực hiện · Hỏi nhanh · Tìm hướng dẫn trong toàn phần mềm · Đường dây nóng.
 * · Lần đầu vào một màn hình: tự mở để giới thiệu (nhớ theo trình duyệt, tắt được).
 * Nội dung hướng dẫn hai ngôn ngữ đặt ngay tại đây (một nguồn, dễ bổ sung).
 */
type L = { vi: string; en: string }
export interface Guide { title: L; purpose: L; steps: L[]; faq?: [L, L][]; go?: string }
const t2 = (l: L) => (txLang() === 'en' ? l.en : l.vi)
const g = (vi: string, en: string): L => ({ vi, en })

export const GUIDES: Record<string, Guide> = {
  'ban-do': {
    title: g('Bản đồ', 'Map'), purpose: g('Xem toàn bộ công trình, cảm biến và cảnh báo trên bản đồ; cột phải là Tổng quan.', 'See all sites, sensors and alarms on the map; the right column is the Overview.'),
    steps: [g('Chọn dự án ở ô trên cùng (hoặc tìm tên cảm biến).', 'Pick a project at the top (or search a sensor name).'),
      g('Bấm một điểm trên bản đồ để xem số đo mới nhất và biểu đồ.', 'Click a point to see the latest value and chart.'),
      g('Điểm nhấp nháy đỏ là đang cảnh báo – bấm để xem chi tiết.', 'Blinking red points are in alarm – click for details.'),
      g('Cột Tổng quan bên phải: số cảm biến, cảnh báo, datalogger mất kết nối.', 'Overview column: sensor count, alarms, offline dataloggers.')],
    faq: [[g('Không thấy cảm biến trên bản đồ?', 'Sensor not on the map?'), g('Cảm biến chưa có tọa độ thì nằm ở vị trí dự án. Nhập tọa độ ở Cài đặt › Dự án › Cảm biến.', 'Sensors without coordinates sit at the project location. Enter coordinates in Settings › Project › Sensors.')]],
  },
  'du-lieu': {
    title: g('Dữ liệu', 'Data'), purpose: g('Xem số liệu từng cảm biến: số mới nhất, biểu đồ, bảng, so sánh; xuất Excel/CSV.', 'View each sensor’s data: latest value, chart, table, comparison; export Excel/CSV.'),
    steps: [g('Cột trái: chọn nhóm cảm biến rồi chọn cảm biến (đánh dấu nhiều ô để so sánh).', 'Left column: pick a group then a sensor (tick several to compare).'),
      g('Chọn khoảng thời gian trên thanh điều khiển (24 giờ, 7 ngày, 30 ngày…).', 'Pick a time range on the control bar (24 h, 7 days, 30 days…).'),
      g('Thẻ Biểu đồ / Bảng / Thống kê để xem theo cách mong muốn.', 'Use the Chart / Table / Statistics tabs.'),
      g('Nút Xuất để tải số liệu về máy.', 'Use Export to download the data.')],
    faq: [[g('Giá trị hiện "chờ hệ số"?', 'Value shows "awaiting coefficients"?'), g('Cảm biến chưa đủ hệ số hoặc số đọc ban đầu – mở Cài đặt › Dự án › Cảm biến để bổ sung; hệ thống tự tính lại toàn bộ.', 'The sensor lacks coefficients or an initial reading – complete it in Settings › Project › Sensors; everything is recalculated.')]],
  },
  'du-lieu/phan-tich': { title: g('Phân tích', 'Analysis'), purpose: g('Phân tích xu hướng, tương quan và bất thường của chuỗi số liệu.', 'Analyse trends, correlations and anomalies.'),
    steps: [g('Chọn dự án và cảm biến cần phân tích.', 'Pick project and sensors.'), g('Chọn kiểu phân tích và khoảng thời gian.', 'Pick the analysis type and time range.'), g('Đọc kết quả và nhận xét tự động bên dưới.', 'Read the results and automatic notes below.')] },
  'du-lieu/bao-cao': { title: g('Báo cáo', 'Reports'), purpose: g('Lập báo cáo quan trắc theo 5 bước, xem trước và xuất PDF/Word.', 'Build a monitoring report in 5 steps, preview and export PDF/Word.'),
    steps: [g('Chọn dự án và kỳ báo cáo.', 'Pick project and period.'), g('Chọn cảm biến và nội dung cần đưa vào.', 'Pick sensors and content.'), g('Xem trước, sửa nhận xét.', 'Preview and edit notes.'), g('Xuất PDF hoặc Word.', 'Export PDF or Word.')] },
  'cai-dat': {
    title: g('Thiết lập dự án', 'Project setup'), purpose: g('Khai báo một dự án theo 5 bước: Dự án → Datalogger → Truyền tin → Cảm biến → Xem lại & Lưu.', 'Set up a project in 5 steps: Project → Dataloggers → Transport → Sensors → Review & Save.'),
    steps: [g('Bước 1 – Dự án: tên, khách hàng, tần suất đo, vị trí (bấm lên bản đồ).', 'Step 1 – Project: name, customer, interval, location (click the map).'),
      g('Bước 2 – Datalogger: chọn loại, số lượng, nhập serial trên tem.', 'Step 2 – Dataloggers: pick type, quantity, enter label serials.'),
      g('Bước 3 – Truyền tin: chọn máy thu thập (PC công trường) hoặc USR-M300; cổng COM, ID/slave.', 'Step 3 – Transport: pick the collector PC or USR-M300; COM port, ID/slave.'),
      g('Bước 4 – Cảm biến: gắn cảm biến vào kênh, bấm tên để nhập hệ số theo phiếu hiệu chuẩn và lấy số đọc ban đầu.', 'Step 4 – Sensors: attach to channels, click a name to enter calibration coefficients and take the initial reading.'),
      g('Bước 5 – Xem lại & Lưu: bấm Lưu, theo dõi khung Kiểm tra kết nối.', 'Step 5 – Review & Save: press Save and watch the connection check.')],
    faq: [[g('Nhập thiếu hệ số có sao không?', 'Missing coefficients?'), g('Không. Hệ thống vẫn thu số gốc; khi nhập đủ sẽ tự tính lại toàn bộ số liệu cũ.', 'Fine. Raw readings are still collected; once complete all past data are recalculated.')],
      [g('Đổi hệ số A, B, C thì số cũ có đổi không?', 'Changing A, B, C – do old values change?'), g('Có. Bấm Lưu là toàn bộ giá trị của cảm biến được tính lại ngay theo hệ số mới.', 'Yes. On Save every value of the sensor is recalculated with the new coefficients.')],
      [g('Máy thu thập là gì, cài thế nào?', 'What is the collector PC?'), g('PC tại công trường cắm datalogger. Ở bước 3 bấm "Tải chương trình máy thu thập", mở tệp và bấm Yes – tự chạy cả sau mất điện.', 'The site PC wired to the dataloggers. In step 3 download the collector, open it and press Yes – it restarts by itself after power loss.')]],
  },
  'cai-dat/canh-bao': { title: g('Cảnh báo', 'Alarms'), purpose: g('Xem và xử lý các cảnh báo đang diễn ra.', 'Review and handle active alarms.'),
    steps: [g('Bấm một cảnh báo để xem số đo, ngưỡng và biểu đồ.', 'Click an alarm to see value, threshold and chart.'), g('Xác nhận đã biết, ghi chú hướng xử lý.', 'Acknowledge and add a handling note.'), g('Ngưỡng sửa ở Dự án › Cảm biến › Ngưỡng cảnh báo.', 'Edit thresholds in Project › Sensor › Alarm thresholds.')] },
  'cai-dat/lich-su-canh-bao': { title: g('Lịch sử cảnh báo', 'Alarm history'), purpose: g('Tra cứu các cảnh báo đã qua.', 'Look up past alarms.'), steps: [g('Lọc theo thời gian, cảm biến, mức.', 'Filter by time, sensor, level.')] },
  'cai-dat/bat-thuong': { title: g('Duyệt bất thường', 'Anomaly review'), purpose: g('Duyệt các số đo hệ thống đánh dấu bất thường.', 'Review readings flagged as anomalous.'), steps: [g('Xem từng số đo bị đánh dấu.', 'Inspect each flagged reading.'), g('Chấp nhận hoặc loại, ghi lý do.', 'Accept or reject with a reason.')] },
  'cai-dat/bao-tri': { title: g('Bảo trì', 'Maintenance'), purpose: g('Ghi nhật ký bảo trì, thay thế thiết bị, kỳ hiệu chuẩn.', 'Log maintenance, replacements, calibration periods.'), steps: [g('Chọn thiết bị/cảm biến.', 'Pick the device/sensor.'), g('Thêm công việc bảo trì, ngày, người thực hiện.', 'Add the task, date, person.')] },
  'cai-dat/thu-vien': { title: g('Thư viện', 'Library'), purpose: g('Danh mục loại datalogger, cảm biến, hãng và công thức tính có sẵn.', 'Catalogue of dataloggers, sensors, brands and formulas.'), steps: [g('Tra công thức theo Hãng → Model.', 'Look up formulas by Brand → Model.')] },
  'cai-dat/tai-khoan': { title: g('Tài khoản', 'Accounts'), purpose: g('Quản lý người dùng và quyền xem dự án.', 'Manage users and project access.'), steps: [g('Thêm tài khoản, chọn vai trò.', 'Add an account and role.'), g('Gán dự án được xem.', 'Grant projects.'), g('Gửi mật khẩu tạm cho người dùng.', 'Send the temporary password.')] },
  'cai-dat/nhat-ky': { title: g('Nhật ký tiếp nhận', 'Ingest log'), purpose: g('Theo dõi các gói số liệu máy chủ đã nhận từ hiện trường.', 'Track data batches received from the field.'), steps: [g('Xem gói gần nhất, trạng thái, lỗi (nếu có).', 'See latest batches, status, errors.')] },
  'cai-dat/thung-rac': { title: g('Thùng rác', 'Trash'), purpose: g('Khôi phục mục đã xóa trong 30 ngày.', 'Restore items deleted within 30 days.'), steps: [g('Chọn mục, bấm Khôi phục.', 'Pick an item, press Restore.')] },
  'tools': { title: g('Tools – công cụ tính toán', 'Tools – calculators'), purpose: g('Các bài toán quan trắc miễn phí: lưới độ cao, mặt bằng, HST, lún nền đắp, bồn chứa, dự báo.', 'Free monitoring calculators: levelling, horizontal networks, HST, settlement, tanks, forecasting.'),
    steps: [g('Chọn một thẻ công cụ.', 'Pick a tool card.'), g('Bấm "Số liệu mẫu" để xem cách nhập, hoặc dán/kéo thả tệp Excel vào bảng.', 'Press "Sample data" to see the format, or paste/drop an Excel file.'),
      g('Nhập tham số, bấm nút tính.', 'Enter parameters and run.'), g('Đọc kết quả, nhận xét; xuất PDF/Word/Excel.', 'Read results and notes; export PDF/Word/Excel.')],
    faq: [[g('Chọn mô hình dự báo nào?', 'Which forecast model?'), g('Bật "So sánh với các mô hình khác" và chọn mô hình có RMSE kiểm định thấp nhất, tỉ số với đối chứng < 1.', 'Tick "Compare with other models" and choose the lowest validation RMSE with ratio to baseline < 1.')]],
  },
}
const PAGE_ALIAS: Record<string, string> = { 'du-lieu/so-lieu': 'du-lieu' }
export function guideKey(route: string): string {
  const path = route.split('?')[0]
  if (GUIDES[path]) return path
  if (PAGE_ALIAS[path]) return PAGE_ALIAS[path]
  const top = path.split('/')[0]
  return GUIDES[top] ? top : 'ban-do'
}

// ======================================================================= ngữ cảnh: trang gửi "việc cần làm" + vị trí chi tiết
interface AssistState { tips: Tip[]; where: string[] }
const Ctx = createContext<{ set: (k: string, v: AssistState | null) => void } | null>(null)
const StateCtx = createContext<Record<string, AssistState>>({})

export function AssistProvider({ children }: { children: ReactNode }) {
  const [items, setItems] = useState<Record<string, AssistState>>({})
  const api = useMemo(() => ({ set: (k: string, v: AssistState | null) => setItems(cur => {
    if (v === null) { if (!(k in cur)) return cur; const n = { ...cur }; delete n[k]; return n }
    if (JSON.stringify(cur[k]) === JSON.stringify(v)) return cur
    return { ...cur, [k]: v }
  }) }), [])
  return <Ctx.Provider value={api}><StateCtx.Provider value={items}>{children}</StateCtx.Provider></Ctx.Provider>
}

/** Trang/hộp thoại gửi việc cần làm và vị trí chi tiết cho Trợ lý (gỡ khi đóng). */
export function useAssist(tips: Tip[], where: string[] = []) {
  const c = useContext(Ctx)
  const key = useRef(`a${Math.random()}`).current
  const v = JSON.stringify({ tips, where })
  useEffect(() => { c?.set(key, { tips, where }) }, [v]) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => () => c?.set(key, null), []) // eslint-disable-line react-hooks/exhaustive-deps
}

// ======================================================================= nút nổi + khung trợ lý
const seenKey = (k: string) => `aito.assist.seen.${k}`
export function Assistant({ route, crumbs }: { route: string; crumbs: string[] }) {
  const items = useContext(StateCtx)
  const key = guideKey(route)
  const guide = GUIDES[key]
  const live = Object.values(items)
  const tips = live.flatMap(x => x.tips)
  const where = [...crumbs, ...(live.map(x => x.where).sort((a, b) => b.length - a.length)[0] ?? [])]
  const todo = tips.filter(t => t.kind === 'todo' || t.kind === 'err').length
  const [open, setOpen] = useState(false)
  const [q, setQ] = useState('')
  const [faq, setFaq] = useState<number | null>(null)
  // Lần đầu vào màn hình: tự mở giới thiệu một lần
  useEffect(() => {
    try { if (!localStorage.getItem(seenKey(key))) { localStorage.setItem(seenKey(key), '1'); setOpen(true) } } catch { /* bỏ qua */ }
    setFaq(null); setQ('')
  }, [key])
  useEffect(() => {
    if (!open) return
    const k = (e: KeyboardEvent) => { if (e.key === 'Escape') setOpen(false) }
    document.addEventListener('keydown', k); return () => document.removeEventListener('keydown', k)
  }, [open])
  const en = txLang() === 'en'
  const hits = q.trim().length < 2 ? [] : Object.entries(GUIDES).flatMap(([k, gd]) => {
    const needle = q.trim().toLowerCase()
    const rows: { k: string; title: string; text: string }[] = []
    for (const s of gd.steps) if (t2(s).toLowerCase().includes(needle)) rows.push({ k, title: t2(gd.title), text: t2(s) })
    for (const [a, b] of gd.faq ?? []) if ((t2(a) + t2(b)).toLowerCase().includes(needle)) rows.push({ k, title: t2(gd.title), text: `${t2(a)} – ${t2(b)}` })
    if (t2(gd.title).toLowerCase().includes(needle) || t2(gd.purpose).toLowerCase().includes(needle)) rows.unshift({ k, title: t2(gd.title), text: t2(gd.purpose) })
    return rows
  }).slice(0, 12)
  return <>
    <button type="button" className={'assist-fab' + (todo ? ' has' : '') + (open ? ' on' : '')} onClick={() => setOpen(o => !o)}
      aria-expanded={open} title={en ? 'Assistant – what to do here' : 'Trợ lý – hướng dẫn việc cần làm'}>
      <Ico name="assist" size={22} /><span>{en ? 'Assistant' : 'Trợ lý'}</span>{todo > 0 && <b>{todo}</b>}</button>
    {open && <aside className="assist-panel" role="complementary" aria-label={en ? 'Assistant' : 'Trợ lý'}>
      <header><Ico name="assist" size={20} /><h3>{en ? 'Assistant' : 'Trợ lý AitoMonitoring'}</h3>
        <button type="button" className="icon" aria-label={en ? 'Close' : 'Đóng'} onClick={() => setOpen(false)}>×</button></header>
      <div className="assist-body">
        <section><h4>{en ? 'You are here' : 'Bạn đang ở'}</h4>
          <p className="assist-where">{where.map((w, i) => <span key={i}>{w}</span>)}</p>
          <p className="assist-purpose">{t2(guide.purpose)}</p></section>
        {tips.length > 0 && <section><h4>{en ? 'To do now' : 'Việc cần làm ngay'}</h4>
          <ul className="assist">{tips.map((t, i) => <li key={i} className={t.kind}>{t.text}</li>)}</ul></section>}
        <section><h4>{en ? 'How to' : 'Các bước thực hiện'}</h4>
          <ol className="assist-steps">{guide.steps.map((s, i) => <li key={i}>{t2(s)}</li>)}</ol></section>
        {guide.faq && <section><h4>{en ? 'Quick questions' : 'Hỏi nhanh'}</h4>
          {guide.faq.map(([a, b], i) => <div key={i} className="assist-faq">
            <button type="button" className="link" aria-expanded={faq === i} onClick={() => setFaq(faq === i ? null : i)}>{t2(a)}</button>
            {faq === i && <p>{t2(b)}</p>}</div>)}</section>}
        <section><h4>{en ? 'Search the guide' : 'Tìm hướng dẫn'}</h4>
          <input value={q} onChange={e => setQ(e.target.value)} placeholder={en ? 'e.g. coefficient, COM, export…' : 'vd. hệ số, cổng COM, xuất Excel…'} />
          {hits.length > 0 && <ul className="assist-hits">{hits.map((h, i) => <li key={i}>
            <a href={'#/' + h.k}><b>{h.title}</b></a><span>{h.text}</span></li>)}</ul>}
          {q.trim().length >= 2 && hits.length === 0 && <p className="muted small">{en ? 'Nothing found – call the hotline below.' : 'Chưa có hướng dẫn phù hợp – gọi đường dây nóng bên dưới.'}</p>}</section>
      </div>
      <footer><a href="tel:+84867751331"><Ico name="phone" />{en ? 'Hotline' : 'Hỗ trợ trực tiếp'}: +84 867 751 331</a></footer>
    </aside>}
  </>
}

/** "Bạn đang ở" ngay trong màn hình + danh sách việc cần làm; đồng thời gửi cho nút Trợ lý chung. */
export function Where({ path, tips }: { path: string[]; tips?: Tip[] }) {
  useAssist(tips ?? [], path)
  const en = txLang() === 'en'
  return <div className="where">
    <nav className="crumbs" aria-label={en ? 'You are here' : 'Bạn đang ở'}><span className="crumb-k">{en ? 'You are here' : 'Bạn đang ở'}</span>
      {path.map((p, i) => <span key={i} className={i === path.length - 1 ? 'crumb on' : 'crumb'}>{p}</span>)}</nav>
    {tips && tips.length > 0 && <ul className="assist">{tips.map((t, i) => <li key={i} className={t.kind}>{t.text}</li>)}</ul>}
  </div>
}
