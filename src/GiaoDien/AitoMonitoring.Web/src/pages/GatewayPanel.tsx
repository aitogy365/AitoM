import { useCallback, useEffect, useState } from 'react'
import { api, type ClockStatus, type ConnectionBody, type GatewayRow, type GwProfile } from '../api'
import { notify, showMenu, trashWithUndo } from '../actions'
import { tx } from '../lang/tx'
import { ErrorBox, Modal } from '../ui'

/**
 * Cài đặt › Thiết lập › Gateway. WECON V-BOX H-AG (R03): gateway đọc Z-8AI / ADL-200A bằng script và gửi lên bằng P1–P4.
 * USR-M100 4G (QĐ 26/11/2026): MÁY CHỦ gửi lệnh ACE qua MQTT truyền trong suốt – thiết bị chỉ cần cài một lần trên trang web của M100.
 */
export const M100 = 'USR-M100'
const isM100 = (g: { model: string }) => g.model === M100
export function GatewayPanel({ project, onChanged }: { project: string; onChanged: () => Promise<void> }) {
  const [rows, setRows] = useState<GatewayRow[] | null>(null)
  const [adding, setAdding] = useState(false)
  const [editing, setEditing] = useState<GatewayRow | null>(null)
  const [cfgText, setCfgText] = useState<{ g: GatewayRow; text: string } | null>(null)
  const [events, setEvents] = useState<{ g: GatewayRow; list: { occurredAt: string; code: string; deviceSerial: string | null; detail: unknown }[] } | null>(null)
  const [added, setAdded] = useState<{ code: string; note: string | null; model: string; user: string; password: string | null } | null>(null)
  const [pw, setPw] = useState<{ g: GatewayRow; user?: string; password?: string } | null>(null)
  const [error, setError] = useState<unknown>(null)
  const load = useCallback(async () => { try { setRows(await api.gateways(project)); setError(null) } catch (e) { setError(e) } }, [project])
  useEffect(() => { void load() }, [load])

  const online = (g: GatewayRow) => g.lastSeenAt != null && Date.now() - new Date(g.lastSeenAt).getTime() < 3 * 1000
    * (isM100(g) ? g.config.pollSeconds : Math.max(g.config.publishSeconds, g.config.heartbeatSeconds / 3))
  const menu = (g: GatewayRow, x: number, y: number) => showMenu(x, y, [
    { label: isM100(g) ? tx('Sửa chu kỳ & thời gian chờ') : tx('Sửa chu kỳ & đường truyền'), onClick: () => setEditing(g) },
    { label: isM100(g) ? tx('Thông số cài đặt USR-M100') : tx('Cấu hình gửi xuống thiết bị'), onClick: async () => { try { setCfgText({ g, text: await api.gatewayConfigText(project, g.gatewayId) }) } catch (e) { setError(e) } } },
    ...(isM100(g) ? [{ label: tx('Cấp lại mật khẩu MQTT'), onClick: () => setPw({ g }) }] : []),
    { label: tx('Sự kiện'), onClick: async () => { try { setEvents({ g, list: await api.gatewayEvents(project, g.gatewayId) }) } catch (e) { setError(e) } } },
    { label: tx('Xóa gateway'), danger: true, onClick: async () => { try { await trashWithUndo('GATEWAY', g.gatewayId, `Gateway ${g.code}`, async () => { await load(); await onChanged() }) } catch (e) { setError(e) } } },
  ])
  return <section className="card spaced">
    <div className="toolbar"><h3 className="grow">{tx('Gateway (WECON / USR-M100)')}</h3>
      <button type="button" className="small" onClick={() => setAdding(true)}>{tx('+ Thêm gateway')}</button></div>
    <ErrorBox error={error} />
    {rows?.length === 0 && <p className="muted small">{tx('Chưa có gateway. Dùng khi thiết bị gửi số liệu qua 4G thay cho máy tính tại trạm: WECON V-BOX H-AG (Z-8AI) hoặc USR-M100 4G (ACE ADL-200A – máy chủ gửi lệnh).')}</p>}
    {rows && rows.length > 0 && <table className="grid setup-grid"><thead><tr><th>{tx('Gateway')}</th><th>{tx('Trạng thái')}</th><th>{tx('Đường đang dùng')}</th>
      <th>{tx('Chu kỳ đo / gửi')}</th><th>{tx('Thiết bị')}</th><th></th></tr></thead>
      <tbody>{rows.map(g => <tr key={g.gatewayId} onContextMenu={e => { e.preventDefault(); menu(g, e.clientX, e.clientY) }} onDoubleClick={() => setEditing(g)}>
        <td><b className="mono">{g.code}</b> · {g.name}<div className="muted small">{isM100(g) ? 'USR-M100 4G' : 'WECON H-AG'} · {tx('Trạm')} {g.stationCode} · {tx('cấu hình v{a}', { a: g.configVersion })}</div></td>
        <td>{g.status !== 'active' ? <span className="tag">{tx('Tạm dừng')}</span> : online(g) ? <span className="tag ok">{tx('Trực tuyến')}</span>
          : <span className="tag warn">{g.lastSeenAt ? tx('Mất liên lạc') : tx('Chưa kết nối')}</span>}
          {g.lastSeenAt && <div className="muted small">{new Date(g.lastSeenAt).toLocaleString()}</div>}</td>
        <td>{isM100(g) ? tx('4G + MQTT (máy chủ hỏi)') : g.lastNetwork ? `${g.lastNetwork} + ${g.lastTransport}` : '—'}</td>
        <td>{isM100(g) ? cycleText(g.config.pollSeconds) : <>{cycleText(g.config.pollSeconds)} / {cycleText(g.config.publishSeconds)}
          <div><ClockBadge c={clockOfSkew((g.health?.['wecon.gateway.heartbeat'] as { clockSkewMs?: unknown } | undefined)?.clockSkewMs)} /></div></>}</td>
        <td className="small">{g.devices.length === 0 ? <span className="muted">{isM100(g) ? tx('Chưa nối ADL-200A nào') : tx('Chưa nối Z-8AI nào')}</span>
          : g.devices.map(d => <div key={d.dataloggerId} className="mono">{d.serialNumber} · {String(d.connection?.port ?? '')} · {isM100(g) ? 'ID' : 'slave'} {String(d.connection?.slaveId ?? '')}</div>)}</td>
        <td><button type="button" className="small" aria-label={tx('Thao tác')} onClick={e => { const b = e.currentTarget.getBoundingClientRect(); menu(g, b.left, b.bottom) }}>⋯</button></td>
      </tr>)}</tbody></table>}
    {adding && <AddGateway project={project} onClose={() => setAdding(false)} onDone={async a => { setAdding(false); setAdded(a); await load() }} />}
    {added && <Modal title={tx('Đã thêm gateway {a}', { a: added.code })} onClose={() => setAdded(null)}>
      {added.model === M100 ? <>
        <p>{tx('Nhập tài khoản MQTT này vào trang web của USR-M100 (mục MQTT gateway). Mật khẩu CHỈ HIỆN MỘT LẦN – hãy sao chép ngay:')}</p>
        <MqttSecret user={added.user} password={added.password ?? ''} />
        <p className="muted small">{tx('Các thông số khác (máy chủ, cổng 8883, TLS, topic từng cổng, will): bấm ⋯ → Thông số cài đặt USR-M100. Sau đó nối ADL-200A vào gateway ở bước Thêm/Sửa datalogger.')}</p>
      </> : <>
        <p>{tx('Trong script WECON chỉ cần điền mã gateway – không có mã kết nối:')}</p>
        <pre className="code-box">{`gatewayId = "${added.code}"`}</pre></>}
      {added.note && <p className="muted small">{added.note}</p>}
      <div className="actions"><button className="primary" onClick={() => setAdded(null)}>{tx('Đóng')}</button></div></Modal>}
    {pw && <Modal title={tx('Cấp lại mật khẩu MQTT – {a}', { a: pw.g.code })} onClose={() => setPw(null)}>
      {pw.password == null ? <>
        <p>{tx('Mật khẩu cũ hết hiệu lực ngay; USR-M100 sẽ mất kết nối cho tới khi nhập mật khẩu mới vào trang web của thiết bị. Tiếp tục?')}</p>
        <div className="actions"><button type="button" onClick={() => setPw(null)}>{tx('Hủy')}</button>
          <button className="primary" onClick={async () => { try { const r = await api.resetGatewayMqtt(project, pw.g.gatewayId); setPw({ g: pw.g, user: r.mqttUser, password: r.mqttPassword }) } catch (e) { setError(e); setPw(null) } }}>
            {tx('Cấp lại mật khẩu MQTT')}</button></div></>
        : <><p>{tx('Mật khẩu mới – CHỈ HIỆN MỘT LẦN:')}</p><MqttSecret user={pw.user ?? ''} password={pw.password} />
          <div className="actions"><button className="primary" onClick={() => setPw(null)}>{tx('Đóng')}</button></div></>}
    </Modal>}
    {editing && <EditGateway project={project} g={editing} onClose={() => setEditing(null)} onDone={load} />}
    {cfgText && <Modal title={isM100(cfgText.g) ? tx('Thông số cài đặt USR-M100 – {a}', { a: cfgText.g.code }) : tx('Cấu hình gửi xuống {a}', { a: cfgText.g.code })} onClose={() => setCfgText(null)} wide>
      <p className="muted small">{isM100(cfgText.g)
        ? tx('Nhập các thông số này vào trang web của USR-M100 (hướng dẫn: trien-khai/usr-m100/HUONG-DAN.md). Mỗi cổng: chế độ truyền trong suốt, KHÔNG kèm topic khi in ra cổng nối tiếp.')
        : tx('Gateway tự tải cấu hình này (HTTPS) và nhận bản mới qua MQTT. Trong script chỉ cần điền mã gateway.')}</p>
      <pre className="code-box">{cfgText.text}</pre></Modal>}
    {events && <Modal title={tx('Sự kiện – {a}', { a: events.g.code })} onClose={() => setEvents(null)} wide>
      {events.list.length === 0 ? <p className="muted">{tx('Chưa có sự kiện.')}</p> : <table className="grid small"><tbody>{events.list.map((e, i) =>
        <tr key={i}><td className="nowrap">{new Date(e.occurredAt).toLocaleString()}</td><td className="mono">{e.code}</td><td className="mono small">{e.deviceSerial}</td>
          <td className="mono small">{JSON.stringify(e.detail)}</td></tr>)}</tbody></table>}</Modal>}
  </section>
}

function MqttSecret({ user, password }: { user: string; password: string }) {
  return <table className="grid small"><tbody>
    <tr><td>{tx('Tên đăng nhập')}</td><td className="mono">{user}</td><td><button type="button" className="small" onClick={() => void navigator.clipboard.writeText(user)}>{tx('Sao chép')}</button></td></tr>
    <tr><td>{tx('Mật khẩu')}</td><td className="mono">{password}</td><td><button type="button" className="small" onClick={() => void navigator.clipboard.writeText(password)}>{tx('Sao chép')}</button></td></tr>
  </tbody></table>
}

function AddGateway({ project, onClose, onDone }: { project: string; onClose: () => void
  onDone: (a: { code: string; note: string | null; model: string; user: string; password: string | null }) => Promise<void> }) {
  const [v, setV] = useState({ code: '', name: '', station: '', model: 'WECON-H-AG' })
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)
  return <Modal title={tx('Thêm gateway WECON')} onClose={onClose} dirty={!!(v.code || v.name)}>
    <form onSubmit={async e => {
      e.preventDefault(); setBusy(true); setError(null)
      try {
        const r = await api.createGateway(project, { code: v.code.trim(), name: v.name.trim(), stationCode: v.station.trim(), model: v.model })
        await onDone({ code: v.code.trim(), note: r.mqttNote, model: r.model, user: r.mqttUser, password: r.mqttPassword })
      }
      catch (x) { setError(x) } finally { setBusy(false) }
    }}>
      <label>{tx('Loại gateway')}<select value={v.model} onChange={e => setV({ ...v, model: e.target.value })}>
        <option value="WECON-H-AG">{tx('WECON V-BOX H-AG (script trên gateway)')}</option>
        <option value={M100}>{tx('USR-M100 4G (máy chủ gửi lệnh – ACE ADL-200A)')}</option></select></label>
      <label>{tx('Mã gateway (vd. VBOX001)')}<input value={v.code} onChange={e => setV({ ...v, code: e.target.value })} required maxLength={32} pattern="[A-Za-z0-9_\-]+" /></label>
      <label>{tx('Tên (vd. Gateway trạm đập)')}<input value={v.name} onChange={e => setV({ ...v, name: e.target.value })} required maxLength={80} /></label>
      <label>{tx('Mã trạm (vd. ST01)')}<input value={v.station} onChange={e => setV({ ...v, station: e.target.value })} required maxLength={32} pattern="[A-Za-z0-9_\-]+" /></label>
      <p className="muted small">{v.model === M100
        ? tx('Hệ thống cấp tài khoản MQTT riêng cho USR-M100 (mật khẩu chỉ hiện một lần). Máy chủ tự hỏi từng ADL-200A đúng mốc chu kỳ (ít nhất 5 phút); mỗi cổng COM1/COM2 tối đa 7 logger.')
        : tx('Hệ thống cấp mã kết nối riêng cho gateway (dùng cho cả HTTPS và MQTT), chỉ hiện một lần. Sau đó nối Z-8AI vào gateway ở bước Thêm/Sửa datalogger.')}</p>
      <ErrorBox error={error} />
      <div className="actions"><button type="button" onClick={onClose}>{tx('Hủy')}</button><button className="primary" disabled={busy}>{tx('Thêm')}</button></div>
    </form>
  </Modal>
}

function EditGateway({ project, g, onClose, onDone }: { project: string; g: GatewayRow; onClose: () => void; onDone: () => Promise<void> }) {
  const m100 = isM100(g)
  const init = { poll: String(g.config.pollSeconds), pub: String(g.config.publishSeconds ?? 60), hb: String(g.config.heartbeatSeconds ?? 300), name: g.name, active: g.status === 'active',
    aceT: String((g.config.aceMeasureTimeoutMs ?? 120000) / 1000), aceG: String((g.config.aceGapMs ?? 3000) / 1000) }
  const [v, setV] = useState(init)
  const [profiles, setProfiles] = useState<GwProfile[]>((g.config.profiles ?? []).map(p => ({ ...p })))
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const send = (x: typeof init, ps: GwProfile[]) => api.updateGateway(project, g.gatewayId, m100
    ? { name: x.name.trim(), pollSeconds: Number(x.poll), status: x.active ? 'active' : 'disabled', aceMeasureTimeoutMs: Math.round(Number(x.aceT) * 1000), aceGapMs: Math.round(Number(x.aceG) * 1000) }
    : { name: x.name.trim(), pollSeconds: Number(x.poll), publishSeconds: Number(x.pub),
    heartbeatSeconds: Number(x.hb), profiles: ps.map(p => ({ id: p.id, enabled: p.enabled, priority: p.priority })), status: x.active ? 'active' : 'disabled',
    aceMeasureTimeoutMs: Math.round(Number(x.aceT) * 1000), aceGapMs: Math.round(Number(x.aceG) * 1000) })
  return <Modal title={m100 ? tx('Gateway {a} – chu kỳ & thời gian chờ', { a: g.code }) : tx('Gateway {a} – chu kỳ & đường truyền', { a: g.code })} onClose={onClose} dirty={JSON.stringify(v) !== JSON.stringify(init)}>
    <form onSubmit={async e => {
      e.preventDefault(); setBusy(true); setError(null)
      try {
        await send(v, profiles); await onDone(); onClose()
        notify(m100 ? tx('Đã lưu – máy chủ hỏi theo chu kỳ mới từ mốc kế tiếp.') : tx('Đã lưu – gateway nhận cấu hình mới.'), async () => { await send(init, g.config.profiles ?? []); await onDone() })
      } catch (x) { setError(x) } finally { setBusy(false) }
    }}>
      <label>{tx('Tên')}<input value={v.name} onChange={e => setV({ ...v, name: e.target.value })} required /></label>
      <div className="grid3">
        <CycleSelect value={Number(v.poll)} onChange={s => setV({ ...v, poll: String(s) })} />
        {!m100 && <label>{tx('Chu kỳ gửi (giây)')}<input type="number" min={5} value={v.pub} onChange={e => setV({ ...v, pub: e.target.value })} required /></label>}
        {!m100 && <label>{tx('Heartbeat (giây)')}<input type="number" min={30} value={v.hb} onChange={e => setV({ ...v, hb: e.target.value })} required /></label>}
      </div>
      <fieldset><legend>{tx('ACE ADL-200A – thời gian chờ (tự thử nghiệm)')}</legend><div className="grid3">
        <label>{tx('Chờ một lần đo tối đa (giây)')}<input type="number" min={5} max={600} value={v.aceT} onChange={e => setV({ ...v, aceT: e.target.value })} required /></label>
        <label>{tx('Im lặng = hết phản hồi (giây)')}<input type="number" min={0.5} max={30} step={0.5} value={v.aceG} onChange={e => setV({ ...v, aceG: e.target.value })} required /></label>
        <p className="muted small span3">{m100
          ? tx('Máy chủ hỏi lần lượt từng ADL-200A trên một cổng (COM1, COM2 song song), hỏi lại 1 lần khi không trả lời; mỗi ngày đọc và chỉnh giờ logger khi lệch quá 2 giây. Thời gian đo thực tế của từng logger hiện ở trạng thái kết nối của datalogger. Chu kỳ đo ít nhất 5 phút.')
          : tx('Gateway hỏi lần lượt từng ADL-200A trên một cổng, các cổng song song. Thời gian đo thực tế của từng logger hiện ở trạng thái kết nối của datalogger. Chu kỳ đo ít nhất 5 phút khi có ADL-200A.')}</p>
      </div></fieldset>
      {!m100 && <fieldset><legend>{tx('Đường truyền (thứ tự ưu tiên)')}</legend>
        <table className="grid small"><tbody>{profiles.sort((a, b) => a.priority - b.priority).map(p => <tr key={p.id}>
          <td><label className="inline"><input type="checkbox" checked={p.enabled} onChange={e => setProfiles(ps => ps.map(x => x.id === p.id ? { ...x, enabled: e.target.checked } : x))} /> {p.id}</label></td>
          <td>{p.network} + {p.protocol}</td>
          <td><input className="num" type="number" min={1} max={9} value={p.priority} onChange={e => setProfiles(ps => ps.map(x => x.id === p.id ? { ...x, priority: Number(e.target.value) } : x))}
            aria-label={tx('Ưu tiên')} /></td></tr>)}</tbody></table></fieldset>}
      <label className="inline"><input type="checkbox" checked={v.active} onChange={e => setV({ ...v, active: e.target.checked })} /> {tx('Đang hoạt động')}</label>
      <ErrorBox error={error} />
      <div className="actions"><button type="button" onClick={onClose}>{tx('Hủy')}</button><button className="primary" disabled={busy}>{tx('Lưu')}</button></div>
    </form>
  </Modal>
}

/** Chọn phương thức kết nối khi Thêm/Sửa datalogger Z-8AI. */
/** Chu kỳ đo chọn sẵn (giây) – QĐ 25/11: đo đúng mốc tròn theo giờ dự án. */
export const CYCLES = [10, 30, 60, 300, 600, 900, 1800, 3600, 21600, 86400]
export const cycleText = (s: number) => s < 60 ? tx('{a} giây', { a: s }) : s < 3600 ? tx('{a} phút', { a: s / 60 }) : s < 86400 ? tx('{a} giờ', { a: s / 3600 }) : tx('{a} ngày', { a: s / 86400 })

const sec = (ms: number) => (ms / 1000).toLocaleString(undefined, { maximumFractionDigits: 1 })
/** Trạng thái đồng hồ: ≤ 2 s đúng giờ · ≤ 60 s lệch (nhắc) · > 60 s giờ số liệu chưa tin cậy. */
export function ClockBadge({ c }: { c: ClockStatus | null | undefined }) {
  if (!c || c.state === 'UNKNOWN' || c.timestampSkewMs == null) return <span className="tag">{tx('Chưa rõ giờ')}</span>
  const s = sec(Math.abs(c.timestampSkewMs))
  return <>
    {c.state === 'OK' ? <span className="tag ok">{tx('Đúng giờ (±{a} s)', { a: s })}</span>
      : c.state === 'WARN' ? <span className="tag warn">{tx('Lệch giờ {a} s', { a: s })}</span>
      : <span className="tag off">{tx('Lệch giờ {a} s – giờ số liệu chưa tin cậy', { a: s })}</span>}
    {c.corrected && c.pcOffsetMs != null && Math.abs(c.pcOffsetMs) > 2000 &&
      <div className="muted small">{tx('Đồng hồ máy tính lệch {a} s – đã tự hiệu chỉnh theo máy chủ; nên chỉnh lại giờ máy.', { a: sec(c.pcOffsetMs) })}</div>}
  </>
}
export const clockOfSkew = (ms: unknown): ClockStatus | null => typeof ms !== 'number' ? null
  : { state: Math.abs(ms) <= 2000 ? 'OK' : Math.abs(ms) <= 60000 ? 'WARN' : 'BAD', timestampSkewMs: ms, pcOffsetMs: null, corrected: false }

export function CycleSelect({ value, onChange }: { value: number; onChange: (s: number) => void }) {
  const opts = CYCLES.includes(value) ? CYCLES : [...CYCLES, value].sort((a, b) => a - b)
  return <label>{tx('Chu kỳ đo')}<select value={value} onChange={e => onChange(Number(e.target.value))}>
    {opts.map(s => <option key={s} value={s}>{cycleText(s)}</option>)}</select></label>
}

export function ConnectionFields({ project, value, onChange, ace }: { project: string; value: ConnectionBody; onChange: (c: ConnectionBody) => void; ace?: boolean }) {
  const [gws, setGws] = useState<GatewayRow[]>([])
  useEffect(() => { api.gateways(project).then(setGws, () => setGws([])) }, [project])
  const set = (p: Partial<ConnectionBody>) => onChange({ ...value, ...p })
  // ACE ADL-200A chỉ nối qua gateway WECON (phương án B, 25/11): chọn sẵn gateway đầu tiên, baud 38 400 theo tài liệu ACE
  useEffect(() => {
    if (ace && (value.via !== 'WECON' || !value.gatewayId) && gws.length > 0)
      onChange({ ...value, via: 'WECON', gatewayId: value.gatewayId ?? gws[0].gatewayId, port: value.port ?? 'COM2', slaveId: value.slaveId ?? 1, baudRate: value.baudRate ?? 38400 })
  }, [ace, gws]) // eslint-disable-line react-hooks/exhaustive-deps
  const sel = gws.find(g => g.gatewayId === value.gatewayId)
  if (ace) return <fieldset><legend>{tx('Kết nối qua gateway')}</legend>
    {gws.length === 0 ? <p className="muted small">{tx('Thêm gateway của cụm trước (mục Gateway – WECON hoặc USR-M100), rồi nối ADL-200A.')}</p> : <div className="grid3">
      <label>{tx('Gateway')}<select value={value.gatewayId ?? ''} onChange={e => {
        const ng = gws.find(g => g.gatewayId === e.target.value)
        set({ gatewayId: e.target.value, ...(ng && isM100(ng) && !['COM1', 'COM2'].includes(value.port ?? '') ? { port: 'COM1' } : {}) })
      }} required>
        {gws.map(g => <option key={g.gatewayId} value={g.gatewayId}>{g.code} – {g.name} ({isM100(g) ? 'USR-M100' : 'WECON'})</option>)}</select></label>
      {sel && isM100(sel)
        ? <label>{tx('Cổng của USR-M100')}<select value={value.port ?? 'COM1'} onChange={e => set({ port: e.target.value })}>
          <option value="COM1">{tx('COM1 (RS232/485 – đặt RS485)')}</option><option value="COM2">COM2 (RS485)</option></select></label>
        : <label>{tx('Cổng RS-485 của gateway')}<select value={value.port ?? 'COM2'} onChange={e => set({ port: e.target.value })}>
          <option value="COM2">COM2 (A1+ / B1−)</option><option value="COM3">COM3 (A2+ / B2− / GND)</option><option value="COM1">COM1</option></select></label>}
      <label>{tx('ID logger (1–7, công tắc DIP 3–5)')}<input type="number" min={1} max={7} value={value.slaveId ?? 1} onChange={e => set({ slaveId: Number(e.target.value) })} required /></label>
      <label>Baud rate<select value={value.baudRate ?? 38400} onChange={e => set({ baudRate: Number(e.target.value) })}>
        {[9600, 19200, 38400, 57600, 115200].map(b => <option key={b} value={b}>{b}</option>)}</select></label>
      <label>Parity<select value={value.parity ?? 'NONE'} onChange={e => set({ parity: e.target.value })}><option>NONE</option><option>EVEN</option><option>ODD</option></select></label>
      <label>Stop bits<select value={value.stopBits ?? 1} onChange={e => set({ stopBits: Number(e.target.value) })}><option value={1}>1</option><option value={2}>2</option></select></label>
      <div className="span3">
        <p className="small"><b>{tx('Số liệu lấy về')}:</b> {tx('Tần số dây rung (Hz) + nhiệt độ (°C) – mặc định.')}</p>
        <label className="inline" style={{ margin: 0 }}><input type="checkbox" checked={(value.dimensions ?? []).includes('voltage')}
          onChange={e => set({ dimensions: e.target.checked ? ['frequency', 'temperature', 'voltage'] : ['frequency', 'temperature'] })} />
          {tx('Lấy thêm điện áp (mV) ở cổng C/D – chỉ khi có cảm biến analog trên kênh')}</label>
      </div>
      <p className="muted small span3">{tx('Tài liệu ACE: 38 400 bps; mỗi đường RS-485 tối đa 7 logger, ID khác nhau; dây ≤ 1 000 m; logger để DIP 2 = OFF (RS-485), bật DIP 1 ở logger cuối dây. Chu kỳ đo theo gateway: {a}.', { a: cycleText(gws.find(g => g.gatewayId === value.gatewayId)?.config.pollSeconds ?? 300) })}</p>
    </div>}
  </fieldset>
  const wecon = gws.filter(g => !isM100(g)) // USR-M100 chỉ dùng cho ACE ADL-200A
  return <fieldset><legend>{tx('Phương thức kết nối')}</legend>
    <label>{tx('Số liệu về website qua')}<select value={value.via} onChange={e => set({ via: e.target.value as ConnectionBody['via'], gatewayId: e.target.value === 'WECON' ? value.gatewayId ?? wecon[0]?.gatewayId ?? null : null })}>
      <option value="COLLECTOR">{tx('Máy thu thập tại trạm (RS485 vào máy tính)')}</option>
      <option value="WECON" disabled={wecon.length === 0}>{wecon.length === 0 ? tx('Gateway WECON (thêm gateway trước)') : tx('Gateway WECON V-BOX H-AG')}</option></select></label>
    {value.via === 'COLLECTOR' && <>
      <div className="grid3">
        <label>{tx('Cổng COM trên máy thu thập')}<input value={value.port ?? ''} onChange={e => set({ port: e.target.value })} placeholder="COM4" maxLength={40} /></label>
        <label>{tx('Địa chỉ slave')}<input type="number" min={1} max={247} value={value.slaveId ?? 1} onChange={e => set({ slaveId: Number(e.target.value) })} /></label>
        <label>Baud rate<select value={value.baudRate ?? 38400} onChange={e => set({ baudRate: Number(e.target.value) })}>
          {[1200, 2400, 4800, 9600, 19200, 38400, 57600, 115200].map(b => <option key={b} value={b}>{b}</option>)}</select></label>
        <label>Parity<select value={value.parity ?? 'NONE'} onChange={e => set({ parity: e.target.value })}><option>NONE</option><option>EVEN</option><option>ODD</option></select></label>
        <label>Stop bits<select value={value.stopBits ?? 1} onChange={e => set({ stopBits: Number(e.target.value) })}><option value={1}>1</option><option value={2}>2</option></select></label>
        <CycleSelect value={value.pollSeconds ?? 60} onChange={s => set({ pollSeconds: s })} />
      </div>
      <p className="muted small">{tx('Máy thu thập đo đúng mốc tròn theo giờ dự án (vd. chu kỳ 1 phút: 10:00:00, 10:01:00…); giờ số liệu được hiệu chỉnh theo đồng hồ máy chủ.')}</p>
      <p className="muted small">{tx('Chưa biết cổng thì để trống: máy thu thập tự dò và báo ở khung "Phát hiện thiết bị", bấm Thêm là điền sẵn.')}</p>
    </>}
    {value.via === 'WECON' && <div className="grid3">
      <label>{tx('Gateway')}<select value={value.gatewayId ?? ''} onChange={e => set({ gatewayId: e.target.value })} required>
        {wecon.map(g => <option key={g.gatewayId} value={g.gatewayId}>{g.code} – {g.name}</option>)}</select></label>
      <label>{tx('Cổng RS485 của gateway')}<select value={value.port ?? 'COM2'} onChange={e => set({ port: e.target.value })}>
        <option value="COM2">COM2 (A1+ / B1−)</option><option value="COM3">COM3 (A2+ / B2− / GND)</option><option value="COM1">COM1</option></select></label>
      <label>{tx('Địa chỉ slave')}<input type="number" min={1} max={247} value={value.slaveId ?? 1} onChange={e => set({ slaveId: Number(e.target.value) })} required /></label>
      <label>Baud rate<select value={value.baudRate ?? 9600} onChange={e => set({ baudRate: Number(e.target.value) })}>
        {[1200, 2400, 4800, 9600, 19200, 38400, 57600, 115200].map(b => <option key={b} value={b}>{b}</option>)}</select></label>
      <label>Parity<select value={value.parity ?? 'NONE'} onChange={e => set({ parity: e.target.value })}><option>NONE</option><option>EVEN</option><option>ODD</option></select></label>
      <label>Stop bits<select value={value.stopBits ?? 1} onChange={e => set({ stopBits: Number(e.target.value) })}><option value={1}>1</option><option value={2}>2</option></select></label>
      <p className="muted small span2">{tx('Chu kỳ đo theo gateway: {a} (sửa ở mục Gateway).', { a: cycleText(gws.find(g => g.gatewayId === value.gatewayId)?.config.pollSeconds ?? 60) })}</p>
    </div>}
  </fieldset>
}
