import { useCallback, useEffect, useState } from 'react'
import { api, type OverviewSummary } from '../api'
import { tx } from '../lang/tx'
import { so3 } from '../so'

const LV: Record<string, string> = { RED: 'err', ORANGE: 'warn', YELLOW: 'warn-y' }

/**
 * Cột phải của Bản đồ = TỔNG QUAN (QĐ chủ dự án 26/11/2026): gọn như thanh menu bên trái, chỉ những gì cần thấy ngay –
 * số dự án, số cảm biến, dự án có cảnh báo, cảm biến đang cảnh báo. Bấm dự án → bản đồ chuyển dự án; bấm cảm biến → mở đúng điểm. Tự làm mới 30 giây.
 */
export function OverviewRail({ onProject, onSensor, onClose }: { onProject: (projectId: string) => void; onSensor: (projectId: string, pointId: string | null) => void
  onClose: () => void }) {
  const [s, setS] = useState<OverviewSummary | null>(null)
  const [err, setErr] = useState(false)
  const load = useCallback(async () => { try { setS(await api.overviewSummary()); setErr(false) } catch { setErr(true) } }, [])
  useEffect(() => { void load(); const t = window.setInterval(() => void load(), 30000); return () => window.clearInterval(t) }, [load])
  return <aside className="map-rail" aria-label={tx('Tổng quan')}>
    <div className="rail-head"><b>{tx('Tổng quan')}</b><button type="button" className="icon" onClick={onClose} aria-label={tx('Thu gọn')}>✕</button></div>
    {err && <p className="rail-note">{tx('Không tải được – thử lại sau.')}</p>}
    {s && <>
      <dl className="rail-stats">
        <dt>{tx('Dự án')}</dt><dd>{s.projects}</dd>
        <dt>{tx('Cảm biến')}</dt><dd>{s.sensors}</dd>
        <dt>{tx('Cảm biến cảnh báo')}</dt><dd className={s.sensorsAlarm ? 'bad' : ''}>{s.sensorsAlarm}</dd>
        <dt>{tx('Dự án có cảnh báo')}</dt><dd className={s.projectsAlarm ? 'bad' : ''}>{s.projectsAlarm}</dd>
      </dl>
      {s.alarmProjects.length === 0 && <p className="rail-note">{tx('Không có cảnh báo nào.')}</p>}
      {s.alarmProjects.length > 0 && <>
        <h4>{tx('Dự án có cảnh báo')}</h4>
        <ul className="rail-list">{s.alarmProjects.map(p => <li key={p.projectId}><button type="button" onClick={() => onProject(p.projectId)} title={p.name}>
          <span className={'rail-dot ' + (LV[p.level] ?? '')} /><span className="grow">{p.name}</span><span className="rail-n">{p.active}</span></button></li>)}</ul>
        <h4>{tx('Cảm biến cảnh báo')}</h4>
        <ul className="rail-list">{s.alarmSensors.map(a => <li key={a.measurementId}><button type="button" onClick={() => onSensor(a.projectId, a.pointId)}
          title={`${a.projectCode} · ${a.levelLabel}`}>
          <span className={'rail-dot ' + (LV[a.level] ?? '')} /><span className="grow mono">{a.pointCode ?? a.code}</span>
          <span className="rail-v">{a.value == null ? '—' : so3(a.value)} {a.unit}</span></button></li>)}</ul>
      </>}
    </>}
  </aside>
}
