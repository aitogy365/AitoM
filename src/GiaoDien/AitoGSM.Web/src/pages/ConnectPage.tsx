import { useCallback, useContext, useEffect, useMemo, useState } from 'react'
import { askConfirm } from '../actions'
import { api, type ConnectDevice, type ConnectInfo, type OverviewHealth } from '../api'
import { LangContext } from '../i18n'
import { routeOf, saveProject } from '../nav'
import { Icon } from '../icons'

/**
 * Kết nối (chủ dự án 15/12/2026: "AitoGSM cũng chính là một máy chủ…"; bản 2 cùng ngày: "địa chỉ, cổng MQTT, các API nhận dữ liệu thật đơn giản, thông minh,
 * trực quan – tôi không biết gì về lập trình").
 * Ba bước, không cần hiểu kỹ thuật:
 *   ① chọn thiết bị ở hiện trường (thẻ có hình + số thiết bị đang chạy);
 *   ② PHIẾU CÀI ĐẶT – từng ô ghi đúng tên trên trang cài đặt của thiết bị, giá trị sẵn, nút Chép; sơ đồ đường đi số liệu tô màu theo trạng thái thật;
 *   ③ TỰ KIỂM TRA – máy chủ tự xác nhận từng chặng (thiết bị đã nối, thấy datalogger, có số mới), sai thì gợi ý cách sửa.
 * Địa chỉ máy chủ / API cho kỹ thuật viên gấp gọn ở cuối. Thêm / sửa thiết bị vẫn ở Cài đặt › Dự án. Chỉ AITOGY. Từ điển vi/en riêng (CO_TU_DIEN_RIENG).
 */
type Path = 'm100' | 'm300' | 'pc'
interface M100Cfg {
  gatewayId: string; projectId: string; pollSeconds: number
  mqtt: { server: string; port: number; version: string; clientId: string; username: string; password: string; keepAlive: number; will: { topic: string; payload: string; qos: number } }
  ports: { port: string; baudRate: number; dataBits: number; parity: string; stopBits: number; publishTopic: string; subscribeTopic: string; qos: number; loggers: { serial: string; loggerId: number | null }[] }[]
}
interface M300Cfg { mqtt?: { serverUrl?: string; clientId?: string; username?: string; telemetryTopic?: string; heartbeatTopic?: string }; https?: { telemetryUrl?: string; configUrl?: string }; devices?: unknown[] }

const T = {
  vi: {
    q1: 'Thiết bị ở hiện trường của bạn là gì?', q2: 'Phiếu cài đặt', q3: 'Tự kiểm tra',
    paths: {
      m100: ['USR-M100 4G', 'Bộ truyền tin 4G gắn datalogger ADL-200A. Máy chủ tự hỏi số liệu theo chu kỳ.', '📶'],
      m300: ['USR-M300', 'Gateway Node-RED, tự đo và gửi số liệu theo chu kỳ.', '🛰'],
      pc: ['Máy tính thu thập', 'PC đặt ở công trường đọc datalogger qua mạng LAN / RS-485, hoặc datalogger tự gửi về PC.', '💻'],
    } as Record<Path, [string, string, string]>,
    other: ['Không có thiết bị truyền tin?', 'Gõ tay theo đợt đo hoặc nhập tệp CSV / Excel.', '✍'],
    count: (on: number, n: number) => n === 0 ? 'chưa có' : `${on}/${n} đang chạy`, recommended: 'Khuyên dùng',
    none: 'Chưa khai báo thiết bị này.', declare: 'Khai báo ở Cài đặt › Dự án', declareHint: 'Mở dự án → bước Truyền tin → chọn thiết bị → Lưu. Sau đó quay lại đây, phiếu cài đặt hiện sẵn.',
    sensor: 'Cảm biến', logger: 'Datalogger', net4g: 'Mạng 4G', internet: 'Internet', server: 'Máy chủ AitoGSM', lan: 'LAN / RS-485',
    copy: 'Chép', copied: '✓ Đã chép', copyAll: 'Chép cả phiếu', show: 'Hiện', hide: 'Ẩn', star: 'ô quan trọng nhất',
    passHint: 'Không kèm khi chép cả phiếu. Mỗi lần xem được ghi nhật ký (ai, giờ, IP); tự ẩn sau 30 giây.',
    noPass: 'Chưa có mật khẩu', makePass: 'Cấp mật khẩu', makePassQ: (c: string) => `Cấp mật khẩu MQTT mới cho ${c}? Mật khẩu cũ (nếu có) hết hiệu lực ngay – phải nhập lại vào thiết bị.`,
    m100Login: ['Mở trang cài đặt của M100', 'Cắm cáp mạng từ máy tính vào cổng LAN của M100. Đặt IP máy tính 192.168.0.10 / 255.255.255.0, mở trình duyệt vào địa chỉ bên dưới, đăng nhập admin / admin (đổi mật khẩu sau).'],
    secSerial: 'Cổng nối tiếp – làm giống nhau cho Port1 và Port2', secMqtt: 'MQTT', secPub: 'Publish topic (gửi lên)', secSub: 'Subscribe topic (nhận lệnh)', secWill: 'Last will (báo mất kết nối)',
    finish: 'Bấm Save&Apply (một nút chung cho 3 thẻ Basic / Publish / Subscribe), rồi khởi động lại ở System › Management › Restart. Đèn NET sáng liên tục = đã có 4G.',
    // F3 (R04): theo giao diện thật của M100 firmware V2.0.31 (phiên cài đặt 15/12/2026)
    secMqttF3: 'MQTT – menu Gateway › MQTT Gateway, thẻ Basic', secPubF3: 'Thẻ Publish (gửi lên)', secSubF3: 'Thẻ Subscribe (nhận lệnh)',
    srvHint: 'Ô ghi «IP» nhưng nhận tên miền', credHint: 'Phải tích ô này thì mới hiện Username / Password', withoutTopic: 'Chọn Without Topic – nếu không ADL-200A báo NAK',
    secSocket: 'Đóng cổng 23 đang mở ra 4G – menu Uart1 › Socket A', socketHint: 'Mặc định là TCP Server cổng 23 (nghe trên đường 4G) – phải chuyển None',
    secWire: 'Đấu nối & DIP của ADL-200A', wireAB: 'A ↔ A, B ↔ B (dây xoắn đôi, có chống nhiễu)', dipId: 'DIP 3–5 = ID logger (ID 1 với DEMO6)', dip2: 'DIP 2 = OFF',
    test3: '3 điểm phải thử: (1) trang Status của M100 báo MQTT CONNECTED; (2) trang Kết nối báo «Gateway trực tuyến»; (3) bấm «Đo ngay» có số mới trong 30 giây.',
    print: 'In phiếu (PDF)',
    hint: {
      port1: 'Port1 là cổng RS232/485 – phải chọn RS485', ssl: 'Bật, TLSv1.2, không xác thực chứng chỉ (None)', carry: 'TẮT – nếu bật, ADL-200A sẽ báo lỗi NAK',
      bind: (p: string) => `Binding port: ${p}`, transparent: 'Transmission mode: Transparent transmission',
    },
    m300Steps: ['Tải chương trình Node-RED cho gateway này', 'Trên M300: bật Node-RED → Import tệp vừa tải → kéo các nút serial vào theo ghi chú → Deploy. M300 tự tải cấu hình và mật khẩu qua HTTPS.'],
    download: 'Tải chương trình Node-RED', fields300: 'Thông số (M300 tự nhận – chỉ để đối chiếu)',
    pcSteps: ['Tải bộ cài máy thu thập', 'Mở tệp trên PC công trường, bấm Yes: chương trình tự cài thành dịch vụ, tự chạy khi bật máy và tự dò datalogger.', 'Máy tự hiện ở đây sau khoảng 1 phút. Gán máy cho dự án ở Cài đặt › Dự án › Truyền tin.'],
    downloadPc: 'Tải bộ cài (Windows)', machines: 'Máy thu thập đã nối',
    chk: {
      link: 'Thiết bị đã nối máy chủ', loggers: 'Thấy datalogger', data: 'Có số liệu mới', waiting: 'đang chờ…',
      linkOk: (t: string) => `Trực tuyến · liên lạc ${t}`, linkNever: 'Chưa liên lạc lần nào', linkOff: (t: string) => `Mất kết nối · lần cuối ${t}`,
      linkMqtt: (t: string) => `Trực tuyến · đã kết nối MQTT ${t}`, answer: 'Datalogger trả lời', answerOk: (t: string) => `Có trả lời · lần cuối ${t}`,
      answerNone: 'Chưa trả lời lần nào', answerOff: (t: string) => `Không trả lời · lần cuối ${t}`,
      answerFix: 'Gateway đã trực tuyến nên lỗi nằm ở phía datalogger: kiểm tra nguồn datalogger, dây A/B RS-485, ID logger, cổng 38400-8-N-1; trên USR-M100 Subscribe chọn «Without Topic».',
      linkFix: 'Kiểm tra: nguồn 12 V, đèn NET sáng liên tục (SIM còn tiền / có data), Server – Port – User name – Password – SSL đúng như phiếu, đã Save & Apply và khởi động lại.',
      pcFix: 'Kiểm tra: PC bật và có Internet, dịch vụ AitoCollector đang chạy.',
      lgOk: (n: number) => `Tìm thấy ${n} ADL-200A`, lgNone: 'Chưa dò', lgFix: 'Dây A–A, B–B; DIP 2 = OFF; logger có nguồn; cổng M100 38400 8N1; Subscribe tắt «kèm topic».',
      lgDeclared: (n: number) => `Đã khai ${n} datalogger`,
      dataOk: (n: number, t: string) => `${n} cảm biến có số mới · lần đo cuối ${t}`, dataNone: 'Chưa có số liệu', dataFix: 'Bấm «Đo ngay», chờ 1–2 phút. Vẫn chưa có: kiểm tra cảm biến đã gắn vào kênh ở Cài đặt › Dự án.',
    },
    discover: '🔍 Dò ADL-200A', measure: '⚡ Đo ngay', assign: 'Gán ngay', assignHint: 'Mở bước Datalogger của dự án, điền sẵn cổng, ID và serial', declared: 'đã khai', discSent: (s: number) => `Đang dò ID 1–7 trên COM1 và COM2 (khoảng ${s} giây)…`, sent: 'Đã gửi lệnh đo – số Hz/°C hiện sau khoảng 1–2 phút.',
    setup: 'Mở thiết lập dự án', all: 'Tất cả thiết bị truyền tin', allSum: (on: number, n: number) => `${on}/${n} trực tuyến`,
    model: 'Loại', project: 'Dự án', last: 'Liên lạc cuối', tech: 'Dành cho kỹ thuật viên: địa chỉ máy chủ, cổng MQTT, API nhận dữ liệu',
    base: 'Địa chỉ web / API', mqtt: 'MQTT (gateway)', topic: 'Gốc chủ đề', api: 'Các cổng nhận dữ liệu', method: 'Kiểu', path: 'Đường dẫn', auth: 'Xác thực',
    ago: (m: number) => m < 1 ? 'vừa xong' : m < 60 ? `${m} phút trước` : m < 1440 ? `${Math.round(m / 60)} giờ trước` : `${Math.round(m / 1440)} ngày trước`,
  },
  en: {
    q1: 'What device do you have on site?', q2: 'Setup sheet', q3: 'Automatic check',
    paths: {
      m100: ['USR-M100 4G', '4G modem attached to ADL-200A dataloggers. The server polls readings on schedule.', '📶'],
      m300: ['USR-M300', 'Node-RED gateway that measures and sends on schedule.', '🛰'],
      pc: ['Site collector PC', 'A PC on site reads dataloggers over LAN / RS-485, or dataloggers push to it.', '💻'],
    } as Record<Path, [string, string, string]>,
    other: ['No transmission device?', 'Type survey values manually or import a CSV / Excel file.', '✍'],
    count: (on: number, n: number) => n === 0 ? 'none yet' : `${on}/${n} running`, recommended: 'Recommended',
    none: 'No device of this type yet.', declare: 'Declare in Setup › Project', declareHint: 'Open the project → Transmission step → choose the device → Save. Then come back – the setup sheet is ready.',
    sensor: 'Sensors', logger: 'Datalogger', net4g: '4G network', internet: 'Internet', server: 'AitoGSM server', lan: 'LAN / RS-485',
    copy: 'Copy', copied: '✓ Copied', copyAll: 'Copy whole sheet', show: 'Show', hide: 'Hide', star: 'most important field',
    passHint: 'Not included in Copy all. Every view is logged (who, when, IP); hides again after 30 s.',
    noPass: 'No password yet', makePass: 'Issue password', makePassQ: (c: string) => `Issue a new MQTT password for ${c}? Any old password stops working at once – enter the new one in the device.`,
    m100Login: ['Open the M100 web page', 'Connect a LAN cable from the computer to the M100. Set the computer IP to 192.168.0.10 / 255.255.255.0, open the address below and sign in with admin / admin (change it later).'],
    secSerial: 'Serial ports – same for Port1 and Port2', secMqtt: 'MQTT', secPub: 'Publish topic (uplink)', secSub: 'Subscribe topic (commands)', secWill: 'Last will (offline notice)',
    finish: 'Press Save&Apply (one button shared by the Basic / Publish / Subscribe tabs), then restart at System › Management › Restart. NET LED steady on = 4G connected.',
    secMqttF3: 'MQTT – menu Gateway › MQTT Gateway, Basic tab', secPubF3: 'Publish tab (uplink)', secSubF3: 'Subscribe tab (commands)',
    srvHint: 'Labelled «IP» but accepts a domain name', credHint: 'Tick this box to show Username / Password', withoutTopic: 'Choose Without Topic – otherwise the ADL-200A answers NAK',
    secSocket: 'Close port 23 open to 4G – menu Uart1 › Socket A', socketHint: 'Default is TCP Server port 23 (listening on 4G) – set to None',
    secWire: 'ADL-200A wiring & DIP', wireAB: 'A ↔ A, B ↔ B (shielded twisted pair)', dipId: 'DIP 3–5 = logger ID (ID 1 for DEMO6)', dip2: 'DIP 2 = OFF',
    test3: '3 checks: (1) M100 Status page shows MQTT CONNECTED; (2) Connect page shows «Gateway online»; (3) «Measure now» gives a new reading within 30 s.',
    print: 'Print sheet (PDF)',
    hint: {
      port1: 'Port1 is RS232/485 – choose RS485', ssl: 'On, TLSv1.2, no certificate verification (None)', carry: 'OFF – otherwise the ADL-200A answers NAK',
      bind: (p: string) => `Binding port: ${p}`, transparent: 'Transmission mode: Transparent transmission',
    },
    m300Steps: ['Download the Node-RED program for this gateway', 'On the M300: enable Node-RED → Import the file → wire the serial nodes as noted → Deploy. The M300 fetches its configuration and password over HTTPS.'],
    download: 'Download Node-RED program', fields300: 'Parameters (fetched by the M300 – for reference)',
    pcSteps: ['Download the collector installer', 'Run it on the site PC and press Yes: it installs as a service, starts with Windows and discovers dataloggers.', 'The PC shows up here within about a minute. Assign it to the project in Setup › Project › Transmission.'],
    downloadPc: 'Download installer (Windows)', machines: 'Connected collectors',
    chk: {
      link: 'Device connected to the server', loggers: 'Dataloggers found', data: 'Fresh readings', waiting: 'waiting…',
      linkOk: (t: string) => `Online · contact ${t}`, linkNever: 'Never connected', linkOff: (t: string) => `Offline · last ${t}`,
      linkMqtt: (t: string) => `Online · MQTT connected ${t}`, answer: 'Datalogger responding', answerOk: (t: string) => `Responding · last ${t}`,
      answerNone: 'Never responded', answerOff: (t: string) => `Not responding · last ${t}`,
      answerFix: 'The gateway is online, so the fault is on the datalogger side: check datalogger power, RS-485 A/B wiring, logger ID, port 38400-8-N-1; on the USR-M100 set Subscribe to «Without Topic».',
      linkFix: 'Check: 12 V power, NET LED steady (SIM has data), Server – Port – User name – Password – SSL exactly as on the sheet, Save & Apply and restart.',
      pcFix: 'Check: the PC is on and online, the AitoCollector service is running.',
      lgOk: (n: number) => `${n} ADL-200A found`, lgNone: 'Not scanned yet', lgFix: 'Wires A–A, B–B; DIP 2 = OFF; logger powered; M100 port 38400 8N1; Subscribe “carry topic” off.',
      lgDeclared: (n: number) => `${n} datalogger(s) declared`,
      dataOk: (n: number, t: string) => `${n} sensors with fresh data · last reading ${t}`, dataNone: 'No readings yet', dataFix: 'Press “Measure now” and wait 1–2 minutes. Still nothing: check the sensors are attached to channels in Setup › Project.',
    },
    discover: '🔍 Discover ADL-200A', measure: '⚡ Measure now', assign: 'Assign now', assignHint: 'Open the project Datalogger step with port, ID and serial filled in', declared: 'declared', discSent: (s: number) => `Scanning IDs 1–7 on COM1 and COM2 (about ${s} s)…`, sent: 'Measure command sent – Hz/°C appear in about 1–2 minutes.',
    setup: 'Open project setup', all: 'All transmission devices', allSum: (on: number, n: number) => `${on}/${n} online`,
    model: 'Model', project: 'Project', last: 'Last contact', tech: 'For technicians: server address, MQTT port, data intake API',
    base: 'Web / API address', mqtt: 'MQTT (gateways)', topic: 'Topic root', api: 'Data intake endpoints', method: 'Method', path: 'Path', auth: 'Authentication',
    ago: (m: number) => m < 1 ? 'just now' : m < 60 ? `${m} min ago` : m < 1440 ? `${Math.round(m / 60)} h ago` : `${Math.round(m / 1440)} d ago`,
  },
}
type Dict = typeof T.vi

const pathOf = (d: ConnectDevice): Path | null => d.kind === 'COLLECTOR' ? 'pc' : d.model === 'USR-M100' ? 'm100' : d.model === 'USR-M300' ? 'm300' : null
const KEY = 'aito.connect.path'

export function ConnectPage({ go }: { go: (route: string) => void }) {
  const lang = useContext(LangContext)
  const L = lang === 'en' ? T.en : T.vi
  const [info, setInfo] = useState<ConnectInfo | null>(null)
  const [dev, setDev] = useState<{ serverTimeUtc: string; devices: ConnectDevice[] } | null>(null)
  const [health, setHealth] = useState<OverviewHealth | null>(null)
  const [path, setPath] = useState<Path>(() => { try { const v = localStorage.getItem(KEY); return v === 'm300' || v === 'pc' ? v : 'm100' } catch { return 'm100' } })
  const [selId, setSelId] = useState<string | null>(null)
  const [err, setErr] = useState<string | null>(null)
  const [note, setNote] = useState<string | null>(null)

  const load = useCallback(async () => {
    try { const [a, b, c] = await Promise.all([api.connectInfo(), api.connectDevices(), api.overviewHealth()]); setInfo(a); setDev(b); setHealth(c); setErr(null) }
    catch (e) { setErr((e as Error).message) }
  }, [])
  useEffect(() => {
    void load()
    const t = window.setInterval(() => { if (document.visibilityState === 'visible') void load() }, 10000) // đang lắp đặt: trạng thái phải theo kịp
    return () => window.clearInterval(t)
  }, [load])

  const devices = (dev?.devices ?? []).filter(d => pathOf(d) !== null) // WECON ẩn (QĐ 15/12/2026)
  const of = (p: Path) => devices.filter(d => pathOf(d) === p)
  const list = of(path)
  const sel = list.find(d => d.id === selId) ?? list.find(d => !d.online) ?? list[0] ?? null
  const now = dev ? new Date(dev.serverTimeUtc).getTime() : Date.now()
  const ago = (t: string | null) => t ? L.ago(Math.max(0, Math.round((now - new Date(t).getTime()) / 60000))) : '—'
  const choose = (p: Path) => { setPath(p); setSelId(null); setNote(null); try { localStorage.setItem(KEY, p) } catch { /* bỏ qua */ } }

  return <div className="cn">
    {err && <div className="alert err">{err}</div>}

    <section className="card">
      <h3><span className="cn-step">1</span>{L.q1}</h3>
      <div className="cn-paths">
        {(['m100', 'm300', 'pc'] as Path[]).map(p => { const n = of(p); const on = n.filter(d => d.online).length; return (
          <button key={p} type="button" className={'tm-card cn-path' + (p === path ? ' on' : '')} onClick={() => choose(p)} aria-pressed={p === path}>
            <span className="cn-ico">{L.paths[p][2]}</span><b>{L.paths[p][0]}</b><small className="muted">{L.paths[p][1]}</small>
            <span className={'tag ' + (n.length === 0 ? '' : on === n.length ? 'ok' : 'warn')}>{L.count(on, n.length)}</span>
            {p === 'm100' && <span className="cn-rec">{L.recommended}</span>}
          </button>) })}
        <button type="button" className="tm-card cn-path" onClick={() => go('cai-dat/nhap-so-lieu')}>
          <span className="cn-ico">{L.other[2]}</span><b>{L.other[0]}</b><small className="muted">{L.other[1]}</small></button>
      </div>
    </section>

    {list.length === 0 && path !== 'pc' ? <section className="card cn-empty">
      <p><b>{L.none}</b></p><p className="muted">{L.declareHint}</p>
      <button type="button" className="primary" onClick={() => go('cai-dat')}>{L.declare}</button>
    </section> : <>
      {list.length > 1 && <div className="cn-devs">{list.map(d => <button key={d.id} type="button" className={'chip' + (sel?.id === d.id ? ' on' : '')} onClick={() => setSelId(d.id)}>
        <span className={'cn-dot ' + (d.online ? 'on' : 'off')} /> {d.code} <small className="muted">{d.projects.join(', ')}</small></button>)}</div>}
      {note && <div className="alert ok" role="status">{note}</div>}
      <Flow L={L} path={path} d={sel} health={health} />
      {path === 'm100' && sel && <M100Sheet key={sel.id} L={L} d={sel} />}
      {path === 'm300' && sel && <M300Sheet key={sel.id} L={L} d={sel} />}
      {path === 'pc' && <PcSheet L={L} machines={list} ago={ago} />}
      {sel && <Checks L={L} path={path} d={sel} health={health} ago={ago} setNote={setNote} setErr={setErr} reload={load} go={go} />}
    </>}

    <details className="card cn-all">
      <summary><b>{L.all}</b> {dev && <span className="tag">{L.allSum(devices.filter(d => d.online).length, devices.length)}</span>}</summary>
      <div className="scroll"><table className="grid small"><thead><tr><th /><th>{L.model}</th><th>{L.project}</th><th>{L.last}</th><th /></tr></thead>
        <tbody>{devices.map(d => <tr key={d.kind + d.id} className={d.online ? '' : 'tl-bad'}>
          <td><span className={'cn-dot ' + (d.online ? 'on' : 'off')} /> <b className="mono">{d.code}</b></td>
          <td>{d.model}{d.version ? ` · ${d.version}` : ''}</td><td className="mono">{d.projects.join(', ') || '—'}</td><td>{ago(d.lastSeenAtUtc)}</td>
          <td><button type="button" className="small" onClick={() => { const p = pathOf(d); if (p) { choose(p); setSelId(d.id); window.scrollTo({ top: 0, behavior: 'smooth' }) } }}>→</button></td>
        </tr>)}</tbody></table></div>
    </details>

    {info && <details className="card cn-tech">
      <summary>{L.tech}</summary>
      <div className="cn-addr">
        <span>{L.base}</span><code>{info.baseUrl}</code><CopyBtn L={L} v={info.baseUrl} />
        <span>{L.mqtt}</span><code>{info.mqtt.host}:{info.mqtt.port} · {info.mqtt.tls}</code><CopyBtn L={L} v={`${info.mqtt.host}:${info.mqtt.port}`} />
        <span>{L.topic}</span><code>{info.mqtt.topicRoot}</code><span />
      </div>
      <h4>{L.api}</h4>
      <div className="scroll"><table className="grid small"><thead><tr><th /><th>{L.method}</th><th>{L.path}</th><th>{L.auth}</th></tr></thead>
        <tbody>{info.endpoints.map(e => <tr key={e.path}><td>{e.name}</td><td className="mono">{e.method}</td><td className="mono">{e.path}</td><td className="muted">{e.auth}</td></tr>)}</tbody></table></div>
    </details>}
  </div>
}

function CopyBtn({ L, v }: { L: Dict; v: string }) {
  const [ok, setOk] = useState(false)
  return <button type="button" className="small cn-copy" onClick={async () => { try { await navigator.clipboard.writeText(v); setOk(true); window.setTimeout(() => setOk(false), 1500) } catch { /* bỏ qua */ } }}>
    {ok ? L.copied : L.copy}</button>
}

/** Sơ đồ đường đi số liệu – mỗi chặng tô màu theo trạng thái thật. */
function Flow({ L, path, d, health }: { L: Dict; path: Path; d: ConnectDevice | null; health: OverviewHealth | null }) {
  const proj = health?.projects.find(p => p.projectId === d?.projectId)
  const found = d?.discovery?.found?.length ?? 0
  const st = (ok: boolean | null) => ok === null ? '' : ok ? 'ok' : 'bad'
  const nodes: [string, string, boolean | null][] = [
    ['📈', L.sensor, proj ? proj.fresh > 0 : null],
    ['🔲', path === 'm100' ? `ADL-200A${d?.dataloggers ? ` ×${d.dataloggers}` : ''}` : L.logger, found > 0 || (proj?.fresh ?? 0) > 0 ? true : d?.discovery ? false : null],
    [L.paths[path][2], d?.code ?? L.paths[path][0], d ? d.online : null],
    [path === 'm100' ? '📡' : '🌐', path === 'm100' ? L.net4g : path === 'pc' ? L.internet : L.internet, d ? d.online : null],
    ['☁', L.server, true],
  ]
  return <div className="cn-flow" aria-label="flow">{nodes.map(([ico, t, ok], i) => <div key={i} className="cn-flow-i">
    {i > 0 && <span className={'cn-arrow ' + st(ok)}>→</span>}
    <div className={'cn-node ' + st(ok)}><span>{ico}</span><small>{t}</small></div></div>)}</div>
}

/** Một dòng của phiếu: tên ô đúng như trên thiết bị · giá trị · chép · ghi chú. */
function Row({ L, label, value, hint, star, secret }: { L: Dict; label: string; value: string; hint?: string; star?: boolean; secret?: boolean }) {
  const [show, setShow] = useState(false)
  return <div className={'cn-row' + (star ? ' star' : '')}>
    <span className="cn-lbl">{star && <span title={L.star}>★ </span>}{label}</span>
    <code className="cn-val">{secret && !show ? '••••••••••' : value}</code>
    <span className="cn-act">{secret && <button type="button" className="small" onClick={() => setShow(!show)}>{show ? L.hide : L.show}</button>}<CopyBtn L={L} v={value} /></span>
    {hint && <small className="cn-hint muted">{hint}</small>}
  </div>
}

/** Mật khẩu MQTT: không nằm trong phiếu; bấm Xem → máy chủ trả + ghi nhật ký, hiện 30 giây rồi tự ẩn. "Chép cả phiếu" không kèm mật khẩu. */
function PasswordRow({ L, d, fresh }: { L: Dict; d: ConnectDevice; fresh: string | null }) {
  const [pw, setPw] = useState<string | null>(fresh)
  const [err, setErr] = useState<string | null>(null)
  useEffect(() => { setPw(fresh) }, [fresh])
  useEffect(() => { if (!pw) return; const t = window.setTimeout(() => setPw(null), 30_000); return () => window.clearTimeout(t) }, [pw])
  const view = async () => {
    if (!d.projectId) return
    try { const r = await api.viewGatewayMqtt(d.projectId, d.id); setPw(r.mqttPassword); setErr(null) } catch (e) { setErr((e as Error).message) }
  }
  return <div className="cn-row star">
    <span className="cn-lbl"><span title={L.star}>★ </span>Password</span>
    <code className="cn-val">{pw ?? '••••••••••'}</code>
    <span className="cn-act">{pw ? <><button type="button" className="small" onClick={() => setPw(null)}>{L.hide}</button><CopyBtn L={L} v={pw} /></>
      : <button type="button" className="small" onClick={() => void view()}>{L.show}</button>}</span>
    <small className="cn-hint muted">{err ?? L.passHint}</small>
  </div>
}

function useConfig<T>(d: ConnectDevice) {
  const [cfg, setCfg] = useState<T | null>(null)
  const [err, setErr] = useState<string | null>(null)
  const reload = useCallback(async () => {
    if (!d.projectId) return
    try { setCfg(JSON.parse(await api.gatewayConfigText(d.projectId, d.id)) as T); setErr(null) } catch (e) { setErr((e as Error).message) }
  }, [d.projectId, d.id])
  useEffect(() => { void reload() }, [reload])
  return { cfg, err, reload }
}

function M100Sheet({ L, d }: { L: Dict; d: ConnectDevice }) {
  const { cfg, err, reload } = useConfig<M100Cfg>(d)
  const [pass, setPass] = useState<string | null>(null)
  if (err) return <div className="alert err">{err}</div>
  if (!cfg) return <section className="card muted">…</section>
  const m = cfg.mqtt
  // B1 (16/12/2026): phiếu không còn chứa mật khẩu; "(ẩn …)" = đã có mật khẩu, xem qua nút Xem (ghi nhật ký, tự ẩn sau 30 s).
  const hasPass = pass !== null || (!!m.password && m.password.startsWith('(ẩn'))
  const lines: string[] = []
  const add = (a: string, b: string | number) => { lines.push(`${a}: ${b}`); return String(b) }
  const all = () => lines.join('\n')
  const body = <ol className="cn-steps">
      <li><b>{L.m100Login[0]}</b><p className="muted small">{L.m100Login[1]}</p><Row L={L} label="URL" value={add('URL', 'http://192.168.0.7')} /></li>
      <li><b>{L.secSerial}</b>
        <Row L={L} label="Baud rate" value={add('Baud rate', cfg.ports[0]?.baudRate ?? 38400)} star />
        <Row L={L} label="Data bits / Parity / Stop bits" value={add('Data bits / Parity / Stop bits', '8 / None / 1')} />
        <Row L={L} label="Flow control" value={add('Flow control', 'None')} />
        <Row L={L} label="Port1 – Serial type" value={add('Port1 – Serial type', 'RS485')} hint={L.hint.port1} star />
      </li>
      <li><b>{L.secMqttF3}</b>
        <Row L={L} label="Enable MQTT" value={add('Enable MQTT', 'ON')} />
        <Row L={L} label="MQTT Version" value={add('MQTT Version', m.version)} />
        <Row L={L} label="Client ID" value={add('Client ID', m.clientId)} star />
        <Row L={L} label="Server Address (IP)" value={add('Server Address (IP)', m.server)} hint={L.srvHint} star />
        <Row L={L} label="Remote port" value={add('Remote port', m.port)} star />
        <Row L={L} label="User Credentials" value={add('User Credentials', 'ON')} hint={L.credHint} star />
        <Row L={L} label="Username" value={add('Username', m.username)} star />
        {hasPass ? <PasswordRow L={L} d={d} fresh={pass} />
          : <div className="cn-row star"><span className="cn-lbl">★ Password</span><span className="err-text">{L.noPass}</span>
            <span className="cn-act"><button type="button" className="small primary" onClick={async () => {
              if (!d.projectId || !await askConfirm(L.makePassQ(d.code), { okLabel: L.makePass })) return
              try { const r = await api.resetGatewayMqtt(d.projectId, d.id); setPass(r.mqttPassword); void reload() } catch (e) { window.alert((e as Error).message) } }}>{L.makePass}</button></span></div>}
        <Row L={L} label="Keep alive" value={add('Keep alive', m.keepAlive)} />
        <Row L={L} label="Clean session" value={add('Clean session', 'ON')} />
        <Row L={L} label="SSL/TLS" value={add('SSL/TLS', 'TLSv1.2 · verify: None')} hint={L.hint.ssl} star />
      </li>
      <li><b>{L.secPubF3}</b>{cfg.ports.map((p, k) => <Row key={p.port} L={L} label={`Topic ${k + 1} → Port${k + 1}`} value={add(`Publish topic ${k + 1}`, p.publishTopic)}
        hint={`${L.hint.bind(`Port${k + 1}`)} · ${L.hint.transparent} · QoS ${p.qos} · Retain OFF`} />)}</li>
      <li><b>{L.secSubF3}</b><Row L={L} label="Transmission Mode" value={add('Transmission Mode', 'Without Topic')} hint={L.withoutTopic} star />{cfg.ports.map((p, k) => <Row key={p.port} L={L} label={`Topic ${k + 1} → Port${k + 1}`} value={add(`Subscribe topic ${k + 1}`, p.subscribeTopic)}
        hint={`${L.hint.bind(`Port${k + 1}`)} · QoS ${p.qos} · ${L.hint.carry}`} star />)}</li>
      <li><b>{L.secWill}</b>
        <Row L={L} label="Will topic" value={add('Will topic', m.will.topic)} />
        <Row L={L} label="Will message" value={add('Will message', m.will.payload)} hint={`QoS ${m.will.qos} · Retain OFF`} /></li>
      <li><b>{L.secSocket}</b><Row L={L} label="Socket A – Work mode" value={add('Uart1 › Socket A', 'None')} hint={L.socketHint} star /></li>
      <li><b>{L.secWire}</b>
        <Row L={L} label="RS485" value={add('RS485', L.wireAB)} star />
        <Row L={L} label="DIP" value={add('DIP', `${L.dipId} · ${L.dip2}`)} star />
        <Row L={L} label="ADL-200A" value={add('ADL-200A', '38400 · 8N1')} /></li>
      <li><b>✓</b> {L.finish}<p className="muted small">{L.test3}</p></li>
    </ol>
  return <section className="card cn-sheet">
    <div className="tl-ph"><h3><span className="cn-step">2</span>{L.q2} · {d.code}</h3><span className="grow" /><button type="button" className="small" onClick={() => window.print()}>{L.print}</button><CopyBtn L={{ ...L, copy: L.copyAll }} v={all()} /></div>
    {body}
  </section>
}

function M300Sheet({ L, d }: { L: Dict; d: ConnectDevice }) {
  const { cfg, err } = useConfig<M300Cfg>(d)
  if (err) return <div className="alert err">{err}</div>
  return <section className="card cn-sheet">
    <h3><span className="cn-step">2</span>{L.q2} · {d.code}</h3>
    <ol className="cn-steps">
      <li><b>{L.m300Steps[0]}</b><p><a className="button primary" href={`/api/v1/projects/${d.projectId}/gateways/${d.id}/node-red-flow`} download>⬇ {L.download}</a></p></li>
      <li><b>{L.m300Steps[1]}</b></li>
      {cfg?.mqtt && <li><b>{L.fields300}</b>
        {cfg.mqtt.serverUrl && <Row L={L} label="MQTT server" value={cfg.mqtt.serverUrl} />}
        {cfg.mqtt.clientId && <Row L={L} label="Client ID" value={cfg.mqtt.clientId} />}
        {cfg.mqtt.username && <Row L={L} label="User name" value={cfg.mqtt.username} />}
        {cfg.mqtt.telemetryTopic && <Row L={L} label="Telemetry topic" value={cfg.mqtt.telemetryTopic} />}
        {cfg.https?.configUrl && <Row L={L} label="Config URL" value={cfg.https.configUrl} />}
      </li>}
    </ol>
  </section>
}

function PcSheet({ L, machines, ago }: { L: Dict; machines: ConnectDevice[]; ago: (t: string | null) => string }) {
  const url = `${window.location.origin}/tai-ve/aito-collector.exe`
  return <section className="card cn-sheet">
    <h3><span className="cn-step">2</span>{L.q2}</h3>
    <ol className="cn-steps">
      <li><b>{L.pcSteps[0]}</b><p><a className="button primary" href="/tai-ve/aito-collector.exe" download>⬇ {L.downloadPc}</a></p><Row L={L} label="Link" value={url} /></li>
      <li><b>{L.pcSteps[1]}</b></li>
      <li><b>{L.pcSteps[2]}</b>
        {machines.length > 0 && <table className="grid small"><tbody>{machines.map(m => <tr key={m.id}><td><span className={'cn-dot ' + (m.online ? 'on' : 'off')} /> <b className="mono">{m.code}</b></td>
          <td className="mono">{m.projects.join(', ') || '—'}</td><td>{ago(m.lastSeenAtUtc)}</td><td className="muted">{m.version ?? ''}</td></tr>)}</tbody></table>}</li>
    </ol>
  </section>
}

/** Bước 3 – máy chủ tự xác nhận từng chặng; chặng nào chưa đạt thì hiện cách sửa ngay dưới. */
function Checks({ L, path, d, health, ago, setNote, setErr, reload, go }: { L: Dict; path: Path; d: ConnectDevice; health: OverviewHealth | null; ago: (t: string | null) => string
  setNote: (s: string | null) => void; setErr: (s: string | null) => void; reload: () => Promise<void>; go: (r: string) => void }) {
  const proj = health?.projects.find(p => p.projectId === d.projectId)
  const found = d.discovery?.found ?? []
  const items = useMemo(() => {
    const out: { ok: boolean | null; title: string; text: string; fix?: string }[] = []
    // N2 (R04): gateway trực tuyến (môi giới MQTT) và datalogger trả lời là HAI dòng riêng
    out.push({ ok: d.online, title: L.chk.link,
      text: d.mqttOnline && !d.loggerAnswering ? L.chk.linkMqtt(ago(d.mqttConnectedAtUtc ?? null)) : d.online ? L.chk.linkOk(ago(d.lastSeenAtUtc)) : d.lastSeenAtUtc ? L.chk.linkOff(ago(d.lastSeenAtUtc)) : L.chk.linkNever,
      fix: d.online ? undefined : path === 'pc' ? L.chk.pcFix : L.chk.linkFix })
    if (path === 'm100' && d.online) out.push({ ok: !!d.loggerAnswering, title: L.chk.answer,
      text: d.loggerAnswering ? L.chk.answerOk(ago(d.lastSeenAtUtc)) : d.lastSeenAtUtc ? L.chk.answerOff(ago(d.lastSeenAtUtc)) : L.chk.answerNone,
      fix: d.loggerAnswering ? undefined : L.chk.answerFix })
    if (path === 'm100') out.push({ ok: d.discovery ? found.length > 0 : null, title: L.chk.loggers,
      text: d.discovery ? (found.length ? L.chk.lgOk(found.length) + ` (${found.map(f => `${f.port}·ID${f.id}`).join(', ')})` : d.discovery.error ?? L.chk.lgOk(0)) : `${L.chk.lgNone} · ${L.chk.lgDeclared(d.dataloggers ?? 0)}`,
      fix: d.discovery && found.length === 0 ? L.chk.lgFix : undefined })
    if (proj) out.push({ ok: proj.fresh > 0, title: L.chk.data, text: proj.fresh > 0 ? L.chk.dataOk(proj.fresh, ago(proj.lastMeasuredAtUtc)) : L.chk.dataNone, fix: proj.fresh > 0 ? undefined : L.chk.dataFix })
    return out
  }, [d, proj, path, L, ago, found])
  return <section className="card">
    <div className="tl-ph"><h3><span className="cn-step">3</span>{L.q3}</h3><span className="grow" />
      {path === 'm100' && <>
        <button type="button" className="small" onClick={async () => { try { const r = await api.discoverAdl(d.id); setNote(L.discSent(r.seconds)); setErr(null); window.setTimeout(() => void reload(), (r.seconds + 5) * 1000) } catch (e) { setErr((e as Error).message) } }}>{L.discover}</button>
        <MeasureNowButton label={L.measure} onClick={async () => { try { await api.measureNow(d.id); setNote(L.sent); setErr(null); return true } catch (e) { setErr((e as Error).message); return false } }} /></>}
      {d.projectId && <button type="button" className="small" onClick={() => { saveProject(d.projectId!); go('cai-dat') }}>{L.setup}</button>}
    </div>
    <ul className="cn-checks">{items.map(c => <li key={c.title} className={c.ok === null ? 'wait' : c.ok ? 'ok' : 'bad'}>
      <span className="cn-mark">{c.ok === null ? '…' : c.ok ? '✓' : '✗'}</span>
      <div><b>{c.title}</b> <span className="muted">{c.ok === null ? L.chk.waiting : ''}</span><div>{c.text}</div>{c.fix && <div className="cn-fix">💡 {c.fix}</div>}</div></li>)}</ul>
    {/* GD-6 (hồ sơ giao diện v3 – 5.1): «Gán ngay» – mỗi ADL dò thấy → đúng datalogger trong trình thiết lập */}
    {path === 'm100' && d.projectId && (d.discovery?.found?.length ?? 0) > 0 && <div className="toolbar">{d.discovery!.found!.map(f =>
      <button key={f.port + f.id} type="button" className="small" title={L.assignHint}
        onClick={() => { saveProject(d.projectId!); go(routeOf('cai-dat', { da: d.projectId, gan: [d.id, f.port, String(f.id), f.serial ?? ''].join('|') })) }}>
        <Icon name="Link2" size={14} />{L.assign} · {f.port}·ID{f.id}{f.serial ? ` · ${f.serial}` : ''}{f.declared ? ` (${L.declared})` : ''}</button>)}</div>}
  </section>
}

/** GD-6 (hồ sơ giao diện v3 – 5.1, 38): «Đo ngay» khóa 60 giây sau mỗi lần bấm (máy chủ cũng chặn – 429). */
function MeasureNowButton({ label, onClick }: { label: string; onClick: () => Promise<boolean> }) {
  const [until, setUntil] = useState(0)
  const [, tick] = useState(0)
  useEffect(() => { if (until <= Date.now()) return; const t = window.setInterval(() => { tick(x => x + 1); if (Date.now() >= until) window.clearInterval(t) }, 1000); return () => window.clearInterval(t) }, [until])
  const left = Math.max(0, Math.ceil((until - Date.now()) / 1000))
  return <button type="button" className="small primary" disabled={left > 0} onClick={async () => { if (await onClick()) setUntil(Date.now() + 60000) }}>
    {label}{left > 0 ? ` (${left} s)` : ''}</button>
}
