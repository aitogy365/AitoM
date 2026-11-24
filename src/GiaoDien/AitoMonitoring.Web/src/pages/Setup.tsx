import { useCallback, useEffect, useState } from 'react'
import { api, type Me, type OverviewData, type Project } from '../api'
import { ErrorBox } from '../ui'
import { CustomersProjects } from './CustomersProjects'
import { PointsPage } from './PointsPage'
import { QuickZ8Ai, StationsDevices } from './StationsDevices'
import { DeviceLibrary, EngineeringPage } from './Engineering'
import { AlarmsPage, ThresholdSetup } from './Alarms'
import { MaintenancePage } from './Maintenance'
import { SystemPage } from './SystemPage'
import { IngestLog } from './IngestLog'
import { AnomalyReview } from './AnomalyReview'
import { msg, tx, type MsgRef } from '../lang/tx'

const PROJECT_KEY = 'aito.project'

const TABS: [id: string, label: MsgRef][] = [
  ['', msg('Thiết bị')], ['canh-bao', msg('Cảnh báo')], ['nguong', msg('Ngưỡng cảnh báo')], ['bao-tri', msg('Bảo trì')], ['bat-thuong', msg('Duyệt bất thường')], ['du-an', msg('Dự án & khách hàng')], ['diem', msg('Điểm quan trắc')], ['he-so', msg('Hệ số & công thức')],
  ['nang-cao', msg('Trạm & kênh (nâng cao)')], ['thu-vien', msg('Thư viện thiết bị')], ['nhat-ky', msg('Nhật ký tiếp nhận')], ['tai-khoan', msg('Tài khoản & hệ thống')],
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
        <button key={id} type="button" className={cur === id ? 'on' : ''} onClick={() => go(id ? `cai-dat/${id}` : 'cai-dat')}>{tx(label)}</button>)}</div>
      {cur === '' && <Devices go={go} />}
      {cur === 'canh-bao' && <AlarmsPage admin go={go} />}
      {cur === 'nguong' && <ThresholdSetup />}
      {cur === 'bao-tri' && <MaintenancePage />}
      {cur === 'du-an' && <CustomersProjects />}
      {cur === 'diem' && <PointsPage me={me} />}
      {cur === 'he-so' && <EngineeringPage />}
      {cur === 'nang-cao' && <StationsDevices />}
      {cur === 'thu-vien' && <DeviceLibrary />}
      {cur === 'bat-thuong' && <AnomalyReview />}
      {cur === 'nhat-ky' && <IngestLog />}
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
    <h3>{tx('Bước 1 – Tạo dự án')}</h3><p>{tx('Chưa có dự án nào.')}</p><button className="primary" onClick={() => go('cai-dat/du-an')}>{tx('Tạo dự án')}</button></section>
  const p = projects?.find(x => x.projectId === project)
  return (
    <>
      <div className="toolbar">
        <label className="inline">{tx('Dự án')}<select value={project} onChange={e => setProject(e.target.value)}>
          {projects?.map(x => <option key={x.projectId} value={x.projectId}>{x.code} – {x.name}</option>)}</select></label>
        <button type="button" className="small" onClick={() => go('cai-dat/du-an')}>{tx('+ Dự án mới')}</button>
        <span className="grow" />
        {project && <button className="primary" onClick={() => setQuick(true)}>{tx('+ Thêm Seneca Z-8AI')}</button>}
      </div>
      <ErrorBox error={error} />
      {quick && project && <QuickZ8Ai project={project} projectName={p?.code ?? ''} onClose={() => setQuick(false)} onDone={load} />}
      {d && d.devices.length === 0 && <section className="card">
        <h3>{tx('Thêm thiết bị đầu tiên')}</h3>
        <ol>
          <li>{tx('Bấm')} <b>{tx('+ Thêm Seneca Z-8AI')}</b>{tx(', nhập số serial, tích các kênh có cảm biến →')} <b>{tx('Thiết lập')}</b>.</li>
          <li>{tx('Trên máy tính nối thiết bị: chạy')} <span className="mono">aito-collector</span>{tx(', dán token được cấp.')}</li>
          <li>{tx('Xong. Số liệu hiện ở')} <a href="#/tong-quan">{tx('Tổng quan')}</a> {tx('sau khoảng một phút.')}</li>
        </ol>
      </section>}
      {d && d.devices.map(x => {
        const sensors = d.sensors.filter(s => s.device === x.serial)
        const chans = (x.channels as { channel: number; state: string; electrical: number | null; unit: string }[] | null) ?? []
        return <section className="card" key={x.dataloggerId}>
          <div className="toolbar"><h3 className="grow">{x.model} <span className="mono small">{x.serial}</span> <span className="muted small">· {x.station}</span></h3>
            <span className={'tag ' + (x.status === 'OK' ? 'ok' : x.status === 'CHUA_KET_NOI' ? '' : 'off')}>{x.status === 'OK' ? tx('Đang chạy') : x.detail}</span>
            <button type="button" className="small" onClick={() => setQuick(true)}>{tx('Thêm kênh / đổi thông số')}</button></div>
          <table className="grid small"><thead><tr><th>{tx('Kênh')}</th><th>{tx('Cảm biến')}</th><th>{tx('Tín hiệu hiện tại')}</th><th>{tx('Tình trạng')}</th></tr></thead>
            <tbody>{[1, 2, 3, 4, 5, 6, 7, 8].map(n => {
              const s = sensors.find(y => y.channel === String(n))
              const c = chans.find(y => y.channel === n)
              const state = !s ? tx('Chưa sử dụng') : c?.state === 'SIGNAL_LOSS' ? tx('Mất tín hiệu') : c?.state === 'OUT_OF_RANGE' ? tx('Vượt dải đo') : s.status === 'OK' ? tx('Bình thường') : s.status === 'TRE' ? tx('Trễ số liệu') : tx('Chờ số liệu')
              const good = state === tx('Bình thường')
              return <tr key={n} className={!s ? 'muted' : undefined}><td>{n}</td><td className="mono">{s?.code ?? '—'}</td>
                <td className="mono">{c?.electrical == null ? '—' : `${(c.unit === 'µA' ? c.electrical / 1000 : c.electrical).toFixed(3)} ${c.unit === 'µA' ? 'mA' : c.unit}`}</td>
                <td>{s ? <span className={'tag ' + (good ? 'ok' : 'off')}>{state}</span> : state}</td></tr>
            })}</tbody></table>
        </section>
      })}
      <p className="muted small">{tx('Thiết bị loại khác (Huasi, Geositer…) và chỉnh chi tiết: thẻ')} <a href="#/cai-dat/nang-cao">{tx('Trạm & kênh (nâng cao)')}</a>.</p>
    </>
  )
}
