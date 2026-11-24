import { useEffect, useState } from 'react'
import { api, type Project } from '../api'
import { tx } from '../lang/tx'
import { QualityLog } from './DataPage'

/** Cài đặt › Nhật ký tiếp nhận: đối soát PostgreSQL ↔ ClickHouse, mẫu cách ly, lô, bản tin gốc (thông tin vận hành – chuyển từ Dữ liệu). */
export function IngestLog() {
  const [projects, setProjects] = useState<Project[] | null>(null)
  const [project, setProject] = useState(() => { try { return localStorage.getItem('aito.project') ?? '' } catch { return '' } })
  useEffect(() => { api.projects().then(p => { setProjects(p); if (!p.some(x => x.projectId === project) && p[0]) setProject(p[0].projectId) }, () => setProjects([])) }, []) // eslint-disable-line react-hooks/exhaustive-deps
  const p = projects?.find(x => x.projectId === project)
  return <>
    {projects && projects.length > 1 && <div className="toolbar"><label className="inline">{tx('Dự án')}<select value={project} onChange={e => setProject(e.target.value)}>
      {projects.map(x => <option key={x.projectId} value={x.projectId}>{x.code} – {x.name}</option>)}</select></label></div>}
    {p && <QualityLog key={p.projectId} project={p} />}
  </>
}
