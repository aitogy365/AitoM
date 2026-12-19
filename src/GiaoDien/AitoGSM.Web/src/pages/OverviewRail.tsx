import { useCallback, useEffect, useState } from 'react'
import { api, type OverviewSummary } from '../api'
import { tx } from '../lang/tx'
import { soDo } from '../so'

const LV: Record<string, string> = { RED: 'err', ORANGE: 'warn', YELLOW: 'warn-y' }
/** C5 (BC 16/12): lớp CSS của dòng cảnh báo theo MỨC – nền/chấm Vàng, Cam, Đỏ khác nhau; mức lạ coi như Đỏ (an toàn). */
export const alarmRowClass = (level?: string | null) => 'alarm lv-' + (LV[level ?? ''] ?? 'err')

/**
 * Cột phải của Bản đồ = TỔNG QUAN (QĐ chủ dự án 26/11/2026): gọn như thanh menu bên trái, chỉ những gì cần thấy ngay –
 * số dự án, số cảm biến, dự án có cảnh báo, cảm biến đang cảnh báo. Bấm dự án → bản đồ chuyển dự án; bấm cảm biến → mở đúng điểm. Tự làm mới 30 giây.
 */
export function OverviewRail({ onProject, onSensor, onData, collapsed, onToggle }: { onProject: (projectId: string) => void
  onSensor: (projectId: string, pointId: string | null) => void; onData: (projectId: string, measurementId: string) => void; collapsed: boolean; onToggle: () => void }) {
  const [s, setS] = useState<OverviewSummary | null>(null)
  const [err, setErr] = useState(false)
  const load = useCallback(async () => { try { setS(await api.overviewSummary()); setErr(false) } catch { setErr(true) } }, [])
  useEffect(() => { void load(); const t = window.setInterval(() => void load(), 30000); return () => window.clearInterval(t) }, [load])
  // Thu/mở CÙNG KIỂU thanh menu bên trái (Sửa lỗi đợt 1, 27/11/2026): thu gọn còn dải hẹp 56 px, nút «/» ở đáy cột (đối xứng: trái «, phải »).
  const toggleBtn = <button type="button" className="nav-mini-btn" onClick={onToggle} title={collapsed ? tx('Mở rộng') : tx('Thu gọn')}
    aria-label={collapsed ? tx('Mở rộng') : tx('Thu gọn')}>{collapsed ? '«' : '»'}</button>
  if (collapsed) return <aside className="map-rail mini" aria-label={tx('Tổng quan')}>
    <button type="button" className="rail-mini-open" onClick={onToggle} title={tx('Mở Tổng quan')} aria-label={tx('Mở Tổng quan')}>
      <span className="v">{tx('Tổng quan')}</span>
      {s && s.sensorsAlarm > 0 && <span className="rail-badge" title={tx('Cảm biến cảnh báo')}>{s.sensorsAlarm}</span>}
    </button>
    {toggleBtn}
  </aside>
  return <aside className="map-rail" aria-label={tx('Tổng quan')}>
    <div className="rail-body">
    <div className="rail-head"><b>{tx('Tổng quan')}</b></div>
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
        <ul className="rail-list">{s.alarmProjects.map(p => <li key={p.projectId} className={alarmRowClass(p.level)}>
          <button type="button" onClick={() => onProject(p.projectId)} title={tx('{a} – xem vùng 500 m quanh dự án trên bản đồ', { a: p.name })}>
          <span className={'rail-dot ' + (LV[p.level] ?? '')} /><span className="grow">{p.name}</span><span className="rail-n">{p.active}</span></button></li>)}</ul>
        <h4>{tx('Cảm biến cảnh báo')}</h4>
        <ul className="rail-list">{s.alarmSensors.map(a => <li key={a.measurementId} className={alarmRowClass(a.level)}>
          <button type="button" onClick={() => onSensor(a.projectId, a.pointId)} title={tx('{a} · {b} – xem vị trí trên bản đồ', { a: a.projectCode, b: a.levelLabel })}>
          <span className={'rail-dot ' + (LV[a.level] ?? '')} /><span className="grow mono">{a.pointCode ?? a.code} <span className="rail-proj muted small">{a.projectCode}</span></span>
          <span className="rail-v">{soDo(a.value, a.unit)} {a.unit}</span></button>
          <button type="button" className="rail-data" onClick={() => onData(a.projectId, a.measurementId)} title={tx('Xem dữ liệu')} aria-label={tx('Xem dữ liệu')}>📈</button></li>)}</ul>
      </>}
    </>}
    </div>
    {toggleBtn}
  </aside>
}
