import { useCallback, useContext, useEffect, useState } from 'react'
import { api, ApiError, type AlarmItem, type OverviewHealth } from '../api'
import { Icon } from '../icons'
import { SortTh } from '../ui'
import { sortRows, type SortState } from '../bang'
import { conLai, quaHan, thuTu } from '../canhbao'
import { demDuAn, locDuAn, type ChipDuAn } from '../tongquan'
import { dongThietBi, lanDoCuoi } from '../khung'
import { PageActions, TrangThai } from '../khungui'
import { notify } from '../actions'
import { LangContext } from '../i18n'
import { useLiveAll } from '../live'
import { routeOf, saveProject } from '../nav'
import { soDo } from '../so'

/**
 * Tổng quan nhẹ – trang đầu (giai đoạn C, chủ dự án 15/12/2026: "website duyệt mượt mà"; trước đây trang đầu là Bản đồ 1,2 MB).
 * GD-v3 2.1 (hồ sơ giao diện v3, 20/12/2026): theo DỰ ÁN ĐANG CHỌN ở khung («Tất cả dự án» → tổng quan nhiều dự án); 5 ô chỉ số cỡ 32
 * (Đang vượt ngưỡng nền hồng, mất kết nối màu cam); «Cần xử lý ngay» – nút chính cố định ở dòng mức cao nhất, «Quá hạn» theo HẠN tiếp nhận;
 * thẻ dự án: nhãn trạng thái trên tên, 2 dòng số mới / lần đo cuối, dòng thiết bị bỏ số 0; bản tin trạng thái PDF tải trực tiếp (máy chủ lập).
 * Cập nhật TỨC THÌ: luồng sự kiện /api/v1/stream → tải lại; vòng 60 s giữ làm lưới an toàn. Từ điển vi/en riêng (CO_TU_DIEN_RIENG).
 */
const T = {
  vi: {
    projects: 'Dự án', sensors: 'Cảm biến có số mới', offline: 'Thiết bị mất kết nối', map: 'Bản đồ', data: 'Dữ liệu', empty: 'Chưa có dự án nào.',
    act: 'Cần xử lý ngay', actSort: 'Sắp theo mức, rồi thời gian chưa tiếp nhận', openAlarms: 'Mở trang Cảnh báo', level: 'Mức', sensor: 'Cảm biến', project: 'Dự án',
    valueLimit: 'Giá trị / ngưỡng', unacked: 'Chưa tiếp nhận', cmd: 'Lệnh', ack: 'Tiếp nhận', acked: 'Đã tiếp nhận', inTime: 'Trong hạn', noAct: 'Không có hồ sơ cảnh báo nào cần xử lý.',
    all: 'Tất cả', needAct: 'Cần xử lý', needCfg: 'Chờ cấu hình', bulletin: 'Xuất bản tin trạng thái', lost: 'Mất dữ liệu', exceed: 'Đang vượt ngưỡng', ackDone: (c: string) => `Đã tiếp nhận ${c}.`,
    fresh: (a: number, b: number) => `${a}/${b} có số mới`, raw: (n: number) => `${n} kênh có số liệu thô`, last: 'Lần đo cuối', bulletinDone: 'Đã tải bản tin trạng thái (PDF).',
    bulletinErr: 'Không tạo được bản tin trạng thái.', bulletinBusy: 'Đang lập bản tin…', ackFor: (c: string) => `Tiếp nhận cảnh báo ${c}`,
  },
  en: {
    projects: 'Projects', sensors: 'Sensors with fresh data', offline: 'Devices offline', map: 'Map', data: 'Data', empty: 'No project yet.',
    act: 'Needs action now', actSort: 'Sorted by level, then time unacknowledged', openAlarms: 'Open Alarms page', level: 'Level', sensor: 'Sensor', project: 'Project',
    valueLimit: 'Value / limit', unacked: 'Unacknowledged', cmd: 'Action', ack: 'Acknowledge', acked: 'Acknowledged', inTime: 'Within deadline', noAct: 'No alarm records need action.',
    all: 'All', needAct: 'Needs action', needCfg: 'Awaiting setup', bulletin: 'Export status bulletin', lost: 'Data lost', exceed: 'Exceeding thresholds', ackDone: (c: string) => `${c} acknowledged.`,
    fresh: (a: number, b: number) => `${a}/${b} with fresh data`, raw: (n: number) => `${n} channels with raw data`, last: 'Last reading', bulletinDone: 'Status bulletin downloaded (PDF).',
    bulletinErr: 'Could not create the status bulletin.', bulletinBusy: 'Preparing bulletin…', ackFor: (c: string) => `Acknowledge alarm ${c}`,
  },
}

/** project: dự án đang chọn ở khung ('' = «Tất cả dự án»). */
export function Overview({ go, project = '' }: { go: (route: string) => void; userName?: string; project?: string }) {
  const lang = useContext(LangContext)
  const en = lang === 'en'
  const L = en ? T.en : T.vi
  const [h, setH] = useState<OverviewHealth | null>(null)
  const [err, setErr] = useState<string | null>(null)
  const [act, setAct] = useState<AlarmItem[] | null>(null)
  const [chip, setChip] = useState<ChipDuAn>('all')
  const [sort, setSort] = useState<SortState>(null)
  const [busy, setBusy] = useState(false)
  const load = useCallback(async () => {
    try { const [a, c] = await Promise.all([api.overviewHealth(project), api.openAlarms(project)]); setH(a); setAct(c); setErr(null) }
    catch (e) { setErr((e as Error).message) }
  }, [project])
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
  const totals = h ? {
    fresh: h.projects.reduce((a, p) => a + p.fresh, 0), all: h.projects.reduce((a, p) => a + p.fresh + p.stale, 0),
    lost: h.projects.reduce((a, p) => a + p.stale, 0), exceed: h.projects.reduce((a, p) => a + (p.alarmSensors ?? 0), 0),
    off: h.projects.reduce((a, p) => a + p.gatewaysOffline + p.collectorsOffline, 0),
  } : null
  const open = (pid: string, route: string) => { saveProject(pid); go(`${route}?p=${pid}`) }

  // Thứ tự mặc định (mức, rồi thời gian chờ) quyết định nút chính – không đổi khi người dùng bấm sắp xếp cột (hồ sơ 2.1 – 25)
  const ordered = act ? thuTu(act) : null
  const firstAwaiting = ordered?.find(x => x.awaitingAck)?.episodeId
  const rows = ordered ? sortRows(ordered, sort, { muc: x => x.levelRank, cb: x => x.pointCode ?? x.measurementCode, da: x => x.projectName ?? '',
    cho: x => x.awaitingAck && x.ackDueAt ? new Date(x.ackDueAt).getTime() : Number.MAX_SAFE_INTEGER }) : null
  const ack = async (x: AlarmItem) => { try { await api.ackAlarm(x.episodeId); notify(L.ackDone(x.pointCode ?? x.measurementCode)); await load() } catch (e) { setErr((e as Error).message) } }
  const counts = h ? demDuAn(h.projects) : null
  // 2.1 (17): bản tin trạng thái PDF 1 trang do máy chủ lập (giờ lập + người lập theo phiên đăng nhập) – tải xuống trực tiếp, không gửi tự động
  const bulletin = async () => {
    setBusy(true)
    try {
      const r = await fetch(api.overviewBulletinUrl(project, lang), { credentials: 'same-origin' })
      if (!r.ok) throw new ApiError(r.status, `HTTP_${r.status}`, r.statusText)
      const name = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(r.headers.get('Content-Disposition') ?? '')?.[1]
      const url = URL.createObjectURL(await r.blob())
      const a = document.createElement('a'); a.href = url; a.download = name ? decodeURIComponent(name) : 'ban-tin-trang-thai.pdf' // i18n-bo-qua: tên tệp
      document.body.appendChild(a); a.click(); a.remove(); setTimeout(() => URL.revokeObjectURL(url), 1000)
      notify(L.bulletinDone)
    } catch { setErr(L.bulletinErr) } finally { setBusy(false) }
  }
  // «Mở trang Cảnh báo – Đang vượt (mọi dự án)»: chế độ tất cả dự án khi đang xem Tất cả dự án (v=all – trang Cảnh báo đọc tham số này)
  const alarmsRoute = project ? 'canh-bao' : routeOf('canh-bao', { v: 'all' })

  return <div className="ov">
    <PageActions><button type="button" onClick={() => void bulletin()} disabled={!h || busy} title={busy ? L.bulletinBusy : L.bulletin}>
      <Icon name="Download" />{L.bulletin}</button></PageActions>
    <div className="ov-kpis">
      <div className="ov-kpi"><span>{L.projects}</span><b>{h ? h.projects.length : '…'}</b></div>
      <div className="ov-kpi"><span>{L.sensors}</span><b>{totals ? <>{totals.fresh}<small> / {totals.all}</small></> : '…'}</b></div>
      <div className="ov-kpi"><span>{L.lost}</span><b>{totals ? totals.lost : '…'}</b></div>
      <div className={'ov-kpi' + (totals && totals.exceed > 0 ? ' ov-kpi-alert' : '')}><span>{L.exceed}</span><b>{totals ? totals.exceed : '…'}</b></div>
      <div className={'ov-kpi' + (totals && totals.off > 0 ? ' warn' : '')}><span>{L.offline}</span><b>{totals ? totals.off : '…'}</b></div>
    </div>
    {err && <div className="alert err">{err}</div>}
    <section className="card ov-act">
      <header className="ov-sec"><h3>{L.act}</h3><span className="grow" /><span className="muted small">{L.actSort}</span>
        <a href={'#/' + alarmsRoute} className="ov-link" onClick={e => { e.preventDefault(); go(alarmsRoute) }}>{L.openAlarms} <Icon name="ArrowUpRight" size={14} /></a></header>
      {rows && rows.length === 0 && <p className="muted small ov-pad">{L.noAct}</p>}
      {rows && rows.length > 0 && <div className="scroll"><table className="grid ov-table">
        <thead><tr><SortTh k="muc" s={sort} onSort={setSort}>{L.level}</SortTh><SortTh k="cb" s={sort} onSort={setSort}>{L.sensor}</SortTh>
          <SortTh k="da" s={sort} onSort={setSort}>{L.project}</SortTh><th>{L.valueLimit}</th><SortTh k="cho" s={sort} onSort={setSort}>{L.unacked}</SortTh><th>{L.cmd}</th></tr></thead>
        <tbody>{rows.slice(0, 20).map(x => {
          const t = conLai(x.ackDueAt, now)
          const over = quaHan(x, now)
          const code = x.pointCode ?? x.measurementCode
          return <tr key={x.episodeId}>
            <td><TrangThai status={x.level}>{x.levelLabel}</TrangThai></td>
            <td className="mono"><b>{code}</b></td>
            <td>{x.projectName}</td>
            <td className="num"><b>{soDo(x.value, x.unit)}</b> / {soDo(x.limit, x.unit)} {x.unit}</td>
            <td className={over ? 'err-text ov-over' : ''}>{!x.awaitingAck ? L.acked : t ? (over ? t : `${L.inTime} · ${t}`) : L.unacked}</td>
            <td>{x.awaitingAck && <button type="button" className={'small' + (x.episodeId === firstAwaiting ? ' primary' : '')} onClick={() => void ack(x)}
              aria-label={L.ackFor(code)}><Icon name="CheckCheck" size={14} />{L.ack}</button>}</td>
          </tr>
        })}</tbody></table></div>}
    </section>
    <header className="ov-sec ov-sec-p"><h3>{L.projects}</h3><span className="grow" />
      {counts && <div className="ov-chips" role="group" aria-label={L.projects}>{([['all', L.all], ['action', L.needAct], ['config', L.needCfg]] as [ChipDuAn, string][]).map(([k, l]) =>
        <button key={k} type="button" className={'ov-chip' + (chip === k ? ' on' : '')} aria-pressed={chip === k} onClick={() => setChip(k)}>{l} {counts[k]}</button>)}</div>}</header>
    {h && h.projects.length === 0 && <p className="muted">{L.empty}</p>}
    <div className="ov-grid">{h && locDuAn([...h.projects].sort((x, y) => x.statusOrder - y.statusOrder || x.code.localeCompare(y.code)), chip).map(p => {
      const total = p.fresh + p.stale
      const pct = total === 0 ? 0 : Math.round(100 * p.fresh / total)
      const raw = p.status === 'AWAITING_ASSIGNMENT' && (p.unassignedChannels ?? 0) > 0
      return <article key={p.projectId} className="card ov-card">
        <TrangThai status={p.status} level={p.alarmLevel}>{en ? p.statusLabelEn : p.statusLabel}</TrangThai>
        <div className="ov-name"><b>{p.name}</b><span className="mono">{p.code}</span></div>
        <div className="ov-bar" title={`${p.fresh}/${total}`}><i style={{ width: `${pct}%` }} /></div>
        <div className="ov-lines">
          <span>{raw ? L.raw(p.unassignedChannels ?? 0) : L.fresh(p.fresh, total)}</span>
          <span className="muted">{L.last} {lanDoCuoi(p.lastMeasuredAtUtc, now, p.timezone, en)}</span>
        </div>
        {dongThietBi(p, en).map((d, i) => <div key={i} className="ov-dev muted">{d.text}</div>)}
        <footer><button type="button" className="small" onClick={() => open(p.projectId, 'ban-do')}><Icon name="Map" size={14} />{L.map}</button>
          <button type="button" className="small" onClick={() => open(p.projectId, 'du-lieu')}><Icon name="ChartLine" size={14} />{L.data}</button></footer>
      </article>
    })}</div>
  </div>
}
