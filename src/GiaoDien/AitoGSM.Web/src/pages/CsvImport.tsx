import { useContext, useEffect, useMemo, useState } from 'react'
import { api, type Project } from '../api'
import { LangContext } from '../i18n'
import { useSharedProject } from '../nav'

/**
 * Nhập tệp số liệu trên web (Kiến trúc tổng thể R01 tầng ⓪, chủ dự án 15/12/2026: "CSV tải dữ liệu trên web").
 * Kéo thả tệp (CSV, TOA5 Campbell, số đo tay dạng dọc) → máy chủ tự nhận định dạng, cột thời gian, dấu phân cách → ghép cột với cảm biến
 * (tự gợi ý, nhớ theo mẫu tiêu đề tệp) → Nhập. Tệp được nén gzip trong trình duyệt trước khi gửi (nhập được tệp lịch sử lớn).
 * Từ điển vi/en riêng (CO_TU_DIEN_RIENG).
 */
const T = {
  vi: {
    title: 'Nhập số liệu từ tệp', lead: 'Tệp CSV / TXT / DAT xuất từ datalogger (Campbell TOA5…), Excel lưu dạng CSV, hoặc sổ số đo tay. Hệ thống tự nhận định dạng và cột thời gian.',
    project: 'Dự án', drop: 'Kéo thả tệp vào đây hoặc bấm để chọn', choose: 'Chọn tệp', reading: 'Đang đọc tệp…', importing: 'Đang nhập…',
    format: 'Định dạng', fmt: { TOA5: 'Campbell TOA5', WIDE: 'Bảng ngang (mỗi cột một kênh)', LONG: 'Số đo tay (thời điểm · cảm biến · giá trị)' } as Record<string, string>,
    rows: 'Số dòng đọc được', range: 'Khoảng thời gian', station: 'Trạm', tz: 'Múi giờ của tệp', order: 'Kiểu ngày',
    orders: { DMY: 'ngày/tháng/năm', MDY: 'tháng/ngày/năm', YMD: 'năm-tháng-ngày' } as Record<string, string>,
    map: 'Ghép cột với cảm biến', col: 'Cột trong tệp', sensorCol: 'Cảm biến trong tệp', unit: 'Đơn vị', sample: 'Ví dụ', target: 'Cảm biến / đại lượng trong AitoGSM',
    skip: '— Không nhập —', auto: 'tự gợi ý', remembered: 'nhớ từ lần trước',
    errors: (n: number) => `${n} dòng lỗi (sẽ bỏ qua, phần còn lại vẫn nhập):`, line: 'Dòng',
    doImport: (n: number) => `Nhập ${n} cột`, done: 'Đã nhập xong', accepted: 'Số đã nhận', rejected: 'Số bị từ chối', batches: 'Số lô',
    again: 'Nhập tệp khác', noMap: 'Chưa ghép cột nào – chọn cảm biến cho ít nhất một cột.', note: 'Nhập lại cùng tệp không tạo số trùng. Giá trị kỹ thuật (mực nước, áp lực…) tự tính sau khi nhập.',
  },
  en: {
    title: 'Import data from file', lead: 'CSV / TXT / DAT exported by dataloggers (Campbell TOA5…), Excel saved as CSV, or manual reading sheets. Format and time column are detected automatically.',
    project: 'Project', drop: 'Drop a file here or click to choose', choose: 'Choose file', reading: 'Reading file…', importing: 'Importing…',
    format: 'Format', fmt: { TOA5: 'Campbell TOA5', WIDE: 'Wide table (one column per channel)', LONG: 'Manual readings (time · sensor · value)' } as Record<string, string>,
    rows: 'Rows read', range: 'Time range', station: 'Station', tz: 'File time zone', order: 'Date order',
    orders: { DMY: 'day/month/year', MDY: 'month/day/year', YMD: 'year-month-day' } as Record<string, string>,
    map: 'Map columns to sensors', col: 'File column', sensorCol: 'Sensor in file', unit: 'Unit', sample: 'Sample', target: 'Sensor / quantity in AitoGSM',
    skip: '— Do not import —', auto: 'suggested', remembered: 'remembered',
    errors: (n: number) => `${n} bad lines (skipped, the rest is imported):`, line: 'Line',
    doImport: (n: number) => `Import ${n} columns`, done: 'Import finished', accepted: 'Accepted', rejected: 'Rejected', batches: 'Batches',
    again: 'Import another file', noMap: 'No column mapped – pick a sensor for at least one column.', note: 'Re-importing the same file creates no duplicates. Engineering values are computed automatically after import.',
  },
}

interface Col { index: number; name: string; unit: string | null; numbers: number; blanks: number; sample: string | null }
interface Target { measurementId: string; code: string; label: string; unit: string }
interface Preview {
  fileName: string; format: string; delimiter: string; decimalSeparator: string; dateOrder: string; timezone: string; station: string | null; signature: string
  columns: Col[]; sensors: string[]; rowCount: number; fromUtc: string | null; toUtc: string | null; errorCount: number; errors: { line: number; message: string }[]
  targets: Target[]; suggested: Record<string, string>
}
interface Result { readings: number; accepted: number; rejected: number; batches: number; problems: string[]; from: string | null; to: string | null }

/** gzip trong trình duyệt (CompressionStream) – không có thì gửi nguyên tệp. */
async function packed(f: File): Promise<Blob> {
  if (typeof CompressionStream === 'undefined') return f
  try { return await new Response(f.stream().pipeThrough(new CompressionStream('gzip'))).blob() } catch { return f }
}

async function post<R>(url: string, form: FormData): Promise<R> {
  const res = await fetch(url, { method: 'POST', credentials: 'same-origin', headers: { 'X-Aito-Csrf': '1' }, body: form })
  const body = await res.json().catch(() => null) as (R & { detail?: string; title?: string }) | null
  if (!res.ok) throw new Error(body?.detail ?? body?.title ?? `HTTP ${res.status}`)
  return body as R
}

const memKey = (project: string, sig: string) => `aito.csv.map.${project}.${sig}`

export function CsvImport() {
  const lang = useContext(LangContext)
  const L = lang === 'en' ? T.en : T.vi
  const [projects, setProjects] = useState<Project[]>([])
  const [project, setProject] = useSharedProject()
  const [file, setFile] = useState<File | null>(null)
  const [blob, setBlob] = useState<Blob | null>(null)
  const [pv, setPv] = useState<Preview | null>(null)
  const [order, setOrder] = useState<string>('')
  const [map, setMap] = useState<Record<string, string>>({})
  const [src, setSrc] = useState<Record<string, 'auto' | 'mem'>>({})
  const [busy, setBusy] = useState<'' | 'read' | 'import'>('')
  const [err, setErr] = useState<string | null>(null)
  const [res, setRes] = useState<Result | null>(null)
  const [over, setOver] = useState(false)

  useEffect(() => { api.projects().then(ps => { setProjects(ps); if (!project && ps[0]) setProject(ps[0].projectId) }, () => { /* lỗi hiện ở thao tác */ }) }, []) // eslint-disable-line react-hooks/exhaustive-deps

  const preview = async (f: File, b: Blob, ord: string) => {
    if (!project) return
    setBusy('read'); setErr(null); setRes(null)
    try {
      const fd = new FormData(); fd.append('file', b, f.name); if (ord) fd.append('dateOrder', ord)
      const p = await post<Preview>(`/api/v1/projects/${project}/import/csv/preview`, fd)
      let mem: Record<string, string> = {}
      try { mem = JSON.parse(localStorage.getItem(memKey(project, p.signature)) ?? '{}') as Record<string, string> } catch { /* không có */ }
      const ok = new Set(p.targets.map(t => t.measurementId))
      const m: Record<string, string> = {}; const s: Record<string, 'auto' | 'mem'> = {}
      for (const [k, v] of Object.entries(p.suggested)) { m[k] = v; s[k] = 'auto' }
      for (const [k, v] of Object.entries(mem)) if (ok.has(v)) { m[k] = v; s[k] = 'mem' }
      setPv(p); setMap(m); setSrc(s); setOrder(p.dateOrder)
    } catch (e) { setErr((e as Error).message); setPv(null) } finally { setBusy('') }
  }

  const pick = async (f: File | undefined) => {
    if (!f) return
    const b = await packed(f)
    setFile(f); setBlob(b); void preview(f, b, '')
  }

  const keys = useMemo(() => !pv ? [] : pv.format === 'LONG'
    ? pv.sensors.map(s => ({ key: s, name: s, unit: null as string | null, sample: null as string | null }))
    : pv.columns.map(c => ({ key: String(c.index), name: c.name, unit: c.unit, sample: c.sample })), [pv])
  const mapped = Object.values(map).filter(Boolean).length

  const commit = async () => {
    if (!pv || !file || !blob || !project) return
    const m = Object.fromEntries(Object.entries(map).filter(([, v]) => v))
    if (Object.keys(m).length === 0) { setErr(L.noMap); return }
    setBusy('import'); setErr(null)
    try {
      const fd = new FormData(); fd.append('file', blob, file.name); fd.append('mapping', JSON.stringify(m)); if (order) fd.append('dateOrder', order)
      const r = await post<Result>(`/api/v1/projects/${project}/import/csv/commit`, fd)
      try { localStorage.setItem(memKey(project, pv.signature), JSON.stringify(m)) } catch { /* trình duyệt chặn lưu */ }
      setRes(r)
    } catch (e) { setErr((e as Error).message) } finally { setBusy('') }
  }

  const reset = () => { setFile(null); setBlob(null); setPv(null); setRes(null); setErr(null); setMap({}) }
  const fmtT = (s: string | null) => s ? new Date(s).toLocaleString(lang === 'en' ? 'en-GB' : 'vi-VN') : '—'

  return <section className="card">
    <h3>{L.title}</h3>
    <p className="muted small">{L.lead}</p>
    <label className="field">{L.project}
      <select value={project} onChange={e => { setProject(e.target.value); reset() }}>
        {projects.map(p => <option key={p.projectId} value={p.projectId}>{p.code} – {p.name}</option>)}
      </select></label>

    {!pv && !res && <label className={'csv-drop' + (over ? ' over' : '')} onDragOver={e => { e.preventDefault(); setOver(true) }} onDragLeave={() => setOver(false)}
      onDrop={e => { e.preventDefault(); setOver(false); void pick(e.dataTransfer.files[0]) }}>
      <input type="file" accept=".csv,.txt,.dat,.tsv" hidden onChange={e => void pick(e.target.files?.[0])} />
      <b>⬆ {busy === 'read' ? L.reading : L.drop}</b>
      <span className="muted small">.csv · .txt · .dat · .tsv</span>
    </label>}

    {err && <div className="alert err">{err}</div>}

    {pv && !res && <>
      <div className="ln-summary">
        <span><b>{file?.name}</b></span>
        <span>{L.format}: {L.fmt[pv.format] ?? pv.format}</span>
        {pv.station && <span>{L.station}: {pv.station}</span>}
        <span>{L.rows}: {pv.rowCount.toLocaleString()}</span>
        <span>{L.range}: {fmtT(pv.fromUtc)} → {fmtT(pv.toUtc)}</span>
        <span>{L.tz}: {pv.timezone}</span>
        <label>{L.order}: <select value={order} onChange={e => { setOrder(e.target.value); if (file && blob) void preview(file, blob, e.target.value) }}>
          {Object.entries(L.orders).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></label>
      </div>

      <h4>{L.map}</h4>
      <div className="scroll"><table className="grid small"><thead><tr>
        <th>{pv.format === 'LONG' ? L.sensorCol : L.col}</th>{pv.format !== 'LONG' && <><th>{L.unit}</th><th className="num">{L.sample}</th></>}<th>{L.target}</th></tr></thead>
        <tbody>{keys.map(k => <tr key={k.key}>
          <td className="mono">{k.name}</td>
          {pv.format !== 'LONG' && <><td>{k.unit ?? '—'}</td><td className="num mono">{k.sample ?? ''}</td></>}
          <td><select value={map[k.key] ?? ''} onChange={e => { setMap({ ...map, [k.key]: e.target.value }); setSrc({ ...src, [k.key]: undefined as never }) }}>
            <option value="">{L.skip}</option>
            {pv.targets.map(t => <option key={t.measurementId} value={t.measurementId}>{t.label}</option>)}
          </select>{src[k.key] && map[k.key] && <span className="tag ok small" style={{ marginLeft: 6 }}>{src[k.key] === 'mem' ? L.remembered : L.auto}</span>}</td>
        </tr>)}</tbody></table></div>

      {pv.errorCount > 0 && <div className="alert warn"><b>{L.errors(pv.errorCount)}</b>
        <ul className="small">{pv.errors.slice(0, 10).map(e => <li key={e.line}>{L.line} {e.line}: {e.message}</li>)}</ul></div>}
      <p className="muted small">{L.note}</p>
      <div className="tl-solve">
        <button type="button" onClick={reset} disabled={busy !== ''}>↺ {L.choose}</button>
        <button type="button" className="primary" disabled={busy !== '' || mapped === 0} onClick={() => void commit()}>{busy === 'import' ? L.importing : L.doImport(mapped)}</button>
      </div>
    </>}

    {res && <>
      <div className="alert ok"><b>✓ {L.done}</b></div>
      <div className="tl-kpis">
        <div className="tl-kpi ok"><span>{L.accepted}</span><b>{res.accepted.toLocaleString()}</b></div>
        <div className={'tl-kpi ' + (res.rejected > 0 ? 'err' : '')}><span>{L.rejected}</span><b>{res.rejected.toLocaleString()}</b></div>
        <div className="tl-kpi"><span>{L.range}</span><b>{fmtT(res.from)} → {fmtT(res.to)}</b></div>
        <div className="tl-kpi"><span>{L.batches}</span><b>{res.batches}</b></div>
      </div>
      {res.problems.length > 0 && <ul className="small muted">{res.problems.slice(0, 20).map((p, i) => <li key={i}>{p}</li>)}</ul>}
      <button type="button" onClick={reset}>{L.again}</button>
    </>}
  </section>
}
