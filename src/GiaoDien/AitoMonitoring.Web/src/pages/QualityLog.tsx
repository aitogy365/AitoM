import { useEffect, useState } from 'react'
import { api, type DataLog, type Project } from '../api'
import { useT } from '../i18n'
import { ErrorBox } from '../ui'

const RANGES: [string, number][] = [['24h', 1], ['7d', 7], ['30d', 30], ['90d', 90]]

function fmt(iso: string | null | undefined, tz: string) {
  if (!iso) return '—'
  try {
    return new Intl.DateTimeFormat('sv-SE', { timeZone: tz, year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', second: '2-digit' }).format(new Date(iso))
  } catch { return iso }
}


export function QualityLog({ project }: { project: Project }) {
  const t = useT()
  const tz = project.timezone
  const [days, setDays] = useState(7)
  const [log, setLog] = useState<DataLog | null>(null)
  const [error, setError] = useState<unknown>(null)
  useEffect(() => {
    const to = new Date(); const from = new Date(to.getTime() - days * 86400000)
    setLog(null); api.dataLog(project.projectId, from.toISOString(), to.toISOString()).then(setLog, setError)
  }, [project.projectId, days])
  const ok = log && log.clickHouseError === null && log.clickHouseRows === log.postgresAccepted
  return (
    <>
      <div className="toolbar"><div className="lang" role="group">{RANGES.map(([label, d]) => <button key={label} type="button" className={d === days ? 'on' : ''} onClick={() => setDays(d)}>{label}</button>)}</div></div>
      <ErrorBox error={error} />
      {!log ? (!error && <p className="muted">{t('loading')}</p>) : <>
        <section className="card">
          <h4>{t('reconciliation')}</h4>
          <p>PostgreSQL ({t('accepted')}): <b>{log.postgresAccepted}</b> · ClickHouse: <b>{log.clickHouseRows ?? '—'}</b>{' '}
            {ok ? <span className="tag ok">{t('matched')}</span> : <span className="tag off">{log.clickHouseError ? t('notReconciled') : t('mismatch')}</span>}</p>
          {log.clickHouseError && <p className="muted small">{log.clickHouseError}</p>}
          <p className="muted small">{t('reconcileNote')}</p>
        </section>
        <section className="card spaced"><h4>{t('quarantinedSamples')} ({log.quarantined.length})</h4>
          {log.quarantined.length === 0 ? <p className="muted">{t('none')}</p> : <div className="scroll"><table className="grid">
            <thead><tr><th>{t('measuredAt')}</th><th>{t('measurement')}</th><th>{t('reason')}</th><th>{t('receivedAt')}</th></tr></thead>
            <tbody>{log.quarantined.map((q, i) => <tr key={i}><td className="mono">{fmt(q.measuredAt, tz)}</td><td className="mono">{q.measurementCode}</td><td>{q.reasonCode}</td><td className="mono small muted">{fmt(q.serverReceivedAt, tz)}</td></tr>)}</tbody>
          </table></div>}
        </section>
        <section className="card spaced"><h4>{t('batches')} ({log.batches.length})</h4>
          {log.batches.length === 0 ? <p className="muted">{t('none')}</p> : <div className="scroll"><table className="grid">
            <thead><tr><th>{t('receivedAt')}</th><th>{t('collector')}</th><th className="right">{t('samples')}</th><th>{t('status')}</th></tr></thead>
            <tbody>{log.batches.map(b => <tr key={b.batchId}><td className="mono">{fmt(b.acceptedAt, tz)}</td><td>{b.sourceName}</td><td className="right">{b.sampleCount}</td><td>{b.status}</td></tr>)}</tbody>
          </table></div>}
        </section>
        <section className="card spaced"><h4>{t('rawArtifacts')} ({log.artifacts.length})</h4>
          {log.artifacts.length === 0 ? <p className="muted">{t('none')}</p> : <div className="scroll"><table className="grid">
            <thead><tr><th>{t('receivedAt')}</th><th>Adapter</th><th>{t('serial')}</th><th>{t('status')}</th><th>{t('qualityNote')}</th><th></th></tr></thead>
            <tbody>{log.artifacts.map(a => <tr key={a.artifactId}><td className="mono">{fmt(a.receivedAt, tz)}</td><td className="small">{a.adapter}</td><td className="mono">{a.deviceSerial ?? ''}</td>
              <td><span className={'tag ' + (a.parseStatus === 'PARSED' ? 'ok' : 'off')}>{a.parseStatus}</span></td><td className="small">{a.parseNote ?? ''}</td>
              <td><a className="small" href={api.rawArtifactUrl(a.artifactId)}>{a.sizeBytes} B ↓</a></td></tr>)}</tbody>
          </table></div>}
        </section>
      </>}
    </>
  )
}

/** Số điểm không vẽ (lỗi đo / không tính được) – để khoảng hở trên biểu đồ, không thay bằng 0. */
