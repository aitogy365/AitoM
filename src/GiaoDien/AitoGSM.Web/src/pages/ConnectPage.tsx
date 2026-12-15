import { useCallback, useContext, useEffect, useState } from 'react'
import { api, type ConnectDevice, type ConnectInfo } from '../api'
import { LangContext } from '../i18n'
import { saveProject } from '../nav'
import { Modal } from '../ui'

/**
 * Kết nối (giai đoạn C, chủ dự án 15/12/2026: "AitoGSM cũng chính là một máy chủ, có địa chỉ, API… để truyền dữ liệu từ hiện trường về").
 * Một chỗ cho mọi thứ về truyền tin: địa chỉ máy chủ, cổng MQTT, các API nhận dữ liệu (chép một chạm) và danh sách MỌI thiết bị truyền tin
 * (USR-M100, USR-M300, WECON, máy thu thập PC) của mọi dự án – trực tuyến / mất kết nối, lần cuối, mạng, số datalogger, thông số cài đặt.
 * Thêm / sửa thiết bị vẫn ở Cài đặt › Dự án (trình thiết lập). Chỉ AITOGY. Từ điển vi/en riêng (CO_TU_DIEN_RIENG).
 */
const T = {
  vi: {
    server: 'Máy chủ AitoGSM', base: 'Địa chỉ web / API', mqtt: 'MQTT (gateway)', topic: 'Gốc chủ đề', api: 'Các cổng nhận dữ liệu', method: 'Kiểu', path: 'Đường dẫn', auth: 'Xác thực',
    devices: 'Thiết bị truyền tin', kind: { GATEWAY: 'Gateway', COLLECTOR: 'Máy thu thập' } as Record<string, string>, model: 'Loại', project: 'Dự án', last: 'Liên lạc cuối',
    net: 'Mạng', dl: 'Datalogger', on: 'Trực tuyến', off: 'Mất kết nối', never: 'chưa liên lạc', settings: 'Thông số cài đặt', setup: 'Thiết lập', csv: 'Nhập số liệu từ tệp',
    copy: 'Chép', copied: 'Đã chép', filter: 'Lọc', all: 'Tất cả', onlyOff: 'Chỉ thiết bị mất kết nối', none: 'Chưa có thiết bị truyền tin nào – thêm ở Cài đặt › Dự án › Truyền tin.',
    ago: (m: number) => m < 1 ? 'vừa xong' : m < 60 ? `${m} phút trước` : m < 1440 ? `${Math.round(m / 60)} giờ trước` : `${Math.round(m / 1440)} ngày trước`,
    sum: (on: number, n: number) => `${on}/${n} trực tuyến`,
    now: 'Đo ngay', sent: 'Đã gửi lệnh đo – số Hz/°C hiện sau khoảng 1–2 phút (theo thời gian chờ đo của ADL-200A).',
  },
  en: {
    server: 'AitoGSM server', base: 'Web / API address', mqtt: 'MQTT (gateways)', topic: 'Topic root', api: 'Data intake endpoints', method: 'Method', path: 'Path', auth: 'Authentication',
    devices: 'Transmission devices', kind: { GATEWAY: 'Gateway', COLLECTOR: 'Collector' } as Record<string, string>, model: 'Model', project: 'Project', last: 'Last contact',
    net: 'Network', dl: 'Dataloggers', on: 'Online', off: 'Offline', never: 'never', settings: 'Settings', setup: 'Setup', csv: 'Import data from file',
    copy: 'Copy', copied: 'Copied', filter: 'Filter', all: 'All', onlyOff: 'Offline devices only', none: 'No transmission device yet – add one in Setup › Project › Transmission.',
    ago: (m: number) => m < 1 ? 'just now' : m < 60 ? `${m} min ago` : m < 1440 ? `${Math.round(m / 60)} h ago` : `${Math.round(m / 1440)} d ago`,
    sum: (on: number, n: number) => `${on}/${n} online`,
    now: 'Measure now', sent: 'Measure command sent – Hz/°C appear in about 1–2 minutes (ADL-200A measuring time).',
  },
}

export function ConnectPage({ go }: { go: (route: string) => void }) {
  const lang = useContext(LangContext)
  const L = lang === 'en' ? T.en : T.vi
  const [info, setInfo] = useState<ConnectInfo | null>(null)
  const [dev, setDev] = useState<{ serverTimeUtc: string; devices: ConnectDevice[] } | null>(null)
  const [onlyOff, setOnlyOff] = useState(false)
  const [cfg, setCfg] = useState<{ title: string; text: string } | null>(null)
  const [copied, setCopied] = useState<string | null>(null)
  const [err, setErr] = useState<string | null>(null)
  const [note, setNote] = useState<string | null>(null)
  const load = useCallback(async () => {
    try { const [a, b] = await Promise.all([api.connectInfo(), api.connectDevices()]); setInfo(a); setDev(b); setErr(null) } catch (e) { setErr((e as Error).message) }
  }, [])
  useEffect(() => {
    void load()
    const t = window.setInterval(() => { if (document.visibilityState === 'visible') void load() }, 30000)
    return () => window.clearInterval(t)
  }, [load])

  const copy = async (k: string, v: string) => { try { await navigator.clipboard.writeText(v); setCopied(k); window.setTimeout(() => setCopied(null), 1500) } catch { /* bỏ qua */ } }
  const Copy = ({ k, v }: { k: string; v: string }) => <button type="button" className="small" onClick={() => void copy(k, v)}>{copied === k ? L.copied : L.copy}</button>
  const now = dev ? new Date(dev.serverTimeUtc).getTime() : Date.now()
  const ago = (t: string | null) => t ? L.ago(Math.max(0, Math.round((now - new Date(t).getTime()) / 60000))) : L.never
  const list = (dev?.devices ?? []).filter(d => !onlyOff || !d.online)
  const nOn = (dev?.devices ?? []).filter(d => d.online).length

  return <div className="cn">
    {err && <div className="alert err">{err}</div>}
    {note && <div className="alert ok" role="status">{note}</div>}
    {info && <section className="card">
      <h3>{L.server}</h3>
      <div className="cn-addr">
        <span>{L.base}</span><code>{info.baseUrl}</code><Copy k="base" v={info.baseUrl} />
        <span>{L.mqtt}</span><code>{info.mqtt.host}:{info.mqtt.port} · {info.mqtt.tls}</code><Copy k="mqtt" v={`${info.mqtt.host}:${info.mqtt.port}`} />
        <span>{L.topic}</span><code>{info.mqtt.topicRoot}</code><span />
      </div>
      <h4>{L.api}</h4>
      <div className="scroll"><table className="grid small"><thead><tr><th /><th>{L.method}</th><th>{L.path}</th><th>{L.auth}</th></tr></thead>
        <tbody>{info.endpoints.map(e => <tr key={e.path}><td>{e.name}</td><td className="mono">{e.method}</td><td className="mono">{e.path}</td><td className="muted">{e.auth}</td></tr>)}</tbody></table></div>
      <p><button type="button" className="small" onClick={() => go('cai-dat/nhap-so-lieu')}>⬆ {L.csv}</button></p>
    </section>}

    <section className="card">
      <div className="tl-ph"><h3>{L.devices}</h3>{dev && <span className={'tag ' + (nOn === dev.devices.length ? 'ok' : 'warn')}>{L.sum(nOn, dev.devices.length)}</span>}
        <span className="grow" /><label className="small"><input type="checkbox" checked={onlyOff} onChange={e => setOnlyOff(e.target.checked)} /> {L.onlyOff}</label></div>
      {dev && dev.devices.length === 0 && <p className="muted">{L.none}</p>}
      {list.length > 0 && <div className="scroll"><table className="grid small"><thead><tr><th /><th>{L.model}</th><th>{L.project}</th><th>{L.last}</th><th>{L.net}</th><th className="num">{L.dl}</th><th /></tr></thead>
        <tbody>{list.map(d => <tr key={d.kind + d.id} className={d.online ? '' : 'tl-bad'}>
          <td><span className={'cn-dot ' + (d.online ? 'on' : 'off')} title={d.online ? L.on : L.off} /> <b className="mono">{d.code}</b>
            {d.name !== d.code && <div className="muted">{d.name}</div>}</td>
          <td>{L.kind[d.kind]} · {d.model}{d.version ? ` · ${d.version}` : ''}</td>
          <td className="mono">{d.projects.join(', ') || '—'}</td>
          <td>{ago(d.lastSeenAtUtc)}</td>
          <td className="muted">{[d.network, d.transport].filter(Boolean).join(' · ') || '—'}</td>
          <td className="num">{d.dataloggers ?? '—'}</td>
          <td className="actions">
            {d.kind === 'GATEWAY' && d.model === 'USR-M100' && <button type="button" className="small primary" onClick={async () => {
              try { await api.measureNow(d.id); setNote(L.sent); setErr(null); window.setTimeout(() => void load(), 90000) } catch (e) { setErr((e as Error).message) } }}>⚡ {L.now}</button>}
            {d.kind === 'GATEWAY' && d.projectId && <button type="button" className="small" onClick={async () => {
              try { setCfg({ title: d.code, text: await api.gatewayConfigText(d.projectId!, d.id) }) } catch (e) { setErr((e as Error).message) } }}>{L.settings}</button>}
            {d.projectId && <button type="button" className="small" onClick={() => { saveProject(d.projectId!); go('cai-dat') }}>{L.setup}</button>}
          </td></tr>)}</tbody></table></div>}
    </section>
    {cfg && <Modal title={`${L.settings} · ${cfg.title}`} onClose={() => setCfg(null)} wide footer={<div className="actions"><Copy k="cfg" v={cfg.text} /></div>}>
      <pre className="small">{(() => { try { return JSON.stringify(JSON.parse(cfg.text), null, 2) } catch { return cfg.text } })()}</pre></Modal>}
  </div>
}
