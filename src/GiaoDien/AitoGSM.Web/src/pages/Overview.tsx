import { useCallback, useContext, useEffect, useState } from 'react'
import { api, type OverviewHealth, type OverviewSummary } from '../api'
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
  },
  en: {
    title: 'Overview', projects: 'Projects', sensors: 'Sensors with fresh data', stale: 'Sensors without fresh data', alarm: 'In alarm', offline: 'Devices offline',
    last: 'Last reading', never: 'no data yet', map: 'Map', data: 'Data', ok: 'Normal', devices: (g: number, c: number) => `${g} gateways · ${c} collectors`,
    off: (n: number) => `${n} offline`, alarmT: 'Sensors in alarm', none: 'No sensor is in alarm.', updated: 'Updated', empty: 'No project yet.',
    ago: (m: number) => m < 1 ? 'just now' : m < 60 ? `${m} min ago` : m < 1440 ? `${Math.round(m / 60)} h ago` : `${Math.round(m / 1440)} d ago`,
  },
}

export function Overview({ go }: { go: (route: string) => void }) {
  const lang = useContext(LangContext)
  const L = lang === 'en' ? T.en : T.vi
  const [h, setH] = useState<OverviewHealth | null>(null)
  const [s, setS] = useState<OverviewSummary | null>(null)
  const [err, setErr] = useState<string | null>(null)
  const load = useCallback(async () => {
    try { const [a, b] = await Promise.all([api.overviewHealth(), api.overviewSummary()]); setH(a); setS(b); setErr(null) }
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

  return <div className="ov">
    <div className="tl-kpis">
      <div className="tl-kpi"><span>{L.projects}</span><b>{h ? h.projects.length : '…'}</b></div>
      <div className="tl-kpi ok"><span>{L.sensors}</span><b>{totals ? totals.fresh : '…'}</b></div>
      <div className={'tl-kpi ' + (totals && totals.stale > 0 ? 'warn' : '')}><span>{L.stale}</span><b>{totals ? totals.stale : '…'}</b></div>
      <div className={'tl-kpi ' + (s && s.sensorsAlarm > 0 ? 'err' : 'ok')}><span>{L.alarm}</span><b>{s ? s.sensorsAlarm : '…'}</b></div>
      <div className={'tl-kpi ' + (totals && totals.off > 0 ? 'err' : '')}><span>{L.offline}</span><b>{totals ? totals.off : '…'}</b></div>
    </div>
    {err && <div className="alert err">{err}</div>}
    {h && h.projects.length === 0 && <p className="muted">{L.empty}</p>}
    <div className="ov-grid">{h && [...h.projects].sort((x, y) => x.statusOrder - y.statusOrder || x.code.localeCompare(y.code)).map(p => {
      const a = alarmOf(p.projectId)
      const total = p.fresh + p.stale
      const pct = total === 0 ? 0 : Math.round(100 * p.fresh / total)
      const off = p.gatewaysOffline + p.collectorsOffline
      return <article key={p.projectId} className={'card ov-card' + (p.status === 'ALARM' ? ' ov-alarm' : p.status === 'NORMAL' ? '' : ' ov-warn')}>
        <header><b>{p.code}</b><span className="muted small">{p.name}</span>
          {/* B3 (R04): nhãn do máy chủ tính – không tự suy ra "Bình thường" khi không có cảnh báo */}
          <span className={'tag ' + ST_CLS[p.status]}>{p.status === 'ALARM' && a ? `${a.levelLabel} · ${a.active}` : lang === 'en' ? p.statusLabelEn : p.statusLabel}</span></header>
        <div className="ov-bar" title={`${p.fresh}/${total}`}><i style={{ width: `${pct}%` }} /></div>
        <div className="small">{p.fresh}/{total} · {L.last}: <b>{ago(p.lastMeasuredAtUtc)}</b></div>
        {(p.gateways + p.collectors) > 0 && <div className={'small ' + (off > 0 ? 'err-text' : 'muted')}>{L.devices(p.gateways, p.collectors)}{off > 0 ? ` · ${L.off(off)}` : ''}</div>}
        <footer><button type="button" className="small" onClick={() => open(p.projectId, 'ban-do')}>{L.map}</button>
          <button type="button" className="small" onClick={() => open(p.projectId, 'du-lieu')}>{L.data}</button></footer>
      </article>
    })}</div>
    <h4>{L.alarmT}</h4>
    {s && s.alarmSensors.length === 0 && <p className="muted small">{L.none}</p>}
    {s && s.alarmSensors.length > 0 && <div className="scroll"><table className="grid small"><tbody>{s.alarmSensors.slice(0, 20).map(x =>
      <tr key={x.measurementId} className={x.level === 'RED' ? 'tl-bad' : 'tl-warn'} onClick={() => open(x.projectId, 'du-lieu')} style={{ cursor: 'pointer' }}>
        <td className="mono">{x.projectCode}</td><td className="mono">{x.pointCode ?? x.code}</td><td><span className={'tag ' + (LV_CLS[x.level] ?? 'err')}>{x.levelLabel}</span></td>
        <td className="num mono">{soDo(x.value, x.unit)} {x.unit}</td><td className="muted">{ago(x.lastMeasuredAt)}</td></tr>)}</tbody></table></div>}
    {h && <p className="muted small">{L.updated}: {new Date(h.serverTimeUtc).toLocaleTimeString(lang === 'en' ? 'en-GB' : 'vi-VN')}</p>}
  </div>
}
