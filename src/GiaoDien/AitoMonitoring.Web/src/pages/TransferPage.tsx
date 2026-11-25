import { useCallback, useEffect, useMemo, useState } from 'react'
import { api, type Project, type TransferBody, type TransferCandidate, type TransferItemBody, type TransferLibrary, type TransferLogRow, type TransferRow } from '../api'
import { msg, tx, type MsgRef } from '../lang/tx'
import { ErrorBox, Modal } from '../ui'
import { notify } from '../actions'

const PROJECT_KEY = 'aito.project'
const PROTOCOL_LABEL: Record<string, string> = { FTP: 'FTP', FTPS: 'FTPS', SFTP: 'SFTP', HTTPS: 'Web Service (HTTPS)', EMAIL: 'Email' }
const FORMAT_LABEL: Record<string, MsgRef> = {
  TT17_FTP_03: msg('TT17 – FTP_03 (một tệp, nhiều trạm)'), TT17_FTP_02: msg('TT17 – FTP_02 (mỗi trạm một tệp)'), TT17_FTP_01: msg('TT17 – FTP_01 (mỗi thông số một tệp)'),
  TT17_JSON: msg('Web Service JSON'), CSV: msg('CSV'),
}
const formatLabel = (f: string) => FORMAT_LABEL[f] ? tx(FORMAT_LABEL[f]) : f
const fmt = (iso: string | null | undefined) => iso ? new Date(iso).toLocaleString() : '—'

/**
 * Menu "Truyền dữ liệu" (chỉ AITOGY) – gửi số liệu quan trắc về Cục Quản lý tài nguyên nước / Sở TN&MT theo TT 17/2021/TT-BTNMT Phụ lục III
 * (FTP: tên tệp MaTinh_KyHieuCongTrinh_…_ThoiGianGui.txt, giờ GMT+7, trạng thái 00/01/02) và TT 64/2025/TT-BNNMT (công trình kết nối mới: Web Service).
 * Tự gửi theo chu kỳ, không truyền trùng, tự gửi bù khi gián đoạn; gián đoạn > 12 giờ phải báo cơ quan.
 */
export function TransferPage() {
  const [projects, setProjects] = useState<Project[] | null>(null)
  const [project, setProject] = useState(() => { try { return localStorage.getItem(PROJECT_KEY) ?? '' } catch { return '' } })
  const [lib, setLib] = useState<TransferLibrary | null>(null)
  const [rows, setRows] = useState<TransferRow[] | null>(null)
  const [cands, setCands] = useState<TransferCandidate[]>([])
  const [edit, setEdit] = useState<TransferRow | 'new' | null>(null)
  const [preview, setPreview] = useState<{ r: TransferRow; records: number; files: { fileName: string; text: string }[] } | null>(null)
  const [logs, setLogs] = useState<{ r: TransferRow; list: TransferLogRow[] } | null>(null)
  const [resend, setResend] = useState<TransferRow | null>(null)
  const [error, setError] = useState<unknown>(null)

  useEffect(() => {
    api.projects().then(p => { setProjects(p); if (!p.some(x => x.projectId === project) && p[0]) setProject(p[0].projectId) }, setError)
    api.transferLibrary().then(setLib, setError)
  }, []) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { try { if (project) localStorage.setItem(PROJECT_KEY, project) } catch { /* bỏ qua */ } }, [project])
  const load = useCallback(async () => {
    if (!project) return
    try { const [r, c] = await Promise.all([api.transfers(project), api.transferCandidates(project)]); setRows(r); setCands(c); setError(null) } catch (e) { setError(e) }
  }, [project])
  useEffect(() => { setRows(null); void load(); const t = window.setInterval(() => void load(), 30000); return () => window.clearInterval(t) }, [load])

  const test = async (r: TransferRow) => {
    try { const x = await api.testTransfer(project, r.destinationId); notify((x.ok ? '✓ ' : '✗ ') + x.message) } catch (e) { setError(e) }
  }
  const del = async (r: TransferRow) => {
    if (!window.confirm(tx('Xóa nơi nhận {a}? Việc gửi tự động dừng ngay.', { a: r.name }))) return
    try {
      await api.deleteTransfer(project, r.destinationId); await load()
      notify(tx('Đã xóa nơi nhận {a}.', { a: r.name }), async () => { await api.restoreTransfer(project, r.destinationId); await load() })
    } catch (e) { setError(e) }
  }

  return <>
    <div className="toolbar">
      {projects && projects.length > 1 && <select value={project} onChange={e => setProject(e.target.value)} aria-label={tx('Dự án')}>
        {projects.map(x => <option key={x.projectId} value={x.projectId}>{x.code} – {x.name}</option>)}</select>}
      <span className="grow" />
      {project && lib && <button className="primary" onClick={() => setEdit('new')}>{tx('+ Thêm nơi nhận')}</button>}
    </div>
    <ErrorBox error={error} />
    <section className="card">
      <p className="muted small">{tx('Tự động gửi số liệu quan trắc về cơ quan quản lý theo Thông tư 17/2021/TT-BTNMT Phụ lục III (tên tệp, ký hiệu trạm/thông số, giờ GMT+7) và Thông tư 64/2025/TT-BNNMT (công trình kết nối mới truyền bằng Web Service). Không truyền trùng; mất kết nối thì tự gửi bù khi có lại; gián đoạn quá 12 giờ phải thông báo cơ quan bằng văn bản hoặc email.')}</p>
    </section>
    {rows?.length === 0 && <section className="card"><p>{tx('Dự án chưa có nơi nhận nào. Bấm "+ Thêm nơi nhận" và nhập thông tin kết nối do Cục/Sở cấp.')}</p></section>}
    {rows?.map(r => <section key={r.destinationId} className="card spaced">
      <div className="toolbar">
        <h3 className="grow">{r.name} <span className="muted small">· {r.agency}</span></h3>
        {r.enabled ? <span className="tag ok">{tx('Đang tự gửi')}</span> : <span className="tag off">{tx('Tạm dừng')}</span>}
      </div>
      {r.gap12h && <div className="alert err">⚠ {tx('Gián đoạn quá 12 giờ chưa gửi được – theo Phụ lục III phải thông báo ngay cho cơ quan tiếp nhận bằng văn bản hoặc email (nguyên nhân, biện pháp khắc phục).')}</div>}
      {r.lastError && <div className="alert warn small">{tx('Lỗi lần gửi gần nhất: {a}', { a: r.lastError })}</div>}
      <dl className="kv-grid small">
        <dt>{tx('Cách truyền')}</dt><dd>{PROTOCOL_LABEL[r.protocol] ?? r.protocol} · {formatLabel(r.format)}{r.host ? ` · ${r.host}${r.port ? ':' + r.port : ''}${r.remotePath ?? ''}` : ''}{r.url ? ` · ${r.url}` : ''}{r.emailTo ? ` · ${r.emailTo}` : ''}</dd>
        <dt>{tx('Ký hiệu')}</dt><dd className="mono">{r.provinceCode}_{r.facilityCode}</dd>
        <dt>{tx('Chu kỳ gửi')}</dt><dd>{tx('{a} phút', { a: r.intervalMinutes })}</dd>
        <dt>{tx('Đã gửi số liệu đến')}</dt><dd>{fmt(r.sentUntil)}</dd>
        <dt>{tx('Gửi thành công gần nhất')}</dt><dd>{fmt(r.lastSuccessAt)}</dd>
      </dl>
      <table className="grid small"><thead><tr><th>{tx('Cảm biến')}</th><th>{tx('Ký hiệu trạm')}</th><th>{tx('Ký hiệu thông số')}</th><th>{tx('Đơn vị')}</th></tr></thead>
        <tbody>{r.items.map(i => <tr key={i.measurementId}><td className="mono">{i.sensor}</td><td className="mono">{i.stationCode}</td><td className="mono">{i.parameterCode}</td><td>{i.unit}</td></tr>)}</tbody></table>
      <div className="actions left">
        <button type="button" onClick={() => setEdit(r)}>{tx('Sửa')}</button>
        <button type="button" onClick={() => void test(r)}>{tx('Kiểm tra kết nối')}</button>
        <button type="button" onClick={async () => { try { const p = await api.previewTransfer(project, r.destinationId, 1); setPreview({ r, ...p }) } catch (e) { setError(e) } }}>{tx('Xem trước tệp')}</button>
        <button type="button" onClick={() => setResend(r)}>{tx('Gửi lại khoảng…')}</button>
        <button type="button" onClick={async () => { try { setLogs({ r, list: await api.transferLogs(project, r.destinationId) }) } catch (e) { setError(e) } }}>{tx('Nhật ký')}</button>
        <button type="button" className="danger" onClick={() => void del(r)}>{tx('Xóa')}</button>
      </div>
    </section>)}

    {edit && lib && <EditTransfer project={project} lib={lib} cands={cands} row={edit === 'new' ? null : edit} onClose={() => setEdit(null)} onDone={load} />}
    {preview && <Modal title={tx('Xem trước – {a}', { a: preview.r.name })} onClose={() => setPreview(null)} wide>
      <p className="muted small">{tx('Số liệu 1 giờ gần nhất: {a} bản ghi. Chỉ xem, KHÔNG gửi.', { a: preview.records })}</p>
      {preview.files.length === 0 ? <p className="muted">{tx('Chưa có số liệu trong 1 giờ qua.')}</p>
        : preview.files.map(f => <div key={f.fileName}><b className="mono small">{f.fileName}</b><pre className="code-box">{f.text}</pre></div>)}
    </Modal>}
    {logs && <Modal title={tx('Nhật ký truyền – {a}', { a: logs.r.name })} onClose={() => setLogs(null)} wide>
      {logs.list.length === 0 ? <p className="muted">{tx('Chưa có lần gửi nào có số liệu.')}</p> : <div className="scroll"><table className="grid small">
        <thead><tr><th>{tx('Lúc')}</th><th>{tx('Loại')}</th><th>{tx('Kết quả')}</th><th className="right">{tx('Bản ghi')}</th><th>{tx('Khoảng số liệu')}</th><th>{tx('Tệp / lỗi')}</th></tr></thead>
        <tbody>{logs.list.map((l, i) => <tr key={i}>
          <td className="nowrap">{fmt(l.startedAt)}</td><td>{l.kind === 'AUTO' ? tx('Tự động') : l.kind === 'RESEND' ? tx('Gửi lại') : l.kind}</td>
          <td><span className={'tag ' + (l.status === 'OK' ? 'ok' : l.status === 'FAILED' ? 'err' : 'off')}>{l.status === 'OK' ? tx('Thành công') : l.status === 'FAILED' ? tx('Lỗi') : tx('Không có số liệu')}</span></td>
          <td className="right">{l.records}</td><td className="small nowrap">{fmt(l.periodFrom)} → {fmt(l.periodTo)}</td>
          <td className="mono small">{l.error ?? l.files}</td></tr>)}</tbody></table></div>}
    </Modal>}
    {resend && <Resend project={project} r={resend} onClose={() => setResend(null)} onDone={load} />}
  </>
}

// ======================================================================= thêm / sửa nơi nhận
function EditTransfer({ project, lib, cands, row, onClose, onDone }: { project: string; lib: TransferLibrary; cands: TransferCandidate[]; row: TransferRow | null
  onClose: () => void; onDone: () => Promise<void> }) {
  const init: TransferBody = row
    ? { name: row.name, agency: row.agency, protocol: row.protocol, format: row.format, provinceCode: row.provinceCode, facilityCode: row.facilityCode, host: row.host,
        port: row.port, remotePath: row.remotePath, url: row.url, authMode: row.authMode ?? 'NONE', username: row.username, secret: null, emailTo: row.emailTo,
        separator: row.separator, intervalMinutes: row.intervalMinutes, enabled: row.enabled, items: row.items.map(({ measurementId, stationCode, parameterCode, unit }) => ({ measurementId, stationCode, parameterCode, unit })) }
    : { name: '', agency: 'Cục Quản lý tài nguyên nước', /* i18n-bo-qua: tên cơ quan là dữ liệu */ protocol: 'HTTPS', format: 'TT17_JSON', provinceCode: '', facilityCode: '', host: null, port: null, remotePath: null,
        url: 'https://', authMode: 'BEARER', username: null, secret: null, emailTo: null, separator: 'TAB', intervalMinutes: 5, enabled: false, items: [] }
  const [b, setB] = useState<TransferBody>(init)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const set = (p: Partial<TransferBody>) => setB(x => ({ ...x, ...p }))
  const dirty = JSON.stringify(b) !== JSON.stringify(init)
  const file = b.protocol === 'FTP' || b.protocol === 'FTPS' || b.protocol === 'SFTP'
  const chosen = useMemo(() => new Map(b.items.map(i => [i.measurementId, i])), [b.items])
  const toggle = (c: TransferCandidate) => set({ items: chosen.has(c.measurementId) ? b.items.filter(i => i.measurementId !== c.measurementId)
    : [...b.items, { measurementId: c.measurementId, stationCode: '', parameterCode: c.dimension === 'length' ? 'MUCNUOC' : '', unit: c.unit }] })
  const setItem = (id: string, p: Partial<TransferItemBody>) => set({ items: b.items.map(i => i.measurementId === id ? { ...i, ...p } : i) })

  return <Modal title={row ? tx('Sửa nơi nhận') : tx('Thêm nơi nhận')} onClose={onClose} dirty={dirty} wide>
    <form onSubmit={async e => {
      e.preventDefault(); setBusy(true); setError(null)
      try {
        if (row) await api.updateTransfer(project, row.destinationId, b); else await api.createTransfer(project, b)
        await onDone(); onClose(); notify(tx('Đã lưu nơi nhận {a}.', { a: b.name }))
      } catch (x) { setError(x) } finally { setBusy(false) }
    }}>
      <div className="grid2">
        <label>{tx('Tên nơi nhận')}<input value={b.name} onChange={e => set({ name: e.target.value })} required maxLength={80} placeholder={tx('vd. Hệ thống giám sát TNN – Cục')} /></label>
        <label>{tx('Cơ quan tiếp nhận')}<input value={b.agency} onChange={e => set({ agency: e.target.value })} required maxLength={160} /></label>
        <label>{tx('Ký hiệu tỉnh (MaTinh)')}<input list="aito-provinces" value={b.provinceCode} onChange={e => set({ provinceCode: e.target.value })} required maxLength={8} placeholder="LCa" />
          <datalist id="aito-provinces">{lib.provinces.map(p => <option key={p.code} value={p.code}>{p.name}</option>)}</datalist></label>
        <label>{tx('Ký hiệu công trình (KyHieuCongTrinh, ≤ 16 ký tự)')}<input value={b.facilityCode} onChange={e => set({ facilityCode: e.target.value })} required maxLength={16} className="mono" /></label>
        <label>{tx('Cách truyền')}<select value={b.protocol} onChange={e => { const p = e.target.value; set({ protocol: p, format: p === 'HTTPS' ? 'TT17_JSON' : b.format === 'TT17_JSON' ? 'TT17_FTP_03' : b.format, port: null }) }}>
          {lib.protocols.map(p => <option key={p} value={p}>{PROTOCOL_LABEL[p] ?? p}</option>)}</select></label>
        <label>{tx('Định dạng dữ liệu')}<select value={b.format} onChange={e => set({ format: e.target.value })}>
          {lib.formats.map(f => <option key={f} value={f}>{formatLabel(f)}</option>)}</select></label>
      </div>
      {b.format === 'TT17_JSON' && <p className="alert warn small">{tx('Cấu trúc gói JSON làm theo tên trường của Phụ lục III (KyHieuTram, ThongSoDo, GiaTriDo, DonViTinh, ThoiGianDo, TrangThaiThietBi). Hình mẫu JSON trong văn bản không đọc được và TT 64/2025 đã thay TT 17/2021 – cần đối chiếu tài liệu kết nối do Cục/Sở cấp trước khi bật gửi.')}</p>}
      {file && <div className="grid3">
        <label>{tx('Máy chủ')}<input value={b.host ?? ''} onChange={e => set({ host: e.target.value })} required placeholder="ftp.example.gov.vn" /></label>
        <label>{tx('Cổng')}<input type="number" min={1} max={65535} value={b.port ?? ''} onChange={e => set({ port: e.target.value ? Number(e.target.value) : null })} placeholder={b.protocol === 'SFTP' ? '22' : '21'} /></label>
        <label>{tx('Thư mục trên máy chủ')}<input value={b.remotePath ?? ''} onChange={e => set({ remotePath: e.target.value })} placeholder="/" /></label>
        <label>{tx('Tên đăng nhập')}<input value={b.username ?? ''} onChange={e => set({ username: e.target.value })} required autoComplete="off" /></label>
        <label>{tx('Mật khẩu')}<input type="password" value={b.secret ?? ''} onChange={e => set({ secret: e.target.value || null })} autoComplete="new-password"
          placeholder={row?.hasSecret ? tx('(đã lưu – để trống nếu không đổi)') : ''} /></label>
        <label>{tx('Phân cách trong tệp')}<select value={b.separator} onChange={e => set({ separator: e.target.value })}><option value="TAB">TAB</option><option value="COMMA">{tx('Dấu phẩy')}</option></select></label>
      </div>}
      {b.protocol === 'HTTPS' && <div className="grid3">
        <label className="span2">{tx('Địa chỉ dịch vụ (bắt đầu bằng https)')}<input value={b.url ?? ''} onChange={e => set({ url: e.target.value })} required /></label>
        <label>{tx('Xác thực')}<select value={b.authMode ?? 'NONE'} onChange={e => set({ authMode: e.target.value })}>
          <option value="BEARER">{tx('Khóa (Bearer token)')}</option><option value="BASIC">{tx('Tên + mật khẩu (Basic)')}</option><option value="NONE">{tx('Không')}</option></select></label>
        {b.authMode === 'BASIC' && <label>{tx('Tên đăng nhập')}<input value={b.username ?? ''} onChange={e => set({ username: e.target.value })} autoComplete="off" /></label>}
        {b.authMode !== 'NONE' && <label>{b.authMode === 'BEARER' ? tx('Khóa API') : tx('Mật khẩu')}<input type="password" value={b.secret ?? ''} onChange={e => set({ secret: e.target.value || null })}
          autoComplete="new-password" placeholder={row?.hasSecret ? tx('(đã lưu – để trống nếu không đổi)') : ''} /></label>}
      </div>}
      {b.protocol === 'EMAIL' && <label>{tx('Email nhận (nhiều địa chỉ cách nhau bằng dấu phẩy)')}<input value={b.emailTo ?? ''} onChange={e => set({ emailTo: e.target.value })} required /></label>}
      <div className="grid3">
        <label>{tx('Chu kỳ gửi (phút)')}<input type="number" min={1} max={1440} value={b.intervalMinutes} onChange={e => set({ intervalMinutes: Number(e.target.value) })} required /></label>
        <label className="check"><input type="checkbox" checked={b.enabled} onChange={e => set({ enabled: e.target.checked })} /> {tx('Bật tự động gửi')}</label>
      </div>

      <h4>{tx('Cảm biến gửi đi')}</h4>
      <p className="muted small">{tx('Gửi giá trị kỹ thuật (3 chữ số thập phân). Ký hiệu trạm/thông số theo bảng (*4) Phụ lục III, vd. THUONGLUU + MUCNUOC (mực nước hồ thượng lưu), NHAMAY + LUULUONG (lưu lượng qua nhà máy).')}</p>
      <datalist id="aito-stations">{[...new Set(lib.stations.map(s => s.station))].map(s => <option key={s} value={s}>{lib.stations.filter(x => x.station === s).map(x => x.label).join('; ')}</option>)}</datalist>
      <datalist id="aito-params"><option value="MUCNUOC" /><option value="LUULUONG" /></datalist>
      <table className="grid small"><thead><tr><th></th><th>{tx('Cảm biến')}</th><th>{tx('Ký hiệu trạm')}</th><th>{tx('Ký hiệu thông số')}</th><th>{tx('Đơn vị tính')}</th></tr></thead>
        <tbody>{cands.map(c => { const it = chosen.get(c.measurementId); return <tr key={c.measurementId}>
          <td><input type="checkbox" checked={!!it} onChange={() => toggle(c)} aria-label={c.sensor} /></td>
          <td className="mono">{c.sensor}{c.pointName && c.pointName !== c.sensor ? <span className="muted"> · {c.pointName}</span> : null} <span className="muted">({c.unit})</span></td>
          <td>{it && <input list="aito-stations" value={it.stationCode} onChange={e => setItem(c.measurementId, { stationCode: e.target.value })} required maxLength={16} className="mono" />}</td>
          <td>{it && <input list="aito-params" value={it.parameterCode} onChange={e => setItem(c.measurementId, { parameterCode: e.target.value })} required maxLength={32} className="mono" />}</td>
          <td>{it && <input value={it.unit} onChange={e => setItem(c.measurementId, { unit: e.target.value })} required maxLength={16} />}</td>
        </tr> })}</tbody></table>
      <ErrorBox error={error} />
      <div className="actions"><button type="button" onClick={onClose}>{tx('Hủy')}</button><button className="primary" disabled={busy}>{tx('Lưu')}</button></div>
    </form>
  </Modal>
}

function Resend({ project, r, onClose, onDone }: { project: string; r: TransferRow; onClose: () => void; onDone: () => Promise<void> }) {
  const local = (d: Date) => new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 16)
  const [from, setFrom] = useState(local(new Date(Date.now() - 3600000)))
  const [to, setTo] = useState(local(new Date()))
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)
  return <Modal title={tx('Gửi lại khoảng – {a}', { a: r.name })} onClose={onClose}>
    <form onSubmit={async e => {
      e.preventDefault(); setBusy(true); setError(null)
      try {
        const x = await api.resendTransfer(project, r.destinationId, new Date(from).toISOString(), new Date(to).toISOString())
        await onDone(); onClose()
        notify(x.status === 'OK' ? tx('Đã gửi lại {a} bản ghi.', { a: x.records }) : x.status === 'EMPTY' ? tx('Không có số liệu trong khoảng này.') : tx('Gửi lại lỗi: {a}', { a: x.error ?? '' }))
      } catch (x) { setError(x) } finally { setBusy(false) }
    }}>
      <p className="alert warn small">{tx('Chỉ dùng khi cơ quan yêu cầu gửi lại. Phụ lục III cấm truyền trùng – số liệu trong khoảng này có thể đã được gửi tự động.')}</p>
      <div className="grid2">
        <label>{tx('Từ')}<input type="datetime-local" value={from} onChange={e => setFrom(e.target.value)} required /></label>
        <label>{tx('Đến')}<input type="datetime-local" value={to} onChange={e => setTo(e.target.value)} required /></label>
      </div>
      <ErrorBox error={error} />
      <div className="actions"><button type="button" onClick={onClose}>{tx('Hủy')}</button><button className="primary" disabled={busy}>{tx('Gửi lại')}</button></div>
    </form>
  </Modal>
}
