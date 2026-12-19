import { useEffect, useState } from 'react'
import { api, type Project } from '../api'
import { useSharedProject } from '../nav'
import { QualityLog } from './QualityLog'

/** Cài đặt › Nhật ký tiếp nhận: đối soát PostgreSQL ↔ ClickHouse, mẫu cách ly, lô, bản tin gốc (thông tin vận hành – chuyển từ Dữ liệu). */
export function IngestLog() {
  const [projects, setProjects] = useState<Project[] | null>(null)
  const [project, setProject] = useSharedProject()
  useEffect(() => { api.projects().then(p => { setProjects(p); if (!p.some(x => x.projectId === project) && p[0]) setProject(p[0].projectId) }, () => setProjects([])) }, []) // eslint-disable-line react-hooks/exhaustive-deps
  const p = projects?.find(x => x.projectId === project)
  return <>
    {/* GD-3 (hồ sơ v3 – khung 01): dự án chọn ở thanh trên cùng, dùng chung mọi trang */}
    {p && <QualityLog key={p.projectId} project={p} />}
  </>
}
