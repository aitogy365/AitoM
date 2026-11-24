import { useCallback, useEffect, useState } from 'react'
import { api, type AlarmItem, type AlarmStateItem, type OverviewData, type Project } from '../api'
import { ErrorBox } from '../ui'

const PROJECT_KEY = 'aito.project'

const DEV: Record<string, [string, string]> = {
  OK: ['ok', 'Đang chạy'], LOI: ['off', 'Lỗi đọc'], MAT_LIEN_LAC: ['off', 'Mất liên lạc'], CHUA_KET_NOI: ['', 'Chưa kết nối'],
}
const ALM: Record<string, string> = { NORMAL: 'Không vượt', NOT_CONFIGURED: 'Chưa đặt ngưỡng', INSUFFICIENT_DATA: 'Chưa đủ căn cứ' }
const SEN: Record<string, [string, string]> = {
  OK: ['ok', 'Bình thường'], TRE: ['off', 'Trễ số liệu'], CHUA_CO_SO_LIEU: ['', 'Chưa có số liệu'], CHUA_NOI: ['', 'Chưa nối thiết bị'],
}

function ago(iso: string | null, now: number) {
  if (!iso) return '—'
  const s = Math.max(0, Math.round((now - new Date(iso).getTime()) / 1000))
  return s < 90 ? `${s} giây trước` : s < 5400 ? `${Math.round(s / 60)} phút trước` : s < 172800 ? `${Math.round(s / 3600)} giờ trước` : `${Math.round(s / 86400)} ngày trước`
}

/** Trang chủ: mọi thứ người vận hành cần thấy ngay – thiết bị chạy hay lỗi, cảm biến có số mới không, giá trị mới nhất. Tự làm mới 30 giây. */
export function Overview({ admin, go }: { admin: boolean; go: (r: string) => void }) {
  const [projects, setProjects] = useState<Project[] | null>(null)
  const [project, setProject] = useState(() => { try { return localStorage.getItem(PROJECT_KEY) ?? '' } catch { return '' } })
  const [d, setD] = useState<OverviewData | null>(null)
  const [al, setAl] = useState<Record<string, AlarmStateItem>>({})
  const [active, setActive] = useState<AlarmItem[]>([])
  const [error, setError] = useState<unknown>(null)
  const [now, setNow] = useState(Date.now())

  useEffect(() => { api.projects().then(p => { setProjects(p); if (!p.some(x => x.projectId === project) && p[0]) setProject(p[0].projectId) }, setError) }, []) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { try { if (project) localStorage.setItem(PROJECT_KEY, project) } catch { /* bỏ qua */ } }, [project])
  const load = useCallback(async () => {
    if (!project) return
    try {
      const [o, a, act] = await Promise.all([api.overview(project), api.alarmStates(project).catch(() => [] as AlarmStateItem[]), api.alarms(project, 'ACTIVE', false).catch(() => [] as AlarmItem[])])
      setActive(act); setD(o); setAl(Object.fromEntries(a.map(x => [x.measurementId, x]))); setError(null); setNow(Date.now())
    } catch (e) { setError(e) }
  }, [project])
  useEffect(() => { setD(null); void load(); const t = setInterval(() => void load(), 30000); return () => clearInterval(t) }, [load])

  if (projects?.length === 0) return <section className="card">
    <h3>Chưa có dự án</h3>
    {admin ? <><p>Bắt đầu bằng việc tạo dự án, rồi thêm thiết bị.</p><button className="primary" onClick={() => go('cai-dat/du-an')}>Tạo dự án</button></>
      : <p className="muted">Tài khoản chưa được cấp quyền xem dự án nào.</p>}
  </section>

  return (
    <>
      <div className="toolbar">
        {projects && projects.length > 1 && <label className="inline">Dự án
          <select value={project} onChange={e => setProject(e.target.value)}>
            {projects.map(p => <option key={p.projectId} value={p.projectId}>{p.code} – {p.name}</option>)}</select></label>}
        {projects?.length === 1 && <h3>{projects[0].code} – {projects[0].name}</h3>}
        <span className="grow" />
        {d && <span className="muted small">Cập nhật {new Date(d.at).toLocaleTimeString()} · tự làm mới mỗi 30 giây</span>}
        {admin && <button className="primary" onClick={() => go('cai-dat')}>+ Thêm thiết bị</button>}
      </div>
      <ErrorBox error={error} />
      {!d ? !error && <p className="muted">Đang tải…</p> : <>
        <div className="tiles">
          <div className={'tile ' + (d.devicesProblem ? 'bad' : 'good')}><b>{d.devicesOk}/{d.devices.length}</b><span>thiết bị đang chạy</span></div>
          <div className={'tile ' + (d.sensorsLate ? 'bad' : 'good')}><b>{d.sensorsOk}/{d.sensors.length}</b><span>cảm biến có số liệu mới</span></div>
          <div className={'tile ' + (d.sensorsLate ? 'bad' : '')}><b>{d.sensorsLate}</b><span>cảm biến trễ số liệu</span></div>
          <div className="tile"><b>{d.sensorsNoData}</b><span>chưa có số liệu</span></div>
          {(() => { const n = Object.values(al).filter(x => x.state === 'ACTIVE').length
            return <div className={'tile ' + (n ? 'bad' : '')} role="link" onClick={() => go('canh-bao')}><b>{n}</b><span>cảm biến đang vượt ngưỡng</span></div> })()}
        </div>

        {active.length > 0 && <section className="card alarm-strip">
          <h3>⚠ Cảnh báo đang hoạt động ({active.length})</h3>
          <ul className="plain">{active.slice(0, 8).map(a => <li key={a.episodeId}>
            <span className={'tag ' + (a.level === 'RED' ? 'err' : 'warn')}>{a.levelLabel}</span> <b className="mono">{a.measurementCode}</b>{a.pointCode && ` · ${a.pointCode}`}
            {' '}– {a.value?.toLocaleString(undefined, { maximumFractionDigits: 4 })} {a.unit} (ngưỡng {a.limit?.toLocaleString(undefined, { maximumFractionDigits: 4 })}) · {ago(a.lastMeasuredAt, now)}
            {!a.read && <span className="tag warn small"> mới</span>}</li>)}</ul>
          <div className="actions left"><button onClick={() => go('canh-bao')}>Xem tất cả cảnh báo</button></div>
        </section>}

        {d.devices.length === 0 && d.sensors.length === 0 && <section className="card">
          <p>Dự án chưa có thiết bị.</p>
          {admin && <button className="primary" onClick={() => go('cai-dat')}>Thêm thiết bị</button>}
        </section>}

        {d.devices.length > 0 && <section className="card">
          <h3>Thiết bị</h3>
          <table className="grid"><thead><tr><th>Thiết bị</th><th>Trạm</th><th>Tình trạng</th><th>Báo về lần cuối</th><th></th></tr></thead>
            <tbody>{d.devices.map(x => <tr key={x.dataloggerId}>
              <td><b>{x.model}</b> <span className="mono small">{x.serial}</span></td><td>{x.station ?? '—'}</td>
              <td><span className={'tag ' + (DEV[x.status]?.[0] ?? '')}>{DEV[x.status]?.[1] ?? x.status}</span>{x.status !== 'OK' && <div className="muted small">{x.detail}</div>}</td>
              <td>{ago(x.lastHeartbeat, now)}{x.responseMs != null && <span className="muted small"> · {x.responseMs} ms</span>}</td>
              <td>{admin && x.status !== 'OK' && <button className="small" onClick={() => go('cai-dat')}>Xử lý</button>}</td></tr>)}</tbody></table>
        </section>}

        {d.sensors.length > 0 && <section className="card">
          <h3>Cảm biến</h3>
          <table className="grid"><thead><tr><th>Cảm biến</th><th>Vị trí</th><th>Giá trị mới nhất</th><th>Lúc</th><th>Tình trạng</th><th>Cảnh báo</th></tr></thead>
            <tbody>{d.sensors.map(s => <tr key={s.measurementId}>
              <td className="mono">{s.code}</td>
              <td>{s.point ?? (s.device ? <span className="muted small">{s.device} · kênh {s.channel}</span> : '—')}</td>
              <td className="mono">{s.value == null ? '—' : `${s.value.toLocaleString(undefined, { maximumFractionDigits: 4 })} ${s.unit}`}</td>
              <td>{ago(s.measuredAt, now)}</td>
              <td><span className={'tag ' + (SEN[s.status]?.[0] ?? '')}>{SEN[s.status]?.[1] ?? s.status}</span></td>
              <td>{(() => { const a = al[s.measurementId]; if (!a) return '—'
                if (a.state === 'ACTIVE') return <a href="#/canh-bao" className={'tag ' + (a.level === 'RED' ? 'err' : 'warn')}>Vượt {a.levelLabel}</a>
                return <span className="muted small">{ALM[a.state] ?? a.state}</span> })()}</td></tr>)}</tbody></table>
          <div className="actions left"><button onClick={() => go('du-lieu')}>Xem đồ thị & lịch sử</button></div>
        </section>}
      </>}
    </>
  )
}
