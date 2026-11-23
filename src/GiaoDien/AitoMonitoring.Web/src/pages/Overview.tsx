import { useEffect, useState } from 'react'
import { api, type Project } from '../api'
import { useT } from '../i18n'
import { ErrorBox } from '../ui'

/** Tổng quan tạm: danh sách dự án người dùng được xem (server lọc theo quyền). Bảng tổng quan đầy đủ thuộc G4. */
export function Overview() {
  const t = useT()
  const [projects, setProjects] = useState<Project[] | null>(null)
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { api.projects().then(setProjects, setError) }, [])
  return (
    <section className="card">
      <h3>{t('yourProjects')}</h3>
      <ErrorBox error={error} />
      {projects === null ? (!error && <p className="muted">{t('loading')}</p>) : projects.length === 0 ? <p className="muted">{t('none')}</p> : (
        <table className="grid">
          <thead><tr><th>{t('code')}</th><th>{t('name')}</th><th>{t('timezone')}</th></tr></thead>
          <tbody>{projects.map(p => <tr key={p.projectId}><td className="mono">{p.code}</td><td>{p.name}</td><td>{p.timezone}</td></tr>)}</tbody>
        </table>
      )}
      <p className="muted small">{t('overviewNote')}</p>
    </section>
  )
}
