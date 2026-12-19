import { useCallback, useContext, useEffect, useState } from 'react'
import { api, type AlarmItem, type OverviewHealth, type OverviewSummary } from '../api'
import { Icon } from '../icons'
import { SortTh } from '../ui'
import { sortRows, type SortState } from '../bang'
import { conLai, thuTu } from '../canhbao'
import { demDuAn, locDuAn, type ChipDuAn } from '../tongquan'
import { notify } from '../actions'
import { LangContext } from '../i18n'
import { useLiveAll } from '../live'
import { saveProject } from '../nav'
import { soDo } from '../so'

/** Màu nhãn theo trạng thái máy chủ (B3). */
const ST_CLS: Record<string, string> = { ALARM: 'err', OFFLINE: 'err', STALE: 'warn', AWAITING_ASSIGNMENT: 'warn', NO_DATA: '', NORMAL: 'ok' }
/** Màu theo CẤP cảnh báo, không theo dòng (C5): Vàng không còn nền đỏ như Đỏ. */
const LV_CLS: Record<string, string> = { RED: 'err', ORANGE: 'warn', YELLOW: 'warn-y' }

/**
 * Tổng quan nhẹ – trang đầu (giai đoạn C, chủ dự án 15/12/2026: "website duyệt mượt mà"; trước đây trang đầu là Bản đồ 1,2 MB).
 * Chỉ đọc 2 API nhỏ (tổng hợp cảnh báo + sức khỏe từ bảng giá trị hiện thời) – mở trong khoảng 1 giây.
 * Cập nhật TỨC THÌ (chủ dự án 15/12/2026): luồng sự kiện /api/v1/stream báo có số mới / cảnh báo đổi → tải lại; vòng 60 s giữ làm lưới an toàn
 * (thiết bị mất kết nối không sinh sự kiện).
 * Mỗi dự án: cảm biến có số mới / đã cũ, lần đo cuối, cảnh báo đang mở, gateway / máy thu thập mất kết nối. Bấm → Bản đồ / Dữ liệu của dự án.
 * Từ điển vi/en riêng (CO_TU_DIEN_RIENG).
 */
const T = {
  vi: {
    title: 'Tổng quan', projects: 'Dự án', sensors: 'Cảm biến có số mới', stale: 'Cảm biến chưa có số mới', alarm: 'Đang cảnh báo', offline: 'Thiết bị mất kết nối',
    last: 'Lần đo cuối', never: 'chưa có số', map: 'Bản đồ', data: 'Dữ liệu', ok: 'Bình thường', devices: (g: number, c: number) => `${g} gateway · ${c} máy thu thập`,
    off: (n: number) => `${n} mất kết nối`, alarmT: 'Cảm biến đang cảnh báo', none: 'Không có cảm biến nào đang cảnh báo.', updated: 'Cập nhật', empty: 'Chưa có dự án nào.',
    ago: (m: number) => m < 1 ? 'vừa xong' : m < 60 ? `${m} phút trước` : m < 1440 ? `${Math.round(m / 60)} giờ trước` : `${Math.round(m / 1440)} ngày trước`,
    act: 'Cần xử lý ngay', actSort: 'Sắp theo mức, rồi thời gian chưa tiếp nhận', openAlarms: 'Mở trang Cảnh báo', level: 'Mức', sensor: 'Cảm biến', project: 'Dự án',
    valueLimit: 'Giá trị / ngưỡng', unacked: 'Chưa tiếp nhận', cmd: 'Lệnh', ack: 'Tiếp nhận', acked: 'Đã tiếp nhận', inTime: 'Trong hạn', noAct: 'Không có hồ sơ cảnh báo nào cần xử lý.',
    all: 'Tất cả', needAct: 'Cần xử lý', needCfg: 'Chờ cấu hình', bulletin: 'Xuất bản tin trạng thái', lost: 'Mất dữ liệu', exceed: 'Đang vượt ngưỡng', ackDone: (c: string) => `Đã tiếp nhận ${c}.`,
    madeAt: 'Lập lúc', madeBy: 'người lập', bulletinTitle: 'Bản tin trạng thái quan trắc',
  },
  en: {
    title: 'Overview', projects: 'Projects', sensors: 'Sensors with fresh data', stale: 'Sensors without fresh data', alarm: 'In alarm', offline: 'Devices offline',
    last: 'Last reading', never: 'no data yet', map: 'Map', data: 'Data', ok: 'Normal', devices: (g: number, c: number) => `${g} gateways · ${c} collectors`,
    off: (n: number) => `${n} offline`, alarmT: 'Sensors in alarm', none: 'No sensor is in alarm.', updated: 'Updated', empty: 'No project yet.',
    ago: (m: number) => m < 1 ? 'just now' : m < 60 ? `${m} min ago` : m < 1440 ? `${Math.round(m / 60)} h ago` : `${Math.round(m / 1440)} d ago`,
    act: 'Needs action now', actSort: 'Sorted by level, then time unacknowledged', openAlarms: 'Open Alarms page', level: 'Level', sensor: 'Sensor', project: 'Project',
    valueLimit: 'Value / limit', unacked: 'Unacknowledged', cmd: 'Action', ack: 'Acknowledge', acked: 'Acknowledged', inTime: 'Within deadline', noAct: 'No alarm records need action.',
    all: 'All', needAct: 'Needs action', needCfg: 'Awaiting setup', bulletin: 'Export status bulletin', lost: 'Data lost', exceed: 'Exceeding thresholds', ackDone: (c: string) => `${c} acknowledged.`,
    madeAt: 'Made at', madeBy: 'by', bulletinTitle: 'Monitoring status bulletin',
  },
}

export function Overview({ go, userName }: { go: (route: string) => void; userName?: string }) {
  const lang = useContext(LangContext)
  const L = lang === 'en' ? T.en : T.vi
  const [h, setH] = useState<OverviewHealth | null>(null)
  const [s, setS] = useState<OverviewSummary | null>(null)
  const [err, setErr] = useState<string | null>(null)
  const [act, setAct] = useState<AlarmItem[] | null>(null)
  const [chip, setChip] = useState<ChipDuAn>('all')
  const [sort, setSort] = useState<SortState>(null)
  const load = useCallback(async () => {
    try { const [a, b, c] = await Promise.all([api.overviewHealth(), api.overviewSummary(), api.openAlarms()]); setH(a); setS(b); setAct(c); setErr(null) }
    catch (e) { setErr((e as Error).message) }
  }, [])
  useEffect(() => {
    void load()
    const t = window.setInterval(() => { if (document.visibilityState === 'visible') void load() }, 60000)
    // tải trước Bản đồ ở nền khi trình duyệt rảnh – bấm sang Bản đồ là mở ngay
    const idle = (window as unknown as { requestIdleCallback?: (f: () => void) => void }).requestIdleCallback ?? ((f: () => void) => window.setTimeout(f, 2500))
    idle(() => { void import('./MapPage') })
    return () => window.clearInterval(t)
  }, [load])
  useLiveAll(() => { void load() })

  const now = h ? new Date(h.serverTimeUtc).getTime() : Date.now()
  const ago = (t: string | null) => t ? L.ago(Math.max(0, Math.round((now - new Date(t).getTime()) / 60000))) : L.never
  const alarmOf = (pid: string) => s?.alarmProjects.find(a => a.projectId === pid)
  const totals = h ? {
    fresh: h.projects.reduce((a, p) => a + p.fresh, 0), stale: h.projects.reduce((a, p) => a + p.stale, 0),
    off: h.projects.reduce((a, p) => a + p.gatewaysOffline + p.collectorsOffline, 0),
  } : null
  const open = (pid: string, route: string) => { saveProject(pid); go(`${route}?p=${pid}`) }

  const rows = act ? sortRows(thuTu(act), sort, { muc: x => x.levelRank, cb: x => x.pointCode ?? x.measurementCode, da: x => x.projectName ?? '',
    cho: x => x.awaitingAck && x.ackDueAt ? new Date(x.ackDueAt).getTime() : Number.MAX_SAFE_INTEGER }) : null
  const firstAwaiting = rows?.find(x => x.awaitingAck)?.episodeId
  const ack = async (x: AlarmItem) => { try { await api.ackAlarm(x.episodeId); notify(L.ackDone(x.pointCode ?? x.measurementCode)); await load() } catch (e) { setErr((e as Error).message) } }
  const counts = h ? demDuAn(h.projects) : null
  const lost = h ? h.projects.reduce((n, p) => n + p.stale, 0) : 0
  // 2.1 (17): bản tin trạng thái 1 trang – in / lưu PDF từ trình duyệt; có giờ lập và người lập; không gửi tự động
  const bulletin = () => {
    if (!h) return
    const w = window.open('', '_blank'); if (!w) return
    const esc = (v: unknown) => String(v ?? '').replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' })[c]!)
    const kpi = [[L.projects, h.projects.length], [L.sensors, `${totals!.fresh} / ${totals!.fresh + totals!.stale}`], [L.lost, lost], [L.exceed, s?.sensorsAlarm ?? 0], [L.offline, totals!.off]]
    w.document.write(`<!doctype html><html lang="${lang}"><meta charset="utf-8"><title>${esc(L.bulletinTitle)}</title><style>body{font:13px Segoe UI,Arial,sans-serif;margin:24px;color:#0C1E33}h1{font-size:20px;margin:0 0 4px}table{border-collapse:collapse;width:100%;margin:10px 0}td,th{border:1px solid #DCE3EC;padding:4px 6px;text-align:left}th{background:#F3F5F8}.k{display:flex;gap:10px}.k div{border:1px solid #DCE3EC;padding:6px 10px;border-radius:6px}.k b{display:block;font-size:20px}@media print{button{display:none}}</style>
<h1>${esc(L.bulletinTitle)}</h1><div>${esc(L.madeAt)} ${esc(new Date().toLocaleString(lang === 'en' ? 'en-GB' : 'vi-VN'))}${userName ? ` · ${esc(L.madeBy)} ${esc(userName)}` : ''}</div>
<div class="k">${kpi.map(([k, v]) => `<div>${esc(k)}<b>${esc(v)}</b></div>`).join('')}</div>
<h2>${esc(L.act)}</h2><table><tr><th>${esc(L.level)}</th><th>${esc(L.sensor)}</th><th>${esc(L.project)}</th><th>${esc(L.valueLimit)}</th><th>${esc(L.unacked)}</th></tr>
${(rows ?? []).map(x => `<tr><td>${esc(x.levelLabel)}</td><td>${esc(x.pointCode ?? x.measurementCode)}</td><td>${esc(x.projectName)}</td><td>${esc(soDo(x.value, x.unit))} / ${esc(soDo(x.limit, x.unit))} ${esc(x.unit)}</td><td>${esc(x.awaitingAck ? conLai(x.ackDueAt, now) : L.acked)}</td></tr>`).join('')}</table>
<h2>${esc(L.projects)}</h2><table><tr><th>${esc(L.project)}</th><th></th><th>${esc(L.sensors)}</th><th>${esc(L.last)}</th></tr>
${h.projects.map(p => `<tr><td>${esc(p.name)}</td><td>${esc(lang === 'en' ? p.statusLabelEn : p.statusLabel)}</td><td>${p.fresh}/${p.fresh + p.stale}</td><td>${esc(ago(p.lastMeasuredAtUtc))}</td></tr>`).join('')}</table>
<button onclick="print()">PDF</button>`)
    w.document.close(); w.focus(); setTimeout(() => w.print(), 300)
  }

  return <div className="ov">
    <div className="ov-head"><span className="grow" /><button type="button" onClick={bulletin} disabled={!h}><Icon name="Download" />{L.bulletin}</button></div>
    <div className="tl-kpis">
      <div className="tl-kpi"><span>{L.projects}</span><b>{h ? h.projects.length : '…'}</b></div>
      <div className="tl-kpi ok"><span>{L.sensors}</span><b>{totals ? <>{totals.fresh}<small className="muted"> / {totals.fresh + totals.stale}</small></> : '…'}</b></div>
      <div className={'tl-kpi ' + (lost > 0 ? 'warn' : '')}><span>{L.lost}</span><b>{h ? lost : '…'}</b></div>
      <div className={'tl-kpi ' + (s && s.sensorsAlarm > 0 ? 'err' : 'ok')}><span>{L.exceed}</span><b>{s ? s.sensorsAlarm : '…'}</b></div>
      <div className={'tl-kpi ' + (totals && totals.off > 0 ? 'err' : '')}><span>{L.offline}</span><b>{totals ? totals.off : '…'}</b></div>
    </div>
    {err && <div className="alert err">{err}</div>}
    <section className="card">
      <header className="ov-sec"><h3>{L.act}</h3><span className="muted small grow">{L.actSort}</span>
        <a href="#/canh-bao" className="small">{L.openAlarms} <Icon name="ArrowUpRight" size={14} /></a></header>
      {rows && rows.length === 0 && <p className="muted small">{L.noAct}</p>}
      {rows && rows.length > 0 && <div className="scroll"><table className="grid">
        <thead><tr><SortTh k="muc" s={sort} onSort={setSort}>{L.level}</SortTh><SortTh k="cb" s={sort} onSort={setSort}>{L.sensor}</SortTh>
          <SortTh k="da" s={sort} onSort={setSort}>{L.project}</SortTh><th>{L.valueLimit}</th><SortTh k="cho" s={sort} onSort={setSort}>{L.unacked}</SortTh><th>{L.cmd}</th></tr></thead>
        <tbody>{rows.slice(0, 20).map(x => {
          const t = conLai(x.ackDueAt, now)
          return <tr key={x.episodeId}>
            <td><span className={'tag ' + (LV_CLS[x.level] ?? 'err')}>{x.levelLabel}</span></td>
            <td className="mono"><b>{x.pointCode ?? x.measurementCode}</b></td>
            <td>{x.projectName}</td>
            <td className="num mono"><b>{soDo(x.value, x.unit)}</b> / {soDo(x.limit, x.unit)} {x.unit}</td>
            <td className={x.awaitingAck && x.tier >= 2 ? 'err-text' : ''}>{!x.awaitingAck ? L.acked : t ? (x.tier >= 2 ? t : `${L.inTime} · ${t}`) : L.unacked}</td>
            <td>{x.awaitingAck && <button type="button" className={'small' + (x.episodeId === firstAwaiting ? ' primary' : '')} onClick={() => void ack(x)}><Icon name="CheckCheck" size={14} />{L.ack}</button>}</td>
          </tr>
        })}</tbody></table></div>}
    </section>
    <header className="ov-sec"><h3>{L.projects}</h3><span className="grow" />
      {counts && <div className="chips">{([['all', L.all], ['action', L.needAct], ['config', L.needCfg]] as [ChipDuAn, string][]).map(([k, l]) =>
        <button key={k} type="button" className={'chip' + (chip === k ? ' on' : '')} onClick={() => setChip(k)}>{l} <b>{counts[k]}</b></button>)}</div>}</header>
    {h && h.projects.length === 0 && <p className="muted">{L.empty}</p>}
    <div className="ov-grid">{h && locDuAn([...h.projects].sort((x, y) => x.statusOrder - y.statusOrder || x.code.localeCompare(y.code)), chip).map(p => {
      const a = alarmOf(p.projectId)
      const total = p.fresh + p.stale
      const pct = total === 0 ? 0 : Math.round(100 * p.fresh / total)
      const off = p.gatewaysOffline + p.collectorsOffline
      return <article key={p.projectId} className={'card ov-card' + (p.status === 'ALARM' ? ' ov-alarm' : p.status === 'NORMAL' ? '' : ' ov-warn')}>
        <header><span className={'tag ' + ST_CLS[p.status]}>{p.status === 'ALARM' && a ? `${a.levelLabel} · ${a.active}` : lang === 'en' ? p.statusLabelEn : p.statusLabel}</span>
          <b>{p.name}</b><span className="muted small mono">{p.code}</span></header>
        <div className="ov-bar" title={`${p.fresh}/${total}`}><i style={{ width: `${pct}%` }} /></div>
        <div className="small">{p.fresh}/{total} · {L.last}: <b>{ago(p.lastMeasuredAtUtc)}</b></div>
        {(p.gateways + p.collectors) > 0 && <div className={'small ' + (off > 0 ? 'err-text' : 'muted')}>{L.devices(p.gateways, p.collectors)}{off > 0 ? ` · ${L.off(off)}` : ''}</div>}
        <footer><button type="button" className="small" onClick={() => open(p.projectId, 'ban-do')}><Icon name="Map" size={14} />{L.map}</button>
          <button type="button" className="small" onClick={() => open(p.projectId, 'du-lieu')}><Icon name="ChartLine" size={14} />{L.data}</button></footer>
      </article>
    })}</div>
    {h && <p className="muted small">{L.updated}: {new Date(h.serverTimeUtc).toLocaleTimeString(lang === 'en' ? 'en-GB' : 'vi-VN')}</p>}
  </div>
}
