import { useCallback, useEffect, useState } from 'react'
import { api, type AnomalyCaseItem, type Project } from '../api'
import { tx, txOr } from '../lang/tx'
import { ErrorBox } from '../ui'
import { CLS, KIND, n4, ReviewForm } from './Analysis'

/**
 * Cài đặt › Duyệt bất thường (QĐ 24/11: việc của AITOGY, tách khỏi màn hình Dữ liệu).
 * Liệt kê nghi vấn do các phiên phân tích phát hiện; kết luận theo bằng chứng (ALG-15) – phân loại do hệ thống tính.
 */
export function AnomalyReview() {
  const [projects, setProjects] = useState<Project[] | null>(null)
  const [project, setProject] = useState(() => { try { return localStorage.getItem('aito.project') ?? '' } catch { return '' } })
  const [onlyOpen, setOnlyOpen] = useState(true)
  const [cases, setCases] = useState<AnomalyCaseItem[] | null>(null)
  const [codes, setCodes] = useState<Record<string, string>>({})
  const [review, setReview] = useState<AnomalyCaseItem | null>(null)
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { api.projects().then(p => { setProjects(p); if (!p.some(x => x.projectId === project) && p[0]) setProject(p[0].projectId) }, setError) }, []) // eslint-disable-line react-hooks/exhaustive-deps
  const load = useCallback(async () => {
    if (!project) return
    setError(null)
    try {
      const [c, m] = await Promise.all([api.anomalyCases(project, onlyOpen), api.dataMeasurements(project)])
      setCases(c); setCodes(Object.fromEntries(m.map(x => [x.measurementId, x.pointCode ? `${x.pointCode} · ${x.code}` : x.code])))
    } catch (e) { setError(e) }
  }, [project, onlyOpen])
  useEffect(() => { void load() }, [load])

  return <>
    <div className="toolbar">
      {projects && projects.length > 1 && <select value={project} onChange={e => setProject(e.target.value)} aria-label={tx('Dự án')}>
        {projects.map(x => <option key={x.projectId} value={x.projectId}>{x.code} – {x.name}</option>)}</select>}
      <div className="lang" role="group">
        <button type="button" className={onlyOpen ? 'on' : ''} onClick={() => setOnlyOpen(true)}>{tx('Cần xác minh')}</button>
        <button type="button" className={!onlyOpen ? 'on' : ''} onClick={() => setOnlyOpen(false)}>{tx('Tất cả')}</button></div>
    </div>
    <ErrorBox error={error} />
    <section className="card">
      <p className="muted small">{tx('Nghi vấn được phát hiện khi chạy "Xu thế & bất thường" ở trang Dữ liệu. Kết luận dựa trên bằng chứng; số liệu gốc không bị sửa.')}</p>
      {cases?.length === 0 && <p className="muted">{onlyOpen ? tx('Không có mục nào cần xác minh.') : tx('Chưa có nghi vấn nào.')}</p>}
      {cases && cases.length > 0 && <div className="scroll"><table className="grid small">
        <thead><tr><th>{tx('Cảm biến')}</th><th>{tx('Loại')}</th><th>{tx('Thời điểm')}</th><th>{tx('Mức thay đổi')}</th><th>{tx('Kết luận')}</th><th></th></tr></thead>
        <tbody>{cases.map(c => <tr key={c.caseId}>
          <td className="mono">{codes[c.measurementId] ?? c.measurementId.slice(0, 8)}</td>
          <td>{txOr(KIND[c.kind], c.kind)}</td>
          <td>{new Date(c.onsetAt).toLocaleString()}{c.endAt && ` → ${new Date(c.endAt).toLocaleString()}`}</td>
          <td className="mono">{n4(c.magnitude)}</td>
          <td><span className={'tag ' + (c.classification === 'CAN_XAC_MINH' ? 'warn' : '')}>{txOr(CLS[c.classification], c.classification)}</span></td>
          <td><button className="small" onClick={() => setReview(c)}>{tx('Kết luận')}</button></td>
        </tr>)}</tbody></table></div>}
    </section>
    {review && <ReviewForm c={review} onClose={() => setReview(null)} onDone={load} />}
  </>
}
