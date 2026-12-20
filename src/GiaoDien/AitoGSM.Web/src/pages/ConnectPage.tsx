import { useCallback, useContext, useEffect, useRef, useState, type ReactNode } from 'react'
import { askConfirm } from '../actions'
import { api, type ConnectDevice, type ConnectInfo, type SetupDatalogger } from '../api'
import { LangContext } from '../i18n'
import { readProject, routeOf, saveProject } from '../nav'
import { Icon } from '../icons'
import { Modal } from '../ui'
import { buocKetNoi, phieuChu, phieuHtml, quaThietBi, tomTatKenh, type DongPhieu, type NhomPhieu } from '../ketnoi'
import { gioNgan, kenhChoDuyet, nhanKenh } from '../kenh'

/**
 * Kết nối thiết bị – GD-v3 5.1 (hồ sơ giao diện v3, trang 45–47; chủ dự án 15/12/2026: "AitoGSM cũng chính là một máy chủ…").
 * Thanh 4 bước Chọn thiết bị · Phiếu cài đặt · Tự kiểm tra · Gán cảm biến; bố cục 3 cột:
 *   trái – thẻ thiết bị truyền tin xếp dọc (USR-M100 4G · USR-M300 · Máy tính thu thập · Nhập tay / tệp);
 *   giữa – PHIẾU CÀI ĐẶT: từng ô ghi đúng tên trên trang cài đặt của thiết bị, nút Chép; «Chép cả phiếu» / «In phiếu (PDF)» không kèm mật khẩu;
 *   phải – TỰ KIỂM TRA (chạy trực tiếp): Gateway nối máy chủ · Tìm thấy datalogger · Có số liệu · Gán cảm biến → «Gán ngay» mở Cài đặt › Cảm biến & kênh.
 * Chỉ ĐỌC trạng thái thiết bị – không đổi tài khoản / topic MQTT đang chạy (trừ nút «Cấp mật khẩu» khi thiết bị chưa có, có hỏi lại). Chỉ AITOGY.
 * Từ điển vi/en riêng (CO_TU_DIEN_RIENG).
 */
type Path = 'm100' | 'm300' | 'pc' | 'manual'
interface M100Cfg {
  gatewayId: string; projectId: string; pollSeconds: number
  mqtt: { server: string; port: number; version: string; clientId: string; username: string; password: string; keepAlive: number; will: { topic: string; payload: string; qos: number } }
  ports: { port: string; baudRate: number; dataBits: number; parity: string; stopBits: number; publishTopic: string; subscribeTopic: string; qos: number; loggers: { serial: string; loggerId: number | null }[] }[]
}
interface M300Cfg { mqtt?: { serverUrl?: string; clientId?: string; username?: string; telemetryTopic?: string; heartbeatTopic?: string }; https?: { telemetryUrl?: string; configUrl?: string }; devices?: unknown[] }

const T = {
  vi: {
    techBtn: 'Thông số cho kỹ thuật viên', add: 'Thêm thiết bị', devCap: 'Thiết bị truyền tin',
    steps: ['Chọn thiết bị', 'Phiếu cài đặt', 'Tự kiểm tra', 'Gán cảm biến'],
    paths: {
      m100: ['USR-M100 4G', 'Máy chủ hỏi ADL-200A theo chu kỳ'],
      m300: ['USR-M300', 'Gateway tự đo và gửi'],
      pc: ['Máy tính thu thập', 'LAN / RS-485 tại công trường'],
      manual: ['Nhập tay / tệp', 'Excel, CSV theo đợt đo'],
    } as Record<Path, [string, string]>,
    count: (on: number, n: number) => n === 0 ? 'Chưa có' : `${on}/${n} trực tuyến`,
    sheet: 'Phiếu cài đặt', copy: 'Chép', copied: 'Đã chép', copyAll: 'Chép cả phiếu', print: 'In phiếu (PDF)', view: 'Xem', hide: 'Ẩn', star: 'ô quan trọng nhất',
    passHint: 'Mỗi lần xem được ghi nhật ký', noPass: 'Chưa có mật khẩu', makePass: 'Cấp mật khẩu',
    makePassQ: (c: string) => `Cấp mật khẩu MQTT mới cho ${c}? Mật khẩu cũ (nếu có) hết hiệu lực ngay – phải nhập lại vào thiết bị.`,
    printFoot: 'Phiếu không kèm mật khẩu – xem mật khẩu trên trang Kết nối thiết bị (mỗi lần xem được ghi nhật ký).',
    secSerial: 'Cổng nối tiếp – Port1 và Port2', secMqtt: 'MQTT', secTopic: 'Topic – Port1 (Port2 tương tự)', more: 'Chi tiết theo trang cài đặt USR-M100',
    lServer: 'Server : port', lUser: 'User name', lData: 'Data / Parity / Stop', lPub: 'Publish (gửi lên)', lSub: 'Subscribe (nhận lệnh)', lCarry: 'Kèm topic vào dữ liệu (Carry topic)',
    off: 'TẮT', on: 'BẬT',
    hint: {
      port1: 'Port1 là cổng RS232/485 – phải chọn RS485', ssl: 'Thiết bị không xác thực chứng chỉ máy chủ', carry: 'Nếu bật, ADL-200A báo lỗi NAK',
      srv: 'Ô ghi «IP» nhưng nhận tên miền', cred: 'Phải bật thì mới hiện Username / Password', withoutTopic: 'Chọn Without Topic – nếu không ADL-200A báo NAK',
      socket: 'Mặc định là TCP Server cổng 23 (nghe trên đường 4G) – phải chuyển None', bind: (p: string) => `Binding port: ${p} · Transparent transmission`,
    },
    mLogin: 'Mở trang cài đặt của M100', mLoginHint: 'Cắm cáp mạng vào cổng LAN của M100, đặt IP máy tính 192.168.0.10 / 255.255.255.0, đăng nhập admin / admin (đổi mật khẩu sau).',
    mWill: 'Last will (báo mất kết nối)', mSocket: 'Đóng cổng 23 mở ra 4G – Uart1 › Socket A', mWire: 'Đấu nối & DIP của ADL-200A',
    wireAB: 'A ↔ A, B ↔ B (dây xoắn đôi, có chống nhiễu)', dip: 'DIP 3–5 = ID logger · DIP 2 = OFF',
    finish: 'Bấm Save&Apply rồi khởi động lại ở System › Management › Restart. Đèn NET sáng liên tục = đã có 4G.',
    m300Steps: ['Tải chương trình Node-RED cho gateway này', 'Trên M300: bật Node-RED → Import tệp vừa tải → Deploy. M300 tự tải cấu hình và mật khẩu qua HTTPS.'],
    download: 'Tải chương trình Node-RED', fields300: 'Thông số (M300 tự nhận – để đối chiếu)',
    pcSteps: ['Tải bộ cài máy thu thập', 'Mở tệp trên PC công trường, bấm Yes: chương trình tự cài thành dịch vụ và tự dò datalogger.', 'Máy tự hiện ở đây sau khoảng 1 phút.'],
    downloadPc: 'Tải bộ cài (Windows)', machines: 'Máy thu thập đã nối',
    manualText: 'Không có thiết bị truyền tin: gõ số liệu theo đợt đo hoặc nhập tệp Excel / CSV / TOA5.', manualGo: 'Mở Nhập số liệu',
    none: 'Chưa khai báo thiết bị này.', declare: 'Khai báo ở Cài đặt › Dự án', declareHint: 'Mở dự án → bước Truyền tin → chọn thiết bị → Lưu. Sau đó quay lại đây, phiếu cài đặt hiện sẵn.',
    addTitle: 'Thêm thiết bị mới', addHint: 'Chọn loại thiết bị ở cột trái, rồi khai báo trong Cài đặt › Dự án › Truyền tin. Sau khi lưu, phiếu cài đặt và Tự kiểm tra hiện ở đây.',
    check: 'Tự kiểm tra', live: 'chạy trực tiếp', waiting: 'đang chờ…',
    chk: {
      gw: 'Gateway nối máy chủ', pc: 'Máy thu thập nối máy chủ', lg: 'Tìm thấy datalogger', data: 'Có số liệu', assign: 'Gán cảm biến',
      online: 'Trực tuyến', never: 'Chưa liên lạc lần nào', offline: (t: string) => `Mất kết nối · lần cuối ${t}`,
      port: 'cổng', notScanned: (n: number) => `Chưa dò · đã khai ${n} datalogger`, answer: (t: string) => `Datalogger có trả lời · lần cuối ${t}`,
      lgN: (n: number) => `${n} datalogger`,
      dataOk: (n: number, t: string, k: string) => `${n} kênh có số liệu · lần cuối ${t} · kênh ${k}`, dataNone: 'Chưa có số liệu',
      todo: (n: number) => `${n} kênh có số liệu chưa gán`, done: (n: number) => `${n} kênh đã gán cảm biến`, nothing: 'Chưa có kênh có số liệu',
      fixLink: 'Kiểm tra: nguồn 12 V, đèn NET sáng liên tục (SIM còn data), Server – Port – User name – Password – SSL đúng như phiếu, đã Save & Apply và khởi động lại.',
      fixPc: 'Kiểm tra: PC bật và có Internet, dịch vụ AitoCollector đang chạy.',
      fixAnswer: 'Gateway đã trực tuyến nên lỗi ở phía datalogger: nguồn datalogger, dây A/B RS-485, ID logger, cổng 38400-8-N-1, Subscribe «Without Topic».',
      fixLg: 'Dây A–A, B–B; DIP 2 = OFF; logger có nguồn; cổng M100 38400 8N1; Carry topic TẮT.',
      fixData: 'Bấm «Đo ngay», chờ 1–2 phút.',
    },
    assignNow: 'Gán ngay', declareLg: (p: string, id: number) => `Khai báo ${p} · ID ${id}`, declareLgHint: 'Datalogger dò thấy nhưng chưa khai báo – mở bước Datalogger của dự án, điền sẵn cổng, ID, serial',
    discover: 'Dò datalogger', measure: 'Đo ngay', discSent: (s: number) => `Đang dò ID 1–7 trên COM1 và COM2 (khoảng ${s} giây)…`, sent: 'Đã gửi lệnh đo – số liệu hiện sau khoảng 1–2 phút.',
    all: 'Tất cả thiết bị truyền tin', model: 'Loại', project: 'Dự án', last: 'Liên lạc cuối', open: 'Mở',
    techTitle: 'Thông số cho kỹ thuật viên', techPrint: 'In tờ này', close: 'Đóng', server: 'Máy chủ AitoGSM', base: 'Địa chỉ web / API', mqttAddr: 'MQTT (gateway)', topicRoot: 'Gốc chủ đề',
    api: 'Các cổng nhận dữ liệu', method: 'Kiểu', path: 'Đường dẫn', auth: 'Xác thực', device: 'Thiết bị',
    ago: (m: number) => m < 1 ? 'vừa xong' : m < 60 ? `${m} phút trước` : m < 1440 ? `${Math.round(m / 60)} giờ trước` : `${Math.round(m / 1440)} ngày trước`,
  },
  en: {
    techBtn: 'Technician sheet', add: 'Add device', devCap: 'Transmission devices',
    steps: ['Choose device', 'Setup sheet', 'Self-check', 'Assign sensors'],
    paths: {
      m100: ['USR-M100 4G', 'Server polls the ADL-200A on schedule'],
      m300: ['USR-M300', 'Gateway measures and sends'],
      pc: ['Collector PC', 'LAN / RS-485 on site'],
      manual: ['Manual / file', 'Excel, CSV per survey'],
    } as Record<Path, [string, string]>,
    count: (on: number, n: number) => n === 0 ? 'None yet' : `${on}/${n} online`,
    sheet: 'Setup sheet', copy: 'Copy', copied: 'Copied', copyAll: 'Copy whole sheet', print: 'Print sheet (PDF)', view: 'View', hide: 'Hide', star: 'most important field',
    passHint: 'Every view is logged', noPass: 'No password yet', makePass: 'Issue password',
    makePassQ: (c: string) => `Issue a new MQTT password for ${c}? Any old password stops working at once – enter the new one in the device.`,
    printFoot: 'The sheet does not include the password – view it on the Device connection page (every view is logged).',
    secSerial: 'Serial ports – Port1 and Port2', secMqtt: 'MQTT', secTopic: 'Topic – Port1 (Port2 likewise)', more: 'Details per USR-M100 setup page',
    lServer: 'Server : port', lUser: 'User name', lData: 'Data / Parity / Stop', lPub: 'Publish (uplink)', lSub: 'Subscribe (commands)', lCarry: 'Carry topic in data',
    off: 'OFF', on: 'ON',
    hint: {
      port1: 'Port1 is RS232/485 – choose RS485', ssl: 'The device does not verify the server certificate', carry: 'If on, the ADL-200A answers NAK',
      srv: 'Labelled «IP» but accepts a domain name', cred: 'Turn on to show Username / Password', withoutTopic: 'Choose Without Topic – otherwise the ADL-200A answers NAK',
      socket: 'Default is TCP Server port 23 (listening on 4G) – set to None', bind: (p: string) => `Binding port: ${p} · Transparent transmission`,
    },
    mLogin: 'Open the M100 web page', mLoginHint: 'Connect a LAN cable to the M100, set the computer IP to 192.168.0.10 / 255.255.255.0, sign in with admin / admin (change it later).',
    mWill: 'Last will (offline notice)', mSocket: 'Close port 23 open to 4G – Uart1 › Socket A', mWire: 'ADL-200A wiring & DIP',
    wireAB: 'A ↔ A, B ↔ B (shielded twisted pair)', dip: 'DIP 3–5 = logger ID · DIP 2 = OFF',
    finish: 'Press Save&Apply, then restart at System › Management › Restart. NET LED steady on = 4G connected.',
    m300Steps: ['Download the Node-RED program for this gateway', 'On the M300: enable Node-RED → Import the file → Deploy. The M300 fetches its configuration and password over HTTPS.'],
    download: 'Download Node-RED program', fields300: 'Parameters (fetched by the M300 – for reference)',
    pcSteps: ['Download the collector installer', 'Run it on the site PC and press Yes: it installs as a service and discovers dataloggers.', 'The PC shows up here within about a minute.'],
    downloadPc: 'Download installer (Windows)', machines: 'Connected collectors',
    manualText: 'No transmission device: type values per survey or import an Excel / CSV / TOA5 file.', manualGo: 'Open Data import',
    none: 'No device of this type yet.', declare: 'Declare in Settings › Project', declareHint: 'Open the project → Transmission step → choose the device → Save. Then come back – the setup sheet is ready.',
    addTitle: 'Add a new device', addHint: 'Choose the device type on the left, then declare it in Settings › Project › Transmission. After saving, the setup sheet and Self-check appear here.',
    check: 'Self-check', live: 'live', waiting: 'waiting…',
    chk: {
      gw: 'Gateway connected to server', pc: 'Collector connected to server', lg: 'Datalogger found', data: 'Data received', assign: 'Assign sensors',
      online: 'Online', never: 'Never connected', offline: (t: string) => `Offline · last ${t}`,
      port: 'port', notScanned: (n: number) => `Not scanned · ${n} datalogger(s) declared`, answer: (t: string) => `Datalogger responding · last ${t}`,
      lgN: (n: number) => `${n} datalogger(s)`,
      dataOk: (n: number, t: string, k: string) => `${n} channel(s) with data · last ${t} · channel ${k}`, dataNone: 'No data yet',
      todo: (n: number) => `${n} channel(s) with data not assigned`, done: (n: number) => `${n} channel(s) assigned`, nothing: 'No channel with data yet',
      fixLink: 'Check: 12 V power, NET LED steady (SIM has data), Server – Port – User name – Password – SSL exactly as on the sheet, Save & Apply and restart.',
      fixPc: 'Check: the PC is on and online, the AitoCollector service is running.',
      fixAnswer: 'The gateway is online, so the fault is on the datalogger side: power, RS-485 A/B wiring, logger ID, port 38400-8-N-1, Subscribe «Without Topic».',
      fixLg: 'Wires A–A, B–B; DIP 2 = OFF; logger powered; M100 port 38400 8N1; Carry topic OFF.',
      fixData: 'Press «Measure now» and wait 1–2 minutes.',
    },
    assignNow: 'Assign now', declareLg: (p: string, id: number) => `Declare ${p} · ID ${id}`, declareLgHint: 'Datalogger found but not declared – open the project Datalogger step with port, ID and serial filled in',
    discover: 'Scan dataloggers', measure: 'Measure now', discSent: (s: number) => `Scanning IDs 1–7 on COM1 and COM2 (about ${s} s)…`, sent: 'Measure command sent – data appears in about 1–2 minutes.',
    all: 'All transmission devices', model: 'Model', project: 'Project', last: 'Last contact', open: 'Open',
    techTitle: 'Technician sheet', techPrint: 'Print this sheet', close: 'Close', server: 'AitoGSM server', base: 'Web / API address', mqttAddr: 'MQTT (gateways)', topicRoot: 'Topic root',
    api: 'Data intake endpoints', method: 'Method', path: 'Path', auth: 'Authentication', device: 'Device',
    ago: (m: number) => m < 1 ? 'just now' : m < 60 ? `${m} min ago` : m < 1440 ? `${Math.round(m / 60)} h ago` : `${Math.round(m / 1440)} d ago`,
  },
}
type Dict = typeof T.vi

const pathOf = (d: ConnectDevice): Path | null => d.kind === 'COLLECTOR' ? 'pc' : d.model === 'USR-M100' ? 'm100' : d.model === 'USR-M300' ? 'm300' : null
const KEY = 'aito.connect.path'
const PATHS: Path[] = ['m100', 'm300', 'pc', 'manual']

/** In RIÊNG tờ phiếu (không in cả trang): khung ẩn chứa tài liệu độc lập → hộp in của trình duyệt (chọn «Lưu thành PDF»). */
function inRieng(html: string) {
  const f = document.createElement('iframe')
  f.setAttribute('aria-hidden', 'true')
  Object.assign(f.style, { position: 'fixed', right: '0', bottom: '0', width: '0', height: '0', border: '0' })
  f.onload = () => { try { f.contentWindow?.focus(); f.contentWindow?.print() } finally { window.setTimeout(() => f.remove(), 60_000) } }
  f.srcdoc = html
  document.body.appendChild(f)
}

export function ConnectPage({ go }: { go: (route: string) => void }) {
  const lang = useContext(LangContext)
  const L = lang === 'en' ? T.en : T.vi
  const [info, setInfo] = useState<ConnectInfo | null>(null)
  const [dev, setDev] = useState<{ serverTimeUtc: string; devices: ConnectDevice[] } | null>(null)
  const [path, setPath] = useState<Path>(() => { try { const v = localStorage.getItem(KEY); return v === 'm300' || v === 'pc' || v === 'manual' ? v : 'm100' } catch { return 'm100' } })
  const [selId, setSelId] = useState<string | null>(null)
  const [adding, setAdding] = useState(false)
  const [err, setErr] = useState<string | null>(null)
  const [note, setNote] = useState<string | null>(null)
  const [tech, setTech] = useState(false)
  const [sheetGroups, setSheetGroups] = useState<NhomPhieu[]>([])
  const refs = { left: useRef<HTMLDivElement>(null), mid: useRef<HTMLDivElement>(null), right: useRef<HTMLDivElement>(null) }

  const load = useCallback(async () => {
    try { const [a, b] = await Promise.all([api.connectInfo(), api.connectDevices()]); setInfo(a); setDev(b); setErr(null) }
    catch (e) { setErr((e as Error).message) }
  }, [])
  useEffect(() => {
    void load()
    const t = window.setInterval(() => { if (document.visibilityState === 'visible') void load() }, 10000) // đang lắp đặt: trạng thái phải theo kịp
    return () => window.clearInterval(t)
  }, [load])

  const devices = (dev?.devices ?? []).filter(d => pathOf(d) !== null) // WECON ẩn (QĐ 15/12/2026)
  const of = (p: Path) => devices.filter(d => pathOf(d) === p)
  const list = path === 'manual' ? [] : of(path)
  const sel = adding ? null : list.find(d => d.id === selId) ?? list.find(d => !d.online) ?? list[0] ?? null
  const now = dev ? new Date(dev.serverTimeUtc).getTime() : Date.now()
  const ago = (t: string | null | undefined) => t ? L.ago(Math.max(0, Math.round((now - new Date(t).getTime()) / 60000))) : '—'
  const choose = (p: Path) => { setPath(p); setSelId(null); setNote(null); setSheetGroups([]); try { localStorage.setItem(KEY, p) } catch { /* bỏ qua */ } }

  // Kênh của các datalogger đi qua thiết bị đang chọn (Có số liệu / Gán cảm biến) – làm mới 30 giây
  const [setup, setSetup] = useState<{ projectId: string; loggers: SetupDatalogger[]; pending: Set<string> } | null>(null)
  const pid = sel?.projectId ?? null
  useEffect(() => {
    if (!pid) { setSetup(null); return }
    let alive = true
    const run = async () => {
      try {
        const [loggers, changes] = await Promise.all([api.setup(pid), api.setupChanges(pid).catch(() => [])])
        const pc = changes.find(c => c.status === 'PENDING')
        const plan = pc ? await api.setupChangePlan(pc.changeId).catch(() => null) : null
        if (alive) setSetup({ projectId: pid, loggers, pending: kenhChoDuyet(plan, loggers) })
      } catch { /* tạm lỗi mạng: giữ kết quả trước */ }
    }
    void run()
    const t = window.setInterval(() => { if (document.visibilityState === 'visible') void run() }, 30000)
    return () => { alive = false; window.clearInterval(t) }
  }, [pid])
  const mine = sel && setup?.projectId === sel.projectId ? quaThietBi(setup.loggers, sel.kind, sel.id) : null
  const tom = mine ? tomTatKenh(mine, setup?.pending) : null
  const found = sel?.discovery?.found ?? []
  const gatewayOk = !!sel && (sel.online || !!sel.mqttOnline)
  const loggerOk = !!sel && (found.length > 0 || (path === 'm100' ? !!sel.loggerAnswering : (mine?.length ?? 0) > 0))
  const steps = buocKetNoi({ chon: !!sel, gatewayOk, loggerOk, dataOk: (tom?.kenhCoSo ?? 0) > 0, chuaGan: tom?.chuaGan.length ?? 0, daGan: tom?.daGan ?? 0 })
  const assignNow = () => {
    const c = tom?.chuaGan[0]
    if (!sel?.projectId) return
    saveProject(sel.projectId)
    go(routeOf('cai-dat/cam-bien', { p: sel.projectId, gan: c ? `${c.dataloggerId}|${c.code}` : null }))
  }
  const stepClick = (i: number) => {
    if (i === 4) { assignNow(); return }
    const r = i === 1 ? refs.left : i === 2 ? refs.mid : refs.right
    r.current?.scrollIntoView({ behavior: 'smooth', block: 'start' })
  }
  const project = sel?.projectId ?? readProject()

  return <div className="cn3">
    {err && <div className="alert err">{err}</div>}
    <div className="cn3-head">
      <span className="grow" />
      <button type="button" onClick={() => setTech(true)}><Icon name="ClipboardList" />{L.techBtn}</button>
      <button type="button" className="primary" onClick={() => { setAdding(true); setNote(null); refs.left.current?.scrollIntoView({ behavior: 'smooth', block: 'start' }) }}>
        <Icon name="Plus" />{L.add}</button>
    </div>

    <ol className="cn3-steps">{L.steps.map((s, i) => { const done = steps.done[i]; const on = !done && steps.hienTai === i + 1
      return <li key={s} className={done ? 'done' : on ? 'on' : ''}>
        <button type="button" onClick={() => stepClick(i + 1)} aria-current={on ? 'step' : undefined}>
          <span className="n">{done ? <Icon name="CircleCheck" size={18} /> : i + 1}</span>{s}</button></li> })}</ol>

    <div className={'cn3-grid' + (path === 'manual' || !sel ? ' two' : '')}>
      <div className="cn3-left" ref={refs.left}>
        <div className="cn3-cap">{L.devCap}</div>
        {PATHS.map(p => {
          const n = p === 'manual' ? [] : of(p); const on = n.filter(d => d.online).length
          const cls = n.length === 0 ? 'muted' : on === n.length ? 'ok-text' : 'warn-text'
          return <button key={p} type="button" className={'cn3-card' + (p === path ? ' on' : '')} aria-pressed={p === path} onClick={() => choose(p)}>
            <b>{L.paths[p][0]}</b><span className="muted">{L.paths[p][1]}</span>
            {p !== 'manual' && <span className={'cn3-count ' + cls}>{L.count(on, n.length)}</span>}
          </button>
        })}
        {!adding && list.length > 1 && <div className="cn3-devs">{list.map(d => <button key={d.id} type="button" className={'cn3-dev' + (sel?.id === d.id ? ' on' : '')} onClick={() => setSelId(d.id)}>
          <span className={'cn-dot ' + (d.online ? 'on' : 'off')} /> <b className="mono">{d.code}</b> <small className="muted">{d.projects.join(', ')}</small></button>)}</div>}
      </div>

      <div className="cn3-mid" ref={refs.mid}>
        {note && <div className="alert ok" role="status">{note}</div>}
        {adding ? <section className="card cn3-sheet">
          <h3>{L.addTitle} · {L.paths[path][0]}</h3><p className="muted">{L.addHint}</p>
          <div className="actions">
            <button type="button" onClick={() => setAdding(false)}>{L.close}</button>
            {path === 'manual' ? <button type="button" className="primary" onClick={() => go('cai-dat/nhap-so-lieu')}>{L.manualGo}</button>
              : <button type="button" className="primary" onClick={() => go(project ? routeOf('cai-dat', { da: project }) : 'cai-dat')}>{L.declare}</button>}
          </div>
        </section>
        : path === 'manual' ? <section className="card cn3-sheet">
          <h3>{L.paths.manual[0]}</h3><p className="muted">{L.manualText}</p>
          <div className="actions"><button type="button" className="primary" onClick={() => go('cai-dat/nhap-so-lieu')}><Icon name="FileSpreadsheet" />{L.manualGo}</button></div>
        </section>
        : list.length === 0 && path !== 'pc' ? <section className="card cn3-sheet">
          <p><b>{L.none}</b></p><p className="muted">{L.declareHint}</p>
          <div className="actions"><button type="button" className="primary" onClick={() => go(project ? routeOf('cai-dat', { da: project }) : 'cai-dat')}>{L.declare}</button></div>
        </section>
        : <>
          {path === 'm100' && sel && <M100Sheet key={sel.id} L={L} d={sel} onGroups={setSheetGroups} setErr={setErr} />}
          {path === 'm300' && sel && <M300Sheet key={sel.id} L={L} d={sel} onGroups={setSheetGroups} />}
          {path === 'pc' && <PcSheet L={L} machines={list} ago={ago} onGroups={setSheetGroups} />}
        </>}
      </div>

      {sel && !adding && path !== 'manual' && <div className="cn3-right" ref={refs.right}>
        <Checks L={L} path={path} d={sel} ago={ago} tom={tom} mine={mine} gatewayOk={gatewayOk} loggerOk={loggerOk} setNote={setNote} setErr={setErr} reload={load}
          assignNow={assignNow} go={go} />
      </div>}
    </div>

    <details className="card cn-all">
      <summary><b>{L.all}</b> {dev && <span className="tag">{L.count(devices.filter(d => d.online).length, devices.length)}</span>}</summary>
      <div className="scroll"><table className="grid small"><thead><tr><th /><th>{L.model}</th><th>{L.project}</th><th>{L.last}</th><th /></tr></thead>
        <tbody>{devices.map(d => <tr key={d.kind + d.id} className={d.online ? '' : 'tl-bad'}>
          <td><span className={'cn-dot ' + (d.online ? 'on' : 'off')} /> <b className="mono">{d.code}</b></td>
          <td>{d.model}{d.version ? ` · ${d.version}` : ''}</td><td className="mono">{d.projects.join(', ') || '—'}</td><td>{ago(d.lastSeenAtUtc)}</td>
          <td><button type="button" className="small" title={L.open} aria-label={L.open} onClick={() => { const p = pathOf(d); if (p) { choose(p); setAdding(false); setSelId(d.id); window.scrollTo({ top: 0, behavior: 'smooth' }) } }}>
            <Icon name="ArrowRight" size={14} /></button></td>
        </tr>)}</tbody></table></div>
    </details>

    {tech && <TechSheet L={L} info={info} d={sel} groups={sheetGroups} onClose={() => setTech(false)} />}
  </div>
}

function CopyBtn({ L, v, label }: { L: Dict; v: string; label?: string }) {
  const [ok, setOk] = useState(false)
  return <button type="button" className="small cn-copy" onClick={async () => { try { await navigator.clipboard.writeText(v); setOk(true); window.setTimeout(() => setOk(false), 1500) } catch { /* bỏ qua */ } }}>
    <Icon name={ok ? 'CircleCheck' : 'Copy'} size={14} />{ok ? L.copied : label ?? L.copy}</button>
}

/** Một dòng của phiếu: tên ô đúng như trên thiết bị · giá trị · ghi chú · Chép. */
function Row({ L, r }: { L: Dict; r: DongPhieu }) {
  return <div className="cn3-row">
    <span className="cn3-lbl">{r.star && <span className="cn3-star" title={L.star}>★</span>}{r.label}</span>
    <span className="cn3-val"><code>{r.value}</code>{r.hint && <small className="muted">{r.hint}</small>}</span>
    <span className="cn3-act"><CopyBtn L={L} v={r.value} /></span>
  </div>
}

/** Mật khẩu MQTT: không nằm trong phiếu; bấm Xem → máy chủ trả + ghi nhật ký, hiện 30 giây rồi tự ẩn. Chép cả phiếu / In phiếu không kèm mật khẩu. */
function PasswordRow({ L, d, fresh }: { L: Dict; d: ConnectDevice; fresh: string | null }) {
  const [pw, setPw] = useState<string | null>(fresh)
  const [err, setErr] = useState<string | null>(null)
  useEffect(() => { setPw(fresh) }, [fresh])
  useEffect(() => { if (!pw) return; const t = window.setTimeout(() => setPw(null), 30_000); return () => window.clearTimeout(t) }, [pw])
  const view = async () => {
    if (!d.projectId) return
    try { const r = await api.viewGatewayMqtt(d.projectId, d.id); setPw(r.mqttPassword); setErr(null) } catch (e) { setErr((e as Error).message) }
  }
  return <div className="cn3-row">
    <span className="cn3-lbl"><span className="cn3-star" title={L.star}>★</span>Password</span>
    <span className="cn3-val"><code>{pw ?? '•••••••••••••'}</code><small className={err ? 'err-text' : 'muted'}>{err ?? L.passHint}</small></span>
    <span className="cn3-act">{pw ? <><button type="button" className="small" onClick={() => setPw(null)}>{L.hide}</button><CopyBtn L={L} v={pw} /></>
      : <button type="button" className="small" onClick={() => void view()}><Icon name="Eye" size={14} />{L.view}</button>}</span>
  </div>
}

function useConfig<C>(d: ConnectDevice) {
  const [cfg, setCfg] = useState<C | null>(null)
  const [err, setErr] = useState<string | null>(null)
  const reload = useCallback(async () => {
    if (!d.projectId) return
    try { setCfg(JSON.parse(await api.gatewayConfigText(d.projectId, d.id)) as C); setErr(null) } catch (e) { setErr((e as Error).message) }
  }, [d.projectId, d.id])
  useEffect(() => { void reload() }, [reload])
  return { cfg, err, reload }
}

/** Đầu phiếu: tên phiếu · Chép cả phiếu (copy) · In phiếu (PDF) (printer – chỉ in phiếu). */
function SheetHead({ L, title, groups }: { L: Dict; title: string; groups: NhomPhieu[] }) {
  const lang = useContext(LangContext)
  return <div className="cn3-sheet-head"><h3>{title}</h3><span className="grow" />
    <CopyBtn L={L} v={phieuChu(title, groups)} label={L.copyAll} />
    <button type="button" className="small" onClick={() => inRieng(phieuHtml(title, groups, L.printFoot, lang))}><Icon name="Printer" size={14} />{L.print}</button>
  </div>
}

function Groups({ L, groups, pass }: { L: Dict; groups: NhomPhieu[]; pass?: ReactNode }) {
  return <>{groups.map(g => <div key={g.title} className="cn3-grp"><h4>{g.title}</h4>{g.rows.map(r => r.secret ? (pass ? <div key={r.label}>{pass}</div> : null) : <Row key={r.label} L={L} r={r} />)}</div>)}</>
}

function M100Sheet({ L, d, onGroups, setErr }: { L: Dict; d: ConnectDevice; onGroups: (g: NhomPhieu[]) => void; setErr: (s: string | null) => void }) {
  const { cfg, err, reload } = useConfig<M100Cfg>(d)
  const [pass, setPass] = useState<string | null>(null)
  const m = cfg?.mqtt
  const p1 = cfg?.ports[0]
  const groups: NhomPhieu[] = !cfg || !m ? [] : [
    { title: L.secSerial, rows: [
      { label: 'Baud rate', value: String(p1?.baudRate ?? 38400), star: true },
      { label: L.lData, value: `${p1?.dataBits ?? 8} / ${p1?.parity ?? 'None'} / ${p1?.stopBits ?? 1}` },
      { label: 'Port1 – Serial type', value: 'RS485', hint: L.hint.port1, star: true }] },
    { title: L.secMqtt, rows: [
      { label: L.lServer, value: `${m.server} : ${m.port}`, star: true },
      { label: 'Client ID', value: m.clientId, star: true },
      { label: L.lUser, value: m.username, star: true },
      { label: 'Password', value: '', secret: true, star: true },
      { label: 'SSL/TLS', value: 'TLSv1.2 · verify: None', hint: L.hint.ssl }] },
    { title: L.secTopic, rows: [
      { label: L.lPub, value: p1?.publishTopic ?? '', star: true },
      { label: L.lSub, value: p1?.subscribeTopic ?? '', star: true },
      { label: L.lCarry, value: L.off, hint: L.hint.carry, star: true }] },
  ]
  const more: NhomPhieu[] = !cfg || !m ? [] : [
    { title: L.mLogin, rows: [{ label: 'URL', value: 'http://192.168.0.7', hint: L.mLoginHint }] },
    { title: 'Gateway › MQTT Gateway', rows: [
      { label: 'Enable MQTT', value: L.on }, { label: 'MQTT Version', value: m.version }, { label: 'Server Address (IP)', value: m.server, hint: L.hint.srv },
      { label: 'Remote port', value: String(m.port) }, { label: 'User Credentials', value: L.on, hint: L.hint.cred }, { label: 'Keep alive', value: String(m.keepAlive) },
      { label: 'Clean session', value: L.on }, { label: 'Flow control', value: 'None' }] },
    { title: 'Publish / Subscribe', rows: [
      ...cfg.ports.map((p, k) => ({ label: `Publish ${k + 1} → Port${k + 1}`, value: p.publishTopic, hint: `${L.hint.bind(`Port${k + 1}`)} · QoS ${p.qos} · Retain OFF` })),
      { label: 'Subscribe – Transmission Mode', value: 'Without Topic', hint: L.hint.withoutTopic },
      ...cfg.ports.map((p, k) => ({ label: `Subscribe ${k + 1} → Port${k + 1}`, value: p.subscribeTopic, hint: `QoS ${p.qos}` }))] },
    { title: L.mWill, rows: [{ label: 'Will topic', value: m.will.topic }, { label: 'Will message', value: m.will.payload, hint: `QoS ${m.will.qos} · Retain OFF` }] },
    { title: L.mSocket, rows: [{ label: 'Socket A – Work mode', value: 'None', hint: L.hint.socket }] },
    { title: L.mWire, rows: [{ label: 'RS485', value: L.wireAB }, { label: 'DIP', value: L.dip }, { label: 'ADL-200A', value: '38400 · 8N1' }, { label: 'Save & Apply', value: L.finish }] },
  ]
  const key = JSON.stringify(groups)
  useEffect(() => { onGroups(JSON.parse(key) as NhomPhieu[]) }, [key, onGroups])
  if (err) return <div className="alert err">{err}</div>
  if (!cfg || !m) return <section className="card muted">…</section>
  // B1 (16/12/2026): phiếu không chứa mật khẩu; "(ẩn …)" = đã có mật khẩu, xem qua nút Xem (ghi nhật ký, tự ẩn sau 30 s).
  const hasPass = pass !== null || (!!m.password && m.password.startsWith('(ẩn')) // i18n-bo-qua: dấu hiệu máy chủ trả về
  const passRow = hasPass ? <PasswordRow L={L} d={d} fresh={pass} />
    : <div className="cn3-row"><span className="cn3-lbl"><span className="cn3-star">★</span>Password</span><span className="cn3-val err-text">{L.noPass}</span>
      <span className="cn3-act"><button type="button" className="small primary" onClick={async () => {
        if (!d.projectId || !await askConfirm(L.makePassQ(d.code), { okLabel: L.makePass })) return
        try { const r = await api.resetGatewayMqtt(d.projectId, d.id); setPass(r.mqttPassword); void reload() } catch (e) { setErr((e as Error).message) } }}>{L.makePass}</button></span></div>
  const title = `${L.sheet} · ${d.code}`
  return <section className="card cn3-sheet">
    <SheetHead L={L} title={title} groups={[...groups, ...more]} />
    <Groups L={L} groups={groups} pass={passRow} />
    <details className="cn3-more"><summary>{L.more}</summary><Groups L={L} groups={more} /></details>
  </section>
}

function M300Sheet({ L, d, onGroups }: { L: Dict; d: ConnectDevice; onGroups: (g: NhomPhieu[]) => void }) {
  const { cfg, err } = useConfig<M300Cfg>(d)
  const rows: DongPhieu[] = [
    ...(cfg?.mqtt?.serverUrl ? [{ label: 'MQTT server', value: cfg.mqtt.serverUrl, star: true }] : []),
    ...(cfg?.mqtt?.clientId ? [{ label: 'Client ID', value: cfg.mqtt.clientId }] : []),
    ...(cfg?.mqtt?.username ? [{ label: L.lUser, value: cfg.mqtt.username }] : []),
    ...(cfg?.mqtt?.telemetryTopic ? [{ label: 'Telemetry topic', value: cfg.mqtt.telemetryTopic }] : []),
    ...(cfg?.https?.configUrl ? [{ label: 'Config URL', value: cfg.https.configUrl }] : []),
  ]
  const groups: NhomPhieu[] = rows.length ? [{ title: L.fields300, rows }] : []
  const key = JSON.stringify(groups)
  useEffect(() => { onGroups(JSON.parse(key) as NhomPhieu[]) }, [key, onGroups])
  if (err) return <div className="alert err">{err}</div>
  return <section className="card cn3-sheet">
    <SheetHead L={L} title={`${L.sheet} · ${d.code}`} groups={groups} />
    <ol className="cn-steps">
      <li><b>{L.m300Steps[0]}</b><p><a className="button" href={`/api/v1/projects/${d.projectId}/gateways/${d.id}/node-red-flow`} download><Icon name="Download" size={14} />{L.download}</a></p></li>
      <li><b>{L.m300Steps[1]}</b></li>
    </ol>
    <Groups L={L} groups={groups} />
  </section>
}

function PcSheet({ L, machines, ago, onGroups }: { L: Dict; machines: ConnectDevice[]; ago: (t: string | null) => string; onGroups: (g: NhomPhieu[]) => void }) {
  const url = `${window.location.origin}/tai-ve/aito-collector.exe`
  const groups: NhomPhieu[] = [{ title: L.pcSteps[0], rows: [{ label: 'Link', value: url, star: true }] }]
  const key = JSON.stringify(groups)
  useEffect(() => { onGroups(JSON.parse(key) as NhomPhieu[]) }, [key, onGroups])
  return <section className="card cn3-sheet">
    <SheetHead L={L} title={L.sheet} groups={groups} />
    <ol className="cn-steps">
      <li><b>{L.pcSteps[0]}</b><p><a className="button" href="/tai-ve/aito-collector.exe" download><Icon name="Download" size={14} />{L.downloadPc}</a></p></li>
      <li><b>{L.pcSteps[1]}</b></li>
      <li><b>{L.pcSteps[2]}</b>
        {machines.length > 0 && <table className="grid small"><tbody>{machines.map(m => <tr key={m.id}><td><span className={'cn-dot ' + (m.online ? 'on' : 'off')} /> <b className="mono">{m.code}</b></td>
          <td className="mono">{m.projects.join(', ') || '—'}</td><td>{ago(m.lastSeenAtUtc)}</td><td className="muted">{m.version ?? ''}</td></tr>)}</tbody></table>}</li>
    </ol>
    <Groups L={L} groups={groups} />
  </section>
}

/** Cột phải – Tự kiểm tra (chạy trực tiếp): 4 mục; mục chưa đạt có cách sửa ngay dưới. */
function Checks({ L, path, d, ago, tom, mine, gatewayOk, loggerOk, setNote, setErr, reload, assignNow, go }: { L: Dict; path: Path; d: ConnectDevice; ago: (t: string | null | undefined) => string
  tom: ReturnType<typeof tomTatKenh> | null; mine: SetupDatalogger[] | null; gatewayOk: boolean; loggerOk: boolean
  setNote: (s: string | null) => void; setErr: (s: string | null) => void; reload: () => Promise<void>; assignNow: () => void; go: (r: string) => void }) {
  const found = d.discovery?.found ?? []
  const undeclared = found.filter(f => !f.declared)
  const lgText = found.length > 0 ? found.map(f => `ADL-200A · ${f.serial ?? `ID ${f.id}`} · ${L.chk.port} ${f.port}`).join('; ')
    : path === 'm100' && d.loggerAnswering ? L.chk.answer(ago(d.lastSeenAtUtc))
    : path !== 'm100' && mine ? `${L.chk.lgN(mine.length)}${mine.length ? ' · ' + mine.map(l => `${l.model} · ${l.serial}`).join('; ') : ''}`
    : d.discovery?.error ?? L.chk.notScanned(d.dataloggers ?? 0)
  const items: { ok: boolean | null; title: string; text: string; fix?: string; todo?: boolean }[] = [
    { ok: gatewayOk, title: path === 'pc' ? L.chk.pc : L.chk.gw,
      text: gatewayOk ? [L.chk.online, d.network, ago(d.mqttOnline && !d.loggerAnswering ? d.mqttConnectedAtUtc : d.lastSeenAtUtc)].filter(Boolean).join(' · ')
        : d.lastSeenAtUtc ? L.chk.offline(ago(d.lastSeenAtUtc)) : L.chk.never,
      fix: gatewayOk ? undefined : path === 'pc' ? L.chk.fixPc : L.chk.fixLink },
    { ok: loggerOk ? true : path === 'm100' && !d.discovery && !gatewayOk ? null : false, title: L.chk.lg, text: lgText,
      fix: loggerOk ? undefined : gatewayOk && path === 'm100' ? L.chk.fixAnswer : path === 'm100' ? L.chk.fixLg : undefined },
    { ok: tom ? tom.kenhCoSo > 0 : null, title: L.chk.data, text: !tom ? L.waiting : tom.kenhCoSo > 0 ? L.chk.dataOk(tom.kenhCoSo, gioNgan(tom.lanCuoi), nhanKenh(tom.kenhCuoi ?? '')) : L.chk.dataNone,
      fix: tom && tom.kenhCoSo === 0 && path === 'm100' ? L.chk.fixData : undefined },
    { ok: !tom ? null : tom.chuaGan.length === 0 && tom.daGan > 0 ? true : null, todo: !!tom && tom.chuaGan.length > 0, title: L.chk.assign,
      text: !tom ? L.waiting : tom.chuaGan.length > 0 ? L.chk.todo(tom.chuaGan.length) : tom.daGan > 0 ? L.chk.done(tom.daGan) : L.chk.nothing },
  ]
  return <section className="card cn3-checks">
    <h3>{L.check} <span className="tag ok cn3-live">{L.live}</span></h3>
    <ul>{items.map((c, i) => <li key={c.title} className={c.ok === true ? 'ok' : c.ok === false ? 'bad' : c.todo ? 'todo' : 'wait'}>
      <span className="cn3-mark" aria-hidden="true" />
      <div><b>{c.title}</b><div className="muted">{c.text}</div>{c.fix && <div className="cn-fix">{c.fix}</div>}
        {i === 1 && path === 'm100' && d.projectId && undeclared.length > 0 && <div className="toolbar">{undeclared.map(f =>
          <button key={f.port + f.id} type="button" className="small" title={L.declareLgHint}
            onClick={() => { saveProject(d.projectId!); go(routeOf('cai-dat', { da: d.projectId, gan: [d.id, f.port, String(f.id), f.serial ?? ''].join('|') })) }}>
            <Icon name="Link2" size={14} />{L.declareLg(f.port, f.id)}</button>)}</div>}
        {i === 3 && c.todo && <button type="button" className="small primary cn3-assign" onClick={assignNow}><Icon name="Link2" size={14} />{L.assignNow}</button>}
      </div></li>)}</ul>
    {path === 'm100' && <div className="cn3-cmds">
      <button type="button" onClick={async () => { try { const r = await api.discoverAdl(d.id); setNote(L.discSent(r.seconds)); setErr(null); window.setTimeout(() => void reload(), (r.seconds + 5) * 1000) } catch (e) { setErr((e as Error).message) } }}>
        <Icon name="Radar" />{L.discover}</button>
      <MeasureNowButton label={L.measure} onClick={async () => { try { await api.measureNow(d.id); setNote(L.sent); setErr(null); return true } catch (e) { setErr((e as Error).message); return false } }} />
    </div>}
  </section>
}

/** GD-6 (hồ sơ giao diện v3 – 5.1, 38): «Đo ngay» khóa 60 giây sau mỗi lần bấm (máy chủ cũng chặn – 429). Nút viền (lệnh phụ). */
function MeasureNowButton({ label, onClick }: { label: string; onClick: () => Promise<boolean> }) {
  const [until, setUntil] = useState(0)
  const [, tick] = useState(0)
  useEffect(() => { if (until <= Date.now()) return; const t = window.setInterval(() => { tick(x => x + 1); if (Date.now() >= until) window.clearInterval(t) }, 1000); return () => window.clearInterval(t) }, [until])
  const left = Math.max(0, Math.ceil((until - Date.now()) / 1000))
  return <button type="button" disabled={left > 0} onClick={async () => { if (await onClick()) setUntil(Date.now() + 60000) }}>
    <Icon name="Gauge" />{label}{left > 0 ? ` (${left} s)` : ''}</button>
}

/** «Thông số cho kỹ thuật viên»: tờ rút gọn (máy chủ + phiếu thiết bị đang chọn, không kèm mật khẩu) – in RIÊNG tờ này. */
function TechSheet({ L, info, d, groups, onClose }: { L: Dict; info: ConnectInfo | null; d: ConnectDevice | null; groups: NhomPhieu[]; onClose: () => void }) {
  const lang = useContext(LangContext)
  const server: NhomPhieu[] = info ? [{ title: L.server, rows: [
    { label: L.base, value: info.baseUrl }, { label: L.mqttAddr, value: `${info.mqtt.host ?? ''} : ${info.mqtt.port ?? ''} · ${info.mqtt.tls}` }, { label: L.topicRoot, value: info.mqtt.topicRoot }] }] : []
  const all = [...(d ? [{ title: L.device, rows: [{ label: d.model, value: d.code }] }] : []), ...groups, ...server]
  const title = `${L.techTitle}${d ? ' · ' + d.code : ''}`
  return <Modal title={title} onClose={onClose} wide footer={<div className="actions">
    <button type="button" onClick={onClose}>{L.close}</button>
    <CopyBtn L={L} v={phieuChu(title, all)} label={L.copyAll} />
    <button type="button" className="primary" onClick={() => inRieng(phieuHtml(title, all, L.printFoot, lang))}><Icon name="Printer" />{L.techPrint}</button></div>}>
    <div className="cn3-tech"><Groups L={L} groups={all} /></div>
    {info && <><h4>{L.api}</h4>
      <div className="scroll"><table className="grid small"><thead><tr><th /><th>{L.method}</th><th>{L.path}</th><th>{L.auth}</th></tr></thead>
        <tbody>{info.endpoints.map(e => <tr key={e.path}><td>{e.name}</td><td className="mono">{e.method}</td><td className="mono">{e.path}</td><td className="muted">{e.auth}</td></tr>)}</tbody></table></div></>}
  </Modal>
}
