import { useCallback, useEffect, useState } from 'react'
import { api, type Me, type OverviewData, type Project } from '../api'
import { ErrorBox } from '../ui'
import { CustomersProjects } from './CustomersProjects'
import { PointsPage } from './PointsPage'
import { QuickZ8Ai, StationsDevices } from './StationsDevices'
import { DeviceLibrary, EngineeringPage } from './Engineering'
import { ThresholdSetup } from './Alarms'
import { SystemPage } from './SystemPage'

const PROJECT_KEY = 'aito.project'

const TABS: [id: string, label: string][] = [
  ['', 'Thiết bị'], ['nguong', 'Ngưỡng cảnh báo'], ['du-an', 'Dự án & khách hàng'], ['diem', 'Điểm quan trắc'], ['he-so', 'Hệ số & công thức'],
  ['nang-cao', 'Trạm & kênh (nâng cao)'], ['thu-vien', 'Thư viện thiết bị'], ['tai-khoan', 'Tài khoản & hệ thống'],
]

/**
 * Cài đặt (QĐ đơn giản hóa 24/11/2026): một chỗ cho mọi việc thiết lập. Mặc định là "Thiết bị" – thêm thiết bị bằng một màn hình,
 * phần bên trong (trạm, kênh, phép đo, token, nối kênh) hệ thống tự làm. Các màn chi tiết cũ để ở các thẻ sau khi cần chỉnh đặc biệt.
 */
export function Setup({ me, tab, go }: { me: Me; tab?: string; go: (r: string) => void }) {
  const cur = TABS.some(([id]) => id === (tab ?? '')) ? (tab ?? '') : ''
  return (
    <>
      <div className="tabs">{TABS.map(([id, label]) =>
        <button key={id} type="button" className={cur === id ? 'on' : ''} onClick={() => go(id ? `cai-dat/${id}` : 'cai-dat')}>{label}</button>)}</div>
      {cur === '' && <Devices go={go} />}
      {cur === 'nguong' && <ThresholdSetup />}
      {cur === 'du-an' && <CustomersProjects />}
      {cur === 'diem' && <PointsPage me={me} />}
      {cur === 'he-so' && <EngineeringPage />}
      {cur === 'nang-cao' && <StationsDevices />}
      {cur === 'thu-vien' && <DeviceLibrary />}
      {cur === 'tai-khoan' && <SystemPage me={me} />}
    </>
  )
}

function Devices({ go }: { go: (r: string) => void }) {
  const [projects, setProjects] = useState<Project[] | null>(null)
  const [project, setProject] = useState(() => { try { return localStorage.getItem(PROJECT_KEY) ?? '' } catch { return '' } })
  const [d, setD] = useState<OverviewData | null>(null)
  const [quick, setQuick] = useState(false)
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { api.projects().then(p => { setProjects(p); if (!p.some(x => x.projectId === project) && p[0]) setProject(p[0].projectId) }, setError) }, []) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { try { if (project) localStorage.setItem(PROJECT_KEY, project) } catch { /* bỏ qua */ } }, [project])
  const load = useCallback(async () => { if (project) try { setD(await api.overview(project)); setError(null) } catch (e) { setError(e) } }, [project])
  useEffect(() => { setD(null); void load() }, [load])

  if (projects?.length === 0) return <section className="card">
    <h3>Bước 1 – Tạo dự án</h3><p>Chưa có dự án nào.</p><button className="primary" onClick={() => go('cai-dat/du-an')}>Tạo dự án</button></section>
  const p = projects?.find(x => x.projectId === project)
  return (
    <>
      <div className="toolbar">
        <label className="inline">Dự án<select value={project} onChange={e => setProject(e.target.value)}>
          {projects?.map(x => <option key={x.projectId} value={x.projectId}>{x.code} – {x.name}</option>)}</select></label>
        <button type="button" className="small" onClick={() => go('cai-dat/du-an')}>+ Dự án mới</button>
        <span className="grow" />
        {project && <button className="primary" onClick={() => setQuick(true)}>+ Thêm Seneca Z-8AI</button>}
      </div>
      <ErrorBox error={error} />
      {quick && project && <QuickZ8Ai project={project} projectName={p?.code ?? ''} onClose={() => setQuick(false)} onDone={load} />}
      {d && d.devices.length === 0 && <section className="card">
        <h3>Thêm thiết bị đầu tiên</h3>
        <ol>
          <li>Bấm <b>+ Thêm Seneca Z-8AI</b>, nhập số serial, tích các kênh có cảm biến → <b>Thiết lập</b>.</li>
          <li>Trên máy tính nối thiết bị: chạy <span className="mono">aito-collector</span>, dán token được cấp.</li>
          <li>Xong. Số liệu hiện ở <a href="#/tong-quan">Tổng quan</a> sau khoảng một phút.</li>
        </ol>
      </section>}
      {d && d.devices.map(x => {
        const sensors = d.sensors.filter(s => s.device === x.serial)
        const chans = (x.channels as { channel: number; state: string; electrical: number | null; unit: string }[] | null) ?? []
        return <section className="card" key={x.dataloggerId}>
          <div className="toolbar"><h3 className="grow">{x.model} <span className="mono small">{x.serial}</span> <span className="muted small">· {x.station}</span></h3>
            <span className={'tag ' + (x.status === 'OK' ? 'ok' : x.status === 'CHUA_KET_NOI' ? '' : 'off')}>{x.status === 'OK' ? 'Đang chạy' : x.detail}</span>
            <button type="button" className="small" onClick={() => setQuick(true)}>Thêm kênh / đổi thông số</button></div>
          <table className="grid small"><thead><tr><th>Kênh</th><th>Cảm biến</th><th>Tín hiệu hiện tại</th><th>Tình trạng</th></tr></thead>
            <tbody>{[1, 2, 3, 4, 5, 6, 7, 8].map(n => {
              const s = sensors.find(y => y.channel === String(n))
              const c = chans.find(y => y.channel === n)
              const state = !s ? 'Chưa sử dụng' : c?.state === 'SIGNAL_LOSS' ? 'Mất tín hiệu' : c?.state === 'OUT_OF_RANGE' ? 'Vượt dải đo' : s.status === 'OK' ? 'Bình thường' : s.status === 'TRE' ? 'Trễ số liệu' : 'Chờ số liệu'
              const good = state === 'Bình thường'
              return <tr key={n} className={!s ? 'muted' : undefined}><td>{n}</td><td className="mono">{s?.code ?? '—'}</td>
                <td className="mono">{c?.electrical == null ? '—' : `${(c.unit === 'µA' ? c.electrical / 1000 : c.electrical).toFixed(3)} ${c.unit === 'µA' ? 'mA' : c.unit}`}</td>
                <td>{s ? <span className={'tag ' + (good ? 'ok' : 'off')}>{state}</span> : state}</td></tr>
            })}</tbody></table>
        </section>
      })}
      <p className="muted small">Thiết bị loại khác (Huasi, Geositer…) và chỉnh chi tiết: thẻ <a href="#/cai-dat/nang-cao">Trạm & kênh (nâng cao)</a>.</p>
    </>
  )
}
